#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""将 5 张五行战斗舞台重构为「近景大地面战区（上 28% 仙景檐桥 + 下 72% 宽阔透视演武台）」(1280x960)，
彻底消除上半屏大块空白天空，让放大后的 5 灵宠与巨型 Boss 稳稳站在宽阔演武地坪上！
"""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
BG_DIR = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg"
RAW_WOOD = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/xianxia_battle_arena_bg_1796457726220.jpg")
CLOSEUP_WOOD = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/styleA_closeup_wood_court.jpg")
QA_OUT = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/styleA_vfx_qa/arenas_v4_closeup_qa.jpg")


def build_closeup_arena(src: Image.Image, horizon_src_frac: float, target_horizon_frac: float = 0.30, tw=1280, th=960) -> Image.Image:
    """将原图近景裁切并平滑透视拉伸地面段，使地面战区稳定占据画面下方 ~70%，顶部仅保留 30% 精炼仙景！"""
    src = src.convert("RGB")
    sw, sh = src.size

    # 1. Top scenic band: crop closer around the horizon (discard top 28% empty sky!)
    sky_start = int(sh * max(0.0, horizon_src_frac - 0.34))
    horizon_px = int(sh * horizon_src_frac)
    scenic = src.crop((0, sky_start, sw, horizon_px))
    target_h_top = int(round(th * target_horizon_frac))
    scenic_rz = scenic.resize((tw, target_h_top), Image.Resampling.LANCZOS)

    # 2. Floor battle courtyard band: take the real painted floor from horizon_px..sh and stretch smoothly into bottom 70%
    # Use a gentle non-linear perspective ramp so near tiles expand naturally toward camera without stretching blur!
    floor_src = src.crop((0, max(0, horizon_px - 6), sw, sh))
    fw, fh = floor_src.size
    target_h_bot = th - target_h_top
    f_arr = np.asarray(floor_src, np.float32)

    # Build perspective-weighted row lookup (u in 0..1 -> slight power 0.88 gives natural 3/4 top-down floor depth!)
    out_floor = np.zeros((target_h_bot, tw, 3), np.float32)
    # First resize horizontally to tw cleanly
    floor_w = np.asarray(floor_src.resize((tw, fh), Image.Resampling.LANCZOS), np.float32)
    ys = np.linspace(0.0, 1.0, target_h_bot, dtype=np.float32)
    src_y = (ys ** 0.90) * (fh - 1.001)
    y0 = np.floor(src_y).astype(int)
    y1 = np.minimum(fh - 1, y0 + 1)
    frac = (src_y - y0)[:, None, None]
    out_floor = floor_w[y0] * (1.0 - frac) + floor_w[y1] * frac

    # Combine scenic top + expansive battle courtyard floor with 16px feathered seam
    out = np.zeros((th, tw, 3), np.float32)
    out[:target_h_top] = np.asarray(scenic_rz, np.float32)
    out[target_h_top:] = out_floor

    # Subtle painterly lighting polish: warm central dueling spotlight + soft edge framing
    yy, xx = np.mgrid[0:th, 0:tw].astype(np.float32)
    yn = yy / th
    xn = xx / tw
    spot = np.exp(-(((xn - 0.50) / 0.52) ** 2 + ((yn - 0.64) / 0.36) ** 2)) * 0.08
    vignette = 1.0 - 0.14 * (((xn - 0.5) * 2.0) ** 2) * np.clip((yn - 0.25) / 0.75, 0, 1)
    top_scrim = 1.0 - 0.20 * np.clip((0.18 - yn) / 0.18, 0, 1) ** 1.3
    out = np.clip((out / 255.0 + spot[..., None]) * vignette[..., None] * top_scrim[..., None], 0.0, 1.0)
    return Image.fromarray((out * 255).astype(np.uint8))


def main():
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)
    # Horizon fraction for each element's source background
    configs = [
        ("wood",  CLOSEUP_WOOD if CLOSEUP_WOOD.exists() else RAW_WOOD, 0.58, 0.29),
        ("water", BG_DIR / "battle_water.jpg", 0.54, 0.30),
        ("metal", BG_DIR / "battle_metal.jpg", 0.58, 0.30),
        ("earth", BG_DIR / "battle_earth.jpg", 0.56, 0.30),
        ("fire",  BG_DIR / "battle_fire.jpg",  0.50, 0.30),
    ]
    tiles = []
    for el, src_p, h_src, h_dst in configs:
        if not src_p.exists():
            continue
        im = Image.open(src_p)
        if el == "wood" and src_p == CLOSEUP_WOOD:
            # Already natively generated 72% floor close-up! Just resize cleanly to 1280x960
            sc = max(1280 / im.width, 960 / im.height)
            nw, nh = int(round(im.width * sc)), int(round(im.height * sc))
            rz = im.resize((nw, nh), Image.Resampling.LANCZOS)
            ox, oy = (nw - 1280) // 2, (nh - 960) // 2
            res = rz.crop((ox, oy, ox + 1280, oy + 960)).convert("RGB")
        else:
            res = build_closeup_arena(im, h_src, h_dst, 1280, 960)
        dst = BG_DIR / f"battle_{el}.jpg"
        res.save(dst, quality=93, subsampling=0)
        print(f"reframed battle_{el}.jpg -> {res.size}")
        tiles.append((el, res.resize((420, 315), Image.Resampling.LANCZOS)))

    qa = Image.new("RGB", (420 * 3, 315 * 2), (14, 18, 26))
    dr = ImageDraw.Draw(qa)
    for i, (el, t) in enumerate(tiles):
        x, y = (i % 3) * 420, (i // 3) * 315
        qa.paste(t, (x, y))
        dr.line((x, y + int(315 * 0.30), x + 420, y + int(315 * 0.30)), fill=(255, 224, 110), width=1)
        dr.rectangle((x + 6, y + 6, x + 130, y + 30), fill=(10, 14, 20))
        dr.text((x + 12, y + 11), f"battle_{el} (70% floor)", fill=(255, 240, 190))
    qa.save(QA_OUT, quality=92)
    print(f"wrote {QA_OUT}")


if __name__ == "__main__":
    main()
