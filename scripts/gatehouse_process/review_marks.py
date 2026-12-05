#!/usr/bin/env python3
"""Reads the marks of a reviewer and puts them into the files of answers. Standard library only.

The expected answers by clause (register/expected/by-clause) are a draft until a person has
reviewed them. The reviewer gets every row in a workbook, or in the packs under docs/review
(docs/review-guide.md, section 9), and writes three cells on a row: Agree (yes or no), with
no a result under "Change to", and a reason. This script reads those cells, holds each one
against the file of answers its row came from, and says what it found. Asked to, it writes
the changes into the files of answers.

  python scripts/gatehouse_process/review_marks.py marks --workbook review.xlsx
  python scripts/gatehouse_process/review_marks.py marks --packs docs/review
  python scripts/gatehouse_process/review_marks.py marks --workbook review.xlsx --apply
  python scripts/gatehouse_process/review_marks.py marks --workbook review.xlsx --apply --approve

What a mark means:

  nothing written    The row was not read. It stays as it is and is counted as not read.
  yes                The row stands as the reviewer read it.
  no                 "Change to" holds the result the reviewer gives, and "Your reason" one
                     sentence. The row gets that result, and the reason takes the place of
                     the old one.
  also accept: X     In "Change to", beside a result or alone: the row accepts X as a second
                     result from now on.
  do not accept: X   The row no longer accepts X.

What a change never does: the result a reviewer replaced is not kept as an accepted result,
unless the reviewer writes "also accept" for it. What the row accepted before stays accepted,
unless it is the new result or the reviewer takes it away.

A mark that cannot be read for sure is a problem: yes with another result, no with nothing to
change, a change with no reason, a word that is not a result, a row that no longer says what
the reviewer was shown, a scope answer turned to yes for an instrument the file has no rows
for. Every problem is printed, the script ends with 1, and nothing is written while one
stands. The script never guesses what a reviewer meant.

With --apply each file of answers a mark changed, or a reviewer read, gets the changed rows,
a status line, and a part "## Review" at its end that names every row the reviewer read and
what each changed row said before. Lines the reviewer did not change are left as they are,
byte for byte. The status says draft unless --approve is given: then it says who approved,
when, and how many rows of the file that person read. A file of which no row was read is
never set to approved. The pull request that holds the result is merged by a person.

The blind set (docs/review-guide.md, section 11) is two systems with no answers. The reviewer
writes answers, then the session writes its own before it opens the reviewer's, and the two
are held against each other:

  python scripts/gatehouse_process/review_marks.py blind --workbook review.xlsx --write docs/review/blind/answers
  python scripts/gatehouse_process/review_marks.py blind --compare docs/review/blind/answers

--write makes <system>.reviewer.md from the blind sheets, in the form of a file of answers.
It does so only when <system>.session.md is in the folder already: the session's own answers
are written and committed before the reviewer's are taken out of the marks, so the order can
be read in the history of the repository. The first answers of either are never written over.
--compare holds each <system>.reviewer.md against the <system>.session.md beside it and
prints: the rows both answered, the rows with the same result, the rows where the result of
one is a result the other accepts, Cohen's kappa (agreement beyond what two people who
answer by chance with these shares would reach), the table of results against results, and
every row that differs with both reasons.

A workbook is a file from outside. It is read as data: a part that declares a document type
or an entity is refused, and so is a part larger than 64 MB.
"""
from __future__ import annotations

import argparse
import datetime
import html
import re
import sys
import zipfile
from pathlib import Path
from xml.etree import ElementTree

sys.path.insert(0, str(Path(__file__).resolve().parent))

import grade_by_clause  # noqa: E402

ROOT = Path(__file__).resolve().parents[2]
ANSWERS = Path("register") / "expected" / "by-clause"
BLIND = Path("docs") / "review" / "blind"

MAIN = "{http://schemas.openxmlformats.org/spreadsheetml/2006/main}"
RELATION = "{http://schemas.openxmlformats.org/officeDocument/2006/relationships}"
PACKAGE = "{http://schemas.openxmlformats.org/package/2006/relationships}"
MAX_PART = 64 * 1024 * 1024

YES = ("yes", "y", "agree", "agreed")
NO = ("no", "n", "disagree", "disagreed")
TITLE = "# Expected findings by clause: "
INDEX_OF_A_PACK = "## For the person who puts the marks into the answers"
INDEX_OF_A_BLIND_SHEET = "## For the person who puts the answers into a file of answers"
REVIEW = "## Review"
DIRECTIVE_NAME = "Directive on Automated Decision-Making"
TOOL = "Algorithmic Impact Assessment"
DIRECTIVE = re.compile(r"^(?P<kind>also accept(?:ed|able)?|accept also|do not accept|don'?t accept)\b\s*:?\s*(?P<rest>.*)$", re.IGNORECASE)


class Problem(Exception):
    """A mark that cannot be read for sure."""


# ---- A workbook, read as data ----

def _part(archive, name):
    info = archive.getinfo(name)
    if info.file_size > MAX_PART:
        raise SystemExit(f"the workbook part {name} is larger than {MAX_PART // (1024 * 1024)} MB: not read")
    data = archive.read(name)
    if b"<!DOCTYPE" in data or b"<!ENTITY" in data:
        raise SystemExit(f"the workbook part {name} declares a document type or an entity: not read")
    return ElementTree.fromstring(data)


def _text_of(item):
    """The text of a string item: its own text, or the texts of its runs. The text that says
    how a word is spoken, which some workbooks keep beside it, is left out."""
    return "".join(node.text or "" for node in item.findall(MAIN + "t")) + "".join(
        node.text or "" for run in item.findall(MAIN + "r") for node in run.findall(MAIN + "t"))


def _column(reference):
    """The number of the column of a cell reference: "A1" gives 1, "AB7" gives 28."""
    number = 0
    for letter in reference:
        if not letter.isalpha():
            break
        number = number * 26 + (ord(letter.upper()) - ord("A") + 1)
    return number


def read_workbook(path):
    """The sheets of a workbook in their order: (title, {(row, column): value}). A value is a
    text, a number or a truth value. An empty cell is not in the sheet."""
    with zipfile.ZipFile(path) as archive:
        names = set(archive.namelist())
        book = _part(archive, "xl/workbook.xml")
        targets = {relation.get("Id"): relation.get("Target") for relation in _part(archive, "xl/_rels/workbook.xml.rels").iter(PACKAGE + "Relationship")}
        strings = []
        if "xl/sharedStrings.xml" in names:
            strings = [_text_of(item) for item in _part(archive, "xl/sharedStrings.xml").iter(MAIN + "si")]
        properties = book.find(MAIN + "workbookPr")
        date1904 = properties is not None and properties.get("date1904") in ("1", "true")
        sheets = []
        for sheet in book.iter(MAIN + "sheet"):
            target = targets[sheet.get(RELATION + "id")]
            name = target.lstrip("/") if target.startswith("/") else "xl/" + target
            cells = {}
            for row in _part(archive, name).iter(MAIN + "row"):
                for cell in row.iter(MAIN + "c"):
                    reference = cell.get("r")
                    if not reference:
                        continue
                    kind, value = cell.get("t", "n"), cell.find(MAIN + "v")
                    if kind == "inlineStr":
                        inline = cell.find(MAIN + "is")
                        found = _text_of(inline) if inline is not None else ""
                    elif value is None or value.text is None:
                        continue
                    elif kind == "s":
                        found = strings[int(value.text)]
                    elif kind == "b":
                        found = value.text == "1"
                    elif kind in ("str", "e", "d"):
                        found = value.text
                    else:
                        number = float(value.text)
                        found = int(number) if number == int(number) else number
                    if found != "":
                        cells[(int(re.sub(r"\D", "", reference)), _column(reference))] = found
            sheets.append((sheet.get("name"), cells))
        return sheets, date1904


def day_of(value, date1904=False):
    """A date as a person writes it. A number is the count of days a workbook keeps for a date."""
    if isinstance(value, bool) or value is None:
        return ""
    if isinstance(value, (int, float)):
        if not 20000 <= value <= 80000:
            raise SystemExit(f"the date of the review is the number {value}: write the date as text")
        day = datetime.date(1904 if date1904 else 1899, 1 if date1904 else 12, 1 if date1904 else 30) + datetime.timedelta(days=int(value))
        return f"{day.day} {day.strftime('%B %Y')}"
    return clean(value)


# ---- The files of answers, the titles and the rows ----

def clean(text):
    """One line of text for a cell: no line break, no bar, no space at an end."""
    return re.sub(r"\s+", " ", str(text).replace("|", "/")).strip()


def title_of(path):
    first = path.read_text(encoding="utf-8").splitlines()[0]
    if not first.startswith(TITLE):
        raise SystemExit(f"{path.name}: the first line does not start with \"{TITLE}\"")
    return first[len(TITLE):].strip()


def systems(root):
    """The systems that have answers: {title: stem}."""
    found = {}
    for path in sorted((Path(root) / ANSWERS).glob("*.md")):
        title = title_of(path)
        if title in found:
            raise SystemExit(f"two files of answers have the title {title}")
        found[title] = path.stem
    return found


def blind_systems(root):
    """The systems of the blind set: {title: stem}, from the registrations under docs/review/blind."""
    import json
    found = {}
    for path in sorted((Path(root) / BLIND).glob("*.json")):
        found[json.loads(path.read_text(encoding="utf-8"))["title"]] = path.stem
    return found


def shown(row):
    """A row of the answers as the reviewer was shown it."""
    return row["expected"] + ("" if not row["accept"] else "\nAlso accepted: " + ", ".join(row["accept"]))


def row_of(truth, key):
    """The row a key names: a scope row ("scope: <instrument>") or a requirement row."""
    if key.startswith("scope: "):
        return truth["scope"].get(key[7:]), grade_by_clause.SCOPE_WORDS
    return truth["rows"].get(key), grade_by_clause.RESULT_WORDS


# ---- The marks, from a workbook and from the packs ----

def _header(cells, row):
    return {clean(value): column for (at, column), value in cells.items() if at == row and isinstance(value, str)}


def _table(cells):
    """The row of the head of the table of a sheet, and its columns by name. None when the
    sheet has no table of rows."""
    for (row, column), value in sorted(cells.items()):
        if column == 1 and value == "No.":
            return row, _header(cells, row)
    return None, {}


def _under(names, *wanted):
    """The column whose name starts with the first of the wanted words that any name starts with."""
    for one in wanted:
        for name, column in sorted(names.items(), key=lambda item: item[1]):
            if name.lower().startswith(one):
                return column
    raise SystemExit("a sheet has no column \"" + wanted[0] + "\": the workbook is not the one that was sent")


def workbook_marks(path, root=ROOT):
    """Everything a reviewer wrote in a workbook: who, when, what was read, the marks of each
    system and the answers of each system of the blind set."""
    sheets, date1904 = read_workbook(path)
    packs, blind = systems(root), blind_systems(root)
    found = {"reviewer": "", "date": "", "read": "", "marks": {}, "blind": {}, "source": Path(path).name}
    for title, cells in sheets:
        head, names = _table(cells)
        system = cells.get((1, 1))
        if head is None or "Row of the answers" not in names and "Row" not in names:
            for (row, column), value in cells.items():
                if column == 1 and isinstance(value, str):
                    if value.startswith("Reviewed by"):
                        found["reviewer"] = clean(cells.get((row, 2), ""))
                    elif value == "Date":
                        found["date"] = day_of(cells.get((row, 2)), date1904)
                    elif value.startswith("What I read"):
                        found["read"] = clean(cells.get((row, 2), ""))
            continue
        last = max(row for row, _ in cells)
        text = lambda row, column: "" if cells.get((row, column)) is None else str(cells[(row, column)]).strip()  # noqa: E731
        if "Row of the answers" in names:
            if system not in packs:
                raise SystemExit(f"the sheet \"{title}\" is about \"{system}\", and no file of answers has that title")
            columns = [names["No."], names["Row of the answers"], _under(names, "expected"), _under(names, "agree"),
                       _under(names, "change to"), _under(names, "your reason")]
            found["marks"][packs[system]] = [
                {"no": text(row, columns[0]), "key": text(row, columns[1]), "shown": text(row, columns[2]),
                 "agree": text(row, columns[3]), "change": text(row, columns[4]), "reason": text(row, columns[5])}
                for row in range(head + 1, last + 1) if text(row, columns[1])]
        else:
            if system not in blind:
                raise SystemExit(f"the sheet \"{title}\" is about \"{system}\", and the blind set has no system of that title")
            columns = [names["No."], names["Row"], _under(names, "your result", "your answer"), _under(names, "also acceptable"),
                       _under(names, "your reason"), _under(names, "clause (", "clause")]
            found["blind"][blind[system]] = {"title": system, "rows": [
                {"no": text(row, columns[0]), "key": text(row, columns[1]), "result": text(row, columns[2]),
                 "accept": text(row, columns[3]), "reason": text(row, columns[4]), "clause": text(row, columns[5])}
                for row in range(head + 1, last + 1) if text(row, columns[1])]}
    return found


def _cells(line):
    parts = re.split(r"(?<!\\)\|", line.strip())
    return [part.strip().replace("\\|", "|") for part in parts[1:-1]]


def _plain(text):
    return html.unescape(re.sub(r"<br\s*/?>", "\n", text)).strip()


def _sheet_of_a_pack(path, index_heading):
    """The rows of one pack or blind sheet in Markdown: each row as {name of the column:
    text}, with its key, and the box at the top as {label: text}."""
    lines = path.read_text(encoding="utf-8").splitlines()
    if index_heading not in lines:
        raise SystemExit(f"{path.name}: the part \"{index_heading}\" is missing")
    start = lines.index(index_heading)
    index = {}
    for line in lines[start:]:
        found = _cells(line) if line.startswith("|") else []
        if len(found) == 2 and found[1].startswith("`"):
            index[found[0]] = found[1].strip("`")
    rows, box, names = [], {}, []
    for line in lines[:start]:
        if not line.startswith("|"):
            continue
        found = _cells(line)
        if found and found[0] == "No.":
            names = [clean(name) for name in found]
            continue
        if len(found) == 2 and not names:
            box[_plain(found[0])] = _plain(found[1])
            continue
        number = found[0].replace(" sample", "") if found else ""
        if number in index and len(found) == len(names):
            row = {name: _plain(cell) for name, cell in zip(names, found)}
            row["key"], row["no"] = index[number], number
            rows.append(row)
    missing = set(index) - {row["no"] for row in rows}
    if missing:
        raise SystemExit(f"{path.name}: the rows {', '.join(sorted(missing))} of its list are not in its tables. A row was cut or a bar was written into a cell")
    return rows, box


def _boxed(box, *starts):
    for label, value in box.items():
        if any(label.startswith(start) for start in starts):
            return value
    return ""


def pack_marks(folder, root=ROOT):
    """The marks a reviewer wrote into the packs themselves, and the answers written into the
    sheets of the blind set beside them."""
    folder = Path(folder)
    found = {"reviewer": "", "date": "", "read": "", "marks": {}, "blind": {}, "source": "the packs under " + folder.as_posix()}
    who, when, what = set(), set(), set()
    for path in sorted(folder.glob("*.md")):
        if path.name == "README.md":
            continue
        rows, box = _sheet_of_a_pack(path, INDEX_OF_A_PACK)
        found["marks"][path.stem] = [
            {"no": row["no"], "key": row["key"], "shown": row.get("Expected", ""), "agree": row.get("Agree", ""),
             "change": row.get("Change to", ""), "reason": row.get("Your reason", "")} for row in rows]
        if any(row.get("Agree") or row.get("Change to") or row.get("Your reason") for row in rows):
            who.add(_boxed(box, "Reviewed by")), when.add(_boxed(box, "Date")), what.add(_boxed(box, "What I read"))
    titles = {stem: title for title, stem in blind_systems(root).items()}
    for path in sorted((folder / "blind").glob("*.md")):
        rows, box = _sheet_of_a_pack(path, INDEX_OF_A_BLIND_SHEET)
        found["blind"][path.stem] = {"title": titles.get(path.stem, path.stem), "rows": [
            {"no": row["no"], "key": row["key"], "result": row.get("Your result", row.get("Your answer", "")),
             "accept": row.get("Also acceptable", ""), "reason": row.get("Your reason", ""),
             "clause": row.get("Clause", row.get("Instrument", ""))} for row in rows]}
        if any(row["result"] for row in found["blind"][path.stem]["rows"]):
            who.add(_boxed(box, "Answered by")), when.add(_boxed(box, "Date"))
    for name, values in (("reviewer", who), ("date", when), ("read", what)):
        values.discard("")
        found[name] = "; ".join(sorted(values))
    found["several"] = [name for name, values in (("reviewer", who), ("date", when)) if len(values) > 1]
    return found


# ---- What one mark asks of its row ----

def read_change(text, words, cell="Change to"):
    """The cell "Change to": the result it gives, the results to accept and the results to
    accept no longer."""
    result, add, drop, target = None, [], [], None
    for part in re.split(r"[;,\n()]|\s+(?:and|or)\s+", text):
        part = part.strip().strip(".").strip()
        if not part:
            continue
        found = DIRECTIVE.match(part)
        if found:
            target = drop if found.group("kind").lower().startswith("do") else add
            part = found.group("rest").strip()
            if not part:
                continue
        word = part.lower()
        if word not in words:
            raise Problem(f"\"{part}\" under {cell} is not one of: {', '.join(words)}")
        if target is not None:
            target.append(word)
        elif result is not None:
            raise Problem(f"{cell} gives two results: {result} and {word}")
        else:
            result = word
    return result, add, drop


def decide(mark, row, words):
    """What a mark asks of its row: {"mark": "not read", "agreed" or "changed"}, and for a
    change the row as it is to be. Raises Problem for a mark that cannot be read for sure."""
    agree, change, reason = mark["agree"].strip().lower().strip("."), mark["change"].strip(), clean(mark["reason"])
    if not agree and not change and not reason:
        return {"mark": "not read"}
    if not agree:
        raise Problem("Agree is empty and another cell is filled: write yes or no")
    if agree not in YES + NO:
        raise Problem(f"\"{mark['agree']}\" under Agree is not yes or no")
    seen = re.sub(r"\s*\n\s*", "\n", mark["shown"].replace("_x000D_", "")).strip()
    if seen and seen != shown(row):
        raise Problem("the row no longer says what the reviewer was shown: it says "
                      + shown(row).replace("\n", ". ") + ", and the reviewer saw " + seen.replace("\n", ". "))
    result, add, drop = read_change(change, words)
    if agree in YES:
        if result not in (None, row["expected"]):
            raise Problem(f"Agree says yes and Change to gives another result, {result}")
        result = None
        if not add and not drop:
            return {"mark": "agreed"}
    elif result is None and not add and not drop:
        raise Problem("Agree says no and Change to is empty")
    elif result == row["expected"] and not add and not drop:
        raise Problem(f"Agree says no and Change to gives the result the row has, {result}")
    expected = result or row["expected"]
    if expected in add:
        raise Problem(f"Change to accepts {expected}, which is the result of the row itself")
    both = sorted(set(add) & set(drop))
    if both:
        raise Problem(f"Change to accepts and does not accept {', '.join(both)}")
    accept = [word for word in row["accept"] if word != expected and word not in drop]
    accept += [word for word in dict.fromkeys(add) if word not in accept]
    if expected == row["expected"] and accept == row["accept"]:
        if agree in NO:
            raise Problem("Agree says no and Change to changes nothing: " + ", ".join(drop) + " is not accepted by the row")
        return {"mark": "agreed"}
    if not reason:
        raise Problem("a change needs a reason")
    why = reason if expected != row["expected"] else row["why"] + " Reviewer: " + reason
    return {"mark": "changed", "expected": expected, "accept": accept, "why": why}


def weigh(marks, root=ROOT):
    """Every mark held against its file of answers: for each system the rows, what each mark
    asks, and the problems."""
    weighed = {}
    for stem, rows in marks["marks"].items():
        path = Path(root) / ANSWERS / f"{stem}.md"
        if not path.is_file():
            raise SystemExit(f"there is no file of answers for {stem}")
        truth = grade_by_clause.load_truth(path)
        one = {"path": path, "truth": truth, "rows": len(truth["scope"]) + len(truth["rows"]),
               "agreed": [], "changed": [], "notRead": 0, "problems": [], "notes": []}
        seen = set()
        for mark in rows:
            row, words = row_of(truth, mark["key"])
            where = f"row {mark['no']} ({mark['key']})"
            if row is None:
                one["problems"].append(f"{where}: the file of answers has no such row")
                continue
            if mark["key"] in seen:
                one["problems"].append(f"{where}: the row is there twice")
                continue
            seen.add(mark["key"])
            try:
                decision = decide(mark, row, words)
            except Problem as problem:
                one["problems"].append(f"{where}: {problem}")
                continue
            if decision["mark"] == "not read":
                one["notRead"] += 1
            elif decision["mark"] == "agreed":
                one["agreed"].append(mark["key"])
            else:
                if mark["key"].startswith("scope: ") and decision["expected"] == "yes" and row["expected"] != "yes" and not _has_rows(truth, mark["key"][7:]):
                    one["problems"].append(f"{where}: the answer becomes yes, and the file has no row for a requirement of that instrument. "
                                           "Its rows are written first, with the reviewer")
                    continue
                if mark["key"].startswith("scope: ") and row["expected"] == "yes" and decision["expected"] == "no" and _has_rows(truth, mark["key"][7:]):
                    one["notes"].append(f"{where}: the answer becomes no. The rows of that instrument stay in the file: "
                                        "they are graded only when a run judges the instrument without need")
                one["changed"].append({"key": mark["key"], "no": mark["no"], "before": row, **decision})
        one["notRead"] += one["rows"] - len(seen)
        after = {name: row["expected"] for name, row in truth["scope"].items()}
        after.update({change["key"][7:]: change["expected"] for change in one["changed"] if change["key"].startswith("scope: ")})
        if any(change["key"] in ("scope: " + TOOL, "scope: " + DIRECTIVE_NAME) for change in one["changed"]) \
                and TOOL in after and DIRECTIVE_NAME in after and after[TOOL] != after[DIRECTIVE_NAME]:
            one["notes"].append(f"the scope answer of the {DIRECTIVE_NAME} becomes {after[DIRECTIVE_NAME]} and the one of the {TOOL}, "
                                f"which follows it, {after[TOOL]}: ask the reviewer whether both were meant")
        weighed[stem] = one
    return weighed


def _has_rows(truth, instrument):
    return any(name.startswith(grade_by_clause.slug(instrument) + "/") for name in truth["rows"])


# ---- The report, and the files ----

def report(marks, weighed, say=print):
    """Prints what the marks say. Returns the number of problems."""
    say(f"MARKS from {marks['source']}")
    say(f"reviewer: {marks['reviewer'] or '(not named)'} | date: {marks['date'] or '(not given)'} | read, as the reviewer says: {marks['read'] or '(not said)'}")
    totals = {"rows": 0, "read": 0, "agreed": 0, "changed": 0, "problems": 0}
    for stem, one in weighed.items():
        read = len(one["agreed"]) + len(one["changed"])
        say(f"{stem}: rows {one['rows']} | read {read} | agreed {len(one['agreed'])} | changed {len(one['changed'])} "
            f"| not read {one['notRead']} | problems {len(one['problems'])}")
        for change in one["changed"]:
            before = change["before"]
            say(f"  changed {change['no']} {change['key']}: {shown(before).replace(chr(10), '. ')} -> "
                f"{shown(change).replace(chr(10), '. ')} | {change['why']}")
        for note in one["notes"]:
            say(f"  note {note}")
        for name, count in (("rows", one["rows"]), ("read", read), ("agreed", len(one["agreed"])), ("changed", len(one["changed"])),
                            ("problems", len(one["problems"]))):
            totals[name] += count
    say(f"ALL: files {len(weighed)} | rows {totals['rows']} | read {totals['read']} | agreed {totals['agreed']} "
        f"| changed {totals['changed']} | problems {totals['problems']}")
    if totals["problems"]:
        say(f"PROBLEMS ({totals['problems']}). Nothing is written while one stands:")
        for stem, one in weighed.items():
            for problem in one["problems"]:
                say(f"  {stem} {problem}")
    return totals["problems"]


def _line_of(lines, key):
    """The number of the line of a row in a file of answers."""
    section = None
    for number, line in enumerate(lines):
        text = line.strip()
        if text.startswith("## "):
            section = text[3:].strip().lower()
        if not text.startswith("|") or section not in ("scope", "requirements"):
            continue
        first = grade_by_clause._cells(text)[0]
        if (section == "scope" and key == "scope: " + first) or (section == "requirements" and key == first.strip("`")):
            return number
    raise SystemExit(f"the row {key} was not found again in its file")


def status_line(old, name, date, read, rows, changed, approve):
    """The status of a file after a review. What the old status says about how the draft was
    written is kept."""
    if old.lower().startswith("draft"):
        written = old.split(". ", 1)[1] if ". " in old else ""
    else:
        written = "Before this review the status was: " + old
    counted = f"all {rows} rows" if read == rows else f"{read} of the {rows} rows"
    left = "" if read == rows else " The other rows stand as they were."
    if approve:
        return f"Status: approved by {name} on {date}. The reviewer read {counted} of this file and changed {changed}.{left} {written}".rstrip()
    return f"Status: draft, not approved. {name} read {counted} of this file on {date} and changed {changed}.{left} {written}".rstrip()


def applied(one, name, date, source, approve, said=""):
    """The text of a file of answers with the changes of a review, its status and the part
    "## Review". Lines that did not change are the lines of the file."""
    text = one["path"].read_text(encoding="utf-8")
    lines = text.split("\n")
    for change in one["changed"]:
        at = _line_of(lines, change["key"])
        pieces = lines[at].split("|")
        start = 2 if change["key"].startswith("scope: ") else 3
        if len(pieces) < start + 4:
            raise SystemExit(f"{one['path'].name}: the line of {change['key']} has too few cells")
        pieces[start:start + 3] = [f" {change['expected']} ", f" {', '.join(change['accept'])} ", f" {clean(change['why'])} "]
        lines[at] = "|".join(pieces)
    read = len(one["agreed"]) + len(one["changed"])
    at = next(number for number, line in enumerate(lines) if line.strip().lower().startswith("status:"))
    lines[at] = status_line(one["truth"]["status"], name, date, read, one["rows"], len(one["changed"]), approve)
    block = [f"### {name}, {date}", "",
             f"From {source}. Rows read: {read} of {one['rows']}. Rows changed: {len(one['changed'])}."
             + (f" What the reviewer says was read, of the whole review: {clean(said)}." if clean(said) else ""), "",
             "| Row | Mark | Before the review |", "|---|---|---|"]
    for key in one["agreed"]:
        block.append(f"| `{key}` | agreed | |")
    for change in one["changed"]:
        before = change["before"]
        block.append(f"| `{change['key']}` | changed | {clean(shown(before).replace(chr(10), '. '))}. Why: {clean(before['why'])} |")
    if any(lines[at:at + 3] == block[:3] for at in range(len(lines))):
        raise SystemExit(f"{one['path'].name}: this review is in the file already ({name}, {date}, from {source})")
    while lines and lines[-1] == "":
        lines.pop()
    if REVIEW not in lines:
        lines += ["", REVIEW, "", "Which rows a person read, and what a changed row said before. The grader does not read this part."]
    return "\n".join(lines + [""] + block) + "\n"


def apply_marks(marks, weighed, name, date, approve, say=print):
    """Writes every file a reviewer read. Each new file is first written beside the old one
    and read again with the reader of the grader: every row must be the row that was asked
    for, and every other row the row of before. Only when that holds for all of them does
    one take the place of its old file. Returns the paths written."""
    drafts = []
    try:
        for stem, one in weighed.items():
            if not one["agreed"] and not one["changed"]:
                continue
            draft = one["path"].with_name(one["path"].name + ".new")
            drafts.append((draft, one["path"]))
            draft.write_text(applied(one, name, date, marks["source"], approve, marks["read"]), encoding="utf-8")
            after = grade_by_clause.load_truth(draft)
            wanted = {change["key"]: (change["expected"], change["accept"], clean(change["why"])) for change in one["changed"]}
            for part, prefix in (("scope", "scope: "), ("rows", "")):
                if list(after[part]) != list(one["truth"][part]):
                    raise SystemExit(f"{one['path'].name}: the rows are not the rows of before, so nothing is written")
                for key, row in after[part].items():
                    before = one["truth"][part][key]
                    if (row["expected"], row["accept"], row["why"]) != wanted.get(prefix + key, (before["expected"], before["accept"], before["why"])):
                        raise SystemExit(f"{one['path'].name}: the row {key} did not come out as asked, so nothing is written")
            if after["approved"] != bool(approve):
                raise SystemExit(f"{one['path'].name}: the status did not come out as asked, so nothing is written")
        for draft, path in drafts:
            draft.replace(path)
            say(f"written: {path.as_posix()}")
    finally:
        for draft, _ in drafts:
            if draft.exists():
                draft.unlink()
    return [path for _, path in drafts]


# ---- The blind set ----

def blind_answers(stem, sheet, name, date):
    """The answers of one system of the blind set as the text of a file of answers. Returns
    the text and the notes on rows that could not be taken."""
    notes, scope, rows = [], [], []
    for row in sheet["rows"]:
        is_scope = row["key"].startswith("scope: ")
        words = grade_by_clause.SCOPE_WORDS if is_scope else grade_by_clause.RESULT_WORDS
        result = row["result"].strip().lower().strip(".")
        if not result:
            if row["accept"].strip() or row["reason"].strip():
                notes.append(f"row {row['no']} ({row['key']}): no result, and another cell is filled")
            continue
        also = "" if row["accept"].strip().lower().strip(".") in ("", "-", "none", "n/a", "nil") else "; also accept: " + row["accept"]
        try:
            given, accept, _ = read_change(result + also, words, "Your result")
        except Problem as problem:
            notes.append(f"row {row['no']} ({row['key']}): {problem}")
            continue
        accept = [word for word in dict.fromkeys(accept) if word != given]
        if is_scope:
            scope.append(f"| {row['key'][7:]} | {given} | {', '.join(accept)} | {clean(row['reason'])} |")
        else:
            rows.append(f"| `{row['key']}` | {clean(row['clause'])} | {given} | {', '.join(accept)} | {clean(row['reason'])} |")
    text = "\n".join(
        [f"{TITLE}{sheet['title']}", "",
         f"Status: draft. The first answers of {name} on the blind set, {date}, written from the registration and the clause texts alone. Kept as they were written.",
         "", "## Scope", "", "| Instrument | Expected | Also accepted | Why |", "|---|---|---|---|"] + scope
        + ["", "## Requirements", "", "| Requirement | Clause | Expected | Also accepted | Why |", "|---|---|---|---|---|"] + rows) + "\n"
    return text, notes, len(scope), len(rows)


def kappa(pairs):
    """Cohen's kappa of two lists of answers, or None when both gave one and the same answer
    on every row, so that nothing beyond chance can be told."""
    count = len(pairs)
    if not count:
        return None
    same = sum(1 for first, second in pairs if first == second) / count
    by_chance = sum((sum(1 for first, _ in pairs if first == word) / count) * (sum(1 for _, second in pairs if second == word) / count)
                    for word in {word for pair in pairs for word in pair})
    return None if by_chance == 1 else (same - by_chance) / (1 - by_chance)


def compare(reviewer, session):
    """Two files of answers of one system held against each other, row by row."""
    result = {}
    for part in ("scope", "rows"):
        both = [key for key in reviewer[part] if key in session[part]]
        pairs = [(reviewer[part][key]["expected"], session[part][key]["expected"]) for key in both]
        differ = [key for key in both if reviewer[part][key]["expected"] != session[part][key]["expected"]]
        near = [key for key in differ
                if reviewer[part][key]["expected"] in session[part][key]["accept"] or session[part][key]["expected"] in reviewer[part][key]["accept"]]
        table = {}
        for pair in pairs:
            table[pair] = table.get(pair, 0) + 1
        result[part] = {"both": len(both), "same": len(both) - len(differ), "accepted": len(near), "kappa": kappa(pairs), "table": table,
                        "differ": differ, "near": near,
                        "reviewerOnly": [key for key in reviewer[part] if key not in session[part]],
                        "sessionOnly": [key for key in session[part] if key not in reviewer[part]]}
    return result


def _share(part, whole):
    return "n/a" if not whole else f"{100.0 * part / whole:.1f}%"


def report_blind(stem, reviewer, session, say=print):
    """Prints the comparison of one system. Returns the numbers."""
    numbers = compare(reviewer, session)
    say(f"BLIND {stem}")
    for part, label in (("scope", "scope rows"), ("rows", "requirement rows")):
        one = numbers[part]
        agreed = "not defined" if one["kappa"] is None else f"{one['kappa']:.2f}"
        say(f"  {label}: answered by both {one['both']} | the same result {one['same']} ({_share(one['same'], one['both'])}) "
            f"| the same, or the result of one is accepted by the other {one['same'] + one['accepted']} ({_share(one['same'] + one['accepted'], one['both'])}) "
            f"| kappa {agreed} | by the reviewer alone {len(one['reviewerOnly'])} | by the session alone {len(one['sessionOnly'])}")
        for (first, second), count in sorted(one["table"].items(), key=lambda item: (-item[1], item[0])):
            say(f"    reviewer {first} / session {second}: {count}")
        for key in one["differ"]:
            mine, theirs = session[part][key], reviewer[part][key]
            say(f"    DIFFERS {key}" + (" (one accepts the other)" if key in one["near"] else ""))
            say(f"      reviewer: {shown(theirs).replace(chr(10), '. ')} | {theirs['why']}")
            say(f"      session:  {shown(mine).replace(chr(10), '. ')} | {mine['why']}")
        for key in one["reviewerOnly"]:
            say(f"    BY THE REVIEWER ALONE {key}: {reviewer[part][key]['expected']}")
        for key in one["sessionOnly"]:
            say(f"    BY THE SESSION ALONE {key}: {session[part][key]['expected']}")
    return numbers


# ---- The command line ----

def _marks(arguments):
    if bool(arguments.workbook) == bool(arguments.packs):
        raise SystemExit("give --workbook or --packs, one of the two")
    return workbook_marks(arguments.workbook, arguments.root) if arguments.workbook else pack_marks(arguments.packs, arguments.root)


def main(argv=None, say=print):
    parser = argparse.ArgumentParser(description="Reads the marks of a reviewer and puts them into the files of answers.")
    commands = parser.add_subparsers(dest="command", required=True)
    for command in ("marks", "blind"):
        one = commands.add_parser(command)
        one.add_argument("--workbook", help="the workbook the reviewer filled in")
        one.add_argument("--packs", help="the folder of the packs the reviewer filled in (docs/review)")
        one.add_argument("--root", default=str(ROOT), help="the checkout whose files of answers are meant")
        one.add_argument("--name", help="who reviewed, when the marks do not say")
        one.add_argument("--date", help="the day of the review, when the marks do not say")
    marks_command, blind_command = commands.choices["marks"], commands.choices["blind"]
    marks_command.add_argument("--apply", action="store_true", help="write the changes into the files of answers")
    marks_command.add_argument("--approve", action="store_true", help="with --apply: the status of each file read says approved")
    blind_command.add_argument("--write", help="write the reviewer's answers of the blind set into this folder")
    blind_command.add_argument("--compare", help="hold <system>.reviewer.md against <system>.session.md in this folder")
    arguments = parser.parse_args(argv)
    if arguments.command == "marks" and arguments.approve and not arguments.apply:
        raise SystemExit("--approve goes with --apply")

    if arguments.command == "blind" and arguments.compare:
        folder, systems_compared = Path(arguments.compare), 0
        for path in sorted(folder.glob("*.reviewer.md")):
            other = path.with_name(path.name.replace(".reviewer.md", ".session.md"))
            if not other.is_file():
                raise SystemExit(f"{other.name} is missing: the session writes its answers before the two are held against each other")
            report_blind(path.name[:-len(".reviewer.md")], grade_by_clause.load_truth(path), grade_by_clause.load_truth(other), say)
            systems_compared += 1
        if not systems_compared:
            raise SystemExit(f"no <system>.reviewer.md in {folder}")
        return 0

    marks = _marks(arguments)
    for several, given, flag in (("reviewer", arguments.name, "--name"), ("date", arguments.date, "--date")):
        if several in marks.get("several", ()) and not given:
            raise SystemExit(f"the packs name more than one {several}: {marks[several]}. Give one with {flag}")
    name, date = arguments.name or marks["reviewer"], arguments.date or marks["date"]
    if arguments.command == "blind":
        if not arguments.write:
            raise SystemExit("give --write <folder> or --compare <folder>")
        if not name or not date:
            raise SystemExit("the marks do not say who answered or when: give --name and --date")
        folder, notes_in_all, to_write = Path(arguments.write), 0, []
        for stem, sheet in marks["blind"].items():
            text, notes, scope, rows = blind_answers(stem, sheet, name, date)
            if (scope or rows or notes) and not (folder / f"{stem}.session.md").is_file():
                raise SystemExit(f"{stem}.session.md is not in {folder.as_posix()}: the session writes its own answers, and they are committed, "
                                 "before the reviewer's are taken out of the marks. Nothing of them was shown or written")
            asked = sum(1 for row in sheet["rows"] if not row["key"].startswith("scope: "))
            say(f"BLIND {stem}: scope rows answered {scope} | requirement rows answered {rows} of {asked} | not taken {len(notes)}")
            for note in notes:
                say(f"  NOT TAKEN {note}")
            notes_in_all += len(notes)
            target = folder / f"{stem}.reviewer.md"
            if target.exists():
                raise SystemExit(f"{target.as_posix()} exists: the first answers are kept as they were written, and are not written over")
            if not rows and not notes:
                say("  nothing written: no requirement row is answered")
            else:
                to_write.append((target, text))
        if notes_in_all:
            say("nothing written: the first answers are written whole or not at all. Ask the reviewer about the rows that were not taken")
            return 1
        for target, text in to_write:
            target.write_text(text, encoding="utf-8")
            grade_by_clause.load_truth(target)
            say(f"  written: {target.as_posix()}")
        return 0

    weighed = weigh(marks, arguments.root)
    problems = report(marks, weighed, say)
    if problems:
        return 1
    if arguments.apply:
        if not name or not date:
            raise SystemExit("the marks do not say who reviewed or when: give --name and --date")
        if not apply_marks(marks, weighed, name, date, arguments.approve, say):
            say("nothing written: no row is marked")
    return 0


if __name__ == "__main__":
    sys.exit(main())
