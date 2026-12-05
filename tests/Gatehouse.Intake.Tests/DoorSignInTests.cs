using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Xunit;

namespace Gatehouse.Intake.Tests;

/// <summary>
/// Who signed in at a door (essential outcome 3; docs/data-control-design.md, decision 19,
/// step 4). The door reads the header of the platform only when the platform itself says that
/// its authentication is on. Then a call that no identity signed in for is refused, and who
/// signed in rides on the event of the door as "principal" and twelve signs, never as an id.
/// </summary>
public class DoorSignInTests
{
    // Ids as Microsoft Entra ID gives them. None of them may reach an event.
    private const string Pipeline = "22222222-aaaa-4bbb-8ccc-000000000002";
    private const string Other = "66666666-aaaa-4bbb-8ccc-000000000006";

    // The first twelve signs of the SHA-256 of each id in small letters. The script tests hold
    // the same two against the data check (tests/process/test_door_sign_in_code.py), so the
    // door and the check say one caller with the same signs.
    private const string PipelineSigns = "principal 0bfc761d32b9";
    private const string OtherSigns = "principal de617d9a3dd2";

    private const string ShortName = "oid";
    private const string LongName = "http://schemas.microsoft.com/identity/claims/objectidentifier";

    private static string Header(object principal) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(principal)));

    private static object Claim(string name, object? value) => new { typ = name, val = value };

    private static string Signed(string objectId = Pipeline, string name = ShortName, string provider = "aad") => Header(new
    {
        auth_typ = provider,
        claims = new[]
        {
            Claim("aud", "api://the-doors"), Claim("iss", "https://login.microsoftonline.com/a-tenant/v2.0"),
            Claim(name, objectId), Claim("azp", "an-application"), Claim("idtyp", "app"),
        },
        name_typ = "name",
        role_typ = "roles",
    });

    private sealed class Publisher : IEventPublisher
    {
        public List<OutboundEvent> Events { get; } = [];

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            Events.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class Inbox : IResultsInbox
    {
        public Task PutAsync(StagedResults file, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    [Theory]
    [InlineData("True", true)]
    [InlineData("true", true)]
    [InlineData(" TRUE ", true)]
    [InlineData("False", false)]
    [InlineData("false", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("1", false)]
    [InlineData("yes", false)]
    [InlineData("on", false)]
    [InlineData("true false", false)]
    public void The_platform_says_on_with_the_word_true_and_with_nothing_else(string? said, bool on)
    {
        Assert.Equal(on, DoorSignIn.IsOn(said));
        Assert.Equal("WEBSITE_AUTH_ENABLED", DoorSignIn.PlatformSaysOn);
    }

    [Fact]
    public void The_object_id_is_read_from_the_claims_under_the_name_of_the_token_or_the_longer_one()
    {
        Assert.Equal(Pipeline, DoorSignIn.Read(Signed()).ObjectId);
        Assert.Equal(Pipeline, DoorSignIn.Read(Signed(name: LongName)).ObjectId);
        Assert.Equal(Pipeline, DoorSignIn.Read(Signed(name: "OID")).ObjectId);
        Assert.Equal(Pipeline, DoorSignIn.Read(Signed(provider: "AAD")).ObjectId);
        Assert.Equal(Pipeline, DoorSignIn.Read("  " + Signed() + " ").ObjectId);
        // The same id in capital letters is the same identity.
        Assert.Equal(Pipeline, DoorSignIn.Read(Signed(Pipeline.ToUpperInvariant())).ObjectId);
        Assert.Equal("X-MS-CLIENT-PRINCIPAL", DoorSignIn.PrincipalHeader);
    }

    [Fact]
    public void The_same_object_id_under_both_names_is_one_identity_and_two_ids_are_none()
    {
        var both = Header(new { auth_typ = "aad", claims = new[] { Claim(ShortName, Pipeline), Claim(LongName, Pipeline.ToUpperInvariant()) } });
        Assert.Equal(Pipeline, DoorSignIn.Read(both).ObjectId);

        var two = Header(new { auth_typ = "aad", claims = new[] { Claim(ShortName, Pipeline), Claim(LongName, Other) } });
        var read = DoorSignIn.Read(two);
        Assert.Null(read.ObjectId);
        Assert.Equal("the claims hold more than one object id", read.Why);
    }

    [Fact]
    public void A_header_that_names_no_identity_of_microsoft_entra_id_gives_none_and_says_why()
    {
        (string? Header, string Why)[] cases =
        [
            (null, "the platform named no caller"),
            ("", "the platform named no caller"),
            ("   ", "the platform named no caller"),
            ("not base64 at all !", "the header of the platform is not Base64 of JSON"),
            (Convert.ToBase64String(Encoding.UTF8.GetBytes("not json")), "the header of the platform is not Base64 of JSON"),
            (Convert.ToBase64String([0xff, 0xfe, 0x00]), "the header of the platform is not Base64 of JSON"),
            (Header(new[] { 1, 2 }), "the header of the platform is not a JSON object"),
            (Header("a text"), "the header of the platform is not a JSON object"),
            (Signed(provider: "google"), "the caller signed in with another provider than Microsoft Entra ID"),
            (Signed(provider: ""), "the caller signed in with another provider than Microsoft Entra ID"),
            (Header(new { claims = new[] { Claim(ShortName, Pipeline) } }), "the caller signed in with another provider than Microsoft Entra ID"),
            (Header(new { auth_typ = 7, claims = new[] { Claim(ShortName, Pipeline) } }), "the caller signed in with another provider than Microsoft Entra ID"),
            (Header(new { auth_typ = "aad" }), "the header of the platform holds no list of claims"),
            (Header(new { auth_typ = "aad", claims = "oid" }), "the header of the platform holds no list of claims"),
            (Header(new { auth_typ = "aad", claims = Array.Empty<object>() }), "none of the 0 claim(s) is an object id"),
            (Header(new { auth_typ = "aad", claims = new[] { Claim("sub", Pipeline), Claim("appid", Pipeline) } }), "none of the 2 claim(s) is an object id"),
            (Header(new { auth_typ = "aad", claims = new object[] { "oid", 7, Claim("oidx", Pipeline) } }), "none of the 3 claim(s) is an object id"),
            (Signed("not-an-id"), "the object id among the claims is not written as an id"),
            (Signed(""), "the object id among the claims is not written as an id"),
            (Signed(Pipeline.Replace("-", "")), "the object id among the claims is not written as an id"),
            (Signed("{" + Pipeline + "}"), "the object id among the claims is not written as an id"),
            (Header(new { auth_typ = "aad", claims = new[] { Claim(ShortName, 7) } }), "the object id among the claims is not written as an id"),
            (Header(new { auth_typ = "aad", claims = new[] { Claim(ShortName, null) } }), "the object id among the claims is not written as an id"),
            (Header(new { auth_typ = "aad", claims = new[] { new { typ = ShortName } } }), "the object id among the claims is not written as an id"),
        ];

        foreach (var (header, why) in cases)
        {
            var read = DoorSignIn.Read(header);
            Assert.Null(read.ObjectId);
            Assert.Equal(why, read.Why);
        }
    }

    [Fact]
    public void A_header_that_is_too_long_is_not_read()
    {
        var read = DoorSignIn.Read(new string('A', DoorSignIn.MaxHeaderChars + 1));
        Assert.Null(read.ObjectId);
        Assert.Equal("the header of the platform is longer than a door reads", read.Why);
    }

    [Fact]
    public void A_reason_never_holds_a_value_of_a_claim()
    {
        string?[] headers =
        [
            Signed("not-an-id-" + Other), Signed(provider: "provider-" + Other),
            Header(new { auth_typ = "aad", claims = new[] { Claim(ShortName, Pipeline), Claim(LongName, Other) } }),
            Header(new { auth_typ = "aad", claims = new[] { Claim("sub", Other) } }),
        ];
        foreach (var header in headers)
        {
            var read = DoorSignIn.Read(header);
            Assert.Null(read.ObjectId);
            Assert.DoesNotContain(Other, read.Why);
            Assert.DoesNotContain(Pipeline, read.Why);
        }
    }

    [Fact]
    public void Who_signed_in_is_said_as_principal_and_twelve_signs_and_the_id_cannot_be_read_back()
    {
        Assert.Equal(PipelineSigns, DoorSignIn.Fingerprint(Pipeline));
        Assert.Equal(OtherSigns, DoorSignIn.Fingerprint(Other));
        Assert.Equal(PipelineSigns, DoorSignIn.Fingerprint(" " + Pipeline.ToUpperInvariant() + " "));
        Assert.Matches("^principal [0-9a-f]{12}$", DoorSignIn.Fingerprint(Pipeline));
        Assert.DoesNotContain(Pipeline[..8], DoorSignIn.Fingerprint(Pipeline));
    }

    [Fact]
    public void When_the_platform_does_not_say_on_the_header_is_not_looked_at()
    {
        // A header of that name is then whatever a caller wrote: nobody is said, and nothing is refused.
        foreach (var header in new[] { Signed(), Signed(Other), null, "anything", Signed(provider: "google") })
        {
            foreach (var door in new[] { "ReadRun", "RequestEvaluation", "ServiceHook", "IndexStandards" })
            {
                Assert.Equal(new SignInDecision(false, null), DoorSignIn.Decide(false, door, header));
            }
        }
    }

    [Fact]
    public void When_the_platform_says_on_a_door_says_who_signed_in()
    {
        foreach (var door in new[] { "ReadRun", "ReadLatestAssessment", "RequestEvaluation", "RequestReassessment", "RequestDeletion", "ProvideResults", "IndexStandards" })
        {
            Assert.Equal(new SignInDecision(false, PipelineSigns), DoorSignIn.Decide(true, door, Signed()));
            Assert.Equal(new SignInDecision(false, OtherSigns), DoorSignIn.Decide(true, door, Signed(Other, LongName)));
        }
    }

    [Fact]
    public void When_the_platform_says_on_a_door_refuses_a_call_that_no_identity_signed_in_for()
    {
        foreach (var header in new[] { null, "", "anything", Signed(provider: "google"), Signed("not-an-id") })
        {
            foreach (var door in new[] { "ReadRun", "RequestEvaluation", "IndexStandards", "A door that is added later", "servicehook", "SERVICEHOOK" })
            {
                Assert.Equal(new SignInDecision(true, null), DoorSignIn.Decide(true, door, header));
            }
        }

        Assert.Contains("asks for a sign in with Microsoft Entra ID beside its key", DoorSignIn.Refusal);
    }

    [Fact]
    public void The_door_of_the_service_hook_stays_outside_and_nobody_is_said_there()
    {
        Assert.Equal("ServiceHook", DoorSignIn.Outside);
        foreach (var header in new[] { null, "anything", Signed() })
        {
            Assert.Equal(new SignInDecision(false, null), DoorSignIn.Decide(true, DoorSignIn.Outside, header));
        }
    }

    [Fact]
    public void A_function_finds_who_signed_in_where_the_wiring_kept_it()
    {
        var items = new Dictionary<object, object>();
        Assert.Null(DoorSignIn.Of(items));

        items[DoorSignIn.Item] = PipelineSigns;
        Assert.Equal(PipelineSigns, DoorSignIn.Of(items));

        items[DoorSignIn.Item] = "";
        Assert.Null(DoorSignIn.Of(items));
        items[DoorSignIn.Item] = 7;
        Assert.Null(DoorSignIn.Of(items));
        items["another key"] = PipelineSigns;
        Assert.Null(DoorSignIn.Of(items));
    }

    [Fact]
    public async Task Who_signed_in_rides_on_the_event_of_each_door_as_the_id_beside_the_note()
    {
        var publisher = new Publisher();
        const string note = "a workflow, run 7";

        await EvaluationAsks.HandleAsync(
            $$"""{"workItemId":4,"promptVersion":"assessment-v15","snapshotId":"snap-0dc5fea249299ab9","label":"a","requestedBy":"{{note}}"}""",
            publisher, CancellationToken.None, PipelineSigns);
        await ReassessmentAsks.HandleAsync(
            $$"""{"snapshotId":"snap-0dc5fea249299ab9","mode":"preview","label":"a","requestedBy":"{{note}}"}""",
            publisher, CancellationToken.None, PipelineSigns);
        await DeletionAsks.HandleAsync(
            $$"""{"workItemId":4,"mode":"preview","label":"a","requestedBy":"{{note}}"}""", publisher, CancellationToken.None, PipelineSigns);
        await ReadLog.AnswerAsync(
            new RunAnswer(200, "{}", Json: true, RunId: "run-0123456789abcdef"), 4, "ReadRun", false, note, publisher,
            () => new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero), CancellationToken.None, PipelineSigns);

        Assert.Equal(4, publisher.Events.Count);
        foreach (var told in publisher.Events)
        {
            var parsed = GatehouseEventParser.Parse(told.ToEnvelopeJson());
            Assert.True(parsed.Ok, parsed.Error);
            Assert.Equal(PipelineSigns, parsed.Event!.RequestedById);
            Assert.Equal(note, parsed.Event.RequestedByName);
            Assert.DoesNotContain(Pipeline, told.ToEnvelopeJson());
        }
    }

    [Fact]
    public async Task Without_a_note_who_signed_in_is_still_on_the_event_and_without_a_sign_in_the_event_is_what_it_was()
    {
        var publisher = new Publisher();
        const string body = """{"snapshotId":"snap-0dc5fea249299ab9","mode":"preview","label":"a"}""";

        await ReassessmentAsks.HandleAsync(body, publisher, CancellationToken.None, PipelineSigns);
        await ReassessmentAsks.HandleAsync(body, publisher, CancellationToken.None);
        await ReassessmentAsks.HandleAsync(body, publisher, CancellationToken.None, null);

        var signed = GatehouseEventParser.Parse(publisher.Events[0].ToEnvelopeJson()).Event!;
        Assert.Equal(PipelineSigns, signed.RequestedById);
        Assert.Null(signed.RequestedByName);

        foreach (var told in publisher.Events.Skip(1))
        {
            var plain = GatehouseEventParser.Parse(told.ToEnvelopeJson()).Event!;
            Assert.Null(plain.RequestedById);
            Assert.Null(plain.RequestedByName);
            Assert.DoesNotContain("requested_by", told.ToEnvelopeJson());
        }

        // Who asks is no part of what is asked for: the same request is the same event and the same record.
        Assert.Single(publisher.Events.Select(told => told.Id).Distinct());
    }

    [Fact]
    public void A_read_by_another_identity_is_another_entry_and_a_read_without_a_sign_in_is_the_entry_it_was()
    {
        var at = new DateTimeOffset(2026, 11, 15, 12, 0, 0, TimeSpan.Zero);
        OutboundEvent Read(string? signedIn) => OutboundEvent.ForRead(4, "run-0123456789abcdef", "ReadRun", false, "a workflow", at, signedIn);

        // Two identities that give the same note are two callers.
        Assert.NotEqual(Read(PipelineSigns).Id, Read(OtherSigns).Id);
        Assert.NotEqual(Read(PipelineSigns).Id, Read(null).Id);
        // The reads of one identity in one hour are one entry, as the reads of one note are.
        Assert.Equal(Read(PipelineSigns).Id, Read(PipelineSigns).Id);
        // At a door that asks for no sign in, the id is made of the six parts it always had.
        Assert.Equal(
            "read-" + RunIdentity.Fingerprint("4", "run-0123456789abcdef", "ReadRun", "record", "a workflow", "2026111512")[..32],
            Read(null).Id);
        Assert.Equal(Read(null).Id, OutboundEvent.ForRead(4, "run-0123456789abcdef", "ReadRun", false, "a workflow", at).Id);
    }

    [Fact]
    public async Task A_results_file_names_who_signed_in_when_it_was_sent()
    {
        var publisher = new Publisher();
        const string body =
            """{"workItemId":3,"label":"ops-7.1","results":{"measuredOn":"2026-11-11","producedBy":"The evaluation batches of 11 November","results":[{"measure":"gatehouse-wrong-findings","value":10.1,"sample":525}]}}""";
        var answer = await ResultsAsks.HandleAsync(body, new Inbox(), publisher, CancellationToken.None, OtherSigns);

        Assert.Equal(202, answer.Status);
        var parsed = GatehouseEventParser.Parse(Assert.Single(publisher.Events).ToEnvelopeJson());
        Assert.True(parsed.Ok, parsed.Error);
        Assert.Equal(OtherSigns, parsed.Event!.RequestedById);
    }

    // The Functions and the wiring in front of them are compiled by CI only, so what they do
    // with the rules above is held here by their text.

    private static string Source(params string[] path) =>
        File.ReadAllText(Path.Combine([RepoFiles.Root, "src", "Gatehouse.Intake", .. path]));

    private static IEnumerable<string> Sources() =>
        Directory.EnumerateFiles(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) &&
                           !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar));

    [Fact]
    public void The_wiring_stands_in_front_of_every_function_that_a_call_starts_and_of_no_other()
    {
        var program = Source("Program.cs");
        var registered = program.IndexOf("builder.UseWhen<SignInMiddleware>(context =>", StringComparison.Ordinal);
        var built = program.IndexOf("builder.Build().Run();", StringComparison.Ordinal);
        Assert.True(registered > 0 && built > registered, "registered before the host is built");
        Assert.Equal(1, program.Split("<SignInMiddleware>").Length - 1);
        Assert.Contains(".First(binding => binding.Type.EndsWith(\"Trigger\")).Type == \"httpTrigger\");", program);
    }

    [Fact]
    public void The_wiring_reads_nothing_until_the_platform_says_that_its_authentication_is_on()
    {
        var wiring = Source("SignInMiddleware.cs");
        var invoke = wiring.IndexOf("public async Task Invoke(FunctionContext context, FunctionExecutionDelegate next)", StringComparison.Ordinal);
        var dark = wiring.IndexOf(
            "if (!DoorSignIn.IsOn(Environment.GetEnvironmentVariable(DoorSignIn.PlatformSaysOn)))", invoke, StringComparison.Ordinal);
        var passed = wiring.IndexOf("await next(context);", dark, StringComparison.Ordinal);
        var returned = wiring.IndexOf("return;", passed, StringComparison.Ordinal);
        var request = wiring.IndexOf("context.GetHttpRequestDataAsync()", StringComparison.Ordinal);
        var header = wiring.IndexOf("request.Headers", StringComparison.Ordinal);
        Assert.True(invoke > 0 && dark > invoke && passed > dark && returned > passed, "the first thing the wiring does is ask the platform");
        Assert.True(request > returned && header > request, "the call is looked at only after the platform said on");
        // Between the question and the first look at the call there is nothing but the way out.
        Assert.Equal(
            "{ await next(context); return; }",
            string.Join(' ', wiring[(dark + "if (!DoorSignIn.IsOn(Environment.GetEnvironmentVariable(DoorSignIn.PlatformSaysOn)))".Length)..request]
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace(" var request = await", string.Empty));
    }

    [Fact]
    public void The_wiring_refuses_with_401_runs_no_function_then_and_keeps_who_signed_in_for_the_function()
    {
        var wiring = Source("SignInMiddleware.cs");
        Assert.Contains("request.Headers.TryGetValues(DoorSignIn.PrincipalHeader, out var values)", wiring);
        Assert.Contains("var decision = DoorSignIn.Decide(true, door, header);", wiring);
        Assert.Contains("var door = context.FunctionDefinition.Name;", wiring);

        var refused = wiring.IndexOf("if (decision.Refused)", StringComparison.Ordinal);
        var status = wiring.IndexOf("request.CreateResponse(HttpStatusCode.Unauthorized);", refused, StringComparison.Ordinal);
        var body = wiring.IndexOf("await response.WriteStringAsync(DoorSignIn.Refusal);", status, StringComparison.Ordinal);
        var answer = wiring.IndexOf("context.GetInvocationResult().Value = response;", body, StringComparison.Ordinal);
        var stop = wiring.IndexOf("return;", answer, StringComparison.Ordinal);
        var kept = wiring.IndexOf("context.Items[DoorSignIn.Item] = decision.SignedIn;", StringComparison.Ordinal);
        var last = wiring.LastIndexOf("await next(context);", StringComparison.Ordinal);
        Assert.True(refused > 0 && status > refused && body > status && answer > body && stop > answer, "a refusal is answered and ends there");
        Assert.True(kept > stop && last > kept, "the function runs after who signed in was kept, and never after a refusal");
        Assert.Equal(string.Empty, wiring[(answer + "context.GetInvocationResult().Value = response;".Length)..stop].Trim());

        // The header is never written into a log, and neither is an id: only the reason and the twelve signs.
        Assert.Equal(2, wiring.Split("logger.Log").Length - 1);
        Assert.Contains("logger.LogWarning(\"Door {Door} refused a call: {Why}.\", door, DoorSignIn.Read(header).Why);", wiring);
        Assert.Contains("logger.LogInformation(\"Door {Door}: signed in as {SignedIn}.\", door, decision.SignedIn);", wiring);
    }

    [Fact]
    public void Every_door_that_tells_the_hub_something_passes_on_who_signed_in()
    {
        var told = 0;
        foreach (var file in Sources().Where(file => file.EndsWith("Function.cs", StringComparison.Ordinal)))
        {
            foreach (var line in File.ReadAllLines(file))
            {
                if (line.Contains("Asks.HandleAsync(", StringComparison.Ordinal))
                {
                    told++;
                    Assert.True(line.TrimEnd().EndsWith(", DoorSignIn.Of(request.FunctionContext.Items));", StringComparison.Ordinal), Path.GetFileName(file));
                }

                if (line.Contains("publisher, Now, cancellationToken", StringComparison.Ordinal))
                {
                    told++;
                    Assert.True(line.TrimEnd().EndsWith("publisher, Now, cancellationToken, SignedInOf(request));", StringComparison.Ordinal), Path.GetFileName(file));
                }
            }
        }

        // Four doors that ask for work and two that read.
        Assert.Equal(6, told);
    }

    [Fact]
    public void The_door_outside_is_the_function_of_the_service_hook_and_only_the_sign_in_reads_the_header_of_the_platform()
    {
        var hook = Source("ServiceHookFunction.cs");
        Assert.Contains($"[Function(\"{DoorSignIn.Outside}\")]", hook);
        Assert.Contains("AuthorizationLevel.Anonymous", hook);
        Assert.Equal(1, Sources().Count(file => File.ReadAllText(file).Contains($"[Function(\"{DoorSignIn.Outside}\")]", StringComparison.Ordinal)));

        foreach (var file in Sources())
        {
            var name = Path.GetFileName(file);
            var text = File.ReadAllText(file);
            if (name is "DoorSignIn.cs" or "SignInMiddleware.cs")
            {
                continue;
            }

            Assert.False(text.Contains("X-MS-CLIENT-PRINCIPAL", StringComparison.OrdinalIgnoreCase), name);
            Assert.False(text.Contains("DoorSignIn.PrincipalHeader", StringComparison.Ordinal), name);
            Assert.False(text.Contains("WEBSITE_AUTH", StringComparison.OrdinalIgnoreCase), name);
            Assert.False(text.Contains("DoorSignIn.Item]", StringComparison.Ordinal), name);
        }
    }
}
