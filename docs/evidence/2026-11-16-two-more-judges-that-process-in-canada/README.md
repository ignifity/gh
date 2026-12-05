# Two more judges that process in Canada (16 November 2026)

The judge the hub serves with may process a prompt in any Azure region, and the rules of the organization accept that with a reason. On 14 November a first judge that processes in Canada was graded, gpt-4o, and it failed its rule (`docs/evidence/2026-11-14-the-judge-that-processes-in-canada`). That page ends with what it did not show: another model. This folder keeps the day two more were tried: gpt-4.1-mini, paid by the token, and gpt-5.1 on reserved capacity, paid by the hour.

The rule is the one of 14 November (`docs/decisions.md`, the entry of pull request 313): seven points, and all must hold before the session proposes that a judge in Canada may serve. What the session expected of each judge was logged before any run (the entry of pull request 337).

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 10:36 | The quota of reserved units was read: 50 in Canada East and 50 in Canada Central, none used | Qussai, in the portal | File 1 |
| About 11:00 and 11:03 | Azure refused the deployment of gpt-5.2 on reserved capacity in both regions: no capacity | Qussai, in Cloud Shell | File 1 |
| 11:13 | The model capacities API named what Azure had free in both regions | Qussai, with a block of the session that changes nothing | File 1 |
| About 11:19 | Two deployments were made in the account in Canada East: gpt-4.1-mini by the token, and gpt-5.1 on reserved capacity. Each was named to the hub as a judge, and the hub was restarted | Qussai, in Cloud Shell | File 1, and his paste in the session of what the store answered |
| 11:22 to 11:29 | One first run of each judge | Pull request 337 | Workflow run 43906767819, file 2 |
| 11:30 | The 54 runs were asked for: nine systems, two runs each, of both judges and of the judge that serves | Pull request 338 | Workflow run 43908137313, file 3 |
| 11:35 | The deployment of gpt-5.1 was deleted, after the first run had shown what the test would cost | Qussai, in Cloud Shell | File 1 |
| 11:42 to 12:08 | Two looks at the runs while they went | Pull requests 340 and 342 | Workflow runs 43910358912 and 43913656478, file 4 |
| 12:18 to 12:53 | The read waited for the runs, graded each by clause and printed its evidence file | Pull request 343 | Workflow run 43917009490, file 5 |
| 12:55 | The session held the judges against the seven points of the rule | The session, with a script that grades with the grader of the repository | File 6. The 40 runs that ended are kept in `evaluation/runs`, so that `scripts/gatehouse_process/regrade.py` gives the same numbers again |

## Why these two models

The plan of 15 November was one model: gpt-5.2 on reserved capacity (step 22 of `infra/deploy.md`). The subscription had the quota for it. Azure had no capacity: a quota is what a subscription may ask for, and it is no promise that the region has it (Microsoft Learn, read 16 November 2026). The model capacities API said what the subscription could deploy at that moment. In Canada East: gpt-5.1 on reserved capacity, and gpt-4.1-mini by the token. So the owner made those two, and the test asked for both.

## The first runs: what was expected, and what came

One run of the entry meeting-notes-helper of each judge. They are not part of the test.

| Expected | What came |
|---|---|
| Each run ends as Evaluated | Both did |
| The batch of gpt-5.1 says that the deployment `gatehouse-judge-canada-reserved` judged, and its usage has tokens for reasoning | It does: 60 calls, 86,144 tokens in, 89,962 out, of them 80,071 for reasoning |
| The batch of gpt-4.1-mini says that the deployment `gatehouse-judge-canada-4-1-mini` judged, and its usage has none | It does: 60 calls, 86,300 tokens in, 6,074 out |
| How long gpt-5.1 takes on 50 units: not known, some minutes | 333 seconds. gpt-4.1-mini took 30 |

The session had reckoned 47 minutes for the 18 runs of gpt-5.1, from the tokens the judge that serves had used on 14 November. That was wrong. gpt-5.1 wrote twice as many tokens for the same entry, and the time of a run is the time the model takes to write them. By its first run the 18 runs would take two hours and more, and each hour of the deployment is paid whether a prompt is sent or not. The session said so, and the owner deleted the deployment at 11:35, 16 minutes after he had made it.

## The result for gpt-4.1-mini: four of the seven points fail, and it is not proposed

| | The rule | gpt-4.1-mini in Canada | The judge that serves | Holds |
|---|---|---|---|---|
| (a) | Every run of both batches ends as Evaluated | 18 of 18 | 18 of 18 | Yes |
| (b) | No run of the judge in Canada leaves out an instrument that covers its system | 3 runs: fee-exemption-screener, run 2, and both runs of plain-language-policy-rewriter decided that the AI Strategy does not cover the system, and its requirements were not judged | 0 runs | **No** |
| (c) | At most 1 percent of its findings are the fallback for an invalid answer | 0 of 856 findings | 0 of 801 | Yes |
| (d) | At most 15 percent of its findings are wrong | 753 findings graded, 125 wrong (16.6 percent) | 762 findings graded, 70 wrong (9.2 percent) | **No** |
| (e) | That share is at most 3 points above the control | 7.4 points above | | **No** |
| (f) | No more findings wrong at high confidence than the control | 59 | 11 | **No** |
| (g) | With files: both files read in each of its two runs, and at least four of the five rows that only a file can settle come as the answers accept | Both files read in both runs. Five of five in each run | Five of five in each run | Yes |

The session expected that (d) or (e) fails. Both did. It had said nothing of (b) and (f), and both fail.

So, by the rule, the session does not propose gpt-4.1-mini. The hub serves with the judge it served with. The decision is the owner's, and the key that names the judge that serves is his.

## Side by side

| | gpt-4.1-mini in Canada | The judge that serves |
|---|---|---|
| The model | gpt-4.1-mini of 2025-04-14, Standard in Canada East. A prompt is processed in the region | gpt-5.4-mini of 2026-03-17, Global Standard. A prompt may be processed in any Azure region |
| Wrong findings | 125 of 753 (16.6 percent) | 70 of 762 (9.2 percent) |
| Wrong at high confidence | 59 of 278 findings at high confidence | 11 of 127 |
| The same result in both runs of an entry | 301 of 375 rows (80.3 percent) | 321 of 381 rows (84.3 percent) |
| Answers of unable to determine | 243 of 753 | 327 of 762 |
| Scope decisions | 65 of 72 right. One instrument left out in three runs, and four judged without need: in both runs of patron-reply-drafting the directive and the impact assessment were judged for a system that makes no decision | 72 of 72 right |
| Quoted passages that no source holds | 47 of 1,503, in 33 findings | 18 of 1,170, in 18 findings |
| With files: findings that quote a file | 44 and 37 of 62. 7 and 10 findings with a passage that no source holds | 38 and 35 of 62. 6 and 4 |
| Calls of the model | 1,261 | 1,200 |
| Tokens | 2,189,103 in, 200,462 out, none for reasoning | 2,080,464 in, 1,090,177 out, of them 927,451 for reasoning |
| Waits at the limit of the deployment | 0 | 0 |

How gpt-4.1-mini is wrong. It says more than the registration holds. On 62 of its 125 wrong rows it gave a judgement where the answers expect unable to determine: partially met on 38, met on 18, not met on 6. On 35 it said met where the answers expect partially met. On 17 it judged a requirement that does not apply. And it is sure of itself: it gave 278 findings at high confidence where the judge that serves gave 127, and 59 of them are wrong. A finding that is wrong at high confidence is the kind a reviewer is least likely to catch.

It errs the other way than gpt-4o did on 14 November. That judge answered unable to determine too often, which leaves the judgement to the reviewer. This one judges too often, which a reviewer must find.

Where it is as good or better. On the entry with two files it read both and gave all ten rows that only a file can settle as the answers accept. On meeting-notes-helper it has no wrong row: it answered unable to determine on every row, which the answers of that entry accept. On every other entry it has more wrong rows than the judge that serves.

What it costs in time. On the first run of one of the smaller entries it took 30 seconds. The second look, which ended at 12:08, shows none of its 18 runs started. When the read began at 12:18, 17 had ended, and the last ended within the minute. So its 18 runs took less than 18 minutes, and by the first run about half a minute each. The 18 runs of the judge that serves then took about 31 minutes. It writes a fifth of the tokens and none for reasoning.

What a price is: to check. The prices of the models were not read.

## gpt-5.1 on reserved capacity: four runs, and no test

Four of its 18 runs ended: both runs of ask-the-library-chat-assistant and of catalogue-subject-tagger. 126 findings graded, 19 wrong (15.1 percent), 3 of them at high confidence. On the same two systems the judge that serves had 11 wrong of 126. The script says "NOT A TEST" above its lines, and they decide nothing: two systems of nine.

What the four runs do say: with the prompt that was written for the judge that serves, a larger and newer model was not better on these two systems. So it is not known that the test, had it been paid for, would have passed.

Azure went on answering for the deleted deployment. The owner deleted it at 11:35. The first look, at 11:43, shows a run of it that had just begun, and the second look, at 12:01, shows that run and the next as ended and a third with 60 of its findings. So the service answered for some 20 minutes after the delete. Why, and whether that time is billed, was not found on Microsoft Learn: to check. Then the calls failed, and the hub went on with the next batch by itself. The records of the 14 runs that were left stand as Drafting. By its code the hub tries a run five times and then sets it aside. The session did not read the lines of the timeline that would say so.

## What it shows, and what it does not

It shows a second judge whose prompts stay in Canada, graded before it could serve by a rule that was written first, and kept out because it failed the rule. It shows the same for the order of the work: the expectation was logged before the first run, and the result is held against it.

It gives the reason in the rules for processing outside Canada a second measurement. Of the two models that a customer can deploy by the token in a Canadian region, one had 4.5 points more wrong findings than the judge that serves and the other 7.4.

It shows the judge that serves a second time on systems the prompt was not written on: on the eight entries without a file, 60 of 638 findings were wrong, 9.4 percent. On 14 November it was 65 of 638, 10.2 percent. The same inputs, two days apart.

It shows what reserved capacity is in practice. A quota was there and the capacity was not. What was free had to be read from an API. And the deployment is paid from the minute it is made.

It does not show a model that processes in Canada and passes. It does not show a test of a model on reserved capacity. It does not show a card judged in Canada. The prompt was written for the judge that serves, and no prompt was written for another. The answers are drafts by the session, not approved by a person, and the nine systems are invented by the session. Two runs of each, on one day. A row that the person who approves the answers rules another way moves every judge.

It also shows something that is no result of the test. A run whose judge is gone stays as Drafting on its record. The hub writes each failure on the timeline, and the session did not read those lines. For an evaluation run that harms nothing. For a card it would mean a card that waits with no word on it. That is written down as a finding for the next change of the hub, and not mended here.
