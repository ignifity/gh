# process/

The Azure DevOps inherited process `Gatehouse`, kept in git.

| File | What it is |
|---|---|
| `aisystem.definition.json` | What the AISystem work item type must look like: fields, pick list, states, form. The script reads this. |
| `finding.definition.json` | What the Finding work item type must look like. The same script reads it. |
| `gatehouse-process.export.json` | What the live process looks like, written by the export script. Commit it after every process change. |

## AISystem

One work item per registered AI system. It is the object the assessment runs on.

| Field | Type | Required | Notes |
|---|---|---|---|
| Gatehouse System Owner | Identity | yes | The accountable person |
| Gatehouse Intended Use | Text, multiple lines | yes | The assessment reads it |
| Gatehouse Risk Tier | Pick list | yes | Level I to Level IV, the Algorithmic Impact Assessment impact levels |
| Gatehouse Frameworks | Text | yes | Standards scope, separated by semicolons. The hub validates it and uses it as the retrieval filter |
| Gatehouse Last Assessed Snapshot | Text | no | Standards snapshot id of the last approved assessment, written by the hub |

The five engine fields are attached too, so one engine serves both types: Run ID, Phase, Approved By, Approved On, Artifact. The hub writes them, with Last Assessed Snapshot, when it records an approval. Approved By is a text field: it holds the name of the person as the card's own history gives it.

| State | Category | Meaning |
|---|---|---|
| New | Proposed | Registered, not assessed |
| Drafting | In progress | The hub is drafting findings |
| Awaiting approval | Resolved | A reviewer must decide |
| Approved | Completed | Findings approved |
| Rejected | In progress | Draft rejected, a new draft is needed |

Rejected is not in the Removed category on purpose: Removed hides the item from boards, and a rejected system must stay visible in the register.

In the live export the states are ordered New, Drafting, Rejected, Awaiting approval, Approved, because Azure DevOps keeps them in category order. On Requirement, Rejected is in the Proposed category, and on AISystem it is In progress. This is harmless today. To align them later.

### The order of the states

Without a rule, Azure DevOps lets a card move from any state to any other. The definition says where each state may move to (`transitions`), and the script makes one rule for each state that refuses a move. The rules hold for everyone, the hub included: they apply to the web portal and to the REST API alike (Microsoft Learn, Apply rules to workflow states, read 11 November 2026).

| From | May move to | Refused |
|---|---|---|
| New | Drafting | Awaiting approval, Approved, Rejected |
| Drafting | Awaiting approval, New | Approved, Rejected |
| Awaiting approval | Approved, Rejected, Drafting, New | nothing |
| Approved | Awaiting approval, Drafting, New | Rejected |
| Rejected | Drafting, New | Awaiting approval, Approved |

What this holds:

* A card reaches Approved or Rejected only from Awaiting approval. So a decision can only be made on a card that was put in front of a reviewer.
* A card reaches Awaiting approval only from Drafting, or from an approval the hub took back.
* Every state can go back to New, so a move made in error can be undone.

`hubMoves` names the three moves the hub makes itself: Drafting to Awaiting approval at the end of an assessment, and Approved to Awaiting approval or to New when it takes back an approval that does not count or flags a system for reassessment. They must stay open. A test holds them against the hub's code.

The rules are not the only guard. The hub still checks every approval itself (`docs/spoke-design.md`, decision 21): a process administrator can change a rule, and a write can ask to bypass the rules. The rules stop the wrong move at the board, where the person sees why. The hub's check is what the record rests on.

Each rule is the condition "a work item state moved from" one state, with one action "restrict the transition to state" for each refused state. In the REST API that is the condition type `whenWas` and the action type `disallowValue` on `System.State`, spelled as the two enumerations of the REST reference have them. The sample request of the same reference spells a type with a dollar sign, and the service refuses that spelling: the first real apply, on 11 November 2026, stopped there with status 400, and no rule was added. The REST reference lists both types and does not say which pair the portal uses. Microsoft's Terraform provider for Azure DevOps says of the same door that the action `disallowValue` must be on `System.State` and stand with a `whenWas` condition on `System.State`, and its tests add such a rule on the real service (github.com/microsoft/terraform-provider-azuredevops, the page and the acceptance test of the rule of a process, read at commit cb06bdf of 29 October 2026). Settled on 11 November 2026: the service took the four rules, and the check below says HELD, with 16 moves tried and 16 as the definition says. The four moves from Rejected were not tried, because no card is in that state. The export of that day shows how the service gives a rule back: the types without the dollar sign.

A step the service refuses stops the run with the words of the service and the count of the changes made before it. Every step before it is made, and the form is placed before the rules. Run the script again once the cause is mended: it adds only what is missing.

A change in the standards does not need a sixth state. The hub moves every system whose Last Assessed Snapshot is older back to New with a comment, which starts a new assessment on the next trigger. A saved query on Last Assessed Snapshot finds the stale ones.

### Who may decide

The challenge speaks of authorised reviewers. Without a rule, anyone who may change a card may move it to Approved or Rejected, also the person who registered the system. The definition names a group, `reviewers`: only its members may move a card to a state a reviewer decides.

| Part of `reviewers` | Value | Meaning |
|---|---|---|
| `group` | Gatehouse Reviewers | A security group of the project in Azure DevOps. The organization says who is in it |
| `decide` | Approved, Rejected | The states only a member of the group may move a card to |

On the Requirement type since 27 November 2026, and not yet on AISystem. The group `Gatehouse Reviewers` exists in the project since that day, with no member yet. The rule is made by a person, in the portal, because on 12 November 2026 two things were not known. Whether the REST interface takes a condition on a group: the reference lists it, and the service refused another condition the reference lists (the comment in `ensure_aisystem.py`). That is still not tried. And how a rule names the group: the export of 27 November shows it, by the id of the group and not by its name.

The steps, for a person who administers the project and the process:

1. Project settings, Permissions, New group: `Gatehouse Reviewers`, with no member yet. Microsoft Learn says to use a security group of Azure DevOps for a rule, and not a group of Microsoft Entra ID (Rules and rule evaluation, read 12 November 2026).
2. Organization settings, Process, Gatehouse, AISystem, Rules, New rule. Name: `Gatehouse reviewers: Approved and Rejected`. Condition: Current user is not member of group, then type `Gatehouse Rev` in the box of the group, choose Search, and pick `[Gatehouse]\Gatehouse Reviewers`. A group that was just made is not in the short list the box first shows.
3. In the same rule, two actions: Restrict the transition to state, Approved. Then New action: Restrict the transition to state, Rejected. Save. One rule holds both states: the service refuses a second rule with the same condition and the same kind of action (error VS1640113, seen on 27 November 2026). Until that day this page asked for one rule for each state.
4. With a card in Awaiting approval, and before anyone is in the group, run the check as a person outside it. It saves nothing:

```
python scripts/gatehouse_process/check_state_order.py --not-a-reviewer
```

   It must end with HELD and say that Awaiting approval to Approved and to Rejected are refused. Every other move must be as before, and the three moves of the hub must be allowed.
5. Add the reviewers to the group. Run the check again without the flag: it must end with HELD, and the two moves must be allowed. A change of the group can take a moment to reach the service, and the form of a card keeps the rules in the browser: refresh the page.
6. Export the process (`export_process.py`), so that the rules are in the repository as the service holds them.

What the rule does and does not do:

* It holds for the web portal and for the REST interface alike, like the rules of the order (Microsoft Learn, the same page).
* The hub is in no group of reviewers. It never moves a card to Approved or Rejected, and a test holds that against the definition. Its three moves end in Awaiting approval or in New, which the rule leaves open. To see at step 4: that the check, run by a person outside the group, still shows them allowed.
* It does not tell a reviewer who registered the system from another reviewer. An organization that wants a second person for each decision leaves the owners of systems out of the group.
* The record of a decision names the person who decided, not the group. That the person was a reviewer rests on the rule of the board at that moment.
* A person who administers the process can switch a rule off. The check of the hub on every approval stays what the record rests on (`docs/spoke-design.md`, decision 21).

To take the rule away again: switch the two rules off in the portal, or delete them. `ensure_aisystem.py` leaves a rule that is not its own.

## Requirement

Forebay stopped on 28 November 2026. The type stays on the board, unused, until Qussai says it goes (`docs/intake/plan.md`, section 13).

The type of a card of Forebay (`archive/forebay/plan.md`). A person made it in the portal on 31 October 2026, with five states and the five engine fields. `requirement.definition.json` holds the order of its states and nothing of the type itself. It says `"stateOrderOnly"`, and `ensure_aisystem.py` refuses to run with it unless `--state-order-only` is given: a full run could only change a type that a person made.

A card moves as an AISystem card does:

| From | May move to | Refused |
|---|---|---|
| New | Drafting | Rejected, Awaiting approval, Approved |
| Rejected | Drafting, New | Awaiting approval, Approved |
| Drafting | Awaiting approval, New | Rejected, Approved |
| Awaiting approval | Approved, Rejected, Drafting, New | None |
| Approved | Awaiting approval, Drafting, New | Rejected |

A person asks for a phase by moving the card to Drafting: from New for the first, from Approved for the next, from Rejected to ask again. The hub makes two moves, and neither decides anything: Drafting to Awaiting approval when a draft is ready, and Approved to Awaiting approval when it takes back an approval that does not count. It does not move a card back to New. A card that is not enough to work on stays in Drafting with the list of what is missing, and a person moves it back (decided 26 November 2026).

Two differences from AISystem. Rejected is in the category Proposed, as the type on the board has it. And the hub has no move from Approved to New.

The steps, for the person who administers the process. They need `az login` on the tenant that owns the organization. Each command says first what it would do, and the check saves nothing.

1. See the starting point. It must say that 20 moves were tried and that every one is open:

```
python scripts/gatehouse_process/check_state_order.py --definition process/requirement.definition.json --before
```

   With no Requirement card on the board it ends with NOTHING TRIED, and shows nothing. With cards in some of the states it says how many moves it did not try.

2. Preview the four rules, then make them. The second command asks for a typed yes:

```
python scripts/gatehouse_process/ensure_aisystem.py --definition process/requirement.definition.json --state-order-only
python scripts/gatehouse_process/ensure_aisystem.py --definition process/requirement.definition.json --state-order-only --apply
```

3. Check. It must end with HELD:

```
python scripts/gatehouse_process/check_state_order.py --definition process/requirement.definition.json
```

   The check tries the moves of a state on a card that is in it, and says so when no card is. For all 20 moves it needs one Requirement card in each of the five states. The rules leave the way there open: New to Drafting, Drafting to Awaiting approval, and from there to Approved and to Rejected.
4. Who may decide: the same group as for AISystem, so the group is made once. Steps 2 and 3 of "Who may decide" above, with Requirement in the place of AISystem, then steps 4 and 5 with `--definition process/requirement.definition.json` added to the check.
5. Export the process (`export_process.py`). `tests/process/test_forebay_requirement_state_order.py` holds the export against the definition: the four rules of the order as the script makes them, one rule of the reviewers for the states a reviewer decides, and no other rule.

To take the rules away again, when the check ends with HARM. The check prints this command itself, with the definition in it:

```
python scripts/gatehouse_process/ensure_aisystem.py --definition process/requirement.definition.json --state-order-only --without-state-order --apply
```

Done on 27 November 2026 by Qussai, on his laptop: steps 1, 2, 3 and 5, and the group and the rule of step 4 in the portal. The board held one Requirement card, in New, so the check tried 4 of the 20 moves, and each was as the definition says. Not shown yet: the other 16 moves, which need a card in each of the other four states, and that a person outside the group is refused, which needs a card in Awaiting approval and a run with `--not-a-reviewer` while the group has no member. Both wait for the walk of gate 1 on the board (`archive/forebay/gate-1-build.md`, slice 11). Until the group has a member, nobody can move a Requirement card to Approved or Rejected.

## Finding

One work item for each finding of an assessment that needs a person: a requirement that is not met, partially met, or that could not be determined. It is a child of the AISystem card it is about, so the remediation of a finding has an owner and a state, and a reviewer has a place to give another result. A finding that is met or not applicable gets no work item: it stays in the card comment and in the evidence file.

| Field | Type | Notes |
|---|---|---|
| Gatehouse Result | Pick list | The result the assessment gave. The record of the run is what counts, not this field |
| Gatehouse Confidence | Text | high, medium or low |
| Gatehouse Instrument | Text | The policy instrument the requirement belongs to |
| Gatehouse Requirement | Text | The id of the requirement, with its version |
| Gatehouse Reviewed Result | Pick list | Set by a reviewer who decides that the result is another one. Empty when the reviewer agrees |
| Gatehouse Override Reason | Text, multiple lines | Why the reviewer gave another result. It is never sent to the AI |
| Gatehouse Run ID | Text | The run the finding belongs to. The engine field the AISystem card has too |
| Gatehouse Finding ID | Text | The id of the finding in the run record and the evidence file |

The two pick lists hold the five results of the engine: met, partially met, not met, not applicable, unable to determine. A test holds them against `src/Gatehouse.Core/Finding.cs`.

No field is required, so the hub can create a finding and a reviewer who agrees has nothing to fill in.

| State | Category | Meaning |
|---|---|---|
| New | Proposed | Nobody has started on it |
| In remediation | In progress | The owner is working on it |
| Resolved | Resolved | The owner says it is mended. The next assessment shows whether it is |
| Closed | Completed | Done |

The type has no order of states: remediation moves as the team works.

One rule about fields, under `rules` in the definition: when Gatehouse Reviewed Result has a value, Gatehouse Override Reason is required. So a reviewer cannot give another result without saying why. In the REST API that is the condition type `whenNot` on the field with an empty value, which reads "is not equal to nothing", and the action type `makeRequired`. The enumeration of the reference lists a condition `whenValueIsDefined` (Microsoft Learn, Processes, Rules, Add, api-version 7.1, read 11 November 2026), and the service does not know it when a rule is added: the second real apply, on 11 November 2026, stopped there with status 400 and "VS1640105: Unrecognized value". The first had shown that the service does not take a type with the dollar sign of the reference's sample. What the choice rests on: the service writes "has no value" as the condition `when` with an empty value (the sample answer of Rules, List in the same reference has it twice), and `whenNot` is one of the seven conditions Microsoft's Terraform provider for Azure DevOps takes for this door. The source of that provider names the five other conditions of the enumeration as not supported by the API, with the same error. `whenNot` with an empty value was seen nowhere before. Settled on 11 November 2026: the service took the rule, and the rule does what it should. `check_field_rules.py` asked the service itself, without saving (see below), and says HELD: a finding with no reviewed result is taken without a reason, and a finding with a reviewed result and no reason is not. The rule is a help on the form. The hub makes the same check itself when it reads a reviewed result.

The script names each rule it makes: "Gatehouse field rule: " and the name in the definition. It changes and removes only rules with that name. A definition that says nothing under `rules` leaves the rules about fields alone, so the AISystem type is not touched by this.

The hub makes these work items when an assessment ends, in the area of the card and assigned to the owner the card names, and closes the ones of an earlier assessment. When a person approves the card, the hub reads the reviewed results as they stood at the approval (`docs/spoke-design.md`, decision 27). A board without this type is assessed as before, and the card says that no finding is a work item.

## Run it

You need Python 3.12, the Azure CLI, and `az login` on the tenant that owns the organization. No token or password is stored anywhere.

```
python scripts/gatehouse_process/ensure_aisystem.py            # preview, changes nothing
python scripts/gatehouse_process/ensure_aisystem.py --apply    # shows the plan, asks for a typed yes
python scripts/gatehouse_process/export_process.py             # writes process/gatehouse-process.export.json
```

The script is safe to run again. After applying it runs a check pass and exits with an error if anything still differs.

To add or correct only the rules of the state order, so that nothing else of the type can change in that run:

```
python scripts/gatehouse_process/ensure_aisystem.py --state-order-only            # preview
python scripts/gatehouse_process/ensure_aisystem.py --state-order-only --apply    # asks for a typed yes
```

The Finding type, with the same script and its own definition:

```
python scripts/gatehouse_process/ensure_aisystem.py --definition process/finding.definition.json            # preview
python scripts/gatehouse_process/ensure_aisystem.py --definition process/finding.definition.json --apply    # asks for a typed yes
```

To see that the rules hold the order of the states, on the live board and without changing a card:

```
python scripts/gatehouse_process/check_state_order.py --before   # before the rules: every move is open
python scripts/gatehouse_process/check_state_order.py            # after: each move is as the definition says
```

For each state it takes one card that is in it and asks Azure DevOps to validate a move to each other state, without saving (`validateOnly`). It prints each answer beside what the definition says, says which states had no card to try, and reads every card again at the end: each must have the revision it had. It ends with HELD, NOT HELD, or HARM. HARM means a move that must stay open is refused, and the script then ends with the exit code 2. Then take the rules away at once:

```
python scripts/gatehouse_process/ensure_aisystem.py --state-order-only --without-state-order --apply
```

To see that the rule about fields does what it should, on the live board and without saving a work item:

```
python scripts/gatehouse_process/check_field_rules.py --definition process/finding.definition.json
```

For each rule it asks Azure DevOps to validate three new work items of the type, without saving (`validateOnly`; Microsoft Learn, Work Items - Create, api-version 7.1). One where the condition does not hold and the field is empty: it must be taken. One where the condition holds and the field is empty: it must be refused. One where the condition holds and the field has a value: it must be taken. A work item the hub makes is of the first kind, so the check shows that the rule does not stop the hub. The three together also tell the rule apart from another cause, which would refuse the third as well. At the end it counts the work items of the type again: there must be as many as before. It ends with HELD, with NOT HELD when the second is taken, or with HARM when the first or the third is refused. HARM means a work item the hub or a person must be able to save is stopped, and the script then ends with the exit code 2. Then take the rules about fields away, which leaves everything else of the type:

```
python scripts/gatehouse_process/ensure_aisystem.py --definition process/finding.definition.json --without-field-rules --apply
```

Seen at the first real run, on 11 November 2026: the service answers a work item that breaks the rule with status 400 when it only validates, and saves nothing. Its words: "TF401320: Rule Error for field Gatehouse Override Reason. Error code: Required, InvalidEmpty." It names the field by its display name. The REST reference names the switch and does not say what the answer is, so the script reads the status alone and prints the words of the service. It cuts them after 300 characters, so the end of that answer was not seen.

## Tests

```
python -m unittest discover -s tests/process -v
```

They run against a local fake of the Azure DevOps API. They check our logic: preview writes nothing, apply builds the type, a second run changes nothing, drift is repaired. They do not check Microsoft's real request shapes. That is why the first real run is a preview.

## Not covered

* The rules cannot tell the hub from a person. A rule on group membership takes one condition and one action, so it cannot be joined with "moved from" (Microsoft Learn, the same page). Who made a move is checked by the hub, from the card's own history. Who may decide is a rule on a group of reviewers, which a person makes in the portal ("Who may decide" above): it is in the definition and not yet on the live board.
* Read only rules on Approved By and Approved On. The export shows no rules on either type, so Requirement does not have them either. Decide for both types together.
* The Finding type is not on a backlog level, so it shows in queries and under Related Work of its card, not on a board.
* An extra pick list named `picklist_...` with the values 0 to 5 appears in the export. It is not ours. To check where it comes from, probably the Phase field.
* Board columns and the board query for blocked items.
