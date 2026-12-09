using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 全量 100 只灵宠主动技能「文案次数 ↔ 伤害事件数 ↔ 视觉打击 VFX 步骤数 ↔ 手绘贴图资产」四方严格 1:1 回归门禁：
    /// 彻底杜绝“文案写 3/4/5 段攻击但特效只放 1 次、或双段重力+直伤吞掉第 2 段特效与飘字”的线上 Bug。
    /// </summary>
    public sealed class SkillMultiHitVfxTests
    {
        private static readonly Regex DescHitCountRegex = new Regex(@"(\d+)\s*段", RegexOptions.Compiled);
        private string _resourcesArtRoot;

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            _resourcesArtRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(balancePath), "..", "Art"));
        }

        private static SkillResult RunPetSkillForTest(PetDef pet, out SkillDef skill, BalanceDatabase db)
        {
            skill = SkillEngine.SkillForPet(pet, star: 3, level: 20, db: db);
            Assert.IsNotNull(skill, $"灵宠 {pet.Id} ({pet.Name}) 缺少主动技");

            var caster = new SkillCaster
            {
                Kind = "pet",
                PetDef = pet,
                Element = pet.Element,
                Atk = 1400,
                PetIndex = 0,
            };
            var ctx = new SkillRuntimeContext
            {
                Enemy = new SkillRuntimeEnemy
                {
                    Hp = 90000,
                    MaxHp = 90000,
                    Atk = 300,
                    Def = 80,
                    Element = "wood",
                },
                HeroHp = 4000,
                HeroMaxHp = 4000,
                TeamRcvTotal = 1200,
                TeamAtkTotal = 5500,
                TeamDamageBuffMult = 1.0,
                TeamSize = 5,
                LastCombo = 4,
                Rng = () => 0.5,
            };

            var res = SkillEngine.RunSkill(skill, caster, ctx, db);
            Assert.IsNotNull(res, $"技能执行失败: {pet.Id} {skill.Id}");
            int total = 0;
            for (int i = 0; i < res.DamageEvents.Count; i++)
                if (res.DamageEvents[i].Target == "enemy") total += res.DamageEvents[i].Amount;
            res.TotalDamage = total;
            return res;
        }

        [Test]
        public void All100Pets_SkillDesc_DamageEvents_VfxSteps_AndAssets_MatchStrictlyOneToOne()
        {
            var db = BalanceDatabase.Instance;
            Assert.IsNotNull(db.Root.Pets);
            Assert.GreaterOrEqual(db.Root.Pets.Count, 100, "应覆盖全部 100 只灵宠");

            int multiHitChecked = 0;
            int dualGravityChecked = 0;

            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                var pet = db.Root.Pets[i];
                var res = RunPetSkillForTest(pet, out var skill, db);

                int enemyHits = 0;
                for (int d = 0; d < res.DamageEvents.Count; d++)
                    if (res.DamageEvents[d].Target == "enemy") enemyHits++;

                var plan = SkillVfxChoreography.Resolve(skill, res, pet.Element);
                Assert.AreEqual(enemyHits, plan.ExpectedVisualHits,
                    $"{pet.Id} {pet.Name}「{skill.Name}」视觉打击次数必须严格等于伤害段数 (enemyHits={enemyHits})");
                Assert.AreEqual(enemyHits, plan.Steps.Count,
                    $"{pet.Id} {pet.Name}「{skill.Name}」Steps 数量必须严格等于伤害段数");

                // 校验文案明确声明「N 段」时：伤害段数 == N 且 VFX 步骤数 == N
                var m = DescHitCountRegex.Match(skill.Desc ?? "");
                if (m.Success)
                {
                    int descHits = int.Parse(m.Groups[1].Value);
                    Assert.AreEqual(descHits, enemyHits, $"{pet.Id} {pet.Name}「{skill.Name}」文案写 {descHits} 段，但 SkillEngine 产出 {enemyHits} 段");
                    Assert.AreEqual(descHits, plan.Steps.Count, $"{pet.Id} {pet.Name}「{skill.Name}」文案写 {descHits} 段，但 VFX 编排产出 {plan.Steps.Count} 段");
                    Assert.AreEqual(SkillVfxPlaybackMode.MultiHit, plan.Mode, $"{pet.Id} {pet.Name}「{skill.Name}」必须进入 MultiHit 模式");
                    multiHitChecked++;
                }

                // 校验双段重力+元素伤害（天外陨灭 / 沧溟涡灭）
                bool hasGravity = skill.Effects != null && skill.Effects.Exists(ef => ef.Kind == "gravity");
                bool hasDirectDmg = skill.Effects != null && skill.Effects.Exists(ef => ef.Kind == "damage");
                if (hasGravity && hasDirectDmg)
                {
                    Assert.AreEqual(SkillVfxPlaybackMode.GravityThenElement, plan.Mode, $"{pet.Id}「{skill.Name}」必须进入双段 GravityThenElement 模式");
                    Assert.AreEqual(2, plan.Steps.Count);
                    Assert.AreEqual(SkillStrikeVisualMotif.GravityCrush, plan.Steps[0].Motif);
                    Assert.IsFalse(plan.Steps[0].ApplyCounterOnFloat);
                    Assert.IsTrue(plan.Steps[1].ApplyCounterOnFloat);
                    Assert.IsTrue(plan.Steps[1].IsFinalFinisher);
                    dualGravityChecked++;
                }

                // 校验每一个视觉打击步骤绑定的手绘 AAA PNG 资产均真实存在（零占位几何/零缺失资源）
                var usedDamageIndices = new HashSet<int>();
                for (int s = 0; s < plan.Steps.Count; s++)
                {
                    var st = plan.Steps[s];
                    Assert.AreEqual(s, st.StrikeIndex);
                    Assert.AreEqual(plan.Steps.Count, st.TotalStrikes);
                    Assert.IsTrue(usedDamageIndices.Add(st.DamageEventIndex), $"{skill.Id} 不得重复绑定同一 DamageEvent");
                    Assert.IsFalse(string.IsNullOrEmpty(st.PrimarySpritePath));
                    string diskPath = Path.Combine(_resourcesArtRoot, st.PrimarySpritePath);
                    Assert.IsTrue(File.Exists(diskPath), $"缺少技能特效贴图资产: {diskPath} ({pet.Id} {skill.Id})");
                }
            }

            Assert.AreEqual(8, multiHitChecked, "全仓应精确覆盖全部 8 只多段连击灵宠");
            Assert.AreEqual(2, dualGravityChecked, "全仓应精确覆盖全部 2 只双段重力+元素爆发灵宠");
        }

        [Test]
        public void AllTenAffectedSkills_HaveAuthenticCopyAlignedMotifs_AndExactHitCounts()
        {
            var db = BalanceDatabase.Instance;
            var expected = new (string petId, string skillId, int hits, SkillVfxPlaybackMode mode, SkillStrikeVisualMotif firstMotif, SkillStrikeVisualMotif lastMotif)[]
            {
                ("pet_003", "pet_wood_multi_hit",      3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.WoodArrowVolley,  SkillStrikeVisualMotif.WoodArrowVolley),
                ("pet_035", "pet_metal_multi_hit_r",   3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.MetalFeatherDart, SkillStrikeVisualMotif.MetalFeatherDart),
                ("pet_060", "pet_water_multi_hit_r",   3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.WaterIceFang,     SkillStrikeVisualMotif.WaterIceFang),
                ("pet_072", "pet_fire_multi_hit_r",    3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.FireFlameClaw,    SkillStrikeVisualMotif.FireFlameClaw),
                ("pet_088", "pet_earth_multi_hit_r",   3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.EarthRockSpire,   SkillStrikeVisualMotif.EarthRockSpire),
                ("pet_092", "pet_earth_multi_hit_sr",  3, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.EarthStoneBlade,  SkillStrikeVisualMotif.EarthStoneBlade),
                ("pet_002", "pet_metal_multi_hit",     4, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.MetalSwordSlash,  SkillStrikeVisualMotif.MetalSwordSlash),
                ("pet_006", "pet_water_multi_hit",     5, SkillVfxPlaybackMode.MultiHit,           SkillStrikeVisualMotif.WaterIceArrow,    SkillStrikeVisualMotif.WaterIceArrow),
                ("pet_026", "pet_skyfall_gravity",     2, SkillVfxPlaybackMode.GravityThenElement, SkillStrikeVisualMotif.GravityCrush,     SkillStrikeVisualMotif.FireSkyfallMeteor),
                ("pet_070", "pet_sig_water_maelstrom", 2, SkillVfxPlaybackMode.GravityThenElement, SkillStrikeVisualMotif.GravityCrush,     SkillStrikeVisualMotif.WaterMaelstromBeam),
            };

            foreach (var item in expected)
            {
                var pet = db.GetPet(item.petId);
                Assert.IsNotNull(pet, $"找不到灵宠 {item.petId}");
                var res = RunPetSkillForTest(pet, out var skill, db);
                Assert.AreEqual(item.skillId, skill.Id);

                var plan = SkillVfxChoreography.Resolve(skill, res, pet.Element);
                Assert.AreEqual(item.mode, plan.Mode, $"{item.petId} 模式不匹配");
                Assert.AreEqual(item.hits, plan.ExpectedVisualHits, $"{item.petId} 视觉段数不匹配");
                Assert.AreEqual(item.hits, plan.Steps.Count, $"{item.petId} 步骤数不匹配");
                Assert.AreEqual(item.firstMotif, plan.Steps[0].Motif, $"{item.petId} 首段特效主题不匹配");
                Assert.AreEqual(item.lastMotif, plan.Steps[plan.Steps.Count - 1].Motif, $"{item.petId} 终结段特效主题不匹配");
                Assert.IsTrue(plan.Steps[plan.Steps.Count - 1].IsFinalFinisher);
                if (item.hits > 1)
                {
                    Assert.Greater(plan.Steps[0].StaggerAfterLaunchSec, 0.10f, "多段打击必须有肉眼可分辨间隔");
                }
            }
        }
    }
}
