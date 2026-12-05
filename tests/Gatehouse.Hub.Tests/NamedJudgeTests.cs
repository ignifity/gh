using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The judges an operator names beside the one the hub serves with (13 Nov 2026; essential
/// outcome 3A, residency). Where a prompt is processed depends on the deployment. So the
/// organization names a judge for each deployment it may use, an evaluation run names the
/// judge it is asked of, and one key says which judge serves. These tests hold three
/// promises: a run is judged by the judge its record names and by no other, a name the hub
/// cannot use judges nothing, and a hub never serves with another judge than the operator named.
/// </summary>
public class NamedJudgeTests
{
    private const string Canada = "canada-east-gpt-4o";
    private const string CanadaDeployment = "gatehouse-judge-canada";
    private const string Label = "ops-1.1/kettle-watcher/1";

    private static readonly HubOptions Options = new("assessment-v11", "0", "gatehouse-judge", "snap-roles");

    private static IConfiguration Configuration(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(pair => pair.Key, pair => (string?)pair.Value, StringComparer.Ordinal))
            .Build();

    private static (string, string) Key(string name, string part, string value) => ($"{NamedJudges.Section}:{name}:{part}", value);

    // ---- The configuration ----

    [Fact]
    public void A_judge_is_named_with_its_account_its_deployment_and_whether_it_takes_a_reasoning_effort()
    {
        var (judges, unreadable) = NamedJudges.Read(Configuration(
            Key(Canada, "Endpoint", "https://gatehouseca.openai.azure.com/"),
            Key(Canada, "Deployment", " gatehouse-judge-canada "),
            Key(Canada, "Reasoning", "false"),
            Key("global-mini", "Endpoint", "https://gatehouseai.openai.azure.com/"),
            Key("global-mini", "Deployment", "gatehouse-judge")));

        Assert.Empty(unreadable);
        Assert.Equal(
            [
                new NamedJudgeSetting(Canada, new Uri("https://gatehouseca.openai.azure.com/"), CanadaDeployment, false),
                // A judge that does not say takes a reasoning effort, as the serving judge always did.
                new NamedJudgeSetting("global-mini", new Uri("https://gatehouseai.openai.azure.com/"), "gatehouse-judge", true),
            ],
            judges);
    }

    [Fact]
    public void A_configuration_that_names_no_judge_holds_none()
    {
        var (judges, unreadable) = NamedJudges.Read(Configuration(("Gatehouse:Agents:Assessment:Model", "gatehouse-judge")));

        Assert.Empty(judges);
        Assert.Empty(unreadable);
    }

    [Theory]
    [InlineData("Canada", "https://a.invalid/", "d", "true", "its name is not lower case letters, digits and hyphens, at most 32.")]
    [InlineData("canada", "http://a.invalid/", "d", "true", "its Endpoint is not an https address.")]
    [InlineData("canada", "a.invalid", "d", "true", "its Endpoint is not an https address.")]
    [InlineData("canada", "", "d", "true", "its Endpoint is not an https address.")]
    [InlineData("canada", "https://a.invalid/", " ", "true", "it has no Deployment.")]
    [InlineData("canada", "https://a.invalid/", "d", "no", "its Reasoning is not true or false.")]
    public void A_judge_that_is_half_named_is_left_out_and_says_why(string name, string endpoint, string deployment, string reasoning, string why)
    {
        var (judges, unreadable) = NamedJudges.Read(Configuration(
            Key(name, "Endpoint", endpoint), Key(name, "Deployment", deployment), Key(name, "Reasoning", reasoning),
            Key("other", "Endpoint", "https://b.invalid/"), Key("other", "Deployment", "e")));

        // The judge beside it is still read: one mistake does not take the others away.
        Assert.Equal(["other"], judges.Select(judge => judge.Name));
        Assert.Equal(why, Assert.Single(unreadable).Value);
        Assert.Equal(name, Assert.Single(unreadable).Key);
    }

    // ---- The judge that serves ----

    private static readonly IReadOnlyList<NamedJudgeSetting> OneJudge =
        [new(Canada, new Uri("https://gatehouseca.openai.azure.com/"), CanadaDeployment, false)];

    private static readonly IReadOnlyDictionary<string, string> NoneUnreadable = new Dictionary<string, string>(StringComparer.Ordinal);

    [Fact]
    public void Without_the_key_the_hub_serves_as_it_always_did()
    {
        Assert.Null(NamedJudges.Serving(Configuration(), OneJudge, NoneUnreadable));
        Assert.Null(NamedJudges.Serving(Configuration((NamedJudges.ServingKey, " ")), OneJudge, NoneUnreadable));
    }

    [Fact]
    public void The_key_names_the_judge_the_hub_serves_with()
    {
        Assert.Equal(OneJudge[0], NamedJudges.Serving(Configuration((NamedJudges.ServingKey, " canada-east-gpt-4o ")), OneJudge, NoneUnreadable));
    }

    [Fact]
    public void A_key_that_names_no_judge_stops_the_start_and_says_what_to_do()
    {
        // A hub that served with another judge than the operator named would process prompts
        // where the operator said it must not. It does not start.
        var stopped = Assert.Throws<InvalidOperationException>(
            () => NamedJudges.Serving(Configuration((NamedJudges.ServingKey, "canada-central")), OneJudge, NoneUnreadable));

        Assert.Equal(
            "Gatehouse:Agents:Assessment:Judge names the judge canada-central, and Gatehouse:Agents:Assessment:Judges holds no judge of that name. " +
            "Name it there with its Endpoint and its Deployment, or take the key out to serve with Gatehouse:Agents:Assessment:Model.",
            stopped.Message);
    }

    [Fact]
    public void A_key_that_names_a_judge_that_cannot_be_used_stops_the_start_with_the_reason()
    {
        var unreadable = new Dictionary<string, string>(StringComparer.Ordinal) { ["canada-central"] = "it has no Deployment." };

        var stopped = Assert.Throws<InvalidOperationException>(
            () => NamedJudges.Serving(Configuration((NamedJudges.ServingKey, "canada-central")), OneJudge, unreadable));

        Assert.Equal(
            "Gatehouse:Agents:Assessment:Judge names the judge canada-central, and it cannot be used: it has no Deployment. " +
            "Mend it under Gatehouse:Agents:Assessment:Judges:canada-central in App Configuration.",
            stopped.Message);
    }

    // ---- The set of judges a run can name ----

    [Fact]
    public void A_set_gives_a_judge_by_its_name_and_says_why_a_name_cannot_be_used()
    {
        var canada = new NamedJudge(Canada, CanadaDeployment, new FakeJudge(_ => FakeJudge.Answer("met", "", "low", "")));
        var set = new JudgeSet(
            [canada, new NamedJudge("a-second", "d", canada.Judge)],
            new Dictionary<string, string>(StringComparer.Ordinal) { ["half"] = "it has no Deployment." });

        Assert.Equal(["a-second", Canada], set.Names);
        Assert.True(set.TryGet(Canada, out var found));
        Assert.Same(canada, found);
        Assert.Equal(CanadaDeployment, set.DeploymentOf(Canada));
        Assert.False(set.TryGet("canada", out _));
        Assert.Null(set.DeploymentOf("canada"));

        Assert.Equal(
            "the judge canada is not among the judges this hub is configured with: a-second, canada-east-gpt-4o.", set.WhyNot("canada"));
        Assert.Equal(
            "the judge half is named in the configuration of this hub and cannot be used: it has no Deployment.", set.WhyNot("half"));
        Assert.Equal(
            "the judge canada is not a judge of this hub: its configuration names no judge beside the one it serves with.",
            JudgeSet.None.WhyNot("canada"));
    }

    // ---- The record of a run that names a judge ----

    private static string Envelope(string judge) =>
        """
        {"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/0/revisions/0","id":"evaluation-0001","time":"2026-11-13T19:40:00Z",
         "data":{"workItemId":0,"revision":0,"phase":1,
                 "evaluation":{"promptVersion":"assessment-v11","snapshotId":"snap-roles","label":"ops-1.1/kettle-watcher/1","entry":"kettle-watcher"JUDGE}}}
        """.Replace("JUDGE", judge);

    private static async Task<RunRecord> RecordOfAsync(string judge, JudgeSet? judges)
    {
        var runs = new FakeRunStore();
        var processor = new HubProcessor(
            runs, Options, new FakeAssessmentSpoke(), new HubAudit(new FakeTraceabilityStore()),
            new FakeWorkItemGate(new Registration("T", "", "", "", "", "")),
            _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()), judges: judges);

        await processor.HandleAsync(Envelope(judge), CancellationToken.None);
        return Assert.Single(runs.Records.Values);
    }

    private static JudgeSet SetOf(IJudge judge) => new([new NamedJudge(Canada, CanadaDeployment, judge)]);

    [Fact]
    public async Task The_record_of_a_run_that_names_a_judge_names_the_judge_and_its_deployment()
    {
        var record = await RecordOfAsync(""","judge":"canada-east-gpt-4o" """, SetOf(new FakeJudge(_ => FakeJudge.Answer("met", "", "low", ""))));

        Assert.Equal(Canada, record.evaluation!.judge);
        Assert.Equal(CanadaDeployment, record.model); // the deployment that judges, not the one the hub serves with
        Assert.Empty(InterfaceSchema.AgainstRecord(record));
    }

    [Fact]
    public async Task The_record_of_a_run_that_names_no_judge_names_the_deployment_the_hub_serves_with()
    {
        var record = await RecordOfAsync("", SetOf(new FakeJudge(_ => FakeJudge.Answer("met", "", "low", ""))));

        Assert.Null(record.evaluation!.judge);
        Assert.Equal("gatehouse-judge", record.model);
    }

    [Fact]
    public async Task The_record_of_a_run_that_names_a_judge_the_hub_cannot_use_names_no_model()
    {
        // Nothing will judge it: the spoke ends the run with the reason. A record that named the
        // serving deployment would say that a model judged which never saw the run.
        var record = await RecordOfAsync(""","judge":"canada-central" """, SetOf(new FakeJudge(_ => FakeJudge.Answer("met", "", "low", ""))));

        Assert.Equal("canada-central", record.evaluation!.judge);
        Assert.Null(record.model);
    }

    // ---- The spoke ----

    private const string Directive = "Directive on Automated Decision-Making";

    private static RequirementChunk Chunk(string name, string role, string body) =>
        new($"{Chunker.DocumentSlug(Directive)}/{name}/v1", Directive, $"{Directive} > {name}", 1, body, "https://standards.invalid/" + name)
        {
            Role = role,
        };

    /// <summary>A scope clause and a requirement, so that a run asks its judge both kinds of question.</summary>
    private static readonly IReadOnlyList<RequirementChunk> Snapshot =
    [
        Chunk("5-1", Roles.Gate, "5.1 This directive applies to any automated decision system used to make an administrative decision about a client."),
        Chunk("6-2-1", Roles.Judge, "6.2.1 Clients are given notice."),
    ];

    private static readonly Registration Kettle = new(
        "Tamarack Kettle Watcher", RegisterEntries.NoOwner, "Tells the staff room when the kettle has boiled.", "Level I",
        Directive, "A sensor and a small model. Nobody is told that a model is used.", WorkItemType: AzureDevOpsWorkItemGate.AiSystemType);

    private static FakeJudge Answering() => new(_ => FakeJudge.Answer("not met", "\"Nobody is told that a model is used.\"", "high", "No notice."))
    {
        ClauseAnswers = (_, _) => FakeJudge.Clause("yes", "\"A sensor and a small model.\"", "high", "It is one."),
    };

    private static AssessmentPrompt PromptOf(string version) =>
        AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", version + ".md")));

    private static AssessmentSpoke Spoke(
        FakeRunStore runs, FakeJudge serving, FakeEvidenceStore evidence, JudgeSet? judges, string prompt = "assessment-v11") => new(
        runs, new FakeWorkItemGate(Kettle), serving, evidence, new FakePromptShield(),
        _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Snapshot)),
        PromptOf(prompt), Options with { AssessmentPromptVersion = prompt }, new HubAudit(new FakeTraceabilityStore()), NullLogger<AssessmentSpoke>.Instance,
        entries: new RegisterEntries(new Dictionary<string, Registration>(StringComparer.Ordinal) { ["kettle-watcher"] = Kettle }),
        judges: judges);

    private static RunRecord NewRun(FakeRunStore runs, string? judge, string? model, string prompt = "assessment-v11")
    {
        var record = new RunRecord(
            RunIdentity.ComputeEvaluationRunId(0, 0, 1, prompt, "snap-roles", Label, "kettle-watcher"), 0, 0, 1, prompt,
            "Preparing", "evt-evaluation", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: model, snapshotId: "snap-roles", evaluation: new EvaluationDoc(Label, entry: "kettle-watcher", judge: judge));
        runs.Records[record.id] = record;
        return record;
    }

    [Fact]
    public async Task A_run_that_names_a_judge_is_judged_by_that_judge_and_never_by_the_serving_one()
    {
        var runs = new FakeRunStore();
        var serving = Answering();
        var canada = Answering();
        var evidence = new FakeEvidenceStore();
        var run = NewRun(runs, Canada, CanadaDeployment);

        var result = await Spoke(runs, serving, evidence, SetOf(canada)).AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        // Every question went to the named judge: the scope clause, three times, and the requirement.
        Assert.Equal((0, 0), (serving.Calls, serving.ScopeCalls));
        Assert.Equal((1, 3), (canada.Calls, canada.ScopeCalls));

        var finished = runs.Records[run.id];
        Assert.Equal(RunState.Evaluated.ToString(), finished.state);
        Assert.Equal(CanadaDeployment, finished.model);
        Assert.Equal(Canada, finished.evaluation!.judge);

        // The evidence file names the deployment that judged.
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved.Values));
        Assert.Equal(CanadaDeployment, file.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public async Task A_run_of_an_older_prompt_asks_its_scope_of_the_named_judge_too()
    {
        // assessment-v9 asks the scope of an instrument in two questions, three times, and not
        // clause by clause. That path names its judge like the others.
        JudgeAnswer covered = FakeJudge.Parts("yes", 1, "no", 0, "\"A sensor and a small model.\"", "high", "It is one.");
        var runs = new FakeRunStore();
        var serving = new FakeJudge(_ => FakeJudge.Answer("not met", "", "low", "")) { ScopeAnswers = _ => covered };
        var canada = new FakeJudge(_ => FakeJudge.Answer("not met", "\"Nobody is told that a model is used.\"", "high", "No notice.")) { ScopeAnswers = _ => covered };
        var run = NewRun(runs, Canada, CanadaDeployment, "assessment-v9");

        var result = await Spoke(runs, serving, new FakeEvidenceStore(), SetOf(canada), "assessment-v9").AssessAsync(run, CancellationToken.None);

        Assert.Equal(HubOutcome.Assessed, result.Outcome);
        Assert.Equal((0, 0), (serving.Calls, serving.ScopeCalls));
        Assert.Equal(1, canada.Calls);
        Assert.True(canada.ScopeCalls >= 1, "the named judge was asked no scope question");
    }

    [Fact]
    public async Task The_model_of_a_run_of_a_named_judge_is_the_deployment_the_hub_holds_for_it()
    {
        // The record was made with another word for the model, as when the operator changed the
        // deployment of a judge after the run was asked for. What judged is what is written.
        var runs = new FakeRunStore();
        var evidence = new FakeEvidenceStore();
        var run = NewRun(runs, Canada, "an-earlier-deployment");

        await Spoke(runs, Answering(), evidence, SetOf(Answering())).AssessAsync(run, CancellationToken.None);

        Assert.Equal(CanadaDeployment, runs.Records[run.id].model);
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved.Values));
        Assert.Equal(CanadaDeployment, file.RootElement.GetProperty("model").GetString());
    }

    [Fact]
    public async Task A_run_that_names_no_judge_is_judged_by_the_serving_one_also_when_judges_are_named()
    {
        var runs = new FakeRunStore();
        var serving = Answering();
        var canada = Answering();
        var run = NewRun(runs, judge: null, model: "gatehouse-judge");

        await Spoke(runs, serving, new FakeEvidenceStore(), SetOf(canada)).AssessAsync(run, CancellationToken.None);

        Assert.Equal((1, 3), (serving.Calls, serving.ScopeCalls));
        Assert.Equal((0, 0), (canada.Calls, canada.ScopeCalls));
        Assert.Equal("gatehouse-judge", runs.Records[run.id].model);
    }

    [Theory]
    [InlineData(true, "the judge canada-central is not among the judges this hub is configured with: canada-east-gpt-4o.")]
    [InlineData(false, "the judge canada-central is not a judge of this hub: its configuration names no judge beside the one it serves with.")]
    public async Task A_run_that_names_a_judge_the_hub_cannot_use_ends_with_the_reason_and_no_judge_is_asked(bool anotherIsNamed, string why)
    {
        var runs = new FakeRunStore();
        var serving = Answering();
        var canada = Answering();
        var run = NewRun(runs, "canada-central", model: null);

        await Spoke(runs, serving, new FakeEvidenceStore(), anotherIsNamed ? SetOf(canada) : null).AssessAsync(run, CancellationToken.None);

        var finished = runs.Records[run.id];
        Assert.Equal(RunState.Failed.ToString(), finished.state);
        Assert.Equal(why, finished.evaluation!.stopped);
        // It is never judged by the serving judge in place of the one it named.
        Assert.Equal((0, 0, 0, 0), (serving.Calls, serving.ScopeCalls, canada.Calls, canada.ScopeCalls));
        Assert.Null(finished.findings);
    }

    // ---- What is sent to a model that does not reason ----

#pragma warning disable OPENAI001 // the reasoning effort is an experimental member of the OpenAI library (Judge.cs)
    [Fact]
    public void A_judge_whose_deployment_takes_no_reasoning_effort_is_never_sent_one()
    {
        var contract = AnswerSchema.Finding with { ReasoningEffort = "medium" };

        Assert.Equal("medium", AzureOpenAIJudge.OptionsOf(contract, sendsReasoningEffort: true).ReasoningEffortLevel?.ToString());
        Assert.Null(AzureOpenAIJudge.OptionsOf(contract, sendsReasoningEffort: false).ReasoningEffortLevel);
        // A contract without an effort sends none to either.
        Assert.Null(AzureOpenAIJudge.OptionsOf(AnswerSchema.Finding, sendsReasoningEffort: true).ReasoningEffortLevel);
        // The strict output contract goes to both.
        Assert.NotNull(AzureOpenAIJudge.OptionsOf(contract, sendsReasoningEffort: false).ResponseFormat);
    }
#pragma warning restore OPENAI001
}
