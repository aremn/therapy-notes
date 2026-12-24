"""The speech model is too large for CI, so only the handling of its output is tested here."""

import sys
from unittest.mock import MagicMock


def test_words_keep_their_time_and_overlaps_are_dropped(monkeypatch):
    for name in ("torch", "transformers"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    stderr = sys.stderr
    from gigaam_server import add_words

    monkeypatch.setattr(sys, "stderr", stderr)
    words = []
    add_words(words, [{"word": "да", "start_offset": 490, "end_offset": 498}], 0.0)
    repeated = {"word": "да", "start_offset": 0, "end_offset": 3}
    add_words(words, [repeated, {"word": "нет", "start_offset": 100, "end_offset": 110}], 19.8)

    assert words == [
        {"word": "да", "start": 19.6, "end": 19.92},
        {"word": "нет", "start": 23.8, "end": 24.2},
    ]
