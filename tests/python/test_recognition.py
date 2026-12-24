"""The speech model is too large for CI, so only the handling of its output is tested here."""

import sys
from unittest.mock import MagicMock

import pytest


def word(text, start, end):
    """Times are in seconds, the model counts them in steps of 40 ms."""
    return {"word": text, "start_offset": round(start * 25), "end_offset": round(end * 25)}


def test_a_word_cut_between_two_chunks_is_kept_once_and_whole(monkeypatch):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import add_words

    words = []
    add_words(words, [word("хотели", 28, 28.6), word("отка", 29.6, 30)], 0, 0)
    add_words(words, [word("тели", 0, 0.6), word("отказать", 1.6, 2.4)], 28, 29)

    assert words == [
        {"word": "хотели", "start": 28, "end": 28.6},
        {"word": "отказать", "start": 29.6, "end": 30.4},
    ]


@pytest.mark.parametrize(
    ("first", "second"),
    [
        ([word("да", 28, 28.4), word("нет", 29, 29.4)], [word("нет", 0.96, 1.36)]),
        ([word("да", 28, 28.4), word("нет", 28.96, 29.36)], [word("нет", 1, 1.4)]),
        ([word("да", 28.4, 29.2), word("нет", 29.2, 29.6)], [word("нет", 1.12, 1.52)]),
        ([word("да", 28, 28.4), word("нет", 28.92, 29.12)], [word("нет", 1.04, 1.24)]),
        ([word("да", 28, 28.4), word("нет", 28.84, 28.92)], [word("нет", 0.88, 0.96)]),
    ],
)
def test_a_word_on_the_border_is_neither_lost_nor_doubled(monkeypatch, first, second):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import add_words

    words = []
    add_words(words, first, 0, 0)
    add_words(words, second, 28, 29)

    assert [item["word"] for item in words] == ["да", "нет"]


@pytest.mark.parametrize(
    ("first", "second", "expected"),
    [
        (
            [word("да", 28.84, 28.92)],
            [word("и", 0.92, 0.96), word("да", 1, 1.12)],
            ["да", "и", "да"],
        ),
        (
            [word("да", 28.84, 28.92), word("да", 29, 29.08)],
            [word("да", 0.84, 0.92), word("да", 1, 1.08)],
            ["да", "да"],
        ),
        (
            [word("да", 28.68, 28.76), word("да", 28.84, 28.92)],
            [word("да", 0.68, 0.76), word("да", 0.92, 1)],
            ["да", "да"],
        ),
    ],
)
def test_a_word_said_twice_where_two_parts_meet_is_kept_twice(monkeypatch, first, second, expected):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import add_words

    words = []
    add_words(words, first, 0, 0)
    add_words(words, second, 28, 29)

    assert [item["word"] for item in words] == expected


@pytest.mark.parametrize(
    ("seconds", "parts"), [(1, [1]), (28.5, [28.5]), (30, [30]), (31, [30, 3]), (40, [30, 12])]
)
def test_a_long_recording_is_read_in_overlapping_parts(monkeypatch, seconds, parts):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import SAMPLE_RATE, transcribe

    processor = MagicMock(return_value={})
    processor.batch_decode.return_value.word_offsets = [[word("да", 1.2, 2)]]

    words = transcribe(processor, MagicMock(), [0.0] * int(SAMPLE_RATE * seconds))

    assert [len(call.args[0]) / SAMPLE_RATE for call in processor.call_args_list] == parts
    assert [item["start"] for item in words] == [1.2, 29.2][: len(parts)]


@pytest.mark.parametrize("next_part", [[], [word("я", 0.4, 0.6)]])
def test_a_part_with_nothing_new_does_not_take_words_from_the_previous_one(monkeypatch, next_part):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import add_words

    words = []
    add_words(words, [word("я", 28.4, 28.6), word("против", 29.2, 29.6)], 0, 0)
    add_words(words, next_part, 28, 29)
    assert [item["word"] for item in words] == ["я", "против"]


def test_a_word_shifted_by_exactly_the_allowed_time_is_one_word(monkeypatch):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import add_words

    words = []
    add_words(words, [word("нет", 28.8, 28.96)], 28, 0)
    add_words(words, [word("нет", 1, 1.16)], 56, 57)
    assert [item["word"] for item in words] == ["нет"]
