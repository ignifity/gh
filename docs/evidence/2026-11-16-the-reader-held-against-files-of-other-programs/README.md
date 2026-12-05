# The reader held against files that other programs made (16 November 2026)

Since 15 November the hub takes the text out of a Word file and out of a PDF (`docs/evidence-and-measures-design.md`, section 4.12). Its tests read files made by seven programs, and none of them is Microsoft Word. The first live card, on 16 November, carried a Word file made by LibreOffice and a PDF made by ReportLab. So nothing had shown what the reader does with the files a department has.

On 16 November the session gave the reader the files of two public collections, in its own workspace. This folder keeps what came of it. It is not a proof on the live board, and it is not a test of CI: no file of the collections is kept in this repository.

| Collection | What it is | What was read |
|---|---|---|
| The test documents of Apache POI, folder `test-data/document`, commit 47dcff7 | 130 Word files. 99 name Microsoft Word, or Outlook, as the program that saved them: Word 2007 to Word of today, for Windows and for the Mac | File 1 |
| The test files of pdf.js, folder `test/pdfs`, commit bb1539a | 1,098 PDF files, each kept because it once showed a fault of a program that reads PDF. 39 came from Word: by Word itself, by the print to PDF of Windows, or by the add-in of Acrobat for Word | File 2 for the 39, file 3 for all |

The reader is the code of the hub, compiled as it is (`tools/local/survey`). Each file was held against a second reading by another program: for a Word file the text of its parts by the XML parser of Python, for a PDF the words of pdftotext.

## What came for the Word files that Word saved

* 81 of 99 were read. For 80 of them the reader gives the same words as the second reading, word for word. The one that differs holds 7 signs of a symbol font, which the reader says as the mark for what is no text.
* 13 hold no text in the body. The second reading finds none either: they are test files for a header, a picture or an empty table.
* 5 were refused, each for a reason the design names. 3 hold tracked changes that nobody settled. 1 holds a document type declaration and was made to attack a reader. 1 holds hidden text.
* 78 of the 81 are within the limit of the hub for one file, 12,000 characters.
* No file took longer than a third of a second.

So no file that Word saved was refused for being a file of Word.

## What came for the PDF files that came from Word

* 24 of 39 were read, 2 hold no text, and 13 were refused.
* For 21 of the 24 the reader gives the same words as pdftotext. Two of the three that differ are in Hebrew, and one holds a formula.
* **One refusal was a fault of the hub.** The file was made by the print to PDF of Windows. That program writes an end of line before each object and names the place of the end of line in its table, for every object. The hub held each place of the table against the bytes and took the file for damaged. So the hub refused every PDF that the printer of Windows makes, and its own advice for a refused PDF is to print it to a new one. It is mended in the same pull request as this page: the place may be the one end of a line before its object, and nothing more. The file is read since, and no other file of the 1,098 changed from read to refused.
* 6 are refused as not as the format says, and stay so. In 4 a line of the table names the place 0 for an object, after another program added notes to the file. 1 has a table that is not where the file says. 1 holds a font program the library does not read.
* 3 are refused for layers. In each every layer is shown. Two of them are a header and footer, and a background, of the kind Acrobat adds to a page as a layer.
* 2 are refused for text put on top of a page, and 1 is protected. Both are as designed.

## What came for all 1,098 PDF files, and the two files that end a reader

File 3 has the numbers.

* No file of the collection ended the reader of the hub, and none took longer than two and a half seconds. The reader read 436, found no text in 268 and refused 394, each with a reason.
* **Two files of the collection end the library when it reads them alone.** In one, two drawings of a page draw each other. In the other, a packed table names a width that is no number a width can be. Each time the stack of the process runs over, and .NET ends the process: no code can catch that. The reader of the hub had refused both first, for another fault each file has. That was luck.
* So the session made two files of about a thousand bytes that pass every check of the hub, one of each kind. **Each ended the process that read it.** Read inside the hub, as the hub read every document until this day, such a file ends the hub. The message of its card then comes back, and the hub ends again.
* It is mended in the same pull request: a document is read in a process of its own (`docs/spoke-design.md`, decision 50). One process then gave all 1,098 files and the two made to harm to readers of their own. For 1,097 of the 1,098 the answer is the answer of the reader inside the process, and the one that differs is read by neither: the next point says why. For the two the card would say that the reader stopped on this file, and the process that asked stood to the end.
* With no limit on its memory, the most one reader held is 316 megabytes, for a file of one and a half megabytes with 16,500 characters. For 99 files of 100 it is under 140. The hub has 512 megabytes for everything. So the reader of its own has a limit. The session first set it to 160 megabytes for what the reader reads. Then the owner read from Azure the most the hub itself had held in three days: 305. With the limit of 160 one reader held 219 megabytes in all, which is more than the room. The limit is 96 since, and the most a reader holds is 148, over the 53 files whose reading took the most memory.
* A file that needs more than the limit is not read, and the card says so: "It needs more memory than Gatehouse gives the reading of one file." It does not say that the file is damaged. That took a second mend. The library catches memory that ran out in one place and gives the packed bytes of a stream back, and the hub took that for a damaged file: a test of the new reason failed on 8 of 12 starts. The reader now watches for memory that ran out by itself, and a reading that ran out is never given as a reading.
* The same file must get the same answer each time. With a collection of memory in the background, a made file near the limit was read on 17 of 30 starts and not on 13. The reader now collects on the thread that reads, and each of eleven made files then got the same answer on every start, 16 or 20 starts each.
* All 1,098 files were given to readers of their own again with the limit of 96. The one whose answer differs is the file of 16,500 characters. It is not read either way: for its length inside the process, and for its memory in a reader of its own.

## What it shows, and what it does not

It shows that the reader takes the words out of the Word files that Word saved, from 2007 to today, and that it refuses the ones the design says it refuses. It shows that the PDF files Word makes are read, and it found the one kind that was not. And it shows that a file can end the process that reads it, which the tests of 15 November did not know: they held one drawing that draws itself, which the library catches, and not two that draw each other.

It does not show a card. A file that Word saved was still not judged on the live board.

It does not show the documents of a department. The files of both collections are small, and many were made to show a fault of another program. One file of the printer of Windows was read, and no file in French.

It does not hold the order of the words of a PDF, only which words there are.

## What the session found and did not change

Each of these is a refusal with a reason on the card, so nothing wrong is read. They are written down for the person who decides Phase 2.

1. **Hidden text that Word itself wrote.** The one Word file refused for hidden text holds the words "Top of Form". Word writes them, hidden, around a form that was pasted from a web page. The owner is asked to remove words they never wrote and do not see.
2. **A layer that is always shown.** A header, a footer, a watermark or a background that Acrobat adds is a layer. The hub refuses a file with layers, also when every layer is shown, because the library does not tell a layer that is off from one that is on.
3. **A line of the table that names the place 0.** Programs built on the PDF library of Chrome write it for an object nothing uses, when they save a file after a note was added. The hub holds every line of the table.
4. **A script written from right to left.** The reader gives the letters of a Hebrew PDF in the order they are drawn, which is not the order they are read. A Word file is not touched by this.
