using Xunit;

namespace Gatehouse.Intake.Tests;

public class TriggerRuleSetTests
{
    [Fact]
    public void The_seeded_rules_parse_and_cover_both_objects()
    {
        var rules = TriggerRuleSet.Parse(Fixtures.SeededRules);

        Assert.Equal(6, rules.Rules.Count);
        Assert.Equal("AssessmentRequested", rules.Match("AISystem", "Drafting", "New")!.EventType);
        Assert.Equal("RequirementRequested", rules.Match("Requirement", "Drafting", "New")!.EventType);
    }

    [Fact]
    public void The_rules_seeded_in_the_bicep_file_are_the_rules_the_tests_prove()
    {
        var bicep = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "05-appconfig.bicep"));
        var normalized = System.Text.RegularExpressions.Regex.Replace(Fixtures.SeededRules, @"\s", string.Empty);

        Assert.Contains(normalized, System.Text.RegularExpressions.Regex.Replace(bicep, @"\s", string.Empty));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_value_stops_startup_naming_the_fix(string? json)
    {
        var exception = Assert.Throws<InvalidOperationException>(() => TriggerRuleSet.Parse(json));

        Assert.Contains("05-appconfig.bicep", exception.Message);
    }

    [Fact]
    public void An_event_type_gatehouse_does_not_publish_is_refused()
    {
        var json = """[{ "workItemType": "AISystem", "toState": "Drafting", "eventType": "SomethingElse" }]""";

        var exception = Assert.Throws<InvalidOperationException>(() => TriggerRuleSet.Parse(json));

        Assert.Contains("SomethingElse", exception.Message);
    }

    [Fact]
    public void Two_rules_for_the_same_transition_are_refused()
    {
        var json = """
            [
              { "workItemType": "AISystem", "toState": "Drafting", "eventType": "AssessmentRequested" },
              { "workItemType": "aisystem", "toState": "drafting", "eventType": "RequirementRequested" }
            ]
            """;

        Assert.Throws<InvalidOperationException>(() => TriggerRuleSet.Parse(json));
    }

    [Fact]
    public void A_from_state_narrows_the_rule_to_one_transition()
    {
        var json = """[{ "workItemType": "AISystem", "toState": "Approved", "fromState": "Awaiting approval", "eventType": "GateApproved" }]""";
        var rules = TriggerRuleSet.Parse(json);

        Assert.NotNull(rules.Match("AISystem", "Approved", "Awaiting approval"));
        Assert.Null(rules.Match("AISystem", "Approved", "New"));
    }

    [Fact]
    public void No_state_change_matches_nothing()
    {
        var rules = TriggerRuleSet.Parse(Fixtures.SeededRules);

        Assert.Null(rules.Match("AISystem", null, null));
        Assert.Null(rules.Match("Task", "Drafting", "New"));
        Assert.Null(rules.Match("AISystem", "New", null));
    }
}
