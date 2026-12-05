using Xunit;

namespace Gatehouse.Hub.Tests;

public class EvidenceStoreTests
{
    private const string Name = "assessments/run-1234-abcdef012345.json";

    /// <summary>An in memory container that behaves like one under a retention policy: a name
    /// can be created once and never written again.</summary>
    private readonly Dictionary<string, BinaryData> _blobs = [];
    private int _createAttempts;

    private WriteOnceEvidenceStore Store() => new(
        (name, content, _) =>
        {
            _createAttempts++;
            return Task.FromResult(_blobs.TryAdd(name, content));
        },
        (name, _) => Task.FromResult(_blobs[name]),
        name => $"https://evidence.invalid/evidence/{name}");

    [Fact]
    public async Task New_evidence_is_created_and_the_store_says_where_it_lives()
    {
        var at = await Store().SaveAsync(Name, """{"findings":[1]}""", CancellationToken.None);

        Assert.Equal($"https://evidence.invalid/evidence/{Name}", at);
        Assert.Equal("""{"findings":[1]}""", _blobs[Name].ToString());
    }

    [Fact]
    public async Task A_retried_tail_with_the_same_bytes_counts_as_saved()
    {
        var store = Store();
        await store.SaveAsync(Name, """{"findings":[1]}""", CancellationToken.None);

        var at = await store.SaveAsync(Name, """{"findings":[1]}""", CancellationToken.None);

        Assert.Equal($"https://evidence.invalid/evidence/{Name}", at);
        Assert.Single(_blobs);
        Assert.Equal(2, _createAttempts);
    }

    [Fact]
    public async Task Different_bytes_under_a_taken_name_stop_the_run_and_the_first_copy_stays()
    {
        var store = Store();
        await store.SaveAsync(Name, """{"findings":[1]}""", CancellationToken.None);

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(
            () => store.SaveAsync(Name, """{"findings":[2]}""", CancellationToken.None));

        Assert.Contains(Name, failure.Message);
        Assert.Equal("""{"findings":[1]}""", _blobs[Name].ToString());
    }
}

public class EvidenceStoreBytesTests
{
    private const string Name = "artefacts/ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";

    private readonly Dictionary<string, BinaryData> _blobs = [];

    private WriteOnceEvidenceStore Store() => new(
        (name, content, _) => Task.FromResult(_blobs.TryAdd(name, content)),
        (name, _) => Task.FromResult(_blobs[name]),
        name => $"https://evidence.invalid/evidence/{name}");

    [Fact]
    public async Task The_bytes_of_a_file_are_kept_as_they_are_under_the_name_and_the_store_says_where()
    {
        byte[] bytes = [0, 255, 10, 13, 65];

        var at = await Store().SaveBytesAsync(Name, bytes, CancellationToken.None);

        Assert.Equal($"https://evidence.invalid/evidence/{Name}", at);
        Assert.Equal(bytes, _blobs[Name].ToArray());
    }

    [Fact]
    public async Task The_same_bytes_a_second_time_count_as_saved_and_other_bytes_under_the_name_stop_the_run()
    {
        var store = Store();
        await store.SaveBytesAsync(Name, [1, 2, 3], CancellationToken.None);

        await store.SaveBytesAsync(Name, [1, 2, 3], CancellationToken.None);
        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveBytesAsync(Name, [1, 2, 4], CancellationToken.None));

        Assert.Contains(Name, failure.Message);
        Assert.Equal(new byte[] { 1, 2, 3 }, _blobs[Name].ToArray());
    }
}

/// <summary>
/// The evidence protections are infrastructure, so a test keeps them from being edited away
/// quietly: removing one now fails the build and needs a reason in the pull request.
/// </summary>
public class EvidenceInfraContractTests
{
    private static string Read(string file) => File.ReadAllText(Path.Combine(RepoFiles.Root, "infra", file));

    [Fact]
    public void The_hub_sets_every_required_setting()
    {
        var hub = Read("10-hub.bicep");

        Assert.All(HubSettings.RequiredNames, name => Assert.Contains($"name: '{name}'", hub));
    }

    [Fact]
    public void The_hub_writes_to_the_evidence_account_the_evidence_file_creates()
    {
        Assert.Contains("param evidenceAccountName string = 'gatehouseevidence'", Read("10-hub.bicep"));
        Assert.Contains("param accountName string = 'gatehouseevidence'", Read("14-evidence.bicep"));
    }

    [Theory]
    [InlineData("containers/immutabilityPolicies@")] // write once
    [InlineData("allowProtectedAppendWrites: false")]
    [InlineData("level: 'CanNotDelete'")]
    [InlineData("allowSharedKeyAccess: false")]
    [InlineData("allowBlobPublicAccess: false")]
    [InlineData("deleteRetentionPolicy: {")]
    [InlineData("containerDeleteRetentionPolicy: {")]
    [InlineData("category: 'StorageRead'")]
    [InlineData("category: 'StorageWrite'")]
    [InlineData("category: 'StorageDelete'")]
    public void The_evidence_account_keeps_its_protections(string protection)
    {
        Assert.Contains(protection, Read("14-evidence.bicep"));
    }

    [Fact]
    public void Nobody_gets_a_data_owner_role_on_the_evidence()
    {
        // Storage Blob Data Owner allows every container action, removing a retention policy included.
        var evidence = Read("14-evidence.bicep");

        Assert.DoesNotContain("b7e6dc6d-f1e8-4753-8033-0f276bb0955b", evidence);
        Assert.Contains("scope: evidence", evidence); // the writer's role sits on the one container
    }
}
