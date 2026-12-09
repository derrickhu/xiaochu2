#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""4x Supersampled AAA Crystal Orb & Board Fever Art Kit (Milestone 2A).

Produces crisp, halo-free RGBA32 assets aligned with xiaochu2's 512px crystal orbs:
  1. unity/Assets/Resources/Art/images/orb/orb_poison.png (512x512)
       - Amethyst-obsidian crystal sphere with luminous emerald-violet venom vortex & glass rim
  2. unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge.png (256x256)
       - Radiant sculpted gold-ivory starburst '+' emblem for Enhanced (+20%) orbs
  3. unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/orb_blind_shroud.png (256x256)
       - Deep smoky obsidian cloud veil with faint runes for Dark Shroud orbs
  4. unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/orb_roulette_ring.png (256x256)
       - Carved celestial gold spinning compass ring for Roulette spinner orbs
  5. unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/board_fever_glow.png (256x256, 9-slice)
       - Luminous hollow outer aura border for Combo Fever board radiance
"""
from __future__ import annotations

import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageEnhance

ROOT = Path(__file__).resolve().parent.parent
ORB_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "orb"
BATTLE_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "subpackages" / "pkg-battle" / "images" / "ui" / "battle"
POISON_STUDIO_RAW = Path("/Users/huyi/.gemini/antigravity/brain/646c8442-8897-4535-8144-ecc558feb6a1/toxic_crystal_orb_1796822359609.jpg")


def smoothstep(e0: float, e1: float, x: np.ndarray) -> np.ndarray:
    t = np.clip((x - e0) / (e1 - e0 + 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def blend(dst: np.ndarray, rgb: tuple[float, float, float], alpha: np.ndarray) -> None:
    """Alpha-composite RGB (0..255) with normalized alpha (0..1) into RGBA buffer where dst[..., 3] is 0..1."""
    a = np.clip(alpha, 0.0, 1.0)[..., None]
    col = np.array(rgb, dtype=np.float32)[None, None, :]
    dst_a = dst[..., 3:4]
    out_a = a + dst_a * (1.0 - a)
    safe_a = np.maximum(out_a, 1e-6)
    dst[..., :3] = (col * a + dst[..., :3] * dst_a * (1.0 - a)) / safe_a
    dst[..., 3:4] = out_a


def save_rgba(arr: np.ndarray, path: Path, target_size: tuple[int, int]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    out = arr.copy()
    out[..., 3] = np.clip(out[..., 3] * 255.0, 0.0, 255.0)
    im = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))
    if im.size != target_size:
        im = im.resize(target_size, Image.Resampling.LANCZOS)
    im.save(path, optimize=True)
    print(f"[ART] {path.relative_to(ROOT)} ({im.size[0]}x{im.size[1]}, {path.stat().st_size // 1024} KB)")


def extract_studio_crystal_orb(src_path: Path, dst_path: Path, out_size: int = 512, target_radius_ratio: float = 0.468) -> None:
    """Exact same least-squares crystal rim extraction as build_hd_orbs.py so orb_poison matches all 6 studio orbs 1:1."""
    im = Image.open(src_path).convert("RGB")
    arr = np.asarray(im, dtype=np.float32)
    h, w, _ = arr.shape
    max_c = arr.max(axis=2)
    min_c = arr.min(axis=2)
    signal = max_c + 0.55 * (max_c - min_c)
    ys, xs = np.where(signal > 95.0)
    cx = float(0.5 * (xs.min() + xs.max()))
    cy = float(0.5 * (ys.min() + ys.max()))
    angles = np.linspace(0.0, 2.0 * np.pi, 144, endpoint=False)
    max_r = min(w, h) * 0.48
    radius = min(w, h) * 0.38
    for _ in range(4):
        pts, radii = [], []
        for ang in angles:
            ca, sa = np.cos(ang), np.sin(ang)
            rs = np.arange(10, int(max_r), 1, dtype=np.float32)
            px = np.clip(np.round(cx + ca * rs).astype(int), 0, w - 1)
            py = np.clip(np.round(cy + sa * rs).astype(int), 0, h - 1)
            hits = np.where(signal[py, px] >= 72.0)[0]
            if len(hits) > 0:
                r_hit = float(rs[hits[-1]])
                radii.append(r_hit)
                pts.append((cx + ca * r_hit, cy + sa * r_hit))
        r_arr = np.array(radii)
        r_med = float(np.median(r_arr))
        pts_k = np.array(pts)[np.abs(r_arr - r_med) <= max(4.0, r_med * 0.035)]
        if len(pts_k) >= 32:
            A = np.column_stack([2.0 * pts_k[:, 0], 2.0 * pts_k[:, 1], np.ones(len(pts_k))])
            b = pts_k[:, 0] ** 2 + pts_k[:, 1] ** 2
            sol, _, _, _ = np.linalg.lstsq(A, b, rcond=None)
            cx, cy = float(sol[0]), float(sol[1])
            radius = float(np.sqrt(max(1.0, sol[2] + cx * cx + cy * cy)))
    radius = radius - 3.0
    crop_half = radius / (target_radius_ratio * 2.0)
    work_sz = out_size * 2
    scale = (crop_half * 2.0) / work_sz
    cropped = im.transform(
        (work_sz, work_sz),
        Image.Transform.AFFINE,
        (scale, 0.0, cx - crop_half, 0.0, scale, cy - crop_half),
        resample=Image.Resampling.BICUBIC,
    )
    cropped = ImageEnhance.Sharpness(cropped).enhance(1.22)
    cropped = ImageEnhance.Contrast(cropped).enhance(1.06)
    cropped = ImageEnhance.Color(cropped).enhance(1.08)

    yy, xx = np.mgrid[0:work_sz, 0:work_sz].astype(np.float32)
    half_w = (work_sz - 1) * 0.5
    d = np.sqrt((xx - half_w) ** 2 + (yy - half_w) ** 2)
    r_px = work_sz * target_radius_ratio
    alpha = np.clip((r_px - d) / 2.2 + 0.5, 0.0, 1.0)
    rim_band = np.exp(-((d - (r_px - 3.2)) / 2.6) ** 2) * 0.16
    c_arr = np.clip(np.asarray(cropped, dtype=np.float32) + rim_band[:, :, None] * 255.0, 0.0, 255.0)
    rgba = np.zeros((work_sz, work_sz, 4), dtype=np.uint8)
    rgba[:, :, :3] = c_arr.astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)
    out = Image.fromarray(rgba).resize((out_size, out_size), Image.Resampling.LANCZOS)
    dst_path.parent.mkdir(parents=True, exist_ok=True)
    out.save(dst_path, optimize=True)
    print(f"[ART] {dst_path.relative_to(ROOT)} (studio extracted {out.size[0]}x{out.size[1]}, {dst_path.stat().st_size // 1024} KB)")


def build_poison_orb() -> None:
    """512x512 translucent obsidian-amethyst venom crystal orb."""
    if POISON_STUDIO_RAW.exists():
        extract_studio_crystal_orb(POISON_STUDIO_RAW, ORB_DST / "orb_poison.png", out_size=512)
        return
    n = 1024
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.468)
    ny = (y - cy) / (n * 0.468)
    r = np.hypot(nx, ny)
    ang = np.arctan2(ny, nx)

    buf = np.zeros((n, n, 4), dtype=np.float32)
    sphere_a = 1.0 - smoothstep(0.985, 1.005, r)

    # 1. Deep amethyst-obsidian crystal body with radial depth
    grad = np.clip(r, 0.0, 1.0)
    base_r = 44.0 + 78.0 * (1.0 - grad * 0.85) + 34.0 * np.exp(-((nx + 0.25) ** 2 + (ny + 0.30) ** 2) * 3.2)
    base_g = 12.0 + 26.0 * (1.0 - grad) + 46.0 * np.exp(-((nx - 0.12) ** 2 + (ny - 0.14) ** 2) * 4.5)
    base_b = 68.0 + 115.0 * (1.0 - grad * 0.72)
    buf[..., 0] = base_r
    buf[..., 1] = base_g
    buf[..., 2] = base_b
    buf[..., 3] = sphere_a

    # 2. Inner luminous emerald-venom 3-arm spiral vortex
    spiral = np.sin(3.0 * ang + 6.5 * r - 0.8) * 0.5 + 0.5
    vortex_mask = (spiral ** 2.6) * smoothstep(0.08, 0.28, r) * (1.0 - smoothstep(0.62, 0.90, r)) * sphere_a
    blend(buf, (124, 255, 118), vortex_mask * 0.72)

    # Secondary magenta-violet miasma ribbons
    spiral2 = np.sin(3.0 * ang - 5.2 * r + 1.4) * 0.5 + 0.5
    vortex2 = (spiral2 ** 3.0) * smoothstep(0.18, 0.42, r) * (1.0 - smoothstep(0.70, 0.94, r)) * sphere_a
    blend(buf, (226, 98, 255), vortex2 * 0.62)

    # 3. Menacing venomous glowing core + twin toxic crystal bubbles
    core = np.exp(-((nx ** 2 + ny ** 2) * 14.0)) * sphere_a
    blend(buf, (186, 255, 148), core * 0.92)
    for bx, by, br, col in [
        (-0.22, 0.16, 0.11, (150, 255, 128)),
        (0.24, -0.10, 0.085, (238, 126, 255)),
        (0.08, 0.28, 0.065, (180, 255, 150)),
    ]:
        bd = np.hypot(nx - bx, ny - by) / br
        bm = (1.0 - smoothstep(0.65, 1.05, bd)) * sphere_a
        blend(buf, col, bm * 0.68)

    # 4. Crisp upper-left crystal glass specular crescent + lower bounce rim (matches 512px crystal orbs!)
    spec_d = np.hypot((nx + 0.28) * 1.15, (ny + 0.34) * 1.75)
    spec = (1.0 - smoothstep(0.12, 0.44, spec_d)) * sphere_a
    blend(buf, (250, 240, 255), spec * 0.80)

    rim = smoothstep(0.84, 0.96, r) * (1.0 - smoothstep(0.96, 1.005, r)) * sphere_a
    rim_tint = 0.5 + 0.5 * np.cos(ang - 0.85)
    blend(buf, (215, 130, 255), rim * (0.45 + 0.45 * rim_tint))

    # Crisp dark-violet outer edge contour for razor separation on dark jade board
    edge = smoothstep(0.94, 0.982, r) * (1.0 - smoothstep(0.988, 1.006, r))
    blend(buf, (36, 8, 52), edge * 0.85)

    save_rgba(buf, ORB_DST / "orb_poison.png", (512, 512))


def build_enhanced_badge() -> None:
    """256x256 sculpted 4-point radiant star-spark prism (✦ 灵耀珠) replacing confusing medical '+' cross!"""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.45)
    ny = (y - cy) / (n * 0.45)
    r = np.hypot(nx, ny)
    ax = np.abs(nx)
    ay = np.abs(ny)

    buf = np.zeros((n, n, 4), dtype=np.float32)

    # 1. Warm celestial starlight halo behind the 4-point star
    halo = np.exp(-(r * r) * 3.6) * 0.68
    blend(buf, (255, 206, 68), halo)

    # 2. Concave 4-point diamond star SDF: |x|^0.58 + |y|^0.58 <= R^0.58 (authentic anime sparkle crystal!)
    star_metric = np.power(ax + 1e-5, 0.58) + np.power(ay + 1e-5, 0.58)
    # Dark bronze-amber outer rim contour so star gleams cleanly on bright yellow/heart orbs alike
    outer_star = 1.0 - smoothstep(0.92, 0.99, star_metric)
    blend(buf, (82, 36, 4), outer_star * 0.94)

    gold_star = 1.0 - smoothstep(0.80, 0.87, star_metric)
    blend(buf, (255, 198, 46), gold_star)

    # Diagonal secondary mini-facets (45 deg) for jeweler's brilliance
    dx = np.abs(nx + ny) * 0.7071
    dy = np.abs(nx - ny) * 0.7071
    diag_star = 1.0 - smoothstep(0.56, 0.64, np.power(dx + 1e-5, 0.62) + np.power(dy + 1e-5, 0.62))
    blend(buf, (255, 224, 108), diag_star * 0.85)

    # Pure luminous ivory-white crystal star core
    ivory_star = 1.0 - smoothstep(0.58, 0.65, star_metric)
    blend(buf, (255, 254, 232), ivory_star)

    # 3. Two tiny companion stardust glints (upper-left & lower-right) signaling "supercharged sparkle!"
    for sx, sy, sr in [(-0.56, -0.52, 0.16), (0.58, -0.44, 0.12)]:
        sm = np.power(np.abs(nx - sx) / sr + 1e-5, 0.60) + np.power(np.abs(ny - sy) / sr + 1e-5, 0.60)
        m_out = 1.0 - smoothstep(0.95, 1.10, sm)
        m_in = 1.0 - smoothstep(0.60, 0.78, sm)
        blend(buf, (255, 212, 84), m_out * 0.90)
        blend(buf, (255, 255, 240), m_in)

    save_rgba(buf, BATTLE_DST / "orb_enhanced_badge.png", (256, 256))


def build_mult_crest() -> None:
    """1280x216 (5.93:1 原生宽比零拉伸) AAA translucent obsidian-jade winged sovereign crest for Giant Multiplier HUD."""
    w, h = 1280, 216
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (x - (w - 1) * 0.5) / (w * 0.5)  # -1 .. +1
    ny = (y - (h - 1) * 0.5) / (h * 0.5)  # -1 .. +1
    ax = np.abs(nx)
    ay = np.abs(ny)

    buf = np.zeros((h, w, 4), dtype=np.float32)

    # Tapered diamond-winged crest silhouette (full height in center, graceful sweeping wings tapering to sharp golden tips!)
    wing_half_h = 0.80 * np.power(np.clip(1.0 - np.power(ax / 0.97, 1.65), 0.0, 1.0), 0.72)
    # Subtle lotus crown arch at center top & bottom
    crown_bump = 0.14 * np.exp(-((ax / 0.16) ** 2))
    eff_h = np.minimum(0.92, wing_half_h + crown_bump)
    dist_edge = ay - eff_h
    body_mask = (1.0 - smoothstep(-0.04, 0.02, dist_edge)) * (1.0 - smoothstep(0.955, 0.992, ax))

    # 1. Soft outer golden divine aura
    aura_mask = np.exp(-np.maximum(0.0, dist_edge) * 7.5) * np.exp(-((ax / 0.92) ** 4)) * 0.52
    blend(buf, (255, 206, 84), aura_mask)

    # 2. Translucent deep obsidian-emerald core (center rich & dark for high-WCAG gold numerals, wings taper smoothly!)
    center_alpha = 0.90 - 0.34 * np.power(ax, 1.6)
    core_r = 14.0 + 18.0 * (1.0 - ax)
    core_g = 24.0 + 20.0 * (1.0 - ax) * (1.0 - ay * 0.5)
    core_b = 34.0 + 22.0 * (1.0 - ax)
    buf_body = np.zeros_like(buf)
    buf_body[..., 0] = core_r
    buf_body[..., 1] = core_g
    buf_body[..., 2] = core_b
    buf_body[..., 3] = body_mask * center_alpha
    # Composite body over aura
    a = buf_body[..., 3:4]
    dst_a = buf[..., 3:4]
    out_a = a + dst_a * (1.0 - a)
    safe_a = np.maximum(out_a, 1e-6)
    buf[..., :3] = (buf_body[..., :3] * a + buf[..., :3] * dst_a * (1.0 - a)) / safe_a
    buf[..., 3:4] = out_a

    # 3. Subtle inner radial champagne sheen behind the giant multiplier number
    inner_sheen = np.exp(-((nx / 0.38) ** 2 + (ny / 0.55) ** 2)) * body_mask * 0.24
    blend(buf, (255, 224, 128), inner_sheen)

    # 4. Razor-crisp carved double-gold wing rim + center diamond finial
    outer_rim = np.exp(-((dist_edge + 0.015) / 0.032) ** 2) * (1.0 - smoothstep(0.93, 0.99, ax))
    blend(buf, (255, 214, 102), outer_rim * 0.96)
    inner_rim = np.exp(-((dist_edge + 0.085) / 0.018) ** 2) * (1.0 - smoothstep(0.84, 0.92, ax))
    blend(buf, (255, 244, 196), inner_rim * 0.65)

    # Center horizontal hairline divider gleaming softly on left & right wings
    wing_line = np.exp(-((ny / 0.025) ** 2)) * smoothstep(0.42, 0.60, ax) * (1.0 - smoothstep(0.84, 0.95, ax)) * body_mask
    blend(buf, (255, 228, 140), wing_line * 0.72)

    # Top & bottom sculpted diamond gem accents at x=0
    for gy in (-0.84, 0.84):
        d_gem = np.abs(nx) * 4.2 + np.abs(ny - gy) * 1.4
        g_rim = 1.0 - smoothstep(0.11, 0.145, d_gem)
        g_core = 1.0 - smoothstep(0.055, 0.09, d_gem)
        blend(buf, (255, 212, 92), g_rim)
        blend(buf, (255, 252, 224), g_core)

    save_rgba(buf, BATTLE_DST / "battle_mult_crest.png", (1280, 216))


def build_ur_cutin_slash() -> None:
    """1024x256 dramatic anime diagonal speed-line Cut-in backdrop for UR Ultimate Skills."""
    w, h = 1024, 256
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (x - (w - 1) * 0.5) / (w * 0.5)
    ny = (y - (h - 1) * 0.5) / (h * 0.5)

    buf = np.zeros((h, w, 4), dtype=np.float32)
    # Dynamic slanted ribbon mask (high energy anime speed band)
    band_y = ny + nx * 0.055
    mask = 1.0 - smoothstep(0.76, 0.84, np.abs(band_y))

    # Rich dark obsidian-indigo base with glowing luminous core
    base_a = mask * (0.94 - 0.12 * np.abs(nx))
    blend(buf, (12, 18, 30), base_a)

    # High-speed horizontal anime motion streaks (multi-frequency, razor sharp)
    streak1 = np.power(0.5 + 0.5 * np.sin(band_y * 46.0 + nx * 3.0), 6.0)
    streak2 = np.power(0.5 + 0.5 * np.sin(band_y * 92.0 - nx * 5.0 + 1.2), 8.0)
    streak3 = np.exp(-((band_y + 0.18) / 0.06) ** 2) * 0.55 + np.exp(-((band_y - 0.24) / 0.045) ** 2) * 0.45
    blend(buf, (255, 226, 132), (streak1 * 0.28 + streak2 * 0.22 + streak3 * 0.35) * mask)

    # Luminous top & bottom blade edge borders
    top_edge = np.exp(-((band_y + 0.78) / 0.045) ** 2)
    bot_edge = np.exp(-((band_y - 0.78) / 0.045) ** 2)
    blend(buf, (255, 214, 88), np.clip(top_edge + bot_edge, 0.0, 1.0) * 0.98)
    edge_core = np.exp(-((band_y + 0.78) / 0.016) ** 2) + np.exp(-((band_y - 0.78) / 0.016) ** 2)
    blend(buf, (255, 254, 232), np.clip(edge_core, 0.0, 1.0))

    save_rgba(buf, BATTLE_DST / "ur_cutin_slash_bg.png", (1024, 256))


def build_leader_crowns() -> None:
    """128x128 sculpted Royal Gold Main-Leader crown & Celestial Azure Co-Leader crest."""
    n = 256
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.44)
    ny = (y - cy) / (n * 0.44)

    for fname, base_rgb, hi_rgb, rim_rgb in [
        ("badge_crown_main.png", (242, 184, 46), (255, 246, 182), (76, 36, 4)),
        ("badge_crown_co.png", (76, 196, 242), (222, 250, 255), (10, 42, 68)),
    ]:
        buf = np.zeros((n, n, 4), dtype=np.float32)
        # Crown silhouette (Y points downward: smaller ny = higher peak! Union of 3 peaks = minimum top boundary!)
        peak_h = np.minimum(
            -0.66 + 1.25 * np.abs(nx),
            np.minimum(-0.44 + 1.25 * np.abs(nx + 0.58), -0.44 + 1.25 * np.abs(nx - 0.58))
        )
        peak_h = np.minimum(peak_h, 0.12)  # solid lower crown band
        top_cut = smoothstep(peak_h - 0.03, peak_h + 0.03, ny)
        bot_cut = 1.0 - smoothstep(0.48, 0.54, ny)
        side_cut = 1.0 - smoothstep(0.76 - 0.10 * ny, 0.82 - 0.10 * ny, np.abs(nx))
        crown = top_cut * bot_cut * side_cut

        # Dark outline contour
        top_o = smoothstep(peak_h - 0.10, peak_h - 0.03, ny)
        bot_o = 1.0 - smoothstep(0.55, 0.62, ny)
        side_o = 1.0 - smoothstep(0.83 - 0.10 * ny, 0.90 - 0.10 * ny, np.abs(nx))
        outline = top_o * bot_o * side_o
        blend(buf, rim_rgb, outline * 0.96)
        blend(buf, base_rgb, crown)

        # Specular highlight & velvet base band & center jewel
        sheen = (1.0 - smoothstep(0.0, 0.50, np.abs(nx + 0.14))) * smoothstep(-0.55, 0.15, ny) * (1.0 - smoothstep(0.15, 0.45, ny)) * crown
        blend(buf, hi_rgb, sheen * 0.65)
        band_rim = smoothstep(0.24, 0.28, ny) * (1.0 - smoothstep(0.32, 0.36, ny)) * crown
        blend(buf, rim_rgb, band_rim * 0.45)
        gem_d = np.abs(nx) * 1.45 + np.abs(ny - 0.18) * 1.35
        blend(buf, rim_rgb, (1.0 - smoothstep(0.20, 0.25, gem_d)) * crown * 0.85)
        blend(buf, hi_rgb, (1.0 - smoothstep(0.14, 0.19, gem_d)) * crown)

        # 3 tip pearls
        for px, py in [(0.0, -0.66), (-0.58, -0.44), (0.58, -0.44)]:
            pd = np.hypot(nx - px, ny - py)
            blend(buf, rim_rgb, (1.0 - smoothstep(0.11, 0.15, pd)) * 0.95)
            blend(buf, hi_rgb, 1.0 - smoothstep(0.06, 0.10, pd))

        save_rgba(buf, BATTLE_DST / fname, (128, 128))


def build_blind_shroud() -> None:
    """256x256 mystic obsidian cloud veil for Dark Shroud orbs."""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.46)
    ny = (y - cy) / (n * 0.46)
    r = np.hypot(nx, ny)
    ang = np.arctan2(ny, nx)

    buf = np.zeros((n, n, 4), dtype=np.float32)
    wobble = 0.04 * np.sin(5.0 * ang + 0.6) + 0.025 * np.cos(8.0 * ang - 1.1)
    mask = 1.0 - smoothstep(0.90 + wobble, 0.99 + wobble, r)

    # Dark smoky obsidian core (fully masks orb identity!)
    blend(buf, (16, 18, 28), mask * 0.96)

    # Faint eerie violet-indigo smoke eddies
    eddy = (np.sin(3.0 * ang + 4.2 * r) * 0.5 + 0.5) ** 2.2
    blend(buf, (62, 48, 92), eddy * mask * 0.55)

    # Crisp violet-silver mystic rune border
    ring = smoothstep(0.76, 0.82, r) * (1.0 - smoothstep(0.85, 0.90, r)) * mask
    blend(buf, (176, 140, 235), ring * 0.78)

    # Inner mystic crescent-eclipse seal (distinct from Enhanced '+' badge!)
    moon_outer = 1.0 - smoothstep(0.32, 0.36, np.hypot(nx, ny))
    moon_cut = 1.0 - smoothstep(0.25, 0.30, np.hypot(nx - 0.14, ny + 0.04))
    crescent = np.clip(moon_outer - moon_cut, 0.0, 1.0) * mask
    blend(buf, (198, 168, 250), crescent * 0.62)

    save_rgba(buf, BATTLE_DST / "orb_blind_shroud.png", (256, 256))


def build_roulette_ring() -> None:
    """256x256 carved celestial gold rotating zodiac ring for Roulette spinner orbs."""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.46)
    ny = (y - cy) / (n * 0.46)
    r = np.hypot(nx, ny)
    ang = np.arctan2(ny, nx)

    buf = np.zeros((n, n, 4), dtype=np.float32)

    # Outer luminous golden halo
    halo = np.exp(-((r - 0.86) ** 2) / 0.008) * 0.72
    blend(buf, (255, 206, 74), halo)

    # Crisp double gold ring with 4 directional cardinal arrows (signals spinning!)
    outer_ring = smoothstep(0.81, 0.84, r) * (1.0 - smoothstep(0.89, 0.92, r))
    dash = 0.55 + 0.45 * np.cos(8.0 * ang)
    blend(buf, (255, 240, 168), outer_ring * (0.65 + 0.35 * dash))

    inner_ring = smoothstep(0.74, 0.76, r) * (1.0 - smoothstep(0.78, 0.80, r))
    blend(buf, (124, 246, 255), inner_ring * 0.85)

    # 4 bright diamond nodes at N/S/E/W so rotation is immediately unmistakable
    for k in range(4):
        th = k * (math.pi * 0.5)
        px, py = 0.86 * math.cos(th), 0.86 * math.sin(th)
        d = np.abs(nx - px) + np.abs(ny - py)
        gem = 1.0 - smoothstep(0.065, 0.095, d)
        blend(buf, (255, 252, 224), gem)

    save_rgba(buf, BATTLE_DST / "orb_roulette_ring.png", (256, 256))


def build_board_fever_glow() -> None:
    """256x256 hollow 9-slice sovereign aura border for high-combo Board Fever."""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    hw = hh = n * 0.44
    rad = n * 0.08
    px = np.abs(x - cx) - (hw - rad)
    py = np.abs(y - cy) - (hh - rad)
    sdf = np.hypot(np.maximum(px, 0.0), np.maximum(py, 0.0)) + np.minimum(np.maximum(px, py), 0.0) - rad

    buf = np.zeros((n, n, 4), dtype=np.float32)
    # Soft outer + inner glow strictly along the frame perimeter (100% transparent center!)
    glow = np.exp(-((sdf / 18.0) ** 2)) * 0.85
    core = np.exp(-((sdf / 5.5) ** 2)) * 0.98
    blend(buf, (255, 210, 82), glow)
    blend(buf, (255, 250, 214), core)

    save_rgba(buf, BATTLE_DST / "board_fever_glow.png", (256, 256))


if __name__ == "__main__":
    build_poison_orb()
    build_enhanced_badge()
    build_blind_shroud()
    build_roulette_ring()
    build_board_fever_glow()
    build_mult_crest()
    build_ur_cutin_slash()
    build_leader_crowns()
    print("[ART] Milestone 2B 4x supersampled AAA orb, crest, cut-in & crown kit complete!")
