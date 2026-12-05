# A framework that is retired: built in the night, run live in the day (13 November 2026)

Essential outcome 4A asks that authorized users can add, modify, version, replace or retire requirements and frameworks, and outcome 1 that the systems a change touches are identified. Until 13 November a whole framework could not be retired: the index run kept the requirements of a document that was taken out of the manifest, and the check of the register did not send back the systems that rested on it. Pull request 259 built both halves (`docs/standards.md`, "Retire an instrument, or replace it"; `docs/spoke-design.md`, decision 43). This folder keeps what was then run on the live prototype, in two parts. In the night: the code was deployed, and a preview asked the question of a retirement against an older snapshot. In the day: a seventh document was added, a system that names it was assessed against it and approved, the document was retired, and the check sent that system back and no other. What was expected is in `docs/decisions.md`, written before each run, and so are the results.

## In the night: the code, and a preview against an older snapshot

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 02:30 to 02:35 | The hub and the Intake were deployed with the code that can retire a whole document | Pull request 259 | Workflow run 43386180787 |
| 02:30 to 02:36 | A dry run of the indexer, which waited for that deploy. Before it fetches a page, the indexer now holds every published requirement against the documents the manifest names. The check passed. The six documents give the pinned snapshot, 381 chunks, each document is skipped, and none is retired. Nothing was written or published | Pull request 259 | Workflow run 43386180937, file 1 |
| 02:40 to 02:41 | A preview of the register against `snap-c120d96906c924b8`, the snapshot from before the sixth framework was added. Cards 3 and 6 name the guide on generative AI and were approved against the pinned snapshot, which holds it. The hub named both as affected, each with the name the standards of the check do not hold and with 9 requirements of the guide as retired. Nine cards are not approved. No card was written on | Pull request 260 | Workflow run 43387408877, record `run-2cd92cefe3a451ff`, file 2 |

What the files show:

* File 1: the request, and the lines of the dry run. The predicted snapshot is the pinned one. Each of the six documents is skipped, with nothing to write, to add, to retire or to change. No line says RETIRED. The report between the markers has the names `RetiredOn`, `RetiredWhy` and `ReplacedBy` with no value for each document: those names are in the report since pull request 259, so the code of that pull request answered.
* File 2: the request, and the record of the preview as the pipeline printed it. The line of the check names both snapshots and the commit of the hub, which is the merge of pull request 259. Then one block for each of the eleven cards. For cards 3 and 6: the outcome affected, the reason, and the nine requirements of the guide, each as retired. The last lines say which cards a flag would send back, and that every card could be compared.

Why this preview asks what a retirement would ask. A retirement of the guide gives a snapshot that holds the five other documents and not the guide. The snapshot of the preview is such a snapshot: it was published on 11 November, before the guide was added, and the store keeps it. For the check of the register the question is the same in both cases: which approved systems rest on an instrument that the standards of the check do not hold. Before pull request 259 the hub answered "cannot compare" for such a card, and that answer sends no card back.

What the night did not show. Each point is closed or kept by the day below:

* No framework had been retired on the live prototype, and the publish that retires every requirement of a document had not been run. Both were done in the day.
* The guide was not retired for this proof, on purpose. A retired row is never published again, so its 17 published chunks would have come back as second versions, and the published set would no longer have been the pinned snapshot. That cannot be undone, so it is the owner's to say. The log entry of pull request 259 says what the session proposes in its place: a seventh document that is added for the proof, with one card that names it.
* No card was sent back. The preview was not followed by a flag: a flag is refused against a snapshot the hub does not assess against, and nothing was pinned. In the day a flag sent card 4 back.
* That the preview wrote nothing on a card is shown by the next check of the register, which must find cards 3 and 6 at the revisions of this preview, 30 and 60. That check is the daily one of the same morning.
* A document that takes the place of a retired one was not run live. That is still so.

## In the day: a seventh document is added, judged, and retired

Qussai said yes to this proof on 13 November at 08:18. The document is the Digital Standards of the Treasury Board of Canada Secretariat, a public page. It was chosen because it is short and none of the six documents of the prototype had to be touched.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 08:58 to 09:06 | The document was added to the manifest, with no role file. The merge deployed. The dry run was red, as it should be: 13 chunks had no role, and the run named each | Pull request 274 | Workflow runs 43438404868 and 43438405033, file 3 |
| 09:14 to 09:20 | The role file: 8 chunks judged, 3 context, 2 left out, no gate of scope. The merge deployed. The dry run was green and predicted `snap-2f81eba62891b4b9`, 392 chunks | Pull request 275 | Workflow runs 43440881345 and 43440881121, file 4 |
| 09:24 | The publish gave that snapshot: seven documents, 11 new requirements, nothing retired | Pull request 276 | Workflow run 43442308831, file 5 |
| Before 12:21 | The owner pinned the new snapshot in App Configuration and started the hub again | Qussai, in Cloud Shell | The line of the check in file 6: "the hub assesses against snap-2f81eba62891b4b9" |
| 12:21 and 12:23 | The owner sent cards 3 and 4 to an assessment, card 4 with the Digital Standards named in its Frameworks field. Card 3: 36 findings, none on the new document. Card 4: 73 findings, eight of them on the new document, one not met and seven unable to determine | Qussai on the board, then the hub | File 7 |
| 12:26 | The owner approved card 3 | Qussai on the board | File 7, the line "decision" |
| 12:41 | A preview of the register against the new snapshot. No approved system would be sent back by the pin: card 3 current, card 6 not affected, card 4 still waiting for a decision. The read of both cards was red for card 4, which the request expected approved | Pull request 279 | Workflow runs 43475111690 and 43475111860, record `run-6978bcbdbd62f192`, files 6 and 7 |
| 12:57 | The owner approved card 4. The read at 13:01 shows the decision | Qussai on the board. Pull request 280 | Workflow run 43478385590, file 8 |
| 13:06 to 13:13 | The manifest names the document as retired, with the day and the reason, and its role file is deleted. The merge deployed. The dry run said that a publish retires all 11 published requirements of the document, and predicted `snap-0dc5fea249299ab9` | Pull request 281 | Workflow runs 43479386289 and 43479386151, file 9 |
| 13:16 to 13:17 | The publish. The published snapshot is `snap-0dc5fea249299ab9`, 381 chunks in six documents: the id of the snapshot from before the document was added | Pull request 282 | Workflow run 43481070155, file 10 |
| By 13:24 | The owner pinned that snapshot and started the hub again | Qussai, in Cloud Shell | The line of the check in file 11: "the hub assesses against snap-0dc5fea249299ab9" |
| 13:29 to 13:31 | The flag, locked to card 4. Its preview named card 4 as affected and no other system, and the flag sent card 4 back to New | Pull request 283 | Workflow run 43483124791, records `run-75eb78ff9cded6ae` and `run-82318fdcc5bd46f0`, file 11 |

What the files show:

* File 3: the request and the dry run. The seven documents, the new one with 13 chunks and "without a role 13". Then one block for each chunk with its title and "role: none", and the last line: the run stops because a role file must name every chunk.
* File 4: the same with the role file. The new document has 11 chunks, "roles context 3, drop 2, judge 8". The predicted snapshot has 392 chunks.
* File 5: the publish does the dry run first, then publishes, and names the snapshot.
* File 6: the preview after the pin, one block for each of the eleven cards. Card 3 is current. Card 6: "Approved against snap-0dc5fea249299ab9. Nothing an assessment of this system reads differs in snap-2f81eba62891b4b9." The last line: no system would be sent back.
* File 7: the lines of the read for cards 3 and 4. Card 3 is approved, with its three measures. Card 4 has 73 findings and no decision, and the job says that the request expects the state Approved. Under it, the eight findings of card 4 on the requirements of the Digital Standards.
* File 8: card 4 after the approval: the same run, now approved, with who decided, when, and the approval hash.
* File 9: the dry run of the retirement. Each of the six documents is skipped. The line of the Digital Standards says RETIRED, the day, that a publish retires all 11 of its published requirements, and the reason the manifest gives. A publish would add nothing.
* File 10: the publish of the retirement, with the same lines, and the published snapshot.
* File 11: the preview and the flag. For card 4 both say: "The card names Digital Standards, which the standards in snap-0dc5fea249299ab9 do not hold. The approval was made against snap-2f81eba62891b4b9, which held it.", with the eight judged requirements as retired. For card 3 both say that it was approved against the same snapshot and that nothing an assessment of it reads differs. The last line of the flag says which card was sent back.

What the files do not show, and what is not claimed:

* The two pins. They were made by the owner in Cloud Shell, in App Configuration. The files show them from outside, by the line of each check that says which snapshot the hub assesses against.
* The comment the hub wrote on card 4 when it sent the card back. It is on the board and not in a log of the pipeline. It tells the owner to take the name of the document out of the Frameworks field of the card.
* The text of the page of the Government. It is left out of files 3 to 5. The page is public.
* None of the six documents of the prototype was retired. The document that was retired had been added for this proof on the same day.
* A document that takes the place of a retired one. Tests hold it (`tests/Gatehouse.Standards.Tests/IndexRunnerTests.cs`).
* That the eleven requirements are in the store as retired is said by the publish, and not read back by a run of its own. The next run of the indexer says whether anything of the document is published.
* One expectation of the session was wrong. At 12:41 it expected card 4 approved, and the card was waiting for a decision. The read was red for it, and the retirement waited for the approval.
