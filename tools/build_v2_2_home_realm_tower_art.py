#!/usr/bin/env python3
"""
v2.2.0 Home / Secret Realm / Tower Style A Asset Pipeline:
1. BiRefNet (birefnet-general) cutouts for tower_pagoda.png & realm_gate_base
2. Element-aura synthesis for realm_gate_{metal,wood,water,fire,earth}.png
3. High-res Style A backgrounds (title_screen.jpg & scene_realm.jpg)
4. 2x supersampled Style A UI plates (nav_arrow_*, nodes_sheet, realm_diff_*, realm_btn_cta, tower_meta_strip_bg)
5. QA inspection contact sheets (cutouts on dark checkboard + Home winding path calibration overlay)
"""
import os
import shutil
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageEnhance, ImageChops
from rembg import remove, new_session

ROOT = "/Users/huyi/dk_proj/xiaochu2"
ART_DIR = "/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d"

SRC_PAGODA = f"{ART_DIR}/celadon_jade_nine_story_pagoda_1796468743623.jpg"
SRC_REALM_BG = f"{ART_DIR}/five_element_realm_bg_v2_1796468760834.jpg"
SRC_GATE = f"{ART_DIR}/spirit_sanctuary_portal_gate_v2_1796468759309.jpg"
SRC_HOME_BG = f"{ART_DIR}/xianxia_world_map_celadon_jade_refined_1796468878550.jpg"

OUT_HOME_RES = f"{ROOT}/unity/Assets/Resources/Art/images/bg/title_screen.jpg"
OUT_HOME_CDN = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg/title_screen.jpg"
OUT_REALM_BG = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg/scene_realm.jpg"
OUT_PAGODA = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/ui/tower/tower_pagoda.png"
OUT_TOWER_META = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/ui/tower/tower_meta_strip_bg.png"
OUT_TOWER_CTA = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/ui/tower/tower_btn_cta.png"
OUT_REALM_DIR = f"{ROOT}/unity/Assets/ArtCdn/subpackages/pkg-scene/images/ui/realm"
OUT_MAP_NODES = f"{ROOT}/unity/Assets/Resources/Art/images/ui/map/nodes_sheet.png"
OUT_ARROW_L = f"{ROOT}/unity/Assets/Resources/Art/images/ui/icon/nav_arrow_left.png"
OUT_ARROW_R = f"{ROOT}/unity/Assets/Resources/Art/images/ui/icon/nav_arrow_right.png"
QA_DIR = f"{ROOT}/docs/ui-redesign"

# Calibrated 8-node coordinates directly on the new white-jade staircase of title_screen.jpg
# (normalized x, y from top-left; TitleView will place directly at (x-0.5)*1080, (0.5-y)*1920)
HOME_PATH_POINTS = [
    (0.640, 0.752),  # 1: Lower-right jade bridge crown
    (0.365, 0.642),  # 2: Left pine-tree circular jade terrace
    (0.495, 0.562),  # 3: Mid-stairs sweeping toward waterfall
    (0.732, 0.488),  # 4: Carved jade archway above waterfall
    (0.578, 0.422),  # 5: Ascending curve left of archway
    (0.456, 0.360),  # 6: Upper-left misty emerald cliff bend
    (0.608, 0.300),  # 7: Final stairway approach to summit
    (0.768, 0.222),  # 8: Glowing celadon-and-gold cliff pavilion (Boss)
]


def clean_cutout_alpha(img_rgba: Image.Image, bg_rgb=(24, 34, 44), alpha_cutoff=18, dehalo_strength=0.65) -> Image.Image:
    """Clean BiRefNet cutout: trim alpha dust + remove dark-slate edge fringe via un-premultiply."""
    arr = np.array(img_rgba, dtype=np.float32)
    a = arr[:, :, 3]
    # Hard kill ultra-low alpha dust
    a = np.where(a < alpha_cutoff, 0.0, a)
    # Soft ramp near cutoff for clean anti-aliased boundary
    ramp = np.clip((a - alpha_cutoff) / 24.0, 0.0, 1.0)
    a_norm = (a / 255.0) * ramp

    # Decontaminate edge pixels blended against dark slate bg
    edge = (a_norm > 0.02) & (a_norm < 0.92)
    rgb = arr[:, :, :3].copy()
    bg = np.array(bg_rgb, dtype=np.float32)
    if np.any(edge):
        eff_a = np.maximum(a_norm[edge, None], 0.28)
        unpremult = (rgb[edge] - bg * (1.0 - eff_a)) / eff_a
        rgb[edge] = rgb[edge] * (1.0 - dehalo_strength) + np.clip(unpremult, 0, 255) * dehalo_strength

    out = np.zeros_like(arr, dtype=np.uint8)
    out[:, :, :3] = np.clip(rgb, 0, 255).astype(np.uint8)
    out[:, :, 3] = np.clip(a_norm * 255.0, 0, 255).astype(np.uint8)
    res = Image.fromarray(out, "RGBA")
    bbox = res.getbbox()
    if bbox:
        pad = 10
        x0 = max(0, bbox[0] - pad)
        y0 = max(0, bbox[1] - pad)
        x1 = min(res.width, bbox[2] + pad)
        y1 = min(res.height, bbox[3] + pad)
        res = res.crop((x0, y0, x1, y1))
    return res


def fit_on_canvas(img: Image.Image, target_w: int, target_h: int, margin_x=16, margin_y=16, bottom_align=True) -> Image.Image:
    avail_w = target_w - margin_x * 2
    avail_h = target_h - margin_y * 2
    scale = min(avail_w / img.width, avail_h / img.height)
    nw = max(1, int(round(img.width * scale)))
    nh = max(1, int(round(img.height * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    canvas = Image.new("RGBA", (target_w, target_h), (0, 0, 0, 0))
    ox = (target_w - nw) // 2
    oy = (target_h - margin_y - nh) if bottom_align else (target_h - nh) // 2
    canvas.paste(resized, (ox, oy), resized)
    return canvas


def build_pagoda(session):
    print("[1/6] BiRefNet cutting out 9-story Celadon-Jade Pagoda...")
    raw = Image.open(SRC_PAGODA).convert("RGBA")
    cut = remove(raw, session=session)
    cleaned = clean_cutout_alpha(cut, bg_rgb=(24, 34, 44), alpha_cutoff=22, dehalo_strength=0.70)
    # Match existing tower_pagoda.png dimensions (911 x 1278) so aspect ratio fits perfectly
    final = fit_on_canvas(cleaned, 911, 1278, margin_x=24, margin_y=14, bottom_align=True)
    os.makedirs(os.path.dirname(OUT_PAGODA), exist_ok=True)
    final.save(OUT_PAGODA, "PNG", optimize=True)
    print(f"  -> Saved {OUT_PAGODA} ({final.size})")
    return final


def tint_gate_element(base_rgba: Image.Image, element: str) -> Image.Image:
    """
    Create element-specific luminous portal gate variants while keeping the carved jade-gold stone architecture intact:
    - Tints the neutral silver-aqua inner portal energy veil + top diamond gem
    - Adds delicate elemental rim luminescence inside the portal arch
    """
    w, h = base_rgba.size
    arr = np.array(base_rgba, dtype=np.float32)
    rgb = arr[:, :, :3]
    alpha = arr[:, :, 3]

    # Normalized pixel coords
    yy, xx = np.mgrid[0:h, 0:w]
    xn = xx / float(w)
    yn = yy / float(h)

    # Element palette: (mid_tint, bright_tint, glow_rgb, gem_rgb)
    palettes = {
        "metal": (
            np.array([218, 188, 114], dtype=np.float32),
            np.array([255, 246, 206], dtype=np.float32),
            np.array([255, 220, 124], dtype=np.float32),
            np.array([255, 232, 138], dtype=np.float32),
        ),
        "wood": (
            np.array([72, 198, 138], dtype=np.float32),
            np.array([204, 255, 224], dtype=np.float32),
            np.array([86, 234, 162], dtype=np.float32),
            np.array([92, 245, 168], dtype=np.float32),
        ),
        "water": (
            np.array([64, 164, 232], dtype=np.float32),
            np.array([206, 244, 255], dtype=np.float32),
            np.array([78, 200, 255], dtype=np.float32),
            np.array([96, 214, 255], dtype=np.float32),
        ),
        "fire": (
            np.array([232, 92, 52], dtype=np.float32),
            np.array([255, 222, 148], dtype=np.float32),
            np.array([255, 132, 58], dtype=np.float32),
            np.array([255, 118, 56], dtype=np.float32),
        ),
        "earth": (
            np.array([206, 152, 68], dtype=np.float32),
            np.array([255, 234, 174], dtype=np.float32),
            np.array([242, 186, 86], dtype=np.float32),
            np.array([246, 194, 88], dtype=np.float32),
        ),
    }
    mid_c, hi_c, glow_c, gem_c = palettes[element]

    # 1. Inner portal veil mask (inside the carved arch & between the pillars, above steps)
    # In spirit_sanctuary_portal_gate_v2 (fitted to 1024x1384):
    # Check cool-neutral bright silver/aqua pixels inside arch region (avoiding warm gold scrolls!)
    r, g, b = rgb[:, :, 0], rgb[:, :, 1], rgb[:, :, 2]
    lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0
    # Warm gold/ivory stone has r > b + 12; inner portal veil is neutral-cool (b >= r - 10)
    cool_neutral = np.clip((b - r + 14.0) / 22.0, 0.0, 1.0)
    # Arch geometry mask: rectangle x in [0.315, 0.685], y in [0.34, 0.855] + semicircular top centered at (0.5, 0.36), rx=0.185, ry=0.115
    in_rect = (xn >= 0.315) & (xn <= 0.685) & (yn >= 0.355) & (yn <= 0.855)
    in_arch = (((xn - 0.5) / 0.182) ** 2 + ((yn - 0.360) / 0.112) ** 2) <= 1.0
    veil_geo = (in_rect | in_arch).astype(np.float32)
    # Feather geo mask
    veil_geo_img = Image.fromarray((veil_geo * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(radius=8))
    veil_mask = (np.array(veil_geo_img, dtype=np.float32) / 255.0) * cool_neutral * (alpha > 120)

    # 2. Top diamond crystal mask (around center top crest x in [0.43, 0.57], y in [0.02, 0.15])
    gem_geo = (((xn - 0.5) / 0.075) ** 2 + ((yn - 0.088) / 0.062) ** 2) <= 1.0
    # Exclude warm gold borders around crystal
    gem_cool = np.clip((g - r + 18.0) / 24.0, 0.0, 1.0)
    gem_mask = gem_geo.astype(np.float32) * gem_cool * (alpha > 80)
    gem_mask = np.array(Image.fromarray((gem_mask * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(radius=3)), dtype=np.float32) / 255.0

    # Recolor inner veil using luminance-mapped elemental gradient (preserving all silk energy streaks!)
    # Vertical gradient: brighter near bottom mist & core, deeper richer hue near upper arch
    v_grad = np.clip((yn - 0.25) / 0.60, 0.0, 1.0)
    t = np.clip((lum - 0.42) / 0.52, 0.0, 1.0)
    # Mix mid and hi smoothly with streaks emphasized
    veil_rgb = (
        mid_c[None, None, :] * (1.0 - t[:, :, None] * 0.72)
        + hi_c[None, None, :] * (t[:, :, None] * 0.72)
    )
    # Add subtle center energy core shimmer
    core_dist = np.sqrt(((xn - 0.5) / 0.18) ** 2 + ((yn - 0.58) / 0.28) ** 2)
    core_boost = np.clip(1.0 - core_dist, 0.0, 1.0) ** 1.8
    veil_rgb = np.clip(veil_rgb + hi_c[None, None, :] * (core_boost[:, :, None] * 0.22) + glow_c[None, None, :] * (v_grad[:, :, None] * 0.08), 0, 255)

    out_rgb = rgb.copy()
    vm = veil_mask[:, :, None] * 0.88
    out_rgb = out_rgb * (1.0 - vm) + veil_rgb * vm

    # Recolor top crystal gem
    gem_rgb = gem_c[None, None, :] * (0.45 + 0.65 * lum[:, :, None]) + hi_c[None, None, :] * (np.maximum(0, lum - 0.72)[:, :, None] * 0.9)
    gm = gem_mask[:, :, None] * 0.92
    out_rgb = out_rgb * (1.0 - gm) + np.clip(gem_rgb, 0, 255) * gm

    # Add soft elemental aura glow halo bleeding subtly onto inner frame edge & around top crystal
    halo_src = np.clip(veil_mask * 0.55 + gem_mask * 0.95, 0.0, 1.0)
    halo_blur = np.array(
        Image.fromarray((halo_src * 255).astype(np.uint8), "L").filter(ImageFilter.GaussianBlur(radius=22)),
        dtype=np.float32,
    ) / 255.0
    # Apply subtle additive light spill on stone & slight exterior glow around top gem
    spill = halo_blur * (alpha > 120) * (1.0 - veil_mask * 0.85) * 0.24
    out_rgb = np.clip(out_rgb + glow_c[None, None, :] * spill[:, :, None], 0, 255)

    out = np.zeros_like(arr, dtype=np.uint8)
    out[:, :, :3] = out_rgb.astype(np.uint8)
    out[:, :, 3] = alpha.astype(np.uint8)
    return Image.fromarray(out, "RGBA")


def build_realm_gates(session):
    print("[2/6] BiRefNet cutting out Spirit Sanctuary Portal Gate & generating 5 elemental gates...")
    raw = Image.open(SRC_GATE).convert("RGBA")
    cut = remove(raw, session=session)
    cleaned = clean_cutout_alpha(cut, bg_rgb=(20, 29, 38), alpha_cutoff=22, dehalo_strength=0.70)
    base = fit_on_canvas(cleaned, 1024, 1384, margin_x=18, margin_y=14, bottom_align=True)

    os.makedirs(OUT_REALM_DIR, exist_ok=True)
    gates = {}
    for el in ["metal", "wood", "water", "fire", "earth"]:
        g = tint_gate_element(base, el)
        out_p = f"{OUT_REALM_DIR}/realm_gate_{el}.png"
        g.save(out_p, "PNG", optimize=True)
        gates[el] = g
        print(f"  -> Saved {out_p} ({g.size})")
    return gates


def build_backgrounds():
    print("[3/6] Installing Style A Home Winding-Path BG & Secret Realm Sanctuary BG...")
    # Home BG -> 900x1600 crisp 9:16 JPEG in BOTH Resources and ArtCdn
    home = Image.open(SRC_HOME_BG).convert("RGB")
    home_900 = home.resize((900, 1600), Image.Resampling.LANCZOS)
    os.makedirs(os.path.dirname(OUT_HOME_RES), exist_ok=True)
    os.makedirs(os.path.dirname(OUT_HOME_CDN), exist_ok=True)
    home_900.save(OUT_HOME_RES, "JPEG", quality=92, optimize=True)
    home_900.save(OUT_HOME_CDN, "JPEG", quality=92, optimize=True)
    print(f"  -> Saved {OUT_HOME_RES} & ArtCdn mirror ({home_900.size})")

    # Secret Realm BG -> 900x1600 crisp 9:16 JPEG
    realm = Image.open(SRC_REALM_BG).convert("RGB")
    realm_900 = realm.resize((900, 1600), Image.Resampling.LANCZOS)
    os.makedirs(os.path.dirname(OUT_REALM_BG), exist_ok=True)
    realm_900.save(OUT_REALM_BG, "JPEG", quality=92, optimize=True)
    print(f"  -> Saved {OUT_REALM_BG} ({realm_900.size})")
    return home_900, realm_900


def draw_vertical_gradient_rect(size, top_rgba, bot_rgba, radius):
    w, h = size
    y = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None, None]
    t_col = np.array(top_rgba, dtype=np.float32)[None, None, :]
    b_col = np.array(bot_rgba, dtype=np.float32)[None, None, :]
    arr = np.broadcast_to(t_col * (1.0 - y) + b_col * y, (h, w, 4)).copy().astype(np.uint8)
    img = Image.fromarray(arr, "RGBA")
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, w - 1, h - 1], radius=radius, fill=255)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), mask))
    return img


def draw_diamond(draw, cx, cy, r, fill, outline=None, width=1):
    pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    draw.polygon(pts, fill=fill, outline=outline)


def make_nav_arrows():
    """Forge 2x supersampled Obsidian-Jade & Champagne-Gold circular directional medallions."""
    S = 256
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # Outer soft shadow
    shadow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).ellipse([20, 26, S - 20, S - 14], fill=(4, 12, 16, 110))
    shadow = shadow.filter(ImageFilter.GaussianBlur(radius=10))
    img = Image.alpha_composite(img, shadow)
    d = ImageDraw.Draw(img)

    # Outer champagne gold rim
    d.ellipse([20, 20, S - 20, S - 20], fill=(214, 178, 102, 255))
    # Deep obsidian-jade bevel fill
    grad = draw_vertical_gradient_rect((S, S), (28, 62, 72, 245), (12, 30, 38, 250), S // 2)
    cmask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(cmask).ellipse([28, 28, S - 28, S - 28], fill=255)
    grad.putalpha(ImageChops.multiply(grad.getchannel("A"), cmask))
    img = Image.alpha_composite(img, grad)
    d = ImageDraw.Draw(img)

    # Inner hairline celadon-gold ring
    d.ellipse([36, 36, S - 36, S - 36], outline=(240, 214, 146, 150), width=3)

    # Crisp sculpted left chevron
    pts = [(152, 76), (94, 128), (152, 180)]
    d.line(pts, fill=(10, 24, 30, 180), width=22, joint="curve")
    d.line([(p[0], p[1] - 2) for p in pts], fill=(252, 240, 202, 255), width=16, joint="curve")
    # Rounded tips
    for px, py in [(152, 74), (94, 126), (152, 178)]:
        d.ellipse([px - 8, py - 8, px + 8, py + 8], fill=(252, 240, 202, 255))

    left = img.resize((128, 128), Image.Resampling.LANCZOS)
    right = left.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
    left.save(OUT_ARROW_L, "PNG", optimize=True)
    right.save(OUT_ARROW_R, "PNG", optimize=True)
    print(f"  -> Saved {OUT_ARROW_L} & {OUT_ARROW_R}")
    return left, right


def upgrade_map_nodes_sheet():
    """
    Re-forge nodes_sheet.png (900x230, 3 horizontal cols) preserving the crisp 3D carved cloud-pedestal
    silhouette while converting materials to Style A:
      Col 0 (Cleared): Celadon-Jade Rim + Warm Porcelain-Jade Top + Emerald-Jade Cloud Base
      Col 1 (Active):  Radiant Champagne-Gold Rim + Luminous Ivory-Gold Top + Warm Jade-Gold Glow Base
      Col 2 (Locked):  Frosted Obsidian-Slate Rim + Cool Mist-Slate Stone
    """
    src = Image.open(OUT_MAP_NODES).convert("RGBA")
    w, h = src.size
    col_w = w // 3
    out = Image.new("RGBA", (w, h), (0, 0, 0, 0))

    for idx in range(3):
        tile = src.crop((idx * col_w, 0, (idx + 1) * col_w, h))
        arr = np.array(tile, dtype=np.float32)
        r, g, b, a = arr[:, :, 0], arr[:, :, 1], arr[:, :, 2], arr[:, :, 3]
        lum = (0.299 * r + 0.587 * g + 0.114 * b) / 255.0
        # Detect gold rim vs creamy top/body: gold rim has strong warm chroma (r - b > 35)
        chroma = (r - b) / 255.0

        if idx == 0:
            # Cleared: Refined Celadon-Jade pedestal!
            rim_mask = np.clip((chroma - 0.18) / 0.25, 0.0, 1.0)
            # Body/top -> soft porcelain-celadon; rim -> rich emerald-celadon jade
            body_r = np.clip(lum * 238, 0, 255)
            body_g = np.clip(lum * 250 + 6, 0, 255)
            body_b = np.clip(lum * 240 + 4, 0, 255)
            rim_r = np.clip(lum * 76 + 18, 0, 255)
            rim_g = np.clip(lum * 196 + 24, 0, 255)
            rim_b = np.clip(lum * 168 + 20, 0, 255)
            nr = body_r * (1.0 - rim_mask) + rim_r * rim_mask
            ng = body_g * (1.0 - rim_mask) + rim_g * rim_mask
            nb = body_b * (1.0 - rim_mask) + rim_b * rim_mask
        elif idx == 1:
            # Active: Radiant Antique Champagne-Gold + warm luminous ivory top
            rim_mask = np.clip((chroma - 0.18) / 0.24, 0.0, 1.0)
            body_r = np.clip(lum * 255 + 4, 0, 255)
            body_g = np.clip(lum * 248, 0, 255)
            body_b = np.clip(lum * 226, 0, 255)
            rim_r = np.clip(lum * 248 + 14, 0, 255)
            rim_g = np.clip(lum * 196 + 8, 0, 255)
            rim_b = np.clip(lum * 86, 0, 255)
            nr = body_r * (1.0 - rim_mask) + rim_r * rim_mask
            ng = body_g * (1.0 - rim_mask) + rim_g * rim_mask
            nb = body_b * (1.0 - rim_mask) + rim_b * rim_mask
        else:
            # Locked: Cool Obsidian-Slate Jade Stone
            nr = np.clip(lum * 168 + 10, 0, 255)
            ng = np.clip(lum * 184 + 14, 0, 255)
            nb = np.clip(lum * 192 + 18, 0, 255)

        res = np.zeros_like(arr, dtype=np.uint8)
        res[:, :, 0] = nr.astype(np.uint8)
        res[:, :, 1] = ng.astype(np.uint8)
        res[:, :, 2] = nb.astype(np.uint8)
        res[:, :, 3] = a.astype(np.uint8)
        out.paste(Image.fromarray(res, "RGBA"), (idx * col_w, 0))

    out.save(OUT_MAP_NODES, "PNG", optimize=True)
    print(f"  -> Saved {OUT_MAP_NODES} ({out.size})")
    return out


def make_realm_diff_tab(selected: bool) -> Image.Image:
    """Forge 2x supersampled Style A Difficulty Tab (selected = Satin Gold/Emerald; idle = Deep Obsidian-Jade)."""
    W, H = 604, 192  # 2x supersampled -> outputs 302x96 crisp RGBA
    pad = 12
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Subtle drop shadow
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 6, W - pad, H - pad + 4], radius=34, fill=(4, 12, 16, 115))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=8))
    img = Image.alpha_composite(img, sh)

    if selected:
        # Satin Antique Champagne-Gold with rich amber depth
        body = draw_vertical_gradient_rect((W - 2 * pad, H - 2 * pad), (242, 208, 124, 255), (186, 134, 52, 255), 32)
        outer_rim = (255, 240, 188, 255)
        inner_rim = (126, 78, 22, 150)
        dia_col = (255, 248, 222, 235)
    else:
        # Deep Obsidian-Jade translucent luxury stone
        body = draw_vertical_gradient_rect((W - 2 * pad, H - 2 * pad), (24, 56, 66, 238), (12, 30, 38, 245), 32)
        outer_rim = (198, 168, 106, 220)
        inner_rim = (86, 174, 156, 110)
        dia_col = (212, 184, 122, 185)

    img.paste(body, (pad, pad), body)
    d = ImageDraw.Draw(img)

    # Top specular sheen
    sheen = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sheen).rounded_rectangle(
        [pad + 10, pad + 6, W - pad - 10, pad + 42],
        radius=18,
        fill=(255, 255, 255, 58 if selected else 26),
    )
    img = Image.alpha_composite(img, sheen)
    d = ImageDraw.Draw(img)

    # Double filigree border
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=32, outline=outer_rim, width=5)
    d.rounded_rectangle([pad + 9, pad + 9, W - pad - 9, H - pad - 9], radius=24, outline=inner_rim, width=2)

    # Side miniature diamonds
    draw_diamond(d, pad + 26, H // 2, 7, fill=dia_col)
    draw_diamond(d, W - pad - 26, H // 2, 7, fill=dia_col)

    return img.resize((W // 2, H // 2), Image.Resampling.LANCZOS)


def make_tower_meta_strip() -> Image.Image:
    """Forge Deep Obsidian-Jade 4-column luxury metadata strip (1520x344) matching Style A."""
    W, H = 1520, 344
    pad = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Shadow
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 10, W - pad, H - pad + 8], radius=38, fill=(4, 12, 16, 120))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=12))
    img = Image.alpha_composite(img, sh)

    # Deep Obsidian-Jade gradient body
    body = draw_vertical_gradient_rect((W - 2 * pad, H - 2 * pad), (20, 48, 58, 240), (11, 27, 34, 246), 36)
    img.paste(body, (pad, pad), body)
    d = ImageDraw.Draw(img)

    # Top celadon-jade shimmer bar
    sheen = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sheen).rounded_rectangle([pad + 18, pad + 8, W - pad - 18, pad + 54], radius=20, fill=(176, 236, 224, 24))
    img = Image.alpha_composite(img, sheen)
    d = ImageDraw.Draw(img)

    # Outer antique champagne gold border & inner celadon hairline
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=36, outline=(216, 182, 108, 235), width=6)
    d.rounded_rectangle([pad + 14, pad + 14, W - pad - 14, H - pad - 14], radius=26, outline=(102, 186, 168, 105), width=2)

    # 3 subtle gold vertical dividers with tiny centered diamonds
    col_w = (W - 2 * pad) / 4.0
    for i in range(1, 4):
        x = int(round(pad + i * col_w))
        d.line([(x, pad + 44), (x, H - pad - 44)], fill=(214, 182, 110, 95), width=3)
        draw_diamond(d, x, H // 2, 7, fill=(224, 194, 122, 175))

    # Corner mini-diamonds
    for cx, cy in [(pad + 30, pad + 30), (W - pad - 30, pad + 30), (pad + 30, H - pad - 30), (W - pad - 30, H - pad - 30)]:
        draw_diamond(d, cx, cy, 6, fill=(228, 196, 126, 200))

    img.save(OUT_TOWER_META, "PNG", optimize=True)
    print(f"  -> Saved {OUT_TOWER_META} ({img.size})")
    return img


def build_ui_plates():
    print("[4/6] Forging Style A UI plates (arrows, map nodes, realm tabs/CTA, tower meta strip)...")
    arrow_l, _ = make_nav_arrows()
    nodes = upgrade_map_nodes_sheet()

    sel_tab = make_realm_diff_tab(True)
    idle_tab = make_realm_diff_tab(False)
    sel_tab.save(f"{OUT_REALM_DIR}/realm_diff_selected.png", "PNG", optimize=True)
    idle_tab.save(f"{OUT_REALM_DIR}/realm_diff_idle.png", "PNG", optimize=True)
    print(f"  -> Saved realm_diff_selected.png & realm_diff_idle.png")

    # Unify realm_btn_cta.png with the already-forged Satin Gold tower_btn_cta.png
    if os.path.exists(OUT_TOWER_CTA):
        shutil.copyfile(OUT_TOWER_CTA, f"{OUT_REALM_DIR}/realm_btn_cta.png")
        print(f"  -> Unified realm_btn_cta.png from Satin Gold tower_btn_cta.png")

    meta = make_tower_meta_strip()
    return arrow_l, nodes, sel_tab, idle_tab, meta


def make_checker(w, h, cell=24, c1=(24, 34, 42), c2=(36, 48, 58)):
    yy, xx = np.mgrid[0:h, 0:w]
    m = ((xx // cell) + (yy // cell)) % 2
    arr = np.where(m[:, :, None] == 0, c1, c2).astype(np.uint8)
    return Image.fromarray(arr, "RGB")


def build_qa_sheets(pagoda, gates, home_bg, arrow_l, nodes, sel_tab, idle_tab, meta):
    print("[5/6] Generating QA inspection contact sheet & Home path calibration sheet...")
    os.makedirs(QA_DIR, exist_ok=True)

    # Sheet 1: Cutouts + UI plates on dark slate checker
    W, H = 1600, 1220
    sheet = make_checker(W, H).convert("RGBA")
    d = ImageDraw.Draw(sheet)

    # Left: Pagoda cutout
    pg = pagoda.copy()
    pg.thumbnail((420, 620), Image.Resampling.LANCZOS)
    sheet.alpha_composite(pg, (30, 30))

    # Top right: 5 Elemental Realm Gates in a row
    for idx, el in enumerate(["metal", "wood", "water", "fire", "earth"]):
        g = gates[el].copy()
        g.thumbnail((210, 310), Image.Resampling.LANCZOS)
        sheet.alpha_composite(g, (480 + idx * 220, 36))

    # Middle right: UI plates
    sheet.alpha_composite(sel_tab, (480, 410))
    sheet.alpha_composite(idle_tab, (810, 410))
    sheet.alpha_composite(arrow_l, (1140, 394))

    # Nodes sheet
    nd = nodes.copy()
    nd.thumbnail((860, 220), Image.Resampling.LANCZOS)
    sheet.alpha_composite(nd, (480, 550))

    # Tower meta strip
    mt = meta.copy()
    mt.thumbnail((1100, 260), Image.Resampling.LANCZOS)
    sheet.alpha_composite(mt, (440, 820))

    qa1 = f"{QA_DIR}/v2_2_assets_qa_sheet.jpg"
    sheet.convert("RGB").save(qa1, "JPEG", quality=92)
    print(f"  -> Saved {qa1}")

    # Sheet 2: Home map path calibration overlay (1080x1920 design coordinates)
    cal = home_bg.resize((1080, 1920), Image.Resampling.LANCZOS).convert("RGBA")
    ov = Image.new("RGBA", (1080, 1920), (0, 0, 0, 0))
    od = ImageDraw.Draw(ov)
    # Draw HUD safe/occupied regions:
    # TopBar (20..104) + ChapterPlaque (112..208)
    od.rectangle([20, 20, 1060, 104], fill=(16, 40, 48, 120), outline=(224, 196, 120, 220), width=3)
    od.rectangle([270, 114, 810, 208], fill=(16, 40, 48, 150), outline=(224, 196, 120, 240), width=3)
    # Left Rail (x=14..104, y=224..790)
    od.rectangle([14, 224, 104, 790], fill=(16, 40, 48, 110), outline=(120, 224, 196, 200), width=2)
    # BottomNav (bottom 0..274 -> y=1646..1920)
    od.rectangle([0, 1646, 1080, 1920], fill=(10, 24, 30, 175), outline=(224, 196, 120, 200), width=3)
    # NEW Thumb-Zone Floating Chapter Milestone Dock (bottom 282..406 -> y=1514..1638)
    od.rounded_rectangle([38, 1514, 1042, 1638], radius=24, fill=(14, 36, 44, 200), outline=(232, 202, 126, 255), width=4)

    # Draw 8 calibrated nodes
    for idx, (nx, ny) in enumerate(HOME_PATH_POINTS):
        cx, cy = int(nx * 1080), int(ny * 1920)
        od.ellipse([cx - 42, cy - 34, cx + 42, cy + 34], fill=(238, 196, 98, 225), outline=(18, 44, 52, 255), width=4)
        od.text((cx - 8, cy - 10), str(idx + 1), fill=(18, 36, 44, 255))

    cal = Image.alpha_composite(cal, ov)
    qa2 = f"{QA_DIR}/v2_2_home_path_calibration.jpg"
    cal.convert("RGB").save(qa2, "JPEG", quality=92)
    print(f"  -> Saved {qa2}")


def main():
    print("Loading BiRefNet (birefnet-general on CPUExecutionProvider)...")
    session = new_session("birefnet-general", providers=["CPUExecutionProvider"])
    pagoda = build_pagoda(session)
    gates = build_realm_gates(session)
    home_bg, _ = build_backgrounds()
    arrow_l, nodes, sel_tab, idle_tab, meta = build_ui_plates()
    build_qa_sheets(pagoda, gates, home_bg, arrow_l, nodes, sel_tab, idle_tab, meta)
    print("[6/6] ALL v2.2.0 Style A assets baked successfully!")


if __name__ == "__main__":
    main()
