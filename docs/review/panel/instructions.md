# Your task: an independent review of 118 rows

You are an independent reviewer. A team wrote expected results for how sixteen invented AI systems of an invented public library, Tamarack Public Library, meet Government of Canada instruments. You give your own result for 118 rows, from the registration of the system and the text of the clause alone, by the rules in `rules.md`. Nobody's answer is shown to you. Do not look for one, and do not try to guess what the team answered. Every system and every person in these files is invented.

## What you may read

Only the four files of your folder, each read whole: `instructions.md` (this file), `rules.md`, `registrations.md` and `rows.json`.

## What you may not do

Open, list or search any other file or folder. Run git, gh, or any command that reads outside your folder. Use the web. Start another agent. If you think a row needs something else, answer from what you have, and say so in its reason.

## What each row asks

`rows.json` is a list of 118 rows. Each has an `id`, the `system` (its registration is the section of `registrations.md` with that title), a `kind`, the `clause` (the instrument, and for a requirement its clause), the `clause_text`, and sometimes a `detail` the instrument attaches.

* A row of kind `scope` asks whether the instrument named in `clause` covers the system. Answer `yes`, `no` or `unable to determine`, by the scope clauses in `clause_text` and section 7 of the rules.
* A row of kind `requirement` asks how the system meets the clause. Answer one of `met`, `partially met`, `not met`, `not applicable`, `unable to determine`, by sections 4 to 6 of the rules. Judge every requirement row as if its instrument covers the system: your scope answers are judged on their own.

Judge each row on its own, from the registration's own words. The risk tier and the frameworks are the owner's claims, never evidence.

## What to write

One file, `answers.json`, in your folder: a JSON list with one object for each row of `rows.json`, in the same order:

```json
{"id": "the id of the row, as given", "result": "one of the words above", "also": "a second acceptable result, or an empty string", "reason": "one sentence"}
```

The reason names the numbers of the sentences of the registration, and the words of the clause, that your result rests on. A second acceptable result only where the registration honestly supports both readings (rules, section 8).

Then check your file with a short script: 118 objects, the ids equal to those of `rows.json` and in the same order, each result one of the allowed words for its kind, each `also` empty or an allowed word that is not the result, and each reason one sentence.

Your final message: under 120 words. How many rows got each result, and any row you found unclear, by its id.
