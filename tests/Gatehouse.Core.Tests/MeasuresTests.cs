using System.Text;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// The measures of the organization and the results a system owner provides (essential outcome
/// 6; docs/evidence-and-measures-design.md). A measure is a file the organization writes, a
/// results file is a file a person attaches to a card, and the evaluation is arithmetic: no
/// model takes part, so every rule here is a rule of the code.
/// </summary>
public class MeasuresTests : IDisposable
{
    private readonly List<string> made = [];

    private const string Accuracy =
        """{"title":"Accuracy on the test set","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""";

    private static Measure Read(string json, string id = "accuracy")
    {
        var (measure, problem) = Measure.Parse(id, json);
        Assert.Null(problem);
        return measure!;
    }

    private static string Refused(string json, string id = "accuracy")
    {
        var (measure, problem) = Measure.Parse(id, json);
        Assert.Null(measure);
        return problem!;
    }

    // ---- A measure ----

    [Fact]
    public void A_measure_says_what_it_is_about_and_where_the_threshold_is()
    {
        var measure = Read(Accuracy);

        Assert.Equal(("accuracy", "Accuracy on the test set", "model", "accuracy", "percent"),
            (measure.Id, measure.Title, measure.Kind, measure.Criterion, measure.Unit));
        Assert.Equal((90m, null, 90), (measure.AtLeast, measure.AtMost, measure.MaxAgeDays));
        Assert.Null(measure.MaxChange);
        Assert.Null(measure.Supports);
        Assert.Null(measure.RiskTiers);
        Assert.Null(measure.Systems);
    }

    [Fact]
    public void A_measure_can_say_which_requirement_it_supports_and_which_systems_it_is_for()
    {
        var measure = Read(
            """
            {"title":"Gap in outcomes between two groups","kind":"output","criterion":"fairness","unit":"points","atMost":5.5,
             "maxAgeDays":30,"maxChange":2,"supports":"directive-on-automated-decision-making/6-3-1",
             "riskTiers":["Level II","Level III"],"systems":[4,9]}
            """, "outcome-gap");

        Assert.Equal((null, 5.5m, 2m), (measure.AtLeast, measure.AtMost, measure.MaxChange));
        Assert.Equal("directive-on-automated-decision-making/6-3-1", measure.Supports);
        Assert.Equal(["Level II", "Level III"], measure.RiskTiers);
        Assert.Equal([4L, 9L], measure.Systems);
    }

    [Theory]
    [InlineData("data")]
    [InlineData("model")]
    [InlineData("output")]
    public void The_three_kinds_are_data_model_and_output(string kind)
    {
        Assert.Equal(kind, Read(Accuracy.Replace("\"model\"", $"\"{kind}\"")).Kind);
        Assert.Contains(kind, MeasureKinds.All);
        Assert.Equal(3, MeasureKinds.All.Count);
    }

    [Theory]
    [InlineData("not json", "it is not valid JSON.")]
    [InlineData("[]", "it is not a JSON object.")]
    [InlineData("""{"kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "it has no title.")]
    [InlineData("""{"title":"T","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "it has no kind.")]
    [InlineData("""{"title":"T","kind":"model","unit":"percent","atLeast":90,"maxAgeDays":90}""", "it has no criterion.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","atLeast":90,"maxAgeDays":90}""", "it has no unit.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90}""", "it has no maxAgeDays: say how old a result may be.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","maxAgeDays":90}""", "it has no threshold: give atLeast or atMost.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"atMost":95,"maxAgeDays":90}""", "it has both atLeast and atMost: a measure has one threshold.")]
    [InlineData("""{"title":"T","kind":"safety","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "its kind is not one of data, model, output.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":"90","maxAgeDays":90}""", "atLeast is not a number.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atMost":true,"maxAgeDays":90}""", "atMost is not a number.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90.5}""", "maxAgeDays is not a whole number from 1 to 3650.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":0}""", "maxAgeDays is not a whole number from 1 to 3650.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":3651}""", "maxAgeDays is not a whole number from 1 to 3650.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90,"maxChange":0}""", "maxChange is not a number above 0.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90,"maxChange":-1}""", "maxChange is not a number above 0.")]
    [InlineData("""{"title":"T","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90,"note":"x"}""", "it has a part the hub does not know: note.")]
    [InlineData("""{"title":"","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "it has no title.")]
    [InlineData("""{"title":"  ","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "it has no title.")]
    [InlineData("""{"title":"a\nb","kind":"model","criterion":"accuracy","unit":"percent","atLeast":90,"maxAgeDays":90}""", "its title is not one line of at most 200 characters.")]
    public void A_measure_that_is_not_whole_is_refused_with_the_reason(string json, string problem)
    {
        Assert.Equal(problem, Refused(json));
    }

    [Fact]
    public void A_text_of_a_measure_has_a_longest_length()
    {
        Assert.Equal("its title is not one line of at most 200 characters.", Refused(Accuracy.Replace("Accuracy on the test set", new string('a', 201))));
        Assert.Equal(200, Read(Accuracy.Replace("Accuracy on the test set", new string('a', 200))).Title.Length);
        Assert.Equal("its criterion is not one line of at most 60 characters.", Refused(Accuracy.Replace("\"accuracy\"", "\"" + new string('a', 61) + "\"")));
        Assert.Equal("its unit is not one line of at most 30 characters.", Refused(Accuracy.Replace("\"percent\"", "\"" + new string('a', 31) + "\"")));
    }

    [Theory]
    [InlineData("1000000000", true)]
    [InlineData("-1000000000", true)]
    [InlineData("1000000000.1", false)]
    [InlineData("0.123456", true)]
    [InlineData("0.1234567", false)]
    [InlineData("1e3", true)]
    [InlineData("1e40", false)]
    public void A_number_is_one_the_hub_keeps_exactly(string number, bool taken)
    {
        var (measure, problem) = Measure.Parse("accuracy", Accuracy.Replace("\"atLeast\":90", "\"atLeast\":" + number));

        Assert.Equal(taken, measure is not null);
        Assert.Equal(taken ? null : "atLeast is a number the hub does not keep exactly: at most 6 decimals, and not past a billion.", problem);
    }

    [Fact]
    public void A_number_is_kept_in_one_form_however_it_was_written()
    {
        Assert.Equal("90", Measure.Text(Read(Accuracy.Replace("\"atLeast\":90", "\"atLeast\":90.000")).AtLeast!.Value));
        Assert.Equal("1000", Measure.Text(Read(Accuracy.Replace("\"atLeast\":90", "\"atLeast\":1e3")).AtLeast!.Value));
        Assert.Equal("0.5", Measure.Text(Read(Accuracy.Replace("\"atLeast\":90", "\"atLeast\":0.50")).AtLeast!.Value));
        Assert.Equal("-2.25", Measure.Text(-2.250m));
        // The number itself has one form too, so a record and an evidence file write it one way.
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("90", Read(Accuracy.Replace("\"atLeast\":90", "\"atLeast\":90.000")).AtLeast!.Value.ToString(invariant));
        Assert.Equal("2.5", Read(Accuracy.Replace("\"maxAgeDays\":90", "\"maxAgeDays\":90,\"maxChange\":2.50")).MaxChange!.Value.ToString(invariant));
        var (file, _) = ResultsFile.Parse(Encoding.UTF8.GetBytes(
            """{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":12.500}]}"""));
        Assert.Equal("12.5", file!.Results[0].Value.ToString(invariant));
    }

    [Theory]
    [InlineData("accuracy", true)]
    [InlineData("wrong-findings-at-high-confidence", true)]
    [InlineData("a1", true)]
    [InlineData("Accuracy", false)]
    [InlineData("accuracy_", false)]
    [InlineData("-accuracy", false)]
    [InlineData("accuracy-", false)]
    [InlineData("a--b", false)]
    [InlineData("", false)]
    [InlineData("a b", false)]
    [InlineData("a\n", false)]
    public void The_id_of_a_measure_is_lower_case_words_joined_by_hyphens(string id, bool taken)
    {
        Assert.Equal(taken, Measure.IsId(id));
        var (measure, problem) = Measure.Parse(id, Accuracy);
        Assert.Equal(taken, measure is not null);
        Assert.Equal(taken ? null : "its name is not the id of a measure: lower case letters and digits, joined by single hyphens.", problem);
    }

    [Fact]
    public void An_id_has_a_longest_length()
    {
        Assert.True(Measure.IsId(new string('a', 60)));
        Assert.False(Measure.IsId(new string('a', 61)));
    }

    [Theory]
    [InlineData("\"directive-on-automated-decision-making/6-3-1\"", null)]
    [InlineData("\"ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02\"", null)]
    [InlineData("\"directive-on-automated-decision-making/6-3-1/v2\"", "supports names a version (\"/v2\"): name the requirement without it, so the measure holds when the text changes.")]
    [InlineData("\"6-3-1\"", "supports is not the name of a requirement: the instrument, a slash, and the clause, in lower case.")]
    [InlineData("\"Directive/6.3.1\"", "supports is not the name of a requirement: the instrument, a slash, and the clause, in lower case.")]
    [InlineData("\"\"", "supports is not the name of a requirement: the instrument, a slash, and the clause, in lower case.")]
    [InlineData("12", "supports is not the name of a requirement: the instrument, a slash, and the clause, in lower case.")]
    public void What_a_measure_supports_is_a_requirement_without_its_version(string supports, string? problem)
    {
        var (measure, said) = Measure.Parse("accuracy", Accuracy.Replace("\"maxAgeDays\":90", "\"maxAgeDays\":90,\"supports\":" + supports));

        Assert.Equal(problem, said);
        Assert.Equal(problem is null, measure is not null);
    }

    [Theory]
    [InlineData("\"riskTiers\":[]", "riskTiers is not a list of 1 to 10 names.")]
    [InlineData("\"riskTiers\":\"Level II\"", "riskTiers is not a list of 1 to 10 names.")]
    [InlineData("\"riskTiers\":[\"Level II\",\"\"]", "riskTiers is not a list of 1 to 10 names.")]
    [InlineData("\"riskTiers\":[2]", "riskTiers is not a list of 1 to 10 names.")]
    [InlineData("\"systems\":[]", "systems is not a list of 1 to 100 work item ids.")]
    [InlineData("\"systems\":[0]", "systems is not a list of 1 to 100 work item ids.")]
    [InlineData("\"systems\":[1.5]", "systems is not a list of 1 to 100 work item ids.")]
    [InlineData("\"systems\":[\"4\"]", "systems is not a list of 1 to 100 work item ids.")]
    [InlineData("\"systems\":4", "systems is not a list of 1 to 100 work item ids.")]
    public void The_lists_of_a_measure_are_whole_or_refused(string part, string problem)
    {
        Assert.Equal(problem, Refused(Accuracy.Replace("\"maxAgeDays\":90", "\"maxAgeDays\":90," + part)));
    }

    [Fact]
    public void The_fingerprint_of_a_measure_changes_with_every_part_of_it_and_with_nothing_else()
    {
        var measure = Read(Accuracy.Replace("\"maxAgeDays\":90", "\"maxAgeDays\":90,\"maxChange\":2,\"supports\":\"d/c\",\"riskTiers\":[\"Level II\"],\"systems\":[4]"));
        var same = measure.Fingerprint();

        Assert.Equal(64, same.Length);
        Assert.Equal(same, (measure with { }).Fingerprint());
        Assert.NotEqual(same, (measure with { Id = "other" }).Fingerprint());
        Assert.NotEqual(same, (measure with { Title = "Another title" }).Fingerprint());
        Assert.NotEqual(same, (measure with { Kind = "data" }).Fingerprint());
        Assert.NotEqual(same, (measure with { Criterion = "quality" }).Fingerprint());
        Assert.NotEqual(same, (measure with { Unit = "points" }).Fingerprint());
        Assert.NotEqual(same, (measure with { AtLeast = 91 }).Fingerprint());
        Assert.NotEqual(same, (measure with { AtLeast = null, AtMost = 90 }).Fingerprint());
        Assert.NotEqual(same, (measure with { MaxAgeDays = 91 }).Fingerprint());
        Assert.NotEqual(same, (measure with { MaxChange = 3 }).Fingerprint());
        Assert.NotEqual(same, (measure with { MaxChange = null }).Fingerprint());
        Assert.NotEqual(same, (measure with { Supports = "d/e" }).Fingerprint());
        Assert.NotEqual(same, (measure with { Supports = null }).Fingerprint());
        Assert.NotEqual(same, (measure with { RiskTiers = ["Level II", "Level III"] }).Fingerprint());
        Assert.NotEqual(same, (measure with { RiskTiers = null }).Fingerprint());
        Assert.NotEqual(same, (measure with { Systems = [4, 5] }).Fingerprint());
        Assert.NotEqual(same, (measure with { Systems = null }).Fingerprint());
        // Each threshold alone, each name of a list alone.
        var atMost = measure with { AtLeast = null, AtMost = 5 };
        Assert.NotEqual(atMost.Fingerprint(), (atMost with { AtMost = 6 }).Fingerprint());
        Assert.NotEqual(same, (measure with { RiskTiers = ["Level III"] }).Fingerprint());
        Assert.NotEqual(same, (measure with { Systems = [5] }).Fingerprint());
        // A list that names nothing and no list are not the same rule, and a name cannot move
        // from one list into the other unseen.
        Assert.NotEqual((measure with { RiskTiers = [] }).Fingerprint(), (measure with { RiskTiers = null }).Fingerprint());
        Assert.NotEqual((measure with { Systems = [] }).Fingerprint(), (measure with { Systems = null }).Fingerprint());
        Assert.NotEqual(
            (measure with { RiskTiers = ["4"], Systems = null }).Fingerprint(),
            (measure with { RiskTiers = null, Systems = [4] }).Fingerprint());
        // The same number written another way is the same threshold.
        Assert.Equal(same, (measure with { AtLeast = 90.00m }).Fingerprint());
    }

    // ---- The catalog ----

    private string Folder(params (string Name, string Content)[] files)
    {
        var folder = Path.Combine(Path.GetTempPath(), "gatehouse-measures-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        made.Add(folder);
        foreach (var (name, content) in files)
        {
            File.WriteAllText(Path.Combine(folder, name), content);
        }

        return folder;
    }

    /// <summary>The folders a test made are taken away again when it has run, so that a run of the
    /// tests leaves nothing behind. Until 15 November 2026 each run left one folder for each call.</summary>
    public void Dispose()
    {
        foreach (var folder in made.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void A_folder_a_test_made_is_gone_when_the_test_has_run()
    {
        var folder = Folder(("one.json", "{}"));
        Assert.True(Directory.Exists(folder));

        Dispose();

        Assert.False(Directory.Exists(folder));
        Assert.StartsWith(Path.GetTempPath(), folder);
    }

    [Fact]
    public void The_catalog_holds_every_measure_of_the_folder_in_the_order_of_the_ids()
    {
        var folder = Folder(("b-second.json", Accuracy), ("a-first.json", Accuracy), ("notes.txt", "not a measure"));

        var catalog = MeasureCatalog.Load(folder);

        Assert.Equal(["a-first", "b-second"], catalog.Measures.Select(measure => measure.Id).ToArray());
        Assert.Empty(catalog.Unreadable);
    }

    [Fact]
    public void A_file_that_is_not_a_measure_is_left_out_and_named_with_the_reason()
    {
        var folder = Folder(("good.json", Accuracy), ("Bad Name.json", Accuracy), ("broken.json", "{"), ("no-threshold.json", Accuracy.Replace("\"atLeast\":90,", "")));

        var catalog = MeasureCatalog.Load(folder);

        Assert.Equal("good", Assert.Single(catalog.Measures).Id);
        Assert.Equal(
            ["Bad Name.json: its name is not the id of a measure: lower case letters and digits, joined by single hyphens.",
             "broken.json: it is not valid JSON.",
             "no-threshold.json: it has no threshold: give atLeast or atMost."],
            catalog.Unreadable.ToArray());
    }

    [Fact]
    public void A_folder_that_is_not_there_holds_no_measure()
    {
        var catalog = MeasureCatalog.Load(Path.Combine(Path.GetTempPath(), "gatehouse-no-such-folder-" + Guid.NewGuid().ToString("N")));

        Assert.Empty(catalog.Measures);
        Assert.Empty(catalog.Unreadable);
        Assert.Equal(MeasureCatalog.None.Id, catalog.Id);
    }

    [Fact]
    public void The_id_of_the_catalog_is_a_fingerprint_of_its_measures()
    {
        var one = MeasureCatalog.Load(Folder(("accuracy.json", Accuracy), ("freshness.json", Accuracy)));
        var same = MeasureCatalog.Load(Folder(("freshness.json", Accuracy), ("accuracy.json", " " + Accuracy + "\n")));
        var threshold = MeasureCatalog.Load(Folder(("accuracy.json", Accuracy.Replace("90,", "91,")), ("freshness.json", Accuracy)));
        var fewer = MeasureCatalog.Load(Folder(("accuracy.json", Accuracy)));
        var renamed = MeasureCatalog.Load(Folder(("accuracy.json", Accuracy), ("staleness.json", Accuracy)));

        Assert.Matches("^measures-[0-9a-f]{16}$", one.Id);
        Assert.Equal(one.Id, same.Id);
        Assert.NotEqual(one.Id, threshold.Id);
        Assert.NotEqual(one.Id, fewer.Id);
        Assert.NotEqual(one.Id, renamed.Id);
        Assert.NotEqual(one.Id, MeasureCatalog.None.Id);
        Assert.Matches("^measures-[0-9a-f]{16}$", MeasureCatalog.None.Id);
    }

    // ---- A results file ----

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private const string Results =
        """{"measuredOn":"2026-11-10","producedBy":"The evaluation batch of 10 November","results":[{"measure":"accuracy","value":92.5,"sample":1200},{"measure":"freshness","value":12}]}""";

    [Fact]
    public void A_results_file_says_when_the_numbers_were_measured_what_produced_them_and_each_value()
    {
        var (file, problem) = ResultsFile.Parse(Bytes(Results));

        Assert.Null(problem);
        Assert.Equal((new DateOnly(2026, 11, 10), "The evaluation batch of 10 November"), (file!.MeasuredOn, file.ProducedBy));
        Assert.Equal(
            [new MeasureResult("accuracy", 92.5m, 1200), new MeasureResult("freshness", 12m, null)],
            file.Results.ToArray());
    }

    [Theory]
    [InlineData("results.measures.json", true)]
    [InlineData("Card 3 results.MEASURES.JSON", true)]
    [InlineData(".measures.json", true)]
    [InlineData("results.json", false)]
    [InlineData("results.measures.json.txt", false)]
    [InlineData("measures.json", false)]
    [InlineData("", false)]
    public void A_results_file_is_told_by_the_end_of_its_name(string name, bool isOne)
    {
        Assert.Equal(isOne, ResultsFile.IsResultsFile(name));
    }

    [Fact]
    public void A_results_file_saved_with_a_byte_order_mark_is_read()
    {
        var (file, problem) = ResultsFile.Parse([0xEF, 0xBB, 0xBF, .. Bytes(Results)]);

        Assert.Null(problem);
        Assert.Equal(2, file!.Results.Count);
    }

    [Theory]
    [InlineData("nothing", "it is not valid JSON, or it is nested deeper than a results file is.")]
    [InlineData("[1]", "it is not a JSON object.")]
    [InlineData("""{"producedBy":"p","results":[{"measure":"a","value":1}]}""", "it has no measuredOn: the day the numbers were measured, as 2026-11-10.")]
    [InlineData("""{"measuredOn":"10 November 2026","producedBy":"p","results":[{"measure":"a","value":1}]}""", "it has no measuredOn: the day the numbers were measured, as 2026-11-10.")]
    [InlineData("""{"measuredOn":"2026-02-30","producedBy":"p","results":[{"measure":"a","value":1}]}""", "it has no measuredOn: the day the numbers were measured, as 2026-11-10.")]
    [InlineData("""{"measuredOn":"2026-11-10T08:00:00Z","producedBy":"p","results":[{"measure":"a","value":1}]}""", "it has no measuredOn: the day the numbers were measured, as 2026-11-10.")]
    [InlineData("""{"measuredOn":"2026-11-10","results":[{"measure":"a","value":1}]}""", "it has no producedBy: what produced the numbers, in one line of at most 200 characters.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"","results":[{"measure":"a","value":1}]}""", "it has no producedBy: what produced the numbers, in one line of at most 200 characters.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"a\nb","results":[{"measure":"a","value":1}]}""", "its producedBy is not one line of at most 200 characters.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p"}""", "it has no results: a list of 1 to 200 results.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[]}""", "it has no results: a list of 1 to 200 results.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":{"a":1}}""", "it has no results: a list of 1 to 200 results.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1}],"approved":true}""", "it has a part the hub does not know: approved.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[5]}""", "result 1 is not a JSON object.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1},{"value":1}]}""", "result 2 does not name a measure by its id.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"A b","value":1}]}""", "result 1 does not name a measure by its id.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a"}]}""", "result 1 (a) has no value that is a number.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":"1"}]}""", "result 1 (a) has no value that is a number.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":0.1234567}]}""", "result 1 (a) has a value the hub does not keep exactly: at most 6 decimals, and not past a billion.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1,"sample":-1}]}""", "result 1 (a) has a sample that is not a whole number from 0 up.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1,"sample":1.5}]}""", "result 1 (a) has a sample that is not a whole number from 0 up.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1,"note":"x"}]}""", "result 1 (a) has a part the hub does not know: note.")]
    [InlineData("""{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":1},{"measure":"a","value":2}]}""", "it gives the measure a more than once.")]
    public void A_results_file_that_does_not_fit_the_shape_is_not_read_and_says_why(string json, string problem)
    {
        var (file, said) = ResultsFile.Parse(Bytes(json));

        Assert.Null(file);
        Assert.Equal(problem, said);
    }

    [Fact]
    public void A_results_file_has_a_largest_size_and_a_longest_list()
    {
        var large = new byte[ResultsFile.BytesAtMost + 1];
        Array.Fill(large, (byte)' ');
        Assert.Equal($"it is larger than a results file may be ({ResultsFile.BytesAtMost} bytes).", ResultsFile.Parse(large).Problem);

        string Many(int count) =>
            """{"measuredOn":"2026-11-10","producedBy":"p","results":[""" +
            string.Join(",", Enumerable.Range(0, count).Select(number => $$"""{"measure":"m{{number}}","value":1}""")) + "]}";
        Assert.Equal(200, ResultsFile.Parse(Bytes(Many(200))).File!.Results.Count);
        Assert.Equal("it has no results: a list of 1 to 200 results.", ResultsFile.Parse(Bytes(Many(201))).Problem);
    }

    [Fact]
    public void A_producedBy_that_is_there_and_too_long_is_said_as_too_long_and_not_as_missing()
    {
        string With(int length) =>
            $$"""{"measuredOn":"2026-11-10","producedBy":"{{new string('p', length)}}","results":[{"measure":"a","value":1}]}""";

        Assert.NotNull(ResultsFile.Parse(Bytes(With(ResultsFile.ProducedByLength))).File);
        Assert.Equal(
            $"its producedBy is not one line of at most {ResultsFile.ProducedByLength} characters.",
            ResultsFile.Parse(Bytes(With(ResultsFile.ProducedByLength + 1))).Problem);
    }

    [Fact]
    public void A_results_file_nested_deeper_than_its_shape_is_not_read()
    {
        var deep = """{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"a","value":""" + new string('[', 40) + new string(']', 40) + "}]}";

        Assert.Equal("it is not valid JSON, or it is nested deeper than a results file is.", ResultsFile.Parse(Bytes(deep)).Problem);
    }

    [Fact]
    public void Bytes_that_are_not_text_are_not_read()
    {
        Assert.Equal("it is not valid JSON, or it is nested deeper than a results file is.", ResultsFile.Parse([0xFF, 0xFE, 0x00, 0x7B]).Problem);
        Assert.Equal("it is not valid JSON, or it is nested deeper than a results file is.", ResultsFile.Parse([]).Problem);
    }

    // ---- The evaluation ----

    private static readonly DateOnly Today = new(2026, 11, 11);

    private static Measure AtLeast90(string id = "accuracy", int maxAgeDays = 90) =>
        new(id, "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, maxAgeDays, null, null, null, null);

    private static ProvidedResults Provided(string key, string measuredOn, DateTimeOffset? at, params (string Measure, decimal Value)[] results) =>
        new(key, at, new ResultsFile(DateOnly.Parse(measuredOn), "a test", [.. results.Select(result => new MeasureResult(result.Measure, result.Value, 500))]));

    private static MeasureVerdict Judge(Measure measure, params ProvidedResults[] files) =>
        Assert.Single(MeasureEvaluation.Evaluate([measure], 4, "Level II", new HashSet<string>(), files, Today));

    private static decimal Number(string text) => decimal.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("90", "met")]
    [InlineData("90.000001", "met")]
    [InlineData("89.999999", "not met")]
    [InlineData("100", "met")]
    [InlineData("0", "not met")]
    public void A_value_is_held_against_a_threshold_it_must_reach(string number, string result)
    {
        var value = Number(number);
        var verdict = Judge(AtLeast90(), Provided("f1", "2026-11-10", null, ("accuracy", value)));

        Assert.Equal(result, verdict.Result);
        Assert.Equal(value, verdict.From!.Value);
    }

    [Theory]
    [InlineData("5", "met")]
    [InlineData("4.9", "met")]
    [InlineData("5.000001", "not met")]
    [InlineData("-3", "met")]
    public void A_value_is_held_against_a_threshold_it_must_not_pass(string number, string result)
    {
        var measure = AtLeast90() with { AtLeast = null, AtMost = 5m, Unit = "points" };

        Assert.Equal(result, Judge(measure, Provided("f1", "2026-11-10", null, ("accuracy", Number(number)))).Result);
    }

    [Fact]
    public void The_reason_gives_the_number_the_day_the_sample_and_the_threshold()
    {
        var met = Judge(AtLeast90(), Provided("f1", "2026-11-10", null, ("accuracy", 92.50m)));
        var missed = Judge(AtLeast90() with { AtLeast = null, AtMost = 5m, Unit = "points" }, Provided("f1", "2026-11-10", null, ("accuracy", 7m)));

        Assert.Equal("92.5 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent.", met.Why);
        Assert.Equal("7 points, measured on 2026-11-10 on a sample of 500. The measure asks for at most 5 points.", missed.Why);
    }

    [Fact]
    public void A_result_without_a_sample_says_nothing_about_one()
    {
        var file = new ProvidedResults("f1", null, new ResultsFile(new DateOnly(2026, 11, 10), "a test", [new MeasureResult("accuracy", 95m, null)]));

        Assert.Equal("95 percent, measured on 2026-11-10. The measure asks for at least 90 percent.", Judge(AtLeast90(), file).Why);
    }

    [Fact]
    public void A_measure_without_a_result_cannot_be_determined()
    {
        var verdict = Judge(AtLeast90(), Provided("f1", "2026-11-10", null, ("another-measure", 99m)));

        Assert.Equal(FindingResults.UnableToDetermine, verdict.Result);
        Assert.Equal("No results file on the card gives a value for this measure.", verdict.Why);
        Assert.Null(verdict.From);
        Assert.Null(verdict.File);
        Assert.Equal(FindingResults.UnableToDetermine, Judge(AtLeast90()).Result);
    }

    [Theory]
    [InlineData("2026-08-13", "met")]              // 90 days old
    [InlineData("2026-08-12", "unable to determine")] // 91 days old
    public void A_result_older_than_the_measure_allows_does_not_count(string measuredOn, string result)
    {
        var verdict = Judge(AtLeast90(), Provided("f1", measuredOn, null, ("accuracy", 99m)));

        Assert.Equal(result, verdict.Result);
        if (result != "met")
        {
            Assert.Equal(
                "The newest result, 99 percent, was measured on 2026-08-12, 91 days before this assessment. The measure asks for a result not older than 90 days.",
                verdict.Why);
            // The result that is too old is still named: a person sees which file to renew.
            Assert.Equal(99m, verdict.From!.Value);
            Assert.Equal("f1", verdict.File!.Key);
        }
    }

    [Fact]
    public void The_newest_result_counts_whichever_file_it_is_in()
    {
        var older = Provided("f-older", "2026-10-01", DateTimeOffset.Parse("2026-11-10T10:00:00Z"), ("accuracy", 99m));
        var newer = Provided("f-newer", "2026-11-01", DateTimeOffset.Parse("2026-11-02T10:00:00Z"), ("accuracy", 80m));

        foreach (var files in new[] { new[] { older, newer }, new[] { newer, older } })
        {
            var verdict = Judge(AtLeast90(), files);
            Assert.Equal(("not met", 80m, "f-newer"), (verdict.Result, verdict.From!.Value, verdict.File!.Key));
        }
    }

    [Fact]
    public void Of_two_results_of_the_same_day_the_one_attached_last_counts_and_then_the_greater_key()
    {
        var first = Provided("f-a", "2026-11-01", DateTimeOffset.Parse("2026-11-02T10:00:00Z"), ("accuracy", 80m));
        var last = Provided("f-b", "2026-11-01", DateTimeOffset.Parse("2026-11-03T10:00:00Z"), ("accuracy", 95m));
        var undated = Provided("f-z", "2026-11-01", null, ("accuracy", 10m));
        var twin = Provided("f-c", "2026-11-01", DateTimeOffset.Parse("2026-11-03T10:00:00Z"), ("accuracy", 70m));

        Assert.Equal("f-b", Judge(AtLeast90(), first, last).File!.Key);
        Assert.Equal("f-b", Judge(AtLeast90(), last, first).File!.Key);
        // A file with no moment of its own is the oldest of its day.
        Assert.Equal("f-b", Judge(AtLeast90(), undated, last).File!.Key);
        Assert.Equal("f-a", Judge(AtLeast90(), first, undated).File!.Key);
        // The same day and the same moment: the same answer whatever the order.
        Assert.Equal("f-c", Judge(AtLeast90(), last, twin).File!.Key);
        Assert.Equal("f-c", Judge(AtLeast90(), twin, last).File!.Key);
    }

    [Theory]
    [InlineData("2026-11-12", false)]
    [InlineData("2026-11-13", true)]
    [InlineData("2026-11-11", false)]
    public void A_file_dated_after_the_day_of_the_assessment_is_from_the_future_with_one_day_for_the_time_zones(string measuredOn, bool future)
    {
        var file = Provided("f1", measuredOn, null, ("accuracy", 99m));

        Assert.Equal(future, MeasureEvaluation.IsFromTheFuture(file.File, Today));
    }

    [Fact]
    public void A_file_from_the_future_gives_no_value_to_the_evaluation_whoever_hands_it_in()
    {
        var future = Provided("f-future", "2026-11-13", null, ("accuracy", 99m));
        var past = Provided("f-past", "2026-11-01", null, ("accuracy", 80m));

        Assert.Equal(FindingResults.UnableToDetermine, Judge(AtLeast90(), future).Result);
        var verdict = Judge(AtLeast90(), future, past);
        Assert.Equal(("not met", 80m, "f-past"), (verdict.Result, verdict.From!.Value, verdict.File!.Key));
    }

    [Fact]
    public void A_result_dated_tomorrow_is_as_old_as_one_of_today()
    {
        var verdict = Judge(AtLeast90(maxAgeDays: 1), Provided("f1", "2026-11-12", null, ("accuracy", 99m)));

        Assert.Equal("met", verdict.Result);
    }

    // ---- The baseline (essential outcome 6A) ----

    private static MeasureVerdict Against(Measure measure, decimal value, params (string Measure, decimal Value)[] before) =>
        Assert.Single(MeasureEvaluation.Evaluate(
            [measure], 4, "Level II", new HashSet<string>(),
            [Provided("f1", "2026-11-10", null, ("accuracy", value))], Today,
            before.ToDictionary(known => known.Measure, known => new MeasureBaseline(known.Value, "run-before"))));

    [Fact]
    public void Without_an_approved_assessment_before_there_is_no_baseline_and_only_the_threshold_counts()
    {
        var verdict = Against(AtLeast90() with { MaxChange = 2m }, 99m);

        Assert.Equal("met", verdict.Result);
        Assert.Null(verdict.Baseline);
        Assert.Null(verdict.Change);
        Assert.Equal("99 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent.", verdict.Why);
    }

    [Theory]
    [InlineData("94", "92", "met", "2")]      // moved by exactly what is allowed
    [InlineData("94", "96", "met", "-2")]
    [InlineData("94", "91.999999", "not met", "2.000001")]
    [InlineData("94", "96.5", "not met", "-2.5")]
    [InlineData("94", "94", "met", "0")]
    public void A_value_within_its_threshold_that_moved_further_from_the_baseline_than_the_measure_allows_is_not_met(
        string value, string baseline, string result, string change)
    {
        var verdict = Against(AtLeast90() with { MaxChange = 2m }, Number(value), ("accuracy", Number(baseline)));

        Assert.Equal(result, verdict.Result);
        Assert.Equal(new MeasureBaseline(Number(baseline), "run-before"), verdict.Baseline);
        Assert.Equal(Number(change), verdict.Change);
    }

    [Fact]
    public void The_reason_names_the_baseline_the_run_it_is_from_and_how_far_the_value_moved()
    {
        var within = Against(AtLeast90() with { MaxChange = 2m }, 92.5m, ("accuracy", 94m));
        var moved = Against(AtLeast90() with { MaxChange = 2m }, 91m, ("accuracy", 94m));
        var up = Against(AtLeast90() with { AtLeast = null, AtMost = 30m, Unit = "days", MaxChange = 5m }, 20m, ("accuracy", 8m));

        Assert.Equal(
            "92.5 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent. " +
            "The last approved assessment had 94 percent (run run-before): the value moved by 1.5.",
            within.Why);
        Assert.Equal(
            "91 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent, and the value is within it. " +
            "The last approved assessment had 94 percent (run run-before): the value moved by 3, and the measure allows a move of 2.",
            moved.Why);
        Assert.Equal(("not met", 12m), (up.Result, up.Change));
        Assert.Equal(
            "20 days, measured on 2026-11-10 on a sample of 500. The measure asks for at most 30 days, and the value is within it. " +
            "The last approved assessment had 8 days (run run-before): the value moved by 12, and the measure allows a move of 5.",
            up.Why);
    }

    [Fact]
    public void A_value_that_misses_its_threshold_is_not_met_whatever_the_baseline_and_the_reason_still_names_it()
    {
        var verdict = Against(AtLeast90() with { MaxChange = 2m }, 85m, ("accuracy", 86m));

        Assert.Equal("not met", verdict.Result);
        Assert.Equal(
            "85 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent. " +
            "The last approved assessment had 86 percent (run run-before): the value moved by 1.",
            verdict.Why);
        Assert.Equal((new MeasureBaseline(86m, "run-before"), -1m), (verdict.Baseline, verdict.Change));
    }

    [Fact]
    public void A_value_that_misses_its_threshold_and_moved_too_far_is_not_said_to_be_within_it()
    {
        var verdict = Against(AtLeast90() with { MaxChange = 2m }, 85m, ("accuracy", 94m));

        Assert.Equal("not met", verdict.Result);
        Assert.Equal(
            "85 percent, measured on 2026-11-10 on a sample of 500. The measure asks for at least 90 percent. " +
            "The last approved assessment had 94 percent (run run-before): the value moved by 9, and the measure allows a move of 2.",
            verdict.Why);
    }

    [Fact]
    public void A_measure_that_allows_any_change_still_names_the_baseline()
    {
        var verdict = Against(AtLeast90(), 99m, ("accuracy", 91m));

        Assert.Equal("met", verdict.Result);
        Assert.Equal((new MeasureBaseline(91m, "run-before"), 8m), (verdict.Baseline, verdict.Change));
        Assert.EndsWith("The last approved assessment had 91 percent (run run-before): the value moved by 8.", verdict.Why);
    }

    [Fact]
    public void The_change_from_the_baseline_has_one_form_like_every_number()
    {
        var verdict = Against(AtLeast90(), 92.5m, ("accuracy", 90.5m));

        Assert.Equal("2", verdict.Change!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_baseline_of_another_measure_is_not_the_baseline_of_this_one()
    {
        var verdict = Against(AtLeast90() with { MaxChange = 2m }, 99m, ("another-measure", 50m));

        Assert.Equal("met", verdict.Result);
        Assert.Null(verdict.Baseline);
    }

    [Fact]
    public void A_measure_without_a_result_that_counts_has_no_change_from_the_baseline()
    {
        var baselines = new Dictionary<string, MeasureBaseline> { ["accuracy"] = new(94m, "run-before") };
        var none = Assert.Single(MeasureEvaluation.Evaluate([AtLeast90() with { MaxChange = 2m }], 4, "Level II", new HashSet<string>(), [], Today, baselines));
        var old = Assert.Single(MeasureEvaluation.Evaluate(
            [AtLeast90() with { MaxChange = 2m }], 4, "Level II", new HashSet<string>(),
            [Provided("f1", "2026-01-01", null, ("accuracy", 99m))], Today, baselines));
        var other = Assert.Single(MeasureEvaluation.Evaluate(
            [AtLeast90() with { MaxChange = 2m, Systems = [9] }], 4, "Level II", new HashSet<string>(),
            [Provided("f1", "2026-11-10", null, ("accuracy", 99m))], Today, baselines));

        foreach (var verdict in new[] { none, old, other })
        {
            Assert.Null(verdict.Baseline);
            Assert.Null(verdict.Change);
            Assert.DoesNotContain("last approved assessment", verdict.Why);
        }

        Assert.Equal(("unable to determine", "unable to determine", "not applicable"), (none.Result, old.Result, other.Result));
    }

    // ---- Which systems a measure is for ----

    private static MeasureVerdict For(Measure measure, long workItemId = 4, string riskTier = "Level II", params string[] judged) =>
        Assert.Single(MeasureEvaluation.Evaluate(
            [measure], workItemId, riskTier, judged.ToHashSet(StringComparer.Ordinal),
            [Provided("f1", "2026-11-10", null, ("accuracy", 99m))], Today));

    [Fact]
    public void A_measure_that_names_nothing_is_for_every_system()
    {
        Assert.Equal("met", For(AtLeast90()).Result);
    }

    [Fact]
    public void A_measure_for_named_systems_does_not_apply_to_another_one()
    {
        var measure = AtLeast90() with { Systems = [3, 9] };

        Assert.Equal("met", For(measure, workItemId: 9).Result);
        var other = For(measure, workItemId: 4);
        Assert.Equal(FindingResults.NotApplicable, other.Result);
        Assert.Equal("This measure is for the systems 3, 9. This system is work item 4.", other.Why);
        Assert.Null(other.From);
    }

    [Theory]
    [InlineData("Level II", "met")]
    [InlineData("level ii", "met")]
    [InlineData(" Level II ", "met")]
    [InlineData("Level I", "not applicable")]
    [InlineData("", "not applicable")]
    public void A_measure_for_named_risk_tiers_applies_by_the_tier_of_the_card(string tier, string result)
    {
        var verdict = For(AtLeast90() with { RiskTiers = ["Level II", "Level III"] }, riskTier: tier);

        Assert.Equal(result, verdict.Result);
        if (result != "met")
        {
            Assert.Equal(
                $"This measure is for the risk tiers Level II, Level III. The risk tier of this system is {(tier.Length == 0 ? "not given" : tier)}.",
                verdict.Why);
        }
    }

    [Fact]
    public void A_measure_that_supports_a_requirement_applies_where_that_requirement_is_judged()
    {
        var measure = AtLeast90() with { Supports = "directive-on-automated-decision-making/6-3-1" };

        Assert.Equal("met", For(measure, judged: ["directive-on-automated-decision-making/6-3-1", "ai-strategy/people"]).Result);
        var other = For(measure, judged: ["ai-strategy/people"]);
        Assert.Equal(FindingResults.NotApplicable, other.Result);
        Assert.Equal(
            "This measure supports the requirement directive-on-automated-decision-making/6-3-1, whose instrument is not judged for this system.",
            other.Why);
    }

    [Fact]
    public void A_measure_that_supports_a_clause_its_instrument_does_not_have_is_said_and_not_dropped()
    {
        // The instrument is judged for the system, and the clause the measure names is not among
        // its requirements: the measure is wrong, or the standards changed. A person must see it.
        var measure = AtLeast90() with { Supports = "directive-on-automated-decision-making/6-3-9" };

        var verdict = For(measure, judged: ["directive-on-automated-decision-making/6-3-1"]);

        Assert.Equal(FindingResults.UnableToDetermine, verdict.Result);
        Assert.Equal(
            "This measure supports the requirement directive-on-automated-decision-making/6-3-9. Its instrument is judged for this system, " +
            "and that requirement is not among the ones judged. Check the measure against the standards in force.",
            verdict.Why);
    }

    [Fact]
    public void An_instrument_is_told_by_its_whole_name_and_not_by_the_start_of_it()
    {
        // "ai" is not "ai-strategy": a measure under an instrument that is not judged is not for
        // the system, even when another instrument's name starts the same way.
        var verdict = For(AtLeast90() with { Supports = "ai/clause-1" }, judged: ["ai-strategy/people"]);

        Assert.Equal(FindingResults.NotApplicable, verdict.Result);
    }

    [Fact]
    public void Every_condition_a_measure_names_must_hold()
    {
        var measure = AtLeast90() with { Systems = [4], RiskTiers = ["Level III"], Supports = "d/c" };

        Assert.Equal(FindingResults.NotApplicable, For(measure, workItemId: 4, riskTier: "Level II", judged: ["d/c"]).Result);
        Assert.Equal(FindingResults.NotApplicable, For(measure, workItemId: 5, riskTier: "Level III", judged: ["d/c"]).Result);
        Assert.Equal(FindingResults.NotApplicable, For(measure, workItemId: 4, riskTier: "Level III", judged: ["e/c"]).Result);
        Assert.Equal("met", For(measure, workItemId: 4, riskTier: "Level III", judged: ["d/c"]).Result);
    }

    [Fact]
    public void Each_measure_gets_one_verdict_in_the_order_of_the_catalog()
    {
        var verdicts = MeasureEvaluation.Evaluate(
            [AtLeast90("a-first"), AtLeast90("b-second") with { Systems = [9] }, AtLeast90("c-third")],
            4, "Level II", new HashSet<string>(),
            [Provided("f1", "2026-11-10", null, ("a-first", 95m), ("c-third", 10m))], Today);

        Assert.Equal(
            [("a-first", "met"), ("b-second", "not applicable"), ("c-third", "not met")],
            verdicts.Select(verdict => (verdict.Measure.Id, verdict.Result)).ToArray());
    }

    // ---- What changed for a system when the measures changed (essential outcomes 6 and 6B) ----

    private static MeasureThen Then(Measure measure, bool applied = true) => new(measure.Id, measure.Fingerprint(), applied);

    private static MeasureChange Changed(IReadOnlyList<MeasureThen> then, IReadOnlyList<Measure> now, long workItemId = 4, params string[] judged) =>
        MeasureChanges.Between(then, now, workItemId, "Level II", judged.ToHashSet(StringComparer.Ordinal));

    [Fact]
    public void The_same_measures_are_no_change()
    {
        var change = Changed([Then(AtLeast90("a")), Then(AtLeast90("b"), applied: false)], [AtLeast90("a"), AtLeast90("b")]);

        Assert.True(change.IsEmpty);
        Assert.Equal((0, 0, 0), (change.Added.Count, change.Changed.Count, change.Retired.Count));
    }

    [Fact]
    public void A_new_measure_is_a_change_for_the_systems_it_is_for_and_for_no_other()
    {
        var forAll = AtLeast90("for-all");
        var forNine = AtLeast90("for-nine") with { Systems = [9] };
        var underAClause = AtLeast90("under-a-clause") with { Supports = "d/c" };

        Assert.Equal(["for-all"], Changed([], [forAll, forNine, underAClause]).Added.ToArray());
        Assert.Equal(["for-all", "for-nine"], Changed([], [forAll, forNine, underAClause], workItemId: 9).Added.ToArray());
        Assert.Equal(["for-all", "under-a-clause"], Changed([], [forAll, forNine, underAClause], judged: ["d/c"]).Added.ToArray());
    }

    [Fact]
    public void A_measure_that_names_a_clause_its_instrument_does_not_have_counts_as_for_the_system()
    {
        // It comes out as "unable to determine" at an assessment, so a person must see it.
        var wrong = AtLeast90("wrong-clause") with { Supports = "d/no-such-clause" };

        Assert.Equal(["wrong-clause"], Changed([], [wrong], judged: ["d/c"]).Added.ToArray());
    }

    [Fact]
    public void A_changed_measure_is_a_change_for_a_system_it_was_for_or_is_for_now()
    {
        var before = AtLeast90("accuracy");
        var stricter = before with { AtLeast = 95m };
        var narrowed = before with { Systems = [9] };

        // It was for the system and the threshold moved.
        Assert.Equal(["accuracy"], Changed([Then(before)], [stricter]).Changed.ToArray());
        // It was for the system and is no longer: the system was held to it, and that ended.
        Assert.Equal(["accuracy"], Changed([Then(before)], [narrowed]).Changed.ToArray());
        // It was not for the system and is now.
        Assert.Equal(["accuracy"], Changed([Then(narrowed, applied: false)], [before]).Changed.ToArray());
        // It was not for the system and still is not.
        Assert.True(Changed([Then(narrowed, applied: false)], [narrowed with { AtLeast = 95m }]).IsEmpty);
    }

    [Fact]
    public void A_measure_that_is_gone_is_a_change_for_a_system_it_was_for()
    {
        var kept = AtLeast90("kept");

        Assert.Equal(["gone"], Changed([Then(kept), Then(AtLeast90("gone"))], [kept]).Retired.ToArray());
        Assert.True(Changed([Then(kept), Then(AtLeast90("gone"), applied: false)], [kept]).IsEmpty);
    }

    [Fact]
    public void Each_list_of_a_change_is_in_the_order_of_the_ids_and_the_three_are_told_apart()
    {
        var change = Changed(
            [Then(AtLeast90("m-changed-2")), Then(AtLeast90("m-changed-1")), Then(AtLeast90("z-gone")), Then(AtLeast90("a-gone"))],
            [AtLeast90("m-changed-2") with { MaxAgeDays = 10 }, AtLeast90("m-changed-1") with { Title = "Another title" }, AtLeast90("n-new"), AtLeast90("b-new")]);

        Assert.Equal(["b-new", "n-new"], change.Added.ToArray());
        Assert.Equal(["m-changed-1", "m-changed-2"], change.Changed.ToArray());
        Assert.Equal(["a-gone", "z-gone"], change.Retired.ToArray());
        Assert.False(change.IsEmpty);
        Assert.Equal("2 new (b-new, n-new), 2 changed (m-changed-1, m-changed-2), 2 retired (a-gone, z-gone)", change.InWords());
    }

    [Fact]
    public void A_change_in_words_names_only_what_there_is_and_counts_a_long_list()
    {
        var many = Enumerable.Range(1, 7).Select(number => AtLeast90($"m-{number}")).ToArray();

        Assert.Equal("1 changed (accuracy)", Changed([Then(AtLeast90())], [AtLeast90() with { AtLeast = 95m }]).InWords());
        Assert.Equal("7 new (m-1, m-2, m-3, m-4, m-5 and 2 more)", Changed([], many).InWords());
        Assert.Equal("", Changed([], []).InWords());
    }

    [Fact]
    public void The_name_of_a_requirement_is_its_id_without_the_version()
    {
        Assert.Equal("directive-on-automated-decision-making/6-3-1", MeasureEvaluation.RequirementName("directive-on-automated-decision-making/6-3-1/v2"));
        Assert.Equal("ai-ethics/item-02", MeasureEvaluation.RequirementName("ai-ethics/item-02/v12"));
        Assert.Equal("no-version/here", MeasureEvaluation.RequirementName("no-version/here"));
        Assert.Equal("d/c/vx", MeasureEvaluation.RequirementName("d/c/vx"));
        Assert.Equal("d/v2", MeasureEvaluation.RequirementName("d/v2/v3"));
    }
}
