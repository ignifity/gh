# The judge that processes in Canada (14 November 2026)

The judge the hub serves with is a Global Standard deployment, so a prompt, which holds what a registration says about a system, may be processed in any Azure region. The rules of the organization accept that with a reason. Since 13 November the organization can name another judge, grade it, and only then make it serve (`docs/data-control-design.md`, decision 16). This folder keeps the day the second judge was made: an account in Canada East with a Standard deployment of gpt-4o of 2024-11-20, whose prompts are processed in the region of the deployment.

It is another model, older and without reasoning. So it is graded before anybody decides, and the rule of the test was logged before its first run.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| By 14:47 | The account and its deployment were made, the judge `canada-east-gpt-4o` was named to the hub with three keys, and the hub was restarted | Qussai, in Cloud Shell | His paste in the session: what the store answered for the three keys, and the line of the restart |
| 15:05 | The check of the live resources read the account, its deployment and that no key opens it. It was red on the network of the account and on the role of the hub on it, which the rules did not name yet | Pull request 311 | Workflow run 43635564420: folder `2026-11-14-the-door-signs-in-as-itself`, file 3 |
| 15:31 | The rules named the account and the role, and the check was green | Pull request 312 | Workflow run 43637946796: the same folder, file 7 |
| 15:40 | The rule of the test was logged, and one first run of the judge was asked for | Pull request 313 | Workflow run 43638727907, file 1 |
| 15:49 | The 36 runs of the test were asked for | Pull request 314 | Workflow run 43639498913, file 2 |
| 16:56 to 17:01 | The read waited for the last two runs, graded each of the 36 by clause and printed its evidence file | Pull request 316 | Workflow run 43645427528, file 3 |
| 17:05 | The session held both judges against the seven points of the rule | The session, with a script that grades with the grader of the repository | File 4. The 36 runs are kept in `evaluation/runs`, so that `scripts/gatehouse_process/regrade.py` gives the same numbers again |

## The first run: what was expected, and what came

The expectation was logged before the run (`docs/decisions.md`, the entry of pull request 313). The run is not part of the test.

| Expected | What came |
|---|---|
| The run ends as Evaluated | It did, 90 seconds after it was asked for |
| The batch says that the deployment `gatehouse-judge-canada` judged | It does |
| The usage has no reasoning tokens | None: 60 calls, 86,300 tokens in, 3,853 out |

Three things were not known, and are known now. The hub knows the judge. The service takes the request as the hub sends it: none of the 38 findings is the fallback for an invalid answer. And the capacity is enough for one run at a time: the run met the rate limit 9 times and waited each out.

The grade of that run: 36 rows graded, 32 exact, 4 accepted as the second reading, none wrong. The judge that serves ran the same entry at 15:05 (folder `2026-11-14-the-door-signs-in-as-itself`, file 6): 30 exact, 4 accepted, 2 wrong, with 47,066 tokens out, 39,927 of them for reasoning.

That says little. The judge in Canada answered unable to determine at low confidence on every one of the 36 rows. The registration of that entry says little, and its answers accept that answer on every row. On 165 of the 381 rows of the nine entries of the test that answer is wrong.

## The test

The rule is in `docs/decisions.md`, in the entry of pull request 313: seven points, and all must hold before the session proposes that the judge in Canada may serve. Three of them are the measures the organization holds Gatehouse itself to: no instrument left out, at most 15 percent of the findings wrong, and at most 3 points between two batches of the same inputs.

Nine entries, two runs each, of the judge in Canada and of the judge that serves as the control: 36 runs on assessment-v15, the pinned prompt, at the pinned snapshot. They were asked for at 15:49 and the last one ended at about 17:01.

## The result: four of the seven points fail, and the judge in Canada is not proposed

| | The rule | The judge in Canada | The judge that serves | Holds |
|---|---|---|---|---|
| (a) | Every run of both batches ends as Evaluated | 18 of 18 | 18 of 18 | Yes |
| (b) | No run of the judge in Canada leaves out an instrument that covers its system | 1 run: fee-exemption-screener, run 1, decided that the AI Strategy does not cover the system, and its three requirements were not judged | 0 runs | **No** |
| (c) | At most 1 percent of its findings are the fallback for an invalid answer | 0 of 893 findings | 0 of 802 | Yes |
| (d) | At most 15 percent of its findings are wrong | 759 findings graded, 110 wrong (14.5 percent) | 762 findings graded, 76 wrong (10.0 percent) | Yes |
| (e) | That share is at most 3 points above the control | 4.5 points above | | **No** |
| (f) | No more findings wrong at high confidence than the control | 15 | 7 | **No** |
| (g) | With files: both files read in each of its two runs, and at least four of the five rows that only a file can settle come as the answers accept | Both files read in both runs. Run 1: five of five. Run 2: three of five | Run 1: five of five. Run 2: four of five | **No** |

The session expected that (d) or (e) fails. (e) did. (d) held by half a point. The session did not expect (b), (f) or (g) to fail.

So, by the rule, the session does not propose the judge in Canada. The hub serves with the judge it served with. The decision is the owner's, and the key that names the judge that serves is his.

## Side by side

| | The judge in Canada | The judge that serves |
|---|---|---|
| The model | gpt-4o of 2024-11-20, Standard in Canada East. A prompt is processed in the region | gpt-5.4-mini of 2026-03-17, Global Standard. A prompt may be processed in any Azure region |
| Wrong findings | 110 of 759 (14.5 percent) | 76 of 762 (10.0 percent) |
| Wrong at high confidence | 15 of 139 findings at high confidence | 7 of 117 |
| The same result in both runs of an entry | 270 of 378 rows (71.4 percent) | 317 of 381 rows (83.2 percent) |
| Answers of unable to determine | 410 of 759. The answers expect 315 | 337 of 762. The answers expect 316 |
| Scope decisions | 67 of 72 right. One instrument left out, and four judged without need: in two runs the directive and the impact assessment were judged for a system that makes no decision | 72 of 72 right |
| Quoted passages that no source holds | 75 of 567, in 71 findings | 28 of 1,223, in 28 findings |
| With files: findings that quote a file | 14 of 62 in each run. 11 and 15 findings whose evidence is in no source | 31 and 36 of 62. 0 and 1 |
| Calls of the model | 1,299 | 1,200 |
| Tokens | 2,240,155 in, 113,526 out, none for reasoning | 2,080,464 in, 1,129,212 out, of them 964,147 for reasoning |
| Waits at the limit of the deployment | 662 | 0 |

How the judge in Canada is wrong. On 60 of its 110 wrong rows it answered unable to determine where the answers expect a judgement: partially met on 30, met on 16, not met on 14. The judge that serves did that on 22 rows. So most of its error is a judgement it does not make, which a reviewer then makes. On 10 rows it answered met or partially met for a requirement that does not apply. And it was wrong at high confidence twice as often, which is the kind of error a reviewer is least likely to catch.

Where it is better. On three of the nine entries it has fewer wrong rows than the judge that serves: meeting-notes-helper (0 of 72 against 3), reading-habits-study-model (4 of 54 against 6) and fee-exemption-screener (14 of 121 against 18). On meeting-notes-helper it answered unable to determine on every row, which the answers of that entry accept.

What it costs in time. The 36 runs took about 72 minutes together, on a hub that works on one run at a time. The files do not say how the time divides: an evidence file holds no time of the run. One run of one of the smaller entries took about a minute and a half with the judge in Canada and about two minutes with the judge that serves. The judge in Canada met the limit of its deployment 662 times and waited each out, so its time depends on the capacity the deployment is given.

What a price is: to check. The prices of both models were not read.

## What it shows, and what it does not

It shows that a second judge exists whose prompts stay in Canada, that the check reads that from Azure and not from a name, that an evaluation run is judged by the judge it names and by no other, and that the order holds: a judge is graded before it serves, by a rule that is written first, and a judge that fails the rule is not proposed.

It shows the first grade of assessment-v15 with the judge that serves on entries the prompt was not written on: on the eight entries without a file, 65 of 638 findings were wrong, 10.2 percent. assessment-v14 had 73 of 638 on the same entries in the night of 12 to 13 November, 11.4 percent.

It gives the reason in the rules for processing outside Canada a measurement: on the same day, the same code and the same inputs, the one model that a new customer can deploy by the token in a Canadian region had 4.5 points more wrong findings.

It does not show a card judged in Canada. It does not show another model: by reserved capacity Microsoft offers newer models in Canada East (`docs/data-control-design.md`, section 4, decision 3), and none was tried. The prompt was written for the judge that serves, and no prompt was written for the other. The answers are drafts by the session, not approved by a person, and the nine systems are invented by the session. Two runs of each, on one day. A row that the person who approves the answers rules another way moves both judges.
