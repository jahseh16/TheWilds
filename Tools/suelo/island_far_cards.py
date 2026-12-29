#!/usr/bin/env python3
"""Draws the four far grass cards of Island into the empty band y = 420..538 of CC0/Foliage/GrassAtlas.png, so the light
Tuft_Far* meshes (3 crossed quads, 6 triangles) can use Island's own grass materials and keep its colours.

Same card rectangles and method as make.py (which builds AlpineGrassAtlas for Island_Extension), without the alpine colour
change. The blades and stalks of the atlas are not touched. Run once from the project root:  python3 Tools/suelo/island_far_cards.py
"""
import os, re, sys, site
sys.path.append(site.getusersitepackages()); sys.path.append(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "abetos"))
import numpy as np
from PIL import Image
from rast import raster

PROJ = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
ATLAS = PROJ + "/Assets/Art/Imported/CC0/Foliage/GrassAtlas.png"
TOP, BOTTOM, WIDTH, STEP, LEFT, SS = 420, 538, 244, 254, 8, 4
CARDS = [("Tuft_GrassOlive", 0, 0.52, 0.52), ("Tuft_GrassOlive", 90, 0.52, 0.52), ("Tuft_GrassDry", 0, 0.53, 0.635), ("Tuft_GrassDry", 90, 0.53, 0.635)]


def tuft(name):
    """Positions, uv and triangles of a mesh .asset (one stream: pos3, normal3, colour4, uv2, all floats)."""
    s = open(f"{PROJ}/Assets/Art/Generated/Floor/{name}.asset").read()
    n = int(re.search(r"m_VertexCount: (\d+)", s).group(1))
    v = np.frombuffer(bytes.fromhex(re.search(r"_typelessdata: ([0-9a-f]+)", s).group(1)), np.float32).reshape(n, 12).astype(float)
    t = np.frombuffer(bytes.fromhex(re.search(r"m_IndexBuffer: ([0-9a-f]+)", s).group(1)), np.uint16).reshape(-1, 3).astype(int)
    return v[:, :3], v[:, 10:12], t


def bleed(a):
    """Colour of the opaque texels spread under the transparent ones, so the smaller mips do not darken the card edges."""
    w = (a[..., 3] > 0.15).astype(float); levels = [(a[..., :3] * w[..., None], w)]
    while levels[-1][1].shape[0] > 1:
        c, ww = levels[-1]; n = c.shape[0] // 2
        levels.append((c.reshape(n, 2, n, 2, 3).sum((1, 3)), ww.reshape(n, 2, n, 2).sum((1, 3))))
    fill = levels[-1][0] / levels[-1][1][..., None]
    for c, ww in reversed(levels[:-1]):
        fill = np.where(ww[..., None] > 0, c / np.maximum(ww, 1e-9)[..., None], fill.repeat(2, 0).repeat(2, 1))
    return np.where(w[..., None] > 0, a[..., :3], fill)


def main():
    atlas = np.asarray(Image.open(ATLAS).convert("RGBA"), np.float64) / 255.0
    assert atlas.shape[:2] == (1024, 1024), atlas.shape
    if atlas[TOP:BOTTOM, :, 3].max() > 0.1:
        sys.exit("The band already has cards: nothing to do.")
    source = atlas.copy()
    for i, (name, yaw, half, height) in enumerate(CARDS):
        p, uv, t = tuft(name); a = np.radians(yaw)
        W, H = WIDTH * SS, (BOTTOM - TOP) * SS
        x = p[:, 0] * np.cos(a) + p[:, 2] * np.sin(a); d = -p[:, 0] * np.sin(a) + p[:, 2] * np.cos(a)
        xy = np.stack([(x + half) / (2 * half) * W, (1 - p[:, 1] / height) * H], -1)
        tuv = uv.copy(); tuv[:, 1] = 1 - tuv[:, 1]
        c, _ = raster(W, H, xy[t], d[t], tuv[t], source[..., :3], source[..., 3])
        c = c.reshape(BOTTOM - TOP, SS, WIDTH, SS, 4); al = c[..., 3].mean((1, 3))
        col = (c[..., :3] * c[..., 3:4]).sum((1, 3)) / np.maximum(c[..., 3].sum((1, 3)), 1e-6)[..., None]
        x0 = LEFT + i * STEP
        atlas[TOP:BOTTOM, x0:x0 + WIDTH, :3] = col; atlas[TOP:BOTTOM, x0:x0 + WIDTH, 3] = al
        print(name, yaw, "coverage", (al > 0.42).mean().round(3))
    # only the card band gets new colour under its transparent texels; every other texel stays as it was
    out = source.copy()
    band = slice(TOP - 4, BOTTOM + 4)
    out[band, :, 3] = atlas[band, :, 3]
    out[band, :, :3] = bleed(atlas.copy())[band]
    Image.fromarray((np.clip(out, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(ATLAS)


if __name__ == "__main__":
    main()
