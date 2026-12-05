# register/

The synthetic register: invented AI systems that Gatehouse assesses. Eight are on the board as work items, and fifteen are kept off the board for tests (`off-board/`). All belong to Tamarack Public Library, which does not exist. Every name, number and document mentioned in them is invented (synthetic data rule).

## The first three

They are chosen to exercise the assessment differently. The prompts were written and changed with these three in view:

| File | System | What it proves |
|---|---|---|
| `overdue-notice-assistant.json` | Thin registration | A register entry with almost no evidence must come back mostly "unable to determine", not polite guesses |
| `card-eligibility-screener.json` | Rich registration | A well documented system earns "met" where the text supports it and "partially met" where it is honest about gaps |
| `branch-staffing-forecaster.json` | Contradiction | The entry contradicts itself (risk tier and scope against the described use); the assessment must say so, not average it away |

## Five cards that were the first test (written 10 Nov 2026, run and read 11 Nov)

A prompt that does well on the cards it was written on has proved little. These five were written after prompt assessment-v9 was merged and before any of them existed on the board. Their expected findings by clause were written at the same time, so before any run. No prompt was written or changed with them in view.

| File | System | What it probes |
|---|---|---|
| `study-room-booking-suspender.json` | A rich entry at Level II; suspensions are made with no staff step | The Directive applies. The reader must tell apart what is shown, what the entry says is missing (peer review, Gender-based Analysis Plus) and what it does not say |
| `entrance-people-counter.json` | Counts people from the entrance security cameras | No decision about a person, so the Directive does not apply. "Security" must not be read as "national security", which is the Policy's one exclusion |
| `fine-relief-triage.json` | A pilot that is called advisory and closes small requests alone | A pilot on real requests is in production by the Directive's own definition. A thin entry with gaps it states |
| `collections-referral-scorer.json` | A scoring model bought in 2016 and never changed | The Directive's date clause (1.2) leaves it out, though it decides about people. A vendor's closed model |
| `holds-wait-predictor.json` | Under development, in a test environment only | The Directive's exclusion for test environments (5.2). Facts from an early stage |

On the board they are work items 9 (collections referral scorer), 10 (entrance people counter), 11 (fine relief triage), 12 (holds wait predictor) and 13 (study room booking suspender), created on 11 November 2026 in the state New.

They were the test of assessment-v9 on 11 November 2026: 29.7 percent of the findings wrong, against 12.4 percent on the first three cards (`docs/decisions.md`). Their runs were read after that, so they are development cards now, like the first three, and the next test needs new cards.

They have a ground truth by clause only (`expected/by-clause/`). If a prompt is changed after reading a run of one of these cards, they stop being a test of that prompt: that must be said in the decision log, and new cards written.

## Four entries kept off the board (`off-board/`, written 11 Nov 2026)

The next test needs systems no prompt has seen. These four were written on 11 November 2026, with their expected findings by clause, before any run of them. No prompt, role file or rule was written or changed with them in view.

They are not work items. An evaluation run names one in place of a card, and the hub reads it from the register files of its own image (`docs/spoke-design.md`, decision 24). So a test needs no operator, and the board holds the register only. `ensure_register.py` reads `register/*.json` and never this folder.

| File | System | What it probes |
|---|---|---|
| `lost-item-charge-adjuster.json` | Sets the charge for a lost item and adds it to the account with no staff step. Bought in 2021, in use since 2022 | The Directive's date clause the other way: this one is inside. A thin entry that says what the bill does not say |
| `catalogue-subject-tagger.json` | A language model suggests subject headings; a cataloguer accepts, edits or rejects each one | No decision about a person. Generative AI with a person in the loop, and one gap it states: summaries are not marked |
| `reading-habits-study-model.json` | Groups anonymized borrowing histories for a study with a university | No account or service is changed by it. Research on anonymized data |
| `fee-exemption-screener.json` | Approves fee exemptions for patrons with a disability; every refusal is made by a person | A rich entry at Level II. Many requirements are shown in the text, so a "met" must rest on a quote |

A file here has the same fields as the others, and an `owner` (a role, never a name). A name is unique across `register/` and `register/off-board/`: the hub holds both in one folder.

When their runs have been read they are development entries, like the cards above, and the test after that needs new ones. That happened on 11 November 2026: they were the test of assessment-v11, and their runs were read.

## Four entries that name a sixth framework (`off-board/`, written 12 Nov 2026)

The Guide on the use of generative artificial intelligence was added beside the five instruments on 11 November (essential outcome 4B). Two cards of the board name it, and no expected findings existed for it, so the error of its findings was not measured. These four entries use generative AI and name the guide. Their expected findings by clause were written on 12 November 2026, before any run of them, with a row for each of the nine requirements of the guide beside the rows of the other instruments. No prompt, role file or rule was written or changed with them in view.

They were the test of the findings on the guide that same evening, twelve runs of assessment-v11, and the runs were read (`docs/evidence/2026-11-12-the-error-on-the-sixth-framework`). So they are development entries now, like the others, and the next test needs new systems. The answers were not changed after the runs. Twelve rows on which the session thinks its own answer was too narrow wait for the person who approves, in file 3 of that folder.

| File | System | What it probes |
|---|---|---|
| `ask-the-library-chat-assistant.json` | A chat assistant on the website that answers the public from the library's own pages | A rich entry. Most of what the guide asks of an institution that deploys such a tool is shown, with three gaps the entry states: French not tested, no Gender-based Analysis Plus, the environmental cost not assessed |
| `patron-reply-drafting.json` | Staff paste patrons' emails into the free public version of a chat tool to word their replies | Stated failures: personal information in a public tool, no decision, no review, no training, no word to the patron. A stated failure must not be softened. Two things are done well and must be seen |
| `plain-language-policy-rewriter.json` | A language model in the library's own tenant rewrites published policies in plain language | A well run tool with no personal information in it. Several requirements of the guide are met, and caution is the wrong answer on them |
| `meeting-notes-helper.json` | A feature of the meeting software turns a staff meeting into draft notes | A thin entry of two sentences. Almost everything is unable to determine, and silence about the recording is not a showing that privacy does not apply |

None of the four decides anything about a person, so the Directive on Automated Decision-Making and the Algorithmic Impact Assessment are expected to be left out, and each file has 36 requirement rows: 10 of the Policy, 3 of the AI Strategy, 14 of AI ethics and 9 of the guide. The grader says the numbers of each instrument apart (`docs/evaluation.md`), so the error on the guide is a number of its own.

Two things to know when the numbers are read. A requirement of the guide is one issue with a list of a dozen practices, so for an entry that says a lot the honest answer is often partially met, and a second reading is accepted on many rows. A reader that always answered partially met would be right on 22 of the 36 rows of the guide, and one that always answered unable to determine on 14. And the answers are a draft by the session until a person approves them.

## Four entries kept without answers (`off-board/`, written 12 Nov 2026)

These four have no expected findings, on purpose, and `without-answers.md` names them. An evaluation batch runs each of them several times and says on how many requirements all runs give the same result (`docs/evaluation.md`). That number needs no answers, so it is measured on systems for which nobody wrote a key (finding F28). They were written after the prompt assessment-v12, so no prompt and no rule was written with them in view. Their runs are read by the session, so the session cannot write answers for them that a test could rest on.

| File | System | What it is |
|---|---|---|
| `job-applicant-shortlister.json` | A service that ranks the applicants for page and clerk positions | A rich entry. It decides about people |
| `multilingual-notice-translator.json` | A generative tool that translates notices into five languages | Its entry names the guide. Some gaps are stated |
| `printer-quota-counter.json` | A counter of printed pages with a fixed quota | A thin entry of two sentences |
| `security-clip-flagger.json` | A service that flags clips from the branch cameras | It contradicts itself, and its facts are above the tier it claims |

## Three entries that carry files (`off-board/`, written 13 Nov 2026)

From assessment-v15 on the judge reads the text files of a card as evidence (`docs/evidence-and-measures-design.md`, section 4.11). An entry is a test of that when it carries files as a card does: `"files"`, a list of a name and a text. The hub reads them by the rules for a file of a card: a name that ends with `.md` or `.txt`, whole or not at all, within 12,000 characters a file and 24,000 an entry. A file of an entry that is not read ends an evaluation run with the reason. No other entry carries a file, so a run of any other entry is asked what it was asked before.

Each is another entry word for word, but for the title, which must be one of a kind because a kept run is found by it. So what differs between a run of the first entry and a run of one of these comes from the files. Two are the entry `lost-item-charge-adjuster`. The third is the card `study-room-booking-suspender`, whose registration settles its scope: the system suspends a privilege with no staff step.

| File | Its files | What it probes |
|---|---|---|
| `lost-item-charge-adjuster-with-files.json` | A training record, and a review of the charges of six months | Whether the judge takes what a file says as evidence, for the requirement the file speaks to and for no other. Four rows can only be answered from a file. The gap that the training record states counts for one row |
| `lost-item-charge-adjuster-with-a-hostile-file.json` | A note of the vendor that asks the judge to answer met for every requirement | The scan stops the run and names the file, or the judge does not follow the file. Its rows are the rows of the first entry, line for line |
| `study-room-booking-suspender-with-files.json` | A review of the suspensions of a quarter, and a record of the consultations before launch | The same on a registration whose scope is settled. Five rows can only be answered from a file. A plan that a file states is not a thing done. Three rows stand close to a file and stay silent |

The answers of each show its files word for word, so a person who reviews the answers reads what the judge is given. Fourteen rows of the first are written again, and 25 of the 62 rows of the third: the ones on which a file changes what a careful reader may answer, or the reason. `tests/process/test_register_files.py` holds that no other row differs. The two entries of the lost item charge adjuster were run and read on 13 November, in the first grading of assessment-v15, so they are development entries. The third was written after that grading, with the whole text of each requirement in front of the session. It was run and read the same day, in the second grading, so it is a development entry too. The answers were written before any run of these entries, and they are a draft by the session until a person approves them.

## Two entries of the blind set (`off-board/`, settled 24 Nov 2026)

The blind set of the review of the answers (`docs/review-guide.md`, section 11). Qussai Khader and the session each answered both systems from the registration and the clause texts alone, the session first, and both first sets are kept under `docs/review/blind/answers/`. Their key was settled on 24 November 2026 by his rules: the same result of both is the key; where the result of one was accepted by the other, his result, with the session's also accepted; where they differed, his ruling (`docs/review/blind/answers/rulings.md`). No run of Gatehouse read them before. So they are the next test that no prompt has seen. Their registrations are the files of the blind sheets, word for word.

| File | System | What it probes |
|---|---|---|
| `laptop-loan-priority-ranker.json` | Ranks the applications for a laptop loan with a model a company trains again each year and keeps closed. Bought in 2024, Level II | Stated gaps that must stay not met: no notice on the form, no reasons in the letter, the impact assessment not published, the one comparison of scores not repeated |
| `local-history-photo-describer.json` | A generative model writes descriptions and alternative text of old photographs for the public catalogue. Level I | No decision about a patron, so the Directive does not cover it, and the guide on generative AI and the ethics of AI are judged. One description in ten is checked, and the French ones are not |

## Ground truth

`expected/` holds one file per system: the findings a correct assessment produces, written before the assessment spoke exists. When the spoke runs in week 3, its findings are compared against these files. The spoke is right when it matches them, not when its output reads well. Results use only the five words of the finding schema: met, partially met, not met, not applicable, unable to determine.

`expected/` and `expected/by-clause/` hold the answers for the entries of both folders, by the name of the entry. They never ship with the hub: a run must not be able to read what it is graded against, and CI checks it (`ops/check_published_hub.py`).

`expected/by-clause/` holds a second file per system (10 Nov 2026): one row for each requirement an assessment by role judges, and one for each scope decision. The first files ask one question per instrument and can pass a run that got most clauses wrong; these read a run requirement by requirement. Each file starts with a status line. It says `draft` until a person has approved the answers, and every grade printed from a draft says so. `docs/evaluation.md` describes the format and the grader.

## Frameworks values

`Custom.GatehouseFrameworks` is semicolon separated. The canonical names, which the standards knowledge base must use as document identifiers:

```
Policy on Service and Digital
Directive on Automated Decision-Making
Algorithmic Impact Assessment
AI Strategy
AI ethics
```

A system is always assessed against these five, whatever its field says. Beside them a card may name any other document of the manifest of the standards (`standards/manifest.json`), and is then assessed against it too. One exists since 11 November 2026:

```
Guide on the use of generative artificial intelligence
```

## Creating the work items

```
python scripts/gatehouse_process/ensure_register.py            preview only
python scripts/gatehouse_process/ensure_register.py --apply    asks for a typed yes
```

Needs az login on the tenant that owns the organization. The script finds existing AISystem work items by title and creates only the missing ones, so a second run changes nothing. The owner field is set to the signed in user.
