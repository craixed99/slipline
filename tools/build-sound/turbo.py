"""
The two turbochargers: their whistle, the blow-off valve and the flutter of the compressors. The recordings of the engine
hold none of this, so it is made from what it is in a real car as well: rushing air, through the ladder of resonances of a
short pipe. A real valve and a real compressor served as the yardstick, nothing of them is in here.
"""
import numpy as np
from scipy.signal import butter, iirpeak, lfilter, sosfilt

from filters import RATE, drive, fade_out, full, low_pass, tone

# valve: first resonance (Hz), how long it stands open, how fast the pressure dies, how fast it chatters, length (s)
VALVES = [(560, 0.17, 0.10, 0.075, 0.62), (520, 0.12, 0.09, 0.066, 0.52), (600, 0.21, 0.11, 0.080, 0.70),
          (545, 0.09, 0.07, 0.060, 0.42)]
# flutter: first resonance (Hz), beats, time between them, length (s)
FLUTTERS = [(540, 9, 0.040, 0.62), (570, 7, 0.046, 0.56), (515, 11, 0.035, 0.66)]


def drift(n, rng, hz, amount):
    """Slow random wandering."""
    k = max(4, int(n / RATE * hz) + 3)
    return np.interp(np.arange(n) / n * (k - 1), np.arange(k), rng.standard_normal(k)) * amount


def ladder(x, first, sharpness, count, fall, rng):
    """The resonances of a pipe over x."""
    y = np.zeros(len(x))
    for k in range(1, count + 1):
        f = first * k * (1 + 0.004 * k * (rng.random() - 0.5))
        if f > RATE * 0.45:
            break
        b, a = iirpeak(f / (RATE / 2), sharpness)
        y += lfilter(b, a, x) * fall ** (k - 1)
    return y / y.std()


def spool(seconds=3.0, seed=5):
    """Both turbos at full boost, as a loop; the game plays it slower while they run up. Mostly air, and a thin, unsteady whistle."""
    rng, n, fade = np.random.default_rng(seed), int(seconds * RATE), int(0.4 * RATE)
    whole = n + fade
    air = sosfilt(butter(2, [900 / (RATE / 2), 9500 / (RATE / 2)], "band", output="sos"), rng.standard_normal(whole))
    air = tone(air, [(300, -10), (1000, -1), (2600, 0), (5000, -6), (9000, -14), (14000, -26)])
    air = air / air.std() * (1 + 0.22 * np.tanh(drift(whole, rng, 14, 1)))  # it comes in gusts
    whistle = np.zeros(whole)
    for hz, loud in ((3180, 1.0), (3247, 0.85)):  # one per bank of cylinders, never at quite the same speed
        phase = 2 * np.pi * np.cumsum(hz * (1 + drift(whole, rng, 9, 0.0022))) / RATE
        rough = low_pass(rng.standard_normal(whole), 160)
        whistle += loud * (1 + 0.35 * np.tanh(drift(whole, rng, 22, 1))) * (
            np.sin(phase + 0.45 * rough / rough.std()) + 0.22 * np.sin(2 * phase + 1) + 0.10 * np.sin(2.94 * phase + 2))
    x = air + 1.6 * whistle / whistle.std()
    w, y = np.arange(fade) / fade, x[:n].copy()
    y[:fade] = y[:fade] * np.sin(w * np.pi / 2) + x[n:] * np.cos(w * np.pi / 2)
    return full(y, 0.98)


def chirp(since, hz, rng):
    """The little sigh in each beat of air: a tone that falls by a quarter within 60 ms."""
    return np.sin(2 * np.pi * np.cumsum(hz * (1 - 0.25 * np.clip(since / 0.06, 0, 1))) / RATE + rng.random() * 6)


def blow_off(seed, first, hold, fall, chatter, length):
    """The valve snaps open, the air rushes out, and the valve chatters while the pressure runs down."""
    rng, n = np.random.default_rng(seed), int(length * RATE)
    t, x = np.arange(n) / RATE, rng.standard_normal(n)
    y = tone(ladder(x, first, 26, 34, 0.985, rng) + 0.33 * x,
             [(100, -20), (300, 2), (450, 12), (900, 11), (1600, 6), (3000, 3), (7000, 0), (13000, -6), (19000, -14)])
    loud = np.where(t < 0.004, t / 0.004, 1) * np.where(t < hold, 1 - 0.25 * t / hold, 0.75 * np.exp(-(t - hold) / fall))
    beats, chirps, at, gap = np.zeros(n), np.zeros(n), hold * 0.55, chatter * 0.72
    while at < length - 0.05:  # slower and slower
        since = np.maximum(t - at, 0)
        beat = np.where(t > at, np.exp(-since / (gap * 0.42)), 0) * np.clip(since / 0.004, 0, 1)
        beats += beat
        chirps += beat * chirp(since, first * 2.3, rng)
        at, gap = at + gap, gap * 1.13
    late = np.clip((t - hold * 0.5) / 0.08, 0, 1)
    y = (y / y.std() * ((1 - late) + late * (0.62 + 0.75 * np.clip(beats, 0, 1.2))) + 0.9 * late * chirps) * loud
    wheel = 2 * np.pi * np.cumsum(8600 * (1 - 0.35 * t / length)) / RATE  # the compressors, let go at full speed
    y += 0.5 * np.sin(wheel) * np.exp(-t / 0.045) + 0.35 * np.sin(wheel * 0.37) * np.exp(-t / 0.10)
    return full(fade_out(drive(full(y), 1.9), length * 0.6, length), 0.95)


def flutter(seed, first, beats, gap, length):
    """Not enough pressure to open the valve: the air beats back through the compressors, stu-tu-tu-tu."""
    rng, n = np.random.default_rng(seed), int(length * RATE)
    t, y, at, loud = np.arange(n) / RATE, np.zeros(n), 0.002, 1.0
    for k in range(beats):
        since = np.maximum(t - at, 0)
        puff = np.where(t >= at, np.where(since < 0.0025, since / 0.0025, np.exp(-(since - 0.0025) / (0.42 * gap + 0.004))), 0)
        air = rng.standard_normal(n)
        y += loud * puff * (0.95 * ladder(air, first * (1 - 0.012 * k), 18, 24, 0.95, rng) + 0.25 * air + 0.6 * chirp(since, first * 2.2, rng))
        at, gap, loud = at + gap * (1 + 0.05 * (rng.random() - 0.5)), gap * 1.07, loud * 0.84
        if at > length - 0.05:
            break
    y = tone(y, [(120, -20), (400, -6), (900, 1), (2500, 2), (6000, -2), (12000, -10), (18000, -18)])
    return full(fade_out(drive(full(y), 1.6), length * 0.7, length), 0.95)


def build():
    out = {"spool": spool()}
    for k, v in enumerate(VALVES):
        out[f"blowoff {k}"] = blow_off(30 + k, *v)
    for k, f in enumerate(FLUTTERS):
        out[f"flutter {k}"] = flutter(50 + k, *f)
    return out
