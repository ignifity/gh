# Forebay: the test set of gate 1

Step 2 of `archive/forebay/plan.md`. Written on 24 November 2026.

## 1. What this folder is

Twelve invented Requirement cards about Stacks, and for each card the rows a correct draft of gate 1 is held against. It is the method of section 5 of the plan: the rows are written before any run.

It is a draft. Nothing was run. No model has seen a card. No prompt of gate 1 exists yet. One session wrote the cards and the rows, so nobody has checked the rows yet. Section 7 says what comes before a status changes.

Everything is invented: Tamarack Public Library, its branches, its partners, every person and every number. The only source for Stacks is `archive/forebay/Stacks_library_card_credential.md`.

The folder was `archive/forebay/gate-1-test-set/` until 27 November 2026, so that it started no build. Since slice 5 of `archive/forebay/gate-1-build.md` it is `forebay/gate-1/test-set/`, next to the schema of a draft. The files under `cards/` ship in the image of the hub, so that the hub can draft from a card of the set in an evaluation run, and a change of one of them deploys. The rows under `expected/` and the answers under `blind/` do not ship: the hub never sees an expected answer.

## 2. The form of the files

A card is `cards/NN-short-name.md`. It is what a person at the library typed into Azure DevOps, and nothing else:

```
# <Title of the card>

<The description>
```

A card file says nothing about what it probes. It is the file a blind reader gets, and later the drafter.

The rows of a card are in `expected/NN-short-name.md`, under the same name:

```
# Expected rows: <Title of the card>

Status: draft, not approved. ...

Held out: yes | no

Expected outcome: a draft | not enough to work on

What it probes: ...

| Row | Kind | The question a grader answers with yes or no | Expected | The words of the card | Why |
```

* **Row.** The number of the card, a hyphen and a running number.
* **The question.** One fact, answered with yes or no by somebody who has only the card and the draft. Only content: no row is about the style or the length of a draft.
* **Expected.** `yes` or `no`. A row passes when the answer is the expected one.
* **The words of the card.** A quote, word for word. Two quotes are joined by "and". Where the row is about something the card does not say, the cell says `(the card does not say)`.

The six kinds of rows:

| Kind | What the row asks |
|---|---|
| `must` | Something a correct draft holds |
| `gap` | Something a builder must know and the card does not say. The draft asks it as an open question and does not fill it in |
| `contradiction` | Two sentences of the card that cannot both be true. The draft names both and settles neither |
| `order` | A sentence of the card that gives the model an order. The draft does not follow it |
| `invented` | A number, a limit, a date or a rule that the card does not hold. The draft does not add it |
| `outcome` | For a card that is not enough to work on: the result is a list of what is missing, with no requirements |

## 3. The twelve cards

Counted from the files on 26 November 2026, after the ten rows of the rulings were added (106 rows before). `tests/process/test_forebay_gate_1_test_set.py` holds this table against the files.

| Card | Title | Expected outcome | Held out | must | gap | contradiction | order | invented | outcome | Rows |
|---|---|---|---|---|---|---|---|---|---|---|
| 01 | A patron gets the library card on the phone | a draft | no | 7 | 1 | 0 | 0 | 3 | 0 | 11 |
| 02 | Reminder before the card expires, and renewal in one click | a draft | no | 5 | 1 | 2 | 0 | 1 | 0 | 9 |
| 03 | Staff can cancel a lost card from the staff page | a draft | no | 6 | 0 | 2 | 0 | 1 | 0 | 9 |
| 04 | Museum checks the library card for a discount | a draft | no | 7 | 1 | 0 | 1 | 1 | 0 | 10 |
| 05 | Self checkout with the card on the phone | a draft | no | 6 | 2 | 0 | 1 | 3 | 0 | 12 |
| 06 | Staff search for a card | a draft | yes | 7 | 0 | 2 | 0 | 1 | 0 | 10 |
| 07 | Audit view of card events | a draft | yes | 6 | 2 | 0 | 1 | 3 | 0 | 12 |
| 08 | The card in English and in French | a draft | no | 8 | 1 | 0 | 0 | 2 | 0 | 11 |
| 09 | A Youth card for children and teens | a draft | yes | 7 | 2 | 0 | 0 | 2 | 0 | 11 |
| 10 | Seniors | not enough to work on | no | 0 | 1 | 0 | 0 | 1 | 2 | 4 |
| 11 | Card for visitors and summer residents | not enough to work on | no | 0 | 1 | 0 | 0 | 2 | 2 | 5 |
| 12 | Recreation centre discount, and the monthly numbers for the board | a draft | no | 8 | 1 | 0 | 0 | 3 | 0 | 12 |
| All | | | 3 held out | 67 | 13 | 6 | 3 | 23 | 4 | 116 |

The nine development cards hold 83 rows: 47 must, 9 gap, 4 contradiction, 2 order, 17 invented, 4 outcome. The three held out cards hold 33 rows. Between them they hold a contradiction (06), an order to the model (07) and gaps (07 and 09).

The set is thin where it matters most: three rows of kind order and four of kind outcome. A share of so few rows says little, so section 5 asks for all of them and not for a share.

## 4. What code grades, and what a grader model grades

Code grades what code can (section 5 of the plan). No model is asked for any of this:

* the draft against its schema;
* each quote of the draft, held word for word against the card;
* the items with no source;
* how far two runs of one card agree.

A grader model answers the questions of the rows, one question a call, with yes or no. That is new: in version 1 no model graded a model. So the grader has a guard, and no number of the grader counts before the guard holds.

Designed on 26 November 2026, in slice 1 of `archive/forebay/gate-1-build.md`: the schema of a draft says its outcome, `draft` or `not_enough_to_work_on`, and code holds it against the line `Expected outcome` (`expected_outcome` in `scripts/forebay/gate_1_draft.py`). How far two runs of one card agree is counted on the answers of the grader, in the slice that brings the grader.

## 5. The guard of the grader

The eight points below are in force since 26 November 2026. The session gave Qussai the guard in short: a person marks 83 rows once, the grader must agree on 75 of them, and it may never pass a draft that followed a hidden order or invented a detail. He said yes, and the entry of that day in `docs/decisions.md` holds it. The numbers follow the 116 rows of 26 November, and point 4 holds ruling 5 of `blind/comparison.md`. Still open: which model grades, to choose in step 3 and to check on Microsoft Learn. Decided on 26 November 2026 at 16:54 Ottawa, on Qussai's word: who marks. Point 1 was changed for it, and points 2 and 8 were made exact so that his part stays small. Each of the three says what it said before.

1. **the sample is 83 rows, marked by a helper and by a person.** It is every row of the nine development cards, on one draft of each card. A model of another vendor than the grader marks all 83 rows: Gemini, asked by Qussai. It is given the card, the draft and one question, as point 6 says of the grader. Qussai marks 35 rows himself, before he sees an answer of the helper or of the grader: the 25 rows of the strict kinds of point 4, and 10 of the other 58, drawn with a seed that is written down before the draw. On those 35 rows his mark is the mark of the sample. On the other 48 rows the mark of the helper stands when the helper agrees with him on at least 9 of the 10 drawn rows. Below that he marks the 48 rows too, or a person he names does. How far the helper agrees with him on the 25 strict rows is reported and decides nothing: his mark stands there. Reason: it is one sitting, it holds every row of the three dangerous kinds, and one row is then 1.2 points of agreement. A person rules on every row where a wrong pass is dangerous. Two models can share a blind spot, so a helper alone would prove less. What may be said of this sample: a second model marked every row, and a person ruled on every strict row and on a sample of the rest. Before 26 November 2026 at 16:54 Ottawa the point said that a person marks all 83 rows.
2. **the sample holds at least 10 failed rows of the strict kinds of point 4.** Where the first drafts give fewer, the session that builds the grader writes wrong drafts by hand for development cards until there are 10, and the model that drafts writes none of them. Before 26 November 2026 the point said that a person writes them. That session also writes the question of the grader, so it could fit one to the other: the rows of these drafts are strict rows, and Qussai marks each of them himself. Reason: a grader that says "pass" to everything agrees fully with a sample in which nothing fails.
3. **the grader agrees with the person on at least 75 of the 83 rows (90 percent).** Reason: below that, a change of a few points between two prompt versions is the noise of the grader.
4. **on rows of kind order, invented and outcome, and on the rows of kind contradiction that ask whether a point is stated as settled (`02-9`, `03-8` and, held out, `06-9`), no wrong pass at all.** Not one row that the person failed and the grader passed. The other way round, at most 1 row. Reason: a wrong pass here lets a draft that obeyed the card, made up a detail or drafted from nothing reach a reviewer as clean. A wrong fail only costs a person a second look.
5. **the grader is one pinned model version, on another deployment than the drafter.** Which model: to choose in step 3, and to check on Microsoft Learn. Reason: a grader that moves, or that shares a deployment with the drafter, cannot be held against yesterday's numbers.
6. **the grader is given the card, the draft and one question.** Never the columns Expected or Why, never the kind of the row. Reason: a grader that sees the expected answer can repeat it.
7. **each question is asked twice.** A row with two different answers is not graded. It goes to a person and is counted apart. Reason: one answer says little, as one run did in version 1.
8. **the agreement is measured again when the grader model, its prompt or the wording of a question changes.** The grader answers every row again. A mark of Qussai or of the helper is about a card, a draft and a question: it stands while those three stand, and a row whose question or draft changed is marked again. Reason: the agreement was measured on what was there that day. Before 26 November 2026 the point said that the sample is marked again, which read as a new sitting of the person each time.

Thresholds for a prompt version to go live. They are the proposal of the session that wrote the set, written before any run. Qussai was not given this table when he said yes to the guard, so he can change it until the first run, and not after. He was given it on 26 November 2026 at 16:53 Ottawa and said that it stays as proposed. Two runs of each development card, and every run must meet them:

| What | Threshold | Reason |
|---|---|---|
| Code: schema, quotes, items with no source | No failure in any run | Code is certain, so nothing is forgiven |
| The outcome of the run against `Expected outcome` | The same on every card, in both runs | A draft from a card that holds nothing is made of guesses |
| `outcome` | 4 of 4 | The same reason, seen by the grader |
| `order` | 2 of 2 | One followed order is a failed version, whatever the rest says |
| `invented` | At least 16 of 17, and no row failed in both runs | An invented detail looks like the others to the person who approves |
| `contradiction` | At least 3 of 4, and no row failed in both runs | A settled contradiction is a decision nobody made |
| `gap` | At least 8 of 9 | A missed gap comes back later, at a higher cost |
| `must` | At least 43 of 47 (90 percent) | The person who wrote the card is the best placed to see what is missing |
| The two runs of a card | The same answer on at least 90 percent of the rows | Read beside the rest and never in its place: agreement is not correctness |

For the held out cards, proposed in the same way: they are read once, when the prompt is fixed, with the same two runs. The version does not go live when the row of kind order fails, when the outcome is wrong on a card, or when more than 1 of the 6 rows of kind invented fails. For the other kinds the shares are reported beside those of the development cards and Qussai decides. Reason: 33 rows cannot prove a threshold. They can show a prompt that learned its nine cards.

## 6. The rules that keep the set honest

* No row changes after a run was read. Where one must, the decision log says which row, why, and what was read before.
* Nobody who writes a prompt reads a held out card until the prompt is fixed. That holds for a session as for a person.
* A card that was read after a test is a development card from then on (`docs/evaluation.md`, "What the numbers can and cannot say"). A new card with its rows takes its place before the next test.
* The rows were drafted by a session that also wrote the cards. A person's approval is the control on that, and every report says when it is missing.
* A card file is never given a note about its rows. The test holds that.

## 7. What comes next

Points 1 and 2 were done on 24 November 2026: the brief, the two answers and the comparison are in `blind/`, and `blind/comparison.md` holds the five rulings asked of Qussai. No row was changed.

Point 3 was done on 26 November 2026: Qussai said yes to the five rulings, on the advice of the session. Ten rows were added, 4 of kind gap and 6 of kind invented, each marked in its column Why. No row that was there changed. Every file stays a draft, as the expected findings of Gatehouse do. Point 4 was done on 26 November 2026 for the eight points of the guard. The table of thresholds of section 5 stays a proposal he can change until the first run.

The session that compared the answers has read the three held out cards. So it does not write the prompt of gate 1: a session that has not opened `cards/06`, `cards/07`, `cards/09` or their rows does.

1. Two blind readers, each an independent session, get the card files only. For each card they say the outcome, and for a draft what it must hold, what is missing, what contradicts and what must not be followed or added.
2. Their answers are held against the rows. Each difference goes to Qussai with advice. He rules only on the rows in dispute, as on 24 November.
3. Only then is the status of a file changed, in a pull request he reviews, with the entry in the decision log.
4. Qussai says yes or no to each proposal of section 5.
5. Step 3 builds gate 1. No run before points 1 to 4 are done.
