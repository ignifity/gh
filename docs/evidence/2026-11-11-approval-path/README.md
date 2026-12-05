# The approval path, live for the first time (11 November 2026)

Qussai did the three steps on work item 4, Tamarack Branch Staffing Forecaster, at about 03:10 Ottawa (08:10 UTC), signed in to Azure DevOps as himself. The card and its system are invented. The result is logged in `docs/decisions.md`, entry of 11 November.

| Step | What a person did | What Gatehouse did | Evidence here |
|---|---|---|---|
| 1 | Moved the card from Awaiting approval to Approved. The assessment on the card was older than the approval path | Refused the approval, said why in a comment, moved the card back to New | The text of the comment, below |
| 2 | Moved the card to Drafting | Assessed it (run `run-6711618978f34050`) and moved it to Awaiting approval, with a comment that ends with the approval hash | `1-card-4-in-drafting-after-the-refused-approval.png`, `2-card-4-in-awaiting-approval.png`, `comment-of-step-2.txt` |
| 3 | Moved the card to Approved | Recorded the approval: the card stays in Approved, the fields under "Gatehouse run" are filled, a comment says who approved what | `3-card-4-approved-with-the-fields.png` |

The comment of step 1, as Qussai pasted it:

> This approval does not count. The assessment that is waiting was made before approvals were bound to their content, so it cannot be approved.
> Gatehouse moved the card back to New.
> To get an assessment that can be approved, move the card to Drafting.

What the files do not show:

* The text of the comment of step 3. The screenshot shows the count of comments going from 10 to 11.
* The field Gatehouse Last Assessed Snapshot after step 3. It is in the group "AI system", which is folded in the third screenshot. The hub writes it in the same patch as the five fields that are shown.

The form shows Gatehouse Approved On as 8:16 AM. That is UTC: 03:16 in Ottawa.
