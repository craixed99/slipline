"""Small sound tools shared by the builders. Everything is mono at 44100 Hz."""
import numpy as np
from scipy.signal import butter, sosfilt

RATE = 44100


def high_pass(x, hz, order=2):
    return sosfilt(butter(order, hz / (RATE / 2), "high", output="sos"), x)


def low_pass(x, hz, order=2):
    return sosfilt(butter(order, hz / (RATE / 2), "low", output="sos"), x)


def tone(x, points):
    """Equaliser through (Hz, dB) points. Minimum phase, so that a hard start stays hard."""
    n = 1 << int(np.ceil(np.log2(len(x) + 4096)))
    f = np.maximum(np.fft.rfftfreq(n, 1 / RATE), 1)
    gain = np.log(10 ** (np.interp(np.log2(f), [np.log2(p[0]) for p in points], [p[1] for p in points]) / 20))
    cepstrum = np.fft.ifft(np.r_[gain, gain[-2:0:-1]]).real
    fold = np.zeros(n)
    fold[0] = fold[n // 2] = 1
    fold[1:n // 2] = 2
    return np.fft.ifft(np.fft.fft(x, n) * np.exp(np.fft.fft(cepstrum * fold))).real[:len(x)]


def drive(x, amount):
    """Overdrive: brings the body of a sound up under its peaks."""
    return np.tanh(amount * x) / np.tanh(amount)


def fade_out(x, start, end):
    t = np.arange(len(x)) / RATE
    return x * np.cos(np.clip((t - start) / (end - start), 0, 1) * np.pi / 2) ** 2


def full(x, peak=1.0):
    return x / np.abs(x).max() * peak
