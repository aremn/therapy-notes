"""Runs the redactor the way the application does: a file path in, tagged text on stdout."""

import os
import subprocess
import sys
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT))

from natasha_redact import Entity, _merge, find_entities, mark  # noqa: E402


def redact(tmp_path, text, script=ROOT / "natasha_redact.py"):
    source = tmp_path / "input.txt"
    source.write_text(text, encoding="utf-8")
    environment = {
        **os.environ,
        "PYTHONUTF8": "1",
    }
    return subprocess.run(
        [sys.executable, str(script), str(source)],
        capture_output=True,
        encoding="utf-8",
        env=environment,
    )


@pytest.mark.parametrize(
    ("text", "tag"),
    [
        ("Меня зовут Иван Петров.", "[PER: Иван Петров]"),
        ("Почта ivan@example.com.", "[EMAIL: ivan@example.com]"),
        ("Телефон +7 912 345-67-89.", "[PHONE: +7 912 345-67-89]"),
        ("Это было 12 марта 1990 в школе.", "[DATE: 12 марта 1990]"),
    ],
)
def test_personal_data_is_tagged(tmp_path, text, tag):
    result = redact(tmp_path, text)
    assert result.returncode == 0, result.stderr
    assert tag in result.stdout
    assert tag.split(": ")[1][:-1] not in result.stderr


def test_failure_never_prints_the_input(tmp_path):
    broken = tmp_path / "broken.py"
    source = (ROOT / "natasha_redact.py").read_text(encoding="utf-8")
    marker = "def mark(text: str) -> str:\n"
    assert marker in source
    broken.write_text(source.replace(marker, marker + "    raise RuntimeError(text)\n"), "utf-8")

    result = redact(tmp_path, "Меня зовут Иван Петров.", script=broken)

    assert result.returncode != 0
    assert result.stdout == ""
    assert "Петров" not in result.stderr


def test_missing_word_lists_stop_the_redaction(tmp_path):
    script = tmp_path / "natasha_redact.py"
    script.write_text((ROOT / "natasha_redact.py").read_text(encoding="utf-8"), "utf-8")
    result = redact(tmp_path, "Меня зовут Иван Петров.", script=script)
    assert result.returncode != 0
    assert result.stdout == ""


def test_address_does_not_swallow_the_lines_of_other_speakers(tmp_path):
    lines = [
        "там красивая улица была",
        "я долго гулял один",
        "потом позвонил маме",
        "мне было 10 лет",
        "живу на улица Ленина дом 5",
    ]
    result = redact(tmp_path, "\n".join(lines)).stdout.split("\n")
    assert result[:4] == lines[:4]
    assert result[4].endswith("[ADDRESS: улица Ленина дом 5]")


def entities(text):
    return [(entity.kind, text[entity.start : entity.end]) for entity in find_entities(text)]


@pytest.mark.parametrize(
    ("text", "expected"),
    [
        ("вчера звонил игорь из самары", [("PER", "игорь"), ("LOC", "самары")]),
        ("мы с машкой живём на улице ленина 5", [("PER", "машкой"), ("ADDRESS", "улице ленина 5")]),
        ("15 октября он ушёл", [("DATE", "15 октября")]),
        ("сын учится в школе номер 12", [("ORG", "школе номер 12")]),
        ("Расскажите подробнее, теряете ли вы веру и надежду", []),
        ("Понимаю. Я тоже люблю розы", []),
    ],
)
def test_recognised_speech(text, expected):
    assert entities(text) == expected


def test_other_forms_of_a_name_and_a_surname():
    found = entities("пришёл Иван Гарбузенко\nгарбузенко молчал, потом ивану стало легче")
    assert found == [("PER", "Иван Гарбузенко"), ("PER", "гарбузенко"), ("PER", "ивану")]


def test_overlapping_entities_leave_nothing_behind():
    text = "Анна-Мария из Санкт-Петербурга"
    merged = _merge(text, [Entity("LOC", 14, 30), Entity("ORG", 20, 25), Entity("PER", 0, 10)])
    assert merged == [Entity("PER", 0, 10), Entity("ORG", 14, 30)]


def test_a_tag_never_crosses_a_line():
    assert all("\n" not in text for _, text in entities("уехал в Санкт-Петербург\nПетров остался"))


def test_marks_keep_the_rest_of_the_text():
    text = "Лёша\r\nпозвонил  Оле.\n"
    assert mark(text) == "[PER: Лёша]\r\nпозвонил  [PER: Оле].\n"


def test_a_bracket_inside_a_web_address_does_not_end_the_mark():
    text = "Форма https://example.org/form?patient[id]=847261 готова"
    assert mark(text) == r"Форма [URL: https://example.org/form?patient[id\]=847261] готова"


def test_aliases_in_a_question_stay_whole():
    text = "Почему [PERSON_1] ушёл из [ORG_2]?"
    assert mark(text) == text
