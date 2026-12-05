using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// An assessment whose prompt asks for an answer by part (12 Nov 2026, assessment-v12 to v14;
/// finding F28). The judge lists the parts of a requirement with the registration's own words,
/// and the spoke works out the result. A prompt from before still names the result itself. The
/// instruments and their texts here are invented, in the shape of the real ones.
/// </summary>
public class AssessByPartTests
{
    private const string Policy = "Policy on Service and Digital";
    private const string Ethics = "AI ethics";

    private const string Notice = "A notice on the returns desk says an automated tool sorts the books.";
    private const string Sampled = "Error rates are sampled quarterly.";
    private const string NoReview = "No one outside the team has reviewed the tool.";
    private const string OwnCode = "The library's own staff wrote the rules.";

    private static readonly HubOptions Options = new("assessment-v14", "0", "gatehouse-judge", "snap-roles");

    private static readonly Registration Registration = new(
        "Tamarack Shelf Sorter",
        "Q. Operator",
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes.",
        "Level I",
        "AI Strategy",
        $"{Notice} {Sampled} {NoReview} {OwnCode}");

    private static RequirementChunk Chunk(string document, string name, string role, string body, string[]? to = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v1", document, $"{document} > {name}", 1, body, "https://standards.invalid/" + name)
        {
            Role = role,
            AttachTo = to ?? [],
        };

    private static readonly IReadOnlyList<RequirementChunk> Snapshot =
    [
        Chunk(Policy, "6-3", Roles.Exclusion, "6.3 This policy does not apply to national security systems."),
        Chunk(Policy, "4-1-1", Roles.Judge, "4.1.1 People are told that a tool is used, and its errors are measured."),
        Chunk(Policy, "4-1-2", Roles.Judge, "4.1.2 For systems under a proprietary licence, the right to test the system is kept."),
        Chunk(Policy, "4-1-2-row", Roles.Attach, "A proprietary licence is one a vendor grants.", to: ["policy-on-service-and-digital/4-1-2"]),
        Chunk(Ethics, "principle-1", Roles.Judge, "The tool is reviewed by someone outside the team, and the review is published."),
        Chunk(Ethics, "principle-2", Roles.Judge, "Staff are trained on the tool."),
    ];

    private readonly FakeRunStore _runs = new();
    private readonly FakeWorkItemGate _gate = new(Registration);
    private readonly FakeEvidenceStore _evidence = new();
    private readonly FakeTraceabilityStore _timeline = new();

    private static AssessmentPrompt Prompt(string version = "assessment-v14") =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", version + ".md")));

    private static object Part(string name, string state, params string[] quotes) => new { part = name, quotes, state };

    private static JudgeAnswer ByPart(
        object[] parts, string confidence = "medium", string explanation = "Read part by part.", bool conditionFails = false, string[]? conditionQuotes = null) =>
        new(JsonSerializer.Serialize(new
        {
            conditionQuotes = conditionQuotes ?? [],
            conditionFails,
            parts,
            explanation,
            confidence,
        }), null, 400, 120);

    /// <summary>The judge of these tests: each requirement is answered by what its message shows.</summary>
    private static FakeJudge Judge(Func<string, JudgeAnswer?>? answers = null) => new(user =>
        answers?.Invoke(user) ?? ByPart([Part("The whole requirement", PartStates.NothingSaid)], "low"))
    {
        ClauseAnswers = (_, _) => FakeJudge.Clause("no", "", "medium", "No fact places the system inside."),
    };

    private RunRecord NewRun(string promptVersion = "assessment-v14")
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, promptVersion), 5, 2, 1, promptVersion,
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-roles");
        _runs.Records[record.id] = record;
        return record;
    }

    private AssessmentSpoke Spoke(FakeJudge judge, AssessmentPrompt? prompt = null) => new(
        _runs, _gate, judge, _evidence, new FakePromptShield(),
        _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Snapshot)),
        prompt ?? Prompt(), Options, new HubAudit(_timeline), NullLogger<AssessmentSpoke>.Instance);

    private FindingDoc Finding(RunRecord run, string name) =>
        _runs.Records[run.id].findings!.Single(finding => finding.requirementId == $"{name}/v1");

    [Fact]
    public async Task The_judge_is_asked_for_an_answer_by_part_with_the_effort_the_prompt_sets()
    {
        var judge = Judge();
        var run = NewRun();

        var result = await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        var findings = judge.Contracts.Where(contract => !contract.ForScope).ToArray();
        Assert.Equal(4, findings.Length); // the four judged requirements
        Assert.All(findings, contract =>
        {
            Assert.Equal(FindingByPartSchema.Name, contract.Name);
            Assert.Equal(FindingByPartSchema.Json, contract.Json);
            Assert.Equal("medium", contract.ReasoningEffort);
        });
        Assert.All(judge.DeveloperMessages, message => Assert.Contains("You do not name a result.", message));
    }

    [Fact]
    public async Task The_result_of_each_finding_is_worked_out_from_its_parts()
    {
        var judge = Judge(user =>
            user.Contains("Text: 4.1.1 ") ? ByPart([Part("People are told", PartStates.Done, Notice), Part("Errors are measured", PartStates.Done, Sampled)], "high")
            : user.Contains("Text: The tool is reviewed") ? ByPart([Part("A review from outside", PartStates.NotDone, NoReview), Part("The review is published", PartStates.NothingSaid)])
            : null);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var told = Finding(run, "policy-on-service-and-digital/4-1-1");
        Assert.Equal(FindingResults.Met, told.result);
        Assert.Equal(ConfidenceLevels.High, told.confidence);
        Assert.Equal($"Shown as done: \"{Notice}\" \"{Sampled}\"", told.evidence);
        Assert.Null(told.adjustedBecause);

        var reviewed = Finding(run, "ai-ethics/principle-1");
        Assert.Equal(FindingResults.NotMet, reviewed.result);
        Assert.Equal($"Said or shown as not done: \"{NoReview}\"", reviewed.evidence);
        Assert.Equal(
            "Read part by part. Parts of the requirement, as the assessment listed them. Not done: A review from outside. Nothing said: The review is published.",
            reviewed.explanation);

        var trained = Finding(run, "ai-ethics/principle-2");
        Assert.Equal(FindingResults.UnableToDetermine, trained.result);
        Assert.Equal(ConfidenceLevels.Low, trained.confidence);
        Assert.Equal("", trained.evidence);
    }

    [Fact]
    public async Task A_part_of_which_the_registration_shows_some_and_not_all_gives_partially_met_with_its_passage()
    {
        var judge = Judge(user => user.Contains("Text: Staff are trained")
            ? ByPart([Part("Staff are trained on the tool and on its limits", PartStates.PartlyDone, Sampled)], "medium", "A check is shown, a course is not.")
            : null);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var finding = Finding(run, "ai-ethics/principle-2");
        Assert.Equal(FindingResults.PartiallyMet, finding.result);
        Assert.Equal($"Shown as partly done: \"{Sampled}\"", finding.evidence);
        Assert.Equal(ConfidenceLevels.Medium, finding.confidence);
        Assert.EndsWith("Partly done: Staff are trained on the tool and on its limits.", finding.explanation);
    }

    [Fact]
    public async Task A_part_that_rests_on_words_the_registration_does_not_hold_changes_the_result_and_the_confidence()
    {
        var judge = Judge(user => user.Contains("Text: 4.1.1 ")
            ? ByPart([Part("People are told", PartStates.Done, Notice), Part("Errors are measured", PartStates.Done, "The error rate is below one percent.")], "high")
            : null);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var finding = Finding(run, "policy-on-service-and-digital/4-1-1");
        Assert.Equal(FindingResults.PartiallyMet, finding.result); // the model's list alone would have given met
        Assert.Equal($"Shown as done: \"{Notice}\"", finding.evidence);
        Assert.DoesNotContain("below one percent", finding.evidence);
        Assert.Equal(ConfidenceLevels.Medium, finding.confidence);
        Assert.Equal(ConfidenceRules.NotVerbatim, finding.adjustedBecause);
        Assert.Contains("count as nothing said", finding.explanation);
    }

    [Fact]
    public async Task A_condition_that_fails_is_shown_with_the_words_of_the_registration_or_of_the_instrument()
    {
        var judge = Judge(user => user.Contains("Text: 4.1.2 ")
            ? ByPart([], "high", "The rules are the library's own, so no vendor granted a licence.", conditionFails: true,
                conditionQuotes: [OwnCode, "A proprietary licence is one a vendor grants."])
            : null);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var finding = Finding(run, "policy-on-service-and-digital/4-1-2");
        Assert.Equal(FindingResults.NotApplicable, finding.result);
        Assert.Equal($"\"{OwnCode}\" \"A proprietary licence is one a vendor grants.\"", finding.evidence); // the second is the attached row
        Assert.Equal(ConfidenceLevels.High, finding.confidence);
        Assert.Null(finding.adjustedBecause);
    }

    [Fact]
    public async Task A_condition_said_to_fail_with_nothing_that_shows_it_does_not_take_the_requirement_out()
    {
        var judge = Judge(user => user.Contains("Text: 4.1.2 ")
            ? ByPart([], "high", "The text is general.", conditionFails: true, conditionQuotes: ["It places nothing on this system."])
            : null);
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var finding = Finding(run, "policy-on-service-and-digital/4-1-2");
        Assert.Equal(FindingResults.UnableToDetermine, finding.result);
        Assert.Equal(ConfidenceLevels.Low, finding.confidence);
        Assert.Contains(FindingByPart.ConditionNotShown, finding.explanation);
    }

    [Fact]
    public async Task An_answer_that_names_a_result_is_not_an_answer_by_part_so_it_is_asked_again_and_then_recorded_as_invalid()
    {
        var judge = Judge(user => user.Contains("Text: Staff are trained")
            ? FakeJudge.Answer("met", Sampled, "high", "Shown.")
            : null);
        var run = NewRun();

        var result = await Spoke(judge).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal(2, judge.CallsFor("Text: Staff are trained"));
        var finding = Finding(run, "ai-ethics/principle-2");
        Assert.Equal(ModelFindingParser.InvalidOutputFallback.Result, finding.result);
        Assert.Equal(ModelFindingParser.InvalidOutputFallback.Explanation, finding.explanation);
        Assert.Equal(4, _runs.Records[run.id].findings!.Count(candidate => candidate.requirementId.EndsWith("/v1", StringComparison.Ordinal)
            && !candidate.requirementId.Contains("/6-3/", StringComparison.Ordinal))); // no requirement was dropped
    }

    [Fact]
    public async Task The_calls_of_a_run_by_part_are_counted_as_before()
    {
        var judge = Judge();
        var run = NewRun();

        await Spoke(judge).AssessAsync(run, CancellationToken.None);

        var usage = _runs.Records[run.id].usage!;
        Assert.Equal(judge.Calls + judge.ScopeCalls, usage.calls);
        Assert.Equal((4 * 400) + (judge.ScopeCalls * 300), usage.inputTokens);
    }

    [Fact]
    public async Task With_version_11_the_judge_still_names_the_result_and_nothing_is_worked_out()
    {
        var judge = new FakeJudge(_ => FakeJudge.Answer("met", $"\"{Sampled}\"", "high", "Shown."))
        {
            ClauseAnswers = (_, _) => FakeJudge.Clause("no", "", "medium", "No fact places the system inside."),
        };
        var run = NewRun("assessment-v11");

        await Spoke(judge, Prompt("assessment-v11")).AssessAsync(run, CancellationToken.None);

        var findings = judge.Contracts.Where(contract => !contract.ForScope).ToArray();
        Assert.All(findings, contract => Assert.Equal(FindingSchema.ReasonFirstName, contract.Name));
        var finding = Finding(run, "ai-ethics/principle-2");
        Assert.Equal(FindingResults.Met, finding.result);
        Assert.Equal($"\"{Sampled}\"", finding.evidence);
        Assert.Equal("Shown.", finding.explanation);
        Assert.Equal(ConfidenceLevels.High, finding.confidence);
    }

    [Fact]
    public async Task With_version_11_an_answer_by_part_is_not_a_finding()
    {
        var judge = new FakeJudge(_ => ByPart([Part("Everything", PartStates.Done, Sampled)], "high"))
        {
            ClauseAnswers = (_, _) => FakeJudge.Clause("no", "", "medium", "No fact places the system inside."),
        };
        var run = NewRun("assessment-v11");

        await Spoke(judge, Prompt("assessment-v11")).AssessAsync(run, CancellationToken.None);

        Assert.All(_runs.Records[run.id].findings!.Where(finding => !finding.requirementId.Contains("/6-3/", StringComparison.Ordinal)),
            finding => Assert.Equal(ModelFindingParser.InvalidOutputFallback.Explanation, finding.explanation));
    }

    [Fact]
    public void The_contract_of_a_finding_follows_the_prompt()
    {
        Assert.Equal(AnswerSchema.FindingByPart with { ReasoningEffort = "medium" }, AnswerSchema.FindingOf(Prompt()));
        Assert.Equal(AnswerSchema.FindingByPart with { ReasoningEffort = "medium" }, AnswerSchema.FindingOf(Prompt("assessment-v12")));
        Assert.Equal(AnswerSchema.FindingReasonFirst with { ReasoningEffort = "medium" }, AnswerSchema.FindingOf(Prompt("assessment-v11")));
        Assert.Equal(AnswerSchema.Finding, AnswerSchema.FindingOf(Prompt("assessment-v4")));
        Assert.False(AnswerSchema.FindingByPart.ForScope);
        Assert.Equal(AnswerSchema.ScopeClause with { ReasoningEffort = "high" }, AnswerSchema.ScopeClauseOf(Prompt()));
    }
}
