using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public enum BattleState
    {
        PlayerTurn,
        Resolving,
        PetAttack,
        EnemyTurn,
        Victory,
        Defeat,
    }

    public sealed class TeamPetUnit
    {
        public PetDef Def;
        public int Level;
        public int Star;
        public SkillDef Skill;
        public int Atk;
        public double CritRate;
        public double CritDamage;
        public int ChargeMax;
        public int Charge;
        public bool IsAssist;
        public bool IsResonated;
        public string SubElement;
        public bool IsTransformed;
        public string TransformTitle;
        public List<PetAwakeningSlot> Awakenings = new List<PetAwakeningSlot>();
        public List<string> Imprints = new List<string>();
        public PetAssistCombatBonus AssistBonus;
        public int AssistChargeMax;
        public bool IsAssistSkillReady => AssistBonus?.AssistSkill != null && AssistChargeMax > ChargeMax && Charge >= AssistChargeMax;

        // 本局战斗伤害拆解统计（零每帧分配，战后直出 5 宠 MVP 伤害柱状条与副属/绝技占比）
        public long TotalDamageDealt;
        public long SubElementDamageDealt;
        public long SkillDamageDealt;
        public int ActiveSkillCasts;
        public int AssistSkillCasts;
        public int HitsCount;
    }

    public sealed class BattlePetDamageReport
    {
        public int PetIndex;
        public string PetId;
        public string PetName;
        public string Element;
        public int Star;
        public long TotalDamage;
        public long SubElementDamage;
        public long SkillDamage;
        public int ActiveSkillCasts;
        public int AssistSkillCasts;
        public int UnlockedAwakenings;
        public double SharePct;
        public bool IsMvp;
    }

    public sealed class EnemyChargeState
    {
        public double Mult;
        public string SkillId;
        public string ReleaseVfx;
    }

    public sealed class EnemyUnit
    {
        public EnemyDef Def;
        public int MaxHp;
        public int Hp;
        public int Atk;
        public int DefVal;
        public int BaseAtk;
        public int AttackCountdown;
        public int AttackInterval;
        public List<string> SkillIds = new List<string>();
        public List<int> SkillCds = new List<int>();
        public int SkillRotation;
        public int PhaseIndex;
        public EnemyChargeState Charging;
        public double DmgReduction;
        public int DmgReductionTurns;
        public int SlotIndex;
        public string RoleTag = "";
    }

    public readonly struct EnemyHitOutcome
    {
        public readonly int EnemyIndex;
        public readonly int Damage;
        public readonly bool Killed;

        public EnemyHitOutcome(int enemyIndex, int damage, bool killed)
        {
            EnemyIndex = enemyIndex;
            Damage = damage;
            Killed = killed;
        }
    }

    public sealed class SquadEnemyStrike
    {
        public int EnemyIndex;
        public string Element;
        public string ActionKind = "attack"; // "attack" | "squadHeal"
        public int Damage;
        public int Absorbed;
        public int HealedAmount;
        public bool HeroDead;
    }

    public sealed class PetAttackEvent
    {
        public int PetIndex;
        public string Element;
        public int Damage;
        public bool IsCrit;
        public int Counter; // 1 | 0 | -1
        public bool Voided;
        public bool Pierced;
        public MatchShapeKind Shape;
        public bool IsSubElement;
        public int EnhancedOrbs;
        public bool IsMassAttack;
        public bool AbsorbedByDamageShield;
        public int MatchGroupCount = 1;
        public int OrbCountTotal = 3;
    }

    public sealed class LiveMultiplierPreview
    {
        public int Combo;
        public int BonusCombo;
        public double TotalMultiplier = 1.0;
        public string Breakdown = "";
        public List<MultiplierChip> Chips = new List<MultiplierChip>();
        public DualLeaderTurnVerdict LeaderVerdict;
        public MatchShapeKind BestShape = MatchShapeKind.Normal;
        public bool HasMassAttack;
    }

    public sealed class TurnResolution
    {
        public int BaseCombo;
        public int BonusCombo;
        public int ActiveBonusCombo;
        public int LeaderBonusCombo;
        public int Combo;
        public double ComboMul;
        public double HighComboSurgeMult = 1.0;
        public List<PetAttackEvent> Attacks = new List<PetAttackEvent>();
        public int Heal;
        public bool HeartCrossTriggered;
        public int LShapeUnsealQuota;
        public List<MatchShapeKind> TriggeredShapes = new List<MatchShapeKind>();
        public List<GateUnmet> GateUnmet = new List<GateUnmet>();
        public bool AnyGateBroken;
        public bool PiercedVoidBySkill;
        public bool PiercedAbsorbBySkill;
        public DualLeaderTurnVerdict LeaderVerdict;
        public double DisplayTotalMultiplier = 1.0;
        public string DisplayMultiplierBreakdown = "";
        public List<MultiplierChip> DisplayChips = new List<MultiplierChip>();
        public int PoisonSelfDamage;
        public bool CrossUnshroudTriggered;
        public int AutoFollowUpTrueDamage;
    }

    public sealed class EnemyActResult
    {
        public string Action = "idle";
        public int Damage;
        public int Absorbed;
        public bool HeroDead;
        public int Healed;
        public string SkillName;
        public int BoardSealCount;
        public string SealedOrb;
        public int? SealedPetIndex;
        public bool StunnedSkip;
        public string PhaseLabel;
        public List<DotTick> DotTicks;
        public double Value;
        public int Turns;
        public string AbsorbElement;
        public List<SquadEnemyStrike> SquadStrikes;
    }

    public sealed class BattleResultData
    {
        public bool Win;
        public int Stars;
        public int Coins;
        public int Exp;
        public int Universal;
        public int TurnsUsed;
        public bool NoDamage;
        public List<string> BossDropPets = new List<string>();
    }

    /// <summary>第 3 章起与通天塔首领波次专属「开场先制机关」定义（100% 可用 PAD 形状/流派破解）。</summary>
    public sealed class BossPreemptiveSpec
    {
        public string Title;
        public string CounterTip;
        public int ShroudCount;
        public int SealCount;
        public int RouletteCount;
        public int PoisonCount;
        public int ThornCount;
        public int CloudTurns;
        public bool GrantUndying;
    }

    /// <summary>
    /// 战斗状态机与回合结算控制器（1:1 对齐 src/game/battle/BattleController.ts）。
    /// </summary>
    public sealed class BattleController
    {
        public StageDef Stage { get; }
        public List<TeamPetUnit> Team { get; } = new List<TeamPetUnit>();
        public int TeamRcvTotal { get; }
        public HashSet<string> TeamElementSet { get; } = new HashSet<string>();

        public int SealOrbCount { get; }
        public int SealColumnCount { get; }
        public bool NoHeartHeal { get; }
        public HashSet<string> BannedElements { get; }
        public List<string> MechanicHints { get; }
        public CompPenalty CompPenalty { get; }

        public BattleState State { get; private set; } = BattleState.PlayerTurn;
        public int HeroMaxHp { get; }
        public int HeroHp { get; private set; }

        public void SetCarryHeroHp(int hp)
        {
            HeroHp = Math.Max(1, Math.Min(HeroMaxHp, hp));
        }

        public int RevivesUsedInBattle { get; private set; }

        public void ReviveHeroHalf()
        {
            RevivesUsedInBattle++;
            Statuses.CleanseTeamDebuffs();
            HeroHp = Math.Max(1, (int)Math.Floor(HeroMaxHp * 0.5));
            State = BattleState.PlayerTurn;
        }

        public void ReviveHeroFull()
        {
            RevivesUsedInBattle++;
            Statuses.CleanseTeamDebuffs();
            HeroHp = HeroMaxHp;
            State = BattleState.PlayerTurn;
        }

        /// <summary>
        /// 按每日复活配额（默认 3 次）执行单次战地复活：
        /// 不设单场 1 次布尔锁，允许同场硬仗连续消耗全部每日复活机会并同步净化队伍减益。
        /// </summary>
        public bool TryAdReviveHalf(Func<bool> consumeDailyQuota)
        {
            if (consumeDailyQuota == null || !consumeDailyQuota()) return false;
            ReviveHeroHalf();
            return true;
        }

        public void ApplyCarriedSkillCharges(Dictionary<string, int> carried)
        {
            if (carried == null || carried.Count == 0) return;
            for (int i = 0; i < Team.Count; i++)
            {
                if (carried.TryGetValue(Team[i].Def.Id, out int c))
                {
                    Team[i].Charge = Math.Max(0, Math.Min(Team[i].Charge, c));
                }
            }
        }

        public Dictionary<string, int> SnapshotSkillCharges()
        {
            var dict = new Dictionary<string, int>(Team.Count);
            for (int i = 0; i < Team.Count; i++) dict[Team[i].Def.Id] = Team[i].Charge;
            return dict;
        }
        public int PassiveRegenPerTurn { get; }
        public double TeamDamageMult { get; }
        public LeaderSkillInfo LeaderSkill { get; }
        public double LeaderComboBonus { get; }
        public double TeamDamageReduction { get; }
        public double TeamHealBonus { get; }
        public LeaderArchetypeProfile MainLeaderArchetype { get; }
        public LeaderArchetypeProfile CoLeaderArchetype { get; }
        public int CoLeaderSlotIndex { get; } = -1;
        public bool Use7x6Board => (MainLeaderArchetype?.Enables7x6Board ?? false) || (CoLeaderArchetype?.Enables7x6Board ?? false);
        public int BoardCols => Use7x6Board ? 7 : _db.Root.Combat.BoardCols;
        public int BoardRows => Use7x6Board ? 6 : _db.Root.Combat.BoardRows;
        public double EnhancedOrbSpawnRate => Math.Min(
            0.65,
            LeaderArchetypeEngine.BaseEnhancedOrbDropRate
            + (MainLeaderArchetype?.EnhancedOrbDropBonus ?? 0.0)
            + (CoLeaderArchetype?.EnhancedOrbDropBonus ?? 0.0)
            + (TeamAwakenings?.EnhancedDropRateAdd ?? 0.0));
        public TeamAwakeningAggregate TeamAwakenings { get; private set; } = new TeamAwakeningAggregate();

        public int WaveIndex { get; private set; }
        public int TotalWaves => Stage.Waves.Count;
        public EnemyUnit Enemy { get; private set; }
        public List<EnemyUnit> Enemies { get; } = new List<EnemyUnit>();
        public int TargetEnemyIndex { get; private set; }
        public bool IsMultiEnemyWave => Enemies.Count > 1;
        public int AliveEnemyCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < Enemies.Count; i++) if (Enemies[i].Hp > 0) n++;
                return n;
            }
        }
        public bool AllEnemiesDead => AliveEnemyCount == 0;

        /// <summary>玩家点击场内任意存活敌怪即可切换锁定目标（单体 3~4 消优先集火该目标）。</summary>
        public bool SelectTargetEnemy(int index)
        {
            if (index < 0 || index >= Enemies.Count || Enemies[index].Hp <= 0) return false;
            TargetEnemyIndex = index;
            Enemy = Enemies[index];
            SyncEnemyStatusMirrors();
            return true;
        }

        private void AutoRetargetIfNeeded()
        {
            if (Enemy != null && Enemy.Hp > 0 && TargetEnemyIndex >= 0 && TargetEnemyIndex < Enemies.Count && ReferenceEquals(Enemies[TargetEnemyIndex], Enemy))
                return;
            int bestIdx = -1;
            int bestCd = int.MaxValue;
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (Enemies[i].Hp <= 0) continue;
                int cd = Enemies[i].AttackCountdown;
                if (cd < bestCd)
                {
                    bestCd = cd;
                    bestIdx = i;
                }
            }
            if (bestIdx >= 0)
            {
                TargetEnemyIndex = bestIdx;
                Enemy = Enemies[bestIdx];
            }
        }
        public int TurnsUsed { get; private set; }
        public bool TookDamage { get; private set; }
        public bool UndyingTriggered { get; set; }
        // Milestone 8: 首领 50% 超根性锁血二阶段 + 可击碎晶体护盾（仅第 3 章起首领终波 / 通天塔首领波激活）
        public bool BossSuperResolveArmed { get; private set; }
        public bool BossPhase2Triggered { get; private set; }
        public bool BossPhase2JustTriggered { get; set; }
        public int BossCrystalShields { get; private set; }
        public int BossShieldMax { get; private set; }
        public int BossShieldBrokenThisTurn { get; private set; }
        public bool BossShieldFullyShattered { get; private set; }
        public bool BossShieldExposed => _bossShieldExposedTurns > 0;
        private int _bossShieldExposedTurns;
        public bool NoviceMercy { get; }
        public int GuardianSavesLeft { get; private set; }
        public int LastCombo { get; private set; }

        public BattleStatusStore Statuses { get; } = new BattleStatusStore();
        public TowerRunModifiers RunMods { get; }
        public SkinCombatMods SkinMods { get; }
        public TeamImprintSummary TeamImprints { get; private set; } = new TeamImprintSummary();
        public bool IsTowerSeason { get; }
        public SeasonInfo ActiveSeason { get; }
        public AssistPetSpec ActiveAssist { get; }
        public int RevengeStacks => _revengeStacks;

        private readonly BalanceDatabase _db;
        private readonly LeaderTurnMods _leaderTurnMods;
        private readonly List<TeamMemberSpec> _memberSpecs = new List<TeamMemberSpec>();
        private readonly Func<double> _rng;
        private readonly int _teamAtkTotal;
        private readonly long? _seasonNowMs;
        private int _revengeStacks;
        private bool _waveFirstHitPending = true;

        private static readonly System.Random SharedRand = new System.Random();

        public BattleController(
            string stageId,
            IReadOnlyList<string> teamIds = null,
            Func<double> rng = null,
            Func<string, (int level, int star)> levelStarOf = null,
            BalanceDatabase db = null,
            TowerRunModifiers runMods = null,
            SkinCombatMods skinMods = null,
            AssistPetSpec assistPet = null,
            bool isTowerBattle = false,
            long? nowMs = null,
            IReadOnlyDictionary<string, string> petAssists = null,
            IReadOnlyDictionary<string, List<string>> petImprints = null)
        {
            _db = db ?? BalanceDatabase.Instance;
            Stage = _db.GetStage(stageId) ?? throw new ArgumentException($"未知关卡: {stageId}");
            _rng = rng ?? (() => SharedRand.NextDouble());
            RunMods = runMods ?? TowerRunModifiers.Empty();
            SkinMods = skinMods ?? SkinCombatMods.Empty();
            ActiveAssist = assistPet != null && assistPet.IsValid(_db) ? assistPet : null;
            IsTowerSeason = isTowerBattle;
            _seasonNowMs = nowMs;
            ActiveSeason = isTowerBattle ? SeasonService.GetCurrentSeason(nowMs) : null;

            NoviceMercy = _db.HasNoviceMercy(Stage.Id);
            GuardianSavesLeft = NoviceMercy ? _db.Root.Growth.NoviceMercy.GuardianSavesPerBattle : 0;

            var effectiveMembers = CatchupLiveOpsService.BuildEffectiveBattleMembers(
                teamIds, levelStarOf, ActiveAssist, isTowerBattle, _db);
            for (int i = 0; i < effectiveMembers.Count; i++)
            {
                var em = effectiveMembers[i];
                _memberSpecs.Add(new TeamMemberSpec { Def = em.Def, Level = em.Level, Star = em.Star });
                TeamElementSet.Add(em.Def.Element);
            }

            int atkSum = 0;
            int assistHpSum = 0;
            int assistRcvSum = 0;
            for (int i = 0; i < _memberSpecs.Count; i++)
            {
                var m = _memberSpecs[i];
                var em = effectiveMembers[i];
                var attribs = Formulas.ComputePetCombatAttribs(m.Def.Role, m.Def.Rarity, m.Star, m.Level, _db);
                var skill = SkillEngine.SkillForPet(m.Def, m.Star, m.Level, _db);
                int effCd = Math.Max(1, skill.Cd - RunMods.SkillCdReduce);
                int chargeMax = Formulas.ChargeMaxForCd(effCd, _db);
                int petAtk = (int)Math.Floor(Formulas.PetAtkInTeam(_memberSpecs, m, _db) * RunMods.AtkMult * SkinMods.CollectionAtkMult);

                PetAssistCombatBonus assistBonus = null;
                if (!em.IsAssist && petAssists != null
                    && petAssists.TryGetValue(m.Def.Id, out string assistPetId)
                    && !string.IsNullOrEmpty(assistPetId))
                {
                    var aDef = _db.GetPet(assistPetId);
                    if (aDef != null && aDef.Id != m.Def.Id)
                    {
                        var (aLv, aSt) = levelStarOf != null ? levelStarOf(aDef.Id) : (1, 1);
                        assistBonus = PetAwakeningEngine.ComputeAssistBonus(m.Def, aDef, aLv, aSt, _db);
                    }
                }
                if (assistBonus != null)
                {
                    petAtk += assistBonus.BonusAtk;
                    assistHpSum += assistBonus.BonusHp;
                    assistRcvSum += assistBonus.BonusRcv;
                }
                var awakenings = PetAwakeningEngine.ResolveSlots(
                    m.Def,
                    m.Star,
                    assistBonus != null ? (PetAwakeningKind?)assistBonus.InheritedAwakening : null);
                int assistChargeMax = assistBonus != null && assistBonus.AssistExtraChargeMax > 0
                    ? chargeMax + assistBonus.AssistExtraChargeMax
                    : chargeMax;

                List<string> petImprintList = null;
                if (!em.IsAssist && petImprints != null
                    && EndgameImprintService.IsPetEligible(m.Level, m.Star)
                    && petImprints.TryGetValue(m.Def.Id, out var rawImp) && rawImp != null)
                {
                    petImprintList = new List<string>(rawImp);
                }

                atkSum += petAtk;
                Team.Add(new TeamPetUnit
                {
                    Def = m.Def,
                    Level = m.Level,
                    Star = m.Star,
                    Skill = skill,
                    Atk = petAtk,
                    CritRate = attribs.CritRate + RunMods.CritRateAdd,
                    CritDamage = attribs.CritDamage + RunMods.CritDamageAdd,
                    ChargeMax = chargeMax,
                    AssistChargeMax = assistChargeMax,
                    Charge = Formulas.StartChargeFor(chargeMax, RunMods.FloorStartCdReduce, _db),
                    IsAssist = em.IsAssist,
                    IsResonated = em.IsResonated,
                    SubElement = LeaderArchetypeEngine.SubElementOf(m.Def),
                    Awakenings = awakenings,
                    Imprints = petImprintList ?? new List<string>(),
                    AssistBonus = assistBonus,
                });
            }
            _teamAtkTotal = atkSum;
            TeamAwakenings = PetAwakeningEngine.AggregateTeam(Team);
            TeamImprints = EndgameImprintService.AggregateTeam(Team);
            double totalInitChargePct = (TeamAwakenings?.InitialChargeBonusPct ?? 0.0) + (TeamImprints?.StartChargeBonusPct ?? 0.0);
            if (totalInitChargePct > 0.0)
            {
                for (int i = 0; i < Team.Count; i++)
                {
                    int addC = (int)Math.Floor(Team[i].ChargeMax * totalInitChargePct);
                    Team[i].Charge = Math.Min(Team[i].ChargeMax, Team[i].Charge + addC);
                }
            }

            // 双队长协同解析：槽位 0 为主队长；助战宠（或队尾压阵宠）为副队长
            MainLeaderArchetype = Team.Count > 0 ? LeaderArchetypeEngine.ResolveProfile(Team[0].Def) : null;
            int coIdx = -1;
            for (int i = 1; i < Team.Count; i++)
            {
                if (Team[i].IsAssist) { coIdx = i; break; }
            }
            if (coIdx < 0 && Team.Count >= 2) coIdx = Team.Count - 1;
            CoLeaderSlotIndex = coIdx;
            CoLeaderArchetype = coIdx >= 0 ? LeaderArchetypeEngine.ResolveProfile(Team[coIdx].Def) : null;

            double imprintHpMult = 1.0 + (TeamImprints?.TeamHpBonusPct ?? 0.0);
            HeroMaxHp = (int)Math.Floor(Formulas.TeamMaxHp(_memberSpecs, _db) * RunMods.HpMult * SkinMods.CollectionHpMult * imprintHpMult) + assistHpSum;
            HeroHp = HeroMaxHp;
            TeamRcvTotal = Formulas.TeamRcv(_memberSpecs, _db) + assistRcvSum;

            var fx = Formulas.TeamEffectAggregate(_memberSpecs, _db);
            PassiveRegenPerTurn = (int)Math.Floor(HeroMaxHp * fx.RegenPct);
            TeamDamageMult = fx.TeamDamageMult;
            LeaderSkill = Formulas.TeamLeaderSkill(_memberSpecs);
            LeaderComboBonus = Formulas.LeaderComboBonus(_memberSpecs) + SkinMods.ComboBonusPct;
            _leaderTurnMods = Formulas.TeamLeaderTurnMods(_memberSpecs);
            TeamDamageReduction = fx.DamageReduction + RunMods.DamageReductionAdd;
            TeamHealBonus = fx.HealBonus + RunMods.HealBonusAdd;

            double skinShieldPct = SkinMods.HasPerk("crimson_shield") ? 0.05 : 0.0;
            int startShield = (int)Math.Floor(HeroMaxHp * (fx.StartShieldPct + skinShieldPct));
            if (startShield > 0)
            {
                Statuses.Add(new StatusInstance
                {
                    Id = "team_shield", Kind = "shield", Owner = "team",
                    Value = startShield, SourceSkillId = "passive_start_shield", Stack = "add",
                });
            }

            var mech = Formulas.ResolveMechanics(Stage.Mechanics, _db);
            SealOrbCount = mech.SealOrbs;
            SealColumnCount = mech.SealColumns;
            NoHeartHeal = mech.NoHeartHeal;
            BannedElements = mech.BannedElements;
            MechanicHints = mech.Hints;
            CompPenalty = mech.CompPenalty
                ? Formulas.EvaluateCompPenalty(TeamElementSet.Count, _db)
                : new CompPenalty();

            SpawnWaveSquad(0);
            ApplyCompPenaltyToEnemy();
        }

        public int Shield => (int)(Statuses.Get("team", "shield")?.Value ?? 0);
        public bool IsFinished => State == BattleState.Victory || State == BattleState.Defeat;
        public int? SealedPetIndex => Statuses.SealedPetIndex();

        public double DragTimeLimit
        {
            get
            {
                var c = _db.Root.Combat;
                double t = c.DragTimeLimit + Statuses.DragTimeDelta() + RunMods.DragTimeAdd + (TeamAwakenings?.DragTimeAddSec ?? 0.0) + (TeamImprints?.DragTimeAddSec ?? 0.0);
                return Math.Min(c.DragTimeMax, Math.Max(c.DragTimeMin, t));
            }
        }

        public void BeginResolve()
        {
            State = BattleState.Resolving;
            TurnsUsed++;
        }

        public void CancelResolve() => State = BattleState.PlayerTurn;

        public void RefundFruitlessTurn()
        {
            TurnsUsed = Math.Max(0, TurnsUsed - 1);
            State = BattleState.PlayerTurn;
        }

        public void ResetEnemyHpForPractice()
        {
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (Enemies[i] != null) Enemies[i].Hp = Enemies[i].MaxHp;
            }
            if (Enemy != null) Enemy.Hp = Enemy.MaxHp;
        }

        public bool ConsumeGuardianSave()
        {
            if (GuardianSavesLeft <= 0) return false;
            GuardianSavesLeft--;
            Statuses.CleanseTeamDebuffs();
            HeroHp = Math.Max(1, (int)Math.Floor(HeroMaxHp * _db.Root.Growth.NoviceMercy.GuardianRestorePct));
            return true;
        }

        public TurnResolution ResolveTurn(IReadOnlyList<MatchGroup> groups)
        {
            State = BattleState.PetAttack;
            int baseCombo = groups.Count;
            var res = new TurnResolution
            {
                BaseCombo = baseCombo,
                Combo = baseCombo,
            };

            // 首消统计（硬闸门与连锋令只认 waveIndex == 0）+ 五大战术形状 + 强化/毒/暗黑破除汇总
            var firstElements = new HashSet<string>();
            int firstCombo = 0;
            int heartOrbsTotal = 0;
            int poisonOrbsTotal = 0;
            int totalEnhancedOrbs = 0;
            int totalFullRows = 0;
            bool heartCrossTriggered = false;
            bool anyCrossTriggered = false;
            bool anySpecialShape = false;
            bool hasCrossOrVdp = false;
            bool hasBigMatch5Plus = false;
            bool hasAttackMass = false;
            bool hasRowOrVdp = false;
            var bestShape = MatchShapeKind.Normal;
            double bestShapeMult = 1.0;
            var rowBonusByElement = new Dictionary<string, double>(StringComparer.Ordinal);
            var seenShapes = new HashSet<MatchShapeKind>();
            int boardCols = BoardCols;

            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.Shape == MatchShapeKind.Normal && g.Cells != null && g.Cells.Count >= 4)
                {
                    BoardModel.ClassifyMatchShape(g, boardCols);
                }
                if (g.Shape != MatchShapeKind.Normal)
                {
                    anySpecialShape = true;
                    if (seenShapes.Add(g.Shape)) res.TriggeredShapes.Add(g.Shape);
                    double sMul = Formulas.MatchShapeDamageMultiplier(g.Shape);
                    if (sMul > bestShapeMult)
                    {
                        bestShapeMult = sMul;
                        bestShape = g.Shape;
                    }
                }
                if (g.Cells != null && g.Cells.Count >= 5 && g.Orb != "poison") hasBigMatch5Plus = true;
                if (g.Orb != "heart" && g.Orb != "poison" && !BannedElements.Contains(g.Orb)
                    && ((g.Cells != null && g.Cells.Count >= 5) || g.Shape == MatchShapeKind.RowFull
                        || g.Shape == MatchShapeKind.Cross5 || g.Shape == MatchShapeKind.VdpBox3x3))
                {
                    hasAttackMass = true;
                }
                if (g.Shape == MatchShapeKind.LShape)
                {
                    res.LShapeUnsealQuota += Formulas.LShapeExtraUnsealCount;
                }
                if (g.Shape == MatchShapeKind.Cross5)
                {
                    anyCrossTriggered = true;
                    hasCrossOrVdp = true;
                }
                if (g.Shape == MatchShapeKind.VdpBox3x3)
                {
                    hasCrossOrVdp = true;
                    hasRowOrVdp = true;
                }
                if (g.FullRowCount > 0 && !string.IsNullOrEmpty(g.Orb) && g.Orb != "heart" && g.Orb != "poison")
                {
                    hasRowOrVdp = true;
                    totalFullRows += g.FullRowCount;
                    double addRow = g.FullRowCount * Formulas.RowFullElementBonusPerRow;
                    rowBonusByElement[g.Orb] = rowBonusByElement.TryGetValue(g.Orb, out var curR) ? curR + addRow : addRow;
                }
                if (g.EnhancedCount > 0 && g.Orb != "poison") totalEnhancedOrbs += g.EnhancedCount;

                if (g.Orb == "heart")
                {
                    heartOrbsTotal += g.Cells.Count;
                    if (g.Shape == MatchShapeKind.Cross5) heartCrossTriggered = true;
                }
                else if (g.Orb == "poison")
                {
                    poisonOrbsTotal += g.Cells.Count;
                }

                if (g.WaveIndex != 0) continue;
                firstCombo++;
                if (g.Orb == "heart" || g.Orb == "poison" || BannedElements.Contains(g.Orb)) continue;
                if (TeamElementSet.Contains(g.Orb)) firstElements.Add(g.Orb);
            }

            if (anyCrossTriggered) res.CrossUnshroudTriggered = true;

            int activeBonusCombo = Statuses.BonusComboFromBuffs();
            // 六大流派双队长规则判定（主队长 × 副队长协同乘算 + 队长加连 + 固定追打真伤 + 阵形减伤）
            var leaderVerdict = LeaderArchetypeEngine.EvaluateTurn(
                MainLeaderArchetype, CoLeaderArchetype, groups, baseCombo + activeBonusCombo,
                firstElements.Count, heartOrbsTotal > 0, heartCrossTriggered,
                anySpecialShape, hasCrossOrVdp, hasBigMatch5Plus, hasRowOrVdp);
            int leaderBonusCombo = leaderVerdict.BonusCombo;
            int totalBonusCombo = activeBonusCombo + leaderBonusCombo;
            int combo = baseCombo + totalBonusCombo;
            int effectiveFirstCombo = firstCombo + totalBonusCombo;

            double comboMul = Formulas.ComboMultiplier(combo, LeaderComboBonus, _db);
            double surgeMult = Formulas.HighComboSurgeMultiplier(combo);
            res.ActiveBonusCombo = activeBonusCombo;
            res.LeaderBonusCombo = leaderBonusCombo;
            res.BonusCombo = totalBonusCombo;
            res.Combo = combo;
            res.ComboMul = comboMul;
            res.HighComboSurgeMult = surgeMult;
            res.LeaderVerdict = leaderVerdict;
            res.AutoFollowUpTrueDamage = leaderVerdict.AutoFollowUpTrueDamage;

            var gates = Statuses.GetGateSnapshot();
            var verdict = Formulas.EvaluateTurnGates(gates, firstElements.Count, effectiveFirstCombo);
            res.GateUnmet = verdict.Unmet;
            bool hadHardGate = gates.ElementNeed > 0 || gates.ComboNeed > 0;
            bool hardGateSatisfied = hadHardGate && verdict.Unmet.Count == 0;

            double dmgBuffMult = Statuses.Get("team", "teamDamageBuff")?.Value ?? 1.0;
            double baseTeamMult = dmgBuffMult * TeamDamageMult * Statuses.TeamAtkDebuffMult();
            // 流派双队长已接管全部主副队长攻击倍率，避免与旧版 _leaderTurnMods 隐性双算叠乘
            bool useLegacyLeaderMods = MainLeaderArchetype == null;
            double leaderComboMult = useLegacyLeaderMods && _leaderTurnMods.ComboStepThreshold > 0 && effectiveFirstCombo >= _leaderTurnMods.ComboStepThreshold
                ? _leaderTurnMods.ComboStepMult
                : 1.0;

            double runDamageMult = 1.0;
            if (RunMods.LastStandMult > 1.0 && HeroHp <= HeroMaxHp * TowerRunModifiers.LastStandHpPct)
                runDamageMult *= RunMods.LastStandMult;
            double enemyHpPct = (double)Enemy.Hp / Math.Max(1, Enemy.MaxHp);
            if (RunMods.HunterMult > 1.0 && enemyHpPct > TowerRunModifiers.HunterHpPct)
                runDamageMult *= RunMods.HunterMult;
            if (RunMods.ReaperMult > 1.0 && enemyHpPct < TowerRunModifiers.ReaperHpPct)
                runDamageMult *= RunMods.ReaperMult;
            if (RunMods.RevengePerStack > 0.0 && _revengeStacks > 0)
                runDamageMult *= 1.0 + RunMods.RevengePerStack * _revengeStacks;

            if (useLegacyLeaderMods && !string.IsNullOrEmpty(_leaderTurnMods.HpCondMode))
            {
                double pct = (double)HeroHp / Math.Max(1, HeroMaxHp);
                bool met = _leaderTurnMods.HpCondMode == "high"
                    ? pct >= _leaderTurnMods.HpCondThreshold
                    : pct <= _leaderTurnMods.HpCondThreshold;
                if (met) runDamageMult *= _leaderTurnMods.HpCondMult;
            }

            double comboMasterMult = RunMods.ComboMasterMult > 1.0 && combo >= TowerRunModifiers.ComboMasterThreshold
                ? RunMods.ComboMasterMult
                : 1.0;
            double heartFireMult = 1.0 + RunMods.HeartFirePerOrb * heartOrbsTotal;
            double totalRunMult = runDamageMult * comboMasterMult * heartFireMult * leaderComboMult * surgeMult * leaderVerdict.CombinedLeaderMult;

            // 构建给玩家一秒读懂的总倍率数值与通俗拆解文案
            double comboTotal = Formulas.Round3(comboMul * surgeMult * leaderComboMult);
            double enhDisplay = totalEnhancedOrbs > 0 ? (1.0 + Math.Min(6, totalEnhancedOrbs) * LeaderArchetypeEngine.EnhancedOrbBonusPerOrb) : 1.0;
            double rowDisplay = totalFullRows > 0 ? (1.0 + totalFullRows * Formulas.RowFullElementBonusPerRow) : 1.0;
            res.DisplayTotalMultiplier = Formulas.Round3(comboTotal * leaderVerdict.CombinedLeaderMult * bestShapeMult * rowDisplay * enhDisplay);
            res.DisplayMultiplierBreakdown = LeaderArchetypeEngine.FormatPlainBreakdown(
                comboTotal, leaderVerdict, bestShape, bestShapeMult, totalEnhancedOrbs, totalFullRows,
                gates.ElementNeed, firstElements.Count);
            res.DisplayChips = LeaderArchetypeEngine.BuildMultiplierChips(
                comboTotal, leaderVerdict, MainLeaderArchetype, CoLeaderArchetype,
                bestShape, bestShapeMult, totalEnhancedOrbs, totalFullRows,
                gates.ElementNeed, firstElements.Count,
                hasMassAttack: IsMultiEnemyWave && hasAttackMass);

            // Milestone 8 + 终局天梯: 晶体护盾减伤（普通2层28% / 终局3层42%）或破盾易伤（+35%）结算 + 高连/阵形破盾计数
            BossShieldBrokenThisTurn = 0;
            BossShieldFullyShattered = false;
            double shieldHoldScale = BossShieldMax >= 3 ? 0.58 : 0.72;
            double crystalShieldDmgScale = BossCrystalShields > 0
                ? shieldHoldScale
                : (_bossShieldExposedTurns > 0 ? 1.35 : 1.0);
            if (BossCrystalShields > 0 && (combo >= 5 || bestShape != MatchShapeKind.Normal))
            {
                int breakAmt = (bestShape == MatchShapeKind.VdpBox3x3 || combo >= 8) ? 2 : 1;
                int actualBreak = Math.Min(BossCrystalShields, breakAmt);
                BossCrystalShields -= actualBreak;
                BossShieldBrokenThisTurn = actualBreak;
                if (BossCrystalShields == 0)
                {
                    BossShieldFullyShattered = true;
                    _bossShieldExposedTurns = 1;
                    crystalShieldDmgScale = 1.35;
                }
            }

            int healOrbs = 0;
            for (int gi = 0; gi < groups.Count; gi++)
            {
                if (groups[gi].Orb == "heart") healOrbs += groups[gi].Cells.Count;
            }

            int effDef = EnemyDefEffective();
            bool guaranteedCrit = Statuses.HasGuaranteedCrit();
            bool hasPierceVoid = Statuses.HasPierceVoid();
            bool hasPierceAbsorb = Statuses.HasPierceAbsorb();
            bool firstAttackPending = RunMods.FirstMatchCrit;
            int dmgAbsorbThresh = Statuses.DamageAbsorbThreshold();
            var thunderConsumed = new bool[groups.Count];

            // 业界顶级 PAD / 神魔之塔「一宠一拍」同属合击结算：
            // Pass 0（全队主属性左→右 Slot 0..N-1）→ Pass 1（UR 副属性左→右追击）；
            // 同只灵宠的多组同色消珠精准合并为一次清晰高燃打击，彻底消灭旧版 10~16 段交错乱射与同宠自我打断！
            for (int strikePass = 0; strikePass < 2; strikePass++)
            {
                bool isSubPass = strikePass == 1;
                for (int pi = 0; pi < Team.Count; pi++)
                {
                    var pet = Team[pi];
                    string strikeEl = isSubPass ? pet.SubElement : pet.Def.Element;
                    if (string.IsNullOrEmpty(strikeEl) || strikeEl == "heart" || strikeEl == "poison" || BannedElements.Contains(strikeEl))
                        continue;

                    int matchedGroupCount = 0;
                    for (int gi = 0; gi < groups.Count; gi++)
                    {
                        if (groups[gi].Orb == strikeEl) matchedGroupCount++;
                    }
                    if (matchedGroupCount == 0) continue;

                    double skinCritAdd = (combo >= 3 && SkinMods.HasPerk("inkgold_crit")) ? 0.04 : 0.0;
                    bool isCrit = guaranteedCrit || firstAttackPending || _rng() < (pet.CritRate + skinCritAdd);
                    firstAttackPending = false;

                    int counterRel = Formulas.CounterRelation(strikeEl, Enemy.Def.Element, _db);
                    double skinCounterMult = (counterRel > 0 && SkinMods.CounterBonusPct > 0.0) ? (1.0 + SkinMods.CounterBonusPct) : 1.0;
                    int atkForPass = isSubPass
                        ? Math.Max(1, (int)Math.Floor(pet.Atk * LeaderArchetypeEngine.SubElementStrikeRatio))
                        : pet.Atk;
                    double elLeaderMult = useLegacyLeaderMods && _leaderTurnMods.ElementMultElement == strikeEl ? _leaderTurnMods.ElementMultValue : 1.0;
                    double elBuff = Statuses.ElementBuffMult(strikeEl)
                        * RunMods.ElementMultOf(strikeEl)
                        * SeasonService.ElementDamageMultiplier(strikeEl, IsTowerSeason, _seasonNowMs);
                    double traitAndKillerMult = ElementTraitDamageMult(pet.Def, Enemy.Def.Element)
                        * Formulas.KillerMult(pet.Def, Enemy.Def.Element, _db);
                    double elAbsorbMult = Statuses.ElementAbsorbMult(strikeEl);

                    if (hasPierceAbsorb && Statuses.HasEnemyElementAbsorbFor(strikeEl))
                    {
                        res.PiercedAbsorbBySkill = true;
                        res.AnyGateBroken = true;
                    }

                    double summedEffectiveDamage = 0.0;
                    int thunderBonus = 0;
                    int totalOrbs = 0;
                    int totalEnhanced = 0;
                    bool isMass = false;
                    bool hasVdpGroup = false;
                    int bestVoidMatchCount = 0;
                    var bestPetShape = MatchShapeKind.Normal;
                    double bestPetShapeMult = 1.0;

                    for (int gi = 0; gi < groups.Count; gi++)
                    {
                        var g = groups[gi];
                        if (g.Orb != strikeEl) continue;

                        double bigMatchMult = useLegacyLeaderMods && _leaderTurnMods.BigMatchCount > 0 && g.Cells.Count >= _leaderTurnMods.BigMatchCount
                            ? _leaderTurnMods.BigMatchMult
                            : 1.0;
                        double shapeDmgMult = Formulas.MatchShapeDamageMultiplier(g.Shape);
                        double awkRowExtra = g.FullRowCount > 0 ? TeamAwakenings.RowBonusForElement(strikeEl) : 0.0;
                        double rowMult = 1.0 + (rowBonusByElement.TryGetValue(strikeEl, out var rBonus) ? rBonus : 0.0) + awkRowExtra;
                        double enhancedMult = 1.0 + g.EnhancedCount * LeaderArchetypeEngine.EnhancedOrbBonusPerOrb;
                        double thornClearMult = g.ThornCount > 0 ? (1.0 + g.ThornCount * 0.12) : 1.0;
                        double baseDefIgnore = Formulas.MatchShapeDefIgnorePct(g.Shape);
                        double effectiveEnemyDr = Enemy.DmgReduction * (1.0 - Formulas.MatchShapeEnemyDrIgnorePct(g.Shape));

                        var (awkDmgMult, awkDefIgnore) = PetAwakeningEngine.EvaluatePersonalStrikeBonus(pet, g, combo);
                        var (impDmgMult, impDefIgnore) = EndgameImprintService.EvaluatePersonalStrike(pet.Imprints, counterRel, combo);
                        double petDef = effDef * Math.Max(0.0, 1.0 - Math.Min(0.88, baseDefIgnore + awkDefIgnore + impDefIgnore));

                        double raw = Formulas.CalcDamage(new DamageInput
                        {
                            Atk = atkForPass,
                            MatchCount = g.Cells.Count,
                            Combo = combo,
                            AttackerElement = strikeEl,
                            DefenderElement = Enemy.Def.Element,
                            DefenderDef = petDef,
                            IsCrit = isCrit,
                            CritDamage = pet.CritDamage,
                            BuffMult = baseTeamMult * elBuff * totalRunMult * elLeaderMult * bigMatchMult * skinCounterMult * shapeDmgMult * rowMult * enhancedMult * thornClearMult * crystalShieldDmgScale * awkDmgMult * impDmgMult,
                            ComboBonus = LeaderComboBonus,
                        }, _db) * traitAndKillerMult;

                        summedEffectiveDamage += raw * (1.0 - effectiveEnemyDr) * elAbsorbMult * verdict.TurnMult;

                        if (!isSubPass && !thunderConsumed[gi] && verdict.TurnMult > 0
                            && RunMods.ThunderTrueDamagePct > 0.0 && g.Cells.Count >= TowerRunModifiers.BigMatchCount)
                        {
                            thunderBonus += (int)Math.Floor(_teamAtkTotal * RunMods.ThunderTrueDamagePct);
                            thunderConsumed[gi] = true;
                        }

                        totalOrbs += g.Cells.Count;
                        totalEnhanced += g.EnhancedCount;
                        if (g.Cells.Count >= 5 || g.Shape == MatchShapeKind.RowFull
                            || g.Shape == MatchShapeKind.Cross5 || g.Shape == MatchShapeKind.VdpBox3x3)
                        {
                            isMass = true;
                        }
                        if (g.Shape == MatchShapeKind.VdpBox3x3) hasVdpGroup = true;
                        if (g.Shape != MatchShapeKind.Normal && (shapeDmgMult > bestPetShapeMult || bestPetShape == MatchShapeKind.Normal))
                        {
                            bestPetShapeMult = shapeDmgMult;
                            bestPetShape = g.Shape;
                        }
                        int gVoidCnt = (g.Shape == MatchShapeKind.VdpBox3x3 || hasPierceVoid)
                            ? Math.Max(g.Cells.Count, _db.Root.Combat.DamageGates.VoidPierceMatchCount)
                            : g.Cells.Count;
                        if (gVoidCnt > bestVoidMatchCount) bestVoidMatchCount = gVoidCnt;
                    }

                    int damage = Math.Max(1, (int)Math.Floor(summedEffectiveDamage) + thunderBonus);
                    var voidOutcome = Formulas.ApplyDamageVoid(damage, bestVoidMatchCount, gates.VoidThreshold, _db);
                    damage = Math.Max(1, voidOutcome.Damage);
                    if (voidOutcome.Pierced)
                    {
                        res.AnyGateBroken = true;
                        if (hasPierceVoid && !hasVdpGroup) res.PiercedVoidBySkill = true;
                    }

                    bool absorbedByDmgShield = false;
                    if (dmgAbsorbThresh > 0)
                    {
                        if (hasPierceAbsorb)
                        {
                            res.PiercedAbsorbBySkill = true;
                            res.AnyGateBroken = true;
                        }
                        else if (damage > dmgAbsorbThresh)
                        {
                            absorbedByDmgShield = true;
                        }
                    }

                    res.Attacks.Add(new PetAttackEvent
                    {
                        PetIndex = pi,
                        Element = strikeEl,
                        Damage = damage,
                        IsCrit = isCrit,
                        Counter = counterRel,
                        Voided = voidOutcome.Voided,
                        Pierced = voidOutcome.Pierced || (dmgAbsorbThresh > 0 && hasPierceAbsorb),
                        Shape = bestPetShape,
                        IsSubElement = isSubPass,
                        EnhancedOrbs = totalEnhanced,
                        IsMassAttack = isMass,
                        AbsorbedByDamageShield = absorbedByDmgShield,
                        MatchGroupCount = matchedGroupCount,
                        OrbCountTotal = totalOrbs,
                    });
                }
            }

            double skinHeartMult = SkinMods.HasPerk("jade_heal") ? 1.06 : 1.0;
            double crossHealMult = heartCrossTriggered ? Formulas.HeartCrossHealMultiplier : 1.0;
            int heartHeal = (healOrbs > 0 && !NoHeartHeal)
                ? (int)Math.Floor(Formulas.CalcHeal(TeamRcvTotal, healOrbs, combo, TeamHealBonus, _db) * Statuses.HeartHealMult() * skinHeartMult * crossHealMult)
                : 0;
            res.Heal = heartHeal + PassiveRegenPerTurn;

            if (heartCrossTriggered)
            {
                res.HeartCrossTriggered = true;
                Statuses.Add(new StatusInstance
                {
                    Id = "team_cross_guard",
                    Kind = "crossGuard",
                    Owner = "team",
                    Value = Formulas.HeartCrossDamageReduction,
                    TurnsLeft = 1,
                    Stack = "max",
                });
            }

            if (leaderVerdict.ExtraDamageReduction > 0.0)
            {
                Statuses.Add(new StatusInstance
                {
                    Id = "team_leader_guard",
                    Kind = "leaderGuard",
                    Owner = "team",
                    Value = leaderVerdict.ExtraDamageReduction,
                    TurnsLeft = 1,
                    Stack = "max",
                });
            }

            if (poisonOrbsTotal >= 3)
            {
                double pct = LeaderArchetypeEngine.PoisonBaseSelfDmgPct
                    + Math.Max(0, poisonOrbsTotal - 3) * LeaderArchetypeEngine.PoisonExtraPerOrbPct;
                double poisonDr = Math.Min(0.5, (heartCrossTriggered ? Formulas.HeartCrossDamageReduction : 0.0) + leaderVerdict.ExtraDamageReduction * 0.5);
                double awkPoisonResist = TeamAwakenings?.PoisonDamageReducePct ?? 0.0;
                res.PoisonSelfDamage = Math.Max(1, (int)Math.Floor(HeroMaxHp * pct * (1.0 - poisonDr) * (1.0 - awkPoisonResist)));
            }

            if (hardGateSatisfied) res.AnyGateBroken = true;
            _revengeStacks = 0;
            Statuses.ConsumeCtwFreeArrange();
            AwardSkillCharge(groups);
            LastCombo = effectiveFirstCombo;
            return res;
        }

        /// <summary>实时估算当前盘面/连击下的总倍率与通俗中文拆解（拖珠预演与逐组消除共源）。</summary>
        public LiveMultiplierPreview EstimateLiveMultiplierPreview(IReadOnlyList<MatchGroup> groups)
        {
            var prev = new LiveMultiplierPreview();
            if (groups == null || groups.Count == 0) return prev;

            int combo = groups.Count;
            prev.Combo = combo;
            var firstElements = new HashSet<string>();
            int firstCombo = 0;
            int totalEnhanced = 0;
            int totalFullRows = 0;
            bool heartMatched = false;
            bool heartCross = false;
            bool anyShape = false;
            bool hasCrossOrVdp = false;
            bool hasBig5 = false;
            bool hasAttackMass = false;
            bool hasRowOrVdp = false;
            var bestShape = MatchShapeKind.Normal;
            double bestShapeMult = 1.0;

            for (int i = 0; i < groups.Count; i++)
            {
                var g = groups[i];
                if (g.Shape == MatchShapeKind.Normal && g.Cells != null && g.Cells.Count >= 4)
                {
                    BoardModel.ClassifyMatchShape(g, BoardCols);
                }
                if (g.Shape != MatchShapeKind.Normal)
                {
                    anyShape = true;
                    double sMul = Formulas.MatchShapeDamageMultiplier(g.Shape);
                    if (sMul > bestShapeMult) { bestShapeMult = sMul; bestShape = g.Shape; }
                }
                if (g.Cells != null && g.Cells.Count >= 5 && g.Orb != "poison") hasBig5 = true;
                if (g.Orb != "heart" && g.Orb != "poison" && !BannedElements.Contains(g.Orb)
                    && ((g.Cells != null && g.Cells.Count >= 5) || g.Shape == MatchShapeKind.RowFull
                        || g.Shape == MatchShapeKind.Cross5 || g.Shape == MatchShapeKind.VdpBox3x3))
                {
                    hasAttackMass = true;
                }
                if (g.Shape == MatchShapeKind.Cross5 || g.Shape == MatchShapeKind.VdpBox3x3) hasCrossOrVdp = true;
                if (g.Shape == MatchShapeKind.VdpBox3x3 || g.FullRowCount > 0) hasRowOrVdp = true;
                if (g.FullRowCount > 0 && g.Orb != "heart" && g.Orb != "poison") totalFullRows += g.FullRowCount;
                if (g.EnhancedCount > 0 && g.Orb != "poison") totalEnhanced += g.EnhancedCount;
                if (g.Orb == "heart")
                {
                    heartMatched = true;
                    if (g.Shape == MatchShapeKind.Cross5) heartCross = true;
                }
                if (g.WaveIndex == 0)
                {
                    firstCombo++;
                    if (g.Orb != "heart" && g.Orb != "poison" && !BannedElements.Contains(g.Orb) && TeamElementSet.Contains(g.Orb))
                        firstElements.Add(g.Orb);
                }
            }

            var gates = Statuses.GetGateSnapshot();
            int activeBonusCombo = Statuses.BonusComboFromBuffs();
            var lv = LeaderArchetypeEngine.EvaluateTurn(
                MainLeaderArchetype, CoLeaderArchetype, groups, combo + activeBonusCombo,
                firstElements.Count, heartMatched, heartCross,
                anyShape, hasCrossOrVdp, hasBig5, hasRowOrVdp);
            int totalBonusCombo = activeBonusCombo + lv.BonusCombo;
            int effCombo = combo + totalBonusCombo;
            int effFirstCombo = firstCombo + totalBonusCombo;
            prev.BonusCombo = totalBonusCombo;
            prev.Combo = effCombo;

            double comboMul = Formulas.ComboMultiplier(effCombo, LeaderComboBonus, _db);
            double surgeMult = Formulas.HighComboSurgeMultiplier(effCombo);
            double leaderStep = MainLeaderArchetype == null && _leaderTurnMods.ComboStepThreshold > 0 && effFirstCombo >= _leaderTurnMods.ComboStepThreshold
                ? _leaderTurnMods.ComboStepMult : 1.0;
            double comboTotal = Formulas.Round3(comboMul * surgeMult * leaderStep);
            double enhDisplay = totalEnhanced > 0 ? (1.0 + Math.Min(6, totalEnhanced) * LeaderArchetypeEngine.EnhancedOrbBonusPerOrb) : 1.0;
            double rowDisplay = totalFullRows > 0 ? (1.0 + totalFullRows * Formulas.RowFullElementBonusPerRow) : 1.0;

            bool showMassChip = IsMultiEnemyWave && hasAttackMass;
            prev.LeaderVerdict = lv;
            prev.BestShape = bestShape;
            prev.HasMassAttack = showMassChip;
            prev.TotalMultiplier = Formulas.Round3(comboTotal * lv.CombinedLeaderMult * bestShapeMult * rowDisplay * enhDisplay);
            prev.Breakdown = LeaderArchetypeEngine.FormatPlainBreakdown(
                comboTotal, lv, bestShape, bestShapeMult, totalEnhanced, totalFullRows,
                gates.ElementNeed, firstElements.Count);
            prev.Chips = LeaderArchetypeEngine.BuildMultiplierChips(
                comboTotal, lv, MainLeaderArchetype, CoLeaderArchetype,
                bestShape, bestShapeMult, totalEnhanced, totalFullRows,
                gates.ElementNeed, firstElements.Count,
                hasMassAttack: showMassChip);
            return prev;
        }

        /// <summary>
        /// PAD 级宠栏实时滚涨「诚实预期实伤」：与 ResolveTurn 共享同一套克制/抵抗/防御/减伤/增伤/觉醒/双队长/连击公式（不含随机暴击），
        /// 保证消珠滚涨数字与随后落到怪物身上的真实出伤零割裂、一眼读懂！
        /// </summary>
        public (int estAtk, double totalMult) EstimatePetRollingAttack(int petIndex, IReadOnlyList<MatchGroup> groupsSoFar, int runningCombo)
        {
            if (petIndex < 0 || petIndex >= Team.Count || groupsSoFar == null || groupsSoFar.Count == 0 || runningCombo <= 0)
                return (0, 0.0);

            var pet = Team[petIndex];
            string defEl = Enemy?.Def?.Element ?? "neutral";
            int effDef = Enemy != null ? EnemyDefEffective() : 0;
            double enemyDr = Enemy != null ? Enemy.DmgReduction : 0.0;

            int rowCountMain = 0;
            int rowCountSub = 0;
            int heartOrbsTotal = 0;
            for (int i = 0; i < groupsSoFar.Count; i++)
            {
                var g = groupsSoFar[i];
                if (g.Orb == "heart") { heartOrbsTotal += g.Cells.Count; continue; }
                if (g.FullRowCount > 0)
                {
                    if (g.Orb == pet.Def.Element) rowCountMain += g.FullRowCount;
                    if (!string.IsNullOrEmpty(pet.SubElement) && g.Orb == pet.SubElement) rowCountSub += g.FullRowCount;
                }
            }

            var preview = EstimateLiveMultiplierPreview(groupsSoFar);
            int effCombo = Math.Max(runningCombo, preview.Combo);
            double leaderMult = preview.LeaderVerdict?.CombinedLeaderMult ?? 1.0;
            double baseTeamMult = (Statuses.Get("team", "teamDamageBuff")?.Value ?? 1.0) * TeamDamageMult * Statuses.TeamAtkDebuffMult();

            bool useLegacyLeaderMods = MainLeaderArchetype == null;
            double leaderComboMult = useLegacyLeaderMods && _leaderTurnMods.ComboStepThreshold > 0 && effCombo >= _leaderTurnMods.ComboStepThreshold
                ? _leaderTurnMods.ComboStepMult : 1.0;
            double surgeMult = Formulas.HighComboSurgeMultiplier(effCombo);

            double runDamageMult = 1.0;
            if (RunMods.LastStandMult > 1.0 && HeroHp <= HeroMaxHp * TowerRunModifiers.LastStandHpPct)
                runDamageMult *= RunMods.LastStandMult;
            if (Enemy != null)
            {
                double enemyHpPct = (double)Enemy.Hp / Math.Max(1, Enemy.MaxHp);
                if (RunMods.HunterMult > 1.0 && enemyHpPct > TowerRunModifiers.HunterHpPct)
                    runDamageMult *= RunMods.HunterMult;
                if (RunMods.ReaperMult > 1.0 && enemyHpPct < TowerRunModifiers.ReaperHpPct)
                    runDamageMult *= RunMods.ReaperMult;
            }
            if (RunMods.RevengePerStack > 0.0 && _revengeStacks > 0)
                runDamageMult *= 1.0 + RunMods.RevengePerStack * _revengeStacks;

            double comboMasterMult = RunMods.ComboMasterMult > 1.0 && effCombo >= TowerRunModifiers.ComboMasterThreshold
                ? RunMods.ComboMasterMult : 1.0;
            double heartFireMult = 1.0 + RunMods.HeartFirePerOrb * heartOrbsTotal;
            double totalRunMult = runDamageMult * comboMasterMult * heartFireMult * leaderComboMult * surgeMult * leaderMult;

            double shieldHoldScale = BossShieldMax >= 3 ? 0.58 : 0.72;
            double crystalShieldDmgScale = BossCrystalShields > 0
                ? shieldHoldScale
                : (_bossShieldExposedTurns > 0 ? 1.35 : 1.0);
            double traitAndKillerMult = Enemy != null
                ? ElementTraitDamageMult(pet.Def, defEl) * Formulas.KillerMult(pet.Def, defEl, _db)
                : 1.0;

            double estTotalDmg = 0.0;
            bool anyMatched = false;

            for (int i = 0; i < groupsSoFar.Count; i++)
            {
                var g = groupsSoFar[i];
                if (g.Orb == "heart" || g.Orb == "poison" || BannedElements.Contains(g.Orb)) continue;
                bool isMain = g.Orb == pet.Def.Element;
                bool isSub = !isMain && !string.IsNullOrEmpty(pet.SubElement) && g.Orb == pet.SubElement;
                if (!isMain && !isSub) continue;
                anyMatched = true;

                int atkForPass = isSub
                    ? Math.Max(1, (int)Math.Floor(pet.Atk * LeaderArchetypeEngine.SubElementStrikeRatio))
                    : pet.Atk;
                int counterRel = Enemy != null ? Formulas.CounterRelation(g.Orb, defEl, _db) : 0;
                double skinCounterMult = (counterRel > 0 && SkinMods.CounterBonusPct > 0.0) ? (1.0 + SkinMods.CounterBonusPct) : 1.0;
                double elLeaderMult = useLegacyLeaderMods && _leaderTurnMods.ElementMultElement == g.Orb ? _leaderTurnMods.ElementMultValue : 1.0;
                double bigMatchMult = useLegacyLeaderMods && _leaderTurnMods.BigMatchCount > 0 && g.Cells.Count >= _leaderTurnMods.BigMatchCount
                    ? _leaderTurnMods.BigMatchMult : 1.0;
                double elBuff = Statuses.ElementBuffMult(g.Orb)
                    * RunMods.ElementMultOf(g.Orb)
                    * SeasonService.ElementDamageMultiplier(g.Orb, IsTowerSeason, _seasonNowMs);
                double shapeDmgMult = Formulas.MatchShapeDamageMultiplier(g.Shape);
                double awkRowExtra = g.FullRowCount > 0 ? TeamAwakenings.RowBonusForElement(g.Orb) : 0.0;
                double rowMult = 1.0 + (isMain ? rowCountMain : rowCountSub) * Formulas.RowFullElementBonusPerRow + awkRowExtra;
                double enhancedMult = 1.0 + g.EnhancedCount * LeaderArchetypeEngine.EnhancedOrbBonusPerOrb;
                double thornClearMult = g.ThornCount > 0 ? (1.0 + g.ThornCount * 0.12) : 1.0;
                double baseDefIgnore = Formulas.MatchShapeDefIgnorePct(g.Shape);
                double effectiveEnemyDr = enemyDr * (1.0 - Formulas.MatchShapeEnemyDrIgnorePct(g.Shape));

                var (awkDmgMult, awkDefIgnore) = PetAwakeningEngine.EvaluatePersonalStrikeBonus(pet, g, effCombo);
                var (impDmgMult, impDefIgnore) = EndgameImprintService.EvaluatePersonalStrike(pet.Imprints, counterRel, effCombo);
                double petDef = effDef * Math.Max(0.0, 1.0 - Math.Min(0.88, baseDefIgnore + awkDefIgnore + impDefIgnore));

                double raw = Formulas.CalcDamage(new DamageInput
                {
                    Atk = atkForPass,
                    MatchCount = g.Cells.Count,
                    Combo = effCombo,
                    AttackerElement = g.Orb,
                    DefenderElement = defEl,
                    DefenderDef = petDef,
                    IsCrit = false,
                    CritDamage = pet.CritDamage,
                    BuffMult = baseTeamMult * elBuff * totalRunMult * elLeaderMult * bigMatchMult * skinCounterMult * shapeDmgMult * rowMult * enhancedMult * thornClearMult * crystalShieldDmgScale * awkDmgMult * impDmgMult,
                    ComboBonus = LeaderComboBonus,
                }, _db) * traitAndKillerMult;

                estTotalDmg += raw * (1.0 - effectiveEnemyDr) * Statuses.ElementAbsorbMult(g.Orb);
            }

            if (!anyMatched) return (0, 0.0);

            int estAtk = Math.Max(1, (int)Math.Floor(estTotalDmg));
            double effectiveMult = pet.Atk > 0 ? Formulas.Round3(estTotalDmg / pet.Atk) : 1.0;
            return (estAtk, effectiveMult);
        }

        /// <summary>估算当前连击下指定宠物槽位的实时滚涨倍率（供消珠阶段 PAD 级宠栏倍率递增展示）。</summary>
        public double EstimatePetRollingMultiplier(int petIndex, int runningCombo, int matchedGroupsForElement, double accumulatedShapeFactor)
        {
            if (petIndex < 0 || petIndex >= Team.Count || runningCombo <= 0 || matchedGroupsForElement <= 0) return 0.0;
            double comboMul = Formulas.ComboMultiplier(runningCombo, LeaderComboBonus, _db)
                * Formulas.HighComboSurgeMultiplier(runningCombo);
            double leaderStep = MainLeaderArchetype == null && _leaderTurnMods.ComboStepThreshold > 0 && runningCombo >= _leaderTurnMods.ComboStepThreshold
                ? _leaderTurnMods.ComboStepMult : 1.0;
            double mult = comboMul * leaderStep * Math.Max(1.0, accumulatedShapeFactor);
            return Formulas.Round3(mult);
        }

        public int ApplyHeal(int heal)
        {
            int before = HeroHp;
            HeroHp = Math.Min(HeroMaxHp, HeroHp + Math.Max(0, heal));
            return HeroHp - before;
        }

        /// <summary>毒珠反噬自伤（穿透护盾直扣血量，触发战损统计）。</summary>
        public (int damage, bool heroDead) ApplyPoisonSelfDamage(int poisonDmg)
        {
            int dmg = Math.Max(0, poisonDmg);
            if (dmg <= 0) return (0, HeroHp <= 0);
            HeroHp = Math.Max(0, HeroHp - dmg);
            TookDamage = true;
            return (dmg, HeroHp <= 0);
        }

        /// <summary>当期 UP 满配免费试玩关：开局全队技能 100% 满充能，首回合即可直接施展大招与 0.8s 战吼特写！</summary>
        public void PrechargeAllSkillsForTrial()
        {
            for (int i = 0; i < Team.Count; i++)
            {
                Team[i].Charge = Math.Max(Team[i].Charge, Team[i].ChargeMax);
            }
        }

        /// <summary>1-2 主动技能首秀教学：预充能指定灵宠（优先首抽新宠，兜底队长 0 号位）至 100%，让新客亲手放大招。</summary>
        public int PrechargePetSkillForTutorial(int preferredSlotIndex = 0)
        {
            if (Team.Count == 0) return -1;
            int idx = (preferredSlotIndex >= 0 && preferredSlotIndex < Team.Count) ? preferredSlotIndex : 0;
            Team[idx].Charge = Math.Max(Team[idx].Charge, Team[idx].ChargeMax);
            return idx;
        }

        public void PrechargeLeaderSkillForTutorial() => PrechargePetSkillForTutorial(0);

        public void RecordPetDamage(int petIndex, long damage, bool isSubElement = false, bool isSkill = false)
        {
            if (petIndex < 0 || petIndex >= Team.Count || damage <= 0) return;
            var u = Team[petIndex];
            u.TotalDamageDealt += damage;
            if (isSubElement) u.SubElementDamageDealt += damage;
            if (isSkill) u.SkillDamageDealt += damage;
            u.HitsCount++;
        }

        /// <summary>生成本局 5 宠 MVP 伤害拆解报告（按总伤害降序，自动标注 MVP 与各项占比）。</summary>
        public List<BattlePetDamageReport> BuildPetDamageReport()
        {
            var list = new List<BattlePetDamageReport>(Team.Count);
            long grandTotal = 0;
            for (int i = 0; i < Team.Count; i++) grandTotal += Math.Max(0, Team[i].TotalDamageDealt);

            for (int i = 0; i < Team.Count; i++)
            {
                var u = Team[i];
                int awkCnt = 0;
                if (u.Awakenings != null)
                {
                    for (int k = 0; k < u.Awakenings.Count; k++)
                        if (u.Awakenings[k].Unlocked) awkCnt++;
                }
                double share = grandTotal > 0 ? (double)Math.Max(0, u.TotalDamageDealt) / grandTotal : 0.0;
                list.Add(new BattlePetDamageReport
                {
                    PetIndex = i,
                    PetId = u.Def?.Id ?? "",
                    PetName = u.Def?.Name ?? "灵宠",
                    Element = u.Def?.Element ?? "metal",
                    Star = u.Star,
                    TotalDamage = Math.Max(0, u.TotalDamageDealt),
                    SubElementDamage = Math.Max(0, u.SubElementDamageDealt),
                    SkillDamage = Math.Max(0, u.SkillDamageDealt),
                    ActiveSkillCasts = u.ActiveSkillCasts,
                    AssistSkillCasts = u.AssistSkillCasts,
                    UnlockedAwakenings = awkCnt,
                    SharePct = share,
                });
            }

            list.Sort((a, b) =>
            {
                int cmp = b.TotalDamage.CompareTo(a.TotalDamage);
                return cmp != 0 ? cmp : a.PetIndex.CompareTo(b.PetIndex);
            });
            if (list.Count > 0 && list[0].TotalDamage > 0) list[0].IsMvp = true;
            return list;
        }

        /// <summary>多色追打流固定真伤追击（在全队常规攻击后触发，无视防御/减伤并直接终结 1 血不灭根性残血；多目标波次自动全体扫射！）。</summary>
        public bool ApplyAutoFollowUpTrueDamage(int trueDmg)
        {
            if (trueDmg <= 0 || AllEnemiesDead) return AllEnemiesDead;
            bool anyKilled = false;
            int hitCount = 0;
            for (int i = 0; i < Enemies.Count; i++)
            {
                if (Enemies[i].Hp <= 0) continue;
                Enemies[i].Hp = Math.Max(0, Enemies[i].Hp - trueDmg);
                hitCount++;
                if (Enemies[i].Hp <= 0) anyKilled = true;
            }
            if (hitCount > 0 && Team.Count > 0) RecordPetDamage(0, (long)trueDmg * hitCount);
            if (anyKilled && RunMods.KillHealPct > 0.0)
            {
                ApplyHeal((int)Math.Floor(HeroMaxHp * RunMods.KillHealPct));
            }
            AutoRetargetIfNeeded();
            return AllEnemiesDead;
        }

        public bool ApplyPetAttack(int damage)
        {
            ApplyPetAttackWithTargets(damage, isMassAttack: false);
            return AllEnemiesDead;
        }

        /// <summary>
        /// 统一支持单体锁敌集火（3~4 消）与 5+消/横排/十字/九宫全体群攻（同时扫射全部存活敌怪）！
        /// 返回本次出招实际命中的全部敌怪索引、伤害与击杀状态。
        /// </summary>
        public List<EnemyHitOutcome> ApplyPetAttackWithTargets(int damage, bool isMassAttack, int petIndex = -1, bool isSubElement = false)
        {
            var hits = new List<EnemyHitOutcome>();
            if (AllEnemiesDead || damage <= 0) return hits;

            if (isMassAttack && Enemies.Count > 1)
            {
                bool anyKilled = false;
                for (int i = 0; i < Enemies.Count; i++)
                {
                    if (Enemies[i].Hp <= 0) continue;
                    bool killed = DamageEnemyAt(i, damage);
                    hits.Add(new EnemyHitOutcome(i, damage, killed));
                    if (killed) anyKilled = true;
                }
                if (petIndex >= 0 && hits.Count > 0) RecordPetDamage(petIndex, (long)damage * hits.Count, isSubElement: isSubElement);
                if (anyKilled && RunMods.KillHealPct > 0.0)
                {
                    ApplyHeal((int)Math.Floor(HeroMaxHp * RunMods.KillHealPct));
                }
                AutoRetargetIfNeeded();
                return hits;
            }

            AutoRetargetIfNeeded();
            int idx = TargetEnemyIndex;
            if (idx >= 0 && idx < Enemies.Count && Enemies[idx].Hp > 0)
            {
                bool killed = DamageEnemyAt(idx, damage);
                hits.Add(new EnemyHitOutcome(idx, damage, killed));
                if (petIndex >= 0) RecordPetDamage(petIndex, damage, isSubElement: isSubElement);
                if (killed && RunMods.KillHealPct > 0.0)
                {
                    ApplyHeal((int)Math.Floor(HeroMaxHp * RunMods.KillHealPct));
                }
                AutoRetargetIfNeeded();
            }
            return hits;
        }

        /// <summary>1-1 第 1 笔教学防天降意外秒杀锁血底线（>0 时单回合最多打至此血量，保证第 2 笔 4 连核爆必然上演）。</summary>
        public int TutorialEnemyHpFloor { get; set; }

        public bool DamageEnemyAt(int enemyIndex, int amount)
        {
            if (enemyIndex < 0 || enemyIndex >= Enemies.Count) return false;
            var target = Enemies[enemyIndex];
            if (target.Hp <= 0) return true;
            int next = target.Hp - amount;

            if (TutorialEnemyHpFloor > 0 && ReferenceEquals(target, Enemy) && next < TutorialEnemyHpFloor)
            {
                target.Hp = Math.Min(target.Hp, TutorialEnemyHpFloor);
                return false;
            }

            // Milestone 8: 首领 50% 超根性锁血二阶段（首次压至 50% 血线时锁血破盾并展开 2 层晶盾）
            if (BossSuperResolveArmed && ReferenceEquals(target, Enemy) && target.MaxHp >= 20)
            {
                int lockHp = Math.Max(1, (int)Math.Ceiling(target.MaxHp * 0.50));
                if (target.Hp > lockHp && next <= lockHp)
                {
                    target.Hp = lockHp;
                    BossSuperResolveArmed = false;
                    BossPhase2Triggered = true;
                    BossPhase2JustTriggered = true;
                    bool isEndgameBoss = (!IsTowerSeason && Stage.EffectiveChapter >= 17)
                        || (DemonDescentService.IsDescentStageId(Stage.Id) && Stage.Index >= 3)
                        || (IsTowerSeason && Stage.Index >= 60);
                    int phaseShields = isEndgameBoss ? 3 : 2;
                    BossCrystalShields = phaseShields;
                    BossShieldMax = phaseShields;
                    // 绝狱魔神降临（Tier 2）50% 超根性二阶段追加 2 回合伤害吸收，全面检验【破除吸收】或控伤破局！
                    if (DemonDescentService.IsDescentStageId(Stage.Id) && Stage.Index >= 2)
                    {
                        int absThresh = Math.Max(1, (int)Math.Floor(target.MaxHp * 0.18));
                        Statuses.Add(new StatusInstance
                        {
                            Id = "enemy_damageAbsorb",
                            Kind = "damageAbsorb",
                            Owner = "enemy",
                            Value = absThresh,
                            TurnsLeft = 2,
                            SourceSkillId = "boss_phase2_damage_absorb",
                            Stack = "replace",
                        });
                    }
                    return false;
                }
            }

            if (next <= 0 && ReferenceEquals(target, Enemy) && Statuses.ConsumeUndying())
            {
                target.Hp = 1;
                UndyingTriggered = true;
                return false;
            }
            target.Hp = Math.Max(0, next);
            return target.Hp <= 0;
        }

        /// <summary>拖拽经过荆棘灵珠时扣除 4% 最大血量（保底留 1 血绝不拖拽暴毙）。</summary>
        public int ApplyThornDragDamage()
        {
            if (HeroHp <= 1) return 0;
            int dmg = Math.Max(1, (int)Math.Floor(HeroMaxHp * 0.04));
            int actual = Math.Min(HeroHp - 1, dmg);
            HeroHp -= actual;
            if (actual > 0) TookDamage = true;
            return actual;
        }

        /// <summary>供实机巡检与测试强制展示首领 50% 锁血或晶盾态。</summary>
        public void ConfigureBossPhasePreviewForAudit(bool armedLock, int crystalShields)
        {
            BossSuperResolveArmed = armedLock;
            BossPhase2Triggered = !armedLock && crystalShields > 0;
            BossCrystalShields = Math.Max(0, crystalShields);
            BossShieldMax = Math.Max(2, BossCrystalShields);
        }

        /// <summary>依据当前敌方机制、盘面机关与双队长流派生成 AI 灵师最优路径推演权重。</summary>
        public BoardRouteSolveOptions BuildRouteSolveOptions(BoardModel board)
        {
            var gates = Statuses.GetGateSnapshot();
            string counterEl = Enemy?.Def != null ? _db.CounterElementOf(Enemy.Def.Element) : null;
            int needRainbow = gates.ElementNeed;
            if (MainLeaderArchetype?.Kind == LeaderArchetypeKind.RainbowChase || CoLeaderArchetype?.Kind == LeaderArchetypeKind.RainbowChase)
            {
                needRainbow = Math.Max(needRainbow, 3);
            }
            bool needCross = (board != null && (board.HasShrouded() || board.HasCloud()))
                || MainLeaderArchetype?.Kind == LeaderArchetypeKind.HeartBastion
                || MainLeaderArchetype?.Kind == LeaderArchetypeKind.ShapeMaster;
            bool needL = board != null && (board.HasLocked() || board.HasCloud());
            return new BoardRouteSolveOptions
            {
                MaxSteps = (board != null && board.Cols >= 7) ? 9 : 10,
                BeamWidth = 28,
                NeedVdp3x3 = gates.VoidThreshold > 0,
                NeedLShape = needL,
                NeedCross5 = needCross,
                NeedRainbowElements = needRainbow,
                PreferredElement = counterEl,
                ActiveTeamElements = TeamElementSet,
            };
        }

        /// <summary>伤害吸收盾触发：超阈值单次伤害转化为 Boss 回复血量。</summary>
        public int ApplyDamageAbsorbHeal(int healAmount)
        {
            AutoRetargetIfNeeded();
            if (Enemy == null || Enemy.Hp <= 0 || healAmount <= 0) return 0;
            int before = Enemy.Hp;
            Enemy.Hp = Math.Min(Enemy.MaxHp, Enemy.Hp + healAmount);
            return Enemy.Hp - before;
        }

        public bool DamageEnemy(int amount)
        {
            AutoRetargetIfNeeded();
            bool killed = DamageEnemyAt(TargetEnemyIndex, amount);
            if (killed) AutoRetargetIfNeeded();
            return AllEnemiesDead;
        }

        public (int damage, int absorbed, bool heroDead) ApplyEnemyDamage(int raw)
        {
            double waveSkinRed = (_waveFirstHitPending && SkinMods.HasPerk("temple_guard")) ? 0.06 : 0.0;
            _waveFirstHitPending = false;
            double totalCap = Math.Max(0.0, Math.Min(0.85, _db.Root.Combat.DamageReductionCap));
            double teamDr = Math.Max(0.0, Math.Min(totalCap, TeamDamageReduction + waveSkinRed));
            double crossDr = Math.Max(0.0, Math.Min(0.40, Statuses.CrossGuardReduction()));
            double leaderDr = Math.Max(0.0, Math.Min(0.30, Statuses.LeaderGuardReduction()));
            // 三层减伤（被动全队减伤 × 心十字铁壁 × 双队长护体）乘算后统一受全局减伤上限（45%）封顶，杜绝叠满减伤把 Boss 压成 0 伤刮痧
            double combinedKeep = (1.0 - teamDr) * (1.0 - crossDr) * (1.0 - leaderDr);
            double effectiveDr = Math.Min(totalCap, 1.0 - combinedKeep);
            int reduced = Math.Max(0, (int)Math.Floor(raw * (1.0 - effectiveDr)));
            int absorbed = Statuses.ConsumeShield(reduced);
            int damage = reduced - absorbed;
            HeroHp = Math.Max(0, HeroHp - damage);
            if (damage > 0) TookDamage = true;
            if (RunMods.RevengePerStack > 0.0 && reduced > 0)
            {
                _revengeStacks = Math.Min(TowerRunModifiers.RevengeMaxStack, _revengeStacks + 1);
            }
            return (damage, absorbed, HeroHp <= 0);
        }

        public (int damage, int absorbed, bool heroDead)? ApplyCounterStrike(int hits)
        {
            double mult = Statuses.CounterStrikeMult();
            if (mult <= 0.0 || hits <= 0) return null;
            return ApplyEnemyDamage((int)Math.Floor(Enemy.Atk * mult * hits));
        }

        public bool HasNextWave() => WaveIndex + 1 < TotalWaves;

        public EnemyUnit NextWave()
        {
            WaveIndex++;
            _waveFirstHitPending = true;
            Statuses.ClearOwner("enemy");
            SpawnWaveSquad(WaveIndex);
            ApplyCompPenaltyToEnemy();
            return Enemy;
        }

        /// <summary>
        /// 解析当前波次的首领开场先制机关（仅第 3 章起首领关 / 通天塔首领层的终极首领波生效，不干扰第 1~2 章新手期）：
        /// 每个先制机关严格对应一套可破局的 PAD 形状或双队长流派，将首领战升级为高爽感解谜博弈！
        /// </summary>
        public BossPreemptiveSpec ResolveWaveBossPreemptive()
        {
            if (Enemy?.Def == null) return null;
            bool isBossWave = WaveIndex == TotalWaves - 1
                && (Stage.IsBoss || string.Equals(Enemy.Def.DisplayTier, "boss", StringComparison.OrdinalIgnoreCase));
            if (!isBossWave) return null;

            var descentPre = DemonDescentService.ResolveDescentBossPreemptive(Stage.Id);
            if (descentPre != null) return descentPre;

            if (!IsTowerSeason && Stage.EffectiveChapter < 3) return null;

            // 第 17~24 章「天元八域」首领专属双机制先制机关：将主线终局升级为高策略解谜博弈
            if (!IsTowerSeason && Stage.EffectiveChapter >= 17)
            {
                switch (Enemy.Def.Element)
                {
                    case "metal":
                        return new BossPreemptiveSpec
                        {
                            Title = "天元剑域",
                            GrantUndying = true,
                            SealCount = 2,
                            PoisonCount = 2,
                            CounterTip = "天元剑域：L字破封 + 五行追打直斩 1 血不灭！",
                        };
                    case "wood":
                        return new BossPreemptiveSpec
                        {
                            Title = "天元迷阵",
                            ShroudCount = 3,
                            SealCount = 2,
                            CounterTip = "天元迷阵：十字一键驱散暗幕，L字消破除封珠！",
                        };
                    case "water":
                        return new BossPreemptiveSpec
                        {
                            Title = "星渊轮封",
                            RouletteCount = 2,
                            SealCount = 2,
                            CounterTip = "星渊轮封：L字破封再借轮盘变色冲高连，破吸收斩杀！",
                        };
                    case "fire":
                        return new BossPreemptiveSpec
                        {
                            Title = "天元炼狱",
                            SealCount = 3,
                            GrantUndying = true,
                            PoisonCount = 2,
                            CounterTip = "天元炼狱：L字破封 + 五行追打破不灭，及时清毒稳血线！",
                        };
                    default: // earth
                        return new BossPreemptiveSpec
                        {
                            Title = "坤元圣壁",
                            SealCount = 2,
                            ShroudCount = 2,
                            CounterTip = "坤元圣壁：十字破暗 + 3×3 九宫格贯通强拆圣岳重甲！",
                        };
                }
            }

            switch (Enemy.Def.Element)
            {
                case "wood":
                    return new BossPreemptiveSpec
                    {
                        Title = "幽暗结界",
                        ShroudCount = 2,
                        CounterTip = "十字消可一键驱散全盘暗黑！",
                    };
                case "fire":
                    return new BossPreemptiveSpec
                    {
                        Title = "炎锁封阵",
                        SealCount = 2,
                        CounterTip = "L字消可额外破除 2 颗封印！",
                    };
                case "water":
                    return new BossPreemptiveSpec
                    {
                        Title = "沧澜轮转",
                        RouletteCount = 1,
                        CounterTip = "借轮盘变色抓准时机凑高连！",
                    };
                case "metal":
                    return new BossPreemptiveSpec
                    {
                        Title = "金身不灭",
                        GrantUndying = true,
                        PoisonCount = 2,
                        CounterTip = "五行追打可直斩 1 血不灭根性！",
                    };
                default: // earth / fallback
                    return new BossPreemptiveSpec
                    {
                        Title = "岩盾绝壁",
                        SealCount = 1,
                        ShroudCount = 1,
                        CounterTip = "L字破封 + 十字破暗双管齐下！",
                    };
            }
        }

        public void ApplyBossPreemptiveStatus(BossPreemptiveSpec spec)
        {
            if (spec == null) return;
            if (spec.GrantUndying)
            {
                Statuses.Add(new StatusInstance
                {
                    Id = "enemy_undying",
                    Kind = "undying",
                    Owner = "enemy",
                    Value = 0.5,
                    SourceSkillId = "boss_preemptive_undying",
                    Stack = "ignoreIfPresent",
                });
                SyncEnemyStatusMirrors();
            }
        }

        /// <summary>基于当前敌方状态、多怪阵列与先制机制生成简明中文「破局攻略」（供敌情侦察弹窗直读）。</summary>
        public List<string> BuildTacticalCounterTips()
        {
            var tips = new List<string>(4);
            var gates = Statuses.GetGateSnapshot();
            if (BossSuperResolveArmed || BossCrystalShields > 0)
            {
                tips.Add(BossCrystalShields > 0
                    ? $"晶盾护体（剩{BossCrystalShields}层）：5+连或阵形消击碎晶盾，碎盾后享 +35% 易伤！"
                    : "50%锁血二阶段：压至半血触发碎盾狂暴并生成晶盾，留好高连爆发破盾！");
            }
            if (Statuses.UndyingThreshold() > 0)
            {
                tips.Add("不灭根性：用【五行追打】主/副队长固定真伤直斩 1 血残血！");
            }
            if (gates.VoidThreshold > 0)
            {
                tips.Add("伤害无效：凑 3×3 九宫格消除或开【贯通无效】技能直接破盾！");
            }
            if (Statuses.DamageAbsorbThreshold() > 0)
            {
                tips.Add($"伤害吸收：单击超 {Statuses.DamageAbsorbThreshold()} 将反哺回血，用【破除吸收】技能直接击穿！");
            }
            if (gates.ElementNeed > 0)
            {
                tips.Add($"五行阵盾：首消凑齐 {gates.ElementNeed} 种上阵属性即可破盾！");
            }
            if (gates.ComboNeed > 0)
            {
                tips.Add($"连锁盾：首消达 {gates.ComboNeed} 连击即可击穿减伤！");
            }
            if (IsMultiEnemyWave)
            {
                bool hasHealer = Enemies.Exists(e => e.Hp > 0 && e.RoleTag == "愈灵");
                tips.Add(hasHealer
                    ? "多怪阵列：点击【愈灵】或【急袭】切换锁敌集火，5+消触发群体齐射！"
                    : "多怪阵列：点击目标切换单体锁敌，5+消或横排触发群体齐射！");
            }
            var pre = ResolveWaveBossPreemptive();
            if (pre != null && !string.IsNullOrEmpty(pre.CounterTip) && tips.Count < 3)
            {
                tips.Add($"首领先制【{pre.Title}】：{pre.CounterTip}");
            }
            return tips;
        }

        public void BeginEnemyTurn() => State = BattleState.EnemyTurn;
        public void BeginPlayerTurn() => State = BattleState.PlayerTurn;

        public bool CanCastSkill(int petIndex)
        {
            if (petIndex < 0 || petIndex >= Team.Count) return false;
            var pet = Team[petIndex];
            return State == BattleState.PlayerTurn
                && pet.Charge >= pet.ChargeMax
                && Statuses.SealedPetIndex() != petIndex;
        }

        public SkillResult CastSkill(int petIndex)
        {
            if (!CanCastSkill(petIndex)) throw new InvalidOperationException($"技能未就绪: petIndex={petIndex}");
            var pet = Team[petIndex];
            bool castAssist = pet.IsAssistSkillReady;
            var activeSkill = castAssist ? pet.AssistBonus.AssistSkill : pet.Skill;
            pet.Charge = 0;
            var caster = new SkillCaster
            {
                Kind = "pet",
                Atk = pet.Atk,
                Element = castAssist ? pet.AssistBonus.AssistDef.Element : pet.Def.Element,
                PetIndex = petIndex,
                PetDef = castAssist ? pet.AssistBonus.AssistDef : pet.Def,
                CritRate = pet.CritRate,
                CritDamage = pet.CritDamage,
            };
            var result = SkillEngine.RunSkill(activeSkill, caster, BuildRuntimeContext(), _db);
            if (result == null) throw new InvalidOperationException($"技能未触发: {activeSkill.Id}");
            result.IsAssistSkillCast = castAssist;
            ApplySkillResult(result);
            int dmg = 0;
            for (int i = 0; i < result.DamageEvents.Count; i++)
                if (result.DamageEvents[i].Target == "enemy") dmg += result.DamageEvents[i].Amount;
            int heal = 0;
            for (int i = 0; i < result.HealEvents.Count; i++)
                if (result.HealEvents[i].Target == "team") heal += result.HealEvents[i].Amount;
            result.TotalDamage = dmg;
            result.TotalHeal = heal;
            result.EnemyDead = AllEnemiesDead;
            if (castAssist) pet.AssistSkillCasts++;
            else pet.ActiveSkillCasts++;
            if (dmg > 0) RecordPetDamage(petIndex, dmg, isSkill: true);
            return result;
        }

        public EnemyActResult EnemyAct()
        {
            if (_bossShieldExposedTurns > 0) _bossShieldExposedTurns--;
            AutoRetargetIfNeeded();
            bool stunnedBefore = Statuses.IsStunned("enemy");
            var res = RunEnemyTurnAction();
            if (stunnedBefore && res.Action == "idle") res.StunnedSkip = true;

            // 多目标波次：其余存活护卫/急袭/愈灵小怪同步递减倒计时，归零时依次协同突袭或群体治疗！
            if (Enemies.Count > 1 && !res.HeroDead && HeroHp > 0 && !stunnedBefore)
            {
                for (int i = 0; i < Enemies.Count; i++)
                {
                    var unit = Enemies[i];
                    if (unit.Hp <= 0 || ReferenceEquals(unit, Enemy)) continue;
                    unit.AttackCountdown--;
                    if (unit.AttackCountdown <= 0)
                    {
                        unit.AttackCountdown = Math.Max(2, unit.AttackInterval);
                        if (res.SquadStrikes == null) res.SquadStrikes = new List<SquadEnemyStrike>();

                        if (unit.RoleTag == "愈灵")
                        {
                            int totalHealed = HealAliveEnemySquad(0.12);
                            res.SquadStrikes.Add(new SquadEnemyStrike
                            {
                                EnemyIndex = i,
                                Element = "wood",
                                ActionKind = "squadHeal",
                                HealedAmount = totalHealed,
                            });
                            continue;
                        }

                        int rawFlank = Math.Max(1, (int)Math.Floor(unit.Atk * 0.80));
                        var hit = ApplyEnemyDamage(rawFlank);
                        res.SquadStrikes.Add(new SquadEnemyStrike
                        {
                            EnemyIndex = i,
                            Element = unit.Def.Element,
                            ActionKind = "attack",
                            Damage = hit.damage,
                            Absorbed = hit.absorbed,
                            HeroDead = hit.heroDead,
                        });
                        if (hit.heroDead)
                        {
                            res.HeroDead = true;
                            break;
                        }
                    }
                }
            }

            var ticks = Statuses.TickTurnEnd();
            for (int i = 0; i < ticks.Count; i++)
            {
                if (ticks[i].Owner == "enemy") DamageEnemy(ticks[i].Amount);
                else
                {
                    HeroHp = Math.Max(0, HeroHp - ticks[i].Amount);
                    if (ticks[i].Amount > 0) TookDamage = true;
                }
            }
            if (ticks.Count > 0) res.DotTicks = ticks;
            SyncEnemyStatusMirrors();
            if (HeroHp <= 0) res.HeroDead = true;
            return res;
        }

        public int DefeatExpRefund()
        {
            var drops = Formulas.StageDrops(Stage.DropTableId, Stage.EffectiveChapter, 1, Stage.Type, _db);
            return (int)Math.Floor(drops.Exp * _db.Root.Economy.Defeat.ExpRefundPct);
        }

        public BattleResultData Finish(bool win)
        {
            State = win ? BattleState.Victory : BattleState.Defeat;
            if (!win)
            {
                return new BattleResultData { Win = false, TurnsUsed = TurnsUsed, NoDamage = !TookDamage };
            }
            int stars = Formulas.StarsFromTurns(TurnsUsed, Stage.StarTurnLimit);
            int coins = Formulas.StageCoinReward(Stage.EffectiveChapter, stars, Stage.Type, _db);
            var drops = Formulas.StageDrops(Stage.DropTableId, Stage.EffectiveChapter, stars, Stage.Type, _db);
            var bossDrops = new List<string>();
            var seen = new HashSet<string>();
            for (int i = 0; i < Stage.Waves.Count; i++)
            {
                string id = Stage.Waves[i].BossDropPetId;
                if (!string.IsNullOrEmpty(id) && seen.Add(id)) bossDrops.Add(id);
            }
            return new BattleResultData
            {
                Win = true,
                Stars = stars,
                Coins = coins,
                Exp = drops.Exp,
                Universal = drops.Universal,
                TurnsUsed = TurnsUsed,
                NoDamage = !TookDamage,
                BossDropPets = bossDrops,
            };
        }

        private EnemyActResult RunEnemyTurnAction()
        {
            if (Enemy.Hp <= 0) return new EnemyActResult();

            // 1. Boss 转阶段
            var phases = Enemy.Def.Phases;
            if (phases != null && Enemy.PhaseIndex < phases.Count)
            {
                var nextPhase = phases[Enemy.PhaseIndex];
                if (Enemy.Hp <= Enemy.MaxHp * nextPhase.HpThreshold)
                {
                    Enemy.PhaseIndex++;
                    if (nextPhase.AtkMult.HasValue) Enemy.Atk = (int)Math.Floor(Enemy.BaseAtk * nextPhase.AtkMult.Value);
                    if (nextPhase.AttackInterval.HasValue) Enemy.AttackInterval = nextPhase.AttackInterval.Value;
                    if (nextPhase.AddSkillIds != null)
                    {
                        for (int i = 0; i < nextPhase.AddSkillIds.Count; i++)
                        {
                            string sid = nextPhase.AddSkillIds[i];
                            if (!Enemy.SkillIds.Contains(sid))
                            {
                                Enemy.SkillIds.Add(sid);
                                Enemy.SkillCds.Add(0);
                            }
                        }
                    }
                    Enemy.Charging = null;
                    var phaseRes = new EnemyActResult { Action = "phaseShift", PhaseLabel = nextPhase.Label };
                    if (!string.IsNullOrEmpty(nextPhase.OnEnterSkillId))
                    {
                        var sk = SkillEngine.SkillForEnemy(nextPhase.OnEnterSkillId, _db);
                        var fired = SkillEngine.RunSkill(sk, MakeEnemyCaster(), BuildRuntimeContext(), _db);
                        if (fired != null)
                        {
                            var heroHit = fired.DamageEvents.Find(e => e.Target == "hero");
                            if (heroHit != null)
                            {
                                var hit = ApplyEnemyDamage(heroHit.Amount);
                                phaseRes.Damage = hit.damage;
                                phaseRes.Absorbed = hit.absorbed;
                                phaseRes.HeroDead = hit.heroDead;
                                // 其余非伤害效果照常结算
                                fired.DamageEvents.RemoveAll(e => e.Target == "hero");
                            }
                            ApplySkillResult(fired);
                            phaseRes.SkillName = sk.Name;
                        }
                    }
                    if (phaseRes.Damage == 0 && phaseRes.Absorbed == 0)
                    {
                        var shock = ApplyEnemyDamage(Math.Max(1, (int)Math.Floor(Enemy.Atk * 0.85)));
                        phaseRes.Damage = shock.damage;
                        phaseRes.Absorbed = shock.absorbed;
                        phaseRes.HeroDead = shock.heroDead;
                    }
                    return phaseRes;
                }
            }

            // 2. 眩晕跳过
            if (Statuses.IsStunned("enemy")) return new EnemyActResult();

            // 3. 蓄力释放
            if (Enemy.Charging != null)
            {
                var ch = Enemy.Charging;
                Enemy.Charging = null;
                Enemy.AttackCountdown = Enemy.AttackInterval;
                var sk = SkillEngine.SkillForEnemy(ch.SkillId, _db);
                var sr = SkillEngine.RunChargedAttack(sk, MakeEnemyCaster(), ch.Mult, ch.ReleaseVfx);
                int raw = sr.DamageEvents.Count > 0 ? sr.DamageEvents[0].Amount : 0;
                var hit = ApplyEnemyDamage(raw);
                return new EnemyActResult
                {
                    Action = "chargedAttack", Damage = hit.damage, Absorbed = hit.absorbed, HeroDead = hit.heroDead,
                    SkillName = sk?.Name,
                };
            }

            // 4. 技能冷却与轮转
            for (int i = 0; i < Enemy.SkillCds.Count; i++)
                if (Enemy.SkillCds[i] > 0) Enemy.SkillCds[i]--;

            int n = Enemy.SkillIds.Count;
            for (int k = 0; k < n; k++)
            {
                int idx = (Enemy.SkillRotation + k) % n;
                if (Enemy.SkillCds[idx] > 0) continue;
                var sk = SkillEngine.SkillForEnemy(Enemy.SkillIds[idx], _db);
                var sr = SkillEngine.RunSkill(sk, MakeEnemyCaster(), BuildRuntimeContext(), _db);
                if (sr == null) continue;
                Enemy.SkillCds[idx] = sk.Cd;
                Enemy.SkillRotation = (idx + 1) % n;

                bool wasted = Enemy.DmgReduction > 0 && sr.StatusEvents.Exists(e => e.Status == "enemyDamageReduction" && e.Stack == "ignoreIfPresent");
                if (wasted) return StrikeBasic();
                return MapEnemySkillResult(sr);
            }

            return StrikeBasic();
        }

        /// <summary>预测敌方某技能当前回合是否真正满足触发条件（用于 HUD 准确倒计时，不改状态）。</summary>
        public bool CanEnemySkillFire(string skillId)
        {
            if (Enemy == null || string.IsNullOrEmpty(skillId)) return false;
            var sk = SkillEngine.SkillForEnemy(skillId, _db);
            if (sk == null) return false;
            var sr = SkillEngine.RunSkill(sk, MakeEnemyCaster(), BuildRuntimeContext(), _db);
            if (sr == null) return false;
            if (Enemy.DmgReduction > 0 && sr.StatusEvents.Exists(e => e.Status == "enemyDamageReduction" && e.Stack == "ignoreIfPresent"))
                return false;
            return true;
        }

        /// <summary>预测敌方下一个可释放技能名称及倒计时（0 表示下回合立刻释放）。</summary>
        public (string name, int turns)? NextSkillCountdown()
        {
            if (Enemy == null || Enemy.SkillIds == null || Enemy.SkillIds.Count == 0 || Enemy.SkillCds == null)
                return null;
            int n = Enemy.SkillIds.Count;
            int bestTurns = int.MaxValue;
            string bestName = null;
            for (int k = 0; k < n; k++)
            {
                int idx = (Enemy.SkillRotation + k) % n;
                if (idx >= Enemy.SkillCds.Count) continue;
                string sid = Enemy.SkillIds[idx];
                if (!CanEnemySkillFire(sid)) continue;
                int cd = Math.Max(0, Enemy.SkillCds[idx] - 1);
                if (cd < bestTurns)
                {
                    bestTurns = cd;
                    bestName = SkillEngine.SkillForEnemy(sid, _db)?.Name ?? sid;
                }
            }
            if (bestName == null) return null;
            return (bestName, bestTurns);
        }

        /// <summary>GM 快捷跳过当前波次（仅 DevTools / Editor 允许入口调用）。</summary>
        public void ForceKillCurrentEnemyForGm()
        {
            Statuses.Remove("enemy", "undying");
            for (int i = 0; i < Enemies.Count; i++) Enemies[i].Hp = 0;
            if (Enemy != null) Enemy.Hp = 0;
        }

        private int HealAliveEnemySquad(double pctOfMaxHp)
        {
            int total = 0;
            for (int i = 0; i < Enemies.Count; i++)
            {
                var u = Enemies[i];
                if (u.Hp <= 0) continue;
                int amt = Math.Max(1, (int)Math.Floor(u.MaxHp * pctOfMaxHp));
                int before = u.Hp;
                u.Hp = Math.Min(u.MaxHp, u.Hp + amt);
                total += u.Hp - before;
            }
            return total;
        }

        private EnemyActResult StrikeBasic()
        {
            Enemy.AttackCountdown--;
            if (Enemy.AttackCountdown > 0) return new EnemyActResult();
            Enemy.AttackCountdown = Enemy.AttackInterval;
            if (Enemy.RoleTag == "愈灵" && AliveEnemyCount > 1)
            {
                int totalHealed = HealAliveEnemySquad(0.12);
                return new EnemyActResult { Action = "heal", SkillName = "灵愈守护", Healed = totalHealed };
            }
            var hit = ApplyEnemyDamage(Enemy.Atk);
            return new EnemyActResult { Action = "attack", Damage = hit.damage, Absorbed = hit.absorbed, HeroDead = hit.heroDead };
        }

        private EnemyActResult FollowUpBasicAttack(EnemyActResult baseRes, double atkScale = 1.0)
        {
            Enemy.AttackCountdown--;
            if (Enemy.AttackCountdown > 0) return baseRes;
            Enemy.AttackCountdown = Enemy.AttackInterval;
            int rawAtk = Math.Max(1, (int)Math.Floor(Enemy.Atk * atkScale));
            var hit = ApplyEnemyDamage(rawAtk);
            baseRes.Damage = hit.damage;
            baseRes.Absorbed = hit.absorbed;
            baseRes.HeroDead = hit.heroDead;
            return baseRes;
        }

        private EnemyActResult MapEnemySkillResult(SkillResult sr)
        {
            var heroHit = sr.DamageEvents.Find(e => e.Target == "hero");
            if (heroHit != null)
            {
                var hit = ApplyEnemyDamage(heroHit.Amount);
                return new EnemyActResult
                {
                    Action = sr.Action == "chargedAttack" ? "chargedAttack" : "attack",
                    Damage = hit.damage, Absorbed = hit.absorbed, HeroDead = hit.heroDead, SkillName = sr.Skill.Name,
                };
            }

            ApplySkillResult(sr);
            var res = new EnemyActResult { Action = sr.Action, SkillName = sr.Skill.Name };

            var heal = sr.HealEvents.Find(e => e.Target == "enemy");
            if (heal != null) { res.Action = "heal"; res.Healed = heal.Amount; return FollowUpBasicAttack(res, 1.0); }

            // 仅「蓄力」蓄势不打（下回合释放 2× 重击）；其余所有机制/干扰/狂暴技能均连携普攻，彻底杜绝怪放技能送 0 伤白嫖回合
            if (sr.StatusEvents.Exists(e => e.Status == "charge")) { res.Action = "charge"; return res; }
            var poisonEv = sr.StatusEvents.Find(e => e.Status == "dot" && e.Target == "team");
            if (poisonEv != null)
            {
                res.Action = "poison";
                res.Value = poisonEv.Value;
                res.Turns = poisonEv.Turns ?? 0;
                return FollowUpBasicAttack(res, 0.78);
            }
            if (sr.StatusEvents.Exists(e => e.Status == "enemyDamageReduction")) { res.Action = "shield"; return FollowUpBasicAttack(res, 1.0); }

            var sealRand = sr.BoardRequests.Find(b => b.Type == "sealRandom");
            if (sealRand != null) { res.Action = "sealOrbs"; res.BoardSealCount = sealRand.Count; return FollowUpBasicAttack(res, 0.78); }

            var sealEl = sr.BoardRequests.Find(b => b.Type == "sealElement");
            if (sealEl != null) { res.Action = "counterSeal"; res.SealedOrb = sealEl.Element; return FollowUpBasicAttack(res, 0.78); }

            var skillSeal = sr.StatusEvents.Find(e => e.Status == "skillSeal");
            if (skillSeal != null) { res.Action = "skillSeal"; res.SealedPetIndex = (int)skillSeal.Value; res.Turns = skillSeal.Turns ?? 0; return FollowUpBasicAttack(res, 0.78); }

            var primaryStatus = sr.StatusEvents.Find(e =>
                e.Status == "timeSqueeze" || e.Status == "healBlock" || e.Status == "atkDebuff"
                || e.Status == "elementAbsorb" || e.Status == "counterStrike" || e.Status == "resolve"
                || e.Status == "elementGate" || e.Status == "comboGate" || e.Status == "damageVoid"
                || e.Status == "damageAbsorb" || e.Status == "undying");
            if (primaryStatus != null)
            {
                res.Action = primaryStatus.Status;
                res.Value = primaryStatus.Value;
                res.Turns = primaryStatus.Turns ?? 0;
                res.AbsorbElement = primaryStatus.Element;
            }

            bool selfPosture = sr.StatusEvents.Exists(e =>
                e.Status == "resolve" || e.Status == "elementGate" || e.Status == "comboGate"
                || e.Status == "damageVoid" || e.Status == "damageAbsorb" || e.Status == "undying"
                || e.Status == "elementAbsorb" || e.Status == "counterStrike");
            return FollowUpBasicAttack(res, selfPosture ? 1.0 : 0.78);
        }

        private void ApplySkillResult(SkillResult result)
        {
            for (int i = 0; i < result.DamageEvents.Count; i++)
            {
                var e = result.DamageEvents[i];
                if (e.Target == "enemy") DamageEnemy(e.Amount);
                else ApplyEnemyDamage(e.Amount);
            }
            for (int i = 0; i < result.HealEvents.Count; i++)
            {
                var e = result.HealEvents[i];
                if (e.Target == "team") ApplyHeal(e.Amount);
                else Enemy.Hp = Math.Min(Enemy.MaxHp, Enemy.Hp + e.Amount);
            }
            for (int i = 0; i < result.StatusEvents.Count; i++)
            {
                var e = result.StatusEvents[i];
                if (e.Status == "charge")
                {
                    Enemy.Charging = new EnemyChargeState { Mult = e.Value, SkillId = result.Skill.Id, ReleaseVfx = e.Vfx };
                    continue;
                }
                if (e.Status == "enrage") Enemy.Atk = (int)Math.Floor(Enemy.Atk * e.Value);
                string owner = (e.Status == "enemyDamageReduction" || e.Status == "stun" || e.Status == "enemyDefenseBreak" || e.Status == "enrage")
                    ? "enemy"
                    : e.Target;
                Statuses.Add(new StatusInstance
                {
                    Id = $"{owner}_{e.Status}",
                    Kind = e.Status,
                    Owner = owner,
                    Value = e.Value,
                    TurnsLeft = e.Turns,
                    SourceSkillId = result.Skill.Id,
                    Stack = e.Stack,
                    Element = e.Element,
                });
            }
            if (result.TeamCdDelta > 0)
            {
                for (int i = 0; i < Team.Count; i++)
                {
                    if (result.Caster.PetIndex.HasValue && i == result.Caster.PetIndex.Value) continue;
                    int gain = Formulas.HasteChargeGain(Team[i].ChargeMax, result.TeamCdDelta, _db);
                    int cap = Math.Max(Team[i].ChargeMax, Team[i].AssistChargeMax);
                    Team[i].Charge = Math.Min(cap, Team[i].Charge + gain);
                }
            }
            if (result.CleanseTeam) Statuses.CleanseTeamDebuffs();
            if (result.EnemyAttackDelay > 0)
            {
                for (int i = 0; i < Enemies.Count; i++)
                {
                    if (Enemies[i].Hp > 0) Enemies[i].AttackCountdown += result.EnemyAttackDelay;
                }
            }
            if (result.TransformEvent != null)
            {
                var te = result.TransformEvent;
                int pi = te.PetIndex;
                if (pi >= 0 && pi < Team.Count && !Team[pi].IsTransformed)
                {
                    var pet = Team[pi];
                    pet.IsTransformed = true;
                    pet.TransformTitle = te.TransformTitle;
                    pet.Atk = Math.Max(pet.Atk + 1, (int)Math.Floor(pet.Atk * te.AtkMult));
                    if (!string.IsNullOrEmpty(te.TransformSkillId))
                    {
                        var rawAwakened = _db.GetSkill(te.TransformSkillId);
                        if (rawAwakened != null)
                        {
                            int tier = _db.GetStarProfile(pet.Star).SkillTier;
                            double masteryMult = Formulas.MasteryEffectMult(Formulas.SkillMasteryRank(pet.Level, _db), _db);
                            pet.Skill = SkillEngine.ApplyPetSkillModifiers(rawAwakened, pet.Def, tier, masteryMult, _db);
                        }
                    }
                    int nextCd = te.CdOverride > 0 ? te.CdOverride : pet.Skill.Cd;
                    pet.ChargeMax = Formulas.ChargeMaxForCd(nextCd, _db);
                    pet.AssistChargeMax = pet.AssistBonus != null && pet.AssistBonus.AssistExtraChargeMax > 0
                        ? pet.ChargeMax + pet.AssistBonus.AssistExtraChargeMax
                        : pet.ChargeMax;
                    pet.Charge = Math.Min(pet.Charge, pet.AssistChargeMax);
                    result.TransformTriggered = true;
                }
            }
            SyncEnemyStatusMirrors();
        }

        private void AwardSkillCharge(IReadOnlyList<MatchGroup> groups)
        {
            bool hasWood4Plus = false;
            if (SkinMods.HasPerk("moon_charge"))
            {
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    if (groups[gi].Orb == "wood" && groups[gi].Cells.Count >= 4) { hasWood4Plus = true; break; }
                }
            }
            for (int pi = 0; pi < Team.Count; pi++)
            {
                var pet = Team[pi];
                int same = 0, other = 0, enhSame = 0, enhOther = 0;
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var g = groups[gi];
                    if (g.Orb == "poison") continue;
                    if (g.Orb != "heart" && BannedElements.Contains(g.Orb)) continue;
                    if (g.Orb == pet.Def.Element || (!string.IsNullOrEmpty(pet.SubElement) && g.Orb == pet.SubElement))
                    {
                        same += g.Cells.Count;
                        enhSame += g.EnhancedCount;
                    }
                    else
                    {
                        other += g.Cells.Count;
                        enhOther += g.EnhancedCount;
                    }
                }
                int gain = Formulas.TurnChargeGain(same, other, _db);
                // 灵耀增伤珠协同充能加速：同色灵耀珠额外 +3 充能、异色 +1 充能，让 UR 短冷循环更丝滑！
                if (enhSame > 0) gain += enhSame * 3;
                if (enhOther > 0) gain += enhOther;
                // UR 极连速充共鸣：单回合达 5+ 连额外 +2 充能、8+ 连额外 +4 充能，打造顶级 PAD 级每 2~3 回合快转技能体验
                if (pet.Def.Rarity >= 4 && groups.Count >= 5)
                {
                    gain += groups.Count >= 8 ? 4 : 2;
                }
                if (hasWood4Plus && pet.Def.Element == "wood" && SkinMods.IsPetPerkActive(pet.Def.Id, "moon_charge"))
                    gain += 1;
                int cap = Math.Max(pet.ChargeMax, pet.AssistChargeMax);
                pet.Charge = Math.Min(cap, pet.Charge + gain);
            }
        }

        /// <summary>
        /// 依据关卡与波次智能编排单怪或 2~3 怪协同战术阵列：
        /// - 首领关与第 1 章新手引导保持经典 1v5 聚焦体验；
        /// - 第 2 章起普通/精英/通天塔非首领波次自动编排 2~3 只错峰倒计时敌怪（主将 + 1回急袭 + 护卫），激活点击锁敌与 5+ 消/横排群攻清场策略！
        /// </summary>
        private void SpawnWaveSquad(int waveIndex)
        {
            Enemies.Clear();
            TargetEnemyIndex = 0;
            var primary = SpawnWaveEnemy(waveIndex);
            primary.SlotIndex = 0;
            primary.RoleTag = "主将";
            Enemies.Add(primary);
            Enemy = primary;

            // Milestone 8: 第 3 章起首领终波 / 通天塔首领波武装 50% 超根性锁血二阶段
            bool armSuperResolve = waveIndex == TotalWaves - 1
                && Stage.IsBoss
                && (Stage.EffectiveChapter >= 3 || IsTowerSeason);
            BossSuperResolveArmed = armSuperResolve;
            BossPhase2Triggered = false;
            BossPhase2JustTriggered = false;
            BossCrystalShields = 0;
            BossShieldMax = 0;
            _bossShieldExposedTurns = 0;

            bool allowMulti = !Stage.IsBoss
                && Stage.EffectiveChapter >= 2
                && primary.Def != null
                && !string.Equals(primary.Def.DisplayTier, "boss", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(primary.Def.DisplayTier, "miniBoss", StringComparison.OrdinalIgnoreCase);
            if (!allowMulti) return;

            int squadCount = (waveIndex == 0 && Stage.Waves.Count >= 2) ? 3 : 2;
            int totalWaveHp = Math.Max(100, (int)Math.Floor(primary.MaxHp * (squadCount == 3 ? 1.65 : 1.50)));

            // 收集同关或相邻关卡的不同小怪模板作为侧翼护卫（视觉丰富不重样）
            var escortDefs = CollectEscortEnemyDefs(primary.Def);
            if (squadCount == 3)
            {
                primary.MaxHp = Math.Max(40, (int)Math.Floor(totalWaveHp * 0.50));
                primary.Hp = primary.MaxHp;
                primary.AttackCountdown = 2;

                var fastDef = escortDefs.Count > 0 ? escortDefs[0] : primary.Def;
                var guardDef = escortDefs.Count > 1 ? escortDefs[1] : fastDef;

                int flankHp = Math.Max(30, (int)Math.Floor(totalWaveHp * 0.25));
                Enemies.Add(MakeFlankerUnit(fastDef, slotIndex: 1, roleTag: "急袭", hp: flankHp, baseAtk: primary.BaseAtk, baseDef: primary.DefVal, initialCd: 1, interval: 2));
                string slot2Role = (Stage.EffectiveChapter >= 3 || IsTowerSeason) ? "愈灵" : "护卫";
                Enemies.Add(MakeFlankerUnit(guardDef, slotIndex: 2, roleTag: slot2Role, hp: flankHp, baseAtk: primary.BaseAtk, baseDef: primary.DefVal, initialCd: 3, interval: 3));
            }
            else
            {
                primary.MaxHp = Math.Max(40, (int)Math.Floor(totalWaveHp * 0.60));
                primary.Hp = primary.MaxHp;
                primary.AttackCountdown = Stage.EffectiveChapter >= 4 ? 1 : 2;

                var fastDef = escortDefs.Count > 0 ? escortDefs[0] : primary.Def;
                int flankHp = Math.Max(30, (int)Math.Floor(totalWaveHp * 0.40));
                Enemies.Add(MakeFlankerUnit(fastDef, slotIndex: 1, roleTag: "急袭", hp: flankHp, baseAtk: primary.BaseAtk, baseDef: primary.DefVal, initialCd: 1, interval: 2));
            }
        }

        private List<EnemyDef> CollectEscortEnemyDefs(EnemyDef primaryDef)
        {
            var list = new List<EnemyDef>();
            var seenIds = new HashSet<string>();
            var seenImgs = new HashSet<string>();
            if (primaryDef != null)
            {
                if (!string.IsNullOrEmpty(primaryDef.Id)) seenIds.Add(primaryDef.Id);
                if (!string.IsNullOrEmpty(primaryDef.Image)) seenImgs.Add(primaryDef.Image);
            }
            bool TryAdd(EnemyDef d)
            {
                if (d == null || d.DisplayTier == "boss" || d.DisplayTier == "miniBoss") return false;
                if (!string.IsNullOrEmpty(d.Id) && seenIds.Contains(d.Id)) return false;
                if (!string.IsNullOrEmpty(d.Image) && seenImgs.Contains(d.Image)) return false;
                if (!string.IsNullOrEmpty(d.Id)) seenIds.Add(d.Id);
                if (!string.IsNullOrEmpty(d.Image)) seenImgs.Add(d.Image);
                list.Add(d);
                return true;
            }
            for (int i = 0; i < Stage.Waves.Count && list.Count < 2; i++)
            {
                TryAdd(Stage.Waves[i].Def);
            }
            if (list.Count < 2 && _db?.Root?.Stages != null)
            {
                for (int s = 0; s < _db.Root.Stages.Count && list.Count < 2; s++)
                {
                    var st = _db.Root.Stages[s];
                    if (Math.Abs(st.Chapter - Stage.Chapter) > 1 || st.Waves == null) continue;
                    for (int w = 0; w < st.Waves.Count && list.Count < 2; w++)
                    {
                        TryAdd(st.Waves[w].Def);
                    }
                }
            }
            return list;
        }

        private static EnemyUnit MakeFlankerUnit(EnemyDef def, int slotIndex, string roleTag, int hp, int baseAtk, int baseDef, int initialCd, int interval)
        {
            return new EnemyUnit
            {
                Def = def,
                MaxHp = hp,
                Hp = hp,
                Atk = Math.Max(1, (int)Math.Floor(baseAtk * 0.85)),
                DefVal = Math.Max(0, (int)Math.Floor(baseDef * 0.75)),
                BaseAtk = Math.Max(1, (int)Math.Floor(baseAtk * 0.85)),
                AttackCountdown = initialCd,
                AttackInterval = interval,
                SkillIds = new List<string>(),
                SkillCds = new List<int>(),
                SlotIndex = slotIndex,
                RoleTag = roleTag,
            };
        }

        private EnemyUnit SpawnWaveEnemy(int waveIndex)
        {
            var wave = Stage.Waves[waveIndex];
            var def = wave.Def;
            var stats = Formulas.EnemyStatsForStage(def, Stage, _db);
            var skillIds = def.SkillIds != null ? new List<string>(def.SkillIds) : new List<string>();
            var skillCds = new List<int>(skillIds.Count);
            for (int i = 0; i < skillIds.Count; i++)
            {
                var sk = SkillEngine.SkillForEnemy(skillIds[i], _db);
                skillCds.Add(sk != null ? sk.Cd : 3);
            }
            return new EnemyUnit
            {
                Def = def,
                MaxHp = stats.Hp,
                Hp = stats.Hp,
                Atk = stats.Atk,
                DefVal = stats.Def,
                BaseAtk = stats.Atk,
                AttackCountdown = _db.Root.Growth.Enemy.InitialAttackCountdown,
                AttackInterval = def.AttackInterval,
                SkillIds = skillIds,
                SkillCds = skillCds,
            };
        }

        private void ApplyCompPenaltyToEnemy()
        {
            if (Math.Abs(CompPenalty.EnemyAtkMult - 1.0) > 1e-6)
            {
                Enemy.Atk = (int)Math.Floor(Enemy.Atk * CompPenalty.EnemyAtkMult);
            }
            if (CompPenalty.EnemyReduction > 0)
            {
                Statuses.Add(new StatusInstance
                {
                    Id = "enemy_comp_penalty",
                    Kind = "enemyDamageReduction",
                    Owner = "enemy",
                    Value = CompPenalty.EnemyReduction,
                    SourceSkillId = "rule_comp_penalty",
                    Stack = "max",
                });
                SyncEnemyStatusMirrors();
            }
        }

        public double EnemyDefBreakPct() => Math.Min(0.9, Statuses.DefenseBreakPct("enemy") + RunMods.EnemyDefBreak);

        public int EnemyDefEffective()
        {
            double brk = EnemyDefBreakPct();
            return brk > 0 ? (int)Math.Floor(Enemy.DefVal * (1.0 - brk)) : Enemy.DefVal;
        }

        private void SyncEnemyStatusMirrors()
        {
            var r = Statuses.Get("enemy", "enemyDamageReduction");
            Enemy.DmgReduction = r?.Value ?? 0.0;
            Enemy.DmgReductionTurns = r?.TurnsLeft ?? 0;
        }

        private SkillCaster MakeEnemyCaster() => new SkillCaster
        {
            Kind = "enemy",
            Atk = Enemy.Atk,
            Element = Enemy.Def.Element,
        };

        private SkillRuntimeContext BuildRuntimeContext()
        {
            int teamAtkTotal = 0;
            for (int i = 0; i < Team.Count; i++) teamAtkTotal += Team[i].Atk;
            double dmgBuff = Statuses.Get("team", "teamDamageBuff")?.Value ?? 1.0;
            return new SkillRuntimeContext
            {
                Enemy = new SkillRuntimeEnemy
                {
                    Hp = Enemy.Hp, MaxHp = Enemy.MaxHp, Atk = Enemy.Atk,
                    Def = EnemyDefEffective(), Element = Enemy.Def.Element,
                },
                HeroHp = HeroHp,
                HeroMaxHp = HeroMaxHp,
                TeamRcvTotal = TeamRcvTotal,
                TeamAtkTotal = teamAtkTotal,
                TeamDamageBuffMult = dmgBuff * TeamDamageMult * Statuses.TeamAtkDebuffMult(),
                EnemyDamageReduction = Enemy.DmgReduction,
                TeamHealBonus = TeamHealBonus,
                EnemyEnraged = Statuses.Get("enemy", "enrage") != null,
                EnemyResolute = Statuses.IsResolute(),
                EnemyUndying = Statuses.UndyingThreshold() > 0,
                TeamSize = Team.Count,
                TeamResists = BuildEffectiveTeamResists(),
                LastCombo = LastCombo,
                Rng = _rng,
            };
        }

        private ResistQuota BuildEffectiveTeamResists()
        {
            var r = Formulas.TeamResists(_memberSpecs, _db);
            if (TeamAwakenings != null && TeamAwakenings.SkillSealResistAdd > 0.0)
            {
                r.SkillSeal = Math.Min(1.0, r.SkillSeal + TeamAwakenings.SkillSealResistAdd);
            }
            return r;
        }

        private static double ElementTraitDamageMult(PetDef pet, string defender)
        {
            double mult = 1.0;
            if (pet.SkillTraits == null) return mult;
            for (int i = 0; i < pet.SkillTraits.Count; i++)
            {
                var t = pet.SkillTraits[i];
                if (t.Type == "elementDamageBonus" && t.Element == pet.Element && t.Vs == defender)
                    mult *= 1.0 + t.Pct;
            }
            return mult;
        }
    }
}
