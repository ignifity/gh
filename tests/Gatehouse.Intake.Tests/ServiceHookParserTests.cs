using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

public class ServiceHookParserTests
{
    [Fact]
    public void An_AISystem_entering_Drafting_is_read_with_type_state_and_requester()
    {
        var result = ServiceHookParser.Parse(Fixtures.AISystemEntersDrafting);

        Assert.True(result.Ok, result.Error);
        var n = result.Notification!;
        Assert.Equal("b7f4f097-cafe-43a2-8dd0-f762a14029fe", n.DeliveryId);
        Assert.Equal(3, n.WorkItemId);
        Assert.Equal(2, n.Revision);
        Assert.Equal("AISystem", n.WorkItemType);
        Assert.Equal("Drafting", n.NewState);
        Assert.Equal("New", n.OldState);
        Assert.Equal("99999999-8888-7777-6666-555555555555", n.RequestedById);
        Assert.Equal("R. Reviewer", n.RequestedByName);
        Assert.Equal("cloudagile-inc", n.Organization);
        Assert.Equal("Gatehouse", n.Project);
    }

    [Fact]
    public void The_sample_quirk_workItemId_zero_falls_back_to_the_revision_id()
    {
        var json = Fixtures.AISystemEntersDrafting.Replace("\"workItemId\": 3,", "\"workItemId\": 0,");

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(3, result.Notification!.WorkItemId);
    }

    [Fact]
    public void An_update_without_a_state_change_has_a_null_new_state()
    {
        var json = Fixtures.AISystemEntersDrafting.Replace(
            "\"System.State\": { \"oldValue\": \"New\", \"newValue\": \"Drafting\" },",
            string.Empty);

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Null(result.Notification!.NewState);
    }

    [Fact]
    public void The_phase_is_read_from_the_work_item_field()
    {
        var result = ServiceHookParser.Parse(Fixtures.AISystemApproved);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(1, result.Notification!.Phase);
        Assert.Equal("Approved", result.Notification.NewState);
        Assert.Equal("Awaiting approval", result.Notification.OldState);
    }

    [Fact]
    public void The_phase_field_as_text_is_still_read()
    {
        var json = Fixtures.AISystemApproved.Replace("\"Custom.GatehousePhase\": 1,", "\"Custom.GatehousePhase\": \"1\",");

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(1, result.Notification!.Phase);
    }

    [Fact]
    public void A_created_work_item_reads_the_flat_fields()
    {
        var result = ServiceHookParser.Parse(Fixtures.RequirementCreatedInDrafting);

        Assert.True(result.Ok, result.Error);
        var n = result.Notification!;
        Assert.Equal("workitem.created", n.EventType);
        Assert.Equal(9, n.WorkItemId);
        Assert.Equal(1, n.Revision);
        Assert.Equal("Requirement", n.WorkItemType);
        Assert.Equal("Drafting", n.NewState);
        Assert.Null(n.OldState);
        Assert.Equal("R. Reviewer", n.RequestedByName);
    }

    [Theory]
    [InlineData("R. Reviewer <reviewer@cloudagile.example>", "R. Reviewer")]
    [InlineData("gatehouseid <00000000-1111-2222-3333-444444444444>", "gatehouseid")]
    [InlineData("  Q. Operator  ", "Q. Operator")]
    [InlineData("guest.reviewer@example.org", "guest.reviewer@example.org")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void One_person_has_one_display_name_on_the_timeline(string? raw, string? expected)
    {
        // The live walk of 6 Nov: "Name <email>" on a creation, "Name" on an update, and the
        // managed identity as "gatehouseid <guid>". A guest whose display name is an email keeps
        // it, because the audit must still say who acted.
        Assert.Equal(expected, ServiceHookParser.DisplayName(raw));
    }

    [Fact]
    public void A_creator_given_as_name_and_email_is_stored_by_name()
    {
        var json = Fixtures.RequirementCreatedInDrafting.Replace(
            "\"System.CreatedBy\": \"R. Reviewer\"",
            "\"System.CreatedBy\": \"R. Reviewer <reviewer@cloudagile.example>\"");

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("R. Reviewer", result.Notification!.RequestedByName);
        Assert.Null(result.Notification.RequestedById);
    }

    [Fact]
    public void A_creator_given_as_an_identity_object_keeps_the_id_too()
    {
        var json = Fixtures.RequirementCreatedInDrafting.Replace(
            "\"System.CreatedBy\": \"R. Reviewer\"",
            """
            "System.CreatedBy": { "id": "99999999-8888-7777-6666-555555555555", "displayName": "R. Reviewer", "uniqueName": "reviewer@cloudagile.example" }
            """);

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("99999999-8888-7777-6666-555555555555", result.Notification!.RequestedById);
        Assert.Equal("R. Reviewer", result.Notification.RequestedByName);
    }

    private const string ReviewerComment = "<div>Please add how long the notices are kept, then send it again.</div>";

    private static string WithComment(string fixture, string state) => fixture.Replace(
        state,
        state + ",\n              \"System.History\": { \"newValue\": \"" + ReviewerComment + "\" }");

    [Fact]
    public void A_comment_saved_with_the_move_travels_as_a_fingerprint_never_as_text()
    {
        var json = WithComment(Fixtures.AISystemEntersDrafting, "\"System.State\": { \"oldValue\": \"New\", \"newValue\": \"Drafting\" }");

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        var (sha, length) = ServiceHookParser.CommentFingerprint(ReviewerComment);
        Assert.Equal(sha, result.Notification!.CommentSha256);
        Assert.Equal(ReviewerComment.Length, result.Notification.CommentLength);
        Assert.Equal(length, result.Notification.CommentLength);

        var rule = new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1);
        var envelope = OutboundEvent.From(result.Notification, rule).ToEnvelopeJson();
        Assert.Contains($"\"commentSha256\":\"{sha}\"", envelope);
        Assert.DoesNotContain("notices are kept", envelope);
    }

    [Fact]
    public void A_move_without_a_comment_carries_no_comment_fields()
    {
        var result = ServiceHookParser.Parse(Fixtures.AISystemEntersDrafting);

        Assert.Null(result.Notification!.CommentSha256);
        Assert.Null(result.Notification.CommentLength);
        var rule = new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1);
        Assert.DoesNotContain("comment", OutboundEvent.From(result.Notification, rule).ToEnvelopeJson());
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("   ", null, null)]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", 3)]
    public void The_fingerprint_is_the_SHA_256_of_the_stored_text(string? stored, string? sha, int? length)
    {
        Assert.Equal((sha, length), ServiceHookParser.CommentFingerprint(stored));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"eventType":"workitem.updated"}""")]
    public void Garbage_is_refused_with_a_reason(string body)
    {
        var result = ServiceHookParser.Parse(body);

        Assert.False(result.Ok);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }

    [Fact]
    public void An_event_type_outside_the_subscription_is_refused()
    {
        var json = Fixtures.AISystemEntersDrafting.Replace("workitem.updated", "workitem.deleted");

        var result = ServiceHookParser.Parse(json);

        Assert.False(result.Ok);
        Assert.Contains("workitem.deleted", result.Error);
    }

    [Fact]
    public void An_old_style_collection_url_still_names_the_organization()
    {
        var json = Fixtures.AISystemEntersDrafting.Replace(
            "https://dev.azure.com/cloudagile-inc/",
            "https://cloudagile-inc.visualstudio.com/");

        var result = ServiceHookParser.Parse(json);

        Assert.True(result.Ok, result.Error);
        Assert.Equal("cloudagile-inc", result.Notification!.Organization);
    }
}
