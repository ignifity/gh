using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using HtmlAgilityPack;

namespace Gatehouse.Standards;

/// <summary>
/// One requirement per numbered clause, for instruments written as numbered clauses (the
/// Treasury Board instruments: 6.1.1, 4.1.1.1 and so on), and one per table row where a section
/// is a table without numbered clauses (an impact level table). The manifest asks for it with
/// "split": "clauses" (findings F12: cut by size, one chunk held many obligations, drifted to
/// partially met and cited the section, not the clause).
///
/// Structural and textual only, never interpretive. Inside a heading's section, every block
/// gives its own lines (a nested list item is its own line, a line break starts a new line),
/// and a line that starts with a number under the heading's own number starts a clause ("6.1.1"
/// under "6. Requirements"). A clause with clauses under it that does not end as a sentence
/// (a title, or words that end with a colon) is not a requirement of its own: its words go in
/// front of each clause under it, after the section's introduction, so every chunk reads whole
/// ("The Assistant Deputy Minister ... is responsible for: 6.2.6 If ..., ensuring that: 6.2.6.1
/// ..."). A clause with clauses under it that is a full sentence is a requirement of its own and
/// is not repeated in front of them (review of 10 November, R14). The sub headings the pages
/// put over clauses in header elements ("6.2 Transparency", "Peer review") are kept as part of
/// the clause's title, never as text (R15). A section with no numbered clause and no table
/// keeps exactly the text the by heading parse gives it, so its chunk id and text do not move.
/// </summary>
internal static class ClauseSplit
{
    private static readonly string[] HeadingNames = ["h1", "h2", "h3", "h4"];

    /// <summary>Elements whose text belongs to themselves, not to the block around them.</summary>
    private static readonly HashSet<string> Blocks = new(StringComparer.Ordinal)
    {
        "p", "li", "ul", "ol", "dl", "dt", "dd", "table", "blockquote", "header", "h1", "h2", "h3", "h4", "h5", "h6",
    };

    /// <summary>Blocks that give lines of their own. A minor heading (h5, h6) is a line too. A
    /// term list is not read here: the by heading parse gives each term its own section.</summary>
    private static readonly HashSet<string> LineBlocks = new(StringComparer.Ordinal)
    {
        "p", "li", "blockquote", "h5", "h6",
    };

    private static readonly Regex SectionNumber =
        new(@"^(?<n>\d+(?:\.\d+)*)\.?\s", RegexOptions.CultureInvariant);

    private static readonly Regex ClauseNumber =
        new(@"^(?<n>\d+(?:\.\d+)+)\.?(?:\s+|(?=\p{Lu})|$)(?<rest>.*)$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private abstract record Item(string? Id);

    /// <summary>A line of text, with the sub headings that were over it on the page.</summary>
    private sealed record Line(string Text, string? Id, IReadOnlyList<string> Topics) : Item(Id);

    private sealed record Table(IReadOnlyList<string>? Header, IReadOnlyList<IReadOnlyList<string>> Rows, string? Id) : Item(Id);

    private sealed record Clause(string Number, List<string> Lines, string? Id, IReadOnlyList<string> Topics);

    /// <summary>A paragraph in a header is a sub heading too, below every real heading.</summary>
    private const int ParagraphLevel = 7;

    /// <summary>Replaces each section that holds numbered clauses or a table with one section per
    /// clause or row; every other section is returned as it came.</summary>
    public static IReadOnlyList<PolicySection> Apply(string html, IReadOnlyList<PolicySection> byHeading)
    {
        var structured = Structure(html);
        var result = new List<PolicySection>();
        var replaced = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in byHeading)
        {
            var key = Key(section.HeadingPath, section.Anchor);
            if (structured.TryGetValue(key, out var found))
            {
                var split = Split(found.Headings, found.Anchor, found.Items);
                if (split.Count > 0)
                {
                    if (replaced.Add(key))
                    {
                        result.AddRange(split);
                    }

                    continue;
                }
            }

            result.Add(section);
        }

        return result;
    }

    private static string Key(IReadOnlyList<string> headings, string? anchor) =>
        string.Join("\u001f", headings) + "\u001e" + (anchor ?? "");

    /// <summary>The page walked by heading, as the by heading parse walks it, with each section's
    /// content kept as lines and tables. A heading path and anchor seen twice is left alone.</summary>
    private static Dictionary<string, (IReadOnlyList<string> Headings, string? Anchor, List<Item> Items)> Structure(string html)
    {
        var document = new HtmlDocument();
        document.LoadHtml(html);
        var root = document.DocumentNode.SelectSingleNode("//main") ?? document.DocumentNode;
        PolicyHtmlParser.RemoveFurniture(root, keepHeaders: true);

        var sections = new Dictionary<string, (IReadOnlyList<string> Headings, string? Anchor, List<Item> Items)>(StringComparer.Ordinal);
        var seenTwice = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<(int Level, string Text)>();
        string? anchor = null;
        List<Item>? items = null;

        // The sub headings open at this point of the page. Each covers what its header's part of
        // the page holds: the element around the element the header introduces, which is where
        // these pages put the clauses that the sub heading is over.
        var topics = new List<(int Level, string Text, HtmlNode Scope)>();

        void Close()
        {
            if (path.Count == 0 || items is null)
            {
                return;
            }

            var headings = path.Select(p => p.Text).ToArray();
            var key = Key(headings, anchor);
            if (!sections.TryAdd(key, (headings, anchor, items)))
            {
                seenTwice.Add(key);
            }
        }

        foreach (var node in root.Descendants())
        {
            // What a header holds is a sub heading, never a section of its own and never text:
            // read by heading, the page has no header at all, and both ways must see one section.
            var inHeader = node.Ancestors().TakeWhile(a => a != root).Any(a => a.Name == "header");
            var level = Array.IndexOf(HeadingNames, node.Name);
            if (level >= 0 && !inHeader)
            {
                Close();
                while (path.Count > 0 && path[^1].Level >= level)
                {
                    path.RemoveAt(path.Count - 1);
                }

                path.Add((level, Clean(node.InnerText)));
                anchor = node.GetAttributeValue("id", null)
                    ?? node.Descendants().Select(d => d.GetAttributeValue("id", null)).FirstOrDefault(id => id is not null);
                items = [];
                topics.Clear();
                continue;
            }

            // Text before the first heading belongs to no section, as in the by heading parse.
            if (items is null || inHeader || node.Ancestors().Any(a => a.Name is "table" or "dl"))
            {
                continue;
            }

            if (node.Name == "header")
            {
                var scope = node.ParentNode?.ParentNode ?? root;
                foreach (var (subLevel, text) in SubHeadings(node))
                {
                    while (topics.Count > 0 && topics[^1].Level >= subLevel)
                    {
                        topics.RemoveAt(topics.Count - 1);
                    }

                    topics.Add((subLevel, text, scope));
                }

                continue;
            }

            if (node.Name == "table")
            {
                items.Add(ReadTable(node));
            }
            else if (LineBlocks.Contains(node.Name))
            {
                if (PolicyHtmlParser.IsPageNotice(Clean(node.InnerText)))
                {
                    continue;
                }

                var id = node.GetAttributeValue("id", null);
                topics.RemoveAll(topic => !node.Ancestors().Contains(topic.Scope));
                var over = topics.Select(topic => topic.Text).ToArray();
                foreach (var line in OwnLines(node))
                {
                    items.Add(new Line(line, id, over));
                }
            }
        }

        Close();
        foreach (var key in seenTwice)
        {
            sections.Remove(key);
        }

        return sections;
    }

    /// <summary>The sub headings one header holds, in order, each with its level: the number of a
    /// heading element, and below them all a paragraph ("Governance" in bold under an h3).</summary>
    private static IEnumerable<(int Level, string Text)> SubHeadings(HtmlNode header)
    {
        foreach (var node in header.Descendants())
        {
            var level = node.Name.Length == 2 && node.Name[0] == 'h' && char.IsAsciiDigit(node.Name[1])
                ? node.Name[1] - '0'
                : node.Name == "p" ? ParagraphLevel : 0;
            var text = level == 0 ? "" : Clean(node.InnerText);
            if (text.Length > 0)
            {
                yield return (level, text);
            }
        }
    }

    private static IReadOnlyList<PolicySection> Split(IReadOnlyList<string> headings, string? anchor, IReadOnlyList<Item> items)
    {
        var heading = SectionNumber.Match(headings[^1]);
        if (heading.Success)
        {
            var clauses = Clauses(headings, anchor, heading.Groups["n"].Value, items);
            if (clauses.Count > 0)
            {
                return clauses;
            }
        }

        return Rows(headings, anchor, items);
    }

    /// <summary>One section per requirement: a clause with no clause under it, or a clause that
    /// is a full sentence. Its text is the section's introduction, then every clause above it that
    /// is not a sentence of its own, then its own lines. A table inside a clause stays with that
    /// clause as text.</summary>
    private static IReadOnlyList<PolicySection> Clauses(
        IReadOnlyList<string> headings, string? anchor, string sectionNumber, IReadOnlyList<Item> items)
    {
        var introduction = new List<string>();
        var clauses = new List<Clause>();
        foreach (var item in items)
        {
            if (item is Line line)
            {
                var match = ClauseNumber.Match(line.Text);
                var number = match.Success ? match.Groups["n"].Value : null;
                if (number is not null && number.StartsWith(sectionNumber + ".", StringComparison.Ordinal))
                {
                    var rest = match.Groups["rest"].Value.Trim();
                    clauses.Add(new Clause(number, [rest.Length > 0 ? number + " " + rest : number], line.Id, line.Topics));
                    continue;
                }

                (clauses.Count == 0 ? introduction : clauses[^1].Lines).Add(line.Text);
            }
            else if (item is Table table)
            {
                var target = clauses.Count == 0 ? introduction : clauses[^1].Lines;
                foreach (var row in table.Rows)
                {
                    target.Add(string.Join("; ", RowLines(table.Header, row)));
                }
            }
        }

        // A number seen twice in one section (a restarted list, a note that quotes a clause at the
        // start of a line) cannot be told apart safely, so that section stays as by heading rather
        // than give two requirements one id and stop the whole index run.
        if (clauses.Select(c => c.Number).Distinct(StringComparer.Ordinal).Count() != clauses.Count)
        {
            return [];
        }

        var sections = new List<PolicySection>();
        for (var i = 0; i < clauses.Count; i++)
        {
            var clause = clauses[i];
            var hasClausesUnder = clauses.Any(other => other.Number.StartsWith(clause.Number + ".", StringComparison.Ordinal));
            if (hasClausesUnder && !IsSentence(clause))
            {
                continue; // not a requirement of its own: its words go in front of each clause under it
            }

            var above = clauses.Take(i).Where(a => clause.Number.StartsWith(a.Number + ".", StringComparison.Ordinal)).ToArray();
            var body = introduction.Concat(above.Where(a => !IsSentence(a)).SelectMany(a => a.Lines)).Concat(clause.Lines);
            var link = clause.Id ?? above.Select(a => a.Id).LastOrDefault(id => id is not null) ?? anchor;
            sections.Add(new PolicySection([.. headings, .. clause.Topics, clause.Number], string.Join("\n", body), link, clause.Number) { Kind = SectionKinds.Clause });
        }

        return sections;
    }

    /// <summary>A clause whose own line ends with a full stop says something complete ("6.2.2
    /// Providing notices prominently and in plain language."). One that ends with a colon, or
    /// with no mark at all like a title ("8.3 Agents of Parliament"), only opens what is under it.</summary>
    private static bool IsSentence(Clause clause) => clause.Lines[0].TrimEnd().EndsWith('.');

    /// <summary>One section per table row, titled by its first cell, with the text before the
    /// first table in front of each row and each cell named by its column. Text after the first
    /// table stays with the heading. No table, or no row, gives nothing, so the section is kept.</summary>
    private static IReadOnlyList<PolicySection> Rows(IReadOnlyList<string> headings, string? anchor, IReadOnlyList<Item> items)
    {
        var tables = items.OfType<Table>().Where(table => table.Rows.Count > 0).ToArray();
        if (tables.Length == 0)
        {
            return [];
        }

        var introduction = items.TakeWhile(item => item is not Table).OfType<Line>().Select(line => line.Text).ToArray();
        var after = items.SkipWhile(item => item is not Table).OfType<Line>().Select(line => line.Text).ToArray();
        var titles = new HashSet<string>(StringComparer.Ordinal);
        var sections = new List<PolicySection>();
        var number = 0;
        foreach (var table in tables)
        {
            foreach (var row in table.Rows)
            {
                number++;
                var first = row.Count > 0 ? row[0] : "";
                var title = first.Length is > 0 and <= 80 && titles.Add(first)
                    ? first
                    : "Row " + number.ToString("00", CultureInfo.InvariantCulture);
                var body = introduction.Concat(RowLines(table.Header, row));
                sections.Add(new PolicySection([.. headings, title], string.Join("\n", body), table.Id ?? anchor) { Kind = SectionKinds.Row });
            }
        }

        if (after.Length > 0)
        {
            sections.Add(new PolicySection(headings, string.Join("\n", after), anchor));
        }

        return sections;
    }

    /// <summary>A row as lines, each cell named by its column when the header has as many cells
    /// ("Level II: a plain language notice"); without a usable header, the cells in one line.</summary>
    private static IEnumerable<string> RowLines(IReadOnlyList<string>? header, IReadOnlyList<string> row)
    {
        if (header is not null && header.Count == row.Count)
        {
            return row
                .Select((cell, index) => (Cell: cell, Label: header[index]))
                .Where(pair => pair.Cell.Length > 0)
                .Select(pair => pair.Label.Length > 0 ? pair.Label + ": " + pair.Cell : pair.Cell)
                .ToArray();
        }

        return [string.Join(" | ", row.Where(cell => cell.Length > 0))];
    }

    private static Table ReadTable(HtmlNode table)
    {
        IReadOnlyList<string>? header = null;
        var rows = new List<IReadOnlyList<string>>();
        foreach (var tr in table.Descendants("tr").Where(tr => tr.Ancestors("table").First() == table))
        {
            var cells = tr.ChildNodes.Where(cell => cell.Name is "td" or "th").ToArray();
            var texts = cells.Select(CellText).ToArray();
            if (texts.All(text => text.Length == 0))
            {
                continue;
            }

            var isHeader = tr.ParentNode?.Name == "thead"
                || (header is null && rows.Count == 0 && cells.All(cell => cell.Name == "th"));
            if (isHeader && header is null)
            {
                header = texts;
            }
            else
            {
                rows.Add(texts);
            }
        }

        return new Table(header, rows, table.GetAttributeValue("id", null));
    }

    /// <summary>A cell's text with its paragraphs and list items kept apart ("At least one of: a;
    /// b"), where InnerText would run them together.</summary>
    internal static string CellText(HtmlNode cell)
    {
        var parts = new List<string>();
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
                    var breaks = child.Name == "br" || Blocks.Contains(child.Name);
                    if (breaks)
                    {
                        parts.Add(builder.ToString());
                        builder.Clear();
                    }

                    Walk(child);
                    if (breaks)
                    {
                        parts.Add(builder.ToString());
                        builder.Clear();
                    }
                }
            }
        }

        Walk(cell);
        parts.Add(builder.ToString());

        var joined = new StringBuilder();
        foreach (var part in parts.Select(Clean).Where(part => part.Length > 0))
        {
            if (joined.Length > 0)
            {
                joined.Append(":;.,".Contains(joined[^1]) ? " " : "; ");
            }

            joined.Append(part);
        }

        return joined.ToString();
    }

    /// <summary>A block's own lines: its text without the blocks inside it (they give their own
    /// lines), split where a line break is.</summary>
    private static IEnumerable<string> OwnLines(HtmlNode node)
    {
        var lines = new List<string>();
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
                    if (child.Name == "br")
                    {
                        lines.Add(builder.ToString());
                        builder.Clear();
                    }
                    else if (!Blocks.Contains(child.Name))
                    {
                        Walk(child);
                    }
                }
            }
        }

        Walk(node);
        lines.Add(builder.ToString());
        return lines.Select(Clean).Where(line => line.Length > 0).ToArray();
    }

    private static string Clean(string text) =>
        string.Join(' ', HtmlEntity.DeEntitize(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
