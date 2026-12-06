#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Style A 国风仙侠 · 顶级多部件骨骼动画 + FxUber 16帧体积特效 实机升级演示视频渲染器 (30fps, 15s)。

直接使用与 Unity 运行时 100% 同源的资产：
  - unity/Assets/Resources/Art/images/rigs/<rig_id>/<part>.png + rig_manifest.json
  - unity/Assets/Resources/Art/images/fx/{fx_sheet_explosion,fx_sheet_frost,fx_sheet_lightning,fx_talisman_ring,fx_slash_lut,fx_beam_lut,fx_petal_mote}.png
  - unity/Assets/ArtCdn/subpackages/pkg-scene/images/bg/battle_wood.jpg
输出：
  - docs/battle-art-demos/styleA_顶级骨骼动画升级版_15s.mp4
  - scratch/rig_qa/demo_keyframes_strip.jpg（4 个高光瞬间定格抽帧供视觉审核）
"""
import json
import math
import subprocess
from pathlib import Path
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFont

ROOT = Path(__file__).resolve().parents[2]
MANIFEST_PATH = ROOT / "tools" / "pet_rig_pipeline" / "rig_manifest.json"
ART_ROOT = ROOT / "unity" / "Assets" / "Resources" / "Art"
BG_PATH = ROOT / "unity" / "Assets" / "ArtCdn" / "subpackages" / "pkg-scene" / "images" / "bg" / "battle_wood.jpg"
ORB_DIR = ART_ROOT / "images" / "orb"
OUT_MP4 = ROOT / "docs" / "battle-art-demos" / "styleA_顶级骨骼动画升级版_15s.mp4"
QA_STRIP = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/rig_qa/demo_keyframes_strip.jpg")

W, H = 540, 960
FPS = 30
DUR = 15.0
FRAMES = int(FPS * DUR)
ARENA_H = 420  # Top 420px battle arena (proportional to 750x1334 -> 540x960!)

FONT_PATHS = [
    "/Users/huyi/dk_proj/xiaochu2/unity/Assets/Resources/Fonts/AlibabaPuHuiTi-Bold.ttf",
    "/System/Library/Fonts/PingFang.ttc",
    "/System/Library/Fonts/STHeiti Medium.ttc",
]


def load_font(size):
    for fp in FONT_PATHS:
        if Path(fp).exists():
            try:
                return ImageFont.truetype(fp, size)
            except Exception:
                pass
    return ImageFont.load_default()


def smoothstep(a, b, x):
    t = max(0.0, min(1.0, (x - a) / max(1e-5, b - a)))
    return t * t * (3.0 - 2.0 * t)


def ease_out_quint(t):
    t = max(0.0, min(1.0, t))
    return 1.0 - (1.0 - t) ** 5


def ease_in_out_cubic(t):
    t = max(0.0, min(1.0, t))
    return 4 * t * t * t if t < 0.5 else 1 - ((-2 * t + 2) ** 3) / 2


def lerp(a, b, t):
    return a + (b - a) * t


def blend_poses(a, b, t):
    out = {}
    keys = set(a.keys()) | set(b.keys())
    for k in keys:
        va = a.get(k, (0.0, 0.0, 0.0, 1.0, 1.0))
        vb = b.get(k, (0.0, 0.0, 0.0, 1.0, 1.0))
        out[k] = tuple(lerp(va[i], vb[i], t) for i in range(5))
    return out


def eval_living_idle(arch: str, t: float, phase: float):
    """60fps 灵动待机曲线：胸腹呼吸 + 头部反相点头 + 翅膀扇动 + 尾巴/丝带二阶飘动 + 武器晃动！"""
    wt = t * 3.2 + phase
    breath = math.sin(wt)
    breath_lag = math.sin(wt - 0.55)
    flutter = math.sin(t * 5.2 + phase)
    flutter2 = math.sin(t * 5.2 + phase - 0.8)

    p = {
        "root": (0.0, 0.0, 0.0, 1.0, 1.0),
        "torso": (breath * 2.4, 0.0, -breath * 4.5, 1.0 + breath * 0.018, 1.0 - breath * 0.015),
        "head": (-breath_lag * 3.8, 0.0, -breath_lag * 1.5, 1.0, 1.0),
        "arm_front": (breath_lag * 7.0, 0.0, 0.0, 1.0, 1.0),
        "arm_back": (-breath_lag * 6.0, 0.0, 0.0, 1.0, 1.0),
        "arm_bow": (math.sin(wt * 0.85) * 4.5, 0.0, -breath * 2.0, 1.0, 1.0),
        "arm_draw": (-math.sin(wt * 0.85) * 4.0, -abs(breath) * 3.0, 0.0, 1.0, 1.0),
        "leg_front": (0.0, 0.0, 0.0, 1.0, 1.0),
        "leg_back": (0.0, 0.0, 0.0, 1.0, 1.0),
        "tail": (math.sin(t * 4.4 + phase) * 16.0, 0.0, 0.0, 1.0, 1.0),
        "wing_near": (math.sin(t * 7.2 + phase) * 28.0, 0.0, 0.0, 1.0, 1.0),
        "wing_far": (-math.sin(t * 7.2 + phase - 0.25) * 26.0, 0.0, 0.0, 1.0, 1.0),
        "scarf_back": (flutter * 14.0 + 4.0, 0.0, 0.0, 1.0, 1.0),
        "scarf_front": (-flutter2 * 13.0 - 3.0, 0.0, 0.0, 1.0, 1.0),
    }
    if arch == "DragonBreath":
        hover = math.sin(t * 3.6 + phase)
        flap = math.sin(t * 7.2 + phase)
        p["root"] = (0.0, 0.0, -14.0 - hover * 10.0, 1.0, 1.0)
        p["torso"] = (hover * 4.0, 0.0, -flap * 3.0, 1.0, 1.0)
        p["head"] = (-hover * 5.0, 0.0, 0.0, 1.0, 1.0)
        p["tail"] = (math.sin(t * 4.2 + phase - 0.7) * 18.0, 0.0, 0.0, 1.0, 1.0)
    elif arch == "FireStormCast":
        hop = max(0.0, math.sin(t * 3.8 + phase)) ** 1.6
        p["root"] = (0.0, 0.0, -hop * 6.0, 1.0 - hop * 0.02, 1.0 + hop * 0.025)
        p["tail"] = (math.sin(t * 5.5 + phase) * 20.0, 0.0, 0.0, 1.0, 1.0)
        p["arm_front"] = (math.sin(t * 3.8 + phase - 0.4) * 11.0, 0.0, 0.0, 1.0, 1.0)
    elif arch == "EarthTwinSlam":
        heavy = math.sin(t * 2.2 + phase)
        p["torso"] = (heavy * 2.0, 0.0, -heavy * 5.5, 1.0 + heavy * 0.02, 1.0 - heavy * 0.02)
        p["arm_front"] = (-heavy * 9.0, 0.0, -heavy * 4.0, 1.0, 1.0)
        p["arm_back"] = (heavy * 9.0, 0.0, -heavy * 4.0, 1.0, 1.0)
    elif arch == "BossClubSlam":
        heave = math.sin(t * 2.5 + phase)
        p["torso"] = (-heave * 3.0, 0.0, -heave * 5.0, 1.0 + heave * 0.02, 1.0 - heave * 0.015)
        p["arm_front"] = (-heave * 11.0, 0.0, -heave * 3.0, 1.0, 1.0)
        p["arm_back"] = (heave * 8.0, 0.0, 0.0, 1.0, 1.0)
    return p


def eval_action_pose(arch: str, u: float, base_idle: dict):
    """4-Beat 攻击动作曲线 (u in 0..1): 0..0.30 蓄力 -> 0.30..0.44 2帧爆发释放 -> 0.44..0.64 顿帧滞留 -> 0.64..1.0 缓冲回位。"""
    from cut_pet_rigs import eval_pose as key_pose
    w = key_pose(arch, "windup")
    s = key_pose(arch, "strike")
    if u <= 0.0 or u >= 1.0:
        return base_idle
    if u < 0.30:
        k = ease_in_out_cubic(u / 0.30)
        return blend_poses(base_idle, w, k)
    if u < 0.44:
        k = ease_out_quint((u - 0.30) / 0.14)
        return blend_poses(w, s, k)
    if u < 0.64:
        # Hold explosive strike with tiny tremor
        vib = math.sin((u - 0.44) * 55.0) * 0.06
        return blend_poses(s, w, max(0.0, vib))
    k = ease_in_out_cubic((u - 0.64) / 0.36)
    return blend_poses(s, base_idle, k)


def apply_hit_flash(im: Image.Image, strength: float, tint=(255, 245, 220)):
    if strength <= 0.02:
        return im
    arr = np.asarray(im, np.float32)
    a = arr[:, :, 3:4]
    tr, tg, tb = tint
    arr[:, :, 0] = arr[:, :, 0] * (1.0 - strength) + tr * strength
    arr[:, :, 1] = arr[:, :, 1] * (1.0 - strength) + tg * strength
    arr[:, :, 2] = arr[:, :, 2] * (1.0 - strength) + tb * strength
    arr[:, :, 3:4] = a
    return Image.fromarray(np.clip(arr, 0, 255).astype(np.uint8))


def composite_additive(dst: Image.Image, src: Image.Image, xy, alpha_mul=1.0, tint=None):
    """真正的 Additive 叠加渲染（复刻 Unity PetTowerFxUber 辉光！）。"""
    x0, y0 = int(round(xy[0])), int(round(xy[1]))
    sw, sh = src.size
    dw, dh = dst.size
    ix0, iy0 = max(0, x0), max(0, y0)
    ix1, iy1 = min(dw, x0 + sw), min(dh, y0 + sh)
    if ix1 <= ix0 or iy1 <= iy0:
        return
    sx0, sy0 = ix0 - x0, iy0 - y0
    sx1, sy1 = sx0 + (ix1 - ix0), sy0 + (iy1 - iy0)

    s_crop = np.asarray(src.crop((sx0, sy0, sx1, sy1)), np.float32)
    d_crop = np.asarray(dst.crop((ix0, iy0, ix1, iy1)), np.float32)
    sa = (s_crop[:, :, 3:4] / 255.0) * alpha_mul
    rgb = s_crop[:, :, :3]
    if tint is not None:
        rgb = rgb * np.array(tint, np.float32)[None, None, :]
    out_rgb = np.clip(d_crop[:, :, :3] + rgb * sa, 0, 255)
    d_crop[:, :, :3] = out_rgb
    dst.paste(Image.fromarray(d_crop.astype(np.uint8)), (ix0, iy0))


class RigActor:
    def __init__(self, rig_id, spec, part_imgs, cx, ground_y, height_px, phase=0.0):
        self.rig_id = rig_id
        self.spec = spec
        self.part_imgs = part_imgs
        self.cx = cx
        self.ground_y = ground_y
        self.scale = height_px / 512.0
        self.phase = phase
        self.ordered = sorted(spec["parts"].items(), key=lambda kv: kv[1]["order"])
        self.t_piv = spec["torso_pivot_px"]
        self.root_origin = (256.0, spec["groundY"])

    def draw(self, canvas: Image.Image, t: float, world_dx=0.0, world_dy=0.0, action_u=0.0, hit_u=0.0, flash=0.0, flash_tint=(255, 245, 220), alpha_mul=1.0):
        from cut_pet_rigs import eval_pose as key_pose
        arch = self.spec["archetype"]
        pose = eval_living_idle(arch, t, self.phase)
        if action_u > 0.0:
            pose = eval_action_pose(arch, action_u, pose)
        if hit_u > 0.0:
            hp = key_pose(arch, "hit")
            k = math.sin(min(1.0, hit_u) * math.pi)
            pose = blend_poses(pose, hp, k)

        # Grounded contact shadow ellipse
        r_rot, r_dx, r_dy, r_sx, r_sy = pose["root"]
        t_rot, t_dx, t_dy, t_sx, t_sy = pose["torso"]
        sc = self.scale
        sh_x = self.cx + world_dx + r_dx * sc
        sh_y = self.ground_y + world_dy
        lift = max(0.0, -r_dy * sc)
        sh_w = int(max(24, (92 * sc) * max(0.65, 1.0 - lift / 120.0)))
        sh_h = int(max(8, (22 * sc) * max(0.65, 1.0 - lift / 120.0)))
        if alpha_mul >= 0.85:
            sh = Image.new("RGBA", (sh_w * 2, sh_h * 2), (0, 0, 0, 0))
            ImageDraw.Draw(sh).ellipse((0, 0, sh_w * 2 - 1, sh_h * 2 - 1), fill=(12, 22, 28, int(115 * max(0.45, 1.0 - lift / 90.0))))
            canvas.alpha_composite(sh, (int(sh_x - sh_w), int(sh_y - sh_h)))

        # Eye blink cycle (every ~3.3s, 110ms close)
        blink_cycle = (t + self.phase * 0.7) % 3.4
        blinking = 0.0 <= blink_cycle <= 0.11 and action_u <= 0.0 and hit_u <= 0.0

        def xf(px, py, ox, oy, deg, sx=1.0, sy=1.0):
            a = math.radians(deg)
            ca, sa = math.cos(a), math.sin(a)
            vx, vy = (px - ox) * sx, (py - oy) * sy
            return ox + vx * ca + vy * sa, oy - vx * sa + vy * ca

        for pname, pm in self.ordered:
            img = self.part_imgs[pname]
            px_u, py_u = pm["pivot"]
            lp_x = px_u * img.width
            lp_y = (1.0 - py_u) * img.height
            wx0, wy0 = pm["master_pivot_px"]
            p_rot, p_dx, p_dy, p_sx, p_sy = pose.get(pname, (0.0, 0.0, 0.0, 1.0, 1.0))

            if pname == "torso":
                lx, ly = wx0 + t_dx, wy0 + t_dy
                total_rot = r_rot + t_rot
                sx, sy = r_sx * t_sx, r_sy * t_sy
            elif pm["parent"] == "torso":
                ax, ay = xf(wx0, wy0, self.t_piv[0], self.t_piv[1], t_rot, t_sx, t_sy)
                lx, ly = ax + t_dx + p_dx, ay + t_dy + p_dy
                total_rot = r_rot + t_rot + p_rot
                sx, sy = r_sx * t_sx * p_sx, r_sy * t_sy * p_sy
            else:
                lx, ly = wx0 + p_dx, wy0 + p_dy
                total_rot = r_rot + p_rot
                sx, sy = r_sx * p_sx, r_sy * p_sy

            wx, wy = xf(lx, ly, self.root_origin[0], self.root_origin[1], r_rot, r_sx, r_sy)
            wx += r_dx
            wy += r_dy

            # Draw natural eyelids onto head during blink!
            work = img
            if pname == "head" and blinking and self.spec.get("eyesRelHeadPx"):
                work = img.copy()
                hd = ImageDraw.Draw(work)
                er, eg, eb = self.spec["eyelidRgb"]
                for (ex, ey, ew, eh) in self.spec["eyesRelHeadPx"]:
                    cx_e = lp_x + ex
                    cy_e = lp_y - ey
                    hd.ellipse((cx_e - ew * 0.55, cy_e - eh * 0.52, cx_e + ew * 0.55, cy_e + eh * 0.52), fill=(er, eg, eb, 246))
                    hd.arc((cx_e - ew * 0.52, cy_e - eh * 0.15, cx_e + ew * 0.52, cy_e + eh * 0.45), 10, 170, fill=(45, 28, 22, 240), width=3)

            sw = max(2, int(round(work.width * sc * sx)))
            sh = max(2, int(round(work.height * sc * sy)))
            scaled = work.resize((sw, sh), Image.Resampling.BILINEAR)
            if flash > 0.02:
                scaled = apply_hit_flash(scaled, flash, flash_tint)
            if alpha_mul < 0.99:
                arr = np.asarray(scaled, np.float32)
                arr[:, :, 3] *= alpha_mul
                scaled = Image.fromarray(arr.astype(np.uint8))

            s_lpx = lp_x * sc * sx
            s_lpy = lp_y * sc * sy
            diag = int(math.ceil(math.hypot(sw, sh))) + 6
            half = diag // 2
            tmp = Image.new("RGBA", (diag, diag), (0, 0, 0, 0))
            tmp.paste(scaled, (int(round(half - s_lpx)), int(round(half - s_lpy))), scaled)
            rot_im = tmp.rotate(total_rot, resample=Image.Resampling.BILINEAR, expand=False)

            screen_x = self.cx + world_dx + (wx - 256.0) * sc
            screen_y = self.ground_y + world_dy - (self.spec["groundY"] - wy) * sc
            # Safe clip-composite
            px0, py0 = int(round(screen_x - half)), int(round(screen_y - half))
            ix0, iy0 = max(0, px0), max(0, py0)
            ix1, iy1 = min(canvas.width, px0 + diag), min(canvas.height, py0 + diag)
            if ix1 > ix0 and iy1 > iy0:
                crop = rot_im.crop((ix0 - px0, iy0 - py0, ix1 - px0, iy1 - py0))
                canvas.alpha_composite(crop, (ix0, iy0))


def build_board_panel():
    """静态高品质 Style A 青玉金框 6x5 棋盘底座 + 底部五灵宠技能栏（贴合真机布局）。"""
    panel = Image.new("RGBA", (W, H - ARENA_H), (16, 26, 36, 255))
    d = ImageDraw.Draw(panel)
    # Jade-gold divider bar & pet skill bar (top 94px of lower panel)
    d.rectangle((0, 0, W, 94), fill=(20, 34, 44, 255))
    d.rectangle((0, 0, W, 3), fill=(232, 198, 120, 255))
    d.rectangle((0, 91, W, 94), fill=(198, 166, 98, 255))

    # 5 skill slot medallions
    el_colors = [(236, 196, 94), (94, 212, 122), (82, 194, 248), (248, 112, 66), (214, 166, 92)]
    names = ["裂甲铁犀", "青藤连弩", "玄冰龙皇", "炽羽火狐", "磐石守卫"]
    f_sm = load_font(12)
    for i in range(5):
        sx = 18 + i * 102
        d.rounded_rectangle((sx, 12, sx + 94, 82), radius=10, fill=(28, 46, 58, 255), outline=el_colors[i], width=2)
        d.rectangle((sx + 8, 66, sx + 86, 74), fill=(18, 28, 36, 255))
        fill_w = 78 if i in (2, 3) else 56
        d.rectangle((sx + 8, 66, sx + 8 + fill_w, 74), fill=el_colors[i])
        d.text((sx + 18, 46), names[i], fill=(246, 238, 212, 255), font=f_sm)

    # 6x5 orb board below
    orb_files = ["orb_metal.png", "orb_wood.png", "orb_water.png", "orb_fire.png", "orb_earth.png", "orb_heart.png"]
    orbs = []
    for of in orb_files:
        p = ORB_DIR / of
        if p.exists():
            orbs.append(Image.open(p).convert("RGBA").resize((66, 66), Image.Resampling.LANCZOS))
    board_x, board_y = 24, 112
    cell = 82
    d.rounded_rectangle((board_x - 8, board_y - 8, board_x + cell * 6 + 8, board_y + cell * 5 + 8), radius=14, fill=(14, 22, 30, 255), outline=(146, 124, 76, 255), width=2)
    rng = np.random.default_rng(2026)
    for r in range(5):
        for c in range(6):
            cx = board_x + c * cell
            cy = board_y + r * cell
            bg = (22, 34, 46, 255) if (r + c) % 2 == 0 else (18, 29, 40, 255)
            d.rounded_rectangle((cx + 2, cy + 2, cx + cell - 2, cy + cell - 2), radius=8, fill=bg)
            if orbs:
                oi = int(rng.integers(0, len(orbs)))
                # Force fire + wood + water cluster in middle rows for visual match clarity!
                if r == 1 and c in (1, 2, 3):
                    oi = 3
                elif r == 2 and c in (2, 3, 4):
                    oi = 1
                elif r == 3 and c in (0, 1, 2):
                    oi = 2
                panel.alpha_composite(orbs[oi], (cx + 8, cy + 8))
    return panel


def slice_sheet_4x4(sheet: Image.Image):
    n = sheet.width // 4
    frames = []
    for i in range(16):
        gx, gy = i % 4, i // 4
        frames.append(sheet.crop((gx * n, gy * n, (gx + 1) * n, (gy + 1) * n)))
    return frames


def main():
    manifest = json.loads(MANIFEST_PATH.read_text(encoding="utf-8"))
    # Load all cut parts
    part_bank = {}
    for rig_id, entry in manifest.items():
        part_bank[rig_id] = {}
        for pname, pm in entry["parts"].items():
            part_bank[rig_id][pname] = Image.open(ART_ROOT / pm["artPath"]).convert("RGBA")

    # Load arena & VFX
    arena_base = Image.open(BG_PATH).convert("RGBA").resize((W, ARENA_H), Image.Resampling.LANCZOS)
    fx_exp = slice_sheet_4x4(Image.open(ART_ROOT / "images/fx/fx_sheet_explosion.png").convert("RGBA"))
    fx_frost = slice_sheet_4x4(Image.open(ART_ROOT / "images/fx/fx_sheet_frost.png").convert("RGBA"))
    fx_bolt = slice_sheet_4x4(Image.open(ART_ROOT / "images/fx/fx_sheet_lightning.png").convert("RGBA"))
    fx_ring = Image.open(ART_ROOT / "images/fx/fx_talisman_ring.png").convert("RGBA")
    fx_slash = Image.open(ART_ROOT / "images/fx/fx_slash_lut.png").convert("RGBA")
    fx_beam = Image.open(ART_ROOT / "images/fx/fx_beam_lut.png").convert("RGBA")
    fx_petal = Image.open(ART_ROOT / "images/fx/fx_petal_mote.png").convert("RGBA").resize((18, 18), Image.Resampling.LANCZOS)
    board_panel = build_board_panel()

    # Instantiate 5 living left pets in crisp staggered V-formation + Boss on right!
    # Back row (smaller Y = further back), front row (larger Y = closer)
    actors = {
        "pet_water": RigActor("pet_water", manifest["pet_water"], part_bank["pet_water"], cx=92,  ground_y=328, height_px=126, phase=0.2),
        "pet_wood":  RigActor("pet_wood",  manifest["pet_wood"],  part_bank["pet_wood"],  cx=164, ground_y=338, height_px=122, phase=1.1),
        "pet_fire":  RigActor("pet_fire",  manifest["pet_fire"],  part_bank["pet_fire"],  cx=64,  ground_y=382, height_px=132, phase=2.0),
        "pet_earth": RigActor("pet_earth", manifest["pet_earth"], part_bank["pet_earth"], cx=140, ground_y=392, height_px=134, phase=2.9),
        "pet_metal": RigActor("pet_metal", manifest["pet_metal"], part_bank["pet_metal"], cx=218, ground_y=386, height_px=140, phase=0.7),
        "boss_main": RigActor("boss_main", manifest["boss_main"], part_bank["boss_main"], cx=430, ground_y=386, height_px=212, phase=1.6),
    }
    draw_order = ["pet_water", "pet_wood", "pet_fire", "pet_earth", "pet_metal", "boss_main"]

    # Ambient drifting lotus petals
    rng = np.random.default_rng(77)
    petals = [(rng.uniform(0, W), rng.uniform(30, ARENA_H - 40), rng.uniform(16, 36), rng.uniform(0, 6.28), rng.uniform(0.55, 1.0)) for _ in range(14)]

    f_title = load_font(20)
    f_sub = load_font(14)
    f_dmg = load_font(28)
    f_cut = load_font(26)

    OUT_MP4.parent.mkdir(parents=True, exist_ok=True)
    cmd = [
        "ffmpeg", "-y",
        "-f", "rawvideo", "-vcodec", "rawvideo", "-pix_fmt", "rgb24",
        "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-",
        "-c:v", "libx264", "-pix_fmt", "yuv420p", "-preset", "medium", "-crf", "19",
        "-movflags", "+faststart", str(OUT_MP4),
    ]
    proc = subprocess.Popen(cmd, stdin=subprocess.PIPE, stderr=subprocess.DEVNULL)

    qa_captures = {}
    capture_times = [1.4, 4.35, 7.6, 10.2, 12.75]

    for fi in range(FRAMES):
        t = fi / float(FPS)
        frame = Image.new("RGBA", (W, H), (14, 20, 28, 255))

        # Camera trauma shake on heavy impacts!
        shake_amp = 0.0
        for hit_t, amp in [(4.35, 10.0), (5.55, 9.0), (7.55, 12.0), (9.95, 14.0), (10.35, 12.0), (12.70, 11.0)]:
            dt = t - hit_t
            if 0.0 <= dt <= 0.32:
                shake_amp = max(shake_amp, amp * (1.0 - dt / 0.32) ** 1.6)
        sh_x = int(round(math.sin(t * 78.0) * shake_amp))
        sh_y = int(round(math.cos(t * 92.0) * shake_amp * 0.7))

        # 1. Style A Battle Arena Backdrop
        frame.paste(arena_base, (sh_x, sh_y))

        # 2. Ambient lotus petals
        for px0, py0, spd, ph, sc_p in petals:
            px = (px0 + t * spd) % (W + 40) - 20
            py = (py0 + t * spd * 0.38 + math.sin(t * 2.1 + ph) * 14) % (ARENA_H - 30) + 15
            rot_p = fx_petal.rotate(t * 48 + ph * 57, expand=True)
            composite_additive(frame, rot_p, (px, py), alpha_mul=0.55 * sc_p, tint=(1.0, 0.85, 0.90))

        # 3. Action timeline windows!
        wood_u = (t - 2.6) / 1.15 if 2.6 <= t <= 3.75 else 0.0
        metal_u = (t - 3.75) / 1.25 if 3.75 <= t <= 5.00 else 0.0
        earth_u = (t - 4.90) / 1.25 if 4.90 <= t <= 6.15 else 0.0
        water_u = (t - 6.60) / 1.60 if 6.60 <= t <= 8.20 else 0.0
        fire_u = (t - 8.80) / 2.10 if 8.80 <= t <= 10.90 else 0.0
        boss_u = (t - 12.00) / 1.45 if 12.00 <= t <= 13.45 else 0.0

        # Boss hit reactions & HP tracking
        boss_hit = 0.0
        boss_flash = 0.0
        boss_ftint = (255, 245, 220)
        for ht, dur, tint in [
            (3.22, 0.30, (180, 255, 190)),
            (4.30, 0.35, (255, 236, 150)),
            (5.52, 0.35, (255, 215, 140)),
            (7.45, 0.55, (150, 238, 255)),
            (9.88, 0.72, (255, 190, 120)),
        ]:
            if ht <= t <= ht + dur:
                u_h = (t - ht) / dur
                boss_hit = max(boss_hit, u_h)
                boss_flash = max(boss_flash, (1.0 - u_h) ** 1.4 * 0.82)
                boss_ftint = tint

        # Pet hit recoil when Boss slams at 12.68s
        pet_hit = (t - 12.68) / 0.38 if 12.68 <= t <= 13.06 else 0.0
        pet_flash = (1.0 - pet_hit) * 0.65 if pet_hit > 0.0 else 0.0

        # 4. Ground magic talisman circles under casting pets!
        if 6.65 <= t <= 8.05:
            u_c = smoothstep(6.65, 6.95, t) * (1.0 - smoothstep(7.75, 8.05, t))
            sz = int(146 * (0.65 + 0.35 * u_c))
            ring_rot = fx_ring.resize((sz, sz), Image.Resampling.BILINEAR).rotate(t * 70.0)
            ring_sq = ring_rot.resize((sz, int(sz * 0.38)), Image.Resampling.BILINEAR)
            composite_additive(frame, ring_sq, (92 - sz // 2 + sh_x, 326 - int(sz * 0.19) + sh_y), alpha_mul=u_c * 0.95, tint=(0.35, 0.88, 1.0))
        if 8.85 <= t <= 10.65:
            u_c = smoothstep(8.85, 9.20, t) * (1.0 - smoothstep(10.25, 10.65, t))
            sz = int(166 * (0.65 + 0.35 * u_c))
            ring_rot = fx_ring.resize((sz, sz), Image.Resampling.BILINEAR).rotate(-t * 85.0)
            ring_sq = ring_rot.resize((sz, int(sz * 0.38)), Image.Resampling.BILINEAR)
            composite_additive(frame, ring_sq, (64 - sz // 2 + sh_x, 382 - int(sz * 0.19) + sh_y), alpha_mul=u_c * 0.98, tint=(1.0, 0.56, 0.16))

        # 5. Dynamic world offsets (melee dash for pet_metal, hop for pet_fire)
        metal_dx = 0.0
        if 3.85 <= t <= 4.95:
            if t < 4.30:
                metal_dx = ease_out_quint((t - 3.85) / 0.45) * 118.0
            elif t < 4.55:
                metal_dx = 118.0
            else:
                metal_dx = (1.0 - ease_in_out_cubic((t - 4.55) / 0.40)) * 118.0
        boss_dx = -math.sin(min(1.0, max(0.0, (t - 12.15) / 1.15)) * math.pi) * 62.0 if 12.15 <= t <= 13.30 else 0.0

        # Draw afterimage echo for pet_metal charge!
        if 3.92 <= t <= 4.36:
            actors["pet_metal"].draw(frame, t - 0.06, world_dx=metal_dx * 0.65 + sh_x, world_dy=sh_y, action_u=max(0.0, metal_u - 0.05), flash=0.55, flash_tint=(255, 224, 128), alpha_mul=0.35)

        # 6. Render ALL 6 multi-part skeletal actors in Y-depth order!
        act_map = {"pet_wood": wood_u, "pet_metal": metal_u, "pet_earth": earth_u, "pet_water": water_u, "pet_fire": fire_u, "boss_main": boss_u}
        dx_map = {"pet_metal": metal_dx, "boss_main": boss_dx}
        for aid in draw_order:
            h_u = boss_hit if aid == "boss_main" else pet_hit
            fl = boss_flash if aid == "boss_main" else pet_flash
            ft = boss_ftint if aid == "boss_main" else (255, 190, 175)
            actors[aid].draw(frame, t, world_dx=dx_map.get(aid, 0.0) + sh_x, world_dy=sh_y, action_u=act_map[aid], hit_u=h_u, flash=fl, flash_tint=ft)

        # 7. Style A FxUber Volumetric Skill VFX Overlays!
        # (a) Board-to-Pet energy conduits (2.1..2.8s)
        if 2.1 <= t <= 2.85:
            u_e = (t - 2.1) / 0.75
            dr = ImageDraw.Draw(frame)
            for idx, (sx, sy, tx, ty, col) in enumerate([
                (210, 560, 164, 300, (98, 245, 138)),
                (270, 520, 218, 340, (255, 224, 118)),
                (140, 620, 92, 290, (96, 224, 255)),
            ]):
                k = ease_in_out_cubic(min(1.0, u_e * 1.25 - idx * 0.08))
                if 0 < k < 1:
                    px = lerp(sx, tx, k)
                    py = lerp(sy, ty, k) - math.sin(k * math.pi) * 42
                    dr.ellipse((px - 10, py - 10, px + 10, py + 10), fill=col + (220,))
                    dr.ellipse((px - 5, py - 5, px + 5, py + 5), fill=(255, 255, 245, 255))

        # (b) Wood Vine Arrows (3.00..3.32s)
        if 3.00 <= t <= 3.35:
            dr = ImageDraw.Draw(frame)
            for k_a, dy_a in enumerate([-18, 0, 18]):
                ua = (t - 3.00 - k_a * 0.04) / 0.24
                if 0.0 <= ua <= 1.0:
                    ax = lerp(218, 412, ua) + sh_x
                    ay = 296 + dy_a - math.sin(ua * math.pi) * 26 + sh_y
                    dr.line((ax - 34, ay + 4, ax + 14, ay - 2), fill=(116, 255, 152, 245), width=5)
                    dr.line((ax - 24, ay + 2, ax + 14, ay - 2), fill=(245, 255, 232, 255), width=2)

        # (c) Metal Horn Charge Gold Slash + Lightning Cleave (4.24..4.85s)
        if 4.24 <= t <= 4.78:
            u_s = (t - 4.24) / 0.54
            sl = fx_slash.resize((220, 74), Image.Resampling.BILINEAR).rotate(-22, expand=True)
            composite_additive(frame, sl, (316 + sh_x, 224 + sh_y), alpha_mul=math.sin(u_s * math.pi) * 1.1, tint=(1.0, 0.88, 0.36))
            fi_b = min(15, int(u_s * 16))
            blt = fx_bolt[fi_b].resize((180, 210), Image.Resampling.BILINEAR)
            composite_additive(frame, blt, (338 + sh_x, 182 + sh_y), alpha_mul=0.95)

        # (d) Earth Twin Slam Seismic Shockwave (5.46..6.05s)
        if 5.46 <= t <= 6.05:
            u_g = (t - 5.46) / 0.59
            sz = int(lerp(90, 290, ease_out_quint(u_g)))
            ring_g = fx_ring.resize((sz, sz), Image.Resampling.BILINEAR).rotate(u_g * 55)
            ring_g = ring_g.resize((sz, int(sz * 0.36)), Image.Resampling.BILINEAR)
            composite_additive(frame, ring_g, (418 - sz // 2 + sh_x, 382 - int(sz * 0.18) + sh_y), alpha_mul=(1.0 - u_g) * 1.0, tint=(1.0, 0.78, 0.28))

        # (e) Water Dragon Glacier Beam + 16-frame Frost Shatter (7.28..8.15s)
        if 7.28 <= t <= 7.82:
            u_bm = (t - 7.28) / 0.54
            bw = int(lerp(80, 315, min(1.0, u_bm * 3.2)))
            bm = fx_beam.resize((bw, 78), Image.Resampling.BILINEAR)
            composite_additive(frame, bm, (124 + sh_x, 250 + sh_y), alpha_mul=math.sin(min(1.0, u_bm) * math.pi) * 1.15, tint=(0.45, 0.92, 1.0))
        if 7.42 <= t <= 8.18:
            u_fr = (t - 7.42) / 0.76
            fi_fr = min(15, int(u_fr * 16))
            fr = fx_frost[fi_fr].resize((250, 250), Image.Resampling.BILINEAR)
            composite_additive(frame, fr, (304 + sh_x, 186 + sh_y), alpha_mul=1.0)

        # (f) Fire Fox Ultimate Banner + Triple Volumetric 16-frame Explosions (8.95..10.95s)
        if 8.95 <= t <= 9.80:
            u_bn = smoothstep(8.95, 9.15, t) * (1.0 - smoothstep(9.55, 9.80, t))
            ov = Image.new("RGBA", (W, 64), (0, 0, 0, 0))
            od = ImageDraw.Draw(ov)
            od.rectangle((0, 0, W, 64), fill=(26, 16, 12, int(210 * u_bn)))
            od.rectangle((0, 0, W, 3), fill=(252, 206, 108, int(255 * u_bn)))
            od.rectangle((0, 61, W, 64), fill=(252, 206, 108, int(255 * u_bn)))
            od.text((120, 18), "炽羽火狐 · 凤鸣焚天", fill=(255, 232, 162, int(255 * u_bn)), font=f_cut)
            frame.alpha_composite(ov, (0, 96))

        for m_i, (mt0, mx, my, msz) in enumerate([(9.75, 424, 296, 250), (10.05, 378, 332, 210), (10.28, 456, 326, 220)]):
            if mt0 <= t <= mt0 + 0.85:
                u_ex = (t - mt0) / 0.85
                fi_ex = min(15, int(u_ex * 16))
                ex = fx_exp[fi_ex].resize((msz, msz), Image.Resampling.BILINEAR)
                composite_additive(frame, ex, (mx - msz // 2 + sh_x, my - msz // 2 + sh_y), alpha_mul=1.0)

        # (g) Boss Kanabo Club Slam Ground Shockwave (12.66..13.25s)
        if 12.66 <= t <= 13.25:
            u_bs = (t - 12.66) / 0.59
            sl2 = fx_slash.resize((210, 68), Image.Resampling.BILINEAR).rotate(145, expand=True)
            composite_additive(frame, sl2, (190 + sh_x, 260 + sh_y), alpha_mul=(1.0 - u_bs) * 0.95, tint=(0.65, 1.0, 0.45))

        # 8. Floating Damage Numbers!
        dr = ImageDraw.Draw(frame)
        for dt0, txt, col, x0, y0 in [
            (3.22, "2,840", (132, 255, 152), 418, 224),
            (4.32, "CRIT 5,420!", (255, 232, 118), 390, 206),
            (5.54, "4,190", (255, 204, 128), 426, 234),
            (7.48, "冰爆 8,960!", (128, 238, 255), 374, 198),
            (9.88, "暴击 14,680!", (255, 168, 88), 366, 186),
            (12.70, "-680", (255, 116, 108), 186, 294),
        ]:
            if dt0 <= t <= dt0 + 0.95:
                ud = (t - dt0) / 0.95
                fy = y0 - ease_out_quint(ud) * 48
                al = int(255 * (1.0 - smoothstep(0.65, 1.0, ud)))
                dr.text((x0 + 2, fy + 2), txt, fill=(14, 18, 24, al), font=f_dmg)
                dr.text((x0, fy), txt, fill=col + (al,), font=f_dmg)

        # 9. Top Style A HUD (Stage title + Boss HP bar)
        dr.rounded_rectangle((14, 12, W - 14, 62), radius=12, fill=(14, 24, 32, 186), outline=(212, 184, 118, 210), width=2)
        dr.text((28, 22), "Style A 国风仙侠 · 多部件骨骼实机演武", fill=(252, 238, 196, 255), font=f_title)
        # Boss HP bar smoothly depletes across combo
        hp_frac = 1.0
        for ht, dmg_f in [(3.22, 0.08), (4.32, 0.14), (5.54, 0.11), (7.48, 0.22), (9.88, 0.34)]:
            hp_frac -= dmg_f * smoothstep(ht, ht + 0.28, t)
        hp_frac = max(0.08, hp_frac)
        dr.rounded_rectangle((330, 82, 520, 100), radius=8, fill=(22, 16, 18, 210), outline=(218, 182, 106, 235), width=2)
        dr.rounded_rectangle((333, 85, 333 + int(184 * hp_frac), 97), radius=5, fill=(228, 72, 62, 255))
        dr.text((336, 65), "竹甲巨魁 · BOSS", fill=(255, 226, 174, 255), font=f_sub)

        # 10. Lower 6x5 Orb Board Panel
        frame.paste(board_panel, (0, ARENA_H))

        rgb = frame.convert("RGB")
        proc.stdin.write(rgb.tobytes())

        for ct in capture_times:
            if abs(t - ct) < 0.5 / FPS and ct not in qa_captures:
                qa_captures[ct] = rgb.copy()

    proc.stdin.close()
    rc = proc.wait()
    assert rc == 0, f"ffmpeg failed with {rc}"

    # Write 5-keyframe strip for instant visual inspection
    ordered_caps = [qa_captures[ct] for ct in capture_times if ct in qa_captures]
    if ordered_caps:
        cw, ch = 270, 480
        strip = Image.new("RGB", (cw * len(ordered_caps), ch), (14, 18, 24))
        sd = ImageDraw.Draw(strip)
        for i, cap in enumerate(ordered_caps):
            strip.paste(cap.resize((cw, ch), Image.Resampling.LANCZOS), (i * cw, 0))
            sd.text((i * cw + 8, 8), f"t={capture_times[i]:.2f}s", fill=(255, 242, 180))
        strip.save(QA_STRIP, quality=92)
    print(f"[OK] Rendered {OUT_MP4} ({OUT_MP4.stat().st_size // 1024} KB) + {QA_STRIP}")


if __name__ == "__main__":
    main()
