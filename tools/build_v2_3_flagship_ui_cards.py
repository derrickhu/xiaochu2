#!/usr/bin/env python3
"""
v2.3.0 Flagship UI Craft Alignment Asset Baker:
1. 4 Collector's Edition Style A Codex Portrait Cards (pet_portrait_{r,sr,ssr,ur}.png, 477x640, 2x supersampled)
2. Sculpted Warm Porcelain-Ivory & Antique-Gold Shop Card (shop_card_panel.png, 422x720)
3. Sculpted Satin Antique-Gold Shop Buy Pill (shop_buy_panel.png, 202x60, 2x supersampled)
4. Sculpted Gacha Compare Panel (gacha_result_compare_panel.png, 640x369)
5. True Satin Antique Champagne-Gold Action Plate (plate_gold.png, 640x200, 2x supersampled)
6. QA Contact Sheet -> docs/ui-redesign/v2_3_cards_qa_sheet.jpg
"""
import os
import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageChops

ROOT = "/Users/huyi/dk_proj/xiaochu2"
CARD_DIR = f"{ROOT}/unity/Assets/Resources/Art/subpackages/pkg-scene/images/ui/card"
SHOP_DIR = f"{ROOT}/unity/Assets/Resources/Art/subpackages/pkg-shop/images/ui/shop"
FRAME_DIR = f"{ROOT}/unity/Assets/Resources/Art/subpackages/pkg-scene/images/ui/frame"
BTN_DIR = f"{ROOT}/unity/Assets/Resources/Art/images/ui/button"
QA_PATH = f"{ROOT}/docs/ui-redesign/v2_3_cards_qa_sheet.jpg"


def vert_grad_rect(w, h, top_rgba, bot_rgba, radius):
    y = np.linspace(0.0, 1.0, h, dtype=np.float32)[:, None, None]
    t = np.array(top_rgba, dtype=np.float32)[None, None, :]
    b = np.array(bot_rgba, dtype=np.float32)[None, None, :]
    arr = np.broadcast_to(t * (1.0 - y) + b * y, (h, w, 4)).copy().astype(np.uint8)
    img = Image.fromarray(arr)
    mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, w - 1, h - 1], radius=radius, fill=255)
    img.putalpha(ImageChops.multiply(img.getchannel("A"), mask))
    return img


def radial_glow(w, h, cx, cy, rx, ry, rgba):
    yy, xx = np.mgrid[0:h, 0:w]
    d2 = ((xx - cx) / float(rx)) ** 2 + ((yy - cy) / float(ry)) ** 2
    a = np.exp(-d2 * 2.4) * np.clip(1.0 - np.sqrt(d2), 0.0, 1.0)
    arr = np.zeros((h, w, 4), dtype=np.uint8)
    arr[:, :, 0] = rgba[0]
    arr[:, :, 1] = rgba[1]
    arr[:, :, 2] = rgba[2]
    arr[:, :, 3] = np.clip(a * rgba[3], 0, 255).astype(np.uint8)
    return Image.fromarray(arr)


def draw_diamond(d, cx, cy, r, fill, outline=None):
    pts = [(cx, cy - r), (cx + r, cy), (cx, cy + r), (cx - r, cy)]
    d.polygon(pts, fill=fill, outline=outline)


def draw_corner_filigree(d, x0, y0, x1, y1, col, arm=28, w=3):
    # Subtle L-bracket corner flourishes + tiny corner diamonds
    for (cx, cy, sx, sy) in [(x0, y0, 1, 1), (x1, y0, -1, 1), (x0, y1, 1, -1), (x1, y1, -1, -1)]:
        d.line([(cx, cy + sy * arm), (cx, cy), (cx + sx * arm, cy)], fill=col, width=w)
        draw_diamond(d, cx + sx * 10, cy + sy * 10, 5, fill=col)


def build_codex_card(rarity: str) -> Image.Image:
    # 2x supersampled -> 954 x 1280 -> resize to 477 x 640
    W, H = 954, 1280
    pad = 18
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    # Palette per rarity: (outer_rim, accent_rim, alcove_top, alcove_bot, center_mist_rgba, jewel_rgba)
    # Rich jewel-velvet corners + luminous mist center -> BOTH glowing white pets AND dark locked silhouettes pop with dramatic 3D depth!
    specs = {
        "r": (
            (116, 190, 166, 255),
            (54, 128, 108, 255),
            (32, 74, 72, 255),
            (22, 52, 56, 255),
            (176, 238, 220, 210),
            (84, 212, 174, 255),
        ),
        "sr": (
            (120, 180, 236, 255),
            (54, 108, 168, 255),
            (26, 58, 92, 255),
            (18, 40, 68, 255),
            (178, 224, 255, 215),
            (108, 194, 255, 255),
        ),
        "ssr": (
            (214, 164, 240, 255),
            (142, 86, 182, 255),
            (58, 34, 86, 255),
            (38, 22, 62, 255),
            (236, 206, 255, 220),
            (224, 164, 255, 255),
        ),
        "ur": (
            (244, 204, 106, 255),
            (172, 118, 34, 255),
            (78, 52, 20, 255),
            (46, 30, 14, 255),
            (255, 236, 174, 235),
            (255, 218, 112, 255),
        ),
    }
    outer_rim, accent_rim, alc_top, alc_bot, glow_c, jewel_c = specs[rarity]

    # Soft shadow
    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 10, W - pad, H - pad + 8], radius=44, fill=(6, 16, 22, 120))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=14))
    img = Image.alpha_composite(img, sh)

    # Main Warm Silk Porcelain-Ivory card body
    body = vert_grad_rect(W - 2 * pad, H - 2 * pad, (242, 238, 227, 255), (229, 222, 206, 255), 42)
    img.paste(body, (pad, pad), body)

    # Upper portrait showcase alcove: jewel-velvet border vignette + luminous mist core
    alc_x0, alc_y0, alc_x1, alc_y1 = pad + 26, pad + 26, W - pad - 26, int(H * 0.615)
    alc_w, alc_h = alc_x1 - alc_x0, alc_y1 - alc_y0
    alc = vert_grad_rect(alc_w, alc_h, alc_top, alc_bot, 30)
    glow = radial_glow(alc_w, alc_h, alc_w * 0.5, alc_h * 0.48, alc_w * 0.62, alc_h * 0.62, glow_c)
    alc = Image.alpha_composite(alc, glow)
    # Subtle inner concentric medallion ring + filigree frame inside portrait alcove
    ad = ImageDraw.Draw(alc)
    r_c = int(min(alc_w, alc_h) * 0.42)
    cx_a, cy_a = alc_w // 2, int(alc_h * 0.48)
    ad.ellipse([cx_a - r_c, cy_a - r_c, cx_a + r_c, cy_a + r_c], outline=(outer_rim[0], outer_rim[1], outer_rim[2], 140), width=4)
    ad.ellipse([cx_a - r_c + 12, cy_a - r_c + 12, cx_a + r_c - 12, cy_a + r_c - 12], outline=(255, 250, 234, 80), width=2)
    ad.rounded_rectangle([0, 0, alc_w - 1, alc_h - 1], radius=30, outline=(outer_rim[0], outer_rim[1], outer_rim[2], 210), width=4)
    img.paste(alc, (alc_x0, alc_y0), alc)

    d = ImageDraw.Draw(img)
    # Decorative divider hairline + centered diamond between portrait alcove & lower nameplate chamber
    div_y = alc_y1 + 18
    d.line([(pad + 60, div_y), (W - pad - 60, div_y)], fill=(accent_rim[0], accent_rim[1], accent_rim[2], 140), width=3)
    draw_diamond(d, W // 2, div_y, 10, fill=jewel_c, outline=accent_rim)
    draw_diamond(d, W // 2 - 28, div_y, 5, fill=outer_rim)
    draw_diamond(d, W // 2 + 28, div_y, 5, fill=outer_rim)

    # Outer double sculpted border
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=42, outline=outer_rim, width=10)
    d.rounded_rectangle([pad + 12, pad + 12, W - pad - 12, H - pad - 12], radius=34, outline=accent_rim, width=3)

    # Corner gold/rarity filigree flourishes on lower card corners
    draw_corner_filigree(d, pad + 26, pad + 26, W - pad - 26, H - pad - 26, (outer_rim[0], outer_rim[1], outer_rim[2], 210), arm=34, w=4)

    # Top & bottom center crest diamond
    draw_diamond(d, W // 2, pad + 6, 12, fill=jewel_c, outline=accent_rim)
    draw_diamond(d, W // 2, H - pad - 6, 10, fill=jewel_c, outline=accent_rim)

    return img.resize((477, 640), Image.Resampling.LANCZOS)


def build_shop_card() -> Image.Image:
    # Exact 422x720 (built 2x -> 844x1440 then downsampled cleanly; 9-slice safe edges!)
    W, H = 844, 1440
    pad = 16
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 10, W - pad, H - pad + 8], radius=40, fill=(4, 14, 18, 100))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=12))
    img = Image.alpha_composite(img, sh)

    body = vert_grad_rect(W - 2 * pad, H - 2 * pad, (240, 236, 224, 248), (228, 222, 206, 250), 38)
    img.paste(body, (pad, pad), body)

    # Subtle top jade-celadon glow sheen
    sheen = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sheen).rounded_rectangle([pad + 18, pad + 14, W - pad - 18, pad + 116], radius=24, fill=(182, 228, 216, 48))
    img = Image.alpha_composite(img, sheen)

    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=38, outline=(206, 174, 108, 255), width=8)
    d.rounded_rectangle([pad + 14, pad + 14, W - pad - 14, H - pad - 14], radius=28, outline=(42, 104, 96, 130), width=3)
    draw_corner_filigree(d, pad + 26, pad + 26, W - pad - 26, H - pad - 26, (198, 166, 98, 195), arm=32, w=3)
    draw_diamond(d, W // 2, pad + 4, 11, fill=(78, 196, 168, 255), outline=(188, 154, 86, 255))
    draw_diamond(d, W // 2, H - pad - 4, 11, fill=(224, 192, 118, 255), outline=(146, 112, 48, 255))

    return img.resize((422, 720), Image.Resampling.LANCZOS)


def build_shop_buy_pill() -> Image.Image:
    # 2x supersampled -> 404x120 -> 202x60 Satin Antique-Gold luxury pill
    W, H = 404, 120
    pad = 8
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 5, W - pad, H - pad + 4], radius=50, fill=(12, 20, 18, 95))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=6))
    img = Image.alpha_composite(img, sh)

    body = vert_grad_rect(W - 2 * pad, H - 2 * pad, (226, 180, 78, 255), (168, 110, 32, 255), 50)
    img.paste(body, (pad, pad), body)

    sheen = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sheen).rounded_rectangle([pad + 18, pad + 6, W - pad - 18, pad + 34], radius=16, fill=(255, 248, 224, 72))
    img = Image.alpha_composite(img, sheen)

    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=50, outline=(252, 232, 168, 255), width=4)
    d.rounded_rectangle([pad + 7, pad + 7, W - pad - 7, H - pad - 7], radius=44, outline=(112, 68, 16, 150), width=2)
    draw_diamond(d, pad + 22, H // 2, 6, fill=(255, 246, 214, 235))
    draw_diamond(d, W - pad - 22, H // 2, 6, fill=(255, 246, 214, 235))

    return img.resize((202, 60), Image.Resampling.LANCZOS)


def build_gacha_compare_panel() -> Image.Image:
    # 640x369 built 2x -> 1280x738
    W, H = 1280, 738
    pad = 20
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 12, W - pad, H - pad + 10], radius=44, fill=(4, 14, 18, 120))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=14))
    img = Image.alpha_composite(img, sh)

    body = vert_grad_rect(W - 2 * pad, H - 2 * pad, (238, 234, 222, 248), (226, 220, 204, 250), 40)
    img.paste(body, (pad, pad), body)

    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=40, outline=(214, 180, 108, 255), width=8)
    d.rounded_rectangle([pad + 14, pad + 14, W - pad - 14, H - pad - 14], radius=30, outline=(42, 112, 102, 130), width=3)
    draw_corner_filigree(d, pad + 28, pad + 28, W - pad - 28, H - pad - 28, (198, 166, 98, 205), arm=38, w=4)
    draw_diamond(d, W // 2, pad + 4, 13, fill=(76, 198, 170, 255), outline=(176, 142, 74, 255))
    draw_diamond(d, W // 2, H - pad - 4, 13, fill=(228, 194, 118, 255), outline=(144, 110, 46, 255))

    return img.resize((640, 369), Image.Resampling.LANCZOS)


def build_plate_gold() -> Image.Image:
    # 640x200 built 2x -> 1280x400: Authentic Satin Antique Champagne-Gold (replacing rust orange!)
    W, H = 1280, 400
    pad = 22
    img = Image.new("RGBA", (W, H), (0, 0, 0, 0))

    sh = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sh).rounded_rectangle([pad, pad + 12, W - pad, H - pad + 10], radius=56, fill=(10, 18, 16, 125))
    sh = sh.filter(ImageFilter.GaussianBlur(radius=14))
    img = Image.alpha_composite(img, sh)

    body = vert_grad_rect(W - 2 * pad, H - 2 * pad, (226, 178, 72, 255), (164, 108, 28, 255), 54)
    img.paste(body, (pad, pad), body)

    sheen = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(sheen).rounded_rectangle([pad + 26, pad + 12, W - pad - 26, pad + 92], radius=34, fill=(255, 248, 224, 68))
    img = Image.alpha_composite(img, sheen)

    d = ImageDraw.Draw(img)
    d.rounded_rectangle([pad, pad, W - pad, H - pad], radius=54, outline=(252, 232, 166, 255), width=8)
    d.rounded_rectangle([pad + 14, pad + 14, W - pad - 14, H - pad - 14], radius=44, outline=(112, 66, 16, 150), width=3)

    # Left/right diamond finials matching plate_success & tower_btn_cta
    draw_diamond(d, pad + 4, H // 2, 22, fill=(255, 240, 184, 255), outline=(146, 94, 22, 255))
    draw_diamond(d, W - pad - 4, H // 2, 22, fill=(255, 240, 184, 255), outline=(146, 94, 22, 255))

    return img.resize((640, 200), Image.Resampling.LANCZOS)


def main():
    os.makedirs(CARD_DIR, exist_ok=True)
    os.makedirs(SHOP_DIR, exist_ok=True)
    os.makedirs(FRAME_DIR, exist_ok=True)
    os.makedirs(BTN_DIR, exist_ok=True)

    cards = {}
    for r in ["r", "sr", "ssr", "ur"]:
        c = build_codex_card(r)
        p = f"{CARD_DIR}/pet_portrait_{r}.png"
        c.save(p, "PNG", optimize=True)
        cards[r] = c
        print(f"[OK] {p} {c.size}")

    sc = build_shop_card()
    sc.save(f"{SHOP_DIR}/shop_card_panel.png", "PNG", optimize=True)
    print(f"[OK] shop_card_panel.png {sc.size}")

    sb = build_shop_buy_pill()
    sb.save(f"{SHOP_DIR}/shop_buy_panel.png", "PNG", optimize=True)
    print(f"[OK] shop_buy_panel.png {sb.size}")

    gc = build_gacha_compare_panel()
    gc.save(f"{FRAME_DIR}/gacha_result_compare_panel.png", "PNG", optimize=True)
    print(f"[OK] gacha_result_compare_panel.png {gc.size}")

    pg = build_plate_gold()
    pg.save(f"{BTN_DIR}/plate_gold.png", "PNG", optimize=True)
    print(f"[OK] plate_gold.png {pg.size}")

    # QA Contact Sheet on dark obsidian checkboard
    W, H = 1600, 980
    yy, xx = np.mgrid[0:H, 0:W]
    m = ((xx // 24) + (yy // 24)) % 2
    bg = np.where(m[:, :, None] == 0, (18, 28, 36), (28, 40, 48)).astype(np.uint8)
    sheet = Image.fromarray(bg).convert("RGBA")

    for i, r in enumerate(["r", "sr", "ssr", "ur"]):
        im = cards[r].copy()
        im.thumbnail((340, 460), Image.Resampling.LANCZOS)
        sheet.alpha_composite(im, (36 + i * 380, 30))

    sc_t = sc.copy()
    sc_t.thumbnail((260, 420), Image.Resampling.LANCZOS)
    sheet.alpha_composite(sc_t, (36, 520))

    gc_t = gc.copy()
    gc_t.thumbnail((540, 340), Image.Resampling.LANCZOS)
    sheet.alpha_composite(gc_t, (330, 520))

    pg_t = pg.copy()
    pg_t.thumbnail((520, 170), Image.Resampling.LANCZOS)
    sheet.alpha_composite(pg_t, (920, 540))

    sb_t = sb.resize((303, 90), Image.Resampling.LANCZOS)
    sheet.alpha_composite(sb_t, (920, 740))

    os.makedirs(os.path.dirname(QA_PATH), exist_ok=True)
    sheet.convert("RGB").save(QA_PATH, "JPEG", quality=92)
    print(f"[OK] QA sheet -> {QA_PATH}")


if __name__ == "__main__":
    main()
