using System;
using System.Collections.Generic;
using PetTower.Gameplay;

namespace PetTower.Data
{
    public sealed class ElementTowerClearOutcome
    {
        public string Element;
        public int Floor;
        public bool FirstClear;
        public int GrantedEssence;
        public int GrantedLingyu;
        public int GrantedCoins;
        public int GrantedExp;
    }

    /// <summary>
    /// 终局「化境潜觉印记（化境玄晶）」与「五行试炼塔（单色塔）」持久化扩展（partial 拆分零热点冲突）。
    /// </summary>
    public sealed partial class PlayerData
    {
        // ════════════ 1. 专属终局材料：化境玄晶（ImprintEssence） ════════════

        public int ImprintEssence
        {
            get
            {
                EnsureLoaded();
                return Math.Max(0, _data.ImprintEssence);
            }
        }

        public void AddImprintEssence(int amount, bool deferSave = false)
        {
            if (amount <= 0) return;
            EnsureLoaded();
            _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + amount;
            if (deferSave) _deferredSaveDirty = true;
            else Save();
        }

        public bool SpendImprintEssence(int amount)
        {
            if (amount <= 0) return true;
            EnsureLoaded();
            if (_data.ImprintEssence < amount) return false;
            _data.ImprintEssence -= amount;
            Save();
            return true;
        }

        // ════════════ 2. 灵宠「化境潜觉印记」（Lv99 & 5★ 解锁 3 槽） ════════════

        public bool IsPetImprintUnlocked(string petId)
        {
            if (string.IsNullOrEmpty(petId) || !IsOwned(petId)) return false;
            return EndgameImprintService.IsPetEligible(PetLevel(petId), PetStar(petId));
        }

        public List<string> GetPetImprints(string petId)
        {
            EnsureLoaded();
            var list = new List<string>(EndgameImprintService.MaxSlotsPerPet);
            if (!string.IsNullOrEmpty(petId) && _data.OwnedPets.TryGetValue(petId, out var owned) && owned?.Imprints != null)
            {
                for (int i = 0; i < owned.Imprints.Count && i < EndgameImprintService.MaxSlotsPerPet; i++)
                {
                    list.Add(owned.Imprints[i] ?? "");
                }
            }
            while (list.Count < EndgameImprintService.MaxSlotsPerPet) list.Add("");
            return list;
        }

        public int CountPetEquippedImprints(string petId)
        {
            var list = GetPetImprints(petId);
            int cnt = 0;
            for (int i = 0; i < list.Count; i++)
            {
                if (EndgameImprintService.Get(list[i]) != null) cnt++;
            }
            return cnt;
        }

        /// <summary>在指定槽位（0..2）镶嵌或重铸化境潜觉印记：消耗 25 化境玄晶 + 5000 灵宠币。</summary>
        public (bool ok, string failReason) EquipPetImprint(string petId, int slotIdx, string imprintId)
        {
            EnsureLoaded();
            if (slotIdx < 0 || slotIdx >= EndgameImprintService.MaxSlotsPerPet)
                return (false, "invalid_slot");
            if (EndgameImprintService.Get(imprintId) == null)
                return (false, "invalid_imprint");
            if (!IsPetImprintUnlocked(petId))
                return (false, "locked_require_lv99_5star");
            if (ImprintEssence < EndgameImprintService.CraftEssenceCost)
                return (false, "no_essence");
            if (Coins < EndgameImprintService.CraftCoinCost)
                return (false, "no_coins");

            var owned = _data.OwnedPets[petId];
            if (owned.Imprints == null) owned.Imprints = new List<string>();
            while (owned.Imprints.Count < EndgameImprintService.MaxSlotsPerPet) owned.Imprints.Add("");

            if (string.Equals(owned.Imprints[slotIdx], imprintId, StringComparison.Ordinal))
                return (false, "already_equipped");

            _data.ImprintEssence -= EndgameImprintService.CraftEssenceCost;
            _data.Coins -= EndgameImprintService.CraftCoinCost;
            owned.Imprints[slotIdx] = imprintId;
            Save();
            return (true, "");
        }

        public bool ClearPetImprint(string petId, int slotIdx)
        {
            EnsureLoaded();
            if (slotIdx < 0 || slotIdx >= EndgameImprintService.MaxSlotsPerPet) return false;
            if (string.IsNullOrEmpty(petId) || !_data.OwnedPets.TryGetValue(petId, out var owned) || owned?.Imprints == null)
                return false;
            if (slotIdx >= owned.Imprints.Count || string.IsNullOrEmpty(owned.Imprints[slotIdx]))
                return false;
            owned.Imprints[slotIdx] = "";
            Save();
            return true;
        }

        /// <summary>构建当前编队内已达 Lv99 & 5★ 灵宠的化境潜觉印记快照（供 BattleController 开战装配）。</summary>
        public Dictionary<string, List<string>> SnapshotPetImprintsForBattle()
        {
            EnsureLoaded();
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            if (_data.Team == null) return map;
            for (int i = 0; i < _data.Team.Count; i++)
            {
                string pid = _data.Team[i];
                if (string.IsNullOrEmpty(pid) || !IsPetImprintUnlocked(pid)) continue;
                var list = GetPetImprints(pid);
                bool any = false;
                for (int k = 0; k < list.Count; k++)
                {
                    if (EndgameImprintService.Get(list[k]) != null) { any = true; break; }
                }
                if (any) map[pid] = list;
            }
            return map;
        }

        // ════════════ 3. 五行试炼塔（单色属性塔）进度与首通发奖 ════════════

        private ElementTowerStateData EnsureElementTowerState()
        {
            EnsureLoaded();
            if (_data.ElementTower == null) _data.ElementTower = new ElementTowerStateData();
            if (_data.ElementTower.BestFloors == null)
                _data.ElementTower.BestFloors = new Dictionary<string, int>(StringComparer.Ordinal);
            return _data.ElementTower;
        }

        public int ElementTowerBestFloor(string element)
        {
            if (string.IsNullOrEmpty(element)) return 0;
            var st = EnsureElementTowerState();
            return st.BestFloors.TryGetValue(element, out int fl) ? Math.Max(0, fl) : 0;
        }

        public int ElementTowerNextFloor(string element)
        {
            int best = ElementTowerBestFloor(element);
            return Math.Min(ElementTowerService.MaxFloorPerElement, best + 1);
        }

        public int ElementTowerTotalCleared()
        {
            var st = EnsureElementTowerState();
            int sum = 0;
            for (int i = 0; i < ElementTowerService.Towers.Length; i++)
            {
                sum += ElementTowerBestFloor(ElementTowerService.Towers[i].Element);
            }
            st.ClearedTotal = sum;
            return sum;
        }

        public bool HasElementTowerProgressLeft
        {
            get => ElementTowerService.IsUnlocked(this) && ElementTowerTotalCleared() < ElementTowerService.TotalFloors;
        }

        /// <summary>结算五行试炼塔胜利：首通幂等发放化境玄晶 / 灵玉 / 灵宠币 / 经验并推进层数。</summary>
        public ElementTowerClearOutcome RecordElementTowerClear(string element, int floor)
        {
            var st = EnsureElementTowerState();
            string cleanEl = ElementTowerService.GetTower(element).Element;
            int cleanFloor = Math.Max(1, Math.Min(ElementTowerService.MaxFloorPerElement, floor));
            int prevBest = ElementTowerBestFloor(cleanEl);
            bool firstClear = cleanFloor > prevBest;

            var outcome = new ElementTowerClearOutcome
            {
                Element = cleanEl,
                Floor = cleanFloor,
                FirstClear = firstClear,
            };

            if (firstClear)
            {
                st.BestFloors[cleanEl] = cleanFloor;
                var reward = ElementTowerService.FloorFirstClearReward(cleanFloor);
                outcome.GrantedEssence = reward.Essence;
                outcome.GrantedLingyu = reward.Lingyu;
                outcome.GrantedCoins = reward.Coins;
                outcome.GrantedExp = reward.Exp;
                _data.ImprintEssence = Math.Max(0, _data.ImprintEssence) + reward.Essence;
                _data.Lingyu += reward.Lingyu;
                _data.Coins += reward.Coins;
                _data.Exp += reward.Exp;
                st.ClearedTotal = ElementTowerTotalCleared();
            }
            else
            {
                // 重复刷层给少量体验经验，防零体力无限刷玄晶
                outcome.GrantedExp = 600;
                _data.Exp += 600;
            }

            Save();
            return outcome;
        }

        /// <summary>一键切入指定属性单色精锐编队（供五行试炼塔零摩擦上阵）。</summary>
        public bool ApplyAutoMonoElementTeam(string element, BalanceDatabase db = null)
        {
            EnsureLoaded();
            db = db ?? BalanceDatabase.Instance;
            var picked = ElementTowerService.AutoPickMonoElementTeam(this, element, db);
            if (picked.Count == 0) return false;
            _data.Team.Clear();
            _data.Team.AddRange(picked);
            SanitizePetAssists();
            SyncCurrentTeamToActiveDeck();
            Save();
            return true;
        }
    }
}
