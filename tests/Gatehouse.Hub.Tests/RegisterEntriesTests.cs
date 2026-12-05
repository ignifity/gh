using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The register entries that ship with the hub, for evaluation runs that name one in place of a
/// card (spoke-design decision 24). The hub reads a registration from a file here, so a file
/// that is not an entry must be left out and named, never half read.
/// </summary>
public class RegisterEntriesTests : IDisposable
{
    private readonly List<string> made = [];

    private const string Kettle =
        """{"title":"Tamarack Kettle Watcher","intendedUse":"Tells the staff room when the kettle has boiled.","riskTier":"Level I","frameworks":"AI Strategy","description":"A sensor and a small model."}""";

    private string Folder(params (string Name, string Text)[] files)
    {
        var folder = Path.Combine(Path.GetTempPath(), "gatehouse-register-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        made.Add(folder);
        foreach (var (name, text) in files)
        {
            File.WriteAllText(Path.Combine(folder, name), text);
        }

        return folder;
    }

    /// <summary>The folders a test made are taken away again when it has run, so that a run of the
    /// tests leaves nothing behind. Until 15 November 2026 each run left one folder for each call.</summary>
    public void Dispose()
    {
        foreach (var folder in made.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public void A_folder_a_test_made_is_gone_when_the_test_has_run()
    {
        var folder = Folder(("one.json", "{}"));
        Assert.True(Directory.Exists(folder));

        Dispose();

        Assert.False(Directory.Exists(folder));
        Assert.StartsWith(Path.GetTempPath(), folder);
    }

    [Fact]
    public void An_entry_is_read_as_the_registration_of_a_card()
    {
        var entries = RegisterEntries.Load(Folder(("kettle-watcher.json", Kettle)));

        Assert.True(entries.TryGet("kettle-watcher", out var registration));
        Assert.Equal("Tamarack Kettle Watcher", registration.Title);
        Assert.Equal("Tells the staff room when the kettle has boiled.", registration.IntendedUse);
        Assert.Equal("Level I", registration.RiskTier);
        Assert.Equal("AI Strategy", registration.Frameworks);
        Assert.Equal("A sensor and a small model.", registration.Description);
        Assert.Equal(AzureDevOpsWorkItemGate.AiSystemType, registration.WorkItemType);
        Assert.Equal(0, registration.Revision);
        Assert.Equal("", registration.Tags);
        Assert.Empty(entries.Unreadable);
    }

    [Fact]
    public void An_entry_without_an_owner_says_so_and_one_with_an_owner_keeps_it()
    {
        var entries = RegisterEntries.Load(Folder(
            ("kettle-watcher.json", Kettle),
            ("tea-brewer.json", Kettle.Replace("{\"title\"", "{\"owner\":\"Tea Room Lead\",\"title\""))));

        Assert.True(entries.TryGet("kettle-watcher", out var plain));
        Assert.True(entries.TryGet("tea-brewer", out var owned));
        Assert.Equal(RegisterEntries.NoOwner, plain.Owner);
        Assert.Equal("Tea Room Lead", owned.Owner);
    }

    [Fact]
    public void The_names_are_the_file_names_in_order()
    {
        var entries = RegisterEntries.Load(Folder(("tea-brewer.json", Kettle), ("kettle-watcher.json", Kettle)));

        Assert.Equal(["kettle-watcher", "tea-brewer"], entries.Names);
    }

    [Theory]
    [InlineData("not json at all", "it is not valid JSON")]
    [InlineData("[1, 2]", "it is not a JSON object")]
    [InlineData("""{"title":"T","intendedUse":"U","riskTier":"Level I","frameworks":"AI Strategy"}""", "it has no description")]
    [InlineData("""{"title":"   ","intendedUse":"U","riskTier":"Level I","frameworks":"AI Strategy","description":"D"}""", "it has no title")]
    [InlineData("""{"title":"T","intendedUse":7,"riskTier":"Level I","frameworks":"AI Strategy","description":"D"}""", "it has no intendedUse")]
    [InlineData("""{"title":"T","intendedUse":"U","frameworks":"AI Strategy","description":"D"}""", "it has no riskTier")]
    [InlineData("""{"title":"T","intendedUse":"U","riskTier":"Level I","frameworks":"","description":"D"}""", "it has no frameworks")]
    public void A_file_that_is_not_an_entry_is_left_out_and_named_with_the_reason(string text, string reason)
    {
        var entries = RegisterEntries.Load(Folder(("broken.json", text), ("kettle-watcher.json", Kettle)));

        Assert.False(entries.TryGet("broken", out _));
        Assert.True(entries.TryGet("kettle-watcher", out _));
        Assert.Contains(reason, Assert.Single(entries.Unreadable));
        Assert.StartsWith("broken.json: ", Assert.Single(entries.Unreadable));
    }

    [Fact]
    public void A_file_whose_name_is_not_the_name_of_an_entry_is_left_out()
    {
        var entries = RegisterEntries.Load(Folder(("Kettle Watcher.json", Kettle)));

        Assert.Empty(entries.Names);
        Assert.Contains("file name", Assert.Single(entries.Unreadable));
    }

    [Fact]
    public void Only_the_json_files_of_the_folder_itself_are_read()
    {
        var folder = Folder(("kettle-watcher.json", Kettle), ("README.md", "# not an entry"));
        Directory.CreateDirectory(Path.Combine(folder, "expected"));
        File.WriteAllText(Path.Combine(folder, "expected", "answers.json"), Kettle);

        var entries = RegisterEntries.Load(folder);

        Assert.Equal(["kettle-watcher"], entries.Names);
        Assert.Empty(entries.Unreadable);
    }

    [Fact]
    public void A_folder_that_is_not_there_holds_no_entry()
    {
        var entries = RegisterEntries.Load(Path.Combine(Path.GetTempPath(), "gatehouse-no-such-folder-" + Guid.NewGuid().ToString("N")));

        Assert.Empty(entries.Names);
        Assert.Empty(entries.Unreadable);
        Assert.False(entries.TryGet("kettle-watcher", out _));
    }

    [Fact]
    public void None_holds_no_entry()
    {
        Assert.Empty(RegisterEntries.None.Names);
        Assert.False(RegisterEntries.None.TryGet("kettle-watcher", out _));
    }

    // ---- The real files, and how they reach the image ----

    private static IEnumerable<string> RealFiles() =>
        Directory.GetFiles(Path.Combine(RepoFiles.Root, "register"), "*.json")
            .Concat(Directory.GetFiles(Path.Combine(RepoFiles.Root, "register", "off-board"), "*.json"));

    [Fact]
    public void Every_entry_of_the_repository_is_readable_and_has_a_name_the_event_can_carry()
    {
        var files = RealFiles().ToArray();

        Assert.True(files.Length >= 12, "eight entries of the board and four kept off it");
        foreach (var file in files)
        {
            var (registration, problem) = RegisterEntries.Parse(File.ReadAllText(file));
            Assert.True(registration is not null, $"{Path.GetFileName(file)}: {problem}");
            Assert.True(EvaluationRequest.IsEntryName(Path.GetFileNameWithoutExtension(file)), Path.GetFileName(file));
        }
    }

    [Fact]
    public void No_two_entries_share_a_name_because_the_image_holds_them_in_one_folder()
    {
        var names = RealFiles().Select(Path.GetFileNameWithoutExtension).ToArray();

        Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void The_project_file_ships_both_folders_of_entries_and_not_the_answers()
    {
        var project = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Gatehouse.Hub.csproj"));

        Assert.Contains("""<Content Include="../../register/*.json" Link="register/%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />""", project);
        Assert.Contains("""<Content Include="../../register/off-board/*.json" Link="register/%(Filename)%(Extension)" CopyToOutputDirectory="PreserveNewest" />""", project);
        // Nothing else of the register is copied: no line that includes files names the answers
        // or takes the whole folder.
        Assert.DoesNotMatch(@"Include=""[^""]*expected", project);
        Assert.DoesNotMatch(@"Include=""[^""]*register/\*\*", project);
    }

    [Fact]
    public void The_image_is_built_with_the_register_folder_and_a_new_entry_deploys_the_hub()
    {
        var dockerfile = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Dockerfile"));
        var deploy = File.ReadAllText(Path.Combine(RepoFiles.Root, ".github", "workflows", "deploy.yml"));

        Assert.Contains("COPY register/ register/", dockerfile);
        Assert.True(
            dockerfile.IndexOf("COPY register/ register/", StringComparison.Ordinal) < dockerfile.IndexOf("RUN dotnet publish", StringComparison.Ordinal),
            "the entries must be there before the publish that copies them");
        Assert.Contains("      - 'register/*.json'", deploy);
        Assert.Contains("      - 'register/off-board/**'", deploy);
    }
}
