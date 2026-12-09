#!/usr/bin/env python3
"""
Auto-measure tight alpha bounding boxes, anatomical shoulder/wing/tail proportions,
and verified native facing for ALL 100 pets + 5 skins + 16 monsters,
and emit unity/Assets/Scripts/Core/LivingRigCatalog.cs (pure C#, zero Unity dependency).
"""
import json
import re
from pathlib import Path
from typing import Dict, Tuple
import numpy as np
from PIL import Image

ROOT = Path("/Users/huyi/dk_proj/xiaochu2")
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

WINGED_IDS = {
    "pet_005", "skin_pet_005_dawn", "pet_006", "pet_011", "pet_012", "pet_013", "pet_014",
    "pet_024", "pet_035", "pet_036", "pet_041", "pet_046", "pet_048", "pet_054", "pet_058",
    "pet_076", "pet_081", "pet_082", "pet_084",
    "enemy_bat_fire", "enemy_bat_king_fire",
}

SERPENT_IDS = {
    "pet_016", "pet_020", "pet_021", "pet_022", "pet_023", "pet_025", "pet_042",
    "pet_059", "pet_060", "pet_063", "pet_064", "pet_066", "pet_069", "pet_093",
    "enemy_serpent_water", "enemy_serpent_king_water",
}

TOAD_IDS = {
    "enemy_toad_water", "enemy_sealward_toad_water", "pet_051", "pet_097",
}

SLIME_IDS = {
    "enemy_slime_wood", "enemy_moss_sprite_wood", "pet_062",
}

SCORPION_IDS = {
    "enemy_scorpion_metal", "enemy_scorpion_king_metal",
    "pet_030", "pet_037", "pet_065", "pet_078", "pet_090", "pet_092",
}

QUADRUPED_IDS = {
    "pet_007", "skin_pet_007_opera", "pet_015", "pet_017", "pet_018", "pet_019",
    "pet_031", "pet_034", "pet_040", "pet_043", "pet_061", "pet_073", "pet_075",
    "pet_077", "pet_080", "pet_085", "pet_088", "pet_089", "pet_094", "pet_098", "pet_100",
}

HEAVY_IDS = {
    "pet_001", "pet_009", "skin_pet_009_temple", "pet_027", "pet_028", "pet_029",
    "pet_033", "pet_039", "pet_044", "pet_047", "pet_049", "pet_050", "pet_052",
    "pet_057", "pet_067", "pet_071", "pet_074", "pet_079", "pet_086", "pet_087",
    "pet_091", "pet_095", "pet_096", "pet_099",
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


def measure_alpha_bounds(img_path: Path) -> Tuple[float, float, float, float]:
    """Return Unity UV-space tight bounds (uMin, uMax, vMin, vMax) where v=0 is bottom, v=1 is top."""
    if not img_path.exists():
        return (0.05, 0.95, 0.04, 0.96)
    im = Image.open(img_path).convert("RGBA")
    arr = np.asarray(im)
    h, w = arr.shape[:2]
    ys, xs = np.where(arr[:, :, 3] > 18)
    if len(xs) == 0:
        return (0.05, 0.95, 0.04, 0.96)
    u0 = max(0.0, (int(xs.min()) - 2) / w)
    u1 = min(1.0, (int(xs.max()) + 3) / w)
    # PIL y=0 is top; Unity v=0 is bottom!
    v_top = min(1.0, (h - max(0, int(ys.min()) - 2)) / h)
    v_bot = max(0.0, (h - min(h, int(ys.max()) + 3)) / h)
    return (round(u0, 4), round(u1, 4), round(v_bot, 4), round(v_top, 4))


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
        u0, u1, v0, v1 = measure_alpha_bounds(img_p)
        arch = classify_archetype(aid)
        floating = aid in FLOATING_IDS
        if aid.startswith("enemy_"):
            native_right = False
            motion_style = "RangedSurge" if arch in ("SerpentDragon", "SlimeJiggle") else "BossSlam"
        else:
            native_right = aid not in NATIVE_LEFT_PETS_AND_SKINS
            motion_style = "MeleeDash" if aid in MELEE_DASH_IDS else "RangedSurge"
        # Archetype-tuned natural 60fps frequency
        freq = {
            "WingedHover": 5.8 if aid in ("pet_005", "skin_pet_005_dawn", "pet_006", "pet_011", "pet_058", "pet_084") else (7.6 if aid in ("pet_013", "pet_046", "pet_054", "pet_082") else 6.4),
            "SerpentDragon": 3.8,
            "ToadThroat": 2.9,
            "SlimeJiggle": 3.6,
            "ScorpionTail": 3.4,
            "QuadrupedFoxDeer": 3.3,
            "HeavyTitan": 2.2,
            "HumanoidWarrior": 2.9,
        }[arch]
        entries.append((aid, arch, native_right, floating, motion_style, freq, u0, u1, v0, v1))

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
        "",
        "        public LivingRigProfile(",
        "            string key,",
        "            LivingMotionArchetype archetype,",
        "            bool nativeFacingRight,",
        "            bool floating,",
        "            ActorAttackMotionStyle motionStyle,",
        "            float cycleFreq,",
        "            float uMin, float uMax, float vMin, float vMax)",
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
        "        }",
        "    }",
        "",
        "    /// <summary>",
        "    /// 全 121 角色（100 灵宠 + 5 皮肤 + 16 AAA 怪物）60fps Live2D 级骨骼蒙皮网格参数目录：",
        "    /// - 精确离线测量非透明像素包围盒 (UMin..UMax, VMin..VMax)，使 20×20 蒙皮网格紧贴角色轮廓零浪费；",
        "    /// - 8 大解剖学动态原型（翼展扇翅 / 人形披风兵器 / 四足摆尾 / 蛟龙游弋 / 重装呼气 / 软泥果冻 / 毒蟾鸣囊 / 毒蝎摇尾）；",
        "    /// - 100% 统一我方朝右迎敌、敌方朝左迎战，彻底消除 3 帧幻灯片卡顿与背对怪物问题。",
        "    /// </summary>",
        "    public static class LivingRigCatalog",
        "    {",
        "        public static readonly Dictionary<string, LivingRigProfile> Profiles = BuildProfiles();",
        "",
        "        private static Dictionary<string, LivingRigProfile> BuildProfiles()",
        "        {",
        "            var d = new Dictionary<string, LivingRigProfile>(140, StringComparer.OrdinalIgnoreCase);",
    ]
    for aid, arch, nr, fl, ms, fr, u0, u1, v0, v1 in entries:
        b_nr = "true" if nr else "false"
        b_fl = "true" if fl else "false"
        lines.append(
            f'            d["{aid}"] = new LivingRigProfile("{aid}", LivingMotionArchetype.{arch}, {b_nr}, {b_fl}, ActorAttackMotionStyle.{ms}, {fr:.2f}f, {u0:.4f}f, {u1:.4f}f, {v0:.4f}f, {v1:.4f}f);'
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
        '            return new LivingRigProfile(clean ?? "pet", LivingMotionArchetype.HumanoidWarrior, nr, false, ActorAttackMotionStyle.RangedSurge, 2.9f, 0.05f, 0.95f, 0.04f, 0.96f);',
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
