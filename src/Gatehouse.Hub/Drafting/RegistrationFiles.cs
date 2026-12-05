using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Core.Registration;

namespace Gatehouse.Hub.Drafting;

/// <summary>A prompt file of the intake with the SHA-256 of its bytes, so a run can say exactly
/// which text the model was asked with.</summary>
public sealed record RegistrationPromptFile(RegistrationPrompt Prompt, string Sha256);

/// <summary>A source of the test set as it ships with the hub: the name of its file, what kind
/// of file it is, its bytes and their SHA-256. The text is taken when a run asks for it: a Word
/// file and a PDF are read in a process of their own, as the files of a card are.</summary>
public sealed record RegistrationSourceFile(string FileName, string Kind, byte[] Bytes, string Sha256)
{
    /// <summary>True for the text of a PDF: its lines end where the page ends them, so a quote
    /// is held inside one paragraph and not inside one line (RegistrationDraftChecks). The hub
    /// says it from the ending of the file, and never from a draft.</summary>
    public bool Wrapped => Kind == RegistrationFiles.Pdf;
}

/// <summary>
/// What the hub reads of the intake from its own image (slice 3 of docs/intake/plan.md): the
/// prompt files prompts/registration-draft-vN.md, the schema of a draft
/// registration/draft-v1.schema.json, the checklist registration/checklist.json, and the sources
/// of the test set under registration/test-set/sources/. An evaluation run names a prompt version
/// and a source, and the hub reads both here: the event carries no content.
///
/// Reading never throws. The hub serves the assessments of AISystem cards, and a file of the
/// intake that is missing or cannot be read must never stop its start. Such a file is left out
/// and named in <see cref="LeftOut"/>, and a run that needs it ends with the reason.
/// </summary>
public sealed class RegistrationFiles
{
    public const string PromptsFolder = "prompts";
    public const string SchemaFile = "draft-v1.schema.json";
    public const string ChecklistFile = "checklist.json";

    public const string Text = "text";
    public const string Word = "word";
    public const string Pdf = "pdf";

    public static readonly string[] Folder = ["registration"];
    public static readonly string[] SourcesFolder = ["registration", "test-set", "sources"];

    /// <summary>The kind of a source by the ending of its file. Any other file is no source.</summary>
    public static readonly IReadOnlyDictionary<string, string> Kinds = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [".txt"] = Text,
        [".docx"] = Word,
        [".pdf"] = Pdf,
    };

    public static readonly RegistrationFiles None = new(
        new Dictionary<string, RegistrationPromptFile>(StringComparer.Ordinal),
        new Dictionary<string, RegistrationSourceFile>(StringComparer.Ordinal),
        null, null, null, null, null, []);

    public RegistrationFiles(
        IReadOnlyDictionary<string, RegistrationPromptFile> prompts,
        IReadOnlyDictionary<string, RegistrationSourceFile> sources,
        string? schemaJson,
        string? schemaSha256,
        string? checklistJson,
        string? checklistSha256,
        int? checklistVersion,
        IReadOnlyList<string> leftOut)
    {
        Prompts = prompts;
        Sources = sources;
        SchemaJson = schemaJson;
        SchemaSha256 = schemaSha256;
        ChecklistSha256 = checklistSha256;
        ChecklistVersion = checklistVersion;
        LeftOut = leftOut;
        Schema = schemaJson is null ? null : JsonDocument.Parse(schemaJson).RootElement.Clone();
        Checklist = checklistJson is null ? null : JsonDocument.Parse(checklistJson).RootElement.Clone();
    }

    /// <summary>The prompts of the intake in the image, by their version.</summary>
    public IReadOnlyDictionary<string, RegistrationPromptFile> Prompts { get; }

    /// <summary>The sources of the test set in the image, by the name of their file without the ending.</summary>
    public IReadOnlyDictionary<string, RegistrationSourceFile> Sources { get; }

    /// <summary>The schema of a draft as the file holds it, or null when the image has none
    /// that can be read. It is sent to the model as it stands.</summary>
    public string? SchemaJson { get; }

    public string? SchemaSha256 { get; }

    public JsonElement? Schema { get; }

    /// <summary>The checklist, or null when the image has none that can be read. No model is
    /// sent it: its asks reach a prompt by hand, and code reads it for what a draft lacks.</summary>
    public JsonElement? Checklist { get; }

    public string? ChecklistSha256 { get; }

    /// <summary>The version the checklist names for itself.</summary>
    public int? ChecklistVersion { get; }

    /// <summary>One line for each file that was left out, with the reason.</summary>
    public IReadOnlyList<string> LeftOut { get; }

    /// <summary>True for a file of prompts/ that is a prompt of the intake by its name. The hub
    /// keeps such a file out of the catalog of assessment prompts.</summary>
    public static bool IsPromptOfTheIntake(string fileName) =>
        Path.GetFileName(fileName).StartsWith(RegistrationPrompt.VersionPrefix, StringComparison.Ordinal);

    /// <summary>Reads what the image holds under a base folder: the folder of the hub when it runs.</summary>
    public static RegistrationFiles Load(string baseFolder)
    {
        var prompts = new Dictionary<string, RegistrationPromptFile>(StringComparer.Ordinal);
        var sources = new Dictionary<string, RegistrationSourceFile>(StringComparer.Ordinal);
        var leftOut = new List<string>();
        string? schemaJson = null;
        string? schemaSha256 = null;
        string? checklistJson = null;
        string? checklistSha256 = null;
        int? checklistVersion = null;

        try
        {
            var promptsFolder = Path.Combine(baseFolder, PromptsFolder);
            foreach (var file in Files(promptsFolder, RegistrationPrompt.VersionPrefix + "*.md"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                try
                {
                    var bytes = File.ReadAllBytes(file);
                    var prompt = RegistrationPrompt.Parse(TextOf(bytes));
                    if (prompt.Version != name)
                    {
                        leftOut.Add($"{Path.GetFileName(file)}: its heading names {prompt.Version}. The file is the version, so the two must agree.");
                        continue;
                    }

                    prompts[name] = new RegistrationPromptFile(prompt, Sha256(bytes));
                }
                catch (Exception unreadable) when (unreadable is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
                {
                    leftOut.Add($"{Path.GetFileName(file)}: {unreadable.Message}");
                }
                catch (Exception unexpected)
                {
                    // Every other kind of error too, and for this file alone: one prompt file
                    // must not take the schema and the sources with it. Only the kind is said.
                    leftOut.Add($"{Path.GetFileName(file)}: the file cannot be read ({unexpected.GetType().Name}).");
                }
            }

            (schemaJson, schemaSha256) = JsonObject(Path.Combine([baseFolder, .. Folder, SchemaFile]), SchemaFile, "the schema of a draft", leftOut);
            (checklistJson, checklistSha256) = JsonObject(Path.Combine([baseFolder, .. Folder, ChecklistFile]), ChecklistFile, "the checklist", leftOut);
            if (checklistJson is not null)
            {
                using var parsed = JsonDocument.Parse(checklistJson);
                if (parsed.RootElement.TryGetProperty("version", out var version)
                    && version.ValueKind == JsonValueKind.Number && version.TryGetInt32(out var number)
                    && parsed.RootElement.TryGetProperty("facts", out var facts) && facts.ValueKind == JsonValueKind.Array)
                {
                    checklistVersion = number;
                }
                else
                {
                    leftOut.Add($"{ChecklistFile}: the checklist names no version or holds no list of facts.");
                    checklistJson = null;
                    checklistSha256 = null;
                }
            }

            // The first file of each name, also after a second one took it out of the sources:
            // a third file of that name is then left out too, and not taken in place of the two.
            var firstOfAName = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var file in Files(Path.Combine([baseFolder, .. SourcesFolder]), "*"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!DraftEvaluationRequest.IsSourceName(name) || !Kinds.TryGetValue(Path.GetExtension(file), out var kind))
                {
                    leftOut.Add($"{Path.GetFileName(file)}: the file name is not the name of a source of the test set, or its ending is none of .txt, .docx and .pdf.");
                    continue;
                }

                if (firstOfAName.TryGetValue(name, out var twin))
                {
                    // A request names a source without its ending, so two files of one name
                    // would let the hub choose. Neither is taken.
                    leftOut.Add($"{Path.GetFileName(file)}: {twin} has the same name without its ending. A run names a source without the ending, so neither is read.");
                    sources.Remove(name);
                    continue;
                }

                firstOfAName[name] = Path.GetFileName(file);
                try
                {
                    var bytes = File.ReadAllBytes(file);
                    sources[name] = new RegistrationSourceFile(Path.GetFileName(file), kind, bytes, Sha256(bytes));
                }
                catch (Exception unreadable)
                {
                    // Every kind of error, for this file alone. Only the kind is said: a source
                    // is content.
                    leftOut.Add($"{Path.GetFileName(file)}: the file cannot be read ({unreadable.GetType().Name}).");
                }
            }
        }
        catch (Exception unexpected)
        {
            // Every kind of error, on purpose: this runs at the start of a hub that serves the
            // assessments, and nothing of the intake may stop that start. What was read stays.
            leftOut.Add($"The files of the intake could not all be read ({unexpected.GetType().Name}).");
        }

        return new RegistrationFiles(prompts, sources, schemaJson, schemaSha256, checklistJson, checklistSha256, checklistVersion, leftOut);
    }

    // A file that must be a JSON object: its text and the hash of its bytes, or two nulls and
    // one line that says why. Every kind of error, for this file alone.
    private static (string? Json, string? Sha256) JsonObject(string file, string name, string what, List<string> leftOut)
    {
        if (!File.Exists(file))
        {
            leftOut.Add($"{name}: {what} is not in this image.");
            return (null, null);
        }

        try
        {
            var bytes = File.ReadAllBytes(file);
            var text = TextOf(bytes);
            using var parsed = JsonDocument.Parse(text);
            if (parsed.RootElement.ValueKind != JsonValueKind.Object)
            {
                leftOut.Add($"{name}: {what} is not a JSON object.");
                return (null, null);
            }

            return (text, Sha256(bytes));
        }
        catch (Exception unreadable)
        {
            leftOut.Add($"{name}: {what} cannot be read ({unreadable.GetType().Name}).");
            return (null, null);
        }
    }

    private static IEnumerable<string> Files(string folder, string pattern) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, pattern).Order(StringComparer.Ordinal) : [];

    /// <summary>The text of a file in UTF-8, without the byte order mark an editor may have put
    /// at its start: with the mark a heading does not start its line, and JSON is not JSON.
    /// The hash of a file is of its bytes, mark and all.</summary>
    public static string TextOf(byte[] bytes) =>
        bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3) : Encoding.UTF8.GetString(bytes);

    public static string Sha256(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Sha256(string text) => Sha256(Encoding.UTF8.GetBytes(text));
}
