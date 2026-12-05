# Question 10, material for the answer (14 November 2026)

Question 10 of the Call asks for the plan to commercialize the solution after Phase 2. It is rated: 0, 5 or 10 points. It names two places to sell, the commercial marketplace and the Pathway to commercialization of the program, and three things to address. The words of the question and of its scale are in `docs/solicitation.md`, as the Call gives them.

Kawtar writes this answer (`docs/proposal.md`). This page is not a draft of it. It is what public pages and the repository say that bears on the answer, and beside it what they cannot say. It has no price, no sum and no forecast of sales. Those are Kawtar's and Qussai's.

How it is built:

* **Part 1** is what the question asks, and what the top of its scale needs.
* **Part 2** is the Pathway to commercialization: what the Call and the pages of the program say, and the routes after Phase 2.
* **Part 3** is what public pages say of the market and of the way to sell.
* **Part 4** is what the repository can prove of a way to deliver, and what is not there.
* **Part 5** says for each sentence that ends with a letter and a number where its proof is.
* **Part 6** is what only Kawtar and Qussai can say, and what is to decide.

A test holds the page (`tests/process/test_proposal_question_10_material.py`). The words of the question that are quoted are the ones `docs/solicitation.md` keeps. A file that is named must exist, and a phrase that is quoted in Part 5 must be in its file word for word. What Part 2 says of the Pathway rests on the words that `docs/solicitation.md` keeps from the Call and from the pages of the program, so when one of them is read again and differs, that file changes first and the test is red until this page follows.

## Part 1. What the question asks

The question is one sentence: "Explain your plan to commercialize the solution after Phase 2 into the commercial marketplace and/or ISC's Pathway to commercialization." It then names three things to address: the record of the company in commercialization, funding commitments from outside the program, and investments secured outside the program.

The top of the scale is given for "a clear, comprehensive and realistic strategy". The middle step is given when "there are gaps and/or elements of the strategy is vague".

What follows, in the reading of the session:

1. Each of the three things needs its own sentence, also when the true answer is none. A thing that is left out is a gap.
2. The word realistic is tested on the Pathway. An answer that counts on the Pathway says how the product gets there. Part 2 is about that.
3. The words "after Phase 2" tie this answer to Question 6. The plan ends where this answer begins, so the exit level and the first step after it must fit.

## Part 2. The Pathway to commercialization

What the Call and the pages of the program say is kept in `docs/solicitation.md`, with the day each was read. The Call governs the challenge. In short:

* The Call opens the Pathway to a company that has completed a Phase 2 contract of the Challenge Stream, or a contract of the Testing Stream, when its innovation has reached level 9 and is ready for market. (W6)
* The company applies within twelve months of the end of that contract, and the innovation stays on the list for three years. (W7)
* A place on the list is no exemption from competition. (W8)
* For an innovation between levels 7 and 9 at the end of Phase 2, the Call names the Testing Stream. (W9)
* The page of the Pathway on the website is newer than the Call. It puts the Pathway under the Testing Stream of the program, and it asks for an innovation that is market ready at level 9. (W1)
* It asks for a completed contract of the Testing Stream, for the same innovation, and for an application within twelve months. (W2)
* It says that an innovation that qualifies stays available for up to three years, and that the Government can buy it without further competition. (W3)
* The page of the Challenge Stream is older. It speaks of a project funded through a contract, and of an innovation that is market ready at its end. It also says that a new competitive process may be required. (W4)
* A page of the Testing Stream, from a call of 2021, takes prototypes at level 7 that were not sold before. Its conditions may be old. (W5)

Three routes after Phase 2. The Call says what each needs, so no question to the contracting authority is needed. The draft of one was written in the night of 14 November from the pages alone, before the Call could be read, and it is withdrawn (`docs/solicitation.md`). The answer is stronger when it names one as the main route and says what that route depends on.

| Route | What it needs | What is to check |
|---|---|---|
| Straight to the Pathway | Phase 2 ends with an innovation at level 9 that is ready for market. The Call opens the Pathway to a completed Phase 2 contract | Whether the plan of Question 6 can reach that level: no package promises today that a department uses the product in its work. And what the Pathway asks at entry beside the level: Attachment 5 of the Call, pages 69 to 71 |
| Through the Testing Stream | Phase 2 ends at level 7 or 8. A department then tests the product under a contract of the Testing Stream. The application to the Pathway follows within twelve months of that contract | Nobody is promised a place in the Testing Stream. The page of 2021 shuts out an innovation that was sold on a commercial basis before: a sale before the test could close this route. The conditions of the Call for that stream are in its Part 6 |
| The commercial marketplace, without the Pathway | A department, a province or a company buys by its own procurement | How a first buyer finds the product and buys it: Part 3 and Part 6 |

## Part 3. What public pages say of the market and of the way to sell

Read on 14 November 2026. The pages of the Government were read through a tool that returns the text of a page and gives long sentences in pieces. The page of Microsoft was read through the Microsoft Learn connector. The words in quotation marks are the words of the page as the tool gave them. **Before a sentence of this part goes into the form, a person reads it on the page.**

| Page | What it says | Why it matters here |
|---|---|---|
| A news release of the Treasury Board of Canada Secretariat of 28 November 2025: canada.ca/en/treasury-board-secretariat/news/2025/11/canada-launches-first-register-of-ai-uses-in-federal-government.html | "The Register currently includes input from 42 institutions" and "features over 400 systems where AI is currently being explored, developed, implemented, or deployed." The release calls it an "initial version" and says: "This improved version will then be updated regularly by federal institutions." | Each system of the register is what Gatehouse holds as a registered object and assesses. The count is the one of November 2025. To check on the register itself before it is used: open.canada.ca/data/en/dataset/fcbc0200-79ba-4fa4-94a6-00e32facea6b |
| The AI Strategy for the Federal Public Service 2025-2027, full text: canada.ca/en/government/system/digital-government/digital-government-innovations/responsible-use-ai/gc-ai-strategy-full-text.html, last modified on 2 October 2026 | "the Government of Canada will prioritize the establishment of a public register of its AI systems". Of federal organizations: "Develop their own AI strategies to ensure alignment and effective use of resources." and "Review their compliance with existing policy requirements or expectations related to AI and its enablers". | The need that Gatehouse answers is asked of every federal organization, and not of the sponsor of the challenge alone |
| The same page | "Directive on Automated Decision-Making and associated Algorithmic Impact Assessment tool are reviewed every two years." | The rules change on a schedule. Essential outcome 1 is what a buyer needs when they do: every approved assessment is held against the change |
| The same page | "The Government of Canada will update procurement policies, instruments and processes" and "they will support Canadian suppliers and vendors in order to promote the growth of the Canadian AI industry". | It is a statement of intent. To check what was done since, before the answer leans on it |
| Microsoft Learn, Plan an Azure Application offer: learn.microsoft.com/partner-center/marketplace-offers/plan-azure-application-offer | "Azure Application is the offer type to sell and deploy solutions hosted in your customer's Azure tenant." Of its two kinds of plan: "Solution templates aren't transactable in Microsoft Marketplace". Managed application plans "are transactable in Microsoft Marketplace and can be managed by the publisher or the customer." A note on the same page: "Pricing for your Managed Application using the per-month or metered billing price must only account for the management fee". | The scoring plan names the Azure Marketplace as the way to distribute. Gatehouse runs in the tenant of the buyer, so this is its kind of offer. The page shows two conditions: a template alone is not sold through the Marketplace, and the price of a managed application is a fee for managing it. To check with Microsoft before the answer says how a licence is sold there |

## Part 4. What the repository can prove of a way to deliver

**What stands today.**

* An organization installs Gatehouse itself. Every deploy is its own pipeline or its own operator, and every rule is a file it changes. So a sale needs no access of the vendor to the tenant of the buyer. (R1)
* A body of rules is added as documents. A whole framework was added, judged for a system that names it, and retired again. (R2) It was a further framework of the Government of Canada, added without a change to the code. One from outside was not added yet. (R9) So what a province or a regulated industry would bring, its own rules as documents, is shown for the way it is done and not yet for such rules.
* The other products whose pages were read hold rules from outside Canada. None of the five instruments of the challenge is named on a page that was read. (R3)
* No page that was read states how often an automated judgement is right. Gatehouse states its error. (R4)
* The interfaces are published: a description of the doors and a schema of the events. The other systems of a buyer connect without a change to Gatehouse. (R5)
* Nothing from a client is in the product. What is sold is the company's own. (R6)
* The services of the prototype bill by use, so an organization with few systems pays little while nothing is assessed (`docs/proposal-question-5-material.md`, kind 2).

**What is not there.**

* A price, a customer and a letter of interest.
* A listing in a marketplace, and a licence text. The repository has no licence file (`docs/proposal-question-5-material.md`, Part 3).
* One model. Two files name two. The charter says that the company sells an engagement and not a licence. (R7) The scoring plan of 4 November says a licence for each tenant plus a subscription, through the Azure Marketplace. (R8) To decide.
* The wider market. A second official language, a deployment on premises and several organizations on one platform each widen it, and each is a promise for Phase 2 (`docs/phase-2-steps.md`, packages G and H).

## Part 5. Where the proof of each sentence is

One row for each sentence of Parts 2 and 4 that ends with a letter and a number. W is for words that `docs/solicitation.md` keeps from the Call or from a page of the program. R is for words of another file of the repository.

| Proof | What this page says | The file | The words it rests on |
|---|---|---|---|
| W1 | The page of the Pathway puts it under the Testing Stream and asks for level 9 | `docs/solicitation.md` | "Through the Pathway to commercialization under ISC's testing stream" and "if your innovation is market-ready at technology readiness level (TRL) 9" |
| W2 | It asks for a completed contract of the Testing Stream, the same innovation, and an application within twelve months | `docs/solicitation.md` | "Once your initial ISC testing stream contract is completed" and "You must be selling the same innovation from your initial testing stream contract" and "Innovators must apply within twelve (12) months of original testing stream contract completion" |
| W3 | Up to three years, and without further competition | `docs/solicitation.md` | "Qualified innovations will be available for up to a period of three years" and "to sell their innovation directly to the Government of Canada without further competition." |
| W4 | The page of the Challenge Stream speaks of a contract and of an innovation that is market ready, and of a new competitive process | `docs/solicitation.md` | "If your project was funded through a contract and, at the end of your project, your innovation is market ready" and "In some cases, a new competitive process may be required." |
| W5 | A page of the Testing Stream of 2021 takes prototypes at level 7 that were not sold before | `docs/solicitation.md` | "ready for testing in an operational environment, i.e. TRL 7." and "must not have been previously sold on a commercial basis as of the date of this bid submission." |
| W6 | The Call opens the Pathway to a completed Phase 2 contract of the Challenge Stream or a contract of the Testing Stream, at level 9 | `docs/solicitation.md` | "who have received and completed a ISC Challenge Stream Phase 2 Contract or an ISC Testing Stream Contract, and whose innovation has reached TRL 9 and are ready for market" |
| W7 | Twelve months to apply, and three years on the list | `docs/solicitation.md` | "will begin upon successful completion of Phase 2 or an ISC Testing Contract and end 12 months later" and "will be in effect for a period of 3 years from the date of Prequalification" |
| W8 | A place on the list is no exemption from competition | `docs/solicitation.md` | "does not confirm an exemption from the requirement for competition" |
| W9 | The Testing Stream is for an innovation between levels 7 and 9 | `docs/solicitation.md` | "to determine if the Innovation is between TRL 7- 9" |
| R1 | Every deploy is the organization's own, and every rule is a file it changes | `docs/outcomes-audit.md` | "Every deploy is the organization's own pipeline or its own operator" and "Every rule is a file the organization changes" |
| R2 | A whole framework was added, judged and retired | `docs/test-report.md` | "A whole framework was added, judged for a system that names it, and retired again" |
| R3 | None of the five instruments of the challenge is named on a page that was read | `docs/state-of-the-art.md` | "None of the five instruments of the challenge is named on a page we read" |
| R4 | No page that was read states how often an automated judgement is right | `docs/state-of-the-art.md` | "No page read states how often an automated judgement is right" |
| R5 | The interfaces are published | `CLAUDE.md` | "The published interfaces: the OpenAPI file of the doors and the schema of the events." |
| R6 | Nothing from a client is in the product | `CLAUDE.md` | "Nothing from any client enters this repository, ever: no files, prompts, templates, code, names or notes." |
| R7 | The charter says an engagement and not a licence | `docs/Gatehouse_charter_and_plan.md` | "What CloudAgile sells: an engagement, not a licence." |
| R8 | The scoring plan says a licence for each tenant plus a subscription, through the Azure Marketplace | `docs/proposal.md` | "Model: per tenant deployment licence plus subscription, distributed through the Azure Marketplace" |
| R9 | The framework that was added is one of the Government of Canada, and one from outside was not added | `docs/outcomes-audit.md` | "A sixth framework of the Government of Canada was added without a change to the code" and "One from outside was not added." |

## Part 6. What only Kawtar and Qussai can say, and what is to decide

| What | Why it matters | What this page does |
|---|---|---|
| The three things of the list | The question names them: the record of the company in commercialization, funding commitments from outside the program, and investments secured outside it | Nothing. They are facts of the company. The scoring plan of 4 November has one honest line for them (`docs/proposal.md`) |
| The route after Phase 2 | Part 2 has three, and the Call says what each needs | To choose. The exit level of Question 6 follows from it (`docs/proposal-question-6-material.md`, Part 5) |
| The model | Two files name two (Part 4) | To decide. Part 3 shows what the Marketplace asks of each |
| The first buyer | A strategy is realistic when it names who buys first, and how | To say. The sponsor of the challenge is one department, and the register names the others |
| The price | The question asks for a strategy, and a strategy has a price | It has none |
| The count of the register | It is the one of November 2025 | To check today, on the register |
| The words of the Call | Since 14 November `docs/solicitation.md` keeps the words of the Call, page 57. They are the words of the page of the challenge, with another name for the offeror | To check: the limit of the form for this question |
