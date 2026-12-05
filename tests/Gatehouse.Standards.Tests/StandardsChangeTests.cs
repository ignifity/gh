using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// What changed between two snapshots, in the terms of what an assessment reads (essential
/// outcome 1; 10 Nov 2026). A system must be flagged when something its assessment sends to the
/// judge is no longer the same, and must not be flagged when a page changed in a place no
/// assessment reads.
/// </summary>
public class StandardsChangeTests
{
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Assessment = "Algorithmic Impact Assessment";
    private const string Strategy = "AI Strategy";

    private static RequirementChunk Chunk(
        string document, string name, string role, string body = "Text.", int version = 1, string[]? to = null,
        string kind = "section", string? title = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v{version}", document, title ?? $"{document} > {name}", version, body, "https://standards.invalid/" + name)
        {
            Role = role,
            AttachTo = to ?? [],
            Kind = kind,
        };

    private static RequirementChunk Definition(string document, string term, string body, int version = 1) =>
        Chunk(document, "definitions-" + term.Replace(' ', '-'), Roles.Context, body, version, kind: SectionKinds.Definition,
            title: $"{document} > Appendix A - Definitions > {term}");

    /// <summary>A small snapshot: the Directive with a gate, an exclusion, two judged clauses, one
    /// of them with detail, a definition one clause uses, a definition nothing uses, and context.
    /// The Algorithmic Impact Assessment follows the Directive's scope.</summary>
    private static List<RequirementChunk> Snapshot() =>
    [
        Chunk(Directive, "5-1", Roles.Gate, "The directive applies to automated decision systems."),
        Chunk(Directive, "5-2", Roles.Exclusion, "It does not apply to systems in a test environment."),
        Chunk(Directive, "6-2-1", Roles.Judge, "Provide notice that an automated decision system is used."),
        Chunk(Directive, "6-3-1", Roles.Judge, "Test the data before production."),
        Chunk(Directive, "appendix-c-notice", Roles.Attach, "Plain language notice at Level II.", to: ["directive-on-automated-decision-making/6-2-1"]),
        Chunk(Directive, "1-1", Roles.Context, "This directive takes effect on a date."),
        Definition(Directive, "automated decision system", "A technology that assists or replaces human judgment."),
        Definition(Directive, "peer review", "A review by an expert who did not build the system."),
        Chunk(Assessment, "scope", Roles.Gate, "The tool serves the directive.", to: ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
        Chunk(Assessment, "publishing", Roles.Judge, "Publish the results of the assessment."),
    ];

    private static StandardsChange Between(List<RequirementChunk> before, List<RequirementChunk> after) =>
        StandardsChange.Between(AssessmentPlan.Build(before), AssessmentPlan.Build(after));

    /// <summary>The snapshot with one chunk replaced by its next version.</summary>
    private static List<RequirementChunk> With(List<RequirementChunk> chunks, string name, Func<RequirementChunk, RequirementChunk> change)
    {
        var index = chunks.FindIndex(chunk => chunk.Name.EndsWith("/" + name, StringComparison.Ordinal));
        Assert.True(index >= 0, name);
        var copy = chunks.ToList();
        copy[index] = change(chunks[index]);
        return copy;
    }

    private static RequirementChunk Next(RequirementChunk chunk, string? body = null, string? role = null) =>
        new(chunk.Name + "/v" + (chunk.Version + 1), chunk.Document, chunk.Title, chunk.Version + 1, body ?? chunk.Body, chunk.SourceUrl)
        {
            Role = role ?? chunk.Role,
            AttachTo = chunk.AttachTo,
            Kind = chunk.Kind,
        };

    [Fact]
    public void The_same_snapshot_twice_is_no_change()
    {
        var change = Between(Snapshot(), Snapshot());

        Assert.True(change.IsEmpty);
        Assert.Empty(change.Instruments);
    }

    [Fact]
    public void A_judged_clause_whose_text_changed_is_named_with_both_versions()
    {
        var after = With(Snapshot(), "6-3-1", chunk => Next(chunk, body: "Test the data before production and every year after."));

        var change = Between(Snapshot(), after);

        var instrument = Assert.Single(change.Instruments);
        Assert.Equal(Directive, instrument.Document);
        var item = Assert.Single(instrument.Items);
        Assert.Equal(ChangeKinds.Changed, item.Kind);
        Assert.Equal(ChangeParts.Requirement, item.Part);
        Assert.Equal("directive-on-automated-decision-making/6-3-1", item.Name);
        Assert.Equal("directive-on-automated-decision-making/6-3-1/v1", item.Before);
        Assert.Equal("directive-on-automated-decision-making/6-3-1/v2", item.After);
        Assert.Equal("its text", item.What);
        Assert.Equal("https://standards.invalid/6-3-1", item.SourceUrl);
        Assert.Equal(1, instrument.Count(ChangeKinds.Changed));
        Assert.Equal(0, instrument.Count(ChangeKinds.New));
    }

    [Fact]
    public void A_judged_clause_with_a_new_title_or_only_a_new_version_is_a_change()
    {
        // The judge reads the title too. And a clause published again with the same words has
        // another id, which is what a finding cites.
        var retitled = With(Snapshot(), "6-3-1", chunk => Next(chunk) with { Title = "Directive > 6.3 Quality > 6.3.1" });
        var again = With(Snapshot(), "6-3-1", chunk => Next(chunk));

        Assert.Equal("its title", Assert.Single(Assert.Single(Between(Snapshot(), retitled).Instruments).Items).What);
        var item = Assert.Single(Assert.Single(Between(Snapshot(), again).Instruments).Items);
        Assert.Equal("it was published again with the same words", item.What);
        Assert.Equal(("directive-on-automated-decision-making/6-3-1/v1", "directive-on-automated-decision-making/6-3-1/v2"), (item.Before, item.After));
    }

    [Fact]
    public void A_new_judged_clause_and_one_that_is_gone_are_named()
    {
        var after = Snapshot();
        after.RemoveAll(chunk => chunk.Name.EndsWith("/6-3-1", StringComparison.Ordinal));
        after.Add(Chunk(Directive, "6-3-9", Roles.Judge, "Keep a record of every test."));

        var instrument = Assert.Single(Between(Snapshot(), after).Instruments);

        Assert.Equal(
            [(ChangeKinds.Retired, "directive-on-automated-decision-making/6-3-1"), (ChangeKinds.New, "directive-on-automated-decision-making/6-3-9")],
            instrument.Items.Select(item => (item.Kind, item.Name)).ToArray());
        Assert.Null(instrument.Items[0].After);
        Assert.Null(instrument.Items[1].Before);
    }

    [Fact]
    public void A_clause_people_no_longer_mark_to_be_judged_counts_as_retired()
    {
        // The same text, and the role file now says context: no assessment judges it any more.
        var after = With(Snapshot(), "6-3-1", chunk => Next(chunk, role: Roles.Context));

        var item = Assert.Single(Assert.Single(Between(Snapshot(), after).Instruments).Items);

        Assert.Equal(ChangeKinds.Retired, item.Kind);
        Assert.Equal("it is no longer judged", item.What);
    }

    [Fact]
    public void A_change_in_the_detail_read_with_a_clause_changes_that_clause()
    {
        var after = With(Snapshot(), "appendix-c-notice", chunk => Next(chunk, body: "Plain language notice at every level."));

        var item = Assert.Single(Assert.Single(Between(Snapshot(), after).Instruments).Items);

        Assert.Equal(ChangeKinds.Changed, item.Kind);
        Assert.Equal("directive-on-automated-decision-making/6-2-1", item.Name);
        Assert.Equal("the detail read with it", item.What);
        Assert.Equal(item.Before, item.After); // the clause itself is the same version
    }

    [Fact]
    public void A_change_in_a_definition_changes_what_uses_it_and_nothing_else()
    {
        // "automated decision system" occurs in clause 6.2.1 and in the gate 5.1.
        var after = With(Snapshot(), "definitions-automated-decision-system",
            chunk => Next(chunk, body: "A technology that assists or replaces the judgment of a person."));

        var change = Between(Snapshot(), after);

        var directive = change.Instruments.Single(instrument => instrument.Document == Directive);
        Assert.Equal(
            [(ChangeParts.Scope, "a definition its scope clauses use"), (ChangeParts.Requirement, "a definition it uses")],
            directive.Items.Select(item => (item.Part, item.What)).ToArray());
        Assert.Equal("directive-on-automated-decision-making/6-2-1", directive.Items[1].Name);

        // The instrument that follows the Directive's scope is touched through the scope only.
        var tool = change.Instruments.Single(instrument => instrument.Document == Assessment);
        Assert.Equal(ChangeParts.Scope, Assert.Single(tool.Items).Part);
    }

    [Theory]
    [InlineData("1-1")]                     // context
    [InlineData("definitions-peer-review")] // a definition no text that is sent uses
    public void A_change_where_no_assessment_reads_is_no_change(string name)
    {
        var after = With(Snapshot(), name, chunk => Next(chunk, body: chunk.Body + " More words."));

        Assert.True(Between(Snapshot(), after).IsEmpty);
    }

    [Fact]
    public void A_changed_scope_clause_is_named_for_every_instrument_it_decides_for()
    {
        var after = With(Snapshot(), "5-1", chunk => Next(chunk, body: "The directive applies to automated decision systems in production."));

        var change = Between(Snapshot(), after);

        Assert.Equal([Assessment, Directive], change.Instruments.Select(instrument => instrument.Document).ToArray());
        Assert.All(change.Instruments, instrument =>
        {
            var item = Assert.Single(instrument.Items);
            Assert.Equal(ChangeParts.ScopeClause, item.Part);
            Assert.Equal(ChangeKinds.Changed, item.Kind);
            Assert.Equal("directive-on-automated-decision-making/5-1", item.Name);
            Assert.Equal("its text", item.What);
        });
    }

    [Theory]
    [InlineData(false)] // the detail has a new text
    [InlineData(true)]  // the chunk was context and people now attach it to the clause
    public void A_change_in_the_detail_read_with_a_scope_clause_is_named_for_every_instrument_that_clause_decides_for(bool attachedNow)
    {
        const string Policy = "Policy on Service and Digital";
        string[] to = ["directive-on-automated-decision-making/5-1"];
        var detail = Chunk(Policy, "appendix-a-definitions-client", Roles.Attach, "client: Individuals or businesses.", to: to);
        var before = Snapshot();
        var after = Snapshot();
        if (attachedNow)
        {
            before.Add(Chunk(Policy, "appendix-a-definitions-client", Roles.Context, "client: Individuals or businesses."));
            after.Add(Chunk(Policy, "appendix-a-definitions-client", Roles.Attach, "client: Individuals or businesses.", version: 2, to: to));
        }
        else
        {
            before.Add(detail);
            after.Add(Next(detail, body: "client: Individuals, businesses or their representatives."));
        }

        var change = Between(before, after);

        // The clause itself is the same version, so no line names a clause: one line for the
        // decision as a whole, for the Directive and for the instrument that follows its scope.
        Assert.Equal([Assessment, Directive], change.Instruments.Select(instrument => instrument.Document).ToArray());
        Assert.All(change.Instruments, instrument =>
        {
            var item = Assert.Single(instrument.Items);
            Assert.Equal(ChangeParts.Scope, item.Part);
            Assert.Equal(ChangeKinds.Changed, item.Kind);
            Assert.Equal("the detail read with its scope clauses", item.What);
        });
    }

    [Fact]
    public void A_scope_clause_and_a_definition_it_uses_changed_together_give_one_line_for_the_clause()
    {
        var after = With(
            With(Snapshot(), "5-1", chunk => Next(chunk, body: "The directive applies to automated decision systems in production.")),
            "definitions-automated-decision-system", chunk => Next(chunk, body: "A technology that assists or replaces the judgment of a person."));

        var directive = Between(Snapshot(), after).Instruments.Single(instrument => instrument.Document == Directive);

        Assert.Equal(
            [(ChangeParts.ScopeClause, "its text"), (ChangeParts.Requirement, "a definition it uses")],
            directive.Items.Select(item => (item.Part, item.What)).ToArray());
    }

    [Fact]
    public void The_clause_by_which_an_instrument_follows_another_is_part_of_its_scope()
    {
        // The tool's own clause that says it serves the directive is reworded. The directive's
        // scope clauses are the same.
        var after = With(Snapshot(), "scope", chunk => Next(chunk, body: "The tool serves the directive and its appendices."));

        var change = Between(Snapshot(), after);

        var tool = Assert.Single(change.Instruments);
        Assert.Equal(Assessment, tool.Document);
        var item = Assert.Single(tool.Items);
        Assert.Equal((ChangeKinds.Changed, ChangeParts.Scope), (item.Kind, item.Part));
        Assert.Equal("the instrument whose scope it follows, or the clause that says so", item.What);
    }

    [Fact]
    public void A_gate_that_people_now_mark_as_an_exclusion_is_a_change()
    {
        var after = With(Snapshot(), "5-1", chunk => Next(chunk, role: Roles.Exclusion));

        var item = Assert.Single(Between(Snapshot(), after).Instruments.Single(instrument => instrument.Document == Directive).Items);

        Assert.Equal(ChangeParts.ScopeClause, item.Part);
        Assert.Equal("how it is read: gate before, exclusion now", item.What);
    }

    [Fact]
    public void An_instrument_that_is_new_brings_all_it_holds_as_new()
    {
        var after = Snapshot();
        after.Add(Chunk(Strategy, "people", Roles.Judge, "People remain accountable."));
        after.Add(Chunk(Strategy, "excludes", Roles.Exclusion, "It leaves out national security systems."));

        var change = Between(Snapshot(), after);

        var strategy = Assert.Single(change.Instruments);
        Assert.Equal(Strategy, strategy.Document);
        Assert.Equal(
            [(ChangeParts.ScopeClause, ChangeKinds.New), (ChangeParts.Requirement, ChangeKinds.New)],
            strategy.Items.Select(item => (item.Part, item.Kind)).ToArray());
    }

    [Fact]
    public void Snapshots_from_before_the_roles_are_compared_chunk_by_chunk()
    {
        RequirementChunk[] before =
        [
            new("ai-strategy/people/v1", Strategy, "People", 1, "People remain accountable.", "https://standards.invalid/people"),
            new("ai-strategy/adoption/v1", Strategy, "Adoption", 1, "Uses align.", "https://standards.invalid/adoption"),
        ];
        RequirementChunk[] after =
        [
            new("ai-strategy/people/v2", Strategy, "People", 2, "People remain accountable for decisions.", "https://standards.invalid/people"),
            new("ai-strategy/adoption/v1", Strategy, "Adoption", 1, "Uses align.", "https://standards.invalid/adoption"),
        ];

        var item = Assert.Single(Assert.Single(StandardsChange.Between(AssessmentPlan.Build(before), AssessmentPlan.Build(after)).Instruments).Items);

        Assert.Equal((ChangeKinds.Changed, "ai-strategy/people", "its text"), (item.Kind, item.Name, item.What));
    }

    [Fact]
    public void The_change_is_the_same_whatever_the_order_of_the_chunks()
    {
        var after = With(With(Snapshot(), "6-3-1", chunk => Next(chunk, body: "Other words.")), "5-2", chunk => Next(chunk, body: "Other words."));
        var shuffled = after.AsEnumerable().Reverse().ToList();

        var first = Between(Snapshot(), after);
        var second = Between(Snapshot().AsEnumerable().Reverse().ToList(), shuffled);

        Assert.Equal(
            first.Instruments.SelectMany(instrument => instrument.Items).ToArray(),
            second.Instruments.SelectMany(instrument => instrument.Items).ToArray());
        Assert.Equal(first.Count(ChangeKinds.Changed), second.Count(ChangeKinds.Changed));
        Assert.Equal(3, first.Count(ChangeKinds.Changed)); // the clause, and the exclusion for each of the two instruments
    }
}
