using System.Net;
using System.Text;
using Azure.Core;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The files attached to a card, as the live gate asks Azure DevOps for them (essential outcome
/// 4D; docs/evidence-and-measures-design.md, step E1). Each request is held against the form
/// Microsoft Learn gives for it (api-version 7.1, read 11 Nov 2026): Revisions, Get and Work
/// Items, Get Work Item, each with its relations; Updates, List. The answers are in the shapes
/// those pages show: an attached file is a relation "AttachedFile" whose url ends with the id of
/// the attachment, and an update names who made it and the relations it added and removed.
/// What only the live service can prove is in section 10 of the design.
/// </summary>
public class AttachmentGateTests
{
    private const string Wit = "https://dev.azure.com/cloudagile-inc/Gatehouse/_apis/wit";
    private const string Spec = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string Photo = "d3cbc148-a333-487c-91f7-16b0a75f6407";

    private sealed class Script(Func<string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString()));
            var (status, text) = answer(request.RequestUri!.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") });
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

    /// <summary>A relation of an attached file, as Work Items, Update and Updates, List show it.</summary>
    private static string File(string id, string name, string authorized = "2026-11-12T14:05:00Z", string extra = "") =>
        $$"""
        { "rel": "AttachedFile", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/{{id}}",
          "attributes": { "authorizedDate": "{{authorized}}", "id": 573492, "resourceCreatedDate": "2026-11-09T08:59:57Z",
                          "resourceModifiedDate": "2026-11-01T09:00:00Z", "revisedDate": "9999-01-01T00:00:00Z", "name": "{{name}}"{{extra}} } }
        """;

    private static string Card(int rev, params string[] relations) =>
        $$"""{ "id": 6, "rev": {{rev}}, "fields": { "System.State": "New" }, "relations": [ {{string.Join(",", relations)}} ] }""";

    private static string Person(string id, string displayName, string email, string descriptor = "aad.YTkzODFkODY") =>
        $$"""
        { "id": "{{id}}", "name": "{{displayName}} <{{email}}>", "displayName": "{{displayName}}", "uniqueName": "{{email}}",
          "descriptor": "{{descriptor}}" }
        """;

    private static string Update(int rev, string by, string added = "", string removed = "") =>
        $$"""
        { "id": {{rev}}, "workItemId": 6, "rev": {{rev}}, "revisedBy": {{by}}, "revisedDate": "9999-01-01T00:00:00Z",
          "relations": { "added": [ {{added}} ], "removed": [ {{removed}} ] } }
        """;

    private static string Updates(params string[] updates) =>
        $$"""{ "count": {{updates.Length}}, "value": [ {{string.Join(",", updates)}} ] }""";

    private static readonly string Qussai = Person("00000000-0000-6000-8000-00000000000a", "qussai khader", "someone@example.org");
    private static readonly string Reviewer = Person("11111111-2222-3333-4444-555555555555", "R. Reviewer", "r.reviewer@tamarack.example");

    private static Script Server(string card, params string[] pages) => new(url =>
    {
        if (url.Contains("/updates?", StringComparison.Ordinal))
        {
            var skip = int.Parse(url.Split("$skip=")[1].Split('&')[0]);
            var page = skip / AzureDevOpsWorkItemGate.UpdatesPage;
            return (HttpStatusCode.OK, page < pages.Length ? pages[page] : Updates());
        }

        return (HttpStatusCode.OK, card);
    });

    // ---- Attaching a file (essential outcomes 2A and 6C; 12 Nov 2026) ----

    /// <summary>A server that also keeps what each request carried: the kind of its content
    /// and its bytes. Attaching is the one thing here that sends a file.</summary>
    private sealed class Recorder(Func<string, string, (HttpStatusCode Status, string Body)> answer) : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Authorization, string? Kind, byte[] Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? [] : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            Requests.Add((
                request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString(),
                request.Content?.Headers.ContentType?.ToString(), body));
            var (status, text) = answer(request.Method.Method, request.RequestUri!.ToString());
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }

    private static AzureDevOpsWorkItemGate Gate(Recorder server) =>
        new(new HttpClient(server), "https://dev.azure.com/cloudagile-inc/", "Gatehouse", new Token());

    private const string DoorFile = "door-2026-11-10-0123456789ab.measures.json";

    /// <summary>What Attachments, Create answers (Microsoft Learn, api-version 7.1, read 12 Nov
    /// 2026): the id of the attachment, and its address with the name of the file as a query.</summary>
    private static string Uploaded(string id = Spec, string name = DoorFile) =>
        $$"""{ "id": "{{id}}", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/{{id}}?fileName={{name}}" }""";

    [Fact]
    public async Task A_file_is_attached_in_two_requests_the_upload_of_its_bytes_and_the_relation_on_the_card()
    {
        var server = new Recorder((method, _) => (HttpStatusCode.OK, method == "POST" ? Uploaded() : Card(15)));
        var bytes = Encoding.UTF8.GetBytes("""{"measuredOn":"2026-11-10","producedBy":"é","results":[{"measure":"a","value":1}]}""");
        const string comment = "From the results door of Gatehouse, not from a signed in person. Sender: a pipeline. Delivery: ops-7.1.";

        var id = await Gate(server).AttachFileAsync(6, DoorFile, bytes, comment, CancellationToken.None);

        Assert.Equal(Spec, id);
        Assert.Equal(2, server.Requests.Count);
        Assert.All(server.Requests, request => Assert.Equal("Bearer token-for-the-test", request.Authorization));

        // Attachments, Create: the bytes as they are, with the name in the query.
        var upload = server.Requests[0];
        Assert.Equal(("POST", $"{Wit}/attachments?fileName={DoorFile}&api-version=7.1", "application/octet-stream"), (upload.Method, upload.Url, upload.Kind));
        Assert.Equal(bytes, upload.Body);

        // Work Items, Update: one relation is added, of the type AttachedFile, with the address of
        // the attachment ending with its id, and the name and the comment among its attributes.
        var relation = server.Requests[1];
        Assert.Equal(("PATCH", $"{Wit}/workitems/6?api-version=7.1", "application/json-patch+json; charset=utf-8"), (relation.Method, relation.Url, relation.Kind));
        using var patch = System.Text.Json.JsonDocument.Parse(relation.Body);
        var operation = Assert.Single(patch.RootElement.EnumerateArray().ToArray());
        Assert.Equal(["op", "path", "value"], operation.EnumerateObject().Select(part => part.Name));
        Assert.Equal(("add", "/relations/-"), (operation.GetProperty("op").GetString(), operation.GetProperty("path").GetString()));
        var value = operation.GetProperty("value");
        Assert.Equal(["rel", "url", "attributes"], value.EnumerateObject().Select(part => part.Name));
        Assert.Equal("AttachedFile", value.GetProperty("rel").GetString());
        Assert.Equal($"https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/{Spec}", value.GetProperty("url").GetString());
        Assert.Equal(["name", "comment"], value.GetProperty("attributes").EnumerateObject().Select(part => part.Name));
        Assert.Equal((DoorFile, comment), (value.GetProperty("attributes").GetProperty("name").GetString(), value.GetProperty("attributes").GetProperty("comment").GetString()));
    }

    [Fact]
    public async Task The_name_of_a_file_is_written_into_the_address_so_that_it_stays_one_name()
    {
        var server = new Recorder((method, _) => (HttpStatusCode.OK, method == "POST" ? Uploaded(name: "x") : Card(15)));

        await Gate(server).AttachFileAsync(6, "a b&c=d?.measures.json", [1, 2, 3], "c", CancellationToken.None);

        // Read as the server reads it: the address is escaped, and the query holds one name.
        Assert.Equal($"{Wit}/attachments?fileName=a%20b%26c%3Dd%3F.measures.json&api-version=7.1", new Uri(server.Requests[0].Url).AbsoluteUri);
        await Assert.ThrowsAsync<ArgumentException>(() => Gate(server).AttachFileAsync(6, " ", [1], "c", CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, 403)]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, 413)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 503)]
    public async Task An_upload_the_board_refuses_throws_and_the_card_is_not_touched(HttpStatusCode status, int number)
    {
        var server = new Recorder((_, _) => (status, """{ "message": "refused" }"""));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).AttachFileAsync(6, DoorFile, [1, 2, 3], "c", CancellationToken.None));

        Assert.StartsWith($"Azure DevOps refused to upload the file {DoorFile} for work item 6: {number}", thrown.Message);
        Assert.Equal("POST", Assert.Single(server.Requests).Method);
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{ "id": "098a279a-60b9-40a8-868b-b7fd00c0a439" }""")]
    [InlineData("""{ "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/098a279a-60b9-40a8-868b-b7fd00c0a439" }""")]
    [InlineData("""{ "id": "not an id", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/not an id" }""")]
    [InlineData("""{ "id": null, "url": null }""")]
    // An address that is not the address of that attachment is not written on a card.
    [InlineData("""{ "id": "098a279a-60b9-40a8-868b-b7fd00c0a439", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/d3cbc148-a333-487c-91f7-16b0a75f6407" }""")]
    [InlineData("""{ "id": "098a279a-60b9-40a8-868b-b7fd00c0a439", "url": "https://elsewhere.invalid/?x=/098a279a-60b9-40a8-868b-b7fd00c0a439" }""")]
    public async Task An_upload_answered_without_the_id_and_the_address_of_the_attachment_throws_before_the_card_is_touched(string answer)
    {
        var server = new Recorder((_, _) => (HttpStatusCode.OK, answer));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).AttachFileAsync(6, DoorFile, [1, 2, 3], "c", CancellationToken.None));

        Assert.Equal($"Azure DevOps answered the upload of {DoorFile} without the id and the address of an attachment.", thrown.Message);
        Assert.Equal("POST", Assert.Single(server.Requests).Method);
    }

    [Fact]
    public async Task A_relation_the_board_refuses_throws_after_the_upload_so_the_delivery_is_tried_again()
    {
        var server = new Recorder((method, _) =>
            method == "POST" ? (HttpStatusCode.OK, Uploaded()) : (HttpStatusCode.BadRequest, """{ "message": "refused" }"""));

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Gate(server).AttachFileAsync(6, DoorFile, [1, 2, 3], "c", CancellationToken.None));

        Assert.StartsWith($"Azure DevOps refused to attach the file {DoorFile} to work item 6: 400", thrown.Message);
        Assert.Equal(["POST", "PATCH"], server.Requests.Select(request => request.Method));
    }

    [Fact]
    public async Task A_work_item_the_board_does_not_have_is_an_answer_of_its_own_and_not_a_refusal_of_the_moment()
    {
        var server = new Script(_ => (HttpStatusCode.NotFound, """{ "message": "not found" }"""));

        var now = await Assert.ThrowsAsync<WorkItemNotFoundException>(() => Gate(server).GetCardAsync(99, 0, CancellationToken.None));
        var then = await Assert.ThrowsAsync<WorkItemNotFoundException>(() => Gate(server).GetCardAsync(99, 7, CancellationToken.None));

        Assert.Equal((99L, 0, "Azure DevOps has no work item 99 that Gatehouse can read: 404"), (now.WorkItemId, now.Revision, now.Message));
        Assert.Equal((99L, 7, "Azure DevOps has no revision 7 of work item 99 that Gatehouse can read: 404"), (then.WorkItemId, then.Revision, then.Message));
        // It is still the kind of failure every caller already handles.
        Assert.True(typeof(InvalidOperationException).IsAssignableFrom(now.GetType()));
        // Another refusal stays what it was: a failure of the moment, with the status.
        var busy = new Script(_ => (HttpStatusCode.ServiceUnavailable, "busy"));
        var other = await Assert.ThrowsAsync<InvalidOperationException>(() => Gate(busy).GetCardAsync(99, 0, CancellationToken.None));
        Assert.NotEqual(typeof(WorkItemNotFoundException), other.GetType());
        Assert.StartsWith("Azure DevOps refused to read work item 99 revision 0: 503", other.Message);
    }

    // ---- The requests ----

    [Fact]
    public async Task The_attachments_of_a_card_at_a_revision_are_read_with_its_relations_and_then_its_history()
    {
        var server = Server(
            Card(12, File(Spec, "impact-assessment.md", extra: """, "resourceSize": 13946, "comment": "The assessment of March" """)),
            Updates(Update(9, Qussai, added: File(Spec, "impact-assessment.md"))));

        var files = await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None);

        Assert.Equal(
            [
                ("GET", $"{Wit}/workitems/6/revisions/12?$expand=relations&api-version=7.1"),
                ("GET", $"{Wit}/workItems/6/updates?$top=200&$skip=0&api-version=7.1"),
            ],
            server.Requests.Select(request => (request.Method, request.Url)));
        Assert.All(server.Requests, request => Assert.Equal("Bearer token-for-the-test", request.Authorization));

        var file = Assert.Single(files);
        Assert.Equal(Spec, file.Id);
        Assert.Equal("impact-assessment.md", file.Name);
        Assert.Equal(13946, file.Size);
        Assert.Equal("The assessment of March", file.Comment);
        Assert.Equal(new RequestedByDoc("00000000-0000-6000-8000-00000000000a", "qussai khader"), file.AttachedBy);
        Assert.Equal("aad", file.AttachedByKind);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 14, 5, 0, TimeSpan.Zero), file.AttachedOn);
        Assert.Equal(9, file.AttachedAtRevision);
    }

    [Fact]
    public async Task Revision_0_reads_the_card_as_it_stands_now()
    {
        var server = Server(Card(14, File(Spec, "a.txt")), Updates(Update(14, Qussai, added: File(Spec, "a.txt"))));

        var files = await Gate(server).AttachmentsOfAsync(6, 0, CancellationToken.None);

        Assert.Equal($"{Wit}/workitems/6?$expand=relations&api-version=7.1", server.Requests[0].Url);
        Assert.Equal(14, Assert.Single(files).AttachedAtRevision);
    }

    [Theory]
    [InlineData("""{ "id": 6, "rev": 3, "fields": {} }""")]
    [InlineData("""{ "id": 6, "rev": 3, "fields": {}, "relations": [] }""")]
    [InlineData("""{ "id": 6, "rev": 3, "fields": {}, "relations": null }""")]
    public async Task A_card_without_a_file_has_none_and_its_history_is_not_asked_for(string card)
    {
        var server = Server(card);

        Assert.Empty(await Gate(server).AttachmentsOfAsync(6, 3, CancellationToken.None));
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task A_link_to_a_child_or_to_a_page_is_not_a_file()
    {
        var child = """{ "rel": "System.LinkTypes.Hierarchy-Forward", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/workItems/67", "attributes": { "isLocked": false, "name": "Child" } }""";
        var page = """{ "rel": "Hyperlink", "url": "https://www.canada.ca/en.html", "attributes": { "comment": "a page" } }""";
        var server = Server(Card(5, child, page));

        Assert.Empty(await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None));
        Assert.Single(server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_card_that_cannot_be_read_is_an_error_and_not_a_card_without_files(HttpStatusCode status)
    {
        var server = new Script(_ => (status, "{}"));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));
        Assert.Contains("read the attachments of work item 6 revision 12", error.Message);
    }

    [Fact]
    public async Task A_history_that_cannot_be_read_is_an_error_and_names_nobody_by_guessing()
    {
        var server = new Script(url => url.Contains("/updates?", StringComparison.Ordinal)
            ? (HttpStatusCode.ServiceUnavailable, "{}")
            : (HttpStatusCode.OK, Card(12, File(Spec, "a.txt"))));

        var error = await Assert.ThrowsAnyAsync<Exception>(() => Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));
        Assert.Contains("read the history of work item 6", error.Message);
    }

    // ---- Who attached a file ----

    [Fact]
    public async Task Who_attached_a_file_is_the_person_of_the_change_that_added_it_and_never_an_email()
    {
        var server = Server(
            Card(12, File(Spec, "a.txt"), File(Photo, "b.png")),
            Updates(
                Update(4, Reviewer, added: File(Photo, "b.png", authorized: "2026-11-10T10:00:00Z")),
                Update(9, Qussai, added: File(Spec, "a.txt"))));

        var files = await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None);

        Assert.Equal(["a.txt", "b.png"], files.Select(file => file.Name));
        Assert.Equal("qussai khader", files[0].AttachedBy!.name);
        Assert.Equal(new RequestedByDoc("11111111-2222-3333-4444-555555555555", "R. Reviewer"), files[1].AttachedBy);
        Assert.Equal(4, files[1].AttachedAtRevision);
        Assert.DoesNotContain("@", string.Join("|", files.Select(file => $"{file.AttachedBy!.id}|{file.AttachedBy.name}|{file.AttachedByKind}")));
    }

    [Fact]
    public async Task A_person_given_only_as_name_and_email_is_kept_by_the_name()
    {
        var old = """{ "name": "O. Owner <o.owner@tamarack.example>" }""";
        var server = Server(Card(3, File(Spec, "a.txt")), Updates(Update(2, old, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 3, CancellationToken.None));

        Assert.Equal(new RequestedByDoc(null, "O. Owner"), file.AttachedBy);
        Assert.Equal("", file.AttachedByKind);
    }

    [Fact]
    public async Task A_display_name_that_carries_an_id_in_brackets_is_kept_without_it()
    {
        // On 12 November 2026 the board gave the hub's own identity this way: its name, and after
        // it an id in angle brackets. A record keeps the name. What stands in brackets after a
        // name is an address or an id, and neither belongs on a record or in a log.
        var hub = """
            { "id": "00000000-0000-6000-8000-00000000000b", "displayName": "gatehouseid <00000000-0000-6000-8000-00000000000c>",
              "descriptor": "svc.ZGVhZGJlZWY" }
            """;
        var server = Server(Card(3, File(Spec, "a.txt")), Updates(Update(2, hub, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 3, CancellationToken.None));

        Assert.Equal(new RequestedByDoc("00000000-0000-6000-8000-00000000000b", "gatehouseid"), file.AttachedBy);
        Assert.Equal("svc", file.AttachedByKind);
        Assert.DoesNotContain("<", file.AttachedBy!.name);
        Assert.DoesNotContain("00000000-0000-6000-8000-00000000000c", $"{file.AttachedBy.id}|{file.AttachedBy.name}");
    }

    [Theory]
    [InlineData("aad.YTkzODFkODY", "aad")]
    [InlineData("svc.ZGVhZGJlZWY", "svc")]
    [InlineData("nodot", "")]
    public async Task The_kind_of_identity_is_the_part_of_its_descriptor_before_the_first_dot(string descriptor, string kind)
    {
        var person = Person("00000000-0000-6000-8000-00000000000a", "qussai khader", "someone@example.org", descriptor);
        var server = Server(Card(3, File(Spec, "a.txt")), Updates(Update(2, person, added: File(Spec, "a.txt"))));

        Assert.Equal(kind, Assert.Single(await Gate(server).AttachmentsOfAsync(6, 3, CancellationToken.None)).AttachedByKind);
    }

    [Fact]
    public async Task A_file_taken_away_and_attached_again_is_named_by_the_later_change()
    {
        var server = Server(
            Card(12, File(Spec, "a.txt", authorized: "2026-11-12T16:00:00Z")),
            Updates(
                Update(4, Reviewer, added: File(Spec, "a.txt", authorized: "2026-11-10T10:00:00Z")),
                Update(7, Reviewer, removed: File(Spec, "a.txt", authorized: "2026-11-10T10:00:00Z")),
                Update(11, Qussai, added: File(Spec, "a.txt", authorized: "2026-11-12T16:00:00Z"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));

        Assert.Equal("qussai khader", file.AttachedBy!.name);
        Assert.Equal(11, file.AttachedAtRevision);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 16, 0, 0, TimeSpan.Zero), file.AttachedOn);
    }

    [Fact]
    public async Task One_change_that_takes_a_file_away_and_adds_it_leaves_it_attached_by_that_change()
    {
        var both = Update(7, Qussai, added: File(Spec, "a.txt"), removed: File(Spec, "a.txt"));
        var server = Server(Card(12, File(Spec, "a.txt")), Updates(Update(4, Reviewer, added: File(Spec, "a.txt")), both));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));

        Assert.Equal(("qussai khader", 7), (file.AttachedBy!.name, file.AttachedAtRevision));
    }

    [Fact]
    public async Task The_newest_change_that_added_a_file_counts_in_whatever_order_the_history_comes()
    {
        var server = Server(
            Card(12, File(Spec, "a.txt")),
            Updates(Update(11, Qussai, added: File(Spec, "a.txt")), Update(4, Reviewer, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));

        Assert.Equal(("qussai khader", 11), (file.AttachedBy!.name, file.AttachedAtRevision));
    }

    [Fact]
    public async Task A_card_read_as_it_stands_is_held_to_the_revision_it_answered_with()
    {
        // Between the two requests the file was taken away and another person attached it
        // again. The files are those of revision 14, so the changes after it are not looked at.
        var server = Server(
            Card(14, File(Spec, "a.txt")),
            Updates(Update(14, Reviewer, added: File(Spec, "a.txt")), Update(15, Qussai, removed: File(Spec, "a.txt")), Update(16, Qussai, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 0, CancellationToken.None));

        Assert.Equal(("R. Reviewer", 14), (file.AttachedBy!.name, file.AttachedAtRevision));
    }

    [Fact]
    public async Task A_change_made_after_the_revision_that_was_asked_for_is_not_looked_at()
    {
        // The card at revision 5 holds the file Reviewer attached at revision 4. At revision 8
        // the file was taken away and at revision 9 another person attached it again: none of
        // that is on revision 5.
        var server = Server(
            Card(5, File(Spec, "a.txt", authorized: "2026-11-10T10:00:00Z")),
            Updates(
                Update(4, Reviewer, added: File(Spec, "a.txt", authorized: "2026-11-10T10:00:00Z")),
                Update(8, Qussai, removed: File(Spec, "a.txt")),
                Update(9, Qussai, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None));

        Assert.Equal("R. Reviewer", file.AttachedBy!.name);
        Assert.Equal(4, file.AttachedAtRevision);
    }

    [Fact]
    public async Task A_file_the_history_does_not_show_has_nobody_and_keeps_its_date_from_the_card()
    {
        var server = Server(
            Card(12, File(Spec, "a.txt", authorized: "2026-11-12T16:00:00Z")),
            Updates(Update(4, Reviewer, added: File(Photo, "b.png"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));

        Assert.Null(file.AttachedBy);
        Assert.Equal("", file.AttachedByKind);
        Assert.Null(file.AttachedAtRevision);
        Assert.Equal(new DateTimeOffset(2026, 11, 12, 16, 0, 0, TimeSpan.Zero), file.AttachedOn);
    }

    [Fact]
    public async Task A_change_that_names_nobody_names_nobody()
    {
        var update = """{ "id": 4, "workItemId": 6, "rev": 4, "relations": { "added": [ """ + File(Spec, "a.txt") + """ ] } }""";
        var server = Server(Card(12, File(Spec, "a.txt")), Updates(update));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 12, CancellationToken.None));

        Assert.Null(file.AttachedBy);
        Assert.Equal(4, file.AttachedAtRevision);
    }

    [Fact]
    public async Task The_history_is_read_page_by_page_until_a_page_is_not_full()
    {
        var filler = Enumerable.Range(1, AzureDevOpsWorkItemGate.UpdatesPage).Select(rev => Update(rev, Reviewer)).ToArray();
        var server = Server(
            Card(500, File(Spec, "a.txt")),
            Updates(filler),
            Updates(Update(201, Qussai, added: File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 500, CancellationToken.None));

        Assert.Equal("qussai khader", file.AttachedBy!.name);
        Assert.Equal(
            [$"{Wit}/workItems/6/updates?$top=200&$skip=0&api-version=7.1", $"{Wit}/workItems/6/updates?$top=200&$skip=200&api-version=7.1"],
            server.Requests.Skip(1).Select(request => request.Url));
    }

    [Fact]
    public async Task A_history_longer_than_the_hub_reads_stops_and_names_nobody_for_what_it_did_not_reach()
    {
        var full = Updates([.. Enumerable.Range(1, AzureDevOpsWorkItemGate.UpdatesPage).Select(rev => Update(rev, Reviewer))]);
        var server = new Script(url => url.Contains("/updates?", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, full)
            : (HttpStatusCode.OK, Card(99999, File(Spec, "a.txt"))));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 99999, CancellationToken.None));

        Assert.Null(file.AttachedBy);
        Assert.Equal(1 + AzureDevOpsWorkItemGate.UpdatesPagesAtMost, server.Requests.Count);
    }

    // ---- What a file is ----

    [Fact]
    public async Task The_files_come_in_the_order_of_their_names_and_two_with_one_name_in_the_order_of_their_ids()
    {
        var server = Server(Card(5, File(Photo, "b.txt"), File(Spec, "B.txt"), File("ffffffff-0000-0000-0000-000000000001", "a.txt"), File("00000000-0000-0000-0000-000000000002", "a.txt")));

        var files = await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None);

        Assert.Equal(
            [("B.txt", Spec), ("a.txt", "00000000-0000-0000-0000-000000000002"), ("a.txt", "ffffffff-0000-0000-0000-000000000001"), ("b.txt", Photo)],
            files.Select(file => (file.Name, file.Id)));
    }

    [Fact]
    public async Task A_file_without_a_size_or_a_comment_has_none()
    {
        var server = Server(Card(5, File(Spec, "a.txt")));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None));

        Assert.Null(file.Size);
        Assert.Equal("", file.Comment);
    }

    [Theory]
    [InlineData("https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/098a279a-60b9-40a8-868b-b7fd00c0a439?fileName=Spec.txt", Spec)]
    [InlineData("https://dev.azure.com/cloudagile-inc/6ce954b1-ce1f-45d1-b94d-e6bf2464ba2c/_apis/wit/attachments/098A279A-60B9-40A8-868B-B7FD00C0A439", Spec)]
    [InlineData("https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/not-an-id", "")]
    [InlineData("https://example.org/somewhere/098a279a-60b9-40a8-868b-b7fd00c0a439", "")]
    [InlineData("", "")]
    public async Task The_id_of_a_file_is_the_id_at_the_end_of_an_attachment_address_and_nothing_else(string url, string id)
    {
        var relation = $$"""{ "rel": "AttachedFile", "url": "{{url}}", "attributes": { "name": "a.txt" } }""";
        var server = Server(Card(5, relation));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None));

        Assert.Equal(id, file.Id);
        Assert.Equal("a.txt", file.Name);
    }

    // ---- The content of a file ----

    /// <summary>A stream that does not say how long it is, as a download without a length.</summary>
    private sealed class Unsized(byte[] bytes) : Stream
    {
        private readonly MemoryStream _inner = new(bytes);
        public int Reads { get; private set; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count)
        {
            Reads++;
            return _inner.Read(buffer, offset, Math.Min(count, 64));
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private sealed class Download(Func<HttpContent> content, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<(string Method, string Url, string? Authorization)> Requests { get; } = [];

        /// <summary>What each request said it takes as an answer.</summary>
        public List<string> Accepts { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.Method.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString()));
            Accepts.Add(request.Headers.Accept.ToString());
            return Task.FromResult(new HttpResponseMessage(status) { Content = content() });
        }
    }

    private static AzureDevOpsWorkItemGate Gate(Download server) =>
        new(new HttpClient(server), "https://dev.azure.com/cloudagile-inc/", "Gatehouse", new Token());

    [Fact]
    public async Task The_content_of_a_file_is_asked_for_by_the_id_of_the_attachment_and_comes_back_as_it_is()
    {
        byte[] bytes = [0, 255, 10, 13, 65, 66];
        var server = new Download(() => new ByteArrayContent(bytes));

        var read = await Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None);

        Assert.Equal(bytes, read);
        var request = Assert.Single(server.Requests);
        Assert.Equal(("GET", $"{Wit}/attachments/{Spec}?api-version=7.1", "Bearer token-for-the-test"), request);
        // The bytes as they are: the media type the reference gives for the content of an attachment.
        Assert.Equal("application/octet-stream", Assert.Single(server.Accepts));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public async Task A_file_that_says_its_length_is_read_only_when_it_is_within_the_limit(int length, bool kept)
    {
        var server = new Download(() => new ByteArrayContent(new byte[length]));

        var read = await Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None);

        Assert.Equal(kept ? length : null, read?.Length);
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(101, false)]
    [InlineData(5000, false)]
    public async Task A_file_that_does_not_say_its_length_is_read_no_further_than_the_limit(int length, bool kept)
    {
        var stream = new Unsized(new byte[length]);
        var server = new Download(() => new StreamContent(stream));

        var read = await Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None);

        Assert.Equal(kept ? length : null, read?.Length);
        // 64 bytes come at a time: a file past the limit is left after the read that passes it.
        Assert.True(stream.Reads <= 3, $"{stream.Reads} reads");
    }

    [Fact]
    public async Task A_file_that_says_a_length_past_the_limit_is_not_read_at_all()
    {
        var stream = new Unsized(new byte[101]);
        var content = new StreamContent(stream);
        content.Headers.ContentLength = 101;
        var server = new Download(() => content);

        var read = await Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None);

        Assert.Null(read);
        Assert.Equal(0, stream.Reads);
    }

    [Fact]
    public async Task An_empty_file_is_a_file()
    {
        var server = new Download(() => new ByteArrayContent([]));

        Assert.Empty((await Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None))!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-an-id")]
    [InlineData("098a279a-60b9-40a8-868b-b7fd00c0a439/../../workitems/6")]
    [InlineData("{098a279a-60b9-40a8-868b-b7fd00c0a439}")]
    public async Task What_is_not_the_id_of_an_attachment_is_never_asked_for(string id)
    {
        var server = new Download(() => new ByteArrayContent([1]));

        await Assert.ThrowsAsync<ArgumentException>(() => Gate(server).DownloadAttachmentAsync(id, 100, CancellationToken.None));
        Assert.Empty(server.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task A_file_that_cannot_be_downloaded_is_an_error_and_not_an_empty_file(HttpStatusCode status)
    {
        var server = new Download(() => new StringContent("{}"), status);

        var error = await Assert.ThrowsAnyAsync<Exception>(() => Gate(server).DownloadAttachmentAsync(Spec, 100, CancellationToken.None));
        Assert.Contains($"download attachment {Spec}", error.Message);
    }

    [Fact]
    public async Task A_file_without_a_name_is_still_a_file()
    {
        var relation = $$"""{ "rel": "AttachedFile", "url": "https://dev.azure.com/cloudagile-inc/_apis/wit/attachments/{{Spec}}" }""";
        var server = Server(Card(5, relation));

        var file = Assert.Single(await Gate(server).AttachmentsOfAsync(6, 5, CancellationToken.None));

        Assert.Equal(("", Spec), (file.Name, file.Id));
    }
}
