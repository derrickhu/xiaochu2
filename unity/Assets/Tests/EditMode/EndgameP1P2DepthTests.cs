using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Gp.PublishSdk;
using NUnit.Framework;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    public sealed class EndgameP1P2DepthTests
    {
        private sealed class InMemoryHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public MinigamePlatform Platform => MinigamePlatform.WeChat;
            public bool CanUseBackend => false;
            public bool IsDevtools => true;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : null;
            public void SetStorageSync(string key, string value) => _kv[key] = value;
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("mock");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 200, RawText = "{\"ok\":true,\"data\":{}}" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(false);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData();
            public string GetClientFingerprint() => "test";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string t, string tt, string img, string q) { }
            public void ShareAppMessage(string t, string img, string q) { }
            public void VibrateShort(string type) { }
            public void VibrateLong() { }
            public bool IsSidebarSupported() => false;
            public bool IsLaunchedFromSidebar() => false;
            public void NavigateToSidebar(Action onOk, Action<string> onFail) { }
            public bool IsDesktopShortcutAvailable() => false;
            public bool IsDesktopShortcutAdded() => false;
            public void AddDesktopShortcut(Action onOk, Action<string> onFail) { }
            public bool IsRecorderSupported() => false;
            public HostRecorderState GetRecorderState() => new HostRecorderState();
            public void StartVideoRecording(int maxDurationSec = 120) { }
            public void StopVideoRecording() { }
            public void RecordVideoHighlightClip() { }
            public void ShareRecordedVideo(string title, string[] topics, Action onOk, Action<string> onFail) { }
            public Task<HostProfileData> FetchHostProfileAsync() => Task.FromResult<HostProfileData>(null);
            public INativeOverlayHandle BindUserInfoButton(float x, float y, float w, float h, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) { }
            public void CopyToClipboard(string text, Action onDone = null, Action onFail = null) => onDone?.Invoke();
            public void HideLoadingPage() { }
        }

        private BalanceDatabase _db;

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            _db = BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            PlatformService.Host = new InMemoryHost();
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void P1_Ch19To24_HaveThreeWavesAndProgressiveHpMult_WithoutBreakingCh1To16()
        {
            for (int ch = 19; ch <= 24; ch++)
            {
                for (int idx = 1; idx <= 7; idx++)
                {
                    var st = _db.GetStage($"stage_{ch}_{idx}");
                    Assert.IsNotNull(st, $"missing stage_{ch}_{idx}");
                    Assert.GreaterOrEqual(st.Waves.Count, 3, $"Ch{ch}-{idx} 应为 3 波以防 1 回合割草");
                    Assert.Greater(st.EnemyHpMult, 1.30, $"Ch{ch}-{idx} 应启用高章血量补强");
                }
            }
            var ch24Boss = _db.GetStage("stage_24_8");
            Assert.GreaterOrEqual(ch24Boss.EnemyHpMult, 1.35, "24-8 终章首领应有终局血量补强");
            var ch16Boss = _db.GetStage("stage_16_8");
            Assert.IsTrue(ch16Boss.EnemyHpMult <= 1.001, "16 章及之前基线保持不变");
        }

        [Test]
        public void P1_BossNightmareElite_UnlocksAtThreeStars_AndDropsExclusiveImprintEssence()
        {
            var pd = PlayerData.Instance;
            var boss24 = _db.GetStage("stage_24_8");
            Assert.IsNotNull(boss24);
            Assert.IsFalse(pd.IsEliteUnlocked(boss24), "未三星通关前梦魇首领不可解锁");

            pd.RecordClear("stage_24_8", 3, 100);
            Assert.IsTrue(pd.IsEliteUnlocked(boss24), "三星通关 Boss 关后应解锁梦魇首领");

            var nm = _db.GetOrBuildEliteStage(boss24);
            Assert.IsNotNull(nm);
            Assert.AreEqual("stage_24_8_elite", nm.Id);
            Assert.IsTrue(nm.IsBoss, "梦魇首领应保留 Boss 机制标签");
            Assert.Greater(nm.Difficulty, boss24.Difficulty * 1.4);
            Assert.Greater(nm.EnemyHpMult, boss24.EnemyHpMult * 1.3);

            int firstEss = EndgameImprintService.ComputeEliteStageEssence(nm, firstClear: true);
            int repEss = EndgameImprintService.ComputeEliteStageEssence(nm, firstClear: false);
            Assert.AreEqual(45, firstEss, "24-8 梦魇首通应发 45 化境玄晶");
            Assert.AreEqual(8, repEss, "24-8 梦魇复刷应发 8 化境玄晶");
            Assert.AreEqual(0, EndgameImprintService.ComputeEliteStageEssence(boss24, firstClear: true), "普通关不得产出独占化境玄晶");
        }

        [Test]
        public void P1_TowerPost100SovereignTier_AcceleratesScalingAndAddsDualAffix()
        {
            var f100 = TowerService.BuildAndRegisterTowerStage(100, "guard");
            var f130 = TowerService.BuildAndRegisterTowerStage(130, "guard");
            var b100 = Formulas.EnemyStatsForStage(f100.Waves[f100.Waves.Count - 1].Def, f100, _db);
            var b130 = Formulas.EnemyStatsForStage(f130.Waves[f130.Waves.Count - 1].Def, f130, _db);

            Assert.Greater(b130.Hp, b100.Hp * 3.0, "100 层后天尊阶血量应明显拉开挑战梯度");
            Assert.Greater(b130.Atk, b100.Atk * 1.5, "100 层后天尊阶攻击应持续施压");
            Assert.GreaterOrEqual(f130.Mechanics.Count, 2, "100 层以上应叠加天尊双词缀挑战");
            Assert.AreEqual(40, EndgameImprintService.ComputeTowerMilestoneEssence(100));
            Assert.AreEqual(60, EndgameImprintService.ComputeTowerMilestoneEssence(150));
            Assert.AreEqual(0, EndgameImprintService.ComputeTowerMilestoneEssence(50));
        }

        [Test]
        public void P2_LatentImprints_RequireLv99FiveStar_AndTakeLiveEffectInBattleController()
        {
            var pd = PlayerData.Instance;
            pd.UnlockPet("pet_002");
            Assert.IsFalse(pd.IsPetImprintUnlocked("pet_002"), "Lv1 ★1 不可解锁潜觉槽");

            // 升至 Lv99 ★5
            pd.Raw.OwnedPets["pet_002"].Level = 99;
            pd.Raw.OwnedPets["pet_002"].Star = 5;
            Assert.IsTrue(pd.IsPetImprintUnlocked("pet_002"));

            pd.AddImprintEssence(100);
            pd.AddCoins(30000);

            var r0 = pd.EquipPetImprint("pet_002", 0, "imprint_bulwark");
            var r1 = pd.EquipPetImprint("pet_002", 1, "imprint_time");
            var r2 = pd.EquipPetImprint("pet_002", 2, "imprint_haste");
            Assert.IsTrue(r0.ok && r1.ok && r2.ok);
            Assert.AreEqual(25, pd.ImprintEssence, "3 槽应消耗 75 化境玄晶");
            Assert.AreEqual(3, pd.CountPetEquippedImprints("pet_002"));

            var baseCtrl = new BattleController("stage_1_1", new[] { "pet_002" }, () => 0.99, _ => (99, 5), _db);
            var impMap = new Dictionary<string, List<string>> { ["pet_002"] = pd.GetPetImprints("pet_002") };
            var impCtrl = new BattleController("stage_1_1", new[] { "pet_002" }, () => 0.99, _ => (99, 5), _db, petImprints: impMap);

            Assert.Greater(impCtrl.HeroMaxHp, baseCtrl.HeroMaxHp, "磐石护印必须提升全队最大生命");
            Assert.Greater(impCtrl.DragTimeLimit, baseCtrl.DragTimeLimit + 0.7, "御时延印必须延长转珠时间");
            Assert.Greater(impCtrl.Team[0].Charge, baseCtrl.Team[0].Charge, "疾灵充印必须增加开局初始充能");

            var (strikeMult, defIgnore) = EndgameImprintService.EvaluatePersonalStrike(
                new[] { "imprint_pierce", "imprint_counter", "imprint_surge" }, counterRel: 1, effCombo: 8);
            Assert.AreEqual(0.22, defIgnore, 1e-6);
            Assert.AreEqual(1.12 * 1.10, strikeMult, 1e-6);
        }

        [Test]
        public void P2_FiveElementTrialTowers_EnforceMonoElement_AndGrantIdempotentFirstClearEssence()
        {
            var pd = PlayerData.Instance;
            Assert.AreEqual(5, ElementTowerService.Towers.Length);
            Assert.AreEqual(150, ElementTowerService.TotalFloors);

            // 混色队必须被拒绝
            var mixCheck = ElementTowerService.ValidateMonoElementTeam(new[] { "pet_002", "pet_006" }, "metal", _db);
            Assert.IsFalse(mixCheck.valid, "金炼试炼塔必须拦截非金系混色编队");

            // 单色金队通过
            var monoCheck = ElementTowerService.ValidateMonoElementTeam(new[] { "pet_002", "pet_013" }, "metal", _db);
            Assert.IsTrue(monoCheck.valid);

            // 构建第 1 层与第 30 层，确认难度递增
            var f1 = ElementTowerService.BuildAndRegisterFloorStage("metal", 1, _db);
            var f30 = ElementTowerService.BuildAndRegisterFloorStage("metal", 30, _db);
            Assert.IsTrue(f30.IsBoss, "第 30 层应为守卫首领层");
            Assert.Greater(f30.EffectiveChapter, f1.EffectiveChapter + 14.0);

            // 首通发奖严格幂等
            int essBefore = pd.ImprintEssence;
            var first = pd.RecordElementTowerClear("metal", 1);
            Assert.IsTrue(first.FirstClear);
            Assert.AreEqual(8, first.GrantedEssence);
            Assert.AreEqual(25, first.GrantedLingyu);
            Assert.AreEqual(essBefore + 8, pd.ImprintEssence);
            Assert.AreEqual(1, pd.ElementTowerBestFloor("metal"));

            var repeat = pd.RecordElementTowerClear("metal", 1);
            Assert.IsFalse(repeat.FirstClear);
            Assert.AreEqual(0, repeat.GrantedEssence, "零体力重复打已通关层不可再刷玄晶");
            Assert.AreEqual(essBefore + 8, pd.ImprintEssence);

            // 魔神降临 T3 天元产出化境玄晶
            var dOut = pd.RecordDescentClear("descent_dragon", 3, 6);
            Assert.AreEqual(90, dOut.GrantedEssence, "魔神天元首通应发 90 化境玄晶");
        }
    }
}
