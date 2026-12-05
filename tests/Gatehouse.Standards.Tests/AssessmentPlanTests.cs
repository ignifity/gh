using System.Text.Json;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// What an assessment does with the chunks of a snapshot (knowledge base design of 10 November,
/// rules 2 to 5): scope first, judge only what can be judged, send the detail with its clause.
/// The plan is made by the application from the reviewed roles, so the same chunks always give
/// the same plan, and a snapshot that does not fit together stops with the reason.
/// </summary>
public class AssessmentPlanTests
{
    private const string Directive = "Directive on Automated Decision-Making";
    private const string Assessment = "Algorithmic Impact Assessment";
    private const string Policy = "Policy on Service and Digital";
    private const string Ethics = "AI ethics";
    private const string GenerativeGuide = "Guide on the use of generative artificial intelligence";

    private static RequirementChunk Chunk(
        string document, string name, string role, string body = "Text.", string[]? to = null, string kind = "section", string? title = null) =>
        new($"{Chunker.DocumentSlug(document)}/{name}/v1", document, title ?? $"{document} > {name}", 1, body, "https://standards.invalid/" + name)
        {
            Role = role,
            AttachTo = to ?? [],
            Kind = kind,
        };

    private static RequirementChunk Definition(string document, string term, string body) =>
        Chunk(document, "definitions-" + term.Replace(' ', '-'), Roles.Context, body, kind: SectionKinds.Definition,
            title: $"{document} > Appendix A - Definitions > {term}");

    [Fact]
    public void A_snapshot_without_roles_is_assessed_as_before_every_chunk_alone()
    {
        RequirementChunk[] chunks =
        [
            new("ai-strategy/people/v1", "AI Strategy", "People", 1, "People remain accountable.", "https://standards.invalid/people"),
            new("ai-strategy/adoption/v1", "AI Strategy", "Adoption", 1, "Uses align.", "https://standards.invalid/adoption"),
        ];

        var plan = AssessmentPlan.Build(chunks);

        Assert.False(plan.ByRole);
        Assert.Empty(plan.ScopeGroups);
        Assert.Equal(["ai-strategy/adoption/v1", "ai-strategy/people/v1"], plan.Requirements.Select(r => r.Chunk.Id));
        Assert.All(plan.Requirements, requirement =>
        {
            Assert.Empty(requirement.Attached);
            Assert.Empty(requirement.Definitions);
        });
    }

    [Fact]
    public void Only_judge_chunks_are_judged()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "5-1", Roles.Gate),
            Chunk(Directive, "6-2-1", Roles.Judge),
            Chunk(Directive, "6-2-3", Roles.Judge),
            Chunk(Directive, "1-1", Roles.Context),
            Chunk(Directive, "appendix-c-notice", Roles.Attach, to: ["directive-on-automated-decision-making/6-2-1"]),
        ]);

        Assert.True(plan.ByRole);
        Assert.Equal(
            ["directive-on-automated-decision-making/6-2-1/v1", "directive-on-automated-decision-making/6-2-3/v1"],
            plan.Requirements.Select(r => r.Chunk.Id));
    }

    [Fact]
    public void Attached_detail_goes_with_the_clause_it_names_and_may_come_from_another_document()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "6-1-1", Roles.Judge),
            Chunk(Directive, "6-2-1", Roles.Judge),
            Chunk(Directive, "appendix-c-notice", Roles.Attach, to: ["directive-on-automated-decision-making/6-2-1"]),
            Chunk(Assessment, "publishing", Roles.Attach, to: ["directive-on-automated-decision-making/6-1-1"]),
        ]);

        var publish = Assert.Single(plan.Requirements, r => r.Chunk.Name.EndsWith("/6-1-1"));
        Assert.Equal(["algorithmic-impact-assessment/publishing/v1"], publish.Attached.Select(c => c.Id));
        var notice = Assert.Single(plan.Requirements, r => r.Chunk.Name.EndsWith("/6-2-1"));
        Assert.Equal(["directive-on-automated-decision-making/appendix-c-notice/v1"], notice.Attached.Select(c => c.Id));
    }

    [Fact]
    public void One_row_may_be_attached_to_two_clauses()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "6-2-1", Roles.Judge),
            Chunk(Directive, "6-2-2", Roles.Judge),
            Chunk(Directive, "appendix-c-notice", Roles.Attach,
                to: ["directive-on-automated-decision-making/6-2-1", "directive-on-automated-decision-making/6-2-2"]),
        ]);

        Assert.All(plan.Requirements, requirement => Assert.Single(requirement.Attached));
    }

    [Fact]
    public void A_definition_is_read_with_a_text_of_its_own_document_that_uses_its_term()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "6-4-1", Roles.Judge, "Clients are told how to challenge an administrative decision."),
            Chunk(Directive, "6-3-1", Roles.Judge, "The system is tested before launch."),
            Definition(Directive, "administrative decision", "administrative decision: Any decision made by an official."),
            Definition(Directive, "test environment", "test environment: An environment for tests."),
            Definition(Policy, "administrative decision", "administrative decision: The Policy's own words."),
            Chunk(Policy, "4-1-1", Roles.Judge, "An administrative decision is recorded."),
        ]);

        var recourse = Assert.Single(plan.Requirements, r => r.Chunk.Name.EndsWith("/6-4-1"));
        Assert.Equal(["administrative decision"], recourse.Definitions.Select(AssessmentPlan.TermOf));
        Assert.Equal(Directive, Assert.Single(recourse.Definitions).Document); // never the Policy's definition
        Assert.Empty(Assert.Single(plan.Requirements, r => r.Chunk.Name.EndsWith("/6-3-1")).Definitions);
        Assert.Equal(Policy, Assert.Single(Assert.Single(plan.Requirements, r => r.Chunk.Document == Policy).Definitions).Document);
    }

    [Fact]
    public void A_definition_whose_term_is_only_in_the_attached_detail_is_read_too()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "6-2-1", Roles.Judge, "Notice is given as prescribed in Appendix C."),
            Chunk(Directive, "appendix-c-notice", Roles.Attach, "Level III: notice names the proprietary components.",
                to: ["directive-on-automated-decision-making/6-2-1"]),
            Definition(Directive, "proprietary", "proprietary: Owned by an entity."),
        ]);

        Assert.Equal(["proprietary"], Assert.Single(plan.Requirements).Definitions.Select(AssessmentPlan.TermOf));
    }

    [Theory]
    [InlineData("client", "The client is told.", true)]
    [InlineData("client", "Clients are told.", true)]
    [InlineData("client", "A client-centric approach.", false)]
    [InlineData("client", "The clientele is told.", false)]
    [InlineData("automated decision system", "Any Automated Decision System in production.", true)]
    [InlineData("automated decision system", "An automated decision is made.", false)]
    [InlineData("enterprise information management (EIM) solution", "Use the enterprise information management (EIM) solution.", true)]
    [InlineData("", "Anything.", false)]
    public void A_term_occurs_as_whole_words_in_any_case_with_or_without_a_plural_s(string term, string text, bool occurs)
    {
        Assert.Equal(occurs, AssessmentPlan.Occurs(term, text));
    }

    [Fact]
    public void An_instrument_with_gates_gets_one_scope_decision_with_its_gates_and_their_definitions()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "5-1", Roles.Gate, "5.1 This directive applies to any automated decision system in production."),
            Chunk(Directive, "5-2", Roles.Gate, "5.2 This directive excludes systems operating in test environments."),
            Chunk(Directive, "6-2-1", Roles.Judge),
            Definition(Directive, "automated decision system", "automated decision system: Any technology that assists or replaces judgment."),
            Definition(Directive, "test environment", "test environment: An environment for tests."),
            Definition(Directive, "human rights", "human rights: Rights of persons."),
        ]);

        var group = Assert.Single(plan.ScopeGroups);
        Assert.Equal(["directive-on-automated-decision-making/5-1/v1", "directive-on-automated-decision-making/5-2/v1"], group.Gates.Select(g => g.Id));
        Assert.Equal(["automated decision system", "test environment"], group.Definitions.Select(AssessmentPlan.TermOf));
        var instrument = Assert.Single(group.Instruments);
        Assert.Equal(Directive, instrument.Document);
        Assert.Null(instrument.Pointer);
        Assert.Same(group, plan.GroupOf(Directive));
    }

    // ---- Detail attached to a scope clause (11 Nov 2026) ----

    private const string ClientOfThePolicy =
        "client: Individuals, businesses or their representatives served by or using internal or external services provided by the Government of Canada.";

    private static RequirementChunk[] DirectiveWithTheClientOfThePolicy(params RequirementChunk[] more) =>
    [
        Chunk(Directive, "1-2", Roles.Gate, "1.2 This directive applies to all automated decision systems developed or procured after April 1, 2020."),
        Chunk(Directive, "5-1", Roles.Gate, "5.1 This directive applies to any automated decision system used to make an administrative decision about a client."),
        Chunk(Directive, "5-2", Roles.Exclusion, "5.2 This directive excludes systems operating in test environments."),
        Chunk(Directive, "6-2-1", Roles.Judge),
        Chunk(Policy, "definitions-client", Roles.Attach, ClientOfThePolicy, to: ["directive-on-automated-decision-making/5-1"],
            kind: SectionKinds.Definition, title: $"{Policy} > Appendix A: Definitions > client"),
        Chunk(Policy, "4-1-1", Roles.Judge),
        .. more,
    ];

    [Fact]
    public void Detail_attached_to_a_scope_clause_is_read_with_that_clause_and_no_other()
    {
        var plan = AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy());

        var group = plan.GroupOf(Directive)!;
        var gates = group.Gates.ToDictionary(gate => gate.Clause ?? gate.Name.Split('/')[1]);
        Assert.Equal(["policy-on-service-and-digital/definitions-client/v1"], group.Attached.Select(detail => detail.Id));
        Assert.Equal(["policy-on-service-and-digital/definitions-client/v1"], group.AttachedTo(gates["5-1"]).Select(detail => detail.Id));
        Assert.Empty(group.AttachedTo(gates["1-2"]));
        Assert.Empty(group.AttachedTo(gates["5-2"]));
    }

    [Fact]
    public void Detail_of_a_scope_clause_is_not_a_requirement_and_is_not_read_with_one()
    {
        var plan = AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy());

        Assert.Equal(["directive-on-automated-decision-making/6-2-1/v1", "policy-on-service-and-digital/4-1-1/v1"],
            plan.Requirements.Select(requirement => requirement.Chunk.Id));
        Assert.All(plan.Requirements, requirement => Assert.Empty(requirement.Attached));
    }

    [Fact]
    public void A_definition_that_is_attached_is_read_as_detail_and_not_a_second_time_as_a_definition()
    {
        var plan = AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy(
            Definition(Directive, "automated decision system", "automated decision system: Any technology that assists or replaces judgment.")));

        var group = plan.GroupOf(Directive)!;
        Assert.Equal(["automated decision system"], group.Definitions.Select(AssessmentPlan.TermOf));
        Assert.DoesNotContain(group.Definitions, definition => definition.Id == group.Attached[0].Id);
    }

    [Fact]
    public void The_definitions_of_the_document_the_detail_comes_from_explain_the_detail()
    {
        // The Policy's definition of client speaks of services, and the Policy defines service.
        var plan = AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy(
            Definition(Policy, "service", "service: The provision of a specific final output that addresses one or more needs of an intended recipient."),
            Definition(Policy, "repository", "repository: A preservation environment.")));

        Assert.Equal(["service"], plan.GroupOf(Directive)!.Definitions.Select(AssessmentPlan.TermOf));
    }

    [Fact]
    public void One_chunk_may_be_detail_of_a_scope_clause_and_of_a_requirement()
    {
        var chunks = DirectiveWithTheClientOfThePolicy();
        chunks[4] = chunks[4] with { AttachTo = ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/6-2-1"] };

        var plan = AssessmentPlan.Build(chunks);

        Assert.Single(plan.GroupOf(Directive)!.Attached);
        var notice = plan.Requirements.Single(requirement => requirement.Chunk.Clause == null && requirement.Chunk.Name.EndsWith("/6-2-1", StringComparison.Ordinal));
        Assert.Equal(["policy-on-service-and-digital/definitions-client/v1"], notice.Attached.Select(detail => detail.Id));
    }

    [Fact]
    public void An_instrument_that_follows_another_reads_the_detail_of_the_clauses_it_follows()
    {
        var plan = AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy(
            Chunk(Assessment, "introduction", Roles.Gate, to:
                ["directive-on-automated-decision-making/1-2", "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
            Chunk(Assessment, "impact-levels", Roles.Judge)));

        Assert.Same(plan.GroupOf(Directive), plan.GroupOf(Assessment));
        Assert.Single(plan.GroupOf(Assessment)!.Attached);
    }

    [Fact]
    public void Detail_attached_to_a_gate_that_only_follows_stops_the_plan()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPlan.Build(DirectiveWithTheClientOfThePolicy(
            Chunk(Assessment, "introduction", Roles.Gate, to: ["directive-on-automated-decision-making/5-1"]),
            Chunk(Assessment, "impact-levels", Roles.Judge),
            Chunk(Policy, "definitions-service", Roles.Attach, to: ["algorithmic-impact-assessment/introduction"]))));

        Assert.Contains("algorithmic-impact-assessment/introduction", error.Message);
    }

    [Fact]
    public void A_scope_group_without_detail_has_none()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "5-1", Roles.Gate, "5.1 This directive applies to any automated decision system."),
            Chunk(Directive, "6-2-1", Roles.Judge),
        ]);

        Assert.Empty(plan.GroupOf(Directive)!.Attached);
        Assert.Empty(plan.GroupOf(Directive)!.AttachedTo(plan.GroupOf(Directive)!.Gates[0]));
    }

    [Fact]
    public void An_exclusion_is_read_for_the_scope_decision_and_kept_apart_from_the_covering_clauses()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "1-2", Roles.Gate),
            Chunk(Directive, "5-1", Roles.Gate),
            Chunk(Directive, "5-2", Roles.Exclusion),
            Chunk(Directive, "6-2-1", Roles.Judge),
        ]);

        var group = Assert.Single(plan.ScopeGroups);
        // One numbering for all scope clauses, in the order of their ids.
        Assert.Equal(["1-2", "5-1", "5-2"], group.Gates.Select(g => g.Name.Split('/')[1]));
        Assert.Equal(["1-2", "5-1"], group.Covering.Select(g => g.Name.Split('/')[1]));
        Assert.Equal(["5-2"], group.Exclusions.Select(g => g.Name.Split('/')[1]));
        Assert.Equal(["directive-on-automated-decision-making/6-2-1/v1"], plan.Requirements.Select(r => r.Chunk.Id)); // never judged
    }

    [Fact]
    public void An_instrument_whose_only_scope_clause_is_an_exclusion_gets_a_scope_decision()
    {
        // The Policy on Service and Digital: it covers every system that its one exclusion does not catch.
        var plan = AssessmentPlan.Build(
        [
            Chunk(Policy, "6-3", Roles.Exclusion, "6.3 This policy does not apply to national security systems."),
            Chunk(Policy, "4-1-10", Roles.Judge),
        ]);

        var group = plan.GroupOf(Policy)!;
        Assert.Empty(group.Covering);
        Assert.Equal(["policy-on-service-and-digital/6-3/v1"], group.Exclusions.Select(g => g.Id));
        Assert.Null(Assert.Single(group.Instruments).Pointer);
    }

    [Fact]
    public void An_instrument_that_follows_another_follows_its_exclusions_too()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "5-1", Roles.Gate),
            Chunk(Directive, "5-2", Roles.Exclusion),
            Chunk(Assessment, "introduction", Roles.Gate,
                to: ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"]),
            Chunk(Assessment, "impact-levels", Roles.Judge),
        ]);

        var shared = plan.GroupOf(Assessment)!;
        Assert.Same(shared, plan.GroupOf(Directive));
        Assert.Equal(["directive-on-automated-decision-making/5-2/v1"], shared.Exclusions.Select(g => g.Id));
        Assert.Equal("algorithmic-impact-assessment/introduction/v1", shared.Instruments[1].Pointer!.Id);
    }

    [Fact]
    public void An_instrument_without_gates_has_no_scope_decision_and_always_applies()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Ethics, "principle-1", Roles.Judge),
            Chunk(Ethics, "application", Roles.Context),
            Chunk(Directive, "5-1", Roles.Gate),
        ]);

        Assert.Null(plan.GroupOf(Ethics));
        Assert.NotNull(plan.GroupOf(Directive));
    }

    [Fact]
    public void An_instrument_that_follows_another_shares_its_scope_decision()
    {
        var plan = AssessmentPlan.Build(
        [
            Chunk(Directive, "1-2", Roles.Gate),
            Chunk(Directive, "5-1", Roles.Gate),
            Chunk(Directive, "6-1-1", Roles.Judge),
            Chunk(Assessment, "introduction", Roles.Gate,
                to: ["directive-on-automated-decision-making/1-2", "directive-on-automated-decision-making/5-1"]),
            Chunk(Assessment, "impact-levels", Roles.Judge),
            Chunk(Policy, "6-3", Roles.Gate),
        ]);

        Assert.Equal(2, plan.ScopeGroups.Count);
        var shared = plan.GroupOf(Assessment)!;
        Assert.Same(shared, plan.GroupOf(Directive));
        Assert.Equal(["directive-on-automated-decision-making/1-2/v1", "directive-on-automated-decision-making/5-1/v1"], shared.Gates.Select(g => g.Id));
        // The owner of the gates first, then the one that follows it, with its pointer.
        Assert.Equal([Directive, Assessment], shared.Instruments.Select(i => i.Document));
        Assert.Null(shared.Instruments[0].Pointer);
        Assert.Equal("algorithmic-impact-assessment/introduction/v1", shared.Instruments[1].Pointer!.Id);
        Assert.Equal([Policy], plan.GroupOf(Policy)!.Instruments.Select(i => i.Document));
    }

    [Fact]
    public void A_gate_that_follows_a_document_out_of_scope_stops_the_plan()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPlan.Build(
        [
            Chunk(Assessment, "introduction", Roles.Gate, to: ["directive-on-automated-decision-making/5-1"]),
            Chunk(Assessment, "impact-levels", Roles.Judge),
        ]));

        Assert.Contains("directive-on-automated-decision-making/5-1", error.Message);
    }

    [Fact]
    public void Detail_attached_to_a_chunk_that_is_not_there_stops_the_plan()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPlan.Build(
        [
            Chunk(Assessment, "publishing", Roles.Attach, to: ["directive-on-automated-decision-making/6-1-1"]),
            Chunk(Assessment, "impact-levels", Roles.Judge),
        ]));

        Assert.Contains("6-1-1", error.Message);
    }

    [Fact]
    public void A_snapshot_that_mixes_chunks_with_and_without_roles_stops_the_plan()
    {
        var error = Assert.Throws<InvalidOperationException>(() => AssessmentPlan.Build(
        [
            Chunk(Directive, "6-2-1", Roles.Judge),
            new RequirementChunk("directive-on-automated-decision-making/6-2-3/v1", Directive, "6.2.3", 1, "Text.", "https://standards.invalid/6-2-3"),
        ]));

        Assert.Contains("6-2-3", error.Message);
    }

    [Fact]
    public void Two_versions_of_one_chunk_in_one_snapshot_stop_the_plan()
    {
        var second = Chunk(Directive, "6-2-1", Roles.Judge) with { Id = "directive-on-automated-decision-making/6-2-1/v2", Version = 2 };

        Assert.Throws<InvalidOperationException>(() => AssessmentPlan.Build([Chunk(Directive, "6-2-1", Roles.Judge), second]));
    }

    /// <summary>
    /// The role files of the repository, as a plan. Every chunk they name becomes a chunk with
    /// that role, so this holds the files together without the pages: every attached row finds
    /// its clause, every gate that follows finds its gates, and the counts are the design's.
    /// </summary>
    [Fact]
    public void The_repository_role_files_give_the_plan_of_the_design()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "roles");
        var chunks = new List<RequirementChunk>();
        foreach (var file in Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal))
        {
            using var json = JsonDocument.Parse(File.ReadAllText(file));
            var document = json.RootElement.GetProperty("document").GetString()!;
            foreach (var entry in json.RootElement.GetProperty("chunks").EnumerateArray())
            {
                var role = entry.GetProperty("role").GetString()!;
                if (role == Roles.Drop)
                {
                    continue; // not indexed, so never in a snapshot
                }

                var to = entry.TryGetProperty("to", out var targets) ? targets.EnumerateArray().Select(t => t.GetString()!).ToArray() : [];
                chunks.Add(Chunk(document, entry.GetProperty("name").GetString()!, role, to: to));
            }
        }

        var plan = AssessmentPlan.Build(chunks);

        Assert.True(plan.ByRole);
        Assert.Equal(381, chunks.Count);
        Assert.Equal(71, plan.Requirements.Count);
        var judged = plan.Requirements.GroupBy(r => r.Chunk.Document).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(6, judged.Count);
        Assert.Equal(3, judged["AI Strategy"]);
        Assert.Equal(14, judged[Ethics]);
        Assert.Equal(4, judged[Assessment]);
        Assert.Equal(31, judged[Directive]);
        Assert.Equal(10, judged[Policy]);
        Assert.Equal(9, judged[GenerativeGuide]);

        // Three scope decisions for six instruments: the Directive with the tool that serves
        // it, the Policy, the AI Strategy. AI ethics has no gate and always applies. The guide
        // on generative AI, the first document beside the five, has none either: it is for the
        // systems whose cards name it, and a person says so on the card.
        Assert.Equal(3, plan.ScopeGroups.Count);
        Assert.Equal([Directive, Assessment], plan.GroupOf(Directive)!.Instruments.Select(i => i.Document));
        Assert.Equal(
            ["directive-on-automated-decision-making/1-2/v1", "directive-on-automated-decision-making/5-1/v1", "directive-on-automated-decision-making/5-2/v1"],
            plan.GroupOf(Assessment)!.Gates.Select(g => g.Id));
        Assert.Equal(["policy-on-service-and-digital/6-3/v1"], plan.GroupOf(Policy)!.Gates.Select(g => g.Id));
        Assert.Equal(4, plan.GroupOf("AI Strategy")!.Gates.Count);
        Assert.Null(plan.GroupOf(Ethics));
        Assert.Null(plan.GroupOf(GenerativeGuide));

        // The guide on generative AI (11 Nov 2026): the two policy sections and the seven issues
        // are judged, and each issue is read with the introduction of the issues, which says who
        // the two lists of practices are for. Nothing of it is read with another document.
        var ofTheGuide = plan.Requirements.Where(requirement => requirement.Chunk.Document == GenerativeGuide).ToArray();
        const string Issues = "guide-on-the-use-of-generative-artificial-intelligence/guide-on-the-use-of-generative-artificial-intelligence-policy-considerations-and-best-practices-potential-issues-and-best-practices";
        Assert.Equal(7, ofTheGuide.Count(requirement => requirement.Chunk.Id.StartsWith(Issues + "-", StringComparison.Ordinal)));
        Assert.All(
            ofTheGuide.Where(requirement => requirement.Chunk.Id.StartsWith(Issues + "-", StringComparison.Ordinal)),
            requirement => Assert.Equal([Issues + "/v1"], requirement.Attached.Select(detail => detail.Id)));
        Assert.All(
            ofTheGuide.Where(requirement => !requirement.Chunk.Id.StartsWith(Issues + "-", StringComparison.Ordinal)),
            requirement => Assert.Empty(requirement.Attached));
        Assert.DoesNotContain(
            plan.Requirements.Where(requirement => requirement.Chunk.Document != GenerativeGuide).SelectMany(requirement => requirement.Attached),
            detail => detail.Document == GenerativeGuide);

        // What a person reads beside a scope clause (11 Nov 2026). For clause 5.1 of the Directive:
        // the Policy's definition of a client, which the clause uses and the Directive does not
        // define, and the sections of the Government's guide on the scope of the Directive that
        // explain an administrative decision, judgment and production. For clause 1.2: the two
        // sections on the date. For the exclusion 5.2: the three sections on production.
        var directive = plan.GroupOf(Directive)!;
        const string Client = "policy-on-service-and-digital/policy-on-service-and-digital-appendix-a-definitions-client/v1";
        const string Guide = "directive-on-automated-decision-making/guide-on-the-scope-of-the-directive-on-automated-decision-making-";
        Assert.Equal(14, directive.Attached.Count);
        Assert.Contains(Client, directive.Attached.Select(detail => detail.Id));
        Assert.All(directive.Attached.Where(detail => detail.Id != Client), detail => Assert.StartsWith(Guide, detail.Id));

        string[] ReadBeside(string clause) =>
            [.. directive.AttachedTo(directive.Gates.Single(gate => gate.Name.EndsWith("/" + clause, StringComparison.Ordinal)))
                .Select(detail => detail.Id == Client ? "client" : detail.Name[(detail.Name.IndexOf("five-key-elements-of-the-scope-", StringComparison.Ordinal) + "five-key-elements-of-the-scope-".Length)..])
                .Order(StringComparer.Ordinal)];

        Assert.Equal(
            ["developed-after-april-1-2020", "developed-after-april-1-2020-modifications-to-systems-that-have-already-been-deployed"],
            ReadBeside("1-2"));
        Assert.Equal(
            [
                "client",
                "examples-of-system-activities-that-are-in-or-out-of-scope-of-the-directive",
                "replaces-or-assists-judgment",
                "replaces-or-assists-judgment-how-to-know-if-a-system-is-an-automated-decision-system",
                "replaces-or-assists-judgment-the-directive-applies-to-more-than-just-artificial-intelligence-systems",
                "use-in-a-production-environment",
                "use-in-a-production-environment-deployment-of-systems-in-scope-of-the-directive",
                "use-in-a-production-environment-deployment-of-systems-outside-the-scope-of-the-directive",
                "use-within-an-administrative-decision-making-process",
                "use-within-an-administrative-decision-making-process-examples-of-administrative-decisions",
                "use-within-an-administrative-decision-making-process-when-the-directive-applies-in-administrative-decision-making",
                "use-within-an-administrative-decision-making-process-when-the-directive-does-not-apply-in-decision-making",
            ],
            ReadBeside("5-1"));
        Assert.Equal(
            [
                "use-in-a-production-environment",
                "use-in-a-production-environment-deployment-of-systems-in-scope-of-the-directive",
                "use-in-a-production-environment-deployment-of-systems-outside-the-scope-of-the-directive",
            ],
            ReadBeside("5-2"));

        // The guide places no requirement on a system: none of its chunks is judged, and none is
        // read with a judged requirement. What it says about which institutions are bound is
        // not beside any scope clause: a run does not decide that.
        Assert.DoesNotContain(plan.Requirements, requirement => requirement.Chunk.Id.StartsWith(Guide, StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Requirements.SelectMany(requirement => requirement.Attached), detail => detail.Id.StartsWith(Guide, StringComparison.Ordinal));
        Assert.DoesNotContain(directive.Attached, detail => detail.Name.Contains("use-by-a-department", StringComparison.Ordinal));
        Assert.Empty(plan.GroupOf(Policy)!.Attached);
        Assert.Empty(plan.GroupOf("AI Strategy")!.Attached);

        // People marked which scope clauses leave systems out: one in each of the three decisions.
        Assert.Equal(["directive-on-automated-decision-making/5-2/v1"], plan.GroupOf(Directive)!.Exclusions.Select(g => g.Id));
        Assert.Equal(2, plan.GroupOf(Directive)!.Covering.Count);
        Assert.Empty(plan.GroupOf(Policy)!.Covering);
        Assert.Equal(["policy-on-service-and-digital/6-3/v1"], plan.GroupOf(Policy)!.Exclusions.Select(g => g.Id));
        Assert.Equal(3, plan.GroupOf("AI Strategy")!.Covering.Count);
        Assert.EndsWith("the-ai-strategy-excludes", Assert.Single(plan.GroupOf("AI Strategy")!.Exclusions).Name);

        // Every attached chunk is read with at least one clause: 16 attach chunks in 27 places
        // (the four level rows and one row of Appendix C are each read with two clauses, and the
        // introduction of the seven issues of the guide on generative AI with each of the seven).
        Assert.Equal(27, plan.Requirements.Sum(r => r.Attached.Count));
        Assert.Equal(16, plan.Requirements.SelectMany(r => r.Attached).Select(c => c.Id).Distinct().Count());

        // The level check of the tool reads the four level rows of the Directive's Appendix B.
        var levels = Assert.Single(plan.Requirements, r => r.Chunk.Name.EndsWith("2-2-impact-levels"));
        Assert.Equal(4, levels.Attached.Count);
        Assert.All(levels.Attached, row => Assert.Equal(Directive, row.Document));
    }
}
