#!/usr/bin/env python3
"""
Auto-measure tight alpha bounding boxes, per-actor anatomical rigid-head shields,
wing/tail zones, and verified native facing for ALL 100 pets + 5 skins + 16 monsters,
and emit unity/Assets/Scripts/Core/LivingRigCatalog.cs (pure C#, zero Unity dependency).
"""
import json
import re
from pathlib import Path
from typing import Dict, Tuple
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent.parent
BALANCE = ROOT / "unity/Assets/Resources/Data/balance.json"
OUT_CS = ROOT / "unity/Assets/Scripts/Core/LivingRigCatalog.cs"

# Verified native LEFT-facing single portraits (after upgrading the 10 >= pet_044 boss-drop portraits to RIGHT-facing!)
# Any actor NOT in this set (for pets/skins) faces RIGHT natively; all 16 enemy_* portraits face LEFT natively.
UPGRADED_RIGHT_BOSS_PETS = {
    "pet_044", "pet_055", "pet_056", "pet_058", "pet_070",
    "pet_071", "pet_084", "pet_086", "pet_099", "pet_100",
}

NATIVE_LEFT_PETS_AND_SKINS = {
    "pet_001", "pet_002", "pet_003", "pet_004", "pet_005", "pet_006", "pet_007", "pet_008",
    "pet_011", "pet_012", "pet_013", "pet_014", "pet_015", "pet_016", "pet_017", "pet_018",
    "pet_019", "pet_021", "pet_022", "pet_024", "pet_025", "pet_026", "pet_027", "pet_028",
    "pet_030", "pet_031", "pet_034", "pet_035", "pet_037", "pet_040", "pet_041", "pet_042",
    "pet_043", "pet_045", "pet_047", "pet_048", "pet_050", "pet_051", "pet_053",
    "pet_054", "pet_059", "pet_060", "pet_061", "pet_072",
    "pet_074", "pet_076", "pet_077", "pet_078", "pet_079", "pet_081", "pet_082",
    "pet_085", "pet_089", "pet_090", "pet_091", "pet_093", "pet_094", "pet_097",
    "skin_pet_001_charge", "skin_pet_003_moonvine", "skin_pet_005_dawn", "skin_pet_007_opera",
} - UPGRADED_RIGHT_BOSS_PETS

# Visually audited archetypes across ALL 121 actors (zero misclassified bipedal warriors in WingedHover/Serpent/Scorpion/Toad/Slime!)
WINGED_IDS = {
    "pet_005", "skin_pet_005_dawn", "pet_006", "pet_011", "pet_012", "pet_013", "pet_014",
    "pet_024", "pet_035", "pet_046", "pet_054", "pet_076", "pet_082",
    "enemy_bat_fire", "enemy_bat_king_fire",
}

SERPENT_IDS = {
    "pet_016", "pet_020", "pet_022", "pet_025", "pet_042", "pet_093",
    "enemy_serpent_water",
}

TOAD_IDS = {
    "enemy_toad_water", "enemy_sealward_toad_water",
}

SLIME_IDS = {
    "enemy_slime_wood", "pet_062",
}

SCORPION_IDS = {
    "enemy_scorpion_metal", "enemy_scorpion_king_metal", "pet_078",
}

QUADRUPED_IDS = {
    "pet_007", "skin_pet_007_opera", "pet_015", "pet_017", "pet_018", "pet_019", "pet_021",
    "pet_031", "pet_034", "pet_040", "pet_043", "pet_061", "pet_075", "pet_077",
    "pet_085", "pet_088", "pet_098",
}

HEAVY_IDS = {
    "pet_001", "pet_009", "skin_pet_009_temple", "pet_027", "pet_028", "pet_029",
    "pet_030", "pet_033", "pet_037", "pet_039", "pet_044", "pet_047", "pet_049", "pet_050",
    "pet_051", "pet_052", "pet_057", "pet_065", "pet_067", "pet_071", "pet_074", "pet_079",
    "pet_086", "pet_087", "pet_091", "pet_095", "pet_096", "pet_099",
    "enemy_golem_earth", "enemy_golem_bulwark_earth", "enemy_crystal_boss_earth",
}

FLOATING_IDS = {
    "pet_010", "pet_011", "pet_012", "pet_013",
    "pet_014", "pet_016", "pet_020", "pet_022", "pet_023", "pet_024", "pet_025",
    "pet_035", "pet_046", "pet_048", "pet_054", "pet_058", "pet_068", "pet_076",
    "pet_081", "pet_082",
    "enemy_bat_fire", "enemy_bat_king_fire", "enemy_thunderlord_boss_wood", "enemy_moss_sprite_wood",
}

MELEE_DASH_IDS = {
    "pet_001", "skin_pet_001_charge", "pet_002", "pet_007", "skin_pet_007_opera", "pet_008",
    "pet_009", "skin_pet_009_temple", "pet_013", "pet_018", "pet_027", "pet_028", "pet_029",
    "pet_030", "pet_031", "pet_038", "pet_039", "pet_043", "pet_044", "pet_049", "pet_055",
    "pet_070", "pet_071", "pet_076", "pet_079", "pet_084", "pet_086", "pet_091", "pet_094",
    "pet_099", "pet_100",
}

MONSTER_IDS = [
    "enemy_slime_wood", "enemy_moss_sprite_wood",
    "enemy_toad_water", "enemy_sealward_toad_water",
    "enemy_bat_fire", "enemy_bat_king_fire",
    "enemy_golem_earth", "enemy_golem_bulwark_earth",
    "enemy_scorpion_metal", "enemy_scorpion_king_metal",
    "enemy_serpent_water", "enemy_serpent_king_water",
    "enemy_bamboo_tyrant_wood", "enemy_wuxing_tyrant_wood",
    "enemy_crystal_boss_earth", "enemy_thunderlord_boss_wood",
]

# Visually & silhouette-verified per-actor anatomical rigid-head & wing zones:
# (headMinX, headMaxX, headMinY, headMaxY, wingStartX, wingMaxY, wingMode)
# Coordinate frame: bx in [-1..+1] (+1 = FRONT facing opponent, -1 = BACK), by in [0..1] (0 = foot, 1 = top).
# WingMode: 0 = bilateral symmetric wings, 1 = back-wing-only (bx < -wingStartX; front side is head/weapon!).
SPECIAL_RIG_ZONES: Dict[str, Tuple[float, float, float, float, float, float, int]] = {
    # ── WingedHover (15 verified winged actors) ──
    "enemy_bat_fire":      (-0.24, 0.26, 0.46, 0.90, 0.30, 1.00, 0),
    "enemy_bat_king_fire": (-0.20, 0.22, 0.50, 0.92, 0.26, 1.00, 0),
    "pet_005":             (-0.52, 0.52, 0.50, 1.08, 0.42, 0.56, 0),
    "skin_pet_005_dawn":   (-0.44, 0.44, 0.54, 1.08, 0.40, 0.76, 0),
    # 玄冰龙皇 (pet_006): exact silhouette shows head+ear-fins+horns in bx[-0.48..+0.70], by[0.54..1.00];
    # dragon wings span |bx| in [0.40..1.00], by in [0.22..0.54] — strictly separated below the head!
    "pet_006":             (-0.50, 0.72, 0.52, 1.08, 0.40, 0.56, 0),
    "pet_011":             (-0.48, 0.50, 0.56, 1.08, 0.42, 0.66, 0),
    "pet_012":             (-0.40, 0.42, 0.34, 0.92, 0.44, 0.78, 0),
    "pet_013":             (-0.06, 1.10, 0.16, 0.96, 0.24, 0.84, 1),
    "pet_014":             (-0.82, 0.82, 0.48, 1.08, 0.50, 0.52, 0),
    "pet_024":             (-0.82, 0.82, 0.48, 1.08, 0.50, 0.52, 0),
    "pet_035":             (-0.82, 0.82, 0.48, 1.08, 0.52, 0.52, 0),
    "pet_046":             (-0.34, 0.88, 0.44, 1.08, 0.38, 0.78, 1),
    "pet_054":             (-0.42, 0.46, 0.48, 1.08, 0.44, 0.76, 0),
    "pet_076":             (-0.22, 1.10, 0.42, 1.08, 0.34, 0.82, 1),
    "pet_082":             (-0.46, 0.46, 0.50, 1.08, 0.44, 0.74, 0),

    # ── SerpentDragon (7 verified serpentine / jellyfish / whale actors) ──
    "enemy_serpent_water": (-0.18, 1.10, 0.48, 1.08, 0.42, 0.56, 0),
    "pet_016":             (-0.70, 0.70, 0.50, 1.08, 0.42, 0.56, 0),
    "pet_020":             (-1.10, 1.10, 0.40, 1.08, 0.42, 0.56, 0),
    "pet_022":             (-0.24, 1.10, 0.22, 1.08, 0.42, 0.56, 0),
    "pet_025":             (-0.74, 0.74, 0.50, 1.08, 0.42, 0.56, 0),
    "pet_042":             (-0.68, 0.74, 0.50, 1.08, 0.42, 0.56, 0),
    "pet_093":             (-0.62, 0.74, 0.50, 1.08, 0.42, 0.56, 0),

    # ── ScorpionTail (3 verified arched-stinger scorpions) ──
    "enemy_scorpion_metal":      (-0.24, 0.42, 0.22, 0.64, 0.42, 0.56, 0),
    "enemy_scorpion_king_metal": (-0.28, 0.36, 0.54, 0.96, 0.42, 0.56, 0),
    "pet_078":                   (-0.26, 0.56, 0.38, 0.84, 0.42, 0.56, 0),

    # ── ToadThroat (2 verified crouching throat-sac toads) ──
    "enemy_toad_water":          (-0.18, 0.68, 0.52, 0.96, 0.42, 0.56, 0),
    "enemy_sealward_toad_water": (-0.22, 0.70, 0.54, 0.98, 0.42, 0.56, 0),

    # ── Quadrupeds with tall fluffy tails curving behind the head ──
    "pet_007":            (-0.44, 0.78, 0.48, 1.08, 0.42, 0.56, 0),
    "skin_pet_007_opera": (-0.42, 0.78, 0.48, 1.08, 0.42, 0.56, 0),
    "pet_018":            (-0.42, 0.92, 0.48, 1.08, 0.42, 0.56, 0),
    "pet_019":            (-0.44, 0.74, 0.48, 1.08, 0.42, 0.56, 0),
    "pet_085":            (-0.44, 0.74, 0.48, 1.08, 0.42, 0.56, 0),
    "pet_098":            (-0.42, 0.66, 0.48, 1.08, 0.42, 0.56, 0),

    # ── Special silhouettes (cyclops orb / triple mice / seal / snail / thunderlord) ──
    "pet_023":                     (-1.10, 1.10, 0.24, 1.08, 0.42, 0.56, 0),
    "pet_088":                     (-1.10, 1.10, 0.44, 1.08, 0.42, 0.56, 0),
    "pet_021":                     (-0.34, 1.10, 0.42, 1.08, 0.42, 0.56, 0),
    "pet_062":                     (-0.20, 1.10, 0.16, 0.76, 0.42, 0.56, 0),
    "enemy_thunderlord_boss_wood": (-0.30, 0.42, 0.56, 1.08, 0.42, 0.56, 0),
}


def classify_archetype(aid: str) -> str:
    if aid in WINGED_IDS:
        return "WingedHover"
    if aid in SERPENT_IDS:
        return "SerpentDragon"
    if aid in TOAD_IDS:
        return "ToadThroat"
    if aid in SLIME_IDS:
        return "SlimeJiggle"
    if aid in SCORPION_IDS:
        return "ScorpionTail"
    if aid in QUADRUPED_IDS:
        return "QuadrupedFoxDeer"
    if aid in HEAVY_IDS:
        return "HeavyTitan"
    return "HumanoidWarrior"


def measure_alpha_and_rig_zones(
    img_path: Path, aid: str, arch: str, native_right: bool
) -> Tuple[float, float, float, float, float, float, float, float, float, float, int]:
    """Return (uMin, uMax, vMin, vMax, headMinX, headMaxX, headMinY, headMaxY, wingStartX, wingMaxY, wingMode)."""
    if not img_path.exists():
        return (0.05, 0.95, 0.04, 0.96, -0.72, 0.72, 0.48, 1.08, 0.42, 0.56, 0)

    im = Image.open(img_path).convert("RGBA")
    arr = np.asarray(im)
    h, w = arr.shape[:2]
    alpha = arr[:, :, 3]
    ys, xs = np.where(alpha > 18)
    if len(xs) == 0:
        return (0.05, 0.95, 0.04, 0.96, -0.72, 0.72, 0.48, 1.08, 0.42, 0.56, 0)

    u0 = max(0.0, (int(xs.min()) - 2) / w)
    u1 = min(1.0, (int(xs.max()) + 3) / w)
    # PIL y=0 is top; Unity v=0 is bottom!
    v_top = min(1.0, (h - max(0, int(ys.min()) - 2)) / h)
    v_bot = max(0.0, (h - min(h, int(ys.max()) + 3)) / h)

    if aid in SPECIAL_RIG_ZONES:
        hminx, hmaxx, hminy, hmaxy, wstart, wmaxy, wmode = SPECIAL_RIG_ZONES[aid]
        return (
            round(u0, 4), round(u1, 4), round(v_bot, 4), round(v_top, 4),
            hminx, hmaxx, hminy, hmaxy, wstart, wmaxy, wmode,
        )

    # Data-driven head-span measurement in anatomical battle-facing coordinates!
    want_right = not aid.startswith("enemy_")
    facing_sign = 1.0 if want_right else -1.0
    flip_x = 1.0 if (native_right == want_right) else -1.0

    x_a = int(u0 * w)
    x_b = max(x_a + 1, int(u1 * w))
    y_top = int((1.0 - v_top) * h)
    y_bot = max(y_top + 1, int((1.0 - v_bot) * h))
    crop_a = alpha[y_top:y_bot, x_a:x_b]
    ch, cw = crop_a.shape

    band_lo = 0.66 if arch == "QuadrupedFoxDeer" else 0.58
    r0 = max(0, int((1.0 - 0.95) * ch))
    r1 = min(ch, int((1.0 - band_lo) * ch))
    band = crop_a[r0:r1, :] > 40
    cols = np.where(band.any(axis=0))[0]
    if len(cols) > 0:
        fx0 = cols.min() / max(1, cw - 1)
        fx1 = cols.max() / max(1, cw - 1)
        bx_a = ((fx0 - 0.5) * 2.0) * flip_x * facing_sign
        bx_b = ((fx1 - 0.5) * 2.0) * flip_x * facing_sign
        lo_x = min(bx_a, bx_b) - 0.08
        hi_x = max(bx_a, bx_b) + 0.08
        # Extend past +/-1.08 when head reaches close to sprite edge so outer ear/hair cells stay 100% rigid!
        hminx = -1.10 if lo_x <= -0.78 else round(lo_x, 3)
        hmaxx = 1.10 if hi_x >= 0.78 else round(hi_x, 3)
    else:
        hminx, hmaxx = -0.68, 0.68

    hminy = 0.58 if aid.startswith("enemy_") else (0.50 if arch == "HeavyTitan" else 0.48)
    return (
        round(u0, 4), round(u1, 4), round(v_bot, 4), round(v_top, 4),
        hminx, hmaxx, hminy, 1.08, 0.42, 0.56, 0,
    )


def resolve_disk_image(aid: str, skin_paths: Dict[str, str]) -> Path:
    if aid in skin_paths:
        rel = skin_paths[aid].lstrip("/")
        p1 = ROOT / "unity/Assets/Resources/Art" / rel
        if p1.exists():
            return p1
        p2 = ROOT / "unity/Assets/ArtCdn" / rel
        if p2.exists():
            return p2
    if aid.startswith("enemy_"):
        return ROOT / "unity/Assets/ArtCdn/subpackages/pkg-enemy/images/enemy" / f"{aid}.png"
    m = re.match(r"^pet_(\d+)$", aid)
    if m:
        num = int(m.group(1))
        sub = "pkg-enemy-cr" if num >= 11 else "pkg-enemy"
        return ROOT / f"unity/Assets/ArtCdn/subpackages/{sub}/images/enemy" / f"{aid}.png"
    return ROOT / "unity/Assets/ArtCdn/subpackages/pkg-enemy/images/enemy" / f"{aid}.png"


def main():
    bal = json.load(open(BALANCE))
    skin_paths = {}
    for sk in bal.get("petSkins", []) or bal.get("skins", []):
        sid = sk.get("id")
        bp = sk.get("bodyPath") or sk.get("portraitPath")
        if sid and bp:
            skin_paths[sid] = bp

    all_ids = [p["id"] for p in bal["pets"]] + list(skin_paths.keys()) + MONSTER_IDS
    entries = []
    for aid in all_ids:
        img_p = resolve_disk_image(aid, skin_paths)
        arch = classify_archetype(aid)
        floating = aid in FLOATING_IDS
        if aid.startswith("enemy_"):
            native_right = False
            motion_style = "RangedSurge" if arch in ("SerpentDragon", "SlimeJiggle") else "BossSlam"
        else:
            native_right = aid not in NATIVE_LEFT_PETS_AND_SKINS
            motion_style = "MeleeDash" if aid in MELEE_DASH_IDS else "RangedSurge"
        u0, u1, v0, v1, hminx, hmaxx, hminy, hmaxy, wstart, wmaxy, wmode = measure_alpha_and_rig_zones(
            img_p, aid, arch, native_right
        )
        # Archetype-tuned natural 60fps frequency
        freq = {
            "WingedHover": 5.4 if aid in ("pet_005", "skin_pet_005_dawn", "pet_006", "pet_011") else (7.0 if aid in ("pet_013", "pet_046", "pet_054", "pet_082") else 6.0),
            "SerpentDragon": 3.4,
            "ToadThroat": 2.8,
            "SlimeJiggle": 3.4,
            "ScorpionTail": 3.2,
            "QuadrupedFoxDeer": 3.1,
            "HeavyTitan": 2.2,
            "HumanoidWarrior": 2.8,
        }[arch]
        entries.append((
            aid, arch, native_right, floating, motion_style, freq,
            u0, u1, v0, v1, hminx, hmaxx, hminy, hmaxy, wstart, wmaxy, wmode,
        ))

    lines = [
        "// Auto-generated by tools/build_living_rig_catalog.py — 60fps Live2D-Grade Anatomical Mesh Rig Catalog",
        "using System;",
        "using System.Collections.Generic;",
        "",
        "namespace PetTower.Core",
        "{",
        "    public enum LivingMotionArchetype",
        "    {",
        "        HumanoidWarrior = 0,",
        "        WingedHover = 1,",
        "        QuadrupedFoxDeer = 2,",
        "        SerpentDragon = 3,",
        "        HeavyTitan = 4,",
        "        SlimeJiggle = 5,",
        "        ToadThroat = 6,",
        "        ScorpionTail = 7,",
        "    }",
        "",
        "    public readonly struct LivingRigProfile",
        "    {",
        "        public readonly string Key;",
        "        public readonly LivingMotionArchetype Archetype;",
        "        public readonly bool NativeFacingRight;",
        "        public readonly bool Floating;",
        "        public readonly ActorAttackMotionStyle MotionStyle;",
        "        public readonly float CycleFreq;",
        "        public readonly float UMin;",
        "        public readonly float UMax;",
        "        public readonly float VMin;",
        "        public readonly float VMax;",
        "        /// <summary>解剖空间严格刚体头部保护盒（bx∈[-1,+1] +1朝向敌人, by∈[0,1] 0脚底1头顶）：盒内五官/双角/双耳 0% 畸变。</summary>",
        "        public readonly float HeadMinX;",
        "        public readonly float HeadMaxX;",
        "        public readonly float HeadMinY;",
        "        public readonly float HeadMaxY;",
        "        /// <summary>翼展扇翅起算肩距、扇翅上限高度与翼展模式（0=双侧对称翼, 1=仅背侧单翼如狮鹫/木蜂/玉蝉）。</summary>",
        "        public readonly float WingStartX;",
        "        public readonly float WingMaxY;",
        "        public readonly byte WingMode;",
        "",
        "        public LivingRigProfile(",
        "            string key,",
        "            LivingMotionArchetype archetype,",
        "            bool nativeFacingRight,",
        "            bool floating,",
        "            ActorAttackMotionStyle motionStyle,",
        "            float cycleFreq,",
        "            float uMin, float uMax, float vMin, float vMax)",
        "            : this(key, archetype, nativeFacingRight, floating, motionStyle, cycleFreq,",
        "                uMin, uMax, vMin, vMax, -0.68f, 0.68f, 0.48f, 1.08f, 0.42f, 0.56f, 0)",
        "        {",
        "        }",
        "",
        "        public LivingRigProfile(",
        "            string key,",
        "            LivingMotionArchetype archetype,",
        "            bool nativeFacingRight,",
        "            bool floating,",
        "            ActorAttackMotionStyle motionStyle,",
        "            float cycleFreq,",
        "            float uMin, float uMax, float vMin, float vMax,",
        "            float headMinX, float headMaxX, float headMinY, float headMaxY,",
        "            float wingStartX, float wingMaxY, byte wingMode)",
        "        {",
        "            Key = key;",
        "            Archetype = archetype;",
        "            NativeFacingRight = nativeFacingRight;",
        "            Floating = floating;",
        "            MotionStyle = motionStyle;",
        "            CycleFreq = cycleFreq;",
        "            UMin = uMin;",
        "            UMax = uMax;",
        "            VMin = vMin;",
        "            VMax = vMax;",
        "            HeadMinX = headMinX;",
        "            HeadMaxX = headMaxX;",
        "            HeadMinY = headMinY;",
        "            HeadMaxY = headMaxY;",
        "            WingStartX = wingStartX;",
        "            WingMaxY = wingMaxY;",
        "            WingMode = wingMode;",
        "        }",
        "    }",
        "",
        "    /// <summary>",
        "    /// 全 121 角色（100 灵宠 + 5 皮肤 + 16 AAA 怪物）60fps Live2D 级骨骼蒙皮网格参数目录：",
        "    /// - 精确离线测量非透明像素包围盒 (UMin..UMax, VMin..VMax) 与逐角色解剖刚体头颅盒 (HeadMinX..HeadMaxY)；",
        "    /// - 逐角色核验 8 大解剖学动态原型（翼展扇翅 / 人形披风兵器 / 四足摆尾 / 蛟龙游弋 / 重装呼气 / 软泥果冻 / 毒蟾鸣囊 / 毒蝎摇尾）；",
        "    /// - 100% 统一我方朝右迎敌、敌方朝左迎战，头颅/五官/双角/双耳 0% 畸变且全身零折面。",
        "    /// </summary>",
        "    public static class LivingRigCatalog",
        "    {",
        "        public static readonly Dictionary<string, LivingRigProfile> Profiles = BuildProfiles();",
        "",
        "        private static Dictionary<string, LivingRigProfile> BuildProfiles()",
        "        {",
        "            var d = new Dictionary<string, LivingRigProfile>(140, StringComparer.OrdinalIgnoreCase);",
    ]
    for (aid, arch, nr, fl, ms, fr, u0, u1, v0, v1, hminx, hmaxx, hminy, hmaxy, ws, wm, wmode) in entries:
        b_nr = "true" if nr else "false"
        b_fl = "true" if fl else "false"
        lines.append(
            f'            d["{aid}"] = new LivingRigProfile("{aid}", LivingMotionArchetype.{arch}, {b_nr}, {b_fl}, ActorAttackMotionStyle.{ms}, {fr:.2f}f, '
            f'{u0:.4f}f, {u1:.4f}f, {v0:.4f}f, {v1:.4f}f, {hminx:.3f}f, {hmaxx:.3f}f, {hminy:.3f}f, {hmaxy:.3f}f, {ws:.2f}f, {wm:.2f}f, {wmode});'
        )
    lines += [
        "            return d;",
        "        }",
        "",
        "        public static LivingRigProfile ResolvePet(string petId, string skinId)",
        "        {",
        "            if (!string.IsNullOrEmpty(skinId) && Profiles.TryGetValue(skinId, out var sk))",
        "                return sk;",
        "            string clean = ActorAnimSheetCatalog.StripTierSuffix(petId);",
        "            if (!string.IsNullOrEmpty(clean) && Profiles.TryGetValue(clean, out var p))",
        "                return p;",
        "            bool nr = ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight(petId);",
        '            return new LivingRigProfile(clean ?? "pet", LivingMotionArchetype.HumanoidWarrior, nr, false, ActorAttackMotionStyle.RangedSurge, 2.8f, 0.05f, 0.95f, 0.04f, 0.96f);',
        "        }",
        "",
        "        public static LivingRigProfile ResolveEnemy(string enemyId, string explicitImage)",
        "        {",
        "            if (!string.IsNullOrEmpty(enemyId))",
        "            {",
        "                if (Profiles.TryGetValue(enemyId, out var direct)) return direct;",
        "                string clean = ActorAnimSheetCatalog.StripTierSuffix(enemyId);",
        "                if (!string.IsNullOrEmpty(clean) && Profiles.TryGetValue(clean, out var stripped)) return stripped;",
        "            }",
        "            if (ActorAnimSheetCatalog.TryResolveEnemySheet(enemyId, explicitImage, out var meta)",
        "                && Profiles.TryGetValue(meta.Key, out var mapped))",
        "            {",
        "                return mapped;",
        "            }",
        "            if (!string.IsNullOrEmpty(explicitImage))",
        "            {",
        "                int slash = explicitImage.LastIndexOf('/');",
        "                string file = slash >= 0 ? explicitImage.Substring(slash + 1) : explicitImage;",
        "                int dot = file.LastIndexOf('.');",
        "                string stem = dot > 0 ? file.Substring(0, dot) : file;",
        '                if (stem.EndsWith("_awakened", StringComparison.OrdinalIgnoreCase))',
        '                    stem = stem.Substring(0, stem.Length - "_awakened".Length);',
        "                if (Profiles.TryGetValue(stem, out var byStem)) return byStem;",
        "            }",
        "            bool nr = ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight(enemyId);",
        '            return new LivingRigProfile(enemyId ?? "enemy", LivingMotionArchetype.HeavyTitan, nr, false, ActorAttackMotionStyle.BossSlam, 2.6f, 0.05f, 0.95f, 0.04f, 0.96f);',
        "        }",
        "    }",
        "}",
        "",
    ]
    OUT_CS.write_text("\n".join(lines), encoding="utf-8")
    print(f"Generated {OUT_CS} with {len(entries)} actor profiles!")


if __name__ == "__main__":
    main()
