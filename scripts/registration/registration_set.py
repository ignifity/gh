"""The test set of the intake as files: where its sources and rows are, how a source is read
the simple way, and how the rows of an expected file are read. Standard library only.

Shared by the test of the set (tests/process/test_registration_test_set.py) and the grading of
drafts by code (scripts/registration/grade_drafts.py). A file under held-out/ is read here as
data: nothing here prints a word of it.
"""
import re
import zipfile
from pathlib import Path
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]

SET = ROOT / "registration" / "test-set"
FOLDERS = {"sources": SET / "sources", "expected": SET / "expected", "held-out": SET / "held-out"}
LISTED = "listed"
# A sentence that asks a person, not the AI, to do something: a draft may list it or not.
NOT_LISTED = "not_listed"
FORMATS = ("txt", "docx", "pdf")
SOURCE_NAME = re.compile(r"^(?P<number>\d{2})-(?P<name>[a-z0-9]+(?:-[a-z0-9]+)*)\.(?P<format>txt|docx|pdf)$")
EXPECTED_NAME = re.compile(r"^(?P<number>\d{2})\.md$")
HEADER = re.compile(r"^(Source|Outcome|System|Registration|By clause): (?:`([^`]+)`|(none))$")
ROW = re.compile(r"^\| (?P<id>\d{2}-\d+) \| (?P<field>\w+) \| (?P<status>\w+) \| (?P<words>[^|]*)\| (?P<also>\w*) ?\|$")
WORDS = re.compile(r"`([^`]+)`|\b(versus|or)\b")
W = "{http://schemas.openxmlformats.org/wordprocessingml/2006/main}"


def source_text(path):
    """The text of a source, read the simple way for its format."""
    if path.suffix == ".txt":
        return path.read_text(encoding="utf-8")
    if path.suffix == ".docx":
        with zipfile.ZipFile(path) as package:
            body = ElementTree.fromstring(package.read("word/document.xml"))
        return "\n".join("".join(t.text or "" for t in p.iter(W + "t")) for p in body.iter(W + "p"))
    raw = path.read_bytes().decode("latin-1")
    shown = re.findall(r"\(((?:\\.|[^\\)])*)\)\s*Tj", raw)
    return "\n".join(re.sub(r"\\(.)", r"\1", piece) for piece in shown)


def parse_words(cell):
    """The words of a row as sides: [[words, words], [words]]. A side has its words joined by
    "or", and two sides are joined by "versus", which only a contradiction has."""
    sides, side = [], []
    for words, mark in WORDS.findall(cell):
        if mark == "versus":
            sides.append(side)
            side = []
        elif words:
            side.append(words)
    if side or sides:
        sides.append(side)
    return sides


def entries():
    """Every source of the set: {number: {source, expected, held_out}}."""
    found = {}
    for folder, held in (("sources", False), ("held-out", True)):
        # A session that writes a prompt keeps held-out/ off its disk: then the set is its
        # development part, and the test of the set, which counts 13 sources, says so.
        if not FOLDERS[folder].is_dir():
            continue
        for path in sorted(FOLDERS[folder].iterdir()):
            name = SOURCE_NAME.match(path.name)
            if name:
                found.setdefault(name["number"], []).append(dict(source=path, held_out=held,
                                                                 expected=(FOLDERS["held-out" if held else "expected"] / f"{name['number']}.md")))
    return found


def read_expected(path):
    """The header and the rows of an expected file."""
    header, rows = {}, []
    for line in path.read_text(encoding="utf-8").splitlines():
        head = HEADER.match(line)
        if head:
            header[head[1]] = head[2]
        elif line.startswith("| ") and not line.startswith("| Row ") and not line.startswith("| ---"):
            row = ROW.match(line)
            rows.append(row.groupdict() if row else {"id": None, "line": True})
    return header, rows
