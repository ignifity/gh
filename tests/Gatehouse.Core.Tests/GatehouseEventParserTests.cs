using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

public class GatehouseEventParserTests
{
    private const string Good =
        """{"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/test","subject":"workitems/2/revisions/1","id":"test-0002","time":"2026-11-02T22:40:00Z","data":{"workItemId":2,"revision":1,"phase":1}}""";

    [Fact]
    public void The_test_event_posted_on_2_November_is_accepted()
    {
        var result = GatehouseEventParser.Parse(Good);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("AssessmentRequested", result.Event!.Type);
        Assert.Equal(2, result.Event.WorkItemId);
        Assert.Equal(1, result.Event.Revision);
        Assert.Equal(1, result.Event.Phase);
        Assert.Equal("test-0002", result.Event.Id);
    }

    [Fact]
    public void The_phase_is_optional()
    {
        var json = Good.Replace(",\"phase\":1", string.Empty);
        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Phase);
    }

    [Fact]
    public void The_state_change_behind_an_event_is_read_when_present()
    {
        var json = Good.Replace("\"phase\":1}", "\"phase\":1,\"fromState\":\"Drafting\",\"toState\":\"Awaiting approval\"}");
        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Drafting", result.Event!.FromState);
        Assert.Equal("Awaiting approval", result.Event.ToState);
    }

    [Fact]
    public void The_type_of_the_work_item_is_read_when_present_and_absent_otherwise()
    {
        // An event of a change on the board says what kind of work item it is about (finding
        // F26, 12 Nov 2026): the card of a system, or a finding under it.
        var json = Good.Replace("\"phase\":1}", "\"phase\":1,\"workItemType\":\"Finding\"}");

        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("Finding", result.Event!.WorkItemType);
        // An event from before, and an event that is about no change of a work item, names none.
        Assert.Null(GatehouseEventParser.Parse(Good).Event!.WorkItemType);
        Assert.Null(GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1,\"workItemType\":null}")).Event!.WorkItemType);
    }

    [Theory]
    [InlineData("\"workItemType\":7")]
    [InlineData("\"workItemType\":[\"AISystem\"]")]
    [InlineData("\"workItemType\":{\"name\":\"AISystem\"}")]
    public void A_type_of_work_item_that_is_not_a_text_is_refused(string field)
    {
        var result = GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1," + field + "}"));

        Assert.False(result.Ok);
        Assert.Equal("data.workItemType must be a string when it is present.", result.Error);
    }

    [Fact]
    public void A_comment_fingerprint_is_read_when_present_and_absent_otherwise()
    {
        var sha = new string('b', 64);
        var json = Good.Replace("\"phase\":1}", $"\"phase\":1,\"commentSha256\":\"{sha}\",\"commentLength\":42}}");

        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(sha, result.Event!.CommentSha256);
        Assert.Equal(42, result.Event.CommentLength);
        Assert.Null(GatehouseEventParser.Parse(Good).Event!.CommentSha256);
    }

    [Theory]
    [InlineData("\"commentSha256\":7")]
    [InlineData("\"commentLength\":\"42\"")]
    [InlineData("\"commentLength\":4.5")]
    public void A_comment_fingerprint_of_the_wrong_type_is_refused(string field)
    {
        var result = GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1," + field + "}"));

        Assert.False(result.Ok);
        Assert.Contains("comment", result.Error);
    }

    private const string Evaluation =
        "\"evaluation\":{\"promptVersion\":\"assessment-v7\",\"snapshotId\":\"snap-57f7ab55c8efe023\",\"label\":\"batch-12/1\"}";

    [Fact]
    public void An_evaluation_request_is_read_when_present()
    {
        var result = GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1," + Evaluation + "}"));

        Assert.True(result.Ok, result.Error);
        Assert.Equal(
            new EvaluationRequest("assessment-v7", "snap-57f7ab55c8efe023", "batch-12/1"),
            result.Event!.Evaluation);
    }

    [Theory]
    [InlineData("")]
    [InlineData(",\"evaluation\":null")]
    public void An_event_without_an_evaluation_request_is_a_live_event(string field)
    {
        var result = GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1" + field + "}"));

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Evaluation);
    }

    [Theory]
    [InlineData("\"evaluation\":{}")]
    [InlineData("\"evaluation\":\"yes\"")]
    [InlineData("\"evaluation\":{\"promptVersion\":\"assessment-v7\",\"snapshotId\":\"snap-1\"}")]
    [InlineData("\"evaluation\":{\"promptVersion\":\"assessment-v7\",\"snapshotId\":\"\",\"label\":\"a\"}")]
    [InlineData("\"evaluation\":{\"promptVersion\":\"\",\"snapshotId\":\"snap-1\",\"label\":\"a\"}")]
    [InlineData("\"evaluation\":{\"promptVersion\":\"assessment-v7\",\"snapshotId\":\"snap-1\",\"label\":7}")]
    public void An_evaluation_request_with_a_missing_or_empty_part_is_refused(string field)
    {
        // A half named evaluation must never fall back to a live run: that would write on the card.
        var result = GatehouseEventParser.Parse(Good.Replace("\"phase\":1}", "\"phase\":1," + field + "}"));

        Assert.False(result.Ok);
        Assert.Contains("evaluation", result.Error);
    }

    [Fact]
    public void Revision_0_is_accepted_and_means_the_card_as_it_stands()
    {
        var json = Good
            .Replace("workitems/2/revisions/1", "workitems/2/revisions/0")
            .Replace("\"revision\":1", "\"revision\":0");

        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(0, result.Event!.Revision);
    }

    [Fact]
    public void The_state_change_is_optional()
    {
        var result = GatehouseEventParser.Parse(Good);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.FromState);
        Assert.Null(result.Event.ToState);
    }

    [Fact]
    public void A_state_that_is_not_a_string_is_refused()
    {
        var json = Good.Replace("\"phase\":1}", "\"phase\":1,\"toState\":7}");
        var result = GatehouseEventParser.Parse(json);

        Assert.False(result.Ok);
        Assert.Contains("toState", result.Error);
    }

    [Theory]
    [InlineData(EventTypes.WorkItemCreated)]
    [InlineData(EventTypes.StateChanged)]
    public void The_audit_only_types_are_known_events(string type)
    {
        var result = GatehouseEventParser.Parse(Good.Replace("AssessmentRequested", type));

        Assert.True(result.Ok, result.Error);
        Assert.Contains(type, EventTypes.InformationOnly);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    public void Garbage_is_refused_with_a_reason(string body)
    {
        var result = GatehouseEventParser.Parse(body);

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void The_work_item_id_as_text_is_refused_because_it_would_dead_letter()
    {
        var json = Good.Replace("\"workItemId\":2", "\"workItemId\":\"2\"");
        var result = GatehouseEventParser.Parse(json);

        Assert.False(result.Ok);
        Assert.Contains("workItemId", result.Error);
    }

    [Fact]
    public void An_unknown_type_is_refused()
    {
        var result = GatehouseEventParser.Parse(Good.Replace("AssessmentRequested", "Surprise"));

        Assert.False(result.Ok);
        Assert.Contains("Surprise", result.Error);
    }

    [Fact]
    public void A_subject_that_disagrees_with_the_data_is_refused()
    {
        var result = GatehouseEventParser.Parse(Good.Replace("workitems/2/revisions/1", "workitems/9/revisions/1"));

        Assert.False(result.Ok);
        Assert.Contains("does not match", result.Error);
    }

    [Fact]
    public void A_wrong_subject_shape_is_refused()
    {
        var result = GatehouseEventParser.Parse(Good.Replace("workitems/2/revisions/1", "workitems/2"));

        Assert.False(result.Ok);
    }

    [Fact]
    public void A_subject_with_a_line_break_at_its_end_is_refused()
    {
        // The end mark of a pattern also stands before a last line break: the subject is held to its very end.
        var result = GatehouseEventParser.Parse(Good.Replace("workitems/2/revisions/1", "workitems/2/revisions/1\\n"));

        Assert.False(result.Ok);
        Assert.Contains("subject", result.Error);
    }

    [Fact]
    public void A_wrong_spec_version_is_refused()
    {
        var result = GatehouseEventParser.Parse(Good.Replace("\"1.0\"", "\"0.3\""));

        Assert.False(result.Ok);
        Assert.Contains("specversion", result.Error);
    }

    [Fact]
    public void Every_event_type_in_the_architecture_is_known()
    {
        // The eight from the architecture, the two audit only types (5 Nov 2026), the request
        // to delete the records of one system and the note of a read (11 Nov 2026), and the
        // results a system sends through the results door (12 Nov 2026).
        Assert.Equal(13, EventTypes.All.Count);
        Assert.Contains("ReassessmentRequired", EventTypes.All);
        Assert.Subset(EventTypes.All.ToHashSet(), EventTypes.InformationOnly.ToHashSet());
    }

    [Fact]
    public void Who_asked_is_read_when_the_event_carries_it()
    {
        var json = Good.Replace(
            "\"phase\":1",
            "\"phase\":1,\"requested_by\":{\"id\":\"99999999-8888-7777-6666-555555555555\",\"name\":\"R. Reviewer\"}");

        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("99999999-8888-7777-6666-555555555555", result.Event!.RequestedById);
        Assert.Equal("R. Reviewer", result.Event.RequestedByName);
    }

    [Fact]
    public void An_event_without_a_requester_still_parses()
    {
        var result = GatehouseEventParser.Parse(Good);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.RequestedById);
        Assert.Null(result.Event.RequestedByName);
    }

    [Fact]
    public void The_time_attribute_is_read_when_the_event_carries_it()
    {
        var result = GatehouseEventParser.Parse(Good);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(DateTimeOffset.Parse("2026-11-02T22:40:00Z"), result.Event!.Time);
    }

    [Fact]
    public void An_event_without_a_time_still_parses()
    {
        var json = Good.Replace("\"time\":\"2026-11-02T22:40:00Z\",", string.Empty);

        var result = GatehouseEventParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Time);
    }

    [Fact]
    public void An_unreadable_time_is_refused()
    {
        var json = Good.Replace("2026-11-02T22:40:00Z", "yesterday evening");

        var result = GatehouseEventParser.Parse(json);

        Assert.False(result.Ok);
        Assert.Contains("time", result.Error);
    }

    /// <summary>A check of the register: about no single work item, so the id is 0.</summary>
    private const string Check =
        """{"specversion":"1.0","type":"ReassessmentRequired","source":"/gatehouse/intake/reassessments","subject":"workitems/0/revisions/0","id":"check-0001","time":"2026-11-10T22:40:00Z","data":{"workItemId":0,"revision":0,"reassessment":{"snapshotId":"snap-9f210ede3e89db07","mode":"preview","label":"ops-7/1"}}}""";

    [Fact]
    public void A_check_of_the_register_is_read_when_present()
    {
        var result = GatehouseEventParser.Parse(Check);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(new ReassessmentRequest("snap-9f210ede3e89db07", "preview", "ops-7/1"), result.Event!.Reassessment);
        Assert.Equal(0, result.Event.WorkItemId);
        Assert.Null(result.Event.Evaluation);
        Assert.Null(GatehouseEventParser.Parse(Good).Event!.Reassessment);
    }

    [Theory]
    [InlineData("\"reassessment\":{}")]
    [InlineData("\"reassessment\":\"yes\"")]
    [InlineData("\"reassessment\":{\"snapshotId\":\"snap-1\",\"mode\":\"preview\"}")]
    [InlineData("\"reassessment\":{\"snapshotId\":\"\",\"mode\":\"preview\",\"label\":\"a\"}")]
    [InlineData("\"reassessment\":{\"snapshotId\":\"snap-1\",\"mode\":\"apply\",\"label\":\"a\"}")]
    [InlineData("\"reassessment\":{\"snapshotId\":\"snap-1\",\"mode\":\"flag\",\"label\":7}")]
    public void A_check_with_a_missing_or_wrong_part_is_refused(string field)
    {
        var start = Check.IndexOf("\"reassessment\":", StringComparison.Ordinal);
        var result = GatehouseEventParser.Parse(Check[..start] + field + "}}");

        Assert.False(result.Ok);
        Assert.Contains("reassessment", result.Error);
    }

    [Fact]
    public void A_check_on_an_event_of_another_type_is_refused()
    {
        // Otherwise an event could carry a check and still be read as an assessment.
        var result = GatehouseEventParser.Parse(Check.Replace("\"type\":\"ReassessmentRequired\"", "\"type\":\"AssessmentRequested\""));

        Assert.False(result.Ok);
        Assert.Contains("whole register", result.Error);
    }

    [Fact]
    public void A_check_on_an_event_about_one_work_item_is_refused()
    {
        var result = GatehouseEventParser.Parse(
            Check.Replace("workitems/0/revisions/0", "workitems/5/revisions/0").Replace("\"workItemId\":0", "\"workItemId\":5"));

        Assert.False(result.Ok);
        Assert.Contains("whole register", result.Error);
    }

    [Fact]
    public void A_check_cannot_also_be_an_evaluation()
    {
        var json = Check.Replace("\"reassessment\":", Evaluation + ",\"reassessment\":");

        var result = GatehouseEventParser.Parse(json);

        Assert.False(result.Ok);
        Assert.Contains("whole register", result.Error);
    }
}
