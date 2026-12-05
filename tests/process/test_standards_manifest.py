"""Run with:  python -m unittest discover -s tests/process -v

The manifest's document names are the canonical tokens: the register's frameworks
values and the retrieval filter are equality on them, so drift here breaks retrieval
silently. These tests make the drift loud.
"""
import json
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MANIFEST = json.loads((ROOT / "standards" / "manifest.json").read_text(encoding="utf-8"))
REGISTER = ROOT / "register"
SCHEMA = (ROOT / "db" / "standards-schema.sql").read_text(encoding="utf-8")

CANONICAL = {"Policy on Service and Digital", "Directive on Automated Decision-Making",
             "Algorithmic Impact Assessment", "AI Strategy", "AI ethics"}


class StandardsManifest(unittest.TestCase):
    def names(self):
        return [d["name"] for d in MANIFEST["documents"]]

    def test_the_five_minimum_documents_are_there_and_no_name_is_listed_twice(self):
        # The five of the challenge notice are the floor. The organization may list more beside
        # them (essential outcome 4B), each under its own name.
        self.assertTrue(CANONICAL <= set(self.names()), f"the manifest lacks: {CANONICAL - set(self.names())}")
        self.assertEqual(len(self.names()), len(set(name.lower() for name in self.names())))

    def test_every_register_framework_is_in_the_manifest(self):
        used = set()
        for path in list(REGISTER.glob("*.json")) + list((REGISTER / "off-board").glob("*.json")):
            entry = json.loads(path.read_text(encoding="utf-8"))
            used.update(v.strip() for v in entry["frameworks"].split(";"))
        retired = {document["name"] for document in MANIFEST.get("retired", [])}
        self.assertTrue(used <= set(self.names()),
                        f"register names a framework the manifest lacks: {used - set(self.names())}"
                        + (f". The manifest lists as retired: {sorted(used & retired)}. A retired name leaves the entries "
                           "with the document: an assessment of an entry that names it stops" if used & retired else ""))

    def test_urls_are_official_and_https(self):
        for document in MANIFEST["documents"]:
            for key in ("url", "urlFr"):
                url = document.get(key)
                if url is None:
                    self.assertIn("toCheck", document, f'{document["name"]} has no {key} and no toCheck note')
                    continue
                self.assertTrue(url.startswith("https://"), url)
                host = url.split("/")[2]
                self.assertTrue(host.endswith("canada.ca") or host.endswith("tbs-sct.gc.ca"),
                                f"{document['name']}: {host} is not an official host")

    def test_pages_are_official_https_with_a_known_split(self):
        for document in MANIFEST["documents"]:
            for page in document.get("pages", []):
                for key in ("url", "urlFr"):
                    url = page.get(key)
                    if url is None:
                        self.assertIn("toCheck", page, f'{document["name"]}: a page has no {key} and no toCheck note')
                        continue
                    self.assertTrue(url.startswith("https://"), url)
                    self.assertTrue(url.split("/")[2].endswith("canada.ca"), url)
                self.assertIn(page.get("split"), (None, "list-items", "clauses"), page["url"])

    def test_the_numbered_instruments_split_by_clause(self):
        # Findings F12: the two Treasury Board instruments are written as numbered clauses.
        splits = {d["name"]: d.get("split") for d in MANIFEST["documents"]}
        self.assertEqual(splits["Directive on Automated Decision-Making"], "clauses")
        self.assertEqual(splits["Policy on Service and Digital"], "clauses")
        for name, split in splits.items():
            self.assertIn(split, (None, "list-items", "clauses"), name)

    def test_the_guide_on_the_scope_of_the_directive_is_a_page_of_the_directive_cut_by_heading(self):
        # What a person reads to decide whether the Directive covers a system (decisions, 11 Nov 2026).
        directive = next(d for d in MANIFEST["documents"] if d["name"] == "Directive on Automated Decision-Making")
        pages = directive.get("pages", [])
        self.assertEqual(len(pages), 1)
        self.assertTrue(pages[0]["url"].endswith("/guide-scope-directive-automated-decision-making.html"))
        self.assertIsNone(pages[0].get("split"))

    def test_types_match_the_schema_vocabulary(self):
        for document in MANIFEST["documents"]:
            self.assertIn(document["type"], ("standard", "guideline", "principle"), document["name"])

    def test_schema_statuses_match_the_architecture(self):
        for status in ("'draft'", "'published'", "'retired'"):
            self.assertIn(status, SCHEMA)
        self.assertIn("vector(1536)", SCHEMA)
        self.assertIn("CREATE EXTENSION IF NOT EXISTS vector", SCHEMA)


if __name__ == "__main__":
    unittest.main()
