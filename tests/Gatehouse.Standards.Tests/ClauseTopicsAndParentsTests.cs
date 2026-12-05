using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// The review of 10 November on the two Treasury Board pages. The sub headings over the clauses
/// ("6.2 Transparency", "Peer review") sit in header elements and were in no chunk (R15). A
/// parent clause that is a full sentence, like "6.2.2 Providing notices prominently and in plain
/// language.", was only the first line of the clause under it and had no chunk of its own (R14).
/// And a chunk id held the page title and the section title, so a renamed section would have
/// changed every id under it (rule 6 of the knowledge base design).
/// </summary>
public class ClauseTopicsAndParentsTests
{
    private static readonly string Html =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea-page.html"));

    private const string Title = "Directive on Thoughtful Tea Brewing";
    private const string Introduction = "The head brewer, or any person named by the library, is responsible for:";

    private static IReadOnlyList<PolicySection> Clauses() => PolicyHtmlParser.Parse(Html, clausesAreRequirements: true);

    private static PolicySection Clause(string number) =>
        Assert.Single(Clauses(), section => section.HeadingPath[^1] == number);

    [Fact]
    public void A_clause_title_carries_the_sub_headings_above_it()
    {
        Assert.Equal([Title, "6. Requirements", "6.1 Timing", "6.1.1"], Clause("6.1.1").HeadingPath);
        Assert.Equal([Title, "6. Requirements", "6.2 Notice", "Telling the patron", "6.2.1"], Clause("6.2.1").HeadingPath);
        Assert.Equal([Title, "6. Requirements", "6.2 Notice", "Rented kettles", "6.2.3.2"], Clause("6.2.3.2").HeadingPath);
    }

    [Fact]
    public void A_sub_heading_ends_where_the_next_one_of_its_level_starts()
    {
        Assert.Equal([Title, "6. Requirements", "6.3 Records", "6.3.1"], Clause("6.3.1").HeadingPath);
    }

    [Fact]
    public void A_sub_heading_inside_a_clause_covers_that_clause_only()
    {
        Assert.Equal([Title, "7. Roles", "Planning", "Supplies", "7.1.1"], Clause("7.1.1").HeadingPath);
        Assert.Equal([Title, "7. Roles", "Planning", "Reporting", "7.1.2"], Clause("7.1.2").HeadingPath);
        Assert.Equal([Title, "7. Roles", "Oversight", "7.2.1"], Clause("7.2.1").HeadingPath);
    }

    [Fact]
    public void A_sub_heading_is_a_title_and_never_a_line_of_the_text()
    {
        Assert.All(Clauses(), section =>
        {
            Assert.DoesNotContain("Telling the patron\n", section.Body + "\n");
            Assert.DoesNotContain("Rented kettles", section.Body);
            Assert.DoesNotContain("Supplies", section.Body);
            Assert.DoesNotContain("Oversight", section.Body);
        });
        Assert.Equal("7.1 Branch heads are responsible for:\n7.1.2 Reporting the cups served each year.", Clause("7.1.2").Body);
    }

    [Fact]
    public void A_parent_clause_that_is_a_full_sentence_is_a_requirement_of_its_own()
    {
        var parent = Clause("6.2.2");

        Assert.Equal(Introduction + "\n6.2.2 Giving the notice in plain language.", parent.Body);
        Assert.Equal("cla6.2.2", parent.Anchor);
    }

    [Fact]
    public void A_full_sentence_is_not_repeated_in_front_of_the_clause_under_it()
    {
        var child = Clause("6.2.2.1");

        Assert.Equal(Introduction + "\n6.2.2.1 Following the library style guide.", child.Body);
        Assert.Equal("cla6.2.2.1", child.Anchor);
    }

    [Fact]
    public void A_parent_clause_that_ends_with_a_colon_goes_in_front_of_each_clause_under_it()
    {
        Assert.DoesNotContain(Clauses(), section => section.HeadingPath[^1] is "6.2.3" or "7.1" or "7.2");
        Assert.Equal(
            Introduction + "\n6.2.3 If the kettle is rented, ensuring that:\n6.2.3.1 The library keeps the right to inspect it.",
            Clause("6.2.3.1").Body);
    }

    [Fact]
    public void A_clause_knows_its_number_and_other_sections_have_none()
    {
        Assert.Equal("6.2.1", Clause("6.2.1").Clause);
        Assert.Equal("6.2.2", Clause("6.2.2").Clause);
        Assert.All(Clauses().Where(section => section.Anchor is "appA" or "cha5" or "tbl5"), section => Assert.Null(section.Clause));
    }

    [Fact]
    public void A_chunk_id_is_the_document_and_the_clause_number()
    {
        var chunks = Chunker.Chunk("Directive on Automated Decision-Making", "https://example.invalid/directive", Clauses());

        var notice = Assert.Single(chunks, chunk => chunk.Id == "directive-on-automated-decision-making/6-2-1/v1");
        Assert.Equal(Title + " > 6. Requirements > 6.2 Notice > Telling the patron > 6.2.1", notice.Title);
        Assert.Equal("https://example.invalid/directive#cla6.2.1", notice.SourceUrl);
        Assert.Contains(chunks, chunk => chunk.Id == "directive-on-automated-decision-making/6-2-2-1/v1");
        Assert.Contains(chunks, chunk => chunk.Id == "directive-on-automated-decision-making/3-1/v1");
        Assert.Equal(chunks.Count, chunks.Select(chunk => chunk.Id).Distinct().Count());
    }

    [Fact]
    public void A_section_without_a_clause_number_keeps_its_id_from_the_headings()
    {
        var chunks = Chunker.Chunk("Directive on Automated Decision-Making", "https://example.invalid/directive", Clauses());

        Assert.Contains(chunks, chunk =>
            chunk.Id == "directive-on-automated-decision-making/directive-on-thoughtful-tea-brewing-appendix-a-definitions-kettle/v1");
        Assert.Contains(chunks, chunk =>
            chunk.Id == "directive-on-automated-decision-making/directive-on-thoughtful-tea-brewing-5-scope-level-ii/v1");
    }

    [Fact]
    public void Read_by_heading_the_page_is_as_before_and_its_sub_headings_stay_out()
    {
        var requirements = Assert.Single(PolicyHtmlParser.Parse(Html), section => section.Anchor == "cha6");

        Assert.Equal([Title, "6. Requirements"], requirements.HeadingPath);
        Assert.Null(requirements.Clause);
        Assert.DoesNotContain("Rented kettles", requirements.Body);
        Assert.Contains("Giving the notice in plain language.", requirements.Body);
    }
}
