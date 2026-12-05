# A budget for the month on the subscription (18 November 2026)

The plan of 1 November asks for a budget alert at 50 dollars (`docs/plan.md`, section 9). Since 15 November a template makes one: a budget for the month on the whole subscription, with three messages to one address (`infra/20-budget.bicep`, step 21 of `infra/deploy.md`). This folder keeps the day it was deployed.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 18 Nov, 14:17 | The budgets of the subscription were listed. One was there: `gatehouse-monthly`, made by hand in week 0, amount 50, grain Annually, 1 message | Qussai, in Cloud Shell | His paste in the session |
| 18 Nov, 14:26 | The file `gatehouse-20-budget.json` was uploaded, with the SHA-256 the session gave: d8043061153fb60b1647f15de25f6a4c0c8ae20324217094b3879c3e92bac2ff. The session compiled it with Bicep CLI 0.49.2 from main. No file of `infra/` changed from 1298932 to 8e5ccf4, so it is the template of both | Qussai | His paste |
| 18 Nov, 14:29 | The what-if named one thing to create, the budget `gatehouse-month`: amount 50, category Cost, grain Monthly, start 1 November 2026, three messages (four fifths spent, all spent, all spent by the forecast), each to the address he gave. Nothing to change | Qussai | His paste |
| 18 Nov, 14:29 | The create was reported `Failed`, with `DeploymentOutputEvaluationFailed` on the output `amount`: "Expected a value of type 'Integer', but received a value of type 'Float'". The budget had been made: the outputs are read after the resource | Azure | His paste |
| 18 Nov, 14:29 | The last line of the step printed the amount 50.0, the grain Monthly, the start of 1 November 2026 and 3 messages | Qussai | His paste, below |

The last line, as it printed:

```
{
  "amount": 50.0,
  "grain": "Monthly",
  "messages": 3,
  "start": "2026-11-01T00:00:00Z"
}
```

## What it shows

A budget for the month of 50 dollars is on the subscription, for everything in it, with three messages to one person: when four fifths of it are spent, when all of it is spent, and when Azure reckons that the month will end above it.

## What it does not show

* A message of the budget. One comes only when a threshold is passed, and nothing is spent to force one (`docs/runbook.md`, step 21). Until one comes, the documents say that the budget is there and that no message of it was seen.
* That a budget stops anything. It does not: it tells (step 21 of `infra/deploy.md`).

## Not foreseen

1. The template had an output of type int that read the amount back from the budget. Azure gives it back as a decimal number, 50.0, so the deployment was reported failed after the budget was made. The template now gives back the amount that was asked, and a test holds it. A budget made by the template before is right: the last line above is the proof.
2. The budget of week 0 is for a year: 50 dollars a year, with one message, although its name says monthly. It stays until Qussai removes it in the portal, under Cost Management, Budgets. Until then a message may come from either.

The address he gave and the id of the subscription are in no file.
