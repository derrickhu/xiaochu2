#!/usr/bin/env python3
"""
Render 4x-quality bespoke rarity collector card backdrops & sculpted ornate frames
for Xiaochu2 Gacha (100% color-matched to canonical rarity_r/sr/ssr/ur badges & CodexView):
  - R   (1): Emerald Jade Green    (#48CA7E / #8EF5B8)
  - SR  (2): Sapphire Azure Blue   (#44A4FF / #9AD6FF)
  - SSR (3): Imperial Amethyst     (#BA6CFF / #ECA8FF)
  - UR  (4): Legendary Orange-Gold (#FF941A / #FFE05C)
Outputs 420x680 PNGs into unity/Assets/Resources/Art/images/fx/gacha/ plus QA sheet.
"""
import math
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

OUT_DIR = "/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/images/fx/gacha"
W, H = 420, 680  # matches 196x326 card ratio (0.618) at crisp >2x resolution

TIERS = {
    "r": {
        "level": 1,
        "bg_edge": (11, 34, 24),
        "bg_mid": (24, 82, 56),
        "bg_glow": (86, 224, 146),
        "rim_dark": (24, 92, 56),
        "rim_mid": (72, 202, 126),
        "rim_hi": (176, 252, 206),
        "gem": (122, 248, 174),
        "rays": 0,
        "sparkles": 6,
    },
    "sr": {
        "level": 2,
        "bg_edge": (9, 27, 56),
        "bg_mid": (26, 86, 158),
        "bg_glow": (96, 188, 255),
        "rim_dark": (24, 72, 142),
        "rim_mid": (68, 164, 255),
        "rim_hi": (196, 234, 255),
        "gem": (132, 214, 255),
        "rays": 12,
        "sparkles": 12,
    },
    "ssr": {
        "level": 3,
        "bg_edge": (28, 10, 56),
        "bg_mid": (96, 36, 168),
        "bg_glow": (212, 132, 255),
        "rim_dark": (78, 26, 136),
        "rim_mid": (186, 108, 255),
        "rim_hi": (244, 204, 255),
        "gem": (236, 152, 255),
        "rays": 18,
        "sparkles": 20,
    },
    "ur": {
        "level": 4,
        "bg_edge": (44, 16, 4),
        "bg_mid": (166, 76, 12),
        "bg_glow": (255, 204, 72),
        "rim_dark": (148, 56, 6),
        "rim_mid": (255, 148, 26),
        "rim_hi": (255, 244, 174),
        "gem": (255, 214, 78),
        "rays": 24,
        "sparkles": 28,
    },
}


def make_rounded_mask(w, h, r, inset=0):
    m = Image.new("L", (w, h), 0)
    ImageDraw.Draw(m).rounded_rectangle([inset, inset, w - 1 - inset, h - 1 - inset], radius=r, fill=255)
    return m


def draw_star4(draw, cx, cy, r_out, r_in, color):
    pts = []
    for i in range(8):
        ang = i * math.pi / 4.0
        r = r_out if i % 2 == 0 else r_in
        pts.append((cx + math.cos(ang) * r, cy + math.sin(ang) * r))
    draw.polygon(pts, fill=color)


def render_backdrop(key, cfg):
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    cx, cy = W * 0.5, H * 0.37  # focus spotlight right behind pet upper body!
    nx = (xx - cx) / (W * 0.52)
    ny = (yy - cy) / (H * 0.44)
    rad = np.sqrt(nx * nx + ny * ny)

    # Rich studio vertical + radial gradient
    v_grad = np.clip(1.0 - np.abs(yy / H - 0.38) * 1.45, 0.0, 1.0)
    rad_glow = np.exp(-rad * rad * (1.75 if cfg["level"] >= 3 else 2.2))

    edge = np.array(cfg["bg_edge"], dtype=np.float32)
    mid = np.array(cfg["bg_mid"], dtype=np.float32)
    glow = np.array(cfg["bg_glow"], dtype=np.float32)

    rgb = edge[None, None, :] * (1.0 - v_grad[..., None]) + mid[None, None, :] * v_grad[..., None]
    glow_strength = 0.32 + cfg["level"] * 0.14
    rgb += (glow[None, None, :] - rgb) * np.clip(rad_glow[..., None] * glow_strength, 0.0, 0.92)

    # Sunburst / celestial aura rays behind pet (stronger on SR / SSR / UR!)
    if cfg["rays"] > 0:
        ang = np.arctan2(yy - cy, xx - cx)
        ray_wave = 0.5 + 0.5 * np.cos(ang * cfg["rays"])
        ray_sharp = np.power(ray_wave, 3.0 if cfg["level"] >= 3 else 4.0)
        ray_env = np.exp(-rad * 0.95) * np.clip(rad * 2.2, 0.0, 1.0)
        ray_amt = (0.14 if cfg["level"] == 2 else (0.28 if cfg["level"] == 3 else 0.44)) * ray_sharp * ray_env
        rgb += glow[None, None, :] * ray_amt[..., None]

    # Bottom nameplate dark velvet vignette for ultra-crisp text legibility (CR > 10!)
    bot_t = np.clip((yy - H * 0.68) / (H * 0.24), 0.0, 1.0)
    bot_dark = bot_t * bot_t * 0.72
    rgb *= (1.0 - bot_dark[..., None])

    rgb = np.clip(rgb, 0, 255).astype(np.uint8)
    alpha = np.full((H, W), 255, dtype=np.uint8)
    img = Image.fromarray(np.dstack([rgb, alpha]))

    # Floating stardust & 4-point sparkles
    ov = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    od = ImageDraw.Draw(ov)
    rng = np.random.default_rng(100 + cfg["level"] * 37)
    for i in range(cfg["sparkles"]):
        sx = float(rng.uniform(34, W - 34))
        sy = float(rng.uniform(36, H * 0.72))
        if i % 3 == 0 and cfg["level"] >= 2:
            r_out = float(rng.uniform(5.0, 11.0 if cfg["level"] >= 3 else 8.0))
            draw_star4(od, sx, sy, r_out, r_out * 0.28, (*cfg["rim_hi"], 205 if cfg["level"] >= 3 else 150))
        else:
            r_dot = float(rng.uniform(1.8, 4.2))
            od.ellipse([sx - r_dot, sy - r_dot, sx + r_dot, sy + r_dot], fill=(*cfg["rim_hi"], 165))
    ov = ov.filter(ImageFilter.GaussianBlur(0.4))
    img.alpha_composite(ov)

    # Mask smoothly to card interior
    mask = make_rounded_mask(W, H, r=28, inset=6)
    final = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    final.paste(img, (0, 0), mask)
    out = os.path.join(OUT_DIR, f"gacha_card_bg_{key}.png")
    final.save(out)
    return final


def render_frame(key, cfg):
    """Render hollow sculpted ornate collector frame with tier-escalating metalwork & jewels."""
    lvl = cfg["level"]
    S = 2  # 2x supersampling for razor-smooth anti-aliased bevels
    sw, sh = W * S, H * S
    im = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    dark = (*cfg["rim_dark"], 255)
    mid = (*cfg["rim_mid"], 255)
    hi = (*cfg["rim_hi"], 255)
    gem = (*cfg["gem"], 255)
    glow_c = (*cfg["bg_glow"], 140 if lvl >= 3 else 80)

    # 1. Outer soft rarity halo glow along rim (SSR/UR glow vividly!)
    if lvl >= 2:
        glow_layer = Image.new("RGBA", (sw, sh), (0, 0, 0, 0))
        gd = ImageDraw.Draw(glow_layer)
        gd.rounded_rectangle([8, 8, sw - 9, sh - 9], radius=60, outline=glow_c, width=22 if lvl >= 3 else 14)
        glow_layer = glow_layer.filter(ImageFilter.GaussianBlur(10 if lvl >= 3 else 6))
        im.alpha_composite(glow_layer)

    # 2. Multi-bevel sculpted metallic border (thicker & more ornate as rarity climbs!)
    outer_w = 14 + lvl * 2
    d.rounded_rectangle([8, 8, sw - 9, sh - 9], radius=58, outline=dark, width=outer_w + 8)
    d.rounded_rectangle([12, 12, sw - 13, sh - 13], radius=54, outline=mid, width=outer_w)
    d.rounded_rectangle([18, 18, sw - 19, sh - 19], radius=48, outline=hi, width=6 if lvl >= 3 else 4)
    # Crisp inner fine double pinstripe
    inner_off = 32 if lvl >= 3 else 28
    d.rounded_rectangle([inner_off, inner_off, sw - 1 - inner_off, sh - 1 - inner_off], radius=38, outline=(*cfg["rim_mid"], 210), width=4)

    # 3. Bottom dark-velvet nameplate separator bar (clean filigree divider above name!)
    sep_y = int(sh * 0.72)
    d.line([(inner_off + 14, sep_y), (sw - inner_off - 14, sep_y)], fill=(*cfg["rim_hi"], 190), width=4)
    # Center tiny diamond on separator
    cx = sw // 2
    d.polygon([(cx, sep_y - 10), (cx + 16, sep_y), (cx, sep_y + 10), (cx - 16, sep_y)], fill=gem, outline=hi)

    # 4. Tier-escalating corner filigree & crests
    for sx in (-1, 1):
        for sy in (-1, 1):
            bx = 34 if sx < 0 else sw - 34
            by = 34 if sy < 0 else sh - 34
            arm = 48 + lvl * 14
            # Corner L-filigree
            d.line([(bx, by), (bx - sx * arm, by)], fill=hi, width=6 if lvl >= 3 else 4)
            d.line([(bx, by), (bx, by - sy * arm)], fill=hi, width=6 if lvl >= 3 else 4)
            if lvl >= 2:
                # Corner diamond jewel
                jx, jy = bx - sx * 16, by - sy * 16
                jr = 12 + lvl * 2
                d.polygon([(jx, jy - jr), (jx + jr, jy), (jx, jy + jr), (jx - jr, jy)], fill=gem, outline=hi)
            if lvl >= 3:
                # Secondary ornate flourish curl line
                d.line([(bx - sx * 14, by - sy * 14), (bx - sx * (arm + 16), by - sy * 14)], fill=mid, width=4)
                d.line([(bx - sx * 14, by - sy * 14), (bx - sx * 14, by - sy * (arm + 16))], fill=mid, width=4)

    # 5. Top sovereign medallion crest for SSR (Purple Lotus Crest) & UR (Blazing Orange-Gold Crown Crest!)
    if lvl >= 3:
        ty = 26
        wing = 88 if lvl == 3 else 128
        # Sculpted crown wings
        wing_pts = [
            (cx - wing, ty),
            (cx - wing * 0.55, ty - 14),
            (cx, ty - (20 if lvl == 3 else 24)),
            (cx + wing * 0.55, ty - 14),
            (cx + wing, ty),
            (cx + wing * 0.45, ty + 16),
            (cx, ty + (22 if lvl == 3 else 28)),
            (cx - wing * 0.45, ty + 16),
        ]
        d.polygon(wing_pts, fill=dark, outline=hi)
        # Inner blazing diamond gem
        gr = 16 if lvl == 3 else 22
        d.polygon([(cx, ty - gr), (cx + gr * 1.25, ty), (cx, ty + gr), (cx - gr * 1.25, ty)], fill=gem, outline=hi)
        if lvl == 4:
            # Blazing starburst flare on UR crown + bottom royal crest!
            draw_star4(d, cx, ty, 36, 9, (255, 252, 224, 245))
            # Side mid-frame golden diamond clasps on UR
            for sx_pos in (16, sw - 16):
                my = int(sh * 0.42)
                d.polygon([(sx_pos, my - 24), (sx_pos + 14, my), (sx_pos, my + 24), (sx_pos - 14, my)], fill=gem, outline=hi)

    # Downsample 2x -> 1x with Lanczos for razor-sharp anti-aliasing
    final = im.resize((W, H), Image.LANCZOS)
    out = os.path.join(OUT_DIR, f"gacha_card_frame_{key}.png")
    final.save(out)
    return final


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    bgs, frames = {}, {}
    for k, cfg in TIERS.items():
        bgs[k] = render_backdrop(k, cfg)
        frames[k] = render_frame(k, cfg)
        print(f"[OK] Rendered tier={k.upper()} bg + frame ({W}x{H})")

    # Build QA preview contact sheet compositing 4 real 512x640 showcase pets + real rarity badges!
    samples = [
        ("r", "/Users/huyi/dk_proj/xiaochu2/unity/Assets/ArtCdn/subpackages/pkg-enemy-cr/images/enemy/pet_011.png", "rarity_r.png"),
        ("sr", "/Users/huyi/dk_proj/xiaochu2/unity/Assets/ArtCdn/subpackages/pkg-enemy-cr/images/enemy/pet_025.png", "rarity_sr.png"),
        ("ssr", "/Users/huyi/dk_proj/xiaochu2/unity/Assets/ArtCdn/subpackages/pkg-enemy-cr/images/enemy/pet_060.png", "rarity_ssr.png"),
        ("ur", "/Users/huyi/dk_proj/xiaochu2/unity/Assets/ArtCdn/subpackages/pkg-enemy-cr/images/enemy/pet_090.png", "rarity_ur.png"),
    ]
    badge_dir = "/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Art/subpackages/pkg-scene/images/ui/badge"
    sheet = Image.new("RGBA", (W * 4 + 100, H + 80), (10, 24, 32, 255))
    for i, (k, pet_p, badge_f) in enumerate(samples):
        card = bgs[k].copy()
        if os.path.exists(pet_p):
            pet = Image.open(pet_p).convert("RGBA")
            # Scale pet HUGE to fill upper 72% of card!
            pw, ph = 396, 488
            pet.thumbnail((pw, ph), Image.LANCZOS)
            px = (W - pet.width) // 2
            py = 24 + (464 - pet.height) // 2
            card.alpha_composite(pet, (px, py))
        card.alpha_composite(frames[k])
        bp = os.path.join(badge_dir, badge_f)
        if os.path.exists(bp):
            bd = Image.open(bp).convert("RGBA")
            bd.thumbnail((94, 94), Image.LANCZOS)
            card.alpha_composite(bd, (18, 18))
        sheet.alpha_composite(card, (20 + i * (W + 20), 40))
    qa_path = "/tmp/gacha_rarity_cards_qa.png"
    sheet.save(qa_path)
    print("Saved QA sheet:", qa_path)


if __name__ == "__main__":
    main()
