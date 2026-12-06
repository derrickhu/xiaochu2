#!/usr/bin/env python3
"""
4× 超采 SDF 矢量渲染 v2.0：《灵宠消消塔》旗舰「四风格珍宝阁 / 霓裳华阁 / 品质碎片卡 / 统一雕金按钮」美术套件。
严格规范：
  - 外缘零冗余透明留白（仅 2px 抗锯齿缓冲），确保 Unity UI 子节点边距与视觉边框 0.0px 严丝合缝对齐；
  - 统一圆润雕金圆角胶囊按钮轮廓（gold / jade / ad / slate 四色同型），彻底消灭「方框按钮与圆胶囊混排」廉价感；
  - 专属「看广告」立体琉璃播放徽章图标（shop_icon_play.png），取代生硬文本符号 ▶；
  - 碎片卡 100% 对齐十连抽卡（render_gacha_rarity_cards.py）宝石级四阶光束品质卡（UR 鎏金 / SSR 紫霞 / SR 蔚蓝 / R 翠玉）。
"""
import math
import os
import numpy as np
from PIL import Image

OUT_DIR = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
    "unity/Assets/Resources/Art/images/ui/shop",
)
SS = 4


def rgb(hex_str: str):
    h = hex_str.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def sdf_rrect(x, y, cx, cy, hw, hh, r):
    px = np.abs(x - cx) - (hw - r)
    py = np.abs(y - cy) - (hh - r)
    out = np.sqrt(np.maximum(px, 0.0) ** 2 + np.maximum(py, 0.0) ** 2)
    inn = np.minimum(np.maximum(px, py), 0.0)
    return out + inn - r


def sdf_diamond(x, y, cx, cy, rx, ry):
    return (np.abs(x - cx) / (rx + 1e-6) + np.abs(y - cy) / (ry + 1e-6) - 1.0) * min(rx, ry)


def sdf_circle(x, y, cx, cy, r):
    return np.sqrt((x - cx) ** 2 + (y - cy) ** 2) - r


def sdf_ellipse(x, y, cx, cy, rx, ry):
    nx = (x - cx) / (rx + 1e-6)
    ny = (y - cy) / (ry + 1e-6)
    return (np.sqrt(nx * nx + ny * ny) - 1.0) * min(rx, ry)


def sdf_triangle_right(x, y, cx, cy, r):
    """Equilateral right-pointing rounded play triangle."""
    p0 = (cx - r * 0.58, cy - r * 0.86)
    p1 = (cx - r * 0.58, cy + r * 0.86)
    p2 = (cx + r * 0.96, cy)

    def edge_dist(ax, ay, bx, by):
        ex, ey = bx - ax, by - ay
        wx, wy = x - ax, y - ay
        proj = np.clip((wx * ex + wy * ey) / (ex * ex + ey * ey + 1e-6), 0.0, 1.0)
        dx, dy = wx - ex * proj, wy - ey * proj
        return np.sqrt(dx * dx + dy * dy), wx * ey - wy * ex

    d0, s0 = edge_dist(*p0, *p1)
    d1, s1 = edge_dist(*p1, *p2)
    d2, s2 = edge_dist(*p2, *p0)
    d = np.minimum(np.minimum(d0, d1), d2)
    inside = ((s0 <= 0) & (s1 <= 0) & (s2 <= 0)) | ((s0 >= 0) & (s1 >= 0) & (s2 >= 0))
    return np.where(inside, -d, d)


def blend(dst, col, alpha):
    a = np.clip(alpha, 0.0, 1.0)[..., None]
    out_a = a + dst[..., 3:4] * (1.0 - a)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (col * a + dst[..., :3] * dst[..., 3:4] * (1.0 - a)) / safe_a
    dst[..., :3] = out_rgb
    dst[..., 3:4] = out_a
    return dst


def save_img(buf, name, target_w, target_h):
    rgba = np.clip(buf, 0, 255).astype(np.uint8)
    rgba[..., 3] = np.clip(buf[..., 3] * 255.0, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, "RGBA").resize((target_w, target_h), Image.Resampling.LANCZOS)
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, name)
    img.save(path, optimize=True)
    print(f"  [OK] {name} ({target_w}x{target_h}, {os.path.getsize(path) // 1024}KB)")


def make_theme_frame(style: str):
    """4 套奢华丝绒鎏金 9-Slice 主题卡框（260x260，border=52，外缘仅 2px 抗锯齿，零凸起断角）"""
    bw, bh = 260, 260
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    palettes = {
        "crimson": dict(
            bg_top=rgb("5E1620"), bg_mid=rgb("3B0B14"), bg_bot=rgb("22050B"),
            glow=rgb("FF9642"), stroke=rgb("1A0407"),
            rim_hi=rgb("FFF2BA"), rim_mid=rgb("E8AA3C"), rim_lo=rgb("8B4C12"),
            inner_hl=rgb("F6C86C"), radius=28,
        ),
        "moon": dict(
            bg_top=rgb("1D3562"), bg_mid=rgb("122244"), bg_bot=rgb("091228"),
            glow=rgb("6EC6FF"), stroke=rgb("060C1C"),
            rim_hi=rgb("F2FAFF"), rim_mid=rgb("88BCEE"), rim_lo=rgb("375E94"),
            inner_hl=rgb("B0E2FF"), radius=28,
        ),
        "jade": dict(
            bg_top=rgb("184D4A"), bg_mid=rgb("103638"), bg_bot=rgb("092024"),
            glow=rgb("64ECC6"), stroke=rgb("051518"),
            rim_hi=rgb("FFF4CE"), rim_mid=rgb("6ED2B6"), rim_lo=rgb("267567"),
            inner_hl=rgb("B8F5DE"), radius=28,
        ),
        "inkgold": dict(
            bg_top=rgb("222430"), bg_mid=rgb("151722"), bg_bot=rgb("0A0B11"),
            glow=rgb("FFD264"), stroke=rgb("040508"),
            rim_hi=rgb("FFF6CC"), rim_mid=rgb("E4B242"), rim_lo=rgb("7B5212"),
            inner_hl=rgb("F8D476"), radius=28,
        ),
    }
    p = palettes[style]

    # Exact outer boundary (only 2px AA padding -> 100% crisp grid alignment!)
    hw, hh = (bw * 0.5 - 2.5) * SS, (bh * 0.5 - 2.5) * SS
    r = p["radius"] * SS
    d_outer = sdf_rrect(x, y, cx, cy, hw, hh, r)

    # Dark hairline contour
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_outer))

    # Brushed 3-stop metallic gold/silver bezel (4.5px crisp rim)
    d_bezel = sdf_rrect(x, y, cx, cy, hw - 2.0 * SS, hh - 2.0 * SS, r - 2.0 * SS)
    bt = np.clip((y / h) * 1.15 - 0.05, 0.0, 1.0)[..., None]
    bezel_col = np.where(
        bt < 0.42,
        p["rim_hi"] * (1.0 - bt / 0.42) + p["rim_mid"] * (bt / 0.42),
        p["rim_mid"] * (1.0 - (bt - 0.42) / 0.58) + p["rim_lo"] * ((bt - 0.42) / 0.58),
    )
    # Specular metallic glints on top edge
    top_glint = np.exp(-((y - 4 * SS) / (5 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.38)) ** 2)
    bezel_col = bezel_col + (rgb("FFFFFF") - bezel_col) * (top_glint[..., None] * 0.42)
    blend(buf, bezel_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_bezel))

    # Deep recessed inner bevel groove
    d_groove = sdf_rrect(x, y, cx, cy, hw - 6.8 * SS, hh - 6.8 * SS, r - 6.2 * SS)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_groove))

    # Silk-lacquer velvet body with subtle radial dome + bottom depth vignette
    d_body = sdf_rrect(x, y, cx, cy, hw - 8.6 * SS, hh - 8.6 * SS, r - 7.8 * SS)
    a_body = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_body)
    body_col = np.where(
        t[..., None] < 0.48,
        p["bg_top"] * (1.0 - t[..., None] / 0.48) + p["bg_mid"] * (t[..., None] / 0.48),
        p["bg_mid"] * (1.0 - (t[..., None] - 0.48) / 0.52) + p["bg_bot"] * ((t[..., None] - 0.48) / 0.52),
    )
    dome = np.exp(-(((x - cx) / (w * 0.48)) ** 2 + ((y - h * 0.14) / (h * 0.28)) ** 2))
    body_col = body_col + (p["glow"] - body_col) * (dome[..., None] * 0.16)
    # Soft top inner glass highlight edge (3px soft sheen)
    inner_top = np.exp(-((y - 12 * SS) / (6 * SS)) ** 2) * (1.0 - smoothstep(0.0, 2 * SS, d_body))
    body_col = body_col + (p["inner_hl"] - body_col) * (inner_top[..., None] * 0.24)
    blend(buf, body_col, a_body)

    # Subtle inner metallic filigree hairline (inset 12.5px -> clean framing without ever crowding content!)
    d_fil = sdf_rrect(x, y, cx, cy, hw - 13.5 * SS, hh - 13.5 * SS, r - 12.0 * SS)
    a_fil = (1.0 - smoothstep(0.0, 1.3 * SS, np.abs(d_fil))) * 0.42
    blend(buf, p["inner_hl"], a_fil)

    # Subtle tiny corner star-studs strictly ON the gold rim (never protruding inward!)
    for kx, ky in ((14 * SS, 14 * SS), (w - 14 * SS, 14 * SS), (14 * SS, h - 14 * SS), (w - 14 * SS, h - 14 * SS)):
        ds = sdf_diamond(x, y, kx, ky, 4.4 * SS, 4.4 * SS)
        blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.5 * SS, 0.7 * SS, ds)) * 0.85)

    save_img(buf, f"shop_frame_{style}.png", bw, bh)


def make_unified_cta_button(variant: str):
    """4 色 100% 统一轮廓的顶级琉璃雕金胶囊按钮（280x92, border=42,22,42,22）"""
    bw, bh = 280, 92
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "gold": dict(
            stroke=rgb("3A1A04"), rim_hi=rgb("FFF7C8"), rim_lo=rgb("B86E10"),
            top=rgb("FFD868"), mid=rgb("F2A826"), bot=rgb("C87410"),
            gloss=rgb("FFFCE4"),
        ),
        "jade": dict(
            stroke=rgb("072622"), rim_hi=rgb("D4FFF0"), rim_lo=rgb("1A7A68"),
            top=rgb("46D6A8"), mid=rgb("1FA884"), bot=rgb("12735E"),
            gloss=rgb("D8FFF4"),
        ),
        "ad": dict(
            stroke=rgb("141E46"), rim_hi=rgb("E8F4FF"), rim_lo=rgb("3B6AC4"),
            top=rgb("5EA8FF"), mid=rgb("3678EA"), bot=rgb("224EB8"),
            gloss=rgb("E6F6FF"),
        ),
        "slate": dict(
            stroke=rgb("0A101A"), rim_hi=rgb("B0C4DE"), rim_lo=rgb("36465E"),
            top=rgb("485870"), mid=rgb("334156"), bot=rgb("222C3C"),
            gloss=rgb("D0E0F4"),
        ),
    }
    p = specs[variant]

    hw, hh = (bw * 0.5 - 2.0) * SS, (bh * 0.5 - 2.5) * SS
    r = hh * 0.88  # Sculpted luxury stadium pill!

    # Crisp bottom bevel lip (3D thickness!)
    d_lip = sdf_rrect(x, y, cx, cy + 2.2 * SS, hw, hh, r)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_lip))

    # Metallic outer rim
    d_rim = sdf_rrect(x, y, cx, cy - 0.5 * SS, hw - 1.8 * SS, hh - 1.8 * SS, r - 1.6 * SS)
    rim_col = p["rim_hi"] * (1.0 - t[..., None]) + p["rim_lo"] * t[..., None]
    blend(buf, rim_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))

    # Glossy inner jewel body
    d_in = sdf_rrect(x, y, cx, cy - 0.5 * SS, hw - 5.2 * SS, hh - 5.2 * SS, r - 4.8 * SS)
    a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
    body_col = np.where(
        t[..., None] < 0.48,
        p["top"] * (1.0 - t[..., None] / 0.48) + p["mid"] * (t[..., None] / 0.48),
        p["mid"] * (1.0 - (t[..., None] - 0.48) / 0.52) + p["bot"] * ((t[..., None] - 0.48) / 0.52),
    )
    # Soft top specular pill gloss (upper 42% curved glass reflection)
    d_gloss = sdf_rrect(x, y, cx, cy - hh * 0.40, hw - 12 * SS, hh * 0.36, hh * 0.34)
    a_gloss = (1.0 - smoothstep(-1.0 * SS, 2.5 * SS, d_gloss)) * a_in * 0.34
    body_col = body_col + (p["gloss"] - body_col) * a_gloss[..., None]
    # Subtle bottom rim bounce light
    bot_bounce = np.exp(-((y - (cy + hh * 0.72)) / (5 * SS)) ** 2) * a_in * 0.22
    body_col = body_col + (p["rim_hi"] - body_col) * bot_bounce[..., None]
    blend(buf, body_col, a_in)

    save_img(buf, f"shop_btn_{variant}.png", bw, bh)


def make_play_gem_icon():
    """专属立体琉璃「激励视频播放」徽章图标（96x96），取代廉价文本 ▶"""
    bw, bh = 96, 96
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    # Outer soft shadow
    blend(buf, rgb("061028"), (1.0 - smoothstep(-2 * SS, 6 * SS, sdf_circle(x, y, cx, cy + 2 * SS, 41 * SS))) * 0.45)
    # Gold medallion rim
    d_out = sdf_circle(x, y, cx, cy, 40 * SS)
    blend(buf, rgb("1E1004"), 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))
    d_rim = sdf_circle(x, y, cx, cy, 38 * SS)
    rim_c = rgb("FFF8CE") * (1.0 - t[..., None]) + rgb("E2A42C") * t[..., None]
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))

    # Deep crystal sapphire core
    d_core = sdf_circle(x, y, cx, cy, 32.5 * SS)
    core_c = rgb("2864D8") * (1.0 - t[..., None]) + rgb("102E78") * t[..., None]
    gloss = np.exp(-(((x - cx) / (20 * SS)) ** 2 + ((y - (cy - 14 * SS)) / (12 * SS)) ** 2))
    core_c = core_c + (rgb("C8ECFF") - core_c) * (gloss[..., None] * 0.45)
    blend(buf, core_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_core))

    # Crisp rounded bright cream-gold play triangle
    d_tri = sdf_triangle_right(x, y, cx + 2.5 * SS, cy, 17 * SS) - 2.6 * SS
    blend(buf, rgb("0A1A44"), (1.0 - smoothstep(-0.7 * SS, 1.0 * SS, d_tri - 2.0 * SS)) * 0.65)
    tri_c = rgb("FFFFFF") * (1.0 - t[..., None]) + rgb("FFF0B2") * t[..., None]
    blend(buf, tri_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_tri))

    save_img(buf, "shop_icon_play.png", bw, bh)


def make_theme_header(style: str):
    """4 套主题雕花顶部双折耳牌匾（540x112）"""
    bw, bh = 540, 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "crimson": (rgb("781A22"), rgb("3D0A10"), rgb("FFF2B2"), rgb("C88424"), rgb("26060A"), rgb("EA4C38")),
        "moon":    (rgb("203C6E"), rgb("0E1B38"), rgb("EFF8FF"), rgb("78ACE0"), rgb("081024"), rgb("72DCF6")),
        "jade":    (rgb("1E625C"), rgb("0E3436"), rgb("FFF4C8"), rgb("68CEB4"), rgb("081E22"), rgb("F29EA8")),
        "inkgold": (rgb("262834"), rgb("0C0D14"), rgb("FFF6C2"), rgb("D49D2E"), rgb("040508"), rgb("EA4432")),
    }
    bg_t, bg_b, rim_hi, rim_lo, stroke, jewel = specs[style]

    for side in (-1, 1):
        wx = cx + side * 214 * SS
        d_wing = sdf_rrect(x, y, wx, cy + 5 * SS, 50 * SS, 26 * SS, 6 * SS)
        notch = (side * (x - (wx + side * 48 * SS)) + np.abs(y - (cy + 5 * SS)) * 1.15)
        a_wing = (1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_wing)) * smoothstep(-0.8 * SS, 0.8 * SS, -notch + 14 * SS)
        blend(buf, stroke, a_wing * 0.96)
        d_wing_in = sdf_rrect(x, y, wx, cy + 5 * SS, 45 * SS, 21 * SS, 4 * SS)
        a_win = (1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_wing_in)) * smoothstep(-0.8 * SS, 0.8 * SS, -notch + 18 * SS)
        blend(buf, bg_b * 0.88 + rim_lo * 0.12, a_win)

    d_sh = sdf_rrect(x, y, cx, cy + 5 * SS, 198 * SS, 42 * SS, 18 * SS)
    blend(buf, rgb("04080C"), (1.0 - smoothstep(-2 * SS, 8 * SS, d_sh)) * 0.45)

    d_pl = sdf_rrect(x, y, cx, cy, 196 * SS, 41 * SS, 18 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_pl - 2.6 * SS))
    rim_col = rim_hi * (1.0 - t[..., None]) + rim_lo * t[..., None]
    blend(buf, rim_col, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_pl))

    d_in = sdf_rrect(x, y, cx, cy, 189 * SS, 34 * SS, 13 * SS)
    body_col = bg_t * (1.0 - t[..., None]) + bg_b * t[..., None]
    blend(buf, body_col, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_in))

    d_hl = sdf_rrect(x, y, cx, cy, 183 * SS, 28 * SS, 10 * SS)
    blend(buf, rim_hi, (1.0 - smoothstep(0.0, 1.4 * SS, np.abs(d_hl))) * 0.55)

    for side in (-1, 1):
        dx = cx + side * 194 * SS
        d_d = sdf_diamond(x, y, dx, cy, 14 * SS, 14 * SS)
        blend(buf, stroke, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_d - 2 * SS))
        blend(buf, rim_hi, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_d))
        d_di = sdf_diamond(x, y, dx, cy, 8 * SS, 8 * SS)
        blend(buf, jewel, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_di))

    d_top = sdf_diamond(x, y, cx, cy - 40 * SS, 12 * SS, 10 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_top - 1.8 * SS))
    blend(buf, rim_hi, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_top))
    d_topi = sdf_diamond(x, y, cx, cy - 40 * SS, 6 * SS, 5 * SS)
    blend(buf, jewel, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_topi))

    save_img(buf, f"shop_hdr_{style}.png", bw, bh)


def make_radiant_shard_card(tier: str):
    """
    4 阶宝石级光束品质碎片卡（320x420）—— 100% 统一十连抽卡品质色语言！
    UR 耀金太阳光束 / SSR 紫霞圣光 / SR 蔚蓝星辉 / R 翠玉清辉 + 底部深邃天鹅绒名牌带
    """
    bw, bh = 320, 420
    ss = 2
    w, h = bw * ss, bh * ss
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    buf = np.zeros((h, w, 4), dtype=np.float32)

    tiers = {
        "r": dict(
            bg_edge=rgb("0D261C"), bg_mid=rgb("1D6445"), bg_glow=rgb("5EE09A"),
            rim_hi=rgb("C8FDE0"), rim_mid=rgb("48CA7E"), rim_lo=rgb("1B6640"),
            bot_strip=rgb("091A14"), rays=0,
        ),
        "sr": dict(
            bg_edge=rgb("0A1D3D"), bg_mid=rgb("1C5EB0"), bg_glow=rgb("6EC4FF"),
            rim_hi=rgb("D8F0FF"), rim_mid=rgb("44A4FF"), rim_lo=rgb("1A4B96"),
            bot_strip=rgb("08142B"), rays=12,
        ),
        "ssr": dict(
            bg_edge=rgb("220B42"), bg_mid=rgb("6D28B8"), bg_glow=rgb("DF96FF"),
            rim_hi=rgb("F8D4FF"), rim_mid=rgb("BA6CFF"), rim_lo=rgb("541E94"),
            bot_strip=rgb("16082C"), rays=16,
        ),
        "ur": dict(
            bg_edge=rgb("3A1A05"), bg_mid=rgb("B8580E"), bg_glow=rgb("FFE268"),
            rim_hi=rgb("FFF9D0"), rim_mid=rgb("FFA21E"), rim_lo=rgb("8C3D08"),
            bot_strip=rgb("241004"), rays=22,
        ),
    }
    p = tiers[tier]

    hw, hh = (bw * 0.5 - 2.5) * ss, (bh * 0.5 - 2.5) * ss
    r = 24 * ss
    d_out = sdf_rrect(x, y, cx, cy, hw, hh, r)
    blend(buf, rgb("06080E"), 1.0 - smoothstep(-0.8 * ss, 0.8 * ss, d_out))

    # Brushed metallic rarity bezel
    d_rim = sdf_rrect(x, y, cx, cy, hw - 2.2 * ss, hh - 2.2 * ss, r - 2.0 * ss)
    bt = (y / h)[..., None]
    rim_c = np.where(
        bt < 0.45,
        p["rim_hi"] * (1.0 - bt / 0.45) + p["rim_mid"] * (bt / 0.45),
        p["rim_mid"] * (1.0 - (bt - 0.45) / 0.55) + p["rim_lo"] * ((bt - 0.45) / 0.55),
    )
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * ss, 0.7 * ss, d_rim))

    # Inner jewel radial sunburst field (focal center in upper portrait zone y=0.34*h)
    d_in = sdf_rrect(x, y, cx, cy, hw - 6.8 * ss, hh - 6.8 * ss, r - 6.0 * ss)
    a_in = 1.0 - smoothstep(-0.7 * ss, 0.7 * ss, d_in)
    fx, fy = cx, h * 0.34
    dx, dy = (x - fx) / (w * 0.62), (y - fy) / (h * 0.44)
    rad = np.sqrt(dx * dx + dy * dy)
    # 3-stop jewel radial gradient
    bg = np.where(
        rad[..., None] < 0.55,
        p["bg_glow"] * (1.0 - rad[..., None] / 0.55) + p["bg_mid"] * (rad[..., None] / 0.55),
        p["bg_mid"] * np.clip(1.0 - (rad[..., None] - 0.55) / 0.65, 0.0, 1.0)
        + p["bg_edge"] * np.clip((rad[..., None] - 0.55) / 0.65, 0.0, 1.0),
    )
    # Radiant sunburst rays for SR / SSR / UR
    if p["rays"] > 0:
        ang = np.arctan2(y - fy, x - fx)
        ray_wave = (np.sin(ang * p["rays"]) * 0.5 + 0.5) ** 2.6
        ray_fall = np.exp(-rad * 1.45) * (1.0 - smoothstep(0.0, 0.14, rad) * 0.3)
        strength = 0.34 if tier == "ur" else (0.26 if tier == "ssr" else 0.18)
        bg = bg + (p["rim_hi"] - bg) * (ray_wave * ray_fall * strength)[..., None]

    # Bottom rich velvet nameplate band (bottom 40% smoothly darkened for ultra-crisp name + price button!)
    band_t = smoothstep(h * 0.54, h * 0.65, y)[..., None]
    bg = bg * (1.0 - band_t * 0.84) + p["bot_strip"] * (band_t * 0.84)
    blend(buf, bg, a_in)

    # Crisp divider shimmer line at nameplate horizon (y = 0.59 * h)
    div_a = np.exp(-((y - h * 0.59) / (1.8 * ss)) ** 2) * np.exp(-((x - cx) / (w * 0.42)) ** 2) * a_in * 0.72
    blend(buf, p["rim_hi"], div_a)

    # Top subtle inner jewel sparkle halo
    d_hl = sdf_rrect(x, y, cx, cy, hw - 10.5 * ss, hh - 10.5 * ss, r - 9.5 * ss)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(0.0, 1.2 * ss, np.abs(d_hl))) * 0.35)

    save_img(buf, f"shop_shard_{tier}.png", bw, bh)


def make_value_tag(kind: str):
    """4 类精致雕金价值角标（200x54, border=24,14,24,14）"""
    bw, bh = 200, 54
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "hot":   (rgb("EE3E2C"), rgb("9C1414"), rgb("FFE896"), rgb("3A0606")),
        "new":   (rgb("22B888"), rgb("0E6854"), rgb("E0FFF4"), rgb("062A22")),
        "value": (rgb("884CE8"), rgb("461C94"), rgb("ECD6FF"), rgb("1A083A")),
        "limit": (rgb("E8A428"), rgb("8E500A"), rgb("FFF4BC"), rgb("2A1404")),
    }
    c_top, c_bot, rim, stroke = specs[kind]

    d = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 2) * SS, (bh * 0.5 - 2) * SS, 22 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d))
    d_r = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 3.6) * SS, (bh * 0.5 - 3.6) * SS, 20.5 * SS)
    blend(buf, rim, 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_r))
    d_in = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 6.2) * SS, (bh * 0.5 - 6.2) * SS, 18 * SS)
    a_in = 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_in)
    fill = c_top * (1.0 - t[..., None]) + c_bot * t[..., None]
    gl = np.exp(-((y - 12 * SS) / (8 * SS)) ** 2) * a_in * 0.25
    fill = fill + (rgb("FFFFFF") - fill) * gl[..., None]
    blend(buf, fill, a_in)

    save_img(buf, f"shop_tag_{kind}.png", bw, bh)


def make_battle_skin_frame(style: str):
    """局内底部灵宠槽皮肤专属华贵外框（180x180，中间完全透明）"""
    bw, bh = 180, 180
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "crimson": (rgb("FF5238"), rgb("FFE896"), rgb("8C1A16"), rgb("2A0406")),
        "moon":    (rgb("70CCFF"), rgb("F2FBFF"), rgb("2658A8"), rgb("081430")),
        "jade":    (rgb("62E4BC"), rgb("FFF2C4"), rgb("1D7A68"), rgb("082220")),
        "inkgold": (rgb("FFD65A"), rgb("FFF7CC"), rgb("7A4C0E"), rgb("090A10")),
    }
    hi, rim_top, rim_bot, stroke = specs[style]

    d_out = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 3) * SS, (bh * 0.5 - 3) * SS, 22 * SS)
    d_hole = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 12) * SS, (bh * 0.5 - 12) * SS, 14 * SS)
    ring_mask = (1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out)) * smoothstep(-0.7 * SS, 0.8 * SS, d_hole)
    blend(buf, stroke, ring_mask * 0.96)

    d_mid_o = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 5) * SS, (bh * 0.5 - 5) * SS, 20 * SS)
    d_mid_i = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 10.5) * SS, (bh * 0.5 - 10.5) * SS, 15.5 * SS)
    m_mask = (1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_mid_o)) * smoothstep(-0.7 * SS, 0.7 * SS, d_mid_i)
    m_col = rim_top * (1.0 - t[..., None]) + rim_bot * t[..., None]
    blend(buf, m_col, m_mask)

    for kx, ky in ((13 * SS, 13 * SS), (w - 13 * SS, 13 * SS), (13 * SS, h - 13 * SS), (w - 13 * SS, h - 13 * SS)):
        dd = sdf_diamond(x, y, kx, ky, 8 * SS, 8 * SS)
        blend(buf, stroke, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, dd - 1.5 * SS))
        blend(buf, hi, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, dd))

    save_img(buf, f"battle_skin_frame_{style}.png", bw, bh)


def make_stage_dais(style: str):
    """霓裳展示光台底座（540x116）"""
    bw, bh = 540, 116
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.56
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "crimson": (rgb("56121A"), rgb("F2B64A"), rgb("FF7A3A"), rgb("FFF0AA")),
        "moon":    (rgb("142C58"), rgb("8ED4FF"), rgb("54A8FF"), rgb("EEFAFF")),
        "jade":    (rgb("144C46"), rgb("84E2C6"), rgb("F6B4C0"), rgb("FFF6D2")),
        "inkgold": (rgb("161822"), rgb("F2C24A"), rgb("DE4C36"), rgb("FFF7C8")),
    }
    base, rim, glow, hi = specs[style]

    d_gl = sdf_ellipse(x, y, cx, cy, 250 * SS, 42 * SS)
    blend(buf, glow, (1.0 - smoothstep(-10 * SS, 28 * SS, d_gl)) * 0.34)

    d_b = sdf_ellipse(x, y, cx, cy + 7 * SS, 224 * SS, 34 * SS)
    blend(buf, rgb("06080E"), (1.0 - smoothstep(-1 * SS, 4 * SS, d_b)) * 0.72)

    d_rim = sdf_ellipse(x, y, cx, cy, 220 * SS, 32 * SS)
    blend(buf, rim, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_rim))

    d_in = sdf_ellipse(x, y, cx, cy - 1 * SS, 210 * SS, 27 * SS)
    a_in = 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_in)
    rad = np.sqrt(((x - cx) / (210 * SS)) ** 2 + ((y - cy) / (27 * SS)) ** 2)
    surf = base * np.clip(rad[..., None], 0, 1) + (base * 0.55 + rim * 0.45) * (1.0 - np.clip(rad[..., None], 0, 1))
    blend(buf, surf, a_in)

    d_ring = sdf_ellipse(x, y, cx, cy - 1 * SS, 168 * SS, 20 * SS)
    blend(buf, hi, (1.0 - smoothstep(0.0, 2.2 * SS, np.abs(d_ring))) * 0.78)
    d_ring2 = sdf_ellipse(x, y, cx, cy - 1 * SS, 110 * SS, 13 * SS)
    blend(buf, hi, (1.0 - smoothstep(0.0, 1.6 * SS, np.abs(d_ring2))) * 0.50)

    save_img(buf, f"shop_dais_{style}.png", bw, bh)


def main():
    print("=== Rendering Xiaochu2 Flagship Shop Art Suite v2.0 ===")
    for s in ("crimson", "moon", "jade", "inkgold"):
        make_theme_frame(s)
        make_theme_header(s)
        make_battle_skin_frame(s)
        make_stage_dais(s)
    for v in ("gold", "jade", "ad", "slate"):
        make_unified_cta_button(v)
    make_play_gem_icon()
    for t in ("r", "sr", "ssr", "ur"):
        make_radiant_shard_card(t)
    for k in ("hot", "new", "value", "limit"):
        make_value_tag(k)
    print("Done!")


if __name__ == "__main__":
    main()
