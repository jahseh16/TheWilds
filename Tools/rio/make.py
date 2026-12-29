"""Relief and base paint of the Island_Extension river: uneven widths, a wandering channel, gravel bars, spurs and a side stream.

  git show b530194:Assets/Art/Generated/IslandExtensionTerrain.asset > OLD      (relief before this tool)
  git show 7f1175a:Assets/Art/Generated/IslandExtensionTerrain.asset > PAINT    (paint before Wilds/Suelo y pasto alpino)
  git show b530194:Assets/Art/Generated/Island_Extension_RiverPath.json > PATH
  python3 -I Tools/rio/make.py OLD PAINT PATH OUT        then, in Unity: Wilds/Río y arroyo del valle (reads OUT = Library/rio)

Proportions from natural streams: riffles 5-7 widths apart at uneven intervals, pools on the outside of bends, gravel bars on
the inside (Leopold & Wolman, USGS PP 282-B). Nothing upstream of the waterfall's foot changes.
"""
import json, os, struct, sys, site
sys.path.append(site.getusersitepackages())
import numpy as np

SIZE, BASE, RANGE, ORIGIN = 700.0, -10.0, 230.0, -700.0        # terrain: 700 x 230 x 700 at (-700, -10, 0)
HR, AR = 1025, 1024                                            # heightmap and paint resolution

# ---- the design, along s = metres from the pool's lip on the old middle line
#            s    width
WIDTHS = [(0, 12.2), (58, 12.0), (84, 8.4), (126, 15.4), (176, 10.6), (214, 8.6), (262, 16.2), (296, 11.0), (338, 17.4), (384, 9.4),
          (414, 8.2), (462, 14.6), (497, 10.2), (548, 17.6), (607, 8.4), (640, 12.4), (672, 9.6), (704, 12.4), (770, 12.2)]
#            s    sideways shift of the channel (m, + = right looking downstream)
SHIFTS = [(0, 0), (52, 0), (92, 4.6), (143, -4.8), (190, 1.5), (232, 5.6), (283, -3.2), (322, 2.2), (362, -5.4), (407, 3.8), (448, 5.2),
          (506, -4.4), (541, -5.6), (588, 3.4), (623, 5.0), (661, -3.0), (700, 0), (770, 0)]
#          s    side  half length  shelf (m of gravel above the water)
BARS = [(120, +1, 21, 3.6), (268, -1, 30, 6.0), (372, +1, 17, 4.0), (470, -1, 18, 3.4), (566, +1, 32, 6.2), (652, -1, 16, 3.4)]
#          s    side  half length  reach into the water (m)
SPURS = [(150, -1, 7.5, 5.4), (314, -1, 8.0, 5.6), (446, +1, 7.0, 5.2), (528, -1, 8.0, 6.2)]
#          the stream, from its spring in the southern ravine to the river
STREAM = [(-321.5, 194), (-324.5, 205), (-318.5, 218), (-323, 232), (-334, 244), (-331.5, 258), (-341, 270), (-341.5, 283), (-332, 294),
          (-331, 305), (-335.5, 316), (-339, 323)]


# ---- helpers
def smooth(a, b, x): t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)
def lerp(a, b, t): return a + (b - a) * t

_perm = np.random.RandomState(7).permutation(256); _perm = np.r_[_perm, _perm]
_ang = np.random.RandomState(8).rand(256) * 2 * np.pi
def noise(x, z, scale, seed):
    """Gradient noise, 0..1 like Mathf.PerlinNoise."""
    x = np.asarray(x) / scale + seed; z = np.asarray(z) / scale + seed * 1.7
    i, j = np.floor(x).astype(int), np.floor(z).astype(int); u, v = x - i, z - j
    def g(a, b): k = _ang[_perm[_perm[a & 255] + (b & 255)]]; return np.cos(k) * (x - a) + np.sin(k) * (z - b)
    f = lambda t: t * t * t * (t * (t * 6 - 15) + 10)
    return np.clip(0.5 + 0.7 * lerp(lerp(g(i, j), g(i + 1, j), f(u)), lerp(g(i, j + 1), g(i + 1, j + 1), f(u)), f(v)), 0, 1)

def knots(table, s):
    """Monotone cubic (Fritsch-Carlson) through (s, value): no overshoot between two knots."""
    x, y = np.array(table, float).T; d = np.diff(y) / np.diff(x); m = np.zeros_like(y)
    for k in range(1, len(x) - 1): m[k] = 0 if d[k - 1] * d[k] <= 0 else 2 / (1 / d[k - 1] + 1 / d[k])
    k = np.clip(np.searchsorted(x, s, "right") - 1, 0, len(x) - 2); h = x[k + 1] - x[k]; t = (s - x[k]) / h
    return y[k] * (1 + 2 * t) * (1 - t) ** 2 + m[k] * h * t * (1 - t) ** 2 + y[k + 1] * t * t * (3 - 2 * t) + m[k + 1] * h * t * t * (t - 1)

def read_terrain(path):
    b = open(path, "rb").read(); heights = paint = None
    i = b.find(struct.pack("<i", HR * HR))
    while i >= 0:
        if i + 4 + HR * HR * 2 <= len(b):
            h = np.frombuffer(b, np.int16, HR * HR, i + 4).reshape(HR, HR).astype(float)
            if h.min() >= 0 and h.max() > 1000 and np.abs(np.diff(h, axis=1)).mean() < 400: heights = h / 32766 * RANGE + BASE
        i = b.find(struct.pack("<i", HR * HR), i + 1)
    for n in (AR * AR * 4, sum((AR >> k) ** 2 * 4 for k in range(11))):
        i = b.find(struct.pack("<i", n))
        while i >= 0:
            if i + 4 + n <= len(b):
                a = np.frombuffer(b, np.uint8, AR * AR * 4, i + 4).reshape(AR, AR, 4)
                if abs(np.median(a.astype(int).sum(2)) - 255) < 4: paint = a / 255.0
            i = b.find(struct.pack("<i", n), i + 1)
    assert heights is not None and paint is not None, path
    return heights, paint

def sample(h, x, z):
    fx = np.clip((np.asarray(x) - ORIGIN) / SIZE * (HR - 1), 0, HR - 1.001); fz = np.clip(np.asarray(z) / SIZE * (HR - 1), 0, HR - 1.001)
    i, j = fx.astype(int), fz.astype(int); u, v = fx - i, fz - j
    return lerp(lerp(h[j, i], h[j, i + 1], u), lerp(h[j + 1, i], h[j + 1, i + 1], u), v)

def resample(p, step):
    s = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]; t = np.arange(0, s[-1], step)
    return np.c_[np.interp(t, s, p[:, 0]), np.interp(t, s, p[:, 1])], t

def curve(points, step):
    """Centripetal Catmull-Rom through the points, evenly resampled."""
    P = np.array(points, float); P = np.vstack([2 * P[0] - P[1], P, 2 * P[-1] - P[-2]]); out = []
    for a, b, c, d in zip(P, P[1:], P[2:], P[3:]):
        t1 = np.hypot(*(b - a)) ** .5; t2 = t1 + np.hypot(*(c - b)) ** .5; t3 = t2 + np.hypot(*(d - c)) ** .5; t = np.linspace(t1, t2, 40, endpoint=False)[:, None]
        a1 = (t1 - t) / t1 * a + t / t1 * b; a2 = (t2 - t) / (t2 - t1) * b + (t - t1) / (t2 - t1) * c; a3 = (t3 - t) / (t3 - t2) * c + (t - t2) / (t3 - t2) * d
        b1 = (t2 - t) / t2 * a1 + t / t2 * a2; b2 = (t3 - t) / (t3 - t1) * a2 + (t - t1) / (t3 - t1) * a3
        out.append((t2 - t) / (t2 - t1) * b1 + (t - t1) / (t2 - t1) * b2)
    return resample(np.vstack(out + [P[-2][None]]), step)

def right(p, w=3):
    d = np.roll(p, -w, 0) - np.roll(p, w, 0); d[:w] = p[w:2 * w] - p[:w]; d[-w:] = p[-w:] - p[-2 * w:-w]
    d /= np.hypot(*d.T)[:, None]; return np.c_[d[:, 1], -d[:, 0]]

def nearest(p, rt, gx, gz, reach):
    """Per grid cell: index of the nearest sample and signed distance (+ = right); far cells get -1."""
    idx = np.full(gx.shape, -1); best = np.full(gx.shape, 1e9)
    for k in range(0, len(p), 12):                                   # blocks of samples, each against its own box of cells
        q = p[k:k + 12]; lo, hi = q.min(0) - reach, q.max(0) + reach
        x0, x1 = np.searchsorted(gx[0], [lo[0], hi[0]]); z0, z1 = np.searchsorted(gz[:, 0], [lo[1], hi[1]])
        if x0 >= x1 or z0 >= z1: continue
        X, Z = gx[z0:z1, x0:x1, None], gz[z0:z1, x0:x1, None]; d = (X - q[:, 0]) ** 2 + (Z - q[:, 1]) ** 2
        j = d.argmin(2); m = np.take_along_axis(d, j[..., None], 2)[..., 0]; b = best[z0:z1, x0:x1]; ok = m < b
        b[ok] = m[ok]; idx[z0:z1, x0:x1][ok] = (j + k)[ok]
    idx[best > reach * reach] = -1; i = np.maximum(idx, 0)
    return idx, np.where(idx >= 0, (gx - p[i, 0]) * rt[i, 0] + (gz - p[i, 1]) * rt[i, 1], 1e3), np.sqrt(best)

def bump(s, centre, half): return smooth(0, 1, 1 - np.abs(s - centre) / half)


class Design:
    STEP = 0.5
    def __init__(self, h, path):
        self.h0 = h; S = self.STEP
        old = np.c_[path["x"], path["z"]]; level = np.array(path["water"]); bed = np.array(path["bed"])
        s0 = np.r_[0, np.cumsum(np.hypot(*np.diff(old, axis=0).T))]
        self.old, self.s = resample(old, S); self.ort = right(self.old, 8)
        self.level = np.interp(self.s, s0, level); self.oldbed = np.interp(self.s, s0, bed)
        s = self.s
        self.k = smooth(58, 74, s) * (1 - smooth(708, 730, s))               # 0 where nothing changes: the fall and the mouth
        self.shift = knots(SHIFTS, s) * self.k
        self.c = self.old + self.ort * self.shift[:, None]; self.rt = right(self.c, 8)
        w = knots(WIDTHS, s); self.width = w
        self.half = {-1: w / 2, 1: w / 2}; self.shelf = {-1: np.zeros_like(s), 1: np.zeros_like(s)}
        for at, side, half, reach in BARS: self.shelf[side] = np.maximum(self.shelf[side], reach * bump(s, at, half))
        for at, side, half, reach in SPURS: self.half[side] = self.half[side] - reach * bump(s, at, half) ** 0.8
        narrow = smooth(8, 16, w)
        self.depth = lerp(0.42, 1.15, narrow)                                 # shallow riffles, deep pools
        # the stream
        self.sc, self.st = curve(STREAM, S); self.srt = right(self.sc, 4); t = self.st; n = len(t)
        # it ends where it is well inside the river
        i, d, _ = self.locate(self.c, self.rt, self.sc, 40)
        inside = np.where((i >= 0) & (np.abs(d) < np.where(d > 0, self.half[1][i], self.half[-1][i]) - 1.6))[0]
        end = inside[0]; self.sc, self.st, self.srt = self.sc[:end + 1], t[:end + 1], self.srt[:end + 1]; t = self.st; n = len(t)
        self.join = i[end]
        ground = np.minimum.reduce([sample(h, *(self.sc + self.srt * o).T) for o in (-1.5, 0, 1.5)])
        cut = lerp(0.35, 0.85, smooth(40, 75, t)); w0 = ground - cut
        w0 = np.minimum.accumulate(w0); lim = self.level[self.join]
        for _ in range(60): w0[1:-1] = (w0[:-2] + 2 * w0[1:-1] + w0[2:]) / 4
        w0 = np.minimum(w0, ground - 0.2); w0 = np.minimum.accumulate(w0)
        self.sl = lerp(np.maximum(w0, lim), lim, smooth(t[-1] - 26, t[-1] - 5, t)); self.sl = np.minimum.accumulate(self.sl)
        self.shalf = 1.25 + 0.30 * np.sin(t / 5.3 + 1) * np.sin(t / 11.7) + 0.9 * smooth(t[-1] - 13, t[-1] - 3, t)     # opens at the mouth
        fd = self.rt[self.join]; f = np.array([-fd[1], fd[0]]); e = self.sc[-1] - self.sc[-13]; e /= np.hypot(*e)
        self.angle = np.degrees(np.arccos(f @ e))

    @staticmethod
    def locate(p, rt, q, reach):
        d = np.hypot(q[:, None, 0] - p[None, :, 0], q[:, None, 1] - p[None, :, 1]); i = d.argmin(1); m = d.min(1)
        return np.where(m < reach, i, -1), ((q - p[i]) * rt[i]).sum(1), m

    def grid(self, res, centre):
        a = (np.arange(res) + (0.5 if centre else 0)) * SIZE / (res if centre else res - 1); return np.meshgrid(a + ORIGIN, a)

    def shore(self, x, z):
        """Metres outside the river's water line (< 0 in the water), sample index, side; the line is broken up by noise."""
        i, d, _ = nearest(self.c, self.rt, x, z, 34); side = np.where(d > 0, 1, -1); j = np.maximum(i, 0)
        e = np.abs(d) - np.where(side > 0, self.half[1][j], self.half[-1][j])
        e = e + self.k[j] * ((noise(x, z, 10.0, 3.3) - .5) * 2.8 + (noise(x, z, 3.6, 9.1) - .5) * 1.5)
        return np.where(i >= 0, e, 99.0), i, side

    def stream_shore(self, x, z):
        i, d, _ = nearest(self.sc, self.srt, x, z, 14); j = np.maximum(i, 0)
        e = np.abs(d) - self.shalf[j] + (noise(x, z, 2.6, 5.7) - .5) * 0.7
        t = self.sc[4] - self.sc[0]; behind = -((x - self.sc[0, 0]) * t[0] + (z - self.sc[0, 1]) * t[1]) / np.hypot(*t)      # uphill of the spring: nothing
        return np.where(i >= 0, np.where(i <= 6, np.maximum(e, behind * 2.5), e), 99.0), i

    def relief(self):
        h = self.h0.copy(); x, z = self.grid(HR, False)
        # 1. the old channel filled: straight across from bank to bank
        i, d, _ = nearest(self.old, self.ort, x, z, 34); j = np.maximum(i, 0); E = 12.5
        l = sample(self.h0, *(self.old - self.ort * E).T); r = sample(self.h0, *(self.old + self.ort * E).T)
        ker = np.hanning(25); ker /= ker.sum(); l, r = (np.convolve(np.pad(v, 12, "edge"), ker, "valid") for v in (l, r))
        across = lerp(l[j], r[j], np.clip(d / (2 * E) + .5, 0, 1)) + (noise(x, z, 7, 2.2) - .5) * 0.25
        land = np.where(i >= 0, lerp(across, h, smooth(E - 3, E + 1, np.abs(d))), h)
        # 2. the new one cut
        e, i, side = self.shore(x, z); j = np.maximum(i, 0); W = self.level[j]
        shelf = np.where(side > 0, self.shelf[1][j], self.shelf[-1][j]); other = np.where(side > 0, self.shelf[-1][j], self.shelf[1][j])
        toe = lerp(2.0, 5.0, np.clip(shelf / 5, 0, 1))                         # under water: steep bank, or the long toe of a bar
        depth = self.depth[j] * lerp(1.0, 1.25, np.clip(other / 5, 0, 1)) * (1 + (noise(x, z, 5, 6.1) - .5) * 0.35)
        bed = W - depth * smooth(0, 1, np.clip(-e / toe, 0, 1)) ** 0.8
        steep = lerp(2.4, 4.2, noise(x, z, 21, 8.8))
        dry = W + 0.09 * np.minimum(np.maximum(e, 0), shelf + .4)
        bank = lerp(dry, land, smooth(0, 1, np.clip((e - shelf) / steep, 0, 1)))
        new = np.where(e < 0, bed, np.where(e < 30, bank, land)); k = np.where(i >= 0, self.k[j], 0)
        out = lerp(h, np.where(i >= 0, new, h), k)
        # 3. the stream, cut into the result (never raising the river bed)
        es, i = self.stream_shore(x, z); j = np.maximum(i, 0); W = self.sl[j]
        bed = W - lerp(0.30, 0.22, smooth(self.st[-1] - 18, self.st[-1] - 9, self.st[j])) * smooth(0, 1, np.clip(-es / 0.9, 0, 1)); up = lerp(1.5, 2.6, noise(x, z, 12, 1.1))
        s = np.where(es < 0, bed, lerp(W, out, smooth(0, 1, np.clip(es / up, 0, 1))))
        # low ground beside the stream is lifted to its level so that it never hangs in the air; the river bed is not
        out = np.where(es < 6, lerp(s, np.minimum(s, out), np.where(e < 0, np.clip(-e / 2, 0, 1), 0)), out)
        self.h1 = out
        return out

    def paint(self, a):
        """Base weights (pebbles, meadow, rock, wet gravel): old banks back to meadow, the new ones as ValleyWetSoil paints them."""
        a = a.copy(); x, z = self.grid(AR, True)
        i, d, _ = nearest(self.old, self.ort, x, z, 34); k = np.where(i >= 0, self.k[np.maximum(i, 0)], 0) * (1 - smooth(17, 23, np.abs(d)))
        t = (a[..., 0] + a[..., 3]) * k; a[..., 0] *= 1 - k; a[..., 3] *= 1 - k; a[..., 1] += t
        n1, n2, n3 = noise(x, z, 9, 3.1), noise(x, z, 2.3, 7.7), noise(x, z, 4.5, 19.9)
        mix = np.clip(0.44 + (n3 - .5) * 1.1 + (n2 - .5) * .7, 0.1, 0.86)
        y = sample(self.h1, x, z)
        def lay(w, m):
            w = np.clip(w, 0, 1) * (1 - 0.7 * a[..., 2])
            for c, v in enumerate((1 - m, 0, 0, m)): a[..., c] = lerp(a[..., c], v, w)
        e, i, side = self.shore(x, z); j = np.maximum(i, 0); W = self.level[j]; shelf = np.where(side > 0, self.shelf[1][j], self.shelf[-1][j])
        m = np.where(e < 0, mix * lerp(1, .55, smooth(.1, .6, W - y)), mix); m = lerp(m, m * 0.35, np.clip(shelf / 4, 0, 1) * smooth(-4, 0, e))      # bars: washed pebbles
        reach = shelf + 1.6 + 4.2 * n1
        lay((1 - smooth(0.3, 1, (np.maximum(e, 0) + (n2 - .5) * 2.2) / reach)) * (1 - smooth(1.2, 3.2, y - W)) * np.where(i >= 0, self.k[j], 0), m)
        es, i = self.stream_shore(x, z); j = np.maximum(i, 0); reach = 0.9 + 1.9 * n1
        lay((1 - smooth(0.3, 1, (np.maximum(es, 0) + (n2 - .5) * 1.2) / reach)) * (i >= 0), np.clip(mix * 1.1, .2, .86))
        return a / a.sum(2, keepdims=True)


if __name__ == "__main__":
    OLD, PAINT, PATH, OUT = sys.argv[1:5]
    h, _ = read_terrain(OLD); _, a = read_terrain(PAINT); D = Design(h, json.load(open(PATH)))
    new = D.relief(); w = D.paint(a); os.makedirs(OUT, exist_ok=True)
    changed = np.abs(new - h) > 0.004
    np.where(changed, (new - BASE) / RANGE, -1).astype(np.float32).tofile(OUT + "/heights.f32")          # -1 = leave as it is
    w.astype(np.float32).tofile(OUT + "/weights.f32")
    bed = sample(new, *D.c.T); r = lambda v, n=3: [round(float(q), n) for q in v]
    json.dump({"x": r(D.c[:, 0]), "z": r(D.c[:, 1]), "bed": r(bed), "water": r(D.level), "halfBed": 3.0,
               "left": r(lerp(7.5, D.half[-1] + 2.6, D.k), 2), "right": r(lerp(7.5, D.half[1] + 2.6, D.k), 2),
               "sx": r(D.sc[:, 0]), "sz": r(D.sc[:, 1]), "swater": r(D.sl), "shalf": r(D.shalf),
               "spurs": [round(float(q), 2) for at, side, half, reach in SPURS for q in (*(D.c[int(at / D.STEP)] + D.rt[int(at / D.STEP)] * side * (D.half[side][int(at / D.STEP)] + .8)), *(D.rt[int(at / D.STEP)] * -side))]},
              open(OUT + "/path.json", "w"), separators=(",", ":"))
    print(f"stream {D.st[-1]:.0f} m, {D.sl[0]:.1f} -> {D.sl[-1]:.1f} m, meets the river at {D.angle:.0f} deg; river width {(D.half[1] + D.half[-1])[D.k > .99].min():.1f}..{(D.half[1] + D.half[-1])[D.k > .99].max():.1f} m; "
          f"shift {D.shift.min():.1f}..{D.shift.max():.1f}; {changed.sum()} heights changed ({(new - h).min():.2f}..{(new - h).max():.2f} m)")
