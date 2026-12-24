"""Marks personal data in a transcript: "Лёша дома" becomes "[PER: Лёша] дома".

    python natasha_redact.py transcript.txt

The application replaces the marks with aliases and sends the text to a cloud model. So any failure
ends with an error and an empty stdout, and an error message never contains the text.

The entity model was trained on news, where names are capitalised and ordinary words are not. In
recognised speech it is often the other way round. Names and places are therefore looked up in a
morphological dictionary first, and the model reads the text with their case corrected.
"""

import json
import re
import sys
from collections.abc import Iterable, Iterator
from dataclasses import dataclass
from functools import cache
from pathlib import Path

import pymorphy3
from natasha import Doc, NewsEmbedding, NewsNERTagger, Segmenter

NAME_TAGS = {"Name": "PER", "Patr": "PER", "Surn": "PER", "Geox": "LOC", "Orgn": "ORG"}
# The share of dictionary readings that must be names. "Вера" is usually faith, "Игорь" is not.
MIN_NAME_SCORE = 0.5

# What the application puts in the place of a name. A question to the chat may already have some.
ALIAS = re.compile(r"\[[A-Z]+_\d+\]")
WORD = re.compile(r"[^\W\d_]+(?:-[^\W\d_]+)*")
MONTH = r"(?:январ|феврал|март|апрел|ма[йяе]|июн|июл|август|сентябр|октябр|ноябр|декабр)[а-яё]{0,2}"
STREET = (
    r"(?:улиц[а-яё]{1,2}|ул|проспект[а-яё]{0,2}|пр-т|площад[а-яё]{1,2}|пл|переул[а-яё]{2,4}|пер"
    r"|шоссе|ш|бульвар[а-яё]{0,2}|набережн[а-яё]{2,3})"
)
INSTITUTION = (
    r"(?:школ|роддом|гимнази|лице[йяюе]|гкб|больниц|поликлиник|клиник|детск\w+ сад|институт"
    r"|университет)[а-яё]*"
)
BUSINESS = r"(?:клиник|центр|фонд|санатори|фирм|компани|кафе|ресторан|магазин|отел|гостиниц)[а-яё]*"
HOUSE = r"\d+[/\w-]*(?:\s+\d+)*"
# Matched after _spoken_numbers_to_digits, where a number said in words looks like "000".
PATTERNS = (
    ("EMAIL", r"[\w.%+-]+@[\w.-]+\.[a-z]{2,}"),
    ("EMAIL", r"[\w.-]+(?:\s+точка\s+\w+)*\s+собака\s+\w+(?:\s+точка)?\s+(?:ру|ком|нет|орг)\b"),
    ("URL", r"https?://[^\s\"'<>]+[^\s\"'<>.,!?:;]"),
    (
        "PHONE",
        r"(?<!\d)(?:\+?\d{1,3}[-\s.]?)?\(?\d{3}\)?[-\s.]?\d{3}[-\s.]?\d{2}[-\s.]?\d{2}(?!\d)",
    ),
    ("PHONE", r"(?:\bплюс\s+)?\b\d+(?:\s+\d+){4,}\b"),
    ("DATE", rf"\b\d+(?:-?го)?(?:\s+\d+)?\s+{MONTH}\b(?:(?:\s+\d+)+\s+года?\b|\s+[12]\d{{3}}\b)?"),
    # A street name of one to three words and a house number.
    (
        "ADDRESS",
        rf"\b{STREET}\b\.?(?:\s+[а-яё\d-]+){{1,3}}?,?(?:\s+(?:дом[а-яё]?|д\.?))?\s+{HOUSE}",
    ),
    ("ADDRESS", rf"\b[а-яё-]+\s+{STREET},?\s+дом[а-яё]?\s+{HOUSE}"),
    # "В больнице два дня" has no number of a hospital, "больница 2" does.
    ("ORG", rf"\b{INSTITUTION}\s+[1-9]\d*"),
    (
        "ORG",
        rf"\b(?:детск\w+\s+)?(?:{INSTITUTION}|{BUSINESS})(?:\s+[а-яё]+){{0,3}}?\s+(?:номер\s+|№\s*)\d+(?:\s+\d+)*",
    ),
    ("ORG", r"\b(?:ООО|ОАО|ЗАО|ПАО|АО)\s+[\"«]?\w+[\"»]?"),
)
# If entities overlap, the first kind in this list names the whole piece.
KINDS = ("EMAIL", "URL", "PHONE", "DATE", "ADDRESS", "ORG", "PER", "LOC")


@dataclass(frozen=True)
class Entity:
    kind: str
    start: int
    end: int


@dataclass(frozen=True)
class WordLists:
    """Words the clinic has listed itself. They are matched by the beginning of a word."""

    organizations: tuple[str, ...]
    locations: tuple[str, ...]
    never_hide: frozenset[str]


def find_entities(text: str) -> list[Entity]:
    """Entities in order, without overlaps. None of them crosses a line."""
    text = ALIAS.sub(lambda alias: "|" * len(alias[0]), text)
    lists = _word_lists()
    lines = [(match.start(), match[0]) for match in re.finditer(r"[^\r\n]+", text)]
    found = [
        Entity(entity.kind, offset + entity.start, offset + entity.end)
        for offset, line in lines
        for entity in (*_from_patterns(line), *_from_lists(line, lists), *_from_model(line))
        if line[entity.start : entity.end].lower() not in lists.never_hide
    ]
    return _merge(text, [*found, *_same_people(text, found)])


def mark(text: str) -> str:
    parts, position = [], 0
    for entity in find_entities(text):
        # A web address may contain the bracket that ends the mark.
        original = text[entity.start : entity.end].replace("\\", r"\\").replace("]", r"\]")
        parts += [text[position : entity.start], f"[{entity.kind}: {original}]"]
        position = entity.end
    return "".join([*parts, text[position:]])


def _from_patterns(line: str) -> Iterator[Entity]:
    digits = _spoken_numbers_to_digits(line)
    for kind, pattern in PATTERNS:
        for match in re.finditer(pattern, digits, re.IGNORECASE):
            yield Entity(kind, *match.span())
    for match in re.finditer(rf"\b{BUSINESS}\s+([а-яё-]+)", line, re.IGNORECASE):
        if _is_title(match[1]):
            yield Entity("ORG", *match.span())


def _spoken_numbers_to_digits(line: str) -> str:
    """Speech recognition writes "дом тридцать два". Positions in the line stay the same."""
    return WORD.sub(lambda word: "0" * len(word[0]) if _is_number(word[0]) else word[0], line)


def _from_lists(line: str, lists: WordLists) -> Iterator[Entity]:
    for kind, words in (("ORG", lists.organizations), ("LOC", lists.locations)):
        for word in words:
            for match in re.finditer(rf"\b{re.escape(word)}[а-яё]*\b", line, re.IGNORECASE):
                yield Entity(kind, *match.span())


def _from_model(line: str) -> Iterator[Entity]:
    """Dictionary names, words capitalised inside a sentence, and what the model finds."""
    corrected = line
    for match in WORD.finditer(line):
        word = match[0]
        # "Ли" is a surname and "ли" is a particle.
        kind = _name_kind(word) if len(word) > 2 or (len(word) == 2 and word.istitle()) else None
        first = not re.search(r"[^\s\"«(—-]", re.split(r"[.!?…]", line[: match.start()])[-1])
        proper = len(word) > 1 and word[0].isupper() and not first and not _is_pronoun(word)
        if kind or proper:
            yield Entity(kind or "PER", *match.span())
        case = word.title() if kind else word if proper else word.lower()
        corrected = corrected[: match.start()] + case + corrected[match.end() :]
    segmenter, tagger = _model()
    doc = Doc(corrected)
    doc.segment(segmenter)
    doc.tag_ner(tagger)
    for span in doc.spans:
        for match in WORD.finditer(line, span.start, span.stop):
            if match[0][0].isupper() or not _is_ordinary(match[0], span.type):
                yield Entity(span.type, *match.span())


def _same_people(text: str, found: list[Entity]) -> Iterator[Entity]:
    """Other forms of a name that was found once: "Лёшке" after "Лёшка"."""
    names = {
        _base_form(word[0])
        for entity in found
        if entity.kind == "PER"
        for word in WORD.finditer(text[entity.start : entity.end])
        if len(word[0]) > 2
    }
    for match in WORD.finditer(text):
        if _base_form(match[0]) in names:
            yield Entity("PER", *match.span())


def _merge(text: str, entities: Iterable[Entity]) -> list[Entity]:
    """Join overlapping entities, so that no part of any of them stays in the text.

    Neighbours of one kind are one entity: a name and a surname, "нижний" and "новгород".
    """
    merged: list[Entity] = []
    for entity in sorted(entities, key=lambda entity: (entity.start, -entity.end)):
        if merged:
            last = merged[-1]
            joined = last.kind == entity.kind and text[last.end : entity.start] == " "
            if entity.start < last.end or joined:
                kind = min(last.kind, entity.kind, key=KINDS.index)
                merged[-1] = Entity(kind, last.start, max(last.end, entity.end))
                continue
        merged.append(entity)
    return merged


@cache
def _morph() -> pymorphy3.MorphAnalyzer:
    return pymorphy3.MorphAnalyzer()


@cache
def _model() -> tuple[Segmenter, NewsNERTagger]:
    return Segmenter(), NewsNERTagger(NewsEmbedding())


@cache
def _name_kind(word: str) -> str | None:
    scores: dict[str, float] = {}
    for parse in _morph().parse(word):
        for tag, kind in NAME_TAGS.items():
            if tag in parse.tag:
                scores[kind] = scores.get(kind, 0) + parse.score
                break
    if sum(scores.values()) < MIN_NAME_SCORE:
        return None
    return max(scores, key=scores.__getitem__)


@cache
def _base_form(word: str) -> str:
    return _morph().parse(word)[0].normal_form.replace("ё", "е")


@cache
def _is_pronoun(word: str) -> bool:
    return "NPRO" in _morph().parse(word)[0].tag


@cache
def _is_ordinary(word: str, kind: str) -> bool:
    """ "машкой живём": the model sometimes takes the next word for a part of the name.

    Titles of places and organizations do contain ordinary words, but not verbs.
    """
    if kind == "PER":
        return _name_kind(word) is None and _morph().word_is_known(word)
    return "VERB" in _morph().parse(word)[0].tag


@cache
def _is_number(word: str) -> bool:
    # "Одна" is usually "alone".
    if word.lower() in ("один", "ноль"):
        return True
    tag = _morph().parse(word)[0].tag
    return "NUMR" in tag or "Anum" in tag


@cache
def _is_title(word: str) -> bool:
    """A thing in the nominative after a kind of business is its title: "в клинику Скандинавия"."""
    tag = _morph().parse(word)[0].tag
    return "NOUN" in tag and "nomn" in tag and "inan" in tag


@cache
def _word_lists() -> WordLists:
    folder = Path(__file__).resolve().parent / "Configuration"

    def read(name: str) -> list[str]:
        return [word.lower() for word in json.loads((folder / name).read_text(encoding="utf-8"))]

    return WordLists(
        tuple(read("organizations.json")),
        tuple(read("locations.json")),
        frozenset(read("stopwords.json")),
    )


def main() -> int:
    try:
        text = Path(sys.argv[1]).read_text(encoding="utf-8-sig")
        output = mark(text)
    except Exception as error:
        # Only the type: the message of an exception can quote the text.
        print(f"natasha_redact failed: {type(error).__name__}", file=sys.stderr)
        return 1
    sys.stdout.reconfigure(encoding="utf-8", newline="")
    sys.stdout.write(output)
    return 0


if __name__ == "__main__":
    sys.exit(main())
