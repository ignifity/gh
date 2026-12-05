using Gatehouse.Standards;
using HtmlAgilityPack;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// The title of a panel (11 Nov 2026). A page read by heading loses its header elements, as it
/// always did. The Government's guide on the scope of the Directive puts its examples in two
/// panels, "In scope" and "Out of scope", and the title of each is a heading of level five
/// inside a header. With the headers gone, the two lists were published as one list, with
/// nothing to say where the first ends. A header that holds nothing but headings below the
/// fourth level now stays, and its heading is a line of the text. Every other header is dropped
/// as before, so no section and no id of the five instruments changes.
/// </summary>
public class PanelTitleTests
{
    // An invented page in the shape of a page of guidance with panels. No Crown text.
    private const string Page =
        """
        <html lang="en"><body>
        <header><h5>Tea Service of the Realm</h5><nav><a href="/">Home</a></nav></header>
        <main>
          <h1>Guide on the Scope of Thoughtful Tea Brewing</h1>
          <section>
            <h2>Key elements</h2>
            <section>
              <header><h3 id="serving">Serving</h3></header>
              <p>The pot is poured at the table.</p>
              <header><p><strong>Kinds of tea</strong></p></header>
              <p>Green and black.</p>
              <header><h6>A note</h6><p>With a paragraph beside the heading.</p></header>
              <p>Milk goes in last.</p>
            </section>
            <section>
              <h3 id="examples">Examples of brewing that is in or out of scope</h3>
              <section class="panel panel-primary">
                <header class="panel-heading"> <h5 class="panel-title">In scope</h5> </header>
                <div class="panel-body"><ul><li>Steeping leaves for a guest</li><li>Recommending a blend to the host</li></ul></div>
              </section>
              <section class="panel panel-primary">
                <header class="panel-heading">
                  <h5 class="panel-title">Out of scope</h5>
                </header>
                <div class="panel-body"><ul><li>Boiling water for cleaning</li></ul></div>
              </section>
            </section>
          </section>
        </main>
        <footer><h5>In scope of the footer</h5></footer>
        </body></html>
        """;

    private const string Title = "Guide on the Scope of Thoughtful Tea Brewing";

    [Fact]
    public void The_title_of_a_panel_is_a_line_of_the_text_before_the_list_it_names()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        var examples = Assert.Single(sections, section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");
        Assert.Equal(
            "In scope\nSteeping leaves for a guest\nRecommending a blend to the host\nOut of scope\nBoiling water for cleaning",
            examples.Body);
        Assert.Equal("examples", examples.Anchor);
    }

    [Fact]
    public void A_header_that_holds_a_section_heading_or_a_paragraph_is_dropped_as_it_always_was()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        // "Serving" is a heading inside a header: by heading the page loses it, so its text
        // stays under "Key elements", and so do the lines after the two other headers.
        Assert.DoesNotContain(sections, section => section.HeadingPath.Contains("Serving"));
        var key = Assert.Single(sections, section => section.HeadingPath[^1] == "Key elements");
        Assert.Equal("The pot is poured at the table.\nGreen and black.\nMilk goes in last.", key.Body);
    }

    [Fact]
    public void The_sections_and_their_ids_are_the_ones_the_page_gave_before()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        Assert.Equal(
            [
                [Title, "Key elements"],
                [Title, "Key elements", "Examples of brewing that is in or out of scope"],
            ],
            sections.Select(section => section.HeadingPath.ToArray()).ToArray());
        var ids = Chunker.Chunk("Tea Guide", "https://standards.invalid/tea", sections).Select(chunk => chunk.Id).ToArray();
        Assert.Equal(2, ids.Length);
        Assert.All(ids, id => Assert.DoesNotContain("out-of-scope", id.Replace("in-or-out-of-scope", "", StringComparison.Ordinal)));
    }

    [Fact]
    public void The_header_and_the_footer_of_the_site_are_never_part_of_the_page()
    {
        var all = string.Join("\n", PolicyHtmlParser.Parse(Page).Select(section => section.Body));

        Assert.DoesNotContain("Tea Service of the Realm", all);
        Assert.DoesNotContain("footer", all);
    }

    [Fact]
    public void A_page_without_a_main_element_keeps_the_title_of_a_panel_and_loses_the_header_of_the_site()
    {
        var withoutMain = Page.Replace("<main>", "<div>", StringComparison.Ordinal).Replace("</main>", "</div>", StringComparison.Ordinal);

        var sections = PolicyHtmlParser.Parse(withoutMain);

        var examples = Assert.Single(sections, section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");
        Assert.StartsWith("In scope\nSteeping leaves for a guest", examples.Body);
        // The header of the site holds a heading and a navigation: it is no panel title.
        Assert.DoesNotContain("Tea Service of the Realm", string.Join("\n", sections.Select(section => section.Body)));
    }

    [Fact]
    public void A_page_cut_by_clause_reads_the_title_of_a_panel_the_same_way_outside_its_clauses()
    {
        var byClause = PolicyHtmlParser.Parse(Page, clausesAreRequirements: true);

        var examples = Assert.Single(byClause, section => section.HeadingPath[^1] == "Examples of brewing that is in or out of scope");
        Assert.StartsWith("In scope\nSteeping leaves for a guest", examples.Body);
        Assert.Contains("\nOut of scope\nBoiling water for cleaning", examples.Body);
    }

    [Theory]
    [InlineData("""<header class="panel-heading"> <h5 class="panel-title">In scope</h5> </header>""", true)]
    [InlineData("""<header><h6>Out of scope</h6></header>""", true)]
    [InlineData("""<header><h5>One</h5><h6>Two</h6></header>""", true)]
    [InlineData("""<header><h5>In <em>scope</em></h5></header>""", true)]
    [InlineData("""<header>&nbsp;<h5>In scope</h5>&nbsp;</header>""", true)]
    [InlineData("""<header><h4>A section heading</h4></header>""", false)]
    [InlineData("""<header><h3>6.2 Transparency</h3></header>""", false)]
    [InlineData("""<header><p><strong>Governance</strong></p></header>""", false)]
    [InlineData("""<header><h5>In scope</h5><p>and a paragraph</p></header>""", false)]
    [InlineData("""<header><h3>Heading</h3><h5>and a lower one</h5></header>""", false)]
    [InlineData("""<header>In scope <h5>with words beside it</h5></header>""", false)]
    [InlineData("""<header><div><h5>In scope</h5></div></header>""", false)]
    [InlineData("""<header>Only words</header>""", false)]
    [InlineData("""<header></header>""", false)]
    public void A_panel_title_is_a_header_that_holds_nothing_but_headings_below_the_fourth_level(string markup, bool expected)
    {
        var document = new HtmlDocument();
        document.LoadHtml(markup);

        Assert.Equal(expected, PolicyHtmlParser.IsPanelTitle(document.DocumentNode.SelectSingleNode("//header")));
    }
}
