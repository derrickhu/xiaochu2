#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Style A（国风仙侠厚涂）Spine 级多部件骨骼分件切割、遮挡重建、孤立杂点清零、多级 FK 目录生成 & 运动 QA 校验管线 (v3 零穿帮重构版)。

输入：tools/pet_rig_pipeline/masters/{pet_metal,pet_wood,pet_water,pet_fire,pet_earth,boss_main}.png (512x512 RGBA)
核心原则（v3 铁律）：
  1) 完整头部零缺口：绝不用前方/后方武器硬减头部轮廓（如 boss_main 棒槌在头后，独立拆为 arm_front -> club 多级子骨骼）。
  2) 遮挡部位自动补全：boss_main 棒槌被拳头与发际线遮挡的木柄段沿轴线无缝重建，任意举高/挥砸全程完整连续。
  3) 躯干实心不镂空：torso 按真实胸腰轮廓切割，绝不扣掉大腿或前臂造成肚皮黑缝/胸腔空洞。
  4) 孤立杂点物理清零：每个部件经连通域过滤，彻底杜绝悬浮毛发碎块、游离关节圆点与硬切残边。
  5) 多级父子 FK（支持 root -> torso -> arm_front -> club）：棒槌锚定在拳心，挥砸零脱手、零下垂。
"""
import json
import math
from pathlib import Path
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
from scipy import ndimage

ROOT = Path(__file__).resolve().parents[2]
MASTERS_DIR = ROOT / "tools" / "pet_rig_pipeline" / "masters"
PARTS_ROOT = ROOT / "unity" / "Assets" / "Resources" / "Art" / "images" / "rigs"
OUT_CS = ROOT / "unity" / "Assets" / "Scripts" / "UI" / "Battle" / "PetRigCatalog.cs"
OUT_JSON = ROOT / "tools" / "pet_rig_pipeline" / "rig_manifest.json"
QA_DIR = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/rig_qa")
DOCS_QA_DIR = ROOT / "docs" / "ui-redesign"


def poly_mask(size, pts, feather=1.1):
    w, h = size
    m = Image.new("L", (w, h), 0)
    d = ImageDraw.Draw(m)
    d.polygon(pts, fill=255)
    if feather > 0:
        m = m.filter(ImageFilter.GaussianBlur(radius=feather))
    return np.asarray(m, dtype=np.float32) / 255.0


def circle_mask(size, cx, cy, r, feather=2.0):
    w, h = size
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    dist = np.sqrt((xx - cx) ** 2 + (yy - cy) ** 2)
    return np.clip((r - dist) / max(0.5, feather) + 0.5, 0.0, 1.0)


def sample_median_color(arr, cx, cy, r=14):
    h, w, _ = arr.shape
    x0, x1 = max(0, int(cx - r)), min(w, int(cx + r))
    y0, y1 = max(0, int(cy - r)), min(h, int(cy + r))
    patch = arr[y0:y1, x0:x1]
    vis = patch[patch[:, :, 3] > 180]
    if len(vis) < 10:
        return np.array([120, 108, 96], dtype=np.float32)
    luma = vis[:, 0] * 0.3 + vis[:, 1] * 0.59 + vis[:, 2] * 0.11
    mid = vis[luma > 38]
    if len(mid) < 6:
        mid = vis
    return np.median(mid[:, :3], axis=0).astype(np.float32)


def paint_joint_cap(part_arr, cx, cy, rx, ry, fill_rgb, outline_strength=0.14):
    """在关节枢轴处用原画同色柔边圆帽补齐透明缺口，且严格贴合已有像素不悬浮。"""
    h, w, _ = part_arr.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)
    nx = (xx - cx) / max(1.0, rx)
    ny = (yy - cy) / max(1.0, ry)
    r = np.sqrt(nx * nx + ny * ny)
    inside = np.clip((1.0 - r) * 5.0, 0.0, 1.0)
    if np.max(inside) <= 0.01:
        return part_arr

    out = part_arr.copy()
    orig_a = out[:, :, 3] / 255.0
    edge = np.clip((r - 0.82) * 5.5, 0.0, 1.0) * inside
    shade = np.clip(0.95 - nx * 0.08 - ny * 0.10, 0.74, 1.04)
    cap_rgb = np.clip(fill_rgb[None, None, :] * shade[:, :, None], 0, 255)
    ink = np.array([42.0, 30.0, 26.0], dtype=np.float32)
    cap_rgb = cap_rgb * (1.0 - edge[:, :, None] * outline_strength) + ink[None, None, :] * (edge[:, :, None] * outline_strength)

    new_a = orig_a + inside * (1.0 - orig_a)
    safe_a = np.maximum(new_a, 1e-5)
    for c in range(3):
        out[:, :, c] = (out[:, :, c] * orig_a + cap_rgb[:, :, c] * inside * (1.0 - orig_a)) / safe_a
    out[:, :, 3] = np.clip(new_a * 255.0, 0, 255)
    return out


def remove_stray_islands(part_arr, pivot_xy, keep_secondary_ratio=0.35):
    """连通域清零：保留主体连通域，彻底消除悬浮毛发碎块/游离圆点/残线。"""
    alpha = part_arr[:, :, 3]
    binary = alpha > 16.0
    labeled, ncomp = ndimage.label(binary)
    if ncomp <= 1:
        return part_arr

    sizes = ndimage.sum(binary, labeled, range(1, ncomp + 1))
    max_idx = int(np.argmax(sizes)) + 1
    max_size = float(sizes[max_idx - 1])

    # Keep the largest component; optionally keep a large secondary component only if explicitly large & close
    keep = np.zeros(ncomp + 1, dtype=bool)
    keep[max_idx] = True

    # Also check if pivot falls inside a substantial component (>20% of max)
    px, py = int(round(pivot_xy[0])), int(round(pivot_xy[1]))
    h, w = binary.shape
    if 0 <= py < h and 0 <= px < w:
        plab = int(labeled[py, px])
        if plab > 0 and sizes[plab - 1] >= max_size * 0.25:
            keep[plab] = True

    # Keep any large structural piece only if >= keep_secondary_ratio of main (e.g. twin hind legs if paired)
    for idx in range(1, ncomp + 1):
        if sizes[idx - 1] >= max_size * keep_secondary_ratio:
            keep[idx] = True

    # Dilate kept mask by 2px so soft anti-aliased fringe of kept component stays intact
    keep_mask = keep[labeled]
    keep_mask = ndimage.binary_dilation(keep_mask, iterations=2)
    out = part_arr.copy()
    out[~keep_mask, 3] = 0.0
    return out


def reconstruct_boss_club(src_arr, raw_part_arr):
    """沿竹甲巨魁铁刺狼牙棒中轴线无缝重建被右拳与发际线遮挡的木柄段，保持 100% 原画质地与粗描边。"""
    out = raw_part_arr.copy()
    h, w, _ = out.shape
    yy, xx = np.mgrid[0:h, 0:w].astype(np.float32)

    # Exact club axis from pommel neck (86, 240) through fist grip (126, 206) to upper club tip (286, 68)
    p0 = np.array([84.0, 242.0], dtype=np.float32)
    p1 = np.array([292.0, 62.0], dtype=np.float32)
    axis = p1 - p0
    length = float(np.linalg.norm(axis))
    ux, uy = axis[0] / length, axis[1] / length
    # Normal pointing up-left (highlight side) -> (-uy, ux) since uy < 0
    nx, ny = uy, -ux  # (-0.65, -0.76) -> up-left is positive!

    dx = xx - p0[0]
    dy = yy - p0[1]
    t = (dx * ux + dy * uy) / length  # 0 at pommel neck, 1 at rounded tip
    s = dx * nx + dy * ny             # signed cross-axis distance

    # Reconstruct tapered wooden handle strictly across grip & hairline tuck (t in [0.06, 0.78])
    # Width tapers smoothly from half-width 10px at handle (t=0.06) to 28px at mid-upper shaft (t=0.78)
    half_w = 9.5 + 24.5 * np.clip(t, 0.0, 1.0)
    in_len = (t >= 0.06) & (t <= 0.78)
    dist_ratio = np.abs(s) / np.maximum(1.0, half_w)
    shaft_alpha = np.where(in_len, np.clip((1.0 - dist_ratio) * 6.5, 0.0, 1.0), 0.0)

    # Only fill where original visible club pixels are missing (behind fist & behind hairline)
    orig_a = out[:, :, 3] / 255.0
    # Slight smooth transition so no double edge where original meets fill
    fill_weight = shaft_alpha * np.clip(1.0 - orig_a * 1.15, 0.0, 1.0)
    if np.max(fill_weight) <= 0.01:
        return out

    # Match exact painterly wood tones sampled from visible boss_main club shaft:
    # dark ink outline (#291C16), warm shadow wood (#6A492F), mid wood (#966C44), highlight wood (#B98D5A)
    norm_s = np.clip(s / np.maximum(1.0, half_w), -1.0, 1.0)
    # Cross-section cylindrical shading (highlight toward upper-left s > 0, shadow lower-right s < 0)
    shade_u = np.clip((norm_s + 0.85) / 1.7, 0.0, 1.0)
    wood_r = 98.0 + 82.0 * shade_u
    wood_g = 68.0 + 66.0 * shade_u
    wood_b = 44.0 + 42.0 * shade_u

    # Subtle longitudinal wood grain
    grain = np.sin(s * 0.95 + np.sin(t * 28.0) * 0.7) * 6.0
    wood_r = np.clip(wood_r + grain, 0, 255)
    wood_g = np.clip(wood_g + grain * 0.75, 0, 255)
    wood_b = np.clip(wood_b + grain * 0.55, 0, 255)

    # Crisp dark brown cartoon outline on outer 16% of cylinder width (matching boss_main line weight!)
    outline_m = np.clip((dist_ratio - 0.81) * 7.5, 0.0, 1.0)
    ink = np.array([40.0, 27.0, 21.0], dtype=np.float32)
    fill_r = wood_r * (1.0 - outline_m) + ink[0] * outline_m
    fill_g = wood_g * (1.0 - outline_m) + ink[1] * outline_m
    fill_b = wood_b * (1.0 - outline_m) + ink[2] * outline_m

    # Composite reconstructed wooden shaft UNDER existing visible club pixels
    new_a = orig_a + fill_weight * (1.0 - orig_a)
    safe_a = np.maximum(new_a, 1e-5)
    out[:, :, 0] = (out[:, :, 0] * orig_a + fill_r * fill_weight * (1.0 - orig_a)) / safe_a
    out[:, :, 1] = (out[:, :, 1] * orig_a + fill_g * fill_weight * (1.0 - orig_a)) / safe_a
    out[:, :, 2] = (out[:, :, 2] * orig_a + fill_b * fill_weight * (1.0 - orig_a)) / safe_a
    out[:, :, 3] = np.clip(new_a * 255.0, 0, 255)
    return out


def extract_part(src_arr, mask, pivot_xy, joint_caps=None, pad=6, post_fn=None, keep_secondary_ratio=0.35):
    h, w, _ = src_arr.shape
    part = src_arr.copy().astype(np.float32)
    clean_m = np.where(mask < 0.06, 0.0, np.clip(mask, 0.0, 1.0))
    part[:, :, 3] = part[:, :, 3] * clean_m

    if post_fn is not None:
        part = post_fn(src_arr, part)

    if joint_caps:
        for (cx, cy, rx, ry, col_rgb, ol) in joint_caps:
            part = paint_joint_cap(part, cx, cy, rx, ry, col_rgb, ol)

    # Always purge stray detached islands / dots after caps & masks!
    part = remove_stray_islands(part, pivot_xy, keep_secondary_ratio=keep_secondary_ratio)

    alpha = part[:, :, 3]
    ys, xs = np.where(alpha > 14)
    px, py = pivot_xy
    if len(xs) == 0:
        x0, y0, x1, y1 = max(0, int(px - 16)), max(0, int(py - 16)), min(w, int(px + 16)), min(h, int(py + 16))
    else:
        x0 = max(0, min(int(xs.min()), int(px) - 4) - pad)
        y0 = max(0, min(int(ys.min()), int(py) - 4) - pad)
        x1 = min(w, max(int(xs.max()) + 1, int(px) + 5) + pad)
        y1 = min(h, max(int(ys.max()) + 1, int(py) + 5) + pad)

    crop = part[y0:y1, x0:x1]
    cw, ch = x1 - x0, y1 - y0
    norm_px = (px - x0) / float(cw)
    norm_py = 1.0 - (py - y0) / float(ch)
    img = Image.fromarray(np.clip(crop, 0, 255).astype(np.uint8))
    return img, (round(norm_px, 4), round(norm_py, 4)), (cw, ch)


def build_rig_specs():
    return {
        # 1. 裂甲铁犀 (pet_001, metal, faces RIGHT, melee horn charge)
        "pet_metal": {
            "archetype": "MeleeCharge",
            "element": "metal",
            "facing_right": True,
            "ground_y": 472.0,
            "torso_pivot": (248.0, 344.0),
            "torso_order": 30,
            "eyes": [(340.0, 188.0, 24.0, 18.0)],
            "eyelid_sample": (338.0, 150.0),
            "parts": {
                "tail": {
                    "parent": "torso", "order": 10,
                    "pivot": (102.0, 354.0),
                    "poly": [(16, 268), (118, 314), (120, 376), (18, 376)],
                    "sub_parts": ["arm_front", "leg_back"],
                    "cap": (102, 354, 7, 6), "sample": (70, 326),
                },
                "arm_back": {
                    "parent": "torso", "order": 15,
                    "pivot": (368.0, 304.0),
                    "poly": [(358, 272), (470, 282), (470, 396), (384, 398), (358, 342)],
                    "sub_parts": ["head"],
                    "cap": (374, 312, 18, 16), "sample": (406, 336),
                },
                "leg_back": {
                    "parent": "root", "order": 20,
                    "pivot": (196.0, 376.0),
                    "poly": [(76, 366), (226, 362), (222, 434), (178, 496), (68, 496)],
                    "sub_parts": ["arm_front"],
                    "cap": (192, 382, 24, 20), "sample": (150, 412),
                },
                "leg_front": {
                    "parent": "root", "order": 24,
                    "pivot": (308.0, 376.0),
                    "poly": [(282, 360), (402, 356), (406, 488), (294, 492), (282, 424)],
                    "cap": (314, 382, 24, 20), "sample": (338, 412),
                },
                "head": {
                    "parent": "torso", "order": 40,
                    "pivot": (292.0, 212.0),
                    "poly": [(244, 24), (484, 24), (484, 298), (356, 304), (274, 256), (242, 160)],
                    "cap": (292, 212, 24, 20), "sample": (292, 170),
                },
                "arm_front": {
                    "parent": "torso", "order": 50,
                    "pivot": (192.0, 224.0),
                    "poly": [(64, 108), (212, 122), (220, 232), (202, 372), (110, 380), (62, 272)],
                    "cap": (186, 222, 24, 22), "sample": (162, 205),
                },
            },
            # Solid silver/gold breastplate + belt + groin tasset (trimmed inside pauldron edge so zero ghost pauldron!)
            "torso_poly": [(184, 130), (366, 136), (374, 388), (264, 456), (176, 396)],
            "torso_caps": [(198, 232, 22, 20), (344, 298, 20, 18), (252, 354, 44, 24)],
            "torso_sub_full": ["head", "tail"],
            "torso_sub_dist": [("arm_front", 20.0), ("arm_back", 18.0)],
        },

        # 2. 青藤连弩手 (pet_003, wood, faces RIGHT, bow volley)
        "pet_wood": {
            "archetype": "BowVolley",
            "element": "wood",
            "facing_right": True,
            "ground_y": 480.0,
            "torso_pivot": (258.0, 344.0),
            "torso_order": 30,
            "eyes": [(246.0, 182.0, 26.0, 24.0), (312.0, 180.0, 22.0, 22.0)],
            "eyelid_sample": (266.0, 134.0),
            "parts": {
                "tail": {
                    "parent": "torso", "order": 10,
                    "pivot": (166.0, 342.0),
                    # Pure fluffy orange/white fox tail — strictly left of green tunic!
                    "poly": [(24, 206), (132, 214), (166, 292), (168, 372), (104, 390), (28, 328)],
                    "sub_parts": ["arm_draw"],
                    "cap": (160, 342, 14, 14), "sample": (116, 326),
                },
                "leg_back": {
                    "parent": "root", "order": 20,
                    "pivot": (214.0, 368.0),
                    "poly": [(138, 356), (250, 356), (246, 424), (214, 492), (128, 492)],
                    "cap": (212, 372, 18, 16), "sample": (196, 396),
                },
                "leg_front": {
                    "parent": "root", "order": 25,
                    "pivot": (298.0, 368.0),
                    "poly": [(268, 356), (356, 356), (382, 496), (298, 496), (268, 424)],
                    "sub_parts": ["arm_bow"],
                    "cap": (298, 372, 18, 16), "sample": (314, 396),
                },
                "head": {
                    "parent": "torso", "order": 38,
                    "pivot": (262.0, 232.0),
                    # Clean fox head & leafy headband; bottom chin stops above horizontal arrow shaft (y<=234)
                    "poly": [(104, 20), (336, 20), (338, 174), (344, 214), (314, 234), (210, 236), (112, 198)],
                    "cap": (262, 224, 20, 14), "sample": (264, 188),
                },
                "arm_bow": {
                    "parent": "torso", "order": 44,
                    "pivot": (306.0, 266.0),
                    "poly": [(256, 226), (338, 224), (338, 22), (492, 22), (492, 434), (344, 434), (336, 314), (256, 294)],
                    "sub_parts": ["head"],
                    "cap": (306, 266, 16, 14), "sample": (330, 266),
                },
                "arm_draw": {
                    "parent": "torso", "order": 52,
                    "pivot": (216.0, 268.0),
                    # Strictly x >= 156 so ZERO orange tail fur is ever caught on the left!
                    "poly": [(156, 222), (262, 222), (264, 286), (166, 294), (154, 262)],
                    "sub_parts": ["head", "tail"],
                    "cap": (214, 268, 14, 12), "sample": (200, 262),
                },
            },
            # Solid green tunic chest + sash + skirt (no ghost sleeve, no floating dots!)
            "torso_poly": [(184, 234), (324, 234), (340, 404), (252, 420), (172, 396)],
            "torso_caps": [(222, 272, 18, 16), (296, 270, 18, 16), (256, 356, 38, 20)],
            "torso_sub_full": ["head", "tail"],
            "torso_sub_dist": [("arm_draw", 22.0), ("arm_bow", 22.0)],
        },

        # 3. 玄冰龙皇 (pet_006, water, faces RIGHT, hovering flapping crystal dragon)
        "pet_water": {
            "archetype": "DragonBreath",
            "element": "water",
            "facing_right": True,
            "ground_y": 484.0,
            "torso_pivot": (262.0, 314.0),
            "torso_order": 30,
            "eyes": [(306.0, 214.0, 26.0, 24.0)],
            "eyelid_sample": (308.0, 178.0),
            "parts": {
                "wing_far": {
                    "parent": "torso", "order": 10,
                    "pivot": (360.0, 216.0),
                    # Clean far crystal wing strictly behind cheek/neck — compact tucked cap, zero protruding circle!
                    "poly": [(344, 134), (496, 76), (496, 266), (354, 264)],
                    "sub_parts": ["head"],
                    "cap": (366, 214, 9, 9), "sample": (408, 184),
                },
                "tail": {
                    "parent": "torso", "order": 15,
                    "pivot": (208.0, 356.0),
                    # Full continuous curved crystal tail (never bitten by leg_front!)
                    "poly": [(110, 304), (218, 314), (206, 386), (214, 496), (110, 496)],
                    "sub_parts": ["wing_near"],
                    "cap": (204, 358, 14, 14), "sample": (176, 404),
                },
                "arm_front": {
                    "parent": "torso", "order": 22,
                    "pivot": (314.0, 308.0),
                    "poly": [(304, 286), (394, 284), (394, 350), (308, 350)],
                    "sub_parts": ["head"],
                    "cap": (316, 310, 12, 10), "sample": (348, 312),
                },
                "leg_front": {
                    "parent": "torso", "order": 26,
                    "pivot": (262.0, 368.0),
                    "poly": [(204, 352), (342, 352), (342, 480), (204, 480)],
                    "sub_parts": ["tail"],
                    "cap": (262, 368, 22, 16), "sample": (248, 412),
                    "keep_secondary_ratio": 0.20,
                },
                "head": {
                    "parent": "torso", "order": 42,
                    "pivot": (290.0, 246.0),
                    "poly": [(222, 46), (350, 46), (368, 168), (370, 268), (312, 286), (254, 250), (222, 174)],
                    "cap": (290, 244, 18, 16), "sample": (292, 212),
                },
                "wing_near": {
                    "parent": "torso", "order": 50,
                    "pivot": (232.0, 266.0),
                    "poly": [(20, 74), (224, 108), (248, 266), (220, 314), (22, 310)],
                    "sub_parts": ["head"],
                    "cap": (228, 264, 14, 14), "sample": (162, 206),
                },
            },
            # Clean solid dragon chest/belly — NO chin echo, NO protruding side circle blobs!
            "torso_poly": [(208, 236), (332, 236), (336, 404), (206, 404)],
            "torso_caps": [(276, 256, 18, 14), (268, 356, 28, 18)],
            "torso_sub_full": ["head", "wing_near", "wing_far", "tail"],
            "torso_sub_dist": [],
        },

        # 4. 炽羽火狐 (pet_007, fire, faces RIGHT, agile blazing fox with flowing scarf)
        "pet_fire": {
            "archetype": "FireStormCast",
            "element": "fire",
            "facing_right": True,
            "ground_y": 486.0,
            "torso_pivot": (292.0, 352.0),
            "torso_order": 30,
            "eyes": [(298.0, 194.0, 28.0, 22.0), (368.0, 188.0, 20.0, 20.0)],
            "eyelid_sample": (324.0, 152.0),
            "parts": {
                "scarf_back": {
                    "parent": "torso", "order": 8,
                    "pivot": (256.0, 254.0),
                    "poly": [(38, 140), (178, 134), (264, 214), (264, 264), (190, 256), (118, 200), (44, 212)],
                    "sub_parts": ["head"],
                    "cap": (254, 250, 12, 10), "sample": (164, 210),
                },
                "tail": {
                    "parent": "torso", "order": 12,
                    "pivot": (236.0, 378.0),
                    # Pure blazing flame tail — stops cleanly before hind leg/paw (no red scrap at bottom-right!)
                    "poly": [(16, 206), (148, 216), (222, 314), (244, 374), (218, 434), (36, 442)],
                    "sub_parts": ["scarf_back"],
                    "cap": (232, 378, 16, 14), "sample": (132, 360),
                },
                "arm_front": {
                    "parent": "torso", "order": 18,
                    "pivot": (356.0, 270.0),
                    "poly": [(348, 250), (416, 192), (484, 194), (484, 290), (356, 294)],
                    "sub_parts": ["head", "scarf_front"],
                    "cap": (356, 270, 14, 12), "sample": (408, 252),
                },
                "leg_back": {
                    "parent": "root", "order": 22,
                    "pivot": (268.0, 378.0),
                    "poly": [(222, 368), (294, 368), (290, 496), (216, 496)],
                    "sub_parts": ["tail"],
                    "cap": (266, 378, 18, 16), "sample": (252, 424),
                },
                "leg_front": {
                    "parent": "root", "order": 26,
                    "pivot": (324.0, 368.0),
                    "poly": [(298, 352), (382, 352), (398, 464), (318, 464)],
                    "sub_parts": ["scarf_front"],
                    "cap": (324, 368, 18, 16), "sample": (350, 384),
                },
                "head": {
                    "parent": "torso", "order": 42,
                    "pivot": (304.0, 240.0),
                    "poly": [(190, 24), (410, 24), (412, 236), (344, 256), (254, 252), (196, 204)],
                    "cap": (304, 238, 18, 14), "sample": (306, 184),
                },
                "scarf_front": {
                    "parent": "torso", "order": 48,
                    "pivot": (352.0, 286.0),
                    "poly": [(352, 266), (470, 322), (470, 420), (402, 412), (384, 344), (344, 296)],
                    "cap": (354, 286, 12, 10), "sample": (418, 344),
                },
            },
            # Solid intact furry torso + belly — ZERO chin echo, ZERO horizontal leg subtraction slit!
            "torso_poly": [(204, 238), (366, 238), (370, 392), (304, 412), (236, 404), (204, 336)],
            "torso_caps": [(296, 256, 22, 12), (294, 364, 32, 20)],
            "torso_sub_full": ["head", "tail", "scarf_back", "scarf_front"],
            "torso_sub_dist": [],
        },

        # 5. 磐石守卫 (pet_009, earth, faces front-right, twin-fist seismic stone golem)
        "pet_earth": {
            "archetype": "EarthTwinSlam",
            "element": "earth",
            "facing_right": True,
            "ground_y": 486.0,
            "torso_pivot": (276.0, 348.0),
            "torso_order": 30,
            "eyes": [(258.0, 168.0, 22.0, 16.0), (314.0, 168.0, 20.0, 16.0)],
            "eyelid_sample": (278.0, 134.0),
            "parts": {
                "leg_back": {
                    "parent": "root", "order": 20,
                    "pivot": (204.0, 376.0),
                    "poly": [(122, 360), (242, 360), (242, 424), (218, 496), (122, 496)],
                    "cap": (204, 376, 22, 18), "sample": (184, 424),
                },
                "leg_front": {
                    "parent": "root", "order": 24,
                    "pivot": (324.0, 376.0),
                    "poly": [(290, 360), (402, 360), (406, 496), (298, 496)],
                    "cap": (324, 376, 22, 18), "sample": (348, 424),
                },
                "head": {
                    "parent": "torso", "order": 38,
                    "pivot": (276.0, 224.0),
                    "poly": [(194, 86), (348, 86), (348, 224), (278, 244), (196, 228)],
                    "cap": (276, 222, 24, 16), "sample": (276, 178),
                },
                "arm_back": {
                    "parent": "torso", "order": 46,
                    "pivot": (190.0, 268.0),
                    # Follow rounded stone shoulder contour tightly — zero vertical torso chunk!
                    "poly": [(22, 66), (192, 72), (198, 198), (212, 256), (200, 326), (26, 326)],
                    "sub_parts": ["head"],
                    "cap": (190, 268, 22, 20), "sample": (132, 250),
                },
                "arm_front": {
                    "parent": "torso", "order": 48,
                    "pivot": (364.0, 282.0),
                    "poly": [(356, 108), (496, 108), (496, 336), (366, 338), (348, 248)],
                    "sub_parts": ["head"],
                    "cap": (364, 282, 22, 20), "sample": (418, 246),
                },
            },
            # Solid rune stone chest behind both shoulders (zero ghost arm echoes!)
            "torso_poly": [(190, 210), (364, 210), (368, 408), (186, 408)],
            "torso_caps": [(208, 268, 20, 18), (350, 282, 20, 18), (272, 366, 46, 22)],
            "torso_sub_full": ["head"],
            "torso_sub_dist": [("arm_back", 24.0), ("arm_front", 24.0)],
        },

        # 6. 竹甲巨魁 (Boss, enemy facing LEFT — 完整无缺头部 + 独立握拳臂 + 拳心子骨骼狼牙棒!)
        "boss_main": {
            "archetype": "BossClubSlam",
            "element": "wood",
            "facing_right": False,
            "ground_y": 492.0,
            "torso_pivot": (278.0, 358.0),
            "torso_order": 30,
            "eyes": [(234.0, 198.0, 22.0, 14.0), (288.0, 198.0, 22.0, 14.0)],
            "eyelid_sample": (262.0, 166.0),
            "parts": {
                "leg_front": {
                    "parent": "root", "order": 20,
                    "pivot": (220.0, 408.0),
                    "poly": [(154, 402), (256, 402), (262, 498), (154, 498)],
                    "cap": (220, 412, 22, 18), "sample": (216, 448),
                },
                "leg_back": {
                    "parent": "root", "order": 24,
                    "pivot": (346.0, 408.0),
                    "poly": [(306, 402), (416, 402), (420, 498), (308, 498)],
                    "cap": (346, 412, 22, 18), "sample": (356, 448),
                },
                # 100% 完整无缺头部（紧贴发际线外轮廓，绝不被棒槌减掉半边颅骨！）
                "head": {
                    "parent": "torso", "order": 40,
                    "pivot": (270.0, 246.0),
                    "poly": [
                        (188, 174), (202, 148), (212, 126), (242, 112), (274, 108),
                        (284, 88), (318, 70), (368, 84), (364, 152), (348, 174),
                        (356, 198), (332, 232), (312, 266), (226, 266), (200, 232),
                    ],
                    "cap": (270, 246, 24, 18), "sample": (264, 198),
                },
                # 右臂（观众左侧）：仅含绿尖肩甲 + 肱二头肌 + 绿护腕 + 握拳，紧贴指节绝不夹带棒柄碎屑与竹胸甲！
                "arm_front": {
                    "parent": "torso", "order": 50,
                    "pivot": (192.0, 264.0),
                    "poly": [
                        (154, 210), (202, 206), (204, 272), (194, 298),
                        (152, 308), (108, 298), (96, 254), (102, 202),
                        (128, 174), (158, 184), (160, 222),
                    ],
                    "sub_parts": ["head"],
                    "cap": (192, 264, 18, 18), "sample": (176, 278),
                },
                # 独立狼牙棒（挂在 arm_front 拳心 (126, 206) 下！order=36 位于拳头后、头部后、躯干前，自动重建木柄连续段！）
                "club": {
                    "parent": "arm_front", "order": 36,
                    "pivot": (126.0, 206.0),
                    "poly": [
                        (56, 244), (124, 182), (274, 18), (324, 38), (318, 92),
                        (246, 154), (158, 224), (86, 274), (56, 260),
                    ],
                    "sub_parts": ["head", "arm_front"],
                    "post_fn": reconstruct_boss_club,
                    "cap": None, "sample": (220, 118),
                },
                # 左臂（观众右侧）
                "arm_back": {
                    "parent": "torso", "order": 45,
                    "pivot": (336.0, 256.0),
                    "poly": [(314, 186), (398, 172), (458, 272), (456, 388), (370, 392), (350, 326), (318, 286)],
                    "sub_parts": ["head"],
                    "cap": (336, 256, 18, 18), "sample": (396, 314),
                },
            },
            # 实心竹甲胸腹 + 绳带 + 竹甲战裙（内收双肩避让肩甲，绝无双肩重影！）
            "torso_poly": [(192, 224), (344, 224), (376, 434), (168, 434)],
            "torso_caps": [(202, 266, 18, 18), (332, 266, 18, 18), (278, 398, 52, 22)],
            "torso_sub_full": ["head"],
            "torso_sub_dist": [("arm_front", 18.0), ("arm_back", 18.0)],
        },
    }


def eval_pose(archetype: str, state: str):
    """骨盆锚定多级 FK 姿态（与 Unity PetRigView.cs 100% 同一套符号与数值，Y 向上正、+Rot=CCW）。"""
    p = {
        "root": (0.0, 0.0, 0.0, 1.0, 1.0),
        "torso": (0.0, 0.0, 0.0, 1.0, 1.0),
        "head": (0.0, 0.0, 0.0, 1.0, 1.0),
        "arm_front": (0.0, 0.0, 0.0, 1.0, 1.0),
        "arm_back": (0.0, 0.0, 0.0, 1.0, 1.0),
        "club": (0.0, 0.0, 0.0, 1.0, 1.0),
        "arm_bow": (0.0, 0.0, 0.0, 1.0, 1.0),
        "arm_draw": (0.0, 0.0, 0.0, 1.0, 1.0),
        "leg_front": (0.0, 0.0, 0.0, 1.0, 1.0),
        "leg_back": (0.0, 0.0, 0.0, 1.0, 1.0),
        "tail": (0.0, 0.0, 0.0, 1.0, 1.0),
        "wing_near": (0.0, 0.0, 0.0, 1.0, 1.0),
        "wing_far": (0.0, 0.0, 0.0, 1.0, 1.0),
        "scarf_back": (0.0, 0.0, 0.0, 1.0, 1.0),
        "scarf_front": (0.0, 0.0, 0.0, 1.0, 1.0),
    }
    if state == "rest":
        return p
    if state in ("idle_a", "idle_b"):
        sgn = 1.0 if state == "idle_a" else -1.0
        p["torso"] = (2.2 * sgn, 0.0, 4.2 * sgn, 1.0 + 0.018 * sgn, 1.0 - 0.015 * sgn)
        p["head"] = (-3.2 * sgn, 0.0, 1.2 * sgn, 1.0, 1.0)
        p["tail"] = (14.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        p["scarf_back"] = (14.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        p["scarf_front"] = (-12.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        p["wing_near"] = (24.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        p["wing_far"] = (-22.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        if archetype == "DragonBreath":
            p["root"] = (0.0, 0.0, 16.0 + 9.0 * sgn, 1.0, 1.0)
            p["torso"] = (3.5 * sgn, 0.0, 2.5 * sgn, 1.0, 1.0)
        elif archetype == "BowVolley":
            p["arm_bow"] = (4.5 * sgn, 0.0, 1.5 * sgn, 1.0, 1.0)
            p["arm_draw"] = (-4.0 * sgn, -3.0 * abs(sgn), 0.0, 1.0, 1.0)
        elif archetype == "EarthTwinSlam":
            p["torso"] = (1.8 * sgn, 0.0, 4.5 * sgn, 1.0 + 0.018 * sgn, 1.0 - 0.018 * sgn)
            p["arm_back"] = (6.0 * sgn, 0.0, 3.0 * sgn, 1.0, 1.0)
            p["arm_front"] = (-6.0 * sgn, 0.0, 3.0 * sgn, 1.0, 1.0)
        elif archetype == "BossClubSlam":
            # 沉稳扛棒呼吸：绝不下垂、绝不挡脸！
            p["torso"] = (-2.4 * sgn, 0.0, 4.2 * sgn, 1.0 + 0.016 * sgn, 1.0 - 0.014 * sgn)
            p["head"] = (2.8 * sgn, 0.0, 1.0 * sgn, 1.0, 1.0)
            p["arm_front"] = (-3.5 * sgn, 0.0, 2.5 * sgn, 1.0, 1.0)
            p["club"] = (-2.5 * sgn, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (6.0 * sgn, 0.0, 0.0, 1.0, 1.0)
        else:
            p["arm_front"] = (7.5 * sgn, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (-6.5 * sgn, 0.0, 0.0, 1.0, 1.0)
        return p

    if state == "windup":
        if archetype == "MeleeCharge":
            p["root"] = (0.0, -16.0, -4.0, 1.04, 0.94)
            p["torso"] = (12.0, -2.0, -2.0, 1.0, 1.0)
            p["head"] = (-12.0, 0.0, -2.0, 1.0, 1.0)
            p["arm_front"] = (24.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (-18.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_front"] = (-12.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_back"] = (12.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "BowVolley":
            p["root"] = (0.0, -8.0, -2.0, 1.0, 1.0)
            p["torso"] = (7.0, 0.0, -2.0, 1.0, 1.0)
            p["head"] = (-5.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_bow"] = (10.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_draw"] = (8.0, -10.0, 2.0, 1.0, 1.0)
            p["tail"] = (-16.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "DragonBreath":
            p["root"] = (0.0, -14.0, 26.0, 1.0, 1.0)
            p["torso"] = (12.0, 0.0, 0.0, 1.0, 1.0)
            p["head"] = (14.0, 0.0, 0.0, 1.0, 1.0)
            p["wing_near"] = (-28.0, 0.0, 0.0, 1.0, 1.0)
            p["wing_far"] = (26.0, 0.0, 0.0, 1.0, 1.0)
            p["tail"] = (-20.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "FireStormCast":
            p["root"] = (0.0, -8.0, 18.0, 0.96, 1.05)
            p["torso"] = (10.0, 0.0, 0.0, 1.0, 1.0)
            p["head"] = (8.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_front"] = (24.0, 0.0, 0.0, 1.0, 1.0)
            p["tail"] = (22.0, 0.0, 0.0, 1.0, 1.0)
            p["scarf_back"] = (20.0, 0.0, 0.0, 1.0, 1.0)
            p["scarf_front"] = (-20.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "EarthTwinSlam":
            # 霸气双臂外张高举蓄力（绝不往里盖住自己眼睛！）
            p["root"] = (0.0, 0.0, 10.0, 0.96, 1.06)
            p["torso"] = (4.0, 0.0, 4.0, 1.0, 1.0)
            p["head"] = (6.0, 0.0, 2.0, 1.0, 1.0)
            p["arm_back"] = (18.0, -6.0, 10.0, 1.0, 1.0)
            p["arm_front"] = (-18.0, 6.0, 10.0, 1.0, 1.0)
        elif archetype == "BossClubSlam":
            # 蓄力高举过顶后仰：手臂顺时针高举(-24°)，棒槌高扬(+28° -> 挺拔斜指上方)，全脸威严显露！
            p["root"] = (0.0, 12.0, 6.0, 1.0, 1.04)
            p["torso"] = (-10.0, 0.0, 3.0, 1.0, 1.0)
            p["head"] = (8.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_front"] = (-24.0, 0.0, 10.0, 1.0, 1.0)
            p["club"] = (28.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (18.0, 0.0, 0.0, 1.0, 1.0)
        return p

    if state == "strike":
        if archetype == "MeleeCharge":
            p["root"] = (0.0, 26.0, 4.0, 1.06, 0.95)
            p["torso"] = (-14.0, 4.0, -2.0, 1.0, 1.0)
            p["head"] = (-14.0, 4.0, -3.0, 1.0, 1.0)
            p["arm_front"] = (-22.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (28.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_front"] = (18.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_back"] = (-18.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "BowVolley":
            p["root"] = (0.0, 10.0, 0.0, 1.0, 1.0)
            p["torso"] = (-6.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_bow"] = (-6.0, 2.0, 0.0, 1.0, 1.0)
            p["arm_draw"] = (-12.0, 4.0, 0.0, 1.0, 1.0)
            p["tail"] = (20.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "DragonBreath":
            p["root"] = (0.0, 16.0, 10.0, 1.05, 0.96)
            p["torso"] = (-12.0, 0.0, 0.0, 1.0, 1.0)
            p["head"] = (-14.0, 4.0, 0.0, 1.0, 1.0)
            p["wing_near"] = (32.0, 0.0, 0.0, 1.0, 1.0)
            p["wing_far"] = (-30.0, 0.0, 0.0, 1.0, 1.0)
            p["tail"] = (20.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "FireStormCast":
            p["root"] = (0.0, 18.0, 22.0, 1.04, 0.96)
            p["torso"] = (-12.0, 0.0, 0.0, 1.0, 1.0)
            p["head"] = (-6.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_front"] = (-20.0, 4.0, 0.0, 1.0, 1.0)
            p["tail"] = (-22.0, 0.0, 0.0, 1.0, 1.0)
            p["scarf_back"] = (-16.0, 0.0, 0.0, 1.0, 1.0)
            p["scarf_front"] = (22.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_front"] = (14.0, 0.0, 0.0, 1.0, 1.0)
            p["leg_back"] = (-16.0, 0.0, 0.0, 1.0, 1.0)
        elif archetype == "EarthTwinSlam":
            # 双拳重砸震地（不挡胸口金符）
            p["root"] = (0.0, 8.0, -10.0, 1.08, 0.90)
            p["torso"] = (-8.0, 0.0, -4.0, 1.0, 1.0)
            p["head"] = (-8.0, 0.0, -2.0, 1.0, 1.0)
            p["arm_back"] = (-14.0, 4.0, -14.0, 1.0, 1.0)
            p["arm_front"] = (14.0, -4.0, -14.0, 1.0, 1.0)
        elif archetype == "BossClubSlam":
            # 泰山压顶前挥重砸：躯干前倾(+12°)，握拳稳前送(+6°)，棒槌绕拳心向前猛劈(+74° -> 朝左前昂扬重击，绝不垂地！)
            p["root"] = (0.0, -18.0, -8.0, 1.08, 0.92)
            p["torso"] = (12.0, -2.0, -2.0, 1.0, 1.0)
            p["head"] = (-6.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_front"] = (6.0, -8.0, 2.0, 1.0, 1.0)
            p["club"] = (74.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (-22.0, 0.0, 0.0, 1.0, 1.0)
        return p

    if state == "hit":
        sign = -1.0 if archetype != "BossClubSlam" else 1.0
        p["root"] = (0.0, sign * 16.0, 0.0, 0.94, 1.06)
        p["torso"] = (sign * -10.0, 0.0, -2.0, 1.0, 1.0)
        p["head"] = (sign * -12.0, 0.0, 0.0, 1.0, 1.0)
        if archetype == "BossClubSlam":
            p["arm_front"] = (-10.0, 0.0, 2.0, 1.0, 1.0)
            p["club"] = (-6.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (14.0, 0.0, 0.0, 1.0, 1.0)
        else:
            p["arm_front"] = (sign * -18.0, 0.0, 0.0, 1.0, 1.0)
            p["arm_back"] = (sign * 16.0, 0.0, 0.0, 1.0, 1.0)
        p["wing_near"] = (-24.0, 0.0, 0.0, 1.0, 1.0)
        p["wing_far"] = (22.0, 0.0, 0.0, 1.0, 1.0)
        return p
    return p


def render_assembled_pose(rig_entry, part_imgs, state: str, size=240):
    """用与 Unity PetRigView.cs 完全等价的多级父子 FK 数学渲染装配姿态（Y 向上正、+Rot=CCW）。"""
    canvas = Image.new("RGBA", (512, 512), (0, 0, 0, 0))
    poses = eval_pose(rig_entry["archetype"], state)
    r_rot, r_dx, r_dy, r_sx, r_sy = poses["root"]
    ground_y = rig_entry["groundY"]

    # World bone transforms in Unity-style root space (origin = (256, ground_y), +Y up, +Rot CCW)
    world = {"root": (0.0, 0.0, 0.0, 1.0, 1.0)}
    parts = rig_entry["parts"]

    def resolve_bone(name):
        if name in world:
            return world[name]
        pm = parts[name]
        par_name = pm["parent"]
        px, py, prot, psx, psy = resolve_bone(par_name)
        ox, oy = pm["offsetPx"]
        # Rotate rest offset by parent world transform
        rad = math.radians(prot)
        ca, sa = math.cos(rad), math.sin(rad)
        sox, soy = ox * psx, oy * psy
        rx = sox * ca - soy * sa
        ry = sox * sa + soy * ca
        b_rot, b_dx, b_dy, b_sx, b_sy = poses.get(name, (0.0, 0.0, 0.0, 1.0, 1.0))
        wx = px + rx + b_dx
        wy = py + ry + b_dy
        world[name] = (wx, wy, prot + b_rot, psx * b_sx, psy * b_sy)
        return world[name]

    for pname in parts:
        resolve_bone(pname)

    # Render in exact Painter Z-order (SortOrder ascending)
    ordered = sorted(parts.items(), key=lambda kv: kv[1]["order"])
    rrad = math.radians(r_rot)
    rca, rsa = math.cos(rrad), math.sin(rrad)

    for pname, pm in ordered:
        img = part_imgs[pname]
        px_u, py_u = pm["pivot"]
        local_piv_x = px_u * img.width
        local_piv_y = (1.0 - py_u) * img.height

        bx, by, brot, bsx, bsy = world[pname]
        # Apply root transform around (0, 0) = (256, ground_y)
        sbx, sby = bx * r_sx, by * r_sy
        fx = sbx * rca - sby * rsa + r_dx
        fy = sbx * rsa + sby * rca + r_dy
        total_rot = r_rot + brot
        sx, sy = r_sx * bsx, r_sy * bsy

        # Convert Unity root-space (+Y up) to PIL canvas-space (+Y down)
        cx_pil = 256.0 + fx
        cy_pil = ground_y - fy

        sw = max(1, int(round(img.width * sx)))
        sh = max(1, int(round(img.height * sy)))
        scaled = img.resize((sw, sh), Image.Resampling.BICUBIC)
        lp_x, lp_y = local_piv_x * sx, local_piv_y * sy

        diag = int(math.ceil(math.hypot(sw, sh))) + 8
        half = diag // 2
        tmp = Image.new("RGBA", (diag, diag), (0, 0, 0, 0))
        tmp.paste(scaled, (int(round(half - lp_x)), int(round(half - lp_y))), scaled)
        # PIL rotate(+angle) is CCW — matches Unity +Z rotation!
        rot_im = tmp.rotate(total_rot, resample=Image.Resampling.BICUBIC, expand=False)
        canvas.alpha_composite(rot_im, (int(round(cx_pil - half)), int(round(cy_pil - half))))

    return canvas.resize((size, size), Image.Resampling.LANCZOS)


def process_all():
    PARTS_ROOT.mkdir(parents=True, exist_ok=True)
    QA_DIR.mkdir(parents=True, exist_ok=True)
    DOCS_QA_DIR.mkdir(parents=True, exist_ok=True)
    specs = build_rig_specs()
    manifest = {}
    all_part_rows = []
    motion_rows = []

    for rig_id, spec in specs.items():
        src_path = MASTERS_DIR / f"{rig_id}.png"
        im = Image.open(src_path).convert("RGBA")
        w, h = im.size
        arr = np.asarray(im, dtype=np.float32)

        rig_out = PARTS_ROOT / rig_id
        rig_out.mkdir(parents=True, exist_ok=True)
        # Clean stale PNGs if any part set changed
        keep_files = {"full.png", "torso.png"} | {f"{k}.png" for k in spec["parts"].keys()}
        for old_p in rig_out.glob("*.png"):
            if old_p.name not in keep_files:
                old_p.unlink()
        im.save(rig_out / "full.png", optimize=True)

        ground_y = spec["ground_y"]
        torso_piv = spec["torso_pivot"]

        # Master pivot table for multi-level parent offsets
        master_pivots = {"root": (256.0, ground_y), "torso": torso_piv}
        for pname, pdef in spec["parts"].items():
            master_pivots[pname] = pdef["pivot"]

        raw_masks = {}
        for pname, pdef in spec["parts"].items():
            raw_masks[pname] = poly_mask((w, h), pdef["poly"], feather=1.1)

        limb_masks = {}
        part_meta = {}
        part_imgs = {}
        preview_tiles = []

        for pname, pdef in spec["parts"].items():
            m = raw_masks[pname].copy()
            for sub_p in pdef.get("sub_parts", []):
                if sub_p in raw_masks:
                    m = np.clip(m * (1.0 - raw_masks[sub_p]), 0.0, 1.0)
            limb_masks[pname] = m
            piv = pdef["pivot"]

            caps = []
            if pdef.get("cap") is not None:
                cx, cy, rx, ry = pdef["cap"]
                sx, sy = pdef["sample"]
                col = sample_median_color(arr, sx, sy, r=14)
                caps.append((cx, cy, rx, ry, col, 0.14))

            crop_img, norm_piv, (cw, ch) = extract_part(
                arr, m, piv, caps, pad=6,
                post_fn=pdef.get("post_fn"),
                keep_secondary_ratio=pdef.get("keep_secondary_ratio", 0.35),
            )
            crop_img.save(rig_out / f"{pname}.png", optimize=True)
            part_imgs[pname] = crop_img

            parent = pdef["parent"]
            par_piv = master_pivots[parent]
            off_x = round(piv[0] - par_piv[0], 2)
            off_y = round(par_piv[1] - piv[1], 2)

            part_meta[pname] = {
                "artPath": f"images/rigs/{rig_id}/{pname}.png",
                "parent": parent,
                "order": pdef["order"],
                "pivot": list(norm_piv),
                "sizePx": [cw, ch],
                "offsetPx": [off_x, off_y],
                "master_pivot_px": [piv[0], piv[1]],
            }
            preview_tiles.append((pname, crop_img, norm_piv))

        # Torso extraction (solid underlying body silhouette — zero hollow slits!)
        t_mask = poly_mask((w, h), spec["torso_poly"], feather=1.3)
        for sub_k in spec.get("torso_sub_full", []):
            if sub_k in limb_masks:
                t_mask = np.clip(t_mask * (1.0 - limb_masks[sub_k]), 0.0, 1.0)
        for (sub_k, keep_r) in spec.get("torso_sub_dist", []):
            if sub_k in limb_masks:
                piv = spec["parts"][sub_k]["pivot"]
                keep_joint = circle_mask((w, h), piv[0], piv[1], keep_r, feather=6.0)
                cut_m = np.clip(limb_masks[sub_k] * (1.0 - keep_joint), 0.0, 1.0)
                t_mask = np.clip(t_mask * (1.0 - cut_m), 0.0, 1.0)

        t_caps = []
        for (cx, cy, rx, ry) in spec["torso_caps"]:
            col = sample_median_color(arr, torso_piv[0], torso_piv[1] - 20, r=24)
            t_caps.append((cx, cy, rx, ry, col, 0.10))

        torso_img, torso_norm_piv, (tcw, tch) = extract_part(arr, t_mask, torso_piv, t_caps, pad=6)
        torso_img.save(rig_out / "torso.png", optimize=True)
        part_imgs["torso"] = torso_img
        part_meta["torso"] = {
            "artPath": f"images/rigs/{rig_id}/torso.png",
            "parent": "root",
            "order": spec["torso_order"],
            "pivot": list(torso_norm_piv),
            "sizePx": [tcw, tch],
            "offsetPx": [round(torso_piv[0] - 256.0, 2), round(ground_y - torso_piv[1], 2)],
            "master_pivot_px": [torso_piv[0], torso_piv[1]],
        }
        preview_tiles.insert(0, ("torso", torso_img, torso_norm_piv))

        esx, esy = spec["eyelid_sample"]
        lid_rgb = [int(round(v)) for v in sample_median_color(arr, esx, esy, r=12)]
        head_piv = spec["parts"]["head"]["pivot"]
        eyes_rel = []
        for (ex, ey, ew, eh) in spec["eyes"]:
            eyes_rel.append([round(ex - head_piv[0], 1), round(head_piv[1] - ey, 1), ew, eh])

        manifest[rig_id] = {
            "archetype": spec["archetype"],
            "element": spec["element"],
            "facingRight": spec["facing_right"],
            "sourceSize": [w, h],
            "groundY": ground_y,
            "torso_pivot_px": list(torso_piv),
            "eyelidRgb": lid_rgb,
            "eyesRelHeadPx": eyes_rel,
            "parts": part_meta,
        }
        all_part_rows.append((rig_id, preview_tiles))

        states = ["orig", "rest", "idle_a", "idle_b", "windup", "strike", "hit"]
        row_imgs = []
        for st in states:
            if st == "orig":
                row_imgs.append((st, im.resize((220, 220), Image.Resampling.LANCZOS)))
            else:
                row_imgs.append((st, render_assembled_pose(manifest[rig_id], part_imgs, st, size=220)))
        motion_rows.append((rig_id, row_imgs))
        print(f"[OK] {rig_id:10s}: {len(part_meta)} parts cut, cleaned & motion-tested")

    OUT_JSON.write_text(json.dumps(manifest, indent=2, ensure_ascii=False), encoding="utf-8")

    max_cols = max(len(r[1]) for r in all_part_rows)
    tw, th = 190, 190
    p_sheet = Image.new("RGB", (tw * max_cols, th * len(all_part_rows)), (28, 34, 48))
    pd = ImageDraw.Draw(p_sheet)
    for r_idx, (rig_id, tiles) in enumerate(all_part_rows):
        for c_idx, (pname, pimg, (npx, npy)) in enumerate(tiles):
            sc = min((tw - 20) / max(1, pimg.width), (th - 34) / max(1, pimg.height))
            rz = pimg.resize((max(1, int(pimg.width * sc)), max(1, int(pimg.height * sc))), Image.Resampling.LANCZOS)
            ox = c_idx * tw + (tw - rz.width) // 2
            oy = r_idx * th + 24 + (th - 28 - rz.height) // 2
            p_sheet.paste(rz, (ox, oy), rz)
            cx = ox + int(npx * rz.width)
            cy = oy + int((1.0 - npy) * rz.height)
            pd.line((cx - 7, cy, cx + 7, cy), fill=(255, 70, 70), width=2)
            pd.line((cx, cy - 7, cx, cy + 7), fill=(255, 70, 70), width=2)
            pd.rectangle((c_idx * tw, r_idx * th, (c_idx + 1) * tw - 1, (r_idx + 1) * th - 1), outline=(54, 68, 88), width=1)
            pd.text((c_idx * tw + 6, r_idx * th + 4), f"{rig_id}:{pname}", fill=(240, 232, 180))
    p_sheet.save(QA_DIR / "parts_overview.png")
    p_sheet.save(DOCS_QA_DIR / "v2_4_all_rigs_fixed_parts.jpg", quality=92)

    mw, mh = 220, 244
    m_sheet = Image.new("RGB", (mw * 7, mh * len(motion_rows)), (22, 30, 42))
    md = ImageDraw.Draw(m_sheet)
    for r_idx, (rig_id, cols) in enumerate(motion_rows):
        for c_idx, (st, rim) in enumerate(cols):
            ox, oy = c_idx * mw, r_idx * mh
            gy_draw = oy + 22 + int((manifest[rig_id]["groundY"] / 512.0) * 220)
            md.line((ox + 16, gy_draw, ox + mw - 16, gy_draw), fill=(68, 96, 120), width=1)
            m_sheet.paste(rim, (ox, oy + 22), rim)
            md.rectangle((ox, oy, ox + mw - 1, oy + mh - 1), outline=(44, 58, 78), width=1)
            label = f"{rig_id} | {st}" if c_idx == 0 else st
            md.text((ox + 8, oy + 4), label, fill=(255, 240, 190) if st in ("windup", "strike") else (180, 224, 245))
    m_sheet.save(QA_DIR / "motion_qa_6rigs.png")
    m_sheet.save(DOCS_QA_DIR / "v2_4_all_rigs_fixed_motion.jpg", quality=92)

    write_cs_catalog(manifest)
    print(f"[OK] QA sheets saved to {DOCS_QA_DIR}")


def write_cs_catalog(manifest):
    lines = [
        "// Auto-generated by tools/pet_rig_pipeline/cut_pet_rigs.py (v3) — DO NOT EDIT BY HAND",
        "using System;",
        "using System.Collections.Generic;",
        "using UnityEngine;",
        "",
        "namespace PetTower.UI.Battle",
        "{",
        "    public enum PetRigArchetype",
        "    {",
        "        Generic = 0,",
        "        MeleeCharge = 1,",
        "        BowVolley = 2,",
        "        DragonBreath = 3,",
        "        FireStormCast = 4,",
        "        EarthTwinSlam = 5,",
        "        BossClubSlam = 6,",
        "    }",
        "",
        "    public struct PetPartSpec",
        "    {",
        "        public string Name;",
        "        public string ArtPath;",
        "        public string Parent;",
        "        public int SortOrder;",
        "        public Vector2 Pivot;",
        "        public Vector2 SizePx;",
        "        public Vector2 OffsetPx;",
        "    }",
        "",
        "    public struct PetEyeBlinkSpec",
        "    {",
        "        public Vector2 OffsetFromHeadPivotPx;",
        "        public Vector2 SizePx;",
        "    }",
        "",
        "    public sealed class PetRigSpec",
        "    {",
        "        public string RigId;",
        "        public PetRigArchetype Archetype;",
        "        public string Element;",
        "        public bool FacingRight;",
        "        public float SourceSize;",
        "        public float GroundY;",
        "        public Color32 EyelidColor;",
        "        public PetEyeBlinkSpec[] Eyes;",
        "        public PetPartSpec[] Parts;",
        "    }",
        "",
        "    /// <summary>Style A 国风仙侠多部件骨骼装配目录（支持多级父子 FK，如 boss_main: torso -> arm_front -> club）。</summary>",
        "    public static class PetRigCatalog",
        "    {",
        "        public static readonly Dictionary<string, string> EntityToRigId = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)",
        "        {",
        '            { "pet_001", "pet_metal" },',
        '            { "pet_003", "pet_wood" },',
        '            { "pet_006", "pet_water" },',
        '            { "pet_007", "pet_fire" },',
        '            { "pet_009", "pet_earth" },',
        '            { "enemy_bamboo_tyrant_wood", "boss_main" },',
        '            { "enemy_boss_wood", "boss_main" },',
        '            { "boss_main", "boss_main" },',
        "        };",
        "",
        "        public static readonly Dictionary<string, PetRigSpec> Rigs = new Dictionary<string, PetRigSpec>(StringComparer.OrdinalIgnoreCase)",
        "        {",
    ]

    for rig_id, entry in manifest.items():
        r, g, b = entry["eyelidRgb"]
        facing = "true" if entry["facingRight"] else "false"
        lines.append(f'            ["{rig_id}"] = new PetRigSpec')
        lines.append("            {")
        lines.append(f'                RigId = "{rig_id}",')
        lines.append(f'                Archetype = PetRigArchetype.{entry["archetype"]},')
        lines.append(f'                Element = "{entry["element"]}",')
        lines.append(f'                FacingRight = {facing},')
        lines.append(f'                SourceSize = 512f,')
        lines.append(f'                GroundY = {entry["groundY"]:.1f}f,')
        lines.append(f'                EyelidColor = new Color32({r}, {g}, {b}, 248),')
        lines.append("                Eyes = new[]")
        lines.append("                {")
        for (ex, ey, ew, eh) in entry["eyesRelHeadPx"]:
            lines.append(f"                    new PetEyeBlinkSpec {{ OffsetFromHeadPivotPx = new Vector2({ex:.1f}f, {ey:.1f}f), SizePx = new Vector2({ew:.1f}f, {eh:.1f}f) }},")
        lines.append("                },")
        lines.append("                Parts = new[]")
        lines.append("                {")
        ordered = sorted(entry["parts"].items(), key=lambda kv: kv[1]["order"])
        for pname, pm in ordered:
            px, py = pm["pivot"]
            sw, sh = pm["sizePx"]
            ox, oy = pm["offsetPx"]
            lines.append(
                f'                    new PetPartSpec {{ Name = "{pname}", ArtPath = "{pm["artPath"]}", Parent = "{pm["parent"]}", '
                f'SortOrder = {pm["order"]}, Pivot = new Vector2({px:.4f}f, {py:.4f}f), '
                f'SizePx = new Vector2({sw:.1f}f, {sh:.1f}f), OffsetPx = new Vector2({ox:.2f}f, {oy:.2f}f) }},'
            )
        lines.append("                },")
        lines.append("            },")

    lines.extend([
        "        };",
        "",
        "        public static bool TryGetPetRig(string petId, out PetRigSpec spec)",
        "        {",
        "            spec = null;",
        "            if (string.IsNullOrEmpty(petId)) return false;",
        "            if (EntityToRigId.TryGetValue(petId, out var rigId) && Rigs.TryGetValue(rigId, out spec))",
        "                return true;",
        "            return Rigs.TryGetValue(petId, out spec);",
        "        }",
        "",
        "        public static bool TryGetEnemyRig(string enemyId, bool isBoss, out PetRigSpec spec)",
        "        {",
        "            spec = null;",
        "            if (!string.IsNullOrEmpty(enemyId) && EntityToRigId.TryGetValue(enemyId, out var rigId) && Rigs.TryGetValue(rigId, out spec))",
        "                return true;",
        '            if (isBoss && Rigs.TryGetValue("boss_main", out spec))',
        "                return true;",
        "            return false;",
        "        }",
        "    }",
        "}",
        "",
    ])
    OUT_CS.parent.mkdir(parents=True, exist_ok=True)
    OUT_CS.write_text("\n".join(lines) + "\n", encoding="utf-8")
    print(f"[OK] Wrote {OUT_CS}")


if __name__ == "__main__":
    process_all()
