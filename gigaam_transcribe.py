"""Speech recognition: takes the path of a WAV file, prints its words with their times as JSON."""

import json
import os
import sys
import wave
from pathlib import Path

import numpy as np

# Hugging Face reads this variable when it is imported. A build may include the model;
# otherwise the usual cache of the user is used, which survives updates of the application.
BUNDLED_MODEL = Path(__file__).resolve().parent / "hf_cache"
if BUNDLED_MODEL.is_dir():
    os.environ["HF_HOME"] = str(BUNDLED_MODEL)

import torch  # noqa: E402
from transformers import AutoModel, AutoProcessor  # noqa: E402
from transformers.utils import logging  # noqa: E402

MODEL_ID = "waveletdeboshir/gigaam-ctc-with-lm"
# The model comes with its own code, which runs on this computer. Only the reviewed version may run.
MODEL_REVISION = "07d97cf8a4f178b68679cafae0600c8487877301"
MODEL_STRIDE_MS = 40
SAMPLE_RATE = 16000
CHUNK_SEC = 30
DECODE_BEAM_WIDTH = 16
FAST_THRESHOLD_SEC = 15 * 60
FAST_CHUNK_SEC = 20
OVERLAP_SEC = 2  # longer than a word, so that every word is whole in one of the chunks

JITTER_SEC = 0.2


def load_model():
    logging.set_verbosity_error()
    source = {"trust_remote_code": True, "revision": MODEL_REVISION}
    processor = AutoProcessor.from_pretrained(MODEL_ID, **source)
    model = AutoModel.from_pretrained(MODEL_ID, torch_dtype=torch.float32, **source)
    return processor, model.eval()


def read_audio(path: str) -> torch.Tensor:
    """Read a recording. The application converts every file to this format first."""
    with wave.open(path, "rb") as file:
        if (file.getframerate(), file.getnchannels(), file.getsampwidth()) != (SAMPLE_RATE, 1, 2):
            raise ValueError("Expected 16-bit mono audio at 16 kHz")
        samples = np.frombuffer(file.readframes(file.getnframes()), dtype=np.int16)
    return torch.from_numpy(samples.astype(np.float32) / 32768)


def add_words(words: list[dict], offsets: list[dict], chunk_start: float, kept_from: float) -> None:
    """Append a chunk's words, from the middle of its overlap with the previous chunk.

    The previous chunk may have cut a word at its end, and this one at its beginning. Neither
    happens in the middle of the overlap, so there the first chunk hands over to the second.
    The two chunks may disagree about the time of a word by a few steps of the model. So a word that
    starts slightly too early is taken as well, unless it is the last one again: it covers that word or
    is spelled like it and starts at almost the same time. Of two such words the closer one is the last
    one again, what follows it is new: in "да, да" the second is kept.
    """
    handed_over = next(
        (i for i, word in enumerate(words) if word["start"] >= kept_from), len(words)
    )
    replaced = words[handed_over:]
    del words[handed_over:]
    last = words[-1] if words else None
    new, distance = [], JITTER_SEC
    for item in offsets:
        start = chunk_start + item["start_offset"] * MODEL_STRIDE_MS / 1000
        end = chunk_start + item["end_offset"] * MODEL_STRIDE_MS / 1000
        gap = round(abs(start - last["start"]), 2) if last else None
        if (
            last
            and item["word"] == last["word"]
            and all(word["word"] == last["word"] for word in new)
            and gap <= distance
        ):
            new, distance = [], gap
            continue
        if start < kept_from - JITTER_SEC or (last and (start + end) / 2 < last["end"]):
            continue
        new.append({"word": item["word"], "start": round(start, 2), "end": round(end, 2)})
    words.extend(new or replaced)  # without a new word there is nothing to hand over to


def transcribe(processor, model, audio: torch.Tensor) -> list[dict]:
    # Long recordings use a greedy search. Word times are kept in both modes: the dialogue of
    # two tracks is put in order by them.
    if len(audio) / SAMPLE_RATE >= FAST_THRESHOLD_SEC:
        chunk_samples = FAST_CHUNK_SEC * SAMPLE_RATE
        search = {"beam_width": 1, "alpha": 0.0, "beta": 0.0}
    else:
        chunk_samples = CHUNK_SEC * SAMPLE_RATE
        search = {"beam_width": DECODE_BEAM_WIDTH, "alpha": 0.5, "beta": 0.5}
    step = chunk_samples - OVERLAP_SEC * SAMPLE_RATE

    words: list[dict] = []
    with torch.no_grad():
        for start in range(0, len(audio), step):
            if start and len(audio) - start <= OVERLAP_SEC * SAMPLE_RATE:
                break  # the previous chunk already had everything up to the end
            chunk = audio[start : start + chunk_samples]
            inputs = processor(chunk, sampling_rate=SAMPLE_RATE, return_tensors="pt")
            logits = model(**inputs).logits
            outputs = processor.batch_decode(
                logits=logits.numpy(), output_word_offsets=True, **search
            )
            second = start / SAMPLE_RATE
            kept_from = second + OVERLAP_SEC / 2 if start else 0
            add_words(words, outputs.word_offsets[0], second, kept_from)
    return words


if __name__ == "__main__":
    recording = read_audio(sys.argv[1])
    print(json.dumps(transcribe(*load_model(), recording), ensure_ascii=False))
