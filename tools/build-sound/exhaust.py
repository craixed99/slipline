"""
Pops and bangs. The small ones are the RS4's own crackles; the big ones are real explosions sent through a tail pipe, with
one of the RS4's cracks on their first millisecond.
"""
import numpy as np

from engine import SHIELD
from filters import RATE, drive, fade_out, full, high_pass, tone

# clips of "Fireworks - explode and fizz" by soundmary: letter, second, length, pipe (m)
BANGS = [("E", 0.960, 0.30, 1.05), ("C", 3.360, 0.44, 1.25), ("D", 4.663, 0.30, 0.92), ("E", 3.744, 0.29, 1.40),
         ("E", 4.041, 0.55, 1.15), ("D", 3.697, 0.55, 0.98), ("B", 0.333, 0.55, 1.30), ("D", 1.991, 0.60, 1.10)]
POPS = [("B", 1.286, 0.30, 0.80), ("B", 2.521, 0.40, 0.95), ("B", 4.151, 0.40, 0.70), ("D", 0.628, 0.40, 1.00),
        ("E", 1.271, 0.45, 0.86), ("E", 0.543, 0.35, 0.75), ("A", 4.650, 0.29, 0.90), ("D", 0.211, 0.30, 1.10)]
# the RS4's crackles off the throttle: second, length
CRACKLES = [(10.7915, 0.036), (10.9350, 0.045), (11.0035, 0.040), (11.0560, 0.030), (11.1115, 0.030), (11.2545, 0.045),
            (205.7175, 0.030), (205.7600, 0.022), (205.9170, 0.028), (206.0805, 0.028), (206.1955, 0.028), (511.795, 0.045),
            (226.1225, 0.050), (129.9905, 0.045)]
CRACKS = (205.7175, 205.7600, 205.9170, 206.0805, 206.1955)
SHIFTS = [(45.350, 45.478)]
CRISP = [(60, 0), (500, 0), (1100, 5), (2500, 8.5), (5000, 8.5), (9000, 4), (15000, 0)]


def pipe(x, length, loss, bright, speed=540.0):
    """
    What comes out when x goes off inside a pipe with one shut end: the pulse runs to and fro, turned over at the open end,
    which also lets the high notes out. speed: of sound in hot gas (m/s).
    """
    trip = 2 * length / speed * RATE
    whole, part = int(trip), trip - int(trip)
    dull, inside, state = np.exp(-2 * np.pi * bright / RATE), np.zeros(len(x)), 0.0
    for k in range(len(x)):
        back = ((1 - part) * inside[k - whole] if k >= whole else 0) + (part * inside[k - whole - 1] if k > whole else 0)
        state = (1 - dull) * back + dull * state
        inside[k] = x[k] - loss * state
    return inside


def from_front(y, window=0.012):
    """Starts a sound exactly at its shock front."""
    head = np.abs(y[:int(window * RATE)])
    y = y[max(0, int(np.argmax(head > 0.25 * head.max())) - 12):].copy()
    y[:12] *= np.linspace(0, 1, 12)
    return y


def sharpest(x, second, length, lead):
    """A crack out of a recording, begun just before its sharpest point."""
    at = int((second - 0.004) * RATE)
    s = x[at:at + int((length + 0.02) * RATE)]
    peak = int(np.abs(high_pass(s, 2500, 4))[:int(0.010 * RATE)].argmax())
    s = s[max(0, peak - lead):peak + int(length * RATE)].copy()
    s[:lead - 2] *= np.linspace(0, 1, lead - 2)
    return s


def build(x, clip):
    """x: the RS4; clip(letter): one of the explosion clips. Returns {name: samples}."""
    cracks = [full(fade_out(tone(high_pass(sharpest(x, t, 0.03, 10), 700, 3), SHIELD), 0.009, 0.03)) for t in CRACKS]
    out = {}

    def explosion(name, k, letter, second, length, metres, mix, loss, bright, floor, crack, amount, tail):
        y = from_front(clip(letter)[int((second - 0.0012) * RATE):][:int(length * RATE)])
        y = mix[0] * y + mix[1] * pipe(y, metres, loss, bright)
        y = full(tone(high_pass(y, floor), CRISP))
        c = cracks[(k + (2 if name == "pop" else 0)) % len(cracks)]
        y[:len(c)] += crack * c
        y = drive(full(y), amount)
        end = min(tail[1], len(y) / RATE)
        out[f"{name} {k}"] = full(fade_out(y, min(tail[0], 0.6 * end), end), 0.98)

    for k, b in enumerate(BANGS):
        explosion("bang", k, *b, (0.55, 0.6), 0.62, 1500, 55, 0.55, 3.2, (9, 9))
    for k, b in enumerate(POPS):
        explosion("pop", k, *b, (0.6, 0.55), 0.55, 1900, 80, 0.45, 2.2, (0.12, 0.30))
    for k, (second, length) in enumerate(CRACKLES):
        y = tone(high_pass(sharpest(x, second, length, 18), 140), [(f, g * 1.1) for f, g in SHIELD])
        out[f"pop r{k}"] = full(fade_out(drive(full(y), 1.6), 0.35 * length, length), 0.95)
    for k, (a, b) in enumerate(SHIFTS):
        y = x[int(a * RATE):int(b * RATE)].copy()
        y[:60] *= np.linspace(0, 1, 60)
        y = drive(full(tone(high_pass(y, 120), SHIELD)), 1.5)
        out[f"shift {k}"] = full(fade_out(y, 0.085, b - a), 0.95)
    return out
