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
    """256x256 sculpted golden starburst '+' badge for Enhanced (+20%) orbs."""
    n = 512
    y, x = np.mgrid[0:n, 0:n].astype(np.float32)
    cx = cy = (n - 1) * 0.5
    nx = (x - cx) / (n * 0.45)
    ny = (y - cy) / (n * 0.45)
    r = np.hypot(nx, ny)

    buf = np.zeros((n, n, 4), dtype=np.float32)

    # Warm golden starburst halo behind '+'
    star = np.exp(-r * 2.4) * 0.72
    ray_h = np.exp(-np.abs(ny) * 11.0 - np.abs(nx) * 1.4) * 0.85
    ray_v = np.exp(-np.abs(nx) * 11.0 - np.abs(ny) * 1.4) * 0.85
    blend(buf, (255, 214, 74), np.clip(star + (ray_h + ray_v) * 0.65, 0.0, 1.0))

    # Thick dark-gold drop contour for razor legibility on bright/dark orbs alike
    arm_len = 0.58
    arm_w = 0.165
    d_h = np.maximum(np.abs(nx) - arm_len, np.abs(ny) - arm_w)
    d_v = np.maximum(np.abs(nx) - arm_w, np.abs(ny) - arm_len)
    d_plus = np.minimum(d_h, d_v)

    outline = 1.0 - smoothstep(0.055, 0.095, d_plus)
    blend(buf, (66, 30, 4), outline * 0.96)

    gold_rim = 1.0 - smoothstep(0.012, 0.045, d_plus)
    blend(buf, (255, 194, 48), gold_rim)

    ivory_core = 1.0 - smoothstep(-0.045, -0.010, d_plus)
    blend(buf, (255, 252, 224), ivory_core)

    save_rgba(buf, BATTLE_DST / "orb_enhanced_badge.png", (256, 256))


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
    print("[ART] Milestone 2A 4x supersampled orb & fever art kit complete!")
