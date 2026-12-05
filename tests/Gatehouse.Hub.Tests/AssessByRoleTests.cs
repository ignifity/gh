using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The assessment on a snapshot whose chunks have reviewed roles (knowledge base design of
/// 10 November, step 4): scope first, then only what people marked to be judged, each with its
/// detail. The instruments and their texts here are invented, in the shape of the real ones.
/// </summary>
public class AssessByRoleTests
{
    private const string Tea = "Directive on Automated Decision-Making";
    private const string Tool = "Algorithmic Impact Assessment";
    private const string Ethics = "AI ethics";

    private static readonly HubOptions Options = new("assessment-v7", "0", "gatehouse-judge", "snap-roles");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "A notice on the returns desk says an automated tool sorts the books. Error rates are sampled quarterly.");

    private static RequirementChunk Chunk(
        string document, string name, string role, string body, string[]? to = null, string kind = "section", string? title = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v1", document, title ?? $"{document} > {name}", 1, body, "https://standards.invalid/" + name)
        {
            Role = role,
            AttachTo = to ?? [],
            Kind = kind,
        };

    /// <summary>A small snapshot with every role: an instrument with two scope clauses and two
    /// judged clauses, a tool that follows its scope, and an instrument with no gate.</summary>
    private static readonly IReadOnlyList<RequirementChunk> Snapshot =
    [
        Chunk(Tea, "5-1", Roles.Gate, "5.1 This directive applies to any automated decision system in production."),
        Chunk(Tea, "5-2", Roles.Gate, "5.2 This directive excludes systems operating in test environments."),
        Chunk(Tea, "6-2-1", Roles.Judge, "6.2.1 Clients are given notice as prescribed in Appendix C."),
        Chunk(Tea, "6-3-2", Roles.Judge, "6.3.2 The outcomes of the system are monitored."),
        Chunk(Tea, "appendix-c-notice", Roles.Attach, "Level I: a notice in plain language. Level III: a notice with the proprietary parts named.",
            to: ["directive-on-automated-decision-making/6-2-1"], title: $"{Tea} > Appendix C > Notice"),
        Chunk(Tea, "1-1", Roles.Context, "1.1 This directive takes effect on a date."),
        Chunk(Tea, "definitions-automated-decision-system", Roles.Context,
            "automated decision system: Any technology that assists or replaces the judgment of a decision maker.",
            kind: SectionKinds.Definition, title: $"{Tea} > Appendix A - Definitions > automated decision system"),
        Chunk(Tea, "definitions-proprietary", Roles.Context, "proprietary: Owned by an entity.",
            kind: SectionKinds.Definition, title: $"{Tea} > Appendix A - Definitions > proprietary"),
        Chunk(Tool, "introduction", Roles.Gate, "The tool supports the directive.",
            to: ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
        Chunk(Tool, "impact-levels", Roles.Judge, "The impact level matches the facts."),
        Chunk(Ethics, "principle-1", Roles.Judge, "Be transparent about how and when AI is used."),
        Chunk(Ethics, "context", Roles.Context, "The principles were written in 2019."),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();

    private static AssessmentPrompt Prompt(string version = "assessment-v7") =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", version + ".md")));

    private static JudgeAnswer Met(string user) =>
        FakeJudge.Answer("met", "Error rates are sampled quarterly.", "high", "Shown.");

    private static FakeJudge Judge(Func<string, JudgeAnswer>? scope = null) => new(Met)
    {
        ScopeAnswers = scope ?? (_ => FakeJudge.Scope("yes", 1, "recommends approve or refer for odd sizes", "high", "Clause 1: it assists a decision.")),
    };

    private RunRecord NewRun(string promptVersion = "assessment-v7", EvaluationDoc? evaluation = null)
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, promptVersion), 5, 2, 1, promptVersion,
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-roles", evaluation: evaluation);
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke(FakeJudge judge, IReadOnlyList<RequirementChunk>? chunks = null, AssessmentPrompt? prompt = null) => new(
        _runs, _gate, judge, _evidence, new FakePromptShield(),
        _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(chunks ?? Snapshot)),
        prompt ?? Prompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    [Fact]
    public async Task Only_what_people_marked_to_be_judged_is_judged_after_the_scope_decisions()
    {
        var judge = Judge();
        var run = NewRun();

        var result = await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(AssessmentSpoke.ScopeVotes, judge.ScopeCalls); // one decision, asked three times, for the directive and the tool that follows it
        Assert.Equal(4, judge.Calls);      // four judge chunks; never a gate, an attached row, context or a definition
        var finished = _runs.Records[run.id];
        Assert.Equal(
        [
            "ai-ethics/principle-1/v1",
            "algorithmic-impact-assessment/impact-levels/v1",
            "directive-on-automated-decision-making/6-2-1/v1",
            "directive-on-automated-decision-making/6-3-2/v1",
        ], finished.findings!.Select(f => f.requirementId).Order(StringComparer.Ordinal));
        Assert.Equal(RunState.DraftPendingApproval.ToString(), finished.state);
        Assert.Equal(1, _gate.Moves);
    }

    [Fact]
    public async Task A_clause_goes_to_the_judge_with_its_attached_row_and_the_definitions_its_text_uses()
    {
        var judge = Judge();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        var notice = Assert.Single(judge.UserMessages, message => message.Contains("Text: 6.2.1 Clients are given notice"));
        Assert.Contains($"<<<detail>>>\n[{Tea} > Appendix C > Notice]\nLevel I: a notice in plain language.", notice);
        Assert.Contains("<<<definitions>>>\nproprietary: Owned by an entity.\n<<<end definitions>>>", notice); // the row uses the term
        var monitoring = Assert.Single(judge.UserMessages, message => message.Contains("Text: 6.3.2 The outcomes"));
        Assert.Contains("<<<detail>>>\n(none)\n<<<end detail>>>", monitoring);
        Assert.Contains("<<<definitions>>>\n(none)\n<<<end definitions>>>", monitoring);
        Assert.All(judge.UserMessages, message => Assert.DoesNotContain("takes effect on a date", message)); // context is never sent
    }

    [Fact]
    public async Task The_scope_decision_reads_the_numbered_clauses_their_definitions_and_the_registration()
    {
        var judge = Judge();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        Assert.Equal(AssessmentSpoke.ScopeVotes, judge.ScopeMessages.Count);
        var asked = Assert.Single(judge.ScopeMessages.Distinct()); // the same question each time
        Assert.Contains($"<<<instruments>>>\n{Tea}\n{Tool} (its scope follows the scope clauses below)\n<<<end instruments>>>", asked);
        Assert.Contains($"[1] ({Tea} > 5-1) 5.1 This directive applies to any automated decision system in production.", asked);
        Assert.Contains($"[2] ({Tea} > 5-2) 5.2 This directive excludes", asked);
        Assert.Contains("<<<definitions>>>\nautomated decision system: Any technology that assists", asked);
        Assert.DoesNotContain("proprietary: Owned", asked); // no scope clause uses that term
        Assert.Contains("System: Tamarack Shelf Sorter", asked);
        Assert.DoesNotContain("6.2.1", asked); // no requirement takes part in a scope decision
    }

    [Fact]
    public async Task An_instrument_the_scope_decision_does_not_cover_gets_one_finding_and_none_of_its_requirements_is_judged()
    {
        var judge = Judge(_ => FakeJudge.Scope("no", 1, "Sorts returned books onto shelving carts", "high", "Clause 1: sorting books decides nothing about a person."));
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(1, judge.Calls); // only the instrument with no gate is judged
        var findings = _runs.Records[run.id].findings!;
        Assert.Equal(3, findings.Count);
        var directive = Assert.Single(findings, f => f.instrument == Tea);
        Assert.Equal(FindingResults.NotApplicable, directive.result);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", directive.requirementId); // the clause the answer named
        Assert.Equal("https://standards.invalid/5-1", directive.citation);
        Assert.Equal("Sorts returned books onto shelving carts", directive.evidence);
        Assert.Equal(ConfidenceLevels.High, directive.confidence);
        Assert.Equal("Clause 1: sorting books decides nothing about a person.", directive.explanation);

        // The tool has no scope clause of its own: its finding cites its own chunk that says so,
        // with the same result, so the two instruments never disagree.
        var tool = Assert.Single(findings, f => f.instrument == Tool);
        Assert.Equal(FindingResults.NotApplicable, tool.result);
        Assert.Equal("algorithmic-impact-assessment/introduction/v1", tool.requirementId);
        Assert.StartsWith($"The scope of this instrument follows the scope clauses of the {Tea}.", tool.explanation);
        Assert.Equal(FindingResults.Met, Assert.Single(findings, f => f.instrument == Ethics).result);
    }

    [Fact]
    public async Task A_scope_that_cannot_be_decided_gives_unable_to_determine_and_says_what_the_owner_must_add()
    {
        var judge = Judge(_ => FakeJudge.Scope("unable to determine", 1, "", "medium", "The entry does not say whether the output is used to decide about a person."));
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var directive = Assert.Single(_runs.Records[run.id].findings!, f => f.instrument == Tea);
        Assert.Equal(FindingResults.UnableToDetermine, directive.result);
        Assert.Equal(ConfidenceLevels.Low, directive.confidence); // unable to determine is always low
        Assert.Contains("does not say whether the output is used to decide", directive.explanation);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("could not be decided from the registration", comment);
        Assert.Contains("does not say whether the output is used to decide", comment);
    }

    [Fact]
    public async Task A_yes_is_kept_on_the_run_record_and_is_not_a_finding()
    {
        var run = NewRun();

        await Spoke(Judge()).AssessAsync(run, CancellationToken.None);

        var finished = _runs.Records[run.id];
        var decision = Assert.Single(finished.scope!);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal([Tea, Tool], decision.instruments);
        Assert.Equal(["directive-on-automated-decision-making/5-1/v1", "directive-on-automated-decision-making/5-2/v1"], decision.gateIds);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", decision.decidedBy);
        Assert.Equal(ConfidenceLevels.High, decision.confidence); // the evidence is the registration's own words
        Assert.DoesNotContain(finished.findings!, f => f.requirementId.Contains("/5-1/"));
        Assert.Contains($"Scope: {Tea} and {Tool}: covers this system (high).", Assert.Single(_gate.Comments));
    }

    [Fact]
    public async Task A_high_scope_answer_without_the_registrations_own_words_is_kept_as_medium()
    {
        var judge = Judge(_ => FakeJudge.Scope("yes", 1, "The system clearly decides things.", "high", "Clause 1."));
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ConfidenceLevels.Medium, decision.confidence);
        Assert.NotNull(decision.adjustedBecause);
    }

    [Fact]
    public async Task A_clause_number_the_message_did_not_give_is_never_cited()
    {
        var judge = Judge(_ => FakeJudge.Scope("no", 9, "Sorts returned books onto shelving carts", "high", "No clause covers it."));
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Null(Assert.Single(_runs.Records[run.id].scope!).decidedBy);
        // The finding still cites a real clause of the instrument: its first scope clause.
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", Assert.Single(_runs.Records[run.id].findings!, f => f.instrument == Tea).requirementId);
    }

    [Fact]
    public async Task A_scope_answer_that_is_not_valid_twice_never_hides_requirements()
    {
        var judge = Judge(_ => new JudgeAnswer("not json", null, 300, 5));
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(2 * AssessmentSpoke.ScopeVotes, judge.ScopeCalls); // each vote has one retry
        Assert.Equal(4, judge.Calls);      // every requirement is still judged
        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal(ConfidenceLevels.Low, decision.confidence);
        Assert.Equal(AssessmentSpoke.ScopeNotDecided, decision.explanation);
        Assert.Equal("model output invalid", decision.adjustedBecause);
        Assert.Contains("the scope check gave no valid answer, so every requirement was judged", Assert.Single(_gate.Comments));
        Assert.Equal(2 * AssessmentSpoke.ScopeVotes + 4, _runs.Records[run.id].usage!.calls); // the scope calls are counted
        Assert.Equal([AssessmentSpoke.NoValidAnswer, AssessmentSpoke.NoValidAnswer, AssessmentSpoke.NoValidAnswer], decision.votes);
    }

    /// <summary>A scope check that answers each asking in turn with the answers given.</summary>
    private static FakeJudge JudgeWithVotes(params JudgeAnswer[] votes)
    {
        var next = 0;
        return Judge(_ => votes[(Interlocked.Increment(ref next) - 1) % votes.Length]);
    }

    private static JudgeAnswer No => FakeJudge.Scope("no", 1, "Sorts returned books onto shelving carts", "high", "Clause 1: sorting decides nothing about a person.");
    private static JudgeAnswer Yes => FakeJudge.Scope("yes", 1, "recommends approve or refer for odd sizes", "high", "Clause 1: it assists a decision.");
    private static JudgeAnswer Unable => FakeJudge.Scope("unable to determine", 1, "", "low", "The entry does not say what the recommendation is used for.");

    [Fact]
    public async Task One_yes_among_the_votes_is_enough_to_judge_the_requirements_and_the_reviewer_is_told()
    {
        // Leaving an instrument out hides its requirements. So a no needs every vote.
        var judge = JudgeWithVotes(No, Yes, No);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(4, judge.Calls); // the directive's requirements are judged
        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal(["no", "yes", "no"], decision.votes);
        Assert.Equal(ConfidenceLevels.Low, decision.confidence); // votes that do not agree are never better than low
        Assert.Contains("no, yes, no", decision.adjustedBecause);
        Assert.Equal("Clause 1: it assists a decision.", decision.explanation); // from the vote that gave the result
        Assert.DoesNotContain(_runs.Records[run.id].findings!, f => f.result == FindingResults.NotApplicable);
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("treated as covering this system", comment);
        Assert.Contains("answered no, yes, no", comment);
        Assert.Contains("Please check that this instrument covers the system", comment);
    }

    [Fact]
    public async Task Every_vote_must_say_no_before_an_instrument_is_left_out()
    {
        var judge = JudgeWithVotes(No, No, No);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal(["no", "no", "no"], decision.votes);
        Assert.Equal(ConfidenceLevels.High, decision.confidence);
        Assert.Null(decision.adjustedBecause);
        Assert.Equal(1, judge.Calls);
    }

    [Fact]
    public async Task Votes_of_no_and_unable_to_determine_give_unable_to_determine()
    {
        var judge = JudgeWithVotes(No, Unable, No);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ScopeAnswers.UnableToDetermine, decision.applies);
        Assert.Contains("no vote said yes, and not all said no", decision.adjustedBecause);
        Assert.Equal(FindingResults.UnableToDetermine, Assert.Single(_runs.Records[run.id].findings!, f => f.instrument == Tea).result);
        Assert.Equal(1, judge.Calls); // not judged, and the finding says what the owner must add
        // The reviewer sees that the scope check did not agree with itself.
        Assert.Contains("answered no, unable to determine, no", Assert.Single(_gate.Comments));
    }

    [Fact]
    public async Task One_vote_with_no_valid_answer_counts_as_yes()
    {
        var judge = JudgeWithVotes(No, new JudgeAnswer("not json", null, 300, 5), new JudgeAnswer("not json", null, 300, 5), No, No);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        // Asked in turn: vote 1 no; vote 2 not valid, its retry not valid; vote 3 no.
        var decision = Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Contains(AssessmentSpoke.NoValidAnswer, decision.votes!);
        Assert.Equal(AssessmentSpoke.ScopeNotDecided, decision.explanation);
        Assert.Equal(4, judge.Calls);
        // The comment shows every vote, not only the one that failed: two votes said no.
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("answered no, no valid answer, no", comment);
        Assert.Contains("Please check that this instrument covers the system", comment);
    }

    [Fact]
    public async Task When_no_vote_gives_a_valid_answer_the_comment_says_so_plainly()
    {
        var judge = JudgeWithVotes(new JudgeAnswer("not json", null, 300, 5));

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        Assert.Equal(6, judge.ScopeCalls); // three votes, each asked twice
        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("the scope check gave no valid answer, so every requirement was judged", comment);
        Assert.DoesNotContain("answered no valid answer", comment);
    }

    [Fact]
    public async Task Votes_that_agree_are_not_called_a_disagreement()
    {
        await Spoke(JudgeWithVotes(Unable, Unable, Unable)).AssessAsync(NewRun(), CancellationToken.None);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("could not be decided from the registration, so its requirements were not judged. The entry does not say", comment);
        Assert.DoesNotContain("The scope check was asked", comment);
    }

    [Fact]
    public async Task The_votes_are_in_the_evidence_file_and_on_the_timeline()
    {
        await Spoke(JudgeWithVotes(No, Yes, No)).AssessAsync(NewRun(), CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        var decision = Assert.Single(json.RootElement.GetProperty("scope").EnumerateArray());
        Assert.Equal(["no", "yes", "no"], decision.GetProperty("votes").EnumerateArray().Select(v => v.GetString()!));
        Assert.Equal("no; yes; no", Assert.Single(_timeline.Actions(HubActions.ScopeDecided)).facts!["votes"]);
    }

    [Fact]
    public async Task A_resumed_run_does_not_decide_the_scope_twice()
    {
        var first = Judge(_ => FakeJudge.Scope("no", 1, "Sorts returned books onto shelving carts", "high", "Clause 1."));
        var run = NewRun();
        await Spoke(first).AssessAsync(run, CancellationToken.None);
        var saved = _runs.Records[run.id];

        // The same run again from Drafting, as after a crash before the evidence was written. A
        // model that would now say yes is never asked: the saved decision stands.
        _runs.Records[run.id] = saved with { state = RunState.Drafting.ToString() };
        var second = Judge();
        await Spoke(second).AssessAsync(_runs.Records[run.id], CancellationToken.None);

        Assert.Equal(0, second.ScopeCalls);
        Assert.Equal(0, second.Calls); // the three findings are already saved
        Assert.Single(_runs.Records[run.id].scope!);
        Assert.Equal(3, _runs.Records[run.id].findings!.Count);
        Assert.Single(_timeline.Actions(HubActions.ScopeDecided));
    }

    [Fact]
    public async Task The_evidence_file_holds_each_scope_decision_with_its_clauses_and_each_requirement_with_what_was_read_beside_it()
    {
        await Spoke(Judge()).AssessAsync(NewRun(), CancellationToken.None);

        using var json = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        var decision = Assert.Single(json.RootElement.GetProperty("scope").EnumerateArray());
        Assert.Equal("yes", decision.GetProperty("applies").GetString());
        Assert.Equal(2, decision.GetProperty("clauses").GetArrayLength());
        Assert.Equal("5.1 This directive applies to any automated decision system in production.", decision.GetProperty("clauses")[0].GetProperty("text").GetString());
        Assert.Equal("automated decision system: Any technology that assists or replaces the judgment of a decision maker.",
            Assert.Single(decision.GetProperty("definitions").EnumerateArray()).GetProperty("text").GetString());

        var requirements = json.RootElement.GetProperty("requirements");
        Assert.Equal(4, requirements.GetArrayLength()); // what was judged, not the whole snapshot
        var notice = Assert.Single(requirements.EnumerateArray(), r => r.GetProperty("id").GetString()!.EndsWith("/6-2-1/v1"));
        Assert.StartsWith("Level I: a notice in plain language.", Assert.Single(notice.GetProperty("attached").EnumerateArray()).GetProperty("text").GetString());
        Assert.Equal("proprietary: Owned by an entity.", Assert.Single(notice.GetProperty("definitions").EnumerateArray()).GetProperty("text").GetString());
    }

    [Fact]
    public async Task The_scope_decision_is_on_the_timeline_without_any_text_about_the_registration()
    {
        var judge = Judge(_ => FakeJudge.Scope("no", 1, "Sorts returned books onto shelving carts", "high", "Sorting books decides nothing about a person."));

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        var entry = Assert.Single(_timeline.Actions(HubActions.ScopeDecided));
        Assert.Equal("no", entry.facts!["applies"]);
        Assert.Equal($"{Tea}; {Tool}", entry.facts["instruments"]);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", entry.facts["decidedBy"]);
        Assert.Contains("its requirements are not judged and it gets one finding", entry.reason);
        Assert.All(_timeline.Docs.Values, doc =>
        {
            var text = doc.reason + string.Join(" ", doc.facts?.Values ?? []);
            Assert.DoesNotContain("Sorts returned books", text);
            Assert.DoesNotContain("decides nothing about a person", text);
        });
    }

    [Fact]
    public async Task A_prompt_without_a_scope_part_judges_the_judge_chunks_and_decides_no_scope()
    {
        // The comparison "an earlier prompt on judged chunks only": no scope decision is made,
        // so every instrument applies, and the earlier message has no place for the detail.
        var judge = Judge();
        var run = NewRun("assessment-v4");

        await Spoke(judge, prompt: Prompt("assessment-v4")).AssessAsync(run, CancellationToken.None);

        Assert.Equal(0, judge.ScopeCalls);
        Assert.Equal(4, judge.Calls);
        Assert.Null(_runs.Records[run.id].scope);
        Assert.All(judge.UserMessages, message => Assert.DoesNotContain("<<<detail>>>", message));
    }

    [Fact]
    public async Task A_snapshot_without_roles_is_judged_chunk_by_chunk_even_by_a_prompt_with_a_scope_part()
    {
        IReadOnlyList<RequirementChunk> plain =
        [
            new("ai-strategy/people/v1", "AI Strategy", "People", 1, "People remain accountable.", "https://standards.invalid/people"),
            new("ai-strategy/adoption/v1", "AI Strategy", "Adoption", 1, "Uses align.", "https://standards.invalid/adoption"),
        ];
        var judge = Judge();
        var run = NewRun();

        await Spoke(judge, plain).AssessAsync(run, CancellationToken.None);

        Assert.Equal(0, judge.ScopeCalls);
        Assert.Equal(2, judge.Calls);
        Assert.Equal(2, _runs.Records[run.id].findings!.Count);
    }

    [Fact]
    public async Task An_evaluation_run_by_role_still_never_touches_the_card()
    {
        var judge = Judge(_ => FakeJudge.Scope("no", 1, "Sorts returned books onto shelving carts", "high", "Clause 1."));
        var run = NewRun(evaluation: new EvaluationDoc("batch-12/1"));

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(RunState.Evaluated.ToString(), _runs.Records[run.id].state);
        Assert.Equal(3, _runs.Records[run.id].findings!.Count);
        Assert.Empty(_gate.Comments);
        Assert.Equal(0, _gate.Moves);
    }

    [Fact]
    public async Task A_snapshot_that_does_not_fit_together_fails_a_live_run_loudly_and_ends_an_evaluation_run_with_the_reason()
    {
        IReadOnlyList<RequirementChunk> broken =
        [
            Chunk(Tea, "6-2-1", Roles.Judge, "6.2.1 Notice is given."),
            Chunk(Tool, "publishing", Roles.Attach, "Publish the results.", to: ["directive-on-automated-decision-making/6-1-1"]),
        ];

        var live = NewRun();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Spoke(Judge(), broken).AssessAsync(live, CancellationToken.None));
        Assert.Equal(RunState.Drafting.ToString(), _runs.Records[live.id].state);

        var evaluation = new RunRecord(
            RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v7", "snap-roles", "batch-12/1"), 5, 0, 1, "assessment-v7",
            "Preparing", "evt-2", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-roles", evaluation: new EvaluationDoc("batch-12/1"));
        _runs.Records[evaluation.id] = evaluation;
        var result = await Spoke(Judge(), broken).AssessAsync(evaluation, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal(RunState.Failed.ToString(), _runs.Records[evaluation.id].state);
        Assert.Contains("6-1-1", _runs.Records[evaluation.id].evaluation!.stopped);
    }

    // ---- The scope decision in two questions (assessment-v9 on, 10 Nov 2026) ----

    private const string Cups = "Policy on Service and Digital";

    /// <summary>A snapshot whose role files mark the exclusions: the directive covers by clause
    /// 5.1 and leaves out by 5.2, the tool follows both, and the policy has one scope clause,
    /// which is an exclusion.</summary>
    private static readonly IReadOnlyList<RequirementChunk> WithExclusions =
    [
        Chunk(Tea, "5-1", Roles.Gate, "5.1 This directive applies to any automated decision system in production."),
        Chunk(Tea, "5-2", Roles.Exclusion, "5.2 This directive excludes systems operating in test environments."),
        Chunk(Tea, "6-2-1", Roles.Judge, "6.2.1 Clients are given notice."),
        Chunk(Tool, "introduction", Roles.Gate, "The tool supports the directive.",
            to: ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
        Chunk(Tool, "impact-levels", Roles.Judge, "The impact level matches the facts."),
        Chunk(Cups, "6-3", Roles.Exclusion, "6.3 This policy does not apply to national security systems."),
        Chunk(Cups, "4-1-10", Roles.Judge, "4.1.10 Services are client centric by design."),
        Chunk(Ethics, "principle-1", Roles.Judge, "Be transparent about how and when AI is used."),
    ];

    private static JudgeAnswer Covered => FakeJudge.Parts("yes", 1, "no", 0, "recommends approve or refer for odd sizes", "high", "Clause 1: it assists a decision. No fact places it in a test environment.");
    private static JudgeAnswer NotExcluded => FakeJudge.Parts(ScopeCovered.NotAsked, 0, "no", 0, "Sorts returned books onto shelving carts", "high", "A shelf sorter is not a national security system.");

    /// <summary>A scope check that answers the two questions: one answer for the policy, one for the directive.</summary>
    private static FakeJudge TwoQuestions(JudgeAnswer? policy = null, JudgeAnswer? directive = null) =>
        Judge(user => user.Contains($"<<<instruments>>>\n{Cups}") ? policy ?? NotExcluded : directive ?? Covered);

    private Task<HubResult> AssessInTwoQuestions(FakeJudge judge, RunRecord? run = null) =>
        Spoke(judge, WithExclusions, Prompt("assessment-v9")).AssessAsync(run ?? NewRun("assessment-v9"), CancellationToken.None);

    // ---- How the model is asked (assessment-v10 on, 11 Nov 2026) ----

    [Fact]
    public async Task A_prompt_with_settings_asks_with_its_reasoning_efforts_and_the_reason_first()
    {
        var judge = TwoQuestions();

        await Spoke(judge, WithExclusions, Prompt("assessment-v10")).AssessAsync(NewRun("assessment-v10"), CancellationToken.None);

        var findings = judge.Contracts.Where(contract => !contract.ForScope).ToArray();
        var scope = judge.Contracts.Where(contract => contract.ForScope).ToArray();
        Assert.Equal(judge.Calls, findings.Length);
        Assert.NotEmpty(findings);
        Assert.All(findings, contract =>
        {
            Assert.Equal(FindingSchema.ReasonFirstName, contract.Name);
            Assert.Equal(FindingSchema.ReasonFirstJson, contract.Json);
            Assert.Equal("medium", contract.ReasoningEffort);
        });
        Assert.Equal(2 * AssessmentSpoke.ScopeVotes, scope.Length);
        Assert.All(scope, contract =>
        {
            Assert.Equal(ScopePartsSchema.ReasonFirstName, contract.Name);
            Assert.Equal(ScopePartsSchema.ReasonFirstJson, contract.Json);
            Assert.Equal("high", contract.ReasoningEffort);
        });
    }

    [Fact]
    public async Task A_prompt_without_settings_is_asked_as_before_and_no_reasoning_effort_is_sent()
    {
        var judge = TwoQuestions();

        await AssessInTwoQuestions(judge);

        Assert.NotEmpty(judge.Contracts);
        Assert.All(judge.Contracts, contract => Assert.Null(contract.ReasoningEffort));
        Assert.All(judge.Contracts.Where(contract => !contract.ForScope), contract => Assert.Equal(FindingSchema.Name, contract.Name));
        Assert.All(judge.Contracts.Where(contract => contract.ForScope), contract => Assert.Equal(ScopePartsSchema.Name, contract.Name));
    }

    [Fact]
    public async Task A_prompt_that_asks_for_the_decision_in_one_block_keeps_its_own_contract()
    {
        var judge = Judge();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        Assert.All(judge.Contracts.Where(contract => contract.ForScope), contract => Assert.Equal(ScopeSchema.Name, contract.Name));
        Assert.All(judge.Contracts, contract => Assert.Null(contract.ReasoningEffort));
    }

    [Fact]
    public async Task The_reasoning_tokens_of_every_call_are_added_up_on_the_run_record()
    {
        var judge = new FakeJudge(user => Met(user) with { ReasoningTokens = 7 })
        {
            ScopeAnswers = user => (user.Contains($"<<<instruments>>>\n{Cups}") ? NotExcluded : Covered) with { ReasoningTokens = 11 },
        };
        var run = NewRun("assessment-v10");

        await Spoke(judge, WithExclusions, Prompt("assessment-v10")).AssessAsync(run, CancellationToken.None);

        Assert.True(judge.Calls > 0 && judge.ScopeCalls > 0);
        Assert.Equal(7 * judge.Calls + 11 * judge.ScopeCalls, _runs.Records[run.id].usage!.reasoningTokens);
    }

    [Fact]
    public void The_contract_of_a_call_follows_the_prompt()
    {
        var (nine, ten) = (Prompt("assessment-v9"), Prompt("assessment-v10"));

        Assert.Equal(AnswerSchema.Finding, AnswerSchema.FindingOf(nine));
        Assert.Equal(AnswerSchema.ScopeParts, AnswerSchema.ScopeOf(nine));
        Assert.Equal(AnswerSchema.Scope, AnswerSchema.ScopeOf(Prompt("assessment-v8")));
        Assert.Equal(AnswerSchema.FindingReasonFirst with { ReasoningEffort = "medium" }, AnswerSchema.FindingOf(ten));
        Assert.Equal(AnswerSchema.ScopePartsReasonFirst with { ReasoningEffort = "high" }, AnswerSchema.ScopeOf(ten));
        Assert.True(AnswerSchema.Scope.ForScope && AnswerSchema.ScopeParts.ForScope && AnswerSchema.ScopePartsReasonFirst.ForScope);
        Assert.False(AnswerSchema.Finding.ForScope || AnswerSchema.FindingReasonFirst.ForScope);
    }

    [Fact]
    public async Task A_two_question_prompt_shows_the_clauses_in_two_blocks_and_asks_with_its_own_contract()
    {
        var judge = TwoQuestions();

        await AssessInTwoQuestions(judge);

        Assert.All(judge.ScopeSchemas, name => Assert.Equal(AnswerSchema.ScopeParts.Name, name));
        Assert.Equal(2 * AssessmentSpoke.ScopeVotes, judge.ScopeCalls); // two decisions, three votes each
        var directive = judge.ScopeMessages.First(message => message.Contains($"<<<instruments>>>\n{Tea}"));
        Assert.Contains($"<<<covering clauses>>>\n[1] ({Tea} > 5-1) 5.1 This directive applies to any automated decision system in production.\n<<<end covering clauses>>>", directive);
        Assert.Contains($"<<<exclusions>>>\n[2] ({Tea} > 5-2) 5.2 This directive excludes systems operating in test environments.\n<<<end exclusions>>>", directive);
        var policy = judge.ScopeMessages.First(message => message.Contains($"<<<instruments>>>\n{Cups}"));
        Assert.Contains("<<<covering clauses>>>\n(none)\n<<<end covering clauses>>>", policy);
        Assert.Contains($"<<<exclusions>>>\n[1] ({Cups} > 6-3) 6.3 This policy does not apply to national security systems.\n<<<end exclusions>>>", policy);
        Assert.All(judge.ScopeDeveloperMessages, message => Assert.StartsWith("You are the scope check of Gatehouse. You answer two questions", message));
    }

    [Theory]
    [InlineData("not asked")]
    [InlineData("no")]                    // "it is not a national security system", given as not covered: the fault of 10 November
    [InlineData("unable to determine")]
    public async Task An_instrument_whose_only_scope_clause_is_an_exclusion_covers_a_system_that_is_not_inside_it(string covered)
    {
        var judge = TwoQuestions(policy: FakeJudge.Parts(covered, 1, "no", 0, "Sorts returned books onto shelving carts", "high", "Not a national security system."));
        var run = NewRun("assessment-v9");

        await AssessInTwoQuestions(judge, run);

        var decision = Assert.Single(_runs.Records[run.id].scope!, d => d.instruments.Contains(Cups));
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal(["yes", "yes", "yes"], decision.votes);
        Assert.Null(decision.decidedBy);
        Assert.Contains(_runs.Records[run.id].findings!, f => f.requirementId == "policy-on-service-and-digital/4-1-10/v1"); // its requirement is judged
        Assert.DoesNotContain(_runs.Records[run.id].findings!, f => f.result == FindingResults.NotApplicable);
    }

    [Fact]
    public async Task A_system_inside_an_exclusion_is_left_out_and_the_finding_cites_the_exclusion()
    {
        var judge = TwoQuestions(
            policy: FakeJudge.Parts(ScopeCovered.NotAsked, 0, "yes", 1, "", "medium", "It guards the vault of state secrets."),
            directive: FakeJudge.Parts("yes", 1, "yes", 2, "", "medium", "It runs only in a test environment."));
        var run = NewRun("assessment-v9");

        await AssessInTwoQuestions(judge, run);

        var finished = _runs.Records[run.id];
        Assert.All(finished.scope!, decision => Assert.Equal(ScopeAnswers.No, decision.applies));
        Assert.Equal("policy-on-service-and-digital/6-3/v1", finished.scope!.Single(d => d.instruments.Contains(Cups)).decidedBy);
        Assert.Equal("directive-on-automated-decision-making/5-2/v1", finished.scope!.Single(d => d.instruments.Contains(Tea)).decidedBy); // the exclusion wins over a yes
        Assert.Equal(1, judge.Calls); // only the principle of the instrument without a scope clause is judged
        Assert.Equal(
        [
            "ai-ethics/principle-1/v1",
            "algorithmic-impact-assessment/introduction/v1",     // the tool cites its own chunk that says it follows the directive
            "directive-on-automated-decision-making/5-2/v1",
            "policy-on-service-and-digital/6-3/v1",
        ], finished.findings!.Select(f => f.requirementId).Order(StringComparer.Ordinal));
        Assert.All(finished.findings!.Where(f => f.instrument != Ethics), f => Assert.Equal(FindingResults.NotApplicable, f.result));
    }

    [Fact]
    public async Task A_system_that_is_not_of_the_kind_covered_is_left_out_by_the_covering_clause()
    {
        var judge = TwoQuestions(directive: FakeJudge.Parts("no", 1, "no", 0, "Sorts returned books onto shelving carts", "high", "Sorting decides nothing about a person."));
        var run = NewRun("assessment-v9");

        await AssessInTwoQuestions(judge, run);

        var decision = _runs.Records[run.id].scope!.Single(d => d.instruments.Contains(Tea));
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", decision.decidedBy);
        Assert.DoesNotContain(_runs.Records[run.id].findings!, f => f.requirementId == "directive-on-automated-decision-making/6-2-1/v1");
    }

    [Fact]
    public async Task An_answer_that_cannot_name_the_exclusion_it_says_holds_is_asked_again_and_never_hides_requirements()
    {
        // "Excluded: yes, by clause 1", and clause 1 is a covering clause. Not a valid answer.
        var judge = TwoQuestions(directive: FakeJudge.Parts("yes", 1, "yes", 1, "", "medium", "Confused."));
        var run = NewRun("assessment-v9");

        await AssessInTwoQuestions(judge, run);

        Assert.Equal(2 * AssessmentSpoke.ScopeVotes + AssessmentSpoke.ScopeVotes, judge.ScopeCalls); // the directive twice for each vote, the policy once
        var decision = _runs.Records[run.id].scope!.Single(d => d.instruments.Contains(Tea));
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal(AssessmentSpoke.ScopeNotDecided, decision.explanation);
        Assert.Contains(_runs.Records[run.id].findings!, f => f.requirementId == "directive-on-automated-decision-making/6-2-1/v1");
    }

    [Fact]
    public async Task The_answer_of_the_one_question_contract_is_not_an_answer_to_two_questions()
    {
        // A model that falls back to the old form must not decide anything.
        var judge = TwoQuestions(policy: FakeJudge.Scope("no", 1, "", "high", "The policy does not apply."));
        var run = NewRun("assessment-v9");

        await AssessInTwoQuestions(judge, run);

        var decision = _runs.Records[run.id].scope!.Single(d => d.instruments.Contains(Cups));
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Equal([AssessmentSpoke.NoValidAnswer, AssessmentSpoke.NoValidAnswer, AssessmentSpoke.NoValidAnswer], decision.votes);
    }

    [Fact]
    public async Task A_one_question_prompt_still_reads_every_scope_clause_in_one_block()
    {
        // assessment-v8 on the same snapshot: runs on an older prompt stay as they were.
        var judge = Judge();

        await Spoke(judge, WithExclusions, Prompt("assessment-v8")).AssessAsync(NewRun("assessment-v8"), CancellationToken.None);

        Assert.All(judge.ScopeSchemas, name => Assert.Equal(AnswerSchema.Scope.Name, name));
        var directive = judge.ScopeMessages.First(message => message.Contains($"<<<instruments>>>\n{Tea}"));
        Assert.Contains($"<<<scope clauses>>>\n[1] ({Tea} > 5-1) 5.1 This directive applies", directive);
        Assert.Contains($"\n[2] ({Tea} > 5-2) 5.2 This directive excludes systems operating in test environments.\n<<<end scope clauses>>>", directive);
        Assert.DoesNotContain("<<<exclusions>>>", directive);
    }

    [Fact]
    public async Task The_evidence_file_says_which_scope_clauses_are_exclusions()
    {
        await AssessInTwoQuestions(TwoQuestions());

        using var json = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        var clauses = json.RootElement.GetProperty("scope").EnumerateArray()
            .SelectMany(decision => decision.GetProperty("clauses").EnumerateArray())
            .ToDictionary(clause => clause.GetProperty("id").GetString()!, clause => clause.GetProperty("role").GetString());
        Assert.Equal(Roles.Gate, clauses["directive-on-automated-decision-making/5-1/v1"]);
        Assert.Equal(Roles.Exclusion, clauses["directive-on-automated-decision-making/5-2/v1"]);
        Assert.Equal(Roles.Exclusion, clauses["policy-on-service-and-digital/6-3/v1"]);
    }
}
