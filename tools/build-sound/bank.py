"""Writes a sound bank (see unity/Assets/Slipline/Core/Audio/SoundBank.cs): 32 samples share a scale, 8 bits each."""
import math
import struct

import numpy as np

BLOCK = 32


def encode(x):
    """The samples (-1..1) as bytes."""
    x = np.asarray(x, dtype=np.float64)
    peak = np.abs(x).max() if len(x) else 0
    assert peak <= 1.0, f"too loud: {peak:.3f}"
    n = len(x)
    y = np.concatenate([x, np.zeros(-n % BLOCK)]).reshape(-1, BLOCK)
    top = np.maximum(np.abs(y).max(1), 1e-7)
    # the smallest scale that still holds the block's loudest sample
    code = np.clip(np.ceil(255 + np.log10(top) / 0.02 - 1e-9), 0, 255).astype(int)
    scale = 10.0 ** ((code - 255) * 0.02) / 127
    # carrying each rounding error on to the next sample would only move the noise upwards; plain rounding is fine
    q = np.clip(np.round(y / scale[:, None]), -127, 127).astype(np.int8)
    out = bytearray()
    for i in range(len(y)):
        out.append(int(code[i]))
        out += q[i, : min(BLOCK, n - i * BLOCK)].tobytes()
    return bytes(out)


def decode(data, n):
    out, at = np.zeros(n), 0
    for k in range(0, n, BLOCK):
        m = min(BLOCK, n - k)
        out[k:k + m] = np.frombuffer(data[at + 1:at + 1 + m], np.int8) * (10.0 ** ((data[at] - 255) * 0.02) / 127)
        at += 1 + m
    return out


def write(path, clips):
    """clips: list of dicts with name, rate, samples and, for engine loops, rpm and cycles."""
    out = bytearray(b"SLS1" + struct.pack("<i", len(clips)))
    for c in clips:
        name = c["name"].encode("ascii")
        out += struct.pack("<B", len(name)) + name
        out += struct.pack("<iiii", c["rate"], round(c.get("rpm", 0) * 100), c.get("cycles", 0), len(c["samples"]))
        out += encode(c["samples"])
    with open(path, "wb") as f:
        f.write(out)
    return len(out)
