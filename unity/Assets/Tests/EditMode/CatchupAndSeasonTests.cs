using System;
using System.Collections.Generic;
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
    /// 老服新客追赶、7 日新秀目标、每周 20 人冲榜宝箱、仙友助战、抄作业智能对照与 14 天赛季共鸣保底全量边界单测。
    /// </summary>
    public sealed class CatchupAndSeasonTests
    {
        private sealed class MemHost : IPlatformHost
        {
            private readonly Dictionary<string, string> _kv = new Dictionary<string, string>();
            public MinigamePlatform Platform => MinigamePlatform.WeChat;
            public bool CanUseBackend => false;
            public bool IsDevtools => true;
            public bool IsMinigame => true;
            public bool IsHarmonyOS => false;
            public string GetStorageSync(string key) => _kv.TryGetValue(key, out var v) ? v : "";
            public void SetStorageSync(string key, string value) => _kv[key] = value ?? "";
            public void RemoveStorageSync(string key) => _kv.Remove(key);
            public Task<string> LoginCodeAsync() => Task.FromResult("");
            public Task<HuaweiAccountData> LoginHuaweiAccountAsync() => Task.FromResult<HuaweiAccountData>(null);
            public Task<HttpResponseData> PostJsonAsync(string url, string jsonBody, Dictionary<string, string> headers, int timeoutMs)
                => Task.FromResult(new HttpResponseData { StatusCode = 0, Error = "offline" });
            public Task<bool> ShowRewardedAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> ShowInterstitialAdAsync(string placementId, string adUnitId) => Task.FromResult(true);
            public Task<bool> RequestSubscribeMessageAsync(string[] tmplIds) => Task.FromResult(false);
            public DeviceInfoData GetDeviceInfo() => new DeviceInfoData();
            public string GetClientFingerprint() => "catchup-test";
            public void InitHostSdk() { }
            public Task InitHostSdkAsync() => Task.CompletedTask;
            public void ConfigureShare(string title, string timelineTitle, string imagePath, string query) { }
            public void ShareAppMessage(string title, string imagePath, string query) { }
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
            public INativeOverlayHandle BindUserInfoButton(float screenX, float screenY, float screenW, float screenH, Action<HostProfileData> onAuthorized) => null;
            public void ReportDouyinImRank(int floor) { }
            public void CopyToClipboard(string text, Action onSuccess = null, Action onFail = null) => onSuccess?.Invoke();
            public void HideLoadingPage() { }
        }

        private static readonly long BaseTestNowMs =
            new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();

        [SetUp]
        public void SetUp()
        {
            PlatformService.Host = new MemHost();
            CatchupLiveOpsService.KillSwitch = false;
            CatchupLiveOpsService.OverrideNowMs = BaseTestNowMs;
            SeasonService.OverrideNowMs = BaseTestNowMs;
            PersistService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            BackendService.Instance.ResetForTest();
            RankCloudService.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
            PlayerData.Instance.Raw.Catchup.FirstSeenMs = BaseTestNowMs;
            PlayerData.Instance.Save();
        }

        [Test]
        public void CatchupBuff_ActivationGraduationAgeCapAndKillSwitch_WorkDeterministically()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            int baseRealmCap = db.Root.SecretRealm.Config.DailyRuns;

            // 1. Fresh newcomer starts with full catch-up buff active
            Assert.IsTrue(pd.IsCatchupActive);
            Assert.AreEqual(1.60, pd.CatchupRewardMultiplier, 0.0001);
            Assert.AreEqual(0.80, pd.EffectiveStaminaRegenScale, 0.0001);
            Assert.AreEqual(baseRealmCap + 1, pd.EffectiveDailyRealmCap);
            Assert.AreEqual(baseRealmCap + 1, pd.RealmRunsLeft);
            Assert.AreEqual(14, pd.CatchupDaysLeft);
            Assert.IsTrue(pd.ShouldShowCatchupHomeEntry);
            Assert.IsFalse(pd.CanClaimCatchupGraduation);

            // 2. Remote KillSwitch immediately neutralizes all multipliers without mutating save
            CatchupLiveOpsService.KillSwitch = true;
            Assert.IsFalse(pd.IsCatchupActive);
            Assert.AreEqual(1.0, pd.CatchupRewardMultiplier, 0.0001);
            Assert.AreEqual(1.0, pd.EffectiveStaminaRegenScale, 0.0001);
            Assert.AreEqual(baseRealmCap, pd.EffectiveDailyRealmCap);
            CatchupLiveOpsService.KillSwitch = false;
            Assert.IsTrue(pd.IsCatchupActive);

            // 3. Clearing 48 normal stages (Ch.1-6) auto-graduates & unlocks one-time graduation reward
            pd.GmUnlockAllChaptersUpTo(7);
            Assert.IsTrue(pd.NormalStagesClearedCount() >= 48);
            Assert.IsFalse(pd.IsCatchupActive);
            Assert.AreEqual(1.0, pd.CatchupRewardMultiplier, 0.0001);
            Assert.AreEqual(baseRealmCap, pd.EffectiveDailyRealmCap);
            Assert.IsTrue(pd.CanClaimCatchupGraduation);

            int lingyuBefore = pd.Lingyu;
            int ticketsBefore = pd.Tickets;
            int coinsBefore = pd.Coins;
            var grad = pd.ClaimCatchupGraduation();
            Assert.IsTrue(grad.Any);
            Assert.AreEqual(CatchupLiveOpsService.GraduationRewardLingyu, grad.Lingyu);
            Assert.AreEqual(lingyuBefore + CatchupLiveOpsService.GraduationRewardLingyu, pd.Lingyu);
            Assert.AreEqual(ticketsBefore + CatchupLiveOpsService.GraduationRewardTickets, pd.Tickets);
            Assert.AreEqual(coinsBefore + CatchupLiveOpsService.GraduationRewardCoins, pd.Coins);
            Assert.IsFalse(pd.CanClaimCatchupGraduation);

            // Second claim must be strictly idempotent (returns empty bundle)
            var secondGrad = pd.ClaimCatchupGraduation();
            Assert.IsFalse(secondGrad.Any);

            // 4. Age cap (>14 days) also expires catch-up cleanly even with low stage count
            SetUp();
            pd = PlayerData.Instance;
            Assert.IsTrue(pd.IsCatchupActive);
            CatchupLiveOpsService.OverrideNowMs = BaseTestNowMs + 14L * 24 * 3600 * 1000L;
            Assert.IsFalse(pd.IsCatchupActive);
            Assert.IsTrue(pd.CanClaimCatchupGraduation);
        }

        [Test]
        public void StaminaService_CatchupAcceleration_Settles25PctFasterAndExactCountdown()
        {
            var db = BalanceDatabase.Instance;
            int baseSec = db.Root.Economy.Stamina.RegenSeconds; // 300s
            long accelStepMs = (long)Math.Round(baseSec * 1000.0 * CatchupLiveOpsService.StaminaRegenTimeScale); // 240000ms

            var stNormal = new StaminaStateData { Value = 50, LastRegenMs = BaseTestNowMs };
            var stAccel = new StaminaStateData { Value = 50, LastRegenMs = BaseTestNowMs };

            // After 1 accelerated tick (240s), catch-up gains +1 while normal gains 0
            Assert.IsFalse(StaminaService.SettleStamina(stNormal, 100, db, BaseTestNowMs + accelStepMs, 1.0));
            Assert.IsTrue(StaminaService.SettleStamina(stAccel, 100, db, BaseTestNowMs + accelStepMs, 0.80));
            Assert.AreEqual(50, stNormal.Value);
            Assert.AreEqual(51, stAccel.Value);

            // After 5 accelerated ticks (1200s = 4 normal ticks), accelerated gains +5 vs +4 normal
            var stNormal2 = new StaminaStateData { Value = 50, LastRegenMs = BaseTestNowMs };
            var stAccel2 = new StaminaStateData { Value = 50, LastRegenMs = BaseTestNowMs };
            long spanMs = accelStepMs * 5;
            StaminaService.SettleStamina(stNormal2, 100, db, BaseTestNowMs + spanMs, 1.0);
            StaminaService.SettleStamina(stAccel2, 100, db, BaseTestNowMs + spanMs, 0.80);
            Assert.AreEqual(54, stNormal2.Value);
            Assert.AreEqual(55, stAccel2.Value);

            // Exact next-point countdown at half-tick
            long nextMs = StaminaService.MsToNextPoint(
                new StaminaStateData { Value = 50, LastRegenMs = BaseTestNowMs },
                100, db, BaseTestNowMs + accelStepMs / 2, 0.80);
            Assert.AreEqual(accelStepMs / 2, nextMs);
        }

        [Test]
        public void SaveMigration_LegacyV10Save_AutoGraduatesVeteranAndInitializesNewcomerLosslessly()
        {
            var db = BalanceDatabase.Instance;

            // 1. Veteran save with 48 normal stages and NO "catchup" key
            var vetStars = new List<string>();
            int added = 0;
            foreach (var st in db.Root.Stages)
            {
                if (st.Chapter <= 6 && !st.Id.EndsWith("_elite", StringComparison.Ordinal))
                {
                    vetStars.Add($"\"{st.Id}\":3");
                    added++;
                }
            }
            Assert.GreaterOrEqual(added, 48);
            string vetJson = "{\"version\":10,\"coins\":9999,\"stars\":{" + string.Join(",", vetStars) + "},\"ownedPets\":{\"pet_001\":{\"level\":40,\"star\":4,\"shards\":0}},\"team\":[\"pet_001\"]}";
            var vetSave = SaveMigration.ParseJson(vetJson, db, BaseTestNowMs);
            Assert.IsNotNull(vetSave.Catchup);
            Assert.IsTrue(vetSave.Catchup.Graduated, "Veteran with >=48 stages must auto-graduate on migration");
            Assert.IsTrue(vetSave.Catchup.GraduationClaimed, "Veteran must not see stale newbie graduation banner");
            Assert.IsFalse(CatchupLiveOpsService.IsCatchupActive(vetSave, BaseTestNowMs, db));

            // 2. Mid-early save with 4 stages and NO "catchup" key gets active catch-up
            string rookieJson = "{\"version\":10,\"coins\":500,\"stars\":{\"stage_1_1\":3,\"stage_1_2\":3,\"stage_1_3\":3,\"stage_1_4\":3},\"ownedPets\":{\"pet_001\":{\"level\":5,\"star\":1,\"shards\":0}},\"team\":[\"pet_001\"]}";
            var rookieSave = SaveMigration.ParseJson(rookieJson, db, BaseTestNowMs);
            Assert.IsFalse(rookieSave.Catchup.Graduated);
            Assert.IsTrue(CatchupLiveOpsService.IsCatchupActive(rookieSave, BaseTestNowMs, db));

            // 3. Round-trip serialization keeps Catchup fields intact
            rookieSave.Catchup.CohortId = 7;
            rookieSave.Catchup.GoalClaimedMask = 5;
            rookieSave.Catchup.WeeklyRewardClaimedWeek = "2026-W49";
            string ser = SaveMigration.Serialize(rookieSave);
            var reparsed = SaveMigration.ParseJson(ser, db, BaseTestNowMs);
            Assert.AreEqual(7, reparsed.Catchup.CohortId);
            Assert.AreEqual(5, reparsed.Catchup.GoalClaimedMask);
            Assert.AreEqual("2026-W49", reparsed.Catchup.WeeklyRewardClaimedWeek);
        }

        [Test]
        public void NewbieCatchupGoals_AllSevenStepsProgressAndIdempotentClaims()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // Fresh state: 0 goals claimable
            Assert.AreEqual(0, CatchupLiveOpsService.CountClaimableGoals(pd));
            Assert.IsFalse(pd.ClaimCatchupGoal(0).Any);

            // Step 1: clear 3 stages
            pd.RecordClear("stage_1_1", 3, 100);
            pd.RecordClear("stage_1_2", 3, 100);
            pd.RecordClear("stage_1_3", 3, 100);
            var g0 = CatchupLiveOpsService.EvaluateGoal(pd, 0);
            Assert.IsTrue(g0.CanClaim);
            int c0 = pd.Coins;
            var b0 = pd.ClaimCatchupGoal(0);
            Assert.IsTrue(b0.Any);
            Assert.AreEqual(c0 + CatchupLiveOpsService.NewbieGoals[0].Coins, pd.Coins);
            Assert.IsFalse(pd.ClaimCatchupGoal(0).Any, "Double claim must be blocked");

            // Step 2: pet level >= 10
            pd.Raw.OwnedPets[pd.Team[0]].Level = 10;
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 1).CanClaim);
            Assert.IsTrue(pd.ClaimCatchupGoal(1).Any);

            // Step 3: own >= 6 pets
            pd.GmUnlockAllPets();
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 2).CanClaim);
            Assert.IsTrue(pd.ClaimCatchupGoal(2).Any);

            // Step 4: clear 16 stages (Ch.1 + Ch.2)
            pd.GmUnlockAllChaptersUpTo(3);
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 3).CanClaim);
            Assert.IsTrue(pd.ClaimCatchupGoal(3).Any);

            // Step 5: run secret realm once
            Assert.IsTrue(pd.ConsumeRealmRun());
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 4).CanClaim);
            Assert.IsTrue(pd.ClaimCatchupGoal(4).Any);

            // Step 6: Tower floor 5
            pd.Raw.Tower.BestFloor = 5;
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 5).CanClaim);
            Assert.IsTrue(pd.ClaimCatchupGoal(5).Any);

            // Step 7: Team power >= 3500
            foreach (var pid in pd.Team)
            {
                pd.Raw.OwnedPets[pid].Level = 35;
                pd.Raw.OwnedPets[pid].Star = 3;
            }
            Assert.GreaterOrEqual(pd.CurrentTeamPower(), 3500);
            Assert.IsTrue(CatchupLiveOpsService.EvaluateGoal(pd, 6).CanClaim);
            int tkBefore = pd.Tickets;
            var b6 = pd.ClaimCatchupGoal(6);
            Assert.IsTrue(b6.Any);
            Assert.AreEqual(tkBefore + 5, pd.Tickets);
            Assert.AreEqual(0, CatchupLiveOpsService.CountClaimableGoals(pd));
            _ = db;
        }

        [Test]
        public void WeeklyRankChest_OneClaimPerIsoWeekAndNextWeekResetsCleanly()
        {
            var pd = PlayerData.Instance;
            pd.RecordClear("stage_1_1", 3, 100);

            string w49 = CatchupLiveOpsService.CurrentBeijingWeekKey(BaseTestNowMs);
            Assert.AreEqual("2026-W49", w49);
            Assert.IsFalse(pd.HasClaimedWeeklyRankChest(w49));

            int ly0 = pd.Lingyu;
            var r1 = pd.ClaimWeeklyRankChest(w49, 2);
            Assert.IsTrue(r1.Any);
            Assert.AreEqual(ly0 + CatchupLiveOpsService.WeeklyChestLingyu, pd.Lingyu);
            Assert.IsTrue(pd.HasClaimedWeeklyRankChest(w49));
            Assert.IsFalse(pd.ClaimWeeklyRankChest(w49, 2).Any, "Cannot double-claim same ISO week");

            // Advance 7 days into 2026-W50 -> claimable again!
            long nextWeekMs = BaseTestNowMs + 7L * 24 * 3600 * 1000L;
            string w50 = CatchupLiveOpsService.CurrentBeijingWeekKey(nextWeekMs);
            Assert.AreEqual("2026-W50", w50);
            Assert.IsFalse(pd.HasClaimedWeeklyRankChest(w50));
            Assert.IsTrue(pd.ClaimWeeklyRankChest(w50, 1).Any);
        }

        [Test]
        public void FriendAssist_DailyQuotasBattleStatsAndZeroPermanentSavePollution()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // Pick a high-rarity pet NOT in default starter team
            string acePetId = null;
            foreach (var p in db.Root.Pets)
            {
                if (!pd.IsOwned(p.Id)) { acePetId = p.Id; break; }
            }
            Assert.IsNotNull(acePetId);
            var originalTeam = new List<string>(pd.Team);
            int originalOwnedCount = pd.OwnedPetIds.Count;

            var spec = new AssistPetSpec
            {
                PetId = acePetId,
                Level = 60,
                Star = 5,
                OwnerName = "玄冰尊者",
                OwnerId = "wx:ace",
            };

            // Arming & unequipping in TeamView must NOT consume daily free quota
            Assert.AreEqual(2, pd.FreeAssistsRemaining);
            Assert.AreEqual(2, pd.AdAssistsRemaining);
            Assert.IsTrue(pd.ArmFriendAssist(spec));
            Assert.IsNotNull(pd.ActiveFriendAssist);
            pd.ClearFriendAssist();
            Assert.IsTrue(pd.ActiveFriendAssist == null);
            Assert.AreEqual(2, pd.FreeAssistsRemaining, "Clearing before battle must keep free quota intact");

            // Arm and launch battle -> consumes 1 free assist and mounts Lv.60 ★5 in battle ONLY!
            Assert.IsTrue(pd.ArmFriendAssist(spec));
            var baseCtrl = new BattleController("stage_1_1", pd.Team, () => 0.99, id => (pd.PetLevel(id), pd.PetStar(id)), db);
            var consumed = pd.ConsumeActiveAssistForBattle();
            Assert.IsNotNull(consumed);
            Assert.IsTrue(pd.ActiveFriendAssist == null, "Armed slot must clear immediately on battle start");
            Assert.AreEqual(1, pd.FreeAssistsRemaining);

            var assistCtrl = new BattleController("stage_1_1", pd.Team, () => 0.99, id => (pd.PetLevel(id), pd.PetStar(id)), db, assistPet: consumed);
            var lastUnit = assistCtrl.Team[assistCtrl.Team.Count - 1];
            Assert.AreEqual(acePetId, lastUnit.Def.Id);
            Assert.AreEqual(60, lastUnit.Level);
            Assert.AreEqual(5, lastUnit.Star);
            Assert.IsTrue(lastUnit.IsAssist);
            Assert.Greater(assistCtrl.HeroMaxHp, baseCtrl.HeroMaxHp, "High-level borrowed pet must visibly boost team HP");
            Assert.Greater(lastUnit.Atk, baseCtrl.Team[baseCtrl.Team.Count - 1].Atk);

            // CRITICAL: Player's permanent Team and OwnedPets must have ZERO pollution!
            CollectionAssert.AreEqual(originalTeam, new List<string>(pd.Team));
            Assert.AreEqual(originalOwnedCount, pd.OwnedPetIds.Count);
            Assert.IsFalse(pd.IsOwned(acePetId));

            // Duplicate-pet edge case: borrowing a stronger version of team[0] upgrades slot 0 instead of duplicating
            string leaderId = pd.Team[0];
            var dupAssist = new AssistPetSpec { PetId = leaderId, Level = 55, Star = 5, OwnerName = "老大哥", OwnerId = "wx:v2" };
            var dupCtrl = new BattleController("stage_1_1", pd.Team, () => 0.99, id => (pd.PetLevel(id), pd.PetStar(id)), db, assistPet: dupAssist);
            int occurrences = 0;
            for (int i = 0; i < dupCtrl.Team.Count; i++) if (dupCtrl.Team[i].Def.Id == leaderId) occurrences++;
            Assert.AreEqual(1, occurrences, "Duplicate borrowed pet must replace in-place, never double-slot");
            Assert.AreEqual(55, dupCtrl.Team[0].Level);
            Assert.IsTrue(dupCtrl.Team[0].IsAssist);

            // Exhaust remaining 1 free + 2 ad assists -> 5th blocked; next day resets cleanly to 2 + 2
            Assert.IsTrue(pd.ArmFriendAssist(spec));
            Assert.IsNotNull(pd.ConsumeActiveAssistForBattle());
            Assert.AreEqual(0, pd.FreeAssistsRemaining);

            Assert.IsTrue(pd.ConsumeAdAssistQuotaAndArm(spec));
            Assert.IsNotNull(pd.ConsumeActiveAssistForBattle());
            Assert.AreEqual(1, pd.AdAssistsRemaining);

            Assert.IsTrue(pd.ConsumeAdAssistQuotaAndArm(spec));
            Assert.IsNotNull(pd.ConsumeActiveAssistForBattle());
            Assert.AreEqual(0, pd.AdAssistsRemaining);
            Assert.AreEqual(0, pd.TotalAssistsRemaining);
            Assert.IsFalse(pd.ConsumeAdAssistQuotaAndArm(spec), "Must block beyond daily 2 free + 2 ad limit");

            // Advance 1 day -> resets cleanly
            CatchupLiveOpsService.OverrideNowMs = BaseTestNowMs + 24L * 3600 * 1000L;
            Assert.AreEqual(2, pd.FreeAssistsRemaining);
            Assert.AreEqual(2, pd.AdAssistsRemaining);
        }

        [Test]
        public void CopyLineupMatch_DistinguishesOwnedElementSubstituteAndMissing()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // Owned exact pet
            string ownedId = pd.Team[0];
            Assert.AreEqual(LineupCopyMatchKind.Owned, CatchupLiveOpsService.EvaluateCopyMatch(pd, ownedId, db).Kind);

            // Same element unowned pet -> ElementSubstitute
            string ownedEl = db.GetPet(ownedId).Element;
            string sameElUnowned = null;
            foreach (var p in db.Root.Pets)
            {
                if (!pd.IsOwned(p.Id) && p.Element == ownedEl) { sameElUnowned = p.Id; break; }
            }
            Assert.IsNotNull(sameElUnowned);
            var subMatch = CatchupLiveOpsService.EvaluateCopyMatch(pd, sameElUnowned, db);
            Assert.AreEqual(LineupCopyMatchKind.ElementSubstitute, subMatch.Kind);
            Assert.IsFalse(string.IsNullOrEmpty(subMatch.SubstitutePetName));

            // Remove all pets of an element to verify Missing
            var firePets = new List<string>();
            foreach (var kv in pd.Raw.OwnedPets)
            {
                if (db.GetPet(kv.Key)?.Element == "fire") firePets.Add(kv.Key);
            }
            foreach (var fid in firePets) pd.Raw.OwnedPets.Remove(fid);
            string anyFire = null;
            foreach (var p in db.Root.Pets) if (p.Element == "fire") { anyFire = p.Id; break; }
            Assert.IsNotNull(anyFire);
            Assert.AreEqual(LineupCopyMatchKind.Missing, CatchupLiveOpsService.EvaluateCopyMatch(pd, anyFire, db).Kind);
        }

        [Test]
        public void SeasonTower_14DayRotationResonanceFloorAndElementBonus_NeverNerfsVeterans()
        {
            var db = BalanceDatabase.Instance;
            long dayMs = 24L * 3600 * 1000L;

            // 1. Deterministic 14-day rotation across all 4 themes
            var s1 = SeasonService.GetCurrentSeason(SeasonService.EpochMs + dayMs);
            var s2 = SeasonService.GetCurrentSeason(SeasonService.EpochMs + 14 * dayMs + dayMs);
            var s3 = SeasonService.GetCurrentSeason(SeasonService.EpochMs + 28 * dayMs + dayMs);
            var s4 = SeasonService.GetCurrentSeason(SeasonService.EpochMs + 42 * dayMs + dayMs);
            var s5 = SeasonService.GetCurrentSeason(SeasonService.EpochMs + 56 * dayMs + dayMs);

            Assert.AreEqual(1, s1.SeasonNumber);
            Assert.AreEqual("fire", s1.BoostedElement);
            Assert.AreEqual("wood", s2.BoostedElement);
            Assert.AreEqual("metal", s3.BoostedElement);
            Assert.AreEqual("earth", s4.BoostedElement);
            Assert.AreEqual("fire", s5.BoostedElement, "5th season must wrap cleanly back to theme 0");

            // 2. Resonance lifts low pet Lv.5 ★1 -> Lv.30 ★2, NEVER nerfs veteran Lv.55 ★4!
            var towerStage = TowerService.BuildAndRegisterTowerStage(1, "battle");
            string firePetId = null;
            string otherPetId = null;
            foreach (var p in db.Root.Pets)
            {
                if (firePetId == null && p.Element == "fire") firePetId = p.Id;
                else if (otherPetId == null && p.Element != "fire") otherPetId = p.Id;
                if (firePetId != null && otherPetId != null) break;
            }
            Assert.IsNotNull(firePetId);
            Assert.IsNotNull(otherPetId);

            Func<string, (int, int)> lsFn = id => id == firePetId ? (5, 1) : (55, 4);
            var team = new List<string> { firePetId, otherPetId };

            var mainlineCtrl = new BattleController("stage_1_1", team, () => 0.99, lsFn, db, isTowerBattle: false, nowMs: SeasonService.EpochMs + dayMs);
            Assert.AreEqual(5, mainlineCtrl.Team[0].Level);
            Assert.AreEqual(1, mainlineCtrl.Team[0].Star);
            Assert.IsFalse(mainlineCtrl.Team[0].IsResonated);

            var towerFireSeasonCtrl = new BattleController(towerStage.Id, team, () => 0.99, lsFn, db, isTowerBattle: true, nowMs: SeasonService.EpochMs + dayMs);
            var towerWoodSeasonCtrl = new BattleController(towerStage.Id, team, () => 0.99, lsFn, db, isTowerBattle: true, nowMs: SeasonService.EpochMs + 14 * dayMs + dayMs);

            // Low-level firePet resonated to Lv.30 ★2; veteran otherPet stays at Lv.55 ★4!
            Assert.AreEqual(30, towerFireSeasonCtrl.Team[0].Level);
            Assert.AreEqual(2, towerFireSeasonCtrl.Team[0].Star);
            Assert.IsTrue(towerFireSeasonCtrl.Team[0].IsResonated);
            Assert.AreEqual(55, towerFireSeasonCtrl.Team[1].Level);
            Assert.AreEqual(4, towerFireSeasonCtrl.Team[1].Star);
            Assert.IsFalse(towerFireSeasonCtrl.Team[1].IsResonated, "Veteran above floor must NEVER be nerfed or marked resonated");

            // 3. Season boosted element (+15%) produces strictly higher combat damage in Fire season vs Wood season!
            var fireMatch = new List<MatchGroup>
            {
                new MatchGroup { Orb = "fire", WaveIndex = 0, Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) } },
            };
            var resFireSeason = towerFireSeasonCtrl.ResolveTurn(fireMatch);
            var resWoodSeason = towerWoodSeasonCtrl.ResolveTurn(fireMatch);
            Assert.Greater(resFireSeason.Attacks[0].Damage, resWoodSeason.Attacks[0].Damage, "Fire season must boost fire pet combat damage by +15%");
        }

        [Test]
        public void GmWipeSave_ResetsCatchupAssistAndGoalsToFreshNewcomerState()
        {
            var pd = PlayerData.Instance;
            pd.GmUnlockAllChaptersUpTo(7);
            Assert.IsTrue(pd.ClaimCatchupGraduation().Any);
            Assert.IsTrue(pd.ClaimCatchupGoal(0).Any);
            Assert.IsTrue(pd.ArmFriendAssist(new AssistPetSpec { PetId = pd.Team[0], Level = 50, Star = 4, OwnerName = "大佬", OwnerId = "wx:v1" }));

            pd.GmWipeSave();
            Assert.IsTrue(pd.IsCatchupActive, "Fresh wiped save should start clean in newcomer catch-up state");
            Assert.IsFalse(pd.Raw.Catchup.Graduated);
            Assert.IsFalse(pd.Raw.Catchup.GraduationClaimed);
            Assert.AreEqual(0, pd.Raw.Catchup.GoalClaimedMask);
            Assert.IsTrue(pd.ActiveFriendAssist == null);
            Assert.AreEqual(2, pd.FreeAssistsRemaining);
        }

        [Test]
        public void DivisionTier_ComputesFourBoundariesAndNamesDeterministically()
        {
            Assert.AreEqual(1, RankCloudService.ComputeDivisionTier(0));
            Assert.AreEqual(1, RankCloudService.ComputeDivisionTier(1999));
            Assert.AreEqual(2, RankCloudService.ComputeDivisionTier(2000));
            Assert.AreEqual(2, RankCloudService.ComputeDivisionTier(5999));
            Assert.AreEqual(3, RankCloudService.ComputeDivisionTier(6000));
            Assert.AreEqual(3, RankCloudService.ComputeDivisionTier(14999));
            Assert.AreEqual(4, RankCloudService.ComputeDivisionTier(15000));
            Assert.AreEqual(4, RankCloudService.ComputeDivisionTier(99999));

            Assert.AreEqual("灵芽境", RankCloudService.DivisionName(1));
            Assert.AreEqual("聚灵境", RankCloudService.DivisionName(2));
            Assert.AreEqual("化神境", RankCloudService.DivisionName(3));
            Assert.AreEqual("仙尊境", RankCloudService.DivisionName(4));

            Assert.AreEqual(2000, RankCloudService.DivisionNextPower(1));
            Assert.AreEqual(6000, RankCloudService.DivisionNextPower(2));
            Assert.AreEqual(15000, RankCloudService.DivisionNextPower(3));
            Assert.AreEqual(0, RankCloudService.DivisionNextPower(4));
            Assert.AreEqual("tier", RankCloudService.ScopeKey(RankScopeKind.Tier));
        }

        [Test]
        public void ChapterRewardPet_SingleSourceOfTruth_ClaimableOnlyWhenAllClearedAndUnowned_AndClaimClearsRedDot()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            string ch1Pet = db.GetChapterRewardPet(1);
            Assert.IsFalse(string.IsNullOrEmpty(ch1Pet));

            // 1. Fresh save: Ch.1 not cleared -> NOT claimable, cannot claim
            Assert.IsFalse(pd.CanClaimChapterRewardPet(1));
            Assert.IsFalse(pd.ClaimChapterRewardPet(1));

            // 2. Partial clear (7 of 8 stages): still NOT claimable
            var ch1Stages = db.GetStagesOfChapter(1);
            for (int i = 0; i < ch1Stages.Count - 1; i++)
                pd.RecordClear(ch1Stages[i].Id, 3, 100);
            Assert.IsFalse(pd.CanClaimChapterRewardPet(1));

            // 3. All 8 stages cleared (e.g., legacy migrated save or GM unlock) without owning ch1Pet -> claimable == true!
            pd.RecordClear(ch1Stages[ch1Stages.Count - 1].Id, 3, 100);
            Assert.IsFalse(pd.IsOwned(ch1Pet));
            Assert.IsTrue(pd.CanClaimChapterRewardPet(1), "Home red dot & modal CTA must agree when all stages cleared and pet unowned");

            // 4. Claiming via modal grants ch1Pet idempotently and IMMEDIATELY clears claimable/red-dot state!
            Assert.IsTrue(pd.ClaimChapterRewardPet(1));
            Assert.IsTrue(pd.IsOwned(ch1Pet));
            Assert.IsFalse(pd.CanClaimChapterRewardPet(1), "Red dot must vanish immediately after claiming chapter pet");
            Assert.IsFalse(pd.ClaimChapterRewardPet(1), "Second claim must be strictly idempotent");
        }
    }
}
