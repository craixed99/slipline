"""
Cuts an engine recording into its working cycles (two turns of the crankshaft).

follow() reads the engine speed from the ladder of overtones, marks() then finds the cycles themselves: each next mark is
where the sound, one cycle later, looks most like the last one. flat() stretches cycles to one length, which is a steady
engine. line_up() turns the cycles of many separate pulls to the same crank angle, so that they can be mixed freely.
"""
import numpy as np
from scipy.interpolate import PchipInterpolator
from scipy.signal import butter, resample_poly, sosfiltfilt

RATE = 44100
POINTS = 720  # per working cycle, when cycles are compared
CYLINDERS = 6


def follow(x, lo, hi, window=0.12, steepest=9000, hint=None, hop=0.01):
    """Engine speed over time: a comb of the firing orders over the whitened spectrum, then the smoothest path through it."""
    rate = RATE / 8
    y = resample_poly(x, 1, 8)
    n, pad, step = int(window * rate), 4096, int(hop * rate)
    at = np.arange(0, len(y) - n, step)
    spectrum = np.log(np.abs(np.array([np.fft.rfft(y[i:i + n] * np.hanning(n), pad) for i in at])) + 1e-9)
    k = int(120 / (rate / pad)) | 1
    smooth = np.hanning(k) / np.hanning(k).sum()
    spectrum = spectrum - np.apply_along_axis(lambda v: np.convolve(np.pad(v, k // 2, "edge"), smooth, "valid"), 1, spectrum)
    grid = np.exp(np.arange(np.log(lo), np.log(hi), 0.006))
    score, norm = np.zeros((len(at), len(grid))), np.zeros(len(grid)) + 1e-9
    half = CYLINDERS / 2
    for order, weight in [(half * j, 1.0) for j in range(1, 9)] + [(half * (j - 0.5), 0.55) for j in range(1, 7)]:
        hz = grid / 60 * order
        ok = (hz < 1800) & (hz > 25)
        line = np.clip((hz / (rate / pad)).round().astype(int), 0, spectrum.shape[1] - 1)
        between = np.clip(((hz + grid / 60 * half * 0.25) / (rate / pad)).round().astype(int), 0, spectrum.shape[1] - 1)
        score += weight * np.where(ok, np.maximum(spectrum[:, line], -1) - 0.35 * np.maximum(spectrum[:, between], -1), 0)
        norm += weight * ok
    score = score / norm * 6
    if hint is not None:
        guess = np.interp(at / rate, *hint)
        score -= 60 * np.maximum(0, np.abs(np.log(grid[None, :] / guess[:, None])) - 0.16)
    reach = max(1, int(np.ceil(steepest * hop / lo / 0.006)))
    best, back = score[0].copy(), np.zeros(score.shape, int)
    for i in range(1, len(at)):
        top, arg = np.full(len(grid), -1e18), np.zeros(len(grid), int)
        for j in range(-reach, reach + 1):
            src = np.arange(len(grid)) + j
            ok = (src >= 0) & (src < len(grid))
            v = np.full(len(grid), -1e18)
            v[ok] = best[src[ok]] - 0.02 * abs(j) - np.where(abs(j) * 0.006 * grid[ok] > steepest * hop * 1.5, 50, 0)
            better = v > top
            top[better], arg[better] = v[better], src[better]
        best, back[i] = top + score[i], arg
    path = np.zeros(len(at), int)
    path[-1] = best.argmax()
    for i in range(len(at) - 1, 0, -1):
        path[i - 1] = back[i, path[i]]
    return (at + n / 2) / rate, grid[path]


def marks(x, t, rpm, search=0.05):
    """Where the cycles begin (samples, fractional), following the speed t, rpm."""
    y = sosfiltfilt(butter(3, [60 / (RATE / 2), 1400 / (RATE / 2)], "band", output="sos"), x)

    def period(s):
        return RATE * 120 / np.interp(s / RATE, t, rpm)

    c = [max(t[0] * RATE, period(t[0] * RATE) * 1.2)]
    length, end = period(c[0]), min(len(x) - 1, t[-1] * RATE)
    while True:
        due = period(c[-1] + length / 2)
        length = 0.5 * length + 0.5 * due if len(c) > 1 else due
        w, a = int(length * 0.95), int(round(c[-1]))
        lo, hi = int(length * (1 - search)), int(length * (1 + search)) + 1
        a = max(a, w)
        if a + hi + w >= end:
            return np.array(c)
        window = np.hanning(2 * w)
        ref, part = y[a - w:a + w] * window, y[a + lo - w:a + hi + w]
        alike = np.correlate(part, ref, "valid") / ((np.sqrt((ref ** 2).sum()) + 1e-12)
                                                    * np.sqrt(np.maximum(1e-18, np.correlate(part ** 2, window ** 2, "valid"))))
        alike -= 0.6 * np.abs(np.arange(lo, lo + len(alike)) / due - 1)  # stay near the measured speed when in doubt
        k, fine = int(alike.argmax()), 0.0
        if 0 < k < len(alike) - 1:
            u, v, z = alike[k - 1:k + 2]
            fine = np.clip(0.5 * (u - z) / (u - 2 * v + z - 1e-12), -0.5, 0.5)
        length = lo + k + fine
        c.append(c[-1] + length)


def flat(x, c, first, last, n):
    """Cycles first..last-1 as rows of n samples each: an engine running steadily at RATE * 120 / n rpm."""
    base = int(c[first]) - 200
    up = resample_poly(x[base:int(c[last]) + 200], 4, 1)
    s = (PchipInterpolator(np.arange(first, last + 1) * n, c[first:last + 1])(np.arange(first * n, last * n)) - base) * 4
    k = np.clip(s.astype(int), 1, len(up) - 3)
    f, a, b, d, e = s - k, up[k - 1], up[k], up[k + 1], up[k + 2]
    return (b + 0.5 * f * (d - a + f * (2 * a - 5 * b + 4 * d - e + f * (3 * (b - d) + e - a)))).reshape(-1, n)


def unit(v):
    v = v - v.mean(-1, keepdims=True)
    return v / (np.sqrt((v ** 2).sum(-1, keepdims=True)) + 1e-9)


def turn_between(a, b):
    """How far b has to be turned (points of a cycle) to match a, and how well it then does (0..1) for every turn."""
    return np.fft.irfft(np.fft.rfft(unit(b)) * np.conj(np.fft.rfft(unit(a))), POINTS)


class Pull:
    """One stretch of a recording, cut into cycles."""

    def __init__(self, x, start, end, rpm_start, rpm_end, window=0.12, steepest=9000, spread=(0.8, 1.25), guide=False):
        self.start, pad = start, 0.12
        self.x = x[int(max(0, start - pad) * RATE):int((end + pad) * RATE)]
        lo, hi = min(rpm_start, rpm_end) * spread[0], max(rpm_start, rpm_end) * spread[1]
        hint = ([pad, end - start + pad], [rpm_start, rpm_end]) if guide else None
        t, rpm = follow(self.x, lo, hi, window, steepest, hint)
        self.c = marks(self.x, t, rpm)
        self.turn, self.fit = 0, 0.0

    @property
    def marks(self):
        """Cycle marks at the common crank angle."""
        k = np.arange(len(self.c))
        return np.interp(k[:-1] + self.turn / POINTS, k, self.c)

    def averages(self):
        """The average cycle for every 3% step of the revs: {step: (sum, count)}."""
        c = self.marks
        rows = unit(flat(self.x, c, 1, len(c) - 2, POINTS))
        step = np.round(np.log(RATE * 120 / np.diff(c)[1:1 + len(rows)] / 1000) / 0.03).astype(int)
        return {k: (rows[step == k].sum(0), int((step == k).sum())) for k in np.unique(step)}

    def near(self, rpm, width):
        """Runs of cycles close to this speed, as rows of one length."""
        c, n = self.marks, int(round(RATE * 120 / rpm))
        close = np.abs(np.log(RATE * 120 / np.diff(c) / rpm)) < width
        close[:2] = close[-3:] = False
        edge = np.flatnonzero(np.diff(np.r_[0, close.astype(int), 0]))
        return [flat(self.x, c, a, b, n) for a, b in zip(edge[::2], edge[1::2]) if b - a >= 4]


def line_up(pulls, first):
    """Turns all pulls to the crank angle of the first one: always next the one that has the most in common with those already done."""
    known = {k: list(v) for k, v in pulls[first].averages().items()}
    todo = [p for i, p in enumerate(pulls) if i != first]
    pulls[first].fit = 1.0
    while todo:
        best = None
        for p in todo:
            total, weight = np.zeros(POINTS), 0
            for k, (row, count) in p.averages().items():
                for d, w in ((0, 1.0), (1, 0.6), (-1, 0.6), (2, 0.3), (-2, 0.3)):
                    if k + d in known:
                        w *= min(count, known[k + d][1], 12)
                        total += w * turn_between(known[k + d][0], row)
                        weight += w
            if weight and (best is None or total.max() > best[0]):
                best = (total.max(), p, int(total.argmax()), total.max() / weight)
        if best is None:
            return
        _, p, p.turn, p.fit = best
        todo.remove(p)
        for k, (row, count) in p.averages().items():
            if k in known:
                known[k][0] = known[k][0] + row
                known[k][1] += count
            else:
                known[k] = [row, count]
