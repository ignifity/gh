using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// A heading below the fourth level (11 Nov 2026). A page is cut into sections at its h1 to h4
/// headings. The Government's guide on the scope of the Directive puts its lists under h5
/// headings: "In scope" and "Out of scope", "Full automation" and "Partial automation". The
/// parser read neither the heading nor anything in its place, so two lists with opposite
/// meanings ran together as one. Such a heading is now a line of the text under the heading
/// above it. It still names no section, so no chunk id depends on it.
/// </summary>
public class LowerHeadingsTests
{
    // An invented page in the shape of a page of guidance. No Crown text.
    private const string Page =
        """
        <html lang="en"><body><main>
          <h1>Guide on the Scope of Thoughtful Tea Brewing</h1>
          <h2>Key elements</h2>
          <h3>Examples of brewing that is in or out of scope</h3>
          <h5 id="in">In scope</h5>
          <ul><li>Steeping leaves for a guest</li><li>Recommending a blend to the host</li></ul>
          <h5>Out of scope</h5>
          <ul><li>Boiling water for cleaning</li></ul>
          <h4>When the guide applies</h4>
          <p>It applies when a guest is served.</p>
          <h6>Full service</h6>
          <p>The pot is poured without the host.</p>
          <h6>Partial service</h6>
          <p>The host pours.</p>
          <h2>Contact</h2>
          <p>Write to the tea desk.</p>
        </main></body></html>
        """;

    private const string Title = "Guide on the Scope of Thoughtful Tea Brewing";

    [Fact]
    public void A_heading_below_the_fourth_level_is_a_line_of_the_text_under_the_heading_above_it()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        var examples = Assert.Single(sections, section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");
        Assert.Equal(
            "In scope\nSteeping leaves for a guest\nRecommending a blend to the host\nOut of scope\nBoiling water for cleaning",
            examples.Body);

        var applies = Assert.Single(sections, section => section.HeadingPath[^1] == "When the guide applies");
        Assert.Equal(
            "It applies when a guest is served.\nFull service\nThe pot is poured without the host.\nPartial service\nThe host pours.",
            applies.Body);
    }

    [Fact]
    public void It_names_no_section_so_no_chunk_id_depends_on_it()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        Assert.Equal(
            [
                [Title, "Key elements", "Examples of brewing that is in or out of scope"],
                [Title, "Key elements", "Examples of brewing that is in or out of scope", "When the guide applies"],
                [Title, "Contact"],
            ],
            sections.Select(section => section.HeadingPath.ToArray()).ToArray());
        var ids = Chunker.Chunk("Tea Guide", "https://standards.invalid/tea", sections).Select(chunk => chunk.Id).ToArray();
        Assert.Equal(3, ids.Length);
        Assert.All(ids, id => Assert.DoesNotContain("in-scope", id.Replace("in-or-out-of-scope", "", StringComparison.Ordinal)));
        Assert.All(ids, id => Assert.DoesNotContain("full-service", id));
    }

    [Fact]
    public void The_section_keeps_the_anchor_of_its_own_heading_and_not_the_one_of_a_lower_heading()
    {
        var withAnchors = Page.Replace("<h3>Examples of brewing", "<h3 id=\"examples\">Examples of brewing", StringComparison.Ordinal);

        var examples = Assert.Single(PolicyHtmlParser.Parse(withAnchors), section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");

        Assert.Equal("examples", examples.Anchor);
    }

    [Fact]
    public void A_page_cut_by_clause_reads_a_lower_heading_the_same_way_outside_its_clauses()
    {
        var byClause = PolicyHtmlParser.Parse(Page, clausesAreRequirements: true);

        var examples = Assert.Single(byClause, section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");
        Assert.StartsWith("In scope\nSteeping leaves for a guest", examples.Body);
        Assert.Contains("\nOut of scope\nBoiling water for cleaning", examples.Body);
    }

    [Fact]
    public void A_page_without_lower_headings_is_read_as_before()
    {
        var plain = Page
            .Replace("<h5 id=\"in\">In scope</h5>", "", StringComparison.Ordinal)
            .Replace("<h5>Out of scope</h5>", "", StringComparison.Ordinal)
            .Replace("<h6>Full service</h6>", "", StringComparison.Ordinal)
            .Replace("<h6>Partial service</h6>", "", StringComparison.Ordinal);

        var sections = PolicyHtmlParser.Parse(plain);

        Assert.Equal(
            "Steeping leaves for a guest\nRecommending a blend to the host\nBoiling water for cleaning",
            sections.Single(section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope").Body);
    }

    [Fact]
    public void A_lower_heading_inside_a_cell_or_a_list_item_is_read_with_that_block_and_not_twice()
    {
        const string page =
            """
            <html lang="en"><body><main>
              <h1>Guide</h1>
              <h2>Table</h2>
              <table><tr><td><h5>Green</h5><p>Two minutes.</p></td></tr></table>
              <ul><li><h6>Black</h6>Four minutes.</li></ul>
            </main></body></html>
            """;

        var section = Assert.Single(PolicyHtmlParser.Parse(page));

        Assert.Equal(1, section.Body.Split("Green").Length - 1);
        Assert.Equal(1, section.Body.Split("Black").Length - 1);
    }
}
