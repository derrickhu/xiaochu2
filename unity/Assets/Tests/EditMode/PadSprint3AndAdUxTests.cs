using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;
#if UNITY_EDITOR
using PetTower.Core;
#endif

namespace PetTower.Tests
{
    /// <summary>
    /// Sprint 3 + 天机/体力激励广告防误触重构确定性回归单测（兼容 Headless NUnit 与 Unity EditMode）：
    /// 1) 魔神降临扩容至 6 位全五行觉醒首领，全部波次怪物、技能 ID、立绘资产、双档先制与 3 条极速抄作业战报 100% 合法；
    /// 2) 局内「天机指路」广告态强制全游统一宝蓝底板 + 官方立体播放图标 + 「广告」角标 + 二次防误触确认卡（严禁初点直弹全屏广告），体力广告按钮同步对齐；
    /// 3) 独立语音声道 + 10 大旗舰 UR 专属中文战吼特写台词全覆盖 + 胜利结算高光炫耀卡完备。
    /// </summary>
    public sealed class PadSprint3AndAdUxTests
    {
        private BalanceDatabase _db;

        private static readonly string[] FlagshipUrPetIds =
        {
            "pet_002", "pet_006", "pet_008", "pet_013", "pet_018",
            "pet_022", "pet_026", "pet_030", "pet_058", "pet_100",
        };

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
        public void DemonDescent_All6FiveElementBosses_BuildValidStagesPreemptivesAndSpeedboards()
        {
            Assert.AreEqual(6, DemonDescentService.Bosses.Length, "魔神降临应包含 6 位全五行首领");

            var coveredElements = new HashSet<string>(StringComparer.Ordinal);
            string assetsDir = ResolveUnityAssetsDir();
            string cdnRoot = Path.Combine(assetsDir, "ArtCdn");
            string resArtRoot = Path.Combine(assetsDir, "Resources", "Art");

            for (int i = 0; i < DemonDescentService.Bosses.Length; i++)
            {
                var boss = DemonDescentService.Bosses[i];
                Assert.IsFalse(string.IsNullOrWhiteSpace(boss.Id));
                Assert.IsFalse(string.IsNullOrWhiteSpace(boss.Name));
                coveredElements.Add(boss.Element);

                Assert.IsNotNull(_db.GetPet(boss.RewardPetId), $"首领 {boss.Id} 奖励灵宠 {boss.RewardPetId} 不存在");
                Assert.IsNotNull(_db.GetMob(boss.Wave1MobId), $"首领 {boss.Id} Wave1 怪物 {boss.Wave1MobId} 不存在");
                Assert.IsNotNull(_db.GetMob(boss.Wave2MobId), $"首领 {boss.Id} Wave2 怪物 {boss.Wave2MobId} 不存在");

                bool spriteExists = File.Exists(Path.Combine(cdnRoot, boss.BossSpritePath))
                    || File.Exists(Path.Combine(resArtRoot, boss.BossSpritePath));
                Assert.IsTrue(spriteExists, $"首领 {boss.Id} 觉醒立绘缺失: {boss.BossSpritePath}");

                for (int tier = 1; tier <= DemonDescentService.Tiers.Length; tier++)
                {
                    var st = DemonDescentService.BuildAndRegisterDescentStage(boss.Id, tier, clearedChapters: 12, db: _db);
                    Assert.IsNotNull(st);
                    Assert.AreEqual(3, st.Waves.Count, $"首领 {boss.Id} T{tier} 应为 3 波次");
                    var bossDef = st.Waves[2].Def;
                    Assert.IsNotNull(bossDef);
                    Assert.Greater(bossDef.SkillIds.Count, 0, $"首领 {boss.Id} T{tier} 缺少技能");
                    for (int s = 0; s < bossDef.SkillIds.Count; s++)
                    {
                        string sid = bossDef.SkillIds[s];
                        Assert.IsNotNull(_db.GetSkill(sid), $"首领 {boss.Id} T{tier} 引用了不存在的敌方技能: {sid}");
                    }
                    if (bossDef.Phases != null)
                    {
                        for (int p = 0; p < bossDef.Phases.Count; p++)
                        {
                            var adds = bossDef.Phases[p].AddSkillIds;
                            if (adds == null) continue;
                            for (int a = 0; a < adds.Count; a++)
                            {
                                Assert.IsNotNull(_db.GetSkill(adds[a]), $"首领 {boss.Id} T{tier} Phase2 引用了不存在的敌方技能: {adds[a]}");
                            }
                        }
                    }

                    var pre = DemonDescentService.ResolveDescentBossPreemptive(st.Id);
                    Assert.IsNotNull(pre, $"首领 {boss.Id} T{tier} 缺少先制机关定义");
                    Assert.IsFalse(string.IsNullOrWhiteSpace(pre.Title));
                    Assert.IsFalse(string.IsNullOrWhiteSpace(pre.CounterTip));
                }

                var board = DemonDescentService.BuildSpeedboardBenchmarks(boss.Id);
                Assert.IsNotNull(board);
                Assert.AreEqual(3, board.Length, $"首领 {boss.Id} 极速战报榜应含 3 条记录");
                for (int r = 0; r < board.Length; r++)
                {
                    Assert.IsNotNull(board[r].TeamPetIds);
                    Assert.AreEqual(5, board[r].TeamPetIds.Length);
                    for (int k = 0; k < board[r].TeamPetIds.Length; k++)
                    {
                        Assert.IsNotNull(_db.GetPet(board[r].TeamPetIds[k]), $"首领 {boss.Id} 极速榜第 {r + 1} 名灵宠不存在: {board[r].TeamPetIds[k]}");
                    }
                }
            }

            string[] all5 = { "metal", "wood", "water", "fire", "earth" };
            for (int i = 0; i < all5.Length; i++)
            {
                Assert.IsTrue(coveredElements.Contains(all5[i]), $"魔神降临未覆盖五行属性: {all5[i]}");
            }
        }

        [Test]
        public void RouteHintAdAndStaminaAd_EnforceAntiMisclickUxAndOfficialAdVisuals()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string battleViewPath = Path.Combine(assetsDir, "Scripts", "UI", "BattleView.cs");
            string modalPath = Path.Combine(assetsDir, "Scripts", "UI", "ModalOverlays.cs");

            string bv = File.ReadAllText(battleViewPath);
            int clickIdx = bv.IndexOf("private void OnRouteHintButtonClicked()", StringComparison.Ordinal);
            Assert.Greater(clickIdx, 0, "BattleView 缺少 OnRouteHintButtonClicked");
            int nextMethodIdx = bv.IndexOf("private void DismissRouteHintAdConfirmModal()", clickIdx, StringComparison.Ordinal);
            Assert.Greater(nextMethodIdx, clickIdx, "BattleView 缺少 DismissRouteHintAdConfirmModal");
            string clickBody = bv.Substring(clickIdx, nextMethodIdx - clickIdx);

            Assert.IsTrue(clickBody.Contains("ShowRouteHintAdConfirmModal()"),
                "天机指路广告态点击必须先弹二次防误触确认弹窗 ShowRouteHintAdConfirmModal()！");
            Assert.IsFalse(clickBody.Contains("ShowPlacementRewardedAdAsync"),
                "天机指路初点严禁直接弹全屏激励广告，必须先经过确认弹窗！");

            Assert.IsTrue(bv.Contains("images/ui/shop/shop_btn_ad.png"), "天机指路广告态必须使用全游统一宝蓝底板 shop_btn_ad.png");
            Assert.IsTrue(bv.Contains("images/ui/shop/shop_icon_play.png"), "天机指路广告态必须展示官方立体播放图标 shop_icon_play.png");
            Assert.IsTrue(bv.Contains("\"视频指路\""), "天机指路广告态文案应明确为「视频指路」");
            Assert.IsTrue(bv.Contains("\"广告\""), "天机指路广告态必须带显眼「广告」角标");
            Assert.IsTrue(bv.Contains("\"免费\""), "天机指路免费态必须带显眼「免费」角标");
            Assert.IsTrue(bv.Contains("ShowBattleHighlightCardModal"), "胜利结算缺少高光战报炫耀卡 ShowBattleHighlightCardModal");
            Assert.IsTrue(bv.Contains("炫耀战报"), "胜利结算缺少「炫耀战报」入口按钮");

            string modals = File.ReadAllText(modalPath);
            int stamIdx = modals.IndexOf("private static void BuildStamina(", StringComparison.Ordinal);
            Assert.Greater(stamIdx, 0, "ModalOverlays 缺少 BuildStamina");
            string stamSection = modals.Substring(stamIdx, Math.Min(5000, modals.Length - stamIdx));
            Assert.IsTrue(stamSection.Contains("CreateShopPillButton(") && stamSection.Contains("\"AdStam\""), "体力弹窗广告按钮应使用统一 CreateShopPillButton");
            Assert.IsTrue(stamSection.Contains("\"ad\""), "体力弹窗广告按钮应使用统一宝蓝 ad 变体");
            Assert.IsTrue(stamSection.Contains("images/ui/shop/shop_icon_play.png"), "体力弹窗广告按钮必须展示播放图标 shop_icon_play.png");
        }

        [Test]
        public void UrBattleCryAndVoiceChannel_All10FlagshipURsCovered()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string audioSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "Core", "AudioManager.cs"));
            string fxSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "Battle", "BattleFxController.cs"));

            Assert.IsTrue(audioSrc.Contains("_voiceSource"), "AudioManager 缺少独立语音通道 _voiceSource");
            Assert.IsTrue(audioSrc.Contains("PlayUrSkillVoice"), "AudioManager 缺少 PlayUrSkillVoice");
            Assert.IsTrue(audioSrc.Contains("PlayComboAnnouncerVoice"), "AudioManager 缺少 PlayComboAnnouncerVoice");
            for (int i = 0; i < FlagshipUrPetIds.Length; i++)
            {
                string id = FlagshipUrPetIds[i];
                Assert.IsTrue(audioSrc.Contains($"[\"{id}\"]"), $"AudioManager 缺少旗舰 UR 战吼映射: {id}");
            }
            Assert.IsTrue(fxSrc.Contains("string battleCry"), "BattleFxController UR Cut-in 缺少 battleCry 台词参数");

#if UNITY_EDITOR
            for (int i = 0; i < FlagshipUrPetIds.Length; i++)
            {
                string cry = AudioManager.UrBattleCryOf(FlagshipUrPetIds[i]);
                Assert.IsFalse(string.IsNullOrWhiteSpace(cry), $"UR {FlagshipUrPetIds[i]} 战吼台词不能为空");
                Assert.Greater(cry.Length, 4, $"UR {FlagshipUrPetIds[i]} 战吼台词过短: {cry}");
            }
#endif
        }
    }
}
