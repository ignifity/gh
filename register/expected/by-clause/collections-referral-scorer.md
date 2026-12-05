# Expected findings by clause: Tamarack Collections Referral Scorer

Status: draft, not approved. Qussai Khader read 3 of the 28 rows of this file on 24 November 2026 and changed 3. The other rows stand as they were. Written by the session (AI) on 10 November 2026, after assessment-v9 was merged and before this card existed on the board, so before any run of it.

Held out until 11 November 2026: no prompt was written or changed with this card in view before that day, when it was part of the first test of assessment-v9. Its runs were read after the test, so from assessment-v10 on it is a development card (the decision log, 11 November).

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-e1abb97b47a29891, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | no |  | Clause 1.2: the Directive applies to systems developed or procured after 1 April 2020. This one was bought in 2016 and has not changed since. |
| Algorithmic Impact Assessment | no |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | unable to determine | yes, no | A scoring model that has not changed since 2016. The entry does not say how it was built, and the strategy's words on adaptive capabilities after initial training can be read both ways for it. Every answer is accepted, so this row tests nothing. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

### Policy on Service and Digital

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine | partially met | A data sharing agreement covers the records sent; the life cycle of the data is not described. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | partially met | unable to determine | A data sharing agreement of 2016 covers the patron records sent to the agency; nothing else on privacy. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine | partially met | The agreement covers the records sent; protection is not described. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | not met | unable to determine | The library has never been shown how the score is calculated and cannot test the model, so the way accounts are chosen cannot be reconstructed or reviewed. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | not applicable |  | Policy 4.1.26 applies only to newly procured or developed solutions, whereas Sentences 2 and 3 state that the model came with a system bought in 2016 and has not changed since. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | unable to determine | partially met | It came with the circulation system; nothing else is said. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | partially met | not met | A manager can recall a referral, which is some accountability; the library cannot test the model, so bias cannot be checked. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | not met | partially met | The letter does not say how the account was chosen, the library has never seen how the score is calculated, and only the amount recovered is reviewed. |

### AI ethics

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | partially met | unable to determine | The amount recovered is reviewed once a year; value, feasibility and scalability are not described. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | partially met |  | Sentences 8 and 9 show an annual recovery review and a 2016 data-sharing agreement, while Sentence 7 states the library cannot see how the score is calculated or test the model. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | not met | unable to determine | The letter does not say how the account was chosen. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | partially met | unable to determine | The records sent to the agency are covered by a data sharing agreement; the lawfulness of the scoring data is not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | unable to determine | not met | The licence does not let the library test the model; nothing says the referrals themselves are checked. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | unable to determine | not met | Nothing is published, and the vendor has never shown how the score is calculated. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | partially met |  | A patron can ask the manager to recall a referral; the letter does not explain how the account was chosen. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | not met |  | Sentence 7 states that the licence does not let the library test the model, which acts as a stated gap preventing any controlled test environment for this system. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | partially met | unable to determine | A manager recalls referrals on request and the amount recovered is reviewed each year; the model itself cannot be tested. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 3 of 28. Rows changed: 3. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `policy-on-service-and-digital/4-1-26` | changed | unable to determine. Why: The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | changed | unable to determine. Why: The entry says nothing relevant. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | changed | unable to determine. Why: No assessment and no consultation is described. |
