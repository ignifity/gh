using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// The review of 10 November, on the pages the indexer stored that day. The definitions of the
/// two Treasury Board instruments were in no chunk (R2): they are a term list, and term lists
/// were not read. A page's side bar and its footer became requirements (R26). A paragraph inside
/// a table cell or a quotation was read twice (R24). Every test runs both ways a page is read,
/// by heading and by clause, where both apply.
/// </summary>
public class PageFurnitureAndDefinitionsTests
{
    private static readonly string Html =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea-page.html"));

    private const string Title = "Directive on Thoughtful Tea Brewing";

    private static IReadOnlyList<PolicySection>[] BothWays() =>
        [PolicyHtmlParser.Parse(Html), PolicyHtmlParser.Parse(Html, clausesAreRequirements: true)];

    [Fact]
    public void Each_defined_term_is_its_own_section_titled_by_the_term()
    {
        Assert.All(BothWays(), sections =>
        {
            var steep = Assert.Single(sections, section => section.HeadingPath[^1] == "steep");

            Assert.Equal([Title, "Appendix A: Definitions", "steep"], steep.HeadingPath);
            Assert.Equal("steep: The time leaves spend in water.", steep.Body);
            Assert.Equal("appA", steep.Anchor);
        });
    }

    [Fact]
    public void A_term_keeps_the_other_language_in_its_text_and_not_in_its_title()
    {
        Assert.All(BothWays(), sections =>
        {
            var kettle = Assert.Single(sections, section => section.HeadingPath[^1] == "kettle");

            Assert.Equal("kettle (bouilloire): A vessel that heats water. Electric or stovetop.", kettle.Body);
        });
    }

    [Fact]
    public void A_definition_with_a_paragraph_and_a_list_inside_reads_as_one_text()
    {
        Assert.All(BothWays(), sections =>
        {
            var timer = Assert.Single(sections, section => section.HeadingPath[^1] == "timer");

            Assert.Equal("timer (minuterie): A device that counts the steep. It never decides alone.", timer.Body);
        });
    }

    [Fact]
    public void A_definition_is_read_once_and_its_heading_keeps_no_text_of_its_own()
    {
        Assert.All(BothWays(), sections =>
        {
            Assert.Single(sections, section => section.Body.Contains("The time leaves spend in water."));
            Assert.Single(sections, section => section.Body.Contains("It never decides alone."));
            Assert.DoesNotContain(sections, section => section.HeadingPath[^1] == "Appendix A: Definitions");
        });
    }

    [Fact]
    public void The_side_bar_never_reaches_a_section()
    {
        Assert.All(BothWays(), sections =>
        {
            Assert.DoesNotContain(sections, section => section.HeadingPath.Contains("Supporting tools") || section.HeadingPath.Contains("Hierarchy"));
            Assert.DoesNotContain(sections, section => section.Body.Contains("Steeping calculator") || section.Body.Contains("Policy on Hot Drinks"));
        });
    }

    [Fact]
    public void The_copyright_line_and_the_page_details_never_reach_a_section()
    {
        Assert.All(BothWays(), sections =>
        {
            Assert.DoesNotContain(sections, section =>
                section.Body.Contains('©') || section.Body.Contains("ISBN") || section.Body.Contains("Date modified") || section.Body.Contains("2026-01-01"));
            Assert.DoesNotContain(sections, section => section.HeadingPath[^1] == "Date modified:");
        });
    }

    [Fact]
    public void A_paragraph_inside_a_cell_or_a_quotation_is_read_once()
    {
        var scope = Assert.Single(PolicyHtmlParser.Parse(Html), section => section.Anchor == "cha5");

        Assert.Equal(
            "This directive uses the library's definition of a steep:\n" +
            "the time leaves spend in water. A steep ends when the leaves are lifted.\n" +
            "Level\nCups a day\nLevel I\n10\nLevel II\n10; or more on market days",
            scope.Body);
    }

    [Fact]
    public void The_numbered_clause_beside_the_definitions_is_still_its_own_requirement()
    {
        var clause = Assert.Single(
            PolicyHtmlParser.Parse(Html, clausesAreRequirements: true), section => section.HeadingPath[^1] == "3.1");

        Assert.Equal("3.1 Definitions to be used in the interpretation of this directive are listed in Appendix A.", clause.Body);
    }

    [Fact]
    public void A_term_that_repeats_keeps_the_list_as_text_instead_of_stopping_the_run()
    {
        const string Page = """
            <html lang="en"><body><main>
            <h1 id="top">Directive on Thoughtful Tea Brewing</h1>
            <h2 id="appA">Appendix A: Definitions</h2>
            <dl>
              <dt>steep</dt><dd>The time leaves spend in water.</dd>
              <dt>steep</dt><dd>Also, a slope too sharp for a tea trolley.</dd>
            </dl>
            </main></body></html>
            """;

        var definitions = Assert.Single(PolicyHtmlParser.Parse(Page), section => section.Anchor == "appA");

        Assert.Equal([Title, "Appendix A: Definitions"], definitions.HeadingPath);
        Assert.Equal(
            "steep: The time leaves spend in water.\nsteep: Also, a slope too sharp for a tea trolley.",
            definitions.Body);
    }

    [Fact]
    public void Each_definition_gets_its_own_chunk_id()
    {
        var chunks = Chunker.Chunk(
            "Directive on Automated Decision-Making", "https://example.invalid/directive",
            PolicyHtmlParser.Parse(Html, clausesAreRequirements: true));

        var kettle = Assert.Single(chunks, chunk => chunk.Title == Title + " > Appendix A: Definitions > kettle");
        Assert.Equal("https://example.invalid/directive#appA", kettle.SourceUrl);
        Assert.Equal(chunks.Count, chunks.Select(chunk => chunk.Id).Distinct().Count());
    }
}
