# The standards knowledge base

How the assessment knows what the rules are. Week 3 builds it in three pieces; this file is the map.

## The pieces

| Piece | Where | What it does |
|---|---|---|
| Manifest | `standards/manifest.json` | Names the five minimum documents (challenge outcome 4A) with their official urls, any document the organization adds beside them (outcome 4B, 11 Nov 2026), and the documents it retired, each with the day and the reason (outcome 4A, 13 Nov 2026). The name is the canonical token used everywhere: the register's frameworks field, the documents table, the retrieval filter |
| Server | `infra/12-postgres.bicep` (operator run) | PostgreSQL Flexible Server `gatehousepg`, Entra only sign in, pgvector allowlisted, database `standards` |
| Schema | `db/standards-schema.sql` | documents, chunks, snapshots. A chunk is one requirement with a stable id, a version, a status and a deep source url. Only `published` chunks are retrievable |
| Indexer | next pull request | Fetches the manifest urls into the organization's Blob container, chunks them, embeds them, publishes a snapshot |

## An instrument beside the five

The five documents of the challenge notice are the floor: the manifest must hold them, and every system is assessed against them, whatever its card says. Beside them the organization adds what it wants to hold some of its systems against. No code changes for that (essential outcome 4B). The steps:

1. Add the document to `standards/manifest.json` by pull request: its name, its url, its type, and how its pages split. The name must be one a card can write alone in its frameworks field: no semicolon, no space at either end, and not a name that differs from another only by case or gives the same id.
2. Ask for a dry run of the indexer (`ops/indexer.json`). It lists every chunk the pages produce and says that none has a role.
3. Write `standards/roles/<document>.json` by pull request: a role for every chunk. A person decides what one system can meet or fail.
4. Dry run again, then publish. The snapshot has a new id.
5. Pin the hub to the new snapshot (App Configuration, the operator's step).
6. Name the document in the frameworks field of the cards it is for. A card may name any instrument the pinned snapshot holds, and the hub says which those are when a card names another.

What follows from the rules that already hold. A system whose card names the document is assessed against the five and that one; a system whose card does not is assessed against the five. Publishing the document sends no approved system back: no assessment reads it until a card names it, and naming it is an edit of the registration, which voids the approval of that card alone. A later change of the document touches only the systems that name it. The scope of the document for one system is decided by its own gates, if its role file names any.

What is not built: a way to make an added document part of the floor for every system. Today that is the list `AssessmentScope.Mandatory` in the code.

The first one, 11 November 2026: the Guide on the use of generative artificial intelligence (Treasury Board of Canada Secretariat). Its page gives 58 chunks by heading. What the roles say, and why:

* **Nine are judged**: privacy considerations, documentation requirements, and the seven issues with their best practices (protection of information, bias, quality, public servant autonomy, legal risks, distinguishing humans from machines, environmental impacts). Each is something the owner of one system can show. The introduction of the issues is read with each of the seven: it says who the two lists of practices are for, and that not every practice applies in every situation.
* **It has no gate.** The guide has no clause of scope. The nearest text is its definition of generative AI, and the scope question wants every part of a condition met, so a definition with examples would mostly come back as unable to determine. A card that names the guide is a person's statement that the system uses generative AI, and that decides. AI ethics works the same way.
* **The FASTER principles are context.** The issues hold the practices that put them to work. Judged as well, each would be found twice.
* **What the guide says about the scope of the Directive is context**, and is not attached to the Directive's clause 5.1. Attached, it would be read for every system, also for those whose cards do not name the guide.
* **The frequently asked questions are dropped, for now.** The page holds each question in the title of a panel that opens, and the parser does not read that title, so the three chunks hold answers without their questions. To mend in the parser; until then the text is not indexed.
* **The 33 footnotes are dropped**: each is a source the text cites.

What is not measured: how often a finding on this guide is wrong. The ground truth holds the five instruments, so the measured error of the assessment says nothing about findings on a document beside them until expected findings for it exist.

The second one, 13 November 2026: the Digital Standards (Treasury Board of Canada Secretariat). It was added to show on the prototype how a framework is retired, and it was taken out again on the same day by the steps of the next section: the manifest lists it under `retired`, and its role file went with it. Its page gave 13 chunks by heading. Eight of the ten standards were judged: each is something one system can show. The standards on empowering staff and on collaborating widely are about the team that delivers, so they were context, like the introduction. The name of a poster and the request for feedback were dropped. It had no gate. No expected findings exist for it, so the error of its findings is not measured.

## Retire an instrument, or replace it

The organization takes an instrument beside the five out of its standards the way it added it: by pull request, with no change to the code (essential outcome 4A; 13 Nov 2026). The steps:

1. In `standards/manifest.json`, take the document out of `documents` and list it under `retired`: its `name` as it was, the day (`on`, written like 2026-11-13), the reason (`why`), and `replacedBy` with the name of the document that takes its place, when one does. That document is in `documents` under a name of its own, added by the steps above. In the same pull request, take out the role file of the retired document and every attachment to it in the role file of another document, and change the entries of `register/` that name it, with their expected findings. Tests are red until that is done.
2. Ask for a dry run of the indexer. Its log has a line of its own for the retired document: the day, the reason, what took its place, and how many of its requirements a publish retires. Nothing of the document is fetched.
3. Publish, with the snapshot id of that dry run. Every requirement of the document goes to `retired`, and the new snapshot does not hold the document.
4. Pin the hub to the new snapshot (App Configuration, the operator's step).
5. Check the register against the new snapshot. The check names every approved system whose card names the document, with what the system was judged against in it as retired. In the mode that flags, each such card goes back to New, with a comment that says which name the standards no longer hold and what the owner does: take the name out of the Frameworks field of the card, or write the name of the document that took its place. The owner then sends the card for a new assessment.

What follows from the rules that already hold:

* Nothing is deleted. A snapshot that was saved before still holds the requirements of the document. So an assessment that was made against it can be read as it was, word for word, and its approval stays on record for the standards it was made against.
* A system whose card does not name the document is not touched.
* A card that still names the document is not assessed against the new snapshot: the run stops for a person and says which names the standards hold (`docs/spoke-design.md`, decision 32).
* The list `retired` stays in the manifest. It is the record of what the organization retired, on which day and why.

What stops a mistake:

* The five documents of the challenge notice cannot be retired. Such a manifest is refused.
* A document that is only gone from the manifest is not retired. While the standards hold published requirements of a document that the manifest names in neither list, every run stops before it fetches or writes anything, and says what to do. Nobody takes a whole instrument out by losing a line.
* A retired document says its day and its reason. It cannot be in both lists, and not twice in one.
* A document that takes the place of another has a name of its own, one that gives other ids to its requirements. With the same ids, the new text would be taken for the next version of the old one.
* A publish is bound to its dry run by the snapshot id, as every publish is.

A retired document can come back: its entry leaves `retired` and the document is in `documents` again. Its requirements come back as their next versions, also when the text is the same, because a retired row is never published again. So the snapshot after is not the snapshot before.

One requirement, and not a whole document, leaves the standards in two ways that were there before: the official page no longer has it, and the next publish retires it; or a person gives it the role `drop` in the role file, by pull request, and the next publish retires it.

What is not built. The hub does not read the manifest, so the comment on a card cannot name the document that took the place of the retired one: the organization tells its owners. A document cannot be retired for a day to come: the day in the manifest is a record, and the retirement holds from the publish and the pin.

On the live prototype (13 November 2026). In the night the check of the register was run against a snapshot that does not hold the sixth framework, and it named the two approved systems whose cards name it. In the day the whole of it was run with a seventh document, the Digital Standards, added for the proof. A system whose card names the document was assessed against it and approved, and so was a system whose card does not. Then the manifest named the document as retired, the dry run said that a publish retires all 11 of its published requirements, and the publish did it. The snapshot got the id it had before the document was added, and the operator pinned it. The check then named the system whose card names the document, with the reason and its eight judged requirements as retired, and a flag sent it back. The other system kept its approval (`docs/test-report.md`, outcomes 1 and 4A; `docs/evidence/2026-11-13-a-framework-that-is-retired`). A document that takes the place of a retired one was not run on the prototype. Tests hold all of it: `tests/Gatehouse.Standards.Tests/IndexRunnerTests.cs`, the manifest tests in `tests/Gatehouse.Standards.Tests/StandardsLibraryTests.cs`, and `tests/Gatehouse.Hub.Tests/ReassessmentDeskTests.cs`.

## A watch of the official pages, once a day

The indexer also starts by itself once a day (essential outcome 1, the word continuous; 13 Nov 2026, in force since Qussai's yes of that day). It is a dry run with nothing expected, and it asks one question: do the official pages still give what is published?

* When they do, the run is green and says so in one line, with the number of chunks and the snapshot.
* When a document has a text to add, to retire or to change, the run is red. Its line names each such document with the three counts, and the log holds every new text word for word, as every dry run does. So a person learns on that day that a requirement changed at its source, and reads what it now says.
* A new text for which no role file has a role is red as well: a person decides what is done with it.
* A document that the manifest retired and whose publish has not followed is named as such.

The watch publishes nothing. What follows a red run is what follows any change: a dry run and a publish by pull request, the pin by the operator, and the check of the register, which names each approved system the change touches. The watch is set an hour before the daily check of the register (`.github/workflows/ops.yml`, `ops/run_indexer.py --daily`). A schedule of GitHub does not keep its hour: its documentation says that a run can be delayed when the load is high and that a run may be dropped. So the watch is once a day by intent, and a person who needs to know today asks for a dry run by pull request.

What it costs and keeps: one run of the pipeline a day, about a minute. Like every dry run it keeps the pages it fetched in the container of raw pages, about twenty files a day. That container has no line in the data rules yet: the pages are public and hold nothing about a person, and how long they are kept is a rule to write.

**A second clock, in Azure.** The Intake also holds the pages against what is published by itself, by a timer of the Functions host, every day at 09:30 UTC (`docs/spoke-design.md`, decision 47; `src/Gatehouse.Intake/DailyWatch.cs`). It is the same dry run in the same code. What it saw goes on the record of the check of the register that the timer asks for at the same time: whether the pages give what is published, and each document that differs with its three counts. The record holds no text of a page. So the day a page changes, a record made at about 09:30 UTC says so, also when the schedule of the pipeline is hours late. The watch of the pipeline stays, because its log is where a person reads the new texts word for word. With the timer the pages are fetched twice a day, and about forty files a day are kept.

When the dry run cannot be done, the record of the timer says why in a few words that are ours: a refusal of the indexer as it says it, a refusal of the database as its code, any other failure as its kind. The door of the indexer answers a refusal of the database the same way, with a 500 as before and now with the code. For a role that may not write a table the code is 42501, and the answer names the step that gives the rights (`infra/deploy.md`, step 18, part B).

## Documents published on several pages

Some instruments are an index page over their own content: the AI ethics page holds no principle text, the twelve principles sit on a sub page and the responsibilities on a guide. The manifest lists such pages under the document's `pages`; each is fetched, kept raw beside the main page, and chunked under the document's name with its own url as the citation. A page with `"split": "list-items"` has one requirement per list item (the principles: one numbered list under one heading), so every item becomes its own chunk with the sentence that introduces the list in front of it, and a finding can cite exactly one principle. Without `split`, a page is sectioned by heading like every other page. `"split": "clauses"` (on a document's main page or on a page) is for the instruments written as numbered clauses, the Directive on Automated Decision-Making and the Policy on Service and Digital (findings F12): under a numbered heading ("6. Requirements"), every line that starts with a number under it ("6.1.1") starts a clause, and a requirement is every clause with no clause under it, and every clause that is a full sentence even with a clause under it ("6.2.2 Providing notices prominently and in plain language.", review R14). The section's introduction goes in front, and so does every clause above that only opens what is under it (a title, or words that end with a colon), so a chunk reads whole ("The Assistant Deputy Minister ... is responsible for: 6.2.6 If using a proprietary licence, ensuring that: 6.2.6.1 ..."); a full sentence is not repeated in front of the clause under it. A nested list item and a line after a line break are lines of their own. The sub headings these pages put over clauses in header elements ("6.2 Transparency", "Peer review") are part of the clause's title, never of its text (review R15). A clause's chunk id is the document and the clause number, `directive-on-automated-decision-making/6-2-1/v1`, so a reworded heading moves no id (knowledge base design, rule 6); every other chunk keeps its id from the heading path. In a section without numbered clauses, every row of a table is its own requirement, titled by its first cell, each cell named by its column (an impact level table: "Level II: ..."). Every other section stays exactly as by heading, so its id and text do not move. The document's content hash is a fingerprint of the chunks all its pages produce (id, title, text and citation), so it changes when the text or the chunking rules change and never because a page answered different bytes around the same text (canada.ca does that on every fetch, findings F7). Two pages that would give the same chunk id stop the run, because the store skips an id it already has and would otherwise drop a requirement without a word.

## Roles: what an assessment judges

A chunk is a piece of a page. Whether one system can meet or fail it is decided by a person, in a reviewed file, and not by the model in a prompt. The files are `standards/roles/<document>.json`, one per document, changed by pull request. Each names every chunk the document's pages produce (by the middle of its id: `6-2-1` for `directive-on-automated-decision-making/6-2-1/v1`) and gives it one role:

| Role | What it is | What happens to it |
|---|---|---|
| judge | An obligation or a principle that one system, or its owner for that system, can meet or fail | One finding |
| gate | A scope clause that says which systems the instrument covers. In `to` it may name scope clauses of another document: this document's scope then follows those | Read for the scope decision, never judged as a requirement |
| exclusion | A scope clause that leaves some systems out: "this directive excludes...", "this policy does not apply to..." | Read for the scope decision, apart from the gates, never judged as a requirement |
| attach | Detail that belongs with other chunks, named in `to` as `document-slug/chunk-name`: a row of the Directive's Appendix C with its clause, guidance with the clause it explains. The chunks it names are judged chunks, or scope clauses that decide for themselves (11 Nov 2026) | Read with those chunks, never judged alone |
| context | Objectives, duties of other bodies, definitions, narrative | Kept and citable, never judged |
| drop | Tables of contents and link lists | Not indexed |

What the indexer does with them: a dropped chunk is not indexed; the role and the `to` list are stored on the chunk row (`role`, `attach_to`); the report shows the count per role, the chunks without a role (`Unassigned`) and the roles without a chunk (`Orphans`). A publish is refused while one chunk has no role, and a role file that would drop a whole document stops the run. A changed role is a new version of the chunk, exactly like a changed text, so the snapshot id changes and every run still says which criteria it used. A definition is found by its `kind` (`definition`), not by its role.

Three rules on scope clauses (10 November, with the step that makes the hub read roles):

* **A gate is about the system, not the institution.** The manifest is the organization's statement that these instruments bind it. No assessment of one system decides that again. So "this policy applies to departments as defined in the Financial Administration Act" is context, and "this directive applies to any automated decision system in production" is a gate.
* **An instrument with no scope clause of its own follows the one it serves.** The Algorithmic Impact Assessment is the Directive's tool. Its introduction is a gate that names the Directive's gates in `to`. Instruments decided by the same gates get one scope decision, so they can never disagree. A gate may only follow gates of another document that decide for themselves: no chain.
* **A person says which scope clauses are exclusions.** Asked whether an instrument covers a system, a model read the Policy's one scope clause, an exclusion, backwards 8 times of 9: it wrote that no fact places the system inside the exclusion, and then answered that the policy does not apply. So the kind of each scope clause is set here, by a person, as `gate` or `exclusion`. From assessment-v9 on the model answers two plain questions, is the system of the kind the gates describe and is it inside an exclusion, and the application works out the rest: inside an exclusion is out; an instrument with no gate, only exclusions, covers every system no exclusion catches; otherwise the first answer decides.

* **What a person reads beside a scope clause is attached to it (11 Nov 2026).** Clause 5.1 of the Directive speaks of "a client", and the Directive does not define the word. The Government's guide on the scope of the Directive takes it from Appendix A of the Policy on Service and Digital. With reasoning, the scope votes on one card left the Directive out because a list of staff is "not about a client". So the Policy's definition of client is now an attach chunk that names clause 5.1 of the Directive, and the scope question for that clause shows it. A chunk cannot be attached to a gate that only follows another document: detail belongs with the clauses that decide.
* **Each scope clause is asked alone, and every condition must hold (11 Nov 2026, assessment-v11).** The guide lists "the five key elements that must be met for a system to fall within scope". Asked about the clauses together, the model read two gates of the Directive as a choice. So each gate is a condition, each is asked on its own, and the application puts the answers together: an instrument is left out when a condition is shown not to hold or an exclusion is shown to hold. A condition the registration leaves open does not leave the instrument out: the decision is "unable to determine", the requirements are judged, and the card names the missing fact (`docs/spoke-design.md`, decision 26).
* **The Government's guide on the scope of the Directive is in the knowledge base (11 Nov 2026).** The definition of client was not enough: with it and without it, eight scope votes of nine on one card said that a list that moves staff between branches is "not about a client". What a person reads for this decision is the Guide on the Scope of the Directive on Automated Decision-Making (Canada.ca). It says who a client is, inside and outside government, what an administrative decision is, and lists uses that are in scope and out of scope. So the guide is a further page of the Directive in the manifest. It is cut by heading and kept under the Directive's name, with its own address as the citation. It places no requirement on a system: none of its chunks is judged. The role file attaches its sections to the scope clauses they explain, and drops or keeps as context the rest. The section about which organizations the Directive binds stays context, like the institution clauses: that is not decided by a run. The guide showed two gaps in the parser, one after the other. First: a page is cut at its headings of level one to four, and a heading below that was not read at all. A heading of level five or six is now a line of the text under the heading above it. It names no section, so no id depends on it. Seven context chunks of the AI Strategy got a new version from this, because that page has such headings too. Second: a page read by heading loses its header elements, and the guide puts the titles of its panels there: "In scope" and "Out of scope", and the two kinds of change to a system that is already in use. So two lists were published as one, twice. A header that holds nothing but headings below the fourth level is the title of a panel and now stays; every other header is dropped as before, so the pages of the five instruments give the chunks they gave. Both gaps were found only after a publish, by reading the text. So a dry run now prints the text of every chunk a publish would add, and it is read before the publish is asked for.

From the chunks of a snapshot the application builds the plan of an assessment (`AssessmentPlan` in `src/Gatehouse.Standards`): the scope decisions with their gates and exclusions and the detail attached to them, and each judged chunk with the detail attached to it and the definitions of its own document whose term occurs in the text. No model output and no card text takes part in the plan. An instrument without a scope clause always applies. A snapshot that does not fit together (detail attached to a chunk that is not there) stops the assessment with the reason.

The role files name 447 chunks: 71 judge, 6 gate, 3 exclusion, 30 attach, 271 context, 66 drop. The 25 chunks of the guide on the scope of the Directive are among them: 13 attach, 9 context, 3 drop. So are the 58 of the guide on the use of generative AI, the first document beside the five: 9 judge, 1 attach, 7 context, 41 drop.

The indexer adds the columns it needs at the start of a run (`role`, `attach_to`, `kind`, `clause`), each only if it is missing; `db/standards-schema.sql` holds the same lines, and a test holds the two together. It first asks the database which of the four are there, and on a database that has all four it runs no statement that changes a table. So the identity of the indexer needs to read and write rows, and it does not need to be the owner of a table (since 13 November 2026). If a column is missing and its identity may not change the tables, the run answers 409 with the way out: an operator runs the schema file once as the owner of the tables.

## What the parser leaves out, and term lists

A page carries more than the instrument. Before either way of reading starts, the parser drops the navigation, header and footer elements, the Treasury Board side bar of link lists (`details.pol-sb`: supporting tools, more information, hierarchy, archives), the page details with the date modified (`.pagedetails`) and the copyright line (a block that opens with the copyright sign). Until 10 November these were chunks, or the tail of a chunk (review R26).

A term list (`dl`) gives one chunk per term, titled by the term, with the text "term: definition". This is how the definitions in Appendix A of the Directive and of the Policy enter the knowledge base; until 10 November they were in no chunk, because term lists were not read (review R2). The title leaves out the words the page marks as another language, so "application hosting (hébergement d’applications)" is titled "application hosting"; the text keeps them. A term that appears twice under one heading keeps the list as text under that heading, so two chunks never get one id.

Only the outermost block is read. A paragraph inside a table cell or a quotation is read with the cell or the quotation, its parts joined with "; ". Before, it was read twice (review R24).

Re-index after a manifest change (operator, Cloud Shell, bash; the function key stays in a shell variable, never on screen):

```bash
HOST=$(az resource show -g gatehousedev -n gatehousefn --resource-type Microsoft.Web/sites --query properties.defaultHostName -o tsv); echo "host: $HOST"   # az functionapp show returns no host name for this app (10 Nov)
KEY=$(az functionapp function keys list -g gatehousedev -n gatehousefn --function-name IndexStandards --query default -o tsv)
curl -sS -X POST "https://$HOST/api/index-standards" -H "x-functions-key: $KEY"                # dry run: drafts and the report
curl -sS -X POST "https://$HOST/api/index-standards?publish=true" -H "x-functions-key: $KEY"   # publish: the new snapshot id
```

Since 10 November the same two calls also run through the pipeline, by pull request: change `ops/indexer.json` (`action` "dry-run" or "publish", `expect` the snapshot id, `reason`) and merge. The `ops` workflow signs in as gatehouse-deploy, reads the Function key at run time without printing it, and runs `ops/run_indexer.py`. A dry run fails when the predicted snapshot id is not the expected one. A publish first does a dry run and publishes only on the expected id, so a page that changed since the request was written stops it. The request and its result stay in the repository and in the workflow log. The run waits for a running deploy to end, so a request may be merged together with the change of the parser or of the role files it is for (11 Nov 2026). A dry run also prints, between `TEXTS-BEGIN` and `TEXTS-END`, the text of every chunk a publish would add, with its role and what it is read beside.

What a run answers, per document: `Skipped` (no chunk changed since the last run), `Chunks` (what the pages produce now), `Written` (draft rows written by this run), and three lists that are the review before a publish: `NewIds` (produced, not published yet), `RetireIds` (published, no longer produced: a publish retires them) and `ChangedIds` (published ids whose text changed: each is also in `RetireIds`, and its next version, `/v2` after `/v1`, is in `NewIds`). `NewTexts` holds the chunks of `NewIds` as a publish would add them: title, text, role and what each attaches to. At the top, `PredictedSnapshotId` is the id a publish of what the pages produce now will get. A document the manifest lists as retired is in the answer too, after the others: `RetiredOn`, `RetiredWhy` and `ReplacedBy` say what the manifest says, `Chunks` is 0, and `RetireIds` holds every requirement of it that is still published.

What a publish does: every page is fetched and parsed again, drafts are written for what is not published yet, and only then each document's published set becomes exactly what its pages produce, in one transaction per document: drafts among them are published, the rest of its published chunks are retired, never deleted. The snapshot is saved only if the published set is then exactly what the pages produce, and its id equals the dry run's `PredictedSnapshotId`; otherwise the run stops naming the ids and the hub stays on its pinned snapshot. A page that yields no requirement stops the run before anything is written, so an error page can never retire an instrument. A draft left by an earlier dry run is rewritten with the current text before it can be published.

Proof that change detection works: run the dry run twice; the second answer shows every document `Skipped` with empty `NewIds`.

Then point the hub at the new snapshot (App Configuration key `Gatehouse:Assessment:SnapshotId`, through ARM as for the prompt version) and assess again.

## Snapshots, the part that matters

A snapshot is the set of published chunk versions at a moment, and its id is a hash over the ordered chunk id and version pairs, so the same content always gives the same id. Every assessment run records the snapshot it retrieved from; approval writes it to the work item's Last assessed snapshot. When a newer snapshot is pinned, a check of the register holds every approved AISystem against it and sends back to New the ones whose assessment would read something else (docs/spoke-design.md, decision 22). That chain is essential outcome 1, and it only works because the snapshot id is stable and recorded on both sides.

**What changed between two snapshots (10 Nov 2026).** `StandardsChange.Between` answers it in the terms of what an assessment reads. It compares two assessment plans, built from the chunks of one system's instruments in the older and in the newer snapshot: each clause that is judged, the detail read with it, the definitions its text uses, and the scope clauses that decide whether an instrument covers a system. Each difference is one line: new, changed or retired, with the clause, both chunk ids and what differs in words (its text, how it is read, the detail read with it, a definition it uses). A change where no assessment reads is no change: context, page furniture, a definition no sent text uses. So a system is flagged for reassessment only when its own assessment would read something else. No model takes part. The local tool prints it for real publishes (`tools/local/README.md`, `change`). The hub uses it in a check of the register.

**Asking for a check of the register (10 Nov 2026).** By pull request, like every operation: `ops/reassessment.json` names a snapshot, a mode and a reason, and a merge runs the workflow `reassessment` (`ops/run_reassessment.py`).

```json
{ "snapshotId": "snap-9f210ede3e89db07", "mode": "preview", "reason": "Why this check is asked for." }
```

| Field | Meaning |
|---|---|
| `snapshotId` | A published snapshot of the standards |
| `mode` | `preview` writes nothing on a card. `flag` sends each system to assess again back to New |
| `expectFlagged` | Only for a flag, and needed: the work item ids a preview said it would send back. The script runs a preview first and asks for the flag only when the preview names exactly these. Otherwise it stops and nothing is written on a card |
| `timeoutMinutes` | How long the job waits for a check to end, 1 to 60. 15 when it is left out |
| `reason` | Why. It cannot be empty |

The log names every AISystem card with what the check found, and for an affected system each instrument with its counts and its first lines. The job is red when a check does not end as Checked, when the preview and `expectFlagged` differ, when a system that should have gone back did not, or when a system could not be compared. The hub refuses a flag against a snapshot it does not assess against, so the order is: publish, preview, pin the snapshot (an operator step), flag. The record of a check can be read at `GET /api/runs/0/{runId}` on the Intake, with the key of the run door.

## Rules that bind the pieces

* The document name is law: manifest, register frameworks, documents table and retrieval filter all use the same five strings, and a test enforces manifest against register.
* Published chunks are never rewritten. A chunk the pages no longer produce goes to `retired` at the next publish. A chunk whose text changed becomes its next version: a new row with a new id (`.../6-2-1/v2`), published while the old one is retired, so the snapshot id changes and every run still points at the exact text it judged. A chunk that was retired and is produced again comes back as the version after its last one; a retired row is never reused. The version follows the text only: a reworded heading over the same text is not a new version. History stays queryable, which is what traceability means. Drafts are not history: a draft is rewritten until it is published.
* The retrieval filter is built by the application from the pinned snapshot and the work item's frameworks field, never from model output or user input. A snapshot holds only what was published when it was saved, and a chunk retired later stays in it, so a run on an older snapshot can always be reproduced.
* The crown texts live in the organization's Blob container, fetched from the official urls in the manifest. The repository holds no copy of a page. Since 12 November the review packs (`docs/review/`) hold the text of each clause a reviewer reads, as a copy with its link.

## Decisions taken with this foundation

Embedding: text-embedding-3-small, 1536 dimensions, through the Foundry project. To check at indexer time: the deployment's region and data residency, and PG 16 and Burstable capacity in the target region on first deploy.
