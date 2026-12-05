using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Gatehouse.Core;
using Gatehouse.Intake;
using Gatehouse.Standards;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The measures of the organization at an assessment (essential outcome 6; 11 Nov 2026;
/// docs/evidence-and-measures-design.md, step E3). The owner of a system attaches a results
/// file to its card, the hub reads its own copy of it, and the measures are held against the
/// numbers in code. A measure that is missed is a finding with an owner, and a reviewer can
/// accept it as an exception with a reason.
/// </summary>
public class MeasureTests
{
    private const string A = "098a279a-60b9-40a8-868b-b7fd00c0a439";
    private const string B = "d3cbc148-a333-487c-91f7-16b0a75f6407";
    private const string At = "https://gatehouseevidence.invalid/evidence/";

    private static readonly RequestedByDoc Owner = new("id-owner", "O. Owner");
    private static readonly DateTimeOffset Attached = new(2026, 11, 11, 14, 5, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Made = new(2026, 11, 11, 18, 0, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "AI Strategy", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private static readonly Measure Accuracy =
        new("test-set-accuracy", "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null, null, null);

    private static readonly Measure Gap =
        new("outcome-gap", "Gap in outcomes between two groups", "output", "fairness", "points", null, 5m, 90, null, null, null, null);

    private static readonly Measure Freshness =
        new("input-data-age", "Age of the newest input data", "data", "freshness", "days", null, 30m, 90, null, null, null, null);

    private static readonly MeasureCatalog Catalog = new([Accuracy, Gap, Freshness]);

    private const string Results =
        """{"measuredOn":"2026-11-10","producedBy":"The test run of November","results":[{"measure":"test-set-accuracy","value":92.5,"sample":1200},{"measure":"outcome-gap","value":7}]}""";

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string Sha(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static RunRecord Run(EvaluationDoc? evaluation = null) => new(
        RunIdentity.ComputeRunId(5, 2, 1, "assessment-v1"), 5, 2, 1, "assessment-v1",
        "Preparing", "evt-1", null, Made, Made, evaluation: evaluation);

    /// <summary>A file of the card as the hub collected it, with its copy in the store.</summary>
    private static ArtefactDoc Kept(FakeEvidenceStore evidence, string id, string name, string content, DateTimeOffset? at = null)
    {
        var bytes = Bytes(content);
        evidence.Bytes[ArtefactDesk.BlobName(Sha(bytes))] = bytes;
        return new ArtefactDoc(id, name, bytes.Length, Sha(bytes), At + ArtefactDesk.BlobName(Sha(bytes)), Owner, "aad", at ?? Attached, 2, null, null);
    }

    private static Task<MeasuresDoc> Evaluate(
        FakeEvidenceStore evidence, IReadOnlyList<ArtefactDoc> artefacts, MeasureCatalog? catalog = null, RunRecord? run = null, params string[] judged) =>
        new MeasureDesk(evidence, catalog ?? Catalog).EvaluateAsync(
            run ?? Run(), Registered, artefacts, judged.ToHashSet(StringComparer.Ordinal), CancellationToken.None);

    // ---- The desk ----

    [Fact]
    public async Task The_measures_are_held_against_the_hubs_own_copy_of_the_results_file()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);
        var run = Run();

        var measures = await Evaluate(evidence, [file], run: run);

        Assert.Equal(Catalog.Id, measures.catalogId);
        Assert.Null(measures.unreadable);
        // The copy is read by the hash of the file, and the card is not asked again.
        Assert.Equal([ArtefactDesk.BlobName(file.sha256!)], evidence.BytesReads);
        Assert.Equal(
            [("input-data-age", "unable to determine"), ("outcome-gap", "not met"), ("test-set-accuracy", "met")],
            measures.outcomes.Select(outcome => (outcome.measureId, outcome.result)).ToArray());

        var met = measures.outcomes[2];
        Assert.Equal(
            new MeasureOutcomeDoc(
                AssessmentSpoke.FindingId(run.id, "measure:test-set-accuracy"), "test-set-accuracy", Accuracy.Fingerprint(),
                "Accuracy on the test set", "model", "accuracy", "percent", 90m, null, 180, null, null,
                "met", "92.5 percent, measured on 2026-11-10 on a sample of 1200. The measure asks for at least 90 percent.",
                92.5m, 1200, "2026-11-10", "The test run of November", "screener.measures.json", file.sha256, Owner, Attached),
            met);
        var missed = measures.outcomes[1];
        Assert.Equal(("7 points, measured on 2026-11-10. The measure asks for at most 5 points.", 7m, null), (missed.why, missed.value, missed.sample));
        var none = measures.outcomes[0];
        Assert.Equal("No results file on the card gives a value for this measure.", none.why);
        Assert.Equal((null, null, null, null, null, null), (none.value, none.measuredOn, none.producedBy, none.fileName, none.fileSha256, none.providedBy));

        var read = Assert.Single(measures.files);
        Assert.Equal((A, "screener.measures.json", file.sha256, "2026-11-10", "The test run of November"), (read.attachmentId, read.name, read.sha256, read.measuredOn, read.producedBy));
        Assert.Equal([new MeasuredValueDoc("test-set-accuracy", 92.5m, 1200), new MeasuredValueDoc("outcome-gap", 7m, null)], read.results!.ToArray());
        Assert.Null(read.unknown);
        Assert.Null(read.notRead);
    }

    [Fact]
    public async Task A_file_that_is_not_a_results_file_is_not_read_and_not_listed()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var note = Kept(evidence, A, "impact-assessment.md", Results);

        var measures = await Evaluate(evidence, [note]);

        Assert.Empty(evidence.BytesReads);
        Assert.Empty(measures.files);
        Assert.All(measures.outcomes, outcome => Assert.Equal(FindingResults.UnableToDetermine, outcome.result));
    }

    [Fact]
    public async Task A_results_file_the_hub_holds_no_copy_of_is_named_and_gives_no_value()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var large = new ArtefactDoc(A, "all.measures.json", 70000000, null, null, Owner, "aad", Attached, 2, null, ArtefactDesk.TooLarge(10));

        var measures = await Evaluate(evidence, [large]);

        Assert.Empty(evidence.BytesReads);
        var file = Assert.Single(measures.files);
        Assert.Equal(
            "The hub holds no copy of this file, so it was not read. The file is larger than the limit for one file (10 bytes).",
            file.notRead);
        Assert.Equal((null, null, null, null), (file.sha256, file.measuredOn, file.results, file.unknown));
        Assert.All(measures.outcomes, outcome => Assert.Equal(FindingResults.UnableToDetermine, outcome.result));
    }

    [Fact]
    public async Task A_copy_that_does_not_have_the_hash_of_its_name_stops_the_run()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);
        evidence.Bytes[ArtefactDesk.BlobName(file.sha256!)] = Bytes(Results.Replace("92.5", "99.5"));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Evaluate(evidence, [file]));

        Assert.Contains("A copy that does not have the hash of its name is never read", error.Message);
        Assert.Contains("screener.measures.json", error.Message);
    }

    [Fact]
    public async Task A_results_file_that_does_not_fit_the_shape_is_named_with_the_reason_and_gives_no_value()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var broken = Kept(evidence, A, "broken.measures.json", Results.Replace("\"producedBy\":\"The test run of November\",", ""));
        var good = Kept(evidence, B, "good.measures.json", Results);

        var measures = await Evaluate(evidence, [broken, good]);

        Assert.Equal(
            "It has no producedBy: what produced the numbers, in one line of at most 200 characters.",
            measures.files.Single(file => file.name == "broken.measures.json").notRead);
        // The file beside it is read all the same.
        Assert.Equal("met", measures.outcomes.Single(outcome => outcome.measureId == "test-set-accuracy").result);
        Assert.Equal("good.measures.json", measures.outcomes.Single(outcome => outcome.measureId == "test-set-accuracy").fileName);
    }

    [Fact]
    public async Task A_results_file_dated_after_the_assessment_is_not_read()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var future = Kept(evidence, A, "future.measures.json", Results.Replace("2026-11-10", "2026-11-13"));

        var measures = await Evaluate(evidence, [future]);

        Assert.Equal(
            "It says it was measured on 2026-11-13, a day that had not come when the system was assessed on 2026-11-11.",
            Assert.Single(measures.files).notRead);
        Assert.All(measures.outcomes, outcome => Assert.Equal(FindingResults.UnableToDetermine, outcome.result));
    }

    [Fact]
    public async Task The_day_of_the_assessment_is_the_day_the_run_was_made_and_not_the_day_it_is_read()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "old.measures.json", Results.Replace("2026-11-10", "2026-02-01"));
        // The gap may be 90 days old. A run made on 1 May holds a result of 1 February as fresh
        // enough (89 days), whenever the run is worked on. A run made on 11 November does not.
        var spring = Run() with { createdAt = new DateTimeOffset(2026, 5, 1, 23, 59, 0, TimeSpan.Zero) };

        var then = await Evaluate(evidence, [file], run: spring);
        var now = await Evaluate(evidence, [file]);

        Assert.Equal("not met", then.outcomes.Single(outcome => outcome.measureId == "outcome-gap").result);
        Assert.Equal("unable to determine", now.outcomes.Single(outcome => outcome.measureId == "outcome-gap").result);
        Assert.Contains("283 days before this assessment", now.outcomes.Single(outcome => outcome.measureId == "outcome-gap").why);
    }

    [Fact]
    public async Task A_measure_the_file_reports_that_nobody_defined_is_named_and_held_against_nothing()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "more.measures.json",
            """{"measuredOn":"2026-11-10","producedBy":"p","results":[{"measure":"made-up","value":1},{"measure":"test-set-accuracy","value":95},{"measure":"another","value":2}]}""");

        var measures = await Evaluate(evidence, [file]);

        Assert.Equal(["made-up", "another"], Assert.Single(measures.files).unknown!.ToArray());
        Assert.Equal(3, measures.outcomes.Count);
    }

    [Fact]
    public async Task The_same_content_attached_two_times_is_one_set_of_results_and_two_files_on_the_record()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var first = Kept(evidence, A, "a.measures.json", Results);
        var second = Kept(evidence, B, "b.measures.json", Results, Attached.AddHours(1));

        var measures = await Evaluate(evidence, [first, second]);

        Assert.Equal(["a.measures.json", "b.measures.json"], measures.files.Select(file => file.name).ToArray());
        Assert.Equal("a.measures.json", measures.outcomes.Single(outcome => outcome.measureId == "test-set-accuracy").fileName);
    }

    [Fact]
    public async Task The_newest_results_file_counts_and_the_record_says_which_file_and_who_attached_it()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var older = Kept(evidence, A, "october.measures.json", Results.Replace("2026-11-10", "2026-10-10"));
        var newer = Kept(evidence, B, "november.measures.json", Results.Replace("92.5", "80"));

        var measures = await Evaluate(evidence, [older, newer]);

        var accuracy = measures.outcomes.Single(outcome => outcome.measureId == "test-set-accuracy");
        Assert.Equal(("not met", 80m, "november.measures.json", newer.sha256, Owner), (accuracy.result, accuracy.value, accuracy.fileName, accuracy.fileSha256, accuracy.providedBy));
    }

    [Fact]
    public async Task Of_two_results_files_of_the_same_day_the_one_attached_last_counts()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var first = Kept(evidence, A, "z-first.measures.json", Results.Replace("92.5", "80"), Attached);
        var last = Kept(evidence, B, "a-last.measures.json", Results, Attached.AddHours(2));

        foreach (var files in new[] { new[] { first, last }, new[] { last, first } })
        {
            var accuracy = (await Evaluate(evidence, files)).outcomes.Single(outcome => outcome.measureId == "test-set-accuracy");
            Assert.Equal(("met", 92.5m, "a-last.measures.json"), (accuracy.result, accuracy.value, accuracy.fileName));
        }
    }

    [Fact]
    public async Task A_measure_for_named_risk_tiers_is_held_by_the_risk_tier_of_the_card()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);
        // The card is of Level II.
        var catalog = new MeasureCatalog([Accuracy with { RiskTiers = ["Level II"] }, Gap with { RiskTiers = ["Level I"] }]);

        var measures = await Evaluate(evidence, [file], catalog);

        Assert.Equal(
            [("outcome-gap", "not applicable"), ("test-set-accuracy", "met")],
            measures.outcomes.Select(outcome => (outcome.measureId, outcome.result)).ToArray());
    }

    [Fact]
    public async Task A_measure_that_supports_a_requirement_is_held_where_the_run_judged_it()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);
        var catalog = new MeasureCatalog([Accuracy with { Supports = "directive/6-3-1" }, Gap with { Supports = "ai-strategy/people" }]);

        var measures = await Evaluate(evidence, [file], catalog, judged: ["ai-strategy/people"]);

        Assert.Equal(
            [("outcome-gap", "not met"), ("test-set-accuracy", "not applicable")],
            measures.outcomes.Select(outcome => (outcome.measureId, outcome.result)).ToArray());
        Assert.Equal("directive/6-3-1", measures.outcomes[1].supports);
    }

    [Fact]
    public async Task The_files_of_measures_that_are_not_a_measure_are_named_on_every_record()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var catalog = new MeasureCatalog([Accuracy], ["broken.json: it is not valid JSON."]);

        var measures = await Evaluate(evidence, [], catalog);

        Assert.Equal(["broken.json: it is not valid JSON."], measures.unreadable!.ToArray());
    }

    [Fact]
    public async Task With_no_measure_defined_the_record_says_so_and_still_names_the_results_files()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);

        var measures = await Evaluate(evidence, [file], MeasureCatalog.None);

        Assert.Equal(MeasureCatalog.None.Id, measures.catalogId);
        Assert.Empty(measures.outcomes);
        Assert.Equal(["test-set-accuracy", "outcome-gap"], Assert.Single(measures.files).unknown!.ToArray());
    }

    // ---- The baseline (essential outcome 6A) ----

    private static readonly RequestedByDoc Reviewer = new("id-reviewer", "R. Reviewer");

    /// <summary>An earlier run of the same card that holds a value for the accuracy measure.</summary>
    private static RunRecord Earlier(
        FakeRunStore runs, string id, decimal? accuracy, DateTimeOffset? approvedAt, RunState state = RunState.Approved,
        EvaluationDoc? evaluation = null, string result = "met", long workItemId = 5)
    {
        var outcome = new MeasureOutcomeDoc(
            "f-" + id, "test-set-accuracy", Accuracy.Fingerprint(), Accuracy.Title, "model", "accuracy", "percent", 90m, null, 180, null, null,
            accuracy is null ? "unable to determine" : result, "why", accuracy, 1200, accuracy is null ? null : "2026-10-01", "p", "old.measures.json", new string('a', 64), Owner, Attached);
        var record = new RunRecord(
            id, workItemId, 1, 1, "assessment-v1", state.ToString(), "evt-" + id, null, Made.AddDays(-30), Made.AddDays(-30),
            evaluation: evaluation,
            decision: approvedAt is { } at ? new DecisionDoc(DecisionDoc.Approved, Reviewer, at, "evt-approve-" + id, 3, new string('c', 64), "aad", true) : null,
            measures: new MeasuresDoc(Catalog.Id, [outcome], [], null));
        runs.Records[id] = record;
        return record;
    }

    private static async Task<MeasureOutcomeDoc> AccuracyNow(FakeRunStore runs, string value = "92.5", decimal? maxChange = 2m)
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results.Replace("92.5", value));
        var catalog = new MeasureCatalog([Accuracy with { MaxChange = maxChange }]);
        var measures = await new MeasureDesk(evidence, catalog, runs).EvaluateAsync(
            Run(), Registered, [file], new HashSet<string>(), CancellationToken.None);
        return Assert.Single(measures.outcomes);
    }

    [Fact]
    public async Task The_baseline_of_a_measure_is_its_value_in_the_newest_assessment_of_the_card_that_a_person_approved()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-old", 96m, Made.AddDays(-20));
        Earlier(runs, "run-newest-approved", 94m, Made.AddDays(-10));
        Earlier(runs, "run-waiting", 80m, null, RunState.DraftPendingApproval);
        Earlier(runs, "run-superseded", 81m, null, RunState.Superseded);
        Earlier(runs, "run-rejected", 82m, null, RunState.Rejected);
        Earlier(runs, "run-evaluation", 83m, Made.AddDays(-1), evaluation: new EvaluationDoc("batch"));
        Earlier(runs, "run-of-another-card", 84m, Made.AddDays(-1), workItemId: 6);

        var outcome = await AccuracyNow(runs);

        Assert.Equal(("met", 94m, "run-newest-approved", -1.5m), (outcome.result, outcome.baseline, outcome.baselineRunId, outcome.change));
        Assert.EndsWith("The last approved assessment had 94 percent (run run-newest-approved): the value moved by 1.5.", outcome.why);
    }

    [Fact]
    public async Task Only_a_run_that_is_approved_and_holds_the_approval_of_a_person_sets_the_baseline()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-approved", 93m, Made.AddDays(-20));
        // A record that holds an approval and is no longer in the state Approved.
        Earlier(runs, "run-replaced-after-its-approval", 70m, Made.AddDays(-5), RunState.Superseded);
        // A record in the state Approved that holds no decision: a build from before approvals were recorded.
        Earlier(runs, "run-approved-without-a-decision", 71m, null);

        var outcome = await AccuracyNow(runs);

        Assert.Equal((93m, "run-approved"), (outcome.baseline, outcome.baselineRunId));
    }

    [Fact]
    public async Task A_value_that_moved_too_far_from_the_baseline_is_not_met_and_the_outcome_says_from_which_run()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-approved", 96m, Made.AddDays(-10));

        var outcome = await AccuracyNow(runs);

        Assert.Equal(("not met", 96m, "run-approved", -3.5m), (outcome.result, outcome.baseline, outcome.baselineRunId, outcome.change));
        Assert.Contains("the value moved by 3.5, and the measure allows a move of 2.", outcome.why);
    }

    [Fact]
    public async Task The_first_assessment_of_a_card_has_no_baseline()
    {
        var outcome = await AccuracyNow(new FakeRunStore());

        Assert.Equal(("met", null, null, null), (outcome.result, outcome.baseline, outcome.baselineRunId, outcome.change));
    }

    [Fact]
    public async Task An_approved_assessment_without_a_value_that_counted_leaves_the_baseline_to_the_one_before_it()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-with-a-value", 93m, Made.AddDays(-20));
        Earlier(runs, "run-without-a-result", null, Made.AddDays(-10));

        var outcome = await AccuracyNow(runs);

        Assert.Equal((93m, "run-with-a-value"), (outcome.baseline, outcome.baselineRunId));
    }

    [Fact]
    public async Task A_value_that_did_not_count_because_it_was_too_old_is_no_baseline()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-with-a-value-that-counted", 93m, Made.AddDays(-20));
        // The newer approved assessment found a value and did not count it: it was too old.
        Earlier(runs, "run-with-an-old-value", 99m, Made.AddDays(-10), result: "unable to determine");

        var outcome = await AccuracyNow(runs);

        Assert.Equal((93m, "run-with-a-value-that-counted"), (outcome.baseline, outcome.baselineRunId));
    }

    [Fact]
    public async Task A_value_a_person_approved_is_the_baseline_also_when_it_missed_its_threshold()
    {
        var runs = new FakeRunStore();
        Earlier(runs, "run-approved-with-a-miss", 88m, Made.AddDays(-10), result: "not met");

        var outcome = await AccuracyNow(runs, value: "89");

        Assert.Equal(("not met", 88m, "run-approved-with-a-miss", 1m), (outcome.result, outcome.baseline, outcome.baselineRunId, outcome.change));
    }

    [Fact]
    public async Task The_run_itself_is_never_its_own_baseline()
    {
        var runs = new FakeRunStore();
        var run = Run();
        Earlier(runs, run.id, 99m, Made.AddDays(-1));

        var outcome = await AccuracyNow(runs);

        Assert.Null(outcome.baseline);
    }

    [Fact]
    public async Task The_baseline_is_looked_for_in_the_newest_approved_assessments_and_no_further_back()
    {
        var runs = new FakeRunStore();
        // Ten approved assessments without a value, and an eleventh, older one with a value.
        for (var number = 1; number <= MeasureDesk.BaselineRunsAtMost; number++)
        {
            Earlier(runs, $"run-empty-{number:00}", null, Made.AddDays(-number));
        }

        Earlier(runs, "run-too-far-back", 97m, Made.AddDays(-40));

        var outcome = await AccuracyNow(runs);

        Assert.Null(outcome.baseline);
        Assert.Equal(MeasureDesk.BaselineRunsAtMost, runs.Gets.Count);
    }

    [Fact]
    public async Task Without_a_run_store_the_desk_holds_no_baseline()
    {
        var evidence = new FakeEvidenceStore { At = At };
        var file = Kept(evidence, A, "screener.measures.json", Results);

        var measures = await new MeasureDesk(evidence, new MeasureCatalog([Accuracy with { MaxChange = 2m }])).EvaluateAsync(
            Run(), Registered, [file], new HashSet<string>(), CancellationToken.None);

        Assert.Null(Assert.Single(measures.outcomes).baseline);
    }

    // ---- The spoke ----

    private static readonly HubOptions Options = new("assessment-v1", "0", "gatehouse-judge", "snap-test");

    private static readonly IReadOnlyList<RequirementChunk> Chunks =
    [
        new("ai-strategy/people/v3", "AI Strategy", "Approach > People", 3,
            "People remain accountable for decisions.", "https://standards.invalid/ai#people"),
    ];

    private static AssessmentSpoke Spoke(
        FakeRunStore runs, FakeWorkItemGate gate, FakeEvidenceStore evidence, FakeTraceabilityStore timeline, MeasureCatalog? catalog) =>
        new(
            runs, gate, new FakeJudge(_ => FakeJudge.Answer("met", "\"A staff member makes every refusal decision.\"", "high", "A person decides.")),
            evidence, new FakePromptShield(),
            _ => Task.FromResult<IAssessmentStore>(new FakeAssessmentStore(Chunks)),
            AssessmentPrompt.Parse(File.ReadAllText(Path.Combine(RepoFiles.Root, "prompts", "assessment-v1.md"))),
            Options, new HubAudit(timeline), NullLogger<AssessmentSpoke>.Instance, measureCatalog: catalog);

    private static (FakeWorkItemGate Gate, FakeEvidenceStore Evidence) Card(params (string Id, string Name, string Content)[] files)
    {
        var gate = new FakeWorkItemGate(Registered);
        gate.Attachments[1] = [.. files.Select(file => new CardAttachment(file.Id, file.Name, null, "", Owner, "aad", Attached, 1))];
        foreach (var file in files)
        {
            gate.Files[file.Id] = Bytes(file.Content);
        }

        return (gate, new FakeEvidenceStore { At = At });
    }

    private static RunRecord NewRun(FakeRunStore runs, EvaluationDoc? evaluation = null)
    {
        var record = Run(evaluation);
        runs.Records[record.id] = record;
        return record;
    }

    [Fact]
    public async Task An_assessment_holds_the_measures_against_the_results_file_of_the_card_and_writes_them_everywhere()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline, Catalog).AssessAsync(run, CancellationToken.None);

        // On the record.
        var measures = runs.Records[run.id].measures!;
        Assert.Equal(
            [("input-data-age", "unable to determine"), ("outcome-gap", "not met"), ("test-set-accuracy", "met")],
            measures.outcomes.Select(outcome => (outcome.measureId, outcome.result)).ToArray());
        Assert.Equal("O. Owner", measures.outcomes[2].providedBy!.name);

        // In the evidence file, which the approval hash covers.
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        var inFile = file.RootElement.GetProperty("measures");
        Assert.Equal(Catalog.Id, inFile.GetProperty("catalogId").GetString());
        Assert.Equal("not met", inFile.GetProperty("outcomes")[1].GetProperty("result").GetString());
        Assert.Equal(7m, inFile.GetProperty("outcomes")[1].GetProperty("value").GetDecimal());

        // On the timeline, once, with counts and no value.
        var entry = Assert.Single(timeline.Actions(HubActions.MeasuresEvaluated));
        Assert.Equal(
            $"3 measure(s) of the organization (catalog {Catalog.Id}) were held against the results on work item 5, in code and without a model. " +
            "3 are for this system: 1 met, 1 not met, 1 could not be determined. 1 results file(s) were read.",
            entry.reason);
        Assert.Equal(
            (Catalog.Id, "3", "1", "1", "1", "0", "1", "1"),
            (entry.facts!["measuresCatalog"], entry.facts["measures"], entry.facts["met"], entry.facts["notMet"],
             entry.facts["unableToDetermine"], entry.facts["notApplicable"], entry.facts["resultsFiles"], entry.facts["resultsFilesRead"]));
        Assert.DoesNotContain("92.5", JsonSerializer.Serialize(entry));

        // On the card.
        var comment = Assert.Single(gate.Comments);
        Assert.Contains($"Measures of the organization ({Catalog.Id}): 3 of 3 are for this system: 1 met, 1 not met, 1 could not be determined.", comment);
        Assert.Contains("<li>Not met: Gap in outcomes between two groups (output, fairness). 7 points, measured on 2026-11-10. The measure asks for at most 5 points. From screener.measures.json, attached by O. Owner.</li>", comment);

        // As work items: the measure that was missed and the one without a result, after the
        // findings of the judge. The met one has none.
        var items = runs.Records[run.id].findingItems!;
        Assert.Equal(
            [measures.outcomes[0].findingId, measures.outcomes[1].findingId],
            items.items.Select(item => item.findingId).ToArray());
        var made = gate.Findings.Single(finding => finding.Draft.FindingId == measures.outcomes[1].findingId).Draft;
        Assert.Equal(
            ("Not met: Gap in outcomes between two groups", run.id, "measure:outcome-gap", "Measures of the organization", "not met", "high"),
            (made.Title, made.RunId, made.RequirementId, made.Instrument, made.Result, made.Confidence));
    }

    [Fact]
    public async Task A_measure_that_supports_a_requirement_is_for_the_system_when_the_run_judged_that_requirement_whatever_its_version()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results));
        var runs = new FakeRunStore();
        var run = NewRun(runs);
        var catalog = new MeasureCatalog(
        [
            Accuracy with { Supports = "ai-strategy/people" },
            Gap with { Supports = "directive-on-automated-decision-making/6-3-2" },
            Freshness with { Supports = "ai-strategy/no-such-clause" },
        ]);

        await Spoke(runs, gate, evidence, new FakeTraceabilityStore(), catalog).AssessAsync(run, CancellationToken.None);

        Assert.Equal(
            [("input-data-age", "unable to determine"), ("outcome-gap", "not applicable"), ("test-set-accuracy", "met")],
            runs.Records[run.id].measures!.outcomes.Select(outcome => (outcome.measureId, outcome.result)).ToArray());
        Assert.Contains("Check the measure against the standards in force.", runs.Records[run.id].measures!.outcomes[0].why);
        // A measure that is not for this system is on the record and is no work item.
        Assert.DoesNotContain(gate.Findings, finding => finding.Draft.RequirementId == "measure:outcome-gap");
    }

    [Fact]
    public async Task The_second_assessment_of_a_card_holds_its_measures_against_the_values_of_the_approved_one_before()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results));
        var runs = new FakeRunStore();
        var run = NewRun(runs);
        Earlier(runs, "run-approved-before", 96m, Made.AddDays(-10));
        var catalog = new MeasureCatalog([Accuracy with { MaxChange = 2m }]);

        await Spoke(runs, gate, evidence, new FakeTraceabilityStore(), catalog).AssessAsync(run, CancellationToken.None);

        var outcome = Assert.Single(runs.Records[run.id].measures!.outcomes);
        Assert.Equal(("not met", 96m, "run-approved-before", -3.5m), (outcome.result, outcome.baseline, outcome.baselineRunId, outcome.change));
        // The card and the work item say it in words.
        Assert.Contains("The last approved assessment had 96 percent (run run-approved-before): the value moved by 3.5, and the measure allows a move of 2.", Assert.Single(gate.Comments));
        Assert.Contains("the value moved by 3.5", gate.Findings.Single(finding => finding.Draft.RequirementId == "measure:test-set-accuracy").Draft.DescriptionHtml);
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        Assert.Equal(96m, file.RootElement.GetProperty("measures").GetProperty("outcomes")[0].GetProperty("baseline").GetDecimal());
    }

    [Fact]
    public async Task The_timeline_counts_the_measures_that_are_for_the_system_and_the_results_files_that_were_read()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results), (B, "broken.measures.json", "{"));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        var catalog = new MeasureCatalog([Accuracy, Gap with { Systems = [9] }]);

        await Spoke(runs, gate, evidence, timeline, catalog).AssessAsync(run, CancellationToken.None);

        var entry = Assert.Single(timeline.Actions(HubActions.MeasuresEvaluated));
        Assert.Equal(
            $"2 measure(s) of the organization (catalog {catalog.Id}) were held against the results on work item 5, in code and without a model. " +
            "1 are for this system: 1 met, 0 not met, 0 could not be determined. 1 results file(s) were read, and 1 could not be read: the run record says why.",
            entry.reason);
        Assert.Equal(("2", "1", "1", "2", "1"), (entry.facts!["measures"], entry.facts["met"], entry.facts["notApplicable"], entry.facts["resultsFiles"], entry.facts["resultsFilesRead"]));
        Assert.Contains("The results file broken.measures.json was not read. It is not valid JSON, or it is nested deeper than a results file is.", Assert.Single(gate.Comments));
    }

    [Fact]
    public async Task An_assessment_without_a_catalog_says_that_no_measure_is_defined()
    {
        var (gate, evidence) = Card();
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);

        await Spoke(runs, gate, evidence, timeline, catalog: null).AssessAsync(run, CancellationToken.None);

        Assert.Equal((MeasureCatalog.None.Id, 0, 0), (runs.Records[run.id].measures!.catalogId, runs.Records[run.id].measures!.outcomes.Count, runs.Records[run.id].measures!.files.Count));
        Assert.Equal(
            $"The organization has defined no measure (catalog {MeasureCatalog.None.Id}), so none was held against work item 5.",
            Assert.Single(timeline.Actions(HubActions.MeasuresEvaluated)).reason);
        Assert.Contains("The organization has defined no measure, so none was held against this system.", Assert.Single(gate.Comments));
    }

    [Fact]
    public async Task An_evaluation_run_holds_no_measure_and_reads_no_file()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs, new EvaluationDoc("batch-1/5/1"));

        await Spoke(runs, gate, evidence, timeline, Catalog).AssessAsync(run, CancellationToken.None);

        Assert.Null(runs.Records[run.id].measures);
        Assert.Empty(evidence.BytesReads);
        Assert.Empty(timeline.Actions(HubActions.MeasuresEvaluated));
        using var file = JsonDocument.Parse(Assert.Single(evidence.Saved).Value);
        Assert.Equal(JsonValueKind.Null, file.RootElement.GetProperty("measures").ValueKind);
    }

    [Fact]
    public async Task A_run_that_is_resumed_gives_the_same_measures_and_says_it_once_on_the_timeline()
    {
        var (gate, evidence) = Card((A, "screener.measures.json", Results));
        var runs = new FakeRunStore();
        var timeline = new FakeTraceabilityStore();
        var run = NewRun(runs);
        var spoke = Spoke(runs, gate, evidence, timeline, Catalog);
        await spoke.AssessAsync(run, CancellationToken.None);
        var first = JsonSerializer.Serialize(runs.Records[run.id].measures);

        // A crash after the card moved and before the run did.
        runs.Records[run.id] = runs.Records[run.id] with { state = RunState.Drafting.ToString() };
        await spoke.AssessAsync(runs.Records[run.id], CancellationToken.None);

        Assert.Equal(first, JsonSerializer.Serialize(runs.Records[run.id].measures));
        Assert.Single(timeline.Actions(HubActions.MeasuresEvaluated));
        // Each measure that needs a person is one work item, not two.
        Assert.Equal(2, gate.Findings.Count(finding => finding.Draft.Instrument == MeasureOutcomeDoc.Instrument));
    }

    // ---- The work item of a measure ----

    private static MeasureOutcomeDoc Missed(string title = "Gap in outcomes between two groups") => new(
        "finding-gap", "outcome-gap", new string('1', 64), title, "output", "fairness", "points", null, 5m, 90, null,
        "directive-on-automated-decision-making/6-3-2", "not met", "7 points, measured on 2026-11-10. The measure asks for at most 5 points.",
        7m, null, "2026-11-10", "The test run of <November>", "screener <1>.measures.json", new string('f', 64), new RequestedByDoc("id", "O. <b>Owner</b>"), Attached);

    [Fact]
    public void A_measure_that_was_missed_is_a_work_item_with_the_numbers_the_file_and_who_attached_it()
    {
        var run = Run();

        var draft = FindingDesk.DraftOfMeasure(run, Missed(), At + "assessments/run.json", new CardPlacement("owner@invalid", "Gatehouse\\Library"));

        Assert.Equal("Not met: Gap in outcomes between two groups", draft.Title);
        Assert.Equal(
            (run.id, "finding-gap", "measure:outcome-gap", "Measures of the organization", "not met", "high", "owner@invalid", "Gatehouse\\Library"),
            (draft.RunId, draft.FindingId, draft.RequirementId, draft.Instrument, draft.Result, draft.Confidence, draft.AssignTo, draft.AreaPath));
        var lines = draft.DescriptionHtml.Split("<br>");
        Assert.Equal(
            "<b>Not met</b>. Measure of the organization: Gap in outcomes between two groups (output, fairness). " +
            "It supports the requirement directive-on-automated-decision-making/6-3-2.", lines[0]);
        Assert.Equal("7 points, measured on 2026-11-10. The measure asks for at most 5 points.", lines[1]);
        Assert.Equal(
            "From the results file screener &lt;1&gt;.measures.json, attached by O. &lt;b&gt;Owner&lt;/b&gt; on 11 November 2026 14:05 UTC; " +
            $"SHA-256 {new string('f', 64)}. The file says what produced the numbers: The test run of &lt;November&gt;.", lines[2]);
        Assert.Equal(
            "Gatehouse worked this out in code from the numbers of the file. No AI took part. The threshold is the organization's: measures/outcome-gap.json.",
            lines[3]);
        Assert.Equal($"From the assessment of work item 5, run {run.id}. The findings in full: {At}assessments/run.json.", lines[4]);
        Assert.StartsWith("The result above is the assessment's. If you decide it is another one, for example because an exception is accepted,", lines[5]);
        Assert.EndsWith("The reason is never sent to the AI.", lines[5]);
        Assert.Equal(6, lines.Length);
        Assert.DoesNotContain("<b>Owner</b>", draft.DescriptionHtml);
    }

    [Fact]
    public void A_measure_whose_file_came_through_the_results_door_says_that_a_system_sent_it()
    {
        // The hub attaches a file only when it came through the results door (12 Nov 2026). Its own
        // identity is then who attached it, and the work item must not name it as a person would be named.
        foreach (var hub in new[] { HubAudit.Actor, HubAudit.Actor.ToUpperInvariant() })
        {
            var sent = Missed() with { fileName = "door-2026-11-10-0123456789ab.measures.json", providedBy = new RequestedByDoc("id-hub", hub) };

            var line = FindingDesk.DraftOfMeasure(Run(), sent, At + "assessments/run.json", placement: null).DescriptionHtml.Split("<br>")[2];

            Assert.Equal(
                "From the results file door-2026-11-10-0123456789ab.measures.json, sent through the results door by a system on 11 November 2026 14:05 UTC; " +
                $"SHA-256 {new string('f', 64)}. The file says what produced the numbers: The test run of &lt;November&gt;.", line);
            Assert.DoesNotContain("attached by", line);
        }
    }

    [Fact]
    public void Every_text_of_a_measure_is_written_on_its_work_item_as_text()
    {
        // A title is the organization's and a reason holds the unit it wrote: neither writes markup on the board.
        var odd = Missed("Gap <b>in</b> outcomes") with { why = "7 <i>points</i>, measured on 2026-11-10.", kind = "out<put", criterion = "fair<ness", supports = "d/<c>" };

        var html = FindingDesk.DraftOfMeasure(Run(), odd, At + "assessments/run.json", placement: null).DescriptionHtml;

        Assert.Contains("Measure of the organization: Gap &lt;b&gt;in&lt;/b&gt; outcomes (out&lt;put, fair&lt;ness). It supports the requirement d/&lt;c&gt;.", html);
        Assert.Contains("<br>7 &lt;i&gt;points&lt;/i&gt;, measured on 2026-11-10.<br>", html);
        Assert.DoesNotContain("<i>", html);
        Assert.DoesNotContain("<b>in</b>", html);
    }

    [Fact]
    public void A_measure_without_a_result_says_what_a_results_file_is()
    {
        var none = Missed() with
        {
            result = "unable to determine", why = "No results file on the card gives a value for this measure.", supports = null,
            value = null, measuredOn = null, producedBy = null, fileName = null, fileSha256 = null, providedBy = null, providedAt = null,
        };

        var draft = FindingDesk.DraftOfMeasure(Run(), none, At + "assessments/run.json", placement: null);

        Assert.Equal("Unable to determine: Gap in outcomes between two groups", draft.Title);
        var lines = draft.DescriptionHtml.Split("<br>");
        Assert.Equal("<b>Unable to determine</b>. Measure of the organization: Gap in outcomes between two groups (output, fairness).", lines[0]);
        Assert.Equal(
            "No results file gave the value. A results file is a file whose name ends with .measures.json, attached to the card of the system.", lines[2]);
        Assert.Equal((null, null), (draft.AssignTo, draft.AreaPath));
    }

    [Theory]
    [InlineData("met", false)]
    [InlineData("not met", true)]
    [InlineData("unable to determine", true)]
    [InlineData("not applicable", false)]
    public void A_measure_needs_a_person_when_it_is_missed_or_has_no_result(string result, bool needs)
    {
        Assert.Equal(needs, FindingDesk.NeedsAPerson(Missed() with { result = result }));
    }

    // ---- The card comment ----

    [Fact]
    public void The_comment_counts_the_measures_and_lists_the_ones_for_this_system_with_the_missed_ones_first()
    {
        var met = Missed("Accuracy <on> the test set") with { measureId = "test-set-accuracy", result = "met", why = "92.5 percent." };
        var none = Missed("Age of the newest input data") with { measureId = "input-data-age", result = "unable to determine", why = "No results file on the card gives a value for this measure.", fileName = null, providedBy = null };
        var other = Missed("Not for this one") with { measureId = "zz-other", result = "not applicable", why = "This measure is for the systems 9." };

        var text = AssessmentSummary.Measures(new MeasuresDoc("measures-0123456789abcdef", [none, Missed(), met, other], [], null));

        Assert.StartsWith(
            "Measures of the organization (measures-0123456789abcdef): 3 of 4 are for this system: 1 met, 1 not met, 1 could not be determined. " +
            "Gatehouse held each one against the results files on this card, in code: no AI took part.<ul>", text);
        var items = text.Split("<li>").Skip(1).Select(item => item[..item.IndexOf("</li>", StringComparison.Ordinal)]).ToArray();
        Assert.Equal(
            ["Not met: Gap in outcomes between two groups (output, fairness). 7 points, measured on 2026-11-10. The measure asks for at most 5 points. From screener &lt;1&gt;.measures.json, attached by O. &lt;b&gt;Owner&lt;/b&gt;.",
             "Unable to determine: Age of the newest input data (output, fairness). No results file on the card gives a value for this measure.",
             "Met: Accuracy &lt;on&gt; the test set (output, fairness). 92.5 percent. From screener &lt;1&gt;.measures.json, attached by O. &lt;b&gt;Owner&lt;/b&gt;."],
            items);
        Assert.DoesNotContain("Not for this one", text);
        Assert.DoesNotContain("<b>Owner</b>", text);
        Assert.EndsWith("</ul>", text);
    }

    [Fact]
    public void The_comment_says_what_was_wrong_with_a_results_file_and_names_a_measure_nobody_defined()
    {
        var files = new[]
        {
            new ResultsFileDoc(A, "broken <x>.measures.json", new string('a', 64), null, null, null, null, "It is not <valid> JSON."),
            new ResultsFileDoc(B, "more.measures.json", new string('b', 64), "2026-11-10", "p", [new MeasuredValueDoc("made-up", 1m, null)], ["made-up", "an<other"], null),
        };

        var text = AssessmentSummary.Measures(new MeasuresDoc("measures-0123456789abcdef", [Missed()], files, ["Bad <Name>.json: it is not valid JSON."]));

        var lines = text.Split("<br>");
        Assert.Equal("The results file broken &lt;x&gt;.measures.json was not read. It is not &lt;valid&gt; JSON.", lines[1]);
        Assert.Equal(
            "The results file more.measures.json reports 2 measure(s) the organization has not defined: made-up, an&lt;other. They were not held against anything.", lines[2]);
        Assert.Equal("1 file(s) under measures/ are not a measure and were left out: Bad &lt;Name&gt;.json: it is not valid JSON.", lines[3]);
        Assert.Equal(4, lines.Length);
    }

    [Fact]
    public void A_long_list_of_measures_is_cut_and_the_comment_says_how_many_are_left_to_the_record()
    {
        var many = Enumerable.Range(0, AssessmentSummary.MeasureLines + 2)
            .Select(number => Missed() with { measureId = $"measure-{number:00}", findingId = $"f{number}" }).ToArray();

        var text = AssessmentSummary.Measures(new MeasuresDoc("measures-0123456789abcdef", many, [], null));

        Assert.Equal(AssessmentSummary.MeasureLines, text.Split("<li>").Length - 1);
        Assert.EndsWith("</ul>The run record holds the other 2.", text);
    }

    [Fact]
    public void When_no_measure_is_for_this_system_the_comment_has_no_list()
    {
        var other = Missed() with { result = "not applicable" };

        var text = AssessmentSummary.Measures(new MeasuresDoc("measures-0123456789abcdef", [other], [], null));

        Assert.Equal(
            "Measures of the organization (measures-0123456789abcdef): 0 of 1 are for this system: 0 met, 0 not met, 0 could not be determined. " +
            "Gatehouse held each one against the results files on this card, in code: no AI took part.", text);
    }

    // ---- The files of the repository ----

    [Fact]
    public void Every_file_of_measures_in_the_repository_is_a_measure()
    {
        var catalog = MeasureCatalog.Load(Path.Combine(RepoFiles.Root, "measures"));

        Assert.Empty(catalog.Unreadable);
        Assert.NotEmpty(catalog.Measures);
        // Each kind has a measure, so the three parts of essential outcome 6 each have one to show.
        Assert.Equal(MeasureKinds.All.Order().ToArray(), catalog.Measures.Select(measure => measure.Kind).Distinct().Order().ToArray());
    }

    [Fact]
    public void The_measures_ship_in_the_image_of_the_hub_and_a_change_of_them_deploys()
    {
        var project = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Gatehouse.Hub.csproj"));
        var dockerfile = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Dockerfile"));
        var deploy = File.ReadAllText(Path.Combine(RepoFiles.Root, ".github", "workflows", "deploy.yml"));
        var program = File.ReadAllText(Path.Combine(RepoFiles.Root, "src", "Gatehouse.Hub", "Program.cs"));

        Assert.Contains("<Content Include=\"../../measures/*.json\" Link=\"measures/%(Filename)%(Extension)\" CopyToOutputDirectory=\"PreserveNewest\" />", project);
        Assert.Contains("COPY measures/ measures/", dockerfile);
        Assert.Contains("- 'measures/**'", deploy);
        Assert.Contains("MeasureCatalog.Load(Path.Combine(AppContext.BaseDirectory, \"measures\"))", program);
        Assert.Contains("builder.Services.AddSingleton(measureCatalog);", program);
    }
}

/// <summary>
/// A reviewer accepts a measure that was missed, as an exception with a reason (essential
/// outcomes 4D, 5 and 6). It is the override of a finding: the approval covers the measure with
/// the reviewer's result, the record names who gave it, and the reason stays on the work item.
/// </summary>
public class MeasureExceptionTests
{
    private const long Card = 5;
    private const string Awaiting = "Awaiting approval";
    private const string Evidence = "https://gatehouseevidence.blob.core.windows.net/evidence/assessments/run-a-0123456789ab.json";
    private const string Snapshot = "snap-9f210ede3e89db07";
    private const string Reason = "The gap is in a group of four patrons. Accepted until the next quarter.";

    private static readonly RequestedByDoc Approver = new("id-reviewer", "R. Reviewer");
    private static readonly RequestedByDoc Specialist = new("id-specialist", "S. Specialist");
    private static readonly DateTimeOffset MovedOn = new(2026, 11, 10, 14, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ReviewedOn = new(2026, 11, 10, 13, 5, 0, TimeSpan.Zero);

    private static readonly Registration Registered = new(
        "Tamarack Card Eligibility Screener", "Q. Operator", "Scores library card applications.", "Level II",
        "Directive on Automated Decision-Making", "A staff member makes every refusal decision.", WorkItemType: "AISystem");

    private static readonly MeasureOutcomeDoc Gap = new(
        "finding-gap", "outcome-gap", new string('1', 64), "Gap in outcomes between two groups", "output", "fairness", "points", null, 5m, 90, null, null,
        "not met", "7 points, measured on 2026-11-10. The measure asks for at most 5 points.",
        7m, null, "2026-11-10", "The test run of November", "screener.measures.json", new string('f', 64), new RequestedByDoc("id-owner", "O. Owner"), ReviewedOn);

    private readonly FakeRunStore _runs = new();
    private readonly FakeTraceabilityStore _timeline = new();
    private readonly FakeWorkItemGate _gate = new(Registered);
    private readonly HubProcessor _processor;

    public MeasureExceptionTests()
    {
        _processor = new HubProcessor(
            _runs, new HubOptions("assessment-v9", "0", "gatehouse-judge", Snapshot), new FakeAssessmentSpoke(), new HubAudit(_timeline), _gate,
            _ => Task.FromResult<IAssessmentStore>(new FakeSnapshots()));
    }

    /// <summary>A run that waits for a person, with no finding of the judge that needs one and
    /// one measure that was missed, as Finding work item 500.</summary>
    private RunRecord Waiting()
    {
        var run = new RunRecord(
            "run-a", Card, 21, 1, "assessment-v9", RunState.DraftPendingApproval.ToString(), "evt-assess",
            new RequestedByDoc("id-owner", "O. Owner"), DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddMinutes(-4),
            model: "gatehouse-judge", snapshotId: Snapshot, evidenceBlob: Evidence, findings: [],
            measures: new MeasuresDoc("measures-0123456789abcdef", [Gap], [], null));
        var id = _gate.CreateFindingItemAsync(Card, FindingDesk.DraftOfMeasure(run, Gap, Evidence, placement: null), CancellationToken.None).Result;
        run = run with
        {
            binding = ApprovalBinding.Of(run, Registered, null, Evidence, new string('e', 64), Snapshot),
            findingItems = new FindingItemsDoc(onBoard: true, [new FindingItemRef(Gap.findingId, id)], []),
        };
        _runs.Records[run.id] = run;
        return run;
    }

    private async Task<HubResult> Approve()
    {
        _gate.Save(Awaiting, FakeWorkItemGate.Hub, 22, kind: "");
        _gate.Save("Approved", Approver, 23, on: MovedOn);
        var notification = new ServiceHookNotification(
            "delivery-1", "workitem.updated", Card, 23, "AISystem", "Approved", Awaiting, null, "id-reviewer", "R. Reviewer", "cloudagile-inc", "Gatehouse");
        var rule = new TriggerRule("AISystem", "Approved", null, EventTypes.GateApproved, null);
        return await _processor.HandleAsync(OutboundEvent.From(notification, rule).ToEnvelopeJson(), CancellationToken.None);
    }

    [Fact]
    public async Task A_measure_a_reviewer_accepts_with_a_reason_is_on_the_record_of_the_approval_as_an_override()
    {
        var run = Waiting();
        var revision = _gate.Review(500, FindingResults.NotApplicable, Reason, Specialist, ReviewedOn).Revision;

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        var reviewed = Assert.Single(_runs.Records[run.id].decision!.overrides!);
        Assert.Equal(
            new OverrideDoc(
                "finding-gap", "measure:outcome-gap", "Measure: Gap in outcomes between two groups", 500, revision,
                FindingResults.NotMet, FindingResults.NotApplicable, Specialist, ReviewedOn, RunIdentity.Fingerprint(Reason), "aad", Specialist),
            reviewed);
        // The reason is a person's text: its fingerprint is kept and its words are nowhere.
        Assert.DoesNotContain("four patrons", JsonSerializer.Serialize(_runs.Records[run.id]));
        Assert.All(_timeline.Docs, entry => Assert.DoesNotContain("four patrons", JsonSerializer.Serialize(entry)));
    }

    [Fact]
    public async Task A_measure_nobody_reviewed_is_approved_as_the_assessment_found_it()
    {
        var run = Waiting();

        var result = await Approve();

        Assert.Equal(HubOutcome.Decided, result.Outcome);
        Assert.Null(_runs.Records[run.id].decision!.overrides);
    }

    [Fact]
    public async Task A_reviewed_result_on_a_measure_without_a_reason_stops_the_approval()
    {
        Waiting();
        _gate.Review(500, FindingResults.Met, "", Specialist, ReviewedOn);

        var result = await Approve();

        Assert.NotEqual(HubOutcome.Decided, result.Outcome);
        Assert.Contains("Finding work item 500 holds the reviewed result &quot;met&quot; and no reason.", _gate.Comments[^1]);
    }
}
