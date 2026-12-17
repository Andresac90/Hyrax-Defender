#!/usr/bin/env python3
"""
Synthesizes every sound and music track in Hyrax Defender, so the audio is
original, license-free and identical in both engines.

Rock hyrax calls follow the species' real repertoire (wail, chuck, snort,
squeak and tweet, plus alarm shrieks): the "wa-wa" wail is a harmonic call whose
vowel opens from "w" to "a", with the slight harshness of the real thing.

The hyrax calls made here are placeholders: tools/make_hyrax_calls.py replaces them
with clips cut from real rock hyrax recordings. Run both, in this order:
      python3 tools/make_audio.py && python3 tools/make_hyrax_calls.py
Writes WAV files (16-bit) to godot/assets/audio/game/ and unity/Assets/Resources/Audio/.
Needs numpy and scipy.
"""
import os
import wave

import numpy as np
from scipy import signal

SR = 44100
ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIRS = [os.path.join(ROOT, "godot", "assets", "audio", "game"),
            os.path.join(ROOT, "unity", "Assets", "Resources", "Audio")]
rng = np.random.default_rng(394)


# ------------------------------------------------------------------ basics

def t_axis(seconds):
    return np.arange(int(seconds * SR)) / SR


def silence(seconds):
    return np.zeros(int(seconds * SR))


def env_adsr(n, attack, decay, sustain, release):
    a, d, r = int(attack * SR), int(decay * SR), int(release * SR)
    s = max(n - a - d - r, 0)
    e = np.concatenate([np.linspace(0, 1, a, endpoint=False), np.linspace(1, sustain, d, endpoint=False),
                        np.full(s, sustain), np.linspace(sustain, 0, r)])
    return np.pad(e, (0, max(0, n - len(e))))[:n]


def env_perc(n, attack, decay_tau):
    t = np.arange(n) / SR
    a = max(int(attack * SR), 1)
    e = np.exp(-t / decay_tau)
    e[:a] *= np.linspace(0, 1, a)
    return e


def noise(n):
    return rng.standard_normal(n)


def bandpass(x, lo, hi, order=2):
    sos = signal.butter(order, [lo, hi], btype="band", fs=SR, output="sos")
    return signal.sosfilt(sos, x)


def lowpass(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype="low", fs=SR, output="sos"), x)


def highpass(x, f, order=2):
    return signal.sosfilt(signal.butter(order, f, btype="high", fs=SR, output="sos"), x)


def place(dst, src, at):
    i = int(at * SR)
    end = min(len(dst), i + len(src))
    if end > i:
        dst[i:end] += src[:end - i]
    return dst


def cat(*parts):
    return np.concatenate(parts)


def normalize(x, peak=0.9):
    m = np.max(np.abs(x))
    return x * (peak / m) if m > 0 else x


def soft_clip(x, drive=1.0):
    return np.tanh(x * drive) / np.tanh(drive)


def reverb(x, seconds=0.6, mix=0.2, damp=4000, stereo=False):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    channels = []
    for _ in range(2 if stereo else 1):
        ir = noise(n) * np.exp(-t * 6.9 / seconds)
        ir = lowpass(ir, damp)
        ir /= np.sqrt(np.sum(ir ** 2))
        wet = np.pad(signal.fftconvolve(x, ir), (0, 1))[:len(x) + n]
        dry = np.pad(x, (0, n))
        channels.append(dry * (1 - mix) + wet * mix * 0.6)
    return np.stack(channels, axis=1) if stereo else channels[0]


def harmonic_voice(f0, formants, harmonics=24, tilt=0.0, rough=0.0, breath=0.0):
    """A voiced call: a harmonic series shaped by (time-varying) formants.
    f0: array of fundamental frequency per sample.
    formants: list of (freq_array_or_float, bandwidth, gain)."""
    n = len(f0)
    phase = np.cumsum(2 * np.pi * f0 / SR)
    out = np.zeros(n)
    for k in range(1, harmonics + 1):
        fk = f0 * k
        amp = np.zeros(n)
        for freq, bw, gain in formants:
            amp += gain * np.exp(-0.5 * ((fk - freq) / bw) ** 2)
        amp *= k ** -tilt
        amp[fk > SR * 0.45] = 0
        out += amp * np.sin(k * phase + rng.uniform(0, 2 * np.pi))
    if rough > 0:  # harsh, slightly chaotic amplitude flutter
        flutter = lowpass(noise(n), 90) * 6
        out *= 1 + rough * np.clip(flutter, -1, 1)
    if breath > 0:
        b = noise(n)
        for freq, bw, gain in formants:
            centre = float(np.mean(freq))
            b2 = bandpass(noise(n), max(centre - bw * 1.5, 80), min(centre + bw * 1.5, SR * 0.45))
            out += breath * gain * b2 * 0.3
    return out


def glide(n, points):
    """Piecewise-linear curve through (fraction, value) points."""
    xs = [p[0] for p in points]
    ys = [p[1] for p in points]
    return np.interp(np.linspace(0, 1, n), xs, ys)


# ------------------------------------------------------------------ hyrax calls

def wa_syllable(base, length, open_amount=1.0, rough=0.25):
    n = int(length * SR)
    f0 = base * glide(n, [(0, 0.78), (0.25, 1.0), (0.6, 1.04), (1.0, 0.82)])
    f0 *= 1 + 0.015 * np.sin(2 * np.pi * 7.5 * np.arange(n) / SR)
    # "w" (lips rounded: low formants) opening into "a".
    f1 = glide(n, [(0, 700), (0.3, 1300 + 300 * open_amount), (0.8, 1400), (1, 1000)])
    f2 = glide(n, [(0, 1500), (0.3, 2500 + 400 * open_amount), (0.8, 2600), (1, 2000)])
    voice = harmonic_voice(f0, [(f1, 380, 1.0), (f2, 500, 0.6), (4200, 700, 0.18)],
                           harmonics=14, tilt=0.4, rough=rough, breath=0.25)
    return voice * env_adsr(n, 0.04, 0.08, 0.8, length * 0.45)


def hyrax_wawa(base, syllables, gap=0.07, rough=0.25):
    parts = []
    for i in range(syllables):
        drop = 1.0 - 0.06 * i
        length = 0.26 if i < syllables - 1 else 0.38
        parts.append(wa_syllable(base * drop, length, 1.0 - 0.15 * i, rough))
        parts.append(silence(gap))
    return reverb(cat(*parts), 0.5, 0.15)


def hyrax_twitter(base, chirps):
    out = silence(chirps * 0.075 + 0.25)
    for i in range(chirps):
        n = int(0.045 * SR)
        f0 = base * glide(n, [(0, 0.85), (0.5, 1.15), (1, 0.95)]) * (1 + 0.04 * rng.standard_normal())
        chirp = harmonic_voice(f0, [(f0 * 1.0, 600, 1.0), (f0 * 2, 900, 0.3)], harmonics=4, tilt=0.5)
        place(out, chirp * env_adsr(n, 0.005, 0.01, 0.7, 0.02), i * 0.075 + rng.uniform(0, 0.012))
    return reverb(out, 0.4, 0.12)


def hyrax_squeak(base, count=2):
    out = silence(0.5)
    for i in range(count):
        n = int(0.09 * SR)
        f0 = base * glide(n, [(0, 0.7), (0.6, 1.25), (1, 1.1)])
        s = harmonic_voice(f0, [(f0 * 1.1, 700, 1.0), (f0 * 2.1, 900, 0.35)], harmonics=5, tilt=0.6)
        place(out, s * env_adsr(n, 0.006, 0.02, 0.7, 0.04), i * 0.13)
    return reverb(out, 0.4, 0.12)


def hyrax_alarm(base, repeats=1):
    out = silence(0.5 * repeats + 0.3)
    for i in range(repeats):
        n = int(0.32 * SR)
        f0 = base * glide(n, [(0, 1.15), (0.15, 1.2), (1, 0.82)])
        s = harmonic_voice(f0, [(2600, 600, 1.0), (4200, 900, 0.5), (1400, 400, 0.4)],
                           harmonics=10, tilt=0.2, rough=0.7, breath=0.4)
        place(out, s * env_adsr(n, 0.01, 0.05, 0.75, 0.15), i * 0.42)
    return reverb(out, 0.5, 0.15)


def hyrax_scream(base):
    # The "expiring" shriek: long, harsh, falling away.
    n = int(0.75 * SR)
    f0 = base * glide(n, [(0, 1.1), (0.15, 1.2), (0.6, 0.85), (1, 0.55)])
    f0 *= 1 + 0.03 * np.sin(2 * np.pi * 11 * np.arange(n) / SR)
    s = harmonic_voice(f0, [(2300, 700, 1.0), (3800, 900, 0.5), (1200, 500, 0.5)],
                       harmonics=12, tilt=0.25, rough=0.9, breath=0.5)
    return reverb(s * env_adsr(n, 0.01, 0.1, 0.8, 0.4), 0.6, 0.18)


def hyrax_snort():
    n = int(0.2 * SR)
    pulses = 0.6 + 0.4 * np.sin(2 * np.pi * 95 * np.arange(n) / SR) ** 2
    s = bandpass(noise(n), 350, 2200) * pulses * env_perc(n, 0.005, 0.06)
    s += bandpass(noise(n), 2500, 6000) * env_perc(n, 0.002, 0.02) * 0.3
    return reverb(s, 0.3, 0.1)


def hyrax_chuck(base, count=3):
    out = silence(count * 0.16 + 0.2)
    for i in range(count):
        n = int(0.07 * SR)
        f0 = np.full(n, base) * glide(n, [(0, 1.1), (1, 0.85)])
        s = harmonic_voice(f0, [(900, 500, 1.0), (2000, 700, 0.5)], harmonics=20, tilt=0.1, rough=0.8, breath=0.6)
        place(out, s * env_perc(n, 0.004, 0.025), i * 0.16)
    return reverb(out, 0.4, 0.12)


# ------------------------------------------------------------------ predators

def growl(base=110, length=0.9, roar=False):
    n = int(length * SR)
    f0 = base * glide(n, [(0, 0.9), (0.3, 1.15 if roar else 1.0), (1, 0.8)])
    f0 *= 1 + 0.08 * lowpass(noise(n), 30) * 5
    s = harmonic_voice(f0, [(500 if roar else 350, 250, 1.0), (1100, 400, 0.6), (2400, 600, 0.25)],
                       harmonics=40, tilt=0.3, rough=1.0, breath=0.8)
    s *= 1 + 0.5 * np.sin(2 * np.pi * 24 * np.arange(n) / SR)
    return reverb(soft_clip(normalize(s * env_adsr(n, 0.06, 0.1, 0.85, length * 0.4)), 2.0), 0.6, 0.18)


def eagle_screech():
    n = int(0.7 * SR)
    f0 = 2300 * glide(n, [(0, 0.85), (0.1, 1.08), (0.5, 1.0), (1, 0.75)])
    f0 *= 1 + 0.02 * np.sin(2 * np.pi * 30 * np.arange(n) / SR)
    s = harmonic_voice(f0, [(2600, 800, 1.0), (5000, 1200, 0.4)], harmonics=6, tilt=0.3, rough=0.6, breath=0.3)
    return reverb(s * env_adsr(n, 0.02, 0.08, 0.8, 0.35), 0.8, 0.22)


def snake_hiss():
    n = int(0.9 * SR)
    s = highpass(noise(n), 3500) * env_adsr(n, 0.08, 0.1, 0.8, 0.4)
    return reverb(s, 0.3, 0.1)


def elephant_trumpet():
    n = int(1.0 * SR)
    f0 = 380 * glide(n, [(0, 0.8), (0.15, 1.15), (0.7, 1.2), (1, 0.9)])
    f0 *= 1 + 0.03 * np.sin(2 * np.pi * 9 * np.arange(n) / SR)
    s = harmonic_voice(f0, [(900, 400, 1.0), (1800, 600, 0.8), (3200, 900, 0.4)], harmonics=20, tilt=0.15, rough=0.5)
    return reverb(soft_clip(normalize(s * env_adsr(n, 0.05, 0.1, 0.85, 0.3)), 1.5), 0.9, 0.22)


def hippo_grunt():
    out = silence(1.0)
    for i in range(3):
        n = int(0.18 * SR)
        f0 = np.full(n, 80.0 - i * 6)
        s = harmonic_voice(f0, [(300, 200, 1.0), (700, 300, 0.4)], harmonics=30, tilt=0.4, rough=0.8, breath=0.5)
        place(out, s * env_perc(n, 0.01, 0.07), i * 0.2)
    return reverb(out, 0.5, 0.15)


# ------------------------------------------------------------------ game effects

def bell(freq, length, partials=((1, 1), (2.76, 0.4), (5.4, 0.2), (8.93, 0.1)), tau=0.35):
    t = t_axis(length)
    out = sum(a * np.sin(2 * np.pi * freq * r * t) * np.exp(-t / (tau / r ** 0.5)) for r, a in partials)
    return out * env_perc(len(t), 0.002, 10)


def marimba(freq, length=0.6, tau=0.18):
    t = t_axis(length)
    out = np.sin(2 * np.pi * freq * t) + 0.35 * np.sin(2 * np.pi * freq * 4 * t) * np.exp(-t / 0.03)
    out += 0.12 * np.sin(2 * np.pi * freq * 10 * t) * np.exp(-t / 0.01)
    return out * env_perc(len(t), 0.002, tau)


def kalimba(freq, length=1.0):
    t = t_axis(length)
    out = np.sin(2 * np.pi * freq * t) * np.exp(-t / 0.5)
    out += 0.3 * np.sin(2 * np.pi * freq * 5.4 * t) * np.exp(-t / 0.06)
    out += 0.15 * np.sin(2 * np.pi * freq * 2.01 * t) * np.exp(-t / 0.2)
    return out * env_perc(len(t), 0.002, 10)


def pop(f_from=900, f_to=200, length=0.12):
    n = int(length * SR)
    f = np.geomspace(f_from, f_to, n)
    return np.sin(np.cumsum(2 * np.pi * f / SR)) * env_perc(n, 0.001, length / 4)


def thud(freq=60, length=0.4):
    n = int(length * SR)
    f = np.geomspace(freq * 2.5, freq, n)
    return np.sin(np.cumsum(2 * np.pi * f / SR)) * env_perc(n, 0.002, length / 4)


def sparkle(length=0.5, count=8, lo=2500, hi=6000):
    out = silence(length + 0.3)
    for i in range(count):
        place(out, bell(rng.uniform(lo, hi), 0.25, tau=0.08) * rng.uniform(0.3, 0.7), rng.uniform(0, length))
    return out


def click(freq=3000, length=0.03):
    n = int(length * SR)
    return bandpass(noise(n), freq * 0.6, min(freq * 1.6, 20000)) * env_perc(n, 0.0005, length / 5)


def note(name):
    names = {"C": -9, "C#": -8, "D": -7, "D#": -6, "E": -5, "F": -4, "F#": -3, "G": -2, "G#": -1, "A": 0, "A#": 1, "B": 2}
    pitch, octave = name[:-1], int(name[-1])
    return 440.0 * 2 ** ((names[pitch] + 12 * (octave - 4)) / 12)


def arpeggio(notes, step, voice=bell, length=0.8):
    out = silence(step * len(notes) + length)
    for i, n in enumerate(notes):
        place(out, voice(note(n), length), i * step)
    return out


def add(*parts):
    """Mixes sounds of any length (each part is a sound or (sound, start_seconds, gain))."""
    items = [(p, 0.0, 1.0) if isinstance(p, np.ndarray) else (p[0], p[1], p[2] if len(p) > 2 else 1.0) for p in parts]
    n = max(int(at * SR) + len(x) for x, at, _ in items)
    out = np.zeros(n)
    for x, at, gain in items:
        place(out, x * gain, at)
    return out


def sfx_bank():
    s = {}
    s["tag"] = add((pop(1400, 400, 0.08), 0, 0.8), (sparkle(0.12, 4, 3000, 6500), 0, 0.5))
    s["tag_bonus"] = add((pop(1600, 500, 0.08), 0, 0.7), (arpeggio(["E6", "G#6", "B6", "E7"], 0.05), 0, 0.55))
    s["rush_stopped"] = add(thud(70, 0.4), (arpeggio(["A5", "C#6", "E6", "A6"], 0.06), 0, 0.5))
    crash = lowpass(noise(int(0.8 * SR)), 900) * env_perc(int(0.8 * SR), 0.003, 0.18)
    debris = silence(0.8)
    for _ in range(14):
        place(debris, click(rng.uniform(1500, 4000), 0.04) * rng.uniform(0.2, 0.6), rng.uniform(0.02, 0.5))
    s["rock_crash"] = reverb(add((crash, 0, 1.2), (thud(45, 0.6), 0, 1.2), debris), 0.6, 0.2)
    n = int(1.1 * SR)
    f = np.geomspace(1900, 700, n)
    s["rock_fall"] = np.sin(np.cumsum(2 * np.pi * f / SR)) * env_adsr(n, 0.2, 0.1, 0.8, 0.2) * 0.35 + \
        bandpass(noise(n), 500, 1500) * env_adsr(n, 0.3, 0.1, 0.6, 0.2) * 0.2
    s["pod_appear"] = reverb(add(sparkle(0.4, 10, 3000, 7000), (arpeggio(["C7", "G6"], 0.07, bell, 0.5), 0, 0.3)), 0.6, 0.25)
    s["pod_collect"] = reverb(add((arpeggio(["C6", "E6", "G6", "C7", "E7"], 0.055, bell, 0.7), 0, 0.7),
                                  (sparkle(0.5, 12), 0, 0.4)), 0.8, 0.25)
    s["extra_life"] = reverb(arpeggio(["G5", "C6", "E6", "G6", "E6", "G6", "C7"], 0.07, marimba, 0.5), 0.7, 0.2)
    s["life_lost"] = reverb(add(thud(55, 0.5), (arpeggio(["E5", "C5", "A4"], 0.14, lambda f, l: marimba(f, l, 0.3), 0.7), 0, 0.7)), 0.7, 0.2)
    s["combo_up"] = arpeggio(["A5", "E6", "A6"], 0.045, marimba, 0.35) * 0.8
    s["reload"] = add(click(2000, 0.05), (click(1200, 0.06), 0.16, 0.9), (bell(1800, 0.2, tau=0.05), 0.17, 0.3))
    s["dry_fire"] = click(2500, 0.04) * 0.8
    s["ui_click"] = marimba(note("E6"), 0.15, 0.05)
    s["ui_hover"] = marimba(note("A6"), 0.1, 0.03) * 0.4
    # Set pieces.
    roll = silence(1.4)
    for i in range(18):
        place(roll, thud(110 + i * 3, 0.15) * (0.4 + i / 25), i * 0.055)
    horn_n = int(0.7 * SR)
    horn = harmonic_voice(np.full(horn_n, note("D4")) * glide(horn_n, [(0, 0.94), (0.15, 1.0), (1, 1.0)]),
                          [(800, 400, 1.0), (1600, 600, 0.5)], harmonics=16, tilt=0.4, rough=0.1)
    horn *= env_adsr(horn_n, 0.05, 0.1, 0.8, 0.2)
    s["stampede"] = reverb(add(roll, (horn, 0.65, 0.6)), 0.8, 0.2)
    s["final_stretch"] = reverb(add(arpeggio(["D5", "F#5", "A5", "D6"], 0.09, marimba, 0.6), (horn, 0.27, 0.4)), 0.8, 0.2)
    chord = sum(kalimba(note(n), 1.6) for n in ("C5", "E5", "G5", "C6")) * 0.35
    s["stage_clear"] = reverb(add(arpeggio(["C5", "E5", "G5", "C6"], 0.12, marimba, 0.7), (chord, 0.5), (sparkle(0.6, 10), 0.5)), 1.2, 0.25)
    s["game_over"] = reverb(arpeggio(["A4", "E4", "C4", "A3"], 0.22, lambda f, l: marimba(f, l, 0.4), 1.0), 1.2, 0.25)
    m = int(0.18 * SR)
    s["miss"] = bandpass(noise(m), 600, 2500) * env_adsr(m, 0.03, 0.05, 0.5, 0.1) * 0.4
    return s


# ------------------------------------------------------------------ music

def drum_kick():
    return thud(52, 0.35) * 1.1


def drum_slap():
    n = int(0.12 * SR)
    return add((bandpass(noise(n), 800, 5000) * env_perc(n, 0.001, 0.025), 0, 0.8), (pop(500, 300, 0.08), 0, 0.4))


def drum_tone(freq=190):
    n = int(0.25 * SR)
    f = np.geomspace(freq * 1.4, freq, n)
    return np.sin(np.cumsum(2 * np.pi * f / SR)) * env_perc(n, 0.002, 0.08) * 0.8


def shaker():
    n = int(0.06 * SR)
    return highpass(noise(n), 6000) * env_adsr(n, 0.01, 0.01, 0.5, 0.03) * 0.25


def bass(freq, length):
    t = t_axis(length)
    x = np.sin(2 * np.pi * freq * t) + 0.3 * np.sin(2 * np.pi * freq * 2 * t) + 0.15 * signal.sawtooth(2 * np.pi * freq * t)
    return lowpass(x, 600) * env_adsr(len(t), 0.01, 0.1, 0.7, 0.08)


def pad(freqs, length):
    t = t_axis(length)
    x = np.zeros(len(t))
    for f in freqs:
        for detune in (-0.004, 0.0, 0.005):
            x += signal.sawtooth(2 * np.pi * f * (1 + detune) * t + rng.uniform(0, 6))
    return lowpass(x, 1400) * env_adsr(len(t), 0.4, 0.3, 0.8, 0.5) / (len(freqs) * 3)


CHORDS = {  # A minor savanna loop: Am - F - C - G
    "Am": ("A2", ["A3", "C4", "E4"]), "F": ("F2", ["F3", "A3", "C4"]),
    "C": ("C3", ["C4", "E4", "G4"]), "G": ("G2", ["G3", "B3", "D4"]),
    "Dm": ("D3", ["D4", "F4", "A4"]), "Em": ("E2", ["E3", "G3", "B3"]),
}
PENTA = ["A4", "C5", "D5", "E5", "G5", "A5", "C6", "D6", "E6"]


def render_track(bpm, bars, progression, energy, seed, lead_voice=marimba, length_bars=None):
    """A looping groove; the tail wraps round to the start so the loop is seamless."""
    local = np.random.default_rng(seed)
    beat = 60.0 / bpm
    bar = beat * 4
    total = bar * bars
    n = int(total * SR)
    L, R = np.zeros(n + SR * 3), np.zeros(n + SR * 3)

    def put(sound, at, gain=1.0, pan=0.0):
        place(L, sound * gain * (1 - max(pan, 0)), at)
        place(R, sound * gain * (1 + min(pan, 0)), at)

    # Melody motif: two-bar phrases, repeated with variation (A A' B A).
    motif = [local.choice(len(PENTA) - 3, p=None) for _ in range(8)]
    rhythm = [0, 0.75, 1.5, 2, 3, 3.5, 4.5, 5.5, 6, 7]
    for b in range(bars):
        chord = progression[b % len(progression)]
        root, tones = CHORDS[chord]
        t0 = b * bar
        section = (b // 4) % 4
        # Drums.
        for k in range(4):
            if energy >= 1 or k % 2 == 0:
                put(drum_kick(), t0 + k * beat, 0.9 if k % 2 == 0 else 0.6)
            if energy >= 1:
                put(drum_slap(), t0 + k * beat + beat * 0.5, 0.45 if k % 2 else 0.3, 0.3)
        for k in (1, 3):
            put(drum_tone(240), t0 + k * beat, 0.5, -0.4)
        if energy >= 1:
            put(drum_tone(170), t0 + 3.75 * beat, 0.35, -0.2)
        for k in range(16 if energy >= 1 else 8):
            step = beat / (4 if energy >= 1 else 2)
            put(shaker(), t0 + k * step, (1.0 if k % 2 else 0.6) * (0.9 if energy >= 1 else 0.6), 0.5)
        # Bass: syncopated root and fifth.
        f = note(root)
        for at, mul, ln in ((0, 1, 0.7), (0.75, 1, 0.3), (1.5, 1.5, 0.4), (2.5, 1, 0.5), (3.25, 2, 0.4)):
            put(bass(f * mul, ln * beat * 1.6), t0 + at * beat, 0.55 if energy >= 1 else 0.4)
        # Chords: marimba comping on the off-beats, a soft pad underneath.
        put(pad([note(x) for x in tones], bar), t0, 0.35 if energy < 1 else 0.25)
        for at in (0.5, 1.5, 2.25, 3.5):
            for x in tones:
                put(marimba(note(x) * 2, 0.3, 0.1), t0 + at * beat, 0.12, 0.35)
        # Lead.
        if energy >= 1 or section != 0:
            phrase = b % 2
            for i, at in enumerate(rhythm):
                if at // 4 != phrase:
                    continue
                idx = motif[i % len(motif)]
                if section == 2:
                    idx = (idx + 2) % len(PENTA)
                if section == 3 and i % 3 == 2:
                    idx = min(idx + 1, len(PENTA) - 1)
                freq = note(PENTA[idx])
                put(lead_voice(freq, 0.6), t0 + (at - phrase * 4) * beat, 0.42 if energy >= 1 else 0.38, -0.15)
                if energy >= 1 and section >= 2:
                    put(kalimba(freq * 2, 0.6), t0 + (at - phrase * 4) * beat + beat * 0.25, 0.12, 0.4)

    st = np.stack([L, R], axis=1)
    wet = reverb(st[:, 0], 1.4, 0.18, 3500)
    wet_r = reverb(st[:, 1], 1.4, 0.18, 3500)
    out = np.stack([wet[:len(L)], wet_r[:len(R)]], axis=1)
    loop = out[:n].copy()
    loop[:len(out) - n] += out[n:]  # wrap the tail so the loop is seamless
    return soft_clip(normalize(loop, 0.8), 1.2) * 0.85


def ambience(seconds=24.0):
    n = int(seconds * SR)
    wind = lowpass(np.cumsum(noise(n)) * 0.01, 500)
    wind = highpass(wind, 40)
    wind *= 0.6 + 0.4 * np.sin(2 * np.pi * np.arange(n) / n * 3) ** 2
    out = normalize(wind, 0.25)
    # Birds and insects.
    for _ in range(int(seconds * 1.3)):
        at = rng.uniform(0, seconds - 1)
        f = rng.uniform(2500, 5000)
        chirps = rng.integers(2, 6)
        for c in range(chirps):
            m = int(0.06 * SR)
            ff = f * glide(m, [(0, 0.9), (0.5, 1.2), (1, 1.0)])
            place(out, np.sin(np.cumsum(2 * np.pi * ff / SR)) * env_adsr(m, 0.01, 0.01, 0.6, 0.03) * rng.uniform(0.02, 0.06), at + c * 0.09)
    st = np.stack([out, np.roll(out, int(0.013 * SR))], axis=1)
    fade = int(0.5 * SR)  # cross-fade the ends for a seamless loop
    st[:fade] = st[:fade] * np.linspace(0, 1, fade)[:, None] + st[-fade:] * np.linspace(1, 0, fade)[:, None]
    return st[:-fade]


# ------------------------------------------------------------------ output

def write_wav(name, data, peak=0.9):
    data = np.asarray(data, float)
    if data.ndim == 1:
        data = normalize(data, peak)
    data = np.clip(data, -1, 1)
    pcm = (data * 32767).astype("<i2")
    channels = 1 if data.ndim == 1 else data.shape[1]
    for d in OUT_DIRS:
        os.makedirs(d, exist_ok=True)
        with wave.open(os.path.join(d, name + ".wav"), "wb") as w:
            w.setnchannels(channels)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(pcm.tobytes())


def main():
    sounds = {}
    for i, (base, syl) in enumerate(((720, 2), (860, 2), (980, 3), (800, 3), (1080, 2))):
        sounds[f"hyrax_wawa_{i + 1}"] = hyrax_wawa(base, syl)
    for i, (base, chirps) in enumerate(((2600, 6), (3000, 8), (2300, 5))):
        sounds[f"hyrax_twitter_{i + 1}"] = hyrax_twitter(base, chirps)
    for i, (base, count) in enumerate(((1700, 2), (2000, 3), (1500, 2))):
        sounds[f"hyrax_squeak_{i + 1}"] = hyrax_squeak(base, count)
    for i, (base, rep) in enumerate(((1500, 1), (1700, 2), (1350, 2))):
        sounds[f"hyrax_alarm_{i + 1}"] = hyrax_alarm(base, rep)
    for i, base in enumerate((1250, 1450)):
        sounds[f"hyrax_scream_{i + 1}"] = hyrax_scream(base)
    for i in range(3):
        sounds[f"hyrax_snort_{i + 1}"] = hyrax_snort()
    for i, (base, count) in enumerate(((240, 3), (280, 2))):
        sounds[f"hyrax_chuck_{i + 1}"] = hyrax_chuck(base, count)
    sounds["growl_1"] = growl(105, 0.9)
    sounds["growl_2"] = growl(125, 0.7)
    sounds["roar"] = growl(95, 1.2, roar=True)
    sounds["eagle_screech"] = eagle_screech()
    sounds["snake_hiss"] = snake_hiss()
    sounds["elephant_trumpet"] = elephant_trumpet()
    sounds["hippo_grunt"] = hippo_grunt()
    sounds.update(sfx_bank())
    for name, data in sounds.items():
        write_wav(name, data)
    print(f"{len(sounds)} sound effects")

    write_wav("music_level", render_track(124, 16, ["Am", "F", "C", "G"], 1, 7))
    write_wav("music_menu", render_track(96, 8, ["Am", "F", "C", "Em"], 0, 11, kalimba))
    write_wav("ambience", ambience())
    print("music and ambience done")


if __name__ == "__main__":
    main()
