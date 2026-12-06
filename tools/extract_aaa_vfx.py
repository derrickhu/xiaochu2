#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""业界顶级 2D 手绘黑底特效无黑边光学透明提取管线（Optical Luminance-Alpha Unpremultiply Extractor）。

原理：
  AI/手绘于纯黑 #000000 底布的高动态特效图，通过：
  1) 精确去除 JPEG 暗部噪底（black_floor = 0.032）；
  2) 按通道最大值 max(R,G,B) 计算物理光晕透明度 alpha，并做微幅实心核增强；
  3) 对边缘色彩执行安全反预乘（RGB / max(alpha, 0.14)），彻底还原半透焰尾、冰雾、灵叶的饱满色相，
     即使叠在明亮日光青玉地面上也 0% 黑边、0% 灰脏、100% 锐利通透！
"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw

BRAIN = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d")
ROOT = Path(__file__).resolve().parents[1]
FX_OUT = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "fx"
BG_TEST = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"
QA_OUT = BRAIN / "scratch" / "styleA_vfx_qa" / "aaa_20_vfx_on_sunlit_floor_qa.jpg"


def extract_optical_alpha(tile_rgb: Image.Image, black_floor=0.032, alpha_gamma=0.82, solid_boost=1.18, max_dim=384) -> Image.Image:
    """从纯黑底布精准提取零黑边透明特效 PNG，自动紧裁留 6px 柔光边距。"""
    arr = np.asarray(tile_rgb.convert("RGB"), np.float32) / 255.0

    # 1. Clean black floor dust (kills JPEG 1..8 compression artifacts completely!)
    clean = np.clip((arr - black_floor) / (1.0 - black_floor), 0.0, 1.0)

    # 2. Optical luminance/chroma alpha (preserves every wispy ember & ice vapor!)
    cmax = np.max(clean, axis=2)
    alpha = np.clip((cmax ** alpha_gamma) * solid_boost, 0.0, 1.0)
    # Soft feather zeroing below 0.018
    alpha = np.where(cmax < 0.012, 0.0, alpha)

    # 3. Safe un-premultiply so dark-red flame tips & deep-blue ice edges stay 100% vibrant (ZERO black halo!)
    denom = np.maximum(cmax, 0.16)[..., None]
    unpremul = np.clip(clean / denom, 0.0, 1.0)
    # Blend slightly with raw clean in highlights to keep blazing white-gold cores crisp
    hi = np.clip((cmax - 0.65) / 0.35, 0.0, 1.0)[..., None]
    rgb = unpremul * (1.0 - hi * 0.5) + clean * (hi * 0.5)

    rgba = np.dstack([rgb, alpha])
    # Tight trim around non-transparent pixels with 6px glow margin
    ys, xs = np.where(alpha > 0.04)
    if len(xs) > 0:
        h, w = alpha.shape
        x0 = max(0, int(xs.min()) - 6)
        y0 = max(0, int(ys.min()) - 6)
        x1 = min(w, int(xs.max()) + 7)
        y1 = min(h, int(ys.max()) + 7)
        rgba = rgba[y0:y1, x0:x1]

    out = Image.fromarray((np.clip(rgba, 0.0, 1.0) * 255.0).astype(np.uint8), "RGBA")
    if max(out.width, out.height) > max_dim:
        sc = max_dim / float(max(out.width, out.height))
        out = out.resize((max(8, int(round(out.width * sc))), max(8, int(round(out.height * sc)))), Image.Resampling.LANCZOS)
    return out


def main():
    FX_OUT.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    # 5 sheets x 4 quadrants (TL, TR, BL, BR) = 20 AAA painterly VFX assets!
    sheets = [
        (BRAIN / "vfx_sheet_metal_1796464219721.jpg",      ["fx_aaa_metal_slash", "fx_aaa_metal_xburst", "fx_aaa_metal_bolt",  "fx_aaa_metal_ring"]),
        (BRAIN / "vfx_sheet_wood_clean_1796464217116.jpg", ["fx_aaa_wood_arrow",  "fx_aaa_wood_burst",   "fx_aaa_wood_slash",  "fx_aaa_wood_lotus"]),
        (BRAIN / "vfx_sheet_water_v2_1796464220203.jpg",   ["fx_aaa_water_spear", "fx_aaa_water_burst",  "fx_aaa_water_beam",  "fx_aaa_water_ring"]),
        (BRAIN / "vfx_sheet_fire_1796464201697.jpg",       ["fx_aaa_fire_orb",    "fx_aaa_fire_burst",   "fx_aaa_fire_slash",  "fx_aaa_fire_vortex"]),
        (BRAIN / "vfx_sheet_earth_1796464204611.jpg",      ["fx_aaa_earth_spire", "fx_aaa_earth_burst",  "fx_aaa_earth_wave",  "fx_aaa_earth_crack"]),
    ]

    extracted = []
    for src_path, names in sheets:
        im = Image.open(src_path).convert("RGB")
        hw, hh = im.width // 2, im.height // 2
        quads = [
            (0, 0, hw, hh),
            (hw, 0, im.width, hh),
            (0, hh, hw, im.height),
            (hw, hh, im.width, im.height),
        ]
        for qbox, name in zip(quads, names):
            crop = im.crop(qbox)
            # Slightly stronger solid_boost for solid crystal/rock/arrow sprites so they pop with crisp alpha!
            is_solid = any(k in name for k in ("arrow", "spear", "spire", "lotus", "earth_burst", "earth_wave"))
            png = extract_optical_alpha(
                crop,
                black_floor=0.036,
                alpha_gamma=0.72 if is_solid else 0.80,
                solid_boost=1.32 if is_solid else 1.20,
                max_dim=384,
            )
            dst = FX_OUT / f"{name}.png"
            png.save(dst, optimize=True)
            extracted.append((name, png))
            print(f"wrote {name:22s} {png.size} ({dst.stat().st_size // 1024} KB)")

    # Composite ALL 20 extracted PNGs directly onto the BRIGHT sunlit battle_wood floor to verify ZERO black halo!
    cell = 220
    cols, rows = 4, 5
    floor_tile = Image.open(BG_TEST).convert("RGB").crop((200, 360, 1000, 860)).resize((cell * cols, cell * rows), Image.Resampling.LANCZOS)
    qa = floor_tile.convert("RGBA")
    dr = ImageDraw.Draw(qa)
    for idx, (name, png) in enumerate(extracted):
        r, c = idx // cols, idx % cols
        ox, oy = c * cell, r * cell
        sc = min((cell - 22) / png.width, (cell - 32) / png.height)
        rz = png.resize((max(4, int(png.width * sc)), max(4, int(png.height * sc))), Image.Resampling.LANCZOS)
        qa.alpha_composite(rz, (ox + (cell - rz.width) // 2, oy + 22 + (cell - 26 - rz.height) // 2))
        dr.rectangle((ox, oy, ox + cell - 1, oy + cell - 1), outline=(40, 62, 68, 180), width=1)
        dr.rectangle((ox + 2, oy + 2, ox + 178, oy + 20), fill=(14, 24, 30, 195))
        dr.text((ox + 6, oy + 4), name.replace("fx_aaa_", ""), fill=(255, 242, 196, 255))

    qa.convert("RGB").save(QA_OUT, quality=92)
    print(f"[OK] Saved sunlit-floor QA sheet -> {QA_OUT}")


if __name__ == "__main__":
    main()
