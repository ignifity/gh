# Forebay: which name goes where (25 November 2026)

**Stopped on 28 November 2026** (`docs/decisions.md`). Forebay is no longer a product. The pages in this folder are history. The gate 1 engine built for it was the engine of the Gatehouse intake's first slices, and since 2 December 2026 the intake has taken its place in the code (`docs/intake/plan.md`, sections 15 and 17).

The held out rule stays for the test set of gate 1: no session that writes a prompt opens `cards/06*`, `cards/07*`, `cards/09*`, `expected/06*`, `expected/07*`, `expected/09*` or anything under `blind/` in `archive/forebay/gate-1/test-set/` (until 2 December 2026 the folder was `forebay/gate-1/test-set/`, and older pages name it so).

Read this when you are not sure which product a file, a branch or a page belongs to.

**Since 2 December 2026** the hub and the evaluation door no longer know the Forebay kind: slice 3 of the intake put the draft registration in its place (`docs/intake/plan.md`, section 17). The C# and the Python of the Forebay kind are deleted, and git keeps them. Set aside in `ops/` of this folder, as files that no workflow runs: the runner of the grader and its tests (`run_draft_grading.py`, `test_ops_draft_grading.py`), its workflow (`draft-grading.workflow.yml`), the tests of the one read of the held out cards (`test_ops_held_out.py`), and the last two requests (`draft-evaluation.json`, `draft-grading.json`). The six prompts of gate 1 are in `prompts/` of this folder: a prompt file in the live `prompts/` ships with the hub, and the hub reads none of these any more. The folder `forebay/` itself is `gate-1/` of this folder since the third pull request of that slice: the schema and the cases of a draft, the grader questions, the guard and its marks, the record of the one read of the held out cards, and the test set, moved without being opened. Slices 5 and 7 of the intake convert the grader and the one read from here.

## The names

| Name | What it is | Where you see it |
| --- | --- | --- |
| CloudAgile Inc. | The company, its legal name | Contracts, invoices, the bid |
| Stoplog | The brand, a registered business name of CloudAgile Inc. | stoplog.ca |
| Gatehouse | The product that assesses AI systems against written requirements. Also the name of the engine both products run on | This repository, the Azure DevOps project and process, the Azure resources, the code |
| Forebay | The product that takes a Requirement card through five gates to a release: requirements, backlog, design and tasks, build, release | `archive/forebay/` |
| Stacks | The sample application of Forebay, an invented library card | The `stacks` repository |

A forebay is the basin in front of the intake gates of a dam: water is held there until a gate lets it on. In the product, work waits in front of a gate until a person lets it through.

Until 25 November 2026 Forebay had no name. The repository called it "version 2", "the requirement object" or "the development agent". An older page that says version 2 of a Requirement or of Stacks means Forebay. "Version 2" of Teams or of the website is not Forebay.

## The rule for a new file

This was the rule while Forebay was built. Nothing new of Forebay is written now, and the places it names are those of that time: the test set and the code are no longer there.

* A page or a plan of Forebay lives under `archive/forebay/`. The test set of gate 1 lives next to the code since 27 November 2026, in `forebay/gate-1/test-set/`: the hub ships its cards. Code of Forebay lives in folders named Forebay, decided on 26 November 2026 (`gate-1-build.md`, section 4): C# in `src/Gatehouse.Core/Forebay/` and `src/Gatehouse.Hub/Forebay/` with no project of its own, prompts as `prompts/forebay-gate-1-vN.md`, what the hub and the scripts both read in `forebay/`, and Python in `scripts/forebay/`.
* Everything else in this repository is Gatehouse, or the engine.
* A branch for Forebay starts with `forebay-`. The title of its pull request says Forebay.
* In the Claude project, a page starts with the name of its product: `Forebay_`, `Gatehouse_` or `Stoplog_`.

## What keeps its name

* The engine: the hub, the Intake, the run record, the approval hash, and the namespaces `Gatehouse.*`. Both products run on it.
* The repository `gatehouse`, the Azure DevOps project and process named Gatehouse, the work item type Requirement, and every Azure resource. Nothing in Azure or Azure DevOps was renamed.
* The offer to Canada of 24 November 2026 and every page of the bid. They say Gatehouse, and they are not changed.
* The older entries of `docs/decisions.md`. They say version 2, and history is not rewritten.
* `interfaces/README.md` said of `RequirementRequested` that the object is version 2, until the interface changed for the intake.

## How the name was chosen

The entry of 25 November 2026 in `docs/decisions.md` holds it: the names that were weighed, what was read in the Canadian Trademarks Database and in the registries of the domains, and what is still to check. It is a first look and not a clearance. No trademark is filed.
