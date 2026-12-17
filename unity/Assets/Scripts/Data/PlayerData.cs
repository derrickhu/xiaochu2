using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Gameplay;
using UnityEngine;

namespace PetTower.Data
{
    public sealed class HomeDisplayResult
    {
        public int Chapter;
        public string StageId;
    }

    public sealed class RecruitResult
    {
        public string PetId;
        public bool Duplicate;
        public int Shards;
    }

    public enum RankBoardKind
    {
        Tower = 0,
        Stage = 1,
        Power = 2,
        Codex = 3,
    }

    public sealed class RankMilestoneDef
    {
        public int Target;
        public string Name;
        public int Lingyu;
        public int Coins;
        public int Tickets;
        public int Exp;
        public int UniversalShards;
        public int ImprintEssence;
    }

    public sealed class RankRewardBundle
    {
        public int Lingyu;
        public int Coins;
        public int Tickets;
        public int Exp;
        public int UniversalShards;
        public int ImprintEssence;
        public int ClaimedCount;

        public bool Any => Lingyu > 0 || Coins > 0 || Tickets > 0 || Exp > 0 || UniversalShards > 0 || ImprintEssence > 0;
    }

    /// <summary>
    /// 玩家运行时存档管理（1:1 对齐 src/game/PlayerData.ts）。
    /// 所有读写均经 PersistService 落盘并自动触发 CloudSyncManager 防抖同步。
    /// </summary>
    public sealed partial class PlayerData
    {
        public static readonly PlayerData Instance = new PlayerData();

        private SaveData _data;
        private bool _loaded;
        private bool _deferredSaveDirty;
        private int _batchDeferredDepth;
        private Coroutine _deferredSaveRoutine;

        public bool HasDeferredSave => _deferredSaveDirty;

        /// <summary>
        /// 合并作用域内多次 Save() 为单次防抖延迟落盘（如「开始战斗」同时扣体力+记关+标引导+扣秘境次数）：
        /// 消除点击瞬间连续 2~4 次反射序列化 + 6~12 次微信同步存储 I/O 卡顿；EditMode 单测下仍立即同步落盘。
        /// </summary>
        public void RunWithDeferredSave(Action body, float delaySec = 0.45f)
        {
            if (body == null) return;
            _batchDeferredDepth++;
            try
            {
                body();
            }
            finally
            {
                _batchDeferredDepth = Math.Max(0, _batchDeferredDepth - 1);
                if (_batchDeferredDepth == 0 && _deferredSaveDirty)
                {
                    SaveDeferred(delaySec);
                }
            }
        }

        public void MarkDeferredSaveDirty()
        {
            _deferredSaveDirty = true;
        }

        /// <summary>防抖延迟落盘（用于切章/选关/体力自动恢复等高频轻状态，杜绝点按钮瞬间的双槽同步 wx.setStorageSync 卡顿）。</summary>
        public void SaveDeferred(float delaySec = 0.40f)
        {
            EnsureLoaded();
            _deferredSaveDirty = true;
            OnChanged?.Invoke();
            if (!Application.isPlaying)
            {
                FlushDeferredSave();
                return;
            }
            if (_deferredSaveRoutine != null) PetTower.Core.GameCoroutineRunner.Stop(_deferredSaveRoutine);
            _deferredSaveRoutine = PetTower.Core.GameCoroutineRunner.Run(DeferredSaveRoutine(delaySec));
        }

        private System.Collections.IEnumerator DeferredSaveRoutine(float delaySec)
        {
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, delaySec));
            _deferredSaveRoutine = null;
            FlushDeferredSave();
        }

        public void FlushDeferredSave()
        {
            if (_deferredSaveRoutine != null)
            {
                PetTower.Core.GameCoroutineRunner.Stop(_deferredSaveRoutine);
                _deferredSaveRoutine = null;
            }
            if (!_deferredSaveDirty) return;
            _deferredSaveDirty = false;
            Save();
        }

        public event Action OnChanged;
        public event Action<string> OnCloudReloaded;
        public static event Action OnWipeReset;

        public SaveData Raw
        {
            get
            {
                EnsureLoaded();
                return _data;
            }
        }

        public void ResetForTest()
        {
            _loaded = false;
            _data = null;
            OnChanged = null;
            OnCloudReloaded = null;
        }

        public void EnsureLoaded()
        {
            if (!_loaded) Load();
        }

        public void Load()
        {
            if (_loaded) return;
            _loaded = true;
            var db = BalanceDatabase.Instance;

            // 1. 主存档槽解析；若主槽 JSON 虽为对象但字段异常导致 ParseJson 失败，自动回退备份槽，绝不轻易清空玩家存档
            string primary = PersistService.Instance.ReadRaw(CloudConfig.SaveKey);
            if (!string.IsNullOrWhiteSpace(primary))
            {
                try
                {
                    _data = SaveMigration.ParseJson(primary, db);
                    return;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[PlayerData] 主存档解析失败，尝试回退备份槽: {ex.Message}");
                }
            }

            string backup = PersistService.Instance.ReadRaw(CloudConfig.SaveBackupKey);
            if (!string.IsNullOrWhiteSpace(backup))
            {
                try
                {
                    _data = SaveMigration.ParseJson(backup, db);
                    return;
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[PlayerData] 备份槽解析失败: {ex.Message}");
                }
            }

            // 若主槽或备份槽曾有非空数据但全部损坏，返回内存初始档且不立刻覆盖原槽位
            if (!string.IsNullOrWhiteSpace(primary) || !string.IsNullOrWhiteSpace(backup))
            {
                _data = SaveMigration.InitialData(db);
                return;
            }

            try
            {
                string legacy = PersistService.Instance.ReadRaw(CloudConfig.LegacySaveKey);
                if (!string.IsNullOrWhiteSpace(legacy))
                {
                    _data = SaveMigration.MigrateLegacyJson(legacy, db);
                    Save();
                    return;
                }

                for (int i = 0; i < CloudConfig.DevLegacySaveKeys.Length; i++)
                {
                    string devRaw = PersistService.Instance.ReadRaw(CloudConfig.DevLegacySaveKeys[i]);
                    if (!string.IsNullOrWhiteSpace(devRaw))
                    {
                        _data = SaveMigration.ParseJson(devRaw, db);
                        Save();
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PlayerData] 历史存档迁移失败，回退初始档: {ex.Message}");
            }

            _data = SaveMigration.InitialData(db);
        }

        public void ReloadFromStorage(string reason = "manual")
        {
            Debug.LogWarning($"[PlayerData] 重新载入存档 reason={reason}");
            _loaded = false;
            Load();
            OnCloudReloaded?.Invoke(reason);
            OnChanged?.Invoke();
        }

        public void Save()
        {
            EnsureLoaded();
            if (_batchDeferredDepth > 0 && Application.isPlaying)
            {
                _deferredSaveDirty = true;
                return;
            }
            if (_deferredSaveRoutine != null)
            {
                PetTower.Core.GameCoroutineRunner.Stop(_deferredSaveRoutine);
                _deferredSaveRoutine = null;
            }
            _deferredSaveDirty = false;
            string json = SaveMigration.Serialize(_data);
            PersistService.Instance.WriteRaw(CloudConfig.SaveKey, json, markDirty: true);
            OnChanged?.Invoke();
        }

        // ═══════════ 资源 ═══════════

        public int Coins => Raw.Coins;
        public int Lingyu => Raw.Lingyu;
        public int Tickets => Raw.Tickets;
        public int Exp => Raw.Exp;
        public int UniversalShards => Raw.UniversalShards;

        public int ClearedChapterCount
        {
            get
            {
                EnsureLoaded();
                int maxCleared = 0;
                var db = BalanceDatabase.Instance;
                foreach (int ch in db.Chapters)
                {
                    if (ch < 1) continue;
                    var stages = db.GetStagesOfChapter(ch);
                    for (int i = 0; i < stages.Count; i++)
                    {
                        if (stages[i].IsBoss && IsCleared(stages[i].Id))
                        {
                            if (ch > maxCleared) maxCleared = ch;
                            break;
                        }
                    }
                }
                return Math.Max(1, maxCleared);
            }
        }

        public int StaminaCap => StaminaService.StaminaCap(ClearedChapterCount);

        public int Stamina
        {
            get
            {
                EnsureLoaded();
                if (StaminaService.SettleStamina(_data.Stamina, StaminaCap, null, null, EffectiveStaminaRegenScale))
                {
                    SaveDeferred();
                }
                return _data.Stamina.Value;
            }
        }

        public long MsToNextStamina => StaminaService.MsToNextPoint(Raw.Stamina, StaminaCap, null, null, EffectiveStaminaRegenScale);
        public long MsToFullStamina => StaminaService.MsToFull(Raw.Stamina, StaminaCap, null, null, EffectiveStaminaRegenScale);
        public bool HasStamina(int cost) => cost <= 0 || Stamina >= cost;

        public bool SpendStamina(int cost)
        {
            if (cost <= 0) return true;
            int cap = StaminaCap;
            if (Stamina < cost) return false;
            if (_data.Stamina.Value >= cap)
            {
                _data.Stamina.LastRegenMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            }
            _data.Stamina.Value -= cost;
            AddQuestProgressInternal("staminaSpend", cost, 0);
            Save();
            return true;
        }

        public void AddStamina(int amount)
        {
            if (amount <= 0) return;
            _ = Stamina;
            _data.Stamina.Value += amount;
            Save();
        }

        public void AddExp(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.Exp += amount;
            Save();
        }

        public void AddCoins(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.Coins += amount;
            Save();
        }

        public void AddLingyu(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.Lingyu += amount;
            Save();
        }

        public void AddUniversalShards(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.UniversalShards += amount;
            Save();
        }

        // ═══════════ 拥有与养成 ═══════════

        public List<string> OwnedPetIds
        {
            get
            {
                EnsureLoaded();
                var list = new List<string>();
                var pets = BalanceDatabase.Instance.Root.Pets;
                for (int i = 0; i < pets.Count; i++)
                {
                    if (_data.OwnedPets.ContainsKey(pets[i].Id)) list.Add(pets[i].Id);
                }
                return list;
            }
        }

        public bool IsOwned(string petId) => !string.IsNullOrEmpty(petId) && Raw.OwnedPets.ContainsKey(petId);

        public int PetLevel(string petId) =>
            Raw.OwnedPets.TryGetValue(petId, out var o) ? o.Level : BalanceDatabase.Instance.Root.Defaults.InitialPetLevel;

        public int PetStar(string petId) =>
            Raw.OwnedPets.TryGetValue(petId, out var o) ? o.Star : BalanceDatabase.Instance.Root.Defaults.InitialPetStar;

        public int PetShards(string petId)
        {
            if (Raw.OwnedPets.TryGetValue(petId, out var o)) return o.Shards;
            return Raw.PendingShards.TryGetValue(petId, out var p) ? p : 0;
        }

        public string EquippedSkinOf(string petId) =>
            Raw.EquippedSkins.TryGetValue(petId, out var sk) ? sk : null;

        /// <summary>返回灵宠当前局内外生效的皮肤 ID（优先已穿戴，其次 1 局免费试穿皮肤）。</summary>
        public string EffectiveSkinOf(string petId) =>
            ShopLiveOpsService.EffectiveSkinOf(Raw, petId);

        public int? LevelUpCost(string petId)
        {
            if (!Raw.OwnedPets.TryGetValue(petId, out var o)) return null;
            int maxLv = BalanceDatabase.Instance.GetStarProfile(o.Star).MaxLevel;
            if (o.Level >= maxLv) return null;
            return Formulas.PetExpToNext(o.Level);
        }

        public bool CanLevelUp(string petId)
        {
            var cost = LevelUpCost(petId);
            return cost.HasValue && Raw.Exp >= cost.Value;
        }

        public bool LevelUp(string petId, bool deferSave = false)
        {
            var cost = LevelUpCost(petId);
            if (!cost.HasValue || Raw.Exp < cost.Value) return false;
            _data.Exp -= cost.Value;
            _data.OwnedPets[petId].Level++;
            if (deferSave) _deferredSaveDirty = true;
            else Save();
            return true;
        }

        public bool UnlockPet(string petId)
        {
            var db = BalanceDatabase.Instance;
            if (!db.PetMap.ContainsKey(petId) || IsOwned(petId)) return false;
            int pending = 0;
            if (_data.PendingShards.TryGetValue(petId, out var ps))
            {
                pending = ps;
                _data.PendingShards.Remove(petId);
            }
            _data.OwnedPets[petId] = new OwnedPetData
            {
                Level = db.Root.Defaults.InitialPetLevel,
                Star = db.Root.Defaults.InitialPetStar,
                Shards = pending,
            };
            _data.RecruitedCount++;
            Save();
            return true;
        }

        /// <summary>
        /// 单一口径：是否已通关该章全部普通关且尚未拥有本章首领灵宠。
        /// 首页宝箱丝带红点与章节宝箱弹窗「立即领取」按钮严格共用本判定，彻底杜绝假红点或点进去领不了。
        /// </summary>
        public bool CanClaimChapterRewardPet(int chapter)
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            string petId = db.GetChapterRewardPet(chapter);
            if (string.IsNullOrEmpty(petId) || !db.PetMap.ContainsKey(petId)) return false;
            if (IsOwned(petId)) return false;
            var stages = db.GetStagesOfChapter(chapter);
            if (stages == null || stages.Count == 0) return false;
            for (int i = 0; i < stages.Count; i++)
            {
                if (StarsOf(stages[i].Id) <= 0) return false;
            }
            return true;
        }

        /// <summary>幂等领取/补领本章通关首领灵宠（全通本章且尚未拥有时直接收服并落盘）。</summary>
        public bool ClaimChapterRewardPet(int chapter)
        {
            if (!CanClaimChapterRewardPet(chapter)) return false;
            string petId = BalanceDatabase.Instance.GetChapterRewardPet(chapter);
            return UnlockPet(petId);
        }

        public string NextRecruit()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            var defTeam = new HashSet<string>(db.Root.Defaults.Team);
            var ordered = new List<(PetDef pet, int idx)>();
            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                var p = db.Root.Pets[i];
                if (!defTeam.Contains(p.Id)) ordered.Add((p, i));
            }
            ordered.Sort((a, b) =>
            {
                int rc = a.pet.Rarity.CompareTo(b.pet.Rarity);
                return rc != 0 ? rc : a.idx.CompareTo(b.idx);
            });
            for (int i = 0; i < ordered.Count; i++)
            {
                if (!IsOwned(ordered[i].pet.Id)) return ordered[i].pet.Id;
            }
            return null;
        }

        public int NextRecruitPrice() => Formulas.RecruitPrice(Raw.RecruitedCount);

        public RecruitResult RecruitNextPet()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            int price = NextRecruitPrice();
            if (_data.Coins < price) return null;

            string target = NextRecruit();
            if (!string.IsNullOrEmpty(target))
            {
                _data.Coins -= price;
                int pending = 0;
                if (_data.PendingShards.TryGetValue(target, out var ps))
                {
                    pending = ps;
                    _data.PendingShards.Remove(target);
                }
                _data.OwnedPets[target] = new OwnedPetData
                {
                    Level = db.Root.Defaults.InitialPetLevel,
                    Star = db.Root.Defaults.InitialPetStar,
                    Shards = pending,
                };
                _data.RecruitedCount++;
                Save();
                return new RecruitResult { PetId = target, Duplicate = false, Shards = 0 };
            }

            // 全收集 → 最高稀有拥有宠转碎片
            var owned = OwnedPetIds;
            if (owned.Count == 0) return null;
            string bestId = owned[0];
            int bestRarity = db.GetPet(bestId)?.Rarity ?? 0;
            for (int i = 1; i < owned.Count; i++)
            {
                int r = db.GetPet(owned[i])?.Rarity ?? 0;
                if (r > bestRarity) { bestRarity = r; bestId = owned[i]; }
            }
            _data.Coins -= price;
            int shards = db.Root.Economy.Recruit.DuplicateShards;
            _data.OwnedPets[bestId].Shards += shards;
            _data.RecruitedCount++;
            Save();
            return new RecruitResult { PetId = bestId, Duplicate = true, Shards = shards };
        }

        // ═══════════ 编队 ═══════════

        public IReadOnlyList<string> Team => Raw.Team;
        public string LeaderId => Raw.Team.Count > 0 ? Raw.Team[0] : null;
        public bool IsInTeam(string petId) => Raw.Team.Contains(petId);

        public bool AddToTeam(string petId)
        {
            if (!IsOwned(petId)) return false;
            if (_data.Team.Count >= BalanceDatabase.Instance.Root.Defaults.TeamSize) return false;
            if (_data.Team.Contains(petId)) return false;
            _data.Team.Add(petId);
            SanitizePetAssists();
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        public bool RemoveFromTeam(string petId)
        {
            if (_data.Team.Count <= 1) return false;
            int idx = _data.Team.IndexOf(petId);
            if (idx < 0) return false;
            _data.Team.RemoveAt(idx);
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        public bool SetLeader(string petId)
        {
            int idx = _data.Team.IndexOf(petId);
            if (idx <= 0) return false;
            string prev = _data.Team[0];
            _data.Team[0] = petId;
            _data.Team[idx] = prev;
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        /// <summary>一键指定副队长（移至队尾压阵位，与 0 号位主队长乘算触发双队长流派协同）。</summary>
        public bool SetCoLeader(string petId)
        {
            int idx = _data.Team.IndexOf(petId);
            int coSlot = _data.Team.Count - 1;
            if (idx < 0 || coSlot <= 0 || idx == coSlot) return false;
            string prev = _data.Team[coSlot];
            _data.Team[coSlot] = petId;
            _data.Team[idx] = prev;
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        /// <summary>一键应用智能推荐流派编队（严格校验已拥有、去重、不超过队伍上限，安全落盘）。</summary>
        public bool ApplyTeamPreset(IReadOnlyList<string> petIds)
        {
            if (petIds == null || petIds.Count == 0) return false;
            var db = BalanceDatabase.Instance;
            int maxSize = Math.Max(1, db?.Root?.Defaults?.TeamSize ?? 5);
            var next = new List<string>(maxSize);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < petIds.Count && next.Count < maxSize; i++)
            {
                string pid = petIds[i];
                if (string.IsNullOrEmpty(pid) || !seen.Add(pid)) continue;
                if (!IsOwned(pid)) continue;
                if (db != null && db.GetPet(pid) == null) continue;
                next.Add(pid);
            }
            if (next.Count == 0) return false;
            _data.Team.Clear();
            _data.Team.AddRange(next);
            SanitizePetAssists();
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        public enum TeamPlaceKind
        {
            None,
            Added,
            Replaced,
            Swapped,
        }

        public readonly struct TeamPlaceResult
        {
            public readonly TeamPlaceKind Kind;
            public readonly int TargetSlot;
            public readonly string ReplacedPetId;
            public readonly bool LeaderChanged;

            public TeamPlaceResult(TeamPlaceKind kind, int targetSlot, string replacedPetId, bool leaderChanged)
            {
                Kind = kind;
                TargetSlot = targetSlot;
                ReplacedPetId = replacedPetId;
                LeaderChanged = leaderChanged;
            }

            public bool Changed => Kind != TeamPlaceKind.None;
        }

        public bool SwapTeamSlots(int a, int b)
        {
            if (a == b || a < 0 || b < 0 || a >= _data.Team.Count || b >= _data.Team.Count) return false;
            string tmp = _data.Team[a];
            _data.Team[a] = _data.Team[b];
            _data.Team[b] = tmp;
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return true;
        }

        /// <summary>
        /// 拖拽灵宠放置到指定编队槽位（对标《宋江别慌张》直拖直换体验）：
        /// - 未上阵宠拖到已有灵宠的槽位 → 原位直接替换；
        /// - 未上阵宠拖到空槽位 → 直接补位上阵；
        /// - 已上阵宠拖到另一槽位 → 直接互换站位（拖入 0 号位即晋升队长）。
        /// </summary>
        public TeamPlaceResult PlacePetAtTeamSlot(string petId, int targetSlot)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(petId) || !IsOwned(petId))
                return new TeamPlaceResult(TeamPlaceKind.None, -1, null, false);

            int maxSize = Math.Max(1, BalanceDatabase.Instance.Root.Defaults.TeamSize);
            int slot = Math.Max(0, Math.Min(maxSize - 1, targetSlot));
            int existingIdx = _data.Team.IndexOf(petId);

            if (existingIdx >= 0)
            {
                int clamped = Math.Min(slot, _data.Team.Count - 1);
                if (clamped == existingIdx)
                    return new TeamPlaceResult(TeamPlaceKind.None, clamped, null, false);
                string other = _data.Team[clamped];
                _data.Team[clamped] = petId;
                _data.Team[existingIdx] = other;
                SyncCurrentTeamToActiveDeck();
                SaveDeferred(0.35f);
                return new TeamPlaceResult(TeamPlaceKind.Swapped, clamped, other, existingIdx == 0 || clamped == 0);
            }

            if (slot < _data.Team.Count)
            {
                string prev = _data.Team[slot];
                _data.Team[slot] = petId;
                SanitizePetAssists();
                SyncCurrentTeamToActiveDeck();
                SaveDeferred(0.35f);
                return new TeamPlaceResult(TeamPlaceKind.Replaced, slot, prev, slot == 0);
            }

            if (_data.Team.Count >= maxSize)
                return new TeamPlaceResult(TeamPlaceKind.None, -1, null, false);

            _data.Team.Add(petId);
            int addedAt = _data.Team.Count - 1;
            SanitizePetAssists();
            SyncCurrentTeamToActiveDeck();
            SaveDeferred(0.35f);
            return new TeamPlaceResult(TeamPlaceKind.Added, addedAt, null, addedAt == 0);
        }

        // ═══════════ 关卡与章节进度 ═══════════

        public int StarsOf(string stageId) =>
            !string.IsNullOrEmpty(stageId) && Raw.Stars.TryGetValue(stageId, out var s) ? s : 0;

        public bool IsCleared(string stageId) => StarsOf(stageId) > 0;
        public bool IsRepeatClear(string stageId) => StarsOf(stageId) > 0;

        public bool IsEliteStageId(string stageId)
        {
            string suffix = BalanceDatabase.Instance.Root.EliteMode?.IdSuffix ?? "_elite";
            return !string.IsNullOrEmpty(stageId) && stageId.EndsWith(suffix, StringComparison.Ordinal);
        }

        public string BaseStageIdOf(string stageId)
        {
            string suffix = BalanceDatabase.Instance.Root.EliteMode?.IdSuffix ?? "_elite";
            if (!string.IsNullOrEmpty(stageId) && stageId.EndsWith(suffix, StringComparison.Ordinal))
                return stageId.Substring(0, stageId.Length - suffix.Length);
            return stageId;
        }

        public bool IsEliteUnlocked(StageDef baseStage)
        {
            if (baseStage == null || (baseStage.Type != "normal" && baseStage.Type != "boss") || IsEliteStageId(baseStage.Id))
                return false;
            int need = BalanceDatabase.Instance.Root.EliteMode?.UnlockStars ?? 3;
            return StarsOf(baseStage.Id) >= need;
        }

        public StageDef NextUnlockedEliteStage(string currentEliteStageId)
        {
            if (!IsEliteStageId(currentEliteStageId)) return null;
            var db = BalanceDatabase.Instance;
            var nextBase = db.NextMainlineStage(BaseStageIdOf(currentEliteStageId));
            if (nextBase == null || !IsEliteUnlocked(nextBase)) return null;
            return db.GetOrBuildEliteStage(nextBase);
        }

        /// <summary>为满关老玩家查找全主线第一关「已解锁精英资格但尚未通关精英」的目标原关卡，避免满关后陷入断头路。</summary>
        public StageDef FindNextUnclearEliteStage()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            string suffix = db.Root.EliteMode?.IdSuffix ?? "_elite";
            var stages = db.Root.Stages;
            for (int i = 0; i < stages.Count; i++)
            {
                var st = stages[i];
                if (!IsEliteUnlocked(st)) continue;
                if (StarsOf(st.Id + suffix) <= 0) return st;
            }
            return null;
        }

        public bool IsUnlocked(StageDef stage)
        {
            if (stage == null) return false;
            var db = BalanceDatabase.Instance;
            if (stage.Index == 1)
            {
                if (stage.Chapter == 1) return true;
                var prevCh = db.GetStagesOfChapter(stage.Chapter - 1);
                for (int i = 0; i < prevCh.Count; i++)
                {
                    if (prevCh[i].IsBoss) return IsCleared(prevCh[i].Id);
                }
                return true;
            }
            var curCh = db.GetStagesOfChapter(stage.Chapter);
            for (int i = 0; i < curCh.Count; i++)
            {
                if (curCh[i].Index == stage.Index - 1) return IsCleared(curCh[i].Id);
            }
            return false;
        }

        public bool IsChapterUnlocked(int chapter)
        {
            var stages = BalanceDatabase.Instance.GetStagesOfChapter(chapter);
            for (int i = 0; i < stages.Count; i++)
            {
                if (stages[i].Index == 1) return IsUnlocked(stages[i]);
            }
            return false;
        }

        public int LatestUnlockedChapter
        {
            get
            {
                var chapters = BalanceDatabase.Instance.Chapters;
                int latest = 1;
                for (int i = 0; i < chapters.Count; i++)
                {
                    if (IsChapterUnlocked(chapters[i])) latest = chapters[i];
                }
                return latest;
            }
        }

        public void SetHomeChapter(int chapter)
        {
            if (chapter <= 0 || !IsChapterUnlocked(chapter)) return;
            if (Raw.HomeChapter == chapter) return;
            _data.HomeChapter = chapter;
            SaveDeferred();
        }

        public void SetHomeStage(string stageId)
        {
            var stage = BalanceDatabase.Instance.GetStage(stageId);
            if (stage == null || !IsChapterUnlocked(stage.Chapter)) return;
            if (Raw.HomeStageId == stage.Id && Raw.HomeChapter == stage.Chapter) return;
            _data.HomeStageId = stage.Id;
            _data.HomeChapter = stage.Chapter;
            SaveDeferred();
        }

        public void ClearHomeStage()
        {
            if (string.IsNullOrEmpty(Raw.HomeStageId)) return;
            _data.HomeStageId = "";
            SaveDeferred();
        }

        public HomeDisplayResult ResolveHomeDisplay(int? preferredChapter = null)
        {
            var db = BalanceDatabase.Instance;
            int chapter = preferredChapter.HasValue && IsChapterUnlocked(preferredChapter.Value)
                ? preferredChapter.Value
                : (Raw.HomeChapter > 0 && IsChapterUnlocked(Raw.HomeChapter) ? Raw.HomeChapter : LatestUnlockedChapter);

            var stages = db.GetStagesOfChapter(chapter);
            string stageId = null;

            // 1:1 对齐 src/balance/chapterMap.ts walkHomeStage：若已记录同章落点关，优先从该关顺序推进至下一未通关
            if (!string.IsNullOrEmpty(Raw.HomeStageId))
            {
                int anchorIdx = -1;
                for (int i = 0; i < stages.Count; i++)
                {
                    if (stages[i].Id == Raw.HomeStageId) { anchorIdx = i; break; }
                }
                if (anchorIdx >= 0)
                {
                    if (StarsOf(stages[anchorIdx].Id) == 0 && IsUnlocked(stages[anchorIdx]))
                    {
                        stageId = stages[anchorIdx].Id;
                    }
                    else
                    {
                        for (int i = anchorIdx + 1; i < stages.Count; i++)
                        {
                            if (!IsUnlocked(stages[i])) break;
                            if (StarsOf(stages[i].Id) == 0) { stageId = stages[i].Id; break; }
                        }
                    }
                }
            }

            if (string.IsNullOrEmpty(stageId))
            {
                for (int i = 0; i < stages.Count; i++)
                {
                    if (!IsUnlocked(stages[i])) break;
                    if (StarsOf(stages[i].Id) == 0)
                    {
                        stageId = stages[i].Id;
                        break;
                    }
                }
            }
            return new HomeDisplayResult { Chapter = chapter, StageId = stageId };
        }

        /// <summary>通关结算（1:1 对齐 src/game/PlayerData.ts recordClear），返回首通灵玉。</summary>
        public int RecordClear(string stageId, int stars, int coins)
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            int best = StarsOf(stageId);
            bool firstClear = best == 0 && stars > 0;
            if (stars > best) _data.Stars[stageId] = stars;
            int earnedCoins = firstClear ? coins : (int)Math.Floor(coins * db.Root.Economy.Coin.RepeatClearPct);
            _data.Coins += earnedCoins;

            int lingyu = 0;
            if (firstClear)
            {
                var st = db.GetStage(stageId);
                lingyu = st != null && st.IsBoss
                    ? db.Root.Economy.Milestone.BossFirstClearLingyu
                    : db.Root.Economy.Milestone.FirstClearLingyu;
                _data.Lingyu += lingyu;
            }
            CatchupLiveOpsService.CheckAndMarkGraduation(_data);
            Save();
            return lingyu;
        }

        public sealed class StageSweepResult
        {
            public bool Success;
            public string FailReason;
            public int SweepCount;
            public int StaminaCost;
            public int Coins;
            public int Exp;
            public int UniversalShards;
            public bool FirstWinApplied;
            public bool CatchupApplied;
        }

        /// <summary>
        /// 三星已通关关卡一键扫荡（与实战三星重复通关 100% 同源公式：首胜倍率 + 新秀追赶 + 重复折算 + 通用碎片 + 日常任务推进）。
        /// </summary>
        public StageSweepResult SweepStage(StageDef stage)
        {
            EnsureLoaded();
            if (stage == null)
            {
                return new StageSweepResult { Success = false, FailReason = "invalid_stage" };
            }
            if (StarsOf(stage.Id) < 3)
            {
                return new StageSweepResult { Success = false, FailReason = "not_3_star" };
            }

            var db = BalanceDatabase.Instance;
            // 扫荡永远按关卡类型标准体力扣费（避免第 1 章新手免体被一键扫荡无限白嫖）
            int stamCost = Math.Max(
                StaminaService.StageStaminaCost(stage, false, false, db),
                Math.Max(1, db.GetStageType(stage.Type).StaminaCost));
            if (!HasStamina(stamCost))
            {
                return new StageSweepResult { Success = false, FailReason = "no_stamina", StaminaCost = stamCost };
            }
            if (!SpendStamina(stamCost))
            {
                return new StageSweepResult { Success = false, FailReason = "no_stamina", StaminaCost = stamCost };
            }

            int rawCoins = Formulas.StageCoinReward(stage.EffectiveChapter, 3, stage.Type, db);
            var drops = Formulas.StageDrops(stage.DropTableId, stage.EffectiveChapter, 3, stage.Type, db);

            bool firstWin = ConsumeFirstWin();
            double fwMult = db.Root.DailyQuests?.FirstWinMult ?? 1.5;
            int baseCoins = firstWin ? (int)Math.Floor(rawCoins * fwMult) : rawCoins;
            int baseExp = firstWin ? (int)Math.Floor(drops.Exp * fwMult) : drops.Exp;

            bool catchupApplied = false;
            double catchupMult = CatchupRewardMultiplier;
            if (catchupMult > 1.001)
            {
                baseCoins = (int)Math.Floor(baseCoins * catchupMult);
                baseExp = (int)Math.Floor(baseExp * catchupMult);
                catchupApplied = true;
            }

            double repPct = db.Root.Economy.Coin.RepeatClearPct;
            int grantedCoins = (int)Math.Floor(baseCoins * repPct);
            int grantedExp = (int)Math.Floor(baseExp * repPct);
            int grantedUniv = drops.Universal;

            if (grantedCoins > 0) _data.Coins += grantedCoins;
            if (grantedExp > 0) _data.Exp += grantedExp;
            if (grantedUniv > 0) _data.UniversalShards += grantedUniv;

            AddQuestProgressInternal("stageClear", 1, 0);
            CatchupLiveOpsService.CheckAndMarkGraduation(_data);
            Save();

            return new StageSweepResult
            {
                Success = true,
                SweepCount = 1,
                StaminaCost = stamCost,
                Coins = grantedCoins,
                Exp = grantedExp,
                UniversalShards = grantedUniv,
                FirstWinApplied = firstWin,
                CatchupApplied = catchupApplied,
            };
        }

        /// <summary>
        /// 三星关卡批量连扫（1~5 次，单次事务落盘防多槽重复写盘；体力不足按实际可扫次数止步或返回 no_stamina）。
        /// </summary>
        public StageSweepResult SweepStageBatch(StageDef stage, int requestedCount)
        {
            EnsureLoaded();
            int targetCount = Math.Max(1, Math.Min(5, requestedCount));
            if (stage == null) return new StageSweepResult { Success = false, FailReason = "invalid_stage" };
            if (StarsOf(stage.Id) < 3) return new StageSweepResult { Success = false, FailReason = "not_3_star" };

            var db = BalanceDatabase.Instance;
            int perCost = Math.Max(
                StaminaService.StageStaminaCost(stage, false, false, db),
                Math.Max(1, db.GetStageType(stage.Type).StaminaCost));
            int affordable = Stamina / perCost;
            if (affordable <= 0)
            {
                return new StageSweepResult { Success = false, FailReason = "no_stamina", StaminaCost = perCost };
            }
            int runs = Math.Min(targetCount, affordable);
            var agg = new StageSweepResult { Success = true };

            RunWithDeferredSave(() =>
            {
                for (int i = 0; i < runs; i++)
                {
                    var one = SweepStage(stage);
                    if (!one.Success) break;
                    agg.SweepCount++;
                    agg.StaminaCost += one.StaminaCost;
                    agg.Coins += one.Coins;
                    agg.Exp += one.Exp;
                    agg.UniversalShards += one.UniversalShards;
                    if (one.FirstWinApplied) agg.FirstWinApplied = true;
                    if (one.CatchupApplied) agg.CatchupApplied = true;
                }
            });

            if (agg.SweepCount <= 0)
            {
                agg.Success = false;
                agg.FailReason = "no_stamina";
            }
            return agg;
        }

        public bool IsTutorialDone(string flag) =>
            !string.IsNullOrEmpty(flag) && Raw.Tutorial.TryGetValue(flag, out bool v) && v;

        public void MarkTutorialDone(string flag)
        {
            if (string.IsNullOrEmpty(flag) || IsTutorialDone(flag)) return;
            _data.Tutorial[flag] = true;
            Save();
        }

        private const string FirstSummonPetPrefix = "firstSummonPet:";

        /// <summary>账号首抽（1-1 赠券保底 SR+）抽到的灵宠 ID，用于 1-2 开局自动预充能该新宠大招形成「抽→上→爽」闭环。</summary>
        public string FirstSummonPetId
        {
            get
            {
                if (Raw?.Tutorial == null) return null;
                foreach (var kv in Raw.Tutorial)
                {
                    if (kv.Value && kv.Key != null && kv.Key.StartsWith(FirstSummonPetPrefix, StringComparison.Ordinal))
                    {
                        string id = kv.Key.Substring(FirstSummonPetPrefix.Length);
                        if (!string.IsNullOrEmpty(id)) return id;
                    }
                }
                return null;
            }
        }

        public void SetFirstSummonPetId(string petId)
        {
            if (string.IsNullOrEmpty(petId)) return;
            EnsureLoaded();
            if (!string.IsNullOrEmpty(FirstSummonPetId)) return;
            _data.Tutorial[FirstSummonPetPrefix + petId] = true;
            Save();
        }

        public bool FirstWinAvailable
        {
            get
            {
                EnsureLoaded();
                if (DailyReset.EnsureDailyFresh(_data)) Save();
                return _data.Daily.FirstWinDate != DailyReset.LocalDateKey();
            }
        }

        public bool ConsumeFirstWin()
        {
            if (!FirstWinAvailable) return false;
            _data.Daily.FirstWinDate = DailyReset.LocalDateKey();
            Save();
            return true;
        }

        // ═══════════ 阶段 2：全量养成 / 皮肤 / 图鉴 / 签到 / 日常 / 商店 / 广告 / 门控 / GM ═══════════

        public void AddTickets(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.Tickets += amount;
            Save();
        }

        public bool SpendCoins(int amount)
        {
            if (amount <= 0) return true;
            if (Coins < amount) return false;
            _data.Coins -= amount;
            Save();
            return true;
        }

        public bool SpendLingyu(int amount)
        {
            if (amount <= 0) return true;
            if (Lingyu < amount) return false;
            _data.Lingyu -= amount;
            Save();
            return true;
        }

        public bool SpendTickets(int amount)
        {
            if (amount <= 0) return true;
            if (Tickets < amount) return false;
            _data.Tickets -= amount;
            Save();
            return true;
        }

        public void AddPetShards(string petId, int amount)
        {
            if (string.IsNullOrEmpty(petId) || amount <= 0) return;
            EnsureLoaded();
            if (_data.OwnedPets.TryGetValue(petId, out var owned))
            {
                owned.Shards += amount;
            }
            else
            {
                _data.PendingShards[petId] = (_data.PendingShards.TryGetValue(petId, out var cur) ? cur : 0) + amount;
            }
            Save();
        }

        private static readonly System.Random SharedRng = new System.Random();

        public void AddTowerCoins(int amount)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.Tower.Coins += amount;
            Save();
        }

        public int GrantRewardBundle(RewardBundleDef r, int mult = 1, string preferredShardPetId = null, System.Random rng = null)
        {
            if (r == null) return 0;
            EnsureLoaded();
            int m = Math.Max(1, mult);
            if (r.Coins > 0) _data.Coins += r.Coins * m;
            if (r.Lingyu > 0) _data.Lingyu += r.Lingyu * m;
            if (r.Exp > 0) _data.Exp += r.Exp * m;
            if (r.Stamina > 0) { _ = Stamina; _data.Stamina.Value += r.Stamina * m; }
            if (r.Tickets > 0) _data.Tickets += r.Tickets * m;
            if (r.Universal > 0) _data.UniversalShards += r.Universal * m;
            if (r.Shards > 0)
            {
                string target = !string.IsNullOrEmpty(preferredShardPetId) && IsOwned(preferredShardPetId)
                    ? preferredShardPetId
                    : PickRandomOwnedPetForShard(r.ShardElement, rng ?? SharedRng);
                if (!string.IsNullOrEmpty(target))
                {
                    if (_data.OwnedPets.TryGetValue(target, out var owned)) owned.Shards += r.Shards * m;
                    else _data.PendingShards[target] = (_data.PendingShards.TryGetValue(target, out var c) ? c : 0) + r.Shards * m;
                }
            }
            Save();
            return m;
        }

        private string PickRandomOwnedPetForShard(string element, System.Random rng)
        {
            var owned = OwnedPetIds;
            if (owned.Count == 0) return LeaderId ?? "pet_001";
            var pool = owned;
            if (!string.IsNullOrEmpty(element))
            {
                var db = BalanceDatabase.Instance;
                var scoped = new List<string>();
                for (int i = 0; i < owned.Count; i++)
                {
                    if (db.GetPet(owned[i])?.Element == element) scoped.Add(owned[i]);
                }
                if (scoped.Count > 0) pool = scoped;
            }
            int idx = Math.Min(pool.Count - 1, (int)Math.Floor(rng.NextDouble() * pool.Count));
            return pool[Math.Max(0, idx)];
        }

        // ── 升星（支持本体碎片 + 通用碎片阶梯折算）──

        public int? StarUpCost(string petId)
        {
            if (!Raw.OwnedPets.TryGetValue(petId, out var o)) return null;
            var db = BalanceDatabase.Instance;
            if (o.Star >= db.Root.Growth.MaxPetStar) return null;
            return Formulas.StarUpShardCost(o.Star, db);
        }

        public int UniversalExchangeRate(string petId)
        {
            var db = BalanceDatabase.Instance;
            var pet = db.GetPet(petId);
            int rarity = pet?.Rarity ?? 1;
            if (db.Root.Economy.Universal?.ExchangeRate != null
                && db.Root.Economy.Universal.ExchangeRate.TryGetValue(rarity.ToString(), out int rate)
                && rate > 0)
                return rate;
            return 1;
        }

        public bool CanStarUp(string petId, bool allowUniversal = true)
        {
            var costOpt = StarUpCost(petId);
            if (!costOpt.HasValue) return false;
            int need = costOpt.Value;
            int own = PetShards(petId);
            if (own >= need) return true;
            if (!allowUniversal) return false;
            int deficit = need - own;
            int rate = UniversalExchangeRate(petId);
            return Raw.UniversalShards >= deficit * rate;
        }

        public bool StarUp(string petId, bool allowUniversal = true)
        {
            if (!CanStarUp(petId, allowUniversal)) return false;
            int need = StarUpCost(petId).Value;
            var owned = _data.OwnedPets[petId];
            if (owned.Shards >= need)
            {
                owned.Shards -= need;
            }
            else
            {
                int deficit = need - owned.Shards;
                int rate = UniversalExchangeRate(petId);
                owned.Shards = 0;
                _data.UniversalShards -= deficit * rate;
            }
            owned.Star++;
            Save();
            return true;
        }

        // ── 功能门控（对齐 src/game/featureGate.ts）──

        public bool IsFeatureUnlocked(string featureId)
        {
            var gates = BalanceDatabase.Instance.Root.Defaults?.FeatureGates;
            if (gates == null || !gates.TryGetValue(featureId, out var g)) return true;
            return IsCleared(g.RequiresStageId);
        }

        public string FeatureUnlockHint(string featureId)
        {
            var gates = BalanceDatabase.Instance.Root.Defaults?.FeatureGates;
            if (gates == null || !gates.TryGetValue(featureId, out var g)) return "";
            var st = BalanceDatabase.Instance.GetStage(g.RequiresStageId);
            string label = st != null ? $"{st.Chapter}-{st.Index} {st.Name}" : g.RequiresStageId;
            return $"通关 {label} 后开启{g.Name}";
        }

        // ── 图鉴里程碑（每 5 只领 100 灵玉）──

        public int CodexCount => Raw.OwnedPets.Count;

        private void EnsureCodexBaseline()
        {
            EnsureLoaded();
            int baseline = BalanceDatabase.Instance.Root.Defaults?.Team?.Count ?? 5;
            if (_data.CodexRewarded >= baseline) return;
            if (_data.OwnedPets.Count < baseline) return;
            _data.CodexRewarded = baseline;
        }

        public (int claimableCount, int nextTarget, int rewardLingyu) CodexMilestoneProgress()
        {
            EnsureCodexBaseline();
            var m = BalanceDatabase.Instance.Root.Economy.Milestone;
            int every = Math.Max(1, m.CodexEvery);
            int claimedTiers = Raw.CodexRewarded / every;
            int earnedTiers = CodexCount / every;
            int claimable = Math.Max(0, earnedTiers - claimedTiers);
            int nextTarget = (claimedTiers + 1) * every;
            return (claimable, nextTarget, claimable * m.CodexLingyu);
        }

        public int ClaimCodexMilestones()
        {
            var (claimable, _, lingyu) = CodexMilestoneProgress();
            if (claimable <= 0)
            {
                Save();
                return 0;
            }
            _data.CodexRewarded = CodexCount;
            _data.Lingyu += lingyu;
            Save();
            return lingyu;
        }

        // ── 外观皮肤（购买 / 广告兑换 / 穿戴卸下）──

        public bool IsSkinOwned(string skinId) => !string.IsNullOrEmpty(skinId) && Raw.OwnedSkins.Contains(skinId);

        public int SkinAdWatchedCount(string skinId) =>
            !string.IsNullOrEmpty(skinId) && Raw.SkinAdWatched.TryGetValue(skinId, out int c) ? c : 0;

        public string BuySkinWithLingyu(string skinId)
        {
            var sk = BalanceDatabase.Instance.GetSkin(skinId);
            if (sk == null) return "unknown";
            if (IsSkinOwned(skinId)) return "already";
            if (!IsOwned(sk.PetId)) return "need_pet";
            if (Lingyu < sk.PriceLingyu) return "poor";
            _data.Lingyu -= sk.PriceLingyu;
            _data.OwnedSkins.Add(skinId);
            _data.EquippedSkins[sk.PetId] = skinId;
            _data.SkinAdWatched.Remove(skinId);
            AddQuestProgressInternal("shopBuy", 1, 0);
            Save();
            return "ok";
        }

        public string NoteSkinAdWatch(string skinId)
        {
            var sk = BalanceDatabase.Instance.GetSkin(skinId);
            if (sk == null) return "unknown";
            if (IsSkinOwned(skinId)) return "already";
            if (!IsOwned(sk.PetId)) return "need_pet";
            int need = Math.Max(1, BalanceDatabase.Instance.Root.Defaults.SkinAdCost);
            int cur = SkinAdWatchedCount(skinId) + 1;
            if (cur >= need)
            {
                _data.OwnedSkins.Add(skinId);
                _data.SkinAdWatched.Remove(skinId);
                _data.EquippedSkins[sk.PetId] = skinId;
                AddQuestProgressInternal("shopBuy", 1, 0);
                Save();
                return "owned";
            }
            _data.SkinAdWatched[skinId] = cur;
            Save();
            return "progress";
        }

        public bool RecordSkinAdWatched(string skinId) => NoteSkinAdWatch(skinId) == "owned";

        public bool EquipSkin(string petId, string skinId)
        {
            EnsureLoaded();
            if (string.IsNullOrEmpty(skinId))
            {
                if (_data.EquippedSkins.Remove(petId)) Save();
                return true;
            }
            var sk = BalanceDatabase.Instance.GetSkin(skinId);
            if (sk == null || sk.PetId != petId || !IsSkinOwned(skinId)) return false;
            _data.EquippedSkins[petId] = skinId;
            Save();
            return true;
        }

        // ── 激励视频日限（对齐 src/game/adGate.ts）──

        public int AdUsedToday(string placementId)
        {
            EnsureLoaded();
            if (DailyReset.EnsureDailyFresh(_data)) Save();
            return _data.Daily.AdUsage.TryGetValue(placementId, out int n) ? n : 0;
        }

        public int AdDailyLimit(string placementId)
        {
            var map = BalanceDatabase.Instance.Root.AdPlacements;
            if (map == null || !map.TryGetValue(placementId, out var def)) return 99;
            return Math.Max(0, def.DailyLimit);
        }

        public int AdRemainingToday(string placementId)
        {
            var map = BalanceDatabase.Instance.Root.AdPlacements;
            if (map == null || !map.TryGetValue(placementId, out var def)) return 99;
            if (def.GatedElsewhere) return def.DailyLimit;
            return Math.Max(0, def.DailyLimit - AdUsedToday(placementId));
        }

        public int BattleReviveDailyLimit => AdDailyLimit("battle_revive");
        public int BattleReviveRemainingToday => AdRemainingToday("battle_revive");
        public bool CanBattleRevive => BattleReviveRemainingToday > 0;

        public bool ConsumeAdUsage(string placementId)
        {
            EnsureLoaded();
            DailyReset.EnsureDailyFresh(_data);
            if (AdRemainingToday(placementId) <= 0) return false;
            _data.Daily.AdUsage[placementId] = AdUsedToday(placementId) + 1;
            Save();
            return true;
        }

        // ── 抖音 / 快手侧边栏复访每日奖励（对齐 src/core/SidebarService.ts）──

        public bool SidebarRewardClaimedToday =>
            Raw.SidebarRewardDate == DailyReset.LocalDateKey();

        public int SidebarLingyuReward => BalanceDatabase.Instance.Root.Defaults?.SidebarLingyuReward > 0
            ? BalanceDatabase.Instance.Root.Defaults.SidebarLingyuReward
            : 30;

        public bool ClaimSidebarReward()
        {
            EnsureLoaded();
            string today = DailyReset.LocalDateKey();
            if (_data.SidebarRewardDate == today) return false;
            _data.SidebarRewardDate = today;
            _data.Lingyu += SidebarLingyuReward;
            Save();
            return true;
        }

        // ── 抖音添加到桌面首次奖励（30 灵玉，单账号幂等）──

        public bool DesktopShortcutRewardClaimed
        {
            get { EnsureLoaded(); return _data.DesktopShortcutClaimed; }
        }

        public const int DesktopShortcutLingyuReward = 30;

        public bool ClaimDesktopShortcutReward()
        {
            EnsureLoaded();
            if (_data.DesktopShortcutClaimed) return false;
            _data.DesktopShortcutClaimed = true;
            _data.Lingyu += DesktopShortcutLingyuReward;
            Save();
            return true;
        }

        // ── 抖音录屏分享每日首享奖励（50 灵玉，每日幂等）──

        public bool VideoShareRewardClaimedToday =>
            Raw.VideoShareRewardDate == DailyReset.LocalDateKey();

        public const int VideoShareLingyuReward = 50;

        public bool ClaimVideoShareReward()
        {
            EnsureLoaded();
            string today = DailyReset.LocalDateKey();
            if (_data.VideoShareRewardDate == today) return false;
            _data.VideoShareRewardDate = today;
            _data.Lingyu += VideoShareLingyuReward;
            Save();
            return true;
        }

        // ── 七日签到（对齐 src/balance/checkin.ts）──

        public bool CanCheckinToday
        {
            get
            {
                EnsureLoaded();
                return _data.Checkin.LastDate != DailyReset.LocalDateKey();
            }
        }

        public int NextCheckinDayIndex()
        {
            EnsureLoaded();
            int cycle = BalanceDatabase.Instance.Root.Checkin?.CycleDays ?? 7;
            if (!CanCheckinToday) return Math.Max(1, ((_data.Checkin.Streak - 1) % cycle) + 1);
            string today = DailyReset.LocalDateKey();
            string yest = DailyReset.LocalDateKey(DateTime.Now.AddDays(-1));
            int streak = _data.Checkin.LastDate == yest ? _data.Checkin.Streak : 0;
            return (streak % cycle) + 1;
        }

        public CheckinDayDef ClaimCheckin(int mult = 1)
        {
            if (!CanCheckinToday) return null;
            string today = DailyReset.LocalDateKey();
            string yest = DailyReset.LocalDateKey(DateTime.Now.AddDays(-1));
            int cycle = BalanceDatabase.Instance.Root.Checkin?.CycleDays ?? 7;
            int nextStreak = _data.Checkin.LastDate == yest ? _data.Checkin.Streak + 1 : 1;
            int dayNum = ((nextStreak - 1) % cycle) + 1;
            var def = GetCheckinDayDef(dayNum);
            if (def == null) return null;

            _data.Checkin.LastDate = today;
            _data.Checkin.Streak = nextStreak;
            _data.Checkin.TotalDays++;
            GrantRewardBundle(def.Reward, mult);
            AnalyticsService.Instance.TrackCheckinSign(dayNum, nextStreak, _data.Checkin.TotalDays);
            return def;
        }

        public CheckinDayDef GetCheckinDayDef(int dayNum)
        {
            var days = BalanceDatabase.Instance.Root.Checkin?.Days;
            if (days == null) return null;
            for (int i = 0; i < days.Count; i++) if (days[i].Day == dayNum) return days[i];
            return null;
        }

        public bool CanDoubleCheckinToday => !CanCheckinToday && AdRemainingToday("checkin_double") > 0;

        public CheckinDayDef ClaimCheckinDouble(bool consumeAdUse = true)
        {
            if (CanCheckinToday) return null;
            if (consumeAdUse && AdRemainingToday("checkin_double") <= 0) return null;
            int dayNum = NextCheckinDayIndex();
            var def = GetCheckinDayDef(dayNum);
            if (def == null) return null;
            if (consumeAdUse) ConsumeAdUsage("checkin_double");
            int extraMult = Math.Max(1, BalanceDatabase.Instance.Root.AdRewardMult - 1);
            GrantRewardBundle(def.Reward, extraMult);
            return def;
        }

        // ── 每日任务与活跃宝箱（对齐 src/balance/dailyQuest.ts）──

        public static string QuestDoubleMark(string questId) => $"{questId}#x2";

        private bool AddQuestProgressInternal(string trigger, int amount, int value)
        {
            DailyReset.EnsureDailyFresh(_data);
            var quests = BalanceDatabase.Instance.Root.DailyQuests?.Quests;
            if (quests == null) return false;
            bool changed = false;
            for (int i = 0; i < quests.Count; i++)
            {
                var q = quests[i];
                if (q.Trigger != trigger) continue;
                if (q.Threshold > 0 && value < q.Threshold) continue;
                if (_data.Daily.QuestClaimed.Contains(q.Id)) continue;
                int cur = _data.Daily.QuestProgress.TryGetValue(q.Id, out int v) ? v : 0;
                if (cur >= q.Target) continue;
                _data.Daily.QuestProgress[q.Id] = Math.Min(q.Target, cur + Math.Max(1, amount));
                changed = true;
            }
            return changed;
        }

        public void ReportQuest(string trigger, int amount = 1, int value = 0, bool deferSave = false)
        {
            EnsureLoaded();
            if (AddQuestProgressInternal(trigger, amount, value))
            {
                if (deferSave) _deferredSaveDirty = true;
                else Save();
            }
        }

        public int QuestProgress(string questId)
        {
            EnsureLoaded();
            if (DailyReset.EnsureDailyFresh(_data)) Save();
            return _data.Daily.QuestProgress.TryGetValue(questId, out int v) ? v : 0;
        }

        public bool IsQuestClaimed(string questId)
        {
            EnsureLoaded();
            if (DailyReset.EnsureDailyFresh(_data)) Save();
            return _data.Daily.QuestClaimed.Contains(questId);
        }

        public int DailyActivityPoints()
        {
            EnsureLoaded();
            if (DailyReset.EnsureDailyFresh(_data)) Save();
            var quests = BalanceDatabase.Instance.Root.DailyQuests?.Quests;
            if (quests == null) return 0;
            int sum = 0;
            for (int i = 0; i < quests.Count; i++)
            {
                if (_data.Daily.QuestClaimed.Contains(quests[i].Id)) sum += quests[i].Activity;
            }
            return sum;
        }

        public bool HasClaimableDailyQuest()
        {
            var cfg = BalanceDatabase.Instance.Root.DailyQuests;
            if (cfg == null) return false;
            if (cfg.Quests != null)
            {
                for (int i = 0; i < cfg.Quests.Count; i++)
                {
                    var q = cfg.Quests[i];
                    if (!IsQuestClaimed(q.Id) && QuestProgress(q.Id) >= q.Target) return true;
                }
            }
            int act = DailyActivityPoints();
            if (cfg.Chests != null)
            {
                for (int i = 0; i < cfg.Chests.Count; i++)
                {
                    var c = cfg.Chests[i];
                    if (!IsQuestClaimed(c.Id) && act >= c.Need) return true;
                }
            }
            return false;
        }

        public bool ClaimDailyQuest(string questId, int mult = 1)
        {
            var quests = BalanceDatabase.Instance.Root.DailyQuests?.Quests;
            if (quests == null) return false;
            DailyQuestDef q = null;
            for (int i = 0; i < quests.Count; i++) if (quests[i].Id == questId) { q = quests[i]; break; }
            if (q == null || IsQuestClaimed(questId) || QuestProgress(questId) < q.Target) return false;
            _data.Daily.QuestClaimed.Add(questId);
            GrantRewardBundle(q.Reward, mult);
            AnalyticsService.Instance.TrackDailyQuestClaim(q.Id, q.Name, FormatRewardBundleSummary(q.Reward, mult));
            return true;
        }

        public bool ClaimActivityChest(string chestId)
        {
            var chests = BalanceDatabase.Instance.Root.DailyQuests?.Chests;
            if (chests == null) return false;
            ActivityChestDef c = null;
            for (int i = 0; i < chests.Count; i++) if (chests[i].Id == chestId) { c = chests[i]; break; }
            if (c == null || IsQuestClaimed(chestId) || DailyActivityPoints() < c.Need) return false;
            _data.Daily.QuestClaimed.Add(chestId);
            GrantRewardBundle(c.Reward, 1);
            AnalyticsService.Instance.TrackDailyQuestClaim(c.Id, $"活跃宝箱{c.Need}", FormatRewardBundleSummary(c.Reward, 1));
            return true;
        }

        private static string FormatRewardBundleSummary(RewardBundleDef r, int mult)
        {
            if (r == null) return "";
            int m = Math.Max(1, mult);
            var parts = new List<string>();
            if (r.Coins > 0) parts.Add($"coins:{r.Coins * m}");
            if (r.Lingyu > 0) parts.Add($"lingyu:{r.Lingyu * m}");
            if (r.Exp > 0) parts.Add($"exp:{r.Exp * m}");
            if (r.Stamina > 0) parts.Add($"stamina:{r.Stamina * m}");
            if (r.Tickets > 0) parts.Add($"tickets:{r.Tickets * m}");
            if (r.Universal > 0) parts.Add($"universal:{r.Universal * m}");
            if (r.Shards > 0) parts.Add($"shards:{r.Shards * m}");
            return string.Join(",", parts);
        }

        public bool CanDoubleQuest(string questId)
        {
            if (string.IsNullOrEmpty(questId)) return false;
            return IsQuestClaimed(questId)
                && !IsQuestClaimed(QuestDoubleMark(questId))
                && AdRemainingToday("quest_double") > 0;
        }

        public bool ClaimDailyQuestDouble(string questId, bool consumeAdUse = true)
        {
            var quests = BalanceDatabase.Instance.Root.DailyQuests?.Quests;
            if (quests == null) return false;
            DailyQuestDef q = null;
            for (int i = 0; i < quests.Count; i++) if (quests[i].Id == questId) { q = quests[i]; break; }
            string mark = QuestDoubleMark(questId);
            if (q == null || !IsQuestClaimed(questId) || IsQuestClaimed(mark)) return false;
            if (consumeAdUse && AdRemainingToday("quest_double") <= 0) return false;
            if (consumeAdUse) ConsumeAdUsage("quest_double");
            _data.Daily.QuestClaimed.Add(mark);
            int extraMult = Math.Max(1, BalanceDatabase.Instance.Root.AdRewardMult - 1);
            GrantRewardBundle(q.Reward, extraMult);
            return true;
        }

        public int ClaimAllDailyQuests()
        {
            var cfg = BalanceDatabase.Instance.Root.DailyQuests;
            if (cfg == null) return 0;
            int claimed = 0;
            if (cfg.Quests != null)
            {
                for (int i = 0; i < cfg.Quests.Count; i++)
                {
                    if (ClaimDailyQuest(cfg.Quests[i].Id, 1)) claimed++;
                }
            }
            if (cfg.Chests != null)
            {
                for (int i = 0; i < cfg.Chests.Count; i++)
                {
                    if (ClaimActivityChest(cfg.Chests[i].Id)) claimed++;
                }
            }
            return claimed;
        }

        // ── 秘境每日次数（1:1 对齐 PlayerData.ts: bonus = adUsage.realm_extra_run）──

        public int RealmRunsLeft
        {
            get
            {
                EnsureLoaded();
                if (DailyReset.EnsureDailyFresh(_data)) Save();
                int cap = EffectiveDailyRealmCap;
                int bonus = AdUsedToday("realm_extra_run");
                return Math.Max(0, cap + bonus - _data.Daily.RealmRuns);
            }
        }

        public bool ConsumeRealmRun()
        {
            if (RealmRunsLeft <= 0) return false;
            _data.Daily.RealmRuns++;
            Save();
            return true;
        }

        public void AddExtraRealmRun(int count = 1)
        {
            for (int i = 0; i < Math.Max(1, count); i++)
                ConsumeAdUsage("realm_extra_run");
        }

        // ── 商店购买（灵宠碎片包 / 通用碎片包 / 登塔印记兑换）──

        public bool BuyPetShardPack(string petId)
        {
            var db = BalanceDatabase.Instance;
            var pet = db.GetPet(petId);
            var shop = db.Root.Economy.Shop;
            if (pet == null || shop == null) return false;
            int cost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(pet.Rarity.ToString(), out int c) ? c : 600;
            if (!SpendCoins(cost)) return false;
            AddPetShards(petId, shop.PackSize);
            ReportQuest("shopBuy", 1);
            return true;
        }

        public bool BuyUniversalShardPack()
        {
            var shop = BalanceDatabase.Instance.Root.Economy.Shop;
            if (shop == null) return false;
            if (!SpendCoins(shop.UniversalPackCost)) return false;
            AddUniversalShards(shop.UniversalPackSize);
            ReportQuest("shopBuy", 1);
            return true;
        }

        public int TowerExchangeUsedToday(string exchangeId)
        {
            EnsureLoaded();
            if (DailyReset.EnsureDailyFresh(_data)) Save();
            return _data.Tower.ExchangeUsed.TryGetValue(exchangeId, out int n) ? n : 0;
        }

        public bool BuyTowerExchange(string exchangeId)
        {
            EnsureLoaded();
            DailyReset.EnsureDailyFresh(_data);
            var list = BalanceDatabase.Instance.Root.Tower?.Exchanges;
            if (list == null) return false;
            TowerExchangeDef opt = null;
            for (int i = 0; i < list.Count; i++) if (list[i].Id == exchangeId) { opt = list[i]; break; }
            if (opt == null) return false;
            int used = TowerExchangeUsedToday(exchangeId);
            if (used >= opt.DailyLimit || _data.Tower.Coins < opt.Cost) return false;
            _data.Tower.Coins -= opt.Cost;
            _data.Tower.ExchangeUsed[exchangeId] = used + 1;
            GrantRewardBundle(opt.Reward, 1);
            ReportQuest("shopBuy", 1);
            return true;
        }

        // ── 四榜成长指标、每日点赞福利与冲榜进度里程碑 ──

        public const int MaxDailyRankLikes = 3;
        public const int RankLikeRewardLingyu = 15;
        public const int RankLikeRewardCoins = 150;

        // 全四榜里程碑（统一口径：Tickets = 单抽召唤券，1 张 = 1 抽；总量严守 <= 60 券 / <= 4000 灵玉 / <= 40000 币防通胀护栏）
        private static readonly RankMilestoneDef[] TowerRankMilestones =
        {
            new RankMilestoneDef { Target = 1,   Name = "初登仙塔", Lingyu = 40,  Coins = 400,  Tickets = 1 },
            new RankMilestoneDef { Target = 5,   Name = "登云踏雾", Lingyu = 60,  Coins = 700,  Tickets = 1 },
            new RankMilestoneDef { Target = 10,  Name = "十重灵境", Lingyu = 100, Coins = 1200, Tickets = 2 },
            new RankMilestoneDef { Target = 20,  Name = "青霄问鼎", Lingyu = 150, Coins = 1800, Tickets = 2 },
            new RankMilestoneDef { Target = 35,  Name = "九天御灵", Lingyu = 220, Coins = 2600, Tickets = 3 },
            new RankMilestoneDef { Target = 50,  Name = "封神镇塔", Lingyu = 320, Coins = 4000, Tickets = 5 },
            new RankMilestoneDef { Target = 60,  Name = "太虚凌云", Lingyu = 80,  Coins = 1400, Exp = 6000,  Tickets = 1, ImprintEssence = 20 },
            new RankMilestoneDef { Target = 80,  Name = "星穹镇界", Lingyu = 100, Coins = 1800, Exp = 9000,  Tickets = 1, ImprintEssence = 30 },
            new RankMilestoneDef { Target = 100, Name = "百层天尊", Lingyu = 120, Coins = 2400, Exp = 15000, Tickets = 2, ImprintEssence = 45 },
            new RankMilestoneDef { Target = 120, Name = "九霄玄尊", Exp = 24000, ImprintEssence = 60 },
            new RankMilestoneDef { Target = 150, Name = "混沌塔主", Exp = 42000, ImprintEssence = 100 },
        };

        private static readonly RankMilestoneDef[] StageRankMilestones =
        {
            new RankMilestoneDef { Target = 4,   Name = "初入灵林", Lingyu = 40,  Coins = 350,  Tickets = 1 },
            new RankMilestoneDef { Target = 8,   Name = "破关立名", Lingyu = 60,  Coins = 650,  Tickets = 1 },
            new RankMilestoneDef { Target = 16,  Name = "御兽先锋", Lingyu = 100, Coins = 1100, Tickets = 2 },
            new RankMilestoneDef { Target = 32,  Name = "踏破山海", Lingyu = 140, Coins = 1700, Tickets = 2 },
            new RankMilestoneDef { Target = 64,  Name = "横扫八荒", Lingyu = 220, Coins = 2500, Tickets = 3 },
            new RankMilestoneDef { Target = 96,  Name = "九州无双", Lingyu = 320, Coins = 3800, Tickets = 5 },
            new RankMilestoneDef { Target = 144, Name = "天元破境", Lingyu = 40,  Coins = 1000, Exp = 8000,  UniversalShards = 12, Tickets = 1 },
            new RankMilestoneDef { Target = 192, Name = "万域至尊", Lingyu = 40,  Coins = 1400, Exp = 16000, UniversalShards = 20, Tickets = 2 },
        };

        private static readonly RankMilestoneDef[] PowerRankMilestones =
        {
            new RankMilestoneDef { Target = 1500,  Name = "灵气初聚", Lingyu = 40,  Coins = 400,  Exp = 1200 },
            new RankMilestoneDef { Target = 3500,  Name = "气贯长虹", Lingyu = 70,  Coins = 700,  Exp = 2800 },
            new RankMilestoneDef { Target = 7000,  Name = "灵压惊鸿", Lingyu = 110, Coins = 1200, Exp = 5000,  Tickets = 1 },
            new RankMilestoneDef { Target = 12000, Name = "战魂觉醒", Lingyu = 160, Coins = 1900, Exp = 8500,  Tickets = 2 },
            new RankMilestoneDef { Target = 20000, Name = "万兽臣服", Lingyu = 240, Coins = 2800, Exp = 14000, Tickets = 3 },
            new RankMilestoneDef { Target = 35000, Name = "太虚仙尊", Lingyu = 340, Coins = 4200, Exp = 24000, Tickets = 5 },
        };

        private static readonly RankMilestoneDef[] CodexRankMilestones =
        {
            new RankMilestoneDef { Target = 8,  Name = "初识百灵", Lingyu = 40,  UniversalShards = 5,  Tickets = 1 },
            new RankMilestoneDef { Target = 15, Name = "灵契广结", Lingyu = 60,  UniversalShards = 8,  Tickets = 1 },
            new RankMilestoneDef { Target = 25, Name = "百兽谱录", Lingyu = 100, UniversalShards = 12, Tickets = 2 },
            new RankMilestoneDef { Target = 40, Name = "万灵博物", Lingyu = 150, UniversalShards = 18, Tickets = 2 },
            new RankMilestoneDef { Target = 60, Name = "仙录宗师", Lingyu = 220, UniversalShards = 25, Tickets = 3 },
            new RankMilestoneDef { Target = 80, Name = "山海图主", Lingyu = 320, UniversalShards = 40, Tickets = 5 },
        };

        public static string BeijingTodayKey()
        {
            var bj = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
            return bj.ToString("yyyy-MM-dd");
        }

        private RankStateData EnsureRankState()
        {
            EnsureLoaded();
            if (_data.Rank == null) _data.Rank = new RankStateData();
            if (_data.Rank.LikedIds == null) _data.Rank.LikedIds = new List<string>();
            string today = BeijingTodayKey();
            if (!string.Equals(_data.Rank.LikeDate, today, StringComparison.Ordinal))
            {
                _data.Rank.LikeDate = today;
                _data.Rank.DailyLikes = 0;
                _data.Rank.LikedIds.Clear();
            }
            return _data.Rank;
        }

        public int NormalStagesClearedCount()
        {
            EnsureLoaded();
            int count = 0;
            foreach (var kv in _data.Stars)
            {
                if (kv.Value > 0 && !IsEliteStageId(kv.Key)) count++;
            }
            return count;
        }

        public int NormalStagesTotalStars()
        {
            EnsureLoaded();
            int sum = 0;
            foreach (var kv in _data.Stars)
            {
                if (kv.Value > 0 && !IsEliteStageId(kv.Key)) sum += kv.Value;
            }
            return sum;
        }

        public string MaxClearedStageLabel()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            int bestCh = 0;
            int bestIdx = 0;
            foreach (var kv in _data.Stars)
            {
                if (kv.Value <= 0 || IsEliteStageId(kv.Key)) continue;
                var st = db.GetStage(kv.Key);
                if (st == null) continue;
                if (st.Chapter > bestCh || (st.Chapter == bestCh && st.Index > bestIdx))
                {
                    bestCh = st.Chapter;
                    bestIdx = st.Index;
                }
            }
            return bestCh > 0 ? $"{bestCh}-{bestIdx}" : "";
        }

        public int TotalCodexStars()
        {
            EnsureLoaded();
            int sum = 0;
            foreach (var kv in _data.OwnedPets)
            {
                if (kv.Value != null) sum += Math.Max(1, kv.Value.Star);
            }
            return sum;
        }

        public int CurrentTeamPower()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            var specs = new List<TeamMemberSpec>(5);
            for (int i = 0; i < _data.Team.Count; i++)
            {
                string pid = _data.Team[i];
                if (!db.PetMap.TryGetValue(pid, out var def) || def == null) continue;
                specs.Add(new TeamMemberSpec
                {
                    Def = def,
                    Level = PetLevel(pid),
                    Star = PetStar(pid),
                });
            }
            int basePower = specs.Count > 0 ? Formulas.TeamPowerRating(specs, db) : 0;
            if (basePower <= 0) return 0;
            double bonusRatio = 0.0;
            var skinBonus = ShopLiveOpsService.ComputeCollectionBonus(_data, db);
            if (skinBonus.OwnedCount > 0) bonusRatio += (skinBonus.AtkPct + skinBonus.HpPct) * 0.5;
            double imprintBonus = 0.0;
            for (int i = 0; i < specs.Count; i++)
            {
                var sp = specs[i];
                if (_data.OwnedPets.TryGetValue(sp.Def.Id, out var ow) && ow?.Imprints != null)
                {
                    imprintBonus += EndgameImprintService.PetPowerBonusRatio(ow.Imprints, sp.Level, sp.Star) / Math.Max(1, specs.Count);
                }
            }
            bonusRatio += imprintBonus;
            if (bonusRatio <= 0.0) return basePower;
            return (int)Math.Round(basePower * (1.0 + bonusRatio));
        }

        public (string leaderPetId, List<string> teamIds, List<int> teamLevels, List<int> teamStars) CurrentLineupSnapshot()
        {
            EnsureLoaded();
            var ids = new List<string>(5);
            var lvs = new List<int>(5);
            var stars = new List<int>(5);
            for (int i = 0; i < _data.Team.Count && ids.Count < 5; i++)
            {
                string pid = _data.Team[i];
                if (string.IsNullOrEmpty(pid)) continue;
                ids.Add(pid);
                lvs.Add(PetLevel(pid));
                stars.Add(PetStar(pid));
            }
            string leader = ids.Count > 0 ? ids[0] : "";
            return (leader, ids, lvs, stars);
        }

        public int DailyRankLikesCount() => EnsureRankState().DailyLikes;

        public bool HasLikedRankTargetToday(string targetUserId)
        {
            if (string.IsNullOrEmpty(targetUserId)) return false;
            var rs = EnsureRankState();
            return rs.LikedIds.Contains(targetUserId);
        }

        public void SyncServerLikedToday(IEnumerable<string> serverLikedIds)
        {
            if (serverLikedIds == null) return;
            var rs = EnsureRankState();
            foreach (var id in serverLikedIds)
            {
                if (!string.IsNullOrEmpty(id) && !rs.LikedIds.Contains(id))
                    rs.LikedIds.Add(id);
            }
        }

        public (bool grantedReward, int lingyu, int coins) RecordRankLikeToday(string targetUserId)
        {
            var rs = EnsureRankState();
            if (!string.IsNullOrEmpty(targetUserId))
            {
                if (rs.LikedIds.Contains(targetUserId))
                    return (false, 0, 0);
                rs.LikedIds.Add(targetUserId);
            }

            bool reward = rs.DailyLikes < MaxDailyRankLikes;
            int gotLingyu = 0;
            int gotCoins = 0;
            if (reward)
            {
                rs.DailyLikes++;
                gotLingyu = RankLikeRewardLingyu;
                gotCoins = RankLikeRewardCoins;
                _data.Lingyu += gotLingyu;
                _data.Coins += gotCoins;
            }
            Save();
            return (reward, gotLingyu, gotCoins);
        }

        public static RankMilestoneDef[] RankMilestonesOf(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return StageRankMilestones;
                case RankBoardKind.Power: return PowerRankMilestones;
                case RankBoardKind.Codex: return CodexRankMilestones;
                default: return TowerRankMilestones;
            }
        }

        public int CurrentRankBoardMetric(RankBoardKind board)
        {
            switch (board)
            {
                case RankBoardKind.Stage: return NormalStagesClearedCount();
                case RankBoardKind.Power: return CurrentTeamPower();
                case RankBoardKind.Codex: return CodexCount;
                default: return RankCloudService.EffectiveTowerRankFloor();
            }
        }

        private int GetRankMask(RankBoardKind board)
        {
            var rs = EnsureRankState();
            switch (board)
            {
                case RankBoardKind.Stage: return rs.StageMask;
                case RankBoardKind.Power: return rs.PowerMask;
                case RankBoardKind.Codex: return rs.CodexMask;
                default: return rs.TowerMask;
            }
        }

        private void SetRankMask(RankBoardKind board, int mask)
        {
            var rs = EnsureRankState();
            switch (board)
            {
                case RankBoardKind.Stage: rs.StageMask = mask; break;
                case RankBoardKind.Power: rs.PowerMask = mask; break;
                case RankBoardKind.Codex: rs.CodexMask = mask; break;
                default: rs.TowerMask = mask; break;
            }
        }

        public bool IsRankMilestoneClaimed(RankBoardKind board, int idx)
        {
            if (idx < 0 || idx >= 30) return false;
            return (GetRankMask(board) & (1 << idx)) != 0;
        }

        public bool CanClaimRankMilestone(RankBoardKind board, int idx)
        {
            var list = RankMilestonesOf(board);
            if (idx < 0 || idx >= list.Length) return false;
            if (IsRankMilestoneClaimed(board, idx)) return false;
            return CurrentRankBoardMetric(board) >= list[idx].Target;
        }

        public int CountClaimableRankMilestones(RankBoardKind board)
        {
            var list = RankMilestonesOf(board);
            int cur = CurrentRankBoardMetric(board);
            int mask = GetRankMask(board);
            int cnt = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if ((mask & (1 << i)) == 0 && cur >= list[i].Target) cnt++;
            }
            return cnt;
        }

        public int CountAllClaimableRankMilestones()
        {
            return CountClaimableRankMilestones(RankBoardKind.Tower)
                + CountClaimableRankMilestones(RankBoardKind.Stage)
                + CountClaimableRankMilestones(RankBoardKind.Power)
                + CountClaimableRankMilestones(RankBoardKind.Codex);
        }

        public RankRewardBundle ClaimRankMilestone(RankBoardKind board, int idx)
        {
            var res = new RankRewardBundle();
            if (!CanClaimRankMilestone(board, idx)) return res;
            var def = RankMilestonesOf(board)[idx];
            SetRankMask(board, GetRankMask(board) | (1 << idx));
            ApplyRankMilestoneReward(def, res);
            Save();
            return res;
        }

        public RankRewardBundle ClaimAllRankMilestones(RankBoardKind board)
        {
            var res = new RankRewardBundle();
            var list = RankMilestonesOf(board);
            int cur = CurrentRankBoardMetric(board);
            int mask = GetRankMask(board);
            for (int i = 0; i < list.Length; i++)
            {
                if ((mask & (1 << i)) == 0 && cur >= list[i].Target)
                {
                    mask |= (1 << i);
                    ApplyRankMilestoneReward(list[i], res);
                }
            }
            if (res.ClaimedCount > 0)
            {
                SetRankMask(board, mask);
                Save();
            }
            return res;
        }

        private void ApplyRankMilestoneReward(RankMilestoneDef def, RankRewardBundle acc)
        {
            _data.Lingyu += def.Lingyu;
            _data.Coins += def.Coins;
            _data.Tickets += def.Tickets;
            _data.Exp += def.Exp;
            _data.UniversalShards += def.UniversalShards;
            if (def.ImprintEssence > 0) _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + def.ImprintEssence;
            acc.Lingyu += def.Lingyu;
            acc.Coins += def.Coins;
            acc.Tickets += def.Tickets;
            acc.Exp += def.Exp;
            acc.UniversalShards += def.UniversalShards;
            acc.ImprintEssence += def.ImprintEssence;
            acc.ClaimedCount++;
        }

        // ── GM 工具（仅在 PlatformService.IsGmAllowed 为真时由 GmOverlay 调用）──

        public void GmGrantResources(int coins, int lingyu, int exp, int universal, int tickets, int towerCoins, int stamina)
        {
            EnsureLoaded();
            _data.Coins += coins;
            _data.Lingyu += lingyu;
            _data.Exp += exp;
            _data.UniversalShards += universal;
            _data.Tickets += tickets;
            _data.Tower.Coins += towerCoins;
            _ = Stamina;
            _data.Stamina.Value += stamina;
            Save();
        }

        public void GmUnlockAllChaptersUpTo(int chapter)
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            foreach (var st in db.Root.Stages)
            {
                if (st.Chapter < chapter)
                {
                    if (!_data.Stars.ContainsKey(st.Id) || _data.Stars[st.Id] < 3)
                        _data.Stars[st.Id] = 3;
                }
            }
            Save();
        }

        public void GmUnlockToStage(int chapter, int index)
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            foreach (var st in db.Root.Stages)
            {
                if (st.Chapter < chapter || (st.Chapter == chapter && st.Index < index))
                {
                    if (!_data.Stars.ContainsKey(st.Id) || _data.Stars[st.Id] < 3)
                        _data.Stars[st.Id] = 3;
                }
            }
            Save();
        }

        public void GmResetTutorials()
        {
            EnsureLoaded();
            _data.Tutorial.Clear();
            Save();
        }

        public void GmUnlockAllPets()
        {
            EnsureLoaded();
            var db = BalanceDatabase.Instance;
            foreach (var p in db.Root.Pets)
            {
                if (!_data.OwnedPets.ContainsKey(p.Id))
                {
                    _data.OwnedPets[p.Id] = new OwnedPetData { Level = 10, Star = 2, Shards = 30 };
                }
            }
            Save();
        }

        public void GmResetSave() => GmWipeSave();

        /// <summary>同步版 GM 清档（供无头单测使用；正式 UI 请调 GmWipeSaveAsync 走本地+云端全清闭环）。</summary>
        public void GmWipeSave()
        {
            _deferredSaveDirty = false;
            PersistService.Instance.ClearAllLocalForGmWipe();
            RankCloudService.Instance.ClearLocalRankCacheForWipe();
            OnWipeReset?.Invoke();
            _data = SaveMigration.InitialData(BalanceDatabase.Instance);
            _loaded = true;
            PersistService.Instance.WriteRaw(CloudConfig.SaveKey, SaveMigration.Serialize(_data), markDirty: true);
            OnChanged?.Invoke();
        }

        /// <summary>
        /// 全工作室标准化 GM 一键彻底清档（本地双槽 + 全部附加键 + 云端存档与云榜文档删除 + 离线防复活标志 + 重载新手态）。
        /// </summary>
        public Task<GmWipeResult> GmWipeSaveAsync(Action reloadToFreshEntry = null)
        {
            GameManageService.Instance.EnsureReady();

            var extraKeys = new List<string>
            {
                CloudConfig.LegacySaveKey,
                CloudConfig.CloudMetaKey,
                CloudConfig.RankListCacheKey,
                CloudConfig.RankSnapKey,
                CloudConfig.RankEntrySeenKey,
                CloudConfig.SubscribeAskDayKey,
            };
            extraKeys.AddRange(CloudConfig.DevLegacySaveKeys);

            return GameManageService.Instance.Client.ExecuteStandardWipeAsync(new GmWipeRequest
            {
                SavePrimaryKey = CloudConfig.SaveKey,
                SaveBackupKey = CloudConfig.SaveBackupKey,
                ExtraLocalKeys = extraKeys.ToArray(),
                Storage = BackendService.SharedStorage,
                ResetMemoryAndInitFresh = () =>
                {
                    _deferredSaveDirty = false;
                    PersistService.Instance.ClearAllLocalForGmWipe();
                    RankCloudService.Instance.ClearLocalRankCacheForWipe();
                    OnWipeReset?.Invoke();
                    _data = SaveMigration.InitialData(BalanceDatabase.Instance);
                    _loaded = true;
                    PersistService.Instance.WriteRaw(CloudConfig.SaveKey, SaveMigration.Serialize(_data), markDirty: false);
                    if (CloudSyncManager.Instance.Enabled)
                    {
                        PersistService.Instance.SetPendingForceWipe(true);
                    }
                    OnChanged?.Invoke();
                },
                WipeRemoteAsync = () => CloudSyncManager.Instance.WipeRemoteAndLocalAsync(),
                ReloadToFreshEntry = reloadToFreshEntry,
            });
        }
    }
}
