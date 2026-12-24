import json
import os
import sys
import traceback
import warnings
import wave

import numpy as np
import torch
from transformers import AutoModel, AutoProcessor

script_dir = os.path.dirname(os.path.abspath(__file__))
hf_cache_dir = os.path.join(script_dir, "hf_cache")
os.environ["HF_HOME"] = hf_cache_dir
os.environ["TRANSFORMERS_CACHE"] = hf_cache_dir

try:
    if hasattr(sys.stdin, "reconfigure"):
        sys.stdin.reconfigure(encoding="utf-8")
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
    if hasattr(sys.stderr, "reconfigure"):
        sys.stderr.reconfigure(encoding="utf-8")
except Exception:
    pass

try:
    warnings.filterwarnings(
        "ignore", message=r"Parallel batch decoding is not currently supported.*"
    )
except Exception:
    pass


class _FilteredStderr:
    _SUPPRESS_SUBSTRINGS = [
        "Parallel batch decoding is not currently supported in this platform. Falling back to sequential decoding.",
    ]

    def __init__(self, real):
        self._real = real

    def write(self, s):
        try:
            for sub in self._SUPPRESS_SUBSTRINGS:
                if sub in s:
                    return 0
            return self._real.write(s)
        except Exception:
            return 0

    def flush(self):
        try:
            return self._real.flush()
        except Exception:
            pass

    def isatty(self):
        try:
            return getattr(self._real, "isatty", lambda: False)()
        except Exception:
            return False

    def fileno(self):
        try:
            return getattr(self._real, "fileno", lambda: -1)()
        except Exception:
            return -1


try:
    sys.stderr = _FilteredStderr(sys.stderr)
except Exception:
    pass

MODEL_ID = "waveletdeboshir/gigaam-ctc-with-lm"
MODEL_STRIDE_MS = 40
SAMPLE_RATE = 16000
CHUNK_SEC = 30.0
CHUNK_OVERLAP_SEC = 0.5
DECODE_BEAM_WIDTH = 16
FAST_THRESHOLD_SEC = 15 * 60
FAST_CHUNK_SEC = 20.0
FAST_OVERLAP_SEC = 0.2


def log_err(msg: str):
    try:
        sys.stderr.write(msg + "\n")
        sys.stderr.flush()
    except Exception:
        pass


def load_model():
    os.environ.setdefault("CUDA_VISIBLE_DEVICES", "")
    log_err("Loading model...")
    processor = AutoProcessor.from_pretrained(MODEL_ID, trust_remote_code=True)
    model = AutoModel.from_pretrained(MODEL_ID, trust_remote_code=True, torch_dtype=torch.float32)
    model.eval()
    log_err("Model loaded")
    return torch.device("cpu"), processor, model


def read_audio(path: str) -> torch.Tensor:
    """Read a recording. The application converts every file to this format first."""
    with wave.open(path, "rb") as file:
        if (file.getframerate(), file.getnchannels(), file.getsampwidth()) != (SAMPLE_RATE, 1, 2):
            raise ValueError("Expected 16-bit mono audio at 16 kHz")
        samples = np.frombuffer(file.readframes(file.getnframes()), dtype=np.int16)
    return torch.from_numpy(samples.astype(np.float32) / 32768)


def add_words(words: list[dict], offsets: list[dict], chunk_start: float) -> None:
    """Append a chunk's words. Chunks overlap, so words that are already there are skipped."""
    for item in offsets:
        start = chunk_start + item["start_offset"] * MODEL_STRIDE_MS / 1000.0
        end = chunk_start + item["end_offset"] * MODEL_STRIDE_MS / 1000.0
        if words and start < words[-1]["end"] - 0.05:
            continue
        words.append({"word": item["word"], "start": round(start, 2), "end": round(end, 2)})


def transcribe_one(device, processor, model, audio_path: str, rid: str = None, progress_cb=None):
    wav_mono = read_audio(audio_path)
    sr = SAMPLE_RATE
    total_samples = len(wav_mono)

    # Long recordings use a greedy search. Word times are kept in both modes: the dialogue of
    # two tracks is put in order by them.
    fast_mode = total_samples / sr >= FAST_THRESHOLD_SEC
    if fast_mode:
        chunk_samples, overlap_samples = int(FAST_CHUNK_SEC * sr), int(FAST_OVERLAP_SEC * sr)
        search = {"beam_width": 1, "alpha": 0.0, "beta": 0.0}
    else:
        chunk_samples, overlap_samples = int(CHUNK_SEC * sr), int(CHUNK_OVERLAP_SEC * sr)
        search = {"beam_width": DECODE_BEAM_WIDTH, "alpha": 0.5, "beta": 0.5}

    words: list[dict] = []
    starts = range(0, total_samples, chunk_samples - overlap_samples)
    with torch.no_grad():
        for index, start in enumerate(starts):
            chunk = wav_mono[start : start + chunk_samples]
            inputs = processor(chunk, sampling_rate=sr, return_tensors="pt")
            logits = model(**{name: value.to(device) for name, value in inputs.items()}).logits
            outputs = processor.batch_decode(
                logits=logits.cpu().numpy(), output_word_offsets=True, **search
            )
            add_words(words, outputs.word_offsets[0], start / sr)
            if progress_cb is not None:
                progress_cb(
                    {
                        "id": rid,
                        "event": "progress",
                        "chunk_index": index,
                        "total_chunks": len(starts),
                        "start_sec": round(start / sr, 2),
                        "end_sec": round((start + len(chunk)) / sr, 2),
                        "text": outputs.text[0].strip(),
                        "fast_mode": fast_mode,
                    }
                )

    return {
        "success": True,
        "transcription": " ".join(word["word"] for word in words),
        "word_timestamps": words,
    }


def main():
    single_mode = len(sys.argv) >= 3 and sys.argv[1] == "--single"
    if single_mode:
        audio_path = sys.argv[2]
        try:
            device, processor, model = load_model()
            result = transcribe_one(device, processor, model, audio_path)
            print(json.dumps(result, ensure_ascii=False))
            sys.stdout.flush()
            return
        except Exception as e:
            log_err(f"FATAL: transcription failed: {e}")
            log_err(traceback.format_exc())
            print(
                json.dumps(
                    {"success": False, "error": f"transcription_failed: {e}"},
                    ensure_ascii=False,
                )
            )
            sys.stdout.flush()
            sys.exit(1)

    try:
        device, processor, model = load_model()
    except Exception as e:
        log_err(f"FATAL: failed to load model: {e}")
        log_err(traceback.format_exc())
        print(
            json.dumps(
                {"id": None, "success": False, "error": f"load_failed: {e}"},
                ensure_ascii=False,
            )
        )
        sys.stdout.flush()
        return

    try:
        print(json.dumps({"id": "_ready_", "success": True, "event": "ready"}, ensure_ascii=False))
        sys.stdout.flush()
    except Exception:
        pass

    while True:
        line = sys.stdin.readline()
        if not line:
            break
        line = line.strip()
        if not line:
            continue
        try:
            req = json.loads(line)
            rid = req.get("id")
            cmd = req.get("cmd")
            if cmd == "transcribe":
                path = req.get("path")
                if not path or not os.path.exists(path):
                    resp = {"id": rid, "success": False, "error": "file_not_found"}
                else:
                    try:

                        def _progress(evt):
                            try:
                                print(json.dumps(evt, ensure_ascii=False))
                                sys.stdout.flush()
                            except Exception:
                                pass

                        result = transcribe_one(
                            device,
                            processor,
                            model,
                            path,
                            rid=rid,
                            progress_cb=_progress,
                        )
                        resp = {"id": rid, "success": True, "result": result}
                    except Exception as e:
                        log_err(f"transcribe error: {e}")
                        log_err(traceback.format_exc())
                        resp = {"id": rid, "success": False, "error": str(e)}
            elif cmd == "ping":
                resp = {"id": rid, "success": True, "result": "pong"}
            else:
                resp = {"id": rid, "success": False, "error": "unknown_cmd"}
        except Exception as e:
            resp = {"id": None, "success": False, "error": f"bad_request: {e}"}
        print(json.dumps(resp, ensure_ascii=False))
        sys.stdout.flush()


if __name__ == "__main__":
    main()
