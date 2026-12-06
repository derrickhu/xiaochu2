#!/usr/bin/env python3
"""生成《灵宠消消塔》Style A 新国风仙侠「青玉鎏金 × 宣白玉瓷」旗舰全屏排行榜 4x 超采样 UI 皮肤套件。

输出目录：unity/Assets/Resources/Art/images/ui/rank/
- rank_podium_1.png   (368x248) 冠军朱砂赤金飞檐台
- rank_podium_2.png   (320x208) 亚军青玉银辉雕纹台
- rank_podium_3.png   (320x194) 季军古铜琥珀雕纹台
- rank_medal_1.png    (96x96)   冠军展翼鎏金圆章
- rank_medal_2.png    (88x88)   亚军展翼青银圆章
- rank_medal_3.png    (88x88)   季军展翼古铜圆章
- rank_arch.png       (1080x112) 深墨青玉微拱鎏金顶檐（上方透明承托高台，下方 100% 实心 #132A33 无缝衔接列表仓体 + 中央碧玉菱星金扣）
- rank_well.png       (256x256, 9-slice) 深墨青玉内凹圆角槽底 (#0B1A20)
- rank_row.png        (256x144, 9-slice) 温润宣白玉瓷榜卡 (#F7F3E8)
- rank_row_me.png     (256x152, 9-slice) 暖琥珀香槟金「我」专属吸底横幅卡
- rank_scroll_hdr.png (560x116) 深墨青玉鎏金双折耳卷轴标题横幅（两端嵌碧玉菱星扣）
- rank_badge_1..4.png (260x68, 9-slice) 4 阶国风荣耀称号底牌（赤金/紫晶/碧玉/翠竹）
- rank_av_gold.png    (128x128) 鎏金双环圆形头像框
- rank_av_jade.png    (128x128) 青玉碧金圆形头像框
- rank_like_btn.png   (96x96)   立体鎏金朱红点赞玉心章
- rank_like_done.png  (96x96)   已点赞淡金玉心章
- rank_tab_on.png     (168x104) 底栏选中暖金碧玉托座
- rank_tab_off.png    (168x104) 底栏未选深青玉托座
- rank_back_btn.png   (112x112) 深墨青玉鎏金圆形返回钮
"""
import math
import os
import shutil
import numpy as np
from PIL import Image

REPO = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(REPO, "unity/Assets/Resources/Art/images/ui/rank")
RAW_BG = "/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/rank_hall_bg_raw_v2_1796530217561.jpg"
SS = 4


def rgb(h: str) -> np.ndarray:
    return np.array([int(h[i:i + 2], 16) for i in (0, 2, 4)], dtype=np.float32)


def sdf_rrect(x, y, cx, cy, hw, hh, r):
    dx = np.abs(x - cx) - (hw - r)
    dy = np.abs(y - cy) - (hh - r)
    outside = np.hypot(np.maximum(dx, 0.0), np.maximum(dy, 0.0))
    inside = np.minimum(np.maximum(dx, dy), 0.0)
    return outside + inside - r


def sdf_trapezoid(x, y, cx, y0, y1, hw0, hw1, r):
    h = max(1.0, y1 - y0)
    t = np.clip((y - y0) / h, 0.0, 1.0)
    hw = hw0 + (hw1 - hw0) * t
    dx = np.abs(x - cx) - (hw - r)
    dy = np.maximum(y0 + r - y, y - (y1 - r))
    outside = np.hypot(np.maximum(dx, 0.0), np.maximum(dy, 0.0))
    inside = np.minimum(np.maximum(dx, dy), 0.0)
    return outside + inside - r


def blend(dst, col, mask):
    m = np.clip(mask, 0.0, 1.0)[:, :, None]
    return dst * (1.0 - m) + col * m


def save_rgba(col, alpha, bw, bh, name):
    out = np.zeros((bh * SS, bw * SS, 4), dtype=np.uint8)
    out[:, :, :3] = np.clip(np.round(col), 0, 255).astype(np.uint8)
    out[:, :, 3] = np.clip(np.round(np.clip(alpha, 0.0, 1.0) * 255.0), 0, 255).astype(np.uint8)
    im = Image.fromarray(out).resize((bw, bh), Image.Resampling.LANCZOS)
    im.save(os.path.join(OUT, name), optimize=True)
    print(f"wrote {name:22s} {im.size[0]}x{im.size[1]}")


def make_podium(tier: int):
    if tier == 1:
        bw, bh = 368, 248
        c_stroke = rgb("3A1812")
        c_top_hi, c_top_face, c_top_lip = rgb("FFF7C2"), rgb("F2BC48"), rgb("B57618")
        c_deck = rgb("FFE89E")
        c_body_top, c_body_bot = rgb("C8464A"), rgb("8F242C")
        c_frame_outer, c_frame_in = rgb("F5C860"), rgb("6A1820")
        c_plaque_top, c_plaque_bot = rgb("B83A40"), rgb("831E26")
        c_stud = rgb("FFF4BC")
    elif tier == 2:
        bw, bh = 320, 208
        c_stroke = rgb("0F262E")
        c_top_hi, c_top_face, c_top_lip = rgb("EEFFF9"), rgb("7AC7BC"), rgb("3A7C76")
        c_deck = rgb("CEF2EA")
        c_body_top, c_body_bot = rgb("2E7574"), rgb("1D4E52")
        c_frame_outer, c_frame_in = rgb("B4EAE0"), rgb("133438")
        c_plaque_top, c_plaque_bot = rgb("266568"), rgb("174448")
        c_stud = rgb("E8FFF8")
    else:
        bw, bh = 320, 194
        c_stroke = rgb("2B1A0E")
        c_top_hi, c_top_face, c_top_lip = rgb("FFEFDA"), rgb("DBA06C"), rgb("8F562E")
        c_deck = rgb("F6D2AA")
        c_body_top, c_body_bot = rgb("AD6F46"), rgb("7D4728")
        c_frame_outer, c_frame_in = rgb("ECC092"), rgb("542D18")
        c_plaque_top, c_plaque_bot = rgb("9E613C"), rgb("713E22")
        c_stud = rgb("FFEEE0")

    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx = (w - 1) * 0.5

    deck_y0, deck_y1 = 8 * SS, 36 * SS
    cap_y0, cap_y1 = 28 * SS, 52 * SS
    body_y0, body_y1 = 46 * SS, (bh - 2) * SS

    hw_deck0 = (bw * 0.415) * SS
    hw_deck1 = (bw * 0.478) * SS
    hw_cap = (bw * 0.482) * SS
    hw_body0 = (bw * 0.448) * SS
    hw_body1 = (bw * 0.456) * SS

    d_deck = sdf_trapezoid(x, y, cx, deck_y0, deck_y1, hw_deck0, hw_deck1, 6 * SS)
    d_cap = sdf_rrect(x, y, cx, (cap_y0 + cap_y1) * 0.5, hw_cap, (cap_y1 - cap_y0) * 0.5, 6.5 * SS)
    d_body = sdf_trapezoid(x, y, cx, body_y0, body_y1, hw_body0, hw_body1, 6 * SS)

    d_all = np.minimum(np.minimum(d_deck, d_cap), d_body)
    alpha = np.clip(0.5 - d_all, 0.0, 1.0)
    col = np.broadcast_to(c_stroke, (h, w, 3)).copy()
    st = 2.6 * SS

    m_body = np.clip(0.5 - (d_body + st), 0.0, 1.0)
    t_body = np.clip((y - body_y0) / max(1.0, body_y1 - body_y0), 0.0, 1.0)
    body_grad = c_body_top[None, None, :] * (1.0 - t_body[:, :, None]) + c_body_bot[None, None, :] * t_body[:, :, None]
    side_shade = np.clip((np.abs(x - cx) - (hw_body0 - 20 * SS)) / (18 * SS), 0.0, 1.0) * 0.22
    body_grad = body_grad * (1.0 - side_shade[:, :, None])
    eave_sh = np.clip(1.0 - (y - cap_y1) / (11 * SS), 0.0, 1.0) * 0.30
    body_grad = body_grad * (1.0 - eave_sh[:, :, None])
    col = blend(col, body_grad, m_body)

    pw = hw_body0 - 18 * SS
    py0, py1 = body_y0 + 14 * SS, body_y1 - 8 * SS
    pcy, phh = (py0 + py1) * 0.5, (py1 - py0) * 0.5
    d_fr_out = sdf_rrect(x, y, cx, pcy, pw, phh, 8 * SS)
    d_fr_mid = sdf_rrect(x, y, cx, pcy, pw - 2.8 * SS, phh - 2.8 * SS, 6.5 * SS)
    d_fr_in = sdf_rrect(x, y, cx, pcy, pw - 5.4 * SS, phh - 5.4 * SS, 5.0 * SS)
    col = blend(col, c_frame_in[None, None, :], np.clip(0.5 - d_fr_out, 0.0, 1.0) * m_body)
    col = blend(col, c_frame_outer[None, None, :], np.clip(0.5 - d_fr_mid, 0.0, 1.0) * m_body)
    tp = np.clip((y - py0) / max(1.0, py1 - py0), 0.0, 1.0)
    plaque_col = c_plaque_top[None, None, :] * (1.0 - tp[:, :, None]) + c_plaque_bot[None, None, :] * tp[:, :, None]
    glow = np.exp(-(((x - cx) / (pw * 0.85)) ** 2 + ((y - (py0 + 34 * SS)) / (phh * 0.9)) ** 2)) * 0.16
    plaque_col = np.clip(plaque_col + 255.0 * glow[:, :, None], 0.0, 255.0)
    col = blend(col, plaque_col, np.clip(0.5 - d_fr_in, 0.0, 1.0) * m_body)

    for sx in (-1, 1):
        for sy in (-1, 1):
            rx = cx + sx * (pw - 10 * SS)
            ry = pcy + sy * (phh - 10 * SS)
            dr = np.hypot(x - rx, y - ry) - 2.8 * SS
            col = blend(col, c_stud[None, None, :], np.clip(0.5 - dr, 0.0, 1.0) * m_body)

    m_deck = np.clip(0.5 - (d_deck + st), 0.0, 1.0)
    td = np.clip((y - deck_y0) / max(1.0, deck_y1 - deck_y0), 0.0, 1.0)
    deck_col = (c_top_hi * 0.95)[None, None, :] * (1.0 - td[:, :, None]) + c_deck[None, None, :] * td[:, :, None]
    col = blend(col, deck_col, m_deck)

    m_cap_out = np.clip(0.5 - d_cap, 0.0, 1.0)
    col = blend(col, c_stroke[None, None, :], m_cap_out * (1.0 - np.clip(0.5 - (d_cap + st), 0.0, 1.0)))
    m_cap = np.clip(0.5 - (d_cap + st), 0.0, 1.0)
    tc = np.clip((y - cap_y0) / max(1.0, cap_y1 - cap_y0), 0.0, 1.0)
    cap_col = np.where(tc[:, :, None] > 0.70, c_top_lip[None, None, :],
                       c_top_hi[None, None, :] * (1.0 - tc[:, :, None] * 0.85) + c_top_face[None, None, :] * (tc[:, :, None] * 0.85))
    hi_line = np.exp(-((y - (cap_y0 + 3.8 * SS)) / (1.6 * SS)) ** 2) * 0.65
    cap_col = np.clip(cap_col + 255.0 * hi_line[:, :, None], 0.0, 255.0)
    col = blend(col, cap_col, m_cap)

    save_rgba(col, alpha, bw, bh, f"rank_podium_{tier}.png")


def make_medal(tier: int):
    bw = bh = 96 if tier == 1 else 88
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.52

    if tier == 1:
        c_str = rgb("3A2006")
        c_wing_hi, c_wing_lo = rgb("FFF6B2"), rgb("D48B16")
        c_rim_hi, c_rim_lo = rgb("FFF8C2"), rgb("C87E10")
        c_core_top, c_core_bot = rgb("F7B424"), rgb("B56408")
    elif tier == 2:
        c_str = rgb("0F282E")
        c_wing_hi, c_wing_lo = rgb("F0FFFB"), rgb("5FB3A8")
        c_rim_hi, c_rim_lo = rgb("FFFFFF"), rgb("5EAFA4")
        c_core_top, c_core_bot = rgb("5CC0B4"), rgb("266E6C")
    else:
        c_str = rgb("2E180A")
        c_wing_hi, c_wing_lo = rgb("FFECDA"), rgb("B66D3C")
        c_rim_hi, c_rim_lo = rgb("FFF2E0"), rgb("AD6434")
        c_core_top, c_core_bot = rgb("D08652"), rgb("844622")

    d_wings = np.full((h, w), 1e9, dtype=np.float32)
    R = bw * 0.30 * SS
    for side in (-1.0, 1.0):
        for ang_deg, ox, oy, rx, ry in [
            (-26, 0.34, 0.08, 0.14, 0.062),
            (4, 0.37, -0.05, 0.155, 0.065),
            (32, 0.33, -0.18, 0.145, 0.060),
        ]:
            px = cx + side * bw * ox * SS
            py = cy + bh * oy * SS
            rad = math.radians(ang_deg * side)
            ca, sa = math.cos(rad), math.sin(rad)
            ux = (x - px) * ca + (y - py) * sa
            uy = -(x - px) * sa + (y - py) * ca
            de = (np.hypot(ux / (bw * rx * SS), uy / (bh * ry * SS)) - 1.0) * min(bw * rx, bh * ry) * SS
            d_wings = np.minimum(d_wings, de)

    d_disc = np.hypot(x - cx, y - cy) - R
    d_all = np.minimum(d_wings, d_disc)

    d_sh = np.roll(d_all, 3 * SS, axis=0)
    d_sh[:3 * SS, :] = 1e9
    sh_a = np.clip(0.5 - d_sh, 0.0, 1.0) * 0.34
    a_main = np.clip(0.5 - d_all, 0.0, 1.0)
    alpha = np.maximum(a_main, sh_a)

    yn = np.clip(y / h, 0.0, 1.0)
    st = 2.6 * SS
    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_main)
    wing_col = c_wing_hi[None, None, :] * (1.0 - yn[:, :, None]) + c_wing_lo[None, None, :] * yn[:, :, None]
    col = blend(col, wing_col, np.clip(0.5 - (d_wings + st), 0.0, 1.0))
    col = blend(col, c_str[None, None, :], np.clip(0.5 - d_disc, 0.0, 1.0))
    rim_col = c_rim_hi[None, None, :] * (1.0 - yn[:, :, None] * 0.9) + c_rim_lo[None, None, :] * (yn[:, :, None] * 0.9)
    col = blend(col, rim_col, np.clip(0.5 - (d_disc + st), 0.0, 1.0))
    col = blend(col, c_str[None, None, :] * 0.85, np.clip(0.5 - (d_disc + 7.2 * SS), 0.0, 1.0))
    core_col = c_core_top[None, None, :] * (1.0 - yn[:, :, None]) + c_core_bot[None, None, :] * yn[:, :, None]
    shine = np.exp(-(((x - (cx - 4 * SS)) / (R * 0.65)) ** 2 + ((y - (cy - 6 * SS)) / (R * 0.45)) ** 2)) * 0.35
    core_col = np.clip(core_col + 255.0 * shine[:, :, None], 0.0, 255.0)
    col = blend(col, core_col, np.clip(0.5 - (d_disc + 9.0 * SS), 0.0, 1.0))

    save_rgba(col, alpha, bw, bh, f"rank_medal_{tier}.png")


def make_arch():
    """Style A 深墨青玉微拱鎏金顶檐：底边严格等于列表外框 #132A33 零接缝。"""
    bw, bh = 1080, 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx = (w - 1) * 0.5
    nx = (x - cx) / max(1.0, cx)

    arch_y = (20.0 + 28.0 * (nx ** 2)) * SS
    signed = arch_y - y

    up_sh = np.clip(1.0 - signed / (10.0 * SS), 0.0, 1.0) * (signed > 0).astype(np.float32) * 0.30
    a_body = np.clip(0.5 - signed, 0.0, 1.0)
    alpha = np.maximum(a_body, up_sh)

    c_dark = rgb("09171D")
    c_bevel = rgb("3F8B82")
    c_fill_top = rgb("1A3944")
    c_fill_bot = rgb("132A33")
    c_gold_hi = rgb("FFF2B2")
    c_gold = rgb("DFB762")
    c_jade = rgb("45D9B5")

    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_dark[None, None, :], a_body)
    col = blend(col, c_bevel[None, None, :], np.clip(0.5 - (signed + 2.6 * SS), 0.0, 1.0))
    tb = np.clip((y - arch_y) / np.maximum(1.0, h - arch_y), 0.0, 1.0)
    body = c_fill_top[None, None, :] * (1.0 - tb[:, :, None]) + c_fill_bot[None, None, :] * tb[:, :, None]
    col = blend(col, body, np.clip(0.5 - (signed + 7.5 * SS), 0.0, 1.0))

    gold_y = arch_y + 15.0 * SS
    fade = np.clip((0.82 - np.abs(nx)) / 0.18, 0.0, 1.0)
    g_line = np.exp(-((y - gold_y) / (1.6 * SS)) ** 2) * fade
    col = blend(col, c_gold[None, None, :], g_line * 0.96 * a_body)

    # 中央鎏金镶碧玉菱花扣
    cy_gem = (20.0 + 15.0) * SS
    dx_g = np.abs(x - cx) / (17.0 * SS)
    dy_g = np.abs(y - cy_gem) / (11.5 * SS)
    star = (dx_g ** 0.7 + dy_g ** 0.7) - 1.0
    col = blend(col, c_gold_hi[None, None, :], np.clip(0.5 - star * 10.0 * SS, 0.0, 1.0) * a_body)
    gem = (np.abs(x - cx) / (8.5 * SS) + np.abs(y - cy_gem) / (6.0 * SS)) - 1.0
    col = blend(col, c_jade[None, None, :], np.clip(0.5 - gem * 8.0 * SS, 0.0, 1.0) * a_body)

    for sx in (-1.0, 1.0):
        px = cx + sx * 162 * SS
        nx_p = sx * 162 / 540.0
        py = (20.0 + 28.0 * (nx_p ** 2) + 15.0) * SS
        ds = (np.abs(x - px) / 1.3 + np.abs(y - py)) - 4.8 * SS
        col = blend(col, c_gold_hi[None, None, :], np.clip(0.5 - ds, 0.0, 1.0) * a_body)

    save_rgba(col, alpha, bw, bh, "rank_arch.png")


def make_well():
    """深墨青玉内凹圆角槽底（外层 #132A33 托底，内层 #0B1B22 内凹大圆角暗槽）。"""
    bw = bh = 256
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    d = sdf_rrect(x, y, cx, cy, 122 * SS, 122 * SS, 30 * SS)
    a = np.clip(0.5 - d, 0.0, 1.0)

    c_rim = rgb("2C5E66")
    c_in_sh = rgb("071217")
    c_body = rgb("0C1D24")

    col = np.broadcast_to(c_rim, (h, w, 3)).copy()
    m_in = np.clip(0.5 - (d + 2.5 * SS), 0.0, 1.0)
    top_sh = np.clip(1.0 - (y - 6 * SS) / (16 * SS), 0.0, 1.0) * 0.50
    fill = c_body[None, None, :] * (1.0 - top_sh[:, :, None]) + c_in_sh[None, None, :] * top_sh[:, :, None]
    col = blend(col, fill, m_in)

    save_rgba(col, a, bw, bh, "rank_well.png")


def make_row_card(me: bool):
    bw, bh = (256, 152) if me else (256, 144)
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5 - 2.0 * SS
    hw, hh, r = 122 * SS, (bh * 0.5 - 7) * SS, 22 * SS

    if me:
        c_str = rgb("4D310A")
        c_lip = rgb("C8922E")
        c_rim = rgb("FFF7C8")
        c_top, c_bot = rgb("FCEEC2"), rgb("EED086")
    else:
        c_str = rgb("112932")
        c_lip = rgb("C9BE9F")
        c_rim = rgb("FFFDF8")
        c_top, c_bot = rgb("FAF7EE"), rgb("EFE9D8")

    d_face = sdf_rrect(x, y, cx, cy, hw, hh, r)
    d_lip = sdf_rrect(x, y - 4.8 * SS, cx, cy, hw, hh, r)
    d_sh = sdf_rrect(x, y - 8.0 * SS, cx, cy, hw + 1.5 * SS, hh, r)

    sh_a = np.clip(1.0 - d_sh / (4.8 * SS), 0.0, 1.0) * 0.28
    d_u = np.minimum(d_face, d_lip)
    a_main = np.clip(0.5 - d_u, 0.0, 1.0)
    alpha = np.maximum(a_main, sh_a)

    st = 2.2 * SS
    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_main)
    col = blend(col, c_lip[None, None, :], np.clip(0.5 - (d_lip + st), 0.0, 1.0))
    col = blend(col, c_rim[None, None, :], np.clip(0.5 - (d_face + st), 0.0, 1.0))

    yn = np.clip((y - (cy - hh)) / max(1.0, 2 * hh), 0.0, 1.0)
    body = c_top[None, None, :] * (1.0 - yn[:, :, None]) + c_bot[None, None, :] * yn[:, :, None]
    col = blend(col, body, np.clip(0.5 - (d_face + 4.8 * SS), 0.0, 1.0))

    save_rgba(col, alpha, bw, bh, "rank_row_me.png" if me else "rank_row.png")


def make_scroll_header():
    """Style A 深墨青玉鎏金双折耳卷轴标题横幅（与全站青玉牌匾 100% 统一，华丽尊贵）。"""
    bw, bh = 560, 116
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.46

    d_tails = np.full((h, w), 1e9, dtype=np.float32)
    for side in (-1.0, 1.0):
        tx = cx + side * 218 * SS
        ty = cy + 12 * SS
        dt = sdf_rrect(x, y, tx, ty, 48 * SS, 30 * SS, 8 * SS)
        notch_x = cx + side * 268 * SS
        dn = (np.abs(x - notch_x) * 0.9 + np.abs(y - ty) * 1.25) - 20 * SS
        dt = np.maximum(dt, -dn)
        d_tails = np.minimum(d_tails, dt)

    arch_off = -4.5 * SS * (1.0 - ((x - cx) / (210 * SS)) ** 2)
    d_main = sdf_rrect(x, y - arch_off, cx, cy, 198 * SS, 36 * SS, 14 * SS)
    d_fold_l = sdf_rrect(x, y, cx - 188 * SS, cy + 16 * SS, 18 * SS, 22 * SS, 6 * SS)
    d_fold_r = sdf_rrect(x, y, cx + 188 * SS, cy + 16 * SS, 18 * SS, 22 * SS, 6 * SS)
    d_folds = np.minimum(d_fold_l, d_fold_r)

    d_all = np.minimum(np.minimum(d_tails, d_folds), d_main)
    d_sh = np.roll(d_all, 4 * SS, axis=0)
    d_sh[:4 * SS, :] = 1e9
    sh_a = np.clip(0.5 - d_sh, 0.0, 1.0) * 0.34
    a_main = np.clip(0.5 - d_all, 0.0, 1.0)
    alpha = np.maximum(a_main, sh_a)

    c_str = rgb("09161C")
    c_tail_top, c_tail_bot = rgb("1E5858"), rgb("11353A")
    c_fold = rgb("0D262B")
    c_rim = rgb("F2CD76")
    c_face_top, c_face_bot = rgb("1B3C46"), rgb("0E222A")
    c_jade = rgb("4BE0BC")

    st = 2.6 * SS
    yn = np.clip(y / h, 0.0, 1.0)
    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_main)

    tail_col = c_tail_top[None, None, :] * (1.0 - yn[:, :, None]) + c_tail_bot[None, None, :] * yn[:, :, None]
    col = blend(col, tail_col, np.clip(0.5 - (d_tails + st), 0.0, 1.0))
    # 折耳金边线
    d_t_in = np.abs(d_tails + 6.5 * SS) - 1.1 * SS
    col = blend(col, c_rim[None, None, :], np.clip(0.5 - d_t_in, 0.0, 1.0) * np.clip(0.5 - (d_tails + st), 0.0, 1.0))
    col = blend(col, c_fold[None, None, :], np.clip(0.5 - (d_folds + st), 0.0, 1.0))

    col = blend(col, c_str[None, None, :], np.clip(0.5 - d_main, 0.0, 1.0))
    col = blend(col, c_rim[None, None, :], np.clip(0.5 - (d_main + st), 0.0, 1.0))
    ym = np.clip((y - (cy - 36 * SS)) / (72 * SS), 0.0, 1.0)
    face = c_face_top[None, None, :] * (1.0 - ym[:, :, None]) + c_face_bot[None, None, :] * ym[:, :, None]
    col = blend(col, face, np.clip(0.5 - (d_main + 6.4 * SS), 0.0, 1.0))

    d_in = np.abs(d_main + 11.5 * SS) - 1.0 * SS
    col = blend(col, rgb("C9A452")[None, None, :], np.clip(0.5 - d_in, 0.0, 1.0) * 0.72)

    # 左右碧玉菱钻扣
    for sx in (-1.0, 1.0):
        gx = cx + sx * 194 * SS
        gy = cy + 1 * SS
        d_out = (np.abs(x - gx) / 1.15 + np.abs(y - gy)) - 11.0 * SS
        d_gem = (np.abs(x - gx) / 1.15 + np.abs(y - gy)) - 7.5 * SS
        col = blend(col, c_rim[None, None, :], np.clip(0.5 - d_out, 0.0, 1.0))
        col = blend(col, c_jade[None, None, :], np.clip(0.5 - d_gem, 0.0, 1.0))
        alpha = np.maximum(alpha, np.clip(0.5 - d_out, 0.0, 1.0))

    save_rgba(col, alpha, bw, bh, "rank_scroll_hdr.png")


def make_title_badge(tier: int):
    bw, bh = 260, 68
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5

    palettes = {
        1: (rgb("4A120C"), rgb("F7CD64"), rgb("C83A32"), rgb("841B1E"), rgb("FFF2AA")),  # 太虚仙尊 赤金
        2: (rgb("2A1044"), rgb("E0B4FF"), rgb("7D40B8"), rgb("4C1E7A"), rgb("F5DCFF")),  # 九霄灵主 紫晶
        3: (rgb("0E2B34"), rgb("7AE8D2"), rgb("1F7A74"), rgb("114A4A"), rgb("D0FFF6")),  # 御兽宗师 碧玉
        4: (rgb("163222"), rgb("BCE89E"), rgb("3A7C4A"), rgb("214F30"), rgb("E6FFD2")),  # 问道灵师 翠竹
    }
    c_str, c_rim, c_top, c_bot, c_gem = palettes[tier]

    d = sdf_rrect(x, y, cx, cy, 118 * SS, 25 * SS, 24 * SS)
    d_l = (np.abs(x - (cx - 116 * SS)) + np.abs(y - cy)) - 13 * SS
    d_r = (np.abs(x - (cx + 116 * SS)) + np.abs(y - cy)) - 13 * SS
    d_all = np.minimum(d, np.minimum(d_l, d_r))

    a_main = np.clip(0.5 - d_all, 0.0, 1.0)
    st = 2.4 * SS
    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_main)
    col = blend(col, c_rim[None, None, :], np.clip(0.5 - (d_all + st), 0.0, 1.0))

    yn = np.clip((y - (cy - 25 * SS)) / (50 * SS), 0.0, 1.0)
    fill = c_top[None, None, :] * (1.0 - yn[:, :, None]) + c_bot[None, None, :] * yn[:, :, None]
    col = blend(col, fill, np.clip(0.5 - (d + 5.2 * SS), 0.0, 1.0))

    for sx in (-1.0, 1.0):
        gx = cx + sx * 116 * SS
        dg = (np.abs(x - gx) + np.abs(y - cy)) - 7.0 * SS
        col = blend(col, c_gem[None, None, :], np.clip(0.5 - dg, 0.0, 1.0))

    save_rgba(col, a_main, bw, bh, f"rank_badge_{tier}.png")


def make_avatar_frame(gold: bool):
    bw = bh = 128
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    dist = np.hypot(x - cx, y - cy)

    r_out = 58 * SS
    r_in = 46 * SS
    d_ring = np.maximum(dist - r_out, r_in - dist)
    a_ring = np.clip(0.5 - d_ring, 0.0, 1.0)

    if gold:
        c_str = rgb("4A2B06")
        c_hi, c_lo = rgb("FFF4B4"), rgb("C8861E")
        c_gem = rgb("44DFBC")
    else:
        c_str = rgb("0F2830")
        c_hi, c_lo = rgb("9CF2E0"), rgb("2A7D78")
        c_gem = rgb("F7D268")

    yn = np.clip(y / h, 0.0, 1.0)
    ring_col = c_hi[None, None, :] * (1.0 - yn[:, :, None]) + c_lo[None, None, :] * yn[:, :, None]
    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_ring)
    col = blend(col, ring_col, np.clip(0.5 - (d_ring + 2.4 * SS), 0.0, 1.0))

    # 顶底菱形宝石点缀
    alpha = a_ring.copy()
    for sy in (-1.0, 1.0):
        gy = cy + sy * 53 * SS
        d_o = (np.abs(x - cx) * 0.85 + np.abs(y - gy)) - 8.5 * SS
        d_i = (np.abs(x - cx) * 0.85 + np.abs(y - gy)) - 5.2 * SS
        col = blend(col, c_str[None, None, :], np.clip(0.5 - d_o, 0.0, 1.0))
        col = blend(col, c_gem[None, None, :], np.clip(0.5 - d_i, 0.0, 1.0))
        alpha = np.maximum(alpha, np.clip(0.5 - d_o, 0.0, 1.0))

    save_rgba(col, alpha, bw, bh, "rank_av_gold.png" if gold else "rank_av_jade.png")


def make_like_badge(done: bool):
    """立体鎏金玉心点赞圆章（未赞：红金饱满玉心；已赞：淡金柔光）。"""
    bw = bh = 96
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5

    r = 40 * SS
    d_disc = np.hypot(x - cx, y - cy) - r
    d_sh = np.hypot(x - cx, y - (cy + 3.5 * SS)) - r
    a_main = np.clip(0.5 - d_disc, 0.0, 1.0)
    alpha = np.maximum(a_main, np.clip(0.5 - d_sh, 0.0, 1.0) * 0.30)

    yn = np.clip(y / h, 0.0, 1.0)
    if done:
        c_str = rgb("4A3516")
        c_rim_hi, c_rim_lo = rgb("F6E4B4"), rgb("B59352")
        c_bg_hi, c_bg_lo = rgb("E8D9B6"), rgb("C8B282")
        c_heart_hi, c_heart_lo = rgb("DF766A"), rgb("B24B42")
    else:
        c_str = rgb("4B2806")
        c_rim_hi, c_rim_lo = rgb("FFF7C4"), rgb("CF8818")
        c_bg_hi, c_bg_lo = rgb("FFE38E"), rgb("E29822")
        c_heart_hi, c_heart_lo = rgb("FF5A4E"), rgb("C62226")

    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a_main)
    rim_col = c_rim_hi[None, None, :] * (1.0 - yn[:, :, None]) + c_rim_lo[None, None, :] * yn[:, :, None]
    col = blend(col, rim_col, np.clip(0.5 - (d_disc + 2.4 * SS), 0.0, 1.0))
    bg_col = c_bg_hi[None, None, :] * (1.0 - yn[:, :, None]) + c_bg_lo[None, None, :] * yn[:, :, None]
    col = blend(col, bg_col, np.clip(0.5 - (d_disc + 6.4 * SS), 0.0, 1.0))

    # 居中立体爱心 SDF
    hx = np.abs(x - cx) / (18.5 * SS)
    hy = -(y - (cy + 4.5 * SS)) / (18.5 * SS)
    heart_eq = (hx * hx + (hy - np.sqrt(np.maximum(0.0, hx)) * 0.62) ** 2) - 0.86
    m_h_out = np.clip(0.5 - heart_eq * 18.0 * SS, 0.0, 1.0)
    m_h_in = np.clip(0.5 - (heart_eq + 0.14) * 18.0 * SS, 0.0, 1.0)
    h_col = c_heart_hi[None, None, :] * (1.0 - yn[:, :, None]) + c_heart_lo[None, None, :] * yn[:, :, None]
    shine = np.exp(-(((x - (cx - 6 * SS)) / (6 * SS)) ** 2 + ((y - (cy - 6 * SS)) / (5 * SS)) ** 2)) * 0.55
    h_col = np.clip(h_col + 255.0 * shine[:, :, None], 0.0, 255.0)
    col = blend(col, rgb("6E1414")[None, None, :], m_h_out)
    col = blend(col, h_col, m_h_in)

    save_rgba(col, alpha, bw, bh, "rank_like_done.png" if done else "rank_like_btn.png")


def make_tab_plate(active: bool):
    bw, bh = 168, 104
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    d = sdf_rrect(x, y, cx, cy, 76 * SS, 44 * SS, 20 * SS)
    a = np.clip(0.5 - d, 0.0, 1.0)
    yn = np.clip(y / h, 0.0, 1.0)

    if active:
        c_str = rgb("09161C")
        c_rim = rgb("F5CF74")
        c_top, c_bot = rgb("266366"), rgb("153E45")
    else:
        c_str = rgb("08141A")
        c_rim = rgb("2D5863")
        c_top, c_bot = rgb("16323C"), rgb("0F232B")

    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, c_str[None, None, :], a)
    col = blend(col, c_rim[None, None, :], np.clip(0.5 - (d + 2.2 * SS), 0.0, 1.0))
    fill = c_top[None, None, :] * (1.0 - yn[:, :, None]) + c_bot[None, None, :] * yn[:, :, None]
    col = blend(col, fill, np.clip(0.5 - (d + 5.4 * SS), 0.0, 1.0))

    save_rgba(col, a, bw, bh, "rank_tab_on.png" if active else "rank_tab_off.png")


def make_back_btn():
    bw = bh = 112
    w, h = bw * SS, bh * SS
    y, x = np.mgrid[0:h, 0:w].astype(np.float32)
    cx, cy = (w - 1) * 0.5, (h - 1) * 0.5
    d = sdf_rrect(x, y, cx, cy, 46 * SS, 44 * SS, 24 * SS)
    a = np.clip(0.5 - d, 0.0, 1.0)
    yn = np.clip(y / h, 0.0, 1.0)

    col = np.zeros((h, w, 3), dtype=np.float32)
    col = blend(col, rgb("08141A")[None, None, :], a)
    col = blend(col, rgb("F2CE74")[None, None, :], np.clip(0.5 - (d + 2.4 * SS), 0.0, 1.0))
    fill = rgb("1E575C")[None, None, :] * (1.0 - yn[:, :, None]) + rgb("11353C")[None, None, :] * yn[:, :, None]
    col = blend(col, fill, np.clip(0.5 - (d + 5.8 * SS), 0.0, 1.0))

    # 清晰左箭头（暖白鎏金高对比）
    ax = x - cx
    ay = y - cy
    # 上斜臂 & 下斜臂
    d1 = np.abs((ax + 4 * SS) * 0.707 + ay * 0.707) - 4.4 * SS
    d1 = np.maximum(d1, np.abs((ax + 4 * SS) * 0.707 - ay * 0.707) - 14.0 * SS)
    # 更稳健的 V 形折线左箭头
    p0 = (cx - 14 * SS, cy)
    p1 = (cx + 6 * SS, cy - 17 * SS)
    p2 = (cx + 6 * SS, cy + 17 * SS)
    def seg_dist(ax_, ay_, bx_, by_):
        vx, vy = bx_ - ax_, by_ - ay_
        l2 = max(1.0, vx * vx + vy * vy)
        t = np.clip(((x - ax_) * vx + (y - ay_) * vy) / l2, 0.0, 1.0)
        return np.hypot(x - (ax_ + t * vx), y - (ay_ + t * vy))
    d_arrow = np.minimum(seg_dist(*p0, *p1), seg_dist(*p0, *p2)) - 4.8 * SS
    d_stem = seg_dist(cx - 10 * SS, cy, cx + 18 * SS, cy) - 4.2 * SS
    d_chev = np.minimum(d_arrow, d_stem)
    col = blend(col, rgb("FFF5D4")[None, None, :], np.clip(0.5 - d_chev, 0.0, 1.0))

    save_rgba(col, a, bw, bh, "rank_back_btn.png")


def process_bg():
    if not os.path.exists(RAW_BG):
        print(f"[WARN] raw bg missing: {RAW_BG}")
        return
    im = Image.open(RAW_BG).convert("RGB")
    target = im.resize((1080, 1920), Image.Resampling.LANCZOS)
    dst = os.path.join(OUT, "rank_hall_bg.jpg")
    target.save(dst, "JPEG", quality=90, optimize=True)
    print(f"wrote rank_hall_bg.jpg       1080x1920 ({os.path.getsize(dst)//1024} KB)")


def main():
    os.makedirs(OUT, exist_ok=True)
    process_bg()
    for t in (1, 2, 3):
        make_podium(t)
        make_medal(t)
    make_arch()
    make_well()
    make_row_card(False)
    make_row_card(True)
    make_scroll_header()
    for t in (1, 2, 3, 4):
        make_title_badge(t)
    make_avatar_frame(True)
    make_avatar_frame(False)
    make_like_badge(False)
    make_like_badge(True)
    make_tab_plate(True)
    make_tab_plate(False)
    make_back_btn()


if __name__ == "__main__":
    main()
