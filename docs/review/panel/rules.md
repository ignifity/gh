# The rules, from docs/review-guide.md

## 4. The five results

Each requirement gets one of five results. These are the rules the key was written by.

| Result | When |
|---|---|
| **met** | The registration's own words show that what the requirement asks for is done |
| **partially met** | The registration's own words show that a part of what the requirement asks for is done. |
| **not met** | The registration's own words say or show that it is not done: a stated gap, or two statements that contradict each other |
| **not applicable** | The requirement carries a condition of its own, and the facts of the registration show that the condition does not hold for this system |
| **unable to determine** | The registration says nothing on what the requirement asks for |

Four things to hold on to:

* **Met needs a showing.** A system that looks well run does not meet a requirement the registration says nothing about.
* **A fact about something else is not a part.** An impact assessment is not a security risk assessment. A notice on one page is not an explanation of a decision. When the registration speaks only of a neighbour of what is asked, the result is unable to determine.
* **A gap counts once.** A stated gap counts for the requirement that asks for the missing thing. It does not lower the result of another requirement.
* **Not applicable is rare.** It is never used because the registration is silent, or because the text is general. Example: a requirement for systems under a proprietary licence, and a registration that says the code is the library's own.

One more rule. **When the facts put the system at a higher impact level than the owner claims**, the obligations of that higher level which the registration does not show are **not met**, or partially met when a part is shown. They are not unable to determine. Example: the owner says Level I, and the registration says that a list about named people is applied as given.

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
| says that one part was not done and nothing on the rest | not met or partially met: the rules leave this open. Choose by your reading of the registration, and say in the reason which reading you took |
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


## 8. A second acceptable result

You give one result for each row. You may give a second acceptable result only where the registration honestly supports both readings. A row that accepts almost everything tests little, so be strict.
