"""Offline checks using synthetic PCM. Add a real model test after setup-voice.ps1."""

import base64
import io
import json
import math
from pathlib import Path
import struct
import subprocess
import sys
import unittest
from unittest.mock import Mock, patch
from contextlib import nullcontext
from types import SimpleNamespace
import wave


ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT / "src"))
import voice_worker as voice


def tone(seconds=1):
    samples = (round(8500 * math.sin(i / 16000 * 2 * math.pi * 330)) for i in range(16000 * seconds))
    pcm = struct.pack("<%dh" % (16000 * seconds), *samples)
    return voice.pcm_wav(pcm, 16000)


class Echo:
    def __init__(self):
        self.calls = []

    def speak(self, audio, transcript, text, language, rate):
        self.calls.append((transcript, text, language, rate))
        with wave.open(io.BytesIO(audio), "rb") as wav:
            return wav.readframes(wav.getnframes()), wav.getframerate()


def payload(requests):
    return b"".join(json.dumps(r, ensure_ascii=False).encode() + b"\n" for r in requests)


class VoiceTests(unittest.TestCase):
    sample = dict(text="阅读指南", language="zh", rate=2, audio=tone(), transcript="")

    def exchange(self, requests):
        writer = io.BytesIO()
        backend = Echo()
        voice.serve(io.BytesIO(payload(requests)), writer, backend)
        return [json.loads(line) for line in writer.getvalue().splitlines()], backend.calls

    def test_all_languages_and_optional_transcript(self):
        requests = [self.sample, dict(self.sample, language="en", transcript="Spoken reference"),
                    dict(self.sample, language="fr", text="Bonjour"), dict(self.sample, language="es", text="Hola")]
        responses, calls = self.exchange(requests)
        self.assertEqual([c[2] for c in calls], ["Chinese", "English", "French", "Spanish"])
        self.assertEqual(calls[0], ("", "阅读指南", "Chinese", 2))
        self.assertEqual(calls[1][0], "Spoken reference")
        for item in responses:
            self.assertTrue(item["ok"])
            self.assertEqual(item["wav"], self.sample["audio"])

    def test_invalid_input_and_recovery(self):
        bad = [
            (dict(audio="https://example.org/track.wav"), "audio"),
            (dict(audio=base64.b64encode(b"RIFFbad").decode()), "audio"),
            (dict(language="unknown"), "language"),
            (dict(transcript="x" * 1201), "transcript"),
            (dict(text=""), "text"), (dict(text="x" * 481), "text"),
            (dict(rate=11), "protocol"),
        ]
        replies, calls = self.exchange([dict(self.sample, **data) for data, _ in bad] + [self.sample])
        self.assertEqual([r["code"] for r in replies[:-1]], [code for _, code in bad])
        self.assertTrue(replies[-1]["ok"])
        self.assertEqual(len(calls), 1)

    def test_prompt_modes_and_session_reuse(self):
        try:
            import numpy as np
        except ImportError:
            self.skipTest("NumPy not installed")
        backend = voice.Synthesizer()
        backend.model = Mock()
        backend.model.generate_voice_clone.return_value = ([np.array([-.5, 0, .5])], 24000)

        def read(source, **options):
            with wave.open(source, "rb") as wav:
                pcm = np.frombuffer(wav.readframes(wav.getnframes()), dtype="<i2")
                return (pcm.astype("float32") / 32768).reshape(-1, 1), wav.getframerate()

        fake = {"torch": SimpleNamespace(inference_mode=nullcontext),
                "soundfile": SimpleNamespace(read=read)}
        with patch.dict(sys.modules, fake):
            sample = dict(self.sample, rate=0)
            pcm, sr = backend.speak(*voice.validate(sample))
            self.assertEqual((len(pcm), sr), (6, 24000))
            prompt = backend.model.create_voice_clone_prompt
            self.assertTrue(prompt.call_args.kwargs["x_vector_only_mode"])
            self.assertIsNone(prompt.call_args.kwargs["ref_text"])
            self.assertEqual(prompt.call_args.kwargs["ref_audio"][1], 16000)
            backend.speak(*voice.validate(dict(sample, text="续读")))
            self.assertEqual(prompt.call_count, 1)
            backend.speak(*voice.validate(dict(sample, transcript="授权参考声音")))
            self.assertEqual(prompt.call_count, 2)
            self.assertFalse(prompt.call_args.kwargs["x_vector_only_mode"])
            self.assertEqual(prompt.call_args.kwargs["ref_text"], "授权参考声音")

    def test_private_pipe_and_missing_weights(self):
        # The checkout contains code only. Missing weights must not cause a download.
        command = [sys.executable, "-I", "-B", "-X", "utf8", "-u", str(ROOT / "src" / "voice_worker.py")]
        data = b"{bad json\n" + payload([dict(self.sample, audio="not-a-wav"), self.sample])
        p = subprocess.run(command, input=data, capture_output=True, timeout=15, check=True)
        self.assertEqual([json.loads(line)["code"] for line in p.stdout.splitlines()],
                         ["protocol", "audio", "model"])
        self.assertNotIn(self.sample["audio"].encode(), p.stdout + p.stderr)


if __name__ == "__main__":
    unittest.main(verbosity=2)
