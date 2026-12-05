"""Checks what a publish of the hub holds, before any image is built from it.

    dotnet publish src/Gatehouse.Hub/Gatehouse.Hub.csproj -c Release -o <folder>
    python ops/check_published_hub.py <folder>

The Dockerfile of the hub runs the same publish and the image is that folder. The hub reads
three kinds of files from it at start: the prompt files, the register entries an evaluation run
may name in place of a card (docs/spoke-design.md, decisions 11 and 24), and the measures of the
organization (decision 29). This holds the folder against the repository:

* every prompt file is there, byte for byte;
* every register entry is there, byte for byte, in one flat folder: the entries of the board
  (register/*.json) and the ones kept off it (register/off-board/*.json);
* nothing else of the register is there. The expected findings (register/expected) are what a
  run is graded against, so they must never be where the hub runs;
* every measure of the organization is there, byte for byte, in one flat folder (measures/*.json),
  and nothing else is in that folder: the thresholds the hub holds a system against are the
  files a pull request put in the repository.

* of the intake, the schema of a draft registration and the checklist
  (registration/draft-v1.schema.json, registration/checklist.json) are there, byte for byte,
  and so is every development source of the test set (registration/test-set/sources/): the
  files there whose name ends in .txt, .docx or .pdf. Nothing else of that folder is there: the
  expected rows of the test set, the cases of the tests and the held out sources must never be
  where the hub runs. The door and the hub draft from any source the image holds, so a held
  out source stays out of the image until the slice that reads it once. The files are held
  byte against byte and nothing of them is printed but their names.

It prints what it found and ends with 1 when anything is wrong.
"""

import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def source_entries(root):
    """The register entries of the repository by file name, and the names that stand twice."""
    files = sorted((Path(root) / "register").glob("*.json")) + sorted((Path(root) / "register" / "off-board").glob("*.json"))
    by_name, twice = {}, []
    for file in files:
        if file.name in by_name:
            twice.append(file.name)
        by_name[file.name] = file
    return by_name, twice


SOURCE_ENDINGS = (".txt", ".docx", ".pdf")
SOURCES = "registration/test-set/sources"


def registration_files(root):
    """What the hub ships of registration/, by its place in the published hub, and the places
    two files of the repository would both take. The schema of a draft, the checklist and the
    development sources of the test set, each at its own place. No held out source."""
    folder = Path(root) / "registration"
    shipped, twice = {}, []
    for name in ("draft-v1.schema.json", "checklist.json"):
        if (folder / name).is_file():
            shipped[f"registration/{name}"] = folder / name
    for file in sorted((folder / "test-set" / "sources").glob("*")):
        if file.is_file() and file.suffix in SOURCE_ENDINGS:
            shipped[f"{SOURCES}/{file.name}"] = file
    # A held out source has the name of no development source: both would be one file of the
    # hub on the day the held out ones ship.
    for file in sorted((folder / "test-set" / "held-out").glob("*")):
        if file.is_file() and file.suffix in SOURCE_ENDINGS and f"{SOURCES}/{file.name}" in shipped:
            twice.append(f"{SOURCES}/{file.name}")
    return shipped, twice


def check(published, root=ROOT):
    """The list of what is wrong with the published folder. Empty when it is right."""
    published, root = Path(published), Path(root)
    problems = []
    if not published.is_dir():
        return [f"{published} is not a folder"]

    prompts = sorted((root / "prompts").glob("*.md"))
    if not prompts:
        problems.append("the repository has no prompt file under prompts/")
    for prompt in prompts:
        copy = published / "prompts" / prompt.name
        if not copy.is_file():
            problems.append(f"prompts/{prompt.name} is not in the published hub")
        elif copy.read_bytes() != prompt.read_bytes():
            problems.append(f"prompts/{prompt.name} in the published hub is not the file of the repository")

    entries, twice = source_entries(root)
    for name in twice:
        problems.append(f"two register entries are named {name}: the hub holds them in one folder")
    if not entries:
        problems.append("the repository has no register entry")
    for name, entry in entries.items():
        copy = published / "register" / name
        if not copy.is_file():
            problems.append(f"register/{name} is not in the published hub")
        elif copy.read_bytes() != entry.read_bytes():
            problems.append(f"register/{name} in the published hub is not the file of the repository")

    folder = published / "register"
    if folder.is_dir():
        for item in sorted(folder.rglob("*")):
            where = item.relative_to(published).as_posix()
            if item.is_dir():
                problems.append(f"{where} is a folder: the hub reads the entries from one flat folder")
            elif item.parent != folder or item.name not in entries:
                problems.append(f"{where} is in the published hub and is not a register entry")

    # The measures of the organization (essential outcome 6): each file of measures/ is in the
    # published hub as it is in the repository, and nothing else is in that folder. A threshold
    # the hub holds a system against is then one a pull request put there.
    measures = {file.name: file for file in sorted((root / "measures").glob("*.json"))}
    for name, measure in measures.items():
        copy = published / "measures" / name
        if not copy.is_file():
            problems.append(f"measures/{name} is not in the published hub")
        elif copy.read_bytes() != measure.read_bytes():
            problems.append(f"measures/{name} in the published hub is not the file of the repository")

    folder = published / "measures"
    if folder.is_dir():
        for item in sorted(folder.rglob("*")):
            where = item.relative_to(published).as_posix()
            if item.is_dir():
                problems.append(f"{where} is a folder: the hub reads the measures from one flat folder")
            elif item.parent != folder or item.name not in measures:
                problems.append(f"{where} is in the published hub and is not a measure of the repository")

    # The intake: the schema of a draft, the checklist and the sources of the test set, and
    # nothing else of that folder. A repository without the folder ships nothing of it. Only
    # the name of a file is said: a source is content, and a held out one above all.
    shipped, twice = registration_files(root)
    for where in twice:
        problems.append(f"a held out source has the name of the development source {where}")
    for where, file in shipped.items():
        copy = published / where
        if not copy.is_file():
            problems.append(f"{where} is not in the published hub")
        elif copy.read_bytes() != file.read_bytes():
            problems.append(f"{where} in the published hub is not the file of the repository")

    folder = published / "registration"
    if folder.is_dir():
        for item in sorted(folder.rglob("*")):
            where = item.relative_to(published).as_posix()
            if item.is_file() and where not in shipped:
                problems.append(f"{where} is in the published hub and is not a file the hub ships of the intake")

    # The answers, wherever a build might put them.
    answers = {file.name for file in (root / "register" / "expected").rglob("*.md")}
    for item in sorted(published.rglob("*")):
        where = item.relative_to(published).as_posix()
        if item.is_dir() and item.name == "expected":
            problems.append(f"{where} is in the published hub: the expected findings must never ship")
        elif item.is_file() and item.name in answers and item.parent.name != "prompts":
            problems.append(f"{where} is in the published hub: it has the name of a file of expected findings")
    return problems


def main(arguments):
    if len(arguments) != 1:
        print("usage: python ops/check_published_hub.py <the folder dotnet publish wrote>")
        return 1
    problems = check(arguments[0])
    entries, _ = source_entries(ROOT)
    if problems:
        for problem in problems:
            print(f"WRONG: {problem}")
        return 1
    print(f"The published hub holds {len(list((ROOT / 'prompts').glob('*.md')))} prompt files, "
          f"{len(entries)} register entries, {len(list((ROOT / 'measures').glob('*.json')))} measures "
          f"and {len(registration_files(ROOT)[0])} files of the intake, "
          "each the file of the repository, and none of the expected findings.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
