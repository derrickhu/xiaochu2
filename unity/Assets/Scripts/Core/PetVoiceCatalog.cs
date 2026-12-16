using System;
using System.Collections.Generic;

namespace PetTower.Core
{
    public enum PetVoiceContext
    {
        HomeTap = 0,
        DetailInspect = 1,
        TeamEquip = 2,
        BattleSkill = 3,
        BattleUltimate = 4,
        GachaReveal = 5,
        MascotGuide = 6,
    }

    /// <summary>
    /// 全 100 灵宠「双轨分级声学档案」（零引擎依赖，供 AudioManager 运行时与 NUnit 全量回归共享）：
    /// - Tier A（化形/通灵核心 UR + 引路灵狐小灵）：ElevenLabs 灵兽/兵器起音 + MiniMax 情感演艺配音 + 空间母带（vo_pet_*）；
    /// - Tier B（全 100 宠 12 大纯正仙兽原声家族）：ElevenLabs 定制有机灵兽鸣叫 + 五行器乐灵韵 + 逐宠确定性微音高（cry_pet_*），绝不强塞播音腔人话！
    /// </summary>
    public static class PetVoiceCatalog
    {
        public const string MascotWelcomeClip = "vo_pet_xiaoling";

        /// <summary>全部物理落盘的 23 条顶级配音与灵兽原声短文件名（1 引路灵狐 + 全 10 只 UR 独立配音 + 12 灵兽原声家族，供启动校验与 NUnit 100% 物理存在守护）。</summary>
        public static readonly string[] AllVoiceAndCryClips =
        {
            "vo_pet_xiaoling",
            "vo_pet_jianji",
            "vo_pet_binglong",
            "vo_pet_fentian",
            "vo_pet_yuchan",
            "vo_pet_guhu",
            "vo_pet_xuanjing",
            "vo_pet_tianmo",
            "vo_pet_jiachong",
            "vo_pet_shenluan",
            "vo_pet_houtu",
            "cry_pet_rhino",
            "cry_pet_deer",
            "cry_pet_crane",
            "cry_pet_fox",
            "cry_pet_dragon",
            "cry_pet_wolf",
            "cry_pet_moss",
            "cry_pet_golem",
            "cry_pet_serpent",
            "cry_pet_tortoise",
            "cry_pet_phoenix",
            "cry_pet_fairy",
        };

        /// <summary>全 10 只 UR 灵宠一对一独立专属声优配音映射（严禁缺漏或复用）。</summary>
        private static readonly Dictionary<string, string> SignatureUrVoices = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["pet_002"] = "vo_pet_jianji",    // 锋芒剑姬 UR
            ["pet_006"] = "vo_pet_binglong",  // 玄冰龙皇 UR
            ["pet_008"] = "vo_pet_fentian",   // 焚天魔将 UR
            ["pet_013"] = "vo_pet_yuchan",    // 雷纹玉蝉 UR
            ["pet_018"] = "vo_pet_guhu",      // 混沌骨狐 UR
            ["pet_022"] = "vo_pet_xuanjing",  // 归墟玄鲸 UR
            ["pet_026"] = "vo_pet_tianmo",    // 天外魔君 UR
            ["pet_030"] = "vo_pet_jiachong",  // 裂隙甲虫 UR
            ["pet_058"] = "vo_pet_shenluan",  // 建木神鸾 UR
            ["pet_100"] = "vo_pet_houtu",     // 后土神麒 UR
        };

        private static readonly Dictionary<string, string> ExactPetCryOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["pet_001"] = "cry_pet_rhino",    // 裂甲铁犀
            ["pet_002"] = "cry_pet_fox",      // 锋芒剑姬
            ["pet_003"] = "cry_pet_moss",     // 青藤连弩手
            ["pet_004"] = "cry_pet_deer",     // 灵鹿医者
            ["pet_005"] = "cry_pet_crane",    // 冰魄仙鹤
            ["pet_006"] = "cry_pet_dragon",   // 玄冰龙皇
            ["pet_007"] = "cry_pet_wolf",     // 炽羽火狐
            ["pet_008"] = "cry_pet_wolf",     // 焚天魔将
            ["pet_009"] = "cry_pet_golem",    // 磐石守卫
            ["pet_010"] = "cry_pet_tortoise", // 厚土娘娘
            ["pet_011"] = "cry_pet_phoenix",  // 金羽仙鹤
            ["pet_013"] = "cry_pet_fairy",    // 雷纹玉蝉
            ["pet_014"] = "cry_pet_phoenix",  // 玄影天鹏
            ["pet_015"] = "cry_pet_deer",     // 玉角灵羊
        };

        /// <summary>解析指定灵宠在指定场景下的最佳音频短名（不含目录与 .mp3）、微调音高及是否属于完整声优台词。</summary>
        public static string ResolveClip(
            string petId,
            string petName,
            string element,
            PetVoiceContext context,
            out float pitch,
            out bool isFullVoiceLine)
        {
            if (context == PetVoiceContext.MascotGuide)
            {
                pitch = 1.0f;
                isFullVoiceLine = true;
                return MascotWelcomeClip;
            }

            string cleanId = NormalizePetId(petId);
            string sigClip = null;
            bool hasSignature = !string.IsNullOrEmpty(cleanId) && SignatureUrVoices.TryGetValue(cleanId, out sigClip);
            if (hasSignature && (context == PetVoiceContext.BattleUltimate
                || context == PetVoiceContext.BattleSkill
                || context == PetVoiceContext.GachaReveal
                || context == PetVoiceContext.DetailInspect
                || context == PetVoiceContext.HomeTap))
            {
                pitch = 1.0f;
                isFullVoiceLine = true;
                return sigClip;
            }

            isFullVoiceLine = false;
            string cry = ResolveBeastCry(cleanId, petName, element);
            pitch = ComputeStablePetPitch(cleanId);
            return cry;
        }

        public static string ResolveBeastCry(string petId, string petName, string element)
        {
            string cleanId = NormalizePetId(petId);
            if (!string.IsNullOrEmpty(cleanId) && ExactPetCryOverrides.TryGetValue(cleanId, out string exact))
                return exact;

            string n = petName ?? string.Empty;
            if (ContainsAny(n, "龙", "蛟", "螭", "蜃")) return "cry_pet_dragon";
            if (ContainsAny(n, "凤", "鸾", "鹏", "雀", "鹰", "雕", "枭")) return "cry_pet_phoenix";
            if (ContainsAny(n, "鹤", "鹭", "雁", "鸥", "羽")) return "cry_pet_crane";
            if (ContainsAny(n, "鹿", "羊", "麟", "麒", "骏", "马")) return "cry_pet_deer";
            if (ContainsAny(n, "犀", "牛", "象", "熊", "猪", "甲", "锤")) return "cry_pet_rhino";
            if (ContainsAny(n, "狼", "虎", "狮", "豹", "炎", "炽", "魔")) return "cry_pet_wolf";
            if (ContainsAny(n, "狐", "狸", "猫", "兔", "鼠", "剑")) return "cry_pet_fox";
            if (ContainsAny(n, "蝉", "蝶", "蜂", "萤", "仙", "灵", "花", "莲")) return "cry_pet_fairy";
            if (ContainsAny(n, "龟", "玄", "鳖", "蟹", "贝")) return "cry_pet_tortoise";
            if (ContainsAny(n, "蛇", "蟒", "鲸", "鳐", "鱼", "鲲", "潮")) return "cry_pet_serpent";
            if (ContainsAny(n, "石", "岩", "傀", "土", "山", "岳", "铁", "盾")) return "cry_pet_golem";
            if (ContainsAny(n, "藤", "苔", "木", "竹", "树", "苗", "草", "芽")) return "cry_pet_moss";

            switch ((element ?? string.Empty).ToLowerInvariant())
            {
                case "fire": return "cry_pet_wolf";
                case "water": return "cry_pet_serpent";
                case "wood": return "cry_pet_moss";
                case "earth": return "cry_pet_golem";
                case "metal": return "cry_pet_phoenix";
                default: return "cry_pet_fox";
            }
        }

        private static string NormalizePetId(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return string.Empty;
            int us = petId.IndexOf("_awakened", StringComparison.OrdinalIgnoreCase);
            return us > 0 ? petId.Substring(0, us) : petId;
        }

        private static bool ContainsAny(string src, params string[] keys)
        {
            if (string.IsNullOrEmpty(src)) return false;
            for (int i = 0; i < keys.Length; i++)
            {
                if (src.IndexOf(keys[i], StringComparison.Ordinal) >= 0) return true;
            }
            return false;
        }

        private static float ComputeStablePetPitch(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return 1.0f;
            int hash = 17;
            for (int i = 0; i < petId.Length; i++) hash = hash * 31 + petId[i];
            int bucket = Math.Abs(hash) % 9; // -4..+4
            return 0.94f + bucket * 0.015f; // [0.94, 1.06]
        }
    }
}
