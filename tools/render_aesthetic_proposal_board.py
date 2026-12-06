#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Render a crisp Before-vs-After visual specimen board for xiaochu2 Aesthetic & Typography Upgrade Proposal."""
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont, ImageFilter

OUT = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/aesthetic_proposal/typography_and_palette_before_after.jpg")
OUT.parent.mkdir(parents=True, exist_ok=True)

BATTLE_BG = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg/battle_wood.jpg")
OLD_COMBO_8 = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/combo/combo_digit_gold_8.png")
OLD_BTN_GOLD = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/images/ui/button/plate_gold.png")
OLD_BTN_GREEN = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/images/ui/button/plate_success.png")
OLD_PLAQUE = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/images/ui/plaque/title.png")
OLD_NAV = Path("/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/images/ui/bar/nav_bottom.png")

F_WENKAI = "/Users/huyi/dk_proj/xiaochu2/fonts_tmp/LXGWWenKai-Regular.ttf"
F_MASHAN = "/Users/huyi/dk_proj/xiaochu2/fonts_tmp/MaShanZheng-Regular.ttf"
F_SMILEY = "/Users/huyi/dk_proj/srpg-rosa/tools/font-src/SmileySans-Oblique.ttf"
F_SERIF_BLK = "/Users/huyi/Library/Fonts/NotoSerifCJKsc-Black.otf"
F_SERIF_BLD = "/Users/huyi/Library/Fonts/NotoSerifCJKsc-Bold.otf"
F_SANS_BLD = "/Users/huyi/Library/Fonts/NotoSansCJKsc-Bold.otf"
F_SANS_MED = "/Users/huyi/Library/Fonts/NotoSansCJKsc-Medium.otf"
F_SANS_BLK = "/Users/huyi/Library/Fonts/NotoSansCJKsc-Black.otf"


def render_sculpted_numeral(text: str, font_path: str, size: int, top_rgb, mid_rgb, bot_rgb, stroke_rgb, glow_rgb, stroke_w=5, shadow_off=(0, 6)) -> Image.Image:
    """Render commercial AAA sculpted metallic gradient + specular highlight + thick ink stroke + drop shadow combat numeral."""
    font = ImageFont.truetype(font_path, size)
    pad = stroke_w * 3 + 20
    tmp = Image.new("RGBA", (1, 1), (0, 0, 0, 0))
    bb = ImageDraw.Draw(tmp).textbbox((0, 0), text, font=font)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    w, h = tw + pad * 2, th + pad * 2
    ox, oy = pad - bb[0], pad - bb[1]

    # 1. Core mask
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).text((ox, oy), text, font=font, fill=255)

    # 2. Outer soft energy glow
    glow_mask = mask.filter(ImageFilter.MaxFilter(stroke_w * 2 + 1)).filter(ImageFilter.GaussianBlur(7))
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    glow_layer = Image.new("RGBA", (w, h), (*glow_rgb, 0))
    g_arr = np.asarray(glow_mask, np.float32) * 0.52
    glow_layer.putalpha(Image.fromarray(np.clip(g_arr, 0, 255).astype(np.uint8)))
    canvas = Image.alpha_composite(canvas, glow_layer)

    # 3. Hard offset drop shadow (depth extrusion!)
    ext_mask = mask.filter(ImageFilter.MaxFilter(stroke_w * 2 + 1))
    shadow = Image.new("RGBA", (w, h), (10, 14, 18, 0))
    shadow.putalpha(ext_mask.point(lambda p: int(p * 0.88)))
    canvas.alpha_composite(shadow, shadow_off)

    # 4. Crisp thick ink stroke (8-dir clean dilation, zero broken corners!)
    stroke_layer = Image.new("RGBA", (w, h), (*stroke_rgb, 255))
    stroke_layer.putalpha(ext_mask)
    canvas = Image.alpha_composite(canvas, stroke_layer)

    # 5. Vertical 3-stop metallic gradient fill + razor top highlight band
    grad = np.zeros((h, w, 4), np.uint8)
    y0, y1 = max(0, pad), min(h - 1, pad + th)
    span = max(1, y1 - y0)
    for y in range(h):
        t = np.clip((y - y0) / span, 0.0, 1.0)
        if t < 0.45:
            u = t / 0.45
            col = [int(top_rgb[c] * (1 - u) + mid_rgb[c] * u) for c in range(3)]
        else:
            u = (t - 0.45) / 0.55
            col = [int(mid_rgb[c] * (1 - u) + bot_rgb[c] * u) for c in range(3)]
        # Crisp metallic glint stripe near 28% height
        if 0.16 <= t <= 0.28:
            col = [min(255, int(col[c] * 0.65 + 255 * 0.35)) for c in range(3)]
        grad[y, :, :3] = col
        grad[y, :, 3] = 255
    fill_im = Image.fromarray(grad, "RGBA")
    fill_im.putalpha(mask)
    canvas = Image.alpha_composite(canvas, fill_im)
    return canvas


def draw_legacy_outline_text(im: Image.Image, xy, text, font, fill, stroke, r=2):
    dr = ImageDraw.Draw(im)
    x, y = xy
    # Simulate Unity Legacy UI.Text 4-corner Outline defect
    for dx, dy in [(-r, -r), (r, -r), (-r, r), (r, r)]:
        dr.text((x + dx, y + dy), text, font=font, fill=stroke)
    dr.text((x, y), text, font=font, fill=fill)


def draw_new_jade_btn(canvas: Image.Image, box, label, fill_top, fill_bot, border_col, text_col, font):
    x0, y0, x1, y1 = box
    w, h = x1 - x0, y1 - y0
    btn = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    arr = np.zeros((h, w, 4), np.uint8)
    for y in range(h):
        t = y / max(1, h - 1)
        arr[y, :, :3] = [int(fill_top[c] * (1 - t) + fill_bot[c] * t) for c in range(3)]
        arr[y, :, 3] = 255
    grad = Image.fromarray(arr, "RGBA")
    rmask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(rmask).rounded_rectangle((0, 0, w - 1, h - 1), radius=14, fill=255)
    grad.putalpha(rmask)
    dr = ImageDraw.Draw(grad)
    # Subtle top bevel sheen + crisp champagne gold double hairline
    dr.rounded_rectangle((1, 1, w - 2, h - 2), radius=13, outline=border_col, width=2)
    dr.rounded_rectangle((5, 5, w - 6, h - 6), radius=10, outline=(*border_col[:3], 95), width=1)
    # Delicate diamond accents on left & right ends (matching loading bar_slot_jade_gold!)
    cy = h // 2
    for cx in (14, w - 14):
        dr.polygon([(cx, cy - 5), (cx + 5, cy), (cx, cy + 5), (cx - 5, cy)], fill=(243, 221, 160, 240))
    bb = dr.textbbox((0, 0), label, font=font)
    tw, th = bb[2] - bb[0], bb[3] - bb[1]
    dr.text(((w - tw) // 2 - bb[0], (h - th) // 2 - bb[1] - 1), label, font=font, fill=text_col)
    canvas.alpha_composite(grad, (x0, y0))


def main():
    W, H = 1600, 1510
    canvas = Image.new("RGBA", (W, H), (14, 24, 30, 255))
    dr = ImageDraw.Draw(canvas)

    f_hdr = ImageFont.truetype(F_SERIF_BLK, 36)
    f_sub = ImageFont.truetype(F_SANS_MED, 21)
    f_sec = ImageFont.truetype(F_SERIF_BLD, 27)
    f_cap = ImageFont.truetype(F_SANS_BLD, 20)
    f_small = ImageFont.truetype(F_SANS_MED, 17)

    # Top Title Banner
    dr.rectangle((0, 0, W, 108), fill=(11, 22, 28, 255))
    dr.line((40, 107, W - 40, 107), fill=(217, 182, 107, 180), width=2)
    dr.text((48, 20), "《灵宠消消塔》全局审美、字体与战斗打击数字升级定标样张", font=f_hdr, fill=(245, 232, 198, 255))
    dr.text((48, 68), "锚定基准：青玉鎏金 · 现代新国风仙侠（与已上线 v2.0.1 启动页 & v2.0.5 战斗舞台 100% 同源）", font=f_sub, fill=(142, 204, 190, 255))

    # Column Headers
    # Left = BEFORE (x=36..784), Right = AFTER (x=816..1564)
    dr.rounded_rectangle((36, 126, 784, 174), radius=10, fill=(88, 34, 34, 230), outline=(210, 96, 86, 220), width=2)
    dr.text((54, 138), "BEFORE 旧版痛点（6套风格割裂 · 土黄羊皮纸 · 细楷打架）", font=ImageFont.truetype(F_SERIF_BLD, 24), fill=(255, 224, 216, 255))
    dr.rounded_rectangle((816, 126, 1564, 174), radius=10, fill=(18, 62, 58, 240), outline=(217, 182, 107, 240), width=2)
    dr.text((834, 138), "AFTER 新版定标（青玉鎏金 · 剑锋打击数字 · 思源宋黑体系）", font=ImageFont.truetype(F_SERIF_BLD, 24), fill=(247, 236, 202, 255))

    # ==================== ROW 1: COMBAT DAMAGE NUMBERS & COMBO OVER REAL BATTLE GROUND ====================
    y1 = 192
    bh = 430
    bg_crop = Image.open(BATTLE_BG).convert("RGB").crop((120, 280, 1080, 860)).resize((748, bh), Image.Resampling.LANCZOS).convert("RGBA")

    # Left battle box (OLD)
    left_b = bg_crop.copy()
    ld = ImageDraw.Draw(left_b)
    ld.rectangle((0, 0, 748, 36), fill=(18, 20, 24, 180))
    ld.text((16, 8), "1. 战斗打击数字与连击字（旧：霞鹜细楷 + Legacy 4向描边 + 糖果圆8）", font=f_small, fill=(255, 204, 188, 255))
    f_old_dmg = ImageFont.truetype(F_WENKAI, 58)
    f_old_crit = ImageFont.truetype(F_WENKAI, 76)
    f_old_cap = ImageFont.truetype(F_WENKAI, 30)
    f_old_mashan = ImageFont.truetype(F_MASHAN, 42)
    draw_legacy_outline_text(left_b, (48, 86), "1,284", f_old_dmg, (255, 220, 110, 255), (74, 40, 6, 255), r=3)
    draw_legacy_outline_text(left_b, (250, 74), "4,960", f_old_crit, (255, 253, 240, 255), (140, 16, 54, 255), r=3)
    draw_legacy_outline_text(left_b, (475, 86), "克", f_old_cap, (255, 224, 102, 255), (90, 40, 0, 255), r=2)
    draw_legacy_outline_text(left_b, (70, 205), "总伤害", f_old_cap, (255, 242, 200, 255), (77, 10, 16, 255), r=2)
    draw_legacy_outline_text(left_b, (56, 240), "18,520", f_old_crit, (255, 196, 77, 255), (82, 31, 6, 255), r=3)
    draw_legacy_outline_text(left_b, (370, 205), "+680", f_old_dmg, (111, 216, 106, 255), (16, 16, 16, 255), r=2)
    draw_legacy_outline_text(left_b, (55, 345), "炽羽火狐 · 凤凰天翔", f_old_mashan, (255, 240, 190, 255), (56, 20, 8, 255), r=2)
    if OLD_COMBO_8.exists():
        c8 = Image.open(OLD_COMBO_8).convert("RGBA").resize((120, 134), Image.Resampling.LANCZOS)
        left_b.alpha_composite(c8, (560, 160))
        ld.text((538, 304), "↑ 肥圆糖果连击字", font=f_small, fill=(255, 210, 190, 255))
    ld.rectangle((0, bh - 34, 748, bh), fill=(72, 22, 22, 215))
    ld.text((16, bh - 26), "病灶：细楷像火柴棍毫无打击力量；4向描边四角断裂发虚；糖果连击字画风彻底跳戏", font=f_small, fill=(255, 218, 210, 255))
    canvas.alpha_composite(left_b, (36, y1))

    # Right battle box (NEW SCULPTED XIANXIA BLADE NUMERALS)
    right_b = bg_crop.copy()
    rd = ImageDraw.Draw(right_b)
    rd.rectangle((0, 0, 748, 36), fill=(12, 28, 34, 205))
    rd.text((16, 8), "1. 新版剑锋鎏金雕刻打击数字（8°速度斜切 · 金属纵深渐变 · 厚墨轮廓）", font=f_small, fill=(182, 242, 226, 255))

    # Normal Fire hit
    n_fire = render_sculpted_numeral("1,284", F_SMILEY, 68, (255, 245, 200), (255, 134, 64), (218, 42, 34), (58, 12, 16), (255, 110, 48), stroke_w=5)
    right_b.alpha_composite(n_fire, (24, 58))
    # Crit Gold-White-Crimson Mega hit
    n_crit = render_sculpted_numeral("4,960!", F_SMILEY, 86, (255, 255, 248), (255, 222, 118), (242, 118, 32), (62, 18, 8), (255, 206, 86), stroke_w=6)
    right_b.alpha_composite(n_crit, (238, 44))
    # Sculpted badge "暴击 · 克制"
    b_crit = render_sculpted_numeral("暴击·克", F_SERIF_BLK, 28, (255, 252, 228), (255, 218, 108), (222, 138, 36), (52, 18, 8), (255, 198, 72), stroke_w=4, shadow_off=(0, 3))
    right_b.alpha_composite(b_crit, (505, 62))

    # Turn Total Mega Sculpted Jade-Gold
    t_cap = render_sculpted_numeral("总伤害", F_SERIF_BLK, 26, (248, 252, 244), (178, 242, 218), (74, 188, 158), (12, 36, 40), (88, 232, 196), stroke_w=4, shadow_off=(0, 3))
    right_b.alpha_composite(t_cap, (40, 178))
    n_tot = render_sculpted_numeral("18,520", F_SMILEY, 92, (255, 255, 244), (255, 228, 132), (228, 146, 36), (34, 22, 10), (255, 212, 92), stroke_w=6)
    right_b.alpha_composite(n_tot, (24, 206))

    # Heal Jade
    n_heal = render_sculpted_numeral("+680", F_SMILEY, 62, (238, 255, 242), (112, 242, 168), (26, 172, 108), (10, 44, 30), (68, 236, 156), stroke_w=5)
    right_b.alpha_composite(n_heal, (336, 206))

    # New Blade Combo "8 连击"
    n_c8 = render_sculpted_numeral("8", F_SMILEY, 112, (255, 254, 240), (248, 216, 112), (214, 128, 30), (22, 34, 42), (82, 232, 206), stroke_w=6)
    n_cl = render_sculpted_numeral("连击", F_SERIF_BLK, 38, (238, 255, 248), (132, 238, 212), (48, 174, 154), (12, 34, 40), (72, 236, 204), stroke_w=4)
    right_b.alpha_composite(n_c8, (538, 148))
    right_b.alpha_composite(n_cl, (618, 226))

    # Skill Callout in NotoSerifBlack
    sk_call = render_sculpted_numeral("炽羽火狐 · 凤凰天翔", F_SERIF_BLK, 36, (255, 252, 240), (246, 218, 142), (212, 152, 68), (18, 30, 36), (240, 186, 76), stroke_w=4, shadow_off=(0, 4))
    right_b.alpha_composite(sk_call, (30, 326))

    rd.rectangle((0, bh - 34, 748, bh), fill=(12, 48, 44, 228))
    rd.text((16, bh - 26), "升级：高精烘焙精灵字表（0-9/符号/徽章）+ 思源宋特粗招式名，亮底锐利零断边！", font=f_small, fill=(214, 252, 238, 255))
    canvas.alpha_composite(right_b, (816, y1))

    # ==================== ROW 2: COLOR SYSTEM & UI MATERIALS ====================
    y2 = 642
    h2 = 438
    # Left panel: Old muddy parchment + old plates
    dr.rounded_rectangle((36, y2, 784, y2 + h2), radius=14, fill=(243, 230, 200, 255), outline=(201, 160, 99, 255), width=3)
    dr.rectangle((39, y2 + 3, 781, y2 + 40), fill=(116, 76, 44, 235))
    dr.text((54, y2 + 10), "2. 旧版配色与 UI 部件（土黄羊皮纸 + 2012塑料按钮 + PPT牌匾）", font=f_small, fill=(255, 240, 212, 255))

    # Show real old UI assets side by side!
    if OLD_PLAQUE.exists():
        pl = Image.open(OLD_PLAQUE).convert("RGBA").resize((360, 86), Image.Resampling.LANCZOS)
        canvas.alpha_composite(pl, (226, y2 + 48))
        dr.text((346, y2 + 76), "通天灵塔", font=ImageFont.truetype(F_MASHAN, 30), fill=(63, 36, 8, 255))
    if OLD_BTN_GOLD.exists():
        bg1 = Image.open(OLD_BTN_GOLD).convert("RGBA").resize((300, 84), Image.Resampling.LANCZOS)
        canvas.alpha_composite(bg1, (70, y2 + 150))
        dr.text((164, y2 + 178), "开始挑战", font=ImageFont.truetype(F_WENKAI, 28), fill=(75, 50, 18, 255))
    if OLD_BTN_GREEN.exists():
        bg2 = Image.open(OLD_BTN_GREEN).convert("RGBA").resize((300, 74), Image.Resampling.LANCZOS)
        canvas.alpha_composite(bg2, (426, y2 + 155))
        dr.text((520, y2 + 178), "领取奖励", font=ImageFont.truetype(F_WENKAI, 28), fill=(255, 255, 255, 255))
    if OLD_NAV.exists():
        nv = Image.open(OLD_NAV).convert("RGBA").resize((680, 126), Image.Resampling.LANCZOS)
        canvas.alpha_composite(nv, (70, y2 + 258))
        dr.text((120, y2 + 312), "旧版发黄奶酪云朵底栏 + 土棕羊皮纸背景糊成一片", font=f_small, fill=(116, 72, 34, 255))

    # Swatch bar bottom of left
    old_swatches = [("#F3E6C8", (243, 230, 200)), ("#EAD8B4", (234, 216, 180)), ("#C9A063", (201, 160, 99)), ("#E8A33D", (232, 163, 61)), ("#6AA84F", (106, 168, 79))]
    for i, (hx, rgb) in enumerate(old_swatches):
        sx = 66 + i * 138
        dr.rounded_rectangle((sx, y2 + 392, sx + 124, y2 + 424), radius=6, fill=(*rgb, 255), outline=(90, 62, 36, 255), width=1)
        dr.text((sx + 18, y2 + 399), hx, font=f_small, fill=(40, 28, 16, 255))

    # Right panel: NEW Celadon Obsidian-Jade & Warm Ivory Porcelain dual-material system!
    dr.rounded_rectangle((816, y2, 1564, y2 + h2), radius=14, fill=(16, 32, 38, 255), outline=(217, 182, 107, 230), width=2)
    dr.rounded_rectangle((821, y2 + 5, 1559, y2 + h2 - 5), radius=11, outline=(62, 201, 167, 90), width=1)
    dr.rectangle((819, y2 + 3, 1561, y2 + 40), fill=(10, 22, 28, 240))
    dr.text((834, y2 + 10), "2. 新版双模态材质（深墨青玉外壳 × 宣白玉瓷内容卡 × 哑光鎏金细线）", font=f_small, fill=(182, 242, 226, 255))

    # New Porcelain-Ivory content card showcase
    dr.rounded_rectangle((846, y2 + 58, 1212, y2 + 232), radius=12, fill=(247, 245, 238, 255), outline=(197, 179, 139, 255), width=2)
    dr.rounded_rectangle((851, y2 + 63, 1207, y2 + 227), radius=9, outline=(42, 74, 82, 70), width=1)
    dr.text((868, y2 + 74), "宣白玉瓷弹窗 / 详情卡", font=ImageFont.truetype(F_SERIF_BLD, 23), fill=(24, 46, 52, 255))
    dr.line((868, y2 + 108, 1188, y2 + 108), fill=(197, 179, 139, 160), width=1)
    dr.text((868, y2 + 120), "正文：思源黑体 Medium 22px（CR ≥ 8.5）", font=f_small, fill=(32, 52, 58, 255))
    dr.text((868, y2 + 150), "战力：128,450   暴击率 +24.5%", font=ImageFont.truetype(F_SANS_BLD, 19), fill=(182, 108, 22, 255))
    dr.text((868, y2 + 186), "告别发黄羊皮纸，明快清雅、高对比护眼", font=f_small, fill=(84, 106, 108, 255))

    # New Dark Obsidian-Jade HUD card showcase
    dr.rounded_rectangle((1232, y2 + 58, 1534, y2 + 232), radius=12, fill=(22, 44, 51, 255), outline=(217, 182, 107, 210), width=2)
    dr.rounded_rectangle((1237, y2 + 63, 1529, y2 + 227), radius=9, outline=(62, 201, 167, 110), width=1)
    dr.text((1254, y2 + 74), "深墨青玉 HUD / 宠卡", font=ImageFont.truetype(F_SERIF_BLD, 23), fill=(243, 221, 160, 255))
    dr.line((1254, y2 + 108, 1510, y2 + 108), fill=(217, 182, 107, 130), width=1)
    dr.text((1254, y2 + 122), "衬托彩色灵宠与五行光效", font=f_small, fill=(226, 240, 236, 255))
    dr.text((1254, y2 + 152), "SSR · 炽羽火狐  Lv.45", font=ImageFont.truetype(F_SANS_BLD, 19), fill=(255, 198, 108, 255))
    dr.text((1254, y2 + 186), "与启动页玉金条 100% 同源", font=f_small, fill=(134, 212, 194, 255))

    # 3 Refined Modern Luxury Xianxia Buttons
    f_btn = ImageFont.truetype(F_SANS_BLD, 23)
    draw_new_jade_btn(canvas, (846, y2 + 252, 1074, y2 + 314), "开始挑战", (214, 146, 54), (168, 92, 28), (247, 224, 156, 255), (255, 250, 238, 255), f_btn)
    draw_new_jade_btn(canvas, (1090, y2 + 252, 1310, y2 + 314), "领取奖励", (44, 156, 128), (24, 108, 92), (174, 240, 218, 255), (246, 255, 252, 255), f_btn)
    draw_new_jade_btn(canvas, (1326, y2 + 252, 1534, y2 + 314), "阵容详情", (28, 56, 66), (16, 36, 44), (217, 182, 107, 235), (243, 228, 186, 255), f_btn)

    # New Slim Obsidian-Jade Bottom Bar
    dr.rounded_rectangle((846, y2 + 332, 1534, y2 + 378), radius=12, fill=(11, 23, 29, 255), outline=(217, 182, 107, 195), width=2)
    tabs = ["仙庭", "灵宠", "召唤", "通天塔", "秘境", "珍宝阁"]
    for i, tname in enumerate(tabs):
        tx = 876 + i * 110
        active = (i == 0)
        if active:
            dr.rounded_rectangle((tx - 14, y2 + 336, tx + 68, y2 + 374), radius=8, fill=(28, 72, 68, 230), outline=(243, 221, 160, 210), width=1)
        dr.text((tx + 6, y2 + 344), tname, font=ImageFont.truetype(F_SANS_BLD if active else F_SANS_MED, 19), fill=(247, 232, 178, 255) if active else (164, 192, 192, 255))

    # Swatch bar bottom of right
    new_swatches = [("#102026", (16, 32, 38), True), ("#162C33", (22, 44, 51), True), ("#F7F5EE", (247, 245, 238), False), ("#D9B66B", (217, 182, 107), False), ("#3EC9A7", (62, 201, 167), False)]
    for i, (hx, rgb, dark) in enumerate(new_swatches):
        sx = 846 + i * 138
        dr.rounded_rectangle((sx, y2 + 392, sx + 124, y2 + 424), radius=6, fill=(*rgb, 255), outline=(217, 182, 107, 180), width=1)
        dr.text((sx + 18, y2 + 399), hx, font=f_small, fill=(244, 236, 214, 255) if dark else (20, 34, 38, 255))

    # ==================== ROW 3: FOUR-TIER TYPOGRAPHY & QA GATE SUMMARY ====================
    y3 = 1100
    h3 = 382
    dr.rounded_rectangle((36, y3, W - 36, y3 + h3), radius=14, fill=(18, 33, 40, 255), outline=(217, 182, 107, 210), width=2)
    dr.text((62, y3 + 18), "3. 全游戏四层字体矩阵（免费商用 · 子集防缺字 · 淘汰细楷打架）与三方联合门禁", font=f_sec, fill=(245, 232, 198, 255))
    dr.line((62, y3 + 60, W - 62, y3 + 60), fill=(217, 182, 107, 140), width=1)

    rows = [
        ("L1 战斗打击/连击", "剑锋鎏金雕刻精灵字表 (SmileySans 8° 斜切烘焙)", "0-9 , + - × 暴击 克制 总伤害", F_SMILEY, 32, (255, 216, 108, 255)),
        ("L2 标题/牌匾/章名", "NotoSerifCJKsc-Black (思源宋体特粗 · 现代新国风)", "青玉通天塔 · 第一章 青岚竹海", F_SERIF_BLK, 28, (245, 236, 210, 255)),
        ("L3 按钮/正文/数值", "NotoSansCJKsc-Bold / Medium (清晰利落 · ≥20px)", "出战战力 128,450 · 一键强化升星", F_SANS_BLD, 25, (192, 240, 226, 255)),
        ("L4 动态玩家昵称", "WX.GetWXFont 优先兜底 (0 生僻字豆腐块)", "支持微信全量生僻字与 Emoji 过滤", F_SANS_MED, 22, (166, 194, 198, 255)),
    ]
    for idx, (tier, desc, sample, fp, fsz, col) in enumerate(rows):
        ry = y3 + 76 + idx * 60
        dr.rounded_rectangle((62, ry, 270, ry + 46), radius=8, fill=(26, 56, 62, 255), outline=(62, 201, 167, 160), width=1)
        dr.text((76, ry + 12), tier, font=f_cap, fill=(214, 250, 238, 255))
        dr.text((290, ry + 12), desc, font=f_small, fill=(208, 220, 222, 255))
        dr.text((870, ry + max(4, (46 - fsz) // 2 - 2)), sample, font=ImageFont.truetype(fp, fsz), fill=col)

    dr.rounded_rectangle((62, y3 + 324, W - 62, y3 + 366), radius=8, fill=(14, 48, 44, 240), outline=(217, 182, 107, 150), width=1)
    dr.text((80, y3 + 335), "三方终审门禁：策划 10 屏逐页签字 + 测试接入 com.studio.test-harness v2.2（56+ 屏双分辨率 0 P0 / 0 P1 + 6 维评分 ≥ 27/30 + Before/After 实机对比图）", font=f_small, fill=(247, 232, 178, 255))

    canvas.convert("RGB").save(OUT, quality=94)
    print(f"[OK] Saved specimen board -> {OUT}")


if __name__ == "__main__":
    main()
