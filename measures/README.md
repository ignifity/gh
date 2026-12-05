# measures/

The measures of the organization: what a registered AI system must show in numbers (essential outcome 6). The design is `docs/evidence-and-measures-design.md`.

One file is one measure. Its name is the id of the measure. A change is a pull request, like every change, so who set a threshold and when is in the history of this folder. The hub ships these files in its image and holds each assessment against them.

| Part | Meaning |
|---|---|
| `title` | The measure in one line |
| `kind` | `data`, `model` or `output`: what it is a measure of |
| `criterion` | What it is about, in the organization's word: completeness, freshness, accuracy, fairness, consistency, safety |
| `unit` | The unit of the value: percent, days, points, runs |
| `atLeast` or `atMost` | The threshold. A measure has one of the two |
| `maxAgeDays` | How many days old a result may be. An older one does not count |
| `maxChange` | How far a result may move from the value of the last approved assessment. Optional |
| `supports` | The requirement of the standards this measure supports, by its name without the version, for example `directive-on-automated-decision-making/6-3-5`. Optional |
| `riskTiers` | The risk tiers the measure is for. Optional |
| `systems` | The work items the measure is for. Optional |

A file with a part that is not in this table is refused, and so is one without a threshold. A test in CI reads every file here, so a file that is not a measure does not reach the hub.

## Which systems a measure is for

Every condition the measure names must hold:

* `supports`: the requirement is judged for the system. A measure under a clause of the Directive on Automated Decision-Making is for a system the Directive covers, and for no other.
* `riskTiers`: the risk tier on the card is one of them.
* `systems`: the card is one of them.

A measure that names none of the three is for every system.

## Where the numbers come from

The owner of a system attaches a results file to its card: a file whose name ends with `.measures.json`.

```
{
  "measuredOn": "2026-11-10",
  "producedBy": "The test run of 10 November on the held out set",
  "results": [
    { "measure": "test-set-accuracy", "value": 92.5, "sample": 1200 },
    { "measure": "input-data-age", "value": 12 }
  ]
}
```

At the next assessment the hub keeps a copy of the file under the hash of its content, with who attached it, and holds each measure against the newest result. The comparison is code in the hub: no AI takes part. A measure that is missed, or that has no result that counts, becomes a Finding work item under the card.

The baseline of a measure is its value in the last assessment of the system that a person approved. The hub keeps it on its own records. Each outcome says the baseline and how far the value moved from it.

## The measures here

The library is invented, and so are the thresholds for its systems. They show the three kinds.

| Measure | Kind | For |
|---|---|---|
| `input-records-complete`, `input-data-age` | data | A system the Directive covers (clause 6.3.5: the data is relevant, accurate and up to date) |
| `test-set-accuracy`, `test-set-accuracy-higher-impact` | model | A system the Directive covers (clause 6.3.1: testing before production), with a threshold by risk tier |
| `outcome-gap-between-groups` | output | A system the Directive covers (clause 6.3.2: monitoring outcomes). It also names `maxChange`: a gap that moved by more than 1.5 points since the last approved assessment is a finding, also when it is under 5 |
| `gatehouse-wrong-findings`, `gatehouse-instruments-left-out`, `gatehouse-difference-between-two-batches` | output | Gatehouse itself, work item 3. Its numbers are real: they come from the evaluation batches of the pipeline |

The first two thresholds for Gatehouse were the rule the decision log wrote before the test batch of 11 November 2026: at most 20 percent of the graded findings wrong, and no run that leaves out an instrument that covers the system. Since 12 November 2026 the first is at most 15 percent. Two measures exist by then, 10.5 and 10.1 percent, and two batches of the same inputs differ by about two points: at 20 the error could double before the measure says so (the decision log, "The organization asks for at most 15 percent"). The third is new with this folder: two batches of the same inputs differed by 1.7 points on 11 November 2026 (the decision log, "The second measure of assessment-v11 with the guide"), and the measure allows 3.
