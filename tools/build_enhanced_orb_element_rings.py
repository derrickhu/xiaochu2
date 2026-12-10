#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
Generate 6 Element-Matched AAA Hand-Painted Enhanced-Orb Aura Rings & Winged Gem Badges
for xiaochu2 (灵宠消消塔 2).

Transforms the studio hand-painted `orb_enhanced_aura.png` (swirling energy ring + 4 floating
crystal shards) and `orb_enhanced_badge.png` (winged gold emblem + faceted crystal core) into
6 unmistakable, high-contrast element variants (fire / water / wood / metal / earth / heart)
with luminance-preserving gradient mapping so every color pops against both its orb crystal
and the warm parchment/jade battle board.

Also renders a Before/After 6-element visual inspection strip to the artifact directory if
--preview <path> is supplied.
"""
from __future__ import annotations

import argparse
import hashlib
import re
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parent.parent
BATTLE_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "subpackages" / "pkg-battle" / "images" / "ui" / "battle"
ORB_DIR = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "orb"

# 4-stop luminance ramp (shadow_edge, mid_body, bright_flame, hot_core) in sRGB 0..255.
# Tuned for unmistakable 6-way separation on BOTH dark orb rims AND light parchment tiles:
#   - fire  : deep crimson-vermilion -> blazing flame red -> warm peach-white core
#   - water : royal cobalt-sapphire -> vivid sky-cyan -> icy frost-white core
#   - wood  : deep forest-emerald -> radiant spring-jade -> mint-ivory core
#   - metal : rich antique-gold -> bright imperial yellow-gold -> sunlit white-gold core
#   - earth : deep terracotta-umber -> warm copper-amber -> sandy champagne core (distinct from yellow-gold!)
#   - heart : deep ruby-magenta -> luminous sakura-rose -> pearl blush-white core
ELEMENT_RAMPS: dict[str, list[tuple[float, tuple[float, float, float]]]] = {
    "fire": [
        (0.00, (128, 12, 8)),
        (0.32, (232, 34, 18)),
        (0.68, (255, 92, 34)),
        (0.90, (255, 198, 96)),
        (1.00, (255, 248, 224)),
    ],
    "water": [
        (0.00, (8, 52, 168)),
        (0.32, (16, 126, 255)),
        (0.68, (54, 212, 255)),
        (0.90, (168, 244, 255)),
        (1.00, (242, 253, 255)),
    ],
    "wood": [
        (0.00, (6, 98, 42)),
        (0.32, (18, 178, 76)),
        (0.68, (64, 244, 122)),
        (0.90, (182, 255, 190)),
        (1.00, (244, 255, 244)),
    ],
    "metal": [
        (0.00, (150, 86, 0)),
        (0.32, (236, 166, 10)),
        (0.68, (255, 220, 56)),
        (0.90, (255, 246, 164)),
        (1.00, (255, 254, 236)),
    ],
    "earth": [
        (0.00, (92, 42, 14)),
        (0.32, (176, 98, 36)),
        (0.68, (226, 152, 74)),
        (0.90, (248, 212, 148)),
        (1.00, (255, 246, 224)),
    ],
    "heart": [
        (0.00, (148, 14, 86)),
        (0.32, (234, 48, 146)),
        (0.68, (255, 116, 198)),
        (0.90, (255, 198, 234)),
        (1.00, (255, 246, 252)),
    ],
}

# For the winged badge central gemstone: vibrant faceted jewel ramps (preserving gold wings untouched!)
GEM_RAMPS: dict[str, list[tuple[float, tuple[float, float, float]]]] = {
    "fire": [
        (0.00, (118, 8, 12)),
        (0.38, (226, 26, 26)),
        (0.74, (255, 96, 46)),
        (1.00, (255, 244, 210)),
    ],
    "water": [
        (0.00, (8, 46, 154)),
        (0.38, (18, 134, 255)),
        (0.74, (84, 224, 255)),
        (1.00, (242, 254, 255)),
    ],
    "wood": [
        (0.00, (8, 88, 38)),
        (0.38, (20, 186, 82)),
        (0.74, (108, 250, 146)),
        (1.00, (242, 255, 244)),
    ],
    "metal": [
        (0.00, (152, 82, 0)),
        (0.38, (242, 174, 12)),
        (0.74, (255, 228, 72)),
        (1.00, (255, 254, 232)),
    ],
    "earth": [
        (0.00, (74, 32, 8)),
        (0.38, (162, 84, 26)),
        (0.74, (228, 144, 62)),
        (1.00, (255, 238, 200)),
    ],
    "heart": [
        (0.00, (142, 14, 82)),
        (0.38, (238, 46, 150)),
        (0.74, (255, 134, 210)),
        (1.00, (255, 246, 252)),
    ],
}

# Subtle harmonized metallic enamel glaze for the winged badge frame so the entire crest feels
# unmistakably unified with its orb color even at 58px mobile size while keeping identical silhouette!
WING_METAL_RAMPS: dict[str, list[tuple[float, tuple[float, float, float]]]] = {
    "fire": [
        (0.00, (72, 14, 10)),
        (0.42, (176, 48, 28)),
        (0.78, (246, 128, 72)),
        (1.00, (255, 232, 198)),
    ],
    "water": [
        (0.00, (12, 36, 96)),
        (0.42, (36, 118, 214)),
        (0.78, (118, 212, 255)),
        (1.00, (234, 252, 255)),
    ],
    "wood": [
        (0.00, (12, 62, 30)),
        (0.42, (38, 152, 76)),
        (0.78, (118, 236, 142)),
        (1.00, (234, 255, 236)),
    ],
    "metal": [
        (0.00, (92, 54, 6)),
        (0.42, (198, 144, 34)),
        (0.78, (252, 218, 96)),
        (1.00, (255, 252, 224)),
    ],
    "earth": [
        (0.00, (58, 30, 14)),
        (0.42, (142, 86, 42)),
        (0.78, (214, 154, 92)),
        (1.00, (248, 228, 194)),
    ],
    "heart": [
        (0.00, (86, 18, 56)),
        (0.42, (194, 66, 138)),
        (0.78, (252, 148, 208)),
        (1.00, (255, 238, 248)),
    ],
}


def eval_ramp(t: np.ndarray, stops: list[tuple[float, tuple[float, float, float]]]) -> np.ndarray:
    """Piecewise linear RGB gradient evaluation for scalar array t in [0, 1]."""
    t = np.clip(t, 0.0, 1.0)
    out = np.zeros(t.shape + (3,), dtype=np.float32)
    for idx in range(len(stops) - 1):
        t0, c0 = stops[idx]
        t1, c1 = stops[idx + 1]
        if idx == len(stops) - 2:
            mask = (t >= t0) & (t <= t1)
        else:
            mask = (t >= t0) & (t < t1)
        if not np.any(mask):
            continue
        u = (t[mask] - t0) / max(1e-6, (t1 - t0))
        c0a = np.array(c0, dtype=np.float32)
        c1a = np.array(c1, dtype=np.float32)
        out[mask] = c0a + u[:, None] * (c1a - c0a)
    return out


def generate_element_auras(src_path: Path) -> dict[str, Path]:
    """Recolor orb_enhanced_aura.png into 6 luminous, crisp element-matched 256x256 PNGs."""
    im = Image.open(src_path).convert("RGBA")
    arr = np.asarray(im, dtype=np.float32)
    rgb = arr[..., :3] / 255.0
    alpha = arr[..., 3] / 255.0

    # Extract true flame intensity from the orange-gold original:
    # The original aura has orange outer glow (R high, G mid, B low) and bright yellow-white inner ribs (R high, G high, B mid).
    # Notice soft milky grey-white fringe pixels have low saturation (R≈G≈B) and low alpha — suppress that pale haze!
    max_c = rgb.max(axis=2)
    min_c = rgb.min(axis=2)
    sat = (max_c - min_c) / np.maximum(max_c, 1e-4)
    lum = 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]

    # Flame core signal: combine luminance and warmth/saturation so inner hot ribs hit 0.85..1.0
    # while outer smoky fringes stay cleanly at 0.0..0.35 and get crisp tinted energy instead of grey mist!
    warmth = np.clip((rgb[..., 0] - rgb[..., 2]) * 1.15, 0.0, 1.0)
    core_white = np.clip((lum - 0.72) / 0.28, 0.0, 1.0) * np.clip(alpha * 1.4, 0.0, 1.0)
    energy = np.clip(0.18 + 0.52 * ((lum - 0.35) / 0.65) + 0.30 * core_white, 0.0, 1.0)
    # Slightly darken very outer misty halo edges so the ring silhouette reads sharply on light parchment tiles!
    clean_alpha = alpha * np.clip(0.28 + 0.92 * np.maximum(sat, core_white), 0.0, 1.0)
    # Boost inner energy ribbon opacity slightly for razor visibility at mobile 7x6 scale
    clean_alpha = np.clip(np.power(clean_alpha, 0.84) * 1.08, 0.0, 1.0)

    # Also compute radial profile so the outer contour gets a subtle deeper element rim for contrast on light tiles
    h, w = alpha.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    r = np.hypot((xx - (w - 1) * 0.5) / (w * 0.5), (yy - (h - 1) * 0.5) / (h * 0.5))
    outer_rim_damp = np.clip(1.0 - 0.32 * np.clip((r - 0.78) / 0.22, 0.0, 1.0), 0.62, 1.0)
    energy_shaped = np.clip(energy * outer_rim_damp + 0.12 * core_white, 0.0, 1.0)

    outputs: dict[str, Path] = {}
    for el, ramp in ELEMENT_RAMPS.items():
        mapped = eval_ramp(energy_shaped, ramp)
        # Preserve tiny neutral specular sparkle peaks on the very brightest core pixels
        out = np.zeros_like(arr, dtype=np.uint8)
        out[..., :3] = np.clip(mapped, 0, 255).astype(np.uint8)
        out[..., 3] = np.clip(clean_alpha * 255.0, 0, 255).astype(np.uint8)
        out_im = Image.fromarray(out)
        if out_im.size != (256, 256):
            out_im = out_im.resize((256, 256), Image.Resampling.LANCZOS)
        dst = BATTLE_DST / f"orb_enhanced_aura_{el}.png"
        out_im.save(dst, optimize=True)
        ensure_sprite_meta(dst, src_path.with_suffix(".png.meta"))
        outputs[el] = dst
        print(f"[AURA] {dst.relative_to(ROOT)} ({out_im.size[0]}x{out_im.size[1]}, {dst.stat().st_size // 1024} KB)")
    return outputs


def ensure_sprite_meta(png_path: Path, template_meta: Path) -> None:
    """Create a Unity Sprite (ASTC 4x4) .meta file if missing, using a unique deterministic GUID."""
    meta_path = png_path.with_suffix(".png.meta")
    if meta_path.exists() or not template_meta.exists():
        return
    tpl = template_meta.read_text(encoding="utf-8")
    rel_key = str(png_path.relative_to(ROOT)).replace("\\", "/")
    guid = hashlib.md5(f"xiaochu2:{rel_key}".encode("utf-8")).hexdigest()
    sprite_id = hashlib.md5(f"xiaochu2:sprite:{rel_key}".encode("utf-8")).hexdigest()
    content = re.sub(r"^guid:\s*[0-9a-fA-F]+", f"guid: {guid}", tpl, count=1, flags=re.MULTILINE)
    content = re.sub(r"spriteID:\s*[0-9a-fA-F]+", f"spriteID: {sprite_id}", content, count=1)
    meta_path.write_text(content, encoding="utf-8")


def generate_element_badges(src_path: Path) -> dict[str, Path]:
    """Recolor ONLY the faceted gemstones of orb_enhanced_badge.png while preserving sculpted gold wings."""
    im = Image.open(src_path).convert("RGBA")
    arr = np.asarray(im, dtype=np.float32)
    rgb = arr[..., :3] / 255.0
    alpha = arr[..., 3] / 255.0
    h, w = alpha.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (xx - (w - 1) * 0.5) / (w * 0.5)
    ny = (yy - (h - 1) * 0.5) / (h * 0.5)

    # Identify the fiery orange-amber gem pixels vs antique brushed-gold wing metal:
    # Brushed gold has lower chroma/saturation (R-B modest, G closer to R) whereas the central
    # orange crystal gem & 4 small diamond inlays have vivid orange saturation (R >> B and R - G >= 0.16)
    # OR lie right inside the central vertical diamond core!
    r_ch, g_ch, b_ch = rgb[..., 0], rgb[..., 1], rgb[..., 2]
    max_c = rgb.max(axis=2)
    min_c = rgb.min(axis=2)
    sat = (max_c - min_c) / np.maximum(max_c, 1e-4)
    lum = 0.299 * r_ch + 0.587 * g_ch + 0.114 * b_ch

    # Central hexagonal gem spatial mask (strictly inside the inner gold bezel around center)
    in_center_gem = ((np.abs(nx) / 0.235) ** 1.7 + (np.abs(ny + 0.01) / 0.44) ** 1.7) <= 1.0
    # Vivid orange saturation detects both the central crystal AND the 4 tiny inlay gems (top/bottom/left/right)
    orange_gem_chroma = (sat > 0.62) & ((r_ch - g_ch) > 0.14) & (r_ch > 0.45)
    # Also include white-hot sparkle inside the central gem
    center_hot = in_center_gem & (lum > 0.70) & (sat > 0.18)
    gem_mask = ((in_center_gem & (sat > 0.44) & (lum > 0.22)) | orange_gem_chroma | center_hot) & (alpha > 0.25)

    # Smooth feather mask by 1px via box average for zero jagged edges
    mask_f = gem_mask.astype(np.float32)
    padded = np.pad(mask_f, 1, mode="edge")
    mask_smooth = (
        padded[:-2, :-2] + padded[:-2, 1:-1] + padded[:-2, 2:] +
        padded[1:-1, :-2] + 4.0 * padded[1:-1, 1:-1] + padded[1:-1, 2:] +
        padded[2:, :-2] + padded[2:, 1:-1] + padded[2:, 2:]
    ) / 12.0
    # Never alter pixels outside alpha
    mask_smooth = np.clip(mask_smooth, 0.0, 1.0) * (alpha > 0.15)

    # Normalize crystal facet value inside gem pixels, and metallic luminance for wing enamel glaze
    gem_val = np.clip((lum - 0.18) / 0.80, 0.0, 1.0)
    wing_val = np.clip((lum - 0.10) / 0.84, 0.0, 1.0)

    outputs: dict[str, Path] = {}
    for el, ramp in GEM_RAMPS.items():
        mapped_gem = eval_ramp(gem_val, ramp)
        mapped_wing = eval_ramp(wing_val, WING_METAL_RAMPS[el])
        # Harmonize metallic wings (56% elemental enamel sheen + 44% sculpted antique gold relief)
        # so the entire winged badge unmistakably matches its orb's color at phone size!
        wing_blend = arr[..., :3] * 0.44 + mapped_wing * 0.56
        blended_rgb = wing_blend * (1.0 - mask_smooth[..., None]) + mapped_gem * mask_smooth[..., None]
        out = np.zeros_like(arr, dtype=np.uint8)
        out[..., :3] = np.clip(blended_rgb, 0, 255).astype(np.uint8)
        out[..., 3] = np.clip(arr[..., 3], 0, 255).astype(np.uint8)
        out_im = Image.fromarray(out)
        if out_im.size != (256, 256):
            out_im = out_im.resize((256, 256), Image.Resampling.LANCZOS)
        dst = BATTLE_DST / f"orb_enhanced_badge_{el}.png"
        out_im.save(dst, optimize=True)
        ensure_sprite_meta(dst, src_path.with_suffix(".png.meta"))
        outputs[el] = dst
        print(f"[BADGE] {dst.relative_to(ROOT)} ({out_im.size[0]}x{out_im.size[1]}, {dst.stat().st_size // 1024} KB)")
    return outputs


def generate_element_surge_fx(kind: str, src_path: Path) -> dict[str, Path]:
    """
    Luminance-map golden surge VFX sprite (burst / pillar / comet) into 6 pure, vibrant
    element-matched 256x256 sprites so every orb's pop starburst, rising energy pillar,
    and flying infusion comet share the EXACT same choreography in the orb's own color!
    """
    im = Image.open(src_path).convert("RGBA")
    arr = np.asarray(im, dtype=np.float32)
    rgb = arr[..., :3] / 255.0
    alpha = arr[..., 3] / 255.0

    lum = 0.299 * rgb[..., 0] + 0.587 * rgb[..., 1] + 0.114 * rgb[..., 2]
    max_c = rgb.max(axis=2)
    min_c = rgb.min(axis=2)
    sat = (max_c - min_c) / np.maximum(max_c, 1e-4)

    # Preserve blinding white-hot energy core while mapping body and outer plasma wisps cleanly
    core_hot = np.clip((lum - 0.78) / 0.22, 0.0, 1.0) * np.clip(alpha * 1.3, 0.0, 1.0)
    energy = np.clip(0.10 + 0.62 * np.clip((lum - 0.18) / 0.78, 0.0, 1.0) + 0.28 * core_hot, 0.0, 1.0)
    clean_alpha = np.clip(alpha * np.clip(0.35 + 0.85 * np.maximum(sat, core_hot), 0.0, 1.0), 0.0, 1.0)

    outputs: dict[str, Path] = {}
    for el, ramp in ELEMENT_RAMPS.items():
        mapped = eval_ramp(energy, ramp)
        out = np.zeros_like(arr, dtype=np.uint8)
        out[..., :3] = np.clip(mapped, 0, 255).astype(np.uint8)
        out[..., 3] = np.clip(clean_alpha * 255.0, 0, 255).astype(np.uint8)
        out_im = Image.fromarray(out)
        if max(out_im.size) > 256:
            out_im.thumbnail((256, 256), Image.Resampling.LANCZOS)
        dst = BATTLE_DST / f"fx_star_surge_{kind}_{el}.png"
        out_im.save(dst, optimize=True)
        ensure_sprite_meta(dst, src_path.with_suffix(".png.meta"))
        outputs[el] = dst
        print(f"[SURGE:{kind}] {dst.relative_to(ROOT)} ({out_im.size[0]}x{out_im.size[1]}, {dst.stat().st_size // 1024} KB)")
    return outputs


def render_preview_comparison(out_path: Path) -> None:
    """Render side-by-side Before (single gold ring) vs After (6 element rings) on real parchment tile grid."""
    elements = [
        ("fire", "火 · 炽焰赤环"),
        ("water", "水 · 沧澜冰蓝"),
        ("wood", "木 · 翠灵青碧"),
        ("metal", "金 · 耀金流光"),
        ("earth", "土 · 琥珀岩褐"),
        ("heart", "心 · 樱霞粉晶"),
    ]
    cell = 156
    pad = 24
    hdr_h = 56
    row_h = cell + 44
    w = pad * 2 + cell * len(elements)
    h = hdr_h * 2 + row_h * 2 + pad * 2

    canvas = Image.new("RGBA", (w, h), (16, 32, 40, 255))
    draw = ImageDraw.Draw(canvas)

    font_hdr = font_sub = None
    for fpath in [
        "/System/Library/Fonts/Supplemental/Arial Unicode.ttf",
        "/System/Library/Fonts/STHeiti Medium.ttc",
        "/System/Library/Fonts/Hiragino Sans GB.ttc",
    ]:
        if Path(fpath).exists():
            try:
                font_hdr = ImageFont.truetype(fpath, 22)
                font_sub = ImageFont.truetype(fpath, 18)
                break
            except Exception:
                pass
    if font_hdr is None:
        font_hdr = ImageFont.load_default()
        font_sub = ImageFont.load_default()

    old_aura = Image.open(BATTLE_DST / "orb_enhanced_aura.png").convert("RGBA")
    old_badge = Image.open(BATTLE_DST / "orb_enhanced_badge.png").convert("RGBA")

    for row_idx, (title, is_after) in enumerate([
        ("BEFORE (Old): All 6 Enhanced Orbs Shared Identical Gold Ring & Gold Gem", False),
        ("AFTER (New): 6 Element-Colored Enhanced Rings + Element-Matched Crystal Badges", True),
    ]):
        ry = pad + row_idx * (hdr_h + row_h + 10)
        draw.rectangle([pad - 4, ry, w - pad + 4, ry + 40], fill=(24, 46, 52, 255))
        draw.text((pad + 12, ry + 7), title, fill=(255, 232, 152, 255), font=font_hdr)

        tile_y = ry + hdr_h
        for col_idx, (el, label) in enumerate(elements):
            tx = pad + col_idx * cell
            # Real deep obsidian-jade checkerboard tiles matching BattleBoardView (TileA=#1E3A44, TileB=#162C35)
            tile_col = (30, 58, 68, 255) if (col_idx + row_idx) % 2 == 0 else (22, 44, 53, 255)
            draw.rectangle([tx + 2, tile_y + 2, tx + cell - 2, tile_y + cell - 2], fill=tile_col, outline=(72, 92, 86, 255), width=2)

            orb_im = Image.open(ORB_DIR / f"orb_{el}.png").convert("RGBA")
            orb_sz = int(cell * 0.86)
            aura_sz = int(cell * 1.02)
            badge_sz = int(cell * 0.44)

            orb_r = orb_im.resize((orb_sz, orb_sz), Image.Resampling.LANCZOS)
            aura_im = Image.open(BATTLE_DST / f"orb_enhanced_aura_{el}.png").convert("RGBA") if is_after else old_aura
            badge_im = Image.open(BATTLE_DST / f"orb_enhanced_badge_{el}.png").convert("RGBA") if is_after else old_badge

            aura_r = aura_im.resize((aura_sz, aura_sz), Image.Resampling.LANCZOS)
            badge_r = badge_im.resize((badge_sz, badge_sz), Image.Resampling.LANCZOS)

            cx = tx + cell // 2
            cy = tile_y + cell // 2
            canvas.alpha_composite(orb_r, (cx - orb_sz // 2, cy - orb_sz // 2))
            canvas.alpha_composite(aura_r, (cx - aura_sz // 2, cy - aura_sz // 2))
            off = int(cell * 0.23)
            canvas.alpha_composite(badge_r, (cx + off - badge_sz // 2, cy + off - badge_sz // 2))

            draw.text((tx + 18, tile_y + cell + 8), label, fill=(236, 228, 202, 255), font=font_sub)

    out_path.parent.mkdir(parents=True, exist_ok=True)
    canvas.convert("RGB").save(out_path, optimize=True)
    print(f"[PREVIEW] {out_path} ({canvas.size[0]}x{canvas.size[1]})")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--preview", type=str, default="", help="Optional path to save Before/After comparison PNG")
    args = ap.parse_args()

    src_aura = BATTLE_DST / "orb_enhanced_aura.png"
    src_badge = BATTLE_DST / "orb_enhanced_badge.png"
    if not src_aura.exists() or not src_badge.exists():
        raise FileNotFoundError(f"Missing source sprites: {src_aura} / {src_badge}")

    generate_element_auras(src_aura)
    generate_element_badges(src_badge)
    for kind in ("burst", "pillar", "comet"):
        src_fx = BATTLE_DST / f"fx_star_surge_{kind}.png"
        if not src_fx.exists():
            raise FileNotFoundError(f"Missing surge VFX source sprite: {src_fx}")
        generate_element_surge_fx(kind, src_fx)
    if args.preview:
        render_preview_comparison(Path(args.preview))


if __name__ == "__main__":
    main()
