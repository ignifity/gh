using System.Text.Json;
using Gatehouse.Core;

namespace Gatehouse.Intake;

/// <summary>
/// One trigger rule: a work item of this type entering this state means this event.
/// FromState is optional and narrows the rule to one transition. Phase is optional;
/// when it is absent the event carries the phase read from the work item's own field.
/// </summary>
public sealed record TriggerRule(
    string WorkItemType,
    string ToState,
    string? FromState,
    string EventType,
    int? Phase);

/// <summary>
/// The rules live in App Configuration under Gatehouse:Trigger:Rules as one JSON array,
/// seeded by infra/05-appconfig.bicep. There are no defaults: a missing or bad value
/// stops the Function at startup with a message that names the fix.
/// </summary>
public sealed class TriggerRuleSet
{
    public const string ConfigurationKey = "Gatehouse:Trigger:Rules";

    private readonly IReadOnlyList<TriggerRule> _rules;

    private TriggerRuleSet(IReadOnlyList<TriggerRule> rules) => _rules = rules;

    public IReadOnlyList<TriggerRule> Rules => _rules;

    public static TriggerRuleSet Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidOperationException(
                $"Missing {ConfigurationKey}. Seed it with infra/05-appconfig.bicep.");
        }

        List<RuleShape>? shapes;
        try
        {
            shapes = JsonSerializer.Deserialize<List<RuleShape>>(json, Options);
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                $"{ConfigurationKey} is not a JSON array of rules: {exception.Message}", exception);
        }

        if (shapes is null || shapes.Count == 0)
        {
            throw new InvalidOperationException(
                $"{ConfigurationKey} holds no rules. Seed it with infra/05-appconfig.bicep.");
        }

        var rules = new List<TriggerRule>(shapes.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var shape in shapes)
        {
            if (string.IsNullOrWhiteSpace(shape.WorkItemType)
                || string.IsNullOrWhiteSpace(shape.ToState)
                || string.IsNullOrWhiteSpace(shape.EventType))
            {
                throw new InvalidOperationException(
                    $"Every rule in {ConfigurationKey} needs workItemType, toState and eventType.");
            }

            if (!EventTypes.All.Contains(shape.EventType))
            {
                throw new InvalidOperationException(
                    $"The event type \"{shape.EventType}\" in {ConfigurationKey} is not one Gatehouse publishes.");
            }

            var key = $"{shape.WorkItemType}|{shape.FromState}|{shape.ToState}";
            if (!seen.Add(key))
            {
                throw new InvalidOperationException(
                    $"{ConfigurationKey} holds two rules for {shape.WorkItemType} entering {shape.ToState}.");
            }

            rules.Add(new TriggerRule(shape.WorkItemType, shape.ToState, shape.FromState, shape.EventType, shape.Phase));
        }

        return new TriggerRuleSet(rules);
    }

    /// <summary>The first rule that matches the type and the state change, or null for no work.</summary>
    public TriggerRule? Match(string workItemType, string? newState, string? oldState)
    {
        if (newState is null)
        {
            return null;
        }

        foreach (var rule in _rules)
        {
            if (!rule.WorkItemType.Equals(workItemType, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!rule.ToState.Equals(newState, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (rule.FromState is not null
                && !rule.FromState.Equals(oldState, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            return rule;
        }

        return null;
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private sealed record RuleShape(
        string? WorkItemType,
        string? ToState,
        string? FromState,
        string? EventType,
        int? Phase);
}
