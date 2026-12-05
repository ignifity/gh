using Microsoft.Extensions.Configuration;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The one inbound secret is a Key Vault reference (infra/09-intake.bicep). When the platform
/// cannot resolve a reference, it hands the app the reference itself (Microsoft Learn, Use Key
/// Vault references as app settings, read 13 November 2026). Until 13 November 2026 the Intake
/// took that text as the secret: a caller who knew the names of the vault and of the secret
/// could then pass as Azure DevOps (finding F31). These tests hold that the app stops instead.
/// </summary>
public class SecretSettingTests
{
    private const string Reference = "@Microsoft.KeyVault(SecretUri=https://vault.example/secrets/servicehook-header)";

    private static IConfiguration Settings(string? hook)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["APPCONFIG_ENDPOINT"] = "https://config.example",
            ["EVENTGRID_TOPIC_ENDPOINT"] = "https://topic.example/api/events",
            ["COSMOS_ENDPOINT"] = "https://cosmos.example",
            ["SERVICEHOOK_HEADER_VALUE"] = hook,
            ["AZURE_CLIENT_ID"] = "an-identity",
        };
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Fact]
    public void A_secret_that_is_there_is_read_as_it_is()
    {
        var settings = IntakeSettings.Read(Settings("3f9c0d5e7a"));

        Assert.Equal("3f9c0d5e7a", settings.ServiceHookHeaderValue);
    }

    [Fact]
    public void A_reference_that_was_not_resolved_stops_the_app_and_is_not_taken_as_the_secret()
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => IntakeSettings.Read(Settings(Reference)));

        Assert.Contains("SERVICEHOOK_HEADER_VALUE was not resolved", refusal.Message);
        Assert.Contains("Nothing is taken until it resolves", refusal.Message);
        Assert.Contains("Key Vault Secrets User", refusal.Message);
    }

    [Fact]
    public void The_refusal_does_not_repeat_the_reference()
    {
        // The message goes to the log. It names the setting and the fix, and not the vault.
        var refusal = Assert.Throws<InvalidOperationException>(() => IntakeSettings.Read(Settings(Reference)));

        Assert.DoesNotContain("vault.example", refusal.Message);
    }

    [Theory]
    [InlineData("@Microsoft.KeyVault(VaultName=vault;SecretName=servicehook-header)")]
    [InlineData("@microsoft.keyvault(SecretUri=https://vault.example/secrets/servicehook-header)")]
    [InlineData("  @Microsoft.KeyVault(SecretUri=https://vault.example/secrets/servicehook-header)")]
    [InlineData("@Microsoft.KeyVault(")]
    public void Every_form_of_a_reference_is_refused(string value)
    {
        Assert.True(IntakeSettings.IsUnresolvedReference(value));
        Assert.Throws<InvalidOperationException>(() => IntakeSettings.Read(Settings(value)));
    }

    [Theory]
    [InlineData("3f9c0d5e7a")]
    [InlineData("a-secret-that-ends-with-@Microsoft.KeyVault(")]
    [InlineData("Microsoft.KeyVault(SecretUri=x)")]
    [InlineData("@Microsoft.AppConfiguration(Endpoint=https://config.example; Key=hook)")]
    public void A_value_that_is_no_Key_Vault_reference_is_not_taken_for_one(string value)
    {
        Assert.False(IntakeSettings.IsUnresolvedReference(value));
        Assert.Equal(value, IntakeSettings.Read(Settings(value)).ServiceHookHeaderValue);
    }

    [Fact]
    public void Nothing_at_all_is_no_reference()
    {
        Assert.False(IntakeSettings.IsUnresolvedReference(null));
        Assert.False(IntakeSettings.IsUnresolvedReference(""));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_secret_that_is_missing_still_stops_the_app(string? value)
    {
        var refusal = Assert.Throws<InvalidOperationException>(() => IntakeSettings.Read(Settings(value)));

        Assert.Contains("Missing SERVICEHOOK_HEADER_VALUE", refusal.Message);
    }
}
