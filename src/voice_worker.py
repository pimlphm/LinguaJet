"""Private, CPU-only voice synthesis for a user's authorized reference WAV."""

import base64
import hashlib
import io
import json
import os
from pathlib import Path
import sys
import wave

ROOT = Path(__file__).resolve().parent
MODEL = ROOT / "model"
LANGUAGES = {"zh": "Chinese", "en": "English", "fr": "French", "es": "Spanish", "auto": "Auto"}
MAX_AUDIO = 20 * 1024 * 1024
MAX_LINE = 29 * 1024 * 1024


class Failure(Exception):
    pass


def offline():
    # A model directory is the only source of weights. Block even accidental
    # downloads by libraries which don't honor local_files_only.
    os.environ.update(HF_HUB_OFFLINE="1", TRANSFORMERS_OFFLINE="1",
                      HF_HUB_DISABLE_TELEMETRY="1", DO_NOT_TRACK="1",
                      HF_HOME=str(ROOT / "cache"), TOKENIZERS_PARALLELISM="false",
                      CUDA_VISIBLE_DEVICES="", OMP_NUM_THREADS="2", MKL_NUM_THREADS="2",
                      OPENBLAS_NUM_THREADS="1", NUMBA_NUM_THREADS="2",
                      NUMBA_CACHE_DIR=str(ROOT / "cache" / "numba"))

    def audit(event, args):
        if event in {"socket.connect", "socket.getaddrinfo", "socket.sendto", "socket.bind"}:
            raise PermissionError("Offline synthesis")

    sys.addaudithook(audit)


def validate(request):
    if not isinstance(request, dict):
        raise Failure("protocol")
    text = request.get("text")
    if not isinstance(text, str) or not text.strip() or len(text) > 480:
        raise Failure("text")
    transcript = request.get("transcript") or ""
    if not isinstance(transcript, str) or len(transcript) > 1200:
        raise Failure("transcript")
    language = request.get("language")
    if not isinstance(language, str) or language not in LANGUAGES:
        raise Failure("language")
    rate = request.get("rate", 0)
    if type(rate) is not int or not -10 <= rate <= 10:
        raise Failure("protocol")
    try:
        encoded = request["audio"]
        if not isinstance(encoded, str) or len(encoded) > (MAX_AUDIO + 2) // 3 * 4:
            raise ValueError
        audio = base64.b64decode(encoded, validate=True)
        if len(audio) > MAX_AUDIO:
            raise ValueError
        # Never give a model a path or URL, including one supplied as text.
        with wave.open(io.BytesIO(audio), "rb") as wav:
            count, sr = wav.getnframes(), wav.getframerate()
            if (wav.getnchannels() not in (1, 2) or not 8000 <= sr <= 192000
                    or not sr <= count <= 30 * sr or wav.getsampwidth() not in (1, 2, 3, 4)
                    or len(wav.readframes(count)) != count * wav.getsampwidth() * wav.getnchannels()):
                raise ValueError
    except Exception:
        raise Failure("audio") from None
    return audio, transcript.strip(), text.strip(), LANGUAGES[language], rate


def pcm_wav(pcm, sample_rate):
    if not pcm or len(pcm) % 2 or not 8000 <= sample_rate <= 192000:
        raise Failure("synth")
    stream = io.BytesIO()
    with wave.open(stream, "wb") as wav:
        wav.setnchannels(1)
        wav.setsampwidth(2)
        wav.setframerate(sample_rate)
        wav.writeframes(pcm)
    return base64.b64encode(stream.getvalue()).decode("ascii")


class Synthesizer:
    def __init__(self):
        self.model = None
        self.prompt = None
        self.key = None

    def load(self):
        if self.model is not None:
            return
        if not all((MODEL / name).is_file() for name in
                   ("config.json", "model.safetensors", "speech_tokenizer/model.safetensors")):
            raise Failure("model")
        try:
            import torch
            from qwen_tts import Qwen3TTSModel
            torch.set_num_threads(2)
            torch.set_num_interop_threads(1)
        except Exception:
            raise Failure("dependency") from None
        try:
            self.model = Qwen3TTSModel.from_pretrained(
                str(MODEL), device_map="cpu", dtype=torch.float32,
                attn_implementation="sdpa", local_files_only=True, use_safetensors=True,
            )
        except Exception:
            raise Failure("model") from None

    def speak(self, audio, transcript, text, language, rate):
        self.load()
        import numpy as np
        import soundfile as sf
        import torch
        key = hashlib.sha256(audio).digest(), hashlib.sha256(transcript.encode()).digest()
        with torch.inference_mode():
            if key != self.key:
                ref, sr = sf.read(io.BytesIO(audio), dtype="float32", always_2d=True)
                mono = ref.mean(axis=1)
                if not np.isfinite(mono).all() or np.abs(mono).max() < .001:
                    raise Failure("audio")
                self.prompt = self.model.create_voice_clone_prompt(
                    ref_audio=(mono, sr), ref_text=transcript or None,
                    x_vector_only_mode=not transcript,
                )
                self.key = key
            waves, sr = self.model.generate_voice_clone(
                text=text, language=language, voice_clone_prompt=self.prompt,
                max_new_tokens=min(4096, max(128, 16 * len(text) + 64)),
            )
        samples = np.asarray(waves[0], dtype=np.float32).reshape(-1)
        if not samples.size or not np.isfinite(samples).all():
            raise Failure("synth")
        if rate:
            from librosa.effects import time_stretch
            samples = time_stretch(samples, rate=2 ** (rate / 16))
        pcm = np.rint(np.clip(samples, -1, 1) * 32767).astype("<i2").tobytes()
        return pcm, int(sr)


def serve(reader, writer, backend):
    while True:
        line = reader.readline(MAX_LINE + 1)
        if not line:
            return
        try:
            if len(line) > MAX_LINE:
                while line and not line.endswith(b"\n"):
                    line = reader.readline(65536)
                raise Failure("protocol")
            try:
                request = json.loads(line)
            except (ValueError, UnicodeError):
                raise Failure("protocol") from None
            args = validate(request)
            result = dict(ok=True, wav=pcm_wav(*backend.speak(*args)))
        except Failure as exc:
            result = dict(ok=False, code=str(exc))
        except Exception:
            result = dict(ok=False, code="synth")
        writer.write(json.dumps(result, separators=(",", ":")).encode("ascii") + b"\n")
        writer.flush()


if __name__ == "__main__":
    output = sys.stdout.buffer
    sys.stdout = sys.stderr
    offline()
    serve(sys.stdin.buffer, output, Synthesizer())
