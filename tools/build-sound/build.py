"""
Builds the car's sound bank from the recordings in work/ (see README.md):

    python build.py [--fetch]

--fetch downloads the recordings first. The result goes straight into the game.
"""
import os
import subprocess
import sys
import time
import urllib.request

import numpy as np
import soundfile
from scipy.signal import resample_poly

import bank
import engine
import exhaust
import turbo
from filters import RATE

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.path.join(HERE, "work")
OUT = os.path.join(HERE, "../../unity/Assets/Slipline/Resources/Slipline/Sound/biturbo-v6.bytes")
LOOP_RATE = 32000  # the engine has nothing to say above 16 kHz

COMMONS = "https://upload.wikimedia.org/wikipedia/commons/transcoded/"
RS4 = "Audi_RS4_with_Milltek_exhaust_-_engine_and_exhaust_sound_%28YouTube_ujv2iRp8MYw%29.opus"
VALVE = "Peugeot_406_Turbo_%28turbocharged%2C_HKS_blow-off_valve%29_-_engine_and_exhaust_sound_%28YouTube_kx0Tvu4_K04%29.opus"
SOURCES = {
    "rs4.mp3": f"{COMMONS}0/0b/{RS4}/{RS4}.mp3",
    "p406.mp3": f"{COMMONS}e/e3/{VALVE}/{VALVE}.mp3",
    **{f"explode-{c}.wav": f"https://raw.githubusercontent.com/karolpiczak/ESC-50/master/audio/2-117615-{c}-48.wav" for c in "ABCDE"},
}


def fetch():
    os.makedirs(WORK, exist_ok=True)
    for name, url in SOURCES.items():
        path = os.path.join(WORK, name)
        if not os.path.exists(path):
            print("fetching", name)
            ask = urllib.request.Request(url, headers={"User-Agent": "sound-research/1.0"})
            with urllib.request.urlopen(ask, timeout=120) as answer, open(path, "wb") as f:
                f.write(answer.read())
            time.sleep(5)


def load(name):
    """A recording as mono at 44100 Hz."""
    x, rate = soundfile.read(os.path.join(WORK, name), dtype="float64", always_2d=True)
    x = x.mean(1)
    if rate != RATE:
        g = np.gcd(rate, RATE)
        x = resample_poly(x, RATE // g, rate // g)
    return x


def as_loop(y, rate):
    """Another sample rate without a seam."""
    g = np.gcd(rate, RATE)
    three = resample_poly(np.concatenate([y, y, y]), rate // g, RATE // g)
    n = int(round(len(y) * rate / RATE))
    return three[n:2 * n]


def main():
    if "--fetch" in sys.argv:
        fetch()
    rs4, clips = load("rs4.mp3"), []
    for name, _, cycles, y in engine.build(rs4):
        y = np.clip(as_loop(y, LOOP_RATE) * 0.16, -1, 1)
        clips.append(dict(name=name, rate=LOOP_RATE, samples=y, rpm=LOOP_RATE * 120 * cycles / len(y), cycles=cycles))
    for name, y in exhaust.build(rs4, lambda c: load(f"explode-{c}.wav")).items():
        clips.append(dict(name=name, rate=RATE, samples=y))
    for name, y in turbo.build(load("p406.mp3")).items():
        loops = name == "spool"
        clips.append(dict(name=name, rate=LOOP_RATE if loops else RATE, samples=np.clip(as_loop(y, LOOP_RATE) if loops else y, -1, 1)))
    out = sys.argv[sys.argv.index("--out") + 1] if "--out" in sys.argv else OUT
    os.makedirs(os.path.dirname(out), exist_ok=True)
    size = bank.write(out, clips)
    print(f"{len(clips)} clips, {sum(len(c['samples']) / c['rate'] for c in clips):.1f} s, {size // 1024} KB")


if __name__ == "__main__":
    main()
