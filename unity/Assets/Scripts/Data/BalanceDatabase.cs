using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;

namespace PetTower.Data
{
    /// <summary>
    /// 数值单一真源数据库：启动时从 Resources/Data/balance.json 加载并建 O(1) 索引。
    /// </summary>
    public sealed class BalanceDatabase
    {
        private static BalanceDatabase _instance;
        public static BalanceDatabase Instance
        {
            get
            {
                if (_instance == null) LoadDefault();
                return _instance;
            }
        }

        public BalanceRoot Root { get; }
        public Dictionary<string, PetDef> PetMap { get; } = new Dictionary<string, PetDef>();
        public Dictionary<string, SkillDef> SkillMap { get; } = new Dictionary<string, SkillDef>();
        public Dictionary<string, StageDef> StageMap { get; } = new Dictionary<string, StageDef>();
        public Dictionary<string, PetSkinDef> SkinMap { get; } = new Dictionary<string, PetSkinDef>();
        public Dictionary<string, EnemyDef> MobMap { get; } = new Dictionary<string, EnemyDef>();
        public Dictionary<string, TowerBlessDef> TowerBlessMap { get; } = new Dictionary<string, TowerBlessDef>();
        public Dictionary<string, TowerLegacyNodeDef> TowerLegacyMap { get; } = new Dictionary<string, TowerLegacyNodeDef>();
        public Dictionary<int, List<StageDef>> StagesByChapter { get; } = new Dictionary<int, List<StageDef>>();
        public List<int> Chapters { get; } = new List<int>();
        public HashSet<string> MainlineStageIds { get; } = new HashSet<string>();

        public static readonly Dictionary<string, string> ElementNames = new Dictionary<string, string>
        {
            { "metal", "金" }, { "wood", "木" }, { "water", "水" }, { "fire", "火" }, { "earth", "土" }, { "heart", "心" },
        };

        private BalanceDatabase(BalanceRoot root)
        {
            Root = root ?? throw new ArgumentNullException(nameof(root));
            if (root.Pets != null)
            {
                foreach (var p in root.Pets) PetMap[p.Id] = p;
            }
            if (root.Skills != null)
            {
                foreach (var s in root.Skills) SkillMap[s.Id] = s;
            }
            if (root.Stages != null)
            {
                foreach (var st in root.Stages)
                {
                    StageMap[st.Id] = st;
                    MainlineStageIds.Add(st.Id);
                    if (!StagesByChapter.TryGetValue(st.Chapter, out var list))
                    {
                        list = new List<StageDef>();
                        StagesByChapter[st.Chapter] = list;
                        Chapters.Add(st.Chapter);
                    }
                    list.Add(st);
                }
                Chapters.Sort();
                foreach (var kv in StagesByChapter)
                {
                    kv.Value.Sort((a, b) => a.Index.CompareTo(b.Index));
                }
            }
            if (root.PetSkins != null)
            {
                foreach (var sk in root.PetSkins) SkinMap[sk.Id] = sk;
            }
            if (root.Mobs != null)
            {
                foreach (var m in root.Mobs) MobMap[m.Id] = m;
            }
            if (root.Tower?.Blesses != null)
            {
                foreach (var b in root.Tower.Blesses) TowerBlessMap[b.Id] = b;
            }
            if (root.Tower?.LegacyNodes != null)
            {
                foreach (var n in root.Tower.LegacyNodes) TowerLegacyMap[n.Id] = n;
            }
        }

        public static BalanceDatabase LoadDefault()
        {
            var ta = Resources.Load<TextAsset>("Data/balance");
            if (ta == null)
            {
                throw new InvalidOperationException("Missing Resources/Data/balance.json. Check unity/Assets/Resources/Data/balance.json.");
            }
            return LoadFromJson(ta.text);
        }

        public static BalanceDatabase LoadFromJson(string json)
        {
            var root = JsonConvert.DeserializeObject<BalanceRoot>(json);
            _instance = new BalanceDatabase(root);
            return _instance;
        }

        public PetDef GetPet(string id) => id != null && PetMap.TryGetValue(id, out var p) ? p : null;
        public SkillDef GetSkill(string id) => id != null && SkillMap.TryGetValue(id, out var s) ? s : null;
        public StageDef GetStage(string id) => id != null && StageMap.TryGetValue(id, out var st) ? st : null;
        public PetSkinDef GetSkin(string id) => id != null && SkinMap.TryGetValue(id, out var sk) ? sk : null;
        public EnemyDef GetMob(string id) => id != null && MobMap.TryGetValue(id, out var m) ? m : null;
        public TowerBlessDef GetTowerBless(string id) => id != null && TowerBlessMap.TryGetValue(id, out var b) ? b : null;
        public TowerLegacyNodeDef GetTowerLegacy(string id) => id != null && TowerLegacyMap.TryGetValue(id, out var n) ? n : null;

        public void RegisterExtraStage(StageDef stage)
        {
            if (stage == null || string.IsNullOrEmpty(stage.Id)) return;
            StageMap[stage.Id] = stage;
        }

        public List<PetSkinDef> GetSkinsOfPet(string petId)
        {
            var list = new List<PetSkinDef>();
            if (Root.PetSkins == null || string.IsNullOrEmpty(petId)) return list;
            for (int i = 0; i < Root.PetSkins.Count; i++)
            {
                if (Root.PetSkins[i].PetId == petId) list.Add(Root.PetSkins[i]);
            }
            return list;
        }

        public StageDef GetOrBuildEliteStage(StageDef baseStage)
        {
            if (baseStage == null || (baseStage.Type != "normal" && baseStage.Type != "boss")) return null;
            string suffix = Root.EliteMode?.IdSuffix ?? "_elite";
            if (baseStage.Id.EndsWith(suffix, StringComparison.Ordinal)) return baseStage;
            string eliteId = baseStage.Id + suffix;
            if (StageMap.TryGetValue(eliteId, out var existing)) return existing;

            bool isBossElite = baseStage.IsBoss || baseStage.Type == "boss";
            double baseDiffMult = Root.EliteMode?.DifficultyMult ?? 1.35;
            double diffMult = isBossElite
                ? 1.55
                : (baseStage.Chapter >= 17 ? Math.Max(baseDiffMult, 1.45) : baseDiffMult);
            double baseHpMult = baseStage.EnemyHpMult > 0.0 ? baseStage.EnemyHpMult : 1.0;
            double extraHpMult = isBossElite ? 1.45 : (baseStage.Chapter >= 17 ? 1.25 : 1.0);
            string tag = isBossElite ? "梦魇" : "精英";
            int turnBonus = isBossElite ? 3 : (Root.EliteMode?.StarTurnLimitBonus ?? 2);

            var elite = new StageDef
            {
                Id = eliteId,
                Chapter = baseStage.Chapter,
                Index = baseStage.Index,
                Name = $"{baseStage.Name} · {tag}",
                Element = baseStage.Element,
                Type = "elite",
                DropTableId = baseStage.DropTableId,
                Difficulty = baseStage.Difficulty * diffMult,
                EnemyHpMult = baseHpMult * extraHpMult,
                IsBoss = isBossElite,
                StarTurnLimit = baseStage.StarTurnLimit + turnBonus,
                Mechanics = baseStage.Mechanics != null ? new List<string>(baseStage.Mechanics) : new List<string>(),
                HintTags = baseStage.HintTags != null ? new List<string>(baseStage.HintTags) : new List<string>(),
                HintText = baseStage.HintText,
                DisplayLabel = $"{baseStage.Chapter}-{baseStage.Index} {baseStage.Name} · {tag}",
                Waves = baseStage.Waves,
            };
            StageMap[eliteId] = elite;
            return elite;
        }

        public StarProfile GetStarProfile(int star)
        {
            string key = star.ToString();
            if (Root.Growth.StarProfiles.TryGetValue(key, out var sp)) return sp;
            return Root.Growth.StarProfiles["1"];
        }

        public RarityDef GetRarity(int tier)
        {
            string key = tier.ToString();
            if (Root.Rarities.Profiles.TryGetValue(key, out var r)) return r;
            return Root.Rarities.Profiles["1"];
        }

        public double GetRaritySkillPower(int tier) =>
            Root.Rarities.SkillPower.TryGetValue(tier.ToString(), out var v) ? v : 1.0;

        public double GetRarityPassivePower(int tier) =>
            Root.Rarities.PassivePower.TryGetValue(tier.ToString(), out var v) ? v : 1.0;

        public double GetRarityAttribPower(int tier) =>
            Root.Rarities.AttribPower.TryGetValue(tier.ToString(), out var v) ? v : 1.0;

        public PetRoleProfile GetRole(string role) =>
            role != null && Root.Roles.TryGetValue(role, out var r) ? r : Root.Roles["attacker"];

        public StageTypeDef GetStageType(string type) =>
            type != null && Root.StageTypes.TryGetValue(type, out var t) ? t : Root.StageTypes["normal"];

        public DropTableDef GetDropTable(string id) =>
            id != null && Root.DropTables.TryGetValue(id, out var dt) ? dt : null;

        public TutorialGraceDef GetTutorialGrace(string stageId)
        {
            if (stageId != null && Root.Growth.TutorialGrace != null
                && Root.Growth.TutorialGrace.TryGetValue(stageId, out var g))
            {
                return g;
            }
            return new TutorialGraceDef { Hp = 1.0, Atk = 1.0 };
        }

        public bool HasNoviceMercy(string stageId) =>
            stageId != null && Root.Growth.NoviceMercy?.StageIds != null
            && Root.Growth.NoviceMercy.StageIds.Contains(stageId);

        public string GetChapterName(int chapter) =>
            Root.Defaults.ChapterNames.TryGetValue(chapter.ToString(), out var name)
                ? name
                : $"第{chapter}章";

        public string GetChapterRewardPet(int chapter) =>
            Root.Defaults.ChapterRewardPet != null
            && Root.Defaults.ChapterRewardPet.TryGetValue(chapter.ToString(), out var petId)
                ? petId
                : null;

        public List<StageDef> GetStagesOfChapter(int chapter) =>
            StagesByChapter.TryGetValue(chapter, out var list) ? list : new List<StageDef>();

        public StageDef NextMainlineStage(string stageId)
        {
            var stages = Root.Stages;
            for (int i = 0; i < stages.Count - 1; i++)
            {
                if (stages[i].Id == stageId) return stages[i + 1];
            }
            return null;
        }

        public int StageLevelNumber(string stageId)
        {
            var stages = Root.Stages;
            for (int i = 0; i < stages.Count; i++)
            {
                if (stages[i].Id == stageId) return i + 1;
            }
            return 0;
        }

        public string CounterElementOf(string enemyElement)
        {
            foreach (var kv in Root.Combat.ElementCounters)
            {
                if (kv.Value == enemyElement) return kv.Key;
            }
            return enemyElement;
        }

        public string ResistedElementOf(string enemyElement)
        {
            return Root.Combat.ElementCounters.TryGetValue(enemyElement, out var res) ? res : enemyElement;
        }

        public static string ElementName(string element) =>
            element != null && ElementNames.TryGetValue(element, out var n) ? n : (element ?? "");
    }
}
