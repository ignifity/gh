using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The scope decision with each clause asked alone (11 Nov 2026, assessment-v11). The first
/// grading with reasoning showed votes that read two conditions of one instrument as a choice.
/// Now every condition must hold and no exclusion may, the application works that out, and a
/// condition the registration leaves open hides nothing: the requirements are judged and the
/// card says which fact is missing. The instruments and their texts here are invented, in the
/// shape of the real ones.
/// </summary>
public class ScopeByClauseRunTests
{
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Tool = "Algorithmic Impact Assessment";
    private const string Policy = "Policy on Service and Digital";
    private const string Ethics = "AI ethics";

    private const string DateClause = "1.2 This directive applies to all automated decision systems developed or procured after April 1, 2020.";
    private const string DecisionClause = "5.1 This directive applies to any automated decision system used to make an administrative decision about a client.";
    private const string TestClause = "5.2 This directive excludes systems operating in test environments.";
    private const string SecurityClause = "6.3 This policy does not apply to national security systems.";
    private const string ClientOfThePolicy = "client: Individuals served by or using internal or external services.";

    private static readonly HubOptions Options = new("assessment-v11", "0", "gatehouse-judge", "snap-roles");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes. Staff decide every referral.",
        "Level I",
        "AI Strategy",
        "Bought from a vendor in 2023. A notice on the returns desk says an automated tool sorts the books.");

    private static RequirementChunk Chunk(
        string document, string name, string role, string body, string[]? to = null, string kind = "section", string? title = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v1", document, title ?? $"{document} > {name}", 1, body, "https://standards.invalid/" + name)
        {
            Role = role,
            AttachTo = to ?? [],
            Kind = kind,
        };

    private static readonly IReadOnlyList<RequirementChunk> Snapshot =
    [
        Chunk(Directive, "1-2", Roles.Gate, DateClause, title: $"{Directive} > 1. Effective date > 1.2"),
        Chunk(Directive, "5-1", Roles.Gate, DecisionClause, title: $"{Directive} > 5. Scope > 5.1"),
        Chunk(Directive, "5-2", Roles.Exclusion, TestClause, title: $"{Directive} > 5. Scope > 5.2"),
        Chunk(Directive, "6-2-1", Roles.Judge, "6.2.1 Clients are given notice."),
        Chunk(Directive, "definitions-automated-decision-system", Roles.Context,
            "automated decision system: Any technology that assists or replaces the judgment of a decision maker.",
            kind: SectionKinds.Definition, title: $"{Directive} > Appendix A - Definitions > automated decision system"),
        Chunk(Directive, "definitions-test-environment", Roles.Context, "test environment: An environment for tests.",
            kind: SectionKinds.Definition, title: $"{Directive} > Appendix A - Definitions > test environment"),
        Chunk(Tool, "introduction", Roles.Gate, "The tool supports the directive.",
            to: ["directive-on-automated-decision-making/1-2", "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
        Chunk(Tool, "impact-levels", Roles.Judge, "The impact level matches the facts."),
        Chunk(Policy, "6-3", Roles.Exclusion, SecurityClause, title: $"{Policy} > 6. Application > 6.3"),
        Chunk(Policy, "4-1-1", Roles.Judge, "4.1.1 Services are designed with clients."),
        Chunk(Policy, "definitions-client", Roles.Attach, ClientOfThePolicy,
            to: ["directive-on-automated-decision-making/5-1"], kind: SectionKinds.Definition, title: $"{Policy} > Appendix A: Definitions > client"),
        Chunk(Policy, "definitions-service", Roles.Context, "service: The provision of a specific final output.",
            kind: SectionKinds.Definition, title: $"{Policy} > Appendix A: Definitions > service"),
        Chunk(Ethics, "principle-1", Roles.Judge, "Be transparent about how and when AI is used."),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();

    private static AssessmentPrompt Prompt(string version = "assessment-v11") =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", version + ".md")));

    private static JudgeAnswer Met(string user) =>
        FakeJudge.Answer("met", "A notice on the returns desk says an automated tool sorts the books.", "high", "Shown.");

    /// <summary>How each clause is answered in a test: by the clause its message shows. A clause
    /// a test does not name is a condition that is met, or an exclusion that does not hold.</summary>
    private static FakeJudge Judge(params (string Clause, Func<int, JudgeAnswer> Answer)[] clauses)
    {
        var asked = new System.Collections.Concurrent.ConcurrentDictionary<string, int>();
        return new FakeJudge(Met)
        {
            ClauseAnswers = (developer, user) =>
            {
                foreach (var (clause, answer) in clauses)
                {
                    if (user.Contains(clause, StringComparison.Ordinal))
                    {
                        return answer(asked.AddOrUpdate(clause, 1, (_, count) => count + 1));
                    }
                }

                return developer.Contains("one exclusion of", StringComparison.Ordinal)
                    ? FakeJudge.Clause("no", "", "medium", "No fact places the system inside.")
                    : FakeJudge.Clause("yes", "\"Bought from a vendor in 2023.\"", "high", "The fact meets the condition.");
            },
        };
    }

    private static Func<int, JudgeAnswer> Always(string answer, string evidence = "", string confidence = "medium", string explanation = "Read from the registration.") =>
        _ => FakeJudge.Clause(answer, evidence, confidence, explanation);

    private static Func<int, JudgeAnswer> InTurn(params string[] answers) =>
        vote => FakeJudge.Clause(answers[(vote - 1) % answers.Length]);

    private RunRecord NewRun(string promptVersion = "assessment-v11")
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, promptVersion), 5, 2, 1, promptVersion,
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-roles");
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke(FakeJudge judge, AssessmentPrompt? prompt = null, IReadOnlyList<RequirementChunk>? snapshot = null) => new(
        _runs, _gate, judge, _evidence, new FakePromptShield(),
        _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(snapshot ?? Snapshot)),
        prompt ?? Prompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    private ScopeDoc DecisionFor(RunRecord run, string instrument) =>
        _runs.Records[run.id].scope!.Single(decision => decision.instruments.Contains(instrument));

    private static string[] Judged(RunRecord finished) =>
        [.. finished.findings!.Select(finding => finding.requirementId).Order(StringComparer.Ordinal)];

    // ---- What is asked ----

    [Fact]
    public async Task Each_scope_clause_is_asked_alone_three_times()
    {
        var judge = Judge();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        // Three clauses of the directive and one of the policy, each asked three times.
        Assert.Equal(4 * AssessmentSpoke.ScopeVotes, judge.ScopeCalls);
        foreach (var clause in (string[])[DateClause, DecisionClause, TestClause, SecurityClause])
        {
            var asked = judge.ScopeMessages.Where(message => message.Contains(clause, StringComparison.Ordinal)).ToArray();
            Assert.Equal(AssessmentSpoke.ScopeVotes, asked.Length);
            Assert.Single(asked.Distinct());
        }

        // A message never shows two clauses: the others are not its question.
        Assert.All(judge.ScopeMessages, message =>
            Assert.Single((string[])[DateClause, DecisionClause, TestClause, SecurityClause], clause => message.Contains(clause, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_condition_and_an_exclusion_are_asked_with_their_own_message_and_the_contract_of_one_clause()
    {
        var judge = Judge();
        var prompt = Prompt();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        Assert.All(judge.ScopeAsked.Where(asked => asked.User.Contains(DateClause) || asked.User.Contains(DecisionClause)),
            asked => Assert.Equal(prompt.ScopeConditionMessage, asked.Developer));
        Assert.All(judge.ScopeAsked.Where(asked => asked.User.Contains(TestClause) || asked.User.Contains(SecurityClause)),
            asked => Assert.Equal(prompt.ScopeExclusionMessage, asked.Developer));
        Assert.All(judge.ScopeSchemas, name => Assert.Equal(ScopeClauseSchema.Name, name));
        Assert.All(judge.Contracts.Where(contract => contract.ForScope), contract => Assert.Equal("high", contract.ReasoningEffort));
    }

    [Fact]
    public async Task A_clause_is_shown_with_its_heading_the_detail_people_attached_and_the_definitions_its_words_need()
    {
        var judge = Judge();

        await Spoke(judge).AssessAsync(NewRun(), CancellationToken.None);

        var decision = judge.ScopeMessages.First(message => message.Contains(DecisionClause, StringComparison.Ordinal));
        Assert.Contains($"<<<clause>>>\n{Directive} > 5. Scope > 5.1\n{DecisionClause}\n<<<end clause>>>", decision);
        Assert.Contains($"<<<detail>>>\n[{Policy} > Appendix A: Definitions > client]\n{ClientOfThePolicy}\n<<<end detail>>>", decision);
        // "automated decision system" stands in the clause, "service" in the detail read beside it.
        Assert.Contains("<<<definitions>>>\nautomated decision system: Any technology that assists or replaces the judgment of a decision maker.\n" +
            "service: The provision of a specific final output.\n<<<end definitions>>>", decision);
        Assert.Contains($"<<<instruments>>>\n{Directive}\n{Tool} (its scope follows this clause)\n<<<end instruments>>>", decision);
        Assert.Contains("System: Tamarack Shelf Sorter", decision);

        var date = judge.ScopeMessages.First(message => message.Contains(DateClause, StringComparison.Ordinal));
        Assert.Contains("<<<detail>>>\n(none)\n<<<end detail>>>", date);
        Assert.Contains("<<<definitions>>>\nautomated decision system: Any technology that assists or replaces the judgment of a decision maker.\n<<<end definitions>>>", date);
        Assert.DoesNotContain("client:", date);

        var test = judge.ScopeMessages.First(message => message.Contains(TestClause, StringComparison.Ordinal));
        Assert.Contains("<<<definitions>>>\ntest environment: An environment for tests.\n<<<end definitions>>>", test);
    }

    [Fact]
    public async Task Several_sections_read_beside_one_clause_are_each_shown_under_their_own_heading()
    {
        // As with the Government's guide on scope: a list means nothing without the heading it
        // stands under, so each attached section is shown with it, and a blank line apart.
        const string InOrOut = "In scope\nRecommending an option to the decision maker\nOut of scope\nDrafting documents";
        const string Production = "A pilot that affects real clients is production.";
        IReadOnlyList<RequirementChunk> withGuide =
        [
            .. Snapshot,
            Chunk(Directive, "guide-examples", Roles.Attach, InOrOut,
                to: ["directive-on-automated-decision-making/5-1"], title: "Guide on the Scope > Examples of activities that are in or out of scope"),
            Chunk(Directive, "guide-production", Roles.Attach, Production,
                to: ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"], title: "Guide on the Scope > Use in a production environment"),
        ];
        var judge = Judge();

        await Spoke(judge, snapshot: withGuide).AssessAsync(NewRun(), CancellationToken.None);

        var decision = judge.ScopeMessages.First(message => message.Contains(DecisionClause, StringComparison.Ordinal));
        Assert.Contains(
            "<<<detail>>>\n" +
            $"[Guide on the Scope > Examples of activities that are in or out of scope]\n{InOrOut}\n\n" +
            $"[Guide on the Scope > Use in a production environment]\n{Production}\n\n" +
            $"[{Policy} > Appendix A: Definitions > client]\n{ClientOfThePolicy}\n" +
            "<<<end detail>>>",
            decision);

        // The exclusion is shown the one section that names it, and the date clause none.
        var test = judge.ScopeMessages.First(message => message.Contains(TestClause, StringComparison.Ordinal));
        Assert.Contains($"<<<detail>>>\n[Guide on the Scope > Use in a production environment]\n{Production}\n<<<end detail>>>", test);
        var date = judge.ScopeMessages.First(message => message.Contains(DateClause, StringComparison.Ordinal));
        Assert.Contains("<<<detail>>>\n(none)\n<<<end detail>>>", date);
    }

    // ---- What is decided ----

    [Fact]
    public async Task Every_condition_met_and_no_exclusion_gives_yes_and_everything_is_judged()
    {
        var run = NewRun();

        var result = await Spoke(Judge()).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        Assert.Null(decision.decidedBy);
        Assert.Equal(true, decision.judged);
        Assert.Null(decision.votes);
        Assert.Equal(AssessmentSpoke.ScopeAllHold, decision.explanation);
        Assert.Equal("\"Bought from a vendor in 2023.\"", decision.evidence);
        Assert.Equal(
        [
            "ai-ethics/principle-1/v1",
            "algorithmic-impact-assessment/impact-levels/v1",
            "directive-on-automated-decision-making/6-2-1/v1",
            "policy-on-service-and-digital/4-1-1/v1",
        ], Judged(_runs.Records[run.id]));
    }

    [Fact]
    public async Task One_condition_that_is_not_met_leaves_the_instrument_out_whatever_the_others_say()
    {
        // Bought before the date, and it decides about people: the collections scorer of 11 November.
        var run = NewRun();
        var judge = Judge((DateClause, Always("no", "\"Bought from a vendor in 2023.\"", "high", "The date is before April 1, 2020.")));

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/1-2/v1", decision.decidedBy);
        Assert.Equal(false, decision.judged);
        Assert.False(decision.RequirementsJudged());
        Assert.Equal("The date is before April 1, 2020.", decision.explanation);

        var finished = _runs.Records[run.id];
        Assert.Equal(
        [
            "ai-ethics/principle-1/v1",
            "algorithmic-impact-assessment/introduction/v1",       // the tool says it follows
            "directive-on-automated-decision-making/1-2/v1",       // the condition that is not met
            "policy-on-service-and-digital/4-1-1/v1",
        ], Judged(finished));
        var left = finished.findings!.Single(finding => finding.requirementId == "directive-on-automated-decision-making/1-2/v1");
        Assert.Equal(FindingResults.NotApplicable, left.result);
        Assert.Equal(Directive, left.instrument);
        Assert.Equal(0, judge.CallsFor("6.2.1 Clients are given notice."));
        Assert.Equal(0, judge.CallsFor("The impact level matches the facts."));
    }

    [Fact]
    public async Task The_second_condition_alone_leaves_the_instrument_out_too()
    {
        // Bought after the date, and it decides about nobody: the people counter of 11 November.
        var run = NewRun();

        await Spoke(Judge((DecisionClause, Always("no")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", decision.decidedBy);
        Assert.DoesNotContain("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));
    }

    [Fact]
    public async Task A_condition_the_registration_leaves_open_is_unable_to_determine_and_the_requirements_are_judged_all_the_same()
    {
        var run = NewRun();
        var judge = Judge((DateClause, Always("unable to determine", "", "low", "The registration does not say when the system was made or bought.")));

        var result = await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.UnableToDetermine, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/1-2/v1", decision.decidedBy);
        Assert.Equal(true, decision.judged);
        Assert.True(decision.RequirementsJudged());
        Assert.Equal(ConfidenceLevels.Low, decision.confidence);

        var finished = _runs.Records[run.id];
        Assert.Equal(
        [
            "ai-ethics/principle-1/v1",
            "algorithmic-impact-assessment/impact-levels/v1",      // judged: nothing is hidden
            "algorithmic-impact-assessment/introduction/v1",       // and one finding that says the scope is open
            "directive-on-automated-decision-making/1-2/v1",
            "directive-on-automated-decision-making/6-2-1/v1",
            "policy-on-service-and-digital/4-1-1/v1",
        ], Judged(finished));
        var open = finished.findings!.Single(finding => finding.requirementId == "directive-on-automated-decision-making/1-2/v1");
        Assert.Equal(FindingResults.UnableToDetermine, open.result);
        Assert.Equal("The registration does not say when the system was made or bought.", open.explanation);
        Assert.Equal(1, judge.CallsFor("6.2.1 Clients are given notice."));
    }

    [Fact]
    public async Task A_condition_that_is_not_met_comes_before_one_that_is_left_open()
    {
        var run = NewRun();

        await Spoke(Judge((DateClause, Always("unable to determine")), (DecisionClause, Always("no")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/5-1/v1", decision.decidedBy);
        Assert.Equal(false, decision.judged);
    }

    [Fact]
    public async Task An_exclusion_that_every_vote_sees_leaves_the_instrument_out()
    {
        var run = NewRun();
        var judge = Judge((TestClause, Always("yes", "", "medium", "It runs in a test environment only.")));

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("directive-on-automated-decision-making/5-2/v1", decision.decidedBy);
        Assert.Equal("It runs in a test environment only.", decision.explanation);
        Assert.DoesNotContain("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));
    }

    [Fact]
    public async Task An_exclusion_that_one_vote_does_not_see_keeps_the_instrument_in_and_the_card_says_the_votes_differ()
    {
        var run = NewRun();

        await Spoke(Judge((TestClause, InTurn("yes", "no", "yes")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        var clause = decision.clauses!.Single(asked => asked.id.EndsWith("/5-2/v1", StringComparison.Ordinal));
        Assert.Equal(ScopeClauseDoc.Exclusion, clause.kind);
        Assert.Equal(ScopeAnswers.No, clause.answer);
        Assert.Equal(3, clause.votes.Count);
        Assert.Equal(2, clause.votes.Count(vote => vote == "yes"));
        Assert.Equal(ConfidenceLevels.Low, clause.confidence);
        Assert.Contains("the votes were", clause.adjustedBecause);
        Assert.Equal(ConfidenceLevels.Low, decision.confidence);       // as sure as its least sure clause
        Assert.Contains("clause 5.2: ", decision.adjustedBecause);
        Assert.Contains("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains("The scope check did not agree with itself: clause 5.2 was answered", comment);
        Assert.Contains("Please check.", comment);
    }

    [Fact]
    public async Task One_yes_among_the_votes_of_a_condition_is_enough_and_the_clause_is_then_never_better_than_low()
    {
        var run = NewRun();

        await Spoke(Judge((DecisionClause, InTurn("no", "yes", "no")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        var clause = decision.clauses!.Single(asked => asked.id.EndsWith("/5-1/v1", StringComparison.Ordinal));
        Assert.Equal(ScopeClauseDoc.Condition, clause.kind);
        Assert.Equal(ScopeAnswers.Yes, clause.answer);
        Assert.Equal(ConfidenceLevels.Low, clause.confidence);
        Assert.Equal(1, clause.votes.Count(vote => vote == "yes"));
    }

    [Fact]
    public async Task An_answer_that_is_not_valid_twice_counts_as_met_and_the_record_says_why()
    {
        var run = NewRun();
        var judge = Judge((DateClause, _ => new JudgeAnswer("not json", null, 300, 60)));

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        var clause = decision.clauses!.Single(asked => asked.id.EndsWith("/1-2/v1", StringComparison.Ordinal));
        Assert.Equal(ScopeAnswers.Yes, clause.answer);
        Assert.All(clause.votes, vote => Assert.Equal(AssessmentSpoke.NoValidAnswer, vote));
        Assert.Contains("a fault of the model must never hide requirements", clause.explanation);
        Assert.Equal("model output invalid", clause.adjustedBecause);
        Assert.Equal(ConfidenceLevels.Low, decision.confidence);
        // Each of the three votes was asked twice before it was given up.
        Assert.Equal(2 * AssessmentSpoke.ScopeVotes, judge.ScopeMessages.Count(message => message.Contains(DateClause, StringComparison.Ordinal)));
        Assert.Contains("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));
    }

    [Fact]
    public async Task An_exclusion_that_two_votes_see_and_one_vote_cannot_answer_does_not_hold()
    {
        var run = NewRun();
        // The first two askings say yes. Every asking after them has no valid answer, so the
        // third vote is given up after its one retry.
        var judge = Judge((TestClause, asking => asking <= 2 ? FakeJudge.Clause("yes") : new JudgeAnswer("not json", null, 300, 60)));

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.Yes, decision.applies);
        var clause = decision.clauses!.Single(asked => asked.id.EndsWith("/5-2/v1", StringComparison.Ordinal));
        Assert.Equal(ScopeAnswers.No, clause.answer);
        Assert.Equal(2, clause.votes.Count(vote => vote == "yes"));
        Assert.Equal(1, clause.votes.Count(vote => vote == AssessmentSpoke.NoValidAnswer));
        Assert.Contains("it is treated as not holding: a fault of the model must never hide requirements", clause.explanation);
        Assert.StartsWith("model output invalid; the votes were ", clause.adjustedBecause);
        Assert.Equal(ConfidenceLevels.Low, clause.confidence);
        Assert.Equal(4, judge.ScopeMessages.Count(message => message.Contains(TestClause, StringComparison.Ordinal)));
        Assert.Contains("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));
    }

    [Fact]
    public async Task An_instrument_with_one_exclusion_and_no_condition_covers_the_system_unless_a_fact_places_it_inside()
    {
        var covered = NewRun();
        await Spoke(Judge()).AssessAsync(covered, CancellationToken.None);
        Assert.Equal(ScopeAnswers.Yes, DecisionFor(covered, Policy).applies);
        Assert.Contains("policy-on-service-and-digital/4-1-1/v1", Judged(_runs.Records[covered.id]));
    }

    [Fact]
    public async Task The_policy_is_left_out_when_every_vote_places_the_system_inside_its_exclusion()
    {
        var run = NewRun();

        await Spoke(Judge((SecurityClause, Always("yes")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Policy);
        Assert.Equal(ScopeAnswers.No, decision.applies);
        Assert.Equal("policy-on-service-and-digital/6-3/v1", decision.decidedBy);
        Assert.DoesNotContain("policy-on-service-and-digital/4-1-1/v1", Judged(_runs.Records[run.id]));
        // The directive is another decision and is not touched by it.
        Assert.Equal(ScopeAnswers.Yes, DecisionFor(run, Directive).applies);
    }

    [Fact]
    public async Task An_attestation_for_a_requirement_of_an_instrument_that_was_left_out_does_not_count()
    {
        // The policy is left out and the directive is judged. A person attested to one requirement of each.
        var today = DateTimeOffset.UtcNow;
        var until = today.AddDays(30).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        byte[] Says(string requirement) => System.Text.Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new { system = 5, requirement, statement = "A person answers for this.", validUntil = until }));
        var owner = new RequestedByDoc("id-owner", "O. Owner");
        _gate.Attachments[1] =
        [
            new CardAttachment("a", "directive.attestation.json", null, "", owner, "aad", today.AddDays(-1), 1),
            new CardAttachment("b", "policy.attestation.json", null, "", owner, "aad", today.AddDays(-1), 1),
        ];
        _gate.Files["a"] = Says("directive-on-automated-decision-making/6-2-1/v1");
        _gate.Files["b"] = Says("policy-on-service-and-digital/4-1-1/v1");
        var run = NewRun();

        await Spoke(Judge((SecurityClause, Always("yes")))).AssessAsync(run, CancellationToken.None);

        var attestations = _runs.Records[run.id].attestations!;
        Assert.Equal(["directive.attestation.json", "policy.attestation.json"], attestations.Select(one => one.name).ToArray());
        Assert.Null(attestations[0].notCounted);
        Assert.Equal(AssessmentSpoke.FindingId(run.id, "directive-on-automated-decision-making/6-2-1/v1"), attestations[0].findingId);
        // The requirement is in the snapshot. This assessment did not judge it, so nothing stands beside the statement.
        Assert.Null(attestations[1].findingId);
        Assert.Equal(AttestationDesk.NotJudged("policy-on-service-and-digital/4-1-1/v1"), attestations[1].notCounted);
    }

    // ---- What is kept ----

    [Fact]
    public async Task The_record_keeps_the_answer_of_each_clause_with_its_votes_its_evidence_and_its_heading()
    {
        var run = NewRun();

        await Spoke(Judge((DateClause, Always("yes", "\"Bought from a vendor in 2023.\"", "high", "Bought after the date.")))).AssessAsync(run, CancellationToken.None);

        var decision = DecisionFor(run, Directive);
        Assert.Equal([Directive, Tool], decision.instruments);
        Assert.Equal(
            ["directive-on-automated-decision-making/1-2/v1", "directive-on-automated-decision-making/5-1/v1", "directive-on-automated-decision-making/5-2/v1"],
            decision.clauses!.Select(clause => clause.id));
        Assert.Equal([ScopeClauseDoc.Condition, ScopeClauseDoc.Condition, ScopeClauseDoc.Exclusion], decision.clauses!.Select(clause => clause.kind));
        var date = decision.clauses![0];
        Assert.Equal(ScopeAnswers.Yes, date.answer);
        Assert.Equal(["yes", "yes", "yes"], date.votes);
        Assert.Equal("\"Bought from a vendor in 2023.\"", date.evidence);
        Assert.Equal(ConfidenceLevels.High, date.confidence);       // a verbatim quote of the registration
        Assert.Equal("Bought after the date.", date.explanation);
        Assert.Null(date.adjustedBecause);
        Assert.Equal($"{Directive} > 1. Effective date > 1.2", date.title);
        Assert.Equal("clause 1.2", date.Label());
    }

    [Fact]
    public async Task A_high_confidence_that_no_quote_carries_is_lowered_as_for_a_finding()
    {
        var run = NewRun();

        await Spoke(Judge((DateClause, Always("yes", "\"Bought in 2031 on the moon.\"", "high", "Bought after the date.")))).AssessAsync(run, CancellationToken.None);

        var date = DecisionFor(run, Directive).clauses![0];
        Assert.Equal(ConfidenceLevels.Medium, date.confidence);
        Assert.NotNull(date.adjustedBecause);
    }

    [Fact]
    public async Task The_scope_is_decided_from_the_registration_alone_also_when_the_judge_reads_a_file_of_the_card()
    {
        // assessment-v15 gives the judge the text files of a card (essential outcome 4D). A file
        // cannot move a system into an instrument or out of one: no question about the scope
        // shows a file, and a scope answer that quotes a file quotes nothing the scope was
        // decided from, so its high confidence is lowered as any quote the registration lacks.
        const string review = "Two experts of the university reviewed the sorter in March 2026. It was bought from a vendor in 2019.";
        var bytes = System.Text.Encoding.UTF8.GetBytes(review);
        _gate.Attachments[1] =
        [
            new CardAttachment("098a279a-60b9-40a8-868b-b7fd00c0a439", "peer-review.md", null, "", new RequestedByDoc("id-owner", "O. Owner"), "aad",
                new DateTimeOffset(2026, 11, 12, 14, 5, 0, TimeSpan.Zero), 1),
        ];
        _gate.Files["098a279a-60b9-40a8-868b-b7fd00c0a439"] = bytes;
        var run = NewRun("assessment-v15");
        var judge = Judge((DateClause, Always("yes", "\"It was bought from a vendor in 2019.\"", "high", "The review says when it was bought.")));
        var files = Prompt("assessment-v15");

        await Spoke(judge, files).AssessAsync(run, CancellationToken.None);

        // The file was read, and the requirements were judged with it.
        var finished = _runs.Records[run.id];
        Assert.True(Assert.Single(finished.artefacts!).read!.Value);
        Assert.NotEmpty(judge.UserMessages);
        Assert.All(judge.UserMessages, message => Assert.Contains("<<<file 1>>>\nName: peer-review.md\n" + review, message));
        Assert.All(judge.DeveloperMessages, message => Assert.Equal(files.FilesDeveloperMessage, message));

        // No question about the scope shows the file, and each is asked as assessment-v11 asks it.
        var v11 = Prompt();
        Assert.NotEmpty(judge.ScopeAsked);
        Assert.All(judge.ScopeAsked, asked =>
        {
            Assert.DoesNotContain("<<<files>>>", asked.User);
            Assert.DoesNotContain("Two experts of the university", asked.User);
            Assert.DoesNotContain("peer-review.md", asked.User);
            Assert.Contains(asked.Developer, new[] { v11.ScopeConditionMessage, v11.ScopeExclusionMessage });
        });

        // The answer that quoted the file keeps its yes and loses its high: the registration does not hold the quote.
        var date = DecisionFor(run, Directive).clauses![0];
        Assert.Equal((ScopeAnswers.Yes, ConfidenceLevels.Medium), (date.answer, date.confidence));
        Assert.Equal(ConfidenceRules.NotVerbatim, date.adjustedBecause);
    }

    [Fact]
    public async Task A_resumed_run_finds_the_decisions_and_asks_no_clause_again()
    {
        var run = NewRun();
        var first = Judge();
        await Spoke(first).AssessAsync(run, CancellationToken.None);
        var saved = _runs.Records[run.id];
        _runs.Records[run.id] = saved with { state = RunState.Drafting.ToString() };

        var second = Judge();
        await Spoke(second).AssessAsync(_runs.Records[run.id], CancellationToken.None);

        Assert.Equal(0, second.ScopeCalls);
        Assert.Equal(saved.scope!.Select(decision => decision.id), _runs.Records[run.id].scope!.Select(decision => decision.id));
    }

    [Fact]
    public async Task The_usage_counts_every_asking_of_every_clause()
    {
        var run = NewRun();

        await Spoke(Judge()).AssessAsync(run, CancellationToken.None);

        // Twelve scope askings and four judged requirements.
        Assert.Equal(4 * AssessmentSpoke.ScopeVotes + 4, _runs.Records[run.id].usage!.calls);
    }

    [Fact]
    public async Task The_evidence_file_keeps_each_clause_with_what_was_read_beside_it_and_what_was_answered()
    {
        var run = NewRun();

        await Spoke(Judge((DateClause, Always("unable to determine", "", "low", "No date is given.")))).AssessAsync(run, CancellationToken.None);

        using var evidence = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        var decision = evidence.RootElement.GetProperty("scope").EnumerateArray()
            .Single(scope => scope.GetProperty("instruments").EnumerateArray().Any(name => name.GetString() == Directive));
        Assert.Equal("unable to determine", decision.GetProperty("applies").GetString());
        Assert.True(decision.GetProperty("judged").GetBoolean());
        var clauses = decision.GetProperty("clauses").EnumerateArray().ToArray();
        Assert.Equal(3, clauses.Length);
        Assert.Equal("gate", clauses[0].GetProperty("role").GetString());
        Assert.Equal(DateClause, clauses[0].GetProperty("text").GetString());
        Assert.Equal("unable to determine", clauses[0].GetProperty("asked").GetProperty("answer").GetString());
        Assert.Equal(3, clauses[0].GetProperty("asked").GetProperty("votes").GetArrayLength());
        Assert.Equal("No date is given.", clauses[0].GetProperty("asked").GetProperty("explanation").GetString());
        Assert.Empty(clauses[0].GetProperty("attached").EnumerateArray());
        // The definition of the Policy that was read beside clause 5.1, word for word.
        var attached = Assert.Single(clauses[1].GetProperty("attached").EnumerateArray());
        Assert.Equal("policy-on-service-and-digital/definitions-client/v1", attached.GetProperty("id").GetString());
        Assert.Equal(ClientOfThePolicy, attached.GetProperty("text").GetString());
        Assert.Equal("exclusion", clauses[2].GetProperty("role").GetString());

        // A decision that is yes says it was judged too.
        var policy = evidence.RootElement.GetProperty("scope").EnumerateArray()
            .Single(scope => scope.GetProperty("instruments").EnumerateArray().Any(name => name.GetString() == Policy));
        Assert.True(policy.GetProperty("judged").GetBoolean());
    }

    [Fact]
    public async Task The_evidence_file_says_that_an_instrument_left_out_was_not_judged()
    {
        var run = NewRun();

        await Spoke(Judge((SecurityClause, Always("yes")))).AssessAsync(run, CancellationToken.None);

        using var evidence = JsonDocument.Parse(Assert.Single(_evidence.Saved).Value);
        var scope = evidence.RootElement.GetProperty("scope").EnumerateArray().ToArray();
        var policy = scope.Single(decision => decision.GetProperty("instruments").EnumerateArray().Any(name => name.GetString() == Policy));
        Assert.Equal("no", policy.GetProperty("applies").GetString());
        Assert.False(policy.GetProperty("judged").GetBoolean());
        var directive = scope.Single(decision => decision.GetProperty("instruments").EnumerateArray().Any(name => name.GetString() == Directive));
        Assert.True(directive.GetProperty("judged").GetBoolean());
    }

    [Fact]
    public async Task The_timeline_names_the_answer_of_each_clause_and_holds_no_text_of_the_registration()
    {
        var run = NewRun();

        await Spoke(Judge((DateClause, Always("unable to determine", "", "low", "The registration says Bought from a vendor and no date.")))).AssessAsync(run, CancellationToken.None);

        var entry = _timeline.Actions(HubActions.ScopeDecided).Single(doc => doc.facts!["instruments"].Contains(Directive));
        Assert.Equal("unable to determine", entry.facts!["applies"]);
        Assert.Equal("yes", entry.facts["judged"]);
        Assert.Equal("directive-on-automated-decision-making/1-2/v1", entry.facts["decidedBy"]);
        Assert.Contains("directive-on-automated-decision-making/1-2/v1 condition unable to determine (unable to determine, unable to determine, unable to determine)", entry.facts["votes"]);
        Assert.Contains("directive-on-automated-decision-making/5-2/v1 exclusion no (no, no, no)", entry.facts["votes"]);
        Assert.Contains("its requirements are judged all the same", entry.reason);
        Assert.All(entry.facts.Values, value => Assert.DoesNotContain("Bought from a vendor", value));
        Assert.DoesNotContain("Bought from a vendor", entry.reason);

        var left = _timeline.Actions(HubActions.ScopeDecided).Single(doc => doc.facts!["instruments"].Contains(Policy));
        Assert.Equal("yes", left.facts!["judged"]);
    }

    // ---- What the card says ----

    [Fact]
    public async Task The_card_says_that_every_condition_is_met()
    {
        await Spoke(Judge()).AssessAsync(NewRun(), CancellationToken.None);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains($"Scope: {Directive} and {Tool}: covers this system (medium). Each condition of scope is met and no exclusion holds.", comment);
        Assert.DoesNotContain("did not agree with itself", comment);
    }

    [Fact]
    public async Task The_card_names_the_clause_that_leaves_the_instrument_out_with_the_reason()
    {
        await Spoke(Judge((DateClause, Always("no", "", "medium", "Bought <b>before</b> the date.")))).AssessAsync(NewRun(), CancellationToken.None);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains($"Scope: {Directive} and {Tool}: does not cover this system (medium), so its requirements were not judged. " +
            "clause 1.2: Bought &lt;b&gt;before&lt;/b&gt; the date.", comment);
    }

    [Fact]
    public async Task The_card_names_the_condition_that_is_left_open_and_says_that_nothing_is_hidden()
    {
        await Spoke(Judge((DateClause, Always("unable to determine", "", "low", "The registration does not say when the system was bought."))))
            .AssessAsync(NewRun(), CancellationToken.None);

        var comment = Assert.Single(_gate.Comments);
        Assert.Contains($"Scope: {Directive} and {Tool}: the registration leaves open whether it covers this system. " +
            "Its requirements were judged all the same, so nothing is hidden. clause 1.2: The registration does not say when the system was bought. " +
            "Add the missing fact to the registration and assess again.", comment);
    }

    [Fact]
    public void A_clause_without_a_number_is_named_by_its_heading()
    {
        var clause = new ScopeClauseDoc("ai-strategy/scope-ai-includes/v2", ScopeClauseDoc.Condition, "yes", ["yes"], "", "medium", "",
            title: "AI Strategy > Scope > AI includes");

        Assert.Equal("\"AI includes\"", clause.Label());
        Assert.Equal("\"ai-strategy/scope-ai-includes/v2\"", (clause with { title = null }).Label());
    }

    // ---- The prompts before ----

    [Fact]
    public async Task A_prompt_that_asks_two_questions_is_asked_as_before_and_leaves_an_open_scope_unjudged()
    {
        var run = NewRun("assessment-v10");
        var judge = new FakeJudge(Met)
        {
            ScopeAnswers = user => user.Contains(DecisionClause, StringComparison.Ordinal)
                ? FakeJudge.Parts("unable to determine", 0, "no", 0, "", "low", "The facts leave it open.")
                : FakeJudge.Parts("not asked", 0, "no", 0, "", "medium", "No exclusion."),
        };

        await Spoke(judge, Prompt("assessment-v10")).AssessAsync(run, CancellationToken.None);

        Assert.Equal(2 * AssessmentSpoke.ScopeVotes, judge.ScopeCalls);    // two decisions, each asked three times
        Assert.All(judge.ScopeSchemas, name => Assert.Equal(ScopePartsSchema.ReasonFirstName, name));
        var decision = DecisionFor(run, Directive);
        Assert.Equal(ScopeAnswers.UnableToDetermine, decision.applies);
        Assert.Null(decision.clauses);
        Assert.Null(decision.judged);
        Assert.False(decision.RequirementsJudged());
        Assert.DoesNotContain("directive-on-automated-decision-making/6-2-1/v1", Judged(_runs.Records[run.id]));
    }
}
