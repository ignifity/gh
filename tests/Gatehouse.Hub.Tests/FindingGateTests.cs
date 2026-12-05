using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The Finding work items, as the live gate asks Azure DevOps for them (11 Nov 2026). Each
/// request is held against the form Microsoft Learn gives for it (api-version 7.1): Work Item
/// Types, List; Work Items, Get Work Item with its relations; Work Items, Get Work Items Batch;
/// Work Items, Create; Work Items, Update; Revisions, Get. The answers are in the shapes those
/// pages show. What only the live service can prove is said in docs/decisions.md.
/// </summary>
public class FindingGateTests
{
    private const string Wit = "https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit";

    /// <summary>A stand in for Azure DevOps that answers each request from a script and keeps it.</summary>
    private sealed class Script(Func<HttpRequestMessage, string?, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        public List<(string Method, string Url, string? ContentType, string? Body, string? Authorization)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method.Method, request.RequestUri!.ToString(), request.Content?.Headers.ContentType?.MediaType, body, request.Headers.Authorization?.ToString()));
            var (status, text) = answer(request, body);
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class Token : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("token-for-the-test", DateTimeOffset.UtcNow.AddMinutes(5));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new(GetToken(requestContext, cancellationToken));
    }

    private static AzureDevOpsWorkItemGate Gate(Script server) =>
        new(new HttpClient(server), "https://dev.azure.com/cloudagile-inc/", "Gatehouse", new Token());

    private static readonly FindingItemDraft Draft = new(
        "Not met: Directive on Automated Decision-Making > 6.2 Transparency > 6.2.1",
        "<b>Not met</b>, with medium confidence.",
        "run-0123456789abcdef", "finding-1", "directive-on-automated-decision-making/6-2-1/v1",
        "Directive on Automated Decision-Making", "not met", "medium", "o.owner@tamarack.example", "Gatehouse\\Tamarack Public Library");

    // ---- Does the project have the type ----

    [Theory]
    [InlineData("""{ "count": 3, "value": [ { "name": "Bug" }, { "name": "AISystem" }, { "name": "Finding" } ] }""", true)]
    [InlineData("""{ "count": 2, "value": [ { "name": "Bug" }, { "name": "AISystem" } ] }""", false)]
    [InlineData("""{ "count": 1, "value": [ { "name": "Findings review" } ] }""", false)]
    [InlineData("""{ "count": 0 }""", false)]
    public async Task The_project_has_the_finding_type_when_the_list_of_its_types_names_it(string answer, bool expected)
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, answer));

        var has = await Gate(server).HasFindingTypeAsync(CancellationToken.None);

        Assert.Equal(expected, has);
        var request = Assert.Single(server.Requests);
        Assert.Equal(("GET", $"{Wit}/workitemtypes?api-version=7.1"), (request.Method, request.Url));
        Assert.Equal("Bearer token-for-the-test", request.Authorization);
    }

    [Fact]
    public async Task A_list_of_types_that_cannot_be_read_is_an_error_and_not_a_project_without_the_type()
    {
        var server = new Script((_, _) => (HttpStatusCode.ServiceUnavailable, "{}"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Gate(server).HasFindingTypeAsync(CancellationToken.None));

        Assert.Contains("list the work item types: 503", refused.Message);
    }

    // ---- The findings under a card ----

    private const string CardWithChildren =
        """
        {
          "id": 5, "rev": 30,
          "fields": { "System.State": "Drafting" },
          "relations": [
            { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/41", "attributes": { "name": "Child" } },
            { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/40/", "attributes": { "name": "Child" } },
            { "rel": "System.LinkTypes.Hierarchy-Reverse", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/2", "attributes": { "name": "Parent" } },
            { "rel": "System.LinkTypes.Related", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/9", "attributes": { "name": "Related" } },
            { "rel": "AttachedFile", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/abc" },
            { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/42" }
          ]
        }
        """;

    private const string Children =
        """
        {
          "count": 3,
          "value": [
            { "id": 42, "rev": 1, "fields": { "System.WorkItemType": "Task", "System.State": "New" } },
            { "id": 41, "rev": 4, "fields": {
                "System.WorkItemType": "Finding", "System.State": "In remediation",
                "Custom.GatehouseRunID": "run-0123456789abcdef", "Custom.GatehouseFindingID": "finding-2",
                "Custom.GatehouseReviewedResult": "met", "Custom.GatehouseOverrideReason": "<div>The notice is on  the desk.</div>",
                "System.ChangedDate": "2026-11-10T13:05:00Z" } },
            { "id": 40, "rev": 1, "fields": {
                "System.WorkItemType": "Finding", "System.State": "New",
                "Custom.GatehouseRunID": "run-0123456789abcdef", "Custom.GatehouseFindingID": "finding-1" } }
          ]
        }
        """;

    [Fact]
    public async Task The_findings_of_a_card_are_its_children_of_the_finding_type_read_in_one_batch()
    {
        var server = new Script((request, _) => request.Method == HttpMethod.Get ? (HttpStatusCode.OK, CardWithChildren) : (HttpStatusCode.OK, Children));

        var items = await Gate(server).FindingItemsOfAsync(5, CancellationToken.None);

        Assert.Equal(
            [
                new FindingItem(40, 1, "New", "run-0123456789abcdef", "finding-1"),
                new FindingItem(41, 4, "In remediation", "run-0123456789abcdef", "finding-2", "met", "The notice is on the desk.",
                    new DateTimeOffset(2026, 11, 10, 13, 5, 0, TimeSpan.Zero)),
            ],
            items);

        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(("GET", $"{Wit}/workitems/5?$expand=relations&api-version=7.1"), (server.Requests[0].Method, server.Requests[0].Url));
        Assert.Equal(("POST", $"{Wit}/workitemsbatch?api-version=7.1", "application/json"), (server.Requests[1].Method, server.Requests[1].Url, server.Requests[1].ContentType));
        using var sent = JsonDocument.Parse(server.Requests[1].Body!);
        // Only the children, each once, in order: not the parent, the related work item or the file.
        Assert.Equal([40, 41, 42], sent.RootElement.GetProperty("ids").EnumerateArray().Select(id => id.GetInt32()));
        Assert.Equal(AzureDevOpsWorkItemGate.FindingFields, sent.RootElement.GetProperty("fields").EnumerateArray().Select(field => field.GetString()!));
    }

    [Fact]
    public void The_batch_asks_for_the_fields_the_hub_reads_and_for_no_other()
    {
        // The type tells a finding from another child; the date tells whether it changed after an approval.
        Assert.Equal(
            ["System.WorkItemType", "System.State", "System.ChangedDate", "Custom.GatehouseRunID", "Custom.GatehouseFindingID",
             "Custom.GatehouseReviewedResult", "Custom.GatehouseOverrideReason"],
            AzureDevOpsWorkItemGate.FindingFields);
    }

    [Fact]
    public async Task A_card_without_children_is_one_read_and_no_findings()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 5, "rev": 2, "fields": { "System.State": "Drafting" } }"""));

        var items = await Gate(server).FindingItemsOfAsync(5, CancellationToken.None);

        Assert.Empty(items);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task More_children_than_one_batch_takes_are_read_in_several()
    {
        var relations = string.Join(",", Enumerable.Range(1000, 450).Select(id =>
            $$"""{ "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/{{id}}" }"""));
        var server = new Script((request, body) =>
        {
            if (request.Method == HttpMethod.Get)
            {
                return (HttpStatusCode.OK, $$"""{ "id": 5, "rev": 2, "relations": [ {{relations}} ] }""");
            }

            using var sent = JsonDocument.Parse(body!);
            var value = string.Join(",", sent.RootElement.GetProperty("ids").EnumerateArray().Select(id =>
                $$"""{ "id": {{id.GetInt32()}}, "rev": 1, "fields": { "System.WorkItemType": "Finding", "System.State": "New" } }"""));
            return (HttpStatusCode.OK, $$"""{ "value": [ {{value}} ] }""");
        });

        var items = await Gate(server).FindingItemsOfAsync(5, CancellationToken.None);

        Assert.Equal(450, items.Count);
        Assert.Equal(Enumerable.Range(1000, 450).Select(id => (long)id), items.Select(item => item.Id));
        var batches = server.Requests.Where(request => request.Method == "POST").ToArray();
        Assert.Equal(3, batches.Length);
        Assert.All(batches, batch =>
        {
            using var sent = JsonDocument.Parse(batch.Body!);
            Assert.True(sent.RootElement.GetProperty("ids").GetArrayLength() <= AzureDevOpsWorkItemGate.BatchLimit);
        });
        Assert.Equal(200, AzureDevOpsWorkItemGate.BatchLimit);
    }

    // ---- The owner of the card ----

    [Theory]
    [InlineData("""{ "id": 5, "fields": { "Custom.GatehouseSystemOwner": { "displayName": "O. Owner", "uniqueName": "o.owner@tamarack.example", "id": "abc" } } }""", "o.owner@tamarack.example")]
    [InlineData("""{ "id": 5, "fields": { "Custom.GatehouseSystemOwner": "O. Owner <o.owner@tamarack.example>" } }""", "O. Owner <o.owner@tamarack.example>")]
    [InlineData("""{ "id": 5, "fields": { "Custom.GatehouseSystemOwner": { "displayName": "O. Owner" } } }""", null)]
    [InlineData("""{ "id": 5, "fields": { "Custom.GatehouseSystemOwner": "  " } }""", null)]
    [InlineData("""{ "id": 5, "fields": { } }""", null)]
    [InlineData("""{ "id": 5 }""", null)]
    public async Task The_owner_of_the_card_is_read_in_the_form_a_write_takes(string answer, string? expected)
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, answer));

        var placement = await Gate(server).CardPlacementAsync(5, CancellationToken.None);

        Assert.Equal(expected, placement.OwnerAccount);
        // One read for the owner and the area, and for nothing else of the card.
        Assert.Equal(
            ("GET", $"{Wit}/workitems/5?fields=Custom.GatehouseSystemOwner,System.AreaPath&api-version=7.1"),
            (Assert.Single(server.Requests).Method, server.Requests[0].Url));
    }

    [Theory]
    [InlineData("""{ "id": 5, "fields": { "System.AreaPath": "Gatehouse\\Tamarack  Public Library" } }""", "Gatehouse\\Tamarack  Public Library")]
    [InlineData("""{ "id": 5, "fields": { "System.AreaPath": "Gatehouse" } }""", "Gatehouse")]
    [InlineData("""{ "id": 5, "fields": { "System.AreaPath": " " } }""", null)]
    [InlineData("""{ "id": 5, "fields": { "System.AreaPath": 7 } }""", null)]
    [InlineData("""{ "id": 5, "fields": { } }""", null)]
    [InlineData("""{ "id": 5 }""", null)]
    public async Task The_area_of_the_card_is_read_as_it_stands(string answer, string? expected)
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, answer));

        var placement = await Gate(server).CardPlacementAsync(5, CancellationToken.None);

        Assert.Equal(expected, placement.AreaPath);
        Assert.Null(placement.OwnerAccount);
    }

    [Fact]
    public async Task A_card_whose_owner_and_area_cannot_be_read_is_an_error_and_not_a_card_without_them()
    {
        var server = new Script((_, _) => (HttpStatusCode.ServiceUnavailable, "{}"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Gate(server).CardPlacementAsync(5, CancellationToken.None));

        Assert.Contains("read the owner and the area of work item 5: 503", refused.Message);
    }

    // ---- Making a finding ----

    private static Dictionary<string, JsonElement> Operations(string body)
    {
        using var patch = JsonDocument.Parse(body);
        Assert.All(patch.RootElement.EnumerateArray(), operation => Assert.Equal("add", operation.GetProperty("op").GetString()));
        return patch.RootElement.EnumerateArray().ToDictionary(
            operation => operation.GetProperty("path").GetString()!, operation => operation.GetProperty("value").Clone());
    }

    [Fact]
    public async Task A_finding_is_one_create_with_its_fields_its_owner_and_the_card_as_its_parent()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 612, "rev": 1, "fields": { "System.State": "New" } }"""));

        var id = await Gate(server).CreateFindingItemAsync(5, Draft, CancellationToken.None);

        Assert.Equal(612, id);
        var request = Assert.Single(server.Requests);
        Assert.Equal(("POST", $"{Wit}/workitems/$Finding?api-version=7.1", "application/json-patch+json"), (request.Method, request.Url, request.ContentType));
        Assert.Equal("Bearer token-for-the-test", request.Authorization);
        var operations = Operations(request.Body!);
        Assert.Equal(
            [
                "/fields/Custom.GatehouseConfidence", "/fields/Custom.GatehouseFindingID", "/fields/Custom.GatehouseInstrument",
                "/fields/Custom.GatehouseRequirement", "/fields/Custom.GatehouseResult", "/fields/Custom.GatehouseRunID",
                "/fields/System.AreaPath", "/fields/System.AssignedTo", "/fields/System.Description", "/fields/System.Title", "/relations/-",
            ],
            operations.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Gatehouse\\Tamarack Public Library", operations["/fields/System.AreaPath"].GetString());
        Assert.Equal(Draft.Title, operations["/fields/System.Title"].GetString());
        Assert.Equal(Draft.DescriptionHtml, operations["/fields/System.Description"].GetString());
        Assert.Equal(Draft.RunId, operations["/fields/Custom.GatehouseRunID"].GetString());
        Assert.Equal(Draft.FindingId, operations["/fields/Custom.GatehouseFindingID"].GetString());
        Assert.Equal(Draft.RequirementId, operations["/fields/Custom.GatehouseRequirement"].GetString());
        Assert.Equal(Draft.Instrument, operations["/fields/Custom.GatehouseInstrument"].GetString());
        Assert.Equal("not met", operations["/fields/Custom.GatehouseResult"].GetString());
        Assert.Equal("medium", operations["/fields/Custom.GatehouseConfidence"].GetString());
        Assert.Equal("o.owner@tamarack.example", operations["/fields/System.AssignedTo"].GetString());
        var parent = operations["/relations/-"];
        Assert.Equal("System.LinkTypes.Hierarchy-Reverse", parent.GetProperty("rel").GetString());
        Assert.Equal("https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/5", parent.GetProperty("url").GetString());
    }

    [Fact]
    public async Task The_hub_never_sets_a_state_a_reviewed_result_or_a_reason_on_a_finding_it_makes()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 612 }"""));

        await Gate(server).CreateFindingItemAsync(5, Draft, CancellationToken.None);

        var paths = Operations(Assert.Single(server.Requests).Body!).Keys;
        Assert.DoesNotContain("/fields/System.State", paths);
        Assert.DoesNotContain("/fields/Custom.GatehouseReviewedResult", paths);
        Assert.DoesNotContain("/fields/Custom.GatehouseOverrideReason", paths);
    }

    [Fact]
    public async Task A_finding_of_a_card_without_an_owner_is_made_without_one()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 612 }"""));

        await Gate(server).CreateFindingItemAsync(5, Draft with { AssignTo = null }, CancellationToken.None);

        Assert.DoesNotContain("/fields/System.AssignedTo", Operations(Assert.Single(server.Requests).Body!).Keys);
    }

    [Fact]
    public async Task An_owner_that_cannot_be_assigned_does_not_stop_the_finding_it_is_made_without_one()
    {
        var calls = 0;
        var server = new Script((_, _) => ++calls == 1
            ? (HttpStatusCode.BadRequest, """{ "message": "TF401320: Rule Error for field Assigned To. Error code: InvalidListValue." }""")
            : (HttpStatusCode.OK, """{ "id": 613 }"""));

        var id = await Gate(server).CreateFindingItemAsync(5, Draft, CancellationToken.None);

        Assert.Equal(613, id);
        Assert.Equal(2, server.Requests.Count);
        Assert.Contains("/fields/System.AssignedTo", Operations(server.Requests[0].Body!).Keys);
        var second = Operations(server.Requests[1].Body!);
        Assert.DoesNotContain("/fields/System.AssignedTo", second.Keys);
        Assert.Equal(Draft.FindingId, second["/fields/Custom.GatehouseFindingID"].GetString());
        // Everything else is sent again, the area of the card with it.
        Assert.Equal("Gatehouse\\Tamarack Public Library", second["/fields/System.AreaPath"].GetString());
        Assert.Equal(10, second.Count);
    }

    [Fact]
    public async Task A_finding_of_a_card_whose_area_is_not_known_is_made_where_the_project_puts_it()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 612 }"""));

        await Gate(server).CreateFindingItemAsync(5, Draft with { AreaPath = null }, CancellationToken.None);

        var operations = Operations(Assert.Single(server.Requests).Body!);
        Assert.DoesNotContain("/fields/System.AreaPath", operations.Keys);
        Assert.DoesNotContain("/fields/System.IterationPath", operations.Keys);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, false)]          // refused, and there was no owner to leave out
    [InlineData(HttpStatusCode.ServiceUnavailable, true)]   // not a refusal of the owner: the pass is cut and tried again
    [InlineData(HttpStatusCode.Forbidden, true)]
    public async Task A_create_that_fails_for_another_reason_is_an_error_after_one_request(HttpStatusCode status, bool withOwner)
    {
        var server = new Script((_, _) => (status, """{ "message": "no" }"""));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Gate(server).CreateFindingItemAsync(5, withOwner ? Draft : Draft with { AssignTo = null }, CancellationToken.None));

        Assert.Contains($"create a Finding work item under work item 5: {(int)status}", refused.Message);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_second_refusal_is_an_error()
    {
        var server = new Script((_, _) => (HttpStatusCode.BadRequest, """{ "message": "the type has a required field" }"""));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Gate(server).CreateFindingItemAsync(5, Draft, CancellationToken.None));

        Assert.Contains("400", refused.Message);
        Assert.Equal(2, server.Requests.Count);
    }

    [Fact]
    public async Task A_create_whose_answer_holds_no_id_is_an_error()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "rev": 1 }"""));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Gate(server).CreateFindingItemAsync(5, Draft, CancellationToken.None));

        Assert.Contains("holds no id", refused.Message);
    }

    [Fact]
    public async Task A_title_and_a_requirement_longer_than_a_single_line_field_holds_are_cut()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, """{ "id": 612 }"""));
        var long300 = new string('x', 300);

        await Gate(server).CreateFindingItemAsync(5, Draft with { Title = long300, RequirementId = long300, Instrument = long300 }, CancellationToken.None);

        var operations = Operations(Assert.Single(server.Requests).Body!);
        Assert.Equal(255, operations["/fields/System.Title"].GetString()!.Length);
        Assert.Equal(255, operations["/fields/Custom.GatehouseRequirement"].GetString()!.Length);
        Assert.Equal(255, operations["/fields/Custom.GatehouseInstrument"].GetString()!.Length);
    }

    [Fact]
    public void Every_field_the_hub_reads_or_writes_on_a_finding_is_a_field_of_the_finding_type()
    {
        using var definition = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "process", "finding.definition.json")));
        var own = definition.RootElement.GetProperty("fields").EnumerateArray()
            .Select(field => field.GetProperty("referenceName").GetString()!).ToHashSet(StringComparer.Ordinal);
        Assert.Contains("Gatehouse Run ID", definition.RootElement.GetProperty("engineFields").EnumerateArray().Select(field => field.GetString()));
        own.Add("Custom.GatehouseRunID");
        Assert.Equal("Finding", definition.RootElement.GetProperty("workItemType").GetProperty("name").GetString());
        Assert.Equal(AzureDevOpsWorkItemGate.FindingType, definition.RootElement.GetProperty("workItemType").GetProperty("name").GetString());

        var written = new AzureDevOpsWorkItemGate(new HttpClient(), "https://dev.azure.com/cloudagile-inc", "Gatehouse", new Token())
            .FindingOperations(5, Draft, withOwner: true)
            .Select(operation => JsonSerializer.SerializeToElement(operation).GetProperty("path").GetString()!)
            .Where(path => path.StartsWith("/fields/Custom.", StringComparison.Ordinal))
            .Select(path => path["/fields/".Length..]);
        Assert.All(written, field => Assert.Contains(field, own));
        Assert.All(AzureDevOpsWorkItemGate.FindingFields.Where(field => field.StartsWith("Custom.", StringComparison.Ordinal)), field => Assert.Contains(field, own));

        // The final state the hub writes is a state of the type.
        Assert.Contains(
            AzureDevOpsWorkItemGate.FindingClosed,
            definition.RootElement.GetProperty("states").EnumerateArray().Select(state => state.GetProperty("name").GetString()));
    }

    // ---- Closing a finding ----

    [Fact]
    public async Task A_finding_is_closed_with_its_comment_in_one_write()
    {
        var server = new Script((_, _) => (HttpStatusCode.OK, "{}"));

        await Gate(server).CloseFindingItemAsync(40, "Gatehouse closed this finding.", CancellationToken.None);

        var request = Assert.Single(server.Requests);
        Assert.Equal(("PATCH", $"{Wit}/workitems/40?api-version=7.1", "application/json-patch+json"), (request.Method, request.Url, request.ContentType));
        var operations = Operations(request.Body!);
        Assert.Equal(["/fields/System.History", "/fields/System.State"], operations.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("Closed", operations["/fields/System.State"].GetString());
        Assert.Equal("Gatehouse closed this finding.", operations["/fields/System.History"].GetString());
    }

    // ---- Who gave the reviewed result, and who saved its reason ----

    /// <summary>Revision n of the finding of these tests was made n minutes after 13:00 on 10 November 2026.</summary>
    private static DateTimeOffset MadeAt(int revision) => new DateTimeOffset(2026, 11, 10, 13, 0, 0, TimeSpan.Zero).AddMinutes(revision);

    /// <summary>A finding as a list of revisions: the reviewed result and the reason it held at each, and who made it.</summary>
    private static Script History(params (string Reviewed, string Reason, string By)[] revisions) =>
        new((request, _) =>
        {
            var path = request.RequestUri!.AbsolutePath;
            var number = int.Parse(path[(path.IndexOf("/revisions/", StringComparison.Ordinal) + "/revisions/".Length)..]);
            var (reviewed, reason, by) = revisions[number - 1];
            return (HttpStatusCode.OK,
                $$"""
                { "id": 40, "rev": {{number}}, "fields": {
                    "System.WorkItemType": "Finding", "System.State": "{{(number > 2 ? "In remediation" : "New")}}",
                    "Custom.GatehouseRunID": "run-0123456789abcdef", "Custom.GatehouseFindingID": "finding-1",
                    "Custom.GatehouseReviewedResult": "{{reviewed}}", "Custom.GatehouseOverrideReason": "{{reason}}",
                    "System.ChangedBy": { "displayName": "{{by}}", "id": "id-{{by}}", "descriptor": "aad.abc", "uniqueName": "{{by}}@tamarack.example" },
                    "System.ChangedDate": "{{MadeAt(number):yyyy-MM-ddTHH:mm:ss}}Z" } }
                """);
        });

    private static string[] Revisions(params int[] numbers) =>
        [.. numbers.Select(number => $"{Wit}/workitems/40/revisions/{number}?api-version=7.1")];

    [Fact]
    public async Task The_person_who_gave_the_reviewed_result_is_who_made_the_revision_where_it_took_that_value()
    {
        // 1 the hub made it; 2 a person set "met" with the reason; 3 someone else assigned it; 4 it was moved.
        var server = History(("", "", "gatehouseid"), ("met", "On the desk.", "Specialist"), ("met", "On the desk.", "Manager"), ("met", "On the desk.", "Owner"));

        var review = await Gate(server).ReviewOfAsync(40, 4, "met", "On the desk.", CancellationToken.None);

        Assert.Equal(new RequestedByDoc("id-Specialist", "Specialist"), review!.By);
        Assert.Equal("aad", review.ByKind);
        Assert.Equal(2, review.Revision);
        Assert.Equal(MadeAt(2), review.On);
        Assert.Equal(new RequestedByDoc("id-Specialist", "Specialist"), review.ReasonBy);
        // Back from the revision that was read, and one past the change, never the email.
        Assert.Equal(Revisions(4, 3, 2, 1), server.Requests.Select(request => request.Url));
    }

    [Fact]
    public async Task The_reason_belongs_to_who_saved_it_as_it_stands_when_someone_edited_it_after_the_result_was_given()
    {
        var server = History(("", "", "gatehouseid"), ("met", "On the desk", "Specialist"), ("met", "On the desk.", "Editor"), ("met", "On the desk.", "Owner"));

        var review = await Gate(server).ReviewOfAsync(40, 4, "met", "On the desk.", CancellationToken.None);

        Assert.Equal("Specialist", review!.By!.name);
        Assert.Equal(2, review.Revision);
        Assert.Equal(new RequestedByDoc("id-Editor", "Editor"), review.ReasonBy);
    }

    [Fact]
    public async Task A_result_that_was_changed_and_changed_back_belongs_to_who_gave_it_last()
    {
        var server = History(("", "", "gatehouseid"), ("met", "r", "First"), ("not applicable", "r", "Second"), ("met", "r", "Third"), ("met", "r", "Fourth"));

        var review = await Gate(server).ReviewOfAsync(40, 5, "met", "r", CancellationToken.None);

        Assert.Equal("Third", review!.By!.name);
        Assert.Equal(4, review.Revision);
        // The reason never changed since the first person wrote it.
        Assert.Equal("First", review.ReasonBy!.name);
    }

    [Fact]
    public async Task A_finding_that_was_made_with_its_reviewed_result_belongs_to_who_made_it()
    {
        var server = History(("met", "r", "Creator"), ("met", "r", "Editor"));

        var review = await Gate(server).ReviewOfAsync(40, 2, "met", "r", CancellationToken.None);

        Assert.Equal("Creator", review!.By!.name);
        Assert.Equal(1, review.Revision);
        Assert.Equal("Creator", review.ReasonBy!.name);
    }

    [Theory]
    [InlineData("not met", "r")]
    [InlineData("met", "another reason")]
    public async Task A_result_or_a_reason_the_revision_does_not_hold_names_nobody(string result, string reason)
    {
        var server = History(("", "", "gatehouseid"), ("met", "r", "Specialist"));

        var review = await Gate(server).ReviewOfAsync(40, 2, result, reason, CancellationToken.None);

        Assert.Null(review);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task The_reading_stops_one_revision_past_the_change_when_both_were_given_together()
    {
        var revisions = Enumerable.Range(1, 10).Select(number => number < 8 ? ("", "", "Person" + number) : ("met", "r", "Person" + number)).ToArray();
        var server = History(revisions);

        var review = await Gate(server).ReviewOfAsync(40, 10, "met", "r", CancellationToken.None);

        Assert.Equal("Person8", review!.By!.name);
        Assert.Equal("Person8", review.ReasonBy!.name);
        Assert.Equal(Revisions(10, 9, 8, 7), server.Requests.Select(request => request.Url));
    }

    [Fact]
    public async Task A_result_older_than_the_hub_reads_back_names_nobody()
    {
        var long40 = Enumerable.Range(1, 40).Select(number => (number < 3 ? "" : "met", number < 3 ? "" : "r", "Person" + number)).ToArray();
        var server = History(long40);

        var review = await Gate(server).ReviewOfAsync(40, 40, "met", "r", CancellationToken.None);

        Assert.Null(review);
        Assert.Equal(AzureDevOpsWorkItemGate.ReviewLookBehind, server.Requests.Count);
    }

    [Fact]
    public async Task A_reason_older_than_the_hub_reads_back_names_nobody_even_when_the_result_is_found()
    {
        // The reason stands since revision 3; the result was given at revision 35.
        var long40 = Enumerable.Range(1, 40).Select(number => (number < 35 ? "" : "met", number < 3 ? "" : "r", "Person" + number)).ToArray();
        var server = History(long40);

        var review = await Gate(server).ReviewOfAsync(40, 40, "met", "r", CancellationToken.None);

        Assert.Null(review);
        Assert.Equal(AzureDevOpsWorkItemGate.ReviewLookBehind, server.Requests.Count);
    }

    [Fact]
    public async Task A_result_older_than_the_hub_reads_back_names_nobody_even_when_the_reason_is_found()
    {
        // The result stands since revision 3; the reason was written again at revision 35.
        var long40 = Enumerable.Range(1, 40).Select(number => (number < 3 ? "" : "met", number < 35 ? "first words" : "r", "Person" + number)).ToArray();
        var server = History(long40);

        var review = await Gate(server).ReviewOfAsync(40, 40, "met", "r", CancellationToken.None);

        Assert.Null(review);
        Assert.Equal(AzureDevOpsWorkItemGate.ReviewLookBehind, server.Requests.Count);
    }

    [Fact]
    public async Task A_result_set_at_the_edge_of_what_the_hub_reads_back_is_found()
    {
        // 30 revisions are read: 31 down to 2. The value was set at revision 3.
        var revisions = Enumerable.Range(1, 31).Select(number => (number < 3 ? "" : "met", number < 3 ? "" : "r", "Person" + number)).ToArray();
        var server = History(revisions);

        var review = await Gate(server).ReviewOfAsync(40, 31, "met", "r", CancellationToken.None);

        Assert.Equal("Person3", review!.By!.name);
        Assert.Equal(3, review.Revision);
        Assert.Equal("Person3", review.ReasonBy!.name);
    }

    // ---- A finding as it stood at a moment ----

    private static readonly (string Reviewed, string Reason, string By)[] FiveRevisions =
    [
        ("", "", "gatehouseid"), ("met", "On the desk.", "Specialist"), ("met", "On the desk.", "Owner"),
        ("not applicable", "Changed my mind.", "Specialist"), ("", "", "Specialist"),
    ];

    [Fact]
    public async Task A_finding_is_read_as_it_stood_at_a_moment_from_the_newest_revision_that_is_not_later()
    {
        var server = History(FiveRevisions);

        var item = await Gate(server).FindingItemAsOfAsync(40, 5, MadeAt(3).AddSeconds(30), CancellationToken.None);

        Assert.Equal(
            new FindingItem(40, 3, "In remediation", "run-0123456789abcdef", "finding-1", "met", "On the desk.", MadeAt(3)),
            item);
        Assert.Equal(Revisions(5, 4, 3), server.Requests.Select(request => request.Url));
    }

    [Fact]
    public async Task A_revision_made_at_the_very_moment_is_not_later()
    {
        var server = History(FiveRevisions);

        var item = await Gate(server).FindingItemAsOfAsync(40, 5, MadeAt(4), CancellationToken.None);

        Assert.Equal(4, item!.Revision);
        Assert.Equal("not applicable", item.ReviewedResult);
    }

    [Fact]
    public async Task The_reading_starts_at_the_revision_that_is_named_and_not_at_a_later_one()
    {
        var server = History(FiveRevisions);

        var item = await Gate(server).FindingItemAsOfAsync(40, 2, MadeAt(5), CancellationToken.None);

        Assert.Equal(2, item!.Revision);
        Assert.Equal(Revisions(2), server.Requests.Select(request => request.Url));
    }

    [Fact]
    public async Task A_finding_that_did_not_exist_at_the_moment_is_not_shown()
    {
        var server = History(FiveRevisions);

        var item = await Gate(server).FindingItemAsOfAsync(40, 5, MadeAt(1).AddSeconds(-1), CancellationToken.None);

        Assert.Null(item);
        Assert.Equal(Revisions(5, 4, 3, 2, 1), server.Requests.Select(request => request.Url));
    }

    [Fact]
    public async Task No_more_revisions_are_read_back_for_a_moment_than_for_a_review()
    {
        var long40 = Enumerable.Range(1, 40).Select(number => ("met", "r", "Person" + number)).ToArray();
        var server = History(long40);

        var item = await Gate(server).FindingItemAsOfAsync(40, 40, MadeAt(5), CancellationToken.None);

        Assert.Null(item);
        Assert.Equal(AzureDevOpsWorkItemGate.ReviewLookBehind, server.Requests.Count);
    }

    [Fact]
    public async Task A_revision_without_a_date_cannot_be_placed_and_is_passed_over()
    {
        var server = new Script((request, _) =>
        {
            var number = int.Parse(request.RequestUri!.AbsolutePath.Split('/')[^1]);
            var date = number == 2 ? "" : $", \"System.ChangedDate\": \"{MadeAt(number):yyyy-MM-ddTHH:mm:ss}Z\"";
            return (HttpStatusCode.OK,
                $$"""{ "id": 40, "rev": {{number}}, "fields": { "System.WorkItemType": "Finding", "System.State": "New", "Custom.GatehouseReviewedResult": "{{(number == 1 ? "" : "met")}}"{{date}} } }""");
        });

        var item = await Gate(server).FindingItemAsOfAsync(40, 2, MadeAt(9), CancellationToken.None);

        Assert.Equal(1, item!.Revision);
        Assert.Equal("", item.ReviewedResult);
    }

    [Fact]
    public async Task A_history_that_cannot_be_read_is_an_error_and_not_an_empty_history()
    {
        var server = new Script((_, _) => (HttpStatusCode.ServiceUnavailable, "{}"));

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).FindingItemAsOfAsync(40, 5, MadeAt(3), CancellationToken.None));

        Assert.Contains("read Finding work item 40 revision 5: 503", refused.Message);
    }
}
