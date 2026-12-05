using System.Text.Json.Nodes;
using Gatehouse.Core;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

public class PolicyHtmlParserTests
{
    private static readonly string Html =
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea.html"));

    [Fact]
    public void Sections_follow_the_heading_structure_and_keep_anchors()
    {
        var sections = PolicyHtmlParser.Parse(Html);

        var transparency = Assert.Single(sections, s => s.Anchor == "transparency");
        Assert.Equal(["Directive on Thoughtful Tea Brewing", "6. Requirements", "6.2 Transparency"],
            transparency.HeadingPath);
        Assert.Contains("timer was involved", transparency.Body);
        Assert.Contains("both official languages", transparency.Body);
    }

    [Fact]
    public void Navigation_header_and_footer_never_reach_a_section()
    {
        var all = string.Join("\n", PolicyHtmlParser.Parse(Html).Select(s => s.Body));

        Assert.DoesNotContain("Home", all);
        Assert.DoesNotContain("Government of Tamarack", all);
        Assert.DoesNotContain("Date modified", all);
    }

    [Fact]
    public void A_sibling_heading_replaces_its_sibling_in_the_path()
    {
        var sections = PolicyHtmlParser.Parse(Html);

        var recourse = Assert.Single(sections, s => s.Anchor == "recourse");
        Assert.DoesNotContain("6.2 Transparency", recourse.HeadingPath);
        Assert.DoesNotContain("6.3 Human oversight", recourse.HeadingPath);
    }
}

public class ChunkerTests
{
    private static IReadOnlyList<StandardsChunk> ChunkFixture() => Chunker.Chunk(
        "Directive on Automated Decision-Making",
        "https://example.invalid/directive",
        PolicyHtmlParser.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "directive-tea.html"))));

    [Fact]
    public void Ids_are_stable_slugs_with_the_version()
    {
        var chunks = ChunkFixture();

        var transparency = Assert.Single(chunks, c => c.SourceUrl.EndsWith("#transparency", StringComparison.Ordinal));
        Assert.Equal(
            "directive-on-automated-decision-making/directive-on-thoughtful-tea-brewing-6-requirements-6-2-transparency/v1",
            transparency.Id);
        Assert.Equal(1, transparency.Version);
    }

    [Fact]
    public void Chunking_twice_gives_identical_ids()
    {
        var first = ChunkFixture().Select(c => c.Id).ToArray();
        var second = ChunkFixture().Select(c => c.Id).ToArray();

        Assert.Equal(first, second);
    }

    [Fact]
    public void Every_requirement_keeps_its_own_chunk_however_short()
    {
        var chunks = ChunkFixture();

        // A short clause is still one obligation; a finding must cite exactly it. The
        // first CI run of this project caught a merge rule collapsing 6.2 to 6.5 into
        // one chunk, so this test pins the rule: no merging, ever.
        foreach (var heading in new[] { "6.2 Transparency", "6.3 Human oversight", "6.4 Recourse", "6.5 Records", "7. Consequences" })
        {
            var chunk = Assert.Single(chunks, c => c.Title.EndsWith(heading, StringComparison.Ordinal));
            Assert.DoesNotContain(" > 6.", chunk.Body);
        }
        Assert.Contains("Keep the steep log.",
            Assert.Single(chunks, c => c.Title.EndsWith("6.5 Records", StringComparison.Ordinal)).Body);
    }

    [Fact]
    public void A_long_section_splits_on_paragraphs_with_part_titles()
    {
        var sections = new[]
        {
            new PolicySection(["Doc", "Appendix"],
                string.Join("\n", Enumerable.Repeat(new string('x', 900), 6)), "appendix"),
        };

        var chunks = Chunker.Chunk("AI ethics", "https://example.invalid/e", sections);

        Assert.True(chunks.Count >= 2);
        Assert.All(chunks, c => Assert.True(c.Body.Length <= Chunker.SplitAboveChars));
        Assert.Contains("(part 1 of", chunks[0].Title);
        Assert.EndsWith("-part1/v1", chunks[0].Id);
    }
}

public class ManifestTests
{
    private static string Repository() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json"));

    /// <summary>The manifest of the repository with one more document after the last one. The
    /// list of documents is the first list of the file at that depth, so its end is the first
    /// such bracket: a list of retired documents after it is left as it is.</summary>
    private static string WithOneMore(string name, string url = "https://www.canada.ca/en/one-more.html")
    {
        var json = Repository();
        var documents = json.IndexOf("\"documents\": [", StringComparison.Ordinal);
        var retired = json.IndexOf("\"retired\": [", StringComparison.Ordinal);
        Assert.True(documents > 0 && (retired < 0 || retired > documents));
        var end = json.IndexOf("\n  ]", StringComparison.Ordinal);
        Assert.True(end > documents);
        return json[..end] + ",\n    { \"name\": \"" + name + "\", \"url\": \"" + url + "\", \"type\": \"guideline\" }" + json[end..];
    }

    /// <summary>The manifest of the repository, or the one given, with one more entry in its
    /// list of retired documents. The entry is written as its JSON.</summary>
    private static string WithRetired(string entry, string? json = null)
    {
        var root = JsonNode.Parse(json ?? Repository())!.AsObject();
        if (root["retired"] is not JsonArray list)
        {
            list = [];
            root["retired"] = list;
        }

        list.Add(JsonNode.Parse(entry));
        return root.ToJsonString();
    }

    /// <summary>The manifest of the repository without one of its documents.</summary>
    private static string Without(string name)
    {
        var root = JsonNode.Parse(Repository())!.AsObject();
        var documents = root["documents"]!.AsArray();
        documents.Remove(documents.Single(document => document!["name"]!.GetValue<string>() == name));
        return root.ToJsonString();
    }

    private const string Tea = "Guide on Thoughtful Tea Brewing";

    [Fact]
    public void The_repository_manifest_loads_and_holds_the_five_documents_of_the_challenge_notice()
    {
        var manifest = Manifest.Load(Repository());

        Assert.All(AssessmentScope.Mandatory, name => Assert.Contains(manifest.Documents, document => document.Name == name));
        Assert.All(manifest.Documents, d => Assert.StartsWith("https://", d.Url));
    }

    [Theory]
    [InlineData("AI Ethics Framework")]
    [InlineData("AI Ethics")]
    public void A_manifest_without_one_of_the_five_minimum_documents_is_refused_naming_it(string renamedTo)
    {
        // A renamed document is one that is missing, also when only the case of a letter changed:
        // the name is the token the cards and the retrieval filter use, so the drift must be loud.
        var error = Assert.Throws<InvalidOperationException>(
            () => Manifest.Load(Repository().Replace("\"AI ethics\"", "\"" + renamedTo + "\"")));

        Assert.Equal(
            "The manifest must hold the five documents of the challenge notice, which every system is assessed against. It lacks: AI ethics.",
            error.Message);
    }

    [Fact]
    public void A_document_beside_the_five_is_accepted()
    {
        // Essential outcome 4B: the organization adds a framework by adding it here, with no
        // change to the code. The five stay the floor.
        var manifest = Manifest.Load(WithOneMore("Guide on the use of generative AI"));

        Assert.Equal(Manifest.Load(Repository()).Documents.Count + 1, manifest.Documents.Count);
        var added = manifest.Documents[^1];
        Assert.Equal(("Guide on the use of generative AI", "https://www.canada.ca/en/one-more.html", "guideline"), (added.Name, added.Url, added.Type));
    }

    [Theory]
    [InlineData("AI ethics", "\"AI ethics\" is listed twice")]
    [InlineData("ai ETHICS", "\"ai ETHICS\" and \"AI ethics\" differ only by case")]
    [InlineData("AI-ethics", "\"AI-ethics\" and \"AI ethics\" give the same id \"ai-ethics\"")]
    [InlineData("Guide; with a semicolon", "\"Guide; with a semicolon\" holds a semicolon")]
    [InlineData(" Guide with a space before", "\" Guide with a space before\" begins or ends with a space")]
    [InlineData("", "a document has no name")]
    public void A_name_that_a_card_could_not_name_alone_is_refused(string name, string says)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithOneMore(name)));

        Assert.Contains(says, error.Message);
    }

    [Fact]
    public void A_document_beside_the_five_is_held_to_the_same_rules_as_the_five()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => Manifest.Load(WithOneMore("Guide on the use of generative AI", "http://www.canada.ca/en/one-more.html")));

        Assert.Equal("Guide on the use of generative AI: url must be https.", error.Message);
    }

    // ---- A document the organization retired (essential outcome 4A; 13 Nov 2026) ----

    [Fact]
    public void A_retired_document_is_read_with_its_day_its_reason_and_what_took_its_place()
    {
        var manifest = Manifest.Load(WithRetired(
            $$"""{ "name": "{{Tea}}", "on": "2026-11-13", "why": "A newer guide took its place.", "replacedBy": "AI Strategy" }"""));

        var retired = manifest.Retired![^1];
        Assert.Equal((Tea, "2026-11-13", "A newer guide took its place.", "AI Strategy"), (retired.Name, retired.On, retired.Why, retired.ReplacedBy));
        Assert.DoesNotContain(manifest.Documents, document => document.Name == Tea);
        Assert.Equal(Manifest.Load(Repository()).Documents.Count, manifest.Documents.Count);
    }

    [Fact]
    public void A_retired_document_need_not_say_what_took_its_place()
    {
        var manifest = Manifest.Load(WithRetired($$"""{ "name": "{{Tea}}", "on": "2026-11-13", "why": "No system uses it." }"""));

        Assert.Null(manifest.Retired![^1].ReplacedBy);
    }

    [Theory]
    [InlineData("""{ "on": "2026-11-13", "why": "No system uses it." }""", "a retired document has no name")]
    [InlineData("""{ "name": "", "on": "2026-11-13", "why": "No system uses it." }""", "a retired document has no name")]
    [InlineData("""{ "name": "AI Strategy", "on": "2026-11-13", "why": "No system uses it." }""",
        "\"AI Strategy\" is listed as a document and as retired. To retire it, take it out of the documents.")]
    [InlineData("""{ "name": "AI-Strategy", "on": "2026-11-13", "why": "No system uses it." }""",
        "the retired \"AI-Strategy\" and \"AI Strategy\" give the same id \"ai-strategy\" to their chunks. A document that takes the place of a retired one needs a name of its own.")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "why": "No system uses it." }""",
        "Guide on Thoughtful Tea Brewing: \"on\" is the day the document was retired, written like 2026-11-13.")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "13 November 2026", "why": "No system uses it." }""", "\"on\" is the day")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-31", "why": "No system uses it." }""", "\"on\" is the day")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-1-3", "why": "No system uses it." }""", "\"on\" is the day")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13T10:00:00Z", "why": "No system uses it." }""", "\"on\" is the day")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13" }""",
        "Guide on Thoughtful Tea Brewing: \"why\" says why the document was retired. It cannot be empty.")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13", "why": "  " }""", "\"why\" says why")]
    [InlineData("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13", "why": "A newer guide.", "replacedBy": "Guide on Tea 2027" }""",
        "Guide on Thoughtful Tea Brewing: \"replacedBy\" names \"Guide on Tea 2027\", which is not a document of the manifest.")]
    public void A_retired_document_that_does_not_say_what_it_must_is_refused(string entry, string says)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithRetired(entry)));

        Assert.Contains(says, error.Message);
    }

    [Fact]
    public void A_document_cannot_be_retired_twice_or_be_its_own_replacement()
    {
        const string Entry = """{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13", "why": "No system uses it." }""";

        var twice = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithRetired(Entry, WithRetired(Entry))));
        Assert.Contains($"\"{Tea}\" is listed as retired twice", twice.Message);

        var itself = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithRetired(
            $$"""{ "name": "{{Tea}}", "on": "2026-11-13", "why": "A newer guide.", "replacedBy": "{{Tea}}" }""")));
        Assert.Contains("which is not a document of the manifest", itself.Message);
    }

    [Fact]
    public void Two_retired_documents_cannot_give_the_same_id_to_their_chunks()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithRetired(
            """{ "name": "Guide on Thoughtful Tea-Brewing", "on": "2026-11-14", "why": "No system uses it." }""",
            WithRetired("""{ "name": "Guide on Thoughtful Tea Brewing", "on": "2026-11-13", "why": "No system uses it." }"""))));

        Assert.Contains("give the same id \"guide-on-thoughtful-tea-brewing\"", error.Message);
    }

    [Fact]
    public void A_document_of_the_five_cannot_be_retired()
    {
        // The five of the challenge notice are the floor. Taking one out of the documents and
        // listing it as retired is refused, and the reason says that the floor cannot be retired.
        var error = Assert.Throws<InvalidOperationException>(() => Manifest.Load(WithRetired(
            """{ "name": "AI ethics", "on": "2026-11-13", "why": "We no longer want it." }""", Without("AI ethics"))));

        Assert.Equal(
            "The manifest must hold the five documents of the challenge notice, which every system is assessed against. " +
            "It lacks: AI ethics. A document of the five cannot be retired.",
            error.Message);
    }

    [Fact]
    public void The_retired_documents_of_the_repository_are_none_of_its_documents()
    {
        // Whatever the organization has retired by now: the manifest of the repository loads
        // (above), and no name is in both of its lists.
        var manifest = Manifest.Load(Repository());

        Assert.All(manifest.Retired ?? [], retired => Assert.DoesNotContain(manifest.Documents, document => document.Name == retired.Name));
    }
}

public class StandardsSnapshotTests
{
    [Fact]
    public void The_same_set_gives_the_same_id_in_any_order()
    {
        var forward = StandardsSnapshot.ComputeId([("a/1/v1", 1), ("b/2/v1", 1)]);
        var backward = StandardsSnapshot.ComputeId([("b/2/v1", 1), ("a/1/v1", 1)]);

        Assert.Equal(forward, backward);
        Assert.StartsWith("snap-", forward);
        Assert.Equal("snap-".Length + 16, forward.Length);
    }

    [Fact]
    public void A_version_bump_changes_the_id()
    {
        var before = StandardsSnapshot.ComputeId([("a/1/v1", 1), ("b/2/v1", 1)]);
        var after = StandardsSnapshot.ComputeId([("a/1/v1", 2), ("b/2/v1", 1)]);

        Assert.NotEqual(before, after);
    }

    [Fact]
    public void An_empty_snapshot_is_refused()
    {
        Assert.Throws<ArgumentException>(() => StandardsSnapshot.ComputeId([]));
    }
}

public class ManifestPageTests
{
    private static string Repository() =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json"));

    [Fact]
    public void AI_ethics_lists_its_principles_page_one_requirement_per_item()
    {
        var ethics = Manifest.Load(Repository()).Documents.Single(d => d.Name == "AI ethics");

        Assert.NotNull(ethics.Pages);
        var principles = Assert.Single(ethics.Pages!, page => page.Url.EndsWith("/ai-ethics-responsibilities/principles.html", StringComparison.Ordinal));
        Assert.True(principles.ListItemsAreRequirements);
        Assert.All(ethics.Pages!, page => Assert.StartsWith("https://", page.Url));
    }

    [Fact]
    public void A_page_that_is_not_https_is_refused()
    {
        var json = Repository().Replace(
            "\"url\": \"https://www.canada.ca/en/government/system/digital-government/digital-government-innovations/guide-departmental-ai-responsibilities.html\"",
            "\"url\": \"http://www.canada.ca/en/government/system/digital-government/digital-government-innovations/guide-departmental-ai-responsibilities.html\"");

        Assert.Throws<InvalidOperationException>(() => Manifest.Load(json));
    }

    [Fact]
    public void The_two_numbered_instruments_split_by_clause_and_no_other_document_does()
    {
        var documents = Manifest.Load(Repository()).Documents;

        Assert.True(documents.Single(d => d.Name == "Directive on Automated Decision-Making").ClausesAreRequirements);
        Assert.True(documents.Single(d => d.Name == "Policy on Service and Digital").ClausesAreRequirements);
        Assert.All(
            documents.Where(d => d.Name is not ("Directive on Automated Decision-Making" or "Policy on Service and Digital")),
            d => Assert.Null(d.Split));
    }

    [Fact]
    public void An_unknown_document_split_is_refused_with_the_known_ones_named()
    {
        const string Clauses = "\"split\": \"clauses\"";
        var json = Repository();
        var at = json.IndexOf(Clauses, StringComparison.Ordinal);
        Assert.True(at > 0);

        var error = Assert.Throws<InvalidOperationException>(
            () => Manifest.Load(json[..at] + "\"split\": \"paragraphs\"" + json[(at + Clauses.Length)..]));

        Assert.Contains("paragraphs", error.Message);
        Assert.Contains("clauses", error.Message);
        Assert.Contains("list-items", error.Message);
    }

    [Fact]
    public void An_unknown_split_is_refused_with_the_known_one_named()
    {
        var error = Assert.Throws<InvalidOperationException>(
            () => Manifest.Load(Repository().Replace("\"split\": \"list-items\"", "\"split\": \"sentences\"")));

        Assert.Contains("list-items", error.Message);
    }
}

public class ListItemSplitTests
{
    private const string Page = """
        <html><body><main>
        <h1 id="top">Guiding principles</h1>
        <p>The government will:</p>
        <ol><li>Promote openness;</li><li>Assess impacts, including: <ul><li>on people</li></ul></li><li>Explain decisions.</li></ol>
        <p>After the list.</p>
        <h2 id="more">More</h2>
        <ul><li>A plain item</li></ul>
        </main></body></html>
        """;

    [Fact]
    public void Off_the_page_is_sectioned_by_heading_exactly_as_before()
    {
        var sections = PolicyHtmlParser.Parse(Page);

        Assert.Equal(2, sections.Count);
        Assert.Equal("The government will:\nPromote openness;\nAssess impacts, including: on people\nExplain decisions.\nAfter the list.", sections[0].Body);
    }

    [Fact]
    public void On_each_top_level_item_is_its_own_section_with_the_introduction_in_front()
    {
        var sections = PolicyHtmlParser.Parse(Page, listItemsAreRequirements: true);

        var items = sections.Where(s => s.HeadingPath[^1].StartsWith("Item ", StringComparison.Ordinal)).ToArray();
        Assert.Equal(4, items.Length); // three under the first heading, one under the second
        Assert.Equal(["Guiding principles", "Item 01"], items[0].HeadingPath);
        Assert.Equal("The government will:\nPromote openness;", items[0].Body);
        Assert.Equal("The government will:\nAssess impacts, including: on people", items[1].Body); // nested items stay whole
        Assert.Equal("top", items[0].Anchor);
        Assert.Equal("A plain item", items[3].Body); // no introduction, nothing in front
        Assert.Contains(sections, s => s.HeadingPath.Count == 1 && s.Body == "After the list.");
        Assert.DoesNotContain(sections, s => s.HeadingPath.Count == 1 && s.Body.Contains("The government will:"));
    }
}
