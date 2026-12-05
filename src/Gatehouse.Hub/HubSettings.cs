using Microsoft.Extensions.Configuration;

namespace Gatehouse.Hub;

/// <summary>
/// Every environment setting the hub needs. Required values have no defaults: a missing
/// one stops startup with a message that names the fix. env.sample.json lists the same
/// names, and a test keeps the two equal.
/// </summary>
public sealed record HubSettings(
    string ServiceBusNamespace,
    string CosmosEndpoint,
    string AppConfigEndpoint,
    string ManagedIdentityClientId,
    string OpenAIEndpoint,
    string PostgresHost,
    string PostgresUser,
    string EvidenceBlobEndpoint,
    string ContentSafetyEndpoint,
    string AdoOrganizationUrl,
    string AdoProject)
{
    /// <summary>Queue, database and container names are product constants; the Bicep creates them.</summary>
    public const string WorkQueue = "gatehouse-work";
    public const string AuditQueue = "gatehouse-audit";

    /// <summary>gatehouse-work's maxDeliveryCount in infra/07-messaging.bicep; a test keeps them equal.
    /// The failure entry on the timeline uses it to say whether a retry or a dead letter follows.</summary>
    public const int WorkQueueMaxDeliveryCount = 5;
    public const string CosmosDatabase = "gatehouse";
    public const string RunsContainer = "runs";

    /// <summary>The Intake's own container. The hub only reads it, and only for a results file
    /// the results door keeps for it.</summary>
    public const string DeliveriesContainer = "deliveries";
    public const string TraceabilityContainer = "traceability";
    public const string StandardsDatabase = "standards";

    public static readonly IReadOnlyList<string> RequiredNames =
    [
        "SERVICEBUS_NAMESPACE",
        "COSMOS_ENDPOINT",
        "APPCONFIG_ENDPOINT",
        "AZURE_CLIENT_ID",
        "OPENAI_ENDPOINT",
        "POSTGRES_HOST",
        "POSTGRES_USER",
        "EVIDENCE_BLOB_ENDPOINT",
        "CONTENT_SAFETY_ENDPOINT",
        "ADO_ORG_URL",
        "ADO_PROJECT",
    ];

    public static HubSettings Read(IConfiguration configuration) => new(
        Require(configuration, "SERVICEBUS_NAMESPACE"),
        Require(configuration, "COSMOS_ENDPOINT"),
        Require(configuration, "APPCONFIG_ENDPOINT"),
        Require(configuration, "AZURE_CLIENT_ID"),
        Require(configuration, "OPENAI_ENDPOINT"),
        Require(configuration, "POSTGRES_HOST"),
        Require(configuration, "POSTGRES_USER"),
        Require(configuration, "EVIDENCE_BLOB_ENDPOINT"),
        Require(configuration, "CONTENT_SAFETY_ENDPOINT"),
        Require(configuration, "ADO_ORG_URL"),
        Require(configuration, "ADO_PROJECT"));

    private static string Require(IConfiguration configuration, string name)
    {
        var value = configuration[name];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Missing {name}. Set it on the hub Container App (infra/10-hub.bicep).");
        }

        return value;
    }
}

/// <summary>
/// The per agent values from App Configuration and nowhere else. The run id hashes the
/// prompt version, the model names the judge deployment, and the snapshot pins exactly
/// which published requirements a run judges, so a missing value stops startup instead of
/// minting runs that can never be reproduced.
/// </summary>
public sealed partial record HubOptions(
    string AssessmentPromptVersion,
    string RequirementsPromptVersion,
    string AssessmentModel,
    string AssessmentSnapshotId,
    string? Commit = null)
{
    /// <summary>The commit of main the image of the hub was built from. The deploy hands it to
    /// the build, the Dockerfile sets it in the environment of the image, and every run record
    /// names it (11 Nov 2026). It is not a setting a person changes: an image knows its own
    /// commit. Null when the hub runs outside an image, and then a record says nothing.</summary>
    public const string CommitName = "GATEHOUSE_COMMIT";

    public const string AssessmentKey = "Gatehouse:Agents:Assessment:PromptVersion";
    public const string RequirementsKey = "Gatehouse:Agents:Requirements:PromptVersion";
    public const string AssessmentModelKey = "Gatehouse:Agents:Assessment:Model";
    public const string AssessmentSnapshotKey = "Gatehouse:Assessment:SnapshotId";

    public static HubOptions Read(IConfiguration configuration) => new(
        Require(configuration, AssessmentKey),
        Require(configuration, RequirementsKey),
        Require(configuration, AssessmentModelKey),
        Require(configuration, AssessmentSnapshotKey),
        CommitOf(configuration[CommitName]));

    /// <summary>A commit as git writes it, whole or short, and nothing else. A word such as
    /// "unknown" is not kept: a record names a commit or names none.</summary>
    public static string? CommitOf(string? text) => text is not null && CommitPattern().IsMatch(text) ? text : null;

    [System.Text.RegularExpressions.GeneratedRegex(@"\A[0-9a-f]{7,40}\z")]
    private static partial System.Text.RegularExpressions.Regex CommitPattern();

    private static string Require(IConfiguration configuration, string key)
    {
        var value = configuration[key];
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(
                $"Missing {key} in App Configuration. Seed it with infra/05-appconfig.bicep.");
        }

        return value;
    }
}
