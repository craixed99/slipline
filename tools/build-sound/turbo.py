"""
The two turbochargers: their whistle, the blow-off valve and the flutter of the compressors.

The valve is a real one, recorded beside a passing car. Whistle and flutter are in none of the recordings, so they are made from
what they are in a real car as well: rushing air, through the ladder of resonances of a short pipe.
"""
import numpy as np
from scipy.ndimage import gaussian_filter
from scipy.signal import butter, iirpeak, istft, lfilter, sosfilt, stft

from filters import RATE, drive, fade_out, full, high_pass, low_pass, tone

# where the valve opens in the recording, and how long it is heard (s)
VALVES = [(9.822, 0.42), (32.278, 0.42), (41.966, 0.36), (66.430, 0.40), (68.022, 0.38)]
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


def alone(recording, at, length, before=0.004):
    """One release of the valve without the car around it: what is louder than half a second before and after it stays."""
    pad, size, step = 0.5, 512, 64
    x = recording[int((at - pad) * RATE):int((at + length + pad) * RATE)]
    f, t, cells = stft(x, RATE, nperseg=size, noverlap=size - step)
    power, t = np.abs(cells) ** 2, t - pad
    quiet = ((t < -0.03) & (t > -0.35)) | ((t > length + 0.02) & (t < length + 0.35))
    around = 1.25 * np.percentile(power[:, quiet], 70, axis=1)
    above = np.maximum(gaussian_filter(power, (1.0, 2.0)) / around[:, None] - 1, 0)  # smooth, or single cells would twinkle
    share = np.maximum(above / (above + 1), 0.02) * np.clip((f - 1500) / 1100, 0, 1)[:, None]  # deeper down there is only the car
    _, y = istft(cells * share, RATE, nperseg=size, noverlap=size - step)
    return y[int((pad - before) * RATE):int((pad + length) * RATE)]


def blow_off(recording, seed, at, length):
    """The valve lets go. The recording has its hiss and its whistle; the air below them, which the car covered, is made to go with it."""
    y, rng = alone(recording, at, length), np.random.default_rng(seed)
    n = len(y)
    loud = np.sqrt(np.maximum(low_pass(y ** 2, 25, 1), 0))
    air = ladder(high_pass(rng.standard_normal(n), 500), 540 + 25 * (seed % 4), 14, 8, 0.86, rng) + 0.5 * rng.standard_normal(n)
    air = tone(air, [(250, -24), (600, 0), (1400, 0), (2600, -8), (5000, -22), (9000, -30)])
    y = y + 0.55 * air / air.std() * loud
    return full(fade_out(drive(full(y), 1.6), length * 0.7, length), 0.95)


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


def build(valve):
    """valve: the recording of the blow-off valve."""
    out = {"spool": spool()}
    for k, v in enumerate(VALVES):
        out[f"blowoff {k}"] = blow_off(valve, 30 + k, *v)
    for k, f in enumerate(FLUTTERS):
        out[f"flutter {k}"] = flutter(50 + k, *f)
    return out
