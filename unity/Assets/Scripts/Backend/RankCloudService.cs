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
        [JsonProperty("top")] public List<BackendMultiRankRow> Top = new List<BackendMultiRankRow>();
        [JsonProperty("self")] public BackendMultiRankRow Self;
        [JsonProperty("rank")] public int Rank;
        [JsonProperty("total")] public int Total;
        [JsonProperty("myLikes")] public int MyLikes;
        [JsonProperty("likedToday")] public List<string> LikedToday = new List<string>();
        [JsonProperty("offlineFallback")] public bool OfflineFallback;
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
        private readonly Dictionary<RankBoardKind, CloudMultiRankResult> _memBoards = new Dictionary<RankBoardKind, CloudMultiRankResult>();
        private Dictionary<RankBoardKind, CloudMultiRankResult> _auditMockBoards;
        private static HostProfileData _memProfile;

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
                PlatformService.RemoveStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(b)));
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

        public CloudMultiRankResult ReadBoardCache(RankBoardKind board)
        {
            if (_auditMockBoards != null && _auditMockBoards.TryGetValue(board, out var mock))
                return mock;
            if (_memBoards.TryGetValue(board, out var mem) && mem != null)
                return mem;
            string raw = PlatformService.GetStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(board)));
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var parsed = JsonConvert.DeserializeObject<CloudMultiRankResult>(raw);
                if (parsed != null) _memBoards[board] = parsed;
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

        /// <summary>拉取指定榜单（支持强制先上报最新四榜成绩再拉前 50 名）。</summary>
        public async Task<CloudMultiRankResult> FetchBoardAsync(RankBoardKind board, bool forceRefresh = false, int limit = 50)
        {
            if (_auditMockBoards != null && _auditMockBoards.TryGetValue(board, out var mock))
            {
                return mock;
            }

            if (!BackendService.Instance.Available)
            {
                var cached = ReadBoardCache(board);
                if (cached != null) return cached;
                return new CloudMultiRankResult
                {
                    Board = BoardKey(board),
                    Top = new List<BackendMultiRankRow>(),
                    Self = BuildMyLocalEntry(),
                    Rank = 0,
                    Total = 0,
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
                var res = await BackendService.Instance.ListMultiRankAsync(BoardKey(board), limit);
                var result = new CloudMultiRankResult
                {
                    Board = res?.Board ?? BoardKey(board),
                    Top = res?.Top ?? new List<BackendMultiRankRow>(),
                    Self = res?.Self,
                    Rank = res?.Rank ?? 0,
                    Total = res?.Total ?? 0,
                    MyLikes = res?.MyLikes ?? 0,
                    LikedToday = res?.LikedToday ?? new List<string>(),
                    OfflineFallback = false,
                };
                if (result.LikedToday != null && result.LikedToday.Count > 0)
                {
                    PlayerData.Instance.SyncServerLikedToday(result.LikedToday);
                }
                _memBoards[board] = result;
                PlatformService.SetStorageSync(CloudConfig.RankBoardCacheKey(BoardKey(board)), JsonConvert.SerializeObject(result));
                return result;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Rank] 拉取榜单 {board} 失败: {ex.Message}");
                var cached = ReadBoardCache(board);
                if (cached != null) return cached;
                return new CloudMultiRankResult
                {
                    Board = BoardKey(board),
                    Top = new List<BackendMultiRankRow>(),
                    Self = BuildMyLocalEntry(),
                    Rank = -1,
                    Total = 0,
                    OfflineFallback = true,
                };
            }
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

        public static string FormatBoardScore(RankBoardKind board, BackendMultiRankRow row)
        {
            if (row == null) return "—";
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

        public static string FormatShortPodiumScore(RankBoardKind board, BackendMultiRankRow row)
        {
            if (row == null) return "—";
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
                : "点击右侧「授权头像」展示微信名片";
        }
    }
}
