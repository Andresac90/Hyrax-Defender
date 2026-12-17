#!/usr/bin/env python3
"""
Cuts the game's hyrax sounds out of two real rock hyrax field recordings
(tools/source_audio), replacing the synthesized calls from make_audio.py.

Sources (both free to reuse):
  * "The vocalisations of a male rock hyrax in the Ein Gedi Natural Reserve",
    by Lee Koren, CC BY (credit required: see the in-game credits and README).
    https://www.eurekalert.org/multimedia/955182
  * "SHAFAN.wav" (rock hyrax calls), by mamushkin on Freesound, CC0.
    https://freesound.org/people/mamushkin/sounds/85182/

Each clip is cut with a little padding, cleaned with a simple spectral noise gate,
band-limited, faded and normalized. Some are pitched up (played faster) for the
small, squeaky "awawa" voice of a young hyrax.

Run after make_audio.py:  python3 tools/make_hyrax_calls.py   (needs numpy, scipy, ffmpeg)
"""
import os
import subprocess
import wave

import numpy as np
from scipy import signal

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(HERE)
SOURCES = os.path.join(HERE, "source_audio")
OUT_DIRS = [os.path.join(ROOT, "godot", "assets", "audio", "game"),
            os.path.join(ROOT, "unity", "Assets", "Resources", "Audio")]
EIN_GEDI = "hyrax_eingedi_lee_koren_ccby.wav"
SHAFAN = "hyrax_shafan_mamushkin_cc0.mp3"


def load(name):
    raw = subprocess.run(["ffmpeg", "-v", "quiet", "-i", os.path.join(SOURCES, name), "-ac", "1", "-ar", str(SR),
                          "-f", "s16le", "-"], capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype="<i2").astype(float) / 32768.0


def denoise(x, noise_clip, strength=1.25):
    """Spectral gate: subtract the background hiss measured in a quiet stretch."""
    f, t, z = signal.stft(x, SR, nperseg=1024)
    _, _, nz = signal.stft(noise_clip, SR, nperseg=1024)
    profile = np.mean(np.abs(nz), axis=1, keepdims=True) * strength
    mag = np.abs(z)
    gain = np.clip((mag - profile) / np.maximum(mag, 1e-9), 0.0, 1.0)
    gain = signal.convolve2d(gain, np.ones((3, 5)) / 15, mode="same")  # smooth, avoids "musical noise"
    _, y = signal.istft(z * gain, SR, nperseg=1024)
    return y[:len(x)]


def band(x, lo, hi):
    return signal.sosfiltfilt(signal.butter(4, [lo, hi], btype="band", fs=SR, output="sos"), x)


def pitch(x, factor):
    """Plays the clip `factor` times faster (higher and shorter, like a smaller animal)."""
    if abs(factor - 1.0) < 1e-3:
        return x
    n = int(len(x) / factor)
    return signal.resample(x, n)


def fade(x, fin=0.01, fout=0.06):
    a, b = int(fin * SR), int(fout * SR)
    x = x.copy()
    x[:a] *= np.linspace(0, 1, a)
    x[-b:] *= np.linspace(1, 0, b)
    return x


def room(x, seconds=0.35, mix=0.12):
    n = int(seconds * SR)
    t = np.arange(n) / SR
    rng = np.random.default_rng(5)
    ir = rng.standard_normal(n) * np.exp(-t * 6.9 / seconds)
    ir /= np.sqrt(np.sum(ir ** 2))
    wet = np.pad(signal.fftconvolve(x, ir), (0, 1))[:len(x) + n]
    return np.pad(x, (0, n)) * (1 - mix) + wet * mix * 0.6


def write(name, x, peak=0.92):
    x = x / max(np.max(np.abs(x)), 1e-9) * peak
    pcm = (np.clip(x, -1, 1) * 32767).astype("<i2")
    for d in OUT_DIRS:
        with wave.open(os.path.join(d, name + ".wav"), "wb") as w:
            w.setnchannels(1)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(pcm.tobytes())


def clip(src, start, end, lo=300, hi=12000, speed=1.0, pad=0.05):
    seg = src["audio"][max(0, int((start - pad) * SR)):int((end + pad) * SR)]
    seg = denoise(seg, src["noise"])
    seg = band(seg, lo, hi)
    seg = pitch(seg, speed)
    return room(fade(seg))


def cat(*parts, gap=0.06):
    out = []
    for p in parts:
        out += [p, np.zeros(int(gap * SR))]
    return np.concatenate(out)


def split_bouts(x, gap=0.3, longest=1.6):
    """Cuts a long recording into separate call bouts at the quiet gaps between them."""
    hop = SR // 100
    env = np.sqrt(np.convolve(x ** 2, np.ones(hop * 2) / (hop * 2), "same"))[::hop]
    loud = env > env.max() * 0.12
    bouts, i, quiet = [], 0, int(gap * 100)
    while i < len(loud):
        if not loud[i]:
            i += 1
            continue
        j = i
        while j < len(loud) and loud[j:j + quiet].any() and (j - i) < longest * 100:
            j += 1
        start, end = max(0, (i - 3) * hop), min(len(x), (j + 4) * hop)
        if end - start > 0.15 * SR:
            bouts.append(x[start:end])
        i = j
    return bouts


def main():
    ein = load(EIN_GEDI)
    sha = load(SHAFAN)
    # Quiet stretches of each recording, for the noise profile.
    sources = {
        "ein": {"audio": ein, "noise": ein[int(2.0 * SR):int(4.5 * SR)]},
        "sha": {"audio": sha, "noise": sha[int(2.0 * SR):int(10.0 * SR)]},
    }
    E, S = sources["ein"], sources["sha"]

    sounds = {
        # The "awawa": the male's ringing wails (two-part ones are the classic "awa-wa").
        "hyrax_wawa_1": clip(E, 11.83, 13.19, speed=1.0),
        "hyrax_wawa_2": clip(E, 19.64, 20.98, speed=1.0),
        "hyrax_wawa_3": clip(E, 0.26, 0.94, speed=1.0),
        "hyrax_wawa_4": clip(E, 5.30, 6.41, speed=1.0),
        "hyrax_wawa_5": cat(clip(E, 12.81, 13.19, speed=1.0), clip(E, 20.58, 20.98, speed=1.0)),
        # Alarm: short, sharp shrieks.
        "hyrax_alarm_1": clip(E, 12.81, 13.19, speed=1.0),
        "hyrax_alarm_2": clip(E, 20.58, 20.98, speed=1.0),
        "hyrax_alarm_3": cat(clip(E, 12.81, 13.19, speed=1.0), clip(E, 12.81, 13.19, speed=1.04), gap=0.05),
        # Caught: the long call, slowed a touch so it sounds desperate.
        "hyrax_scream_1": clip(E, 28.15, 29.98, speed=1.0),
        "hyrax_scream_2": clip(E, 5.30, 6.41, speed=1.0),
        # Chucks: the rhythmic "chuck chuck chuck".
        "hyrax_chuck_1": clip(S, 12.40, 13.80, lo=250),
        "hyrax_chuck_2": clip(S, 32.95, 34.75, lo=250),
        # Twitters: chuck series played higher and faster, like chattering pups.
        "hyrax_twitter_1": clip(S, 33.50, 34.75, lo=250, speed=1.15),
        "hyrax_twitter_2": clip(S, 96.60, 97.40, lo=250, speed=1.15),
        "hyrax_twitter_3": clip(S, 102.00, 102.70, lo=250, speed=1.15),
        # Happy squeaks when saved: small "awa"s, pitched up to sound young and cute.
        "hyrax_squeak_1": clip(E, 12.81, 13.19, speed=1.12),
        "hyrax_squeak_2": clip(E, 20.58, 20.98, speed=1.12),
        "hyrax_squeak_3": cat(clip(S, 33.55, 33.72, lo=250, speed=1.15), clip(S, 34.02, 34.19, lo=250, speed=1.15), gap=0.04),
        # Snorts: the low, rough calls.
        "hyrax_snort_1": clip(S, 14.04, 14.65, lo=200),
        "hyrax_snort_2": clip(S, 50.11, 50.86, lo=200),
        "hyrax_snort_3": clip(S, 59.56, 60.05, lo=200),
    }
    # The meme "awawa": a quick run of the same short shriek, wa-wa-wa-wa, built from
    # real syllables (each a slice of a real call), slightly varied like a real bout.
    syllables = [clip(E, 12.81, 13.0, speed=1.0, pad=0.02), clip(E, 20.58, 20.78, speed=1.0, pad=0.02),
                 clip(E, 0.30, 0.50, speed=1.0, pad=0.02), clip(E, 11.9, 12.1, speed=1.0, pad=0.02)]
    rng = np.random.default_rng(394)
    for n, count in enumerate((4, 5, 3, 6), start=1):
        parts = [pitch(syllables[(i + n) % len(syllables)], 1.0 + rng.uniform(-0.03, 0.05) + 0.02 * i) for i in range(count)]
        sounds[f"hyrax_awawa_{n}"] = cat(*parts, gap=0.035)

    # Your own clips (recorded yourself or used with permission) override the main calls:
    # drop .wav/.mp3/.m4a files in tools/source_audio/awawa/ and run this script again.
    own = os.path.join(SOURCES, "awawa")
    if os.path.isdir(own):
        files = sorted(f for f in os.listdir(own) if f.lower().endswith((".wav", ".mp3", ".m4a", ".ogg")))
        bouts = []
        for f in files:
            bouts += split_bouts(load(os.path.join("awawa", f)))
        for i, bout in enumerate(bouts[:6]):
            sounds[f"hyrax_awawa_{i + 1}"] = room(fade(band(bout, 200, 12000)), mix=0.06)
        if bouts:
            print(f"using {min(len(bouts), 6)} awawa bouts from your own clips")

    for name, x in sounds.items():
        write(name, x)
    print(f"{len(sounds)} hyrax sounds from real recordings")

    # Distant real calls in the ambience loop.
    path = os.path.join(OUT_DIRS[0], "ambience.wav")
    with wave.open(path, "rb") as w:
        channels = w.getnchannels()
        amb = np.frombuffer(w.readframes(w.getnframes()), dtype="<i2").astype(float).reshape(-1, channels) / 32768.0
    amb = amb.copy()
    distant = [clip(E, 11.83, 13.19, speed=1.1), clip(S, 32.95, 34.75, lo=250), clip(E, 19.64, 20.98, speed=1.05),
               clip(S, 50.11, 50.86, lo=200)]
    for i, call in enumerate(distant):
        call = signal.sosfiltfilt(signal.butter(2, 2500, fs=SR, output="sos"), call) * 0.06
        at = int((3 + i * 5.3) * SR)
        end = min(len(amb), at + len(call))
        pan = (0.3, 0.8, 0.6, 0.2)[i]
        amb[at:end, 0] += call[:end - at] * (1 - pan) * 2
        amb[at:end, 1 % channels] += call[:end - at] * pan * 2
    pcm = (np.clip(amb, -1, 1) * 32767).astype("<i2")
    for d in OUT_DIRS:
        with wave.open(os.path.join(d, "ambience.wav"), "wb") as w:
            w.setnchannels(channels)
            w.setsampwidth(2)
            w.setframerate(SR)
            w.writeframes(pcm.tobytes())
    print("ambience: real distant calls added")


if __name__ == "__main__":
    main()
