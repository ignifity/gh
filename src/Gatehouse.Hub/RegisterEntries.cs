using System.Text.Json;

namespace Gatehouse.Hub;

/// <summary>
/// The register entries that ship with the hub: the files of register/ and register/off-board/
/// in the repository, baked into the image as the prompt files are. An evaluation run may name
/// one in place of a card (spoke-design decision 24, 11 Nov 2026): a prompt is tested on systems
/// it has never seen, and those need not stand on the board, where they would look like
/// systems the organization runs. The answers the runs are graded against are not in the image:
/// the hub never reads them.
///
/// An entry is a JSON object with title, intendedUse, riskTier, frameworks and description, the
/// fields of a card, and an owner when the file gives one. Its name is the file name without the
/// extension. A file that cannot be read as an entry is left out and named, and a run that asks
/// for it ends as Failed with the reason, like a run that names a prompt version that is not there.
/// </summary>
public sealed class RegisterEntries
{
    /// <summary>What the owner field says for an entry whose file names none. A card on the
    /// board always has an owner; an entry is a file.</summary>
    public const string NoOwner = "Not stated";

    private readonly IReadOnlyDictionary<string, Registration> _entries;
    private readonly IReadOnlyDictionary<string, IReadOnlyList<(string Name, string Text)>> _files;

    public RegisterEntries(
        IReadOnlyDictionary<string, Registration> entries, IReadOnlyList<string>? unreadable = null,
        IReadOnlyDictionary<string, IReadOnlyList<(string Name, string Text)>>? files = null)
    {
        _entries = entries;
        Unreadable = unreadable ?? [];
        _files = files ?? new Dictionary<string, IReadOnlyList<(string Name, string Text)>>(StringComparer.Ordinal);
    }

    public static readonly RegisterEntries None = new(new Dictionary<string, Registration>(StringComparer.Ordinal));

    /// <summary>The names of the entries, in order.</summary>
    public IReadOnlyList<string> Names => [.. _entries.Keys.Order(StringComparer.Ordinal)];

    /// <summary>One line for each file that was left out, with the reason.</summary>
    public IReadOnlyList<string> Unreadable { get; }

    public bool TryGet(string name, out Registration registration) => _entries.TryGetValue(name, out registration!);

    /// <summary>The text files an entry carries, as a card carries its files (assessment-v15 on):
    /// "files" in the JSON of the entry, a list of name and text. Empty for an entry with none.</summary>
    public IReadOnlyList<(string Name, string Text)> FilesOf(string name) =>
        _files.TryGetValue(name, out var files) ? files : [];

    /// <summary>Reads every *.json file of a folder. A folder that is not there holds no entry.</summary>
    public static RegisterEntries Load(string folder)
    {
        var entries = new Dictionary<string, Registration>(StringComparer.Ordinal);
        var files = new Dictionary<string, IReadOnlyList<(string Name, string Text)>>(StringComparer.Ordinal);
        var unreadable = new List<string>();
        if (!Directory.Exists(folder))
        {
            return new RegisterEntries(entries, unreadable);
        }

        foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (!Core.EvaluationRequest.IsEntryName(name))
            {
                unreadable.Add($"{Path.GetFileName(file)}: the file name is not the name of a register entry.");
                continue;
            }

            var json = File.ReadAllText(file);
            var (registration, problem) = Parse(json);
            if (registration is null)
            {
                unreadable.Add($"{Path.GetFileName(file)}: {problem}");
                continue;
            }

            var (entryFiles, filesProblem) = ParseFiles(json);
            if (entryFiles is null)
            {
                unreadable.Add($"{Path.GetFileName(file)}: {filesProblem}");
                continue;
            }

            entries[name] = registration;
            if (entryFiles.Count > 0)
            {
                files[name] = entryFiles;
            }
        }

        return new RegisterEntries(entries, unreadable, files);
    }

    /// <summary>The files of one entry: "files", a list of objects with a name and a text, each
    /// a text that is not empty, and no name twice. An entry without "files" has none. A list
    /// that is not as said leaves the whole entry out: a test with half its files tests another thing.</summary>
    public static (IReadOnlyList<(string Name, string Text)>? Files, string? Problem) ParseFiles(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "it is not valid JSON.");
        }

        using (document)
        {
            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty("files", out var list))
            {
                return ([], null);
            }

            if (list.ValueKind != JsonValueKind.Array)
            {
                return (null, "its files are not a list.");
            }

            var files = new List<(string Name, string Text)>();
            foreach (var item in list.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object
                    || !item.TryGetProperty("name", out var name) || name.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(name.GetString())
                    || !item.TryGetProperty("text", out var text) || text.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(text.GetString()))
                {
                    return (null, "one of its files has no name or no text.");
                }

                if (files.Any(file => string.Equals(file.Name, name.GetString(), StringComparison.Ordinal)))
                {
                    return (null, $"it names the file {name.GetString()} twice.");
                }

                files.Add((name.GetString()!, text.GetString()!));
            }

            return (files, null);
        }
    }

    /// <summary>Reads one entry. Every field of a card must be there and not empty: an entry
    /// with a gap would be judged as a card with a gap, and nobody would have written that gap.</summary>
    public static (Registration? Registration, string? Problem) Parse(string json)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return (null, "it is not valid JSON.");
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, "it is not a JSON object.");
            }

            string? Text(string field) =>
                root.TryGetProperty(field, out var value) && value.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(value.GetString())
                    ? value.GetString()
                    : null;

            foreach (var field in (string[])["title", "intendedUse", "riskTier", "frameworks", "description"])
            {
                if (Text(field) is null)
                {
                    return (null, $"it has no {field}.");
                }
            }

            return (new Registration(
                Text("title")!, Text("owner") ?? NoOwner, Text("intendedUse")!, Text("riskTier")!, Text("frameworks")!,
                Text("description")!, Tags: "", Revision: 0, WorkItemType: AzureDevOpsWorkItemGate.AiSystemType), null);
        }
    }
}
