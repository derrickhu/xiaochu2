using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Sprint 4A (v2.36) 四大核心体验升级确定性回归单测（兼容 Headless NUnit 与 Unity EditMode）：
    /// 1) 五套自建编队槽位（Deck 1~5）切换与独立灵印附灵快照无损保存/恢复；
    /// 2) 当期 UP 满配 UR 0 体力免费试玩关（队伍合法性、克制波次资产合法性、首回合全员满充能、首通 1 抽券 + 50 灵玉幂等）；
    /// 3) 战后 5 宠 MVP 输出拆解引擎（主属/副属/绝技伤害累计、MVP 判定、占比总和精确收敛）；
    /// 4) Boss 二阶段动态音乐升级与召唤坛免费广告按钮统一防误触视觉守卫。
    /// </summary>
    public sealed class PadSprint4ATests
    {
        private BalanceDatabase _db;

        private static string ResolveUnityAssetsDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string c1 = Path.Combine(dir.FullName, "unity", "Assets");
                    if (Directory.Exists(c1)) return c1;
                    string c2 = Path.Combine(dir.FullName, "Assets");
                    if (Directory.Exists(c2)) return c2;
                }
            }
            Assert.IsTrue(false, "无法定位 unity/Assets 目录");
            return string.Empty;
        }

        [OneTimeSetUp]
        public void SetUp()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string balPath = Path.Combine(assetsDir, "Resources", "Data", "balance.json");
            Assert.IsTrue(File.Exists(balPath), $"缺少 balance.json: {balPath}");
            _db = BalanceDatabase.LoadFromJson(File.ReadAllText(balPath));
            Assert.IsNotNull(_db);
        }

        [Test]
        public void TeamDecks_FiveSlotsPreserveIndependentTeamsAndAssistsLosslessly()
        {
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();

            // 解锁多只灵宠用于跨槽位差异编队与附灵
            string[] extraPets = { "pet_002", "pet_006", "pet_008", "pet_013", "pet_018", "pet_022", "pet_058", "pet_100" };
            for (int i = 0; i < extraPets.Length; i++) pd.UnlockPet(extraPets[i]);

            Assert.AreEqual(0, pd.ActiveTeamDeckIndex);
            Assert.AreEqual(5, PlayerData.TeamDeckCount);

            // 一队配置：pet_006 主队长 + 给 pet_006 挂灵印 pet_022
            Assert.IsTrue(pd.ApplyTeamPreset(new[] { "pet_006", "pet_001", "pet_003", "pet_005", "pet_007" }));
            Assert.IsTrue(pd.EquipPetAssist("pet_006", "pet_022"));
            Assert.AreEqual("pet_022", pd.GetPetAssist("pet_006"));

            // 切至二队并配成完全不同的火系队 + 给 pet_008 挂灵印 pet_100
            Assert.IsTrue(pd.SwitchTeamDeck(1));
            Assert.AreEqual(1, pd.ActiveTeamDeckIndex);
            Assert.IsTrue(pd.ApplyTeamPreset(new[] { "pet_008", "pet_002", "pet_013", "pet_018", "pet_058" }));
            Assert.IsTrue(pd.EquipPetAssist("pet_008", "pet_100"));
            Assert.AreEqual("pet_008", pd.LeaderId);
            Assert.AreEqual("pet_100", pd.GetPetAssist("pet_008"));

            // 切回一队：原主队长 pet_006 与原灵印 pet_022 必须 100% 精确复原！
            Assert.IsTrue(pd.SwitchTeamDeck(0));
            Assert.AreEqual(0, pd.ActiveTeamDeckIndex);
            Assert.AreEqual("pet_006", pd.LeaderId);
            Assert.AreEqual("pet_022", pd.GetPetAssist("pet_006"));

            // 再切回二队：二队主队长 pet_008 与原灵印 pet_100 同样 100% 保留！
            Assert.IsTrue(pd.SwitchTeamDeck(1));
            Assert.AreEqual("pet_008", pd.LeaderId);
            Assert.AreEqual("pet_100", pd.GetPetAssist("pet_008"));

            // 队名自定义与清洗
            Assert.IsTrue(pd.RenameTeamDeck(1, "火系贯通队"));
            Assert.AreEqual("火系贯通队", pd.GetTeamDeckName(1));
        }

        [Test]
        public void GachaTrialStage_BuildsValidCounterShowcaseAndIdempotentFirstClearReward()
        {
            string featuredUr = GachaTrialService.ResolveFeaturedUrId(_db);
            Assert.IsNotNull(_db.GetPet(featuredUr), $"当期 UP UR 不存在: {featuredUr}");

            var team = GachaTrialService.BuildTrialShowcaseTeam(_db);
            Assert.AreEqual(5, team.Count, "试玩关体验阵容应为满编 5 灵宠");
            Assert.AreEqual(featuredUr, team[0], "当期 UP UR 必须作为主队长站 0 号位");
            var unique = new HashSet<string>(team, StringComparer.Ordinal);
            Assert.AreEqual(5, unique.Count, "试玩阵容不能含重复灵宠");

            var stage = GachaTrialService.BuildAndRegisterTrialStage(_db);
            Assert.IsNotNull(stage);
            Assert.IsTrue(GachaTrialService.IsTrialStageId(stage.Id));
            Assert.AreEqual("trial", stage.Type);
            Assert.AreEqual(2, stage.Waves.Count, "试玩关应为清爽 2 波次");

            string assetsDir = ResolveUnityAssetsDir();
            string resArt = Path.Combine(assetsDir, "Resources", "Art");
            string cdnArt = Path.Combine(assetsDir, "ArtCdn");
            var bossDef = stage.Waves[1].Def;
            Assert.IsNotNull(bossDef);
            bool bossSpriteExists = File.Exists(Path.Combine(resArt, bossDef.Image))
                || File.Exists(Path.Combine(cdnArt, bossDef.Image));
            Assert.IsTrue(bossSpriteExists, $"试玩首领立绘不存在: {bossDef.Image}");
            for (int i = 0; i < bossDef.SkillIds.Count; i++)
            {
                Assert.IsNotNull(_db.GetSkill(bossDef.SkillIds[i]), $"试玩首领技能不存在: {bossDef.SkillIds[i]}");
            }

            // 开局全队满充能验证
            var ctrl = new BattleController(
                stage.Id,
                team,
                null,
                _ => (GachaTrialService.TrialPetLevel, GachaTrialService.TrialPetStar),
                _db);
            ctrl.PrechargeAllSkillsForTrial();
            for (int i = 0; i < ctrl.Team.Count; i++)
            {
                Assert.IsTrue(ctrl.CanCastSkill(i), $"试玩关开局第 {i} 号宠技能应直接就绪");
            }

            // 首通 1 召唤券 + 50 灵玉幂等验证
            var pd = PlayerData.Instance;
            pd.ResetForTest();
            pd.Load();
            string bannerId = GachaTrialService.ResolveActiveBannerId(_db);
            Assert.IsFalse(pd.IsGachaTrialClaimed(bannerId));
            int tkBefore = pd.Tickets;
            int lyBefore = pd.Lingyu;

            var first = pd.ClaimGachaTrialFirstClear(bannerId, 1, 50);
            Assert.IsTrue(first.firstClear);
            Assert.AreEqual(1, first.grantedTickets);
            Assert.AreEqual(50, first.grantedLingyu);
            Assert.AreEqual(tkBefore + 1, pd.Tickets);
            Assert.AreEqual(lyBefore + 50, pd.Lingyu);
            Assert.IsTrue(pd.IsGachaTrialClaimed(bannerId));

            var second = pd.ClaimGachaTrialFirstClear(bannerId, 1, 50);
            Assert.IsFalse(second.firstClear);
            Assert.AreEqual(0, second.grantedTickets);
            Assert.AreEqual(0, second.grantedLingyu);
            Assert.AreEqual(tkBefore + 1, pd.Tickets);
        }

        [Test]
        public void BattleDamageReport_TracksMainSubAndSkillDamage_AndRanksMvpAccurately()
        {
            var stage = DemonDescentService.BuildAndRegisterDescentStage("descent_dragon", 1, 10, _db);
            var team = new List<string> { "pet_006", "pet_008", "pet_018", "pet_002", "pet_058" };
            var ctrl = new BattleController(stage.Id, team, null, _ => (25, 3), _db);

            // 模拟 0 号宠普攻、2 号宠主+副属双段高爆、3 号宠普攻
            ctrl.ApplyPetAttackWithTargets(300, isMassAttack: false, petIndex: 0, isSubElement: false);
            ctrl.ApplyPetAttackWithTargets(900, isMassAttack: false, petIndex: 2, isSubElement: false);
            ctrl.ApplyPetAttackWithTargets(350, isMassAttack: false, petIndex: 2, isSubElement: true);
            ctrl.ApplyPetAttackWithTargets(150, isMassAttack: false, petIndex: 3, isSubElement: false);

            var report = ctrl.BuildPetDamageReport();
            Assert.AreEqual(5, report.Count);
            Assert.IsTrue(report[0].IsMvp, "输出最高者应被标记为 MVP");
            Assert.AreEqual(2, report[0].PetIndex);
            Assert.AreEqual(1250L, report[0].TotalDamage);
            Assert.AreEqual(350L, report[0].SubElementDamage);
            Assert.IsFalse(report[1].IsMvp);

            double sumPct = 0.0;
            for (int i = 0; i < report.Count; i++) sumPct += report[i].SharePct;
            Assert.IsTrue(Math.Abs(sumPct - 1.0) < 0.001, $"5 宠伤害占比之和应为 1.0，实际为 {sumPct}");
        }

        [Test]
        public void BossPhase2AudioEscalation_AndGachaUxSourceGuards()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string audioSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "Core", "AudioManager.cs"));
            string battleSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "BattleView.cs"));
            string gachaSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "GachaView.cs"));
            string teamSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "TeamView.cs"));

            Assert.IsTrue(audioSrc.Contains("PlayBossPhaseBreakClimax"), "AudioManager 缺少 Boss 二阶段高潮转场 PlayBossPhaseBreakClimax");
            Assert.IsTrue(audioSrc.Contains("SetBossPhaseEscalation"), "AudioManager 缺少 Boss 二阶段动态音乐升温 SetBossPhaseEscalation");
            Assert.IsTrue(battleSrc.Contains("AudioManager.PlayBossPhaseBreakClimax()"), "BattleView 二阶段触发未接入 PlayBossPhaseBreakClimax");
            Assert.IsTrue(battleSrc.Contains("ShowBattleDamageBreakdownModal"), "BattleView 缺少 5 宠 MVP 输出拆解面板");
            Assert.IsTrue(battleSrc.Contains("\"伤害统计\""), "结算页缺少「伤害统计」入口按钮");
            Assert.IsTrue(gachaSrc.Contains("\"UpTrialBtn\""), "召唤坛缺少当期 UP 满配试玩按钮 UpTrialBtn");
            Assert.IsTrue(gachaSrc.Contains("CreateShopPillButton(") && gachaSrc.Contains("\"FreeAdPull\"") && gachaSrc.Contains("shop_icon_play.png"),
                "召唤坛免费视频抽卡按钮须使用统一宝蓝底板 + 播放图标防误触设计");
            Assert.IsTrue(teamSrc.Contains("RebuildDeckSwitcher"), "编队界面缺少 5 套自建编队切换条 RebuildDeckSwitcher");
        }
    }
}
