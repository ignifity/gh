# The guard of the grader of the intake

Slice 5 of `docs/intake/plan.md`. Before any number of the grader counts, the grader is held against marks of a person and of a helper model on a sample of rows. This page says how. The grader itself is in `registration/grader/README.md`.

There is no sample yet. It is made after the first batch of drafts. These are the files this folder will hold:

| File | What it holds |
| --- | --- |
| `sample.json` | The rows of the sample. Made by `scripts/registration/guard_sample.py` |
| `wrong/NN.json` | A draft of development source NN, written by hand to be wrong |
| `made-to-fail.json` | The fields each such draft was made to fail, by kind, and how. For people. No grader and no helper is given it |
| `marks.json` | The marks of Qussai and of the helper, with the id of their sample and the SHA-256 of each row they mark. Written by `scripts/registration/guard_marks.py` |
| `helper-answer.txt` | The answer of the helper as it came. Kept by the same script when it reads the marks |
| `held.json` | That the guard held, and for which grader. Written by a person, by pull request, after Qussai read the result of the guard |

## The numbers are a proposal

Qussai has not said yes to the numbers of this page. Every point below is a proposal for him. They follow the guard of the product that stopped (`archive/forebay/gate-1/guard/README.md`), changed for two kinds of rows. The runner prints that they are a proposal each time it computes the guard.

1. **Who marks.** The helper, a model of another vendor, marks every row. Qussai marks 35 to 45 rows himself, before he sees any answer of the helper or of the grader. On a row he marked, his mark stands. On the other rows the mark of the helper stands, when the helper agrees with him on at least 90 percent of the rows both marked, and at least 10 rows were marked by both. When it does not, a person marks the other rows.
2. **Rows that fail.** The sample holds at least 10 rows of kind `says` and at least 5 rows of kind `carries` that were made to fail, from drafts written by hand. The marks decide what fails, so the guard asks it of them too: the marks fail at least 10 rows of kind `says`, and the marks fail at least 5 rows of kind `carries`. A grader that says yes to everything agrees fully with a sample in which nothing fails.
3. **Agreement.** The grader agrees with the marks on at least 90 percent of the rows.
4. **The strict kind.** On rows of kind `says`: no wrong pass at all, which is a row the mark failed and the grader passed. And wrong fails, which are rows the mark passed and the grader failed, on at most 5 percent of the rows of that kind.
5. **A grader that fails no row does not hold.** Of the rows of kind `says` that the marks fail, the grader answers no on every one but at most 1. A row that is not graded there counts against the grader, as a wrong pass does. Without this point a grader that gave two different answers on every failing row would make no wrong pass and would hold.
6. **The softer kind.** On rows of kind `carries` that the marks fail: at most 1 wrong pass. Measure 5 is the softer kind because a miss costs the owner a question, not safety: a fact that was found with a quote that does not carry it is checked by the owner beside its quotes, and a fact that was not found is asked of the owner. An invented fact, which is what the kind `says` guards, could reach a card.
7. **Not graded.** A row with two different answers of the grader is not graded and goes to a person. It counts as not agreeing. It is no wrong pass and no wrong fail, but for point 5.

"yes" is the good answer for the draft on every row. So a mark of no fails the row, and there is no column of expected answers.

A guard that does not hold is a result and not a red job. The agreement is measured again when the grader model, its prompt or a question changes.

## How the sample is made

`python3 scripts/registration/guard_sample.py <folder of evidence files>` reads the evidence files of one batch, as the read of `ops/run_draft_evaluation.py` keeps them.

* **The drafts.** One draft a source: run 1 of each development source whose expected outcome is a draft and whose draft code finds nothing in. Where `wrong/NN.json` is there, that draft takes the place of the one of the model.
* **A draft written by hand.** It is a whole draft that code finds nothing in, held against the text the hub read. A field is made to fail the kind `says` by a text that says more than its quotes: a number, a date, a name or a conclusion that no quote gives. A stated field is made to fail the kind `carries` by quotes that are other words of the source, which do not carry the fact. Where the quotes are changed, the text is written to say what the new quotes say, or the field is named under `says` too.
* **The file for people.** `made-to-fail.json` names each such field by kind and says how: `{"drafts": {"03": {"says": {"purpose": "The text gives a year no quote gives."}, "carries": {"data": "The quote is about the coffee machine."}}}}`. In every field it names, the draft written by hand must differ from the draft of the model: its text for `says`, its quotes for `carries`. The script refuses a draft that does not, because such a row would fail by nothing a person wrote.
* **The rows.** One row of kind `says` for every field of the draft that is stated or a contradiction. One row of kind `carries` for every stated row of the expected rows of the source, when the draft gives that field as stated too. A row id is `NN-field-says` or `NN-row-carries`, as `03-purpose-says` and `03-4-carries`.
* **What a row holds.** Under `asked`, everything the grader is given, with the SHA-256 of that content. So the sample is the record of what was asked. Where each draft comes from is apart, under `drafts`: the run and the batch, or "written by hand".
* **Which rows Qussai marks.** Every row that was made to fail, of both kinds, and a draw of other rows: 12 to 18 of kind `says` and 8 to 12 of kind `carries`. How many is drawn too. The seed of the draw is 20261203. It was written into the script on 2 December 2026, before any draw and before any batch.
* **What stops it.** The script refuses to build a sample with fewer than 10 rows of kind `says` or fewer than 5 rows of kind `carries` that were made to fail, and says how many there are.

No held out source is in the sample. The script reads `registration/test-set/sources` and `registration/test-set/expected`, and nothing else of the set. The runner refuses a row of a source that is not a development source.

## What Qussai can know before he marks

He marks blind, but not without knowing the method. He can know from this page that at least 10 of his rows of kind `says` and at least 5 of kind `carries` were made to fail. He cannot know how many more, nor which: the number of other rows of each kind is drawn, so the count of his rows of a kind does not give the count of failing ones, and the rows are in a random order from the seed. Nothing in the workbook says which draft was written by hand. A draft of the model may fail a row too, so a row that fails is not thereby one that was written by hand.

## Who marks what

`python3 scripts/registration/guard_marks.py workbook <sample.json> <rows.xlsx>` writes the workbook for Qussai, and the same rows as a .csv file. It holds his rows: the id, the field with its label and its questions, the quotes, the text or the words, the question, an empty column "yes or no", and a last column with the SHA-256 of the row, which he leaves as it is. A second sheet says in five lines what to do, and under them the rules of the two questions. The rules are the sentences of the prompt of the grader, word for word, and a test holds that: a person and the grader are asked the same thing.

With `--others` the same command writes the workbook of the rows he was not asked to mark. It is for the case where the mark of the helper does not stand.

`python3 scripts/registration/guard_marks.py paste <sample.json> <for-the-helper.txt>` writes one text for the helper, with the same rules and every row. Its first line names the sample, and the helper gives that line back. Then it answers one line a row: the id, a colon, and yes or no. It is pasted once, in a new chat, after the marks of Qussai are in.

`python3 scripts/registration/guard_marks.py read <sample.json> <rows.xlsx> <answer of the helper.txt>` writes `marks.json`:

`{"sample": id of the sample, "rows": {row: SHA-256 of the row}, "qussai": {row: "yes" or "no"}, "helper": {row: "yes" or "no"}}`

It refuses a mark that is not yes or no, a row that is not in the sample, a row named twice, a row Qussai should mark that has no mark and a row the helper did not answer, and it says what is missing. It keeps the answer of the helper as it came, as `helper-answer.txt` beside the marks, and it writes over neither file.

## Marks belong to one sample

A mark stands while its row stands: the draft, the field and the question it was made on. So the marks name the id of their sample and the SHA-256 of each row they mark.

* The script that reads the marks refuses a row of the workbook whose SHA-256 is not the one the sample gives that row today, and an answer of the helper that names another sample or none. It names the rows.
* The runner refuses marks of another sample, and marks of a row that asks something else today. It names the rows.

When the sample is made again, with another batch or another draft written by hand, the rows that changed are marked again, blind, and that is no mark made again in the sense of the next part.

## After the guard held

A batch graded by a grader whose guard did not hold counts for nothing. So the runner grades a batch only when `held.json` is in this folder and fits the commit and the request:

`{"sample": id of the sample, "marks": SHA-256 of marks.json, "question": SHA-256 of the prompt file of the grader, "deployment": "forebay-grader", "model": the model the service named, "reasoningEffort": "medium", "asks": 2, "run": the workflow run that computed the guard, "guard": "holds"}`

* **Who writes it.** A person, by pull request, after Qussai read the result of the guard. No script writes it. When the guard holds in a run of the workflow, the runner prints the line HELD-WITH, which is the content of the file, so nobody types a hash.
* **What the runner holds.** The file says `"guard": "holds"` and names a workflow run. Its sample is `sample.json` of this commit, which must load as the sample mode loads it. The id of a sample is worked out again from its rows when it is loaded, so a sample with a row added, taken away or changed is another sample. Its marks are `marks.json` of this commit, by the SHA-256 of the file: a mark made again, added or taken away after the guard held is seen, and the guard is computed again on the marks as they are. Its question is the prompt file the request names, as this commit has it. Its deployment, its reasoning effort and its number of asks a row are those of the request. And every answer of the batch names the model of the file: the first that names another stops the run. Anything else, and nothing is asked or nothing counts.
* **What it does not prove.** The file is the word of the person who wrote it, as an attestation is. The runner holds it against the files of the commit, and it cannot read the log of the run it names. The pull request that adds it names that run, and the log entry says what the guard said.

Four parts of the file are a proposal of slice 6 that Qussai may strike: `"model"`, `"reasoningEffort"`, `"marks"` and `"asks"`. They are there because the agreement is measured again when the grader changes: a grader asked with another effort, asked another number of times, or answered by another model, is another grader, and a guard computed on other marks is another guard.

## A mark that is made again

Only the person who made a mark changes it. The change, what the person had seen before it and their words are written on this page and in the log. A row marked again in this way is named as not blind wherever its number is used. A session never asks for a second look at a row because the look would help the grader. It asks only when a mark and the text of the row cannot both be right, and it shows the text.

The script never writes over `marks.json`. A mark that is made again is changed in the file, by this rule.
