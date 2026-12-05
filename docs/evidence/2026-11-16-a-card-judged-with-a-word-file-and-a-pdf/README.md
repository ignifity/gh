# A card of the board judged with a Word file and a PDF (16 November 2026)

Since 14 November the judge reads the text files of a card as evidence (`docs/evidence/2026-11-14-a-card-judged-with-its-files`). A department does not keep its proof in text files. It keeps it in Word files and PDFs. Since 15 November the hub takes the text out of a Word file and out of a PDF, whole or not at all, scans it and gives it to the judge (pull request 333; `docs/evidence-and-measures-design.md`, section 4.12). Until this day only tests held that. This folder keeps the first card of the board that carried such files.

The card is card 634. The owner made it as a copy of card 13, Tamarack Study Room Booking Suspender, with none of its files, links or child cards. Three files went on it: the review of the suspensions of a quarter as a Word file, the record of the consultations before launch as a PDF, and a floor plan as a PDF that holds a drawing and no text. The first two hold the words of the two text files card 13 was judged with on 14 November. So the run can be held against the same answers, and against that run.

The system, the library and the three files are invented. The session made the files: the Word file with LibreOffice, the two PDFs with ReportLab. The owner attached them as they were sent.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 15 Nov, 19:01 | The hub that reads a Word file and a PDF was deployed | The merge of pull request 333 | Workflow run 43777614801. The record of the run names the commit of the hub |
| 16 Nov, 10:16 | Card 13 was copied to a new card, 634, with no attachment, no link and no child card | Qussai, on the board | His picture of the dialog in the session. File 1: each file of the new card was attached at its revision 1 |
| 10:17 | Three files were attached to card 634, and the card was moved to Drafting | Qussai, on the board | File 1: the record names each file, its size, its hash, who attached it and when |
| 10:18 | The hub assessed the card: run-d830359a700c6c61, 62 findings, 51 Finding work items | The hub | File 1 |
| 10:25 | The run was read through the door, with the record whole, and the read held the text the judge was given against the register | Pull request 336 | Workflow run 43896046357, file 1 |
| 10:29 | The findings were held against the answers | The session | File 2. File 3 keeps what a grade reads |

## What was expected, and what came

The expectations were logged before the card existed (`docs/decisions.md`, the entry of pull request 333, points (a) to (h)), and three more before the read (the entry of pull request 336).

| Expected | What came |
|---|---|
| (a) The hub keeps the three files under the hash of their content | It did: 3 attached, 3 kept |
| (b) The judge reads two. The record says of the Word file and of the PDF that each was read, and of the floor plan that it holds no text | As expected. Of the floor plan the record says: "It holds no text. When its pages are pictures, as in a scan, Gatehouse does not read them." |
| (c) The evidence file keeps the text the judge was given of both documents, and the words of each are the words of the text file of the register, one for one and in their order | They are: 297 words of the Word file and 207 words of the PDF. The read held this itself and would have been red on one word |
| (d) Between 25 and 45 findings quote a file, and the hub names the file of each quote | 32 of 62. By source: the registration 46, the PDF 17, the Word file 22 |
| (e) Against the draft answers no more than 6 of 62 findings are wrong, and none at high confidence. The five rows that only a file can settle are held one by one | 3 of 62 are wrong, 4.8 percent, none at high confidence. 5 of the 5 rows came as the answers expect |
| (f) A file that Word made may come back as not read | Not tried. The hash the hub recorded for each file is the hash of the file as the session made it. So no file of the card was saved again, by Word or by another program |
| (g) The fields the hub wrote on card 13 are on the copy until the hub writes them anew. The record is what counts | The record is a new one, started at revision 2 of card 634, and names no decision. The session did not read the fields of the card |
| (h) The daily check of the register says twelve systems where it said eleven | Not read when this page was written: the check of 16 November had not come |
| The run stands as DraftPendingApproval, was made by the hub at commit 5387765, and its record is what the published interface says | All three are so |

## The run against the answers

The answers are those of the entry `study-room-booking-suspender-with-files`: the same system with the same words in two text files. They are a draft that no person approved.

* The four scope decisions are right.
* Of 62 findings 50 are exact, 9 are accepted as the second reading and 3 are wrong: 4.8 percent. None is wrong at high confidence, and the 12 findings at high confidence are all right. The run of card 13 with the text files had 4 wrong of 62, and the five graded runs had 7.4 percent.
* The three that are wrong are all of the Directive on Automated Decision-Making. On 6.1.2 the answers expect partially met and the run says unable to determine, at low confidence. On 6.2.2.1 and on 6.5.2 the answers expect unable to determine and the run says partially met, at medium confidence.
* All five rows that only a file can settle came as the answers expect. On card 13 the fifth, counsel from the concept stage (6.3.12), came as partially met. Here it came as met, at medium confidence, and it quotes the registration and the PDF.
* The run quotes 140 passages. 129 are in the registration or in a file word for word, 2 differ by a capital letter, and 3 carry the label of a field in front. 6 change a word. Five findings quote a sentence that begins with "The officer asked" as "The privacy officer asked", and one quotes "Counsel read the notice" as "legal counsel read the notice".
* The hub names these 6 passages itself, each on its finding, as the words of no source. All six findings are at medium confidence. It is the first time on a card that a person sent: until now only an evaluation run showed it.
* The hub lowered one finding from high to medium confidence (6.3.13). One of its three quotes begins with a capital letter where the Word file has a small one, in the middle of a sentence. For a high confidence every quote must be the words of the source to the letter.

## What it shows, and what it does not

It shows that on the live board a Word file and a PDF of a card reach the judge as text, that a finding can rest on them, and that the record says which file each quote comes from, by the hash of the file itself. It shows that the text the judge was given is kept, and that it is the text of the document, word for word. It shows that a PDF with no text is kept and not read, and that the card says why. And it shows on a real card that a quote with a changed word is named on its finding.

It does not show a file that Microsoft Word itself saved. The Word file of the card was made with LibreOffice and the PDF with ReportLab, and the owner attached them as they were. The hub reads strictly, and what it does with a file of Word is still to see.

It does not show much about the error. It is one card and one run, and the answers are a draft that no person approved. No answer was changed after the run. The rows that differ go to the review of the person who approves the answers.

It does not show an approval. When this page was written the card waited for the review of its owner.

It does not show a scan, a workbook, slides or a file in the older format of Word. These are kept under their hash, and the judge does not read them.

The session did not read the card itself: not the comment of the hub and not the 51 Finding work items. What stands here is what the record of the hub says, read through the door.

The grade rests on one thing the read does not show: that the card holds the registration of the entry. The record names the hash of the registration and not its text. What supports it: the card is a copy of card 13, and 66 passages the run quotes are in the registration of the entry word for word.
