#!/usr/bin/env python3
"""
生成《灵宠消消塔 2》局内高清晰度 4x 超采手绘感状态 / 表情 / 治疗 / 护盾碎晶特效贴图（RGBA32 256x256）：
全部渲染在 1024x1024 画布并经 Lanczos 4x 下采至 256x256，带深墨轮廓、体积高光与发光晕边，
确保在明亮日光青玉战场上 36~96px 尺寸下 100% 锐利可读、零黑边、零廉价几何感。

输出目录：unity/Assets/Resources/Art/images/fx/status/
同时自动生成亮日光战斗地坪 QA 拼贴图用于人工目检。
"""
import math
import os
from pathlib import Path
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
OUT_DIR = ROOT / "unity/Assets/Resources/Art/images/fx/status"
QA_BG = ROOT / "unity/Assets/Resources/Art/subpackages/pkg-battle/images/bg/battle_wood.jpg"
QA_OUT = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/battle_status_vfx_qa.jpg")

SS = 4  # 4x supersampling (1024 -> 256)
SIZE = 256
CANVAS = SIZE * SS


def new_canvas():
    return Image.new("RGBA", (CANVAS, CANVAS), (0, 0, 0, 0))


def add_soft_glow(base: Image.Image, mask_img: Image.Image, rgb, radius=26, strength=0.65):
    glow = Image.new("RGBA", base.size, (*rgb, 0))
    alpha = mask_img.split()[3].filter(ImageFilter.GaussianBlur(radius))
    alpha = alpha.point(lambda a: int(min(255, a * strength)))
    glow.putalpha(alpha)
    return Image.alpha_composite(glow, base)


def draw_poly_outline(draw, pts, fill, outline, width):
    # Thick smooth outline by offsetting circles/lines + polygon
    if outline and width > 0:
        n = len(pts)
        r = width * 0.5
        for i in range(n):
            p0 = pts[i]
            p1 = pts[(i + 1) % n]
            draw.line([p0, p1], fill=outline, width=int(width))
            draw.ellipse([p0[0] - r, p0[1] - r, p0[0] + r, p0[1] + r], fill=outline)
    if fill:
        draw.polygon(pts, fill=fill)


def draw_thick_curve(draw, pts, color, width):
    r = width * 0.5
    for i in range(len(pts) - 1):
        draw.line([pts[i], pts[i + 1]], fill=color, width=int(width))
    for p in pts:
        draw.ellipse([p[0] - r, p[1] - r, p[0] + r, p[1] + r], fill=color)


def finish(img: Image.Image, name: str):
    out = img.resize((SIZE, SIZE), Image.Resampling.LANCZOS)
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    out.save(OUT_DIR / f"{name}.png", "PNG", optimize=True)
    return out


# 1. 治疗翠玉十字圣光（用于血条上升涌动粒子）
def make_heal_plus():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    arm = 320
    thick = 112
    rad = 52
    # Deep emerald ink outline
    out_img = new_canvas()
    od = ImageDraw.Draw(out_img)
    pad = 24
    od.rounded_rectangle([cx - thick - pad, cy - arm - pad, cx + thick + pad, cy + arm + pad], radius=rad + pad, fill=(10, 74, 42, 255))
    od.rounded_rectangle([cx - arm - pad, cy - thick - pad, cx + arm + pad, cy + thick + pad], radius=rad + pad, fill=(10, 74, 42, 255))
    # Main luminous emerald body
    od.rounded_rectangle([cx - thick, cy - arm, cx + thick, cy + arm], radius=rad, fill=(68, 232, 134, 255))
    od.rounded_rectangle([cx - arm, cy - thick, cx + arm, cy + thick], radius=rad, fill=(68, 232, 134, 255))
    # Inner jade-gold bright core
    in_pad = 30
    od.rounded_rectangle([cx - thick + in_pad, cy - arm + in_pad, cx + thick - in_pad, cy + arm - in_pad], radius=34, fill=(170, 255, 198, 255))
    od.rounded_rectangle([cx - arm + in_pad, cy - thick + in_pad, cx + arm - in_pad, cy + thick - in_pad], radius=34, fill=(170, 255, 198, 255))
    # White specular glint on upper-left arms
    od.rounded_rectangle([cx - thick + 44, cy - arm + 42, cx - 10, cy - 28], radius=20, fill=(245, 255, 248, 240))
    od.rounded_rectangle([cx - arm + 44, cy - thick + 42, cx - 28, cy - 10], radius=20, fill=(245, 255, 248, 240))
    img = add_soft_glow(out_img, out_img, (90, 255, 165), radius=46, strength=0.72)
    return finish(img, "fx_status_heal_plus")


# 2. 眩晕漫画蚊香螺旋 + 星星（怪物头顶显性眩晕表情）
def make_stun_swirl():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    pts = []
    steps = 160
    for i in range(steps):
        t = i / (steps - 1)
        ang = t * 3.05 * 2 * math.pi + 0.3
        r = 28 + t * 330
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    # Dark brown-gold outline
    draw_thick_curve(d, pts, (62, 30, 8, 255), 86)
    # Rich amber-gold middle
    draw_thick_curve(d, pts, (255, 198, 42, 255), 54)
    # Bright lemon-white highlight core
    draw_thick_curve(d, pts, (255, 248, 175, 255), 22)
    img = add_soft_glow(img, img, (255, 224, 90), radius=32, strength=0.6)
    return finish(img, "fx_expr_stun_swirl")


# 3. 破防裂盾 + 猩红下降箭头（怪物身上显性破防表情）
def make_def_break():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    # Left half of shattered shield (tilted & separated left-down)
    left_pts = [
        (cx - 26, cy - 310),
        (cx - 280, cy - 230),
        (cx - 255, cy + 45),
        (cx - 90, cy + 255),
        (cx - 34, cy + 295),
        (cx - 70, cy + 120),
        (cx - 18, cy + 10),
        (cx - 64, cy - 125),
    ]
    # Right half of shattered shield (tilted & separated right-up)
    right_pts = [
        (cx + 38, cy - 320),
        (cx + 286, cy - 235),
        (cx + 260, cy + 40),
        (cx + 98, cy + 250),
        (cx + 36, cy + 292),
        (cx + 6, cy + 122),
        (cx + 58, cy + 12),
        (cx + 12, cy - 122),
    ]
    # Draw dark outline + fiery crimson-orange cracked shield halves
    draw_poly_outline(d, left_pts, (238, 92, 54, 255), (48, 14, 12, 255), 34)
    draw_poly_outline(d, right_pts, (218, 66, 44, 255), (48, 14, 12, 255), 34)
    # Inner metallic highlight bevels
    l_in = [(x + 22, y + 18) for (x, y) in left_pts[:4]]
    d.polygon([l_in[0], l_in[1], (cx - 170, cy - 45), (cx - 65, cy - 140)], fill=(255, 198, 138, 220))
    r_in = [(x - 22, y + 18) for (x, y) in right_pts[:4]]
    d.polygon([r_in[0], r_in[1], (cx + 180, cy - 55), (cx + 52, cy - 145)], fill=(255, 168, 120, 200))
    # Bright jagged fracture flash down the crack
    crack = [(cx + 4, cy - 325), (cx - 26, cy - 125), (cx + 20, cy + 10), (cx - 32, cy + 122), (cx + 2, cy + 315)]
    draw_thick_curve(d, crack, (255, 242, 168, 255), 26)
    draw_thick_curve(d, crack, (255, 255, 240, 255), 10)
    # Prominent crimson-gold DOWN arrow in bottom-right corner
    ax, ay = cx + 235, cy + 210
    arrow_pts = [
        (ax - 54, ay - 130), (ax + 54, ay - 130),
        (ax + 54, ay - 10), (ax + 126, ay - 10),
        (ax, ay + 148),
        (ax - 126, ay - 10), (ax - 54, ay - 10),
    ]
    draw_poly_outline(d, arrow_pts, (255, 76, 62, 255), (48, 10, 10, 255), 32)
    inner_arrow = [
        (ax - 24, ay - 102), (ax + 24, ay - 102),
        (ax + 24, ay + 6), (ax + 68, ay + 6),
        (ax, ay + 96),
        (ax - 68, ay + 6), (ax - 24, ay + 6),
    ]
    d.polygon(inner_arrow, fill=(255, 228, 146, 255))
    img = add_soft_glow(img, img, (255, 104, 56), radius=34, strength=0.62)
    return finish(img, "fx_expr_def_break")


# 4. 灼烧炽烈灵焰表情（怪物持续掉血缠身火舌）
def make_burn_flame():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2 + 40
    # Outer dark-red flame tongue
    outer = [
        (cx, cy - 410),
        (cx + 105, cy - 220),
        (cx + 235, cy - 290),
        (cx + 290, cy - 60),
        (cx + 255, cy + 185),
        (cx + 120, cy + 315),
        (cx - 120, cy + 315),
        (cx - 260, cy + 175),
        (cx - 285, cy - 40),
        (cx - 210, cy - 240),
        (cx - 105, cy - 160),
    ]
    draw_poly_outline(d, outer, (242, 74, 34, 255), (68, 14, 10, 255), 36)
    # Mid orange-gold flame
    mid = [
        (cx, cy - 290),
        (cx + 135, cy - 115),
        (cx + 190, cy + 95),
        (cx + 85, cy + 245),
        (cx - 85, cy + 245),
        (cx - 190, cy + 90),
        (cx - 135, cy - 105),
    ]
    d.polygon(mid, fill=(255, 168, 42, 255))
    # Bright white-yellow core
    core = [
        (cx, cy - 140),
        (cx + 92, cy + 55),
        (cx + 50, cy + 205),
        (cx - 50, cy + 205),
        (cx - 92, cy + 55),
    ]
    d.polygon(core, fill=(255, 248, 178, 255))
    img = add_soft_glow(img, img, (255, 118, 36), radius=42, strength=0.72)
    return finish(img, "fx_expr_burn_flame")


# 5. 威吓/惊恐冷汗水滴 + 感叹（怪物被推迟回合 / 吃破防的显性受惊表情）
def make_shock_sweat():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2 - 40, CANVAS // 2 + 20
    # Glossy teardrop polygon (high-res smooth points)
    drop = []
    # Top tip
    drop.append((cx, cy - 340))
    # Right curve down to round bottom
    for i in range(1, 20):
        t = i / 20.0
        x = cx + math.sin(t * math.pi * 0.5) ** 1.3 * 195
        y = cy - 340 + (t ** 1.25) * 430
        drop.append((x, y))
    # Round bottom arc
    for i in range(25):
        ang = (i / 24.0) * math.pi
        x = cx + math.cos(ang) * 195
        y = cy + 90 + math.sin(ang) * 195
        drop.append((x, y))
    # Left curve back up
    for i in range(1, 20):
        t = 1.0 - i / 20.0
        x = cx - math.sin(t * math.pi * 0.5) ** 1.3 * 195
        y = cy - 340 + (t ** 1.25) * 430
        drop.append((x, y))
    draw_poly_outline(d, drop, (88, 206, 255, 255), (16, 52, 92, 255), 34)
    # Inner lighter blue belly
    d.ellipse([cx - 140, cy - 10, cx + 140, cy + 245], fill=(168, 236, 255, 240))
    # Crisp white specular crescent on upper-left
    d.ellipse([cx - 115, cy - 55, cx - 28, cy + 85], fill=(246, 253, 255, 250))
    d.ellipse([cx - 95, cy + 105, cx - 48, cy + 152], fill=(246, 253, 255, 245))
    # Secondary small droplet on upper right for comic emphasis
    sx, sy = cx + 240, cy - 140
    sdrop = [(sx, sy - 115), (sx + 68, sy + 20), (sx + 48, sy + 72), (sx, sy + 90), (sx - 48, sy + 72), (sx - 68, sy + 20)]
    draw_poly_outline(d, sdrop, (130, 224, 255, 255), (16, 52, 92, 255), 24)
    d.ellipse([sx - 32, sy - 6, sx - 6, sy + 36], fill=(250, 254, 255, 245))
    img = add_soft_glow(img, img, (110, 220, 255), radius=34, strength=0.6)
    return finish(img, "fx_expr_shock_sweat")


# 6. 狂暴/蓄力经典猩红青筋怒标（💢 怪物狂暴/蓄力头顶怒火表情）
def make_anger_vein():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    # 4 corner curved L-brackets facing center (classic anime 💢)
    quads = [(-1, -1), (1, -1), (1, 1), (-1, 1)]
    for sx, sy in quads:
        pts = [
            (cx + sx * 84, cy + sy * 330),
            (cx + sx * 86, cy + sy * 155),
            (cx + sx * 155, cy + sy * 86),
            (cx + sx * 330, cy + sy * 84),
        ]
        draw_thick_curve(d, pts, (62, 10, 12, 255), 112)
        draw_thick_curve(d, pts, (242, 46, 46, 255), 68)
        draw_thick_curve(d, pts, (255, 168, 122, 255), 24)
    img = add_soft_glow(img, img, (255, 62, 46), radius=40, strength=0.7)
    return finish(img, "fx_expr_anger_vein")


# 7. 全队增伤烈金双升箭/战刃徽记（全队攻击增益特效）
def make_atk_up():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    # Two stacked bold upward chevrons (golden-crimson power surge)
    for dy, scale, fill_c, core_c in [
        (-130, 1.0, (255, 182, 46, 255), (255, 250, 198, 255)),
        (130, 0.88, (255, 118, 42, 255), (255, 228, 138, 255)),
    ]:
        w = 310 * scale
        h = 195 * scale
        t = 88 * scale
        pts = [
            (cx, cy + dy - h),
            (cx + w, cy + dy + h * 0.45),
            (cx + w - t, cy + dy + h * 0.45 + t * 0.72),
            (cx, cy + dy - h + t * 1.15),
            (cx - w + t, cy + dy + h * 0.45 + t * 0.72),
            (cx - w, cy + dy + h * 0.45),
        ]
        draw_poly_outline(d, pts, fill_c, (68, 24, 8, 255), 34)
        # Inner bright spine
        in_pts = [
            (cx, cy + dy - h + 28),
            (cx + w * 0.76, cy + dy + h * 0.40),
            (cx, cy + dy - h + t * 0.85),
            (cx - w * 0.76, cy + dy + h * 0.40),
        ]
        d.polygon(in_pts, fill=core_c)
    img = add_soft_glow(img, img, (255, 186, 52), radius=40, strength=0.72)
    return finish(img, "fx_status_atk_up")


# 8. 必暴击璀璨四角金芒星（暴击增益特效）
def make_crit_star():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    pts = []
    for i in range(16):
        ang = i * (math.pi / 8.0) - math.pi / 2.0
        if i % 4 == 0:
            r = 395
        elif i % 2 == 0:
            r = 210
        else:
            r = 105
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    draw_poly_outline(d, pts, (255, 212, 48, 255), (78, 34, 8, 255), 32)
    in_pts = []
    for i in range(8):
        ang = i * (math.pi / 4.0) - math.pi / 2.0
        r = 270 if i % 2 == 0 else 80
        in_pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    d.polygon(in_pts, fill=(255, 253, 216, 255))
    img = add_soft_glow(img, img, (255, 226, 78), radius=44, strength=0.78)
    return finish(img, "fx_status_crit_star")


# 9. 转珠延时翡翠沙漏/灵钟（转珠时间延长增益）
def make_time_up():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    # Hourglass glass body
    glass = [
        (cx - 210, cy - 290), (cx + 210, cy - 290),
        (cx + 52, cy), (cx + 210, cy + 290),
        (cx - 210, cy + 290), (cx - 52, cy),
    ]
    draw_poly_outline(d, glass, (84, 232, 198, 235), (12, 54, 48, 255), 34)
    # Glowing emerald sand top & bottom
    d.polygon([(cx - 125, cy - 180), (cx + 125, cy - 180), (cx, cy - 18)], fill=(196, 255, 216, 255))
    d.polygon([(cx, cy + 48), (cx + 150, cy + 250), (cx - 150, cy + 250)], fill=(120, 255, 190, 255))
    d.line([(cx, cy - 12), (cx, cy + 68)], fill=(238, 255, 240, 255), width=22)
    # Top & bottom golden jade caps
    for cap_y in (cy - 318, cy + 278):
        d.rounded_rectangle([cx - 265, cap_y - 42, cx + 265, cap_y + 42], radius=34, fill=(242, 198, 86, 255), outline=(44, 26, 8, 255), width=24)
        d.rounded_rectangle([cx - 220, cap_y - 20, cx + 180, cap_y + 2], radius=12, fill=(255, 244, 188, 220))
    img = add_soft_glow(img, img, (92, 246, 200), radius=38, strength=0.68)
    return finish(img, "fx_status_time_up")


# 10. 降攻/虚弱暗紫下降双箭（我方减益）
def make_debuff_down():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    for dy, scale, fill_c, core_c in [
        (-125, 0.88, (162, 86, 242, 255), (232, 196, 255, 255)),
        (135, 1.0, (198, 72, 236, 255), (246, 212, 255, 255)),
    ]:
        w = 300 * scale
        h = 190 * scale
        t = 86 * scale
        pts = [
            (cx, cy + dy + h),
            (cx + w, cy + dy - h * 0.45),
            (cx + w - t, cy + dy - h * 0.45 - t * 0.72),
            (cx, cy + dy + h - t * 1.15),
            (cx - w + t, cy + dy - h * 0.45 - t * 0.72),
            (cx - w, cy + dy - h * 0.45),
        ]
        draw_poly_outline(d, pts, fill_c, (34, 10, 58, 255), 34)
        in_pts = [
            (cx, cy + dy + h - 28),
            (cx + w * 0.74, cy + dy - h * 0.38),
            (cx, cy + dy + h - t * 0.85),
            (cx - w * 0.74, cy + dy - h * 0.38),
        ]
        d.polygon(in_pts, fill=core_c)
    img = add_soft_glow(img, img, (192, 92, 255), radius=38, strength=0.66)
    return finish(img, "fx_status_debuff_down")


# 11. 封技封印锁（封技灵宠头顶符锁）
def make_seal_lock():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2 + 50
    # Shackle arc
    shackle = []
    for i in range(36):
        ang = math.pi + (i / 35.0) * math.pi
        shackle.append((cx + math.cos(ang) * 165, cy - 115 + math.sin(ang) * 195))
    shackle.insert(0, (cx - 165, cy - 20))
    shackle.append((cx + 165, cy - 20))
    draw_thick_curve(d, shackle, (38, 12, 54, 255), 96)
    draw_thick_curve(d, shackle, (238, 188, 96, 255), 54)
    draw_thick_curve(d, shackle, (255, 240, 184, 255), 20)
    # Padlock body
    d.rounded_rectangle([cx - 245, cy - 70, cx + 245, cy + 285], radius=64, fill=(136, 44, 184, 255), outline=(36, 10, 52, 255), width=32)
    d.rounded_rectangle([cx - 205, cy - 32, cx + 205, cy + 246], radius=44, fill=(182, 74, 224, 255), outline=(245, 200, 106, 255), width=16)
    # Keyhole
    d.ellipse([cx - 52, cy + 26, cx + 52, cy + 130], fill=(34, 10, 48, 255))
    d.polygon([(cx - 32, cy + 96), (cx + 32, cy + 96), (cx + 46, cy + 208), (cx - 46, cy + 208)], fill=(34, 10, 48, 255))
    d.ellipse([cx - 34, cy + 44, cx + 34, cy + 112], fill=(255, 228, 132, 255))
    img = add_soft_glow(img, img, (206, 98, 255), radius=36, strength=0.65)
    return finish(img, "fx_status_seal_lock")


# 12. 护盾六角玄冰灵晶（用于 3D 绕体符晶 & 破盾 8 向抛飞碎片）
def make_shield_shard():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    pts = [
        (cx, cy - 360),
        (cx + 225, cy - 135),
        (cx + 185, cy + 190),
        (cx, cy + 360),
        (cx - 185, cy + 190),
        (cx - 225, cy - 135),
    ]
    draw_poly_outline(d, pts, (88, 224, 255, 255), (14, 72, 110, 255), 32)
    # Faceted crystal shading
    d.polygon([(cx, cy - 315), (cx + 180, cy - 120), (cx, cy + 10), (cx - 180, cy - 120)], fill=(194, 248, 255, 245))
    d.polygon([(cx, cy - 315), (cx, cy + 10), (cx - 180, cy - 120)], fill=(242, 254, 255, 250))
    d.polygon([(cx, cy + 10), (cx + 150, cy + 165), (cx, cy + 315)], fill=(54, 178, 232, 235))
    # Gold rune diamond core
    core = [(cx, cy - 110), (cx + 76, cy), (cx, cy + 110), (cx - 76, cy)]
    draw_poly_outline(d, core, (255, 236, 152, 255), (18, 92, 132, 255), 14)
    img = add_soft_glow(img, img, (112, 236, 255), radius=42, strength=0.75)
    return finish(img, "fx_status_shield_shard")


# 13. 中毒紫毒水滴（我方中毒减益）
def make_poison_drop():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2 + 30
    drop = [(cx, cy - 340)]
    for i in range(1, 18):
        t = i / 18.0
        drop.append((cx + (math.sin(t * math.pi * 0.5) ** 1.25) * 210, cy - 340 + (t ** 1.2) * 430))
    for i in range(25):
        ang = (i / 24.0) * math.pi
        drop.append((cx + math.cos(ang) * 210, cy + 90 + math.sin(ang) * 210))
    for i in range(1, 18):
        t = 1.0 - i / 18.0
        drop.append((cx - (math.sin(t * math.pi * 0.5) ** 1.25) * 210, cy - 340 + (t ** 1.2) * 430))
    draw_poly_outline(d, drop, (162, 62, 236, 255), (36, 10, 56, 255), 34)
    # Toxic neon-green inner bubbles
    d.ellipse([cx - 120, cy + 20, cx + 24, cy + 164], fill=(124, 242, 118, 230))
    d.ellipse([cx + 22, cy + 124, cx + 118, cy + 220], fill=(158, 255, 140, 225))
    d.ellipse([cx - 102, cy - 44, cx - 32, cy + 56], fill=(246, 228, 255, 235))
    img = add_soft_glow(img, img, (176, 82, 255), radius=38, strength=0.68)
    return finish(img, "fx_status_poison_drop")


# 14. 禁疗碎心（我方禁疗挂于英雄血条）
def make_heal_block():
    img = new_canvas()
    d = ImageDraw.Draw(img)
    cx, cy = CANVAS // 2, CANVAS // 2
    # Parametric heart polygon
    heart = []
    for i in range(64):
        t = (i / 64.0) * 2 * math.pi
        hx = 16 * (math.sin(t) ** 3)
        hy = -(13 * math.cos(t) - 5 * math.cos(2 * t) - 2 * math.cos(3 * t) - math.cos(4 * t))
        heart.append((cx + hx * 19.5, cy + hy * 19.5 - 24))
    draw_poly_outline(d, heart, (132, 72, 168, 255), (36, 12, 48, 255), 34)
    # Jagged dark crack down center
    crack = [(cx + 8, cy - 165), (cx - 42, cy - 40), (cx + 34, cy + 55), (cx - 12, cy + 255)]
    draw_thick_curve(d, crack, (28, 8, 38, 255), 42)
    # Bold crimson diagonal slash across heart
    slash = [(cx - 310, cy - 290), (cx + 310, cy + 290)]
    draw_thick_curve(d, slash, (44, 10, 14, 255), 96)
    draw_thick_curve(d, slash, (246, 68, 88, 255), 54)
    draw_thick_curve(d, slash, (255, 198, 206, 255), 18)
    img = add_soft_glow(img, img, (230, 72, 130), radius=34, strength=0.62)
    return finish(img, "fx_status_heal_block")


def main():
    makers = [
        ("heal_plus", make_heal_plus),
        ("stun_swirl", make_stun_swirl),
        ("def_break", make_def_break),
        ("burn_flame", make_burn_flame),
        ("shock_sweat", make_shock_sweat),
        ("anger_vein", make_anger_vein),
        ("atk_up", make_atk_up),
        ("crit_star", make_crit_star),
        ("time_up", make_time_up),
        ("debuff_down", make_debuff_down),
        ("seal_lock", make_seal_lock),
        ("shield_shard", make_shield_shard),
        ("poison_drop", make_poison_drop),
        ("heal_block", make_heal_block),
    ]
    results = [(k, fn()) for k, fn in makers]
    print(f"[status-vfx] Generated {len(results)} RGBA32 256x256 sprites -> {OUT_DIR}")

    # Sunlit battle ground QA collage
    if QA_BG.exists():
        bg = Image.open(QA_BG).convert("RGBA").resize((1024, 768), Image.Resampling.LANCZOS)
    else:
        bg = Image.new("RGBA", (1024, 768), (195, 224, 212, 255))
    cols = 5
    cell = 180
    pad_x = (1024 - cols * cell) // 2
    pad_y = 64
    for idx, (k, sp) in enumerate(results):
        r, c = divmod(idx, cols)
        x = pad_x + c * cell + (cell - 136) // 2
        y = pad_y + r * 220
        sp_s = sp.resize((136, 136), Image.Resampling.LANCZOS)
        bg.alpha_composite(sp_s, (x, y))
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)
    bg.convert("RGB").save(QA_OUT, "JPEG", quality=92)
    print(f"[status-vfx] Sunlit arena QA collage -> {QA_OUT}")


if __name__ == "__main__":
    main()
