using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Intake;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>The evaluation door for a draft registration of the intake, held against the
/// published interface of the doors (interfaces/openapi.json, from version 0.21.0): what the file
/// takes, the door takes, and what the door answers and publishes is what the files describe.</summary>
public class DraftEvaluationDoorInterfaceTests
{
    private const string Good = """{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1","label":"batch-1/01/1"}""";

    private sealed class Publisher : IEventPublisher
    {
        public List<OutboundEvent> Events { get; } = [];

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            Events.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    private static JsonElement Door =>
        InterfaceSchema.OpenApi.GetProperty("paths").GetProperty("/api/evaluations").GetProperty("post");

    [Fact]
    public void The_door_takes_what_the_file_says_it_takes_and_refuses_what_the_file_refuses()
    {
        (string What, string Body, bool Taken)[] asks =
        [
            ("the three parts", Good, true),
            ("with who asks and a judge", Good.Replace("}", ",\"requestedBy\":\"Q\",\"judge\":\"drafter-canada\"}"), true),
            ("a prompt version of two digits", Good.Replace("registration-draft-v1", "registration-draft-v12"), true),
            ("no source", """{"promptVersion":"registration-draft-v1","label":"a"}""", false),
            ("no prompt version", """{"source":"01-staffing-forecaster-chat","label":"a"}""", false),
            ("no label", """{"source":"01-staffing-forecaster-chat","promptVersion":"registration-draft-v1"}""", false),
            ("a source name with a capital", Good.Replace("01-staffing-forecaster-chat", "Staffing"), false),
            ("a source name with a path", Good.Replace("01-staffing-forecaster-chat", "../01"), false),
            ("a source name with its ending", Good.Replace("01-staffing-forecaster-chat", "01-staffing-forecaster-chat.txt"), false),
            ("a card in place of the source", Good.Replace("\"source\"", "\"card\""), false),
            ("a card beside the source", Good.Replace("}", ",\"card\":\"01-staffing-forecaster-chat\"}"), false),
            ("a prompt of another kind", Good.Replace("registration-draft-v1", "registration-card-v1"), false),
            ("an assessment prompt", Good.Replace("registration-draft-v1", "assessment-v15"), false),
            ("version 0", Good.Replace("registration-draft-v1", "registration-draft-v0"), false),
            ("a version that is no number", Good.Replace("registration-draft-v1", "registration-draft-vx"), false),
            ("a label with a bar", Good.Replace("batch-1/01/1", "a|b"), false),
            ("a judge with a capital", Good.Replace("}", ",\"judge\":\"Drafter\"}"), false),
            ("who asks, empty", Good.Replace("}", ",\"requestedBy\":\"\"}"), false),
            ("a snapshot", Good.Replace("}", ",\"snapshotId\":\"snap-57f7ab55c8efe023\"}"), false),
            ("a work item", Good.Replace("}", ",\"workItemId\":5}"), false),
            ("a register entry", Good.Replace("}", ",\"entry\":\"kettle-watcher\"}"), false),
            ("the text of a source", Good.Replace("}", ",\"text\":\"Words.\"}"), false),
        ];
        foreach (var (what, body, taken) in asks)
        {
            Assert.True(taken == (DraftEvaluationAsks.Parse(body).Ask is not null), $"the door: {what}");
            Assert.True(taken == (InterfaceSchema.Against("DraftEvaluationAsk", body).Count == 0), $"the file: {what}");
        }
    }

    [Fact]
    public void Each_request_the_door_takes_is_one_of_the_two_forms_of_the_file_and_never_both()
    {
        const string ofAnAssessment = """{"workItemId":5,"promptVersion":"assessment-v6","snapshotId":"snap-57f7ab55c8efe023","label":"batch-12/1"}""";
        var body = Door.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("schema");

        Assert.Equal(2, body.GetProperty("oneOf").GetArrayLength());
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(Good), body, InterfaceSchema.OpenApi));
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(ofAnAssessment), body, InterfaceSchema.OpenApi));
        Assert.NotEmpty(InterfaceSchema.Against("EvaluationAsk", Good));
        Assert.NotEmpty(InterfaceSchema.Against("DraftEvaluationAsk", ofAnAssessment));
        // A body with both a source and a work item is neither form.
        Assert.NotEmpty(InterfaceSchema.Problems(
            InterfaceSchema.Parse(ofAnAssessment.Replace("}", ",\"source\":\"01-staffing-forecaster-chat\"}")), body, InterfaceSchema.OpenApi));
    }

    [Fact]
    public async Task The_answer_of_the_door_and_the_event_it_publishes_are_what_the_files_describe()
    {
        var publisher = new Publisher();
        var plain = await EvaluationAsks.HandleAsync(Good, publisher, CancellationToken.None);
        var named = await EvaluationAsks.HandleAsync(
            Good.Replace("}", ",\"judge\":\"drafter-canada\",\"requestedBy\":\"a runner\"}"), publisher, CancellationToken.None, "principal0123456789ab");

        Assert.Empty(InterfaceSchema.Against("DraftEvaluationAsked", plain.Body));
        Assert.Empty(InterfaceSchema.Against("DraftEvaluationAsked", named.Body));
        Assert.NotEmpty(InterfaceSchema.Against("EvaluationAsked", plain.Body));
        var answer = Door.GetProperty("responses").GetProperty("202").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(plain.Body), answer, InterfaceSchema.OpenApi));

        Assert.Equal(2, publisher.Events.Count);
        foreach (var published in publisher.Events)
        {
            Assert.Empty(InterfaceSchema.AgainstEvent(published.ToEnvelopeJson()));
            Assert.True(GatehouseEventParser.Parse(published.ToEnvelopeJson()).Ok);
        }
    }

    [Fact]
    public void The_file_has_the_version_that_brought_the_draft_form_of_the_door()
    {
        var version = InterfaceSchema.OpenApi.GetProperty("info").GetProperty("version").GetString()!.Split('.').Select(int.Parse).ToArray();

        Assert.True(version[0] > 0 || version[1] >= 21, "the draft form of the evaluation door names a source from version 0.21.0");
        Assert.Contains("0.21.0", Door.GetProperty("description").GetString());
        Assert.Contains("0.21.0", InterfaceSchema.Named("DraftEvaluationAsk").GetProperty("description").GetString());
        Assert.Contains("0.21.0", InterfaceSchema.Named("DraftEvaluationAsked").GetProperty("description").GetString());
        Assert.Contains("0.21.0", InterfaceSchema.Named("DraftEvidenceFile").GetProperty("description").GetString());
    }

    [Fact]
    public void The_rule_of_a_prompt_version_of_the_intake_is_one_rule_in_the_file_and_at_the_door()
    {
        var pattern = InterfaceSchema.Named("DraftEvaluationAsk").GetProperty("properties").GetProperty("promptVersion").GetProperty("pattern").GetString()!;
        var whole = pattern.TrimEnd('$') + @"\z";
        string[] names =
        [
            "registration-draft-v1", "registration-draft-v10", "registration-draft-v0", "registration-draft-v01", "registration-draft-v", "registration-draft-v1\n",
            "assessment-v1", "registration-draft", "registration-card-v1", "Registration-draft-v1", "registration-draft-v" + new string('9', 44), "registration-draft-v" + new string('9', 45),
        ];
        foreach (var name in names)
        {
            Assert.True(
                System.Text.RegularExpressions.Regex.IsMatch(name, whole)
                    == (DraftEvaluationRequest.IsPromptVersion(name) && DraftEvaluationAsks.IsPromptOfTheIntake(name)),
                name);
        }
    }
}
