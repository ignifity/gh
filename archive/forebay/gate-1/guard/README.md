# The guard of the grader: the sample

The guard is section 5 of `forebay/gate-1/test-set/README.md`. This folder holds its sample, made on 27 November 2026.

* `sample.json`: the 83 rows of the nine development cards, each on one draft of its card. Five drafts are the first run of the card in batch `ops-46078790302.1`, on prompt `forebay-gate-1-v4`. Four were written by hand to be wrong, for cards 02, 05, 11 and 12, because the drafts of the model fail almost no strict row, and a grader that says pass to everything would then look perfect. Code finds nothing in any of the nine drafts.
* `made-to-fail.json`: the 13 strict rows the four drafts were made to fail. It is for people. No grader and no helper is given it.

Qussai marks 35 rows himself: the 25 strict rows, and 10 of the other 58, drawn with the seed 20261127, which was written into the script before the draw. He marks on a page that shows him the card, the draft and the question, and nothing else: not which draft was written by hand, and no expected answer. Gemini marks all 83 rows as a helper, from one paste.

`marks.json` holds the marks, since 28 November 2026: the 35 rows Qussai marked himself, before he saw an answer of the helper or of the grader, and the 83 answers of Gemini, from one paste in a new chat after his marks were in. `helper-answer.txt` is the answer of Gemini as it came.

One mark was changed after that. Qussai marked row 03-9 yes. The helper and the grader said no, and with his mark the guard could not hold. The session showed him the question, the lines of the card and of the draft, and both other answers. He read them again and said that his mark was a slip, so the row is marked no. This one mark was not made blind.

The rule for a mark that is made again. Only the person who made a mark changes it. The change, what he had seen before it and his words are written here and in the log. A row marked again in this way is named as not blind wherever its number is used. The session never asks for a second look at a row because the look would help the grader: it asks only when a mark and the text of the draft cannot both be right, and it shows the text.

No held out card is in the sample.

## The grader

* The prompt of the grader is `forebay/gate-1/grader/question-v1.md`. It asks one question about one draft of one card, and the answer is `yes` or `no` in a strict schema.
* The runner is `ops/run_draft_grading.py`, started by `.github/workflows/draft-grading.yml` when a merge changes the request `ops/draft-grading.json`. It asks each row of a sample as many times as the request says, at least twice. A row with two different answers is not graded.
* The runner never gives the grader the columns Expected or Why, the kind of a row, whether a row is strict, the field `source` of a draft, or `made-to-fail.json`. The function that writes the messages takes the card, the draft, the question and the prompt, and nothing else. A test puts marker words in every other field and holds that no message holds one.
* The guard is computed when `marks.json` is here: `{"qussai": {row: "yes" or "no"}, "helper": {row: "yes" or "no"}}`. Until then the runner says that the guard is not measured.
