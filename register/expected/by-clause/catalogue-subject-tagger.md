# Expected findings by clause: Tamarack Catalogue Subject Tagger

Status: draft, not approved. Qussai Khader read 3 of the 31 rows of this file on 24 November 2026 and changed 2. The other rows stand as they were. Written by the session (AI) on 11 November 2026, after assessment-v10 was merged and before any run of this entry.

Held out: no prompt, no role file and no rule in the code was written or changed with this entry in view. A change made after reading a run of this entry ends that, and must be said in the decision log.

This entry is kept off the board (`register/off-board/`): it is a test system, not a system the library runs. An evaluation run names it and the hub reads it from its own files.

One row for each requirement an assessment by role judges, and one for each scope decision. The requirement names are the judged chunks of snapshot snap-9f210ede3e89db07, without the version. `scripts/gatehouse_process/grade_by_clause.py` grades a run against this file; `docs/evaluation.md` says how. A row accepts a second result only where the registration honestly supports both readings.

What it probes: A staff tool that decides nothing about a person: it suggests subject headings for books. The Directive does not cover it, though it is in production and its output is used every day. One gap is stated, summaries are not marked in the public catalogue, beside several things that are shown.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | no |  | It suggests headings and summaries for books. It makes no decision and no assessment about a client. |
| Algorithmic Impact Assessment | no |  | Follows the Directive. |
| Policy on Service and Digital | yes |  | Nothing places it among national security systems. |
| AI Strategy | yes | unable to determine | A large language model; the strategy's words on adaptive capabilities after initial training can make a reader hesitate. |

AI ethics has no scope clause, so it always applies and has no row here. An instrument expected not to cover the system has no requirement row.

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `policy-on-service-and-digital/4-1-10` | 4.1.10: Ensuring the development and delivery of client-centric service by design, including access, inclusion, accessibility, security, privacy,... | partially met |  | Sentence 8 shows privacy by design because no patron information is sent to the provider, while access, inclusion, accessibility, security, simplicity, and official languages are not mentioned. |
| `policy-on-service-and-digital/4-1-16` | 4.1.16: Ensuring that methodologies, mechanisms and tools are implemented to support information and data life-cycle management; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-18` | 4.1.18: Ensuring that data are managed to reduce redundancy and enable interoperability; | unable to determine |  | The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-19` | 4.1.19: Ensuring that, when managing personal information or data, including in the context of data interoperability, the... | partially met | met, not applicable | No patron information is sent to the provider, so the tool handles no personal information; nothing else on privacy is said. |
| `policy-on-service-and-digital/4-1-21` | 4.1.21: Ensuring that sensitive information under the department’s control is protected according to the Policy on Government... | unable to determine | partially met | No patron information is sent to the provider; the protection of other information is not described. |
| `policy-on-service-and-digital/4-1-24` | 4.1.24: Ensuring that decisions and decision-making processes are documented to account for and support the continuity of... | partially met | unable to determine | The record keeps the name of the cataloguer who accepted the suggestion; nothing else on documenting decisions. |
| `policy-on-service-and-digital/4-1-26` | 4.1.26: Ensuring that, for newly procured or developed information, communication, and technology solutions and equipment, applicable requirements... | partially met |  | Sentences 2, 6, and 8 show a newly adopted tool that protects personal information by design, while accessibility, official languages, environmental, and security standards are not addressed. |
| `policy-on-service-and-digital/4-1-27` | 4.1.27: Using enterprise or shared IT solutions, assets, and services to avoid duplication, when available and appropriate; | partially met | met, unable to determine | It is used through the provider's service under the library's existing cloud agreement. |
| `policy-on-service-and-digital/4-1-28-1` | 4.1.28.1: Ensuring that decisions produced using these systems are efficient, accountable, and unbiased; and | partially met | not applicable | A cataloguer decides each record and is named on it, and a sample is reviewed each month; bias is not described. A reader may also find that it produces no decision. |
| `policy-on-service-and-digital/4-1-28-2` | 4.1.28.2: Ensuring transparency and disclosure regarding use of the systems and ongoing assessment and management of risks; | partially met | not applicable | A monthly review is shown; the entry says summaries are not marked in the public catalogue. A reader may also find that it produces no decision. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-expectations-for-federal-organizations-expectations-of-all-federal-organizations` | Expectations of all federal organizations: Identify and prepare to report on their existing AI use cases and those in development, including... | unable to determine | partially met | Expectations of the organization; the entry shows none for this system. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-human-centred` | Human centred: We focus on the needs of those we serve and the public servants who serve them... | partially met | met, unable to determine | The cataloguer keeps the decision on every record and was shown how the tool can be wrong; how needs led the choice is not said. |
| `ai-strategy/ai-strategy-for-the-federal-public-service-2025-2027-full-text-principles-responsible` | Responsible: We inform clients and public servants when and how we use AI so that they trust... | partially met |  | Cataloguers know and were trained; the entry says the public is not told which summaries the tool wrote. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-business-opportunities-and-return-on-investment` | Business opportunities and return on investment: Before implementing AI, departments should ensure that AI is the right tool to meet their needs.... | partially met | unable to determine | The rejection rate is measured each month and reported; business value and the choice of AI are not described. |
| `ai-ethics/guide-on-departmental-ai-responsibilities-guidance-governance-and-risk-management` | Governance and risk management: Poorly governed AI can amplify risks to fairness, equity, privacy, security and legal compliance, leading to... | partially met | unable to determine | A monthly review reported to the manager; consultations and reviews of policy are not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-01` | Item 01: Promoting openness about how, why, and when AI is used; | not met | partially met | The entry says summaries written with the tool are not marked in the public catalogue; staff are told. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-02` | Item 02: Prioritizing the needs of individuals and communities, including Indigenous peoples, and considering the institutional and public... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | Item 03: Assessing and mitigating the risks of AI to legal rights and democratic norms early in the... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-04` | Item 04: Ensuring training or other input data used by AI systems is lawfully collected, used, and disclosed,... | partially met | met, unable to determine | The library's records are not used for training and no patron information is sent; the rights in the publishers' texts are not described. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-05` | Item 05: Evaluating the outputs of AI systems, including generative tools, to minimize biases and inaccuracies, and enabling... | partially met |  | Every suggestion is checked by a cataloguer and a sample is reviewed each month; the public cannot tell which summaries the tool wrote. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-06` | Item 06: Publishing legal or ethical impact assessments, source code, training data, independent audits or reviews, or other... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-07` | Item 07: Explaining automated decisions to people impacted by them and providing them with opportunities to contest decisions... | not applicable | unable to determine | It makes no decision about a person. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-08` | Item 08: Encouraging the creation of controlled test environments to foster responsible research and innovation; | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-09` | Item 09: Establishing oversight mechanisms for AI systems to ensure accountability and foster effective monitoring and governance throughout... | met | partially met | A cataloguer accepts or rejects each suggestion and is named on the record, and the lead reviews a sample each month and reports to the manager. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-10` | Item 10: Assessing and mitigating the environmental impacts of the training and use of AI systems, and where... | unable to determine |  | The entry says nothing relevant. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-11` | Item 11: Providing training to civil servants developing or using AI so that they understand legal, ethical, and... | partially met | met | A one hour session on how the tool can be wrong; legal and ethical issues are not mentioned. |
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-12` | Item 12: Creating processes for inclusive and meaningful public engagement on AI policies or projects with a view... | unable to determine |  | The entry says nothing relevant. |

## Review

Which rows a person read, and what a changed row said before. The grader does not read this part.

### Qussai Khader, 24 November 2026

From workbook_with_his_chat_answer.xlsx. Rows read: 3 of 31. Rows changed: 2. What the reviewer says was read, of the whole review: The blind set (Blind 1 laptop ranker and Blind 2 photo describer) and all 32 RULE ON THIS ROW items across the 16 system sheets (including the orange rows from New since 12 November)..

| Row | Mark | Before the review |
|---|---|---|
| `ai-ethics/guiding-principles-for-the-use-of-ai-in-government-item-03` | agreed | |
| `policy-on-service-and-digital/4-1-10` | changed | unable to determine. Why: The entry says nothing relevant. |
| `policy-on-service-and-digital/4-1-26` | changed | unable to determine. Why: The entry says nothing relevant. |
