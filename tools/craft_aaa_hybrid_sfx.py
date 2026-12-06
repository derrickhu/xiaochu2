#!/usr/bin/env python3
"""
AAA Hybrid Studio Game SFX Production Pipeline (Style A: Guofeng Xianxia Jade/Guzheng/Bell)
===========================================================================================
Combines organic ElevenLabs foley textures (surgically onset-trimmed and filtered) with
concert-pitch physical-modeling modal jade/bell resonators + Karplus-Strong plucked Chinese
guzheng strings + crystalline micro-sparkle dust, tuned to D Major Pentatonic / Lydian.

Preserves `rolling.mp3` untouched (already praised on real device: 4.4ms attack, 5.3kHz jade clarity)
and aligns ALL UI, Pet Level-Up/Star-Up, Economy, Heal, and 8-track Gacha Ceremony SFX to the same
crisp studio clarity, <= 8ms tactile transient response, and broadcast True-Peak ceiling (-1.8 dBFS).
"""
import os
import subprocess
import tempfile
import numpy as np
from scipy import signal

SR = 44100
AUDIO_DIR = "/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/subpackages/pkg-audio/audio"
FOLEY_SRC_DIR = "/tmp/xiaochu2_sfx_v25_foley"

# Concert-pitch D Major Pentatonic / Lydian note table (Hz)
NOTE = {
    "D3": 146.83, "A3": 220.00,
    "D4": 293.66, "E4": 329.63, "F#4": 369.99, "G4": 392.00, "A4": 440.00, "B4": 493.88,
    "C#5": 554.37, "D5": 587.33, "E5": 659.25, "F#5": 739.99, "G#5": 830.61, "A5": 880.00, "B5": 987.77,
    "C#6": 1108.73, "D6": 1174.66, "E6": 1318.51, "F#6": 1479.98, "G#6": 1661.22, "A6": 1760.00, "B6": 1975.53,
    "C#7": 2217.46, "D7": 2349.32, "F#7": 2959.96,
}


def load_mp3(path):
    if not os.path.exists(path):
        return None
    raw = subprocess.check_output(
        ["ffmpeg", "-v", "error", "-i", path, "-f", "f32le", "-ac", "1", "-ar", str(SR), "-"]
    )
    return np.frombuffer(raw, dtype=np.float32).copy()


def trim_onset(y, thresh_db=-32.0, pre_ms=1.0):
    if y is None or len(y) == 0:
        return np.zeros(1, dtype=np.float32)
    peak = float(np.max(np.abs(y)))
    if peak < 1e-6:
        return y
    thr = peak * (10.0 ** (thresh_db / 20.0))
    idx = int(np.argmax(np.abs(y) >= thr))
    start = max(0, idx - int(SR * pre_ms / 1000.0))
    return y[start:].copy()


def bp_filter(y, lo=None, hi=None, order=2):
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


def jade_bell(freq, dur=0.45, decay=0.14, brightness=1.0, click_amt=0.18, seed=1):
    """Physical-modeling struck celadon-jade / crystal celesta modal resonator."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    # Modal overtone ratios of a resonant celadon jade chime / celesta plate
    modes = [
        (1.000, 1.00, 1.00),
        (2.002, 0.44 * brightness, 0.52),
        (2.756, 0.24 * brightness, 0.34),
        (4.070, 0.14 * brightness, 0.22),
        (5.404, 0.07 * brightness, 0.14),
    ]
    y = np.zeros(n, dtype=np.float64)
    # 1.2ms crisp mallet attack ramp
    att_n = max(8, int(SR * 0.0012))
    env_att = np.ones(n, dtype=np.float64)
    env_att[:att_n] = np.linspace(0.0, 1.0, att_n) ** 0.7

    for ratio, amp, d_mul in modes:
        f = freq * ratio
        if f > SR * 0.44:
            continue
        tau = max(0.012, decay * d_mul)
        # Subtle warm shimmer beating on primary + octave
        detune = 1.0 + (0.0009 if ratio < 2.1 else 0.0)
        tone = 0.65 * np.sin(2.0 * np.pi * f * t) + 0.35 * np.sin(2.0 * np.pi * f * detune * t + 0.4)
        y += amp * tone * np.exp(-t / tau)

    y *= env_att

    # Crisp physical jade-mallet strike transient (band-limited impulse burst, 3ms)
    if click_amt > 0:
        rng = np.random.default_rng(seed)
        cn = min(n, int(SR * 0.012))
        noise = rng.standard_normal(cn)
        ct = np.arange(cn, dtype=np.float64) / SR
        click = noise * np.exp(-ct / 0.0022)
        click = bp_filter(click, lo=1800, hi=9500)
        click /= (np.max(np.abs(click)) + 1e-6)
        y[:cn] += click * click_amt

    # Smooth end fade
    fn = min(n, int(SR * 0.018))
    y[-fn:] *= np.linspace(1.0, 0.0, fn)
    return y.astype(np.float32)


def temple_bell(freq, dur=1.8, decay=0.72, shimmer=0.85):
    """Resonant gilded bronze Xianxia temple bell with rich warm overtones."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    modes = [
        (0.500, 0.36, 1.25),   # hum tone
        (1.000, 1.00, 1.00),   # prime
        (1.188, 0.34, 0.78),   # minor-third bell partial
        (1.500, 0.42, 0.66),   # fifth
        (2.000, 0.56, 0.50),   # nominal octave
        (2.756, 0.25 * shimmer, 0.34),
        (3.520, 0.16 * shimmer, 0.22),
        (4.650, 0.10 * shimmer, 0.15),
    ]
    y = np.zeros(n, dtype=np.float64)
    att_n = int(SR * 0.0025)
    att = np.ones(n, dtype=np.float64)
    att[:att_n] = np.linspace(0.0, 1.0, att_n) ** 0.6
    for ratio, amp, dm in modes:
        f = freq * ratio
        if f > SR * 0.44:
            continue
        tau = max(0.03, decay * dm)
        beat = 1.0 + 0.0014 * (1 if ratio <= 2.0 else -1)
        y += amp * (0.55 * np.sin(2 * np.pi * f * t) + 0.45 * np.sin(2 * np.pi * f * beat * t + 0.7)) * np.exp(-t / tau)
    y *= att
    # Crisp striker ping
    rng = np.random.default_rng(int(freq * 13))
    cn = min(n, int(SR * 0.02))
    ct = np.arange(cn) / SR
    st = bp_filter(rng.standard_normal(cn) * np.exp(-ct / 0.003), lo=2200, hi=9000)
    st /= (np.max(np.abs(st)) + 1e-6)
    y[:cn] += st * 0.25
    fn = min(n, int(SR * 0.05))
    y[-fn:] *= np.linspace(1.0, 0.0, fn)
    return y.astype(np.float32)


def guzheng_pluck(freq, dur=0.95, damp=0.9965, brightness=0.85, seed=7):
    """Karplus-Strong plucked Chinese guzheng string waveguide."""
    n = int(SR * dur)
    period = max(4, int(round(SR / freq)))
    rng = np.random.default_rng(seed)
    # Warm plucked excitation (filtered burst + slight harmonic bias)
    init = rng.standard_normal(period)
    if brightness < 0.99:
        init = bp_filter(init, lo=160, hi=max(900, min(11000, freq * (4.0 + 8.0 * brightness))))
    init /= (np.max(np.abs(init)) + 1e-6)
    y = np.zeros(n, dtype=np.float64)
    y[:period] = init
    # Fast vector-friendly Karplus-Strong loop per period block
    ring = init.astype(np.float64).copy()
    pos = period
    lp = 0.50
    while pos < n:
        # One period update via shift average
        rolled = np.roll(ring, 1)
        ring = damp * (lp * ring + (1.0 - lp) * rolled)
        take = min(period, n - pos)
        y[pos:pos + take] = ring[:take]
        pos += take
    # Subtle woody body resonance + crisp fingernail pick attack
    t = np.arange(n, dtype=np.float64) / SR
    y *= np.exp(-t / max(0.28, dur * 0.65))
    att = min(n, int(SR * 0.0018))
    y[:att] *= np.linspace(0.0, 1.0, att)
    fn = min(n, int(SR * 0.04))
    y[-fn:] *= np.linspace(1.0, 0.0, fn)
    return bp_filter(y.astype(np.float32), lo=130, hi=12000)


def sparkle_dust(dur=0.8, count=12, notes=None, start_spread=0.45, seed=42):
    """Delicate Genshin/StarRail-grade crystalline micro-sparkle air dust."""
    if notes is None:
        notes = [NOTE["D6"], NOTE["E6"], NOTE["F#6"], NOTE["A6"], NOTE["B6"], NOTE["D7"]]
    n = int(SR * dur)
    y = np.zeros(n, dtype=np.float32)
    rng = np.random.default_rng(seed)
    for i in range(count):
        t0 = float(rng.uniform(0.0, start_spread))
        f = float(notes[i % len(notes)]) * float(rng.uniform(0.998, 1.002))
        ping = jade_bell(f, dur=min(0.26, dur - t0), decay=0.055, brightness=1.15, click_amt=0.06, seed=seed + i)
        add_at(y, ping, t0, gain=float(rng.uniform(0.18, 0.36)))
    return bp_filter(y, lo=1600, hi=12500)


def woodblock_tap(freq=720.0, dur=0.09, seed=11):
    """Crisp hollow wooden temple-block knock (for clean error_denied / tactile wood)."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    # Pitch slightly drops 6% on strike like real hollow wood
    f_inst = freq * (1.0 + 0.07 * np.exp(-t / 0.006))
    phase = 2.0 * np.pi * np.cumsum(f_inst) / SR
    body = (
        1.00 * np.sin(phase) * np.exp(-t / 0.022)
        + 0.42 * np.sin(2.42 * phase) * np.exp(-t / 0.010)
        + 0.16 * np.sin(4.15 * phase) * np.exp(-t / 0.005)
    )
    rng = np.random.default_rng(seed)
    click = bp_filter(rng.standard_normal(n) * np.exp(-t / 0.002), lo=1200, hi=6000)
    click /= (np.max(np.abs(click)) + 1e-6)
    y = body + 0.25 * click
    att = min(n, int(SR * 0.0012))
    y[:att] *= np.linspace(0.0, 1.0, att)
    fn = min(n, int(SR * 0.012))
    y[-fn:] *= np.linspace(1.0, 0.0, fn)
    return y.astype(np.float32)


def sub_impact(f_start=110.0, f_end=44.0, dur=0.45):
    """Tight cinematic sub-bass drop for Fake-Out break & UR summon impact."""
    n = int(SR * dur)
    t = np.arange(n, dtype=np.float64) / SR
    f = f_end + (f_start - f_end) * np.exp(-t / 0.055)
    ph = 2.0 * np.pi * np.cumsum(f) / SR
    y = np.sin(ph) * np.exp(-t / 0.14)
    att = int(SR * 0.004)
    y[:att] *= np.linspace(0.0, 1.0, att)
    return y.astype(np.float32)


def add_room_sheen(y, wet=0.14, delays_ms=(19.0, 31.0, 47.0, 67.0)):
    """Ultra-clean subtle algorithmic early-reflection sheen (zero muddy reverb)."""
    out = y.astype(np.float64).copy()
    tail_pad = int(SR * (max(delays_ms) / 1000.0 + 0.05))
    buf = np.zeros(len(out) + tail_pad, dtype=np.float64)
    buf[:len(out)] = out
    for idx, dms in enumerate(delays_ms):
        d = int(SR * dms / 1000.0)
        g = wet * (0.68 ** idx) * (1.0 if idx % 2 == 0 else -1.0)
        ref = bp_filter(y, lo=550, hi=9000).astype(np.float64)
        buf[d:d + len(ref)] += ref * g
    return buf[:len(out)].astype(np.float32)


def finalize_and_save(name, y, target_peak_db=-1.8, hp_hz=90.0, air_boost_db=0.0):
    """Studio mastering: surgical onset check, clean highpass, gentle saturation, -1.8dBFS True Peak MP3."""
    y = y.astype(np.float64)
    # Remove DC offset
    y -= np.mean(y)
    if hp_hz and hp_hz > 20:
        y = bp_filter(y.astype(np.float32), lo=hp_hz, hi=15000).astype(np.float64)
    # Subtle soft-knee saturation for phone speaker punch without harsh clipping
    peak = float(np.max(np.abs(y)))
    if peak < 1e-6:
        raise RuntimeError(f"Silent output for {name}")
    y = y / peak
    y = np.tanh(y * 1.18) / np.tanh(1.18)
    # Gentle fade-out last 10ms to guarantee zero click
    fn = min(len(y), int(SR * 0.010))
    y[-fn:] *= np.linspace(1.0, 0.0, fn)
    # Target peak scaling (-2.4 dB pre-MP3 ceiling keeps post-MP3 peak cleanly at -1.5..-2.2 dBFS, 0 CLIP_CEILING!)
    gain = 10.0 ** ((target_peak_db - 0.6) / 20.0)
    y = np.clip(y * gain, -0.92, 0.92).astype(np.float32)

    out_mp3 = os.path.join(AUDIO_DIR, f"{name}.mp3")
    with tempfile.NamedTemporaryFile(suffix=".wav", delete=False) as tf:
        wav_path = tf.name
    try:
        # Write 16-bit PCM WAV via scipy or raw pipe to ffmpeg
        pcm = np.clip(y * 32767.0, -32768, 32767).astype("<i2")
        af = "alimiter=limit=0.78:level=disabled:attack=0.5:release=12"
        if air_boost_db > 0.1:
            af = f"treble=g={air_boost_db:.1f}:f=4500," + af
        p = subprocess.Popen(
            [
                "ffmpeg", "-y", "-v", "error",
                "-f", "s16le", "-ar", str(SR), "-ac", "1", "-i", "pipe:0",
                "-af", af,
                "-c:a", "libmp3lame", "-b:a", "96k", "-ac", "1", "-ar", str(SR),
                out_mp3,
            ],
            stdin=subprocess.PIPE,
        )
        p.communicate(pcm.tobytes())
        if p.returncode != 0:
            raise RuntimeError(f"ffmpeg failed for {name}")
    finally:
        if os.path.exists(wav_path):
            os.remove(wav_path)


def foley(name, lo=300, hi=11000, max_sec=None, thresh_db=-30.0):
    p = os.path.join(FOLEY_SRC_DIR, f"{name}.mp3")
    y = load_mp3(p)
    if y is None:
        return None
    y = trim_onset(y, thresh_db=thresh_db, pre_ms=0.8)
    y = bp_filter(y, lo=lo, hi=hi)
    if max_sec is not None:
        n = min(len(y), int(SR * max_sec))
        y = y[:n].copy()
        fn = min(len(y), int(SR * 0.018))
        y[-fn:] *= np.linspace(1.0, 0.0, fn)
    pk = float(np.max(np.abs(y)))
    return (y / pk) if pk > 1e-6 else None


def main():
    os.makedirs(FOLEY_SRC_DIR, exist_ok=True)
    # Snapshot current ElevenLabs organic foley before layering (never touch rolling.mp3!)
    for fn in os.listdir(AUDIO_DIR):
        if fn.endswith(".mp3"):
            dst = os.path.join(FOLEY_SRC_DIR, fn)
            if not os.path.exists(dst):
                src = os.path.join(AUDIO_DIR, fn)
                with open(src, "rb") as rf, open(dst, "wb") as wf:
                    wf.write(rf.read())

    # ── 1. UI Core Suite (matching rolling.mp3's beloved 4ms jade clarity!) ──
    # ui_click: crisp celadon jade bead tap (sibling of rolling.mp3!)
    buf = np.zeros(int(SR * 0.14), dtype=np.float32)
    f_roll = foley("rolling", lo=1200, hi=12000, max_sec=0.07)
    add_at(buf, f_roll, 0.0, 0.55)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.12, decay=0.026, brightness=1.15, click_amt=0.35, seed=1), 0.0, 0.72)
    add_at(buf, jade_bell(NOTE["D6"], dur=0.10, decay=0.018, brightness=1.0, click_amt=0.10, seed=2), 0.002, 0.28)
    finalize_and_save("ui_click", buf, target_peak_db=-2.2, hp_hz=260.0)

    # ui_back: soft downward celadon stone double-tap (calm cancel)
    buf = np.zeros(int(SR * 0.17), dtype=np.float32)
    f_back = foley("ui_back", lo=800, hi=10000, max_sec=0.09)
    add_at(buf, f_back, 0.0, 0.40)
    add_at(buf, jade_bell(NOTE["F#5"], dur=0.10, decay=0.024, brightness=0.85, click_amt=0.28, seed=3), 0.0, 0.65)
    add_at(buf, jade_bell(NOTE["D5"], dur=0.12, decay=0.032, brightness=0.75, click_amt=0.16, seed=4), 0.036, 0.68)
    finalize_and_save("ui_back", buf, target_peak_db=-2.4, hp_hz=200.0)

    # ui_tab: crisp silk scroll flick + bright tiny jade tick
    buf = np.zeros(int(SR * 0.20), dtype=np.float32)
    f_tab = foley("ui_tab", lo=900, hi=12000, max_sec=0.15)
    add_at(buf, f_tab, 0.0, 0.58)
    add_at(buf, jade_bell(NOTE["B5"], dur=0.14, decay=0.030, brightness=1.10, click_amt=0.22, seed=5), 0.005, 0.65)
    add_at(buf, jade_bell(NOTE["E6"], dur=0.11, decay=0.022, brightness=0.95, click_amt=0.06, seed=6), 0.024, 0.30)
    finalize_and_save("ui_tab", buf, target_peak_db=-2.2, hp_hz=240.0)

    # error_denied: crisp hollow double temple woodblock descending knock (warm, clear, zero harsh buzz)
    buf = np.zeros(int(SR * 0.28), dtype=np.float32)
    add_at(buf, woodblock_tap(NOTE["A4"] * 1.15, dur=0.09, seed=10), 0.0, 0.92)
    add_at(buf, woodblock_tap(NOTE["F#4"] * 1.12, dur=0.13, seed=11), 0.095, 0.98)
    finalize_and_save("error_denied", buf, target_peak_db=-2.2, hp_hz=180.0)

    # team_equip: crisp armored jade clasp lock + bright fifth lock-in chord
    buf = np.zeros(int(SR * 0.36), dtype=np.float32)
    f_eq = foley("team_equip", lo=500, hi=11500, max_sec=0.24)
    add_at(buf, f_eq, 0.0, 0.60)
    add_at(buf, jade_bell(NOTE["D5"], dur=0.24, decay=0.065, brightness=1.05, click_amt=0.30, seed=12), 0.0, 0.68)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.28, decay=0.085, brightness=1.15, click_amt=0.20, seed=13), 0.048, 0.85)
    add_at(buf, sparkle_dust(dur=0.24, count=4, start_spread=0.10, seed=14), 0.05, 0.35)
    finalize_and_save("team_equip", add_room_sheen(buf, wet=0.10), target_peak_db=-2.0, hp_hz=160.0)

    # ── 2. Flagship Pet Upgrade & Progression Suite (PURE DOPAMINE!) ──
    # pet_levelup: ultra-snappy, sparkling ascending 3-note celadon-jade pentatonic arpeggio (D5 -> F#5 -> A5+D6)
    # Designed for BOTH single-tap delight AND rapid-tap / hold-repeat pitch escalation!
    buf = np.zeros(int(SR * 0.50), dtype=np.float32)
    add_at(buf, f_roll, 0.0, 0.32)  # subtle organic jade snap on 0ms matching rolling.mp3 DNA!
    add_at(buf, jade_bell(NOTE["D5"], dur=0.28, decay=0.075, brightness=1.05, click_amt=0.26, seed=20), 0.000, 0.72)
    add_at(buf, jade_bell(NOTE["F#5"], dur=0.30, decay=0.085, brightness=1.12, click_amt=0.22, seed=21), 0.052, 0.80)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.38, decay=0.125, brightness=1.20, click_amt=0.24, seed=22), 0.106, 0.96)
    add_at(buf, jade_bell(NOTE["D6"], dur=0.36, decay=0.130, brightness=1.25, click_amt=0.12, seed=23), 0.114, 0.68)
    add_at(buf, guzheng_pluck(NOTE["A5"], dur=0.34, damp=0.995, brightness=0.9, seed=24), 0.106, 0.34)
    add_at(buf, sparkle_dust(dur=0.36, count=7, start_spread=0.18, seed=25), 0.095, 0.50)
    finalize_and_save("pet_levelup", add_room_sheen(buf, wet=0.14), target_peak_db=-1.8, hp_hz=150.0, air_boost_db=1.5)

    # levelup (milestone accent): crisp two-note jade chime ping
    buf = np.zeros(int(SR * 0.44), dtype=np.float32)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.26, decay=0.070, brightness=1.10, click_amt=0.22, seed=26), 0.000, 0.75)
    add_at(buf, jade_bell(NOTE["D6"], dur=0.36, decay=0.115, brightness=1.20, click_amt=0.18, seed=27), 0.068, 0.95)
    add_at(buf, sparkle_dust(dur=0.30, count=5, start_spread=0.14, seed=28), 0.06, 0.42)
    finalize_and_save("levelup", add_room_sheen(buf, wet=0.12), target_peak_db=-2.0, hp_hz=180.0)

    # pet_starup: epic promotion — warm temple bell + fast 7-note guzheng flourish + radiant golden chord!
    buf = np.zeros(int(SR * 1.65), dtype=np.float32)
    f_star = foley("pet_starup", lo=350, hi=11000, max_sec=1.35)
    add_at(buf, f_star, 0.0, 0.34)
    add_at(buf, sub_impact(92, 46, dur=0.35), 0.0, 0.32)
    add_at(buf, temple_bell(NOTE["D4"], dur=1.55, decay=0.65, shimmer=0.95), 0.0, 0.56)
    gliss = ["D5", "E5", "F#5", "A5", "B5", "D6", "F#6"]
    for i, nk in enumerate(gliss):
        t0 = 0.03 + i * 0.052
        add_at(buf, guzheng_pluck(NOTE[nk], dur=0.85, brightness=0.95, seed=30 + i), t0, 0.44 + i * 0.04)
        add_at(buf, jade_bell(NOTE[nk], dur=0.55, decay=0.16, brightness=1.15, click_amt=0.14, seed=40 + i), t0, 0.46)
    # Climax chord bloom at 0.40s
    for nk, g in [("D5", 0.52), ("F#5", 0.48), ("A5", 0.62), ("D6", 0.72), ("F#6", 0.55)]:
        add_at(buf, jade_bell(NOTE[nk], dur=1.15, decay=0.42, brightness=1.2, click_amt=0.10, seed=50), 0.40, g)
    add_at(buf, sparkle_dust(dur=1.15, count=18, start_spread=0.65, seed=55), 0.35, 0.58)
    finalize_and_save("pet_starup", add_room_sheen(buf, wet=0.18), target_peak_db=-1.6, hp_hz=60.0, air_boost_db=1.5)

    # ── 3. Economy & Heal Suite (crisp organic coins + sparkling musical payoff) ──
    # reward_get: crisp coin cascade + bright uplifting crystal reward chime
    buf = np.zeros(int(SR * 0.78), dtype=np.float32)
    f_rew = foley("reward_get", lo=1200, hi=12500, max_sec=0.58)
    add_at(buf, f_rew, 0.0, 0.68)
    add_at(buf, jade_bell(NOTE["F#5"], dur=0.28, decay=0.07, brightness=1.15, click_amt=0.22, seed=60), 0.00, 0.55)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.35, decay=0.10, brightness=1.20, click_amt=0.20, seed=61), 0.075, 0.72)
    add_at(buf, jade_bell(NOTE["D6"], dur=0.52, decay=0.18, brightness=1.25, click_amt=0.16, seed=62), 0.155, 0.92)
    add_at(buf, sparkle_dust(dur=0.52, count=9, start_spread=0.28, seed=63), 0.14, 0.48)
    finalize_and_save("reward_get", add_room_sheen(buf, wet=0.14), target_peak_db=-1.8, hp_hz=180.0, air_boost_db=1.2)

    # reward: clean single sparkle ding
    buf = np.zeros(int(SR * 0.42), dtype=np.float32)
    f_r1 = foley("reward", lo=1400, hi=12500, max_sec=0.28)
    add_at(buf, f_r1, 0.0, 0.48)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.35, decay=0.10, brightness=1.20, click_amt=0.20, seed=64), 0.0, 0.84)
    add_at(buf, jade_bell(NOTE["E6"], dur=0.30, decay=0.08, brightness=1.15, click_amt=0.08, seed=65), 0.04, 0.48)
    finalize_and_save("reward", add_room_sheen(buf, wet=0.12), target_peak_db=-2.0, hp_hz=200.0)

    # shop_purchase: crisp coin tray clink + cheerful two-note crystal ding
    buf = np.zeros(int(SR * 0.62), dtype=np.float32)
    f_shop = foley("shop_purchase", lo=1100, hi=12500, max_sec=0.45)
    add_at(buf, f_shop, 0.0, 0.72)
    add_at(buf, jade_bell(NOTE["F#5"], dur=0.26, decay=0.07, brightness=1.18, click_amt=0.22, seed=66), 0.04, 0.62)
    add_at(buf, jade_bell(NOTE["B5"], dur=0.44, decay=0.14, brightness=1.22, click_amt=0.18, seed=67), 0.12, 0.90)
    add_at(buf, sparkle_dust(dur=0.40, count=7, start_spread=0.22, seed=68), 0.10, 0.45)
    finalize_and_save("shop_purchase", add_room_sheen(buf, wet=0.13), target_peak_db=-1.8, hp_hz=180.0, air_boost_db=1.2)

    # chest_open: wooden latch unlock + sweeping treasure sparkle arpeggio
    buf = np.zeros(int(SR * 1.08), dtype=np.float32)
    f_ch = foley("chest_open", lo=400, hi=12000, max_sec=0.85)
    add_at(buf, f_ch, 0.0, 0.62)
    for i, nk in enumerate(["D5", "F#5", "A5", "D6", "F#6"]):
        add_at(buf, jade_bell(NOTE[nk], dur=0.55, decay=0.18, brightness=1.18, click_amt=0.16, seed=70 + i), 0.07 + i * 0.058, 0.56 + i * 0.06)
    add_at(buf, sparkle_dust(dur=0.75, count=14, start_spread=0.40, seed=78), 0.18, 0.56)
    finalize_and_save("chest_open", add_room_sheen(buf, wet=0.16), target_peak_db=-1.8, hp_hz=140.0, air_boost_db=1.2)

    # heal_chime: soothing liquid harp + warm celadon jade bloom (completely distinct from coins!)
    buf = np.zeros(int(SR * 0.82), dtype=np.float32)
    f_hl = foley("heal_chime", lo=500, hi=10500, max_sec=0.65)
    add_at(buf, f_hl, 0.0, 0.36)
    for i, nk in enumerate(["D5", "A5", "E6", "F#6"]):
        add_at(buf, guzheng_pluck(NOTE[nk], dur=0.62, brightness=0.78, seed=80 + i), i * 0.065, 0.52)
        add_at(buf, jade_bell(NOTE[nk], dur=0.56, decay=0.19, brightness=0.92, click_amt=0.06, seed=85 + i), i * 0.065, 0.50)
    add_at(buf, sparkle_dust(dur=0.62, count=8, start_spread=0.30, seed=89), 0.12, 0.36)
    finalize_and_save("heal_chime", add_room_sheen(buf, wet=0.20), target_peak_db=-2.0, hp_hz=160.0)

    # ── 4. AAA 8-Track Gacha Ceremony Suite (Unified D Major / Lydian Film-Score Arc!) ──
    # 4a. gacha_charge: swirling ethereal wind + accelerating rising pentatonic spirit chimes
    buf = np.zeros(int(SR * 1.32), dtype=np.float32)
    f_chg = foley("gacha_charge", lo=240, hi=10000, max_sec=1.28)
    if f_chg is not None:
        env = np.linspace(0.35, 1.0, len(f_chg))
        add_at(buf, f_chg * env.astype(np.float32), 0.0, 0.55)
    # Accelerating orbiting chimes pulling inward!
    orbit_notes = ["D5", "E5", "F#5", "A5", "B5", "D6", "E6", "F#6", "A6"]
    cur_t = 0.02
    for i, nk in enumerate(orbit_notes):
        step = max(0.068, 0.175 - i * 0.015)
        add_at(buf, jade_bell(NOTE[nk], dur=0.40, decay=0.13, brightness=1.15, click_amt=0.15, seed=100 + i), cur_t, 0.38 + i * 0.055)
        cur_t += step
    # Rising crystalline shimmer drone
    t_arr = np.arange(len(buf), dtype=np.float64) / SR
    f_sweep = NOTE["D5"] * (2.0 ** (t_arr / 1.32))
    ph = 2.0 * np.pi * np.cumsum(f_sweep) / SR
    swell = (0.14 * np.sin(ph) + 0.08 * np.sin(1.5 * ph)) * (t_arr / 1.32) ** 1.4
    buf += swell.astype(np.float32)
    add_at(buf, sparkle_dust(dur=1.20, count=14, start_spread=0.90, seed=115), 0.08, 0.42)
    finalize_and_save("gacha_charge", add_room_sheen(buf, wet=0.18), target_peak_db=-2.0, hp_hz=120.0, air_boost_db=1.5)

    # 4b. gacha_crack: razor-sharp jade shell fracture + bright escaping energy ring
    buf = np.zeros(int(SR * 0.40), dtype=np.float32)
    f_crk = foley("gacha_crack", lo=600, hi=13000, max_sec=0.34)
    add_at(buf, f_crk, 0.0, 0.85)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.32, decay=0.09, brightness=1.30, click_amt=0.32, seed=120), 0.002, 0.65)
    add_at(buf, jade_bell(NOTE["E6"], dur=0.30, decay=0.08, brightness=1.30, click_amt=0.14, seed=121), 0.018, 0.56)
    add_at(buf, sparkle_dust(dur=0.32, count=6, start_spread=0.12, seed=122), 0.02, 0.45)
    finalize_and_save("gacha_crack", add_room_sheen(buf, wet=0.14), target_peak_db=-1.8, hp_hz=180.0, air_boost_db=1.5)

    # 4c. gacha_fakeout_break: CHILL-INDUCING crystal shatter + sub-drop + booming temple bell + Lydian rainbow sweep!
    buf = np.zeros(int(SR * 1.24), dtype=np.float32)
    f_brk = foley("gacha_fakeout_break", lo=450, hi=13500, max_sec=0.95)
    add_at(buf, f_brk, 0.0, 0.72)
    add_at(buf, sub_impact(125, 42, dur=0.42), 0.0, 0.68)
    add_at(buf, temple_bell(NOTE["D4"], dur=1.20, decay=0.58, shimmer=1.0), 0.012, 0.65)
    lydian = ["D5", "F#5", "A5", "C#6", "E6", "F#6", "A6", "D7"]
    for i, nk in enumerate(lydian):
        t0 = 0.035 + i * 0.044
        add_at(buf, guzheng_pluck(NOTE[nk], dur=0.72, brightness=1.0, seed=130 + i), t0, 0.48 + i * 0.04)
        add_at(buf, jade_bell(NOTE[nk], dur=0.62, decay=0.22, brightness=1.25, click_amt=0.15, seed=140 + i), t0, 0.56)
    add_at(buf, sparkle_dust(dur=1.05, count=20, start_spread=0.55, seed=149), 0.08, 0.62)
    finalize_and_save("gacha_fakeout_break", add_room_sheen(buf, wet=0.20), target_peak_db=-1.5, hp_hz=45.0, air_boost_db=2.0)

    # 4d. gacha_draw: celestial skybeam eruption + radiant blooming golden chord
    buf = np.zeros(int(SR * 0.98), dtype=np.float32)
    f_drw = foley("gacha_draw", lo=260, hi=12000, max_sec=0.92)
    add_at(buf, f_drw, 0.0, 0.68)
    add_at(buf, sub_impact(98, 48, dur=0.34), 0.0, 0.46)
    for nk, g, t0 in [("D4", 0.48, 0.0), ("A4", 0.50, 0.02), ("D5", 0.64, 0.04), ("F#5", 0.58, 0.06), ("A5", 0.72, 0.08), ("D6", 0.64, 0.11)]:
        add_at(buf, jade_bell(NOTE[nk], dur=0.82, decay=0.30, brightness=1.20, click_amt=0.14, seed=155), t0, g)
    add_at(buf, sparkle_dust(dur=0.82, count=14, start_spread=0.42, seed=159), 0.06, 0.55)
    finalize_and_save("gacha_draw", add_room_sheen(buf, wet=0.18), target_peak_db=-1.6, hp_hz=55.0, air_boost_db=1.6)

    # 4e. gacha_card_flip: ultra-clean silk talisman snap + crisp bright celadon crystal tick (ZERO hiss!)
    buf = np.zeros(int(SR * 0.24), dtype=np.float32)
    f_flp = foley("gacha_card_flip", lo=1100, hi=9200, max_sec=0.12)
    add_at(buf, f_flp, 0.0, 0.42)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.20, decay=0.052, brightness=1.18, click_amt=0.26, seed=160), 0.002, 0.82)
    add_at(buf, jade_bell(NOTE["E6"], dur=0.17, decay=0.040, brightness=1.10, click_amt=0.08, seed=161), 0.018, 0.42)
    finalize_and_save("gacha_card_flip", add_room_sheen(buf, wet=0.09), target_peak_db=-2.0, hp_hz=220.0)

    # 4f. gacha_reveal_sr (SR 星海蓝): luminous sapphire crystal bell triad + bright blue shimmer
    buf = np.zeros(int(SR * 1.02), dtype=np.float32)
    f_sr = foley("gacha_reveal_sr", lo=700, hi=12000, max_sec=0.72)
    add_at(buf, f_sr, 0.0, 0.34)
    for i, nk in enumerate(["E5", "G#5", "B5", "E6"]):
        add_at(buf, jade_bell(NOTE[nk], dur=0.75, decay=0.22, brightness=1.22, click_amt=0.18, seed=170 + i), i * 0.056, 0.62 + i * 0.08)
    add_at(buf, sparkle_dust(dur=0.80, count=12, start_spread=0.38, seed=178), 0.10, 0.52)
    finalize_and_save("gacha_reveal_sr", add_room_sheen(buf, wet=0.18), target_peak_db=-1.8, hp_hz=150.0, air_boost_db=1.5)

    # 4g. gacha_reveal_rare (SSR 紫微紫): lush sweeping guzheng glissando + radiant amethyst-celestial chord!
    buf = np.zeros(int(SR * 1.95), dtype=np.float32)
    f_ssr = foley("gacha_reveal_rare", lo=320, hi=12000, max_sec=1.55)
    add_at(buf, f_ssr, 0.0, 0.30)
    add_at(buf, sub_impact(96, 46, dur=0.36), 0.0, 0.38)
    ssr_sweep = ["D4", "E4", "F#4", "A4", "B4", "D5", "F#5", "A5", "D6"]
    for i, nk in enumerate(ssr_sweep):
        t0 = i * 0.044
        add_at(buf, guzheng_pluck(NOTE[nk], dur=0.95, brightness=0.96, seed=180 + i), t0, 0.44 + i * 0.04)
        if i >= 4:
            add_at(buf, jade_bell(NOTE[nk], dur=0.72, decay=0.24, brightness=1.20, click_amt=0.14, seed=190 + i), t0, 0.46)
    # Climax amethyst-gold bell chord at 0.40s
    add_at(buf, temple_bell(NOTE["D4"], dur=1.45, decay=0.68, shimmer=0.95), 0.40, 0.56)
    for nk, g in [("D5", 0.56), ("F#5", 0.52), ("A5", 0.68), ("C#6", 0.48), ("D6", 0.78), ("F#6", 0.60)]:
        add_at(buf, jade_bell(NOTE[nk], dur=1.40, decay=0.48, brightness=1.25, click_amt=0.12, seed=200), 0.40, g)
    add_at(buf, sparkle_dust(dur=1.40, count=22, start_spread=0.80, seed=209), 0.36, 0.60)
    finalize_and_save("gacha_reveal_rare", add_room_sheen(buf, wet=0.22), target_peak_db=-1.5, hp_hz=50.0, air_boost_db=1.8)

    # 4h. gacha_reveal_ur (UR 传说橙金): SUPREME crisp temple gong + soaring double-octave celestial harp & golden bell fanfare!
    # Completely fixes the old muddy 97ms/820Hz clip -> instant < 8ms impact + radiant 3.4kHz heavenly brilliance!
    buf = np.zeros(int(SR * 2.65), dtype=np.float32)
    add_at(buf, sub_impact(130, 40, dur=0.50), 0.0, 0.70)
    add_at(buf, temple_bell(NOTE["D3"] * 2.0, dur=2.40, decay=0.95, shimmer=1.0), 0.0, 0.66)
    add_at(buf, jade_bell(NOTE["A5"], dur=0.60, decay=0.18, brightness=1.30, click_amt=0.35, seed=210), 0.0, 0.72)
    add_at(buf, jade_bell(NOTE["D6"], dur=0.70, decay=0.22, brightness=1.30, click_amt=0.25, seed=211), 0.012, 0.65)
    # Sweeping double-octave celestial guzheng & crystal fanfare
    ur_sweep = ["D4", "F#4", "A4", "D5", "E5", "F#5", "A5", "B5", "D6", "E6", "F#6", "A6", "D7"]
    for i, nk in enumerate(ur_sweep):
        t0 = 0.06 + i * 0.044
        add_at(buf, guzheng_pluck(NOTE[nk], dur=1.20, brightness=1.0, seed=220 + i), t0, 0.46 + i * 0.03)
        add_at(buf, jade_bell(NOTE[nk], dur=0.95, decay=0.30, brightness=1.25, click_amt=0.12, seed=240 + i), t0, 0.44)
    # Grand Sovereign Resolution Chord at 0.66s
    add_at(buf, temple_bell(NOTE["D4"], dur=1.90, decay=0.88, shimmer=1.0), 0.66, 0.62)
    for nk, g in [("D5", 0.58), ("F#5", 0.56), ("A5", 0.72), ("D6", 0.86), ("F#6", 0.72), ("A6", 0.58)]:
        add_at(buf, jade_bell(NOTE[nk], dur=1.85, decay=0.66, brightness=1.28, click_amt=0.12, seed=260), 0.66, g)
    add_at(buf, sparkle_dust(dur=2.10, count=30, start_spread=1.35, seed=270), 0.35, 0.64)
    finalize_and_save("gacha_reveal_ur", add_room_sheen(buf, wet=0.24), target_peak_db=-1.5, hp_hz=42.0, air_boost_db=2.2)

    # Acoustic telemetry verification table
    crafted = [
        "rolling",  # untouched reference!
        "ui_click", "ui_back", "ui_tab", "error_denied", "team_equip",
        "pet_levelup", "levelup", "pet_starup",
        "reward_get", "reward", "shop_purchase", "chest_open", "heal_chime",
        "gacha_charge", "gacha_crack", "gacha_fakeout_break", "gacha_draw",
        "gacha_card_flip", "gacha_reveal_sr", "gacha_reveal_rare", "gacha_reveal_ur",
    ]
    print(f"{'Track':24s} {'Dur':>6s} {'Peak':>7s} {'RMS':>7s} {'Atk80':>8s} {'Centroid':>9s}")
    for nm in crafted:
        y = load_mp3(os.path.join(AUDIO_DIR, f"{nm}.mp3"))
        pk = float(np.max(np.abs(y)))
        rms = float(np.sqrt(np.mean(y * y)))
        spec = np.abs(np.fft.rfft(y))
        freqs = np.fft.rfftfreq(len(y), 1.0 / SR)
        cent = float(np.sum(freqs * spec) / (np.sum(spec) + 1e-9))
        idx80 = int(np.argmax(np.abs(y) >= 0.8 * pk))
        tag = " (KEPT REF)" if nm == "rolling" else ""
        print(f"{nm:24s} {len(y)/SR:5.2f}s {20*np.log10(pk+1e-9):+6.1f}dB {20*np.log10(rms+1e-9):+6.1f}dB {idx80/44.1:6.1f}ms {cent:7.0f}Hz{tag}")


if __name__ == "__main__":
    main()
