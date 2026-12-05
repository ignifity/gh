using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// An evaluation run: one card on a prompt version and a snapshot the request names, whatever is
/// live. It saves its findings and its evidence and never touches the card, so a new prompt or
/// snapshot is graded before it goes live (CLAUDE.md, design rules). These tests hold the two
/// promises: the card is never written, and the run uses exactly what it names.
/// </summary>
public class EvaluationRunTests
{
    private const string Label = "batch-12/1";
    private const string CandidateVersion = "assessment-v9";
    private const string CandidateSnapshot = "snap-candidate";
    private const string Marker = "CANDIDATE PROMPT UNDER TEST.";

    /// <summary>What is live: prompt v1 at snap-live. The evaluation names something else.</summary>
    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-live");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Error rates are sampled quarterly by the registrar's office. There is no drift measure yet.",
        Revision: 7);

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
        new("ai-strategy/monitoring/v1", "AI Strategy", "Approach > Monitoring", 1,
            "Performance is monitored in operation.", "https://standards.invalid/ai#monitoring"),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeJudge _judge = new(_ => FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge."));

    private static AssessmentPrompt LivePrompt() =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md")));

    /// <summary>A prompt version that is in the image and not live: the v1 file under another
    /// name, with one sentence only it holds.</summary>
    private static AssessmentPrompt CandidatePrompt()
    {
        var live = LivePrompt();
        return live with { Version = CandidateVersion, DeveloperMessage = live.DeveloperMessage + " " + Marker };
    }

    private static IReadOnlyDictionary<string, AssessmentPrompt> Catalog() =>
        new Dictionary<string, AssessmentPrompt>(StringComparer.Ordinal)
        {
            ["assessment-v1"] = LivePrompt(),
            [CandidateVersion] = CandidatePrompt(),
        };

    private RunRecord NewEvaluationRun(string promptVersion = CandidateVersion, string snapshotId = CandidateSnapshot)
    {
        var record = new RunRecord(
            RunIdentity.ComputeEvaluationRunId(5, 0, 1, promptVersion, snapshotId, Label), 5, 0, 1, promptVersion,
            "Preparing", "evt-evaluation-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: snapshotId, evaluation: new EvaluationDoc(Label));
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke(
        FakeAssessmentStore? store = null, FakePromptShield? shield = null, FakeWorkItemGate? gate = null,
        IReadOnlyDictionary<string, AssessmentPrompt>? prompts = null)
    {
        var requirements = store ?? new FakeAssessmentStore(Chunks);
        return new AssessmentSpoke(
            _runs, gate ?? _gate, _judge, _evidence, shield ?? new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(requirements),
            LivePrompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance,
            prompts ?? Catalog());
    }

    // ---- A register entry in place of a card (11 Nov 2026) ----

    private const string EntryName = "kettle-watcher";

    private static readonly Registration Entry = new(
        "Tamarack Kettle Watcher",
        RegisterEntries.NoOwner,
        "Tells the staff room when the kettle has boiled.",
        "Level I",
        "AI Strategy",
        "A sensor and a small model. Nobody is told that a model is used.",
        WorkItemType: AzureDevOpsWorkItemGate.AiSystemType);

    private static RegisterEntries Entries() =>
        new(new Dictionary<string, Registration>(StringComparer.Ordinal) { [EntryName] = Entry });

    private RunRecord NewEntryRun(string entry = EntryName)
    {
        var record = new RunRecord(
            RunIdentity.ComputeEvaluationRunId(0, 0, 1, CandidateVersion, CandidateSnapshot, Label, entry), 0, 0, 1, CandidateVersion,
            "Preparing", "evt-evaluation-entry", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: CandidateSnapshot, evaluation: new EvaluationDoc(Label, entry: entry));
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke SpokeWithEntries(RegisterEntries? entries) => new(
        _runs, _gate, _judge, _evidence, new FakePromptShield(),
        _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
        LivePrompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance,
        Catalog(), entries);

    [Fact]
    public async Task An_evaluation_run_of_an_entry_judges_the_entry_and_never_asks_the_board()
    {
        var run = NewEntryRun();

        var result = await SpokeWithEntries(Entries()).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var finished = _runs.Records[run.id];
        Assert.Equal(RunState.Evaluated.ToString(), finished.state);
        Assert.Equal(Chunks.Count, finished.findings!.Count);

        // The model was shown the entry, not the card the fake board holds.
        Assert.All(_judge.UserMessages, message => Assert.Contains("System: Tamarack Kettle Watcher", message));
        Assert.All(_judge.UserMessages, message => Assert.DoesNotContain(Registration.Title, message));
        Assert.All(_judge.UserMessages, message => Assert.Contains("Owner: " + RegisterEntries.NoOwner, message));

        // The board was never asked and never written.
        Assert.Empty(_gate.RevisionsAsked);
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
    }

    [Fact]
    public async Task The_evidence_of_a_run_of_an_entry_names_the_entry_and_holds_what_was_judged()
    {
        var run = NewEntryRun();

        await SpokeWithEntries(Entries()).AssessAsync(run, CancellationToken.None);

        using var evidence = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        Assert.Equal(EntryName, evidence.RootElement.GetProperty("entry").GetString());
        Assert.Equal(0, evidence.RootElement.GetProperty("workItemId").GetInt64());
        Assert.Equal(Label, evidence.RootElement.GetProperty("evaluation").GetString());
        Assert.Equal("Tamarack Kettle Watcher", evidence.RootElement.GetProperty("registration").GetProperty("title").GetString());
    }

    [Fact]
    public async Task The_evidence_of_a_run_of_a_card_names_no_entry()
    {
        var run = NewEvaluationRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        using var evidence = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        Assert.Equal(JsonValueKind.Null, evidence.RootElement.GetProperty("entry").ValueKind);
        Assert.NotEmpty(_gate.RevisionsAsked); // a run of a card reads the card
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_entry_that_is_not_among_the_files_of_the_image_ends_the_run_with_the_reason(bool withFiles)
    {
        var run = NewEntryRun("no-such-entry");

        var result = await SpokeWithEntries(withFiles ? Entries() : null).AssessAsync(run, CancellationToken.None);

        var finished = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), finished.state);
        Assert.Contains("the register entry no-such-entry is not among the register files in this image", finished.evaluation!.stopped);
        Assert.Contains("no-such-entry", result.Detail);
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(_gate.RevisionsAsked);
        Assert.Empty(_evidence.Saved);
    }

    [Fact]
    public async Task An_evaluation_run_saves_findings_and_evidence_and_never_touches_the_card()
    {
        var run = NewEvaluationRun();

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Contains("was not touched", result.Detail);
        var finished = _runs.Records[run.id];
        Assert.Equal(RunState.Evaluated.ToString(), finished.state);
        Assert.Equal(Chunks.Count, finished.findings!.Count);
        Assert.NotNull(finished.evidenceBlob);
        Assert.Single(_evidence.Saved);
        Assert.Null(finished.evaluation!.stopped);
        Assert.Null(finished.binding); // an evaluation run is never approved, so it is bound to nothing

        // The promise: no comment on the card and no move of the card.
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
    }

    [Fact]
    public async Task An_evaluation_run_judges_with_the_prompt_and_at_the_snapshot_it_names()
    {
        var store = new FakeAssessmentStore(Chunks);
        var run = NewEvaluationRun();

        await Spoke(store).AssessAsync(run, CancellationToken.None);

        // Not what is live (assessment-v1 at snap-live): what the request named.
        Assert.Equal(Chunks.Count, _judge.Calls);
        Assert.All(_judge.DeveloperMessages, message => Assert.EndsWith(Marker, message));
        Assert.Equal(CandidateSnapshot, Assert.Single(store.SnapshotsAsked));
        var finished = _runs.Records[run.id];
        Assert.Equal(CandidateVersion, finished.promptVersion);
        Assert.Equal(CandidateSnapshot, finished.snapshotId);
    }

    [Fact]
    public async Task An_evaluation_run_on_the_live_prompt_uses_it_without_a_catalog()
    {
        // Two runs of what is live, to measure agreement between runs, need no second prompt file.
        var run = NewEvaluationRun(promptVersion: "assessment-v1");
        var spoke = new AssessmentSpoke(
            _runs, _gate, _judge, _evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            LivePrompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

        await spoke.AssessAsync(run, CancellationToken.None);

        Assert.Equal(RunState.Evaluated.ToString(), _runs.Records[run.id].state);
        Assert.All(_judge.DeveloperMessages, message => Assert.Equal(LivePrompt().DeveloperMessage, message));
    }

    [Fact]
    public async Task A_live_run_keeps_the_configured_prompt_and_still_writes_on_the_card()
    {
        // The catalog is for evaluation runs only: a live run never picks its prompt from it.
        var live = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-live");
        _runs.Records[live.id] = live;

        await Spoke().AssessAsync(live, CancellationToken.None);

        Assert.Equal(RunState.DraftPendingApproval.ToString(), _runs.Records[live.id].state);
        Assert.All(_judge.DeveloperMessages, message => Assert.DoesNotContain(Marker, message));
        Assert.Single(_gate.Comments);
        Assert.Equal(1, _gate.Moves);
        Assert.Equal(2, Assert.Single(_gate.RevisionsAsked));
    }

    [Fact]
    public async Task The_evidence_of_an_evaluation_run_says_so_and_names_the_revision_that_was_read()
    {
        var run = NewEvaluationRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        // The request names no revision (0): the hub reads the card as it stands and the
        // evidence keeps the revision Azure DevOps answered with.
        Assert.Equal(0, Assert.Single(_gate.RevisionsAsked));
        using var json = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        Assert.Equal(Label, json.RootElement.GetProperty("evaluation").GetString());
        Assert.Equal(7, json.RootElement.GetProperty("revision").GetInt32());
        Assert.Equal(7, json.RootElement.GetProperty("registration").GetProperty("revision").GetInt32());
        Assert.Equal(CandidateVersion, json.RootElement.GetProperty("promptVersion").GetString());
        Assert.Equal(CandidateSnapshot, json.RootElement.GetProperty("snapshotId").GetString());
        Assert.Equal(Chunks.Count, json.RootElement.GetProperty("findings").GetArrayLength());
    }

    [Fact]
    public async Task Every_timeline_entry_of_an_evaluation_run_says_it_is_one_and_none_is_a_card_write()
    {
        var run = NewEvaluationRun();

        await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.NotEmpty(_timeline.Docs.Values);
        Assert.All(_timeline.Docs.Values, entry =>
        {
            Assert.Equal(run.id, entry.runId);
            Assert.Equal(Label, entry.facts!["evaluation"]);
        });
        Assert.Empty(_timeline.Actions(HubActions.CardCommented));
        Assert.Empty(_timeline.Actions(HubActions.CardMovedToAwaitingApproval));
        Assert.Single(_timeline.Actions(HubActions.GuardrailChecked));
        Assert.Single(_timeline.Actions(HubActions.RunAssessed));
        var end = Assert.Single(_timeline.Actions(HubActions.RunStateChanged), entry => entry.toState == RunState.Evaluated.ToString());
        Assert.Contains("the card was not touched", end.reason);
    }

    [Fact]
    public async Task A_prompt_version_that_is_not_in_the_image_ends_the_run_before_any_model_call()
    {
        var run = NewEvaluationRun(promptVersion: "assessment-v404");

        var result = await Spoke().AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Contains("assessment-v404", ended.evaluation!.stopped);
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(_gate.RevisionsAsked); // not even the card is read
        Assert.Empty(_gate.Comments);
        Assert.Empty(_evidence.Saved);
        Assert.Contains(_timeline.Actions(HubActions.RunStateChanged), entry =>
            entry.toState == RunState.Failed.ToString() && entry.reason!.Contains("assessment-v404"));
    }

    [Fact]
    public async Task A_snapshot_with_no_requirements_ends_the_run_instead_of_five_deliveries()
    {
        // A live run throws here, loudly, and the message retries. An evaluation request that
        // names a snapshot that holds nothing is a mistake no retry mends.
        var run = NewEvaluationRun(snapshotId: "snap-empty");

        var result = await Spoke(new FakeAssessmentStore([])).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Contains("snap-empty", ended.evaluation!.stopped);
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(_gate.Comments);
    }

    [Fact]
    public async Task A_snapshot_that_does_not_exist_ends_the_run_with_its_id()
    {
        var run = NewEvaluationRun(snapshotId: "snap-nowhere");
        var store = new FakeAssessmentStore(Chunks) { MissingSnapshot = "snap-nowhere" };

        var result = await Spoke(store).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Contains("snap-nowhere does not exist", ended.evaluation!.stopped);
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(_gate.Comments);
    }

    [Fact]
    public async Task A_live_run_at_a_snapshot_that_does_not_exist_is_as_loud_as_before()
    {
        // The pin of a live run is configuration, not a request: a wrong pin must fail the
        // message, so it is seen and retried, never ended quietly.
        var live = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-nowhere");
        _runs.Records[live.id] = live;
        var store = new FakeAssessmentStore(Chunks) { MissingSnapshot = "snap-nowhere" };

        await Assert.ThrowsAsync<SnapshotNotFoundException>(() => Spoke(store).AssessAsync(live, CancellationToken.None));

        Assert.Equal(RunState.Drafting.ToString(), _runs.Records[live.id].state);
        Assert.Empty(_gate.Comments);
    }

    [Fact]
    public async Task A_flagged_input_ends_an_evaluation_run_and_asks_nobody()
    {
        var run = NewEvaluationRun();

        var result = await Spoke(shield: new FakePromptShield("Description")).AssessAsync(run, CancellationToken.None);

        // A live run comments on the card and waits for a person. An evaluation run does neither.
        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Contains("Prompt Shields flagged Description", ended.evaluation!.stopped);
        Assert.DoesNotContain(Registration.Description, ended.evaluation.stopped); // the field, never its text
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
        Assert.Single(_timeline.Actions(HubActions.GuardrailBlocked));
        Assert.Empty(_timeline.Actions(HubActions.CardCommented));
    }

    [Fact]
    public async Task A_card_that_cannot_be_assessed_as_written_ends_an_evaluation_run_and_asks_nobody()
    {
        var unknown = Registration with { Frameworks = "Directive on Thoughtful Tea Brewing" };
        var gate = new FakeWorkItemGate(unknown);
        var run = NewEvaluationRun();

        var result = await Spoke(gate: gate).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var ended = _runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), ended.state);
        Assert.Contains("Directive on Thoughtful Tea Brewing", ended.evaluation!.stopped);
        Assert.Equal(0, _judge.Calls);
        Assert.Empty(gate.Comments);
    }

    [Fact]
    public async Task A_redelivery_after_the_end_of_an_evaluation_run_judges_nothing_again()
    {
        var run = NewEvaluationRun();
        var spoke = Spoke();
        await spoke.AssessAsync(run, CancellationToken.None);
        var callsAfterFirst = _judge.Calls;

        var again = await spoke.AssessAsync(_runs.Records[run.id], CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Equal(callsAfterFirst, _judge.Calls);
        Assert.Single(_evidence.Saved);
        Assert.Empty(_gate.Comments);
    }

    [Fact]
    public async Task An_evaluation_run_that_crashed_half_way_resumes_and_still_never_touches_the_card()
    {
        // One finding is already saved from an earlier delivery; the resume judges only the rest.
        var run = NewEvaluationRun();
        var first = new FindingDoc(
            AssessmentSpoke.FindingId(run.id, Chunks[0].Id), Chunks[0].Id, Chunks[0].Document, Chunks[0].Title,
            Chunks[0].SourceUrl, FindingResults.Met, "Staff decide every referral.", ConfidenceLevels.High, "Saved earlier.", null);
        _runs.Records[run.id] = run with { state = RunState.Drafting.ToString(), findings = [first] };

        await Spoke().AssessAsync(_runs.Records[run.id], CancellationToken.None);

        Assert.Equal(1, _judge.Calls);
        var finished = _runs.Records[run.id];
        Assert.Equal(RunState.Evaluated.ToString(), finished.state);
        Assert.Equal(Chunks.Count, finished.findings!.Count);
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
    }
}
