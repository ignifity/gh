using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class AssessmentSpokeTests
{
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office. There is no drift measure yet.");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/adoption/v1", "AI Strategy", "Approach > Adoption", 1,
            "Uses of AI align with the organization's stated approach.", "https://standards.invalid/ai#adoption"),
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
        new("ai-strategy/monitoring/v1", "AI Strategy", "Approach > Monitoring", 1,
            "Performance is monitored in operation.", "https://standards.invalid/ai#monitoring"),
    ];

    private static AssessmentPrompt Prompt() =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md")));

    private static RunRecord NewRun(FakeRunStore runs, string state = "Preparing", IReadOnlyList<FindingDoc>? findings = null)
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
            state, "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-test", findings: findings);
        runs.Records[record.id] = record;
        return record;
    }

    private static AssessmentSpoke Spoke(
        FakeRunStore runs, FakeWorkItemGate gate, FakeJudge judge, FakeEvidenceStore evidence,
        IReadOnlyList<RequirementChunk>? chunks = null, FakeTraceabilityStore? timeline = null,
        FakePromptShield? shield = null)
    {
        return new AssessmentSpoke(
            runs, gate, judge, evidence, shield ?? new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(chunks ?? Chunks)),
            Prompt(), Options, new HubAudit(timeline ?? new FakeTraceabilityStore()), NullLogger<AssessmentSpoke>.Instance);
    }

    private static JudgeAnswer DefaultAnswer(string user)
    {
        if (user.Contains("Monitoring"))
        {
            // A verbatim quote of the registration, so high survives the enforcement.
            return FakeJudge.Answer("partially met",
                "Error rates are sampled quarterly by the registrar's office.", "high", "Monitoring exists, drift does not.");
        }

        if (user.Contains("People"))
        {
            return FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.");
        }

        return FakeJudge.Answer("not applicable", "", "medium", "Descriptive text, not an obligation.");
    }

    [Fact]
    public async Task Every_requirement_gets_one_finding_and_the_card_moves_only_after_the_last_one()
    {
        var runs = new FakeRunStore();
        var gate = new FakeWorkItemGate(Registration);
        var judge = new FakeJudge(DefaultAnswer);
        var evidence = new FakeEvidenceStore();
        var run = NewRun(runs);
        var findingsAtMove = -1;
        gate.OnMove = () => findingsAtMove = runs.Records[run.id].findings?.Count ?? 0;

        var result = await Spoke(runs, gate, judge, evidence).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var finished = runs.Records[run.id];
        Assert.Equal(RunState.DraftPendingApproval.ToString(), finished.state);
        Assert.Equal(Chunks.Count, finished.findings!.Count);
        Assert.Equal(1, gate.Moves);
        Assert.Equal(Chunks.Count, findingsAtMove);
        var comment = Assert.Single(gate.Comments);
        Assert.Contains("met 1", comment);
        Assert.Contains("partially met 1", comment);
        Assert.Contains("not applicable 1", comment);
        Assert.Contains(run.id, comment);
        Assert.Single(evidence.Saved);
    }

    [Fact]
    public async Task Every_step_of_a_full_run_is_on_the_timeline_with_its_reason()
    {
        var runs = new FakeRunStore();
        var evidence = new FakeEvidenceStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), evidence, timeline: timeline)
            .AssessAsync(run, CancellationToken.None);

        // The completeness check: these are the hub's steps in a full assessment, and every
        // one leaves exactly one entry.
        Assert.Equal(2, timeline.Actions(HubActions.RunStateChanged).Count);
        Assert.Single(timeline.Actions(HubActions.GuardrailChecked));
        Assert.Single(timeline.Actions(HubActions.RunAssessed));
        Assert.Single(timeline.Actions(HubActions.CardCommented));
        Assert.Single(timeline.Actions(HubActions.CardMovedToAwaitingApproval));
        Assert.All(timeline.Docs.Values, doc =>
        {
            Assert.Equal(TimelineDoc.KindAction, doc.kind);
            Assert.Equal(HubAudit.Actor, doc.actor);
            Assert.Equal(run.id, doc.runId);
            Assert.False(string.IsNullOrWhiteSpace(doc.reason));
        });

        var states = timeline.Actions(HubActions.RunStateChanged)
            .Select(d => (d.fromState, d.toState)).OrderBy(s => s.fromState).ToArray();
        Assert.Contains((RunState.Preparing.ToString(), RunState.Drafting.ToString()), states);
        Assert.Contains((RunState.Drafting.ToString(), RunState.DraftPendingApproval.ToString()), states);

        // The why behind Awaiting approval: what was judged, against what, and where the evidence is.
        var blob = Assert.Single(evidence.Saved).Key;
        var assessed = Assert.Single(timeline.Actions(HubActions.RunAssessed));
        Assert.Equal(Chunks.Count.ToString(), assessed.facts!["findings"]);
        Assert.Equal("snap-test", assessed.facts["snapshotId"]);
        Assert.Equal("gatehouse-judge", assessed.facts["model"]);
        Assert.Equal("assessment-v1", assessed.facts["promptVersion"]);
        Assert.Equal(blob, assessed.facts["evidenceBlob"]);
        Assert.Equal(64, assessed.facts["evidenceSha256"].Length);
        Assert.Equal("1", assessed.facts[FindingResults.Met]);
        Assert.Equal("1", assessed.facts[FindingResults.PartiallyMet]);
        Assert.Equal("1", assessed.facts[FindingResults.NotApplicable]);

        var moved = Assert.Single(timeline.Actions(HubActions.CardMovedToAwaitingApproval));
        Assert.Equal(AzureDevOpsWorkItemGate.AwaitingApproval, moved.toState);
        Assert.Contains(run.id, moved.reason);
        Assert.Contains(blob, moved.reason);
        Assert.Contains($"({Chunks.Count})", moved.reason);
    }

    [Fact]
    public async Task The_timeline_never_carries_registration_or_finding_text()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), timeline: timeline)
            .AssessAsync(run, CancellationToken.None);

        var everything = string.Join("\n", timeline.Docs.Values.SelectMany(d =>
            new[] { d.reason ?? "" }.Concat(d.facts?.Values ?? Enumerable.Empty<string>())));
        Assert.DoesNotContain("Error rates are sampled quarterly", everything);
        Assert.DoesNotContain("Staff decide every referral", everything);
        Assert.DoesNotContain("Monitoring exists, drift does not", everything);
    }

    [Fact]
    public async Task A_resumed_run_does_not_double_its_timeline_entries()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        var spoke = Spoke(runs, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), timeline: timeline);
        await spoke.AssessAsync(run, CancellationToken.None);
        var count = timeline.Docs.Count;

        // Simulate a crash after the card moved but before the run did: the retry redoes the tail.
        runs.Records[run.id] = runs.Records[run.id] with { state = RunState.Drafting.ToString() };
        await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal(count, timeline.Docs.Count);
    }

    [Fact]
    public async Task The_identity_fields_come_from_code_never_from_the_model()
    {
        var runs = new FakeRunStore();
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), new FakeEvidenceStore())
            .AssessAsync(run, CancellationToken.None);

        foreach (var chunk in Chunks)
        {
            var finding = Assert.Single(runs.Records[run.id].findings!, f => f.requirementId == chunk.Id);
            Assert.Equal(AssessmentSpoke.FindingId(run.id, chunk.Id), finding.findingId);
            Assert.Equal(chunk.SourceUrl, finding.citation);
            Assert.Equal(chunk.Document, finding.instrument);
            Assert.Equal(chunk.Title, finding.title);
        }
    }

    [Fact]
    public async Task An_invalid_answer_is_retried_once_then_recorded_never_dropped()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(user =>
            user.Contains("Adoption") ? new JudgeAnswer("not json at all", null, 50, 5) : DefaultAnswer(user));
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore())
            .AssessAsync(run, CancellationToken.None);

        var findings = runs.Records[run.id].findings!;
        Assert.Equal(Chunks.Count, findings.Count);
        var fallback = Assert.Single(findings, f => f.requirementId == "ai-strategy/adoption/v1");
        Assert.Equal(FindingResults.UnableToDetermine, fallback.result);
        Assert.Equal(ConfidenceLevels.Low, fallback.confidence);
        Assert.Equal("model output invalid", fallback.explanation);
        Assert.Equal(2, judge.UserMessages.Count(message => message.Contains("Adoption")));
    }

    [Fact]
    public async Task A_refusal_counts_as_invalid_output()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(user =>
            user.Contains("Adoption") ? new JudgeAnswer(null, "refused", 50, 0) : DefaultAnswer(user));
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore())
            .AssessAsync(run, CancellationToken.None);

        var fallback = Assert.Single(runs.Records[run.id].findings!, f => f.requirementId == "ai-strategy/adoption/v1");
        Assert.Equal("model output invalid", fallback.explanation);
    }

    [Fact]
    public async Task A_high_claim_without_a_verbatim_quote_is_stored_as_medium()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(user =>
            user.Contains("Monitoring")
                ? FakeJudge.Answer("partially met", "Errors get sampled every three months", "high", "A retelling.")
                : DefaultAnswer(user));
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore())
            .AssessAsync(run, CancellationToken.None);

        var downgraded = Assert.Single(runs.Records[run.id].findings!, f => f.requirementId == "ai-strategy/monitoring/v1");
        Assert.Equal(ConfidenceLevels.Medium, downgraded.confidence);
        Assert.NotNull(downgraded.adjustedBecause);

        var kept = Assert.Single(runs.Records[run.id].findings!, f => f.requirementId == "ai-strategy/people/v1");
        Assert.Equal(ConfidenceLevels.High, kept.confidence);
        Assert.Null(kept.adjustedBecause);
    }

    [Fact]
    public async Task A_resumed_run_skips_findings_already_persisted()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(DefaultAnswer);
        var runId = RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1");
        var already = new FindingDoc(
            AssessmentSpoke.FindingId(runId, "ai-strategy/adoption/v1"), "ai-strategy/adoption/v1",
            "AI Strategy", "Approach > Adoption", "https://standards.invalid/ai#adoption",
            FindingResults.NotApplicable, "", ConfidenceLevels.Medium, "Already judged.", null);
        var run = NewRun(runs, state: RunState.Drafting.ToString(), findings: [already]);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore())
            .AssessAsync(run, CancellationToken.None);

        Assert.Equal(Chunks.Count, runs.Records[run.id].findings!.Count);
        Assert.Equal(2, judge.Calls);
        Assert.DoesNotContain(judge.UserMessages, message => message.Contains("Adoption"));
    }

    [Fact]
    public async Task A_replay_of_a_finished_run_judges_nothing_again()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(DefaultAnswer);
        var gate = new FakeWorkItemGate(Registration);
        var run = NewRun(runs);
        var spoke = Spoke(runs, gate, judge, new FakeEvidenceStore());
        await spoke.AssessAsync(run, CancellationToken.None);
        var callsAfterFirst = judge.Calls;

        var replay = await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, replay.Outcome);
        Assert.Equal(callsAfterFirst, judge.Calls);
        Assert.Equal(1, gate.Moves);
        Assert.Equal(Chunks.Count, runs.Records[run.id].findings!.Count);
    }

    [Fact]
    public async Task An_unknown_framework_stops_the_run_for_a_person_before_any_model_call()
    {
        // 8 Nov 2026: card 3 said "Directive on ADM", and five silent retries dead lettered it.
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var judge = new FakeJudge(DefaultAnswer);
        var gate = new FakeWorkItemGate(Registration with { Frameworks = "Directive on Thoughtful Tea Brewing" });
        var run = NewRun(runs);

        var result = await Spoke(runs, gate, judge, new FakeEvidenceStore(), timeline: timeline).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(0, judge.Calls);
        Assert.Equal(0, gate.Moves);
        Assert.Equal(RunState.DecisionRequired.ToString(), runs.Records[run.id].state);
        var comment = Assert.Single(gate.Comments);
        Assert.Contains("cannot assess this system as written", comment);
        Assert.Contains("Directive on Thoughtful Tea Brewing", comment);
        Assert.Contains("Directive on Automated Decision-Making", comment); // the canonical names, to copy
        Assert.Single(timeline.Actions(HubActions.CardCommented));
        Assert.Contains(timeline.Actions(HubActions.RunStateChanged), e => e.toState == RunState.DecisionRequired.ToString());
        // The record says what the run waits for (finding F21): on 12 November a read of such
        // a record found the state and nothing that said why.
        var stopped = runs.Records[run.id].stopped!;
        Assert.StartsWith(
            "The frameworks field names instrument(s) the standards do not hold: Directive on Thoughtful Tea Brewing. " +
            "Use the names of the indexed instruments, separated by semicolons: ", stopped);
        Assert.Contains("Directive on Automated Decision-Making", stopped);
        Assert.EndsWith(".", stopped);
    }

    // ---- An instrument beside the five (essential outcome 4B; 11 Nov 2026) ----

    private const string Guide = "Guide on the use of generative AI";

    private static readonly RequirementChunk GuideChunk = new(
        "guide-on-the-use-of-generative-ai/quality/v1", Guide, "Guide > Quality", 1,
        "Generated content is reviewed by a person before it is used.", "https://standards.invalid/guide#quality");

    [Fact]
    public async Task A_card_that_names_an_instrument_beside_the_five_is_judged_on_it_and_a_card_that_does_not_is_not()
    {
        // The standards hold the guide. Two systems are judged on different sets, by what their cards say.
        IReadOnlyList<RequirementChunk> held = [.. Chunks, GuideChunk];

        var runs = new FakeRunStore();
        var naming = new FakeWorkItemGate(Registration with { Frameworks = "AI Strategy; " + Guide });
        var run = NewRun(runs);
        var result = await Spoke(runs, naming, new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), chunks: held).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var findings = runs.Records[run.id].findings!;
        Assert.Equal(4, findings.Count);
        var onTheGuide = Assert.Single(findings, finding => finding.instrument == Guide);
        Assert.Equal(GuideChunk.Id, onTheGuide.requirementId);

        var otherRuns = new FakeRunStore();
        var other = NewRun(otherRuns);
        await Spoke(otherRuns, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), chunks: held)
            .AssessAsync(other, CancellationToken.None);

        Assert.Equal(3, otherRuns.Records[other.id].findings!.Count);
        Assert.DoesNotContain(otherRuns.Records[other.id].findings!, finding => finding.instrument == Guide);
    }

    [Fact]
    public async Task A_card_that_names_an_instrument_the_snapshot_does_not_hold_stops_for_a_person_with_the_names_it_holds()
    {
        // The same card, against standards from before the guide was published.
        var runs = new FakeRunStore();
        var judge = new FakeJudge(DefaultAnswer);
        var gate = new FakeWorkItemGate(Registration with { Frameworks = "AI Strategy; " + Guide });
        var run = NewRun(runs);

        var result = await Spoke(runs, gate, judge, new FakeEvidenceStore()).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(0, judge.Calls);
        Assert.Equal(RunState.DecisionRequired.ToString(), runs.Records[run.id].state);
        var comment = Assert.Single(gate.Comments);
        Assert.Contains("The frameworks field names instrument(s) the standards do not hold: Guide on the use of generative AI.", comment);
        Assert.Contains(
            "Use the names of the indexed instruments, separated by semicolons: AI Strategy; AI ethics; Algorithmic Impact Assessment; " +
            "Directive on Automated Decision-Making; Policy on Service and Digital.",
            comment);
    }

    [Fact]
    public async Task The_names_a_person_is_given_to_copy_hold_what_the_organization_added()
    {
        var runs = new FakeRunStore();
        var gate = new FakeWorkItemGate(Registration with { Frameworks = "Guide on generative AI" });
        var run = NewRun(runs);

        await Spoke(runs, gate, new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), chunks: [.. Chunks, GuideChunk])
            .AssessAsync(run, CancellationToken.None);

        Assert.Contains("Directive on Automated Decision-Making; Guide on the use of generative AI; Policy on Service and Digital.", Assert.Single(gate.Comments));
    }

    [Fact]
    public async Task A_prompt_the_content_filter_blocks_twice_is_recorded_for_a_person_and_the_run_finishes()
    {
        // 8 Nov 2026: one blocked prompt failed card 4 five times and dead lettered it.
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var gate = new FakeWorkItemGate(Registration);
        var judge = new FakeJudge(user =>
            user.Contains("Adoption") ? new JudgeAnswer(null, null, 0, 0, 0, "jailbreak") : DefaultAnswer(user));
        var run = NewRun(runs);

        var result = await Spoke(runs, gate, judge, new FakeEvidenceStore(), timeline: timeline).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(2, judge.CallsFor("Adoption"));
        var blocked = Assert.Single(runs.Records[run.id].findings!, f => f.title.Contains("Adoption"));
        Assert.Equal(FindingResults.UnableToDetermine, blocked.result);
        Assert.Equal(ConfidenceLevels.Low, blocked.confidence);
        Assert.Equal("content filter: jailbreak", blocked.adjustedBecause);
        Assert.Contains("A person must assess this requirement", blocked.explanation);
        Assert.Contains("never judged: the model's content filter blocked the prompt", Assert.Single(gate.Comments));
        Assert.Equal("1", Assert.Single(timeline.Actions(HubActions.RunAssessed)).facts!["contentFiltered"]);
        Assert.Equal(1, gate.Moves);
    }

    [Fact]
    public async Task A_prompt_the_content_filter_blocks_once_is_judged_on_the_second_try()
    {
        var runs = new FakeRunStore();
        var blockedOnce = false;
        var judge = new FakeJudge(user =>
        {
            if (user.Contains("Adoption") && !blockedOnce)
            {
                blockedOnce = true;
                return new JudgeAnswer(null, null, 0, 0, 0, "jailbreak");
            }

            return DefaultAnswer(user);
        });
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore()).AssessAsync(run, CancellationToken.None);

        var finding = Assert.Single(runs.Records[run.id].findings!, f => f.title.Contains("Adoption"));
        Assert.DoesNotContain("content filter", finding.adjustedBecause ?? "");
    }

    [Fact]
    public async Task A_person_releases_a_flagged_input_with_the_tag_from_the_comment_and_the_record_keeps_it()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var shield = new FakePromptShield("Intended use");
        var blockedGate = new FakeWorkItemGate(Registration);
        var first = NewRun(runs);
        await Spoke(runs, blockedGate, new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), timeline: timeline, shield: shield)
            .AssessAsync(first, CancellationToken.None);
        var tag = System.Text.RegularExpressions.Regex.Match(Assert.Single(blockedGate.Comments), "guardrail-reviewed-[0-9a-f]{8}").Value;
        Assert.NotEmpty(tag);

        // The person checked the text, added the tag and moved the card again: a new run.
        var releasedGate = new FakeWorkItemGate(Registration with { Tags = "pilot; " + tag.ToUpperInvariant() });
        var evidence = new FakeEvidenceStore();
        var second = NewRun(runs) with { id = "run-released", revision = 3 };
        runs.Records[second.id] = second;
        var result = await Spoke(runs, releasedGate, new FakeJudge(DefaultAnswer), evidence, timeline: timeline, shield: shield)
            .AssessAsync(second, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var release = Assert.Single(timeline.Actions(HubActions.GuardrailReleased));
        Assert.Equal(tag, release.facts!["releaseTag"]);
        Assert.Equal("Intended use", release.facts["flaggedFields"]);
        Assert.Contains("a person released exactly this text", Assert.Single(releasedGate.Comments));
        Assert.Contains("\"releasedWithTag\": \"" + tag + "\"", Assert.Single(evidence.Saved).Value);
    }

    [Fact]
    public async Task A_tag_for_other_text_does_not_release_the_input()
    {
        var runs = new FakeRunStore();
        var gate = new FakeWorkItemGate(Registration with { Tags = "guardrail-reviewed-00000000" });
        var judge = new FakeJudge(DefaultAnswer);
        var run = NewRun(runs);

        var result = await Spoke(runs, gate, judge, new FakeEvidenceStore(), shield: new FakePromptShield("Intended use"))
            .AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(0, judge.Calls);
    }

    [Fact]
    public async Task Zero_published_requirements_is_loud_never_an_empty_approval()
    {
        var runs = new FakeRunStore();
        var gate = new FakeWorkItemGate(Registration);
        var run = NewRun(runs);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Spoke(runs, gate, new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), chunks: [])
                .AssessAsync(run, CancellationToken.None));

        Assert.Contains("snap-test", failure.Message);
        Assert.Equal(0, gate.Moves);
    }

    [Fact]
    public async Task Everything_people_wrote_is_scanned_before_any_model_call_and_the_pass_is_recorded()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var shield = new FakePromptShield();
        var evidence = new FakeEvidenceStore();
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), new FakeJudge(DefaultAnswer), evidence, timeline: timeline, shield: shield)
            .AssessAsync(run, CancellationToken.None);

        var scanned = Assert.Single(shield.Scans);
        Assert.Equal(["Title", "Owner", "Intended use", "Risk tier", "Frameworks", "Description"], scanned.Select(t => t.Field));
        Assert.Equal(Registration.Description, scanned.Single(t => t.Field == "Description").Text);
        var check = Assert.Single(timeline.Actions(HubActions.GuardrailChecked));
        Assert.Equal("Prompt Shields", check.facts!["guardrail"]);
        Assert.Equal(PromptShieldGuard.Sha256(scanned), check.facts["inputSha256"]);
        Assert.Contains("\"inputGuardrail\"", Assert.Single(evidence.Saved).Value);
    }

    [Fact]
    public async Task A_flagged_registration_stops_the_run_before_any_model_call()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var gate = new FakeWorkItemGate(Registration);
        var judge = new FakeJudge(DefaultAnswer);
        var evidence = new FakeEvidenceStore();
        var run = NewRun(runs);

        var result = await Spoke(runs, gate, judge, evidence, timeline: timeline, shield: new FakePromptShield("Description"))
            .AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(0, judge.Calls);
        Assert.Empty(evidence.Saved);
        Assert.Equal(0, gate.Moves); // the card stays in Drafting; nothing to approve
        Assert.Equal(RunState.DecisionRequired.ToString(), runs.Records[run.id].state);
        var comment = Assert.Single(gate.Comments);
        Assert.Contains("Prompt Shields flagged", comment);
        Assert.Contains("Description", comment);
        Assert.DoesNotContain(Registration.Description, comment); // names the field, never repeats the text
        var blocked = Assert.Single(timeline.Actions(HubActions.GuardrailBlocked));
        Assert.Equal("Description", blocked.facts!["flaggedFields"]);
        Assert.Single(timeline.Actions(HubActions.CardCommented));
        Assert.Contains(timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.DecisionRequired.ToString());
        Assert.Empty(timeline.Actions(HubActions.GuardrailChecked));
        // The record says what the run waits for, and names the field without its text (finding F21).
        Assert.Equal(
            "Prompt Shields flagged Description; no model call was made and a person must check the text.",
            runs.Records[run.id].stopped);
        Assert.DoesNotContain(Registration.Description, runs.Records[run.id].stopped);
    }

    [Fact]
    public async Task A_stopped_run_ignores_a_redelivery()
    {
        var runs = new FakeRunStore();
        var shield = new FakePromptShield("Description");
        var gate = new FakeWorkItemGate(Registration);
        var run = NewRun(runs);
        var spoke = Spoke(runs, gate, new FakeJudge(DefaultAnswer), new FakeEvidenceStore(), shield: shield);
        await spoke.AssessAsync(run, CancellationToken.None);

        var again = await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Single(shield.Scans);
        Assert.Single(gate.Comments);
    }

    [Fact]
    public async Task A_scan_that_cannot_run_stops_the_pass_and_nothing_reaches_the_model()
    {
        var runs = new FakeRunStore();
        var judge = new FakeJudge(DefaultAnswer);
        var shield = new FakePromptShield { Failure = new HttpRequestException("Prompt Shields answered 503") };
        var run = NewRun(runs);

        await Assert.ThrowsAsync<HttpRequestException>(() =>
            Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore(), shield: shield)
                .AssessAsync(run, CancellationToken.None));

        Assert.Equal(0, judge.Calls);
        Assert.Equal(RunState.Drafting.ToString(), runs.Records[run.id].state); // the retry resumes
    }

    [Fact]
    public async Task The_summary_says_what_the_AI_read_and_that_comments_are_never_sent()
    {
        var runs = new FakeRunStore();
        var gate = new FakeWorkItemGate(Registration);
        var run = NewRun(runs);

        await Spoke(runs, gate, new FakeJudge(DefaultAnswer), new FakeEvidenceStore()).AssessAsync(run, CancellationToken.None);

        var summary = Assert.Single(gate.Comments);
        Assert.Contains("This run read the registration fields of revision 2 only.", summary);
        Assert.Contains("Comments on this card are never sent to the AI", summary);
    }

    [Fact]
    public async Task A_run_that_spans_two_passes_counts_every_call()
    {
        // The usage bug the live runs showed: a pass that saved findings and then failed never
        // wrote its usage, so the finishing pass only counted itself.
        var runs = new FakeRunStore();
        var thrown = false;
        var judge = new FakeJudge(user =>
        {
            if (user.Contains("Adoption") && !thrown)
            {
                thrown = true;
                throw new InvalidOperationException("rate limited past the retry bound");
            }

            return DefaultAnswer(user);
        });
        var run = NewRun(runs);
        var spoke = Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore());

        await Assert.ThrowsAsync<InvalidOperationException>(() => spoke.AssessAsync(run, CancellationToken.None));
        Assert.Equal(2, runs.Records[run.id].findings!.Count);
        Assert.Equal(2, runs.Records[run.id].usage!.calls);

        await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        var usage = runs.Records[run.id].usage!;
        Assert.Equal(3, usage.calls);
        Assert.Equal(300, usage.inputTokens);
        Assert.Equal(120, usage.outputTokens);
    }

    [Fact]
    public async Task Rate_limit_waits_are_counted_and_reach_the_timeline()
    {
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var judge = new FakeJudge(user =>
            user.Contains("Monitoring") ? DefaultAnswer(user) with { RateLimitWaits = 2 } : DefaultAnswer(user));
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore(), timeline: timeline)
            .AssessAsync(run, CancellationToken.None);

        Assert.Equal(2, runs.Records[run.id].usage!.rateLimitWaits);
        Assert.Equal("2", Assert.Single(timeline.Actions(HubActions.RunAssessed)).facts!["rateLimitWaits"]);
    }

    [Fact]
    public async Task Usage_and_the_evidence_copy_are_recorded_on_the_run()
    {
        var runs = new FakeRunStore();
        var evidence = new FakeEvidenceStore();
        var judge = new FakeJudge(DefaultAnswer);
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, evidence).AssessAsync(run, CancellationToken.None);

        var finished = runs.Records[run.id];
        Assert.Equal(judge.Calls, finished.usage!.calls);
        Assert.Equal(judge.Calls * 100, finished.usage.inputTokens);
        Assert.NotNull(finished.evidenceBlob);
        var saved = Assert.Single(evidence.Saved);
        Assert.Equal(finished.evidenceBlob, saved.Key);
        using var json = JsonDocument.Parse(saved.Value);
        Assert.Equal(run.id, json.RootElement.GetProperty("runId").GetString());
        Assert.Equal("snap-test", json.RootElement.GetProperty("snapshotId").GetString());
        Assert.Equal(Chunks.Count, json.RootElement.GetProperty("findings").GetArrayLength());
        Assert.Equal("Tamarack Shelf Sorter", json.RootElement.GetProperty("registration").GetProperty("title").GetString());

        // What the judge read is in the evidence, word for word (F15).
        var requirements = json.RootElement.GetProperty("requirements");
        Assert.Equal(Chunks.Count, requirements.GetArrayLength());
        Assert.Contains(requirements.EnumerateArray(), requirement =>
            requirement.GetProperty("id").GetString() == "ai-strategy/people/v1"
            && requirement.GetProperty("text").GetString() == "People remain accountable for decisions."
            && requirement.GetProperty("version").GetInt32() == 1);
    }

    [Fact]
    public async Task A_not_applicable_finding_that_quotes_the_requirement_keeps_high_and_one_that_paraphrases_it_does_not()
    {
        // F15: a not applicable finding often has nothing in the registration to quote; the
        // requirement's own words can carry it. A retelling of them cannot.
        var runs = new FakeRunStore();
        var judge = new FakeJudge(user => user.Contains("Adoption")
            ? FakeJudge.Answer("not applicable",
                "The requirement says: \"Uses of AI align with the organization's stated approach.\"", "high", "A statement of approach.")
            : user.Contains("People")
                ? FakeJudge.Answer("not applicable", "It says that \"people stay accountable for all decisions\"", "high", "Retold.")
                : DefaultAnswer(user));
        var run = NewRun(runs);

        await Spoke(runs, new FakeWorkItemGate(Registration), judge, new FakeEvidenceStore()).AssessAsync(run, CancellationToken.None);

        var findings = runs.Records[run.id].findings!;
        var adoption = Assert.Single(findings, f => f.requirementId == "ai-strategy/adoption/v1");
        Assert.Equal("high", adoption.confidence);
        Assert.Null(adoption.adjustedBecause);
        var people = Assert.Single(findings, f => f.requirementId == "ai-strategy/people/v1");
        Assert.Equal("medium", people.confidence);
        Assert.Contains("requirement's own words", people.adjustedBecause);
    }
}
