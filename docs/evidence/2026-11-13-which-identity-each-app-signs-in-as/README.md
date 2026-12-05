# Which identity each app signs in as, read from Azure (13 November 2026)

The Intake is the door that faces the internet. It signs in as the identity of the hub, so it holds every role of the hub. A list of roles does not show that: it says what an identity may do, and not who is that identity. This folder keeps the lines of the evening on which the check learned to read it, and on which the door was made ready for an identity of its own. The design is `docs/data-control-design.md`, decision 17.

Nothing in Azure was changed. The identity of the door is not made yet: that is a step of the owner (`infra/deploy.md`, step 18).

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 17:39 to 17:45 | The Intake was deployed with two changes: it stops when it is handed a Key Vault reference in place of its secret, and the indexer changes a table only when a column is missing | Pull request 295 | Workflow run 43521082386 |
| 17:39 to 17:46 | A dry run of the indexer, which waited for that deploy | Pull request 295 | Workflow run 43521082378, file 1 |
| 17:45 to 17:46 | The first data check that reads which identity each app signs in as | Pull request 296 | Workflow run 43521826001, file 2 |

## What was expected, and what came

Each expectation was logged before its run (`docs/decisions.md`, the entries of pull requests 295 and 296).

| Expected | What came |
|---|---|
| The dry run answers as before the change: 381 chunks, each of the six documents skipped with nothing written, the Digital Standards retired with nothing of them published, no text to add, the snapshot of the live pin | It did, on each point. The snapshot is `snap-0dc5fea249299ab9` |
| The data check says every line as the rules say: 101, the 99 of the daily check and two more | 101 lines as the rules say, 0 differ, 0 not read |
| The two more: the Intake signs in as `gatehouseid`, and the hub signs in as `gatehouseid` | Both, each with the reason the rules give |

Two things were not known before the check: how a Function app of the Flex Consumption plan gives its identity to a read of the resource, and the case in which Azure writes the name of the identity. The read gave the identity, and the name came as the rules write it.

## What it shows, and what it does not

It shows that the check sees which identity an app holds, and that today the door and the hub hold the same one. So the day the door is moved, the check says it by itself, and is red until the rules follow.

It does not show a door with an identity of its own. It does not show the door stopping on a reference that was not resolved: that state was not made on the live prototype, and tests hold it. And the class of the indexer that talks to PostgreSQL has no test of its own: the dry run is its proof.
