using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The answer by part (assessment-v12 on; finding F28). The judge lists the parts of a
/// requirement with the registration's own words for each, and the application works out the
/// result. These tests hold the contract, the rule, and what counts as the registration's own
/// words.
/// </summary>
public class FindingByPartTests
{
    private const string Registration =
        "Tamarack Shelf Sorter\nQ. Operator\n" +
        "Sorts returned books onto shelving carts and recommends approve or refer for odd sizes.\n" +
        "Level I\nAI Strategy\n" +
        "A notice on the returns desk says an automated tool sorts the books. Error rates are sampled quarterly. " +
        "No one outside the team has reviewed the tool. The sign reads \"sorted by a machine\" in both languages. " +
        "The library's own staff wrote the rules.";

    private const string Requirement =
        "6.2.6 For systems under a proprietary licence, the department keeps the right to test the system.";

    private static string Answer(
        string parts, bool conditionFails = false, string conditionQuotes = "[]", string confidence = "medium", string explanation = "Read part by part.") =>
        $$"""{"conditionQuotes":{{conditionQuotes}},"conditionFails":{{(conditionFails ? "true" : "false")}},"parts":{{parts}},"explanation":{{JsonSerializer.Serialize(explanation)}},"confidence":"{{confidence}}"}""";

    private static string Part(string name, string state, params string[] quotes) =>
        $$"""{"part":{{JsonSerializer.Serialize(name)}},"quotes":{{JsonSerializer.Serialize(quotes)}},"state":"{{state}}"}""";

    private static string Parts(params string[] parts) => "[" + string.Join(",", parts) + "]";

    private static ByPartRead Read(string json) => FindingByPart.Read(json, Registration, Requirement);

    // ---- The contract ----

    [Fact]
    public void The_schema_is_valid_json_with_every_field_required_and_nothing_extra_allowed_at_both_levels()
    {
        using var schema = JsonDocument.Parse(FindingByPartSchema.Json);
        var root = schema.RootElement;

        Assert.Equal("object", root.GetProperty("type").GetString());
        Assert.False(root.GetProperty("additionalProperties").GetBoolean());
        var properties = root.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray();
        var required = root.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToArray();
        Assert.Equal(properties, required);

        var part = root.GetProperty("properties").GetProperty("parts").GetProperty("items");
        Assert.Equal("object", part.GetProperty("type").GetString());
        Assert.False(part.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(
            part.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray(),
            part.GetProperty("required").EnumerateArray().Select(e => e.GetString()).ToArray());
    }

    [Fact]
    public void The_answer_is_written_with_the_quotes_before_each_state_and_the_reason_and_the_confidence_last()
    {
        // A strict answer is written in the order of its schema.
        using var schema = JsonDocument.Parse(FindingByPartSchema.Json);
        var root = schema.RootElement.GetProperty("properties");

        Assert.Equal(
            ["conditionQuotes", "conditionFails", "parts", "explanation", "confidence"],
            root.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal(
            ["part", "quotes", "state"],
            root.GetProperty("parts").GetProperty("items").GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray());
    }

    [Fact]
    public void The_schema_names_no_result_and_its_words_are_the_three_states_and_the_three_confidence_levels()
    {
        using var schema = JsonDocument.Parse(FindingByPartSchema.Json);
        var root = schema.RootElement.GetProperty("properties");

        Assert.False(root.TryGetProperty("result", out _));
        Assert.Equal(
            PartStates.All,
            root.GetProperty("parts").GetProperty("items").GetProperty("properties").GetProperty("state").GetProperty("enum")
                .EnumerateArray().Select(e => e.GetString()).ToArray());
        Assert.Equal(
            ConfidenceLevels.All,
            root.GetProperty("confidence").GetProperty("enum").EnumerateArray().Select(e => e.GetString()).ToArray());
        foreach (var result in FindingResults.All)
        {
            Assert.DoesNotContain($"\"{result}\"", FindingByPartSchema.Json);
        }
    }

    [Fact]
    public void The_schema_uses_no_keyword_the_strict_form_refuses()
    {
        // Microsoft Learn, structured outputs, read 12 Nov 2026: these keywords are not supported.
        foreach (var keyword in new[] { "minItems", "maxItems", "uniqueItems", "minLength", "maxLength", "pattern", "format", "minimum", "maximum" })
        {
            Assert.DoesNotContain($"\"{keyword}\"", FindingByPartSchema.Json);
        }
    }

    // ---- The rule ----

    [Theory]
    [InlineData(true, 0, 0, 0, 0, FindingResults.NotApplicable)]
    [InlineData(true, 2, 1, 1, 1, FindingResults.NotApplicable)]
    [InlineData(false, 0, 0, 0, 0, FindingResults.UnableToDetermine)]
    [InlineData(false, 0, 0, 0, 3, FindingResults.UnableToDetermine)]
    [InlineData(false, 0, 0, 1, 0, FindingResults.NotMet)]
    [InlineData(false, 0, 0, 1, 4, FindingResults.NotMet)]
    [InlineData(false, 1, 0, 0, 0, FindingResults.Met)]
    [InlineData(false, 3, 0, 0, 0, FindingResults.Met)]
    [InlineData(false, 1, 0, 0, 1, FindingResults.PartiallyMet)]
    [InlineData(false, 1, 0, 1, 0, FindingResults.PartiallyMet)]
    [InlineData(false, 2, 0, 1, 5, FindingResults.PartiallyMet)]
    [InlineData(false, 0, 1, 0, 0, FindingResults.PartiallyMet)] // one part, partly done: never met and never unable to determine
    [InlineData(false, 0, 2, 0, 3, FindingResults.PartiallyMet)]
    [InlineData(false, 0, 1, 1, 0, FindingResults.PartiallyMet)] // something is shown, so a stated gap beside it is not not met
    [InlineData(false, 3, 1, 0, 0, FindingResults.PartiallyMet)] // every other part done does not make it met
    public void The_result_follows_from_the_number_of_parts_in_each_state(
        bool conditionFails, int done, int partlyDone, int notDone, int nothing, string expected)
    {
        Assert.Equal(expected, FindingByPart.ResultOf(conditionFails, done, partlyDone, notDone, nothing));
    }

    [Fact]
    public void Every_combination_gives_one_of_the_five_results()
    {
        foreach (var conditionFails in new[] { true, false })
        {
            for (var done = 0; done < 3; done++)
            {
                for (var partly = 0; partly < 3; partly++)
                {
                    for (var notDone = 0; notDone < 3; notDone++)
                    {
                        for (var nothing = 0; nothing < 3; nothing++)
                        {
                            var result = FindingByPart.ResultOf(conditionFails, done, partly, notDone, nothing);
                            Assert.Contains(result, FindingResults.All);

                            // Met is given only when every part is done, whatever else is counted.
                            Assert.Equal(!conditionFails && done > 0 && partly + notDone + nothing == 0, result == FindingResults.Met);
                        }
                    }
                }
            }
        }
    }

    [Fact]
    public void A_count_below_zero_is_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingByPart.ResultOf(false, -1, 0, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingByPart.ResultOf(false, 0, -1, 0, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingByPart.ResultOf(false, 0, 0, -1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => FindingByPart.ResultOf(false, 0, 0, 0, -1));
    }

    // ---- Reading an answer ----

    [Fact]
    public void Every_part_done_with_the_registration_s_own_words_is_met()
    {
        var read = Read(Answer(Parts(
            Part("A notice is given", PartStates.Done, "A notice on the returns desk says an automated tool sorts the books."),
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."))));

        Assert.True(read.Ok);
        Assert.Equal(FindingResults.Met, read.Finding!.Result);
        Assert.Equal(
            "Shown as done: \"A notice on the returns desk says an automated tool sorts the books.\" \"Error rates are sampled quarterly.\"",
            read.Finding.Evidence);
        Assert.Equal(0, read.LeftOut);
    }

    [Fact]
    public void A_part_done_and_a_part_with_nothing_said_is_partially_met_and_the_explanation_names_both()
    {
        var read = Read(Answer(Parts(
            Part("A notice is given", PartStates.Done, "A notice on the returns desk says an automated tool sorts the books."),
            Part("The notice is in plain language.", PartStates.NothingSaid))));

        Assert.Equal(FindingResults.PartiallyMet, read.Finding!.Result);
        Assert.Equal(
            "Read part by part. Parts of the requirement, as the assessment listed them. Done: A notice is given. Nothing said: The notice is in plain language.",
            read.Finding.Explanation);
    }

    [Fact]
    public void A_part_done_and_a_part_not_done_is_partially_met_and_the_evidence_keeps_the_two_lists_apart()
    {
        var read = Read(Answer(Parts(
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."),
            Part("Someone outside reviews it", PartStates.NotDone, "No one outside the team has reviewed the tool."))));

        Assert.Equal(FindingResults.PartiallyMet, read.Finding!.Result);
        Assert.Equal(
            "Shown as done: \"Error rates are sampled quarterly.\"\nSaid or shown as not done: \"No one outside the team has reviewed the tool.\"",
            read.Finding.Evidence);
    }

    [Fact]
    public void A_stated_gap_with_nothing_done_is_not_met_whatever_the_registration_leaves_unsaid()
    {
        var read = Read(Answer(Parts(
            Part("Someone outside reviews it", PartStates.NotDone, "No one outside the team has reviewed the tool."),
            Part("The review is published", PartStates.NothingSaid))));

        Assert.Equal(FindingResults.NotMet, read.Finding!.Result);
        Assert.Equal("Said or shown as not done: \"No one outside the team has reviewed the tool.\"", read.Finding.Evidence);
    }

    [Fact]
    public void A_part_of_which_the_registration_shows_some_and_not_all_is_partly_done_and_the_requirement_partially_met()
    {
        // The two runs of assessment-v12 had no such state: a course that staff took came out
        // as nothing said on training, and the requirement as unable to determine.
        var read = Read(Answer(Parts(Part("Errors are measured and reported to the board", PartStates.PartlyDone, "Error rates are sampled quarterly."))));

        Assert.Equal(FindingResults.PartiallyMet, read.Finding!.Result);
        Assert.Equal("Shown as partly done: \"Error rates are sampled quarterly.\"", read.Finding.Evidence);
        Assert.Equal(
            "Read part by part. Parts of the requirement, as the assessment listed them. Partly done: Errors are measured and reported to the board.",
            read.Finding.Explanation);
    }

    [Fact]
    public void The_evidence_keeps_three_lists_apart_in_one_order()
    {
        var read = Read(Answer(Parts(
            Part("Someone outside reviews it", PartStates.NotDone, "No one outside the team has reviewed the tool."),
            Part("Errors are measured and reported", PartStates.PartlyDone, "Error rates are sampled quarterly."),
            Part("A notice is given", PartStates.Done, "A notice on the returns desk says an automated tool sorts the books."))));

        Assert.Equal(FindingResults.PartiallyMet, read.Finding!.Result);
        Assert.Equal(
            "Shown as done: \"A notice on the returns desk says an automated tool sorts the books.\"\n" +
            "Shown as partly done: \"Error rates are sampled quarterly.\"\n" +
            "Said or shown as not done: \"No one outside the team has reviewed the tool.\"",
            read.Finding.Evidence);
        Assert.EndsWith(
            "Done: A notice is given. Partly done: Errors are measured and reported. Not done: Someone outside reviews it.",
            read.Finding.Explanation);
    }

    [Fact]
    public void A_part_given_as_partly_done_on_words_the_registration_does_not_hold_counts_as_nothing_said()
    {
        var read = Read(Answer(Parts(Part("Staff are trained", PartStates.PartlyDone, "Some staff completed a course on the tool."))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal(1, read.LeftOut);
        Assert.Contains("Nothing said: Staff are trained.", read.Finding.Explanation);
    }

    [Fact]
    public void Nothing_said_on_every_part_is_unable_to_determine_with_no_evidence()
    {
        var read = Read(Answer(Parts(Part("Peer review", PartStates.NothingSaid), Part("Publication", PartStates.NothingSaid))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal("", read.Finding.Evidence);
        Assert.Contains("Nothing said: Peer review; Publication.", read.Finding.Explanation);
    }

    [Fact]
    public void An_answer_with_no_part_is_unable_to_determine()
    {
        var read = Read(Answer("[]"));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal("Read part by part.", read.Finding.Explanation);
        Assert.Empty(read.Parts!);
    }

    [Fact]
    public void The_same_parts_always_give_the_same_result()
    {
        var json = Answer(Parts(
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."),
            Part("Someone outside reviews it", PartStates.NothingSaid)));

        Assert.Equal(Read(json).Finding, Read(json).Finding);
    }

    // ---- What counts as the registration's own words ----

    [Fact]
    public void A_part_given_as_done_on_words_the_registration_does_not_hold_counts_as_nothing_said()
    {
        var read = Read(Answer(Parts(
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."),
            Part("Staff are trained", PartStates.Done, "All staff completed a course on the tool."))));

        Assert.Equal(FindingResults.PartiallyMet, read.Finding!.Result);
        Assert.Equal(1, read.LeftOut);
        Assert.DoesNotContain("completed a course", read.Finding.Evidence);
        Assert.Contains("Nothing said: Staff are trained.", read.Finding.Explanation);
        Assert.Contains("1 part(s) given as done, partly done or not done had no passage of the registration's own words and count as nothing said.", read.Finding.Explanation);
    }

    [Fact]
    public void A_result_never_rests_on_words_the_model_wrote_itself()
    {
        var read = Read(Answer(Parts(Part("Everything", PartStates.Done, "The tool meets every requirement of the Directive."))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal("", read.Finding.Evidence);
        Assert.Equal(1, read.LeftOut);
    }

    [Fact]
    public void A_retold_passage_is_left_out_and_a_true_one_of_the_same_part_still_counts()
    {
        var read = Read(Answer(Parts(Part(
            "Errors are measured", PartStates.Done, "The error rates were sampled each quarter.", "Error rates are sampled quarterly."))));

        Assert.Equal(FindingResults.Met, read.Finding!.Result);
        Assert.Equal("Shown as done: \"Error rates are sampled quarterly.\"", read.Finding.Evidence);
        Assert.Equal(1, read.LeftOut);
    }

    [Theory]
    [InlineData("Description: A notice on the returns desk says an automated tool sorts the books.", "A notice on the returns desk says an automated tool sorts the books.")]
    [InlineData("Intended use: Sorts returned books onto shelving carts", "Sorts returned books onto shelving carts")]
    [InlineData("a notice on the returns desk says an automated tool sorts the books", "A notice on the returns desk says an automated tool sorts the books")]
    [InlineData("Error rates are sampled quarterly;", "Error rates are sampled quarterly")]
    [InlineData("\"Error rates are sampled quarterly.\"", "Error rates are sampled quarterly.")]
    [InlineData("Error  rates are\nsampled quarterly.", "Error rates are sampled quarterly.")]
    [InlineData("The library’s own staff wrote the rules.", "The library's own staff wrote the rules.")]
    [InlineData("A notice on the returns desk ... sorts the books.", "A notice on the returns desk ... sorts the books.")]
    public void A_passage_is_kept_as_the_registration_writes_it(string given, string kept)
    {
        var read = Read(Answer(Parts(Part("One part", PartStates.Done, given))));

        Assert.Equal(FindingResults.Met, read.Finding!.Result);
        Assert.Equal($"Shown as done: \"{kept}\"", read.Finding.Evidence);
        Assert.Equal(0, read.LeftOut);
    }

    [Theory]
    [InlineData("sampled quarterly")]                    // two words carry nothing
    [InlineData("Error ... quarterly")]                  // no piece of three words
    [InlineData("Error rates are sampled ... every week")] // one piece is not the registration's
    [InlineData("ERROR RATES ARE SAMPLED QUARTERLY")]    // another case is a retelling
    [InlineData("   ")]
    public void A_passage_that_is_not_the_registration_s_own_words_does_not_count(string given)
    {
        var read = Read(Answer(Parts(Part("One part", PartStates.Done, given))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal("", read.Finding.Evidence);
    }

    [Fact]
    public void A_passage_given_twice_is_shown_once_and_is_not_counted_as_left_out()
    {
        var read = Read(Answer(Parts(
            Part("First", PartStates.Done, "Error rates are sampled quarterly.", "Error rates are sampled quarterly."),
            Part("Second", PartStates.Done, "Error rates are sampled quarterly."))));

        Assert.Equal("Shown as done: \"Error rates are sampled quarterly.\"", read.Finding!.Evidence);
        Assert.Equal(0, read.LeftOut);
    }

    [Fact]
    public void The_quotes_of_a_part_with_nothing_said_are_not_looked_at()
    {
        var read = Read(Answer(Parts(Part("Peer review", PartStates.NothingSaid, "Error rates are sampled quarterly.", "Not in the registration at all."))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Equal("", read.Finding.Evidence);
        Assert.Equal(0, read.LeftOut);
    }

    [Fact]
    public void A_passage_that_holds_a_quote_of_its_own_is_shown_so_that_the_confidence_rules_can_read_it()
    {
        var read = Read(Answer(Parts(Part("The sign", PartStates.Done, "The sign reads \"sorted by a machine\" in both languages.")), confidence: "high"));

        Assert.Equal("Shown as done: “The sign reads \"sorted by a machine\" in both languages.”", read.Finding!.Evidence);
        Assert.True(ConfidenceRules.EvidenceIsVerbatim(read.Finding, Registration));
        Assert.Equal(ConfidenceLevels.High, FindingByPart.Enforce(read, Registration, Requirement).Finding.Confidence);
    }

    [Fact]
    public void The_evidence_of_every_kept_passage_passes_the_confidence_rules()
    {
        var read = Read(Answer(Parts(
            Part("A notice is given", PartStates.Done, "Description: a notice on the returns desk ... sorts the books."),
            Part("Someone outside reviews it", PartStates.NotDone, "no one outside the team has reviewed the tool")), confidence: "high"));

        Assert.True(ConfidenceRules.EvidenceIsVerbatim(read.Finding!, Registration));
    }

    [Fact]
    public void A_long_name_of_a_part_is_cut_and_many_names_are_counted()
    {
        var many = Enumerable.Range(1, FindingByPart.PartNamesListed + 3).Select(number => Part($"Practice {number}", PartStates.NothingSaid));
        var read = Read(Answer(Parts([Part(new string('x', 400), PartStates.NothingSaid), .. many])));

        Assert.Contains(new string('x', FindingByPart.PartNameLength) + " ...", read.Finding!.Explanation);
        Assert.DoesNotContain(new string('x', FindingByPart.PartNameLength + 1), read.Finding.Explanation);
        Assert.EndsWith("; and 4 more.", read.Finding.Explanation);
    }

    // ---- A condition of the requirement itself ----

    [Fact]
    public void A_condition_that_fails_on_the_registration_s_own_words_is_not_applicable_and_the_parts_are_not_looked_at()
    {
        var read = Read(Answer(
            Parts(Part("The right to test", PartStates.NotDone, "Not in the registration at all.")),
            conditionFails: true, conditionQuotes: """["The library's own staff wrote the rules."]"""));

        Assert.Equal(FindingResults.NotApplicable, read.Finding!.Result);
        Assert.Equal("\"The library's own staff wrote the rules.\"", read.Finding.Evidence);
        Assert.Equal("Read part by part.", read.Finding.Explanation);
        Assert.Equal(0, read.LeftOut);
        Assert.Empty(read.Parts!);
    }

    [Fact]
    public void A_condition_may_be_shown_with_the_requirement_s_own_words()
    {
        var read = Read(Answer("[]", conditionFails: true, conditionQuotes: """["For systems under a proprietary licence"]""", confidence: "high"));

        Assert.Equal(FindingResults.NotApplicable, read.Finding!.Result);
        Assert.Equal("\"For systems under a proprietary licence\"", read.Finding.Evidence);
        Assert.Equal(ConfidenceLevels.High, FindingByPart.Enforce(read, Registration, Requirement).Finding.Confidence);
    }

    [Fact]
    public void A_condition_said_to_fail_with_nothing_that_shows_it_is_not_taken_and_the_requirement_is_judged()
    {
        var read = Read(Answer(
            Parts(Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly.")),
            conditionFails: true, conditionQuotes: """["The text is general and places nothing on this system."]"""));

        Assert.Equal(FindingResults.Met, read.Finding!.Result);
        Assert.Contains(FindingByPart.ConditionNotShown, read.Finding.Explanation);
        Assert.Equal(1, read.LeftOut);
    }

    [Fact]
    public void A_condition_said_to_fail_with_no_passage_and_no_part_is_unable_to_determine_and_never_not_applicable()
    {
        var read = Read(Answer("[]", conditionFails: true));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
        Assert.Contains(FindingByPart.ConditionNotShown, read.Finding.Explanation);
    }

    [Fact]
    public void Passages_under_the_condition_are_not_looked_at_when_the_answer_says_it_holds()
    {
        var read = Read(Answer(
            Parts(Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly.")),
            conditionFails: false, conditionQuotes: """["Not in the registration at all."]"""));

        Assert.Equal(FindingResults.Met, read.Finding!.Result);
        Assert.Equal(0, read.LeftOut);
    }

    [Fact]
    public void A_part_cannot_rest_on_the_requirement_s_words()
    {
        var read = Read(Answer(Parts(Part("The right to test", PartStates.Done, "the department keeps the right to test the system"))));

        Assert.Equal(FindingResults.UnableToDetermine, read.Finding!.Result);
    }

    // ---- The confidence ----

    [Fact]
    public void Unable_to_determine_is_always_low()
    {
        var read = Read(Answer(Parts(Part("Peer review", PartStates.NothingSaid)), confidence: "high"));

        var enforced = FindingByPart.Enforce(read, Registration, Requirement);

        Assert.Equal(ConfidenceLevels.Low, enforced.Finding.Confidence);
        Assert.Equal("unable to determine is always low confidence", enforced.AdjustedBecause);
    }

    [Fact]
    public void High_stands_when_every_passage_is_the_registration_s_own()
    {
        var read = Read(Answer(Parts(Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly.")), confidence: "high"));

        var enforced = FindingByPart.Enforce(read, Registration, Requirement);

        Assert.Equal(ConfidenceLevels.High, enforced.Finding.Confidence);
        Assert.Null(enforced.AdjustedBecause);
    }

    [Fact]
    public void High_does_not_stand_when_the_answer_rested_on_a_passage_that_was_left_out()
    {
        var read = Read(Answer(Parts(
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."),
            Part("Staff are trained", PartStates.Done, "All staff completed a course on the tool.")), confidence: "high"));

        var enforced = FindingByPart.Enforce(read, Registration, Requirement);

        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
        Assert.Equal(ConfidenceRules.NotVerbatim, enforced.AdjustedBecause);
    }

    [Fact]
    public void Medium_and_low_are_left_as_the_model_said_also_when_a_passage_was_left_out()
    {
        var read = Read(Answer(Parts(
            Part("Errors are measured", PartStates.Done, "Error rates are sampled quarterly."),
            Part("Staff are trained", PartStates.Done, "All staff completed a course on the tool.")), confidence: "low"));

        var enforced = FindingByPart.Enforce(read, Registration, Requirement);

        Assert.Equal(ConfidenceLevels.Low, enforced.Finding.Confidence);
        Assert.Null(enforced.AdjustedBecause);
    }

    [Fact]
    public void A_finding_read_from_an_answer_that_names_its_result_is_enforced_by_the_written_rules_alone()
    {
        // The spoke sends every finding through the same door, whatever the form of the answer.
        var finding = new ModelFinding(FindingResults.Met, "The model's own sentence.", ConfidenceLevels.High, "Shown.");

        var enforced = FindingByPart.Enforce(new ByPartRead(finding, null, 0, null), Registration, Requirement);

        Assert.Equal(ConfidenceRules.Enforce(finding, Registration, Requirement), enforced);
        Assert.Equal(ConfidenceLevels.Medium, enforced.Finding.Confidence);
    }

    [Fact]
    public void An_answer_that_was_not_read_cannot_be_enforced()
    {
        Assert.Throws<ArgumentException>(() => FindingByPart.Enforce(Read("not json"), Registration, Requirement));
    }

    // ---- Answers that are not valid ----

    [Theory]
    [InlineData(null, "empty")]
    [InlineData("", "empty")]
    [InlineData("not json", "not valid JSON")]
    [InlineData("[]", "must be a JSON object")]
    [InlineData("""{"conditionFails":false,"parts":[],"explanation":"x","confidence":"low"}""", "conditionQuotes")]
    [InlineData("""{"conditionQuotes":[1],"conditionFails":false,"parts":[],"explanation":"x","confidence":"low"}""", "conditionQuotes")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":"no","parts":[],"explanation":"x","confidence":"low"}""", "conditionFails")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"explanation":"x","confidence":"low"}""", "parts")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":["a"],"explanation":"x","confidence":"low"}""", "a part is not")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":[{"quotes":[],"state":"done"}],"explanation":"x","confidence":"low"}""", "part is missing")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":[{"part":"p","state":"done"}],"explanation":"x","confidence":"low"}""", "quotes")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":[{"part":"p","quotes":[],"state":"met"}],"explanation":"x","confidence":"low"}""", "state \"met\"")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":[],"confidence":"low"}""", "explanation")]
    [InlineData("""{"conditionQuotes":[],"conditionFails":false,"parts":[],"explanation":"x","confidence":"certain"}""", "confidence \"certain\"")]
    public void An_answer_that_is_not_an_answer_by_part_is_refused_with_its_reason(string? json, string reason)
    {
        var read = FindingByPart.Read(json, Registration, Requirement);

        Assert.False(read.Ok);
        Assert.Null(read.Finding);
        Assert.Contains(reason, read.Error);
    }

    [Fact]
    public void An_answer_of_the_older_form_is_refused()
    {
        var read = Read("""{"evidence":"","explanation":"x","result":"met","confidence":"high"}""");

        Assert.False(read.Ok);
    }
}
