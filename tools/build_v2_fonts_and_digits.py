#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""v2.8.0 Q萌圆润四层免费商用字体（SIL OFL 1.1）+ 超级炸裂Q萌加粗战斗打击数字 & 连击印章图集生成器。

字体体系（全部 100% 免费可商用 SIL OFL 1.1，全仓扫描 0 缺字）：
  1. unity/Assets/Resources/Art/subpackages/pkg-shop/fonts/
       - NotoSansSC-Bold-Subset.ttf   <- 思源柔黑 Bold (ResourceHanRoundedCN-Bold, 按钮/正文/数值，圆润Q萌且小字超清，0缺字)
       - NotoSansSC-Med-Subset.ttf    <- 思源柔黑 Medium (ResourceHanRoundedCN-Medium, 说明正文，护眼柔和，0缺字)
       - QCute-Title-Subset.ttf       <- 站酷快乐体 (ZCOOL KuaiLe) + 思源柔黑 Heavy 无缝补齐数字与符号 (牌匾/标题/招式横幅/战斗胜利，Q萌灵动，0缺字)
  2. unity/Assets/Resources/Art/images/fx/dmg_num/
       - LilitaOne 超粗Q萌泡泡立体雕刻数字 + 3D厚投影 + 琉璃高光 + 爆裂外光晕
       - ResourceHanRoundedCN-Heavy 超粗圆润战斗印章 (暴击 / 克 / 暴击·克 / 总伤害 / 护盾 / 破防)
  3. unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/combo/
       - LilitaOne 超粗连击数字 (6档×10张) + ResourceHanRoundedCN-Heavy 爆裂连击/破竹/无双/神威/天玄/传说/神话印章
"""
from __future__ import annotations

import argparse
import tempfile
from pathlib import Path
from typing import Dict, Set, Tuple

import numpy as np
from fontTools.merge import Merger
from fontTools.subset import Options as SubsetOptions, Subsetter
from fontTools.ttLib import TTFont
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ROOT = Path(__file__).resolve().parent.parent
FONTS_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "subpackages" / "pkg-shop" / "fonts"
DMG_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "fx" / "dmg_num"
COMBO_DST = ROOT / "unity" / "Assets" / "Resources" / "Art" / "subpackages" / "pkg-battle" / "images" / "ui" / "battle" / "combo"
BATTLE_BG = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"
QA_OUT = ROOT / "tmp" / "fonts_and_digits_qa.jpg"

SRC_RHR_HEAVY = ROOT / "fonts_tmp" / "qcute" / "rhr" / "ResourceHanRoundedCN-Heavy.ttf"
SRC_RHR_BOLD = ROOT / "fonts_tmp" / "qcute" / "rhr" / "ResourceHanRoundedCN-Bold.ttf"
SRC_RHR_MED = ROOT / "fonts_tmp" / "qcute" / "rhr" / "ResourceHanRoundedCN-Medium.ttf"
SRC_ZCOOL_KUAILE = ROOT / "fonts_tmp" / "qcute" / "ZCOOLKuaiLe-Regular.ttf"
SRC_LILITA = ROOT.parent / "game_assets" / "code_2" / "fonts" / "LilitaOne-Regular.ttf"


def collect_project_chars() -> Set[int]:
    """扫描 xiaochu2 全仓 C# / JSON / publish_sdk + 全套标点 + GB2312 一级常用字，杜绝任何缺字豆腐块。"""
    chars: Set[str] = set()
    for cp in range(0x20, 0x7F):
        chars.add(chr(cp))
    extra = (
        "·—…×÷±≈≠≤≥✓★☆◆◇●○■□▲△▼▽←→↑↓"
        "，。、；：？！‘’“”（）【】《》「」『』〈〉〔〕—～·￥¥％＋－＝／"
        "零一二三四五六七八九十百千万亿第章节关波层星级阶品攻击生命回复防御暴击"
        "金木水火土心克制抵抗破防护盾眩晕中毒治疗总伤害连击破竹无双神威天玄传说神话"
        "仙庭灵宠召唤通天塔秘境珍宝阁编队图鉴排行签到日常设置体验版开发版正式版"
        "战斗胜利失利虽败犹荣恭喜获得首通奖励双倍领取下一关再打一次返回主页游戏圈"
    )
    chars.update(extra)

    scan_dirs = [
        ROOT / "unity" / "Assets" / "Scripts",
        ROOT / "unity" / "Assets" / "Resources" / "Data",
        ROOT / "unity" / "Assets" / "Tests",
        ROOT.parent / "publish_sdk" / "packages" / "sdk-unity" / "Runtime",
    ]
    for d in scan_dirs:
        if not d.exists():
            continue
        for p in d.rglob("*"):
            if p.suffix.lower() in (".cs", ".json", ".txt"):
                try:
                    chars.update(p.read_text(encoding="utf-8", errors="ignore"))
                except Exception:
                    pass

    for old_f in FONTS_DST.glob("*.ttf"):
        try:
            tf = TTFont(old_f)
            for cp in (tf.getBestCmap() or {}).keys():
                chars.add(chr(cp))
        except Exception:
            pass

    for b1 in range(0xB0, 0xC4):
        for b2 in range(0xA1, 0xFF):
            try:
                chars.add(bytes([b1, b2]).decode("gb2312"))
            except Exception:
                pass

    return {ord(c) for c in chars if ord(c) >= 0x20}


def subset_font(src: Path, dst: Path, unicodes: Set[int]) -> None:
    font = TTFont(src)
    opts = SubsetOptions()
    opts.layout_features = ["*"]
    opts.name_IDs = ["*"]
    opts.notdef_outline = True
    opts.recommended_glyphs = True
    subsetter = Subsetter(options=opts)
    subsetter.populate(unicodes=unicodes)
    subsetter.subset(font)
    dst.parent.mkdir(parents=True, exist_ok=True)
    font.save(dst)
    final_cmap = TTFont(dst).getBestCmap() or {}
    miss = [chr(cp) for cp in unicodes if cp not in final_cmap]
    print(f"[FONT] {dst.name:30s}  {dst.stat().st_size // 1024:4d} KB  glyphs={len(final_cmap)}  missing={len(miss)}")


def build_merged_qcute_title(dst: Path, unicodes: Set[int]) -> None:
    """构建 Q萌标题字体：主体用站酷快乐体（灵动Q萌汉字），ASCII数字0-9与缺失标点/符号直接注入思源柔黑Heavy字形，确保 0 缺字！"""
    import copy

    zc_tt = TTFont(SRC_ZCOOL_KUAILE)
    rhr_tt = TTFont(SRC_RHR_HEAVY)
    zc_cmap = set((zc_tt.getBestCmap() or {}).keys())
    rhr_cmap = rhr_tt.getBestCmap() or {}

    prefer_rhr = set(range(ord("0"), ord("9") + 1)) | {ord("+"), ord("-"), ord("%"), ord(","), ord("."), ord("/"), ord(":")}
    zc_keep = (unicodes & zc_cmap) - prefer_rhr
    rhr_keep = {cp for cp in (unicodes - zc_keep) if cp in rhr_cmap}

    opts1 = SubsetOptions()
    opts1.layout_features = []
    opts1.name_IDs = ["*"]
    opts1.notdef_outline = True
    opts1.hinting = False
    s1 = Subsetter(options=opts1)
    s1.populate(unicodes=zc_keep)
    s1.subset(zc_tt)

    # Subset RHR to only the glyphs we need to inject (flattening composites so single-glyph copy is self-contained)
    opts2 = SubsetOptions()
    opts2.layout_features = []
    opts2.name_IDs = ["*"]
    opts2.notdef_outline = True
    opts2.hinting = False
    s2 = Subsetter(options=opts2)
    s2.populate(unicodes=rhr_keep)
    s2.subset(rhr_tt)

    # Scale factor if unitsPerEm differs
    u_dst = zc_tt["head"].unitsPerEm
    u_src = rhr_tt["head"].unitsPerEm
    scale = float(u_dst) / float(u_src)

    dst_glyf = zc_tt["glyf"]
    src_glyf = rhr_tt["glyf"]
    dst_hmtx = zc_tt["hmtx"].metrics
    src_hmtx = rhr_tt["hmtx"].metrics
    dst_order = list(zc_tt.getGlyphOrder())
    existing_names = set(dst_order)

    def copy_glyph(src_gname: str) -> str:
        new_name = f"rhr_{src_gname}"
        if new_name in existing_names:
            return new_name
        g = copy.deepcopy(src_glyf[src_gname])
        if g.isComposite():
            for comp in g.components:
                comp.glyphName = copy_glyph(comp.glyphName)
                if abs(scale - 1.0) > 1e-4:
                    comp.x = int(round(comp.x * scale))
                    comp.y = int(round(comp.y * scale))
        elif g.numberOfContours > 0 and abs(scale - 1.0) > 1e-4:
            coords = g.coordinates
            for i in range(len(coords)):
                coords[i] = (int(round(coords[i][0] * scale)), int(round(coords[i][1] * scale)))
            g.recalcBounds(dst_glyf)
        dst_glyf[new_name] = g
        adv, lsb = src_hmtx[src_gname]
        dst_hmtx[new_name] = (int(round(adv * scale)), int(round(lsb * scale)))
        dst_order.append(new_name)
        existing_names.add(new_name)
        return new_name

    src_best = rhr_tt.getBestCmap() or {}
    injected_map: Dict[int, str] = {}
    for cp in sorted(rhr_keep):
        gn = src_best.get(cp)
        if gn:
            injected_map[cp] = copy_glyph(gn)

    zc_tt.setGlyphOrder(dst_order)
    for sub in zc_tt["cmap"].tables:
        if sub.isUnicode():
            for cp, gn in injected_map.items():
                sub.cmap[cp] = gn
    if "maxp" in zc_tt:
        zc_tt["maxp"].numGlyphs = len(dst_order)
    # Remove GSUB/GPOS/kern that may reference pruned glyphs
    for tbl in ("GSUB", "GPOS", "GDEF", "kern"):
        if tbl in zc_tt:
            del zc_tt[tbl]

    dst.parent.mkdir(parents=True, exist_ok=True)
    zc_tt.save(dst)

    final_cmap = TTFont(dst).getBestCmap() or {}
    miss = [chr(cp) for cp in unicodes if cp not in final_cmap]
    print(f"[FONT] {dst.name:30s}  {dst.stat().st_size // 1024:4d} KB  glyphs={len(final_cmap)}  missing={len(miss)} (ZCOOL={len(zc_keep)} + RHR={len(injected_map)})")


def circular_dilate(mask_arr: np.ndarray, radius_px: int) -> np.ndarray:
    """精确欧氏圆形膨胀（纯 numpy 向量化，彻底告别方形 MaxFilter 锯齿棱角，产出极致圆润 Q 萌肥边）。"""
    if radius_px <= 0:
        return mask_arr.copy()
    h, w = mask_arr.shape
    r = int(radius_px)
    # Build disk offsets (perimeter + interior sampled cleanly)
    yy, xx = np.mgrid[-r:r + 1, -r:r + 1]
    dist2 = xx * xx + yy * yy
    # Fast exact circular dilation by taking max over shifted views for perimeter+steps
    # Since r <= 24 on small glyph canvases (~220x260), direct disk offset max is super fast!
    padded = np.pad(mask_arr, r, mode="constant", constant_values=0.0)
    out = np.zeros_like(mask_arr)
    # Use full disk for small r<=10, or 2-pass exact disk for larger r
    disk_pts = np.argwhere(dist2 <= (r + 0.35) ** 2)
    for dy, dx in disk_pts:
        view = padded[dy:dy + h, dx:dx + w]
        np.maximum(out, view, out=out)
    return out


def render_qcute_explosive_glyph(
    text: str,
    font_path: Path,
    font_size: int,
    top_rgb: Tuple[int, int, int],
    mid_rgb: Tuple[int, int, int],
    bot_rgb: Tuple[int, int, int],
    stroke_rgb: Tuple[int, int, int],
    glow_rgb: Tuple[int, int, int],
    stroke_w: int = 8,
    plump_px: int = 2,
    extrude_px: int = 8,
    glow_alpha: float = 0.68,
    fixed_canvas: Tuple[int, int] | None = None,
    preserve_baseline_size: int | None = None,
    inner_rim_rgb: Tuple[int, int, int] | None = None,
) -> Image.Image:
    """2x 超采样 Q萌超粗立体泡泡雕刻字：圆角肥润字芯 + 糖果琉璃高光 + 双层亮金内衬 + 超厚圆墨描边 + 3D厚实投影 + 炸裂外光晕。"""
    ss = 2
    font = ImageFont.truetype(str(font_path), font_size * ss)
    sw = stroke_w * ss
    plump = plump_px * ss
    ext_d = extrude_px * ss
    pad = sw * 2 + plump + ext_d + 24 * ss

    tmp = Image.new("RGBA", (1, 1), (0, 0, 0, 0))
    ref_bb = ImageDraw.Draw(tmp).textbbox((0, 0), "8", font=font) if preserve_baseline_size else None
    bb = ImageDraw.Draw(tmp).textbbox((0, 0), text, font=font)
    tw = max(1, bb[2] - bb[0])
    if ref_bb is not None:
        top_ref = min(ref_bb[1], bb[1])
        bot_ref = max(ref_bb[3], bb[3])
        th = max(1, bot_ref - top_ref)
        w, h = tw + pad * 2, th + pad * 2
        ox, oy = pad - bb[0], pad - top_ref
    else:
        th = max(1, bb[3] - bb[1])
        w, h = tw + pad * 2, th + pad * 2
        ox, oy = pad - bb[0], pad - bb[1]

    # 1. Raw crisp glyph mask + Q-cute circular plumpness boost
    raw_mask = Image.new("L", (w, h), 0)
    ImageDraw.Draw(raw_mask).text((ox, oy), text, font=font, fill=255)
    core_arr = np.asarray(raw_mask, np.float32) / 255.0
    if plump > 0:
        core_arr = circular_dilate(core_arr, plump)
    core_mask = Image.fromarray(np.clip(core_arr * 255.0, 0, 255).astype(np.uint8))

    # 2. Ultra-round thick ink contour via true circular dilation
    outer_arr = circular_dilate(core_arr, sw)
    outer_mask = Image.fromarray(np.clip(outer_arr * 255.0, 0, 255).astype(np.uint8))
    # Tiny AA smooth pass
    outer_mask = outer_mask.filter(ImageFilter.GaussianBlur(0.75)).point(
        lambda p: 255 if p >= 120 else int(p * 255 / 120)
    )

    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))

    # 3. Explosive outer radial energy halo
    if glow_alpha > 0.01:
        g_mask = outer_mask.filter(ImageFilter.GaussianBlur(11 * ss))
        g_layer = Image.new("RGBA", (w, h), (*glow_rgb, 0))
        g_arr = np.clip(np.asarray(g_mask, np.float32) * glow_alpha, 0, 255).astype(np.uint8)
        g_layer.putalpha(Image.fromarray(g_arr))
        canvas = Image.alpha_composite(canvas, g_layer)

    # 4. Chunky 3D solid comic extrusion (layered steps for seamless thick 3D body!)
    sh_col = (
        max(0, int(stroke_rgb[0] * 0.45)),
        max(0, int(stroke_rgb[1] * 0.45)),
        max(0, int(stroke_rgb[2] * 0.45)),
    )
    steps = max(2, ext_d // 2)
    for k in range(steps, 0, -1):
        dy = int(round(ext_d * k / steps))
        dx = int(round(ext_d * 0.16 * k / steps))
        layer = Image.new("RGBA", (w, h), (*sh_col, 255))
        layer.putalpha(outer_mask.point(lambda p: int(p * 0.96)))
        canvas.alpha_composite(layer, (dx, dy))

    # 5. Main ultra-thick dark chocolate/obsidian Q-cute ink border
    st_layer = Image.new("RGBA", (w, h), (*stroke_rgb, 255))
    st_layer.putalpha(outer_mask)
    canvas = Image.alpha_composite(canvas, st_layer)

    # 6. Optional luminous inner rim ring (adds extra explosive readability on crit/total/combo!)
    if inner_rim_rgb is not None:
        rim_arr = circular_dilate(core_arr, max(2, int(sw * 0.34)))
        rim_mask = Image.fromarray(np.clip(rim_arr * 255.0, 0, 255).astype(np.uint8))
        rim_layer = Image.new("RGBA", (w, h), (*inner_rim_rgb, 255))
        rim_layer.putalpha(rim_mask)
        canvas = Image.alpha_composite(canvas, rim_layer)

    # 7. Juicy 3-stop candy-enamel gradient + bubbly top glossy highlight band
    grad = np.zeros((h, w, 4), np.uint8)
    y0 = max(0, pad - plump)
    y1 = min(h - 1, pad + th + plump)
    span = max(1, y1 - y0)
    ys = np.arange(h, dtype=np.float32)
    t = np.clip((ys - y0) / span, 0.0, 1.0)
    for y in range(h):
        ty = float(t[y])
        if ty < 0.48:
            u = ty / 0.48
            col = [int(top_rgb[c] * (1 - u) + mid_rgb[c] * u) for c in range(3)]
        else:
            u = (ty - 0.48) / 0.52
            col = [int(mid_rgb[c] * (1 - u) + bot_rgb[c] * u) for c in range(3)]
        # Juicy curved bubble gloss on upper crest
        if 0.08 <= ty <= 0.28:
            gloss = 1.0 - abs(ty - 0.17) / 0.12
            gloss = max(0.0, min(1.0, gloss)) * 0.48
            col = [min(255, int(col[c] * (1.0 - gloss) + 255 * gloss)) for c in range(3)]
        # Subtle warm bounce light along lower rim
        elif 0.80 <= ty <= 0.94:
            col = [min(255, int(col[c] * 1.12 + 12)) for c in range(3)]
        grad[y, :, :3] = col
        grad[y, :, 3] = 255

    fill_im = Image.fromarray(grad)
    fill_im.putalpha(core_mask)
    canvas = Image.alpha_composite(canvas, fill_im)

    # Crisp white top micro-edge lip inside the letter top
    top_hi = Image.new("RGBA", (w, h), (255, 255, 250, 0))
    # Subtract shifted core from core to get top 2px inner crescent
    shifted_down = np.zeros_like(core_arr)
    shifted_down[3:, :] = core_arr[:-3, :]
    lip = np.clip((core_arr - shifted_down) * 0.85, 0.0, 1.0)
    top_hi.putalpha(Image.fromarray((lip * 255.0).astype(np.uint8)))
    canvas = Image.alpha_composite(canvas, top_hi)

    # Downsample 2x -> 1x with LANCZOS for razor anti-aliased perfection
    out = canvas.resize((w // ss, h // ss), Image.Resampling.LANCZOS)

    # Tight trim
    arr = np.asarray(out)
    ys_nz, xs_nz = np.where(arr[:, :, 3] > 6)
    if len(xs_nz) > 0:
        x0 = max(0, int(xs_nz.min()) - 3)
        x1 = min(out.width, int(xs_nz.max()) + 4)
        if preserve_baseline_size is not None:
            y0 = max(0, (pad - sw - plump - 10 * ss) // ss)
            y1 = min(out.height, (pad + th + sw + plump + ext_d + 12 * ss) // ss)
        else:
            y0 = max(0, int(ys_nz.min()) - 4)
            y1 = min(out.height, int(ys_nz.max()) + 5)
        out = out.crop((x0, y0, x1, y1))

    if fixed_canvas is not None:
        fw, fh = fixed_canvas
        sc = min((fw - 10) / max(1, out.width), (fh - 10) / max(1, out.height))
        if sc < 1.0:
            out = out.resize((max(4, int(out.width * sc)), max(4, int(out.height * sc))), Image.Resampling.LANCZOS)
        framed = Image.new("RGBA", (fw, fh), (0, 0, 0, 0))
        framed.alpha_composite(out, ((fw - out.width) // 2, (fh - out.height) // 2))
        return framed
    return out


def main() -> None:
    parser = argparse.ArgumentParser(description="Rebuild Unity UI subset fonts and optional combat digits/combo sprites.")
    parser.add_argument("--fonts-only", action="store_true", help="Only rebuild the 3 UI subset TTF fonts in unity/Assets/Resources/Art/.../fonts/")
    args = parser.parse_args()

    print("=== [1/3] Subsetting Q-Cute Commercial OFL Fonts (0 missing glyphs) ===")
    unicodes = collect_project_chars()
    print(f"Collected {len(unicodes)} unique codepoints across xiaochu2 + publish_sdk + GB2312")
    subset_font(SRC_RHR_BOLD, FONTS_DST / "NotoSansSC-Bold-Subset.ttf", unicodes)
    subset_font(SRC_RHR_MED, FONTS_DST / "NotoSansSC-Med-Subset.ttf", unicodes)
    build_merged_qcute_title(FONTS_DST / "QCute-Title-Subset.ttf", unicodes)
    if args.fonts_only:
        print("=== Done (--fonts-only) ===")
        return

    print("\n=== [2/3] Baking CRISP Q-Cute Combat Numerals & Badges (Zero-Blur, Wide-Open Counters) ===")
    DMG_DST.mkdir(parents=True, exist_ok=True)
    # Palette: (top, mid, bot, stroke, glow, inner_rim)
    # 严禁对数字和汉字做 plump 粗胀或过厚内衬，确保 0/6/8/9 内孔与「总伤害」笔画 100% 清晰锐利不糊！
    dmg_styles: Dict[str, Tuple] = {
        "metal": ((255, 255, 236), (255, 218, 86),  (222, 138, 22), (44, 24, 6),  (255, 218, 72),  None),
        "wood":  ((236, 255, 238), (94, 244, 146),  (20, 174, 92),  (8, 42, 22),  (72, 245, 138),  None),
        "water": ((236, 254, 255), (96, 218, 255),  (28, 126, 236), (10, 26, 66), (76, 206, 255),  None),
        "fire":  ((255, 248, 198), (255, 130, 48),  (224, 34, 28),  (58, 10, 12), (255, 102, 38),  None),
        "earth": ((255, 248, 212), (244, 178, 74),  (186, 98, 26),  (48, 22, 8),  (248, 170, 62),  None),
        "crit":  ((255, 255, 246), (255, 224, 72),  (248, 92, 22),  (58, 10, 8),  (255, 196, 52),  None),
        "heal":  ((238, 255, 244), (108, 248, 166), (18, 182, 106), (8, 44, 28),  (68, 248, 154),  None),
        "enemy": ((255, 236, 234), (255, 86, 86),   (194, 16, 30),  (48, 6, 12),  (255, 60, 72),   None),
        "total": ((255, 255, 248), (255, 226, 86),  (240, 122, 20), (48, 16, 6),  (255, 206, 58),  None),
    }

    glyph_map = [(str(d), str(d)) for d in range(10)] + [(",", "comma")]
    for style, (top, mid, bot, st, gl, rim) in dmg_styles.items():
        extras = []
        if style == "crit":
            extras = [("!", "bang")]
        elif style == "heal":
            extras = [("+", "plus")]
        elif style == "enemy":
            extras = [("-", "minus")]
        is_hero = style in ("crit", "total")
        fsize = 104 if is_hero else 92
        sw = 5 if is_hero else 4
        plump = 0
        ext_d = 5 if is_hero else 4
        g_alpha = 0.42 if is_hero else 0.32
        for ch, tag in glyph_map + extras:
            im = render_qcute_explosive_glyph(
                ch, SRC_LILITA, fsize, top, mid, bot, st, gl,
                stroke_w=sw, plump_px=plump, extrude_px=ext_d,
                glow_alpha=g_alpha, preserve_baseline_size=fsize,
                inner_rim_rgb=rim,
            )
            im.save(DMG_DST / f"dmg_{style}_{tag}.png", optimize=True)
    print(f"[DMG] Wrote 9 CRISP Q-cute numeral palettes into {DMG_DST}")

    badges = [
        ("badge_crit",         "暴击!",   52, ((255, 255, 236), (255, 218, 72),  (246, 92, 22),  (58, 12, 8),  (255, 198, 54),  None)),
        ("badge_counter",      "克制!",   50, ((255, 255, 232), (255, 222, 74),  (228, 132, 20), (52, 18, 6),  (255, 206, 58),  None)),
        ("badge_crit_counter", "暴击·克!", 48, ((255, 255, 238), (255, 220, 74),  (246, 88, 22),  (58, 10, 8),  (255, 198, 56),  None)),
        ("badge_total",        "总伤害",  54, ((248, 255, 250), (156, 248, 216), (42, 192, 152), (10, 36, 40), (74, 244, 204),  None)),
        ("badge_shield",       "护盾",    48, ((238, 254, 255), (132, 226, 255), (46, 148, 242), (12, 30, 68), (104, 216, 255), None)),
        ("badge_break",        "破防!",   50, ((255, 246, 226), (255, 162, 74),  (228, 56, 30),  (58, 12, 10), (255, 122, 52),  None)),
    ]
    for bname, btxt, bsz, (top, mid, bot, st, gl, rim) in badges:
        im = render_qcute_explosive_glyph(
            btxt, SRC_RHR_BOLD, bsz, top, mid, bot, st, gl,
            stroke_w=4, plump_px=0, extrude_px=4, glow_alpha=0.38, inner_rim_rgb=rim,
        )
        im.save(DMG_DST / f"{bname}.png", optimize=True)
    print(f"[DMG] Wrote {len(badges)} CRISP Q-cute callout badges")

    print("\n=== [3/3] Baking ULTRA-EXPLOSIVE Q-Cute Combo Digits, Labels & Milestones ===")
    COMBO_DST.mkdir(parents=True, exist_ok=True)
    combo_tiers: Dict[str, Tuple] = {
        "gold":   ((255, 255, 238), (255, 222, 82),  (228, 124, 20), (34, 22, 12), (255, 216, 76),  (255, 252, 224)),
        "ice":    ((240, 255, 255), (110, 228, 255), (32, 136, 242), (12, 28, 62), (88, 222, 255),  (235, 252, 255)),
        "amber":  ((255, 252, 220), (255, 180, 54),  (238, 78, 18),  (58, 14, 8),  (255, 158, 46),  (255, 246, 205)),
        "blood":  ((255, 244, 238), (255, 92, 74),   (208, 16, 36),  (56, 6, 16),  (255, 64, 78),   (255, 232, 226)),
        "violet": ((252, 244, 255), (206, 130, 255), (126, 46, 232), (36, 12, 68), (188, 108, 255), (246, 232, 255)),
        "mythic": ((255, 255, 248), (138, 252, 222), (255, 192, 54), (16, 34, 42), (104, 252, 218), (255, 254, 235)),
    }
    for tier, (top, mid, bot, st, gl, rim) in combo_tiers.items():
        for d in range(10):
            im = render_qcute_explosive_glyph(
                str(d), SRC_LILITA, 166, top, mid, bot, st, gl,
                stroke_w=10, plump_px=3, extrude_px=10, glow_alpha=0.72,
                fixed_canvas=(188, 218), inner_rim_rgb=rim,
            )
            im.save(COMBO_DST / f"combo_digit_{tier}_{d}.png", optimize=True)
        lbl = render_qcute_explosive_glyph(
            "连击", SRC_RHR_HEAVY, 118, top, mid, bot, st, gl,
            stroke_w=8, plump_px=2, extrude_px=8, glow_alpha=0.66,
            fixed_canvas=(367, 225), inner_rim_rgb=rim,
        )
        lbl.save(COMBO_DST / f"combo_label_{tier}.png", optimize=True)

    milestones = [
        ("combo_ms_break",     "破竹!", (310, 299), combo_tiers["gold"]),
        ("combo_ms_wushuang",  "无双!", (400, 240), combo_tiers["ice"]),
        ("combo_ms_shenwei",   "神威!", (400, 248), combo_tiers["amber"]),
        ("combo_ms_tianxuan",  "天玄!", (400, 248), combo_tiers["blood"]),
        ("combo_ms_chuanshuo", "传说!", (400, 248), combo_tiers["violet"]),
        ("combo_ms_shenhua",   "神话!", (400, 250), combo_tiers["mythic"]),
    ]
    for mname, mtxt, msz, (top, mid, bot, st, gl, rim) in milestones:
        im = render_qcute_explosive_glyph(
            mtxt, SRC_RHR_HEAVY, 130, top, mid, bot, st, gl,
            stroke_w=8, plump_px=2, extrude_px=8, glow_alpha=0.76,
            fixed_canvas=msz, inner_rim_rgb=rim,
        )
        im.save(COMBO_DST / f"{mname}.png", optimize=True)
    print(f"[COMBO] Replaced 72 ULTRA-EXPLOSIVE Q-cute combo sprites in {COMBO_DST}")

    # Visual QA Contact Sheet over bright sunlit battle floor
    QA_OUT.parent.mkdir(parents=True, exist_ok=True)
    bg = Image.open(BATTLE_BG).convert("RGB").crop((100, 320, 1100, 860)).resize((1260, 680), Image.Resampling.LANCZOS).convert("RGBA")
    y = 22
    for idx, (st, sample) in enumerate([
        ("metal", "1,420"), ("wood", "2,850"), ("water", "3,190"),
        ("fire", "4,680"), ("earth", "1,950"), ("crit", "9,840!"),
        ("heal", "+1,240"), ("enemy", "-860"), ("total", "28,650"),
    ]):
        r, c = idx // 3, idx % 3
        cx, cy = 36 + c * 405, y + r * 155
        for ch in sample:
            tag = {",": "comma", "!": "bang", "+": "plus", "-": "minus"}.get(ch, ch)
            g = Image.open(DMG_DST / f"dmg_{st}_{tag}.png").convert("RGBA")
            sc = 0.68
            gr = g.resize((int(g.width * sc), int(g.height * sc)), Image.Resampling.LANCZOS)
            bg.alpha_composite(gr, (cx, cy))
            cx += max(12, gr.width - 14)
        if st == "crit":
            bd = Image.open(DMG_DST / "badge_crit_counter.png").convert("RGBA")
            bdr = bd.resize((int(bd.width * 0.68), int(bd.height * 0.68)), Image.Resampling.LANCZOS)
            bg.alpha_composite(bdr, (cx + 2, cy + 8))

    for idx, tier in enumerate(["gold", "ice", "amber", "blood", "violet", "mythic"]):
        ox = 22 + idx * 204
        d8 = Image.open(COMBO_DST / f"combo_digit_{tier}_8.png").convert("RGBA").resize((92, 108), Image.Resampling.LANCZOS)
        lb = Image.open(COMBO_DST / f"combo_label_{tier}.png").convert("RGBA").resize((114, 70), Image.Resampling.LANCZOS)
        bg.alpha_composite(d8, (ox, 506))
        bg.alpha_composite(lb, (ox + 76, 534))

    bg.convert("RGB").save(QA_OUT, quality=93)
    print(f"[QA] Saved Q-cute explosive digits & combo QA sheet -> {QA_OUT}")


if __name__ == "__main__":
    main()
