# Gatehouse: what Amendments 001 and 002 change (23 November 2026, 19:31 Ottawa)

Read from the PDFs of Amendment 001 and Amendment 002 on 23 November 2026, and kept here as it was written that evening at 19:31 Ottawa. What came after it is in `docs/decisions.md`, in the entries of 23 November: the enquiry of section 2 was sent at 19:38, and of the three ways of section 4 Qussai chose the second, called option 2. The two PDFs and the Call are not copied into this repository (`docs/solicitation.md`).

Read by the session from the two PDFs Qussai attached on 23 November, with the text taken out by pdftotext. Amendment 001 holds 20 questions with their answers in English (pages 1 to 6) and the same 20 in French (pages 7 to 13). Amendment 002 is one page.

## 1. The date (Amendment 002)

* Its words: "This amendment is raised to shorten the solicitation period from: December 22, 2026 to December 8th, 2026, 2:00PM ET. ALL OTHER TERMS AND CONDITIONS REMAIN UNCHANGED."
* So the bid closes on **Tuesday 8 December 2026 at 14:00 Eastern**.
* Enquiries, CFP 2.4: "no later than (10) ten calendar days before the Challenge Notice closing date. Enquiries received after that time may not be answered." The last day is **Saturday 28 November**. Send by Friday 27 November. Sooner is better: the answers come in an amendment, and it has to reach us before 8 December.

## 2. Our enquiry against Amendment 001

| Our question | Answered in Amendment 001? | What was done |
|---|---|---|
| 1. Question 1a: judged on the prototype at submission, or on the solution at the end of Phase 2 | No. Answer 20 says what the solution must demonstrate, and which policy versions count ("in effect at the time of submission"), not when | Kept, and rewritten on the reviewer's advice. It now quotes the Fail wording of page 47 ("is likely to meet all Essential Outcomes") and section 1.2.1.2, and asks Canada to confirm. The sentence that said part of an outcome is planned as Phase 2 work is gone, because the question is published to all bidders |
| 2. Who pays for the department's tenant, and processing in Canada | Mostly. Answer 3: "The Applicant should prepare to host the prototype and demonstrate full functionality. Furthermore, the Applicant should prepare to allocate user accounts and facilitate access to the prototype for Canada to test for a defined time period. Canada may choose to host the prototype on an environment within its control." Clause 16.2 e of the draft contract answers the second half | Dropped. The budget plans our own hosting in Canada |
| 3. Section H of the form, "Upload phase 2 Offer" | No. Nothing in Amendment 001 is about the form | Kept. It now cites section 1.2.1.2 (direct entry into Phase 2), and sections 1.2.2.1 and 3.6.1 (a Phase 2 submission, Attachment 3, made at Canada's request after an invitation to advance from Phase 1) |

The final email is the Gmail draft "EN578-24ISC4/100: two questions from CloudAgile Inc.", to both contracting authority addresses. An independent Fable session reviewed it twice: "SEND AFTER FIXES" on the first version, and "SEND AFTER FIXES" on the second, whose one fix (question 1) is applied. It also checked every quote, section number and page against the PDFs. The tender notice number cb-189-51083224 is not in the PDFs: it was read on the CanadaBuys page on 23 November. **Not sent: it waits for Qussai's yes.**

## 3. Amendment 001, answer by answer, against Gatehouse

| Answer | What Canada said | Where it touches Gatehouse | What to do |
|---|---|---|---|
| 1 | Outcome 6 cannot be met by integrating third-party or open-source evaluation tools: "the required capabilities must be provided natively within the proposed solution ... without reliance on third-party or open-source evaluation tools for those capabilities" | Outcome 6, and the evaluation runner | To check: what the runner is built on. See answer 6 |
| 2 | Sample Algorithmic Impact Assessments are on the Open Government Portal. "Canada will not provide structured versions of said artefacts" | Our knowledge base builds the requirements from the public texts, which is what this expects | Say so in the proposal. Using published assessments as test material is Qussai's decision: rule 2 is synthetic data only |
| 3 | We host the prototype, show full functionality and give Canada user accounts for a test period. Canada may host it itself | Question 6, milestone 1 (Gatehouse in the department's tenant). The budget: the sixth draft holds "if the department pays for what runs in its own tenant", and if not, "the line can reach 211,098 dollars, and the total is then 2,090,543: 90,543 over the ceiling" | Re-plan: our hosted environment in Canada as the base case, the department's tenant as Canada's choice, accounts for Canada's testers. Redo the cloud line and fit the ceiling |
| 4 | No source code is expected for the prototype | Question 10 | Nothing |
| 5 | By default the contractor keeps the IP (CFP 1.8.5; Attachment 6, section 12) | Question 10 says the company owns the IP of Phase 2 | Nothing |
| 6 | A platform that takes in a department's own test results, checks them against thresholds, records them and routes misses to a reviewer "would not, on its own, satisfy this outcome" | **This is our design of outcome 6.** The outcomes audit of 12 November (`docs/outcomes-audit.md`), 6C: "The owner of a system attaches its measured results." The plan of 1 November, section 5 (`docs/plan.md`, until 23 November): "a risk spoke that reads the organization's evaluation results as evidence" | Gatehouse must compute the measures itself, from a system's raw outputs and data. Qussai's decision, under the stop rule: section 4 |
| 7 | The solution does not have to use AI | | Nothing |
| 8 | Minor improvements are not an innovation under criterion 3a | Gatehouse is new | Nothing |
| 9 | The example of registered AI systems is the Government of Canada AI Register (Minimum Viable Product) on the Open Government Portal | Our registration of a system | Map our registration fields to the register's fields in the proposal (its data dictionary: to read). Our register stays invented unless Qussai decides otherwise |
| 10 | Systems to integrate with: "Mainstream, DevOps, MLOps platforms" | Azure DevOps Boards is our board | Say it plainly. MLOps platforms as Phase 2 |
| 11 and 14 | Organization means federal departments and agencies. Vendors are the bidders | Wording | Use their words |
| 12 | Outcome 5: the solution itself lets authorised reviewers validate, reject, modify or annotate findings, and keeps the audit log | Built: approve and reject bound to the content by a hash, a new result with a reason, comments as the annotation, the timeline (audit of 12 November, section 5) | Use their four verbs in the proposal |
| 13 | A definition of baseline and threshold | Outcome 6a | Quote it in the text of outcome 6 |
| 15 | Authorized users define and configure risks and controls, with roles set by the organization | Measures are files changed by pull request, and frameworks are documents | Name the roles in the proposal. To check: whether a pull request is enough, or a screen is expected |
| 16 | Organization specific controls, not only from a framework | A further framework was added, used and retired with no change to the code (Question 10) | Say so |
| 17 | A domain is a business area: human resources, finance, security, service delivery | Additional outcome 3 | A domain on the registration, or Phase 2 |
| 18 | The system to integrate with is the Government of Canada AI Register | Additional outcome 4, and Question 6, task 2.4 | Name the register in task 2.4 |
| 19 | Both monitoring and active controls: "monitoring and reporting, workflow-based alerts and escalation for incomplete governance activities" | The reminders and the workbook (the plan says "partly") | To check what runs, and whether a late review escalates to a second person |
| 20 | Policy versions "in effect at the time of submission". "AI ethics and responsibilities" points to the canada.ca page "Responsible use of artificial intelligence in government". The solution itself demonstrates outcomes 4.1 and 6.1 to 6.3: "external services may not be relied upon". It detects changes in requirements, applies them to work in progress and to future work, can "reprocess" completed assessments, and must "notify of specific changes between the past and current governance assessment outcome" | Snapshots, sources, the reassessment flag | To check before 8 December: each instrument's snapshot is the version in effect; our AI ethics source sits under that canada.ca page; work in progress gets the new requirements; the new outcome is compared with the last approved one, finding by finding, and a person is told what changed |

Also: answer 1 names "Canadian sovereignty", and clause 16.2 e of the draft contract says all Contract-related data is "processed only in Canada or in another country that the Contracting Authority has approved". Our judge today is a Global deployment, which may process a prompt in another Azure region. The decision of 19 November to keep line 3A as it is needs a second look for Phase 2.

## 4. What it means for the bid

1. **Outcome 6 is the biggest risk, and Canada has now written it down.** Answer 6 rejects our design "on its own". The stop rule asks whether there is an essential outcome "Gatehouse cannot meet or credibly plan". Three ways, Qussai's decision:
   * (a) A small native slice before 8 December: Gatehouse itself runs a test set against one invented system and computes accuracy, consistency and fairness from its answers, and profiles one invented data sample against a baseline. The thresholds, the findings, the flags and the approval exist already. New scope: to size against the repository.
   * (b) Native evaluation written as Phase 2 work, resting on the answer to enquiry question 1.
   * (c) No bid.
2. **The budget.** Hosting is ours by default, and contract data must be processed in Canada. The cloud line must be redone and the total fitted under 2,000,000 dollars.
3. **Proposal text** from answers 9, 10, 12, 13, 15, 16, 18, 19 and 20.
4. **Checks in the repository:** the evaluation runner's library (answer 1), escalation (19), the comparison of outcomes and work in progress (20), the snapshot versions and the AI ethics source (20).

## 5. A correction to the handoff of 19:18 (a note of the session, not in this repository)

Section 3.8 of the Call is titled "Financial Submission - Challenge Stream: Advancement to Phase 2 Prototype Development". It is the path of a Phase 1 contractor invited to advance. Our proposal enters directly into Phase 2 (section 1.2.1.2). The cap of one half for sub-contractor fees still holds for us through the form, Section E ("not to exceed 50%"), and the Call keeps at least half of the work with the company (1.4.1).

## Sources

* Amendment 001 and Amendment 002, the PDFs attached by Qussai on 23 November.
* CFP 004, English PDF attached by Qussai on 23 November: sections 1.2.1.2, 1.2.2.1, 2.4, 3.6.1 and 3.8, and page 47.
* `docs/outcomes-audit.md` (section 6), `docs/plan.md` (section 5, as it stood until 23 November), and the sixth draft of Questions 5 to 10 of 19 November (Question 6 and part 4 of the frame), which is a document of the project and is not in this repository.
