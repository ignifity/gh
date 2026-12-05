using System.Text.Json;
using Gatehouse.Standards;
using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// The role files (knowledge base design of 10 November, rules 2 and 3): a person decides, in a
/// reviewed file, which chunks an assessment judges. A wrong file must stop at load with the
/// reason, because a silent mistake here changes what every system is judged against.
/// </summary>
public class RolesTests
{
    private static readonly Manifest Manifest = Manifest.Load(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json")));

    private const string Directive = "Directive on Automated Decision-Making";
    private const string Assessment = "Algorithmic Impact Assessment";

    private static string File_(string document, params object[] chunks) =>
        JsonSerializer.Serialize(new { document, chunks });

    [Fact]
    public void A_role_file_gives_each_chunk_its_role_by_name()
    {
        var roles = Roles.Load([File_(Directive, new { name = "6-2-1", role = "judge", note = "notice" }, new { name = "1-1", role = "context" })], Manifest);

        var directive = roles.For(Directive)!;
        Assert.Equal("judge", directive["6-2-1"].Role);
        Assert.Equal("context", directive["1-1"].Role);
        Assert.Empty(directive["6-2-1"].AttachTo);
        Assert.Null(roles.For(Assessment));
        Assert.Equal([Directive], roles.Documents);
    }

    [Fact]
    public void An_attached_chunk_names_a_judged_chunk_which_may_be_in_another_document()
    {
        var roles = Roles.Load(
        [
            File_(Directive, new { name = "6-1-1", role = "judge" }),
            File_(Assessment, new { name = "publishing", role = "attach", to = new[] { "directive-on-automated-decision-making/6-1-1" } }),
        ], Manifest);

        Assert.Equal(["directive-on-automated-decision-making/6-1-1"], roles.For(Assessment)!["publishing"].AttachTo);
    }

    [Theory]
    [InlineData("judged")]
    [InlineData("")]
    [InlineData(null)]
    public void An_unknown_role_is_refused_with_the_known_ones_named(string? role)
    {
        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load([File_(Directive, new { name = "6-2-1", role })], Manifest));

        Assert.Contains("attach, context, drop, exclusion, gate, judge", error.Message);
        Assert.Contains("6-2-1", error.Message);
    }

    [Fact]
    public void A_chunk_listed_twice_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "6-2-1", role = "judge" }, new { name = "6-2-1", role = "context" })], Manifest));

        Assert.Contains("twice", error.Message);
    }

    [Fact]
    public void An_attached_chunk_with_nothing_to_attach_to_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Roles.Load([File_(Directive, new { name = "row", role = "attach" })], Manifest));
    }

    [Fact]
    public void A_target_that_is_not_a_judged_chunk_is_refused()
    {
        var missing = Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "row", role = "attach", to = new[] { "directive-on-automated-decision-making/6-9-9" } })], Manifest));
        Assert.Contains("6-9-9", missing.Message);

        Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive,
                new { name = "1-1", role = "context" },
                new { name = "row", role = "attach", to = new[] { "directive-on-automated-decision-making/1-1" } }),
        ], Manifest));
    }

    // ---- Detail attached to a scope clause (11 Nov 2026) ----

    private const string Policy = "Policy on Service and Digital";

    [Fact]
    public void An_attached_chunk_may_name_a_scope_clause_of_another_document()
    {
        // The Directive speaks of a client and does not define the word. The definition is in the Policy.
        var roles = Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }, new { name = "5-2", role = "exclusion" }),
            File_(Policy, new { name = "definitions-client", role = "attach", to = new[] { "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2" } }),
        ], Manifest);

        Assert.Equal(
            ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"],
            roles.For(Policy)!["definitions-client"].AttachTo);
    }

    [Fact]
    public void An_attached_chunk_may_name_a_judged_chunk_and_a_scope_clause_together()
    {
        var roles = Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }, new { name = "6-2-1", role = "judge" }),
            File_(Policy, new { name = "definitions-client", role = "attach", to = new[] { "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/6-2-1" } }),
        ], Manifest);

        Assert.Equal(2, roles.For(Policy)!["definitions-client"].AttachTo.Count);
    }

    [Fact]
    public void Detail_cannot_be_attached_to_a_gate_that_only_follows_another_document()
    {
        // Such a gate is a pointer. What a person reads beside the scope belongs with the clauses that decide.
        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }),
            File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1" } }),
            File_(Policy, new { name = "definitions-client", role = "attach", to = new[] { "algorithmic-impact-assessment/introduction" } }),
        ], Manifest));

        Assert.Contains("algorithmic-impact-assessment/introduction", error.Message);
        Assert.Contains("decides for itself", error.Message);
    }

    [Theory]
    [InlineData("context")]
    [InlineData("attach")]
    public void Detail_cannot_be_attached_to_a_chunk_that_is_neither_judged_nor_a_scope_clause(string role)
    {
        object target = role == "attach"
            ? new { name = "1-1", role, to = new[] { "directive-on-automated-decision-making/6-2-1" } }
            : new { name = "1-1", role };

        Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive, target, new { name = "6-2-1", role = "judge" }),
            File_(Policy, new { name = "definitions-client", role = "attach", to = new[] { "directive-on-automated-decision-making/1-1" } }),
        ], Manifest));
    }

    [Fact]
    public void Only_an_attached_chunk_or_a_gate_may_name_targets()
    {
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "6-2-1", role = "judge" }, new { name = "1-1", role = "context", to = new[] { "directive-on-automated-decision-making/6-2-1" } })], Manifest));
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "6-2-1", role = "judge" }, new { name = "6-2-2", role = "judge", to = new[] { "directive-on-automated-decision-making/6-2-1" } })], Manifest));
    }

    [Fact]
    public void A_gate_may_follow_the_gates_of_another_document()
    {
        // The Algorithmic Impact Assessment has no scope clause of its own: its scope follows the Directive's.
        var roles = Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }, new { name = "5-2", role = "gate" }),
            File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2" } }),
        ], Manifest);

        Assert.Equal(
            ["directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2"],
            roles.For(Assessment)!["introduction"].AttachTo);
        Assert.Empty(roles.For(Directive)!["5-1"].AttachTo);
    }

    [Fact]
    public void An_exclusion_is_a_scope_clause_with_a_role_of_its_own()
    {
        // People say which scope clauses leave systems out, so no model has to work that out.
        var roles = Roles.Load(
            [File_(Directive, new { name = "5-1", role = "gate" }, new { name = "5-2", role = "exclusion" })], Manifest);

        Assert.Equal(Roles.Exclusion, roles.For(Directive)!["5-2"].Role);
        Assert.True(Roles.IsScopeClause(Roles.Exclusion));
        Assert.True(Roles.IsScopeClause(Roles.Gate));
        Assert.False(Roles.IsScopeClause(Roles.Judge));
        Assert.False(Roles.IsScopeClause(null));
    }

    [Fact]
    public void An_exclusion_names_no_target()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }),
            File_(Assessment, new { name = "introduction", role = "exclusion", to = new[] { "directive-on-automated-decision-making/5-1" } }),
        ], Manifest));

        Assert.Contains("introduction", error.Message);
    }

    [Fact]
    public void A_gate_that_follows_another_document_follows_its_exclusions_too()
    {
        var roles = Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }, new { name = "5-2", role = "exclusion" }),
            File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1", "directive-on-automated-decision-making/5-2" } }),
        ], Manifest);

        Assert.Equal(2, roles.For(Assessment)!["introduction"].AttachTo.Count);
    }

    [Fact]
    public void A_gate_that_follows_something_that_is_not_a_gate_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive, new { name = "6-1-1", role = "judge" }),
            File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/6-1-1" } }),
        ], Manifest));

        Assert.Contains("introduction", error.Message);
        Assert.Contains("6-1-1", error.Message);
    }

    [Fact]
    public void A_gate_that_follows_a_chunk_that_does_not_exist_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1" } })], Manifest));
    }

    [Fact]
    public void A_gate_cannot_follow_a_gate_of_its_own_document()
    {
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "5-1", role = "gate" }, new { name = "5-2", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1" } })], Manifest));
    }

    [Fact]
    public void A_gate_cannot_follow_a_gate_that_itself_follows_another()
    {
        // No chain: who decides a document's scope is read in one step.
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
        [
            File_(Directive, new { name = "5-1", role = "gate" }),
            File_(Assessment, new { name = "introduction", role = "gate", to = new[] { "directive-on-automated-decision-making/5-1" } }),
            File_("AI ethics", new { name = "application", role = "gate", to = new[] { "algorithmic-impact-assessment/introduction" } }),
        ], Manifest));
    }

    [Fact]
    public void A_document_that_is_not_in_the_manifest_or_is_named_twice_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => Roles.Load([File_("Directive on Tea", new { name = "1", role = "judge" })], Manifest));
        Assert.Throws<InvalidOperationException>(() => Roles.Load(
            [File_(Directive, new { name = "1", role = "judge" }), File_(Directive, new { name = "2", role = "judge" })], Manifest));
        Assert.Throws<InvalidOperationException>(() => Roles.Load([JsonSerializer.Serialize(new { document = Directive, chunks = Array.Empty<object>() })], Manifest));
    }

    [Fact]
    public void A_role_file_for_a_document_the_manifest_lists_as_retired_is_refused_and_says_what_to_do()
    {
        // A retired document is not indexed, so nothing reads its roles: the file goes with it.
        var root = System.Text.Json.Nodes.JsonNode.Parse(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "fixtures", "manifest.json")))!.AsObject();
        if (root["retired"] is not System.Text.Json.Nodes.JsonArray list)
        {
            list = [];
            root["retired"] = list;
        }

        list.Add(new System.Text.Json.Nodes.JsonObject { ["name"] = "Directive on Tea", ["on"] = "2026-11-13", ["why"] = "No system uses it." });
        var retiring = Manifest.Load(root.ToJsonString());

        var error = Assert.Throws<InvalidOperationException>(() => Roles.Load([File_("Directive on Tea", new { name = "1", role = "judge" })], retiring));
        Assert.Equal(
            "A role file names the document \"Directive on Tea\", which the manifest lists as retired. Take the role file out with the document.",
            error.Message);

        // A document the manifest names nowhere keeps the reason it had.
        var unknown = Assert.Throws<InvalidOperationException>(() => Roles.Load([File_("Directive on Coffee", new { name = "1", role = "judge" })], retiring));
        Assert.Equal("A role file names the document \"Directive on Coffee\", which is not in the manifest.", unknown.Message);
    }

    /// <summary>The files in standards/roles are the ones the indexer ships with. They must load,
    /// cover the five documents of the floor, and judge something in each document they cover.
    /// A document beside the five may be in the manifest before its role file (essential outcome
    /// 4B): its first dry run lists its chunks so that a person can give each a role, and until
    /// then a publish refuses every one of them. A role file for a document the manifest does not
    /// hold is refused by the load itself.</summary>
    [Fact]
    public void The_repository_role_files_load_and_cover_the_five_documents()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "fixtures", "roles");
        var roles = Roles.Load(Directory.GetFiles(folder, "*.json").Order(StringComparer.Ordinal).Select(File.ReadAllText), Manifest);

        Assert.All(AssessmentScope.Mandatory, name => Assert.Contains(name, roles.Documents));
        Assert.All(roles.Documents, name => Assert.Contains(roles.For(name)!.Values, role => role.Role == Roles.Judge));
    }
}
