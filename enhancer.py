"""Fixes recognition mistakes in an anonymized dialogue.

Takes a file with one line per phrase and prints the corrected lines. If the model changes the
number of lines, a speaker or an alias, nothing is printed and the caller keeps the original.
Errors never contain the dialogue, because the application writes them to its log.
"""

import json
import os
import re
import sys
from pathlib import Path

from google import genai
from google.genai import errors, types

MODEL = "gemini-2.5-flash-lite"
ALIAS = re.compile(r"\[[A-Z]+_\d+\]")
# With the next two words: "не хочу жить, хочу умереть" must not become "хочу жить, не хочу умереть".
NEGATION = re.compile(r"\b(?=((?:не|ни|нет)\b(?:\W+\w+){0,2}))", re.IGNORECASE)
PREFIX = re.compile(r"^(?:\[\d+\]\s*)?\w+:")
INSTRUCTION = """Ты редактируешь расшифровку терапевтической сессии. На входе JSON-список реплик.
Верни список той же длины и в том же порядке. В каждой реплике исправь ошибки распознавания,
опечатки, пунктуацию и заглавные буквы. Не меняй смысл, не сокращай и ничего не добавляй.
Начало реплики (номер и роль) и псевдонимы вида [PERSON_1] сохраняй символ в символ."""


class EnhancementError(Exception):
    pass


def check(before: list[str], after: list[str]) -> None:
    if len(before) != len(after):
        raise EnhancementError(f"{len(before)} lines became {len(after)}")
    for number, (old, new) in enumerate(zip(before, after, strict=True)):
        if PREFIX.findall(old) != PREFIX.findall(new):
            raise EnhancementError(f"the speaker changed in line {number}")
        if ALIAS.findall(old) != ALIAS.findall(new):
            raise EnhancementError(f"the aliases changed in line {number}")


def negations(line: str) -> list[list[str]]:
    return [re.findall(r"\w+", match[1].lower()) for match in NEGATION.finditer(line)]


def enhance(client: genai.Client, lines: list[str]) -> list[str]:
    response = client.models.generate_content(
        model=MODEL,
        contents=json.dumps(lines, ensure_ascii=False),
        config=types.GenerateContentConfig(
            system_instruction=INSTRUCTION,
            temperature=0.1,
            response_mime_type="application/json",
            response_schema=list[str],
        ),
    )
    if response.parsed is None:
        raise EnhancementError("the answer is incomplete")
    enhanced = [" ".join(line.split()) for line in response.parsed]
    check(lines, enhanced)
    # "Не хочу" and "хочу" are both good Russian, so a model may lose the word that matters most.
    return [
        new if negations(old) == negations(new) else old
        for old, new in zip(lines, enhanced, strict=True)
    ]


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    text = Path(sys.argv[1]).read_text(encoding="utf-8-sig")
    lines = [line.strip() for line in text.splitlines() if line.strip()]
    try:
        client = genai.Client(api_key=os.environ["GEMINI_API_KEY"])
        print("\n".join(enhance(client, lines)))
    except EnhancementError as error:
        sys.exit(f"Not enhanced: {error}")
    except errors.APIError as error:
        sys.exit(f"Not enhanced: Gemini answered {error.code}")
    except Exception as error:
        sys.exit(f"Not enhanced: {type(error).__name__}")


if __name__ == "__main__":
    main()
