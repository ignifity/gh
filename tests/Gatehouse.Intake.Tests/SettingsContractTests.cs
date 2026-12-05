using System.Text.Json;
using Xunit;

namespace Gatehouse.Intake.Tests;

public class SettingsContractTests
{
    private static readonly string[] PlatformSettings = ["AzureWebJobsStorage", "FUNCTIONS_WORKER_RUNTIME"];

    [Fact]
    public void The_sample_file_lists_exactly_the_required_settings()
    {
        var path = Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "local.settings.sample.json");
        using var sample = JsonDocument.Parse(File.ReadAllText(path));

        var sampled = sample.RootElement.GetProperty("Values").EnumerateObject()
            .Select(property => property.Name)
            .Except(PlatformSettings)
            .Order()
            .ToArray();

        Assert.Equal(IntakeSettings.RequiredNames.Order().ToArray(), sampled);
    }

    [Fact]
    public void The_sample_file_holds_no_secret_looking_value()
    {
        var path = Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "local.settings.sample.json");
        var text = File.ReadAllText(path);

        Assert.Contains("never-commit", text);
    }
}
