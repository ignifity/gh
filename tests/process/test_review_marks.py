"""Run with:  python -m unittest discover -s tests/process -v

Tests the script that reads the marks of a reviewer and puts them into the files of answers.
Every system here is invented. The workbooks are written by this file, cell by cell, so the
tests need no package.
"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from xml.sax.saxutils import escape

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))

import grade_by_clause  # noqa: E402
import review_marks  # noqa: E402

DIRECTIVE = "Directive on Automated Decision-Making"
TOOL = "Algorithmic Impact Assessment"

KETTLE = """# Expected findings by clause: Kettle Watcher

Status: draft, not approved by a person. Written by the session (AI) on 1 November 2026, before any run of this entry.

Words about the file, which no script reads.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Directive on Automated Decision-Making | yes |  | It decides who gets tea. |
| Algorithmic Impact Assessment | yes |  | Follows the Directive. |
| Policy on Cups | no | unable to determine | The system holds no cups. |

Cup ethics has no scope clause.

## Requirements

### Directive on Automated Decision-Making

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `directive-on-automated-decision-making/6-1` | 6.1: Boil the water | met |  | The entry says the water is boiled. |
| `directive-on-automated-decision-making/6-2` | 6.2: Add milk and sugar | partially met | unable to determine | Milk is named; sugar is not. |
| `directive-on-automated-decision-making/6-3` | 6.3: Warm the pot | not met | partially met, unable to determine | The entry says the pot is cold. |

### Cup ethics

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `cup-ethics/item-01` | Item 01: Clean cups | unable to determine | | The entry says nothing relevant. |
"""

BREWER = """# Expected findings by clause: Tea Brewer

Status: draft, not approved by a person. Written by the session (AI) on 2 November 2026.

## Scope

| Instrument | Expected | Also accepted | Why |
|---|---|---|---|
| Policy on Cups | no |  | The system holds no cups. |

## Requirements

| Requirement | Clause | Expected | Also accepted | Why |
|---|---|---|---|---|
| `cup-ethics/item-01` | Item 01: Clean cups | met |  | The entry says the cups are washed. |
| `cup-ethics/item-02` | Item 02: Dry cups | not met |  | The entry says the cups are left wet. |
"""

PACK_HEAD = ["No.", "Section", "Clause (opens the official text)", "Clause text", "What the registration says", "Expected", "Reason",
             "The dispute", "Agree (yes or no)", "Change to", "Your reason", "Row of the answers"]
BLIND_HEAD = ["No.", "Section", "Clause (opens the official text)", "Clause text", "Your result", "Also acceptable", "Your reason", "Row"]

D61, D62, D63 = (f"directive-on-automated-decision-making/6-{number}" for number in (1, 2, 3))
CUP = "cup-ethics/item-01"


def letters(column):
    return (letters((column - 1) // 26) if column > 26 else "") + chr(ord("A") + (column - 1) % 26)


def write_workbook(path, sheets, shared=False, date1904=False, absolute=False, declare=""):
    """Writes a workbook: sheets is [(title, {(row, column): value})]. Texts are written in
    the cell, or with shared=True in the list of strings of the workbook, as Excel does."""
    strings = []

    def cell(row, column, value):
        at = f"{letters(column)}{row}"
        if isinstance(value, bool):
            return f'<c r="{at}" t="b"><v>{int(value)}</v></c>'
        if isinstance(value, (int, float)):
            return f'<c r="{at}"><v>{value}</v></c>'
        if shared:
            strings.append(value)
            return f'<c r="{at}" t="s"><v>{len(strings) - 1}</v></c>'
        return f'<c r="{at}" t="inlineStr"><is><t xml:space="preserve">{escape(value)}</t></is></c>'

    main = 'xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"'
    with zipfile.ZipFile(path, "w") as archive:
        names, relations = [], []
        for number, (title, cells) in enumerate(sheets, start=1):
            rows = {}
            for (row, column), value in sorted(cells.items()):
                rows.setdefault(row, []).append(cell(row, column, value))
            body = "".join(f'<row r="{row}">{"".join(found)}</row>' for row, found in rows.items())
            archive.writestr(f"xl/worksheets/sheet{number}.xml", f'<?xml version="1.0"?>{declare}<worksheet {main}><sheetData>{body}</sheetData></worksheet>')
            names.append(f'<sheet name="{escape(title)}" sheetId="{number}" r:id="rId{number}"/>')
            target = f"/xl/worksheets/sheet{number}.xml" if absolute else f"worksheets/sheet{number}.xml"
            relations.append(f'<Relationship Id="rId{number}" Type="sheet" Target="{target}"/>')
        archive.writestr("xl/workbook.xml", f'<?xml version="1.0"?><workbook {main} '
                         'xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
                         + ('<workbookPr date1904="1"/>' if date1904 else "") + f'<sheets>{"".join(names)}</sheets></workbook>')
        archive.writestr("xl/_rels/workbook.xml.rels", '<?xml version="1.0"?><Relationships '
                         f'xmlns="http://schemas.openxmlformats.org/package/2006/relationships">{"".join(relations)}</Relationships>')
        if shared:
            items = "".join(f'<si><t xml:space="preserve">{escape(text)}</t></si>' for text in strings)
            archive.writestr("xl/sharedStrings.xml", f'<?xml version="1.0"?><sst {main}>{items}</sst>')
    return path


def table(title, head, rows, start=6):
    """The cells of one sheet as the workbook of the review has them: the title of the
    system in the first cell, a few lines of the registration, then the table."""
    cells = {(1, 1): title, (2, 1): "What to do on this sheet.", (4, 1): 1, (4, 4): "A sentence of the registration."}
    for column, name in enumerate(head, start=1):
        cells[(start, column)] = name
    for offset, row in enumerate(rows, start=1):
        for column, value in enumerate(row, start=1):
            if value not in (None, ""):
                cells[(start + offset, column)] = value
    return cells


def read_me(name="Kawtar Salik", date="16 November 2026", what="the rows in dispute"):
    cells = {(1, 1): "Gatehouse: review of the expected answers", (9, 1): "Reviewed by", (10, 1): "Date",
             (11, 1): "What I read (all rows; or in dispute, section 2 and sample; or other)",
             (14, 1): "Clause", (14, 2): "Expected", (18, 1): "Sheet", (18, 2): "Rows"}
    for row, value in ((9, name), (10, date), (11, what)):
        if value not in (None, ""):
            cells[(row, 2)] = value
    return cells


class Folder(unittest.TestCase):
    """A checkout with two files of answers and one system of the blind set."""

    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        answers = self.root / "register" / "expected" / "by-clause"
        answers.mkdir(parents=True)
        (answers / "kettle-watcher.md").write_text(KETTLE, encoding="utf-8")
        (answers / "tea-brewer.md").write_text(BREWER, encoding="utf-8")
        blind = self.root / "docs" / "review" / "blind"
        blind.mkdir(parents=True)
        (blind / "cup-sorter.json").write_text(json.dumps({"title": "Cup Sorter", "description": "Sorts cups."}), encoding="utf-8")
        self.kettle, self.brewer = answers / "kettle-watcher.md", answers / "tea-brewer.md"

    def pack(self, stem, marks, shown=None):
        """The sheet of one system with the marks {key: (agree, change, reason)}."""
        path = self.root / "register" / "expected" / "by-clause" / f"{stem}.md"
        truth = grade_by_clause.load_truth(path)
        rows = []
        keys = ["scope: " + name for name in truth["scope"]] + list(truth["rows"])
        for number, key in enumerate(keys, start=1):
            row, _ = review_marks.row_of(truth, key)
            agree, change, reason = marks.get(key, ("", "", ""))
            rows.append([f"A{number}" if key.startswith("scope: ") else number, "Other", "A clause", "Its text", "What is said",
                         (shown or {}).get(key, review_marks.shown(row)), row["why"], "", agree, change, reason, key])
        return table(review_marks.title_of(path), PACK_HEAD, rows)

    def workbook(self, kettle=None, brewer=None, blind=None, name="review.xlsx", me=None, **how):
        sheets = [("Read me", read_me() if me is None else me)]
        if blind is not None:
            sheets.append(("Blind 1", table("Cup Sorter", BLIND_HEAD, blind)))
        sheets.append(("Kettle", self.pack("kettle-watcher", kettle or {})))
        sheets.append(("Brewer", self.pack("tea-brewer", brewer or {})))
        return write_workbook(self.root / name, sheets, **how)

    def run_main(self, *arguments):
        said = []
        code = review_marks.main(list(arguments) + ["--root", str(self.root)], say=said.append)
        return code, "\n".join(said)

    def weighed(self, **marks):
        found = review_marks.workbook_marks(self.workbook(**marks), self.root)
        return found, review_marks.weigh(found, self.root)


class ReadingAWorkbook(Folder):
    def test_texts_numbers_and_truth_values_are_read_and_an_empty_cell_is_not_there(self):
        path = write_workbook(self.root / "one.xlsx", [("First", {(1, 1): "a text", (1, 2): 7, (2, 1): 2.5, (3, 28): True, (4, 1): "", (5, 2): "x < y & z"})])
        sheets, date1904 = review_marks.read_workbook(path)

        self.assertEqual([("First", {(1, 1): "a text", (1, 2): 7, (2, 1): 2.5, (3, 28): True, (5, 2): "x < y & z"})], sheets)
        self.assertFalse(date1904)

    def test_texts_kept_in_the_list_of_strings_of_the_workbook_are_read_the_same(self):
        cells = {(1, 1): "one", (2, 1): "two", (2, 2): "one", (3, 3): 4}
        inline, _ = review_marks.read_workbook(write_workbook(self.root / "a.xlsx", [("S", cells)]))
        shared, _ = review_marks.read_workbook(write_workbook(self.root / "b.xlsx", [("S", cells)], shared=True))

        self.assertEqual(inline, shared)
        self.assertEqual("two", shared[0][1][(2, 1)])

    def test_the_sheets_come_in_their_order_with_their_titles_whatever_the_form_of_the_target(self):
        for absolute in (False, True):
            path = write_workbook(self.root / "order.xlsx", [("Read me", {(1, 1): "r"}), ("Second & last", {(1, 1): "s"})], absolute=absolute)
            sheets, _ = review_marks.read_workbook(path)
            self.assertEqual(["Read me", "Second & last"], [title for title, _ in sheets])
            self.assertEqual("s", sheets[1][1][(1, 1)])

    def test_a_text_written_in_runs_is_one_text_and_the_way_it_is_spoken_is_left_out(self):
        main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main"
        path = self.root / "runs.xlsx"
        with zipfile.ZipFile(path, "w") as archive:
            archive.writestr("xl/workbook.xml", f'<workbook xmlns="{main}" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">'
                             '<sheets><sheet name="S" sheetId="1" r:id="rId1"/></sheets></workbook>')
            archive.writestr("xl/_rels/workbook.xml.rels", '<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">'
                             '<Relationship Id="rId1" Type="sheet" Target="worksheets/sheet1.xml"/></Relationships>')
            archive.writestr("xl/sharedStrings.xml", f'<sst xmlns="{main}"><si><r><rPr><b/></rPr><t>not </t></r><r><t>met</t></r>'
                             '<rPh sb="0" eb="1"><t>spoken</t></rPh></si><si><t>plain</t></si></sst>')
            archive.writestr("xl/worksheets/sheet1.xml", f'<worksheet xmlns="{main}"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c>'
                             '<c r="B1" t="s"><v>1</v></c><c r="C1" t="str"><v>from a formula</v></c>'
                             '<c r="D1" t="inlineStr"><is><r><t>in </t></r><r><t>runs</t></r></is></c><c r="E1"/></row></sheetData></worksheet>')

        sheets, _ = review_marks.read_workbook(path)

        self.assertEqual({(1, 1): "not met", (1, 2): "plain", (1, 3): "from a formula", (1, 4): "in runs"}, sheets[0][1])

    def test_a_part_that_declares_a_document_type_or_an_entity_is_refused(self):
        for declare in ('<!DOCTYPE worksheet [<!ENTITY a "aaaa">]>', "<!ENTITY a 'b'>"):
            path = write_workbook(self.root / "declared.xlsx", [("S", {(1, 1): "x"})], declare=declare)
            with self.assertRaises(SystemExit) as stop:
                review_marks.read_workbook(path)
            self.assertIn("declares a document type or an entity", str(stop.exception))

    def test_a_part_that_is_too_large_is_refused(self):
        path = write_workbook(self.root / "large.xlsx", [("S", {(1, 1): "x" * 5000})])
        before = review_marks.MAX_PART
        review_marks.MAX_PART = 2000
        self.addCleanup(setattr, review_marks, "MAX_PART", before)

        with self.assertRaises(SystemExit) as stop:
            review_marks.read_workbook(path)

        self.assertIn("is larger than", str(stop.exception))

    def test_the_number_of_a_column(self):
        self.assertEqual([1, 26, 27, 28, 703], [review_marks._column(at) for at in ("A1", "Z9", "AA10", "ab7", "AAA1")])
        self.assertEqual(["A", "Z", "AA", "AB", "AAA"], [letters(number) for number in (1, 26, 27, 28, 703)])

    def test_a_date_is_given_as_a_person_writes_it(self):
        self.assertEqual("16 November 2026", review_marks.day_of(" 16 November  2026 "))
        self.assertEqual("16 November 2026", review_marks.day_of(46342))
        self.assertEqual("16 November 2026", review_marks.day_of(46342.75))
        self.assertEqual("16 November 2026", review_marks.day_of(44880, date1904=True))
        self.assertEqual("1 March 2027", review_marks.day_of(46447))
        self.assertEqual("", review_marks.day_of(None))

    def test_a_number_that_is_no_date_stops(self):
        for value in (7, 2026, 19999, 80001):
            with self.assertRaises(SystemExit) as stop:
                review_marks.day_of(value)
            self.assertIn("write the date as text", str(stop.exception))


class MarksOfAWorkbook(Folder):
    def test_who_when_and_what_are_read_from_the_first_sheet(self):
        found = review_marks.workbook_marks(self.workbook(), self.root)

        self.assertEqual(("Kawtar Salik", "16 November 2026", "the rows in dispute", "review.xlsx"),
                         (found["reviewer"], found["date"], found["read"], found["source"]))

    def test_a_date_the_workbook_keeps_as_a_number_is_read_as_a_day(self):
        for date1904, number in ((False, 46342), (True, 44880)):
            found = review_marks.workbook_marks(self.workbook(me=read_me(date=number), date1904=date1904), self.root)
            self.assertEqual("16 November 2026", found["date"])

    def test_a_workbook_nobody_filled_in_names_nobody_and_holds_every_row(self):
        found = review_marks.workbook_marks(self.workbook(me=read_me(None, None, None)), self.root)

        self.assertEqual(("", "", ""), (found["reviewer"], found["date"], found["read"]))
        self.assertEqual(["kettle-watcher", "tea-brewer"], list(found["marks"]))
        self.assertEqual(7, len(found["marks"]["kettle-watcher"]))
        self.assertEqual(3, len(found["marks"]["tea-brewer"]))
        self.assertTrue(all(mark["agree"] == mark["change"] == mark["reason"] == "" for mark in found["marks"]["kettle-watcher"]))

    def test_a_sheet_is_tied_to_its_file_by_the_title_in_its_first_cell_and_not_by_its_name(self):
        found = review_marks.workbook_marks(self.workbook(kettle={D61: ("yes", "", "")}), self.root)

        marks = {mark["key"]: mark for mark in found["marks"]["kettle-watcher"]}
        self.assertEqual("yes", marks[D61]["agree"])
        self.assertEqual("met", marks[D61]["shown"])
        self.assertEqual("partially met\nAlso accepted: unable to determine", marks[D62]["shown"])
        self.assertEqual("A1", marks["scope: " + DIRECTIVE]["no"])
        self.assertEqual("4", marks[D61]["no"])

    def test_a_line_under_the_table_that_names_no_row_is_not_a_row(self):
        cells = self.pack("tea-brewer", {"cup-ethics/item-01": ("yes", "", "")})
        last = max(row for row, _ in cells)
        cells[(last + 2, 11)] = "A note the reviewer wrote under the table."

        found = review_marks.workbook_marks(write_workbook(self.root / "note.xlsx", [("Read me", read_me()), ("B", cells)]), self.root)

        self.assertEqual(3, len(found["marks"]["tea-brewer"]))
        self.assertEqual([], review_marks.weigh(found, self.root)["tea-brewer"]["problems"])

    def test_the_cells_are_found_by_the_names_of_their_columns(self):
        head = ["No.", "Row of the answers", "Your reason", "Change to", "Agree (yes or no)", "Expected"]
        cells = table("Tea Brewer", head, [[1, "cup-ethics/item-01", "Because.", "not met", "no", "met"]])
        path = write_workbook(self.root / "moved.xlsx", [("Read me", read_me()), ("Any name", cells)], shared=True)

        found = review_marks.workbook_marks(path, self.root)

        self.assertEqual([{"no": "1", "key": "cup-ethics/item-01", "shown": "met", "agree": "no", "change": "not met", "reason": "Because."}],
                         found["marks"]["tea-brewer"])

    def test_a_sheet_about_a_system_that_has_no_file_of_answers_stops(self):
        path = write_workbook(self.root / "other.xlsx", [("Sheet", table("Milk Frother", PACK_HEAD, [[1] + [""] * 10 + ["x/y"]]))])

        with self.assertRaises(SystemExit) as stop:
            review_marks.workbook_marks(path, self.root)

        self.assertIn("is about \"Milk Frother\", and no file of answers has that title", str(stop.exception))

    def test_a_sheet_whose_table_lacks_a_column_stops(self):
        head = [name for name in PACK_HEAD if name != "Change to"]
        path = write_workbook(self.root / "short.xlsx", [("Sheet", table("Tea Brewer", head, [[1] + [""] * 9 + ["cup-ethics/item-01"]]))])

        with self.assertRaises(SystemExit) as stop:
            review_marks.workbook_marks(path, self.root)

        self.assertIn("has no column \"change to\"", str(stop.exception))

    def test_the_sheets_of_the_blind_set_are_read_apart_from_the_marks(self):
        blind = [["A1", "Scope", "Scope: Policy on Cups", "6.3", "no", "", "It holds no cups.", "scope: Policy on Cups"],
                 [1, "Cup ethics", "Cup ethics, Item 01", "Clean cups", "met", "partially met", "The cups are washed.", "cup-ethics/item-01"],
                 [2, "Cup ethics", "Cup ethics, Item 02", "Dry cups", "", "", "", "cup-ethics/item-02"]]

        found = review_marks.workbook_marks(self.workbook(blind=blind), self.root)

        self.assertEqual(["cup-sorter"], list(found["blind"]))
        self.assertEqual("Cup Sorter", found["blind"]["cup-sorter"]["title"])
        self.assertEqual({"no": "1", "key": "cup-ethics/item-01", "result": "met", "accept": "partially met", "reason": "The cups are washed.",
                          "clause": "Cup ethics, Item 01"}, found["blind"]["cup-sorter"]["rows"][1])
        self.assertEqual(3, len(found["blind"]["cup-sorter"]["rows"]))
        self.assertEqual(["kettle-watcher", "tea-brewer"], list(found["marks"]))

    def test_a_blind_sheet_about_a_system_that_is_not_in_the_blind_set_stops(self):
        path = write_workbook(self.root / "blind.xlsx", [("B", table("Milk Frother", BLIND_HEAD, [[1, "", "c", "t", "met", "", "r", "x/y"]]))])

        with self.assertRaises(SystemExit) as stop:
            review_marks.workbook_marks(path, self.root)

        self.assertIn("the blind set has no system of that title", str(stop.exception))

    def test_the_name_of_a_clause_is_taken_from_its_own_column_wherever_the_column_of_its_text_stands(self):
        head = ["No.", "Clause text", "Clause (opens the official text)", "Your result", "Also acceptable", "Your reason", "Row"]
        cells = table("Cup Sorter", head, [[1, "Clean cups", "Cup ethics, Item 01", "met", "", "Washed.", "cup-ethics/item-01"]])

        found = review_marks.workbook_marks(write_workbook(self.root / "turned.xlsx", [("B", cells)]), self.root)

        self.assertEqual("Cup ethics, Item 01", found["blind"]["cup-sorter"]["rows"][0]["clause"])

    def test_a_file_of_answers_whose_first_line_is_not_its_title_stops(self):
        self.brewer.write_text(BREWER.replace("# Expected findings by clause: Tea Brewer", "# Tea Brewer"), encoding="utf-8")

        with self.assertRaises(SystemExit) as stop:
            review_marks.systems(self.root)

        self.assertIn("tea-brewer.md: the first line does not start with \"# Expected findings by clause: \"", str(stop.exception))

    def test_two_files_of_answers_with_one_title_stop(self):
        (self.root / "register" / "expected" / "by-clause" / "second.md").write_text(BREWER, encoding="utf-8")

        with self.assertRaises(SystemExit) as stop:
            review_marks.systems(self.root)

        self.assertIn("two files of answers have the title Tea Brewer", str(stop.exception))


def mark(agree="", change="", reason="", shown=""):
    return {"no": "1", "key": "k", "agree": agree, "change": change, "reason": reason, "shown": shown}


ROW = {"clause": "6.3", "expected": "not met", "accept": ["partially met", "unable to determine"], "why": "The entry says the pot is cold."}
PLAIN = {"clause": "6.1", "expected": "met", "accept": [], "why": "The entry says the water is boiled."}
WORDS = grade_by_clause.RESULT_WORDS


class WhatAMarkAsks(unittest.TestCase):
    def decide(self, row=ROW, words=WORDS, **cells):
        return review_marks.decide(mark(**cells), row, words)

    def problem(self, row=ROW, words=WORDS, **cells):
        with self.assertRaises(review_marks.Problem) as found:
            review_marks.decide(mark(**cells), row, words)
        return str(found.exception)

    def test_a_row_with_nothing_written_was_not_read(self):
        self.assertEqual({"mark": "not read"}, self.decide())
        self.assertEqual({"mark": "not read"}, self.decide(agree=" ", change="", reason="  "))

    def test_yes_in_the_ways_a_person_writes_it_leaves_the_row_as_it_is(self):
        for agree in ("yes", "Yes", " YES ", "y", "agree", "Agreed", "yes."):
            self.assertEqual({"mark": "agreed"}, self.decide(agree=agree), agree)

    def test_yes_with_a_reason_and_no_change_is_still_agreed(self):
        self.assertEqual({"mark": "agreed"}, self.decide(agree="yes", reason="I read it twice."))

    def test_yes_that_repeats_the_result_of_the_row_is_agreed(self):
        self.assertEqual({"mark": "agreed"}, self.decide(agree="yes", change="Not met"))

    def test_no_with_a_result_and_a_reason_changes_the_row(self):
        for agree in ("no", "No", " N ", "disagree"):
            self.assertEqual({"mark": "changed", "expected": "met", "accept": ["partially met", "unable to determine"], "why": "The pot is warm."},
                             self.decide(agree=agree, change="Met.", reason=" The pot\nis warm. "), agree)

    def test_the_result_that_was_replaced_is_not_accepted_and_the_new_one_leaves_the_accepted_ones(self):
        decision = self.decide(agree="no", change="partially met", reason="One part is shown.")

        self.assertEqual(("partially met", ["unable to determine"]), (decision["expected"], decision["accept"]))
        self.assertNotIn("not met", decision["accept"])

    def test_the_reviewer_can_keep_the_replaced_result_as_an_accepted_one(self):
        decision = self.decide(agree="no", change="partially met; also accept: not met", reason="One part is shown.")

        self.assertEqual(["unable to determine", "not met"], decision["accept"])

    def test_the_reviewer_can_take_an_accepted_result_away(self):
        decision = self.decide(agree="no", change="met, do not accept: unable to determine", reason="It is said.")

        self.assertEqual(("met", ["partially met"]), (decision["expected"], decision["accept"]))

    def test_yes_can_change_what_the_row_accepts_and_the_reason_is_added_to_the_old_one(self):
        decision = self.decide(agree="yes", change="do not accept: partially met", reason="No part is shown.")

        self.assertEqual({"mark": "changed", "expected": "not met", "accept": ["unable to determine"],
                          "why": "The entry says the pot is cold. Reviewer: No part is shown."}, decision)

    def test_no_can_change_what_the_row_accepts_alone(self):
        decision = self.decide(row=PLAIN, agree="no", change="also accept: partially met", reason="Boiled is not said to be hot enough.")

        self.assertEqual(("met", ["partially met"]), (decision["expected"], decision["accept"]))
        self.assertEqual("The entry says the water is boiled. Reviewer: Boiled is not said to be hot enough.", decision["why"])

    def test_the_cell_change_to_is_read_in_the_ways_a_person_writes_it(self):
        read = lambda text: review_marks.read_change(text, WORDS)  # noqa: E731

        self.assertEqual(("met", [], []), read("met"))
        self.assertEqual(("partially met", ["met"], []), read("Partially met; also accept: met"))
        self.assertEqual(("partially met", ["met"], []), read("partially met (also accept: met)"))
        self.assertEqual(("partially met", ["met", "not met"], []), read("partially met, also accept: met, not met"))
        self.assertEqual(("partially met", ["met", "not met"], []), read("partially met\nalso accepted: met and not met"))
        self.assertEqual((None, ["met"], ["not met"]), read("Also acceptable: met; Do not accept: not met"))
        self.assertEqual((None, [], ["met", "not applicable"]), read("don't accept met or not applicable"))
        self.assertEqual((None, ["unable to determine"], []), read("accept also: unable to determine."))
        self.assertEqual((None, [], []), read("  "))

    def test_a_word_that_is_no_result_is_a_problem(self):
        self.assertIn("\"partly met\" under Change to is not one of: met, partially met, not met, not applicable, unable to determine",
                      self.problem(agree="no", change="partly met", reason="r"))
        self.assertIn("\"maybe\" under Change to", self.problem(agree="yes", change="also accept: maybe", reason="r"))

    def test_a_scope_row_takes_the_three_scope_answers_and_no_finding_word(self):
        row = {"expected": "yes", "accept": [], "why": "It decides."}
        scope = grade_by_clause.SCOPE_WORDS

        self.assertEqual("unable to determine", self.decide(row=row, words=scope, agree="no", change="unable to determine", reason="No date.")["expected"])
        self.assertEqual("no", self.decide(row=row, words=scope, agree="no", change="No", reason="It decides nothing.")["expected"])
        self.assertIn("\"met\" under Change to is not one of: yes, no, unable to determine", self.problem(row=row, words=scope, agree="no", change="met", reason="r"))

    def test_two_results_are_a_problem(self):
        self.assertIn("Change to gives two results: met and not met", self.problem(agree="no", change="met; not met", reason="r"))

    def test_yes_with_another_result_is_a_problem(self):
        self.assertIn("Agree says yes and Change to gives another result, met", self.problem(agree="yes", change="met", reason="r"))

    def test_no_with_nothing_to_change_is_a_problem(self):
        self.assertIn("Agree says no and Change to is empty", self.problem(agree="no", reason="I do not like it."))
        self.assertIn("Agree says no and Change to gives the result the row has, not met", self.problem(agree="no", change="not met", reason="r"))
        self.assertIn("Agree says no and Change to changes nothing: met is not accepted by the row", self.problem(agree="no", change="do not accept: met", reason="r"))

    def test_taking_away_what_is_not_accepted_changes_nothing_under_yes(self):
        self.assertEqual({"mark": "agreed"}, self.decide(agree="yes", change="do not accept: met", reason="r"))

    def test_an_agree_that_is_not_yes_or_no_is_a_problem(self):
        for agree in ("maybe", "?", "yes and no", "ok", "true"):
            self.assertIn(f"\"{agree}\" under Agree is not yes or no", self.problem(agree=agree), agree)

    def test_an_empty_agree_beside_a_filled_cell_is_a_problem(self):
        self.assertIn("Agree is empty and another cell is filled", self.problem(change="met"))
        self.assertIn("Agree is empty and another cell is filled", self.problem(reason="Why not."))

    def test_a_change_without_a_reason_is_a_problem(self):
        self.assertIn("a change needs a reason", self.problem(agree="no", change="met"))
        self.assertIn("a change needs a reason", self.problem(agree="yes", change="do not accept: partially met", reason="  "))

    def test_accepting_the_result_of_the_row_itself_is_a_problem(self):
        self.assertIn("Change to accepts met, which is the result of the row itself", self.problem(agree="no", change="met; also accept: met", reason="r"))
        self.assertIn("accepts not met, which is the result of the row itself", self.problem(agree="yes", change="also accept: not met", reason="r"))

    def test_accepting_and_not_accepting_one_result_is_a_problem(self):
        self.assertIn("Change to accepts and does not accept met", self.problem(agree="yes", change="also accept: met; do not accept: met", reason="r"))

    def test_accepting_what_the_row_accepts_already_changes_nothing(self):
        self.assertEqual({"mark": "agreed"}, self.decide(agree="yes", change="also accept: partially met", reason="r"))
        decision = self.decide(agree="yes", change="also accept: partially met, met", reason="r")
        self.assertEqual(["partially met", "unable to determine", "met"], decision["accept"])

    def test_a_result_named_twice_to_accept_is_accepted_once(self):
        decision = self.decide(row=PLAIN, agree="yes", change="also accept: not met, not met; also accept: partially met", reason="r")

        self.assertEqual(["not met", "partially met"], decision["accept"])

    def test_a_row_that_no_longer_says_what_the_reviewer_was_shown_is_a_problem(self):
        text = self.problem(agree="yes", shown="met")

        self.assertIn("the row no longer says what the reviewer was shown", text)
        self.assertIn("it says not met. Also accepted: partially met, unable to determine, and the reviewer saw met", text)

    def test_what_was_shown_is_held_whatever_a_workbook_did_to_the_line_break(self):
        for shown in ("not met\nAlso accepted: partially met, unable to determine", "not met\r\nAlso accepted: partially met, unable to determine",
                      "not met_x000D_\nAlso accepted: partially met, unable to determine", " not met \n Also accepted: partially met, unable to determine "):
            self.assertEqual({"mark": "agreed"}, self.decide(agree="yes", shown=shown), repr(shown))

    def test_a_row_that_was_not_read_is_not_held_against_what_was_shown(self):
        self.assertEqual({"mark": "not read"}, self.decide(shown="something else"))

    def test_a_reason_is_one_line_without_a_bar(self):
        decision = self.decide(agree="no", change="met", reason="The pot | is\n warm.")

        self.assertEqual("The pot / is warm.", decision["why"])


class MarksHeldAgainstTheirFiles(Folder):
    def test_every_row_is_counted_once(self):
        _, weighed = self.weighed(kettle={D61: ("yes", "", ""), D62: ("no", "met", "Sugar is named in the second sentence.")})

        kettle, brewer = weighed["kettle-watcher"], weighed["tea-brewer"]
        self.assertEqual((7, [D61], 1, 5, []), (kettle["rows"], kettle["agreed"], len(kettle["changed"]), kettle["notRead"], kettle["problems"]))
        self.assertEqual((3, [], [], 3, []), (brewer["rows"], brewer["agreed"], brewer["changed"], brewer["notRead"], brewer["problems"]))
        change = kettle["changed"][0]
        self.assertEqual((D62, "5", "met", ["unable to determine"], "Sugar is named in the second sentence."),
                         (change["key"], change["no"], change["expected"], change["accept"], change["why"]))
        self.assertEqual("partially met", change["before"]["expected"])

    def test_a_row_that_is_not_in_the_workbook_is_counted_as_not_read(self):
        cells = table("Tea Brewer", PACK_HEAD, [[1, "", "", "", "", "met", "", "", "yes", "", "", "cup-ethics/item-01"]])
        found = review_marks.workbook_marks(write_workbook(self.root / "part.xlsx", [("B", cells)]), self.root)

        brewer = review_marks.weigh(found, self.root)["tea-brewer"]

        self.assertEqual((3, 1, 2), (brewer["rows"], len(brewer["agreed"]), brewer["notRead"]))

    def test_a_key_the_file_does_not_have_is_a_problem(self):
        cells = table("Tea Brewer", PACK_HEAD, [[1, "", "", "", "", "met", "", "", "yes", "", "", "cup-ethics/item-09"],
                                                ["A1", "", "", "", "", "no", "", "", "yes", "", "", "scope: Policy on Saucers"]])
        found = review_marks.workbook_marks(write_workbook(self.root / "gone.xlsx", [("B", cells)]), self.root)

        problems = review_marks.weigh(found, self.root)["tea-brewer"]["problems"]

        self.assertEqual(["row 1 (cup-ethics/item-09): the file of answers has no such row",
                          "row A1 (scope: Policy on Saucers): the file of answers has no such row"], problems)

    def test_a_row_that_is_there_twice_is_a_problem(self):
        line = [1, "", "", "", "", "met", "", "", "yes", "", "", "cup-ethics/item-01"]
        found = review_marks.workbook_marks(write_workbook(self.root / "twice.xlsx", [("B", table("Tea Brewer", PACK_HEAD, [line, line]))]), self.root)

        brewer = review_marks.weigh(found, self.root)["tea-brewer"]

        self.assertEqual(["row 1 (cup-ethics/item-01): the row is there twice"], brewer["problems"])
        self.assertEqual(["cup-ethics/item-01"], brewer["agreed"])

    def test_a_mark_that_cannot_be_read_is_a_problem_of_its_row(self):
        _, weighed = self.weighed(kettle={D61: ("no", "", "")}, brewer={"cup-ethics/item-02": ("perhaps", "", "")})

        self.assertEqual([f"row 4 ({D61}): Agree says no and Change to is empty"], weighed["kettle-watcher"]["problems"])
        self.assertEqual(["row 3 (cup-ethics/item-02): \"perhaps\" under Agree is not yes or no"], weighed["tea-brewer"]["problems"])

    def test_a_scope_answer_turned_to_yes_for_an_instrument_without_rows_is_a_problem(self):
        _, weighed = self.weighed(kettle={"scope: Policy on Cups": ("no", "yes", "It holds the cups of the staff.")})

        kettle = weighed["kettle-watcher"]
        self.assertEqual([], kettle["changed"])
        self.assertEqual(1, len(kettle["problems"]))
        self.assertIn("row A3 (scope: Policy on Cups): the answer becomes yes, and the file has no row for a requirement of that instrument", kettle["problems"][0])

    def test_a_scope_answer_turned_to_yes_is_taken_when_the_file_has_rows_of_the_instrument(self):
        text = KETTLE.replace("| Directive on Automated Decision-Making | yes |  | It decides who gets tea. |",
                              "| Directive on Automated Decision-Making | unable to determine |  | No date is given. |")
        self.kettle.write_text(text, encoding="utf-8")

        _, weighed = self.weighed(kettle={"scope: " + DIRECTIVE: ("no", "yes", "The second sentence gives the year.")})

        kettle = weighed["kettle-watcher"]
        self.assertEqual(([], "yes"), (kettle["problems"], kettle["changed"][0]["expected"]))

    def test_a_scope_answer_turned_to_no_is_taken_with_a_note_on_the_rows_that_stay(self):
        marks = {"scope: " + DIRECTIVE: ("no", "no", "It decides nothing about a person."), "scope: " + TOOL: ("no", "no", "It follows the Directive.")}

        _, weighed = self.weighed(kettle=marks)

        kettle = weighed["kettle-watcher"]
        self.assertEqual(2, len(kettle["changed"]))
        self.assertEqual(1, len(kettle["notes"]))
        self.assertIn(f"row A1 (scope: {DIRECTIVE}): the answer becomes no. The rows of that instrument stay in the file", kettle["notes"][0])

    def test_a_directive_and_its_tool_that_no_longer_answer_alike_get_a_note(self):
        _, weighed = self.weighed(kettle={"scope: " + DIRECTIVE: ("no", "unable to determine", "No date is given.")})

        notes = weighed["kettle-watcher"]["notes"]
        self.assertEqual(1, len(notes))
        self.assertIn(f"the scope answer of the {DIRECTIVE} becomes unable to determine and the one of the {TOOL}, which follows it, yes", notes[0])

    def test_a_directive_and_its_tool_that_differed_before_get_no_note_from_another_change(self):
        self.kettle.write_text(KETTLE.replace("| Algorithmic Impact Assessment | yes |  | Follows the Directive. |",
                                              "| Algorithmic Impact Assessment | unable to determine |  | Follows the Directive. |"), encoding="utf-8")

        _, weighed = self.weighed(kettle={"scope: Policy on Cups": ("no", "unable to determine", "Nothing is said on cups."),
                                          D61: ("no", "partially met", "Boiled once a week.")})

        self.assertEqual([], weighed["kettle-watcher"]["notes"])
        self.assertEqual(2, len(weighed["kettle-watcher"]["changed"]))

    def test_a_change_of_another_scope_row_gives_no_note_on_the_directive(self):
        _, weighed = self.weighed(kettle={"scope: Policy on Cups": ("no", "unable to determine", "Nothing is said on cups.")})

        self.assertEqual([], weighed["kettle-watcher"]["notes"])
        self.assertEqual([], weighed["kettle-watcher"]["problems"])

    def test_a_system_without_a_file_of_answers_stops(self):
        with self.assertRaises(SystemExit) as stop:
            review_marks.weigh({"marks": {"milk-frother": []}}, self.root)

        self.assertIn("there is no file of answers for milk-frother", str(stop.exception))


GOOD = {
    "scope: " + DIRECTIVE: ("no", "unable to determine", "No date is given, so clause 1.2 stays open."),
    "scope: " + TOOL: ("no", "unable to determine", "It follows the Directive."),
    D61: ("yes", "", ""),
    D62: ("yes", "do not accept: unable to determine", "Milk is named, so something is said."),
    D63: ("No", "Partially met; also accept: not met", "The pot is warmed | on some days."),
    CUP: ("no", "met", "The third sentence says the cups are washed."),
}


class TheFilesAfterAReview(Folder):
    def apply(self, *flags, **marks):
        return self.run_main("marks", "--workbook", str(self.workbook(**marks)), "--apply", *flags)

    def test_the_changed_rows_the_status_and_the_review_are_written_and_no_other_line_changes(self):
        code, said = self.apply("--approve", kettle=GOOD)

        self.assertEqual(0, code, said)
        before, after = KETTLE.split("\n"), self.kettle.read_text(encoding="utf-8").split("\n")
        changed = [number for number, (old, new) in enumerate(zip(before, after)) if old != new]
        self.assertEqual([2, 10, 11, 23, 24, 30], changed)
        self.assertEqual(before[:len(before) - 1], [line if number not in changed else before[number] for number, line in enumerate(after[:len(before) - 1])])
        self.assertEqual("| Directive on Automated Decision-Making | unable to determine |  | No date is given, so clause 1.2 stays open. |", after[10])
        self.assertEqual("| Algorithmic Impact Assessment | unable to determine |  | It follows the Directive. |", after[11])
        self.assertEqual(f"| `{D62}` | 6.2: Add milk and sugar | partially met |  | Milk is named; sugar is not. Reviewer: Milk is named, so something is said. |", after[23])
        self.assertEqual(f"| `{D63}` | 6.3: Warm the pot | partially met | unable to determine, not met | The pot is warmed / on some days. |", after[24])
        self.assertEqual(f"| `{CUP}` | Item 01: Clean cups | met |  | The third sentence says the cups are washed. |", after[30])
        self.assertIn(f"written: {self.kettle.as_posix()}", said)

    def test_the_status_says_who_approved_when_and_how_much_was_read_and_keeps_how_the_draft_was_written(self):
        self.apply("--approve", kettle=GOOD)

        truth = grade_by_clause.load_truth(self.kettle)
        self.assertTrue(truth["approved"])
        self.assertEqual("Kawtar Salik", truth["approvedBy"])
        self.assertEqual("approved by Kawtar Salik on 16 November 2026. The reviewer read 6 of the 7 rows of this file and changed 5. "
                         "The other rows stand as they were. Written by the session (AI) on 1 November 2026, before any run of this entry.", truth["status"])

    def test_without_approve_the_status_stays_a_draft_and_says_what_was_read(self):
        code, _ = self.apply(kettle=GOOD)

        truth = grade_by_clause.load_truth(self.kettle)
        self.assertEqual(0, code)
        self.assertFalse(truth["approved"])
        self.assertEqual("draft, not approved. Kawtar Salik read 6 of the 7 rows of this file on 16 November 2026 and changed 5. "
                         "The other rows stand as they were. Written by the session (AI) on 1 November 2026, before any run of this entry.", truth["status"])

    def test_a_file_of_which_every_row_was_read_says_so(self):
        marks = {"scope: Policy on Cups": ("yes", "", ""), "cup-ethics/item-01": ("yes", "", ""), "cup-ethics/item-02": ("yes", "", "")}

        self.apply("--approve", brewer=marks)

        self.assertEqual("approved by Kawtar Salik on 16 November 2026. The reviewer read all 3 rows of this file and changed 0. "
                         "Written by the session (AI) on 2 November 2026.", grade_by_clause.load_truth(self.brewer)["status"])

    def test_the_rows_are_what_the_marks_asked_for_and_the_grader_reads_the_file(self):
        self.apply("--approve", kettle=GOOD)

        truth = grade_by_clause.load_truth(self.kettle)
        self.assertEqual({"expected": "unable to determine", "accept": [], "why": "No date is given, so clause 1.2 stays open."}, truth["scope"][DIRECTIVE])
        self.assertEqual({"expected": "no", "accept": ["unable to determine"], "why": "The system holds no cups."}, truth["scope"]["Policy on Cups"])
        self.assertEqual(("met", [], "The entry says the water is boiled."), tuple(truth["rows"][D61][name] for name in ("expected", "accept", "why")))
        self.assertEqual(("partially met", ["unable to determine", "not met"]), (truth["rows"][D63]["expected"], truth["rows"][D63]["accept"]))
        self.assertEqual(4, len(truth["rows"]))
        self.assertEqual(3, len(truth["scope"]))

    def test_the_review_names_every_row_that_was_read_and_what_a_changed_row_said_before(self):
        self.apply("--approve", kettle=GOOD)

        text = self.kettle.read_text(encoding="utf-8")
        review = text[text.index("## Review"):]
        self.assertTrue(text.endswith("|\n"))
        self.assertIn("\n\n## Review\n\nWhich rows a person read, and what a changed row said before. The grader does not read this part.\n\n"
                      "### Kawtar Salik, 16 November 2026\n\nFrom review.xlsx. Rows read: 6 of 7. Rows changed: 5. "
                      "What the reviewer says was read, of the whole review: the rows in dispute.\n\n"
                      "| Row | Mark | Before the review |\n|---|---|---|\n", text)
        self.assertIn(f"| `{D61}` | agreed | |", review)
        self.assertIn(f"| `scope: {DIRECTIVE}` | changed | yes. Why: It decides who gets tea. |", review)
        self.assertIn(f"| `{D63}` | changed | not met. Also accepted: partially met, unable to determine. Why: The entry says the pot is cold. |", review)
        self.assertIn(f"| `{CUP}` | changed | unable to determine. Why: The entry says nothing relevant. |", review)
        self.assertEqual(6, review.count("| `"))
        self.assertNotIn("Policy on Cups", review)

    def test_a_file_of_which_no_row_was_read_is_not_written_and_stays_a_draft(self):
        code, said = self.apply("--approve", kettle=GOOD)

        self.assertEqual(0, code)
        self.assertEqual(BREWER, self.brewer.read_text(encoding="utf-8"))
        self.assertNotIn("tea-brewer.md", said.split("ALL:")[1])
        self.assertFalse(grade_by_clause.load_truth(self.brewer)["approved"])

    def test_no_mark_at_all_writes_nothing(self):
        code, said = self.apply("--approve")

        self.assertEqual(0, code)
        self.assertIn("nothing written: no row is marked", said)
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))

    def test_one_problem_in_one_file_stops_the_writing_of_every_file(self):
        code, said = self.apply("--approve", kettle=GOOD, brewer={"cup-ethics/item-02": ("no", "", "")})

        self.assertEqual(1, code)
        self.assertIn("PROBLEMS (1). Nothing is written while one stands:", said)
        self.assertIn("  tea-brewer row 3 (cup-ethics/item-02): Agree says no and Change to is empty", said)
        self.assertNotIn("written:", said)
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))
        self.assertEqual(BREWER, self.brewer.read_text(encoding="utf-8"))

    def test_without_apply_nothing_is_written(self):
        code, said = self.run_main("marks", "--workbook", str(self.workbook(kettle=GOOD)))

        self.assertEqual(0, code)
        self.assertNotIn("written:", said)
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))

    def test_the_same_workbook_is_refused_a_second_time(self):
        book = self.workbook(kettle=GOOD)
        self.run_main("marks", "--workbook", str(book), "--apply", "--approve")
        once = self.kettle.read_text(encoding="utf-8")

        code, said = self.run_main("marks", "--workbook", str(book), "--apply", "--approve")

        self.assertEqual(1, code)
        self.assertIn("the row no longer says what the reviewer was shown", said)
        self.assertEqual(once, self.kettle.read_text(encoding="utf-8"))

    def test_a_review_of_agreed_rows_alone_is_refused_a_second_time(self):
        book = self.workbook(brewer={"cup-ethics/item-01": ("yes", "", "")})
        self.run_main("marks", "--workbook", str(book), "--apply")
        once = self.brewer.read_text(encoding="utf-8")

        with self.assertRaises(SystemExit) as stop:
            self.run_main("marks", "--workbook", str(book), "--apply")

        self.assertIn("tea-brewer.md: this review is in the file already (Kawtar Salik, 16 November 2026, from review.xlsx)", str(stop.exception))
        self.assertEqual(once, self.brewer.read_text(encoding="utf-8"))

    def test_a_second_review_is_added_under_the_first_and_the_status_keeps_the_first(self):
        self.run_main("marks", "--workbook", str(self.workbook(brewer={"cup-ethics/item-01": ("yes", "", "")})), "--apply", "--approve")
        second = self.workbook(brewer={"cup-ethics/item-02": ("no", "partially met", "One cup is dried.")}, name="second.xlsx",
                               me=read_me("Qussai Khader", "20 November 2026", "one row"))

        code, _ = self.run_main("marks", "--workbook", str(second), "--apply", "--approve")

        text = self.brewer.read_text(encoding="utf-8")
        truth = grade_by_clause.load_truth(self.brewer)
        self.assertEqual(0, code)
        self.assertEqual(1, text.count("## Review"))
        self.assertLess(text.index("### Kawtar Salik, 16 November 2026"), text.index("### Qussai Khader, 20 November 2026"))
        self.assertEqual("Qussai Khader", truth["approvedBy"])
        self.assertEqual("approved by Qussai Khader on 20 November 2026. The reviewer read 1 of the 3 rows of this file and changed 1. The other rows stand as they were. "
                         "Before this review the status was: approved by Kawtar Salik on 16 November 2026. The reviewer read 1 of the 3 rows of this file and changed 0. "
                         "The other rows stand as they were. Written by the session (AI) on 2 November 2026.", truth["status"])
        self.assertEqual("partially met", truth["rows"]["cup-ethics/item-02"]["expected"])

    def test_a_cell_that_did_not_change_keeps_the_way_it_is_written(self):
        self.apply(kettle={CUP: ("yes", "also accept: met", "The cups may be washed.")})

        line = next(line for line in self.kettle.read_text(encoding="utf-8").split("\n") if line.startswith(f"| `{CUP}`"))
        self.assertEqual(f"| `{CUP}` | Item 01: Clean cups | unable to determine | met | The entry says nothing relevant. Reviewer: The cups may be washed. |", line)

    def test_the_name_and_the_date_can_be_given_when_the_workbook_does_not_say(self):
        book = self.workbook(brewer={"cup-ethics/item-01": ("yes", "", "")}, me=read_me(None, None, None))

        with self.assertRaises(SystemExit) as stop:
            self.run_main("marks", "--workbook", str(book), "--apply")
        self.assertIn("the marks do not say who reviewed or when: give --name and --date", str(stop.exception))

        code, _ = self.run_main("marks", "--workbook", str(book), "--apply", "--approve", "--name", "Kawtar Salik", "--date", "17 November 2026")
        self.assertEqual(0, code)
        self.assertTrue(grade_by_clause.load_truth(self.brewer)["status"].startswith("approved by Kawtar Salik on 17 November 2026. The reviewer read 1 of the 3 rows"))

    def test_a_file_that_would_not_come_out_as_asked_is_not_written(self):
        before = review_marks.applied
        review_marks.applied = lambda one, *rest: before(one, *rest).replace("| met |  | The third sentence", "| not met |  | The third sentence")
        self.addCleanup(setattr, review_marks, "applied", before)

        with self.assertRaises(SystemExit) as stop:
            self.apply("--approve", kettle=GOOD)

        self.assertIn(f"kettle-watcher.md: the row {CUP} did not come out as asked, so nothing is written", str(stop.exception))
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))
        self.assertEqual(["kettle-watcher.md", "tea-brewer.md"], sorted(path.name for path in self.kettle.parent.iterdir()))

    def test_when_one_file_would_not_come_out_as_asked_no_file_is_written(self):
        before = review_marks.applied

        def broken(one, *rest):
            text = before(one, *rest)
            return text.replace("| partially met |  | One cup is dried. |", "| met |  | One cup is dried. |") if one["path"].name == "tea-brewer.md" else text

        review_marks.applied = broken
        self.addCleanup(setattr, review_marks, "applied", before)

        with self.assertRaises(SystemExit) as stop:
            self.apply("--approve", kettle=GOOD, brewer={"cup-ethics/item-02": ("no", "partially met", "One cup is dried.")})

        self.assertIn("tea-brewer.md: the row cup-ethics/item-02 did not come out as asked, so nothing is written", str(stop.exception))
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))
        self.assertEqual(BREWER, self.brewer.read_text(encoding="utf-8"))
        self.assertEqual(["kettle-watcher.md", "tea-brewer.md"], sorted(path.name for path in self.kettle.parent.iterdir()))

    def test_two_files_are_both_written_when_both_come_out_as_asked(self):
        code, said = self.apply("--approve", kettle=GOOD, brewer={"cup-ethics/item-02": ("no", "partially met", "One cup is dried.")})

        self.assertEqual(0, code)
        self.assertEqual(2, said.count("written: "))
        self.assertTrue(grade_by_clause.load_truth(self.kettle)["approved"])
        self.assertEqual("partially met", grade_by_clause.load_truth(self.brewer)["rows"]["cup-ethics/item-02"]["expected"])
        self.assertEqual(["kettle-watcher.md", "tea-brewer.md"], sorted(path.name for path in self.kettle.parent.iterdir()))

    def test_a_reason_of_before_with_two_spaces_in_it_is_no_reason_to_stop(self):
        self.brewer.write_text(BREWER.replace("The entry says the cups are washed.", "The entry says  the cups are washed."), encoding="utf-8")

        code, _ = self.apply(brewer={"cup-ethics/item-02": ("no", "partially met", "One cup is dried.")})

        self.assertEqual(0, code)
        self.assertIn("| met |  | The entry says  the cups are washed. |", self.brewer.read_text(encoding="utf-8"))

    def test_a_file_that_would_lose_a_row_is_not_written(self):
        before = review_marks.applied
        review_marks.applied = lambda one, *rest: before(one, *rest).replace(f"| `{D61}` | 6.1: Boil the water | met |  | The entry says the water is boiled. |\n", "")
        self.addCleanup(setattr, review_marks, "applied", before)

        with self.assertRaises(SystemExit) as stop:
            self.apply("--approve", kettle=GOOD)

        self.assertIn("the rows are not the rows of before, so nothing is written", str(stop.exception))
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))

    def test_a_status_that_would_not_come_out_as_asked_is_not_written(self):
        before = review_marks.status_line
        review_marks.status_line = lambda *arguments: before(*arguments[:6], False)
        self.addCleanup(setattr, review_marks, "status_line", before)

        with self.assertRaises(SystemExit) as stop:
            self.apply("--approve", kettle=GOOD)

        self.assertIn("the status did not come out as asked, so nothing is written", str(stop.exception))
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))

    def test_approve_without_apply_stops_before_anything_is_read(self):
        with self.assertRaises(SystemExit) as stop:
            self.run_main("marks", "--workbook", "no-such-file.xlsx", "--approve")

        self.assertIn("--approve goes with --apply", str(stop.exception))

    def test_a_workbook_and_the_packs_are_not_given_together_and_one_of_them_is_needed(self):
        for arguments in (["marks"], ["marks", "--workbook", "a.xlsx", "--packs", "docs/review"]):
            with self.assertRaises(SystemExit) as stop:
                self.run_main(*arguments)
            self.assertIn("give --workbook or --packs, one of the two", str(stop.exception))


class TheReport(Folder):
    def test_the_report_names_the_reviewer_each_file_each_change_and_the_sum(self):
        code, said = self.run_main("marks", "--workbook", str(self.workbook(kettle=GOOD, brewer={"cup-ethics/item-01": ("yes", "", "")})))

        lines = said.split("\n")
        self.assertEqual(0, code)
        self.assertEqual("MARKS from review.xlsx", lines[0])
        self.assertEqual("reviewer: Kawtar Salik | date: 16 November 2026 | read, as the reviewer says: the rows in dispute", lines[1])
        self.assertEqual("kettle-watcher: rows 7 | read 6 | agreed 1 | changed 5 | not read 1 | problems 0", lines[2])
        self.assertIn(f"  changed A1 scope: {DIRECTIVE}: yes -> unable to determine | No date is given, so clause 1.2 stays open.", lines)
        self.assertIn(f"  changed 6 {D63}: not met. Also accepted: partially met, unable to determine -> partially met. Also accepted: unable to determine, not met "
                      "| The pot is warmed / on some days.", lines)
        self.assertIn("tea-brewer: rows 3 | read 1 | agreed 1 | changed 0 | not read 2 | problems 0", lines)
        self.assertEqual("ALL: files 2 | rows 10 | read 7 | agreed 2 | changed 5 | problems 0", lines[-1])

    def test_a_workbook_with_no_name_says_so(self):
        _, said = self.run_main("marks", "--workbook", str(self.workbook(me=read_me(None, None, None))))

        self.assertIn("reviewer: (not named) | date: (not given) | read, as the reviewer says: (not said)", said)

    def test_a_note_is_printed_under_its_file(self):
        _, said = self.run_main("marks", "--workbook", str(self.workbook(kettle={"scope: " + DIRECTIVE: ("no", "unable to determine", "No date.")})))

        self.assertIn(f"  note the scope answer of the {DIRECTIVE} becomes unable to determine", said)

    def test_problems_end_with_one_and_are_listed_with_their_file(self):
        code, said = self.run_main("marks", "--workbook", str(self.workbook(kettle={D61: ("no", "met", "r")}, brewer={"cup-ethics/item-01": ("x", "", "")})))

        self.assertEqual(1, code)
        self.assertIn("ALL: files 2 | rows 10 | read 0 | agreed 0 | changed 0 | problems 2", said)
        self.assertIn(f"  kettle-watcher row 4 ({D61}): Agree says no and Change to gives the result the row has, met", said)
        self.assertIn("  tea-brewer row 2 (cup-ethics/item-01): \"x\" under Agree is not yes or no", said)


PACK = """# Review pack: Tea Brewer

**When you are done, fill this in.**

| | |
|---|---|
| Reviewed by | {who} |
| Date | {when} |
| What I read: all rows, or sections 1 and 2, or other | {what} |
| Anything wrong with a clause text or with the registration | |

## The registration

| | |
|---|---|
| Title | Tea Brewer |

## Scope: which instruments cover this system

| No. | Instrument | The clauses that decide | What the registration says | Expected | Reason | In dispute | Agree | Change to | Your reason |
|---|---|---|---|---|---|---|---|---|---|
| A1 | Policy on Cups | **Exclusion**, [6.3](https://example.org/a\\|b): text<br>more | (1) It brews. | no | The system holds no cups. | no |{scope}

## 2. Rows where a run answered at high confidence (1)

| No. | Clause | Clause text | What the registration says | Expected | Reason | Agree | Change to | Your reason |
|---|---|---|---|---|---|---|---|---|
| 1 | [Cup ethics, Item 01](https://example.org/1) | Clean cups | (2) Cups are washed. | met | The entry says the cups are washed. |{first}

## 3. The other rows (1)

| No. | Clause | Clause text | What the registration says | Expected | Reason | Agree | Change to | Your reason |
|---|---|---|---|---|---|---|---|---|
| 2 sample | [Cup ethics, Item 02](https://example.org/2) | Dry cups | Nothing found on this by the script. | not met | The entry says the cups are left wet. |{second}

## For the person who puts the marks into the answers

| No. | Row of the answers |
|---|---|
| A1 | `scope: Policy on Cups` |
| 1 | `cup-ethics/item-01` |
| 2 | `cup-ethics/item-02` |
"""

EMPTY = " | | |"

BLIND_SHEET = """# Blind set: Cup Sorter

| | |
|---|---|
| Answered by | {who} |
| Date | {when} |

## Scope: which instruments cover this system

| No. | Instrument | The clauses that decide | Your answer | Also acceptable | Your reason |
|---|---|---|---|---|---|
| A1 | Policy on Cups | **Exclusion**, 6.3 |{scope}

## Cup ethics (2)

| No. | Clause | Clause text | Your result | Also acceptable | Your reason |
|---|---|---|---|---|---|
| 1 | [Cup ethics, Item 01](https://example.org/1) | Clean cups |{first}
| 2 | [Cup ethics, Item 02](https://example.org/2) | Dry cups |{second}

## For the person who puts the answers into a file of answers

| No. | Row |
|---|---|
| A1 | `scope: Policy on Cups` |
| 1 | `cup-ethics/item-01` |
| 2 | `cup-ethics/item-02` |
"""


class MarksWrittenIntoThePacks(Folder):
    def packs(self, who="Kawtar Salik", when="16 November 2026", what="all rows", scope=EMPTY, first=EMPTY, second=EMPTY, blind=None):
        folder = self.root / "docs" / "review"
        (folder / "tea-brewer.md").write_text(PACK.format(who=who, when=when, what=what, scope=scope, first=first, second=second), encoding="utf-8")
        (folder / "README.md").write_text("# The packs\n\n| No. | Row of the answers |\n|---|---|\n| 1 | `not/a-pack` |\n", encoding="utf-8")
        if blind is not None:
            (folder / "blind" / "cup-sorter.md").write_text(BLIND_SHEET.format(**blind), encoding="utf-8")
        return folder

    def test_the_marks_of_a_pack_are_read_with_who_when_and_what(self):
        folder = self.packs(first=" yes | | |", second=" No | partially met; also accept: not met | One cup is dried \\| the rest is wet. |")

        found = review_marks.pack_marks(folder, self.root)

        self.assertEqual(("Kawtar Salik", "16 November 2026", "all rows", "the packs under " + folder.as_posix()),
                         (found["reviewer"], found["date"], found["read"], found["source"]))
        self.assertEqual(["tea-brewer"], list(found["marks"]))
        self.assertEqual([
            {"no": "A1", "key": "scope: Policy on Cups", "shown": "no", "agree": "", "change": "", "reason": ""},
            {"no": "1", "key": "cup-ethics/item-01", "shown": "met", "agree": "yes", "change": "", "reason": ""},
            {"no": "2", "key": "cup-ethics/item-02", "shown": "not met", "agree": "No", "change": "partially met; also accept: not met",
             "reason": "One cup is dried | the rest is wet."}], found["marks"]["tea-brewer"])

    def test_the_marks_of_the_packs_change_the_file_as_the_marks_of_a_workbook_do(self):
        folder = self.packs(first=" yes | | |", second=" no | partially met | One cup is dried. |")

        code, said = self.run_main("marks", "--packs", str(folder), "--apply", "--approve")

        truth = grade_by_clause.load_truth(self.brewer)
        self.assertEqual(0, code, said)
        self.assertEqual(("partially met", [], "One cup is dried."), tuple(truth["rows"]["cup-ethics/item-02"][name] for name in ("expected", "accept", "why")))
        self.assertTrue(truth["status"].startswith("approved by Kawtar Salik on 16 November 2026. The reviewer read 2 of the 3 rows of this file and changed 1."))
        self.assertIn(f"From the packs under {folder.as_posix()}. Rows read: 2 of 3. Rows changed: 1. "
                      "What the reviewer says was read, of the whole review: all rows.\n", self.brewer.read_text(encoding="utf-8"))
        self.assertEqual(KETTLE, self.kettle.read_text(encoding="utf-8"))

    def test_a_line_break_in_a_cell_of_a_pack_is_the_line_break_of_the_answers(self):
        text = PACK.format(who="K", when="d", what="w", scope=EMPTY, first=EMPTY, second=EMPTY).replace(
            "| not met | The entry says the cups are left wet. |", "| not met<br>Also accepted: unable to determine | The entry says the cups are left wet. |")
        folder = self.root / "docs" / "review"
        (folder / "tea-brewer.md").write_text(text, encoding="utf-8")

        found = review_marks.pack_marks(folder, self.root)

        self.assertEqual("not met\nAlso accepted: unable to determine", found["marks"]["tea-brewer"][2]["shown"])

    def test_packs_nobody_marked_name_nobody(self):
        found = review_marks.pack_marks(self.packs(who="", when="", what=""), self.root)

        self.assertEqual(("", "", ""), (found["reviewer"], found["date"], found["read"]))

    def test_the_name_in_the_box_of_a_pack_nobody_marked_is_not_taken(self):
        found = review_marks.pack_marks(self.packs(who="Somebody", when="1 January 2027"), self.root)

        self.assertEqual(("", ""), (found["reviewer"], found["date"]))

    def test_a_row_that_was_cut_from_its_table_stops(self):
        folder = self.packs(second=" no | met | a bar | too many |")

        with self.assertRaises(SystemExit) as stop:
            review_marks.pack_marks(folder, self.root)

        self.assertIn("tea-brewer.md: the rows 2 of its list are not in its tables. A row was cut or a bar was written into a cell", str(stop.exception))

    def test_a_pack_without_its_list_of_rows_stops(self):
        folder = self.packs()
        (folder / "tea-brewer.md").write_text("# Review pack: Tea Brewer\n", encoding="utf-8")

        with self.assertRaises(SystemExit) as stop:
            review_marks.pack_marks(folder, self.root)

        self.assertIn("the part \"## For the person who puts the marks into the answers\" is missing", str(stop.exception))

    def second_pack(self, folder, who, when):
        """A pack of the other system, with one row marked."""
        text = PACK.format(who=who, when=when, what="all rows", scope=EMPTY, first=" yes | | |", second=EMPTY)
        text = text.replace("| met | The entry says the cups are washed. |", "| unable to determine | The entry says nothing relevant. |")
        lines = [line for line in text.split("\n") if not line.startswith("| 2 sample |") and line != "| 2 | `cup-ethics/item-02` |"]
        (folder / "kettle-watcher.md").write_text("\n".join(lines), encoding="utf-8")

    def test_two_reviewers_in_the_packs_stop_until_one_is_given(self):
        folder = self.packs(first=" yes | | |")
        self.second_pack(folder, "Qussai Khader", "16 November 2026")

        found = review_marks.pack_marks(folder, self.root)
        self.assertEqual((["reviewer"], "Kawtar Salik; Qussai Khader"), (found["several"], found["reviewer"]))

        with self.assertRaises(SystemExit) as stop:
            self.run_main("marks", "--packs", str(folder))
        self.assertIn("the packs name more than one reviewer: Kawtar Salik; Qussai Khader. Give one with --name", str(stop.exception))

        code, said = self.run_main("marks", "--packs", str(folder), "--name", "Kawtar Salik")
        self.assertEqual(0, code)
        self.assertIn("ALL: files 2 | rows 10 | read 2 | agreed 2 | changed 0 | problems 0", said)

    def test_two_dates_in_the_packs_stop_until_one_is_given(self):
        folder = self.packs(first=" yes | | |")
        self.second_pack(folder, "Kawtar Salik", "17 November 2026")

        with self.assertRaises(SystemExit) as stop:
            self.run_main("marks", "--packs", str(folder), "--apply")
        self.assertIn("the packs name more than one date: 16 November 2026; 17 November 2026. Give one with --date", str(stop.exception))

        code, _ = self.run_main("marks", "--packs", str(folder), "--apply", "--date", "17 November 2026")
        self.assertEqual(0, code)
        self.assertIn("Kawtar Salik read 1 of the 3 rows of this file on 17 November 2026", grade_by_clause.load_truth(self.brewer)["status"])

    def test_the_answers_of_a_blind_sheet_are_read_from_the_packs(self):
        blind = {"who": "Kawtar Salik", "when": "15 November 2026", "scope": " no | | It holds no cups. |",
                 "first": " met | partially met | The cups are washed. |", "second": EMPTY}

        found = review_marks.pack_marks(self.packs(blind=blind), self.root)

        self.assertEqual("Cup Sorter", found["blind"]["cup-sorter"]["title"])
        self.assertEqual([
            {"no": "A1", "key": "scope: Policy on Cups", "result": "no", "accept": "", "reason": "It holds no cups.", "clause": "Policy on Cups"},
            {"no": "1", "key": "cup-ethics/item-01", "result": "met", "accept": "partially met", "reason": "The cups are washed.",
             "clause": "[Cup ethics, Item 01](https://example.org/1)"},
            {"no": "2", "key": "cup-ethics/item-02", "result": "", "accept": "", "reason": "", "clause": "[Cup ethics, Item 02](https://example.org/2)"}],
            found["blind"]["cup-sorter"]["rows"])
        self.assertEqual(("Kawtar Salik", "15 November 2026"), (found["reviewer"], found["date"]))


class ThePacksOfTheRepository(unittest.TestCase):
    """The packs under docs/review were made on 12 November 2026 from the files of answers of
    that day. The files may change after a review, so only what must stay true is held."""

    def test_every_pack_is_read_and_every_row_names_a_row_of_its_file_of_answers(self):
        found = review_marks.pack_marks(ROOT / "docs" / "review", ROOT)

        self.assertEqual(16, len(found["marks"]))
        self.assertEqual(736, sum(len(rows) for rows in found["marks"].values()))
        for stem, rows in found["marks"].items():
            truth = grade_by_clause.load_truth(ROOT / "register" / "expected" / "by-clause" / f"{stem}.md")
            for row in rows:
                self.assertIsNotNone(review_marks.row_of(truth, row["key"])[0], f"{stem}: {row['key']}")
            self.assertEqual(len(rows), len({row["key"] for row in rows}), stem)

    def test_the_two_sheets_of_the_blind_set_are_read_with_every_row(self):
        found = review_marks.pack_marks(ROOT / "docs" / "review", ROOT)

        self.assertEqual(["laptop-loan-priority-ranker", "local-history-photo-describer"], list(found["blind"]))
        rows = [row for sheet in found["blind"].values() for row in sheet["rows"]]
        self.assertEqual((139, 6), (len(rows), sum(1 for row in rows if row["key"].startswith("scope: "))))
        self.assertEqual("Tamarack Laptop Loan Priority Ranker", found["blind"]["laptop-loan-priority-ranker"]["title"])


def answers(name, scope, rows, status="draft"):
    lines = [f"# Expected findings by clause: {name}", "", f"Status: {status}", "", "## Scope", "",
             "| Instrument | Expected | Also accepted | Why |", "|---|---|---|---|"]
    lines += [f"| {instrument} | {expected} | {accept} | {why} |" for instrument, expected, accept, why in scope]
    lines += ["", "## Requirements", "", "| Requirement | Clause | Expected | Also accepted | Why |", "|---|---|---|---|---|"]
    lines += [f"| `{key}` | c | {expected} | {accept} | {why} |" for key, expected, accept, why in rows]
    return "\n".join(lines) + "\n"


class TheBlindSet(Folder):
    BLIND = [["A1", "Scope", "Scope: Policy on Cups", "6.3", "No.", "none", "It holds no cups.", "scope: Policy on Cups"],
             [1, "Cup ethics", "Cup ethics, Item 01", "Clean cups", "Met", "partially met, not met", "The cups | are washed.", "cup-ethics/item-01"],
             [2, "Cup ethics", "Cup ethics, Item 02", "Dry cups", "unable to determine", "-", "Nothing is said.", "cup-ethics/item-02"],
             [3, "Cup ethics", "Cup ethics, Item 03", "Stack cups", "", "", "", "cup-ethics/item-03"]]

    def session_wrote(self, folder, *stems):
        """The session's own answers are in the folder, as they must be before the reviewer's are taken out."""
        folder.mkdir(parents=True, exist_ok=True)
        for stem in stems:
            (folder / f"{stem}.session.md").write_text(self.SESSION, encoding="utf-8")

    def write(self, blind, *more):
        out = self.root / "docs" / "review" / "blind" / "answers"
        self.session_wrote(out, "cup-sorter")
        code, said = self.run_main("blind", "--workbook", str(self.workbook(blind=blind)), "--write", str(out), *more)
        return code, said, out / "cup-sorter.reviewer.md"

    def test_the_answers_of_the_reviewer_are_not_taken_out_before_the_session_wrote_its_own(self):
        out = self.root / "docs" / "review" / "blind" / "answers"

        with self.assertRaises(SystemExit) as stop:
            self.run_main("blind", "--workbook", str(self.workbook(blind=self.BLIND)), "--write", str(out))

        self.assertIn(f"cup-sorter.session.md is not in {out.as_posix()}: the session writes its own answers, and they are committed, "
                      "before the reviewer's are taken out of the marks. Nothing of them was shown or written", str(stop.exception))
        self.assertFalse(out.exists())

    def test_a_blind_sheet_nobody_answered_asks_for_nothing_of_the_session(self):
        blind = [row[:4] + ["", "", ""] + row[7:] for row in self.BLIND]
        out = self.root / "nowhere"

        code, said = self.run_main("blind", "--workbook", str(self.workbook(blind=blind)), "--write", str(out))

        self.assertEqual(0, code)
        self.assertIn("nothing written: no requirement row is answered", said)
        self.assertFalse(out.exists())

    def test_the_answers_of_the_reviewer_are_written_as_a_file_of_answers(self):
        code, said, path = self.write(self.BLIND)

        self.assertEqual(0, code, said)
        self.assertEqual(
            "# Expected findings by clause: Cup Sorter\n\n"
            "Status: draft. The first answers of Kawtar Salik on the blind set, 16 November 2026, written from the registration and the clause texts alone. "
            "Kept as they were written.\n\n"
            "## Scope\n\n| Instrument | Expected | Also accepted | Why |\n|---|---|---|---|\n| Policy on Cups | no |  | It holds no cups. |\n\n"
            "## Requirements\n\n| Requirement | Clause | Expected | Also accepted | Why |\n|---|---|---|---|---|\n"
            "| `cup-ethics/item-01` | Cup ethics, Item 01 | met | partially met, not met | The cups / are washed. |\n"
            "| `cup-ethics/item-02` | Cup ethics, Item 02 | unable to determine |  | Nothing is said. |\n", path.read_text(encoding="utf-8"))
        self.assertIn("BLIND cup-sorter: scope rows answered 1 | requirement rows answered 2 of 3 | not taken 0", said)
        self.assertIn(f"  written: {path.as_posix()}", said)
        self.assertFalse(grade_by_clause.load_truth(path)["approved"])

    def test_a_row_that_cannot_be_read_is_named_and_nothing_is_written(self):
        blind = [list(row) for row in self.BLIND]
        blind[1][4], blind[3][5] = "partly", "met"

        code, said, path = self.write(blind)

        self.assertEqual(1, code)
        self.assertIn("  NOT TAKEN row 1 (cup-ethics/item-01): \"partly\" under Your result is not one of: met, partially met, not met, not applicable, unable to determine", said)
        self.assertIn("  NOT TAKEN row 3 (cup-ethics/item-03): no result, and another cell is filled", said)
        self.assertIn("nothing written: the first answers are written whole or not at all", said)
        self.assertFalse(path.exists())
        self.assertEqual(["cup-sorter.session.md"], [found.name for found in path.parent.iterdir()])

    def test_when_one_system_has_a_row_that_cannot_be_read_no_system_is_written(self):
        (self.root / "docs" / "review" / "blind" / "saucer-stacker.json").write_text(json.dumps({"title": "Saucer Stacker"}), encoding="utf-8")
        bad = [[1, "Cup ethics", "Cup ethics, Item 01", "Clean cups", "perhaps", "", "r", "cup-ethics/item-01"]]
        book = write_workbook(self.root / "two.xlsx", [("Read me", read_me()), ("Blind 1", table("Cup Sorter", BLIND_HEAD, self.BLIND)),
                                                       ("Blind 2", table("Saucer Stacker", BLIND_HEAD, bad))])
        out = self.root / "out"
        self.session_wrote(out, "cup-sorter", "saucer-stacker")

        code, said = self.run_main("blind", "--workbook", str(book), "--write", str(out))

        self.assertEqual(1, code)
        self.assertIn("BLIND cup-sorter: scope rows answered 1 | requirement rows answered 2 of 3 | not taken 0", said)
        self.assertIn("BLIND saucer-stacker: scope rows answered 0 | requirement rows answered 0 of 1 | not taken 1", said)
        self.assertEqual(["cup-sorter.session.md", "saucer-stacker.session.md"], sorted(found.name for found in out.iterdir()))

    def test_two_systems_are_both_written(self):
        (self.root / "docs" / "review" / "blind" / "saucer-stacker.json").write_text(json.dumps({"title": "Saucer Stacker"}), encoding="utf-8")
        good = [[1, "Cup ethics", "Cup ethics, Item 01", "Clean cups", "not met", "", "They are stacked wet.", "cup-ethics/item-01"]]
        book = write_workbook(self.root / "two.xlsx", [("Read me", read_me()), ("Blind 1", table("Cup Sorter", BLIND_HEAD, self.BLIND)),
                                                       ("Blind 2", table("Saucer Stacker", BLIND_HEAD, good))])
        out = self.root / "out"
        self.session_wrote(out, "cup-sorter", "saucer-stacker")

        code, _ = self.run_main("blind", "--workbook", str(book), "--write", str(out))

        self.assertEqual(0, code)
        self.assertEqual(["cup-sorter.reviewer.md", "cup-sorter.session.md", "saucer-stacker.reviewer.md", "saucer-stacker.session.md"],
                         sorted(path.name for path in out.iterdir()))
        self.assertEqual("not met", grade_by_clause.load_truth(out / "saucer-stacker.reviewer.md")["rows"]["cup-ethics/item-01"]["expected"])

    def test_a_scope_row_takes_no_finding_word(self):
        blind = [list(row) for row in self.BLIND]
        blind[0][4] = "not applicable"

        code, said, path = self.write(blind)

        self.assertEqual(1, code)
        self.assertIn("NOT TAKEN row A1 (scope: Policy on Cups): \"not applicable\" under Your result is not one of: yes, no, unable to determine", said)
        self.assertFalse(path.exists())

    def test_a_result_that_is_also_named_as_acceptable_is_not_accepted_twice(self):
        blind = [list(row) for row in self.BLIND]
        blind[1][5] = "met, partially met"

        _, _, path = self.write(blind)

        self.assertEqual(["partially met"], grade_by_clause.load_truth(path)["rows"]["cup-ethics/item-01"]["accept"])

    def test_the_first_answers_are_never_written_over(self):
        self.write(self.BLIND)

        with self.assertRaises(SystemExit) as stop:
            self.write(self.BLIND)

        self.assertIn("cup-sorter.reviewer.md exists: the first answers are kept as they were written, and are not written over", str(stop.exception))

    def test_the_name_and_the_date_are_needed(self):
        out = self.root / "out"
        self.session_wrote(out, "cup-sorter")
        book = self.workbook(blind=self.BLIND, me=read_me(None, None, None))

        with self.assertRaises(SystemExit) as stop:
            self.run_main("blind", "--workbook", str(book), "--write", str(out))
        self.assertIn("the marks do not say who answered or when: give --name and --date", str(stop.exception))

        code, _ = self.run_main("blind", "--workbook", str(book), "--write", str(out), "--name", "Kawtar Salik", "--date", "15 November 2026")
        self.assertEqual(0, code)
        self.assertIn("The first answers of Kawtar Salik on the blind set, 15 November 2026", (out / "cup-sorter.reviewer.md").read_text(encoding="utf-8"))

    def test_blind_needs_to_be_told_what_to_do(self):
        with self.assertRaises(SystemExit) as stop:
            self.run_main("blind", "--workbook", str(self.workbook(blind=self.BLIND)))

        self.assertIn("give --write <folder> or --compare <folder>", str(stop.exception))

    def compare(self, reviewer, session):
        folder = self.root / "answers"
        folder.mkdir(exist_ok=True)
        (folder / "cup-sorter.reviewer.md").write_text(reviewer, encoding="utf-8")
        if session is not None:
            (folder / "cup-sorter.session.md").write_text(session, encoding="utf-8")
        return self.run_main("blind", "--compare", str(folder))

    REVIEWER = answers("Cup Sorter", [("Policy on Cups", "no", "", "It holds no cups."), ("Directive on Tea", "yes", "", "It decides.")],
                       [("a/1", "met", "", "r1"), ("a/2", "met", "", "r2"), ("a/3", "not met", "unable to determine", "r3"),
                        ("a/4", "unable to determine", "", "r4"), ("a/5", "partially met", "", "r5"), ("a/6", "met", "", "only the reviewer")])
    SESSION = answers("Cup Sorter", [("Policy on Cups", "no", "", "No cups."), ("Directive on Tea", "unable to determine", "yes", "No date.")],
                      [("a/1", "met", "", "s1"), ("a/2", "partially met", "", "s2"), ("a/3", "unable to determine", "", "s3"),
                       ("a/4", "unable to determine", "", "s4"), ("a/5", "not met", "met", "s5"), ("a/7", "met", "", "only the session")])

    def test_two_sets_of_answers_are_held_against_each_other_row_by_row(self):
        numbers = review_marks.compare(grade_by_clause.load_truth(self.write_file("r.md", self.REVIEWER)),
                                       grade_by_clause.load_truth(self.write_file("s.md", self.SESSION)))

        rows, scope = numbers["rows"], numbers["scope"]
        self.assertEqual((5, 2, 1), (rows["both"], rows["same"], rows["accepted"]))
        self.assertEqual(["a/2", "a/3", "a/5"], rows["differ"])
        self.assertEqual(["a/3"], rows["near"])
        self.assertEqual((["a/6"], ["a/7"]), (rows["reviewerOnly"], rows["sessionOnly"]))
        self.assertEqual({("met", "met"): 1, ("met", "partially met"): 1, ("not met", "unable to determine"): 1,
                          ("unable to determine", "unable to determine"): 1, ("partially met", "not met"): 1}, rows["table"])
        self.assertEqual((2, 1, 1, ["Directive on Tea"], ["Directive on Tea"]), (scope["both"], scope["same"], scope["accepted"], scope["differ"], scope["near"]))

    def write_file(self, name, text):
        path = self.root / name
        path.write_text(text, encoding="utf-8")
        return path

    def test_kappa_is_the_agreement_beyond_chance(self):
        # Five rows. The same on 2: 0.4. By chance: met 2/5 * 1/5, partially met 1/5 * 1/5, not met 1/5 * 1/5,
        # unable to determine 1/5 * 2/5: 0.08 + 0.04 + 0.04 + 0.08 = 0.24. Kappa: (0.4 - 0.24) / (1 - 0.24).
        numbers = review_marks.compare(grade_by_clause.load_truth(self.write_file("r.md", self.REVIEWER)),
                                       grade_by_clause.load_truth(self.write_file("s.md", self.SESSION)))

        self.assertAlmostEqual(0.16 / 0.76, numbers["rows"]["kappa"], places=9)
        # Two scope rows. The same on 1: 0.5. By chance: no 1/2 * 1/2, and no other answer is given by both: 0.25.
        self.assertAlmostEqual(0.25 / 0.75, numbers["scope"]["kappa"], places=9)

    def test_kappa_of_full_agreement_is_one_and_of_one_answer_everywhere_is_not_defined(self):
        self.assertAlmostEqual(1.0, review_marks.kappa([("met", "met"), ("not met", "not met"), ("met", "met")]))
        self.assertIsNone(review_marks.kappa([("met", "met"), ("met", "met")]))
        self.assertIsNone(review_marks.kappa([]))
        self.assertAlmostEqual(-0.5, review_marks.kappa([("met", "not met"), ("not met", "met"), ("met", "met")]))

    def test_the_comparison_is_printed_with_both_reasons_of_each_row_that_differs(self):
        code, said = self.compare(self.REVIEWER, self.SESSION)

        lines = said.split("\n")
        self.assertEqual(0, code)
        self.assertEqual("BLIND cup-sorter", lines[0])
        self.assertIn("  scope rows: answered by both 2 | the same result 1 (50.0%) | the same, or the result of one is accepted by the other 2 (100.0%) "
                      "| kappa 0.33 | by the reviewer alone 0 | by the session alone 0", lines)
        self.assertIn("  requirement rows: answered by both 5 | the same result 2 (40.0%) | the same, or the result of one is accepted by the other 3 (60.0%) "
                      "| kappa 0.21 | by the reviewer alone 1 | by the session alone 1", lines)
        self.assertIn("    reviewer met / session partially met: 1", lines)
        at = lines.index("    DIFFERS a/3 (one accepts the other)")
        self.assertEqual(["      reviewer: not met. Also accepted: unable to determine | r3", "      session:  unable to determine | s3"], lines[at + 1:at + 3])
        at = lines.index("    DIFFERS a/5")
        self.assertEqual(["      reviewer: partially met | r5", "      session:  not met. Also accepted: met | s5"], lines[at + 1:at + 3])
        self.assertIn("    BY THE REVIEWER ALONE a/6: met", lines)
        self.assertIn("    BY THE SESSION ALONE a/7: met", lines)
        self.assertNotIn("    DIFFERS a/1", lines)

    def test_the_result_of_one_that_the_other_accepts_counts_from_either_side(self):
        # a/5: the reviewer says partially met, the session not met and also met. Neither result is accepted by the other.
        session = self.SESSION.replace("| `a/5` | c | not met | met | s5 |", "| `a/5` | c | not met | partially met | s5 |")

        numbers = review_marks.compare(grade_by_clause.load_truth(self.write_file("r.md", self.REVIEWER)),
                                       grade_by_clause.load_truth(self.write_file("s.md", session)))

        self.assertEqual(["a/3", "a/5"], numbers["rows"]["near"])
        self.assertEqual(2, numbers["rows"]["accepted"])

    def test_the_session_writes_its_answers_before_the_two_are_compared(self):
        with self.assertRaises(SystemExit) as stop:
            self.compare(self.REVIEWER, None)

        self.assertIn("cup-sorter.session.md is missing: the session writes its answers before the two are held against each other", str(stop.exception))

    def test_a_folder_without_answers_of_a_reviewer_stops(self):
        (self.root / "empty").mkdir()

        with self.assertRaises(SystemExit) as stop:
            self.run_main("blind", "--compare", str(self.root / "empty"))

        self.assertIn("no <system>.reviewer.md in", str(stop.exception))


class TheCommandLine(Folder):
    def test_the_script_runs_as_a_program_and_prints_what_it_found(self):
        book = self.workbook(kettle={D61: ("yes", "", "")})
        out = io.StringIO()

        with contextlib.redirect_stdout(out):
            code = review_marks.main(["marks", "--workbook", str(book), "--root", str(self.root)])

        self.assertEqual(0, code)
        self.assertIn("ALL: files 2 | rows 10 | read 1 | agreed 1 | changed 0 | problems 0", out.getvalue())


if __name__ == "__main__":
    unittest.main()
