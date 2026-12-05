"""Word for word: what code holds a quote of a source against, with no model. Standard library only.

Used by the checks of a draft registration of the Gatehouse intake
(scripts/registration/registration_draft.py). The hub reads quotes by the same rules in C#
(WordForWord.cs), and registration/word-for-word.cases.json holds both to one answer, row by row.
"""
from itertools import combinations

# Marks a writer's tool changes without changing a word: curly quotation marks and apostrophes.
_SAME_MARKS = str.maketrans({"‘": "'", "’": "'", "“": '"', "”": '"'})

# The marks a writer adds at either end of a quote: a space, a full stop, a comma, a semicolon,
# a colon, a quotation mark of either kind, and the two French ones. They are taken off before
# the quote is held against the card. The hub takes the same marks off in C# (WordForWord.cs).
_END_MARKS = " .,;:" + "\"'" + "\u00ab\u00bb"


def normalize(text):
    """The text with every run of whitespace made one space, and curly marks made straight.

    Nothing else changes: the case of a letter, a comma and a hyphen all count. Whitespace is
    what str.split() takes as such: every sign with the Unicode property White_Space, and
    U+001C to U+001F. The hub reads the same signs so in C# (WordForWord.cs)."""
    return " ".join(text.translate(_SAME_MARKS).split())


def says_nothing(text):
    """True for a text with no letter and no digit: empty, or only spaces and marks."""
    return not any(sign.isalnum() for sign in text)


def trimmed(quote):
    """A quote as it is held against the card: normalized, without the marks a writer puts at
    either end. A quote may end with a full stop where the card goes on, or stand in
    quotation marks of its own."""
    return normalize(quote).strip(_END_MARKS)


def other_cases(sign):
    """The same letter in the other case, where that is one sign: "T" for "t". A sign with no
    other case, or whose other case is two signs, has none. Kept this simple so that the hub
    can do the same in C#."""
    return {other for other in (sign.lower(), sign.upper()) if len(other) == 1 and other != sign}


def _places_of(source, wanted):
    """Every place where the source holds the words wanted as they are written, each from the
    edge of a word to the edge of a word: (start, end), in the order of the source."""
    at = source.find(wanted)
    while at != -1:
        end = at + len(wanted)
        starts_a_word = at == 0 or not (source[at - 1].isalnum() and wanted[0].isalnum())
        ends_a_word = end == len(source) or not (source[end].isalnum() and wanted[-1].isalnum())
        if starts_a_word and ends_a_word:
            yield at, end
        at = source.find(wanted, at + 1)


def places(quote, text):
    """Every place where the text holds the quote word for word: (start, end) in normalize(text),
    in the order of the text.

    The same words in the same order, with the same letters, capitals and punctuation between
    them. Two things are forgiven, because they change no word: the marks at either end of the
    quote, and the case of its first letter, since a quote often starts in the middle of a
    sentence. A quote starts and ends at the edge of a word: "new" is not held by "renewed".
    A quote with no letter and no digit is held by nothing."""
    words = trimmed(quote)
    if says_nothing(words):
        return []
    source = normalize(text)
    found = []
    for wanted in sorted({words} | {other + words[1:] for other in other_cases(words[0])}):
        found.extend(_places_of(source, wanted))
    return sorted(found)


def held_word_for_word(quote, text):
    """True when the text holds the quote word for word, by the rules of places()."""
    return bool(places(quote, text))


def without(text, quotes):
    """What is left of a text when every place of every quote is cut out: the pieces between
    the cuts, normalized, in the order of the text. A piece that says nothing is left out.

    A quote that is held by one of these pieces stands at a place of the text that touches none
    of the quotes cut out."""
    source = normalize(text)
    pieces, at = [], 0
    for start, end in sorted(place for quote in quotes for place in places(quote, text)):
        if start > at:
            pieces.append(source[at:start])
        at = max(at, end)
    pieces.append(source[at:])
    return [piece.strip(" ") for piece in pieces if not says_nothing(piece)]


def two_different_places(quotes):
    """True when two of the quotes are different words of the card: neither holds the other.

    The same sentence twice, or a sentence and a part of it, is one place. A part starts and
    ends at the edge of a word, as a quote does in its source: "Level I" is no part of
    "Level II", so the two levels of a source are two places. The case of a letter is not
    looked at here."""
    said = [trimmed(quote).lower() for quote in quotes if not says_nothing(quote)]

    def holds(text, words):
        return any(True for _ in _places_of(text, words))

    return any(not holds(other, one) and not holds(one, other) for one, other in combinations(said, 2))
