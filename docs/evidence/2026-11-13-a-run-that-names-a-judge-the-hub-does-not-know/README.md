# A run that names a judge the hub does not know (13 November 2026)

Since pull request 292 an evaluation run may name the judge it is asked of (`docs/spoke-design.md`, decision 46; `docs/evaluation.md`, "A batch of another judge"). A judge is named so that a prompt is processed where the organization wants it. So a run that names a judge the hub cannot use must end with the reason. It must never be judged by another judge.

This folder keeps the lines of the proof, so that they outlive the logs of their workflow run. It needed nothing in Azure: App Configuration names no judge yet, so every name is one the hub does not know. What was expected is in `docs/decisions.md`, in the entry of pull request 293, written before the run.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 17:00 to 17:05 | The hub and the Intake were deployed with the named judge | Pull request 292 | Workflow run 43515557599 |
| 17:09 to 17:11 | One evaluation run of the entry `meeting-notes-helper` was asked of the judge `canada-east-gpt-4o` | Pull request 293 | Workflow run 43516851027, file 1 |

## What was expected, and what came

| Expected, as logged before the run | What came |
|---|---|
| The door takes the request and answers with a run id | It did: `run-414a77d25b7c0f7b` |
| The run ends as Failed, with the reason word for word: "the judge canada-east-gpt-4o is not a judge of this hub: its configuration names no judge beside the one it serves with." | It did, word for word |
| No judge is asked | The hub recorded the request and ended the run 0.6 seconds later, without findings. A run that is judged takes minutes |
| The job is red, with the line "STOP:" and that reason, and the summary says "asked of the judge canada-east-gpt-4o, judged by the deployment: no run was read" | It was, and it does |

The start of the hub says what it is configured with: "Judges: the hub serves with the deployment gatehouse-judge on gatehouseai.openai.azure.com. Named for evaluation runs: none."

## What it shows, and what it does not

It shows the refusal, live. It does not show a run of another judge: none exists yet. The account in Canada East is a step of the owner (`infra/deploy.md`, step 17). After it, the same request names a judge the hub knows, and the record of each run names the judge and the deployment that judged.

The read did not open the record of the run, because the script stops at a run that failed. That no model was called rests on the time between the two lines of the hub, and on the tests of the hub (`tests/Gatehouse.Hub.Tests/NamedJudgeTests.cs`).
