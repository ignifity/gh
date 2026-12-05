# evaluation/

What the graded runs answered, kept so that the error of the findings can be worked out again.

How often a finding is wrong is a number about two things: what the runs answered, and the answers by clause they are held against (`register/expected/by-clause`). The answers change when a person reviews them. The runs must not have to be made again for that, and they cannot always be read again. A run record may be deleted, as the records of card 12 were on 12 November 2026. A log of the pipeline is kept for a time only.

## What is here

`runs/` holds one folder for each batch, named after it. In it is one file for each run: `<entry>-<number>.json`.

A kept run is the evidence file of the run with everything taken out that a grade does not read. What stays:

* what names the run: its label in the batch, the register entry, the id of the run, the prompt, the model deployment and the snapshot of the standards;
* each scope decision: its instruments, its answer, and whether their requirements were judged;
* the id of each requirement the run judged;
* for each finding: its requirement, its result and its confidence.

No registration, no passage of one and no explanation is kept. The systems are invented all the same.

| Batch | What it is | Runs | Read from the log of |
|---|---|---|---|
| `ops-43036528656.1-1` and `ops-43036528656.1-2` | assessment-v11 on the eight cards of the board | 24 | workflow run 43036528656 |
| `ops-43044521233.1` | assessment-v11 on four entries it was not written on | 12 | workflow run 43044521233 |
| `ops-43337068527.1` | assessment-v11 on the four entries that name a sixth framework | 12 | workflow run 43339603245 |
| `ops-43359368177.1-1` | assessment-v14 on the eight entries off the board that have answers | 16 | workflow run 43367408410 |
| `ops-43500221945.1` | assessment-v15, the prompt that reads the files of a card, on one registration with two files and without | 6 | workflow run 43502029123 |
| `ops-43508741175.1` | assessment-v15 a second time, on a card whose scope is settled: five runs with two files and five without | 10 | workflow run 43510778538 |
| `ops-43639498913.1-1` | The test of both judges: assessment-v15 on the nine entries off the board that have answers, judged by the model deployment that processes in Canada, `gatehouse-judge-canada` | 18 | workflow run 43645427528 |
| `ops-43639498913.1-2` | The same test, the same inputs: the judge that serves, `gatehouse-judge`, as the control | 18 | workflow run 43645427528 |
| `ops-43908137313.1-1`, `ops-43908137313.1-2` and `ops-43908137313.1-3` | The second test of a judge that processes in Canada, 16 November: four runs of `gatehouse-judge-canada-reserved`, whose deployment was deleted for its cost, 18 of `gatehouse-judge-canada-4-1-mini`, and 18 of the judge that serves as the control | 40 | workflow run 43917009490 |
| `ops-45440504412.1-1` and `ops-45440504412.1-2` | The fresh measure of Gatehouse, 24 November: assessment-v15 with the judge that serves, two batches of the same inputs, one run of each of the 16 entries that have answers and no file. Asked for before the review of the expected findings and graded after it | 32 | workflow run 45502852602 |

A run of a card has the number of the card in its label, for example `ops-43036528656.1-2/12/1`. The file is named after the register entry all the same: the script finds the entry by the title of the registration.

## Grade them again

```
python scripts/gatehouse_process/regrade.py
python scripts/gatehouse_process/regrade.py --detail
python scripts/gatehouse_process/regrade.py --before <a commit, or a folder of files of answers>
```

The first line grades every kept run against the answers of the checkout. It prints one line for each run, the numbers of each batch with each instrument apart, the numbers of each run of the pipeline that asked for batches, and the numbers of each prompt. Where the runs of one prompt, or of one run of the pipeline, were judged by more than one model deployment, each deployment has a line of its own, named `assessment-v15, judged by gatehouse-judge-canada`: a number over the runs of two judges is the error of neither. A line says "ground truth: draft" while a file of answers it rests on is a draft. `--detail` adds the whole grade of each run, row by row, as the pipeline printed it.

`--before` is the step after a review of the answers. The script grades the runs a second time, against the answers as they were at that commit, and prints both numbers side by side. Then it names each row whose answer is not the same, with what that did to the kept findings on it: how many were wrong and are right now, and how many were right and are wrong now. A reason that changed is no change of an answer.

It needs Python and nothing else. It reads no service and writes no file.

## Keep the runs of a new batch

```
python scripts/gatehouse_process/regrade.py keep --log <the log of the read>
```

A read prints each evidence file into its log when its request says `evidenceInLog` (`docs/evaluation.md`). `keep` takes them out of the log and keeps the ones of entries that have answers. A run of an entry kept without answers is named and left out: there is nothing to grade it against. `--batch <id>` keeps the runs of that batch only.

A run is kept once. A file that is there is never written over: when the log says something else than the kept file, the script stops. When one run of a log cannot be kept, none is. A log is a file from outside, so the script reads it as data: the length each evidence file must have is held, and a file larger than any evidence file is refused.

## What holds this

`tests/process/test_regrade.py`. Its last class reads the kept runs of this folder: every file is written the way the script writes one, and the runs give the numbers `docs/test-report.md` says, for example 1,059, 525 and 432 findings graded with 86, 37 and 48 wrong, 759 and 762 with 116 and 69 for the two judges of 14 November, and 753 and 762 with 123 and 64 for the test of 16 November. When the answers change, those numbers change, and that class is red until the test report says the new ones.
