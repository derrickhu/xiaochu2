#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Style A 国风仙侠 · 灵宠专属普攻/大招定制特效贴图生成器。

生成到 unity/Assets/Resources/Art/images/fx/：
  - fx_vine_arrow.png   256x96  青藤连弩手：翠玉金芒穿云箭矢（尖锐箭簇 + 翡翠羽尾 + 缠绕风旋）
  - fx_ice_spear.png    256x96  玄冰龙皇：棱面霜晶冰矛（炽白冰核 + 冰蓝多面体结晶 + 寒气尾流）
  - fx_fire_orb.png     256x128 炽羽火狐：拖尾炽炎陨星火弹（白金火核 + 橘红螺旋焰尾）
  - fx_rock_spike.png   256x320 磐石守卫：昆仑符文破土石刺（棱角玄岩 + 金色炽亮裂纹 + 底座碎石）
  - fx_earth_crack.png  512x180 磐石守卫：裂地金纹震荡地缝
  - fx_shield_dome.png  512x256 仙侠青金灵盾护罩
  - fx_heal_lotus.png   256x256 翠金灵莲治疗/增益绽放
"""
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter

ROOT = Path(__file__).resolve().parents[1]
FX_OUT = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "fx"
QA_DIR = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/styleA_vfx_qa")


def make_vine_arrow():
    """向右飞行的翠金仙侠穿云箭（256x96，中心线 y=48，箭头在 x=240）。"""
    W, H = 512, 192
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    cy = H // 2

    # Outer emerald wind wake
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.polygon([(20, cy), (420, cy - 34), (496, cy), (420, cy + 34)], fill=(48, 226, 120, 120))
    gd.line((40, cy, 468, cy), fill=(116, 255, 168, 220), width=18)
    glow = glow.filter(ImageFilter.GaussianBlur(10))
    im = Image.alpha_composite(im, glow)
    d = ImageDraw.Draw(im)

    # Spiraling jade energy ribbons around shaft
    pts1, pts2 = [], []
    for i in range(44):
        u = i / 43.0
        x = 64 + u * 356
        amp = 22 * math.sin(u * math.pi)
        pts1.append((x, cy + math.sin(u * 14.0) * amp))
        pts2.append((x, cy - math.sin(u * 14.0) * amp))
    d.line(pts1, fill=(138, 255, 176, 200), width=5)
    d.line(pts2, fill=(238, 255, 170, 185), width=4)

    # Luminous shaft
    d.line((68, cy, 444, cy), fill=(86, 232, 132, 255), width=9)
    d.line((96, cy, 456, cy), fill=(246, 255, 224, 255), width=4)

    # Leafy jade fletching at tail
    d.polygon([(52, cy - 4), (118, cy - 36), (146, cy - 6), (86, cy - 2)], fill=(72, 236, 134, 240))
    d.polygon([(52, cy + 4), (118, cy + 36), (146, cy + 6), (86, cy + 2)], fill=(72, 236, 134, 240))
    d.polygon([(70, cy - 4), (116, cy - 22), (132, cy - 6)], fill=(224, 255, 202, 235))
    d.polygon([(70, cy + 4), (116, cy + 22), (132, cy + 6)], fill=(224, 255, 202, 235))

    # Razor-sharp jade-gold spearhead at right tip
    d.polygon([(402, cy - 28), (500, cy), (402, cy + 28), (424, cy)], fill=(252, 228, 128, 255))
    d.polygon([(418, cy - 16), (496, cy), (418, cy + 16), (434, cy)], fill=(255, 255, 240, 255))

    return im.resize((256, 96), Image.Resampling.LANCZOS)


def make_ice_spear():
    """向右飞行的玄冰晶矛（256x96，棱角折射高光 + 霜蓝拖尾）。"""
    W, H = 512, 192
    cy = H // 2
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.polygon([(14, cy), (340, cy - 40), (502, cy), (340, cy + 40)], fill=(48, 178, 255, 135))
    glow = glow.filter(ImageFilter.GaussianBlur(12))

    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    im = Image.alpha_composite(im, glow)
    d = ImageDraw.Draw(im)

    # Faceted outer ice crystal lance
    d.polygon([(56, cy), (210, cy - 24), (390, cy - 30), (502, cy), (390, cy + 30), (210, cy + 24)], fill=(64, 206, 255, 245))
    # Upper bright facet
    d.polygon([(94, cy), (242, cy - 18), (396, cy - 22), (498, cy)], fill=(176, 244, 255, 248))
    # Lower deep sapphire facet
    d.polygon([(94, cy), (498, cy), (396, cy + 22), (242, cy + 18)], fill=(34, 148, 238, 240))
    # Incandescent white crystalline spine
    d.polygon([(148, cy), (384, cy - 9), (498, cy), (384, cy + 9)], fill=(248, 254, 255, 255))
    # Ice crystal side spurs
    d.polygon([(268, cy - 22), (318, cy - 48), (336, cy - 24)], fill=(154, 236, 255, 235))
    d.polygon([(268, cy + 22), (318, cy + 48), (336, cy + 24)], fill=(120, 220, 255, 235))

    return im.resize((256, 96), Image.Resampling.LANCZOS)


def make_fire_orb():
    """向右疾驰的炽羽火狐陨星火弹（256x128，炽白金核 + 翻卷火焰尾流）。"""
    W, H = 256, 128
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    # Head centered at (196, 64), comet tail stretching left to x=16
    dx = (xx - 196.0) / 48.0
    dy = (yy - 64.0) / 44.0
    r_head = np.sqrt(dx * dx + dy * dy)

    # Tail envelope with wavy licking flame tongues (smooth fade into fireball head — zero hard seam!)
    u_tail = np.clip((200.0 - xx) / 184.0, 0.0, 1.0)
    head_blend = np.clip((206.0 - xx) / 26.0, 0.0, 1.0)
    wave = np.sin(xx * 0.11) * 7.0 * u_tail + np.cos(xx * 0.23) * 4.5 * u_tail
    tail_half_w = (36.0 * (1.0 - u_tail ** 0.72) + 5.0)
    tail_d = np.abs((yy - 64.0) - wave) / np.maximum(3.0, tail_half_w)
    tail_env = np.exp(-(tail_d ** 2.0)) * (1.0 - u_tail ** 1.35) * head_blend

    # Secondary twin flame licks
    lick1 = np.exp(-((((yy - 64.0) - (16.0 * u_tail + np.sin(xx * 0.16) * 5.0)) / 9.0) ** 2)) * (1.0 - u_tail) * head_blend * 0.65
    lick2 = np.exp(-((((yy - 64.0) + (16.0 * u_tail + np.cos(xx * 0.15) * 5.0)) / 9.0) ** 2)) * (1.0 - u_tail) * head_blend * 0.65

    head_glow = np.exp(-(r_head ** 2.2) * 1.15)
    head_core = np.exp(-(r_head ** 2.0) * 4.8)

    heat = np.clip(head_glow * 1.15 + tail_env * 0.92 + lick1 + lick2, 0, 1.4)
    c_red = np.array([0.92, 0.18, 0.05], np.float32)
    c_org = np.array([1.00, 0.50, 0.09], np.float32)
    c_gld = np.array([1.00, 0.88, 0.34], np.float32)
    c_wht = np.array([1.00, 0.99, 0.92], np.float32)

    k1 = np.clip(heat / 0.45, 0, 1)[..., None]
    k2 = np.clip((heat - 0.45) / 0.40, 0, 1)[..., None]
    k3 = np.clip((heat - 0.85) / 0.35 + head_core * 0.9, 0, 1)[..., None]
    col = c_red * (1 - k1) + c_org * k1
    col = col * (1 - k2) + c_gld * k2
    col = col * (1 - k3) + c_wht * k3
    alpha = np.clip(heat * 1.25, 0, 1)
    return Image.fromarray((np.clip(np.dstack([col, alpha]), 0, 1) * 255).astype(np.uint8))


def make_rock_spike():
    """破土而出的昆仑符文玄石地刺（256x320，底部锚点居中，内嵌炽亮金色地脉裂纹）。"""
    W, H = 512, 640
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)

    # Golden earth-energy halo at base
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((76, 512, 436, 624), fill=(255, 192, 72, 190))
    gd.polygon([(256, 36), (390, 564), (122, 564)], fill=(255, 186, 68, 90))
    glow = glow.filter(ImageFilter.GaussianBlur(18))
    im = Image.alpha_composite(im, glow)
    d = ImageDraw.Draw(im)

    # Left smaller flanking spike
    d.polygon([(82, 580), (146, 294), (218, 568)], fill=(96, 86, 68, 255), outline=(42, 34, 26, 255))
    d.polygon([(146, 294), (176, 566), (132, 574)], fill=(134, 122, 92, 255))
    # Right flanking spike
    d.polygon([(296, 568), (376, 316), (432, 580)], fill=(78, 70, 56, 255), outline=(42, 34, 26, 255))
    d.polygon([(376, 316), (366, 572), (318, 568)], fill=(116, 106, 82, 255))

    # Main towering central rock spire (faceted lit left / shaded right)
    main_poly = [(146, 592), (186, 246), (256, 26), (332, 232), (368, 592)]
    d.polygon(main_poly, fill=(102, 92, 74, 255), outline=(38, 30, 22, 255))
    # Bright sunlit left ridge
    d.polygon([(156, 586), (192, 250), (256, 36), (264, 588)], fill=(154, 144, 110, 255))
    # Emerald moss patches on stone shoulders (matches pet_earth mossy golem!)
    d.polygon([(178, 326), (214, 274), (242, 344), (192, 376)], fill=(114, 152, 78, 220))
    d.polygon([(288, 396), (326, 366), (342, 434), (298, 444)], fill=(96, 134, 68, 210))

    # Glowing amber-gold seismic rune cracks splitting up the center!
    crack_glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    cd = ImageDraw.Draw(crack_glow)
    crack_pts = [(256, 580), (244, 464), (268, 364), (248, 248), (258, 128), (256, 62)]
    cd.line(crack_pts, fill=(255, 198, 62, 255), width=16)
    cd.line([(268, 364), (312, 316)], fill=(255, 198, 62, 240), width=10)
    cd.line([(244, 464), (194, 424)], fill=(255, 198, 62, 240), width=10)
    crack_blur = crack_glow.filter(ImageFilter.GaussianBlur(8))
    im = Image.alpha_composite(im, crack_blur)
    d = ImageDraw.Draw(im)
    d.line(crack_pts, fill=(255, 246, 196, 255), width=6)
    d.line([(268, 364), (312, 316)], fill=(255, 242, 180, 255), width=4)
    d.line([(244, 464), (194, 424)], fill=(255, 242, 180, 255), width=4)

    return im.resize((256, 320), Image.Resampling.LANCZOS)


def make_earth_crack():
    """裂地金纹震荡地缝（512x180）。"""
    W, H = 512, 180
    im = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    glow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    paths = [
        [(24, 96), (110, 74), (196, 108), (288, 72), (382, 102), (488, 86)],
        [(196, 108), (236, 148), (308, 158)],
        [(288, 72), (326, 34), (398, 28)],
        [(110, 74), (146, 36)],
    ]
    for p in paths:
        gd.line(p, fill=(255, 172, 48, 230), width=18)
    im = Image.alpha_composite(im, glow.filter(ImageFilter.GaussianBlur(10)))
    d = ImageDraw.Draw(im)
    for p in paths:
        d.line(p, fill=(46, 28, 14, 235), width=9)
        d.line(p, fill=(255, 238, 160, 255), width=4)
    return im


def make_shield_dome():
    """仙侠青金半圆灵盾光罩（512x256）。"""
    W, H = 512, 256
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    ux = (xx - W * 0.5) / (W * 0.46)
    uy = (H - yy) / (H * 0.90)
    r = np.sqrt(ux * ux + uy * uy)
    inside = (r <= 1.0) & (uy >= 0.0)
    rim = np.exp(-((r - 0.94) / 0.055) ** 2) * inside
    body = np.clip((r ** 2.2) * 0.42 + 0.10, 0, 0.52) * inside
    # Hex/diamond shimmer pattern
    pat = (0.5 + 0.5 * np.sin(ux * 18.0) * np.sin(uy * 18.0)) * 0.20 * inside * (r > 0.35)
    c_cyan = np.array([0.36, 0.86, 1.00], np.float32)
    c_gold = np.array([1.00, 0.94, 0.72], np.float32)
    col = c_cyan[None, None, :] * (1 - rim[..., None]) + c_gold[None, None, :] * rim[..., None]
    alpha = np.clip(rim * 0.95 + body + pat, 0, 1) * np.clip(uy / 0.12, 0, 1)
    return Image.fromarray((np.clip(np.dstack([col, alpha]), 0, 1) * 255).astype(np.uint8))


def make_heal_lotus():
    """翠金灵莲治疗绽放（256x256）。"""
    S = 512
    cx, cy = S // 2, S // 2
    im = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    glow = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    gd = ImageDraw.Draw(glow)
    gd.ellipse((64, 64, S - 64, S - 64), fill=(96, 244, 152, 115))
    im = Image.alpha_composite(im, glow.filter(ImageFilter.GaussianBlur(24)))
    d = ImageDraw.Draw(im)
    for layer, rad, pw, col, rim in [
        (0, 212, 56, (82, 232, 146, 200), (226, 255, 224, 240)),
        (1, 152, 42, (162, 252, 186, 225), (255, 246, 198, 250)),
    ]:
        for k in range(8):
            ang = k * math.pi / 4.0 + layer * (math.pi / 8.0)
            ca, sa = math.cos(ang), math.sin(ang)
            tx, ty = -sa, ca
            pts = [
                (cx + ca * 26, cy + sa * 26),
                (cx + ca * (rad * 0.56) + tx * pw, cy + sa * (rad * 0.56) + ty * pw),
                (cx + ca * rad, cy + sa * rad),
                (cx + ca * (rad * 0.56) - tx * pw, cy + sa * (rad * 0.56) - ty * pw),
            ]
            d.polygon(pts, fill=col, outline=rim)
    d.ellipse((cx - 42, cy - 42, cx + 42, cy + 42), fill=(255, 248, 196, 250))
    return im.resize((256, 256), Image.Resampling.LANCZOS)


def main():
    FX_OUT.mkdir(parents=True, exist_ok=True)
    QA_DIR.mkdir(parents=True, exist_ok=True)
    items = [
        ("fx_vine_arrow", make_vine_arrow),
        ("fx_ice_spear", make_ice_spear),
        ("fx_fire_orb", make_fire_orb),
        ("fx_rock_spike", make_rock_spike),
        ("fx_earth_crack", make_earth_crack),
        ("fx_shield_dome", make_shield_dome),
        ("fx_heal_lotus", make_heal_lotus),
    ]
    built = {}
    for name, fn in items:
        im = fn()
        im.save(FX_OUT / f"{name}.png", optimize=True)
        built[name] = im
        print(f"wrote {name:18s} {im.size}")

    qa = Image.new("RGB", (1120, 620), (14, 20, 30))
    dr = ImageDraw.Draw(qa)
    layout = [
        ("fx_vine_arrow", (20, 24, 256, 96)),
        ("fx_ice_spear", (20, 146, 256, 96)),
        ("fx_fire_orb", (20, 268, 256, 128)),
        ("fx_earth_crack", (20, 422, 380, 134)),
        ("fx_rock_spike", (312, 24, 210, 262)),
        ("fx_heal_lotus", (548, 24, 230, 230)),
        ("fx_shield_dome", (548, 290, 440, 220)),
    ]
    for name, (x, y, w, h) in layout:
        im = built[name].resize((w, h), Image.Resampling.LANCZOS)
        qa.paste(im, (x, y), im)
        dr.rectangle((x, y, x + w, y + h), outline=(74, 96, 126), width=1)
        dr.text((x + 6, y + 4), name, fill=(252, 236, 184))
    qa.save(QA_DIR / "signature_vfx_qa.jpg", quality=92)
    print(f"wrote {QA_DIR / 'signature_vfx_qa.jpg'}")


if __name__ == "__main__":
    main()
