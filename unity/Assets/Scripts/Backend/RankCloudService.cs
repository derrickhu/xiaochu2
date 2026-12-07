using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;

namespace PetTower.Backend
{
    public sealed class CloudRankSnapshot
    {
        [JsonProperty("floor")] public int Floor;
        [JsonProperty("stageCleared")] public int StageCleared;
        [JsonProperty("stageStars")] public int StageStars;
        [JsonProperty("power")] public int Power;
        [JsonProperty("codexCount")] public int CodexCount;
        [JsonProperty("codexStars")] public int CodexStars;
        [JsonProperty("leaderPetId")] public string LeaderPetId = "";
        [JsonProperty("name")] public string Name = "";
        [JsonProperty("avatarUrl")] public string AvatarUrl = "";
    }

    public sealed class CloudRankResult
    {
        [JsonProperty("items")] public List<BackendTowerRankRow> Items = new List<BackendTowerRankRow>();
        [JsonProperty("self")] public BackendTowerRankRow Self;
    }

    public sealed class CloudMultiRankResult
    {
        [JsonProperty("board")] public string Board = "tower";
        [JsonProperty("scope")] public string Scope = "global";
        [JsonProperty("top")] public List<BackendMultiRankRow> Top = new List<BackendMultiRankRow>();
        [JsonProperty("self")] public BackendMultiRankRow Self;
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("total")] public int Total;
        [JsonProperty("myLikes")] public int MyLikes;
        [JsonProperty("likedToday")] public List<string> LikedToday = new List<string>();
        [JsonProperty("assistedToday")] public List<string> AssistedToday = new List<string>();
        [JsonProperty("myTier")] public int MyTier;
        [JsonProperty("viewTier")] public int ViewTier;
        [JsonProperty("divisionName")] public string DivisionName = "";
        [JsonProperty("myDivisionName")] public string MyDivisionName = "";
        [JsonProperty("nextTierPower")] public int NextTierPower;
        [JsonProperty("tierMinPower")] public int TierMinPower;
        [JsonProperty("tierMaxPower")] public int TierMaxPower;
        [JsonProperty("cohortId")] public int CohortId;
        [JsonProperty("cohortDaysLeft")] public int CohortDaysLeft;
        [JsonProperty("isLegacyAccount")] public bool IsLegacyAccount;
        [JsonProperty("weekKey")] public string WeekKey = "";
        [JsonProperty("weeklyTier")] public int WeeklyTier;
        [JsonProperty("weeklyBracket")] public int WeeklyBracket;
        [JsonProperty("weekEndsAtMs")] public long WeekEndsAtMs;
        [JsonProperty("offlineFallback")] public bool OfflineFallback;
    }

    public enum RankAssistStatus
    {
        Ok,
        SelfNotAllowed,
        NoQuotaLeft,
        NeedAdUnlock,
        InvalidTarget,
    }

    public enum RankLikeStatus
    {
        Ok,
        AlreadyLiked,
        SelfNotAllowed,
        Failed,
    }

    /// <summary>
    /// 仙灵荣光四榜（通天塔 / 主线 / 战力 / 图鉴）云榜 + 5 宠阵容 + 每日点赞 + 宿主资料服务。
    /// 完全向下兼容旧版单榜 API 与单测契约。
    /// </summary>
    public sealed class RankCloudService
    {
        public const string DefaultGuestName = "仙灵小萌新";
        public static readonly RankCloudService Instance = new RankCloudService();

        private CloudRankResult _memList;
        private CloudRankSnapshot _memSnap;
        private readonly Dictionary<string, CloudMultiRankResult> _memBoards = new Dictionary<string, CloudMultiRankResult>();
        private Dictionary<RankBoardKind, CloudMultiRankResult> _auditMockBoards;
        private static HostProfileData _memProfile;

        public static string ScopeKey(RankScopeKind scope)
        {
            switch (scope)
            {
                case RankScopeKind.Tier: return "tier";
                case RankScopeKind.Cohort: return "cohort";
                case RankScopeKind.Weekly: return "weekly";
                default: return "global";
            }
        }

        public static string ScopeTabLabel(RankScopeKind scope)
        {
            switch (scope)
            {
                case RankScopeKind.Tier: return "境界分层";
                case RankScopeKind.Cohort: return "新秀同期";
                case RankScopeKind.Weekly: return "本周冲榜";
                default: return "全服总榜";
            }
        }

        public static int ComputeDivisionTier(int power)
        {
            if (power < 2000) return 1;
            if (power < 6000) return 2;
            if (power < 15000) return 3;
            return 4;
        }

        public static string DivisionName(int tier)
        {
            switch (tier)
            {
                case 4: return "仙尊境";
                case 3: return "化神境";
                case 2: return "聚灵境";
                default: return "灵芽境";
            }
        }

        public static string DivisionRangeLabel(int tier)
        {
            switch (tier)
            {
                case 4: return "战力1.5万+";
                case 3: return "战力6千~1.5万";
                case 2: return "战力2千~6千";
                default: return "战力<2千";
            }
        }

        public static int DivisionNextPower(int tier)
        {
            switch (tier)
            {
                case 1: return 2000;
                case 2: return 6000;
                case 3: return 15000;
                default: return 0;
            }
        }

        public static string WeeklyTierLabel(int tier)
        {
            switch (tier)
            {
                case 3: return "宗师组";
                case 2: return "进阶组";
                default: return "新星组";
            }
        }

        private static string BoardScopeCacheKey(RankBoardKind board, RankScopeKind scope, int viewTier = 0)
            => scope == RankScopeKind.Tier && viewTier >= 1 && viewTier <= 4
                ? $"{BoardKey(board)}_tier_{viewTier}"
                : $"{BoardKey(board)}_{ScopeKey(scope)}";

        public void ResetForTest()
        {
            _memList = null;
            _memSnap = null;
            _memBoards.Clear();
            _auditMockBoards = null;
            _memProfile = null;
        }

        /// <summary>供自动化实机 GPU 巡检注入多榜预览数据（正式运行环境绝不调用）。</summary>
        public void SetAuditMockBoards(Dictionary<RankBoardKind, CloudMultiRankResult> mock)
        {
            _auditMockBoards = mock;
        }

        public static string BoardKey(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return "stage";
                case RankBoardKind.Power: return "power";
                case RankBoardKind.Codex: return "codex";
                default: return "tower";
            }
        }

        public static string BoardTitle(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return "主线闯关榜";
                case RankBoardKind.Power: return "灵宠战力榜";
                case RankBoardKind.Codex: return "百兽图鉴榜";
                default: return "通天塔封神榜";
            }
        }

        public static string BoardTabName(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return "主线榜";
                case RankBoardKind.Power: return "战力榜";
                case RankBoardKind.Codex: return "图鉴榜";
                default: return "通天塔";
            }
        }

        /// <summary>GM 清档时清除排行榜内存及本地快照缓存（保留宿主头像昵称）。</summary>
        public void ClearLocalRankCacheForWipe()
        {
            _memList = null;
            _memSnap = null;
            _memBoards.Clear();
            PlatformService.RemoveStorageSync(CloudConfig.RankListCacheKey);
            PlatformService.RemoveStorageSync(CloudConfig.RankSnapKey);
            PlatformService.RemoveStorageSync(CloudConfig.RankEntrySeenKey);
            foreach (RankBoardKind b in Enum.GetValues(typeof(RankBoardKind)))
            {
                foreach (RankScopeKind s in Enum.GetValues(typeof(RankScopeKind)))
                {
                    PlatformService.RemoveStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(b), ScopeKey(s)));
                }
                for (int t = 1; t <= 4; t++)
                {
                    PlatformService.RemoveStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(b), $"tier_{t}"));
                }
            }
        }

        // ── 宿主玩家资料（昵称 + 头像缓存 xc2.rank.hostProfile）──

        public static HostProfileData ReadCachedHostProfile()
        {
            if (_memProfile != null) return _memProfile;
            string raw = PlatformService.GetStorageSync(CloudConfig.HostProfileKey);
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var p = JsonConvert.DeserializeObject<HostProfileData>(raw);
                if (p != null && (!string.IsNullOrEmpty(p.Name) || !string.IsNullOrEmpty(p.AvatarUrl)))
                {
                    _memProfile = p;
                    return p;
                }
            }
            catch { /* ignore */ }
            return null;
        }

        public static void SaveHostProfile(string name, string avatarUrl)
        {
            string cleanName = (name ?? "").Trim();
            string cleanAvatar = (avatarUrl ?? "").Trim();
            if (string.IsNullOrEmpty(cleanName) && string.IsNullOrEmpty(cleanAvatar)) return;

            var existing = ReadCachedHostProfile();
            var merged = new HostProfileData
            {
                Name = !string.IsNullOrEmpty(cleanName) ? cleanName : (existing?.Name ?? ""),
                AvatarUrl = !string.IsNullOrEmpty(cleanAvatar) ? cleanAvatar : (existing?.AvatarUrl ?? ""),
            };
            _memProfile = merged;
            PlatformService.SetStorageSync(CloudConfig.HostProfileKey, JsonConvert.SerializeObject(merged));
        }

        public static string ResolveDisplayName()
        {
            var p = ReadCachedHostProfile();
            return !string.IsNullOrEmpty(p?.Name) ? p.Name : DefaultGuestName;
        }

        public static string ResolveAvatarUrl()
        {
            var p = ReadCachedHostProfile();
            return p?.AvatarUrl ?? "";
        }

        public static bool HasAuthorizedHostProfile()
        {
            var p = ReadCachedHostProfile();
            return p != null && (!string.IsNullOrEmpty(p.Name) || !string.IsNullOrEmpty(p.AvatarUrl));
        }

        public static async Task<HostProfileData> EnsureHostProfileAsync()
        {
            var cached = ReadCachedHostProfile();
            try
            {
                var live = await PlatformService.FetchHostProfileAsync();
                if (live != null && (!string.IsNullOrEmpty(live.Name) || !string.IsNullOrEmpty(live.AvatarUrl)))
                {
                    SaveHostProfile(live.Name, live.AvatarUrl);
                    return ReadCachedHostProfile();
                }
            }
            catch { /* ignore */ }
            return cached;
        }

        public static int EffectiveTowerRankFloor()
        {
            var t = PlayerData.Instance?.Raw?.Tower;
            if (t == null) return 0;
            return Math.Max(0, Math.Max(t.BestFloor, t.RunReachedFloor));
        }

        public static bool IsDirty(CloudRankSnapshot current, CloudRankSnapshot last)
        {
            if (last == null)
            {
                return current.Floor > 0 || current.StageCleared > 0 || current.Power > 0 || current.CodexCount > 0;
            }
            return current.Floor != last.Floor
                || current.StageCleared != last.StageCleared
                || current.StageStars != last.StageStars
                || current.Power != last.Power
                || current.CodexCount != last.CodexCount
                || current.CodexStars != last.CodexStars
                || (current.LeaderPetId ?? "") != (last.LeaderPetId ?? "")
                || (current.Name ?? "") != (last.Name ?? "")
                || (current.AvatarUrl ?? "") != (last.AvatarUrl ?? "");
        }

        public CloudRankResult ReadCache()
        {
            if (_memList != null) return _memList;
            string raw = PlatformService.GetStorageSync(CloudConfig.RankListCacheKey);
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                _memList = JsonConvert.DeserializeObject<CloudRankResult>(raw);
                return _memList;
            }
            catch
            {
                return null;
            }
        }

        public CloudMultiRankResult ReadBoardCache(RankBoardKind board, RankScopeKind scope = RankScopeKind.Global, int viewTier = 0)
        {
            if (_auditMockBoards != null && _auditMockBoards.TryGetValue(board, out var mock))
                return mock;
            string memKey = BoardScopeCacheKey(board, scope, viewTier);
            if (_memBoards.TryGetValue(memKey, out var mem) && mem != null)
                return mem;
            string storageScope = scope == RankScopeKind.Tier && viewTier >= 1 && viewTier <= 4
                ? $"tier_{viewTier}"
                : ScopeKey(scope);
            string raw = PlatformService.GetStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(board), storageScope));
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var parsed = JsonConvert.DeserializeObject<CloudMultiRankResult>(raw);
                if (parsed != null) _memBoards[memKey] = parsed;
                return parsed;
            }
            catch
            {
                return null;
            }
        }

        public CloudRankSnapshot ReadLastSnapshot()
        {
            if (_memSnap != null) return _memSnap;
            string raw = PlatformService.GetStorageSync(CloudConfig.RankSnapKey);
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                _memSnap = JsonConvert.DeserializeObject<CloudRankSnapshot>(raw);
                return _memSnap;
            }
            catch
            {
                return null;
            }
        }

        public CloudRankSnapshot BuildCurrentSnapshot(int overrideFloor = 0, string overrideName = null, string overrideAvatar = null)
        {
            var pd = PlayerData.Instance;
            int effFloor = Math.Max(0, Math.Max(overrideFloor, EffectiveTowerRankFloor()));
            var cachedProf = ReadCachedHostProfile();
            var prevSnap = ReadLastSnapshot();
            string resolvedName = !string.IsNullOrEmpty(overrideName)
                ? overrideName
                : (!string.IsNullOrEmpty(cachedProf?.Name) ? cachedProf.Name : (prevSnap?.Name ?? ""));
            string resolvedAvatar = !string.IsNullOrEmpty(overrideAvatar)
                ? overrideAvatar
                : (!string.IsNullOrEmpty(cachedProf?.AvatarUrl) ? cachedProf.AvatarUrl : (prevSnap?.AvatarUrl ?? ""));

            var (leader, _, _, _) = pd.CurrentLineupSnapshot();
            return new CloudRankSnapshot
            {
                Floor = effFloor,
                StageCleared = pd.NormalStagesClearedCount(),
                StageStars = pd.NormalStagesTotalStars(),
                Power = pd.CurrentTeamPower(),
                CodexCount = pd.CodexCount,
                CodexStars = pd.TotalCodexStars(),
                LeaderPetId = leader,
                Name = resolvedName,
                AvatarUrl = resolvedAvatar,
            };
        }

        public BackendMultiRankRow BuildMyLocalEntry(int myLikes = 0, int myRank = 0)
        {
            var pd = PlayerData.Instance;
            var (leader, teamIds, teamLevels, teamStars) = pd.CurrentLineupSnapshot();
            return new BackendMultiRankRow
            {
                UserId = BackendService.Instance.UserId ?? "",
                Rank = myRank,
                Name = ResolveDisplayName(),
                AvatarUrl = ResolveAvatarUrl(),
                TowerFloor = EffectiveTowerRankFloor(),
                StageCleared = pd.NormalStagesClearedCount(),
                StageStars = pd.NormalStagesTotalStars(),
                MaxStageLabel = pd.MaxClearedStageLabel(),
                Power = pd.CurrentTeamPower(),
                CodexCount = pd.CodexCount,
                CodexStars = pd.TotalCodexStars(),
                LeaderPetId = leader,
                TeamIds = teamIds,
                TeamLevels = teamLevels,
                TeamStars = teamStars,
                Likes = myLikes,
                IsSelf = true,
            };
        }

        public async Task<bool> ReportIfDirtyAsync(int bestFloor, string name = null, string avatarUrl = null)
        {
            var snap = BuildCurrentSnapshot(bestFloor, name, avatarUrl);
            var prevSnap = ReadLastSnapshot();
            if (snap.Floor > 0) PlatformService.ReportDouyinImRank(snap.Floor);
            if (!IsDirty(snap, prevSnap)) return true;
            return await ReportAsync(snap);
        }

        public Task<bool> SubmitAllBoardsIfDirtyAsync(string name = null, string avatarUrl = null)
        {
            return ReportIfDirtyAsync(EffectiveTowerRankFloor(), name, avatarUrl);
        }

        public async Task<bool> ReportAsync(CloudRankSnapshot snap)
        {
            if (!BackendService.Instance.Available) return false;
            try
            {
                await BackendService.Instance.EnsureTokenAsync();
                var pd = PlayerData.Instance;
                var (leader, teamIds, teamLevels, teamStars) = pd.CurrentLineupSnapshot();
                var payload = new JObject
                {
                    ["towerFloor"] = snap.Floor,
                    ["stageCleared"] = snap.StageCleared,
                    ["stageStars"] = snap.StageStars,
                    ["maxStageLabel"] = pd.MaxClearedStageLabel(),
                    ["power"] = snap.Power,
                    ["codexCount"] = snap.CodexCount,
                    ["codexStars"] = snap.CodexStars,
                    ["leaderPetId"] = !string.IsNullOrEmpty(snap.LeaderPetId) ? snap.LeaderPetId : leader,
                    ["teamIds"] = JArray.FromObject(teamIds),
                    ["teamLevels"] = JArray.FromObject(teamLevels),
                    ["teamStars"] = JArray.FromObject(teamStars),
                    ["name"] = snap.Name ?? "",
                    ["avatarUrl"] = snap.AvatarUrl ?? "",
                };
                await BackendService.Instance.SubmitMultiRankAsync(payload);
                _memSnap = snap;
                PlatformService.SetStorageSync(CloudConfig.RankSnapKey, JsonConvert.SerializeObject(snap));
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Rank] 四榜统一上报失败: {ex.Message}");
                // 回落兼容老通天塔单榜接口
                if (snap.Floor > 0)
                {
                    try
                    {
                        await BackendService.Instance.ReportTowerRankAsync(snap.Floor, snap.Name, snap.AvatarUrl);
                        return true;
                    }
                    catch { /* ignore */ }
                }
                return false;
            }
        }

        /// <summary>拉取指定榜单与赛道（四阶境界分层 / 本周20人 / 全服殿堂）。</summary>
        public async Task<CloudMultiRankResult> FetchBoardAsync(
            RankBoardKind board,
            bool forceRefresh = false,
            int limit = 50,
            RankScopeKind scope = RankScopeKind.Global,
            int viewTier = 0)
        {
            if (_auditMockBoards != null && _auditMockBoards.TryGetValue(board, out var mock))
            {
                return mock;
            }

            string scopeKey = ScopeKey(scope);
            int myPower = PlayerData.Instance != null ? PlayerData.Instance.CurrentTeamPower() : 0;
            int localMyTier = ComputeDivisionTier(myPower);
            int effTier = (viewTier >= 1 && viewTier <= 4) ? viewTier : localMyTier;
            string storageScope = scope == RankScopeKind.Tier ? $"tier_{effTier}" : scopeKey;

            if (!BackendService.Instance.Available)
            {
                var cached = ReadBoardCache(board, scope, effTier);
                if (cached != null) return cached;
                return new CloudMultiRankResult
                {
                    Board = BoardKey(board),
                    Scope = scopeKey,
                    Top = new List<BackendMultiRankRow>(),
                    Self = BuildMyLocalEntry(),
                    Rank = 0,
                    Total = 0,
                    MyTier = localMyTier,
                    ViewTier = effTier,
                    DivisionName = DivisionName(effTier),
                    MyDivisionName = DivisionName(localMyTier),
                    NextTierPower = DivisionNextPower(localMyTier),
                    WeekKey = Gameplay.CatchupLiveOpsService.CurrentBeijingWeekKey(),
                    WeeklyTier = 1,
                    WeeklyBracket = 1,
                    OfflineFallback = true,
                };
            }

            try
            {
                if (forceRefresh)
                {
                    var snap = BuildCurrentSnapshot();
                    await ReportAsync(snap);
                    if (snap.Floor > 0) PlatformService.ReportDouyinImRank(snap.Floor);
                }
                else
                {
                    _ = SubmitAllBoardsIfDirtyAsync();
                }

                await BackendService.Instance.EnsureTokenAsync();
                var res = await BackendService.Instance.ListMultiRankAsync(
                    BoardKey(board), limit, scopeKey,
                    tier: scope == RankScopeKind.Tier ? effTier : 0,
                    myPower: myPower);
                int resolvedMyTier = res?.MyTier >= 1 && res.MyTier <= 4 ? res.MyTier : localMyTier;
                int resolvedViewTier = res?.ViewTier >= 1 && res.ViewTier <= 4 ? res.ViewTier : effTier;
                var result = new CloudMultiRankResult
                {
                    Board = res?.Board ?? BoardKey(board),
                    Scope = !string.IsNullOrEmpty(res?.Scope) ? res.Scope : scopeKey,
                    Top = res?.Top ?? new List<BackendMultiRankRow>(),
                    Self = res?.Self,
                    Rank = res?.Rank ?? 0,
                    Total = res?.Total ?? 0,
                    MyLikes = res?.MyLikes ?? 0,
                    LikedToday = res?.LikedToday ?? new List<string>(),
                    AssistedToday = res?.AssistedToday ?? new List<string>(),
                    MyTier = resolvedMyTier,
                    ViewTier = resolvedViewTier,
                    DivisionName = !string.IsNullOrEmpty(res?.DivisionName) ? res.DivisionName : DivisionName(resolvedViewTier),
                    MyDivisionName = !string.IsNullOrEmpty(res?.MyDivisionName) ? res.MyDivisionName : DivisionName(resolvedMyTier),
                    NextTierPower = res?.NextTierPower > 0 ? res.NextTierPower : DivisionNextPower(resolvedMyTier),
                    TierMinPower = res?.TierMinPower ?? 0,
                    TierMaxPower = res?.TierMaxPower ?? 0,
                    CohortId = res?.CohortId ?? 0,
                    CohortDaysLeft = res?.CohortDaysLeft ?? Gameplay.CatchupLiveOpsService.MaxAccountAgeDays,
                    IsLegacyAccount = res?.IsLegacyAccount ?? false,
                    WeekKey = !string.IsNullOrEmpty(res?.WeekKey) ? res.WeekKey : Gameplay.CatchupLiveOpsService.CurrentBeijingWeekKey(),
                    WeeklyTier = res?.WeeklyTier > 0 ? res.WeeklyTier : 1,
                    WeeklyBracket = res?.WeeklyBracket > 0 ? res.WeeklyBracket : 1,
                    WeekEndsAtMs = res?.WeekEndsAtMs ?? 0L,
                    OfflineFallback = false,
                };
                if (result.LikedToday != null && result.LikedToday.Count > 0)
                {
                    PlayerData.Instance.SyncServerLikedToday(result.LikedToday);
                }
                if (result.CohortId > 0)
                {
                    PlayerData.Instance.SyncServerCohortId(result.CohortId);
                }
                string memKey = BoardScopeCacheKey(board, scope, resolvedViewTier);
                _memBoards[memKey] = result;
                PlatformService.SetStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(board), storageScope), JsonConvert.SerializeObject(result));
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Rank] 拉取榜单 {board}/{storageScope} 失败: {ex.Message}");
                var cached = ReadBoardCache(board, scope, effTier);
                if (cached != null) return cached;
                return new CloudMultiRankResult
                {
                    Board = BoardKey(board),
                    Scope = scopeKey,
                    Top = new List<BackendMultiRankRow>(),
                    Self = BuildMyLocalEntry(),
                    Rank = -1,
                    Total = 0,
                    MyTier = localMyTier,
                    ViewTier = effTier,
                    DivisionName = DivisionName(effTier),
                    MyDivisionName = DivisionName(localMyTier),
                    NextTierPower = DivisionNextPower(localMyTier),
                    WeekKey = Gameplay.CatchupLiveOpsService.CurrentBeijingWeekKey(),
                    WeeklyTier = 1,
                    WeeklyBracket = 1,
                    OfflineFallback = true,
                };
            }
        }

        /// <summary>仙友助战：挂载榜上大佬的王牌灵宠（免费 2 次 + 视频 2 次）并上报云端累计对方助战人气。</summary>
        public async Task<(RankAssistStatus status, Gameplay.AssistPetSpec armed, int newAssistCount)> BorrowAssistAsync(
            BackendMultiRankRow target,
            bool unlockedViaAd = false)
        {
            if (target == null) return (RankAssistStatus.InvalidTarget, null, 0);
            if (target.IsSelf) return (RankAssistStatus.SelfNotAllowed, null, target.AssistCount);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            string petId = !string.IsNullOrEmpty(target.LeaderPetId) && db.PetMap.ContainsKey(target.LeaderPetId)
                ? target.LeaderPetId
                : (target.TeamIds != null && target.TeamIds.Count > 0 && db.PetMap.ContainsKey(target.TeamIds[0]) ? target.TeamIds[0] : "");
            if (string.IsNullOrEmpty(petId)) return (RankAssistStatus.InvalidTarget, null, target.AssistCount);

            int idx = target.TeamIds != null ? Math.Max(0, target.TeamIds.IndexOf(petId)) : 0;
            int lv = (target.TeamLevels != null && idx < target.TeamLevels.Count && target.TeamLevels[idx] > 0) ? target.TeamLevels[idx] : 30;
            int star = (target.TeamStars != null && idx < target.TeamStars.Count && target.TeamStars[idx] > 0) ? target.TeamStars[idx] : 2;

            if (pd.FreeAssistsRemaining <= 0)
            {
                if (!unlockedViaAd)
                {
                    return (pd.AdAssistsRemaining > 0 ? RankAssistStatus.NeedAdUnlock : RankAssistStatus.NoQuotaLeft, null, target.AssistCount);
                }
                if (pd.AdAssistsRemaining <= 0)
                {
                    return (RankAssistStatus.NoQuotaLeft, null, target.AssistCount);
                }
            }

            var spec = new Gameplay.AssistPetSpec
            {
                PetId = petId,
                Level = lv,
                Star = star,
                OwnerName = string.IsNullOrEmpty(target.Name) ? "仙友" : target.Name,
                OwnerId = target.UserId ?? "",
            };

            int updatedAssists = target.AssistCount + 1;
            if (BackendService.Instance.Available && _auditMockBoards == null && !string.IsNullOrEmpty(target.UserId))
            {
                try
                {
                    await BackendService.Instance.EnsureTokenAsync();
                    var res = await BackendService.Instance.AssistRankTargetAsync(target.UserId);
                    if (res != null)
                    {
                        if (res.SelfBlocked) return (RankAssistStatus.SelfNotAllowed, null, target.AssistCount);
                        if (res.LimitReached) return (RankAssistStatus.NoQuotaLeft, null, target.AssistCount);
                        if (res.AssistCount > 0) updatedAssists = res.AssistCount;
                        if (res.PetSnapshot != null && !string.IsNullOrEmpty(res.PetSnapshot.PetId) && db.PetMap.ContainsKey(res.PetSnapshot.PetId))
                        {
                            spec.PetId = res.PetSnapshot.PetId;
                            spec.Level = Math.Max(1, res.PetSnapshot.Level);
                            spec.Star = Math.Max(1, res.PetSnapshot.Star);
                            if (!string.IsNullOrEmpty(res.PetSnapshot.OwnerName)) spec.OwnerName = res.PetSnapshot.OwnerName;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Rank] 云端助战上报失败（按本地挂载生效）: {ex.Message}");
                }
            }

            bool armedOk = pd.FreeAssistsRemaining > 0
                ? pd.ArmFriendAssist(spec)
                : pd.ConsumeAdAssistQuotaAndArm(spec);
            if (!armedOk) return (RankAssistStatus.NoQuotaLeft, null, target.AssistCount);

            target.AssistCount = updatedAssists;
            foreach (var kv in _memBoards)
            {
                if (kv.Value?.Top == null) continue;
                for (int i = 0; i < kv.Value.Top.Count; i++)
                {
                    if (kv.Value.Top[i] != null && kv.Value.Top[i].UserId == target.UserId)
                        kv.Value.Top[i].AssistCount = updatedAssists;
                }
            }
            return (RankAssistStatus.Ok, spec, updatedAssists);
        }

        /// <summary>点赞某位上榜灵师：校验防自赞 + 每日防重 + 每日 3 次发灵玉灵宠币 + 云端原子 +1。</summary>
        public async Task<(RankLikeStatus status, int newLikes, bool gotReward, int lingyu, int coins)> LikeEntryAsync(BackendMultiRankRow target)
        {
            if (target == null) return (RankLikeStatus.Failed, 0, false, 0, 0);
            if (target.IsSelf) return (RankLikeStatus.SelfNotAllowed, target.Likes, false, 0, 0);
            if (PlayerData.Instance.HasLikedRankTargetToday(target.UserId))
                return (RankLikeStatus.AlreadyLiked, target.Likes, false, 0, 0);

            int updatedLikes = target.Likes + 1;
            if (BackendService.Instance.Available && _auditMockBoards == null)
            {
                try
                {
                    await BackendService.Instance.EnsureTokenAsync();
                    var res = await BackendService.Instance.LikeRankTargetAsync(target.UserId);
                    if (res != null)
                    {
                        if (res.SelfBlocked) return (RankLikeStatus.SelfNotAllowed, target.Likes, false, 0, 0);
                        if (res.AlreadyLiked)
                        {
                            PlayerData.Instance.SyncServerLikedToday(new[] { target.UserId });
                            return (RankLikeStatus.AlreadyLiked, res.Likes > 0 ? res.Likes : target.Likes, false, 0, 0);
                        }
                        if (res.Likes > 0) updatedLikes = res.Likes;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[Rank] 云端点赞失败（按本地防重记账）: {ex.Message}");
                }
            }

            target.Likes = updatedLikes;
            // 同步更新各内存榜缓存中该玩家的获赞数
            foreach (var kv in _memBoards)
            {
                if (kv.Value?.Top == null) continue;
                for (int i = 0; i < kv.Value.Top.Count; i++)
                {
                    if (kv.Value.Top[i] != null && kv.Value.Top[i].UserId == target.UserId)
                        kv.Value.Top[i].Likes = updatedLikes;
                }
            }
            if (_auditMockBoards != null)
            {
                foreach (var kv in _auditMockBoards)
                {
                    if (kv.Value?.Top == null) continue;
                    for (int i = 0; i < kv.Value.Top.Count; i++)
                    {
                        if (kv.Value.Top[i] != null && kv.Value.Top[i].UserId == target.UserId)
                            kv.Value.Top[i].Likes = updatedLikes;
                    }
                }
            }

            var (granted, lingyu, coins) = PlayerData.Instance.RecordRankLikeToday(target.UserId);
            return (RankLikeStatus.Ok, updatedLikes, granted, lingyu, coins);
        }

        // ── 历史兼容接口（保持既有单测与旧代码调用零破坏）──

        public async Task<CloudRankResult> RefreshForceAsync(int limit = 10)
        {
            int floor = EffectiveTowerRankFloor();
            if (floor > 0)
            {
                var snap = BuildCurrentSnapshot(floor);
                await ReportAsync(snap);
                PlatformService.ReportDouyinImRank(floor);
            }
            return await FetchAsync(limit);
        }

        public async Task<CloudRankResult> FetchAsync(int limit = 10)
        {
            if (!BackendService.Instance.Available) return ReadCache() ?? new CloudRankResult();
            try
            {
                await BackendService.Instance.EnsureTokenAsync();
                var res = await BackendService.Instance.ListTowerRankAsync(limit);
                var result = new CloudRankResult
                {
                    Items = res?.Items ?? new List<BackendTowerRankRow>(),
                    Self = res?.Self,
                };
                _memList = result;
                PlatformService.SetStorageSync(CloudConfig.RankListCacheKey, JsonConvert.SerializeObject(result));
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Rank] 云榜拉取失败: {ex.Message}");
                return ReadCache() ?? new CloudRankResult();
            }
        }

        // ── 荣耀称号 / 成绩格式化 / 追赶文案工具 ──

        public static (string title, int tier) HonorTitleFor(int rank, BackendMultiRankRow row)
        {
            if (rank == 1) return ("太虚仙尊", 1);
            if (row != null && row.IsSelf && Gameplay.ShopLiveOpsService.ComputeCollectionBonus(PlayerData.Instance.Raw).HasHonorTitle)
                return ("霓裳仙尊", 1);
            if (rank >= 2 && rank <= 3) return ("九霄灵主", 2);
            if (rank >= 4 && rank <= 10) return ("御兽宗师", 3);
            int tower = row?.TowerFloor ?? 0;
            int stage = row?.StageCleared ?? 0;
            int power = row?.Power ?? 0;
            if (tower >= 100 || power >= 30000) return ("太虚仙尊", 1);
            if (tower >= 40 || power >= 16000 || stage >= 80) return ("九霄灵主", 2);
            if (tower >= 12 || power >= 6000 || stage >= 24) return ("御兽宗师", 3);
            return ("问道灵师", 4);
        }

        public static string FormatPower(int power)
        {
            if (power >= 100000) return $"{power / 10000f:0.#}万";
            if (power >= 10000) return $"{power / 10000f:0.##}万";
            return power.ToString("N0");
        }

        public static string FormatBoardScore(RankBoardKind board, BackendMultiRankRow row, RankScopeKind scope = RankScopeKind.Global)
        {
            if (row == null) return "—";
            if (scope == RankScopeKind.Weekly)
            {
                int d = Math.Max(0, row.WeeklyDelta);
                switch (board)
                {
                    case RankBoardKind.Stage:
                        return d > 0 ? $"本周 +{d} 关" : "本周待冲刺";
                    case RankBoardKind.Power:
                        return d > 0 ? $"本周 +{FormatPower(d)}" : "本周待冲刺";
                    case RankBoardKind.Codex:
                        return d > 0 ? $"本周 +{d} 只" : "本周待冲刺";
                    default:
                        return d > 0 ? $"本周 +{d} 层" : "本周待冲刺";
                }
            }
            switch (board)
            {
                case RankBoardKind.Stage:
                    if (row.StageCleared <= 0) return "初入仙途";
                    return !string.IsNullOrEmpty(row.MaxStageLabel)
                        ? $"{row.MaxStageLabel} · ★{row.StageStars}"
                        : $"过{row.StageCleared}关 · ★{row.StageStars}";
                case RankBoardKind.Power:
                    return row.Power > 0 ? $"战力 {FormatPower(row.Power)}" : "整装待发";
                case RankBoardKind.Codex:
                    return row.CodexCount > 0 ? $"收集 {row.CodexCount}只 · ★{row.CodexStars}" : "收集 0只";
                default:
                    return row.TowerFloor > 0 ? $"第 {row.TowerFloor} 层" : "尚未登塔";
            }
        }

        public static string FormatShortPodiumScore(RankBoardKind board, BackendMultiRankRow row, RankScopeKind scope = RankScopeKind.Global)
        {
            if (row == null) return "—";
            if (scope == RankScopeKind.Weekly)
            {
                int d = Math.Max(0, row.WeeklyDelta);
                switch (board)
                {
                    case RankBoardKind.Stage: return $"本周 +{d}关";
                    case RankBoardKind.Power: return $"本周 +{FormatPower(d)}";
                    case RankBoardKind.Codex: return $"本周 +{d}只";
                    default: return $"本周 +{d}层";
                }
            }
            switch (board)
            {
                case RankBoardKind.Stage:
                    return !string.IsNullOrEmpty(row.MaxStageLabel) ? $"{row.MaxStageLabel} (★{row.StageStars})" : $"过{row.StageCleared}关";
                case RankBoardKind.Power:
                    return $"战力 {FormatPower(row.Power)}";
                case RankBoardKind.Codex:
                    return $"图鉴 {row.CodexCount}只";
                default:
                    return $"第 {row.TowerFloor} 层";
            }
        }

        public static string FormatChaseTarget(
            RankBoardKind board,
            BackendMultiRankRow me,
            int myRank,
            BackendMultiRankRow prev,
            int otherCount,
            bool chasingTail,
            bool loading)
        {
            if (loading) return "正在同步你的最新全服排名…";
            if (myRank < 0) return "网络开小差 · 本地进度已安全保留";
            if (board == RankBoardKind.Tower && (me == null || me.TowerFloor <= 0))
            {
                return PlayerData.Instance.IsFeatureUnlocked("tower")
                    ? "前往通天塔攀登第 1 层即可上榜！"
                    : "通关第一章开启通天塔即可登榜";
            }
            if (myRank == 1 && otherCount > 0) return "全服第一魁首 · 傲视群雄！";
            if (myRank == 1) return "暂居榜首 · 快来邀好友切磋一战";
            if (prev != null && me != null)
            {
                string goal = chasingTail ? $"冲进前{Math.Max(1, otherCount + 1)}名" : $"升至第{myRank - 1}名";
                switch (board)
                {
                    case RankBoardKind.Power:
                        int diffP = Math.Max(1, prev.Power - me.Power + 1);
                        return $"差 {FormatPower(diffP)} 战力{goal}";
                    case RankBoardKind.Stage:
                        if (me.StageCleared < prev.StageCleared)
                            return $"再闯 {Math.Max(1, prev.StageCleared - me.StageCleared)} 关{goal}";
                        return $"再夺 {Math.Max(1, prev.StageStars - me.StageStars + 1)} 星{goal}";
                    case RankBoardKind.Codex:
                        if (me.CodexCount < prev.CodexCount)
                            return $"再收集 {Math.Max(1, prev.CodexCount - me.CodexCount)} 只灵宠{goal}";
                        return $"灵宠升星 +{Math.Max(1, prev.CodexStars - me.CodexStars + 1)} 星{goal}";
                    default:
                        int diffF = Math.Max(1, prev.TowerFloor - me.TowerFloor + 1);
                        return $"再登 {diffF} 层{goal}";
                }
            }
            return HasAuthorizedHostProfile()
                ? $"{ResolveDisplayName()} · 持续精进稳步冲榜"
                : $"点击右侧「授权头像」展示{PlatformService.HostDisplayName}名片";
        }
    }
}
