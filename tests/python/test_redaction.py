"""Runs the redactor the way the application does: a file path in, tagged text on stdout."""

import os
import subprocess
import sys
from pathlib import Path

import pytest

ROOT = Path(__file__).resolve().parents[2]


def redact(tmp_path, text, script=ROOT / "natasha_redact.py"):
    source = tmp_path / "input.txt"
    source.write_text(text, encoding="utf-8")
    environment = {
        **os.environ,
        "PYTHONUTF8": "1",
        "NATASHA_CONFIG_DIR": str(ROOT / "Configuration"),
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


def test_failure_never_prints_the_input(tmp_path):
    broken = tmp_path / "broken.py"
    source = (ROOT / "natasha_redact.py").read_text(encoding="utf-8")
    marker = "    def anonymize_text(self, text: str) -> tuple[str, dict[str, str]]:\n"
    assert marker in source
    broken.write_text(source.replace(marker, marker + "        raise RuntimeError(text)\n"), "utf-8")

    result = redact(tmp_path, "Меня зовут Иван Петров.", script=broken)

    assert result.returncode != 0
    assert result.stdout == ""
    assert "Петров" not in result.stderr
