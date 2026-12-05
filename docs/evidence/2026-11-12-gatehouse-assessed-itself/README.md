# Gatehouse assessed itself, twice (12 November 2026)

Gatehouse is the first registered system of its own register: card 3 on the board. This folder is the proof of one day on that card. A registration of one sentence gave an assessment that could not decide. A fuller one, which also says what was not done, gave an assessment that names the gaps. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 10:10 | The pipeline sent the measured results of Gatehouse through the results door, and the hub attached the file to card 3 | Pull request 200 | Workflow run 43244903294, file 5 |
| 10:15 | A first run of card 3 stopped for a person, and no model was called: the field Gatehouse Frameworks named an instrument by a short name that the standards do not hold. The hub wrote on the card which names exist | The hub | Workflow run 43251786064. Record `run-0d73045fae0d3224` |
| about 11:22 | The field was corrected and the card was sent again | Qussai, on the board | The log |
| 11:23 | The first assessment: 39 findings, 35 of them unable to determine. The registration was one sentence. The three measures of Gatehouse were met | The hub | File 1 |
| 11:46 | The record was read through the read door | Pull request 207 | Workflow run 43262328229, file 1 |
| 12:10 | The record was read whole, each person by name alone, to see what each finding says is missing | Pull request 210 | Workflow run 43267638671 |
| 12:19 | A fuller registration was written from the repository: one or two sentences for each fact that was missing, and what was not done said as such | The session | File 4 |
| about 14:20 | The owner of the system put it on the card and sent the card again | Qussai, on the board | File 4. The folder `2026-11-12-the-first-listener`, file 3, event 1 |
| 14:22 to 14:25 | The second assessment, in 2 minutes and 12 seconds: 36 findings, 2 met, 12 partially met, 10 not met, 9 not applicable, 3 unable to determine | The hub | Files 2 and 3 |
| 14:31 | The record was read through the read door | Pull request 217 | Workflow run 43290940775, file 2 |
| 14:33 | The reviewer was told what the 36 findings say, and was advised to read some on the board before he decides | The session, in the chat | The log |
| 15:02 | The assessment was approved. The record names who and when, at revision 19 of the card, and the approval is bound to the content by its hash. No finding got another result | Qussai, on the board | File 6. The folder `2026-11-12-the-first-listener`, file 4 |
| 15:09 | The approved record was read through the read door | Pull request 221 | Workflow run 43297467097, file 6 |

What the files show:

* File 1: the first assessment as the pipeline read it: the run, the findings by result, the scope decisions, the results file of the card with the three measures held against their thresholds, the 35 Finding work items.
* File 2: the second assessment the same way: 25 Finding work items, 395 to 419, and the 35 of the first run named as closed.
* File 3: the 36 findings of the second assessment, each with its requirement, its result, its confidence, the link to its clause, the words of the registration it rests on and its reason. Each of the 10 that are not met rests on a sentence that says something was not done.
* File 4: the registration that was assessed.
* File 5: the delivery of the measured results through the results door: a request without a key is refused, the door names the file by its hash, and the record of the delivery ends as Checked.
* File 6: the same record after the approval: the state Approved, and the decision with who, when, the revision of the card and the first signs of the approval hash.

What came after 15:09 is in two other folders: `2026-11-12-a-threshold-changed`, where the card was sent back and assessed again, and `2026-11-12-the-first-attestation`.

Why 36 and not 39. In the first run the scope of the AI Strategy could not be decided, so its requirements were judged: 4 findings. The second registration says that no department uses Gatehouse yet, the scope was decided as no, and the instrument gives one finding, on its scope.

What the files do not show, and what is not claimed:

* One person approved the assessment, and he is also the owner of the system and built it with the session. The prototype has one person on its board. In an organization the owner and the reviewer are two people, and the record names each.
* An approval says that the assessment is a true picture of the system on that day. It does not say that the system meets the requirements: 10 findings are not met, and each is a work item on the board.
* An assessment reads what a registration says. It does not check that the words are true. A finding that is met rests on the words of the owner, and the three measures rest on the results file of the pipeline.
* How well these findings are judged is not measured: no expected findings exist for Gatehouse itself. On invented systems about one finding in ten was wrong (`docs/test-report.md`, outcome 4).
* Six of the nine findings that are not applicable rest on the sentence that no department uses Gatehouse yet. They are judged once one does.
* The registration was written by the session, which is an AI model, from the files of the repository. Its owner read it and put it on the card. Five of its sentences could not be checked from the repository and were named to him as such: since when it is built, that nobody outside CloudAgile reviewed it, and that no Privacy Impact Assessment, no security assessment and authorization and no training for reviewers exist.
