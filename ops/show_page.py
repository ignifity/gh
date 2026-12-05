"""Shows how a page of the standards is marked up around given words, for the page workflow
(.github/workflows/page.yml).

The request is the file ops/page.json, changed by pull request:

    {
      "url": "https://www.canada.ca/en/.../guide-scope-directive-automated-decision-making.html",
      "find": ["In scope", "Out of scope"],
      "context": 300,
      "reason": "..."
    }

The parser reads a page by its elements, so what it gives depends on how the page is marked
up, and a description of the page is not the page. This script fetches the page as the indexer
does and prints, for each of the words, the markup around each place they stand, and a count
of the elements inside the main part of the page that have misled the parser before. A person
then reads the markup itself before a rule of the parser is written.

Only a page the manifest names can be asked for (standards/manifest.json): the pages the
organization indexes already, all public. Nothing is written anywhere, and no sign in is
needed: the page is public. The repository holds no copy of the Crown texts; a part of a
public page in a log is not a copy in the repository.

The job is red when the request is not valid, when the page cannot be fetched, or when one of
the words is not on the page: then the question was wrong, and a person must look.
"""
import json
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
MAX_WORDS = 12
MAX_PLACES = 6
MAX_CONTEXT = 1500
COUNTED = ("header", "details", "summary", "table", "dl", "section", "h1", "h2", "h3", "h4", "h5", "h6")


def manifest_urls(root=ROOT):
    """Every address the manifest names: each instrument, its French page, and its further pages."""
    manifest = json.loads((Path(root) / "standards" / "manifest.json").read_text(encoding="utf-8"))
    urls = []
    for document in manifest["documents"]:
        for holder in [document, *document.get("pages", [])]:
            for name in ("url", "urlFr"):
                if holder.get(name):
                    urls.append(holder[name])
    return urls


def load_request(path, root=ROOT):
    return check_request(json.loads(Path(path).read_text(encoding="utf-8")), root)


def check_request(request, root=ROOT):
    def stop(message):
        raise SystemExit(f"ops/page.json: {message}")

    if not isinstance(request, dict):
        stop("the request must be an object.")
    unknown = sorted(set(request) - {"url", "find", "context", "reason"})
    if unknown:
        stop(f"unknown name(s): {', '.join(unknown)}.")
    if not isinstance(request.get("reason"), str) or not request["reason"].strip():
        stop("give a reason: why this look at the page is asked for.")
    if request.get("url") not in manifest_urls(root):
        stop("the url must be one the manifest names (standards/manifest.json): only a page that is indexed is looked at.")
    words = request.get("find")
    if not isinstance(words, list) or not words or not all(isinstance(word, str) and word.strip() for word in words):
        stop("name the words to look for under \"find\", as a list of texts.")
    if len(words) > MAX_WORDS:
        stop(f"at most {MAX_WORDS} texts in one request.")
    context = request.get("context", 300)
    if not isinstance(context, int) or not 20 <= context <= MAX_CONTEXT:
        stop(f"\"context\" is a number of characters from 20 to {MAX_CONTEXT}.")
    return request


def fetch(url, timeout=60):
    """The page as the indexer asks for it. Returns (status, text)."""
    request = urllib.request.Request(url, headers={"User-Agent": "GatehouseIndexer/0.1"})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return response.status, response.read().decode("utf-8", "replace")
    except urllib.error.HTTPError as error:
        return error.code, error.read().decode("utf-8", "replace")
    except (urllib.error.URLError, TimeoutError) as error:
        return 0, f"no answer: {error}"


def main_part(html):
    """What is inside the main element, or the whole page when it has none."""
    found = re.search(r"<main\b.*?</main>", html, re.S | re.I)
    return found.group(0) if found else html


def one_line(text):
    return re.sub(r"\s+", " ", text).strip()


def places(html, word, context, limit=MAX_PLACES):
    """The markup around each place the word stands, the first `limit` of them, and how many
    places there are in all. The word is looked for as written, whatever its case."""
    found = [match.start() for match in re.finditer(re.escape(word), html, re.I)]
    shown = [one_line(html[max(0, at - context): at + len(word) + context]) for at in found[:limit]]
    return shown, len(found)


def counts(html):
    """How many elements of each counted name the text holds."""
    return {name: len(re.findall(rf"<{name}\b", html, re.I)) for name in COUNTED}


def run(request, fetch=fetch, say=print):
    status, html = fetch(request["url"])
    if status != 200:
        say(f"FAILED: the page answered {status}: {one_line(html)[:200]}")
        return 1
    main = main_part(html)
    say(f"PAGE: {request['url']}")
    say(f"  {len(html)} characters, {len(main)} inside the main element")
    say("  elements inside main: " + ", ".join(f"{name} {number}" for name, number in counts(main).items()))
    missing = 0
    for word in request["find"]:
        shown, total = places(main, word, request.get("context", 300))
        say(f"FIND: \"{word}\": {total} place(s) inside main" + (f", the first {len(shown)} shown" if total > len(shown) else ""))
        if total == 0:
            missing += 1
        for number, text in enumerate(shown, 1):
            say(f"  [{number}] {text}")
    if missing:
        say(f"FAILED: {missing} of the texts are not on the page.")
        return 1
    say("LOOK: done.")
    return 0


def main(argv=None):
    argv = sys.argv[1:] if argv is None else argv
    request = load_request(argv[0] if argv else Path(__file__).resolve().parent / "page.json")
    print(f"Reason: {request['reason']}")
    return run(request)


if __name__ == "__main__":
    sys.exit(main())
