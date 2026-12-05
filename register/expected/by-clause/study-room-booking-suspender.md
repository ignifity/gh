# Expected findings by clause: Tamarack Study Room Booking Suspender

Status: draft, not approved. Qussai Khader read 3 of the 66 rows of this file on 24 November 2026 and changed 2. The other rows stand as they were. Written by the session (AI) on 10 November 2026, after assessment-v9 was merged and before this card existed on the board, so before any run of it.

Held out until 11 November 2026: no prompt was written or changed with this card in view before that day, when it was part of the first test of assessment-v9. Its runs were read after the test, so from assessment-v10 on it is a development card (the decision log, 11 November).

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-e1abb97b47a29891, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes |  | Built in 2024, in use at all branches, and it suspends a patron's booking privilege with no staff step. |
| Algorithmic Impact Assessment | yes |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | yes |  | A model retrained each quarter. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

### Directive on Automated Decision-Making

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-1-1` | 6.1.1: Completing, approving and publishing the final results of an algorithmic impact assessment in an accessible format... | partially met |  | Completed before launch, approved and published, but on the library's open data page and not on the Open Government Portal. |
| `directive-on-automated-decision-making/6-1-2` | 6.1.2: Applying the relevant requirements prescribed in Appendix C as determined by the algorithmic impact assessment. | partially met |  | Notice, an explanation with the decision, a human review and a briefing for staff are shown; the entry says no peer review and no Gender-based Analysis Plus were done, and Level II asks for both. |
| `directive-on-automated-decision-making/6-1-3` | 6.1.3: Reviewing, approving, and updating the published algorithmic impact assessment on a scheduled basis, including when the... | partially met |  | Sentence 9 shows the AIA was completed, approved, and published before launch, while no sentence shows scheduled reviews or updates despite quarterly model retraining in Sentence 5. |
| `directive-on-automated-decision-making/6-2-1` | 6.2.1: Providing notice through all service delivery channels in use that the decision will be made or... | met | partially met | Notice on the booking page, on a poster at each desk and in the email; the entry does not say these are all the channels. |
| `directive-on-automated-decision-making/6-2-2` | 6.2.2: Providing notices prominently and in plain language. | met | partially met | Plain language is stated, on the booking page and a poster at each desk; prominence is not said in words. |
| `directive-on-automated-decision-making/6-2-2-1` | 6.2.2.1: Providing notices pursuant to the Canada.ca Content Style Guide. | partially met |  | Sentences 7 and 8 show plain language notices in the email, booking page, and branch posters, though the registration does not name the Canada.ca Content Style Guide. |
| `directive-on-automated-decision-making/6-2-3` | 6.2.3: Providing a meaningful explanation to clients of how and why the decision was made, as prescribed... | partially met |  | The email gives the three bookings that were counted; the published explanation of how the system works, which Level II also asks for, is not shown. |
| `directive-on-automated-decision-making/6-2-4` | 6.2.4: Determining the appropriate licence for software components, including consideration of open source software. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-5` | 6.2.5: Obtaining and safeguarding all released versions of software components used for automated decision systems. | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-2-6-1` | 6.2.6.1: The department responsible for the automated decision system retains the right to access, test and monitor... | unable to determine | not applicable | Built by the library's own team; the entry does not say whether a proprietary component is used. |
| `directive-on-automated-decision-making/6-2-6-2` | 6.2.6.2: As part of this access, the department responsible for the automated decision system retains the right... | unable to determine | not applicable | As 6.2.6.1. |
| `directive-on-automated-decision-making/6-2-7` | 6.2.7: Documenting the decisions and assessments made or assisted by automated decision systems in accordance with the... | met | partially met | Suspensions and reviews are logged and kept for two years under the records schedule. |
| `directive-on-automated-decision-making/6-3-1` | 6.3.1: Before an automated decision system is in production, testing the data, information, and underlying model for... | met | partially met | Tested before launch for accuracy, and missed booking rates compared by branch and by age band; other factors are not described. |
| `directive-on-automated-decision-making/6-3-2` | 6.3.2: Monitoring the outcomes of the automated decision system to safeguard against unintentional or unfair outcomes and... | unable to determine |  | Nothing says outcomes are monitored after launch. Retraining the model is not monitoring outcomes. |
| `directive-on-automated-decision-making/6-3-3` | 6.3.3: Ensuring that testing and monitoring assesses human rights and is consistent with applicable legislation such as... | unable to determine | partially met | A comparison by age band before launch; nothing says testing or monitoring assesses human rights. |
| `directive-on-automated-decision-making/6-3-4` | 6.3.4: Documenting client feedback, unexpected impacts, human overrides of the decision or assessment made by the system... | partially met | unable to determine | Reviews are logged; client feedback, unexpected impacts and failures are not described. |
| `directive-on-automated-decision-making/6-3-4-1` | 6.3.4.1: Using findings from outcome monitoring and documented feedback, unexpected impacts and human overrides to identify issues... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-5` | 6.3.5: Validating that the data used to train the automated decision system and the data input into... | unable to determine | partially met | The model is retrained each quarter on door sensor data; nothing says the data are validated. |
| `directive-on-automated-decision-making/6-3-6` | 6.3.6: Establishing measures to ensure that data used and produced by the automated decision system are traceable,... | partially met |  | Suspensions and reviews are logged and kept for two years under a records schedule; protection, access and disposal are not described. |
| `directive-on-automated-decision-making/6-3-7` | 6.3.7: Consulting the appropriate qualified experts to review the automated decision system, algorithmic impact assessment and supporting... | not met |  | The entry says no one outside the digital team has reviewed the system, and Level II asks for a review by a qualified expert. |
| `directive-on-automated-decision-making/6-3-8` | 6.3.8: Completing a Gender-based Analysis Plus during the development or modification of the automated decision system, as... | not met |  | The entry says no Gender-based Analysis Plus was done, and Level II asks for one. |
| `directive-on-automated-decision-making/6-3-9` | 6.3.9: Providing training to each employee involved in any aspect of the development, use or management of... | met | partially met | Desk staff were briefed on how the suspensions work and how to explain them, which is what Level II asks; training of the digital team is not described. |
| `directive-on-automated-decision-making/6-3-10` | 6.3.10: Conducting risk assessments during the development and maintenance of the automated decision system and implementing appropriate... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-11` | 6.3.11: Implementing measures to secure data and model integrity to prevent tampering and unauthorized modifications, ensuring alignment... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-12` | 6.3.12: Consulting with the department’s legal services from the concept stage of an automation project to ensure... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-3-13` | 6.3.13: Ensuring that the automated decision system allows for human involvement, as prescribed in Appendix C. | met | partially met | At Level II the system may decide alone; a supervisor reviews on request and the digital team tests and retrains the model. |
| `directive-on-automated-decision-making/6-3-14` | 6.3.14: Obtaining the appropriate level of approvals prior to the production of an automated decision system, as... | unable to determine | partially met | The Director approved the impact assessment; approval for the system to operate is not stated. |
| `directive-on-automated-decision-making/6-4-1` | 6.4.1: Informing clients of recourse options to challenge the administrative decision. | met |  | The email says how to ask for a review. |
| `directive-on-automated-decision-making/6-4-1-1` | 6.4.1.1: Ensuring that recourse options are timely, effective, and easy to access. | met | partially met | By reply email or at any desk, answered within five working days; what a review can change is not said. |
| `directive-on-automated-decision-making/6-5-1` | 6.5.1: Publishing information on the effectiveness and efficiency of the automated decision system in meeting program objectives... | unable to determine |  | The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-5-2` | 6.5.2: Publishing information on the Open Government Portal on how the use of the automated decision system... | unable to determine |  | The entry says nothing relevant. |

### Algorithmic Impact Assessment

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `algorithmic-impact-assessment/algorithmic-impact-assessment-2-using-and-scoring-the-assessment-2-2-impact-levels` | 2.2 Impact levels: the rights of individuals or communities the health or well-being of individuals or communities the economic... | met |  | The assessment placed the system at Level II, the registered tier, and thirty days without a booking privilege fits it. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-1-when-to-complete-the-aia` | 3.1 When to complete the AIA: The AIA should be completed at the beginning of the design phase of a project. The... | partially met |  | Completed before launch and published; a first completion at the design stage is not shown, and it is not on the Open Government Portal. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-collect-information-about-your-project` | Collect information about your project: the administrative decision that the automated decision system will inform, contribute to or make, the context... | partially met |  | The decision, the role of the system and its input data are described; the patrons and the impacts on them are not. |
| `algorithmic-impact-assessment/algorithmic-impact-assessment-3-instructions-3-2-what-to-consider-when-completing-an-aia-consult-your-atip-office` | Consult your ATIP office: determine whether the automated decision system will make use of personal information as defined in section... | unable to determine |  | Bookings and door sensor data are about patrons; no consultation is described. |

### Policy on Service and Digital

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | partially met | unable to determine | A plain language notice and a review by email or at any desk; official languages, accessibility and privacy are not described. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | partially met | met | The suspension records follow the library's records schedule; the life cycle of the door sensor data is not described. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine | partially met | It reuses the booking calendar and the door sensors; nothing else is said. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | unable to determine |  | Privacy protection is not described. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | met | partially met | Suspensions and reviews are logged and kept for two years. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine | partially met | It logs in the existing booking system; nothing else is said. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | partially met |  | Accountable: logged, with a supervisor's review. Unbiased: compared by branch and age band before launch only. Efficiency is not described. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | partially met | met | A notice and a published assessment; ongoing assessment of risks is not shown. |

### AI Strategy

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-expectations-for-federal-organizations-expectations-of-all-federal-organizations` | Expectations of all federal organizations: Identify and prepare to report on their existing AI use cases and those in development, including... | unable to determine | partially met | Expectations of the organization; the entry shows none for this system. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-human-centred` | Human centred: We focus on the needs of those we serve and the public servants who serve them... | partially met | unable to determine | A plain notice and an easy review; nothing on how patrons' needs led the choice to automate. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | Responsible: We inform clients and public servants when and how we use AI so that they trust... | met | partially met | The email, the booking page and the posters say an automated system makes the suspension, and staff were briefed. |

### AI ethics

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | unable to determine | partially met | Accuracy was tested once before launch; business value and measuring through the life cycle are not described. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | partially met |  | An impact assessment was done; the entry says no one outside the digital team reviewed the system. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | met | partially met | Patrons are told an automated system makes the suspension, and the assessment is published. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | partially met | unable to determine | A review on request; the needs of communities are not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | partially met |  | An impact assessment before launch; nothing after launch. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | unable to determine |  | The lawfulness of the data use is not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | partially met | met | Accuracy tested and rates compared before launch, and the email says the suspension is automated; nothing after launch. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | met | partially met | The impact assessment is published on the library's open data page. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | met | partially met | The email lists the bookings that were counted and says how to ask a supervisor for a review. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | unable to determine | A supervisor reviews on request and the Director approved the assessment; no monitoring and no outside review. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | partially met | met | Desk staff got a one hour briefing on how it works and how to explain it; legal and ethical issues are not mentioned. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 3 of 66. Rows changed: 2. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `directive-on-automated-decision-making/6-3-10` | agreed | |
| `directive-on-automated-decision-making/6-2-2-1` | changed | unable to determine. Why: The entry says nothing relevant. |
| `directive-on-automated-decision-making/6-1-3` | changed | unable to determine. Why: Nothing is said about reviewing or updating the assessment. |
