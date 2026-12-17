#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
2026 Tier-0 Puzzle & Dragons (智龙迷城) Kurokane-grade chiseled arcade Combo bitmap suite generator.

Uses 100% SIL OFL 1.1 commercial-free NotoSansSC-Black.otf condensed & sheared to replicate
Fontworks Kurokane's razor-sharp flat-sheared heavy terminals, fused jet-black outer contour,
3D downward extrusion shadow, crisp top enamel specular gloss, and 6-tier escalating electric
neon-metallic & prismatic rainbow gradients.

Outputs into unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/combo/:
  - combo_digit_{gold,ice,amber,blood,violet,mythic}_{0..9}.png  (60)
  - combo_label_{gold,ice,amber,blood,violet,mythic}.png         (6: 连击)
  - combo_unit_{gold,ice,amber,blood,violet,mythic}.png          (6: 连)
  - combo_sym_{gold,ice,amber,blood,violet,mythic}_x.png         (6: ×)
  - combo_sym_{gold,ice,amber,blood,violet,mythic}_dot.png       (6: .)
  - combo_ms_{break,wushuang,shenwei,tianxuan,chuanshuo,shenhua}.png (6)
"""
from __future__ import annotations

import os
import uuid
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
FONT_BLACK = ROOT / "fonts_tmp" / "NotoSansSC-Black.otf"
if not FONT_BLACK.exists():
    FONT_BLACK = ROOT.parent / "xiaochu2" / "fonts_tmp" / "NotoSansSC-Black.otf"
OUT_DIR = ROOT / "unity" / "Assets" / "Resources" / "Art" / "subpackages" / "pkg-battle" / "images" / "ui" / "battle" / "combo"

# 6-tier escalating PAD electric-metallic palettes: (top_hi, mid_main, bot_deep, glow_rgb, is_rainbow)
STYLES = {
    "gold":   ((255, 255, 232), (255, 224, 52),  (228, 122, 10), (255, 210, 56),  False),
    "ice":    ((242, 255, 255), (34, 230, 255),  (0, 116, 236),  (40, 222, 255),  False),
    "amber":  ((255, 254, 220), (255, 174, 24),  (232, 50, 6),   (255, 146, 28),  False),
    "blood":  ((255, 242, 238), (255, 62, 54),   (180, 6, 22),   (255, 60, 72),   False),
    "violet": ((255, 240, 255), (244, 72, 255),  (136, 20, 234), (234, 74, 255),  False),
    "mythic": ((255, 255, 255), (255, 255, 255), (255, 255, 255),(255, 226, 140), True),
}

MILESTONES = [
    ("break",     "破竹!", "gold"),
    ("wushuang",  "无双!", "ice"),
    ("shenwei",   "神威!", "blood"),
    ("tianxuan",  "天玄!", "violet"),
    ("chuanshuo", "传说!", "amber"),
    ("shenhua",   "神话!", "mythic"),
]


def ensure_sprite_meta(png_path: Path):
    meta_path = Path(str(png_path) + ".meta")
    if meta_path.exists():
        return
    guid = uuid.uuid4().hex
    meta_path.write_text(f"""fileFormatVersion: 2
guid: {guid}
TextureImporter:
  internalIDToNameTable: []
  externalObjects: {{}}
  serializedVersion: 14
  mipmaps:
    mipMapMode: 0
    enableMipMap: 0
    sRGBTexture: 1
    linearTexture: 0
    fadeOut: 0
    borderMipMap: 0
    mipMapsPreserveCoverage: 0
    alphaTestReferenceValue: 0.5
    mipMapFadeDistanceStart: 1
    mipMapFadeDistanceEnd: 3
  bumpmap:
    convertToNormalMap: 0
    externalNormalMap: 0
    heightScale: 0.25
    normalMapFilter: 0
    flipGreenChannel: 0
  isReadable: 0
  webStreaming: 0
  priorityLevel: 0
  uploadedMode: 2
  streamingMipmaps: 0
  streamingMipmapsPriority: 0
  vTOnly: 0
  ignoreMipmapLimit: 0
  grayScaleToAlpha: 0
  generateCubemap: 6
  cubemapConvolution: 0
  seamlessCubemap: 0
  textureFormat: 1
  maxTextureSize: 512
  textureSettings:
    serializedVersion: 2
    filterMode: 1
    aniso: 1
    mipBias: 0
    wrapU: 1
    wrapV: 1
    wrapW: 1
  nPOTScale: 0
  lightmap: 0
  compressionQuality: 50
  spriteMode: 1
  spriteExtrude: 1
  spriteMeshType: 1
  alignment: 0
  spritePivot: {{x: 0.5, y: 0.5}}
  spritePixelsToUnits: 100
  spriteBorder: {{x: 0, y: 0, z: 0, w: 0}}
  spriteGenerateFallbackPhysicsShape: 1
  alphaUsage: 1
  alphaIsTransparency: 1
  spriteTessellationDetail: -1
  textureType: 8
  textureShape: 1
  singleChannelComponent: 0
  flipbookRows: 1
  flipbookColumns: 1
  maxTextureSizeSet: 0
""", encoding="utf-8")


def hsv_to_rgb_np(h, s, v):
    h6 = (h % 1.0) * 6.0
    i = np.floor(h6).astype(np.int32)
    f = h6 - i
    p = v * (1.0 - s)
    q = v * (1.0 - s * f)
    t = v * (1.0 - s * (1.0 - f))
    r = np.choose(i % 6, [v, q, p, p, t, v])
    g = np.choose(i % 6, [t, v, v, q, p, p])
    b = np.choose(i % 6, [p, p, t, v, v, q])
    return np.stack([r, g, b], axis=-1)


def render_kurokane_sprite(
    text: str,
    style_key: str,
    size: int = 148,
    condense_x: float = 0.82,
    shear_x: float = -0.14,
    stroke_px: int = 11,
    extrude_y: int = 8,
    glow_radius: float = 4.2,
    glow_strength: float = 0.50,
    tracking: int = -4,
    rainbow_phase: float = 0.0,
    fixed_ref_char: str | None = "8",
) -> Image.Image:
    """
    Bake a razor-sharp Kurokane arcade glyph sprite with tight consistent padding so adjacent
    sprites fuse cleanly into one jet-black sticker silhouette in Unity runtime layout!
    """
    ss = 2
    f_sz = size * ss
    font = ImageFont.truetype(str(FONT_BLACK), f_sz)

    # Measure reference cap height so all digits 0-9 share identical vertical scale & gradient phase
    ref_bb = font.getbbox(fixed_ref_char) if fixed_ref_char else font.getbbox(text[0])
    ref_h = max(4, ref_bb[3] - ref_bb[1])

    # Render glyphs tightly
    glyphs = []
    sw = 0
    y_top, y_bot = ref_bb[1], ref_bb[3]
    trk = tracking * ss
    for ci, ch in enumerate(text):
        bb = font.getbbox(ch)
        gw = max(1, bb[2] - bb[0])
        glyphs.append((ch, bb, gw))
        sw += gw + (trk if ci > 0 else 0)
        y_top = min(y_top, bb[1])
        y_bot = max(y_bot, bb[3])

    ink_h = max(4, y_bot - y_top)
    pad = int((stroke_px + extrude_y + glow_radius + 10) * ss)
    # Build tight mask
    m_raw = Image.new("L", (max(8, sw + 24), ink_h + 24), 0)
    md = ImageDraw.Draw(m_raw)
    cx = 12
    for ci, (ch, bb, gw) in enumerate(glyphs):
        if ci > 0:
            cx += trk
        md.text((cx - bb[0], 12 - y_top), ch, font=font, fill=255)
        cx += gw

    arr_raw = np.array(m_raw)
    ys, xs = np.where(arr_raw > 20)
    if len(ys) == 0:
        return Image.new("RGBA", (8, 8), (0, 0, 0, 0))
    m_tight = m_raw.crop((int(xs.min()), int(ys.min()), int(xs.max()) + 1, int(ys.max()) + 1))

    # Horizontal condense
    cw = max(2, int(round(m_tight.width * condense_x)))
    m_tight = m_tight.resize((cw, m_tight.height), Image.Resampling.LANCZOS)

    # Place onto padded canvas (preserve exact cap-height reference frame for digits)
    canv_w = m_tight.width + pad * 2
    canv_h = max(ref_h, m_tight.height) + pad * 2
    mask_im = Image.new("L", (canv_w, canv_h), 0)
    # Anchor glyph bottom to consistent baseline for '.' vs full digits
    base_y = pad + max(ref_h, m_tight.height)
    if text == ".":
        py = base_y - m_tight.height
    elif text == "×":
        py = pad + (max(ref_h, m_tight.height) - m_tight.height) // 2
    else:
        py = base_y - m_tight.height
    mask_im.paste(m_tight, (pad, py))

    # Kinetic forward italic shear
    shift_px = int(abs(shear_x) * mask_im.height)
    sheared_w = mask_im.width + shift_px
    cy_mid = mask_im.height * 0.5
    a, b, c = 1.0, -shear_x, shear_x * cy_mid - shift_px * 0.5
    mask_im = mask_im.transform(
        (sheared_w, mask_im.height),
        Image.Transform.AFFINE,
        (a, b, c, 0.0, 1.0, 0.0),
        resample=Image.Resampling.BICUBIC,
    )

    m_arr = np.array(mask_im, dtype=np.float32) / 255.0
    m_arr = np.clip((m_arr - 0.20) / 0.60, 0.0, 1.0)
    ys2, xs2 = np.where(m_arr > 0.25)
    if len(ys2) == 0:
        return Image.new("RGBA", (8, 8), (0, 0, 0, 0))
    # Use consistent vertical gradient range tied to glyph ink bounds (or ref_h for '.'/'×')
    y_min = int(ys2.min()) if text not in (".", "×") else pad
    y_max = int(ys2.max()) if text not in (".", "×") else (pad + ref_h)
    x_min, x_max = int(xs2.min()), int(xs2.max())
    gh = max(1, y_max - y_min)
    gw = max(1, x_max - x_min)

    H, W = m_arr.shape
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ny = np.clip((yy - y_min) / float(gh), 0.0, 1.0)
    nx = np.clip((xx - x_min) / float(gw), 0.0, 1.0)

    top_c, mid_c, bot_c, glow_c, is_rainbow = STYLES[style_key]
    if is_rainbow:
        # Seamless vivid diagonal prismatic rainbow
        hue = (nx * 0.48 + ny * 0.52 + rainbow_phase) % 1.0
        rgb_rain = hsv_to_rgb_np(hue, np.full_like(hue, 0.88), np.full_like(hue, 1.0)) * 255.0
        top_lift = np.clip(1.0 - ny / 0.34, 0.0, 1.0) ** 1.35 * 0.58
        fill_rgb = rgb_rain * (1.0 - top_lift[:, :, None]) + 255.0 * top_lift[:, :, None]
        band = np.exp(-((ny - 0.34) / 0.06) ** 2) * 0.28
        fill_rgb = np.clip(fill_rgb + band[:, :, None] * 140.0, 0, 255)
    else:
        c0 = np.array(top_c, dtype=np.float32)
        c1 = np.array(mid_c, dtype=np.float32)
        c2 = np.array(bot_c, dtype=np.float32)
        t_top = np.clip(ny / 0.42, 0.0, 1.0)[:, :, None]
        t_bot = np.clip((ny - 0.42) / 0.58, 0.0, 1.0)[:, :, None]
        fill_rgb = c0 * (1.0 - t_top) + c1 * t_top * (1.0 - t_bot) + c2 * t_bot
        spec_cut = np.clip((0.43 - ny) / 0.055, 0.0, 1.0) * (0.28 + 0.26 * (1.0 - ny))
        fill_rgb = np.clip(fill_rgb + spec_cut[:, :, None] * 85.0, 0, 255)

    # Crisp top inner-bevel catch-light
    m_pil = Image.fromarray((m_arr * 255).astype(np.uint8))
    eroded = np.array(m_pil.filter(ImageFilter.MinFilter(5)), dtype=np.float32) / 255.0
    inner_edge = np.clip(m_arr - eroded, 0.0, 1.0) * np.clip(1.0 - ny * 1.4, 0.0, 1.0)
    fill_rgb = np.clip(fill_rgb + inner_edge[:, :, None] * 115.0, 0, 255)

    # Heavy jet-black outer stroke (NO pale cream inner stroke!)
    st_r = max(3, int(stroke_px * ss))
    stroke_pil = m_pil
    rem = st_r
    while rem > 0:
        step = min(rem, 6)
        stroke_pil = stroke_pil.filter(ImageFilter.MaxFilter(step * 2 + 1))
        rem -= step
    stroke_pil = stroke_pil.filter(ImageFilter.GaussianBlur(radius=1.2))
    stroke_a = np.clip((np.array(stroke_pil, dtype=np.float32) / 255.0 - 0.25) / 0.50, 0.0, 1.0)

    # Solid 3D jet-black downward extrusion shadow
    ext_steps = max(1, int(extrude_y * ss))
    ext_a = stroke_a.copy()
    for dy_s in range(2, ext_steps + 1, 2):
        dx_s = max(0, dy_s // 4)
        shifted = np.zeros_like(stroke_a)
        shifted[dy_s:, dx_s:] = stroke_a[:-dy_s, :W - dx_s] if dx_s > 0 else stroke_a[:-dy_s, :]
        ext_a = np.maximum(ext_a, shifted)

    # Tight outer chromatic electric rim aura (compact so kerning fuses seamlessly!)
    glow_pil = stroke_pil.filter(ImageFilter.GaussianBlur(radius=max(1.0, glow_radius * ss)))
    glow_a = np.clip((np.array(glow_pil, dtype=np.float32) / 255.0) * glow_strength, 0.0, 0.85)

    out = np.zeros((H, W, 4), dtype=np.float32)

    def blend(col_rgb, a_map):
        nonlocal out
        a = np.clip(a_map, 0.0, 1.0)
        if col_rgb.ndim == 1:
            col_rgb = col_rgb[None, None, :]
        na = a + out[:, :, 3] * (1.0 - a)
        safe = np.maximum(na, 1e-6)
        out[:, :, :3] = (col_rgb * a[:, :, None] + out[:, :, :3] * out[:, :, 3:4] * (1.0 - a[:, :, None])) / safe[:, :, None]
        out[:, :, 3] = na

    if is_rainbow:
        glow_map = hsv_to_rgb_np((nx * 0.48 + ny * 0.52 + rainbow_phase) % 1.0, np.full_like(nx, 0.85), np.full_like(nx, 1.0)) * 255.0
        blend(glow_map, glow_a)
    else:
        blend(np.array(glow_c, dtype=np.float32), glow_a)

    blend(np.array([5.0, 7.0, 12.0], dtype=np.float32), ext_a * 0.98)
    blend(fill_rgb, m_arr)

    # Tight crop horizontally; for digits keep consistent top/bottom vertical framing so all digits align on baseline!
    nz_y, nz_x = np.where(out[:, :, 3] > 0.03)
    if len(nz_y) == 0:
        return Image.new("RGBA", (8, 8), (0, 0, 0, 0))
    mrg = 2 * ss
    x0, x1 = max(0, int(nz_x.min()) - mrg), min(W, int(nz_x.max()) + mrg)
    if fixed_ref_char and text in "0123456789":
        y0 = max(0, pad - int((stroke_px + glow_radius + 4) * ss))
        y1 = min(H, pad + ref_h + int((stroke_px + extrude_y + glow_radius + 4) * ss))
    else:
        y0, y1 = max(0, int(nz_y.min()) - mrg), min(H, int(nz_y.max()) + mrg)

    cropped = out[y0:y1, x0:x1]
    rgba = np.zeros((cropped.shape[0], cropped.shape[1], 4), dtype=np.uint8)
    rgba[:, :, :3] = np.clip(cropped[:, :, :3], 0, 255).astype(np.uint8)
    rgba[:, :, 3] = np.clip(cropped[:, :, 3] * 255.0, 0, 255).astype(np.uint8)
    im = Image.fromarray(rgba)
    return im.resize((max(1, im.width // ss), max(1, im.height // ss)), Image.Resampling.LANCZOS)


def main():
    assert FONT_BLACK.exists(), f"Missing {FONT_BLACK}"
    OUT_DIR.mkdir(parents=True, exist_ok=True)
    count = 0

    for style in STYLES:
        # 1. Digits 0..9 (uniform vertical cap-height frame for rock-solid baseline alignment!)
        for d in range(10):
            phase = (d * 0.09) % 1.0
            im = render_kurokane_sprite(
                str(d), style, size=144, condense_x=0.82, shear_x=-0.14,
                stroke_px=11, extrude_y=8, glow_radius=4.0, glow_strength=0.48,
                rainbow_phase=phase, fixed_ref_char="8",
            )
            p = OUT_DIR / f"combo_digit_{style}_{d}.png"
            im.save(p, optimize=True)
            ensure_sprite_meta(p)
            count += 1

        # 2. Fused "连击" label (center arena)
        im_lbl = render_kurokane_sprite(
            "连击", style, size=112, condense_x=0.88, shear_x=-0.14,
            stroke_px=10, extrude_y=7, glow_radius=4.2, glow_strength=0.50,
            tracking=-6, rainbow_phase=0.35, fixed_ref_char=None,
        )
        p_lbl = OUT_DIR / f"combo_label_{style}.png"
        im_lbl.save(p_lbl, optimize=True)
        ensure_sprite_meta(p_lbl)
        count += 1

        # 3. Single "连" unit (on-board combo stamps)
        im_u = render_kurokane_sprite(
            "连", style, size=112, condense_x=0.88, shear_x=-0.14,
            stroke_px=10, extrude_y=7, glow_radius=4.0, glow_strength=0.50,
            rainbow_phase=0.42, fixed_ref_char=None,
        )
        p_u = OUT_DIR / f"combo_unit_{style}.png"
        im_u.save(p_u, optimize=True)
        ensure_sprite_meta(p_u)
        count += 1

        # 4. Multiplier symbol "×"
        im_x = render_kurokane_sprite(
            "×", style, size=116, condense_x=0.90, shear_x=-0.13,
            stroke_px=10, extrude_y=7, glow_radius=3.8, glow_strength=0.48,
            rainbow_phase=0.05, fixed_ref_char="8",
        )
        p_x = OUT_DIR / f"combo_sym_{style}_x.png"
        im_x.save(p_x, optimize=True)
        ensure_sprite_meta(p_x)
        count += 1

        # 5. Decimal dot "."
        im_dot = render_kurokane_sprite(
            ".", style, size=136, condense_x=0.92, shear_x=-0.12,
            stroke_px=9, extrude_y=6, glow_radius=3.4, glow_strength=0.46,
            rainbow_phase=0.62, fixed_ref_char="8",
        )
        p_dot = OUT_DIR / f"combo_sym_{style}_dot.png"
        im_dot.save(p_dot, optimize=True)
        ensure_sprite_meta(p_dot)
        count += 1

    # 6. Milestone seals (破竹! / 无双! / 神威! / 天玄! / 传说! / 神话!)
    for key, text, style in MILESTONES:
        im_ms = render_kurokane_sprite(
            text, style, size=88, condense_x=0.90, shear_x=-0.16,
            stroke_px=9, extrude_y=6, glow_radius=5.0, glow_strength=0.58,
            tracking=-4, rainbow_phase=0.15, fixed_ref_char=None,
        )
        p_ms = OUT_DIR / f"combo_ms_{key}.png"
        im_ms.save(p_ms, optimize=True)
        ensure_sprite_meta(p_ms)
        count += 1

    print(f"[OK] Baked {count} Kurokane PAD Combo sprites into {OUT_DIR}")


if __name__ == "__main__":
    main()
