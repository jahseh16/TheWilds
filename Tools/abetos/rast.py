import sys, site; sys.path.append(site.getusersitepackages())
import json, sys, numpy as np
from PIL import Image

class GLTF:
    def __init__(s, path):
        import os
        s.g = json.load(open(path)); s.bin = open(os.path.join(os.path.dirname(path), s.g["buffers"][0]["uri"]), "rb").read()
    def acc(s, i):
        a = s.g["accessors"][i]; v = s.g["bufferViews"][a["bufferView"]]
        dt = {5126: np.float32, 5123: np.uint16, 5125: np.uint32, 5121: np.uint8}[a["componentType"]]
        n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}[a["type"]]
        off = v.get("byteOffset", 0) + a.get("byteOffset", 0); stride = v.get("byteStride", 0)
        item = n * dt().itemsize
        if stride and stride != item:
            raw = np.frombuffer(s.bin, np.uint8, stride * (a["count"] - 1) + item, off)
            idx = np.arange(a["count"])[:, None] * stride + np.arange(item)
            return np.frombuffer(raw[idx].tobytes(), dt).reshape(a["count"], n)
        return np.frombuffer(s.bin, dt, a["count"] * n, off).reshape(a["count"], n)
    def prim(s, mesh, i):
        p = s.g["meshes"][mesh]["primitives"][i]
        return (s.acc(p["attributes"]["POSITION"]).astype(np.float64), s.acc(p["attributes"]["TEXCOORD_0"]).astype(np.float64),
                s.acc(p["indices"]).astype(np.int64).reshape(-1, 3), s.g["materials"][p["material"]]["name"])

def raster(W, H, XY, depth, UV, tex, alpha, color=None, zbuf=None, shade=None, vshade=None):
    """XY (n,3,2) pixel coords, depth (n,3) larger = nearer, UV (n,3,2); tex HxWx3 float, alpha HxW float or None."""
    if color is None: color = np.zeros((H, W, 4)); zbuf = np.full((H, W), -1e18)
    th, tw = tex.shape[:2]
    lo = np.floor(XY.min(1) - 0.5).astype(int); hi = np.ceil(XY.max(1) - 0.5).astype(int)
    lo = np.maximum(lo, 0); hi = np.minimum(hi, [W - 1, H - 1])
    size = hi - lo + 1
    ok = (size[:, 0] > 0) & (size[:, 1] > 0)
    big = np.where(ok, size.max(1), 0)
    for s0, s1 in [(1, 4), (5, 8), (9, 16), (17, 32), (33, 64), (65, 128), (129, 256), (257, 512), (513, 2048)]:
        ids = np.nonzero((big >= s0) & (big <= s1))[0]
        if not len(ids): continue
        oy, ox = np.mgrid[0:s1, 0:s1]; ox = ox.ravel(); oy = oy.ravel()
        step = max(1, 4_000_000 // len(ox))
        for c in range(0, len(ids), step):
            t = ids[c:c + step]
            px = lo[t, 0][:, None] + ox[None, :]; py = lo[t, 1][:, None] + oy[None, :]
            A, B, C = XY[t, 0], XY[t, 1], XY[t, 2]
            den = (B[:, 1] - C[:, 1]) * (A[:, 0] - C[:, 0]) + (C[:, 0] - B[:, 0]) * (A[:, 1] - C[:, 1])
            den = np.where(np.abs(den) < 1e-12, 1e-12, den)[:, None]
            qx = px + 0.5 - C[:, 0:1]; qy = py + 0.5 - C[:, 1:2]
            a = ((B[:, 1:2] - C[:, 1:2]) * qx + (C[:, 0:1] - B[:, 0:1]) * qy) / den
            b = ((C[:, 1:2] - A[:, 1:2]) * qx + (A[:, 0:1] - C[:, 0:1]) * qy) / den
            g = 1 - a - b
            m = (a >= -1e-6) & (b >= -1e-6) & (g >= -1e-6) & (px < W) & (py < H) & (px <= hi[t, 0][:, None]) & (py <= hi[t, 1][:, None])
            ti, pi = np.nonzero(m)
            if not len(ti): continue
            wa, wb, wg = a[ti, pi], b[ti, pi], g[ti, pi]; T = t[ti]
            u = wa * UV[T, 0, 0] + wb * UV[T, 1, 0] + wg * UV[T, 2, 0]
            v = wa * UV[T, 0, 1] + wb * UV[T, 1, 1] + wg * UV[T, 2, 1]
            ix = np.mod((u * tw).astype(int), tw); iy = np.mod((v * th).astype(int), th)
            keep = np.ones(len(T), bool) if alpha is None else alpha[iy, ix] > 0.45
            d = wa * depth[T, 0] + wb * depth[T, 1] + wg * depth[T, 2]
            x = px[ti, pi]; y = py[ti, pi]
            x, y, d, ix, iy, T = x[keep], y[keep], d[keep], ix[keep], iy[keep], T[keep]
            vs = None if vshade is None else (wa[keep, None] * vshade[T, 0] + wb[keep, None] * vshade[T, 1] + wg[keep, None] * vshade[T, 2])
            order = np.argsort(d, kind="stable")
            x, y, d, ix, iy, T = x[order], y[order], d[order], ix[order], iy[order], T[order]
            if vs is not None: vs = vs[order]
            front = d > zbuf[y, x]
            x, y, d, ix, iy, T = x[front], y[front], d[front], ix[front], iy[front], T[front]
            if vs is not None: vs = vs[front]
            zbuf[y, x] = d
            col = tex[iy, ix]
            if shade is not None: col = col * shade[T][:, None]
            if vs is not None: col = col * vs
            color[y, x, :3] = col; color[y, x, 3] = 1.0
    return color, zbuf

def load_tex(diff, alpha=None):
    t = np.asarray(Image.open(diff).convert("RGB"), np.float64) / 255.0
    a = None
    if alpha:
        im = np.asarray(Image.open(alpha))
        if im.ndim == 3: im = im[..., 0]
        a = im.astype(np.float64) / (65535.0 if im.max() > 255 else 255.0)
    return t, a

def save(color, path, ss=1):
    H, W = color.shape[:2]
    if ss > 1:
        c = color.reshape(H // ss, ss, W // ss, ss, 4)
        a = c[..., 3].mean((1, 3))
        rgb = (c[..., :3] * c[..., 3:4]).sum((1, 3)) / np.maximum(c[..., 3].sum((1, 3)), 1e-6)[..., None]
        color = np.dstack([rgb, a])
    Image.fromarray((np.clip(color, 0, 1) * 255 + 0.5).astype(np.uint8), "RGBA").save(path)
