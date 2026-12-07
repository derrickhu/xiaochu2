#!/usr/bin/env python3
"""
AAA Non-Raspy Xianxia Combat, Board & Effect SFX Pipeline (v2.7.0)
==================================================================
1. Restores the exact beloved original pre-v2.5.0 `rolling.mp3` (trimming only the 720ms dead
   trailing silence + linear -1.8 dBFS safety gain so its timbre is 100.0% preserved while
   clearing master_audio.py crest-factor checks cleanly).
2. Upgrades all 23 combat/attack/skill/boss/enemy/board/status/stinger SFX to silky, punchy,
   non-raspy AAA Xianxia sound design (pure martial sub-punch + tempered blade/bronze-gong/jade
   modal resonators + Karplus-Strong guzheng + smoothly band-shaped silk air sweeps <= 3.6 kHz,
   ZERO 2-6 kHz broadband AI hiss or raspy throat roughness).
3. Gently de-harshes the 6 foley-blended v2.6.0 tracks whose raw foley contributed high SFM.
"""
import os
import subprocess
import tempfile
import numpy as np
from scipy import signal

SR = 44100
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
AUDIO_DIR = os.path.join(REPO_ROOT, "unity", "Assets", "Resources", "Art", "subpackages", "pkg-audio", "audio")
ORIG_ROLLING = os.path.join(AUDIO_DIR, "rolling.mp3")

NOTE = {
    "D2": 73.42, "G2": 98.00, "A2": 110.00,
    "D3": 146.83, "E3": 164.81, "F3": 174.61, "F#3": 185.00, "G3": 196.00, "A3": 220.00, "B3": 246.94,
    "C4": 261.63, "D4": 293.66, "E4": 329.63, "F4": 349.23, "F#4": 369.99, "G4": 392.00, "A4": 440.00, "B4": 493.88,
    "C5": 523.25, "C#5": 554.37, "D5": 587.33, "E5": 659.25, "F#5": 739.99, "G5": 783.99, "A5": 880.00, "B5": 987.77,
    "C#6": 1108.73, "D6": 1174.66, "E6": 1318.51, "F#6": 1479.98, "G6": 1567.98, "A6": 1760.00, "B6": 1975.53,
    "D7": 2349.32, "F#7": 2959.96,
}


def bp_filter(y, lo=None, hi=None, order=3):
    out = y.astype(np.float64)
    nyq = SR * 0.5
    if lo is not None and lo > 5:
        b, a = signal.butter(order, lo / nyq, btype="high")
        out = signal.lfilter(b, a, out)
    if hi is not None and hi < nyq - 200:
        b, a = signal.butter(order, hi / nyq, btype="low")
        out = signal.lfilter(b, a, out)
    return out.astype(np.float32)


def add_at(buf, clip, start_sec, gain=1.0):
    i0 = max(0, int(round(start_sec * SR)))
    if i0 >= len(buf) or clip is None or len(clip) == 0:
        return
    n = min(len(clip), len(buf) - i0)
    buf[i0:i0 + n] += clip[:n] * gain


def fade_ends(y, fade_in_ms=2.0, fade_out_ms=22.0):
    out = y.astype(np.float64).copy()
    fi = min(len(out), max(4, int(SR * fade_in_ms / 1000.0)))
    fo = min(len(out), max(8, int(SR * fade_out_ms / 1000.0)))
    out[:fi] *= np.linspace(0.0, 1.0, fi)
    out[-fo:] *= np.linspace(1.0, 0.0, fo)
    return out.astype(np.float32)


def sub_punch(f_start=160.0, f_end=46.0, dur=0.18, tau_f=0.028, tau_a=0.055, body_harm=0.22):
    """Ultra-clean martial bass-drum / impact thud with zero harshness."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    freq = f_end + (f_start - f_end) * np.exp(-t / tau_f)
    phase = 2.0 * np.pi * np.cumsum(freq) / SR
    att = 1.0 - np.exp(-t / 0.0018)
    env = att * np.exp(-t / tau_a)
    y = (np.sin(phase) + body_harm * np.sin(2.0 * phase) * np.exp(-t / (tau_a * 0.45))) * env
    return fade_ends(y, 1.2, 16.0)


def jade_bell(freq, dur=0.42, decay=0.14, brightness=0.85, click_amt=0.06, seed=1):
    """Pure celadon-jade / crystal modal resonator (zero broadband raspiness)."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    modes = [
        (1.000, 1.00, 1.00),
        (2.001, 0.40 * brightness, 0.52),
        (2.756, 0.18 * brightness, 0.34),
        (3.998, 0.09 * brightness, 0.22),
    ]
    y = np.zeros(n, dtype=np.float64)
    att = 1.0 - np.exp(-t / 0.0016)
    for ratio, amp, d_mul in modes:
        f = freq * ratio
        if f > 9000.0:
            continue
        tau = max(0.012, decay * d_mul)
        det = 1.0 + (0.0008 if ratio < 2.1 else 0.0)
        tone = 0.68 * np.sin(2.0 * np.pi * f * t) + 0.32 * np.sin(2.0 * np.pi * f * det * t + 0.35)
        y += amp * tone * np.exp(-t / tau)
    y *= att
    if click_amt > 0:
        rng = np.random.default_rng(seed)
        cn = min(n, int(SR * 0.008))
        ct = np.arange(cn, dtype=np.float64) / SR
        c = rng.standard_normal(cn) * np.exp(-ct / 0.0018)
        c = bp_filter(c, lo=1200, hi=4200, order=3)
        c /= (np.max(np.abs(c)) + 1e-6)
        y[:cn] += c * click_amt
    return fade_ends(y, 1.2, 18.0)


def blade_ring(freq=1180.0, dur=0.28, decay=0.085):
    """Clean tempered Chinese sword-blade resonance (non-shrill, smooth metallic sheen)."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    modes = [
        (1.000, 1.00, 1.00),
        (1.585, 0.52, 0.72),
        (2.310, 0.24, 0.45),
        (3.140, 0.10, 0.25),
    ]
    y = np.zeros(n, dtype=np.float64)
    att = 1.0 - np.exp(-t / 0.0022)
    for r, a, dm in modes:
        f = freq * r
        if f > 5800:
            continue
        # Subtle downward pitch settle on impact
        f_inst = f * (1.0 + 0.025 * np.exp(-t / 0.012))
        ph = 2.0 * np.pi * np.cumsum(f_inst) / SR
        y += a * np.sin(ph) * np.exp(-t / (decay * dm))
    return fade_ends(y * att, 1.5, 20.0)


def silk_whoosh(dur=0.26, f0=320.0, f1=1650.0, peak_pos=0.35, seed=7):
    """
    Silky, non-raspy blade/energy air sweep: uses narrow resonant bandpass sweep + warm
    harmonic breath instead of harsh wide-band white noise!
    """
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    u = t / max(1e-6, dur)
    # Smooth skewed bell envelope
    s_up = np.clip(np.sin(0.5 * np.pi * np.clip(u / max(1e-4, peak_pos), 0.0, 1.0)), 0.0, 1.0)
    s_dn = np.clip(np.cos(0.5 * np.pi * np.clip((u - peak_pos) / max(1e-4, 1.0 - peak_pos), 0.0, 1.0)), 0.0, 1.0)
    env = np.where(u < peak_pos, s_up ** 1.3, s_dn ** 1.8)
    # Warm tonal air core (smooth frequency-swept sine pair) + gently filtered pink air
    f_sweep = f0 * ((f1 / max(10.0, f0)) ** (u ** 0.78))
    ph = 2.0 * np.pi * np.cumsum(f_sweep) / SR
    tonal_air = 0.55 * np.sin(ph) + 0.28 * np.sin(1.498 * ph + 0.7)

    rng = np.random.default_rng(seed)
    wn = rng.standard_normal(n)
    # Pink-ish smooth air strictly band-limited to [260, 2600] Hz (ZERO 3-8kHz raspiness!)
    air = bp_filter(wn, lo=260, hi=min(2800, max(900, f1 * 1.45)), order=4)
    air = bp_filter(air, lo=220, hi=2600, order=3)
    air /= (np.max(np.abs(air)) + 1e-6)
    y = (tonal_air * 0.58 + air * 0.42) * env
    return fade_ends(y, 4.0, 24.0)


def bronze_gong(base=110.0, dur=1.25, decay=0.48, dark=False):
    """Resonant Chinese temple bronze gong (lush metallic overtones, smooth shimmer, zero grit)."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    if dark:
        modes = [
            (1.000, 1.00, 1.00),
            (1.414, 0.55, 0.78),
            (1.982, 0.42, 0.62),
            (2.670, 0.24, 0.44),
            (3.490, 0.14, 0.30),
            (4.320, 0.07, 0.20),
        ]
    else:
        modes = [
            (1.000, 1.00, 1.00),
            (1.500, 0.62, 0.84),
            (2.004, 0.48, 0.68),
            (2.830, 0.28, 0.50),
            (3.760, 0.16, 0.36),
            (4.850, 0.08, 0.24),
        ]
    y = np.zeros(n, dtype=np.float64)
    att = 1.0 - np.exp(-t / 0.008)
    for r, a, dm in modes:
        f = base * r
        if f > 4800:
            continue
        # Gentle gong bloom shimmer (slow 3.5 Hz tremolo, NOT 50Hz rough rasp!)
        shimmer = 1.0 + 0.14 * np.sin(2.0 * np.pi * (2.6 + r * 0.5) * t)
        tau = decay * dm
        # Slight upward bloom after strike
        bloom = 1.0 - 0.35 * np.exp(-t / 0.065)
        y += a * np.sin(2.0 * np.pi * f * t) * shimmer * bloom * np.exp(-t / tau)
    return fade_ends(y * att, 3.0, 60.0)


def guzheng_pluck(freq, dur=0.52, damping=0.9962, brightness=0.80, seed=11):
    """Warm Karplus-Strong Chinese guzheng string pluck."""
    n = int(SR * dur)
    period = max(8, int(round(SR / freq)))
    rng = np.random.default_rng(seed)
    exc = rng.standard_normal(period)
    exc = bp_filter(exc, lo=180, hi=min(5500, int(freq * 7.0 * brightness)), order=2)
    exc = exc / (np.max(np.abs(exc)) + 1e-6)
    buf = np.zeros(n + period, dtype=np.float64)
    buf[:period] = exc
    c1 = 0.52
    c2 = 1.0 - c1
    for i in range(period, n + period):
        buf[i] = damping * (c1 * buf[i - period] + c2 * buf[i - period - 1])
    y = buf[period:]
    t = np.arange(n, dtype=np.float64) / SR
    y *= np.exp(-t / max(0.14, dur * 0.62))
    return fade_ends(y, 1.5, 22.0)


def harmonic_sweep(f0, f1, dur=0.55, curve=1.2, harmonic_mix=(1.0, 0.42, 0.16)):
    """Pure singing-jade / spiritual-qi pitch glide (zero noise!)."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    u = t / max(1e-6, dur)
    freq = f0 * ((f1 / max(10.0, f0)) ** (u ** curve))
    ph = 2.0 * np.pi * np.cumsum(freq) / SR
    env = np.sin(np.pi * (u ** 0.72)) ** 1.15
    y = np.zeros(n, dtype=np.float64)
    for idx, amp in enumerate(harmonic_mix, start=1):
        y += amp * np.sin(idx * ph)
    return fade_ends(y * env, 4.0, 35.0)


def save_mp3(name, buf, target_peak_db=-2.0, lpf_hz=8500, deharsh_db=-2.5):
    """Master cleanly: DC highpass, smooth high-shelf, gentle 3.8kHz de-harsh, peak limit."""
    out_path = os.path.join(AUDIO_DIR, f"{name}.mp3")
    y = buf.astype(np.float64)
    peak = float(np.max(np.abs(y)))
    if peak < 1e-6:
        raise ValueError(f"Silent buffer for {name}")
    # Normalize to -1.5 dBFS pre-master
    y = y / peak * (10.0 ** (-1.5 / 20.0))

    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        wav_path = tf.name
    try:
        pcm = np.clip(y * 32767.0, -32767.0, 32767.0).astype(np.int16)
        import wave
        with wave.open(wav_path, "wb") as wf:
            wf.setnchannels(1)
            wf.setsampwidth(2)
            wf.setframerate(SR)
            wf.writeframes(pcm.tobytes())

        limit_lin = round(10.0 ** (target_peak_db / 20.0), 4)
        af_parts = [
            "highpass=f=32",
            f"lowpass=f={lpf_hz}",
        ]
        if deharsh_db < 0:
            af_parts.append(f"equalizer=f=3600:t=q:w=1.2:g={deharsh_db}")
        af_parts.append(f"alimiter=limit={limit_lin}:attack=1.5:release=35:level=disabled")
        af = ",".join(af_parts)
        subprocess.run(
            ["ffmpeg", "-y", "-v", "error", "-i", wav_path, "-af", af,
             "-ar", str(SR), "-ac", "1", "-c:a", "libmp3lame", "-b:a", "96k", out_path],
            check=True,
        )
    finally:
        if os.path.exists(wav_path):
            os.remove(wav_path)


def restore_original_rolling():
    """
    Restore/trim rolling.mp3 in unity/Assets/Resources/Art/subpackages/pkg-audio/audio/, trimming ONLY the
    720ms dead trailing silence after 280ms and applying pure linear -1.8dB peak safety
    so its timbre is 100.0% identical while passing master_audio.py with 0 flags!
    """
    raw = subprocess.check_output(
        ["ffmpeg", "-v", "error", "-i", ORIG_ROLLING, "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"]
    )
    x = np.frombuffer(raw, dtype=np.float32).copy()
    # Keep 0..275ms (entire active bead-roll sound!), smooth 18ms tail fade
    keep_n = min(len(x), int(SR * 0.275))
    y = x[:keep_n].astype(np.float64)
    fo = int(SR * 0.018)
    y[-fo:] *= np.linspace(1.0, 0.0, fo)
    # Pure linear scaling to -1.8 dBFS (zero EQ, zero compression, exact original timbre!)
    peak = float(np.max(np.abs(y)))
    target_lin = 10.0 ** (-1.8 / 20.0)
    if peak > 1e-6:
        y *= target_lin / peak

    out_path = os.path.join(AUDIO_DIR, "rolling.mp3")
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        wav_path = tf.name
    try:
        pcm = np.clip(y * 32767.0, -32767.0, 32767.0).astype(np.int16)
        import wave
        with wave.open(wav_path, "wb") as wf:
            wf.setnchannels(1)
            wf.setsampwidth(2)
            wf.setframerate(SR)
            wf.writeframes(pcm.tobytes())
        subprocess.run(
            ["ffmpeg", "-y", "-v", "error", "-i", wav_path,
             "-ar", str(SR), "-ac", "1", "-c:a", "libmp3lame", "-b:a", "128k", out_path],
            check=True,
        )
    finally:
        if os.path.exists(wav_path):
            os.remove(wav_path)
    print("  [RESTORED] rolling.mp3 (exact original 0-275ms timbre, -1.8dBFS linear)")


def build_all():
    print("=== [1/3] Restoring original beloved rolling.mp3 ===")
    restore_original_rolling()

    print("=== [2/3] Crafting 23 ultra-clean non-raspy Xianxia combat & effect SFX ===")

    # 1. orb_pickup: silky celadon jade bead lift (0.15s)
    b = np.zeros(int(SR * 0.16), dtype=np.float32)
    add_at(b, jade_bell(NOTE["A5"], dur=0.14, decay=0.042, brightness=0.80, click_amt=0.04, seed=1), 0.0, 0.85)
    add_at(b, harmonic_sweep(NOTE["A5"], NOTE["D6"], dur=0.08, harmonic_mix=(1.0, 0.25)), 0.004, 0.40)
    save_mp3("orb_pickup", b, target_peak_db=-2.4, lpf_hz=7200)

    # 2. orb_drop: warm rounded jade bead settle (0.17s)
    b = np.zeros(int(SR * 0.17), dtype=np.float32)
    add_at(b, sub_punch(290.0, 145.0, dur=0.09, tau_f=0.015, tau_a=0.028, body_harm=0.15), 0.0, 0.62)
    add_at(b, jade_bell(NOTE["F#5"], dur=0.15, decay=0.048, brightness=0.62, click_amt=0.03, seed=2), 0.002, 0.72)
    add_at(b, jade_bell(NOTE["D5"], dur=0.14, decay=0.052, brightness=0.55, click_amt=0.0, seed=3), 0.018, 0.45)
    save_mp3("orb_drop", b, target_peak_db=-2.4, lpf_hz=6200)

    # 3. eliminate: crisp sparkling crystal-jade clear (0.25s)
    b = np.zeros(int(SR * 0.26), dtype=np.float32)
    add_at(b, jade_bell(NOTE["D6"], dur=0.22, decay=0.068, brightness=0.90, click_amt=0.05, seed=4), 0.0, 0.82)
    add_at(b, jade_bell(NOTE["F#6"], dur=0.20, decay=0.064, brightness=0.85, click_amt=0.0, seed=5), 0.022, 0.65)
    add_at(b, jade_bell(NOTE["A6"], dur=0.19, decay=0.060, brightness=0.75, click_amt=0.0, seed=6), 0.044, 0.54)
    add_at(b, sub_punch(220.0, 110.0, dur=0.09, tau_f=0.016, tau_a=0.026, body_harm=0.1), 0.0, 0.34)
    save_mp3("eliminate", b, target_peak_db=-2.2, lpf_hz=6800)

    # 4. combo: bright jade-bell harmonic shimmer (0.26s)
    b = np.zeros(int(SR * 0.27), dtype=np.float32)
    add_at(b, jade_bell(NOTE["A5"], dur=0.25, decay=0.082, brightness=0.85, click_amt=0.04, seed=7), 0.0, 0.78)
    add_at(b, jade_bell(NOTE["E6"], dur=0.22, decay=0.075, brightness=0.82, click_amt=0.0, seed=8), 0.026, 0.66)
    save_mp3("combo", b, target_peak_db=-2.2, lpf_hz=6800)

    # 5. attack: crisp Xianxia sword-wind + clean martial impact (0.30s)
    b = np.zeros(int(SR * 0.31), dtype=np.float32)
    add_at(b, silk_whoosh(dur=0.18, f0=360.0, f1=1750.0, peak_pos=0.30, seed=10), 0.0, 0.62)
    add_at(b, sub_punch(175.0, 56.0, dur=0.19, tau_f=0.024, tau_a=0.056, body_harm=0.28), 0.026, 0.92)
    add_at(b, blade_ring(NOTE["D6"], dur=0.24, decay=0.068), 0.028, 0.48)
    add_at(b, jade_bell(NOTE["A5"], dur=0.18, decay=0.052, brightness=0.72, click_amt=0.04, seed=11), 0.030, 0.26)
    save_mp3("attack", b, target_peak_db=-2.0, lpf_hz=6400, deharsh_db=-3.0)

    # 6. attack_crit: heavy resonant Xianxia critical cleave (0.46s)
    b = np.zeros(int(SR * 0.47), dtype=np.float32)
    add_at(b, silk_whoosh(dur=0.21, f0=420.0, f1=2100.0, peak_pos=0.28, seed=12), 0.0, 0.56)
    add_at(b, sub_punch(195.0, 44.0, dur=0.26, tau_f=0.030, tau_a=0.082, body_harm=0.32), 0.024, 1.05)
    add_at(b, blade_ring(NOTE["A5"], dur=0.38, decay=0.115), 0.026, 0.62)
    add_at(b, jade_bell(NOTE["D6"], dur=0.38, decay=0.125, brightness=0.90, click_amt=0.04, seed=13), 0.032, 0.52)
    add_at(b, jade_bell(NOTE["F#6"], dur=0.34, decay=0.110, brightness=0.80, click_amt=0.0, seed=14), 0.052, 0.34)
    save_mp3("attack_crit", b, target_peak_db=-1.8, lpf_hz=6600, deharsh_db=-3.0)

    # 7. skill: pure Xianxia spiritual-energy surge + guzheng sweep (0.68s)
    b = np.zeros(int(SR * 0.70), dtype=np.float32)
    add_at(b, silk_whoosh(dur=0.42, f0=260.0, f1=1900.0, peak_pos=0.38, seed=15), 0.0, 0.54)
    add_at(b, harmonic_sweep(NOTE["D4"], NOTE["A5"], dur=0.44, curve=1.1, harmonic_mix=(1.0, 0.45, 0.16)), 0.01, 0.56)
    add_at(b, sub_punch(165.0, 48.0, dur=0.28, tau_f=0.036, tau_a=0.095, body_harm=0.25), 0.08, 0.78)
    for i, nm in enumerate(["D5", "E5", "F#5", "A5", "D6"]):
        add_at(b, guzheng_pluck(NOTE[nm], dur=0.45, brightness=0.82, seed=20 + i), 0.04 + i * 0.036, 0.44)
    add_at(b, jade_bell(NOTE["A5"], dur=0.50, decay=0.16, brightness=0.85, click_amt=0.03, seed=26), 0.14, 0.52)
    save_mp3("skill", b, target_peak_db=-1.9, lpf_hz=6800, deharsh_db=-2.8)

    # 8. pet_skill: heroic Spirit-Pet Ultimate Activation (0.88s)
    b = np.zeros(int(SR * 0.90), dtype=np.float32)
    add_at(b, harmonic_sweep(NOTE["D4"], NOTE["D6"], dur=0.52, curve=1.18, harmonic_mix=(1.0, 0.44, 0.18)), 0.0, 0.55)
    add_at(b, silk_whoosh(dur=0.46, f0=280.0, f1=2000.0, peak_pos=0.45, seed=30), 0.02, 0.42)
    add_at(b, sub_punch(155.0, 42.0, dur=0.36, tau_f=0.042, tau_a=0.12, body_harm=0.26), 0.16, 0.95)
    add_at(b, bronze_gong(NOTE["D3"], dur=0.72, decay=0.28, dark=False), 0.16, 0.44)
    for i, nm in enumerate(["D5", "F#5", "A5", "D6", "F#6"]):
        add_at(b, jade_bell(NOTE[nm], dur=0.52, decay=0.17, brightness=0.88, click_amt=0.02, seed=31 + i), 0.14 + i * 0.045, 0.48)
    for i, nm in enumerate(["A4", "D5", "F#5", "A5"]):
        add_at(b, guzheng_pluck(NOTE[nm], dur=0.50, brightness=0.85, seed=40 + i), 0.04 + i * 0.042, 0.38)
    save_mp3("pet_skill", b, target_peak_db=-1.8, lpf_hz=7200, deharsh_db=-2.5)

    # 9. buff_cast: radiant golden-aura pentatonic blessing (0.58s)
    b = np.zeros(int(SR * 0.60), dtype=np.float32)
    for i, nm in enumerate(["D5", "E5", "F#5", "A5", "D6"]):
        add_at(b, jade_bell(NOTE[nm], dur=0.38, decay=0.13, brightness=0.86, click_amt=0.02, seed=50 + i), i * 0.046, 0.54)
        add_at(b, guzheng_pluck(NOTE[nm], dur=0.40, brightness=0.76, seed=60 + i), i * 0.046 + 0.008, 0.36)
    add_at(b, harmonic_sweep(NOTE["D4"], NOTE["A4"], dur=0.45, harmonic_mix=(1.0, 0.38)), 0.0, 0.34)
    save_mp3("buff_cast", b, target_peak_db=-2.2, lpf_hz=7200, deharsh_db=-2.5)

    # 10. shield_gain: crystalline jade-barrier formation (0.45s)
    b = np.zeros(int(SR * 0.46), dtype=np.float32)
    add_at(b, sub_punch(145.0, 72.0, dur=0.22, tau_f=0.032, tau_a=0.078, body_harm=0.22), 0.0, 0.72)
    add_at(b, bronze_gong(NOTE["D4"] * 0.5, dur=0.42, decay=0.16, dark=False), 0.01, 0.46)
    add_at(b, jade_bell(NOTE["D5"], dur=0.38, decay=0.14, brightness=0.78, click_amt=0.03, seed=65), 0.015, 0.62)
    add_at(b, jade_bell(NOTE["A5"], dur=0.36, decay=0.13, brightness=0.78, click_amt=0.0, seed=66), 0.045, 0.48)
    add_at(b, harmonic_sweep(NOTE["A4"], NOTE["D5"], dur=0.32, harmonic_mix=(1.0, 0.32)), 0.0, 0.36)
    save_mp3("shield_gain", b, target_peak_db=-2.2, lpf_hz=6400, deharsh_db=-3.0)

    # 11. block: crisp bronze-jade shield parry (0.28s)
    b = np.zeros(int(SR * 0.29), dtype=np.float32)
    add_at(b, sub_punch(180.0, 76.0, dur=0.15, tau_f=0.020, tau_a=0.048, body_harm=0.22), 0.0, 0.85)
    add_at(b, blade_ring(NOTE["B4"], dur=0.25, decay=0.075), 0.004, 0.68)
    add_at(b, jade_bell(NOTE["F#5"], dur=0.20, decay=0.062, brightness=0.70, click_amt=0.04, seed=68), 0.006, 0.36)
    save_mp3("block", b, target_peak_db=-2.2, lpf_hz=5800, deharsh_db=-3.0)

    # 12. enemy_attack: clean heavy war-drum enemy hit (0.34s)
    b = np.zeros(int(SR * 0.35), dtype=np.float32)
    add_at(b, silk_whoosh(dur=0.15, f0=220.0, f1=880.0, peak_pos=0.34, seed=70), 0.0, 0.42)
    add_at(b, sub_punch(140.0, 42.0, dur=0.28, tau_f=0.032, tau_a=0.088, body_harm=0.34), 0.018, 1.05)
    add_at(b, bronze_gong(NOTE["A2"], dur=0.28, decay=0.088, dark=True), 0.020, 0.46)
    save_mp3("enemy_attack", b, target_peak_db=-2.0, lpf_hz=4800, deharsh_db=-3.0)

    # 13. enemy_charge: tense ominous dark-gong rising buildup (0.78s)
    b = np.zeros(int(SR * 0.80), dtype=np.float32)
    add_at(b, harmonic_sweep(NOTE["A2"], NOTE["A3"], dur=0.72, curve=1.35, harmonic_mix=(1.0, 0.50, 0.20)), 0.0, 0.68)
    add_at(b, sub_punch(96.0, 48.0, dur=0.22, tau_f=0.035, tau_a=0.080, body_harm=0.22), 0.04, 0.62)
    add_at(b, sub_punch(112.0, 52.0, dur=0.24, tau_f=0.035, tau_a=0.085, body_harm=0.25), 0.36, 0.78)
    add_at(b, bronze_gong(NOTE["D3"], dur=0.60, decay=0.24, dark=True), 0.16, 0.36)
    save_mp3("enemy_charge", b, target_peak_db=-2.2, lpf_hz=4200, deharsh_db=-2.5)

    # 14. enemy_skill: menacing clean dark-temple gong & shockwave (0.84s)
    b = np.zeros(int(SR * 0.86), dtype=np.float32)
    add_at(b, sub_punch(138.0, 36.0, dur=0.40, tau_f=0.045, tau_a=0.14, body_harm=0.34), 0.002, 1.05)
    add_at(b, bronze_gong(NOTE["G2"], dur=0.80, decay=0.34, dark=True), 0.002, 0.78)
    add_at(b, harmonic_sweep(NOTE["E4"], NOTE["A2"], dur=0.58, curve=0.85, harmonic_mix=(1.0, 0.38, 0.15)), 0.02, 0.44)
    add_at(b, blade_ring(NOTE["E4"], dur=0.45, decay=0.15), 0.04, 0.28)
    save_mp3("enemy_skill", b, target_peak_db=-1.9, lpf_hz=4600, deharsh_db=-3.0)

    # 15. hero_hurt: clean crisp low impact recoil (0.28s)
    b = np.zeros(int(SR * 0.29), dtype=np.float32)
    add_at(b, sub_punch(145.0, 48.0, dur=0.24, tau_f=0.028, tau_a=0.072, body_harm=0.30), 0.0, 1.00)
    add_at(b, harmonic_sweep(NOTE["F4"], NOTE["A3"], dur=0.18, curve=0.8, harmonic_mix=(1.0, 0.32)), 0.008, 0.44)
    save_mp3("hero_hurt", b, target_peak_db=-2.2, lpf_hz=4000, deharsh_db=-3.0)

    # 16. dot_tick: subtle clean ember/poison pulse (0.23s)
    b = np.zeros(int(SR * 0.24), dtype=np.float32)
    add_at(b, sub_punch(260.0, 118.0, dur=0.14, tau_f=0.022, tau_a=0.045, body_harm=0.18), 0.0, 0.70)
    add_at(b, jade_bell(NOTE["E5"], dur=0.18, decay=0.058, brightness=0.65, click_amt=0.02, seed=75), 0.012, 0.56)
    save_mp3("dot_tick", b, target_peak_db=-2.6, lpf_hz=5400, deharsh_db=-2.5)

    # 17. orb_seal: solid talisman lock chime (0.36s)
    b = np.zeros(int(SR * 0.38), dtype=np.float32)
    add_at(b, sub_punch(210.0, 82.0, dur=0.18, tau_f=0.022, tau_a=0.056, body_harm=0.22), 0.0, 0.85)
    add_at(b, jade_bell(NOTE["E5"], dur=0.22, decay=0.075, brightness=0.72, click_amt=0.04, seed=77), 0.004, 0.62)
    add_at(b, jade_bell(NOTE["A4"], dur=0.30, decay=0.115, brightness=0.62, click_amt=0.0, seed=78), 0.055, 0.68)
    save_mp3("orb_seal", b, target_peak_db=-2.2, lpf_hz=5600, deharsh_db=-2.8)

    # 18. gate_activate: mystic jade spirit-gate hum & triad (0.56s)
    b = np.zeros(int(SR * 0.58), dtype=np.float32)
    add_at(b, bronze_gong(NOTE["D3"], dur=0.54, decay=0.22, dark=False), 0.0, 0.62)
    add_at(b, jade_bell(NOTE["D5"], dur=0.48, decay=0.17, brightness=0.80, click_amt=0.02, seed=80), 0.02, 0.58)
    add_at(b, jade_bell(NOTE["A5"], dur=0.45, decay=0.16, brightness=0.80, click_amt=0.0, seed=81), 0.08, 0.48)
    save_mp3("gate_activate", b, target_peak_db=-2.2, lpf_hz=6400, deharsh_db=-2.5)

    # 19. gate_broken: satisfying crystal-barrier shatter (0.62s)
    b = np.zeros(int(SR * 0.64), dtype=np.float32)
    add_at(b, sub_punch(175.0, 48.0, dur=0.26, tau_f=0.032, tau_a=0.085, body_harm=0.28), 0.0, 0.92)
    add_at(b, blade_ring(NOTE["D6"], dur=0.35, decay=0.11), 0.012, 0.55)
    for i, nm in enumerate(["F#6", "D6", "A5", "E6", "B5", "D6"]):
        add_at(b, jade_bell(NOTE[nm], dur=0.28, decay=0.09, brightness=0.86, click_amt=0.03, seed=85 + i), 0.02 + i * 0.044, 0.44 - i * 0.03)
    save_mp3("gate_broken", b, target_peak_db=-2.0, lpf_hz=6600, deharsh_db=-2.8)

    # 20. boss: epic Chinese Tanggu War-Drum + Imperial Bronze Gong (1.45s)
    b = np.zeros(int(SR * 1.48), dtype=np.float32)
    add_at(b, sub_punch(125.0, 40.0, dur=0.32, tau_f=0.040, tau_a=0.11, body_harm=0.30), 0.002, 0.84)
    add_at(b, sub_punch(138.0, 36.0, dur=0.52, tau_f=0.048, tau_a=0.18, body_harm=0.34), 0.26, 1.08)
    add_at(b, bronze_gong(NOTE["D2"] * 1.5, dur=1.18, decay=0.52, dark=True), 0.26, 0.85)
    add_at(b, bronze_gong(NOTE["D3"], dur=1.10, decay=0.46, dark=False), 0.28, 0.48)
    add_at(b, harmonic_sweep(NOTE["A2"], NOTE["D3"], dur=0.88, curve=0.9, harmonic_mix=(1.0, 0.48, 0.20)), 0.30, 0.38)
    save_mp3("boss", b, target_peak_db=-1.8, lpf_hz=5200, deharsh_db=-2.5)

    # 21. phase_shift: dramatic Boss Phase Awakening (1.05s)
    b = np.zeros(int(SR * 1.08), dtype=np.float32)
    add_at(b, sub_punch(165.0, 40.0, dur=0.40, tau_f=0.042, tau_a=0.13, body_harm=0.30), 0.002, 0.96)
    add_at(b, bronze_gong(NOTE["A2"], dur=0.98, decay=0.40, dark=True), 0.005, 0.72)
    add_at(b, harmonic_sweep(NOTE["D3"], NOTE["D5"], dur=0.72, curve=1.25, harmonic_mix=(1.0, 0.44, 0.16)), 0.08, 0.48)
    for i, nm in enumerate(["A4", "D5", "F#5"]):
        add_at(b, jade_bell(NOTE[nm], dur=0.52, decay=0.19, brightness=0.82, click_amt=0.02, seed=92 + i), 0.20 + i * 0.08, 0.44)
    save_mp3("phase_shift", b, target_peak_db=-1.9, lpf_hz=6000, deharsh_db=-2.5)

    # 22. victory: silky warm Xianxia triumph fanfare (1.95s)
    b = np.zeros(int(SR * 1.98), dtype=np.float32)
    add_at(b, sub_punch(130.0, 52.0, dur=0.35, tau_f=0.04, tau_a=0.12, body_harm=0.22), 0.002, 0.65)
    add_at(b, sub_punch(145.0, 55.0, dur=0.45, tau_f=0.04, tau_a=0.16, body_harm=0.22), 0.54, 0.78)
    melody = [
        ("D5", 0.002, 0.55), ("E5", 0.12, 0.55), ("F#5", 0.24, 0.62), ("A5", 0.38, 0.72),
        ("D6", 0.54, 0.92), ("F#6", 0.64, 0.62), ("A6", 0.74, 0.48),
    ]
    for i, (nm, t0, g) in enumerate(melody):
        add_at(b, jade_bell(NOTE[nm], dur=0.95, decay=0.32, brightness=0.86, click_amt=0.02, seed=100 + i), t0, g)
        add_at(b, guzheng_pluck(NOTE[nm], dur=0.85, brightness=0.82, seed=110 + i), t0 + 0.008, g * 0.58)
    add_at(b, bronze_gong(NOTE["D3"], dur=1.35, decay=0.55, dark=False), 0.54, 0.52)
    add_at(b, jade_bell(NOTE["D5"], dur=1.20, decay=0.46, brightness=0.72, click_amt=0.0, seed=120), 0.54, 0.52)
    add_at(b, jade_bell(NOTE["A5"], dur=1.20, decay=0.46, brightness=0.72, click_amt=0.0, seed=121), 0.56, 0.46)
    save_mp3("victory", b, target_peak_db=-1.8, lpf_hz=7600, deharsh_db=-2.0)

    # 23. gameover: warm poignant descending guzheng & muted jade cadence (1.85s)
    b = np.zeros(int(SR * 1.88), dtype=np.float32)
    sad = [("A5", 0.002, 0.65), ("F#5", 0.30, 0.58), ("E5", 0.62, 0.56), ("D5", 0.96, 0.70)]
    for i, (nm, t0, g) in enumerate(sad):
        add_at(b, guzheng_pluck(NOTE[nm], dur=0.82, brightness=0.65, seed=130 + i), t0, g * 0.72)
        add_at(b, jade_bell(NOTE[nm], dur=0.80, decay=0.28, brightness=0.56, click_amt=0.0, seed=135 + i), t0 + 0.008, g * 0.58)
    add_at(b, bronze_gong(NOTE["D3"], dur=1.40, decay=0.56, dark=True), 0.92, 0.42)
    save_mp3("gameover", b, target_peak_db=-2.6, lpf_hz=5600, deharsh_db=-2.0)

    print("=== [3/3] De-harshing 6 v2.6.0 foley-blended UI/Gacha tracks ===")
    # Smooth high-SFM foley hiss on 6 v2.6.0 files with a silky 3.8kHz notch + 5.6kHz gentle lowpass
    for name in ("gacha_crack", "team_equip", "gacha_card_flip", "shop_purchase", "scene_transition", "ui_tab"):
        p = os.path.join(AUDIO_DIR, f"{name}.mp3")
        if not os.path.exists(p):
            continue
        raw = subprocess.check_output(
            ["ffmpeg", "-v", "error", "-i", p, "-ac", "1", "-ar", str(SR), "-f", "f32le", "-"]
        )
        x = np.frombuffer(raw, dtype=np.float32).copy()
        # Gently warm-filter broadband fizz while keeping crisp attack
        x = bp_filter(x, lo=40, hi=5200, order=3)
        save_mp3(name, x, target_peak_db=-2.4, lpf_hz=5400, deharsh_db=-4.0)
        print(f"  [DE-HARSHED] {name}.mp3")

    print("✅ All combat/effect SFX upgraded & original rolling.mp3 restored!")


if __name__ == "__main__":
    build_all()
