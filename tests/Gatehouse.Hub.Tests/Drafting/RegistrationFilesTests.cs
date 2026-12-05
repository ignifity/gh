using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Gatehouse.Core;
using Gatehouse.Core.Registration;
using Gatehouse.Hub.Drafting;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// What the hub reads of the intake from its image: the prompts, the schema of a draft, the
/// checklist and the sources of the test set. A file that cannot be read is left out and named,
/// and the reading never throws: the hub serves the assessments, and nothing of the intake may
/// stop its start. Each test builds a small image in a folder of its own. The sources in it are
/// invented for the test: no source of the test set is opened here, but where a test says so.
/// </summary>
public sealed class RegistrationFilesTests : IDisposable
{
    private readonly string _image = Path.Combine(Path.GetTempPath(), "registration-image-" + Guid.NewGuid().ToString("N"));

    private const string PromptText = RegistrationTestFiles.PromptText;
    private static readonly string SchemaText = RegistrationTestFiles.SchemaText;
    private static readonly string ChecklistText = RegistrationTestFiles.ChecklistText;

    private const string SourceText = "Late fees by text message\n\nPatrons want to hear of a late fee by text message. A model picks the hour.\n";

    private static readonly string[] Sources = ["registration", "test-set", "sources"];

    public RegistrationFilesTests()
    {
        Put(PromptText, "prompts", "registration-draft-v1.md");
        Put("# assessment-v1\n\nAn assessment prompt.", "prompts", "assessment-v1.md");
        Put(SchemaText, "registration", "draft-v1.schema.json");
        Put(ChecklistText, "registration", "checklist.json");
        Put(SourceText, [.. Sources, "01-late-fees-note.txt"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_image))
        {
            Directory.Delete(_image, recursive: true);
        }
    }

    private void Put(string text, params string[] path) => Put(Encoding.UTF8.GetBytes(text), path);

    private void Put(byte[] bytes, params string[] path)
    {
        var file = Path.Combine([_image, .. path]);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllBytes(file, bytes);
    }

    [Fact]
    public void The_prompts_of_the_intake_the_schema_the_checklist_and_the_sources_are_read_each_with_the_hash_of_its_file()
    {
        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        var (version, prompt) = Assert.Single(files.Prompts);
        Assert.Equal("registration-draft-v1", version);
        Assert.Equal(RegistrationPrompt.Parse(PromptText), prompt.Prompt);
        Assert.Equal(RegistrationFiles.Sha256(PromptText), prompt.Sha256);
        Assert.Equal(SchemaText, files.SchemaJson);
        Assert.Equal(RegistrationFiles.Sha256(SchemaText), files.SchemaSha256);
        Assert.Equal(JsonValueKind.Object, files.Schema!.Value.ValueKind);
        Assert.Equal(RegistrationFiles.Sha256(ChecklistText), files.ChecklistSha256);
        Assert.Equal(RegistrationTestFiles.ChecklistVersion, files.ChecklistVersion);
        Assert.Equal(19, files.Checklist!.Value.GetProperty("facts").GetArrayLength());
        var (name, source) = Assert.Single(files.Sources);
        Assert.Equal("01-late-fees-note", name);
        Assert.Equal("01-late-fees-note.txt", source.FileName);
        Assert.Equal(RegistrationFiles.Text, source.Kind);
        Assert.False(source.Wrapped);
        Assert.Equal(Encoding.UTF8.GetBytes(SourceText), source.Bytes);
        Assert.Equal(RegistrationFiles.Sha256(SourceText), source.Sha256);
    }

    [Fact]
    public void A_source_is_a_text_file_a_word_file_or_a_pdf_by_its_ending_and_only_the_text_of_a_pdf_is_held_as_paragraphs()
    {
        // The bytes are not opened here: the kind is said from the name of the file alone.
        Put([0x50, 0x4B, 0x03, 0x04], [.. Sources, "02-service-sheet.docx"]);
        Put("%PDF-1.4 not a real one"u8.ToArray(), [.. Sources, "03-purchase-note.pdf"]);

        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        Assert.Equal(["01-late-fees-note", "02-service-sheet", "03-purchase-note"], files.Sources.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((RegistrationFiles.Text, false), (files.Sources["01-late-fees-note"].Kind, files.Sources["01-late-fees-note"].Wrapped));
        Assert.Equal((RegistrationFiles.Word, false), (files.Sources["02-service-sheet"].Kind, files.Sources["02-service-sheet"].Wrapped));
        Assert.Equal((RegistrationFiles.Pdf, true), (files.Sources["03-purchase-note"].Kind, files.Sources["03-purchase-note"].Wrapped));
        Assert.Equal("02-service-sheet.docx", files.Sources["02-service-sheet"].FileName);
        Assert.Equal(new byte[] { 0x50, 0x4B, 0x03, 0x04 }, files.Sources["02-service-sheet"].Bytes);
        Assert.Equal(RegistrationFiles.Sha256([0x50, 0x4B, 0x03, 0x04]), files.Sources["02-service-sheet"].Sha256);
        Assert.Equal(
            new[] { (".docx", "word"), (".pdf", "pdf"), (".txt", "text") },
            RegistrationFiles.Kinds.Select(kind => (kind.Key, kind.Value)).Order());
    }

    [Fact]
    public void A_file_an_editor_saved_with_a_byte_order_mark_is_read_all_the_same()
    {
        var mark = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);
        foreach (var (text, path) in new (string, string[])[]
                 {
                     (PromptText, ["prompts", "registration-draft-v1.md"]),
                     (SchemaText, ["registration", "draft-v1.schema.json"]),
                     (ChecklistText, ["registration", "checklist.json"]),
                     (SourceText, [.. Sources, "01-late-fees-note.txt"]),
                 })
        {
            File.WriteAllText(Path.Combine([_image, .. path]), text, mark);
        }

        Assert.Equal(0xEF, File.ReadAllBytes(Path.Combine(_image, "prompts", "registration-draft-v1.md"))[0]);
        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        Assert.Single(files.Prompts);
        Assert.Equal(SchemaText, files.SchemaJson);
        Assert.Equal(RegistrationTestFiles.ChecklistVersion, files.ChecklistVersion);
        Assert.NotNull(files.Checklist);
        var promptBytes = File.ReadAllBytes(Path.Combine(_image, "prompts", "registration-draft-v1.md"));
        Assert.Equal(RegistrationFiles.Sha256(promptBytes), files.Prompts["registration-draft-v1"].Sha256);
        Assert.NotEqual(RegistrationFiles.Sha256(PromptText), files.Prompts["registration-draft-v1"].Sha256);
        // The hash is of the bytes of the file, so it is not the hash of the text without the mark.
        Assert.NotEqual(RegistrationFiles.Sha256(SchemaText), files.SchemaSha256);
        Assert.NotEqual(RegistrationFiles.Sha256(ChecklistText), files.ChecklistSha256);
        // A source is kept as its bytes, mark and all: its text is taken when a run asks for it.
        var source = Assert.Single(files.Sources).Value;
        Assert.Equal(0xEF, source.Bytes[0]);
        Assert.NotEqual(RegistrationFiles.Sha256(SourceText), source.Sha256);
        Assert.Equal(RegistrationFiles.Sha256(source.Bytes), source.Sha256);
        Assert.Equal("abc", RegistrationFiles.TextOf([0xEF, 0xBB, 0xBF, 0x61, 0x62, 0x63]));
        Assert.Equal("abc", RegistrationFiles.TextOf("abc"u8.ToArray()));
        Assert.Equal("", RegistrationFiles.TextOf([]));
    }

    [Fact]
    public void The_hash_is_the_sha_256_of_the_bytes_in_small_letters()
    {
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", RegistrationFiles.Sha256("abc"));
        Assert.Equal(RegistrationFiles.Sha256("abc"), RegistrationFiles.Sha256("abc"u8.ToArray()));
    }

    [Fact]
    public void An_assessment_prompt_is_not_read_as_a_prompt_of_the_intake_and_a_prompt_of_the_intake_is_told_by_its_name()
    {
        Assert.DoesNotContain("assessment-v1", RegistrationFiles.Load(_image).Prompts.Keys);
        Assert.True(RegistrationFiles.IsPromptOfTheIntake(Path.Combine(_image, "prompts", "registration-draft-v1.md")));
        Assert.True(RegistrationFiles.IsPromptOfTheIntake("registration-draft-v12.md"));
        Assert.False(RegistrationFiles.IsPromptOfTheIntake(Path.Combine(_image, "prompts", "assessment-v1.md")));
        Assert.False(RegistrationFiles.IsPromptOfTheIntake(Path.Combine("registration-draft-v1", "assessment-v1.md")));
        Assert.False(RegistrationFiles.IsPromptOfTheIntake("Registration-draft-v1.md"));
        Assert.False(RegistrationFiles.IsPromptOfTheIntake("a-registration-draft-v1.md"));
    }

    [Fact]
    public void An_image_with_nothing_of_the_intake_reads_as_nothing_and_does_not_throw()
    {
        var files = RegistrationFiles.Load(Path.Combine(_image, "no-such-folder"));

        Assert.Empty(files.Prompts);
        Assert.Empty(files.Sources);
        Assert.Null(files.SchemaJson);
        Assert.Null(files.SchemaSha256);
        Assert.Null(files.Schema);
        Assert.Null(files.Checklist);
        Assert.Null(files.ChecklistSha256);
        Assert.Null(files.ChecklistVersion);
        Assert.Equal(
            ["draft-v1.schema.json: the schema of a draft is not in this image.", "checklist.json: the checklist is not in this image."],
            files.LeftOut);
        Assert.Empty(RegistrationFiles.None.Prompts);
        Assert.Empty(RegistrationFiles.None.Sources);
        Assert.Null(RegistrationFiles.None.SchemaJson);
        Assert.Null(RegistrationFiles.None.Checklist);
        Assert.Null(RegistrationFiles.None.ChecklistVersion);
        Assert.Empty(RegistrationFiles.None.LeftOut);
    }

    [Fact]
    public void A_base_folder_that_is_no_path_at_all_does_not_throw()
    {
        var files = RegistrationFiles.Load("\0");

        Assert.Empty(files.Prompts);
        Assert.Empty(files.Sources);
        Assert.NotEmpty(files.LeftOut);
    }

    [Fact]
    public void A_prompt_file_whose_heading_names_another_version_is_left_out()
    {
        Put(PromptText, "prompts", "registration-draft-v2.md");

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["registration-draft-v1"], files.Prompts.Keys);
        Assert.Contains("registration-draft-v2.md: its heading names registration-draft-v1", Assert.Single(files.LeftOut));
    }

    [Fact]
    public void A_prompt_file_that_can_not_be_read_is_left_out_with_the_reason_and_the_others_stay()
    {
        Put("# registration-draft-v3\n\nNo sections at all.", "prompts", "registration-draft-v3.md");
        Put("", "prompts", "registration-draft-v4.md");

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["registration-draft-v1"], files.Prompts.Keys);
        Assert.Equal(2, files.LeftOut.Count);
        Assert.StartsWith("registration-draft-v3.md: ", files.LeftOut[0]);
        Assert.StartsWith("registration-draft-v4.md: ", files.LeftOut[1]);
        Assert.Single(files.Sources);
        Assert.NotNull(files.SchemaJson);
        Assert.NotNull(files.Checklist);
    }

    [Fact]
    public void Two_prompt_files_of_the_intake_are_two_versions_and_each_keeps_the_hash_of_its_own_file()
    {
        Put(RegistrationTestFiles.AskingText, "prompts", "registration-draft-v2.md");

        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        Assert.Equal(["registration-draft-v1", "registration-draft-v2"], files.Prompts.Keys.Order(StringComparer.Ordinal));
        Assert.False(files.Prompts["registration-draft-v1"].Prompt.HasSecondAsk);
        Assert.True(files.Prompts["registration-draft-v2"].Prompt.HasSecondAsk);
        Assert.Equal(RegistrationFiles.Sha256(RegistrationTestFiles.AskingText), files.Prompts["registration-draft-v2"].Sha256);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    public void A_schema_that_is_no_json_object_is_left_out_and_the_rest_is_read(string schema)
    {
        Put(schema, "registration", "draft-v1.schema.json");

        var files = RegistrationFiles.Load(_image);

        Assert.Null(files.SchemaJson);
        Assert.Null(files.SchemaSha256);
        Assert.Null(files.Schema);
        Assert.StartsWith("draft-v1.schema.json: the schema of a draft ", Assert.Single(files.LeftOut));
        Assert.Single(files.Prompts);
        Assert.Single(files.Sources);
        Assert.NotNull(files.Checklist);
        Assert.Equal(RegistrationTestFiles.ChecklistVersion, files.ChecklistVersion);
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("[1, 2]")]
    [InlineData("")]
    public void A_checklist_that_is_no_json_object_is_left_out_and_the_rest_is_read(string checklist)
    {
        Put(checklist, "registration", "checklist.json");

        var files = RegistrationFiles.Load(_image);

        Assert.Null(files.Checklist);
        Assert.Null(files.ChecklistSha256);
        Assert.Null(files.ChecklistVersion);
        Assert.StartsWith("checklist.json: the checklist ", Assert.Single(files.LeftOut));
        Assert.Single(files.Prompts);
        Assert.Single(files.Sources);
        Assert.Equal(SchemaText, files.SchemaJson);
    }

    [Theory]
    [InlineData("""{"facts":[{"id":"purpose"}]}""")]
    [InlineData("""{"version":"3","facts":[{"id":"purpose"}]}""")]
    [InlineData("""{"version":3.5,"facts":[{"id":"purpose"}]}""")]
    [InlineData("""{"version":null,"facts":[{"id":"purpose"}]}""")]
    [InlineData("""{"version":3}""")]
    [InlineData("""{"version":3,"facts":{"purpose":{}}}""")]
    [InlineData("""{"version":3,"facts":"none"}""")]
    [InlineData("{}")]
    public void A_checklist_with_no_version_or_no_list_of_facts_is_left_out_whole_and_the_line_says_so(string checklist)
    {
        Put(checklist, "registration", "checklist.json");

        var files = RegistrationFiles.Load(_image);

        // Nothing of it stays: a hash with no checklist would name a file the hub did not use.
        Assert.Null(files.Checklist);
        Assert.Null(files.ChecklistSha256);
        Assert.Null(files.ChecklistVersion);
        Assert.Equal("checklist.json: the checklist names no version or holds no list of facts.", Assert.Single(files.LeftOut));
        Assert.Single(files.Prompts);
        Assert.Single(files.Sources);
        Assert.NotNull(files.Schema);
    }

    [Fact]
    public void A_checklist_with_a_version_and_a_list_of_facts_is_read_with_that_version()
    {
        Put("""{"version":7,"facts":[]}""", "registration", "checklist.json");

        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        Assert.Equal(7, files.ChecklistVersion);
        Assert.Equal(RegistrationFiles.Sha256("""{"version":7,"facts":[]}"""), files.ChecklistSha256);
        Assert.Equal(0, files.Checklist!.Value.GetProperty("facts").GetArrayLength());
    }

    [Theory]
    [InlineData("Late-Fees.txt")]
    [InlineData("late fees.txt")]
    [InlineData("-late.txt")]
    [InlineData("late_fees.pdf")]
    [InlineData("late.fees.docx")]
    public void A_source_file_whose_name_is_no_source_name_is_left_out(string fileName)
    {
        Put(SourceText, [.. Sources, fileName]);

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["01-late-fees-note"], files.Sources.Keys);
        Assert.Equal(
            $"{fileName}: the file name is not the name of a source of the test set, or its ending is none of .txt, .docx and .pdf.",
            Assert.Single(files.LeftOut));
    }

    [Theory]
    [InlineData("02-expected-rows.md")]
    [InlineData("02-old-word-file.doc")]
    [InlineData("02-table.json")]
    [InlineData("02-shouting.TXT")]
    [InlineData("02-shouting.Pdf")]
    [InlineData("02-no-ending")]
    [InlineData("02-two-endings.txt.md")]
    public void A_file_with_another_ending_is_no_source_and_the_line_holds_no_word_of_it(string fileName)
    {
        Put("The secret words of a file that is no source.", [.. Sources, fileName]);

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["01-late-fees-note"], files.Sources.Keys);
        var line = Assert.Single(files.LeftOut);
        Assert.StartsWith(fileName + ": the file name is not the name of a source of the test set, or its ending is none of", line);
        Assert.DoesNotContain("secret", line);
    }

    [Theory]
    [InlineData(".docx", ".txt")]
    [InlineData(".pdf", ".txt")]
    [InlineData(".docx", ".pdf")]
    public void Two_files_with_one_name_and_different_endings_are_both_left_out_with_a_line(string first, string second)
    {
        // A request names a source without its ending, so the hub would have to choose.
        Put(SourceText, [.. Sources, "02-twin" + first]);
        Put(SourceText, [.. Sources, "02-twin" + second]);

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["01-late-fees-note"], files.Sources.Keys);
        var line = Assert.Single(files.LeftOut);
        Assert.Contains("02-twin" + first, line);
        Assert.Contains("02-twin" + second, line);
        Assert.Contains("neither is read", line);
        Assert.DoesNotContain("Patrons", line);
    }

    [Fact]
    public void Three_files_with_one_name_are_all_left_out_and_the_third_is_not_taken_in_place_of_the_two()
    {
        Put(SourceText, [.. Sources, "02-twin.docx"]);
        Put(SourceText, [.. Sources, "02-twin.pdf"]);
        Put(SourceText, [.. Sources, "02-twin.txt"]);

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["01-late-fees-note"], files.Sources.Keys);
        Assert.Equal(2, files.LeftOut.Count);
        Assert.All(files.LeftOut, line => Assert.Contains("neither is read", line));
        Assert.StartsWith("02-twin.pdf: ", files.LeftOut[0]);
        Assert.StartsWith("02-twin.txt: ", files.LeftOut[1]);
    }

    [Fact]
    public void Only_the_files_of_the_folder_of_the_sources_are_read_and_nothing_beside_it()
    {
        Put("| 01-1 | title | stated | `an expected answer` | |", "registration", "test-set", "expected", "01.md");
        Put("An expected answer in a text file.", "registration", "test-set", "expected", "02-rows.txt");
        Put("A source in another folder.", "registration", "test-set", "held-back", "03-elsewhere.txt");
        Put("A source in a folder under the sources.", [.. Sources, "deeper", "04-deeper.txt"]);
        Put("# The test set\n\nA page.", "registration", "test-set", "README.md");
        Put("""{"cases":[]}""", "registration", "draft-v1.cases.json");

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["01-late-fees-note"], files.Sources.Keys);
        Assert.Empty(files.LeftOut);
    }

    [Fact]
    public void Nothing_throws_whatever_the_files_hold()
    {
        Put([0xFF, 0xFE, 0x00, 0x00, 0xC3, 0x28], "prompts", "registration-draft-v5.md");
        Put([0xFF, 0xFE, 0x00, 0x00], "registration", "draft-v1.schema.json");
        Put([0x00], "registration", "checklist.json");
        Put([], [.. Sources, "05-empty.txt"]);
        Put([0xFF, 0xFE, 0x00], [.. Sources, "06-no-text.pdf"]);

        var files = RegistrationFiles.Load(_image);

        Assert.Equal(["registration-draft-v1"], files.Prompts.Keys);
        Assert.Null(files.SchemaJson);
        Assert.Null(files.Checklist);
        Assert.Null(files.ChecklistVersion);
        Assert.Equal(3, files.LeftOut.Count);
        Assert.StartsWith("registration-draft-v5.md: ", files.LeftOut[0]);
        Assert.StartsWith("draft-v1.schema.json: ", files.LeftOut[1]);
        Assert.StartsWith("checklist.json: ", files.LeftOut[2]);
        // A source is bytes until a run asks for its text: an empty file and a file that is no
        // PDF are kept, and the run that names one ends with the reason.
        Assert.Equal(["01-late-fees-note", "05-empty", "06-no-text"], files.Sources.Keys.Order(StringComparer.Ordinal));
        Assert.Empty(files.Sources["05-empty"].Bytes);
    }

    // ---- The repository is laid out as the image is ----

    private static readonly string ProjectFile = Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Gatehouse.Hub.csproj");

    // Every file the project file copies from registration/: what it includes, where it puts it.
    private static List<(string Include, string? Link, string? Copy)> CopiedOfTheIntake() =>
        [.. XDocument.Load(ProjectFile).Descendants("Content")
            .Where(item => item.Attribute("Include")!.Value.Contains("registration", StringComparison.OrdinalIgnoreCase))
            .SelectMany(item => item.Attribute("Include")!.Value.Split(';')
                .Select(include => (include.Trim(), item.Attribute("Link")?.Value, item.Attribute("CopyToOutputDirectory")?.Value)))];

    [Fact]
    public void The_hub_looks_where_the_project_file_puts_the_files()
    {
        var project = File.ReadAllText(ProjectFile);

        Assert.Contains("Link=\"" + string.Join('/', RegistrationFiles.Folder) + "/%(Filename)%(Extension)\"", project);
        Assert.Contains("Link=\"" + string.Join('/', RegistrationFiles.SourcesFolder) + "/%(Filename)%(Extension)\"", project);
        Assert.Contains("LinkBase=\"" + RegistrationFiles.PromptsFolder + "\"", project);
        Assert.True(File.Exists(Path.Combine([RepoFiles.Root, .. RegistrationFiles.Folder, RegistrationFiles.SchemaFile])));
        Assert.True(File.Exists(Path.Combine([RepoFiles.Root, .. RegistrationFiles.Folder, RegistrationFiles.ChecklistFile])));
    }

    [Fact]
    public void The_project_file_ships_the_schema_the_checklist_and_the_source_files_and_nothing_else_of_the_intake()
    {
        const string here = "registration/%(Filename)%(Extension)";
        const string sources = "registration/test-set/sources/%(Filename)%(Extension)";

        var copied = CopiedOfTheIntake();

        // The schema and the checklist by their names, and the development sources by the three
        // endings a source has. No pattern takes a .md file, which is what an expected row is,
        // none takes the cases beside the schema, and none takes a held out source: the door and
        // the hub draft from any source the image holds.
        Assert.Equal(
            new (string, string?, string?)[]
            {
                ("../../registration/checklist.json", here, "PreserveNewest"),
                ("../../registration/draft-v1.schema.json", here, "PreserveNewest"),
                ("../../registration/test-set/sources/*.docx", sources, "PreserveNewest"),
                ("../../registration/test-set/sources/*.pdf", sources, "PreserveNewest"),
                ("../../registration/test-set/sources/*.txt", sources, "PreserveNewest"),
            },
            copied.OrderBy(item => item.Include, StringComparer.Ordinal));
        Assert.All(copied, item =>
        {
            Assert.DoesNotContain(".md", item.Include);
            Assert.DoesNotContain("cases", item.Include);
            Assert.DoesNotContain("expected", item.Include);
            Assert.DoesNotContain("held-out", item.Include);
            Assert.DoesNotContain("**", item.Include);
            Assert.DoesNotContain("*.json", item.Include);
            Assert.DoesNotContain("*.*", item.Include);
        });
        Assert.Equal("draft-v1.schema.json", RegistrationFiles.SchemaFile);
        Assert.Equal("checklist.json", RegistrationFiles.ChecklistFile);
        Assert.Equal(RegistrationFiles.Kinds.Keys.Order(), copied.Where(item => item.Include.Contains("/sources/")).Select(item => Path.GetExtension(item.Include)).Order());
    }

    [Fact]
    public void The_build_of_the_image_brings_the_folder_of_the_intake_and_the_project_file_chooses_from_it()
    {
        var dockerfile = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Dockerfile"));

        Assert.Contains("\nCOPY registration/ registration/\n", dockerfile.Replace("\r\n", "\n"));
        // Only what the publish made reaches the image, never the folder as it is.
        Assert.Contains("COPY --from=build /app .", dockerfile);
        Assert.DoesNotContain("COPY --from=build /src", dockerfile);
    }

    [Fact]
    public void An_image_made_as_the_project_file_says_holds_the_real_files_and_the_hub_reads_them_with_no_line_left_out()
    {
        // The image as a publish makes it: each pattern of the
        // project file is followed from the folder of the project, and each file it finds is
        // put where its Link says. The bytes of a source are copied and never shown.
        var project = Path.GetDirectoryName(ProjectFile)!;
        foreach (var (include, link, _) in CopiedOfTheIntake())
        {
            var from = Path.GetFullPath(Path.Combine(project, Path.GetDirectoryName(include)!));
            foreach (var file in Directory.GetFiles(from, Path.GetFileName(include)))
            {
                var to = link!.Replace("%(Filename)%(Extension)", Path.GetFileName(file));
                Put(File.ReadAllBytes(file), to.Split('/'));
            }
        }

        // The prompts of the intake the repository holds: none before the first is written.
        var prompts = Directory.GetFiles(Path.Combine(RepoFiles.Root, "prompts"), RegistrationPrompt.VersionPrefix + "*.md");
        File.Delete(Path.Combine(_image, "prompts", "registration-draft-v1.md"));
        File.Delete(Path.Combine([_image, .. Sources, "01-late-fees-note.txt"]));
        foreach (var prompt in prompts)
        {
            Put(File.ReadAllBytes(prompt), "prompts", Path.GetFileName(prompt));
        }

        var files = RegistrationFiles.Load(_image);

        Assert.Empty(files.LeftOut);
        Assert.Equal(prompts.Length, files.Prompts.Count);
        Assert.Equal(File.ReadAllText(Path.Combine(RepoFiles.Root, "registration", "draft-v1.schema.json")), files.SchemaJson);
        Assert.Equal(RegistrationTestFiles.ChecklistVersion, files.ChecklistVersion);
        Assert.Equal(19, files.Checklist!.Value.GetProperty("facts").GetArrayLength());

        // The 9 development sources, each by the name a run asks for, and no other file.
        var real = Directory.GetFiles(Path.Combine([RepoFiles.Root, .. Sources]));
        Assert.Equal(9, real.Length);
        Assert.Equal(real.Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal), files.Sources.Keys.Order(StringComparer.Ordinal));
        Assert.All(files.Sources, source =>
        {
            Assert.True(DraftEvaluationRequest.IsSourceName(source.Key), source.Key);
            Assert.NotEmpty(source.Value.Bytes);
        });
        Assert.Equal(RegistrationFiles.Word, files.Sources["04-card-screener-service-sheet"].Kind);
        Assert.Equal(RegistrationFiles.Pdf, files.Sources["05-people-counter-purchase-note"].Kind);
        Assert.Equal(7, files.Sources.Values.Count(source => source.Kind == RegistrationFiles.Text));

        // What the image holds of the intake is those files and nothing else: no row, no case.
        var held = Directory.GetFiles(Path.Combine(_image, "registration"), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(_image, file).Replace('\\', '/')).ToList();
        Assert.Equal(11, held.Count);
        Assert.DoesNotContain(held, file => file.EndsWith(".md", StringComparison.OrdinalIgnoreCase) || file.Contains("cases") || file.Contains("expected"));
    }

    [Fact]
    public void Every_source_of_the_test_set_has_a_name_an_evaluation_run_can_ask_for_and_no_two_have_one_name()
    {
        // Only the names of the files. No held out source is opened here, and none ships yet.
        // On the day they do, they go to one folder with the others: a name that is there
        // twice would leave the hub with neither, and a file with another ending would not ship.
        var names = new List<string>();
        foreach (var folder in new[] { "sources", "held-out" })
        {
            var path = Path.Combine(RepoFiles.Root, "registration", "test-set", folder);
            if (Directory.Exists(path))
            {
                names.AddRange(Directory.GetFiles(path).Select(file => Path.GetFileName(file)!)
                    .Where(name => folder == "sources" || !name.EndsWith(".md", StringComparison.Ordinal)));
            }
        }

        Assert.True(names.Count >= 9, "the development sources are 9");
        Assert.All(names, name =>
        {
            Assert.True(DraftEvaluationRequest.IsSourceName(Path.GetFileNameWithoutExtension(name)), name);
            Assert.True(RegistrationFiles.Kinds.ContainsKey(Path.GetExtension(name)), name);
        });
        Assert.Equal(names.Count, names.Select(Path.GetFileNameWithoutExtension).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_start_of_the_hub_keeps_the_prompts_of_the_intake_out_of_the_catalog_of_assessment_prompts()
    {
        var program = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Program.cs"));
        var loop = program[program.IndexOf("var promptCatalog", StringComparison.Ordinal)..program.IndexOf("RegistrationFiles.Load(", StringComparison.Ordinal)];

        Assert.Contains("if (RegistrationFiles.IsPromptOfTheIntake(file))", loop);
        Assert.True(
            loop.IndexOf("RegistrationFiles.IsPromptOfTheIntake(file)", StringComparison.Ordinal) < loop.IndexOf("AssessmentPrompt.Parse", StringComparison.Ordinal));
        Assert.Contains("RegistrationFiles.Load(AppContext.BaseDirectory)", program);
        Assert.Contains("builder.Services.AddSingleton(registrationFiles);", program);
        Assert.Contains("builder.Services.AddSingleton<IRegistrationDraftSpoke, RegistrationDraftSpoke>();", program);
    }

    [Fact]
    public void A_file_of_prompts_that_is_neither_an_assessment_prompt_nor_a_prompt_of_the_intake_is_left_out_of_the_catalog_and_stops_no_start()
    {
        // The start of the hub reads every other file of prompts/ as an assessment prompt, and
        // leaves out one that stops with one of two kinds of error. A file of another kind that
        // still ships must stop that way, or be read as what it is not.
        foreach (var file in Directory.GetFiles(Path.Combine(RepoFiles.Root, "prompts"), "*.md"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (RegistrationFiles.IsPromptOfTheIntake(file) || name.StartsWith("assessment-v", StringComparison.Ordinal))
            {
                continue;
            }

            Exception? stopped = null;
            try
            {
                AssessmentPrompt.Parse(File.ReadAllText(file));
            }
            catch (Exception problem)
            {
                stopped = problem;
            }

            Assert.True(stopped is InvalidOperationException or ArgumentException, $"{name}: {stopped?.GetType().Name ?? "read as an assessment prompt"}");
        }
    }
}
