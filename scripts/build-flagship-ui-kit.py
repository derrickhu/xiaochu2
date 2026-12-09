#!/usr/bin/env python3
"""
4× 超采 SDF 矢量渲染：《灵宠消消塔 2》旗舰新国风「青玉鎏金 × 宣白玉瓷 × 凯旋赤金」弹窗与按钮主美术套件。
设计铁律：
  1. 外缘仅保留 2.5px 抗锯齿缓冲，零冗余透明留白 -> Unity 9-Slice 子节点坐标与视觉边框 0.0px 严丝合缝。
  2. 所有按钮变体（success / gold / cream / crimson / obsidian）100% 统一圆润立体琉璃雕金轮廓（320×112，border=48,26,48,26），
     彻底终结「方框按钮与圆胶囊混排」与廉价纯白矩形次按钮。
  3. 弹窗主框（jade / victory / elite）、雕金卷轴顶匾（hdr_jade / hdr_victory / hdr_elite）、立体宝石星徽、
     宣白内凹托盘与鎏金战利品卡全套统一材质语言，同时确保所有深浅文字底板均满足高对比度（WCAG AA+）。
"""
import math
import os
import numpy as np
from PIL import Image, ImageDraw

REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
MODAL_DIR = os.path.join(REPO_ROOT, "unity/Assets/Resources/Art/images/ui/modal")
BUTTON_DIR = os.path.join(REPO_ROOT, "unity/Assets/Resources/Art/images/ui/button")
SS = 4


def rgb(hex_str: str) -> np.ndarray:
    h = hex_str.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def smoothstep(e0: float, e1: float, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def sdf_rrect(x, y, cx, cy, hw, hh, r):
    px = np.abs(x - cx) - (hw - r)
    py = np.abs(y - cy) - (hh - r)
    out = np.sqrt(np.maximum(px, 0.0) ** 2 + np.maximum(py, 0.0) ** 2)
    inn = np.minimum(np.maximum(px, py), 0.0)
    return out + inn - r


def sdf_circle(x, y, cx, cy, r):
    return np.sqrt((x - cx) ** 2 + (y - cy) ** 2) - r


def sdf_diamond(x, y, cx, cy, rx, ry):
    return (np.abs(x - cx) / (rx + 1e-6) + np.abs(y - cy) / (ry + 1e-6) - 1.0) * min(rx, ry)


def sdf_segment(x, y, ax, ay, bx, by):
    ex, ey = bx - ax, by - ay
    wx, wy = x - ax, y - ay
    proj = np.clip((wx * ex + wy * ey) / (ex * ex + ey * ey + 1e-6), 0.0, 1.0)
    dx, dy = wx - ex * proj, wy - ey * proj
    return np.sqrt(dx * dx + dy * dy)


def sdf_polygon(x, y, pts):
    """Exact signed distance to a simple closed polygon (CCW or CW)."""
    n = len(pts)
    d2 = np.full_like(x, 1e18, dtype=np.float32)
    inside = np.zeros(x.shape, dtype=bool)
    for i in range(n):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % n]
        ex, ey = x2 - x1, y2 - y1
        wx, wy = x - x1, y - y1
        proj = np.clip((wx * ex + wy * ey) / (ex * ex + ey * ey + 1e-6), 0.0, 1.0)
        dx, dy = wx - ex * proj, wy - ey * proj
        d2 = np.minimum(d2, dx * dx + dy * dy)
        cond = ((y1 > y) != (y2 > y)) & (x < (x2 - x1) * (y - y1) / ((y2 - y1) + 1e-9) + x1)
        inside ^= cond
    d = np.sqrt(d2)
    return np.where(inside, -d, d)


def blend(dst, col, alpha):
    a = np.clip(alpha, 0.0, 1.0)[..., None]
    out_a = a + dst[..., 3:4] * (1.0 - a)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (col * a + dst[..., :3] * dst[..., 3:4] * (1.0 - a)) / safe_a
    dst[..., :3] = out_rgb
    dst[..., 3:4] = out_a
    return dst


def save_img(buf, out_dir, name, target_w, target_h):
    rgba = np.clip(buf, 0, 255).astype(np.uint8)
    rgba[..., 3] = np.clip(buf[..., 3] * 255.0, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, "RGBA").resize((target_w, target_h), Image.Resampling.LANCZOS)
    os.makedirs(out_dir, exist_ok=True)
    path = os.path.join(out_dir, name)
    img.save(path, optimize=True)
    print(f"  [OK] {os.path.relpath(path, REPO_ROOT)} ({target_w}x{target_h}, {os.path.getsize(path) // 1024}KB)")
    return path


def grad3(t, c0, c1, c2, mid=0.48):
    tt = np.clip(t, 0.0, 1.0)[..., None]
    return np.where(
        tt < mid,
        c0 * (1.0 - tt / mid) + c1 * (tt / mid),
        c1 * (1.0 - (tt - mid) / (1.0 - mid)) + c2 * ((tt - mid) / (1.0 - mid)),
    )


# ═══════════════════════════════════════════════════════════════════════
# 1. 旗舰弹窗主框（360×360, border=72,72,72,72）
# ═══════════════════════════════════════════════════════════════════════

def make_modal_frame(variant: str):
    bw, bh = 360, 360
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    palettes = {
        "jade": dict(
            stroke=rgb("07171D"),
            rim_hi=rgb("FFF9DF"), rim_mid=rgb("DFB354"), rim_lo=rgb("8B5E1A"),
            ch_top=rgb("1B545A"), ch_mid=rgb("10363E"), ch_bot=rgb("092128"),
            ch_accent=rgb("3BC6A2"),
            fillet=rgb("EAC672"),
            bg_top=rgb("FAF5E9"), bg_mid=rgb("F3EBD8"), bg_bot=rgb("E8DBC1"),
            hairline=rgb("C6A156"),
            gem_hi=rgb("A8FFE8"), gem_mid=rgb("2BC098"), gem_lo=rgb("0C5644"),
            clasp_hi=rgb("FFFCE6"), clasp_lo=rgb("A67222"),
        ),
        "victory": dict(
            stroke=rgb("220B05"),
            rim_hi=rgb("FFFCE4"), rim_mid=rgb("F4BE46"), rim_lo=rgb("A46110"),
            ch_top=rgb("8B201A"), ch_mid=rgb("611312"), ch_bot=rgb("3C0A0C"),
            ch_accent=rgb("FFD262"),
            fillet=rgb("FCE084"),
            bg_top=rgb("FDF9EE"), bg_mid=rgb("F6EDD9"), bg_bot=rgb("EADBC0"),
            hairline=rgb("D4A23E"),
            gem_hi=rgb("FFE89E"), gem_mid=rgb("F25C28"), gem_lo=rgb("8E1810"),
            clasp_hi=rgb("FFFEE8"), clasp_lo=rgb("BC7412"),
        ),
        "elite": dict(
            stroke=rgb("1C0508"),
            rim_hi=rgb("FFF2C4"), rim_mid=rgb("E29A36"), rim_lo=rgb("843C12"),
            ch_top=rgb("7A1420"), ch_mid=rgb("540C16"), ch_bot=rgb("30060D"),
            ch_accent=rgb("F5A442"),
            fillet=rgb("E8B458"),
            bg_top=rgb("FAF1E4"), bg_mid=rgb("F0E1CB"), bg_bot=rgb("E3CEB4"),
            hairline=rgb("BC7E3A"),
            gem_hi=rgb("FFB8A8"), gem_mid=rgb("E02834"), gem_lo=rgb("6E0A14"),
            clasp_hi=rgb("FFF4CC"), clasp_lo=rgb("964A16"),
        ),
    }
    p = palettes[variant]

    hw, hh = (bw * 0.5 - 2.5) * SS, (bh * 0.5 - 2.5) * SS
    r = 32.0 * SS

    # 1. Outer crisp contour
    d_out = sdf_rrect(x, y, cx, cy, hw, hh, r)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))

    # 2. Outer 3D brushed gold bezel (5.5px)
    d_bez = sdf_rrect(x, y, cx, cy, hw - 2.0 * SS, hh - 2.0 * SS, r - 1.8 * SS)
    bez_col = grad3(t * 1.12 - 0.04, p["rim_hi"], p["rim_mid"], p["rim_lo"], mid=0.40)
    top_glint = np.exp(-((y - 5.0 * SS) / (5.5 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.42)) ** 2)
    bez_col = bez_col + (rgb("FFFFFF") - bez_col) * (top_glint[..., None] * 0.45)
    blend(buf, bez_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_bez))

    # 3. Recessed lacquer channel (dark jade / royal crimson)
    d_ch_out = sdf_rrect(x, y, cx, cy, hw - 7.2 * SS, hh - 7.2 * SS, r - 6.4 * SS)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_ch_out))

    d_ch = sdf_rrect(x, y, cx, cy, hw - 8.4 * SS, hh - 8.4 * SS, r - 7.4 * SS)
    ch_col = grad3(t, p["ch_top"], p["ch_mid"], p["ch_bot"], mid=0.5)
    # Delicate center sheen stripe inside the lacquer channel
    d_ch_mid = sdf_rrect(x, y, cx, cy, hw - 11.4 * SS, hh - 11.4 * SS, r - 10.2 * SS)
    ch_stripe = (1.0 - smoothstep(0.0, 1.4 * SS, np.abs(d_ch_mid))) * 0.34
    ch_col = ch_col + (p["ch_accent"] - ch_col) * ch_stripe[..., None]
    blend(buf, ch_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_ch))

    # 4. Inner gold fillet rim
    d_fil = sdf_rrect(x, y, cx, cy, hw - 14.2 * SS, hh - 14.2 * SS, r - 12.6 * SS)
    fil_col = grad3(t, p["rim_hi"], p["fillet"], p["rim_lo"], mid=0.46)
    blend(buf, fil_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_fil))

    # 5. Porcelain silk interior with subtle top glow + perimeter depth shadow
    d_body = sdf_rrect(x, y, cx, cy, hw - 16.8 * SS, hh - 16.8 * SS, r - 14.8 * SS)
    a_body = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_body)
    body_col = grad3(t, p["bg_top"], p["bg_mid"], p["bg_bot"], mid=0.45)
    # Soft warm top radial dome
    dome = np.exp(-(((x - cx) / (w * 0.46)) ** 2 + ((y - h * 0.14) / (h * 0.30)) ** 2))
    body_col = body_col + (rgb("FFFDF8") - body_col) * (dome[..., None] * 0.32)
    # Inner bevel recessed drop shadow along edges of the porcelain body
    inset_sh = smoothstep(-7.5 * SS, -0.5 * SS, d_body) * 0.12
    body_col = body_col * (1.0 - inset_sh[..., None])
    blend(buf, body_col, a_body)

    # 6. Delicate inner filigree gold hairline (inset 22.5px -> clean framing, never touches content)
    d_hair = sdf_rrect(x, y, cx, cy, hw - 22.5 * SS, hh - 22.5 * SS, r - 19.8 * SS)
    a_hair = (1.0 - smoothstep(0.0, 1.15 * SS, np.abs(d_hair))) * 0.42
    blend(buf, p["hairline"], a_hair)

    # 7. Four sculpted New-Chinese Ruyi-Gold Corner Clasps + inlaid corner gems (strictly within outer 28px corner!)
    corners = [(-1, -1), (1, -1), (-1, 1), (1, 1)]
    for sx, sy in corners:
        # Local coordinates anchored from outer corner inward (u, v >= 0 going toward center)
        u = (x - 2.5 * SS) if sx < 0 else (w - 2.5 * SS - x)
        v = (y - 2.5 * SS) if sy < 0 else (h - 2.5 * SS - y)

        # L-shaped chamfered corner bracket hugging the outer rim (length 52px, thickness 14px)
        d_arm_h = sdf_rrect(u, v, 27 * SS, 8.5 * SS, 23 * SS, 6.2 * SS, 4.5 * SS)
        d_arm_v = sdf_rrect(u, v, 8.5 * SS, 27 * SS, 6.2 * SS, 23 * SS, 4.5 * SS)
        d_elbow = sdf_circle(u, v, 14.5 * SS, 14.5 * SS, 11.5 * SS)
        d_clasp = np.minimum(np.minimum(d_arm_h, d_arm_v), d_elbow)
        # Keep clasp cleanly clipped to outer bezel silhouette
        d_clasp = np.maximum(d_clasp, d_bez - 0.6 * SS)

        # Dark clasp stroke + sculpted brushed-gold body
        blend(buf, p["stroke"], (1.0 - smoothstep(-0.6 * SS, 0.9 * SS, d_clasp - 1.3 * SS)) * 0.86)
        clasp_t = np.clip((u + v) / (76.0 * SS), 0.0, 1.0)[..., None]
        clasp_col = p["clasp_hi"] * (1.0 - clasp_t) + p["clasp_lo"] * clasp_t
        blend(buf, clasp_col, 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_clasp))

        # Inner highlight edge on clasp
        d_clasp_in = d_clasp + 2.2 * SS
        blend(buf, rgb("FFFFFF"), (1.0 - smoothstep(0.0, 1.1 * SS, np.abs(d_clasp_in))) * 0.34)

        # Inlaid faceted corner jewel centered on the corner elbow (13.5px, 13.5px)
        jx, jy = 13.8 * SS, 13.8 * SS
        d_sock = sdf_diamond(u, v, jx, jy, 6.6 * SS, 6.6 * SS)
        blend(buf, p["stroke"], 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_sock))
        d_gem = sdf_diamond(u, v, jx, jy, 5.1 * SS, 5.1 * SS)
        gt = np.clip(((u - jx) + (v - jy)) / (10.0 * SS) + 0.5, 0.0, 1.0)
        gem_col = grad3(gt, p["gem_hi"], p["gem_mid"], p["gem_lo"], mid=0.45)
        blend(buf, gem_col, 1.0 - smoothstep(-0.5 * SS, 0.6 * SS, d_gem))
        # Tiny bright specular dot on gem
        d_spec = sdf_circle(u, v, jx - 1.5 * SS, jy - 1.5 * SS, 1.4 * SS)
        blend(buf, rgb("FFFFFF"), (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_spec)) * 0.85)

        # Tiny gold pearl finial tips at arm ends (47px, 8.5px) and (8.5px, 47px)
        for px, py in ((46.5 * SS, 8.5 * SS), (8.5 * SS, 46.5 * SS)):
            dp = sdf_circle(u, v, px, py, 2.8 * SS)
            blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, dp)) * 0.92)

    save_img(buf, MODAL_DIR, f"ui_modal_frame_{variant}.png", bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 2. 旗舰雕金卷轴顶匾（hdr_jade / hdr_elite: 680×152, border=164,34,164,34；
#    hdr_victory: 740×172, border=184,38,184,38）
# ═══════════════════════════════════════════════════════════════════════

def make_header_ribbon(variant: str):
    is_victory = (variant == "victory")
    bw, bh = (740, 172) if is_victory else (680, 152)
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    palettes = {
        "jade": dict(
            stroke=rgb("06161C"),
            rim_hi=rgb("FFF9DB"), rim_mid=rgb("E3B652"), rim_lo=rgb("8A5A16"),
            tail_top=rgb("15424A"), tail_bot=rgb("092028"),
            face_top=rgb("1F565E"), face_mid=rgb("11353E"), face_bot=rgb("081E26"),
            glow=rgb("58E6C0"),
            gem_hi=rgb("B4FFEE"), gem_mid=rgb("2CC29A"), gem_lo=rgb("0B5A46"),
        ),
        "victory": dict(
            stroke=rgb("2A0806"),
            rim_hi=rgb("FFFDE4"), rim_mid=rgb("F8C446"), rim_lo=rgb("A85E0E"),
            tail_top=rgb("A61E18"), tail_bot=rgb("5E0A0E"),
            face_top=rgb("C82B20"), face_mid=rgb("961616"), face_bot=rgb("5C0A0F"),
            glow=rgb("FFBE4C"),
            gem_hi=rgb("FFF4B8"), gem_mid=rgb("FFB82E"), gem_lo=rgb("9C4E08"),
        ),
        "elite": dict(
            stroke=rgb("1A0408"),
            rim_hi=rgb("FFF3C4"), rim_mid=rgb("E69E38"), rim_lo=rgb("843C10"),
            tail_top=rgb("66101B"), tail_bot=rgb("32050B"),
            face_top=rgb("7A1624"), face_mid=rgb("4E0B16"), face_bot=rgb("2A050C"),
            glow=rgb("FF7B4A"),
            gem_hi=rgb("FFC4A6"), gem_mid=rgb("E63238"), gem_lo=rgb("760C16"),
        ),
    }
    p = palettes[variant]

    # Symmetric X distance from center
    ax = np.abs(x - cx)

    # 1. Back Swallowtail Folded Ribbon Wings (symmetric left & right)
    wing_outer = (bw * 0.5 - 3.0) * SS
    wing_inner = (bw * 0.5 - (142.0 if is_victory else 118.0)) * SS
    wing_cy = cy + (10.0 if is_victory else 6.0) * SS
    wing_hh = (44.0 if is_victory else 36.0) * SS
    notch_x = wing_outer - (32.0 if is_victory else 24.0) * SS

    tail_pts = [
        (wing_inner, wing_cy - wing_hh),
        (wing_outer, wing_cy - wing_hh * 0.94),
        (notch_x, wing_cy),
        (wing_outer, wing_cy + wing_hh * 0.94),
        (wing_inner, wing_cy + wing_hh),
    ]
    d_tail = sdf_polygon(ax, y, tail_pts)

    # Tail drop shadow
    d_tail_sh = sdf_polygon(ax, y - 4.0 * SS, tail_pts)
    blend(buf, rgb("04080C"), (1.0 - smoothstep(-2.0 * SS, 5.0 * SS, d_tail_sh)) * 0.36)

    # Tail stroke + gold trim + lacquer body
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_tail - 1.8 * SS))
    tail_rim_col = grad3(t, p["rim_hi"], p["rim_mid"], p["rim_lo"], mid=0.45)
    blend(buf, tail_rim_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_tail))
    d_tail_in = d_tail + 4.4 * SS
    tail_col = p["tail_top"] * (1.0 - t[..., None]) + p["tail_bot"] * t[..., None]
    # Dark 3D fold shadow where tail tucks behind main shield
    fold_sh = np.exp(-((ax - (wing_inner + 32.0 * SS)) / (28.0 * SS)) ** 2) * 0.58
    tail_col = tail_col * (1.0 - fold_sh[..., None])
    blend(buf, tail_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_tail_in))

    # 2. Main Central Sculpted Plaque Shield (chamfered noble hexagon-ribbon silhouette)
    main_hw = (bw * 0.5 - (76.0 if is_victory else 64.0)) * SS
    main_hh = (bh * 0.5 - (18.0 if is_victory else 15.0)) * SS
    main_cy = cy - (3.0 if is_victory else 2.0) * SS
    chamfer_x = (36.0 if is_victory else 30.0) * SS

    # Polygon in half-plane (ax >= 0) mirrored automatically
    shield_pts = [
        (-10.0 * SS, main_cy - main_hh),
        (main_hw - chamfer_x, main_cy - main_hh),
        (main_hw, main_cy - main_hh * 0.44),
        (main_hw, main_cy + main_hh * 0.44),
        (main_hw - chamfer_x, main_cy + main_hh),
        (-10.0 * SS, main_cy + main_hh),
    ]
    d_shield = sdf_polygon(ax, y, shield_pts) - 6.0 * SS  # Soft 6px rounded corners!

    # Main plaque shadow over tails
    d_sh_drop = sdf_polygon(ax, y - 5.0 * SS, shield_pts) - 6.0 * SS
    blend(buf, rgb("04080C"), (1.0 - smoothstep(-1.0 * SS, 6.0 * SS, d_sh_drop)) * 0.48)

    # Outer dark contour
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.9 * SS, d_shield - 2.0 * SS))

    # Sculpted brushed-gold outer bezel (6.5px)
    bez_col = grad3(t * 1.15 - 0.05, p["rim_hi"], p["rim_mid"], p["rim_lo"], mid=0.42)
    glint = np.exp(-((y - (main_cy - main_hh - 2.0 * SS)) / (8.0 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.30)) ** 2)
    bez_col = bez_col + (rgb("FFFFFF") - bez_col) * (glint[..., None] * 0.52)
    blend(buf, bez_col, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_shield))

    # Inner groove stroke
    d_groove = d_shield + 6.2 * SS
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_groove))

    # Deep luminous lacquer face
    d_face = d_shield + 8.0 * SS
    a_face = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_face)
    face_col = grad3(t, p["face_top"], p["face_mid"], p["face_bot"], mid=0.48)
    # Radiant center dome glow (makes title text shine!)
    dome = np.exp(-(((x - cx) / (main_hw * 0.65)) ** 2 + ((y - (main_cy - main_hh * 0.25)) / (main_hh * 0.78)) ** 2))
    face_col = face_col + (p["glow"] - face_col) * (dome[..., None] * (0.28 if is_victory else 0.19))
    # Subtle top curved gloss
    top_sh = np.exp(-((y - (main_cy - main_hh + 10 * SS)) / (7 * SS)) ** 2) * a_face * 0.20
    face_col = face_col + (p["rim_hi"] - face_col) * top_sh[..., None]
    blend(buf, face_col, a_face)

    # Inner golden filigree frame line
    d_fil = d_face + 5.2 * SS
    a_fil = (1.0 - smoothstep(0.0, 1.25 * SS, np.abs(d_fil))) * 0.55
    blend(buf, p["rim_hi"], a_fil)

    # Flanking sculpted gold-gem end medallions strictly inside the left/right border wings!
    # Keep them well outside the stretched center (i.e. ax > bw*0.5 - 140)
    gx = main_hw - 32.0 * SS
    gy = main_cy
    d_med_out = sdf_diamond(ax, y, gx, gy, 14.5 * SS, 14.5 * SS)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.6 * SS, 0.8 * SS, d_med_out - 1.5 * SS))
    blend(buf, bez_col, 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_med_out))
    d_med_gem = sdf_diamond(ax, y, gx, gy, 8.8 * SS, 8.8 * SS)
    gt = np.clip((y - (gy - 8.8 * SS)) / (17.6 * SS), 0.0, 1.0)
    blend(buf, grad3(gt, p["gem_hi"], p["gem_mid"], p["gem_lo"], 0.45), 1.0 - smoothstep(-0.5 * SS, 0.6 * SS, d_med_gem))
    d_med_sp = sdf_circle(ax, y, gx - 2.0 * SS, gy - 2.2 * SS, 2.0 * SS)
    blend(buf, rgb("FFFFFF"), (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_med_sp)) * 0.85)

    # Tiny flanking horizontal accent bars beside each gem
    d_tick = sdf_rrect(ax, y, gx - 20.0 * SS, gy, 4.5 * SS, 1.8 * SS, 1.4 * SS)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_tick)) * 0.82)

    save_img(buf, MODAL_DIR, f"ui_modal_hdr_{variant}.png", bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 3. 雕金翡翠圆牌关闭钮（112×112，替代全游廉价灰色裸叉）
# ═══════════════════════════════════════════════════════════════════════

def make_close_medallion():
    bw, bh = 112, 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    # Soft ground shadow
    blend(buf, rgb("040C10"), (1.0 - smoothstep(-2 * SS, 7 * SS, sdf_circle(x, y, cx, cy + 3 * SS, 47 * SS))) * 0.46)

    # Outer dark stroke
    d_out = sdf_circle(x, y, cx, cy, 46.5 * SS)
    blend(buf, rgb("061419"), 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))

    # Brushed 3D gold rim
    d_rim = sdf_circle(x, y, cx, cy, 44.0 * SS)
    rim_c = grad3(t, rgb("FFF9DC"), rgb("E0B24E"), rgb("8A5C18"), mid=0.42)
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))

    # Inner dark groove + obsidian jade jewel center
    d_grv = sdf_circle(x, y, cx, cy, 37.5 * SS)
    blend(buf, rgb("061419"), 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_grv))

    d_core = sdf_circle(x, y, cx, cy, 35.8 * SS)
    a_core = 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_core)
    core_c = grad3(t, rgb("1E525A"), rgb("11323A"), rgb("091D24"), mid=0.50)
    # Specular glass crescent at top
    gloss = np.exp(-(((x - cx) / (22 * SS)) ** 2 + ((y - (cy - 16 * SS)) / (11 * SS)) ** 2)) * a_core
    core_c = core_c + (rgb("AEFFF0") - core_c) * (gloss[..., None] * 0.34)
    blend(buf, core_c, a_core)

    # Inner subtle gold ring
    d_iring = np.abs(sdf_circle(x, y, cx, cy, 32.5 * SS))
    blend(buf, rgb("E6C26E"), (1.0 - smoothstep(0.0, 1.1 * SS, d_iring)) * 0.45)

    # 4 cardinal micro gold beads on the rim
    for ang in (0, 90, 180, 270):
        rad = math.radians(ang)
        bx, by = cx + math.cos(rad) * 40.8 * SS, cy + math.sin(rad) * 40.8 * SS
        blend(buf, rgb("FFFBE4"), (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, sdf_circle(x, y, bx, by, 2.1 * SS))) * 0.85)

    # Sculpted rounded champagne-gold X cross
    arm = 14.5 * SS
    d_x1 = sdf_segment(x, y, cx - arm, cy - arm, cx + arm, cy + arm) - 3.6 * SS
    d_x2 = sdf_segment(x, y, cx + arm, cy - arm, cx - arm, cy + arm) - 3.6 * SS
    d_x = np.minimum(d_x1, d_x2)
    d_x_sh = np.minimum(
        sdf_segment(x, y - 2.0 * SS, cx - arm, cy - arm, cx + arm, cy + arm) - 3.8 * SS,
        sdf_segment(x, y - 2.0 * SS, cx + arm, cy - arm, cx - arm, cy + arm) - 3.8 * SS,
    )
    blend(buf, rgb("040E12"), (1.0 - smoothstep(-0.6 * SS, 1.4 * SS, d_x_sh)) * 0.72)
    x_col = grad3((y - (cy - arm)) / (2.0 * arm), rgb("FFFDF2"), rgb("F7DC90"), rgb("D49E3C"), mid=0.55)
    blend(buf, x_col, 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_x))

    save_img(buf, MODAL_DIR, "ui_btn_close.png", bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 4. 内凹托盘 / 宣白玉瓷卡 / 深墨青玉卡 / 精英赤金卡 / 战利品卡 / 青玉丝带条
# ═══════════════════════════════════════════════════════════════════════

def make_inner_panel(name: str, bw: int, bh: int, style: str):
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    hw, hh = (bw * 0.5 - 2.0) * SS, (bh * 0.5 - 2.0) * SS

    if style == "well_porcelain":
        r = 22.0 * SS
        # Recessed warm tray: darker top lip, warm sand-ivory recessed well, light bottom lip
        d_out = sdf_rrect(x, y, cx, cy, hw, hh, r)
        rim = grad3(t, rgb("B89E72"), rgb("D4BD90"), rgb("FFF8EA"), mid=0.55)
        blend(buf, rim, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))

        d_in = sdf_rrect(x, y, cx, cy, hw - 2.6 * SS, hh - 2.6 * SS, r - 2.2 * SS)
        a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
        body = grad3(t, rgb("E6DAC2"), rgb("EFE5D1"), rgb("F4ECE0"), mid=0.45)
        # Top inner shadow to sell true recessed depth!
        top_sh = np.exp(-((y - 3.5 * SS) / (8.5 * SS)) ** 2) * a_in * 0.14
        edge_sh = smoothstep(-5.0 * SS, 0.0, d_in) * a_in * 0.07
        body = body * (1.0 - top_sh[..., None] - edge_sh[..., None])
        blend(buf, body, a_in)

    elif style == "card_porcelain":
        r = 22.0 * SS
        # Subtle bottom thickness drop
        d_lip = sdf_rrect(x, y, cx, cy + 1.8 * SS, hw, hh - 0.8 * SS, r)
        blend(buf, rgb("A88C5C"), (1.0 - smoothstep(-0.7 * SS, 0.9 * SS, d_lip)) * 0.65)
        d_rim = sdf_rrect(x, y, cx, cy - 0.4 * SS, hw, hh - 1.2 * SS, r)
        rim_c = grad3(t, rgb("F2DC9E"), rgb("D4B470"), rgb("B28F4E"), mid=0.5)
        blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))
        d_in = sdf_rrect(x, y, cx, cy - 0.4 * SS, hw - 2.8 * SS, hh - 4.0 * SS, r - 2.5 * SS)
        a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
        body = grad3(t, rgb("FDFBF4"), rgb("F7F1E2"), rgb("EFE5CE"), mid=0.5)
        top_hl = np.exp(-((y - 6.0 * SS) / (5.0 * SS)) ** 2) * a_in * 0.45
        body = body + (rgb("FFFFFF") - body) * top_hl[..., None]
        blend(buf, body, a_in)

    elif style in ("card_obsidian", "card_crimson"):
        r = 24.0 * SS
        is_c = (style == "card_crimson")
        stroke = rgb("1A0408") if is_c else rgb("061318")
        rim_hi = rgb("FFF3C4") if is_c else rgb("FFF8D8")
        rim_mid = rgb("E49E38") if is_c else rgb("DFB454")
        rim_lo = rgb("863E12") if is_c else rgb("8C601C")
        bg0 = rgb("5E1520") if is_c else rgb("183E47")
        bg1 = rgb("3A0B14") if is_c else rgb("102932")
        bg2 = rgb("22050B") if is_c else rgb("091A22")
        glow = rgb("FF9048") if is_c else rgb("5CEAC4")

        d_out = sdf_rrect(x, y, cx, cy, hw, hh, r)
        blend(buf, stroke, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))
        d_rim = sdf_rrect(x, y, cx, cy, hw - 1.8 * SS, hh - 1.8 * SS, r - 1.6 * SS)
        rim_c = grad3(t, rim_hi, rim_mid, rim_lo, mid=0.42)
        blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))
        d_grv = sdf_rrect(x, y, cx, cy, hw - 5.2 * SS, hh - 5.2 * SS, r - 4.8 * SS)
        blend(buf, stroke, 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_grv))
        d_in = sdf_rrect(x, y, cx, cy, hw - 6.8 * SS, hh - 6.8 * SS, r - 6.2 * SS)
        a_in = 1.0 - smoothstep(-0.6 * SS, 0.7 * SS, d_in)
        body = grad3(t, bg0, bg1, bg2, mid=0.48)
        dome = np.exp(-(((x - cx) / (w * 0.45)) ** 2 + ((y - h * 0.16) / (h * 0.34)) ** 2))
        body = body + (glow - body) * (dome[..., None] * 0.18)
        blend(buf, body, a_in)
        d_fil = sdf_rrect(x, y, cx, cy, hw - 11.2 * SS, hh - 11.2 * SS, r - 10.0 * SS)
        blend(buf, rim_hi, (1.0 - smoothstep(0.0, 1.15 * SS, np.abs(d_fil))) * 0.34)
        for kx, ky in ((12 * SS, 12 * SS), (w - 12 * SS, 12 * SS), (12 * SS, h - 12 * SS), (w - 12 * SS, h - 12 * SS)):
            blend(buf, rim_hi, (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, sdf_diamond(x, y, kx, ky, 3.6 * SS, 3.6 * SS))) * 0.82)

    elif style in ("loot_card", "loot_card_gold"):
        r = 20.0 * SS
        is_g = (style == "loot_card_gold")
        # Soft bottom lip
        d_lip = sdf_rrect(x, y, cx, cy + 2.0 * SS, hw, hh - 1.0 * SS, r)
        blend(buf, rgb("8F5C12") if is_g else rgb("9C8458"), (1.0 - smoothstep(-0.7 * SS, 0.9 * SS, d_lip)) * 0.75)
        # Beveled gold rim
        d_rim = sdf_rrect(x, y, cx, cy - 0.5 * SS, hw, hh - 1.5 * SS, r)
        rim_c = grad3(
            t,
            rgb("FFFBE0") if is_g else rgb("F6E4B0"),
            rgb("F0B638") if is_g else rgb("D6B672"),
            rgb("B26E12") if is_g else rgb("A68648"),
            mid=0.45,
        )
        blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))
        # Inner card body
        d_in = sdf_rrect(x, y, cx, cy - 0.5 * SS, hw - 3.6 * SS, hh - 5.1 * SS, r - 3.2 * SS)
        a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
        body = grad3(
            t,
            rgb("FFFCEE") if is_g else rgb("FEFCF6"),
            rgb("FBF0CA") if is_g else rgb("F6EFE0"),
            rgb("F1DA98") if is_g else rgb("ECE1C8"),
            mid=0.52,
        )
        # Top warm sunburst glow inside rare/gold card
        dome = np.exp(-(((x - cx) / (w * 0.44)) ** 2 + ((y - h * 0.22) / (h * 0.34)) ** 2))
        body = body + ((rgb("FFFFFF") if is_g else rgb("FFFDF8")) - body) * (dome[..., None] * (0.50 if is_g else 0.30))
        blend(buf, body, a_in)
        # Inner crisp gold highlight
        d_fil = sdf_rrect(x, y, cx, cy - 0.5 * SS, hw - 7.5 * SS, hh - 9.0 * SS, r - 6.6 * SS)
        blend(buf, rgb("F5C44E") if is_g else rgb("D4B678"), (1.0 - smoothstep(0.0, 1.1 * SS, np.abs(d_fil))) * (0.55 if is_g else 0.35))

    elif style == "note_jade":
        r = 18.0 * SS
        d_rim = sdf_rrect(x, y, cx, cy, hw, hh, r)
        rim_c = grad3(t, rgb("AEE0CE"), rgb("7BC2AC"), rgb("5A9E8A"), mid=0.5)
        blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))
        d_in = sdf_rrect(x, y, cx, cy, hw - 2.4 * SS, hh - 2.4 * SS, r - 2.0 * SS)
        a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
        body = grad3(t, rgb("EDF8F3"), rgb("E2F2EB"), rgb("D4EAE0"), mid=0.5)
        top_hl = np.exp(-((y - 5.0 * SS) / (5.0 * SS)) ** 2) * a_in * 0.40
        body = body + (rgb("FFFFFF") - body) * top_hl[..., None]
        blend(buf, body, a_in)

    save_img(buf, MODAL_DIR, name, bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 5. 对称鎏金祥云分隔纹（640×32，非九宫格，preserveAspect=true）
# ═══════════════════════════════════════════════════════════════════════

def make_gold_divider():
    bw, bh = 640, 32
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    ax = np.abs(x - cx)
    buf = np.zeros((h, w, 4), dtype=np.float32)

    # Tapered horizontal filigree line fading smoothly toward both ends
    half_len = 296.0 * SS
    fade = np.clip(1.0 - (ax / half_len) ** 1.6, 0.0, 1.0)
    line_half_h = (1.1 + 1.4 * fade) * SS
    a_line = (1.0 - smoothstep(-0.5 * SS, 0.8 * SS, np.abs(y - cy) - line_half_h)) * fade * 0.90
    line_col = grad3((y - (cy - 3 * SS)) / (6 * SS), rgb("FFF6CE"), rgb("D8A646"), rgb("8F601A"), mid=0.5)
    blend(buf, line_col, a_line)

    # Central faceted gold diamond emblem
    d_dia = sdf_diamond(x, y, cx, cy, 13.0 * SS, 11.5 * SS)
    blend(buf, rgb("6E4610"), (1.0 - smoothstep(-0.5 * SS, 0.8 * SS, d_dia - 1.2 * SS)) * 0.78)
    dia_col = grad3((y - (cy - 11 * SS)) / (22 * SS), rgb("FFFCE4"), rgb("F2BE48"), rgb("A66816"), mid=0.45)
    blend(buf, dia_col, 1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_dia))
    d_inner_dia = sdf_diamond(x, y, cx, cy, 5.5 * SS, 5.0 * SS)
    blend(buf, rgb("FFFFFF"), (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_inner_dia)) * 0.75)

    # Flanking miniature gold pearl dots
    for dx in (28.0 * SS, 44.0 * SS):
        r_dot = (3.4 if dx < 35 * SS else 2.2) * SS
        d_dot = sdf_circle(ax, y, dx, cy, r_dot)
        blend(buf, rgb("7D5012"), (1.0 - smoothstep(-0.4 * SS, 0.7 * SS, d_dot - 0.9 * SS)) * 0.70)
        blend(buf, rgb("FCE292"), 1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_dot))

    save_img(buf, MODAL_DIR, "ui_divider_gold.png", bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 6. 立体切面宝石五角星（144×144：ui_star_lit.png + ui_star_dim.png）
# ═══════════════════════════════════════════════════════════════════════

def make_faceted_stars():
    bw, bh = 144, 144
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5 + 3.0 * SS

    # 5-pointed star vertices (outer R=58, inner r=26)
    R = 58.0 * SS
    r_in = 25.5 * SS
    pts = []
    for i in range(10):
        ang = math.radians(-90 + i * 36)
        rad = R if i % 2 == 0 else r_in
        pts.append((cx + math.cos(ang) * rad, cy + math.sin(ang) * rad))

    d_star = sdf_polygon(x, y, pts) - 2.2 * SS  # Subtle rounded bevel tips!

    # Angle around center for 10 triangular bevel facets
    dx = x - cx
    dy = y - cy
    ang = (np.degrees(np.arctan2(dy, dx)) + 90.0) % 360.0
    sector = np.floor(ang / 36.0).astype(np.int32)  # 0..9
    is_bright_facet = (sector % 2 == 0)
    dist_norm = np.clip(np.sqrt(dx * dx + dy * dy) / R, 0.0, 1.0)

    # --- A. LIT JEWEL GOLD STAR ---
    buf = np.zeros((h, w, 4), dtype=np.float32)
    # Soft outer golden glow
    glow = np.exp(-((np.maximum(d_star, 0.0)) / (11.0 * SS)) ** 2) * 0.42
    blend(buf, rgb("FFCF44"), glow)
    # Deep bronze silhouette border
    blend(buf, rgb("421A04"), 1.0 - smoothstep(-0.7 * SS, 0.9 * SS, d_star - 3.2 * SS))
    # Outer bright gold bevel rim
    rim_c = grad3(y / h, rgb("FFFCE4"), rgb("F5B832"), rgb("A65608"), mid=0.45)
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_star))

    # 10 sculpted 3D faceted triangles meeting at raised center apex!
    d_in = d_star + 4.4 * SS
    a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
    # Sun comes from upper-left -> shade each facet slightly differently by orientation
    facet_sun = np.cos(np.radians(ang + 35.0)) * 0.5 + 0.5
    bright_col = grad3(dist_norm, rgb("FFFEE6"), rgb("FFD854"), rgb("E89A1C"), mid=0.52)
    shadow_col = grad3(dist_norm, rgb("FFE68C"), rgb("E69A20"), rgb("A8580A"), mid=0.52)
    facet_col = np.where(is_bright_facet[..., None], bright_col, shadow_col)
    facet_col = facet_col * (0.90 + 0.16 * facet_sun[..., None])
    # Center radiant jewel apex highlight
    apex = np.exp(-((dist_norm) / 0.24) ** 2) * 0.55
    facet_col = facet_col + (rgb("FFFFFF") - facet_col) * apex[..., None]
    blend(buf, facet_col, a_in)

    # Crisp raised gold ridge lines from center to all 5 outer tips
    for i in range(0, 10, 2):
        d_ridge = sdf_segment(x, y, cx, cy, pts[i][0], pts[i][1])
        blend(buf, rgb("FFFEE8"), (1.0 - smoothstep(0.0, 1.4 * SS, d_ridge)) * a_in * 0.62)

    save_img(buf, MODAL_DIR, "ui_star_lit.png", bw, bh)

    # --- B. DIM RECESSED BRONZE-JADE SOCKET STAR ---
    buf_dim = np.zeros((h, w, 4), dtype=np.float32)
    # Recessed rim highlight at bottom, shadow at top
    rim_dim = grad3(y / h, rgb("0B1820"), rgb("26444E"), rgb("5C8288"), mid=0.55)
    blend(buf_dim, rim_dim, 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_star - 2.0 * SS))
    a_dim = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_star + 2.6 * SS)
    dim_bright = grad3(dist_norm, rgb("1E3944"), rgb("152A33"), rgb("0E1D24"), mid=0.5)
    dim_shadow = grad3(dist_norm, rgb("142830"), rgb("0E1E26"), rgb("09141A"), mid=0.5)
    dim_col = np.where(is_bright_facet[..., None], dim_bright, dim_shadow)
    blend(buf_dim, dim_col, a_dim)
    save_img(buf_dim, MODAL_DIR, "ui_star_dim.png", bw, bh)


# ═══════════════════════════════════════════════════════════════════════
# 7. 全游 100% 同型立体琉璃雕金按钮套件（320×112, border=48,26,48,26）
#    覆盖 plate_success / plate_gold / plate_cream + 新增 ui_btn_crimson / ui_btn_obsidian
# ═══════════════════════════════════════════════════════════════════════

def make_unified_button(out_dir: str, filename: str, variant: str):
    bw, bh = 320, 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    t = y / h
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        # 碧玉琉璃：白字 #FFFBF0 + #0B2B25 描边 -> 对比度 CR > 6.8
        "success": dict(
            stroke=rgb("05221C"),
            rim_hi=rgb("E8FFF6"), rim_mid=rgb("6CE0BE"), rim_lo=rgb("166E59"),
            top=rgb("2EC498"), mid=rgb("188E6D"), bot=rgb("0E5E48"),
            gloss=rgb("D8FFF4"), bounce=rgb("8CF5D4"),
            stud=rgb("E6FFF6"),
        ),
        # 琥珀鎏金（厚重烧金，绝非刺眼浅黄）：白字 #FFFBF0 + #42160C 描边 -> 对比度 CR > 5.8
        "gold": dict(
            stroke=rgb("341404"),
            rim_hi=rgb("FFF9D4"), rim_mid=rgb("F0B642"), rim_lo=rgb("9C540B"),
            top=rgb("EEAF34"), mid=rgb("CE7F16"), bot=rgb("9A4E08"),
            gloss=rgb("FFF8D6"), bounce=rgb("FFDC86"),
            stud=rgb("FFF9D4"),
        ),
        # 宣白玉瓷（次按钮 / 未选中模式）：深墨字 #1C343A -> 对比度 CR > 11.2
        "cream": dict(
            stroke=rgb("5E4624"),
            rim_hi=rgb("FFFDF4"), rim_mid=rgb("DEC284"), rim_lo=rgb("9F7C40"),
            top=rgb("FDF9EE"), mid=rgb("F3E9D2"), bot=rgb("E2D1AE"),
            gloss=rgb("FFFFFF"), bounce=rgb("FFFDF6"),
            stud=rgb("D2AC62"),
        ),
        # 赤金朱砂（精英模式 / 高威压出战 CTA）：白字 #FFFBF0 -> 对比度 CR > 7.5
        "crimson": dict(
            stroke=rgb("260509"),
            rim_hi=rgb("FFF3C4"), rim_mid=rgb("E89E38"), rim_lo=rgb("8E3B10"),
            top=rgb("DC443A"), mid=rgb("B01E24"), bot=rgb("760F17"),
            gloss=rgb("FFD2C8"), bounce=rgb("FFB678"),
            stud=rgb("FFF3C4"),
        ),
        # 玄玉鎏金（深墨次级牌钮 / 失利快捷变强钮）：浅金字 #FFF2C8 -> 对比度 CR > 11.5
        "obsidian": dict(
            stroke=rgb("040F14"),
            rim_hi=rgb("FFF6D2"), rim_mid=rgb("DFB354"), rim_lo=rgb("865C1A"),
            top=rgb("214954"), mid=rgb("14313C"), bot=rgb("0B1E27"),
            gloss=rgb("8CE8D8"), bounce=rgb("E8C672"),
            stud=rgb("FFF4CC"),
        ),
    }
    p = specs[variant]

    hw, hh = (bw * 0.5 - 2.5) * SS, (bh * 0.5 - 3.5) * SS
    r = 26.0 * SS  # Noble sculpted chamfer-feel rounded bevel (scales from 72px up to 820px cleanly!)

    # 1. 3D lower thickness lip (gives true pressable button depth!)
    d_lip = sdf_rrect(x, y, cx, cy + 3.0 * SS, hw, hh, r)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_lip))

    # 2. Outer dark stroke around button body
    d_out = sdf_rrect(x, y, cx, cy - 0.8 * SS, hw, hh, r)
    blend(buf, p["stroke"], 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))

    # 3. Brushed metallic outer rim (4.2px)
    d_rim = sdf_rrect(x, y, cx, cy - 0.8 * SS, hw - 2.0 * SS, hh - 2.0 * SS, r - 1.8 * SS)
    rim_c = grad3(t, p["rim_hi"], p["rim_mid"], p["rim_lo"], mid=0.45)
    top_glint = np.exp(-((y - 4.0 * SS) / (5.0 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.36)) ** 2)
    rim_c = rim_c + (rgb("FFFFFF") - rim_c) * (top_glint[..., None] * 0.40)
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))

    # 4. Glossy jewel glazed core
    d_in = sdf_rrect(x, y, cx, cy - 0.8 * SS, hw - 5.8 * SS, hh - 5.8 * SS, r - 5.0 * SS)
    a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)
    body = grad3(t, p["top"], p["mid"], p["bot"], mid=0.48)

    # Curved upper specular glass dome (softly feathered above text midline so Chinese strokes stay razor-clean!)
    d_gloss = sdf_rrect(x, y, cx, cy - hh * 0.50, hw - 14.0 * SS, hh * 0.32, r * 0.55)
    a_gloss = (1.0 - smoothstep(-2.0 * SS, 7.5 * SS, d_gloss)) * a_in * (0.24 if variant != "cream" else 0.38)
    body = body + (p["gloss"] - body) * a_gloss[..., None]

    # Subtle bottom rim bounce light
    bot_bounce = np.exp(-((y - (cy + hh * 0.70)) / (6.0 * SS)) ** 2) * a_in * 0.20
    body = body + (p["bounce"] - body) * bot_bounce[..., None]
    blend(buf, body, a_in)

    # 5. Delicate inner filigree line + left/right micro-diamond rivets strictly inside left/right border (x < 28px)!
    d_fil = sdf_rrect(x, y, cx, cy - 0.8 * SS, hw - 9.2 * SS, hh - 9.2 * SS, r - 8.0 * SS)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(0.0, 1.05 * SS, np.abs(d_fil))) * (0.34 if variant != "cream" else 0.45))

    ax = np.abs(x - cx)
    stud_x = hw - 17.0 * SS
    d_stud = sdf_diamond(ax, y, stud_x, cy - 0.8 * SS, 4.2 * SS, 4.2 * SS)
    blend(buf, p["stud"], (1.0 - smoothstep(-0.4 * SS, 0.6 * SS, d_stud)) * 0.78)

    save_img(buf, out_dir, filename, bw, bh)


def build_contact_sheet(paths):
    """Build a dark-slate preview contact sheet so we can visually inspect every generated asset."""
    cell_w, cell_h = 340, 220
    cols = 4
    rows = math.ceil(len(paths) / cols)
    sheet = Image.new("RGBA", (cols * cell_w + 24, rows * cell_h + 24), (16, 28, 34, 255))
    draw = ImageDraw.Draw(sheet)
    for idx, p in enumerate(paths):
        r, c = divmod(idx, cols)
        x0 = 12 + c * cell_w
        y0 = 12 + r * cell_h
        draw.rectangle([x0 + 4, y0 + 4, x0 + cell_w - 4, y0 + cell_h - 4], outline=(60, 92, 102, 255), width=1)
        im = Image.open(p).convert("RGBA")
        im.thumbnail((cell_w - 28, cell_h - 42), Image.Resampling.LANCZOS)
        px = x0 + (cell_w - im.width) // 2
        py = y0 + 10 + (cell_h - 42 - im.height) // 2
        sheet.alpha_composite(im, (px, py))
        draw.text((x0 + 12, y0 + cell_h - 24), os.path.basename(p), fill=(240, 226, 184, 255))
    out = "/tmp/xiaochu2_flagship_kit_sheet.png"
    sheet.save(out)
    print(f"\n[PREVIEW] Contact sheet saved -> {out}")


def main():
    print("Building 4x supersampled Flagship Style A Modal & Button Master Art Kit...")
    generated = []
    for v in ("jade", "victory", "elite"):
        make_modal_frame(v)
        generated.append(os.path.join(MODAL_DIR, f"ui_modal_frame_{v}.png"))
    for v in ("jade", "victory", "elite"):
        make_header_ribbon(v)
        generated.append(os.path.join(MODAL_DIR, f"ui_modal_hdr_{v}.png"))

    make_close_medallion()
    generated.append(os.path.join(MODAL_DIR, "ui_btn_close.png"))

    make_inner_panel("ui_well_porcelain.png", 256, 256, "well_porcelain")
    make_inner_panel("ui_card_porcelain.png", 260, 180, "card_porcelain")
    make_inner_panel("ui_card_obsidian.png", 260, 180, "card_obsidian")
    make_inner_panel("ui_card_crimson.png", 260, 180, "card_crimson")
    make_inner_panel("ui_loot_card.png", 200, 220, "loot_card")
    make_inner_panel("ui_loot_card_gold.png", 200, 220, "loot_card_gold")
    make_inner_panel("ui_note_jade.png", 260, 120, "note_jade")
    for n in (
        "ui_well_porcelain.png", "ui_card_porcelain.png", "ui_card_obsidian.png",
        "ui_card_crimson.png", "ui_loot_card.png", "ui_loot_card_gold.png", "ui_note_jade.png",
    ):
        generated.append(os.path.join(MODAL_DIR, n))

    make_gold_divider()
    generated.append(os.path.join(MODAL_DIR, "ui_divider_gold.png"))

    make_faceted_stars()
    generated.append(os.path.join(MODAL_DIR, "ui_star_lit.png"))
    generated.append(os.path.join(MODAL_DIR, "ui_star_dim.png"))

    make_unified_button(BUTTON_DIR, "plate_success.png", "success")
    make_unified_button(BUTTON_DIR, "plate_gold.png", "gold")
    make_unified_button(BUTTON_DIR, "plate_cream.png", "cream")
    make_unified_button(MODAL_DIR, "ui_btn_crimson.png", "crimson")
    make_unified_button(MODAL_DIR, "ui_btn_obsidian.png", "obsidian")
    generated.extend([
        os.path.join(BUTTON_DIR, "plate_success.png"),
        os.path.join(BUTTON_DIR, "plate_gold.png"),
        os.path.join(BUTTON_DIR, "plate_cream.png"),
        os.path.join(MODAL_DIR, "ui_btn_crimson.png"),
        os.path.join(MODAL_DIR, "ui_btn_obsidian.png"),
    ])

    build_contact_sheet(generated)
    print(f"Done! {len(generated)} flagship textures generated.")


if __name__ == "__main__":
    main()
