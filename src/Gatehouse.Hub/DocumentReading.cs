using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace Gatehouse.Hub;

/// <summary>Takes the text out of a Word file or a PDF file of a card, or says why not.</summary>
public interface IDocumentReader
{
    Task<(string? Text, string? NotRead)> ReadAsync(bool isWord, byte[] bytes, int charactersAtMost, CancellationToken cancellationToken);
}

/// <summary>
/// A document of a card is read in a process of its own (essential outcome 4D; spoke design,
/// decision 50).
///
/// A file of a card comes from outside, and the library that reads a PDF can be ended by one:
/// on 16 November 2026 two files of about a thousand bytes each ended the process with a stack
/// that ran over, which no code can catch. Read inside the hub, such a file ends the hub, the
/// message of its card comes again, and the hub ends again. So the hub starts itself a second
/// time for each document, with the word <see cref="Command"/>: that process reads the bytes
/// on its input, takes the text out, answers on its output and ends. Whatever the file does to
/// it, the hub reads an answer or sees that none came, and says so on the card.
///
/// The second process is given nothing of the hub: no setting, no address and no sign in. It
/// is stopped when it takes longer than the hub waits, and its memory has a limit of its own:
/// a file that needs more is not read, and says that.
/// </summary>
public static class DocumentReading
{
    /// <summary>The first word of the command line that makes this program the reader of one document.</summary>
    public const string Command = "read-document";

    /// <summary>The most memory the reader may hold for what it reads, in bytes: the limit .NET
    /// keeps for it. A file that needs more is not read, and the card says that it needs more
    /// memory (<see cref="DocumentText.NeedsTooMuchMemory"/>).
    ///
    /// The number is what the hub has room for. The reader runs beside the hub in one container
    /// of 512 megabytes. On 16 November 2026 the most the hub had held in three days was 305, and
    /// with this limit the most a reader held, over the heaviest files of a public collection,
    /// was 148. With a limit of 160 it was 219, which is more than the room.</summary>
    public const long HeapBytesAtMost = 96L * 1024 * 1024;

    /// <summary>The most bytes of an answer the hub takes: the text of one file is far below it.</summary>
    public const int AnswerBytesAtMost = 4 * 1024 * 1024;

    /// <summary>What the second process is given of the surroundings of the hub, and nothing
    /// else: where programs are found, where .NET is, and where a program may keep a file for
    /// the moment. The last two names are what Windows needs to start a program at all. No
    /// setting of the hub is among them.</summary>
    public static readonly IReadOnlyList<string> Passed = ["PATH", "DOTNET_ROOT", "TMPDIR", "TEMP", "SystemRoot"];

    public const string Stopped =
        "Gatehouse could not take the text out of it: its reader stopped on this file. Print it to a new PDF, then attach that.";

    public const string NotStarted =
        "Gatehouse could not start its reader of documents, so this file is not read. That is a fault of Gatehouse and not of the file.";

    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Reads in the process that asks. For the reader itself, and for a test of what
    /// is read: never for a file the hub was given from outside.</summary>
    public static IDocumentReader InThisProcess { get; } = new Here();

    /// <summary>Reads in a second start of this program. What the hub uses.</summary>
    public static IDocumentReader InAProcessOfItsOwn { get; } = Apart(ThisProgramAgain);

    /// <summary>Reads in a process that is started as the function says, with the command and
    /// its two words added. The time the hub waits can be given, for a test.</summary>
    public static IDocumentReader Apart(Func<ProcessStartInfo> how, TimeSpan? atMost = null)
    {
        ArgumentNullException.ThrowIfNull(how);
        return new InAnother(how, atMost ?? DocumentText.TimeAtMost);
    }

    /// <summary>How this program is started again.</summary>
    public static ProcessStartInfo ThisProgramAgain() => Again(
        Environment.ProcessPath ?? throw new InvalidOperationException("This process does not know the program it was started as."),
        Assembly.GetEntryAssembly()?.Location);

    /// <summary>How a program is started again, from the program its process runs and the
    /// file it was started from. Started as "dotnet Gatehouse.Hub.dll", the process runs
    /// dotnet and the file is the second word. Started by a name of its own, it is the first
    /// and only word.</summary>
    public static ProcessStartInfo Again(string host, string? program)
    {
        ArgumentException.ThrowIfNullOrEmpty(host);

        var start = new ProcessStartInfo(host);
        if (string.Equals(Path.GetFileNameWithoutExtension(host), "dotnet", StringComparison.OrdinalIgnoreCase))
        {
            start.ArgumentList.Add(string.IsNullOrEmpty(program)
                ? throw new InvalidOperationException("This process does not know the file it was started from.")
                : program);
        }

        return start;
    }

    /// <summary>The start of the reader for one document: the command with its two words, the
    /// three streams in the hands of the hub, and of the surroundings only what is passed, with
    /// the limit of the memory.</summary>
    public static ProcessStartInfo ForOneDocument(ProcessStartInfo start, bool isWord, int charactersAtMost)
    {
        ArgumentNullException.ThrowIfNull(start);

        start.ArgumentList.Add(Command);
        start.ArgumentList.Add(isWord ? "word" : "pdf");
        start.ArgumentList.Add(charactersAtMost.ToString(CultureInfo.InvariantCulture));
        start.UseShellExecute = false;
        start.CreateNoWindow = true;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;

        var kept = Passed
            .Select(name => (name, value: Environment.GetEnvironmentVariable(name)))
            .Where(pair => !string.IsNullOrEmpty(pair.value))
            .ToArray();
        start.Environment.Clear();
        foreach (var (name, value) in kept)
        {
            start.Environment[name] = value;
        }

        // .NET reads this number as hexadecimal.
        start.Environment["DOTNET_GCHeapHardLimit"] = "0x" + HeapBytesAtMost.ToString("X", CultureInfo.InvariantCulture);
        start.Environment["DOTNET_gcServer"] = "0";
        // The reader collects its memory on the thread that reads and on no other. With a
        // collection in the background, a file near the limit was read on one start and not on
        // the next. Without it the same file got the same answer on every start.
        start.Environment["DOTNET_gcConcurrent"] = "0";
        // No pipe for a debugger: the reader is nothing anybody attaches to.
        start.Environment["DOTNET_EnableDiagnostics"] = "0";
        return start;
    }

    /// <summary>True when the command line asks this program to be the reader of one document.</summary>
    public static bool IsAskedFor(string[] args) => args is [Command, ..];

    /// <summary>The reader itself: reads one document from the input and writes the answer to
    /// the output. Returns the code the process ends with: 0 when it answered, read or not read,
    /// and 2 when the command line is not one the hub writes.</summary>
    public static async Task<int> AnswerAsync(string[] args, Stream input, Stream output)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        if (args is not [Command, "word" or "pdf", var limit]
            || !int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out var charactersAtMost)
            || charactersAtMost < 1)
        {
            return 2;
        }

        using var all = new MemoryStream();
        await input.CopyToAsync(all);
        var bytes = all.ToArray();

        var (text, notRead) = args[1] == "word" ? DocumentText.OfWord(bytes, charactersAtMost) : DocumentText.OfPdf(bytes, charactersAtMost);
        await JsonSerializer.SerializeAsync(output, new Answer(text, notRead), Json);
        await output.FlushAsync();
        return 0;
    }

    /// <summary>What the reader writes: the text, or why the file is not read. One of the two.</summary>
    private sealed record Answer(string? Text, string? NotRead);

    private sealed class Here : IDocumentReader
    {
        public Task<(string? Text, string? NotRead)> ReadAsync(bool isWord, byte[] bytes, int charactersAtMost, CancellationToken cancellationToken) =>
            DocumentText.WithinAsync(
                () => isWord ? DocumentText.OfWord(bytes, charactersAtMost) : DocumentText.OfPdf(bytes, charactersAtMost),
                DocumentText.TimeAtMost, cancellationToken);
    }

    private sealed class InAnother(Func<ProcessStartInfo> how, TimeSpan atMost) : IDocumentReader
    {
        public async Task<(string? Text, string? NotRead)> ReadAsync(bool isWord, byte[] bytes, int charactersAtMost, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(bytes);

            Process? process;
            try
            {
                process = Process.Start(ForOneDocument(how(), isWord, charactersAtMost));
            }
            catch (Exception problem) when (problem is Win32Exception or InvalidOperationException or IOException)
            {
                return (null, NotStarted);
            }

            if (process is null)
            {
                return (null, NotStarted);
            }

            using (process)
            using (var time = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                time.CancelAfter(atMost);
                try
                {
                    // The three streams are served at once: a reader that says much on one of
                    // them while the hub waits on another would wait for ever.
                    var said = Task.Run(() => process.StandardError.BaseStream.CopyToAsync(Stream.Null, time.Token), CancellationToken.None);
                    var answered = AnswerOfAsync(process.StandardOutput.BaseStream, time.Token);
                    var given = GiveAsync(process.StandardInput.BaseStream, bytes, time.Token);
                    await Task.WhenAll(given, answered, said);
                    await process.WaitForExitAsync(time.Token);

                    var answer = await answered;
                    return process.ExitCode == 0 && answer is not null ? answer.Value : (null, Stopped);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    return (null, DocumentText.TookTooLong(atMost));
                }
                catch (IOException)
                {
                    // The reader ended while the hub wrote to it or read from it.
                    return (null, Stopped);
                }
                finally
                {
                    End(process);
                }
            }
        }

        private static async Task GiveAsync(Stream input, byte[] bytes, CancellationToken cancellationToken)
        {
            try
            {
                await input.WriteAsync(bytes, cancellationToken);
                await input.FlushAsync(cancellationToken);
            }
            catch (IOException)
            {
                // The reader ended before it had read the file: its answer, or its code, says the rest.
            }
            finally
            {
                input.Close();
            }
        }

        /// <summary>The answer of the reader, or nothing when what it wrote is no answer: too
        /// long, not the form of an answer, or both a text and a reason, or neither.</summary>
        private static async Task<(string? Text, string? NotRead)?> AnswerOfAsync(Stream output, CancellationToken cancellationToken)
        {
            using var all = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = await output.ReadAsync(buffer, cancellationToken)) > 0)
            {
                if (all.Length + read > AnswerBytesAtMost)
                {
                    // Read on to the end, so that the reader is not held, and keep nothing.
                    await output.CopyToAsync(Stream.Null, cancellationToken);
                    return null;
                }

                all.Write(buffer, 0, read);
            }

            try
            {
                var answer = JsonSerializer.Deserialize<Answer>(all.ToArray(), Json);
                return answer is null || (answer.Text is null) == (answer.NotRead is null) ? null : (answer.Text, answer.NotRead);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static void End(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (Exception problem) when (problem is InvalidOperationException or Win32Exception or NotSupportedException)
            {
                // It ended by itself in the meantime.
            }
        }
    }
}
