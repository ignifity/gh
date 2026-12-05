# The first listener, live (12 November 2026)

Essential outcome 2A asks that Gatehouse exchanges governance information with other systems. Until this day another system could read an assessment through a door and send its measured results through a door. This folder is the proof for the third way: a system that listens is told of each move of a card, on a queue of its own, with one role on that queue and no key. What was expected is in `docs/decisions.md`, written before each step, and so are the results.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 13:10 | The file for a listener, the script that reads its queue and the workflow were merged: `infra/16-listener.bicep`, `ops/run_events.py`, `.github/workflows/events.yml` | Pull request 212 | The repository |
| about 14:10 | The first listener was deployed. The what-if said 3 to create and nothing to change: a queue, a subscription of the event topic, and one role. The deploy said Succeeded. The queue keeps a message 14 days and held none. The subscription has three types of event as CloudEvents 1.0 | Qussai, in Cloud Shell | File 1 |
| 14:21:55 | Card 3 was moved from Awaiting approval to New, and then to Drafting | Qussai, on the board | File 3, event 1 |
| 14:22 | A data check that another merge started found the new role. It was red on that line alone: the rules did not name the assignment | Pull request 216 | Workflow run 43289575912, file 2 |
| 14:24:58 to 14:25:01 | The hub finished the new assessment of card 3: it closed the 35 findings of the run before and moved the card to Awaiting approval | The hub | File 3, events 2 to 37 |
| 14:31 | The pipeline read the queue with its own identity: 37 events, each held against the published schema, each taken off the queue | Pull request 217 | Workflow run 43290940832, file 3 |
| 14:34 | The rules name the role with its reason, and the data check is green: 84 lines as the rules say | Pull request 218 | Workflow run 43291544851, file 2 |
| 15:02:58 | Card 3 was approved, and the topic told the listener: one event of the type GateApproved | Qussai, on the board | File 4 |
| 15:09 | The pipeline read the queue again: that one event, as the published schema says, and nothing else | Pull request 221 | Workflow run 43297467212, file 4 |
| 15:39 to 16:19 | A flag sent cards 3 and 4 back to New, the owner of card 3 sent it for a new assessment twice, and two runs closed the findings of the run before them | The hub and Qussai | File 5 |
| 16:21 | The third read: 50 events, the most a request takes, each as the published schema says | Pull request 228 | Workflow run 43309476904, file 5 |
| 16:46 | Card 3 was approved again | Qussai, on the board | File 6 |
| 16:49 | The fourth read: the 10 events the third read had left, and the event of the approval | Pull request 229 | Workflow run 43313987833, file 6 |

What the files show:

* File 1: the block the owner ran, as he pasted it. The hash of the compiled file, the what-if with its three things to create, the word Succeeded, the queue and the subscription read back. Every id is taken out.
* File 2: the line of the data check on the role, before the rules named it and after, with the first and the last line of each check.
* File 4: the second read. One event: GateApproved, work item 3 at revision 19, from Awaiting approval to Approved, with who approved and when. An approval moves no finding work item, so nothing else waited.
* Files 5 and 6: the third and the fourth read. In all the listener was told of 99 events on this day: 2 moves of a card by a person, 2 approvals, 4 moves of a card by the hub, and 91 closes of finding work items.
* File 3: the log of the first read. A call without a token is refused with 401. Then one line for each event: its type, the work item and its revision, the two states, who made the move, and when. Under each: that it is what `interfaces/events/gatehouse-event.schema.json` says, and that it was taken off the queue. No line holds an id of a person.

What the files do not show, and what is not claimed:

* The listener is the pipeline of this repository, which stands for another system. No system of another organization has listened yet.
* An event does not say the type of its work item. 35 of the 37 events are about finding work items, and a listener cannot tell them from a system without asking a door. That is an open finding, to decide after the checkpoint of 14 November.
* The events did not wait on the queue in the order of their moments. A listener that needs the order takes it from the time of each event.
* What happens to an event nobody takes was not tried: the queue keeps a message 14 days, and the subscription has a place for events it cannot deliver.
* The role was found a quarter of an hour after it was given because a merge started a check at that minute. Left alone, the daily check would have said it the next morning.
