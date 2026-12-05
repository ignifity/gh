# The reassessment of card 4 after the standards changed, live (11 November 2026)

Essential outcome 1, from end to end, on work item 4, Tamarack Branch Staffing Forecaster. The card and its system are invented. Every step is logged in `docs/decisions.md`, entries of 11 November, and listed in `docs/test-report.md`.

| When (Ottawa) | Who | What | Where the proof is |
|---|---|---|---|
| 03:16 | Qussai | Approved the assessment of card 4, made against `snap-dfeb22fd3bcf34d3` | Folder `2026-11-11-approval-path`. Record `run-6711618978f34050` |
| About 10:42 | Qussai | Pinned the hub to the newer snapshot `snap-c120d96906c924b8` | The log, entry "The pin is done" |
| 11:06 | The hub, asked by pull request | A preview of the register names card 4 as affected: 52 new, 21 changed, 147 retired | Workflow run 43054970614 |
| 11:14 | The hub, asked by pull request | The flag sends card 4 back to New with a comment that lists what changed | Workflow run 43056285133. Files 1 and 2 here |
| 12:57 | Qussai | Moved card 4 to Drafting. The hub assessed it against the new snapshot (run `run-0c2c5fdf7cd8d3b5`, 65 findings, 64 Finding work items) and moved it to Awaiting approval | Workflow run 43074466947 |
| 13:00 | Qussai | Approved it | The same run |
| 13:06 | The hub, asked by pull request | A preview of the register names card 4 as current, and nothing is left to send back | Workflow run 43074466913 |

What the files show:

* File 1: card 4 in New, with the comment of the hub (gatehouseid) at the top of the discussion: "The standards changed since this system was approved." It names the approval, the two snapshots, and for each instrument what an assessment reads differently, each clause as a link.
* File 2: the same comment as text, copied from the card by Qussai. By instrument: the AI Strategy 4 new, 3 changed, 74 retired; AI ethics 0, 14, 22; the Algorithmic Impact Assessment 3, 4, 12; the Directive on Automated Decision-Making 34, 0, 20; the Policy on Service and Digital 11, 0, 19. That is 52 new, 21 changed and 147 retired, the numbers of the record of the check. It ends with what the hub did, that the earlier approval stays on record, what to do, and the check it comes from (`run-7938cc25448b7d8b`).

What the files do not show:

* The card after the new assessment and the new approval. The pipeline read its record through the read door (workflow run 43074466947), and the log of that run holds it.
* A check that starts by itself. Each check here was asked for by pull request.
