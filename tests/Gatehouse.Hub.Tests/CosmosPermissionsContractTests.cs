using System.Text.RegularExpressions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The timeline is append only by permission, not only by code (findings F11, 9 Nov 2026): the
/// identity the hub runs as may create timeline entries and do nothing else to them. These tests
/// read infra/06-cosmos.bicep and the timeline store, so a change to either that would widen the
/// permission, or need more than create, fails here before it reaches Azure.
/// </summary>
public class CosmosPermissionsContractTests
{
    private static string Bicep() => File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", "06-cosmos.bicep"));

    /// <summary>One resource declaration, up to the next one.</summary>
    private static string Block(string bicep, string symbolicName)
    {
        var start = bicep.IndexOf($"resource {symbolicName} ", StringComparison.Ordinal);
        Assert.True(start >= 0, $"resource {symbolicName} is missing from 06-cosmos.bicep");
        var end = bicep.IndexOf("\nresource ", start + 1, StringComparison.Ordinal);
        return end < 0 ? bicep[start..] : bicep[start..end];
    }

    private static string[] IdentityAssignments(string bicep) =>
        Regex.Matches(bicep, @"resource (\w+) 'Microsoft\.DocumentDB/databaseAccounts/sqlRoleAssignments@")
            .Select(match => Block(bicep, match.Groups[1].Value))
            .Where(block => block.Contains("principalId: identity.properties.principalId", StringComparison.Ordinal))
            .ToArray();

    [Fact]
    public void The_timeline_writer_role_allows_create_and_metadata_and_nothing_else()
    {
        var bicep = Bicep();
        var role = Block(bicep, "timelineWriterRole");

        Assert.Contains("dataActions: [ readMetadata, createItems ]", role);
        Assert.Contains("var createItems = 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers/items/create'", bicep);
        Assert.Contains("var readMetadata = 'Microsoft.DocumentDB/databaseAccounts/readMetadata'", bicep);
        Assert.DoesNotContain("*", role);
    }

    [Fact]
    public void The_metadata_role_on_the_account_reads_no_item()
    {
        var role = Block(Bicep(), "metadataReaderRole");

        Assert.Contains("dataActions: [ readMetadata ]", role);
        Assert.DoesNotContain("*", role);
    }

    [Fact]
    public void On_the_timeline_the_identity_holds_the_create_only_role_and_nothing_wider()
    {
        var bicep = Bicep();
        var assignments = IdentityAssignments(bicep);

        Assert.Equal(4, assignments.Length);
        Assert.Contains("var traceabilityScope = '${account.id}/dbs/${database.name}/colls/${traceability.name}'", bicep);
        var timeline = Assert.Single(assignments, block => block.Contains("scope: traceabilityScope", StringComparison.Ordinal));
        Assert.Contains("roleDefinitionId: timelineWriterRole.id", timeline);

        // Data Contributor for the identity only on runs and deliveries: never on the account,
        // where it would reach the timeline too.
        var contributor = assignments.Where(block => block.Contains("cosmosDataContributor", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, contributor.Length);
        Assert.Contains(contributor, block => block.Contains("scope: runsScope", StringComparison.Ordinal));
        Assert.Contains(contributor, block => block.Contains("scope: deliveriesScope", StringComparison.Ordinal));

        var onAccount = Assert.Single(assignments, block => block.Contains("scope: account.id", StringComparison.Ordinal));
        Assert.Contains("roleDefinitionId: metadataReaderRole.id", onAccount);
    }

    [Fact]
    public void The_timeline_store_only_ever_creates()
    {
        var code = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "TraceabilityStore.cs"));

        Assert.Contains("CreateItemAsync", code);
        foreach (var call in new[] { "ReadItem", "ReplaceItem", "UpsertItem", "DeleteItem", "PatchItem", "GetItemQuery", "ReadMany" })
        {
            Assert.DoesNotContain(call, code);
        }
    }
}
