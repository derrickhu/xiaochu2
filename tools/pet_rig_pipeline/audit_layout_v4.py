#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""像素级 1:1 校验 v4 全宽协调大格局（满屏棋盘 + 满屏宠物栏 + 顶部对称一体化血条 + 近景70%大地坪 + 超大灵宠与巨型Boss）。"""
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "unity" / "Assets" / "Resources" / "Art"
BG_CLOSEUP = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/stylea_closeup_wood_court_1796462440042.jpg")
MANIFEST = json.loads((ROOT / "tools" / "pet_rig_pipeline" / "rig_manifest.json").read_text(encoding="utf-8"))
OUT_IMG = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/rig_qa/layout_v4_audit_9x16_20x9.jpg")

FONT_PATH = "/System/Library/Fonts/PingFang.ttc"


def font(sz):
    for fp in ("/System/Library/Fonts/PingFang.ttc", "/System/Library/Fonts/STHeiti Medium.ttc"):
        if Path(fp).exists():
            try:
                return ImageFont.truetype(fp, sz)
            except Exception:
                pass
    return ImageFont.load_default()


def aspect_fill(im: Image.Image, tw: int, th: int, bias_y=0.45):
    sc = max(tw / im.width, th / im.height)
    nw, nh = int(round(im.width * sc)), int(round(im.height * sc))
    rz = im.resize((nw, nh), Image.Resampling.LANCZOS)
    ox = (nw - tw) // 2
    oy = int((nh - th) * bias_y)
    return rz.crop((ox, oy, ox + tw, oy + th))


def render_v4(logic_h: int, top_safe: int, label: str):
    W, H = 750, logic_h
    im = Image.new("RGBA", (W, H), (14, 24, 30, 255))
    d = ImageDraw.Draw(im)

    # ── 满屏全宽下半操作核心区 (732 / 750 = 97.6% 宽！) ──
    cell = 118
    board_w, board_h = 6 * cell, 5 * cell  # 708 x 590
    board_x = (W - board_w) // 2           # 21px
    frame_pad = 12
    bottom_off = 22 if H >= 1500 else 12
    board_y = H - board_h - bottom_off
    frame_top = board_y - frame_pad

    pet_panel_w = 732
    pet_size = 114 if H >= 1500 else 102
    pet_panel_h = pet_size + 14
    pet_gap = 14 if H >= 1500 else 10
    pet_panel_top = frame_top - pet_gap - pet_panel_h
    pet_panel_y = pet_panel_top + pet_panel_h // 2

    hero_bar_h = 30
    hero_bar_w = 716
    hero_bar_y = pet_panel_top - hero_bar_h + 2
    arena_bottom = hero_bar_y - 2

    # ── 顶部对称精简一体化 HUD（零偏置杂乱！） ──
    header_y = top_safe + 26
    boss_bar_y = header_y + 30
    stage_top = boss_bar_y + 34  # 下面全部都是纯净大战斗舞台！
    stage_h = arena_bottom - stage_top

    # 1. 近景 70% 大地坪青玉仙庭背景（铺满 0..arena_bottom，零大片空天！）
    bg = aspect_fill(Image.open(BG_CLOSEUP).convert("RGBA"), W, arena_bottom + 6, bias_y=0.45)
    im.paste(bg, (0, 0))

    # 2. 下半满屏暗青玉操控台底座 + 鎏金分隔线
    d.rectangle((0, arena_bottom, W, H), fill=(15, 25, 33, 255))
    d.rectangle((0, arena_bottom, W, arena_bottom + 4), fill=(224, 190, 114, 255))

    # 3. 放大版英雄级 5v1 分散对角「前2后3」站位（随 stage_h 饱满占满 85% 战区高度！）
    floor_bottom = arena_bottom - 14
    # Distribute 3 floor rows generously from just under balustrade (stage_top + stage_h*0.34) to floor_bottom
    y_far = int(stage_top + stage_h * 0.36)
    y_near = floor_bottom
    y_mid = (y_far + y_near) // 2

    # Heroic character scales proportional to stage_h!
    back_h = int(max(162, min(214, stage_h * 0.35)))
    front_h = int(max(176, min(230, stage_h * 0.38)))
    boss_h = int(max(296, min(382, stage_h * 0.62)))

    placements = [
        ("pet_water", 136, y_far,                    back_h,  (82, 206, 255)),
        ("pet_metal", 282, y_far + int((y_mid - y_far) * 0.52), front_h, (246, 208, 96)),
        ("pet_wood",  74,  y_mid + 6,                back_h,  (88, 224, 128)),
        ("pet_earth", 338, y_near - 18,              front_h, (224, 174, 92)),
        ("boss_main", 594, y_mid + int((y_near - y_mid) * 0.45), boss_h,  (238, 84, 72)),
        ("pet_fire",  146, y_near,                   back_h + 4, (255, 118, 66)),
    ]
    placements.sort(key=lambda p: p[2])

    for rig_id, cx, gy, h_px, el_col in placements:
        rw = int(h_px * 0.35)
        rh = int(h_px * 0.085)
        d.ellipse((cx - rw, gy - rh, cx + rw, gy + rh), fill=(12, 30, 34, 68), outline=el_col + (85,), width=2)
        sp = Image.open(ART / "images" / "rigs" / rig_id / "full.png").convert("RGBA")
        sc = h_px / 512.0
        rz = sp.resize((int(512 * sc), int(512 * sc)), Image.Resampling.LANCZOS)
        master_gy = MANIFEST[rig_id]["groundY"] * sc
        im.alpha_composite(rz, (int(cx - rz.width // 2), int(gy - master_gy)))

    # 4. 顶部对称一体化顶栏（左返回 + 中关名&波次&三星回合 + 右弱化克制微标）
    # Subtle top gradient scrim so HUD reads effortlessly
    scrim = Image.new("RGBA", (W, stage_top + 16), (0, 0, 0, 0))
    s_arr = np.zeros((stage_top + 16, W, 4), np.uint8)
    alpha_ramp = np.linspace(140, 0, stage_top + 16, dtype=np.float32)
    s_arr[:, :, 0] = 10; s_arr[:, :, 1] = 20; s_arr[:, :, 2] = 24
    s_arr[:, :, 3] = alpha_ramp[:, None].astype(np.uint8)
    im.alpha_composite(Image.fromarray(s_arr), (0, 0))

    d = ImageDraw.Draw(im)
    # Left back button
    d.ellipse((14, header_y - 22, 58, header_y + 22), fill=(22, 54, 48, 226), outline=(224, 194, 118, 235), width=2)
    d.text((27, header_y - 14), "←", fill=(252, 238, 198, 255), font=font(22))
    # Center unified Stage + Wave + 3-Star pill
    d.rounded_rectangle((112, header_y - 22, 638, header_y + 22), radius=20, fill=(18, 36, 42, 224), outline=(224, 194, 118, 235), width=2)
    d.text((152, header_y - 13), "1-1 翠竹林 · 1/3波    ★★★ 1/5", fill=(252, 240, 206, 255), font=font(20))
    # Right subtle weakness micro-badge (symmetrically balances Back button!)
    d.rounded_rectangle((654, header_y - 18, 736, header_y + 18), radius=14, fill=(22, 34, 42, 205), outline=(200, 174, 114, 195), width=2)
    d.text((666, header_y - 11), "弱:火", fill=(255, 204, 146, 235), font=font(16))

    # Row 2: Symmetric centered Enemy/Boss HP Bar + Integrated Name & Attack Countdown!
    d.rounded_rectangle((96, boss_bar_y, 654, boss_bar_y + 30), radius=14, fill=(44, 18, 18, 226), outline=(228, 192, 112, 240), width=2)
    d.rounded_rectangle((100, boss_bar_y + 4, 520, boss_bar_y + 26), radius=10, fill=(222, 64, 54, 255))
    d.text((116, boss_bar_y + 5), "首领·竹甲巨魁", fill=(255, 240, 196, 255), font=font(16))
    d.text((316, boss_bar_y + 5), "18500 / 24000", fill=(255, 255, 248, 255), font=font(16))
    # Right endcap compact attack CD tag integrated neatly on the right side of the bar!
    d.rounded_rectangle((566, boss_bar_y + 2, 652, boss_bar_y + 28), radius=12, fill=(58, 36, 18, 240), outline=(244, 204, 112, 245), width=2)
    d.text((578, boss_bar_y + 5), "2回合攻", fill=(255, 232, 152, 255), font=font(15))

    # 5. Full-width Hero HP Bar (716px!)
    hx0 = (W - hero_bar_w) // 2
    d.rounded_rectangle((hx0, hero_bar_y, hx0 + hero_bar_w, hero_bar_y + hero_bar_h), radius=14, fill=(22, 46, 32, 235), outline=(220, 188, 114, 240), width=2)
    d.rounded_rectangle((hx0 + 4, hero_bar_y + 4, hx0 + hero_bar_w - 40, hero_bar_y + hero_bar_h - 4), radius=10, fill=(66, 194, 96, 255))
    d.text((W // 2 - 54, hero_bar_y + 5), "3309 / 3309", fill=(255, 255, 248, 255), font=font(17))

    # 6. Full-width 5-Pet Skill Bar (732px edge-to-edge matching board!)
    px0 = (W - pet_panel_w) // 2
    d.rounded_rectangle((px0, pet_panel_top, px0 + pet_panel_w, pet_panel_top + pet_panel_h), radius=14, fill=(22, 36, 46, 240), outline=(196, 168, 102, 225), width=2)
    el_cols = [(236, 196, 94), (94, 212, 122), (82, 194, 248), (248, 112, 66), (214, 166, 92)]
    gap_p = (pet_panel_w - 28 - 5 * pet_size) // 4
    sx_start = px0 + 14
    for i in range(5):
        sx = sx_start + i * (pet_size + gap_p)
        d.rounded_rectangle((sx, pet_panel_y - pet_size // 2, sx + pet_size, pet_panel_y + pet_size // 2), radius=12, fill=(34, 52, 64, 255), outline=el_cols[i], width=3)
        d.rectangle((sx + 10, pet_panel_y + pet_size // 2 - 14, sx + pet_size - 10, pet_panel_y + pet_size // 2 - 6), fill=el_cols[i])

    # 7. Full-width 6x5 Orb Board (732px outer frame, 118px cells!)
    d.rounded_rectangle((board_x - frame_pad, board_y - frame_pad, board_x + board_w + frame_pad, board_y + board_h + frame_pad),
                        radius=16, fill=(28, 42, 52, 255), outline=(204, 174, 108, 245), width=3)
    orbs = [Image.open(ART / f"images/orb/orb_{e}.png").convert("RGBA").resize((104, 104), Image.Resampling.LANCZOS) for e in ("metal", "wood", "water", "fire", "earth", "heart")]
    rng = np.random.default_rng(7)
    for r in range(5):
        for c in range(6):
            cx = board_x + c * cell
            cy = board_y + r * cell
            bgc = (242, 232, 208, 255) if (r + c) % 2 == 0 else (228, 212, 178, 255)
            d.rectangle((cx, cy, cx + cell, cy + cell), fill=bgc)
            im.alpha_composite(orbs[int(rng.integers(0, 6))], (cx + 7, cy + 7))

    return im.convert("RGB")


def main():
    a = render_v4(1333, 28, "9:16")
    b = render_v4(1625, 68, "19.5:9")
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
