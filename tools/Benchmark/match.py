"""Matches a published review's included studies to the records of a TraceableAI run (issue #1018).

The review side has only the reference entry as printed, with the title somewhere inside it. The run side has a
title (and sometimes a DOI) for each record. A run record matches a reference when its DOI is in the reference,
when its normalised title occurs in the normalised reference, or, failing both, when a stretch of the reference
is at least FUZZY_THRESHOLD similar to the title. Titles that are too short to be told apart never match.
"""
import difflib
import functools
import re
import unicodedata

FUZZY_THRESHOLD = 0.9
# A title shorter than this (in letters and digits) or with fewer words is too common to match on.
MIN_TITLE_CHARS = 25
MIN_TITLE_WORDS = 4
# Share of the title's words that must be in the reference before the slower similarity is measured.
PREFILTER = 0.7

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
        self.words = words(reference)
        self.spaced = " " + " ".join(self.words) + " "
        self.compact = "".join(self.words)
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


def similarity(title_words, ref):
    """The best similarity between the title and any stretch of the reference of about the same length."""
    if not title_words:
        return 0.0
    if sum(1 for w in set(title_words) if w in ref.word_set) / len(set(title_words)) < PREFILTER:
        return 0.0
    title = " ".join(title_words)
    n, best = len(title_words), 0.0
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
            best = max(best, matcher.ratio())
    return best if best >= FUZZY_THRESHOLD else 0.0


def match(title, doi, ref):
    """How a run record matches a reference: ("doi" | "title" | "fuzzy", score), or None."""
    if doi and doi_in(doi, ref):
        return ("doi", 1.0)
    if not long_enough(title):
        return None
    title_words = words(title)
    if " " + " ".join(title_words) + " " in ref.spaced or "".join(title_words) in ref.compact:
        return ("title", 1.0)
    score = similarity(title_words, ref)
    return ("fuzzy", score) if score >= FUZZY_THRESHOLD else None
