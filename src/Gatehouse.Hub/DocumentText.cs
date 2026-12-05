using System.Buffers;
using System.IO.Compression;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using UglyToad.PdfPig;
using UglyToad.PdfPig.AcroForms.Fields;
using UglyToad.PdfPig.Annotations;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using UglyToad.PdfPig.Exceptions;
using UglyToad.PdfPig.Filters;
using UglyToad.PdfPig.Logging;
using UglyToad.PdfPig.Tokens;
using UglyToad.PdfPig.Util;

namespace Gatehouse.Hub;

/// <summary>
/// The text of a Word file (.docx) or of a PDF file of a card, for the judge to read as evidence
/// (essential outcome 4D; docs/evidence-and-measures-design.md, section 4.12). A file of these
/// kinds is not text: the hub takes the text out of it. The rule of a text file holds here too.
/// The text is taken whole or not at all, and a file that is not read says why.
///
/// A file comes from outside. Nothing in it is run, no link in it is followed, and what the hub
/// unpacks is bounded. The hub also refuses a file that holds text a person who opens it does
/// not see, where the format itself says so: hidden text and tracked changes in a Word file,
/// text that is not drawn, layers, and what stands in the fields of a form in a PDF. Text that is
/// only hard to see, by its colour or its size, is not told apart from other text. The scan for
/// hidden instructions reads it like the rest, and a reviewer who holds a quote against the
/// file does not find a quote he cannot see.
///
/// What is not read, and the card says so: pictures, formulas, headers, footers and comments of
/// a Word file, and pictures and notes on a page of a PDF. A scan is pictures: it is not read.
/// </summary>
public static class DocumentText
{
    /// <summary>The most bytes one part of a file may unpack to: a part of a Word file, and a
    /// packed stream of a PDF. A file of a few kilobytes can unpack to gigabytes. The size is
    /// measured as a stream, before anything is held whole.</summary>
    public const int PartBytesAtMost = 16 * 1024 * 1024;

    /// <summary>The most bytes all the packed streams of one PDF may unpack to.</summary>
    public const int PdfBytesAtMost = 64 * 1024 * 1024;

    /// <summary>The longest row of a packed stream of a PDF that says that each of its rows was
    /// written as the difference to the row before. The library takes memory for two rows before
    /// it unpacks a byte, and with a row of no length it never ends.</summary>
    public const int RowBytesAtMost = 1024 * 1024;

    /// <summary>The most parts a Word file may hold.</summary>
    public const int PartsAtMost = 2_000;

    /// <summary>The most pages of a PDF that are read.</summary>
    public const int PagesAtMost = 200;

    /// <summary>The longest the hub waits for the text of one file.</summary>
    public static readonly TimeSpan TimeAtMost = TimeSpan.FromSeconds(20);

    /// <summary>What stands in the text where the file holds a sign or a formula that is not
    /// text: the Unicode sign for something that could not be given.</summary>
    public const char NotText = '�';

    public const string NotAWordFile = "It cannot be opened as a Word file (.docx).";

    public const string WordProtectedOrOld =
        "It cannot be opened as a Word file (.docx): it asks for a password, or it is in the older format of Word under this name.";

    public const string WordNotAsTheFormatSays = "It cannot be read as a Word file: one of its parts is not as the format says.";

    public const string WordTwice =
        "It names one of its parts twice, so two programs could show two texts. Save it again in Word, then attach it again.";

    public static string WordTooManyParts(int limit) => $"It holds more parts than Gatehouse opens ({limit}).";

    public static string PartTooLarge(int limit) => $"One of its parts unpacks to more than Gatehouse reads ({limit} bytes).";

    public const string WordHidden =
        "It holds hidden text, which a person who opens it does not see. Make the text visible or remove it, then attach the file again.";

    public const string WordTracked =
        "It holds tracked changes that were neither accepted nor rejected, so it does not say one thing. Accept or reject them, then attach the file again.";

    public const string WordOtherFormat =
        "It holds a part in another format that Word puts in when it opens the file. Save it again in Word, then attach it again.";

    public const string PdfNotAsTheFormatSays =
        "It cannot be read as a PDF file: it is damaged or not as the format says. Print it to a new PDF, then attach that.";

    public const string PdfProtected =
        "It is protected, with a password or with limits on what may be done with it. Gatehouse reads no protected PDF.";

    public static string PdfTooManyPages(int limit) => $"It has more pages than Gatehouse reads ({limit}).";

    public static string PdfUnpacksToTooMuch(int limit) => $"Together its parts unpack to more than Gatehouse reads ({limit} bytes).";

    public const string PdfPackedAnotherWay =
        "A part of it is packed in a way that Gatehouse does not unpack. Print it to a new PDF, then attach that.";

    public const string PdfLayers =
        "It has layers that can be switched off, so what a person sees can differ from what the file holds. Print it to a new PDF, then attach that.";

    public const string PdfForm =
        "It is a form with fields, and Gatehouse does not read what stands in a field. Print it to a new PDF, then attach that.";

    public const string PdfNotes =
        "It has text that was put on top of a page, as a note or a stamp, and Gatehouse does not read that. Print it to a new PDF, then attach that.";

    public const string PdfHiddenText =
        "It holds text that is not drawn on the page, as a scan with a text layer does. A person who opens it sees the picture and not that text, so it is not read.";

    public const string PdfNoText = "It holds no text. When its pages are pictures, as in a scan, Gatehouse does not read them.";

    public const string PdfLettersUnknown =
        "It holds letters whose meaning the file does not give, so its text cannot be taken out. Print it to a new PDF, then attach that.";

    public static string TookTooLong(TimeSpan limit) =>
        $"Taking the text out of it took longer than Gatehouse waits ({(int)limit.TotalSeconds} seconds).";

    /// <summary>The reading of this file asked for more memory than its reader is given
    /// (<see cref="DocumentReading.HeapBytesAtMost"/>). It is said as what it is, and not as a
    /// damaged file: the file may be just as the format says
    /// (<see cref="WhileMemoryLasts"/>).</summary>
    public const string NeedsTooMuchMemory = "It needs more memory than Gatehouse gives the reading of one file.";

    private static readonly string[] WordNamespaces =
    [
        "http://schemas.openxmlformats.org/wordprocessingml/2006/main",
        "http://purl.oclc.org/ooxml/wordprocessingml/main",
    ];

    private static readonly string[] MathNamespaces =
    [
        "http://schemas.openxmlformats.org/officeDocument/2006/math",
        "http://purl.oclc.org/ooxml/officeDocument/math",
    ];

    private const string CompatibilityNamespace = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    /// <summary>The namespaces of the content Word writes twice, once for itself and once for an
    /// older program: a text box, a group of shapes, a canvas. The hub reads Word's own version
    /// of these. Of any other content that is there twice it reads the version for an older
    /// program, which is the one a program shows that does not know the newer one.</summary>
    private static readonly string[] ChoicesThatAreRead =
    [
        "http://schemas.microsoft.com/office/word/2010/wordprocessingShape",
        "http://schemas.microsoft.com/office/word/2010/wordprocessingGroup",
        "http://schemas.microsoft.com/office/word/2010/wordprocessingCanvas",
    ];

    /// <summary>The first eight bytes of the container that an older Word file and a Word file
    /// with a password are kept in.</summary>
    private static readonly byte[] CompoundFile = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Runs the reading of one file and waits for it no longer than the limit. A reading
    /// that is not done by then is given up: the file is not read and says so. The work itself is
    /// not stopped, since nothing can stop it from outside: it ends by its own bounds.</summary>
    public static async Task<(string? Text, string? NotRead)> WithinAsync(
        Func<(string? Text, string? NotRead)> read, TimeSpan atMost, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);

        var work = Task.Run(read, CancellationToken.None);
        try
        {
            return await work.WaitAsync(atMost, cancellationToken);
        }
        catch (TimeoutException)
        {
            // What the abandoned work throws later is looked at here, so that it is nobody's surprise.
            _ = work.ContinueWith(done => _ = done.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
            return (null, TookTooLong(atMost));
        }
    }

    // ---- A Word file ----

    /// <summary>The text of a Word file, or why it is not read. The text is the body of the
    /// document with its footnotes and its endnotes after it: one line a paragraph, and no more
    /// than one empty line in a row. An empty text is given as it is: the caller says that the
    /// file holds no text.</summary>
    public static (string? Text, string? NotRead) OfWord(byte[] bytes, int charactersAtMost)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return WhileMemoryLasts(() =>
        {
            try
            {
                return (ReadWord(bytes, charactersAtMost), null);
            }
            catch (Exception problem)
            {
                return (null, ReasonOf(problem, WordNotAsTheFormatSays));
            }
        });
    }

    /// <summary>Why a file is not read, from what its reading threw. Whatever a file from
    /// outside makes the reader throw, the file is not read: a refusal says its own reason, and
    /// anything else is the reason given.</summary>
    private static string ReasonOf(Exception problem, string otherwise) => problem switch
    {
        Refused refused => refused.Reason,
        PdfDocumentEncryptedException => PdfProtected,
        _ => otherwise,
    };

    /// <summary>Runs one reading, and says that memory ran out when it did, whatever the reading
    /// came back with. The library catches that in places and goes on: it gives the packed bytes
    /// of a stream back when it had no memory to unpack them, which looks like a damaged file.
    /// What comes out of a reading that ran out of memory is not the reading of the whole
    /// file, so it is never given as one, and it is never called damage.</summary>
    public static (string? Text, string? NotRead) WhileMemoryLasts(Func<(string? Text, string? NotRead)> read)
    {
        ArgumentNullException.ThrowIfNull(read);

        using var memory = new MemoryWatch();
        (string? Text, string? NotRead) answer;
        try
        {
            answer = read();
        }
        catch (OutOfMemoryException)
        {
            return (null, NeedsTooMuchMemory);
        }

        return memory.RanOut ? (null, NeedsTooMuchMemory) : answer;
    }

    /// <summary>Knows whether memory ran out on the thread that made it, while it stands, also
    /// when the code that asked for the memory caught that and went on. It is told at the
    /// moment memory is short, so it takes none: it sets one mark.</summary>
    private sealed class MemoryWatch : IDisposable
    {
        private readonly int thread = Environment.CurrentManagedThreadId;
        private volatile bool ranOut;

        public MemoryWatch() => AppDomain.CurrentDomain.FirstChanceException += Told;

        public bool RanOut => ranOut;

        public void Dispose() => AppDomain.CurrentDomain.FirstChanceException -= Told;

        private void Told(object? sender, FirstChanceExceptionEventArgs thrown)
        {
            if (thrown.Exception is OutOfMemoryException && Environment.CurrentManagedThreadId == thread)
            {
                ranOut = true;
            }
        }
    }

    private static string ReadWord(byte[] bytes, int charactersAtMost)
    {
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        }
        catch (InvalidDataException)
        {
            throw new Refused(bytes.AsSpan().StartsWith(CompoundFile) ? WordProtectedOrOld : NotAWordFile);
        }

        using (archive)
        {
            if (archive.Entries.Count > PartsAtMost)
            {
                throw new Refused(WordTooManyParts(PartsAtMost));
            }

            // A part name counts without its case, as the format says. Two entries of one name
            // are two texts under one name: which one a program shows is its own choice.
            var parts = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                if (!parts.TryAdd(entry.FullName.Replace('\\', '/').TrimStart('/'), entry))
                {
                    throw new Refused(WordTwice);
                }
            }

            // The package says which part is the document. Word itself goes by that, not by a name.
            var main = TheOne(Related(parts, "", "officeDocument"));
            var styles = Related(parts, main, "styles").Select(part => StylesOf(Open(parts, part))).FirstOrDefault() ?? new Styles();

            var words = new Words(charactersAtMost);
            Walk(Open(parts, main), "document", words, styles);
            foreach (var kind in new[] { "footnotes", "endnotes" })
            {
                foreach (var notes in Related(parts, main, kind))
                {
                    words.Add('\n');
                    Walk(Open(parts, notes), kind, words, styles);
                }
            }

            return words.ToString();
        }
    }

    /// <summary>The parts of one kind that a part names, by the relationships beside it. The
    /// source "" is the package itself.</summary>
    private static List<string> Related(Dictionary<string, ZipArchiveEntry> parts, string source, string kind)
    {
        var slash = source.LastIndexOf('/');
        var folder = slash < 0 ? "" : source[..slash];
        var file = slash < 0 ? source : source[(slash + 1)..];
        var relationships = (folder.Length == 0 ? "" : folder + "/") + "_rels/" + file + ".rels";
        var found = new List<string>();
        if (!parts.ContainsKey(relationships))
        {
            return found;
        }

        using var reader = Open(parts, relationships);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Relationship" || reader.NamespaceURI != RelationshipsNamespace)
            {
                continue;
            }

            var type = reader.GetAttribute("Type") ?? "";
            if (type[(type.LastIndexOf('/') + 1)..] != kind || reader.GetAttribute("TargetMode") == "External")
            {
                continue;
            }

            found.Add(Resolve(folder, reader.GetAttribute("Target") ?? ""));
        }

        return found;
    }

    /// <summary>The name of the part a target means, seen from a folder of the package.</summary>
    private static string Resolve(string folder, string target)
    {
        var steps = new List<string>();
        var from = target.StartsWith('/') ? [] : folder.Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var step in from.Concat(target.Split('/', StringSplitOptions.RemoveEmptyEntries)))
        {
            if (step == "..")
            {
                if (steps.Count == 0)
                {
                    throw new Refused(WordNotAsTheFormatSays);
                }

                steps.RemoveAt(steps.Count - 1);
            }
            else if (step != ".")
            {
                steps.Add(step);
            }
        }

        return string.Join('/', steps);
    }

    private static XmlReader Open(Dictionary<string, ZipArchiveEntry> parts, string name)
    {
        if (!parts.TryGetValue(name, out var entry))
        {
            throw new Refused(WordNotAsTheFormatSays);
        }

        // No document type and nothing fetched: a part is data and names nothing the hub goes to.
        return XmlReader.Create(new Bounded(entry.Open(), PartBytesAtMost), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            CloseInput = true,
        });
    }

    /// <summary>The styles of a document that hide the text they are put on.</summary>
    private sealed class Styles
    {
        private readonly Dictionary<string, (bool Hides, string? BasedOn)> byId = new(StringComparer.Ordinal);

        /// <summary>True when the document hides text that says nothing else.</summary>
        public bool ByDefault { get; set; }

        /// <summary>The style of a paragraph that names none.</summary>
        public string? DefaultParagraph { get; set; }

        public void Add(string id, bool hides, string? basedOn) => byId[id] = (hides, basedOn);

        /// <summary>True when the style, or a style it is based on, hides text. A style that
        /// switches the hiding off again is not followed: a text that might be hidden is
        /// treated as hidden.</summary>
        public bool Hides(string? id)
        {
            for (var steps = 0; id is not null && steps < 64 && byId.TryGetValue(id, out var style); steps++)
            {
                if (style.Hides)
                {
                    return true;
                }

                id = style.BasedOn;
            }

            return false;
        }
    }

    private static Styles StylesOf(XmlReader part)
    {
        var styles = new Styles();
        using var reader = part;
        var path = new List<string>();
        string? id = null, basedOn = null;
        var hides = false;
        var isDefaultParagraph = false;

        reader.MoveToContent();
        if (!IsWord(reader) || reader.LocalName != "styles")
        {
            throw new Refused(WordNotAsTheFormatSays);
        }

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (path.Count > 0)
                {
                    if (path[^1] == "style" && path.Count == 1 && id is not null)
                    {
                        styles.Add(id, hides, basedOn);
                        if (isDefaultParagraph)
                        {
                            styles.DefaultParagraph = id;
                        }
                    }

                    path.RemoveAt(path.Count - 1);
                }

                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                continue;
            }

            var name = IsWord(reader) ? reader.LocalName : "";
            if (name == "style" && path.Count == 0)
            {
                id = reader.GetAttribute("styleId", reader.NamespaceURI);
                basedOn = null;
                hides = false;
                isDefaultParagraph = reader.GetAttribute("type", reader.NamespaceURI) == "paragraph"
                    && IsOn(reader.GetAttribute("default", reader.NamespaceURI) ?? "0");
            }
            else if (name == "basedOn" && path is ["style"])
            {
                basedOn = reader.GetAttribute("val", reader.NamespaceURI);
            }
            else if (name == "vanish" && path.Count > 0 && path[^1] == "rPr" && IsOn(reader.GetAttribute("val", reader.NamespaceURI)))
            {
                if (path[0] == "style")
                {
                    hides = true;
                }
                else if (path.Contains("rPrDefault"))
                {
                    styles.ByDefault = true;
                }
            }

            if (!reader.IsEmptyElement)
            {
                path.Add(name);
            }
            else if (name == "style" && path.Count == 0 && id is not null)
            {
                styles.Add(id, false, null);
            }
        }

        return styles;
    }

    private sealed class Paragraph
    {
        public string? Style { get; set; }
    }

    private sealed class Run
    {
        public string? Style { get; set; }

        /// <summary>What the run itself says of hiding: on, off, or nothing.</summary>
        public bool? Hidden { get; set; }
    }

    /// <summary>Reads one part that holds text: the document, the footnotes or the endnotes.</summary>
    private static void Walk(XmlReader part, string root, Words words, Styles styles)
    {
        using var reader = part;
        reader.MoveToContent();
        if (!IsWord(reader) || reader.LocalName != root)
        {
            throw new Refused(root == "document" ? NotAWordFile : WordNotAsTheFormatSays);
        }

        // The names of the elements above the place of the reader, the Word ones by their name
        // and every other as "". Beside each: whether one version of a content that is there
        // twice was read already, which is said on the element that holds the versions.
        var path = new List<string>();
        var taken = new Stack<bool>();
        var paragraphs = new Stack<Paragraph>();
        var runs = new Stack<Run>();

        while (!reader.EOF)
        {
            if (reader.NodeType == XmlNodeType.EndElement)
            {
                if (path.Count > 0)
                {
                    Leave(path[^1]);
                    path.RemoveAt(path.Count - 1);
                }

                reader.Read();
                continue;
            }

            if (reader.NodeType != XmlNodeType.Element)
            {
                reader.Read();
                continue;
            }

            var name = "";
            if (IsWord(reader))
            {
                name = reader.LocalName;
                var parent = path.Count > 0 ? path[^1] : "";
                var above = path.Count > 1 ? path[^2] : "";
                switch (name)
                {
                    case "ins" or "del" or "moveFrom" or "moveTo" or "cellIns" or "cellDel" or "cellMerge":
                        throw new Refused(WordTracked);

                    case "altChunk":
                        throw new Refused(WordOtherFormat);

                    case "t":
                        var text = reader.ReadElementContentAsString();
                        if (!IsHidden())
                        {
                            words.Add(text);
                        }
                        else if (text.Any(sign => !char.IsWhiteSpace(sign)))
                        {
                            throw new Refused(WordHidden);
                        }

                        // Hidden white space is no word, and it is not passed on either.
                        continue;

                    case "footnote" or "endnote" when parent == root
                        && reader.GetAttribute("type", reader.NamespaceURI) is "separator" or "continuationSeparator" or "continuationNotice":
                        // The line that parts the notes from the text: no words of the document.
                        reader.Skip();
                        continue;

                    case "pStyle" when parent == "pPr" && above == "p" && paragraphs.Count > 0:
                        paragraphs.Peek().Style = reader.GetAttribute("val", reader.NamespaceURI);
                        break;

                    case "rStyle" when parent == "rPr" && above == "r" && runs.Count > 0:
                        runs.Peek().Style = reader.GetAttribute("val", reader.NamespaceURI);
                        break;

                    // Hidden text is a property of a run. On the mark that ends a paragraph it
                    // hides the mark and no word, so it is not counted there. Nor is how a run
                    // looked before a tracked change of its look: the old look is not the look.
                    case "vanish" when parent == "rPr" && above == "r" && runs.Count > 0:
                        runs.Peek().Hidden = IsOn(reader.GetAttribute("val", reader.NamespaceURI));
                        break;

                    case "txbxContent":
                        // A text box stands in the middle of the paragraph it is tied to: its
                        // words begin a line of their own.
                        words.Add('\n');
                        break;

                    case "tab" or "ptab" when parent == "r":
                        words.Add('\t');
                        break;

                    case "br" or "cr" when parent == "r":
                        words.Add('\n');
                        break;

                    case "noBreakHyphen" when parent == "r":
                        words.Add('-');
                        break;

                    case "sym" when parent == "r":
                        // A sign of a symbol font: which sign it is, the font says and not the file.
                        words.Add(NotText);
                        break;

                }
            }
            else if (MathNamespaces.Contains(reader.NamespaceURI) && reader.LocalName is "oMath" or "oMathPara")
            {
                // A formula is not text: its parts in a row would read as another number.
                words.Add(NotText);
                reader.Skip();
                continue;
            }
            else if (reader.NamespaceURI == CompatibilityNamespace)
            {
                if (reader.LocalName == "AlternateContent")
                {
                    name = "mc:AlternateContent";
                }
                else if (reader.LocalName is "Choice" or "Fallback")
                {
                    if (path.Count == 0 || path[^1] != "mc:AlternateContent")
                    {
                        // A version of a content that stands by itself is nothing the format knows.
                        throw new Refused(WordNotAsTheFormatSays);
                    }

                    var read = !taken.Peek() && (reader.LocalName == "Fallback" || IsAChoiceThatIsRead(reader));
                    if (!read)
                    {
                        reader.Skip();
                        continue;
                    }

                    taken.Pop();
                    taken.Push(true);
                }
            }

            if (reader.IsEmptyElement)
            {
                if (name == "p")
                {
                    words.Add('\n');
                }
            }
            else
            {
                path.Add(name);
                Enter(name);
            }

            reader.Read();
        }

        void Enter(string element)
        {
            switch (element)
            {
                case "p":
                    paragraphs.Push(new Paragraph());
                    break;
                case "r":
                    runs.Push(new Run());
                    break;
                case "mc:AlternateContent":
                    taken.Push(false);
                    break;
            }
        }

        void Leave(string element)
        {
            switch (element)
            {
                case "p":
                    paragraphs.Pop();
                    words.Add('\n');
                    break;
                case "r":
                    runs.Pop();
                    break;
                case "mc:AlternateContent":
                    taken.Pop();
                    break;
            }
        }

        bool IsHidden()
        {
            var run = runs.Count > 0 ? runs.Peek() : null;
            if (run?.Hidden is { } said)
            {
                return said;
            }

            var paragraph = paragraphs.Count > 0 ? paragraphs.Peek().Style : null;
            return styles.ByDefault || styles.Hides(run?.Style) || styles.Hides(paragraph ?? styles.DefaultParagraph);
        }
    }

    private static bool IsAChoiceThatIsRead(XmlReader reader)
    {
        var requires = (reader.GetAttribute("Requires") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return requires.Length > 0 && requires.All(prefix => ChoicesThatAreRead.Contains(reader.LookupNamespace(prefix)));
    }

    private static bool IsWord(XmlReader reader) => WordNamespaces.Contains(reader.NamespaceURI);

    /// <summary>A property of Word that is on when it is there, unless it says that it is off.</summary>
    private static bool IsOn(string? value) => value is not ("0" or "false" or "off");

    // ---- A PDF file ----

    /// <summary>The text of a PDF file, or why it is not read. The text is what is drawn on the
    /// pages, page after page, in the order of the file. An empty text is given as it is: the
    /// caller says that the file holds no text.</summary>
    public static (string? Text, string? NotRead) OfPdf(byte[] bytes, int charactersAtMost)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        return WhileMemoryLasts(() =>
        {
            var unpacked = new Unpacked(PartBytesAtMost, PdfBytesAtMost);
            var said = new Said();
            try
            {
                var text = ReadPdf(bytes, charactersAtMost, unpacked, said);
                // A stream that could not be unpacked, or that was too large, and anything the
                // library went on without, ends the reading: a text with a hole is not the whole text.
                return (unpacked.Refusal ?? said.Refusal) is { } hole ? (null, hole) : (text, null);
            }
            catch (Exception problem)
            {
                return (null, ReasonOf(problem, PdfNotAsTheFormatSays));
            }
        });
    }

    private static string ReadPdf(byte[] bytes, int charactersAtMost, Unpacked unpacked, Said said)
    {
        // Strict: a file that is not as the format says is not mended. Two programs mend a
        // damaged file in two ways, and then they show two texts.
        using var document = PdfDocument.Open(
            bytes, new ParsingOptions { UseLenientParsing = false, FilterProvider = unpacked, Logger = said });
        if (document.IsEncrypted)
        {
            throw new Refused(PdfProtected);
        }

        // Strict as it is asked to be, the library still searches the whole file for the table
        // of its objects, and for an object that is not where the table says, and it says
        // nothing of it. So the place the file names for its table, and each place the table
        // names for an object, is held against the bytes: the thing must begin there.
        if (!TableIsWhereTheFileSays(bytes))
        {
            throw new Refused(PdfNotAsTheFormatSays);
        }

        foreach (var (reference, place) in document.Structure.CrossReferenceTable.ObjectOffsets)
        {
            if (place.Type == XrefEntryType.File && ObjectAt(bytes, place.Value1) != (reference.ObjectNumber, reference.Generation))
            {
                throw new Refused(PdfNotAsTheFormatSays);
            }
        }

        if (document.NumberOfPages > PagesAtMost)
        {
            throw new Refused(PdfTooManyPages(PagesAtMost));
        }

        if (document.Structure.Catalog.CatalogDictionary.ContainsKey(NameToken.Ocproperties))
        {
            throw new Refused(PdfLayers);
        }

        if (document.TryGetForm(out var form) && form.Fields.Any(HoldsWhatAPersonFilledIn))
        {
            throw new Refused(PdfForm);
        }

        var words = new Words(charactersAtMost);
        for (var number = 1; number <= document.NumberOfPages; number++)
        {
            var page = document.GetPage(number);
            if (page.GetAnnotations().Any(note => note.Type is AnnotationType.FreeText or AnnotationType.Stamp or AnnotationType.Watermark))
            {
                throw new Refused(PdfNotes);
            }

            // Text in a mode that draws nothing is what a scan with a text layer holds: the
            // person sees the picture, and the layer can say another thing.
            if (page.Letters.Any(letter =>
                    letter.RenderingMode is TextRenderingMode.Neither or TextRenderingMode.NeitherClip
                    && !string.IsNullOrWhiteSpace(letter.Value)))
            {
                throw new Refused(PdfHiddenText);
            }

            // The space between two words is a tab in the files of some programs: it is a space here.
            foreach (var sign in ContentOrderTextExtractor.GetText(page, new ContentOrderTextExtractor.Options
            {
                SeparateParagraphsWithDoubleNewline = true,
                ReplaceWhitespaceWithSpace = true,
            }))
            {
                // A sign the file gives no meaning for, as a bullet of a symbol font, is said as
                // a sign that is not text and not passed on as a code nobody can read.
                words.Add(IsNoText(sign) ? NotText : sign);
            }

            words.Add("\n\n");
        }

        return words.ToString();
    }

    /// <summary>The object that begins at that place of the file: its number and its
    /// generation, when the bytes there are a number, a number and the word obj with white
    /// space between them. Nothing when they are not. The place may be the end of the line
    /// before the object, and no more than that one end of a line: the print to PDF of Windows
    /// names that place for every object it writes. A program that reads from there reads the
    /// same object, since the end of a line is nothing to it.</summary>
    private static (long Number, int Generation)? ObjectAt(byte[] bytes, long place)
    {
        if (place < 0 || place >= bytes.Length)
        {
            return null;
        }

        var at = (int)place;
        if (bytes[at] == (byte)'\r')
        {
            at++;
        }

        if (at < bytes.Length && bytes[at] == (byte)'\n')
        {
            at++;
        }

        return Number() is { } number && Space() && Number() is { } generation && Space() && bytes.AsSpan(at).StartsWith("obj"u8)
            ? (number, (int)generation)
            : null;

        long? Number()
        {
            var start = at;
            long value = 0;
            while (at < bytes.Length && bytes[at] is >= (byte)'0' and <= (byte)'9' && at - start < 10)
            {
                value = (value * 10) + (bytes[at++] - '0');
            }

            return at > start ? value : null;
        }

        bool Space()
        {
            var start = at;
            while (at < bytes.Length && bytes[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or (byte)'\f' or 0)
            {
                at++;
            }

            return at > start;
        }
    }

    /// <summary>True when the place the file names at its end for the table of its objects
    /// holds one: the word xref, or the object that is the table in a file that packs it.</summary>
    private static bool TableIsWhereTheFileSays(byte[] bytes)
    {
        var end = bytes.AsSpan(Math.Max(0, bytes.Length - 2048));
        var word = end.LastIndexOf("startxref"u8);
        if (word < 0)
        {
            return false;
        }

        var after = end[(word + "startxref".Length)..].TrimStart(" \t\r\n\f\0"u8);
        long place = 0;
        var digits = 0;
        while (digits < after.Length && digits < 12 && after[digits] is >= (byte)'0' and <= (byte)'9')
        {
            place = (place * 10) + (after[digits++] - '0');
        }

        return digits > 0 && place < bytes.Length
            && (bytes.AsSpan((int)place).StartsWith("xref"u8) || ObjectAt(bytes, place) is not null);
    }

    /// <summary>What the library says while it reads. It goes on after many problems and only
    /// says so, as a warning or an error: an instruction of a page it did not know and left
    /// out, a count of pages that is not true, a letter whose meaning it had to guess. Each of
    /// those ends the reading here. What it says of a drawing, a link or a font of the machine
    /// loses no word and is let be. What it says as it goes, without a warning, is not read:
    /// it says "trying to recover" for every file that packs its table, which is no damage.</summary>
    private sealed class Said : ILog
    {
        private static readonly string[] LosesNoWord =
        [
            "Empty clipping path found",
            "ClippingExtensions.Clip()",
            "User space unit other than 1",
            "Failed finding system font by name",
            "Outlines (bookmarks) dictionary",
            "No /Dest(ination) or /A(ction) entry found",
            "TryGetExplicitDestination",
            "Missing name token as second argument to explicit destination",
            "Failed disposing the PdfDocument",
        ];

        public string? Refusal { get; private set; }

        public void Debug(string message)
        {
        }

        public void Debug(string message, Exception ex)
        {
        }

        public void Warn(string message)
        {
            if (message.StartsWith("We could not find the corresponding character", StringComparison.Ordinal))
            {
                Refusal ??= PdfLettersUnknown;
            }
            else if (!LosesNoWord.Any(start => message.StartsWith(start, StringComparison.Ordinal)))
            {
                Refusal ??= PdfNotAsTheFormatSays;
            }
        }

        public void Error(string message) => Warn(message);

        public void Error(string message, Exception ex) => Warn(message);
    }

    private static bool IsNoText(char sign) =>
        sign is >= '\uE000' and <= '\uF8FF' || (char.IsControl(sign) && sign is not ('\n' or '\r' or '\t'));

    /// <summary>The packed streams of one PDF as the library asks for them unpacked. The library
    /// unpacks a stream whole into memory, and when it cannot unpack one it goes on with the
    /// packed bytes and says nothing. So each stream is first measured here as a stream: one
    /// that is too large, or that cannot be unpacked, ends the reading of the file, and the
    /// reason is kept for the case that the library swallows the stop.</summary>
    private sealed class Unpacked(int streamAtMost, int allAtMost) : IFilterProvider
    {
        private long all;

        public string? Refusal { get; private set; }

        public IReadOnlyList<IFilter> GetFilters(DictionaryToken dictionary) => Careful(DefaultFilterProvider.Instance.GetFilters(dictionary));

        public IReadOnlyList<IFilter> GetNamedFilters(IReadOnlyList<NameToken> names) => Careful(DefaultFilterProvider.Instance.GetNamedFilters(names));

        public IReadOnlyList<IFilter> GetAllFilters() => Careful(DefaultFilterProvider.Instance.GetAllFilters());

        private IFilter[] Careful(IReadOnlyList<IFilter> filters) => [.. filters.Select(filter => new Filter(filter, this))];

        private Refused Refuse(string reason)
        {
            Refusal ??= reason;
            return new Refused(reason);
        }

        /// <summary>A stream written as letters, two for a byte or five for four bytes: what the
        /// letters stand for is counted, as the most it can be, before the library unpacks it.
        /// One letter of the second kind can stand for four bytes.</summary>
        private void MeasureLetters(Memory<byte> letters, bool fiveForFour)
        {
            long size = (letters.Length + 1) / 2;
            if (fiveForFour)
            {
                long four = letters.Span.Count((byte)'z');
                size = (four * 4) + ((((letters.Length - four) * 4) + 4) / 5);
            }

            if (size > streamAtMost)
            {
                throw Refuse(PartTooLarge(streamAtMost));
            }

            if (all + size > allAtMost)
            {
                throw Refuse(PdfUnpacksToTooMuch(allAtMost));
            }

            all += size;
        }

        /// <summary>A packed stream may say that each of its rows was written as the difference
        /// to the row before, and how long a row is. The library takes the numbers as the file
        /// gives them: with a row of no length it never ends, and for a long row it takes memory
        /// before it unpacks a byte. So the row is worked out first, from the same numbers and
        /// in the same way, and held: at least one byte, and no more than the limit.</summary>
        private void HoldTheRows(DictionaryToken stream, int index)
        {
            var parameters = DecodeParameterResolver.GetFilterParameters(stream, index);
            if (parameters.GetIntOrDefault(NameToken.Predictor, -1) <= 1)
            {
                return;
            }

            long colours = Math.Min(parameters.GetIntOrDefault(NameToken.Colors, 1), 32);
            long bits = parameters.GetIntOrDefault(NameToken.BitsPerComponent, 8);
            long columns = parameters.GetIntOrDefault(NameToken.Columns, 1);
            if (colours < 1 || columns < 1 || bits is not (1 or 2 or 4 or 8 or 16)
                || ((columns * colours * bits) + 7) / 8 > RowBytesAtMost)
            {
                throw Refuse(PdfNotAsTheFormatSays);
            }
        }

        private void Measure(Memory<byte> packed)
        {
            // As the library does: two bytes of a header, then the packed bytes.
            if (!MemoryMarshal.TryGetArray<byte>(packed, out var bytes) || bytes.Array is null || bytes.Count < 6)
            {
                throw Refuse(PdfNotAsTheFormatSays);
            }

            var buffer = ArrayPool<byte>.Shared.Rent(64 * 1024);
            try
            {
                using var deflate = new DeflateStream(
                    new MemoryStream(bytes.Array, bytes.Offset + 2, bytes.Count - 2, writable: false), CompressionMode.Decompress);
                long size = 0;
                uint low = 1, high = 0;
                for (var read = deflate.Read(buffer, 0, buffer.Length); read > 0; read = deflate.Read(buffer, 0, buffer.Length))
                {
                    size += read;
                    if (size > streamAtMost)
                    {
                        throw Refuse(PartTooLarge(streamAtMost));
                    }

                    if (all + size > allAtMost)
                    {
                        throw Refuse(PdfUnpacksToTooMuch(allAtMost));
                    }

                    // The checksum of what was unpacked (Adler-32, RFC 1950), in runs short
                    // enough that the sums do not overflow before they are reduced.
                    for (var at = 0; at < read;)
                    {
                        for (var end = Math.Min(read, at + 5552); at < end; at++)
                        {
                            low += buffer[at];
                            high += low;
                        }

                        low %= 65521;
                        high %= 65521;
                    }
                }

                // A packed stream that was cut ends without an error: the unpacker gives what
                // it has and stops. The stream says its own checksum in its last four bytes, so
                // a stream that was cut, or changed, does not end in the checksum of what came
                // out. Some programs count the end of the line into the stream, so the checksum
                // may stand up to two bytes before the end.
                var checksum = (high << 16) | low;
                var packedBytes = bytes.AsSpan();
                var whole = false;
                for (var after = 0; after <= 2 && !whole && packedBytes.Length - after >= 6; after++)
                {
                    var tail = packedBytes[^(after + 4)..^after];
                    whole = (uint)((tail[0] << 24) | (tail[1] << 16) | (tail[2] << 8) | tail[3]) == checksum;
                }

                if (!whole)
                {
                    throw Refuse(PdfNotAsTheFormatSays);
                }

                all += size;
            }
            catch (InvalidDataException)
            {
                throw Refuse(PdfNotAsTheFormatSays);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }
        }

        private sealed class Filter(IFilter inner, Unpacked owner) : IFilter
        {
            public bool IsSupported => inner.IsSupported;

            public Memory<byte> Decode(Memory<byte> input, DictionaryToken streamDictionary, IFilterProvider filterProvider, int filterIndex)
            {
                switch (inner)
                {
                    case FlateFilter:
                        owner.Measure(input);
                        owner.HoldTheRows(streamDictionary, filterIndex);
                        break;
                    case AsciiHexDecodeFilter:
                        owner.MeasureLetters(input, fiveForFour: false);
                        break;
                    case Ascii85Filter:
                        owner.MeasureLetters(input, fiveForFour: true);
                        break;
                    // Every other way is not unpacked: the two older ones, which can grow a
                    // file many times and which no program of today writes for text, and the
                    // ways of pictures, which no part that holds text is packed with.
                    default:
                        throw owner.Refuse(PdfPackedAnotherWay);
                }

                var output = inner.Decode(input, streamDictionary, filterProvider, filterIndex);
                // The library gives the packed bytes back when it could not unpack them.
                return inner is FlateFilter && output.Equals(input) ? throw owner.Refuse(PdfNotAsTheFormatSays) : output;
            }
        }
    }

    /// <summary>True for a field of a form that can hold what a person filled in. A signature
    /// and a button hold none.</summary>
    private static bool HoldsWhatAPersonFilledIn(AcroFieldBase field) => field switch
    {
        AcroNonTerminalField group => group.Children.Any(HoldsWhatAPersonFilledIn),
        _ => field.FieldType is not (AcroFieldType.Signature or AcroFieldType.PushButton),
    };

    // ---- What both use ----

    /// <summary>A file that is not read, with the reason a person reads on the card.</summary>
    private sealed class Refused(string reason) : Exception(reason)
    {
        public string Reason { get; } = reason;
    }

    /// <summary>The one part of a kind, where the format has one. With none it is no Word file,
    /// and with two the hub cannot say which one a program shows.</summary>
    private static string TheOne(List<string> found) => found.Count switch
    {
        1 => found[0],
        0 => throw new Refused(NotAWordFile),
        _ => throw new Refused(WordTwice),
    };

    /// <summary>The text as it grows, never longer than the limit. Nothing before the first sign
    /// that is not white space and nothing after the last, as a text file is trimmed, and no
    /// more than one empty line in a row. The sign that makes the text longer than the limit
    /// ends the reading: the file is too long, and no more of it is unpacked.</summary>
    private sealed class Words(int atMost)
    {
        private readonly StringBuilder text = new();
        private readonly StringBuilder space = new();
        private bool spaceIsPastTheLimit;

        public void Add(string piece)
        {
            foreach (var sign in piece)
            {
                Add(sign);
            }
        }

        public void Add(char sign)
        {
            if (sign == '\r')
            {
                return;
            }

            if (char.IsWhiteSpace(sign))
            {
                if (text.Length == 0 || (sign == '\n' && space.Length > 1 && space[^1] == '\n' && space[^2] == '\n'))
                {
                    return;
                }

                if (space.Length < atMost)
                {
                    space.Append(sign);
                }
                else
                {
                    spaceIsPastTheLimit = true;
                }

                return;
            }

            if (spaceIsPastTheLimit || text.Length + space.Length + 1 > atMost)
            {
                throw new Refused(EvidenceFiles.TooLong(atMost));
            }

            text.Append(space).Append(sign);
            space.Clear();
        }

        public override string ToString() => text.ToString();
    }

    /// <summary>A stream that gives no more than a number of bytes: a part of a Word file that
    /// unpacks to more is not read.</summary>
    private sealed class Bounded(Stream inner, int atMost) : Stream
    {
        private long given;

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => given;
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));

        public override int Read(Span<byte> buffer) => Count(inner.Read(buffer));

        private int Count(int read)
        {
            given += read;
            return given > atMost ? throw new Refused(PartTooLarge(atMost)) : read;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
