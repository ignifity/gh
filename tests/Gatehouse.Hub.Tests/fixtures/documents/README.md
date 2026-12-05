# The Word and PDF files of the tests

These files are what `DocumentTextTests` and `FilesAsEvidenceTests` read. Every text in them is invented: Tamarack Public Library does not exist, and neither do its systems or its people.

`make_documents.py` made them, on 15 November 2026. It is kept so that a file can be made again. No test runs it, and nothing here ships.

## The four documents

Each is a file of a register entry that carries files (`register/off-board`), made into a Word file and into a PDF. The graded runs were judged with the text files. A test holds that the words the hub takes out of each Word file and each PDF are the words of the text file.

| Document | The Word file was made by | The PDF was made by |
|---|---|---|
| `training-record` | python-docx 1.2.0 | LibreOffice 24.2.7.2, from the Word file |
| `review-of-charges-2026-first-half` | python-docx 1.2.0 | LibreOffice 24.2.7.2, from the Word file |
| `review-of-suspensions-2026-third-quarter` | LibreOffice 24.2.7.2, from a web page | wkhtmltopdf 0.12.6, from the same web page |
| `record-of-consultations` | LibreOffice 24.2.7.2, from a web page | reportlab 5.0.1 |

A fifth program made one more PDF, `training-record-by-a-browser.pdf`: the engine with which Chrome and Edge print a page to a PDF (Chromium, driven by Playwright).

None was made by Microsoft Word or by Adobe Acrobat. A file that Word saved is read on the live board, not here.

## The small PDFs

Each is small, and each is there for one reason the hub does not read a PDF, or for a thing that only looks like such a reason. They were made with reportlab 5.0.1, pikepdf 10.16.0 and qpdf 11.9.0.

| File | What it is | The hub |
|---|---|---|
| `one-sentence.pdf` | A page with one sentence. The others are made from it | Reads it |
| `one-sentence-with-packed-objects.pdf` | The same page with its objects and its table packed in streams, as many programs write a PDF (qpdf) | Reads it |
| `one-sentence-laid-out-for-the-web.pdf` | The same page laid out to be shown while it loads (qpdf) | Reads it |
| `protected-with-a-password.pdf` | It asks for a password when it is opened (qpdf) | Does not read it |
| `protected-with-limits.pdf` | It opens without a password and forbids taking its text out (qpdf) | Does not read it |
| `with-a-layer-that-is-off.pdf` | A second sentence stands in a layer that is switched off (pikepdf) | Does not read it |
| `form-with-a-field.pdf` | A form with a field that holds a name (reportlab) | Does not read it |
| `form-with-a-field-in-a-group.pdf` | A form whose field stands inside a group of fields (pikepdf) | Does not read it |
| `form-with-a-signature-only.pdf` | A form whose one field is a signature (pikepdf) | Reads it |
| `form-with-a-button-only.pdf` | A form whose one field is a button (pikepdf) | Reads it |
| `with-text-on-top.pdf` | A note on top of the page says that the document is a draft (pikepdf) | Does not read it |
| `with-a-stamp.pdf` | A stamp on top of the page (pikepdf) | Does not read it |
| `with-a-watermark-on-top.pdf` | A watermark put on top of the page as a note (pikepdf) | Does not read it |
| `with-a-link.pdf` | A link, which is a note that holds no text (pikepdf) | Reads it |
| `text-that-is-not-drawn.pdf` | A grey box, and under it a sentence in the mode that draws nothing, as the text layer of a scan (reportlab) | Does not read it |
| `text-used-as-an-edge.pdf` | A sentence that is the edge of what is drawn after it, and is not drawn itself (reportlab) | Does not read it |
| `pictures-only.pdf` | A drawing and no text, as a scan | Finds no text in it |
| `two-hundred-and-one-pages.pdf` | One page more than the hub reads (reportlab) | Does not read it |

## A sentence beside a photograph

Two PDFs hold one sentence and one photograph on a page: `text-beside-a-photograph.pdf`, made by LibreOffice 24.2.7.2 from a Word file of python-docx 1.2.0, and `text-beside-a-photograph-by-a-browser.pdf`, made by the engine of Chrome and Edge. The photograph shows nothing: shades of grey, worked out from the place of each dot (Pillow 12.3.0). Each PDF keeps it as a JPEG, a way of packing that is made for pictures and that the hub does not unpack. The hub reads the sentence, and never unpacks the picture.

The files that are made to harm, a file that unpacks to a gigabyte or a page that goes round in a circle, are not kept here. The tests make them, part by part, so that each test shows the one thing it is about.
