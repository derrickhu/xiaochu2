#!/usr/bin/env python3
"""Style A（国风仙侠厚涂 · 灵韵华彩）高帧率体积特效图集 & 五行战斗舞台超分定调管线。

输出：
1) unity/Assets/Resources/Art/images/fx/
   - fx_noise_tile.png       256x256 四向无缝循环双通道旋流 + FBM 溶解噪波（供 PetTowerFxUber.shader）
   - fx_slash_lut.png        512x128 弧形剑气/爪击/风刃主纹理（锋刃亮脊 + 多道破风丝）
   - fx_beam_lut.png         512x128 灵息吐息/光束主纹理（炽白灵核 + 灵雾包络）
   - fx_sheet_explosion.png  1024x1024 (4x4=16帧) 体积烈焰爆燃序列帧
   - fx_sheet_frost.png      1024x1024 (4x4=16帧) 玄冰晶裂爆发序列帧
   - fx_sheet_lightning.png  1024x1024 (4x4=16帧) 雷霆破甲斩击序列帧
   - fx_talisman_ring.png    512x512 国风仙侠八卦青玉金纹法阵
   - fx_petal_mote.png       128x128 灵瓣/灵光微粒
2) unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg/
   - battle_wood.jpg         1280x720 Style A 青玉竹桥仙庭（新底稿）
   - battle_{water,metal,earth,fire}.jpg  Real-ESRGAN anime 超分 + Style A 仙侠纵深光照统调（1280x720）
"""
import math
import os
import shutil
import subprocess
import tempfile
import numpy as np
from PIL import Image, ImageDraw, ImageEnhance, ImageFilter

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FX_OUT = os.path.join(ROOT, "unity/Assets/Resources/Art/images/fx")
BG_DIR = os.path.join(ROOT, "unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg")
STYLE_A_WOOD_SRC = "/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/xianxia_battle_arena_bg_1796457726220.jpg"
REALESRGAN_BIN = "/Users/huyi/.cache/realesrgan/realesrgan-ncnn-vulkan"
REALESRGAN_MODELS = "/Users/huyi/.cache/realesrgan/models"
PREVIEW_DIR = "/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/styleA_vfx_qa"


def tile_fbm(n, freqs, seed):
    rng = np.random.default_rng(seed)
    acc = np.zeros((n, n), np.float32)
    tw = 0.0
    yy, xx = np.mgrid[0:n, 0:n].astype(np.float32) / n
    for f, amp in freqs:
        g = rng.random((f, f)).astype(np.float32)
        gx = xx * f
        gy = yy * f
        ix = np.floor(gx).astype(int) % f
        iy = np.floor(gy).astype(int) % f
        fx = gx - np.floor(gx)
        fy = gy - np.floor(gy)
        ux = fx * fx * (3 - 2 * fx)
        uy = fy * fy * (3 - 2 * fy)
        c00 = g[iy, ix]
        c10 = g[iy, (ix + 1) % f]
        c01 = g[(iy + 1) % f, ix]
        c11 = g[(iy + 1) % f, (ix + 1) % f]
        layer = (c00 * (1 - ux) + c10 * ux) * (1 - uy) + (c01 * (1 - ux) + c11 * ux) * uy
        acc += layer * amp
        tw += amp
    acc /= max(tw, 1e-6)
    return (acc - acc.min()) / max(1e-6, acc.max() - acc.min())


def fbm2d(h, w, freqs, seed):
    rng = np.random.default_rng(seed)
    acc = np.zeros((h, w), np.float32)
    tw = 0.0
    for cell, amp in freqs:
        gh, gw = max(2, h // cell + 2), max(2, w // cell + 2)
        g = (rng.random((gh, gw)) * 255).astype(np.uint8)
        up = np.asarray(Image.fromarray(g).resize((w, h), Image.Resampling.BICUBIC), np.float32) / 255.0
        acc += up * amp
        tw += amp
    acc /= tw
    return (acc - acc.min()) / max(1e-6, acc.max() - acc.min())


def make_noise_tile():
    n = 256
    r = tile_fbm(n, [(4, 1.0), (8, 0.55), (16, 0.28), (32, 0.14)], 101)
    g = tile_fbm(n, [(4, 1.0), (8, 0.55), (16, 0.28), (32, 0.14)], 203)
    b1 = tile_fbm(n, [(3, 1.0), (6, 0.6), (12, 0.35), (24, 0.2), (48, 0.1)], 307)
    b2 = 1.0 - np.abs(tile_fbm(n, [(5, 1.0), (10, 0.5), (20, 0.25)], 409) * 2.0 - 1.0)
    b = np.clip(b1 * 0.62 + b2 * 0.38, 0, 1)
    b = (b - b.min()) / max(1e-6, b.max() - b.min())
    arr = np.dstack([r, g, b, np.ones_like(r)])
    return Image.fromarray((np.clip(arr, 0, 1) * 255).astype(np.uint8))


def make_slash_lut():
    W, H = 512, 128
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xx / (W - 1)
    v = yy / (H - 1)
    tip = np.clip((1.0 - u) / 0.11, 0, 1) ** 0.52
    tail = np.clip(u / 0.62, 0, 1) ** 1.15
    along = tip * tail
    ridge = np.exp(-((v - 0.78) / 0.082) ** 2)
    outer_fall = np.clip((0.97 - v) / 0.18, 0, 1) ** 0.7
    inner_body = np.exp(-((v - 0.54) / 0.32) ** 2) * 0.70
    groove1 = np.exp(-((v - 0.42) / 0.032) ** 2) * np.clip((u - 0.15) / 0.6, 0, 1) * 0.60
    groove2 = np.exp(-((v - 0.24) / 0.024) ** 2) * np.clip((u - 0.05) / 0.5, 0, 1) * 0.42
    profile = (ridge * 1.18 + inner_body + groove1 + groove2) * (v < 0.98) * outer_fall
    alpha = np.clip(profile * along * 1.25, 0, 1)
    core = np.clip(ridge * np.clip((u - 0.16) / 0.65, 0, 1) ** 0.65 * 1.18 + groove1 * 0.48, 0, 1)
    arr = np.dstack([core, core, core, alpha])
    return Image.fromarray((arr * 255).astype(np.uint8))


def make_beam_lut():
    W, H = 512, 128
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
    u = xx / (W - 1)
    v = np.abs(yy / (H - 1) - 0.5) * 2.0
    ends = np.clip(u / 0.05, 0, 1) * np.clip((1 - u) / 0.05, 0, 1)
    core = np.exp(-(v / 0.18) ** 2)
    ribbon = np.exp(-((v - 0.34 - 0.08 * np.sin(u * 24.0)) / 0.07) ** 2) * 0.55
    sheath = np.exp(-(v / 0.60) ** 2) * 0.70
    alpha = np.clip((core + sheath + ribbon) * ends, 0, 1)
    inten = np.clip(core * 1.18 + ribbon * 0.65 + sheath * 0.32, 0, 1)
    arr = np.dstack([inten, inten, inten, alpha])
    return Image.fromarray((arr * 255).astype(np.uint8))


def make_explosion_sheet():
    N, grid = 256, 4
    sheet = Image.new("RGBA", (N * grid, N * grid), (0, 0, 0, 0))
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    ux = (xx - N * 0.5) / (N * 0.5)
    uy = (yy - N * 0.52) / (N * 0.5)
    r = np.sqrt(ux * ux + uy * uy)
    ang = np.arctan2(uy, ux)

    base_n = fbm2d(N, N, [(42, 1.0), (20, 0.65), (10, 0.35), (5, 0.18)], 511)
    detail_n = fbm2d(N, N, [(24, 1.0), (12, 0.6), (6, 0.3)], 613)
    rng = np.random.default_rng(701)
    embers = [(rng.uniform(0, 2 * np.pi), rng.uniform(0.55, 1.05), rng.uniform(0.015, 0.030)) for _ in range(30)]

    c_white = np.array([1.00, 0.99, 0.90], np.float32)
    c_gold = np.array([1.00, 0.85, 0.32], np.float32)
    c_orange = np.array([0.99, 0.44, 0.09], np.float32)
    c_crimson = np.array([0.74, 0.15, 0.07], np.float32)
    c_soot = np.array([0.22, 0.16, 0.15], np.float32)
    c_rim = np.array([0.11, 0.08, 0.08], np.float32)

    for idx in range(16):
        t = idx / 15.0
        rad = 0.22 + 0.64 * (1.0 - (1.0 - t) ** 2.6)
        adv_x = np.clip(xx - ux * t * 38.0, 0, N - 1).astype(int)
        adv_y = np.clip(yy - (uy - 0.12 * t) * t * 38.0, 0, N - 1).astype(int)
        n_roll = base_n[adv_y, adv_x] * 0.68 + detail_n[adv_y, adv_x] * 0.32
        lobes = 0.5 + 0.5 * np.cos(ang * 7.0 + n_roll * 4.2)

        shell_r = rad * (0.76 + 0.34 * n_roll + 0.08 * lobes)
        hollow = np.clip((t - 0.42) / 0.58, 0, 1) * np.exp(-((r / max(0.15, rad * 0.62)) ** 2)) * (0.65 + 0.35 * (1 - n_roll))
        density = np.clip((shell_r - r) / (0.09 + 0.12 * t), 0, 1) * (1.0 - hollow * 0.82)

        erode_thresh = np.clip((t - 0.48) / 0.52, 0, 1) * 0.68
        cloud_a = np.clip((density * (0.55 + 0.65 * n_roll) - erode_thresh) / max(0.08, 0.22 - 0.10 * t), 0, 1)

        cool = np.clip((t - 0.12) / 0.72, 0, 1)
        temp = (1.0 - (r / np.maximum(0.12, shell_r)) ** 1.45) * (1.05 - cool * 0.90) + (n_roll - 0.42) * (0.55 - 0.25 * cool)
        if idx <= 2:
            temp += (1.0 - idx / 3.0) * 0.65
        temp = np.clip(temp, 0, 1)

        k0 = np.clip(temp / 0.22, 0, 1)[..., None]
        k1 = np.clip((temp - 0.22) / 0.26, 0, 1)[..., None]
        k2 = np.clip((temp - 0.48) / 0.28, 0, 1)[..., None]
        k3 = np.clip((temp - 0.76) / 0.24, 0, 1)[..., None]
        col = c_rim * (1 - k0) + c_soot * k0
        col = col * (1 - k1) + c_crimson * k1
        col = col * (1 - k2) + c_orange * k2
        col = col * (1 - k3) + c_gold * k3
        hot_core = np.clip((temp - 0.88) / 0.12, 0, 1)[..., None]
        col = col * (1 - hot_core) + c_white * hot_core

        alpha = cloud_a * (1.0 if t < 0.72 else 1.0 - ((t - 0.72) / 0.28) ** 1.3)
        if idx <= 4:
            sk = idx / 4.0
            sr = 0.22 + 0.70 * (sk ** 0.65)
            ring = np.exp(-((r - sr) / 0.032) ** 2) * (1.0 - sk) * 0.92
            col = np.clip(col + c_gold * ring[..., None], 0, 1)
            alpha = np.clip(alpha + ring * 0.85, 0, 1)
        if idx <= 1:
            ray_a = (np.exp(-(ux / 0.055) ** 2) * np.exp(-(uy / 0.84) ** 2) +
                     np.exp(-(uy / 0.055) ** 2) * np.exp(-(ux / 0.84) ** 2)) * (1.0 - idx * 0.50)
            col = np.clip(col + c_white * ray_a[..., None], 0, 1)
            alpha = np.clip(alpha + ray_a * 0.92, 0, 1)

        if 1 <= idx <= 13:
            et = (idx - 1) / 12.0
            emb = np.zeros((N, N), np.float32)
            for ea, espd, esz in embers:
                er = 0.12 + espd * (et ** 0.72) * 0.80
                ex = np.cos(ea) * er
                ey = np.sin(ea) * er + 0.14 * (et * et)
                d2 = ((ux - ex) ** 2 + (uy - ey) ** 2) / (esz * esz)
                emb += np.exp(-d2)
            emb = np.clip(emb * (1.0 - et * 0.75), 0, 1)
            col = col * (1 - emb[..., None] * 0.85) + c_gold * (emb[..., None] * 0.85)
            alpha = np.clip(alpha + emb * 0.9, 0, 1)

        frame = Image.fromarray((np.clip(np.dstack([col, alpha]), 0, 1) * 255).astype(np.uint8))
        gx, gy = idx % grid, idx // grid
        # Row 0 at TOP (y=0) for intuitive Unity UV indexing (uv.y = 1 - (gy+1)/4 .. 1 - gy/4)
        sheet.paste(frame, (gx * N, gy * N))
    return sheet


def make_frost_sheet():
    """4x4 = 16 帧玄冰龙皇晶爆序列帧：极寒十字闪 -> 冰晶棱刺喷发 -> 寒雾霜环扩散 -> 碎冰晶消散。"""
    N, grid = 256, 4
    sheet = Image.new("RGBA", (N * grid, N * grid), (0, 0, 0, 0))
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    ux = (xx - N * 0.5) / (N * 0.5)
    uy = (yy - N * 0.5) / (N * 0.5)
    r = np.sqrt(ux * ux + uy * uy)
    ang = np.arctan2(uy, ux)

    mist_n = fbm2d(N, N, [(36, 1.0), (16, 0.6), (8, 0.35)], 811)
    rng = np.random.default_rng(823)
    shards = []
    for k in range(14):
        a = (k / 14.0) * 2 * np.pi + rng.uniform(-0.14, 0.14)
        spd = rng.uniform(0.55, 0.96)
        length = rng.uniform(0.16, 0.30)
        width = rng.uniform(0.032, 0.056)
        shards.append((a, spd, length, width))

    c_deep = np.array([0.08, 0.38, 0.88], np.float32)
    c_cyan = np.array([0.36, 0.88, 1.00], np.float32)
    c_white = np.array([0.96, 0.99, 1.00], np.float32)

    for idx in range(16):
        t = idx / 15.0
        rad = 0.18 + 0.68 * (1.0 - (1.0 - t) ** 2.4)
        # Cold swirling mist ring
        ring_core = np.exp(-((r - rad * 0.72) / (0.14 + 0.12 * t)) ** 2)
        mist = ring_core * (0.45 + 0.75 * mist_n) * (1.0 - t ** 1.35) * 0.85

        # Sharp crystalline radial spikes / flying ice shards
        shard_core = np.zeros((N, N), np.float32)
        shard_glow = np.zeros((N, N), np.float32)
        fade = 1.0 if t < 0.6 else 1.0 - ((t - 0.6) / 0.4) ** 1.2
        for a, spd, ln, wd in shards:
            ca, sa = math.cos(a), math.sin(a)
            dist_center = 0.10 + spd * (t ** 0.72) * 0.70
            # Local rotated coordinates along shard axis
            lx = (ux - ca * dist_center) * ca + (uy - sa * dist_center) * sa
            ly = -(ux - ca * dist_center) * sa + (uy - sa * dist_center) * ca
            # Diamond crystal shape: |lx|/ln + |ly|/wd <= 1
            s_ln = ln * (0.75 + 0.45 * min(1.0, t * 3.0)) * (1.0 - t * 0.35)
            s_wd = wd * (1.0 - t * 0.35)
            d = np.abs(lx) / max(0.02, s_ln) + np.abs(ly) / max(0.012, s_wd)
            shard_core = np.maximum(shard_core, np.clip((1.0 - d) / 0.25, 0, 1) * fade)
            shard_glow = np.maximum(shard_glow, np.exp(-((d - 0.6).clip(0) / 0.55) ** 2) * 0.55 * fade)

        # Crisp frost shockwave + 6-point snow starburst on early frames
        star = np.zeros((N, N), np.float32)
        if idx <= 5:
            sk = idx / 5.0
            sr = 0.20 + 0.72 * (sk ** 0.62)
            ring = np.exp(-((r - sr) / 0.028) ** 2) * (1.0 - sk) * 0.95
            spokes = (0.5 + 0.5 * np.cos(ang * 6.0)) ** 10 * np.exp(-((r / max(0.25, sr)) ** 1.4)) * (1.0 - sk)
            star = np.clip(ring + spokes * 0.95, 0, 1)

        total_glow = np.clip(mist + shard_glow + star * 0.85, 0, 1)
        total_core = np.clip(shard_core + star * 0.95, 0, 1)
        col = c_deep * (1 - total_glow[..., None]) + c_cyan * total_glow[..., None]
        col = col * (1 - total_core[..., None]) + c_white * total_core[..., None]
        alpha = np.clip(total_glow * 0.88 + total_core, 0, 1)

        frame = Image.fromarray((np.clip(np.dstack([col, alpha]), 0, 1) * 255).astype(np.uint8))
        gx, gy = idx % grid, idx // grid
        sheet.paste(frame, (gx * N, gy * N))
    return sheet


def draw_bolt_segment(field_core, field_glow, x0, y0, x1, y1, N, w_core, w_glow):
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    dx, dy = x1 - x0, y1 - y0
    l2 = max(1e-4, dx * dx + dy * dy)
    t = np.clip(((xx - x0) * dx + (yy - y0) * dy) / l2, 0.0, 1.0)
    px = x0 + t * dx
    py = y0 + t * dy
    d2 = (xx - px) ** 2 + (yy - py) ** 2
    field_core[:] = np.maximum(field_core, np.exp(-d2 / (w_core * w_core)))
    field_glow[:] = np.maximum(field_glow, np.exp(-d2 / (w_glow * w_glow)))


def build_jagged_path(rng, x0, y0, x1, y1, depth, jitter):
    pts = [(x0, y0), (x1, y1)]
    for _ in range(depth):
        nxt = [pts[0]]
        for i in range(len(pts) - 1):
            ax, ay = pts[i]
            bx, by = pts[i + 1]
            mx, my = (ax + bx) * 0.5, (ay + by) * 0.5
            dx, dy = bx - ax, by - ay
            nx, ny = -dy, dx
            mx += nx * rng.uniform(-jitter, jitter)
            my += ny * rng.uniform(-jitter * 0.25, jitter * 0.25)
            nxt.extend([(mx, my), (bx, by)])
        pts = nxt
    return pts


def make_lightning_sheet():
    N, grid = 256, 4
    sheet = Image.new("RGBA", (N * grid, N * grid), (0, 0, 0, 0))
    rng = np.random.default_rng(909)
    trunk_a = build_jagged_path(rng, N * 0.50, N * 0.03, N * 0.50, N * 0.88, 5, 0.16)
    trunk_b = build_jagged_path(rng, N * 0.48, N * 0.03, N * 0.50, N * 0.88, 5, 0.18)
    branches_a = [
        build_jagged_path(rng, trunk_a[8][0], trunk_a[8][1], trunk_a[8][0] - 58, trunk_a[8][1] + 68, 4, 0.20),
        build_jagged_path(rng, trunk_a[14][0], trunk_a[14][1], trunk_a[14][0] + 64, trunk_a[14][1] + 72, 4, 0.20),
        build_jagged_path(rng, trunk_a[21][0], trunk_a[21][1], trunk_a[21][0] - 46, trunk_a[21][1] + 52, 3, 0.22),
    ]
    branches_b = [
        build_jagged_path(rng, trunk_b[10][0], trunk_b[10][1], trunk_b[10][0] + 60, trunk_b[10][1] + 65, 4, 0.20),
        build_jagged_path(rng, trunk_b[18][0], trunk_b[18][1], trunk_b[18][0] - 54, trunk_b[18][1] + 58, 4, 0.20),
    ]
    yy, xx = np.mgrid[0:N, 0:N].astype(np.float32)
    # Style A gold-celestial white lightning (can also be tinted to any element!)
    c_deep = np.array([0.88, 0.58, 0.12], np.float32)
    c_gold = np.array([1.00, 0.90, 0.48], np.float32)
    c_white = np.array([1.00, 0.99, 0.96], np.float32)

    for idx in range(16):
        core = np.zeros((N, N), np.float32)
        glow = np.zeros((N, N), np.float32)
        trunk = trunk_a if (idx < 5 or (7 <= idx <= 9)) else trunk_b
        brs = branches_a if trunk is trunk_a else branches_b

        if idx == 0:
            lim = int(len(trunk) * 0.65)
            for i in range(lim - 1):
                draw_bolt_segment(core, glow, *trunk[i], *trunk[i + 1], N, 1.8, 7.5)
        elif idx <= 8:
            surge = 1.35 if idx in (1, 2, 6) else (1.0 if idx in (3, 4, 7) else 0.72)
            wc, wg = 3.2 * surge, 14.5 * surge
            for i in range(len(trunk) - 1):
                draw_bolt_segment(core, glow, *trunk[i], *trunk[i + 1], N, wc, wg)
            for br in brs:
                for i in range(len(br) - 1):
                    draw_bolt_segment(core, glow, *br[i], *br[i + 1], N, wc * 0.52, wg * 0.58)
        else:
            fade = 1.0 - (idx - 9) / 6.5
            step = 2 if idx < 12 else 3
            for i in range(0, len(trunk) - 1, step):
                if (i + idx) % 3 == 0:
                    continue
                draw_bolt_segment(core, glow, *trunk[i], *trunk[i + 1], N, 2.0 * fade + 0.5, 9.0 * fade + 1.5)

        gx0, gy0 = N * 0.50, N * 0.88
        if 1 <= idx <= 12:
            gt = (idx - 1) / 11.0
            ball_r = 26.0 if idx <= 3 else 18.0 * (1.0 - gt * 0.65)
            d2_ball = (xx - gx0) ** 2 + ((yy - gy0) * 1.65) ** 2
            core = np.maximum(core, np.exp(-d2_ball / max(4.0, (ball_r * 0.48) ** 2)) * (1.0 - gt * 0.6))
            glow = np.maximum(glow, np.exp(-d2_ball / max(12.0, (ball_r * 1.45) ** 2)) * (1.0 - gt * 0.5))
            for s_i in range(5):
                ang = -np.pi + (s_i + 0.5) * (np.pi / 5.0) * 2.0
                r_end = 18 + 52 * (gt ** 0.6)
                ex = gx0 + np.cos(ang) * r_end
                ey = gy0 + np.sin(ang) * r_end * 0.36
                if (idx + s_i) % 2 == 0 and idx <= 10:
                    gpath = build_jagged_path(np.random.default_rng(1200 + idx * 17 + s_i), gx0, gy0, ex, ey, 3, 0.28)
                    for k in range(len(gpath) - 1):
                        draw_bolt_segment(core, glow, *gpath[k], *gpath[k + 1], N, 1.5 * (1 - gt * 0.5), 6.5 * (1 - gt * 0.4))

        alpha = np.clip(glow * 0.88 + core, 0, 1)
        col = c_deep[None, None, :] * (1 - np.clip(glow, 0, 1)[..., None]) + c_gold[None, None, :] * np.clip(glow, 0, 1)[..., None]
        ck = np.clip(core * 1.15, 0, 1)[..., None]
        col = col * (1 - ck) + c_white * ck
        frame = Image.fromarray((np.clip(np.dstack([col, alpha]), 0, 1) * 255).astype(np.uint8))
        gx, gy = idx % grid, idx // grid
        sheet.paste(frame, (gx * N, gy * N))
    return sheet


def make_talisman_ring():
    """512x512 国风仙侠八卦灵阵纹理（白底高亮可任意按五行着色）。"""
    S = 1024
    cx, cy = S // 2, S // 2
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    d = ImageDraw.Draw(img)

    # Outer double concentric rings
    for rad, w, a in [(468, 12, 235), (446, 5, 190), (358, 9, 225), (340, 4, 170), (206, 7, 210), (140, 4, 160)]:
        d.ellipse((cx - rad, cy - rad, cx + rad, cy + rad), outline=(255, 250, 230, a), width=w)

    # 8-point lotus star octagon + inner interlocking squares
    for offset in (0.0, math.pi / 8.0):
        pts = [(cx + math.cos(offset + k * math.pi / 4.0) * 348, cy + math.sin(offset + k * math.pi / 4.0) * 348) for k in range(8)]
        d.polygon(pts, outline=(255, 246, 212, 185), width=5)

    # 8 Bagua trigram bars between r=372 and r=432
    trigrams = [
        (1, 1, 1), (0, 1, 1), (1, 0, 1), (0, 0, 1),
        (1, 1, 0), (0, 1, 0), (1, 0, 0), (0, 0, 0),
    ]
    for idx, bars in enumerate(trigrams):
        ang = idx * math.pi / 4.0
        ca, sa = math.cos(ang), math.sin(ang)
        tx, ty = -sa, ca  # tangent
        for bi, solid in enumerate(bars):
            rr = 376 + bi * 22
            bx, by = cx + ca * rr, cy + sa * rr
            half = 36
            if solid:
                d.line((bx - tx * half, by - ty * half, bx + tx * half, by + ty * half), fill=(255, 252, 235, 235), width=8)
            else:
                d.line((bx - tx * half, by - ty * half, bx - tx * 9, by - ty * 9), fill=(255, 252, 235, 235), width=8)
                d.line((bx + tx * 9, by + ty * 9, bx + tx * half, by + ty * half), fill=(255, 252, 235, 235), width=8)

    # 16 lotus petals radiating around middle ring
    for k in range(16):
        ang = k * math.pi / 8.0
        ca, sa = math.cos(ang), math.sin(ang)
        tx, ty = -sa, ca
        p0 = (cx + ca * 210, cy + sa * 210)
        p1 = (cx + ca * 276 + tx * 24, cy + sa * 276 + ty * 24)
        p2 = (cx + ca * 336, cy + sa * 336)
        p3 = (cx + ca * 276 - tx * 24, cy + sa * 276 - ty * 24)
        d.polygon([p0, p1, p2, p3], outline=(255, 245, 210, 210), width=4)

    # 8 glowing diamond nodes on outer rim
    for k in range(8):
        ang = k * math.pi / 4.0 + math.pi / 8.0
        px, py = cx + math.cos(ang) * 456, cy + math.sin(ang) * 456
        d.ellipse((px - 14, py - 14, px + 14, py + 14), fill=(255, 255, 242, 240))

    # Subtle outer bloom glow + downsample to crisp 512x512
    glow = img.filter(ImageFilter.GaussianBlur(10))
    out = Image.alpha_composite(glow, img).resize((512, 512), Image.Resampling.LANCZOS)
    return out


def make_petal_mote():
    S = 256
    yy, xx = np.mgrid[0:S, 0:S].astype(np.float32)
    ux = (xx - S * 0.5) / (S * 0.42)
    uy = (yy - S * 0.5) / (S * 0.42)
    # Teardrop lotus petal silhouette
    w = 0.52 * (1.0 - uy * 0.42) * np.clip(1.0 - np.abs(uy), 0, 1) ** 0.38
    petal = np.exp(-((ux / np.maximum(0.08, w)) ** 2)) * np.exp(-((uy / 0.86) ** 4))
    core = np.exp(-((ux / 0.24) ** 2 + ((uy + 0.1) / 0.36) ** 2))
    alpha = np.clip(petal * 0.92 + core * 0.45, 0, 1)
    rgb = np.clip(0.82 + core * 0.18, 0, 1)
    arr = np.dstack([rgb, rgb * 0.98, rgb * 0.92, alpha])
    return Image.fromarray((arr * 255).astype(np.uint8)).resize((128, 128), Image.Resampling.LANCZOS)


def grade_arena_style_a(im: Image.Image, element: str) -> Image.Image:
    """Style A 仙侠战斗舞台统调：1280x720 居中裁切 + 柔和天光气韵 + 下部战区微压暗突出前景宠物。"""
    tw, th = 1280, 720
    # Aspect-fill crop slightly biased down so battle floor stays spacious
    scale = max(tw / im.width, th / im.height)
    nw, nh = int(round(im.width * scale)), int(round(im.height * scale))
    im = im.resize((nw, nh), Image.Resampling.LANCZOS)
    left = (nw - tw) // 2
    top = int((nh - th) * 0.45)
    im = im.crop((left, top, left + tw, top + th)).convert("RGB")

    arr = np.asarray(im, np.float32) / 255.0
    yy, xx = np.mgrid[0:th, 0:tw].astype(np.float32)
    yn = yy / th
    xn = xx / tw

    if element == "wood":
        # Already native Style A! Just subtle floor shadow ground & warm top sunbeam
        im = ImageEnhance.Color(im).enhance(1.04)
        arr = np.asarray(im, np.float32) / 255.0
        floor_dim = 1.0 - 0.14 * np.clip((yn - 0.68) / 0.32, 0, 1) ** 1.4
        arr = np.clip(arr * floor_dim[..., None], 0, 1)
    elif element == "fire":
        # Lift dark lava shadows into luminous Xianxia crimson-gold sunset haze so pets POP!
        arr = np.power(np.clip(arr, 0, 1), 0.86)
        haze = np.clip((0.55 - yn) / 0.55, 0, 1) ** 1.3 * 0.24
        warm_tint = np.array([1.0, 0.72, 0.42], np.float32)
        arr = arr * (1.0 - haze[..., None]) + warm_tint * haze[..., None]
        # Subtle warm-cool balance on battle floor (y=0.60..0.95)
        floor_soft = np.clip((yn - 0.55) / 0.40, 0, 1) * 0.16
        arr = arr * (1.0 - floor_soft[..., None]) + np.array([0.28, 0.16, 0.16], np.float32) * floor_soft[..., None]
    elif element == "water":
        # Luminous jade-azure mist on top, crisp clear battle court
        arr = np.power(np.clip(arr, 0, 1), 0.92)
        haze = np.clip((0.50 - yn) / 0.50, 0, 1) ** 1.4 * 0.18
        arr = arr * (1.0 - haze[..., None]) + np.array([0.62, 0.92, 0.98], np.float32) * haze[..., None]
    elif element == "metal":
        # Add subtle Xianxia golden dawn warmth to the silver sword-cliff sanctuary
        arr = np.power(np.clip(arr, 0, 1), 0.92)
        dawn = np.exp(-(((xn - 0.50) / 0.48) ** 2 + ((yn - 0.22) / 0.36) ** 2)) * 0.22
        arr = arr * (1.0 - dawn[..., None]) + np.array([1.0, 0.88, 0.64], np.float32) * dawn[..., None]
    elif element == "earth":
        # Golden Kunlun mist + crisp atmospheric clarity
        arr = np.power(np.clip(arr, 0, 1), 0.95)
        haze = np.clip((0.48 - yn) / 0.48, 0, 1) ** 1.5 * 0.15
        arr = arr * (1.0 - haze[..., None]) + np.array([1.0, 0.92, 0.74], np.float32) * haze[..., None]

    # Universal subtle bottom vignette where arena meets board frame
    bot = 1.0 - 0.20 * np.clip((yn - 0.82) / 0.18, 0, 1) ** 1.5
    arr = np.clip(arr * bot[..., None], 0, 1)
    return Image.fromarray((arr * 255).astype(np.uint8))


def upgrade_arenas():
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    # 1. Replace battle_wood.jpg with our verified Style A Xianxia jade-bridge arena
    if os.path.exists(STYLE_A_WOOD_SRC):
        wood_im = grade_arena_style_a(Image.open(STYLE_A_WOOD_SRC), "wood")
        wood_dst = os.path.join(BG_DIR, "battle_wood.jpg")
        wood_im.save(wood_dst, quality=93, subsampling=0)
        print(f"upgraded battle_wood.jpg -> {wood_im.size}")

    # 2. Real-ESRGAN 4x super-resolve + Style A grade the other 4 arenas if currently < 1200w
    with tempfile.TemporaryDirectory() as tmp:
        for el in ("water", "metal", "earth", "fire"):
            path = os.path.join(BG_DIR, f"battle_{el}.jpg")
            if not os.path.exists(path):
                continue
            src = Image.open(path)
            if src.width < 1200 and os.path.exists(REALESRGAN_BIN):
                raw_in = os.path.join(tmp, f"{el}_in.png")
                raw_out = os.path.join(tmp, f"{el}_out.png")
                src.save(raw_in)
                cmd = [REALESRGAN_BIN, "-i", raw_in, "-o", raw_out, "-n", "realesrgan-x4plus-anime", "-m", REALESRGAN_MODELS, "-s", "4", "-f", "png"]
                r = subprocess.run(cmd, capture_output=True, text=True)
                if r.returncode == 0 and os.path.exists(raw_out):
                    src = Image.open(raw_out)
                    print(f"Real-ESRGAN 4x battle_{el}: {src.size}")
            graded = grade_arena_style_a(src, el)
            graded.save(path, quality=93, subsampling=0)
            print(f"upgraded battle_{el}.jpg -> {graded.size}")

    # Build a 5-arena contact sheet for visual verification
    tiles = []
    for el in ("wood", "fire", "water", "metal", "earth"):
        p = os.path.join(BG_DIR, f"battle_{el}.jpg")
        if os.path.exists(p):
            tiles.append((el, Image.open(p).resize((480, 270), Image.Resampling.LANCZOS)))
    board = Image.new("RGB", (480 * 3, 270 * 2), (16, 20, 28))
    dr = ImageDraw.Draw(board)
    for i, (el, t) in enumerate(tiles):
        x, y = (i % 3) * 480, (i // 3) * 270
        board.paste(t, (x, y))
        dr.rectangle((x + 8, y + 8, x + 132, y + 34), fill=(10, 14, 22))
        dr.text((x + 16, y + 14), f"battle_{el}", fill=(255, 240, 200))
    board.save(os.path.join(PREVIEW_DIR, "arenas_5el_qa.jpg"), quality=92)
    print("wrote arenas_5el_qa.jpg")


def main():
    os.makedirs(FX_OUT, exist_ok=True)
    os.makedirs(PREVIEW_DIR, exist_ok=True)
    items = [
        ("fx_noise_tile", make_noise_tile),
        ("fx_slash_lut", make_slash_lut),
        ("fx_beam_lut", make_beam_lut),
        ("fx_sheet_explosion", make_explosion_sheet),
        ("fx_sheet_frost", make_frost_sheet),
        ("fx_sheet_lightning", make_lightning_sheet),
        ("fx_talisman_ring", make_talisman_ring),
        ("fx_petal_mote", make_petal_mote),
    ]
    previews = {}
    for name, fn in items:
        im = fn()
        out_path = os.path.join(FX_OUT, name + ".png")
        im.save(out_path, optimize=True)
        previews[name] = im
        print(f"wrote {name:22s} {im.size}")

    # Build VFX visual inspection contact sheet on dark navy backdrop
    qa = Image.new("RGB", (1280, 760), (14, 18, 28))
    dr = ImageDraw.Draw(qa)
    placements = [
        ("fx_sheet_explosion", (16, 16, 360, 360)),
        ("fx_sheet_frost", (392, 16, 360, 360)),
        ("fx_sheet_lightning", (768, 16, 360, 360)),
        ("fx_talisman_ring", (16, 392, 340, 340)),
        ("fx_slash_lut", (380, 404, 420, 105)),
        ("fx_beam_lut", (380, 524, 420, 105)),
        ("fx_noise_tile", (824, 404, 220, 220)),
        ("fx_petal_mote", (1068, 404, 160, 160)),
    ]
    for name, (x, y, w, h) in placements:
        im = previews[name].resize((w, h), Image.Resampling.LANCZOS)
        if im.mode == "RGBA":
            qa.paste(im, (x, y), im)
        else:
            qa.paste(im, (x, y))
        dr.rectangle((x, y, x + w, y + h), outline=(72, 92, 128), width=1)
        dr.text((x + 6, y + 4), name, fill=(240, 232, 198))
    qa.save(os.path.join(PREVIEW_DIR, "vfx_pack_qa.jpg"), quality=92)
    print("wrote vfx_pack_qa.jpg")

    upgrade_arenas()


if __name__ == "__main__":
    main()
