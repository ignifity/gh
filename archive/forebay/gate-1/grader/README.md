# The grader of gate 1

The grader answers one question of a row of the test set about one draft of one card, with yes or no. Its prompt is `question-vN.md` in this folder. Its runner is `ops/run_draft_grading.py`, started by `.github/workflows/draft-grading.yml` when a merge changes `ops/draft-grading.json`. The grader is given the card, the draft and the question, and nothing else.

A request names one of two things.

* `sample`: the sample of the guard (`forebay/gate-1/guard/`). The runner measures how far the grader agrees with the marks of people. No number of the grader counts before the guard holds.
* `batch`: a batch of drafts the hub wrote, named as the read request of the batch names it (`ops/draft-evaluation.json`, its part `asked`). This is a graded batch (slice 8 of `archive/forebay/gate-1-build.md`).

What a graded batch is. The runner reads each run through the read door and holds its evidence file against the files of this commit. A run whose draft is not in the schema is not graded and is listed. Every row of the card of each other run is asked of the grader twice. Before any paid call the runner counts the kinds of the rows, to refuse a file that is not what the thresholds were written for. The expected answers are read only after every call. A row passes when the answer of the grader is the expected one and fails when it is the other. A row with two different answers goes to a person: it is no pass and no fail. Then the runner prints a table by kind and by run against the thresholds of section 5 of `forebay/gate-1/test-set/README.md`, and one last line: the batch meets the thresholds, does not meet them, or is not shown because a person must rule on some rows.

A batch that does not fit in the time of one job is graded in two requests: the part `only` names the runs of each. Each of the two results is partial, and a person reads them side by side.

## The one read of the held out cards

The held out cards are read once, for one prompt version, when the prompt is fixed. `forebay/gate-1/held-out-reads.json` records each read: a version, its date and why. A request for the held out cards says `"cards": "held out"` and `"heldOut": "once"`, and names no card: the runner finds the cards whose expected rows say `Held out: yes`. It is taken only for the version of the last entry of the record, when the record names it once. The record makes each step a pull request that names it: the ask while the entry names no batch and no other entry names one, the read when a pull request wrote the batch into the entry and no prompt of the grader, the grading when a pull request wrote both. The first grading run of a version is the one that counts, and the log names it: the main session writes its workflow run into the entry as `graded`, and the runner prints that id on its first line. After the log names it, a second grading is refused.

Nobody who wrote a prompt may see the text of a held out card, also now. So on this path the ask, the read and the grading print numbers, row ids, codes of problems with their place, hashes, tokens and outcomes, and name a card by the two digits its file name starts with (a run is `06/1`). They never print a word of a card, a draft or a question, and they write no evidence file and no result file. The block of the grading holds row ids, answers and pass or fail only.

The verdict follows the sentence of the README of the test set on the held out cards: the version does not go live when the row of kind order fails, when the outcome is wrong on a card, or when more than 1 of the 6 rows of kind invented fails in a run. The other kinds are shares, printed beside the shares of the development cards when the request gives them in `developmentShares`, and Qussai decides.
