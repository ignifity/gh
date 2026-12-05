using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// Findings F12: the Treasury Board instruments are written as numbered clauses, and cut by
/// size one chunk held many obligations. With "split": "clauses" every numbered clause is its own
/// requirement, and every row of an impact level table; everything else stays as by heading.
/// </summary>
public class ClauseSplitTests
{
    private static readonly string Html =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea-clauses.html"));

    private const string Introduction = "The head brewer, or any person named by the library, is responsible for:";

    private static IReadOnlyList<PolicySection> Clauses() => PolicyHtmlParser.Parse(Html, clausesAreRequirements: true);

    private static PolicySection Clause(string number) =>
        Assert.Single(Clauses(), section => section.HeadingPath[^1] == number);

    [Fact]
    public void Off_the_requirements_are_one_section_exactly_as_before()
    {
        var requirements = Assert.Single(PolicyHtmlParser.Parse(Html), section => section.Anchor == "cha6");

        Assert.Equal(["Directive on Thoughtful Tea Brewing", "6. Requirements"], requirements.HeadingPath);
        Assert.Contains("6.1.1 Setting the steep time", requirements.Body);
        Assert.Contains("6.2.3 Giving it", requirements.Body);
    }

    [Fact]
    public void Every_leaf_clause_is_its_own_section_titled_by_its_number()
    {
        var numbers = Clauses()
            .Where(section => section.HeadingPath.Count == 3 && section.HeadingPath[1] == "6. Requirements")
            .Select(section => section.HeadingPath[^1])
            .ToArray();

        Assert.Equal(["6.1.1", "6.1.2.1", "6.1.2.2", "6.2.1", "6.2.2", "6.2.3"], numbers);
    }

    [Fact]
    public void A_clause_reads_whole_with_the_introduction_and_every_clause_above_it_in_front()
    {
        Assert.Equal(
            Introduction + "\n6.1 Timing\n6.1.1 Setting the steep time before the kettle boils.",
            Clause("6.1.1").Body);
        Assert.Equal(
            Introduction + "\n6.1 Timing\n6.1.2 Recording the steep, including:\n6.1.2.1 the leaf used; and",
            Clause("6.1.2.1").Body);
    }

    [Fact]
    public void A_clause_with_clauses_under_it_is_not_a_requirement_of_its_own()
    {
        Assert.DoesNotContain(Clauses(), section => section.HeadingPath[^1] is "6.1" or "6.1.2" or "6.2");
        Assert.DoesNotContain(Clauses(), section => section.Anchor == "cha6" && section.HeadingPath.Count == 2);
    }

    [Fact]
    public void A_number_glued_to_its_text_and_clauses_split_by_a_line_break_are_found()
    {
        Assert.EndsWith("\n6.2.1 Telling the patron that a timer took part in the brewing decision.", Clause("6.2.1").Body);
        Assert.EndsWith("\n6.2.2 Giving the notice in plain language.", Clause("6.2.2").Body);
        Assert.EndsWith("\n6.2.3 Giving it in both official languages.\nA note that belongs to clause 6.2.3.", Clause("6.2.3").Body);
        Assert.StartsWith(Introduction + "\n6.2 Notice\n", Clause("6.2.2").Body);
    }

    [Fact]
    public void A_clause_links_to_its_own_anchor_or_the_nearest_one_above_it()
    {
        Assert.Equal("sec6.1.1", Clause("6.1.1").Anchor);
        Assert.Equal("sec6.1.2", Clause("6.1.2.1").Anchor);
        Assert.Equal("cha6", Clause("6.2.1").Anchor);
    }

    [Fact]
    public void A_clause_of_another_numbered_section_is_split_the_same_way()
    {
        var consequence = Clause("7.1");

        Assert.Equal(["Directive on Thoughtful Tea Brewing", "7. Consequences", "7.1"], consequence.HeadingPath);
        Assert.Equal("7.1 A brewer who does not comply is asked to steep again.", consequence.Body);
    }

    [Fact]
    public void Each_row_of_a_table_without_clauses_is_its_own_section_with_its_cells_named()
    {
        var notice = Clause("Notice");

        Assert.Equal(["Directive on Thoughtful Tea Brewing", "Appendix C: Steeping requirements by level", "Notice"], notice.HeadingPath);
        Assert.Equal(
            "The requirements below apply by impact level.\nRequirement: Notice\nLevel I: None\n" +
            "Level II: At least one of: a card on the counter; a sign by the kettle",
            notice.Body);
        Assert.Equal("tblC", notice.Anchor);
        Assert.EndsWith("Level II: A person pours every cup.", Clause("Human in the loop").Body);
        Assert.Contains(Clauses(), section =>
            section.HeadingPath[^1] == "Appendix C: Steeping requirements by level" && section.Body == "Levels are set by the steeping assessment.");
    }

    [Fact]
    public void A_section_with_no_clause_and_no_table_keeps_exactly_its_by_heading_text()
    {
        static (string, string, string?)[] Keep(IEnumerable<PolicySection> sections) => sections
            .Where(section => section.Anchor is "appA" or "top")
            .Select(section => (string.Join(" > ", section.HeadingPath), section.Body, section.Anchor))
            .ToArray();

        var byHeading = Keep(PolicyHtmlParser.Parse(Html));

        Assert.Equal(2, byHeading.Length);
        Assert.Equal(byHeading, Keep(Clauses()));
        Assert.Contains(byHeading, section => section.Item2 == "Steep: the time leaves spend in water.\nKettle: electric or stovetop");
    }

    [Fact]
    public void Chunk_ids_are_the_clause_number_and_never_repeat()
    {
        var chunks = Chunker.Chunk("Directive on Automated Decision-Making", "https://example.invalid/directive", Clauses());

        Assert.Contains(chunks, chunk =>
            chunk.Id == "directive-on-automated-decision-making/6-1-2-1/v1"
            && chunk.Title == "Directive on Thoughtful Tea Brewing > 6. Requirements > 6.1.2.1"
            && chunk.SourceUrl == "https://example.invalid/directive#sec6.1.2");
        Assert.Contains(chunks, chunk =>
            chunk.Id == "directive-on-automated-decision-making/directive-on-thoughtful-tea-brewing-appendix-c-steeping-requirements-by-level-notice/v1");
        Assert.Equal(chunks.Count, chunks.Select(chunk => chunk.Id).Distinct().Count());
    }

    [Fact]
    public void A_section_where_a_number_repeats_stays_as_by_heading_instead_of_stopping_the_run()
    {
        const string Page = """
            <html><body><main>
            <h1 id="top">Directive on Thoughtful Tea Brewing</h1>
            <h2 id="cha5">5. Roles</h2>
            <p>5.1 The head brewer sets the steep.</p>
            <p>5.2 The patron tastes the cup.</p>
            <p>5.1 The head brewer sets the steep, as amended.</p>
            <h2 id="cha6">6. Records</h2>
            <p>6.1 Keep the steep log.</p>
            </main></body></html>
            """;

        var sections = PolicyHtmlParser.Parse(Page, clausesAreRequirements: true);

        var roles = Assert.Single(sections, section => section.Anchor == "cha5");
        Assert.Equal(["Directive on Thoughtful Tea Brewing", "5. Roles"], roles.HeadingPath);
        Assert.Contains("5.2 The patron tastes the cup.", roles.Body);
        Assert.Single(sections, section => section.HeadingPath[^1] == "6.1");
    }

    [Fact]
    public void A_page_is_split_by_list_items_or_by_clauses_not_both()
    {
        Assert.Throws<ArgumentException>(() => PolicyHtmlParser.Parse(Html, listItemsAreRequirements: true, clausesAreRequirements: true));
    }
}
