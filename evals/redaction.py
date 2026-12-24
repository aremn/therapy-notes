"""How much personal data does the redaction leave in a transcript?

The dialogues are invented and were written by a language model, which also marked the personal
data as {{TYPE|text}}. An empty line separates the sessions. Rules may be tuned on
redaction-dev.txt only.

    python evals/redaction.py evals/redaction-test.txt
"""

import re
import sys
from collections import Counter
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))

from natasha_redact import find_entities  # noqa: E402

MARK = re.compile(r"\{\{(\w+)\|([^{}|]+)\}\}")


def parse(marked: str) -> tuple[str, list[tuple[str, int, int]]]:
    text, spans, position = "", [], 0
    for mark in MARK.finditer(marked):
        text += marked[position : mark.start()]
        spans.append((mark[1], len(text), len(text) + len(mark[2])))
        text += mark[2]
        position = mark.end()
    return text + marked[position:], spans


def main() -> None:
    total, leaked, extra = Counter(), Counter(), 0
    for session in Path(sys.argv[1]).read_text(encoding="utf-8").split("\n\n"):
        text, expected = parse(session)
        found = find_entities(text)
        hidden = {i for entity in found for i in range(entity.start, entity.end)}
        for kind, start, end in expected:
            total[kind] += 1
            # One visible letter or digit is a leak.
            if any(text[i].isalnum() and i not in hidden for i in range(start, end)):
                leaked[kind] += 1
                print(f"leaked  {kind:8} {text[start:end]!r}")
        for entity in found:
            if not any(entity.start < end and start < entity.end for _, start, end in expected):
                extra += 1
                print(f"extra   {entity.kind:8} {text[entity.start : entity.end]!r}")

    print()
    for kind in sorted(total):
        print(f"{kind:8} hidden {total[kind] - leaked[kind]} of {total[kind]}")
    hidden_count = total.total() - leaked.total()
    print(f"{'all':8} hidden {hidden_count} of {total.total()}, {hidden_count / total.total():.1%}")
    print(f"hidden without need: {extra}")


if __name__ == "__main__":
    main()
