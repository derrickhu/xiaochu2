#!/usr/bin/env python3
"""
4× 超采业界顶级「无圆框·全画幅仙侠宝石光束灵宠收集卡」生成器（v2.16.0）：
彻底替代旧版带丑陋白线圆框 + 死白米色底板的 pet_portrait_{r,sr,ssr,ur}.png！
输出至 unity/Assets/Resources/Art/subpackages/pkg-scene/images/ui/card/ (420x538，精确匹配 CodexView 321x411 比例)：
  - 零圆框！上方 64% 为通透宝石级径向柔光 + 仙侠体积光束 + 细微浮光星尘，灵宠全身立绘自由呼吸；
  - 下方 36% 为深邃天鹅绒暗底名牌区，经鎏金微光水平线自然衔接，确保白金名字/定位/星排对比度 > 13:1；
  - 与十连抽卡（gacha_card_*）及碎片坊市（shop_shard_*）100% 统一品质色阶：
      UR 耀金太阳光束 / SSR 紫霞圣光 / SR 蔚蓝星辉 / R 翠玉清辉。
"""
import math
import os
import numpy as np
from PIL import Image

OUT_DIR = os.path.join(
    os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
    "unity/Assets/Resources/Art/subpackages/pkg-scene/images/ui/card",
)
BW, BH = 420, 538
SS = 2


def rgb(hex_str: str):
    h = hex_str.lstrip("#")
    return np.array([int(h[0:2], 16), int(h[2:4], 16), int(h[4:6], 16)], dtype=np.float32)


def smoothstep(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0 + 1e-6), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def sdf_rrect(x, y, cx, cy, hw, hh, r):
    px = np.abs(x - cx) - (hw - r)
    py = np.abs(y - cy) - (hh - r)
    out = np.sqrt(np.maximum(px, 0.0) ** 2 + np.maximum(py, 0.0) ** 2)
    inn = np.minimum(np.maximum(px, py), 0.0)
    return out + inn - r


def sdf_diamond(x, y, cx, cy, rx, ry):
    return (np.abs(x - cx) / (rx + 1e-6) + np.abs(y - cy) / (ry + 1e-6) - 1.0) * min(rx, ry)


def blend(dst, col, alpha):
    a = np.clip(alpha, 0.0, 1.0)[..., None]
    out_a = a + dst[..., 3:4] * (1.0 - a)
    safe_a = np.maximum(out_a, 1e-6)
    out_rgb = (col * a + dst[..., :3] * dst[..., 3:4] * (1.0 - a)) / safe_a
    dst[..., :3] = out_rgb
    dst[..., 3:4] = out_a
    return dst


def render_collector_card(tier: str, filename: str):
    w, h = BW * SS, BH * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    buf = np.zeros((h, w, 4), dtype=np.float32)

    specs = {
        "r": dict(
            bg_edge=rgb("0A221A"), bg_mid=rgb("185B40"), bg_glow=rgb("5CE29A"),
            rim_hi=rgb("CEFFE4"), rim_mid=rgb("46C67E"), rim_lo=rgb("195C3A"),
            velvet_top=rgb("0E251D"), velvet_bot=rgb("071410"),
            rays=0, ray_str=0.0, sparkles=8, seed=11,
        ),
        "sr": dict(
            bg_edge=rgb("081938"), bg_mid=rgb("1858AC"), bg_glow=rgb("6EC6FF"),
            rim_hi=rgb("DEF2FF"), rim_mid=rgb("44A4FF"), rim_lo=rgb("1A4B96"),
            velvet_top=rgb("0A1934"), velvet_bot=rgb("060E20"),
            rays=12, ray_str=0.17, sparkles=12, seed=23,
        ),
        "ssr": dict(
            bg_edge=rgb("1E093E"), bg_mid=rgb("6C26B8"), bg_glow=rgb("E096FF"),
            rim_hi=rgb("FAD8FF"), rim_mid=rgb("BC6CFF"), rim_lo=rgb("521B92"),
            velvet_top=rgb("1A0A32"), velvet_bot=rgb("0E051E"),
            rays=16, ray_str=0.24, sparkles=16, seed=37,
        ),
        "ur": dict(
            bg_edge=rgb("381604"), bg_mid=rgb("B8580C"), bg_glow=rgb("FFE46C"),
            rim_hi=rgb("FFF9D4"), rim_mid=rgb("FFA21E"), rim_lo=rgb("8A3B08"),
            velvet_top=rgb("281104"), velvet_bot=rgb("140802"),
            rays=22, ray_str=0.30, sparkles=22, seed=53,
        ),
    }
    p = specs[tier]

    hw, hh = (BW * 0.5 - 2.5) * SS, (BH * 0.5 - 2.5) * SS
    r = 26 * SS

    # 1. Crisp outer dark contour
    d_out = sdf_rrect(x, y, cx, cy, hw, hh, r)
    blend(buf, rgb("05080D"), 1.0 - smoothstep(-0.7 * SS, 0.8 * SS, d_out))

    # 2. Brushed 3-stop metallic rarity bezel
    d_rim = sdf_rrect(x, y, cx, cy, hw - 2.2 * SS, hh - 2.2 * SS, r - 2.0 * SS)
    bt = (y / h)[..., None]
    rim_c = np.where(
        bt < 0.44,
        p["rim_hi"] * (1.0 - bt / 0.44) + p["rim_mid"] * (bt / 0.44),
        p["rim_mid"] * (1.0 - (bt - 0.44) / 0.56) + p["rim_lo"] * ((bt - 0.44) / 0.56),
    )
    top_glint = np.exp(-((y - 5 * SS) / (6 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.36)) ** 2)
    rim_c = rim_c + (rgb("FFFFFF") - rim_c) * (top_glint[..., None] * 0.45)
    blend(buf, rim_c, 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_rim))

    # 3. Recessed inner dark groove
    d_grv = sdf_rrect(x, y, cx, cy, hw - 6.6 * SS, hh - 6.6 * SS, r - 6.0 * SS)
    blend(buf, rgb("06080D"), 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_grv))

    # 4. Full-bleed atmospheric volumetric jewel backdrop (ZERO circular ring!)
    d_in = sdf_rrect(x, y, cx, cy, hw - 8.2 * SS, hh - 8.2 * SS, r - 7.4 * SS)
    a_in = 1.0 - smoothstep(-0.7 * SS, 0.7 * SS, d_in)

    fx, fy = cx, h * 0.33
    dx, dy = (x - fx) / (w * 0.68), (y - fy) / (h * 0.46)
    rad = np.sqrt(dx * dx + dy * dy)
    bg = np.where(
        rad[..., None] < 0.52,
        p["bg_glow"] * (1.0 - rad[..., None] / 0.52) + p["bg_mid"] * (rad[..., None] / 0.52),
        p["bg_mid"] * np.clip(1.0 - (rad[..., None] - 0.52) / 0.72, 0.0, 1.0)
        + p["bg_edge"] * np.clip((rad[..., None] - 0.52) / 0.72, 0.0, 1.0),
    )

    # Diagonal celestial skylight sheen from upper-left
    diag = np.exp(-(((x - cx * 0.78) * 0.72 + (y - h * 0.20) * 0.68) / (w * 0.42)) ** 2) * np.exp(-((y - h * 0.25) / (h * 0.34)) ** 2)
    bg = bg + (p["rim_hi"] - bg) * (diag[..., None] * 0.14)

    # Volumetric sunburst rays for SR / SSR / UR (softly feathered, zero hard hoop!)
    if p["rays"] > 0:
        ang = np.arctan2(y - fy, x - fx)
        rays = (np.sin(ang * p["rays"] + 0.3) * 0.5 + 0.5) ** 2.8
        fall = np.exp(-rad * 1.45) * (1.0 - smoothstep(0.0, 0.16, rad) * 0.25)
        bg = bg + (p["rim_hi"] - bg) * (rays * fall * p["ray_str"])[..., None]

    # Subtle rising atmospheric mountain-mist wave near horizon y = 0.57*h
    mist_y = h * 0.56 + np.sin(x / (w * 0.16)) * (8 * SS) + np.cos(x / (w * 0.09)) * (4 * SS)
    mist = np.exp(-((y - mist_y) / (26 * SS)) ** 2) * 0.16
    bg = bg + (p["rim_hi"] - bg) * mist[..., None]

    # Bottom sculpted dark velvet nameplate zone (bottom 38% smoothly darkened for crisp white-gold typography!)
    vel_t = smoothstep(h * 0.55, h * 0.65, y)[..., None]
    vel_grad = np.clip((y - h * 0.60) / (h * 0.40), 0.0, 1.0)[..., None]
    velvet = p["velvet_top"] * (1.0 - vel_grad) + p["velvet_bot"] * vel_grad
    bg = bg * (1.0 - vel_t * 0.92) + velvet * (vel_t * 0.92)

    blend(buf, bg, a_in)

    # 5. Subtle floating starlight dust particles in upper character stage (deterministic per tier)
    rng = np.random.default_rng(p["seed"])
    for _ in range(p["sparkles"]):
        sx = rng.uniform(w * 0.12, w * 0.88)
        sy = rng.uniform(h * 0.08, h * 0.53)
        sr = rng.uniform(1.8 * SS, 4.4 * SS)
        sa = rng.uniform(0.32, 0.78)
        sd = np.sqrt((x - sx) ** 2 + (y - sy) ** 2)
        sp_a = np.exp(-(sd / sr) ** 2) * sa * a_in
        blend(buf, p["rim_hi"], sp_a)

    # 6. Luminous tapered horizon hairline at y = 0.61*h
    hy = h * 0.615
    div_a = np.exp(-((y - hy) / (1.8 * SS)) ** 2) * np.exp(-((x - cx) / (w * 0.42)) ** 2) * a_in * 0.78
    blend(buf, p["rim_hi"], div_a)
    # Tiny center diamond jewel on the horizon hairline
    d_dia = sdf_diamond(x, y, cx, hy, 7.5 * SS, 5.5 * SS)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_dia)) * 0.90)

    # 7. Subtle inner filigree hairline & top center crest gem
    d_hl = sdf_rrect(x, y, cx, cy, hw - 12.0 * SS, hh - 12.0 * SS, r - 10.5 * SS)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(0.0, 1.2 * SS, np.abs(d_hl))) * 0.34)
    d_top = sdf_diamond(x, y, cx, 7.5 * SS, 8.5 * SS, 6.0 * SS)
    blend(buf, p["rim_hi"], (1.0 - smoothstep(-0.5 * SS, 0.7 * SS, d_top)) * 0.92)

    rgba = np.clip(buf, 0, 255).astype(np.uint8)
    rgba[..., 3] = np.clip(buf[..., 3] * 255.0, 0, 255).astype(np.uint8)
    img = Image.fromarray(rgba, "RGBA").resize((BW, BH), Image.Resampling.LANCZOS)
    os.makedirs(OUT_DIR, exist_ok=True)
    path = os.path.join(OUT_DIR, filename)
    img.save(path, optimize=True)
    print(f"  [OK] {filename} ({BW}x{BH}, {os.path.getsize(path) // 1024}KB)")


def main():
    print("=== Rendering Xiaochu2 Ringless AAA Pet Collector Cards ===")
    render_collector_card("r", "pet_portrait_r.png")
    render_collector_card("sr", "pet_portrait_sr.png")
    render_collector_card("ssr", "pet_portrait_ssr.png")
    render_collector_card("ur", "pet_portrait_ur.png")
    render_collector_card("r", "pet_portrait.png")
    print("Done!")


if __name__ == "__main__":
    main()
