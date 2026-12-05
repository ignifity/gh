using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Gatehouse.Core.Tests;

/// <summary>
/// Results a system sends through a door (essential outcomes 2A and 6C; 12 Nov 2026;
/// docs/evidence-and-measures-design.md, section 4.10): an event that names one results file,
/// by the name it gets on the card, the hash of its content and its size, about the work item
/// of the system. Content never rides in an event: the file waits in the store of the door.
/// </summary>
public class ResultsProvidedTests
{
    private const string Content =
        """{"measuredOn":"2026-11-11","producedBy":"The evaluation batches of 11 November","results":[{"measure":"gatehouse-wrong-findings","value":10.1,"sample":525}]}""";

    private const string Label = "ops-7.1";

    private static readonly long Bytes = Encoding.UTF8.GetByteCount(Content);

    private static string Sha(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();

    private static string Event(string? part = null, string type = "ResultsProvided", long workItemId = 3, string more = "")
    {
        var sha = Sha(Content);
        part ??= "\"results\":" + JsonSerializer.Serialize(new { label = Label, name = ResultsFile.DoorName(new DateOnly(2026, 11, 11), sha), sha256 = sha, bytes = Bytes });
        return
            "{\"specversion\":\"1.0\",\"type\":\"" + type + "\",\"source\":\"/gatehouse/intake/results\"," +
            "\"subject\":\"workitems/" + workItemId + "/revisions/0\",\"id\":\"results-0001\",\"time\":\"2026-11-12T07:00:00Z\"," +
            "\"data\":{\"workItemId\":" + workItemId + ",\"revision\":0,\"requested_by\":{\"id\":null,\"name\":\"evaluation workflow, run 7\"}" +
            more + "," + part + "}}";
    }

    [Fact]
    public void The_type_is_known_and_the_hub_acts_on_it()
    {
        Assert.Equal("ResultsProvided", EventTypes.ResultsProvided);
        Assert.Contains(EventTypes.ResultsProvided, EventTypes.All);
        Assert.DoesNotContain(EventTypes.ResultsProvided, EventTypes.InformationOnly);
    }

    [Fact]
    public void Results_are_read_with_the_label_the_name_the_hash_and_the_size_of_the_file()
    {
        var result = GatehouseEventParser.Parse(Event());

        Assert.True(result.Ok, result.Error);
        var sha = Sha(Content);
        Assert.Equal(new SentResults($"door-2026-11-11-{sha[..12]}.measures.json", sha, Bytes, Label), result.Event!.Results);
        Assert.Equal(3, result.Event.WorkItemId);
        Assert.Equal("evaluation workflow, run 7", result.Event.RequestedByName);
        Assert.Null(result.Event.Deletion);
        Assert.Null(result.Event.Read);
    }

    [Fact]
    public void The_name_of_a_file_from_the_door_says_the_day_and_the_start_of_the_hash()
    {
        var sha = new string('a', 52) + "0123456789ab";

        Assert.Equal("door-2026-11-11-aaaaaaaaaaaa.measures.json", ResultsFile.DoorName(new DateOnly(2026, 11, 11), sha));
        Assert.True(ResultsFile.IsResultsFile(ResultsFile.DoorName(new DateOnly(2026, 1, 2), sha)));
        // A day early in a month of one digit is written with two, as the pattern of a name wants it.
        Assert.Equal("door-2026-01-02-aaaaaaaaaaaa.measures.json", ResultsFile.DoorName(new DateOnly(2026, 1, 2), sha));
        Assert.True(ResultsFile.IsDoorName(ResultsFile.DoorName(new DateOnly(2026, 1, 2), sha)));
        Assert.True(ResultsFile.IsDoorName("door-2026-01-02-aaaaaaaaaaaa.measures.json"));
        Assert.False(ResultsFile.IsDoorName("door-2026-01-02-aaaaaaaaaaaa.measures.json\n"));
        Assert.False(ResultsFile.IsDoorName("Door-2026-01-02-aaaaaaaaaaaa.measures.json"));
        Assert.False(ResultsFile.IsDoorName("door-2026-1-2-aaaaaaaaaaaa.measures.json"));
        Assert.False(ResultsFile.IsDoorName("door-2026-01-02-AAAAAAAAAAAA.measures.json"));
        Assert.False(ResultsFile.IsDoorName("door-2026-01-02-aaaaaaaaaaa.measures.json"));
        Assert.False(ResultsFile.IsDoorName("gatehouse.measures.json"));
        Assert.False(ResultsFile.IsDoorName("door-2026-01-02-aaaaaaaaaaaa.attestation.json"));
        Assert.False(ResultsFile.IsDoorName(null));
    }

    [Fact]
    public void The_hash_of_the_content_is_of_its_bytes_in_UTF8()
    {
        Assert.Equal(Sha("é"), ResultsFile.Sha256Of("é"));
        Assert.Equal(64, ResultsFile.Sha256Of(Content).Length);
        Assert.Equal(ResultsFile.Sha256Of(Content).ToLowerInvariant(), ResultsFile.Sha256Of(Content));
    }

    [Fact]
    public void A_hash_is_64_hexadecimal_signs_in_small_letters_and_nothing_else()
    {
        var sha = Sha(Content);

        Assert.True(ResultsFile.IsSha256(sha));
        Assert.True(ResultsFile.IsSha256(new string('0', 64)));
        Assert.False(ResultsFile.IsSha256(sha.ToUpperInvariant()));
        Assert.False(ResultsFile.IsSha256(sha + "\n"));
        Assert.False(ResultsFile.IsSha256(sha[..63]));
        Assert.False(ResultsFile.IsSha256(sha + "0"));
        Assert.False(ResultsFile.IsSha256(sha[..63] + "g"));
        Assert.False(ResultsFile.IsSha256(""));
        Assert.False(ResultsFile.IsSha256(null));
    }

    [Fact]
    public void The_door_takes_a_file_of_32768_characters_as_the_guide_of_the_interfaces_says()
    {
        // interfaces/README.md gives this number to a sender. The script tests hold the guide to it.
        Assert.Equal(32_768, ResultsFile.DoorCharsAtMost);
        Assert.Equal(12, ResultsFile.DoorHashSigns);
    }

    [Fact]
    public void The_record_of_a_delivery_is_named_by_the_system_the_hash_and_the_label_so_the_same_delivery_twice_is_one_record()
    {
        var sha = Sha(Content);
        var id = RunIdentity.ComputeResultsRunId(3, sha, Label);

        Assert.Matches("^run-[0-9a-f]{16}$", id);
        Assert.Equal(id, RunIdentity.ComputeResultsRunId(3, sha, Label));
        Assert.NotEqual(id, RunIdentity.ComputeResultsRunId(4, sha, Label));
        Assert.NotEqual(id, RunIdentity.ComputeResultsRunId(3, Sha(Content + " "), Label));
        // The same file under another label is another delivery, with its own record.
        Assert.NotEqual(id, RunIdentity.ComputeResultsRunId(3, sha, "ops-8.1"));
        // It is not the id of a deletion or of a check with the same words.
        Assert.NotEqual(id, RunIdentity.ComputeDeletionRunId(3, sha, Label));
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeResultsRunId(3, " ", Label));
        Assert.Throws<ArgumentException>(() => RunIdentity.ComputeResultsRunId(3, sha, " "));
    }

    [Fact]
    public void Results_that_do_not_hold_a_label_a_name_a_hash_and_a_size_and_nothing_else_are_refused()
    {
        var sha = Sha(Content);
        var name = $"door-2026-11-11-{sha[..12]}.measures.json";
        static string Part(object value) => "\"results\":" + JsonSerializer.Serialize(value);
        string[] bad =
        [
            "\"results\":{}",
            "\"results\":\"a file\"",
            Part(new { label = Label, sha256 = sha, bytes = Bytes }),
            Part(new { label = Label, name, bytes = Bytes }),
            Part(new { label = Label, name, sha256 = sha }),
            Part(new { label = Label, name, sha256 = sha, bytes = 0 }),
            Part(new { label = Label, name, sha256 = sha, bytes = -1 }),
            Part(new { label = Label, name, sha256 = sha, bytes = 12.5 }),
            Part(new { label = Label, name, sha256 = sha, bytes = "157" }),
            Part(new { label = Label, name, sha256 = sha, bytes = ResultsFile.BytesAtMost + 1 }),
            // A delivery without a label, or with an empty one, is no delivery.
            Part(new { name, sha256 = sha, bytes = Bytes }),
            Part(new { label = "", name, sha256 = sha, bytes = Bytes }),
            Part(new { label = 7, name, sha256 = sha, bytes = Bytes }),
            Part(new { label = Label, name = "gatehouse.measures.json", sha256 = sha, bytes = Bytes }),
            Part(new { label = Label, name = "../" + name, sha256 = sha, bytes = Bytes }),
            Part(new { label = Label, name, sha256 = sha.ToUpperInvariant(), bytes = Bytes }),
            Part(new { label = Label, name, sha256 = sha[..63], bytes = Bytes }),
            // The name must say the start of the hash the event gives.
            Part(new { label = Label, name = "door-2026-11-11-000000000000.measures.json", sha256 = sha, bytes = Bytes }),
            // Content never rides in an event: the file itself, or any other part, is refused.
            Part(new { label = Label, name, sha256 = sha, bytes = Bytes, content = Content }),
            Part(new { label = Label, name, sha256 = sha, bytes = Bytes, note = "x" }),
        ];

        foreach (var part in bad)
        {
            var result = GatehouseEventParser.Parse(Event(part));

            Assert.False(result.Ok, part);
            Assert.Contains("data.results must hold", result.Error);
        }

        // The largest size a results file may have is still read.
        Assert.True(GatehouseEventParser.Parse(Event(Part(new { label = Label, name, sha256 = sha, bytes = ResultsFile.BytesAtMost }))).Ok);
        Assert.Contains("The file itself never rides in an event.", GatehouseEventParser.Parse(Event(Part(new { label = Label, name, sha256 = sha, bytes = Bytes, content = Content }))).Error);
    }

    [Fact]
    public void Results_stand_on_their_own_type_about_one_system_and_ask_for_nothing_else()
    {
        // On another type.
        Assert.Contains("data.results belongs on a ResultsProvided event", GatehouseEventParser.Parse(Event(type: "AssessmentRequested", more: ",\"phase\":1")).Error);
        // About no system.
        Assert.Contains("data.results belongs on a ResultsProvided event", GatehouseEventParser.Parse(Event(workItemId: 0)).Error);
        // With another request beside it. Each one is refused, by the rule of its own type or by this one.
        (string Beside, string Rule)[] others =
        [
            (",\"deletion\":{\"mode\":\"preview\",\"label\":\"x\"}", "data.deletion belongs on a RecordsDeletionRequested event"),
            (",\"reassessment\":{\"snapshotId\":\"snap-0dc5fea249299ab9\",\"mode\":\"preview\",\"label\":\"x\"}", "data.reassessment belongs on a ReassessmentRequired event"),
            (",\"read\":{\"runId\":\"run-0123456789abcdef\",\"door\":\"ReadRun\",\"evidence\":false}", "data.read belongs on a RecordRead event"),
            (",\"evaluation\":{\"promptVersion\":\"assessment-v11\",\"snapshotId\":\"snap-0dc5fea249299ab9\",\"label\":\"x\"}", "data.results belongs on a ResultsProvided event"),
        ];
        foreach (var (beside, rule) in others)
        {
            var both = GatehouseEventParser.Parse(Event(more: beside));
            Assert.False(both.Ok, beside);
            Assert.Contains(rule, both.Error);
        }
        // The type without the file says nothing.
        var none = GatehouseEventParser.Parse(Event("\"x\":1"));
        Assert.False(none.Ok);
        Assert.Contains("A ResultsProvided event must name the file in data.results", none.Error);
    }
}
