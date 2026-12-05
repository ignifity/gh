using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The whole gate in one piece: the real assessment spoke binds a run, and the real decision
/// desk checks an approval against that binding. The two halves were written apart; here they
/// must agree on what the hash is made of (10 Nov 2026).
/// </summary>
public class ApprovalPathTests
{
    private const string Awaiting = "Awaiting approval";

    /// <summary>The evidence store answers with a location that is not the name, as the live one does.</summary>
    private const string EvidenceAt = "https://gatehouseevidence.invalid/evidence/";

    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");
    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");

    private static readonly Registration Registered = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office. There is no drift measure yet.",
        WorkItemType: "AISystem");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
        new("ai-strategy/monitoring/v1", "AI Strategy", "Approach > Monitoring", 1,
            "Performance is monitored in operation.", "https://standards.invalid/ai#monitoring"),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly FakeEvidenceStore _evidence = new() { At = EvidenceAt };
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly HubProcessor _processor;

    public ApprovalPathTests()
    {
        var audit = new HubAudit(_timeline);
        var spoke = new AssessmentSpoke(
            _runs, _gate, new FakeJudge(_ => FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.")),
            _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, audit, NullLogger<AssessmentSpoke>.Instance);
        _processor = new HubProcessor(_runs, Options, spoke, audit, _gate, _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)));
    }

    private static string Event(string to, string from, int revision, string delivery)
    {
        var notification = new ServiceHookNotification(
            delivery, "workitem.updated", 5, revision, "AISystem", to, from, null, Reviewer.id, Reviewer.name, "cloudagile-inc", "Gatehouse");
        var rule = to == "Drafting"
            ? new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1)
            : new TriggerRule("AISystem", to, null, to == "Approved" ? EventTypes.GateApproved : EventTypes.DraftRejected, null);
        return OutboundEvent.From(notification, rule).ToEnvelopeJson();
    }

    /// <summary>A person moves the card to Drafting at revision 21, and the hub assesses it.</summary>
    private async Task<RunRecord> AssessAsync()
    {
        _gate.Save("Drafting", Reviewer, 21);
        var assessed = await _processor.HandleAsync(Event("Drafting", "New", 21, "delivery-assess"), CancellationToken.None);
        Assert.Equal(HubOutcome.Assessed, assessed.Outcome);
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, kind: ""); // the move the hub made, as one more revision
        return _runs.Records[assessed.RunId!];
    }

    [Fact]
    public async Task The_assessment_binds_the_run_and_tells_the_reviewer_what_an_approval_is()
    {
        var run = await AssessAsync();

        var blob = EvidenceAt + Assert.Single(_evidence.Saved).Key;
        Assert.Equal(blob, run.evidenceBlob);
        Assert.NotNull(run.binding);
        Assert.Equal(ApprovalBinding.RegistrationSha256(Registered), run.binding!.registrationSha256);
        Assert.Equal(64, run.binding.evidenceSha256.Length);
        Assert.Contains(run.binding.evidenceSha256[..12], blob); // the hash in the name of the evidence file is the one bound
        // The card holds no file, and the binding says so: the approval hash is made of the
        // registration and of the files, here none.
        Assert.Empty(run.artefacts!);
        Assert.Equal(ApprovalBinding.ArtefactsSha256([]), run.binding.artefactsSha256);
        Assert.Equal(
            RunIdentity.ComputeApprovalHash(
                blob, 1, run.binding.evidenceSha256, "assessment-v1", "snap-test",
                RunIdentity.Fingerprint(run.binding.registrationSha256, run.binding.artefactsSha256!)),
            run.binding.approvalHash);
        Assert.True(ApprovalBinding.Holds(run, Registered, []));

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("An approval counts only from Awaiting approval.", comment);
        Assert.Contains($"(approval hash {run.binding.approvalHash})", comment);
    }

    [Fact]
    public async Task An_assessment_the_spoke_made_is_approved_through_the_hub()
    {
        var run = await AssessAsync();
        var revision = _gate.Save("Approved", Reviewer);

        var result = await _processor.HandleAsync(Event("Approved", Awaiting, revision, "delivery-approve"), CancellationToken.None);

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var approved = _runs.Records[run.id];
        Assert.Equal(RunState.Approved.ToString(), approved.state);
        Assert.Equal(run.binding!.approvalHash, approved.decision!.approvalHash);
        Assert.Equal(approved.findings!.Count, Chunks.Count); // the findings are still on the record
        var fields = Assert.Single(_gate.Approvals);
        Assert.Equal(run.id, fields.RunId);
        Assert.Equal("snap-test", fields.SnapshotId);
        Assert.Equal(EvidenceAt + Assert.Single(_evidence.Saved).Key, fields.Artifact);
        Assert.Equal("R. Reviewer", fields.ApprovedBy);
        Assert.Equal("Approved", _gate.State);
    }

    [Fact]
    public async Task An_edit_between_the_assessment_and_the_approval_voids_the_approval()
    {
        var run = await AssessAsync();
        _gate.Card = Registered with { Description = "Error rates are sampled quarterly. Drift is measured monthly." };
        var revision = _gate.Save("Approved", Reviewer);

        var result = await _processor.HandleAsync(Event("Approved", Awaiting, revision, "delivery-approve"), CancellationToken.None);

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[run.id].state);
        Assert.Empty(_gate.Approvals);
        Assert.Equal("New", _gate.State);
        Assert.Contains("The registration was changed after it was assessed", _gate.Comments[^1]);
    }

    [Fact]
    public async Task After_a_void_approval_a_new_assessment_of_the_edited_card_can_be_approved()
    {
        await AssessAsync();
        var edited = Registered with { Description = "Error rates are sampled quarterly. Drift is measured monthly." };
        _gate.Card = edited;
        var approval = _gate.Save("Approved", Reviewer);
        await _processor.HandleAsync(Event("Approved", Awaiting, approval, "delivery-approve"), CancellationToken.None); // void, back to New

        // The reviewer starts over: Drafting again, at a new revision, so a new run.
        var drafting = _gate.Save("Drafting", Reviewer);
        var assessed = await _processor.HandleAsync(Event("Drafting", "New", drafting, "delivery-assess-2"), CancellationToken.None);
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, kind: "");
        var second = _gate.Save("Approved", Reviewer);
        var result = await _processor.HandleAsync(Event("Approved", Awaiting, second, "delivery-approve-2"), CancellationToken.None);

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(assessed.RunId, result.RunId);
        var approved = _runs.Records[assessed.RunId!];
        Assert.Equal(ApprovalBinding.RegistrationSha256(edited), approved.binding!.registrationSha256);
        Assert.Equal(RunState.Approved.ToString(), approved.state);
        Assert.Equal(2, _runs.Records.Count);
    }

    // ---- The files attached to the card (essential outcome 4D) ----

    private const string ReportId = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string OtherId = "d3cbc148-a333-487c-91f7-16b0a75f6407";
    private static readonly byte[] ReportBytes = System.Text.Encoding.UTF8.GetBytes("The impact assessment of March.");

    private static CardAttachment Attachment(string id, string name) =>
        new(id, name, null, "", Reviewer, "aad", new DateTimeOffset(2026, 11, 12, 14, 5, 0, TimeSpan.Zero), 19);

    /// <summary>A card that holds one file since revision 19, assessed at revision 21.</summary>
    private async Task<RunRecord> AssessWithAFileAsync()
    {
        _gate.Files[ReportId] = ReportBytes;
        _gate.Files[OtherId] = System.Text.Encoding.UTF8.GetBytes("Another file.");
        _gate.Attachments[19] = [Attachment(ReportId, "impact-assessment.md")];
        return await AssessAsync();
    }

    private async Task<HubResult> ApproveAsync()
    {
        var revision = _gate.Save("Approved", Reviewer);
        return await _processor.HandleAsync(Event("Approved", Awaiting, revision, "delivery-approve"), CancellationToken.None);
    }

    [Fact]
    public async Task The_files_of_the_card_are_kept_and_the_approval_is_bound_to_them()
    {
        var run = await AssessWithAFileAsync();

        var sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(ReportBytes)).ToLowerInvariant();
        var artefact = Assert.Single(run.artefacts!);
        Assert.Equal((ReportId, "impact-assessment.md", sha, EvidenceAt + "artefacts/" + sha), (artefact.attachmentId, artefact.name, artefact.sha256, artefact.copy));
        Assert.Equal((Reviewer, 19), (artefact.attachedBy, artefact.attachedAtRevision));
        Assert.Equal(ReportBytes, _evidence.Bytes["artefacts/" + sha]);
        Assert.Equal(RunIdentity.Fingerprint(ReportId, "impact-assessment.md", sha), run.binding!.artefactsSha256);
        Assert.Equal(
            RunIdentity.ComputeApprovalHash(
                run.evidenceBlob!, 1, run.binding.evidenceSha256, "assessment-v1", "snap-test",
                RunIdentity.Fingerprint(run.binding.registrationSha256, run.binding.artefactsSha256!)),
            run.binding.approvalHash);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("1 file(s) were attached to this card when it was assessed.", comment);
        Assert.Contains($"<li>impact-assessment.md, {ReportBytes.Length} bytes, attached by R. Reviewer on 12 Nov 2026, 14:05 UTC; SHA-256 {sha[..12]}</li>", comment);
        Assert.Contains("It binds to these findings and to the registration as it was assessed and to the files attached to the card", comment);
        Assert.Contains("If the registration is edited first, or a file is added, replaced or taken away, the approval does not count", comment);
    }

    [Fact]
    public async Task The_note_of_an_approval_says_that_it_covers_the_files_when_the_binding_does()
    {
        // Seen live on 11 November: the hash of the approval covered the file of card 6, and the
        // note of the approval named the registration alone.
        await AssessWithAFileAsync();

        await ApproveAsync();

        var note = _gate.Comments[^1];
        Assert.StartsWith("Gatehouse recorded this approval.", note);
        Assert.Contains("to the registration as it was assessed and to the 1 file(s) attached to the card. Approval hash ", note);
        Assert.Contains(
            "If the registration changes, or a file is added, replaced or taken away, this approval no longer covers the system: move the card to Drafting to assess it again.",
            note);
    }

    [Fact]
    public async Task The_note_of_an_approval_of_a_card_without_files_says_that_none_was_attached()
    {
        // The binding covers the files also when there is none: a file added later voids the approval.
        await AssessAsync();

        await ApproveAsync();

        var note = _gate.Comments[^1];
        Assert.Contains("to the registration as it was assessed and to the card holding no file. Approval hash ", note);
        Assert.Contains("If the registration changes, or a file is added, replaced or taken away, this approval no longer covers the system", note);
    }

    [Fact]
    public async Task An_approval_counts_when_the_files_are_the_ones_that_were_assessed()
    {
        var run = await AssessWithAFileAsync();

        var result = await ApproveAsync();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal(RunState.Approved.ToString(), _runs.Records[run.id].state);
        // The files were asked for at the revision that was assessed and at the one that was approved:
        // 22 is the move the hub made, 23 the same move as the test writes it, 24 the approval.
        Assert.Equal([21, 24], _gate.AttachmentsAsked);
        Assert.Single(_gate.Downloads); // an approval downloads nothing
    }

    [Theory]
    [InlineData("added")]
    [InlineData("taken away")]
    [InlineData("replaced")]
    [InlineData("renamed")]
    public async Task A_file_that_is_added_taken_away_replaced_or_renamed_after_the_assessment_voids_the_approval(string change)
    {
        var run = await AssessWithAFileAsync();
        _gate.Attachments[22] = change switch
        {
            "added" => [Attachment(ReportId, "impact-assessment.md"), Attachment(OtherId, "more.md")],
            "taken away" => [],
            "replaced" => [Attachment(OtherId, "impact-assessment.md")],
            _ => [Attachment(ReportId, "impact assessment (final).md")],
        };

        var result = await ApproveAsync();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Equal(RunState.Superseded.ToString(), _runs.Records[run.id].state);
        Assert.Empty(_gate.Approvals);
        Assert.Equal("New", _gate.State);
        Assert.Contains("The files attached to the card were changed after it was assessed: revision 21 was assessed and revision 24 was approved.", _gate.Comments[^1]);
        Assert.DoesNotContain("The registration was changed", _gate.Comments[^1]);
    }

    [Fact]
    public async Task An_edit_of_the_registration_is_still_named_as_such_when_the_card_holds_files()
    {
        await AssessWithAFileAsync();
        _gate.Card = Registered with { Description = "Error rates are sampled quarterly. Drift is measured monthly." };

        var result = await ApproveAsync();

        Assert.Equal(HubOutcome.DecisionVoid, result.Outcome);
        Assert.Contains("The registration was changed after it was assessed", _gate.Comments[^1]);
    }

    [Fact]
    public async Task A_run_that_was_bound_before_files_were_collected_is_approved_on_its_registration_alone()
    {
        // A record of an earlier build: no list of files, and a binding without their fingerprint.
        var run = await AssessWithAFileAsync();
        var old = run with
        {
            artefacts = null,
            binding = ApprovalBinding.Of(run, Registered, null, run.evidenceBlob!, run.binding!.evidenceSha256, "snap-test"),
        };
        _runs.Records[run.id] = old;
        Assert.Null(old.binding!.artefactsSha256);
        Assert.Equal(
            RunIdentity.ComputeApprovalHash(run.evidenceBlob!, 1, old.binding.evidenceSha256, "assessment-v1", "snap-test", old.binding.registrationSha256),
            old.binding.approvalHash);
        _gate.Attachments[22] = []; // the file went away, and this run never knew of it

        var result = await ApproveAsync();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Equal([21], _gate.AttachmentsAsked); // not asked for at the approval
        // And the note of such an approval does not speak of files it does not cover.
        var note = _gate.Comments[^1];
        Assert.Contains("and to the registration as it was assessed. Approval hash ", note);
        Assert.Contains("If the registration changes, this approval no longer covers the system", note);
        Assert.DoesNotContain("file", note[note.IndexOf("and to the registration", StringComparison.Ordinal)..]);
    }
}
