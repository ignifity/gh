using System.Reflection;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The published interfaces are what the code does (essential outcome 2C; 11 Nov 2026). The
/// OpenAPI file of the doors and the schema of the events are in interfaces/. These tests hold
/// them against the code: every name in a run record with its kind and whether it may be null
/// or absent, every list of words, the events and the answers the code builds, and a record
/// and an evidence file a whole assessment writes. The doors themselves (name, verb, path,
/// guard) are held against the source of the Intake by tests/process/test_interfaces.py.
/// </summary>
public class InterfaceTests
{
    /// <summary>Each record type the store writes, and the schema that describes it.</summary>
    private static readonly IReadOnlyDictionary<Type, string> Described = new Dictionary<Type, string>
    {
        [typeof(RunRecord)] = "RunRecord",
        [typeof(RequestedByDoc)] = "Person",
        [typeof(FindingDoc)] = "Finding",
        [typeof(UsageDoc)] = "Usage",
        [typeof(ScopeDoc)] = "ScopeDecision",
        [typeof(ScopeClauseDoc)] = "ScopeClause",
        [typeof(ApprovalBindingDoc)] = "ApprovalBinding",
        [typeof(DecisionDoc)] = "Decision",
        [typeof(OverrideDoc)] = "Override",
        [typeof(FindingItemsDoc)] = "FindingItems",
        [typeof(FindingItemRef)] = "FindingItemRef",
        [typeof(ArtefactDoc)] = "Artefact",
        [typeof(AttestationDoc)] = "Attestation",
        [typeof(ProvidedResultsDoc)] = "ProvidedResults",
        [typeof(MeasuresDoc)] = "Measures",
        [typeof(MeasureOutcomeDoc)] = "MeasureOutcome",
        [typeof(ResultsFileDoc)] = "ResultsFile",
        [typeof(MeasuredValueDoc)] = "MeasuredValue",
        [typeof(EvaluationDoc)] = "Evaluation",
        [typeof(ReassessmentDoc)] = "Reassessment",
        [typeof(WatchDoc)] = "Watch",
        [typeof(WatchedDocumentDoc)] = "WatchedDocument",
        [typeof(SystemCheckDoc)] = "SystemCheck",
        [typeof(InstrumentChangeDoc)] = "InstrumentChange",
        [typeof(ChangedItemDoc)] = "ChangedItem",
        [typeof(DeletionDoc)] = "Deletion",
        [typeof(DeletedRecordDoc)] = "DeletedRecord",
    };

    private static readonly NullabilityInfoContext Nullability = new();

    private static ParameterInfo[] Parts(Type record) => record.GetConstructors().Single().GetParameters();

    private static string[] Words(JsonElement list) => list.EnumerateArray().Select(word => word.GetString()!).ToArray();

    private static JsonElement Part(string schema, string name) => InterfaceSchema.Named(schema).GetProperty("properties").GetProperty(name);

    // ---- The record: names, kinds, what may be null, what may be absent ----

    /// <summary>What a part of a record is, in words, from its type in the code.</summary>
    private static string ShapeInCode(Type type, NullabilityInfo nullability)
    {
        var nullable = nullability.ReadState == NullabilityState.Nullable || Nullable.GetUnderlyingType(type) is not null;
        type = Nullable.GetUnderlyingType(type) ?? type;
        string shape;
        if (type == typeof(string))
        {
            shape = "string";
        }
        else if (type == typeof(long) || type == typeof(int))
        {
            shape = "integer";
        }
        else if (type == typeof(decimal))
        {
            shape = "number";
        }
        else if (type == typeof(bool))
        {
            shape = "boolean";
        }
        else if (type == typeof(DateTimeOffset))
        {
            shape = "date-time";
        }
        else if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
        {
            shape = "list of [" + ShapeInCode(type.GetGenericArguments()[0], nullability.GenericTypeArguments[0]) + "]";
        }
        else if (Described.TryGetValue(type, out var name))
        {
            shape = "a " + name;
        }
        else
        {
            throw new InvalidOperationException($"{type.Name} is held by a run record and no schema describes it.");
        }

        return nullable ? shape + " or null" : shape;
    }

    /// <summary>What a part of a record is, in the same words, from its schema.</summary>
    private static string ShapeInFile(JsonElement schema)
    {
        if (schema.TryGetProperty("anyOf", out var anyOf))
        {
            var forms = anyOf.EnumerateArray().ToArray();
            Assert.Equal(2, forms.Length);
            Assert.Equal("{\"type\":\"null\"}", JsonSerializer.Serialize(forms[1]));
            return ShapeInFile(forms[0]) + " or null";
        }

        if (schema.TryGetProperty("$ref", out var reference))
        {
            return "a " + reference.GetString()!.Split('/')[^1];
        }

        var type = schema.GetProperty("type");
        var kinds = type.ValueKind == JsonValueKind.Array ? Words(type) : [type.GetString()!];
        var kind = kinds.Single(word => word != "null");
        var shape = kind switch
        {
            "string" => schema.TryGetProperty("format", out var format) && format.GetString() == "date-time" ? "date-time" : "string",
            "integer" => "integer",
            "number" => "number",
            "boolean" => "boolean",
            "array" => "list of [" + ShapeInFile(schema.GetProperty("items")) + "]",
            _ => throw new InvalidOperationException($"A part of a record is described as {kind}."),
        };
        return kinds.Contains("null") ? shape + " or null" : shape;
    }

    [Fact]
    public void Every_type_a_run_record_holds_is_described_and_nothing_else_is()
    {
        var held = new HashSet<Type>();

        void Walk(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))
            {
                Walk(type.GetGenericArguments()[0]);
                return;
            }

            if (type.Assembly != typeof(RunRecord).Assembly || !held.Add(type))
            {
                return;
            }

            foreach (var part in Parts(type))
            {
                Walk(part.ParameterType);
            }
        }

        Walk(typeof(RunRecord));

        Assert.Equal(
            Described.Keys.Select(type => type.Name).Order(StringComparer.Ordinal),
            held.Select(type => type.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Each_schema_names_the_parts_of_its_record_and_no_other()
    {
        foreach (var (record, name) in Described)
        {
            var schema = InterfaceSchema.Named(name);

            Assert.Equal(
                Parts(record).Select(part => part.Name!).Order(StringComparer.Ordinal),
                schema.GetProperty("properties").EnumerateObject().Select(part => part.Name).Order(StringComparer.Ordinal));
            Assert.True(schema.GetProperty("additionalProperties").ValueKind == JsonValueKind.False, name);
        }
    }

    [Fact]
    public void A_part_is_required_unless_a_record_of_an_earlier_build_can_lack_it()
    {
        // A part with a default was added after the first records were written: a record from
        // before lacks it, and the code reads that record with the default.
        foreach (var (record, name) in Described)
        {
            Assert.Equal(
                Parts(record).Where(part => !part.HasDefaultValue).Select(part => part.Name!),
                Words(InterfaceSchema.Named(name).GetProperty("required")));
        }
    }

    [Fact]
    public void Each_part_is_the_kind_the_code_writes_and_may_be_null_only_where_the_code_allows_it()
    {
        foreach (var (record, name) in Described)
        {
            var schema = InterfaceSchema.Named(name).GetProperty("properties");
            foreach (var part in Parts(record))
            {
                var inCode = ShapeInCode(part.ParameterType, Nullability.Create(part));
                var inFile = ShapeInFile(schema.GetProperty(part.Name!));

                Assert.True(inCode == inFile, $"{name}.{part.Name}: the code writes {inCode}, and the file says {inFile}.");
            }
        }
    }

    // ---- The lists of words ----

    [Fact]
    public void The_states_of_a_run_are_the_ones_the_code_has()
    {
        Assert.Equal(Enum.GetNames<RunState>(), Words(Part("RunRecord", "state").GetProperty("enum")));
    }

    [Fact]
    public void The_five_results_and_the_three_confidence_levels_are_the_ones_the_code_has()
    {
        foreach (var results in new[] { Part("Finding", "result"), Part("Override", "from"), Part("Override", "to") })
        {
            Assert.Equal(FindingResults.All, Words(results.GetProperty("enum")));
        }

        foreach (var confidence in new[] { Part("Finding", "confidence"), Part("ScopeDecision", "confidence"), Part("ScopeClause", "confidence") })
        {
            Assert.Equal(ConfidenceLevels.All, Words(confidence.GetProperty("enum")));
        }
    }

    [Fact]
    public void The_kinds_and_the_results_of_a_measure_are_the_ones_the_code_has()
    {
        Assert.Equal(MeasureKinds.All, Words(Part("MeasureOutcome", "kind").GetProperty("enum")));
        Assert.Equal(MeasureEvaluation.Results, Words(Part("MeasureOutcome", "result").GetProperty("enum")));
        // The id of a catalog is what the code makes: the word and sixteen hexadecimal signs.
        Assert.Matches(Part("Measures", "catalogId").GetProperty("pattern").GetString()!, MeasureCatalog.None.Id);
    }

    [Fact]
    public void The_answers_of_a_scope_decision_and_of_a_vote_are_the_ones_the_code_has()
    {
        Assert.Equal(ScopeAnswers.All, Words(Part("ScopeDecision", "applies").GetProperty("enum")));
        Assert.Equal(ScopeAnswers.All, Words(Part("ScopeClause", "answer").GetProperty("enum")));
        Assert.Equal(
            new[] { ScopeClauseDoc.Condition, ScopeClauseDoc.Exclusion }, Words(Part("ScopeClause", "kind").GetProperty("enum")));

        // A vote is one of the three answers, or the words for an asking that gave no valid answer.
        string[] votes = [.. ScopeAnswers.All, AssessmentSpoke.NoValidAnswer];
        Assert.Equal(votes, Words(Part("ScopeClause", "votes").GetProperty("items").GetProperty("enum")));
        Assert.Equal(votes, Words(Part("ScopeDecision", "votes").GetProperty("items").GetProperty("enum")));
    }

    [Fact]
    public void The_kinds_of_decision_the_modes_of_a_check_and_its_outcomes_are_the_ones_the_code_has()
    {
        Assert.Equal(new[] { DecisionDoc.Approved, DecisionDoc.Rejected }, Words(Part("Decision", "kind").GetProperty("enum")));

        var modes = ReassessmentModes.All.Order(StringComparer.Ordinal).ToArray();
        var data = InterfaceSchema.Event.GetProperty("properties").GetProperty("data").GetProperty("properties");
        foreach (var mode in new[]
                 {
                     Part("Reassessment", "mode"), Part("ReassessmentAsk", "mode"), Part("ReassessmentAsked", "mode"),
                     data.GetProperty("reassessment").GetProperty("properties").GetProperty("mode"),
                 })
        {
            Assert.Equal(modes, Words(mode.GetProperty("enum")).Order(StringComparer.Ordinal));
        }

        // A deletion: the same two modes on the door, on its answer, on the event and on the record.
        var deletionModes = DeletionModes.All.Order(StringComparer.Ordinal).ToArray();
        foreach (var mode in new[]
                 {
                     Part("Deletion", "mode"), Part("DeletionAsk", "mode"), Part("DeletionAsked", "mode"),
                     data.GetProperty("deletion").GetProperty("properties").GetProperty("mode"),
                 })
        {
            Assert.Equal(deletionModes, Words(mode.GetProperty("enum")).Order(StringComparer.Ordinal));
        }

        var outcomes = typeof(SystemOutcomes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral).Select(field => (string)field.GetRawConstantValue()!).Order(StringComparer.Ordinal);
        Assert.Equal(outcomes, Words(Part("SystemCheck", "outcome").GetProperty("enum")).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_types_of_event_are_the_ones_the_code_has()
    {
        Assert.Equal(
            EventTypes.All.Order(StringComparer.Ordinal),
            Words(InterfaceSchema.Event.GetProperty("properties").GetProperty("type").GetProperty("enum")).Order(StringComparer.Ordinal));
    }

    // ---- The events the Intake builds ----

    private static ServiceHookNotification Moved(string to, string? from, string eventType = "workitem.updated", string? commentSha256 = null) =>
        new(
            "b7f4f097-cafe-43a2-8dd0-f762a14029fe", eventType, 4, 21, "AISystem", to, from, null,
            "99999999-8888-7777-6666-555555555555", "R. Reviewer", "cloudagile-inc", "Gatehouse",
            commentSha256, commentSha256 is null ? null : 42);

    private static IEnumerable<(string What, OutboundEvent Event)> EventsTheIntakeBuilds()
    {
        yield return ("a card enters Drafting",
            OutboundEvent.From(Moved("Drafting", "New"), new TriggerRule("AISystem", "Drafting", null, EventTypes.AssessmentRequested, 1)));
        yield return ("a person approves, with a comment",
            OutboundEvent.From(Moved("Approved", "Awaiting approval", commentSha256: new string('a', 64)),
                new TriggerRule("AISystem", "Approved", null, EventTypes.GateApproved, null)));
        yield return ("a person rejects",
            OutboundEvent.From(Moved("Rejected", "Awaiting approval"), new TriggerRule("AISystem", "Rejected", null, EventTypes.DraftRejected, null)));
        yield return ("a card is created", OutboundEvent.Information(Moved("New", null, "workitem.created")));
        yield return ("a state changes and no rule acts", OutboundEvent.Information(Moved("Awaiting approval", "Drafting")));
        yield return ("a move nobody is named for",
            OutboundEvent.Information(Moved("New", "Drafting") with { RequestedById = null, RequestedByName = null }));
        yield return ("an evaluation run of a card",
            OutboundEvent.ForEvaluation(new EvaluationAsk(4, "assessment-v11", "snap-c120d96906c924b8", "ops-1/4/1", "a workflow")));
        yield return ("an evaluation run of a register entry",
            OutboundEvent.ForEvaluation(new EvaluationAsk(0, "assessment-v11", "snap-c120d96906c924b8", "ops-1/e/1", Entry: "tea-brewer")));
        yield return ("a check of the register",
            OutboundEvent.ForReassessment(new ReassessmentAsk("snap-c120d96906c924b8", ReassessmentModes.Preview, "check 1", "a workflow")));
        yield return ("a preview of a deletion",
            OutboundEvent.ForDeletion(new DeletionAsk(4, DeletionModes.Preview, "deletion 1/preview", null, "a workflow")));
        yield return ("a deletion",
            OutboundEvent.ForDeletion(new DeletionAsk(4, DeletionModes.Delete, "deletion 1/delete", "del-0123456789abcdef")));
        yield return ("a read of a record",
            OutboundEvent.ForRead(4, "run-0123456789abcdef", "ReadRun", false, "read workflow, run 7", DateTimeOffset.UnixEpoch));
        yield return ("a read of an evidence file by a caller that did not name itself",
            OutboundEvent.ForRead(0, "run-0123456789abcdef", "ReadLatestAssessment", true, null, DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Every_event_the_intake_builds_is_what_the_event_schema_says()
    {
        var types = new HashSet<string>();
        foreach (var (what, built) in EventsTheIntakeBuilds())
        {
            var envelope = built.ToEnvelopeJson();
            var differs = InterfaceSchema.AgainstEvent(envelope);

            Assert.True(differs.Count == 0, $"{what}: {string.Join("; ", differs)}");
            // And the hub takes it: the schema and the parser describe the same event.
            Assert.True(GatehouseEventParser.Parse(envelope).Ok, what);
            types.Add(built.Type);
        }

        // Every type the Intake can publish today was built here.
        Assert.Equal(
            new[]
            {
                EventTypes.AssessmentRequested, EventTypes.DraftRejected, EventTypes.GateApproved, EventTypes.ReassessmentRequired,
                EventTypes.RecordRead, EventTypes.RecordsDeletionRequested, EventTypes.StateChanged, EventTypes.WorkItemCreated,
            },
            types.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_event_schema_refuses_what_an_event_must_never_be()
    {
        var good = EventsTheIntakeBuilds().First().Event.ToEnvelopeJson();
        Assert.Empty(InterfaceSchema.AgainstEvent(good));

        string Changed(Func<Dictionary<string, JsonElement>, Dictionary<string, JsonElement>> change, bool inData)
        {
            var envelope = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(good)!;
            if (!inData)
            {
                return JsonSerializer.Serialize(change(envelope));
            }

            var data = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(envelope["data"].GetRawText())!;
            envelope["data"] = InterfaceSchema.Parse(JsonSerializer.Serialize(change(data)));
            return JsonSerializer.Serialize(envelope);
        }

        Dictionary<string, JsonElement> With(Dictionary<string, JsonElement> parts, string name, string json)
        {
            parts[name] = InterfaceSchema.Parse(json);
            return parts;
        }

        // The work item id is a number: a string there dead letters the delivery (1 Nov 2026).
        Assert.Equal(
            ["$.data.workItemId: is string, and the interface says integer"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "workItemId", "\"4\""), inData: true)));
        // Content never rides in an event: a comment's text has no place in it.
        Assert.Equal(
            ["$.data: holds \"comment\", which the interface does not name"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "comment", "\"the text of a comment\""), inData: true)));
        // The type of the work item is a name the board gives: a text, and never an empty one.
        // An event that names no type leaves the name out (finding F26, 12 Nov 2026).
        Assert.Empty(InterfaceSchema.AgainstEvent(Changed(data => With(data, "workItemType", "\"Finding\""), inData: true)));
        Assert.Equal(
            ["$.data.workItemType: is shorter than 1 character(s)"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "workItemType", "\"\""), inData: true)));
        Assert.Equal(
            ["$.data.workItemType: is integer, and the interface says string"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "workItemType", "7"), inData: true)));
        Assert.Equal(
            ["$.data.workItemType: is null, and the interface says string"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "workItemType", "null"), inData: true)));
        Assert.Equal(
            ["$.type: \"SomethingElse\" is not one of " + string.Join(", ", Words(InterfaceSchema.Event.GetProperty("properties").GetProperty("type").GetProperty("enum")).Select(word => $"\"{word}\""))],
            InterfaceSchema.AgainstEvent(Changed(envelope => With(envelope, "type", "\"SomethingElse\""), inData: false)));
        Assert.Equal(
            ["$.subject: \"workitems/4\" does not match ^workitems/[0-9]+/revisions/[0-9]+$"],
            InterfaceSchema.AgainstEvent(Changed(envelope => With(envelope, "subject", "\"workitems/4\""), inData: false)));
        Assert.Equal(
            ["$.specversion: is \"0.3\", and the interface says \"1.0\""],
            InterfaceSchema.AgainstEvent(Changed(envelope => With(envelope, "specversion", "\"0.3\""), inData: false)));
        // Who asked is an id and a name, never one text: an address would be one.
        Assert.Equal(
            ["$.data.requested_by: is string, and the interface says object"],
            InterfaceSchema.AgainstEvent(Changed(data => With(data, "requested_by", "\"someone\""), inData: true)));
        Assert.Equal(
            ["$: has no \"time\""],
            InterfaceSchema.AgainstEvent(Changed(envelope => { envelope.Remove("time"); return envelope; }, inData: false)));
        // The envelope is a CloudEvent, and CloudEvents allows other attributes.
        Assert.Empty(InterfaceSchema.AgainstEvent(Changed(envelope => With(envelope, "datacontenttype", "\"application/json\""), inData: false)));
    }

    // ---- The two doors that ask for work: what they take and what they answer ----

    private sealed class Publisher : IEventPublisher
    {
        public List<OutboundEvent> Published { get; } = [];

        public Task PublishAsync(OutboundEvent outboundEvent, CancellationToken cancellationToken)
        {
            Published.Add(outboundEvent);
            return Task.CompletedTask;
        }
    }

    private static string Ask(params (string Name, object? Value)[] parts) =>
        JsonSerializer.Serialize(parts.ToDictionary(part => part.Name, part => part.Value));

    private static (string Name, object? Value)[] GoodEvaluation(params (string Name, object? Value)[] changed)
    {
        var parts = new Dictionary<string, object?>
        {
            ["workItemId"] = 4, ["promptVersion"] = "assessment-v11", ["snapshotId"] = "snap-c120d96906c924b8", ["label"] = "ops-1/4/1",
        };
        foreach (var (name, value) in changed)
        {
            if (value is Missing)
            {
                parts.Remove(name);
            }
            else
            {
                parts[name] = value;
            }
        }

        return parts.Select(part => (part.Key, part.Value)).ToArray();
    }

    private static readonly Missing Absent = Missing.Value;

    [Fact]
    public void The_evaluation_door_takes_what_the_file_says_it_takes_and_refuses_what_the_file_refuses()
    {
        (string What, string Body, bool Taken)[] asks =
        [
            ("a card", Ask(GoodEvaluation()), true),
            ("a card and who asks", Ask(GoodEvaluation(("requestedBy", "a workflow"))), true),
            ("a register entry", Ask(GoodEvaluation(("workItemId", Absent), ("entry", "fee-exemption-screener"))), true),
            ("a card and an entry", Ask(GoodEvaluation(("entry", "fee-exemption-screener"))), false),
            ("neither", Ask(GoodEvaluation(("workItemId", Absent))), false),
            ("work item 0", Ask(GoodEvaluation(("workItemId", 0))), false),
            ("a work item as text", Ask(GoodEvaluation(("workItemId", "4"))), false),
            ("an entry in capitals", Ask(GoodEvaluation(("workItemId", Absent), ("entry", "Fee-Exemption"))), false),
            ("an entry of 65 characters", Ask(GoodEvaluation(("workItemId", Absent), ("entry", new string('a', 65)))), false),
            ("a snapshot that is not one", Ask(GoodEvaluation(("snapshotId", "snap-1"))), false),
            ("a prompt version with a path", Ask(GoodEvaluation(("promptVersion", "../assessment-v11"))), false),
            ("no prompt version", Ask(GoodEvaluation(("promptVersion", Absent))), false),
            ("an empty label", Ask(GoodEvaluation(("label", ""))), false),
            ("a label of 81 characters", Ask(GoodEvaluation(("label", new string('a', 81)))), false),
            ("a label that starts with a space", Ask(GoodEvaluation(("label", " run 1"))), false),
            ("nobody as who asks", Ask(GoodEvaluation(("requestedBy", ""))), false),
            ("121 characters as who asks", Ask(GoodEvaluation(("requestedBy", new string('a', 121)))), false),
            ("120 characters as who asks", Ask(GoodEvaluation(("requestedBy", new string('a', 120)))), true),
            ("a label of 80 characters", Ask(GoodEvaluation(("label", new string('a', 80)))), true),
            ("an entry of 64 characters", Ask(GoodEvaluation(("workItemId", Absent), ("entry", new string('a', 64)))), true),
            ("work item 1", Ask(GoodEvaluation(("workItemId", 1))), true),
            // A text is held to its very end, by the door and by the file alike.
            ("a label with a line break at its end", Ask(GoodEvaluation(("label", "ops-1/4/1\n"))), false),
            ("a snapshot with a line break at its end", Ask(GoodEvaluation(("snapshotId", "snap-c120d96906c924b8\n"))), false),
            ("a prompt version with a line break at its end", Ask(GoodEvaluation(("promptVersion", "assessment-v11\n"))), false),
        ];

        foreach (var (what, body, taken) in asks)
        {
            Assert.True(taken == (EvaluationAsks.Parse(body).Ask is not null), $"the door: {what}");
            Assert.True(taken == (InterfaceSchema.Against("EvaluationAsk", body).Count == 0), $"the file: {what}");
        }
    }

    [Fact]
    public void The_reassessment_door_takes_what_the_file_says_it_takes_and_refuses_what_the_file_refuses()
    {
        (string What, string Body, bool Taken)[] asks =
        [
            ("a preview", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", "check 1")), true),
            ("a flag and who asks", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "flag"), ("label", "check 2"), ("requestedBy", "Q")), true),
            ("another mode", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "look"), ("label", "check 1")), false),
            ("no label", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview")), false),
            ("a snapshot in capitals", Ask(("snapshotId", "snap-C120D96906C924B8"), ("mode", "preview"), ("label", "check 1")), false),
            ("nobody as who asks", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", "check 1"), ("requestedBy", "")), false),
            ("121 characters as who asks", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", "check 1"), ("requestedBy", new string('a', 121))), false),
            ("a label that starts with a space", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", " check 1")), false),
            ("a label of 81 characters", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", new string('a', 81))), false),
            ("a label of 80 characters", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", new string('a', 80))), true),
            ("no snapshot", Ask(("mode", "preview"), ("label", "check 1")), false),
            ("a label with a line break at its end", Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "preview"), ("label", "check 1\n")), false),
            ("a snapshot with a line break at its end", Ask(("snapshotId", "snap-c120d96906c924b8\n"), ("mode", "preview"), ("label", "check 1")), false),
        ];

        foreach (var (what, body, taken) in asks)
        {
            Assert.True(taken == (ReassessmentAsks.Parse(body).Ask is not null), $"the door: {what}");
            Assert.True(taken == (InterfaceSchema.Against("ReassessmentAsk", body).Count == 0), $"the file: {what}");
        }
    }

    [Fact]
    public void The_read_doors_say_in_the_file_that_a_read_is_logged_and_how_a_caller_names_itself()
    {
        foreach (var path in new[] { "/api/runs/{workItemId}/{runId}", "/api/systems/{workItemId}/assessment" })
        {
            var door = InterfaceSchema.OpenApi.GetProperty("paths").GetProperty(path).GetProperty("get");
            var header = door.GetProperty("parameters").EnumerateArray().Single(parameter => parameter.GetProperty("in").GetString() == "header");

            Assert.Equal(ReadLog.CallerHeader, header.GetProperty("name").GetString());
            Assert.False(header.GetProperty("required").GetBoolean());
            Assert.Equal(ReadLog.MaxCallerChars, header.GetProperty("schema").GetProperty("maxLength").GetInt32());
            Assert.True(door.GetProperty("responses").TryGetProperty("503", out _), path);
        }

        // The doors the event schema names are the two read doors of the code.
        var doors = Words(InterfaceSchema.Event.GetProperty("properties").GetProperty("data").GetProperty("properties")
            .GetProperty("read").GetProperty("properties").GetProperty("door").GetProperty("enum"));
        Assert.Equal(new[] { "ReadLatestAssessment", "ReadRun" }, doors.Order(StringComparer.Ordinal));
        var source = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Intake", "ReadRunFunction.cs"));
        Assert.All(doors, door => Assert.Contains($"[Function(\"{door}\")]", source));
    }

    [Fact]
    public void The_deletion_door_takes_what_the_file_says_it_takes_and_refuses_what_the_file_refuses()
    {
        const string fingerprint = "del-0123456789abcdef";
        (string What, string Body, bool Taken)[] asks =
        [
            ("a preview", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1")), true),
            ("a preview and who asks", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("requestedBy", "Q")), true),
            ("a preview that says it expects nothing", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("expect", null)), true),
            ("a delete with the fingerprint of a preview", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", fingerprint)), true),
            ("a delete without a fingerprint", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2")), false),
            ("a delete with no fingerprint in its place", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", null)), false),
            ("a preview with a fingerprint", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("expect", fingerprint)), false),
            ("a fingerprint in capitals", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", "del-0123456789ABCDEF")), false),
            ("a fingerprint that is too short", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", "del-0123")), false),
            ("a fingerprint with a line break at its end", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", fingerprint + "\n")), false),
            ("the id of a run in the place of a fingerprint", Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", "run-0123456789abcdef")), false),
            ("another mode", Ask(("workItemId", 4), ("mode", "purge"), ("label", "deletion 1")), false),
            ("no system", Ask(("mode", "preview"), ("label", "deletion 1")), false),
            ("the register in the place of a system", Ask(("workItemId", 0), ("mode", "preview"), ("label", "deletion 1")), false),
            ("a system named in words", Ask(("workItemId", "4"), ("mode", "preview"), ("label", "deletion 1")), false),
            ("no label", Ask(("workItemId", 4), ("mode", "preview")), false),
            ("a label of 81 characters", Ask(("workItemId", 4), ("mode", "preview"), ("label", new string('a', 81))), false),
            ("a label of 80 characters", Ask(("workItemId", 4), ("mode", "preview"), ("label", new string('a', 80))), true),
            ("a label with a line break at its end", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1\n")), false),
            ("nobody as who asks", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("requestedBy", "")), false),
            ("121 characters as who asks", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("requestedBy", new string('a', 121))), false),
            ("a part the door does not know", Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1"), ("force", true)), false),
        ];

        foreach (var (what, body, taken) in asks)
        {
            Assert.True(taken == (DeletionAsks.Parse(body).Ask is not null), $"the door: {what}");
            Assert.True(taken == (InterfaceSchema.Against("DeletionAsk", body).Count == 0), $"the file: {what}");
        }
    }

    [Fact]
    public async Task What_the_deletion_door_answers_is_what_the_file_says_it_answers()
    {
        var publisher = new Publisher();

        var preview = await DeletionAsks.HandleAsync(
            Ask(("workItemId", 4), ("mode", "preview"), ("label", "deletion 1")), publisher, CancellationToken.None);
        var delete = await DeletionAsks.HandleAsync(
            Ask(("workItemId", 4), ("mode", "delete"), ("label", "deletion 2"), ("expect", "del-0123456789abcdef")), publisher, CancellationToken.None);

        Assert.Equal(new[] { 202, 202 }, new[] { preview.Status, delete.Status });
        Assert.Equal(2, publisher.Published.Count);
        Assert.All(publisher.Published, published => Assert.Empty(InterfaceSchema.AgainstEvent(published.ToEnvelopeJson())));
        foreach (var body in new[] { preview.Body, delete.Body })
        {
            Assert.Empty(InterfaceSchema.Against("DeletionAsked", body));
            var answer = InterfaceSchema.Parse(body);
            Assert.True(RunReader.IsRunId(answer.GetProperty("runId").GetString()));
            Assert.StartsWith("/api/runs/0/", answer.GetProperty("read").GetString());
        }
    }

    // ---- The results door and the results file ----

    private const string GoodResultsFile =
        """{"measuredOn":"2026-11-10","producedBy":"The test run of November","results":[{"measure":"test-set-accuracy","value":92.5,"sample":1200}]}""";

    /// <summary>A results file with one part of it written another way.</summary>
    private static string ResultsWith(string part, string written) => part switch
    {
        "measuredOn" => GoodResultsFile.Replace("\"2026-11-10\"", written),
        "producedBy" => GoodResultsFile.Replace("\"The test run of November\"", written),
        "results" => GoodResultsFile.Replace("[{\"measure\":\"test-set-accuracy\",\"value\":92.5,\"sample\":1200}]", written),
        "measure" => GoodResultsFile.Replace("\"test-set-accuracy\"", written),
        "value" => GoodResultsFile.Replace("92.5", written),
        "sample" => GoodResultsFile.Replace("1200", written),
        _ => throw new ArgumentException(part),
    };

    private static string ManyResults(int count) =>
        ResultsWith("results", "[" + string.Join(",", Enumerable.Range(1, count).Select(number => $"{{\"measure\":\"m-{number}\",\"value\":{number}}}")) + "]");

    [Fact]
    public void The_published_shape_of_a_results_file_is_what_the_hub_reads()
    {
        (string What, string File, bool Read)[] files =
        [
            ("a file with one result", GoodResultsFile, true),
            ("a result without a sample", ResultsWith("results", """[{"measure":"a","value":-0.5}]"""), true),
            ("200 results", ManyResults(200), true),
            ("201 results", ManyResults(201), false),
            ("no result", ResultsWith("results", "[]"), false),
            ("one result in the place of a list", ResultsWith("results", """{"measure":"a","value":1}"""), false),
            ("no day", GoodResultsFile.Replace("\"measuredOn\":\"2026-11-10\",", ""), false),
            ("a day in words", ResultsWith("measuredOn", "\"10 November 2026\""), false),
            ("a day as a number", ResultsWith("measuredOn", "20261110"), false),
            ("a day with a line break at its end", ResultsWith("measuredOn", "\"2026-11-10\\n\""), false),
            ("an empty producedBy", ResultsWith("producedBy", "\"\""), false),
            ("a producedBy of 200 characters", ResultsWith("producedBy", "\"" + new string('p', 200) + "\""), true),
            ("a producedBy of 201 characters", ResultsWith("producedBy", "\"" + new string('p', 201) + "\""), false),
            ("nothing as producedBy", ResultsWith("producedBy", "null"), false),
            ("a value as text", ResultsWith("value", "\"92.5\""), false),
            ("a result without a value", ResultsWith("results", """[{"measure":"a"}]"""), false),
            ("a measure in capitals", ResultsWith("measure", "\"Test-Set-Accuracy\""), false),
            ("a measure with a space", ResultsWith("measure", "\"test set accuracy\""), false),
            ("a measure of 60 characters", ResultsWith("measure", "\"" + new string('m', 60) + "\""), true),
            ("a measure of 61 characters", ResultsWith("measure", "\"" + new string('m', 61) + "\""), false),
            ("a measure with a line break at its end", ResultsWith("measure", "\"test-set-accuracy\\n\""), false),
            ("a sample of 0", ResultsWith("sample", "0"), true),
            ("a sample below 0", ResultsWith("sample", "-1"), false),
            ("nothing as a sample", ResultsWith("sample", "null"), false),
            ("a sample as text", ResultsWith("sample", "\"1200\""), false),
            ("a result with a part the hub does not know", ResultsWith("sample", "1200,\"approved\":true"), false),
            ("a file with a part the hub does not know", GoodResultsFile[..^1] + ",\"approved\":true}", false),
            ("a list in the place of the file", "[" + GoodResultsFile + "]", false),
        ];

        foreach (var (what, file, read) in files)
        {
            Assert.True(read == (ResultsFile.Parse(System.Text.Encoding.UTF8.GetBytes(file)).File is not null), $"the hub: {what}");
            Assert.True(read == (InterfaceSchema.Against("MeasuresFile", file).Count == 0), $"the file: {what}");
        }

        // What JSON Schema has no word for, the description says in words. The hub refuses each
        // of these, and the published file says so where a reader looks for it.
        (string What, string File, string Said)[] inWords =
        [
            ("a day that is not on the calendar", ResultsWith("measuredOn", "\"2026-02-30\""), "It must be a day of the calendar."),
            ("a blank producedBy", ResultsWith("producedBy", "\" \""), "not blank"),
            ("a producedBy of two lines", ResultsWith("producedBy", "\"a\\nb\""), "no line break or other control character"),
            ("a value with 7 decimals", ResultsWith("value", "0.1234567"), "at most 6 decimals"),
            ("a value past a billion", ResultsWith("value", "1000000000.5"), "not past a billion either way"),
            ("a value past a billion below 0", ResultsWith("value", "-1000000000.5"), "not past a billion either way"),
            ("a sample past a trillion", ResultsWith("sample", "1000000000001"), "from 0 to a trillion"),
            ("a measure named twice", ResultsWith("results", """[{"measure":"a","value":1},{"measure":"a","value":2}]"""), "A measure is named once."),
        ];
        var words = InterfaceSchema.Named("MeasuresFile").GetRawText();
        foreach (var (what, file, said) in inWords)
        {
            Assert.True(ResultsFile.Parse(System.Text.Encoding.UTF8.GetBytes(file)).File is null, $"the hub: {what}");
            Assert.True(InterfaceSchema.Against("MeasuresFile", file).Count == 0, $"the file has no word for it: {what}");
            Assert.Contains(said, words);
        }

        // The numbers of the file are the numbers of the code.
        Assert.Equal((200, 200, 60), (ResultsFile.ResultsAtMost, ResultsFile.ProducedByLength, Measure.IdLength));
        Assert.Equal((6, 1_000_000_000m, 1_000_000_000_000), (Measure.Decimals, Measure.NumberAtMost, ResultsFile.SampleAtMost));
    }

    private static string ResultsAsk(params (string Name, object? Value)[] changed)
    {
        var parts = new Dictionary<string, object?>
        {
            ["workItemId"] = 3, ["label"] = "ops-7.1", ["results"] = InterfaceSchema.Parse(GoodResultsFile),
        };
        foreach (var (name, value) in changed)
        {
            if (value is Missing)
            {
                parts.Remove(name);
            }
            else
            {
                parts[name] = value;
            }
        }

        return JsonSerializer.Serialize(parts);
    }

    [Fact]
    public void The_results_door_takes_what_the_file_says_it_takes_and_refuses_what_the_file_refuses()
    {
        (string What, string Body, bool Taken)[] asks =
        [
            ("a file for a system", ResultsAsk(), true),
            ("a file and who sends it", ResultsAsk(("requestedBy", "the pipeline of the screener")), true),
            ("a file and nothing as who sends it", ResultsAsk(("requestedBy", null)), true),
            ("no label", ResultsAsk(("label", Absent)), false),
            ("an empty label", ResultsAsk(("label", "")), false),
            ("a label as a number", ResultsAsk(("label", 7)), false),
            ("a label of 80 characters", ResultsAsk(("label", new string('a', 80))), true),
            ("a label of 81 characters", ResultsAsk(("label", new string('a', 81))), false),
            ("a label with a line break at its end", ResultsAsk(("label", "ops-7.1\n")), false),
            ("a label with a sign the doors do not take", ResultsAsk(("label", "a<b>")), false),
            ("no system", ResultsAsk(("workItemId", Absent)), false),
            ("the register in the place of a system", ResultsAsk(("workItemId", 0)), false),
            ("a system named in words", ResultsAsk(("workItemId", "3")), false),
            ("no file", ResultsAsk(("results", Absent)), false),
            ("a file as text", ResultsAsk(("results", GoodResultsFile)), false),
            ("a file without its day", ResultsAsk(("results", InterfaceSchema.Parse(GoodResultsFile.Replace("\"measuredOn\":\"2026-11-10\",", "")))), false),
            ("a file with a part the hub does not know", ResultsAsk(("results", InterfaceSchema.Parse(GoodResultsFile[..^1] + ",\"approved\":true}"))), false),
            ("nobody as who sends", ResultsAsk(("requestedBy", "")), false),
            ("121 characters as who sends", ResultsAsk(("requestedBy", new string('a', 121))), false),
            ("a part the door does not know", ResultsAsk(("state", "Approved")), false),
        ];

        foreach (var (what, body, taken) in asks)
        {
            Assert.True(taken == (ResultsAsks.Parse(body).Ask is not null), $"the door: {what}");
            Assert.True(taken == (InterfaceSchema.Against("ResultsAsk", body).Count == 0), $"the file: {what}");
        }
    }

    [Fact]
    public async Task What_the_results_door_answers_is_what_the_file_says_it_answers()
    {
        var publisher = new Publisher();

        var inbox = new FakeResultsInbox();

        var answer = await ResultsAsks.HandleAsync(ResultsAsk(("requestedBy", "the pipeline of the screener")), inbox, publisher, CancellationToken.None);

        Assert.Equal(202, answer.Status);
        Assert.Empty(InterfaceSchema.AgainstEvent(Assert.Single(publisher.Published).ToEnvelopeJson()));
        Assert.Empty(InterfaceSchema.Against("ResultsAsked", answer.Body));
        var said = InterfaceSchema.Parse(answer.Body);
        Assert.True(RunReader.IsRunId(said.GetProperty("runId").GetString()));
        Assert.StartsWith("/api/runs/0/", said.GetProperty("read").GetString());
        Assert.True(ResultsFile.IsDoorName(said.GetProperty("name").GetString()));
        Assert.Equal("ops-7.1", said.GetProperty("label").GetString());
        // The event names the file and does not carry it. The file the door keeps for the hub
        // is the file the schema of the doors describes.
        var named = InterfaceSchema.Parse(Assert.Single(publisher.Published).ToEnvelopeJson()).GetProperty("data").GetProperty("results");
        Assert.Equal(["label", "name", "sha256", "bytes"], named.EnumerateObject().Select(part => part.Name));
        Assert.Empty(InterfaceSchema.Against("MeasuresFile", Assert.Single(inbox.Kept.Values).content));
    }

    [Fact]
    public async Task What_the_two_doors_answer_is_what_the_file_says_they_answer()
    {
        var publisher = new Publisher();

        var card = await EvaluationAsks.HandleAsync(Ask(GoodEvaluation(("requestedBy", "a workflow"))), publisher, CancellationToken.None);
        var entry = await EvaluationAsks.HandleAsync(
            Ask(GoodEvaluation(("workItemId", Absent), ("entry", "tea-brewer"))), publisher, CancellationToken.None);
        var check = await ReassessmentAsks.HandleAsync(
            Ask(("snapshotId", "snap-c120d96906c924b8"), ("mode", "flag"), ("label", "check 2")), publisher, CancellationToken.None);

        Assert.Equal(new[] { 202, 202, 202 }, new[] { card.Status, entry.Status, check.Status });
        Assert.Empty(InterfaceSchema.Against("EvaluationAsked", card.Body));
        Assert.Empty(InterfaceSchema.Against("EvaluationAsked", entry.Body));
        Assert.Empty(InterfaceSchema.Against("ReassessmentAsked", check.Body));
        Assert.Equal(3, publisher.Published.Count);
        Assert.All(publisher.Published, published => Assert.Empty(InterfaceSchema.AgainstEvent(published.ToEnvelopeJson())));

        // The path each answer gives is a path of the read door, with a run id the door takes.
        foreach (var body in new[] { card.Body, entry.Body, check.Body })
        {
            var answer = InterfaceSchema.Parse(body);
            Assert.True(RunReader.IsRunId(answer.GetProperty("runId").GetString()));
            Assert.StartsWith("/api/runs/", answer.GetProperty("read").GetString());
        }
    }

    [Fact]
    public void A_run_id_in_the_file_is_a_run_id_at_the_door()
    {
        var pattern = InterfaceSchema.Named("RunRecord").GetProperty("properties").GetProperty("id");
        foreach (var (id, taken) in new[]
                 {
                     ("run-0123456789abcdef", true), ("run-0123456789ABCDEF", false), ("run-123", false), ("0123456789abcdef", false),
                     ("run-0123456789abcdef0", false), ("run-0123456789abcdef\n", false),
                 })
        {
            Assert.Equal(taken, RunReader.IsRunId(id));
            Assert.Equal(taken, InterfaceSchema.Problems(InterfaceSchema.Parse(JsonSerializer.Serialize(id)), pattern, InterfaceSchema.OpenApi).Count == 0);
        }
    }

    // ---- A whole assessment: the record and the evidence file it writes ----

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/adoption/v1", "AI Strategy", "Approach > Adoption", 1,
            "Uses of AI align with the stated approach (answer: met).", "https://standards.invalid/ai#adoption"),
        new("ai-strategy/notice/v1", "AI Strategy", "Approach > Notice", 1,
            "People are told that a tool takes part (answer: not met).", "https://standards.invalid/ai#notice"),
    ];

    private static JudgeAnswer ByTheWord(string user) =>
        user.Contains("(answer: not met)", StringComparison.Ordinal)
            ? FakeJudge.Answer("not met", "", "medium", "The registration does not say that people are told.")
            : FakeJudge.Answer("met", "Staff decide every referral.", "high", "People stay in charge.");

    [Fact]
    public async Task The_record_and_the_evidence_file_of_an_assessment_are_what_the_file_says()
    {
        var runs = new FakeRunStore();
        var evidence = new FakeEvidenceStore();
        var registration = new Registration(
            "Tamarack Shelf Sorter", "Q. Operator", "Sorts returned books onto shelving carts. Staff decide every referral.",
            "Level I", "AI Strategy", "Error rates are sampled quarterly by the registrar's office.");
        var run = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1", "Preparing", "evt-2",
            new RequestedByDoc("id-owner", "O. Owner"), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow,
            model: "gatehouse-judge", snapshotId: "snap-test");
        runs.Records[run.id] = run;
        var spoke = new AssessmentSpoke(
            runs, new FakeWorkItemGate(registration), new FakeJudge(ByTheWord), evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            new HubOptions("assessment-v1", "0", "gatehouse-judge", "snap-test"), new HubAudit(new FakeTraceabilityStore()),
            NullLogger<AssessmentSpoke>.Instance);

        await spoke.AssessAsync(run, CancellationToken.None);

        var stored = runs.Records[run.id];
        Assert.Equal(2, stored.findings!.Count);
        Assert.NotNull(stored.binding);
        Assert.NotNull(stored.findingItems);
        Assert.Empty(InterfaceSchema.AgainstRecord(stored));

        var file = Assert.Single(evidence.Saved.Values);
        Assert.Empty(InterfaceSchema.Against("EvidenceFile", file));
        // The door answers one or the other, and each is told from the other by the file.
        var answer = InterfaceSchema.OpenApi.GetProperty("paths").GetProperty("/api/runs/{workItemId}/{runId}").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(file), answer, InterfaceSchema.OpenApi));
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(JsonSerializer.Serialize(stored)), answer, InterfaceSchema.OpenApi));
    }

    [Fact]
    public void A_record_with_every_part_filled_is_what_the_file_says()
    {
        var person = new RequestedByDoc("id-reviewer", "R. Reviewer");
        var at = DateTimeOffset.Parse("2026-11-11T08:16:26+00:00", System.Globalization.CultureInfo.InvariantCulture);
        var clause = new ScopeClauseDoc(
            "directive/5-1/v1", ScopeClauseDoc.Condition, ScopeAnswers.No, [ScopeAnswers.No, AssessmentSpoke.NoValidAnswer, ScopeAnswers.UnableToDetermine],
            "", "low", "A reason.", "the votes were no, no valid answer, unable to determine", "5. Scope > 5.1");
        var record = new RunRecord(
            "run-0123456789abcdef", 4, 33, 1, "assessment-v11", RunState.Approved.ToString(), "evt-1", person, at, at,
            "gatehouse-judge", "snap-c120d96906c924b8",
            [new FindingDoc("f1", "directive/6-2-1/v1", "Directive", "6. Requirements > 6.2.1", "https://standards.invalid/d#6.2.1", "not met", "", "low", "Why.", "no quote")],
            new UsageDoc(9, 100, 20, 1, 5),
            "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json",
            new EvaluationDoc("ops-1/4/1", "stopped because", "tea-brewer"),
            [new ScopeDoc("s1", ["Directive"], ["directive/5-1/v1"], ScopeAnswers.UnableToDetermine, "directive/5-1/v1", "", "low", "Why.", "adjusted",
                [ScopeAnswers.Yes, ScopeAnswers.No, ScopeAnswers.No], [clause], true)],
            new ApprovalBindingDoc(new string('a', 64), new string('b', 64), new string('c', 64), new string('e', 64)),
            new DecisionDoc(DecisionDoc.Approved, person, at, "evt-2", 34, new string('c', 64), "aad", true,
                [new OverrideDoc("f1", "directive/6-2-1/v1", "6. Requirements > 6.2.1", 500, 3, "not met", "partially met", person, at, new string('d', 64), "aad", person)]),
            new ReassessmentDoc(ReassessmentModes.Flag, "check 1", "snap-dfeb22fd3bcf34d3",
                [new SystemCheckDoc(4, "Tamarack Shelf Sorter", "Approved", 33, SystemOutcomes.Affected, "Why.", "run-0123456789abcdef", "snap-dfeb22fd3bcf34d3",
                    [new InstrumentChangeDoc("Directive", 1, 2, 3, [new ChangedItemDoc("changed", "requirement", "6.2.1", "6.2.1", "https://standards.invalid/d#6.2.1", "a/v1", "a/v2", "the text")])],
                    true)],
                "stopped because"),
            new FindingItemsDoc(true, [new FindingItemRef("f1", 500)], [480, 481]),
            [
                new ArtefactDoc(
                    "098a279a-60b9-40a8-868b-b7fd00c0a439", "impact-assessment.md", 13946, new string('f', 64),
                    "https://gatehouseevidence.blob.core.windows.net/evidence/artefacts/" + new string('f', 64),
                    person, "aad", at, 30, "The assessment of March", null),
                new ArtefactDoc("", "big.zip", null, null, null, null, null, null, null, null, "The file is larger than the limit for one file (10 bytes)."),
            ],
            new MeasuresDoc(
                "measures-0123456789abcdef",
                [
                    new MeasureOutcomeDoc(
                        "m1", "test-set-accuracy", new string('1', 64), "Accuracy on the test set", MeasureKinds.Model, "accuracy", "percent",
                        90m, null, 180, 2.5m, "directive/6-3-1", FindingResults.NotMet, "87.25 percent, measured on 2026-11-10 on a sample of 1200. The measure asks for at least 90 percent.",
                        87.25m, 1200, "2026-11-10", "The test run of November", "results.measures.json", new string('f', 64), person, at),
                    new MeasureOutcomeDoc(
                        "m2", "input-data-age", new string('2', 64), "Age of the newest input data", MeasureKinds.Data, "freshness", "days",
                        null, 30m, 90, null, null, FindingResults.UnableToDetermine, "No results file on the card gives a value for this measure.",
                        null, null, null, null, null, null, null, null),
                ],
                [
                    new ResultsFileDoc(
                        "098a279a-60b9-40a8-868b-b7fd00c0a439", "results.measures.json", new string('f', 64), "2026-11-10", "The test run of November",
                        [new MeasuredValueDoc("test-set-accuracy", 87.25m, 1200), new MeasuredValueDoc("made-up", 3m, null)], ["made-up"], null),
                    new ResultsFileDoc("", "old.measures.json", null, null, null, null, null, "The hub holds no copy of this file, so it was not read."),
                ],
                ["Bad Name.json: its name is not the id of a measure: lower case letters and digits, joined by single hyphens."]),
            "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901",
            new DeletionDoc(
                4, DeletionModes.Delete, "deletion 1/delete", "del-0123456789abcdef", "del-0123456789abcdef",
                [new DeletedRecordDoc("run-0123456789abcdef", RunState.Approved.ToString(), at, at, "ops-1/4/1", DecisionDoc.Approved, true)],
                ["https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-0123456789abcdef-aaaaaaaaaaaa.json"],
                "stopped because"),
            [
                new AttestationDoc(
                    "098a279a-60b9-40a8-868b-b7fd00c0a439", "legal.attestation.json", new string('f', 64),
                    "directive/6-2-1/v1", "Legal services were consulted from the concept stage.", "2027-05-12",
                    person, "aad", at, 30, "f1", null),
                new AttestationDoc("", "big.attestation.json", null, null, null, null, null, null, null, null, null, "The hub holds no copy of this file, so it was not read."),
            ],
            new ProvidedResultsDoc(
                4, "ops-7.1", "door-2026-11-10-ffffffffffff.measures.json", new string('f', 64), 138,
                "098a279a-60b9-40a8-868b-b7fd00c0a439", true, "refused because"),
            "The card was in New when the assessment ended, so no reviewer has the findings in front of them.");

        // Every part is filled, so every part is held against the file.
        foreach (var part in Parts(typeof(RunRecord)))
        {
            Assert.True(typeof(RunRecord).GetProperty(part.Name!)!.GetValue(record) is not null, part.Name);
        }

        Assert.Empty(InterfaceSchema.AgainstRecord(record));

        // A fingerprint is del- and 16 hexadecimal signs, on the record as at the door.
        Assert.Equal(
            ["$.deletion.fingerprint: \"del-0123\" does not match ^del-[0-9a-f]{16}$"],
            InterfaceSchema.AgainstRecord(record with { deletion = record.deletion! with { fingerprint = "del-0123" } }));

        // And the check bites: one word that is not a result, one name the file does not hold.
        Assert.Equal(
            ["$.findings[0].result: \"fine\" is not one of \"met\", \"partially met\", \"not met\", \"not applicable\", \"unable to determine\""],
            InterfaceSchema.AgainstRecord(record with { findings = [record.findings![0] with { result = "fine" }] }));
        var withMore = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(JsonSerializer.Serialize(record))!;
        withMore["reviewerComment"] = InterfaceSchema.Parse("\"the text of a comment\"");
        Assert.Equal(
            ["$: holds \"reviewerComment\", which the interface does not name"],
            InterfaceSchema.Against("RunRecord", JsonSerializer.Serialize(withMore)));
        // A person is an id and a name. A text in that place is said where it stands.
        withMore.Remove("reviewerComment");
        withMore["requestedBy"] = InterfaceSchema.Parse("\"R. Reviewer\"");
        Assert.Equal(
            ["$.requestedBy: is string, and the interface says object"],
            InterfaceSchema.Against("RunRecord", JsonSerializer.Serialize(withMore)));
    }

    [Fact]
    public void The_first_record_ever_written_is_still_what_the_file_says()
    {
        // The ten parts a record had from the start, and nothing else: how a record of the
        // first build reads once the store's own names are taken off.
        const string first = """
            {"id":"run-0123456789abcdef","workItemId":3,"revision":2,"phase":1,"promptVersion":"0","state":"Preparing",
             "eventId":"b7f4f097-cafe-43a2-8dd0-f762a14029fe","requestedBy":null,
             "createdAt":"2026-11-03T15:00:00+00:00","updatedAt":"2026-11-03T15:00:00+00:00"}
            """;

        Assert.Empty(InterfaceSchema.Against("RunRecord", first));

        // The read door answers a record or an evidence file, and the file tells the two apart:
        // even this smallest record is a record and not an evidence file.
        var answer = InterfaceSchema.OpenApi.GetProperty("paths").GetProperty("/api/systems/{workItemId}/assessment").GetProperty("get")
            .GetProperty("responses").GetProperty("200").GetProperty("content").GetProperty("application/json").GetProperty("schema");
        Assert.Empty(InterfaceSchema.Problems(InterfaceSchema.Parse(first), answer, InterfaceSchema.OpenApi));
        Assert.True(InterfaceSchema.Against("EvidenceFile", first).Count > 0);
    }

    // ---- The check itself ----

    [Fact]
    public void A_word_of_json_schema_the_check_does_not_read_stops_it()
    {
        // Otherwise a schema could say more than these tests hold.
        var stopped = Assert.Throws<InvalidOperationException>(() =>
            InterfaceSchema.Problems(InterfaceSchema.Parse("3"), InterfaceSchema.Parse("{\"type\":\"integer\",\"multipleOf\":3}"), InterfaceSchema.OpenApi));
        Assert.Contains("multipleOf", stopped.Message);
        Assert.Throws<InvalidOperationException>(() =>
            InterfaceSchema.Problems(InterfaceSchema.Parse("{\"a\":1}"), InterfaceSchema.Parse("{\"properties\":{\"a\":{\"not\":{}}}}"), InterfaceSchema.OpenApi));
        // A reference is followed only inside the file, and only to something that is there.
        Assert.Throws<InvalidOperationException>(() =>
            InterfaceSchema.Problems(InterfaceSchema.Parse("1"), InterfaceSchema.Parse("{\"$ref\":\"https://example.invalid/schema.json\"}"), InterfaceSchema.OpenApi));
        Assert.Throws<InvalidOperationException>(() =>
            InterfaceSchema.Problems(InterfaceSchema.Parse("1"), InterfaceSchema.Parse("{\"$ref\":\"#/components/schemas/Nobody\"}"), InterfaceSchema.OpenApi));
        // The words that only describe are passed over.
        Assert.Empty(InterfaceSchema.Problems(
            InterfaceSchema.Parse("\"not a date\""),
            InterfaceSchema.Parse("{\"type\":\"string\",\"format\":\"date-time\",\"description\":\"d\",\"title\":\"t\",\"default\":\"x\"}"), InterfaceSchema.OpenApi));
    }

    [Fact]
    public void The_check_reads_how_many_items_a_list_holds()
    {
        static IReadOnlyList<string> Said(string value, string schema) =>
            InterfaceSchema.Problems(InterfaceSchema.Parse(value), InterfaceSchema.Parse(schema), InterfaceSchema.OpenApi);
        const string counted = "{\"type\":\"array\",\"minItems\":1,\"maxItems\":3}";

        Assert.Empty(Said("[1]", counted));
        Assert.Empty(Said("[1,\"two\",null]", counted));
        Assert.Equal(["$: has fewer than 1 item(s)"], Said("[]", counted));
        Assert.Equal(["$: has more than 3 item(s)"], Said("[1,2,3,4]", counted));
        // The count is said, and each item is still held against its own schema.
        Assert.Equal(
            ["$: has more than 2 item(s)", "$[2]: is string, and the interface says integer"],
            Said("[1,2,\"x\"]", "{\"type\":\"array\",\"maxItems\":2,\"items\":{\"type\":\"integer\"}}"));
        // A count says nothing about a value that is not a list.
        Assert.Empty(Said("\"abcd\"", "{\"minItems\":9,\"maxItems\":1}"));
    }

    // ---- The report of the indexer ----

    [Fact]
    public void The_report_of_an_index_run_is_what_the_file_says()
    {
        foreach (var (type, name) in new[] { (typeof(IndexReport), "IndexReport"), (typeof(DocumentReport), "DocumentReport"), (typeof(ChunkText), "ChunkText") })
        {
            Assert.Equal(
                type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Select(property => property.Name).Order(StringComparer.Ordinal),
                InterfaceSchema.Named(name).GetProperty("properties").EnumerateObject().Select(part => part.Name).Order(StringComparer.Ordinal));
        }

        var report = new IndexReport(
            [
                new DocumentReport("Directive on Automated Decision-Making", false, 30, 25, 3, ["a/v2"], ["a/v1"], ["a/v1"])
                {
                    Roles = new Dictionary<string, int> { ["judge"] = 20, ["gate"] = 2 },
                    Unassigned = ["b"],
                    Orphans = ["c"],
                    NewTexts = [new ChunkText("a/v2", "A > B", "The text.", "attach", ["directive/5-1"]), new ChunkText("d/v1", "D", "More.", null, null)],
                },
            ],
            null, "snap-c120d96906c924b8");

        // The door writes the report with the names as the code spells them.
        Assert.Empty(InterfaceSchema.Against("IndexReport", JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true })));
        Assert.Empty(InterfaceSchema.Against("IndexReport", JsonSerializer.Serialize(report with { SnapshotId = "snap-c120d96906c924b8" })));
        // The count of each role is a number.
        Assert.Equal(
            ["$.Documents[0].Roles.judge: is string, and the interface says integer"],
            InterfaceSchema.Against("IndexReport", JsonSerializer.Serialize(report).Replace("\"judge\":20", "\"judge\":\"20\"", StringComparison.Ordinal)));
    }
}
