# A quote that is not word for word is said on the finding, and the pipeline deploys with its steps named by a commit (14 November 2026)

Two things were shown by one merge, pull request 319.

**Finding F32.** In the live run of card 13 on 14 November, four findings at medium confidence quoted one sentence of a file with a changed word: the file says "The officer", and the judge wrote "The privacy officer". The record named the right file for each, and nothing told the reviewer that the words are not the words of the file. Until then the hub held a quote against its sources only for a finding at high confidence. Since pull request 317 it lists, on every finding, the quoted passages that no source holds, at every confidence, and lowers nothing for it (`docs/spoke-design.md`, decision 48).

**The steps of the pipeline.** Each step that a workflow takes from others is named by a commit and no longer by a tag that its owner can move (`tests/process/test_pipeline_steps.py`).

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 17:04 to 17:10 | The change for finding F32 was merged and deployed | Pull request 317 | Workflow run 43646121612 |
| 17:29 | The steps were named by a commit, and one evaluation run was asked for | Pull request 319 | The merge |
| 17:29 to 17:35 | The deploy of that merge: the tests, the image, the hub and the Intake, each step of others at its commit | The pipeline | Workflow run 43648322067, file 3 |
| 17:35 to 17:38 | The evaluation run, after the deploy had ended | The pipeline | Workflow run 43648321986, file 1. Record `run-ce3e8a9cef1c5849` |
| 17:40 | The session read the evidence file of the run and counted the same passages with a script of its own | The session | File 2 |

## What was expected, and what came

The expectations were logged before the run (`docs/decisions.md`, the entry of pull request 319).

| | Expected | What came |
|---|---|---|
| (a) | The deploy ends green, by steps that are named by a commit | It did: two jobs, and GitHub names each of the five steps of others with its commit |
| (b) | The run ends as Evaluated, and the judge was given both files | Evaluated in about two and a half minutes, with both files |
| (c) | The batch prints the section QUOTES with one line for the run | It does |
| (d) | Between 3 and 12 quoted passages that are the words of no source, in as many findings or one fewer | 3, in 3 findings. The lowest number of the range |
| (e) | The evidence file says `notWordForWord` as a list on every finding of a requirement, and nothing of it on a scope decision | 62 findings, each with a list: 59 empty and 3 with one passage. None of the 3 scope decisions says it |

## What the three findings show

All three name the same sentence of the same file, with the same changed word that card 13 showed: the file `record-of-consultations.txt` says "The officer asked that only the digital team and the branch supervisors can read the suspension records", and the judge quoted "The privacy officer asked". The sentence before it in the file does say "The privacy officer", and the judge carried the words over.

Each of the three is at medium confidence, where the hub did not look before. No result and no confidence was changed for it. On one of the three, the requirement 6.3.11 of the directive, the changed sentence is the only quote. So the record names no source for that finding, and until this change nothing said why.

The session counted the passages of the same run with its own script, which follows the same rule: 3 passages in 3 findings, of 135 quoted passages, and the same three. In the test of both judges that script counted 8 and 7 for the two runs of this entry. Those were other runs. On this run the two counts are one count.

## What it does not show

No card. The block in the comment of a card and the line on a Finding work item are held by tests and were not seen on the board: a card is sent by a person. One run of one invented system. The count says that a quote is not the words of a source. It does not say that the finding is wrong: the three findings here retell a sentence fairly, with one word that is not there. And it finds no quote that is word for word and out of its context.

The steps of the pipeline are not raised to their newest versions, the two base images of the hub are still named by a tag, and there is no lock file for the packages (`docs/proposal-question-5-material.md`, Part 3).
