#!/usr/bin/env python3
"""
4× 超采 SDF 矢量渲染：《灵宠消消塔》Style A「四风格商业化商店 / 霓裳橱窗 / 限时活动 / 局内皮肤框」美术套件生成器。
输出至 unity/Assets/Resources/Art/images/ui/shop/，零锯齿、自带精确九宫格留白：
  - 4 套差异化主题礼盒/活动大框: shop_frame_{crimson,moon,jade,inkgold}.png (260x260, border=56)
  - 4 套差异化主题顶部雕花牌匾: shop_hdr_{crimson,moon,jade,inkgold}.png (540x112)
  - 4 阶品质碎片玉瓷奢华卡框:   shop_shard_{r,sr,ssr,ur}.png (240x240, border=46)
  - 4 类高对比商业化价值角标:   shop_tag_{hot,new,value,limit}.png (200x58, border=24,14,24,14)
  - 4 套局内灵宠皮肤专属外框:   battle_skin_frame_{crimson,moon,jade,inkgold}.png (180x180, border=34)
  - 霓裳展示底座光台:           shop_stage_dais_{crimson,moon,jade,inkgold}.png (540x116)
"""
import os
import math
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
    """4 套差异化奢华 9-Slice 主题礼盒/活动大框（260x260，border=56）"""
    bw, bh = 260, 260
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    palettes = {
        "crimson": dict(
            bg_top=rgb("54141C"), bg_bot=rgb("27080E"), bg_mid=rgb("3D0E16"),
            outer_stroke=rgb("210508"), rim_hi=rgb("FFF0AE"), rim_mid=rgb("E8A836"), rim_lo=rgb("8C4D10"),
            inner_line=rgb("F2B652"), corner_plate=rgb("C6382E"), gem=rgb("FFE896"), gem_rim=rgb("6E1D12"),
            radius=28,
        ),
        "moon": dict(
            bg_top=rgb("182B4E"), bg_bot=rgb("0B1429"), bg_mid=rgb("12203E"),
            outer_stroke=rgb("070D1D"), rim_hi=rgb("F0F8FF"), rim_mid=rgb("8CB8E8"), rim_lo=rgb("3A6094"),
            inner_line=rgb("A6DCFF"), corner_plate=rgb("264B82"), gem=rgb("C6F2FF"), gem_rim=rgb("1C3864"),
            radius=32,
        ),
        "jade": dict(
            bg_top=rgb("1A4848"), bg_bot=rgb("0D262B"), bg_mid=rgb("14373B"),
            outer_stroke=rgb("08191D"), rim_hi=rgb("FBF0C8"), rim_mid=rgb("76D4B8"), rim_lo=rgb("2B7C6E"),
            inner_line=rgb("E8C87A"), corner_plate=rgb("C87C86"), gem=rgb("FFD8E0"), gem_rim=rgb("6E2B3A"),
            radius=34,
        ),
        "inkgold": dict(
            bg_top=rgb("1C1E28"), bg_bot=rgb("0B0C12"), bg_mid=rgb("14161F"),
            outer_stroke=rgb("040508"), rim_hi=rgb("FFF5C8"), rim_mid=rgb("DFAC3C"), rim_lo=rgb("7A5312"),
            inner_line=rgb("F0C65A"), corner_plate=rgb("B82D24"), gem=rgb("E84434"), gem_rim=rgb("F8D570"),
            radius=22,
        ),
    }
    p = palettes[style]

    # Soft outer ambient shadow
    d_outer = sdf_rrect(x, y, cx, cy + 3 * SS, (bw * 0.5 - 6) * SS, (bh * 0.5 - 6) * SS, p["radius"] * SS)
    blend(buf, rgb("04080C"), (1.0 - smoothstep(-2 * SS, 7 * SS, d_outer)) * 0.42)

    # Main outer frame stroke + metallic bezel
    d_card = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 7) * SS, (bh * 0.5 - 7) * SS, p["radius"] * SS)
    a_stroke = 1.0 - smoothstep(-0.8 * SS, 1.0 * SS, d_card - 2.6 * SS)
    blend(buf, p["outer_stroke"], a_stroke)

    # Metallic bezel gradient (specular top, rich mid, shaded bottom)
    bezel_t = np.clip((y / h) * 1.15 - 0.05, 0.0, 1.0)[..., None]
    bezel_col = np.where(
        bezel_t < 0.45,
        p["rim_hi"] * (1.0 - bezel_t / 0.45) + p["rim_mid"] * (bezel_t / 0.45),
        p["rim_mid"] * (1.0 - (bezel_t - 0.45) / 0.55) + p["rim_lo"] * ((bezel_t - 0.45) / 0.55),
    )
    a_bezel = 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_card)
    blend(buf, bezel_col, a_bezel)

    # Recessed lacquer body
    d_body = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 14.5) * SS, (bh * 0.5 - 14.5) * SS, max(12, p["radius"] - 6) * SS)
    a_body = 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_body)
    body_col = p["bg_top"] * (1.0 - t[..., None]) + p["bg_bot"] * t[..., None]
    # Subtle top silk dome highlight
    dome = np.exp(-(((x - cx) / (w * 0.44)) ** 2 + ((y - h * 0.16) / (h * 0.24)) ** 2))
    body_col = body_col + (p["rim_hi"] - body_col) * (dome[..., None] * 0.14)
    blend(buf, body_col, a_body)

    # Inner filigree hairline
    d_in = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 21) * SS, (bh * 0.5 - 21) * SS, max(10, p["radius"] - 11) * SS)
    a_in = (1.0 - smoothstep(0.0, 1.8 * SS, np.abs(d_in))) * 0.62
    blend(buf, p["inner_line"], a_in)

    # Style-distinctive corner ornaments (strictly inside 52px corner border so 9-slice never stretches!)
    corners = [
        (23 * SS, 23 * SS, 1, 1),
        (w - 23 * SS, 23 * SS, -1, 1),
        (23 * SS, h - 23 * SS, 1, -1),
        (w - 23 * SS, h - 23 * SS, -1, -1),
    ]
    for kx, ky, sx, sy in corners:
        if style == "crimson":
            # Forged battle corner bracket + brass armor stud
            d_br1 = sdf_rrect(x, y, kx + sx * 10 * SS, ky - sy * 5 * SS, 14 * SS, 3.8 * SS, 1.8 * SS)
            d_br2 = sdf_rrect(x, y, kx - sx * 5 * SS, ky + sy * 10 * SS, 3.8 * SS, 14 * SS, 1.8 * SS)
            a_br = np.maximum(1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_br1), 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_br2))
            blend(buf, p["rim_hi"], a_br * 0.92)
            d_riv = sdf_circle(x, y, kx + sx * 2 * SS, ky + sy * 2 * SS, 6.2 * SS)
            blend(buf, p["gem_rim"], 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_riv - 1.5 * SS))
            blend(buf, p["gem"], 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_riv))
        elif style == "moon":
            # Silver crescent + starlight diamond jewel
            d_outer_c = sdf_circle(x, y, kx + sx * 3 * SS, ky + sy * 3 * SS, 8.2 * SS)
            d_cut_c = sdf_circle(x, y, kx + sx * 6.5 * SS, ky + sy * 0.5 * SS, 6.6 * SS)
            a_cres = (1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_outer_c)) * smoothstep(-0.6 * SS, 0.8 * SS, d_cut_c)
            blend(buf, p["gem"], a_cres * 0.95)
            d_star = sdf_diamond(x, y, kx + sx * 16 * SS, ky + sy * 4 * SS, 4.2 * SS, 4.2 * SS)
            blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_star)) * 0.88)
        elif style == "jade":
            # Peach-blossom 4-petal jade clasp + champagne center
            for ang in (0, math.pi * 0.5, math.pi, math.pi * 1.5):
                px = kx + sx * 3 * SS + math.cos(ang) * 5.2 * SS
                py = ky + sy * 3 * SS + math.sin(ang) * 5.2 * SS
                d_pet = sdf_circle(x, y, px, py, 4.2 * SS)
                blend(buf, p["corner_plate"], (1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_pet)) * 0.92)
            d_ctr = sdf_circle(x, y, kx + sx * 3 * SS, ky + sy * 3 * SS, 3.6 * SS)
            blend(buf, p["rim_hi"], 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_ctr))
        else:
            # Guochao geometric cloud-fret (回纹) corner + cinnabar seal gem
            d_f1 = sdf_rrect(x, y, kx + sx * 9 * SS, ky - sy * 4 * SS, 14 * SS, 2.8 * SS, 0.8 * SS)
            d_f2 = sdf_rrect(x, y, kx - sx * 4 * SS, ky + sy * 9 * SS, 2.8 * SS, 14 * SS, 0.8 * SS)
            d_f3 = sdf_rrect(x, y, kx + sx * 12 * SS, ky + sy * 7 * SS, 7 * SS, 2.4 * SS, 0.6 * SS)
            d_f4 = sdf_rrect(x, y, kx + sx * 7 * SS, ky + sy * 12 * SS, 2.4 * SS, 7 * SS, 0.6 * SS)
            a_fr = np.maximum.reduce([
                1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d) for d in (d_f1, d_f2, d_f3, d_f4)
            ])
            blend(buf, p["rim_hi"], a_fr * 0.95)
            d_sq = sdf_rrect(x, y, kx + sx * 2 * SS, ky + sy * 2 * SS, 5.2 * SS, 5.2 * SS, 1.2 * SS)
            blend(buf, p["gem_rim"], 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_sq - 1.4 * SS))
            blend(buf, p["gem"], 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_sq))

    save_img(buf, f"shop_frame_{style}.png", bw, bh)


def make_theme_header(style: str):
    """4 套主题雕花顶部双折耳牌匾（540x112）"""
    bw, bh = 540, 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "crimson": (rgb("6E161E"), rgb("3D0A10"), rgb("FFE99C"), rgb("C88424"), rgb("26060A"), rgb("D44432")),
        "moon":    (rgb("1E3562"), rgb("0E1B38"), rgb("EAF6FF"), rgb("78ACE0"), rgb("081024"), rgb("72DCF6")),
        "jade":    (rgb("1D5A54"), rgb("0E3436"), rgb("FFF2C4"), rgb("68CEB4"), rgb("081E22"), rgb("F29EA8")),
        "inkgold": (rgb("22242E"), rgb("0C0D14"), rgb("FFF4B8"), rgb("D49D2E"), rgb("040508"), rgb("DE3B2B")),
    }
    bg_t, bg_b, rim_hi, rim_lo, stroke, jewel = specs[style]

    # Twin swallowtail ribbon wings
    for side in (-1, 1):
        wx = cx + side * 214 * SS
        d_wing = sdf_rrect(x, y, wx, cy + 5 * SS, 50 * SS, 26 * SS, 6 * SS)
        # Swallowtail V notch on outer edge
        notch = (side * (x - (wx + side * 48 * SS)) + np.abs(y - (cy + 5 * SS)) * 1.15)
        a_wing = (1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_wing)) * smoothstep(-0.8 * SS, 0.8 * SS, -notch + 14 * SS)
        blend(buf, stroke, a_wing * 0.96)
        d_wing_in = sdf_rrect(x, y, wx, cy + 5 * SS, 45 * SS, 21 * SS, 4 * SS)
        a_win = (1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_wing_in)) * smoothstep(-0.8 * SS, 0.8 * SS, -notch + 18 * SS)
        blend(buf, bg_b * 0.88 + rim_lo * 0.12, a_win)

    # Central plaque shadow
    d_sh = sdf_rrect(x, y, cx, cy + 5 * SS, 198 * SS, 42 * SS, 18 * SS)
    blend(buf, rgb("04080C"), (1.0 - smoothstep(-2 * SS, 8 * SS, d_sh)) * 0.45)

    # Central plaque outer stroke + gold bezel + lacquer body
    d_pl = sdf_rrect(x, y, cx, cy, 196 * SS, 41 * SS, 18 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_pl - 2.6 * SS))
    rim_col = rim_hi * (1.0 - t[..., None]) + rim_lo * t[..., None]
    blend(buf, rim_col, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_pl))

    d_in = sdf_rrect(x, y, cx, cy, 189 * SS, 34 * SS, 13 * SS)
    body_col = bg_t * (1.0 - t[..., None]) + bg_b * t[..., None]
    blend(buf, body_col, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_in))

    # Inner hairline
    d_hl = sdf_rrect(x, y, cx, cy, 183 * SS, 28 * SS, 10 * SS)
    blend(buf, rim_hi, (1.0 - smoothstep(0.0, 1.4 * SS, np.abs(d_hl))) * 0.55)

    # Side sculpted diamonds
    for side in (-1, 1):
        dx = cx + side * 194 * SS
        d_d = sdf_diamond(x, y, dx, cy, 14 * SS, 14 * SS)
        blend(buf, stroke, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_d - 2 * SS))
        blend(buf, rim_hi, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_d))
        d_di = sdf_diamond(x, y, dx, cy, 8 * SS, 8 * SS)
        blend(buf, jewel, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_di))

    # Top crown jewel accent
    d_top = sdf_diamond(x, y, cx, cy - 40 * SS, 12 * SS, 10 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_top - 1.8 * SS))
    blend(buf, rim_hi, 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_top))
    d_topi = sdf_diamond(x, y, cx, cy - 40 * SS, 6 * SS, 5 * SS)
    blend(buf, jewel, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_topi))

    save_img(buf, f"shop_hdr_{style}.png", bw, bh)


def make_shard_card(tier: str):
    """4 阶品质碎片玉瓷奢华卡框（240x240，border=46）"""
    bw, bh = 240, 240
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    tiers = {
        "r":   (rgb("F7FAF5"), rgb("E5EFE7"), rgb("7BC28E"), rgb("3D7D54"), rgb("214832"), rgb("8BE0A2")),
        "sr":  (rgb("F2F7FD"), rgb("DAE8F7"), rgb("6CB2F4"), rgb("2D69B4"), rgb("173664"), rgb("9AE0FF")),
        "ssr": (rgb("F9F3FE"), rgb("E7D8F8"), rgb("C58AF8"), rgb("753CB8"), rgb("361860"), rgb("F8D57A")),
        "ur":  (rgb("FFFBF0"), rgb("F5E1B2"), rgb("FFE27A"), rgb("C87A18"), rgb("5E2A06"), rgb("E6462E")),
    }
    bg_t, bg_b, rim_hi, rim_lo, stroke, gem = tiers[tier]

    # Soft shadow
    d_sh = sdf_rrect(x, y, cx, cy + 3 * SS, (bw * 0.5 - 6) * SS, (bh * 0.5 - 6) * SS, 26 * SS)
    blend(buf, rgb("0B181E"), (1.0 - smoothstep(-2 * SS, 6 * SS, d_sh)) * 0.28)

    d_outer = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 6) * SS, (bh * 0.5 - 6) * SS, 26 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_outer - 1.8 * SS))
    rim_col = rim_hi * (1.0 - t[..., None]) + rim_lo * t[..., None]
    blend(buf, rim_col, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_outer))

    border_w = 12.5 if tier in ("ssr", "ur") else 10.5
    d_body = sdf_rrect(x, y, cx, cy, (bw * 0.5 - border_w) * SS, (bh * 0.5 - border_w) * SS, 20 * SS)
    body_col = bg_t * (1.0 - t[..., None]) + bg_b * t[..., None]
    # Top pearlescent aura for UR/SSR
    if tier in ("ssr", "ur"):
        glow = np.exp(-(((x - cx) / (w * 0.42)) ** 2 + ((y - h * 0.22) / (h * 0.24)) ** 2))
        body_col = body_col + (rim_hi - body_col) * (glow[..., None] * (0.26 if tier == "ur" else 0.16))
    blend(buf, body_col, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_body))

    # Inner decorative hairline
    d_hl = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 18) * SS, (bh * 0.5 - 18) * SS, 15 * SS)
    blend(buf, rim_lo, (1.0 - smoothstep(0.0, 1.3 * SS, np.abs(d_hl))) * 0.45)

    # Corner jewel studs for SR/SSR/UR
    if tier != "r":
        for kx, ky in [(20 * SS, 20 * SS), (w - 20 * SS, 20 * SS), (20 * SS, h - 20 * SS), (w - 20 * SS, h - 20 * SS)]:
            d_g = sdf_diamond(x, y, kx, ky, (6.0 if tier == "ur" else 4.8) * SS, (6.0 if tier == "ur" else 4.8) * SS)
            blend(buf, stroke, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_g - 1.2 * SS))
            blend(buf, gem, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_g))

    save_img(buf, f"shop_shard_{tier}.png", bw, bh)


def make_tag_ribbon(kind: str):
    """4 类高对比商业化价值角标（200x58, border=24,14,24,14）"""
    bw, bh = 200, 58
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    tags = {
        "hot":   (rgb("E8452E"), rgb("A21A18"), rgb("FFE89A"), rgb("480B08")),
        "new":   (rgb("2AB286"), rgb("126C56"), rgb("E8FFF5"), rgb("0A3428")),
        "value": (rgb("9A54DC"), rgb("5C249C"), rgb("F8E2FF"), rgb("2B0E50")),
        "limit": (rgb("E0A230"), rgb("9C6010"), rgb("FFF6C8"), rgb("462604")),
    }
    c_t, c_b, rim, stroke = tags[kind]

    d = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 5) * SS, (bh * 0.5 - 5) * SS, 18 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d - 2.0 * SS))
    blend(buf, rim, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d))
    d_in = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 8) * SS, (bh * 0.5 - 8) * SS, 15 * SS)
    col = c_t * (1.0 - t[..., None]) + c_b * t[..., None]
    # Top gloss bar
    gloss = (1.0 - smoothstep(0.10, 0.44, t))[..., None] * 0.22
    col = col + (255.0 - col) * gloss
    blend(buf, col, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_in))

    save_img(buf, f"shop_tag_{kind}.png", bw, bh)


def make_battle_skin_frame(style: str):
    """4 套局内灵宠穿戴皮肤专属镂空金边外框（180x180, border=34，中心全透明）"""
    bw, bh = 180, 180
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    pal = {
        "crimson": (rgb("FF7E52"), rgb("FFD76E"), rgb("A8201E"), rgb("3D080A")),
        "moon":    (rgb("A6ECFF"), rgb("F2FBFF"), rgb("3C78C8"), rgb("0C1D3E")),
        "jade":    (rgb("98F4D8"), rgb("FFE8BE"), rgb("2A987C"), rgb("0B302C")),
        "inkgold": (rgb("FFE888"), rgb("FFF8D0"), rgb("B47A14"), rgb("1A1206")),
    }
    glow_c, hi_c, lo_c, stroke_c = pal[style]

    d_out = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 5) * SS, (bh * 0.5 - 5) * SS, 22 * SS)
    d_hole = sdf_rrect(x, y, cx, cy, (bw * 0.5 - 14.5) * SS, (bh * 0.5 - 14.5) * SS, 14 * SS)

    # Outer soft theme aura
    a_aura = (1.0 - smoothstep(0.0, 5.0 * SS, d_out)) * smoothstep(-2.0 * SS, 2.0 * SS, d_hole) * 0.45
    blend(buf, glow_c, a_aura)

    # Frame band mask (outer edge minus inner hole)
    a_band_stroke = (1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out - 2.0 * SS)) * smoothstep(-0.8 * SS, 0.7 * SS, d_hole + 2.0 * SS)
    blend(buf, stroke_c, a_band_stroke)

    a_band = (1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out)) * smoothstep(-0.8 * SS, 0.7 * SS, d_hole)
    band_col = hi_c * (1.0 - t[..., None]) + lo_c * t[..., None]
    blend(buf, band_col, a_band)

    # 4 corner jewel gems
    for kx, ky in [(14 * SS, 14 * SS), (w - 14 * SS, 14 * SS), (14 * SS, h - 14 * SS), (w - 14 * SS, h - 14 * SS)]:
        d_g = sdf_diamond(x, y, kx, ky, 7.5 * SS, 7.5 * SS)
        blend(buf, stroke_c, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_g - 1.4 * SS))
        blend(buf, hi_c, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_g))
        d_gi = sdf_diamond(x, y, kx, ky, 4.0 * SS, 4.0 * SS)
        blend(buf, glow_c, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_gi))

    save_img(buf, f"battle_skin_frame_{style}.png", bw, bh)


def make_stage_dais(style: str):
    """4 套霓裳舞台立绘光台底座（540x116）"""
    bw, bh = 540, 116
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.56
    buf = np.zeros((h, w, 4), dtype=np.float32)

    pal = {
        "crimson": (rgb("F4B24A"), rgb("8A2228"), rgb("FFDE86"), rgb("30080C")),
        "moon":    (rgb("8ECBF8"), rgb("1D3968"), rgb("E0F6FF"), rgb("09142B")),
        "jade":    (rgb("7AE0C4"), rgb("1E5C5A"), rgb("FFF2CA"), rgb("0A2628")),
        "inkgold": (rgb("EBB94A"), rgb("1C1E28"), rgb("FFF4BA"), rgb("08090E")),
    }
    rim, fill, hi, stroke = pal[style]

    # Ambient underglow
    d_glow = sdf_ellipse(x, y, cx, cy + 4 * SS, 250 * SS, 44 * SS)
    blend(buf, rim, (1.0 - smoothstep(-6 * SS, 18 * SS, d_glow)) * 0.35)

    # Lower rim lip
    d_lip = sdf_ellipse(x, y, cx, cy + 10 * SS, 224 * SS, 34 * SS)
    blend(buf, stroke, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_lip - 2.2 * SS))
    blend(buf, fill * 0.75, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_lip))

    # Top deck face
    d_top = sdf_ellipse(x, y, cx, cy - 2 * SS, 222 * SS, 33 * SS)
    blend(buf, rim, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_top))
    d_inner = sdf_ellipse(x, y, cx, cy - 2 * SS, 210 * SS, 27 * SS)
    rad = np.sqrt(((x - cx) / (210 * SS)) ** 2 + ((y - (cy - 2 * SS)) / (27 * SS)) ** 2)
    face_col = hi * np.clip(1.0 - rad[..., None] * 0.85, 0.0, 1.0) * 0.45 + fill * 0.85
    blend(buf, face_col, 1.0 - smoothstep(-0.8 * SS, 0.8 * SS, d_inner))

    # Concentric magic ring
    d_ring = sdf_ellipse(x, y, cx, cy - 2 * SS, 168 * SS, 20 * SS)
    blend(buf, hi, (1.0 - smoothstep(0.0, 1.6 * SS, np.abs(d_ring))) * 0.72)

    save_img(buf, f"shop_dais_{style}.png", bw, bh)


def main():
    print(f"Generating Style A 4-Theme Shop & Boutique UI Kit -> {OUT_DIR}")
    for style in ("crimson", "moon", "jade", "inkgold"):
        make_theme_frame(style)
        make_theme_header(style)
        make_battle_skin_frame(style)
        make_stage_dais(style)
    for tier in ("r", "sr", "ssr", "ur"):
        make_shard_card(tier)
    for tag in ("hot", "new", "value", "limit"):
        make_tag_ribbon(tag)
    print("All 24 shop/skin/event 4x supersampled PNGs generated!")


if __name__ == "__main__":
    main()
