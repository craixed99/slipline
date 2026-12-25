# raised centre section: grille surround running back over the bonnet, with a crease along its edge
import numpy as np


def ss(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * t * (t * (6 * t - 15) + 10)


BX = np.array([-0.45, -0.2, 0, 0.2, 0.34, 0.45, 0.55, 0.65, 0.70, 0.73, 0.765, 0.80])
BY = np.array(
    [0.57, 0.532, 0.504, 0.477, 0.464, 0.455, 0.445, 0.424, 0.404, 0.390, 0.382, 0.380]
)  # crease on the bonnet, measured in two photos


def lamp_in(z):
    return 0.380 + 0.376 * (np.clip(z, 0.54, 0.74) - 0.580)  # inner edge of the head lamp


def _s0(a, k):
    return np.maximum(a, 0) + np.maximum(k - np.abs(a), 0) ** 3 / (6 * k * k)  # rounded corner of max(a,0)


def bulge(x, y, z):
    s = ss(z, 0.690, 0.780)
    yc = (lamp_in(z) - 0.038) * (1 - s) + np.interp(x, BX, BY) * s
    w = (
        0.074 * (1 - s)
        + np.interp(x, [-0.45, 0.1, 0.40, 0.55, 0.65, 0.72, 0.78], [0.17, 0.19, 0.185, 0.165, 0.130, 0.098, 0.078]) * s
    )
    t = np.clip(_s0(np.abs(y) - yc, np.interp(x, [0.2, 0.70], [0.034, 0.022])) / w, 0, 1)
    h = np.interp(x, [-0.55, -0.4, -0.15, 0.25, 0.55, 0.68, 0.76], [0.003, 0.005, 0.0075, 0.0115, 0.018, 0.025, 0.030])
    return h * (1 - t) ** 2.3 * ss(x, -0.70, -0.25) * ss(z, 0.40, 0.55)
