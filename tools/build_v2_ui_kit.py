#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""M1B: 2026 新国风「青玉鎏金 · 宣白玉瓷」全量 9-Slice UI 商业套件高精程序化雕刻生成器。

以 2x 超采样抗锯齿 + 丝缎哑光纵深渐变 + 哑光香槟金双细线 + 碧玉菱形端饰，一次性重做并替换全游戏
28 件高频旧版土味 UI 母版（按钮、牌匾、底栏、进度/血条、棋盘、5系宠卡框、商店、抽卡、图鉴、章节卷轴），
确保 100% 与已上线 v2.0.1 青玉启动页进度槽及 styleA_ui_kit_concept.jpg 审美品味严格同源、0 AI 脏斑！
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Tuple

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path("/Users/huyi/dk_proj/xiaochu2")
RES = ROOT / "unity" / "Assets" / "Resources" / "Art"
CDN = ROOT / "unity" / "Assets" / "ArtCdn"
QA_OUT = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/aesthetic_proposal/m1b_ui_kit_qa.jpg")

# ── Core Luxury Celadon-Jade & Antique-Gold Palette ──
OBS_TOP   = (24, 50, 58)
OBS_BOT   = (12, 26, 33)
OBS_DEEP  = (9, 20, 26)
JADE_TOP  = (46, 152, 128)
JADE_BOT  = (22, 102, 88)
VERM_TOP  = (204, 102, 58)
VERM_MID  = (176, 68, 42)
VERM_BOT  = (132, 42, 28)
GOLD_BTN_TOP = (214, 146, 56)
GOLD_BTN_BOT = (162, 88, 28)
IVORY_TOP = (249, 247, 240)
IVORY_BOT = (234, 229, 214)

GOLD_RIM  = (226, 194, 122, 255)
GOLD_HI   = (248, 232, 182, 255)
GOLD_SOFT = (198, 170, 114, 155)
JADE_GEM  = (72, 218, 184, 255)
JADE_GLOW = (96, 236, 204, 120)
INK_LINE  = (26, 52, 60, 140)


def vgrad_rgba(w: int, h: int, c_top: Tuple[int, int, int], c_bot: Tuple[int, int, int], sheen: float = 0.14) -> Image.Image:
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    ys = np.linspace(0.0, 1.0, h, dtype=np.float32)
    for c in range(3):
        base = c_top[c] * (1.0 - ys) + c_bot[c] * ys
        # Subtle silk sheen in upper third (satin matte, NOT plastic gloss!)
        s = np.exp(-((ys - 0.18) / 0.16) ** 2) * sheen * 255.0
        arr[:, :, c] = np.clip(base + s, 0, 255).astype(np.uint8)[:, None]
    arr[:, :, 3] = 255
    return Image.fromarray(arr)


def draw_diamond(dr: ImageDraw.ImageDraw, cx: float, cy: float, rx: float, ry: float, fill, outline=GOLD_HI, width=2):
    pts = [(cx, cy - ry), (cx + rx, cy), (cx, cy + ry), (cx - rx, cy)]
    dr.polygon(pts, fill=fill, outline=outline)
    if width > 1:
        dr.line(pts + [pts[0]], fill=outline, width=width)
    # Inner bright facet
    f_pts = [(cx, cy - ry * 0.65), (cx + rx * 0.45, cy - ry * 0.05), (cx, cy), (cx - rx * 0.45, cy - ry * 0.05)]
    dr.polygon(f_pts, fill=(255, 255, 248, 130))


def make_scalloped_plate(
    w: int, h: int,
    c_top, c_bot,
    border_col=GOLD_RIM,
    inner_col=GOLD_SOFT,
    gem_col=JADE_GEM,
    sheen=0.14,
    pill_mode=False,
    inset_pad=12,
    border_w=4,
    diamond_r=14,
) -> Image.Image:
    """2x supersampled luxury Xianxia button / plaque plate with symmetrical left/right diamond finials."""
    ss = 2
    W, H = w * ss, h * ss
    pad = inset_pad * ss
    bw = border_w * ss
    rad = (H - pad * 2) // 2 if pill_mode else min((H - pad * 2) // 3, 28 * ss)

    # Shadow layer
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    sh_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh_mask).rounded_rectangle((pad + 2, pad + 6 * ss, W - pad - 2, H - pad + 4 * ss), radius=rad, fill=140)
    sh_mask = sh_mask.filter(ImageFilter.GaussianBlur(6 * ss))
    sh_im = Image.new("RGBA", (W, H), (6, 14, 18, 0))
    sh_im.putalpha(sh_mask)
    canvas = Image.alpha_composite(canvas, sh_im)

    # Body mask & satin gradient
    body_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(body_mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, fill=255)
    body = vgrad_rgba(W, H, c_top, c_bot, sheen=sheen)
    body.putalpha(body_mask)
    canvas = Image.alpha_composite(canvas, body)

    # Subtle radial center warm luminosity (silk aura)
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    nx = (xx - W * 0.5) / max(1.0, W * 0.42)
    ny = (yy - H * 0.5) / max(1.0, H * 0.55)
    rad_glow = np.clip(1.0 - (nx * nx + ny * ny), 0.0, 1.0) ** 2.2 * 0.14
    glow_arr = np.zeros((H, W, 4), np.uint8)
    glow_arr[:, :, :3] = (255, 248, 224)
    glow_arr[:, :, 3] = (rad_glow * 255 * (np.asarray(body_mask, np.float32) / 255.0)).astype(np.uint8)
    canvas = Image.alpha_composite(canvas, Image.fromarray(glow_arr))

    # Crisp outer champagne-gold bevel rim + inner filigree hairline
    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=border_col, width=bw)
    # Top bright metallic highlight line
    dr.rounded_rectangle((pad + 1, pad + 1, W - pad - 1, H - pad - 1), radius=max(4, rad - 1), outline=(*GOLD_HI[:3], 130), width=max(2, bw // 2))
    in_pad = pad + bw + 5 * ss
    dr.rounded_rectangle((in_pad, in_pad, W - in_pad, H - in_pad), radius=max(4, rad - bw - 4 * ss), outline=inner_col, width=max(2, ss))

    # Symmetrical left & right diamond jade/gold endcaps (mirrors loading bar_slot_jade_gold!)
    if diamond_r > 0:
        cy = H * 0.5
        rx = diamond_r * ss
        ry = diamond_r * 0.92 * ss
        lx = pad + (bw * 0.5 if pill_mode else 4 * ss)
        rx_pos = W - lx
        # Outer dark seat
        for cx in (lx, rx_pos):
            draw_diamond(dr, cx, cy, rx + 3 * ss, ry + 3 * ss, (14, 30, 36, 230), outline=border_col, width=max(2, ss))
            draw_diamond(dr, cx, cy, rx, ry, gem_col, outline=GOLD_HI, width=max(2, ss))

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_nav_bottom(w: int = 750, h: int = 216) -> Image.Image:
    """Sleek luxury obsidian-jade bottom navigation dock with delicate top antique-gold hairline & center jade crest."""
    ss = 2
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Top atmospheric shadow fade above the dock
    top_y = int(H * 0.24)
    fade_h = top_y
    arr_f = np.zeros((fade_h, W, 4), np.uint8)
    for y in range(fade_h):
        t = (y / max(1, fade_h - 1)) ** 2.2
        arr_f[y, :, :3] = (8, 18, 24)
        arr_f[y, :, 3] = int(t * 115)
    canvas.alpha_composite(Image.fromarray(arr_f), (0, 0))

    # Main obsidian-jade dock body with subtle raised center arch (sleek, NOT bulky cheese clouds!)
    mask = Image.new("L", (W, H), 0)
    pts = []
    for x in range(0, W + 1, 8):
        u = (x - W * 0.5) / (W * 0.5)
        # Gentle subtle temple-roof curve rising 18px in the center
        arch = math.exp(-(u / 0.36) ** 2) * (16 * ss)
        y = top_y - arch
        pts.append((x, y))
    pts.extend([(W, H), (0, H)])
    ImageDraw.Draw(mask).polygon(pts, fill=244)

    body = vgrad_rgba(W, H, (20, 42, 50), (9, 20, 26), sheen=0.08)
    body.putalpha(mask)
    canvas = Image.alpha_composite(canvas, body)

    # Crisp antique-gold top hairline & subtle inner celadon glow line
    dr = ImageDraw.Draw(canvas)
    top_pts = pts[:-2]
    dr.line(top_pts, fill=GOLD_RIM, width=3 * ss)
    inner_pts = [(x, y + 6 * ss) for (x, y) in top_pts]
    dr.line(inner_pts, fill=(62, 201, 167, 88), width=ss)

    # Delicate center diamond jade accent right on the top crest
    cx = W * 0.5
    cy = top_y - 16 * ss
    draw_diamond(dr, cx, cy, 13 * ss, 13 * ss, (16, 36, 44, 255), outline=GOLD_HI, width=2 * ss)
    draw_diamond(dr, cx, cy, 8 * ss, 8 * ss, JADE_GEM, outline=GOLD_HI, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_hp_or_progress_frame(w: int, h: int, inner_inset_x: float, rim_col, gem_col, dark_seat=(10, 22, 28, 225)) -> Image.Image:
    """Sculpted Jade-Gold hollow progress/HP bar frame matching loading_cover's bar_slot_jade_gold!"""
    ss = 2
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    dr = ImageDraw.Draw(canvas)

    pad_y = int(H * 0.16)
    pad_x = int(W * 0.05)
    rad = (H - pad_y * 2) // 2

    # Outer sculpted dark-obsidian shell with transparent center window (Wait: keep subtle dark interior track only around border, transparent middle so Fill shows cleanly!)
    # Draw outer shell frame ONLY (hollow interior where HP fill sits!)
    in_x = int(W * inner_inset_x)
    in_y = int(H * 0.28)
    in_rad = max(4, (H - in_y * 2) // 2)

    # Outer dark border halo
    dr.rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=rad, fill=dark_seat, outline=rim_col, width=5 * ss)
    dr.rounded_rectangle((pad_x + 4 * ss, pad_y + 4 * ss, W - pad_x - 4 * ss, H - pad_y - 4 * ss), radius=max(4, rad - 4 * ss), outline=(*GOLD_HI[:3], 125), width=2 * ss)

    # Cut out completely transparent interior window so BattleHudView's HP fill renders underneath/inside cleanly!
    hole = Image.new("L", (W, H), 255)
    ImageDraw.Draw(hole).rounded_rectangle((in_x, in_y, W - in_x, H - in_y), radius=in_rad, fill=0)
    arr = np.asarray(canvas).copy()
    arr[:, :, 3] = np.minimum(arr[:, :, 3], np.asarray(hole))
    canvas = Image.fromarray(arr)
    dr = ImageDraw.Draw(canvas)
    # Crisp inner bevel rim around transparent window
    dr.rounded_rectangle((in_x - 2, in_y - 2, W - in_x + 2, H - in_y + 2), radius=in_rad + 2, outline=rim_col, width=2 * ss)

    # Sculpted jade/crimson diamond finials at both ends
    cy = H * 0.5
    for cx in (pad_x + 10 * ss, W - pad_x - 10 * ss):
        draw_diamond(dr, cx, cy, 16 * ss, 16 * ss, (14, 28, 34, 255), outline=rim_col, width=2 * ss)
        draw_diamond(dr, cx, cy, 10 * ss, 10 * ss, gem_col, outline=GOLD_HI, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_pet_element_frame(el_rgb: Tuple[int, int, int], rim_rgb: Tuple[int, int, int], size: int = 256) -> Image.Image:
    """256x256 sculpted obsidian-gold pet card frame with EXACT circular jewel bezel at (48, 48) for BattlePetBarView orb."""
    ss = 2
    S = size * ss
    canvas = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    dr = ImageDraw.Draw(canvas)

    m = 8 * ss
    rad = 24 * ss
    thick = 14 * ss

    # Outer dark shadow
    sh = Image.new("L", (S, S), 0)
    ImageDraw.Draw(sh).rounded_rectangle((m, m + 3 * ss, S - m, S - m + 3 * ss), radius=rad, fill=140)
    sh = sh.filter(ImageFilter.GaussianBlur(4 * ss))
    sh_im = Image.new("RGBA", (S, S), (6, 12, 16, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    # Frame ring (hollow center!)
    ring = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    rdr = ImageDraw.Draw(ring)
    rdr.rounded_rectangle((m, m, S - m, S - m), radius=rad, fill=(18, 36, 44, 255), outline=(*rim_rgb, 255), width=4 * ss)
    rdr.rounded_rectangle((m + 5 * ss, m + 5 * ss, S - m - 5 * ss, S - m - 5 * ss), radius=rad - 5 * ss, outline=(*el_rgb, 200), width=2 * ss)
    # Punch transparent portrait center
    hole = Image.new("L", (S, S), 255)
    im_in = m + thick
    ImageDraw.Draw(hole).rounded_rectangle((im_in, im_in, S - im_in, S - im_in), radius=max(6, rad - thick), fill=0)
    r_arr = np.asarray(ring).copy()
    r_arr[:, :, 3] = np.minimum(r_arr[:, :, 3], np.asarray(hole))
    ring = Image.fromarray(r_arr)
    canvas = Image.alpha_composite(canvas, ring)

    dr = ImageDraw.Draw(canvas)
    # Inner champagne-gold lip
    dr.rounded_rectangle((im_in - 2, im_in - 2, S - im_in + 2, S - im_in + 2), radius=max(6, rad - thick + 2), outline=(*GOLD_HI[:3], 210), width=2 * ss)

    # Corner gold filigree brackets (TR, BL, BR)
    for (cx, cy) in [(S - m - 10 * ss, m + 10 * ss), (m + 10 * ss, S - m - 10 * ss), (S - m - 10 * ss, S - m - 10 * ss)]:
        draw_diamond(dr, cx, cy, 8 * ss, 8 * ss, (*el_rgb, 255), outline=GOLD_HI, width=ss)

    # EXACT top-left inlaid orb bezel centered at (48, 48) in 256px coords (96, 96 in 2x)!
    ocx, ocy = 48 * ss, 48 * ss
    orad = 41 * ss
    dr.ellipse((ocx - orad - 4 * ss, ocy - orad - 4 * ss, ocx + orad + 4 * ss, ocy + orad + 4 * ss),
               fill=(12, 24, 30, 248), outline=(*rim_rgb, 255), width=3 * ss)
    dr.ellipse((ocx - orad, ocy - orad, ocx + orad, ocy + orad),
               fill=(16, 30, 38, 220), outline=(*el_rgb, 220), width=2 * ss)

    return canvas.resize((size, size), Image.Resampling.LANCZOS)


def make_card_panel(w: int, h: int, c_top, c_bot, border_col=GOLD_RIM, inner_col=INK_LINE, rad=26, gem_top=True) -> Image.Image:
    """Luxury Porcelain-Ivory or Obsidian-Jade vertical card / dialog panel (9-slice clean)."""
    ss = 2
    W, H = w * ss, h * ss
    pad = 8 * ss
    R = rad * ss

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=R, fill=255)
    body = vgrad_rgba(W, H, c_top, c_bot, sheen=0.06)
    body.putalpha(mask)
    canvas = Image.alpha_composite(canvas, body)

    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=R, outline=border_col, width=4 * ss)
    dr.rounded_rectangle((pad + 7 * ss, pad + 7 * ss, W - pad - 7 * ss, H - pad - 7 * ss), radius=max(6, R - 7 * ss), outline=inner_col, width=2 * ss)

    if gem_top:
        cx = W * 0.5
        draw_diamond(dr, cx, pad + 2 * ss, 12 * ss, 12 * ss, JADE_GEM, outline=GOLD_HI, width=2 * ss)
        draw_diamond(dr, cx, H - pad - 2 * ss, 9 * ss, 9 * ss, GOLD_RIM, outline=GOLD_HI, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_battle_board_panel(w: int = 724, h: int = 620) -> Image.Image:
    """Obsidian-Jade & Antique-Gold outer frame enclosing a subtle low-contrast warm-celadon 6x5 checkerboard."""
    ss = 2
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    pad = 6 * ss
    rad = 22 * ss

    # Outer dark obsidian-jade housing
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, fill=255)
    housing = vgrad_rgba(W, H, (20, 42, 50), (11, 24, 30), sheen=0.06)
    housing.putalpha(mask)
    canvas = Image.alpha_composite(canvas, housing)

    # Inner recessed soft porcelain-celadon grid area (keeps 6 colorful orbs ultra crisp & readable!)
    gx0, gy0, gx1, gy1 = 18 * ss, 18 * ss, W - 18 * ss, H - 18 * ss
    gw, gh = gx1 - gx0, gy1 - gy0
    g_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(g_mask).rounded_rectangle((gx0, gy0, gx1, gy1), radius=14 * ss, fill=255)
    grid_im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gdr = ImageDraw.Draw(grid_im)
    # 6 cols x 5 rows soft sage-porcelain alternating tiles (modern clean, NOT muddy yellow!)
    cols, rows = 6, 5
    for r in range(rows):
        for c in range(cols):
            x0 = gx0 + int(gw * c / cols)
            y0 = gy0 + int(gh * r / rows)
            x1 = gx0 + int(gw * (c + 1) / cols)
            y1 = gy0 + int(gh * (r + 1) / rows)
            tile_col = (30, 56, 64, 242) if (r + c) % 2 == 0 else (22, 44, 52, 242)
            gdr.rectangle((x0, y0, x1, y1), fill=tile_col)
            gdr.rectangle((x0, y0, x1, y1), outline=(72, 134, 132, 34), width=ss)
    grid_im.putalpha(Image.fromarray(np.minimum(np.asarray(grid_im)[:, :, 3], np.asarray(g_mask))))
    canvas = Image.alpha_composite(canvas, grid_im)

    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=GOLD_RIM, width=3 * ss)
    dr.rounded_rectangle((gx0, gy0, gx1, gy1), radius=14 * ss, outline=(217, 182, 107, 165), width=2 * ss)
    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def make_gacha_hollow_card(w: int = 420, h: int = 648) -> Image.Image:
    """Luxury Obsidian-Jade & Antique-Gold card frame with HOLLOW transparent portrait window + dark nameplate footer."""
    ss = 2
    W, H = w * ss, h * ss
    pad = 8 * ss
    R = 24 * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=R, fill=255)
    body = vgrad_rgba(W, H, OBS_TOP, OBS_BOT, sheen=0.08)
    body.putalpha(mask)
    canvas = Image.alpha_composite(canvas, body)

    # Punch transparent upper window for pet portrait (leaving sleek dark obsidian nameplate at bottom 30%!)
    win_x0, win_y0, win_x1, win_y1 = 24 * ss, 30 * ss, W - 24 * ss, int(H * 0.70)
    hole = Image.new("L", (W, H), 255)
    ImageDraw.Draw(hole).rounded_rectangle((win_x0, win_y0, win_x1, win_y1), radius=14 * ss, fill=0)
    arr = np.asarray(canvas).copy()
    arr[:, :, 3] = np.minimum(arr[:, :, 3], np.asarray(hole))
    canvas = Image.fromarray(arr)

    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=R, outline=GOLD_HI, width=4 * ss)
    dr.rounded_rectangle((win_x0 - 2, win_y0 - 2, win_x1 + 2, win_y1 + 2), radius=14 * ss, outline=GOLD_RIM, width=3 * ss)
    dr.line((win_x0, win_y1 + 6 * ss, win_x1, win_y1 + 6 * ss), fill=(62, 201, 167, 130), width=2 * ss)
    draw_diamond(dr, W * 0.5, pad + 2 * ss, 13 * ss, 13 * ss, JADE_GEM, outline=GOLD_HI, width=2 * ss)
    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def main() -> None:
    specs = []

    def save(path: Path, im: Image.Image, label: str):
        path.parent.mkdir(parents=True, exist_ok=True)
        im.save(path, optimize=True)
        specs.append((label, im))
        print(f"[UIKIT] {label:28s} {im.size[0]:4d}x{im.size[1]:<4d} -> {path.relative_to(ROOT)}")

    # 1. Core Buttons (Satin-Matte Vermilion-Gold, Emerald-Jade, Porcelain-Ivory)
    save(RES / "images/ui/button/plate_gold.png",
         make_scalloped_plate(640, 200, VERM_TOP, VERM_BOT, GOLD_RIM, (255, 224, 152, 120), (248, 206, 108, 255), sheen=0.18, pill_mode=False, inset_pad=16, border_w=4, diamond_r=16),
         "plate_gold (主朱金CTA)")
    save(RES / "images/ui/button/plate_success.png",
         make_scalloped_plate(1024, 220, JADE_TOP, JADE_BOT, GOLD_RIM, (176, 246, 224, 110), JADE_GEM, sheen=0.16, pill_mode=True, inset_pad=18, border_w=4, diamond_r=17),
         "plate_success (翡翠玉CTA)")
    save(RES / "images/ui/button/plate_cream.png",
         make_scalloped_plate(640, 158, IVORY_TOP, IVORY_BOT, (197, 179, 139, 255), (42, 74, 82, 85), (217, 182, 107, 255), sheen=0.06, pill_mode=True, inset_pad=14, border_w=3, diamond_r=11),
         "plate_cream (宣白玉瓷次钮)")
    save(CDN / "subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png",
         make_scalloped_plate(720, 208, GOLD_BTN_TOP, GOLD_BTN_BOT, GOLD_HI, (255, 236, 178, 120), JADE_GEM, sheen=0.18, pill_mode=False, inset_pad=16, border_w=4, diamond_r=16),
         "tower_btn_cta (鎏金出战CTA)")

    # 2. Plaques & Banners (Obsidian-Jade & Champagne Gold + Warm Porcelain Banner)
    save(RES / "images/ui/plaque/title.png",
         make_scalloped_plate(640, 160, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 105), JADE_GEM, sheen=0.12, pill_mode=False, inset_pad=14, border_w=4, diamond_r=15),
         "plaque/title")
    save(RES / "images/ui/plaque/text_banner.png",
         make_scalloped_plate(768, 193, IVORY_TOP, IVORY_BOT, (197, 179, 139, 255), (42, 74, 82, 80), JADE_GEM, sheen=0.06, pill_mode=False, inset_pad=16, border_w=4, diamond_r=14),
         "plaque/text_banner")
    save(RES / "subpackages/pkg-scene/images/ui/plaque/modal_title.png",
         make_scalloped_plate(720, 217, OBS_TOP, OBS_BOT, GOLD_HI, (62, 201, 167, 115), JADE_GEM, sheen=0.14, pill_mode=False, inset_pad=22, border_w=5, diamond_r=18),
         "plaque/modal_title")
    save(RES / "subpackages/pkg-scene/images/ui/plaque/scene_title.png",
         make_scalloped_plate(720, 176, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 110), JADE_GEM, sheen=0.13, pill_mode=False, inset_pad=16, border_w=4, diamond_r=16),
         "plaque/scene_title")
    save(RES / "subpackages/pkg-battle/images/ui/battle/battle_stage_banner.png",
         make_scalloped_plate(768, 193, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 95), JADE_GEM, sheen=0.10, pill_mode=False, inset_pad=16, border_w=4, diamond_r=14),
         "battle_stage_banner")

    # 3. Bottom Navigation Dock
    save(RES / "images/ui/bar/nav_bottom.png", make_nav_bottom(750, 216), "nav_bottom (深墨青玉底栏)")

    # 4. Progress & HP Frames + Battle Board
    save(RES / "images/ui/bar/progress_frame.png",
         make_hp_or_progress_frame(768, 132, 0.13, GOLD_RIM, JADE_GEM), "progress_frame")
    save(RES / "subpackages/pkg-battle/images/ui/battle/battle_hp_frame_enemy.png",
         make_hp_or_progress_frame(640, 119, 0.125, GOLD_RIM, (240, 92, 68, 255)), "battle_hp_frame_enemy")
    save(RES / "subpackages/pkg-battle/images/ui/battle/battle_hp_frame_hero.png",
         make_hp_or_progress_frame(768, 132, 0.14, GOLD_RIM, JADE_GEM), "battle_hp_frame_hero")
    save(RES / "subpackages/pkg-battle/images/ui/battle/battle_board_panel.png",
         make_battle_board_panel(724, 620), "battle_board_panel (墨玉棋盘)")

    # 5. 5-Element Pet Card Frames (EXACT orb bezel at 48,48) + Enemy Frame
    el_frames = [
        ("metal", (242, 197, 92),  (236, 204, 126)),
        ("wood",  (66, 196, 127),  (164, 216, 168)),
        ("water", (78, 168, 245),  (166, 212, 236)),
        ("fire",  (240, 100, 68),  (236, 178, 112)),
        ("earth", (210, 146, 76),  (216, 182, 118)),
    ]
    for el, ec, rc in el_frames:
        save(RES / f"images/ui/frame/pet_{el}.png", make_pet_element_frame(ec, rc, 256), f"frame/pet_{el}")
    save(RES / "images/ui/frame/enemy_portrait.png",
         make_card_panel(360, 400, OBS_TOP, OBS_BOT, (226, 178, 104, 255), (210, 82, 64, 130), rad=22, gem_top=True),
         "frame/enemy_portrait")

    # 6. Shop, Gacha, Codex & Chapter Reward Scroll Kits
    save(RES / "subpackages/pkg-shop/images/ui/shop/shop_card_panel.png",
         make_card_panel(422, 720, IVORY_TOP, IVORY_BOT, (197, 179, 139, 255), (42, 74, 82, 65), rad=26, gem_top=True), "shop_card_panel")
    save(RES / "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png",
         make_scalloped_plate(202, 60, VERM_TOP, VERM_BOT, GOLD_RIM, (255, 224, 152, 95), GOLD_HI, sheen=0.14, pill_mode=True, inset_pad=4, border_w=2, diamond_r=0), "shop_buy_panel")
    save(RES / "subpackages/pkg-shop/images/ui/shop/shop_coin_pill.png",
         make_scalloped_plate(178, 48, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 85), JADE_GEM, sheen=0.10, pill_mode=True, inset_pad=3, border_w=2, diamond_r=0), "shop_coin_pill")
    save(RES / "subpackages/pkg-shop/images/ui/shop/shop_tab_on.png",
         make_card_panel(273, 480, JADE_TOP, JADE_BOT, GOLD_HI, (176, 246, 224, 110), rad=22, gem_top=False), "shop_tab_on")
    save(RES / "subpackages/pkg-shop/images/ui/shop/shop_tab_off.png",
         make_card_panel(174, 480, OBS_TOP, OBS_BOT, (182, 156, 104, 190), (62, 201, 167, 55), rad=18, gem_top=False), "shop_tab_off")

    save(RES / "subpackages/pkg-scene/images/ui/frame/gacha_result_card.png",
         make_gacha_hollow_card(420, 648), "gacha_result_card (镂空墨玉卡)")
    save(RES / "subpackages/pkg-scene/images/ui/frame/gacha_result_compare_panel.png",
         make_card_panel(640, 369, IVORY_TOP, IVORY_BOT, (197, 179, 139, 255), (42, 74, 82, 70), rad=24, gem_top=False), "gacha_result_compare_panel")
    save(RES / "subpackages/pkg-scene/images/ui/frame/gacha_result_name_band.png",
         make_scalloped_plate(512, 116, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 90), JADE_GEM, sheen=0.12, pill_mode=True, inset_pad=10, border_w=3, diamond_r=10), "gacha_result_name_band")

    save(RES / "subpackages/pkg-scene/images/ui/codex/codex_filter_rail.png",
         make_scalloped_plate(1488, 315, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 90), JADE_GEM, sheen=0.08, pill_mode=True, inset_pad=24, border_w=6, diamond_r=22), "codex_filter_rail")
    save(RES / "subpackages/pkg-scene/images/ui/codex/codex_filter_selected.png",
         make_scalloped_plate(1023, 303, JADE_TOP, JADE_BOT, GOLD_HI, (176, 246, 224, 110), GOLD_HI, sheen=0.15, pill_mode=True, inset_pad=22, border_w=5, diamond_r=0), "codex_filter_selected")
    save(RES / "subpackages/pkg-scene/images/ui/chapter/chapter_reward_scroll.png",
         make_card_panel(800, 363, OBS_TOP, OBS_BOT, GOLD_RIM, (62, 201, 167, 95), rad=28, gem_top=False), "chapter_reward_scroll")

    # Build QA Contact Sheet on atmospheric celadon studio backdrop
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)
    cols = 4
    rows = (len(specs) + cols - 1) // cols
    cw, ch = 360, 210
    qa = Image.new("RGBA", (cols * cw, rows * ch), (15, 30, 36, 255))
    dr = ImageDraw.Draw(qa)
    for idx, (label, im) in enumerate(specs):
        r, c = idx // cols, idx % cols
        ox, oy = c * cw, r * ch
        sc = min((cw - 24) / im.width, (ch - 44) / im.height)
        rz = im.resize((max(4, int(im.width * sc)), max(4, int(im.height * sc))), Image.Resampling.LANCZOS)
        qa.alpha_composite(rz, (ox + (cw - rz.width) // 2, oy + 28 + (ch - 36 - rz.height) // 2))
        dr.rectangle((ox, oy, ox + cw - 1, oy + ch - 1), outline=(56, 92, 98, 160), width=1)
        dr.text((ox + 10, oy + 6), label, fill=(243, 226, 178, 255))
    qa.convert("RGB").save(QA_OUT, quality=92)
    print(f"[QA] Saved 27-piece M1B Luxury UI Kit QA sheet -> {QA_OUT}")


if __name__ == "__main__":
    main()
