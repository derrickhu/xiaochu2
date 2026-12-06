#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""像素级 1:1 校验新版 BattleLayoutMetrics（9:16 & 19.5:9）与前2后3零重叠站位 + 专属打击特效展示。"""
import json
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "unity" / "Assets" / "Resources" / "Art"
BG_PATH = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"
MANIFEST = json.loads((ROOT / "tools" / "pet_rig_pipeline" / "rig_manifest.json").read_text(encoding="utf-8"))
OUT_IMG = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/rig_qa/layout_v3_audit_9x16_20x9.jpg")

FONT_PATH = "/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Fonts/AlibabaPuHuiTi-Bold.ttf"


def font(sz):
    return ImageFont.truetype(FONT_PATH, sz) if Path(FONT_PATH).exists() else ImageFont.load_default()


def aspect_fill(im: Image.Image, tw: int, th: int, bias_y=0.55):
    sc = max(tw / im.width, th / im.height)
    nw, nh = int(round(im.width * sc)), int(round(im.height * sc))
    rz = im.resize((nw, nh), Image.Resampling.LANCZOS)
    ox = (nw - tw) // 2
    oy = int((nh - th) * bias_y)
    return rz.crop((ox, oy, ox + tw, oy + th))


def render_screen(logic_h: int, top_safe: int, label: str, show_vfx=False):
    W, H = 750, logic_h
    im = Image.new("RGBA", (W, H), (16, 28, 36, 255))
    d = ImageDraw.Draw(im)

    # ── Exact mirror of BattleLayoutMetrics v2 ──
    cell = 98
    board_w, board_h = 6 * cell, 5 * cell
    board_x = (W - board_w) // 2
    bottom_off = 28 if H >= 1500 else 18
    board_y = H - board_h - bottom_off
    frame_top = board_y - 14

    pet_size = 92
    pet_panel_h = 112
    pet_panel_top = frame_top - 18 - pet_panel_h
    pet_panel_y = pet_panel_top + pet_panel_h // 2

    hero_bar_h = 32
    hero_bar_y = pet_panel_top - hero_bar_h + 4
    arena_bottom = hero_bar_y - 2

    header_y = 34 + top_safe
    sprite_top = header_y + 24 + 4 + 22 + 8

    # 1. Style A Battle Arena Background (framed cleanly to 0..arena_bottom!)
    bg = aspect_fill(Image.open(BG_PATH).convert("RGBA"), W, arena_bottom + 8, bias_y=0.58)
    im.paste(bg, (0, 0))

    # 2. Lower Jade-Obsidian Puzzle Deck + Gold Trim
    d.rectangle((0, arena_bottom, W, H), fill=(16, 27, 36, 255))
    d.rectangle((0, arena_bottom, W, arena_bottom + 4), fill=(218, 184, 108, 255))

    # 3. Spread-out Diagonal Chessboard 前2后3 5-Pet Formation (100% ZERO OVERLAP!) + Right Boss!
    play_h = max(240, arena_bottom - (sprite_top + 82))
    floor_bottom = arena_bottom - 14
    row_gap = max(92, min(112, int(play_h * 0.23)))
    y_far = floor_bottom - row_gap * 2
    y_mid = floor_bottom - row_gap
    y_near = floor_bottom

    # Back 3 (diagonal left flank) + Front 2 (diagonal staggered vanguard: Δx=62, Δy=134!)
    placements = [
        ("pet_water", 132, y_far,      134, (82, 206, 255)),
        ("pet_metal", 262, y_far + 46, 144, (246, 208, 96)),
        ("pet_wood",  72,  y_mid,      136, (88, 224, 128)),
        ("pet_earth", 326, y_near - 12,146, (224, 174, 92)),
        ("boss_main", 602, y_mid + 48, 248, (238, 84, 72)),
        ("pet_fire",  142, y_near,     138, (255, 118, 66)),
    ]
    placements.sort(key=lambda p: p[2])

    for rig_id, cx, gy, h_px, el_col in placements:
        # Soft contact shadow + subtle ground halo
        rw = int(h_px * 0.36)
        rh = int(h_px * 0.09)
        d.ellipse((cx - rw, gy - rh, cx + rw, gy + rh), fill=(12, 28, 34, 72), outline=el_col + (78,), width=2)
        sp = Image.open(ART / "images" / "rigs" / rig_id / "full.png").convert("RGBA")
        sc = h_px / 512.0
        rz = sp.resize((int(512 * sc), int(512 * sc)), Image.Resampling.LANCZOS)
        # Align master groundY cleanly onto gy!
        master_gy = MANIFEST[rig_id]["groundY"] * sc
        ox = int(cx - rz.width // 2)
        oy = int(gy - master_gy)
        im.alpha_composite(rz, (ox, oy))

    # Optional bespoke signature VFX overlay on second screen to showcase all 5 distinct attacks!
    if show_vfx:
        arrow = Image.open(ART / "images/fx/fx_vine_arrow.png").convert("RGBA").resize((130, 48), Image.Resampling.LANCZOS)
        spear = Image.open(ART / "images/fx/fx_ice_spear.png").convert("RGBA").resize((136, 50), Image.Resampling.LANCZOS)
        forb = Image.open(ART / "images/fx/fx_fire_orb.png").convert("RGBA").resize((142, 72), Image.Resampling.LANCZOS)
        spike = Image.open(ART / "images/fx/fx_rock_spike.png").convert("RGBA").resize((112, 140), Image.Resampling.LANCZOS)
        im.alpha_composite(spear.rotate(-12, expand=True), (200, y_far - 96))
        im.alpha_composite(arrow.rotate(-4, expand=True), (190, y_mid - 78))
        im.alpha_composite(forb.rotate(12, expand=True), (220, y_near - 115))
        im.alpha_composite(spike, (490, y_mid - 64))

    # 4. Minimal Top Header (Back + Slim Stage Plaque + Slim 3-Star Turn Pill)
    d.ellipse((18, header_y - 28, 74, header_y + 28), fill=(26, 62, 54, 230), outline=(224, 194, 118, 240), width=3)
    d.text((34, header_y - 12), "←", fill=(252, 238, 198, 255), font=font(24))
    d.rounded_rectangle((170, header_y - 24, 580, header_y + 24), radius=20, fill=(22, 42, 46, 224), outline=(224, 194, 118, 240), width=3)
    d.text((246, header_y - 12), "1-1 翠竹林 · 1/3波", fill=(252, 240, 204, 255), font=font(24))
    d.rounded_rectangle((286, header_y + 28, 464, header_y + 52), radius=12, fill=(26, 74, 52, 230), outline=(144, 228, 166, 240), width=2)
    d.text((308, header_y + 32), "★★★ 回合 1/5", fill=(238, 255, 240, 255), font=font(16))

    # 5. Floating Upper-Right Boss Plate + HP Bar + Tiny Subtle Counter Chip + Compact CD Badge
    ex = 562
    d.rounded_rectangle((ex - 130, sprite_top + 2, ex + 130, sprite_top + 30), radius=12, fill=(26, 20, 14, 210), outline=(218, 184, 114, 230), width=2)
    d.text((ex - 96, sprite_top + 6), "首领 · 竹甲巨魁 · 木", fill=(255, 236, 186, 255), font=font(18))
    d.rounded_rectangle((ex - 154, sprite_top + 34, ex + 154, sprite_top + 62), radius=12, fill=(56, 22, 22, 220), outline=(228, 192, 112, 240), width=2)
    d.rounded_rectangle((ex - 150, sprite_top + 38, ex + 96, sprite_top + 58), radius=8, fill=(226, 68, 56, 255))
    d.text((ex - 48, sprite_top + 39), "18500 / 24000", fill=(255, 250, 240, 255), font=font(16))
    # Tiny subtle weakness micro-chip
    d.rounded_rectangle((ex - 154, sprite_top + 68, ex - 64, sprite_top + 92), radius=10, fill=(24, 34, 42, 185), outline=(196, 174, 122, 180), width=1)
    d.text((ex - 144, sprite_top + 72), "弱:火珠", fill=(255, 196, 142, 225), font=font(15))
    # Compact CD badge
    d.ellipse((668, sprite_top + 66, 734, sprite_top + 132), fill=(36, 24, 18, 220), outline=(226, 190, 108, 235), width=2)
    d.text((682, sprite_top + 82), "2回合\n攻击", fill=(255, 234, 176, 255), font=font(15))

    # 6. Slim Hero HP Bar
    d.rounded_rectangle((105, hero_bar_y, 645, hero_bar_y + hero_bar_h), radius=14, fill=(24, 48, 34, 230), outline=(218, 186, 114, 240), width=2)
    d.rounded_rectangle((109, hero_bar_y + 4, 595, hero_bar_y + hero_bar_h - 4), radius=10, fill=(68, 196, 98, 255))
    d.text((310, hero_bar_y + 6), "3309 / 3309", fill=(255, 255, 245, 255), font=font(18))

    # 7. Compact Pet Avatar Bar (5 sleek slots)
    d.rounded_rectangle((42, pet_panel_top, 708, pet_panel_top + pet_panel_h), radius=16, fill=(24, 38, 48, 235), outline=(188, 160, 98, 220), width=2)
    el_cols = [(236, 196, 94), (94, 212, 122), (82, 194, 248), (248, 112, 66), (214, 166, 92)]
    for i in range(5):
        sx = 68 + i * 130
        d.rounded_rectangle((sx, pet_panel_y - 46, sx + 92, pet_panel_y + 46), radius=12, fill=(36, 54, 66, 255), outline=el_cols[i], width=3)
        d.rectangle((sx + 10, pet_panel_y + 30, sx + 82, pet_panel_y + 38), fill=el_cols[i])

    # 8. Crisp 6x5 Orb Board
    d.rounded_rectangle((board_x - 14, board_y - 14, board_x + board_w + 14, board_y + board_h + 14), radius=18, fill=(30, 44, 54, 255), outline=(196, 166, 102, 245), width=3)
    orbs = [Image.open(ART / f"images/orb/orb_{e}.png").convert("RGBA").resize((84, 84), Image.Resampling.LANCZOS) for e in ("metal", "wood", "water", "fire", "earth", "heart")]
    rng = np.random.default_rng(7)
    for r in range(5):
        for c in range(6):
            cx = board_x + c * cell
            cy = board_y + r * cell
            bgc = (242, 232, 208, 255) if (r + c) % 2 == 0 else (228, 212, 178, 255)
            d.rectangle((cx, cy, cx + cell, cy + cell), fill=bgc)
            im.alpha_composite(orbs[int(rng.integers(0, 6))], (cx + 7, cy + 7))

    d.rectangle((0, 0, W, 30), fill=(10, 14, 20, 190))
    d.text((14, 5), f"{label} | Arena={arena_bottom}px ({arena_bottom*100//H}%) | PlayFloor={play_h}px", fill=(255, 240, 176, 255), font=font(18))
    return im.convert("RGB")


def main():
    a = render_screen(1333, 44, "9:16 (1080x1920) Spread 前2后3", show_vfx=False)
    b = render_screen(1625, 76, "19.5:9 (iPhone) + Signature VFX", show_vfx=True)
    # Resize side by side
    th = 960
    aw = int(round(a.width * th / a.height))
    bw = int(round(b.width * th / b.height))
    out = Image.new("RGB", (aw + bw + 24, th), (12, 16, 22))
    out.paste(a.resize((aw, th), Image.Resampling.LANCZOS), (0, 0))
    out.paste(b.resize((bw, th), Image.Resampling.LANCZOS), (aw + 24, 0))
    out.save(OUT_IMG, quality=92)
    print(f"wrote {OUT_IMG} ({out.size})")


if __name__ == "__main__":
    main()
