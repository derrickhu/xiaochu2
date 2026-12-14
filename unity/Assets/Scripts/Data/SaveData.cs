using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PetTower.Data
{
    /// <summary>
    /// 线上 petTower_save_v2 v10 存档结构（与 src/game/playerSave.ts 逐字段 100% 对齐）。
    /// 所有模型带 JsonExtensionData，跨 PixiJS / Unity 客户端往返零字段丢失。
    /// </summary>
    public sealed class OwnedPetData
    {
        [JsonProperty("level")] public int Level = 1;
        [JsonProperty("star")] public int Star = 1;
        [JsonProperty("shards")] public int Shards = 0;
        [JsonProperty("imprints")] public List<string> Imprints;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class DailyStateData
    {
        [JsonProperty("date")] public string Date = "";
        [JsonProperty("realmRuns")] public int RealmRuns = 0;
        [JsonProperty("questProgress")] public Dictionary<string, int> QuestProgress = new Dictionary<string, int>();
        [JsonProperty("questClaimed")] public List<string> QuestClaimed = new List<string>();
        [JsonProperty("firstWinDate")] public string FirstWinDate = "";
        [JsonProperty("adUsage")] public Dictionary<string, int> AdUsage = new Dictionary<string, int>();

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class CheckinStateData
    {
        [JsonProperty("lastDate")] public string LastDate = "";
        [JsonProperty("streak")] public int Streak = 0;
        [JsonProperty("totalDays")] public int TotalDays = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class TowerStateData
    {
        [JsonProperty("bestFloor")] public int BestFloor = 0;
        [JsonProperty("runFloor")] public int RunFloor = 1;
        [JsonProperty("runHpPct")] public double RunHpPct = 1.0;
        [JsonProperty("runCharges")] public Dictionary<string, int> RunCharges = new Dictionary<string, int>();
        [JsonProperty("runEnded")] public bool RunEnded = false;
        [JsonProperty("resetDate")] public string ResetDate = "";
        [JsonProperty("resetsUsed")] public int ResetsUsed = 0;
        [JsonProperty("claimedMilestones")] public List<int> ClaimedMilestones = new List<int>();
        [JsonProperty("runBlesses")] public Dictionary<string, int> RunBlesses = new Dictionary<string, int>();
        [JsonProperty("runReachedFloor")] public int RunReachedFloor = 0;
        [JsonProperty("coins")] public int Coins = 0;
        [JsonProperty("coinDate")] public string CoinDate = "";
        [JsonProperty("coinBaseToday")] public int CoinBaseToday = 0;
        [JsonProperty("legacy")] public Dictionary<string, int> Legacy = new Dictionary<string, int>();
        [JsonProperty("runRerollsLeft")] public int RunRerollsLeft = 0;
        [JsonProperty("exchangeUsed")] public Dictionary<string, int> ExchangeUsed = new Dictionary<string, int>();
        [JsonProperty("runPaths")] public List<string> RunPaths = new List<string>();
        [JsonProperty("runPathsFloor")] public int RunPathsFloor = 0;
        [JsonProperty("runPathKind")] public string RunPathKind = "";

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class StaminaStateData
    {
        [JsonProperty("value")] public int Value = 100;
        [JsonProperty("lastRegenMs")] public long LastRegenMs = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class GameClubStateData
    {
        [JsonProperty("syncDate")] public string SyncDate = "";
        [JsonProperty("joined")] public bool Joined = false;
        [JsonProperty("seen")] public bool Seen = false;
        [JsonProperty("dayLikes")] public int DayLikes = 0;
        [JsonProperty("dayComments")] public int DayComments = 0;
        [JsonProperty("dayPosts")] public int DayPosts = 0;
        [JsonProperty("totalLikes")] public int TotalLikes = 0;
        [JsonProperty("totalComments")] public int TotalComments = 0;
        [JsonProperty("totalPosts")] public int TotalPosts = 0;
        [JsonProperty("onceClaimedMask")] public int OnceClaimedMask = 0;
        [JsonProperty("dailyClaimedMask")] public int DailyClaimedMask = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class RankStateData
    {
        [JsonProperty("likeDate")] public string LikeDate = "";
        [JsonProperty("dailyLikes")] public int DailyLikes = 0;
        [JsonProperty("likedIds")] public List<string> LikedIds = new List<string>();
        [JsonProperty("towerMask")] public int TowerMask = 0;
        [JsonProperty("stageMask")] public int StageMask = 0;
        [JsonProperty("powerMask")] public int PowerMask = 0;
        [JsonProperty("codexMask")] public int CodexMask = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class ShopLiveOpsData
    {
        [JsonProperty("skinMilestoneMask")] public int SkinMilestoneMask = 0;
        [JsonProperty("skinTrialId")] public string SkinTrialId = "";
        [JsonProperty("skinTrialUses")] public int SkinTrialUses = 0;
        [JsonProperty("trialClaimedSkins")] public List<string> TrialClaimedSkins = new List<string>();
        [JsonProperty("dailyDate")] public string DailyDate = "";
        [JsonProperty("dailyFreeClaimed")] public bool DailyFreeClaimed = false;
        [JsonProperty("dailyAdBundleCount")] public int DailyAdBundleCount = 0;
        [JsonProperty("dailyDealClaimed")] public bool DailyDealClaimed = false;
        [JsonProperty("weeklyKey")] public string WeeklyKey = "";
        [JsonProperty("weeklyTenPullClaimed")] public bool WeeklyTenPullClaimed = false;
        [JsonProperty("weeklyElementBoxCount")] public int WeeklyElementBoxCount = 0;
        [JsonProperty("weeklyTowerBoxClaimed")] public bool WeeklyTowerBoxClaimed = false;
        [JsonProperty("newbieOfferStartMs")] public long NewbieOfferStartMs = 0;
        [JsonProperty("newbieOfferClaimed")] public bool NewbieOfferClaimed = false;
        [JsonProperty("newbieTier2Claimed")] public bool NewbieTier2Claimed = false;
        [JsonProperty("newbieSelectedSkin")] public string NewbieSelectedSkin = "";
        [JsonProperty("lastPopupDate")] public string LastPopupDate = "";
        [JsonProperty("popupCountToday")] public int PopupCountToday = 0;
        [JsonProperty("triggerCooldowns")] public Dictionary<string, long> TriggerCooldowns = new Dictionary<string, long>();
        [JsonProperty("consecutiveFailStage")] public string ConsecutiveFailStage = "";
        [JsonProperty("consecutiveFailCount")] public int ConsecutiveFailCount = 0;
        [JsonProperty("offerClaimedIds")] public List<string> OfferClaimedIds = new List<string>();
        [JsonProperty("vaultOfferId")] public string VaultOfferId = "";
        [JsonProperty("vaultOfferExpireMs")] public long VaultOfferExpireMs = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class CatchupStateData
    {
        [JsonProperty("firstSeenMs")] public long FirstSeenMs = 0;
        [JsonProperty("cohortId")] public int CohortId = 0;
        [JsonProperty("graduated")] public bool Graduated = false;
        [JsonProperty("graduationClaimed")] public bool GraduationClaimed = false;
        [JsonProperty("goalClaimedMask")] public int GoalClaimedMask = 0;
        [JsonProperty("weeklyRewardClaimedWeek")] public string WeeklyRewardClaimedWeek = "";
        [JsonProperty("assistDate")] public string AssistDate = "";
        [JsonProperty("assistFreeUsed")] public int AssistFreeUsed = 0;
        [JsonProperty("assistAdUsed")] public int AssistAdUsed = 0;
        [JsonProperty("activeAssistPetId")] public string ActiveAssistPetId = "";
        [JsonProperty("activeAssistLevel")] public int ActiveAssistLevel = 0;
        [JsonProperty("activeAssistStar")] public int ActiveAssistStar = 0;
        [JsonProperty("activeAssistOwnerName")] public string ActiveAssistOwnerName = "";
        [JsonProperty("activeAssistOwnerId")] public string ActiveAssistOwnerId = "";

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class DescentStateData
    {
        [JsonProperty("date")] public string Date = "";
        [JsonProperty("dailyWins")] public int DailyWins = 0;
        [JsonProperty("firstClearedKeys")] public List<string> FirstClearedKeys = new List<string>();
        [JsonProperty("bestTurns")] public Dictionary<string, int> BestTurns = new Dictionary<string, int>();
        [JsonProperty("speedMedals")] public List<string> SpeedMedals = new List<string>();

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class WeeklyCupStateData
    {
        [JsonProperty("weekKey")] public string WeekKey = "";
        [JsonProperty("bestScore")] public int BestScore = 0;
        [JsonProperty("claimedMask")] public int ClaimedMask = 0;
        [JsonProperty("runs")] public int Runs = 0;
        [JsonProperty("crowns")] public int Crowns = 0;
        [JsonProperty("crownedWeeks")] public List<string> CrownedWeeks = new List<string>();

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class SavedTeamDeckData
    {
        [JsonProperty("name")] public string Name = "";
        [JsonProperty("team")] public List<string> Team = new List<string>();
        [JsonProperty("petAssists")] public Dictionary<string, string> PetAssists = new Dictionary<string, string>();

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class ElementTowerStateData
    {
        [JsonProperty("bestFloors")] public Dictionary<string, int> BestFloors = new Dictionary<string, int>();
        [JsonProperty("clearedTotal")] public int ClearedTotal = 0;

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }

    public sealed class SaveData
    {
        public const int CurrentVersion = 10;

        [JsonProperty("version")] public int Version = CurrentVersion;
        [JsonProperty("coins")] public int Coins = 0;
        [JsonProperty("lingyu")] public int Lingyu = 0;
        [JsonProperty("tickets")] public int Tickets = 0;
        [JsonProperty("gachaSinceHigh")] public int GachaSinceHigh = 0;
        [JsonProperty("gachaSinceUr")] public int GachaSinceUr = 0;
        [JsonProperty("universalShards")] public int UniversalShards = 0;
        [JsonProperty("imprintEssence")] public int ImprintEssence = 0;
        [JsonProperty("exp")] public int Exp = 0;
        [JsonProperty("stars")] public Dictionary<string, int> Stars = new Dictionary<string, int>();
        [JsonProperty("team")] public List<string> Team = new List<string>();
        [JsonProperty("ownedPets")] public Dictionary<string, OwnedPetData> OwnedPets = new Dictionary<string, OwnedPetData>();
        [JsonProperty("pendingShards")] public Dictionary<string, int> PendingShards = new Dictionary<string, int>();
        [JsonProperty("recruitedCount")] public int RecruitedCount = 0;
        [JsonProperty("codexRewarded")] public int CodexRewarded = 0;
        [JsonProperty("sidebarRewardDate")] public string SidebarRewardDate = "";
        [JsonProperty("desktopShortcutClaimed")] public bool DesktopShortcutClaimed = false;
        [JsonProperty("videoShareRewardDate")] public string VideoShareRewardDate = "";
        [JsonProperty("daily")] public DailyStateData Daily = new DailyStateData();
        [JsonProperty("checkin")] public CheckinStateData Checkin = new CheckinStateData();
        [JsonProperty("tower")] public TowerStateData Tower = new TowerStateData();
        [JsonProperty("stamina")] public StaminaStateData Stamina = new StaminaStateData();
        [JsonProperty("tutorial")] public Dictionary<string, bool> Tutorial = new Dictionary<string, bool>();
        [JsonProperty("homeChapter")] public int HomeChapter = 0;
        [JsonProperty("homeStageId")] public string HomeStageId = "";
        [JsonProperty("ownedSkins")] public List<string> OwnedSkins = new List<string>();
        [JsonProperty("equippedSkins")] public Dictionary<string, string> EquippedSkins = new Dictionary<string, string>();
        [JsonProperty("skinAdWatched")] public Dictionary<string, int> SkinAdWatched = new Dictionary<string, int>();
        [JsonProperty("gameClub")] public GameClubStateData GameClub = new GameClubStateData();
        [JsonProperty("rank")] public RankStateData Rank = new RankStateData();
        [JsonProperty("shopOps")] public ShopLiveOpsData ShopOps = new ShopLiveOpsData();
        [JsonProperty("catchup")] public CatchupStateData Catchup = new CatchupStateData();
        [JsonProperty("descent")] public DescentStateData Descent = new DescentStateData();
        [JsonProperty("petAssists")] public Dictionary<string, string> PetAssists = new Dictionary<string, string>();
        [JsonProperty("weeklyCup")] public WeeklyCupStateData WeeklyCup = new WeeklyCupStateData();
        [JsonProperty("activeDeckIndex")] public int ActiveDeckIndex = 0;
        [JsonProperty("teamDecks")] public List<SavedTeamDeckData> TeamDecks = new List<SavedTeamDeckData>();
        [JsonProperty("claimedTrialBanners")] public List<string> ClaimedTrialBanners = new List<string>();
        [JsonProperty("elementTower")] public ElementTowerStateData ElementTower = new ElementTowerStateData();

        [JsonExtensionData] public Dictionary<string, JToken> ExtraFields;
    }
}
