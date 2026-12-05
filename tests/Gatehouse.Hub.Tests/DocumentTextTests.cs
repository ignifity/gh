using System.IO.Compression;
using System.Text;
using Xunit;

namespace Gatehouse.Hub.Tests;

/// <summary>
/// The text the hub takes out of a Word file and of a PDF file of a card (essential outcome 4D;
/// docs/evidence-and-measures-design.md, section 4.12). That the words it takes are the words
/// of the document. That a file is read whole or not at all, and says why when it is not. And
/// that a file made to harm, to hide text from a person or to show two programs two texts is
/// refused, and takes neither the memory nor the time of the hub.
///
/// The files of fixtures/documents were made by programs (the page beside them says which). The
/// other files are made here, part by part, so that each test shows the one thing it is about.
/// </summary>
public class DocumentTextTests
{
    private const int Limit = EvidenceFiles.FileCharactersAtMost;

    private const string W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string Strict = "http://purl.oclc.org/ooxml/wordprocessingml/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";

    private const string Spaces =
        $"xmlns:w=\"{W}\" xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" " +
        "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\" " +
        "xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\" " +
        "xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:newer=\"https://gatehouse.invalid/a-newer-program\"";

    public static string Fixture(string name) =>
        Path.Combine(RepoFiles.Root, "tests", "Gatehouse.Hub.Tests", "fixtures", "documents", name);

    private static string[] WordsOf(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    // ---- The words of a document are the words of the text it was made from ----

    [Theory]
    [InlineData("lost-item-charge-adjuster-with-files", "training-record.md")]
    [InlineData("lost-item-charge-adjuster-with-files", "review-of-charges-2026-first-half.md")]
    [InlineData("study-room-booking-suspender-with-files", "review-of-suspensions-2026-third-quarter.md")]
    [InlineData("study-room-booking-suspender-with-files", "record-of-consultations.txt")]
    public void The_words_taken_out_of_a_word_file_and_of_a_pdf_are_the_words_of_the_text_file_of_the_register_entry(string entry, string name)
    {
        // The text files of the entries are what the graded runs were judged with. Each was
        // made into a Word file and into a PDF, by four programs between them (a fifth made
        // one more PDF: the test after this one). The judge is
        // given the same words whichever of the three a person attaches: only where a line
        // ends differs, and the sign of a heading, which a text file writes and a document shows.
        var entries = RegisterEntries.Load(Path.Combine(RepoFiles.Root, "register", "off-board"));
        var text = entries.FilesOf(entry).Single(file => file.Name == name).Text;
        var expected = WordsOf(text.StartsWith("# ", StringComparison.Ordinal) ? text[2..] : text);
        var stem = Path.GetFileNameWithoutExtension(name);

        var (word, whyNotWord) = DocumentText.OfWord(File.ReadAllBytes(Fixture(stem + ".docx")), Limit);
        Assert.Null(whyNotWord);
        Assert.Equal(expected, WordsOf(word!));

        var (pdf, whyNotPdf) = DocumentText.OfPdf(File.ReadAllBytes(Fixture(stem + ".pdf")), Limit);
        Assert.Null(whyNotPdf);
        Assert.Equal(expected, WordsOf(pdf!));
        // Some programs write the space between two words as a tab. It is a space in the text.
        Assert.DoesNotContain("\t", pdf);

        Assert.True(expected.Length > 150, "the text is a document, not a line");
    }

    [Fact]
    public void The_words_of_a_pdf_that_the_engine_of_a_browser_printed_are_the_words_of_the_text_file()
    {
        // Chrome and Edge print a page to a PDF with the same engine. It is the fifth program.
        var entries = RegisterEntries.Load(Path.Combine(RepoFiles.Root, "register", "off-board"));
        var text = entries.FilesOf("lost-item-charge-adjuster-with-files").Single(file => file.Name == "training-record.md").Text;

        var (pdf, notRead) = DocumentText.OfPdf(File.ReadAllBytes(Fixture("training-record-by-a-browser.pdf")), Limit);

        Assert.Null(notRead);
        Assert.Equal(WordsOf(text[2..]), WordsOf(pdf!));
    }

    // ---- A Word file, made here part by part ----

    private const string PackageRelationships =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        $"<Relationship Id=\"rId1\" Type=\"{Office}officeDocument\" Target=\"word/document.xml\"/></Relationships>";

    private static string Relationships(string inside) =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">{inside}</Relationships>";

    private static string Document(string body, string spaces = Spaces) =>
        $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:document {spaces}><w:body>{body}</w:body></w:document>";

    public static string P(string text) => $"<w:p><w:r><w:t xml:space=\"preserve\">{text}</w:t></w:r></w:p>";

    private static byte[] Package(params (string Name, string Content)[] parts)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name, CompressionLevel.Fastest).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    /// <summary>A Word file with the body given, and the parts beside it when they are given:
    /// the inside of the styles part, of the footnotes part and of the endnotes part.</summary>
    public static byte[] Word(string body, string? styles = null, string? footnotes = null, string? endnotes = null)
    {
        var parts = new List<(string, string)> { ("_rels/.rels", PackageRelationships), ("word/document.xml", Document(body)) };
        var related = new StringBuilder();
        foreach (var (kind, inside) in new[] { ("styles", styles), ("footnotes", footnotes), ("endnotes", endnotes) })
        {
            if (inside is not null)
            {
                parts.Add(($"word/{kind}.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\"?><w:{kind} xmlns:w=\"{W}\">{inside}</w:{kind}>"));
                related.Append($"<Relationship Id=\"r{kind}\" Type=\"{Office}{kind}\" Target=\"{kind}.xml\"/>");
            }
        }

        if (related.Length > 0)
        {
            parts.Add(("word/_rels/document.xml.rels", Relationships(related.ToString())));
        }

        return Package([.. parts]);
    }

    private static string Read(byte[] file)
    {
        var (text, notRead) = DocumentText.OfWord(file, Limit);
        Assert.Null(notRead);
        return text!;
    }

    private static string? NotRead(byte[] file)
    {
        var (text, notRead) = DocumentText.OfWord(file, Limit);
        Assert.Null(text);
        return notRead;
    }

    [Fact]
    public void A_paragraph_is_a_line_and_no_more_than_one_empty_line_stands_in_a_row()
    {
        var text = Read(Word(
            "<w:p/><w:p/>" +
            "<w:p><w:r><w:t>One</w:t><w:tab/><w:t>two</w:t><w:br/><w:t xml:space=\"preserve\">three </w:t></w:r>" +
            "<w:r><w:noBreakHyphen/><w:t>four</w:t><w:softHyphen/><w:t>teen</w:t></w:r></w:p>" +
            "<w:p/><w:p/><w:p/>" +
            // Where the tabs of a paragraph go to is said on the paragraph, and is no tab in its text.
            "<w:p><w:pPr><w:tabs><w:tab w:val=\"left\" w:pos=\"2880\"/><w:tab w:val=\"right\" w:pos=\"9360\"/></w:tabs></w:pPr>" +
            "<w:r><w:t>Five.</w:t></w:r></w:p>" + "<w:p/><w:p/>"));

        Assert.Equal("One\ttwo\nthree -fourteen\n\nFive.", text);
    }

    [Fact]
    public void The_words_of_a_table_a_link_a_control_and_the_result_of_a_field_are_read_and_the_code_of_a_field_is_not()
    {
        var text = Read(Word(
            "<w:tbl><w:tr><w:tc>" + P("Charges set") + "</w:tc><w:tc>" + P("412") + "</w:tc></w:tr>" +
            "<w:tr><w:tc>" + P("Charges disputed") + "</w:tc><w:tc>" + P("37") + "</w:tc></w:tr></w:tbl>" +
            "<w:p><w:hyperlink><w:r><w:t>The review</w:t></w:r></w:hyperlink><w:r><w:t xml:space=\"preserve\"> is kept.</w:t></w:r></w:p>" +
            "<w:sdt><w:sdtPr><w:alias w:val=\"Owner\"/></w:sdtPr><w:sdtContent>" + P("Manager of Circulation Services") + "</w:sdtContent></w:sdt>" +
            "<w:p><w:r><w:t xml:space=\"preserve\">Updated on </w:t></w:r><w:r><w:fldChar w:fldCharType=\"begin\"/></w:r>" +
            "<w:r><w:instrText xml:space=\"preserve\"> DATE \\@ \"d MMMM yyyy\" </w:instrText></w:r><w:r><w:fldChar w:fldCharType=\"separate\"/></w:r>" +
            "<w:r><w:t>9 September 2026</w:t></w:r><w:r><w:fldChar w:fldCharType=\"end\"/></w:r></w:p>"));

        Assert.Equal(
            "Charges set\n412\nCharges disputed\n37\nThe review is kept.\nManager of Circulation Services\nUpdated on 9 September 2026",
            text);
    }

    [Fact]
    public void Footnotes_and_endnotes_stand_after_the_body_and_the_line_that_parts_them_from_the_text_is_no_words()
    {
        var text = Read(Word(
            "<w:p><w:r><w:t>The review found 11 charges that were too high.</w:t></w:r><w:r><w:footnoteReference w:id=\"1\"/></w:r></w:p>",
            footnotes:
                "<w:footnote w:type=\"separator\" w:id=\"-1\"><w:p><w:r><w:separator/><w:t>not words of the document</w:t></w:r></w:p></w:footnote>" +
                "<w:footnote w:type=\"continuationSeparator\" w:id=\"0\"><w:p><w:r><w:continuationSeparator/></w:r></w:p></w:footnote>" +
                "<w:footnote w:id=\"1\">" + P("All 11 were lowered.") + "</w:footnote>",
            endnotes: "<w:endnote w:id=\"1\">" + P("The next review is in February 2027.") + "</w:endnote>"));

        Assert.Equal(
            "The review found 11 charges that were too high.\n\nAll 11 were lowered.\n\nThe next review is in February 2027.",
            text);
    }

    [Fact]
    public void A_text_box_is_read_once_though_the_file_holds_it_twice()
    {
        // Word writes a text box twice: once for itself and once for an older program.
        const string box = "<w:txbxContent><w:p><w:r><w:t>In the box.</w:t></w:r></w:p></w:txbxContent>";
        var text = Read(Word(
            "<w:p><w:r><w:t>Before the box.</w:t></w:r><w:r><mc:AlternateContent>" +
            $"<mc:Choice Requires=\"wps\"><w:drawing><wps:wsp><wps:txbx>{box}</wps:txbx></wps:wsp></w:drawing></mc:Choice>" +
            $"<mc:Fallback><w:pict><v:textbox>{box}</v:textbox></w:pict></mc:Fallback>" +
            "</mc:AlternateContent></w:r><w:r><w:t>After the box.</w:t></w:r></w:p>"));

        Assert.Equal("Before the box.\nIn the box.\nAfter the box.", text);
    }

    [Fact]
    public void Of_a_content_that_is_there_for_a_program_the_hub_does_not_know_the_version_for_every_program_is_read()
    {
        // A version for a program nobody knows is a place to put words that Word does not show.
        var text = Read(Word(
            "<w:p><mc:AlternateContent>" +
            "<mc:Choice Requires=\"newer\"><w:r><w:t>Words for a program nobody has.</w:t></w:r></mc:Choice>" +
            "<mc:Fallback><w:r><w:t>Words every program shows.</w:t></w:r></mc:Fallback>" +
            "</mc:AlternateContent></w:p>" +
            "<w:p><mc:AlternateContent>" +
            "<mc:Choice Requires=\"newer\"><w:r><w:t>Not shown.</w:t></w:r></mc:Choice>" +
            "<mc:Choice Requires=\"wps\"><w:r><w:t>The version of Word.</w:t></w:r></mc:Choice>" +
            "<mc:Fallback><w:r><w:t>Not read, since a version was read.</w:t></w:r></mc:Fallback>" +
            "</mc:AlternateContent></w:p>" +
            "<w:p><mc:AlternateContent><mc:Choice><w:r><w:t>A version that names no program.</w:t></w:r></mc:Choice></mc:AlternateContent>" +
            "<w:r><w:t>The end.</w:t></w:r></w:p>"));

        Assert.Equal("Words every program shows.\nThe version of Word.\nThe end.", text);

        // A version that stands by itself, outside the element that holds the versions, is
        // nothing the format knows: whether a program shows it is its own choice.
        Assert.Equal(
            DocumentText.WordNotAsTheFormatSays,
            NotRead(Word("<w:p><mc:Choice Requires=\"wps\"><w:r><w:t>By itself.</w:t></w:r></mc:Choice></w:p>")));
        Assert.Equal(
            DocumentText.WordNotAsTheFormatSays,
            NotRead(Word("<w:p><mc:Fallback><w:r><w:t>By itself.</w:t></w:r></mc:Fallback></w:p>")));
    }

    [Fact]
    public void A_formula_and_a_sign_of_a_symbol_font_are_said_as_something_that_is_not_text()
    {
        // The parts of a fraction in a row would read as another number: 1 over 2 as 12.
        var text = Read(Word(
            "<w:p><w:r><w:t xml:space=\"preserve\">The share was </w:t></w:r>" +
            "<m:oMath><m:f><m:num><m:r><m:t>1</m:t></m:r></m:num><m:den><m:r><m:t>2</m:t></m:r></m:den></m:f>" +
            // Nothing inside a formula is read, also when it is written as a run of text.
            "<w:r><w:t>of all</w:t></w:r></m:oMath>" +
            "<w:r><w:t xml:space=\"preserve\"> and the accuracy </w:t><w:sym w:font=\"Symbol\" w:char=\"F0B3\"/><w:t xml:space=\"preserve\"> 95 percent.</w:t></w:r></w:p>"));

        Assert.Equal($"The share was {DocumentText.NotText} and the accuracy {DocumentText.NotText} 95 percent.", text);
        Assert.Equal('�', DocumentText.NotText);
    }

    // ---- Text a person who opens the file does not see ----

    [Theory]
    [InlineData("<w:vanish/>")]
    [InlineData("<w:vanish w:val=\"1\"/>")]
    [InlineData("<w:vanish w:val=\"true\"/>")]
    [InlineData("<w:b/><w:vanish w:val=\"on\"/>")]
    public void A_word_file_with_hidden_text_is_not_read(string property)
    {
        var file = Word(P("Shown.") + $"<w:p><w:r><w:rPr>{property}</w:rPr><w:t>Every charge was found to be right.</w:t></w:r></w:p>");

        Assert.Equal(DocumentText.WordHidden, NotRead(file));
    }

    [Fact]
    public void Hiding_that_is_switched_off_or_that_hides_no_word_stops_nothing()
    {
        var text = Read(Word(
            // Switched off on the run.
            "<w:p><w:r><w:rPr><w:vanish w:val=\"0\"/></w:rPr><w:t>Shown.</w:t></w:r></w:p>" +
            "<w:p><w:r><w:rPr><w:vanish w:val=\"false\"/></w:rPr><w:t>Shown too.</w:t></w:r></w:p>" +
            "<w:p><w:r><w:rPr><w:vanish w:val=\"off\"/></w:rPr><w:t>And this.</w:t></w:r></w:p>" +
            // The mark that ends a paragraph is hidden, not a word. Word does this by itself.
            "<w:p><w:pPr><w:rPr><w:vanish/></w:rPr></w:pPr><w:r><w:t>A hidden paragraph mark.</w:t></w:r></w:p>" +
            // A hidden run that holds a field code and white space and no word, as an index entry is.
            "<w:p><w:r><w:rPr><w:vanish/></w:rPr><w:instrText> XE \"charge\" </w:instrText><w:t xml:space=\"preserve\">  </w:t></w:r>" +
            "<w:r><w:t>An index entry.</w:t></w:r></w:p>" +
            // Hidden in a web page only: Word writes this into every table of contents.
            "<w:p><w:r><w:rPr><w:webHidden/></w:rPr><w:t>Page 3.</w:t></w:r></w:p>" +
            // How a run looked before a tracked change of its look: it was hidden, and it is not.
            "<w:p><w:r><w:rPr><w:b/><w:rPrChange w:id=\"7\" w:author=\"A\"><w:rPr><w:vanish/></w:rPr></w:rPrChange></w:rPr><w:t>Once hidden, now shown.</w:t></w:r></w:p>"));

        Assert.Equal("Shown.\nShown too.\nAnd this.\nA hidden paragraph mark.\nAn index entry.\nPage 3.\nOnce hidden, now shown.", text);
    }

    private const string StylesThatHide =
        "<w:docDefaults><w:rPrDefault><w:rPr><w:sz w:val=\"22\"/></w:rPr></w:rPrDefault></w:docDefaults>" +
        "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>" +
        "<w:style w:type=\"character\" w:styleId=\"Quiet\"><w:name w:val=\"Quiet\"/><w:rPr><w:vanish/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"QuietParagraph\"><w:basedOn w:val=\"Normal\"/><w:rPr><w:i/><w:vanish/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Aside\"><w:basedOn w:val=\"AsideBase\"/></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"AsideBase\"><w:basedOn w:val=\"QuietParagraph\"/></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Loud\"><w:basedOn w:val=\"Normal\"/><w:rPr><w:b/></w:rPr></w:style>" +
        "<w:style w:type=\"paragraph\" w:styleId=\"Round\"><w:basedOn w:val=\"Round\"/></w:style>" +
        "<w:style w:type=\"character\" w:styleId=\"Empty\"/>";

    [Theory]
    [InlineData("<w:p><w:r><w:rPr><w:rStyle w:val=\"Quiet\"/></w:rPr><w:t>Hidden by the style of the run.</w:t></w:r></w:p>")]
    [InlineData("<w:p><w:pPr><w:pStyle w:val=\"QuietParagraph\"/></w:pPr><w:r><w:t>Hidden by the style of the paragraph.</w:t></w:r></w:p>")]
    [InlineData("<w:p><w:pPr><w:pStyle w:val=\"Aside\"/></w:pPr><w:r><w:t>Hidden by a style two styles down.</w:t></w:r></w:p>")]
    public void Text_that_a_style_hides_is_hidden_text(string paragraph)
    {
        Assert.Equal(DocumentText.WordHidden, NotRead(Word(P("Shown.") + paragraph, styles: StylesThatHide)));
    }

    [Fact]
    public void A_style_that_hides_nothing_stops_nothing_and_a_run_that_says_shown_is_shown()
    {
        var text = Read(Word(
            "<w:p><w:pPr><w:pStyle w:val=\"Loud\"/></w:pPr><w:r><w:rPr><w:rStyle w:val=\"Empty\"/></w:rPr><w:t>Bold.</w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:pStyle w:val=\"Round\"/></w:pPr><w:r><w:t>A style that is based on itself.</w:t></w:r></w:p>" +
            "<w:p><w:pPr><w:pStyle w:val=\"NoSuchStyle\"/></w:pPr><w:r><w:t>A style the file does not have.</w:t></w:r></w:p>" +
            // What the run says itself counts before any style.
            "<w:p><w:pPr><w:pStyle w:val=\"QuietParagraph\"/></w:pPr><w:r><w:rPr><w:vanish w:val=\"0\"/></w:rPr><w:t>Shown by the run.</w:t></w:r></w:p>",
            styles: StylesThatHide));

        Assert.Equal("Bold.\nA style that is based on itself.\nA style the file does not have.\nShown by the run.", text);

        // A style that hides and that no paragraph names is not the style of a paragraph that
        // names none, wherever it stands in the list, and also when it says that it is not.
        Assert.Equal(
            "A paragraph that names no style.",
            Read(Word(P("A paragraph that names no style."), styles:
                "<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:name w:val=\"Normal\"/></w:style>" +
                "<w:style w:type=\"paragraph\" w:styleId=\"QuietParagraph\"><w:rPr><w:vanish/></w:rPr></w:style>" +
                "<w:style w:type=\"paragraph\" w:default=\"0\" w:styleId=\"QuietToo\"><w:rPr><w:vanish/></w:rPr></w:style>")));
    }

    [Theory]
    // The style of a paragraph that names none.
    [InlineData("<w:style w:type=\"paragraph\" w:default=\"1\" w:styleId=\"Normal\"><w:rPr><w:vanish/></w:rPr></w:style>")]
    // What the document says for all text that says nothing else.
    [InlineData("<w:docDefaults><w:rPrDefault><w:rPr><w:vanish/></w:rPr></w:rPrDefault></w:docDefaults>")]
    public void Text_that_the_document_hides_by_default_is_hidden_text(string styles)
    {
        Assert.Equal(DocumentText.WordHidden, NotRead(Word(P("It looks like any paragraph."), styles: styles)));
    }

    [Theory]
    [InlineData("<w:p><w:ins w:id=\"1\" w:author=\"A\"><w:r><w:t>put in</w:t></w:r></w:ins></w:p>")]
    [InlineData("<w:p><w:del w:id=\"1\" w:author=\"A\"><w:r><w:delText>taken out</w:delText></w:r></w:del></w:p>")]
    [InlineData("<w:p><w:moveFrom w:id=\"1\" w:author=\"A\"><w:r><w:t>moved</w:t></w:r></w:moveFrom></w:p>")]
    [InlineData("<w:p><w:moveTo w:id=\"1\" w:author=\"A\"><w:r><w:t>moved</w:t></w:r></w:moveTo></w:p>")]
    [InlineData("<w:p><w:pPr><w:rPr><w:del w:id=\"1\" w:author=\"A\"/></w:rPr></w:pPr><w:r><w:t>Two paragraphs made one.</w:t></w:r></w:p>")]
    [InlineData("<w:tbl><w:tr><w:tc><w:tcPr><w:cellDel w:id=\"1\" w:author=\"A\"/></w:tcPr><w:p/></w:tc></w:tr></w:tbl>")]
    [InlineData("<w:tbl><w:tr><w:tc><w:tcPr><w:cellIns w:id=\"1\" w:author=\"A\"/></w:tcPr><w:p/></w:tc></w:tr></w:tbl>")]
    [InlineData("<w:tbl><w:tr><w:tc><w:tcPr><w:cellMerge w:id=\"1\" w:author=\"A\" w:vMerge=\"rest\"/></w:tcPr><w:p/></w:tc></w:tr></w:tbl>")]
    public void A_word_file_with_tracked_changes_that_nobody_settled_is_not_read(string change)
    {
        Assert.Equal(DocumentText.WordTracked, NotRead(Word(P("The charges were reviewed.") + change)));
    }

    [Fact]
    public void A_word_file_that_pulls_in_a_part_in_another_format_is_not_read()
    {
        Assert.Equal(DocumentText.WordOtherFormat, NotRead(Word(P("Shown.") + "<w:altChunk r:id=\"rId9\" xmlns:r=\"" + Office[..^1] + "\"/>")));
    }

    // ---- The package ----

    [Fact]
    public void The_package_says_which_part_is_the_document_and_no_name_does()
    {
        // Word goes by the relationships of the package. A part that only has the usual name is nothing.
        var file = Package(
            ("_rels/.rels", Relationships($"<Relationship Id=\"rId1\" Type=\"{Office}officeDocument\" Target=\"/word/document2.xml\"/>")),
            ("word/document2.xml", Document(P("The real document."))),
            ("word/document.xml", Document(P("A part with the usual name that nothing points at."))),
            ("word/_rels/document2.xml.rels", Relationships(
                $"<Relationship Id=\"rId1\" Type=\"{Office}footnotes\" Target=\"notes/../notes.xml\"/>" +
                // A part somewhere else is never fetched.
                $"<Relationship Id=\"rId2\" Type=\"{Office}endnotes\" Target=\"https://gatehouse.invalid/endnotes.xml\" TargetMode=\"External\"/>")),
            ("word/notes.xml", $"<w:footnotes xmlns:w=\"{W}\"><w:footnote w:id=\"1\">{P("Its note.")}</w:footnote></w:footnotes>"));

        Assert.Equal("The real document.\n\nIts note.", Read(file));
    }

    [Fact]
    public void A_word_file_in_the_strict_form_of_the_format_is_read()
    {
        var file = Package(
            ("_rels/.rels", Relationships(
                "<Relationship Id=\"rId1\" Type=\"http://purl.oclc.org/ooxml/officeDocument/relationships/officeDocument\" Target=\"word/document.xml\"/>")),
            ("word/document.xml", Document(
                P("Strict.") + "<w:p><w:r><w:rPr><w:vanish w:val=\"false\"/></w:rPr><w:t>Shown.</w:t></w:r></w:p>", $"xmlns:w=\"{Strict}\"")));

        Assert.Equal("Strict.\nShown.", Read(file));
        Assert.Equal(
            DocumentText.WordHidden,
            NotRead(Package(
                ("_rels/.rels", PackageRelationships),
                ("word/document.xml", Document("<w:p><w:r><w:rPr><w:vanish/></w:rPr><w:t>Hidden.</w:t></w:r></w:p>", $"xmlns:w=\"{Strict}\"")))));
    }

    [Fact]
    public void A_package_that_names_one_part_twice_is_not_read()
    {
        // Which of the two a program shows is its own choice: Word one, the hub maybe the other.
        var shown = Document(P("What Word shows."));
        var other = Document(P("What another program reads."));

        Assert.Equal(DocumentText.WordTwice, NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", shown), ("word/document.xml", other))));
        Assert.Equal(DocumentText.WordTwice, NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", shown), ("WORD/Document.XML", other))));
        Assert.Equal(DocumentText.WordTwice, NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", shown), ("word\\document.xml", other))));
        Assert.Equal(DocumentText.WordTwice, NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", shown), ("/word/document.xml", other))));
        Assert.Equal(
            DocumentText.WordTwice,
            NotRead(Package(
                ("_rels/.rels", Relationships(
                    $"<Relationship Id=\"rId1\" Type=\"{Office}officeDocument\" Target=\"word/document.xml\"/>" +
                    $"<Relationship Id=\"rId2\" Type=\"{Office}officeDocument\" Target=\"word/other.xml\"/>")),
                ("word/document.xml", shown), ("word/other.xml", other))));
    }

    [Fact]
    public void A_file_that_is_no_word_file_says_so()
    {
        // Not a package at all.
        Assert.Equal(DocumentText.NotAWordFile, NotRead(Encoding.UTF8.GetBytes("The charges were reviewed.")));
        Assert.Equal(DocumentText.NotAWordFile, NotRead([]));
        // The container of the older format, which is also what a Word file with a password is kept in.
        Assert.Equal(DocumentText.WordProtectedOrOld, NotRead([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0, 0, 0, 0, 0, 0, 0]));
        // A package that says nothing of a document.
        Assert.Equal(DocumentText.NotAWordFile, NotRead(Package(("word/document.xml", Document(P("No relationships."))))));
        Assert.Equal(DocumentText.NotAWordFile, NotRead(Package(("_rels/.rels", Relationships("")), ("word/document.xml", Document(P("None."))))));
        // A workbook under the name of a Word file.
        Assert.Equal(
            DocumentText.NotAWordFile,
            NotRead(Package(
                ("_rels/.rels", Relationships($"<Relationship Id=\"rId1\" Type=\"{Office}officeDocument\" Target=\"xl/workbook.xml\"/>")),
                ("xl/workbook.xml", "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheets/></workbook>"))));
        // The right name of the first element in a namespace that is not Word's.
        Assert.Equal(
            DocumentText.NotAWordFile,
            NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", "<document xmlns=\"https://gatehouse.invalid/not-word\"/>"))));
    }

    [Fact]
    public void A_part_that_is_not_as_the_format_says_ends_the_reading()
    {
        // The document the package names is not there.
        Assert.Equal(DocumentText.WordNotAsTheFormatSays, NotRead(Package(("_rels/.rels", PackageRelationships))));
        // A part outside the package: the way out of it is not taken as a way around inside it.
        Assert.Equal(
            DocumentText.WordNotAsTheFormatSays,
            NotRead(Package(
                ("_rels/.rels", Relationships($"<Relationship Id=\"rId1\" Type=\"{Office}officeDocument\" Target=\"../outside.xml\"/>")),
                ("outside.xml", Document(P("A part the way out would land on."))))));
        // Not well formed.
        Assert.Equal(
            DocumentText.WordNotAsTheFormatSays,
            NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", Document("<w:p><w:r><w:t>Cut in the mid")))));
        // The part the document names as its notes, or as its styles, is something else.
        foreach (var kind in new[] { "footnotes", "styles" })
        {
            Assert.Equal(
                DocumentText.WordNotAsTheFormatSays,
                NotRead(Package(
                    ("_rels/.rels", PackageRelationships), ("word/document.xml", Document(P("Text."))),
                    ("word/_rels/document.xml.rels", Relationships($"<Relationship Id=\"rId1\" Type=\"{Office}{kind}\" Target=\"other.xml\"/>")),
                    ("word/other.xml", Document(P("A document, where notes or styles should be."))))));
        }
    }

    [Fact]
    public void A_document_type_in_a_part_is_refused_and_nothing_it_names_is_expanded_or_fetched()
    {
        // A few lines that expand to gigabytes, and a part that names a file of the machine.
        const string laughs =
            "<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY a \"aaaaaaaaaa\"><!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\">" +
            "<!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\">]>";
        const string outside = "<?xml version=\"1.0\"?><!DOCTYPE w:document [<!ENTITY secret SYSTEM \"file:///etc/hostname\">]>";

        foreach (var (start, text) in new[] { (laughs, "&c;"), (outside, "&secret;") })
        {
            var document = start + $"<w:document xmlns:w=\"{W}\"><w:body><w:p><w:r><w:t>{text}</w:t></w:r></w:p></w:body></w:document>";
            Assert.Equal(DocumentText.WordNotAsTheFormatSays, NotRead(Package(("_rels/.rels", PackageRelationships), ("word/document.xml", document))));
        }
    }

    // ---- The bounds ----

    [Fact]
    public void A_part_that_unpacks_to_more_than_the_limit_is_not_read()
    {
        // A few kilobytes in the file, more than the limit when unpacked. No word in it.
        var padding = new string(' ', DocumentText.PartBytesAtMost + 1);
        var file = Package(("_rels/.rels", PackageRelationships), ("word/document.xml", Document($"<!--{padding}-->" + P("Small."))));

        Assert.True(file.Length < 200_000, "the file itself is small");
        Assert.Equal(DocumentText.PartTooLarge(DocumentText.PartBytesAtMost), NotRead(file));
        Assert.Equal("One of its parts unpacks to more than Gatehouse reads (16777216 bytes).", DocumentText.PartTooLarge(DocumentText.PartBytesAtMost));
    }

    [Fact]
    public void A_package_with_more_parts_than_the_limit_is_not_read()
    {
        var parts = Enumerable.Range(0, DocumentText.PartsAtMost - 2).Select(number => ($"word/media/picture{number}.png", "")).ToList();
        parts.Add(("_rels/.rels", PackageRelationships));
        parts.Add(("word/document.xml", Document(P("As many parts as the limit."))));
        Assert.Equal("As many parts as the limit.", Read(Package([.. parts])));

        parts.Add(("word/media/one-more.png", ""));
        Assert.Equal(DocumentText.WordTooManyParts(DocumentText.PartsAtMost), NotRead(Package([.. parts])));
        Assert.Equal("It holds more parts than Gatehouse opens (2000).", DocumentText.WordTooManyParts(DocumentText.PartsAtMost));
    }

    [Fact]
    public void A_word_file_is_read_whole_or_not_at_all_by_the_limit_and_empty_lines_at_its_ends_do_not_count()
    {
        var empty = string.Concat(Enumerable.Repeat("<w:p/>", 300));

        Assert.Equal(("01234\n6789", (string?)null), DocumentText.OfWord(Word(empty + P("01234") + P("6789") + empty), 10));
        Assert.Equal(((string?)null, EvidenceFiles.TooLong(10)), DocumentText.OfWord(Word(P("01234") + P("67890")), 10));
        // The words after the limit are not unpacked: the reading ends at the first sign too many.
        Assert.Equal(
            ((string?)null, EvidenceFiles.TooLong(10)),
            DocumentText.OfWord(Word(P("0123456789ab") + "<w:p><w:r><w:rPr><w:vanish/></w:rPr><w:t>never reached</w:t></w:r></w:p>"), 10));
        // White space without end is no text and stops nothing.
        Assert.Equal(("ab", (string?)null), DocumentText.OfWord(Word(P("ab" + new string(' ', 50)) + P(new string(' ', 50))), 10));
        Assert.Equal(((string?)null, EvidenceFiles.TooLong(10)), DocumentText.OfWord(Word(P("a" + new string(' ', 50) + "b")), 10));
    }

    [Fact]
    public void A_word_file_without_a_word_gives_an_empty_text()
    {
        Assert.Equal(("", (string?)null), DocumentText.OfWord(Word("<w:p/><w:p><w:r><w:t xml:space=\"preserve\">   </w:t></w:r></w:p>"), Limit));
    }

    // ---- A PDF: what is not read, and why ----

    [Theory]
    [InlineData("protected-with-a-password.pdf", DocumentText.PdfProtected)]
    [InlineData("protected-with-limits.pdf", DocumentText.PdfProtected)]
    [InlineData("with-a-layer-that-is-off.pdf", DocumentText.PdfLayers)]
    [InlineData("form-with-a-field.pdf", DocumentText.PdfForm)]
    [InlineData("with-text-on-top.pdf", DocumentText.PdfNotes)]
    [InlineData("text-that-is-not-drawn.pdf", DocumentText.PdfHiddenText)]
    [InlineData("text-used-as-an-edge.pdf", DocumentText.PdfHiddenText)]
    [InlineData("form-with-a-field-in-a-group.pdf", DocumentText.PdfForm)]
    [InlineData("with-a-stamp.pdf", DocumentText.PdfNotes)]
    [InlineData("with-a-watermark-on-top.pdf", DocumentText.PdfNotes)]
    [InlineData("two-hundred-and-one-pages.pdf", "It has more pages than Gatehouse reads (200).")]
    public void A_pdf_that_cannot_be_read_whole_as_a_person_sees_it_is_not_read(string name, string reason)
    {
        Assert.Equal(((string?)null, reason), DocumentText.OfPdf(File.ReadAllBytes(Fixture(name)), Limit));
    }

    [Theory]
    [InlineData("one-sentence.pdf")]
    // A link is a note on a page that holds no text.
    [InlineData("with-a-link.pdf")]
    // Two other ways of writing a PDF, both good files: with its objects and its table packed
    // in streams, and laid out to be shown while it loads.
    [InlineData("one-sentence-with-packed-objects.pdf")]
    [InlineData("one-sentence-laid-out-for-the-web.pdf")]
    // A form whose one field is a signature, or a button, holds nothing a person filled in.
    [InlineData("form-with-a-signature-only.pdf")]
    [InlineData("form-with-a-button-only.pdf")]
    public void A_pdf_that_only_looks_like_one_of_them_is_read(string name)
    {
        Assert.Equal(
            ("The library reviewed the charges of the adjuster in August 2026.", (string?)null),
            DocumentText.OfPdf(File.ReadAllBytes(Fixture(name)), Limit));
    }

    [Theory]
    // A sentence and a photograph on one page. The photograph is kept as a JPEG, a way of
    // packing made for pictures, which the hub does not unpack. The sentence is read, and the
    // picture is never unpacked.
    [InlineData("text-beside-a-photograph.pdf")]
    [InlineData("text-beside-a-photograph-by-a-browser.pdf")]
    public void The_text_beside_a_photograph_is_read_and_the_photograph_is_not_unpacked(string name)
    {
        Assert.Equal(
            ("The reading room on the second floor, as it was on 4 September 2026.", (string?)null),
            DocumentText.OfPdf(File.ReadAllBytes(Fixture(name)), Limit));
    }

    [Fact]
    public void A_pdf_whose_pages_are_pictures_gives_an_empty_text()
    {
        Assert.Equal(("", (string?)null), DocumentText.OfPdf(File.ReadAllBytes(Fixture("pictures-only.pdf")), Limit));
    }

    [Fact]
    public void A_pdf_is_read_whole_or_not_at_all_by_the_limit()
    {
        var bytes = File.ReadAllBytes(Fixture("one-sentence.pdf"));

        Assert.Equal(64, DocumentText.OfPdf(bytes, 64).Text!.Length);
        Assert.Equal(((string?)null, EvidenceFiles.TooLong(63)), DocumentText.OfPdf(bytes, 63));
    }

    // ---- A PDF made here, object by object ----

    private static byte[] Latin(string text) => Encoding.Latin1.GetBytes(text);

    private static byte[] Pdf(params byte[][] objects) => Pdf("", objects);

    /// <summary>A PDF of the objects given, numbered from 1, with a true table of where each is.</summary>
    private static byte[] Pdf(string trailer, params byte[][] objects)
    {
        using var file = new MemoryStream();
        void Write(string text) => file.Write(Latin(text));

        Write("%PDF-1.7\n");
        var at = new List<long>();
        for (var number = 1; number <= objects.Length; number++)
        {
            at.Add(file.Position);
            Write($"{number} 0 obj\n");
            file.Write(objects[number - 1]);
            Write("\nendobj\n");
        }

        var table = file.Position;
        Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var offset in at)
        {
            Write($"{offset:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R {trailer}>>\nstartxref\n{table}\n%%EOF\n");
        return file.ToArray();
    }

    private static byte[] Stream(byte[] data, string more = "") =>
        [.. Latin($"<< /Length {data.Length} {more}>>\nstream\n"), .. data, .. Latin("\nendstream")];

    private static byte[] Packed(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private const string Sentence = "The library reviewed the charges.";
    private const string Text = "BT /F1 11 Tf 72 700 Td (" + Sentence + ") Tj ET";
    private const string Catalog = "<< /Type /Catalog /Pages 2 0 R >>";
    private const string Pages = "<< /Type /Pages /Kids [3 0 R] /Count 1 >>";
    private const string Page = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>";
    private const string Font = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>";

    /// <summary>One page whose content is the stream given.</summary>
    private static byte[] OnePage(byte[] content, params byte[][] more) =>
        Pdf([Latin(Catalog), Latin(Pages), Latin(Page), content, Latin(Font), .. more]);

    private static (string? Text, string? NotRead) OfPdf(byte[] file) => DocumentText.OfPdf(file, Limit);

    [Fact]
    public void A_pdf_made_by_hand_is_read_packed_or_not()
    {
        Assert.Equal((Sentence, (string?)null), OfPdf(OnePage(Stream(Latin(Text)))));
        Assert.Equal((Sentence, (string?)null), OfPdf(OnePage(Stream(Packed(Latin(Text)), "/Filter /FlateDecode "))));
        // Some programs count the end of the line into the stream.
        Assert.Equal((Sentence, (string?)null), OfPdf(OnePage(Stream([.. Packed(Latin(Text)), (byte)'\r', (byte)'\n'], "/Filter /FlateDecode "))));
    }

    [Fact]
    public void The_pages_of_a_pdf_stand_one_after_the_other()
    {
        const string second = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 7 0 R >>";
        var file = Pdf(
            Latin(Catalog), Latin("<< /Type /Pages /Kids [3 0 R 6 0 R] /Count 2 >>"), Latin(Page),
            Stream(Latin("BT /F1 11 Tf 72 700 Td (Charges set: 412.) Tj ET")), Latin(Font),
            Latin(second), Stream(Latin("BT /F1 11 Tf 72 700 Td (Charges disputed: 37.) Tj ET")));

        Assert.Equal(("Charges set: 412.\n\nCharges disputed: 37.", (string?)null), OfPdf(file));
    }

    [Fact]
    public void A_space_that_is_not_drawn_hides_no_word()
    {
        // Some programs write the space between two words in the mode that draws nothing.
        var file = OnePage(Stream(Latin("BT /F1 11 Tf 72 700 Td (Charges) Tj 3 Tr ( ) Tj 0 Tr (set.) Tj ET")));

        Assert.Equal(("Charges set.", (string?)null), OfPdf(file));
    }

    [Fact]
    public void A_pdf_whose_table_of_objects_is_wrong_is_not_mended()
    {
        // Every object is there and whole. The table that says where each one is points seven
        // bytes off. A reader that mends finds the objects by searching, and reads the text.
        var good = OnePage(Stream(Latin(Text)));
        var text = Encoding.Latin1.GetString(good);
        var at = text.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var offset = int.Parse(text[at..text.IndexOf('\n', at)], System.Globalization.CultureInfo.InvariantCulture);
        var wrong = Latin(text[..at] + (offset + 7).ToString(System.Globalization.CultureInfo.InvariantCulture) + text[text.IndexOf('\n', at)..]);

        Assert.Equal((Sentence, (string?)null), OfPdf(good));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(wrong));

        // The table is found, and one line of it points five bytes past the object it names:
        // the content of the page. The library finds the object by searching and says nothing.
        var table = text.LastIndexOf("xref\n0 6\n", StringComparison.Ordinal) + "xref\n0 6\n".Length;
        var line = table + (20 * 4);
        var place = int.Parse(text[line..(line + 10)], System.Globalization.CultureInfo.InvariantCulture);
        var oneLineWrong = Latin(text[..line] + (place + 5).ToString("D10", System.Globalization.CultureInfo.InvariantCulture) + text[(line + 10)..]);
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(oneLineWrong));

        // The table names the content of the page as the first version of object 4, and the
        // file holds it as the second.
        var anotherVersion = Pdf(Latin(Catalog), Latin(Pages), Latin(Page), Stream(Latin(Text)), Latin(Font));
        var versions = Encoding.Latin1.GetString(anotherVersion).Replace("\n4 0 obj\n", "\n4 1 obj\n", StringComparison.Ordinal);
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(Latin(versions)));
        // The other way round: the file holds the content as the first version of object 4 and
        // the page asks for that one, and the table names a second version at its place. The
        // library does not find in the table what the page asks for, searches the file, and
        // finds it there.
        var versionInTheTable = Latin(text[..(line + 11)] + "00001" + text[(line + 16)..]);
        Assert.Equal("00000", text[(line + 11)..(line + 16)]);
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(versionInTheTable));

        // A file that packs its table in a stream names the place of that stream at its end.
        // With another place there, the library finds the table by searching, and says nothing.
        var packed = File.ReadAllBytes(Fixture("one-sentence-with-packed-objects.pdf"));
        var packedText = Encoding.Latin1.GetString(packed);
        var end = packedText.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var named = int.Parse(packedText[end..packedText.IndexOf('\n', end)], System.Globalization.CultureInfo.InvariantCulture);
        var anotherPlace = Latin(packedText[..end] + (named + 7).ToString(System.Globalization.CultureInfo.InvariantCulture) + packedText[packedText.IndexOf('\n', end)..]);
        Assert.Null(DocumentText.OfPdf(packed, Limit).NotRead);
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(anotherPlace));
        // No place at all.
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(Latin(text.Replace("startxref", "startxxxx", StringComparison.Ordinal))));
    }

    /// <summary>One page with the sentence, written as the print to PDF of Windows writes a
    /// file: something stands before each object, and the table names the place of that and
    /// not the place of the object. What stands before each object is given, and so is which
    /// line of the table is moved to the place of the object after its own.</summary>
    private static byte[] WithSomethingBeforeEachObject(string before, int? lineMovedOn = null)
    {
        byte[][] objects = [Latin(Catalog), Latin(Pages), Latin(Page), Stream(Latin(Text)), Latin(Font)];
        using var file = new MemoryStream();
        void Write(string text) => file.Write(Latin(text));

        Write("%PDF-1.7\n");
        var at = new List<long>();
        for (var number = 1; number <= objects.Length; number++)
        {
            at.Add(file.Position);
            Write($"{before}{number} 0 obj\n");
            file.Write(objects[number - 1]);
            Write("\nendobj");
        }

        Write("\n");
        var table = file.Position;
        Write($"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        for (var number = 1; number <= objects.Length; number++)
        {
            Write($"{at[number == lineMovedOn ? number : number - 1]:D10} 00000 n \n");
        }

        Write($"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{table}\n%%EOF\n");
        return file.ToArray();
    }

    [Theory]
    [InlineData("\n")]
    [InlineData("\r\n")]
    [InlineData("\r")]
    public void A_table_that_names_the_end_of_the_line_before_each_object_is_true(string endOfLine)
    {
        // The print to PDF of Windows writes an end of line and then the object, and names the
        // place of the end of line for every object. A program that reads from that place reads
        // the same object, so the table is true and nothing is mended.
        Assert.Equal((Sentence, (string?)null), OfPdf(WithSomethingBeforeEachObject(endOfLine)));
    }

    [Theory]
    [InlineData("\n\n")]
    [InlineData("\n\r")]
    [InlineData("\r\r")]
    [InlineData("\r\n\n")]
    [InlineData(" ")]
    [InlineData("\t")]
    [InlineData(" \n")]
    [InlineData("\n ")]
    [InlineData("\f")]
    [InlineData("% a line that says nothing\n")]
    [InlineData("0 ")]
    public void A_table_that_names_anything_else_before_an_object_is_not_true(string before)
    {
        // One end of a line, and nothing more: a table that is off by more than that is a table
        // the hub does not trust, though a program that mends reads the same text.
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(WithSomethingBeforeEachObject(before)));
    }

    [Fact]
    public void A_table_that_names_the_end_of_the_line_before_another_object_is_not_true()
    {
        // The line of the content of the page names the end of the line before the font, which
        // is the next object. An end of a line is let be only before the object the table means.
        Assert.Equal((Sentence, (string?)null), OfPdf(WithSomethingBeforeEachObject("\n")));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(WithSomethingBeforeEachObject("\n", lineMovedOn: 4)));
    }

    [Fact]
    public void The_place_of_a_packed_table_may_be_the_end_of_the_line_before_it()
    {
        // A file that packs its table names the place of the object that is the table. The same
        // holds for it: the end of the line before it, and nothing more.
        var packed = Encoding.Latin1.GetString(File.ReadAllBytes(Fixture("one-sentence-with-packed-objects.pdf")));
        var end = packed.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var named = int.Parse(packed[end..packed.IndexOf('\n', end)], System.Globalization.CultureInfo.InvariantCulture);
        string With(int place) => packed[..end] + place.ToString(System.Globalization.CultureInfo.InvariantCulture) + packed[packed.IndexOf('\n', end)..];

        Assert.Equal('\n', packed[named - 1]);
        Assert.NotEqual('\n', packed[named - 2]);
        Assert.NotEqual('\r', packed[named - 2]);
        Assert.Null(OfPdf(Latin(With(named))).NotRead);
        Assert.Equal(OfPdf(Latin(With(named))), OfPdf(Latin(With(named - 1))));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(Latin(With(named - 2))));
    }

    [Fact]
    public void A_pdf_that_was_changed_by_adding_to_its_end_is_read_as_it_stands_now()
    {
        // A program that signs or changes a PDF often leaves the file as it was and adds the
        // new objects and a new table at its end. The file is good, and its text is the new one.
        var first = OnePage(Stream(Latin(Text)));
        var before = Encoding.Latin1.GetString(first);
        var at = before.LastIndexOf("startxref\n", StringComparison.Ordinal) + "startxref\n".Length;
        var firstTable = before[at..before.IndexOf('\n', at)];

        using var file = new MemoryStream();
        file.Write(first);
        var content = file.Position;
        file.Write(Latin("4 0 obj\n"));
        file.Write(Stream(Latin("BT /F1 11 Tf 72 700 Td (The page as it stands now.) Tj ET")));
        file.Write(Latin("\nendobj\n"));
        var table = file.Position;
        file.Write(Latin($"xref\n4 1\n{content:D10} 00000 n \ntrailer\n<< /Size 6 /Root 1 0 R /Prev {firstTable} >>\nstartxref\n{table}\n%%EOF\n"));

        Assert.Equal(("The page as it stands now.", (string?)null), OfPdf(file.ToArray()));
    }

    [Fact]
    public void A_pdf_whose_parts_are_not_as_the_format_says_is_not_read_as_if_they_were()
    {
        // Each of these opens in a program that mends: the text is there. The hub asks the
        // library to read strictly, and such a file is not read.
        // A page that does not say that it is a page.
        const string noType = "<< /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>";
        Assert.Equal(
            ((string?)null, DocumentText.PdfNotAsTheFormatSays),
            OfPdf(Pdf(Latin(Catalog), Latin(Pages), Latin(noType), Stream(Latin(Text)), Latin(Font))));

        // A dictionary that holds a number where a name must stand.
        const string oddPage = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R 7 >>";
        Assert.Equal(
            ((string?)null, DocumentText.PdfNotAsTheFormatSays),
            OfPdf(Pdf(Latin(Catalog), Latin(Pages), Latin(oddPage), Stream(Latin(Text)), Latin(Font))));
    }

    [Fact]
    public void A_part_the_library_gives_up_on_keeps_its_own_reason()
    {
        // The program of a font, packed, that unpacks to more than the limit. The library gives
        // up on the font, says so, and reads the page without it. The reason on the card is
        // the one of the part, and not that the file is damaged.
        var widths = string.Join(' ', Enumerable.Repeat("500", 91));
        var program = Packed(new byte[DocumentText.PartBytesAtMost + 1]);
        var file = Pdf(
            Latin(Catalog), Latin(Pages), Latin(Page), Stream(Latin(Text)),
            Latin("<< /Type /Font /Subtype /TrueType /BaseFont /Tamarack /FirstChar 32 /LastChar 122 /Widths [" + widths + "] " +
                  "/FontDescriptor 6 0 R /Encoding /WinAnsiEncoding >>"),
            Latin("<< /Type /FontDescriptor /FontName /Tamarack /Flags 32 /FontBBox [0 -200 1000 900] /ItalicAngle 0 /Ascent 900 /Descent -200 " +
                  "/CapHeight 700 /StemV 80 /FontFile2 7 0 R >>"),
            Stream(program, "/Filter /FlateDecode /Length1 " + (DocumentText.PartBytesAtMost + 1) + " "));

        Assert.Equal(((string?)null, DocumentText.PartTooLarge(DocumentText.PartBytesAtMost)), OfPdf(file));
    }

    [Fact]
    public void What_the_library_goes_on_without_ends_the_reading()
    {
        // An instruction of the page that no program knows: the library leaves it out, and
        // would give the text before it and after it as the whole text.
        var unknown = OnePage(Stream(Latin(Text + " 1 2 zz BT /F1 11 Tf 72 660 Td (After it.) Tj ET")));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(unknown));

        // A count of pages that is not true.
        var count = Pdf(Latin(Catalog), Latin("<< /Type /Pages /Kids [3 0 R] /Count 2000000000 >>"), Latin(Page), Stream(Latin(Text)), Latin(Font));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(count));

        // A letter whose meaning the font does not give: the library would guess it.
        var guessed = Pdf(
            Latin(Catalog), Latin(Pages), Latin(Page), Stream(Latin("BT /F1 11 Tf 72 700 Td (A charge) Tj ET")),
            Latin("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding << /Type /Encoding /Differences [65 /nosuchsign] >> >>"));
        Assert.Equal(((string?)null, DocumentText.PdfLettersUnknown), OfPdf(guessed));
    }

    [Fact]
    public void A_file_that_is_no_pdf_or_that_was_cut_says_so()
    {
        var good = OnePage(Stream(Latin(Text)));

        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(Encoding.UTF8.GetBytes("The charges were reviewed.")));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf([]));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(good[..(good.Length / 2)]));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(Package(("_rels/.rels", PackageRelationships))));
    }

    [Fact]
    public void A_packed_stream_that_was_cut_ends_the_reading_also_when_the_text_before_it_was_read()
    {
        // The unpacker gives what it has of a cut stream and stops without an error, and the
        // library goes on with the packed bytes of a stream it could not unpack. Either way a
        // person would get a text with a hole and no word about it.
        var packed = Packed(Latin(string.Concat(Enumerable.Repeat(Text + "\n", 40))));
        var cut = packed[..(packed.Length / 2)];
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(OnePage(Stream(cut, "/Filter /FlateDecode "))));

        // Two streams on one page: the first is whole, the second is cut.
        const string twoStreams = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents [4 0 R 6 0 R] >>";
        var second = Packed(Latin(string.Concat(Enumerable.Repeat("BT /F1 11 Tf 72 660 Td (A second line that the cut loses.) Tj ET\n", 30))));
        var file = Pdf(
            Latin(Catalog), Latin(Pages), Latin(twoStreams), Stream(Packed(Latin(Text)), "/Filter /FlateDecode "), Latin(Font),
            Stream(second[..(second.Length / 2)], "/Filter /FlateDecode "));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(file));

        // The same page with the second stream whole is read, both lines.
        var whole = Pdf(
            Latin(Catalog), Latin(Pages), Latin(twoStreams), Stream(Packed(Latin(Text)), "/Filter /FlateDecode "), Latin(Font),
            Stream(Packed(Latin("BT /F1 11 Tf 72 660 Td (A second line.) Tj ET")), "/Filter /FlateDecode "));
        Assert.Equal((Sentence + "\n\nA second line.", (string?)null), OfPdf(whole));

        // Bytes that are no packed stream at all, and a stream that ends in another checksum.
        var garbage = Enumerable.Range(0, 1024).Select(number => (byte)number).ToArray();
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(OnePage(Stream(garbage, "/Filter /FlateDecode "))));
        var changed = Packed(Latin(Text));
        changed[^1] ^= 0x01;
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(OnePage(Stream(changed, "/Filter /FlateDecode "))));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(OnePage(Stream([0x78, 0x9C], "/Filter /FlateDecode "))));
    }

    [Fact]
    public void A_stream_that_unpacks_to_more_than_the_limit_is_measured_and_never_unpacked_whole()
    {
        // Some kilobytes in the file, more than the limit unpacked. Packed twice it is smaller still.
        var once = Packed(new byte[DocumentText.PartBytesAtMost + 1]);
        var twice = Packed(once);
        Assert.True(once.Length < 100_000 && twice.Length < 2_000, "the files are small");

        var reason = DocumentText.PartTooLarge(DocumentText.PartBytesAtMost);
        Assert.Equal(((string?)null, reason), OfPdf(OnePage(Stream(once, "/Filter /FlateDecode "))));
        Assert.Equal(((string?)null, reason), OfPdf(OnePage(Stream(twice, "/Filter [/FlateDecode /FlateDecode] "))));

        // A stream of exactly the limit is unpacked: it is blank, so the page holds no text.
        var atTheLimit = Packed(Enumerable.Repeat((byte)' ', DocumentText.PartBytesAtMost).ToArray());
        Assert.Equal(("", (string?)null), OfPdf(OnePage(Stream(atTheLimit, "/Filter /FlateDecode "))));
    }

    [Fact]
    public void The_streams_of_one_pdf_together_unpack_to_no_more_than_the_limit()
    {
        // Five pages, each with a stream of its own under the limit for one stream.
        var blank = Packed(Enumerable.Repeat((byte)' ', 14 * 1024 * 1024).ToArray());
        var objects = new List<byte[]>
        {
            Latin(Catalog), Latin("<< /Type /Pages /Kids [3 0 R 6 0 R 8 0 R 10 0 R 12 0 R] /Count 5 >>"),
            Latin(Page), Stream(blank, "/Filter /FlateDecode "), Latin(Font),
        };
        foreach (var content in new[] { 7, 9, 11, 13 })
        {
            objects.Add(Latin($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents {content} 0 R >>"));
            objects.Add(Stream(blank, "/Filter /FlateDecode "));
        }

        Assert.Equal(((string?)null, DocumentText.PdfUnpacksToTooMuch(DocumentText.PdfBytesAtMost)), OfPdf(Pdf([.. objects])));
        Assert.Equal("Together its parts unpack to more than Gatehouse reads (67108864 bytes).", DocumentText.PdfUnpacksToTooMuch(DocumentText.PdfBytesAtMost));
    }

    [Theory]
    [InlineData("/RunLengthDecode")]
    [InlineData("/RL")]
    [InlineData("/LZWDecode")]
    [InlineData("/LZW")]
    [InlineData("[/ASCIIHexDecode /LZWDecode]")]
    public void A_stream_packed_in_a_way_that_can_grow_without_a_bound_is_not_unpacked(string filter)
    {
        var content = filter.StartsWith('[') ? Latin("80>") : [0x80];

        Assert.Equal(((string?)null, DocumentText.PdfPackedAnotherWay), OfPdf(OnePage(Stream(content, $"/Filter {filter} "))));
    }

    [Theory]
    [InlineData("/CCITTFaxDecode")]
    [InlineData("/CCF")]
    [InlineData("/DCTDecode")]
    [InlineData("/DCT")]
    [InlineData("/JBIG2Decode")]
    [InlineData("/JPXDecode")]
    public void A_part_that_holds_text_and_is_packed_in_a_way_made_for_pictures_is_not_unpacked(string filter)
    {
        // No program packs the text of a page in a way made for pictures. The one for a fax
        // takes a width and a height from the file and makes room for them before it reads a
        // byte: here for 200 megabytes, from a stream of one byte.
        var file = OnePage(Stream([0x80], $"/Filter {filter} /DecodeParms << /K -1 /Columns 8000 /Rows 200000 >> "));

        Assert.Equal(((string?)null, DocumentText.PdfPackedAnotherWay), OfPdf(file));
    }

    [Theory]
    [InlineData("/CCITTFaxDecode /DecodeParms << /K -1 /Columns 8 /Rows 8 >>", 1)]
    [InlineData("/DCTDecode", 8)]
    [InlineData("/JBIG2Decode", 1)]
    [InlineData("/JPXDecode", 8)]
    [InlineData("/LZWDecode", 8)]
    [InlineData("/RunLengthDecode", 8)]
    public void A_picture_on_a_page_is_not_unpacked_whatever_way_it_is_packed_and_the_text_beside_it_is_read(string filter, int bits)
    {
        // The bytes of the picture are no picture at all: nothing looks at them.
        const string page =
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> /XObject << /Im1 6 0 R >> >> /Contents 4 0 R >>";
        var picture = Stream(
            [0x80, 0x01, 0x02, 0x03],
            $"/Type /XObject /Subtype /Image /Width 8 /Height 8 /ColorSpace /DeviceGray /BitsPerComponent {bits} /Filter {filter} ");
        var file = Pdf(
            Latin(Catalog), Latin(Pages), Latin(page), Stream(Latin(Text + " q 100 0 0 100 72 500 cm /Im1 Do Q")), Latin(Font), picture);

        Assert.Equal((Sentence, (string?)null), OfPdf(file));
    }

    /// <summary>Bytes as letters, five for four bytes, as the format writes them.</summary>
    private static string FiveForFour(byte[] data)
    {
        var letters = new StringBuilder();
        for (var at = 0; at < data.Length; at += 4)
        {
            var count = Math.Min(4, data.Length - at);
            uint value = 0;
            for (var index = 0; index < 4; index++)
            {
                value = (value << 8) | (index < count ? data[at + index] : (byte)0);
            }

            var group = new char[5];
            for (var index = 4; index >= 0; index--)
            {
                group[index] = (char)('!' + (value % 85));
                value /= 85;
            }

            letters.Append(group, 0, count + 1);
        }

        return letters.Append("~>").ToString();
    }

    [Fact]
    public void A_stream_written_as_letters_is_read_and_what_the_letters_stand_for_is_counted_before_it_is_unpacked()
    {
        // Two letters for a byte, five letters for four bytes, and letters for a packed stream.
        Assert.Equal((Sentence, (string?)null), OfPdf(OnePage(Stream(Latin(Convert.ToHexString(Latin(Text)) + ">"), "/Filter /ASCIIHexDecode "))));
        Assert.Equal((Sentence, (string?)null), OfPdf(OnePage(Stream(Latin(FiveForFour(Latin(Text))), "/Filter /ASCII85Decode "))));
        Assert.Equal(
            (Sentence, (string?)null),
            OfPdf(OnePage(Stream(Latin(FiveForFour(Packed(Latin(Text)))), "/Filter [/ASCII85Decode /FlateDecode] "))));

        // One letter of the second kind can stand for four bytes: a quarter of the limit in
        // the file, and the limit unpacked. The letters are counted, and nothing is unpacked.
        var reason = DocumentText.PartTooLarge(DocumentText.PartBytesAtMost);
        var four = Latin(new string('z', (DocumentText.PartBytesAtMost / 4) + 1) + "~>");
        Assert.Equal(((string?)null, reason), OfPdf(OnePage(Stream(four, "/Filter /ASCII85Decode "))));
        var five = Latin(new string('!', (DocumentText.PartBytesAtMost / 4 * 5) + 10) + "~>");
        Assert.Equal(((string?)null, reason), OfPdf(OnePage(Stream(five, "/Filter /ASCII85Decode "))));
        var two = Latin(new string('0', (DocumentText.PartBytesAtMost * 2) + 2) + ">");
        Assert.Equal(((string?)null, reason), OfPdf(OnePage(Stream(two, "/Filter /ASCIIHexDecode "))));

        // Under the limit it is unpacked: all of it is blank, so the page holds no text.
        var blank = Latin(string.Concat(Enumerable.Repeat("20", 1024 * 1024)) + ">");
        Assert.Equal(("", (string?)null), OfPdf(OnePage(Stream(blank, "/Filter /ASCIIHexDecode "))));

        // What the letters stand for counts into what all the streams of one PDF unpack to.
        var most = Latin(new string('z', 14 * 1024 * 1024 / 4) + "~>");
        var objects = new List<byte[]>
        {
            Latin(Catalog), Latin("<< /Type /Pages /Kids [3 0 R 6 0 R 8 0 R 10 0 R 12 0 R] /Count 5 >>"),
            Latin(Page), Stream(most, "/Filter /ASCII85Decode "), Latin(Font),
        };
        foreach (var content in new[] { 7, 9, 11, 13 })
        {
            objects.Add(Latin($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> >> /Contents {content} 0 R >>"));
            objects.Add(Stream(most, "/Filter /ASCII85Decode "));
        }

        Assert.Equal(((string?)null, DocumentText.PdfUnpacksToTooMuch(DocumentText.PdfBytesAtMost)), OfPdf(Pdf([.. objects])));
    }

    /// <summary>Data in rows, each with the byte before it that says "as it stands": what a
    /// packed stream holds that says that its rows were written as differences.</summary>
    private static byte[] InRows(byte[] data, int row)
    {
        using var rows = new MemoryStream();
        for (var at = 0; at < data.Length; at += row)
        {
            rows.WriteByte(0);
            rows.Write(data, at, Math.Min(row, data.Length - at));
        }

        return rows.ToArray();
    }

    [Fact]
    public async Task The_rows_of_a_packed_stream_are_held_before_the_library_is_given_them()
    {
        static string Rows(string numbers) => $"/Filter /FlateDecode /DecodeParms << {numbers} >> ";
        static byte[] With(byte[] content, string numbers) => OnePage(Stream(Packed(content), Rows(numbers)));
        var content = Latin(Text);
        var refused = ((string?)null, DocumentText.PdfNotAsTheFormatSays);

        // A stream in rows of eight bytes, as a program writes one: read. So is a row of
        // exactly the limit, and a stream that says that it has no rows, whatever else it says.
        Assert.Equal((Sentence, (string?)null), OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 8")));
        Assert.Equal(
            (Sentence, (string?)null),
            OfPdf(With(InRows(content, DocumentText.RowBytesAtMost), $"/Predictor 12 /Columns {DocumentText.RowBytesAtMost}")));
        Assert.Equal((Sentence, (string?)null), OfPdf(With(content, "/Predictor 1 /Columns 0 /Colors 0 /BitsPerComponent 0")));
        Assert.Equal(1_048_576, DocumentText.RowBytesAtMost);

        // A row of no length, three ways: the library would give no text at all, and say nothing.
        Assert.Equal(refused, OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 0")));
        Assert.Equal(refused, OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 8 /Colors 0")));
        Assert.Equal(refused, OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 8 /BitsPerComponent 0")));
        // A count of bits that the format does not have.
        Assert.Equal(refused, OfPdf(With(InRows(content, 3), "/Predictor 12 /Columns 8 /BitsPerComponent 3")));
        // A row of one byte more than the limit: the library would take room for two such rows
        // and fill the one row of the stream up to its length.
        Assert.Equal(
            refused,
            OfPdf(With(InRows(content, DocumentText.RowBytesAtMost + 1), $"/Predictor 12 /Columns {DocumentText.RowBytesAtMost + 1}")));
        // Numbers whose product is too large for the number the library works with. There the
        // first comes out as a row of no length, and the second as a row of eight bytes, with
        // which the library would read this stream as if nothing were wrong with it.
        Assert.Equal(refused, OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 536870912")));
        Assert.Equal(refused, OfPdf(With(InRows(content, 8), "/Predictor 12 /Columns 67108865 /Colors 4 /BitsPerComponent 16")));

        // A row of no length in the other kind of rows: the library goes round without end. The
        // reading is given a time here, so that a hub that does not hold the row fails this test
        // and does not stop it.
        var withoutEnd = With(content, "/Predictor 2 /Columns 0");
        Assert.Equal(refused, await DocumentText.WithinAsync(() => OfPdf(withoutEnd), TimeSpan.FromSeconds(15), CancellationToken.None));

        // The table of a PDF that is packed in a stream is written in rows too, and it is
        // unpacked before anything else of the file. It goes through the same rule.
        var packed = Encoding.Latin1.GetString(File.ReadAllBytes(Fixture("one-sentence-with-packed-objects.pdf")));
        Assert.Contains("/Columns 4 /Predictor 12 >>", packed);
        var tableWithoutEnd = Latin(packed.Replace("/Columns 4 /Predictor 12 >>", "/Columns 0 /Predictor 2  >>", StringComparison.Ordinal));
        Assert.Equal(refused, await DocumentText.WithinAsync(() => OfPdf(tableWithoutEnd), TimeSpan.FromSeconds(15), CancellationToken.None));
    }

    [Fact]
    public void A_pdf_that_goes_round_in_a_circle_or_nests_without_end_is_refused_and_does_not_stop_the_hub()
    {
        // A list of pages that names itself as its own page.
        var roundPages = Pdf(Latin(Catalog), Latin("<< /Type /Pages /Kids [2 0 R 3 0 R] /Count 2 >>"), Latin(Page), Stream(Latin(Text)), Latin(Font));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(roundPages));

        // A drawing that draws itself.
        const string pageWithADrawing =
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << /Font << /F1 5 0 R >> /XObject << /X1 6 0 R >> >> /Contents 4 0 R >>";
        var drawing = Stream(Latin("/X1 Do"), "/Type /XObject /Subtype /Form /BBox [0 0 612 792] /Resources << /XObject << /X1 6 0 R >> >> ");
        var roundDrawing = Pdf(Latin(Catalog), Latin(Pages), Latin(pageWithADrawing), Stream(Latin(Text + " /X1 Do")), Latin(Font), drawing);
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(roundDrawing));

        // A hundred thousand lists, one inside the other, where the page must read them.
        const int depth = 100_000;
        var deepContent = OnePage(Stream(Latin(Text + "\n" + new string('[', depth) + new string(']', depth) + " TJ")));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(deepContent));
        const string pageWithDeepResources = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources 6 0 R /Contents 4 0 R >>";
        var deepResources = Pdf(
            Latin(Catalog), Latin(Pages), Latin(pageWithDeepResources), Stream(Latin(Text)), Latin(Font),
            Latin(string.Concat(Enumerable.Repeat("<< /A ", depth)) + "1" + string.Concat(Enumerable.Repeat(" >>", depth))));
        Assert.Equal(((string?)null, DocumentText.PdfNotAsTheFormatSays), OfPdf(deepResources));
    }

    [Fact]
    public void A_page_with_far_more_letters_than_the_limit_is_too_long()
    {
        var letters = Latin("BT /F1 11 Tf 72 700 Td (" + new string('a', 100_000) + ") Tj ET");

        Assert.Equal(((string?)null, EvidenceFiles.TooLong(Limit)), OfPdf(OnePage(Stream(Packed(letters), "/Filter /FlateDecode "))));
    }

    [Fact]
    public void A_sign_the_file_gives_no_meaning_for_is_said_as_something_that_is_not_text()
    {
        // A font that says of the letter A that it is a sign of a private range, as the bullet
        // of a symbol font is in a PDF that Word made.
        const string map =
            "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n" +
            "/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n" +
            "1 begincodespacerange\n<00> <FF>\nendcodespacerange\n2 beginbfchar\n<41> <F0B7>\n<67> <0007>\nendbfchar\n" +
            "endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend";
        var widths = string.Join(' ', Enumerable.Repeat("500", 91));
        var file = Pdf(
            Latin(Catalog), Latin(Pages), Latin(Page), Stream(Latin("BT /F1 11 Tf 72 700 Td (A charge) Tj ET")),
            Latin("<< /Type /Font /Subtype /TrueType /BaseFont /Tamarack /FirstChar 32 /LastChar 122 /Widths [" + widths + "] " +
                  "/FontDescriptor 7 0 R /Encoding /WinAnsiEncoding /ToUnicode 6 0 R >>"),
            Stream(Latin(map)),
            Latin("<< /Type /FontDescriptor /FontName /Tamarack /Flags 32 /FontBBox [0 -200 1000 900] /ItalicAngle 0 /Ascent 900 /Descent -200 /CapHeight 700 /StemV 80 >>"));

        // And of the letter g that it is a sign that rings a bell, which is no text either.
        Assert.Equal((DocumentText.NotText + " char" + DocumentText.NotText + "e", (string?)null), OfPdf(file));
    }

    // ---- The wait ----

    // ---- Memory that ran out ----

    [Fact]
    public void A_reading_whose_memory_lasted_says_what_it_read()
    {
        Assert.Equal(("a text", (string?)null), DocumentText.WhileMemoryLasts(() => ("a text", null)));
        Assert.Equal(((string?)null, DocumentText.PdfProtected), DocumentText.WhileMemoryLasts(() => (null, DocumentText.PdfProtected)));

        // What a reading throws and catches is its own business, as long as it is not memory.
        Assert.Equal(("a text", (string?)null), DocumentText.WhileMemoryLasts(() =>
        {
            try
            {
                throw new InvalidDataException("a part that is not as the format says");
            }
            catch (InvalidDataException)
            {
                return ("a text", null);
            }
        }));
    }

    [Fact]
    public void A_reading_that_ran_out_of_memory_is_not_given_as_a_reading_whatever_it_came_back_with()
    {
        // The library catches it and goes on with less than the file holds. What comes out is
        // then a text with a hole, or the reason of a damaged file, and neither is true.
        static (string? Text, string? NotRead) Swallowed((string? Text, string? NotRead) then)
        {
            try
            {
                throw new OutOfMemoryException();
            }
            catch (OutOfMemoryException)
            {
                return then;
            }
        }

        var memory = ((string?)null, DocumentText.NeedsTooMuchMemory);
        Assert.Equal(memory, DocumentText.WhileMemoryLasts(() => Swallowed(("a text with a hole", null))));
        Assert.Equal(memory, DocumentText.WhileMemoryLasts(() => Swallowed((null, DocumentText.PdfNotAsTheFormatSays))));
        Assert.Equal(memory, DocumentText.WhileMemoryLasts(() => Swallowed((null, EvidenceFiles.TooLong(Limit)))));

        // And when nothing catches it, it is said the same way.
        Assert.Equal(memory, DocumentText.WhileMemoryLasts(() => throw new OutOfMemoryException()));
        // A kind of it that .NET throws when it knows beforehand that the memory is not there.
        Assert.Equal(memory, DocumentText.WhileMemoryLasts(() => throw new InsufficientMemoryException()));
    }

    [Fact]
    public void Memory_that_ran_out_somewhere_else_is_not_laid_on_this_reading()
    {
        // On another thread, while this reading stands: another reading of the same process.
        Assert.Equal(("a text", (string?)null), DocumentText.WhileMemoryLasts(() =>
        {
            var other = new Thread(() =>
            {
                try
                {
                    throw new OutOfMemoryException();
                }
                catch (OutOfMemoryException)
                {
                }
            });
            other.Start();
            other.Join();
            return ("a text", null);
        }));

        // Before this reading, on the same thread: the reading before it.
        Assert.Equal(((string?)null, DocumentText.NeedsTooMuchMemory), DocumentText.WhileMemoryLasts(() => throw new OutOfMemoryException()));
        Assert.Equal(("a text", (string?)null), DocumentText.WhileMemoryLasts(() => ("a text", null)));
    }

    [Fact]
    public async Task A_reading_that_is_not_done_in_time_is_given_up_and_the_file_says_so()
    {
        using var release = new ManualResetEventSlim();

        var given = await DocumentText.WithinAsync(
            () =>
            {
                release.Wait(TimeSpan.FromSeconds(30));
                return ("too late", null);
            },
            TimeSpan.FromMilliseconds(50), CancellationToken.None);
        release.Set();

        Assert.Equal(((string?)null, DocumentText.TookTooLong(TimeSpan.FromMilliseconds(50))), given);
        Assert.Equal("Taking the text out of it took longer than Gatehouse waits (20 seconds).", DocumentText.TookTooLong(DocumentText.TimeAtMost));
        Assert.Equal(
            ("in time", (string?)null),
            await DocumentText.WithinAsync(() => ("in time", null), TimeSpan.FromSeconds(30), CancellationToken.None));
    }

    [Fact]
    public async Task A_reading_that_fails_after_it_was_given_up_harms_nothing()
    {
        using var release = new ManualResetEventSlim();

        var given = await DocumentText.WithinAsync(
            () =>
            {
                release.Wait(TimeSpan.FromSeconds(30));
                throw new InvalidOperationException("after the wait");
            },
            TimeSpan.FromMilliseconds(50), CancellationToken.None);
        release.Set();

        Assert.Null(given.Text);
        // A reading that is stopped from outside says that it was stopped, and is no reason on a card.
        using var stopped = new CancellationTokenSource();
        stopped.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => DocumentText.WithinAsync(
            () =>
            {
                Thread.Sleep(200);
                return ("late", null);
            },
            TimeSpan.FromSeconds(30), stopped.Token));
    }
}
