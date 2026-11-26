#!/usr/bin/env python3
"""
Phase 2B Audio & SFX Procedural + Optional ElevenLabs Generator for Vide_coding.
Stdlib-only (Python 3.12+). Zero external dependencies required.

Reads Contract/AssetRequests.csv dynamically to generate 100% of audio files
targeting Assets/_Project/Audio/ with exact filenames and extensions.
- Optional ELEVENLABS_API_KEY (from environment or .env) for AI SFX generation.
- Rich, layered, crisp indie-game procedural synthesis fallback (default).
- Loudness normalization to -14 LUFS (ITU-R BS.1770 K-weighted active loudness)
  with a strict -1.0 dBFS true-peak soft-limiter ceiling.

Usage:
    python Pipeline/audio/generate_audio.py
    python Pipeline/audio/generate_audio.py --use-elevenlabs
    python Pipeline/audio/generate_audio.py --root D:/3D/Vide_coding
"""

from __future__ import annotations

import argparse
import array
import csv
import hashlib
import json
import math
import os
import random
import shutil
import struct
import subprocess
import tempfile
import urllib.error
import urllib.request
import wave
from pathlib import Path
from typing import Callable

SR = 44100
TWO_PI = 2.0 * math.pi
TARGET_LUFS = -14.0
PEAK_CEILING_DBFS = -1.0
PEAK_CEILING_LIN = 10.0 ** (PEAK_CEILING_DBFS / 20.0)  # ~0.89125


# =============================================================================
# Core DSP Primitives (Pure Python Stdlib)
# =============================================================================

def make_rng(seed_name: str) -> random.Random:
    digest = hashlib.sha256(seed_name.encode("utf-8")).digest()
    seed_int = int.from_bytes(digest[:8], "little")
    return random.Random(seed_int)


def zeros(duration: float) -> list[float]:
    return [0.0] * max(1, int(round(duration * SR)))


def mix_into(dst: list[float], src: list[float], start_sec: float = 0.0, gain: float = 1.0) -> None:
    offset = int(round(start_sec * SR))
    n_dst = len(dst)
    for i, s in enumerate(src):
        idx = offset + i
        if 0 <= idx < n_dst:
            dst[idx] += s * gain


def clamp(x: float, lo: float = -1.0, hi: float = 1.0) -> float:
    return lo if x < lo else (hi if x > hi else x)


def soft_clip(buf: list[float], drive: float = 1.5) -> list[float]:
    inv = 1.0 / math.tanh(drive) if drive > 0 else 1.0
    return [math.tanh(x * drive) * inv for x in buf]


def fade_io(buf: list[float], fade_in_sec: float = 0.003, fade_out_sec: float = 0.01) -> list[float]:
    n = len(buf)
    fi = min(n, int(round(fade_in_sec * SR)))
    fo = min(n, int(round(fade_out_sec * SR)))
    out = list(buf)
    for i in range(fi):
        out[i] *= i / max(1, fi)
    for i in range(fo):
        out[n - 1 - i] *= i / max(1, fo)
    return out


def make_seamless_loop(buf: list[float], xfade_sec: float = 0.15) -> list[float]:
    """Crossfade the tail into the head so the loop wraps cleanly with zero click."""
    xf = min(len(buf) // 4, int(round(xfade_sec * SR)))
    if xf < 16:
        return buf
    body_len = len(buf) - xf
    out = buf[:body_len]
    for i in range(xf):
        t = i / xf
        # Equal-power crossfade
        w_in = math.sin(t * math.pi * 0.5)
        w_out = math.cos(t * math.pi * 0.5)
        out[i] = out[i] * w_in + buf[body_len + i] * w_out
    return out


def white_noise(duration: float, rng: random.Random) -> list[float]:
    n = max(1, int(round(duration * SR)))
    return [rng.uniform(-1.0, 1.0) for _ in range(n)]


def pink_noise(duration: float, rng: random.Random) -> list[float]:
    """Paul Kellet's economical pink noise filter."""
    n = max(1, int(round(duration * SR)))
    b0 = b1 = b2 = b3 = b4 = b5 = b6 = 0.0
    out = [0.0] * n
    for i in range(n):
        w = rng.uniform(-1.0, 1.0)
        b0 = 0.99886 * b0 + w * 0.0555179
        b1 = 0.99332 * b1 + w * 0.0750759
        b2 = 0.96900 * b2 + w * 0.1538520
        b3 = 0.86650 * b3 + w * 0.3104856
        b4 = 0.55000 * b4 + w * 0.5329522
        b5 = -0.7616 * b5 - w * 0.0168980
        out[i] = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362) * 0.18
        b6 = w * 0.115926
    return out


def biquad_filter(
    buf: list[float],
    ftype: str,
    freq: float,
    q: float = 0.707,
    gain_db: float = 0.0,
) -> list[float]:
    """Direct Form II Transposed biquad filter (Audio EQ Cookbook)."""
    freq = clamp(freq, 15.0, SR * 0.47)
    q = max(0.1, q)
    w0 = TWO_PI * freq / SR
    cos_w0 = math.cos(w0)
    sin_w0 = math.sin(w0)
    alpha = sin_w0 / (2.0 * q)

    if ftype == "lowpass":
        b0 = (1.0 - cos_w0) * 0.5
        b1 = 1.0 - cos_w0
        b2 = (1.0 - cos_w0) * 0.5
        a0 = 1.0 + alpha
        a1 = -2.0 * cos_w0
        a2 = 1.0 - alpha
    elif ftype == "highpass":
        b0 = (1.0 + cos_w0) * 0.5
        b1 = -(1.0 + cos_w0)
        b2 = (1.0 + cos_w0) * 0.5
        a0 = 1.0 + alpha
        a1 = -2.0 * cos_w0
        a2 = 1.0 - alpha
    elif ftype == "bandpass":
        b0 = alpha
        b1 = 0.0
        b2 = -alpha
        a0 = 1.0 + alpha
        a1 = -2.0 * cos_w0
        a2 = 1.0 - alpha
    elif ftype == "highshelf":
        a_amp = 10.0 ** (gain_db / 40.0)
        sq = 2.0 * math.sqrt(a_amp) * alpha
        b0 = a_amp * ((a_amp + 1.0) + (a_amp - 1.0) * cos_w0 + sq)
        b1 = -2.0 * a_amp * ((a_amp - 1.0) + (a_amp + 1.0) * cos_w0)
        b2 = a_amp * ((a_amp + 1.0) + (a_amp - 1.0) * cos_w0 - sq)
        a0 = (a_amp + 1.0) - (a_amp - 1.0) * cos_w0 + sq
        a1 = 2.0 * ((a_amp - 1.0) - (a_amp + 1.0) * cos_w0)
        a2 = (a_amp + 1.0) - (a_amp - 1.0) * cos_w0 - sq
    else:
        return list(buf)

    inv_a0 = 1.0 / a0
    b0 *= inv_a0
    b1 *= inv_a0
    b2 *= inv_a0
    a1 *= inv_a0
    a2 *= inv_a0

    out = [0.0] * len(buf)
    z1 = 0.0
    z2 = 0.0
    for i, x in enumerate(buf):
        y = b0 * x + z1
        z1 = b1 * x - a1 * y + z2
        z2 = b2 * x - a2 * y
        out[i] = y
    return out


def simple_reverb(buf: list[float], wet: float = 0.18, decay: float = 0.35) -> list[float]:
    """Lightweight multi-tap room reflection reverb."""
    taps = [
        (int(0.017 * SR), 0.55),
        (int(0.029 * SR), 0.42),
        (int(0.043 * SR), 0.31),
        (int(0.067 * SR), 0.22),
        (int(0.097 * SR), 0.15),
    ]
    n = len(buf)
    rev = [0.0] * n
    for delay, amp in taps:
        g = amp * decay
        for i in range(delay, n):
            rev[i] += buf[i - delay] * g
    rev = biquad_filter(rev, "lowpass", 3600.0, 0.7)
    return [buf[i] * (1.0 - wet) + rev[i] * wet for i in range(n)]


def pitch_sweep_sine(
    duration: float,
    f_start: float,
    f_end: float,
    decay_rate: float = 6.0,
    attack_sec: float = 0.002,
    amp: float = 1.0,
) -> list[float]:
    n = max(1, int(round(duration * SR)))
    out = [0.0] * n
    phase = 0.0
    att_n = max(1, int(round(attack_sec * SR)))
    for i in range(n):
        t = i / SR
        frac = i / max(1, n - 1)
        freq = f_start * ((f_end / max(1.0, f_start)) ** frac)
        phase += TWO_PI * freq / SR
        env = math.exp(-decay_rate * t)
        if i < att_n:
            env *= i / att_n
        out[i] = math.sin(phase) * env * amp
    return out


def modal_hit(
    duration: float,
    modes: list[tuple[float, float, float]],
    click_amp: float = 0.35,
    click_freq: float = 1800.0,
    rng: random.Random | None = None,
) -> list[float]:
    """Synthesize a physical impact using resonant modes: (freq_hz, amp, decay_rate)."""
    n = max(1, int(round(duration * SR)))
    out = [0.0] * n
    for freq, amp, dec in modes:
        w = TWO_PI * freq / SR
        for i in range(n):
            t = i / SR
            env = math.exp(-dec * t)
            if env < 1e-4:
                break
            out[i] += math.sin(w * i) * env * amp

    if click_amp > 0.0 and rng is not None:
        click_len = min(duration, 0.025)
        wn = white_noise(click_len, rng)
        wn = biquad_filter(wn, "bandpass", click_freq, 1.2)
        for i, s in enumerate(wn):
            t = i / SR
            out[i] += s * math.exp(-180.0 * t) * click_amp
    return out


def fm_bell(
    duration: float,
    carrier: float,
    mod_ratio: float = 2.41,
    mod_index: float = 2.2,
    decay: float = 4.5,
    amp: float = 1.0,
) -> list[float]:
    n = max(1, int(round(duration * SR)))
    out = [0.0] * n
    wc = TWO_PI * carrier / SR
    wm = TWO_PI * (carrier * mod_ratio) / SR
    for i in range(n):
        t = i / SR
        env = math.exp(-decay * t)
        if i < 60:
            env *= i / 60.0
        idx = mod_index * math.exp(-decay * 1.6 * t)
        out[i] = math.sin(wc * i + idx * math.sin(wm * i)) * env * amp
    return out


def envelope_noise(
    duration: float,
    rng: random.Random,
    ftype: str,
    freq: float,
    q: float,
    attack: float,
    decay: float,
    pink: bool = False,
) -> list[float]:
    noise = pink_noise(duration, rng) if pink else white_noise(duration, rng)
    filt = biquad_filter(noise, ftype, freq, q)
    n = len(filt)
    att_n = max(1, int(round(attack * SR)))
    for i in range(n):
        t = i / SR
        env = math.exp(-decay * t)
        if i < att_n:
            env *= i / att_n
        filt[i] *= env
    return filt


# =============================================================================
# Loudness Measurement (-14 LUFS) & True-Peak Limiting (-1.0 dBFS)
# =============================================================================

def k_weight(buf: list[float]) -> list[float]:
    """ITU-R BS.1770-4 K-weighting approximation: +4 dB high-shelf + 38 Hz HPF."""
    s1 = biquad_filter(buf, "highshelf", 1500.0, 0.707, gain_db=4.0)
    s2 = biquad_filter(s1, "highpass", 38.0, 0.5)
    return s2


def measure_lufs(channels: list[list[float]]) -> float:
    """Measure active K-weighted integrated loudness (LUFS).
    For short SFX (<400ms), uses active-sample gating (-30 dB relative to peak)
    so brief transients aren't skewed by trailing silence."""
    k_ch = [k_weight(ch) for ch in channels]
    n = len(k_ch[0])
    # Compute energy per sample across channels
    energies = [0.0] * n
    max_e = 0.0
    for ch in k_ch:
        for i, s in enumerate(ch):
            e = s * s
            energies[i] += e
            if e > max_e:
                max_e = e
    if max_e <= 1e-12:
        return -99.0

    # Relative gate at -30 dB below peak energy (captures active sound body)
    gate = max_e * 1e-3
    active = [e for e in energies if e >= gate]
    if not active:
        active = energies
    mean_sq = sum(active) / len(active)
    if mean_sq <= 1e-12:
        return -99.0
    return -0.691 + 10.0 * math.log10(mean_sq)


def measure_peak_dbfs(channels: list[list[float]]) -> float:
    pk = 0.0
    for ch in channels:
        for s in ch:
            a = abs(s)
            if a > pk:
                pk = a
    if pk <= 1e-12:
        return -99.0
    return 20.0 * math.log10(pk)


def normalize_lufs(
    channels: list[list[float]],
    target_lufs: float = TARGET_LUFS,
    ceiling_lin: float = PEAK_CEILING_LIN,
) -> tuple[list[list[float]], float, float]:
    """Normalize channels to target LUFS with soft-knee true-peak limiting at ceiling."""
    # Remove DC offset per channel
    out = []
    for ch in channels:
        mean = sum(ch) / max(1, len(ch))
        out.append([s - mean for s in ch])

    for _pass in range(2):
        cur_lufs = measure_lufs(out)
        if cur_lufs <= -90.0:
            break
        gain_db = clamp(target_lufs - cur_lufs, -36.0, 36.0)
        gain = 10.0 ** (gain_db / 20.0)
        # Apply gain and soft-knee peak ceiling
        knee = ceiling_lin * 0.85
        span = ceiling_lin - knee
        for ch in out:
            for i, s in enumerate(ch):
                v = s * gain
                av = abs(v)
                if av > knee:
                    excess = (av - knee) / max(1e-6, span)
                    shaped = knee + span * math.tanh(excess)
                    v = shaped if v >= 0 else -shaped
                ch[i] = clamp(v, -ceiling_lin, ceiling_lin)

    final_lufs = measure_lufs(out)
    final_peak = measure_peak_dbfs(out)
    return out, final_lufs, final_peak


def to_stereo(mono: list[float], spread_ms: float = 0.0, rng: random.Random | None = None) -> list[list[float]]:
    if spread_ms <= 0.0:
        return [list(mono), list(mono)]
    delay = max(1, int(round((spread_ms / 1000.0) * SR)))
    left = list(mono)
    right = [0.0] * len(mono)
    for i in range(delay, len(mono)):
        right[i] = mono[i - delay] * 0.96
    return [left, right]


# =============================================================================
# 56 Distinct Procedural SFX Synthesizers
# =============================================================================

def sfx_blackmarket_auction_gavel(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    for hit_t, gain in [(0.04, 1.0), (0.31, 0.88)]:
        hit = modal_hit(
            0.35,
            [(240.0, 0.9, 18.0), (540.0, 0.65, 25.0), (1180.0, 0.4, 42.0), (2350.0, 0.22, 65.0)],
            click_amp=0.6,
            click_freq=1500.0,
            rng=rng,
        )
        thump = pitch_sweep_sine(0.12, 220.0, 82.0, decay_rate=24.0, amp=0.55)
        mix_into(buf, hit, hit_t, gain)
        mix_into(buf, thump, hit_t, gain)
    buf = simple_reverb(buf, wet=0.22, decay=0.45)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_cash_count_paper(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.85)
    times = [0.03, 0.16, 0.29, 0.43, 0.57]
    for idx, t0 in enumerate(times):
        f = 3200.0 + idx * 240.0 + rng.uniform(-180, 180)
        snap = envelope_noise(0.11, rng, "bandpass", f, 1.4, 0.003, 38.0)
        body = envelope_noise(0.08, rng, "bandpass", 1200.0, 1.8, 0.002, 55.0)
        mix_into(buf, snap, t0, 1.0)
        mix_into(buf, body, t0, 0.45)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_depot_brick_slide(rng: random.Random) -> list[list[float]]:
    dur = 0.85
    raw = pink_noise(dur, rng)
    grit = biquad_filter(raw, "bandpass", 1150.0, 1.1)
    low = biquad_filter(raw, "bandpass", 210.0, 1.5)
    n = len(grit)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        # Granular scrape modulation
        env = math.sin(math.pi * min(1.0, t / 0.72))
        mod = 0.65 + 0.35 * math.sin(TWO_PI * 19.0 * t + 0.5 * math.sin(TWO_PI * 5.0 * t))
        buf[i] = (grit[i] * 0.85 + low[i] * 0.55) * env * mod
    clunk = modal_hit(0.18, [(160.0, 0.8, 22.0), (410.0, 0.4, 38.0)], 0.35, 900.0, rng)
    mix_into(buf, clunk, 0.64, 0.75)
    return [fade_io(buf, 0.01, 0.04)]


def sfx_depot_drop_item(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.65)
    thud = pitch_sweep_sine(0.22, 155.0, 48.0, decay_rate=16.0, amp=1.0)
    box = modal_hit(0.25, [(115.0, 0.7, 15.0), (270.0, 0.4, 24.0), (620.0, 0.2, 40.0)], 0.5, 850.0, rng)
    rustle = envelope_noise(0.18, rng, "bandpass", 1800.0, 1.0, 0.004, 22.0)
    mix_into(buf, thud, 0.02, 1.0)
    mix_into(buf, box, 0.02, 0.8)
    mix_into(buf, rustle, 0.03, 0.4)
    # Small settle bounce
    bounce = pitch_sweep_sine(0.12, 130.0, 58.0, decay_rate=26.0, amp=0.35)
    mix_into(buf, bounce, 0.21, 0.8)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_depot_locker_open(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    # Metal latch pull click
    latch = modal_hit(0.12, [(1950.0, 0.6, 55.0), (3450.0, 0.45, 70.0)], 0.5, 3200.0, rng)
    mix_into(buf, latch, 0.02, 0.9)
    # Hollow sheet-metal clang
    clang = modal_hit(
        0.55,
        [(295.0, 0.65, 8.5), (562.0, 0.55, 11.0), (935.0, 0.4, 14.0), (1540.0, 0.3, 19.0), (2420.0, 0.18, 28.0)],
        0.4,
        2100.0,
        rng,
    )
    mix_into(buf, clang, 0.11, 0.85)
    # Metallic hinge squeak
    squeak_dur = 0.42
    n_sq = int(squeak_dur * SR)
    sq = [0.0] * n_sq
    phase = 0.0
    for i in range(n_sq):
        t = i / SR
        f = 740.0 + 280.0 * math.sin(TWO_PI * 2.1 * t)
        phase += TWO_PI * f / SR
        env = math.sin(math.pi * i / n_sq) * (0.6 + 0.4 * math.sin(TWO_PI * 28.0 * t))
        sq[i] = (math.sin(phase) + 0.45 * math.sin(2.0 * phase)) * env * 0.25
    mix_into(buf, sq, 0.22, 1.0)
    buf = simple_reverb(buf, wet=0.2, decay=0.4)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_depot_manhole_lift(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.15)
    # Heavy iron clank
    clank = modal_hit(
        0.65,
        [(142.0, 0.9, 6.5), (318.0, 0.65, 9.0), (595.0, 0.5, 12.0), (1085.0, 0.35, 17.0), (1890.0, 0.2, 24.0)],
        0.5,
        1400.0,
        rng,
    )
    mix_into(buf, clank, 0.03, 0.95)
    # Iron-on-concrete drag scrape
    scrape = envelope_noise(0.55, rng, "bandpass", 780.0, 1.4, 0.04, 4.2, pink=True)
    mix_into(buf, scrape, 0.16, 0.7)
    # Heavy settle thud + ring
    settle = pitch_sweep_sine(0.28, 125.0, 40.0, decay_rate=11.0, amp=0.9)
    ring2 = modal_hit(0.4, [(165.0, 0.5, 10.0), (410.0, 0.35, 15.0)], 0.3, 1200.0, rng)
    mix_into(buf, settle, 0.62, 0.9)
    mix_into(buf, ring2, 0.62, 0.6)
    buf = simple_reverb(buf, wet=0.22, decay=0.45)
    return [fade_io(buf, 0.002, 0.05)]


def sfx_depot_safe_beep(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    # 3 keypad beeps + accept chirp
    for t0, freq, dur in [(0.03, 1760.0, 0.07), (0.15, 2093.0, 0.07), (0.27, 2349.0, 0.07), (0.41, 2637.0, 0.12)]:
        n = int(dur * SR)
        tone = [math.sin(TWO_PI * freq * (i / SR)) * (1.0 if 40 < i < n - 60 else 0.3) for i in range(n)]
        mix_into(buf, fade_io(tone, 0.003, 0.008), t0, 0.65)
    # Solenoid bolt unlock clunk
    bolt = modal_hit(0.22, [(320.0, 0.8, 22.0), (880.0, 0.5, 35.0), (2100.0, 0.35, 50.0)], 0.55, 2200.0, rng)
    mix_into(buf, bolt, 0.58, 0.95)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_depot_trunk_pop(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.85)
    # Latch pop
    pop = modal_hit(0.18, [(190.0, 0.85, 18.0), (540.0, 0.6, 26.0), (1420.0, 0.4, 42.0)], 0.6, 1800.0, rng)
    mix_into(buf, pop, 0.02, 1.0)
    # Strut hiss + slight upward creak
    hiss = envelope_noise(0.55, rng, "bandpass", 2800.0, 0.9, 0.05, 4.5)
    mix_into(buf, hiss, 0.12, 0.4)
    creak = pitch_sweep_sine(0.35, 310.0, 440.0, decay_rate=5.0, attack_sec=0.04, amp=0.22)
    mix_into(buf, creak, 0.16, 0.8)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_door_angry_shout(rng: random.Random) -> list[list[float]]:
    """Muffled irritated voice behind a closed door (2 angry barked syllables)."""
    buf = zeros(0.95)
    syllables = [(0.05, 0.26, 175.0, 125.0), (0.38, 0.38, 195.0, 110.0)]
    for t0, dur, f0, f1 in syllables:
        n = int(dur * SR)
        raw = [0.0] * n
        phase = 0.0
        for i in range(n):
            t = i / SR
            frac = i / max(1, n - 1)
            f = f0 + (f1 - f0) * frac + 6.0 * math.sin(TWO_PI * 14.0 * t)
            phase = (phase + f / SR) % 1.0
            # Sawtooth glottal excitation + gritty breath
            glottal = (2.0 * phase - 1.0) + rng.uniform(-0.18, 0.18)
            env = math.sin(math.pi * frac) ** 0.65
            raw[i] = glottal * env
        # Formant shaping (angry "HEY!" / "GO!")
        f_body = biquad_filter(raw, "bandpass", 520.0, 2.2)
        f_edge = biquad_filter(raw, "bandpass", 1150.0, 3.0)
        syl = [f_body[i] * 0.85 + f_edge[i] * 0.45 for i in range(n)]
        # Muffle through wooden door (LPF 680 Hz)
        syl = biquad_filter(syl, "lowpass", 680.0, 0.8)
        mix_into(buf, syl, t0, 1.0)
    return [fade_io(buf, 0.005, 0.05)]


def sfx_door_close_latch(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.55)
    thud = pitch_sweep_sine(0.20, 130.0, 44.0, decay_rate=18.0, amp=1.0)
    wood = modal_hit(0.24, [(125.0, 0.75, 16.0), (290.0, 0.45, 26.0), (740.0, 0.2, 45.0)], 0.5, 950.0, rng)
    latch = modal_hit(0.10, [(1650.0, 0.55, 55.0), (3100.0, 0.4, 75.0)], 0.55, 2900.0, rng)
    mix_into(buf, thud, 0.02, 1.0)
    mix_into(buf, wood, 0.02, 0.75)
    mix_into(buf, latch, 0.09, 0.85)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_door_knock_metal(rng: random.Random) -> list[list[float]]:
    """3-beat heavy steel door knock timed to FPS_Interact_Knock (f6=0.20s, f12=0.40s, f18=0.60s)."""
    buf = zeros(0.95)
    beats = [(0.20, 1.00, 1.00), (0.40, 0.92, 1.03), (0.60, 0.97, 0.98)]
    for t0, gain, pitch in beats:
        hit = modal_hit(
            0.32,
            [
                (192.0 * pitch, 0.85, 12.0),
                (418.0 * pitch, 0.65, 15.0),
                (785.0 * pitch, 0.48, 20.0),
                (1340.0 * pitch, 0.32, 28.0),
                (2180.0 * pitch, 0.20, 38.0),
            ],
            click_amp=0.65,
            click_freq=2200.0,
            rng=rng,
        )
        punch = pitch_sweep_sine(0.09, 240.0 * pitch, 95.0, decay_rate=30.0, amp=0.5)
        mix_into(buf, hit, t0, gain)
        mix_into(buf, punch, t0, gain)
    buf = simple_reverb(buf, wet=0.16, decay=0.35)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_door_knock_wood(rng: random.Random) -> list[list[float]]:
    """3-beat hollow wooden door knock timed to FPS_Interact_Knock (f6=0.20s, f12=0.40s, f18=0.60s)."""
    buf = zeros(0.90)
    beats = [(0.20, 1.00, 1.00), (0.40, 0.90, 1.04), (0.60, 0.96, 0.97)]
    for t0, gain, pitch in beats:
        hit = modal_hit(
            0.22,
            [
                (148.0 * pitch, 0.95, 22.0),
                (312.0 * pitch, 0.72, 28.0),
                (615.0 * pitch, 0.38, 42.0),
                (1180.0 * pitch, 0.18, 65.0),
            ],
            click_amp=0.55,
            click_freq=1400.0,
            rng=rng,
        )
        body = pitch_sweep_sine(0.08, 195.0 * pitch, 90.0, decay_rate=32.0, amp=0.6)
        mix_into(buf, hit, t0, gain)
        mix_into(buf, body, t0, gain)
    buf = simple_reverb(buf, wet=0.14, decay=0.30)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_door_locked_rattle(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.72)
    impulses = [(0.03, 0.95, 1.0), (0.14, 0.85, 1.07), (0.28, 1.0, 0.96), (0.40, 0.78, 1.04)]
    for t0, gain, p in impulses:
        clack = modal_hit(
            0.14,
            [(460.0 * p, 0.55, 32.0), (1380.0 * p, 0.65, 48.0), (2680.0 * p, 0.45, 65.0)],
            0.6,
            2400.0,
            rng,
        )
        thud = pitch_sweep_sine(0.08, 130.0, 60.0, decay_rate=34.0, amp=0.45)
        mix_into(buf, clack, t0, gain)
        mix_into(buf, thud, t0, gain)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_door_open_creak(rng: random.Random) -> list[list[float]]:
    dur = 0.95
    n = int(dur * SR)
    raw = [0.0] * n
    phase = 0.0
    for i in range(n):
        t = i / SR
        frac = i / n
        # Stick-slip hinge pitch curve
        f = 290.0 + 260.0 * math.sin(math.pi * frac * 1.15) - 90.0 * math.sin(TWO_PI * 3.5 * t)
        phase += TWO_PI * f / SR
        # Saw-like stick-slip harmonics
        sig = math.sin(phase) + 0.6 * math.sin(2.0 * phase) + 0.35 * math.sin(3.0 * phase) + 0.2 * math.sin(5.0 * phase)
        # Irregular stick-slip amplitude flutter
        flutter = 0.55 + 0.45 * math.sin(TWO_PI * (22.0 + 18.0 * frac) * t)
        env = math.sin(math.pi * frac) ** 0.7
        raw[i] = sig * flutter * env
    buf = biquad_filter(raw, "bandpass", 620.0, 1.3)
    buf = simple_reverb(buf, wet=0.18, decay=0.35)
    return [fade_io(buf, 0.01, 0.05)]


def sfx_door_peephole_slide(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.55)
    # Metallic shutter slide open
    slide1 = envelope_noise(0.15, rng, "bandpass", 3600.0, 2.2, 0.008, 18.0)
    clink1 = modal_hit(0.08, [(2650.0, 0.55, 65.0), (4450.0, 0.4, 85.0)], 0.45, 4000.0, rng)
    mix_into(buf, slide1, 0.02, 0.85)
    mix_into(buf, clink1, 0.14, 0.9)
    # Short pause then slide close
    slide2 = envelope_noise(0.14, rng, "bandpass", 3200.0, 2.2, 0.008, 20.0)
    clink2 = modal_hit(0.08, [(2400.0, 0.5, 68.0), (4100.0, 0.35, 88.0)], 0.45, 3600.0, rng)
    mix_into(buf, slide2, 0.28, 0.8)
    mix_into(buf, clink2, 0.39, 0.9)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_door_unlock_bolt(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.60)
    # Thumbturn click
    c1 = modal_hit(0.08, [(1850.0, 0.5, 55.0), (3500.0, 0.35, 75.0)], 0.5, 2800.0, rng)
    mix_into(buf, c1, 0.02, 0.85)
    # Deadbolt metal slide
    slide = envelope_noise(0.16, rng, "bandpass", 2100.0, 2.0, 0.01, 16.0)
    mix_into(buf, slide, 0.09, 0.7)
    # Heavy deadbolt stop clunk
    clunk = modal_hit(0.20, [(280.0, 0.8, 22.0), (890.0, 0.55, 36.0), (2250.0, 0.35, 55.0)], 0.6, 1900.0, rng)
    mix_into(buf, clunk, 0.23, 1.0)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_faction_deal_stamp(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.55)
    thud = pitch_sweep_sine(0.16, 175.0, 52.0, decay_rate=22.0, amp=1.0)
    slap = envelope_noise(0.08, rng, "bandpass", 1450.0, 1.1, 0.002, 45.0)
    wood = modal_hit(0.18, [(260.0, 0.65, 24.0), (680.0, 0.35, 38.0)], 0.45, 1600.0, rng)
    mix_into(buf, thud, 0.02, 1.0)
    mix_into(buf, slap, 0.02, 0.75)
    mix_into(buf, wood, 0.02, 0.7)
    # Slight lift click
    lift = envelope_noise(0.06, rng, "highpass", 2400.0, 0.9, 0.004, 48.0)
    mix_into(buf, lift, 0.22, 0.3)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_farm_harvest_snip(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.38)
    # Blade scissor scrape + crisp metallic snap
    scrape = envelope_noise(0.09, rng, "bandpass", 5200.0, 2.0, 0.005, 35.0)
    snap = modal_hit(0.12, [(2400.0, 0.5, 55.0), (4850.0, 0.45, 72.0), (7200.0, 0.3, 95.0)], 0.7, 4600.0, rng)
    stem = envelope_noise(0.06, rng, "bandpass", 1400.0, 1.5, 0.002, 55.0)
    mix_into(buf, scrape, 0.01, 0.75)
    mix_into(buf, snap, 0.06, 1.0)
    mix_into(buf, stem, 0.06, 0.45)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_farm_soil_scoop(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.75)
    scoop = envelope_noise(0.38, rng, "bandpass", 950.0, 0.9, 0.03, 5.5, pink=True)
    # Add crumbly granular bursts
    for k in range(12):
        grain = envelope_noise(0.035, rng, "bandpass", rng.uniform(1200, 3200), 1.8, 0.002, 85.0)
        mix_into(buf, grain, 0.04 + k * 0.028 + rng.uniform(0, 0.01), 0.4)
    mix_into(buf, scoop, 0.02, 0.9)
    # Soft soil pat
    pat = pitch_sweep_sine(0.10, 120.0, 55.0, decay_rate=28.0, amp=0.55)
    mix_into(buf, pat, 0.46, 0.85)
    mix_into(buf, pat, 0.59, 0.65)
    return [fade_io(buf, 0.005, 0.03)]


def sfx_farm_water_pour(rng: random.Random) -> list[list[float]]:
    dur = 1.25
    buf = envelope_noise(dur, rng, "bandpass", 1850.0, 0.75, 0.08, 1.2, pink=True)
    # Gentle water droplet bloops
    for _ in range(28):
        t0 = rng.uniform(0.05, dur - 0.12)
        f0 = rng.uniform(480.0, 1250.0)
        bloop = pitch_sweep_sine(0.045, f0, f0 * 1.45, decay_rate=65.0, attack_sec=0.003, amp=0.22)
        mix_into(buf, bloop, t0, 1.0)
    return [fade_io(buf, 0.04, 0.12)]


def sfx_fishing_cast_line(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.10)
    # Rod whip whoosh (sweeping bandpass)
    n_w = int(0.28 * SR)
    wn = white_noise(0.28, rng)
    whoosh = biquad_filter(wn, "bandpass", 1100.0, 1.4)
    for i in range(n_w):
        whoosh[i] *= math.sin(math.pi * i / n_w) ** 1.2
    mix_into(buf, whoosh, 0.02, 0.9)
    # Line zip
    zip_s = envelope_noise(0.35, rng, "bandpass", 4200.0, 2.5, 0.02, 8.0)
    mix_into(buf, zip_s, 0.14, 0.45)
    # Water plop at landing
    plop = pitch_sweep_sine(0.14, 320.0, 680.0, decay_rate=24.0, attack_sec=0.004, amp=0.75)
    splash = envelope_noise(0.28, rng, "bandpass", 1600.0, 0.8, 0.008, 10.0, pink=True)
    mix_into(buf, plop, 0.56, 0.9)
    mix_into(buf, splash, 0.57, 0.65)
    return [fade_io(buf, 0.005, 0.05)]


def sfx_fishing_catch_splash(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.05)
    # Main water burst
    s1 = envelope_noise(0.55, rng, "bandpass", 1900.0, 0.65, 0.008, 4.8, pink=True)
    s2 = envelope_noise(0.45, rng, "lowpass", 420.0, 0.8, 0.01, 5.5, pink=True)
    mix_into(buf, s1, 0.02, 1.0)
    mix_into(buf, s2, 0.02, 0.75)
    # Secondary splash flop
    s3 = envelope_noise(0.35, rng, "bandpass", 2400.0, 0.8, 0.006, 7.5)
    mix_into(buf, s3, 0.28, 0.65)
    # Water droplet bloops
    for _ in range(18):
        t0 = rng.uniform(0.06, 0.75)
        f0 = rng.uniform(420.0, 1400.0)
        b = pitch_sweep_sine(0.05, f0, f0 * 1.55, decay_rate=55.0, amp=0.25)
        mix_into(buf, b, t0, 1.0)
    return [fade_io(buf, 0.004, 0.06)]


def sfx_fishing_reel_Click(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.75)
    t = 0.02
    for i in range(14):
        f = 2800.0 + (i % 3) * 260.0 + rng.uniform(-120, 120)
        tick = modal_hit(0.03, [(f, 0.6, 130.0), (f * 1.8, 0.35, 160.0)], 0.55, 3800.0, rng)
        mix_into(buf, tick, t, 0.9)
        t += max(0.032, 0.058 - i * 0.0018)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_handcuffs_click(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.50)
    # Crisp 5-tooth steel ratchet zip
    times = [0.03, 0.075, 0.118, 0.158, 0.205]
    for idx, t0 in enumerate(times):
        p = 1.0 + idx * 0.03
        click = modal_hit(
            0.07,
            [(2950.0 * p, 0.65, 85.0), (5200.0 * p, 0.55, 105.0), (7800.0 * p, 0.35, 130.0)],
            0.75,
            5000.0,
            rng,
        )
        mix_into(buf, click, t0, 0.85 if idx < 4 else 1.0)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_loot_rummage(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.10)
    for t0, freq in [(0.03, 2400.0), (0.24, 1600.0), (0.48, 3100.0), (0.72, 1950.0)]:
        rustle = envelope_noise(0.24, rng, "bandpass", freq, 1.1, 0.015, 11.0)
        mix_into(buf, rustle, t0, 0.85)
    # Couple small prop clinks inside crate
    c1 = modal_hit(0.12, [(880.0, 0.5, 35.0), (1920.0, 0.35, 50.0)], 0.3, 1800.0, rng)
    c2 = modal_hit(0.14, [(420.0, 0.55, 28.0), (1120.0, 0.3, 42.0)], 0.3, 1100.0, rng)
    mix_into(buf, c1, 0.32, 0.6)
    mix_into(buf, c2, 0.68, 0.65)
    return [fade_io(buf, 0.005, 0.04)]


def sfx_machine_batch_done(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.10)
    bell = modal_hit(
        1.0,
        [(1046.5, 0.8, 3.2), (2093.0, 0.55, 4.8), (2845.0, 0.42, 6.2), (4186.0, 0.25, 9.5)],
        0.45,
        3600.0,
        rng,
    )
    mix_into(buf, bell, 0.02, 1.0)
    return [fade_io(buf, 0.002, 0.06)]


def sfx_machine_fault_buzz(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    for t0, dur in [(0.04, 0.34), (0.48, 0.38)]:
        n = int(dur * SR)
        seg = [0.0] * n
        for i in range(n):
            t = i / SR
            # Harsh detuned dual saw/square buzzer
            s1 = 1.0 if math.sin(TWO_PI * 115.0 * t) >= 0 else -1.0
            s2 = 1.0 if math.sin(TWO_PI * 121.5 * t) >= 0 else -1.0
            s3 = math.sin(TWO_PI * 345.0 * t)
            seg[i] = (s1 * 0.45 + s2 * 0.45 + s3 * 0.35)
        seg = biquad_filter(seg, "lowpass", 1850.0, 1.1)
        mix_into(buf, fade_io(seg, 0.008, 0.015), t0, 0.9)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_machine_loop_hum(rng: random.Random) -> list[list[float]]:
    dur = 2.65
    n = int(dur * SR)
    buf = [0.0] * n
    fan = biquad_filter(pink_noise(dur, rng), "bandpass", 340.0, 0.9)
    for i in range(n):
        t = i / SR
        wobble = 1.0 + 0.06 * math.sin(TWO_PI * 4.0 * t)
        hum = (
            0.55 * math.sin(TWO_PI * 60.0 * t)
            + 0.38 * math.sin(TWO_PI * 120.0 * t)
            + 0.22 * math.sin(TWO_PI * 180.0 * t)
            + 0.12 * math.sin(TWO_PI * 240.0 * t)
        )
        buf[i] = hum * wobble + fan[i] * 0.32
    looped = make_seamless_loop(buf, xfade_sec=0.15)
    return [looped]


def sfx_machine_power_off(rng: random.Random) -> list[list[float]]:
    dur = 1.25
    n = int(dur * SR)
    buf = [0.0] * n
    # Breaker switch clunk at start
    clunk = modal_hit(0.12, [(240.0, 0.7, 25.0), (1250.0, 0.4, 48.0)], 0.5, 1600.0, rng)
    mix_into(buf, clunk, 0.02, 0.8)
    # Motor spin-down glide
    phase = 0.0
    for i in range(n):
        t = i / SR
        frac = i / n
        f = 210.0 * ((32.0 / 210.0) ** (frac ** 0.85))
        phase += TWO_PI * f / SR
        env = (1.0 - frac) ** 1.15
        buf[i] += (0.65 * math.sin(phase) + 0.32 * math.sin(2.0 * phase) + 0.15 * math.sin(3.0 * phase)) * env * 0.7
    return [fade_io(buf, 0.005, 0.08)]


def sfx_machine_power_on(rng: random.Random) -> list[list[float]]:
    dur = 1.25
    n = int(dur * SR)
    buf = [0.0] * n
    # Heavy breaker clunk
    clunk = modal_hit(0.16, [(185.0, 0.85, 20.0), (620.0, 0.55, 32.0), (1950.0, 0.35, 55.0)], 0.6, 2000.0, rng)
    mix_into(buf, clunk, 0.02, 0.95)
    # Motor spin-up
    phase = 0.0
    for i in range(int(0.08 * SR), n):
        t = (i - int(0.08 * SR)) / SR
        frac = min(1.0, t / 0.95)
        f = 42.0 + 168.0 * (1.0 - math.exp(-3.2 * frac))
        phase += TWO_PI * f / SR
        env = min(1.0, t / 0.12)
        buf[i] += (0.6 * math.sin(phase) + 0.35 * math.sin(2.0 * phase) + 0.18 * math.sin(3.0 * phase)) * env * 0.65
    return [fade_io(buf, 0.003, 0.08)]


def sfx_mix_blend_hum(rng: random.Random) -> list[list[float]]:
    dur = 2.15
    n = int(dur * SR)
    churn = biquad_filter(pink_noise(dur, rng), "bandpass", 820.0, 1.1)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        blade_am = 0.7 + 0.3 * math.sin(TWO_PI * 16.0 * t)
        motor = (
            0.5 * math.sin(TWO_PI * 155.0 * t)
            + 0.32 * math.sin(TWO_PI * 310.0 * t)
            + 0.18 * math.sin(TWO_PI * 465.0 * t)
        )
        buf[i] = motor * blade_am + churn[i] * 0.45 * blade_am
    return [make_seamless_loop(buf, xfade_sec=0.15)]


def sfx_mix_pour_liquid(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.05)
    pour = envelope_noise(0.92, rng, "bandpass", 1300.0, 1.1, 0.05, 1.8, pink=True)
    mix_into(buf, pour, 0.03, 0.55)
    # 5 rhythmic viscous glugs
    for idx in range(5):
        t0 = 0.06 + idx * 0.175
        f0 = 260.0 + idx * 45.0
        glug = pitch_sweep_sine(0.12, f0, f0 * 1.95, decay_rate=18.0, attack_sec=0.012, amp=0.85)
        mix_into(buf, glug, t0, 1.0)
    return [fade_io(buf, 0.01, 0.06)]


def sfx_mix_powder_shake(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.82)
    for t0 in [0.03, 0.27, 0.51]:
        sh = envelope_noise(0.18, rng, "highpass", 3400.0, 0.9, 0.012, 18.0)
        sh = biquad_filter(sh, "lowpass", 9500.0, 0.7)
        mix_into(buf, sh, t0, 0.95)
    return [fade_io(buf, 0.003, 0.03)]


def sfx_pack_bag_zip(rng: random.Random) -> list[list[float]]:
    dur = 0.55
    n = int(dur * SR)
    wn = white_noise(dur, rng)
    hi = biquad_filter(wn, "bandpass", 4200.0, 1.8)
    buf = [0.0] * n
    # Zip-lock tiny plastic teeth ripple
    for i in range(int(0.42 * SR)):
        t = i / SR
        frac = i / (0.42 * SR)
        teeth = 0.5 + 0.5 * math.sin(TWO_PI * (95.0 + 70.0 * frac) * t)
        env = math.sin(math.pi * frac) ** 0.5
        buf[i] = hi[i] * teeth * env * 0.9
    # Final seal pinch snap
    snap = modal_hit(0.05, [(2600.0, 0.45, 95.0)], 0.55, 3800.0, rng)
    mix_into(buf, snap, 0.41, 0.85)
    return [fade_io(buf, 0.003, 0.02)]


def sfx_pack_jar_lid(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.75)
    # Two screw thread twists
    for t0 in [0.03, 0.26]:
        scrape = envelope_noise(0.17, rng, "bandpass", 2600.0, 2.4, 0.012, 14.0)
        glass = modal_hit(0.15, [(1680.0, 0.3, 28.0), (2940.0, 0.22, 36.0)], 0.15, 2500.0, rng)
        mix_into(buf, scrape, t0, 0.85)
        mix_into(buf, glass, t0 + 0.02, 0.65)
    # Tight seal pop
    pop = pitch_sweep_sine(0.07, 420.0, 780.0, decay_rate=42.0, amp=0.65)
    mix_into(buf, pop, 0.50, 0.9)
    return [fade_io(buf, 0.003, 0.03)]


def sfx_pack_tape_Box(rng: random.Random) -> list[list[float]]:
    dur = 0.65
    n = int(dur * SR)
    wn = white_noise(dur, rng)
    rip = biquad_filter(wn, "bandpass", 2900.0, 0.85)
    edge = biquad_filter(wn, "highpass", 4500.0, 0.7)
    buf = [0.0] * n
    for i in range(int(0.52 * SR)):
        t = i / SR
        frac = i / (0.52 * SR)
        # Adhesive micro-tear chatter
        chatter = 0.6 + 0.4 * math.sin(TWO_PI * (55.0 + 45.0 * frac) * t)
        env = math.sin(math.pi * frac) ** 0.45
        buf[i] = (rip[i] * 0.75 + edge[i] * 0.45) * chatter * env
    # Crisp tear snap at end
    tear = envelope_noise(0.06, rng, "highpass", 3200.0, 0.9, 0.002, 55.0)
    mix_into(buf, tear, 0.49, 1.0)
    return [fade_io(buf, 0.003, 0.03)]


def sfx_phone_alert_emergency(rng: random.Random) -> list[list[float]]:
    """Emergency priority: piercing dual-tone alert warble + heavy phone vibrate."""
    dur = 1.25
    n = int(dur * SR)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        # 4 urgent pulses
        pulse = 1.0 if (t % 0.30) < 0.22 else 0.0
        if pulse > 0:
            # Rapid dual-tone siren switch
            f = 1174.66 if int(t / 0.075) % 2 == 0 else 880.0
            siren = 0.65 * math.sin(TWO_PI * f * t) + 0.25 * math.sin(TWO_PI * f * 2.0 * t)
            # Phone vibration motor buzz
            vib = 0.45 * math.sin(TWO_PI * 155.0 * t) * (0.7 + 0.3 * math.sin(TWO_PI * 25.0 * t))
            buf[i] = siren + vib
    return [fade_io(buf, 0.005, 0.04)]


def sfx_phone_alert_high(rng: random.Random) -> list[list[float]]:
    """High priority: crisp ascending 3-note crystalline chime + short double vibrate."""
    buf = zeros(0.85)
    notes = [(0.02, 1046.50), (0.14, 1318.51), (0.26, 1567.98)]
    for t0, freq in notes:
        chime = fm_bell(0.45, freq, mod_ratio=2.0, mod_index=1.4, decay=7.5, amp=0.8)
        mix_into(buf, chime, t0, 1.0)
    # Short double buzz underneath
    for t0 in [0.02, 0.24]:
        n = int(0.11 * SR)
        vib = [math.sin(TWO_PI * 165.0 * (i / SR)) * 0.32 for i in range(n)]
        mix_into(buf, fade_io(vib, 0.008, 0.015), t0, 1.0)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_phone_camera_shutter(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.35)
    # Soft focus chirp
    n_f = int(0.045 * SR)
    focus = [math.sin(TWO_PI * 2400.0 * (i / SR)) * 0.28 for i in range(n_f)]
    mix_into(buf, fade_io(focus, 0.003, 0.008), 0.01, 1.0)
    # Twin mechanical curtain snap
    c1 = modal_hit(0.05, [(2100.0, 0.55, 95.0), (4600.0, 0.45, 120.0)], 0.75, 3600.0, rng)
    c2 = modal_hit(0.06, [(1750.0, 0.5, 85.0), (3900.0, 0.4, 110.0)], 0.65, 3000.0, rng)
    mix_into(buf, c1, 0.09, 1.0)
    mix_into(buf, c2, 0.145, 0.9)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_phone_lower(rng: random.Random) -> list[list[float]]:
    dur = 0.32
    buf = envelope_noise(dur, rng, "lowpass", 1100.0, 0.8, 0.02, 8.5, pink=True)
    thump = pitch_sweep_sine(0.09, 140.0, 68.0, decay_rate=32.0, amp=0.45)
    mix_into(buf, thump, 0.16, 0.85)
    return [fade_io(buf, 0.008, 0.03)]


def sfx_phone_notify_low(rng: random.Random) -> list[list[float]]:
    """Low priority: subtle minimal wooden/glass tick."""
    buf = zeros(0.22)
    tick = fm_bell(0.14, 880.0, mod_ratio=1.5, mod_index=0.5, decay=26.0, amp=0.9)
    mix_into(buf, tick, 0.015, 1.0)
    return [fade_io(buf, 0.002, 0.02)]


def sfx_phone_notify_normal(rng: random.Random) -> list[list[float]]:
    """Normal priority: pleasant warm 2-note pop chime."""
    buf = zeros(0.48)
    n1 = fm_bell(0.24, 587.33, mod_ratio=2.0, mod_index=0.8, decay=11.0, amp=0.85)
    n2 = fm_bell(0.32, 880.00, mod_ratio=2.0, mod_index=0.9, decay=8.5, amp=0.95)
    mix_into(buf, n1, 0.015, 1.0)
    mix_into(buf, n2, 0.12, 1.0)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_phone_raise(rng: random.Random) -> list[list[float]]:
    dur = 0.32
    buf = envelope_noise(dur, rng, "bandpass", 1650.0, 0.9, 0.015, 9.0, pink=True)
    tap = modal_hit(0.05, [(920.0, 0.4, 75.0)], 0.35, 1800.0, rng)
    mix_into(buf, tap, 0.19, 0.7)
    return [fade_io(buf, 0.005, 0.03)]


def sfx_phone_swipe(rng: random.Random) -> list[list[float]]:
    dur = 0.22
    n = int(dur * SR)
    wn = pink_noise(dur, rng)
    whoosh = biquad_filter(wn, "bandpass", 1550.0, 1.5)
    for i in range(n):
        whoosh[i] *= math.sin(math.pi * i / n) ** 1.4
    return [fade_io(whoosh, 0.005, 0.015)]


def sfx_phone_tap(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.12)
    click = pitch_sweep_sine(0.045, 1650.0, 720.0, decay_rate=85.0, attack_sec=0.001, amp=0.9)
    mix_into(buf, click, 0.008, 1.0)
    return [fade_io(buf, 0.001, 0.01)]


def sfx_phone_tossburner(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    # Brittle plastic snap
    snap = modal_hit(0.08, [(1450.0, 0.7, 65.0), (3200.0, 0.55, 85.0)], 0.85, 2900.0, rng)
    mix_into(buf, snap, 0.02, 1.0)
    # Plastic bounces on concrete
    bounces = [(0.26, 0.95, 1.0), (0.43, 0.70, 1.08), (0.56, 0.50, 0.95), (0.66, 0.34, 1.12)]
    for t0, g, p in bounces:
        clatter = modal_hit(
            0.12,
            [(680.0 * p, 0.65, 36.0), (1540.0 * p, 0.55, 48.0), (2850.0 * p, 0.4, 65.0)],
            0.65,
            2400.0,
            rng,
        )
        mix_into(buf, clatter, t0, g)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_police_radio_chatter(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.15)
    # Opening squelch burst
    sq1 = envelope_noise(0.09, rng, "bandpass", 2200.0, 1.4, 0.003, 28.0)
    mix_into(buf, sq1, 0.02, 0.85)
    # Garbled walkie-talkie voice cadence (band-limited 600-2200Hz)
    n_v = int(0.75 * SR)
    voice = [0.0] * n_v
    phase = 0.0
    for i in range(n_v):
        t = i / SR
        f = 145.0 + 35.0 * math.sin(TWO_PI * 5.2 * t)
        phase = (phase + f / SR) % 1.0
        syl_env = max(0.0, math.sin(TWO_PI * 4.5 * t)) ** 0.7
        voice[i] = ((2.0 * phase - 1.0) * 0.7 + rng.uniform(-0.35, 0.35)) * syl_env
    voice = biquad_filter(voice, "bandpass", 1350.0, 1.3)
    voice = soft_clip(voice, drive=2.2)
    mix_into(buf, voice, 0.12, 0.8)
    # Closing roger beep + squelch
    n_b = int(0.07 * SR)
    beep = [math.sin(TWO_PI * 1820.0 * (i / SR)) * 0.55 for i in range(n_b)]
    mix_into(buf, fade_io(beep, 0.003, 0.008), 0.90, 1.0)
    sq2 = envelope_noise(0.08, rng, "bandpass", 2400.0, 1.5, 0.003, 32.0)
    mix_into(buf, sq2, 0.97, 0.75)
    return [fade_io(buf, 0.003, 0.03)]


def sfx_police_siren_distant(rng: random.Random) -> list[list[float]]:
    dur = 2.40
    n = int(dur * SR)
    buf = [0.0] * n
    phase = 0.0
    for i in range(n):
        t = i / SR
        # Classic wail sweep 540 -> 1160 -> 540 Hz
        f = 850.0 - 310.0 * math.cos(TWO_PI * 0.55 * t)
        phase += TWO_PI * f / SR
        sig = 0.7 * math.sin(phase) + 0.25 * math.sin(2.0 * phase) + 0.1 * math.sin(3.0 * phase)
        env = math.sin(math.pi * i / n) ** 0.5
        buf[i] = sig * env
    # Distance damping + urban echo
    buf = biquad_filter(buf, "lowpass", 1450.0, 0.8)
    buf = simple_reverb(buf, wet=0.32, decay=0.55)
    return to_stereo(fade_io(buf, 0.06, 0.15), spread_ms=6.0)


def sfx_power_blackout_down(rng: random.Random) -> list[list[float]]:
    dur = 1.65
    n = int(dur * SR)
    buf = [0.0] * n
    # Electrical arc crackle at start
    arc = envelope_noise(0.18, rng, "bandpass", 2800.0, 1.0, 0.002, 18.0)
    mix_into(buf, soft_clip(arc, 2.5), 0.02, 0.85)
    # Massive transformer boom + descending 60Hz power grid die-off
    boom = pitch_sweep_sine(0.75, 118.0, 28.0, decay_rate=3.8, attack_sec=0.005, amp=1.0)
    mix_into(buf, boom, 0.03, 1.0)
    phase = 0.0
    for i in range(n):
        t = i / SR
        frac = i / n
        f = 120.0 * ((24.0 / 120.0) ** (frac ** 0.9))
        phase += TWO_PI * f / SR
        env = math.exp(-2.4 * t)
        buf[i] += (0.55 * math.sin(phase) + 0.3 * math.sin(2.0 * phase)) * env * 0.7
    return [fade_io(buf, 0.003, 0.12)]


def sfx_ui_cash_register(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    # Mechanical drawer ka-
    mech = modal_hit(0.09, [(420.0, 0.6, 38.0), (1450.0, 0.5, 55.0)], 0.55, 2200.0, rng)
    mix_into(buf, mech, 0.02, 0.85)
    # Sparkling -ching! coin/bell chord
    for t0, freq, amp in [(0.11, 1567.98, 0.75), (0.14, 2093.00, 0.85), (0.18, 2637.02, 0.7), (0.23, 3135.96, 0.55)]:
        bell = fm_bell(0.65, freq, mod_ratio=2.5, mod_index=1.8, decay=5.5, amp=amp)
        mix_into(buf, bell, t0, 1.0)
    return to_stereo(fade_io(buf, 0.002, 0.05), spread_ms=3.0)


def sfx_ui_unlock_card(rng: random.Random) -> list[list[float]]:
    """Stylized rising major-9th synth chord for unlock banner."""
    buf = zeros(1.35)
    chord = [(0.02, 261.63), (0.07, 392.00), (0.12, 493.88), (0.17, 587.33), (0.22, 659.25), (0.28, 1046.50)]
    for t0, freq in chord:
        voice = fm_bell(1.0, freq, mod_ratio=2.0, mod_index=1.1, decay=2.8, amp=0.5)
        mix_into(buf, voice, t0, 1.0)
    buf = simple_reverb(buf, wet=0.25, decay=0.45)
    return to_stereo(fade_io(buf, 0.008, 0.12), spread_ms=5.0)


def sfx_vehicle_engine_start(rng: random.Random) -> list[list[float]]:
    dur = 1.65
    n = int(dur * SR)
    buf = [0.0] * n
    # 3 starter motor cranks (0.02 - 0.58s)
    for t0 in [0.03, 0.21, 0.39]:
        n_c = int(0.14 * SR)
        crank = [0.0] * n_c
        for i in range(n_c):
            t = i / SR
            env = math.sin(math.pi * i / n_c)
            crank[i] = (0.6 * math.sin(TWO_PI * 95.0 * t) + 0.4 * math.sin(TWO_PI * 190.0 * t) + rng.uniform(-0.2, 0.2)) * env
        mix_into(buf, soft_clip(crank, 1.8), t0, 0.75)
    # Engine catch rev-up & settle into low-poly idle (0.55 - 1.65s)
    phase = 0.0
    for i in range(int(0.54 * SR), n):
        t = (i - int(0.54 * SR)) / SR
        f = 58.0 + 75.0 * math.exp(-3.6 * t) * math.sin(min(math.pi * 0.5, t * 7.0))
        phase += TWO_PI * f / SR
        env = min(1.0, t / 0.06) * math.exp(-0.55 * t)
        eng = 0.65 * math.sin(phase) + 0.45 * math.sin(2.0 * phase) + 0.25 * math.sin(3.0 * phase) + rng.uniform(-0.1, 0.1)
        buf[i] += eng * env * 0.75
    buf = biquad_filter(soft_clip(buf, 1.6), "lowpass", 950.0, 0.8)
    return [fade_io(buf, 0.005, 0.12)]


def sfx_vehicle_horn_short(rng: random.Random) -> list[list[float]]:
    dur = 0.44
    n = int(dur * SR)
    raw = [0.0] * n
    for i in range(n):
        t = i / SR
        # Classic dual-tone car horn (400 Hz + 500 Hz rich brassy harmonics)
        s = 0.0
        for h in range(1, 6):
            s += (math.sin(TWO_PI * 400.0 * h * t) + math.sin(TWO_PI * 500.0 * h * t)) / h
        raw[i] = s * 0.35
    buf = biquad_filter(soft_clip(raw, 1.7), "bandpass", 1100.0, 0.75)
    return [fade_io(buf, 0.012, 0.03)]


def sfx_vehicle_trunk_slam(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.70)
    boom = pitch_sweep_sine(0.24, 115.0, 38.0, decay_rate=15.0, amp=1.0)
    metal = modal_hit(
        0.30,
        [(145.0, 0.7, 13.0), (360.0, 0.5, 19.0), (790.0, 0.35, 28.0), (1650.0, 0.22, 42.0)],
        0.6,
        1400.0,
        rng,
    )
    latch = modal_hit(0.10, [(1950.0, 0.45, 55.0)], 0.5, 2600.0, rng)
    mix_into(buf, boom, 0.02, 1.0)
    mix_into(buf, metal, 0.02, 0.85)
    mix_into(buf, latch, 0.05, 0.7)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_weather_rain_loop(rng: random.Random) -> list[list[float]]:
    dur = 4.20
    # Stereo independent rain beds for natural width
    ch_l = biquad_filter(pink_noise(dur, rng), "bandpass", 2200.0, 0.55)
    ch_r = biquad_filter(pink_noise(dur, rng), "bandpass", 2350.0, 0.55)
    low_l = biquad_filter(pink_noise(dur, rng), "lowpass", 320.0, 0.7)
    low_r = biquad_filter(pink_noise(dur, rng), "lowpass", 320.0, 0.7)
    for i in range(len(ch_l)):
        ch_l[i] = ch_l[i] * 0.75 + low_l[i] * 0.45
        ch_r[i] = ch_r[i] * 0.75 + low_r[i] * 0.45
    # Subtle raindrop patter
    for _ in range(70):
        t0 = rng.uniform(0.05, dur - 0.25)
        f0 = rng.uniform(900.0, 2600.0)
        drop = pitch_sweep_sine(0.022, f0, f0 * 1.3, decay_rate=120.0, amp=0.12)
        target = ch_l if rng.random() < 0.5 else ch_r
        mix_into(target, drop, t0, 1.0)
    return [make_seamless_loop(ch_l, 0.20), make_seamless_loop(ch_r, 0.20)]


def sfx_weather_thunder_clap(rng: random.Random) -> list[list[float]]:
    dur = 2.80
    n = int(dur * SR)
    # Stereo thunder rumble
    l_raw = pink_noise(dur, rng)
    r_raw = pink_noise(dur, rng)
    l_sub = biquad_filter(l_raw, "lowpass", 145.0, 0.85)
    r_sub = biquad_filter(r_raw, "lowpass", 155.0, 0.85)
    l_crk = biquad_filter(l_raw, "bandpass", 950.0, 0.8)
    r_crk = biquad_filter(r_raw, "bandpass", 1050.0, 0.8)

    ch_l = [0.0] * n
    ch_r = [0.0] * n
    for i in range(n):
        t = i / SR
        # Sharp initial lightning crack + rolling echo swells
        crack_env = math.exp(-7.5 * t)
        roll_env = math.exp(-1.15 * t) * (0.65 + 0.35 * math.sin(TWO_PI * 1.35 * t) * math.cos(TWO_PI * 0.65 * t))
        ch_l[i] = l_crk[i] * crack_env * 0.8 + l_sub[i] * roll_env * 1.35
        ch_r[i] = r_crk[i] * crack_env * 0.8 + r_sub[i] * roll_env * 1.35

    boom = pitch_sweep_sine(0.65, 92.0, 32.0, decay_rate=3.5, attack_sec=0.008, amp=0.65)
    mix_into(ch_l, boom, 0.02, 1.0)
    mix_into(ch_r, boom, 0.025, 1.0)
    return [fade_io(ch_l, 0.005, 0.25), fade_io(ch_r, 0.005, 0.25)]


def sfx_fish_bite_alert(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.60)
    bloop = pitch_sweep_sine(0.10, 380.0, 820.0, decay_rate=28.0, attack_sec=0.003, amp=0.65)
    c1 = fm_bell(0.32, 1174.66, mod_ratio=2.0, mod_index=1.2, decay=10.5, amp=0.85)
    c2 = fm_bell(0.42, 1567.98, mod_ratio=2.0, mod_index=1.0, decay=8.5, amp=0.95)
    mix_into(buf, bloop, 0.01, 0.85)
    mix_into(buf, c1, 0.05, 1.0)
    mix_into(buf, c2, 0.16, 1.0)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_fish_catch_fanfare(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.45)
    notes = [(0.02, 523.25), (0.14, 659.25), (0.26, 783.99), (0.38, 1046.50), (0.54, 1318.51)]
    for t0, freq in notes:
        bell = fm_bell(0.75, freq, mod_ratio=2.0, mod_index=1.3, decay=4.2, amp=0.7)
        mix_into(buf, bell, t0, 1.0)
    buf = simple_reverb(buf, wet=0.22, decay=0.4)
    return to_stereo(fade_io(buf, 0.004, 0.08), spread_ms=4.0)


def sfx_fish_legendary_sting(rng: random.Random) -> list[list[float]]:
    buf = zeros(2.10)
    boom = pitch_sweep_sine(0.55, 130.0, 48.0, decay_rate=5.0, amp=0.75)
    mix_into(buf, boom, 0.02, 1.0)
    chord = [(0.04, 293.66), (0.09, 440.00), (0.14, 587.33), (0.20, 739.99), (0.28, 880.00), (0.38, 1174.66), (0.50, 1760.00)]
    for t0, freq in chord:
        v = fm_bell(1.45, freq, mod_ratio=2.5, mod_index=1.8, decay=2.1, amp=0.55)
        mix_into(buf, v, t0, 1.0)
    buf = simple_reverb(buf, wet=0.30, decay=0.55)
    return to_stereo(fade_io(buf, 0.005, 0.16), spread_ms=6.5)


def sfx_mg_lockpick_click(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.35)
    scrape = envelope_noise(0.06, rng, "bandpass", 4400.0, 2.5, 0.004, 42.0)
    pin = modal_hit(0.09, [(2850.0, 0.7, 72.0), (5400.0, 0.5, 95.0), (8100.0, 0.3, 120.0)], 0.75, 4800.0, rng)
    mix_into(buf, scrape, 0.01, 0.55)
    mix_into(buf, pin, 0.055, 1.0)
    return [fade_io(buf, 0.001, 0.02)]


def sfx_mg_safe_unlock(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.10)
    for t0, p in [(0.03, 1.0), (0.24, 0.94), (0.45, 1.05)]:
        slide = envelope_noise(0.14, rng, "bandpass", 1800.0, 1.8, 0.01, 18.0)
        bolt = modal_hit(0.24, [(210.0 * p, 0.85, 16.0), (620.0 * p, 0.55, 25.0), (1680.0 * p, 0.35, 42.0)], 0.6, 1700.0, rng)
        mix_into(buf, slide, t0, 0.65)
        mix_into(buf, bolt, t0 + 0.09, 0.95)
    thud = pitch_sweep_sine(0.24, 120.0, 44.0, decay_rate=14.0, amp=0.8)
    mix_into(buf, thud, 0.56, 1.0)
    buf = simple_reverb(buf, wet=0.18, decay=0.35)
    return [fade_io(buf, 0.002, 0.05)]


def sfx_mg_bugsweep_beep(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.28)
    n = int(0.095 * SR)
    beep = [math.sin(TWO_PI * 2680.0 * (i / SR)) * 0.85 + 0.2 * math.sin(TWO_PI * 5360.0 * (i / SR)) for i in range(n)]
    mix_into(buf, fade_io(beep, 0.003, 0.01), 0.02, 1.0)
    return [fade_io(buf, 0.002, 0.015)]


def sfx_mg_bugsweep_found(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.85)
    c1 = fm_bell(0.22, 1760.0, mod_ratio=1.5, mod_index=1.2, decay=14.0, amp=0.8)
    down = pitch_sweep_sine(0.45, 1480.0, 190.0, decay_rate=4.8, attack_sec=0.005, amp=0.85)
    crackle = envelope_noise(0.18, rng, "bandpass", 3100.0, 1.4, 0.003, 20.0)
    mix_into(buf, c1, 0.02, 0.9)
    mix_into(buf, down, 0.14, 1.0)
    mix_into(buf, crackle, 0.16, 0.65)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_mg_serialgrinder_sparks(rng: random.Random) -> list[list[float]]:
    dur = 1.25
    n = int(dur * SR)
    buf = [0.0] * n
    sparks = biquad_filter(white_noise(dur, rng), "bandpass", 4600.0, 1.1)
    grind = biquad_filter(pink_noise(dur, rng), "bandpass", 1450.0, 1.4)
    for i in range(n):
        t = i / SR
        env = math.sin(math.pi * i / n) ** 0.45
        rpm = 520.0 + 90.0 * math.sin(TWO_PI * 3.5 * t)
        whine = 0.45 * math.sin(TWO_PI * rpm * t) + 0.3 * math.sin(TWO_PI * rpm * 2.0 * t)
        sizzle = sparks[i] * (0.55 + 0.45 * math.sin(TWO_PI * 42.0 * t))
        buf[i] = (whine * 0.55 + grind[i] * 0.65 + sizzle * 0.85) * env
    return [fade_io(soft_clip(buf, 1.6), 0.02, 0.08)]


def sfx_mg_poker_chips(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.72)
    times = [0.02, 0.09, 0.17, 0.24, 0.34, 0.43]
    for idx, t0 in enumerate(times):
        p = 0.94 + (idx % 3) * 0.06 + rng.uniform(-0.02, 0.02)
        clink = modal_hit(
            0.12,
            [(2180.0 * p, 0.75, 45.0), (3890.0 * p, 0.60, 62.0), (6120.0 * p, 0.40, 88.0)],
            0.55,
            4200.0,
            rng,
        )
        mix_into(buf, clink, t0, 0.85 + 0.15 * (idx % 2))
    return [fade_io(buf, 0.002, 0.03)]


def sfx_mg_dice_roll(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    # Cup rattle
    for t0 in [0.02, 0.10, 0.18]:
        r = modal_hit(0.07, [(1350.0, 0.6, 55.0), (2750.0, 0.45, 78.0)], 0.5, 2400.0, rng)
        mix_into(buf, r, t0, 0.8)
    # Tumble bounces on wood
    for idx, (t0, g) in enumerate([(0.30, 1.0), (0.37, 0.85), (0.45, 0.72), (0.52, 0.55), (0.61, 0.40), (0.69, 0.26)]):
        p = 0.92 + (idx % 4) * 0.06
        b = modal_hit(0.08, [(1120.0 * p, 0.7, 62.0), (2420.0 * p, 0.55, 85.0), (4100.0 * p, 0.35, 110.0)], 0.55, 2800.0, rng)
        mix_into(buf, b, t0, g)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_mg_darts_thud(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.45)
    whoosh = envelope_noise(0.10, rng, "bandpass", 1900.0, 1.5, 0.015, 26.0)
    thud = pitch_sweep_sine(0.11, 185.0, 62.0, decay_rate=30.0, amp=1.0)
    cork = modal_hit(0.14, [(220.0, 0.7, 28.0), (580.0, 0.35, 48.0)], 0.5, 1200.0, rng)
    mix_into(buf, whoosh, 0.01, 0.55)
    mix_into(buf, thud, 0.09, 1.0)
    mix_into(buf, cork, 0.09, 0.85)
    return [fade_io(buf, 0.002, 0.03)]


def sfx_mg_cook_sizzle(rng: random.Random) -> list[list[float]]:
    dur = 1.60
    sizz = biquad_filter(white_noise(dur, rng), "bandpass", 5200.0, 0.7)
    warm = biquad_filter(pink_noise(dur, rng), "bandpass", 1800.0, 0.9)
    n = len(sizz)
    buf = [sizz[i] * 0.75 + warm[i] * 0.45 for i in range(n)]
    # Oil pop crackles
    for _ in range(36):
        t0 = rng.uniform(0.04, dur - 0.08)
        pop = envelope_noise(0.018, rng, "highpass", 3600.0, 0.9, 0.001, 140.0)
        mix_into(buf, pop, t0, rng.uniform(0.4, 0.95))
    return [fade_io(buf, 0.04, 0.14)]


def sfx_veh_skate_roll(rng: random.Random) -> list[list[float]]:
    dur = 2.60
    n = int(dur * SR)
    raw = pink_noise(dur, rng)
    asphalt = biquad_filter(raw, "bandpass", 420.0, 0.8)
    bearing = biquad_filter(white_noise(dur, rng), "bandpass", 2400.0, 1.8)
    buf = [asphalt[i] * 0.85 + bearing[i] * 0.18 for i in range(n)]
    # Sidewalk concrete slab cracks (clack-clack)
    for t0 in [0.45, 0.56, 1.45, 1.56]:
        clack = modal_hit(0.06, [(340.0, 0.65, 48.0), (1120.0, 0.4, 75.0)], 0.45, 1400.0, rng)
        mix_into(buf, clack, t0, 0.65)
    return [make_seamless_loop(buf, 0.18)]


def sfx_veh_scooter_bell(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.75)
    for t0 in [0.02, 0.18]:
        ring = modal_hit(
            0.48,
            [(2217.46, 0.85, 6.2), (4434.92, 0.55, 8.8), (6180.0, 0.30, 13.0)],
            0.35,
            4500.0,
            rng,
        )
        mix_into(buf, ring, t0, 1.0)
    return [fade_io(buf, 0.002, 0.04)]


def sfx_veh_engine_idle(rng: random.Random) -> list[list[float]]:
    dur = 2.50
    n = int(dur * SR)
    rumble = biquad_filter(pink_noise(dur, rng), "lowpass", 220.0, 0.9)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        chug = 0.78 + 0.22 * math.sin(TWO_PI * 14.0 * t)
        eng = (
            0.60 * math.sin(TWO_PI * 44.0 * t)
            + 0.42 * math.sin(TWO_PI * 88.0 * t)
            + 0.24 * math.sin(TWO_PI * 132.0 * t)
            + 0.12 * math.sin(TWO_PI * 176.0 * t)
        )
        buf[i] = eng * chug + rumble[i] * 0.45
    buf = biquad_filter(soft_clip(buf, 1.4), "lowpass", 650.0, 0.8)
    return [make_seamless_loop(buf, 0.18)]


def sfx_veh_boat_motor(rng: random.Random) -> list[list[float]]:
    dur = 2.80
    n = int(dur * SR)
    wake = biquad_filter(pink_noise(dur, rng), "bandpass", 1250.0, 0.75)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        putt = 0.65 + 0.35 * math.sin(TWO_PI * 18.0 * t)
        eng = (
            0.55 * math.sin(TWO_PI * 56.0 * t)
            + 0.38 * math.sin(TWO_PI * 112.0 * t)
            + 0.22 * math.sin(TWO_PI * 168.0 * t)
        )
        buf[i] = eng * putt + wake[i] * 0.42
    buf = biquad_filter(soft_clip(buf, 1.5), "lowpass", 1600.0, 0.8)
    return to_stereo(make_seamless_loop(buf, 0.20), spread_ms=4.0)


def sfx_veh_heli_rotor(rng: random.Random) -> list[list[float]]:
    dur = 2.80
    n = int(dur * SR)
    air = biquad_filter(pink_noise(dur, rng), "lowpass", 340.0, 0.85)
    turb = biquad_filter(white_noise(dur, rng), "bandpass", 1850.0, 2.2)
    buf = [0.0] * n
    for i in range(n):
        t = i / SR
        # 11.5 Hz heavy blade slap pulse
        chop = (0.5 + 0.5 * math.sin(TWO_PI * 11.5 * t)) ** 2.2
        sub = math.sin(TWO_PI * 36.0 * t) * chop
        buf[i] = (air[i] * (0.35 + 1.25 * chop) + sub * 0.55 + turb[i] * 0.14)
    return to_stereo(make_seamless_loop(buf, 0.22), spread_ms=5.0)


def sfx_trashbin_lid_open(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.90)
    creak = sfx_door_open_creak(rng)[0][: int(0.45 * SR)]
    clang = modal_hit(
        0.48,
        [(265.0, 0.75, 9.5), (512.0, 0.55, 13.0), (980.0, 0.40, 18.0), (1740.0, 0.25, 28.0)],
        0.55,
        1800.0,
        rng,
    )
    mix_into(buf, creak, 0.02, 0.65)
    mix_into(buf, clang, 0.34, 0.95)
    return [fade_io(buf, 0.005, 0.05)]


def sfx_watercan_refill(rng: random.Random) -> list[list[float]]:
    dur = 1.45
    n = int(dur * SR)
    stream = biquad_filter(pink_noise(dur, rng), "bandpass", 1750.0, 0.8)
    buf = [stream[i] * 0.65 for i in range(n)]
    # Rising pitch hollow-can resonance as water fills
    phase = 0.0
    for i in range(n):
        t = i / SR
        frac = i / n
        f = 240.0 + 380.0 * (frac ** 1.3)
        phase += TWO_PI * f / SR
        buf[i] += math.sin(phase) * 0.22 * math.sin(math.pi * frac)
    for k in range(24):
        t0 = 0.06 + k * 0.052 + rng.uniform(0, 0.015)
        f0 = 420.0 + k * 34.0
        bloop = pitch_sweep_sine(0.04, f0, f0 * 1.4, decay_rate=68.0, amp=0.25)
        mix_into(buf, bloop, t0, 1.0)
    return [fade_io(buf, 0.04, 0.10)]


def sfx_door_slam_angry(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.95)
    boom = pitch_sweep_sine(0.32, 135.0, 34.0, decay_rate=11.0, amp=1.0)
    slam = modal_hit(
        0.42,
        [(118.0, 0.95, 11.0), (265.0, 0.72, 16.0), (620.0, 0.45, 25.0), (1450.0, 0.25, 40.0)],
        0.75,
        1300.0,
        rng,
    )
    rattle = modal_hit(0.18, [(880.0, 0.4, 32.0), (1920.0, 0.3, 48.0)], 0.35, 2200.0, rng)
    mix_into(buf, boom, 0.02, 1.0)
    mix_into(buf, slam, 0.02, 0.95)
    mix_into(buf, rattle, 0.14, 0.65)
    buf = simple_reverb(buf, wet=0.24, decay=0.45)
    return [fade_io(soft_clip(buf, 1.5), 0.002, 0.06)]


def amb_meridian_harbor(rng: random.Random) -> list[list[float]]:
    dur = 4.60
    n = int(dur * SR)
    l_raw = biquad_filter(pink_noise(dur, rng), "lowpass", 620.0, 0.7)
    r_raw = biquad_filter(pink_noise(dur, rng), "lowpass", 660.0, 0.7)
    ch_l = [0.0] * n
    ch_r = [0.0] * n
    for i in range(n):
        t = i / SR
        wave_l = 0.55 + 0.45 * math.sin(TWO_PI * 0.24 * t)
        wave_r = 0.55 + 0.45 * math.sin(TWO_PI * 0.24 * t + 0.8)
        ch_l[i] = l_raw[i] * wave_l
        ch_r[i] = r_raw[i] * wave_r
    # Distant harbor foghorn
    fog = zeros(1.6)
    for i in range(len(fog)):
        t = i / SR
        env = math.sin(math.pi * i / len(fog)) ** 0.6
        fog[i] = (0.65 * math.sin(TWO_PI * 98.0 * t) + 0.35 * math.sin(TWO_PI * 147.0 * t)) * env * 0.28
    mix_into(ch_l, fog, 1.2, 0.85)
    mix_into(ch_r, fog, 1.25, 0.75)
    # Distant gull cries
    for t0, f0 in [(0.55, 1650.0), (2.95, 1520.0)]:
        gull = pitch_sweep_sine(0.28, f0, f0 * 0.62, decay_rate=6.0, attack_sec=0.04, amp=0.18)
        mix_into(ch_l, gull, t0, 0.8)
        mix_into(ch_r, gull, t0 + 0.015, 0.6)
    return [make_seamless_loop(ch_l, 0.25), make_seamless_loop(ch_r, 0.25)]


def amb_meridian_storm_cat12(rng: random.Random) -> list[list[float]]:
    dur = 4.60
    n = int(dur * SR)
    rain_l = biquad_filter(pink_noise(dur, rng), "bandpass", 1800.0, 0.55)
    rain_r = biquad_filter(pink_noise(dur, rng), "bandpass", 1950.0, 0.55)
    gale_l = biquad_filter(pink_noise(dur, rng), "bandpass", 380.0, 1.8)
    gale_r = biquad_filter(pink_noise(dur, rng), "bandpass", 410.0, 1.8)
    ch_l = [0.0] * n
    ch_r = [0.0] * n
    for i in range(n):
        t = i / SR
        howl = 0.6 + 0.4 * math.sin(TWO_PI * 0.35 * t)
        ch_l[i] = rain_l[i] * 0.65 + gale_l[i] * 0.95 * howl
        ch_r[i] = rain_r[i] * 0.65 + gale_r[i] * 0.95 * (1.2 - 0.5 * howl)
    # Distant rolling thunder swell
    th = biquad_filter(pink_noise(1.8, rng), "lowpass", 130.0, 0.8)
    for i in range(len(th)):
        th[i] *= math.sin(math.pi * i / len(th)) * 0.9
    mix_into(ch_l, th, 1.6, 0.85)
    mix_into(ch_r, th, 1.64, 0.85)
    return [make_seamless_loop(ch_l, 0.25), make_seamless_loop(ch_r, 0.25)]


def amb_nightmarket_crowd(rng: random.Random) -> list[list[float]]:
    dur = 4.50
    n = int(dur * SR)
    bed_l = biquad_filter(pink_noise(dur, rng), "bandpass", 720.0, 0.8)
    bed_r = biquad_filter(pink_noise(dur, rng), "bandpass", 780.0, 0.8)
    ch_l = [bed_l[i] * 0.75 for i in range(n)]
    ch_r = [bed_r[i] * 0.75 for i in range(n)]
    # Soft crowd murmur swells + occasional market dish/glass clinks
    for _ in range(14):
        t0 = rng.uniform(0.1, dur - 0.5)
        f = rng.uniform(360.0, 1100.0)
        murmur = envelope_noise(0.35, rng, "bandpass", f, 2.2, 0.06, 4.5, pink=True)
        target = ch_l if rng.random() < 0.5 else ch_r
        mix_into(target, murmur, t0, 0.42)
    for _ in range(8):
        t0 = rng.uniform(0.15, dur - 0.3)
        clink = modal_hit(0.12, [(2400.0, 0.35, 35.0), (4200.0, 0.22, 50.0)], 0.15, 3600.0, rng)
        target = ch_l if rng.random() < 0.5 else ch_r
        mix_into(target, clink, t0, 0.35)
    return [make_seamless_loop(ch_l, 0.25), make_seamless_loop(ch_r, 0.25)]


def amb_underbelly_sewers(rng: random.Random) -> list[list[float]]:
    dur = 4.50
    n = int(dur * SR)
    flow_l = biquad_filter(pink_noise(dur, rng), "bandpass", 280.0, 0.9)
    flow_r = biquad_filter(pink_noise(dur, rng), "bandpass", 310.0, 0.9)
    ch_l = [flow_l[i] * 0.65 for i in range(n)]
    ch_r = [flow_r[i] * 0.65 for i in range(n)]
    # Echoing resonant tunnel water drips
    for t0, f0 in [(0.45, 780.0), (1.35, 920.0), (2.40, 680.0), (3.55, 860.0)]:
        drip = pitch_sweep_sine(0.055, f0, f0 * 1.55, decay_rate=48.0, amp=0.55)
        target = ch_l if int(t0 * 10) % 2 == 0 else ch_r
        mix_into(target, drip, t0, 1.0)
    ch_l = simple_reverb(ch_l, wet=0.38, decay=0.65)
    ch_r = simple_reverb(ch_r, wet=0.38, decay=0.65)
    return [make_seamless_loop(ch_l, 0.25), make_seamless_loop(ch_r, 0.25)]


def amb_radio_meridianfm(rng: random.Random) -> list[list[float]]:
    """Stylized lo-fi noir jazz Rhodes progression (Dm9 -> G13 -> Cmaj9 -> A7alt) + vinyl crackle."""
    dur = 4.80
    n = int(dur * SR)
    buf = [0.0] * n
    chords = [
        (0.0, [146.83, 220.00, 261.63, 329.63, 392.00]),   # Dm9
        (1.2, [196.00, 246.94, 329.63, 349.23, 440.00]),   # G13
        (2.4, [130.81, 196.00, 246.94, 293.66, 329.63]),   # Cmaj9
        (3.6, [110.00, 196.00, 277.18, 311.13, 392.00]),   # A7#9
    ]
    for t0, freqs in chords:
        for f in freqs:
            voice = fm_bell(1.25, f, mod_ratio=1.0, mod_index=0.65, decay=1.4, amp=0.22)
            mix_into(buf, voice, t0, 1.0)
    # Warm lo-fi radio band-limiting + gentle vinyl crackle
    buf = biquad_filter(buf, "lowpass", 2800.0, 0.75)
    buf = biquad_filter(buf, "highpass", 120.0, 0.7)
    hiss = biquad_filter(pink_noise(dur, rng), "bandpass", 2200.0, 0.9)
    for i in range(n):
        buf[i] += hiss[i] * 0.045
    for _ in range(28):
        t0 = rng.uniform(0.05, dur - 0.05)
        pop = envelope_noise(0.008, rng, "highpass", 3500.0, 0.8, 0.001, 260.0)
        mix_into(buf, pop, t0, 0.14)
    buf = simple_reverb(buf, wet=0.22, decay=0.45)
    return to_stereo(make_seamless_loop(buf, 0.25), spread_ms=5.0)


def sfx_ledger_page_found(rng: random.Random) -> list[list[float]]:
    buf = zeros(1.40)
    paper = envelope_noise(0.20, rng, "bandpass", 2600.0, 1.2, 0.01, 16.0)
    mix_into(buf, paper, 0.02, 0.65)
    chord = [(0.10, 329.63), (0.16, 493.88), (0.22, 659.25), (0.30, 783.99), (0.40, 1046.50)]
    for t0, freq in chord:
        v = fm_bell(0.95, freq, mod_ratio=2.0, mod_index=0.9, decay=2.6, amp=0.55)
        mix_into(buf, v, t0, 1.0)
    buf = simple_reverb(buf, wet=0.28, decay=0.5)
    return to_stereo(fade_io(buf, 0.005, 0.10), spread_ms=4.5)


def sfx_generic_fallback(rng: random.Random) -> list[list[float]]:
    buf = zeros(0.45)
    tone = fm_bell(0.35, 523.25, mod_ratio=2.0, mod_index=1.0, decay=8.0, amp=0.8)
    mix_into(buf, tone, 0.02, 1.0)
    return [fade_io(buf, 0.003, 0.03)]


SYNTH_REGISTRY: dict[str, Callable[[random.Random], list[list[float]]]] = {
    "SFX_BlackMarket_Auction_Gavel": sfx_blackmarket_auction_gavel,
    "SFX_Cash_Count_Paper": sfx_cash_count_paper,
    "SFX_Depot_Brick_Slide": sfx_depot_brick_slide,
    "SFX_Depot_Drop_Item": sfx_depot_drop_item,
    "SFX_Depot_Locker_Open": sfx_depot_locker_open,
    "SFX_Depot_Manhole_Lift": sfx_depot_manhole_lift,
    "SFX_Depot_Safe_Beep": sfx_depot_safe_beep,
    "SFX_Depot_Trunk_Pop": sfx_depot_trunk_pop,
    "SFX_Door_Angry_Shout": sfx_door_angry_shout,
    "SFX_Door_Close_Latch": sfx_door_close_latch,
    "SFX_Door_Knock_Metal": sfx_door_knock_metal,
    "SFX_Door_Knock_Wood": sfx_door_knock_wood,
    "SFX_Door_Locked_Rattle": sfx_door_locked_rattle,
    "SFX_Door_Open_Creak": sfx_door_open_creak,
    "SFX_Door_Peephole_Slide": sfx_door_peephole_slide,
    "SFX_Door_Unlock_Bolt": sfx_door_unlock_bolt,
    "SFX_Faction_Deal_Stamp": sfx_faction_deal_stamp,
    "SFX_Farm_Harvest_Snip": sfx_farm_harvest_snip,
    "SFX_Farm_Soil_Scoop": sfx_farm_soil_scoop,
    "SFX_Farm_Water_Pour": sfx_farm_water_pour,
    "SFX_Fishing_Cast_Line": sfx_fishing_cast_line,
    "SFX_Fishing_Catch_Splash": sfx_fishing_catch_splash,
    "SFX_Fishing_Reel_Click": sfx_fishing_reel_Click,
    "SFX_Handcuffs_Click": sfx_handcuffs_click,
    "SFX_Loot_Rummage": sfx_loot_rummage,
    "SFX_Machine_Batch_Done": sfx_machine_batch_done,
    "SFX_Machine_Fault_Buzz": sfx_machine_fault_buzz,
    "SFX_Machine_Loop_Hum": sfx_machine_loop_hum,
    "SFX_Machine_Power_Off": sfx_machine_power_off,
    "SFX_Machine_Power_On": sfx_machine_power_on,
    "SFX_Mix_Blend_Hum": sfx_mix_blend_hum,
    "SFX_Mix_Pour_Liquid": sfx_mix_pour_liquid,
    "SFX_Mix_Powder_Shake": sfx_mix_powder_shake,
    "SFX_Pack_Bag_Zip": sfx_pack_bag_zip,
    "SFX_Pack_Jar_Lid": sfx_pack_jar_lid,
    "SFX_Pack_Tape_Box": sfx_pack_tape_Box,
    "SFX_Phone_Alert_Emergency": sfx_phone_alert_emergency,
    "SFX_Phone_Alert_High": sfx_phone_alert_high,
    "SFX_Phone_Camera_Shutter": sfx_phone_camera_shutter,
    "SFX_Phone_Lower": sfx_phone_lower,
    "SFX_Phone_Notify_Low": sfx_phone_notify_low,
    "SFX_Phone_Notify_Normal": sfx_phone_notify_normal,
    "SFX_Phone_Raise": sfx_phone_raise,
    "SFX_Phone_Swipe": sfx_phone_swipe,
    "SFX_Phone_Tap": sfx_phone_tap,
    "SFX_Phone_TossBurner": sfx_phone_tossburner,
    "SFX_Police_Radio_Chatter": sfx_police_radio_chatter,
    "SFX_Police_Siren_Distant": sfx_police_siren_distant,
    "SFX_Power_Blackout_Down": sfx_power_blackout_down,
    "SFX_UI_Cash_Register": sfx_ui_cash_register,
    "SFX_UI_Unlock_Card": sfx_ui_unlock_card,
    "SFX_Vehicle_Engine_Start": sfx_vehicle_engine_start,
    "SFX_Vehicle_Horn_Short": sfx_vehicle_horn_short,
    "SFX_Vehicle_Trunk_Slam": sfx_vehicle_trunk_slam,
    "SFX_Weather_Rain_Loop": sfx_weather_rain_loop,
    "SFX_Weather_Thunder_Clap": sfx_weather_thunder_clap,
    # V5 34 New SFX / Ambient / Radio Assets
    "SFX_Fish_Cast_Splash": sfx_fishing_cast_line,
    "SFX_Fish_Bite_Alert": sfx_fish_bite_alert,
    "SFX_Fish_Reel_Click": sfx_fishing_reel_Click,
    "SFX_Fish_Catch_Fanfare": sfx_fish_catch_fanfare,
    "SFX_Fish_Legendary_Sting": sfx_fish_legendary_sting,
    "SFX_MG_Lockpick_Click": sfx_mg_lockpick_click,
    "SFX_MG_Safe_Unlock": sfx_mg_safe_unlock,
    "SFX_MG_BugSweep_Beep": sfx_mg_bugsweep_beep,
    "SFX_MG_BugSweep_Found": sfx_mg_bugsweep_found,
    "SFX_MG_SerialGrinder_Sparks": sfx_mg_serialgrinder_sparks,
    "SFX_MG_Court_Gavel": sfx_blackmarket_auction_gavel,
    "SFX_MG_Poker_Chips": sfx_mg_poker_chips,
    "SFX_MG_Dice_Roll": sfx_mg_dice_roll,
    "SFX_MG_Darts_Thud": sfx_mg_darts_thud,
    "SFX_MG_Cook_Sizzle": sfx_mg_cook_sizzle,
    "SFX_MG_Audit_Stamp": sfx_faction_deal_stamp,
    "SFX_Veh_Skate_Roll": sfx_veh_skate_roll,
    "SFX_Veh_Scooter_Bell": sfx_veh_scooter_bell,
    "SFX_Veh_Ignition_Start": sfx_vehicle_engine_start,
    "SFX_Veh_Engine_Idle": sfx_veh_engine_idle,
    "SFX_Veh_Horn_Honk": sfx_vehicle_horn_short,
    "SFX_Veh_Trunk_Open": sfx_depot_trunk_pop,
    "SFX_Veh_Boat_Motor": sfx_veh_boat_motor,
    "SFX_Veh_Heli_Rotor": sfx_veh_heli_rotor,
    "SFX_TrashBin_Lid_Open": sfx_trashbin_lid_open,
    "SFX_WaterCan_Refill": sfx_watercan_refill,
    "SFX_Shears_Snip": sfx_farm_harvest_snip,
    "SFX_Door_Slam_Angry": sfx_door_slam_angry,
    "AMB_Meridian_Harbor": amb_meridian_harbor,
    "AMB_Meridian_Storm_Cat12": amb_meridian_storm_cat12,
    "AMB_NightMarket_Crowd": amb_nightmarket_crowd,
    "AMB_Underbelly_Sewers": amb_underbelly_sewers,
    "AMB_Radio_MeridianFM": amb_radio_meridianfm,
    "SFX_Ledger_Page_Found": sfx_ledger_page_found,
}


# =============================================================================
# Optional ElevenLabs API Support & WAV/OGG File Writers
# =============================================================================

def load_dotenv_key(root: Path, key_name: str = "ELEVENLABS_API_KEY") -> str | None:
    val = os.environ.get(key_name)
    if val:
        return val.strip()
    env_path = root / ".env"
    if not env_path.is_file():
        return None
    try:
        for line in env_path.read_text(encoding="utf-8").splitlines():
            line = line.strip()
            if not line or line.startswith("#") or "=" not in line:
                continue
            k, v = line.split("=", 1)
            if k.strip() == key_name:
                cleaned = v.strip().strip('"').strip("'")
                return cleaned or None
    except OSError:
        return None
    return None


def try_elevenlabs_sfx(api_key: str, prompt: str, out_path: Path) -> bool:
    """Optionally request SFX from ElevenLabs Sound Generation API (requires ffmpeg for mp3->wav)."""
    ffmpeg = shutil.which("ffmpeg")
    if not ffmpeg:
        return False
    url = "https://api.elevenlabs.io/v1/sound-generation"
    payload = json.dumps({"text": prompt, "prompt_influence": 0.45}).encode("utf-8")
    req = urllib.request.Request(
        url,
        data=payload,
        headers={
            "xi-api-key": api_key,
            "Content-Type": "application/json",
            "Accept": "audio/mpeg",
        },
        method="POST",
    )
    try:
        with urllib.request.urlopen(req, timeout=20) as resp:
            mp3_bytes = resp.read()
        with tempfile.NamedTemporaryFile(suffix=".mp3", delete=False) as tmp:
            tmp.write(mp3_bytes)
            tmp_path = Path(tmp.name)
        try:
            out_path.parent.mkdir(parents=True, exist_ok=True)
            cmd = [
                ffmpeg, "-y", "-i", str(tmp_path),
                "-ar", str(SR), "-af", "loudnorm=I=-14:TP=-1:LRA=11",
                str(out_path),
            ]
            res = subprocess.run(cmd, capture_output=True, check=False)
            return res.returncode == 0 and out_path.is_file() and out_path.stat().st_size > 0
        finally:
            tmp_path.unlink(missing_ok=True)
    except (urllib.error.URLError, OSError, TimeoutError):
        return False


def write_wav(path: Path, channels: list[list[float]]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    n_ch = len(channels)
    n_frames = len(channels[0])
    interleaved = array.array("h", [0] * (n_frames * n_ch))
    if n_ch == 1:
        ch0 = channels[0]
        for i, s in enumerate(ch0):
            interleaved[i] = int(clamp(s, -1.0, 1.0) * 32767.0)
    else:
        for i in range(n_frames):
            base = i * n_ch
            for c in range(n_ch):
                interleaved[base + c] = int(clamp(channels[c][i], -1.0, 1.0) * 32767.0)

    with wave.open(str(path), "wb") as wf:
        wf.setnchannels(n_ch)
        wf.setsampwidth(2)  # 16-bit PCM
        wf.setframerate(SR)
        wf.writeframes(interleaved.tobytes())


def find_blender_exe() -> str | None:
    exe = shutil.which("blender")
    if exe:
        return exe
    base = Path(r"C:\Program Files\Blender Foundation")
    if base.is_dir():
        candidates = sorted(base.glob("Blender */blender.exe"), reverse=True)
        if candidates:
            return str(candidates[0])
    return None


def transcode_ogg_batch_blender(jobs: list[tuple[Path, Path, int]]) -> None:
    """Transcode a batch of (tmp_wav, out_ogg, n_channels) in one headless Blender aud call."""
    if not jobs:
        return
    blender = find_blender_exe()
    if not blender:
        raise RuntimeError("Cannot encode .ogg: neither ffmpeg nor Blender was found.")
    manifest = [{"wav": str(w), "ogg": str(o), "ch": ch} for w, o, ch in jobs]
    with tempfile.NamedTemporaryFile(mode="w", suffix=".json", delete=False, encoding="utf-8") as mf:
        json.dump(manifest, mf)
        manifest_path = Path(mf.name)
    script = (
        "import aud, json, sys\n"
        "from pathlib import Path\n"
        "jobs = json.loads(Path(sys.argv[-1]).read_text(encoding='utf-8'))\n"
        "for j in jobs:\n"
        "    Path(j['ogg']).parent.mkdir(parents=True, exist_ok=True)\n"
        "    s = aud.Sound(j['wav'])\n"
        "    s.write(j['ogg'], 44100, int(j['ch']), aud.FORMAT_FLOAT32, aud.CONTAINER_OGG, aud.CODEC_VORBIS, 160000, 4096)\n"
    )
    with tempfile.NamedTemporaryFile(mode="w", suffix=".py", delete=False, encoding="utf-8") as sf:
        sf.write(script)
        script_path = Path(sf.name)
    try:
        cmd = [blender, "--background", "--python", str(script_path), "--", str(manifest_path)]
        res = subprocess.run(cmd, capture_output=True, text=True, check=False)
        if res.returncode != 0:
            raise RuntimeError(f"Blender aud OGG transcode failed: {res.stderr or res.stdout}")
    finally:
        manifest_path.unlink(missing_ok=True)
        script_path.unlink(missing_ok=True)


def write_audio(path: Path, channels: list[list[float]], ogg_queue: list[tuple[Path, Path, int]] | None = None) -> None:
    ext = path.suffix.lower()
    if ext == ".wav":
        write_wav(path, channels)
        return
    ffmpeg = shutil.which("ffmpeg")
    if ffmpeg:
        with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
            tmp_wav = Path(tmp.name)
        try:
            write_wav(tmp_wav, channels)
            path.parent.mkdir(parents=True, exist_ok=True)
            cmd = [ffmpeg, "-y", "-i", str(tmp_wav), "-ar", str(SR), str(path)]
            res = subprocess.run(cmd, capture_output=True, check=False)
            if res.returncode != 0:
                raise RuntimeError(f"ffmpeg failed for {path}: {res.stderr.decode(errors='ignore')}")
        finally:
            tmp_wav.unlink(missing_ok=True)
        return
    if ext == ".ogg" and ogg_queue is not None:
        with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tmp:
            tmp_wav = Path(tmp.name)
        write_wav(tmp_wav, channels)
        ogg_queue.append((tmp_wav, path, len(channels)))
        return
    raise RuntimeError(f"Cannot encode {ext} for {path}: ffmpeg not found on PATH")


# =============================================================================
# CSV Loader & Main Runner
# =============================================================================

def load_audio_requests(csv_path: Path) -> list[dict[str, str]]:
    rows: list[dict[str, str]] = []
    with csv_path.open("r", encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            out_path = (row.get("outputPath") or "").strip()
            atype = (row.get("assetType") or "").strip().lower()
            if (
                "audio/" in out_path.lower()
                or "audio\\" in out_path.lower()
                or "audio" in atype
                or "sfx" in atype
            ):
                rows.append(row)
    return rows


def main() -> int:
    parser = argparse.ArgumentParser(description="Generate all Phase 2B Audio/SFX assets from Contract/AssetRequests.csv")
    parser.add_argument("--root", type=Path, default=Path(__file__).resolve().parents[2], help="Project root directory")
    parser.add_argument("--use-elevenlabs", action="store_true", help="Use ELEVENLABS_API_KEY if present")
    parser.add_argument("--force", action="store_true", help="Regenerate all audio even if already ready on disk")
    args = parser.parse_args()

    root = args.root.resolve()
    csv_path = root / "Contract" / "AssetRequests.csv"
    if not csv_path.is_file():
        print(f"[ERR] Missing {csv_path}")
        return 1

    audio_rows = load_audio_requests(csv_path)
    api_key = load_dotenv_key(root) if args.use_elevenlabs else None
    mode = "ElevenLabs + Procedural Fallback" if api_key else "Procedural DSP Synthesis (44.1kHz 16-bit / OGG Vorbis)"
    print(f"=== Phase 2B Audio Pipeline ({len(audio_rows)} assets) | Mode: {mode} ===")

    lufs_values: list[float] = []
    peak_values: list[float] = []
    missing_synth: list[str] = []
    ogg_queue: list[tuple[Path, Path, int]] = []
    generated = 0
    preserved = 0

    for idx, row in enumerate(audio_rows, start=1):
        asset_id = (row.get("assetId") or "").strip()
        rel_path = (row.get("outputPath") or "").strip()
        spec = (row.get("specNotes") or "").strip()
        status = (row.get("status") or "").strip().lower()
        out_path = root / rel_path

        if not args.force and status == "ready" and out_path.is_file() and out_path.stat().st_size > 0:
            preserved += 1
            continue

        used_api = False
        if api_key:
            used_api = try_elevenlabs_sfx(api_key, f"{asset_id.replace('_', ' ')}: {spec}", out_path)

        if not used_api:
            synth_fn = SYNTH_REGISTRY.get(asset_id)
            if synth_fn is None:
                missing_synth.append(asset_id)
                synth_fn = sfx_generic_fallback
            rng = make_rng(asset_id)
            raw_channels = synth_fn(rng)
            norm_channels, lufs, peak_db = normalize_lufs(raw_channels)
            write_audio(out_path, norm_channels, ogg_queue=ogg_queue)
            lufs_values.append(lufs)
            peak_values.append(peak_db)
            ch_label = "ST" if len(norm_channels) == 2 else "MO"
            dur_s = len(norm_channels[0]) / SR
            sz = out_path.stat().st_size if out_path.is_file() else 0
            ext_tag = "OGG*" if out_path.suffix.lower() == ".ogg" and not out_path.is_file() else f"{sz:7d} B"
            print(f"[{idx:02d}/{len(audio_rows)}] {asset_id:<32s} {ch_label} {dur_s:4.2f}s | {lufs:6.2f} LUFS | pk {peak_db:5.2f} dBFS | {ext_tag}")
        else:
            sz = out_path.stat().st_size
            print(f"[{idx:02d}/{len(audio_rows)}] {asset_id:<32s} API | {sz:7d} B")

        generated += 1

    # Batch-transcode queued .ogg files via Blender aud (Ogg Vorbis 160 kbps)
    if ogg_queue:
        print(f"[generate_audio] Encoding {len(ogg_queue)} OGG Vorbis files via Blender aud...")
        try:
            transcode_ogg_batch_blender(ogg_queue)
        finally:
            for tmp_wav, _out_ogg, _ch in ogg_queue:
                tmp_wav.unlink(missing_ok=True)
        for _tmp_wav, out_ogg, _ch in ogg_queue:
            sz = out_ogg.stat().st_size if out_ogg.is_file() else 0
            print(f"  [OGG] {out_ogg.name:<36s} {sz:7d} B")

    # Verification pass
    verified = 0
    for row in audio_rows:
        p = root / (row.get("outputPath") or "").strip()
        if p.is_file() and p.stat().st_size > 0:
            verified += 1

    print("=" * 78)
    print(f"Generated: {generated} | Preserved ready: {preserved} | Verified on disk (>0 B): {verified}/{len(audio_rows)}")
    if lufs_values:
        print(
            f"Loudness:  min={min(lufs_values):.2f} LUFS, avg={sum(lufs_values)/len(lufs_values):.2f} LUFS, "
            f"max={max(lufs_values):.2f} LUFS | max true-peak={max(peak_values):.2f} dBFS (ceiling -1.00 dBFS)"
        )
    if missing_synth:
        print(f"[WARN] Used generic fallback for: {missing_synth}")
    print("=" * 78)
    return 0 if verified == len(audio_rows) else 1


if __name__ == "__main__":
    raise SystemExit(main())
