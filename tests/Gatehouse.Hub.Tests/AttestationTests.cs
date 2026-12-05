using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// Attestations at an assessment (essential outcome 4D; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.9). An attestation is the word of a person
/// about one requirement. The file says what is attested and until when. The card says who
/// attached it, when, and at which revision: that is who attests, and on which registration.
/// The hub reads its own copy, says whether the attestation counts and why not, and shows it
/// where a reviewer decides. No model reads it, and it changes no result by itself.
/// </summary>
public class AttestationTests
{
    private const string A = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string B = "d3cbc148-a333-487c-91f7-16b0a75f6407";
    private const string At = "https://gatehouseevidence.invalid/evidence/";
    private const string People = "ai-strategy/people/v3";
    private const string Said = "A staff member decides every refusal. The procedure of 2 November 2026 says so.";

    private static readonly RequestedByDoc Owner = new("id-owner", "O. Owner");
    private static readonly RequestedByDoc Officer = new("id-officer", "P. Officer");
    private static readonly DateTimeOffset Attached = new(2026, 11, 11, 14, 5, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Made = new(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "AI Strategy", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    /// <summary>What a person wrote in the file. The card of these tests is work item 5.</summary>
    private static string Text(string requirement = People, string statement = Said, string validUntil = "2027-05-11", long system = 5) =>
        JsonSerializer.Serialize(new { system, requirement, statement, validUntil });

    private static RunRecord Run(EvaluationDoc? evaluation = null) => new(
        RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
        "Preparing", "evt-1", null, Made, Made, evaluation: evaluation);

    private static string FindingOf(RunRecord run, string requirement = People) => AssessmentSpoke.FindingId(run.id, requirement);

    private static IReadOnlyDictionary<string, string> Judged(RunRecord run, params string[] requirements) =>
        (requirements.Length == 0 ? new[] { People } : requirements).ToDictionary(id => id, id => FindingOf(run, id), StringComparer.Ordinal);

    /// <summary>A file of the card as the hub collected it, with its copy in the store.</summary>
    private static ArtefactDoc Kept(
        FakeEvidenceStore evidence, string id, string name, string content,
        RequestedByDoc? by = null, DateTimeOffset? at = null, int? revision = 2, bool nobody = false)
    {
        var bytes = Bytes(content);
        evidence.Bytes[ArtefactDesk.BlobName(Sha(bytes))] = bytes;
        return new ArtefactDoc(
            id, name, bytes.Length, Sha(bytes), At + ArtefactDesk.BlobName(Sha(bytes)),
            nobody ? null : by ?? Owner, nobody ? null : "aad", at ?? Attached, revision, null, null);
    }

    private static Task<IReadOnlyList<AttestationDoc>> Read(
        FakeEvidenceStore evidence, IReadOnlyList<ArtefactDoc> artefacts,
        FakeWorkItemGate? gate = null, RunRecord? run = null, IReadOnlyDictionary<string, string>? judged = null)
    {
        run ??= Run();
        return new AttestationDesk(gate ?? new FakeWorkItemGate(Registered), evidence)
            .ReadAsync(run, Registered, artefacts, judged ?? Judged(run), CancellationToken.None);
    }

    // ---- The desk ----

    [Fact]
    public async Task An_attestation_counts_for_the_person_who_attached_it_on_the_registration_as_it_stood_then()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var file = Kept(evidence, A, "people.attestation.json", Text());
        var run = Run();

        var attestation = Assert.Single(await Read(evidence, [file], gate, run));

        Assert.Equal(
            new AttestationDoc(
                A, "people.attestation.json", file.sha256, People, Said, "2027-05-11",
                Owner, "aad", Attached, 2, FindingOf(run), null),
            attestation);
        // The hub reads its own copy by the hash of the file, and the card as it stood at the
        // revision the file was attached, to hold the registration of that day against this one.
        Assert.Equal([ArtefactDesk.BlobName(file.sha256!)], evidence.BytesReads);
        Assert.Equal([2], gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task A_file_that_is_not_an_attestation_is_not_read_and_not_listed()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);

        var attestations = await Read(
            evidence,
            [Kept(evidence, A, "impact-assessment.md", Text()), Kept(evidence, B, "screener.measures.json", Text())],
            gate);

        Assert.Empty(attestations);
        Assert.Empty(evidence.BytesReads);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task A_file_the_hub_holds_no_copy_of_does_not_count_and_says_why()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var large = new ArtefactDoc(A, "people.attestation.json", 99_000_000, null, null, Owner, "aad", Attached, 2, null, ArtefactDesk.TooLarge(10));

        var attestation = Assert.Single(await Read(evidence, [large]));

        Assert.Equal(
            new AttestationDoc(A, "people.attestation.json", null, null, null, null, Owner, "aad", Attached, 2, null,
                "The hub holds no copy of this file, so it was not read. The file is larger than the limit for one file (10 bytes)."),
            attestation);
        Assert.Empty(evidence.BytesReads);
    }

    [Fact]
    public async Task A_copy_that_does_not_have_the_hash_of_its_name_stops_the_run()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "people.attestation.json", Text());
        evidence.Bytes[ArtefactDesk.BlobName(file.sha256!)] = Bytes(Text(statement: "Another statement."));

        var stopped = await Assert.ThrowsAsync<InvalidOperationException>(() => Read(evidence, [file]));

        Assert.Contains("A copy that does not have the hash of its name is never read", stopped.Message);
    }

    [Fact]
    public async Task A_file_that_is_not_the_shape_of_an_attestation_does_not_count_and_says_why()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var file = Kept(evidence, A, "people.attestation.json", """{"system":5,"requirement":"ai-strategy/people/v3","statement":"s","validUntil":"2027-05-11","attestedBy":"The Deputy Minister"}""");

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        Assert.Equal(
            new AttestationDoc(A, "people.attestation.json", file.sha256, null, null, null, Owner, "aad", Attached, 2, null,
                "It has a part the hub does not know: attestedBy."),
            attestation);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, true)]
    public async Task An_attestation_that_the_card_names_nobody_for_does_not_count(bool nobody, bool noMoment, bool noRevision)
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var file = Kept(evidence, A, "people.attestation.json", Text(), nobody: nobody, revision: noRevision ? null : 2);
        if (noMoment)
        {
            file = file with { attachedAt = null };
        }

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        // What the file says is kept. It stands for nobody, so it does not count.
        Assert.Equal((People, Said, "2027-05-11"), (attestation.requirement, attestation.statement, attestation.validUntil));
        Assert.Equal(AttestationDesk.Nobody, attestation.notCounted);
        Assert.Equal(
            "The history of the card does not say who attached this file, or when. " +
            "An attestation is the word of a named person on a day, so this one does not count.",
            AttestationDesk.Nobody);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task The_identity_of_gatehouse_cannot_attest()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var file = Kept(evidence, A, "people.attestation.json", Text(), by: new RequestedByDoc("id-hub", "GatehouseID"));

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        Assert.Equal("The file was attached by Gatehouse's own identity. Only a person attests.", attestation.notCounted);
        Assert.Equal(AttestationDesk.ByGatehouse, attestation.notCounted);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task An_attestation_that_names_another_system_does_not_count_on_this_card()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        // Written for card 14 and attached to card 5.
        var file = Kept(evidence, A, "people.attestation.json", Text(system: 14));

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        Assert.Equal(
            "It is about work item 14, and this is the card of work item 5. An attestation counts only on the card of the system it names.",
            attestation.notCounted);
        // What it says is kept, and it stands beside no finding of this system.
        Assert.Equal((People, Said), (attestation.requirement, attestation.statement));
        Assert.Null(attestation.findingId);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task A_revision_that_is_not_one_of_the_card_names_nobody()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        // Revision 0 asked of the card would give the card as it stands now, not as it stood.
        var file = Kept(evidence, A, "people.attestation.json", Text(), revision: 0);

        Assert.Equal(AttestationDesk.Nobody, Assert.Single(await Read(evidence, [file], gate)).notCounted);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task An_attestation_for_a_requirement_the_assessment_did_not_judge_does_not_count()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var file = Kept(evidence, A, "notice.attestation.json", Text("directive-on-automated-decision-making/6-2-1/v2"));

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        Assert.Null(attestation.findingId);
        Assert.Equal(
            "This assessment judged no requirement with the id directive-on-automated-decision-making/6-2-1/v2. " +
            "The id of a requirement is on its finding.",
            attestation.notCounted);
        Assert.Empty(gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task An_attestation_about_another_wording_of_the_requirement_does_not_count_and_names_the_one_that_was_judged()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "people.attestation.json", Text("ai-strategy/people/v2"));

        var attestation = Assert.Single(await Read(evidence, [file]));

        Assert.Null(attestation.findingId);
        Assert.Equal(
            "It is about ai-strategy/people/v2, and this assessment judged ai-strategy/people/v3: the wording of the requirement changed. " +
            "To attest to the requirement as it is worded now, attach the statement again, with that id.",
            attestation.notCounted);
    }

    [Theory]
    [InlineData("2027-11-12", true)]
    [InlineData("2027-11-13", false)]
    public async Task An_attestation_holds_for_a_year_at_most_from_the_day_it_was_attached(string validUntil, bool counts)
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "people.attestation.json", Text(validUntil: validUntil));

        var attestation = Assert.Single(await Read(evidence, [file]));

        Assert.Equal(
            counts
                ? null
                : "It says it holds until 2027-11-13, more than 366 days after it was attached on 2026-11-11. " +
                  "An attestation holds for a year at most. After that a person attests again.",
            attestation.notCounted);
    }

    [Fact]
    public async Task The_day_a_file_was_attached_is_its_day_in_UTC()
    {
        var evidence = new FakeEvidenceStore { At = At };
        // Half past eleven at night on 10 November in Ottawa is 11 November in UTC.
        var late = new DateTimeOffset(2026, 11, 10, 23, 30, 0, TimeSpan.FromHours(-5));
        var file = Kept(evidence, A, "people.attestation.json", Text(validUntil: "2027-11-12"), at: late);

        Assert.Null(Assert.Single(await Read(evidence, [file])).notCounted);
    }

    [Theory]
    [InlineData("2026-11-11", true)]
    [InlineData("2026-11-10", false)]
    public async Task An_attestation_counts_until_the_last_day_it_names(string validUntil, bool counts)
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "people.attestation.json", Text(validUntil: validUntil), at: Attached.AddDays(-30));

        var attestation = Assert.Single(await Read(evidence, [file]));

        Assert.Equal(counts ? null : "It held until 2026-11-10, and the system was assessed on 2026-11-11.", attestation.notCounted);
    }

    [Fact]
    public async Task The_day_of_the_assessment_is_the_day_the_run_was_made()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "people.attestation.json", Text(validUntil: "2026-11-11"));
        // A run made on 11 November and taken up again days later gives the same answer.
        var resumed = Run() with { updatedAt = Made.AddDays(9) };

        Assert.Null(Assert.Single(await Read(evidence, [file], run: resumed)).notCounted);
    }

    [Fact]
    public async Task An_attestation_made_on_another_registration_does_not_count()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        // The card said something else at revision 1, when the file was attached.
        gate.Save("New", Owner, revision: 1, registration: Registered with { Description = "The screener refuses on its own." });
        gate.Save("Drafting", Owner, revision: 2);
        var file = Kept(evidence, A, "people.attestation.json", Text(), revision: 1);

        var attestation = Assert.Single(await Read(evidence, [file], gate));

        Assert.Equal(FindingOf(Run()), attestation.findingId);
        Assert.Equal(
            "The registration was changed after this file was attached, at revision 1 of the card. " +
            "An attestation is about the system as it was described on that day. " +
            "To attest to the system as it is described now, attach the statement again.",
            attestation.notCounted);
        Assert.Equal([1], gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task A_card_that_changed_only_outside_its_registration_keeps_its_attestations()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        // The same six fields, another state and another tag.
        gate.Save("New", Owner, revision: 1, registration: Registered with { Tags = "library" });
        gate.Save("Drafting", Owner, revision: 2);
        var file = Kept(evidence, A, "people.attestation.json", Text(), revision: 1);

        Assert.Null(Assert.Single(await Read(evidence, [file], gate)).notCounted);
    }

    [Fact]
    public async Task Two_people_can_attest_to_one_requirement_and_the_card_is_asked_once_for_each_revision()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        var first = Kept(evidence, A, "people-owner.attestation.json", Text());
        var second = Kept(evidence, B, "people-privacy.attestation.json", Text(statement: "The privacy office reviewed the procedure."), by: Officer);

        var attestations = await Read(evidence, [first, second], gate);

        Assert.Equal(
            [("people-owner.attestation.json", "O. Owner", Said), ("people-privacy.attestation.json", "P. Officer", "The privacy office reviewed the procedure.")],
            attestations.Select(one => (one.name, one.by!.name, one.statement)).ToArray());
        Assert.All(attestations, one => Assert.Null(one.notCounted));
        Assert.Equal([2], gate.CardRevisionsAsked);
    }

    [Fact]
    public async Task The_first_reason_that_holds_is_the_one_that_is_said()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var gate = new FakeWorkItemGate(Registered);
        gate.Save("New", Owner, revision: 1, registration: Registered with { Title = "Another title" });
        gate.Save("Drafting", Owner, revision: 2);

        // Another system, a requirement that was not judged, and the rest: the system first.
        var other = Kept(evidence, "o", "0.attestation.json", Text("ai-strategy/tools/v1", validUntil: "2029-01-01", system: 14), revision: 1);
        // Not judged, held too long, ended, and on another registration: the requirement first.
        var all = Kept(evidence, A, "a.attestation.json", Text("ai-strategy/tools/v1", validUntil: "2029-01-01"), revision: 1);
        // Held too long and on another registration: the length first.
        var tooLong = Kept(evidence, B, "b.attestation.json", Text(validUntil: "2029-01-01"), revision: 1);
        // Ended and on another registration: the end first.
        var ended = Kept(evidence, "c", "c.attestation.json", Text(validUntil: "2026-01-01"), at: Attached.AddDays(-400), revision: 1);

        var attestations = await Read(evidence, [other, all, tooLong, ended], gate);

        Assert.StartsWith("It is about work item 14", attestations[0].notCounted);
        Assert.StartsWith("This assessment judged no requirement", attestations[1].notCounted);
        Assert.StartsWith("It says it holds until 2029-01-01", attestations[2].notCounted);
        Assert.StartsWith("It held until 2026-01-01", attestations[3].notCounted);
        // The card is asked only for an attestation that got that far.
        Assert.Empty(gate.CardRevisionsAsked);
    }

    // ---- After the assessment ----

    [Fact]
    public void The_attestations_that_ended_are_the_ones_that_counted_and_whose_last_day_has_passed()
    {
        var run = Run() with
        {
            attestations =
            [
                Counted(name: "ended.attestation.json") with { requirement = "ai-strategy/tools/v1", validUntil = "2026-11-30" },
                Counted(name: "last-day.attestation.json") with { validUntil = "2026-12-01" },
                Counted(name: "holds.attestation.json") with { validUntil = "2027-05-11" },
                Counted(name: "never-counted.attestation.json") with { validUntil = "2026-01-01", notCounted = "It held until 2026-01-01, and the system was assessed on 2026-11-11." },
                Counted(name: "not-read.attestation.json") with { requirement = null, statement = null, validUntil = null, notCounted = "It is not a JSON object." },
            ],
        };

        var ended = AttestationDesk.EndedBy(run, new DateOnly(2026, 12, 1));

        // The last day itself still holds. One that never counted was never part of what was shown as counting.
        Assert.Equal(["ended.attestation.json"], ended.Select(one => one.name).ToArray());
        Assert.Equal("the one for ai-strategy/tools/v1 held until 2026-11-30", AttestationDesk.InWords(ended));
        Assert.Equal(
            ["ended.attestation.json", "last-day.attestation.json"],
            AttestationDesk.EndedBy(run, new DateOnly(2026, 12, 2)).Select(one => one.name).ToArray());
        Assert.Empty(AttestationDesk.EndedBy(run, new DateOnly(2026, 11, 30)));
        // A record from before attestations were read holds none.
        Assert.Empty(AttestationDesk.EndedBy(Run(), new DateOnly(2099, 1, 1)));
    }

    [Fact]
    public void An_attestation_that_counted_and_names_no_day_that_can_be_read_is_taken_as_ended()
    {
        var run = Run() with { attestations = [Counted() with { validUntil = "soon" }, Counted(name: "b.attestation.json") with { validUntil = null }] };

        Assert.Equal(2, AttestationDesk.EndedBy(run, new DateOnly(2026, 11, 11)).Count);
    }

    [Fact]
    public void Several_attestations_that_ended_are_said_in_the_order_of_the_record()
    {
        AttestationDoc[] ended =
        [
            Counted() with { requirement = "ai-strategy/people/v3", validUntil = "2026-11-30" },
            Counted() with { requirement = "directive-on-automated-decision-making/6-3-12/v1", validUntil = "2026-11-28" },
        ];

        Assert.Equal(
            "the one for ai-strategy/people/v3 held until 2026-11-30, the one for directive-on-automated-decision-making/6-3-12/v1 held until 2026-11-28",
            AttestationDesk.InWords(ended));
    }

    // ---- The spoke ----

    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new(People, "AI Strategy", "Approach > People", 3,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
    ];

    private static AssessmentSpoke Spoke(
        FakeRunStore runs, FakeWorkItemGate gate, FakeEvidenceStore evidence, FakeTraceabilityStore timeline, string result = "unable to determine") =>
        new(
            runs, gate,
            new FakeJudge(_ => result == "met"
                ? FakeJudge.Answer("met", "\"A staff member makes every refusal decision.\"", "high", "A person decides.")
                : FakeJudge.Answer(result, "", "medium", "The registration does not say who answers for the decision.")),
            evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(timeline), NullLogger<AssessmentSpoke>.Instance);

    private static (FakeWorkItemGate Gate, FakeEvidenceStore Evidence) Card(params (string Id, string Name, string Content)[] files)
    {
        var gate = new FakeWorkItemGate(Registered);
        gate.Attachments[1] = [.. files.Select(file => new CardAttachment(file.Id, file.Name, null, "", Owner, "aad", Attached, 1))];
        foreach (var file in files)
        {
            gate.Files[file.Id] = Bytes(file.Content);
        }

        return (gate, new FakeEvidenceStore { At = At });
    }

    private static RunRecord NewRun(FakeRunStore runs, EvaluationDoc? evaluation = null)
    {
        var record = Run(evaluation);
        runs.Records[record.id] = record;
        return record;
    }

    [Fact]
    public async Task An_assessment_reads_the_attestations_of_the_card_and_writes_them_everywhere()
    {
        // The gate gives the files of a card in the order of their names.
        var (gate, evidence) = Card((B, "old.attestation.json", Text(validUntil: "2026-01-01")), (A, "people.attestation.json", Text()));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        // On the record, in the order of the files of the card.
        var record = runs.Records[run.id];
        var attestations = record.attestations!;
        Assert.Equal(["old.attestation.json", "people.attestation.json"], attestations.Select(one => one.name).ToArray());
        var counted = attestations[1];
        Assert.Equal(
            new AttestationDoc(A, "people.attestation.json", Sha(Bytes(Text())), People, Said, "2027-05-11", Owner, "aad", Attached, 1, FindingOf(run), null),
            counted);
        Assert.Equal("It held until 2026-01-01, and the system was assessed on 2026-11-11.", attestations[0].notCounted);

        // The result of the judge is what it was: an attestation changes none.
        Assert.Equal("unable to determine", Assert.Single(record.findings!).result);

        // In the evidence file, which the approval hash covers.
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        var inFile = file.RootElement.GetProperty("attestations");
        Assert.Equal(2, inFile.GetArrayLength());
        Assert.Equal(Said, inFile[1].GetProperty("statement").GetString());
        Assert.Equal("O. Owner", inFile[1].GetProperty("by").GetProperty("name").GetString());
        Assert.Equal(JsonValueKind.Null, inFile[1].GetProperty("notCounted").ValueKind);

        // On the timeline, once, with counts and no word of a statement.
        var entry = Assert.Single(timeline.Actions(HubActions.AttestationsRead));
        Assert.Equal(
            "2 attestation(s) on work item 5 were read: 1 counted and 1 did not, and the run record says why. " +
            "Each is the word of the person who attached it, about one requirement. No model read them, and no result was changed by them.",
            entry.reason);
        Assert.Equal(("2", "1", "1"), (entry.facts!["attestations"], entry.facts["counted"], entry.facts["notCounted"]));
        Assert.DoesNotContain("staff member", JsonSerializer.Serialize(entry));
        Assert.DoesNotContain("O. Owner", JsonSerializer.Serialize(entry.facts));

        // On the card.
        var comment = Assert.Single(gate.Comments);
        Assert.Contains(
            "2 attestation(s) are on this card, and 1 counted. An attestation is the word of the person who attached it, about one requirement. " +
            "The AI did not read it, and no result above was changed by it. " +
            "A reviewer who accepts one gives the finding another result, with the reason, on its Finding work item.",
            comment);
        Assert.Contains("<li>old.attestation.json: does not count. It held until 2026-01-01, and the system was assessed on 2026-11-11.</li>", comment);
        Assert.Contains(
            "<li>AI Strategy: Approach &gt; People (unable to determine). Attested by O. Owner on 11 Nov 2026, 14:05 UTC: " +
            "&quot;A staff member decides every refusal. The procedure of 2 November 2026 says so.&quot; " +
            "It holds until 2027-05-11. From people.attestation.json.</li>",
            comment);

        // On the Finding work item of the requirement, where the reviewer decides.
        var item = Assert.Single(gate.Findings).Draft;
        Assert.Equal(FindingOf(run), item.FindingId);
        Assert.Contains(
            "Attested for this requirement by O. Owner on 11 November 2026 14:05 UTC: " +
            "&quot;A staff member decides every refusal. The procedure of 2 November 2026 says so.&quot; " +
            $"It holds until 2027-05-11. From the file people.attestation.json on the card, SHA-256 {Sha(Bytes(Text()))}.",
            item.DescriptionHtml);
    }

    [Fact]
    public async Task The_judge_never_reads_an_attestation()
    {
        var (gate, evidence) = Card((A, "people.attestation.json", Text()));
        var runs = new FakeRunStore();
        var judge = new FakeJudge(_ => FakeJudge.Answer("unable to determine", "", "medium", "Nothing settles it."));
        var spoke = new AssessmentSpoke(
            runs, gate, judge, evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(new FakeTraceabilityStore()), NullLogger<AssessmentSpoke>.Instance);

        await spoke.AssessAsync(NewRun(runs), CancellationToken.None);

        Assert.NotEmpty(judge.UserMessages);
        Assert.All(judge.UserMessages.Concat(judge.DeveloperMessages).Concat(judge.ScopeMessages), message =>
        {
            Assert.DoesNotContain("procedure of 2 November", message);
            // "ttest" is in every form of the word, with a capital or without.
            Assert.DoesNotContain("ttest", message);
        });
    }

    [Fact]
    public async Task A_card_without_an_attestation_has_an_empty_list_and_no_line()
    {
        var (gate, evidence) = Card((A, "impact-assessment.md", "A note."));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        // The hub looked and found none: an empty list, not a missing one.
        Assert.Empty(runs.Records[run.id].attestations!);
        Assert.Empty(timeline.Actions(HubActions.AttestationsRead));
        Assert.DoesNotContain("ttest", Assert.Single(gate.Comments));
        Assert.DoesNotContain("ttest", Assert.Single(gate.Findings).Draft.DescriptionHtml);
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        Assert.Equal(0, file.RootElement.GetProperty("attestations").GetArrayLength());
    }

    [Fact]
    public async Task An_evaluation_run_reads_no_attestation()
    {
        var (gate, evidence) = Card((A, "people.attestation.json", Text()));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs, new EvaluationDoc("batch-1/5/1"));

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        Assert.Null(runs.Records[run.id].attestations);
        Assert.Empty(evidence.BytesReads);
        Assert.Empty(timeline.Actions(HubActions.AttestationsRead));
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        Assert.Equal(JsonValueKind.Null, file.RootElement.GetProperty("attestations").ValueKind);
    }

    [Fact]
    public async Task A_run_that_is_resumed_gives_the_same_attestations_and_says_it_once_on_the_timeline()
    {
        var (gate, evidence) = Card((A, "people.attestation.json", Text()));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        var spoke = Spoke(runs, gate, evidence, timeline);
        await spoke.AssessAsync(run, CancellationToken.None);
        var first = JsonSerializer.Serialize(runs.Records[run.id].attestations);

        // A crash after the card moved and before the run did.
        runs.Records[run.id] = runs.Records[run.id] with { state = RunState.Drafting.ToString() };
        await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal(first, JsonSerializer.Serialize(runs.Records[run.id].attestations));
        Assert.Single(timeline.Actions(HubActions.AttestationsRead));
        Assert.Single(gate.Findings);
    }

    [Fact]
    public async Task An_attestation_for_a_requirement_that_is_met_is_on_the_card_and_makes_no_work_item()
    {
        var (gate, evidence) = Card((A, "people.attestation.json", Text()));
        var runs = new FakeRunStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, new FakeTraceabilityStore(), result: "met").AssessAsync(run, CancellationToken.None);

        Assert.Empty(gate.Findings);
        Assert.Null(Assert.Single(runs.Records[run.id].attestations!).notCounted);
        Assert.Contains("<li>AI Strategy: Approach &gt; People (met). Attested by O. Owner", Assert.Single(gate.Comments));
    }

    // ---- The card and the work item ----

    private static AttestationDoc Counted(string finding = "finding-people", string statement = Said, string name = "people.attestation.json") => new(
        A, name, new string('f', 64), People, statement, "2027-05-11", new RequestedByDoc("id", "O. <b>Owner</b>"), "aad", Attached, 2, finding, null);

    private static readonly FindingDoc Unable = new(
        "finding-people", People, "AI Strategy", "Approach > People", "https://standards.invalid/ai#people",
        "unable to determine", "", "medium", "The registration does not say who answers for the decision.", null);

    [Fact]
    public void Every_text_of_an_attestation_is_encoded_on_the_card()
    {
        var html = AssessmentSummary.Attestations(
            [
                Counted(statement: "<script>alert(1)</script>", name: "<i>people</i>.attestation.json"),
                Counted() with { name = "<u>x</u>.attestation.json", notCounted = "It has a part the hub does not know: <b>." },
            ],
            [Unable]);

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<u>", html);
        Assert.DoesNotContain("<b>", html);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html);
        Assert.Contains("Attested by O. &lt;b&gt;Owner&lt;/b&gt;", html);
        Assert.Contains("From &lt;i&gt;people&lt;/i&gt;.attestation.json.", html);
        Assert.Contains("<li>&lt;u&gt;x&lt;/u&gt;.attestation.json: does not count. It has a part the hub does not know: &lt;b&gt;.</li>", html);
    }

    [Fact]
    public void The_card_lists_ten_attestations_and_says_how_many_more_the_record_names()
    {
        AttestationDoc[] many = [.. Enumerable.Range(1, 12).Select(number => Counted(name: $"n{number:00}.attestation.json"))];

        var html = AssessmentSummary.Attestations(many, [Unable]);

        Assert.StartsWith("12 attestation(s) are on this card, and 12 counted.", html);
        Assert.Equal(AssessmentSummary.AttestationLines, html.Split("<li>").Length - 1);
        Assert.Contains("n10.attestation.json", html);
        Assert.DoesNotContain("n11.attestation.json", html);
        Assert.EndsWith("</ul>The run record names the other 2.", html);
    }

    [Fact]
    public void An_attestation_whose_finding_is_not_among_the_findings_is_named_by_its_requirement()
    {
        var html = AssessmentSummary.Attestations([Counted(finding: "finding-gone")], [Unable]);

        Assert.Contains("<li>ai-strategy/people/v3. Attested by", html);
    }

    [Fact]
    public void The_work_item_of_a_finding_shows_the_attestations_for_its_requirement_and_no_other()
    {
        var run = Run();
        AttestationDoc[] attestations =
        [
            Counted(),
            Counted(statement: "The privacy office <i>reviewed</i> it.") with { by = Officer, name = "<u>privacy</u>.attestation.json" },
            Counted() with { name = "<s>old</s>.attestation.json", notCounted = "It has a part the hub does not know: <b>." },
            Counted(finding: "finding-other", statement: "About another requirement."),
            // Not read: it is about no finding.
            Counted() with { findingId = null, requirement = null, statement = null, validUntil = null, notCounted = "It is not a JSON object." },
        ];

        var draft = FindingDesk.Draft(run, Unable, At + "assessments/run.json", null, attestations);

        var lines = draft.DescriptionHtml.Split("<br>");
        Assert.Equal(
            [
                "Attested for this requirement by O. &lt;b&gt;Owner&lt;/b&gt; on 11 November 2026 14:05 UTC: " +
                "&quot;A staff member decides every refusal. The procedure of 2 November 2026 says so.&quot; " +
                $"It holds until 2027-05-11. From the file people.attestation.json on the card, SHA-256 {new string('f', 64)}.",
                "Attested for this requirement by P. Officer on 11 November 2026 14:05 UTC: &quot;The privacy office &lt;i&gt;reviewed&lt;/i&gt; it.&quot; " +
                $"It holds until 2027-05-11. From the file &lt;u&gt;privacy&lt;/u&gt;.attestation.json on the card, SHA-256 {new string('f', 64)}.",
                "An attestation for this requirement is on the card and does not count (&lt;s&gt;old&lt;/s&gt;.attestation.json): " +
                "It has a part the hub does not know: &lt;b&gt;.",
                "An attestation is the word of a person. The AI did not read it, and the result above does not take it into account. " +
                "If you accept it, that is your decision: set Reviewed Result and give the reason.",
            ],
            lines[3..7]);
        Assert.DoesNotContain("About another requirement.", draft.DescriptionHtml);
        Assert.DoesNotContain("It is not a JSON object.", draft.DescriptionHtml);
        // The rest of the work item is as it was.
        string[] theRest = [.. lines[..3], .. lines[7..]];
        Assert.Equal(FindingDesk.Draft(run, Unable, At + "assessments/run.json", null).DescriptionHtml.Split("<br>"), theRest);
    }

    [Fact]
    public void The_work_item_shows_five_attestations_and_says_how_many_more_the_record_names()
    {
        AttestationDoc[] many = [.. Enumerable.Range(1, 7).Select(number => Counted(name: $"n{number}.attestation.json"))];

        var lines = FindingDesk.Draft(Run(), Unable, At + "assessments/run.json", null, many).DescriptionHtml.Split("<br>");

        Assert.Equal(FindingDesk.AttestationLines, lines.Count(line => line.StartsWith("Attested for this requirement", StringComparison.Ordinal)));
        Assert.Contains(lines, line => line.Contains("n5.attestation.json", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("n6.attestation.json", StringComparison.Ordinal));
        Assert.Equal("The run record names 2 more attestation(s) for this requirement.", lines[3 + FindingDesk.AttestationLines]);
    }

    [Fact]
    public void A_work_item_with_only_attestations_that_do_not_count_does_not_ask_the_reviewer_to_accept_one()
    {
        var draft = FindingDesk.Draft(
            Run(), Unable, At + "assessments/run.json", null,
            [Counted() with { notCounted = "It held until 2026-01-01, and the system was assessed on 2026-11-11." }]);

        Assert.Contains("An attestation for this requirement is on the card and does not count (people.attestation.json)", draft.DescriptionHtml);
        Assert.DoesNotContain("If you accept it", draft.DescriptionHtml);
    }

    // ---- The timeline ----

    [Theory]
    [InlineData(1, 0, "1 attestation(s) on work item 5 were read: 1 counted. ")]
    [InlineData(0, 2, "2 attestation(s) on work item 5 were read: 0 counted and 2 did not, and the run record says why. ")]
    public async Task The_timeline_says_how_many_attestations_count(int counted, int not, string start)
    {
        var timeline = new FakeTraceabilityStore();
        AttestationDoc[] attestations =
        [
            .. Enumerable.Range(0, counted).Select(_ => Counted()),
            .. Enumerable.Range(0, not).Select(_ => Counted() with { notCounted = "It is not a JSON object." }),
        ];

        await new HubAudit(timeline).AttestationsReadAsync(Run(), attestations, CancellationToken.None);

        var entry = Assert.Single(timeline.Actions(HubActions.AttestationsRead));
        Assert.Equal(
            start + "Each is the word of the person who attached it, about one requirement. No model read them, and no result was changed by them.",
            entry.reason);
        Assert.Equal(
            ((counted + not).ToString(), counted.ToString(), not.ToString()),
            (entry.facts!["attestations"], entry.facts["counted"], entry.facts["notCounted"]));
    }
}
