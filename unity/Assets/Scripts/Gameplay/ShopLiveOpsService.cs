using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public enum SkinThemeKind
    {
        Crimson, // 风格 A · 赤焰朱金（霸业战旗）
        Moon,    // 风格 B · 月华银霜（秘境星穹）
        Jade,    // 风格 C · 云霞青瓷（仙宫雅韵）
        InkGold, // 风格 D · 玄墨鎏金（国潮戏韵）
    }

    public enum LiveOfferKind
    {
        None,
        NewbieSkin,     // 初遇仙礼 · 灵宠换新装（首通1-3触发，72h倒计时 + 免费试穿1局）
        StuckCounter,   // 五行破局锦囊（同关连败2次触发，精准送弱点克制属性碎片）
        MilestoneVault, // 破境典藏礼（首通章节Boss/首抽UR触发，2h限时高价值锚定）
    }

    public struct SkinVisualMeta
    {
        public SkinThemeKind Theme;
        public string ThemeKey;
        public string ThemeTitle;
        public double CollectAtkPct;
        public double CollectHpPct;
        public string PerkId;
        public string PerkName;
        public string PerkShortTag;
        public string PerkCompactTag;
        public string PerkDesc;
    }

    public struct SkinCollectionBonus
    {
        public int OwnedCount;
        public int TotalCount;
        public double AtkPct;        // e.g. 0.015 * owned (max +7.5%)
        public double HpPct;         // e.g. 0.015 * owned (max +7.5%)
        public double ComboBonusPct; // +2% at >= 3 skins
        public double CounterBonusPct; // +4% at >= 5 skins
        public bool HasHonorTitle;   // 5 skins -> 排行榜专属称号「霓裳仙尊」

        public double AtkMult => 1.0 + AtkPct;
        public double HpMult => 1.0 + HpPct;
    }

    /// <summary>局内战斗皮肤收集全局增益 + 上阵灵宠穿戴/试穿皮肤轻战术祝福快照。</summary>
    public sealed class SkinCombatMods
    {
        public double CollectionAtkMult = 1.0;
        public double CollectionHpMult = 1.0;
        public double ComboBonusPct = 0.0;
        public double CounterBonusPct = 0.0;
        public HashSet<string> ActivePerks = new HashSet<string>();
        public Dictionary<string, string> PetPerkMap = new Dictionary<string, string>();

        public static SkinCombatMods Empty() => new SkinCombatMods();

        public bool HasPerk(string perkId) => !string.IsNullOrEmpty(perkId) && ActivePerks != null && ActivePerks.Contains(perkId);

        public bool IsPetPerkActive(string petId, string perkId) =>
            !string.IsNullOrEmpty(petId) && PetPerkMap != null && PetPerkMap.TryGetValue(petId, out var p) && p == perkId;

        public static SkinCombatMods FromPlayerData(PlayerData pd, BalanceDatabase db = null)
        {
            if (pd == null || pd.Raw == null) return Empty();
            db = db ?? BalanceDatabase.Instance;
            var col = ShopLiveOpsService.ComputeCollectionBonus(pd.Raw, db);
            var mods = new SkinCombatMods
            {
                CollectionAtkMult = col.AtkMult,
                CollectionHpMult = col.HpMult,
                ComboBonusPct = col.ComboBonusPct,
                CounterBonusPct = col.CounterBonusPct,
            };
            var team = pd.Team;
            if (team != null)
            {
                for (int i = 0; i < team.Count; i++)
                {
                    string pid = team[i];
                    string sid = ShopLiveOpsService.EffectiveSkinOf(pd.Raw, pid, db);
                    if (string.IsNullOrEmpty(sid)) continue;
                    var sk = db.GetSkin(sid);
                    if (sk == null) continue;
                    var meta = ShopLiveOpsService.ResolveSkinMeta(sk);
                    if (!string.IsNullOrEmpty(meta.PerkId))
                    {
                        mods.ActivePerks.Add(meta.PerkId);
                        mods.PetPerkMap[pid] = meta.PerkId;
                    }
                }
            }
            return mods;
        }
    }

    public struct SkinMilestoneDef
    {
        public int Index;
        public int RequiredCount;
        public string Title;
        public int Lingyu;
        public int Tickets;
        public int UniversalShards;
        public string BonusLabel;
    }

    public struct BundleGrantResult
    {
        public bool Ok;
        public string FailReason;
        public int Coins;
        public int Lingyu;
        public int Exp;
        public int Stamina;
        public int Tickets;
        public int UniversalShards;
        public string PetShardPetId;
        public int PetShards;
        public string UnlockedSkinId;
    }

    /// <summary>
    /// 远程热更活动配置（严格遵循 liveops-event-and-config 安全契约：schemaVersion / timezone / minClientVersion / killSwitch）。
    /// 无版号阶段默认走纯 IAA（灵玉特惠 + 激励视频双轨），同时预留 IapPriceCny 字段供未来持版号一键切换混变。
    /// </summary>
    public sealed class LiveOpsOfferConfig
    {
        public int SchemaVersion = 1;
        public string Timezone = "+08:00";
        public string MinClientVersion = "2.14.0";
        public bool KillSwitch = false;
        public int MaxAutoPopupsPerDay = 1;
        public int TriggerCooldownHours = 24;
        // 通关 1-2 即开启初遇仙礼（72h 窗口），覆盖首局 15 分钟真实黄金留存窗
        public int NewbieTriggerStages = 2;
        public int NewbieDurationHours = 72;
        public int NewbieSkinPriceLingyu = 180;
        public int NewbieSkinOrigLingyu = 500;
        public int NewbieSkinAdCost = 2;
        public int NewbieSkinIapCny = 6;
        public int StuckFailThreshold = 2;
        public int StuckPackPriceLingyu = 120;
        public int StuckPackOrigLingyu = 300;
        public int StuckPackAdCost = 1;
        public int StuckPackIapCny = 1;
        public int VaultPackPriceLingyu = 280;
        public int VaultPackOrigLingyu = 560;
        public int VaultPackAdCost = 3;
        public int VaultPackIapCny = 18;
    }

    /// <summary>
    /// 商店多风格特惠礼包 + 霓裳皮肤图鉴/局内轻祝福/免费试穿 + 场景触发式限时活动核心服务。
    /// 纯确定性可单测，零硬编码敏感凭证，与 SaveMigration / BattleController / ShopView / LiveOfferModalView 统一协同。
    /// </summary>
    public static class ShopLiveOpsService
    {
        public static LiveOpsOfferConfig Config { get; set; } = new LiveOpsOfferConfig();

        public const int DailyAdBundleLimit = 2;
        public const int WeeklyElementBoxLimit = 2;

        /// <summary>破境典藏礼仅在关键大章里程碑触发（共 5 档，避免 16 章反复刷取导致经济失衡）。</summary>
        public static readonly int[] VaultMilestoneChapters = { 1, 3, 6, 10, 14 };

        public static readonly SkinMilestoneDef[] SkinMilestones =
        {
            new SkinMilestoneDef
            {
                Index = 0, RequiredCount = 1, Title = "初试霓裳",
                Lingyu = 100, Tickets = 0, UniversalShards = 15,
                BonusLabel = "灵玉×100 · 万能碎片×15",
            },
            new SkinMilestoneDef
            {
                Index = 1, RequiredCount = 3, Title = "云锦华章",
                Lingyu = 0, Tickets = 3, UniversalShards = 25,
                BonusLabel = "召唤券×3 · 万能碎片×25 · 连击增伤+2%",
            },
            new SkinMilestoneDef
            {
                Index = 2, RequiredCount = 5, Title = "霓裳仙尊",
                Lingyu = 300, Tickets = 0, UniversalShards = 40,
                BonusLabel = "灵玉×300 · 万能碎片×40 · 克制+4% · 专属称号",
            },
        };

        // ════════════ 1. 皮肤风格元数据 & 图鉴全局增益 ════════════

        public static SkinVisualMeta ResolveSkinMeta(PetSkinDef skin)
        {
            string id = skin?.Id ?? "";
            double atkPct = skin != null && skin.CollectAtkPct > 0 ? skin.CollectAtkPct : 0.015;
            double hpPct = skin != null && skin.CollectHpPct > 0 ? skin.CollectHpPct : 0.015;

            switch (id)
            {
                case "skin_pet_001_charge":
                    return new SkinVisualMeta
                    {
                        Theme = SkinThemeKind.Crimson, ThemeKey = "crimson", ThemeTitle = "赤焰朱金",
                        CollectAtkPct = atkPct, CollectHpPct = hpPct,
                        PerkId = "crimson_shield", PerkName = "赤旗先登", PerkShortTag = "赤旗", PerkCompactTag = "开局护盾+5%",
                        PerkDesc = "首回合全队获 5% 最大生命护盾",
                    };
                case "skin_pet_003_moonvine":
                    return new SkinVisualMeta
                    {
                        Theme = SkinThemeKind.Moon, ThemeKey = "moon", ThemeTitle = "月华银霜",
                        CollectAtkPct = atkPct, CollectHpPct = hpPct,
                        PerkId = "moon_charge", PerkName = "银月连弦", PerkShortTag = "银月", PerkCompactTag = "木消+1充能",
                        PerkDesc = "4+ 木珠消除自身额外 +1 技能充能",
                    };
                case "skin_pet_005_dawn":
                    return new SkinVisualMeta
                    {
                        Theme = SkinThemeKind.Jade, ThemeKey = "jade", ThemeTitle = "云霞青瓷",
                        CollectAtkPct = atkPct, CollectHpPct = hpPct,
                        PerkId = "jade_heal", PerkName = "桃霞润灵", PerkShortTag = "桃霞", PerkCompactTag = "心珠回血+6%",
                        PerkDesc = "消除心珠回复生命额外 +6%",
                    };
                case "skin_pet_007_opera":
                    return new SkinVisualMeta
                    {
                        Theme = SkinThemeKind.InkGold, ThemeKey = "inkgold", ThemeTitle = "玄墨鎏金",
                        CollectAtkPct = atkPct, CollectHpPct = hpPct,
                        PerkId = "inkgold_crit", PerkName = "戏韵惊鸿", PerkShortTag = "戏韵", PerkCompactTag = "连击暴击+4%",
                        PerkDesc = "3+ 连击本回合全队暴击率 +4%",
                    };
                case "skin_pet_009_temple":
                    return new SkinVisualMeta
                    {
                        Theme = SkinThemeKind.Crimson, ThemeKey = "crimson", ThemeTitle = "赤焰朱金",
                        CollectAtkPct = atkPct, CollectHpPct = hpPct,
                        PerkId = "temple_guard", PerkName = "镇岳神甲", PerkShortTag = "镇岳", PerkCompactTag = "首击减伤6%",
                        PerkDesc = "每波首回合受到伤害降低 6%",
                    };
                default:
                    return new SkinVisualMeta
                    {
                        Theme = ParseTheme(skin?.Theme),
                        ThemeKey = ThemeToKey(ParseTheme(skin?.Theme)),
                        ThemeTitle = ThemeToTitle(ParseTheme(skin?.Theme)),
                        CollectAtkPct = atkPct,
                        CollectHpPct = hpPct,
                        PerkId = skin?.PerkId ?? "",
                        PerkName = string.IsNullOrEmpty(skin?.PerkName) ? "仙裳赐福" : skin.PerkName,
                        PerkShortTag = "霓裳",
                        PerkCompactTag = "专属局内特效",
                        PerkDesc = string.IsNullOrEmpty(skin?.PerkDesc) ? "穿戴触发专属战斗流光特效" : skin.PerkDesc,
                    };
            }
        }

        public static SkinThemeKind ParseTheme(string key)
        {
            switch (key)
            {
                case "moon": return SkinThemeKind.Moon;
                case "jade": return SkinThemeKind.Jade;
                case "inkgold": return SkinThemeKind.InkGold;
                default: return SkinThemeKind.Crimson;
            }
        }

        public static string ThemeToKey(SkinThemeKind t)
        {
            switch (t)
            {
                case SkinThemeKind.Moon: return "moon";
                case SkinThemeKind.Jade: return "jade";
                case SkinThemeKind.InkGold: return "inkgold";
                default: return "crimson";
            }
        }

        public static string ThemeToTitle(SkinThemeKind t)
        {
            switch (t)
            {
                case SkinThemeKind.Moon: return "月华银霜";
                case SkinThemeKind.Jade: return "云霞青瓷";
                case SkinThemeKind.InkGold: return "玄墨鎏金";
                default: return "赤焰朱金";
            }
        }

        public static SkinCollectionBonus ComputeCollectionBonus(SaveData save, BalanceDatabase db = null)
        {
            db = db ?? BalanceDatabase.Instance;
            int total = db.Root.PetSkins?.Count ?? 5;
            if (save == null || save.OwnedSkins == null || save.OwnedSkins.Count == 0)
            {
                return new SkinCollectionBonus { OwnedCount = 0, TotalCount = total };
            }

            double atk = 0;
            double hp = 0;
            int valid = 0;
            var seen = new HashSet<string>();
            for (int i = 0; i < save.OwnedSkins.Count; i++)
            {
                string sid = save.OwnedSkins[i];
                if (string.IsNullOrEmpty(sid) || !seen.Add(sid)) continue;
                var def = db.GetSkin(sid);
                if (def == null) continue;
                var meta = ResolveSkinMeta(def);
                atk += meta.CollectAtkPct;
                hp += meta.CollectHpPct;
                valid++;
            }
            return new SkinCollectionBonus
            {
                OwnedCount = valid,
                TotalCount = total,
                AtkPct = atk,
                HpPct = hp,
                ComboBonusPct = valid >= 3 ? 0.02 : 0.0,
                CounterBonusPct = valid >= 5 ? 0.04 : 0.0,
                HasHonorTitle = valid >= 5,
            };
        }

        // ════════════ 2. 霓裳收集里程碑（1 / 3 / 5 套） ════════════

        public static ShopLiveOpsData EnsureShopOps(SaveData save)
        {
            if (save.ShopOps == null) save.ShopOps = new ShopLiveOpsData();
            var ops = save.ShopOps;
            if (ops.TrialClaimedSkins == null) ops.TrialClaimedSkins = new List<string>();
            if (ops.TriggerCooldowns == null) ops.TriggerCooldowns = new Dictionary<string, long>();
            if (ops.OfferClaimedIds == null) ops.OfferClaimedIds = new List<string>();

            string today = DailyReset.LocalDateKey();
            if (!string.Equals(ops.DailyDate, today, StringComparison.Ordinal))
            {
                ops.DailyDate = today;
                ops.DailyFreeClaimed = false;
                ops.DailyAdBundleCount = 0;
                ops.DailyDealClaimed = false;
            }
            if (!string.Equals(ops.LastPopupDate, today, StringComparison.Ordinal))
            {
                ops.LastPopupDate = today;
                ops.PopupCountToday = 0;
            }
            string wk = CurrentWeekKey();
            if (!string.Equals(ops.WeeklyKey, wk, StringComparison.Ordinal))
            {
                ops.WeeklyKey = wk;
                ops.WeeklyTenPullClaimed = false;
                ops.WeeklyElementBoxCount = 0;
                ops.WeeklyTowerBoxClaimed = false;
            }
            return ops;
        }

        public static string CurrentWeekKey(DateTime? nowLocal = null)
        {
            var dt = nowLocal ?? DateTime.Now;
            var cal = System.Globalization.CultureInfo.InvariantCulture.Calendar;
            int week = cal.GetWeekOfYear(dt, System.Globalization.CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Monday);
            return $"{dt.Year}-W{week:00}";
        }

        public static bool IsSkinMilestoneClaimed(PlayerData pd, int idx)
        {
            if (idx < 0 || idx >= SkinMilestones.Length) return false;
            var ops = EnsureShopOps(pd.Raw);
            return (ops.SkinMilestoneMask & (1 << idx)) != 0;
        }

        public static bool CanClaimSkinMilestone(PlayerData pd, int idx)
        {
            if (idx < 0 || idx >= SkinMilestones.Length) return false;
            if (IsSkinMilestoneClaimed(pd, idx)) return false;
            int owned = ComputeCollectionBonus(pd.Raw).OwnedCount;
            return owned >= SkinMilestones[idx].RequiredCount;
        }

        public static int CountClaimableSkinMilestones(PlayerData pd)
        {
            int cnt = 0;
            for (int i = 0; i < SkinMilestones.Length; i++)
                if (CanClaimSkinMilestone(pd, i)) cnt++;
            return cnt;
        }

        public static BundleGrantResult ClaimSkinMilestone(PlayerData pd, int idx)
        {
            if (!CanClaimSkinMilestone(pd, idx))
                return new BundleGrantResult { Ok = false, FailReason = "not_ready" };
            var def = SkinMilestones[idx];
            var ops = EnsureShopOps(pd.Raw);
            ops.SkinMilestoneMask |= (1 << idx);
            if (def.Lingyu > 0) pd.Raw.Lingyu += def.Lingyu;
            if (def.Tickets > 0) pd.Raw.Tickets += def.Tickets;
            if (def.UniversalShards > 0) pd.Raw.UniversalShards += def.UniversalShards;
            pd.Save();
            return new BundleGrantResult
            {
                Ok = true,
                Lingyu = def.Lingyu,
                Tickets = def.Tickets,
                UniversalShards = def.UniversalShards,
            };
        }

        // ════════════ 3. 免费试穿 1 局（皮肤体验转化钩子） ════════════

        public static string EffectiveSkinOf(SaveData save, string petId, BalanceDatabase db = null)
        {
            if (save == null || string.IsNullOrEmpty(petId)) return null;
            if (save.EquippedSkins != null && save.EquippedSkins.TryGetValue(petId, out var eq) && !string.IsNullOrEmpty(eq))
                return eq;
            var ops = save.ShopOps;
            if (ops != null && ops.SkinTrialUses > 0 && !string.IsNullOrEmpty(ops.SkinTrialId))
            {
                var sk = (db ?? BalanceDatabase.Instance).GetSkin(ops.SkinTrialId);
                if (sk != null && sk.PetId == petId) return sk.Id;
            }
            return null;
        }

        public static bool IsTrialActiveForPet(SaveData save, string petId, BalanceDatabase db = null)
        {
            if (save == null || string.IsNullOrEmpty(petId)) return false;
            if (save.EquippedSkins != null && save.EquippedSkins.TryGetValue(petId, out var eq) && !string.IsNullOrEmpty(eq))
                return false;
            var ops = save.ShopOps;
            if (ops == null || ops.SkinTrialUses <= 0 || string.IsNullOrEmpty(ops.SkinTrialId)) return false;
            var sk = (db ?? BalanceDatabase.Instance).GetSkin(ops.SkinTrialId);
            return sk != null && sk.PetId == petId;
        }

        public static bool CanStartFreeTrial(PlayerData pd, string skinId)
        {
            if (string.IsNullOrEmpty(skinId)) return false;
            var sk = BalanceDatabase.Instance.GetSkin(skinId);
            if (sk == null || pd.IsSkinOwned(skinId) || !pd.IsOwned(sk.PetId)) return false;
            var ops = EnsureShopOps(pd.Raw);
            return !ops.TrialClaimedSkins.Contains(skinId);
        }

        public static bool StartFreeTrial(PlayerData pd, string skinId)
        {
            if (!CanStartFreeTrial(pd, skinId)) return false;
            var ops = EnsureShopOps(pd.Raw);
            ops.SkinTrialId = skinId;
            ops.SkinTrialUses = 1;
            if (!ops.TrialClaimedSkins.Contains(skinId)) ops.TrialClaimedSkins.Add(skinId);
            pd.Save();
            return true;
        }

        /// <summary>战后消耗 1 局免费试穿次数；若本局穿着试穿皮肤则返回对应皮肤供战后提示转化。</summary>
        public static PetSkinDef ConsumeTrialAfterBattle(PlayerData pd, IReadOnlyList<string> battleTeam)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.SkinTrialUses <= 0 || string.IsNullOrEmpty(ops.SkinTrialId)) return null;
            var sk = BalanceDatabase.Instance.GetSkin(ops.SkinTrialId);
            if (sk == null) { ops.SkinTrialUses = 0; ops.SkinTrialId = ""; pd.Save(); return null; }
            bool inTeam = false;
            if (battleTeam != null)
            {
                for (int i = 0; i < battleTeam.Count; i++)
                {
                    if (battleTeam[i] == sk.PetId) { inTeam = true; break; }
                }
            }
            if (!inTeam) return null;
            ops.SkinTrialUses = Math.Max(0, ops.SkinTrialUses - 1);
            if (ops.SkinTrialUses == 0) ops.SkinTrialId = "";
            pd.Save();
            return pd.IsSkinOwned(sk.Id) ? null : sk;
        }

        // ════════════ 4. 商店「特惠」&「通天宝库」每日/每周礼包 ════════════

        public static bool HasShopBadge(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (!ops.DailyFreeClaimed) return true;
            if (CountClaimableSkinMilestones(pd) > 0) return true;
            if (IsNewbieTier2Ready(pd)) return true;
            return false;
        }

        public static BundleGrantResult ClaimDailyFreeBundle(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.DailyFreeClaimed) return new BundleGrantResult { Ok = false, FailReason = "already" };
            ops.DailyFreeClaimed = true;
            pd.Raw.Coins += 300;
            pd.AddStamina(20);
            pd.Save();
            return new BundleGrantResult { Ok = true, Coins = 300, Stamina = 20 };
        }

        public static BundleGrantResult ClaimDailyAdBundle(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.DailyAdBundleCount >= DailyAdBundleLimit)
                return new BundleGrantResult { Ok = false, FailReason = "limit" };
            ops.DailyAdBundleCount++;
            pd.Raw.Lingyu += 40;
            pd.Raw.UniversalShards += 10;
            pd.AddStamina(30);
            pd.Save();
            return new BundleGrantResult { Ok = true, Lingyu = 40, UniversalShards = 10, Stamina = 30 };
        }

        public static BundleGrantResult BuyDailyDealBundle(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.DailyDealClaimed) return new BundleGrantResult { Ok = false, FailReason = "already" };
            const int cost = 120;
            if (pd.Lingyu < cost) return new BundleGrantResult { Ok = false, FailReason = "poor" };
            pd.Raw.Lingyu -= cost;
            ops.DailyDealClaimed = true;
            pd.Raw.Tickets += 1;
            pd.Raw.Exp += 2500;
            pd.Raw.UniversalShards += 12;
            pd.Save();
            return new BundleGrantResult { Ok = true, Tickets = 1, Exp = 2500, UniversalShards = 12 };
        }

        public static BundleGrantResult BuyWeeklyTenPullBundle(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.WeeklyTenPullClaimed) return new BundleGrantResult { Ok = false, FailReason = "already" };
            const int cost = 680;
            if (pd.Lingyu < cost) return new BundleGrantResult { Ok = false, FailReason = "poor" };
            pd.Raw.Lingyu -= cost;
            ops.WeeklyTenPullClaimed = true;
            pd.Raw.Tickets += 5;
            pd.Raw.Coins += 1500;
            pd.Raw.UniversalShards += 20;
            pd.Save();
            return new BundleGrantResult { Ok = true, Tickets = 5, Coins = 1500, UniversalShards = 20 };
        }

        public static BundleGrantResult BuyWeeklyElementBox(PlayerData pd, string preferredElement)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.WeeklyElementBoxCount >= WeeklyElementBoxLimit)
                return new BundleGrantResult { Ok = false, FailReason = "limit" };
            const int cost = 240;
            if (pd.Lingyu < cost) return new BundleGrantResult { Ok = false, FailReason = "poor" };
            pd.Raw.Lingyu -= cost;
            ops.WeeklyElementBoxCount++;
            pd.Raw.Exp += 2000;

            string petId = PickBestPetIdOfElement(pd, preferredElement);
            if (!string.IsNullOrEmpty(petId))
            {
                pd.AddPetShards(petId, 20);
                pd.Save();
                return new BundleGrantResult { Ok = true, Exp = 2000, PetShardPetId = petId, PetShards = 20 };
            }
            pd.Raw.UniversalShards += 20;
            pd.Save();
            return new BundleGrantResult { Ok = true, Exp = 2000, UniversalShards = 20 };
        }

        public static double TowerDiscountFactor(PlayerData pd)
        {
            int best = pd?.Raw?.Tower?.BestFloor ?? 0;
            if (best >= 50) return 0.70;
            if (best >= 20) return 0.80;
            return 1.00;
        }

        public static int WeeklyTowerTreasureCost(PlayerData pd)
        {
            return Math.Max(100, (int)Math.Round(220 * TowerDiscountFactor(pd)));
        }

        public static BundleGrantResult BuyWeeklyTowerTreasure(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.WeeklyTowerBoxClaimed) return new BundleGrantResult { Ok = false, FailReason = "already" };
            int cost = WeeklyTowerTreasureCost(pd);
            if (pd.Raw.Tower.Coins < cost) return new BundleGrantResult { Ok = false, FailReason = "poor" };
            pd.Raw.Tower.Coins -= cost;
            ops.WeeklyTowerBoxClaimed = true;
            pd.Raw.UniversalShards += 25;
            pd.Raw.Lingyu += 80;
            pd.Raw.Tickets += 1;
            pd.Save();
            return new BundleGrantResult { Ok = true, UniversalShards = 25, Lingyu = 80, Tickets = 1 };
        }

        // ════════════ 5. 智能克制推荐（贴合 00-体验目标 编队聪明感） ════════════

        public static string CounterElementFor(string enemyElement)
        {
            switch (enemyElement)
            {
                case "wood": return "metal";  // 金克木
                case "earth": return "wood";  // 木克土
                case "water": return "earth"; // 土克水
                case "fire": return "water";  // 水克火
                case "metal": return "fire";  // 火克金
                default: return "fire";
            }
        }

        public static (string stageLabel, string enemyElement, string counterElement, List<PetDef> recommendedPets) ResolveStageCounterRecommendation(PlayerData pd)
        {
            var db = BalanceDatabase.Instance;
            StageDef target = null;
            var ops = EnsureShopOps(pd.Raw);
            if (!string.IsNullOrEmpty(ops.ConsecutiveFailStage))
                target = db.GetStage(ops.ConsecutiveFailStage);
            if (target == null)
            {
                var disp = pd.ResolveHomeDisplay(pd.LatestUnlockedChapter);
                target = db.GetStage(disp.StageId);
            }
            if (target == null && db.Root.Stages != null && db.Root.Stages.Count > 0)
                target = db.Root.Stages[0];

            string enemyEl = "wood";
            if (target?.Waves != null && target.Waves.Count > 0)
            {
                var lastWave = target.Waves[target.Waves.Count - 1];
                if (lastWave?.Def != null && !string.IsNullOrEmpty(lastWave.Def.Element))
                {
                    enemyEl = lastWave.Def.Element;
                }
            }
            string counterEl = CounterElementFor(enemyEl);
            var rec = new List<PetDef>();
            if (db.Root.Pets != null)
            {
                foreach (var p in db.Root.Pets)
                {
                    if (p.Element == counterEl && pd.IsOwned(p.Id)) rec.Add(p);
                }
                rec.Sort((a, b) => b.Rarity.CompareTo(a.Rarity));
                if (rec.Count > 2) rec.RemoveRange(2, rec.Count - 2);
            }
            string lbl = target != null ? $"{target.Chapter}-{target.Index} {target.Name}" : "当前主线";
            return (lbl, enemyEl, counterEl, rec);
        }

        public static string PickBestPetIdOfElement(PlayerData pd, string element)
        {
            var db = BalanceDatabase.Instance;
            if (db.Root.Pets == null) return null;
            PetDef bestOwned = null;
            foreach (var p in db.Root.Pets)
            {
                if (p.Element != element || !pd.IsOwned(p.Id)) continue;
                if (bestOwned == null || p.Rarity > bestOwned.Rarity) bestOwned = p;
            }
            return bestOwned?.Id;
        }

        // ════════════ 6. 新人限时活动 + 三大场景触发式礼包引擎 ════════════

        public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        public static void EnsureNewbieWindowStarted(PlayerData pd, long nowMs)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.NewbieOfferStartMs <= 0 && pd.NormalStagesClearedCount() >= Config.NewbieTriggerStages)
            {
                ops.NewbieOfferStartMs = nowMs;
                pd.Save();
            }
        }

        public static long NewbieOfferRemainingMs(PlayerData pd, long nowMs)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.NewbieOfferStartMs <= 0) return 0;
            long durMs = Config.NewbieDurationHours * 3600L * 1000L;
            return Math.Max(0L, (ops.NewbieOfferStartMs + durMs) - nowMs);
        }

        public static bool IsNewbieOfferActive(PlayerData pd, long nowMs)
        {
            if (Config.KillSwitch) return false;
            EnsureNewbieWindowStarted(pd, nowMs);
            var ops = EnsureShopOps(pd.Raw);
            if (ops.NewbieOfferStartMs <= 0) return false;
            if (ops.NewbieOfferClaimed && ops.NewbieTier2Claimed) return false;
            return NewbieOfferRemainingMs(pd, nowMs) > 0;
        }

        public static bool IsNewbieTier2Ready(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            return ops.NewbieOfferClaimed && !ops.NewbieTier2Claimed && ComputeCollectionBonus(pd.Raw).OwnedCount >= 2;
        }

        public static string FormatCountdown(long ms)
        {
            if (ms <= 0) return "已结束";
            long totalSec = (ms + 999L) / 1000L;
            long h = totalSec / 3600L;
            long m = (totalSec % 3600L) / 60L;
            long s = totalSec % 60L;
            return $"{h:00}:{m:00}:{s:00}";
        }

        /// <summary>距离本地次日零点刷新的真实剩余毫秒数（供商店每日补给实时倒计时）。</summary>
        public static long DailyResetRemainingMs()
        {
            var now = DateTime.Now;
            var nextMidnight = now.Date.AddDays(1);
            return Math.Max(0L, (long)(nextMidnight - now).TotalMilliseconds);
        }

        /// <summary>破境典藏礼 2 小时真实持久化倒计时（首次激活自动落盘，关窗重进或重启皆无缝续计时）。</summary>
        public static long VaultOfferRemainingMs(PlayerData pd, long nowMs, bool startIfPending = true)
        {
            if (Config.KillSwitch) return 0L;
            var ops = EnsureShopOps(pd.Raw);
            string vaultId = CurrentPendingVaultOfferId(pd);
            if (string.IsNullOrEmpty(vaultId)) return 0L;
            if (!string.Equals(ops.VaultOfferId, vaultId, StringComparison.Ordinal) || ops.VaultOfferExpireMs <= 0)
            {
                if (!startIfPending) return 0L;
                ops.VaultOfferId = vaultId;
                ops.VaultOfferExpireMs = nowMs + 2L * 3600L * 1000L;
                pd.Save();
            }
            return Math.Max(0L, ops.VaultOfferExpireMs - nowMs);
        }

        public static bool IsVaultOfferActive(PlayerData pd, long nowMs)
        {
            if (Config.KillSwitch) return false;
            string vaultId = CurrentPendingVaultOfferId(pd);
            if (string.IsNullOrEmpty(vaultId)) return false;
            return VaultOfferRemainingMs(pd, nowMs, startIfPending: true) > 0;
        }

        public static bool IsStuckOfferActive(PlayerData pd)
        {
            if (Config.KillSwitch) return false;
            var ops = EnsureShopOps(pd.Raw);
            return ops.ConsecutiveFailCount >= Config.StuckFailThreshold;
        }

        /// <summary>
        /// 解析首页左侧常驻「限时礼」可重开入口（关掉任何活动弹窗后仍可随时点开获取，带真实倒计时！）：
        /// 优先级：初遇仙礼(72h 未领首套) > 破局锦囊(连败2次) > 破境典藏礼(2h 未领) > 初遇进阶礼(72h 未领2套奖)。
        /// </summary>
        public static (LiveOfferKind kind, string railLabel, string modalArg, long remainingMs) ResolveHomeActiveOffer(PlayerData pd, long nowMs)
        {
            if (Config.KillSwitch) return (LiveOfferKind.None, "", "", 0L);
            var ops = EnsureShopOps(pd.Raw);
            if (IsNewbieOfferActive(pd, nowMs) && !ops.NewbieOfferClaimed)
                return (LiveOfferKind.NewbieSkin, "初遇礼", "newbie", NewbieOfferRemainingMs(pd, nowMs));
            if (IsStuckOfferActive(pd))
                return (LiveOfferKind.StuckCounter, "破局礼", "stuck", 0L);
            if (IsVaultOfferActive(pd, nowMs))
                return (LiveOfferKind.MilestoneVault, "破境礼", "vault", VaultOfferRemainingMs(pd, nowMs));
            if (IsNewbieOfferActive(pd, nowMs) && !ops.NewbieTier2Claimed)
                return (LiveOfferKind.NewbieSkin, "仙礼", "newbie", NewbieOfferRemainingMs(pd, nowMs));
            return (LiveOfferKind.None, "", "", 0L);
        }

        /// <summary>返回所有当前可重新开启的限时活动（供「珍宝阁 · 特惠」顶部快捷入口陈列，杜绝关窗后悔找不到）。</summary>
        public static List<LiveOfferKind> GetActiveReopenableOffers(PlayerData pd, long nowMs)
        {
            var list = new List<LiveOfferKind>();
            if (Config.KillSwitch) return list;
            var ops = EnsureShopOps(pd.Raw);
            if (IsNewbieOfferActive(pd, nowMs) && !ops.NewbieOfferClaimed) list.Add(LiveOfferKind.NewbieSkin);
            if (IsStuckOfferActive(pd)) list.Add(LiveOfferKind.StuckCounter);
            if (IsVaultOfferActive(pd, nowMs)) list.Add(LiveOfferKind.MilestoneVault);
            return list;
        }

        public static void RecordStageOutcome(PlayerData pd, string stageId, bool victory)
        {
            if (string.IsNullOrEmpty(stageId)) return;
            var ops = EnsureShopOps(pd.Raw);
            if (victory)
            {
                if (ops.ConsecutiveFailStage == stageId)
                {
                    ops.ConsecutiveFailStage = "";
                    ops.ConsecutiveFailCount = 0;
                }
                EnsureNewbieWindowStarted(pd, NowMs());
                pd.Save();
            }
            else
            {
                if (ops.ConsecutiveFailStage == stageId) ops.ConsecutiveFailCount++;
                else { ops.ConsecutiveFailStage = stageId; ops.ConsecutiveFailCount = 1; }
                pd.Save();
            }
        }

        /// <summary>
        /// 返回首页时评估是否应自动弹出限时活动大框（严格防骚扰护栏：全服每日最多主动弹 1 次，同触发器 24h 冷却，KillSwitch 可秒关）。
        /// </summary>
        public static LiveOfferKind EvaluatePendingHomeTrigger(PlayerData pd, long nowMs)
        {
            if (Config.KillSwitch) return LiveOfferKind.None;
            var ops = EnsureShopOps(pd.Raw);
            if (ops.PopupCountToday >= Config.MaxAutoPopupsPerDay) return LiveOfferKind.None;

            long cdMs = Config.TriggerCooldownHours * 3600L * 1000L;
            bool OnCooldown(string key) => ops.TriggerCooldowns.TryGetValue(key, out long last) && (nowMs - last) < cdMs;

            // 1. 新人初遇霓裳活动（首通 1-3 返回首页，72h 窗口内且尚未买/领）
            EnsureNewbieWindowStarted(pd, nowMs);
            if (IsNewbieOfferActive(pd, nowMs) && !ops.NewbieOfferClaimed && !OnCooldown("newbie_skin"))
                return LiveOfferKind.NewbieSkin;

            // 2. 五行破局锦囊（同关连败 >= 2 次）
            if (ops.ConsecutiveFailCount >= Config.StuckFailThreshold && !OnCooldown("stuck_counter"))
                return LiveOfferKind.StuckCounter;

            // 3. 破境典藏礼（通关第 1/2/3 章 Boss 且该章节典藏礼尚未领）
            string vaultId = CurrentPendingVaultOfferId(pd);
            if (!string.IsNullOrEmpty(vaultId) && !OnCooldown("milestone_vault"))
                return LiveOfferKind.MilestoneVault;

            return LiveOfferKind.None;
        }

        /// <summary>真实已首通首领的最高章节数（0 表示尚未通关第 1 章 Boss，区别于用于体力上限保底的 ClearedChapterCount）。</summary>
        public static int ActualClearedBossChapterCount(PlayerData pd)
        {
            if (pd == null) return 0;
            var db = BalanceDatabase.Instance;
            if (db == null) return 0;
            int maxCleared = 0;
            foreach (int ch in db.Chapters)
            {
                if (ch < 1) continue;
                var stages = db.GetStagesOfChapter(ch);
                for (int i = 0; i < stages.Count; i++)
                {
                    if (stages[i].IsBoss && pd.IsCleared(stages[i].Id))
                    {
                        if (ch > maxCleared) maxCleared = ch;
                        break;
                    }
                }
            }
            return maxCleared;
        }

        public static string CurrentPendingVaultOfferId(PlayerData pd)
        {
            var ops = EnsureShopOps(pd.Raw);
            int ch = ActualClearedBossChapterCount(pd);
            if (ch < 1) return null;
            // 从高到低匹配已通关的最近关键里程碑章节（1 / 3 / 6 / 10 / 14 章），老玩家若已领当前章则不重复推送低章
            int targetCh = 0;
            for (int i = VaultMilestoneChapters.Length - 1; i >= 0; i--)
            {
                if (ch >= VaultMilestoneChapters[i])
                {
                    targetCh = VaultMilestoneChapters[i];
                    break;
                }
            }
            if (targetCh <= 0) return null;
            string id = $"vault_ch{targetCh}";
            if (ops.OfferClaimedIds.Contains(id)) return null;
            // 兼容旧版：若老玩家已领取更高章节（如旧版 vault_ch16），则视同已领完前序典藏礼
            if (targetCh == VaultMilestoneChapters[VaultMilestoneChapters.Length - 1]
                && ops.OfferClaimedIds.Contains($"vault_ch{ch}"))
                return null;
            return id;
        }

        public static void MarkOfferAutoShown(PlayerData pd, LiveOfferKind kind, long nowMs)
        {
            if (kind == LiveOfferKind.None) return;
            var ops = EnsureShopOps(pd.Raw);
            ops.PopupCountToday++;
            ops.TriggerCooldowns[OfferKey(kind)] = nowMs;
            pd.Save();
        }

        public static string OfferKey(LiveOfferKind kind)
        {
            switch (kind)
            {
                case LiveOfferKind.NewbieSkin: return "newbie_skin";
                case LiveOfferKind.StuckCounter: return "stuck_counter";
                case LiveOfferKind.MilestoneVault: return "milestone_vault";
                default: return "none";
            }
        }

        public static BundleGrantResult ClaimNewbieSkinOffer(PlayerData pd, string skinId, bool viaAd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (ops.NewbieOfferClaimed) return new BundleGrantResult { Ok = false, FailReason = "already" };
            var sk = BalanceDatabase.Instance.GetSkin(skinId);
            if (sk == null) return new BundleGrantResult { Ok = false, FailReason = "unknown" };
            if (pd.IsSkinOwned(skinId)) return new BundleGrantResult { Ok = false, FailReason = "skin_owned" };
            if (!viaAd)
            {
                if (pd.Lingyu < Config.NewbieSkinPriceLingyu)
                    return new BundleGrantResult { Ok = false, FailReason = "poor" };
                pd.Raw.Lingyu -= Config.NewbieSkinPriceLingyu;
            }
            ops.NewbieOfferClaimed = true;
            pd.Raw.OwnedSkins.Add(sk.Id);
            pd.Raw.EquippedSkins[sk.PetId] = sk.Id;
            pd.Raw.SkinAdWatched.Remove(sk.Id);
            if (ops.SkinTrialId == sk.Id) { ops.SkinTrialId = ""; ops.SkinTrialUses = 0; }
            pd.AddPetShards(sk.PetId, 15);
            pd.Raw.Coins += 800;
            pd.Save();
            return new BundleGrantResult
            {
                Ok = true,
                UnlockedSkinId = sk.Id,
                PetShardPetId = sk.PetId,
                PetShards = 15,
                Coins = 800,
            };
        }

        public static BundleGrantResult ClaimNewbieTier2Bonus(PlayerData pd)
        {
            if (!IsNewbieTier2Ready(pd)) return new BundleGrantResult { Ok = false, FailReason = "not_ready" };
            var ops = EnsureShopOps(pd.Raw);
            ops.NewbieTier2Claimed = true;
            pd.Raw.Tickets += 3;
            pd.Raw.UniversalShards += 20;
            pd.Save();
            return new BundleGrantResult { Ok = true, Tickets = 3, UniversalShards = 20 };
        }

        public static BundleGrantResult ClaimStuckCounterOffer(PlayerData pd, bool viaAd)
        {
            var ops = EnsureShopOps(pd.Raw);
            if (!viaAd)
            {
                if (pd.Lingyu < Config.StuckPackPriceLingyu)
                    return new BundleGrantResult { Ok = false, FailReason = "poor" };
                pd.Raw.Lingyu -= Config.StuckPackPriceLingyu;
            }
            var (_, _, counterEl, _) = ResolveStageCounterRecommendation(pd);
            string petId = PickBestPetIdOfElement(pd, counterEl);
            pd.Raw.Exp += 3000;
            pd.AddStamina(30);
            ops.ConsecutiveFailCount = 0;
            ops.TriggerCooldowns["stuck_counter"] = NowMs();
            if (!string.IsNullOrEmpty(petId))
            {
                pd.AddPetShards(petId, 20);
                pd.Save();
                return new BundleGrantResult { Ok = true, Exp = 3000, Stamina = 30, PetShardPetId = petId, PetShards = 20 };
            }
            pd.Raw.UniversalShards += 20;
            pd.Save();
            return new BundleGrantResult { Ok = true, Exp = 3000, Stamina = 30, UniversalShards = 20 };
        }

        public static BundleGrantResult ClaimMilestoneVaultOffer(PlayerData pd, bool viaAd)
        {
            var ops = EnsureShopOps(pd.Raw);
            string vaultId = CurrentPendingVaultOfferId(pd) ?? $"vault_ch{Math.Max(1, pd.ClearedChapterCount)}";
            if (ops.OfferClaimedIds.Contains(vaultId))
                return new BundleGrantResult { Ok = false, FailReason = "already" };
            if (!viaAd)
            {
                if (pd.Lingyu < Config.VaultPackPriceLingyu)
                    return new BundleGrantResult { Ok = false, FailReason = "poor" };
                pd.Raw.Lingyu -= Config.VaultPackPriceLingyu;
            }
            ops.OfferClaimedIds.Add(vaultId);
            ops.TriggerCooldowns["milestone_vault"] = NowMs();
            pd.Raw.UniversalShards += 20;
            pd.Raw.Tickets += 3;
            pd.Raw.Coins += 1500;
            pd.Save();
            return new BundleGrantResult { Ok = true, UniversalShards = 20, Tickets = 3, Coins = 1500 };
        }
    }
}
