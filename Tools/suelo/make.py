"""Ground textures and grass atlas of Island_Extension (CC0 sources, see Assets/Art/Imported/CREDITS.md).

  python3 -I Tools/suelo/make.py ASSETS_DESCARGADOS_REVISION/SUELO_CC0 "$PWD"

- forrest_ground_01 / 03: AO multiplied in, large light and dark areas evened out (less visible repeat), graded darker.
- AlpineGrassAtlas.png: GrassAtlas.png (blades and stalks stay where they are, so the Tuft_* meshes use it as it is), less
  yellow, plus four far cards drawn from the Tuft_* meshes in the empty band y = 420..538. The card rectangles are repeated in
  Assets/Editor/AlpineGround.cs.
"""
import os, re, sys, site
sys.path.append(site.getusersitepackages()); sys.path.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "abetos"))
import numpy as np
from PIL import Image
from rast import raster

SRC, PROJ = sys.argv[1], sys.argv[2]
TERRAIN = PROJ + "/Assets/Art/Imported/CC0/Terrain/"
LUMA = np.array([0.2126, 0.7152, 0.0722])

def lin(c): return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
def srgb(c): c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * c ** (1 / 2.4) - 0.055)
def load(p, mode): return np.asarray(Image.open(p).convert(mode), np.float64) / 255.0

def blur_wrap(a, sigma):
    f = np.fft.fftfreq(a.shape[0]); g = np.exp(-2 * (np.pi * sigma) ** 2 * f ** 2)
    return np.fft.ifft2(np.fft.fft2(a) * g[:, None] * g[None, :]).real

def ground(name, target, even, contrast):
    c = lin(load(f"{SRC}/{name}_diff_1k.jpg", "RGB")) * (0.35 + 0.65 * load(f"{SRC}/{name}_ao_1k.jpg", "L"))[..., None]
    l = c @ LUMA
    c *= ((l.mean() / blur_wrap(l, 70)) ** even)[..., None]
    l = c @ LUMA
    c *= ((l / l.mean()) ** (contrast - 1))[..., None]
    c *= lin(np.array(target) / 255.0) / c.mean((0, 1))
    out = (srgb(c) * 255 + 0.5).astype(np.uint8)
    Image.fromarray(out).save(TERRAIN + name + "_diff.jpg", quality=95, subsampling=0)
    print(name, out.mean((0, 1)).round(1), "luma lin p5/50/95", np.percentile(lin(out / 255.0) @ LUMA, [5, 50, 95]).round(3))

ground("forrest_ground_01", (84, 78, 52), 0.7, 1.15)
ground("forrest_ground_03", (78, 61, 45), 0.7, 1.10)
with open(f"{SRC}/forrest_ground_01_nor_gl_1k.jpg", "rb") as f: data = f.read()
with open(TERRAIN + "forrest_ground_01_nor.jpg", "wb") as f: f.write(data)

# ---- grass atlas
def tuft(name):
    """Positions, uv, vertex AO and triangles of a mesh .asset (one stream: pos3, normal3, colour4, uv2, all floats)."""
    s = open(f"{PROJ}/Assets/Art/Generated/Floor/{name}.asset").read()
    n = int(re.search(r"m_VertexCount: (\d+)", s).group(1))
    v = np.frombuffer(bytes.fromhex(re.search(r"_typelessdata: ([0-9a-f]+)", s).group(1)), np.float32).reshape(n, 12).astype(float)
    t = np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([0-9a-f]+)", s).group(1)), np.uint16).reshape(-1, 3).astype(int)
    return v[:, :3], v[:, 10:12], t

atlas = load(PROJ + "/Assets/Art/Imported/CC0/Foliage/GrassAtlas.png", "RGBA")
rgb = lin(atlas[..., :3]); l = (rgb @ LUMA)[..., None]
rgb = l + (rgb - l) * 0.72                                        # dull olive and pale straw instead of yellow-green
rows = np.arange(1024) < 330                                      # the two green blades: a little cooler
rgb[rows] *= np.array([0.90, 1.05, 1.25])
atlas[..., :3] = srgb(rgb)

TOP, BOTTOM, WIDTH, STEP, LEFT, SS = 420, 538, 244, 254, 8, 4
CARDS = [("Tuft_GrassOlive", 0, 0.52, 0.52), ("Tuft_GrassOlive", 90, 0.52, 0.52), ("Tuft_GrassDry", 0, 0.53, 0.635), ("Tuft_GrassDry", 90, 0.53, 0.635)]
assert atlas[TOP - 4:BOTTOM + 4, :, 3].max() < 0.1, "the band is not empty"
for i, (name, yaw, half, height) in enumerate(CARDS):
    p, uv, t = tuft(name); a = np.radians(yaw)
    W, H = WIDTH * SS, (BOTTOM - TOP) * SS
    x = p[:, 0] * np.cos(a) + p[:, 2] * np.sin(a); d = -p[:, 0] * np.sin(a) + p[:, 2] * np.cos(a)
    xy = np.stack([(x + half) / (2 * half) * W, (1 - p[:, 1] / height) * H], -1)
    tuv = uv.copy(); tuv[:, 1] = 1 - tuv[:, 1]
    c, _ = raster(W, H, xy[t], d[t], tuv[t], atlas[..., :3], atlas[..., 3])
    c = c.reshape(BOTTOM - TOP, SS, WIDTH, SS, 4); al = c[..., 3].mean((1, 3))
    col = (c[..., :3] * c[..., 3:4]).sum((1, 3)) / np.maximum(c[..., 3].sum((1, 3)), 1e-6)[..., None]
    x0 = LEFT + i * STEP
    atlas[TOP:BOTTOM, x0:x0 + WIDTH, :3] = col; atlas[TOP:BOTTOM, x0:x0 + WIDTH, 3] = al
    print(name, yaw, "coverage", (al > 0.42).mean().round(3))

def bleed(a):
    w = (a[..., 3] > 0.15).astype(float); levels = [(a[..., :3] * w[..., None], w)]
    while levels[-1][1].shape[0] > 1:
        c, ww = levels[-1]; n = c.shape[0] // 2
        levels.append((c.reshape(n, 2, n, 2, 3).sum((1, 3)), ww.reshape(n, 2, n, 2).sum((1, 3))))
    fill = levels[-1][0] / levels[-1][1][..., None]
    for c, ww in reversed(levels[:-1]):
        fill = np.where(ww[..., None] > 0, c / np.maximum(ww, 1e-9)[..., None], fill.repeat(2, 0).repeat(2, 1))
    a[..., :3] = np.where(w[..., None] > 0, a[..., :3], fill)
    return a
Image.fromarray((np.clip(bleed(atlas), 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(PROJ + "/Assets/Art/Imported/Alpine/Grass/AlpineGrassAtlas.png")
