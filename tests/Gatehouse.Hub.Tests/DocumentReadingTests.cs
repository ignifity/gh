using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// A document of a card is read in a process of its own (spoke design, decision 50).
///
/// Two files of these tests end the process that reads them: no code can catch what they do.
/// They are given to the reader in its own process and never to <see cref="DocumentText"/>
/// here, which would end the tests. That these tests end at all is what they show.
/// </summary>
public class DocumentReadingTests
{
    private const int Limit = EvidenceFiles.FileCharactersAtMost;

    /// <summary>How the tests start the reader. In CI the hub itself is beside the tests, and it
    /// is started with the settings of the test program, which names the same runtime and holds
    /// every library the hub needs. In the workspace of a session one program holds the tests
    /// and the hub (tools/local), and that program is started again.</summary>
    public static ProcessStartInfo TheReader()
    {
        var here = AppContext.BaseDirectory;
        var hub = Path.Combine(here, "Gatehouse.Hub.dll");
        var start = new ProcessStartInfo("dotnet");
        if (!File.Exists(hub))
        {
            start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        }
        else if (File.Exists(Path.Combine(here, "Gatehouse.Hub.runtimeconfig.json")))
        {
            start.ArgumentList.Add(hub);
        }
        else
        {
            var tests = typeof(DocumentReadingTests).Assembly.GetName().Name;
            start.ArgumentList.Add("exec");
            start.ArgumentList.Add("--runtimeconfig");
            start.ArgumentList.Add(Path.Combine(here, tests + ".runtimeconfig.json"));
            start.ArgumentList.Add("--depsfile");
            start.ArgumentList.Add(Path.Combine(here, tests + ".deps.json"));
            start.ArgumentList.Add(hub);
        }

        return start;
    }

    private static IDocumentReader Apart { get; } = DocumentReading.Apart(TheReader);

    /// <summary>A reader that is a line of the shell and not the hub: it does what the line
    /// says with the file on its input. The words the hub adds to a command line come after
    /// the line, where the shell lets them be.</summary>
    private static IDocumentReader Shell(string line, TimeSpan? atMost = null) =>
        DocumentReading.Apart(() => new ProcessStartInfo("/bin/sh") { ArgumentList = { "-c", line } }, atMost);

    private static byte[] Document(string name) => File.ReadAllBytes(DocumentTextTests.Fixture(name));

    private static byte[] Latin(string text) => Encoding.Latin1.GetBytes(text);

    /// <summary>A PDF of the objects given, numbered from 1, with a true table of where each is.</summary>
    private static byte[] Pdf(params string[] objects)
    {
        var file = new StringBuilder("%PDF-1.7\n");
        var at = new List<int>();
        for (var number = 1; number <= objects.Length; number++)
        {
            at.Add(file.Length);
            file.Append(number).Append(" 0 obj\n").Append(objects[number - 1]).Append("\nendobj\n");
        }

        var table = file.Length;
        file.Append("xref\n0 ").Append(objects.Length + 1).Append("\n0000000000 65535 f \n");
        foreach (var offset in at)
        {
            file.Append(offset.ToString("D10", System.Globalization.CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        }

        file.Append("trailer\n<< /Size ").Append(objects.Length + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(table).Append("\n%%EOF\n");
        return Latin(file.ToString());
    }

    private static string Stream(string data, string more = "") => $"<< /Length {data.Length} {more}>>\nstream\n{data}\nendstream";

    /// <summary>One page with a sentence and two drawings, each of which draws the other. The
    /// table is true and every part is as the format says. The library follows the drawings
    /// until the stack of the process runs over.</summary>
    public static byte[] TwoDrawingsThatDrawEachOther() => Pdf(
        "<< /Type /Catalog /Pages 2 0 R >>",
        "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
        "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> /XObject << /X1 6 0 R >> >> /Contents 4 0 R >>",
        Stream("BT /F1 11 Tf 72 700 Td (The library reviewed the charges.) Tj ET /X1 Do"),
        "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
        Stream("/X0 Do", "/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Resources << /XObject << /X0 7 0 R >> >> "),
        Stream("/X1 Do", "/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Resources << /XObject << /X1 6 0 R >> >> "));

    /// <summary>A good PDF of the tests whose packed table says of its own lines that they are
    /// less than nothing wide. The library takes room on the stack by that width.</summary>
    public static byte[] ATableWithWidthsBelowZero()
    {
        var good = Encoding.Latin1.GetString(Document("one-sentence-with-packed-objects.pdf"));
        const string widths = "/W [ 1 2 1 ]";
        Assert.Equal(good.IndexOf(widths, StringComparison.Ordinal), good.LastIndexOf(widths, StringComparison.Ordinal));
        Assert.Contains(widths, good);
        return Latin(good.Replace(widths, "/W [-1 -9 1]", StringComparison.Ordinal));
    }

    /// <summary>A PDF that is as the format says and within every bound of the hub, and that
    /// needs more memory to read than the reader is given: one page whose content is four
    /// packed streams, each of which unpacks to fifteen megabytes of line ends, and after them
    /// one sentence. The file itself has about sixty kilobytes.</summary>
    public static byte[] AFileThatNeedsMuchMemory()
    {
        using var packed = new MemoryStream();
        using (var pack = new ZLibStream(packed, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            var lineEnds = new byte[1024 * 1024];
            Array.Fill(lineEnds, (byte)'\n');
            for (var megabyte = 0; megabyte < 15; megabyte++)
            {
                pack.Write(lineEnds);
            }
        }

        var much = Stream(Encoding.Latin1.GetString(packed.ToArray()), "/Filter /FlateDecode ");
        return Pdf(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 4 0 R >> >> /Contents [6 0 R 7 0 R 8 0 R 9 0 R 5 0 R] >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            Stream("BT /F1 11 Tf 72 700 Td (The library reviewed the charges.) Tj ET"),
            much, much, much, much);
    }

    // ---- The reader itself ----

    private static async Task<(int Code, string Said)> Answer(byte[] file, params string[] args)
    {
        using var output = new MemoryStream();
        var code = await DocumentReading.AnswerAsync(args, new MemoryStream(file), output);
        return (code, Encoding.UTF8.GetString(output.ToArray()));
    }

    [Fact]
    public async Task The_reader_answers_with_the_text_or_with_why_not_and_with_one_of_the_two()
    {
        var (code, said) = await Answer(Document("one-sentence.pdf"), "read-document", "pdf", "12000");
        Assert.Equal(0, code);
        Assert.Equal("{\"text\":\"The library reviewed the charges of the adjuster in August 2026.\",\"notRead\":null}", said);

        (code, said) = await Answer(Document("protected-with-a-password.pdf"), "read-document", "pdf", "12000");
        Assert.Equal(0, code);
        using (var answer = JsonDocument.Parse(said))
        {
            Assert.Equal(JsonValueKind.Null, answer.RootElement.GetProperty("text").ValueKind);
            Assert.Equal(DocumentText.PdfProtected, answer.RootElement.GetProperty("notRead").GetString());
        }

        // A Word file is read as a Word file because the command line says so, not for its name.
        (code, said) = await Answer(DocumentTextTests.Word(DocumentTextTests.P("Charges set: 412.")), "read-document", "word", "12000");
        Assert.Equal((0, "{\"text\":\"Charges set: 412.\",\"notRead\":null}"), (code, said));
        (code, said) = await Answer(DocumentTextTests.Word(DocumentTextTests.P("Charges set: 412.")), "read-document", "pdf", "12000");
        Assert.Equal(0, code);
        Assert.Contains(JsonSerializer.Serialize(DocumentText.PdfNotAsTheFormatSays), said);

        // The limit is the one the command line gives.
        (code, said) = await Answer(DocumentTextTests.Word(DocumentTextTests.P("Charges set: 412.")), "read-document", "word", "16");
        Assert.Equal(0, code);
        Assert.Contains(JsonSerializer.Serialize(EvidenceFiles.TooLong(16)), said);
    }

    /// <summary>The words of a command line, written with a bar between them: a word may hold a space.</summary>
    private static string[] Words(string line) => line.Length == 0 ? [] : line.Split('|');

    [Theory]
    [InlineData("")]
    [InlineData("read-document")]
    [InlineData("read-document|pdf")]
    [InlineData("read-document|slides|12000")]
    [InlineData("read-document|PDF|12000")]
    [InlineData("read-document|pdf|0")]
    [InlineData("read-document|pdf|-5")]
    [InlineData("read-document|pdf|12 000")]
    [InlineData("read-document|pdf|twelve")]
    [InlineData("read-document|pdf|12000|more")]
    [InlineData("read|pdf|12000")]
    public async Task A_command_line_the_hub_does_not_write_reads_nothing(string line)
    {
        Assert.Equal((2, ""), await Answer(Document("one-sentence.pdf"), Words(line)));
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "read-document")]
    [InlineData(true, "read-document|pdf|12000")]
    [InlineData(true, "read-document|anything")]
    [InlineData(false, "pdf|read-document")]
    [InlineData(false, "Read-Document|pdf|12000")]
    [InlineData(false, "--read-document")]
    public void Only_the_first_word_makes_the_program_the_reader(bool reader, string line)
    {
        // A hub that was started with words it does not know must not start as the reader, and
        // a reader that was started with the word must never start the hub.
        Assert.Equal(reader, DocumentReading.IsAskedFor(Words(line)));
    }

    // ---- The reader in a process of its own ----

    [Theory]
    [InlineData("training-record.docx")]
    [InlineData("review-of-suspensions-2026-third-quarter.docx")]
    [InlineData("training-record.pdf")]
    [InlineData("record-of-consultations.pdf")]
    [InlineData("one-sentence-with-packed-objects.pdf")]
    [InlineData("pictures-only.pdf")]
    [InlineData("protected-with-a-password.pdf")]
    [InlineData("with-a-layer-that-is-off.pdf")]
    [InlineData("text-that-is-not-drawn.pdf")]
    public async Task A_document_read_in_a_process_of_its_own_says_what_the_reading_in_this_one_says(string name)
    {
        var bytes = Document(name);
        var isWord = EvidenceFiles.IsWordFile(name);

        var here = await DocumentReading.InThisProcess.ReadAsync(isWord, bytes, Limit, CancellationToken.None);
        var apart = await Apart.ReadAsync(isWord, bytes, Limit, CancellationToken.None);

        Assert.Equal(here, apart);
        Assert.True(here.Text is null != here.NotRead is null);
    }

    [Fact]
    public async Task A_sign_that_is_no_text_comes_back_as_it_was_said()
    {
        // The answer crosses from one process to the other as text. A sign of a symbol font is
        // said as a mark of its own, and the mark must be the same on the other side.
        var word = DocumentTextTests.Word("<w:p><w:r><w:t>Charges </w:t><w:sym w:font=\"Wingdings\" w:char=\"F0FC\"/><w:t> set: é, ü, 412.</w:t></w:r></w:p>");

        Assert.Equal(("Charges " + DocumentText.NotText + " set: é, ü, 412.", (string?)null), await Apart.ReadAsync(true, word, Limit, CancellationToken.None));
    }

    [Fact]
    public async Task A_file_that_ends_the_process_that_reads_it_ends_the_reader_and_nothing_else()
    {
        // Each of the two ends its reader with a stack that ran over. The hub reads no answer,
        // sees how the reader ended, and says so. It is still there to say it.
        Assert.Equal(((string?)null, DocumentReading.Stopped), await Apart.ReadAsync(false, TwoDrawingsThatDrawEachOther(), Limit, CancellationToken.None));
        Assert.Equal(((string?)null, DocumentReading.Stopped), await Apart.ReadAsync(false, ATableWithWidthsBelowZero(), Limit, CancellationToken.None));

        // And the next file is read as if nothing had been.
        Assert.Equal(
            ("The library reviewed the charges of the adjuster in August 2026.", (string?)null),
            await Apart.ReadAsync(false, Document("one-sentence.pdf"), Limit, CancellationToken.None));
    }

    [Fact]
    public async Task A_file_that_needs_more_memory_than_the_reader_is_given_is_not_read_and_says_so()
    {
        var file = AFileThatNeedsMuchMemory();
        Assert.InRange(file.Length, 1_000, 100_000);

        // With the memory of the tests it is read: the file is as the format says, and within
        // every bound the hub sets on what a PDF may unpack to.
        Assert.Equal(("The library reviewed the charges.", (string?)null), DocumentText.OfPdf(file, Limit));

        // The reader has a limit of its own. It says what it lacks, and not that the file is
        // damaged. The process that asked stands, with the memory it had.
        Assert.Equal(((string?)null, DocumentText.NeedsTooMuchMemory), await Apart.ReadAsync(false, file, Limit, CancellationToken.None));
        Assert.Equal(("The library reviewed the charges of the adjuster in August 2026.", (string?)null),
            await Apart.ReadAsync(false, Document("one-sentence.pdf"), Limit, CancellationToken.None));
    }

    [Fact]
    public async Task The_files_of_a_card_are_read_in_a_process_of_its_own_when_no_reader_is_given()
    {
        // No reader is named here, so the one the hub uses is used: this program started again.
        // In the tests this program is not the hub, so what is started may not be a reader at
        // all. Either way the file that ends its reader ends something else than these tests,
        // which is the thing to show: nothing that reads a file of a card reads it in the
        // process that asks.
        var (text, notRead) = await EvidenceFiles.TextOfFileAsync("review.pdf", TwoDrawingsThatDrawEachOther(), 0, CancellationToken.None);

        Assert.Null(text);
        Assert.Equal(DocumentReading.Stopped, notRead);
    }

    [Fact]
    public async Task A_reader_that_takes_longer_than_the_hub_waits_is_stopped_and_not_only_left()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // The reader writes its own number down and then waits for a minute. The hub waits a
        // second, says that the file took too long, and the reader is gone: not left to go on.
        var mark = Path.Combine(Path.GetTempPath(), "gatehouse-reader-" + Guid.NewGuid().ToString("N"));
        try
        {
            var watch = Stopwatch.StartNew();
            var answer = await Shell($"echo $$ > {mark}; exec sleep 60", TimeSpan.FromSeconds(1)).ReadAsync(false, Document("one-sentence.pdf"), Limit, CancellationToken.None);

            Assert.Equal(((string?)null, DocumentText.TookTooLong(TimeSpan.FromSeconds(1))), answer);
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(30), "the hub did not wait for the reader to end by itself");
            var number = int.Parse(File.ReadAllText(mark).Trim(), System.Globalization.CultureInfo.InvariantCulture);
            for (var tries = 0; tries < 50 && Directory.Exists($"/proc/{number}"); tries++)
            {
                await Task.Delay(100);
            }

            Assert.False(Directory.Exists($"/proc/{number}"), "the reader is still there");
        }
        finally
        {
            File.Delete(mark);
        }
    }

    [Fact]
    public async Task A_reading_that_is_called_off_stops_the_reader_and_says_so_to_the_caller()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        using var off = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Shell("exec sleep 60").ReadAsync(false, Document("one-sentence.pdf"), Limit, off.Token));
    }

    [Fact]
    public async Task A_reader_that_cannot_be_started_is_a_fault_of_gatehouse_and_is_said_as_one()
    {
        var none = DocumentReading.Apart(() => new ProcessStartInfo(Path.Combine(Path.GetTempPath(), "no-reader-of-gatehouse-" + Guid.NewGuid().ToString("N"))));

        Assert.Equal(((string?)null, DocumentReading.NotStarted), await none.ReadAsync(false, Document("one-sentence.pdf"), Limit, CancellationToken.None));
    }

    [Theory]
    // Nothing at all.
    [InlineData("cat > /dev/null")]
    // Words that are no answer.
    [InlineData("cat > /dev/null; echo The library reviewed the charges.")]
    // The form of an answer with neither a text nor a reason, and with both.
    [InlineData("cat > /dev/null; echo '{\"text\":null,\"notRead\":null}'")]
    [InlineData("cat > /dev/null; echo '{\"text\":\"Charges set: 412.\",\"notRead\":\"It is not read.\"}'")]
    [InlineData("cat > /dev/null; echo '{}'")]
    [InlineData("cat > /dev/null; echo 'null'")]
    [InlineData("cat > /dev/null; echo '[]'")]
    // A good answer from a reader that then ends as one that failed.
    [InlineData("cat > /dev/null; echo '{\"text\":\"Charges set: 412.\",\"notRead\":null}'; exit 3")]
    // A reader that ends without reading the file it is given.
    [InlineData("exit 0")]
    [InlineData("exit 134")]
    // An answer that is longer than any text of a file can be.
    [InlineData("cat > /dev/null; printf '{\"text\":\"'; head -c 5000000 /dev/zero | tr '\\0' 'a'; printf '\",\"notRead\":null}'")]
    public async Task What_is_no_answer_is_never_taken_for_one(string line)
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // A file of ten megabytes, the most the hub keeps of one file: more than a pipe holds.
        var large = new byte[10 * 1024 * 1024];

        Assert.Equal(((string?)null, DocumentReading.Stopped), await Shell(line).ReadAsync(false, large, Limit, CancellationToken.None));
    }

    [Fact]
    public async Task A_reader_that_says_much_beside_its_answer_is_still_heard()
    {
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        // What ends a reader is written by .NET to the second output, and it can be megabytes.
        // The hub reads all three streams at once, so nobody waits on anybody.
        var loud = Shell("head -c 3000000 /dev/zero | tr '\\0' 'x' >&2; cat > /dev/null; echo '{\"text\":\"Charges set: 412.\",\"notRead\":null}'");

        Assert.Equal(("Charges set: 412.", (string?)null), await loud.ReadAsync(false, new byte[10 * 1024 * 1024], Limit, CancellationToken.None));
    }

    [Fact]
    public async Task The_reader_is_given_nothing_of_the_hub()
    {
        const string setting = "GATEHOUSE_A_SETTING_OF_THE_HUB";
        Environment.SetEnvironmentVariable(setting, "known to the hub alone");
        try
        {
            var start = DocumentReading.ForOneDocument(new ProcessStartInfo("dotnet") { ArgumentList = { "Gatehouse.Hub.dll" } }, isWord: false, 12_000);

            Assert.Equal(["Gatehouse.Hub.dll", "read-document", "pdf", "12000"], start.ArgumentList.ToArray());
            Assert.Equal(["Gatehouse.Hub.dll", "read-document", "word", "9"],
                DocumentReading.ForOneDocument(new ProcessStartInfo("dotnet") { ArgumentList = { "Gatehouse.Hub.dll" } }, isWord: true, 9).ArgumentList.ToArray());
            Assert.True(start.RedirectStandardInput && start.RedirectStandardOutput && start.RedirectStandardError && !start.UseShellExecute);

            // Of the surroundings of the hub: where programs are, and four settings of .NET. Nothing else.
            string[] limits = ["DOTNET_GCHeapHardLimit", "DOTNET_gcServer", "DOTNET_gcConcurrent", "DOTNET_EnableDiagnostics"];
            Assert.All(start.Environment.Keys, name => Assert.Contains(name, DocumentReading.Passed.Concat(limits)));
            Assert.All(limits, name => Assert.Contains(name, start.Environment.Keys));
            Assert.DoesNotContain(setting, start.Environment.Keys);
            Assert.Equal(Environment.GetEnvironmentVariable("PATH"), start.Environment["PATH"]);
            // 96 megabytes, as .NET reads it: in hexadecimal.
            Assert.Equal("0x6000000", start.Environment["DOTNET_GCHeapHardLimit"]);
            Assert.Equal(96L * 1024 * 1024, Convert.ToInt64(start.Environment["DOTNET_GCHeapHardLimit"]!, 16));
            // No collection in the background, so that the same file gets the same answer each time.
            Assert.Equal("0", start.Environment["DOTNET_gcConcurrent"]);
            Assert.Equal("0", start.Environment["DOTNET_gcServer"]);

            if (OperatingSystem.IsLinux())
            {
                // And a reader that looks for the setting does not find it.
                var looks = Shell("cat > /dev/null; printf '{\"text\":\"[%s]\",\"notRead\":null}' \"$" + setting + "\"");
                Assert.Equal(("[]", (string?)null), await looks.ReadAsync(false, [], Limit, CancellationToken.None));
            }
        }
        finally
        {
            Environment.SetEnvironmentVariable(setting, null);
        }
    }

    [Theory]
    // As the hub is started in its container: dotnet, and the file of the hub as the second word.
    [InlineData("/usr/share/dotnet/dotnet", "/app/Gatehouse.Hub.dll", "/app/Gatehouse.Hub.dll")]
    [InlineData("/usr/bin/DOTNET", "/app/Gatehouse.Hub.dll", "/app/Gatehouse.Hub.dll")]
    [InlineData("dotnet.exe", "Gatehouse.Hub.dll", "Gatehouse.Hub.dll")]
    // A program with a name of its own is started by that name, with no second word.
    [InlineData("/app/Gatehouse.Hub", "/app/Gatehouse.Hub.dll", null)]
    [InlineData("/app/dotnet-hub", "/app/Gatehouse.Hub.dll", null)]
    [InlineData("/opt/dotnet/Gatehouse.Hub", null, null)]
    public void A_program_started_through_dotnet_is_started_again_through_dotnet_with_its_file(string host, string? program, string? second)
    {
        var start = DocumentReading.Again(host, program);

        Assert.Equal(host, start.FileName);
        Assert.Equal(second is null ? [] : [second], start.ArgumentList.ToArray());
    }

    [Fact]
    public void The_program_that_is_started_again_is_this_program()
    {
        var start = DocumentReading.ThisProgramAgain();
        var expected = DocumentReading.Again(Environment.ProcessPath!, Assembly.GetEntryAssembly()!.Location);

        Assert.Equal(Environment.ProcessPath, start.FileName);
        Assert.Equal(expected.ArgumentList.ToArray(), start.ArgumentList.ToArray());
        // Through dotnet, a program that does not know its own file cannot be started again.
        Assert.Throws<InvalidOperationException>(() => DocumentReading.Again("/usr/share/dotnet/dotnet", null));
        Assert.Throws<InvalidOperationException>(() => DocumentReading.Again("/usr/share/dotnet/dotnet", ""));
    }
}
