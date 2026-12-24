"""The speech model is too large for CI, so only the handling of its output is tested here."""

import sys
from unittest.mock import MagicMock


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


def test_a_long_recording_is_read_in_overlapping_parts(monkeypatch):
    for name in ("torch", "transformers", "transformers.utils"):
        monkeypatch.setitem(sys.modules, name, MagicMock())
    from gigaam_transcribe import SAMPLE_RATE, transcribe

    processor = MagicMock(return_value={})
    processor.batch_decode.return_value.word_offsets = [[word("да", 1.2, 2)]]

    words = transcribe(processor, MagicMock(), [0.0] * (SAMPLE_RATE * 40))

    assert [len(call.args[0]) / SAMPLE_RATE for call in processor.call_args_list] == [30, 12]
    assert [item["start"] for item in words] == [1.2, 29.2]
