#!/usr/bin/env python3
"""Cuts the forest, tree, pick-up and brush sounds from CC0 WAV originals (USC Cinema / Sunset Editorial collection on
archive.org, list in Assets/Art/Imported/CREDITS.md).   python3 audio_originals.py <folder with the WAVs> <output folder>
Mono, 32 kHz. Each cut starts and ends at the quietest moment near the given time, so no chirp or phrase is cut in half."""
import subprocess, sys, os
import numpy as np
SRC, OUT = sys.argv[1], sys.argv[2]; SR = 32000
cache = {}

def read(n):
    if n not in cache:
        r = subprocess.run(['ffmpeg', '-v', 'error', '-nostdin', '-i', f'{SRC}/{n}.wav', '-ac', '1', '-ar', str(SR), '-f', 'f32le', '-'], capture_output=True, check=True)
        cache[n] = np.frombuffer(r.stdout, '<f4').astype(np.float64)
    return cache[n]

def quiet(x, t, reach):
    h = SR // 100; best, at = 1e9, t
    for k in range(int(-reach * 100), int(reach * 100) + 1):
        i = int(t * SR) + k * h
        if i < 0 or i + h > len(x): continue
        e = float((x[i:i + h] ** 2).mean()) * (1 + abs(k) * 0.01)
        if e < best: best, at = e, (i + h // 2) / SR
    return at

def band(x, lo, hi):
    f = np.fft.rfftfreq(len(x), 1 / SR); s = np.fft.rfft(x)
    g = 1 / np.sqrt(1 + (lo / np.maximum(f, 1)) ** 6)
    if hi: g *= 1 / np.sqrt(1 + (f / hi) ** 6)
    return np.fft.irfft(s * g, len(x))

def cut(n, a, b, lo=40, hi=0, pitch=1.0, snap=0.0, fin=0.004, fout=0.08, gain=1.0):
    x = read(n)
    if snap: a, b = quiet(x, a, snap), quiet(x, b, snap)
    pad = SR // 4; i, j = int(a * SR), int(b * SR)
    y = band(np.pad(x, pad)[i:j + 2 * pad], lo, hi)[pad:-pad]
    if pitch != 1.0: y = np.interp(np.arange(0, len(y) - 1, pitch), np.arange(len(y)), y)
    k = int(fin * SR); y[:k] *= np.linspace(0, 1, k) ** 1.5
    k = min(int(fout * SR), len(y)); y[-k:] *= np.cos(np.linspace(0, np.pi / 2, k)) ** 2
    return y / np.abs(y).max() * gain

def mix(*parts):
    y = np.zeros(max(int(t * SR) + len(p) for t, p in parts))
    for t, p in parts: i = int(t * SR); y[i:i + len(p)] += p
    return y

def save(name, y, peak_db, rms_db=None):
    y = np.tanh(y / np.abs(y).max() * 1.15); y = y / np.abs(y).max() * 10 ** (peak_db / 20)       # a touch of soft limiting
    if rms_db is not None: y *= min(1.0, 10 ** (rms_db / 20) / np.sqrt((y ** 2).mean()))                           # equally loud
    p = f'{OUT}/{name}.ogg'; os.makedirs(os.path.dirname(p), exist_ok=True)
    subprocess.run(['ffmpeg', '-v', 'error', '-nostdin', '-y', '-f', 'f32le', '-ar', str(SR), '-ac', '1', '-i', '-', '-c:a', 'libvorbis', '-q:a', '8', p], input=y.astype('<f4').tobytes(), check=True)
    e = np.sqrt((y ** 2).mean()); s = np.abs(np.fft.rfft(y)) ** 2; f = np.fft.rfftfreq(len(y), 1 / SR)
    print(f'{name:38s} {len(y)/SR:5.2f} s  rms {20*np.log10(e):6.1f} dB  centro {(s*f).sum()/s.sum():6.0f} Hz')

T = 'TALA_Y_MADERA/'
# axe on a thick trunk: deep and long; on a young one: short and bright
for i, t in enumerate([1.50, 4.76, 7.53, 9.24, 10.83], 1): save(f'{T}hacha_grueso_0{i}', cut('ax3', t, t + .52, 45, 0, .88, fout=.2), -1.5)
for i, t in enumerate([4.75, 6.30, 9.04, 13.34, 11.91], 1): save(f'{T}hacha_joven_0{i}', cut('ax4', t, t + .32, 170, 0, 1.14, fout=.15), -3)
# the trunk gives way: the splintering of a real felling under the snap of a big limb
save(T + 'crujido_grueso_01', mix((0, cut('limb', 6.42, 7.25, 60, 0, .66, fout=.4)), (.12, cut('fall1', 5.15, 7.3, 50, 0, .85, fout=.9, gain=.75))), -1.5)
save(T + 'crujido_grueso_02', mix((0, cut('limb', 13.00, 13.80, 60, 0, .62, fout=.4)), (.1, cut('fall3', 31.1, 33.2, 50, 0, .85, fout=.9, gain=.75))), -1.5)
save(T + 'crujido_joven_01', mix((0, cut('limb', 3.24, 3.62, 150, 0, 1.0, fout=.15)), (.05, cut('fall3', 4.85, 6.0, 180, 0, 1.25, fout=.5, gain=.4))), -3)
save(T + 'crujido_joven_02', mix((0, cut('limb', 5.33, 5.65, 150, 0, 1.0, fout=.15)), (.22, cut('twigs', 9.33, 9.7, 150, 0, 1.0, fout=.2, gain=.6)), (.05, cut('fall3', 4.95, 6.1, 180, 0, 1.3, fout=.5, gain=.35))), -3)
# the ground: a big crown and a trunk, or a light crown
body = lambda g: cut('ax3', 1.50, 2.0, 30, 400, .42, fout=.6, gain=g)
save(T + 'caida_gruesa_01', mix((0, cut('fall2', 10.90, 13.1, 35, 0, .86, fin=.02, fout=1.1)), (.16, body(.9))), -1)
save(T + 'caida_gruesa_02', mix((0, cut('fall3', 34.75, 36.6, 35, 0, .74, fin=.05, fout=1.0)), (.2, body(1.0))), -1)
save(T + 'caida_joven_01', mix((0, cut('fall3', 8.78, 9.9, 160, 0, 1.12, fin=.015, fout=.75)), (.03, cut('ax4', 9.3, 9.6, 90, 1200, .7, fout=.25, gain=.8))), -4)
save(T + 'caida_joven_02', mix((0, cut('fall1', 9.15, 10.5, 170, 0, 1.18, fin=.015, fout=.9)), (.03, cut('ax4', 8.06, 8.4, 90, 1200, .7, fout=.25, gain=.8))), -4)

J = 'JUGADOR/'
save(J + 'recoger_hojas_01', cut('crush', 12.68, 13.25, 120, 0, 1, fin=.02, fout=.2), -4)
save(J + 'recoger_hojas_02', cut('crush', 9.40, 10.15, 120, 0, 1.08, fin=.06, fout=.3), -4)
for i, (t, d) in enumerate([(9.58, .42), (12.19, .50), (2.99, .40)], 1): save(f'{J}recoger_madera_0{i}', cut('wsticks', t, t + d, 80, 0, .72, fin=.01, fout=.25), -4)

V = 'VEGETACION/'
for i, (a, b) in enumerate([(1.60, 2.15), (2.48, 3.12), (3.70, 4.22), (4.80, 5.42), (6.85, 7.48)], 1): save(f'{V}roce_pasto_0{i}', cut('brush1', a, b, 250, 0, 1, .05, fin=.07, fout=.22), -5, -22)
for i, (a, b) in enumerate([(5.45, 6.25), (6.15, 7.0), (14.25, 15.05), (14.95, 15.85)], 1): save(f'{V}roce_arbusto_0{i}', cut('crush', a, b, 180, 0, .95, .05, fin=.09, fout=.3), -4, -22)

A = 'AMBIENTE/'
for i, (a, b) in enumerate([(14.4, 21.8), (33.4, 40.6), (50.3, 57.6), (61.3, 68.8)], 1): save(f'{A}rafaga_ramas_0{i}', cut('wtree', a, b, 90, 0, 1, fin=1.9, fout=2.8), -3, -21)
for i, (a, b) in enumerate([(18.0, 19.3), (20.7, 21.9)], 1): save(f'{A}rama_cruje_0{i}', cut('lcreak', a, b, 120, 0, .8, .12, fin=.02, fout=.1), -6)
G = [('cr1', 1.0, 2.9), ('cr1', 5.5, 8.0), ('cr1', 9.0, 11.3), ('cr3', 2.0, 4.2), ('cr3', 10.0, 13.0), ('cr4', .05, 2.3), ('cr4', 4.2, 7.3), ('cr5', 1.2, 3.2), ('cr5', 4.4, 7.2)]
for i, (n, a, b) in enumerate(G, 1): save(f'{A}grillo_0{i}', cut(n, a, b, 1800, 13000, 1, .25, fin=.02, fout=.06), -6, -20)
B = [('b1', .95, 3.2, 900), ('b1', 4.15, 7.1, 900), ('b2', 2.6, 4.5, 700), ('b2', 5.4, 6.45, 700), ('b3', .28, 2.25, 700), ('b4', 2.55, 5.3, 900), ('b5', 2.4, 4.2, 900), ('b5', 6.4, 7.7, 900)]
for i, (n, a, b, lo) in enumerate(B, 6): save(f'{A}pajaro_{i:02d}', cut(n, a, b, lo, 0, 1, .08, fin=.02, fout=.15), -5, -20)
