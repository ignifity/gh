using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

public class IntakeProcessorTests
{
    private readonly FakeDeliveryStore _deliveries = new();
    private readonly FakePublisher _published = new();
    private readonly IntakeProcessor _processor;

    public IntakeProcessorTests()
    {
        _processor = new IntakeProcessor(TriggerRuleSet.Parse(Fixtures.SeededRules), _deliveries, _published);
    }

    [Fact]
    public async Task A_state_change_that_matches_a_rule_publishes_one_event()
    {
        var result = await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        var sent = Assert.Single(_published.Events);
        Assert.Equal("AssessmentRequested", sent.Type);
        Assert.Equal("/azuredevops/cloudagile-inc/Gatehouse", sent.Source);
        Assert.Equal("workitems/3/revisions/2", sent.Subject);
        Assert.Equal(1, sent.Data.Phase);
        Assert.Equal("R. Reviewer", sent.Data.RequestedBy!.Name);
    }

    [Fact]
    public async Task What_the_intake_publishes_is_what_the_hub_accepts()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        var envelope = Assert.Single(_published.Events).ToEnvelopeJson();
        var parsed = GatehouseEventParser.Parse(envelope);

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("AssessmentRequested", parsed.Event!.Type);
        Assert.Equal(3, parsed.Event.WorkItemId);
        Assert.Equal(2, parsed.Event.Revision);
        Assert.Equal(1, parsed.Event.Phase);
    }

    [Fact]
    public async Task The_work_item_id_is_a_json_number_so_the_session_mapping_holds()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        using var envelope = JsonDocument.Parse(Assert.Single(_published.Events).ToEnvelopeJson());
        var workItemId = envelope.RootElement.GetProperty("data").GetProperty("workItemId");

        Assert.Equal(JsonValueKind.Number, workItemId.ValueKind);
    }

    [Fact]
    public async Task A_gate_approval_carries_the_phase_from_the_work_item_field()
    {
        var result = await _processor.ProcessAsync(Fixtures.AISystemApproved, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        var sent = Assert.Single(_published.Events);
        Assert.Equal("GateApproved", sent.Type);
        Assert.Equal(1, sent.Data.Phase);
    }

    [Fact]
    public async Task A_work_item_created_in_a_trigger_state_still_starts_a_run()
    {
        var result = await _processor.ProcessAsync(Fixtures.RequirementCreatedInDrafting, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        Assert.Equal("RequirementRequested", Assert.Single(_published.Events).Type);
    }

    [Fact]
    public async Task A_state_change_with_no_rule_is_published_for_the_audit_only()
    {
        // Drafting to Awaiting approval is the hub's own move; no rule acts on it, but the
        // timeline must hold it, with who moved it and from where to where.
        var json = Fixtures.AISystemEntersDrafting
            .Replace("\"oldValue\": \"New\", \"newValue\": \"Drafting\"", "\"oldValue\": \"Drafting\", \"newValue\": \"Awaiting approval\"");

        var result = await _processor.ProcessAsync(json, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        var sent = Assert.Single(_published.Events);
        Assert.Equal(EventTypes.StateChanged, sent.Type);
        Assert.Equal("Drafting", sent.Data.FromState);
        Assert.Equal("Awaiting approval", sent.Data.ToState);
        Assert.Equal("R. Reviewer", sent.Data.RequestedBy!.Name);
        Assert.Contains("audit only", result.Detail);
        Assert.Single(_deliveries.Seen);
    }

    [Fact]
    public async Task A_work_item_created_in_a_state_no_rule_acts_on_is_published_for_the_audit_only()
    {
        var json = Fixtures.RequirementCreatedInDrafting.Replace("\"System.State\": \"Drafting\"", "\"System.State\": \"New\"");

        var result = await _processor.ProcessAsync(json, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        var sent = Assert.Single(_published.Events);
        Assert.Equal(EventTypes.WorkItemCreated, sent.Type);
        Assert.Null(sent.Data.FromState);
        Assert.Equal("New", sent.Data.ToState);
    }

    [Fact]
    public async Task An_event_of_a_card_says_that_it_is_about_the_card_of_a_system()
    {
        // 12 November: 91 of the 99 events a listener was told of were closes of Finding work
        // items, and an event named its work item by a number alone (finding F26). An event now
        // says the type the board gives the work item.
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        var sent = Assert.Single(_published.Events);
        Assert.Equal(EventTypes.AssessmentRequested, sent.Type);
        Assert.Equal("AISystem", sent.Data.WorkItemType);
        var envelope = sent.ToEnvelopeJson();
        Assert.Contains("\"workItemType\":\"AISystem\"", envelope);
        // And the hub reads it from the event as it is published.
        Assert.Equal("AISystem", GatehouseEventParser.Parse(envelope).Event!.WorkItemType);
    }

    [Fact]
    public async Task The_close_of_a_finding_says_that_it_is_about_a_finding()
    {
        // No rule acts on a Finding work item. Its close is published for the timeline, and a
        // listener that follows systems can now pass over it.
        var json = Fixtures.AISystemEntersDrafting
            .Replace("\"System.WorkItemType\": \"AISystem\"", "\"System.WorkItemType\": \"Finding\"")
            .Replace("\"oldValue\": \"New\", \"newValue\": \"Drafting\"", "\"oldValue\": \"New\", \"newValue\": \"Closed\"");

        var result = await _processor.ProcessAsync(json, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, result.Outcome);
        var sent = Assert.Single(_published.Events);
        Assert.Equal(EventTypes.StateChanged, sent.Type);
        Assert.Equal("Finding", sent.Data.WorkItemType);
        Assert.Equal(("New", "Closed"), (sent.Data.FromState, sent.Data.ToState));
        Assert.Equal("Finding", GatehouseEventParser.Parse(sent.ToEnvelopeJson()).Event!.WorkItemType);
    }

    [Fact]
    public async Task A_work_item_that_was_created_says_its_type_too()
    {
        await _processor.ProcessAsync(Fixtures.RequirementCreatedInDrafting, CancellationToken.None);

        Assert.Equal("Requirement", Assert.Single(_published.Events).Data.WorkItemType);
    }

    [Fact]
    public void An_event_that_is_about_no_change_of_a_work_item_names_no_type()
    {
        // A request for an evaluation run, a check of the register, a deletion, a read and a
        // delivery of results come from a door and not from the board: none names a type, and
        // the name is then absent from the event, not empty.
        var asked = OutboundEvent.ForReassessment(new ReassessmentAsk("snap-0123456789abcdef", "preview", "ops-1/preview", null));

        Assert.Null(asked.Data.WorkItemType);
        Assert.DoesNotContain("workItemType", asked.ToEnvelopeJson());
    }

    [Fact]
    public async Task A_work_event_carries_its_state_change_too()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        var sent = Assert.Single(_published.Events);
        Assert.Equal("New", sent.Data.FromState);
        Assert.Equal("Drafting", sent.Data.ToState);
    }

    [Fact]
    public async Task An_audit_only_event_is_what_the_hub_accepts_with_its_states()
    {
        var json = Fixtures.AISystemEntersDrafting
            .Replace("\"oldValue\": \"New\", \"newValue\": \"Drafting\"", "\"oldValue\": \"Awaiting approval\", \"newValue\": \"New\"");
        await _processor.ProcessAsync(json, CancellationToken.None);

        var parsed = GatehouseEventParser.Parse(Assert.Single(_published.Events).ToEnvelopeJson());

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(EventTypes.StateChanged, parsed.Event!.Type);
        Assert.Equal("Awaiting approval", parsed.Event.FromState);
        Assert.Equal("New", parsed.Event.ToState);
    }

    [Fact]
    public async Task An_update_with_no_state_change_publishes_nothing_and_records_nothing()
    {
        var json = Fixtures.AISystemEntersDrafting
            .Replace("\"System.State\": { \"oldValue\": \"New\", \"newValue\": \"Drafting\" },", string.Empty);

        var result = await _processor.ProcessAsync(json, CancellationToken.None);

        Assert.Equal(IntakeOutcome.NotWork, result.Outcome);
        Assert.Empty(_published.Events);
        Assert.Empty(_deliveries.Seen);
    }

    [Fact]
    public async Task The_same_audit_only_delivery_twice_is_published_once()
    {
        var json = Fixtures.AISystemEntersDrafting
            .Replace("\"oldValue\": \"New\", \"newValue\": \"Drafting\"", "\"oldValue\": \"Drafting\", \"newValue\": \"Awaiting approval\"");
        await _processor.ProcessAsync(json, CancellationToken.None);
        var second = await _processor.ProcessAsync(json, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Duplicate, second.Outcome);
        Assert.Single(_published.Events);
    }

    [Fact]
    public async Task The_second_delivery_of_the_same_id_is_dropped()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);
        var second = await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Duplicate, second.Outcome);
        Assert.Single(_published.Events);
    }

    [Fact]
    public async Task An_unreadable_body_is_refused_with_a_reason()
    {
        var result = await _processor.ProcessAsync("not json", CancellationToken.None);

        Assert.Equal(IntakeOutcome.Refused, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Detail));
        Assert.Empty(_published.Events);
        Assert.Empty(_deliveries.Seen);
    }

    private const string DeliveryId = "b7f4f097-cafe-43a2-8dd0-f762a14029fe";

    /// <summary>The first real delivery, now saying Drafting to Awaiting approval: the same id
    /// with a different meaning (no rule acts on it, so StateChanged instead of AssessmentRequested).</summary>
    private static string SameDeliveryNowAuditOnly() => Fixtures.AISystemEntersDrafting
        .Replace("\"oldValue\": \"New\", \"newValue\": \"Drafting\"", "\"oldValue\": \"Drafting\", \"newValue\": \"Awaiting approval\"");

    [Fact]
    public async Task A_failed_publish_is_not_recorded_so_the_retry_of_azure_devops_publishes()
    {
        _published.FailuresLeft = 1;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None));
        Assert.Empty(_deliveries.Seen);

        var retry = await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        Assert.Equal(IntakeOutcome.Published, retry.Outcome);
        Assert.Equal("AssessmentRequested", Assert.Single(_published.Events).Type);
        Assert.Single(_deliveries.Seen);
    }

    [Fact]
    public async Task The_record_keeps_what_the_delivery_was_published_as()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        var record = Assert.Single(_deliveries.Records.Values);
        Assert.Equal(DeliveryId, record.id);
        Assert.Equal("AssessmentRequested", record.eventType);
        Assert.Equal(3, record.workItemId);
        Assert.Equal(2, record.revision);
        Assert.Equal(DeliveryId, record.publishedId); // the event id is the delivery id
    }

    [Fact]
    public async Task A_known_delivery_id_that_now_means_another_event_is_published_again_under_a_new_id()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);

        var result = await _processor.ProcessAsync(SameDeliveryNowAuditOnly(), CancellationToken.None);

        Assert.Equal(IntakeOutcome.PublishedAgain, result.Outcome);
        Assert.Equal(2, _published.Events.Count);
        var again = _published.Events[1];
        Assert.Equal(EventTypes.StateChanged, again.Type);
        Assert.Equal($"{DeliveryId}:StateChanged:2", again.Id);
        Assert.Contains("seen before as AssessmentRequested revision 2", result.Detail);
        Assert.Equal(again.Id, _deliveries.Records[DeliveryId].publishedId);
        Assert.True(GatehouseEventParser.Parse(again.ToEnvelopeJson()).Ok);
    }

    [Fact]
    public async Task A_retry_of_the_changed_delivery_is_a_repeat()
    {
        await _processor.ProcessAsync(Fixtures.AISystemEntersDrafting, CancellationToken.None);
        await _processor.ProcessAsync(SameDeliveryNowAuditOnly(), CancellationToken.None);

        var retry = await _processor.ProcessAsync(SameDeliveryNowAuditOnly(), CancellationToken.None);

        Assert.Equal(IntakeOutcome.Duplicate, retry.Outcome);
        Assert.Equal(2, _published.Events.Count);
    }

    [Fact]
    public async Task A_record_from_before_the_content_was_kept_still_counts_as_a_repeat()
    {
        _deliveries.Records[DeliveryId] = new DeliveryRecord(DeliveryId, DateTimeOffset.UtcNow);

        var result = await _processor.ProcessAsync(SameDeliveryNowAuditOnly(), CancellationToken.None);

        Assert.Equal(IntakeOutcome.Duplicate, result.Outcome);
        Assert.Empty(_published.Events);
    }

    private sealed class FakeDeliveryStore : IDeliveryStore
    {
        public Dictionary<string, DeliveryRecord> Records { get; } = new();

        public IReadOnlyCollection<string> Seen => Records.Keys;

        public Task<DeliveryRecord?> FindAsync(string deliveryId, CancellationToken cancellationToken) =>
            Task.FromResult(Records.TryGetValue(deliveryId, out var record) ? record : null);

        public Task RecordAsync(DeliveryRecord record, CancellationToken cancellationToken)
        {
            Records[record.id] = record;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePublisher : IEventPublisher
    {
        public List<OutboundEvent> Events { get; } = [];

        /// <summary>How many publishes fail before one goes through, like Event Grid unreachable.</summary>
        public int FailuresLeft { get; set; }

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new InvalidOperationException("Event Grid is unreachable.");
            }

            Events.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }
}
