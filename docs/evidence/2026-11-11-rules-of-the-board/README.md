# The rules of the board, held against the live service (11 November 2026)

Essential outcome 5. Qussai ran one block in PowerShell on his machine at about 12:50 Ottawa, signed in as himself. It added the rules to the process of the organization and asked the live service what they do. `the-output-of-the-block.txt` is what his console printed, whole. The result is logged in `docs/decisions.md`, entry "The rules of the board are in place".

What the output shows:

| Part | What was done | The line that says so |
|---|---|---|
| The rule about fields | One rule was added to the Finding type: a reviewed result needs a reason | "APPLIED 1 change(s). Check pass: 0 difference(s) left, 0 warning(s)." |
| Its check | Three new work items were validated, none saved. Without a reviewed result: taken. With a reviewed result and no reason: refused by the service. With both: taken | "RESULT: HELD. 3 tries, 3 as the rules say." |
| The order of the states | Four rules were added to the AISystem type, one for each state that refuses a move | "APPLIED 4 change(s). Check pass: 0 difference(s) left, 0 warning(s)." |
| Its check | From each state that a card is in, every move was validated, none saved. The three moves the hub makes itself are allowed | "RESULT: HELD. 16 moves tried, 16 as the definition says. 4 not tried (no card in Rejected)." |
| The export | The process was exported and pushed as a branch (pull request 154) | "Wrote ... gatehouse-process.export.json (3 changed type(s) ...)" |

The words of the service for the refused work item are in the output: status 400, "TF401320: Rule Error for field Gatehouse Override Reason. Error code: Required, InvalidEmpty." The script cuts an answer after 300 characters, so the end of that answer is not there.

What it means: a card reaches Approved or Rejected only from Awaiting approval, and a reviewer cannot give a finding another result without a reason. The board itself now refuses both, for every person and for the hub. The hub still checks each approval itself, because a process administrator can change a rule.

What the output does not show:

* The four moves from Rejected. No card is in that state.
* A person trying a refused move in the web portal. The check asks the service through its REST API, with the switch that validates and does not save.
