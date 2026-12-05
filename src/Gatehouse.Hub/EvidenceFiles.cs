using System.Security.Cryptography;
using System.Text;
using Gatehouse.Core;

namespace Gatehouse.Hub;

/// <summary>
/// The files of a card that the judge reads as evidence (essential outcome 4D; assessment-v15
/// on; docs/evidence-and-measures-design.md, sections 4.11 and 4.12). Until 13 November 2026
/// the hub kept every file of a card under the hash of its content and read none of them for a
/// finding. Now a prompt that has the part for files is given the text of the files that are
/// plain text, and from 15 November the text the hub takes out of a Word file and of a PDF
/// file (<see cref="DocumentText"/>). A finding names the file its quote comes from.
///
/// What is read: a file whose name ends in .md, .txt, .docx or .pdf, that the hub holds a copy
/// of, whose text can be taken, that is not empty, that is no longer than the limit for one
/// file, and that fits in the limit for one card together with the files read before it, in
/// the order of the record. The text is taken whole or not at all: a finding never rests on a
/// file that was cut. Every other file is named with the reason it was not read. Nothing is
/// silent. A results file and an attestation are read by their own desks and say so here.
///
/// The hub reads its own copy, the one the approval binds to by its hash, and holds the bytes
/// against that hash first. Nothing in a file is run. A file is text from outside, like the
/// registration: the caller scans it before a model sees it.
/// </summary>
public static class EvidenceFiles
{
    /// <summary>The longest text of one file that is read, in characters.</summary>
    public const int FileCharactersAtMost = 12_000;

    /// <summary>The most text that is read for one card, in characters. Every requirement is
    /// judged with all of it, so this is also what keeps the cost of a run in bounds.</summary>
    public const int CardCharactersAtMost = 24_000;

    /// <summary>The endings of the names of text files: the bytes are the text.</summary>
    public static readonly IReadOnlyList<string> Extensions = [".md", ".txt"];

    /// <summary>The ending of the name of a Word file. The older format (.doc) is not read.</summary>
    public const string WordExtension = ".docx";

    public const string PdfExtension = ".pdf";

    public const string NotAKindThatIsRead =
        "It is not a kind of file Gatehouse reads as evidence: it reads text files (.md, .txt), Word files (.docx) and PDF files (.pdf).";

    /// <summary>A register entry carries its files as text, so it carries text files only.</summary>
    public const string EntryFilesAreText = "A register entry carries text files only: a name that ends in .md or .txt.";

    public const string IsResultsFile = "It is a results file: the measures read it, and the judge does not.";

    public const string IsAttestation = "It is an attestation: it is the word of a person on one requirement, and the judge does not read it.";

    public const string NoCopy = "The hub holds no copy of it.";

    public const string NotUtf8 = "It is not text in UTF-8.";

    public const string NoText = "It holds no text.";

    public static string TooLong(int limit) => $"It is longer than the limit for one file ({limit} characters).";

    public static string PastTheCard(int limit) =>
        $"With this file the text read for this card would be longer than the limit for one card ({limit} characters).";

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>True when the name is the name of a text file, by its ending.</summary>
    public static bool IsTextFile(string? name) =>
        name is not null && Extensions.Any(ending => name.EndsWith(ending, StringComparison.OrdinalIgnoreCase));

    /// <summary>True when the name is the name of a Word file, by its ending.</summary>
    public static bool IsWordFile(string? name) => name is not null && name.EndsWith(WordExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the name is the name of a PDF file, by its ending.</summary>
    public static bool IsPdfFile(string? name) => name is not null && name.EndsWith(PdfExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the name is one the judge may read: a text file, a Word file or a
    /// PDF file. The name says which reader is tried. What the bytes are, the reader finds.</summary>
    public static bool IsAKindThatIsRead(string? name) => IsTextFile(name) || IsWordFile(name) || IsPdfFile(name);

    /// <summary>What the card says after "read as evidence" for a file whose text the hub took
    /// out of it: what was read of it, and what was not. Nothing for a text file, which is its
    /// text.</summary>
    public static string WhatWasRead(string? name) =>
        IsWordFile(name) ? ": its text. Its pictures, formulas, headers, footers and comments were not read"
        : IsPdfFile(name) ? ": its text. The pictures on its pages were not read"
        : "";

    /// <summary>The text of the bytes of one file, or why it is not read. used is how many
    /// characters were read for the card before this file.</summary>
    public static (string? Text, string? NotRead) TextOf(
        byte[] bytes, int used, int fileCharactersAtMost = FileCharactersAtMost, int cardCharactersAtMost = CardCharactersAtMost)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return (null, NotUtf8);
        }

        // A file of zeros or of a format that happens to decode is not text a person wrote.
        if (text.Contains('\0', StringComparison.Ordinal))
        {
            return (null, NotUtf8);
        }

        text = text.TrimStart('\uFEFF').Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Trim();
        if (text.Length == 0)
        {
            return (null, NoText);
        }

        if (text.Length > fileCharactersAtMost)
        {
            return (null, TooLong(fileCharactersAtMost));
        }

        return used + text.Length > cardCharactersAtMost ? (null, PastTheCard(cardCharactersAtMost)) : (text, null);
    }

    /// <summary>The text of one file of a card by the kind its name says, or why it is not
    /// read. For a Word file and a PDF file the text is taken out of the file, within the time
    /// the hub waits for one file, and then held to the same limits as the text of a text file.
    /// The file is read in a process of its own unless another reader is given: a file from
    /// outside can end the process that reads it (<see cref="DocumentReading"/>).</summary>
    public static async Task<(string? Text, string? NotRead)> TextOfFileAsync(
        string name, byte[] bytes, int used, CancellationToken cancellationToken,
        int fileCharactersAtMost = FileCharactersAtMost, int cardCharactersAtMost = CardCharactersAtMost,
        IDocumentReader? documents = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (IsTextFile(name))
        {
            return TextOf(bytes, used, fileCharactersAtMost, cardCharactersAtMost);
        }

        var isWord = IsWordFile(name);
        if (!isWord && !IsPdfFile(name))
        {
            return (null, NotAKindThatIsRead);
        }

        var (text, notRead) = await (documents ?? DocumentReading.InAProcessOfItsOwn).ReadAsync(isWord, bytes, fileCharactersAtMost, cancellationToken);
        if (text is null)
        {
            return (null, notRead);
        }

        if (text.Length == 0)
        {
            return (null, isWord ? NoText : DocumentText.PdfNoText);
        }

        return used + text.Length > cardCharactersAtMost ? (null, PastTheCard(cardCharactersAtMost)) : (text, null);
    }

    /// <summary>Reads the files of a card that are of a kind the judge reads. Returns the files as the record
    /// keeps them, each now saying whether it was read or why not, and the texts for the judge
    /// in the same order.</summary>
    public static async Task<(IReadOnlyList<ArtefactDoc> Artefacts, IReadOnlyList<EvidenceFileInput> Files)> ReadAsync(
        IReadOnlyList<ArtefactDoc> artefacts, IEvidenceStore evidence, CancellationToken cancellationToken,
        int fileCharactersAtMost = FileCharactersAtMost, int cardCharactersAtMost = CardCharactersAtMost,
        IDocumentReader? documents = null)
    {
        ArgumentNullException.ThrowIfNull(artefacts);
        ArgumentNullException.ThrowIfNull(evidence);

        var said = new List<ArtefactDoc>(artefacts.Count);
        var files = new List<EvidenceFileInput>();
        var used = 0;
        foreach (var artefact in artefacts)
        {
            if (ResultsFile.IsResultsFile(artefact.name))
            {
                said.Add(artefact with { read = false, notRead = IsResultsFile });
                continue;
            }

            if (AttestationFile.IsAttestationFile(artefact.name))
            {
                said.Add(artefact with { read = false, notRead = IsAttestation });
                continue;
            }

            if (!IsAKindThatIsRead(artefact.name))
            {
                said.Add(artefact with { read = false, notRead = NotAKindThatIsRead });
                continue;
            }

            if (artefact.sha256 is null)
            {
                said.Add(artefact with { read = false, notRead = NoCopy });
                continue;
            }

            var bytes = await evidence.ReadBytesAsync(ArtefactDesk.BlobName(artefact.sha256), cancellationToken);
            var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            if (hash != artefact.sha256)
            {
                throw new InvalidOperationException(
                    $"The copy of {artefact.name} in the evidence store, {ArtefactDesk.BlobName(artefact.sha256)}, has the hash {hash}. " +
                    "A copy that does not have the hash of its name is never read: compare it with the file on the card before anything else.");
            }

            var (text, notRead) = await TextOfFileAsync(artefact.name, bytes, used, cancellationToken, fileCharactersAtMost, cardCharactersAtMost, documents);
            if (text is null)
            {
                said.Add(artefact with { read = false, notRead = notRead });
                continue;
            }

            used += text.Length;
            files.Add(new EvidenceFileInput(artefact.name, artefact.sha256, text));
            said.Add(artefact with { read = true, notRead = null });
        }

        return (said, files);
    }

    /// <summary>The files of a register entry, for an evaluation run: the same rules on a text
    /// that ships with the hub. The hash is of the text in UTF-8. A file that is not read stops
    /// nothing here: the caller ends the run with the reason, since an entry is a test and a
    /// test whose file is not read tests nothing.</summary>
    public static (IReadOnlyList<EvidenceFileInput> Files, string? Problem) OfEntry(
        IReadOnlyList<(string Name, string Text)> entryFiles,
        int fileCharactersAtMost = FileCharactersAtMost, int cardCharactersAtMost = CardCharactersAtMost)
    {
        ArgumentNullException.ThrowIfNull(entryFiles);

        var files = new List<EvidenceFileInput>();
        var used = 0;
        foreach (var (name, content) in entryFiles)
        {
            if (!IsTextFile(name))
            {
                return ([], $"the file {name} of the entry is not read: {EntryFilesAreText}");
            }

            var bytes = Encoding.UTF8.GetBytes(content);
            var (text, notRead) = TextOf(bytes, used, fileCharactersAtMost, cardCharactersAtMost);
            if (text is null)
            {
                return ([], $"the file {name} of the entry is not read: {notRead}");
            }

            used += text.Length;
            files.Add(new EvidenceFileInput(name, Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(), text));
        }

        return (files, null);
    }
}
