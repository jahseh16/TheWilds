"""Alpine spruces for mobile: a 1024 atlas and the LOD meshes of three trees, made from CC0 scans.

Source (CC0, Poly Haven, Rico Cilliers / Rob Tuytel): "Fir Sapling Medium" twig textures
(twigs_diff / twigs_alpha, 1K) and the fir bark already in the project (Fir Tree 01).
  https://polyhaven.com/a/fir_sapling_medium

usage: python3 -I make.py <download dir with textures/med_twigs_{diff.jpg,alpha.png}> <project dir> <out dir> [preview dir]
The out dir gets one .mesh file per tree and LOD (read by Assets/Editor/AlpineSpruce.cs) and nothing else of the
project is written except Assets/Art/Imported/Alpine/Spruce/Abeto_Atlas.png.
"""
import sys, os, site
sys.path.append(site.getusersitepackages())
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
from PIL import Image, ImageDraw
from rast import raster, load_tex

DL, PROJ, OUT = sys.argv[1:4]
PREVIEW = sys.argv[4] if len(sys.argv) > 4 else None
ATLAS = 1024
# atlas cells in pixels (x0, y0, x1, y1), top-left origin
BOUGHS = [(0, 0, 512, 256), (512, 0, 1024, 256), (0, 256, 512, 512)]
APEX = (512, 256, 768, 512)
BARK = (772, 260, 892, 508)
IMPOSTOR = [(2, 516, 339, 1022), (343, 516, 680, 1022), (684, 516, 1021, 1022)]

# ---------------------------------------------------------------- twig sprites
# boxes of the seven sprigs of the twig atlas, in units of a 700 px preview of it
BOXES = [(130, 32, 302, 220), (372, 66, 416, 164), (268, 200, 324, 268), (342, 178, 442, 282),
         (454, 26, 658, 260), (210, 278, 452, 548), (440, 314, 672, 586)]

def sprites():
    diff = Image.open(DL + "/textures/med_twigs_diff.jpg").convert("RGB")
    al = np.asarray(Image.open(DL + "/textures/med_twigs_alpha.png")).astype(np.float64)
    if al.ndim == 3: al = al[..., 0]
    al = Image.fromarray((al / al.max() * 255).astype(np.uint8))
    rgba = diff.convert("RGBA"); rgba.putalpha(al)
    k = diff.width / 700.0
    out = []
    for b in BOXES:
        s = rgba.crop(tuple(int(v * k) for v in b))
        a = np.asarray(s)[..., 3] > 100
        ys, xs = np.nonzero(a)
        s = s.crop((xs.min(), ys.min(), xs.max() + 1, ys.max() + 1))
        a = np.asarray(s)[..., 3] > 100
        ys, xs = np.nonzero(a)
        base = (float(xs[ys > ys.max() - 6].mean()), float(ys.max()))     # where its stem was cut
        out.append((s, base, float(base[1])))                              # sprite, stem base, length
    return out

def stamp(canvas, sprite, at, ang, length, light):
    """Paste a sprig with its stem base at `at`, pointing along `ang` (radians, image axes), `length` px long."""
    s, base, ln = sprite
    k = length / ln
    rot = ang + np.pi / 2                                   # the sprite points up (-90 deg)
    c, sn = np.cos(rot), np.sin(rot)
    # output pixel q -> input p = base + R(-rot)(q - at) / k
    data = (c / k, sn / k, base[0] - (c * at[0] + sn * at[1]) / k,
            -sn / k, c / k, base[1] - (-sn * at[0] + c * at[1]) / k)
    layer = s.transform(canvas.size, Image.AFFINE, data, resample=Image.BILINEAR)
    a = np.asarray(layer).astype(np.float32)
    a[..., :3] *= light
    canvas.alpha_composite(Image.fromarray(np.clip(a, 0, 255).astype(np.uint8), "RGBA"))

def bough(spr, w, h, seed, ss=2):
    """One spruce bough seen from above: stem along +x, sprigs angled forward on both sides, pointed tip."""
    rnd = np.random.default_rng(seed)
    W, H = w * ss, h * ss
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    spine = lambda t: (W * (0.02 + 0.93 * t), H * (0.5 + 0.03 * np.sin(t * 3.0 + seed)))
    d = ImageDraw.Draw(im)
    pts = [spine(t) for t in np.linspace(0, 0.93, 30)]
    for i in range(len(pts) - 1):
        d.line([pts[i], pts[i + 1]], fill=(58, 44, 30, 255), width=max(2, int(H * 0.030 * (1 - i / 32))))
    big = [spr[0], spr[4], spr[5], spr[6]]
    # two layers: a darker under-layer of hanging shoots, then the lit upper one
    for layer, (light, step, scale) in enumerate(((0.62, 0.085, 1.05), (0.98, 0.075, 0.92))):
        t = 0.06 + 0.03 * layer
        while t < 0.84:
            taper = min(1.0, 0.55 + 1.9 * t) * (1.0 - 0.62 * t)     # widest at a third, pointed at the tip
            for side in (-1, 1):
                ang = side * np.radians(rnd.uniform(46, 70))
                ln = H * 0.60 * taper * scale * rnd.uniform(0.85, 1.12)
                sp = big[rnd.integers(len(big))]
                stamp(im, sp, spine(t + rnd.uniform(-0.02, 0.02)), ang, ln, light * rnd.uniform(0.86, 1.10) * (0.72 + 0.34 * t))
            stamp(im, spr[rnd.integers(len(spr))], spine(t), rnd.uniform(-0.3, 0.3), H * 0.34 * (1 - 0.5 * t), light * (0.75 + 0.3 * t))
            t += step
    stamp(im, spr[4], spine(0.72), 0.0, W * 0.98 - spine(0.72)[0], 1.08)
    return im.resize((w, h), Image.LANCZOS)

def apex(spr, w, h, seed, ss=2):
    rnd = np.random.default_rng(seed)
    W, H = w * ss, h * ss
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    d.line([(W / 2, H), (W / 2, H * 0.12)], fill=(58, 44, 30, 255), width=int(W * 0.018))
    y = 0.95
    while y > 0.18:
        for side in (-1, 1):
            ang = -np.pi / 2 + side * np.radians(rnd.uniform(48, 72))
            ln = W * 0.56 * y * rnd.uniform(0.85, 1.1)
            stamp(im, spr[(0, 4, 6)[rnd.integers(3)]], (W / 2, H * (y + rnd.uniform(-0.02, 0.02))), ang, ln, rnd.uniform(0.75, 1.05))
        stamp(im, spr[6], (W / 2, H * y), -np.pi / 2 + rnd.uniform(-0.25, 0.25), H * 0.2, 0.9)
        y -= 0.085
    stamp(im, spr[4], (W / 2, H * 0.30), -np.pi / 2, H * 0.29, 1.05)
    return im.resize((w, h), Image.LANCZOS)

# Picea abies is a very dark green: the scans are olive, so they are cooled and darkened here (no shader tint needed)
TINT = np.array([0.68, 0.84, 0.72])

def tinted(im, gain=1.0):
    a = np.asarray(im).astype(np.float32)
    a[..., :3] = np.clip(a[..., :3] * TINT * gain, 0, 255)
    return Image.fromarray(a.astype(np.uint8), "RGBA")

# ---------------------------------------------------------------- trees
class Mesh:
    def __init__(s): s.p, s.n, s.uv, s.c, s.t = [], [], [], [], []
    def vert(s, p, n, uv, ao, tint):
        s.p.append(p); n = np.asarray(n, float); s.n.append(n / np.linalg.norm(n))
        s.uv.append((uv[0] / ATLAS, 1.0 - uv[1] / ATLAS)); s.c.append((ao, tint, 0.0, 0.0))     # r = AO, g = tint, a = wind (none)
        return len(s.p) - 1
    def grid(s, rows):
        for i in range(len(rows) - 1):
            a, b = rows[i], rows[i + 1]
            for j in range(len(a) - 1):
                s.t += [(a[j], b[j], a[j + 1]), (a[j + 1], b[j], b[j + 1])]
    def tris(s): return len(s.t)

SPECS = [  # name, height, crown radius, whorls, branches per whorl (bottom, top), seed
    dict(name="Abeto_A", H=19.0, R=3.5, tiers=24, br=(7, 5), seed=11),     # tall, narrow
    dict(name="Abeto_B", H=14.0, R=3.2, tiers=19, br=(7, 5), seed=29),     # broad, dense
    dict(name="Abeto_C", H=8.0, R=2.1, tiers=13, br=(6, 4), seed=47),      # young
]

def radial_normal(p, up=0.55):
    d = np.array([p[0], 0.0, p[2]]); l = np.linalg.norm(d)
    d = d / l if l > 1e-4 else np.array([0.0, 0.0, 1.0])
    return d + np.array([0.0, up, 0.0])

def trunk(m, H, sides, rings, top=0.93):
    r0 = H * 0.017
    x0, y0, x1, y1 = BARK
    ys = np.linspace(0.0, H * top, rings + 1)
    for i in range(rings):
        seg = []
        for k, y in enumerate((ys[i], ys[i + 1])):
            r = r0 * max(0.0, 1 - y / H) ** 0.85 + 0.025
            if y <= 0.0: r *= 1.35                                          # root flare
            row = []
            for j in range(sides + 1):
                a = 2 * np.pi * j / sides
                nrm = (np.cos(a), 0.15, np.sin(a))
                p = (np.cos(a) * r, y - (0.25 if y <= 0.0 else 0.0), np.sin(a) * r)
                row.append(m.vert(p, nrm, (x0 + (x1 - x0) * j / sides, y1 if k == 0 else y0), 0.72, 0.5))
            seg.append(row)
        m.grid(seg)

def tree(spec, lod):
    rnd = np.random.default_rng(spec["seed"])
    H, R = spec["H"], spec["R"]
    m = Mesh()
    trunk(m, H, 7 if lod == 0 else 4, 7 if lod == 0 else 2)
    h0 = H * 0.055                                   # the skirt almost touches the ground
    htop = H * 0.90
    tiers = spec["tiers"] if lod == 0 else max(7, int(round(spec["tiers"] * 0.5)))
    for i in range(tiers):
        f = i / tiers
        y = h0 + (htop - h0) * (i / (tiers - 0.3)) + H * 0.035
        t = (y - h0) / (H - h0)
        radius = R * max(0.0, 1 - t) ** 0.82 + H * 0.022
        if i == 0: radius *= 0.86
        n = int(round(spec["br"][0] + (spec["br"][1] - spec["br"][0]) * f))
        if lod: n = max(4, n - 2)
        base = i * 2.39996 + rnd.uniform(-0.3, 0.3)
        for b in range(n):
            a = base + 2 * np.pi * b / n + rnd.uniform(-0.22, 0.22)
            L = radius * rnd.uniform(0.84, 1.14)
            W = L * (0.70 if lod == 0 else 0.95) + 0.25
            yb = y + rnd.uniform(-0.45, 0.45) * (htop - h0) / tiers
            droop = 0.50 * (1 - t) + 0.02 - 0.30 * max(0.0, t - 0.6) / 0.4    # sag below, reach up near the top
            lift = 0.20 * (1 - t)                                           # the tips turn up again
            d = np.array([np.cos(a), 0, np.sin(a)]); side = np.array([-np.sin(a), 0, np.cos(a)])
            cell = BOUGHS[rnd.integers(len(BOUGHS))]
            x0, y0, x1, y1 = cell
            tint = rnd.uniform(0, 1)
            shade = 0.80 + 0.20 * min(1.0, t * 2.0)
            roll = rnd.uniform(-0.22, 0.22)
            us = (0.0, 0.55, 1.0)
            ws = (-1.0, 0.0, 1.0) if lod == 0 else (-1.0, 1.0)
            rows = []
            for u in us:
                row = []
                for w in ws:
                    p = d * (L * u) + side * (w * W * 0.5)
                    p = p + np.array([0, yb + L * (-droop * u + lift * u ** 3) - abs(w) * W * 0.16 + w * roll * W * 0.5, 0])
                    ao = (0.50 + 0.50 * u ** 0.6) * shade
                    nrm = radial_normal(p, 0.60 + 0.5 * t) + side * (w * 0.35)
                    row.append(m.vert(tuple(p), nrm, (x0 + 1 + (x1 - x0 - 2) * u, y0 + 1 + (y1 - y0 - 2) * (0.5 + 0.5 * w)), ao, tint))
                rows.append(row)
            m.grid(rows)
        # short hanging sprays close to the trunk: no bare pole seen through the crown
        if lod == 0:
            for b in range(3):
                a = base + 2.1 * b + 1.0
                d = np.array([np.cos(a), 0, np.sin(a)])
                L = radius * 0.55 + 0.15
                x0, y0, x1, y1 = BOUGHS[rnd.integers(len(BOUGHS))]
                rows = []
                for v, w in ((0.0, -1.0), (1.0, 1.0)):
                    row = []
                    for u in (0.0, 1.0):
                        p = d * (L * u) + np.array([0, y + 0.25 * L * (0.5 - v) * 2 - 0.45 * L * u, 0])
                        row.append(m.vert(tuple(p), radial_normal(p, 0.4), (x0 + 1 + (x1 - x0 - 2) * u, y0 + 1 + (y1 - y0 - 2) * v), 0.45 + 0.25 * u, rnd.uniform(0, 1)))
                    rows.append(row)
                m.grid(rows)
    # the leader
    x0, y0, x1, y1 = APEX
    th = H * 0.19; hw = th * 0.36
    for a in ((0.0, np.pi / 2) if lod else (0.0, np.pi / 3, 2 * np.pi / 3)):
        d = np.array([np.cos(a), 0, np.sin(a)])
        rows = []
        for v in (1.0, 0.0):
            row = []
            for u in (0.0, 1.0):
                p = d * ((u - 0.5) * 2 * hw) + np.array([0, H - th * v, 0])
                row.append(m.vert(tuple(p), radial_normal(p, 0.9), (x0 + 1 + (x1 - x0 - 2) * u, y0 + 1 + (y1 - y0 - 2) * v), 0.95, 0.6))
            rows.append(row)
        m.grid(rows)
    return m

def impostor(spec, cell, half_width, m=None, shrink=1.0):
    """Three crossed quads showing a picture of the tree: all of LOD2, and (narrower) the filled core of LOD1."""
    m = m or Mesh(); H = spec["H"]
    x0, y0, x1, y1 = cell
    for a in (0.0, np.pi / 3, 2 * np.pi / 3):
        d = np.array([np.cos(a), 0, np.sin(a)])
        rows = []
        for v in (1.0, 0.45, 0.0):
            row = []
            for u in (0.0, 0.5, 1.0):
                p = d * ((u - 0.5) * 2 * half_width * shrink) + np.array([0, -0.25 + (H + 0.35) * (1 - v), 0])
                nrm = d * ((u - 0.5) * 1.8) + np.array([-d[2], 0, d[0]]) * 0.35 + np.array([0, 0.7, 0])
                row.append(m.vert(tuple(p), nrm, (x0 + (x1 - x0) * u, y0 + (y1 - y0) * v), 0.96, 0.5))
            rows.append(row)
        m.grid(rows)
    return m

# ---------------------------------------------------------------- pictures of the meshes
def draw(m, atlas, W, H, box, yaw=0.0, lit=None, canvas=None, zbuf=None, pitch=0.0):
    """Orthographic picture of a mesh: box = (xmin, xmax, ymin, ymax) in metres. lit: light direction, or None = unlit albedo x AO."""
    P = np.array(m.p); N = np.array(m.n); UV = np.array(m.uv).copy(); UV[:, 1] = 1 - UV[:, 1]
    C = np.array(m.c); I = np.array(m.t)
    c, s = np.cos(yaw), np.sin(yaw)
    x = P[:, 0] * c - P[:, 2] * s; z = P[:, 0] * s + P[:, 2] * c; y = P[:, 1]
    y, z = y * np.cos(pitch) - z * np.sin(pitch), y * np.sin(pitch) + z * np.cos(pitch)
    X = (x - box[0]) / (box[1] - box[0]) * W; Y = (box[3] - y) / (box[3] - box[2]) * H
    shade = C[:, 0:1] * np.ones((1, 3))
    if lit is not None:
        nx = N[:, 0] * c - N[:, 2] * s; nz = N[:, 0] * s + N[:, 2] * c
        ndl = np.clip((nx * lit[0] + N[:, 1] * lit[1] + nz * lit[2]) * 0.6 + 0.4, 0, 1)
        shade = shade * (ndl[:, None] * np.array([1.15, 1.08, 0.95]) + np.array([0.30, 0.36, 0.46]))
    rgb = atlas[..., :3]; al = atlas[..., 3]
    return raster(W, H, np.stack([X, Y], 1)[I], z[I], UV[I], rgb, al, canvas, zbuf, vshade=shade[I])

def bleed(a):
    """Fills the colour of transparent texels from the nearest opaque ones (no pale fringes in the small mips)."""
    rgb = a[..., :3].astype(np.float64); w = (a[..., 3] > 40).astype(np.float64)
    levels = [(rgb * w[..., None], w)]
    while levels[-1][1].shape[0] > 1:
        c, ww = levels[-1]; n = c.shape[0] // 2
        levels.append((c.reshape(n, 2, n, 2, 3).sum((1, 3)), ww.reshape(n, 2, n, 2).sum((1, 3))))
    fill = levels[-1][0] / np.maximum(levels[-1][1], 1e-9)[..., None]
    for c, ww in reversed(levels[:-1]):
        fill = fill.repeat(2, 0).repeat(2, 1)
        have = ww > 0
        fill = np.where(have[..., None], c / np.maximum(ww, 1e-9)[..., None], fill)
    out = a.copy(); out[..., :3] = np.where(w[..., None] > 0, rgb, fill).astype(np.uint8)
    return out

def write_mesh(path, m):
    with open(path, "wb") as f:
        np.array([len(m.p), len(m.t) * 3], np.int32).tofile(f)
        for arr in (m.p, m.n, m.uv, m.c): np.asarray(arr, np.float32).tofile(f)
        np.asarray(m.t, np.int32).tofile(f)

def main():
    os.makedirs(OUT, exist_ok=True)
    spr = sprites()
    atlas = Image.new("RGBA", (ATLAS, ATLAS), (0, 0, 0, 0))
    for i, c in enumerate(BOUGHS):
        atlas.paste(tinted(bough(spr, c[2] - c[0], c[3] - c[1], 3 + i * 5)), c[:2])
    atlas.paste(tinted(apex(spr, APEX[2] - APEX[0], APEX[3] - APEX[1], 9), 0.80), APEX[:2])
    bark = Image.open(PROJ + "/Assets/Art/Imported/CC0/Trees/spruce_bark_diff.jpg").convert("RGB")
    bark = np.asarray(bark.resize((BARK[2] - BARK[0] + 8, BARK[3] - BARK[1] + 8), Image.LANCZOS)).astype(np.float64) * [0.66, 0.62, 0.60]
    atlas.paste(Image.fromarray(np.clip(bark, 0, 255).astype(np.uint8)).convert("RGBA"), (BARK[0] - 4, BARK[1] - 4))

    a = np.asarray(atlas).astype(np.float64) / 255.0
    report = []
    meshes = {}
    for i, spec in enumerate(SPECS):
        l0, l1 = tree(spec, 0), tree(spec, 1)
        P = np.array(l0.p)
        half = float(np.hypot(P[:, 0], P[:, 2]).max()) * 0.97
        cell = IMPOSTOR[i]
        cw, ch = cell[2] - cell[0], cell[3] - cell[1]
        col, _ = draw(l0, a, cw * 2, ch * 2, (-half, half, -0.25, spec["H"] + 0.1))
        c = col.reshape(ch, 2, cw, 2, 4)
        al = c[..., 3].mean((1, 3))
        rgb = (c[..., :3] * c[..., 3:4]).sum((1, 3)) / np.maximum(c[..., 3].sum((1, 3)), 1e-6)[..., None]
        pic = np.dstack([rgb, np.clip(al * 1.35, 0, 1)])
        atlas.paste(Image.fromarray((np.clip(pic, 0, 1) * 255).astype(np.uint8), "RGBA"), cell[:2])
        l2 = impostor(spec, cell, half)
        impostor(spec, cell, half, l1, 0.86)
        meshes[spec["name"]] = (l0, l1, l2)
        for lod, m in enumerate((l0, l1, l2)):
            write_mesh(f"{OUT}/{spec['name']}_LOD{lod}.mesh", m)
        report.append(f"{spec['name']}: H {spec['H']} m, crown radius {half:.1f} m, triangles {l0.tris()} / {l1.tris()} / {l2.tris()}")

    final = bleed(np.asarray(atlas))
    os.makedirs(PROJ + "/Assets/Art/Imported/Alpine/Spruce", exist_ok=True)
    Image.fromarray(final, "RGBA").save(PROJ + "/Assets/Art/Imported/Alpine/Spruce/Abeto_Atlas.png")
    print("\n".join(report))

    if PREVIEW:
        a = final.astype(np.float64) / 255.0
        sky = np.array([0.72, 0.80, 0.90])
        def flat(col):
            c = col.copy(); c[..., :3] = col[..., :3] * col[..., 3:4] + sky * (1 - col[..., 3:4]); c[..., 3] = 1
            return Image.fromarray((np.clip(c, 0, 1) * 255).astype(np.uint8), "RGBA").resize((col.shape[1] // 2, col.shape[0] // 2), Image.LANCZOS)
        light = np.array([0.5, 0.7, 0.5]); light /= np.linalg.norm(light)
        sheet = Image.new("RGBA", (1500, 600 * 3), (184, 204, 230, 255))
        for i, spec in enumerate(SPECS):
            for lod, m in enumerate(meshes[spec["name"]]):
                col, _ = draw(m, a, 1000, 1200, (-8.3, 8.3, -0.5, 19.4), yaw=0.3, lit=light)
                sheet.paste(flat(col), (lod * 500, i * 600))
        sheet.save(PREVIEW + "/trees.png")
        Image.fromarray(final, "RGBA").save(PREVIEW + "/atlas.png")

main()
