"""Periodic shader data for Wilds/Water Natural. Run with numpy + Pillow."""
from pathlib import Path
import numpy as np
from PIL import Image

size = 512
rng = np.random.default_rng(9482)
y, x = np.indices((size, size)) / size
fy, fx = np.fft.fftfreq(size) * size, np.fft.rfftfreq(size) * size


def band(center, spread=0.55, stretch=1.0):
    # Circular boundary conditions and a band-limited spectrum for smooth mip levels.
    k = np.hypot(fy[:, None] * stretch, fx[None, :])
    spectrum = np.fft.rfft2(rng.normal(size=x.shape))
    h = np.fft.irfft2(spectrum * np.exp(-0.5 * ((k / center - 1) / spread)**2))
    return h / h.std()


def cells(u, v, n):
    # Difference between nearest two distances highlights the walls of bubbles.
    seeds = rng.random((n, n, 2))
    a, b = np.floor(u * n).astype(int), np.floor(v * n).astype(int)
    first, second = np.full(x.shape, 9.), np.full(x.shape, 9.)
    for i in range(-1, 2):
        for j in range(-1, 2):
            offset = seeds[(b + j) % n, (a + i) % n]
            d = np.hypot(u * n - a - i - offset[..., 0], v * n - b - j - offset[..., 1])
            second = np.minimum(second, np.maximum(first, d))
            first = np.minimum(first, d)
    return np.exp(-6.5 * (second - first))


# RG = derivatives of one continuous height field, B = filament coverage, A = breakup.
height = band(6, stretch=0.54) + 0.35 * band(15, stretch=0.72) + 0.10 * band(38)
slopes = [np.roll(height, 1, axis) - np.roll(height, -1, axis) for axis in (1, 0)]
norm = max(s.std() for s in slopes)
u, v = [p + 0.013 * band(4) + 0.002 * band(19) for p in (x, y)]
noise = 0.5 + 0.16 * band(3) + 0.08 * band(11) + 0.04 * band(42)
lace = cells(u, v, 13) + 0.55 * cells(u, v, 32) * np.clip(2 * noise, 0, 1)
data = np.stack([0.5 + s * (0.16 / norm) for s in slopes] + [lace, noise], axis=-1)
path = Path(__file__).resolve().parents[1] / 'Assets/Art/Water/Water_Fields.png'
Image.fromarray(np.round(np.clip(data, 0, 1) * 255).astype('uint8')).save(path)
