#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Tier-0 AAA 4x Supersampled Energy/Charge Bar & Unified Tooltip 9-Slice Art Kit Generator.

Matches xiaochu2 Style A Luxury Celadon-Jade & Antique Champagne-Gold aesthetic:
- Deep Obsidian-Jade (#0C1E27 .. #183440)
- Luminous Xuan-Porcelain Ivory (#FBF8EE .. #ECE4CF)
- Antique Champagne Gold (#E6C478 / #F9E9B8)
- Celadon Jade Gem Accent (#4EE4BE)

All sprites are rendered at 4x supersampling (clean LANCZOS downsampling), zero AI blotches,
with strict 9-slice safe corner zones registered in ArtImporter.cs.
"""
from __future__ import annotations

import math
from pathlib import Path
from typing import Tuple

import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
RES = ROOT / "unity" / "Assets" / "Resources" / "Art"
TIER0_DIR = RES / "images" / "ui" / "tier0"
BATTLE_UI_DIR = RES / "subpackages" / "pkg-battle" / "images" / "ui" / "battle"
QA_OUT = ROOT / "tmp" / "tier0_art_kit_qa.png"

# Core Palette
GOLD_HI   = (252, 238, 190, 255)
GOLD_MID  = (226, 192, 118, 255)
GOLD_DEEP = (152, 112, 46, 255)
GOLD_SOFT = (212, 180, 112, 150)
JADE_GEM  = (78, 228, 190, 255)
JADE_LINE = (84, 218, 186, 110)

OBS_TOP   = (24, 52, 62)
OBS_BOT   = (10, 22, 29)
OBS_SUB_T = (13, 30, 39)
OBS_SUB_B = (9, 21, 28)

IVORY_TOP = (252, 249, 240)
IVORY_BOT = (237, 230, 212)
IV_SUB_T  = (245, 238, 220)
IV_SUB_B  = (251, 247, 236)


def make_vgrad(w: int, h: int, top_rgb: Tuple[int, int, int], bot_rgb: Tuple[int, int, int], sheen: float = 0.08) -> Image.Image:
    ys = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None]
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    s = np.exp(-((ys - 0.14) / 0.18) ** 2) * sheen * 255.0
    for c in range(3):
        val = top_rgb[c] * (1.0 - ys) + bot_rgb[c] * ys + s
        arr[:, :, c] = np.clip(val, 0, 255).astype(np.uint8)
    arr[:, :, 3] = 255
    return Image.fromarray(arr)


def draw_diamond(dr: ImageDraw.ImageDraw, cx: float, cy: float, rx: float, ry: float, fill, outline=None, width: int = 2) -> None:
    pts = [(cx, cy - ry), (cx + rx, cy), (cx, cy + ry), (cx - rx, cy)]
    dr.polygon(pts, fill=fill)
    if outline is not None and width > 0:
        dr.line(pts + [pts[0]], fill=outline, width=width)
    # Bright top specular facet
    facet = [(cx, cy - ry * 0.68), (cx + rx * 0.46, cy - ry * 0.06), (cx, cy + ry * 0.04), (cx - rx * 0.46, cy - ry * 0.06)]
    dr.polygon(facet, fill=(255, 255, 246, 135))


def draw_corner_filigree(dr: ImageDraw.ImageDraw, x0: float, y0: float, x1: float, y1: float, col, arm: float, width: int, dot_r: float) -> None:
    """Delicate Guofeng L-bracket filigree strictly inside the 9-slice corner safe box."""
    for cx, cy, sx, sy in ((x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)):
        # Outer L-arm
        dr.line([(cx, cy + sy * arm), (cx, cy), (cx + sx * arm, cy)], fill=col, width=width)
        # Inner tucked L-curl
        off = arm * 0.28
        in_arm = arm * 0.46
        dr.line([(cx + sx * off, cy + sy * (off + in_arm)), (cx + sx * off, cy + sy * off), (cx + sx * (off + in_arm), cy + sy * off)],
                fill=(col[0], col[1], col[2], int(col[3] * 0.72)), width=max(1, width - 1))
        # Tiny jewel dot at corner intersection
        draw_diamond(dr, cx + sx * (off * 0.5), cy + sy * (off * 0.5), dot_r, dot_r, GOLD_HI, outline=None, width=0)


# ═════════════════════════════════════════════════════════════════════════════
# 1. TIER-0 ENERGY / CHARGE BAR ART KIT (4x Supersampled 5-Layer Sandwich)
# ═════════════════════════════════════════════════════════════════════════════

def build_charge_bar_frame(w: int = 320, h: int = 56, full_gold: bool = False) -> Image.Image:
    """
    Sculpted obsidian-gold recessed energy trough (hollow center window for live liquid-crystal fill).
    9-slice border: (36, 12, 36, 12) -> preserves beveled diamond endcaps cleanly at any aspect ratio.
    """
    ss = 4
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    pad_x = 12 * ss
    pad_y = 6 * ss
    outer_r = (H - pad_y * 2) // 2

    # Soft grounded drop shadow
    sh = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh).rounded_rectangle((pad_x, pad_y + 3 * ss, W - pad_x, H - pad_y + 4 * ss), radius=outer_r, fill=165)
    sh = sh.filter(ImageFilter.GaussianBlur(4 * ss))
    sh_im = Image.new("RGBA", (W, H), (4, 10, 14, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    # Metallic outer housing body
    shell_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(shell_mask).rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=outer_r, fill=255)
    if full_gold:
        shell_body = make_vgrad(W, H, (124, 88, 26), (54, 34, 10), sheen=0.22)
    else:
        shell_body = make_vgrad(W, H, (32, 56, 66), (11, 22, 28), sheen=0.14)
    shell_body.putalpha(shell_mask)
    canvas = Image.alpha_composite(canvas, shell_body)

    # Punch hollow recessed energy channel (transparent center so fill shows cleanly)
    in_x = 22 * ss
    in_y = 13 * ss
    in_r = max(4 * ss, (H - in_y * 2) // 2)
    hole = Image.new("L", (W, H), 255)
    ImageDraw.Draw(hole).rounded_rectangle((in_x, in_y, W - in_x, H - in_y), radius=in_r, fill=0)
    arr = np.asarray(canvas).copy()
    arr[:, :, 3] = np.minimum(arr[:, :, 3], np.asarray(hole))
    canvas = Image.fromarray(arr)

    # Subtle recessed top shadow lip inside the hollow window (gives 3D physical depth over the fill!)
    lip = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ldr = ImageDraw.Draw(lip)
    ldr.rounded_rectangle((in_x, in_y, W - in_x, in_y + 7 * ss), radius=in_r, fill=(2, 8, 12, 130))
    lip_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(lip_mask).rounded_rectangle((in_x, in_y, W - in_x, H - in_y), radius=in_r, fill=255)
    lip = lip.filter(ImageFilter.GaussianBlur(2 * ss))
    lip.putalpha(ImageChops.multiply(lip.getchannel("A"), lip_mask))
    canvas = Image.alpha_composite(canvas, lip)

    # Crisp metallic beveled rims
    dr = ImageDraw.Draw(canvas)
    rim_outer = (255, 228, 136, 255) if full_gold else GOLD_MID
    rim_hi = (255, 248, 212, 255) if full_gold else GOLD_HI
    rim_inner = (255, 218, 114, 240) if full_gold else (196, 166, 102, 225)
    # Dark outer hairline for crisp separation over bright portraits
    dr.rounded_rectangle((pad_x - ss, pad_y - ss, W - pad_x + ss, H - pad_y + ss), radius=outer_r + ss, outline=(6, 12, 16, 225), width=2 * ss)
    # Main antique-gold bevel
    dr.rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=outer_r, outline=rim_outer, width=3 * ss)
    # Upper metallic catchlight
    dr.rounded_rectangle((pad_x + 2 * ss, pad_y + 2 * ss, W - pad_x - 2 * ss, H - pad_y - 2 * ss), radius=max(4, outer_r - 2 * ss), outline=(*rim_hi[:3], 150), width=ss)
    # Inner trough lip bevel
    dr.rounded_rectangle((in_x - 2 * ss, in_y - 2 * ss, W - in_x + 2 * ss, H - in_y + 2 * ss), radius=in_r + 2 * ss, outline=rim_inner, width=2 * ss)

    # Sculpted left/right diamond jewel finials (strictly inside x < 34px 9-slice cap)
    cy = H * 0.5
    gem_fill = (255, 232, 122, 255) if full_gold else JADE_GEM
    for cx in (pad_x + 3 * ss, W - pad_x - 3 * ss):
        draw_diamond(dr, cx, cy, 10.5 * ss, 11.5 * ss, (10, 22, 28, 250), outline=rim_outer, width=2 * ss)
        draw_diamond(dr, cx, cy, 6.2 * ss, 7.0 * ss, gem_fill, outline=rim_hi, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_drag_bar_frame(w: int = 512, h: int = 64) -> Image.Image:
    """Ornate Drag-Timer bar bezel frame (4x supersampled, 9-slice border 48,14,48,14)."""
    ss = 4
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    pad_x = 18 * ss
    pad_y = 7 * ss
    outer_r = (H - pad_y * 2) // 2

    sh = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh).rounded_rectangle((pad_x, pad_y + 4 * ss, W - pad_x, H - pad_y + 4 * ss), radius=outer_r, fill=175)
    sh = sh.filter(ImageFilter.GaussianBlur(5 * ss))
    sh_im = Image.new("RGBA", (W, H), (5, 10, 14, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    shell_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(shell_mask).rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=outer_r, fill=255)
    shell = make_vgrad(W, H, (38, 60, 68), (13, 25, 31), sheen=0.16)
    shell.putalpha(shell_mask)
    canvas = Image.alpha_composite(canvas, shell)

    in_x = 34 * ss
    in_y = 15 * ss
    in_r = max(4 * ss, (H - in_y * 2) // 2)
    hole = Image.new("L", (W, H), 255)
    ImageDraw.Draw(hole).rounded_rectangle((in_x, in_y, W - in_x, H - in_y), radius=in_r, fill=0)
    arr = np.asarray(canvas).copy()
    arr[:, :, 3] = np.minimum(arr[:, :, 3], np.asarray(hole))
    canvas = Image.fromarray(arr)

    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad_x - ss, pad_y - ss, W - pad_x + ss, H - pad_y + ss), radius=outer_r + ss, outline=(6, 12, 16, 230), width=2 * ss)
    dr.rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=outer_r, outline=GOLD_MID, width=3 * ss)
    dr.rounded_rectangle((pad_x + 2 * ss, pad_y + 2 * ss, W - pad_x - 2 * ss, H - pad_y - 2 * ss), radius=max(4, outer_r - 2 * ss), outline=(*GOLD_HI[:3], 150), width=ss)
    dr.rounded_rectangle((in_x - 2 * ss, in_y - 2 * ss, W - in_x + 2 * ss, H - in_y + 2 * ss), radius=in_r + 2 * ss, outline=(228, 196, 122, 235), width=2 * ss)

    cy = H * 0.5
    for cx in (pad_x + 5 * ss, W - pad_x - 5 * ss):
        draw_diamond(dr, cx, cy, 13 * ss, 13.5 * ss, (12, 24, 30, 250), outline=GOLD_MID, width=2 * ss)
        draw_diamond(dr, cx, cy, 7.5 * ss, 8.0 * ss, (255, 206, 92, 255), outline=GOLD_HI, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_fill_crystal(w: int = 128, h: int = 64) -> Image.Image:
    """
    White-luminance sculpted liquid-crystal energy fill (9-slice 16,0,16,0).
    When tinted by Image.color in Unity, renders rich backlit jewel volume:
    - Upper razor catchlight + luminous enameled dome (top 0..38%)
    - Saturated vivid jewel core (38..74%)
    - Deep rich shadowed lower belly (74..92%) + subtle bounced rim glow at bottom 8%
    """
    ss = 4
    W, H = w * ss, h * ss
    ys = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]

    # Sculpted cylindrical jewel lighting profile (pure white luminance for crisp multiplicative tinting)
    lum = np.ones((H, 1), dtype=np.float32) * 0.90
    # Bright luminous upper band
    lum += np.exp(-((ys - 0.24) / 0.16) ** 2) * 0.14
    # Deep rich lower volume shading
    lum -= np.clip((ys - 0.58) / 0.36, 0.0, 1.0) ** 1.45 * 0.34
    # Subtle bounced inner light at the very bottom
    lum += np.exp(-((ys - 0.94) / 0.06) ** 2) * 0.12
    # Crisp top liquid meniscus edge
    lum += np.exp(-((ys - 0.07) / 0.045) ** 2) * 0.16
    lum = np.clip(lum, 0.54, 1.0)

    arr = np.zeros((H, W, 4), dtype=np.uint8)
    v = (lum * 255.0).astype(np.uint8)
    arr[:, :, 0] = v
    arr[:, :, 1] = v
    arr[:, :, 2] = v
    arr[:, :, 3] = 255

    # Soft rounded pill alpha mask
    rad = H // 2
    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, W - 1, H - 1), radius=rad, fill=255)
    im = Image.fromarray(arr)
    im.putalpha(mask)
    return im.resize((w, h), Image.Resampling.LANCZOS)


def build_fill_glass_overlay(w: int = 128, h: int = 48) -> Image.Image:
    """
    Curved translucent glass specular highlight strip layered above tinted bar fill.
    Pure white alpha mask so even deep crimson/jade/gold gets crisp enameled crystal reflections!
    """
    ss = 4
    W, H = w * ss, h * ss
    ys = np.linspace(0.0, 1.0, H, dtype=np.float32)[:, None]
    xs = np.linspace(0.0, 1.0, W, dtype=np.float32)[None, :]

    # Smooth upper specular glass dome (strongest in y=0.08..0.38, crisp falloff at midline)
    top_band = np.exp(-((ys - 0.19) / 0.13) ** 2) * 0.52
    # Thin razor highlight near top rim
    top_razor = np.exp(-((ys - 0.08) / 0.035) ** 2) * 0.42
    # Soft bottom rim bounce
    bot_bounce = np.exp(-((ys - 0.91) / 0.05) ** 2) * 0.16

    # Gentle horizontal end-fade so pill tips stay smooth
    edge_fade = np.clip(np.minimum(xs, 1.0 - xs) / 0.09, 0.0, 1.0) ** 0.7
    alpha = np.clip((top_band + top_razor + bot_bounce) * edge_fade, 0.0, 0.86)

    arr = np.zeros((H, W, 4), dtype=np.uint8)
    arr[:, :, :3] = 255
    arr[:, :, 3] = (alpha * 255.0).astype(np.uint8)
    return Image.fromarray(arr).resize((w, h), Image.Resampling.LANCZOS)


def build_sheen_sweep(w: int = 128, h: int = 64) -> Image.Image:
    """Diagonal 32-degree flowing light beam for animated energy shimmer."""
    ss = 2
    W, H = w * ss, h * ss
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    nx = (xx / W) * 2.0 - 1.0
    ny = (yy / H) * 2.0 - 1.0
    # Diagonal coordinate u
    u = nx + ny * 0.42
    beam_main = np.exp(-(u / 0.22) ** 2) * 0.78
    beam_sec = np.exp(-((u - 0.34) / 0.09) ** 2) * 0.38
    v_fade = np.clip(1.0 - (ny * ny) * 0.35, 0.0, 1.0)
    alpha = np.clip((beam_main + beam_sec) * v_fade, 0.0, 0.92)

    arr = np.zeros((H, W, 4), dtype=np.uint8)
    arr[:, :, 0] = 255
    arr[:, :, 1] = 252
    arr[:, :, 2] = 236
    arr[:, :, 3] = (alpha * 255.0).astype(np.uint8)
    return Image.fromarray(arr).resize((w, h), Image.Resampling.LANCZOS)


def build_tip_spark(size: int = 96) -> Image.Image:
    """Radiant additive leading-edge plasma meniscus + delicate 4-point star flare."""
    ss = 2
    S = size * ss
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    dx = (xx - S * 0.5) / (S * 0.5)
    dy = (yy - S * 0.5) / (S * 0.5)

    # Vertical glowing plasma sliver + hot core
    sliver = np.exp(-(dx / 0.16) ** 2 - (dy / 0.72) ** 2) * 0.85
    core = np.exp(-(dx * dx + dy * dy) / (0.24 ** 2)) * 0.95
    # Crisp 4-point star glint
    h_ray = np.exp(-(dy / 0.065) ** 2 - (dx / 0.62) ** 2) * 0.72
    v_ray = np.exp(-(dx / 0.065) ** 2 - (dy / 0.85) ** 2) * 0.82
    halo = np.exp(-(dx * dx + dy * dy) / (0.58 ** 2)) * 0.38

    val = np.clip(sliver + core + h_ray + v_ray + halo, 0.0, 1.0)
    # White-hot center fading to warm champagne-gold outer glow
    r = np.clip(255.0, 0, 255)
    g = np.clip(236.0 + 19.0 * core, 0, 255)
    b = np.clip(175.0 + 80.0 * core, 0, 255)

    arr = np.zeros((S, S, 4), dtype=np.uint8)
    arr[:, :, 0] = r
    arr[:, :, 1] = g.astype(np.uint8)
    arr[:, :, 2] = b.astype(np.uint8)
    arr[:, :, 3] = (val * 255.0).astype(np.uint8)
    return Image.fromarray(arr).resize((size, size), Image.Resampling.LANCZOS)


def build_drag_clock_medallion(size: int = 128) -> Image.Image:
    """4x supersampled sculpted obsidian-jade & antique-gold celestial clock medallion."""
    ss = 4
    S = size * ss
    cx = cy = S * 0.5
    canvas = Image.new("RGBA", (S, S), (0, 0, 0, 0))

    # Drop shadow
    sh = Image.new("L", (S, S), 0)
    ImageDraw.Draw(sh).ellipse((12 * ss, 15 * ss, S - 12 * ss, S - 9 * ss), fill=160)
    sh = sh.filter(ImageFilter.GaussianBlur(5 * ss))
    sh_im = Image.new("RGBA", (S, S), (4, 10, 14, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    dr = ImageDraw.Draw(canvas)
    # Outer antique-gold bezel ring
    r_out = 48 * ss
    dr.ellipse((cx - r_out - 2 * ss, cy - r_out - 2 * ss, cx + r_out + 2 * ss, cy + r_out + 2 * ss), fill=(12, 22, 26, 255))
    dr.ellipse((cx - r_out, cy - r_out, cx + r_out, cy + r_out), fill=(214, 174, 92, 255), outline=GOLD_HI, width=2 * ss)

    # Recessed obsidian-jade dial face
    r_in = 38 * ss
    dial_mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(dial_mask).ellipse((cx - r_in, cy - r_in, cx + r_in, cy + r_in), fill=255)
    dial = make_vgrad(S, S, (28, 62, 74), (10, 24, 32), sheen=0.18)
    dial.putalpha(dial_mask)
    canvas = Image.alpha_composite(canvas, dial)

    dr = ImageDraw.Draw(canvas)
    dr.ellipse((cx - r_in, cy - r_in, cx + r_in, cy + r_in), outline=(120, 88, 34, 230), width=2 * ss)

    # 12 delicate gold tick marks (cardinal ticks longer & jewel-tipped)
    for i in range(12):
        ang = math.radians(i * 30 - 90)
        card = (i % 3 == 0)
        r0 = (26 if card else 30) * ss
        r1 = 34 * ss
        dr.line((cx + math.cos(ang) * r0, cy + math.sin(ang) * r0, cx + math.cos(ang) * r1, cy + math.sin(ang) * r1),
                fill=GOLD_HI if card else GOLD_MID, width=(3 if card else 2) * ss)

    # Crisp luminous hands (10:10 dynamic silhouette)
    dr.line((cx, cy, cx + 18 * ss, cy - 16 * ss), fill=(255, 244, 196, 255), width=4 * ss)
    dr.line((cx, cy, cx - 12 * ss, cy - 22 * ss), fill=JADE_GEM, width=4 * ss)
    # Center gold pin
    dr.ellipse((cx - 5 * ss, cy - 5 * ss, cx + 5 * ss, cy + 5 * ss), fill=GOLD_HI, outline=GOLD_DEEP, width=ss)
    # Top crown jewel
    draw_diamond(dr, cx, cy - r_out + 1 * ss, 8 * ss, 8 * ss, JADE_GEM, outline=GOLD_HI, width=ss)

    return canvas.resize((size, size), Image.Resampling.LANCZOS)


# ═════════════════════════════════════════════════════════════════════════════
# 2. TIER-0 UNIFIED TOOLTIP / POPOVER / TOAST ART KIT (4x Supersampled 9-Slice)
# ═════════════════════════════════════════════════════════════════════════════

def build_tooltip_frame(w: int = 384, h: int = 384, dark: bool = True) -> Image.Image:
    """
    Flagship 4x supersampled 9-slice Tooltip & Popover Frame.
    Safe corner zone: 64px (all corners, filigree, and double-bevel rims sit cleanly inside 64px!).
    """
    ss = 4
    W, H = w * ss, h * ss
    pad = 14 * ss
    rad = 28 * ss

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Rich soft elevation drop shadow
    sh = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh).rounded_rectangle((pad + 1 * ss, pad + 6 * ss, W - pad - 1 * ss, H - pad + 6 * ss), radius=rad, fill=145 if dark else 118)
    sh = sh.filter(ImageFilter.GaussianBlur(8 * ss))
    sh_im = Image.new("RGBA", (W, H), (4, 10, 15, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    # Satin surface body
    body_mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(body_mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, fill=255)
    if dark:
        body = make_vgrad(W, H, OBS_TOP, OBS_BOT, sheen=0.07)
    else:
        body = make_vgrad(W, H, IVORY_TOP, IVORY_BOT, sheen=0.04)
    body.putalpha(body_mask)
    canvas = Image.alpha_composite(canvas, body)

    # Subtle upper ambient silk mist inside panel
    mist = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    nx = (xx - W * 0.5) / (W * 0.48)
    ny = (yy - pad) / (H * 0.34)
    g = np.exp(-(nx * nx * 0.8 + ny * ny * 1.4)) * (0.11 if dark else 0.08)
    m_arr = np.zeros((H, W, 4), dtype=np.uint8)
    m_arr[:, :, :3] = (92, 224, 198) if dark else (255, 252, 240)
    m_arr[:, :, 3] = np.clip(g * 255.0 * (np.asarray(body_mask, np.float32) / 255.0), 0, 255).astype(np.uint8)
    canvas = Image.alpha_composite(canvas, Image.fromarray(m_arr))

    dr = ImageDraw.Draw(canvas)
    if dark:
        # Dark outer crisp silhouette + sculpted antique-gold rim + inner celadon filigree
        dr.rounded_rectangle((pad - ss, pad - ss, W - pad + ss, H - pad + ss), radius=rad + ss, outline=(5, 12, 16, 220), width=2 * ss)
        dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=GOLD_MID, width=3.5 * ss if False else 4 * ss)
        dr.rounded_rectangle((pad + 2 * ss, pad + 2 * ss, W - pad - 2 * ss, H - pad - 2 * ss), radius=rad - 2 * ss, outline=(*GOLD_HI[:3], 135), width=ss)
        dr.rounded_rectangle((pad + 10 * ss, pad + 10 * ss, W - pad - 10 * ss, H - pad - 10 * ss), radius=rad - 10 * ss, outline=JADE_LINE, width=2 * ss)
        draw_corner_filigree(dr, pad + 16 * ss, pad + 16 * ss, W - pad - 16 * ss, H - pad - 16 * ss, (*GOLD_MID[:3], 210), arm=22 * ss, width=2 * ss, dot_r=3.5 * ss)
    else:
        # Museum-grade Xuan porcelain outer champagne-gold double bevel + soft celadon inner hairline
        dr.rounded_rectangle((pad - ss, pad - ss, W - pad + ss, H - pad + ss), radius=rad + ss, outline=(88, 66, 36, 130), width=2 * ss)
        dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=(204, 170, 102, 255), width=4 * ss)
        dr.rounded_rectangle((pad + 2 * ss, pad + 2 * ss, W - pad - 2 * ss, H - pad - 2 * ss), radius=rad - 2 * ss, outline=(255, 245, 212, 180), width=ss)
        dr.rounded_rectangle((pad + 10 * ss, pad + 10 * ss, W - pad - 10 * ss, H - pad - 10 * ss), radius=rad - 10 * ss, outline=(56, 126, 114, 92), width=2 * ss)
        draw_corner_filigree(dr, pad + 16 * ss, pad + 16 * ss, W - pad - 16 * ss, H - pad - 16 * ss, (192, 156, 86, 195), arm=22 * ss, width=2 * ss, dot_r=3.2 * ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_tooltip_subcard(w: int = 256, h: int = 160, dark: bool = True) -> Image.Image:
    """Recessed inner sub-card for skill blocks, stat dashboards, and status groups (9-slice 28,28,28,28)."""
    ss = 4
    W, H = w * ss, h * ss
    pad = 4 * ss
    rad = 18 * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, fill=255)
    if dark:
        body = make_vgrad(W, H, OBS_SUB_T, OBS_SUB_B, sheen=0.03)
    else:
        body = make_vgrad(W, H, IV_SUB_T, IV_SUB_B, sheen=0.02)
    body.putalpha(mask)
    canvas = Image.alpha_composite(canvas, body)

    # Subtle recessed top inner shadow (gives physical well depth without mud!)
    in_sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(in_sh).rounded_rectangle((pad, pad, W - pad, pad + 10 * ss), radius=rad,
                                            fill=(3, 10, 14, 95) if dark else (142, 118, 78, 42))
    in_sh = in_sh.filter(ImageFilter.GaussianBlur(3 * ss))
    in_sh.putalpha(ImageChops.multiply(in_sh.getchannel("A"), mask))
    canvas = Image.alpha_composite(canvas, in_sh)

    dr = ImageDraw.Draw(canvas)
    if dark:
        dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=(196, 168, 108, 128), width=2 * ss)
        dr.rounded_rectangle((pad + 2 * ss, pad + 2 * ss, W - pad - 2 * ss, H - pad - 2 * ss), radius=rad - 2 * ss, outline=(80, 198, 174, 52), width=ss)
    else:
        dr.rounded_rectangle((pad, pad, W - pad, H - pad), radius=rad, outline=(194, 166, 114, 155), width=2 * ss)
        dr.rounded_rectangle((pad + 2 * ss, pad + 2 * ss, W - pad - 2 * ss, H - pad - 2 * ss), radius=rad - 2 * ss, outline=(255, 253, 246, 180), width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_toast_ribbon(w: int = 512, h: int = 108) -> Image.Image:
    """Sculpted luxury obsidian-gold floating toast banner with diamond endcaps (9-slice 88,24,88,24)."""
    ss = 4
    W, H = w * ss, h * ss
    pad_x = 24 * ss
    pad_y = 14 * ss
    rad = (H - pad_y * 2) // 2

    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Elevated ambient shadow
    sh = Image.new("L", (W, H), 0)
    ImageDraw.Draw(sh).rounded_rectangle((pad_x, pad_y + 5 * ss, W - pad_x, H - pad_y + 6 * ss), radius=rad, fill=168)
    sh = sh.filter(ImageFilter.GaussianBlur(7 * ss))
    sh_im = Image.new("RGBA", (W, H), (3, 9, 13, 0))
    sh_im.putalpha(sh)
    canvas = Image.alpha_composite(canvas, sh_im)

    mask = Image.new("L", (W, H), 0)
    ImageDraw.Draw(mask).rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=rad, fill=244)
    body = make_vgrad(W, H, (22, 46, 56), (9, 20, 27), sheen=0.12)
    body.putalpha(mask)
    canvas = Image.alpha_composite(canvas, body)

    dr = ImageDraw.Draw(canvas)
    dr.rounded_rectangle((pad_x - ss, pad_y - ss, W - pad_x + ss, H - pad_y + ss), radius=rad + ss, outline=(5, 10, 14, 210), width=2 * ss)
    dr.rounded_rectangle((pad_x, pad_y, W - pad_x, H - pad_y), radius=rad, outline=GOLD_MID, width=3 * ss)
    dr.rounded_rectangle((pad_x + 7 * ss, pad_y + 7 * ss, W - pad_x - 7 * ss, H - pad_y - 7 * ss), radius=max(4, rad - 7 * ss), outline=(88, 224, 192, 92), width=2 * ss)

    # Left & right sculpted diamond finials
    cy = H * 0.5
    for cx in (pad_x + 4 * ss, W - pad_x - 4 * ss):
        draw_diamond(dr, cx, cy, 12 * ss, 12 * ss, (11, 24, 30, 250), outline=GOLD_MID, width=2 * ss)
        draw_diamond(dr, cx, cy, 7 * ss, 7 * ss, JADE_GEM, outline=GOLD_HI, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_pointer_arrow(w: int = 72, h: int = 40, dark: bool = True, point_up: bool = False) -> Image.Image:
    """Seamless sculpted gold-rimmed speech pointer triangle that welds cleanly onto tooltip frames."""
    ss = 4
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    dr = ImageDraw.Draw(canvas)

    cx = W * 0.5
    if point_up:
        pts = [(cx, 6 * ss), (W - 10 * ss, H), (10 * ss, H)]
        rim_pts = [(10 * ss, H), (cx, 6 * ss), (W - 10 * ss, H)]
    else:
        pts = [(10 * ss, 0), (W - 10 * ss, 0), (cx, H - 6 * ss)]
        rim_pts = [(10 * ss, 0), (cx, H - 6 * ss), (W - 10 * ss, 0)]

    fill_col = (*OBS_BOT, 255) if dark else (*IVORY_BOT, 255)
    rim_col = GOLD_MID if dark else (204, 170, 102, 255)

    dr.polygon(pts, fill=fill_col)
    dr.line(rim_pts, fill=rim_col, width=4 * ss)
    # Crisp jewel tip dot
    tip_y = (6 * ss) if point_up else (H - 6 * ss)
    draw_diamond(dr, cx, tip_y, 3.8 * ss, 3.8 * ss, GOLD_HI, outline=rim_col, width=ss)

    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_gold_divider(w: int = 512, h: int = 24) -> Image.Image:
    """Tapered antique-gold filigree divider with centered jade-gold diamond ornament."""
    ss = 2
    W, H = w * ss, h * ss
    canvas = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    cy = H // 2

    # Smooth horizontal tapered alpha line
    arr = np.zeros((H, W, 4), dtype=np.uint8)
    xs = np.linspace(-1.0, 1.0, W, dtype=np.float32)
    fade = np.clip(1.0 - np.abs(xs) ** 1.7, 0.0, 1.0)
    # Leave tiny halo gap around center diamond
    gap = np.clip((np.abs(xs) - 0.035) / 0.025, 0.0, 1.0)
    line_a = (fade * gap * 215.0).astype(np.uint8)
    for dy in (-1, 0, 1):
        mult = 1.0 if dy == 0 else 0.45
        arr[cy + dy, :, 0] = 226
        arr[cy + dy, :, 1] = 192
        arr[cy + dy, :, 2] = 118
        arr[cy + dy, :, 3] = (line_a * mult).astype(np.uint8)
    canvas = Image.alpha_composite(canvas, Image.fromarray(arr))

    dr = ImageDraw.Draw(canvas)
    cx = W * 0.5
    draw_diamond(dr, cx, cy, 9 * ss, 7.5 * ss, JADE_GEM, outline=GOLD_HI, width=2)
    draw_diamond(dr, cx - 22 * ss, cy, 4 * ss, 3.5 * ss, GOLD_MID)
    draw_diamond(dr, cx + 22 * ss, cy, 4 * ss, 3.5 * ss, GOLD_MID)
    return canvas.resize((w, h), Image.Resampling.LANCZOS)


def build_header_glow(w: int = 256, h: int = 128) -> Image.Image:
    """White-luminance top atmospheric header wash (tinted by element/semantic accent at runtime)."""
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (xx - w * 0.5) / (w * 0.52)
    ny = yy / float(h)
    radial = np.exp(-(nx * nx) * 0.85)
    vert = np.clip(1.0 - ny, 0.0, 1.0) ** 1.65
    alpha = np.clip(radial * vert * 0.85, 0.0, 1.0)
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    arr[:, :, :3] = 255
    arr[:, :, 3] = (alpha * 255.0).astype(np.uint8)
    return Image.fromarray(arr)


def main() -> None:
    TIER0_DIR.mkdir(parents=True, exist_ok=True)
    BATTLE_UI_DIR.mkdir(parents=True, exist_ok=True)
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)

    outputs = []

    def save(path: Path, im: Image.Image, label: str) -> None:
        path.parent.mkdir(parents=True, exist_ok=True)
        im.save(path, "PNG", optimize=True)
        outputs.append((label, im, path))
        kb = path.stat().st_size / 1024.0
        print(f"[TIER0] {label:32s} {im.size[0]:4d}x{im.size[1]:<4d} ({kb:5.1f} KB) -> {path.relative_to(ROOT)}")

    # Energy / Charge Bar Kit
    save(TIER0_DIR / "bar_charge_frame.png", build_charge_bar_frame(320, 56, full_gold=False), "bar_charge_frame")
    save(TIER0_DIR / "bar_charge_frame_full.png", build_charge_bar_frame(320, 56, full_gold=True), "bar_charge_frame_full")
    save(TIER0_DIR / "bar_drag_frame.png", build_drag_bar_frame(512, 64), "bar_drag_frame")
    save(TIER0_DIR / "bar_fill_crystal.png", build_fill_crystal(128, 64), "bar_fill_crystal")
    save(TIER0_DIR / "bar_fill_glass_overlay.png", build_fill_glass_overlay(128, 48), "bar_fill_glass_overlay")
    save(TIER0_DIR / "bar_sheen_sweep.png", build_sheen_sweep(128, 64), "bar_sheen_sweep")
    save(TIER0_DIR / "bar_tip_spark.png", build_tip_spark(96), "bar_tip_spark")
    save(BATTLE_UI_DIR / "battle_drag_clock.png", build_drag_clock_medallion(128), "battle_drag_clock (4x)")

    # Unified Tooltip / Popover / Toast Kit
    save(TIER0_DIR / "tooltip_frame_obsidian.png", build_tooltip_frame(384, 384, dark=True), "tooltip_frame_obsidian")
    save(TIER0_DIR / "tooltip_frame_ivory.png", build_tooltip_frame(384, 384, dark=False), "tooltip_frame_ivory")
    save(TIER0_DIR / "tooltip_subcard_obsidian.png", build_tooltip_subcard(256, 160, dark=True), "tooltip_subcard_obsidian")
    save(TIER0_DIR / "tooltip_subcard_ivory.png", build_tooltip_subcard(256, 160, dark=False), "tooltip_subcard_ivory")
    save(TIER0_DIR / "tooltip_toast_ribbon.png", build_toast_ribbon(512, 108), "tooltip_toast_ribbon")
    save(TIER0_DIR / "tooltip_pointer_down_obsidian.png", build_pointer_arrow(72, 40, dark=True, point_up=False), "pointer_down_obsidian")
    save(TIER0_DIR / "tooltip_pointer_up_obsidian.png", build_pointer_arrow(72, 40, dark=True, point_up=True), "pointer_up_obsidian")
    save(TIER0_DIR / "tooltip_pointer_down_ivory.png", build_pointer_arrow(72, 40, dark=False, point_up=False), "pointer_down_ivory")
    save(TIER0_DIR / "tooltip_divider_gold.png", build_gold_divider(512, 24), "tooltip_divider_gold")
    save(TIER0_DIR / "tooltip_header_glow.png", build_header_glow(256, 128), "tooltip_header_glow")

    # Build QA Contact Sheet (including live simulated tinted bar preview!)
    cols = 4
    rows = (len(outputs) + cols - 1) // cols + 1  # extra bottom row for live simulated charge bars
    cw, ch = 360, 210
    qa = Image.new("RGBA", (cols * cw, rows * ch), (14, 24, 32, 255))
    dr = ImageDraw.Draw(qa)

    for idx, (label, im, _) in enumerate(outputs):
        r, c = idx // cols, idx % cols
        ox, oy = c * cw, r * ch
        sc = min((cw - 28) / im.width, (ch - 48) / im.height)
        rz = im.resize((max(4, int(im.width * sc)), max(4, int(im.height * sc))), Image.Resampling.LANCZOS)
        qa.alpha_composite(rz, (ox + (cw - rz.width) // 2, oy + 32 + (ch - 40 - rz.height) // 2))
        dr.rectangle((ox, oy, ox + cw - 1, oy + ch - 1), outline=(52, 84, 92, 160), width=1)
        dr.text((ox + 10, oy + 8), label, fill=(244, 224, 168, 255))

    # Bottom simulation row: composite actual 5-layer charge bars at 28%, 62%, 88%, 100%
    sim_row_y = (rows - 1) * ch
    fill_base = Image.open(TIER0_DIR / "bar_fill_crystal.png").convert("RGBA")
    glass = Image.open(TIER0_DIR / "bar_fill_glass_overlay.png").convert("RGBA")
    spark = Image.open(TIER0_DIR / "bar_tip_spark.png").convert("RGBA")
    frame_n = Image.open(TIER0_DIR / "bar_charge_frame.png").convert("RGBA")
    frame_f = Image.open(TIER0_DIR / "bar_charge_frame_full.png").convert("RGBA")
    demos = [
        ("Sim 35% Water", 0.35, (64, 178, 255), False),
        ("Sim 68% Wood",  0.68, (64, 224, 136), False),
        ("Sim 86% Fire",  0.86, (255, 112, 68), False),
        ("Sim 100% READY", 1.00, (255, 212, 76), True),
    ]
    for i, (lbl, ratio, rgb, is_full) in enumerate(demos):
        ox = i * cw
        bw, bh = 300, 52
        bx, by = ox + (cw - bw) // 2, sim_row_y + 82
        # Dark recessed trough
        dr.rounded_rectangle((bx + 18, by + 11, bx + bw - 18, by + bh - 11), radius=14, fill=(8, 16, 22, 240))
        # Tinted liquid crystal fill
        inner_w = bw - 42
        inner_h = bh - 24
        fw = max(12, int(inner_w * ratio))
        arr = np.asarray(fill_base.resize((fw, inner_h), Image.Resampling.LANCZOS)).copy().astype(np.float32)
        arr[:, :, 0] *= rgb[0] / 255.0
        arr[:, :, 1] *= rgb[1] / 255.0
        arr[:, :, 2] *= rgb[2] / 255.0
        f_im = Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))
        qa.alpha_composite(f_im, (bx + 21, by + 12))
        qa.alpha_composite(glass.resize((fw, inner_h), Image.Resampling.LANCZOS), (bx + 21, by + 12))
        if not is_full:
            sp = spark.resize((36, 36), Image.Resampling.LANCZOS)
            qa.alpha_composite(sp, (bx + 21 + fw - 18, by + (bh - 36) // 2))
        fr = (frame_f if is_full else frame_n).resize((bw, bh), Image.Resampling.LANCZOS)
        qa.alpha_composite(fr, (bx, by))
        dr.rectangle((ox, sim_row_y, ox + cw - 1, sim_row_y + ch - 1), outline=(72, 112, 118, 180), width=1)
        dr.text((ox + 10, sim_row_y + 8), lbl, fill=(138, 244, 212, 255))

    qa.save(QA_OUT, "PNG", optimize=True)
    total_kb = sum(p.stat().st_size for _, _, p in outputs) / 1024.0
    print(f"[QA] Saved 18-piece Tier-0 Art Kit ({total_kb:.1f} KB total) -> {QA_OUT}")


if __name__ == "__main__":
    main()
