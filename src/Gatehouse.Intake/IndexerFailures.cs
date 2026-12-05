namespace Gatehouse.Intake;

/// <summary>
/// What a run of the indexer that failed may say to its caller and on a record (13 Nov 2026).
/// The text of a failure of a library is not ours: it can hold a name, an id or an address. So
/// only three things are said. A refusal of the indexer itself, in its own words. A refusal of
/// the standards database, as its code, with its sentence only when the code is of the class
/// that is about a table, a column or a right (class 42 of SQLSTATE): such a sentence names an
/// object of the schema and no row. Anything else, as the kind of the failure and where the
/// reason is.
///
/// Until 13 November 2026 the door of the indexer answered a refusal of the database with a 500
/// and no word, and the reason was only in the log of the app. A role that may not write a
/// table is the first thing to look for after the door gets an identity of its own
/// (docs/data-control-design.md, decision 17), so the door now says it.
/// </summary>
public static class IndexerFailures
{
    /// <summary>How much of a sentence of the database is kept.</summary>
    public const int DatabaseTextCharsAtMost = 200;

    /// <summary>The code PostgreSQL gives a statement that a role has no right to run.</summary>
    public const string InsufficientPrivilege = "42501";

    private const string InTheLog = "The log of the Intake holds the reason.";

    /// <summary>
    /// A refusal of the standards database. The code is five digits or capital letters, or it is
    /// not taken as a code. The sentence is kept for class 42 only, on one line, cut short.
    /// </summary>
    public static string Database(string? sqlState, string? said)
    {
        var code = sqlState?.Trim();
        if (code is not { Length: 5 } || !code.All(letter => letter is (>= '0' and <= '9') or (>= 'A' and <= 'Z')))
        {
            return $"The standards database refused the run and gave no code. {InTheLog}";
        }

        if (!code.StartsWith("42", StringComparison.Ordinal) || string.IsNullOrWhiteSpace(said))
        {
            return $"The standards database refused the run with the code {code}. {InTheLog}";
        }

        var text = new string(said.Trim().Select(letter => char.IsControl(letter) ? ' ' : letter).ToArray());
        text = text.Length <= DatabaseTextCharsAtMost ? text : text[..DatabaseTextCharsAtMost];
        var fix = code == InsufficientPrivilege
            ? " The role the indexer signs in with lacks a right on a table of the standards (infra/deploy.md, step 18, part B)."
            : string.Empty;
        return $"The standards database refused a statement with the code {code}: {text}.{fix}";
    }

    /// <summary>A failure that is neither a refusal of the indexer nor of the database: its kind, and no word of it.</summary>
    public static string Other(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return $"The run of the indexer ended with {failure.GetType().Name}. {InTheLog}";
    }

    /// <summary>A refusal of the indexer in its own words, and any other failure by its kind.</summary>
    public static string Of(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        return failure is InvalidOperationException refusal && !string.IsNullOrWhiteSpace(refusal.Message)
            ? refusal.Message
            : Other(failure);
    }
}
