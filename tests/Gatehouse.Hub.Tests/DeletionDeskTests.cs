using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The deletion of the run records of one system (essential outcome 3A; 11 Nov 2026;
/// docs/data-control-design.md, section 7). A preview names the records and deletes nothing.
/// A delete is made only for the list a preview named, record by record and only while each
/// record is still as the list read it. The record of the deletion and the timeline say what
/// was done, by whose request, and hold no content of the system. Every request here is the
/// event the door of the Intake publishes, so what the door sends is what the hub acts on.
/// </summary>
public class DeletionDeskTests
{
    private const long Card = 14;
    private const long OtherCard = 15;
    private const string Commit = "21bb858f3a0c9d4e5f60718293a4b5c6d7e8f901";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/";
    private const string Who = "deletion workflow, run 7";
    private const string Rejected = "run-000000000000000a";
    private const string Approved = "run-000000000000000b";
    private const string Evaluated = "run-000000000000000c";
    private const string OfOtherCard = "run-00000000000000f0";
    private const string CheckOfRegister = "run-00000000000000c0";
    private const string FileCopy = Evidence + "artefacts/9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08";

    private static readonly DateTimeOffset Start = new(2026, 11, 11, 15, 0, 0, TimeSpan.Zero);

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeAssessmentSpoke _spoke = new();

    private HubProcessor Hub(ITraceabilityStore? timeline = null) => new(
        _runs, new HubOptions("assessment-v11", "0", "gatehouse-judge", "snap-0dc5fea249299ab9", Commit), _spoke,
        new HubAudit(timeline ?? _timeline),
        new FakeWorkItemGate(new Registration("Tamarack Fine Relief Triage", "", "", "", "", "")),
        _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()));

    private static string Request(string mode, string label, string? expect = null, long workItemId = Card) =>
        OutboundEvent.ForDeletion(new DeletionAsk(workItemId, mode, label, expect, Who)).ToEnvelopeJson();

    private static ArtefactDoc File(string name) => new(
        "att-1", name, 2048, "9f86d081884c7d659a2feaa0c55ad015a3bf4f1b2b0b822cd15d6c15b0f00a08", FileCopy,
        new RequestedByDoc("7f1c", "O. Owner"), "user", Start, 2, "Signed by the privacy office", null);

    private static RunRecord Run(
        string id, RunState state, int minute, long workItemId = Card, DecisionDoc? decision = null,
        EvaluationDoc? evaluation = null, IReadOnlyList<ArtefactDoc>? artefacts = null) =>
        new(id, workItemId, 3, 1, "assessment-v11", state.ToString(), "evt-" + id,
            new RequestedByDoc("7f1c", "O. Owner"), Start.AddMinutes(minute), Start.AddMinutes(minute + 4),
            model: "gatehouse-judge", snapshotId: "snap-0dc5fea249299ab9",
            findings:
            [
                new FindingDoc(
                    "f-1", "req-1", "Directive on Automated Decision-Making", "Peer review", "https://example.org/6.3.5",
                    "not met", "The registration says the scoring model was never reviewed.", "high", "No review is named.", null),
            ],
            evidenceBlob: $"{Evidence}assessments/{id}-0123456789ab.json",
            evaluation: evaluation, decision: decision, artefacts: artefacts);

    /// <summary>Three records of the card, one of another card, and a check of the register
    /// that names the card. Only the first three are the records of the system.</summary>
    private void Seed()
    {
        var reviewer = new RequestedByDoc("99999999-8888-7777-6666-555555555555", "R. Reviewer");
        Add(Run(Rejected, RunState.Rejected, 0, decision: new DecisionDoc(DecisionDoc.Rejected, reviewer, Start.AddMinutes(10), "evt-r", 4)));
        Add(Run(Approved, RunState.Approved, 30, artefacts: [File("privacy-impact-assessment.pdf")],
            decision: new DecisionDoc(DecisionDoc.Approved, reviewer, Start.AddMinutes(40), "evt-a", 6, "hash-1")));
        Add(Run(Evaluated, RunState.Evaluated, 60, evaluation: new EvaluationDoc("ops-43044521233-1/run 1"),
            artefacts: [File("privacy-impact-assessment.pdf")]));
        Add(Run(OfOtherCard, RunState.Approved, 5, workItemId: OtherCard));
        Add(new RunRecord(
            CheckOfRegister, 0, 0, 0, ReassessmentDesk.Kind, RunState.Checked.ToString(), "evt-check", null, Start, Start,
            snapshotId: "snap-0dc5fea249299ab9",
            reassessment: new ReassessmentDoc(
                "preview", "ops-1/preview", "snap-0dc5fea249299ab9",
                [new SystemCheckDoc(Card, "Tamarack Fine Relief Triage", "Approved", 6, SystemOutcomes.Current, "Approved against snap-0dc5fea249299ab9.")])));
    }

    private void Add(RunRecord record) => Assert.True(_runs.Records.TryAdd(record.id, record));

    private string FingerprintNow(long workItemId = Card) => RunIdentity.ComputeDeletionFingerprint(
        workItemId, _runs.Records.Values.Where(record => record.workItemId == workItemId).Select(record => (record.id, record.state, record.updatedAt)));

    private RunRecord RecordOf(string mode, string label, long workItemId = Card) =>
        _runs.Records[RunIdentity.ComputeDeletionRunId(workItemId, mode, label)];

    private async Task<string> PreviewAsync(string label = "ops-7-1/preview")
    {
        var result = await Hub().HandleAsync(Request("preview", label), CancellationToken.None);
        Assert.Equal(HubOutcome.Checked, result.Outcome);
        return RecordOf("preview", label).deletion!.fingerprint!;
    }

    [Fact]
    public async Task A_preview_names_every_record_of_the_system_and_deletes_nothing()
    {
        Seed();
        var before = _runs.Records.Keys.ToHashSet();
        var expected = FingerprintNow();

        var result = await Hub().HandleAsync(Request("preview", "ops-7-1/preview"), CancellationToken.None);

        Assert.Equal(HubOutcome.Checked, result.Outcome);
        var id = RunIdentity.ComputeDeletionRunId(Card, "preview", "ops-7-1/preview");
        Assert.Equal(id, result.RunId);
        Assert.Contains("3 record(s)", result.Detail);
        Assert.Contains("Nothing was deleted", result.Detail);

        // Nothing went: every record that was there is there, and the store was asked to delete none.
        Assert.Empty(_runs.Deletes);
        Assert.Subset(_runs.Records.Keys.ToHashSet(), before);

        // The record of the preview is not one of the records of the system: it is under 0.
        var record = _runs.Records[id];
        Assert.Equal(0, record.workItemId);
        Assert.Equal(DeletionDesk.Kind, record.promptVersion);
        Assert.Equal(RunState.Checked.ToString(), record.state);
        Assert.Equal(Commit, record.hubCommit);
        Assert.Equal(Who, record.requestedBy?.name);

        var doc = record.deletion!;
        Assert.Equal(Card, doc.workItemId);
        Assert.Equal("preview", doc.mode);
        Assert.Equal("ops-7-1/preview", doc.label);
        Assert.Equal(expected, doc.fingerprint);
        Assert.Null(doc.expected);
        Assert.Null(doc.stopped);

        // The records in the order they were made, each with what a person needs to know it by.
        Assert.Equal([Rejected, Approved, Evaluated], doc.records.Select(one => one.id));
        Assert.Equal(["Rejected", "Approved", "Evaluated"], doc.records.Select(one => one.state));
        Assert.Equal([DecisionDoc.Rejected, DecisionDoc.Approved, null], doc.records.Select(one => one.decision));
        Assert.Equal([null, null, "ops-43044521233-1/run 1"], doc.records.Select(one => one.evaluation));
        Assert.Equal(Start.AddMinutes(30), doc.records[1].createdAt);
        Assert.Equal(Start.AddMinutes(34), doc.records[1].updatedAt);
        Assert.All(doc.records, one => Assert.False(one.deleted));
    }

    [Fact]
    public async Task The_record_lists_the_evidence_files_that_stay_each_once()
    {
        Seed();

        await PreviewAsync();

        // The assessment file of each run, and the copy of the attached file: two runs share it.
        Assert.Equal(
            [
                FileCopy,
                $"{Evidence}assessments/{Rejected}-0123456789ab.json",
                $"{Evidence}assessments/{Approved}-0123456789ab.json",
                $"{Evidence}assessments/{Evaluated}-0123456789ab.json",
            ],
            RecordOf("preview", "ops-7-1/preview").deletion!.kept);
    }

    [Fact]
    public async Task A_delete_with_the_fingerprint_of_the_preview_deletes_exactly_those_records()
    {
        Seed();
        var fingerprint = await PreviewAsync();

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Deleted, result.Outcome);
        Assert.Contains("3 record(s)", result.Detail);
        Assert.Equal([Rejected, Approved, Evaluated], _runs.Deletes);

        // The records of the system are gone. The record of another system, the check of the
        // register that names the system, and the record of the preview are where they were.
        Assert.DoesNotContain(_runs.Records.Values, record => record.workItemId == Card);
        Assert.Contains(OfOtherCard, _runs.Records.Keys);
        Assert.Contains(CheckOfRegister, _runs.Records.Keys);
        Assert.Equal(RunState.Checked.ToString(), RecordOf("preview", "ops-7-1/preview").state);

        var record = RecordOf("delete", "ops-7-1/delete");
        Assert.Equal(result.RunId, record.id);
        Assert.Equal(0, record.workItemId);
        Assert.Equal(RunState.Checked.ToString(), record.state);
        var doc = record.deletion!;
        Assert.Equal("delete", doc.mode);
        Assert.Equal(fingerprint, doc.fingerprint);
        Assert.Equal(fingerprint, doc.expected);
        Assert.Null(doc.stopped);
        Assert.Equal([Rejected, Approved, Evaluated], doc.records.Select(one => one.id));
        Assert.All(doc.records, one => Assert.True(one.deleted));
        Assert.Equal(4, doc.kept.Count);
    }

    [Fact]
    public async Task The_record_of_a_deletion_and_the_timeline_hold_no_content_of_the_system()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        var written = JsonSerializer.Serialize(RecordOf("preview", "ops-7-1/preview"))
            + JsonSerializer.Serialize(RecordOf("delete", "ops-7-1/delete"))
            + JsonSerializer.Serialize(_timeline.Docs.Values);

        // No word of a finding, no title of a requirement or of the system, no name of a file,
        // no comment of a person, and nobody who took part in the assessments.
        foreach (var content in new[]
        {
            "scoring model", "No review is named", "Peer review", "Directive on Automated", "Tamarack", "privacy-impact-assessment",
            "Signed by the privacy office", "R. Reviewer", "O. Owner", "99999999-8888", "hash-1",
        })
        {
            Assert.DoesNotContain(content, written);
        }

        Assert.Contains(Who, written);
    }

    [Fact]
    public async Task A_delete_is_refused_when_a_run_was_added_since_the_preview()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        Add(Run("run-000000000000000d", RunState.DraftPendingApproval, 90));

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Empty(_runs.Deletes);
        Assert.Equal(4, _runs.Records.Values.Count(record => record.workItemId == Card));

        var record = RecordOf("delete", "ops-7-1/delete");
        Assert.Equal(RunState.Failed.ToString(), record.state);
        var doc = record.deletion!;
        Assert.Equal(fingerprint, doc.expected);
        Assert.Equal(FingerprintNow(), doc.fingerprint);
        Assert.NotEqual(doc.expected, doc.fingerprint);
        Assert.Contains(fingerprint, doc.stopped);
        Assert.Contains(doc.fingerprint!, doc.stopped);
        Assert.Contains("Nothing was deleted", doc.stopped);

        // The record shows the records as they are now, so the next preview holds no surprise.
        Assert.Equal(4, doc.records.Count);
        Assert.All(doc.records, one => Assert.False(one.deleted));
    }

    [Theory]
    [InlineData("state")]
    [InlineData("write")]
    [InlineData("gone")]
    public async Task A_delete_is_refused_when_a_record_changed_since_the_preview(string what)
    {
        Seed();
        var fingerprint = await PreviewAsync();
        switch (what)
        {
            case "state":
                _runs.Records[Approved] = _runs.Records[Approved] with { state = RunState.Published.ToString() };
                break;
            case "write":
                _runs.Records[Approved] = _runs.Records[Approved] with { updatedAt = _runs.Records[Approved].updatedAt.AddTicks(1) };
                break;
            default:
                Assert.True(_runs.Records.TryRemove(Evaluated, out _));
                break;
        }

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Empty(_runs.Deletes);
        Assert.Equal(RunState.Failed.ToString(), RecordOf("delete", "ops-7-1/delete").state);
    }

    [Fact]
    public async Task A_delete_that_expects_the_records_of_another_system_is_refused()
    {
        Seed();
        var ofOther = FingerprintNow(OtherCard);

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", ofOther), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Empty(_runs.Deletes);
    }

    [Fact]
    public async Task A_delete_takes_no_record_of_another_system_even_with_the_same_id_in_its_list()
    {
        // The store finds a record only under the work item it belongs to.
        Seed();
        var fingerprint = await PreviewAsync();

        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(RunState.Approved.ToString(), _runs.Records[OfOtherCard].state);
        Assert.DoesNotContain(OfOtherCard, _runs.Deletes);
        Assert.DoesNotContain(CheckOfRegister, _runs.Deletes);
    }

    [Fact]
    public async Task The_timeline_of_the_system_says_what_was_asked_and_what_was_done()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        var previewed = Assert.Single(_timeline.Actions(HubActions.RecordsDeletionPreviewed));
        var started = Assert.Single(_timeline.Actions(HubActions.RecordsDeletionStarted));
        var deleted = Assert.Single(_timeline.Actions(HubActions.RecordsDeleted));
        Assert.Empty(_timeline.Actions(HubActions.RecordsDeletionStopped));

        // On the timeline of the system, which stays, by the hub, for the one who asked.
        foreach (var entry in new[] { previewed, started, deleted })
        {
            Assert.Equal("14", entry.requirementId);
            Assert.Equal(Card, entry.workItemId);
            Assert.Equal($"workitems/{Card}/revisions/0", entry.subject);
            Assert.Equal(HubAudit.Actor, entry.actor);
            Assert.Equal(Who, entry.requestedBy?.name);
            Assert.Equal(fingerprint, entry.facts!["fingerprint"]);
            Assert.Equal("3", entry.facts["records"]);
        }

        Assert.Equal(RunIdentity.ComputeDeletionRunId(Card, "preview", "ops-7-1/preview"), previewed.runId);
        Assert.Equal("preview", previewed.facts!["mode"]);
        Assert.Equal("0", previewed.facts["deleted"]);
        Assert.Contains("Nothing was deleted", previewed.reason);

        Assert.Equal(result.RunId, started.runId);
        Assert.Equal(result.RunId, deleted.runId);
        Assert.Equal("delete", deleted.facts!["mode"]);
        Assert.Equal("ops-7-1/delete", deleted.facts["label"]);
        Assert.Equal("3", deleted.facts["deleted"]);
        Assert.Equal("4", deleted.facts["evidenceFilesKept"]);
        Assert.Contains("3", deleted.reason);
        Assert.Contains(result.RunId!, deleted.reason);
    }

    [Fact]
    public async Task The_timeline_says_that_a_deletion_begins_before_the_first_record_goes()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        var startedBeforeTheFirstDelete = false;
        var listSavedBeforeTheFirstDelete = false;
        _runs.BeforeDelete = _ =>
        {
            if (_runs.Deletes.Count == 0)
            {
                startedBeforeTheFirstDelete = _timeline.Actions(HubActions.RecordsDeletionStarted).Count == 1;
                listSavedBeforeTheFirstDelete = RecordOf("delete", "ops-7-1/delete").deletion!.records.Count == 3;
            }
        };

        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.True(startedBeforeTheFirstDelete);
        Assert.True(listSavedBeforeTheFirstDelete);
    }

    private sealed class TimelineThatFailsOn(string action, FakeTraceabilityStore inner) : ITraceabilityStore
    {
        public Task<CreateOutcome> TryCreateAsync(TimelineDoc doc, CancellationToken cancellationToken) =>
            doc.type == action
                ? throw new InvalidOperationException("The timeline answered 503.")
                : inner.TryCreateAsync(doc, cancellationToken);
    }

    [Fact]
    public async Task Nothing_is_deleted_when_the_timeline_cannot_say_that_the_deletion_begins()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        var broken = new TimelineThatFailsOn(HubActions.RecordsDeletionStarted, _timeline);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Hub(broken).HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None));

        Assert.Empty(_runs.Deletes);
        Assert.Equal(3, _runs.Records.Values.Count(record => record.workItemId == Card));

        // The message is retried. With the timeline back, the deletion is made.
        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Deleted, result.Outcome);
        Assert.DoesNotContain(_runs.Records.Values, record => record.workItemId == Card);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_deletion_that_was_cut_resumes_from_its_list_and_takes_no_record_the_preview_did_not_name(bool cutAfterTheRecordWentAndBeforeItWasMarked)
    {
        Seed();
        var fingerprint = await PreviewAsync();
        void Cut(string id)
        {
            if (id == Approved)
            {
                throw new InvalidOperationException("The store answered 503.");
            }
        }

        if (cutAfterTheRecordWentAndBeforeItWasMarked)
        {
            _runs.AfterDelete = Cut;
        }
        else
        {
            _runs.BeforeDelete = Cut;
        }

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None));

        var cut = RecordOf("delete", "ops-7-1/delete");
        Assert.NotEqual(RunState.Checked.ToString(), cut.state);
        Assert.NotEqual(RunState.Failed.ToString(), cut.state);
        Assert.True(cut.deletion!.records.Single(one => one.id == Rejected).deleted);
        Assert.False(cut.deletion.records.Single(one => one.id == Evaluated).deleted);

        // Between the two deliveries a new run of the system appears. It was in no preview.
        _runs.BeforeDelete = null;
        _runs.AfterDelete = null;
        Add(Run("run-000000000000000d", RunState.DraftPendingApproval, 90));
        var listsRead = 0;
        _runs.AfterRunsOf = () => listsRead++;

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), 2, CancellationToken.None);

        Assert.Equal(HubOutcome.Deleted, result.Outcome);
        Assert.Equal(0, listsRead); // the list is the one in the record, not a new one
        Assert.Equal(["run-000000000000000d"], _runs.Records.Values.Where(record => record.workItemId == Card).Select(record => record.id));
        var doc = RecordOf("delete", "ops-7-1/delete").deletion!;
        Assert.Equal([Rejected, Approved, Evaluated], doc.records.Select(one => one.id));
        Assert.All(doc.records, one => Assert.True(one.deleted));
        Assert.Equal(RunState.Checked.ToString(), RecordOf("delete", "ops-7-1/delete").state);
        Assert.Single(_timeline.Actions(HubActions.RecordsDeletionStarted));
        Assert.Single(_timeline.Actions(HubActions.RecordsDeleted));
    }

    [Fact]
    public async Task A_record_that_changed_between_two_deliveries_of_a_cut_deletion_is_not_deleted()
    {
        // The list is the one the first delivery saved. A record is held against that list,
        // not against what the record is when the second delivery comes to it.
        Seed();
        var fingerprint = await PreviewAsync();
        _runs.BeforeDelete = id =>
        {
            if (id == Approved)
            {
                throw new InvalidOperationException("The store answered 503.");
            }
        };
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None));
        _runs.BeforeDelete = null;
        _runs.Records[Evaluated] = _runs.Records[Evaluated] with { state = RunState.Failed.ToString() };

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), 2, CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal([Rejected, Approved], _runs.Deletes);
        Assert.Equal(RunState.Failed.ToString(), _runs.Records[Evaluated].state);
        var record = RecordOf("delete", "ops-7-1/delete");
        Assert.Equal(RunState.Failed.ToString(), record.state);
        Assert.Contains(Evaluated, record.deletion!.stopped);
        Assert.Contains("2 of 3", record.deletion.stopped);
        Assert.Equal([true, true, false], record.deletion.records.Select(one => one.deleted));
    }

    [Fact]
    public async Task A_record_that_changes_under_the_deletion_stops_it()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        _runs.BeforeDelete = id =>
        {
            if (id == Approved)
            {
                // Another writer lands between the list and the delete of this record.
                _runs.Records[Approved] = _runs.Records[Approved] with { updatedAt = _runs.Records[Approved].updatedAt.AddSeconds(1) };
            }
        };

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Blocked, result.Outcome);
        Assert.Equal([Rejected], _runs.Deletes);
        Assert.Contains(Approved, _runs.Records.Keys);
        Assert.Contains(Evaluated, _runs.Records.Keys);

        var record = RecordOf("delete", "ops-7-1/delete");
        Assert.Equal(RunState.Failed.ToString(), record.state);
        Assert.Contains(Approved, record.deletion!.stopped);
        Assert.Contains("1 of 3", record.deletion.stopped);
        Assert.Equal([true, false, false], record.deletion.records.Select(one => one.deleted));

        var stopped = Assert.Single(_timeline.Actions(HubActions.RecordsDeletionStopped));
        Assert.Equal("14", stopped.requirementId);
        Assert.Equal("1", stopped.facts!["deleted"]);
        Assert.Equal("3", stopped.facts["records"]);
        Assert.Empty(_timeline.Actions(HubActions.RecordsDeleted));

        // The same request again adds nothing: a stopped deletion is not taken up by a replay.
        _runs.BeforeDelete = null;
        var again = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, again.Outcome);
        Assert.Equal([Rejected], _runs.Deletes);
    }

    [Fact]
    public async Task A_refused_delete_is_on_the_timeline_of_the_system_with_its_reason()
    {
        Seed();

        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", "del-0000000000000000"), CancellationToken.None);

        var stopped = Assert.Single(_timeline.Actions(HubActions.RecordsDeletionStopped));
        Assert.Equal("14", stopped.requirementId);
        Assert.Equal(Who, stopped.requestedBy?.name);
        Assert.Equal("0", stopped.facts!["deleted"]);
        Assert.Equal("del-0000000000000000", stopped.facts["expected"]);
        Assert.Contains("del-0000000000000000", stopped.reason);
        Assert.Empty(_timeline.Actions(HubActions.RecordsDeletionStarted));
        Assert.Empty(_timeline.Actions(HubActions.RecordsDeleted));
    }

    [Fact]
    public async Task The_same_request_again_is_a_replay_and_adds_nothing()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);
        Add(Run("run-000000000000000d", RunState.Approved, 90));

        var preview = await Hub().HandleAsync(Request("preview", "ops-7-1/preview"), CancellationToken.None);
        var delete = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, preview.Outcome);
        Assert.Equal(HubOutcome.Acknowledged, delete.Outcome);
        Assert.Equal(3, _runs.Deletes.Count);
        Assert.Contains("run-000000000000000d", _runs.Records.Keys);
        Assert.Equal(3, RecordOf("preview", "ops-7-1/preview").deletion!.records.Count);

        // The replays are on the timeline of the system too.
        var replays = _timeline.Actions(HubActions.ReplayIgnored);
        Assert.Equal(2, replays.Count);
        Assert.All(replays, entry => Assert.Equal("14", entry.requirementId));
    }

    [Fact]
    public async Task A_system_without_a_record_can_be_previewed_and_a_delete_of_it_deletes_nothing()
    {
        var fingerprint = await PreviewAsync();

        Assert.Equal(RunIdentity.ComputeDeletionFingerprint(Card, []), fingerprint);
        Assert.Empty(RecordOf("preview", "ops-7-1/preview").deletion!.records);
        Assert.Empty(RecordOf("preview", "ops-7-1/preview").deletion!.kept);

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Deleted, result.Outcome);
        Assert.Contains("0 record(s)", result.Detail);
        Assert.Empty(_runs.Deletes);
        Assert.Equal("0", Assert.Single(_timeline.Actions(HubActions.RecordsDeleted)).facts!["deleted"]);
    }

    [Theory]
    [InlineData(RunState.Preparing)]
    [InlineData(RunState.Drafting)]
    [InlineData(RunState.DecisionRequired)]
    public async Task A_run_that_never_ended_is_named_and_deleted_like_the_others(RunState state)
    {
        // The request waits in the session of the work item, so a run that is still at work
        // ends first. A record found in such a state belongs to a run that was cut for good.
        Add(Run(Approved, RunState.Approved, 0));
        Add(Run("run-000000000000000e", state, 30));
        var fingerprint = await PreviewAsync();

        var result = await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(HubOutcome.Deleted, result.Outcome);
        Assert.DoesNotContain(_runs.Records.Values, record => record.workItemId == Card);
    }

    [Fact]
    public async Task The_list_is_in_the_order_the_records_were_made_and_they_go_in_that_order()
    {
        // The ids stand in another order than the moments, and two records share a moment.
        Add(Run("run-00000000000000b0", RunState.Rejected, 0));
        Add(Run("run-00000000000000a0", RunState.Approved, 30));
        Add(Run("run-00000000000000d0", RunState.Evaluated, 60, evaluation: new EvaluationDoc("ops-1/run 2")));
        Add(Run("run-00000000000000c0", RunState.Evaluated, 60, evaluation: new EvaluationDoc("ops-1/run 1")));
        string[] made = ["run-00000000000000b0", "run-00000000000000a0", "run-00000000000000c0", "run-00000000000000d0"];

        var fingerprint = await PreviewAsync();
        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Equal(made, RecordOf("preview", "ops-7-1/preview").deletion!.records.Select(one => one.id));
        Assert.Equal(made, RecordOf("delete", "ops-7-1/delete").deletion!.records.Select(one => one.id));
        Assert.Equal(made, _runs.Deletes);
    }

    [Fact]
    public async Task A_deletion_starts_no_assessment_and_writes_no_record_under_the_system()
    {
        Seed();

        var fingerprint = await PreviewAsync();
        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        Assert.Empty(_spoke.Runs);
        Assert.DoesNotContain(_runs.Records.Values, record => record.workItemId == Card);
        Assert.Equal(2, _runs.Records.Values.Count(record => record.promptVersion == DeletionDesk.Kind));
        Assert.All(_runs.Records.Values.Where(record => record.promptVersion == DeletionDesk.Kind), record => Assert.Equal(0, record.workItemId));
    }

    [Fact]
    public async Task Two_requests_about_two_systems_are_two_records()
    {
        Seed();

        await Hub().HandleAsync(Request("preview", "ops-7-1/preview"), CancellationToken.None);
        await Hub().HandleAsync(Request("preview", "ops-7-1/preview", workItemId: OtherCard), CancellationToken.None);

        var first = RecordOf("preview", "ops-7-1/preview");
        var second = RecordOf("preview", "ops-7-1/preview", OtherCard);
        Assert.NotEqual(first.id, second.id);
        Assert.Equal([Rejected, Approved, Evaluated], first.deletion!.records.Select(one => one.id));
        Assert.Equal([OfOtherCard], second.deletion!.records.Select(one => one.id));
        Assert.NotEqual(first.deletion.fingerprint, second.deletion.fingerprint);
    }

    [Theory]
    [InlineData("preview", null, "previewed")]
    [InlineData("delete", "del-0123456789abcdef", "deleted")]
    public async Task The_request_itself_is_on_the_timeline_of_the_system_before_the_hub_acts(string mode, string? expect, string word)
    {
        // The audit queue has no filter: the request lands on the timeline whatever the hub does with it.
        var result = await new AuditProcessor(_timeline).HandleAsync(Request(mode, "ops-7-1/" + mode, expect), CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var entry = Assert.Single(_timeline.Docs.Values);
        Assert.Equal(TimelineDoc.KindEvent, entry.kind);
        Assert.Equal(EventTypes.RecordsDeletionRequested, entry.type);
        Assert.Equal("14", entry.requirementId);
        Assert.Equal(Who, entry.requestedBy?.name);
        Assert.Contains(word, entry.reason);
        Assert.Contains("No person moved the card", entry.reason);
        Assert.Equal(mode, entry.facts!["deletion"]);
        Assert.Equal("ops-7-1/" + mode, entry.facts["label"]);
        Assert.Equal(expect, entry.facts.TryGetValue("expected", out var expected) ? expected : null);
    }

    [Fact]
    public async Task The_records_of_a_preview_of_a_delete_and_of_a_refused_delete_are_what_the_interface_says()
    {
        Seed();
        var fingerprint = await PreviewAsync();
        await Hub().HandleAsync(Request("delete", "ops-7-1/refused", "del-0000000000000000"), CancellationToken.None);
        await Hub().HandleAsync(Request("delete", "ops-7-1/delete", fingerprint), CancellationToken.None);

        var records = new[] { RecordOf("preview", "ops-7-1/preview"), RecordOf("delete", "ops-7-1/refused"), RecordOf("delete", "ops-7-1/delete") };

        Assert.Equal(["Checked", "Failed", "Checked"], records.Select(record => record.state));
        Assert.All(records, record => Assert.Empty(InterfaceSchema.AgainstRecord(record)));

        // And as the read door gives them: the stored document, without the names of the store.
        Assert.All(records, record => Assert.Empty(InterfaceSchema.Against("RunRecord", RunReader.Clean(JsonSerializer.Serialize(record)))));
    }

    [Theory]
    [InlineData(false, "read workflow, run 7", "The record of run run-0123456789abcdef was read through the door ReadRun, once or more in this hour. The caller is named by its own note. The door takes a key, so this is not a proven identity.")]
    [InlineData(true, null, "The evidence file of run run-0123456789abcdef was read through the door ReadRun, once or more in this hour. The caller did not say who it is. The door takes a key, so this is not a proven identity.")]
    public async Task A_read_of_a_record_is_on_the_timeline_of_its_work_item(bool evidence, string? caller, string reason)
    {
        var read = OutboundEvent.ForRead(Card, "run-0123456789abcdef", "ReadRun", evidence, caller, DateTimeOffset.UnixEpoch).ToEnvelopeJson();

        var result = await new AuditProcessor(_timeline).HandleAsync(read, CancellationToken.None);

        Assert.Equal(AuditOutcome.Recorded, result.Outcome);
        var entry = Assert.Single(_timeline.Docs.Values);
        Assert.Equal(TimelineDoc.KindEvent, entry.kind);
        Assert.Equal(EventTypes.RecordRead, entry.type);
        Assert.Equal("14", entry.requirementId);
        Assert.Equal(caller, entry.requestedBy?.name);
        Assert.Equal(reason, entry.reason);
        Assert.Equal("run-0123456789abcdef", entry.facts!["runId"]);
        Assert.Equal("ReadRun", entry.facts["door"]);
        Assert.Equal(evidence ? "true" : "false", entry.facts["evidence"]);
        Assert.Equal(3, entry.facts.Count);

        // The same event again is the same entry: a redelivery never doubles a read.
        Assert.Equal(AuditOutcome.Duplicate, (await new AuditProcessor(_timeline).HandleAsync(read, CancellationToken.None)).Outcome);
        Assert.Single(_timeline.Docs.Values);
    }

    [Fact]
    public async Task The_hub_does_nothing_with_a_read_that_reaches_its_work_queue()
    {
        Seed();
        var before = _runs.Records.Count;
        var read = OutboundEvent.ForRead(Card, Approved, "ReadRun", false, "read workflow, run 7", DateTimeOffset.UnixEpoch).ToEnvelopeJson();

        var result = await Hub().HandleAsync(read, CancellationToken.None);

        Assert.Equal(HubOutcome.Acknowledged, result.Outcome);
        Assert.Equal(before, _runs.Records.Count);
        Assert.Empty(_runs.Deletes);
        Assert.Empty(_spoke.Runs);
        Assert.Empty(_timeline.Docs);
    }

    [Fact]
    public void The_actions_of_a_deletion_are_among_the_actions_of_the_hub()
    {
        foreach (var action in new[]
        {
            HubActions.RecordsDeletionPreviewed, HubActions.RecordsDeletionStarted, HubActions.RecordsDeleted, HubActions.RecordsDeletionStopped,
        })
        {
            Assert.Contains(action, HubActions.All);
        }
    }

    [Fact]
    public async Task The_store_deletes_a_record_only_as_the_list_read_it()
    {
        // The fake deletes only a record that is still what the caller says it is, like the
        // store: a point read with its ETag, then a delete with IfMatch.
        Add(Run(Approved, RunState.Approved, 0));
        var held = _runs.Records[Approved];

        Assert.Equal(DeleteOutcome.NotFound, await _runs.TryDeleteAsync(Approved, OtherCard, held.state, held.updatedAt, CancellationToken.None));
        Assert.Equal(DeleteOutcome.Changed, await _runs.TryDeleteAsync(Approved, Card, "Rejected", held.updatedAt, CancellationToken.None));
        Assert.Equal(DeleteOutcome.Changed, await _runs.TryDeleteAsync(Approved, Card, held.state, held.updatedAt.AddTicks(1), CancellationToken.None));
        Assert.Contains(Approved, _runs.Records.Keys);
        Assert.Equal(DeleteOutcome.Deleted, await _runs.TryDeleteAsync(Approved, Card, held.state, held.updatedAt, CancellationToken.None));
        Assert.Equal(DeleteOutcome.NotFound, await _runs.TryDeleteAsync(Approved, Card, held.state, held.updatedAt, CancellationToken.None));
    }
}
