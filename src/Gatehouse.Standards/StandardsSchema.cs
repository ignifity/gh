namespace Gatehouse.Standards;

/// <summary>
/// The columns of the table of chunks that were added after the first schema, each with the
/// one statement that adds it. db/standards-schema.sql holds the same statements, word for word,
/// and a test holds the two together.
///
/// The indexer runs a statement only for a column that is missing. Until 13 November 2026 it ran
/// all four at the start of every run. A statement that changes a table needs the owner of the
/// table, also when the column is there and nothing changes. So the identity of the indexer had
/// to be one that may change the tables, for a change that was made once, on 10 November. Now an
/// identity that may only read and write rows can run the indexer on a database that is up to
/// date, and a database that is behind still says so (NpgsqlStandardsStore.EnsureSchemaAsync).
/// </summary>
public static class StandardsSchema
{
    /// <summary>The table the columns belong to.</summary>
    public const string Table = "chunks";

    /// <summary>Each added column and its statement, in the order of the schema file.</summary>
    public static readonly IReadOnlyList<(string Column, string Statement)> Additions =
    [
        ("role", "ALTER TABLE chunks ADD COLUMN IF NOT EXISTS role text;"),
        ("attach_to", "ALTER TABLE chunks ADD COLUMN IF NOT EXISTS attach_to text[] NOT NULL DEFAULT '{}';"),
        ("kind", "ALTER TABLE chunks ADD COLUMN IF NOT EXISTS kind text NOT NULL DEFAULT 'section';"),
        ("clause", "ALTER TABLE chunks ADD COLUMN IF NOT EXISTS clause text;"),
    ];

    /// <summary>The names of the added columns, which the store asks the database for.</summary>
    public static IReadOnlyList<string> Columns { get; } = Additions.Select(addition => addition.Column).ToArray();

    /// <summary>
    /// The statements to run on a table that has these columns: one for each added column that
    /// is not among them, in the order of the schema file, and none when all are there. A name
    /// of PostgreSQL that was not quoted is kept in lower case, so the names are held as they are.
    /// </summary>
    public static IReadOnlyList<string> StatementsFor(IEnumerable<string> present)
    {
        ArgumentNullException.ThrowIfNull(present);
        var there = new HashSet<string>(present, StringComparer.Ordinal);
        return Additions.Where(addition => !there.Contains(addition.Column)).Select(addition => addition.Statement).ToArray();
    }
}
