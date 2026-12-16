#!/usr/bin/env python3
"""
Generate 5 seamless full-portrait (900x1950, exact 9:19.5 tall-phone ratio) Home Courtyard backgrounds
from verified studio Style A real art assets:
- home_courtyard_wood.jpg  -> Resources/Art/images/bg/ (0ms Frame-0 load!) AND ArtCdn mirror
- home_courtyard_{water,fire,metal,earth}.jpg -> ArtCdn/subpackages/pkg-scene/images/bg/

Composition invariants (calibrated to CoverAspectFitter on both std_9x16 1080x1920 and tall_195_wx 1080x2340):
- Canvas size: 900 x 1950 (scales 1.2x -> 1080 x 2340 on tall_195_wx, crops +/-210px top/bottom on std_9x16)
- Upper misty sky dome: y = 0..560 smoothly feathered into the upper sky of the courtyard
- Carved stone balustrade rail / terrace perch: y ~ 822 (42.15% from top -> y_from_center = +183px on BOTH 9:16 and 19.5:9!)
- Spacious sunlit foreground courtyard floor: y = 822..1660
- Smooth deep-jade/ink bottom atmospheric vignette: y = 1280..1950 (ensures crisp >10:1 contrast behind borderless Stage Title & Dual CTA)
"""
import os
from PIL import Image, ImageEnhance, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
RES_BG = os.path.join(ROOT, "unity", "Assets", "Resources", "Art", "images", "bg")
CDN_BG = os.path.join(ROOT, "unity", "Assets", "ArtCdn", "subpackages", "pkg-scene", "images", "bg")

W, H = 900, 1950

SKY_JADE = os.path.join(CDN_BG, "scene_pet_detail.jpg")
SKY_WARM = os.path.join(RES_BG, "scene_home.jpg")

# Each courtyard's natural balustrade y-fraction in its 1200x900 source image, so EVERY courtyard aligns
# its terrace rail cleanly at y_rail_target ~ 820 in the 900x1950 portrait canvas!
SPECS = [
    # (element, sky_path, sky_crop_frac, sky_tint_rgb, sky_tint_alpha, yard_top_y, yard_h, feather_h, top_vig_rgb, bot_vig_rgb, also_res)
    ("wood",  SKY_JADE, 0.37, None,            0.00, 495, 1185, 220, (14, 42, 42), (8, 24, 28),  True),
    ("water", SKY_JADE, 0.37, (182, 238, 246), 0.22, 475, 1205, 225, (10, 36, 48), (6, 22, 32),  False),
    ("fire",  SKY_WARM, 0.62, (255, 206, 152), 0.18, 535, 1165, 225, (46, 22, 16), (22, 10, 14), False),
    ("metal", SKY_WARM, 0.62, (238, 232, 206), 0.14, 520, 1180, 225, (24, 30, 38), (12, 18, 24), False),
    ("earth", SKY_WARM, 0.62, (242, 214, 156), 0.16, 510, 1190, 225, (36, 26, 16), (18, 14, 12), False),
]


def make_vertical_band(w, h, rgba_top, rgba_bot, power=1.0):
    band = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    px = band.load()
    for y in range(h):
        t = (y / max(1, h - 1)) ** power
        c = tuple(int(round(rgba_top[i] + (rgba_bot[i] - rgba_top[i]) * t)) for i in range(4))
        for x in range(w):
            px[x, y] = c
    return band


def build_one(el, sky_path, sky_crop_frac, sky_tint, sky_tint_alpha, yard_top_y, yard_h, feather_h, top_vig_rgb, bot_vig_rgb, also_res):
    yard_path = os.path.join(CDN_BG, f"battle_{el}.jpg")
    sky_src_full = Image.open(sky_path).convert("RGBA")
    # Crop strictly to pure mountain-mist sky (excluding any lower lotus/water foreground rim!)
    sky_src = sky_src_full.crop((0, 0, sky_src_full.width, int(round(sky_src_full.height * sky_crop_frac))))
    yard_src = Image.open(yard_path).convert("RGBA")

    # 1. Sky dome filling upper portion with crisp Lanczos upscale
    sky_target_h = 840
    sky_scale = max(W / sky_src.width, sky_target_h / float(sky_src.height))
    sky_r = sky_src.resize((int(round(sky_src.width * sky_scale)), int(round(sky_src.height * sky_scale))), Image.LANCZOS)
    sx0 = (sky_r.width - W) // 2
    sky_crop = sky_r.crop((sx0, 0, sx0 + W, min(sky_r.height, sky_target_h)))
    if sky_tint and sky_tint_alpha > 0.0:
        overlay = Image.new("RGBA", sky_crop.size, sky_tint + (int(round(255 * sky_tint_alpha)),))
        sky_crop = Image.alpha_composite(sky_crop, overlay)

    canvas = Image.new("RGBA", (W, H), bot_vig_rgb + (255,))
    canvas.paste(sky_crop, (0, 0))

    # 2. Sunlit courtyard scaled to fill full width with balanced horizon & open center floor
    yard_w = int(round(yard_src.width * (yard_h / float(yard_src.height))))
    if yard_w < W:
        yard_w = W
        yard_h = int(round(yard_src.height * (yard_w / float(yard_src.width))))
    yard_r = yard_src.resize((yard_w, yard_h), Image.LANCZOS)
    yx0 = (yard_w - W) // 2
    yard_crop = yard_r.crop((yx0, 0, yx0 + W, yard_h)).convert("RGBA")

    # Extend bottom cleanly with vertical reflection + blur so there is NEVER a horizontal floor cut
    if yard_top_y + yard_h < H:
        ext_h = H - (yard_top_y + yard_h)
        bot_strip = yard_crop.crop((0, yard_h - min(180, yard_h), W, yard_h)).transpose(Image.FLIP_TOP_BOTTOM)
        bot_strip = bot_strip.resize((W, ext_h + 24), Image.LANCZOS).filter(ImageFilter.GaussianBlur(10))
        canvas.paste(bot_strip, (0, yard_top_y + yard_h - 12))

    # Feather courtyard top edge smoothly into sky dome (ZERO hard seam!)
    ymask = Image.new("L", (W, yard_h), 255)
    ympx = ymask.load()
    for y in range(feather_h):
        t = y / float(feather_h)
        s = t * t * (3.0 - 2.0 * t)
        a = int(round(255 * (s ** 1.15)))
        for x in range(W):
            ympx[x, y] = a
    yard_crop.putalpha(ymask)
    canvas.alpha_composite(yard_crop, (0, yard_top_y))

    # 3. Subtle top atmospheric veil (keeps TopBar + Chapter Plaque + 8-Jewel Filament effortlessly crisp)
    top_vig = make_vertical_band(W, 340, top_vig_rgb + (96,), top_vig_rgb + (0,), power=1.1)
    canvas.alpha_composite(top_vig, (0, 0))

    # 4. Single continuous silky bottom vignette (y=1240..1950, zero step!) for borderless Stage Title & Dual CTA contrast
    bot_vig = Image.new("RGBA", (W, H - 1240), (0, 0, 0, 0))
    bvpx = bot_vig.load()
    bh = H - 1240
    for y in range(bh):
        t = y / max(1, bh - 1)
        # Smoothly ramps from 0 at y=1240 -> 0.85 at y=1660 -> 0.96 at y=1950 with zero kink
        s = min(1.0, t / 0.64)
        a_f = (s * s * (3.0 - 2.0 * s)) * 0.84 + max(0.0, (t - 0.64) / 0.36) * 0.12
        a = int(round(255 * min(0.96, a_f)))
        col = bot_vig_rgb + (a,)
        for x in range(W):
            bvpx[x, y] = col
    canvas.alpha_composite(bot_vig, (0, 1240))

    out_rgb = canvas.convert("RGB")
    out_cdn = os.path.join(CDN_BG, f"home_courtyard_{el}.jpg")
    out_rgb.save(out_cdn, quality=92, optimize=True, progressive=True)
    print(f"WROTE CDN: {out_cdn} ({os.path.getsize(out_cdn) // 1024} KB)")

    if also_res:
        out_res = os.path.join(RES_BG, f"home_courtyard_{el}.jpg")
        out_rgb.save(out_res, quality=92, optimize=True, progressive=True)
        print(f"WROTE RES: {out_res} ({os.path.getsize(out_res) // 1024} KB)")


def main():
    for spec in SPECS:
        build_one(*spec)


if __name__ == "__main__":
    main()
