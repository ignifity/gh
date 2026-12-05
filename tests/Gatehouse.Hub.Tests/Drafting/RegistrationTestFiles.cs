using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gatehouse.Core.Registration;
using Gatehouse.Hub.Drafting;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// What the tests of the intake in the hub share. The schema of a draft, the checklist and the
/// cases are the files of registration/ in the repository. The prompt files are invented here:
/// no prompt of the intake is written before its test set is reviewed, so prompts/ holds none.
/// The source and the drafts are the invented ones of registration/draft-v1.cases.json, which
/// are in no test set.
/// </summary>
internal static class RegistrationTestFiles
{
    /// <summary>A prompt version whose file asks once: it holds no second ask.</summary>
    public const string Version = "registration-draft-v1";

    /// <summary>A prompt version whose file holds the two messages of a second ask.</summary>
    public const string Asking = "registration-draft-v2";

    public const string PromptText = """
        # registration-draft-v1

        A note about the version, which no message holds.

        ## Settings

        schema: registration_draft_v1
        reasoning effort: medium

        ## Developer message

        Draft the registration of one AI system from the source. Quote the source word for word.

        ## User message template

        The source, as it was given:
        <<<source
        {source}
        >>>
        Answer in the schema.
        """;

    public const string AskingText = """
        # registration-draft-v2

        ## Settings

        schema: registration_draft_v1
        reasoning effort: medium

        ## Developer message

        Draft the registration of one AI system from the source. Quote the source word for word.

        ## User message template

        The source, as it was given:
        <<<source
        {source}
        >>>
        Answer in the schema.

        ## Second ask developer message

        Code refused some quotes of your first answer: the source does not hold them word for word.

        ## Second ask user message template

        The source, as it was given:
        <<<source
        {source}
        >>>
        Your first answer:
        <<<first-draft
        {draft}
        >>>
        The quotes code refused:
        <<<refused-quotes
        {refused}
        >>>
        Answer again in the schema.
        """;

    public static readonly string SchemaText = File.ReadAllText(Path.Combine(RepoFiles.Root, "registration", "draft-v1.schema.json"));

    public static readonly string ChecklistText = File.ReadAllText(Path.Combine(RepoFiles.Root, "registration", "checklist.json"));

    /// <summary>The version the checklist of the repository names for itself.</summary>
    public static readonly int ChecklistVersion = JsonDocument.Parse(ChecklistText).RootElement.GetProperty("version").GetInt32();

    public static readonly JsonElement Cases =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "registration", "draft-v1.cases.json"))).RootElement.Clone().GetProperty("cases");

    /// <summary>One case of the shared cases, by its name.</summary>
    public static JsonElement Case(string name) =>
        Cases.EnumerateArray().Single(one => one.GetProperty("name").GetString() == name);

    /// <summary>The first case: a good draft, and the source every other draft here is held against.</summary>
    public static readonly JsonElement Good = Cases[0];

    /// <summary>The invented source of the cases: an email about a volunteer shift matcher.</summary>
    public static readonly string SourceText = Good.GetProperty("source").GetString()!;

    /// <summary>The draft of a case, as a model would write it.</summary>
    public static string DraftOf(string name) => Case(name).GetProperty("draft").GetRawText();

    public static string[] CodesOf(string name) =>
        [.. Case(name).GetProperty("codes").EnumerateArray().Select(code => code.GetString()!)];

    /// <summary>The good draft with one change, as a model would write it.</summary>
    public static string Changed(Action<JsonObject> change) => Changed(Good.GetProperty("draft").GetRawText(), change);

    public static string Changed(string draft, Action<JsonObject> change)
    {
        var node = JsonNode.Parse(draft)!.AsObject();
        change(node);
        return node.ToJsonString();
    }

    public static RegistrationPromptFile Prompt(string text) => new(RegistrationPrompt.Parse(text), RegistrationFiles.Sha256(text));

    /// <summary>A source as the hub holds it: the file by its name, and its bytes.</summary>
    public static RegistrationSourceFile Source(string fileName, byte[] bytes) =>
        new(fileName, RegistrationFiles.Kinds[Path.GetExtension(fileName)], bytes, RegistrationFiles.Sha256(bytes));

    public static RegistrationSourceFile Source(string fileName, string text) => Source(fileName, Encoding.UTF8.GetBytes(text));

    /// <summary>The files of an image that holds the two invented prompts, the schema and the
    /// checklist of the repository, and the sources given.</summary>
    public static RegistrationFiles Files(
        IReadOnlyDictionary<string, RegistrationSourceFile> sources, string? schema = "", string? checklist = "", int? checklistVersion = -1,
        IReadOnlyDictionary<string, RegistrationPromptFile>? prompts = null)
    {
        var schemaText = schema == "" ? SchemaText : schema;
        var checklistText = checklist == "" ? ChecklistText : checklist;
        return new RegistrationFiles(
            prompts ?? new Dictionary<string, RegistrationPromptFile>(StringComparer.Ordinal)
            {
                [Version] = Prompt(PromptText),
                [Asking] = Prompt(AskingText),
            },
            sources,
            schemaText,
            schemaText is null ? null : RegistrationFiles.Sha256(schemaText),
            checklistText,
            checklistText is null ? null : RegistrationFiles.Sha256(checklistText),
            checklistVersion == -1 ? (checklistText is null ? null : ChecklistVersion) : checklistVersion,
            []);
    }
}

/// <summary>A stand in for the reader of documents: it gives the text it was told to give for
/// a kind of file, or says why not, and keeps what it was asked.</summary>
internal sealed class FakeDocumentReader(Func<bool, byte[], (string? Text, string? NotRead)> reads) : IDocumentReader
{
    public List<(bool IsWord, byte[] Bytes, int CharactersAtMost)> Asked { get; } = [];

    public Task<(string? Text, string? NotRead)> ReadAsync(bool isWord, byte[] bytes, int charactersAtMost, CancellationToken cancellationToken)
    {
        Asked.Add((isWord, bytes, charactersAtMost));
        return Task.FromResult(reads(isWord, bytes));
    }
}
