using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// A draft registration of the intake asked for as an evaluation run (slice 3 of
/// docs/intake/plan.md): a RequirementRequested event about no work item that names a source of
/// the test set and a prompt version. The event carries no content. A RequirementRequested
/// event of a card of the board is read as it always was.
/// </summary>
public class DraftEvaluationEventTests
{
    private const string Asked = """{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat"}""";

    private static string Envelope(
        string? draft = Asked, long workItemId = 0, int revision = 0, string phase = "\"phase\":1,",
        string type = "RequirementRequested", string more = "") =>
        """
        {"specversion":"1.0","type":"TYPE","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/ID/revisions/REV","id":"draft-0001","time":"2026-11-27T12:00:00Z",
         "data":{"workItemId":ID,"revision":REV,PHASE"requested_by":{"id":null,"name":"a runner"}MORE DRAFT}}
        """.Replace("TYPE", type).Replace("ID", workItemId.ToString()).Replace("REV", revision.ToString())
            .Replace("PHASE", phase).Replace("MORE", more)
            .Replace("DRAFT", draft is null ? string.Empty : ",\"draftEvaluation\":" + draft);

    private static string Refused(string envelope)
    {
        var parsed = GatehouseEventParser.Parse(envelope);
        Assert.False(parsed.Ok);
        return parsed.Error!;
    }

    [Fact]
    public void A_draft_evaluation_is_read_with_the_source_the_prompt_version_and_the_label()
    {
        var parsed = GatehouseEventParser.Parse(Envelope());

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(EventTypes.RequirementRequested, parsed.Event!.Type);
        Assert.Equal(0, parsed.Event.WorkItemId);
        Assert.Equal(new DraftEvaluationRequest("registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"), parsed.Event.DraftEvaluation);
        Assert.Null(parsed.Event.Evaluation);
    }

    [Fact]
    public void A_draft_evaluation_may_name_the_judge_that_drafts()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Asked.Replace("}", ",\"judge\":\"drafter-canada\"}")));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("drafter-canada", parsed.Event!.DraftEvaluation!.Judge);
    }

    [Fact]
    public void A_requirement_event_of_a_card_is_read_as_before_and_asks_for_no_draft_evaluation()
    {
        foreach (var draft in new[] { null, "null" })
        {
            var parsed = GatehouseEventParser.Parse(Envelope(draft, workItemId: 41, revision: 3));

            Assert.True(parsed.Ok, parsed.Error);
            Assert.Equal(41, parsed.Event!.WorkItemId);
            Assert.Equal(1, parsed.Event.Phase);
            Assert.Null(parsed.Event.DraftEvaluation);
        }
    }

    [Theory]
    [InlineData("""{"label":"batch-1/01/1","source":"01-staffing-forecaster-chat"}""")]
    [InlineData("""{"promptVersion":"registration-draft-v1","source":"01-staffing-forecaster-chat"}""")]
    [InlineData("""{"promptVersion":"registration-draft-v1","label":"batch-1/01/1"}""")]
    [InlineData("""{"promptVersion":"","label":"batch-1/01/1","source":"01-staffing-forecaster-chat"}""")]
    [InlineData("""{"promptVersion":7,"label":"batch-1/01/1","source":"01-staffing-forecaster-chat"}""")]
    [InlineData("\"01-staffing-forecaster-chat\"")]
    [InlineData("[]")]
    public void A_draft_evaluation_that_is_half_named_is_refused(string draft)
    {
        Assert.Contains("data.draftEvaluation must hold", Refused(Envelope(draft)));
    }

    [Theory]
    [InlineData("../sources/01-staffing-forecaster-chat")]
    [InlineData("01-staffing-forecaster-chat.txt")]
    [InlineData("01-staffing-forecaster-chat.docx")]
    [InlineData("01 staffing")]
    [InlineData("Staffing")]
    [InlineData("-01")]
    [InlineData("sources/01")]
    public void A_source_name_that_could_walk_out_of_the_folder_is_refused(string source)
    {
        var draft = Asked.Replace("01-staffing-forecaster-chat", source);

        Assert.Contains("data.draftEvaluation must hold", Refused(Envelope(draft)));
    }

    [Theory]
    [InlineData("../prompts/assessment-v1")]
    [InlineData("registration draft 1")]
    [InlineData(".hidden")]
    [InlineData("a/b")]
    public void A_prompt_version_that_is_no_file_name_is_refused(string promptVersion)
    {
        var draft = Asked.Replace("registration-draft-v1", promptVersion);

        Assert.Contains("data.draftEvaluation must hold", Refused(Envelope(draft)));
    }

    [Theory]
    [InlineData(" batch")]
    [InlineData("batch\\nsecond line")]
    [InlineData("batch;drop")]
    public void A_label_outside_the_rule_of_a_label_is_refused(string label)
    {
        var draft = Asked.Replace("batch-1/01/1", label);

        Assert.Contains("data.draftEvaluation must hold", Refused(Envelope(draft)));
    }

    [Fact]
    public void A_label_of_eighty_signs_is_taken_and_one_of_eighty_one_is_not()
    {
        Assert.True(GatehouseEventParser.Parse(Envelope(Asked.Replace("batch-1/01/1", new string('a', 80)))).Ok);
        Assert.False(GatehouseEventParser.Parse(Envelope(Asked.Replace("batch-1/01/1", new string('a', 81)))).Ok);
        Assert.True(DraftEvaluationRequest.IsPromptVersion(new string('a', 64)));
        Assert.False(DraftEvaluationRequest.IsPromptVersion(new string('a', 65)));
    }

    [Fact]
    public void The_shape_is_closed_so_no_content_can_ride_along()
    {
        var draft = Asked.Replace("}", ",\"text\":\"The text of a source.\"}");

        Assert.Contains("beside them only judge", Refused(Envelope(draft)));
    }

    [Theory]
    [InlineData("Drafter")]
    [InlineData("a judge")]
    [InlineData("")]
    public void A_judge_name_outside_the_rule_is_refused(string judge)
    {
        var draft = Asked.Replace("}", ",\"judge\":\"" + judge + "\"}");

        Assert.Contains("data.draftEvaluation.judge", Refused(Envelope(draft)));
    }

    [Theory]
    [InlineData("""{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","card":"01-staffing-forecaster-chat"}""")]
    [InlineData("""{"promptVersion":"registration-draft-v1","label":"batch-1/01/1","source":"01-staffing-forecaster-chat","card":"01-staffing-forecaster-chat"}""")]
    public void The_part_card_of_the_kind_of_draft_that_was_there_before_is_not_read(string draft)
    {
        Assert.Contains("data.draftEvaluation must hold", Refused(Envelope(draft)));
    }

    [Fact]
    public void A_draft_evaluation_about_a_work_item_is_refused()
    {
        Assert.Contains("work item id 0", Refused(Envelope(workItemId: 41)));
        Assert.Contains("work item id 0", Refused(Envelope(revision: 3)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("\"phase\":2,")]
    [InlineData("\"phase\":0,")]
    public void A_draft_evaluation_at_another_phase_than_gate_1_is_refused(string phase)
    {
        Assert.Contains("phase 1", Refused(Envelope(phase: phase)));
    }

    [Theory]
    [InlineData("AssessmentRequested")]
    [InlineData("ReassessmentRequired")]
    [InlineData("GateApproved")]
    [InlineData("StateChanged")]
    public void A_draft_evaluation_on_another_type_of_event_is_refused(string type)
    {
        Assert.Contains("belongs on a RequirementRequested event", Refused(Envelope(type: type)));
    }

    [Fact]
    public void A_draft_evaluation_beside_an_evaluation_of_an_assessment_is_refused()
    {
        const string evaluation = ""","evaluation":{"promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"x"}""";

        Assert.Contains("asks for nothing else", Refused(Envelope(more: evaluation)));
    }

    [Fact]
    public void The_id_of_the_run_is_made_from_the_gate_the_prompt_version_the_label_and_the_source()
    {
        var id = RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat");

        Assert.Matches("^run-[0-9a-f]{16}$", id);
        Assert.Equal(id, RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"));
        Assert.NotEqual(id, RunIdentity.ComputeDraftEvaluationRunId(2, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"));
        Assert.NotEqual(id, RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v2", "batch-1/01/1", "01-staffing-forecaster-chat"));
        Assert.NotEqual(id, RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/2", "01-staffing-forecaster-chat"));
        Assert.NotEqual(id, RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "10-meeting-notes-helper-chat"));
    }

    [Fact]
    public void A_text_can_not_be_read_as_part_of_its_neighbour()
    {
        Assert.NotEqual(
            RunIdentity.ComputeDraftEvaluationRunId(1, "v1", "a", "bc"),
            RunIdentity.ComputeDraftEvaluationRunId(1, "v1", "ab", "c"));
    }

    [Fact]
    public void The_run_of_a_draft_is_never_the_evaluation_run_of_an_assessment_of_an_entry()
    {
        Assert.NotEqual(
            RunIdentity.ComputeEvaluationRunId(0, 0, 1, "registration-draft-v1", "snap-0000000000000000", "batch-1/01/1", "01-staffing-forecaster-chat"),
            RunIdentity.ComputeDraftEvaluationRunId(1, "registration-draft-v1", "batch-1/01/1", "01-staffing-forecaster-chat"));
    }

    [Theory]
    [InlineData("", "label", "source")]
    [InlineData("v1", " ", "source")]
    [InlineData("v1", "label", "")]
    public void An_id_is_never_made_from_an_empty_part(string promptVersion, string label, string source)
    {
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeDraftEvaluationRunId(1, promptVersion, label, source));
    }
}
