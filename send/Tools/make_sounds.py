"""Makes every sound in the game. Run:  python Tools/make_sounds.py
Blows and debris are real recordings (Tools/recordings, see Assets/Resources/Audio/CREDITS.txt) layered with synthesised weight and
grit; motors, gas and fire are synthesised. Writes mono 16-bit WAV files to Assets/Resources/Audio."""
import os, wave
import numpy as np

SR = 32000
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "Audio")
rng = np.random.default_rng(7)


def T(sec): return np.arange(int(SR * sec)) / SR
def noise(n): return rng.standard_normal(n)


def band(x, lo, hi, soft=0.25):
    """Band-pass with soft edges, done on the whole clip (so loops stay loops)."""
    f = np.fft.rfftfreq(len(x), 1 / SR)
    g = np.ones_like(f)
    if lo > 0: g *= 1 / (1 + (lo / np.maximum(f, 1e-3)) ** (2 / soft))
    if hi < SR / 2: g *= 1 / (1 + (f / hi) ** (2 / soft))
    return np.fft.irfft(np.fft.rfft(x) * g, len(x))


def norm(x, peak=0.89): return x / (np.max(np.abs(x)) + 1e-9) * peak
def drive(x, k): return np.tanh(x * k) / np.tanh(k)
def env(t, attack, decay): return np.minimum(t / attack, 1) * np.exp(-t / decay)


def tail(x, sec=0.03):
    n = int(SR * sec); x = x.copy(); x[-n:] *= np.linspace(1, 0, n); return x


def save(name, x, peak=0.89):
    x = norm(x, peak)
    with wave.open(os.path.join(OUT, name + ".wav"), "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR)
        w.writeframes((np.clip(x, -1, 1) * 32767).astype("<i2").tobytes())


def modes(t, base, ratios, decay, bright=1.0):
    """Ringing metal: inharmonic partials, the high ones die first."""
    y = np.zeros_like(t)
    for i, r in enumerate(ratios):
        f = base * r * rng.uniform(0.985, 1.015)
        if f > SR * 0.46: continue
        y += rng.uniform(0.5, 1) * bright ** i * np.sin(2 * np.pi * f * t + rng.uniform(0, 6)) * np.exp(-t / (decay / (1 + 0.35 * i)))
    return y


PLATE = [1, 1.52, 2.31, 2.76, 3.64, 4.41, 5.4, 6.85, 8.2, 9.9]


def hit(sec, base, decay, thump, grit, crack):
    t = T(sec)
    y = modes(t, base, PLATE, decay, 0.9) * 0.35
    y += thump * np.sin(2 * np.pi * (48 * t + 70 * 0.03 * (1 - np.exp(-t / 0.03)))) * np.exp(-t / 0.11)
    y += crack * band(noise(len(t)), 1800, 15000) * np.exp(-t / 0.012)
    y += grit * band(noise(len(t)), 350, 5000) * np.exp(-t / 0.07)
    return tail(drive(y, 1.6))


def loop_noise(sec, lo, hi):
    return band(noise(int(SR * sec)), lo, hi)           # filtered in the frequency domain, so it wraps


def whole(f, sec): return round(f * sec) / sec           # nearest pitch that fits the loop


def rough(sec, rate, depth):
    """Slow random swell that wraps round."""
    n = int(SR * sec); k = max(3, int(sec * rate)); p = rng.uniform(1 - depth, 1, k)
    x = np.arange(n) / n * k; i = x.astype(int); a = x - i; a = a * a * (3 - 2 * a)
    return p[i % k] * (1 - a) + p[(i + 1) % k] * a


REC = os.path.join(os.path.dirname(os.path.abspath(__file__)), "recordings")


def rec(name, sec=None, pitch=1.0):
    """A recording, trimmed to its first loud moment, resampled (pitch < 1 = bigger and slower), peak 1."""
    with wave.open(os.path.join(REC, name + ".wav")) as w:
        x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float).reshape(-1, w.getnchannels()).mean(1)
        step = w.getframerate() / SR * pitch
    x = x / (np.abs(x).max() + 1e-9)
    x = x[max(0, np.argmax(np.abs(x) > 0.06) - 40):]
    if step > 1: x = np.fft.irfft(np.fft.rfft(x) * (np.fft.rfftfreq(len(x)) < 0.5 / step), len(x))
    x = np.interp(np.arange(0, len(x) - 1, step), np.arange(len(x)), x)
    if sec:
        n = int(sec * SR); x = np.pad(x, (0, max(0, n - len(x))))[:n]
    return tail(x) if len(x) > 2000 else x


def mix(sec, *parts):
    """parts: (start in seconds, loudness, sound)."""
    y = np.zeros(int(sec * SR))
    for at, a, x in parts:
        k = int(at * SR); n = min(len(x), len(y) - k)
        if n > 0: y[k:k + n] += a * x[:n]
    return y


def boom(sec, f, decay):
    t = T(sec); return np.sin(2 * np.pi * (f * t + f * 0.035 * (1 - np.exp(-t / 0.03)))) * np.exp(-t / decay)


def crack(sec, decay): t = T(sec); return band(noise(len(t)), 1800, 15000) * np.exp(-t / decay) * 0.5


def room(x, size=1.0, wet=0.25):
    """Echo of a big metal hall."""
    n = int(SR * 1.1 * size); t = np.arange(n) / SR
    ir = band(noise(n), 200, 5200) * np.exp(-t / (0.2 * size)); ir[: int(0.018 * SR)] = 0
    m = len(x) + n; y = np.fft.irfft(np.fft.rfft(x, m) * np.fft.rfft(ir, m), m)
    out = np.zeros(m); out[:len(x)] = x
    return out + wet * y / (np.abs(y).max() + 1e-9) * np.abs(x).max()


def stretch(x, k):
    """Longer without changing the pitch (overlap-add with the best fitting piece)."""
    n = int(0.04 * SR); hop = n // 2; seek = int(0.012 * SR); win = np.hanning(n)
    out = np.zeros(int(len(x) * k) + n); x = np.pad(x, (seek, n + seek)); prev = 0
    for o in range(0, len(out) - n, hop):
        c = int(o / k) + seek
        if c + n + seek > len(x): break
        if o:
            want = x[prev + hop: prev + hop + n]
            if len(want) == n: c += max(range(-seek, seek, 4), key=lambda d: np.dot(x[c + d: c + d + n], want))
        out[o:o + n] += win * x[c:c + n]; prev = c
    return out


def announcer(name, src, a, b, pitch, slow, echo):
    """An openly licensed voice recording turned into a call over the arena loudspeakers."""
    with wave.open(os.path.join(REC, src + ".wav")) as w:
        x = np.frombuffer(w.readframes(w.getnframes()), "<i2").astype(float); sr = w.getframerate()
    x = x[int(a * sr): int(b * sr)]; f = int(0.008 * sr); x[:f] *= np.linspace(0, 1, f); f = int(0.05 * sr); x[-f:] *= np.linspace(1, 0, f)
    q = sr / SR * pitch; x = np.fft.irfft(np.fft.rfft(x) * (np.fft.rfftfreq(len(x)) < 0.5 / q), len(x))
    x = np.interp(np.arange(0, len(x) - 1, q), np.arange(len(x)), x)
    x = stretch(x, slow * pitch)
    x = band(norm(x, 1), 110, 9500) + 0.7 * band(norm(x, 1), 1500, 4200)   # chest and bite
    lv = np.sqrt(np.convolve(x * x, np.ones(480) / 480, "same")) + 0.02      # loud all the way, like a shout
    x = drive(norm(x / lv ** 0.55, 1), 2.2)
    x = room(x, echo, 0.32)
    d = int(0.21 * SR); y = np.zeros(len(x) + d); y[:len(x)] += x; y[d:] += 0.2 * band(x, 300, 3500)
    n = np.nonzero(np.abs(y) > 0.004)[0][-1]
    save(os.path.join("Voice", name), tail(y[:n], 0.2), 0.95)


def main():
    os.makedirs(os.path.join(OUT, "Voice"), exist_ok=True)
    metal = ["metal_hit_0%d" % i for i in range(1, 7)]
    # ---- blows: a recorded knock, its ring and a low push from the mass behind it
    for i in range(6):
        save("hit%d" % (i + 1), tail(drive(mix(0.6, (0, 1.0, rec(metal[i], 0.6, rng.uniform(0.8, 1.05))), (0, 0.6, rec("knock_0%d" % (i + 1), 0.4, 0.9)), (0, 0.6, boom(0.4, 85, 0.05)), (0, 0.5, crack(0.2, 0.008))), 1.4)))
    for i in range(6):
        parts = [(0, 0.9, rec(["bing1", "bong1", metal[i % 6]][i % 3], 1.2, rng.uniform(0.55, 0.75))), (0, 0.8, rec(metal[(i + 2) % 6], 0.9, 0.55)), (0, 1.3, boom(0.9, 52 + 5 * i, 0.12)), (0, 0.9, crack(0.4, 0.02)),
                 (0.04, 0.7, rec("break_0%d" % (i % 3 + 1), 0.9, 0.8)), (rng.uniform(0.18, 0.3), 0.3, rec("metal_fall_0%d" % (i % 5 + 1), 0.9, 1.0))]
        save("smash%d" % (i + 1), tail(drive(mix(1.3, *parts), 1.9), 0.15))
    # two spinning weapons meeting: the loudest bang there is, with a long ring and a shower of bits
    for i in range(3):
        parts = [(0, 1.3, rec("bong1", 1.8, 0.62 + 0.09 * i)), (0, 1.0, rec("bing1", 1.8, 0.7 + 0.1 * i)), (0, 1.0, rec("bing1", 1.2, 0.8)), (0, 1.7, boom(1.2, 44, 0.2)), (0, 1.8, crack(0.5, 0.035)),
                 (0.02, 0.9, rec(metal[i], 0.8, 0.5)), (0.25, 0.4, rec("metal_fall_0%d" % (i + 1), 1.2)), (0.5, 0.25, rec("metal_fall_0%d" % (i + 3), 1.2))]
        save("clash%d" % (i + 1), tail(room(drive(mix(2.0, *parts), 2.4), 1.0, 0.16)[: int(2.3 * SR)], 0.4), 0.95)
    for i in range(4):                                    # a spinning tooth biting: ringing blow plus a burst of grinding
        t = T(0.8); buzz = 80 + 14 * i
        g = band(noise(len(t)), 2200, 11000) * (0.6 + 0.4 * np.sign(np.sin(2 * np.pi * buzz * t))) * np.exp(-t / (0.1 + 0.03 * i))
        save("cut%d" % (i + 1), tail(drive(mix(0.8, (0, 1.0, rec(metal[(i + 1) % 6], 0.8, 0.75 + 0.08 * i)), (0, 0.8, boom(0.5, 70, 0.07)), (0, 0.8, crack(0.3, 0.012)), (0, 0.35, g)), 1.6)))
    for i in range(3): save("thud%d" % (i + 1), tail(drive(mix(0.5, (0, 0.8, rec(["thud2", "thud3", "knock_03"][i], 0.5, 0.75)), (0, 0.9, boom(0.5, 58 + 6 * i, 0.09)), (0, 0.35, rec("knock_0%d" % (i + 4), 0.4, 0.7))), 1.3)))
    # loose parts on the steel floor: light, heavy, and a handful of small bits
    for i, r in enumerate(["clink1_0", "clink2", "clink3", "metal_fall_01", "metal_fall_03", "metal_fall_05"]): save("clank%d" % (i + 1), tail(mix(0.7, (0, 1, rec(r, 0.7, rng.uniform(0.8, 1.0))), (0, 0.25, rec(metal[i], 0.3)))), 0.75)
    for i in range(4): save("clunk%d" % (i + 1), tail(drive(mix(0.7, (0, 1.0, rec(metal[i + 1], 0.7, 0.6)), (0, 0.7, boom(0.4, 95 - 8 * i, 0.05)), (0.09 + 0.02 * i, 0.3, rec(metal[i], 0.4, 0.75))), 1.2)), 0.85)
    for i in range(4): save("rattle%d" % (i + 1), tail(mix(1.3, *[(0.12 + rng.uniform(0, 0.7), rng.uniform(0.2, 0.7), rec(rng.choice(["clink1_0", "clink2", "clink3", "metal_fall_02", "metal_fall_04", "glass_0%d" % (i % 3 + 1)]), 0.6, rng.uniform(0.85, 1.5))) for _ in range(6)]), 0.1), 0.6)
    for i in range(3):
        t = T(0.4); save("rubber%d" % (i + 1), tail(mix(0.4, (0, 1, boom(0.4, 82 + 12 * i, 0.06)), (0, 0.35, band(noise(len(t)), 200, 1500) * np.exp(-t / 0.025)), (0, 0.3, rec("knock_0%d" % (i + 5), 0.3, 0.7)))), 0.8)
    # ---- wheel shearing off: bolts crack one after another, then the hub lets go
    for i in range(2):
        parts = [(at + rng.uniform(0, 0.02), a, mix(0.3, (0, 1, rec(metal[(k + i) % 6], 0.3, 1.2)), (0, 0.7, crack(0.2, 0.008)))) for k, (at, a) in enumerate(((0.0, 0.7), (0.06, 0.6), (0.1, 0.8)))]
        save("wheel_off%d" % (i + 1), tail(drive(mix(1.1, *parts, (0.15, 1.0, rec("break_0%d" % (i + 1), 0.9, 0.7)), (0.15, 1.1, boom(0.6, 62, 0.1)), (0.42, 0.4, rec("metal_fall_0%d" % (i + 2), 0.6))), 1.4)))
    # ---- crushing plate: a groan that breaks into cracks
    for i in range(4):
        t = T(0.85); cr = np.sin(2 * np.pi * np.cumsum(140 + 25 * i + 120 * rough(0.85, 9, 1)) / SR)
        parts = [(rng.uniform(0, 0.5), rng.uniform(0.2, 0.8), rec(rng.choice(["break_01", "break_02", "break_03", "metal_hit_03", "metal_hit_05", "glass_02"]), 0.35, rng.uniform(0.6, 1.1))) for _ in range(9)]
        save("crunch%d" % (i + 1), tail(drive(mix(0.85, *parts, (0, 0.7, drive(cr, 5) * np.exp(-((t - 0.25) / 0.16) ** 2) * (0.5 + 0.5 * rough(0.85, 60, 1)))), 1.3)))
    # ---- gas and hydraulics
    t = T(0.9); g = band(noise(len(t)), 500, 13000)
    save("pneumatic", tail(drive(1.2 * g * (np.exp(-t / 0.05) + 0.28 * np.exp(-t / 0.24)) + 1.3 * np.sin(2 * np.pi * (58 * t + 2 * (1 - np.exp(-t / 0.02)))) * np.exp(-t / 0.08) + 0.3 * modes(t, 300, PLATE, 0.12), 1.3)))
    L = 1.0; t = T(L); h = sum(np.sin(2 * np.pi * whole(f, L) * t) * a for f, a in ((99, 0.8), (198, 0.6), (297, 0.35), (891, 0.35), (1782, 0.18)))
    save("hydraulic", h * (0.85 + 0.15 * np.sin(2 * np.pi * 25 * t)) + 0.6 * loop_noise(L, 300, 3000) * 0.5, 0.6)
    # ---- running gear (these play on a loop)
    L = 1.0; t = T(L); y = np.zeros(len(t))
    for f, a in ((84, 1.0), (168, 0.7), (252, 0.5), (336, 0.35), (672, 0.4), (1344, 0.3), (2016, 0.14)): y += a * np.sin(2 * np.pi * f * t + rng.uniform(0, 6) + 0.6 * np.sin(2 * np.pi * 14 * t))
    save("motor", drive(y / 2.2, 1.6) + 0.35 * loop_noise(L, 900, 6000) * 0.5 * (0.7 + 0.3 * np.sin(2 * np.pi * 28 * t)), 0.6)
    beat = 0.5 + 0.5 * np.cos(2 * np.pi * 30 * t); beat = beat ** 2
    save("spinner", (0.25 + beat) * loop_noise(L, 180, 2600) * 0.9 + 0.5 * np.sin(2 * np.pi * 120 * t) + 0.3 * np.sin(2 * np.pi * 240 * t) + 0.16 * np.sin(2 * np.pi * 960 * t + 0.8 * np.sin(2 * np.pi * 30 * t)), 0.7)
    L = 2.0; n = int(SR * L); cr = np.zeros(n)
    for _ in range(70):
        k = rng.integers(0, n); m = int(SR * 0.012); cr[(k + np.arange(m)) % n] += rng.uniform(0.3, 1.6) * noise(m) * np.exp(-np.arange(m) / (SR * 0.002))
    save("fire", 1.2 * loop_noise(L, 60, 700) * rough(L, 7, 0.6) + 0.8 * band(cr, 900, 12000), 0.7)
    # ---- fire, electrics, traps
    t = T(2.6); y = band(noise(len(t)), 25, 260) * 2.4 * env(t, 0.004, 0.5) + band(noise(len(t)), 200, 6000) * 1.2 * np.exp(-t / 0.12) + 1.5 * np.sin(2 * np.pi * (34 * t + 3 * (1 - np.exp(-t / 0.06)))) * np.exp(-t / 0.35)
    for _ in range(14):
        k = int(rng.uniform(0.15, 1.3) * SR); tt = t[: len(t) - k]; y[k:] += rng.uniform(0.05, 0.22) * modes(tt, rng.uniform(500, 1600), PLATE[:6], 0.08)
    save("explosion", tail(drive(y, 2.0), 0.3))
    t = T(1.5); save("flame", tail(band(noise(len(t)), 90, 1600) * np.minimum(t / 0.18, 1) * np.exp(-np.maximum(t - 0.5, 0) / 0.35), 0.2), 0.75)
    t = T(0.35); save("zap", tail(drive(np.sign(np.sin(2 * np.pi * 100 * t)) * band(noise(len(t)), 1500, 14000) * (rough(0.35, 70, 1) > 0.55) + 0.4 * np.sin(2 * np.pi * 100 * t), 1.4) * np.exp(-t / 0.14)), 0.7)
    t = T(1.05); save("hiss", tail(band(noise(len(t)), 1800, 12000) * np.minimum(t / 0.05, 1) * (0.35 + 0.65 * t / 1.05) * (0.8 + 0.2 * np.sign(np.sin(2 * np.pi * 17 * t))) + 0.2 * mix(1.05, *[(k * 0.06, 0.3 + 0.04 * k, rec("clink2", 0.1, 0.8)) for k in range(16)]), 0.05), 0.6)
    t = T(2.2); save("pit", tail(drive(1.4 * band(noise(len(t)), 25, 240) * np.minimum(t / 0.1, 1) * np.exp(-np.maximum(t - 0.9, 0) / 0.3) + 0.35 * drive(np.sin(2 * np.pi * np.cumsum(150 - 60 * t / 2.2) / SR), 3) * np.exp(-t / 0.9) * rough(2.2, 18, 0.7) + mix(2.2, (0, 0.8, rec("metal_hit_02", 0.8, 0.5)), (0.75, 1.3, rec("bong1", 1.4, 0.42)), (0.75, 1.0, boom(1.0, 46, 0.18)), (0.8, 0.5, rec("break_02", 0.9, 0.6))), 1.4), 0.2))
    # ---- show
    t = T(0.05); save("tick", tail(band(noise(len(t)), 1500, 7000) * np.exp(-t / 0.005) + 0.5 * np.sin(2 * np.pi * 1400 * t) * np.exp(-t / 0.008), 0.01), 0.4)
    t = T(0.3); save("select", tail(modes(t, 420, PLATE[:6], 0.09) + 0.8 * np.sin(2 * np.pi * 95 * t) * np.exp(-t / 0.05) + 0.4 * band(noise(len(t)), 1500, 9000) * np.exp(-t / 0.006)), 0.6)
    announcer("three", "voice_three", 0.09, 0.76, 0.97, 1.3, 0.9)
    announcer("two", "voice_fortytwo", 0.485, 0.95, 0.97, 1.5, 0.9)
    announcer("one", "voice_fortyone", 0.53, 0.94, 0.97, 1.5, 0.9)
    announcer("activate", "voice_activator", 0.215, 0.892, 1.0, 1.5, 1.3)
    announcer("cease", "voice_ceasing", 0.08, 0.462, 0.97, 1.6, 1.3)


main()
