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
    /// <summary>
    /// 战地复活 3 次配额回归单测：
    /// 覆盖单场 Boss 战连续 3 次复活（严禁单场 1 次布尔锁）、跨战斗累计上限、第 4 次拦截、减益净化与次日重置。
    /// </summary>
    public sealed class BattleReviveTests
    {
        private sealed class ReviveTestHost : IPlatformHost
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
            public string GetClientFingerprint() => "revive_test";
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

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            PlatformService.Host = new ReviveTestHost();
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void SameBattle_AllowsAllThreeDailyRevives_CleansesDebuffs_AndBlocksFourth()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var rng = new Random(101);

            Assert.AreEqual(3, pd.BattleReviveDailyLimit, "battle_revive 每日上限应为 3 次");
            Assert.AreEqual(3, pd.BattleReviveRemainingToday, "新的一天应有 3 次复活机会");
            Assert.IsTrue(pd.CanBattleRevive);

            var ctrl = new BattleController("stage_2_8", pd.Team, () => rng.NextDouble(), id => (pd.PetLevel(id), pd.PetStar(id)), db);
            int expectedHalfHp = Math.Max(1, (int)Math.Floor(ctrl.HeroMaxHp * 0.5));

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                ctrl.SetCarryHeroHp(1);
                ctrl.BeginEnemyTurn();
                ctrl.Statuses.Add(new StatusInstance
                {
                    Owner = "team",
                    Kind = "poison",
                    Value = 0.08,
                    TurnsLeft = 3,
                    Stack = "replace",
                });

                bool revived = ctrl.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive"));
                Assert.IsTrue(revived, $"同场战斗第 {attempt} 次复活必须成功，不得被单场 1 次锁死");
                Assert.AreEqual(attempt, ctrl.RevivesUsedInBattle);
                Assert.AreEqual(expectedHalfHp, ctrl.HeroHp, $"第 {attempt} 次复活应恢复 50% 最大生命");
                Assert.AreEqual(BattleState.PlayerTurn, ctrl.State, $"第 {attempt} 次复活后应回到玩家回合");
                Assert.AreEqual(0, ctrl.Statuses.CleanseTeamDebuffs().Count, "复活应同步净化队伍负面状态");
                Assert.AreEqual(3 - attempt, pd.BattleReviveRemainingToday);
            }

            Assert.IsFalse(pd.CanBattleRevive, "用完 3 次后今日不可再复活");
            ctrl.SetCarryHeroHp(1);
            ctrl.BeginEnemyTurn();
            bool fourth = ctrl.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive"));
            Assert.IsFalse(fourth, "第 4 次复活必须被日限拦截");
            Assert.AreEqual(3, ctrl.RevivesUsedInBattle);
            Assert.AreEqual(1, ctrl.HeroHp);
            Assert.AreEqual(0, pd.BattleReviveRemainingToday);
        }

        [Test]
        public void BattleRevive_SpansMultipleBattles_AndResetsOnNewDay()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var rng = new Random(202);

            var battle1 = new BattleController("stage_1_4", pd.Team, () => rng.NextDouble(), id => (pd.PetLevel(id), pd.PetStar(id)), db);
            Assert.IsTrue(battle1.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive")));
            Assert.AreEqual(1, battle1.RevivesUsedInBattle);
            Assert.AreEqual(2, pd.BattleReviveRemainingToday);

            var battle2 = new BattleController("stage_2_8", pd.Team, () => rng.NextDouble(), id => (pd.PetLevel(id), pd.PetStar(id)), db);
            Assert.IsTrue(battle2.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive")));
            Assert.IsTrue(battle2.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive")));
            Assert.AreEqual(2, battle2.RevivesUsedInBattle);
            Assert.AreEqual(0, pd.BattleReviveRemainingToday);
            Assert.IsFalse(battle2.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive")));

            // 模拟跨天零点重置：自动恢复 3/3 次复活配额
            pd.Raw.Daily.Date = "2020-01-01";
            Assert.AreEqual(3, pd.BattleReviveRemainingToday, "跨天后战地复活次数必须重置为 3 次");
            Assert.IsTrue(pd.CanBattleRevive);
        }
    }
}
