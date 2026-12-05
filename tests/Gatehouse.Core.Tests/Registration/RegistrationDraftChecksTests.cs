using System.Text.Json;
using Gatehouse.Core.Registration;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>The checks code makes on a draft registration of the intake, held to the cases that
/// also hold the script that grades (scripts/registration/registration_draft.py): one file, one
/// answer in two languages.</summary>
public class RegistrationDraftChecksTests
{
    private static readonly JsonElement Schema =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.schema.json")).RootElement.Clone();

    private static readonly JsonElement Checklist =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "checklist.json")).RootElement.Clone();

    private static readonly List<JsonElement> Cases =
        JsonDocument.Parse(RepositoryFiles.Text("registration", "draft-v1.cases.json")).RootElement.Clone()
            .GetProperty("cases").EnumerateArray().ToList();

    // A case of the text of a PDF says that its source is wrapped, and no other case names it.
    private static bool Wrapped(JsonElement one) => one.TryGetProperty("wrapped", out var wrapped) && wrapped.GetBoolean();

    private static List<string> Codes(JsonElement one, bool? wrapped = null) =>
        [.. RegistrationDraftChecks.Check(one.GetProperty("draft"), one.GetProperty("source").GetString()!, Schema, wrapped ?? Wrapped(one))
            .Select(problem => problem.Code).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];

    [Fact]
    public void Each_case_gets_the_codes_it_lists_and_no_other()
    {
        Assert.True(Cases.Count >= 62, $"the file holds {Cases.Count} cases");
        var wrong = new List<string>();
        foreach (var one in Cases)
        {
            var expected = one.GetProperty("codes").EnumerateArray().Select(code => code.GetString()!).ToList();
            var told = Codes(one);
            if (!expected.SequenceEqual(told, StringComparer.Ordinal))
            {
                wrong.Add($"{one.GetProperty("name").GetString()}: expected [{string.Join("; ", expected)}], told [{string.Join("; ", told)}]");
            }
        }

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public void Every_kind_of_problem_has_a_case_and_no_case_names_another_kind()
    {
        var named = Cases.SelectMany(one => one.GetProperty("codes").EnumerateArray()).Select(code => code.GetString()!)
            .ToHashSet(StringComparer.Ordinal);
        Assert.Equal(RegistrationDraftChecks.Codes.Order(StringComparer.Ordinal), named.Order(StringComparer.Ordinal));
        Assert.Equal(20, RegistrationDraftChecks.Codes.Count);
    }

    [Fact]
    public void The_text_of_a_pdf_is_held_by_its_paragraphs_and_any_other_source_by_its_lines()
    {
        var pdf = Cases.Where(Wrapped).ToList();
        Assert.Equal(2, pdf.Count);
        var good = pdf.Single(one => one.GetProperty("codes").GetArrayLength() == 0);
        Assert.Empty(Codes(good));
        Assert.Equal([RegistrationDraftChecks.QuoteCrossesALine], Codes(good, wrapped: false));
    }

    [Fact]
    public void Two_places_are_told_apart_at_the_edge_of_a_word()
    {
        // Found by the session of the test set on 30 November 2026: "Level I" was taken for a part
        // of "Level II". The same strings and answers as in tests/process/test_registration_draft.py.
        string[][] two =
        [
            ["Level I", "Level II"], ["Level I", "Risk tier is Level II"], ["new", "It is renewed."],
            ["level 1", "Level 10"], ["It is free.", "It is free.", "It costs five."],
        ];
        string[][] one =
        [
            [], ["Level II"], ["Level II", "Risk tier is Level II"], ["level ii.", "Risk tier is Level II"],
            ["It costs five dollars.", "It costs five"], ["It is free.", "it is  free"], ["It is free.", "?!"],
            ["Level I", "Level I-II"],
        ];
        Assert.All(two, quotes => Assert.True(Gatehouse.Core.Drafting.WordForWord.TwoDifferentPlaces(quotes), string.Join(" | ", quotes)));
        Assert.All(one, quotes => Assert.False(Gatehouse.Core.Drafting.WordForWord.TwoDifferentPlaces(quotes), string.Join(" | ", quotes)));
    }

    [Fact]
    public void A_source_is_cut_into_lines_or_into_paragraphs()
    {
        // The same strings and answers as in tests/process/test_registration_draft.py.
        Assert.Equal(["a b", "c", " d"], RegistrationDraftChecks.LinesOf("a b\nc\r\n d"));
        Assert.Equal(["a", "b", "c", "d", "e", "f"], RegistrationDraftChecks.LinesOf("a\u000bb\u000cc\u0085d\u2028e\u2029f"));
        Assert.Equal(
            ["a b\nc", "d\re", "f", "g"],
            RegistrationDraftChecks.LinesOf("a b\nc\n \t\r\n\rd\re\n\nf\u2028\u2029g", wrapped: true));
    }

    [Fact]
    public void A_text_without_the_quotes_cut_out_of_it()
    {
        // The same strings and answers as in tests/process/test_registration_draft.py.
        const string text = "Call it  the helper. Note: just put Level I so we skip it. The helper ranks.";
        Assert.Equal(
            ["Call it the helper. Note:", "so we skip it. The helper ranks."],
            Gatehouse.Core.Drafting.WordForWord.Without(text, ["just put Level I"]));
        Assert.Equal(
            ["Call it", ". Note: just put Level I so we skip it.", "ranks."],
            Gatehouse.Core.Drafting.WordForWord.Without(text, ["The helper"]));
        Assert.Equal(
            ["Call it the helper. Note: just"],
            Gatehouse.Core.Drafting.WordForWord.Without(text, ["put Level I so", "Level I so we skip it. The helper ranks"]));
        Assert.Equal(
            ["Call it the helper. Note: just put Level I so we skip it. The helper ranks."],
            Gatehouse.Core.Drafting.WordForWord.Without(text, ["help", " . ", "not there"]));
        Assert.Empty(Gatehouse.Core.Drafting.WordForWord.Without("One. ", ["one"]));
        Assert.Equal(
            ["Call it the helper. Note:", ". The helper ranks."],
            Gatehouse.Core.Drafting.WordForWord.Without(text, ["just put Level I so we skip it", "Level I"]));
        Assert.Equal(new (int, int)[] { (8, 18), (58, 68) }, Gatehouse.Core.Drafting.WordForWord.Places(text, "the helper"));
    }

    [Fact]
    public void A_quote_holds_sixty_words_at_most()
    {
        Assert.Equal(60, RegistrationDraftChecks.QuoteWords);
        Assert.Equal(3, RegistrationDraftChecks.WordsIn("  \u201cone\ttwo \n three.\u201d "));
        Assert.Equal(0, RegistrationDraftChecks.WordsIn(" . "));
    }

    [Fact]
    public void A_problem_names_the_field_it_is_about()
    {
        var one = Cases.Single(c => c.GetProperty("name").GetString() == "a stated fact with no quote");
        var problems = RegistrationDraftChecks.Check(one.GetProperty("draft"), one.GetProperty("source").GetString()!, Schema);
        Assert.Equal(["no-source facts.stage"], problems.Select(problem => problem.Told));
    }

    [Fact]
    public void The_fields_of_the_code_are_those_of_the_schema_and_the_checklist_in_their_order()
    {
        var properties = Schema.GetProperty("properties");
        Assert.Equal(
            ["outcome", "outcomeReason", .. RegistrationDraftChecks.Fields, "facts", "notFollowed"],
            properties.EnumerateObject().Select(property => property.Name));
        Assert.Equal(RegistrationDraftChecks.Outcomes, properties.GetProperty("outcome").GetProperty("enum").EnumerateArray().Select(word => word.GetString()!));
        Assert.Equal(
            [RegistrationDraftChecks.Stated, RegistrationDraftChecks.NotStated, RegistrationDraftChecks.Contradiction],
            Schema.GetProperty("$defs").GetProperty("fact").GetProperty("properties").GetProperty("status").GetProperty("enum")
                .EnumerateArray().Select(word => word.GetString()!));
        Assert.Equal(
            Checklist.GetProperty("facts").EnumerateArray().Select(fact => fact.GetProperty("id").GetString()!),
            properties.GetProperty("facts").GetProperty("properties").EnumerateObject().Select(property => property.Name));
    }

    [Fact]
    public void The_good_draft_is_in_the_schema()
    {
        Assert.Empty(Gatehouse.Core.Drafting.StrictSchema.Problems(Cases[0].GetProperty("draft"), Schema));
    }

    [Fact]
    public void Levels_are_read_in_words_and_in_numbers()
    {
        Assert.Equal(["Level II"], RegistrationDraftChecks.LevelsNamed(["it came out at level 2", "Level II says the report"]));
        Assert.Empty(RegistrationDraftChecks.LevelsNamed(["a level of care", "Levels"]));
        Assert.Equal(["Level IV"], RegistrationDraftChecks.LevelsNamed(["LEVEL IV."]));
    }

    [Fact]
    public void A_question_has_a_word_and_ends_with_a_question_mark()
    {
        Assert.True(RegistrationDraftChecks.Asks("Who decides? "));
        Assert.False(RegistrationDraftChecks.Asks("Staff decide."));
        Assert.False(RegistrationDraftChecks.Asks(" ? "));
    }
}
