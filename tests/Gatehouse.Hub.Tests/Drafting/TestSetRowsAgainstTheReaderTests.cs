using System.Text.RegularExpressions;
using Gatehouse.Core.Drafting;
using Gatehouse.Core.Registration;
using Gatehouse.Hub.Drafting;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The rows of the test set of the intake, held against the text the reader of the hub gives
/// (registration/test-set/README.md, section 4, which left this for a test of slice 3). Two
/// development sources are not text: 04 is a Word file and 05 is a PDF. The test of the set in
/// Python reads them the simple way. The hub drafts from what its own reader takes out, and code
/// holds each quote of a draft against that text: inside one line for the Word file, where a
/// paragraph is one line, and inside one paragraph for the PDF. So a draft that quotes the words
/// of a row must be one code can pass on that very text, or the row asks for what no draft can
/// give.
///
/// Only the two development sources are read. A failure names a row and never a word of it.
/// </summary>
public class TestSetRowsAgainstTheReaderTests
{
    // The form of a row and of its words, as scripts/registration/registration_set.py reads them
    // (ROW and WORDS): the words stand in backticks. A script test holds the two patterns here
    // against those of the script (tests/process/test_registration_hub.py): no C# test reads a
    // script, because the C# tests do not run for a change of one.
    private static readonly Regex Row = new(
        @"^\| (?<id>\d{2}-\d+) \| (?<field>\w+) \| (?<status>\w+) \| (?<words>[^|]*)\| (?<also>\w*) ?\|$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex Words = new("`([^`]+)`", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static string TestSet(params string[] path) => Path.Combine([RepoFiles.Root, "registration", "test-set", .. path]);

    /// <summary>Every row of an expected file: its id, its field, its status, and its words piece by piece.</summary>
    private static List<(string Id, string Field, string Status, string[] Pieces)> RowsOf(string number) =>
        [.. File.ReadAllLines(TestSet("expected", number + ".md"))
            .Select(line => Row.Match(line.TrimEnd()))
            .Where(row => row.Success)
            .Select(row => (
                row.Groups["id"].Value, row.Groups["field"].Value, row.Groups["status"].Value,
                Words.Matches(row.Groups["words"].Value).Select(piece => piece.Groups[1].Value).ToArray()))];

    /// <summary>The text of a source as a run of the hub takes it: by the reader of the hub, with
    /// the most characters one ask takes.</summary>
    private static async Task<string> TextOf(string file)
    {
        var bytes = await File.ReadAllBytesAsync(TestSet("sources", file));
        var isWord = file.EndsWith(".docx", StringComparison.Ordinal);
        var (text, notRead) = await DocumentReading.InThisProcess.ReadAsync(isWord, bytes, RegistrationDraftSpoke.SourceCharactersAtMost, CancellationToken.None);
        Assert.True(text is not null, $"{file}: the reader of the hub did not read it. {notRead}");
        // The reader in a run and the reader called by hand give one text.
        Assert.Equal(
            isWord
                ? DocumentText.OfWord(bytes, RegistrationDraftSpoke.SourceCharactersAtMost).Text
                : DocumentText.OfPdf(bytes, RegistrationDraftSpoke.SourceCharactersAtMost).Text,
            text);
        return text!;
    }

    // What is wrong with the rows of one source, held against the pieces of its text a quote
    // stays inside. A line names the row and what failed, and no word of the row.
    private static List<string> Wrong(string number, string text, bool wrapped)
    {
        var pieces = RegistrationDraftChecks.LinesOf(text, wrapped);
        var wrong = new List<string>();
        foreach (var (id, field, status, words) in RowsOf(number))
        {
            for (var at = 0; at < words.Length; at++)
            {
                var name = $"row {id} ({field}), words {at + 1} of {words.Length}";
                if (!WordForWord.Holds(text, words[at]))
                {
                    wrong.Add($"{name}: the text the reader gives does not hold them word for word");
                }
                else if (!pieces.Any(piece => WordForWord.Holds(piece, words[at])))
                {
                    wrong.Add($"{name}: the text holds them, but no single {(wrapped ? "paragraph" : "line")} does");
                }

                if (RegistrationDraftChecks.WordsIn(words[at]) > RegistrationDraftChecks.QuoteWords)
                {
                    wrong.Add($"{name}: they are more than {RegistrationDraftChecks.QuoteWords} words");
                }
            }

            // A row that says a fact is stated, or that a sentence is there, gives words to find.
            if (status is "stated" or "contradiction" or "listed" or "not_listed" && words.Length == 0)
            {
                wrong.Add($"row {id} ({field}): its status is {status}, and it gives no words");
            }
        }

        return wrong;
    }

    [Fact]
    public async Task Every_row_of_the_word_source_is_held_by_one_line_of_the_text_the_reader_of_the_hub_gives()
    {
        var text = await TextOf("04-card-screener-service-sheet.docx");
        var rows = RowsOf("04");

        // The file is read as the README says it is laid out: 22 fields, then the sentences.
        Assert.Equal(24, rows.Count);
        Assert.Equal(Enumerable.Range(1, 24).Select(number => "04-" + number), rows.Select(row => row.Id));
        Assert.True(rows.Sum(row => row.Pieces.Length) >= 20, "the rows of source 04 give words to hold");

        var wrong = Wrong("04", text, wrapped: false);

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public async Task Every_row_of_the_pdf_source_is_held_by_one_paragraph_of_the_text_the_reader_of_the_hub_gives()
    {
        var text = await TextOf("05-people-counter-purchase-note.pdf");
        var rows = RowsOf("05");

        Assert.Equal(23, rows.Count);
        Assert.Equal(Enumerable.Range(1, 23).Select(number => "05-" + number), rows.Select(row => row.Id));
        Assert.True(rows.Sum(row => row.Pieces.Length) >= 15, "the rows of source 05 give words to hold");

        var wrong = Wrong("05", text, wrapped: true);

        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }

    [Fact]
    public async Task The_text_of_the_pdf_source_must_be_held_as_paragraphs_because_its_lines_end_where_the_page_ends_them()
    {
        // Why the hub says wrapped for a PDF: held line by line, rows of source 05 cross a line
        // end of the page, and no draft could quote them. Held as paragraphs, none does.
        var text = await TextOf("05-people-counter-purchase-note.pdf");

        var byLine = Wrong("05", text, wrapped: false);

        Assert.NotEmpty(byLine);
        Assert.All(byLine, line => Assert.EndsWith("the text holds them, but no single line does", line));
        Assert.True(RegistrationDraftChecks.LinesOf(text).Count > RegistrationDraftChecks.LinesOf(text, wrapped: true).Count);
    }
}
