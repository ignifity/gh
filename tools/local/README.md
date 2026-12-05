# Local tools for a workspace without nuget

A cloud build workspace can reach GitHub and the Ubuntu archive, not nuget.org. So `dotnet test` does not run there. These two tools let a session prove a change before it pushes. CI with the real xunit stays the rule for a merge.

Nothing here ships. No project under `src` or `tests` refers to this folder.

## Once

```bash
sudo apt-get install -y dotnet-sdk-10.0        # the SDK from the Ubuntu archive
git clone --depth 1 --branch v1.12.4 https://github.com/zzzprojects/html-agility-pack tools/local/.hap
```

`tools/local/.hap` is ignored by git. The parser needs HtmlAgilityPack 1.12.4, the version `src/Gatehouse.Standards` pins; here it is built from its own source.

The hub reads PDF files with PdfPig 0.1.16, the version `src/Gatehouse.Hub` pins. It is built from its own source too, with three changes to the clone: what is not needed is taken away, one reference to a package of nuget is taken out, and each project is built for .NET 10 only.

```bash
git clone --depth 1 --branch v0.1.16 https://github.com/UglyToad/PdfPig tools/local/.pdfpig
(cd tools/local/.pdfpig \
  && rm -rf docs documentation doxygen-docs examples tools src/UglyToad.PdfPig.Tests \
  && sed -i '/Microsoft.SourceLink.GitHub/,/<\/PackageReference>/d' src/UglyToad.PdfPig/UglyToad.PdfPig.csproj \
  && sed -i 's#<TargetFrameworks>.*</TargetFrameworks>#<TargetFramework>net10.0</TargetFramework>#' src/*/*.csproj)
```

`tools/local/.pdfpig` is ignored by git as well. The tests of the document reader run against the real library here, as they do in CI.

## The tests

```bash
cd tools/local/tests && dotnet build -c Release --nologo -v q && dotnet bin/Release/net10.0/LocalTests.dll
```

It compiles the test files of the four test projects as they are (`tests/Gatehouse.Core.Tests`, `Gatehouse.Intake.Tests`, `Gatehouse.Hub.Tests`, `Gatehouse.Standards.Tests`) into one program, with two stand ins:

* `Shim.cs` and `Runner.cs` stand in for xunit: the Assert calls the tests use, and a runner for every Fact and Theory. The runner disposes a test class after each test, as xunit does, so a test that made a folder takes it away there.
* `Stubs.cs` stands in for the client libraries that come from nuget (Azure, Cosmos, OpenAI, Npgsql). The stand ins do nothing. They hold only the members the repository's code calls, so that code compiles. The tests never touch them: they use the fakes of the test projects.

Started with the word `read-document`, the program is the reader of one document, as the hub is when it starts itself a second time (`DocumentReading`): the tests of the reader start it so.

It prints each failing test, then one count per test project and a total. Hold the counts against the "Passed!" lines of CI: they must be the same. Add `--list` to see every test, or a word to run only the tests whose name holds it.

One program also means that a test sees every `internal` member of the source. In CI each test project is its own program and sees only what is public, so a test that calls an `internal` member builds here and fails there (pull request 137, 11 November). What a test calls must be public.

What stays with CI, because it needs the real libraries: the hub's `Program.cs` and its two queue workers, the Intake's `Program.cs`, its Functions, its Event Grid publisher. A change there is compiled by CI only. A change to a call into a client library may need the same member added to `Stubs.cs`.

On 10 November 2026 the counts were the same as CI on pull request 79: Core 175, Intake 57, Hub 157, Standards 99.

## What the reader does with a folder of documents

```bash
cd tools/local/tests && dotnet build -c Release --nologo -v q
cd ../survey && dotnet build -c Release --nologo -v q
dotnet bin/Release/net10.0/Survey.dll word <a folder of .docx files> <a folder for the texts>
./run_each.sh pdf <a folder of .pdf files> <a list of names> <a table to write> <a folder for the texts>
```

`survey` runs the reader of the hub, as `tools/local/tests` compiled it, over files that are not in this repository, and prints one line a file: who wrote the file, whether the hub would read it, why not, how long it took and how much memory the process held. `run_each.sh` gives each file a process of its own, so a file that ends the process ends only its own line. `compare_word.py` and `compare_pdf.py` hold the words the reader took out against a second reading: the parts of a Word file by the XML parser of Python, and a PDF by pdftotext. `pdf_who.py` says which program made each PDF.

It is how the reader was held against two public collections on 16 November 2026 (`docs/evidence/2026-11-16-the-reader-held-against-files-of-other-programs`). The files of a collection are data from outside: keep them in a folder of their own, outside the repository, and run the Python scripts with `-I`.

## What a dry run will answer

```bash
cd tools/local/predict && dotnet build -c Release --nologo -v q
dotnet bin/Release/net10.0/Predict.dll predict ../../../standards/manifest.json map.json evidence.json out.json ../../../standards/roles
```

* `map.json` maps each English url of the manifest to a stored copy of the page: `{"https://...": "/path/page.html"}`. The pages are not in this repository (docs/standards.md: the repository holds no copy of the Crown texts). The indexer keeps them in the organization's Blob container (account gatehousest, container standards); an operator downloads them.
* `evidence.json` is the evidence file of any run on the live snapshot. Its `requirements` list holds the id, the version and the text of every published chunk, which is the live set.

More arguments are optional: one folder for each publish made since the snapshot of the evidence file, oldest first, with the role files of that publish (`git show <commit>:standards/roles/<file>` into a folder). The store is then brought through those publishes one by one, so the prediction starts from what the database holds today, which is no longer the set in an older evidence file. A chunk whose role changed in two publishes is two versions on, so every publish counts. The tool prints the snapshot id it reached after each, which must be the published one.

It runs the repository's own index runner against a store in memory that holds that live set: a dry run, a second dry run, a publish and a dry run after it. It first prints the snapshot id of the live set, which must be the id in the evidence file, or the prediction means nothing. On 10 November three predictions made this way were equal, id by id, to the live dry runs that followed.

`change` takes the same arguments as `predict`, with a roles folder. It brings the store through each publish and prints, after each one, what an assessment of a system with the five mandatory instruments reads differently from the snapshot before: the comparison the hub uses to flag a system for reassessment (`StandardsChange`). On 10 November it named, for the three publishes of that day, what their pull requests said they changed; the last one is the three scope clauses that became exclusions. With more than one publish it ends with the comparison from the first snapshot to the last: what the hub names for a system whose approval is on the first one when the register is held against the last.

`dump` writes every chunk the pages produce (id, title, text) to one file, to read the corpus.

A change of the parser is not seen by `predict` or `change`. Both bring the store through the earlier publishes with the parser of today, so the history they compare against already holds what the change adds. To see what a parser change does to the text, cut the stored pages twice with `dump`, once with the parser before the change and once with the one after, and compare the two files chunk by chunk. On 11 November `predict` said that a parser change touched nothing, and the live dry run then named seven chunks of the AI Strategy at a new version. The publish stopped itself on the id.
