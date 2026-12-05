using System.Text.Json;
using Xunit;

namespace Gatehouse.Hub.Tests;

public class SettingsContractTests
{
    [Fact]
    public void The_sample_file_lists_exactly_the_required_settings()
    {
        var path = Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "env.sample.json");
        using var sample = JsonDocument.Parse(File.ReadAllText(path));

        var sampled = sample.RootElement.EnumerateObject()
            .Select(property => property.Name)
            .Order()
            .ToArray();

        Assert.Equal(HubSettings.RequiredNames.Order().ToArray(), sampled);
    }

    [Fact]
    public void The_agent_keys_are_seeded_in_the_bicep_file()
    {
        var bicep = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "05-appconfig.bicep"));

        Assert.Contains(HubOptions.AssessmentKey, bicep);
        Assert.Contains(HubOptions.RequirementsKey, bicep);
        Assert.Contains(HubOptions.AssessmentModelKey, bicep);
        Assert.Contains(HubOptions.AssessmentSnapshotKey, bicep);
    }

    /// <summary>The seed is what a rebuild deploys, so it must equal what is live: on 9 Nov 2026
    /// the live store ran assessment-v3 at snap-dfeb22fd3bcf34d3 while the seed still said
    /// assessment-v1 at snap-128e8460f7d15506, and a teardown and rebuild would have rolled the
    /// hub back without a word (findings list F3). Change both together, by pull request.
    /// Since the second pin of 11 Nov 2026 the live store ran assessment-v11 at snap-0dc5fea249299ab9.
    /// For part of 13 Nov 2026 it ran at snap-2f81eba62891b4b9, which held a seventh document for the
    /// time it took to show how a framework is retired. The retirement gave snap-0dc5fea249299ab9
    /// again, and the owner pinned it again that day.</summary>
    [Fact]
    public void The_seeded_prompt_version_names_a_prompt_file_whose_heading_agrees()
    {
        var bicep = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "05-appconfig.bicep"));
        Assert.Contains($"key: '{HubOptions.AssessmentKey}', value: 'assessment-v11'", bicep);

        var prompt = Gatehouse.Core.AssessmentPrompt.Parse(
            File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v11.md")));
        Assert.Equal("assessment-v11", prompt.Version);
    }

    [Fact]
    public void The_seeded_snapshot_is_the_one_the_hub_runs_against()
    {
        var bicep = File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "05-appconfig.bicep"));

        Assert.Contains($"key: '{HubOptions.AssessmentSnapshotKey}', value: 'snap-0dc5fea249299ab9'", bicep);
    }
}

/// <summary>Finds the repository root from the test output directory, in CI and locally.</summary>
public static class RepoFiles
{
    public static string Root { get; } = Find();

    private static string Find()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "infra"))
                && Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory);
    }
}
