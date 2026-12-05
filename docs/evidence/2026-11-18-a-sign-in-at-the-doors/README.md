# A sign in at the doors (18 November 2026)

Every door of the Intake but the service hook opens with a Function key. A key says that a caller holds a secret. It does not say who the caller is, and a key that leaks opens the door for whoever has it. Since 18 November a caller also signs in with Microsoft Entra ID: the built-in authentication of the Function app holds a token against the tenant, one application and a list of callers, before any code of the door runs (`docs/data-control-design.md`, decision 19). The key stays. A call needs both.

The sign in was built from 14 to 15 November in steps, each merged off. Turning it on was the owner's, in Cloud Shell, in one sitting (`infra/deploy.md`, step 19). This folder keeps that sitting: what he pasted, without an id, and what the pipeline read back after each part.

The order was: the application first, which changes nothing that runs. Then the sign in with nobody on the list, and a card sent in those minutes. Then the pipeline on the list. A door that lets a caller in shows nothing about a caller that is not on its list, so the door was shown refusing the pipeline before it was shown letting it in.

| When (Ottawa) | What was done | By | Where the proof is |
|---|---|---|---|
| 15:00 | The last deploy before the sitting ended: the hub at commit 769ca21 | Pull request 353 | Workflow run 44385120713 |
| 15:08 | Part A. The application `gatehouse-doors` in Microsoft Entra ID: for this tenant only, tokens of version 2, no secret and no key. The hash of the template he uploaded is the one the log names | Qussai, in Cloud Shell | File 1 |
| 15:08 | The what-if of part B, read before the create. It names the settings of the authentication of the app as what changes | Qussai | File 1 |
| Between 15:08 and 15:12 | Part B. The create printed Succeeded. The read of the settings printed what the step expects, and the fifteen names of the settings of the app were the same before and after | Qussai | File 2 |
| 15:12:36 | Card 13 was moved to Drafting while nobody was on the list. Azure DevOps sent the card, and the history of the service hook shows the call as Succeeded | Qussai, on the board | File 2, which says what his screenshot shows. The screenshot is not kept: it shows the name of an account |
| 15:13:22 | The hub made the run of that card, 46 seconds after the call | The hub | Record `run-e3a099afa4b3e9d3`, read at 15:39. File 5 |
| 15:23 | A read that the door must refuse, and the check of the live resources against the rule that nobody may call | Pull request 360 | Workflow runs 44390514739 and 44390514747. Files 3 and 4 |
| About 15:33 | Part C. The create printed Succeeded, the read of the settings printed one caller that is not the caller no identity has, and the last line printed the twelve signs 4090a99295c5 | Qussai | File 2 |
| 15:39 | A read of card 13, the check of the live resources against the rule that names the pipeline, and a preview of the register that expects those signs as who signed in | Pull request 361 | Workflow runs 44393276566, 44393276681 and 44393276619. Files 5, 6 and 7 |
| 15:49:30 | Card 13 was moved to Approved, and the hub bound the approval to the run of 15:13 | Qussai, on the board | The record, read at 16:14. File 8 |
| 16:14 | A read of card 13 after its approval, and the check of the live resources after one reason of the rules was brought up to the sign in | Pull request 366, which brought this folder | Workflow runs 44399315748 and 44399315872. File 8 |

## What was expected, and what came

Each expectation was logged before its run (`docs/decisions.md`, the entries of pull requests 360, 361 and 366). What each line of the operator should print is in the step itself.

| Expected | What came |
|---|---|
| Part A prints `gatehouse-doors`, then `AzureADMyOrg`, version 2, 0 secrets and 0 keys | Each came |
| The what-if names `authsettingsV2` as what changes. Beside it, it reports what it reported on 14 November: the role assignment on the storage account and the address of the storage of the code, which are set from a reference and are no change | It names `authsettingsV2`, with the sign in required, the answer 401, the one path outside, one caller and no store of tokens. Beside it the two lines of 14 November, and properties the platform gives by default, on the container of the code and on the app. 4 to modify, 1 no change, 20 to ignore |
| Part B: Succeeded, then `on` true, `required` true, `action` `Return401`, `outside` with the one path `/api/servicehook`, `callers` 1, `nobody` true, `keepsTokens` false, and the same fifteen names | Each came |
| The door of the service hook takes the card, and a run of the card follows within five minutes | Succeeded at 15:12:36, and the record of the run was made at 15:13:22 |
| The read with nobody on the list: 401 without a key, 401 with the key and without a token, 403 with the key and the token of the pipeline, and nothing read | Each came, in that order. The job was green |
| The check with nobody on the list: green, as many lines as the last green check, and the line of `gatehousefn` saying that nobody may call | Green: 127 lines as the rules say, 0 differ, 0 not read. The line says: "Nobody may call." |
| Part C: Succeeded, then `on` true, `required` true, `callers` 1, `nobody` false, and twelve signs | Each came. The signs are 4090a99295c5 |
| The read with the pipeline on the list: the two refusals, then the latest assessment of card 13, which is the run of the card sent in part B, and "READ: 1 system(s), 0 not as expected." | Each came. The run is `run-e3a099afa4b3e9d3`, made at 20:13:22 UTC at revision 19, waiting for its review: 62 findings, the judge read 2 of the 4 files of the card, and the record is what the published interface says |
| The check with the pipeline on the list: green, and the line of `gatehousefn` names `gatehouse-deploy` with the twelve signs | Green: 127 lines as the rules say, 0 differ, 0 not read. The line ends: "Callers: gatehouse-deploy (4090a99295c5)." |
| The preview ends as Checked, with "asked by: reassessment workflow, run (its number) (signed in as principal 4090a99295c5)" and "signed in: as the request expects, principal 4090a99295c5" | Each came. 14 systems: current 1, not affected 1, not approved 12. Card 13 was in Awaiting approval at that minute, so it is among the twelve |
| The read after the approval: the two refusals, then `run-e3a099afa4b3e9d3` in the state Approved, with a decision of a named person near 20:48 UTC, an approval hash, written on the card, no override, and the approval bound to the four files with the fingerprint a5043557f573 | Each came. The decision is of 20:49:30 UTC, at revision 22 of the card, with the approval hash fedd3401abb4 |
| The check after the reason of the rules changed: green, 127 lines as the rules say, and the line of the keys of `gatehousefn` prints the new reason | Each came: 127 lines as the rules say, 0 differ, 0 not read |

Nothing came another way. The block of the step for the case that the platform's own refusal breaks something, in which the code of the door refuses, was not needed and was not run. The way back was not taken.

## What it shows

Decision 19 ends with a list of what only the live app can show. Held against it:

* **Azure Resource Manager still lists the keys and the Functions of the door for the pipeline.** With nobody on the list, the read asked Azure for the keys of the two read doors and got them, and the check read each of the nine Functions of the app with what starts it: 0 lines not read (files 3 and 4).
* **The platform holds a caller against the list.** With the same key, the door answered 401 to a call without a token and 403 to the same call with the token of the pipeline. The token is the one thing that differs between the two calls. So the door took the token and refused who it names (file 3). And a list with nobody on it lets nobody in.
* **The path of the service hook is outside the sign in when it is set through a template.** Azure DevOps sends no token. In the minutes in which the doors refused every caller, its call was taken and a run of the card followed (files 2 and 5). That is also the first delivery of the service hook that was seen since the door signs in as an identity of its own, which the folder of 14 November named as not shown.
* **The plan of the Intake tells the code that its authentication is on, and gives the caller under a name the door reads.** The door wrote who signed in into the event of the preview, the hub carried it to the record, and the record names the twelve signs the rules give the pipeline (file 7). No log of the app was read for it: the line of the record is the proof.
* **A card that came in while the doors refused every caller went the whole way.** It was assessed, a named person approved it, and the record binds that approval to the run and to the four files of the card (file 8). The move to Approved came through the door of the service hook as well, which is outside the sign in, and the hub read the card as its own identity.
* **A key alone no longer opens a door that was tried.** Each read knocked with the key and without a token, and was refused with 401 (files 3 and 5).
* **The rules say it, and the check reads it back.** The check formed its sentence from the live settings twice, and each time it was the sentence of the rules to the sign (files 4 and 6). A caller that is added, a path that is put outside or a sign in that is turned off is red at the next check.

## What it does not show

* **A deploy with the sign in on.** The last deploy ended at 15:00, before the sitting. The first pull request that deploys shows whether a deploy of the code of the door still goes through.
* **How long a token lasts.** Each run of this day asked for a token at its first call and ended within two minutes.
* **The daily checks under the sign in.** The three of this day ran before the sitting. Two of them call a door: the watch of the official pages and the check of the register. Their first runs with the sign in on are due on 19 November.
* **Every door.** Three of the seven doors that ask for a key answered a call with the key and a token: the latest assessment of a system, one run by its id, and the door that asks for a check of the register. The refusals were tried at the first of them. The doors of the results, of a deletion, of an evaluation and of the indexer were not called since the sign in is on.
* **The refusal of the door's own code.** The platform refused each call that was refused. The rule in front of every Function, which refuses a call that no identity signed in for, runs only in the other setting, which was not deployed.
* **Who signed in on the timeline.** A read door puts an entry on the timeline before it answers, and at a door that asks for a sign in the entry holds who signed in. The read of 15:39 went through such a door. No person has looked at the entry.
* **A second caller.** The pipeline is the one caller, and it stands for another system. One identity for one system, which may send results only for its own card, is not built: every caller on the list may use every door it has the key of. A person who calls a door by hand is not on the list.
