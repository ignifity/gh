using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// An evaluation run may name a register entry in place of a card (11 Nov 2026): a prompt is
/// tested on systems it has never seen, and those need not stand on the board. The event still
/// carries no content. It names the entry, and it is about no work item, so its work item id is 0.
/// </summary>
public class EvaluationOfAnEntryTests
{
    private static string Envelope(
        string evaluation, int workItemId = 0, string type = "AssessmentRequested") =>
        """
        {"specversion":"1.0","type":"TYPE","source":"/gatehouse/intake/evaluations",
         "subject":"workitems/ID/revisions/0","id":"evaluation-0001","time":"2026-11-11T09:40:00Z",
         "data":{"workItemId":ID,"revision":0,"phase":1,"evaluation":EVALUATION}}
        """.Replace("TYPE", type).Replace("ID", workItemId.ToString()).Replace("EVALUATION", evaluation);

    private static string Evaluation(string entry) =>
        """{"promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"ops-1.1/kettle-watcher/1","entry":ENTRY}"""
            .Replace("ENTRY", entry);

    private const string OfACard =
        """{"promptVersion":"assessment-v10","snapshotId":"snap-9f210ede3e89db07","label":"ops-1.1/5/1"}""";

    [Fact]
    public void An_evaluation_of_an_entry_is_read_with_the_name_of_the_entry()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation("\"kettle-watcher\"")));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(0, parsed.Event!.WorkItemId);
        Assert.Equal("kettle-watcher", parsed.Event.Evaluation!.Entry);
        Assert.Equal("assessment-v10", parsed.Event.Evaluation.PromptVersion);
        Assert.Equal("ops-1.1/kettle-watcher/1", parsed.Event.Evaluation.Label);
    }

    [Fact]
    public void An_evaluation_of_a_card_names_no_entry()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(OfACard, workItemId: 5));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Null(parsed.Event!.Evaluation!.Entry);
    }

    [Fact]
    public void An_entry_given_as_null_is_no_entry()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation("null"), workItemId: 5));

        Assert.True(parsed.Ok, parsed.Error);
        Assert.Null(parsed.Event!.Evaluation!.Entry);
    }

    [Fact]
    public void An_entry_on_an_event_about_a_work_item_is_refused()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation("\"kettle-watcher\""), workItemId: 5));

        Assert.False(parsed.Ok);
        Assert.Contains("work item id 0", parsed.Error);
    }

    [Fact]
    public void An_entry_on_another_kind_of_event_is_refused()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation("\"kettle-watcher\""), type: "RequirementRequested"));

        Assert.False(parsed.Ok);
        Assert.Contains("AssessmentRequested", parsed.Error);
    }

    [Fact]
    public void An_evaluation_about_no_work_item_that_names_no_entry_is_refused()
    {
        var parsed = GatehouseEventParser.Parse(Envelope(OfACard, workItemId: 0));

        Assert.False(parsed.Ok);
        Assert.Contains("must name a register entry", parsed.Error);
    }

    [Theory]
    [InlineData("\"../prompts/assessment-v4\"")]
    [InlineData("\"Kettle-Watcher\"")]
    [InlineData("\"kettle watcher\"")]
    [InlineData("\"-kettle\"")]
    [InlineData("\"kettle.json\"")]
    [InlineData("\"\"")]
    [InlineData("7")]
    [InlineData("{}")]
    public void An_entry_name_that_could_not_be_a_file_of_the_register_is_refused(string entry)
    {
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation(entry)));

        Assert.False(parsed.Ok);
        Assert.Contains("data.evaluation.entry must be the name of a register entry", parsed.Error);
    }

    [Theory]
    [InlineData("7")]
    [InlineData("{}")]
    [InlineData("[\"kettle-watcher\"]")]
    [InlineData("true")]
    public void An_entry_that_is_not_a_text_is_never_read_as_an_evaluation_of_the_card(string entry)
    {
        // Without the entry this would be a good evaluation of card 5. A request that tried to
        // name an entry and failed must not turn into a run of something else.
        var parsed = GatehouseEventParser.Parse(Envelope(Evaluation(entry), workItemId: 5));

        Assert.False(parsed.Ok);
        Assert.Contains("data.evaluation.entry must be the name of a register entry", parsed.Error);
    }

    [Theory]
    [InlineData("kettle-watcher", true)]
    [InlineData("a", true)]
    [InlineData("7-kettles", true)]
    [InlineData("kettle_watcher", false)]
    [InlineData("kettle/watcher", false)]
    [InlineData("Kettle", false)]
    [InlineData("-kettle", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void The_name_of_an_entry_is_lower_case_letters_digits_and_hyphens(string? name, bool good)
    {
        Assert.Equal(good, EvaluationRequest.IsEntryName(name));
    }

    [Fact]
    public void The_name_of_an_entry_holds_at_most_64_characters()
    {
        Assert.True(EvaluationRequest.IsEntryName(new string('k', 64)));
        Assert.False(EvaluationRequest.IsEntryName(new string('k', 65)));
    }

    // ---- The id of the run ----

    private static string Id(string label, string? entry = null, long workItemId = 0) =>
        RunIdentity.ComputeEvaluationRunId(workItemId, 0, 1, "assessment-v10", "snap-9f210ede3e89db07", label, entry);

    [Fact]
    public void The_id_of_a_run_of_a_card_is_what_it_always_was()
    {
        // The value assessment-v9 got for card 12, run 1 of the batch of 11 November: an id
        // written on a record must never move.
        Assert.Equal(
            RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v10", "snap-9f210ede3e89db07", "batch/5/1"),
            RunIdentity.ComputeEvaluationRunId(5, 0, 1, "assessment-v10", "snap-9f210ede3e89db07", "batch/5/1", null));
        Assert.Equal(
            "run-07e0ff7db7da1257",
            RunIdentity.ComputeEvaluationRunId(12, 0, 1, "assessment-v10", "snap-9f210ede3e89db07", "ops-42990906238.1/12/1"));
    }

    [Fact]
    public void Two_entries_asked_with_one_label_are_two_runs()
    {
        Assert.NotEqual(Id("batch/1", "kettle-watcher"), Id("batch/1", "tea-brewer"));
    }

    [Fact]
    public void The_same_entry_asked_twice_with_one_label_is_one_run()
    {
        Assert.Equal(Id("batch/1", "kettle-watcher"), Id("batch/1", "kettle-watcher"));
    }

    [Fact]
    public void A_run_of_an_entry_is_never_the_run_of_no_entry()
    {
        Assert.NotEqual(Id("batch/1", "kettle-watcher"), Id("batch/1"));
    }

    [Fact]
    public void The_entry_cannot_be_read_as_part_of_the_label()
    {
        Assert.NotEqual(Id("batch/1", "a-b"), Id("batch/1a", "-b"));
        Assert.NotEqual(Id("batch", "1"), Id("batch1"));
    }
}
