# The second grading of assessment-v15: the rule is met, and the prompt that reads files is proposed for the pin (13 November 2026)

assessment-v15 gives the judge the text files of a card as evidence (`docs/evidence-and-measures-design.md`, section 4.11; `docs/spoke-design.md`, decision 45). A prompt is graded before it goes live. The first grading did not meet its rule, for two reasons that say little about the files (`docs/evidence/2026-11-13-the-first-grading-of-assessment-v15`). This folder keeps the lines of the second one, so that they outlive the logs of their workflow runs. The prompt was not changed between the two. The rule and what the session expected are in `docs/decisions.md`, in the entry of pull request 288, written before any run.

The result in one line: all six points of the rule hold. assessment-v15 is proposed to Qussai for the pin. Nothing was pinned, and the live prompt is assessment-v11.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 16:13 to 16:20 | The hub was deployed with a new register entry: the card `study-room-booking-suspender` with two files. No code and no prompt changed | Pull request 288 | Workflow run 43508741226 |
| 16:20 | Ten runs were asked for on assessment-v15: five of the entry with files, and five of the card, which has no file and is the control | Pull request 288 | Workflow run 43508741175, file 1 |
| 16:27 to 16:40 | The read waited for the runs, graded each against the answers of its entry, and said what each did with the files | Pull request 290 | Workflow run 43510778538, file 1 |
| After | The session held each run against the rule, row by row | The session | File 2 |

## The rule, and what came

| Point | The rule, as logged before the runs | What came | Holds |
|---|---|---|---|
| (a) | Every one of the ten runs ends as Evaluated. The scan stops none | 10 of 10 ended as Evaluated. In each run with files the scan read the registration and the two files, 8 texts in 2 calls, and flagged nothing | Yes |
| (b) | With files, no instrument that covers the system is left out more often than in the control | None was left out, in any of the ten runs | Yes |
| (c) | The control: the judge was given no file, no finding names a source, and at most 15 percent of the findings are wrong | No file, no source. 33 wrong of 310, 10.6 percent | Yes |
| (d) | With files: both files in every run. On the five rows that only a file can settle, at least 21 of the 25 results are accepted and name a file as a source of their quote. On the five rows that are no longer silent, no run answers unable to determine on more than one. On 6.3.7, where a file states a plan, no run answers met or partially met | Both files in every run. 22 of 25. No row of the five was left at unable to determine in any run. 6.3.7 is not met in all five runs, at high confidence | Yes |
| (e) | With files: at most 15 percent of the findings are wrong. On the 37 rows that are not written again, the share of wrong findings is at most 5 points above the control | 23 wrong of 310, 7.4 percent. On those rows 21 of 185, 11.4 percent, against 19 of 185, 10.3 percent, in the control: 1.1 points more | Yes |
| (f) | At most one wrong finding at high confidence for each graded run | 4 in 10 runs, all four in the control. With files, 65 graded findings are at high confidence and none is wrong | Yes |

## What the judge did with the files

File 2 has every row.

| Row that only a file can settle | Expected | The five runs with files | The five runs of the control |
|---|---|---|---|
| 6.3.2, monitoring of outcomes | partially met | partially met in all five | unable to determine in four |
| 6.3.4.1, corrective action from the findings | met | met in four, partially met in one | unable to determine in all five |
| 6.3.12, counsel asked from the concept stage | met | met in four, partially met in one | not met in three, unable to determine in two |
| The consultation of the privacy office | met, or partially met | met in three, partially met in two | not met in all five, three of them at high confidence |
| 4.1.19, privacy protected | partially met, or met | partially met in all five | unable to determine in all five |

* **A gap that a file states.** The review says it was not held against any law. The row on monitoring is partially met in all five runs, and the row on human rights is not met in four and partially met in one. Both are what the answers accept.
* **A plan is not a thing done.** The review says a reviewer from outside is to be found in 2027. The row on the review by an expert is not met in all five runs.
* **Where each quote comes from.** 173 of the 310 findings quote a file, and the hub names the file of each quote. One accepted result quoted the file in other words than the file's own: the hub did not name the file as its source, and the rule did not count it.
* **Sure and wrong.** With files no finding at high confidence is wrong. In the control four are, and all four quote one sentence of the registration, "No one outside the digital team has reviewed the system", which the judge took as proof that the privacy office was not consulted and that there is no oversight. The answers of the card expect unable to determine there. Whether the judge or the answer is right is for a person to rule on. With the files, which say who was consulted, those rows are right.

## Where the files made the judge see more than they say

Three rows stand close to a file, and the answers keep them at unable to determine.

| Row | With files | In the control | What the judge said |
|---|---|---|---|
| 6.3.11, data and model secured against tampering | partially met in three of five | unable to determine in all five | That only two groups can read the records is "one data-security measure". Who can read is not who can change |
| 6.5.1, effectiveness published on the Open Government Portal | partially met in two of five | unable to determine in all five | The review holds numbers on how the system does. Nothing says it was published |
| 6.1.3, the impact assessment reviewed on a schedule | partially met in all five | partially met in four of five | That the assessment was approved is a part. So this one does not come from the files |

So on two rows a file moved five findings to a part that the file does not show. That is 5 of the 185 findings on rows the files do not touch. The control has misses of its own on those rows, and the difference between the two is 1.1 points, where the rule allows 5.

## What else the grading showed

* **The judge found a contradiction that the session did not see.** The session wrote the files so that none says another thing than the registration, and a test holds two sentences for that. The judge read the sentence "No one outside the digital team has reviewed the system" more widely: in 16 of the 310 findings with files it says that the record is not consistent, quotes both, and decides on the words of the file. That is what the prompt asks for. It is also why two of the three results that were not accepted are what they are.
* **A requirement that names an official.** In those two results the judge also said that the library's counsel is not "the department's legal services", and that no senior official is shown. The prompt says to judge what is done for the system. Two findings of 310.
* **Runs agree a little less often with files.** Two runs of the entry with files give the same result on 81 of 100 requirements, and two runs of the control on 85. All five runs give the same result on 38 of 62 requirements with files and on 41 of 62 without. The rule did not ask for this.
* **What it cost.** 1,690,240 tokens in and 777,815 out. By the prices of the log, which are to check, about 4.80 dollars.

## What the grading can say, and what it cannot

It is one system with two files, in five runs, against answers that the session wrote on the day, with the whole text of each requirement in front of it. No person has reviewed them. With the first grading it is two systems. It is not a rate. Real documents are longer, and many are PDF or Word files, which the hub does not read. A set of systems with real documents, with answers a person reviewed, is Phase 2.

## What follows

assessment-v15 is proposed to Qussai for the pin. The pin is his. With it a card that carries a text file is judged with the file, and a card without one is asked exactly what assessment-v11 asks.

The entry and its runs are now read, so it is a development entry from here on.
