using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The request to delete the run records of one system (essential outcome 3A; 11 Nov 2026;
/// docs/data-control-design.md, section 7): its event, the id of its record, and the
/// fingerprint that locks a delete to the preview a person read.
/// </summary>
public class RecordsDeletionTests
{
    private const string Fingerprint = "del-0123456789abcdef";

    private const string Preview =
        """{"specversion":"1.0","type":"RecordsDeletionRequested","source":"/gatehouse/intake/deletions","subject":"workitems/14/revisions/0","id":"deletion-0001","time":"2026-11-12T02:00:00Z","data":{"workItemId":14,"revision":0,"requested_by":{"id":null,"name":"deletion workflow, run 7"},"deletion":{"mode":"preview","label":"ops-7-1/preview"}}}""";

    private const string PreviewPart = "\"deletion\":{\"mode\":\"preview\",\"label\":\"ops-7-1/preview\"}";

    private static string With(string part) => Preview.Replace(PreviewPart, part);

    private static readonly string Delete =
        With($"\"deletion\":{{\"mode\":\"delete\",\"label\":\"ops-7-1/delete\",\"expect\":\"{Fingerprint}\"}}");

    private const string Assessment =
        """{"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/test","subject":"workitems/2/revisions/1","id":"test-0002","time":"2026-11-02T22:40:00Z","data":{"workItemId":2,"revision":1,"phase":1}}""";

    [Fact]
    public void The_event_type_is_known_and_is_one_the_hub_acts_on()
    {
        Assert.Equal("RecordsDeletionRequested", EventTypes.RecordsDeletionRequested);
        Assert.Contains(EventTypes.RecordsDeletionRequested, EventTypes.All);
        Assert.DoesNotContain(EventTypes.RecordsDeletionRequested, EventTypes.InformationOnly);
    }

    [Fact]
    public void A_preview_is_read()
    {
        var result = GatehouseEventParser.Parse(Preview);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(new DeletionRequest("preview", "ops-7-1/preview"), result.Event!.Deletion);
        Assert.Equal(14, result.Event.WorkItemId);
        Assert.Equal("deletion workflow, run 7", result.Event.RequestedByName);
        Assert.Null(result.Event.Evaluation);
        Assert.Null(result.Event.Reassessment);
    }

    [Fact]
    public void A_delete_is_read_with_the_fingerprint_it_expects()
    {
        var result = GatehouseEventParser.Parse(Delete);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(new DeletionRequest("delete", "ops-7-1/delete", Fingerprint), result.Event!.Deletion);
    }

    [Fact]
    public void A_preview_may_say_that_it_expects_nothing()
    {
        var result = GatehouseEventParser.Parse(With("\"deletion\":{\"mode\":\"preview\",\"label\":\"a\",\"expect\":null}"));

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Deletion!.Expect);
    }

    [Theory]
    [InlineData("\"deletion\":{}")]
    [InlineData("\"deletion\":\"yes\"")]
    [InlineData("\"deletion\":[\"delete\"]")]
    [InlineData("\"deletion\":{\"label\":\"a\"}")]
    [InlineData("\"deletion\":{\"mode\":\"preview\"}")]
    [InlineData("\"deletion\":{\"mode\":\"purge\",\"label\":\"a\"}")]
    [InlineData("\"deletion\":{\"mode\":\"Delete\",\"label\":\"a\",\"expect\":\"del-0123456789abcdef\"}")]
    [InlineData("\"deletion\":{\"mode\":\"preview\",\"label\":7}")]
    [InlineData("\"deletion\":{\"mode\":\"preview\",\"label\":\"\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":null}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":7}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":\"\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":\"del-123\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":\"del-0123456789ABCDEF\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":\"del-0123456789abcdef\\n\"}")]
    [InlineData("\"deletion\":{\"mode\":\"delete\",\"label\":\"a\",\"expect\":\"run-0123456789abcdef\"}")]
    [InlineData("\"deletion\":{\"mode\":\"preview\",\"label\":\"a\",\"expect\":\"del-0123456789abcdef\"}")]
    public void A_request_with_a_missing_or_wrong_part_is_refused(string part)
    {
        var result = GatehouseEventParser.Parse(With(part));

        Assert.False(result.Ok);
        Assert.Contains("data.deletion", result.Error);
    }

    [Theory]
    [InlineData(EventTypes.AssessmentRequested)]
    [InlineData(EventTypes.ReassessmentRequired)]
    [InlineData(EventTypes.GateApproved)]
    [InlineData(EventTypes.StateChanged)]
    public void A_deletion_on_an_event_of_another_type_is_refused(string type)
    {
        // Otherwise an event could carry a deletion and still be read as an assessment or a decision.
        var result = GatehouseEventParser.Parse(Delete.Replace("\"type\":\"RecordsDeletionRequested\"", $"\"type\":\"{type}\""));

        Assert.False(result.Ok);
        Assert.Contains("RecordsDeletionRequested", result.Error);
    }

    [Fact]
    public void A_deletion_about_the_register_is_refused()
    {
        // Work item id 0 holds the records of the checks and of the deletions themselves.
        var result = GatehouseEventParser.Parse(
            Delete.Replace("workitems/14/revisions/0", "workitems/0/revisions/0").Replace("\"workItemId\":14", "\"workItemId\":0"));

        Assert.False(result.Ok);
        Assert.Contains("above 0", result.Error);
    }

    [Theory]
    [InlineData("\"evaluation\":{\"promptVersion\":\"assessment-v11\",\"snapshotId\":\"snap-0dc5fea249299ab9\",\"label\":\"a\"},")]
    [InlineData("\"reassessment\":{\"snapshotId\":\"snap-0dc5fea249299ab9\",\"mode\":\"preview\",\"label\":\"a\"},")]
    public void A_deletion_beside_another_request_is_refused(string other)
    {
        var result = GatehouseEventParser.Parse(Delete.Replace("\"deletion\":", other + "\"deletion\":"));

        Assert.False(result.Ok);
    }

    [Fact]
    public void An_event_of_that_type_must_say_what_it_asks()
    {
        var result = GatehouseEventParser.Parse(Preview.Replace("," + PreviewPart, string.Empty));

        Assert.False(result.Ok);
        Assert.Contains("data.deletion", result.Error);

        var empty = GatehouseEventParser.Parse(With("\"deletion\":null"));
        Assert.False(empty.Ok);
        Assert.Contains("data.deletion", empty.Error);
    }

    [Fact]
    public void An_event_of_another_kind_carries_no_deletion()
    {
        var result = GatehouseEventParser.Parse(Assessment);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Event!.Deletion);
    }

    [Fact]
    public void The_id_of_the_record_is_made_of_the_system_the_mode_and_the_label()
    {
        var id = RunIdentity.ComputeDeletionRunId(14, "preview", "ops-7-1/preview");

        Assert.Matches(@"\Arun-[0-9a-f]{16}\z", id);
        Assert.Equal(id, RunIdentity.ComputeDeletionRunId(14, "preview", "ops-7-1/preview"));
        Assert.NotEqual(id, RunIdentity.ComputeDeletionRunId(15, "preview", "ops-7-1/preview"));
        Assert.NotEqual(id, RunIdentity.ComputeDeletionRunId(14, "delete", "ops-7-1/preview"));
        Assert.NotEqual(id, RunIdentity.ComputeDeletionRunId(14, "preview", "ops-7-1/other"));

        // The parts are joined with their lengths, so a label is never read as part of a mode.
        Assert.NotEqual(
            RunIdentity.ComputeDeletionRunId(14, "preview|a", "b"),
            RunIdentity.ComputeDeletionRunId(14, "preview", "a|b"));

        // It is never the id of a check of the register that was asked with the same words.
        Assert.NotEqual(id, RunIdentity.ComputeReassessmentRunId("14", "preview", "ops-7-1/preview"));
    }

    [Theory]
    [InlineData(null, "a")]
    [InlineData("", "a")]
    [InlineData(" ", "a")]
    [InlineData("preview", null)]
    [InlineData("preview", "")]
    public void The_id_needs_a_mode_and_a_label(string? mode, string? label) =>
        Assert.ThrowsAny<ArgumentException>(() => RunIdentity.ComputeDeletionRunId(14, mode!, label!));

    private static readonly DateTimeOffset Noon = new(2026, 11, 11, 12, 0, 0, TimeSpan.Zero);

    private static (string Id, string State, DateTimeOffset UpdatedAt) Record(string id, string state = "Approved", long ticks = 0) =>
        (id, state, Noon.AddTicks(ticks));

    [Fact]
    public void The_fingerprint_names_the_records_whatever_their_order()
    {
        var one = RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b", "Rejected")]);

        Assert.Matches(@"\Adel-[0-9a-f]{16}\z", one);
        Assert.Equal(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-b", "Rejected"), Record("run-a")]));
    }

    [Fact]
    public void The_fingerprint_changes_with_everything_it_names()
    {
        var one = RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b")]);

        // Another system, a record more, a record fewer, another record.
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(15, [Record("run-a"), Record("run-b")]));
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b"), Record("run-c")]));
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a")]));
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-c")]));

        // A record that changed since: its state, or the moment it was last written, by one tick.
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b", "Rejected")]));
        Assert.NotEqual(one, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b", ticks: 1)]));
    }

    [Fact]
    public void The_fingerprint_does_not_take_one_part_for_another()
    {
        // An id that ends like a state, and a state that begins like the end of an id.
        Assert.NotEqual(
            RunIdentity.ComputeDeletionFingerprint(14, [("run-a|Approved", "x", Noon)]),
            RunIdentity.ComputeDeletionFingerprint(14, [("run-a", "Approved|x", Noon)]));

        // Two records are never one record with a long id.
        Assert.NotEqual(
            RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-b")]),
            RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a\nrun-b")]));
    }

    [Fact]
    public void The_same_moment_written_with_another_offset_is_the_same_moment()
    {
        var utc = RunIdentity.ComputeDeletionFingerprint(14, [("run-a", "Approved", Noon)]);
        var ottawa = RunIdentity.ComputeDeletionFingerprint(14, [("run-a", "Approved", Noon.ToOffset(TimeSpan.FromHours(-5)))]);

        Assert.Equal(utc, ottawa);
    }

    [Fact]
    public void A_system_without_a_record_has_a_fingerprint_of_its_own()
    {
        var none = RunIdentity.ComputeDeletionFingerprint(14, []);

        Assert.Matches(@"\Adel-[0-9a-f]{16}\z", none);
        Assert.NotEqual(none, RunIdentity.ComputeDeletionFingerprint(15, []));
        Assert.NotEqual(none, RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a")]));
    }

    [Fact]
    public void The_same_record_named_twice_is_refused()
    {
        // The store gives each record once. Twice means the list is not what the store holds.
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeDeletionFingerprint(14, [Record("run-a"), Record("run-a")]));
    }

    [Theory]
    [InlineData("del-0123456789abcdef", true)]
    [InlineData("del-ffffffffffffffff", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("del-", false)]
    [InlineData("del-0123456789abcde", false)]
    [InlineData("del-0123456789abcdef0", false)]
    [InlineData("del-0123456789ABCDEF", false)]
    [InlineData("del-0123456789abcdeg", false)]
    [InlineData("del-0123456789abcdef\n", false)]
    [InlineData(" del-0123456789abcdef", false)]
    [InlineData("run-0123456789abcdef", false)]
    public void A_fingerprint_is_del_and_sixteen_hexadecimal_signs(string? text, bool expected) =>
        Assert.Equal(expected, RunIdentity.IsDeletionFingerprint(text));

    [Fact]
    public void The_two_modes_are_preview_and_delete()
    {
        Assert.Equal("preview", DeletionModes.Preview);
        Assert.Equal("delete", DeletionModes.Delete);
        Assert.Equal(2, DeletionModes.All.Count);
        Assert.Contains(DeletionModes.Preview, DeletionModes.All);
        Assert.Contains(DeletionModes.Delete, DeletionModes.All);
    }
}
