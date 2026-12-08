"""Matches a published review's included studies to the records of a TraceableAI run (issue #1018).

The review side has only the reference entry as printed, with the title somewhere inside it. The run side has a
title (and sometimes a DOI) for each record. A run record matches a reference when its DOI is in the reference,
when its normalised title occurs in the normalised reference, or, failing both, when a stretch of the reference
is at least FUZZY_THRESHOLD similar to the title. Titles that are too short to be told apart never match.

A title found inside the reference counts only when it is most of the reference's title, or the record's year or
first author's surname is also in the reference (issue #1125: the book chapter "Security Information and Event
Management (SIEM)" sits inside the title of Khayat et al. and is another work). The reference's title is not marked,
so the words around the found title up to a full stop, comma, semicolon or bracket stand for the rest of it: at most
MAX_EXTRA_WORDS of them, or half as many as the title has words, may be there. The same holds for the stretch a
match by similarity found, since a short title is also similar to part of a longer one.

A title too short to match on its own ("Testing SOAR tools in use") still counts when it is found whole and is most of
its stretch, and the record's year and its first author's surname are both in the reference (issue #1305).
"""
import difflib
import functools
import re
import unicodedata

FUZZY_THRESHOLD = 0.9
# A title shorter than this (in letters and digits) or with fewer words is too common to match on.
MIN_TITLE_CHARS = 25
MIN_TITLE_WORDS = 4
# A shorter title still matches when found whole with the year and first author's surname; this many words at least.
MIN_SHORT_WORDS = 3
# Share of the title's words that must be in the reference before the slower similarity is measured.
PREFILTER = 0.7
MAX_EXTRA_WORDS = 3
_BREAKS = re.compile(r"\.\s|[,;()\[\]]")

_LETTERS = str.maketrans({"ø": "o", "Ø": "o", "ł": "l", "Ł": "l", "ß": "ss", "æ": "ae", "Æ": "ae",
                          "œ": "oe", "Œ": "oe", "đ": "d", "Đ": "d", "ı": "i", "&": " and "})

# British spellings and their American forms. The same rules run on both sides, so a rule that also changes
# a word it was not meant for (such as "precise") changes it the same way everywhere and does no harm.
_WORDS = {
    "centre": "center", "centres": "centers", "fibre": "fiber", "fibres": "fibers", "metre": "meter",
    "metres": "meters", "litre": "liter", "litres": "liters", "theatre": "theater", "programme": "program",
    "programmes": "programs", "catalogue": "catalog", "dialogue": "dialog", "analogue": "analog",
    "defence": "defense", "licence": "license", "offence": "offense", "ageing": "aging", "grey": "gray",
    "aluminium": "aluminum", "tyre": "tire", "tyres": "tires", "artefact": "artifact", "artefacts": "artifacts",
    "judgement": "judgment", "enrolment": "enrollment", "fulfil": "fulfill", "mould": "mold", "moulds": "molds",
    "plough": "plow", "sceptical": "skeptical", "towards": "toward", "practise": "practice",
}
_RULES = [
    (re.compile(r"(behavi|col|fav|flav|hon|hum|lab|neighb|rum|harb|vap|arm|endeav|sav|od|tum|vig)our"), r"\1or"),
    (re.compile(r"^(haem|paed|anaem|orthopaed|encyclopaed)"), lambda m: m.group(1).replace("ae", "e")),
    (re.compile(r"^(oesoph|oestr|foet|manoeuv)"), lambda m: m.group(1).replace("oe", "e")),
    (re.compile(r"(\w{2,})is(e|es|ed|ing|ation|ations|er|ers)$"), r"\1iz\2"),
    (re.compile(r"(\w+)ys(e|es|ed|ing|er|ers)$"), r"\1yz\2"),
    (re.compile(r"(\w*[aeiou])ll(ing|ed|er|ers)$"), r"\1l\2"),
]


def _word(token):
    token = _WORDS.get(token, token)
    for pattern, replacement in _RULES:
        token = pattern.sub(replacement, token)
    return token


def words(text):
    """The normalised words of a text: lower case, no diacritics or punctuation, American spelling."""
    return list(_words(text or ""))


# Each run record is matched against every study, so its words are worked out once.
@functools.lru_cache(maxsize=65536)
def _words(text):
    text = unicodedata.normalize("NFKD", (text or "").translate(_LETTERS))
    text = "".join(c for c in text if not unicodedata.combining(c)).lower()
    return tuple(_word(t) for t in re.split(r"[\W_]+", text) if t)


def normalise(text):
    return " ".join(words(text))


def _doi(text):
    return re.sub(r"\s+", "", (text or "").lower())


def long_enough(title):
    w = words(title)
    return len(w) >= MIN_TITLE_WORDS and len("".join(w)) >= MIN_TITLE_CHARS


class Reference:
    """One study of the review, prepared once for matching."""

    def __init__(self, reference):
        self.text = reference
        self.words, self.breaks = [], []
        for piece in _BREAKS.split(reference or ""):
            piece_words = words(piece)
            self.breaks += [True] + [False] * (len(piece_words) - 1) if piece_words else []
            self.words += piece_words
        self.compact = "".join(self.words)
        self.starts = []
        at = 0
        for w in self.words:
            self.starts.append(at)
            at += len(w)
        self.word_set = set(self.words)
        self.doi_text = _doi(reference)


def doi_in(doi, ref):
    doi = _doi(doi)
    if doi.startswith("https://doi.org/"):
        doi = doi[len("https://doi.org/"):]
    if len(doi) < 10 or "/" not in doi:
        return False
    at = ref.doi_text.find(doi)
    while at >= 0:
        end = at + len(doi)
        after = ref.doi_text[end:end + 2]
        # The DOI goes on when the next character is part of one, or a full stop is followed by more of it.
        if not after or not (after[0].isalnum() or after[0] in "-_/" or (after[0] == "." and after[1:].isalnum())):
            return True
        at = ref.doi_text.find(doi, at + 1)
    return False


def _word_at(ref, char):
    return max(i for i, start in enumerate(ref.starts) if start <= char)


def _extra(ref, first, last):
    """The words beside a stretch of the reference, up to a full stop, comma, semicolon or bracket on each side."""
    before = first
    while before > 0 and not ref.breaks[before]:
        before -= 1
    after = last + 1
    while after < len(ref.words) and not ref.breaks[after]:
        after += 1
    return (first - before) + (after - last - 1)


def _contained(title_words, ref):
    """Each stretch (first word, last word) of the reference that holds the title, letter for letter."""
    title = "".join(title_words)
    at = ref.compact.find(title) if title else -1
    while at >= 0:
        yield _word_at(ref, at), _word_at(ref, at + len(title) - 1)
        at = ref.compact.find(title, at + 1)


def extra_words(title_words, ref):
    """The fewest words beside the title in its stretch of the reference, or None when it is not in it."""
    return min((_extra(ref, f, l) for f, l in _contained(title_words, ref)), default=None)


def _surname(author):
    name = author.split(",")[0] if "," in author else (author.split() or [""])[-1]
    return words(name)


def agrees(year, authors, ref, first):
    """Whether the record's year is in the reference, or its first author's surname comes before the title there."""
    if year and str(year) in ref.word_set:
        return True
    surname = _surname(authors[0]) if authors else []
    return bool(surname) and all(w in ref.words[:first] for w in surname)


def covers(title_words, extra):
    """Whether a title is most of its stretch: at most MAX_EXTRA_WORDS beside it, or half its own length."""
    return extra <= max(MAX_EXTRA_WORDS, len(title_words) // 2)


def similarity(title_words, ref):
    """The best similarity between the title and any stretch of the reference of about the same length."""
    return _closest(title_words, ref)[0]


def _closest(title_words, ref):
    if not title_words:
        return 0.0, 0, 0
    if sum(1 for w in set(title_words) if w in ref.word_set) / len(set(title_words)) < PREFILTER:
        return 0.0, 0, 0
    title = " ".join(title_words)
    n, best, where = len(title_words), 0.0, (0, 0)
    # The title is the second sequence, whose index SequenceMatcher builds once and keeps across windows.
    matcher = difflib.SequenceMatcher(None, autojunk=False)
    matcher.set_seq2(title)
    for size in (n - 1, n, n + 1):
        if size < 1:
            continue
        for start in range(0, max(1, len(ref.words) - size + 1)):
            matcher.set_seq1(" ".join(ref.words[start:start + size]))
            # Only a score at or above the threshold counts, so a stretch that cannot reach it is skipped.
            floor = max(best, FUZZY_THRESHOLD)
            if matcher.real_quick_ratio() < floor or matcher.quick_ratio() < floor:
                continue
            ratio = matcher.ratio()
            if ratio > best:
                best, where = ratio, (start, min(start + size, len(ref.words)) - 1)
    return (best, *where) if best >= FUZZY_THRESHOLD else (0.0, 0, 0)


def _short(title_words, ref, year, authors):
    """A short title counts only found whole, as most of its stretch, with both the year and the first author's
    surname in the reference (issue #1305: "Testing SOAR tools in use" has 21 letters)."""
    if len(title_words) < MIN_SHORT_WORDS or not year or str(year) not in ref.word_set:
        return None
    surname = _surname(authors[0]) if authors else []
    for first, last in _contained(title_words, ref):
        if surname and all(w in ref.words[:first] for w in surname) and covers(title_words, _extra(ref, first, last)):
            return ("title", 1.0)
    return None


def match(title, doi, ref, year=0, authors=None):
    """How a run record matches a reference: ("doi" | "title" | "fuzzy", score), or None."""
    if doi and doi_in(doi, ref):
        return ("doi", 1.0)
    title_words = words(title)
    if not long_enough(title):
        return _short(title_words, ref, year, authors)
    stretches = list(_contained(title_words, ref))
    if stretches:
        found, stretches = ("title", 1.0), [(_extra(ref, f, l), f) for f, l in stretches]
    else:
        score, first, last = _closest(title_words, ref)
        if score < FUZZY_THRESHOLD:
            return None
        found, stretches = ("fuzzy", score), [(_extra(ref, first, last), first)]
    if any(covers(title_words, extra) or agrees(year, authors, ref, first) for extra, first in stretches):
        return found
    return None
