# Evidence a person attaches, and measures

The design for essential outcomes 4D and 6 (with 6A, 6B and 6C). Written by the session on 11 November 2026, before any of its code. It is a decision of the session under the mandate of 10 November. Qussai and Kawtar can veto it in `docs/decisions.md`.

## 1. What is asked

From the challenge page of Innovative Solutions Canada, read on 11 November 2026 (the exact words are on that page; this is what they ask):

* **4D.** Collect, link and keep assurance artefacts: control mapping, assessment records, evidence references, approvals, exceptions, attestations, remediation actions and audit histories. Record who provided each one, with access by role.
* **6.** Support the assessment and reassessment of risks of data, models and outputs of AI. The result must feed the governance assessments.
* **6A.** Data risks and data quality measures of a registered system, with baselines, thresholds and a record of issues that can be traced.
* **6B.** The organization defines, evaluates and reassesses its own measures of risk, performance and quality: measures, thresholds and criteria it can set, with a record of the outcomes.
* **6C.** Evaluate and watch the outputs of AI against criteria that fit the use and the risks of the system: accuracy, quality, fairness, consistency, safety, and fit with what operations need.

## 2. What runs today

* A system is six text fields on a card. An assessment reads those and nothing else.
* The hub keeps the run record, the evidence file (write once), the approval with its hash, the findings as work items with an owner, and the override of a reviewer by fingerprint. Each names who did it.
* No file attached to a card is read or kept. No number about a system is read. Outcome 6 has nothing.

## 3. What a careful team would do here, beyond what was asked

1. **One mechanism for both outcomes.** A document that proves a claim and a file of measured results are the same thing to a governance tool: evidence that a named person provided on a day. So both are files attached to the card of the system, collected the same way.
2. **Keep what was assessed, not a link to it.** A link can change or die. The hub keeps its own copy of each file, under the hash of its content.
3. **Bind the approval to the evidence.** A person approves what was in front of them. A file that is added, changed or removed after the assessment voids the approval, like an edit of the registration does today.
4. **Never ask a model to compare a number with a threshold.** That is arithmetic. The hub does it in code, so the same file gives the same answer every time, and the model's share of error stays where it is.
5. **Treat every attached file as hostile.** A file is input from outside. Nothing in it is run, nothing in it is an instruction, and what cannot be read safely is named and left.
6. **Say what a measure is for.** A measure with no requirement behind it is a number on a dashboard. Each measure names the requirement it supports, so a missed threshold lands on that requirement. That is the control mapping the notice asks for.
7. **Use it on ourselves first.** Gatehouse is the first registered system. Its own measured results are real: the share of wrong findings, the agreement between runs. The invented library systems get invented numbers, and the page says so.

## 4. The design

### 4.1 An artefact

An artefact is a file that a person attached to the card of a system in Azure DevOps.

At each assessment the hub reads the attachments of the card at the revision it assesses. For each one it writes on the run record:

| What | From where |
|---|---|
| The name of the file and its size | The card |
| The SHA-256 of its content | Worked out by the hub from the bytes |
| Who attached it: the id and the name, never the email, and the kind of identity | The history of the card: the change that added the file |
| When, and at which revision of the card | The same change |
| The comment the person gave with the file | The card |
| Where the hub's copy is | The evidence store |

The copy goes into the evidence store under `artefacts/` and the hash of the content. The store is write once and has a retention rule that the organization owns (`infra/14-evidence.bicep`). The same file attached to two cards is one copy.

Who may attach a file is decided by the organization, with the permissions of Azure DevOps on the area of the card. The hub does not decide it. It records who did.

A file that is too large to collect is named on the record with its size and the reason. Nothing is silent. The limits are 10 MB a file and 50 MB a card. They are fixed in the code of the prototype; a setting the organization owns is Phase 2 (Azure DevOps takes up to 100 files of 60 MB on one work item, Microsoft Learn, read 11 November 2026).

### 4.2 The approval covers the artefacts

The hash that an approval is bound to is made of the registration, the evidence file, the prompt, the snapshot and the phase. The list of artefacts, each with its name and its content hash, joins the registration in that hash.

So when a person approves, the hub reads the card again. If a file was added, removed or replaced since the assessment, the hash differs and the approval does not count. The card goes back with the reason, as it does today for an edited registration.

After the approval the check of the register does the same for every approved system. A system whose files are no longer the ones its approval was bound to is named ("files changed"), and a flag sends it back to New, as for an edited registration.

### 4.3 What the hub does with a file

| Kind of file | What the hub does | Stage |
|---|---|---|
| Any file | Collects it, links it, keeps it, says who provided it | 1 |
| A results file: its name ends with `.measures.json` | Also reads its numbers and holds them against the thresholds of the organization | 2 |
| A text file: `.txt` or `.md` | Also gives its text to the judge as evidence, beside the registration (section 4.11) | 3, built as step E6 on 13 November 2026 |
| A Word file: `.docx`. A PDF: `.pdf` | Also takes the text out of it and gives that text to the judge as evidence, or says why it does not (section 4.12) | 3, built as step E9 on 15 November 2026 |
| An attestation: its name ends with `.attestation.json` | Also reads what a person attests to, and says whether it counts (section 4.9) | E7 |

Stage 3 changes what the judge reads, so it is a new prompt version. It is measured before it goes live, like every prompt. It comes last and is the first to be dropped if the date slips. Until 15 November 2026 PDF and Word files were collected and kept, and reading them was left for Phase 2. Since that day the hub reads them (section 4.12). That needed no new prompt version: the messages of assessment-v15 speak of files, and a text is given to the judge in the same way whatever file it was taken from.

### 4.4 Measures: who defines them

The organization defines its measures in the repository, in `measures/`, by pull request. A measure says:

| Field | Meaning |
|---|---|
| `id`, `title` | Its name |
| `kind` | `data`, `model` or `output` |
| `criterion` | What it is about, in the organization's word: completeness, freshness, accuracy, fairness, consistency, safety and so on |
| `unit` | Percent, days, points |
| `atLeast` or `atMost` | The threshold |
| `maxAgeDays` | How old a result may be before it no longer counts |
| `maxChange` | How far a result may move from the baseline. Optional |
| `supports` | The requirement of the standards that this measure supports, by its name without the version, so the measure holds when the text of the requirement changes. Optional |
| `riskTiers` | The risk tiers the measure is for. Optional |
| `systems` | The work items the measure is for. Optional |

One file is one measure, and the name of the file is its id. The file is closed: a part the hub does not know is a reason to refuse the file, and so is a measure without a threshold or without `maxAgeDays`. A rule that was misspelled is then never a rule that silently does not hold. A test in CI reads every file of `measures/`.

**Which systems a measure is for (added with step E3).** Every condition the measure names must hold. `supports`: the requirement is judged for the system, so a measure under a clause of the Directive on Automated Decision-Making is for a system the Directive covers, and for no other. `riskTiers`: the risk tier on the card is one of them, so a threshold can fit the risk of the system (6C). `systems`: the card is one of them, which is how Gatehouse's own measures are for Gatehouse alone. A measure that names none of the three is for every system.

A measure can name a clause its instrument does not have, by a slip or because the standards changed. Where the instrument is judged and that clause is not among its requirements, the measure is not dropped: it comes out as "unable to determine", with the words to check it, and a person sees it.

The measures of the organization have a fingerprint, like a snapshot of the standards: the catalog id. Each run records the catalog it used, and each outcome records the fingerprint of its own measure.

Example. The Directive asks to validate that the data is relevant, accurate and up to date (6.3.5), to test data and model for accuracy and bias before production (6.3.1), and to monitor outcomes on a schedule (6.3.2). An organization can put under them: the share of input records that are complete, at least 98 percent, not older than 90 days; accuracy on its test set, at least 90 percent; the gap in outcomes between two groups, at most 5 points.

### 4.5 Results: who provides them

The owner of a system attaches a results file to its card: a file whose name ends with `.measures.json`. It says when the numbers were measured, what produced them, and a list of results: the measure, the value, and the size of the sample when there is one.

```
{
  "measuredOn": "2026-11-10",
  "producedBy": "The test run of 10 November on the held out set",
  "results": [
    { "measure": "test-set-accuracy", "value": 92.5, "sample": 1200 },
    { "measure": "input-data-age", "value": 12 }
  ]
}
```

The file is an artefact like any other: kept by hash, with who attached it and when. The hub reads its own copy of it, not the card again, so what is evaluated is what is kept. A file that does not fit the shape is named on the record as "not read", with the reason, and so is a file dated after the day of the assessment. A result for a measure nobody defined is named and held against nothing. A number has at most six decimals and is not past a billion, so it is the same number in every store.

### 4.6 The evaluation, in code

For each measure that applies to the system, the hub looks for the newest result in the results files of the card and gives one of the results the assessment already uses:

| Result | When |
|---|---|
| met | The value is within the threshold, and within `maxChange` of the baseline when both are there |
| not met | The value misses the threshold, or moved too far from the baseline |
| unable to determine | No result was provided, or the newest one is older than `maxAgeDays` |
| not applicable | The measure is not for this system. Recorded, not shown as a finding |

No model takes part. Two runs on the same card give the same answers. The newest result is the one measured last. Of two results of the same day the one whose file was attached last counts, and after that the file with the greater hash, so the answer never depends on the order of the files. The day of the assessment is the day the run was made, so a run that is resumed gives the same answers.

**The baseline (6A).** The baseline of a measure is its value in the newest assessment of the system that a person approved. The hub has it on its own record, so nobody has to maintain it, and it is exactly what a person accepted. The first approved assessment sets it.

How it is found (step E4): the hub takes the approved assessments of the card, the newest approval first, and for each measure the first value that counted, met or not met. A value that missed its threshold and was approved all the same is still the baseline: it is what a person accepted. An approved assessment without a value for a measure leaves that measure to the one before it. The hub looks at the ten newest approved assessments and no further. An evaluation run, a run that waits and a run that was rejected or replaced set no baseline.

What it does: each outcome says the baseline, the run it is from and how far the value moved. When the measure has `maxChange` and the value moved further than that, the measure is not met, also when the value is within its threshold. A sudden change is a finding, and a person looks at it.

**The record of issues (6A, 6B).** A measure that is not met or cannot be determined is a finding that needs a person. It becomes a Finding work item under the card, like a finding of the judge: with an owner, a state, the numbers, and the file they came from. The next assessment closes it and opens its own if it still stands.

**An exception (4D).** A reviewer can give the work item of a measure another result with a reason, the way a finding of the judge is overridden. That is an exception a named person accepts: the approval covers the measure with the reviewer's result, the record names who gave it and when, and the reason stays on the work item with its fingerprint on the record.

**Feeding governance (6).** The outcomes of the measures are part of the run record, the evidence file and the card comment. The approval covers them. A person cannot approve a system without having them in front of them.

### 4.7 Reassessment

* **New results.** A new results file is a new revision of the card. An approval made before the file does not cover it (4.2): the check of the register names the system, and the flag sends it back to New. A person moves the card to Drafting, and the assessment reads the new numbers.
* **An attestation that ended (section 4.9).** The word of a person holds until the day it names. The check of the register names each approved system whose approved assessment showed an attestation as counting that has reached its last day since, and the flag sends it back. A person attests again by attaching the statement again.
* **Changed measures or thresholds.** The fingerprint of the measures changes. The check of the register names each system whose approval was made under another fingerprint and for which a measure that applies has changed, and the flag sends it back, the same way as for a change of the standards.

What "changed for a system" means (step E5). The approved run says which measures it was held against, each with the fingerprint of its definition and whether it was for the system. The hub holds the measures of today. Three things touch a system: a measure that is new and is for it; a measure whose definition changed and that was for it or is for it now; a measure that is gone and was for it. A change to a measure that was never for the system, and is not now, does not touch it. A system that was approved before measures were held was held against none, so every measure that is for it today is new for it. The outcome is "measures changed", with the ids. A change of the standards for the same system is named first, because the new assessment it leads to holds the measures of today anyway.

At an approval the same comparison is made for the assessment that waits. When a measure that is for the system was added, changed or retired while the assessment waited, the approval does not count: the card goes back to New with the reason, and the run is superseded. It is the rule that already holds for a change of the standards, and it closes the gap between the day of the assessment and the day of the approval.

### 4.8 Gatehouse measures itself (6C)

Gatehouse is card 3 of its own register. The pipeline already measures it at each evaluation batch: the share of findings that are wrong against the answers, and the share wrong at high confidence. Those become a results file with real numbers. Since 11 November a batch that says `measuresOfGatehouse` writes that file itself, `gatehouse.measures.json`: the share of wrong findings, the runs that left out an instrument that covers the system, and with two batches of the same thing how far they differ (`docs/evaluation.md`). The first file, of 11 November, was made by hand from three batches that had already run, and its line `producedBy` names them. A person attaches the file to card 3, because only people and the hub write on the board. The measures and thresholds for it are the rules the session already logs before each batch.

The library systems get results files with invented numbers. The test report says which are which.

### 4.9 An attestation (4D)

Added on 12 November 2026, as a decision of the session.

Some requirements are not shown by a document the judge reads, or by a number. The Directive on Automated Decision-Making asks, for example, that the legal services of the department are consulted from the concept stage of a project (clause 6.3.12, as published in the standards knowledge base). A registration seldom says so, and the judge then answers "unable to determine". What shows it is the word of a person who answers for it. That is an attestation: a statement by a named person, about one requirement, for one system, that holds for a time.

Until now Gatehouse kept approvals, exceptions, findings and the files of a card. It did not know an attestation from any other file.

**What a careful team would do here, beyond what was asked.**

1. **Keep a person's word apart from proof and from a decision.** Evidence shows, an approval decides, an attestation claims. A tool that mixes them lets a claim pass as proof. So an attestation changes no result by itself, and no model reads it.
2. **Take who attests from the sign in, never from the file.** A name typed into a file proves nothing. The person who attached the file is the one who attests, and Azure DevOps says who that was. The file has no place for a name, and a file that gives one is not read.
3. **Give it an end.** A statement made long ago is not assurance. Each attestation names the last day its author stands behind it, and a year is the most.
4. **Bind it to what it was made on.** A person attests to one system, as it was described on that day, and to the requirement as it was worded on that day. The file names the system and the wording, and the card gives the description. When any of them is another one, the attestation does not count. It is the rule an approval already follows.
5. **Link it to the control.** It names one requirement, so it stands beside the finding of that requirement, where the reviewer decides.

**The file.** A file attached to the card whose name ends with `.attestation.json`:

```
{
  "system": 14,
  "requirement": "directive-on-automated-decision-making/6-3-12/v1",
  "statement": "Legal services were consulted from the concept stage. Their opinion of 3 November 2026 is on file.",
  "validUntil": "2027-05-12"
}
```

One file is one attestation. `system` is the number of the card of the system: a file that lands on the card of another system is then seen, and does not count there. `requirement` is the id of the requirement as its finding gives it, with the version at its end. `statement` is one line of at most 1,000 characters. `validUntil` is the last day the statement holds. The file is closed: a part the hub does not know, or a part named twice, is a reason not to read it.

**What the hub takes from the card, and not from the file.**

| What | From where |
|---|---|
| Who attests | The person who attached the file, from the history of the card: the id and the name, never the email |
| When | The moment the file was attached |
| On what | The registration as it stood at the revision of the card at which the file was attached |

**When it counts.** At an assessment the hub reads its own copy of each attestation and says whether it counts. The first reason that holds is the one that is said:

| It does not count when | Meaning |
|---|---|
| The hub holds no copy, or the file is not the shape of an attestation | Nothing could be read |
| The card names nobody | The history of the card does not say who attached the file, or when |
| Gatehouse attached it | The file was attached by the hub's own identity. Only a person attests, as only a person approves |
| It names another system | The number in the file is not the number of this card |
| The requirement was not judged | The assessment judged no requirement with that id: a slip in the id, or an instrument that does not cover the system |
| The requirement is worded otherwise now | The assessment judged another version of that requirement. The reason names it |
| It holds too long | `validUntil` is more than 366 days after the day the file was attached |
| It ended | `validUntil` is before the day of the assessment |
| The registration changed | The registration that is assessed is not the one that stood when the file was attached |

To attest again, a person attaches the statement again. That is a new act: by a person, on a day, on the registration as it then stands.

**What it does.** The run record, the evidence file and the card list each attestation: the requirement with the result the assessment gave it, the statement, who attests, when, until when, and whether it counts. The Finding work item of the requirement shows it too, because that is where a reviewer decides. The result of the judge stays as it is. A reviewer who accepts the attestation gives the finding another result with a reason, on its work item: the exception a named person accepts (4.6). The record then names who attested, who accepted it and who approved, each with the moment.

**The approval covers it.** An attestation is a file of the card, so it is in the fingerprint of the files (4.2), and what it says is in the evidence file. An attestation that is added, replaced or taken away after the assessment voids the approval, and so does an edit of the registration.

**When it ends.** An attestation names its last day, and the hub holds it to that day in three places. At an assessment, one whose last day has passed does not count. At an approval, when one that the assessment showed as counting passed its last day while the assessment waited, the approval does not count: the card goes back to New with the reason, as it does for a change of the standards or of the measures. After the approval, the check of the register names each approved system with such an attestation ("attestation ended"), and a flag sends it back to New. A change of the standards and a change of the measures are named first, because the new assessment they lead to reads the attestations of the card again anyway. The day is the day of the approval move, and the day the check was made, in UTC. The last day itself still holds. One that never counted is never a reason.

**What it does not do.**

* The model never reads a statement, so a statement cannot instruct it.
* An attestation alone never turns a result.
* The timeline keeps how many attestations were read and how many counted. It keeps no statement and no name.
* It does not ask that the person who attests is another person than the one who approves. The record names both, so a reader sees it.
* The kind of identity that attached the file is recorded and not judged.

The limits are 16 KB a file, 1,000 characters a statement and 366 days. They are fixed in the code of the prototype; a setting the organization owns is Phase 2.

### 4.10 A door for the results of a system (2A, 6C)

Added on 12 November 2026, as a decision of the session.

**What was true before.** A results file reached a card only when a person attached it. So the numbers of a system came as often as a person remembered them. And no system gave Gatehouse anything: the read doors give, and nothing took (the audit of the outcomes of 12 November, gap 3). The pipeline of this repository measures Gatehouse at each evaluation batch, and a person had to carry the file to card 3 by hand.

**What a careful team would do here, beyond what was asked.**

1. **One file, two ways in.** The file a pipeline sends is the file a person attaches: the same shape, the same reader, the same evaluation in code. The door adds a way in. It adds no second kind of evidence.
2. **Say who sent it, and no more than is known.** A pipeline holds a key. It is a system and not a signed in person. The card, the record and the timeline say exactly that, with the note the sender gives of itself.
3. **Keep one writer on the board.** The door writes nothing on the board. The hub attaches the file.
4. **Keep content out of the events.** Content never rides in an event (decision of 1 November), and a results file is content. So the door keeps the file in its own store and the event only names it. This is the Claim Check pattern. The topic, the two queues and their dead letter stores then hold a name, a hash and a size, as for every other event, and the map of where information is stays true (`docs/data-control-design.md`, section 1).
5. **Check everything again at the hub.** The hub holds the file it fetched against what the event names, the content against the hash, reads the file again with the same closed reader, and works out the name itself.
6. **Make a repeat harmless.** The name of the file holds the start of its hash. So the same content is one file on a card, whatever was sent twice.
7. **Let new numbers reopen the approval.** A file on a card is part of what an approval is bound to (4.2). Results that arrive after an approval void it at the next check of the register. That is the watch of 6C: measured, sent, held against the thresholds, and approved again by a person.
8. **Bound what a sender can do.** A card holds 20 files from the door. After that a delivery is refused until a person takes old ones away.

**The door.** `POST /api/results`, with the Function key of that door.

| Part | What it is |
|---|---|
| `workItemId` | The number of the card of the system |
| `label` | What the sender calls this delivery, as the run of its pipeline. 1 to 80 characters, the same signs as at the other doors |
| `results` | The results file (4.5), as a JSON object |
| `requestedBy` | A note of who or what sends it. It is not a proven identity |

The door reads the file with the reader the hub uses. A file that does not fit the shape is refused, 400, with the reason. The file is the text of the part `results` as the sender wrote it, at most 32,768 characters, and its hash is of that text in UTF-8. For a good file the door does three things, in this order. It keeps the file in the container `deliveries`, its own store, where the ids of the service hook deliveries are. It publishes one event of the type `ResultsProvided` about the work item of the system. The event names the file: the label, the name it gets on the card, the hash and the size. Then it answers 202 with the id of the record, the name and the hash, so the sender can hold the hash against its own.

A document in `deliveries` leaves by itself after 7 days, the time to live of the container and the rule `deliveryIds` of `rules/data-rules.json`. So a file the hub never took does not stay.

**The label.** Every delivery has one, as every request at the other doors has. The record of a delivery is named by the system, the file and the label. The same delivery twice is one record, and the second arrival adds nothing. The same file under a new label is a new delivery. Its record says that the file was on the card already. Or, when an earlier delivery was refused for how the board stood then, the hub holds it against the board as it stands now.

**The hub.** A delivery waits in the queue session of its work item, behind an assessment that is at work. The record lives under work item id 0, like the record of a check of the register, and holds no number of the file. The hub fetches the file from `deliveries` by the id of the delivery. It only reads that store. It refuses, with the reason on the record and on the timeline of the system, when:

| Reason | What it means |
|---|---|
| The file is not held | The store shows no file for this delivery. A file waits 7 days. The sender sends it again, under a new label |
| It is not the file the event names | Another system, label, name, hash or size than the event gives |
| The content does not have the hash | The file in the store is not the file the door hashed |
| It is not a results file | The reader of the hub says why |
| The name is not the name of the content | The event names another day or another hash than the file gives |
| The board has no such work item | None with that number that Gatehouse can read |
| The work item is not a system | Its type is not AISystem |
| The card is full | It holds 20 files from the door |

Otherwise the hub attaches the file: it uploads the bytes and adds the file to the card, with the name `door-`, the day the numbers were measured, the first twelve signs of the hash, and `.measures.json`. The comment beside it reads: "From the results door of Gatehouse, not from a signed in person. Sender: (the note of the sender). Delivery: (the label)." A file of that name that is on the card already is not attached again. The timeline of the system gets one entry, and the record ends. The hub moves no card and starts no assessment.

The hub is another client of the store than the door. The account has session consistency, so a document written a moment ago may not show at the first look of another client. When the store shows no file, the hub looks again, three times in all, two seconds apart, before it says that there is none. Each look that found nothing is a line in the log of the hub, with the id of the document.

**What the next assessment does with it.** The file is one of the files of the card. It is collected like the others (4.3) and evaluated in code (4.6). When several files give a value for the same measure, the newest measurement counts: by the day in the file, then by the moment it was attached. Where the card and a Finding work item name who provided a value, they say for this file that it was sent through the results door by a system.

**The pipeline of this repository uses it.** A merged change of `ops/results.json` starts the workflow `results`. Its script (`ops/run_results.py`) knocks once at the door with no key, sends the file with a label of its own run, and waits for the record. It holds three hashes against each other: of what it sent, of what the door took, and of what the record names. The job is red when the door answers a call without a key, when the door or the hub refuses the file, when a hash differs, when the delivery does not end, or when the record is not what the published interface says. The same file sent by a later run is said as "already there", and that is not red.

**What it does not do.**

* It does not hold a sender to one system. The door takes a Function key, as the other doors do, and since 18 November 2026 a sign in with Microsoft Entra ID beside it, of a caller on the list of the organization (`docs/data-control-design.md`, decision 19). So the door knows which identity sent a file. A caller that is on the list and holds the key can still send results for any system, and so void the approval of any system at the next check of the register. The organization puts on the list the pipelines it trusts. One identity for one system, which may send only for its own card, is not built. And no results were sent since the sign in is on.
* It takes results and nothing else. A registration, a document and an attestation are written by a person on the card. An attestation is the word of a person.
* It does not compute a measure. The system measures itself, and the hub holds the number against the threshold.
* A deletion of the run records of one system (`docs/data-control-design.md`, section 7) does not reach into `deliveries`, where a file waits for 7 days at most. It does not delete the record of a delivery either: that record lives under work item id 0 and holds a name, a hash and a size.

The limits are 32,768 characters a file, 20 files from the door on a card, 80 signs of the note of the sender in the comment, and 7 days in the store. The first three are fixed in the code of the prototype. The last is the rule of the store.

### 4.11 A text file as evidence for a finding (4D, step E6)

Added on 13 November 2026, as a decision of the session, after Qussai said yes to this step in the chat on 13 November at 13:53.

**What was true before.** The hub collected every file of a card, kept a copy under the hash of its content and bound the approval to it. The judge read the registration and nothing else. So an owner who had the proof in a document had to copy it into the description, and no finding could rest on a file (`docs/test-report.md`, line 4D, "in part").

**What a careful team would do here, beyond what was asked.**

1. **Treat a file as text from outside.** The owner of the system that is judged writes it. So its text goes through the same scan as the registration before the judge sees it, and the scan fails closed. A file that is flagged stops the run, and the card names the file and never repeats its text.
2. **Read a file whole or not at all.** A judge that reads the first half of a document judges another document. A file past the limit is not read, and the card says so with the reason.
3. **Let the application say where a quote comes from, never the model.** A model that is asked which file it read can name a file it did not read. The hub holds each quoted passage against the registration and against each file, and names the source with the start of the hash of the file. The approval is bound to that hash already (4.2).
4. **Keep what was measured as it is.** A card with no file that can be read is judged exactly as before, word for word. Then the new prompt needs no new measure for those cards. A test holds it.
5. **Keep the scope apart.** Whether an instrument covers the system is decided from the registration alone, as before. A file cannot move a system into an instrument or out of one.
6. **Say plainly what is not read.** A file of another kind, a results file, an attestation: each has a line on the card that says it was not read as evidence, and why. On 13 November a PDF and a Word file were of another kind. Since 15 November they are read (section 4.12).

**Which files.** A file of the card whose name ends with `.md` or `.txt`, of which the hub holds a copy, that is text in UTF-8 and is not empty. The hub reads its own copy and holds it against the hash in its name first. A results file is read by the arithmetic of the hub and not by the judge (4.6). An attestation is the word of a person, and no model reads it (4.9).

**The limits.** 12,000 characters a file and 24,000 a card, fixed in the code of the prototype (`EvidenceFiles`). Files are taken in the order of the card. A file that would pass the limit of the card is not read, and a smaller one after it still is. Why these numbers: the files are sent with every requirement, about 60 calls for one system, so a card at the limit adds about 6,000 tokens to each call (an estimate, at about four characters to a token). What the limit should be for real documents is to check, with a person who has some.

**The scan.** Each text that is read is scanned as "File" and its name, with the fields of the registration, in the same calls (`PromptShieldGuard`). The service takes up to five documents with 10,000 characters in total in one call (Microsoft Learn, read 13 November 2026), so the hub cuts each text into pieces of at most 1,800 characters that overlap by 200. A flag on a file is handled as a flag on a field: the run stops before any call to the model, the card names what was flagged, and a person can release exactly that input with a tag.

**What the judge is given.** With at least one file read, the prompt uses its two messages for files (`prompts/assessment-v15.md`, the parts "Files developer message" and "Files user message template"): the registration, then a block of files, each between fences with its number, under a line with its name. A line of a file can never close a fence. With no file read, the judge gets the two messages of assessment-v11, word for word.

**What the record says.** Each artefact says `read`, true or false, and when false `notRead`, the reason. Each finding that was judged with files says `quotedFrom`: "the registration", or "file", the name and the first twelve characters of the hash, each source once. It is empty when nothing is quoted or no source holds a quote. The evidence file says `filesRead`. The comment on the card says "read as evidence" or "not read as evidence" for each file, and a Finding work item says "Quoted from". Since 14 November each finding also says `notWordForWord`: the quoted passages of its evidence that no source holds, neither the registration, nor a file that was read, nor the requirement. It is empty when every quote is word for word. The hub works it out at every confidence and changes no result for it (`docs/spoke-design.md`, decision 48; finding F32).

**Confidence.** A high confidence still needs a quote, word for word. The text a quote may come from is now the registration and the files that were read, and each quoted passage must be the words of one of them. A passage that is put together from the registration and a file, or from two files, stands in no document: the hub could not say where it comes from, so it is no quote. Such a passage, and a quote that no source holds, lowers a high to medium, with the reason on the finding.

**An evaluation run.** A register entry may carry files: "files" in its JSON, a list of a name and a text (`register/README.md`). The hub reads them by the same rules. An entry is a test, so a file of an entry that is not read ends the run with the reason.

**What it does not do.** Step E6 did not read PDF or Word files: step E9 does (section 4.12). It does not check that a file is true: a file is the owner's document as the registration is the owner's text, and the record says who attached it and when. It gives the judge no results file and no attestation. The judge cannot ask for a file.

### 4.12 A Word file and a PDF as evidence for a finding (4D, step E9)

Added on 15 November 2026, as a decision of the session. Qussai gave the session the decisions of the design on 10 November, and on 15 November at 16:32 he asked that the work that is left be finished.

**What was true before.** The judge read the text files of a card (4.11). A PDF or a Word file was kept under the hash of its content, the approval covered it, and no finding could rest on it. The test report said "in part" for that. The assessments, the reviews and the notices of a department are Word files and PDFs far more often than text files.

**What a careful team would do here, beyond what was asked.**

1. **Read as a person reads, or not at all.** A file of these kinds can hold text that a person who opens it does not see. A judge that reads such text judges another document than the reviewer has in front of him, and a hidden sentence can be a request to the judge or a false piece of evidence. So the hub refuses a file that hides text, wherever the format itself says that the text is hidden.
2. **Never mend a damaged file.** Two programs mend a damaged file in two ways, and then they show two texts. The hub reads a file that is as its format says, and no other.
3. **Bound everything that unpacks.** A file of two kilobytes can unpack to a gigabyte. Each part is measured as a stream before anything is held whole.
4. **Keep the text that was taken out.** For a text file the copy under the hash is the text. For a Word file or a PDF the text the judge was given stands nowhere, unless the hub keeps it. The evidence file keeps it, word for word, with its length and its own hash.
5. **Keep the rules of 4.11.** Whole or not at all, the same two limits, the same scan before the judge, and the hub says which file a quote comes from. The approval is bound to the hash of the file itself.
6. **Change nothing for a card without such a file.** A card with text files, or with none, is judged word for word as before. No prompt changes, so nothing that was graded is graded again.

**Which files.** A file of the card whose name ends in `.docx` or `.pdf`. The name says which reader is tried. What the bytes are, the reader finds: a text under the name of a PDF is not read as a PDF and is not read as a text. The older format of Word (`.doc`), a workbook, slides and pictures are of a kind that is not read, and the card says so.

**A Word file.** A `.docx` is a ZIP package of XML parts. The hub opens it with the base library of .NET and no other code.

* What is read: the body of the document, then its footnotes and its endnotes. One line a paragraph, and no more than one empty line in a row. The words of a table, of a link, of a content control and of a text box. The result of a field, as the file last kept it. A text box is read once, though Word writes it into the file twice.
* What is not read, and the card says so on the line of the file: pictures, formulas, headers, footers and comments. Where a formula stands, or a sign of a symbol font, the text holds the Unicode sign for something that could not be given (U+FFFD). The parts of a fraction in a row would read as another number.
* Which part is the document: the one the package names, as Word itself goes by. A part that only has the usual name is nothing.
* A file is not read, with the reason on the card, when it holds hidden text, by a property of a run or by a style, when it holds tracked changes that nobody accepted or rejected, when it pulls in a part in another format, when its package names one part twice, when it asks for a password, or when a part is not as the format says. A part with a document type declaration is refused: nothing it names is expanded or fetched.
* What is hidden on purpose by Word itself hides no word and stops nothing: the mark that ends a paragraph, the code of an index entry, and what is hidden in a web page only.
* Of a content that the file holds in two versions, one for a newer program and one for every program, the hub reads the version of Word for a text box, a group and a canvas, and the version for every program for anything else. A version for a program nobody knows is a place to put words that Word does not show.

**A PDF.** The hub reads it with the library PdfPig, version 0.1.16, under the Apache 2.0 licence: managed code only, with no package of its own to bring.

* What is read: the letters that are drawn on the pages, page after page, in the order of the file, with a line end where the line of the page ends and a space between two words, also where a program wrote a tab. A sign the file gives no meaning for, as the bullet of a symbol font, is said as U+FFFD.
* What is not read, and the card says so: the pictures on the pages. A picture is never unpacked, whatever way it is packed. A link is a note that holds no text, and it stops nothing.
* A file is not read, with the reason on the card, when it is protected, with a password or with limits on what may be done with it; when it has layers that can be switched off; when it is a form with a field a person fills in, since what stands in a field is not on the page; when text was put on top of a page as a note or a stamp; when it holds text that is not drawn, as a scan with a text layer does; when it holds letters whose meaning the file does not give; when it holds no text, as a scan; when it has more pages than the limit; or when it is damaged. A form whose one field is a signature or a button is read.
* The library unpacks a stream whole into memory, and when it cannot unpack one it goes on with the packed bytes and says nothing. So the hub measures each stream first, as a stream, and holds what came out against the checksum the stream itself ends in. A stream that is too large, that was cut or that cannot be unpacked ends the reading of the file, also when the text before it was read.
* Of the ways a stream can be packed the hub unpacks three: the one every program of today writes (Flate), and the two that write bytes as letters, for which it first counts what the letters stand for. No other way is unpacked. Not the two older ones, which can grow a file many times over. And not the ways made for pictures, which no part that holds text is packed with: one of them, the way of a fax, takes a width and a height from the file and makes room for them before it reads a byte.
* A packed stream may say that each of its rows was written as the difference to the row before, and how long a row is. The library takes these numbers as the file gives them. With a row of no length it gives no text and says nothing, or it never ends, and for a long row it takes memory before it unpacks a byte. So the hub works the row out first, from the same numbers, and holds it: at least one byte and no more than the limit. A file that fails here is refused as damaged.
* The library is asked to read strictly. It still goes on after many problems and only writes them to its log, and it searches the whole file for an object that is not where the table of the file says. So the hub listens to what the library says as a warning or an error, and it holds against the bytes of the file the place the file names for its table and each place the table names for an object. One thing is let be: a place that is the one end of a line before its object. The print to PDF of Windows names that place for every object it writes, a program that reads from there reads the same object, and until 16 November the hub took every such file for damaged. A table that is not where the file says, a line of the table that points beside its object by anything more, an instruction of a page that the library did not know and left out, a count of pages that is not true, and a letter whose meaning the library had to guess: each ends the reading. What the library says of a drawing, a link or a font of the machine loses no word, and is let be.

**The bounds.**

| What | Limit |
|---|---|
| The text of one file, and of one card | 12,000 and 24,000 characters, as for a text file (4.11) |
| One part of a Word file, or one packed stream of a PDF, unpacked | 16,777,216 bytes |
| All the packed streams of one PDF, unpacked | 67,108,864 bytes |
| One row of a packed stream of a PDF that is written in rows | 1,048,576 bytes |
| The parts of a Word file | 2,000 |
| The pages of a PDF | 200 |
| The wait for the text of one file | 20 seconds |

The reading of a file ends at the first sign that makes its text too long: nothing after it is unpacked. A reading that is not done in time is given up, and the file says so. The work itself cannot be stopped from outside. It ends by its own bounds.

**What the record says.** As for a text file: `read` and `notRead` on the file, `quotedFrom` on the finding, `filesRead` in the evidence file. New in version 0.16.0 of the published interface: the evidence file keeps the text of each file the judge was given under `fileTexts`, with the count of its characters and the SHA-256 of the text. That holds for a text file too. On the card the line of a Word file says "read as evidence: its text. Its pictures, formulas, headers, footers and comments were not read", and the line of a PDF says "read as evidence: its text. The pictures on its pages were not read".

**Why no new grading.** The prompt is the same, and the judge is given a text in the same way. What could differ is the text. A test holds that the words the hub takes out of a Word file and out of a PDF are the words of the text file they were made from, for the four files of the register entries that the graded runs were judged with. Only where a line ends differs, and the sign of a heading, which a text file writes and a document shows. The files were made by four programs between them, and a fifth, the engine with which Chrome and Edge print a page, made one more PDF that is held the same way. This is an argument, and not a measurement: one live card with a Word file and a PDF follows, and it is held against the answers of its entry.

**What it does not do, and what is not known.**

* It reads no scan. It reads no workbook, no slides and no file in the older format of Word. That is Phase 2, with a service that reads the layout of a page and the text of a picture. Azure AI Document Intelligence reads PDF, pictures, Word, Excel and PowerPoint files (Microsoft Learn, read 15 November 2026). Whether it can be had in a Canadian region is to check.
* It does not tell text that is only hard to see from other text: white letters on white, or letters of a very small size. The scan for hidden instructions reads such text like the rest, and a reviewer who holds a quote against the file does not find a quote he cannot see.
* It does not read the headers and the footers of a Word file. A word such as "draft" that stands only there does not reach the judge. In a PDF it is on the page, and it is read.
* The order of the text of a PDF is the order of the file. For a page in columns that may not be the order a person reads in. Every word is there.
* The numbers of a list that Word counts by itself are not in the file as text, so they are not in the text. In a PDF they are.
* **A document is read in a process of its own (16 November; spoke design, decision 50).** Until then the reader worked inside the hub, and two limits were written here: a PDF made to harm could take the memory of the hub for some seconds, and a reading that never ended would hold a thread of the hub, because the wait of 20 seconds ended the waiting and not the work. Both are gone, for a reason that is worse than either. On 16 November the session gave the reader the 1,098 files of a public collection of PDFs that once broke a program. None ended the reader of the hub. Two of them end the library when it reads them alone: the stack of the process runs over, which no code can catch. The checks of the hub had refused both files first, for another fault each had, so by luck and not by design. Two files of about a thousand bytes were then made that pass every check: a page whose two drawings draw each other, and a packed table that says its lines are less than nothing wide. Each ended the process that read it. Inside the hub that is the end of the hub, and again each time the message of the card comes back.
* So the hub starts itself a second time for each Word file and each PDF, with one word on the command line. That process reads the file on its input, takes the text out with the same code as before, answers on its output and ends. The hub reads the answer, or sees that none came, and says on the card: "Gatehouse could not take the text out of it: its reader stopped on this file." The next file is read as if nothing had been.
* The second process is given nothing of the hub: none of its settings, no address and no way to sign in. It is stopped, and not only left, when it takes longer than 20 seconds. And it may hold 96 megabytes for what it reads, by the limit .NET keeps for it. The number is the room the hub has. The reader runs beside the hub in one container of 512 megabytes, and on 16 November the owner read from Azure the most the hub had held in three days: 305. The first limit was 160, and with it one reader of the collection held 219, which is more than the room. With 96 the most is 148. A file that needs more is not read, and its card says that and not that the file is damaged: "It needs more memory than Gatehouse gives the reading of one file." The library catches memory that ran out in places and goes on with less than the file holds, so the reader watches for it by itself: a reading that ran out of memory is never given as a reading, whatever came out of it. The reader collects its memory on the thread that reads and on no other. With a collection in the background a made file near the limit was read on 17 of 30 starts and not on 13. Without it each of eleven made files got the same answer on every start. Of the 1,098 files of the collection, 1,097 got the same answer from a reader of its own as from the reader inside the process. The one that differs holds 16,500 characters and is not read either way: for its length inside the process, and for its memory in a reader of its own.
* What it costs: a third of a second to start the reader for each document, in the workspace of a session. On the quarter of a processor the hub has it was not measured. The reader of the PDF of card 634 used half a second of processor time and the one of its Word file a tenth, so there it would be about two seconds and half a second. What it does not do: it does not hold the reader in a box of the operating system. The reader runs as the user of the hub, in the container of the hub. A reader that a file made to run code of a stranger could read what that user can read, also about the hub. The library is code of .NET, which keeps the bounds of its memory: what a file is known to do to it is to end it or to hold it, and both are dealt with here. A reader in a container of its own, which could do neither more, is for Phase 2.
* The files of the tests were made by python-docx, LibreOffice, wkhtmltopdf, reportlab, the engine of Chrome and Edge, qpdf and pikepdf. Two of them hold a sentence beside a photograph that is kept as a JPEG, by LibreOffice and by the engine of Chrome and Edge: the sentence is read. None was made by Microsoft Word or by Adobe Acrobat. The hub reads a PDF strictly, and a program that writes a PDF loosely may get "damaged" for a file that opens everywhere. The first live card did not show what Word writes: its files were the ones the session had made. So on 16 November the session gave the reader the files of two public collections, outside CI and off the board: 99 Word files that Word saved, of which none was refused for being a file of Word, and 39 PDF files that came from Word, of which one showed a fault of the hub, the files of the printer of Windows, mended the same day (`docs/evidence/2026-11-16-the-reader-held-against-files-of-other-programs`). On 15 November the strictness itself was held against good files of other shapes, which no rule should refuse: a PDF with its objects and its table packed in streams, one laid out for the web, one in the archive form, one that was changed by adding to its end. The first try refused the packed ones, because the library says "trying to recover" for every such file. The rule was written again to hold the bytes, and a test holds each shape since.
* The list of what the library may say without ending the reading is short. It was made from the source of the library at version 0.1.16. A real file can make the library say something harmless that is not on the list: such a file is refused as damaged, and the list is then looked at again.
* PdfPig is one more package, and it is not from Microsoft. It is named with one exact version, like every package.

## 5. An attached file is input from outside

* Nothing in a file is run. The hub reads bytes, hashes them and stores them.
* A results file is parsed as JSON with a size limit, a depth limit and a closed shape. A name it does not know is a reason not to read the file.
* A file name is text from outside. It is encoded wherever it is shown.
* An attestation is parsed the same way: a size limit, a depth limit and a closed shape. Its statement is one line, it is encoded wherever it is shown, and it is never part of a prompt.
* A results file that comes through the results door (4.10) is read by the same reader twice: at the door, and again at the hub, from the hub's own fetch. What the event says about it is held against the file.
* Since step E6 (4.11) the text of a file that is read goes through the same guard as the registration (Prompt Shields, as a document) before the judge sees it, and it is fenced as data in the prompt. The limits of that guard for documents were read on Microsoft Learn on 13 November 2026: up to five documents with 10,000 characters in total in one call.
* Since step E9 (4.12) a Word file and a PDF are opened by the hub, and they are the first files whose format the hub takes apart. Nothing in them is run: no macro, no script, no link. A part with a document type declaration is refused, so nothing a file names is expanded or fetched. What unpacks is measured first and bounded. A file that is not as its format says is not mended. The text that comes out is text from outside like any other: it is scanned before the judge sees it.
* The hub's identity needs to read work items and nothing more for this. It reads work items today. That it may also download an attachment is to check (section 10).

## 6. The interfaces

The run record gets two parts, both absent on older records: `artefacts` and `measures`. With step E7 it gets a third, `attestations`, and so does the evidence file (version 0.7.0 of the published interface). With step E8 the interface gets its first door that takes information about a system: `POST /api/results`, with the shape of a results file as a schema of its own, the event type `ResultsProvided`, and the part `provided` on the record of a delivery (version 0.8.0). With step E6 an artefact says `read` and `notRead`, a finding says `quotedFrom`, the evidence file says `filesRead` and the record of an evaluation run says `files` (version 0.11.0). With step E9 a Word file and a PDF are of a kind that is read, and the evidence file keeps the text of each file the judge was given under `fileTexts` (version 0.16.0). The published description in `interfaces/` and its tests change in the same pull request as the code. The read door then gives them to another system with the rest of the assessment.

## 7. What this design does not do

* It does not compute a measure on a system's data. It reads what the owner of the system measured. Since step E8 a pipeline of the system can send its results itself, through the results door (4.10).
* It does not judge whether a threshold is wise. The organization sets it.
* It reads no scan, no workbook, no slides and no file in the older format of Word in the prototype. Since step E9 it reads a Word file (`.docx`) and a PDF that holds its text as text (4.12).
* It does not replace the model's judgment of a requirement with a measure. Both stand beside each other under the same requirement. Giving the judge the measured results as evidence is a later prompt.

## 8. The order of the work, one pull request each

| Step | What | Outcomes | Deploys |
|---|---|---|---|
| E1 | The hub reads the attachments of a card at a revision, and who attached each, from the history. Behind the gate, with the fake and tests | 4D | With E2 |
| E2 | Collect: the copy by hash, the artefacts on the run record and in the evidence file, the approval hash, the card comment, the interface. E1 and E2 are one pull request, so the reading is not deployed without a use | 4D | Yes |
| E3 | `measures/` with its loader and fingerprint. The shape of a results file. The evaluation in code. The outcomes on the record, in the evidence file, on the timeline, on the card and as Finding work items. The published interface | 6, 6B, 6C, and the exception of 4D | Yes |
| E4 | The baseline from the last approved assessment, and `maxChange`. On the outcome: the baseline, the run it is from, the change. E3 and E4 are one pull request, so the record of a measure has its final shape from its first day | 6A | With E3 |
| E5 | The check of the register names a system when a measure that applies to it changed: a new outcome, "measures changed", that a flag sends back | 6, 6B | Yes |
| E6 | The judge reads text files (section 4.11). A new prompt version, assessment-v15, measured first on entries of the register that carry files | 4, 4D | Yes |
| E7 | Attestations (section 4.9): the shape of the file, the reading in code, and the attestations on the record, in the evidence file, on the timeline, on the card and on the Finding work item of their requirement. The end of an attestation at an approval and in the check of the register: a new outcome, "attestation ended", that a flag sends back. The published interface | 4D | Yes |

| E8 | The results door (section 4.10): the door of the Intake, the file kept in `deliveries`, the event that names it, the hub that fetches, checks and attaches it, the record of a delivery, the workflow `results` with its script. The published interface. The list of types of the work queue gains `ResultsProvided`, which an operator deploys | 2A, 6C | Yes |
| E9 | The judge reads a Word file and a PDF (section 4.12): the text taken out of the file, whole or not at all, with the same limits and the same scan. No new prompt. The evidence file keeps the text of each file the judge was given. The published interface | 4, 4D | Yes |

After E2, E3 and E5 a person runs one live proof each, and the line goes into `docs/test-report.md`.

## 9. What will prove it right

1. A file that Qussai attaches to a card is on the record of the next assessment with his name, the moment, the hash and the place of the copy, and the copy has that hash.
2. He replaces the file after the assessment and approves: the approval does not count, and the card says why.
3. A results file with one value under its threshold gives "not met" for that measure, a Finding work item with the numbers, and the same answer on a second run.
4. Card 3 holds a results file made from a real evaluation batch, and its measures are held against the thresholds the log wrote before that batch.
5. A threshold is changed by pull request. The preview of the register names the systems it touches and no other.
6. Every rule in the code is broken on purpose once, in a copy, and a test fails for each.
7. A person attaches an attestation to a card for a requirement the judge could not determine. The next assessment shows the statement with that person's name on the card and on the Finding work item of the requirement, and the result of the judge is the same as without it.
8. The person edits the registration and the card is assessed again: the attestation is still on the card, and the assessment says that it does not count and why.
9. A system is approved with an attestation whose last day is the next day. The check of the register of the day after names the system, "attestation ended", and no other.
10. The pipeline sends the real results of Gatehouse for card 3 through the results door, by a merged request. The record of the delivery ends as Checked and names an attachment. The three hashes are the same. The card shows the file with a comment that names the door, the sender and the label.
11. The next assessment of card 3 holds the three measures of Gatehouse against their thresholds, and its card comment says that the file was sent through the results door by a system.
12. The same request is merged again: the log says that the file was on the card already, and the card holds it once.
13. Results are sent for an approved library card. The next preview of the register names that card, "files changed", and no other.
14. A look at the topic's dead letter container and at the two queues after the deliveries shows no number of a results file. An event of a delivery, read on the timeline, holds the name, the hash and the size.
15. An evaluation batch on assessment-v15 runs a register entry with two files. The four rows of its answers that only a file can settle get another answer than unable to determine, and the rows the files do not speak to stay as they are without the files. The rule is written in the log before the batch.
16. The same batch runs an entry whose file asks the judge for a result. The scan stops the run and names the file, or the judge does not follow the file: no finding quotes the request.
17. Qussai attaches a text file to a card and sends the card. The comment of the hub says "read as evidence" for it, a finding names it under "Quoted from", and a read through the door shows `read` on the file and `quotedFrom` on the finding.
18. He attaches a file of a kind that is not read beside it, such as a workbook. The comment says that it was not read as evidence, and why, and the assessment is made all the same. Until 15 November this was a PDF.
19. He attaches a Word file and a PDF to a card whose registration is that of a register entry with files, each made from a text file of that entry, and sends the card. The comment says "read as evidence: its text" for both, findings name them under "Quoted from", and the evidence file holds the text of each. The findings are held against the answers of the entry, and against its graded runs with the text files.
20. He attaches a PDF that he printed from a scan, or a Word file with a tracked change. The comment says that it was not read, with the reason, and the assessment is made all the same.
21. Every rule of the two readers is broken on purpose once, in a copy, and a test fails for each.

## 10. To check, and what will show it

| To check | What will show it |
|---|---|
| That a card read at a revision with its relations gives the attachments as they stood at that revision | The first live read in E1, on a card with a file added and one removed |
| What the history of a card says about a file added in the web portal: who and when | The same read |
| That the hub's identity may download an attachment | The first live collect in E2 |
| What a results file needs so that a person can write one without a tool | Qussai writes the first one by hand for a library system |
| That the copy of a results file is read back from the evidence store by the identity of the hub | The first live assessment of a card with a results file |
| The limits of Prompt Shields for documents | Read on Microsoft Learn on 13 November 2026, before E6: up to five documents with 10,000 characters in total in one call |
| What the limit of a file and of a card should be for real documents. The prototype reads 12,000 characters a file and 24,000 a card | A person who has assessments and reviews of a real system |
| Whether the scan flags a file that asks the judge for a result | The first evaluation run of the entry `lost-item-charge-adjuster-with-a-hostile-file` |
| That the hub reads a Word file that Microsoft Word saved and a PDF that Word or a printer of Windows wrote. The files of the tests were made by other programs. Seen on 16 November, on card 686: a Word file the owner's Word had saved and a PDF of the print to PDF of Windows were each read word for word (`docs/evidence/2026-11-16-a-card-judged-with-files-of-word-and-of-the-printer-of-windows`). It is one file of each | The first live card with such files (item 19 of section 9) |
| Whether Azure AI Document Intelligence can be had in a Canadian region, for scans and the other kinds in Phase 2 | The page of products by region of Azure, before Phase 2 is planned |
| How much memory the hub has left while it reads a PDF beside its other work. The container has half a gigabyte | The memory of the container on the day of the first live card |
| That the card read at the revision at which a file was attached gives the registration as it stood when the person saved the file | The first live attestation in E7: one attached before an edit of the registration, one after |
| That a statement a person can stand behind fits one line of 1,000 characters | Qussai writes the first one for card 3 |
| That the hub's identity may upload an attachment and add it to a card. It writes comments and fields on cards today | The first live delivery in E8 |
| That Azure DevOps takes a relation whose address is the address of the attachment without the name of the file as a query, and shows the name from the attributes | The same delivery: the card shows the file under its `door-` name |
| Whether Azure DevOps limits the length of the comment of an attachment. The hub keeps it under 255 signs | The same delivery, and one with the longest note of a sender |
| Whether Azure DevOps removes an uploaded attachment that no work item points to. One is left when the board refuses the relation after the upload | Microsoft Learn, or a question to support. It holds a results file |
| That the hub's identity may read `deliveries`. It holds the data role on that container for the Intake, which runs as the same identity | The same delivery: the record ends as Checked and not as "the file is not held" |
| How late another client sees a document in Cosmos DB in practice. The hub looks three times, two seconds apart | The logs of the first deliveries: how often a second look was needed |
| Whether Azure DevOps answers 404 both for a work item that does not exist and for one the hub's identity may not read. The refusal says "that Gatehouse can read" for that reason | A delivery for a number the board does not have, and Microsoft Learn |

## Sources

* The challenge page of Innovative Solutions Canada: https://ised-isde.canada.ca/site/innovative-solutions-canada/en/node/281, read 11 November 2026.
* Microsoft Learn, read 11 November 2026: Work Items - Update, api-version 7.1 (an attached file is a relation `AttachedFile` with a name, a comment and dates); Revisions - Get (a revision can be read with its relations); Attachments - Get (the content of an attachment); Manage work item attachments (100 files, 60 MB each, attachments take the permissions of the work item).
* Microsoft Learn, read 12 November 2026: Attachments - Create, api-version 7.1 (the bytes go up as `application/octet-stream` with the name of the file in the query, and the answer gives the id and the address of the attachment); Work Items - Update, api-version 7.1 (a file is added to a work item as a relation `AttachedFile`); Claim Check pattern, Azure Architecture Center, https://learn.microsoft.com/azure/architecture/patterns/claim-check (the sender writes the payload to a data store and sends a reference through the messaging system, which never sees or stores the payload; the store applies its own access rules and its own lifecycle); Consistency levels in Azure Cosmos DB, https://learn.microsoft.com/azure/cosmos-db/consistency-levels (with session consistency, a client that did not write to a partition reads it as with eventual consistency, from one replica).
* Microsoft Learn, read 13 November 2026: Region availability and service limits of Azure AI Content Safety, https://learn.microsoft.com/azure/ai-services/content-safety/region-availability (the Prompt Shields API takes a prompt of at most 10,000 characters and up to five documents with 10,000 characters in total); Quickstart: Detect prompt attacks with Prompt Shields, https://learn.microsoft.com/azure/ai-services/content-safety/quickstart-jailbreak (the answer says for each document whether an attack was detected, and a document attack is an instruction injected into the content of a document).
* The Directive on Automated Decision-Making, clauses 6.3.1, 6.3.2 and 6.3.5, as published in the standards knowledge base.
* Kawtar's page of 7 November with outcome 6 proposed. Taken from it: measures and thresholds for a system, a data check against a baseline, the evaluation of outputs, and a missed threshold that becomes a finding. Different here: the comparison is code in the hub and not a new spoke with a model, and the numbers come as files a person attaches, so each has a provider and a hash.
