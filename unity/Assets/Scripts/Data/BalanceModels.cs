using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace PetTower.Data
{
    public sealed class BalanceRoot
    {
        [JsonProperty("meta")] public BalanceMeta Meta;
        [JsonProperty("cloud")] public CloudBalanceConfig Cloud;
        [JsonProperty("combat")] public CombatConfig Combat;
        [JsonProperty("economy")] public EconomyConfig Economy;
        [JsonProperty("growth")] public GrowthConfig Growth;
        [JsonProperty("roles")] public Dictionary<string, PetRoleProfile> Roles;
        [JsonProperty("rarities")] public RaritiesConfig Rarities;
        [JsonProperty("passives")] public PassivesConfig Passives;
        [JsonProperty("stageTypes")] public Dictionary<string, StageTypeDef> StageTypes;
        [JsonProperty("dropTables")] public Dictionary<string, DropTableDef> DropTables;
        [JsonProperty("mechanics")] public Dictionary<string, MechanicDef> Mechanics;
        [JsonProperty("skillTiers")] public SkillTiersConfig SkillTiers;
        [JsonProperty("defaults")] public DefaultsConfig Defaults;
        [JsonProperty("petSkins")] public List<PetSkinDef> PetSkins;
        [JsonProperty("gachaBanner")] public GachaBannerDef GachaBanner;
        [JsonProperty("checkin")] public CheckinConfig Checkin;
        [JsonProperty("dailyQuests")] public DailyQuestsConfig DailyQuests;
        [JsonProperty("secretRealm")] public SecretRealmConfig SecretRealm;
        [JsonProperty("tower")] public TowerBalanceConfig Tower;
        [JsonProperty("adPlacements")] public Dictionary<string, AdPlacementDef> AdPlacements;
        [JsonProperty("adRewardMult")] public int AdRewardMult = 2;
        [JsonProperty("eliteMode")] public EliteModeConfig EliteMode;
        [JsonProperty("mobs")] public List<EnemyDef> Mobs;
        [JsonProperty("pets")] public List<PetDef> Pets;
        [JsonProperty("skills")] public List<SkillDef> Skills;
        [JsonProperty("stages")] public List<StageDef> Stages;
    }

    public sealed class BalanceMeta
    {
        [JsonProperty("exportSchemaVersion")] public int ExportSchemaVersion;
        [JsonProperty("baseGameKey")] public string BaseGameKey;
        [JsonProperty("petCount")] public int PetCount;
        [JsonProperty("skillCount")] public int SkillCount;
        [JsonProperty("stageCount")] public int StageCount;
        [JsonProperty("chapterCount")] public int ChapterCount;
    }

    public sealed class CloudBalanceConfig
    {
        [JsonProperty("backendBaseUrl")] public string BackendBaseUrl;
        [JsonProperty("backendPathPrefix")] public string BackendPathPrefix;
        [JsonProperty("analyticsIngestPath")] public string AnalyticsIngestPath;
        [JsonProperty("baseGameKey")] public string BaseGameKey;
        [JsonProperty("cloudSyncSchemaVersion")] public int CloudSyncSchemaVersion;
        [JsonProperty("cdnBaseUrl")] public string CdnBaseUrl;
        [JsonProperty("cdnFilePrefix")] public string CdnFilePrefix;
        [JsonProperty("wxAppId")] public string WxAppId;
        [JsonProperty("adUnits")] public Dictionary<string, AdUnitPlatformConfig> AdUnits;
        [JsonProperty("shareTitles")] public ShareTitlesConfig ShareTitles;
        [JsonProperty("shareImageDefault")] public string ShareImageDefault;
        [JsonProperty("subscribeTemplates")] public Dictionary<string, List<string>> SubscribeTemplates;
    }

    public sealed class AdUnitPlatformConfig
    {
        [JsonProperty("rewarded")] public string Rewarded;
        [JsonProperty("banner")] public string Banner;
        [JsonProperty("interstitial")] public string Interstitial;
    }

    public sealed class ShareTitlesConfig
    {
        [JsonProperty("appMessage")] public string AppMessage;
        [JsonProperty("timeline")] public string Timeline;
    }

    public sealed class ComboTierDef
    {
        [JsonProperty("from")] public int From;
        [JsonProperty("to")] public int To;
        [JsonProperty("perCombo")] public double PerCombo;
    }

    public sealed class SkillChargeConfig
    {
        [JsonProperty("sameOrb")] public double SameOrb;
        [JsonProperty("otherOrb")] public double OtherOrb;
        [JsonProperty("turnBase")] public double TurnBase;
        [JsonProperty("perTurnBaseline")] public double PerTurnBaseline;
        [JsonProperty("turnCapMult")] public double TurnCapMult;
        [JsonProperty("startPct")] public double StartPct;
        [JsonProperty("hasteChargePct")] public double HasteChargePct;
    }

    public sealed class CompPenaltyTuning
    {
        [JsonProperty("wideCount")] public int WideCount;
        [JsonProperty("wideAtkMult")] public double WideAtkMult;
        [JsonProperty("narrowCount")] public int NarrowCount;
        [JsonProperty("narrowReduction")] public double NarrowReduction;
    }

    public sealed class GateTuningConfig
    {
        [JsonProperty("compPenalty")] public CompPenaltyTuning CompPenalty;
    }

    public sealed class DamageGatesConfig
    {
        [JsonProperty("tuning")] public GateTuningConfig Tuning;
        [JsonProperty("voidPierceMatchCount")] public int VoidPierceMatchCount;
        [JsonProperty("voidPierceMult")] public double VoidPierceMult;
    }

    public sealed class PetTagsConfig
    {
        [JsonProperty("killerMult")] public double KillerMult;
        [JsonProperty("resistPerPet")] public double ResistPerPet;
        [JsonProperty("bondTier2")] public double BondTier2;
        [JsonProperty("bondTier3")] public double BondTier3;
        [JsonProperty("bondBonusCap")] public double BondBonusCap;
    }

    public sealed class CombatConfig
    {
        [JsonProperty("boardCols")] public int BoardCols;
        [JsonProperty("boardRows")] public int BoardRows;
        [JsonProperty("dragTimeLimit")] public double DragTimeLimit;
        [JsonProperty("dragTimeMin")] public double DragTimeMin;
        [JsonProperty("dragTimeMax")] public double DragTimeMax;
        [JsonProperty("minMatch")] public int MinMatch;
        [JsonProperty("matchCountMultiplier")] public Dictionary<string, double> MatchCountMultiplier;
        [JsonProperty("comboTiers")] public List<ComboTierDef> ComboTiers;
        [JsonProperty("counterMultiplier")] public double CounterMultiplier;
        [JsonProperty("counteredMultiplier")] public double CounteredMultiplier;
        [JsonProperty("skillCounterMultiplier")] public double SkillCounterMultiplier;
        [JsonProperty("skillCounteredMultiplier")] public double SkillCounteredMultiplier;
        [JsonProperty("skillComboBaseline")] public int SkillComboBaseline;
        [JsonProperty("skillComboFactorMin")] public double SkillComboFactorMin;
        [JsonProperty("skillComboFactorMax")] public double SkillComboFactorMax;
        [JsonProperty("critChance")] public double CritChance;
        [JsonProperty("critBase")] public double CritBase;
        [JsonProperty("damageReductionCap")] public double DamageReductionCap;
        [JsonProperty("healBonusCap")] public double HealBonusCap;
        [JsonProperty("defenseScale")] public double DefenseScale;
        [JsonProperty("heroBaseHp")] public int HeroBaseHp;
        [JsonProperty("rcvPerHeartOrb")] public double RcvPerHeartOrb;
        [JsonProperty("elements")] public List<string> Elements;
        [JsonProperty("orbTypes")] public List<string> OrbTypes;
        [JsonProperty("elementCounters")] public Dictionary<string, string> ElementCounters;
        [JsonProperty("skillCharge")] public SkillChargeConfig SkillCharge;
        [JsonProperty("damageGates")] public DamageGatesConfig DamageGates;
        [JsonProperty("petTags")] public PetTagsConfig PetTags;
    }

    public sealed class EconomyConfig
    {
        [JsonProperty("coin")] public CoinEconomyConfig Coin;
        [JsonProperty("exp")] public ExpEconomyConfig Exp;
        [JsonProperty("recruit")] public RecruitEconomyConfig Recruit;
        [JsonProperty("starUpShards")] public Dictionary<string, int> StarUpShards;
        [JsonProperty("stamina")] public StaminaEconomyConfig Stamina;
        [JsonProperty("gacha")] public GachaEconomyConfig Gacha;
        [JsonProperty("universal")] public UniversalEconomyConfig Universal;
        [JsonProperty("milestone")] public MilestoneEconomyConfig Milestone;
        [JsonProperty("defeat")] public DefeatEconomyConfig Defeat;
        [JsonProperty("shop")] public ShopEconomyConfig Shop;
    }

    public sealed class CoinEconomyConfig
    {
        [JsonProperty("stageBase")] public double StageBase;
        [JsonProperty("chapterGrowth")] public double ChapterGrowth;
        [JsonProperty("perStarBonus")] public double PerStarBonus;
        [JsonProperty("repeatClearPct")] public double RepeatClearPct;
    }

    public sealed class ExpEconomyConfig
    {
        [JsonProperty("chapterGrowth")] public double ChapterGrowth;
        [JsonProperty("perStarBonus")] public double PerStarBonus;
        [JsonProperty("postCh16SoftCapChapter")] public double PostCh16SoftCapChapter;
        [JsonProperty("postCh16ChapterGrowth")] public double PostCh16ChapterGrowth;
    }

    public sealed class RecruitEconomyConfig
    {
        [JsonProperty("basePrice")] public double BasePrice;
        [JsonProperty("priceGrowth")] public double PriceGrowth;
        [JsonProperty("priceCapMultiplier")] public double PriceCapMultiplier;
        [JsonProperty("duplicateShards")] public int DuplicateShards;
    }

    public sealed class StaminaEconomyConfig
    {
        [JsonProperty("baseMax")] public int BaseMax;
        [JsonProperty("perChapterBonus")] public int PerChapterBonus;
        [JsonProperty("regenSeconds")] public int RegenSeconds;
        [JsonProperty("freeChapters")] public int FreeChapters;
        [JsonProperty("adRefill")] public int AdRefill;
        [JsonProperty("checkinBonus")] public int CheckinBonus;
    }

    public sealed class GachaEconomyConfig
    {
        [JsonProperty("starterLingyu")] public int StarterLingyu;
        [JsonProperty("singleCost")] public int SingleCost;
        [JsonProperty("tenCost")] public int TenCost;
        [JsonProperty("pitySSR")] public int PitySsr = 50;
        [JsonProperty("pityUR")] public int PityUr = 100;
        [JsonProperty("tenPullFloorRarity")] public int TenPullFloorRarity = 2;
        [JsonProperty("duplicateShards")] public Dictionary<string, int> DuplicateShards;
        [JsonProperty("duplicateUniversal")] public Dictionary<string, int> DuplicateUniversal;
    }

    public sealed class ShopEconomyConfig
    {
        [JsonProperty("packSize")] public int PackSize = 10;
        [JsonProperty("shardPackCost")] public Dictionary<string, int> ShardPackCost;
        [JsonProperty("universalPackCost")] public int UniversalPackCost = 1800;
        [JsonProperty("universalPackSize")] public int UniversalPackSize = 20;
    }

    public sealed class UniversalEconomyConfig
    {
        [JsonProperty("exchangeRate")] public Dictionary<string, int> ExchangeRate;
        [JsonProperty("stageEliteBase")] public double StageEliteBase;
        [JsonProperty("dailyAllClear")] public int DailyAllClear = 6;
        [JsonProperty("towerMilestone")] public int TowerMilestone = 12;
    }

    public sealed class MilestoneEconomyConfig
    {
        [JsonProperty("firstClearLingyu")] public int FirstClearLingyu;
        [JsonProperty("bossFirstClearLingyu")] public int BossFirstClearLingyu;
        [JsonProperty("codexEvery")] public int CodexEvery;
        [JsonProperty("codexLingyu")] public int CodexLingyu;
    }

    public sealed class DefeatEconomyConfig
    {
        [JsonProperty("expRefundPct")] public double ExpRefundPct;
    }

    public sealed class StatBlock
    {
        [JsonProperty("atk")] public double Atk;
        [JsonProperty("hp")] public double Hp;
        [JsonProperty("rcv")] public double Rcv;
    }

    public sealed class NullableStatBlock
    {
        [JsonProperty("atk")] public double? Atk;
        [JsonProperty("hp")] public double? Hp;
        [JsonProperty("rcv")] public double? Rcv;
    }

    public sealed class StarProfile
    {
        [JsonProperty("star")] public int Star;
        [JsonProperty("baseMult")] public StatBlock BaseMult;
        [JsonProperty("growthMult")] public StatBlock GrowthMult;
        [JsonProperty("maxLevel")] public int MaxLevel;
        [JsonProperty("skillTier")] public int SkillTier;
    }

    public sealed class PetExpGrowthSegment
    {
        [JsonProperty("untilLevel")] public int UntilLevel;
        [JsonProperty("growth")] public double Growth;
    }

    public sealed class PetGrowthConfig
    {
        [JsonProperty("defaultMaxLevel")] public int DefaultMaxLevel;
        [JsonProperty("expBase")] public double ExpBase;
        [JsonProperty("expGrowth")] public double ExpGrowth;
        [JsonProperty("expGrowthSegments")] public List<PetExpGrowthSegment> ExpGrowthSegments;
    }

    public sealed class EnemyGrowthConfig
    {
        [JsonProperty("chapterGrowthHp")] public double ChapterGrowthHp;
        [JsonProperty("hpScale")] public double HpScale;
        [JsonProperty("atkScale")] public double AtkScale = 1.0;
        [JsonProperty("chapterGrowthAtk")] public double ChapterGrowthAtk;
        [JsonProperty("chapterGrowthDef")] public double ChapterGrowthDef;
        [JsonProperty("initialAttackCountdown")] public int InitialAttackCountdown;
    }

    public sealed class TutorialGraceDef
    {
        [JsonProperty("hp")] public double Hp;
        [JsonProperty("atk")] public double Atk;
    }

    public sealed class NoviceMercyConfig
    {
        [JsonProperty("stageIds")] public List<string> StageIds;
        [JsonProperty("guardianSavesPerBattle")] public int GuardianSavesPerBattle;
        [JsonProperty("guardianRestorePct")] public double GuardianRestorePct;
    }

    public sealed class GrowthConfig
    {
        [JsonProperty("pet")] public PetGrowthConfig Pet;
        [JsonProperty("enemy")] public EnemyGrowthConfig Enemy;
        [JsonProperty("maxPetStar")] public int MaxPetStar;
        [JsonProperty("starProfiles")] public Dictionary<string, StarProfile> StarProfiles;
        [JsonProperty("tutorialGrace")] public Dictionary<string, TutorialGraceDef> TutorialGrace;
        [JsonProperty("noviceMercy")] public NoviceMercyConfig NoviceMercy;
    }

    public sealed class PetRoleProfile
    {
        [JsonProperty("role")] public string Role;
        [JsonProperty("name")] public string Name;
        [JsonProperty("color")] public int Color;
        [JsonProperty("base")] public StatBlock Base;
        [JsonProperty("growth")] public StatBlock Growth;
    }

    public sealed class RarityDef
    {
        [JsonProperty("tier")] public int Tier;
        [JsonProperty("code")] public string Code;
        [JsonProperty("name")] public string Name;
        [JsonProperty("color")] public int Color;
        [JsonProperty("statMult")] public double StatMult;
        [JsonProperty("gachaRate")] public double GachaRate;
    }

    public sealed class RaritiesConfig
    {
        [JsonProperty("profiles")] public Dictionary<string, RarityDef> Profiles;
        [JsonProperty("skillPower")] public Dictionary<string, double> SkillPower;
        [JsonProperty("passivePower")] public Dictionary<string, double> PassivePower;
        [JsonProperty("attribPower")] public Dictionary<string, double> AttribPower;
    }

    public sealed class PassiveLayerEffectDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("base")] public double Base;
        [JsonProperty("stat")] public string Stat;
        [JsonProperty("count")] public int Count;
        [JsonProperty("requireRole")] public string RequireRole;
        [JsonProperty("requireElement")] public string RequireElement;
    }

    public sealed class PassiveLayerDef
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("effect")] public PassiveLayerEffectDef Effect;
    }

    public sealed class StarEffectLayerDef
    {
        [JsonProperty("star")] public int Star;
        [JsonProperty("name")] public string Name;
        [JsonProperty("attrib")] public string Attrib;
        [JsonProperty("base")] public double Base;
    }

    public sealed class UnlockRequirementDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("level")] public int Level;
        [JsonProperty("star")] public int Star;
    }

    public sealed class SkillMasteryMilestoneDef
    {
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("requirement")] public UnlockRequirementDef Requirement;
        [JsonProperty("effectPct")] public double EffectPct;
    }

    public sealed class PassivesConfig
    {
        [JsonProperty("roleL0")] public Dictionary<string, PassiveLayerDef> RoleL0;
        [JsonProperty("roleLadder")] public Dictionary<string, List<PassiveLayerDef>> RoleLadder;
        [JsonProperty("roleStarEffects")] public Dictionary<string, List<StarEffectLayerDef>> RoleStarEffects;
        [JsonProperty("skillMasteryMilestones")] public List<SkillMasteryMilestoneDef> SkillMasteryMilestones;
        [JsonProperty("passiveL0UnlockLevel")] public int PassiveL0UnlockLevel;
        [JsonProperty("passiveLadderUnlockLevels")] public List<int> PassiveLadderUnlockLevels;
    }

    public sealed class StageTypeDef
    {
        [JsonProperty("type")] public string Type;
        [JsonProperty("name")] public string Name;
        [JsonProperty("color")] public int Color;
        [JsonProperty("staminaCost")] public int StaminaCost;
        [JsonProperty("coinMult")] public double CoinMult;
        [JsonProperty("expMult")] public double ExpMult;
        [JsonProperty("shardMult")] public double ShardMult;
    }

    public sealed class DropTableDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("expBase")] public double ExpBase;
    }

    public sealed class MechanicDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("axis")] public string Axis;
        [JsonProperty("name")] public string Name;
        [JsonProperty("desc")] public string Desc;
        [JsonProperty("uiHint")] public string UiHint;
        [JsonProperty("sealOrbs")] public int SealOrbs;
        [JsonProperty("sealColumns")] public int SealColumns;
        [JsonProperty("noHeartHeal")] public bool NoHeartHeal;
        [JsonProperty("banElement")] public string BanElement;
        [JsonProperty("compPenalty")] public bool CompPenalty;
        [JsonProperty("counterTags")] public List<string> CounterTags;
    }

    public sealed class SkillTierBonusDef
    {
        [JsonProperty("effectPct")] public double EffectPct;
        [JsonProperty("cdDelta")] public int CdDelta;
    }

    public sealed class SkillStarOverrideDef
    {
        [JsonProperty("effectMult")] public double? EffectMult;
        [JsonProperty("cdDelta")] public int? CdDelta;
        [JsonProperty("desc")] public string Desc;
    }

    public sealed class SkillTiersConfig
    {
        [JsonProperty("bonus")] public Dictionary<string, SkillTierBonusDef> Bonus;
        [JsonProperty("starOverrides")] public Dictionary<string, Dictionary<string, SkillStarOverrideDef>> StarOverrides;
    }

    public sealed class MapPointDef
    {
        [JsonProperty("x")] public float X;
        [JsonProperty("y")] public float Y;
    }

    public sealed class FeatureGateDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("requiresStageId")] public string RequiresStageId;
        [JsonProperty("noticeFlag")] public string NoticeFlag;
        [JsonProperty("notice")] public string Notice;
    }

    public sealed class DefaultsConfig
    {
        [JsonProperty("team")] public List<string> Team;
        [JsonProperty("teamSize")] public int TeamSize;
        [JsonProperty("initialPetLevel")] public int InitialPetLevel;
        [JsonProperty("initialPetStar")] public int InitialPetStar;
        [JsonProperty("chapterRewardPet")] public Dictionary<string, string> ChapterRewardPet;
        [JsonProperty("creatureIdMigration")] public Dictionary<string, string> CreatureIdMigration;
        [JsonProperty("stageStarMigration")] public Dictionary<string, string> StageStarMigration;
        [JsonProperty("chapterNames")] public Dictionary<string, string> ChapterNames;
        [JsonProperty("chapterMapPath")] public List<MapPointDef> ChapterMapPath;
        [JsonProperty("chapterMapBundledByCount")] public Dictionary<string, List<MapPointDef>> ChapterMapBundledByCount;
        [JsonProperty("featureGates")] public Dictionary<string, FeatureGateDef> FeatureGates;
        [JsonProperty("skinAdCost")] public int SkinAdCost;
        [JsonProperty("sidebarLingyuReward")] public int SidebarLingyuReward = 30;
        [JsonProperty("awakenedPetIds")] public List<string> AwakenedPetIds;
    }

    public sealed class PetSkinDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("petId")] public string PetId;
        [JsonProperty("name")] public string Name;
        [JsonProperty("priceLingyu")] public int PriceLingyu;
        [JsonProperty("tagline")] public string Tagline;
        [JsonProperty("blurb")] public string Blurb;
        [JsonProperty("portraitPath")] public string PortraitPath;
        [JsonProperty("bodyPath")] public string BodyPath;
        [JsonProperty("theme")] public string Theme;
        [JsonProperty("collectAtkPct")] public double CollectAtkPct = 0.015;
        [JsonProperty("collectHpPct")] public double CollectHpPct = 0.015;
        [JsonProperty("perkId")] public string PerkId;
        [JsonProperty("perkName")] public string PerkName;
        [JsonProperty("perkDesc")] public string PerkDesc;
    }

    public sealed class RewardBundleDef
    {
        [JsonProperty("coins")] public int Coins;
        [JsonProperty("lingyu")] public int Lingyu;
        [JsonProperty("exp")] public int Exp;
        [JsonProperty("stamina")] public int Stamina;
        [JsonProperty("tickets")] public int Tickets;
        [JsonProperty("shards")] public int Shards;
        [JsonProperty("shardElement")] public string ShardElement;
        [JsonProperty("universal")] public int Universal;
    }

    public sealed class GachaBannerDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("featuredUr")] public string FeaturedUr;
        [JsonProperty("featuredSsr")] public List<string> FeaturedSsr;
        [JsonProperty("featuredTierShare")] public double FeaturedTierShare = 0.5;
    }

    public sealed class CheckinDayDef
    {
        [JsonProperty("day")] public int Day;
        [JsonProperty("reward")] public RewardBundleDef Reward;
        [JsonProperty("highlight")] public bool Highlight;
    }

    public sealed class CheckinConfig
    {
        [JsonProperty("cycleDays")] public int CycleDays = 7;
        [JsonProperty("days")] public List<CheckinDayDef> Days;
    }

    public sealed class DailyQuestDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("trigger")] public string Trigger;
        [JsonProperty("target")] public int Target;
        [JsonProperty("threshold")] public int Threshold;
        [JsonProperty("activity")] public int Activity;
        [JsonProperty("reward")] public RewardBundleDef Reward;
    }

    public sealed class ActivityChestDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("need")] public int Need;
        [JsonProperty("reward")] public RewardBundleDef Reward;
    }

    public sealed class DailyQuestsConfig
    {
        [JsonProperty("activityCap")] public int ActivityCap = 100;
        [JsonProperty("firstWinMult")] public double FirstWinMult = 1.5;
        [JsonProperty("quests")] public List<DailyQuestDef> Quests;
        [JsonProperty("chests")] public List<ActivityChestDef> Chests;
    }

    public sealed class RealmHighScaleMax
    {
        [JsonProperty("lingyu")] public int Lingyu;
        [JsonProperty("coins")] public int Coins;
        [JsonProperty("difficulty")] public double Difficulty;
        [JsonProperty("starTurnLimit")] public int StarTurnLimit;
    }

    public sealed class SecretRealmBaseConfig
    {
        [JsonProperty("dailyRuns")] public int DailyRuns = 3;
        [JsonProperty("weekendDays")] public List<int> WeekendDays;
        [JsonProperty("dropTableId")] public string DropTableId;
        [JsonProperty("highScaleMin")] public int HighScaleMin = 8;
        [JsonProperty("highScaleMaxReward")] public RealmHighScaleMax HighScaleMaxReward;
    }

    public sealed class RealmTierDef
    {
        [JsonProperty("tier")] public int Tier;
        [JsonProperty("name")] public string Name;
        [JsonProperty("unlockChapter")] public int UnlockChapter;
        [JsonProperty("scaleChapter")] public int ScaleChapter;
        [JsonProperty("difficulty")] public double Difficulty;
        [JsonProperty("starTurnLimit")] public int StarTurnLimit;
        [JsonProperty("lingyu")] public int Lingyu;
        [JsonProperty("coins")] public int Coins;
        [JsonProperty("dynamicScale")] public bool DynamicScale;
    }

    public sealed class RealmDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("element")] public string Element;
        [JsonProperty("name")] public string Name;
        [JsonProperty("hint")] public string Hint;
        [JsonProperty("waveMobs")] public List<string> WaveMobs;
    }

    public sealed class SecretRealmConfig
    {
        [JsonProperty("config")] public SecretRealmBaseConfig Config;
        [JsonProperty("tiers")] public List<RealmTierDef> Tiers;
        [JsonProperty("realms")] public List<RealmDef> Realms;
    }

    public sealed class TowerCoreConfig
    {
        [JsonProperty("healPctPerFloor")] public double HealPctPerFloor = 0.02;
        [JsonProperty("healPctPerGuard")] public double HealPctPerGuard = 0.15;
        [JsonProperty("minCarryHpPct")] public double MinCarryHpPct = 0.08;
        [JsonProperty("checkpointEvery")] public int CheckpointEvery = 5;
        [JsonProperty("milestoneEvery")] public int MilestoneEvery = 10;
        [JsonProperty("dailyResets")] public int DailyResets = 2;
        [JsonProperty("freeResets")] public int FreeResets = 1;
        [JsonProperty("floorsPerChapter")] public int FloorsPerChapter = 8;
        [JsonProperty("difficultyBase")] public double DifficultyBase = 0.90;
        [JsonProperty("difficultyGrowth")] public double DifficultyGrowth = 1.033;
        [JsonProperty("milestoneDifficultyMult")] public double MilestoneDifficultyMult = 1.25;
        [JsonProperty("starTurnLimit")] public int StarTurnLimit = 12;
        [JsonProperty("wavesPerFloor")] public int WavesPerFloor = 2;
        [JsonProperty("dropTableId")] public string DropTableId = "dt_trial_normal";
        [JsonProperty("battleDropPct")] public double BattleDropPct = 0.2;
        [JsonProperty("battleUniversalPct")] public double BattleUniversalPct = 0.0;
    }

    public sealed class TowerCoinConfig
    {
        [JsonProperty("perFloor")] public int PerFloor = 2;
        [JsonProperty("perBreakthrough")] public int PerBreakthrough = 3;
        [JsonProperty("perGuardFirstClear")] public int PerGuardFirstClear = 30;
        [JsonProperty("dailyBaseCapMult")] public int DailyBaseCapMult = 3;
        [JsonProperty("dailyBaseCapFloor")] public int DailyBaseCapFloor = 30;
    }

    public sealed class TowerBlessDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("category")] public string Category;
        [JsonProperty("tier")] public string Tier;
        [JsonProperty("maxStacks")] public int MaxStacks;
        [JsonProperty("element")] public string Element;
        [JsonProperty("descs")] public List<string> Descs;

        public string DescAt(int stacks)
        {
            if (Descs == null || Descs.Count == 0) return "";
            int idx = Math.Max(0, Math.Min(Descs.Count - 1, stacks - 1));
            return Descs[idx];
        }
    }

    public sealed class TowerLegacyNodeDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("line")] public string Line;
        [JsonProperty("costs")] public List<int> Costs;
        [JsonProperty("tag")] public string Tag;
        [JsonProperty("descs")] public List<string> Descs;

        public string DescAt(int level)
        {
            if (Descs == null || Descs.Count == 0) return "";
            int idx = Math.Max(0, Math.Min(Descs.Count - 1, level - 1));
            return Descs[idx];
        }
    }

    public sealed class TowerExchangeDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("cost")] public int Cost;
        [JsonProperty("dailyLimit")] public int DailyLimit;
        [JsonProperty("reward")] public RewardBundleDef Reward;
    }

    public sealed class TowerFloorKindDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("name")] public string Name;
        [JsonProperty("badge")] public string Badge;
        [JsonProperty("summary")] public string Summary;
        [JsonProperty("payoff")] public string Payoff;
        [JsonProperty("combat")] public bool Combat;
        [JsonProperty("difficultyMult")] public double DifficultyMult = 1.0;
        [JsonProperty("extraWaves")] public int ExtraWaves;
        [JsonProperty("coinBonus")] public int CoinBonus;
        [JsonProperty("richBless")] public bool RichBless;
    }

    public sealed class TowerEventEffectDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("pct")] public double Pct;
        [JsonProperty("count")] public int Count;
        [JsonProperty("hpCost")] public double HpCost;
        [JsonProperty("winChance")] public double WinChance;
        [JsonProperty("amount")] public int Amount;
        [JsonProperty("coins")] public int Coins;
    }

    public sealed class TowerEventDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("text")] public string Text;
        [JsonProperty("effect")] public TowerEventEffectDef Effect;
        [JsonProperty("weight")] public int Weight;
    }

    public sealed class TowerBalanceConfig
    {
        [JsonProperty("config")] public TowerCoreConfig Config;
        [JsonProperty("coin")] public TowerCoinConfig Coin;
        [JsonProperty("restHealPct")] public double RestHealPct = 0.25;
        [JsonProperty("branchFromFloor")] public int BranchFromFloor = 4;
        [JsonProperty("blessTierWeight")] public Dictionary<string, double> BlessTierWeight;
        [JsonProperty("blessGuardTierBoost")] public Dictionary<string, double> BlessGuardTierBoost;
        [JsonProperty("blesses")] public List<TowerBlessDef> Blesses;
        [JsonProperty("legacyLineNames")] public Dictionary<string, string> LegacyLineNames;
        [JsonProperty("legacyLineHints")] public Dictionary<string, string> LegacyLineHints;
        [JsonProperty("legacyNodes")] public List<TowerLegacyNodeDef> LegacyNodes;
        [JsonProperty("exchanges")] public List<TowerExchangeDef> Exchanges;
        [JsonProperty("floorKinds")] public Dictionary<string, TowerFloorKindDef> FloorKinds;
        [JsonProperty("events")] public List<TowerEventDef> Events;
    }

    public sealed class AdPlacementDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("dailyLimit")] public int DailyLimit;
        [JsonProperty("gatedElsewhere")] public bool GatedElsewhere;
    }

    public sealed class EliteModeConfig
    {
        [JsonProperty("unlockStars")] public int UnlockStars = 3;
        [JsonProperty("difficultyMult")] public double DifficultyMult = 1.35;
        [JsonProperty("idSuffix")] public string IdSuffix = "_elite";
        [JsonProperty("starTurnLimitBonus")] public int StarTurnLimitBonus = 2;
    }

    public sealed class SkillTraitDef
    {
        [JsonProperty("type")] public string Type;
        [JsonProperty("element")] public string Element;
        [JsonProperty("vs")] public string Vs;
        [JsonProperty("pct")] public double Pct;
        [JsonProperty("skillId")] public string SkillId;
        [JsonProperty("cdDelta")] public int? CdDelta;
        [JsonProperty("effectPctBonus")] public double? EffectPctBonus;
        [JsonProperty("convertCountBonus")] public int? ConvertCountBonus;
    }

    public sealed class PetTagsDef
    {
        [JsonProperty("killerElement")] public string KillerElement;
        [JsonProperty("bondTags")] public List<string> BondTags;
        [JsonProperty("resist")] public string Resist;
    }

    public sealed class LeaderEffectDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("stat")] public string Stat;
        [JsonProperty("element")] public string Element;
        [JsonProperty("threshold")] public double Threshold;
        [JsonProperty("matchCount")] public int MatchCount;
        [JsonProperty("count")] public int Count;
    }

    public sealed class LeaderSkillInfo
    {
        [JsonProperty("name")] public string Name;
        [JsonProperty("effect")] public LeaderEffectDef Effect;
        [JsonProperty("value")] public double Value;
        [JsonProperty("text")] public string Text;
    }

    public sealed class PetDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("element")] public string Element;
        [JsonProperty("rarity")] public int Rarity;
        [JsonProperty("role")] public string Role;
        [JsonProperty("statProfile")] public NullableStatBlock StatProfile;
        [JsonProperty("growthProfile")] public NullableStatBlock GrowthProfile;
        [JsonProperty("skillId")] public string SkillId;
        [JsonProperty("skillTraits")] public List<SkillTraitDef> SkillTraits;
        [JsonProperty("tags")] public PetTagsDef Tags;
        [JsonProperty("leaderSkill")] public LeaderSkillInfo LeaderSkill;
    }

    public sealed class SkillEffectDef
    {
        [JsonProperty("kind")] public string Kind;
        [JsonProperty("source")] public string Source;
        [JsonProperty("multiplier")] public double Multiplier;
        [JsonProperty("hits")] public int Hits;
        [JsonProperty("pct")] public double Pct;
        [JsonProperty("turns")] public int Turns;
        [JsonProperty("seconds")] public double Seconds;
        [JsonProperty("mult")] public double? Mult;
        [JsonProperty("reduction")] public double? Reduction;
        [JsonProperty("status")] public string Status;
        [JsonProperty("stack")] public string Stack;
        [JsonProperty("element")] public string Element;
        [JsonProperty("to")] public string To;
        [JsonProperty("from")] public string From;
        [JsonProperty("count")] public int Count;
        [JsonProperty("shape")] public string Shape;
        [JsonProperty("releaseVfx")] public string ReleaseVfx;
        [JsonProperty("amount")] public int Amount;
        [JsonProperty("unsealBoard")] public bool UnsealBoard;
        [JsonProperty("cleanseTeam")] public bool CleanseTeam;
        [JsonProperty("onlyIfDamaged")] public bool OnlyIfDamaged;
        [JsonProperty("applyDefense")] public bool? ApplyDefense;
        [JsonProperty("applyDmgBuff")] public bool? ApplyDmgBuff;
        [JsonProperty("applyEnemyReduction")] public bool? ApplyEnemyReduction;
        [JsonProperty("applyCounter")] public bool? ApplyCounter;
        [JsonProperty("atkMult")] public double AtkMult;
        [JsonProperty("threshold")] public double Threshold;
        [JsonProperty("need")] public int Need;
        [JsonProperty("thresholdPct")] public double ThresholdPct;
        [JsonProperty("hpThresholdPct")] public double HpThresholdPct;
        [JsonProperty("colors")] public List<string> Colors;
        [JsonProperty("heartCount")] public int HeartCount;
        [JsonProperty("unlockBoard")] public bool UnlockBoard;
        [JsonProperty("unshroudBoard")] public bool UnshroudBoard;
        [JsonProperty("cdOverride")] public int CdOverride;
        [JsonProperty("transformTitle")] public string TransformTitle;
        [JsonProperty("transformSkillId")] public string TransformSkillId;

        public SkillEffectDef Clone()
        {
            var copy = (SkillEffectDef)MemberwiseClone();
            if (Colors != null) copy.Colors = new List<string>(Colors);
            return copy;
        }
    }

    public sealed class SkillDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("desc")] public string Desc;
        [JsonProperty("category")] public string Category;
        [JsonProperty("cd")] public int Cd;
        [JsonProperty("owner")] public string Owner;
        [JsonProperty("trigger")] public string Trigger;
        [JsonProperty("target")] public string Target;
        [JsonProperty("vfx")] public string Vfx;
        [JsonProperty("effects")] public List<SkillEffectDef> Effects;
        [JsonProperty("tags")] public List<string> Tags;
        [JsonProperty("basePower")] public double BasePower;
    }

    public sealed class EnemyPhaseDef
    {
        [JsonProperty("hpThreshold")] public double HpThreshold;
        [JsonProperty("label")] public string Label;
        [JsonProperty("atkMult")] public double? AtkMult;
        [JsonProperty("attackInterval")] public int? AttackInterval;
        [JsonProperty("addSkillIds")] public List<string> AddSkillIds;
        [JsonProperty("onEnterSkillId")] public string OnEnterSkillId;
    }

    public sealed class EnemyDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("name")] public string Name;
        [JsonProperty("element")] public string Element;
        [JsonProperty("baseHp")] public double BaseHp;
        [JsonProperty("baseAtk")] public double BaseAtk;
        [JsonProperty("baseDef")] public double BaseDef;
        [JsonProperty("attackInterval")] public int AttackInterval;
        [JsonProperty("displayTier")] public string DisplayTier;
        [JsonProperty("skillIds")] public List<string> SkillIds;
        [JsonProperty("image")] public string Image;
        [JsonProperty("creatureId")] public string CreatureId;
        [JsonProperty("tier")] public string Tier;
        [JsonProperty("phases")] public List<EnemyPhaseDef> Phases;
    }

    public sealed class ResolvedWaveDef
    {
        [JsonProperty("def")] public EnemyDef Def;
        [JsonProperty("bossDropPetId")] public string BossDropPetId;
    }

    public sealed class StageDef
    {
        [JsonProperty("id")] public string Id;
        [JsonProperty("chapter")] public int Chapter;
        [JsonIgnore] public double? ChapterFloat;
        [JsonIgnore] public double EffectiveChapter => ChapterFloat ?? Chapter;
        [JsonProperty("enemyHpMult")] public double EnemyHpMult = 1.0;
        [JsonProperty("index")] public int Index;
        [JsonProperty("name")] public string Name;
        [JsonProperty("element")] public string Element;
        [JsonProperty("type")] public string Type;
        [JsonProperty("dropTableId")] public string DropTableId;
        [JsonProperty("difficulty")] public double Difficulty;
        [JsonProperty("isBoss")] public bool IsBoss;
        [JsonProperty("starTurnLimit")] public int StarTurnLimit;
        [JsonProperty("mechanics")] public List<string> Mechanics;
        [JsonProperty("hintTags")] public List<string> HintTags;
        [JsonProperty("hintText")] public string HintText;
        [JsonProperty("displayLabel")] public string DisplayLabel;
        [JsonProperty("waves")] public List<ResolvedWaveDef> Waves;
    }
}
