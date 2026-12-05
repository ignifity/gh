using System.Text;
using HtmlAgilityPack;

namespace Gatehouse.Standards;

/// <summary>One section of a policy page: the heading path from the page's structure,
/// the section's own text, and the heading's anchor for the deep link. Clause is the
/// instrument's own number when the section is one numbered clause ("6.2.1"), and the chunk
/// id is built from it, so the id does not move when a heading above the clause is reworded.</summary>
public sealed record PolicySection(IReadOnlyList<string> HeadingPath, string Body, string? Anchor, string? Clause = null)
{
    /// <summary>What the section is on the page, one of SectionKinds. The parser knows it from
    /// the structure and never from the words.</summary>
    public string Kind { get; init; } = SectionKinds.Section;
}

/// <summary>What a section is on the page: the text under a heading, one item of a list, one
/// term of a term list, one numbered clause, or one row of a table.</summary>
public static class SectionKinds
{
    public const string Section = "section";
    public const string Item = "item";
    public const string Definition = "definition";
    public const string Clause = "clause";
    public const string Row = "row";
}

/// <summary>
/// Turns a canada.ca or tbs-sct.canada.ca policy page into sections. The pages put the
/// content in a main element with h1 to h4 headings over numbered clauses; navigation,
/// breadcrumbs and footers live outside main or in nav and footer elements, which are
/// dropped, and so are the side bar of link lists, the page details and the copyright line
/// that the pages keep inside main (RemoveFurniture, IsPageNotice). A term list (dl) gives
/// one section per term, titled by the term, because a definition is cited by its term
/// (review of 10 November, R2). The parser is deliberately structural: it never interprets
/// the text, it only walks headings and collects what sits under each one.
/// </summary>
public static class PolicyHtmlParser
{
    private static readonly string[] HeadingNames = ["h1", "h2", "h3", "h4"];

    /// <param name="listItemsAreRequirements">When the manifest says a page lists one requirement
    /// per item: every list item under a heading becomes its own section, titled by its position
    /// ("Item 01"), with the text that introduces the list in front of it, so each chunk reads
    /// whole ("the government will: promote openness ..."). Text after the list stays with the
    /// heading. Off, the page is sectioned by heading only, exactly as before.</param>
    /// <param name="clausesAreRequirements">When the manifest says a page is written as numbered
    /// clauses: every numbered clause under a numbered heading becomes its own section, titled by
    /// its number, and every row of a table in a section without clauses becomes its own section,
    /// titled by its first cell (ClauseSplit). Every other section is exactly as by heading.</param>
    public static IReadOnlyList<PolicySection> Parse(
        string html, bool listItemsAreRequirements = false, bool clausesAreRequirements = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(html);
        if (listItemsAreRequirements && clausesAreRequirements)
        {
            throw new ArgumentException("A page is split by list items or by clauses, not both.");
        }

        var byHeading = ParseByHeading(html, listItemsAreRequirements);
        return clausesAreRequirements ? ClauseSplit.Apply(html, byHeading) : byHeading;
    }

    private static IReadOnlyList<PolicySection> ParseByHeading(string html, bool listItemsAreRequirements)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);

        var root = document.DocumentNode.SelectSingleNode("//main") ?? document.DocumentNode;
        RemoveFurniture(root);
        var pageLanguage = Primary(document.DocumentNode.SelectSingleNode("//html")?.GetAttributeValue("lang", null));

        var sections = new List<PolicySection>();
        var path = new List<(int Level, string Text)>();
        var body = new List<string>();
        var items = new List<string>();
        var terms = new List<(string Term, string Text)>();
        string? stem = null;
        var stemLines = 0;
        string? anchor = null;

        void Flush()
        {
            if (path.Count == 0)
            {
                body.Clear();
                items.Clear();
                terms.Clear();
                stem = null;
                stemLines = 0;
                return;
            }

            // A term seen twice under one heading cannot give each definition its own id, so
            // that list stays text under the heading rather than stop the whole index run.
            var termsAreSections = terms.Select(term => term.Term).Distinct(StringComparer.Ordinal).Count() == terms.Count;
            if (!termsAreSections)
            {
                body.AddRange(terms.Select(term => term.Text));
                terms.Clear();
            }

            var headings = path.Select(p => p.Text).ToArray();
            for (var i = 0; i < items.Count; i++)
            {
                var number = (i + 1).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                sections.Add(new PolicySection(
                    [.. headings, $"Item {number}"],
                    string.IsNullOrEmpty(stem) ? items[i] : stem + "\n" + items[i],
                    anchor) { Kind = SectionKinds.Item });
            }

            // With items split out, the introduction travels with each item, so the heading's own
            // section keeps only what came after the list.
            var own = items.Count > 0 ? body.Skip(stemLines) : body;
            var text = string.Join("\n", own.Where(line => line.Length > 0));
            sections.Add(new PolicySection(headings, text, anchor));
            foreach (var (term, definition) in terms)
            {
                sections.Add(new PolicySection([.. headings, term], definition, anchor) { Kind = SectionKinds.Definition });
            }

            body.Clear();
            items.Clear();
            terms.Clear();
            stem = null;
            stemLines = 0;
        }

        foreach (var node in Walk(root))
        {
            var level = Array.IndexOf(HeadingNames, node.Name);
            if (level >= 0)
            {
                Flush();
                while (path.Count > 0 && path[^1].Level >= level)
                {
                    path.RemoveAt(path.Count - 1);
                }
                path.Add((level, Clean(node.InnerText)));
                anchor = node.GetAttributeValue("id", null)
                    ?? node.Descendants().Select(d => d.GetAttributeValue("id", null)).FirstOrDefault(id => id is not null);
            }
            else if (node.Name == "dl")
            {
                foreach (var (term, label, definition) in ReadTerms(node, pageLanguage))
                {
                    if (label.Length > 0 && definition.Length > 0)
                    {
                        terms.Add((term, label + ": " + definition));
                    }
                    else if (label.Length + definition.Length > 0)
                    {
                        body.Add(label + definition); // a term without a definition, or the reverse, is a line of text
                    }
                }
            }
            else
            {
                // A cell or a quotation speaks for the blocks inside it, with its parts kept apart.
                var text = node.Name is "td" or "th" or "blockquote" ? ClauseSplit.CellText(node) : Clean(node.InnerText);
                if (text.Length == 0 || IsPageNotice(text))
                {
                    continue;
                }

                if (listItemsAreRequirements && node.Name == "li")
                {
                    if (stem is null)
                    {
                        stem = string.Join("\n", body);
                        stemLines = body.Count;
                    }

                    items.Add(text);
                }
                else
                {
                    body.Add(text);
                }
            }
        }
        Flush();

        return sections.Where(section => section.Body.Length > 0).ToArray();
    }

    /// <summary>Headings and the block elements between them, in document order. Only the
    /// outermost block is given: a paragraph inside a cell, a quotation or a term list is read
    /// with that block, never a second time on its own (review of 10 November, R24).</summary>
    private static IEnumerable<HtmlNode> Walk(HtmlNode root)
    {
        foreach (var node in root.Descendants())
        {
            if (Array.IndexOf(HeadingNames, node.Name) >= 0)
            {
                yield return node;
            }
            else if (node.Name is "p" or "li" or "td" or "th" or "blockquote" or "dl" or "h5" or "h6"
                     && !node.Ancestors().Any(a => a.Name is "p" or "li" or "td" or "th" or "blockquote" or "dl"))
            {
                // A heading below the fourth level names no section, so that no id depends on it.
                // It is a line of the text under the heading above it: on a page of guidance it
                // is what tells one list from the next ("In scope", "Out of scope").
                yield return node;
            }
        }
    }

    /// <summary>Removes what a page carries around the instrument and is never part of it:
    /// navigation, header and footer elements, scripts and styles, the Treasury Board side bar
    /// of link lists (details.pol-sb: supporting tools, hierarchy, archives) and the page
    /// details with the date modified. Both ways of reading a page start here, so they agree
    /// on what the page holds. The clause split keeps the header elements, because on the
    /// Treasury Board pages they hold the sub headings over the clauses; read by heading, a
    /// page loses them, as it always did, with one exception: the title of a panel
    /// (<see cref="IsPanelTitle"/>).</summary>
    internal static void RemoveFurniture(HtmlNode root, bool keepHeaders = false)
    {
        foreach (var dropped in root.SelectNodes(
                     ".//nav|.//footer|.//script|.//style" + (keepHeaders ? "" : "|.//header") +
                     "|.//details[contains(concat(' ', normalize-space(@class), ' '), ' pol-sb ')]" +
                     "|.//*[contains(concat(' ', normalize-space(@class), ' '), ' pagedetails ')]")
                 ?? Enumerable.Empty<HtmlNode>())
        {
            if (dropped.Name == "header" && IsPanelTitle(dropped))
            {
                continue;
            }

            dropped.Remove();
        }
    }

    /// <summary>
    /// A header element that holds nothing but headings below the fourth level is the title of a
    /// panel, and the only thing that says what the list under it is. The Government's guide on
    /// the scope of the Directive puts its examples in two panels, "In scope" and "Out of scope",
    /// each title an h5 inside a header; with the headers gone the two lists were published as
    /// one (11 Nov 2026). Such a header stays, and its heading is read as a line of the text
    /// like any other heading below the fourth level. A header that holds a section heading or a
    /// paragraph is dropped as before, so no section and no id of the five instruments changes.
    /// </summary>
    public static bool IsPanelTitle(HtmlNode header)
    {
        var elements = header.ChildNodes.Where(node => node.NodeType == HtmlNodeType.Element).ToArray();
        return elements.Length > 0
            && elements.All(node => node.Name is "h5" or "h6")
            && header.ChildNodes
                .Where(node => node.NodeType == HtmlNodeType.Text)
                .All(node => string.IsNullOrWhiteSpace(HtmlEntity.DeEntitize(node.InnerText)));
    }

    /// <summary>A block that opens with the copyright sign is the page's copyright line (with
    /// its ISBN), which sits after the instrument inside main. It is never a requirement.</summary>
    internal static bool IsPageNotice(string text) => text.StartsWith('©');

    /// <summary>The terms of one list, in order: the term as its title (without the words the
    /// page marks as another language, "kettle (bouilloire)" gives "kettle"), the term as
    /// written, and its definition with the blocks inside it kept apart. A definition with no
    /// term in front, or a term with no definition, comes back with the other part empty.</summary>
    private static IReadOnlyList<(string Term, string Label, string Definition)> ReadTerms(HtmlNode list, string? pageLanguage)
    {
        var entries = new List<(string Term, string Label, string Definition)>();
        string? term = null;
        string? label = null;
        var parts = new List<string>();

        void Close()
        {
            if (label is not null || parts.Count > 0)
            {
                entries.Add((term ?? "", label ?? "", string.Join("\n", parts)));
            }

            term = null;
            label = null;
            parts.Clear();
        }

        foreach (var node in list.Descendants().Where(n => n.Name is "dt" or "dd" && n.Ancestors("dl").First() == list))
        {
            if (node.Name == "dt")
            {
                Close();
                label = Clean(node.InnerText);
                if (label.Length == 0)
                {
                    label = null;
                    continue;
                }

                term = Clean(OwnLanguageText(node, pageLanguage));
                if (term.Length == 0)
                {
                    term = label;
                }
            }
            else
            {
                var text = ClauseSplit.CellText(node);
                if (text.Length > 0)
                {
                    parts.Add(text);
                }
            }
        }

        Close();
        return entries;
    }

    /// <summary>An element's text without the parts marked as a language other than the page's.</summary>
    private static string OwnLanguageText(HtmlNode node, string? pageLanguage)
    {
        var builder = new StringBuilder();

        void Walk(HtmlNode current)
        {
            foreach (var child in current.ChildNodes)
            {
                if (child.NodeType == HtmlNodeType.Text)
                {
                    builder.Append(((HtmlTextNode)child).Text);
                }
                else if (child.NodeType == HtmlNodeType.Element)
                {
                    var language = Primary(child.GetAttributeValue("lang", null));
                    if (language is null || pageLanguage is null || string.Equals(language, pageLanguage, StringComparison.OrdinalIgnoreCase))
                    {
                        Walk(child);
                    }
                }
            }
        }

        Walk(node);
        return builder.ToString();
    }

    /// <summary>The primary language of a tag: "fr-CA" gives "fr".</summary>
    private static string? Primary(string? tag) =>
        string.IsNullOrWhiteSpace(tag) ? null : tag.Trim().Split('-', '_')[0];

    private static string Clean(string text) =>
        string.Join(' ', HtmlEntity.DeEntitize(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
