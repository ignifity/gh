using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The note of a read (essential outcome 3; 11 Nov 2026): an event that says a run record was
/// read through a door. It is audit only, and it stands on its own type and on no other.
/// </summary>
public class RecordReadTests
{
    private const string Read =
        """{"specversion":"1.0","type":"RecordRead","source":"/gatehouse/intake/reads","subject":"workitems/4/revisions/0","id":"read-0001","time":"2026-11-12T02:00:00Z","data":{"workItemId":4,"revision":0,"requested_by":{"id":null,"name":"read workflow, run 7"},"read":{"runId":"run-0123456789abcdef","door":"ReadRun","evidence":false}}}""";

    private const string ReadPart = "\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":\"ReadRun\",\"evidence\":false}";

    private static string With(string part) => Read.Replace(ReadPart, part);

    [Fact]
    public void The_type_is_known_and_the_hub_never_acts_on_it()
    {
        Assert.Equal("RecordRead", EventTypes.RecordRead);
        Assert.Contains(EventTypes.RecordRead, EventTypes.All);
        Assert.Contains(EventTypes.RecordRead, EventTypes.InformationOnly);
        Assert.DoesNotContain(EventTypes.RecordsDeletionRequested, EventTypes.InformationOnly);
    }

    [Fact]
    public void A_read_is_read_with_the_run_the_door_and_who_says_they_read()
    {
        var result = GatehouseEventParser.Parse(Read);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(new ReadNote("run-0123456789abcdef", "ReadRun", false), result.Event!.Read);
        Assert.Equal(4, result.Event.WorkItemId);
        Assert.Equal("read workflow, run 7", result.Event.RequestedByName);
        Assert.Null(result.Event.Deletion);

        var evidence = GatehouseEventParser.Parse(With(ReadPart.Replace("false", "true").Replace("ReadRun", "ReadLatestAssessment")));
        Assert.Equal(new ReadNote("run-0123456789abcdef", "ReadLatestAssessment", true), evidence.Event!.Read);
    }

    [Fact]
    public void A_read_of_a_record_of_the_register_is_about_work_item_0()
    {
        var result = GatehouseEventParser.Parse(Read.Replace("workitems/4/", "workitems/0/").Replace("\"workItemId\":4", "\"workItemId\":0"));

        Assert.True(result.Ok, result.Error);
        Assert.Equal(0, result.Event!.WorkItemId);
    }

    [Theory]
    [InlineData("\"read\":{}")]
    [InlineData("\"read\":\"yes\"")]
    [InlineData("\"read\":{\"door\":\"ReadRun\",\"evidence\":false}")]
    [InlineData("\"read\":{\"runId\":\"\",\"door\":\"ReadRun\",\"evidence\":false}")]
    [InlineData("\"read\":{\"runId\":\"run-0123456789abcdef\",\"evidence\":false}")]
    [InlineData("\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":7,\"evidence\":false}")]
    [InlineData("\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":\"ReadRun\"}")]
    [InlineData("\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":\"ReadRun\",\"evidence\":\"no\"}")]
    [InlineData("\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":\"ReadRun\",\"evidence\":null}")]
    public void A_note_with_a_missing_or_wrong_part_is_refused(string part)
    {
        var result = GatehouseEventParser.Parse(With(part));

        Assert.False(result.Ok);
        Assert.Contains("data.read", result.Error);
    }

    [Theory]
    [InlineData(EventTypes.AssessmentRequested)]
    [InlineData(EventTypes.StateChanged)]
    [InlineData(EventTypes.RecordsDeletionRequested)]
    public void A_note_of_a_read_on_an_event_of_another_type_is_refused(string type)
    {
        var result = GatehouseEventParser.Parse(Read.Replace("\"type\":\"RecordRead\"", $"\"type\":\"{type}\""));

        Assert.False(result.Ok);
    }

    [Theory]
    [InlineData("\"deletion\":{\"mode\":\"preview\",\"label\":\"a\"},")]
    [InlineData("\"evaluation\":{\"promptVersion\":\"assessment-v11\",\"snapshotId\":\"snap-0dc5fea249299ab9\",\"label\":\"a\"},")]
    public void A_read_asks_for_nothing(string other)
    {
        var result = GatehouseEventParser.Parse(Read.Replace("\"read\":", other + "\"read\":"));

        Assert.False(result.Ok);
    }

    [Fact]
    public void An_event_of_that_type_must_say_what_was_read()
    {
        var result = GatehouseEventParser.Parse(Read.Replace("," + ReadPart, string.Empty));

        Assert.False(result.Ok);
        Assert.Contains("data.read", result.Error);
        Assert.False(GatehouseEventParser.Parse(With("\"read\":null")).Ok);
    }
}
