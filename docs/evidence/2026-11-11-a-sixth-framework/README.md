# A sixth framework, live (11 November 2026)

Essential outcome 4B asks that an organization can hold a system against other frameworks than the five the challenge names. This folder is the proof for one: the Guide on the use of generative artificial intelligence of the Treasury Board of Canada Secretariat. The card and its system are invented. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 16:40 | The product was changed once so that its manifest takes any document and a card may name any instrument the pinned snapshot holds | Pull request 164, deployed | The repository |
| 16:40 | The guide was added to `standards/manifest.json`. The first dry run read its page: 58 chunks, and red, because a document without reviewed roles cannot be published | Pull request 166 | Workflow run 43104203700 |
| 18:54 | Each chunk got a role in `standards/roles/guide-on-the-use-of-generative-artificial-intelligence.json`: 9 judged, 1 attached, 7 context, 41 dropped. The second dry run was green and printed the 17 texts a publish adds, which were read | Pull request 169 | Workflow run 43122615104 |
| 19:01 | The snapshot was published: `snap-0dc5fea249299ab9`, 381 chunks | Pull request 177 | Workflow run 43124179312 |
| 19:04 | The pin was moved to the new snapshot and the hub restarted | Qussai, in Cloud Shell | The log |
| 19:09 | The check of the register: the hub assesses against the new snapshot, and no approved system is affected. Card 6: "Nothing an assessment of this system reads differs" | Pull request 178 | Workflow run 43125051216 |
| 19:16 | In one save, the field Gatehouse Frameworks of card 6 got the name of the guide after a semicolon, and the card was moved to Drafting | Qussai, on the board | File 2 |
| 19:18 | The hub assessed card 6: 39 requirements across 6 instruments, where it was 30 across 5. Nine are on the guide | The hub | Files 1 and 2 |
| 19:19 | The card was approved | Qussai, on the board | Files 1 and 2 |
| 19:21 | The record was read through the read door | Pull request 182 | Workflow run 43126664316, file 1 |

Between 16:40 and 19:21 no code of the product changed for this framework: a manifest entry, a role file, and the numbers in two tests that count chunks.

What the files show:

* File 1: the run, its 39 findings by result, the scope decisions, the file of the card, the Finding work items and the approval, as the pipeline read them. Then the nine findings on the guide: each has a result, a confidence and a link to its place on the page of the guide.
* File 2: the card before and after the save, the first lines of the note of the assessment, and the note of the approval, as the board gives them.

What the files do not show, and what is not claimed:

* How well the nine findings are judged. No expected findings exist for the guide, so their error is not measured. For the five instruments it is, at about one finding in ten.
* Eight of the nine are "unable to determine". The registration of card 6 is three sentences long and was not written with the guide in mind. That is the honest result, not a weak one: the hub says what the registration does not show.
* The texts of the guide hold the words "Footnote 23" where the page shows a small number. The parser keeps the hidden word of the link. It is on the list.
* The note of the assessment does not say why the guide was read. It was read because the card names it.
* A picture of the card. The session reads the board and cannot keep a picture.
