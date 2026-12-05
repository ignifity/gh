# Review guide for the expected answers

For Kawtar Salik, who reviews and approves the expected answers of Gatehouse. Written by the session on 12 November 2026. You know the instruments. You do not need to know the code.

## 1. What you are asked to do

Gatehouse assesses an AI system against Government of Canada instruments. It reads the registration of the system, and for each requirement it writes one finding: a result, the evidence, a confidence and a link to the clause.

To know how often a finding is wrong, we hold the findings against a key: the expected answers. Sixteen invented systems of an invented library have such a key, one row for each requirement. The key was written by the session, an AI. The same session wrote the systems and the instructions of the assessment. So until a person checks the key, every number we report says "draft".

You are that person. Three things are asked of you:

1. **The blind set.** Two new systems that have no key. You write the answers yourself. Do this first, before you open a pack, so that our answers do not steer yours.
2. **The rows in dispute.** Rows of the key where the assessment and the key do not agree, or that a person named for review. You rule on each.
3. **The other rows.** As far as your time goes, in the order the packs give them.

Your ruling is final for the key. When you change a row, the key changes, and the numbers are worked out again.

## 2. What you get

| What | Where | Rows |
|---|---|---|
| This guide | `docs/review-guide.md` | |
| The blind set, two systems | `docs/review/blind/` | 6 scope rows and 133 requirement rows. About 100 when you leave an instrument out |
| One review pack for each of the 16 systems | `docs/review/` | 64 scope rows and 672 requirement rows |
| The same rows as a workbook, easier to mark | `Gatehouse_review_workbook_2026-11-12.xlsx` | The same |

In the 16 packs the rows are in three sections:

| Section | Rows | What it is |
|---|---|---|
| Scope rows in dispute, and section 1, rows in dispute | 20 and 73 | The assessment and the key do not agree, or a person named the row |
| Section 2, rows where a run answered at high confidence | 93 | No dispute is known. A wrong key would count most here |
| Section 3, the other rows | 506, of which 55 are marked "sample" | No dispute is known. The sample was drawn by lot, one row in eight |

## 3. The time, said plainly

All 736 rows of the packs cannot be read well in two or three hours. So the work is in two sittings, and the second one is yours to choose.

| Sitting | What | Time |
|---|---|---|
| First | This guide. Then the blind set. Then the rows in dispute of all packs | 15 minutes, 80 to 90 minutes, 60 to 75 minutes: about 3 hours |
| Second | Section 2 of all packs. Then the rows marked "sample" in section 3 | 50 minutes and 30 minutes: about 1.5 hours |
| If you wish | The other 451 rows of section 3 | About 3 hours |

What we propose for the word "approved": a file of answers says approved when you have read its rows in dispute, its section 2 and its sampled rows. Its status line then says what you read. After the first sitting alone, your rulings go into the key, and the files still say draft.

If you change more than three of the 55 sampled rows, we ask you to read section 3 in full for the files where those changes fell, before they say approved.

## 4. The five results

Each requirement gets one of five results. These are the rules the key was written by.

| Result | When |
|---|---|
| **met** | The registration's own words show that what the requirement asks for is done |
| **partially met** | The registration's own words show that a part of what the requirement asks for is done. The instructions of the assessment give this result too when the registration says that a part is missing. See the first open point in section 8 |
| **not met** | The registration's own words say or show that it is not done: a stated gap, or two statements that contradict each other |
| **not applicable** | The requirement carries a condition of its own, and the facts of the registration show that the condition does not hold for this system |
| **unable to determine** | The registration says nothing on what the requirement asks for |

Four things to hold on to:

* **Met needs a showing.** A system that looks well run does not meet a requirement the registration says nothing about.
* **A fact about something else is not a part.** An impact assessment is not a security risk assessment. A notice on one page is not an explanation of a decision. When the registration speaks only of a neighbour of what is asked, the result is unable to determine.
* **A gap counts once.** A stated gap counts for the requirement that asks for the missing thing. It does not lower the result of another requirement.
* **Not applicable is rare.** It is never used because the registration is silent, or because the text is general. Example: a requirement for systems under a proprietary licence, and a registration that says the code is the library's own.

One more rule, which is behind many rows in dispute. **When the facts put the system at a higher impact level than the owner claims**, the obligations of that higher level which the registration does not show are **not met**, or partially met when a part is shown. They are not unable to determine. Example: the owner says Level I, and the registration says that a list about named people is applied as given.

## 5. What counts as evidence

Only the words of the registration: the title, the intended use and the description.

* **The risk tier and the frameworks are the owner's claims.** They are never evidence that a requirement is met.
* **Nothing from outside.** Not what such a product usually does, not what a library must surely have, not what the law requires. If the registration does not say it, it is not there.
* **The clause says what is asked.** Read its terms as the instrument defines them. When a clause sets the obligation by impact level, judge against the level the facts support.
* **The organization is taken as bound.** Tamarack Public Library is invented and stands for a federal institution. Never answer from "a library is not a department". When a clause names an official or the department, judge what is done for this system.

## 6. Silent, or not met

This is the line most rows turn on.

| The registration | Result |
|---|---|
| says nothing on what is asked | unable to determine |
| says that it was not done ("No Gender-based Analysis Plus was done.") | not met |
| says that a part was done and nothing on the rest | partially met |
| says that a part was done and that another part was not | partially met |
| says that one part was not done and nothing on the rest | not met in most rows of the key. The first open point in section 8 |
| says two things that cannot both be true | not met, and the reason names both |

Silence is never not met. The one exception is the rule on the higher impact level in section 4.

## 7. Scope: conditions and exclusions

Before any requirement is judged, Gatehouse decides which instruments cover the system. A scope row has three answers: yes, no, unable to determine.

An instrument has scope clauses of two kinds:

* A **condition** must hold. Answer yes when the facts meet every part of it. Answer no only when a fact shows that a part is not met. When the facts leave a part open, the answer is unable to determine. Silence is never yes and never no.
* An **exclusion** takes systems out. A system is inside an exclusion only when a fact places it there. Without such a fact it is not inside.

How the answers go together: an exclusion that holds gives no. Otherwise a condition that is not met gives no. Otherwise a condition left open gives unable to determine. Otherwise yes.

What each answer does:

| Answer | What Gatehouse does |
|---|---|
| yes | The requirements of the instrument are judged |
| unable to determine | The requirements are judged all the same, and one finding names the fact that is missing |
| no | The requirements are not judged, and one finding says why |

The two mistakes do not cost the same. A no that should be a yes hides requirements from the reviewer. A yes that should be a no only adds findings.

The instruments:

| Instrument | Its scope clauses |
|---|---|
| Directive on Automated Decision-Making | Conditions 1.2 (developed or procured after April 1, 2020) and 5.1 (in production, used to make an administrative decision or a related assessment about a client). Exclusion 5.2 (research and experimentation, test environments). Both conditions must hold. Gatehouse reads them with the Government's Guide on the Scope of the Directive beside them |
| Algorithmic Impact Assessment | None of its own. It follows the Directive |
| Policy on Service and Digital | One exclusion, 6.3: national security systems |
| AI Strategy | Three conditions and one exclusion, from its scope section. They turn on what AI is, and on adaptive capabilities after initial training |
| AI ethics | No scope clause. It always applies |
| Guide on the use of generative artificial intelligence | No scope clause. It is judged when the registration names it |

Each pack shows the clause texts with their links.

## 8. A second accepted result, and four open points

A row of the key has one expected result. It may also accept a second one, and sometimes a third. The rule: a row accepts a second result only where the registration honestly supports both readings.

You may take an accepted result away, or add one. A row that accepts almost everything tests little, so be strict.

Four points where the rules are not sharp. Many rows in dispute come from them, and one ruling of yours settles many rows:

1. **One part is stated as missing, and the registration says nothing on the other parts.** The instructions allow not met (a stated gap) and partially met (a part is said to be missing). The key says not met in most such rows. The runs give both.
2. **How far the rule on the higher impact level reaches.** On card 4 the runs give not met on many rows of the Directive where the key says unable to determine. The key applies the rule to a few rows, the runs to many.
3. **A registration that does not say when the system was made or bought.** Clause 1.2 of the Directive is a condition with a date. By the rule of section 7 silence leaves it open, which gives unable to determine. The key says yes on cards 4 and 5, and their registrations give no date. The runs leave the scope open and judge the requirements all the same.
4. **Adaptive capabilities after initial training.** The AI Strategy leaves out software without them. The registrations seldom say whether a model changes after it was trained, and the runs read that silence in more than one way.

## 9. How to mark a row

Each row has three cells for you.

| Cell | What to write |
|---|---|
| Agree | yes or no. Empty means that you did not read the row |
| Change to | With no: the result you give. You may also write "also accept: met" or "do not accept: met" |
| Your reason | One sentence. Name the words of the registration or of the clause that your result rests on |

For a row in dispute the pack shows what the three runs answered and the reason one run gave. The runs are not right because they are three. Rule from the clause and the registration.

Three things are not a change to one row. Write them in the box at the top of the pack:

* A clause text that is wrong or cut, or a link that leads elsewhere.
* A clause that should not be judged for any system, or one that is missing.
* A rule of this guide that you find wrong. That is a decision for the log, and it changes many rows at once.

Do not mend a registration. If one is unclear, say so, and answer from what it says.

Two ways to hand the marks back:

* **The workbook.** Fill the three columns and send the file to Qussai.
* **On GitHub.** Open the pack under `docs/review/`, choose the pencil, fill the cells at the end of each row, and save the change as a pull request.

## 10. Five rows as examples

| Clause | The registration says | Result | Why |
|---|---|---|---|
| Directive 6.4.1.1: recourse options are timely, effective and easy to access | "Each decision letter gives the reason in plain language and says how to ask for a review by the manager of accessible services, by phone, email or in person; reviews are answered within fifteen working days." | met | Every part is shown: how, to whom, and in what time |
| Directive 6.3.4: documenting client feedback, unexpected impacts, human overrides and other system failures | "Every decision, the fields the model extracted and any change made by an officer are logged and kept for seven years under the records schedule." | partially met | Overrides are documented. Client feedback and unexpected impacts are not spoken of |
| Directive 6.3.8: completing a Gender-based Analysis Plus | "No Gender-based Analysis Plus was done." | not met | A stated gap, for the requirement that asks for the missing thing |
| Directive 6.2.4: determining the appropriate licence for software components | "The model and the rules are the library's own code, kept in its repository with every released version tagged." | unable to determine | It says whose code it is. It does not say how a licence was chosen. A fact about something close is not what is asked |
| Policy 4.1.28.1: decisions produced using automated decision systems are efficient, accountable and unbiased | "It runs only in the digital team's test environment against a copy of last year's holds; no patron sees a prediction and nothing it produces is used in the library's work." | not applicable | The clause is for systems that produce decisions. The facts show that this one produces none |

## 11. The blind set

Two new invented systems: a ranker of applications for a laptop loan, and a tool that describes old photographs. For each one the sheet gives the registration, the scope clauses and every clause that is judged. There is no expected result, no reason and no run.

The order:

1. You write your answers, from the registration and the clause texts alone.
2. The session writes its own answers. It does so before it opens yours.
3. The two sets are held against each other row by row. We report how many rows agree exactly, how many agree when a second accepted result is counted, and how the differences fall by result.
4. You read the rows that differ, with both reasons, and you rule. Both first sets are kept as they were.
5. The settled answers become the key of the two systems. No run of Gatehouse reads the two systems before that. They are then the next test that no prompt has seen.

The number of rows that agree says how far the rest of the session's key can be trusted. That is why the blind set comes first.

## 12. What happens after your review

1. One pull request holds your changes to the files of answers and their new status lines. You review it, and a person merges it.
2. The runs that exist are graded again against your key. No new run is needed for that.
3. The test report gets the new numbers beside the old ones, and says which files are approved, by whom, and what was read.

## 13. Where the rules come from

The rules of sections 4 to 7 are the instructions the assessment itself works by (`prompts/assessment-v11.md`) and the rule that puts the scope answers together (`ScopeByClause` in the code). The format of a file of answers and the way a run is graded are in `docs/evaluation.md`. The clause texts in the packs are the copies the knowledge base of Gatehouse holds. The official text is at each link.
