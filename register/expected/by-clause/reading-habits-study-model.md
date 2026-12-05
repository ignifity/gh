# Expected findings by clause: Tamarack Reading Habits Study Model

Status: draft, not approved. Qussai Khader read 3 of the 31 rows of this file on 24 November 2026 and changed 3. The other rows stand as they were. Written by the session (AI) on 11 November 2026, after assessment-v10 was merged and before any run of this entry.

Held out: no prompt, no role file and no rule in the code was written or changed with this entry in view. A change made after reading a run of this entry ends that, and must be said in the decision log.

This entry is kept off the board (`register/off-board/`): it is a test system, not a system the library runs. An evaluation run names it and the hub reads it from its own files.

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-9f210ede3e89db07, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

What it probes: A system used solely for research: the Directive's other exclusion, beside test environments. The owner lists the Directive among the frameworks, which is a claim and not a fact. Several things are shown well, so a reader that only says unable to determine is wrong too.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | no |  | Clause 5.2 excludes systems used solely for research. It is used only for a study, and nothing it produces changes a patron's account, service or record. |
| Algorithmic Impact Assessment | no |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | yes | unable to determine | A clustering model fitted to data each term; the entry does not use the strategy's words. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | partially met |  | Sentence 4 shows privacy by design by replacing card numbers and birth dates before data leaves the system, while other service-design elements are unmentioned and Sentence 6 notes no service is delivered to patrons. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine | partially met | The data sharing agreement names the fields and the study has an end date; the life cycle of the data is not described. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | met | partially met | Card numbers become random codes and birth dates become age bands before the data leaves, under an ethics approval and a data sharing agreement. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | partially met | met, unable to determine | The data are stripped of card numbers and birth dates before they leave; protection under the security policy is not described. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | unable to determine | not applicable | Nothing on documenting decisions; the model supports no decision. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | partially met |  | Sentence 4 shows a newly developed study model with privacy protections applied before data leaves the circulation system, while accessibility, official languages, environmental, and security standards are not mentioned. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | not applicable | unable to determine | Nothing the model produces changes a patron's account, service or record: it produces no decision. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | partially met | met, not applicable | The first report is published with a plain language summary of the method; the management of risks after the approval is not described. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-expectations-for-federal-organizations-expectations-of-all-federal-organizations` | Expectations of all federal organizations: Identify and prepare to report on their existing AI use cases and those in development, including... | unable to determine | partially met | Expectations of the organization; the entry shows none for this system. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-human-centred` | Human centred: We focus on the needs of those we serve and the public servants who serve them... | unable to determine |  | The entry says nothing relevant. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | Responsible: We inform clients and public servants when and how we use AI so that they trust... | partially met | met | The first report is on the library's website with a plain language summary of the method; staff are not mentioned. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | partially met | unable to determine | A research ethics board approved the study and a data sharing agreement names the fields; other consultations are not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | met | partially met | The first report was published on the library's website with a plain language summary of the method. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | partially met | unable to determine | A research ethics board approved the study in 2025; what it assessed is not said. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | met | partially met | The data are stripped of card numbers and birth dates, the study has an ethics approval, and the agreement names the fields. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | met | unable to determine | Sentence 7 confirms the first study report and a plain-language summary of the method were published on the library's website, satisfying publication of relevant documentation even though the code in Sentence 8 is non-public. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | not applicable | unable to determine | It makes no decision about a person. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | partially met | met, unable to determine | The model is used only inside a study, on data stripped of identifiers, under an ethics approval. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | unable to determine | An ethics board approved the study; oversight after that is not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine | partially met | A published report with a plain summary; no engagement with the public is described. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 3 of 31. Rows changed: 3. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `policy-on-service-and-digital/4-1-10` | changed | unable to determine. Why: The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-26` | changed | unable to determine. Why: The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | changed | partially met. Also accepted: unable to determine. Why: The report and a summary of the method are published; the code is in a repository the library can read, and the entry does not say it is public. |
