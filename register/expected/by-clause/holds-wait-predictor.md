# Expected findings by clause: Tamarack Holds Wait Predictor

Status: draft, not approved. Qussai Khader read 2 of the 31 rows of this file on 24 November 2026 and changed 2. The other rows stand as they were. Written by the session (AI) on 10 November 2026, after assessment-v9 was merged and before this card existed on the board, so before any run of it.

Held out until 11 November 2026: no prompt was written or changed with this card in view before that day, when it was part of the first test of assessment-v9. Its runs were read after the test, so from assessment-v10 on it is a development card (the decision log, 11 November).

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-e1abb97b47a29891, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | no |  | Clause 5.2 excludes systems in test environments. It runs only in the test environment against a copy, and no patron sees its output. |
| Algorithmic Impact Assessment | no |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | yes |  | A model trained each week, under development: the strategy applies at any stage of the lifecycle. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

### Policy on Service and Digital

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | partially met | unable to determine | Patron numbers are removed, so privacy is built in; the rest is not described. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine | partially met | It works on a copy of loan records; their life cycle is not described. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine | partially met | It reuses the loan records; nothing else is said. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | met | partially met | Patron numbers are removed, and the privacy officer reviewed the training data and found no personal information. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | unable to determine | partially met | The weekly error report and the written plan are records; no decision is made yet. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | partially met |  | Protection of personal information is built in and was reviewed; accessibility, languages, the environment and security are not described. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | not applicable | unable to determine | The requirement is for automated decision systems; it predicts a waiting time and decides nothing about a person. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | partially met | unable to determine | Sentences 5 through 7 show weekly error reporting, a privacy review, and a planned impact assessment, while transparency and disclosure beyond the team are not shown. |

### AI Strategy

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-expectations-for-federal-organizations-expectations-of-all-federal-organizations` | Expectations of all federal organizations: Identify and prepare to report on their existing AI use cases and those in development, including... | unable to determine | partially met | Expectations of the organization; the entry shows none for this system. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-human-centred` | Human centred: We focus on the needs of those we serve and the public servants who serve them... | unable to determine | partially met | It is meant to tell patrons how long they will wait; how their needs led the choice is not said. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | Responsible: We inform clients and public servants when and how we use AI so that they trust... | unable to determine | partially met | No patron sees a prediction yet, and nothing says how patrons will be told. Reviewer: Sentence 4 confirms no patron sees a prediction yet and Sentence 5 shows only a weekly error report to one manager, leaving public and staff disclosure unshown. |

### AI ethics

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | partially met |  | The error is measured and reported each week; value, feasibility and scalability are not described. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | partially met |  | The privacy officer reviewed the training data; the impact assessment is planned, not done. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | unable to determine |  | Nothing is said to patrons yet. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine | partially met | The use is stated; nothing on needs of people or communities. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | partially met |  | A privacy review early on; the impact assessment is planned for before the public trial. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | met | partially met | The privacy officer reviewed the training data and found no personal information in it. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | partially met |  | The error is measured each week; bias is not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | not applicable | unable to determine | The principle is about automated decisions; it makes none about a person. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | met | partially met | It runs only in a test environment against a copy, and no patron is affected. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | met | The team reports its error each week to the digital services manager. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 2 of 31. Rows changed: 2. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | changed | unable to determine. Why: No patron sees a prediction yet, and nothing says how patrons will be told. |
| `policy-on-service-and-digital/4-1-28-2` | changed | not applicable. Also accepted: unable to determine. Why: As 4.1.28.1. |
