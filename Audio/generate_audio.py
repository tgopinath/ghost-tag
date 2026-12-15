"""
Ghost Tag — procedural audio (own work, no third-party samples).
Writes 16-bit mono WAVs into Assets/Audio/SFX and Assets/Audio/Music.

  python3 Audio/generate_audio.py

Everything is synthesised with numpy from oscillators, noise and envelopes, seeded so it is reproducible.
Style: bright, bouncy, cartoony party-game — short punchy SFX, a 120 BPM major-key battle loop, a calm menu loop.
"""
import os, wave
import numpy as np

SR = 44100
ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Audio")
rng = np.random.default_rng(42)


# ------------------------------------------------------------------ helpers
def t_axis(dur): return np.arange(int(SR * dur)) / SR

def sweep(f0, f1, dur, curve=1.0):
    """phase-accurate frequency sweep; returns phase array"""
    t = t_axis(dur); x = (t / dur) ** curve
    f = f0 + (f1 - f0) * x
    return 2 * np.pi * np.cumsum(f) / SR

def env(n, a=0.005, d=0.1, shape=4.0):
    """attack then exponential-ish decay over n samples"""
    t = np.arange(n) / SR
    att = np.clip(t / max(a, 1e-4), 0, 1)
    dec = np.exp(-np.maximum(t - a, 0) * shape / max(d, 1e-4))
    return att * dec

def adsr(n, a=0.01, d=0.08, s=0.6, r=0.1):
    e = np.full(n, s, dtype=float)
    na, nd, nr = int(a * SR), int(d * SR), int(r * SR)
    na = min(na, n); e[:na] = np.linspace(0, 1, na, endpoint=False)
    nd = min(nd, n - na); e[na:na + nd] = np.linspace(1, s, nd, endpoint=False)
    nr = min(nr, n); e[n - nr:] *= np.linspace(1, 0, nr)
    return e

def lowpass(x, cutoff):
    """one-pole low-pass (cutoff may be an array)"""
    cutoff = np.broadcast_to(np.asarray(cutoff, dtype=float), x.shape)
    a = 1 - np.exp(-2 * np.pi * cutoff / SR)
    y = np.empty_like(x); acc = 0.0
    for i in range(len(x)):
        acc += a[i] * (x[i] - acc); y[i] = acc
    return y

def highpass(x, cutoff): return x - lowpass(x, cutoff)

def noise(dur): return rng.uniform(-1, 1, int(SR * dur))

def square(phase, duty=0.5): return np.where((phase / (2 * np.pi)) % 1 < duty, 1.0, -1.0)

def tri(phase): return 2 * np.abs(2 * ((phase / (2 * np.pi)) % 1) - 1) - 1

def soft_clip(x, drive=1.5): return np.tanh(x * drive) / np.tanh(drive)

def norm(x, peak=0.9):
    m = np.max(np.abs(x)); return x * (peak / m) if m > 0 else x

def fade(x, ms_in=2, ms_out=8):
    x = x.copy(); a, b = int(SR * ms_in / 1000), int(SR * ms_out / 1000)
    if a: x[:a] *= np.linspace(0, 1, a)
    if b: x[-b:] *= np.linspace(1, 0, b)
    return x

def mix(*parts):
    n = max(len(p) for p in parts); out = np.zeros(n)
    for p in parts: out[:len(p)] += p
    return out

def place(buf, x, at):
    i = int(at * SR); j = min(len(buf), i + len(x)); buf[i:j] += x[:j - i]

def write(path, x, peak=0.9):
    x = norm(x, peak)
    os.makedirs(os.path.dirname(path), exist_ok=True)
    data = (np.clip(x, -1, 1) * 32767).astype(np.int16)
    with wave.open(path, "wb") as w:
        w.setnchannels(1); w.setsampwidth(2); w.setframerate(SR); w.writeframes(data.tobytes())
    print(f"  {os.path.relpath(path, ROOT):34s} {len(x) / SR:5.2f} s")

def note_hz(n): return 440.0 * 2 ** ((n - 69) / 12)   # MIDI note -> Hz


# ------------------------------------------------------------------ SFX
def sfx():
    out = os.path.join(ROOT, "SFX")

    # human dash: quick airy whoosh
    d = 0.25; n = noise(d)
    x = lowpass(highpass(n, 500), np.linspace(1500, 5000, len(n))) * env(len(n), 0.02, 0.18, 3)
    write(f"{out}/GT_Dash.wav", fade(x), 0.5)

    # ghost dash: ghostly swoosh with a wobbling tone
    d = 0.6; t = t_axis(d); n = noise(d)
    x = lowpass(highpass(n, 300), np.linspace(900, 2500, len(n))) * env(len(n), 0.08, 0.4, 2.5)
    x += 0.5 * np.sin(sweep(420, 900, d, 0.8) + 3 * np.sin(2 * np.pi * 7 * t)) * env(len(n), 0.08, 0.4, 2.5)
    write(f"{out}/GT_GhostDash.wav", fade(x, 5, 60), 0.55)

    # "boooo": low vibrato ghost voice with formant-ish filtering
    d = 1.3; t = t_axis(d)
    f = 200 + 40 * np.sin(2 * np.pi * 5.5 * t) - 60 * t
    ph = 2 * np.pi * np.cumsum(f) / SR
    voice = sum(np.sin(k * ph) / k for k in range(1, 7))
    voice = lowpass(voice, 900) * adsr(len(t), 0.15, 0.1, 0.85, 0.4)
    write(f"{out}/GT_Boo.wav", fade(voice, 10, 120), 0.7)

    # capture: sparkly magical zap (rising arpeggio of bell tones)
    buf = np.zeros(int(SR * 0.9))
    for i, m in enumerate([72, 76, 79, 84, 88]):
        tt = t_axis(0.5); ph = 2 * np.pi * note_hz(m) * tt
        place(buf, (np.sin(ph) + 0.4 * np.sin(2.76 * ph)) * env(len(tt), 0.002, 0.3, 4) * 0.5, i * 0.06)
    place(buf, highpass(noise(0.5), 4000) * env(int(SR * 0.5), 0.005, 0.3, 4) * 0.3, 0)
    write(f"{out}/GT_Capture.wav", fade(buf, 0, 80), 0.7)

    # cartoon scream "eek!": fast upward pitch sweep with vowel-ish harmonics
    d = 0.45; t = t_axis(d)
    ph = sweep(500, 1300, d, 0.4) + 0.6 * np.sin(2 * np.pi * 28 * t)
    x = (np.sin(ph) + 0.6 * np.sin(2 * ph) + 0.3 * np.sin(3 * ph)) * adsr(len(t), 0.01, 0.05, 0.8, 0.12)
    write(f"{out}/GT_Scream.wav", fade(lowpass(x, 3500)), 0.6)

    # flashlight click
    d = 0.06; t = t_axis(d)
    x = highpass(noise(d), 2000) * env(len(t), 0.0005, 0.015, 6) + np.sin(2 * np.pi * 2400 * t) * env(len(t), 0.0005, 0.02, 6) * 0.4
    write(f"{out}/GT_LightOn.wav", fade(x, 0, 5), 0.5)

    # stun: electric dazzle zap + bright ring
    d = 0.6; t = t_axis(d)
    zap = square(sweep(1800, 300, d, 0.5), 0.3) * env(len(t), 0.001, 0.25, 3) * 0.5
    ring = np.sin(2 * np.pi * 1320 * t) * env(len(t), 0.005, 0.45, 3) * 0.5
    write(f"{out}/GT_Stun.wav", fade(lowpass(zap, 5000) + ring, 0, 60), 0.6)

    # thunder: long low rumble with a crack
    d = 3.2; t = t_axis(d)
    crack = highpass(noise(0.3), 1200) * env(int(SR * 0.3), 0.002, 0.2, 3)
    rumble = lowpass(noise(d), 180) * np.minimum(1, t / 0.2) * np.exp(-t * 0.9)
    x = np.zeros(int(SR * d)); place(x, crack * 0.6, 0.05); x += rumble * 1.4
    write(f"{out}/GT_Thunder.wav", fade(soft_clip(x, 1.5), 5, 300), 0.8)

    # creaky door: slow scraping pitch wobble
    d = 1.4; t = t_axis(d)
    f = 180 + 90 * np.sin(2 * np.pi * 0.6 * t) + 30 * rng.standard_normal(len(t)).cumsum() / SR * 40
    ph = 2 * np.pi * np.cumsum(np.clip(f, 80, 400)) / SR
    grit = (square(ph, 0.15) * 0.6 + np.sin(ph * 3) * 0.4) * (0.6 + 0.4 * (rng.random(len(t)) > 0.5))
    x = lowpass(grit, 2200) * adsr(len(t), 0.1, 0.1, 0.8, 0.3)
    write(f"{out}/GT_Creak.wav", fade(x, 10, 100), 0.45)

    # flicker: electrical buzz bursts
    d = 0.8; t = t_axis(d)
    gate = (np.sin(2 * np.pi * 9 * t + 2 * np.sin(2 * np.pi * 3 * t)) > 0.2).astype(float)
    x = (square(2 * np.pi * 120 * t, 0.5) * 0.4 + highpass(noise(d), 3000) * 0.2) * gate * env(len(t), 0.01, 0.6, 2)
    write(f"{out}/GT_Flicker.wav", fade(lowpass(x, 4000)), 0.4)

    # wind: 8 s seamless loop of soft howling
    d = 8.3; t = t_axis(d)
    x = lowpass(noise(d), 400 + 250 * np.sin(2 * np.pi * t / d * 2) ** 2) * 0.6
    x += 0.15 * np.sin(2 * np.pi * (330 + 40 * np.sin(2 * np.pi * 0.25 * t)) * t) * (0.5 + 0.5 * np.sin(2 * np.pi * t / d * 3))
    xf = int(SR * 0.3); x[:xf] = x[:xf] * np.linspace(0, 1, xf) + x[-xf:] * np.linspace(1, 0, xf); x = x[:-xf]
    write(f"{out}/GT_Wind.wav", x, 0.55)

    # shared UI/round sounds
    for name, hz, d in [("GT_Count", 660, 0.16), ("GT_Go", 990, 0.5)]:
        t = t_axis(d)
        x = sum(np.sin(2 * np.pi * h * t) * w for h, w in ([(hz, 1), (hz * 1.2, 0.7), (hz * 1.5, 0.6)] if name == "GT_Go" else [(hz, 1)]))
        write(f"{out}/{name}.wav", fade(lowpass(x * adsr(len(t), 0.005, 0.05, 0.7, d * 0.5), 5000)), 0.55)
    buf = np.zeros(int(SR * 2.0))
    for i, m in enumerate([60, 64, 67, 72]): place(buf, pluck(note_hz(m), 0.35, 0.9), i * 0.11)
    for m in [72, 76, 79, 84]: place(buf, pad(note_hz(m), 1.4, 0.35), 0.48)
    write(f"{out}/GT_Victory.wav", fade(buf, 0, 200), 0.8)
    buf = np.zeros(int(SR * 1.6))
    for i, m in enumerate([67, 63, 60]): place(buf, pluck(note_hz(m), 0.5 if i < 2 else 1.0, 0.8, bright=0.4), i * 0.28)
    write(f"{out}/GT_Defeat.wav", fade(buf, 0, 150), 0.7)
    d = 0.05; t = t_axis(d)
    x = np.sin(2 * np.pi * 1800 * t) * env(len(t), 0.0005, 0.03, 6)
    write(f"{out}/GT_Click.wav", fade(x, 0, 5), 0.45)


# ------------------------------------------------------------------ instruments
def pluck(hz, dur, vel=1.0, bright=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.5 * bright * np.sin(2 * ph) * np.exp(-t * 10) + 0.25 * bright * tri(3 * ph) * np.exp(-t * 18)
    return x * env(len(t), 0.003, dur * 0.7, 3) * vel

def pad(hz, dur, vel=1.0):
    t = t_axis(dur)
    x = sum(np.sin(2 * np.pi * hz * k * t + 0.3 * np.sin(2 * np.pi * 5 * t)) / k for k in (1, 2, 3))
    return x * adsr(len(t), min(0.08, dur * 0.3), 0.1, 0.7, min(0.25, dur * 0.4)) * vel

def bass(hz, dur, vel=1.0):
    t = t_axis(dur); ph = 2 * np.pi * hz * t
    x = np.sin(ph) + 0.35 * square(ph, 0.5) * np.exp(-t * 8)
    return lowpass(x, 900) * adsr(len(t), 0.004, 0.05, 0.75, 0.04) * vel

def kick():
    d = 0.22; return np.sin(sweep(140, 45, d, 0.4)) * env(int(SR * d), 0.001, 0.16, 3.5)

def snare():
    d = 0.18; n = highpass(noise(d), 1200) * env(int(SR * d), 0.001, 0.12, 4)
    body = np.sin(2 * np.pi * 190 * t_axis(d)) * env(int(SR * d), 0.001, 0.05, 4) * 0.5
    return n * 0.8 + body

def hat(open_=False):
    d = 0.12 if open_ else 0.04
    return highpass(noise(d), 7000) * env(int(SR * d), 0.0005, d * 0.6, 4) * 0.35


# ------------------------------------------------------------------ music
def theremin(hz, dur, vel=1.0):
    t = t_axis(dur); f = hz * (1 + 0.012 * np.sin(2 * np.pi * 5.5 * t))
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * adsr(len(t), 0.06, 0.1, 0.8, 0.12) * vel

def battle_loop():
    """Spooky-fun chase: 126 BPM, 16 bars, A minor swing with walking bass, plucky 'harpsichord' chords and a theremin tune."""
    bpm = 126; beat = 60 / bpm; bars = 16
    buf = np.zeros(int(SR * beat * 4 * bars))
    prog = [(45, [57, 60, 64]), (41, [53, 57, 60]), (40, [56, 59, 64]), (45, [57, 60, 64])]  # Am F E Am
    tune = [69, 72, 71, 69, 68, 69, 76, 74]
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for b in range(4):
            place(buf, kick() * (1 if b in (0, 2) else 0.5), t0 + b * beat)
            if b in (1, 3): place(buf, snare() * 0.4, t0 + b * beat)
            place(buf, hat() * 0.8, t0 + b * beat + beat * 0.66)          # swung hat
        walk = [root, root + 3, root + 7, root + 10]
        for b in range(4): place(buf, bass(note_hz(walk[b]), beat * 0.8, 0.6), t0 + b * beat)
        for b in (1, 3):
            for m in chord: place(buf, pluck(note_hz(m + 12), beat * 0.3, 0.16, bright=1.4), t0 + b * beat)
        if bar >= 4 and bar % 4 != 3:
            for e, m in enumerate(tune):
                if (e + bar) % 4 == 3: continue
                place(buf, theremin(note_hz(m + (12 if bar >= 12 else 0) - (1 if m % 12 == 8 and bar % 4 != 2 else 0)), beat * 0.55, 0.22), t0 + e * beat / 2)
    return buf

def menu_loop():
    """Calm spooky waltz-ish loop: 90 BPM pads, music-box plucks, soft theremin."""
    bpm = 90; beat = 60 / bpm; bars = 8
    total = int(SR * beat * 4 * bars)
    buf = np.zeros(total + SR * 2)
    prog = [(45, [57, 60, 64, 67]), (41, [53, 57, 60, 64]), (38, [57, 62, 65, 69]), (40, [56, 59, 64, 68])]
    for bar in range(bars):
        root, chord = prog[bar % 4]; t0 = bar * 4 * beat
        for m in chord: place(buf, pad(note_hz(m), beat * 4, 0.09), t0)
        place(buf, bass(note_hz(root), beat * 3.5, 0.3), t0)
        arp = chord + [chord[1] + 12]
        for e in range(8): place(buf, pluck(note_hz(arp[e % len(arp)] + 24), beat * 0.6, 0.1, bright=1.6), t0 + e * beat / 2)
        if bar % 2 == 1: place(buf, theremin(note_hz(chord[-1] + 12), beat * 3, 0.12), t0)
    tail = buf[total:]; buf = buf[:total]; buf[:len(tail)] += tail
    return buf


def main():
    print("SFX:"); sfx()
    print("Music:")
    out = os.path.join(ROOT, "Music")
    b = battle_loop(); write(f"{out}/GT_Battle.wav", b, 0.8)
    m = menu_loop(); write(f"{out}/GT_Menu.wav", m, 0.7)


if __name__ == "__main__":
    main()
