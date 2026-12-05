using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The files a person attached to the card of a system (essential outcome 4D;
/// docs/evidence-and-measures-design.md, step E2): the hub keeps a copy of each under the hash
/// of its content, says who attached it, names the ones it holds no copy of with the reason,
/// and binds the approval to the list.
/// </summary>
public class ArtefactTests
{
    private const string A = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string B = "d3cbc148-a333-487c-91f7-16b0a75f6407";
    private const string C = "11111111-2222-3333-4444-555555555555";
    private const string At = "https://gatehouseevidence.invalid/evidence/";

    private static readonly RequestedByDoc Owner = new("id-owner", "O. Owner");
    private static readonly DateTimeOffset Attached = new(2026, 11, 12, 14, 5, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Shelf Sorter", "Q. Operator", "Sorts returned books.", "Level I", "AI Strategy", "Error rates are sampled quarterly.",
        WorkItemType: "AISystem");

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static CardAttachment File(string id, string name, long? size = null, string comment = "") =>
        new(id, name, size, comment, Owner, "aad", Attached, 3);

    private static (FakeWorkItemGate Gate, FakeEvidenceStore Evidence) Card(params (CardAttachment File, byte[]? Bytes)[] files)
    {
        var gate = new FakeWorkItemGate(Registered);
        gate.Attachments[1] = [.. files.Select(file => file.File)];
        foreach (var (file, bytes) in files)
        {
            if (bytes is not null)
            {
                gate.Files[file.Id] = bytes;
            }
        }

        return (gate, new FakeEvidenceStore { At = At });
    }

    // ---- The desk ----

    [Fact]
    public async Task A_file_is_kept_under_the_hash_of_its_content_and_named_with_who_attached_it()
    {
        var bytes = Encoding.UTF8.GetBytes("abc");
        var (gate, evidence) = Card((File(A, "impact-assessment.md", 3, "The assessment of March"), bytes));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None));

        const string sha = "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"; // SHA-256 of "abc"
        Assert.Equal(
            new ArtefactDoc(A, "impact-assessment.md", 3, sha, At + "artefacts/" + sha, Owner, "aad", Attached, 3, "The assessment of March", null),
            artefact);
        Assert.Equal(bytes, evidence.Bytes["artefacts/" + sha]);
        Assert.Equal([7], gate.AttachmentsAsked); // the files of the revision that is assessed
        Assert.Equal([(A, ArtefactDesk.FileBytesAtMost)], gate.Downloads);
    }

    [Fact]
    public async Task A_card_without_files_gives_an_empty_list_and_nothing_is_downloaded_or_saved()
    {
        var (gate, evidence) = Card();

        Assert.Empty(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None));
        Assert.Empty(gate.Downloads);
        Assert.Empty(evidence.BytesSaves);
    }

    [Fact]
    public async Task The_size_on_the_record_is_the_size_of_the_bytes_that_were_read_not_what_the_card_said()
    {
        var (gate, evidence) = Card((File(A, "a.txt", size: 9000), new byte[40]), (File(B, "b.txt", size: null), new byte[41]));

        var artefacts = await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None);

        Assert.Equal([40, 41], artefacts.Select(artefact => artefact.size));
    }

    [Fact]
    public async Task The_same_content_attached_two_times_is_one_copy_and_two_files_on_the_record()
    {
        var bytes = Encoding.UTF8.GetBytes("the same words");
        var (gate, evidence) = Card((File(A, "a.txt"), bytes), (File(B, "copy of a.txt"), bytes));

        var artefacts = await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None);

        Assert.Equal(2, artefacts.Count);
        Assert.Equal(artefacts[0].sha256, artefacts[1].sha256);
        Assert.Equal(artefacts[0].copy, artefacts[1].copy);
        Assert.Single(evidence.Bytes);
    }

    [Fact]
    public async Task A_file_the_card_says_is_larger_than_the_limit_is_named_and_never_downloaded()
    {
        var (gate, evidence) = Card((File(A, "big.zip", size: 101), new byte[101]));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, fileBytesAtMost: 100, cardBytesAtMost: 1000, CancellationToken.None));

        Assert.Equal("The file is larger than the limit for one file (100 bytes).", artefact.notCollected);
        Assert.Equal((101, null, null), (artefact.size, artefact.sha256, artefact.copy));
        Assert.Equal((Owner, "aad", Attached, 3), (artefact.attachedBy, artefact.attachedByKind, artefact.attachedAt, artefact.attachedAtRevision));
        Assert.Empty(gate.Downloads);
        Assert.Empty(evidence.BytesSaves);
    }

    [Fact]
    public async Task A_file_exactly_as_large_as_the_limit_is_kept()
    {
        var (gate, evidence) = Card((File(A, "a.bin", size: 100), new byte[100]));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, 100, 100, CancellationToken.None));

        Assert.Null(artefact.notCollected);
        Assert.Equal(100, artefact.size);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(40L)]
    public async Task A_file_that_turns_out_larger_than_the_limit_when_it_is_read_is_named_and_not_kept(long? saidSize)
    {
        // The card gives no size, or a smaller one than the truth. The limit is held on the bytes.
        var (gate, evidence) = Card((File(A, "a.bin", saidSize), new byte[101]));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, 100, 1000, CancellationToken.None));

        Assert.Equal(ArtefactDesk.TooLarge(100), artefact.notCollected);
        Assert.Equal(saidSize, artefact.size);
        Assert.Equal([(A, 100L)], gate.Downloads);
        Assert.Empty(evidence.BytesSaves);
    }

    [Fact]
    public async Task A_file_without_an_address_is_named_and_not_asked_for()
    {
        var (gate, evidence) = Card((File("", "odd.txt"), null));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None));

        Assert.Equal(("", "odd.txt", ArtefactDesk.NoAddress), (artefact.attachmentId, artefact.name, artefact.notCollected));
        Assert.Empty(gate.Downloads);
    }

    [Fact]
    public async Task The_files_of_one_card_stay_under_the_limit_for_a_card_and_a_later_file_that_fits_is_still_kept()
    {
        // In the order of the names: 60 fits, 50 would make 110, 30 makes 90, 20 would make 110.
        var (gate, evidence) = Card(
            (File(A, "a.bin", 60), new byte[60]), (File(B, "b.bin", 50), new byte[50]),
            (File(C, "c.bin", 30), new byte[30]), (File("22222222-2222-2222-2222-222222222222", "d.bin"), new byte[20]));

        var artefacts = await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, fileBytesAtMost: 100, cardBytesAtMost: 100, CancellationToken.None);

        Assert.Equal(
            [null, ArtefactDesk.PastTheCard(100), null, ArtefactDesk.PastTheCard(100)],
            artefacts.Select(artefact => artefact.notCollected));
        // The second was not asked for, because the card said its size. The fourth gave none, so it was read and then left.
        Assert.Equal([A, C, "22222222-2222-2222-2222-222222222222"], gate.Downloads.Select(download => download.Id));
        Assert.Equal(2, evidence.Bytes.Count);
    }

    [Fact]
    public async Task A_download_that_fails_is_an_error_and_not_a_file_that_was_looked_at()
    {
        var (gate, evidence) = Card((File(A, "a.txt"), null)); // the board has the file, and the download is refused

        await Assert.ThrowsAsync<InvalidOperationException>(() => new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None));
    }

    [Fact]
    public async Task A_file_with_nobody_named_and_no_comment_says_so_with_nothing()
    {
        var (gate, evidence) = Card((new CardAttachment(A, "a.txt", null, ""), Encoding.UTF8.GetBytes("x")));

        var artefact = Assert.Single(await new ArtefactDesk(gate, evidence).CollectAsync(5, 7, CancellationToken.None));

        Assert.Null(artefact.attachedBy);
        Assert.Null(artefact.attachedByKind);
        Assert.Null(artefact.attachedAt);
        Assert.Null(artefact.attachedAtRevision);
        Assert.Null(artefact.comment);
    }

    // ---- The spoke ----

    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/people/v1", "AI Strategy", "Approach > People", 1,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
    ];

    private static AssessmentSpoke Spoke(FakeRunStore runs, FakeWorkItemGate gate, FakeEvidenceStore evidence, FakeTraceabilityStore timeline) =>
        new(
            runs, gate, new FakeJudge(_ => FakeJudge.Answer("not applicable", "", "medium", "Not an obligation.")), evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(System.IO.File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(timeline), NullLogger<AssessmentSpoke>.Instance);

    private static RunRecord NewRun(FakeRunStore runs, EvaluationDoc? evaluation = null)
    {
        var record = new RunRecord(
            RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
            "Preparing", "evt-1", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, evaluation: evaluation);
        runs.Records[record.id] = record;
        return record;
    }

    [Fact]
    public async Task An_assessment_collects_the_files_of_the_revision_it_assesses_and_writes_them_on_the_record_the_evidence_and_the_timeline()
    {
        var bytes = Encoding.UTF8.GetBytes("A report of March.");
        var (gate, evidence) = Card((File(A, "report.md", comment: "The report"), bytes));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        var artefact = Assert.Single(runs.Records[run.id].artefacts!);
        Assert.Equal((A, "report.md", Sha(bytes), At + "artefacts/" + Sha(bytes)), (artefact.attachmentId, artefact.name, artefact.sha256, artefact.copy));
        Assert.Equal([2], gate.AttachmentsAsked);

        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        var inFile = Assert.Single(file.RootElement.GetProperty("artefacts").EnumerateArray());
        Assert.Equal(Sha(bytes), inFile.GetProperty("sha256").GetString());
        Assert.Equal("O. Owner", inFile.GetProperty("attachedBy").GetProperty("name").GetString());

        var entry = Assert.Single(timeline.Actions(HubActions.ArtefactsCollected));
        Assert.Equal(
            "1 file(s) were attached to work item 5 at revision 2. The hub holds a copy of 1 of them in the evidence store, each under the hash of its content.",
            entry.reason);
        Assert.Equal(("1", "1", Sha(bytes)), (entry.facts!["artefacts"], entry.facts["collected"], entry.facts["sha256"]));
        // The content of a file and its name are not facts of the timeline.
        Assert.DoesNotContain("report.md", string.Join("|", entry.facts.Values) + entry.reason);
    }

    [Fact]
    public async Task The_timeline_says_how_many_files_the_hub_holds_a_copy_of_and_only_their_hashes()
    {
        var bytes = Encoding.UTF8.GetBytes("kept");
        var (gate, evidence) = Card((File(A, "kept.txt"), bytes), (File("", "no address.txt"), null));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        var entry = Assert.Single(timeline.Actions(HubActions.ArtefactsCollected));
        Assert.Equal(
            "2 file(s) were attached to work item 5 at revision 2. The hub holds a copy of 1 of them in the evidence store, each under the hash of its content, " +
            "and 1 could not be kept: the run record says why.",
            entry.reason);
        Assert.Equal(("2", "1", Sha(bytes)), (entry.facts!["artefacts"], entry.facts["collected"], entry.facts["sha256"]));
        Assert.Contains("2 file(s) were attached to this card when it was assessed. Gatehouse keeps a copy of 1 of them", Assert.Single(gate.Comments));
    }

    [Fact]
    public async Task A_card_without_files_is_said_as_such_on_the_record_and_on_the_timeline()
    {
        var (gate, evidence) = Card();
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        Assert.NotNull(runs.Records[run.id].artefacts);
        Assert.Empty(runs.Records[run.id].artefacts!);
        Assert.Equal("No file was attached to work item 5 at revision 2.", Assert.Single(timeline.Actions(HubActions.ArtefactsCollected)).reason);
        Assert.Contains("No file was attached to this card when it was assessed.", Assert.Single(gate.Comments));
    }

    [Fact]
    public async Task A_run_that_is_resumed_keeps_the_files_it_collected_and_asks_for_none_again()
    {
        var bytes = Encoding.UTF8.GetBytes("first");
        var (gate, evidence) = Card((File(A, "a.txt"), bytes));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        var spoke = Spoke(runs, gate, evidence, timeline);
        await spoke.AssessAsync(run, CancellationToken.None);

        // A crash after the card moved and before the run did. Meanwhile the card got another file.
        gate.Attachments[1] = [File(A, "a.txt"), File(B, "b.txt")];
        gate.Files[B] = Encoding.UTF8.GetBytes("second");
        runs.Records[run.id] = runs.Records[run.id] with { state = RunState.Drafting.ToString() };
        await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal("a.txt", Assert.Single(runs.Records[run.id].artefacts!).name);
        Assert.Single(gate.AttachmentsAsked);
        Assert.Single(gate.Downloads);
        Assert.Single(timeline.Actions(HubActions.ArtefactsCollected));
    }

    [Fact]
    public async Task A_pass_that_was_cut_after_the_record_and_before_the_timeline_is_finished_by_the_next_one()
    {
        var bytes = Encoding.UTF8.GetBytes("first");
        var (gate, evidence) = Card((File(A, "a.txt"), bytes));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        // The record holds the files, and the timeline says nothing yet.
        runs.Records[run.id] = run with { artefacts = [Kept(A, "a.txt", Sha(bytes))] };

        await Spoke(runs, gate, evidence, timeline).AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Empty(gate.AttachmentsAsked);
        var entry = Assert.Single(timeline.Actions(HubActions.ArtefactsCollected));
        Assert.Equal(("1", "1", Sha(bytes)), (entry.facts!["artefacts"], entry.facts["collected"], entry.facts["sha256"]));
    }

    [Fact]
    public async Task An_evaluation_run_collects_no_file()
    {
        var (gate, evidence) = Card((File(A, "a.txt"), Encoding.UTF8.GetBytes("x")));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs, new EvaluationDoc("batch-1/5/1"));

        await Spoke(runs, gate, evidence, timeline).AssessAsync(run, CancellationToken.None);

        Assert.Null(runs.Records[run.id].artefacts);
        Assert.Empty(gate.AttachmentsAsked);
        Assert.Empty(evidence.BytesSaves);
        Assert.Empty(timeline.Actions(HubActions.ArtefactsCollected));
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        Assert.Equal(JsonValueKind.Null, file.RootElement.GetProperty("artefacts").ValueKind);
    }

    // ---- The fingerprint of the files ----

    private static ArtefactDoc Kept(string id, string name, string sha) => new(id, name, 1, sha, At + "artefacts/" + sha, Owner, "aad", Attached, 3, null, null);

    [Fact]
    public void The_fingerprint_of_the_files_is_made_of_the_id_the_name_and_the_hash_of_each_in_order()
    {
        var one = Kept(A, "a.txt", new string('1', 64));
        var two = Kept(B, "b.txt", new string('2', 64));

        Assert.Equal(
            RunIdentity.Fingerprint(A, "a.txt", new string('1', 64), B, "b.txt", new string('2', 64)),
            ApprovalBinding.ArtefactsSha256([one, two]));
        var same = ApprovalBinding.ArtefactsSha256([one, two]);
        Assert.NotEqual(same, ApprovalBinding.ArtefactsSha256([two, one]));
        Assert.NotEqual(same, ApprovalBinding.ArtefactsSha256([one]));
        Assert.NotEqual(same, ApprovalBinding.ArtefactsSha256([one, two with { name = "B.txt" }]));
        Assert.NotEqual(same, ApprovalBinding.ArtefactsSha256([one, two with { sha256 = new string('3', 64) }]));
        Assert.NotEqual(same, ApprovalBinding.ArtefactsSha256([one, two with { attachmentId = C }]));
        // Who attached a file, when, and where the copy is are not part of what was assessed.
        Assert.Equal(same, ApprovalBinding.ArtefactsSha256([one with { attachedBy = null, attachedAt = null, copy = "elsewhere", comment = "x", size = 9 }, two]));
        Assert.NotEqual(ApprovalBinding.ArtefactsSha256([]), ApprovalBinding.ArtefactsSha256([one with { sha256 = null }]));
    }

    [Fact]
    public void What_differs_between_the_files_of_a_run_and_the_files_of_the_card_is_counted_by_attachment()
    {
        var one = Kept(A, "a.txt", new string('1', 64));
        var two = Kept(B, "b.txt", new string('2', 64));
        static CardAttachment Now(string id, string name) => new(id, name, 1, "");

        Assert.Equal("0 added, 0 taken away, 0 renamed", ApprovalBinding.FilesDifference([one, two], [Now(A, "a.txt"), Now(B, "b.txt")]));
        Assert.Equal("1 added, 0 taken away, 0 renamed", ApprovalBinding.FilesDifference([one], [Now(A, "a.txt"), Now(B, "b.txt")]));
        Assert.Equal("0 added, 2 taken away, 0 renamed", ApprovalBinding.FilesDifference([one, two], []));
        Assert.Equal("0 added, 0 taken away, 1 renamed", ApprovalBinding.FilesDifference([one, two], [Now(A, "a.txt"), Now(B, "B.txt")]));
        // A file that was replaced is a new attachment under the old name.
        Assert.Equal("1 added, 1 taken away, 0 renamed", ApprovalBinding.FilesDifference([one], [Now(C, "a.txt")]));
        // A file without an id is told by its name, and never taken for one that has an id.
        var bare = one with { attachmentId = "" };
        Assert.Equal("0 added, 0 taken away, 0 renamed", ApprovalBinding.FilesDifference([bare], [Now("", "a.txt")]));
        Assert.Equal("1 added, 1 taken away, 0 renamed", ApprovalBinding.FilesDifference([bare], [Now("", "other.txt")]));
        Assert.Equal("1 added, 1 taken away, 0 renamed", ApprovalBinding.FilesDifference([bare], [Now(A, "a.txt")]));
        // Also when its name is the id of another attachment.
        Assert.Equal("1 added, 1 taken away, 0 renamed", ApprovalBinding.FilesDifference([bare with { name = A }], [Now(A, "x.txt")]));
    }

    // ---- The card comment ----

    [Fact]
    public void The_comment_lists_each_file_with_who_attached_it_and_the_start_of_its_hash_or_why_there_is_no_copy()
    {
        var sha = new string('a', 12) + new string('b', 52);
        var text = AssessmentSummary.Files(
        [
            new ArtefactDoc(A, "impact <b>assessment</b>.md", 13946, sha, At + "artefacts/" + sha, new RequestedByDoc("id", "O. <i>Owner</i>"), "aad", Attached, 3, "a private note", null),
            new ArtefactDoc(B, "big.zip", 70000000, null, null, null, null, null, null, null, ArtefactDesk.TooLarge(10)),
            new ArtefactDoc("", "", null, null, null, null, null, null, null, null, ArtefactDesk.NoAddress),
        ]);

        Assert.StartsWith("3 file(s) were attached to this card when it was assessed. Gatehouse keeps a copy of 1 of them, each under the hash of its content. The findings above do not read them yet.<ul>", text);
        Assert.Contains("<li>impact &lt;b&gt;assessment&lt;/b&gt;.md, 13,946 bytes, attached by O. &lt;i&gt;Owner&lt;/i&gt; on 12 Nov 2026, 14:05 UTC; SHA-256 aaaaaaaaaaaa</li>", text);
        Assert.Contains("<li>big.zip, 70,000,000 bytes, the history of the card does not say who attached it; no copy was kept: The file is larger than the limit for one file (10 bytes).</li>", text);
        Assert.Contains("<li>(a file without a name), the history of the card does not say who attached it; no copy was kept: The card gives no address the hub can read this file from.</li>", text);
        Assert.DoesNotContain("a private note", text); // what a person wrote beside a file stays on the card and the record
        Assert.DoesNotContain("<b>", text);
        Assert.EndsWith("</ul>", text);
    }

    [Fact]
    public void A_reason_is_shown_as_text_whatever_it_holds()
    {
        // The reasons are the hub's own words today. The record is still read from a store, so
        // nothing of it is written on the card as markup.
        var text = AssessmentSummary.Files([new ArtefactDoc(A, "odd.bin", 5, null, null, null, null, null, null, null, "a <script>reason</script>")]);

        Assert.Contains("no copy was kept: a &lt;script&gt;reason&lt;/script&gt;</li>", text);
        Assert.DoesNotContain("<script>", text);
    }

    [Fact]
    public void A_long_list_of_files_is_cut_and_the_comment_says_how_many_are_left_to_the_record()
    {
        var many = Enumerable.Range(0, AssessmentSummary.FileLines + 3).Select(number => Kept(A, $"file-{number:00}.txt", new string('c', 64))).ToArray();

        var text = AssessmentSummary.Files(many);

        Assert.Equal(AssessmentSummary.FileLines, text.Split("<li>").Length - 1);
        Assert.EndsWith("</ul>The run record names the other 3.", text);
    }

    [Fact]
    public void No_file_is_one_plain_sentence()
    {
        Assert.Equal("No file was attached to this card when it was assessed.", AssessmentSummary.Files([]));
    }
}
