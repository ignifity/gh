using System.Net;
using System.Text;
using System.Text.Json;
using Azure.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>How one work item answer from Azure DevOps becomes a registration, and what the
/// gate sends when it writes a decision on a card. The live calls are proven on the live runs;
/// here the reading of an answer and the exact requests are proven against a stand in for the
/// server, with invented text in the shape of the real answer (id, rev and fields at the root).</summary>
public class WorkItemGateTests
{
    private const string Answer =
        """
        {
          "id": 5,
          "rev": 7,
          "fields": {
            "System.Title": "Tamarack Shelf Sorter",
            "System.State": "Drafting",
            "System.Description": "<div>Sorts returned books.&nbsp;<b>Staff</b> decide every referral.</div>",
            "System.Tags": "pilot; reviewed",
            "Custom.GatehouseSystemOwner": { "displayName": "Q. Operator", "uniqueName": "q.operator@tamarack.invalid" },
            "Custom.GatehouseIntendedUse": "Sorts returns onto carts.",
            "Custom.GatehouseRiskTier": "Level I",
            "Custom.GatehouseFrameworks": "AI Strategy"
          }
        }
        """;

    [Fact]
    public void The_registration_keeps_the_revision_Azure_DevOps_answered_with()
    {
        using var json = JsonDocument.Parse(Answer);

        // Asked for the card as it stands (0): the answer says which revision that was.
        var registration = AzureDevOpsWorkItemGate.ReadRegistration(json.RootElement, 0);

        Assert.Equal(7, registration.Revision);
        Assert.Equal("Tamarack Shelf Sorter", registration.Title);
        Assert.Equal("Q. Operator", registration.Owner); // the name, never the email
        Assert.Equal("Sorts returned books. Staff decide every referral.", registration.Description);
        Assert.Equal("pilot; reviewed", registration.Tags);
        Assert.Equal("AI Strategy", registration.Frameworks);
    }

    [Fact]
    public void An_answer_without_a_revision_keeps_the_revision_that_was_asked_for()
    {
        using var json = JsonDocument.Parse(Answer.Replace("\"rev\": 7,", string.Empty));

        Assert.Equal(4, AzureDevOpsWorkItemGate.ReadRegistration(json.RootElement, 4).Revision);
    }

    private const string Revision =
        """
        {
          "id": 5,
          "rev": 23,
          "fields": {
            "System.WorkItemType": "AISystem",
            "System.Title": "Tamarack Shelf Sorter",
            "System.State": "Approved",
            "System.ChangedDate": "2026-11-10T14:30:00.5Z",
            "System.ChangedBy": {
              "displayName": "R. Reviewer",
              "id": "99999999-8888-7777-6666-555555555555",
              "uniqueName": "r.reviewer@tamarack.invalid",
              "descriptor": "aad.aW52ZW50ZWQ"
            }
          }
        }
        """;

    [Fact]
    public void A_revision_says_its_state_who_made_it_and_when_and_never_the_email()
    {
        using var json = JsonDocument.Parse(Revision);

        var card = AzureDevOpsWorkItemGate.ReadCard(json.RootElement, 23);

        Assert.Equal("Approved", card.State);
        Assert.Equal(new RequestedByDoc("99999999-8888-7777-6666-555555555555", "R. Reviewer"), card.ChangedBy);
        Assert.Equal("aad", card.ChangedByKind);
        Assert.Equal(new DateTimeOffset(2026, 11, 10, 14, 30, 0, 500, TimeSpan.Zero), card.ChangedOn);
        Assert.Equal("AISystem", card.Registration.WorkItemType);
        Assert.Equal(23, card.Registration.Revision);
    }

    [Fact]
    public void A_revision_in_the_older_shape_keeps_the_name_and_a_revision_with_nobody_says_so()
    {
        using var older = JsonDocument.Parse(
            """
            {
              "id": 5,
              "rev": 23,
              "fields": {
                "System.State": "Approved",
                "System.ChangedBy": "R. Reviewer <r.reviewer@tamarack.invalid>"
              }
            }
            """);
        var card = AzureDevOpsWorkItemGate.ReadCard(older.RootElement, 23);
        Assert.Equal(new RequestedByDoc(null, "R. Reviewer"), card.ChangedBy);
        Assert.Equal("", card.ChangedByKind);

        using var nobody = JsonDocument.Parse("""{ "id": 5, "rev": 2, "fields": { "System.State": "New" } }""");
        var bare = AzureDevOpsWorkItemGate.ReadCard(nobody.RootElement, 2);
        Assert.Null(bare.ChangedBy);
        Assert.Null(bare.ChangedOn);
        Assert.Equal("New", bare.State);
    }

    [Fact]
    public void A_display_name_with_an_address_or_an_id_in_brackets_is_kept_without_it()
    {
        // The board gives some identities as a name with something in angle brackets after it:
        // an email, or for an identity of a service its id. Only the name is kept, on the record
        // of who changed a card and in the registration the model reads.
        using var service = JsonDocument.Parse(
            """
            {
              "id": 5,
              "rev": 9,
              "fields": {
                "System.State": "Drafting",
                "System.ChangedBy": { "displayName": "gatehouseid <00000000-0000-6000-8000-00000000000c>", "id": "id-of-the-hub", "descriptor": "svc.abc" },
                "Custom.GatehouseSystemOwner": { "displayName": "O. Owner <o.owner@tamarack.invalid>", "uniqueName": "o.owner@tamarack.invalid" }
              }
            }
            """);
        var card = AzureDevOpsWorkItemGate.ReadCard(service.RootElement, 9);
        Assert.Equal(new RequestedByDoc("id-of-the-hub", "gatehouseid"), card.ChangedBy);
        Assert.Equal("svc", card.ChangedByKind);
        Assert.Equal("O. Owner", card.Registration.Owner);
    }

    /// <summary>A stand in for Azure DevOps: one card as a list of states by revision. It keeps
    /// every request, answers a read with the card at that revision, and applies a write the
    /// way the service does (a test on /rev that fails refuses the write).</summary>
    private sealed class Server(params string[] states) : HttpMessageHandler
    {
        public List<string> States { get; } = [.. states];
        public List<(string Method, string Url, string? ContentType, string? Body, string? Authorization)> Requests { get; } = [];
        public Action? BeforeWrite { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add((request.Method.Method, request.RequestUri!.ToString(), request.Content?.Headers.ContentType?.MediaType, body, request.Headers.Authorization?.ToString()));
            if (request.Method == HttpMethod.Get && request.RequestUri.AbsolutePath.EndsWith("/updates", StringComparison.Ordinal))
            {
                // Updates, List: one change for each revision, the oldest first, and the page the
                // request asks for. Only a change that moved the card holds System.State, with
                // the old value when there was one, as in the sample on Microsoft Learn.
                var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri.Query);
                var top = int.Parse(query["$top"]!);
                var skip = int.Parse(query["$skip"]!);
                var changes = Enumerable.Range(1, States.Count).Skip(skip).Take(top).Select(revision =>
                {
                    var state = States[revision - 1];
                    var moved = revision == 1
                        ? $$""", "fields": { "System.State": { "newValue": "{{state}}" } }"""
                        : States[revision - 2] != state
                            ? $$""", "fields": { "System.Rev": { "oldValue": {{revision - 1}}, "newValue": {{revision}} }, "System.State": { "oldValue": "{{States[revision - 2]}}", "newValue": "{{state}}" } }"""
                            : $$""", "fields": { "System.Rev": { "oldValue": {{revision - 1}}, "newValue": {{revision}} } }""";
                    return $$"""{ "id": {{revision}}, "workItemId": 5, "rev": {{revision}}{{moved}} }""";
                }).ToArray();
                return Json(HttpStatusCode.OK, $$"""{ "count": {{changes.Length}}, "value": [ {{string.Join(", ", changes)}} ] }""");
            }

            if (request.Method == HttpMethod.Get)
            {
                var path = request.RequestUri.AbsolutePath;
                var marker = path.IndexOf("/revisions/", StringComparison.Ordinal);
                var revision = marker < 0 ? States.Count : int.Parse(path[(marker + "/revisions/".Length)..]);
                return Json(HttpStatusCode.OK, $$"""{ "id": 5, "rev": {{revision}}, "fields": { "System.State": "{{States[revision - 1]}}" } }""");
            }

            BeforeWrite?.Invoke();
            using var patch = JsonDocument.Parse(body!);
            foreach (var operation in patch.RootElement.EnumerateArray())
            {
                var path = operation.GetProperty("path").GetString();
                if (operation.GetProperty("op").GetString() == "test" && path == "/rev" && operation.GetProperty("value").GetInt32() != States.Count)
                {
                    return Json(HttpStatusCode.PreconditionFailed, """{ "message": "the revision does not match" }""");
                }
            }

            var state = patch.RootElement.EnumerateArray()
                .Where(operation => operation.GetProperty("path").GetString() == "/fields/System.State")
                .Select(operation => operation.GetProperty("value").GetString()!)
                .LastOrDefault();
            States.Add(state ?? States[^1]);
            return Json(HttpStatusCode.OK, "{}");
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }

    private sealed class Token : TokenCredential
    {
        public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new("token-for-the-test", DateTimeOffset.UtcNow.AddMinutes(5));

        public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
            new(GetToken(requestContext, cancellationToken));
    }

    private static AzureDevOpsWorkItemGate Gate(Server server) =>
        new(new HttpClient(server), "https://dev.azure.com/cloudagile-inc/", "Gatehouse", new Token());

    private static JsonElement[] Patch(Server server)
    {
        var write = Assert.Single(server.Requests, request => request.Method == "PATCH");
        Assert.Equal("application/json-patch+json", write.ContentType);
        Assert.Equal("https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workitems/5?api-version=7.1", write.Url);
        Assert.Equal("Bearer token-for-the-test", write.Authorization);
        return [.. JsonDocument.Parse(write.Body!).RootElement.EnumerateArray().Select(operation => operation.Clone())];
    }

    private static (string Op, string Path) Shape(JsonElement operation) =>
        (operation.GetProperty("op").GetString()!, operation.GetProperty("path").GetString()!);

    private static string[] History(Server server) =>
        [.. server.Requests.Where(request => request.Method == "GET" && request.Url.Contains("/updates?", StringComparison.Ordinal)).Select(request => request.Url)];

    // ---- The move to Awaiting approval: from Drafting and from no other state, and only for
    // ---- the run of the latest sending of the card (finding F27, 12 Nov 2026) ----

    [Fact]
    public async Task A_card_in_drafting_is_moved_to_awaiting_approval_on_the_revision_that_was_read()
    {
        var server = new Server("New", "Drafting");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        Assert.True(handover.Shown);
        var patch = Patch(server);
        Assert.Equal([("test", "/rev"), ("add", "/fields/System.State")], patch.Select(Shape).ToArray());
        Assert.Equal(2, patch[0].GetProperty("value").GetInt32());
        Assert.Equal("Awaiting approval", patch[1].GetProperty("value").GetString());
        Assert.Equal("Awaiting approval", server.States[^1]);
    }

    [Fact]
    public async Task A_card_already_in_awaiting_approval_is_left_alone_so_a_resumed_run_writes_nothing_twice()
    {
        var server = new Server("Drafting", "Awaiting approval");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 1, CancellationToken.None);

        Assert.True(handover.Shown);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
    }

    [Theory]
    [InlineData("New")]
    [InlineData("Approved")]
    [InlineData("Rejected")]
    public async Task A_card_in_another_state_is_not_moved_and_the_state_is_named(string state)
    {
        var server = new Server("Drafting", state);

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 1, CancellationToken.None);

        Assert.False(handover.Shown);
        Assert.Equal(state, handover.FoundIn);
        Assert.Null(handover.SentAgainAt);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        Assert.Equal(state, server.States[^1]);
    }

    [Fact]
    public async Task A_card_that_a_person_moved_between_the_read_and_the_write_is_not_moved()
    {
        var server = new Server("New", "Drafting");
        server.BeforeWrite = () => server.States.Add("New");

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None));

        // The write was refused: the card is where the person put it, and the message is retried.
        Assert.Equal("New", server.States[^1]);
    }

    [Fact]
    public async Task The_move_reads_the_card_once_as_it_stands_now_and_then_its_history()
    {
        var server = new Server("New", "Drafting");

        await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        var reads = server.Requests.Where(request => request.Method == "GET").ToArray();
        Assert.Equal(2, reads.Length);
        // The card first, as it stands now. The write holds the revision of this read, so a
        // change that lands after it fails the write.
        Assert.Equal("https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workitems/5?api-version=7.1", reads[0].Url);
        Assert.Equal("https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workItems/5/updates?$top=200&$skip=0&api-version=7.1", reads[1].Url);
        Assert.Equal("Bearer token-for-the-test", reads[1].Authorization);
    }

    [Fact]
    public async Task A_card_that_was_sent_again_is_not_moved_and_the_answer_names_the_revision()
    {
        // The card went to Drafting at revision 2, back to New, and to Drafting again at
        // revision 4. The run of revision 2 ends: the card is in Drafting, and it is not its card
        // to move any more.
        var server = new Server("New", "Drafting", "New", "Drafting");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        Assert.False(handover.Shown);
        Assert.Equal(4, handover.SentAgainAt);
        Assert.Null(handover.FoundIn);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
        Assert.Equal("Drafting", server.States[^1]);
    }

    [Fact]
    public async Task The_run_of_the_latest_sending_moves_the_card()
    {
        var server = new Server("New", "Drafting", "New", "Drafting");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 4, CancellationToken.None);

        Assert.True(handover.Shown);
        var patch = Patch(server);
        Assert.Equal(4, patch[0].GetProperty("value").GetInt32());
        Assert.Equal("Awaiting approval", server.States[^1]);
    }

    [Fact]
    public async Task A_card_that_the_later_run_already_put_in_front_of_a_reviewer_is_not_this_runs_to_show()
    {
        // The later run ended first and moved the card. In Awaiting approval already is then no
        // sign that this run is the one in front of the reviewer.
        var server = new Server("New", "Drafting", "New", "Drafting", "Awaiting approval");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        Assert.False(handover.Shown);
        Assert.Equal(4, handover.SentAgainAt);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
    }

    [Fact]
    public async Task A_card_that_was_sent_again_and_then_moved_away_is_named_as_sent_again()
    {
        var server = new Server("New", "Drafting", "New", "Drafting", "New");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        Assert.Equal(4, handover.SentAgainAt);
        Assert.Null(handover.FoundIn);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
    }

    [Fact]
    public async Task A_card_that_was_only_edited_in_drafting_is_moved()
    {
        // Two saves in Drafting after the sending: revisions, and no move of the card.
        var server = new Server("New", "Drafting", "Drafting", "Drafting");

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);

        Assert.True(handover.Shown);
        Assert.Equal(4, Patch(server)[0].GetProperty("value").GetInt32());
    }

    [Fact]
    public async Task The_newest_later_sending_is_the_one_the_history_names()
    {
        var server = new Server("New", "Drafting", "New", "Drafting", "Awaiting approval", "Drafting");
        var gate = Gate(server);

        // Revision 6 came into Drafting from Awaiting approval: that is a sending too.
        Assert.Equal(6, await gate.SentAgainAfterAsync(5, 2, CancellationToken.None));
        Assert.Equal(6, await gate.SentAgainAfterAsync(5, 4, CancellationToken.None));
        Assert.Null(await gate.SentAgainAfterAsync(5, 6, CancellationToken.None));
        Assert.DoesNotContain(server.Requests, request => request.Method != "GET");
    }

    [Fact]
    public async Task A_card_that_was_shown_and_decided_since_was_not_sent_again()
    {
        // A run that is resumed late: its card was moved in front of a reviewer and rejected.
        // Those are moves after the sending, and none of them is a sending.
        var server = new Server("New", "Drafting", "Awaiting approval", "Rejected");

        Assert.Null(await Gate(server).SentAgainAfterAsync(5, 2, CancellationToken.None));

        var handover = await Gate(server).MoveToAwaitingApprovalAsync(5, 2, CancellationToken.None);
        Assert.Equal("Rejected", handover.FoundIn);
        Assert.Null(handover.SentAgainAt);
    }

    [Fact]
    public async Task A_sending_before_the_run_or_at_its_own_revision_is_not_a_later_one()
    {
        var server = new Server("New", "Drafting", "New", "Drafting", "Drafting");

        Assert.Null(await Gate(server).SentAgainAfterAsync(5, 4, CancellationToken.None));
        Assert.Null(await Gate(server).SentAgainAfterAsync(5, 5, CancellationToken.None));
    }

    [Fact]
    public async Task A_history_longer_than_one_page_is_read_to_its_end()
    {
        // 201 saves in Drafting after the sending, then away and back: the second sending is on
        // the second page of the history.
        string[] states = ["New", "Drafting", .. Enumerable.Repeat("Drafting", 201), "New", "Drafting"];
        var server = new Server(states);

        var sentAgainAt = await Gate(server).SentAgainAfterAsync(5, 2, CancellationToken.None);

        Assert.Equal(205, sentAgainAt);
        Assert.Equal(
            [
                "https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workItems/5/updates?$top=200&$skip=0&api-version=7.1",
                "https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workItems/5/updates?$top=200&$skip=200&api-version=7.1",
            ],
            History(server));
    }

    [Fact]
    public async Task A_history_of_exactly_one_page_asks_for_the_next_one_and_finds_it_empty()
    {
        string[] states = ["New", "Drafting", .. Enumerable.Repeat("Drafting", 198)];
        var server = new Server(states);

        Assert.Null(await Gate(server).SentAgainAfterAsync(5, 2, CancellationToken.None));
        Assert.Equal(2, History(server).Length);
    }

    [Fact]
    public async Task A_run_that_names_no_revision_asks_the_board_nothing()
    {
        var server = new Server("New", "Drafting", "New", "Drafting");

        Assert.Null(await Gate(server).SentAgainAfterAsync(5, 0, CancellationToken.None));
        Assert.Empty(server.Requests);
    }

    [Fact]
    public void The_changes_of_a_state_are_read_from_a_history_in_the_shape_Microsoft_gives()
    {
        // The shape of the sample on Microsoft Learn (Updates, List, api-version 7.1): the first
        // change holds only new values, a later one the old and the new, a change of links
        // repeats the revision before it and holds no fields, and other fields change too.
        const string history =
            """
            {
              "count": 6,
              "value": [
                { "id": 1, "workItemId": 5, "rev": 1, "fields": { "System.State": { "newValue": "New" }, "System.Title": { "newValue": "Tamarack Shelf Sorter" } } },
                { "id": 2, "workItemId": 5, "rev": 2, "fields": { "System.Rev": { "oldValue": 1, "newValue": 2 }, "System.State": { "oldValue": "New", "newValue": "Drafting" } } },
                { "id": 3, "workItemId": 5, "rev": 2, "relations": { "added": [ { "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/9" } ] } },
                { "id": 4, "workItemId": 5, "rev": 3, "fields": { "System.Rev": { "oldValue": 2, "newValue": 3 }, "System.Title": { "oldValue": "Tamarack Shelf Sorter", "newValue": "Tamarack Shelf Sorter 2" } } },
                { "id": 5, "workItemId": 5, "fields": { "System.State": { "oldValue": "Drafting", "newValue": "New" } } },
                { "id": 6, "workItemId": 5, "rev": 4, "fields": { "System.State": { "oldValue": "Drafting", "newValue": 7 } } }
              ]
            }
            """;
        using var json = JsonDocument.Parse(history);
        var changes = new List<StateChange>();

        var count = AzureDevOpsWorkItemGate.ReadStateChanges(json.RootElement, changes);

        // Every change of the page is counted, so the caller knows whether the page was full.
        Assert.Equal(6, count);
        // A change without a revision, or with a state that is not a text, moves nothing here.
        Assert.Equal([new StateChange(1, "", "New"), new StateChange(2, "New", "Drafting")], changes);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{ "value": "none" }""")]
    [InlineData("""{ "value": [] }""")]
    public void A_history_that_holds_no_changes_gives_none(string history)
    {
        using var json = JsonDocument.Parse(history);
        var changes = new List<StateChange>();

        Assert.Equal(0, AzureDevOpsWorkItemGate.ReadStateChanges(json.RootElement, changes));
        Assert.Empty(changes);
    }

    [Fact]
    public void A_later_sending_is_a_move_into_drafting_after_the_revision_and_nothing_else()
    {
        StateChange[] changes =
        [
            new(1, "", "New"), new(2, "New", "Drafting"), new(5, "Drafting", "Awaiting approval"),
            new(6, "Awaiting approval", "Rejected"), new(8, "Rejected", "Drafting"), new(9, "Drafting", "New"),
        ];

        Assert.Equal(8, AzureDevOpsWorkItemGate.SentAgainAfter(changes, 2));
        Assert.Equal(8, AzureDevOpsWorkItemGate.SentAgainAfter(changes, 7));
        Assert.Null(AzureDevOpsWorkItemGate.SentAgainAfter(changes, 8));
        Assert.Null(AzureDevOpsWorkItemGate.SentAgainAfter([], 2));
        // A card that was shown and decided since was moved twice, and never into Drafting.
        Assert.Null(AzureDevOpsWorkItemGate.SentAgainAfter(
            [new StateChange(2, "New", "Drafting"), new StateChange(3, "Drafting", "Awaiting approval"), new StateChange(4, "Awaiting approval", "Approved")], 2));
        // A change that says the card came into Drafting from Drafting moved nothing.
        Assert.Null(AzureDevOpsWorkItemGate.SentAgainAfter([new StateChange(3, "Drafting", "Drafting")], 2));
    }

    [Fact]
    public async Task Taking_a_card_back_is_one_write_the_state_and_the_reason_together_and_only_on_the_revision_that_was_read()
    {
        var server = new Server("New", "Approved");

        var moved = await Gate(server).TakeBackAsync(5, 2, "Approved", "New", "<b>why</b>", CancellationToken.None);

        Assert.True(moved);
        var patch = Patch(server);
        Assert.Equal([("test", "/rev"), ("add", "/fields/System.State"), ("add", "/fields/System.History")], patch.Select(Shape).ToArray());
        Assert.Equal(2, patch[0].GetProperty("value").GetInt32());
        Assert.Equal("New", patch[1].GetProperty("value").GetString());
        Assert.Equal("<b>why</b>", patch[2].GetProperty("value").GetString());
        Assert.Equal("New", server.States[^1]);
    }

    [Fact]
    public async Task A_card_that_stayed_where_the_move_left_it_is_taken_back_even_after_other_changes()
    {
        // Approved at revision 2; a comment and an edit since (3 and 4), the state untouched.
        var server = new Server("Awaiting approval", "Approved", "Approved", "Approved");

        var moved = await Gate(server).TakeBackAsync(5, 2, "Approved", "Awaiting approval", "why", CancellationToken.None);

        Assert.True(moved);
        Assert.Equal(4, Patch(server)[0].GetProperty("value").GetInt32());
        // Read: the card as it stands, then the one revision in between.
        Assert.Equal(
            ["https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workitems/5?api-version=7.1",
             "https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/workitems/5/revisions/3?api-version=7.1"],
            server.Requests.Where(request => request.Method == "GET").Select(request => request.Url).ToArray());
    }

    [Theory]
    [InlineData("New,Approved,Drafting")]                             // a person moved it on
    [InlineData("New,Approved,Awaiting approval,Approved")]           // moved away and back: another Approved
    [InlineData("New,Approved,Awaiting approval,Approved,Approved")]  // the same, with a later change on top
    public async Task A_card_that_left_the_state_since_the_move_is_not_written(string states)
    {
        var server = new Server(states.Split(','));

        var moved = await Gate(server).TakeBackAsync(5, 2, "Approved", "New", "why", CancellationToken.None);

        Assert.False(moved);
        Assert.DoesNotContain(server.Requests, request => request.Method == "PATCH");
    }

    [Fact]
    public async Task A_card_with_too_many_changes_since_the_move_is_left_to_a_person()
    {
        var states = new[] { "New" }.Concat(Enumerable.Repeat("Approved", AzureDevOpsWorkItemGate.TakeBackLookBehind + 2)).ToArray();
        var server = new Server(states);

        var moved = await Gate(server).TakeBackAsync(5, 2, "Approved", "New", "why", CancellationToken.None);

        Assert.False(moved);
        Assert.Single(server.Requests); // one read, and nothing else
    }

    [Fact]
    public async Task A_card_that_changes_between_the_read_and_the_write_refuses_the_write()
    {
        var server = new Server("New", "Approved");
        server.BeforeWrite = () => server.States.Add("Approved"); // somebody saves the card at that moment

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).TakeBackAsync(5, 2, "Approved", "New", "why", CancellationToken.None));

        Assert.Contains("412", refused.Message);
        Assert.Equal("Approved", server.States[^1]); // nothing was moved
    }

    [Fact]
    public async Task An_approval_is_written_on_the_card_as_its_six_fields_and_its_comment_in_one_write()
    {
        var server = new Server("Awaiting approval", "Approved");
        var on = new DateTimeOffset(2026, 11, 10, 9, 30, 0, TimeSpan.FromHours(-5));

        await Gate(server).RecordApprovalAsync(
            5, new ApprovalFields("run-0011223344556677", "R. Reviewer", on, "https://evidence.invalid/run.json", "snap-9f210ede3e89db07", 1),
            "<b>recorded</b>", CancellationToken.None);

        var written = Patch(server).ToDictionary(operation => operation.GetProperty("path").GetString()!, operation => operation.GetProperty("value"));
        Assert.All(Patch(server), operation => Assert.Equal("add", operation.GetProperty("op").GetString()));
        Assert.Equal(7, written.Count);
        Assert.Equal("snap-9f210ede3e89db07", written["/fields/Custom.GatehouseLastAssessedSnapshot"].GetString());
        Assert.Equal("run-0011223344556677", written["/fields/Custom.GatehouseRunID"].GetString());
        Assert.Equal("R. Reviewer", written["/fields/Custom.GatehouseApprovedBy"].GetString());
        Assert.Equal("2026-11-10T14:30:00.000Z", written["/fields/Custom.GatehouseApprovedOn"].GetString()); // in UTC, to the millisecond
        Assert.Equal("https://evidence.invalid/run.json", written["/fields/Custom.GatehouseArtifact"].GetString());
        Assert.Equal(JsonValueKind.Number, written["/fields/Custom.GatehousePhase"].ValueKind); // an integer field
        Assert.Equal(1, written["/fields/Custom.GatehousePhase"].GetInt32());
        Assert.Equal("<b>recorded</b>", written["/fields/System.History"].GetString());
        Assert.Equal("Approved", server.States[^1]); // the state is not touched
    }

    [Fact]
    public async Task A_name_longer_than_a_single_line_field_holds_is_cut_so_the_write_is_not_refused()
    {
        var server = new Server("Awaiting approval", "Approved");
        var name = new string('n', AzureDevOpsWorkItemGate.ShortTextLimit + 40);

        await Gate(server).RecordApprovalAsync(
            5, new ApprovalFields("run-1", name, DateTimeOffset.UtcNow, "https://evidence.invalid/run.json", "snap-1", 1), "recorded", CancellationToken.None);

        var approvedBy = Patch(server).Single(operation => operation.GetProperty("path").GetString() == "/fields/Custom.GatehouseApprovedBy");
        Assert.Equal(name[..AzureDevOpsWorkItemGate.ShortTextLimit], approvedBy.GetProperty("value").GetString());
    }

    /// <summary>A stand in that answers one request with one body and keeps the request.</summary>
    private sealed class OneAnswer(string body) : HttpMessageHandler
    {
        public (string Method, string Url, string? ContentType, string? Body) Request { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = (request.Method.Method, request.RequestUri!.ToString(), request.Content?.Headers.ContentType?.MediaType,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    [Fact]
    public async Task The_list_of_the_systems_is_one_query_for_the_type_in_this_project()
    {
        // The answer of a flat query, as Microsoft documents it: workItems, each with an id.
        var server = new OneAnswer(
            """
            {
              "queryType": "flat",
              "columns": [ { "referenceName": "System.Id", "name": "ID" } ],
              "workItems": [
                { "id": 6, "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/6" },
                { "id": 4, "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/4" },
                { "id": 4, "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/4" }
              ]
            }
            """);
        var gate = new AzureDevOpsWorkItemGate(new HttpClient(server), "https://dev.azure.com/cloudagile-inc/", "Gatehouse", new Token());

        var systems = await gate.ListSystemsAsync(CancellationToken.None);

        Assert.Equal([4L, 6L], systems.ToArray());
        Assert.Equal("POST", server.Request.Method);
        Assert.Equal("https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit/wiql?api-version=7.1", server.Request.Url);
        Assert.Equal("application/json", server.Request.ContentType);
        using var sent = JsonDocument.Parse(server.Request.Body!);
        Assert.Equal(AzureDevOpsWorkItemGate.SystemsQuery, sent.RootElement.GetProperty("query").GetString());
        Assert.Contains("[System.WorkItemType] = 'AISystem'", AzureDevOpsWorkItemGate.SystemsQuery);
        Assert.Contains("[System.TeamProject] = @project", AzureDevOpsWorkItemGate.SystemsQuery);
    }

    [Fact]
    public void A_query_answer_with_no_work_items_is_an_empty_register()
    {
        using var none = JsonDocument.Parse("""{ "queryType": "flat", "workItems": [] }""");
        using var bare = JsonDocument.Parse("""{ "queryType": "flat" }""");

        Assert.Empty(AzureDevOpsWorkItemGate.ReadSystems(none.RootElement));
        Assert.Empty(AzureDevOpsWorkItemGate.ReadSystems(bare.RootElement));
    }

    [Fact]
    public void The_fields_an_approval_writes_are_fields_of_the_AISystem_type_in_the_exported_process()
    {
        using var export = JsonDocument.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "process", "gatehouse-process.export.json")));
        var fields = export.RootElement.GetProperty("workItemTypes").GetProperty("Gatehouse.AISystem").GetProperty("fields")
            .EnumerateArray()
            .ToDictionary(field => field.GetProperty("referenceName").GetString()!, field => field.GetProperty("type").GetString()!);

        // The type each one must have for the value the gate sends.
        Assert.Equal("string", fields["Custom.GatehouseLastAssessedSnapshot"]);
        Assert.Equal("string", fields["Custom.GatehouseRunID"]);
        Assert.Equal("string", fields["Custom.GatehouseApprovedBy"]);
        Assert.Equal("dateTime", fields["Custom.GatehouseApprovedOn"]);
        Assert.Equal("string", fields["Custom.GatehouseArtifact"]);
        Assert.Equal("integer", fields["Custom.GatehousePhase"]);
    }
}
