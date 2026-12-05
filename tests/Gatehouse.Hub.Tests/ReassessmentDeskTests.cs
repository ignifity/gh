using Gatehouse.Core;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A check of the register against a snapshot of the standards (essential outcome 1; 10 Nov
/// 2026). The board has several cards, the standards database has several snapshots, and every
/// check goes through the hub processor as the event the door will publish.
/// </summary>
public class ReassessmentDeskTests
{
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Strategy = "AI Strategy";

    /// <summary>The snapshot the systems were approved against.</summary>
    private const string Old = "snap-aaaaaaaaaaaaaaaa";

    /// <summary>The newer one: clause 6.3.1 of the Directive has another text.</summary>
    private const string New = "snap-bbbbbbbbbbbbbbbb";

    /// <summary>Another newer one: only a paragraph of context has another text.</summary>
    private const string Quiet = "snap-cccccccccccccccc";

    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");

    private static RequirementChunk Chunk(string document, string name, string role, string body, int version = 1, string? title = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v{version}", document, title ?? $"{document} > {name}", version, body, "https://standards.invalid/" + name)
        {
            Role = role,
        };

    private static readonly RequirementChunk[] Base =
    [
        Chunk(Directive, "5-1", Roles.Gate, "The directive applies to automated decision systems."),
        Chunk(Directive, "6-2-1", Roles.Judge, "Provide notice."),
        Chunk(Directive, "6-3-1", Roles.Judge, "Test the data before production."),
        Chunk(Directive, "1-1", Roles.Context, "This directive takes effect on a date."),
        Chunk(Strategy, "people", Roles.Judge, "People remain accountable."),
    ];

    private readonly FakeSnapshots _standards = new();
    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();

    public ReassessmentDeskTests()
    {
        _standards.Snapshots[Old] = Base;
        _standards.Snapshots[New] =
            [.. Base.Select(chunk => chunk.Name.EndsWith("/6-3-1", StringComparison.Ordinal)
                ? Chunk(Directive, "6-3-1", Roles.Judge, "Test the data before production and every year after.", 2, "Directive > 6.3 <Quality> > 6.3.1")
                : chunk)];
        _standards.Snapshots[Quiet] =
            [.. Base.Select(chunk => chunk.Name.EndsWith("/1-1", StringComparison.Ordinal)
                ? Chunk(Directive, "1-1", Roles.Context, "This directive takes effect on another date.", 2)
                : chunk)];
    }

    private static Registration Registered(string title) => new(
        title, "Q. Operator", "Scores library card applications.", "Level II", "AI Strategy",
        "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    /// <summary>A card of the board in a state at revision 23, with the life every card has had
    /// before: New, then Drafting.</summary>
    private static FakeWorkItemGate Card(long id, string title, string state, string frameworks = "AI Strategy")
    {
        var card = new FakeWorkItemGate(Registered(title) with { Frameworks = frameworks }) { Id = id };
        card.Save("New", Reviewer, 1);
        card.Save("Drafting", Reviewer, 20);
        card.Save(state, Reviewer, 23);
        return card;
    }

    /// <summary>The approval the hub has on record for a card: a run approved against a snapshot.</summary>
    private RunRecord Approved(
        FakeWorkItemGate card, string snapshot, RunState state = RunState.Approved, EvaluationDoc? evaluation = null,
        IReadOnlyList<ArtefactDoc>? artefacts = null)
    {
        var evidence = $"https://gatehouseevidence.invalid/evidence/assessments/run-{card.Id}.json";
        var run = new RunRecord(
            $"run-000000000000000{card.Id}", card.Id, 21, 1, "assessment-v9", state.ToString(), "evt-assess", Reviewer,
            DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-2),
            model: "gatehouse-judge", snapshotId: snapshot, evidenceBlob: evidence, evaluation: evaluation, artefacts: artefacts);
        var binding = ApprovalBinding.Of(run, card.Card, artefacts, evidence, new string('e', 64), snapshot);
        run = run with
        {
            binding = binding,
            decision = state == RunState.Approved
                ? new DecisionDoc(DecisionDoc.Approved, Reviewer, DateTimeOffset.UtcNow.AddDays(-1), "evt-approve", 23, binding.approvalHash, "aad", onCard: true)
                : null,
        };
        _runs.Records[run.id] = run;
        return run;
    }

    private HubProcessor Processor(IWorkItemGate board, string pinned = New, MeasureCatalog? measures = null) => new(
        _runs, new HubOptions("assessment-v9", "0", "gatehouse-judge", pinned), new FakeAssessmentSpoke(), new HubAudit(_timeline), board,
        _ => Task.FromResult<IAssessmentStore>(_standards), measures);

    /// <summary>The event the door publishes for a check: about no single work item, so its id is 0.</summary>
    private const string Envelope =
        """{"specversion":"1.0","type":"ReassessmentRequired","source":"/gatehouse/intake/reassessments","subject":"workitems/0/revisions/0","id":"DELIVERY","time":"2026-11-10T22:40:00Z","data":{"workItemId":0,"revision":0,"requested_by":{"name":"ops run 7"},"reassessment":{"snapshotId":"SNAPSHOT","mode":"MODE","label":"LABEL"}}}""";

    private static string Check(string snapshot, string mode, string label = "ops-7/1", string delivery = "delivery-check-1") =>
        Envelope.Replace("DELIVERY", delivery).Replace("SNAPSHOT", snapshot).Replace("MODE", mode).Replace("LABEL", label);

    private RunRecord Record(HubResult result) => _runs.Records[result.RunId!];

    private static SystemCheckDoc System(RunRecord check, long id) => check.reassessment!.systems.Single(system => system.workItemId == id);

    /// <summary>Five systems: approved against the old snapshot, approved against the new one,
    /// never approved, in Approved with no approval on record, and edited after its approval.</summary>
    private FakeBoard Board()
    {
        var affected = Card(4, "Branch Staffing Forecaster", "Approved");
        var current = Card(5, "Card Eligibility Screener", "Approved");
        var never = Card(6, "Overdue Notice Assistant", "Awaiting approval");
        var unrecorded = Card(7, "Entrance People Counter", "Approved");
        var edited = Card(8, "Fine Relief Triage", "Approved");
        Approved(affected, Old);
        Approved(current, New);
        Approved(edited, Old);
        edited.Card = edited.Card with { Description = "Nobody reviews a refusal." };
        return new FakeBoard(affected, current, never, unrecorded, edited);
    }

    [Fact]
    public async Task A_preview_names_every_system_with_what_it_found_and_writes_nothing_on_a_card()
    {
        var board = Board();

        var result = await Processor(board).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var check = Record(result);
        Assert.Equal(RunState.Checked.ToString(), check.state);
        Assert.Equal((0L, ReassessmentDesk.Kind, New), (check.workItemId, check.promptVersion, check.snapshotId));
        Assert.Equal(RunIdentity.ComputeReassessmentRunId(New, "preview", "ops-7/1"), check.id);
        Assert.Equal("ops run 7", check.requestedBy!.name);
        Assert.Equal(("preview", "ops-7/1", New), (check.reassessment!.mode, check.reassessment.label, check.reassessment.pinnedSnapshotId));
        Assert.Null(check.reassessment.stopped);

        Assert.Equal(
            [(4L, SystemOutcomes.Affected), (5L, SystemOutcomes.Current), (6L, SystemOutcomes.NotApproved),
             (7L, SystemOutcomes.NoApproval), (8L, SystemOutcomes.RegistrationChanged)],
            check.reassessment.systems.Select(system => (system.workItemId, system.outcome)).ToArray());

        // The affected system is named with what changed, line by line.
        var affected = System(check, 4);
        Assert.Equal(("Branch Staffing Forecaster", "Approved", 23), (affected.title, affected.state, affected.revision));
        Assert.Equal(("run-0000000000000004", Old), (affected.approvedRunId, affected.lastAssessedSnapshot));
        var directive = Assert.Single(affected.changes!);
        Assert.Equal((Directive, 0, 1, 0), (directive.document, directive.added, directive.changed, directive.retired));
        var line = Assert.Single(directive.items);
        Assert.Equal(
            new ChangedItemDoc(ChangeKinds.Changed, ChangeParts.Requirement, "directive-on-automated-decision-making/6-3-1",
                "Directive > 6.3 <Quality> > 6.3.1", "https://standards.invalid/6-3-1",
                "directive-on-automated-decision-making/6-3-1/v1", "directive-on-automated-decision-making/6-3-1/v2", "its text"),
            line);
        Assert.Contains("1 thing differently: 0 new, 1 changed, 0 retired", affected.why);
        Assert.Contains("Awaiting approval", System(check, 6).why);
        Assert.Contains("holds no assessment of it", System(check, 7).why);
        Assert.Contains("run-0000000000000008", System(check, 8).why);

        // A preview looks, and that is all.
        Assert.All(board.Cards.Values, card =>
        {
            Assert.Empty(card.Comments);
            Assert.Empty(card.TakenBack);
        });
        Assert.All(check.reassessment.systems, system => Assert.False(system.flagged));
        Assert.Empty(_timeline.Actions(HubActions.ReassessmentNeeded));

        // The check itself is on the timeline, under the register.
        var started = Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
        var ended = Assert.Single(_timeline.Actions(HubActions.RegisterChecked));
        Assert.Equal(("0", check.id), (started.requirementId, started.runId));
        Assert.Equal("5", ended.facts!["systems"]);
        Assert.Equal("1", ended.facts[SystemOutcomes.Affected]);
        Assert.Equal("0", ended.facts["sentBackToNew"]);
    }

    [Fact]
    public async Task A_flag_sends_back_to_new_the_systems_to_assess_again_and_only_those()
    {
        var board = Board();

        var result = await Processor(board).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var check = Record(result);
        Assert.Equal([4L, 7L, 8L], check.reassessment!.systems.Where(system => system.flagged).Select(system => system.workItemId).ToArray());
        foreach (var id in new long[] { 4, 7, 8 })
        {
            Assert.Equal([("Approved", "New")], board.Cards[id].TakenBack);
            Assert.Equal("New", board.Cards[id].State);
            Assert.Contains("Gatehouse moved the card back to New.", Assert.Single(board.Cards[id].Comments));
        }

        foreach (var id in new long[] { 5, 6 })
        {
            Assert.Empty(board.Cards[id].TakenBack);
            Assert.Empty(board.Cards[id].Comments);
        }

        // The approval stays on record: it was true for what it was made against.
        Assert.Equal(RunState.Approved.ToString(), _runs.Records["run-0000000000000004"].state);
        Assert.NotNull(_runs.Records["run-0000000000000004"].decision);

        // The card says what changed, with the clause as a link, and what to do.
        var comment = board.Cards[4].Comments[0];
        Assert.Contains("<b>The standards changed since this system was approved.</b>", comment);
        Assert.Contains($"against snapshot {Old}", comment);
        Assert.Contains($"now assesses against snapshot {New}", comment);
        Assert.Contains($"<li><b>{Directive}</b>: 0 new, 1 changed, 0 retired.", comment);
        Assert.Contains("<li>changed requirement: <a href=\"https://standards.invalid/6-3-1\">Directive &gt; 6.3 &lt;Quality&gt; &gt; 6.3.1</a> (its text)</li>", comment);
        Assert.DoesNotContain("<Quality>", comment); // a title cannot write HTML on the card
        Assert.Contains("stays on record", comment);
        Assert.Contains("move the card to Drafting", comment);
        Assert.Contains(check.id, comment);
        Assert.Contains("<b>This card is in Approved with no approval on record.</b>", board.Cards[7].Comments[0]);
        Assert.Contains("<b>The registration of this system was changed after it was approved.</b>", board.Cards[8].Comments[0]);

        // Each finding is on the timeline of its own system.
        var needed = _timeline.Actions(HubActions.ReassessmentNeeded).OrderBy(entry => entry.workItemId).ToArray();
        Assert.Equal([4L, 7L, 8L], needed.Select(entry => entry.workItemId).ToArray());
        Assert.Equal("4", needed[0].requirementId);
        Assert.Equal(check.id, needed[0].runId);
        Assert.Equal(SystemOutcomes.Affected, needed[0].facts!["outcome"]);
        Assert.Equal((New, Old, "run-0000000000000004"), (needed[0].facts!["snapshotId"], needed[0].facts!["lastAssessedSnapshot"], needed[0].facts!["approvedRunId"]));
        Assert.Equal(("0", "1", "0", Directive), (needed[0].facts!["new"], needed[0].facts!["changed"], needed[0].facts!["retired"], needed[0].facts!["instruments"]));
        Assert.Equal("3", Assert.Single(_timeline.Actions(HubActions.RegisterChecked)).facts!["sentBackToNew"]);
    }

    [Fact]
    public async Task A_change_where_no_assessment_reads_flags_nothing()
    {
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, Old);
        var board = new FakeBoard(card);

        var result = await Processor(board, pinned: Quiet).HandleAsync(Check(Quiet, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.NotAffected, system.outcome);
        Assert.False(system.flagged);
        Assert.Null(system.changes);
        Assert.Empty(card.TakenBack);
        Assert.Empty(card.Comments);
        Assert.Empty(_timeline.Actions(HubActions.ReassessmentNeeded));
    }

    [Fact]
    public async Task A_flag_against_a_snapshot_the_hub_does_not_assess_against_is_refused()
    {
        var board = Board();

        // The hub is pinned to the new snapshot. A flag toward the quiet one would send people
        // to an assessment that still runs on another snapshot.
        var result = await Processor(board).HandleAsync(Check(Quiet, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        var check = Record(result);
        Assert.Equal(RunState.Failed.ToString(), check.state);
        Assert.Contains($"the hub assesses against {New}", check.reassessment!.stopped);
        Assert.Empty(check.reassessment.systems);
        Assert.Equal(0, board.Lists);
        Assert.All(board.Cards.Values, card => Assert.Empty(card.TakenBack));

        // A preview of the same snapshot is fine: it only looks.
        var preview = await Processor(board).HandleAsync(Check(Quiet, ReassessmentModes.Preview), CancellationToken.None);
        Assert.Equal(HubOutcome.Checked, preview.Outcome);
        Assert.Equal(SystemOutcomes.NotAffected, System(Record(preview), 4).outcome);
    }

    [Fact]
    public async Task A_snapshot_the_standards_database_does_not_hold_stops_the_check()
    {
        var board = Board();

        var result = await Processor(board).HandleAsync(Check("snap-0000000000000000", ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(RunState.Failed.ToString(), Record(result).state);
        Assert.Contains("is not in the standards database", Record(result).reassessment!.stopped);
        Assert.Equal(0, board.Lists);
    }

    [Fact]
    public async Task A_second_delivery_of_a_finished_check_adds_nothing()
    {
        var board = Board();
        var processor = Processor(board);
        await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var again = await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Equal(1, board.Lists);
        Assert.Single(board.Cards[4].Comments);
        Assert.Single(board.Cards[4].TakenBack);
        Assert.Equal(3, _timeline.Actions(HubActions.ReassessmentNeeded).Count);
        Assert.Single(_timeline.Actions(HubActions.RegisterChecked));
    }

    [Fact]
    public async Task A_check_with_another_label_is_another_check()
    {
        var board = Board();
        var processor = Processor(board);
        var first = await processor.HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var second = await processor.HandleAsync(Check(New, ReassessmentModes.Preview, label: "ops-8/1", delivery: "delivery-check-2"), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, second.Outcome);
        Assert.NotEqual(first.RunId, second.RunId);
        Assert.Equal(2, board.Lists);
    }

    [Fact]
    public async Task A_check_that_was_cut_resumes_where_it_stopped()
    {
        // The list names a work item the board cannot read, after cards 4 and 5: the first
        // delivery fails there, with those two already on the record.
        var board = Board();
        board.Listed.Insert(2, 99);
        var processor = Processor(board);
        await Assert.ThrowsAsync<WorkItemNotFoundException>(() => processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None));
        var cut = _runs.Records.Values.Single(run => run.workItemId == 0);
        Assert.Equal(RunState.Drafting.ToString(), cut.state);
        Assert.Equal([4L, 5L], cut.reassessment!.systems.Select(system => system.workItemId).ToArray());
        var readBefore = (board.Cards[4].CardsRead, board.Cards[5].CardsRead);

        board.Listed.Remove(99);
        var result = await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        Assert.Equal([4L, 5L, 6L, 7L, 8L], Record(result).reassessment!.systems.Select(system => system.workItemId).ToArray());
        Assert.Equal(readBefore, (board.Cards[4].CardsRead, board.Cards[5].CardsRead)); // not looked at twice
        Assert.Single(board.Cards[4].Comments);                                          // and not flagged twice
        Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
    }

    [Fact]
    public async Task A_card_sent_back_by_a_delivery_that_was_cut_before_the_record_said_so_is_not_sent_back_twice()
    {
        // The first delivery found card 4 affected, wrote it on the record, moved the card to New
        // with its comment, and died before it marked the record.
        var board = Board();
        var processor = Processor(board);
        var first = await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);
        var record = Record(first);
        _runs.Records[record.id] = record with
        {
            state = RunState.Drafting.ToString(),
            reassessment = record.reassessment! with
            {
                systems = [.. record.reassessment.systems.Select(system => system.workItemId == 4 ? system with { flagged = false } : system)],
            },
        };

        var result = await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        Assert.True(System(Record(result), 4).flagged);
        Assert.Single(board.Cards[4].Comments);
        Assert.Single(board.Cards[4].TakenBack);
    }

    [Fact]
    public async Task A_card_a_person_moved_since_the_check_read_it_is_left_where_it_is()
    {
        // The check read card 4 at revision 23 and found it affected. Before the card is written,
        // a person moves it to Drafting: a new assessment is already on its way.
        var board = Board();
        var processor = Processor(board);
        var preview = Record(await processor.HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None));
        var flagging = RunIdentity.ComputeReassessmentRunId(New, ReassessmentModes.Flag, "ops-7/1");
        _runs.Records[flagging] = preview with
        {
            id = flagging,
            state = RunState.Drafting.ToString(),
            reassessment = preview.reassessment! with { mode = ReassessmentModes.Flag },
        };
        board.Cards[4].Save("Drafting", Reviewer, 24);

        var result = await processor.HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        Assert.False(System(Record(result), 4).flagged);
        Assert.Equal("Drafting", board.Cards[4].State);
        Assert.Empty(board.Cards[4].TakenBack);
        Assert.Empty(board.Cards[4].Comments);
    }

    [Fact]
    public async Task Systems_with_the_same_instruments_read_each_snapshot_once()
    {
        var first = Card(4, "Branch Staffing Forecaster", "Approved");
        var second = Card(9, "Holds Wait Predictor", "Approved");
        Approved(first, Old);
        Approved(second, Old);

        await Processor(new FakeBoard(first, second)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal([New, Old], _standards.Reads.Select(read => read.Snapshot).ToArray());
        Assert.All(_standards.Reads, read => Assert.Equal(string.Join("; ", AssessmentScope.Mandatory), read.Instruments));
    }

    [Theory]
    [InlineData(RunState.Superseded)]
    [InlineData(RunState.DraftPendingApproval)]
    [InlineData(RunState.Rejected)]
    public async Task A_card_in_approved_whose_newest_assessment_is_not_approved_has_no_approval_on_record(RunState state)
    {
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, Old, state);

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.NoApproval, system.outcome);
        Assert.Contains($"run-0000000000000004, is {state}", system.why);
        Assert.Null(system.approvedRunId);
    }

    [Fact]
    public async Task An_older_approval_is_not_the_approval_on_record_when_a_newer_assessment_exists()
    {
        // Approved against the old snapshot long ago; then assessed again, and that newer run was
        // superseded. The card sits in Approved: by the record, nothing approves what it shows.
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        var old = Approved(card, Old);
        _runs.Records["run-newer"] = old with { id = "run-newer", state = RunState.Superseded.ToString(), decision = null, createdAt = DateTimeOffset.UtcNow.AddHours(-1) };

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal(SystemOutcomes.NoApproval, Assert.Single(Record(result).reassessment!.systems).outcome);
    }

    [Fact]
    public async Task The_approval_on_record_is_the_one_of_the_latest_sending_whatever_the_clock_of_the_hub_says()
    {
        // The card was sent twice, and the two events reached the hub out of their order: the
        // run of the earlier sending is the newer record. It ended as Superseded, because the
        // card was sent again (spoke-design decision 38), and the run of the later sending was
        // approved. By the clock of the hub nothing would approve the card, and the check of
        // every day would be red for a system that is as approved as it can be (finding F29).
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        var approved = Approved(card, New);
        _runs.Records["run-earlier"] = approved with
        {
            id = "run-earlier", revision = 19, state = RunState.Superseded.ToString(), decision = null, createdAt = DateTimeOffset.UtcNow.AddHours(-1),
        };

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.Current, system.outcome);
        Assert.Equal(approved.id, system.approvedRunId);
    }

    [Fact]
    public async Task An_evaluation_run_is_never_the_approval_on_record()
    {
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, Old, RunState.Evaluated, new EvaluationDoc("ops-1/4/1"));

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.NoApproval, system.outcome);
        Assert.Contains("holds no assessment of it", system.why);
    }

    [Fact]
    public async Task A_system_whose_frameworks_cannot_be_read_is_named_and_not_flagged()
    {
        // The frameworks field names an instrument the standards do not hold. Nothing is flagged on a guess.
        var card = Card(4, "Branch Staffing Forecaster", "Approved", frameworks: "AI Strategy; No Such Framework");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.CannotCompare, system.outcome);
        Assert.Contains("No Such Framework", system.why);
        Assert.False(system.flagged);
        Assert.Empty(card.TakenBack);
        Assert.Empty(_timeline.Actions(HubActions.ReassessmentNeeded));
    }

    // ---- An instrument beside the five (essential outcome 4B; 11 Nov 2026) ----

    private const string Guide = "Guide on the use of generative AI";
    private const string WithGuideChanged = "snap-dddddddddddddddd";

    [Fact]
    public async Task A_change_in_an_instrument_beside_the_five_touches_the_systems_that_name_it_and_no_other()
    {
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed.")];
        _standards.Snapshots[WithGuideChanged] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed by a person before it is used.", 2)];
        var names = Card(5, "System 5", "Approved", "AI Strategy; " + Guide);
        Approved(names, Old);
        var doesNot = Card(6, "System 6", "Approved");
        Approved(doesNot, Old);

        var result = await Processor(new FakeBoard(names, doesNot), pinned: WithGuideChanged)
            .HandleAsync(Check(WithGuideChanged, ReassessmentModes.Flag), CancellationToken.None);

        var check = Record(result);
        Assert.Equal((SystemOutcomes.Affected, true), (System(check, 5).outcome, System(check, 5).flagged));
        Assert.Contains(System(check, 5).changes!, change => change.document == Guide && change.changed == 1);
        Assert.Equal((SystemOutcomes.NotAffected, false), (System(check, 6).outcome, System(check, 6).flagged));
        Assert.Equal([("Approved", "New")], names.TakenBack);
        Assert.Empty(doesNot.TakenBack);
    }

    [Fact]
    public async Task A_new_instrument_in_the_standards_leaves_every_approved_system_alone_until_a_card_names_it()
    {
        // The organization publishes a sixth instrument. No card names it yet, so no assessment reads it.
        _standards.Snapshots[WithGuideChanged] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed.")];
        var card = Card(5, "System 5", "Approved");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card), pinned: WithGuideChanged)
            .HandleAsync(Check(WithGuideChanged, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(SystemOutcomes.NotAffected, Assert.Single(Record(result).reassessment!.systems).outcome);
        Assert.Empty(card.TakenBack);
    }

    // ---- An instrument the organization retired, or replaced (essential outcome 4A; 13 Nov 2026) ----

    private const string TakenOutWhy =
        $"The card names {Guide}, which the standards in {New} do not hold. The approval was made against {Old}, which held it.";

    /// <summary>The snapshot of the approval holds the guide, the snapshot of the check does not:
    /// the organization retired it in between. One card names it and one does not.</summary>
    private (FakeWorkItemGate Names, FakeWorkItemGate DoesNot) TheGuideWasRetired()
    {
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed.")];
        var names = Card(5, "System 5", "Approved", "AI Strategy; " + Guide);
        Approved(names, Old);
        var doesNot = Card(6, "System 6", "Approved");
        Approved(doesNot, New);
        return (names, doesNot);
    }

    [Fact]
    public async Task A_system_approved_against_an_instrument_that_was_retired_is_sent_back_and_the_card_says_what_to_do()
    {
        var (names, doesNot) = TheGuideWasRetired();

        var result = await Processor(new FakeBoard(names, doesNot)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var check = Record(result);
        var system = System(check, 5);
        Assert.Equal((SystemOutcomes.Affected, true), (system.outcome, system.flagged));
        Assert.Equal(TakenOutWhy, system.why);
        Assert.StartsWith(ReassessmentDesk.TakenOut, system.why);
        Assert.Equal(("run-0000000000000005", Old), (system.approvedRunId, system.lastAssessedSnapshot));

        // What it was judged against in the guide counts as retired, beside what changed in the five.
        var guide = Assert.Single(system.changes!, change => change.document == Guide);
        Assert.Equal((0, 0, 1), (guide.added, guide.changed, guide.retired));
        Assert.Equal(ChangeKinds.Retired, Assert.Single(guide.items).kind);
        var directive = Assert.Single(system.changes!, change => change.document == Directive);
        Assert.Equal((0, 1, 0), (directive.added, directive.changed, directive.retired));

        // The card goes back to New, and says why, what changed, and what the owner does first.
        Assert.Equal([("Approved", "New")], names.TakenBack);
        var comment = Assert.Single(names.Comments);
        Assert.Contains("<b>The standards changed since this system was approved.</b>", comment);
        Assert.Contains(TakenOutWhy, comment);
        Assert.Contains($"<li><b>{Guide}</b>: 0 new, 0 changed, 1 retired.", comment);
        Assert.Contains($"<li><b>{Directive}</b>: 0 new, 1 changed, 0 retired.", comment);
        Assert.Contains(ReassessmentComments.ChangeTheCard, comment);
        Assert.True(comment.IndexOf(TakenOutWhy, StringComparison.Ordinal) < comment.IndexOf("What an assessment of this system reads differently:", StringComparison.Ordinal));
        Assert.True(comment.IndexOf(ReassessmentComments.ChangeTheCard, StringComparison.Ordinal) < comment.IndexOf("Gatehouse moved the card back to New.", StringComparison.Ordinal));
        Assert.Contains("To assess it again, move the card to Drafting.", comment);

        // The timeline of the system keeps the reason and the counts.
        var needed = Assert.Single(_timeline.Actions(HubActions.ReassessmentNeeded));
        Assert.Equal(5L, needed.workItemId);
        Assert.StartsWith(TakenOutWhy, needed.reason);
        Assert.Equal(
            (SystemOutcomes.Affected, "0", "1", "1"),
            (needed.facts!["outcome"], needed.facts!["new"], needed.facts!["changed"], needed.facts!["retired"]));
        Assert.Contains(Guide, needed.facts!["instruments"]);

        // The system that does not name the guide is left alone: it was approved against the snapshot of the check.
        Assert.Equal((SystemOutcomes.Current, false), (System(check, 6).outcome, System(check, 6).flagged));
        Assert.Empty(doesNot.TakenBack);
        Assert.Empty(doesNot.Comments);
    }

    [Fact]
    public async Task A_preview_names_a_system_whose_instrument_was_retired_and_writes_nothing_on_its_card()
    {
        var (names, _) = TheGuideWasRetired();

        var result = await Processor(new FakeBoard(names)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.Affected, false), (system.outcome, system.flagged));
        Assert.Equal(TakenOutWhy, system.why);
        Assert.Contains(system.changes!, change => change.document == Guide && change.retired == 1);
        Assert.Empty(names.TakenBack);
        Assert.Empty(names.Comments);
        Assert.Empty(_timeline.Actions(HubActions.ReassessmentNeeded));
    }

    [Fact]
    public async Task A_system_that_never_named_the_retired_instrument_is_not_touched_by_its_retirement()
    {
        // Approved against the snapshot that held the guide, and the card does not name it.
        // In the snapshot of the check only the guide is gone.
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed.")];
        _standards.Snapshots[WithGuideChanged] = Base;
        var card = Card(6, "System 6", "Approved");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card), pinned: WithGuideChanged)
            .HandleAsync(Check(WithGuideChanged, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(SystemOutcomes.NotAffected, Assert.Single(Record(result).reassessment!.systems).outcome);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task Two_instruments_that_were_retired_are_both_named()
    {
        const string Other = "Guide on Thoughtful Tea Brewing";
        _standards.Snapshots[Old] =
        [
            .. Base,
            Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed."),
            Chunk(Other, "steeping", Roles.Judge, "The steep time is set before the kettle boils."),
        ];
        var card = Card(5, "System 5", "Approved", $"{Other}; AI Strategy; {Guide}");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.Affected, true), (system.outcome, system.flagged));
        Assert.Equal(
            $"The card names {Other}, {Guide}, which the standards in {New} do not hold. The approval was made against {Old}, which held them.",
            system.why);
        Assert.Equal(1, Assert.Single(system.changes!, change => change.document == Other).retired);
        Assert.Equal(1, Assert.Single(system.changes!, change => change.document == Guide).retired);
    }

    [Fact]
    public async Task Only_the_instrument_that_was_retired_is_named_when_the_card_names_another_that_is_still_held()
    {
        const string Other = "Guide on Thoughtful Tea Brewing";
        var tea = Chunk(Other, "steeping", Roles.Judge, "The steep time is set before the kettle boils.");
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed."), tea];
        _standards.Snapshots[WithGuideChanged] = [.. Base, tea];
        var card = Card(5, "System 5", "Approved", $"{Other}; {Guide}");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card), pinned: WithGuideChanged)
            .HandleAsync(Check(WithGuideChanged, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.Affected, true), (system.outcome, system.flagged));
        Assert.Equal(
            $"The card names {Guide}, which the standards in {WithGuideChanged} do not hold. The approval was made against {Old}, which held it.",
            system.why);
        var only = Assert.Single(system.changes!);
        Assert.Equal((Guide, 0, 0, 1), (only.document, only.added, only.changed, only.retired));
    }

    [Fact]
    public async Task A_retired_instrument_of_which_no_assessment_read_anything_still_sends_the_card_back()
    {
        // The guide held only context, which no assessment judges, and nothing else differs for
        // this system. The card still names an instrument the standards do not hold, and an
        // assessment of it would stop: the owner must change the card.
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "about", Roles.Context, "This guide is about generated content.")];
        var card = Card(5, "System 5", "Approved", "AI Strategy; " + Guide);
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card), pinned: Quiet).HandleAsync(Check(Quiet, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.Affected, true), (system.outcome, system.flagged));
        Assert.Null(system.changes);
        var comment = Assert.Single(card.Comments);
        Assert.Contains($"The card names {Guide}, which the standards in {Quiet} do not hold.", comment);
        Assert.Contains(ReassessmentComments.ChangeTheCard, comment);
        Assert.DoesNotContain("What an assessment of this system reads differently:", comment);
    }

    [Fact]
    public async Task A_card_that_names_an_instrument_neither_snapshot_holds_cannot_be_compared_also_beside_a_retired_one()
    {
        // The guide was retired, and the card also names something the standards never held.
        // Nothing is flagged on a guess: a person reads the card.
        _standards.Snapshots[Old] = [.. Base, Chunk(Guide, "quality", Roles.Judge, "Generated content is reviewed.")];
        var card = Card(5, "System 5", "Approved", $"AI Strategy; {Guide}; No Such Framework");
        Approved(card, Old);

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.CannotCompare, false), (system.outcome, system.flagged));
        Assert.Contains($"the standards do not hold: {Guide}, No Such Framework.", system.why);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_card_that_names_an_instrument_the_check_does_not_hold_cannot_be_compared_when_the_snapshot_of_its_approval_is_gone()
    {
        // Whether the snapshot of the approval held the guide can no longer be read.
        var card = Card(5, "System 5", "Approved", "AI Strategy; " + Guide);
        Approved(card, "snap-eeeeeeeeeeeeeeee");

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.CannotCompare, false), (system.outcome, system.flagged));
        Assert.Contains($"the standards do not hold: {Guide}.", system.why);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task The_instruments_of_the_snapshot_of_an_approval_are_asked_only_for_a_card_that_names_what_the_check_does_not_hold()
    {
        var (names, doesNot) = TheGuideWasRetired();
        var third = Card(7, "System 7", "Approved", "AI Strategy; " + Guide);
        Approved(third, Old);
        var fourth = Card(8, "System 8", "Approved");
        Approved(fourth, Old);

        await Processor(new FakeBoard(names, doesNot, third, fourth)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        // Once for the snapshot of the check, and once for the snapshot the two cards that name the guide were approved against.
        Assert.Equal([New, Old], _standards.InstrumentReads);
    }

    [Fact]
    public void The_reason_of_a_retired_instrument_is_shown_on_the_card_as_text_whatever_the_name_holds()
    {
        var why = ReassessmentDesk.TakenOut + "Guide <b>on</b> tea, which the standards in snap-1 do not hold.";
        var system = new SystemCheckDoc(4, "T", "Approved", 23, SystemOutcomes.Affected, why, "run-1", Old,
            [new InstrumentChangeDoc("Guide <b>on</b> tea", 0, 0, 1, [])]);

        var comment = ReassessmentComments.Flagged(system, New, "run-check");

        Assert.Contains("The card names Guide &lt;b&gt;on&lt;/b&gt; tea, which the standards in snap-1 do not hold.", comment);
        Assert.DoesNotContain("Guide <b>on</b> tea", comment);
        Assert.Contains(ReassessmentComments.ChangeTheCard, comment);
    }

    [Fact]
    public void A_card_sent_back_for_a_change_of_the_standards_alone_is_not_told_to_change_its_frameworks()
    {
        var system = new SystemCheckDoc(4, "T", "Approved", 23, SystemOutcomes.Affected, "Approved against snap-1. In snap-2 an assessment reads 1 thing differently.", "run-1", Old,
            [new InstrumentChangeDoc(Directive, 0, 1, 0, [])]);

        var comment = ReassessmentComments.Flagged(system, New, "run-check");

        Assert.DoesNotContain(ReassessmentComments.ChangeTheCard, comment);
        Assert.DoesNotContain("Approved against snap-1.", comment); // the list says it
    }

    [Fact]
    public async Task The_instruments_of_a_snapshot_are_asked_once_for_a_check_of_many_systems()
    {
        var cards = Enumerable.Range(4, 3).Select(id =>
        {
            var card = Card(id, $"System {id}", "Approved");
            Approved(card, Old);
            return card;
        }).ToArray();

        await Processor(new FakeBoard(cards)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal([New], _standards.InstrumentReads);
    }

    [Fact]
    public async Task A_snapshot_that_does_not_fit_together_for_a_system_cannot_be_compared_and_is_not_flagged()
    {
        // The newer snapshot holds detail attached to a clause that is not in it. An assessment
        // would stop on it, so the comparison stops too, with the reason.
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, Old);
        _standards.Snapshots[New] =
        [
            .. Base,
            new RequirementChunk("directive-on-automated-decision-making/appendix-c/v1", Directive, "Appendix C", 1, "Detail.", "https://standards.invalid/c")
            {
                Role = Roles.Attach,
                AttachTo = ["directive-on-automated-decision-making/9-9-9"],
            },
        ];

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.CannotCompare, system.outcome);
        Assert.Contains("could not be compared", system.why);
        Assert.Contains("9-9-9", system.why);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_large_change_is_counted_in_full_and_the_record_keeps_its_first_lines()
    {
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, Old);
        var many = Enumerable.Range(1, ReassessmentDesk.ItemsKept + 5)
            .Select(n => Chunk(Directive, $"7-{n:00}", Roles.Judge, $"New clause {n}."));
        _standards.Snapshots[New] = [.. Base, .. many];

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var directive = Assert.Single(Assert.Single(Record(result).reassessment!.systems).changes!);
        Assert.Equal(ReassessmentDesk.ItemsKept + 5, directive.added);
        Assert.Equal(ReassessmentDesk.ItemsKept, directive.items.Count);
        Assert.Contains($"...and {ReassessmentDesk.ItemsKept + 5 - ReassessmentComments.LinesShown} more.", Assert.Single(card.Comments));
    }

    [Fact]
    public async Task A_system_approved_against_a_snapshot_that_is_gone_is_affected()
    {
        var card = Card(4, "Branch Staffing Forecaster", "Approved");
        Approved(card, "snap-dddddddddddddddd");
        var board = new FakeBoard(card);

        var result = await Processor(board).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.Affected, system.outcome);
        Assert.True(system.flagged);
        Assert.Contains("no longer in the standards database", Assert.Single(card.Comments));
    }

    [Fact]
    public async Task A_work_item_of_another_type_in_the_list_is_not_a_system()
    {
        var system = Card(4, "Branch Staffing Forecaster", "Approved");
        var other = new FakeWorkItemGate(new Registration("A requirement", "", "", "", "", "", WorkItemType: "Requirement")) { Id = 12 };
        other.Save("Approved", Reviewer, 3);
        Approved(system, New);

        var result = await Processor(new FakeBoard(system, other)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal([4L], Record(result).reassessment!.systems.Select(found => found.workItemId).ToArray());
        Assert.Empty(other.TakenBack);
    }

    // ---- The files attached to a card (essential outcome 4D; 11 Nov 2026) ----

    private const string ReportId = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string OtherId = "d3cbc148-a333-487c-91f7-16b0a75f6407";

    private static CardAttachment Attachment(string id, string name) => new(id, name, 31, "");

    private static ArtefactDoc Collected(string id, string name) =>
        new(id, name, 31, new string('a', 64), "https://gatehouseevidence.invalid/evidence/artefacts/" + new string('a', 64), Reviewer, "aad", null, 19, null, null);

    /// <summary>A system that was assessed with one file on its card and approved against the
    /// snapshot of the check.</summary>
    private FakeWorkItemGate ApprovedWithAFile()
    {
        var card = Card(5, "Card Eligibility Screener", "Approved");
        card.Attachments[19] = [Attachment(ReportId, "impact-assessment.md")];
        Approved(card, New, artefacts: [Collected(ReportId, "impact-assessment.md")]);
        return card;
    }

    [Fact]
    public async Task A_system_whose_files_are_the_ones_its_approval_was_bound_to_is_current()
    {
        var card = ApprovedWithAFile();

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.Current, false), (system.outcome, system.flagged));
        Assert.Empty(card.TakenBack);
        // The files are read at the revision the card was read at, so both are of one moment.
        Assert.Equal([23], card.AttachmentsAsked);
    }

    [Theory]
    [InlineData("added", "1 added, 0 taken away, 0 renamed")]
    [InlineData("taken away", "0 added, 1 taken away, 0 renamed")]
    [InlineData("replaced", "1 added, 1 taken away, 0 renamed")]
    [InlineData("renamed", "0 added, 0 taken away, 1 renamed")]
    public async Task A_system_whose_files_changed_after_its_approval_is_named_with_what_changed(string change, string counted)
    {
        var card = ApprovedWithAFile();
        card.Attachments[22] = change switch
        {
            "added" => [Attachment(ReportId, "impact-assessment.md"), Attachment(OtherId, "results.measures.json")],
            "taken away" => [],
            "replaced" => [Attachment(OtherId, "impact-assessment.md")],
            _ => [Attachment(ReportId, "impact assessment of March.md")],
        };

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.FilesChanged, false), (system.outcome, system.flagged));
        Assert.Equal(
            $"The files attached to the card were changed after run run-0000000000000005 was approved: {counted}. " +
            "The approval was bound to the files as they were.",
            system.why);
        Assert.Equal(("run-0000000000000005", New), (system.approvedRunId, system.lastAssessedSnapshot));
        Assert.Empty(card.TakenBack); // a preview writes nothing
    }

    [Fact]
    public async Task A_flag_sends_back_a_system_whose_files_changed_and_the_card_says_so()
    {
        var card = ApprovedWithAFile();
        card.Attachments[22] = [Attachment(ReportId, "impact-assessment.md"), Attachment(OtherId, "results <new>.measures.json")];

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal((SystemOutcomes.FilesChanged, true), (system.outcome, system.flagged));
        Assert.Equal([("Approved", "New")], card.TakenBack);
        var comment = Assert.Single(card.Comments);
        Assert.Contains("<b>The files attached to this system were changed after it was approved.</b>", comment);
        Assert.Contains("1 added, 0 taken away, 0 renamed", comment);
        Assert.Contains("The approval of run run-0000000000000005 stays on record for the registration, the files and the standards it was made against.", comment);
        Assert.Contains("To assess it again, move the card to Drafting.", comment);
        Assert.Equal(SystemOutcomes.FilesChanged, Assert.Single(_timeline.Actions(HubActions.ReassessmentNeeded)).facts!["outcome"]);
        // The approval stays on record: it was true for what it was made against.
        Assert.Equal(RunState.Approved.ToString(), _runs.Records["run-0000000000000005"].state);
    }

    [Fact]
    public async Task A_system_approved_before_files_were_collected_is_not_held_against_its_files()
    {
        var card = Card(5, "Card Eligibility Screener", "Approved");
        card.Attachments[22] = [Attachment(ReportId, "impact-assessment.md")];
        Approved(card, New); // a binding of an earlier build: the registration alone

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Flag), CancellationToken.None);

        Assert.Equal(SystemOutcomes.Current, Assert.Single(Record(result).reassessment!.systems).outcome);
        Assert.Empty(card.AttachmentsAsked);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_changed_registration_is_named_as_such_also_when_the_files_changed()
    {
        var card = ApprovedWithAFile();
        card.Attachments[22] = [];
        card.Card = card.Card with { Description = "Nobody reviews a refusal." };

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal(SystemOutcomes.RegistrationChanged, Assert.Single(Record(result).reassessment!.systems).outcome);
    }

    [Fact]
    public async Task A_system_whose_files_changed_is_named_before_the_standards_are_looked_at()
    {
        // Approved against the old snapshot, and a file was added: the files come first, because
        // the approval no longer covers the system whatever the standards say.
        var card = Card(5, "Card Eligibility Screener", "Approved", Directive);
        card.Attachments[19] = [Attachment(ReportId, "impact-assessment.md")];
        Approved(card, Old, artefacts: [Collected(ReportId, "impact-assessment.md")]);
        card.Attachments[22] = [];

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.FilesChanged, system.outcome);
        Assert.Null(system.changes);
    }

    // ---- The measures of the organization (essential outcomes 6 and 6B; 11 Nov 2026) ----

    private static readonly Measure Accuracy =
        new("test-set-accuracy", "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null, null, null);

    private static readonly Measure Gap =
        new("outcome-gap", "Gap in outcomes between two groups", "output", "fairness", "points", null, 5m, 90, null, null, null, null);

    private static MeasureOutcomeDoc Held(Measure measure, string result = "met") => new(
        "f-" + measure.Id, measure.Id, measure.Fingerprint(), measure.Title, measure.Kind, measure.Criterion, measure.Unit,
        measure.AtLeast, measure.AtMost, measure.MaxAgeDays, measure.MaxChange, measure.Supports, result, "why",
        null, null, null, null, null, null, null, null);

    /// <summary>A system approved against the snapshot of the check, whose assessment held the
    /// measures of a catalog and judged the requirements of the AI Strategy.</summary>
    private FakeWorkItemGate ApprovedUnder(long id, MeasureCatalog? catalog, params MeasureOutcomeDoc[] outcomes)
    {
        var card = Card(id, $"System {id}", "Approved");
        var run = Approved(card, New);
        _runs.Records[run.id] = run with
        {
            measures = catalog is null ? null : new MeasuresDoc(catalog.Id, outcomes, [], null),
            findings =
            [
                new FindingDoc("f1", "ai-strategy/people/v2", Strategy, "People", "https://standards.invalid/people", "met", "", "high", "why", null),
                new FindingDoc("f2", "directive-on-automated-decision-making/5-1/v1", Directive, "5.1", "https://standards.invalid/5-1", "not applicable", "", "high", "why", null),
            ],
            scope = [new ScopeDoc("s1", [Directive], ["directive-on-automated-decision-making/5-1/v1"], ScopeAnswers.No, null, "", "high", "why", null)],
        };
        return card;
    }

    /// <summary>One check of a register of one card. A second check in a test gets its own
    /// label: with the same label it is the same check, and the hub answers with the first.</summary>
    private async Task<SystemCheckDoc> CheckOne(
        FakeWorkItemGate card, MeasureCatalog now, string mode = ReassessmentModes.Preview, string label = "ops-7/1")
    {
        var result = await Processor(new FakeBoard(card), measures: now).HandleAsync(Check(New, mode, label), CancellationToken.None);
        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(card.Id, system.workItemId);
        return system;
    }

    [Fact]
    public async Task A_system_approved_under_the_measures_of_today_is_current()
    {
        var catalog = new MeasureCatalog([Accuracy, Gap]);
        var card = ApprovedUnder(5, catalog, Held(Accuracy), Held(Gap, "not applicable"));

        var system = await CheckOne(card, catalog, ReassessmentModes.Flag);

        Assert.Equal((SystemOutcomes.Current, false), (system.outcome, system.flagged));
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_changed_threshold_names_a_system_the_measure_was_held_against()
    {
        var then = new MeasureCatalog([Accuracy, Gap]);
        var now = new MeasureCatalog([Accuracy with { AtLeast = 95m }, Gap]);
        var card = ApprovedUnder(5, then, Held(Accuracy), Held(Gap, "not applicable"));

        var system = await CheckOne(card, now);

        Assert.Equal((SystemOutcomes.MeasuresChanged, false), (system.outcome, system.flagged));
        Assert.Equal(
            $"The measures of the organization changed since run run-0000000000000005 was approved (it was held against {then.Id}, and the measures are now {now.Id}). " +
            "For this system: 1 changed (test-set-accuracy).",
            system.why);
        Assert.Equal(("run-0000000000000005", New), (system.approvedRunId, system.lastAssessedSnapshot));
    }

    [Fact]
    public async Task A_change_to_a_measure_that_is_not_for_the_system_does_not_touch_it()
    {
        var then = new MeasureCatalog([Accuracy, Gap with { Systems = [9] }]);
        var now = new MeasureCatalog([Accuracy, Gap with { Systems = [9], AtMost = 3m }]);
        var card = ApprovedUnder(5, then, Held(Accuracy), Held(Gap with { Systems = [9] }, "not applicable"));

        Assert.Equal(SystemOutcomes.Current, (await CheckOne(card, now, ReassessmentModes.Flag)).outcome);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_new_measure_names_the_systems_it_is_for_by_the_requirements_their_approved_assessment_judged()
    {
        var then = new MeasureCatalog([Accuracy]);
        var underStrategy = Gap with { Id = "under-the-strategy", Supports = "ai-strategy/people" };
        var underDirective = Gap with { Id = "under-the-directive", Supports = "directive-on-automated-decision-making/6-3-2" };
        var underLeftOutClause = Gap with { Id = "under-the-scope-clause", Supports = "directive-on-automated-decision-making/5-1" };
        var card = ApprovedUnder(5, then, Held(Accuracy));

        // The approved assessment judged the AI Strategy and left the Directive out by its scope.
        var system = await CheckOne(card, new MeasureCatalog([Accuracy, underStrategy, underDirective, underLeftOutClause]));

        Assert.Equal(SystemOutcomes.MeasuresChanged, system.outcome);
        Assert.EndsWith("For this system: 1 new (under-the-strategy).", system.why);
    }

    [Fact]
    public async Task A_measure_that_is_gone_names_a_system_it_was_held_against()
    {
        var then = new MeasureCatalog([Accuracy, Gap]);
        var card = ApprovedUnder(5, then, Held(Accuracy), Held(Gap, "not met"));

        var system = await CheckOne(card, new MeasureCatalog([Accuracy]));

        Assert.Equal(SystemOutcomes.MeasuresChanged, system.outcome);
        Assert.EndsWith("For this system: 1 retired (outcome-gap).", system.why);
    }

    [Fact]
    public async Task A_system_approved_before_measures_were_held_is_named_when_a_measure_is_for_it()
    {
        var card = ApprovedUnder(5, catalog: null);
        var now = new MeasureCatalog([Accuracy, Gap with { Systems = [9] }]);

        var system = await CheckOne(card, now);

        Assert.Equal(SystemOutcomes.MeasuresChanged, system.outcome);
        Assert.Equal(
            $"The measures of the organization changed since run run-0000000000000005 was approved (it was held against no measure, and the measures are now {now.Id}). " +
            "For this system: 1 new (test-set-accuracy).",
            system.why);
    }

    [Fact]
    public async Task A_system_approved_before_measures_were_held_is_current_when_no_measure_is_for_it()
    {
        var card = ApprovedUnder(5, catalog: null);

        Assert.Equal(SystemOutcomes.Current, (await CheckOne(card, new MeasureCatalog([Gap with { Systems = [9] }]))).outcome);
        Assert.Equal(SystemOutcomes.Current, (await CheckOne(ApprovedUnder(6, catalog: null), MeasureCatalog.None, label: "ops-7/2")).outcome);
    }

    [Fact]
    public async Task A_measure_for_another_risk_tier_does_not_name_the_system()
    {
        // The card says Level II.
        var forLevelOne = Gap with { Id = "for-level-one", RiskTiers = ["Level I"] };
        var forLevelTwo = Gap with { Id = "for-level-two", RiskTiers = ["Level II", "Level III"] };

        Assert.Equal(SystemOutcomes.Current, (await CheckOne(ApprovedUnder(5, catalog: null), new MeasureCatalog([forLevelOne]))).outcome);

        var system = await CheckOne(ApprovedUnder(6, catalog: null), new MeasureCatalog([forLevelOne, forLevelTwo]), label: "ops-7/2");
        Assert.Equal(SystemOutcomes.MeasuresChanged, system.outcome);
        Assert.EndsWith("For this system: 1 new (for-level-two).", system.why);
    }

    [Fact]
    public async Task A_flag_sends_back_a_system_whose_measures_changed_and_the_card_says_which()
    {
        var then = new MeasureCatalog([Accuracy]);
        var now = new MeasureCatalog([Accuracy with { AtLeast = 95m }]);
        var card = ApprovedUnder(5, then, Held(Accuracy));

        var system = await CheckOne(card, now, ReassessmentModes.Flag);

        Assert.Equal((SystemOutcomes.MeasuresChanged, true), (system.outcome, system.flagged));
        Assert.Equal([("Approved", "New")], card.TakenBack);
        var comment = Assert.Single(card.Comments);
        Assert.Contains("<b>The measures of the organization changed since this system was approved.</b>", comment);
        Assert.Contains("For this system: 1 changed (test-set-accuracy).", comment);
        Assert.Contains("stays on record", comment);
        Assert.Contains("To assess it again, move the card to Drafting.", comment);
        Assert.Equal(SystemOutcomes.MeasuresChanged, Assert.Single(_timeline.Actions(HubActions.ReassessmentNeeded)).facts!["outcome"]);
    }

    [Fact]
    public async Task A_change_of_the_standards_is_named_before_a_change_of_the_measures()
    {
        var then = new MeasureCatalog([Accuracy]);
        var card = Card(5, "System 5", "Approved", Directive);
        var run = Approved(card, Old);
        _runs.Records[run.id] = run with { measures = new MeasuresDoc(then.Id, [Held(Accuracy)], [], null), findings = [], scope = [] };

        var system = await CheckOne(card, new MeasureCatalog([Accuracy with { AtLeast = 95m }]));

        Assert.Equal(SystemOutcomes.Affected, system.outcome);
        Assert.NotNull(system.changes);
    }

    [Fact]
    public async Task A_system_whose_standards_changed_where_it_does_not_read_is_still_named_for_its_measures()
    {
        var then = new MeasureCatalog([Accuracy]);
        var card = Card(5, "System 5", "Approved");
        var run = Approved(card, Old);
        _runs.Records[run.id] = run with { measures = new MeasuresDoc(then.Id, [Held(Accuracy)], [], null), findings = [], scope = [] };

        // Between the two snapshots only a paragraph of context changed, which no assessment reads.
        var result = await Processor(new FakeBoard(card), pinned: Quiet, measures: new MeasureCatalog([Accuracy with { AtLeast = 95m }]))
            .HandleAsync(Check(Quiet, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.MeasuresChanged, system.outcome);
        Assert.Null(system.changes);
    }

    [Fact]
    public async Task A_hub_that_was_given_no_catalog_does_not_look_at_the_measures()
    {
        var card = ApprovedUnder(5, new MeasureCatalog([Accuracy]), Held(Accuracy));

        var result = await Processor(new FakeBoard(card)).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Equal(SystemOutcomes.Current, Assert.Single(Record(result).reassessment!.systems).outcome);
    }

    [Fact]
    public void The_requirements_a_run_judged_are_the_ones_of_its_findings_less_the_instruments_its_scope_left_out()
    {
        var card = ApprovedUnder(5, catalog: null);

        Assert.Equal(["ai-strategy/people"], MeasureDesk.JudgedOf(_runs.Records["run-0000000000000005"]).ToArray());
        Assert.Empty(MeasureDesk.JudgedOf(_runs.Records["run-0000000000000005"] with { findings = null, scope = null }));
    }

    [Theory]
    [InlineData(ScopeAnswers.Yes, null, true)]
    [InlineData(ScopeAnswers.UnableToDetermine, true, true)]
    [InlineData(ScopeAnswers.UnableToDetermine, false, false)]
    [InlineData(ScopeAnswers.No, null, false)]
    public void The_requirements_of_an_instrument_count_as_judged_when_its_scope_decision_had_them_judged(string applies, bool? judged, bool counted)
    {
        ApprovedUnder(5, catalog: null);
        var run = _runs.Records["run-0000000000000005"];
        var decided = run with { scope = [run.scope![0] with { applies = applies, judged = judged }] };

        Assert.Equal(
            counted ? ["ai-strategy/people", "directive-on-automated-decision-making/5-1"] : ["ai-strategy/people"],
            MeasureDesk.JudgedOf(decided).Order(StringComparer.Ordinal).ToArray());
    }

    // ---- The end of an attestation (essential outcome 4D; 12 Nov 2026) ----

    private static string DayFromNow(int days) =>
        DateTimeOffset.UtcNow.AddDays(days).UtcDateTime.ToString("yyyy-MM-dd", global::System.Globalization.CultureInfo.InvariantCulture);

    private static AttestationDoc Attested(string validUntil, string? notCounted = null) => new(
        "a-" + validUntil, "people.attestation.json", new string('f', 64), "ai-strategy/people/v2",
        "A staff member decides every refusal.", validUntil, Reviewer, "aad", DateTimeOffset.UtcNow.AddDays(-30), 20, "f1", notCounted);

    /// <summary>A system approved against the snapshot of the check, whose assessment showed these attestations.</summary>
    private FakeWorkItemGate ApprovedWith(long id, params AttestationDoc[] attestations)
    {
        var card = ApprovedUnder(id, catalog: null);
        var run = _runs.Records[$"run-000000000000000{id}"];
        _runs.Records[run.id] = run with { attestations = attestations };
        return card;
    }

    [Fact]
    public async Task A_system_whose_attestations_still_hold_is_current()
    {
        // The last day is today: it still holds.
        var card = ApprovedWith(5, Attested(DayFromNow(0)), Attested(DayFromNow(200)));

        var system = await CheckOne(card, MeasureCatalog.None, ReassessmentModes.Flag);

        Assert.Equal((SystemOutcomes.Current, false), (system.outcome, system.flagged));
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task An_attestation_that_ended_since_the_approval_names_the_system()
    {
        var yesterday = DayFromNow(-1);
        var card = ApprovedWith(5, Attested(yesterday), Attested(DayFromNow(200)));

        var system = await CheckOne(card, MeasureCatalog.None);

        Assert.Equal((SystemOutcomes.AttestationEnded, false), (system.outcome, system.flagged));
        Assert.Equal(
            "1 attestation(s) that counted when run run-0000000000000005 was assessed reached their last day since: " +
            $"the one for ai-strategy/people/v2 held until {yesterday}. The approval rested on the word of a person as it stood.",
            system.why);
        Assert.Equal(("run-0000000000000005", New), (system.approvedRunId, system.lastAssessedSnapshot));
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task An_attestation_that_never_counted_names_no_system()
    {
        var card = ApprovedWith(5, Attested(DayFromNow(-300), notCounted: "It held until then."));

        Assert.Equal(SystemOutcomes.Current, (await CheckOne(card, MeasureCatalog.None, ReassessmentModes.Flag)).outcome);
        Assert.Empty(card.TakenBack);
    }

    [Fact]
    public async Task A_flag_sends_back_a_system_whose_attestation_ended_and_the_card_says_which()
    {
        var yesterday = DayFromNow(-1);
        var card = ApprovedWith(5, Attested(yesterday));

        var system = await CheckOne(card, MeasureCatalog.None, ReassessmentModes.Flag);

        Assert.Equal((SystemOutcomes.AttestationEnded, true), (system.outcome, system.flagged));
        Assert.Equal([("Approved", "New")], card.TakenBack);
        var comment = Assert.Single(card.Comments);
        Assert.Contains("<b>An attestation this approval rested on reached its last day.</b>", comment);
        Assert.Contains($"the one for ai-strategy/people/v2 held until {yesterday}", comment);
        Assert.Contains("To attest again, a person attaches the statement again to this card.", comment);
        Assert.Contains("stays on record", comment);
        Assert.Contains("To assess it again, move the card to Drafting.", comment);
        Assert.Equal(SystemOutcomes.AttestationEnded, Assert.Single(_timeline.Actions(HubActions.ReassessmentNeeded)).facts!["outcome"]);
    }

    [Fact]
    public async Task A_change_of_the_measures_is_named_before_the_end_of_an_attestation_and_a_change_of_the_standards_before_both()
    {
        var then = new MeasureCatalog([Accuracy]);
        var card = ApprovedUnder(5, then, Held(Accuracy));
        var run = _runs.Records["run-0000000000000005"];
        _runs.Records[run.id] = run with { attestations = [Attested(DayFromNow(-1))] };

        Assert.Equal(SystemOutcomes.MeasuresChanged, (await CheckOne(card, new MeasureCatalog([Accuracy with { AtLeast = 95m }]))).outcome);

        // Approved against the old snapshot, whose clause 6.3.1 changed, on a card that names the Directive.
        var other = Card(6, "System 6", "Approved", Directive);
        var older = Approved(other, Old);
        _runs.Records[older.id] = older with { attestations = [Attested(DayFromNow(-1))], findings = [], scope = [] };

        Assert.Equal(SystemOutcomes.Affected, (await CheckOne(other, MeasureCatalog.None, label: "ops-7/2")).outcome);
    }

    [Fact]
    public async Task A_system_whose_standards_changed_where_it_does_not_read_is_still_named_for_its_attestation()
    {
        var card = Card(5, "System 5", "Approved");
        var run = Approved(card, Old);
        _runs.Records[run.id] = run with { attestations = [Attested(DayFromNow(-1))], findings = [], scope = [] };

        // Between the two snapshots only a paragraph of context changed, which no assessment reads.
        var result = await Processor(new FakeBoard(card), pinned: Quiet)
            .HandleAsync(Check(Quiet, ReassessmentModes.Preview), CancellationToken.None);

        var system = Assert.Single(Record(result).reassessment!.systems);
        Assert.Equal(SystemOutcomes.AttestationEnded, system.outcome);
        Assert.Null(system.changes);
    }

    [Fact]
    public async Task A_check_that_is_taken_up_again_holds_the_attestations_against_the_day_it_was_made()
    {
        var card = ApprovedWith(5, Attested(DayFromNow(-1)));
        var board = new FakeBoard(card);
        var first = await Processor(board).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);
        Assert.Equal(SystemOutcomes.AttestationEnded, Assert.Single(Record(first).reassessment!.systems).outcome);

        // The same check, as if it had been made two days ago and cut before it read this system.
        // On that day the attestation still held, and the clock of today does not change that.
        var record = Record(first);
        _runs.Records[record.id] = record with
        {
            state = RunState.Drafting.ToString(),
            createdAt = DateTimeOffset.UtcNow.AddDays(-2),
            reassessment = record.reassessment! with { systems = [] },
        };

        var again = await Processor(board).HandleAsync(Check(New, ReassessmentModes.Preview, delivery: "delivery-check-2"), CancellationToken.None);

        Assert.Equal(record.id, again.RunId);
        Assert.Equal(SystemOutcomes.Current, Assert.Single(Record(again).reassessment!.systems).outcome);
    }

    [Theory]
    [InlineData(SystemOutcomes.Affected)]
    [InlineData(SystemOutcomes.RegistrationChanged)]
    [InlineData(SystemOutcomes.FilesChanged)]
    [InlineData(SystemOutcomes.MeasuresChanged)]
    [InlineData(SystemOutcomes.AttestationEnded)]
    [InlineData(SystemOutcomes.NoApproval)]
    public void The_reason_of_a_check_is_shown_on_the_card_as_text_whatever_it_holds(string outcome)
    {
        var system = new SystemCheckDoc(4, "T", "Approved", 23, outcome, "a <script>why</script>", "run-1", Old);

        var comment = ReassessmentComments.Flagged(system, New, "run-check");

        Assert.Contains("a &lt;script&gt;why&lt;/script&gt;", comment);
        Assert.DoesNotContain("<script>", comment);
    }

    [Fact]
    public void The_outcomes_that_send_a_card_back_are_the_six_that_void_an_approval()
    {
        Assert.Equal(
            ["affected", "attestation ended", "files changed", "measures changed", "no approval on record", "registration changed"],
            SystemOutcomes.Flagged.Order(StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void The_comment_shows_the_first_lines_of_an_instrument_and_counts_the_rest_and_links_only_https()
    {
        var items = Enumerable.Range(1, 9)
            .Select(n => new ChangedItemDoc(ChangeKinds.New, ChangeParts.Requirement, $"d/{n}", $"Clause {n}",
                n == 1 ? "javascript:alert(1)" : $"https://standards.invalid/{n}", null, $"d/{n}/v1", "a requirement that was not judged before"))
            .ToArray();
        var system = new SystemCheckDoc(4, "T", "Approved", 23, SystemOutcomes.Affected, "why", "run-1", Old,
            [new InstrumentChangeDoc(Directive, 9, 0, 0, items)]);

        var comment = ReassessmentComments.Flagged(system, New, "run-check");

        Assert.Contains("<li>new requirement: Clause 1 (a requirement that was not judged before)</li>", comment); // no link for what is not https
        Assert.Contains("<a href=\"https://standards.invalid/2\">Clause 2</a>", comment);
        Assert.Contains($"<a href=\"https://standards.invalid/{ReassessmentComments.LinesShown}\">", comment);
        Assert.DoesNotContain($"https://standards.invalid/{ReassessmentComments.LinesShown + 1}", comment);
        Assert.Contains($"<li>...and {9 - ReassessmentComments.LinesShown} more.</li>", comment);
        Assert.DoesNotContain("javascript", comment);
    }

    // What the daily timer saw of the official pages rides on its preview (13 Nov 2026; decision
    // 47). The hub keeps it on the record of the check and fetches no page itself.

    private const string Predicted = "snap-dddddddddddddddd";

    private static string TimerCheck(string watch, string mode = ReassessmentModes.Preview) =>
        Check(New, mode, "timer/2026-11-14", "delivery-timer-1")
            .Replace("\"label\":\"timer/2026-11-14\"", "\"label\":\"timer/2026-11-14\",\"watch\":" + watch);

    [Fact]
    public async Task The_check_of_the_timer_keeps_what_the_timer_saw_beside_what_the_hub_found()
    {
        var watch = "{\"predictedSnapshotId\":\"" + Predicted + "\",\"chunks\":383,\"documents\":[" +
                    "{\"name\":\"" + Directive + "\",\"new\":2,\"retire\":1,\"changed\":3},{\"name\":\"" + Strategy + "\",\"new\":0,\"retire\":0,\"changed\":1}]}";

        var result = await Processor(Board()).HandleAsync(TimerCheck(watch), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var check = Record(result);
        Assert.Equal(RunIdentity.ComputeReassessmentRunId(New, "preview", "timer/2026-11-14"), check.id);
        var kept = check.reassessment!.watch!;
        Assert.False(kept.asPublished);
        Assert.Equal((Predicted, 383), (kept.predictedSnapshotId, kept.chunks));
        Assert.Equal(
            new[] { new WatchedDocumentDoc(Directive, 2, 1, 3), new WatchedDocumentDoc(Strategy, 0, 0, 1) }, kept.documents.ToArray());
        Assert.Null(kept.notDone);
        // The check itself is what it is without a watch: five systems, each with its outcome.
        Assert.Equal(5, check.reassessment.systems.Count);
        Assert.Equal(RunState.Checked.ToString(), check.state);
    }

    [Fact]
    public async Task Pages_that_give_what_is_published_are_kept_as_such()
    {
        var result = await Processor(Board()).HandleAsync(
            TimerCheck("{\"predictedSnapshotId\":\"" + New + "\",\"chunks\":381,\"documents\":[]}"), CancellationToken.None);

        var kept = Record(result).reassessment!.watch!;
        Assert.True(kept.asPublished);
        Assert.Equal((New, 381), (kept.predictedSnapshotId, kept.chunks));
        Assert.Empty(kept.documents);
        var started = Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
        Assert.EndsWith(" The request says that the official pages give what is published: 381 chunks.", started.reason);
        Assert.Equal(("as published", "0"), (started.facts!["watch"], started.facts["watchDocuments"]));
    }

    [Fact]
    public async Task A_watch_that_was_not_done_is_on_the_record_with_its_reason_and_the_register_is_still_checked()
    {
        var result = await Processor(Board()).HandleAsync(
            TimerCheck("{\"notDone\":\"The standards database refused the run with the code 57P03. The log of the Intake holds the reason.\"}"), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var check = Record(result);
        var kept = check.reassessment!.watch!;
        Assert.False(kept.asPublished);
        Assert.Equal("The standards database refused the run with the code 57P03. The log of the Intake holds the reason.", kept.notDone);
        Assert.Null(kept.predictedSnapshotId);
        Assert.Equal(5, check.reassessment.systems.Count);
        var started = Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
        Assert.EndsWith(" The request says that the official pages could not be held against what is published.", started.reason);
        Assert.Equal("not done", started.facts!["watch"]);
    }

    [Fact]
    public async Task The_timeline_says_how_many_documents_differ_and_names_none()
    {
        var watch = "{\"predictedSnapshotId\":\"" + Predicted + "\",\"chunks\":383,\"documents\":[" +
                    "{\"name\":\"" + Directive + "\",\"new\":2,\"retire\":1,\"changed\":3},{\"name\":\"" + Strategy + "\",\"new\":0,\"retire\":0,\"changed\":1}]}";

        await Processor(Board()).HandleAsync(TimerCheck(watch), CancellationToken.None);

        var started = Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
        Assert.EndsWith(" The request says that the pages of 2 document(s) no longer give what is published.", started.reason);
        Assert.Equal(("differs", "2"), (started.facts!["watch"], started.facts["watchDocuments"]));
        Assert.DoesNotContain("the pages of 2 document(s) no longer give what is published: ", started.reason);
    }

    [Fact]
    public async Task A_check_that_carried_no_watch_has_none_and_the_timeline_says_none()
    {
        var result = await Processor(Board()).HandleAsync(Check(New, ReassessmentModes.Preview), CancellationToken.None);

        Assert.Null(Record(result).reassessment!.watch);
        var started = Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
        Assert.EndsWith($"The hub assesses against {New}.", started.reason);
        Assert.Equal(("none", "0"), (started.facts!["watch"], started.facts["watchDocuments"]));
    }

    [Fact]
    public async Task The_watch_stays_on_the_record_while_the_systems_are_added_to_it()
    {
        var result = await Processor(Board()).HandleAsync(
            TimerCheck("{\"predictedSnapshotId\":\"" + New + "\",\"chunks\":381,\"documents\":[]}"), CancellationToken.None);

        // Each system is saved as it is checked, and the record is written again each time.
        var check = Record(result);
        Assert.Equal(5, check.reassessment!.systems.Count);
        Assert.NotNull(check.reassessment.watch);
        Assert.True(check.reassessment.watch!.asPublished);
        Assert.Equal(381, check.reassessment.watch.chunks);
    }

    [Fact]
    public async Task A_second_delivery_of_the_timers_event_adds_nothing_and_keeps_the_first_watch()
    {
        var processor = Processor(Board());
        var first = await processor.HandleAsync(
            TimerCheck("{\"predictedSnapshotId\":\"" + New + "\",\"chunks\":381,\"documents\":[]}"), CancellationToken.None);
        var again = await processor.HandleAsync(
            TimerCheck("{\"notDone\":\"a later start saw nothing\"}").Replace("delivery-timer-1", "delivery-timer-2"), CancellationToken.None);

        // The id follows from the snapshot, the mode and the label of the day: one record a day.
        Assert.Equal(first.RunId, again.RunId);
        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.True(Record(first).reassessment!.watch!.asPublished);
        Assert.Single(_timeline.Actions(HubActions.RegisterCheckStarted));
    }

    [Fact]
    public async Task An_event_that_puts_a_watch_on_a_flag_is_refused_and_no_card_is_touched()
    {
        var board = Board();

        var result = await Processor(board).HandleAsync(
            TimerCheck("{\"predictedSnapshotId\":\"" + New + "\",\"chunks\":381,\"documents\":[]}", ReassessmentModes.Flag), CancellationToken.None);

        Assert.NotEqual(HubOutcome.Checked, result.Outcome);
        Assert.DoesNotContain(_runs.Records.Values, record => record.promptVersion == ReassessmentDesk.Kind);
        Assert.Empty(_timeline.Actions(HubActions.RegisterCheckStarted));
        Assert.Empty(_timeline.Actions(HubActions.ReassessmentNeeded));
        Assert.All(board.Cards.Values, card =>
        {
            Assert.Empty(card.Comments);
            Assert.Empty(card.TakenBack);
        });
    }
}
