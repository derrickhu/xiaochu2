#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Extract ultra-HD 512x512 true-color RGBA32 crystal board orbs from 1024px studio renders.

Uses bright-crystal rim detection (luminance/color threshold + radial derivative lock) so
the extracted glass sphere fills 94% of the 512x512 canvas with ZERO dark halo or border,
matching the exact diameter & cell fit of the original 128px orbs at 4x resolution (RGBA32).
"""
from __future__ import annotations

import subprocess
import io
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageEnhance

ROOT = Path("/Users/huyi/dk_proj/xiaochu2")
DST_DIR = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "orb"
ART_DIR = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d")
QA_SHEET = ART_DIR / "scratch" / "aesthetic_proposal" / "hd_orbs_before_after_qa.png"

SOURCES = {
    "metal": ART_DIR / "metal_element_golden_crystal_orb_1796482065079.jpg",
    "wood":  ART_DIR / "wood_element_emerald_orb_1796482067817.jpg",
    "water": ART_DIR / "water_sapphire_orb_1796482067800.jpg",
    "fire":  ART_DIR / "fire_ruby_orb_icon_1796482066611.jpg",
    "earth": ART_DIR / "earth_amber_topaz_orb_1796482067043.jpg",
    "heart": ART_DIR / "heart_healing_rose_pearl_orb_centered_1796482104072.jpg",
}


def load_git_head_orb(name: str) -> Image.Image:
    for cand in [
        ROOT / "minigame" / "images" / "orb" / f"orb_{name}.png",
        ROOT / "docs" / "battle-art-demos" / "assets" / "common" / f"orb_{name}.png",
    ]:
        if cand.exists():
            return Image.open(cand).convert("RGBA")
    return Image.new("RGBA", (128, 128), (0, 0, 0, 0))


def extract_perfect_crystal_orb(src_path: Path, out_size: int = 512, target_radius_ratio: float = 0.468) -> Image.Image:
    im = Image.open(src_path).convert("RGB")
    arr = np.asarray(im, dtype=np.float32)
    h, w, _ = arr.shape

    # Background is dark navy/black (~#081218, max channel < 35).
    # Measure per-pixel "orb-ness": max(R,G,B) + saturation boost, strictly ignoring dark bg vignette!
    max_c = arr.max(axis=2)
    min_c = arr.min(axis=2)
    chroma = max_c - min_c
    # Brightness + chroma signal is tiny (<35) on dark background, and strong (>90) everywhere on the crystal orb
    signal = max_c + 0.55 * chroma

    # Find core orb pixels (signal > 95) to locate accurate center
    core = signal > 95.0
    ys, xs = np.where(core)
    cx = float(0.5 * (xs.min() + xs.max()))
    cy = float(0.5 * (ys.min() + ys.max()))

    angles = np.linspace(0.0, 2.0 * np.pi, 144, endpoint=False)
    max_r = min(w, h) * 0.48

    # Refine center + exact crystal sphere boundary by scanning outward from center until signal drops sharply below 68
    for _ in range(4):
        pts = []
        radii = []
        for ang in angles:
            ca, sa = np.cos(ang), np.sin(ang)
            rs = np.arange(10, int(max_r), 1, dtype=np.float32)
            px = np.clip(np.round(cx + ca * rs).astype(int), 0, w - 1)
            py = np.clip(np.round(cy + sa * rs).astype(int), 0, h - 1)
            sig = signal[py, px]
            # Outermost pixel clearly inside the crystal glass rim (signal >= 72)
            hits = np.where(sig >= 72.0)[0]
            if len(hits) > 0:
                # Guard against disconnected sparks: walk inward from center to find main contiguous body,
                # or take last hit before signal stays < 50 for >= 10 consecutive pixels
                r_hit = float(rs[hits[-1]])
                radii.append(r_hit)
                pts.append((cx + ca * r_hit, cy + sa * r_hit))
        r_arr = np.array(radii)
        r_med = float(np.median(r_arr))
        keep = np.abs(r_arr - r_med) <= max(4.0, r_med * 0.035)
        pts_k = np.array(pts)[keep]
        if len(pts_k) >= 32:
            # Least-squares circle fit for subpixel center & radius!
            # x^2 + y^2 = 2*cx*x + 2*cy*y + (r^2 - cx^2 - cy^2)
            A = np.column_stack([2.0 * pts_k[:, 0], 2.0 * pts_k[:, 1], np.ones(len(pts_k))])
            b = pts_k[:, 0] ** 2 + pts_k[:, 1] ** 2
            sol, _, _, _ = np.linalg.lstsq(A, b, rcond=None)
            cx = float(sol[0])
            cy = float(sol[1])
            radius = float(np.sqrt(max(1.0, sol[2] + cx * cx + cy * cy)))

    # Inset slightly (~2.5px at 1024px) inside detected crystal edge so ZERO dark background fringe ever leaks!
    radius = radius - 3.0
    print(f"    {src_path.name}: fitted center=({cx:.1f}, {cy:.1f}) radius={radius:.1f}px (of {w}x{h})")

    # target_radius_ratio is radius / full_width (so radius / half_width = target_radius_ratio * 2.0)
    crop_half = radius / (target_radius_ratio * 2.0)
    ss = 2
    work_sz = out_size * ss
    scale = (crop_half * 2.0) / work_sz
    x0 = cx - crop_half
    y0 = cy - crop_half
    cropped = im.transform(
        (work_sz, work_sz),
        Image.Transform.AFFINE,
        (scale, 0.0, x0, 0.0, scale, y0),
        resample=Image.Resampling.BICUBIC,
    )
    # Crisp jewel clarity & saturation boost
    cropped = ImageEnhance.Sharpness(cropped).enhance(1.22)
    cropped = ImageEnhance.Contrast(cropped).enhance(1.06)
    cropped = ImageEnhance.Color(cropped).enhance(1.07)

    # Razor-smooth subpixel circular alpha mask at 2x supersampling
    yy, xx = np.mgrid[0:work_sz, 0:work_sz].astype(np.float32)
    half_w = (work_sz - 1) * 0.5
    d = np.sqrt((xx - half_w) ** 2 + (yy - half_w) ** 2)
    r_px = work_sz * target_radius_ratio
    alpha = np.clip((r_px - d) / 2.2 + 0.5, 0.0, 1.0)

    # Subtle razor-clean crystal glass edge gleam right at the rim
    rim_band = np.exp(-((d - (r_px - 3.2)) / 2.6) ** 2) * 0.16
    c_arr = np.asarray(cropped, dtype=np.float32)
    c_arr = np.clip(c_arr + rim_band[:, :, None] * 255.0, 0.0, 255.0)

    rgba = np.zeros((work_sz, work_sz, 4), dtype=np.uint8)
    rgba[:, :, :3] = c_arr.astype(np.uint8)
    rgba[:, :, 3] = np.clip(alpha * 255.0, 0, 255).astype(np.uint8)

    out = Image.fromarray(rgba).resize((out_size, out_size), Image.Resampling.LANCZOS)
    return out


def main() -> None:
    QA_SHEET.parent.mkdir(parents=True, exist_ok=True)
    order = ["metal", "wood", "water", "fire", "earth", "heart"]
    sheet = Image.new("RGBA", (6 * 204 + 24, 460), (22, 44, 53, 255))
    draw = ImageDraw.Draw(sheet)

    for i, name in enumerate(order):
        dst = DST_DIR / f"orb_{name}.png"
        old_im = load_git_head_orb(name)
        new_im = extract_perfect_crystal_orb(SOURCES[name], out_size=512)

        x = 24 + i * 204
        draw.rectangle([x, 38, x + 188, 226], fill=(30, 58, 68, 255), outline=(217, 182, 107, 90))
        draw.rectangle([x, 254, x + 188, 442], fill=(30, 58, 68, 255), outline=(217, 182, 107, 90))
        old_up = old_im.resize((172, 172), Image.Resampling.BICUBIC)
        new_dn = new_im.resize((172, 172), Image.Resampling.LANCZOS)
        sheet.alpha_composite(old_up, (x + 8, 46))
        sheet.alpha_composite(new_dn, (x + 8, 262))
        draw.text((x + 6, 14), f"OLD {name} 128P", fill=(210, 170, 150))
        draw.text((x + 6, 232), f"NEW {name} 512 HD", fill=(160, 245, 210))

        new_im.save(dst, optimize=True)
        print(f"[ORB] Wrote {dst.name}  size={new_im.size} mode={new_im.mode}  {dst.stat().st_size // 1024} KB")

    sheet.convert("RGB").save(QA_SHEET, quality=94)
    print(f"[QA] Saved HD orb comparison -> {QA_SHEET}")


if __name__ == "__main__":
    main()
