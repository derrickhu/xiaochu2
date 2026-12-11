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
    public sealed class MetaSystemsTests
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

        [SetUp]
        public void SetUp()
        {
            string balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Resources/Data/balance.json"));
            if (!File.Exists(balancePath))
                balancePath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Resources/Data/balance.json"));
            BalanceDatabase.LoadFromJson(File.ReadAllText(balancePath));

            PlatformService.Host = new InMemoryHost();
            BackendService.Instance.ResetForTest();
            GameManageService.Instance.ResetForTest();
            CloudSyncManager.Instance.ResetForTest();
            PlayerData.Instance.ResetForTest();
            PlayerData.Instance.Load();
        }

        [Test]
        public void Gacha_TenPullGuaranteesSrPlus_AndPityTriggersAt50And100()
        {
            var pd = PlayerData.Instance;
            pd.AddLingyu(20000);
            var rng = new Random(42);

            var ten = GachaService.Pull(10, free: false, rng: rng);
            Assert.IsNotNull(ten);
            Assert.AreEqual(10, ten.Count);
            bool hasSrPlus = false;
            foreach (var o in ten) if (o.Rarity >= 2) hasSrPlus = true;
            Assert.IsTrue(hasSrPlus, "Ten pull must guarantee at least one SR+");

            // Force SSR+ pity at 50th pull
            pd.Raw.GachaSinceHigh = 49;
            pd.Raw.GachaSinceUr = 0;
            var ssrPull = GachaService.Pull(1, free: true, rng: rng);
            Assert.GreaterOrEqual(ssrPull[0].Rarity, 3);
            Assert.IsTrue(ssrPull[0].Pity);
            Assert.AreEqual(0, pd.Raw.GachaSinceHigh);

            // Force UR ceiling at 100th pull
            pd.Raw.GachaSinceUr = 99;
            var urPull = GachaService.Pull(1, free: true, rng: rng);
            Assert.AreEqual(4, urPull[0].Rarity);
            Assert.IsTrue(urPull[0].UrPity);
            Assert.AreEqual(0, pd.Raw.GachaSinceUr);
            Assert.AreEqual(0, pd.Raw.GachaSinceHigh);
        }

        [Test]
        public void StarUp_UsesUniversalShardsWithRarityTax_AndCodexMilestoneGrantsLingyu()
        {
            var pd = PlayerData.Instance;
            string petId = pd.Team[0]; // starter pet (R = 1:1 exchange)
            int need = pd.StarUpCost(petId).Value;
            pd.AddPetShards(petId, 10);
            pd.AddUniversalShards((need - 10) * pd.UniversalExchangeRate(petId));
            Assert.IsTrue(pd.CanStarUp(petId, true));
            Assert.IsTrue(pd.StarUp(petId, true));
            Assert.AreEqual(2, pd.PetStar(petId));
            Assert.AreEqual(0, pd.UniversalShards);

            // Unlock 5 more pets -> 10 owned -> 1 claimable codex tier (+100 lingyu)
            int beforeLingyu = pd.Lingyu;
            int unlocked = 0;
            foreach (var p in BalanceDatabase.Instance.Root.Pets)
            {
                if (pd.UnlockPet(p.Id)) unlocked++;
                if (unlocked >= 5) break;
            }
            var (claimable, _, reward) = pd.CodexMilestoneProgress();
            Assert.AreEqual(1, claimable);
            Assert.AreEqual(100, reward);
            Assert.AreEqual(100, pd.ClaimCodexMilestones());
            Assert.AreEqual(beforeLingyu + 100, pd.Lingyu);
        }

        [Test]
        public void Checkin_DailyQuests_Shop_Realm_And_Tower_RoundTripCleanly()
        {
            var pd = PlayerData.Instance;
            Assert.IsTrue(pd.CanCheckinToday);
            var day1 = pd.ClaimCheckin(1);
            Assert.IsNotNull(day1);
            Assert.AreEqual(1, day1.Day);
            Assert.IsFalse(pd.CanCheckinToday);

            pd.ReportQuest("login", 1);
            Assert.IsTrue(pd.HasClaimableDailyQuest());
            Assert.IsTrue(pd.ClaimDailyQuest("dq_login", 1));
            Assert.Greater(pd.DailyActivityPoints(), 0);

            pd.AddCoins(2000);
            Assert.IsTrue(pd.BuyUniversalShardPack());
            Assert.GreaterOrEqual(pd.UniversalShards, 20);

            // SecretRealm stage builds cleanly
            var realm = BalanceDatabase.Instance.Root.SecretRealm.Realms[0];
            var rStage = SecretRealmService.BuildAndRegisterRealmStage(realm, 1);
            Assert.AreEqual(3, rStage.Waves.Count);

            // Tower floor progression & legacy upgrade
            var paths = TowerService.EnsureFloorPaths(new Random(7));
            Assert.GreaterOrEqual(paths.Count, 1);
            var tStage = TowerService.BuildAndRegisterTowerStage(1, "battle");
            Assert.GreaterOrEqual(tStage.Waves.Count, 2);

            var (coins, _, newRec) = TowerService.CompleteTowerFloor(1, "battle", 0.85);
            Assert.IsTrue(newRec);
            Assert.Greater(coins, 0);
            Assert.AreEqual(1, pd.Raw.Tower.BestFloor);
            Assert.AreEqual(2, pd.Raw.Tower.RunFloor);

            // Legacy upgrade works once coins sufficient
            pd.Raw.Tower.Coins += 500;
            Assert.IsTrue(TowerService.UpgradeLegacyNode("legacy_reroll"));
            Assert.AreEqual(1, TowerService.AggregateLegacy().RerollsPerRun);
            Assert.GreaterOrEqual(pd.Raw.Tower.RunRerollsLeft, 1);
        }

        [Test]
        public void SecretRealm_StaminaCost_HalfUpTierScale_And_AdExtraRun_MatchLiveParity()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // Secret Realm ALWAYS costs 8 stamina (even when stage == null in SecretRealmView!), Tower costs 0
            var realm = db.Root.SecretRealm.Realms[0];
            var realmStageT1 = SecretRealmService.BuildAndRegisterRealmStage(realm, 1);
            var realmStageT3 = SecretRealmService.BuildAndRegisterRealmStage(realm, 3);
            var towerStage = TowerService.BuildAndRegisterTowerStage(10, "guard");
            Assert.AreEqual(8, StaminaService.StageStaminaCost(null, isTower: false, isRealm: true));
            Assert.AreEqual(8, StaminaService.StageStaminaCost(realmStageT1, isTower: false, isRealm: true));
            Assert.AreEqual(8, StaminaService.StageStaminaCost(realmStageT3, isTower: false, isRealm: true));
            Assert.AreEqual(0, StaminaService.StageStaminaCost(towerStage, isTower: true, isRealm: false));

            // Ad dailyLimit enforcement on free_gacha_pull (1/day)
            Assert.AreEqual(1, pd.AdRemainingToday("free_gacha_pull"));
            Assert.IsTrue(pd.ConsumeAdUsage("free_gacha_pull"));
            Assert.AreEqual(0, pd.AdRemainingToday("free_gacha_pull"));
            Assert.IsFalse(pd.ConsumeAdUsage("free_gacha_pull"));

            // SpendStamina resets regen clock from full & reports staminaSpend quest
            int before = pd.Stamina;
            Assert.IsTrue(pd.SpendStamina(8));
            Assert.AreEqual(before - 8, pd.Stamina);
            Assert.Greater(pd.MsToFullStamina, 0);
            string staminaQuestId = null;
            foreach (var q in db.Root.DailyQuests.Quests)
                if (q.Trigger == "staminaSpend") { staminaQuestId = q.Id; break; }
            Assert.IsNotNull(staminaQuestId);
            Assert.GreaterOrEqual(pd.QuestProgress(staminaQuestId), 8);

            // Tier 3 half-up rounding parity (Ch 8 highScaleMin -> Ch 16 maxScale; exact JS Math.round)
            var t5 = SecretRealmService.ResolveTier(3, 5);
            var t9 = SecretRealmService.ResolveTier(3, 9);
            var t13 = SecretRealmService.ResolveTier(3, 13);
            var t16 = SecretRealmService.ResolveTier(3, 16);
            Assert.AreEqual(8, t5.ScaleChapter);
            Assert.AreEqual(24, t5.Lingyu);
            Assert.AreEqual(520, t5.Coins);
            Assert.AreEqual(9, t9.ScaleChapter);
            Assert.AreEqual(27, t9.Lingyu);
            Assert.AreEqual(593, t9.Coins, "520 + 580*(1/8) = 592.5 -> JS half-up rounds to 593");
            Assert.AreEqual(13, t13.ScaleChapter);
            Assert.AreEqual(883, t13.Coins, "520 + 580*(5/8) = 882.5 -> JS half-up rounds to 883");
            Assert.AreEqual(16, t16.ScaleChapter);
            Assert.AreEqual(48, t16.Lingyu);
            Assert.AreEqual(1100, t16.Coins);
            Assert.AreEqual(3, Formulas.JsRoundInt(2.5));
            Assert.AreEqual(4, Formulas.JsRoundInt(3.5));

            // Realm ad extra run stacks via adUsage.realm_extra_run without making RealmRuns negative
            int cap = pd.EffectiveDailyRealmCap;
            Assert.AreEqual(db.Root.SecretRealm.Config.DailyRuns + (pd.IsCatchupActive ? 1 : 0), cap);
            Assert.AreEqual(cap, pd.RealmRunsLeft);
            for (int i = 0; i < cap; i++) Assert.IsTrue(pd.ConsumeRealmRun());
            Assert.AreEqual(0, pd.RealmRunsLeft);
            Assert.AreEqual(cap, pd.Raw.Daily.RealmRuns);

            pd.ConsumeAdUsage("realm_extra_run");
            Assert.AreEqual(1, pd.RealmRunsLeft);
            Assert.AreEqual(cap, pd.Raw.Daily.RealmRuns, "RealmRuns must never go negative");
            Assert.IsTrue(pd.ConsumeRealmRun());
            Assert.AreEqual(0, pd.RealmRunsLeft);
        }

        [Test]
        public void StageProgression_RepeatClear_EliteChain_And_TeamPower_MatchLiveParity()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            Assert.AreEqual(1, pd.ClearedChapterCount);

            // First clear grants full coins + first-clear lingyu; repeat clear grants 25% coins & 0 lingyu
            int c0 = pd.Coins;
            int l0 = pd.Lingyu;
            int firstLingyu = pd.RecordClear("stage_1_1", 3, 200);
            Assert.Greater(firstLingyu, 0);
            Assert.AreEqual(c0 + 200, pd.Coins);
            Assert.AreEqual(l0 + firstLingyu, pd.Lingyu);

            int c1 = pd.Coins;
            int l1 = pd.Lingyu;
            int repeatLingyu = pd.RecordClear("stage_1_1", 3, 200);
            Assert.AreEqual(0, repeatLingyu);
            Assert.AreEqual(c1 + 90, pd.Coins, "Repeat clear coins must be 45%");
            Assert.AreEqual(l1, pd.Lingyu);

            // Elite unlocks on 3-star clear of each non-boss normal stage (src/balance/eliteMode.ts)
            var st1_1 = db.GetStage("stage_1_1");
            var st1_2 = db.GetStage("stage_1_2");
            Assert.IsNotNull(st1_1);
            Assert.IsNotNull(st1_2);
            Assert.IsTrue(pd.IsEliteUnlocked(st1_1), "stage_1_1 already 3-starred -> elite unlocked");
            Assert.IsFalse(pd.IsEliteUnlocked(st1_2), "stage_1_2 not yet 3-starred -> elite locked");
            Assert.IsTrue(pd.IsEliteStageId("stage_1_1_elite"));
            Assert.AreEqual("stage_1_1", pd.BaseStageIdOf("stage_1_1_elite"));
            Assert.IsTrue(pd.NextUnlockedEliteStage("stage_1_1_elite") == null);

            pd.RecordClear("stage_1_2", 3, 200);
            Assert.IsTrue(pd.IsEliteUnlocked(st1_2));
            Assert.AreEqual("stage_1_2_elite", pd.NextUnlockedEliteStage("stage_1_1_elite")?.Id);

            // Boss clears advance ClearedChapterCount
            pd.RecordClear("stage_1_8", 3, 400);
            Assert.AreEqual(1, pd.ClearedChapterCount);
            pd.RecordClear("stage_2_8", 3, 500);
            Assert.AreEqual(2, pd.ClearedChapterCount);

            // TeamPowerRating positive and grows on level up
            List<TeamMemberSpec> BuildSpecs()
            {
                var list = new List<TeamMemberSpec>();
                foreach (var id in pd.Team)
                {
                    var def = db.GetPet(id);
                    if (def != null) list.Add(new TeamMemberSpec { Def = def, Level = pd.PetLevel(id), Star = pd.PetStar(id) });
                }
                return list;
            }
            int pwrBefore = Formulas.TeamPowerRating(BuildSpecs(), db);
            Assert.Greater(pwrBefore, 0);
            pd.AddExp(5000);
            Assert.IsTrue(pd.LevelUp(pd.Team[0]));
            int pwrAfter = Formulas.TeamPowerRating(BuildSpecs(), db);
            Assert.Greater(pwrAfter, pwrBefore);
        }

        [Test]
        public void Tower_Blesses_Affixes_DailyCap_FailEndRun_Reset_And_Skip_MatchLiveParity()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // 1. All 24 blesses aggregate cleanly & apply to BattleController
            var allBlesses = new Dictionary<string, int>();
            foreach (var b in db.Root.Tower.Blesses) allBlesses[b.Id] = 1;
            var mods = TowerService.AggregateBlessModifiers(allBlesses);
            Assert.Greater(mods.AtkMult, 1.0);
            Assert.Greater(mods.HpMult, 1.0);
            Assert.Greater(mods.DragTimeAdd, 0.0);
            Assert.Greater(mods.SkillCdReduce, 0);
            Assert.Greater(mods.EnemyDefBreak, 0.0);
            Assert.IsTrue(mods.FirstMatchCrit);
            Assert.Greater(mods.LastStandMult, 1.0);
            Assert.Greater(mods.KillHealPct, 0.0);
            Assert.Greater(mods.ThunderTrueDamagePct, 0.0);
            Assert.Greater(mods.HeartFirePerOrb, 0.0);
            Assert.Greater(mods.RevengePerStack, 0.0);
            Assert.Greater(mods.HunterMult, 1.0);
            Assert.Greater(mods.ReaperMult, 1.0);

            var stage = TowerService.BuildAndRegisterTowerStage(12, "battle");
            Assert.IsTrue(stage.ChapterFloat.HasValue);
            Assert.Greater(stage.ChapterFloat.Value, 1.0);
            Assert.AreEqual(stage.ChapterFloat.Value, stage.EffectiveChapter, 1e-9);
            var affix12 = TowerService.ResolveTowerAffix(12, "battle");
            Assert.IsNotNull(affix12);
            Assert.AreEqual(affix12.Id, TowerService.ResolveTowerAffix(12, "battle").Id, "Affix must be deterministic per floor");

            var r1 = new Random(11);
            var r2 = new Random(11);
            Func<string, (int, int)> ls = id => (pd.PetLevel(id), pd.PetStar(id));
            var ctrlBase = new BattleController(stage.Id, pd.Team, () => r1.NextDouble(), ls, db, null);
            var ctrlBuff = new BattleController(stage.Id, pd.Team, () => r2.NextDouble(), ls, db, mods);
            Assert.Greater(ctrlBuff.HeroMaxHp, ctrlBase.HeroMaxHp);
            Assert.Greater(ctrlBuff.DragTimeLimit, ctrlBase.DragTimeLimit);
            Assert.AreEqual(ctrlBuff.HeroMaxHp, ctrlBuff.HeroHp);

            // ReviveHeroHalf restores 50% HeroMaxHp
            ctrlBuff.SetCarryHeroHp(1);
            ctrlBuff.ReviveHeroHalf();
            Assert.AreEqual(Math.Max(1, (int)Math.Floor(ctrlBuff.HeroMaxHp * 0.5)), ctrlBuff.HeroHp);

            // 2. Guard milestone first-clear coins evaluated BEFORE updating BestFloor/ClaimedMilestones
            pd.Raw.Tower.RunFloor = 10;
            pd.Raw.Tower.BestFloor = 9;
            pd.Raw.Tower.RunReachedFloor = 9;
            var (guardCoins, milestoneLingyu, newRec) = TowerService.CompleteTowerFloor(10, "guard", 0.7);
            Assert.IsTrue(newRec);
            Assert.Greater(milestoneLingyu, 0);
            Assert.GreaterOrEqual(guardCoins, TowerService.TowerGuardFirstClearCoins(10));
            Assert.AreEqual(10, pd.Raw.Tower.BestFloor);
            Assert.AreEqual(11, pd.Raw.Tower.RunFloor);
            Assert.IsTrue(pd.Raw.Tower.ClaimedMilestones.Contains(10));

            // 3. FailTowerFloor sets RunEnded=true without wiping RunFloor; ResetTowerRun restores checkpoint + blesses
            TowerService.FailTowerFloor();
            Assert.IsTrue(pd.Raw.Tower.RunEnded);
            Assert.AreEqual(11, pd.Raw.Tower.RunFloor);

            Assert.IsTrue(TowerService.ResetTowerRun(false, new Random(19)));
            Assert.IsFalse(pd.Raw.Tower.RunEnded);
            Assert.AreEqual(TowerService.CheckpointFloorOf(11, TowerService.AggregateLegacy().CheckpointEvery), pd.Raw.Tower.RunFloor);
            Assert.AreEqual(1.0, pd.Raw.Tower.RunHpPct, 1e-9);

            // 4. Non-combat rest path heals and advances floor
            pd.Raw.Tower.RunHpPct = 0.5;
            int beforeFloor = pd.Raw.Tower.RunFloor;
            var restOut = TowerService.ResolveNonCombatPathDetailed("rest", new Random(5));
            Assert.IsTrue(restOut.NextMustFight);
            Assert.Greater(pd.Raw.Tower.RunHpPct, 0.5);
            Assert.AreEqual(beforeFloor + 1, pd.Raw.Tower.RunFloor);
        }

        [Test]
        public void CodexRecruit_SkinOwnershipGuard_And_CheckinQuestDouble_MatchLiveParity()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // Codex coin recruit spends coins, unlocks pet, increments RecruitedCount
            string nextId = pd.NextRecruit();
            Assert.IsNotNull(nextId);
            int price = pd.NextRecruitPrice();
            pd.AddCoins(price + 100);
            int recBefore = pd.Raw.RecruitedCount;
            var rec = pd.RecruitNextPet();
            Assert.IsNotNull(rec);
            Assert.AreEqual(nextId, rec.PetId);
            Assert.IsFalse(rec.Duplicate);
            Assert.IsTrue(pd.IsOwned(nextId));
            Assert.AreEqual(recBefore + 1, pd.Raw.RecruitedCount);

            // Skin ownership guard: NoteSkinAdWatch returns "need_pet" when pet is unowned
            PetSkinDef unownedSkin = null;
            foreach (var sk in db.Root.PetSkins)
            {
                if (!pd.IsOwned(sk.PetId)) { unownedSkin = sk; break; }
            }
            if (unownedSkin != null)
            {
                Assert.AreEqual("need_pet", pd.NoteSkinAdWatch(unownedSkin.Id));
                pd.UnlockPet(unownedSkin.PetId);
                Assert.AreEqual("progress", pd.NoteSkinAdWatch(unownedSkin.Id));
            }

            // Checkin claim + double via ad
            var d1 = pd.ClaimCheckin(1);
            Assert.IsNotNull(d1);
            Assert.IsTrue(pd.CanDoubleCheckinToday);
            int coinsBeforeDouble = pd.Coins;
            var doubled = pd.ClaimCheckinDouble();
            Assert.IsNotNull(doubled);
            Assert.IsFalse(pd.CanDoubleCheckinToday);
            Assert.GreaterOrEqual(pd.Coins, coinsBeforeDouble);

            // Daily quest ClaimAllDailyQuests + #x2 double sentinel
            pd.ReportQuest("login", 1);
            int claimed = pd.ClaimAllDailyQuests();
            Assert.GreaterOrEqual(claimed, 1);
            Assert.IsTrue(pd.CanDoubleQuest("dq_login"));
            Assert.IsTrue(pd.ClaimDailyQuestDouble("dq_login"));
            Assert.IsFalse(pd.CanDoubleQuest("dq_login"));
            Assert.IsTrue(pd.Raw.Daily.QuestClaimed.Contains(PlayerData.QuestDoubleMark("dq_login")));
        }

        [Test]
        public void PetLevelUp_DeferredSave_BatchesWithoutDataLossAndFlushesCleanly()
        {
            var pd = PlayerData.Instance;
            string petId = pd.OwnedPetIds[0];
            pd.AddExp(50000);
            int lvBefore = pd.PetLevel(petId);
            int expBefore = pd.Exp;

            // 连续 5 次延迟存盘升级（模拟高速连点/长按连升）
            int upgraded = 0;
            for (int i = 0; i < 5; i++)
            {
                if (pd.LevelUp(petId, deferSave: true))
                {
                    pd.ReportQuest("petLevelUp", 1, 0, deferSave: true);
                    upgraded++;
                }
            }
            Assert.AreEqual(5, upgraded);
            Assert.AreEqual(lvBefore + 5, pd.PetLevel(petId));
            Assert.IsTrue(pd.Exp < expBefore, "连升应扣除经验");
            Assert.IsTrue(pd.HasDeferredSave, "延迟升级应仅标脏，暂缓阻塞落盘");

            // 冲刷落盘后清除脏标，且重读存档严格一致
            pd.FlushDeferredSave();
            Assert.IsFalse(pd.HasDeferredSave);
            int expExpected = pd.Exp;
            pd.ReloadFromStorage("test-deferred-flush");
            Assert.AreEqual(lvBefore + 5, pd.PetLevel(petId));
            Assert.AreEqual(expExpected, pd.Exp);
        }

        [Test]
        public void GameClub_CumulativeChainAndDailyTasksHold()
        {
            var save = new SaveData();
            const string day1 = "2026-12-05";
            const string day2 = "2026-12-06";

            // 1. 初始仅开放：加入游戏圈(0)、累计点赞1次(1)、累计评论1次(2)；后续档位与今日日常均需前置解锁
            Assert.IsTrue(GameClubService.IsTaskUnlocked(save, 0));
            Assert.IsTrue(GameClubService.IsTaskUnlocked(save, 1));
            Assert.IsTrue(GameClubService.IsTaskUnlocked(save, 2));
            Assert.IsFalse(GameClubService.IsTaskUnlocked(save, 3), "累计点赞3次需先领取累计点赞1次");
            Assert.IsFalse(GameClubService.IsTaskUnlocked(save, 7), "今日日常需先领取加入游戏圈");
            Assert.IsTrue(GameClubService.HasBadge(save, day1), "首次未入圈且未浏览应展示红点");

            // 2. 模拟微信返回入圈 + 当日点赞2/评论1/发帖1
            Assert.IsTrue(GameClubService.SyncData(save, day1, joined: true, dayLikes: 2, dayComments: 1, dayPosts: 1));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 0));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 1));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 2));
            Assert.IsFalse(GameClubService.CanClaimTask(save, day1, 7), "未领取入圈前不可领今日点赞");

            // 3. 领取【加入微信游戏圈】发放灵玉/召唤券/灵宠币，并解锁今日日常(7/8/9)
            int lingyuBefore = save.Lingyu;
            int ticketsBefore = save.Tickets;
            var gotJoin = GameClubService.ClaimTask(save, day1, 0);
            Assert.IsNotNull(gotJoin);
            Assert.AreEqual(lingyuBefore + 180, save.Lingyu);
            Assert.AreEqual(ticketsBefore + 2, save.Tickets);
            Assert.IsTrue(GameClubService.IsTaskUnlocked(save, 7));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 7));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 8));
            Assert.IsTrue(GameClubService.CanClaimTask(save, day1, 9));

            // 4. 领取累计点赞1次 → 解锁累计点赞3次（此时 totalLikes=2 尚差1次）
            Assert.IsNotNull(GameClubService.ClaimTask(save, day1, 1));
            Assert.IsTrue(GameClubService.IsTaskUnlocked(save, 3));
            Assert.IsFalse(GameClubService.CanClaimTask(save, day1, 3));

            // 5. 跨日刷新：今日日常重置且累计值跨天递增保留（day2 再点赞1次 -> totalLikes=3 -> 可领3次档位）
            Assert.IsNotNull(GameClubService.ClaimTask(save, day1, 7));
            Assert.IsTrue(GameClubService.IsTaskTaken(save, day1, 7));
            Assert.IsTrue(GameClubService.SyncData(save, day2, joined: true, dayLikes: 1, dayComments: 0, dayPosts: 0));
            Assert.IsFalse(GameClubService.IsTaskTaken(save, day2, 7), "跨天后今日点赞日常应重置");
            Assert.IsTrue(GameClubService.CanClaimTask(save, day2, 7));
            Assert.AreEqual(3, save.GameClub.TotalLikes);
            Assert.IsTrue(GameClubService.CanClaimTask(save, day2, 3), "累计点赞达3次应可领取");
        }

        [Test]
        public void GameClub_WxErrorClassificationSeparatesPrivacyAndScope()
        {
            Assert.AreEqual(ClubWxErrKind.PrivacyNotDeclared,
                GameClubService.ClassifyWxError("getGameClubData:fail api scope is not declared in the privacy agreement (errno 112)"));
            Assert.AreEqual(ClubWxErrKind.PrivacyNotDeclared,
                GameClubService.ClassifyWxError("getGameClubData:fail no privacy api permission"));
            Assert.AreEqual(ClubWxErrKind.PrivacyNotAgreed,
                GameClubService.ClassifyWxError("getGameClubData:fail privacy permission is not authorized (errno 104)"));
            Assert.AreEqual(ClubWxErrKind.ScopeDenied,
                GameClubService.ClassifyWxError("getGameClubData:fail auth deny"));
            Assert.AreEqual(ClubWxErrKind.Other,
                GameClubService.ClassifyWxError("getGameClubData:fail network timeout"));
            string msg = GameClubService.FormatWxUserError(ClubWxErrKind.Other, "getGameClubData:fail network timeout");
            Assert.IsTrue(msg != null && msg.Contains("network timeout"), "其他错误应保留精简报错详情");
        }

        [Test]
        public void Rank_FourBoardMilestones_DailyLikes_AndSaveRoundTrip_Work()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // 1. 达成四榜部分档位（通天塔 12 层、主线 8 关、战力与图鉴）
            pd.Raw.Tower.BestFloor = 12;
            for (int i = 1; i <= 8; i++) pd.Raw.Stars[$"stage_1_{i}"] = 3;
            int unlocked = 0;
            foreach (var p in db.Root.Pets)
            {
                if (pd.UnlockPet(p.Id)) unlocked++;
                if (unlocked >= 6) break; // 初始5只 + 6只 = 11只 -> 达成 8 只档位
            }

            Assert.GreaterOrEqual(pd.CountClaimableRankMilestones(RankBoardKind.Tower), 2, "通天塔 12 层至少解锁 5/10 层两档");
            Assert.GreaterOrEqual(pd.CountClaimableRankMilestones(RankBoardKind.Stage), 1, "主线过 8 关至少解锁第 1 章档位");
            Assert.GreaterOrEqual(pd.CountClaimableRankMilestones(RankBoardKind.Codex), 1, "图鉴 11 只至少解锁 8 只档位");

            // 单档领取 + 幂等防重领
            int ly0 = pd.Lingyu;
            var firstClaim = pd.ClaimRankMilestone(RankBoardKind.Tower, 0);
            Assert.IsTrue(firstClaim.Any);
            Assert.Greater(firstClaim.Lingyu, 0);
            Assert.AreEqual(ly0 + firstClaim.Lingyu, pd.Lingyu);
            Assert.IsTrue(pd.IsRankMilestoneClaimed(RankBoardKind.Tower, 0));
            Assert.IsFalse(pd.ClaimRankMilestone(RankBoardKind.Tower, 0).Any, "同一档位严禁重复领取");

            // 一键全领剩余档位
            var restTower = pd.ClaimAllRankMilestones(RankBoardKind.Tower);
            Assert.GreaterOrEqual(restTower.ClaimedCount, 1);
            Assert.AreEqual(0, pd.CountClaimableRankMilestones(RankBoardKind.Tower));

            // 2. 每日点赞领奖：前 3 位不重复灵师各发 +15 灵玉 +500 币，重复点赞拒领，第 4 位 0 奖但记录已赞
            int lyBeforeLike = pd.Lingyu;
            int coinBeforeLike = pd.Coins;
            var r1 = pd.RecordRankLikeToday("u_a");
            Assert.IsTrue(r1.grantedReward);
            Assert.AreEqual(PlayerData.RankLikeRewardLingyu, r1.lingyu);
            Assert.AreEqual(PlayerData.RankLikeRewardCoins, r1.coins);

            var rDup = pd.RecordRankLikeToday("u_a");
            Assert.IsFalse(rDup.grantedReward, "同日对同一灵师严禁重复领奖");

            Assert.IsTrue(pd.RecordRankLikeToday("u_b").grantedReward);
            Assert.IsTrue(pd.RecordRankLikeToday("u_c").grantedReward);
            Assert.AreEqual(lyBeforeLike + 3 * PlayerData.RankLikeRewardLingyu, pd.Lingyu);
            Assert.AreEqual(coinBeforeLike + 3 * PlayerData.RankLikeRewardCoins, pd.Coins);

            var r4 = pd.RecordRankLikeToday("u_d");
            Assert.IsFalse(r4.grantedReward, "第 4 次点赞超出每日 3 次领奖上限不重复发奖");
            Assert.AreEqual(3, pd.DailyRankLikesCount());
            Assert.IsTrue(pd.HasLikedRankTargetToday("u_d"));

            // 3. SaveData 序列化与迁移往返完整保留 Rank 状态
            string json = SaveMigration.Serialize(pd.Raw);
            var restored = SaveMigration.ParseJson(json);
            Assert.IsNotNull(restored);
            Assert.IsNotNull(restored.Rank);
            Assert.AreEqual(pd.Raw.Rank.TowerMask, restored.Rank.TowerMask);
            Assert.AreEqual(3, restored.Rank.DailyLikes);
            Assert.IsTrue(restored.Rank.LikedIds.Contains("u_a"));
            Assert.IsTrue(restored.Rank.LikedIds.Contains("u_d"));

            // 4. 称号与追赶文案校验
            var top1 = new BackendMultiRankRow { UserId = "u1", Name = "玄冰尊者", TowerFloor = 88, Power = 25000 };
            var (honor1, tier1) = RankCloudService.HonorTitleFor(1, top1);
            Assert.AreEqual("太虚仙尊", honor1);
            Assert.AreEqual(1, tier1);

            var chase = RankCloudService.FormatChaseTarget(RankBoardKind.Tower,
                new BackendMultiRankRow { TowerFloor = 12 }, 5,
                new BackendMultiRankRow { Name = "灵狐道友", TowerFloor = 15 }, 4, false, false);
            Assert.IsTrue(chase.Contains("4") && chase.Contains("第4名"), $"Unexpected chase text: {chase}");
        }

        [Test]
        public void ShopLiveOps_SkinBonuses_Trial_Bundles_AndTriggerCooldowns_Work()
        {
            var pd = PlayerData.Instance;
            var prevCfg = ShopLiveOpsService.Config;
            try
            {
                ShopLiveOpsService.Config = new LiveOpsOfferConfig();
                pd.Raw.Lingyu = 2000;
                pd.Raw.Coins = 1000;
                pd.Raw.Tower.Coins = 500;
                pd.Raw.Tower.BestFloor = 55; // 50F+ -> 7折
                pd.Raw.OwnedSkins.Clear();
                pd.Raw.EquippedSkins.Clear();
                pd.Raw.ShopOps = new ShopLiveOpsData();

                // 1. 皮肤收集增益（每套 +1.5% ATK/HP，3 套 +2% 连击，5 套 +4% 克制 + 霓裳仙尊称号）
                int power0 = pd.CurrentTeamPower();
                var b0 = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw);
                Assert.AreEqual(0, b0.OwnedCount);
                Assert.AreEqual(1.0, b0.AtkMult, 1e-6);

                // 免费试穿 1 局：未拥有时生效，战后消耗，防重复白嫖
                Assert.IsTrue(ShopLiveOpsService.CanStartFreeTrial(pd, "skin_pet_001_charge"));
                Assert.IsTrue(ShopLiveOpsService.StartFreeTrial(pd, "skin_pet_001_charge"));
                Assert.AreEqual("skin_pet_001_charge", pd.EffectiveSkinOf("pet_001"));
                Assert.IsTrue(ShopLiveOpsService.IsTrialActiveForPet(pd.Raw, "pet_001"));
                Assert.IsFalse(ShopLiveOpsService.CanStartFreeTrial(pd, "skin_pet_001_charge"), "同一皮肤不可重复免费试穿");
                var trialed = ShopLiveOpsService.ConsumeTrialAfterBattle(pd, new List<string> { "pet_001" });
                Assert.IsNotNull(trialed);
                Assert.AreEqual("skin_pet_001_charge", trialed.Id);
                Assert.IsTrue(string.IsNullOrEmpty(pd.EffectiveSkinOf("pet_001")), "试穿 1 局结束应自动卸下");

                // 拥有 1 / 3 / 5 套皮肤里程碑与战力提升
                pd.Raw.OwnedSkins.Add("skin_pet_001_charge");
                int power1 = pd.CurrentTeamPower();
                Assert.Greater(power1, power0, "收集 1 套皮肤应全局提升阵容战力");
                Assert.IsTrue(ShopLiveOpsService.CanClaimSkinMilestone(pd, 0));
                var m0 = ShopLiveOpsService.ClaimSkinMilestone(pd, 0);
                Assert.IsTrue(m0.Ok);
                Assert.AreEqual(100, m0.Lingyu);
                Assert.IsFalse(ShopLiveOpsService.ClaimSkinMilestone(pd, 0).Ok, "里程碑严禁重复领取");

                pd.Raw.OwnedSkins.Add("skin_pet_003_moonvine");
                pd.Raw.OwnedSkins.Add("skin_pet_005_dawn");
                var b3 = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw);
                Assert.AreEqual(3, b3.OwnedCount);
                Assert.AreEqual(0.045, b3.AtkPct, 1e-6);
                Assert.AreEqual(0.02, b3.ComboBonusPct, 1e-6);
                Assert.IsFalse(b3.HasHonorTitle);

                pd.Raw.OwnedSkins.Add("skin_pet_007_opera");
                pd.Raw.OwnedSkins.Add("skin_pet_009_temple");
                var b5 = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw);
                Assert.AreEqual(5, b5.OwnedCount);
                Assert.AreEqual(0.075, b5.AtkPct, 1e-6);
                Assert.AreEqual(0.04, b5.CounterBonusPct, 1e-6);
                Assert.IsTrue(b5.HasHonorTitle);

                // 2. 每日免费/广告/特惠 & 每周十连/五行箱/通天宝库（50F 7折 = 154 通天币）
                Assert.IsTrue(ShopLiveOpsService.ClaimDailyFreeBundle(pd).Ok);
                Assert.IsFalse(ShopLiveOpsService.ClaimDailyFreeBundle(pd).Ok);
                Assert.IsTrue(ShopLiveOpsService.ClaimDailyAdBundle(pd).Ok);
                Assert.IsTrue(ShopLiveOpsService.ClaimDailyAdBundle(pd).Ok);
                Assert.IsFalse(ShopLiveOpsService.ClaimDailyAdBundle(pd).Ok, "每日广告礼包限 2 次");
                Assert.IsTrue(ShopLiveOpsService.BuyDailyDealBundle(pd).Ok);
                Assert.IsTrue(ShopLiveOpsService.BuyWeeklyTenPullBundle(pd).Ok);
                Assert.IsTrue(ShopLiveOpsService.BuyWeeklyElementBox(pd, "fire").Ok);
                Assert.AreEqual(154, ShopLiveOpsService.WeeklyTowerTreasureCost(pd), "通天塔 50 层应享 7 折 154 通天币");
                Assert.IsTrue(ShopLiveOpsService.BuyWeeklyTowerTreasure(pd).Ok);

                // 3. 三大场景触发器 + 每日 1 次防骚扰护栏 + KillSwitch
                pd.Raw.OwnedSkins.Clear();
                pd.Raw.ShopOps = new ShopLiveOpsData();
                pd.Raw.Stars["stage_1_1"] = 3;
                pd.Raw.Stars["stage_1_2"] = 3;
                pd.Raw.Stars["stage_1_3"] = 3;
                long t0 = 1_780_000_000_000L;
                Assert.AreEqual(LiveOfferKind.NewbieSkin, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0));
                ShopLiveOpsService.MarkOfferAutoShown(pd, LiveOfferKind.NewbieSkin, t0);
                // 同日达到 MaxAutoPopupsPerDay=1 上限，即使连败 2 次也绝不二次强弹
                ShopLiveOpsService.RecordStageOutcome(pd, "stage_1_4", false);
                ShopLiveOpsService.RecordStageOutcome(pd, "stage_1_4", false);
                Assert.AreEqual(LiveOfferKind.None, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0 + 60_000L), "单日上限 1 次必须阻断二次强弹");

                // 购买新人皮肤礼后应解锁并自动穿戴
                var newbieGrant = ShopLiveOpsService.ClaimNewbieSkinOffer(pd, "skin_pet_001_charge", viaAd: false);
                Assert.IsTrue(newbieGrant.Ok);
                Assert.IsTrue(pd.IsSkinOwned("skin_pet_001_charge"));
                Assert.AreEqual("skin_pet_001_charge", pd.EquippedSkinOf("pet_001"));

                // 模拟次日重置弹出配额后，应命中五行破局锦囊；打开 KillSwitch 后立停
                pd.Raw.ShopOps.PopupCountToday = 0;
                Assert.AreEqual(LiveOfferKind.StuckCounter, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0 + 120_000L));
                ShopLiveOpsService.Config.KillSwitch = true;
                Assert.AreEqual(LiveOfferKind.None, ShopLiveOpsService.EvaluatePendingHomeTrigger(pd, t0 + 120_000L));
                ShopLiveOpsService.Config.KillSwitch = false;

                // 4. 持久化 2h 破境典藏倒计时与「关窗后全活动可重开」入口解析
                foreach (var st in BalanceDatabase.Instance.Root.Stages)
                    if (st.Chapter == 1) pd.Raw.Stars[st.Id] = 3;
                long vRem0 = ShopLiveOpsService.VaultOfferRemainingMs(pd, t0 + 120_000L, startIfPending: true);
                Assert.AreEqual(2L * 3600L * 1000L, vRem0, "首次激活破境典藏应启动 2 小时倒计时");
                long vRem5s = ShopLiveOpsService.VaultOfferRemainingMs(pd, t0 + 125_000L, startIfPending: false);
                Assert.AreEqual(vRem0 - 5000L, vRem5s, "5 秒后倒计时应精确递减 5000ms");

                // 即使当日自动弹窗已达上限，首页常驻入口与商店重开列表仍完整保留所有活跃活动
                pd.Raw.ShopOps.PopupCountToday = ShopLiveOpsService.Config.MaxAutoPopupsPerDay;
                var homeEntry = ShopLiveOpsService.ResolveHomeActiveOffer(pd, t0 + 125_000L);
                Assert.AreEqual(LiveOfferKind.StuckCounter, homeEntry.kind, "领完新人首礼且连败2次时首页应展示破局礼重开入口");
                var reopenList = ShopLiveOpsService.GetActiveReopenableOffers(pd, t0 + 125_000L);
                Assert.IsTrue(reopenList.Contains(LiveOfferKind.StuckCounter) && reopenList.Contains(LiveOfferKind.MilestoneVault),
                    "珍宝阁可重开列表应同时包含所有未领活跃活动");

                // 5. SaveData 序列化与迁移往返完整保留 ShopOps（含持久化倒计时时间戳）
                string json = SaveMigration.Serialize(pd.Raw);
                var restored = SaveMigration.ParseJson(json);
                Assert.IsNotNull(restored?.ShopOps);
                Assert.IsTrue(restored.ShopOps.NewbieOfferClaimed);
                Assert.AreEqual("stage_1_4", restored.ShopOps.ConsecutiveFailStage);
                Assert.AreEqual(2, restored.ShopOps.ConsecutiveFailCount);
                Assert.AreEqual("vault_ch1", restored.ShopOps.VaultOfferId);
                Assert.AreEqual(pd.Raw.ShopOps.VaultOfferExpireMs, restored.ShopOps.VaultOfferExpireMs);
            }
            finally
            {
                ShopLiveOpsService.Config = prevCfg;
            }
        }

        [Test]
        public void Team_PlacePetAtTeamSlot_SupportsDirectReplaceSwapAndDeploy()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // 初始 5 只满编，先再解锁第 6、7 只候选灵宠
            var extras = new List<string>();
            for (int i = 0; i < db.Root.Pets.Count && extras.Count < 2; i++)
            {
                string pid = db.Root.Pets[i].Id;
                if (!pd.IsOwned(pid))
                {
                    Assert.IsTrue(pd.UnlockPet(pid));
                    extras.Add(pid);
                }
            }
            Assert.AreEqual(2, extras.Count);
            Assert.AreEqual(5, pd.Team.Count);

            // 1. 满员态：从候选池直拖到普通槽位（slot 2）→ 原位精准替换，其余 4 位顺序完全不变
            string prevSlot2 = pd.Team[2];
            string prevLeader = pd.Team[0];
            var rep = pd.PlacePetAtTeamSlot(extras[0], 2);
            Assert.IsTrue(rep.Changed);
            Assert.AreEqual(PlayerData.TeamPlaceKind.Replaced, rep.Kind);
            Assert.AreEqual(2, rep.TargetSlot);
            Assert.AreEqual(prevSlot2, rep.ReplacedPetId);
            Assert.IsFalse(rep.LeaderChanged);
            Assert.AreEqual(extras[0], pd.Team[2]);
            Assert.AreEqual(prevLeader, pd.Team[0]);
            Assert.IsFalse(pd.IsInTeam(prevSlot2));

            // 2. 满员态：从候选池直拖到中路队长位（slot 0）→ 原位替换并触发队长变更
            var repLeader = pd.PlacePetAtTeamSlot(extras[1], 0);
            Assert.IsTrue(repLeader.Changed);
            Assert.AreEqual(PlayerData.TeamPlaceKind.Replaced, repLeader.Kind);
            Assert.AreEqual(0, repLeader.TargetSlot);
            Assert.AreEqual(prevLeader, repLeader.ReplacedPetId);
            Assert.IsTrue(repLeader.LeaderChanged);
            Assert.AreEqual(extras[1], pd.Team[0]);

            // 3. 已上阵灵宠拖到队长位（slot 2 → slot 0）→ 原位互换并晋升队长
            string cur0 = pd.Team[0];
            string cur2 = pd.Team[2];
            var swap = pd.PlacePetAtTeamSlot(cur2, 0);
            Assert.IsTrue(swap.Changed);
            Assert.AreEqual(PlayerData.TeamPlaceKind.Swapped, swap.Kind);
            Assert.AreEqual(0, swap.TargetSlot);
            Assert.IsTrue(swap.LeaderChanged);
            Assert.AreEqual(cur2, pd.Team[0]);
            Assert.AreEqual(cur0, pd.Team[2]);

            // 4. 同槽位拖放 → 无变更
            var same = pd.PlacePetAtTeamSlot(cur2, 0);
            Assert.IsFalse(same.Changed);

            // 5. 未满员态：先卸下 1 只（剩 4 只），把未上阵宠拖到空槽位（slot 4）→ 直接上阵
            Assert.IsTrue(pd.RemoveFromTeam(pd.Team[4]));
            Assert.AreEqual(4, pd.Team.Count);
            var add = pd.PlacePetAtTeamSlot(prevLeader, 4);
            Assert.IsTrue(add.Changed);
            Assert.AreEqual(PlayerData.TeamPlaceKind.Added, add.Kind);
            Assert.AreEqual(4, add.TargetSlot);
            Assert.AreEqual(5, pd.Team.Count);
            Assert.AreEqual(prevLeader, pd.Team[4]);
        }
    }
}
