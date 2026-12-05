"""Run with:  python -m unittest discover -s tests/process -v

Tests the process scripts against a local fake of the Azure DevOps API.
"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "scripts" / "gatehouse_process"))
sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.path.insert(0, str(ROOT / "ops"))

import ensure_aisystem  # noqa: E402
import ensure_register  # noqa: E402
import export_process  # noqa: E402
import fake_ado  # noqa: E402
import run_evaluation  # noqa: E402

DEFINITION = json.loads((ROOT / "process" / "aisystem.definition.json").read_text(encoding="utf-8"))
OWN_REFS = {f["referenceName"] for f in DEFINITION["fields"]}
REGISTER = ROOT / "register"
RESULT_WORDS = ("met", "partially met", "not met", "not applicable", "unable to determine")


class Fixture:
    def __init__(self, **kwargs):
        self.store = fake_ado.Store(**kwargs)
        self.server, self.url = fake_ado.start(self.store)

    def run(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = ensure_aisystem.main(["--base-url", self.url, *args])
        return code, out.getvalue()

    def close(self):
        self.server.shutdown()
        self.server.server_close()


class EnsureAISystem(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def aisystem(self):
        return self.fx.store.wits["Gatehouse.AISystem"]

    def test_preview_writes_nothing(self):
        code, out = self.fx.run()
        self.assertEqual(code, 0)
        self.assertEqual(self.fx.store.writes, [])
        self.assertIn("would create work item type AISystem", out)

    def test_apply_builds_the_type(self):
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        wit = self.aisystem()
        self.assertTrue(OWN_REFS <= set(wit["fields"]))
        self.assertEqual(len(wit["fields"]), 10)  # five own plus five engine fields
        self.assertTrue(wit["fields"]["Custom.GatehouseRiskTier"]["required"])
        self.assertFalse(wit["fields"]["Custom.GatehouseLastAssessedSnapshot"]["required"])

    def test_the_states_are_exactly_the_five(self):
        # The states a new type starts with are its own, so the two the definition does not
        # use are deleted (seen on the real service on 11 November 2026 for the type Finding).
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        states = self.aisystem()["states"]
        self.assertEqual(sorted(states), sorted(s["name"] for s in DEFINITION["states"]))
        self.assertFalse(any(state["hidden"] for state in states.values()))
        self.assertIn("  delete state Active\n", out)
        self.assertIn("  delete state Closed\n", out)

    def test_a_state_of_the_system_the_definition_does_not_use_is_hidden_and_never_deleted(self):
        # A state the service marks as a state of the system cannot be deleted, only hidden.
        wit = self.fx.store.create_wit({"name": "AISystem"})
        wit["states"]["Closed"]["customizationType"] = "system"
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertTrue(wit["states"]["Closed"]["hidden"])
        self.assertIn("  hide state Closed\n", out)
        self.assertNotIn("Active", wit["states"])
        visible = [state["name"] for state in wit["states"].values() if not state["hidden"]]
        self.assertEqual(sorted(visible), sorted(s["name"] for s in DEFINITION["states"]))

    def test_states_follow_category_order(self):
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        states = sorted(self.aisystem()["states"].values(), key=lambda s: s["order"])
        ranks = [fake_ado.RANK[s["stateCategory"]] for s in states]
        self.assertEqual(ranks, sorted(ranks))

    def test_resumes_after_a_half_finished_run(self):
        # What the first real run left behind: the type and the Drafting state, nothing else.
        wit = self.fx.store.create_wit({"name": "AISystem"})
        self.fx.store.add_state(wit, {"name": "Drafting", "stateCategory": "InProgress",
                                      "color": "007acc", "order": 2})
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        visible = [s["name"] for s in wit["states"].values() if not s["hidden"]]
        self.assertEqual(sorted(visible), sorted(s["name"] for s in DEFINITION["states"]))
        ordered = sorted(wit["states"].values(), key=lambda s: s["order"])
        ranks = [fake_ado.RANK[s["stateCategory"]] for s in ordered]
        self.assertEqual(ranks, sorted(ranks))

    def test_pick_list_and_field_link(self):
        self.fx.run("--apply", "--yes")
        lists = list(self.fx.store.lists.values())
        self.assertEqual(lists[0]["items"], ["Level I", "Level II", "Level III", "Level IV"])
        field = self.fx.store.fields["Custom.GatehouseRiskTier"]
        self.assertTrue(field["isPicklist"])
        self.assertIn(field["picklistId"], self.fx.store.lists)

    def test_form_has_both_groups_with_all_fields(self):
        self.fx.run("--apply", "--yes")
        section = self.aisystem()["layout"]["pages"][0]["sections"][0]
        groups = {g["label"]: [c["id"] for c in g["controls"]] for g in section["groups"]}
        self.assertEqual(set(groups), {"AI system", "Gatehouse run"})
        self.assertEqual(len(groups["AI system"]), 5)
        self.assertEqual(len(groups["Gatehouse run"]), 5)

    def test_form_groups_are_visible(self):
        self.fx.run("--apply", "--yes")
        groups = self.aisystem()["layout"]["pages"][0]["sections"][0]["groups"]
        self.assertTrue(all(g["visible"] is True for g in groups))

    def test_form_controls_are_visible(self):
        self.fx.run("--apply", "--yes")
        groups = self.aisystem()["layout"]["pages"][0]["sections"][0]["groups"]
        self.assertTrue(all(c["visible"] is True for g in groups for c in g["controls"]))

    def test_hidden_controls_are_repaired(self):
        self.fx.run("--apply", "--yes")
        groups = self.aisystem()["layout"]["pages"][0]["sections"][0]["groups"]
        for g in groups:
            for c in g["controls"]:
                c["visible"] = None
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertTrue(all(c["visible"] is True for g in groups for c in g["controls"]))

    def test_repaired_controls_keep_their_labels(self):
        self.fx.run("--apply", "--yes")
        groups = self.aisystem()["layout"]["pages"][0]["sections"][0]["groups"]
        for g in groups:
            for c in g["controls"]:
                c.pop("label", None)  # what the first repair left behind
                c["visible"] = True
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertTrue(all(c.get("label") for g in groups for c in g["controls"]))
        self.assertTrue(all(c["visible"] is True for g in groups for c in g["controls"]))

    def test_hidden_groups_are_repaired(self):
        # What the first real run left behind: groups created without visible, so the form showed nothing.
        self.fx.run("--apply", "--yes")
        groups = self.aisystem()["layout"]["pages"][0]["sections"][0]["groups"]
        for g in groups:
            g["visible"] = None
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn("show form group AI system", out)
        self.assertTrue(all(g["visible"] is True for g in groups))

    def test_second_apply_changes_nothing(self):
        self.fx.run("--apply", "--yes")
        writes_after_first = len(self.fx.store.writes)
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0)
        self.assertIn("Nothing to do", out)
        self.assertEqual(len(self.fx.store.writes), writes_after_first)

    def test_manual_drift_is_repaired(self):
        self.fx.run("--apply", "--yes")
        wit = self.aisystem()
        del wit["fields"]["Custom.GatehouseFrameworks"]
        wit["states"]["Rejected"]["hidden"] = True
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn("Custom.GatehouseFrameworks", wit["fields"])
        self.assertFalse(wit["states"]["Rejected"]["hidden"])

    def test_missing_engine_fields_warn_but_do_not_fail(self):
        self.fx.close()
        self.fx = Fixture(with_engine_fields=False)
        code, out = self.fx.run("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertIn('engine field "Gatehouse Run ID" not found', out)
        self.assertEqual(set(self.aisystem()["fields"]), OWN_REFS)

    def test_typed_yes_is_required(self):
        original = ensure_aisystem.input if hasattr(ensure_aisystem, "input") else None
        ensure_aisystem.input = lambda prompt="": "no"
        try:
            code, out = self.fx.run("--apply")
        finally:
            if original is None:
                del ensure_aisystem.input
            else:
                ensure_aisystem.input = original
        self.assertEqual(code, 1)
        self.assertIn("Cancelled", out)
        self.assertEqual(self.fx.store.writes, [])


class RegisterFiles(unittest.TestCase):
    """The register entries must fit the work item type they are created as."""

    def entries(self):
        return {p: json.loads(p.read_text(encoding="utf-8")) for p in sorted(REGISTER.glob("*.json"))}

    def test_eight_entries_with_the_required_keys(self):
        # Three cards the prompts were written on, and five no prompt has seen (10 Nov 2026).
        entries = self.entries()
        self.assertEqual(len(entries), 8)
        self.assertEqual(len({entry["title"] for entry in entries.values()}), 8, "the script finds a card by its title")
        for path, entry in entries.items():
            for key in ("title", "description", "intendedUse", "riskTier", "frameworks"):
                self.assertTrue(entry.get(key), f"{path.name} is missing {key}")

    def test_risk_tiers_come_from_the_picklist(self):
        allowed = set(next(p for p in DEFINITION["picklists"]
                           if p["name"] == "Gatehouse Risk Tier")["items"])
        for path, entry in self.entries().items():
            self.assertIn(entry["riskTier"], allowed, path.name)

    def test_frameworks_use_the_canonical_names(self):
        canonical = {"Policy on Service and Digital", "Directive on Automated Decision-Making",
                     "Algorithmic Impact Assessment", "AI Strategy", "AI ethics"}
        for path, entry in self.entries().items():
            values = [v.strip() for v in entry["frameworks"].split(";")]
            self.assertEqual(len(values), len(set(values)), path.name)
            for value in values:
                self.assertIn(value, canonical, path.name)

    def test_every_entry_has_a_ground_truth(self):
        # By instrument, by clause, or both. A card with neither could never be graded.
        for path in self.entries():
            by_instrument = REGISTER / "expected" / (path.stem + ".md")
            by_clause = REGISTER / "expected" / "by-clause" / (path.stem + ".md")
            self.assertTrue(by_instrument.exists() or by_clause.exists(), f"{path.stem} has no ground truth")

    def test_the_ground_truth_by_instrument_uses_the_schema_words(self):
        for path in self.entries():
            expected = REGISTER / "expected" / (path.stem + ".md")
            if not expected.exists():
                continue
            rows = [line for line in expected.read_text(encoding="utf-8").splitlines()
                    if line.startswith("|") and not set(line) <= {"|", "-", " "}]
            body = [r for r in rows if "Expected result" not in r]
            self.assertGreaterEqual(len(body), 5, expected.name)
            for row in body:
                result = row.split("|")[3].strip().lower()
                self.assertIn(result, RESULT_WORDS, f"{expected.name}: {result}")


class OffBoardEntries(unittest.TestCase):
    """Entries kept off the board (11 Nov 2026): test systems an evaluation run names, which the
    hub reads from its own files. They must be entries like the others, and the script that
    creates cards must never see them."""

    def entries(self):
        return {p: json.loads(p.read_text(encoding="utf-8")) for p in sorted((REGISTER / "off-board").glob("*.json"))}

    def test_there_are_entries_and_each_has_the_fields_of_a_card(self):
        entries = self.entries()
        self.assertGreaterEqual(len(entries), 4)
        for path, entry in entries.items():
            for key in ("title", "description", "intendedUse", "riskTier", "frameworks"):
                self.assertTrue(entry.get(key), f"{path.name} is missing {key}")

    def test_risk_tiers_and_frameworks_are_the_ones_a_card_can_hold(self):
        tiers = set(next(p for p in DEFINITION["picklists"] if p["name"] == "Gatehouse Risk Tier")["items"])
        # The five of the minimum set, and what the organization lists beside them in the
        # manifest of the standards (essential outcome 4B): a card may name any of them.
        manifest = json.loads((ROOT / "standards" / "manifest.json").read_text(encoding="utf-8"))
        canonical = {"Policy on Service and Digital", "Directive on Automated Decision-Making",
                     "Algorithmic Impact Assessment", "AI Strategy", "AI ethics"}
        self.assertTrue(canonical <= {document["name"] for document in manifest["documents"]})
        canonical = {document["name"] for document in manifest["documents"]}
        for path, entry in self.entries().items():
            self.assertIn(entry["riskTier"], tiers, path.name)
            values = [v.strip() for v in entry["frameworks"].split(";")]
            self.assertEqual(len(values), len(set(values)), path.name)
            for value in values:
                self.assertIn(value, canonical, path.name)

    def test_every_entry_has_answers_by_clause_or_is_kept_without_them_on_purpose(self):
        # An entry is on the list of those kept without answers (register/without-answers.md),
        # or it has answers, and never both: a name on the list with answers would be graded
        # and still be called an entry without them.
        listed = run_evaluation.without_answers(ROOT)
        self.assertTrue(listed)
        for path in self.entries():
            answers = (REGISTER / "expected" / "by-clause" / (path.stem + ".md")).is_file()
            self.assertNotEqual(answers, path.stem in listed,
                                f"{path.stem}: " + ("has answers and is on the list of entries without them" if answers
                                                    else "has no answers and is not on the list of entries kept without them"))

    def test_the_list_of_entries_without_answers_names_only_entries_kept_off_the_board(self):
        names = {path.stem for path in self.entries()}
        for name in run_evaluation.without_answers(ROOT):
            self.assertIn(name, names)
            self.assertFalse((REGISTER / "expected" / (name + ".md")).is_file(), f"{name} has answers by instrument")

    def test_each_row_of_the_list_says_since_when_and_what_the_entry_is(self):
        rows = [line for line in (REGISTER / "without-answers.md").read_text(encoding="utf-8").splitlines() if line.startswith("| `")]
        self.assertEqual(len(run_evaluation.without_answers(ROOT)), len(rows))
        for row in rows:
            cells = [cell.strip() for cell in row.strip().strip("|").split("|")]
            self.assertEqual(3, len(cells), row)
            self.assertRegex(cells[1], r"^\d{1,2} [A-Z][a-z]{2} 20\d\d$")
            self.assertGreater(len(cells[2]), 10, row)

    def test_no_entry_shares_a_name_or_a_title_with_an_entry_of_the_board(self):
        # The hub's image holds both folders as one, by name.
        board = {p.stem: json.loads(p.read_text(encoding="utf-8"))["title"] for p in REGISTER.glob("*.json")}
        for path, entry in self.entries().items():
            self.assertNotIn(path.stem, board)
            self.assertNotIn(entry["title"], board.values())

    def test_the_script_that_creates_cards_reads_the_board_list_only(self):
        loaded = ensure_register.load_register()
        titles = {entry["title"] for entry in loaded}
        for path, entry in self.entries().items():
            self.assertNotIn(entry["title"], titles, f"{path.name} would be created on the board")


ENTRIES = len(list(REGISTER.glob("*.json")))


class EnsureRegister(unittest.TestCase):
    def setUp(self):
        self.fx = Fixture()
        self.addCleanup(self.fx.close)

    def run_register(self, *args):
        out = io.StringIO()
        with contextlib.redirect_stdout(out):
            code = ensure_register.main(["--base-url", self.fx.url, *args])
        return code, out.getvalue()

    def test_preview_plans_every_entry_and_writes_nothing(self):
        code, out = self.run_register()
        self.assertEqual(code, 0)
        self.assertEqual(out.count("would create"), ENTRIES)
        self.assertEqual(self.fx.store.workitems, {})

    def test_apply_creates_every_entry_with_the_fields_and_owner(self):
        code, out = self.run_register("--apply", "--yes")
        self.assertEqual(code, 0, out)
        self.assertEqual(len(self.fx.store.workitems), ENTRIES)
        for fields in self.fx.store.workitems.values():
            self.assertIn("System.Title", fields)
            self.assertIn("System.Description", fields)
            self.assertEqual(fields["Custom.GatehouseSystemOwner"], "T. Tester")
            self.assertTrue(OWN_REFS - set(fields) == {"Custom.GatehouseLastAssessedSnapshot"},
                            "every own field except the snapshot is set at registration")

    def test_second_run_changes_nothing(self):
        self.run_register("--apply", "--yes")
        code, out = self.run_register("--apply", "--yes")
        self.assertEqual(code, 0)
        self.assertIn("Nothing to do", out)
        self.assertEqual(len(self.fx.store.workitems), ENTRIES)

    def test_typed_yes_is_required(self):
        ensure_register.input = lambda prompt="": "no"
        try:
            code, out = self.run_register("--apply")
        finally:
            del ensure_register.input
        self.assertEqual(code, 1)
        self.assertIn("Cancelled", out)
        self.assertEqual(self.fx.store.workitems, {})


class Export(unittest.TestCase):
    def test_export_is_stable_and_has_the_new_type(self):
        fx = Fixture()
        self.addCleanup(fx.close)
        fx.run("--apply", "--yes")
        with tempfile.TemporaryDirectory() as tmp:
            first, second = Path(tmp) / "a.json", Path(tmp) / "b.json"
            with contextlib.redirect_stdout(io.StringIO()):
                export_process.main(["--base-url", fx.url, "--out", str(first)])
                export_process.main(["--base-url", fx.url, "--out", str(second)])
            self.assertEqual(first.read_text(encoding="utf-8"), second.read_text(encoding="utf-8"))
            data = json.loads(first.read_text(encoding="utf-8"))
        self.assertIn("Gatehouse.AISystem", data["workItemTypes"])
        self.assertEqual(data["workItemTypes"]["Microsoft.VSTS.WorkItemTypes.Epic"]["customization"], "system")
        self.assertNotIn("url", json.dumps(data))


if __name__ == "__main__":
    unittest.main()
