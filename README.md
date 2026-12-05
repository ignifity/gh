# Gatehouse

Gatehouse takes a registered object in Azure DevOps through gated phases, on Microsoft only, with a human gate between every phase. AI agents draft; people approve; everything is traceable: what the agent read, what it wrote, who approved, on the exact content they saw.

The first object is an AI system assessment, for the Shared Services Canada challenge through Innovative Solutions Canada (closes 8 December 2026, 14:00 Eastern). Gatehouse is the one product of this repository. Forebay, a second product for software requirements, stopped on 28 November 2026, and its pages are in `archive/forebay/`. Its gate 1 engine is reused by the Gatehouse intake, which drafts an AISystem registration from a rough source for the owner to approve.

One sentence for a client: "Your Azure DevOps already holds the work. Gatehouse adds the agents that do the drafting and the gates that keep people in charge."

## Documents

* [Gatehouse in plain words](docs/Gatehouse_in_plain_words.md), start here
* [The plan to 22 December](docs/plan.md)
* [Solicitation facts](docs/solicitation.md) and [proposal plan](docs/proposal.md)
* [Charter](docs/Gatehouse_charter_and_plan.md)
* [Architecture](docs/Gatehouse_architecture.md) and [identity](docs/architecture-identity.md)
* [AI-500 coverage](docs/ai500-coverage.md)
* [The plan of the intake](docs/intake/plan.md)
* [Forebay, stopped on 28 November 2026](archive/forebay/README.md)
* [Foundation deploy guide](infra/deploy.md)
* [Decision log](docs/decisions.md)
* [Week 0 close out](docs/Week0_closeout.md)

## Status

5 November 2026: the pipeline runs end to end on a real card and the audit timeline is live, one entry per event, zero dead letters. The knowledge base is filled: the five Government of Canada instruments indexed into 136 published requirements with a stamped snapshot, on PostgreSQL with Entra only sign in. Three invented AI systems are registered as cards 4, 5 and 6, with their expected findings written down in `register/expected/` for grading. A merge to main deploys the hub and the Intake code itself (GitHub Actions, workload identity federation, no secrets).

Next: the assessment spoke, one finding per requirement with evidence, confidence and citation, graded against the written answers; card 4 must be caught contradicting itself. Proposal side: solicitation read in full, eligibility settled, scoring plan in `docs/proposal.md`, enquiry to the contracting authority goes out this week.

Owner: Qussai Khader, CloudAgile Inc.
