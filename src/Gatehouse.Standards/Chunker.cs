using System.Globalization;
using System.Text;

namespace Gatehouse.Standards;

/// <summary>One requirement chunk, shaped for the chunks table. The id is stable across
/// runs: document slug, then the clause number or the section slug, then the version. The
/// title is the heading path, so the embedding and the reviewer both see the context the
/// clause sits in.</summary>
public sealed record StandardsChunk(
    string Id,
    string Document,
    string Title,
    int Version,
    string Body,
    string SourceUrl)
{
    /// <summary>What the chunk is on the page (SectionKinds): a definition is found by its kind.</summary>
    public string Kind { get; init; } = SectionKinds.Section;

    /// <summary>The instrument's own number when the chunk is one numbered clause.</summary>
    public string? Clause { get; init; }

    /// <summary>The document's type in the manifest: standard, guideline or principle.</summary>
    public string? Type { get; init; }

    /// <summary>How an assessment uses the chunk (Roles), from the reviewed role file. Null
    /// until a role file names the chunk.</summary>
    public string? Role { get; init; }

    /// <summary>For the role attach: the judged chunks this one is read with, by name.</summary>
    public IReadOnlyList<string> AttachTo { get; init; } = [];
}

/// <summary>
/// Sections to chunks, by the rules in docs/standards.md: one requirement per chunk,
/// however short, because a short clause is still one obligation and a finding must
/// cite exactly it (an early merge rule collapsed four requirements into one chunk,
/// which the first test run caught, so there is no merging); a long section is split
/// on paragraph boundaries with a part suffix; and ids never depend on anything but
/// the document and the heading path, or the document and the clause number for a
/// numbered clause, so a refetch of unchanged text lands on the same ids, and a
/// reworded heading over a clause moves no id (knowledge base design, rule 6).
/// </summary>
public static class Chunker
{
    public const int SplitAboveChars = 4000;

    public static IReadOnlyList<StandardsChunk> Chunk(
        string documentName, string sourceUrl, IReadOnlyList<PolicySection> sections, int version = 1)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(documentName);
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceUrl);
        ArgumentNullException.ThrowIfNull(sections);

        var chunks = new List<StandardsChunk>();
        foreach (var section in sections)
        {
            var title = string.Join(" > ", section.HeadingPath);
            var link = section.Anchor is null ? sourceUrl : $"{sourceUrl}#{section.Anchor}";

            foreach (var (part, index, total) in Split(section.Body))
            {
                // A numbered clause is named by its number alone ("6-2-1"), the instrument's own
                // name for it; every other section by its heading path.
                var slug = Slug(section.Clause is null ? section.HeadingPath : [section.Clause])
                    + (total == 1 ? "" : "-part" + (index + 1).ToString(CultureInfo.InvariantCulture));
                chunks.Add(new StandardsChunk(
                    $"{DocumentSlug(documentName)}/{slug}/v{version.ToString(CultureInfo.InvariantCulture)}",
                    documentName,
                    total == 1 ? title : $"{title} (part {index + 1} of {total})",
                    version,
                    part,
                    link) { Kind = section.Kind, Clause = section.Clause });
            }
        }
        return chunks;
    }

    /// <summary>The first part of every chunk id of a document: its name as a slug.</summary>
    public static string DocumentSlug(string documentName) => Slug([documentName]);

    private static IEnumerable<(string Part, int Index, int Total)> Split(string body)
    {
        if (body.Length <= SplitAboveChars)
        {
            return [(body, 0, 1)];
        }
        var paragraphs = body.Split('\n');
        var parts = new List<string>();
        var current = new StringBuilder();
        foreach (var paragraph in paragraphs)
        {
            if (current.Length > 0 && current.Length + paragraph.Length + 1 > SplitAboveChars)
            {
                parts.Add(current.ToString());
                current.Clear();
            }
            if (current.Length > 0)
            {
                current.Append('\n');
            }
            current.Append(paragraph);
        }
        if (current.Length > 0)
        {
            parts.Add(current.ToString());
        }
        return parts.Select((part, index) => (part, index, parts.Count));
    }

    /// <summary>Lowercase words joined by hyphens; anything that is not a letter or digit
    /// becomes a separator, so slugs survive punctuation and accents in headings.</summary>
    private static string Slug(IReadOnlyList<string> pathParts)
    {
        var text = string.Join(' ', pathParts).ToLowerInvariant();
        var builder = new StringBuilder();
        var lastWasSeparator = true;
        foreach (var character in text)
        {
            if (char.IsAsciiLetterOrDigit(character))
            {
                builder.Append(character);
                lastWasSeparator = false;
            }
            else if (!lastWasSeparator)
            {
                builder.Append('-');
                lastWasSeparator = true;
            }
        }
        return builder.ToString().TrimEnd('-');
    }
}
