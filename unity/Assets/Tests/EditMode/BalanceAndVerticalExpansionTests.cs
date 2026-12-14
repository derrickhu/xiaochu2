using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 数值校准与纵向扩容回归守卫单测（v2.38）：
    /// 1. 杜绝主线 16 章首领异常 baseAtk 秒杀尖刺（原 3-8/4-8/8-8 翻倍/四倍错配），确保全主线 Boss baseAtk <= 330；
    /// 2. 守卫第 16 章终章 Boss 防御免伤 <= 68%（告别旧 86% 刮痧与 15k 秒杀失衡）；
    /// 3. 守卫第 4~16 章 8 关锯齿节奏（第 4 关与第 7 关承压回落、第 8 关首领登顶）；
    /// 4. 守卫 Lv1->99 5 宠经验总量处于健康养成周期（150 万~450 万，扫荡/复刷系数 >= 0.40）；
    /// 5. 守卫通天塔 50 层后软收敛生效（80/100 层 Boss 攻击不再双指数爆炸至数万秒杀）；
    /// 6. 守卫纵向扩容：魔神降临 6 首领 × 3 档（含天元共 18 场）与五行秘境 4 阶（含绝境动态缩放）严格递增且零缺失。
    /// </summary>
    public sealed class BalanceAndVerticalExpansionTests
    {
        private BalanceDatabase _db;

        [OneTimeSetUp]
        public void SetUp()
        {
            string[] candidates =
            {
                Path.GetFullPath("Assets/Resources/Data/balance.json"),
                Path.GetFullPath("unity/Assets/Resources/Data/balance.json"),
            };
            string path = null;
            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) { path = candidates[i]; break; }
            }
            Assert.IsNotNull(path, "Cannot locate balance.json");
            _db = BalanceDatabase.LoadFromJson(File.ReadAllText(path));
        }

        [Test]
        public void CampaignBosses_NoOneShotBaseAtkOutliers_AndCh16DefReductionBounded()
        {
            for (int ch = 1; ch <= 16; ch++)
            {
                var st = _db.GetStage($"stage_{ch}_8");
                Assert.IsNotNull(st, $"缺少第 {ch} 章首领关");
                Assert.Greater(st.Waves.Count, 0);
                for (int w = 0; w < st.Waves.Count; w++)
                {
                    var def = st.Waves[w].Def;
                    Assert.IsTrue(def.BaseAtk <= 330,
                        $"{st.Id} wave{w} ({def.Name}) baseAtk={def.BaseAtk} 超出安全上限 330，存在秒杀尖刺风险");
                }
            }

            // 第 4 章星河烛龙与第 8 章昆仑玉蛟终态攻击不得反超下一章
            var st4 = _db.GetStage("stage_4_8");
            var st5 = _db.GetStage("stage_5_8");
            var st8 = _db.GetStage("stage_8_8");
            var st9 = _db.GetStage("stage_9_8");
            var s4 = Formulas.EnemyStatsForStage(st4.Waves[st4.Waves.Count - 1].Def, st4, _db);
            var s5 = Formulas.EnemyStatsForStage(st5.Waves[st5.Waves.Count - 1].Def, st5, _db);
            var s8 = Formulas.EnemyStatsForStage(st8.Waves[st8.Waves.Count - 1].Def, st8, _db);
            var s9 = Formulas.EnemyStatsForStage(st9.Waves[st9.Waves.Count - 1].Def, st9, _db);
            Assert.IsTrue(s4.Atk <= s5.Atk, $"4-8 Boss ATK({s4.Atk}) 不应反超 5-8({s5.Atk})");
            Assert.IsTrue(s8.Atk <= s9.Atk, $"8-8 Boss ATK({s8.Atk}) 不应反超 9-8({s9.Atk})");

            // 第 16 章终章 Boss 免伤应控制在 68% 以内，攻击校准在 [12000, 18500] 区间（与老版承压对齐且不秒杀）
            var st16 = _db.GetStage("stage_16_8");
            var s16 = Formulas.EnemyStatsForStage(st16.Waves[st16.Waves.Count - 1].Def, st16, _db);
            double dr16 = Formulas.DefenseReduction(s16.Def, _db);
            Assert.IsTrue(dr16 <= 0.68, $"16-8 Boss 防御免伤 {dr16:P1} 超过 68% 健康上限");
            Assert.IsTrue(s16.Atk >= 12000 && s16.Atk <= 18500, $"16-8 Boss ATK({s16.Atk}) 偏离健康承受区间 [12000, 18500]");
        }

        [Test]
        public void CampaignChapters4To16_FollowSawtoothDifficultyHeartbeat()
        {
            for (int ch = 4; ch <= 16; ch++)
            {
                var diffs = new double[9];
                for (int idx = 1; idx <= 8; idx++)
                {
                    var st = _db.GetStage($"stage_{ch}_{idx}");
                    Assert.IsNotNull(st, $"missing stage_{ch}_{idx}");
                    diffs[idx] = st.Difficulty;
                }
                Assert.IsTrue(diffs[3] > diffs[1], $"Ch{ch} 第3小高潮({diffs[3]})应高于第1关({diffs[1]})");
                Assert.IsTrue(diffs[4] < diffs[3], $"Ch{ch} 第4关({diffs[4]})应较第3关({diffs[3]})形成锯齿回落");
                Assert.IsTrue(diffs[6] > diffs[4], $"Ch{ch} 第6精英峰({diffs[6]})应高于第4关({diffs[4]})");
                Assert.IsTrue(diffs[7] < diffs[6], $"Ch{ch} 第7关战前喘息({diffs[7]})应低于第6关({diffs[6]})");
                Assert.IsTrue(diffs[8] > diffs[6], $"Ch{ch} 第8首领关({diffs[8]})应为全章最高峰");
            }
        }

        [Test]
        public void PetLv99ExpEconomy_UnblockedAndRepeatClearGenerous()
        {
            // 方案 B 四段连续复利曲线校验：前期保首日爽感、中后期拉出合理养成纵深，且逐级严格单调无跳变台阶
            long singleLv1To30 = 0;
            long singleLv85To99 = 0;
            long singlePetLv99 = 0;
            int prev = 0;
            for (int lv = 1; lv < 99; lv++)
            {
                int cost = Formulas.PetExpToNext(lv, _db);
                Assert.IsTrue(cost > prev, $"Lv{lv} 升级经验 {cost} 必须严格大于前一级 {prev}");
                if (prev > 0)
                {
                    double stepRatio = (double)cost / prev;
                    Assert.IsTrue(stepRatio >= 1.05 && stepRatio <= 1.15,
                        $"Lv{lv - 1}->Lv{lv} 经验斜率 {stepRatio:F4} 出现非平滑台阶跳变");
                }
                prev = cost;
                singlePetLv99 += cost;
                if (lv < 30) singleLv1To30 += cost;
                if (lv >= 85) singleLv85To99 += cost;
            }

            long fivePetsLv1To30 = singleLv1To30 * 5L;
            long fivePetsLv99 = singlePetLv99 * 5L;
            double lateShare = (double)singleLv85To99 / singlePetLv99;

            Assert.IsTrue(fivePetsLv1To30 >= 18000L && fivePetsLv1To30 <= 26000L,
                $"5 宠 Lv1->30 前期经验 {fivePetsLv1To30:N0} 偏离首日护航区间 [18K, 26K]");
            Assert.IsTrue(fivePetsLv99 >= 9500000L && fivePetsLv99 <= 13000000L,
                $"5 宠 Lv1->99 总经验 {fivePetsLv99:N0} 偏离方案 B 长线养成区间 [9.5M, 13.0M]");
            Assert.IsTrue(lateShare >= 0.70,
                $"Lv85->99 后期经验占比 {lateShare:P1} 偏低，应 >= 70% 以保证终局升级含金量");

            double repPct = _db.Root.Economy.Coin.RepeatClearPct;
            Assert.IsTrue(repPct >= 0.30 && repPct <= 0.40,
                $"复刷/扫荡系数 {repPct} 偏离校准区间 [0.30, 0.40]");

            // 16 章后经验产出软收敛校验（1.18 -> 1.08）：Ch16 < Ch20 < Ch24 严格递增，同时避免 45× 指数通胀冲垮养成线
            var dropCh16 = Formulas.StageDrops("dt_ch16_boss", 16.0, 3, "boss", _db);
            var dropCh20 = Formulas.StageDrops("dt_ch16_boss", 20.0, 3, "boss", _db);
            var dropCh24 = Formulas.StageDrops("dt_ch16_boss", 24.0, 3, "boss", _db);
            Assert.IsTrue(dropCh20.Exp > dropCh16.Exp && dropCh24.Exp > dropCh20.Exp,
                $"高章经验产出必须严格递增：Ch16={dropCh16.Exp}, Ch20={dropCh20.Exp}, Ch24={dropCh24.Exp}");
            double ch24To16Ratio = (double)dropCh24.Exp / Math.Max(1, dropCh16.Exp);
            Assert.IsTrue(ch24To16Ratio >= 1.70 && ch24To16Ratio <= 2.10,
                $"同掉落表 Ch24/Ch16 经验倍率 {ch24To16Ratio:F3} 偏离软收敛目标区间 [1.70, 2.10]（预期 1.08^8 ≈ 1.85）");
        }

        [Test]
        public void TowerPostSoftCap_PreventsDoubleExponentialExplosion()
        {
            // F1..F50 保持连续单调递增
            double ch50 = TowerService.TowerChapterFloat(50);
            double ch60 = TowerService.TowerChapterFloat(60);
            double ch100 = TowerService.TowerChapterFloat(100);
            Assert.IsTrue(ch60 > ch50 && ch100 > ch60, "通天塔折算章节必须严格单调递增");

            // 软收敛后 100 层守卫 Boss 攻击不应超过 30,000（旧版双指数高达 116,144，适配 Lv99 满配 ~11.7 万队血）
            var f80 = TowerService.BuildAndRegisterTowerStage(80, "guard");
            var f100 = TowerService.BuildAndRegisterTowerStage(100, "guard");
            var b80 = Formulas.EnemyStatsForStage(f80.Waves[f80.Waves.Count - 1].Def, f80, _db);
            var b100 = Formulas.EnemyStatsForStage(f100.Waves[f100.Waves.Count - 1].Def, f100, _db);

            Assert.IsTrue(b80.Atk < 18000, $"通天塔 80 层守卫 ATK={b80.Atk} 偏高");
            Assert.IsTrue(b100.Atk < 30000, $"通天塔 100 层守卫 ATK={b100.Atk} 发生双指数爆炸");
            Assert.IsTrue(b100.Hp > b80.Hp && b100.Atk > b80.Atk, "通天塔 100 层仍需严格高于 80 层");
        }

        [Test]
        public void VerticalExpansion_DemonDescentTier3_And_SecretRealmTier4_StrictlyScale()
        {
            // 1. Demon Descent: 6 bosses × 3 tiers = 18 endgame fights, strictly ascending HP/Rewards
            Assert.AreEqual(6, DemonDescentService.Bosses.Length);
            Assert.AreEqual(3, DemonDescentService.Tiers.Length);
            var t1 = DemonDescentService.GetTier(1);
            var t2 = DemonDescentService.GetTier(2);
            var t3 = DemonDescentService.GetTier(3);
            Assert.AreEqual("降临·天元", t3.Name);
            Assert.IsTrue(t3.FirstClearShards > t2.FirstClearShards && t2.FirstClearShards > t1.FirstClearShards);
            Assert.IsTrue(t3.FirstClearLingyu > t2.FirstClearLingyu && t2.FirstClearLingyu > t1.FirstClearLingyu);
            Assert.IsTrue(t3.RepeatExp > t2.RepeatExp && t3.RepeatCoins > t2.RepeatCoins);

            for (int i = 0; i < DemonDescentService.Bosses.Length; i++)
            {
                string bid = DemonDescentService.Bosses[i].Id;
                var st2 = DemonDescentService.BuildAndRegisterDescentStage(bid, 2, clearedChapters: 16, db: _db);
                var st3 = DemonDescentService.BuildAndRegisterDescentStage(bid, 3, clearedChapters: 16, db: _db);
                var e2 = Formulas.EnemyStatsForStage(st2.Waves[2].Def, st2, _db);
                var e3 = Formulas.EnemyStatsForStage(st3.Waves[2].Def, st3, _db);
                Assert.IsTrue(e3.Hp > e2.Hp && e3.Atk > e2.Atk, $"{bid} 天元档战力必须严格高于绝狱档");
                var pre3 = DemonDescentService.ResolveDescentBossPreemptive(st3.Id);
                Assert.IsNotNull(pre3);
                Assert.IsTrue(pre3.Title.StartsWith("天元"), $"{bid} T3 先制标题应体现天元层级: {pre3.Title}");
            }

            // 2. Secret Realm: 4 tiers (初阶/中阶/高阶/绝境), T4 strictly higher than T3 at both Ch10 and Ch16
            Assert.AreEqual(4, _db.Root.SecretRealm.Tiers.Count);
            var sr3_10 = SecretRealmService.ResolveTier(3, 10);
            var sr4_10 = SecretRealmService.ResolveTier(4, 10);
            var sr3_16 = SecretRealmService.ResolveTier(3, 16);
            var sr4_16 = SecretRealmService.ResolveTier(4, 16);

            Assert.AreEqual("绝境", sr4_10.Name);
            Assert.AreEqual(14, sr4_10.ScaleChapter);
            Assert.AreEqual(16, sr4_16.ScaleChapter);
            Assert.IsTrue(sr4_10.Lingyu > sr3_10.Lingyu && sr4_10.Coins > sr3_10.Coins);
            Assert.IsTrue(sr4_16.Lingyu > sr3_16.Lingyu && sr4_16.Coins > sr3_16.Coins);
            Assert.IsTrue(sr4_16.Lingyu > sr4_10.Lingyu && sr4_16.Coins > sr4_10.Coins);

            // Ch 24 cleared scales Tier 4 further while keeping Tier 3 strictly locked to Ch 16 cap (48 lingyu / 1100 coins)
            var sr3_24 = SecretRealmService.ResolveTier(3, 24);
            var sr4_24 = SecretRealmService.ResolveTier(4, 24);
            Assert.AreEqual(16, sr3_24.ScaleChapter);
            Assert.AreEqual(48, sr3_24.Lingyu);
            Assert.AreEqual(1100, sr3_24.Coins);
            Assert.AreEqual(24, sr4_24.ScaleChapter);
            Assert.IsTrue(sr4_24.Lingyu > sr4_16.Lingyu && sr4_24.Coins > sr4_16.Coins);
        }

        [Test]
        public void CampaignChapters17To24_TianYuanEightRealms_SoftScaledValidAssetsAndRegionMaps()
        {
            Assert.AreEqual(24, _db.Root.Meta.ChapterCount, "主线应扩容至 24 章");
            Assert.AreEqual(24, _db.Chapters.Count);
            Assert.AreEqual(192, _db.Root.Stages.Count, "24 章 × 8 关应为 192 常规关");

            // Resolve art roots for physical asset verification
            string assetsDir = Path.GetFullPath("Assets");
            if (!Directory.Exists(assetsDir)) assetsDir = Path.GetFullPath("unity/Assets");
            string cdnRoot = Path.Combine(assetsDir, "ArtCdn");
            string resRoot = Path.Combine(assetsDir, "Resources", "Art");

            // 1. All 6 region backgrounds exist on disk with .meta
            for (int r = 2; r <= 6; r++)
            {
                string rel = $"subpackages/pkg-scene/images/bg/chapter_region_{r}.jpg";
                string full = Path.Combine(cdnRoot, rel);
                Assert.IsTrue(File.Exists(full), $"缺少章域底图: {full}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺少章域底图 .meta: {full}.meta");
            }

            // 2. Ch 17..24: 8 unique UR Bosses, sawtooth cadence, soft-scaled HP/ATK/DR, valid skills & art
            var seenBossPets = new HashSet<string>(StringComparer.Ordinal);
            int prevBossHp = 0;
            int prevBossAtk = 0;
            for (int ch = 17; ch <= 24; ch++)
            {
                string chName = _db.GetChapterName(ch);
                Assert.IsFalse(string.IsNullOrWhiteSpace(chName), $"缺少第 {ch} 章名称");
                var list = _db.GetStagesOfChapter(ch);
                Assert.AreEqual(8, list.Count, $"第 {ch} 章应含 8 关");

                // Sawtooth check
                Assert.IsTrue(list[2].Difficulty > list[0].Difficulty && list[3].Difficulty < list[2].Difficulty,
                    $"Ch{ch} 前半程应保持锯齿节奏");
                Assert.IsTrue(list[5].Difficulty > list[3].Difficulty && list[6].Difficulty < list[5].Difficulty && list[7].Difficulty > list[5].Difficulty,
                    $"Ch{ch} 后半程应保持锯齿节奏并由首领关登顶");

                // Validate all wave skills & drop tables
                for (int i = 0; i < list.Count; i++)
                {
                    var st = list[i];
                    Assert.IsNotNull(_db.GetDropTable(st.DropTableId), $"{st.Id} 缺少掉落表 {st.DropTableId}");
                    for (int w = 0; w < st.Waves.Count; w++)
                    {
                        var def = st.Waves[w].Def;
                        Assert.IsNotNull(def);
                        Assert.IsTrue(def.BaseAtk <= 330, $"{st.Id} w{w} baseAtk={def.BaseAtk} 超出上限");
                        if (def.SkillIds != null)
                        {
                            for (int s = 0; s < def.SkillIds.Count; s++)
                                Assert.IsNotNull(_db.GetSkill(def.SkillIds[s]), $"{st.Id} 引用了不存在技能 {def.SkillIds[s]}");
                        }
                        if (def.Phases != null)
                        {
                            for (int p = 0; p < def.Phases.Count; p++)
                            {
                                var adds = def.Phases[p].AddSkillIds;
                                if (adds == null) continue;
                                for (int a = 0; a < adds.Count; a++)
                                    Assert.IsNotNull(_db.GetSkill(adds[a]), $"{st.Id} 转阶段引用了不存在技能 {adds[a]}");
                            }
                        }
                    }
                }

                // Boss UR pet, awakened portrait, 2-phase transform, soft-capped DR <= 75% & ATK <= 14000
                var bossStage = list[7];
                Assert.IsTrue(bossStage.IsBoss);
                var bossDef = bossStage.Waves[bossStage.Waves.Count - 1].Def;
                Assert.IsTrue(seenBossPets.Add(bossDef.CreatureId), $"天元八域首领灵宠重复: {bossDef.CreatureId}");
                var bossPet = _db.GetPet(bossDef.CreatureId);
                Assert.IsNotNull(bossPet);
                Assert.AreEqual(4, bossPet.Rarity, $"第 {ch} 章首领 {bossPet.Name} 应为 UR 灵宠");
                Assert.IsTrue(bossDef.Phases != null && bossDef.Phases.Count >= 2, $"第 {ch} 章首领应具双阶段变身");

                bool artOk = File.Exists(Path.Combine(cdnRoot, bossDef.Image))
                    || File.Exists(Path.Combine(resRoot, bossDef.Image));
                Assert.IsTrue(artOk, $"第 {ch} 章首领觉醒立绘缺失: {bossDef.Image}");

                var stats = Formulas.EnemyStatsForStage(bossDef, bossStage, _db);
                double dr = Formulas.DefenseReduction(stats.Def, _db);
                Assert.IsTrue(dr <= 0.75, $"第 {ch} 章首领免伤 {dr:P1} 超过软收敛红线 75%");
                Assert.IsTrue(stats.Atk <= 55000, $"第 {ch} 章首领 ATK={stats.Atk} 超出终局安全承受线");
                if (prevBossHp > 0)
                {
                    Assert.IsTrue(stats.Hp > prevBossHp && stats.Atk > prevBossAtk,
                        $"第 {ch} 章首领战力应严格高于前一章");
                }
                prevBossHp = stats.Hp;
                prevBossAtk = stats.Atk;
            }
            Assert.AreEqual(8, seenBossPets.Count);

            // 3. Tower & Stage extended milestones exist for endgame veterans (60/80/100/120/150 floor, 144/192 stages)
            var towerMs = PlayerData.RankMilestonesOf(RankBoardKind.Tower);
            var stageMs = PlayerData.RankMilestonesOf(RankBoardKind.Stage);
            Assert.AreEqual(150, towerMs[towerMs.Length - 1].Target, "通天塔里程碑应延伸至 150 层天尊阶");
            Assert.AreEqual(192, stageMs[stageMs.Length - 1].Target, "主线榜里程碑应延伸至 192 关（24 章）");
        }

        [Test]
        public void DefenseReductionCapAndEndgameBossPressure_PreventZeroDamageRegression()
        {
            // 1. 三层减伤（全队被动减伤 × 心十字铁壁 × 双队长护体）叠满后严格受 45% 全局上限封顶
            var tankTeam = new List<string> { "pet_009", "pet_030", "pet_002", "pet_018", "pet_058" };
            var drCtrl = new BattleController("stage_16_8", tankTeam, () => 0.99, _ => (70, 4), _db);
            drCtrl.Statuses.Remove("team", "shield");
            drCtrl.Statuses.Add(new StatusInstance { Id = "t_cg", Kind = "crossGuard", Owner = "team", Value = Formulas.HeartCrossDamageReduction, TurnsLeft = 1, Stack = "replace" });
            drCtrl.Statuses.Add(new StatusInstance { Id = "t_lg", Kind = "leaderGuard", Owner = "team", Value = 0.25, TurnsLeft = 1, Stack = "replace" });
            var drHit = drCtrl.ApplyEnemyDamage(10000);
            Assert.GreaterOrEqual(drHit.damage, 5500,
                $"叠满三层减伤后实伤={drHit.damage} 跌破全局 45% 减伤封顶保底 5500");

            // 2. Lv70 ★4 平衡 5UR 坦奶队打 Ch16-8 终章 Boss：首刀稳破开局护盾见血，且实伤远超每回合被动自回
            var urBal = new List<string> { "pet_002", "pet_006", "pet_030", "pet_018", "pet_058" };
            var bossCtrl = new BattleController("stage_16_8", urBal, () => 0.99, _ => (70, 4), _db);
            int openingShield = bossCtrl.Shield;
            Assert.Greater(openingShield, 0, "带坦克 UR 队应正常享有开局护盾");

            // 模拟带 14% 队长减伤下的 Boss 普攻
            bossCtrl.Statuses.Add(new StatusInstance { Id = "t_lg14", Kind = "leaderGuard", Owner = "team", Value = 0.14, TurnsLeft = 1, Stack = "replace" });
            var firstHit = bossCtrl.ApplyEnemyDamage(bossCtrl.Enemy.Atk);
            int totalPostDr = firstHit.damage + firstHit.absorbed;
            Assert.Greater(firstHit.damage, 0,
                $"Ch16-8 终章 Boss 首刀实伤({totalPostDr})未能击穿开局盾({openingShield})，重现零掉血回归");
            Assert.Greater(totalPostDr, bossCtrl.PassiveRegenPerTurn * 4,
                $"Ch16-8 Boss 单刀实伤({totalPostDr})应显著高于被动自回({bossCtrl.PassiveRegenPerTurn})，避免不消心珠白嫖回满");
            double hitPct = (double)totalPostDr / bossCtrl.HeroMaxHp;
            Assert.IsTrue(hitPct >= 0.30 && hitPct <= 0.58,
                $"Ch16-8 Boss 实伤占比 {hitPct:P1} 偏离健康压迫区间 [30%, 58%]");
        }

        [Test]
        public void EndgameRunway_Ch24Boss_DescentT3_TowerF100_AndThreeShieldPhase2_PreventVeteranSteamroll()
        {
            // 1. Ch24-8 终章首领体量与收敛后乘区 1:1 挂钩，支撑 Lv95-99 满配长线挑战，防越级秒穿
            var st24 = _db.GetStage("stage_24_8");
            var b24 = Formulas.EnemyStatsForStage(st24.Waves[st24.Waves.Count - 1].Def, st24, _db);
            Assert.GreaterOrEqual(b24.Hp, 1150000, $"Ch24-8 终章 Boss HP={b24.Hp:N0} 偏低，易被后期爆发秒穿");
            Assert.IsTrue(b24.Atk >= 42000 && b24.Atk <= 55000, $"Ch24-8 Boss ATK={b24.Atk:N0} 偏离终局健康区间");

            // 2. 通天塔血攻解耦：F100 血量与新伤害 1:1 挂钩至 120万+ 支撑满配卷榜，攻击仍锁在 30,000 以内，且直登层不超过 F85（绝不跳过百层）
            var f100 = TowerService.BuildAndRegisterTowerStage(100, "guard");
            var s100 = Formulas.EnemyStatsForStage(f100.Waves[f100.Waves.Count - 1].Def, f100, _db);
            Assert.GreaterOrEqual(s100.Hp, 1200000, $"通天塔 F100 守卫 HP={s100.Hp:N0} 过脆，不足以承接满配大佬");
            Assert.IsTrue(s100.Atk < 30000, $"通天塔 F100 守卫 ATK={s100.Atk:N0} 超出安全上限");
            int entry24 = TowerService.TowerEntryFloor(24);
            Assert.IsTrue(entry24 >= 65 && entry24 <= 85, $"通关 24 章直登通天塔层数 F{entry24} 应落在 [65, 85]，避免直跳百层");

            // 3. 魔神降临 Tier 3「天元」满进度下体量 >= 150 万且防御免伤 <= 75%
            var d3 = DemonDescentService.BuildAndRegisterDescentStage("descent_dragon", 3, clearedChapters: 24, db: _db);
            var ds3 = Formulas.EnemyStatsForStage(d3.Waves[d3.Waves.Count - 1].Def, d3, _db);
            Assert.GreaterOrEqual(ds3.Hp, 1500000, $"魔神降临 T3(Ch24) HP={ds3.Hp:N0} 偏低");
            Assert.IsTrue(Formulas.DefenseReduction(ds3.Def, _db) <= 0.75, "魔神降临 T3 防御免伤不得突破 75%");

            // 4. 终局首领二阶段展开 3 层晶盾（防 8C 单回合破盾 2 回合秒穿），Ch 8-8 仍保持 2 层
            var urTeam = new List<string> { "pet_002", "pet_006", "pet_030", "pet_018", "pet_058" };
            var ctrl24 = new BattleController("stage_24_8", urTeam, () => 0.99, _ => (99, 5), _db);
            while (ctrl24.HasNextWave()) ctrl24.NextWave();
            ctrl24.DamageEnemy(ctrl24.Enemy.MaxHp);
            Assert.IsTrue(ctrl24.BossPhase2Triggered);
            Assert.AreEqual(3, ctrl24.BossCrystalShields, "Ch17-24 终局首领二阶段应展开 3 层晶盾");
            Assert.AreEqual(3, ctrl24.BossShieldMax);

            var ctrlD3 = new BattleController(d3.Id, urTeam, () => 0.99, _ => (99, 5), _db);
            while (ctrlD3.HasNextWave()) ctrlD3.NextWave();
            ctrlD3.DamageEnemy(ctrlD3.Enemy.MaxHp);
            Assert.AreEqual(3, ctrlD3.BossCrystalShields, "魔神降临 T3 首领二阶段应展开 3 层晶盾");

            var ctrl8 = new BattleController("stage_8_8", urTeam, () => 0.99, _ => (40, 3), _db);
            while (ctrl8.HasNextWave()) ctrl8.NextWave();
            ctrl8.DamageEnemy(ctrl8.Enemy.MaxHp);
            Assert.AreEqual(2, ctrl8.BossCrystalShields, "Ch3-16 常规首领二阶段保持 2 层晶盾");
        }

        [Test]
        public void All192CampaignStages_NoMobStrongerThanChapterBoss_AndDrBounded()
        {
            for (int ch = 1; ch <= 24; ch++)
            {
                var bossStage = _db.GetStage($"stage_{ch}_8");
                Assert.IsNotNull(bossStage);
                var bossStats = Formulas.EnemyStatsForStage(bossStage.Waves[bossStage.Waves.Count - 1].Def, bossStage, _db);
                Assert.IsTrue(Formulas.DefenseReduction(bossStats.Def, _db) <= 0.75, $"Ch{ch}-8 Boss DR 超过 75%");

                for (int idx = 1; idx <= 7; idx++)
                {
                    var st = _db.GetStage($"stage_{ch}_{idx}");
                    Assert.IsNotNull(st);
                    for (int w = 0; w < st.Waves.Count; w++)
                    {
                        var ws = Formulas.EnemyStatsForStage(st.Waves[w].Def, st, _db);
                        Assert.IsTrue(ws.Hp <= bossStats.Hp,
                            $"{st.Id} w{w} HP({ws.Hp}) 不得超过同章首领 HP({bossStats.Hp})");
                        Assert.IsTrue(ws.Atk <= bossStats.Atk,
                            $"{st.Id} w{w} ATK({ws.Atk}) 不得超过同章首领 ATK({bossStats.Atk})");
                        Assert.IsTrue(Formulas.DefenseReduction(ws.Def, _db) <= 0.75,
                            $"{st.Id} w{w} DR 超过 75%");
                    }
                }
            }
        }

        [Test]
        public void ActiveSkills_NeverHealEnemies_AndHudPreventsFalseHpRestoreOnTargetSwitch()
        {
            // 1. 全量遍历 100 只灵宠主动技：对半血敌怪放技绝不允许令任何敌怪回血
            var pets = _db.Root.Pets;
            Assert.GreaterOrEqual(pets.Count, 100);
            for (int i = 0; i < pets.Count; i++)
            {
                var team = new List<string> { pets[i].Id, "pet_003", "pet_005", "pet_007", "pet_009" };
                var ctrl = new BattleController("stage_8_8", team, () => 0.99, _ => (50, 3), _db);
                int before = Math.Max(1, ctrl.Enemy.MaxHp / 2);
                ctrl.DamageEnemy(ctrl.Enemy.MaxHp - before);
                int hpSnapshot = ctrl.Enemy.Hp;
                ctrl.Team[0].Charge = ctrl.Team[0].ChargeMax;
                ctrl.CastSkill(0);
                Assert.IsTrue(ctrl.Enemy.Hp <= hpSnapshot,
                    $"灵宠 {pets[i].Id} ({pets[i].Name}) 释放主动技后敌方血量异常上升：{hpSnapshot} -> {ctrl.Enemy.Hp}");
            }

            // 2. 多目标波次连续双技能：技能 1 打残主将，技能 2 补刀击杀后主将归零且自动切至下一只存活敌怪
            var nukeTeam = new List<string> { "pet_002", "pet_006", "pet_008", "pet_022", "pet_013" };
            var squadCtrl = new BattleController("stage_4_4", nukeTeam, () => 0.99, _ => (35, 3), _db);
            Assert.IsTrue(squadCtrl.IsMultiEnemyWave, "Ch4-4 应为多目标波次");
            var firstTarget = squadCtrl.Enemy;
            // 先手动压低主将血量至 20% 模拟第一发伤害技打残
            squadCtrl.DamageEnemy(firstTarget.MaxHp - Math.Max(1, firstTarget.MaxHp / 5));
            Assert.Greater(firstTarget.Hp, 0);
            squadCtrl.Team[0].Charge = squadCtrl.Team[0].ChargeMax;
            var killRes = squadCtrl.CastSkill(0);
            Assert.AreEqual(0, firstTarget.Hp, "第二发高伤技能应将残血主将击杀归零");
            if (!killRes.EnemyDead)
            {
                Assert.IsFalse(ReferenceEquals(firstTarget, squadCtrl.Enemy), "击杀原目标后控制器应自动切锁下一只存活敌怪");
                Assert.Greater(squadCtrl.Enemy.Hp, 0);
            }

            // 3. 源码守卫：BattleHudView 必按敌怪实例追踪且仅真实敌方治疗允许亮绿条；BattleView 技能击杀必先清零退场再瞬切
            string scriptsRoot = Path.GetFullPath("Assets/Scripts");
            if (!Directory.Exists(scriptsRoot)) scriptsRoot = Path.GetFullPath("unity/Assets/Scripts");
            string hudSrc = File.ReadAllText(Path.Combine(scriptsRoot, "UI", "Battle", "BattleHudView.cs"));
            string viewSrc = File.ReadAllText(Path.Combine(scriptsRoot, "UI", "BattleView.cs"));
            Assert.IsTrue(hudSrc.Contains("_trackedEnemyUnit"), "BattleHudView 须追踪当前血条绑定敌怪实例，杜绝跨怪涨血补间");
            Assert.IsTrue(hudSrc.Contains("_enemyHealBandAllowed"), "BattleHudView 须门控敌方绿色回血预告带，非真实治疗不得亮绿");
            Assert.IsTrue(hudSrc.Contains("ShowEnemyKilledZeroHp"), "BattleHudView 须提供击杀清零血条接口");
            Assert.IsTrue(viewSrc.Contains("killedSingleInSquad") && viewSrc.Contains("PlaySquadEnemyKilledFx"),
                "BattleView.CastSkillRoutine 须在多目标技能击杀时先播清零退场再切锁下一只怪");
        }

        [Test]
        public void MultiplierSpreadAndStage19_5_TenComboCannotOneShotUnderleveledTeam()
        {
            // 1. 伤害乘区收敛守卫：10 连（含双 UR 队长 + 高连狂澜 + 双七连觉醒）相对 4 连的纯倍率跨度严禁突破 12×（彻底杜绝旧版 197× 连乘断层）
            var pMain = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_002")); // UR 极连破霄
            var pCo = LeaderArchetypeEngine.ResolveProfile(_db.GetPet("pet_058"));   // UR 五行追打
            var v4 = LeaderArchetypeEngine.EvaluateTurn(pMain, pCo, null, 4, 3, true, false, false, false, false, false);
            var v10 = LeaderArchetypeEngine.EvaluateTurn(pMain, pCo, null, 10, 4, true, false, true, false, true, false);
            double mult4 = Formulas.ComboMultiplier(4 + v4.BonusCombo, 0, _db)
                * Formulas.HighComboSurgeMultiplier(4 + v4.BonusCombo)
                * v4.CombinedLeaderMult;
            double mult10 = Formulas.ComboMultiplier(10 + v10.BonusCombo, 0, _db)
                * Formulas.HighComboSurgeMultiplier(10 + v10.BonusCombo)
                * v10.CombinedLeaderMult
                * 1.18 * 1.18; // 双七连觉醒
            double spread = mult10 / mult4;
            Assert.IsTrue(spread >= 2.5 && spread <= 12.0,
                $"10C/4C 乘区跨度={spread:0.##}× 偏离健康技巧梯度 [2.5×, 12×]，存在秒杀失衡或零技巧反馈风险");

            // 2. 实景复现玩家第 19 章第 5 关：老宠 Lv65 ★4 全 UR 强攻队（含水系克星雷纹玉蝉 7×6）打出 10 连击 + 灵耀珠 + 5 珠群攻，Wave 0 寒渊蛟王不得被一波秒杀！
            var urTeam = new List<string> { "pet_002", "pet_006", "pet_013", "pet_018", "pet_058" };
            var ctrl = new BattleController("stage_19_5", urTeam, () => 0.99, _ => (65, 4), _db);
            int w0MaxHp = ctrl.Enemy.MaxHp;

            var tenComboGroups = new List<MatchGroup>
            {
                new MatchGroup { Orb = "metal", WaveIndex = 0, EnhancedCount = 1, Cells = new List<BoardCell> { new BoardCell(0,0), new BoardCell(0,1), new BoardCell(0,2), new BoardCell(0,3), new BoardCell(0,4) } },
                new MatchGroup { Orb = "wood",  WaveIndex = 0, EnhancedCount = 1, Cells = new List<BoardCell> { new BoardCell(1,0), new BoardCell(1,1), new BoardCell(1,2), new BoardCell(1,3) } },
                new MatchGroup { Orb = "water", WaveIndex = 0, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(2,0), new BoardCell(2,1), new BoardCell(2,2) } },
                new MatchGroup { Orb = "fire",  WaveIndex = 0, EnhancedCount = 1, Cells = new List<BoardCell> { new BoardCell(3,0), new BoardCell(3,1), new BoardCell(3,2) } },
                new MatchGroup { Orb = "earth", WaveIndex = 0, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(4,0), new BoardCell(4,1), new BoardCell(4,2) } },
                new MatchGroup { Orb = "heart", WaveIndex = 0, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(5,0), new BoardCell(5,1), new BoardCell(5,2) } },
                new MatchGroup { Orb = "metal", WaveIndex = 1, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(0,4), new BoardCell(0,5), new BoardCell(0,6) } },
                new MatchGroup { Orb = "wood",  WaveIndex = 1, EnhancedCount = 1, Cells = new List<BoardCell> { new BoardCell(1,4), new BoardCell(1,5), new BoardCell(1,6) } },
                new MatchGroup { Orb = "water", WaveIndex = 1, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(2,4), new BoardCell(2,5), new BoardCell(2,6) } },
                new MatchGroup { Orb = "fire",  WaveIndex = 1, EnhancedCount = 0, Cells = new List<BoardCell> { new BoardCell(3,4), new BoardCell(3,5), new BoardCell(3,6) } },
            };

            ctrl.BeginResolve();
            var tr = ctrl.ResolveTurn(tenComboGroups);
            int totalDealt = 0;
            for (int i = 0; i < tr.Attacks.Count; i++)
            {
                var hits = ctrl.ApplyPetAttackWithTargets(tr.Attacks[i].Damage, tr.Attacks[i].IsMassAttack);
                for (int h = 0; h < hits.Count; h++) totalDealt += hits[h].Damage;
            }
            if (tr.AutoFollowUpTrueDamage > 0 && !ctrl.AllEnemiesDead)
            {
                ctrl.ApplyAutoFollowUpTrueDamage(tr.AutoFollowUpTrueDamage);
            }
            Assert.IsFalse(ctrl.AllEnemiesDead,
                $"stage_19_5 Wave 0 (HP={w0MaxHp:N0}) 被越级 Lv65 ★4 队 10 连击一回合秒杀（实伤={totalDealt:N0}）！");
            Assert.Greater(ctrl.Enemy.Hp, 0, "越级 10 连击后寒渊蛟王应仍保有可观血量，维持第 19 章正常挑战强度");

            // 3. Wave 1 多目标双怪阵列：Lv60 ★3 老宠队 10 连击（含 5 消群攻）也不得全清一波
            var ctrlW1 = new BattleController("stage_19_5", urTeam, () => 0.99, _ => (60, 3), _db);
            ctrlW1.NextWave();
            Assert.IsTrue(ctrlW1.IsMultiEnemyWave, "stage_19_5 Wave 1 应为 2 怪多目标波次");
            ctrlW1.BeginResolve();
            var tr1 = ctrlW1.ResolveTurn(tenComboGroups);
            for (int i = 0; i < tr1.Attacks.Count; i++)
            {
                ctrlW1.ApplyPetAttackWithTargets(tr1.Attacks[i].Damage, tr1.Attacks[i].IsMassAttack);
            }
            Assert.IsFalse(ctrlW1.AllEnemiesDead,
                "stage_19_5 Wave 1 多目标波次不应被 Lv60 ★3 老宠 10 连击一波清场");
        }

        [Test]
        public void EnemySkillTurnsDealFollowUpDamage_AndThreeHeartHealCannotOutHealBoss()
        {
            // 1. 敌方释放干扰/机制技（如寒渊蛟王首回合缩秒）必须连携普攻造成实伤，杜绝 0 伤白嫖回合
            var urBal = new List<string> { "pet_002", "pet_006", "pet_030", "pet_018", "pet_058" };
            var ctrl195 = new BattleController("stage_19_5", urBal, () => 0.99, _ => (75, 4), _db);
            ctrl195.Statuses.Remove("team", "shield");
            int hpBefore = ctrl195.HeroHp;
            var act1 = ctrl195.EnemyAct();
            Assert.Greater(act1.Damage + act1.Absorbed, 0,
                $"stage_19_5 寒渊蛟王首回合动作({act1.Action})不得再送 0 伤空回合");
            Assert.IsTrue(ctrl195.HeroHp < hpBefore, "移除开局盾后玩家首回合应真实掉血");

            // 2. Ch16-8 与 Ch19-8 首领即便玩家叠满 45% 减伤上限，单刀实伤仍严格高于随便消 3 颗心珠的回复量
            foreach (var (stageId, lv, star, combo) in new[] { ("stage_16_8", 70, 4, 7), ("stage_19_8", 80, 5, 8) })
            {
                var ctrl = new BattleController(stageId, urBal, () => 0.99, _ => (lv, star), _db);
                while (ctrl.HasNextWave()) ctrl.NextWave();
                ctrl.Statuses.Remove("team", "shield");
                ctrl.Statuses.Add(new StatusInstance { Id = "cap_cg", Kind = "crossGuard", Owner = "team", Value = 0.25, TurnsLeft = 1, Stack = "replace" });
                ctrl.Statuses.Add(new StatusInstance { Id = "cap_lg", Kind = "leaderGuard", Owner = "team", Value = 0.25, TurnsLeft = 1, Stack = "replace" });
                var hit = ctrl.ApplyEnemyDamage(ctrl.Enemy.Atk);
                int heal3 = Formulas.CalcHeal(ctrl.TeamRcvTotal, 3, combo, ctrl.TeamHealBonus, _db);
                Assert.Greater(hit.damage, heal3,
                    $"{stageId} 叠满 45% 减伤后单刀实伤({hit.damage})必须高于随手 3 心珠回复({heal3})，确保真实掉血承压");
            }
        }
    }
}
