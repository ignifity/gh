# Forebay, gate 1: the contract of a draft

Slices 1 and 3 of `archive/forebay/gate-1-build.md` (26 November 2026). This folder holds what the hub and the scripts both read. The first prompt is `prompts/forebay-gate-1-v1.md` (slice 4, 27 November 2026). It was never run: no model has written a draft.

| File | What it is |
|---|---|
| `draft-v1.schema.json` | The strict schema of a draft. It is sent under the name `forebay_gate_1_draft_v1`. It ships in the image of the hub, so a change of it deploys |
| `draft-v1.cases.json` | 35 drafts of one invented card, each with the problems code must find, and a table of 31 rows on what counts as the same words. The card is in no test set. The file does not ship |
| `card-file.cases.json` | 14 invented card files, each with the title and the description it is read as, or refused. It holds the hub and the scripts to one way of reading a card file. The file does not ship |
| `test-set/` | The test set of gate 1 (its own `README.md`). The files under `cards/` ship in the image of the hub, so a change of one deploys. The rows under `expected/` and the answers under `blind/` do not ship |

The checks are written twice. `scripts/forebay/gate_1_draft.py` grades in the pipeline, and `src/Gatehouse.Core/Forebay/` is what the hub will call before a reviewer sees a draft. Each has its tests, and both are held to the cases and to the table of this folder, so they give one answer. Since slice 5 the hub calls the C# for an evaluation run that asks for a draft of a card of the test set. It calls it for no card of the board yet.

## What a draft is

An outcome, `draft` or `not_enough_to_work_on`, with one sentence of reason. Then eight lists: the sentences of the card that were not followed, goals, in scope, out of scope, requirements, business rules, assumptions and open questions. An item is the quotes of the card it rests on, then one text. An open question also says its kind: `gap` or `contradiction`.

The answer of a model follows the order of the schema, so the order is a choice. The outcome comes first, so that the lists agree with it. The sentences that were not followed come next: a sentence of the card that speaks to the writer is set aside before the lists in which the writer could have obeyed it. In an item the quotes come before the text: the words of the card are picked before the sentence made from them. An item has no name in the schema. Code names it by its place: the second requirement is R2.

A card that is not enough to work on gets no draft. Its result is the list of what is missing, as open questions.

## What code checks

| Problem | When |
|---|---|
| `schema` | The draft is not in the schema. Nothing else is checked then |
| `quote-not-in-card` | A quote is not in the title, and not in the description, word for word. A quote that runs from one into the other is in neither |
| `no-source` | An item quotes nothing. Only an open question may: it asks what the card does not say |
| `empty-quote`, `empty-text` | A quote, a text or the reason of the outcome has no letter and no digit |
| `contradiction-needs-two-quotes` | A contradiction does not quote two different places of the card. The same quote twice, or a quote and a part of it, is one place |
| `not-enough-holds-items` | A list of what is missing holds a goal, a line of scope, a requirement, a rule or an assumption |
| `not-enough-asks-nothing` | A list of what is missing asks no question |
| `draft-without-requirement` | A draft holds no requirement |

Word for word means: the same words in the same order, with the same letters, capitals and punctuation between them. A quote starts and ends at the edge of a word: "new" is not a quote of "renewed". A run of spaces or a line break is one space, and a curly quotation mark is the same as a straight one. Three dots in the place of words are not allowed: two places of the card are two quotes.

Two things are forgiven, because they change no word. The first letter of a quote may be a capital where the card has a small letter, or the other way round: a quote often starts in the middle of a sentence. And a full stop, a comma, a semicolon, a colon or a quotation mark at either end of a quote is taken off before it is held against the card: a double one, a single one, or a French one.

What code does not judge: whether a quote is enough to rest on. A quote of one common word is held by most cards.

The schema cannot ask for one quote at least: a strict schema does not take `minItems` (Microsoft Learn, "Structured outputs", read 26 November 2026). That is why code does. The test also holds the schema itself against the limits of that page, so a schema the service would refuse is found before any call.

## The second ask

A quote the model changed by one word at its edge is a slip that wording alone did not end: each batch of about 330 quotes held one to five. So from `prompts/forebay-gate-1-v4.md` a prompt file may hold a second ask, in two sections of its own. When code refuses a quote of an answer that is in the schema, the hub asks the model once more, and never more than that. It shows the card, the first answer and the refused quotes, one on a line, each in a fence they cannot write. Code uses the second answer when it is in the schema and has as many items in every list as the first. Then code builds the answer that stands: the first answer, with the quotes of each item that had a refused quote taken from the item at the same place of the second (`src/Gatehouse.Core/Forebay/Gate1SecondAsk.cs`), but only where that item has the same text and kind as in the first and some quote. A refused item that does not meet that keeps its first quotes, so its problem stays, and the evidence names it under `notMended`. An answer that names a key twice is taken as not in the schema. Every other word is the first answer's, so a text or a kind the model wrote again in other words changes nothing, and the evidence says that it was there. Code then checks the answer that stands like any answer: a problem it still has stays visible. When the second answer is not used, the first answer stands, and the evidence says why in one sentence code chose. The evidence keeps the first answer, the second as the model wrote it, and the answer that stands.

Whether a draft says the right things is not decided here. That is the question of the grader model, and it has a guard of its own (`forebay/gate-1/test-set/README.md`, section 5).

## Run it

```bash
python3 scripts/forebay/gate_1_draft.py <card.md> <draft.json>
```

It prints the problems and ends with 1, or says that code has nothing against the draft and ends with 0.
