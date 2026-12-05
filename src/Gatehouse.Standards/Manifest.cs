using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gatehouse.Standards;

/// <summary>One source document from standards/manifest.json. The name is the canonical
/// token shared with the register's frameworks field and the documents table. Pages are the
/// further pages the instrument is published on, when its own url is only an index of them
/// (AI ethics: the twelve principles live on a sub page, decisions 6 Nov 2026). Split says how
/// the main page's structure maps to requirements, as for a page: "clauses" for the Treasury
/// Board instruments written as numbered clauses (findings F12).</summary>
public sealed record ManifestDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("titleFr")] string? TitleFr,
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("urlFr")] string? UrlFr,
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("pages")] IReadOnlyList<ManifestPage>? Pages = null,
    [property: JsonPropertyName("split")] string? Split = null)
{
    public bool ListItemsAreRequirements => Split == ManifestPage.ListItems;

    public bool ClausesAreRequirements => Split == ManifestPage.Clauses;
}

/// <summary>
/// One further page of a document. Split says how the page's structure maps to requirements:
/// absent means by heading, like every other page; "list-items" means each item of a list is
/// its own requirement (a numbered list of principles under one heading), so a finding can cite
/// exactly one of them; "clauses" means each numbered clause (6.1.1) and each row of a table in
/// a section without clauses is its own requirement. The manifest says it, so the parser never
/// has to guess from the text.
/// </summary>
public sealed record ManifestPage(
    [property: JsonPropertyName("url")] string Url,
    [property: JsonPropertyName("urlFr")] string? UrlFr = null,
    [property: JsonPropertyName("split")] string? Split = null)
{
    public const string ListItems = "list-items";

    public const string Clauses = "clauses";

    public static readonly IReadOnlySet<string> KnownSplits = new HashSet<string> { ListItems, Clauses };

    public bool ListItemsAreRequirements => Split == ListItems;

    public bool ClausesAreRequirements => Split == Clauses;
}

/// <summary>
/// A document the organization took out of its standards (essential outcome 4A: retire a
/// framework, and replace one when ReplacedBy names the document that takes its place). The
/// manifest keeps the name, the day and the reason, so that taking an instrument out is a
/// statement somebody made and not a line that went missing: a document that is only gone from
/// the list of documents stops the index run. A publish then retires every requirement of the
/// document and never deletes one, so an assessment made while it was in force can still be
/// read. The five documents of the challenge notice cannot be retired: they are the floor.
/// </summary>
public sealed record RetiredDocument(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("on")] string On,
    [property: JsonPropertyName("why")] string Why,
    [property: JsonPropertyName("replacedBy")] string? ReplacedBy = null);

/// <summary>
/// The documents the organization assesses its systems against. The five of the challenge
/// notice are the floor (AssessmentScope.Mandatory): the manifest must hold them, and every
/// system is assessed against them. Beside them the organization lists what it wants, by pull
/// request and with no change to the code (essential outcome 4B): a card that names such a
/// document in its frameworks field is assessed against it as well. A document beside the five
/// leaves the standards the same way, by pull request: it moves from Documents to Retired.
/// </summary>
public sealed record Manifest(
    [property: JsonPropertyName("documents")] IReadOnlyList<ManifestDocument> Documents,
    [property: JsonPropertyName("retired")] IReadOnlyList<RetiredDocument>? Retired = null)
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = false };

    /// <summary>Reads and checks the manifest. A wrong manifest stops here with the reason,
    /// because a silent name drift breaks retrieval without an error anywhere else.</summary>
    public static Manifest Load(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        var manifest = JsonSerializer.Deserialize<Manifest>(json, Options)
            ?? throw new InvalidOperationException("The manifest is empty.");

        // The name is the token a card writes in its frameworks field, the value the retrieval
        // filter compares, and the first part of every chunk id. So it must be writable alone
        // in that field, and no two documents may be taken for each other.
        var seen = new List<string>();
        foreach (var name in (manifest.Documents ?? []).Select(document => document.Name ?? ""))
        {
            if (name.Length == 0)
            {
                throw new InvalidOperationException("The manifest is wrong: a document has no name.");
            }

            if (name != name.Trim())
            {
                throw new InvalidOperationException($"The manifest is wrong: the name \"{name}\" begins or ends with a space.");
            }

            if (name.Contains(';', StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The manifest is wrong: the name \"{name}\" holds a semicolon, which separates the names in the frameworks field of a card.");
            }

            if (seen.Contains(name, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"The manifest is wrong: \"{name}\" is listed twice.");
            }

            if (seen.FirstOrDefault(earlier => string.Equals(earlier, name, StringComparison.OrdinalIgnoreCase)) is { } sameLetters)
            {
                throw new InvalidOperationException($"The manifest is wrong: \"{name}\" and \"{sameLetters}\" differ only by case.");
            }

            if (seen.FirstOrDefault(earlier => Chunker.DocumentSlug(earlier) == Chunker.DocumentSlug(name)) is { } sameSlug)
            {
                throw new InvalidOperationException(
                    $"The manifest is wrong: \"{name}\" and \"{sameSlug}\" give the same id \"{Chunker.DocumentSlug(name)}\" to their chunks.");
            }

            seen.Add(name);
        }

        var lacking = AssessmentScope.Mandatory.Where(name => !seen.Contains(name, StringComparer.Ordinal)).ToArray();
        if (lacking.Length > 0)
        {
            var retiredOne = (manifest.Retired ?? []).Any(retired => lacking.Contains(retired.Name, StringComparer.Ordinal));
            throw new InvalidOperationException(
                "The manifest must hold the five documents of the challenge notice, which every system is assessed against. " +
                $"It lacks: {string.Join(", ", lacking)}." + (retiredOne ? " A document of the five cannot be retired." : ""));
        }

        // A retired document says its name, its day and its reason. Its name must be the one its
        // requirements were published under, so it cannot be a document of the list as well,
        // and no document of the list may give its chunks the ids of a retired one.
        var gone = new List<string>();
        foreach (var retired in manifest.Retired ?? [])
        {
            var name = retired.Name ?? "";
            if (name.Length == 0)
            {
                throw new InvalidOperationException("The manifest is wrong: a retired document has no name.");
            }

            if (seen.Contains(name, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"The manifest is wrong: \"{name}\" is listed as a document and as retired. To retire it, take it out of the documents.");
            }

            if (gone.Contains(name, StringComparer.Ordinal))
            {
                throw new InvalidOperationException($"The manifest is wrong: \"{name}\" is listed as retired twice.");
            }

            if (seen.Concat(gone).FirstOrDefault(other => Chunker.DocumentSlug(other) == Chunker.DocumentSlug(name)) is { } sameSlug)
            {
                throw new InvalidOperationException(
                    $"The manifest is wrong: the retired \"{name}\" and \"{sameSlug}\" give the same id \"{Chunker.DocumentSlug(name)}\" to their chunks. " +
                    "A document that takes the place of a retired one needs a name of its own.");
            }

            if (!DateOnly.TryParseExact(retired.On, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            {
                throw new InvalidOperationException($"{name}: \"on\" is the day the document was retired, written like 2026-11-13.");
            }

            if (string.IsNullOrWhiteSpace(retired.Why))
            {
                throw new InvalidOperationException($"{name}: \"why\" says why the document was retired. It cannot be empty.");
            }

            if (retired.ReplacedBy is not null && !seen.Contains(retired.ReplacedBy, StringComparer.Ordinal))
            {
                throw new InvalidOperationException(
                    $"{name}: \"replacedBy\" names \"{retired.ReplacedBy}\", which is not a document of the manifest.");
            }

            gone.Add(name);
        }

        foreach (var document in manifest.Documents)
        {
            if (!document.Url.StartsWith("https://", StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"{document.Name}: url must be https.");
            }

            if (document.Split is not null && !ManifestPage.KnownSplits.Contains(document.Split))
            {
                throw new InvalidOperationException(
                    $"{document.Name}: split \"{document.Split}\" is unknown; use \"{ManifestPage.ListItems}\" or \"{ManifestPage.Clauses}\", or leave it out.");
            }

            foreach (var page in document.Pages ?? [])
            {
                if (page.Url is null || !page.Url.StartsWith("https://", StringComparison.Ordinal))
                {
                    throw new InvalidOperationException($"{document.Name}: every page url must be https.");
                }

                if (page.Split is not null && !ManifestPage.KnownSplits.Contains(page.Split))
                {
                    throw new InvalidOperationException(
                        $"{document.Name}: page split \"{page.Split}\" is unknown; use \"{ManifestPage.ListItems}\" or \"{ManifestPage.Clauses}\", or leave it out.");
                }
            }

            var urls = new[] { document.Url }.Concat((document.Pages ?? []).Select(page => page.Url)).ToArray();
            if (urls.Distinct(StringComparer.Ordinal).Count() != urls.Length)
            {
                throw new InvalidOperationException($"{document.Name}: a page is listed twice.");
            }
        }
        return manifest;
    }
}
