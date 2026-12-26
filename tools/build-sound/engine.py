"""
The engine: steady loops at many speeds, from the real working cycles of a recorded twin-turbo V6.

Every loop is a walk through real cycles. A few follow each other as they did on the road, then it jumps to the cycle that
continues the last one best, so nothing repeats audibly. All loops begin at the same crank angle: played at any common
speed they stay in step, and the game can fade from one to the next without a trace.
"""
import numpy as np

from cycles import POINTS, RATE, Pull, line_up, turn_between, unit
from filters import high_pass, tone

# what the wind shield of the microphone swallowed, given back
SHIELD = [(40, 0), (650, 0), (860, 7), (2000, 8.5), (4000, 11), (6500, 11), (9000, 0), (12000, -12)]

# full throttle: start and end (s), speed at both (rpm)
PULLS = [
    (36.8, 39.6, 2050, 3233), (42.4, 43.3, 5287, 6033), (44.1, 45.32, 5481, 6106), (60.2, 63.0, 3801, 5100),
    (63.4, 66.0, 4036, 4832), (74.5, 75.4, 5648, 6033), (90.9, 92.5, 4661, 5600), (105.3, 106.6, 4286, 4861),
    (115.0, 118.15, 4184, 6330), (132.3, 134.8, 4159, 5550), (141.3, 142.8, 4110, 5009), (203.2, 205.3, 3433, 5000),
    (206.8, 208.2, 4443, 5600), (218.3, 220.4, 4524, 5682), (228.2, 230.1, 4606, 5256), (240.5, 243.2, 4312, 5547),
    (268.9, 272.0, 3847, 5193), (283.1, 284.3, 3156, 3433), (341.95, 343.0, 2012, 3100), (359.8, 360.85, 2049, 3137),
    (394.0, 395.7, 2816, 3100), (397.0, 398.6, 3233, 3623), (405.0, 408.7, 3474, 5131), (421.9, 425.8, 3081, 3537),
    (425.9, 428.3, 3580, 5131), (433.4, 434.6, 4235, 5070), (441.5, 443.1, 3778, 4832), (485.2, 486.2, 2074, 3137),
    (502.9, 504.8, 3008, 3213), (509.1, 510.4, 4184, 4900),
]
FIRST = (405.0, 408.7)
# loops under load: speed, how far (as a share) its cycles may be from it, how bright they must be (dB above 1 kHz), seconds
LOAD = [(2350, 0.13, -99, 1.6), (2900, 0.10, -24.5, 1.8), (3600, 0.09, -25.5, 1.9), (4400, 0.075, -15.5, 2.0),
        (5200, 0.07, -10.6, 2.0), (6050, 0.07, -13.6, 2.0)]
# pulling away gently, falling revs with the throttle shut, and idling: start, end, speeds, limits of the search
GENTLE = (23.3, 27.6, 1216, 2366, 1000, 2700)
COASTING = [(11.32, 14.1, 4500, 1250, 1000, 5000), (9.36, 10.05, 4150, 3050, 2600, 4600), (45.5, 45.93, 4850, 4850, 4300, 5300),
            (75.68, 76.1, 4800, 4800, 4300, 5300), (208.35, 208.85, 4700, 4850, 4300, 5300), (106.75, 107.15, 3900, 3900, 3500, 4300),
            (29.7, 33.0, 1509, 975, 850, 1700)]
IDLE = (0.2, 8.0, 948, 936, 850, 1100)


def brightness(rows):
    v = rows.reshape(-1)
    power = np.abs(np.fft.rfft(v * np.hanning(v.size))) ** 2
    f = np.fft.rfftfreq(v.size, 1 / RATE)
    return 10 * np.log10(power[(f > 1000) & (f < 4000)].sum() / power[f > 120].sum())


def calm(rows, below=230, over=9):
    """Down there is more wind than engine. What repeats from cycle to cycle is the engine; the rest goes."""
    n, m = rows.shape[1], len(rows)
    whole = np.fft.rfft(rows.reshape(-1))
    f = np.fft.rfftfreq(rows.size, 1 / RATE)
    share = 1 / (1 + (f / below) ** 6)
    low = np.fft.irfft(whole * share, rows.size).reshape(m, n)
    mean = np.array([low[max(0, i - over // 2):i + over // 2 + 1].mean(0) for i in range(m)])
    return rows - low + mean


def loop(runs, seconds, seed=1, run=(4, 9)):
    """One steady loop; returns the samples and how many cycles they are."""
    n = runs[0].shape[1]
    rng, count, fade = np.random.default_rng(seed), max(6, int(round(seconds * RATE / n))), int(n * 0.45)
    level = []
    for rows in runs:  # all cycles equally loud, but slowly followed, so that they keep their unevenness
        weight = np.hanning(9) / np.hanning(9).sum()
        slow = np.convolve(np.pad(np.sqrt((rows ** 2).mean(1)), 4, "edge"), weight, "valid")
        level.append(rows / slow[:, None])
    starts = [(k, i) for k, rows in enumerate(level) for i in range(len(rows) - 1)]
    heads = np.array([unit(level[k][i][:fade]) for k, i in starts])
    place = np.array([k * 1000 + i for k, i in starts])
    used = np.zeros(len(starts))
    typical = unit(np.mean([level[k][i] for k, i in starts], 0))
    at = int(np.argmax([(unit(level[k][i]) * typical).sum() for k, i in starts]))
    out, done = np.zeros((count + 1) * n + fade), 0
    up = np.sin(np.arange(fade) / fade * np.pi / 2) ** 2
    while done < count:
        k, i = starts[at]
        length = max(1, int(min(rng.integers(*run), len(level[k]) - 1 - i, count - done)))
        piece = level[k][i:i + length + 1].reshape(-1)[:length * n + fade].copy()
        piece = np.pad(piece, (0, length * n + fade - len(piece)))
        if done > 0:
            piece[:fade] *= up
        piece[length * n:] *= 1 - up
        out[done * n:done * n + len(piece)] += piece
        done += length
        used[at:at + length] += 1
        follow = unit(level[k][min(i + length, len(level[k]) - 1)][:fade])
        score = heads @ follow - 0.5 * used - 0.6 * (np.abs(place - (k * 1000 + i + length)) < 4)
        at = int(np.argmax(score + 0.02 * rng.random(len(starts))))
    y, tail = out[:count * n].copy(), out[count * n:count * n + fade]
    y[:fade] = y[:fade] * up + tail  # the end runs over into the beginning
    return y, count


def one_cycle(y, count):
    row = y.reshape(count, -1).mean(0)
    n = len(row)
    return np.interp(np.arange(POINTS) / POINTS * n, np.arange(n + 1), np.r_[row, row[0]])


def in_step(y, count, references):
    """The loop, begun at the crank angle where it runs in step with the reference cycles."""
    alike = [turn_between(r, one_cycle(y, count)) for r in references]
    turn = int(np.sum(alike, 0).argmax())
    return np.roll(y, -int(round(turn / POINTS * len(y) / count))), [a[turn] for a in alike]


def build(x, log=print):
    """All loops: list of (name, rpm, cycles, samples at 44100 Hz)."""
    pulls = [Pull(x, *p) for p in PULLS]
    line_up(pulls, [p[:2] for p in PULLS].index(FIRST))
    out, cycle = [], {}

    def keep(name, rpm, runs, seconds, near=(), run=(4, 9)):
        y, count = loop([calm(r) for r in runs], seconds, run=run)
        fit = []
        if near:
            y, fit = in_step(y, count, [cycle[n] for n in near])
        cycle[name, rpm] = one_cycle(y, count)
        z = tone(high_pass(np.concatenate([y, y, y]), 45), SHIELD)[len(y):2 * len(y)]
        out.append((f"{name} {rpm}", rpm, count, z / np.sqrt((z ** 2).mean())))
        log(f"  {name} {rpm} rpm: {sum(len(r) for r in runs)} real cycles from {len(runs)} stretches"
            + "".join(f", {f:.2f} like {n[0]} {n[1]}" for n, f in zip(near, fit)))

    for rpm, width, least, seconds in LOAD:
        runs = [r for p in pulls if p.fit > 0.6 for r in p.near(rpm, width)]
        keep("load", rpm, [r for r in runs if brightness(r) > least], seconds)
    gentle = Pull(x, *GENTLE[:4], window=0.16, steepest=6000, spread=(0.83, 1.14), guide=True)
    for rpm, near in ((1850, 2350), (1400, 1850)):
        keep("load", rpm, gentle.near(rpm, 0.135), 1.7, [("load", near)])
    coasting = [Pull(x, a, b, r0, r1, window=0.16, steepest=6000, guide=True) for a, b, r0, r1, _, _ in COASTING]
    # each one turned to suit the loop under load at its speed, and the one before it in this row
    before = []
    for rpm, near, which, width in ((3100, 2900, (0, 1), 0.12), (3900, 3600, (0, 1, 5), 0.11), (4750, 4400, (2, 3, 4), 0.07),
                                    (2400, 2350, (0,), 0.15), (1850, 1850, (0,), 0.17), (1450, 1400, (0, 6), 0.2)):
        if rpm == 2400:
            before = [("lift", 3100)]
        near, runs = [("load", near)] + before, []
        for i in which:
            for rows in coasting[i].near(rpm, width):  # each stretch turned to the common angle by itself
                turned, _ = in_step(rows.reshape(-1), len(rows), [cycle[n] for n in near])
                runs.append(turned.reshape(rows.shape)[:-1])
        keep("lift", rpm, runs, 1.5, near, run=(3, 6))
        before = [("lift", rpm)]
    keep("lift", 950, Pull(x, *IDLE[:4], window=0.16, steepest=6000, guide=True).near(950, 0.05), 2.6, before)
    return out
