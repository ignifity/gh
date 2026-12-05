using System.Text.Json;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// The door that reads one run. It is read only, it answers the record as the hub stored it,
/// and it follows the record's evidence location only when that location is an evidence file:
/// the door reads with the identity's token, so it must never be led to another address.
/// </summary>
public class RunReaderTests
{
    private const string RunId = "run-0123456789abcdef";
    private const string EvidenceAt =
        "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json";

    /// <summary>A run document in the shape Cosmos returns it: the record and the store's own properties.</summary>
    private static string Stored(string? evidenceBlob = EvidenceAt, string state = "Evaluated") =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = RunId,
            ["workItemId"] = 5,
            ["revision"] = 0,
            ["phase"] = 1,
            ["promptVersion"] = "assessment-v6",
            ["state"] = state,
            ["snapshotId"] = "snap-57f7ab55c8efe023",
            ["findings"] = new[]
            {
                new { findingId = "f1", requirementId = "directive-on-automated-decision-making/6-2-1/v1", result = "met", confidence = "high" },
            },
            ["evidenceBlob"] = evidenceBlob,
            ["evaluation"] = new { label = "batch-12/1", stopped = (string?)null },
            ["_rid"] = "abc==",
            ["_self"] = "dbs/x/colls/y/docs/z/",
            ["_etag"] = "\"00000000-0000-0000-0000-000000000000\"",
            ["_attachments"] = "attachments/",
            ["_ts"] = 1794300000,
        });

    private readonly List<(long WorkItemId, string RunId)> _runReads = [];
    private readonly List<Uri> _blobReads = [];

    private RunReader Reader(string? stored, string? file = """{"runId":"run-0123456789abcdef","findings":[]}""") => new(
        (workItemId, runId, _) =>
        {
            _runReads.Add((workItemId, runId));
            return Task.FromResult(stored);
        },
        (location, _) =>
        {
            _blobReads.Add(location);
            return Task.FromResult(file);
        });

    [Fact]
    public async Task A_run_is_answered_as_the_hub_stored_it_without_the_store_properties()
    {
        var answer = await Reader(Stored()).ReadAsync(5, RunId, evidence: false, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.True(answer.Json);
        Assert.Equal((5L, RunId), Assert.Single(_runReads));
        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal(RunId, json.RootElement.GetProperty("id").GetString());
        Assert.Equal("Evaluated", json.RootElement.GetProperty("state").GetString());
        Assert.Equal("batch-12/1", json.RootElement.GetProperty("evaluation").GetProperty("label").GetString());
        Assert.Equal("met", json.RootElement.GetProperty("findings")[0].GetProperty("result").GetString());
        Assert.DoesNotContain(json.RootElement.EnumerateObject(), property => property.Name.StartsWith('_'));
        Assert.Empty(_blobReads);
    }

    [Theory]
    [InlineData("run-0123")]
    [InlineData("run-0123456789ABCDEF")]
    [InlineData("0123456789abcdef")]
    [InlineData("run-0123456789abcdef/../x")]
    [InlineData("run-0123456789abcdef\n")]
    [InlineData("")]
    public async Task Something_that_is_not_a_run_id_is_turned_away_before_any_read(string runId)
    {
        var answer = await Reader(Stored()).ReadAsync(5, runId, evidence: false, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Empty(_runReads);
    }

    [Fact]
    public async Task A_work_item_id_below_0_is_turned_away_before_any_read()
    {
        var answer = await Reader(Stored()).ReadAsync(-1, RunId, evidence: false, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Empty(_runReads);
    }

    [Fact]
    public async Task The_record_of_a_check_of_the_register_is_read_under_work_item_id_0()
    {
        // A check is about every system, so its record is about no single work item.
        var check = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = RunId,
            ["workItemId"] = 0,
            ["promptVersion"] = "reassessment",
            ["state"] = "Checked",
            ["snapshotId"] = "snap-9f210ede3e89db07",
            ["reassessment"] = new
            {
                mode = "preview",
                label = "ops-7/1",
                systems = new[] { new { workItemId = 4, outcome = "affected", flagged = false } },
            },
            ["_etag"] = "\"0\"",
        });

        var answer = await Reader(check).ReadAsync(0, RunId, evidence: false, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.Equal((0L, RunId), Assert.Single(_runReads));
        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal("Checked", json.RootElement.GetProperty("state").GetString());
        Assert.Equal("affected", json.RootElement.GetProperty("reassessment").GetProperty("systems")[0].GetProperty("outcome").GetString());
        Assert.DoesNotContain(json.RootElement.EnumerateObject(), property => property.Name.StartsWith('_'));
    }

    [Fact]
    public async Task A_run_that_does_not_exist_is_a_404_that_says_a_new_run_may_still_come()
    {
        var answer = await Reader(null).ReadAsync(5, RunId, evidence: false, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Contains(RunId, answer.Body);
        Assert.Contains("when the hub takes its event", answer.Body);
    }

    [Fact]
    public async Task The_evidence_file_of_a_run_is_read_from_where_the_record_says()
    {
        var answer = await Reader(Stored()).ReadAsync(5, RunId, evidence: true, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.True(answer.Json);
        Assert.Equal(new Uri(EvidenceAt), Assert.Single(_blobReads));
        Assert.Contains("\"findings\"", answer.Body);
    }

    [Fact]
    public async Task A_run_that_has_not_saved_its_evidence_yet_says_so()
    {
        var answer = await Reader(Stored(evidenceBlob: null, state: "Drafting")).ReadAsync(5, RunId, evidence: true, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Contains("has not saved one", answer.Body);
        Assert.Empty(_blobReads);
    }

    [Fact]
    public async Task A_record_from_before_6_November_holds_a_name_and_is_not_followed()
    {
        var answer = await Reader(Stored("assessments/run-0123456789abcdef-aaaaaaaaaaaa.json"))
            .ReadAsync(5, RunId, evidence: true, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Contains("a file name, not a location", answer.Body);
        Assert.Empty(_blobReads);
    }

    [Theory]
    [InlineData("http://gatehouseevidence.blob.core.windows.net/evidence/assessments/a.json")]
    [InlineData("https://example.invalid/evidence/assessments/a.json")]
    [InlineData("https://gatehouseevidence.blob.core.windows.net.example.invalid/evidence/assessments/a.json")]
    [InlineData("https://gatehouseevidence.blob.core.windows.net@example.invalid/evidence/assessments/a.json")]
    [InlineData("https://gatehousest.blob.core.windows.net/standards/raw/a.json")]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/assessments/../../other/a.json")]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/assessments/a.json?sv=2026&sig=x")]
    [InlineData("https://gatehouseevidence.blob.core.windows.net/evidence/assessments/a.txt")]
    [InlineData("https://gatehouseevidence.vault.azure.net/evidence/assessments/a.json")]
    public async Task A_location_that_is_not_an_evidence_file_is_never_read(string location)
    {
        // The door reads with the identity's token. A record must not be able to send it elsewhere.
        var answer = await Reader(Stored(location)).ReadAsync(5, RunId, evidence: true, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Contains("not an evidence file", answer.Body);
        Assert.Empty(_blobReads);
    }

    [Fact]
    public async Task An_evidence_file_that_is_gone_is_a_404_that_names_where_it_was()
    {
        var answer = await Reader(Stored(), file: null).ReadAsync(5, RunId, evidence: true, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Contains(EvidenceAt, answer.Body);
    }

    // ---- The latest assessment of a system (essential outcome 2A, 11 Nov 2026) ----

    private static readonly DateTimeOffset Day = new(2026, 11, 10, 14, 0, 0, TimeSpan.Zero);

    private readonly List<long> _lists = [];

    private RunReader Latest(params RunListing[] runs) => new(
        (workItemId, runId, _) =>
        {
            _runReads.Add((workItemId, runId));
            return Task.FromResult<string?>(Stored(state: runs.FirstOrDefault(run => run.Id == runId)?.State ?? "?").Replace(RunId, runId));
        },
        (location, _) =>
        {
            _blobReads.Add(location);
            return Task.FromResult<string?>("""{"findings":[]}""");
        },
        (workItemId, _) =>
        {
            _lists.Add(workItemId);
            return Task.FromResult<IReadOnlyList<RunListing>>(runs);
        });

    private static RunListing Run(string hex, int hour, string state, bool evaluation = false, int revision = 0) =>
        new("run-" + new string(hex[0], 16), Day.AddHours(hour), state, evaluation, revision);

    [Fact]
    public async Task The_latest_assessment_of_a_system_is_its_newest_run_whatever_its_state()
    {
        var reader = Latest(Run("a", 1, "Approved"), Run("c", 3, "DraftPendingApproval"), Run("b", 2, "Rejected"));

        var answer = await reader.LatestAsync(5, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.True(answer.Json);
        Assert.Equal([5L], _lists);
        Assert.Equal((5L, "run-cccccccccccccccc"), Assert.Single(_runReads));
        using var json = JsonDocument.Parse(answer.Body);
        Assert.Equal("run-cccccccccccccccc", json.RootElement.GetProperty("id").GetString());
        Assert.Equal("DraftPendingApproval", json.RootElement.GetProperty("state").GetString());
        Assert.DoesNotContain(json.RootElement.EnumerateObject(), property => property.Name.StartsWith('_'));
    }

    [Fact]
    public async Task An_evaluation_run_is_never_the_assessment_of_a_system()
    {
        var reader = Latest(Run("a", 1, "Approved"), Run("e", 9, "Evaluated", evaluation: true), Run("f", 8, "Approved", evaluation: true));

        var answer = await reader.LatestAsync(5, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal((5L, "run-aaaaaaaaaaaaaaaa"), Assert.Single(_runReads));
        Assert.Equal(200, answer.Status);
    }

    [Fact]
    public async Task With_approved_the_latest_assessment_is_the_newest_one_a_person_approved()
    {
        var reader = Latest(
            Run("a", 1, "Approved"), Run("b", 2, "Approved"), Run("c", 3, "DraftPendingApproval"),
            Run("d", 4, "Superseded"), Run("e", 5, "Approved", evaluation: true));

        var answer = await reader.LatestAsync(5, approved: true, evidence: false, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.Equal((5L, "run-bbbbbbbbbbbbbbbb"), Assert.Single(_runReads));
    }

    [Theory]
    [InlineData(false, "No assessment of work item 5 is on record. A system is assessed when its card is moved to Drafting.")]
    [InlineData(true, "No approved assessment of work item 5 is on record.")]
    public async Task A_system_without_such_an_assessment_is_a_404_that_says_so(bool approved, string expected)
    {
        var reader = Latest(Run("e", 9, "Evaluated", evaluation: true), Run("c", 3, approved ? "DraftPendingApproval" : "Evaluated", evaluation: !approved));

        var answer = await reader.LatestAsync(5, approved, evidence: false, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.False(answer.Json);
        Assert.Equal(expected, answer.Body);
        Assert.Empty(_runReads);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public async Task The_register_and_a_number_below_it_are_not_a_system_and_nothing_is_read(long workItemId)
    {
        var answer = await Latest(Run("a", 1, "Approved")).LatestAsync(workItemId, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal(400, answer.Status);
        Assert.Contains("A system is a work item, so its id is a whole number above 0.", answer.Body);
        Assert.Empty(_lists);
        Assert.Empty(_runReads);
    }

    [Fact]
    public async Task The_evidence_file_of_the_latest_assessment_is_read_from_where_its_record_says()
    {
        var answer = await Latest(Run("a", 1, "Approved"), Run("b", 2, "DraftPendingApproval"))
            .LatestAsync(5, approved: true, evidence: true, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.Equal("""{"findings":[]}""", answer.Body);
        Assert.Equal(
            "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-aaaaaaaaaaaaaaaa-aaaaaaaaaaaa.json",
            Assert.Single(_blobReads).ToString());
    }

    [Fact]
    public async Task The_latest_assessment_is_the_run_of_the_latest_sending_whatever_the_clock_of_the_hub_says()
    {
        // The card was sent at revision 23 and again at revision 25, and the record of the
        // earlier sending was made last (finding F29, 12 Nov 2026). The run of revision 25 is the
        // latest assessment, and the one a caller is given.
        var reader = Latest(
            Run("a", 1, "Approved", revision: 10),
            Run("c", 3, "DraftPendingApproval", revision: 25),
            Run("b", 4, "Superseded", revision: 23),
            Run("e", 9, "Evaluated", evaluation: true, revision: 30));

        var answer = await reader.LatestAsync(5, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal(200, answer.Status);
        Assert.Equal((5L, "run-cccccccccccccccc"), Assert.Single(_runReads));
    }

    [Fact]
    public async Task The_latest_approved_assessment_is_the_approved_run_of_the_latest_sending()
    {
        var reader = Latest(
            Run("a", 5, "Approved", revision: 10), Run("b", 2, "Approved", revision: 25), Run("c", 6, "Superseded", revision: 23));

        await reader.LatestAsync(5, approved: true, evidence: false, CancellationToken.None);

        Assert.Equal((5L, "run-bbbbbbbbbbbbbbbb"), Assert.Single(_runReads));
    }

    [Fact]
    public async Task Two_runs_of_one_sending_are_told_apart_by_the_moment_their_record_was_made()
    {
        var reader = Latest(Run("a", 3, "Rejected", revision: 25), Run("b", 1, "Rejected", revision: 25));

        await reader.LatestAsync(5, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal((5L, "run-aaaaaaaaaaaaaaaa"), Assert.Single(_runReads));
    }

    [Fact]
    public void The_query_for_the_runs_of_a_work_item_asks_for_every_part_the_choice_is_made_from()
    {
        // The parts the query selects, read from the query itself.
        var query = RunReader.RunsOfQuery;
        var select = query[("SELECT ".Length)..query.IndexOf(" FROM ", StringComparison.Ordinal)];
        var parts = select.Split(',', StringSplitOptions.TrimEntries).Select(part => part["c.".Length..]).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(["createdAt", "evaluation", "id", "revision", "state"], parts);
        Assert.EndsWith(" FROM c WHERE c.workItemId = @workItemId", query);

        // And a document that holds exactly those parts gives a listing with each of them.
        var document = "{ " + string.Join(", ", parts.Select(part => part switch
        {
            "id" => "\"id\": \"run-aaaaaaaaaaaaaaaa\"",
            "revision" => "\"revision\": 25",
            "createdAt" => "\"createdAt\": \"2026-11-10T15:00:00Z\"",
            "state" => "\"state\": \"Approved\"",
            _ => "\"evaluation\": { \"label\": \"ops-1/5/1\" }",
        })) + " }";

        var listed = Assert.Single(RunReader.ReadListing("{ \"Documents\": [ " + document + " ] }"));

        Assert.Equal(new RunListing("run-aaaaaaaaaaaaaaaa", Day.AddHours(1), "Approved", true, 25), listed);
    }

    [Fact]
    public async Task Two_runs_made_at_the_same_moment_are_told_apart_the_same_way_every_time()
    {
        var first = await Latest(Run("a", 1, "Rejected"), Run("b", 1, "Rejected")).LatestAsync(5, false, false, CancellationToken.None);
        var second = await Latest(Run("b", 1, "Rejected"), Run("a", 1, "Rejected")).LatestAsync(5, false, false, CancellationToken.None);

        Assert.Equal(first.Body, second.Body);
        Assert.Equal(["run-bbbbbbbbbbbbbbbb", "run-bbbbbbbbbbbbbbbb"], _runReads.Select(read => read.RunId));
    }

    [Fact]
    public async Task A_run_whose_date_cannot_be_read_is_older_than_every_run_with_a_date()
    {
        var undated = new RunListing("run-ffffffffffffffff", null, "Approved", false);

        await Latest(undated, Run("a", 1, "Approved")).LatestAsync(5, approved: true, evidence: false, CancellationToken.None);

        Assert.Equal((5L, "run-aaaaaaaaaaaaaaaa"), Assert.Single(_runReads));
    }

    [Fact]
    public async Task A_listed_run_whose_id_is_not_a_run_id_is_never_read()
    {
        var odd = new RunListing("register-check", Day.AddHours(9), "Approved", false);

        var answer = await Latest(odd).LatestAsync(5, approved: false, evidence: false, CancellationToken.None);

        Assert.Equal(404, answer.Status);
        Assert.Empty(_runReads);
    }

    [Fact]
    public async Task A_reader_made_without_the_list_of_runs_says_so_and_does_not_guess()
    {
        var reader = Reader(Stored());

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => reader.LatestAsync(5, approved: false, evidence: false, CancellationToken.None));

        Assert.Contains("without the list of the runs", refused.Message);
    }

    [Fact]
    public void A_page_of_the_runs_of_a_work_item_is_read_from_the_answer_of_the_store()
    {
        const string page =
            """
            { "_rid": "abc==", "_count": 5, "Documents": [
                { "id": "run-aaaaaaaaaaaaaaaa", "revision": 21, "createdAt": "2026-11-10T15:00:00+00:00", "state": "Approved", "evaluation": null },
                { "id": "run-bbbbbbbbbbbbbbbb", "revision": 0, "createdAt": "2026-11-10T16:30:00.1234567Z", "state": "Evaluated", "evaluation": { "label": "ops-1/5/1" } },
                { "id": "run-cccccccccccccccc", "revision": "25", "createdAt": "2026-11-10T12:00:00-05:00", "state": "Drafting" },
                { "id": "run-dddddddddddddddd", "createdAt": "not a date" },
                { "createdAt": "2026-11-10T15:00:00Z", "state": "Approved" },
                7
            ] }
            """;

        var runs = RunReader.ReadListing(page);

        Assert.Equal(
            [
                new RunListing("run-aaaaaaaaaaaaaaaa", Day.AddHours(1), "Approved", false, 21),
                new RunListing("run-bbbbbbbbbbbbbbbb", Day.AddHours(2).AddMinutes(30).AddTicks(1234567), "Evaluated", true),
                // A revision that is not a number, or is not there, is no revision: 0.
                new RunListing("run-cccccccccccccccc", Day.AddHours(3), "Drafting", false),
                new RunListing("run-dddddddddddddddd", null, "", false),
            ],
            runs);
    }

    [Theory]
    [InlineData("""{ "_count": 0, "Documents": [] }""")]
    [InlineData("""{ "_count": 0 }""")]
    [InlineData("""{ "Documents": "none" }""")]
    public void A_page_without_runs_is_an_empty_list(string page)
    {
        Assert.Empty(RunReader.ReadListing(page));
    }
}
