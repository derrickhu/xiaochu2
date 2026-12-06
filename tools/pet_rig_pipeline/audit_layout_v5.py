#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""像素级 1:1 校验 v5 分区对峙大格局：
- 左区：严格对齐的「前2后3」我方灵宠阵营区（前排两宠严格齐平 x=224，体型微收更精干，脚下青翠灵阵分区晕光）
- 中区：宽阔 210px+ 净空对决走廊（让弹道、箭雨、火球、冰矛、冲锋清晰可见、流畅可读！）
- 右区：独立敌方阵营区（x=616，脚下赤金敌阵光印，双方阵营边界一目了然！）
- 叠加真实提取的 20 张 AAA 手绘特效，验证日光青玉地面上的视觉冲击力！
"""
import json
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
ART = ROOT / "unity" / "Assets" / "Resources" / "Art"
BG_PATH = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"
MANIFEST = json.loads((ROOT / "tools" / "pet_rig_pipeline" / "rig_manifest.json").read_text(encoding="utf-8"))
OUT_IMG = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/rig_qa/layout_v5_zoned_audit.jpg")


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


def draw_soft_zone(im: Image.Image, cx, cy, rx, ry, rgb, max_alpha):
    w, h = im.size
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    d2 = ((xx - cx) / max(1.0, rx)) ** 2 + ((yy - cy) / max(1.0, ry)) ** 2
    a = np.exp(-d2 * 1.6) * max_alpha
    # Add crisp subtle rim ring at d=0.92
    r = np.sqrt(d2)
    rim = np.exp(-((r - 0.92) / 0.045) ** 2) * (max_alpha * 1.45)
    alpha = np.clip(a + rim, 0, 1)[..., None]
    base = np.asarray(im, np.float32)
    col = np.array(rgb, np.float32)[None, None, :]
    out = base[:, :, :3] * (1.0 - alpha) + col * alpha
    base[:, :, :3] = np.clip(out, 0, 255)
    im.paste(Image.fromarray(base.astype(np.uint8)), (0, 0))


def render_v5(logic_h: int, top_safe: int, show_vfx=False):
    W, H = 750, logic_h
    im = Image.new("RGBA", (W, H), (14, 24, 30, 255))

    cell = 118
    board_w, board_h = 6 * cell, 5 * cell
    board_x = (W - board_w) // 2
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

    header_y = top_safe + 26
    boss_bar_y = header_y + 30
    stage_top = boss_bar_y + 34
    stage_h = arena_bottom - stage_top

    # 1. Close-up 70%-floor Style A arena
    bg = aspect_fill(Image.open(BG_PATH).convert("RGBA"), W, arena_bottom + 6, bias_y=0.45)
    im.paste(bg, (0, 0))

    # 2. Territory Zoning Floor Seals: Left Jade-Cyan Ally Zone vs Open Center Lane vs Right Crimson-Gold Enemy Zone!
    floor_bottom = arena_bottom - 14
    y_far = int(stage_top + stage_h * 0.35)
    y_near = floor_bottom
    y_mid = (y_far + y_near) // 2

    draw_soft_zone(im, cx=152, cy=y_mid + 24, rx=138, ry=int((y_near - y_far) * 0.62), rgb=(72, 224, 178), max_alpha=0.18)
    draw_soft_zone(im, cx=616, cy=y_mid + 26, rx=116, ry=int((y_near - y_far) * 0.56), rgb=(238, 86, 66), max_alpha=0.20)

    d = ImageDraw.Draw(im)
    # Center faint battlefield boundary line (optional visual rhythm — very subtle jade/gold fade!)
    d.rectangle((0, arena_bottom, W, H), fill=(15, 25, 33, 255))
    d.rectangle((0, arena_bottom, W, arena_bottom + 4), fill=(224, 190, 114, 255))

    # 3. Strictly Aligned Left Zone 前2后3 (Front aligned at x=224! Back at x=88/68/92!) + Right Enemy at x=618!
    # Pets slightly trimmer (-16% vs v4) so both territories & the 220px center dueling corridor read unmistakably!
    back_h = int(max(134, min(176, stage_h * 0.285)))
    front_h = int(max(146, min(192, stage_h * 0.312)))
    boss_h = int(max(264, min(338, stage_h * 0.55)))

    y_front_top = int(y_far + (y_mid - y_far) * 0.42)
    y_front_bot = int(y_mid + (y_near - y_mid) * 0.62)

    placements = [
        ("pet_water", 92,  y_far,       back_h,  (82, 206, 255)),
        ("pet_metal", 224, y_front_top, front_h, (246, 208, 96)),
        ("pet_wood",  68,  y_mid + 4,   back_h,  (88, 224, 128)),
        ("pet_earth", 224, y_front_bot, front_h, (224, 174, 92)),
        ("boss_main", 618, y_mid + 34,  boss_h,  (238, 84, 72)),
        ("pet_fire",  94,  y_near,      back_h + 4, (255, 118, 66)),
    ]
    placements.sort(key=lambda p: p[2])

    for rig_id, cx, gy, h_px, el_col in placements:
        rw = int(h_px * 0.34)
        rh = int(h_px * 0.085)
        d.ellipse((cx - rw, gy - rh, cx + rw, gy + rh), fill=(10, 26, 30, 62), outline=el_col + (115,), width=2)
        sp = Image.open(ART / "images" / "rigs" / rig_id / "full.png").convert("RGBA")
        sc = h_px / 512.0
        rz = sp.resize((int(512 * sc), int(512 * sc)), Image.Resampling.LANCZOS)
        master_gy = MANIFEST[rig_id]["groundY"] * sc
        im.alpha_composite(rz, (int(cx - rz.width // 2), int(gy - master_gy)))

    # Showcase AAA Painterly VFX flying across the wide-open 220px center corridor!
    if show_vfx:
        arrow = Image.open(ART / "images/fx/fx_aaa_wood_arrow.png").convert("RGBA").resize((190, 62), Image.Resampling.LANCZOS)
        spear = Image.open(ART / "images/fx/fx_aaa_water_spear.png").convert("RGBA").resize((200, 68), Image.Resampling.LANCZOS)
        forb = Image.open(ART / "images/fx/fx_aaa_fire_orb.png").convert("RGBA").resize((195, 96), Image.Resampling.LANCZOS)
        burst = Image.open(ART / "images/fx/fx_aaa_fire_burst.png").convert("RGBA").resize((220, 220), Image.Resampling.LANCZOS)
        im.alpha_composite(spear.rotate(-6, expand=True), (288, y_far - 58))
        im.alpha_composite(arrow.rotate(-2, expand=True), (308, y_mid - 50))
        im.alpha_composite(forb.rotate(10, expand=True), (280, y_near - 135))
        im.alpha_composite(burst, (508, y_mid - 140))

    # 4. Top symmetric HUD + scrim
    s_arr = np.zeros((stage_top + 16, W, 4), np.uint8)
    s_arr[:, :, 0] = 10; s_arr[:, :, 1] = 20; s_arr[:, :, 2] = 24
    s_arr[:, :, 3] = np.linspace(140, 0, stage_top + 16, dtype=np.float32)[:, None].astype(np.uint8)
    im.alpha_composite(Image.fromarray(s_arr), (0, 0))
    d = ImageDraw.Draw(im)

    d.ellipse((14, header_y - 22, 58, header_y + 22), fill=(22, 54, 48, 226), outline=(224, 194, 118, 235), width=2)
    d.text((27, header_y - 14), "←", fill=(252, 238, 198, 255), font=font(22))
    d.rounded_rectangle((112, header_y - 22, 638, header_y + 22), radius=20, fill=(18, 36, 42, 224), outline=(224, 194, 118, 235), width=2)
    d.text((152, header_y - 13), "1-1 翠竹林 · 1/3波    ★★★ 1/5", fill=(252, 240, 206, 255), font=font(20))
    d.rounded_rectangle((654, header_y - 18, 736, header_y + 18), radius=14, fill=(22, 34, 42, 205), outline=(200, 174, 114, 195), width=2)
    d.text((666, header_y - 11), "弱:火", fill=(255, 204, 146, 235), font=font(16))

    d.rounded_rectangle((96, boss_bar_y, 654, boss_bar_y + 30), radius=14, fill=(44, 18, 18, 226), outline=(228, 192, 112, 240), width=2)
    d.rounded_rectangle((100, boss_bar_y + 4, 520, boss_bar_y + 26), radius=10, fill=(222, 64, 54, 255))
    d.text((116, boss_bar_y + 5), "首领·竹甲巨魁", fill=(255, 240, 196, 255), font=font(16))
    d.text((316, boss_bar_y + 5), "18500 / 24000", fill=(255, 255, 248, 255), font=font(16))
    d.rounded_rectangle((566, boss_bar_y + 2, 652, boss_bar_y + 28), radius=12, fill=(58, 36, 18, 240), outline=(244, 204, 112, 245), width=2)
    d.text((578, boss_bar_y + 5), "2回合攻", fill=(255, 232, 152, 255), font=font(15))

    # 5. Full-width lower deck
    hx0 = (W - hero_bar_w) // 2
    d.rounded_rectangle((hx0, hero_bar_y, hx0 + hero_bar_w, hero_bar_y + hero_bar_h), radius=14, fill=(22, 46, 32, 235), outline=(220, 188, 114, 240), width=2)
    d.rounded_rectangle((hx0 + 4, hero_bar_y + 4, hx0 + hero_bar_w - 40, hero_bar_y + hero_bar_h - 4), radius=10, fill=(66, 194, 96, 255))
    d.text((W // 2 - 54, hero_bar_y + 5), "3309 / 3309", fill=(255, 255, 248, 255), font=font(17))

    px0 = (W - pet_panel_w) // 2
    d.rounded_rectangle((px0, pet_panel_top, px0 + pet_panel_w, pet_panel_top + pet_panel_h), radius=14, fill=(22, 36, 46, 240), outline=(196, 168, 102, 225), width=2)
    el_cols = [(236, 196, 94), (94, 212, 122), (82, 194, 248), (248, 112, 66), (214, 166, 92)]
    gap_p = (pet_panel_w - 28 - 5 * pet_size) // 4
    sx_start = px0 + 14
    for i in range(5):
        sx = sx_start + i * (pet_size + gap_p)
        d.rounded_rectangle((sx, pet_panel_y - pet_size // 2, sx + pet_size, pet_panel_y + pet_size // 2), radius=12, fill=(34, 52, 64, 255), outline=el_cols[i], width=3)
        d.rectangle((sx + 10, pet_panel_y + pet_size // 2 - 14, sx + pet_size - 10, pet_panel_y + pet_size // 2 - 6), fill=el_cols[i])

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
    a = render_v5(1333, 28, show_vfx=False)
    b = render_v5(1625, 68, show_vfx=True)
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
