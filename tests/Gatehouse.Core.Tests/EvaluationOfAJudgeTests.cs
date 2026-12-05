using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// An evaluation run may name the judge it is asked of (13 Nov 2026; essential outcome 3A): a
/// deployment the operator named in the configuration of the hub, for example one that
/// processes in Canada. So a model is graded on the register before it serves a card. The
/// event names the judge and nothing more, and the name is checked before the hub looks a
/// configuration key up with it.
/// </summary>
public class EvaluationOfAJudgeTests
{
    private static string Envelope(string evaluation, int workItemId = 0) =>
        """
        {"specversion":"1.0","type":"AssessmentRequested","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/ID/revisions/0","id":"evaluation-0001","time":"2026-11-13T19:40:00Z",
         "data":{"workItemId":ID,"revision":0,"phase":1,"evaluation":EVALUATION}}
        """.Replace("ID", workItemId.ToString()).Replace("EVALUATION", evaluation);

    private static string OfAnEntry(string judge) =>
        """{"promptVersion":"assessment-v11","snapshotId":"snap-0dc5fea249299ab9","label":"ops-1.1/kettle-watcher/1","entry":"kettle-watcher","judge":JUDGE}"""
            .Replace("JUDGE", judge);

    private static string OfACard(string judge) =>
        """{"promptVersion":"assessment-v11","snapshotId":"snap-0dc5fea249299ab9","label":"ops-1.1/5/1","judge":JUDGE}"""
            .Replace("JUDGE", judge);

    [Fact]
    public void An_evaluation_that_names_a_judge_is_read_with_the_name()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(OfAnEntry("\"canada-east-gpt-4o\"")));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("canada-east-gpt-4o", parsed.Event!.Evaluation!.Judge);
        Assert.Equal("kettle-watcher", parsed.Event.Evaluation.Entry);
    }

    [Fact]
    public void A_card_can_be_evaluated_by_a_named_judge_too()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(OfACard("\"canada-east-gpt-4o\""), workItemId: 5));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal("canada-east-gpt-4o", parsed.Event!.Evaluation!.Judge);
        Assert.Null(parsed.Event.Evaluation.Entry);
    }

    [Fact]
    public void An_evaluation_that_names_no_judge_or_gives_null_is_of_the_serving_judge()
    {
        var without = GatehouseEventParser.Parse(Envelope(
            """{"promptVersion":"assessment-v11","snapshotId":"snap-0dc5fea249299ab9","label":"ops-1.1/5/1"}""", workItemId: 5));
        var withNull = GatehouseEventParser.Parse(Envelope(OfACard("null"), workItemId: 5));

        Assert.True(without.Ok, without.Error);
        Assert.Null(without.Event!.Evaluation!.Judge);
        Assert.True(withNull.Ok, withNull.Error);
        Assert.Null(withNull.Event!.Evaluation!.Judge);
    }

    [Theory]
    [InlineData("\"Canada-East\"")]
    [InlineData("\"canada east\"")]
    [InlineData("\"canada:east\"")]
    [InlineData("\"-canada\"")]
    [InlineData("\"\"")]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("[\"canada-east\"]")]
    [InlineData("true")]
    public void A_judge_that_is_not_a_name_is_never_read_as_an_evaluation_of_the_serving_judge(string judge)
    {
        // Without the judge this would be a good evaluation. A request that tried to name a judge
        // and failed must not turn into a run of another judge: where a prompt is processed is
        // the reason a judge is named.
        var parsed = GatehouseEventParser.Parse(Envelope(OfACard(judge), workItemId: 5));

        Assert.False(parsed.Ok);
        Assert.Contains("data.evaluation.judge must be the name of a judge", parsed.Error);
    }

    [Theory]
    [InlineData("canada-east-gpt-4o", true)]
    [InlineData("a", true)]
    [InlineData("4o", true)]
    [InlineData("canada_east", false)]
    [InlineData("canada:east", false)]
    [InlineData("Canada", false)]
    [InlineData("-canada", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_name_of_a_judge_is_lower_case_letters_digits_and_hyphens(string? name, bool good)
    {
        Assert.Equal(good, EvaluationRequest.IsJudgeName(name));
    }

    [Fact]
    public void The_name_of_a_judge_holds_at_most_32_characters()
    {
        Assert.True(EvaluationRequest.IsJudgeName(new string('k', 32)));
        Assert.False(EvaluationRequest.IsJudgeName(new string('k', 33)));
    }
}
