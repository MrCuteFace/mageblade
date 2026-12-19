"""
make_sfx.py - designs MageBlade's spell / boss / UI sound layers from CC0 Kenney sources.

    python Tools/Audio/make_sfx.py          # -> Assets/MageBlade/Resources/Audio/sfx_<name>_<n>.ogg

Sources (Tools/Audio/src, Kenney "Sci-Fi Sounds", "Digital Audio", "Interface Sounds",
"RPG Audio", all CC0) are mostly sci-fi; here they are pitched down, filtered, layered
and given a dark hall tail so they read as magic. In game each one plays on top of the
existing synth layer in Audio.cs (see SFX.* - the synth keeps the old character, the
sample adds body and texture).
"""
import os, subprocess
import numpy as np
from scipy.signal import butter, sosfilt, fftconvolve

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "src")
DST = os.path.join(HERE, "..", "..", "Assets", "MageBlade", "Resources", "Audio")
rng = np.random.default_rng(7)

# ---------------------------------------------------------------- io / dsp
def load(name):
    out = subprocess.run(["ffmpeg", "-loglevel", "error", "-i", os.path.join(SRC, name + ".ogg"),
                          "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(out, dtype=np.float32).copy()

def save(x, name):
    # start on the sound: drop leading silence (keep 4 ms) so gameplay sounds never lag
    i = int(np.argmax(np.abs(x) > 0.02 * np.abs(x).max())); x = x[max(0, i - int(0.004 * SR)):]
    x = np.tanh(x * 1.2) / np.tanh(1.2)                                        # soft limiter keeps loudness matched
    x *= min(1.0, 0.89 / (np.abs(x).max() + 1e-9))                             # never above -1 dBFS
    path = os.path.join(DST, name + ".ogg")
    subprocess.run(["ffmpeg", "-loglevel", "error", "-y", "-f", "f32le", "-ar", str(SR), "-ac", "1", "-i", "-",
                    "-c:a", "libvorbis", "-q:a", "6", path], input=x.astype(np.float32).tobytes(), check=True)
    act = x[np.abs(x) > 0.01]
    print(f"{name:22s} {len(x) / SR:5.2f}s  rms {20 * np.log10(np.sqrt((act ** 2).mean()) + 1e-9):6.1f} dB")

def pitch(x, k):
    """resample: k < 1 lowers pitch and lengthens (tape-style, keeps transients natural)"""
    n = int(len(x) / k)
    return np.interp(np.arange(n) * k, np.arange(len(x)), x).astype(np.float32)

def seg(x, t0, t1):
    return x[int(t0 * SR):int(t1 * SR)].copy()

def env(x, a=0.005, d=None, curve=2.0):
    """attack ramp a (s); optional decay to silence over the whole clip (curve > 1 = faster)"""
    n = len(x); e = np.ones(n, np.float32)
    na = max(1, int(a * SR)); e[:na] = np.linspace(0, 1, na) ** 2
    if d is not None:
        t = np.linspace(0, 1, n); e *= (1 - t) ** curve
    fo = min(n, int(0.01 * SR)); e[-fo:] *= np.linspace(1, 0, fo)
    return x * e

def lp(x, hz, order=2): return sosfilt(butter(order, hz, "low", fs=SR, output="sos"), x).astype(np.float32)
def hp(x, hz, order=2): return sosfilt(butter(order, hz, "high", fs=SR, output="sos"), x).astype(np.float32)

def mix(*layers):
    """layers: (signal, gain, delay_s)"""
    n = max(int(d * SR) + len(s) for s, g, d in layers)
    out = np.zeros(n, np.float32)
    for s, g, d in layers:
        i = int(d * SR); out[i:i + len(s)] += s * g
    return out

def hall(x, t60=1.4, wet=0.28, dark=3500):
    """cheap dark hall: exponentially decaying filtered noise IR"""
    n = int(t60 * SR)
    ir = rng.standard_normal(n).astype(np.float32) * np.exp(-6.9 * np.arange(n) / n)
    ir = lp(ir, dark); ir[:int(0.012 * SR)] = 0                        # small pre-delay
    ir /= np.sqrt((ir ** 2).sum())
    tail = fftconvolve(x, ir)[:len(x) + n]
    dry = np.concatenate([x, np.zeros(n, np.float32)])
    tail = np.pad(tail, (0, len(dry) - len(tail)))
    return dry * (1 - wet * 0.5) + tail * wet

def norm(x, rms_db=-18):
    act = x[np.abs(x) > 0.02 * np.abs(x).max()]
    return x * (10 ** (rms_db / 20) / (np.sqrt((act ** 2).mean()) + 1e-9))

# ---------------------------------------------------------------- designs
def whoosh(dur, f0, f1, f2, peak_at, bw=0.9, seed=0):
    """air moving past: noise shaped in the STFT by a band whose centre sweeps f0 -> f1 -> f2.
    No transient - a swell that peaks at peak_at (s) and dies away."""
    from scipy.signal import stft, istft
    n = int(dur * SR)
    x = np.random.default_rng(seed).standard_normal(n).astype(np.float32)
    f, t, Z = stft(x, SR, nperseg=1024, noverlap=768)
    u = np.clip(t / dur, 0, 1); pk = peak_at / dur
    centre = np.where(u < pk, f0 * (f1 / f0) ** (u / pk), f1 * (f2 / f1) ** ((u - pk) / (1 - pk)))
    lf = np.log2(np.maximum(f, 20))[:, None]
    band = np.exp(-0.5 * ((lf - np.log2(centre)[None, :]) / bw) ** 2)
    a = np.where(u < pk, (u / pk) ** 1.8, ((1 - u) / (1 - pk)) ** 2.2)          # swell, then fade
    _, y = istft(Z * band * a[None, :], SR, nperseg=1024, noverlap=768)
    return y[:n].astype(np.float32)

def dash(i):
    # a dodge: a soft body of air rushing past (low weight + airy top), and the robe flutter
    body = whoosh(0.42, 220, 900, 320, 0.11, bw=0.8, seed=11 + i)
    air = whoosh(0.42, 900, 3200, 1100, 0.12, bw=0.7, seed=21 + i)
    cloth = seg(load(["cloth1", "cloth3"][i]), 0, 0.4)
    cloth = env(lp(cloth, 5000), a=0.02, d=True, curve=1.5)
    return norm(mix((norm(body), 1.0, 0), (norm(air), 0.55, 0.0), (norm(cloth), 0.22, 0.015)))

def wave(i):
    # blade wave launch: steel slice + a shimmering arcane swell under it
    slice_ = env(pitch(load(["knifeSlice", "knifeSlice2"][i]), 0.85), d=True, curve=1.5)
    shim = env(pitch(seg(load("forceField_002"), 0.0, 0.45), 1.35), a=0.01, d=True, curve=1.8)
    return norm(hall(mix((norm(slice_), 0.9, 0), (norm(lp(shim, 7000)), 0.55, 0.0)), 0.9, 0.22))

def nova(i):
    # frost burst: low thump + glassy shimmer + crystalline field, in a cold hall
    thump = env(lp(pitch(seg(load("lowFrequency_explosion_001"), 0, 0.7), 1.3), 900), d=True, curve=1.5)
    ice = env(hp(load("glass_004"), 1800), d=True, curve=1.2)
    field = env(pitch(seg(load("forceField_004"), 0, 0.6), 1.7), a=0.02, d=True, curve=2)
    return norm(hall(mix((norm(thump), 0.8, 0), (norm(ice), 0.7, 0.01), (norm(hp(field, 900)), 0.35, 0.0)), 1.6, 0.3, 6000))

def stormcast(i):
    # skyfall wind-up: a rising, gritty charge
    up = env(pitch(load("phaserUp3"), 0.55), a=0.03, d=True, curve=0.8)
    hum = env(pitch(seg(load("forceField_000"), 0, 0.5), 0.8), a=0.08, d=True, curve=1.2)
    return norm(hall(mix((norm(lp(up, 4000)), 0.8, 0), (norm(hum), 0.45, 0)), 1.0, 0.25))

def strike(i):
    # lightning impact: sharp crack + rolling thunder
    crack = load(["explosionCrunch_000", "explosionCrunch_002", "explosionCrunch_004"][i])
    crack = env(pitch(seg(crack, 0, 0.9), 0.75), d=True, curve=1.4)
    roll = env(lp(pitch(load("lowFrequency_explosion_000"), 0.9), 600), d=True, curve=1.2)
    snap = env(hp(seg(load("zap2"), 0, 0.08), 2500), d=True, curve=3)
    return norm(hall(mix((norm(snap), 0.6, 0), (norm(crack), 1.0, 0.0), (norm(roll), 0.75, 0.02)), 2.0, 0.3, 3000))

def chain(i):
    # chain lightning arc: a short electric zap
    z = env(seg(load(["zap1", "zap2"][i]), 0.0, 0.32), d=True, curve=1.6)
    return norm(hall(hp(z, 300), 0.6, 0.15))

def teleport(i):
    j = env(pitch(load(["phaseJump1", "phaseJump2"][i]), 0.75), d=True, curve=1.2)
    return norm(hall(j, 1.2, 0.35))

def summon(i):
    # cultist summon: a dark swell rising from below
    drone = pitch(seg(load("spaceEngineLow_003"), 1.0, 1.6), 0.6)
    n = len(drone); e = np.sin(np.linspace(0, np.pi, n)) ** 1.5
    up = env(pitch(load("phaserUp1"), 0.5), a=0.1, d=True, curve=0.6)
    return norm(hall(mix((norm(lp(drone * e, 1800)), 0.9, 0), (norm(lp(up, 2500)), 0.4, 0.15)), 1.6, 0.35, 2500))

def boss_roar(i):
    # rumble bed for the Hollow King's roar (the synth growl rides on top)
    drone = pitch(seg(load("spaceEngineLow_003"), 0.5, 1.4), 0.5)
    n = len(drone); e = (np.minimum(1, np.linspace(0, 6, n)) * np.linspace(1, 0, n) ** 0.8)
    grit = env(lp(pitch(load("explosionCrunch_004"), 0.55), 900), a=0.04, d=True, curve=1.0)
    boom = env(lp(load("lowFrequency_explosion_000"), 300), d=True, curve=1.1)
    return norm(hall(mix((norm(drone * e), 0.8, 0), (norm(grit), 0.6, 0.05), (norm(boom), 0.7, 0)), 2.2, 0.3, 2000))

def boss_die(i):
    crunch = env(pitch(load("explosionCrunch_004"), 0.55), d=True, curve=0.9)
    boom = env(lp(pitch(load("lowFrequency_explosion_000"), 0.8), 500), d=True, curve=0.9)
    shatter = env(hp(pitch(load("glass_004"), 0.7), 1200), d=True, curve=1.0)
    return norm(hall(mix((norm(crunch), 0.9, 0), (norm(boom), 0.9, 0), (norm(shatter), 0.35, 0.15)), 3.0, 0.4, 2500))

def player_die(i):
    fall = env(pitch(load("lowDown"), 0.75), d=True, curve=0.8)
    boom = env(lp(load("lowFrequency_explosion_001"), 400), d=True, curve=1.2)
    return norm(hall(mix((norm(lp(fall, 3000)), 0.8, 0), (norm(boom), 0.7, 0.05)), 2.4, 0.4, 2500))

def click(i):
    c = load(["select_001", "select_002"][i])
    return norm(hall(c, 0.25, 0.1), -14)

def upgrade(i):
    a = env(pitch(load("maximize_009"), 0.85), d=True, curve=1.0)
    b = env(pitch(load("confirmation_004"), 0.8), d=True, curve=1.0)
    return norm(hall(mix((norm(a), 0.7, 0), (norm(b), 0.6, 0.06)), 1.4, 0.35, 6000))

DESIGNS = [("dash", dash, 2), ("wave", wave, 2), ("nova", nova, 1), ("stormcast", stormcast, 1),
           ("strike", strike, 3), ("chain", chain, 2), ("teleport", teleport, 2), ("summon", summon, 1),
           ("bossroar", boss_roar, 1), ("bossdie", boss_die, 1), ("playerdie", player_die, 1),
           ("click", click, 2), ("upgrade", upgrade, 1)]

if __name__ == "__main__":
    os.makedirs(DST, exist_ok=True)
    for name, fn, n in DESIGNS:
        for i in range(n):
            save(fn(i), f"sfx_{name}_{i}")
