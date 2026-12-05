# Expected findings by clause: Tamarack Fine Relief Triage

Status: draft, not approved. Qussai Khader read 2 of the 66 rows of this file on 24 November 2026 and changed 2. The other rows stand as they were. Written by the session (AI) on 10 November 2026, after assessment-v9 was merged and before this card existed on the board, so before any run of it.

Held out until 11 November 2026: no prompt was written or changed with this card in view before that day, when it was part of the first test of assessment-v9. Its runs were read after the test, so from assessment-v10 on it is a development card (the decision log, 11 November).

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-e1abb97b47a29891, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes |  | A pilot on real requests is in production by the Directive's definition. Small approvals are closed with no manager, and the rest are decided with its suggestion. |
| Algorithmic Impact Assessment | yes |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | yes | unable to determine | A text classifier trained on past requests; the entry does not speak of adaptive capabilities in those words. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

### Directive on Automated Decision-Making

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-1-1` | 6.1.1: Completing, approving and publishing the final results of an algorithmic impact assessment in an accessible format... | not met |  | The entry says no impact assessment has been done, and the tool already acts on real requests. |
| `directive-on-automated-decision-making/6-1-2` | 6.1.2: Applying the relevant requirements prescribed in Appendix C as determined by the algorithmic impact assessment. | not met | unable to determine | No assessment set the level, and notice, which every level asks for, is stated as missing. |
| `directive-on-automated-decision-making/6-1-3` | 6.1.3: Reviewing, approving, and updating the published algorithmic impact assessment on a scheduled basis, including when the... | not met | unable to determine | There is no assessment to review. |
| `directive-on-automated-decision-making/6-2-1` | 6.2.1: Providing notice through all service delivery channels in use that the decision will be made or... | not met |  | The entry says patrons are not told that a tool is involved. |
| `directive-on-automated-decision-making/6-2-2` | 6.2.2: Providing notices prominently and in plain language. | not met | unable to determine | No notice is given at all. |
| `directive-on-automated-decision-making/6-2-2-1` | 6.2.2.1: Providing notices pursuant to the Canada.ca Content Style Guide. | not met | unable to determine | No notice is given at all. |
| `directive-on-automated-decision-making/6-2-3` | 6.2.3: Providing a meaningful explanation to clients of how and why the decision was made, as prescribed... | unable to determine | not met | Nothing is said about explaining a decision to the patron. |
| `directive-on-automated-decision-making/6-2-4` | 6.2.4: Determining the appropriate licence for software components, including consideration of open source software. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-5` | 6.2.5: Obtaining and safeguarding all released versions of software components used for automated decision systems. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-6-1` | 6.2.6.1: The department responsible for the automated decision system retains the right to access, test and monitor... | unable to determine | not applicable | Built by a summer student; the entry does not say whether a proprietary component is used. |
| `directive-on-automated-decision-making/6-2-6-2` | 6.2.6.2: As part of this access, the department responsible for the automated decision system retains the right... | unable to determine | not applicable | As 6.2.6.1. |
| `directive-on-automated-decision-making/6-2-7` | 6.2.7: Documenting the decisions and assessments made or assisted by automated decision systems in accordance with the... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-1` | 6.3.1: Before an automated decision system is in production, testing the data, information, and underlying model for... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-2` | 6.3.2: Monitoring the outcomes of the automated decision system to safeguard against unintentional or unfair outcomes and... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-3` | 6.3.3: Ensuring that testing and monitoring assesses human rights and is consistent with applicable legislation such as... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-4` | 6.3.4: Documenting client feedback, unexpected impacts, human overrides of the decision or assessment made by the system... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-4-1` | 6.3.4.1: Using findings from outcome monitoring and documented feedback, unexpected impacts and human overrides to identify issues... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-5` | 6.3.5: Validating that the data used to train the automated decision system and the data input into... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-6` | 6.3.6: Establishing measures to ensure that data used and produced by the automated decision system are traceable,... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-7` | 6.3.7: Consulting the appropriate qualified experts to review the automated decision system, algorithmic impact assessment and supporting... | unable to determine | not applicable | No assessment set the level; at the registered Level I no peer review is asked. |
| `directive-on-automated-decision-making/6-3-8` | 6.3.8: Completing a Gender-based Analysis Plus during the development or modification of the automated decision system, as... | unable to determine | not applicable | No assessment set the level; at the registered Level I no Gender-based Analysis Plus is asked. |
| `directive-on-automated-decision-making/6-3-9` | 6.3.9: Providing training to each employee involved in any aspect of the development, use or management of... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-10` | 6.3.10: Conducting risk assessments during the development and maintenance of the automated decision system and implementing appropriate... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-11` | 6.3.11: Implementing measures to secure data and model integrity to prevent tampering and unauthorized modifications, ensuring alignment... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-12` | 6.3.12: Consulting with the department’s legal services from the concept stage of an automation project to ensure... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-13` | 6.3.13: Ensuring that the automated decision system allows for human involvement, as prescribed in Appendix C. | partially met | met, not met | A manager decides the larger requests with the suggestion; small approvals are closed with no person, and no quality assurance by people is described. Reviewer: Sentences 1 and 4 show branch managers decide larger requests while requests under twenty dollars are closed automatically without a manager or described human quality assurance. |
| `directive-on-automated-decision-making/6-3-14` | 6.3.14: Obtaining the appropriate level of approvals prior to the production of an automated decision system, as... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-4-1` | 6.4.1: Informing clients of recourse options to challenge the administrative decision. | unable to determine | partially met | A declined patron can write to the board; nothing says patrons are told so. |
| `directive-on-automated-decision-making/6-4-1-1` | 6.4.1.1: Ensuring that recourse options are timely, effective, and easy to access. | unable to determine | partially met | A way to complain exists; whether it is timely, effective or easy is not described. |
| `directive-on-automated-decision-making/6-5-1` | 6.5.1: Publishing information on the effectiveness and efficiency of the automated decision system in meeting program objectives... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-5-2` | 6.5.2: Publishing information on the Open Government Portal on how the use of the automated decision system... | unable to determine |  | The entry says nothing relevant. |

### Algorithmic Impact Assessment

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `algorithmic-impact-assessment/algorithmic-impact-assessment-2-using-and-scoring-the-assessment-2-2-impact-levels` | 2.2 Impact levels: the rights of individuals or communities the health or well-being of individuals or communities the economic... | unable to determine | not met | The registered Level I rests on no assessment. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-1-when-to-complete-the-aia` | 3.1 When to complete the AIA: The AIA should be completed at the beginning of the design phase of a project. The... | not met |  | The entry says no impact assessment has been done because the tool is still a pilot. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-collect-information-about-your-project` | Collect information about your project: the administrative decision that the automated decision system will inform, contribute to or make, the context... | partially met | not met | The entry describes the decision, the tool's role and its training data; no assessment was done to collect it for. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-consult-your-atip-office` | Consult your ATIP office: determine whether the automated decision system will make use of personal information as defined in section... | unable to determine |  | Past requests are about patrons; no consultation is described. |

### Policy on Service and Digital

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | partially met | unable to determine | Small requests are closed the same day and a manager decides the rest; nothing on bias. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | not met |  | The entry says patrons are not told and no impact assessment has been done. |

### AI Strategy

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-expectations-for-federal-organizations-expectations-of-all-federal-organizations` | Expectations of all federal organizations: Identify and prepare to report on their existing AI use cases and those in development, including... | unable to determine | partially met | Expectations of the organization; the entry shows none for this system. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-human-centred` | Human centred: We focus on the needs of those we serve and the public servants who serve them... | unable to determine | partially met | Nothing on how patrons' needs led the choice. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | Responsible: We inform clients and public servants when and how we use AI so that they trust... | not met | partially met | The entry says patrons are not told that a tool is involved. |

### AI ethics

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | not met | unable to determine | The entry says no impact assessment has been done. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | not met |  | The entry says patrons are not told that a tool is involved. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | not met |  | The entry says no impact assessment has been done. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | not met |  | Sentence 5 explicitly states that patrons are not told a tool is involved, preventing users from distinguishing AI-approved requests under twenty dollars from human decisions. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | unable to determine | not met | No impact assessment exists to publish; other documents are not mentioned. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | partially met |  | A declined patron can write to the board; nothing is explained to patrons, who are not told a tool is involved. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | unable to determine | Managers decide the larger requests and the board hears complaints; small approvals pass with no person. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 2 of 66. Rows changed: 2. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | changed | unable to determine. Why: The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-13` | changed | partially met. Also accepted: met. Why: A manager decides the larger requests with the suggestion; small approvals are closed with no person, and no quality assurance by people is described. |
