"""Convert Helsinki-NLP/opus-mt_tiny Marian models to CTranslate2 4.6.3 with NumPy.

Usage: python tests/convert_tiny.py <download directory> <new model directory>
Add --pair en-fr --manifest tiny-manifest.json to select a different direction.
The five default zh-en input files are pinned below. No pickle, transformers or torch needed.
Conventions: MarianMTLoader (CTranslate2), MarianSinusoidalPositionalEmbedding
(transformers 4.57.6). Both upstream libraries are used as format references.
The model card lists Apache-2.0. Source:
https://huggingface.co/Helsinki-NLP/opus-mt_tiny_zho-eng/tree/4ee3a9342aae4ca6fbae82c930b5dccff5dd68dd
"""
import argparse
import hashlib
import json
from pathlib import Path
import shutil

import numpy as np
from ctranslate2.specs.transformer_spec import TransformerSpec


SPM = "e5528a5c3685d08f8868902d31febeb763eea8519f9997f43b05964b02554640"
DIGESTS = {
    "model.safetensors": "e285c15744265535ce9cbcbb59e4144e2e7c0e6f113f05ca092f8c41f1f6b28a",
    "config.json": "480c811721f0a0dca0aa632ceb566570f06c46d15ad9bbdfcbec58af4734aef0",
    "vocab.json": "13690d04e27310a43f0d879dfd38823c317e9ac69f436754baffbb0da6fc9dbe",
    "source.spm": SPM, "target.spm": SPM,
}


def read_tensors(path):
    # Only parse the hash-checked, little-endian F16 checkpoint named above.
    raw = path.read_bytes()
    start = 8 + int.from_bytes(raw[:8], "little")
    tensors = {}
    for name, item in json.loads(raw[8:start]).items():
        if name == "__metadata__":
            continue
        if item["dtype"] != "F16":
            raise ValueError("unexpected tensor type in " + name)
        a, b = item["data_offsets"]
        data = np.frombuffer(raw, "<f2", count=(b-a)//2, offset=start+a)
        tensors[name] = data.reshape(item["shape"])
    return tensors


def convert(source, output, digests=DIGESTS):
    if digests.keys() != DIGESTS.keys():
        raise ValueError("unexpected set of checkpoint files")
    for name, digest in digests.items():
        if hashlib.sha256((source/name).read_bytes()).hexdigest() != digest:
            raise ValueError("SHA-256 mismatch for " + name)
    config = json.loads((source/"config.json").read_bytes())
    vocab = json.loads((source/"vocab.json").read_bytes())
    tokens = sorted(vocab, key=vocab.get)
    if tokens.pop() != "<pad>" or tokens[0] != "</s>":
        raise ValueError("unexpected token map")

    tensors = read_tensors(source/"model.safetensors")
    spec = TransformerSpec.from_config(
        (config["encoder_layers"], config["decoder_layers"]),
        config["encoder_attention_heads"], pre_norm=False, layernorm_embedding=False,
    )
    # Marian starts from a zero vector, so remove the trailing dummy pad token.
    spec.config.decoder_start_token = "</s>"
    spec.decoder.start_from_zero_embedding = True
    spec.config.add_source_eos = True
    spec.register_source_vocabulary(tokens)
    spec.register_target_vocabulary(tokens)
    spec.encoder.embeddings[0].weight = tensors["model.shared.weight"][:-1]
    spec.decoder.embeddings.weight = tensors["model.shared.weight"][:-1]
    spec.decoder.projection.weight = tensors["lm_head.weight"][:-1]
    bias = tensors["final_logits_bias"][0, :-1]
    if bias.any():
        spec.decoder.projection.bias = bias

    def linear(target, *keys):
        for attr in ("weight", "bias"):
            parts = [tensors[key+"."+attr] for key in keys]
            setattr(target, attr, np.concatenate(parts, axis=0))

    def norm(target, key):
        target.gamma = tensors[key+".weight"]
        target.beta = tensors[key+".bias"]

    def attention(target, key, cross):
        q, k, v = (key+"."+prefix+"_proj" for prefix in "qkv")
        if cross:
            linear(target.linear[0], q)
            linear(target.linear[1], k, v)
        else:
            linear(target.linear[0], q, k, v)
        linear(target.linear[-1], key+".out_proj")
        norm(target.layer_norm, key+"_layer_norm")

    # Static Marian positions use two halves (sine then cosine), not interleaved pairs.
    dim = config["d_model"]
    angle = np.arange(config["max_position_embeddings"])[:, None] / np.power(
        10000.0, np.arange(0, dim, 2) / dim)
    positions = np.concatenate((np.sin(angle), np.cos(angle)), axis=1).astype(np.float16)
    for kind in ("encoder", "decoder"):
        stack = getattr(spec, kind)
        stack.scale_embeddings = float(dim**0.5)
        stack.position_encodings.encodings = positions
        for n, layer in enumerate(stack.layer):
            prefix = f"model.{kind}.layers.{n}."
            attention(layer.self_attention, prefix+"self_attn", False)
            if kind == "decoder":
                attention(layer.attention, prefix+"encoder_attn", True)
            linear(layer.ffn.linear_0, prefix+"fc1")
            linear(layer.ffn.linear_1, prefix+"fc2")
            norm(layer.ffn.layer_norm, prefix+"final_layer_norm")
    spec.validate()
    spec.optimize(quantization="float16")
    output.mkdir(parents=True, exist_ok=False)
    spec.save(str(output))
    for name in ("source.spm", "target.spm"):
        shutil.copyfile(source/name, output/name)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    parser.add_argument("--pair", default="zh-en")
    parser.add_argument("--manifest", type=Path, help="trusted source manifest with SHA-256 digests")
    args = parser.parse_args()
    hashes = DIGESTS
    if args.manifest:
        entries = json.loads(args.manifest.read_text(encoding="utf-8-sig"))
        matches = [m for m in entries if m["pair"] == args.pair]
        if len(matches) != 1:
            parser.error("expected one manifest entry for " + args.pair)
        hashes = matches[0]["files"]
    elif args.pair != "zh-en":
        parser.error("--manifest is required for directions other than zh-en")
    convert(args.source, args.output, hashes)
