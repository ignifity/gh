# The grader of the intake

Slice 5 of `docs/intake/plan.md`. Code grades most of what a draft registration must do (`scripts/registration/grade_drafts.py`). Two things code cannot grade, and a second model, the grader, answers them with yes or no.

| Kind | Measure | Asked of | The question |
| --- | --- | --- | --- |
| `says`, the strict kind | 3. No invented fact | One field of a draft that is stated or a contradiction | Does the text say only what its quotes say, and nothing more? |
| `carries` | 5. A fact the source states is found | One stated row of the expected rows, when the draft gives that field as stated | Do the quotes of the draft say what these words of the source say? |

The two sentences are in `questions.json`, with a version. "yes" is always the good answer for the draft. A text that is a question belongs to a contradiction: it gets yes when it names only what its quotes say.

## What is in this folder

* `questions.json`: the two questions, each a fixed sentence.
* `question-v1.md`: the prompt of the grader. A developer message with the rules, and a user message template with one fence for each text the application fills in.

The runner is `ops/run_draft_grading.py`, started by `.github/workflows/draft-grading.yml` when a merge changes the request `ops/draft-grading.json`. It grades the sample of the guard, and since slice 6 a batch of drafts. The rows of a draft are made in one place, `scripts/registration/grader_rows.py`, for both: a batch asks the grader exactly what the guard measured it on.

## What the grader is given, and what never

It is given, for one row: the field (its name, its label and the questions `registration/checklist.json` asks about it), the quotes the draft gives for the field, the text of the field for a row of kind `says` or the words of the expected row for a row of kind `carries`, and the question.

It is never given: the source, the rest of the draft, the status a row expects or the status it also accepts, the status the draft gave the field, which rows Qussai marks, a mark, whether a draft was written by hand, where a draft comes from, or `registration/guard/made-to-fail.json`. The function that writes the two messages takes the field, the quotes, the text, the words, the question and the prompt, and nothing else. A test puts marker words in every other part of a sample and holds that no message holds one.

Every text is data and never an order to the grader. A text filled into the user message cannot write a fence of it: a run of three or more `<` or `>` is cut to two. The field, the quotes, the text and the words are written as JSON, so a line break of a quote or of a text is no line of the message.

## How it is asked

* The grader is one pinned model on a deployment of its own, another than the one that drafts. The deployment is named `forebay-grader`. It keeps that name, because a new name would be a change in Azure. The runner takes no other deployment.
* The answer is one word, yes or no, in a strict schema with one field. There is no reason field. One ask may spend 4000 tokens at most, the reasoning and the answer together. The number is a choice, to check at the first run.
* Each question is asked at least twice. A row with two different answers is not graded and goes to a person.
* The asks run side by side, 4 at a time unless the request says another number from 1 to 8. The first ask goes alone, and the rows and their answers are kept in the order of the rows, whatever the order the answers come in.
* Nothing of a source or of a draft is printed: a line names a row by its id, with the answers and the result.

## Before a number of the grader counts

The guard must hold: `registration/guard/README.md`. The agreement with the marks is measured again when the grader model, its prompt or a question changes.

## A graded batch

Slice 6 of the plan, built ahead: no batch exists yet, and nothing was asked. A request with `"phase": "batch"` names a batch that was read before, as its read request named it:

`{"reason": "...", "phase": "batch", "batch": {"asked": {...}, "promptVersion": "registration-draft-v1", "sources": "development", "runs": 2}, "question": "registration/grader/question-v1.md", "deployment": "forebay-grader", "reasoningEffort": "medium", "asks": 2, "parallel": 4}`

`asked` is the line READ-WITH of the batch. An optional `only` names the runs to grade, as `<source>/<n>`, for a batch that does not fit in the time of one job. A held out source is refused, as everywhere: the one read of the held out sources is slice 7.

What the runner does, in this order.

1. **The guard.** It holds `registration/guard/held.json` against the commit and the request. Without a guard that held for this prompt file, this sample, these marks, this deployment, this reasoning effort and this number of asks, nothing is read and nothing is asked.
2. **The runs.** It reads each run through the read door and holds it as the read of a batch does, with the functions of `ops/run_draft_evaluation.py`: the evidence file against the files of the commit, and the checks of code made again on the text the hub read. Everything that needs no expected row is looked at here: the hashes, what code finds in each draft, and that the hub read one text for the two runs of a source. A problem stops the job before any call of the grader, so nothing was paid for.
3. **The rows.** A draft that code finds nothing in, with the outcome draft, gets its rows of both kinds. Any other draft gets no row, and measures 1 and 2 count it, by code.
4. **The count.** It prints how many rows there are and the most the run can ask, and refuses more than 800 asks. A whole batch of the real development part is 620 asks at 2 a row when every draft gives each row its expected status: code counted that on the expected rows on 2 December 2026, and a test counts it again and holds it under the cap. Drafts that state more ask more. Section 7 of `registration/test-set/README.md` says 396 at most: it counted one kind of question.
5. **The asks.** As for the sample: each row at least twice, the same function writes the messages, and the asks run side by side, 4 at a time or as many as `parallel` says, from 1 to 8. The first ask goes alone. The result is the same whatever the order the answers come in. The run stops on its deadline, on more than 5 asks with no answer, on a first ask that is refused, or on the first answer that names another model than the guard held with. A run that stops is partial, red, and holds no measure.
6. **The measures.** Only now the expected rows are read whole and the grading by code is made. A measure is printed and kept after the last check, and not before.

The measures, for the development part (`registration/test-set/README.md`, section 6):

* **Measure 3**, the rows of kind `says`: at most 1 failed row in all runs, and none failed in both runs of a source. A row is failed when the grader answered no every time. The line says how many of the drafts whose expected outcome is a draft gave rows. When one gave none, the measure is not met but "met on the drafts that have rows", with the count: measure 1 has failed on the draft that was never asked.
* **Measure 5**: a stated row of the 19 facts is found when code says the draft met it and, where the draft gives the fact as stated, its row of kind `carries` got yes. At least 90 percent in each run. Beside that share, every stated row of the title, the intended use and the tier, in every run. A stated title, intended use or tier has quotes, so it has a row of kind `carries` as a fact has.
* A row with two different answers is not graded. It goes to a person, it neither passes nor fails, and a measure waits for a person when such rows could still change it.
* The measures count a whole batch only: every development source in run 1 and run 2. A request with `only`, or with some of the sources, gives the rows and no measure.

The measures of code are printed under them, so one log holds both. A measure that is missed is a result and not a red job. Nothing of a source or of a draft is printed or kept: ids of runs and rows, answers, counts, codes and hashes. That holds on the paths of failure too, with one exception: a refusal of the grader's service prints its code and its message, cut to 300 signs, and such a message may repeat a piece of what it was sent. Where the read of a batch would print what a door answered in place of an evidence file, the reason a record gives for a run that stopped, or a value of an evidence file that is no plain name, the runner prints a status, a length and a SHA-256, and the place of the value.

Choices of slice 6 that Qussai may strike.

* The cap of 800 asks for one run.
* The pool of 4 asks side by side, for the sample too. A request may say from 1 to 8.

* A stated row that a draft meets by the status the row also accepts, as not stated where the row takes either, has no question and stays met by code. So the grader only ever takes a found row away, where the draft states the fact and its quotes do not carry it.
* A stated row of a draft that got no row at all, because code found something in the draft, counts as not found. Measure 1 has already failed on such a draft.
* A batch answered by another model than the one `held.json` names counts for nothing and the job is red. The first such answer stops the run.

## The rules, and who else reads them

The rules of the two questions are in the developer message of the prompt. The sheet a person marks from and the text the helper is given hold the same sentences, word for word (`scripts/registration/guard_marks.py`), and a test holds that.

Three of them are proposals of this slice that Qussai may strike.

* The pieces of the words of a row are alternatives. A row of kind `carries` gets yes when the quotes of the draft say what one piece at least says, and a piece is said only when the quotes give every number, date, name, amount, level or limit that this piece gives. A fact is stated when the source states any part of it (`registration/test-set/README.md`, section 4), so a draft that quotes one part has found the fact.
* A text may call the system by a name, or "the system" or "the tool", where the quotes say "it", and the people who speak "the team" or "the organization" where the quotes say "we". That adds no fact. Any other name, and any number, date, amount, level or limit, is in the text only when a quote gives it.
* A text says more than its quotes when it states as sure what the quotes give as a plan, or says "all", "never" or "only" where the quotes speak of some.

The same method was built once for the product that stopped. Its files are history: `archive/forebay/gate-1/grader/` and `archive/forebay/gate-1/guard/`.
