using System.Text.Json;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

public class AssessmentScopeTests
{
    /// <summary>The instruments a snapshot holds: the five, and one the organization added.</summary>
    private static readonly string[] Indexed = [.. AssessmentScope.Mandatory, "Guide on the use of generative AI"];

    [Fact]
    public void The_mandatory_floor_is_always_in_scope_whatever_the_card_declares()
    {
        // Card 4 declares AI Strategy only, yet must be assessed against the Directive and
        // the AIA it tried to exclude. The floor makes that mechanical.
        var scope = AssessmentScope.Resolve("AI Strategy", Indexed);

        Assert.Equal(AssessmentScope.Mandatory, scope);
    }

    [Fact]
    public void A_declared_instrument_of_the_floor_adds_nothing()
    {
        Assert.Equal(AssessmentScope.Mandatory, AssessmentScope.Resolve("AI Strategy;Policy on Service and Digital", Indexed));
    }

    [Fact]
    public void A_declared_instrument_beside_the_floor_is_added_after_it()
    {
        // Essential outcome 4B: two systems are judged on different sets. The card that names
        // the sixth instrument gets the floor and that one; the card that does not gets the floor.
        var scope = AssessmentScope.Resolve("Guide on the use of generative AI; AI Strategy", Indexed);

        Assert.Equal([.. AssessmentScope.Mandatory, "Guide on the use of generative AI"], scope);
        Assert.Equal(AssessmentScope.Mandatory, AssessmentScope.Resolve("", Indexed));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ; ;")]
    public void An_empty_frameworks_field_still_gives_the_mandatory_floor(string? field)
    {
        Assert.Equal(AssessmentScope.Mandatory, AssessmentScope.Resolve(field, Indexed));
    }

    [Fact]
    public void An_instrument_the_standards_do_not_hold_stops_the_run_naming_it()
    {
        var failure = Assert.Throws<InvalidOperationException>(
            () => AssessmentScope.Resolve("AI Strategy;Directive on Thoughtful Tea Brewing", Indexed));

        Assert.Contains("Directive on Thoughtful Tea Brewing", failure.Message);
    }

    [Fact]
    public void An_instrument_is_known_only_when_the_snapshot_holds_it()
    {
        // The same card against a snapshot from before the sixth instrument was indexed.
        Assert.False(AssessmentScope.TryResolve("Guide on the use of generative AI", AssessmentScope.Mandatory, out var scope, out var problem));

        Assert.Empty(scope);
        Assert.Equal(
            "The frameworks field names instrument(s) the standards do not hold: Guide on the use of generative AI. " +
            "Use the names of the indexed instruments, separated by semicolons: AI Strategy; AI ethics; Algorithmic Impact Assessment; " +
            "Directive on Automated Decision-Making; Policy on Service and Digital.",
            problem);
    }

    [Fact]
    public void The_non_throwing_form_says_what_to_fix_with_the_names_of_the_indexed_instruments()
    {
        Assert.False(AssessmentScope.TryResolve("Directive on ADM", Indexed, out var scope, out var problem));

        Assert.Empty(scope);
        Assert.Contains("Directive on ADM", problem);
        Assert.Contains("Directive on Automated Decision-Making", problem);
        Assert.Contains("Guide on the use of generative AI", problem);
        Assert.True(AssessmentScope.TryResolve("AI Strategy", Indexed, out var fine, out var none));
        Assert.Equal(5, fine.Count);
        Assert.Null(none);
    }

    [Fact]
    public void A_name_differs_from_an_indexed_one_by_case_and_is_not_known()
    {
        // The retrieval filter is equality on the name, so a name in another case would read nothing.
        Assert.False(AssessmentScope.TryResolve("ai strategy", Indexed, out _, out var problem));
        Assert.Contains("ai strategy", problem);
    }

    [Fact]
    public void A_snapshot_that_lacks_an_instrument_of_the_floor_still_has_the_floor_in_scope()
    {
        // The floor is what every system is assessed against. What a snapshot holds does not shrink it,
        // and a card that names an instrument of the floor is never told that the name is unknown.
        Assert.Equal(AssessmentScope.Mandatory, AssessmentScope.Resolve("AI ethics", ["AI Strategy"]));
        Assert.Equal(AssessmentScope.Mandatory, AssessmentScope.Resolve("", []));
    }

    [Fact]
    public void The_instruments_of_a_snapshot_are_the_documents_with_a_chunk_in_it()
    {
        // The fakes of the store answer what this query asks: every document that has a chunk in
        // the snapshot, each once. A change of the query is a change of what the fakes stand for.
        Assert.Equal(
            "SELECT DISTINCT c.document FROM chunks c JOIN snapshot_chunks sc ON sc.chunk_id = c.id WHERE sc.snapshot_id = $1 ORDER BY c.document",
            string.Join(" ", NpgsqlAssessmentStore.InstrumentsQuery.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
    }

    [Fact]
    public void Every_register_card_declares_a_scope_the_retrieval_filter_accepts()
    {
        var registerDirectory = Path.Combine(RepoRoot(), "register");
        var cards = Directory.GetFiles(registerDirectory, "*.json");
        Assert.Equal(8, cards.Length); // the first three, and the five no prompt has seen (10 Nov 2026)

        foreach (var card in cards)
        {
            using var json = JsonDocument.Parse(File.ReadAllText(card));
            var frameworks = json.RootElement.GetProperty("frameworks").GetString();

            var scope = AssessmentScope.Resolve(frameworks, AssessmentScope.Mandatory);

            // Every card, however it declares itself, is assessed against at least the floor.
            Assert.Equal(AssessmentScope.Mandatory.Count, scope.Intersect(AssessmentScope.Mandatory).Count());
        }
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "register"))
                && Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent!;
        }

        throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory);
    }
}
