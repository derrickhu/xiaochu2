using System;
using System.Collections.Generic;

namespace PetTower.Core
{
    public enum ActorAttackMotionStyle
    {
        RangedSurge = 0,   // 远程/法术/吐息：蓄力后仰 -> 爆发前倾施法/连射 + 残影微冲
        MeleeDash = 1,     // 近战/重装/剑士：蓄力压低 -> 3 道流光残影高速冲刺中场挥斩 + 顿帧回弹
        BossSlam = 2,      // 怪物/首领压迫扑击：高举蓄威 -> 重压前扑猛砸/喷吐 + 震屏回位
    }

    public readonly struct ActorAnimMeta
    {
        public readonly string Key;
        public readonly bool NativeFacingRight;
        public readonly bool Floating;
        public readonly ActorAttackMotionStyle MotionStyle;
        public readonly float IdleFps;

        public ActorAnimMeta(string key, bool nativeFacingRight, bool floating, ActorAttackMotionStyle motionStyle, float idleFps = 5.6f)
        {
            Key = key;
            NativeFacingRight = nativeFacingRight;
            Floating = floating;
            MotionStyle = motionStyle;
            IdleFps = idleFps;
        }
    }

    /// <summary>
    /// 全图鉴 100 灵宠 + 5 皮肤 + 16 AAA 怪物 朝向目录与 6 帧动作图集注册表（3×2 格 = idle_0, idle_1, idle_2, windup, strike, hit）：
    /// 1. 100% 消除战斗中「灵宠脸朝左背对怪物」的朝向穿帮问题；
    /// 2. 统一映射 34 个怪物配置至 16 套全新无裁边 6 帧动画怪物，彻底废除旧版 9 张切半残图与 boss_main 劫持；
    /// 3. 纯 C# 无 UnityEngine 依赖，可在 Headless NUnit 全量回归测试。
    /// </summary>
    public static class ActorAnimSheetCatalog
    {
        public const int SheetCols = 3;
        public const int SheetRows = 2;
        public const int FrameCount = 6;

        public const int FrameIdle0 = 0;
        public const int FrameIdle1 = 1;
        public const int FrameIdle2 = 2;
        public const int FrameWindup = 3;
        public const int FrameStrike = 4;
        public const int FrameHit = 5;

        // 人工全量 105 张图目检验证的原图原生朝左集合（战斗内放左侧编队时必须水平翻转朝右面对怪物！）
        // 注：pet_044/055/056/058/070/071/084/086/099/100 已重绘为统一厚涂仙侠且原生朝右，不再水平翻转。
        private static readonly HashSet<string> NativeLeftFacingIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "pet_001", "pet_002", "pet_003", "pet_004", "pet_005", "pet_006", "pet_007", "pet_008",
            "pet_011", "pet_012", "pet_013", "pet_014", "pet_015", "pet_016", "pet_017", "pet_018",
            "pet_019", "pet_021", "pet_022", "pet_024", "pet_025", "pet_026", "pet_027", "pet_028",
            "pet_030", "pet_031", "pet_034", "pet_035", "pet_037", "pet_040", "pet_041", "pet_042",
            "pet_043", "pet_045", "pet_047", "pet_048", "pet_050", "pet_051", "pet_053",
            "pet_054", "pet_059", "pet_060", "pet_061", "pet_072",
            "pet_074", "pet_076", "pet_077", "pet_078", "pet_079", "pet_081", "pet_082",
            "pet_085", "pet_089", "pet_090", "pet_091", "pet_093", "pet_094", "pet_097",
            "skin_pet_001_charge", "skin_pet_003_moonvine", "skin_pet_005_dawn", "skin_pet_007_opera",
        };

        // 全部 52 套 AAA 6 帧动作图集（16 怪物 + 5 皮肤 + 31 核心/UR/Boss 灵宠）
        public static readonly Dictionary<string, ActorAnimMeta> Sheets = BuildSheets();

        // 34 个 balance.json 怪物 ID -> 16 套专属 6 帧动画怪物映射表
        private static readonly Dictionary<string, string> MobAliasToSheet = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["enemy_slime_wood"] = "enemy_slime_wood",
            ["enemy_slime_wood_tutor"] = "enemy_slime_wood",
            ["enemy_bind_slime_wood"] = "enemy_slime_wood",
            ["enemy_moss_sprite_wood"] = "enemy_moss_sprite_wood",
            ["enemy_vine_slime_wood"] = "enemy_moss_sprite_wood",
            ["enemy_ward_slime_wood"] = "enemy_moss_sprite_wood",

            ["enemy_toad_water"] = "enemy_toad_water",
            ["enemy_sealward_toad_water"] = "enemy_sealward_toad_water",

            ["enemy_bat_fire"] = "enemy_bat_fire",
            ["enemy_cinder_imp_fire"] = "enemy_bat_fire",
            ["enemy_knot_bat_fire"] = "enemy_bat_fire",
            ["enemy_bat_king_fire"] = "enemy_bat_king_fire",
            ["enemy_bat_swarm_fire"] = "enemy_bat_king_fire",
            ["enemy_wither_bat_fire"] = "enemy_bat_king_fire",

            ["enemy_golem_earth"] = "enemy_golem_earth",
            ["enemy_pebble_earth"] = "enemy_golem_earth",
            ["enemy_golem_bulwark_earth"] = "enemy_golem_bulwark_earth",
            ["enemy_wuxing_golem_earth"] = "enemy_golem_bulwark_earth",
            ["enemy_grit_golem_earth"] = "enemy_golem_bulwark_earth",

            ["enemy_scorpion_metal"] = "enemy_scorpion_metal",
            ["enemy_thorn_scorpion_metal"] = "enemy_scorpion_metal",
            ["enemy_scorpion_swarm_metal"] = "enemy_scorpion_metal",
            ["enemy_blunt_scorpion_metal"] = "enemy_scorpion_metal",
            ["enemy_scorpion_king_metal"] = "enemy_scorpion_king_metal",
            ["enemy_gatelord_metal"] = "enemy_scorpion_king_metal",

            ["enemy_serpent_water"] = "enemy_serpent_water",
            ["enemy_devour_serpent_water"] = "enemy_serpent_water",
            ["enemy_chain_serpent_water"] = "enemy_serpent_water",
            ["enemy_serpent_king_water"] = "enemy_serpent_king_water",

            ["enemy_bamboo_tyrant_wood"] = "enemy_bamboo_tyrant_wood",
            ["enemy_boss_wood"] = "enemy_bamboo_tyrant_wood",
            ["boss_main"] = "enemy_bamboo_tyrant_wood",
            ["enemy_wuxing_tyrant_wood"] = "enemy_wuxing_tyrant_wood",

            ["enemy_crystal_boss_earth"] = "enemy_crystal_boss_earth",
            ["enemy_crystal_warden_earth"] = "enemy_crystal_boss_earth",
            ["enemy_thunderlord_boss_wood"] = "enemy_thunderlord_boss_wood",
        };

        private static Dictionary<string, ActorAnimMeta> BuildSheets()
        {
            var d = new Dictionary<string, ActorAnimMeta>(StringComparer.OrdinalIgnoreCase);
            void Add(string k, bool right, bool floating, ActorAttackMotionStyle style, float fps = 5.6f)
                => d[k] = new ActorAnimMeta(k, right, floating, style, fps);

            // 16 AAA 怪物（全部 6 帧原生朝左面对我方灵宠！）
            Add("enemy_slime_wood", false, false, ActorAttackMotionStyle.BossSlam, 5.4f);
            Add("enemy_moss_sprite_wood", false, true, ActorAttackMotionStyle.RangedSurge, 5.2f);
            Add("enemy_toad_water", false, false, ActorAttackMotionStyle.BossSlam, 5.0f);
            Add("enemy_sealward_toad_water", false, false, ActorAttackMotionStyle.BossSlam, 5.0f);
            Add("enemy_bat_fire", false, true, ActorAttackMotionStyle.BossSlam, 6.8f);
            Add("enemy_bat_king_fire", false, true, ActorAttackMotionStyle.BossSlam, 6.4f);
            Add("enemy_golem_earth", false, false, ActorAttackMotionStyle.BossSlam, 4.4f);
            Add("enemy_golem_bulwark_earth", false, false, ActorAttackMotionStyle.BossSlam, 4.2f);
            Add("enemy_scorpion_metal", false, false, ActorAttackMotionStyle.BossSlam, 5.8f);
            Add("enemy_scorpion_king_metal", false, false, ActorAttackMotionStyle.BossSlam, 5.4f);
            Add("enemy_serpent_water", false, false, ActorAttackMotionStyle.RangedSurge, 5.6f);
            Add("enemy_serpent_king_water", false, false, ActorAttackMotionStyle.BossSlam, 5.2f);
            Add("enemy_bamboo_tyrant_wood", false, false, ActorAttackMotionStyle.BossSlam, 4.8f);
            Add("enemy_wuxing_tyrant_wood", false, false, ActorAttackMotionStyle.BossSlam, 5.0f);
            Add("enemy_crystal_boss_earth", false, false, ActorAttackMotionStyle.BossSlam, 4.4f);
            Add("enemy_thunderlord_boss_wood", false, true, ActorAttackMotionStyle.BossSlam, 5.6f);

            // 5 限定皮肤（全部 6 帧原生朝右面对怪物！）
            Add("skin_pet_001_charge", true, false, ActorAttackMotionStyle.MeleeDash, 5.6f);
            Add("skin_pet_003_moonvine", true, false, ActorAttackMotionStyle.RangedSurge, 5.8f);
            Add("skin_pet_005_dawn", true, true, ActorAttackMotionStyle.RangedSurge, 6.4f);
            Add("skin_pet_007_opera", true, false, ActorAttackMotionStyle.MeleeDash, 6.2f);
            Add("skin_pet_009_temple", true, false, ActorAttackMotionStyle.MeleeDash, 4.8f);

            // 31 核心/UR/Boss 灵宠（全部 6 帧原生朝右面对怪物！）
            Add("pet_001", true, false, ActorAttackMotionStyle.MeleeDash, 5.4f);
            Add("pet_002", true, false, ActorAttackMotionStyle.MeleeDash, 6.2f);
            Add("pet_003", true, false, ActorAttackMotionStyle.RangedSurge, 5.8f);
            Add("pet_004", true, false, ActorAttackMotionStyle.RangedSurge, 5.2f);
            Add("pet_005", true, true, ActorAttackMotionStyle.RangedSurge, 6.4f);
            Add("pet_006", true, true, ActorAttackMotionStyle.RangedSurge, 6.0f);
            Add("pet_007", true, false, ActorAttackMotionStyle.MeleeDash, 6.2f);
            Add("pet_008", true, false, ActorAttackMotionStyle.MeleeDash, 6.0f);
            Add("pet_009", true, false, ActorAttackMotionStyle.MeleeDash, 4.6f);
            Add("pet_010", true, true, ActorAttackMotionStyle.RangedSurge, 5.2f);
            Add("pet_011", true, true, ActorAttackMotionStyle.RangedSurge, 6.2f);
            Add("pet_013", true, true, ActorAttackMotionStyle.MeleeDash, 6.8f);
            Add("pet_016", true, true, ActorAttackMotionStyle.RangedSurge, 5.6f);
            Add("pet_017", true, false, ActorAttackMotionStyle.RangedSurge, 5.6f);
            Add("pet_018", true, false, ActorAttackMotionStyle.MeleeDash, 6.0f);
            Add("pet_022", true, true, ActorAttackMotionStyle.RangedSurge, 5.2f);
            Add("pet_025", true, true, ActorAttackMotionStyle.RangedSurge, 5.8f);
            Add("pet_026", true, false, ActorAttackMotionStyle.RangedSurge, 5.4f);
            Add("pet_028", true, false, ActorAttackMotionStyle.MeleeDash, 4.6f);
            Add("pet_029", true, false, ActorAttackMotionStyle.MeleeDash, 5.2f);
            Add("pet_030", true, false, ActorAttackMotionStyle.MeleeDash, 5.6f);
            Add("pet_044", true, false, ActorAttackMotionStyle.MeleeDash, 5.0f);
            Add("pet_055", true, false, ActorAttackMotionStyle.MeleeDash, 5.6f);
            Add("pet_056", true, false, ActorAttackMotionStyle.RangedSurge, 5.8f);
            Add("pet_058", true, true, ActorAttackMotionStyle.RangedSurge, 6.2f);
            Add("pet_070", true, false, ActorAttackMotionStyle.MeleeDash, 5.6f);
            Add("pet_071", true, false, ActorAttackMotionStyle.MeleeDash, 4.8f);
            Add("pet_084", true, false, ActorAttackMotionStyle.MeleeDash, 6.0f);
            Add("pet_086", true, false, ActorAttackMotionStyle.MeleeDash, 4.8f);
            Add("pet_099", true, false, ActorAttackMotionStyle.MeleeDash, 4.8f);
            Add("pet_100", true, false, ActorAttackMotionStyle.MeleeDash, 5.6f);
            return d;
        }

        public static string GetSheetLogicalPath(string sheetKey)
            => string.IsNullOrEmpty(sheetKey) ? "" : $"subpackages/pkg-anim/actors/{sheetKey}_sheet.png";

        public static bool TryResolvePetSheet(string petId, string skinId, out ActorAnimMeta meta)
        {
            if (!string.IsNullOrEmpty(skinId) && Sheets.TryGetValue(skinId, out meta))
                return true;
            string cleanPet = StripTierSuffix(petId);
            if (!string.IsNullOrEmpty(cleanPet) && Sheets.TryGetValue(cleanPet, out meta))
                return true;
            meta = default;
            return false;
        }

        public static bool TryResolveEnemySheet(string enemyId, string explicitImage, out ActorAnimMeta meta)
        {
            if (!string.IsNullOrEmpty(enemyId))
            {
                if (Sheets.TryGetValue(enemyId, out meta)) return true;
                if (MobAliasToSheet.TryGetValue(enemyId, out var mapped) && Sheets.TryGetValue(mapped, out meta))
                    return true;
                string stripped = StripTierSuffix(enemyId);
                if (!string.IsNullOrEmpty(stripped) && Sheets.TryGetValue(stripped, out meta))
                    return true;
            }
            if (!string.IsNullOrEmpty(explicitImage))
            {
                string stem = FileStem(explicitImage);
                if (!string.IsNullOrEmpty(stem))
                {
                    if (stem.EndsWith("_awakened", StringComparison.OrdinalIgnoreCase))
                        stem = stem.Substring(0, stem.Length - "_awakened".Length);
                    if (Sheets.TryGetValue(stem, out meta)) return true;
                    if (MobAliasToSheet.TryGetValue(stem, out var mapped) && Sheets.TryGetValue(mapped, out meta))
                        return true;
                }
            }
            meta = default;
            return false;
        }

        /// <summary>判断任意单张原画立绘（含未出 6 帧表的 69 只灵宠）是否原生朝左。</summary>
        public static bool IsSingleSpriteNativeFacingRight(string actorIdOrSkinId)
        {
            if (string.IsNullOrEmpty(actorIdOrSkinId)) return true;
            string clean = StripTierSuffix(actorIdOrSkinId);
            if (clean.StartsWith("enemy_", StringComparison.OrdinalIgnoreCase))
                return false; // 怪物原图统一朝左
            if (NativeLeftFacingIds.Contains(clean))
                return false;
            return true;
        }

        /// <summary>返回水平缩放符号（+1 不翻转 / -1 水平镜像），确保我方永远朝右打怪、敌方永远朝左迎战。</summary>
        public static float ComputeHorizontalFlip(bool nativeFacingRight, bool wantFacingRight)
            => nativeFacingRight == wantFacingRight ? 1f : -1f;

        /// <summary>将平滑 4 拍 Ping-Pong 闲置周期映射到帧序号 [0, 1, 2, 1]。</summary>
        public static int EvaluateIdleFrameIndex(float timeSec, float phaseOffset, float idleFps)
        {
            float fps = idleFps > 0.5f ? idleFps : 5.6f;
            int step = ((int)Math.Floor((timeSec + phaseOffset) * fps)) & 3;
            switch (step)
            {
                case 0: return FrameIdle0;
                case 1: return FrameIdle1;
                case 2: return FrameIdle2;
                default: return FrameIdle1;
            }
        }

        /// <summary>根据攻击归一化进度 u (0..1) 精确返回当前动作关键帧（蓄力 -> 爆发峰值 -> 收招缓冲）。</summary>
        public static int EvaluateAttackFrameIndex(float actionU)
        {
            if (actionU < 0.30f) return FrameWindup;
            if (actionU < 0.72f) return FrameStrike;
            return FrameIdle2;
        }

        public static string StripTierSuffix(string id)
        {
            if (string.IsNullOrEmpty(id)) return "";
            int hash = id.IndexOf('#');
            return hash >= 0 ? id.Substring(0, hash) : id;
        }

        private static string FileStem(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string norm = path.Replace('\\', '/');
            int slash = norm.LastIndexOf('/');
            string name = slash >= 0 ? norm.Substring(slash + 1) : norm;
            int dot = name.LastIndexOf('.');
            return dot > 0 ? name.Substring(0, dot) : name;
        }
    }
}
