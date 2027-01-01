#!/usr/bin/env python3
"""Cuts the recordings that hold several steps (or a breath before the effort) into single sounds: Assets/Audio/Cortes/*.ogg.
Run from the project folder; needs ffmpeg. Every cut starts just before its attack and gets the same loudness."""
import array, math, os, subprocess
A = "Assets/Audio/"; OUT = A + "Cortes/"; RATE = 32000
CUTS = {  # source: (name, [(start, end), ...])
    "General/pasos_bosque_01": ("paso", [(.10, .38), (.42, .68), (.71, 1.04), (1.07, 1.33), (1.35, 1.64)]),
    "Jugador/Comun/correr_rapido_01": ("correr", [(.31, .62), (1.10, 1.34), (1.34, 1.62), (1.86, 2.14)]),
    "General/charco_01": ("charco", [(.09, .38), (.55, .90)]),
    "Jugador/Hombre/hombre_talar_01": ("hombre_esfuerzo", [(.47, .82)]),
    "Jugador/Mujer/mujer_talar_01": ("mujer_esfuerzo", [(.36, .92)]),
}
LOUD, PEAK = -13.0, 0.89                       # dB of the loudest 20 ms, ceiling
os.makedirs(OUT, exist_ok=True)
for src, (name, cuts) in CUTS.items():
    raw = subprocess.run(["ffmpeg", "-v", "error", "-i", A + src + ".ogg", "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-"], capture_output=True, check=True).stdout
    x = array.array("f", raw)
    for n, (a, b) in enumerate(cuts, 1):
        y = x[int(a * RATE):int(b * RATE)]; w = RATE // 50
        loud = max(math.sqrt(sum(v * v for v in y[i:i + w]) / w) for i in range(0, len(y) - w, w // 2))
        gain = min(10 ** (LOUD / 20) / loud, PEAK / max(abs(v) for v in y))
        fin, fout = int(.004 * RATE), int(.05 * RATE)
        for i in range(len(y)): y[i] *= gain * min(1, i / fin, (len(y) - i) / fout)
        f = f"{OUT}{name}_{n:02d}.ogg"
        subprocess.run(["ffmpeg", "-v", "error", "-y", "-f", "f32le", "-ac", "1", "-ar", str(RATE), "-i", "-", "-c:a", "libvorbis", "-q:a", "7", f], input=y.tobytes(), check=True)
        at = max(range(0, len(y) - w, w // 4), key=lambda i: sum(v * v for v in y[i:i + w])) / RATE
        print(f"{f}  {b - a:.2f}s  golpe@{at:.2f}s  {20 * math.log10(gain):+.1f} dB")

# drinking: recorded very low with one isolated click, so a plain gain is not enough. Levelled (the gulps come up, the click does not) and limited.
f = OUT + "beber_01.ogg"
subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", A + "Jugador/Comun/beber_agua_01.ogg", "-ac", "1", "-ar", str(RATE), "-af",
    "highpass=f=90,alimiter=limit=0.22:attack=2:release=40:level=false,acompressor=threshold=-32dB:ratio=3:attack=8:release=140:makeup=6,"
    "volume=9dB,alimiter=limit=0.89:attack=2:release=60:level=false,afade=t=out:st=5.15:d=0.15", "-c:a", "libvorbis", "-q:a", "7", f], check=True)
print(f)
