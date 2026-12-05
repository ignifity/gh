"""The page workflow's script: the request file, what is fetched, what is printed of the
markup, and when the job is red. A fake stands in for the page."""
import json
import sys
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "ops"))

import show_page  # noqa: E402

GUIDE = ("https://www.canada.ca/en/government/system/digital-government/digital-government-innovations/"
         "responsible-use-ai/guide-scope-directive-automated-decision-making.html")
REASON = "a test"

PAGE = """<html><body><header><h5>In scope of the site header</h5></header>
<main>
  <h1>Guide on Tea</h1>
  <h3>Examples</h3>
  <section class="panel"><header class="panel-heading"><h5 class="panel-title">In scope</h5></header>
    <ul><li>Steeping   leaves</li></ul></section>
  <details><summary>Out of scope</summary><ul><li>Boiling water</li></ul></details>
  <p>Nothing here is in SCOPE of the kettle.</p>
</main>
<footer>In scope of the footer</footer></body></html>"""


def look(request, page=PAGE, status=200):
    said, asked = [], []

    def fetch(url):
        asked.append(url)
        return status, page

    code = show_page.run(show_page.check_request(request), fetch=fetch, say=said.append)
    return code, said, asked


def request(**more):
    held = {"url": GUIDE, "find": ["In scope"], "reason": REASON}
    held.update(more)
    return held


class RequestFile(unittest.TestCase):
    def refuse(self, held, words):
        with self.assertRaises(SystemExit) as stopped:
            show_page.check_request(held)
        self.assertIn(words, str(stopped.exception))

    def test_the_request_in_the_repository_is_a_valid_request(self):
        held = show_page.load_request(ROOT / "ops" / "page.json")
        self.assertIn(held["url"], show_page.manifest_urls())

    def test_only_a_page_the_manifest_names_is_looked_at(self):
        self.refuse(request(url="https://example.invalid/page.html"), "one the manifest names")
        self.refuse(request(url=GUIDE + "?x=1"), "one the manifest names")
        self.refuse({"find": ["x"], "reason": REASON}, "one the manifest names")

    def test_the_manifest_names_each_instrument_its_french_page_and_its_further_pages(self):
        urls = show_page.manifest_urls()
        self.assertIn(GUIDE, urls)
        self.assertIn("https://www.tbs-sct.canada.ca/pol/doc-eng.aspx?id=32592", urls)
        self.assertTrue(any("/fr/" in url for url in urls))
        self.assertEqual(len(urls), len(set(urls)))

    def test_a_request_says_why_and_what_to_look_for(self):
        self.refuse({"url": GUIDE, "find": ["x"]}, "give a reason")
        self.refuse(request(reason=" "), "give a reason")
        self.refuse({"url": GUIDE, "reason": REASON}, "under \"find\"")
        for words in ([], "In scope", [""], ["x", 7], [" "]):
            self.refuse(request(find=words), "under \"find\"")
        self.refuse(request(find=["x"] * (show_page.MAX_WORDS + 1)), f"at most {show_page.MAX_WORDS} texts")
        self.refuse([], "must be an object")

    def test_a_name_the_script_does_not_know_stops_the_request(self):
        self.refuse(request(save="out.html"), "unknown name(s): save")

    def test_the_context_is_a_number_of_characters_within_bounds(self):
        for context in (19, show_page.MAX_CONTEXT + 1, "300", 30.5, True):
            self.refuse(request(context=context), "a number of characters")
        show_page.check_request(request(context=20))
        show_page.check_request(request(context=show_page.MAX_CONTEXT))

    def test_a_request_file_is_read_from_disk(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "page.json"
            path.write_text(json.dumps(request()), encoding="utf-8")
            self.assertEqual(show_page.load_request(path)["find"], ["In scope"])


class Looking(unittest.TestCase):
    def test_the_page_the_request_names_is_fetched_once(self):
        _, _, asked = look(request())
        self.assertEqual(asked, [GUIDE])

    def test_only_the_main_part_of_the_page_is_searched_whatever_the_case_of_the_word(self):
        code, said, _ = look(request(context=60))
        self.assertEqual(code, 0)
        self.assertIn('FIND: "In scope": 2 place(s) inside main', said)
        shown = [line for line in said if line.startswith("  [")]
        self.assertEqual(len(shown), 2)
        self.assertIn('<header class="panel-heading"><h5 class="panel-title">In scope</h5></header>', shown[0])
        self.assertIn("is in SCOPE of the kettle", shown[1])
        self.assertFalse(any("site header" in line or "footer" in line for line in said))

    def test_the_markup_is_shown_on_one_line_with_as_much_context_as_asked(self):
        _, said, _ = look(request(find=["Out of scope"], context=30))
        shown = [line for line in said if line.startswith("  [")]
        # 30 characters of the page on each side of the word, then every run of white space as one space.
        self.assertEqual(shown, ["  [1] /section> <details><summary>Out of scope</summary><ul><li>Boiling wate"])

    def test_the_elements_inside_main_are_counted(self):
        _, said, _ = look(request())
        self.assertIn(
            "  elements inside main: header 1, details 1, summary 1, table 0, dl 0, section 1, h1 1, h2 0, h3 1, h4 0, h5 1, h6 0", said)
        self.assertIn(f"  {len(PAGE)} characters, {len(show_page.main_part(PAGE))} inside the main element", said)

    def test_a_page_without_a_main_element_is_searched_whole(self):
        code, said, _ = look(request(find=["footer"]), page="<html><body><p>The footer text.</p></body></html>")
        self.assertEqual(code, 0)
        self.assertIn('FIND: "footer": 1 place(s) inside main', said)

    def test_no_more_places_are_shown_than_the_limit_and_the_count_is_still_whole(self):
        many = "<main>" + "<p>In scope</p>" * (show_page.MAX_PLACES + 3) + "</main>"
        _, said, _ = look(request(context=20), page=many)
        self.assertIn(
            f'FIND: "In scope": {show_page.MAX_PLACES + 3} place(s) inside main, the first {show_page.MAX_PLACES} shown', said)
        self.assertEqual(len([line for line in said if line.startswith("  [")]), show_page.MAX_PLACES)

    def test_a_word_with_marks_of_a_pattern_is_looked_for_as_written(self):
        code, said, _ = look(request(find=["(a.b)"]), page="<main><p>axb and (a.b)</p></main>")
        self.assertEqual(code, 0)
        self.assertIn('FIND: "(a.b)": 1 place(s) inside main', said)


class WhenTheJobIsRed(unittest.TestCase):
    def test_a_word_that_is_not_on_the_page_is_a_failure_after_the_others_are_shown(self):
        code, said, _ = look(request(find=["Not on the page", "In scope"]))
        self.assertEqual(code, 1)
        self.assertIn('FIND: "Not on the page": 0 place(s) inside main', said)
        self.assertIn('FIND: "In scope": 2 place(s) inside main', said)
        self.assertEqual(said[-1], "FAILED: 1 of the texts are not on the page.")

    def test_a_page_that_cannot_be_fetched_is_a_failure_and_nothing_is_searched(self):
        code, said, _ = look(request(), page="Not  Found", status=404)
        self.assertEqual(code, 1)
        self.assertEqual(said, ["FAILED: the page answered 404: Not Found"])

    def test_a_look_that_found_everything_is_green(self):
        code, said, _ = look(request())
        self.assertEqual(code, 0)
        self.assertEqual(said[-1], "LOOK: done.")


class TheWorkflow(unittest.TestCase):
    WORKFLOW = (ROOT / ".github" / "workflows" / "page.yml").read_text(encoding="utf-8")

    def test_it_runs_on_a_change_of_the_request_file_and_on_nothing_else(self):
        self.assertIn("    paths:\n      - 'ops/page.json'\n", self.WORKFLOW)
        self.assertEqual(self.WORKFLOW.count("      - '"), 1)

    def test_it_signs_in_nowhere_and_may_only_read_the_repository(self):
        self.assertNotIn("azure/login", self.WORKFLOW)
        self.assertNotIn("secrets.", self.WORKFLOW)
        self.assertNotIn("id-token", self.WORKFLOW)
        self.assertIn("permissions:\n  contents: read\n", self.WORKFLOW)

    def test_it_runs_the_script_on_the_request(self):
        self.assertIn("python3 ops/show_page.py ops/page.json", self.WORKFLOW)


if __name__ == "__main__":
    unittest.main()
