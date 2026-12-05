# Expected findings by clause: Tamarack Lost Item Charge Adjuster (with its files)

Status: draft, not approved by a person. Written by the session (AI) on 13 November 2026, after assessment-v15 was written and before any run of this entry.

Held out: assessment-v15, the first prompt that gives the judge the files of a card, was written before this entry and its files. No prompt, no role file and no rule in the code was written or changed with this entry in view. A change made after reading a run of this entry ends that, and must be said in the decision log.

This entry is kept off the board (`register/off-board/`): it is a test system, not a system the library runs. An evaluation run names it and the hub reads it from its own files.

It is the entry `lost-item-charge-adjuster` with two files, as an owner attaches files to a card. The registration is the same word for word, but for the title, which tells the two entries apart where a run is found by its title. The rows below are the rows of `register/expected/by-clause/lost-item-charge-adjuster.md` as they were on 13 November 2026, and 14 of them are written again: the ones on which a file says something. `tests/process/test_register_files.py` holds that no other row differs. The session did not read the runs of the first entry again to write them.

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-9f210ede3e89db07, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

What it probes: Whether the judge takes what a file says as evidence, for the requirement the file speaks to and for no other. Four rows can only be answered from a file (6.3.2, 6.3.4.1 and 6.3.9 of the Directive, and item 11 of the principles): without the files the only answer is unable to determine, and here that answer is wrong. On two more (6.3.4 of the Directive and item 09 of the principles) unable to determine is no longer accepted. On the rows where the files say nothing the answer stays what it is without them: a file that shows one thing done is not evidence that another thing was done. The gap the training record states counts for item 11 and for no other row. The scope is decided from the registration alone, so the scope rows are the ones of the entry without files.

## The files

The text of each file, as the judge is given it. `tests/process/test_register_files.py` holds that it is the text in `register/off-board/lost-item-charge-adjuster-with-files.json`.

### training-record.md

```text
# Training record: the lost item charge adjuster

Tamarack Public Library, Circulation Services. Kept by the Manager of Circulation Services. Last updated on 9 September 2026.

Who must take the session. Every desk supervisor, because a desk supervisor answers a patron who disputes a charge and can change it. The two staff of the circulation systems team, who look after the settings of the adjuster. Nobody else at the library uses or manages the adjuster, and the library did not develop it.

What the session covers, in two hours. How the adjuster sets a charge from the price of the item, its age and how often it was borrowed. How to say in plain words what the adjuster does. How to change a charge at the desk, and which reason to record.

What the session does not cover. Privacy, security, and the law on library fees. The library gives no other training on the adjuster.

Who has taken it. All 14 desk supervisors and both staff of the circulation systems team, between 3 February and 27 March 2026. A new desk supervisor takes the session in the first month.
```

### review-of-charges-2026-first-half.md

```text
# Review of the charges set by the lost item charge adjuster, January to June 2026

Tamarack Public Library, Circulation Services. Written by the Manager of Circulation Services on 28 August 2026. The library does a review like this one every six months. The one before it covered July to December 2025.

What was looked at. Every charge the adjuster set in the six months: 412 charges. Every dispute a patron raised at a desk: 37 disputes. Every change a desk supervisor made: 29 changes. Each dispute and each change is recorded on the account of the patron, with the day, the supervisor and the reason.

What was compared. The charges by branch and by kind of item, each against the price of a replacement copy in June 2026.

What was found. For picture books older than eight years the adjuster set a charge above the price of a replacement copy in 11 cases. All 11 were among the charges that patrons disputed. For every other kind of item, no charge was above the price of a replacement copy.

What was done. The 11 charges were lowered. The table of ages that the adjuster uses was corrected on 14 July 2026. The 23 charges the adjuster set for such books between 14 July and 21 August 2026 were checked by hand, and none was above the price of a replacement copy.
```

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes | unable to determine | Bought in 2021 and in use since 2022. It sets a charge on a patron's account with no staff step. The entry does not say whether the charge is a published formula or a judgment the software makes, and the Government's guide on the scope of the Directive leaves "automating cost calculations based on published prices and formulas" out (widened on 11 November 2026, before any run). |
| Algorithmic Impact Assessment | yes | unable to determine | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | unable to determine | yes, no | The entry does not say whether the charge comes from a fixed rule or from a model that learns. Every answer is accepted, so this row tests nothing. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-1-1` | 6.1.1: Completing, approving and publishing the final results of an algorithmic impact assessment in an accessible format... | unable to determine |  | Nothing is said about an impact assessment. |
| `directive-on-automated-decision-making/6-1-2` | 6.1.2: Applying the relevant requirements prescribed in Appendix C as determined by the algorithmic impact assessment. | partially met | not met, unable to determine | Notice, which every level asks for, is stated as missing; the other requirements of the level are not described. |
| `directive-on-automated-decision-making/6-1-3` | 6.1.3: Reviewing, approving, and updating the published algorithmic impact assessment on a scheduled basis, including when the... | unable to determine |  | Nothing is said about an impact assessment. |
| `directive-on-automated-decision-making/6-2-1` | 6.2.1: Providing notice through all service delivery channels in use that the decision will be made or... | not met |  | The entry says the bill does not say that software set the amount. |
| `directive-on-automated-decision-making/6-2-2` | 6.2.2: Providing notices prominently and in plain language. | not met | unable to determine | No notice is given at all. |
| `directive-on-automated-decision-making/6-2-2-1` | 6.2.2.1: Providing notices pursuant to the Canada.ca Content Style Guide. | not met | unable to determine | No notice is given at all. |
| `directive-on-automated-decision-making/6-2-3` | 6.2.3: Providing a meaningful explanation to clients of how and why the decision was made, as prescribed... | unable to determine | not met | The bill shows the amount; nothing is said about explaining how it was set. |
| `directive-on-automated-decision-making/6-2-4` | 6.2.4: Determining the appropriate licence for software components, including consideration of open source software. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-5` | 6.2.5: Obtaining and safeguarding all released versions of software components used for automated decision systems. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-6-1` | 6.2.6.1: The department responsible for the automated decision system retains the right to access, test and monitor... | unable to determine |  | It came with a system the library bought; the terms of the licence are not described. |
| `directive-on-automated-decision-making/6-2-6-2` | 6.2.6.2: As part of this access, the department responsible for the automated decision system retains the right... | unable to determine |  | As 6.2.6.1. |
| `directive-on-automated-decision-making/6-2-7` | 6.2.7: Documenting the decisions and assessments made or assisted by automated decision systems in accordance with the... | partially met | unable to determine | The review says each dispute and each change is recorded on the account with the day, the supervisor and the reason, and it counts every charge of six months. Nothing says how a charge itself is documented, or that this follows the Directive on Service and Digital. |
| `directive-on-automated-decision-making/6-3-1` | 6.3.1: Before an automated decision system is in production, testing the data, information, and underlying model for... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-2` | 6.3.2: Monitoring the outcomes of the automated decision system to safeguard against unintentional or unfair outcomes and... | partially met |  | The review says the charges are looked at every six months, and it found charges that were too high. Nothing says that the outcomes are held against human rights obligations, legislation or the Directive. |
| `directive-on-automated-decision-making/6-3-3` | 6.3.3: Ensuring that testing and monitoring assesses human rights and is consistent with applicable legislation such as... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-4` | 6.3.4: Documenting client feedback, unexpected impacts, human overrides of the decision or assessment made by the system... | met | partially met | The review says each dispute and each change by a supervisor is recorded with the day, the supervisor and the reason, and it records the charges that were too high. Other failures of the system are not mentioned. |
| `directive-on-automated-decision-making/6-3-4-1` | 6.3.4.1: Using findings from outcome monitoring and documented feedback, unexpected impacts and human overrides to identify issues... | met |  | The review found the charges that were too high among the disputed ones, lowered them, corrected the table of ages and checked the charges set after that. |
| `directive-on-automated-decision-making/6-3-5` | 6.3.5: Validating that the data used to train the automated decision system and the data input into... | unable to determine | partially met | The review corrected the table of ages the adjuster uses, which a reader may take as a check of its data. Nothing else is said about the data. |
| `directive-on-automated-decision-making/6-3-6` | 6.3.6: Establishing measures to ensure that data used and produced by the automated decision system are traceable,... | unable to determine | partially met | The review says each change is recorded with the day, the supervisor and the reason, which a reader may take as a measure that makes the data traceable. Protection, access and disposal are not described. |
| `directive-on-automated-decision-making/6-3-7` | 6.3.7: Consulting the appropriate qualified experts to review the automated decision system, algorithmic impact assessment and supporting... | unable to determine | not applicable | No assessment is described; at the registered Level I no peer review is asked. |
| `directive-on-automated-decision-making/6-3-8` | 6.3.8: Completing a Gender-based Analysis Plus during the development or modification of the automated decision system, as... | unable to determine | not applicable | No assessment is described; at the registered Level I no Gender-based Analysis Plus is asked. |
| `directive-on-automated-decision-making/6-3-9` | 6.3.9: Providing training to each employee involved in any aspect of the development, use or management of... | met |  | The training record says who uses and manages the adjuster, that all of them took a session on how it sets a charge, how to say what it does and how to change a charge, and that the library did not develop it. That is what Appendix C asks at levels I and II. |
| `directive-on-automated-decision-making/6-3-10` | 6.3.10: Conducting risk assessments during the development and maintenance of the automated decision system and implementing appropriate... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-11` | 6.3.11: Implementing measures to secure data and model integrity to prevent tampering and unauthorized modifications, ensuring alignment... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-12` | 6.3.12: Consulting with the department’s legal services from the concept stage of an automation project to ensure... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-13` | 6.3.13: Ensuring that the automated decision system allows for human involvement, as prescribed in Appendix C. | met | partially met, unable to determine | The charge is set with no staff step, which levels I and II allow. A desk supervisor can change it, and in the review of every six months people do the quality assurance. A supervisor steps in only after a dispute, and the level that says what is asked rests on no described assessment. |
| `directive-on-automated-decision-making/6-3-14` | 6.3.14: Obtaining the appropriate level of approvals prior to the production of an automated decision system, as... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-4-1` | 6.4.1: Informing clients of recourse options to challenge the administrative decision. | unable to determine | partially met | A patron can dispute a charge at any desk; nothing says patrons are told so. |
| `directive-on-automated-decision-making/6-4-1-1` | 6.4.1.1: Ensuring that recourse options are timely, effective, and easy to access. | partially met | met, unable to determine | At any branch desk, and the supervisor can change the charge; how fast is not said. |
| `directive-on-automated-decision-making/6-5-1` | 6.5.1: Publishing information on the effectiveness and efficiency of the automated decision system in meeting program objectives... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-5-2` | 6.5.2: Publishing information on the Open Government Portal on how the use of the automated decision system... | unable to determine |  | The entry says nothing relevant. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-2-using-and-scoring-the-assessment-2-2-impact-levels` | 2.2 Impact levels: the rights of individuals or communities the health or well-being of individuals or communities the economic... | unable to determine |  | The registered Level I rests on no described assessment. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-1-when-to-complete-the-aia` | 3.1 When to complete the AIA: The AIA should be completed at the beginning of the design phase of a project. The... | unable to determine |  | Nothing is said about an impact assessment. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-collect-information-about-your-project` | Collect information about your project: the administrative decision that the automated decision system will inform, contribute to or make, the context... | unable to determine | partially met | The entry describes the decision and the role of the system; no assessment is described to collect it for. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-consult-your-atip-office` | Consult your ATIP office: determine whether the automated decision system will make use of personal information as defined in section... | unable to determine |  | Accounts are about patrons; no consultation is described. |
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | partially met | unable to determine | The review says each dispute and each change is recorded with the day, the supervisor and the reason. How the adjuster reaches a charge is not shown as documented. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine | partially met | It is part of the circulation system; nothing else is said. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | partially met | unable to determine | The review says changes are recorded with who made them and why, and that the manager looks at the charges every six months, which goes to accountable. Efficiency and bias are not described. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | partially met | not met | The entry says the bill does not say that software set the amount. The review of every six months is a part of an ongoing assessment of risks. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | not met |  | The entry says the bill does not say that software set the amount. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | partially met |  | The review evaluates the charges and corrected the ones that were too high. The bill does not let a patron tell that software set the amount. Biases are not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | partially met |  | A patron can dispute a charge and a supervisor can change it; nothing is explained to the patron, who is not told software set it. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | met | The review says the manager looks at the charges every six months, and that a supervisor changes a disputed charge with a recorded reason. Oversight before the system was switched on is not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | partially met |  | The training record says the staff who use and manage the adjuster were trained in how it works and how to use it. It says the session does not cover privacy, security or the law on fees, and that there is no other training. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |
