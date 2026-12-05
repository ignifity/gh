using Xunit;

namespace Gatehouse.Standards.Tests;

/// <summary>
/// The columns added to the table of chunks after the first schema. The indexer adds one only
/// when it is missing, so that an identity that may read and write rows, and may not change a
/// table, can run it on a database that is up to date. The statements are the ones of
/// db/standards-schema.sql, and these tests hold the two together.
/// </summary>
public class StandardsSchemaTests
{
    private static readonly string[] All = ["role", "attach_to", "kind", "clause"];

    [Fact]
    public void A_table_that_has_every_column_is_not_changed()
    {
        Assert.Empty(StandardsSchema.StatementsFor(All));
    }

    [Fact]
    public void A_table_that_has_more_columns_than_the_added_ones_is_not_changed()
    {
        Assert.Empty(StandardsSchema.StatementsFor([.. All, "id", "document", "body", "embedding"]));
    }

    [Fact]
    public void A_table_of_the_first_schema_gets_every_statement_in_the_order_of_the_file()
    {
        var statements = StandardsSchema.StatementsFor(["id", "document", "body"]);

        Assert.Equal(StandardsSchema.Additions.Select(addition => addition.Statement).ToArray(), statements.ToArray());
        Assert.Equal(4, statements.Count);
    }

    [Fact]
    public void Only_the_missing_columns_are_added()
    {
        var statements = StandardsSchema.StatementsFor(["role", "kind"]);

        Assert.Equal(2, statements.Count);
        Assert.Contains("attach_to", statements[0]);
        Assert.Contains("clause", statements[1]);
    }

    [Fact]
    public void One_missing_column_is_one_statement()
    {
        foreach (var missing in All)
        {
            var statements = StandardsSchema.StatementsFor(All.Where(column => column != missing));

            var statement = Assert.Single(statements);
            Assert.Contains($"ADD COLUMN IF NOT EXISTS {missing} ", statement);
        }
    }

    [Fact]
    public void A_name_is_held_as_the_database_keeps_it()
    {
        // PostgreSQL keeps a name that was not quoted in lower case, and that is what it answers.
        var statements = StandardsSchema.StatementsFor(["ROLE", "attach_to", "kind", "clause"]);

        Assert.Contains("role", Assert.Single(statements));
    }

    [Fact]
    public void The_store_asks_for_exactly_the_added_columns()
    {
        Assert.Equal(All, StandardsSchema.Columns.ToArray());
        Assert.Equal("chunks", StandardsSchema.Table);
    }

    [Fact]
    public void Each_statement_adds_its_own_column_to_the_table_and_is_harmless_when_run_twice()
    {
        foreach (var (column, statement) in StandardsSchema.Additions)
        {
            Assert.StartsWith($"ALTER TABLE {StandardsSchema.Table} ADD COLUMN IF NOT EXISTS {column} ", statement);
            Assert.EndsWith(";", statement);
            Assert.Equal(1, statement.Count(letter => letter == ';'));
        }
    }

    [Fact]
    public void The_schema_file_holds_the_same_statements_word_for_word()
    {
        var lines = SchemaLines();

        foreach (var (_, statement) in StandardsSchema.Additions)
        {
            Assert.Contains(statement, lines);
        }
    }

    [Fact]
    public void The_schema_file_changes_a_table_with_no_statement_the_indexer_does_not_know()
    {
        var known = StandardsSchema.Additions.Select(addition => addition.Statement).ToArray();

        var altering = SchemaLines().Where(line => line.StartsWith("ALTER TABLE", StringComparison.OrdinalIgnoreCase)).ToArray();

        Assert.Equal(known, altering);
    }

    [Fact]
    public void The_first_schema_of_the_file_makes_each_added_column_too()
    {
        // A new database gets the columns from CREATE TABLE, so the indexer has nothing to add.
        var text = File.ReadAllText(SchemaPath());
        var create = text[text.IndexOf("CREATE TABLE IF NOT EXISTS chunks", StringComparison.Ordinal)..];
        create = create[..create.IndexOf(");", StringComparison.Ordinal)];

        foreach (var column in All)
        {
            Assert.Contains(create.Split('\n'), line => line.TrimStart().StartsWith(column + " ", StringComparison.Ordinal));
        }
    }

    private static string[] SchemaLines() =>
        File.ReadAllLines(SchemaPath()).Select(line => line.Trim()).ToArray();

    private static string SchemaPath() => Path.Combine(RepoRoot(), "db", "standards-schema.sql");

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "db"))
                && Directory.Exists(Path.Combine(directory.FullName, "src")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root was not found above " + AppContext.BaseDirectory);
    }
}
