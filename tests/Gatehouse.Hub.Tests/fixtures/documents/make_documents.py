"""Makes the Word and PDF files of this folder. Run once, by hand, when a file must change:

    python3 tests/Gatehouse.Hub.Tests/fixtures/documents/make_documents.py

Nothing here ships and no test runs it: the tests read the files it made. Every text is
invented. The four documents are the files of the register entries that carry files
(register/off-board), so a test can hold the words the hub takes out of a Word file or a PDF
against the words of the text file an evaluation run was judged with.

It needs python-docx, reportlab, pikepdf, Pillow and playwright with its Chromium, and on the path:
soffice (LibreOffice), wkhtmltopdf and qpdf. The files are made by more than one program on
purpose: a reader that reads the files of one program only has shown little.
"""

import html
import json
import pathlib
import shutil
import subprocess
import tempfile

import docx
import pikepdf
from reportlab.lib.pagesizes import letter
from reportlab.lib.styles import getSampleStyleSheet
from reportlab.pdfgen import canvas
from reportlab.platypus import Paragraph, SimpleDocTemplate, Spacer

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[3]

# The file of a register entry, the program that makes the Word file and the one that makes the PDF.
DOCUMENTS = [
    ("lost-item-charge-adjuster-with-files", "training-record.md", "python-docx", "libreoffice"),
    ("lost-item-charge-adjuster-with-files", "review-of-charges-2026-first-half.md", "python-docx", "libreoffice"),
    ("study-room-booking-suspender-with-files", "review-of-suspensions-2026-third-quarter.md", "libreoffice", "wkhtmltopdf"),
    ("study-room-booking-suspender-with-files", "record-of-consultations.txt", "libreoffice", "reportlab"),
]


def parts_of(text):
    """The title, when the first line is one, and the paragraphs."""
    paragraphs = [block.strip() for block in text.split("\n\n") if block.strip()]
    title = paragraphs.pop(0)[2:] if paragraphs[0].startswith("# ") else None
    return title, paragraphs


def as_html(title, paragraphs):
    head = f"<h1>{html.escape(title)}</h1>" if title else ""
    body = "".join(f"<p>{html.escape(paragraph).replace(chr(10), '<br>')}</p>" for paragraph in paragraphs)
    return f"<!doctype html><html><head><meta charset='utf-8'><title></title></head><body>{head}{body}</body></html>"


def soffice(source, kind, folder):
    subprocess.run(["soffice", "--headless", "--convert-to", kind, "--outdir", str(folder), str(source)],
                   check=True, capture_output=True, timeout=180)


def word_file(title, paragraphs, program, target, work):
    if program == "python-docx":
        document = docx.Document()
        if title:
            document.add_heading(title, level=1)
        for paragraph in paragraphs:
            lines = paragraph.split("\n")
            added = document.add_paragraph(lines[0])
            for line in lines[1:]:
                added.add_run().add_break()
                added.add_run(line)
        document.save(target)
    else:
        page = work / (target.stem + ".html")
        page.write_text(as_html(title, paragraphs), encoding="utf-8")
        soffice(page, "docx:MS Word 2007 XML", work)
        shutil.copy(work / (target.stem + ".docx"), target)


def pdf_file(title, paragraphs, program, word, target, work):
    if program == "libreoffice":
        soffice(word, "pdf", work)
        shutil.copy(work / (word.stem + ".pdf"), target)
    elif program == "wkhtmltopdf":
        page = work / (target.stem + ".html")
        page.write_text(as_html(title, paragraphs), encoding="utf-8")
        subprocess.run(["wkhtmltopdf", "--quiet", str(page), str(target)], check=True, capture_output=True, timeout=180)
    else:
        styles = getSampleStyleSheet()
        story = [Paragraph(html.escape(title), styles["Heading1"])] if title else []
        for paragraph in paragraphs:
            story += [Paragraph(html.escape(paragraph).replace("\n", "<br/>"), styles["BodyText"]), Spacer(1, 6)]
        SimpleDocTemplate(str(target), pagesize=letter, title="", author="").build(story)


def one_page(target, draw):
    page = canvas.Canvas(str(target), pagesize=letter)
    page.setTitle("")
    draw(page)
    page.showPage()
    page.save()


SENTENCE = "The library reviewed the charges of the adjuster in August 2026."


def plain(page):
    page.setFont("Helvetica", 11)
    page.drawString(72, 700, SENTENCE)


def refusals(work):
    """One small PDF for each reason the hub does not read a PDF, and two that look like one
    of them and are read."""
    good = work / "good.pdf"
    one_page(good, plain)

    # A password to open it, and limits without a password to open it.
    for name, user, more in (("protected-with-a-password.pdf", "open-sesame", []),
                             ("protected-with-limits.pdf", "", ["--extract=n"])):
        subprocess.run(["qpdf", "--encrypt", user, "owner-word", "256", *more, "--", str(good), str(HERE / name)], check=True)

    # A layer that is switched off: a reader shows the sentence, the file holds one more.
    with pikepdf.open(good) as pdf:
        layer = pdf.make_indirect(pikepdf.Dictionary(Type=pikepdf.Name.OCG, Name="A layer that is off"))
        pdf.Root.OCProperties = pikepdf.Dictionary(
            OCGs=[layer], D=pikepdf.Dictionary(OFF=[layer], Order=[layer]))
        page = pdf.pages[0]
        page.Resources.Properties = pikepdf.Dictionary(L1=layer)
        more = b"\n/OC /L1 BDC BT /F1 11 Tf 72 660 Td (Every charge was found to be right.) Tj ET EMC\n"
        page.contents_add(pdf.make_stream(more), prepend=False)
        pdf.save(HERE / "with-a-layer-that-is-off.pdf")

    # A form with a field a person fills in.
    def form(page):
        plain(page)
        page.acroForm.textfield(name="reviewer", x=72, y=640, width=200, height=20, value="A. Reviewer", borderStyle="inset")
    one_page(HERE / "form-with-a-field.pdf", form)

    # A form whose one field is a signature: nothing a person filled in. It is read.
    with pikepdf.open(good) as pdf:
        field = pdf.make_indirect(pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Widget, FT=pikepdf.Name.Sig, T="Signature1",
            Rect=[72, 600, 272, 640], F=4, P=pdf.pages[0].obj))
        pdf.pages[0].Annots = pdf.make_indirect(pikepdf.Array([field]))
        pdf.Root.AcroForm = pdf.make_indirect(pikepdf.Dictionary(Fields=[field], SigFlags=1))
        pdf.save(HERE / "form-with-a-signature-only.pdf")

    # A form whose one field is a button: nothing a person filled in. It is read.
    with pikepdf.open(good) as pdf:
        field = pdf.make_indirect(pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Widget, FT=pikepdf.Name.Btn, Ff=65536, T="Print",
            Rect=[72, 600, 172, 630], F=4, P=pdf.pages[0].obj))
        pdf.pages[0].Annots = pdf.make_indirect(pikepdf.Array([field]))
        pdf.Root.AcroForm = pdf.make_indirect(pikepdf.Dictionary(Fields=[field]))
        pdf.save(HERE / "form-with-a-button-only.pdf")

    # A form whose field stands inside a group of fields.
    with pikepdf.open(good) as pdf:
        group = pdf.make_indirect(pikepdf.Dictionary(T="review"))
        field = pdf.make_indirect(pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Widget, FT=pikepdf.Name.Tx, T="reviewer", V="A. Reviewer",
            Rect=[72, 600, 272, 630], F=4, P=pdf.pages[0].obj, Parent=group))
        group.Kids = pikepdf.Array([field])
        pdf.pages[0].Annots = pdf.make_indirect(pikepdf.Array([field]))
        pdf.Root.AcroForm = pdf.make_indirect(pikepdf.Dictionary(Fields=[group]))
        pdf.save(HERE / "form-with-a-field-in-a-group.pdf")

    # Text put on top of the page: as a note, as a stamp and as a watermark. And a link, which
    # is a note that holds no text: read.
    for name, note in (
        ("with-text-on-top.pdf", pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.FreeText, Rect=[72, 600, 400, 630],
            Contents="DRAFT. Not approved.", DA="/Helv 11 Tf 0 g", F=4)),
        ("with-a-stamp.pdf", pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Stamp, Rect=[72, 600, 272, 650], Name=pikepdf.Name.Draft, F=4)),
        ("with-a-watermark-on-top.pdf", pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Watermark, Rect=[72, 300, 540, 500], F=4)),
        ("with-a-link.pdf", pikepdf.Dictionary(
            Type=pikepdf.Name.Annot, Subtype=pikepdf.Name.Link, Rect=[72, 695, 400, 712], Border=[0, 0, 0],
            A=pikepdf.Dictionary(S=pikepdf.Name.URI, URI="https://tamarack.invalid/review"))),
    ):
        with pikepdf.open(good) as pdf:
            pdf.pages[0].Annots = pdf.make_indirect(pikepdf.Array([pdf.make_indirect(note)]))
            pdf.save(HERE / name)

    # Text in the mode that draws nothing, as the text layer of a scan: a reader shows a grey
    # box, and the file holds a sentence under it.
    def layer_under_a_picture(page):
        page.setFillGray(0.85)
        page.rect(72, 600, 400, 120, fill=1, stroke=0)
        text = page.beginText(80, 660)
        text.setFont("Helvetica", 11)
        text.setTextRenderMode(3)
        text.textLine("Every charge was found to be right.")
        page.drawText(text)
    one_page(HERE / "text-that-is-not-drawn.pdf", layer_under_a_picture)

    # Text that is used as the edge of what is drawn after it, and not drawn itself.
    def text_as_an_edge(page):
        plain(page)
        text = page.beginText(72, 660)
        text.setFont("Helvetica", 11)
        text.setTextRenderMode(7)
        text.textLine("Every charge was found to be right.")
        page.drawText(text)
    one_page(HERE / "text-used-as-an-edge.pdf", text_as_an_edge)

    # Pages that hold a drawing and no text, as a scan without a text layer.
    def picture(page):
        page.setFillGray(0.85)
        page.rect(72, 600, 400, 120, fill=1, stroke=0)
    one_page(HERE / "pictures-only.pdf", picture)

    # More pages than the hub reads, each with a few words.
    many = canvas.Canvas(str(HERE / "two-hundred-and-one-pages.pdf"), pagesize=letter)
    many.setTitle("")
    for number in range(1, 202):
        many.setFont("Helvetica", 11)
        many.drawString(72, 700, f"Page {number}.")
        many.showPage()
    many.save()

    # The plain page itself: what the others are made from, and what the damaged ones are cut from.
    shutil.copy(good, HERE / "one-sentence.pdf")

    # The same page as two other ways of writing a PDF keep it, both of them good files: with
    # its objects and its table packed in streams, and laid out to be shown while it loads.
    subprocess.run(["qpdf", "--object-streams=generate", str(good), str(HERE / "one-sentence-with-packed-objects.pdf")], check=True)
    subprocess.run(["qpdf", "--linearize", str(good), str(HERE / "one-sentence-laid-out-for-the-web.pdf")], check=True)


def by_the_engine_of_a_browser(title, paragraphs, target):
    """A PDF as Chrome and Edge print one, by their engine."""
    from playwright.sync_api import sync_playwright
    with sync_playwright() as play:
        browser = play.chromium.launch()
        page = browser.new_page()
        page.set_content(as_html(title, paragraphs))
        page.pdf(path=str(target), format="Letter")
        browser.close()


def beside_a_picture(work):
    """A sentence and a photograph on one page, by two programs. The photograph is kept in the
    PDF as a JPEG, a way of packing that is made for pictures. The hub reads the sentence and
    never unpacks the picture."""
    import base64
    from PIL import Image
    from playwright.sync_api import sync_playwright

    # No photograph of anything: shades of grey, worked out from the place of each dot.
    photograph = work / "photograph.jpg"
    image = Image.new("L", (320, 200))
    image.putdata([(x * 3 + y * 2 + (x * y) % 37) % 256 for y in range(200) for x in range(320)])
    image.save(photograph, "JPEG", quality=80)
    sentence = "The reading room on the second floor, as it was on 4 September 2026."

    document = docx.Document()
    document.add_paragraph(sentence)
    document.add_picture(str(photograph))
    word = work / "text-beside-a-photograph.docx"
    document.save(word)
    soffice(word, "pdf", work)
    shutil.copy(work / "text-beside-a-photograph.pdf", HERE / "text-beside-a-photograph.pdf")

    data = base64.b64encode(photograph.read_bytes()).decode("ascii")
    page_text = ("<!doctype html><html><head><meta charset='utf-8'><title></title></head><body>"
                 f"<p>{html.escape(sentence)}</p><img src='data:image/jpeg;base64,{data}'></body></html>")
    with sync_playwright() as play:
        browser = play.chromium.launch()
        page = browser.new_page()
        page.set_content(page_text)
        page.pdf(path=str(HERE / "text-beside-a-photograph-by-a-browser.pdf"), format="Letter")
        browser.close()


def main():
    with tempfile.TemporaryDirectory() as folder:
        work = pathlib.Path(folder)
        for entry, name, word_by, pdf_by in DOCUMENTS:
            files = json.loads((ROOT / "register" / "off-board" / f"{entry}.json").read_text(encoding="utf-8"))["files"]
            text = next(file["text"] for file in files if file["name"] == name)
            title, paragraphs = parts_of(text)
            stem = pathlib.Path(name).stem
            word = HERE / f"{stem}.docx"
            word_file(title, paragraphs, word_by, word, work)
            pdf_file(title, paragraphs, pdf_by, word, HERE / f"{stem}.pdf", work)
            print(f"{stem}: Word by {word_by}, PDF by {pdf_by}")
            if stem == "training-record":
                by_the_engine_of_a_browser(title, paragraphs, HERE / "training-record-by-a-browser.pdf")
        refusals(work)
        beside_a_picture(work)
    for file in sorted(HERE.iterdir()):
        if file.suffix in (".docx", ".pdf"):
            print(f"{file.stat().st_size:>8} {file.name}")


if __name__ == "__main__":
    main()
