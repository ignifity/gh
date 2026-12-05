using Microsoft.Extensions.Configuration;

namespace Gatehouse.Intake;

/// <summary>
/// Every app setting the Function needs. Required values have no defaults: a missing one
/// stops startup with a message that names the fix. local.settings.sample.json lists the
/// same names, and a test keeps the two equal.
/// </summary>
public sealed record IntakeSettings(
    string AppConfigEndpoint,
    string EventGridTopicEndpoint,
    string CosmosEndpoint,
    string ServiceHookHeaderValue,
    string ManagedIdentityClientId)
{
    /// <summary>The inbound header name is fixed in code, like the recipe marker. Only its value is a secret.</summary>
    public const string HeaderName = "X-Gatehouse-Hook";

    /// <summary>Database and container names are product constants; infra/06-cosmos.bicep creates them.</summary>
    public const string CosmosDatabase = "gatehouse";
    public const string DeliveriesContainer = "deliveries";

    public static readonly IReadOnlyList<string> RequiredNames =
    [
        "APPCONFIG_ENDPOINT",
        "EVENTGRID_TOPIC_ENDPOINT",
        "COSMOS_ENDPOINT",
        "SERVICEHOOK_HEADER_VALUE",
        "AZURE_CLIENT_ID",
    ];

    /// <summary>
    /// How a Key Vault reference begins. When the platform cannot resolve a reference, it hands
    /// the app the reference itself in place of the secret (Microsoft Learn, Use Key Vault
    /// references as app settings, Troubleshoot Key Vault references, read 13 November 2026).
    /// That text is no secret: it is made of the names of the vault and of the secret. Taken as
    /// the value of the header, it would let anyone who knows those two names pass as Azure
    /// DevOps, while Azure DevOps itself, which sends the secret, would be refused.
    /// </summary>
    public const string KeyVaultReference = "@Microsoft.KeyVault(";

    public static IntakeSettings Read(IConfiguration configuration) => new(
        Require(configuration, "APPCONFIG_ENDPOINT"),
        Require(configuration, "EVENTGRID_TOPIC_ENDPOINT"),
        Require(configuration, "COSMOS_ENDPOINT"),
        RequireSecret(configuration, "SERVICEHOOK_HEADER_VALUE"),
        Require(configuration, "AZURE_CLIENT_ID"));

    /// <summary>True when the value is a Key Vault reference and not what it refers to.</summary>
    public static bool IsUnresolvedReference(string? value) =>
        value is not null && value.TrimStart().StartsWith(KeyVaultReference, StringComparison.OrdinalIgnoreCase);

    /// <summary>A secret that must be there as itself. A reference that was not resolved is
    /// treated as a secret that is missing: the app stops and takes nothing.</summary>
    private static string RequireSecret(IConfiguration configuration, string name)
    {
        var value = Require(configuration, name);
        if (IsUnresolvedReference(value))
        {
            throw new InvalidOperationException(
                $"{name} was not resolved: the app was handed the Key Vault reference itself and not the secret. " +
                "Nothing is taken until it resolves. Check that the identity named as keyVaultReferenceIdentity of the " +
                "Function App holds Key Vault Secrets User on the vault, and that the secret is there (infra/09-intake.bicep).");
        }

        return value;
    }

    private static string Require(IConfiguration configuration, string name)
    {
        var value = configuration[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Missing {name}. Set it on the Function App (infra/09-intake.bicep); " +
                "SERVICEHOOK_HEADER_VALUE is a Key Vault reference, never a plain value.");
        }

        return value;
    }
}
