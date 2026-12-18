using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 局内战斗场景编排器（1:1 复刻 src/scenes/BattleScene.ts + battleSkillPresenter.ts）：
    /// 组合 BattleLayoutMetrics + BattleHudView + BattlePetBarView + BattleBoardView + BattleComboDisplay + BattleFxController。
    /// 严格对齐原版 z 序、拖拽手感、逐组消除节拍、Combo 位图爆发、错峰宠物刃击、回合总伤汇总、敌人预警弹道受击与四模式结算。
    /// </summary>
    public sealed class BattleView : MonoBehaviour
    {
        private static int _activeBattleInstances;
        private IAppRouter _router;
        private BattleLaunchContext _ctx;
        private BattleController _ctrl;
        private BoardModel _board;

        private BattleLayoutMetrics _L;
        private BattleArenaStageView _arenaStage;
        private BattleHudView _hud;
        private BattlePetBarView _petBar;
        private BattleBoardView _boardView;
        private BattleComboDisplay _comboDisplay;
        private BattleFxController _fx;

        private static readonly Dictionary<string, int> StageFailStreaks = new Dictionary<string, int>();

        static BattleView()
        {
            PlayerData.OnWipeReset += ClearStageFailStreaks;
        }

        public static void ClearStageFailStreaks() => StageFailStreaks.Clear();

        private static readonly Dictionary<string, string> BossProgressHints = new Dictionary<string, string>
        {
            ["stage_2_8"] = "第 3 章「风雷绝巅」已开放",
            ["stage_3_8"] = "第 4 章「炽土试炼」已开放",
            ["stage_4_8"] = "继续深入历练",
            ["stage_5_8"] = "注意爆发节奏，避免被拖入持久战",
            ["stage_6_8"] = "蓄力重击记得用护盾扛住",
            ["stage_7_8"] = "第 8 章「虚空之巅」在前方",
            ["stage_8_8"] = "第 9 章「锐金洞天」已开放",
            ["stage_9_8"] = "继续向后期章节推进",
            ["stage_10_8"] = "Boss 会转形态：血条分段处留一手爆发",
            ["stage_11_8"] = "后续 Boss 会吸收克制色：备好第二种输出属性",
            ["stage_12_8"] = "反击态下少而重地打，别无脑铺 Combo",
            ["stage_13_8"] = "削攻与禁疗成常态：净化位该上编队了",
            ["stage_14_8"] = "控制链已被免控破解：靠破防与爆发硬拆",
            ["stage_15_8"] = "苍虬天境在前方，破境直入天元八域",
            ["stage_16_8"] = "天元八域开放！第 17 章「天元金阙」已解锁",
            ["stage_17_8"] = "第 18 章「建木神林」已解锁：注意 L 字破封与爆发压血",
            ["stage_18_8"] = "第 19 章「沧澜冰殿」已解锁：备好破吸收与高连爆发队",
            ["stage_19_8"] = "第 20 章「焚天焦域」已解锁：带五行追打直斩不灭根性",
            ["stage_20_8"] = "第 21 章「坤元圣岳」已解锁：3×3 九宫格贯通专破重甲壁垒",
            ["stage_21_8"] = "第 22 章「幽冥狐境」已解锁：十字驱暗加全色齐发破迷阵",
            ["stage_22_8"] = "第 23 章「天外魔穹」已解锁：备好防封技觉醒迎战魔君",
            ["stage_23_8"] = "终极章「归墟星渊」已解锁！延秒、破吸收与高连缺一不可",
            ["stage_24_8"] = "天元八域全破！可前往精英关 / 魔神天元 / 通天塔百层继续冲榜",
        };

        private RectTransform _shakeRoot;
        private RectTransform _arenaBgRt;
        private RectTransform _guideLayer;
        private RectTransform _enemyDetailLayer;
        private RectTransform _blessLayer;
        private RectTransform _resultRoot;
        private BattleDragHintOverlay _dragHint;
        private BattleCoachEngine _coach;

        private long _battleStartMs;
        private bool _busy;
        private bool _resultOpen;
        private bool _adDoubled;
        private bool _adBusy;
        private bool _defeatCommitted;
        private bool _firstTouchLogged;
        private int _noviceFruitlessStreak;
        private bool _skillHintShownThisBattle;
        private bool _suppressRouteHintForTutorial;
        private int _tutorialScriptedPhase;
        private int _phase2RewindCount;
        private string[,] _tutorialBoardSnapshot;
        private int _tutorialSkillPetSlot = -1;
        private GameObject _skillHintPointerGo;
        private GameObject _conceptCardGo;
        private GameObject _tutorPetRingGo;
        private int _maxCombo;
        private int _cupTotalCombos;
        private int _cupMaxTurnDamage;
        private int _cupSpecialShapes;
        private WeeklyCupDef _activeCup;
        private static bool? _cachedFastMode;
        private bool _fastMode;
        private float? _auditDragBarRatio;
        private Image _speedBtnBg;
        private Text _speedBtnLabel;
        private GameObject _ctwFinishBtnGo;
        private Image _routeHintBtnBg;
        private Image _routeHintIconImg;
        private Text _routeHintStarGlyph;
        private Text _routeHintBtnLabel;
        private Image _routeHintTagBg;
        private Text _routeHintTagLabel;
        private RectTransform _routeHintBtnRt;
        private GameObject _routeAdConfirmGo;
        private int _freeRouteHintsLeft = 1;
        private bool _hasRecorderTop;
        private readonly HashSet<string> _urCinemaPlayedThisBattle = new HashSet<string>(StringComparer.Ordinal);
        private const string BattleFastStorageKey = "xc2_battle_fast_v1";
        private float AnimSpeed => _fastMode ? 1.85f : 1f;

        public void Init(IAppRouter router, BattleLaunchContext ctx)
        {
            _router = router;
            _ctx = ctx ?? new BattleLaunchContext { Mode = "mainline", StageId = "stage_1_1" };

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            bool isTower = _ctx.Mode == "tower";
            bool isElementTower = _ctx.Mode == "elementTower";
            bool isRealm = _ctx.Mode == "realm";
            bool isDescent = _ctx.Mode == "descent";
            bool isPractice = _ctx.Mode == "practice";
            bool isWeeklyCup = _ctx.Mode == "weeklyCup";
            bool isTrial = _ctx.Mode == "trial";

            _cupTotalCombos = 0;
            _cupMaxTurnDamage = 0;
            _cupSpecialShapes = 0;
            _urCinemaPlayedThisBattle.Clear();
            _activeCup = isWeeklyCup ? WeeklyCupService.GetCurrentCup() : null;
            if (isWeeklyCup && db.GetStage(_ctx.StageId) == null)
            {
                var cupStage = WeeklyCupService.BuildAndRegisterCupStage(_activeCup, pd.ClearedChapterCount, db);
                _ctx.StageId = cupStage.Id;
            }
            if (isElementTower && db.GetStage(_ctx.StageId) == null)
            {
                string el = string.IsNullOrEmpty(_ctx.ElementTowerElement) ? "metal" : _ctx.ElementTowerElement;
                int fl = Math.Max(1, _ctx.ElementTowerFloor);
                var etStage = ElementTowerService.BuildAndRegisterFloorStage(el, fl, db);
                _ctx.StageId = etStage.Id;
            }
            if (isTrial && db.GetStage(_ctx.StageId) == null)
            {
                var trialStage = GachaTrialService.BuildAndRegisterTrialStage(db);
                _ctx.StageId = trialStage.Id;
            }

            bool useFixedCupTeam = isWeeklyCup && _activeCup != null && _activeCup.IsFixedTeam && _activeCup.FixedTeamIds != null;
            IReadOnlyList<string> battleTeam = isTrial
                ? (IReadOnlyList<string>)GachaTrialService.BuildTrialShowcaseTeam(db)
                : (useFixedCupTeam ? (IReadOnlyList<string>)_activeCup.FixedTeamIds : pd.Team);
            Func<string, (int level, int star)> battleLevelStarOf = isTrial
                ? (Func<string, (int level, int star)>)(_ => (GachaTrialService.TrialPetLevel, GachaTrialService.TrialPetStar))
                : (useFixedCupTeam
                    ? (Func<string, (int level, int star)>)(_ => (_activeCup.FixedPetLevel, _activeCup.FixedPetStar))
                    : (id => (pd.PetLevel(id), pd.PetStar(id))));
            var battlePetAssists = (isTrial || useFixedCupTeam)
                ? null
                : pd.SnapshotPetAssistsForBattle();
            var battlePetImprints = (isTrial || useFixedCupTeam)
                ? null
                : pd.SnapshotPetImprintsForBattle();
            var assistSpec = (isWeeklyCup || isTrial || isElementTower) ? null : pd.ConsumeActiveAssistForBattle();
            _ctrl = new BattleController(
                _ctx.StageId,
                battleTeam,
                null,
                battleLevelStarOf,
                db,
                isTower ? TowerService.AggregateBlessModifiers() : null,
                (isTrial || useFixedCupTeam) ? SkinCombatMods.Empty() : SkinCombatMods.FromPlayerData(pd, db),
                assistPet: assistSpec,
                isTowerBattle: isTower,
                petAssists: battlePetAssists,
                petImprints: battlePetImprints);
            if (isTrial) _ctrl.PrechargeAllSkillsForTrial();

            bool isMainlineMode = !isTower && !isElementTower && !isRealm && !isDescent && !isPractice && !isWeeklyCup && !isTrial;
            bool isStage1_1 = isMainlineMode && db.Root.Stages.Count > 0 && _ctrl.Stage.Id == db.Root.Stages[0].Id;
            bool isStage1_1FirstTime = isStage1_1 && !pd.IsTutorialDone("dragHint");
            bool wasHomeStartDoneBeforeEnter = pd.IsTutorialDone("homeStart");
            bool isStage1_2SkillTutor = isMainlineMode && _ctrl.Stage.Id == "stage_1_2" && !pd.IsTutorialDone("skillHint");
            _tutorialSkillPetSlot = -1;
            if (isStage1_2SkillTutor)
            {
                int preferredSlot = 0;
                string firstSummonId = pd.FirstSummonPetId;
                if (!string.IsNullOrEmpty(firstSummonId))
                {
                    for (int ti = 0; ti < _ctrl.Team.Count; ti++)
                    {
                        if (_ctrl.Team[ti]?.Def?.Id == firstSummonId) { preferredSlot = ti; break; }
                    }
                }
                _tutorialSkillPetSlot = _ctrl.PrechargePetSkillForTutorial(preferredSlot);
            }
            _noviceFruitlessStreak = 0;
            _skillHintShownThisBattle = false;
            _suppressRouteHintForTutorial = isStage1_1FirstTime;
            _tutorialScriptedPhase = 0;
            _phase2RewindCount = 0;
            _tutorialBoardSnapshot = null;

            // 1:1 对齐 BattleScene.ts onEnter：将开战扣体力/记关/引导标/秘境次数合并为单次防抖延迟落盘，
            // 彻底消除点击「开始战斗」当帧 2~4 次同步 JSON 序列化 + 微信同步磁盘双槽 I/O 冻结！
            int stamCost = (isDescent || isPractice || isWeeklyCup || isTrial || isElementTower) ? 0 : StaminaService.StageStaminaCost(_ctrl.Stage, isTower, isRealm, db);
            pd.RunWithDeferredSave(() =>
            {
                if (stamCost > 0) pd.SpendStamina(stamCost);

                if (isMainlineMode)
                {
                    pd.SetHomeStage(_ctrl.Stage.Id);
                    if (isStage1_1)
                    {
                        pd.MarkTutorialDone("homeStart");
                        if (!pd.IsTutorialDone("dragHint"))
                        {
                            AnalyticsService.Instance.TrackTutorialStep("battle_enter_first", new Dictionary<string, object>
                            {
                                ["level_name"] = _ctrl.Stage.Id,
                            });
                        }
                    }
                }
                if (isRealm) pd.ConsumeRealmRun();
            }, delaySec: 0.45f);

            // 通天塔跨层血量与技能充能继承（1:1 对齐 BattleScene.ts:193-201）
            if (isTower)
            {
                var tower = pd.Raw.Tower;
                double minCarry = db.Root.Tower.Config.MinCarryHpPct;
                double pct = Math.Max(minCarry, tower.RunHpPct);
                _ctrl.SetCarryHeroHp(Math.Max(1, (int)Math.Floor(_ctrl.HeroMaxHp * pct)));
                _ctrl.ApplyCarriedSkillCharges(tower.RunCharges);
            }

            _board = new BoardModel(
                cols: _ctrl.BoardCols,
                rows: _ctrl.BoardRows,
                enhancedSpawnRate: isStage1_1FirstTime ? 0.0 : _ctrl.EnhancedOrbSpawnRate);
            if (isStage1_1FirstTime)
            {
                _board.ApplyStage1TutorialLayout();
            }
            if (_ctrl.SealColumnCount > 0) _board.SealColumns(_ctrl.SealColumnCount);
            if (_ctrl.SealOrbCount > 0) _board.SealRandom(_ctrl.SealOrbCount);

            _battleStartMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            AnalyticsService.Instance.TrackLevelStart(_ctrl.Stage.Id, _ctrl.Stage.Name);

            BuildSceneTree();
            _coach = new BattleCoachEngine();
            _hud.RefreshEnemy(switchWave: false);
            _hud.RefreshHeroHp(snap: true);
            _petBar.RefreshSkills();

            // 1-1 首战两步因果教学（第 1 拍：珠宠联动+金克木×1.75 原理卡+三点光束 → L 弯 2 连印证；第 2 拍：自由拐弯打多连原理卡 → 4 连核爆印证！）
            if (isStage1_1FirstTime && _guideLayer != null && _boardView?.BoardAreaRt != null)
            {
                ActivateStage1TutorialPhase(1);
                if (!wasHomeStartDoneBeforeEnter)
                {
                    AudioManager.PlayMascotWelcomeVoice();
                }
            }
            else if (isMainlineMode && (_ctrl.Stage.Id == "stage_1_1" || _ctrl.Stage.Id == "stage_1_2")
                && pd.IsTutorialDone("dragHint") && !pd.IsTutorialDone("freeDragHint")
                && _guideLayer != null && _boardView?.BoardAreaRt != null)
            {
                SpawnDragHint(BattleDragHintMode.FreeDragCombo);
            }
            else if (isStage1_2SkillTutor)
            {
                TryShowActiveSkillTutorialHint();
            }
            else if (isMainlineMode && _ctrl.Stage.Id == "stage_1_3" && !pd.IsTutorialDone("stage1_3CounterTip") && _guideLayer != null)
            {
                pd.MarkTutorialDone("stage1_3CounterTip");
                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                GuideOverlays.ShowPersistentTaskBanner(
                    _guideLayer,
                    "火怪弱水！多消<color=#A82814>【蓝水珠】</color>让水宠打 ×1.75",
                    bottomOffset: coachBottom,
                    maxWidth: 720f);
                int waterSlot = FindTeamSlotByElement("water");
                if (waterSlot >= 0) ShowTutorPetSlotRing(waterSlot, UiTheme.Hex(0x62C8FF));
            }

            // 首帧落屏后再异步切 BGM / 启动抖音录屏 / 分帧预热拖拽池、连击壳、特效池与 5 宠就绪微粒，让点击「开始战斗」瞬时切屏！
            StartCoroutine(PostFirstFrameWarmupRoutine());
            // 开战机制提示：7×6 天元大盘明确告知触发灵宠 + 首领/特殊机制开场提示（零遮挡飘字，绝不阻塞操作）
            StartCoroutine(PlayBattleOpeningCuesRoutine());
        }

        private IEnumerator PostFirstFrameWarmupRoutine()
        {
            // 第 1 帧：首帧战区与棋盘已完整上屏，此时再过 WASM→JS 桥切 BGM / 启动录屏，并热起拖拽池 + 16 槽特效池 + 第 1 只宠就绪层
            yield return null;
            if (_ctrl == null || _resultOpen) yield break;
            SyncBattleBgm(playEntranceSfx: true);
            if (PlatformService.IsRecorderSupported())
            {
                PlatformService.StartVideoRecording(120);
                RefreshRecorderPill();
            }
            _boardView?.WarmDragPools();
            _fx?.WarmPoolStep(16);
            _petBar?.WarmDeferredSlotStep(0);

            // 第 2 帧：热起连击面板壳、棋盘前半预览环、16 槽特效池与第 2 只宠
            yield return null;
            if (_ctrl == null || _resultOpen) yield break;
            _comboDisplay?.EnsureBuilt();
            _boardView?.WarmPreviewRingsBatch(0, 3);
            _fx?.WarmPoolStep(16);
            _petBar?.WarmDeferredSlotStep(1);

            // 第 3 帧：热起棋盘后半预览环、16 槽特效池、通用 VFX 贴图与第 3 只宠
            yield return null;
            if (_ctrl == null || _resultOpen) yield break;
            _boardView?.WarmPreviewRingsBatch(3, 4);
            _fx?.WarmPoolStep(16);
            _fx?.EnsureFxSpritesLoaded();
            _petBar?.WarmDeferredSlotStep(2);

            // 第 4~5 帧：热起剩余 2 只宠的就绪微粒与滚伤面板
            yield return null;
            if (_ctrl == null || _resultOpen) yield break;
            _petBar?.WarmDeferredSlotStep(3);

            yield return null;
            if (_ctrl == null || _resultOpen) yield break;
            _petBar?.WarmDeferredSlotStep(4);
        }

        private IEnumerator PlayBattleOpeningCuesRoutine()
        {
            yield return new WaitForSeconds(0.50f);
            if (_ctrl == null || _fx == null || _resultOpen) yield break;

            if (_ctx.Mode == "practice")
            {
                _fx.SpawnStatusAnnounceFloat("自由练手沙盒 · 零消耗无限回合", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x8CF6D0));
                yield return new WaitForSeconds(0.70f);
            }
            else if (_ctx.Mode == "weeklyCup" && _activeCup != null)
            {
                string cupIntro = _activeCup.IsFixedTeam
                    ? $"{_activeCup.Title} · 固定满配五神阵开战！"
                    : $"{_activeCup.Title} · 自由构筑极速冲分！";
                _fx.SpawnStatusAnnounceFloat(cupIntro, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE466));
                yield return new WaitForSeconds(0.75f);
            }
            else if (_ctx.Mode == "trial")
            {
                _fx.SpawnStatusAnnounceFloat("当期 UP 满配体验 · 全员满充能，请尽情释放绝技！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE678));
                yield return new WaitForSeconds(0.80f);
            }

            if (_ctrl.Use7x6Board)
            {
                string triggerPet = Resolve7x6TriggerPetName();
                string label = !string.IsNullOrEmpty(triggerPet)
                    ? $"天元大盘 7×6 生效（{triggerPet}）"
                    : "天元大盘 7×6 生效";
                _fx.SpawnStatusAnnounceFloat(label, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x7CE8FF));
                yield return new WaitForSeconds(0.85f);
            }

            yield return ApplyBossPreemptiveIfAnyRoutine();

            if (_ctrl != null && !_resultOpen && _ctrl.MechanicHints != null && _ctrl.MechanicHints.Count > 0)
            {
                _fx?.SpawnStatusAnnounceFloat($"首领特性：{_ctrl.MechanicHints[0]}", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFD878));
            }
        }

        private IEnumerator ApplyBossPreemptiveIfAnyRoutine()
        {
            if (_ctrl == null || _board == null || _boardView == null || _fx == null || _resultOpen) yield break;
            var spec = _ctrl.ResolveWaveBossPreemptive();
            if (spec == null) yield break;

            if (spec.ShroudCount > 0) _board.ShroudRandom(spec.ShroudCount);
            if (spec.SealCount > 0) _board.SealRandom(spec.SealCount);
            if (spec.RouletteCount > 0) _board.AddRouletteRandom(spec.RouletteCount);
            if (spec.PoisonCount > 0) _board.SpawnPoison(spec.PoisonCount);
            _ctrl.ApplyBossPreemptiveStatus(spec);
            _boardView.RefreshOrbStates();
            _boardView.PulseHazardCells(spec.ShroudCount > 0, spec.SealCount > 0, spec.RouletteCount > 0);
            _hud?.RefreshStatusIcons();

            AudioManager.PlayBossPreemptiveHorn();
            _fx.Flash(UiTheme.Hex(0xFF6644), 0.22f, 0.28f);
            _fx.ShakeLight();
            _fx.SpawnStatusAnnounceFloat($"首领先制 · {spec.Title}", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFF9872));
            yield return new WaitForSeconds(0.75f);
            if (_ctrl != null && !_resultOpen && !string.IsNullOrEmpty(spec.CounterTip))
            {
                _fx.SpawnStatusAnnounceFloat(spec.CounterTip, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x88F8D4));
            }

            // 首次遭遇暗黑遮蔽 / 封印锁链先制机关时，展示一次性非阻塞破局教学气泡（绝不阻断操作）
            if (_ctrl != null && !_resultOpen && _guideLayer != null)
            {
                var pd = PlayerData.Instance;
                string coachFlag = null;
                string coachMsg = null;
                if (spec.ShroudCount > 0 && !pd.IsTutorialDone("preemptive_shroud"))
                {
                    coachFlag = "preemptive_shroud";
                    coachMsg = "凑 <color=#A82814>5 珠十字消</color> 驱散暗黑，触碰可看色";
                }
                else if (spec.SealCount > 0 && !pd.IsTutorialDone("preemptive_seal"))
                {
                    coachFlag = "preemptive_seal";
                    coachMsg = "凑 <color=#A82814>5 珠 L 字消</color> 可额外击碎锁链！";
                }
                if (!string.IsNullOrEmpty(coachFlag))
                {
                    pd.MarkTutorialDone(coachFlag);
                    try
                    {
                        float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                        GuideOverlays.ShowAutoFadeCoachBubble(_guideLayer, coachMsg, bottomOffset: coachBottom, durationSec: 8.0f);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[BattleView] preemptive coach skipped: {ex.Message}");
                    }
                }
            }
        }

        private string Resolve7x6TriggerPetName()
        {
            if (_ctrl == null) return null;
            bool m = _ctrl.MainLeaderArchetype?.Enables7x6Board ?? false;
            bool c = _ctrl.CoLeaderArchetype?.Enables7x6Board ?? false;
            if (m && c)
            {
                string mn = _ctrl.MainLeaderArchetype.PetName;
                string cn = _ctrl.CoLeaderArchetype.PetName;
                return mn == cn ? mn : $"{mn}/{cn}";
            }
            if (m) return _ctrl.MainLeaderArchetype.PetName;
            if (c) return _ctrl.CoLeaderArchetype.PetName;
            return null;
        }

        private Text _recPillLabel;
        private Image _recPillBg;

        private void Awake()
        {
            _activeBattleInstances++;
            AssetLoader.SetBackgroundPrewarmPaused(true);
            PetTowerHostCallback.RecorderStateChanged += HandleRecorderStateChanged;
        }

        private void OnDestroy()
        {
            DismissRouteHintAdConfirmModal();
            PetTowerHostCallback.RecorderStateChanged -= HandleRecorderStateChanged;
            if (PlatformService.IsRecorderSupported() && PlatformService.GetRecorderState().Recording)
            {
                PlatformService.StopVideoRecording();
            }
            _activeBattleInstances = Math.Max(0, _activeBattleInstances - 1);
            if (_dragHint != null && _dragHint.IsActive) _dragHint.Dismiss("exit");
            AudioManager.StopSettlementSting();
            _arenaStage?.Dispose();
            _hud?.Dispose();
            // 仅当无新局并发存活时释放战斗动态贴图，并恢复局外后台预热队列
            if (_activeBattleInstances == 0)
            {
                AssetLoader.ReleaseBattleAssets();
                AssetLoader.SetBackgroundPrewarmPaused(false);
            }
        }

        private void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _boardView?.Update(dt);
            bool ctwActive = _boardView != null && _boardView.CtwActive;
            bool dragActive = (_boardView != null && _boardView.Dragging) || ctwActive || _auditDragBarRatio.HasValue;
            float dragRatio = _auditDragBarRatio ?? (_boardView != null ? _boardView.DragTimeLeft : 1f);
            _hud?.SetDragBar(dragActive, dragRatio, ctwMode: ctwActive);
            if (_ctwFinishBtnGo != null && _ctwFinishBtnGo.activeSelf != ctwActive)
            {
                _ctwFinishBtnGo.SetActive(ctwActive);
            }
            _arenaStage?.Update(dt);
            _hud?.Update(dt);
            _petBar?.Update(dt);
            _comboDisplay?.Update(dt);
            _fx?.Update(dt);
        }

        private void SyncBattleBgm(bool playEntranceSfx = false)
        {
            string tier = BattleLayoutMetrics.EnemyTierOf(_ctrl.Enemy.Def);
            bool intense = _ctrl.Stage.IsBoss || tier == "boss" || tier == "miniBoss";
            AudioManager.PlayBattleBgm(intense);
            if (intense && playEntranceSfx) AudioManager.PlaySfx("boss", 0.7f);
        }

        // ════════════ 1:1 场景树与层级（严格对齐 BattleScene.ts _build） ════════════

        private void BuildSceneTree()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            float actualW = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.width > 10f
                ? PortraitViewport.PhoneRoot.rect.width : PortraitViewport.DesignW;
            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 10f
                ? PortraitViewport.PhoneRoot.rect.height : PortraitViewport.DesignH;
            _L = BattleLayoutMetrics.Compute(actualW, actualH, PortraitViewport.TopSafeInsetDesign);

            // 震屏宿主容器（震动时整场微颤，结算弹层不受震动）
            _shakeRoot = UiKit.CreateRect("BattleShakeRoot", root);
            UiKit.Stretch(_shakeRoot);

            // 1. Style A 上半核心战斗舞台背景（严格裁切于 [0..ArenaBottom+8]，让青玉桥面精准落于五灵宠与怪物脚下！）
            var arenaBgMask = UiKit.CreateRect("BattleArenaBgViewport", _shakeRoot);
            _L.SetBox(arenaBgMask, 0f, 0f, BattleLayoutMetrics.LogicW, _L.ArenaBottom + 8f);
            BattleSubCanvas.Attach(arenaBgMask, interactive: false);
            arenaBgMask.gameObject.AddComponent<RectMask2D>();
            var bgImg = UiKit.CreateCoverBackground("BattleBg", arenaBgMask, AssetLoader.BattleBgPath(_ctrl.Stage.Element));
            _arenaBgRt = bgImg != null ? (RectTransform)bgImg.transform : null;
            // T0 12% 舞台四周轻度暗角压衬：不降底图青绿鲜度，同时让技能光效与鎏金伤害数字跃然前景！
            var arenaTopVig = UiKit.CreateImage("ArenaTopVignette", arenaBgMask, UiTheme.Hex(0x06161B, 0.22f));
            arenaTopVig.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)arenaTopVig.transform, 0f, PortraitViewport.DesignW, _L.Px(120f));
            var arenaBotVig = UiKit.CreateImage("ArenaBotVignette", arenaBgMask, UiTheme.Hex(0x06161B, 0.16f));
            arenaBotVig.sprite = UiSprites.TopDownFadeGradient();
            var abvrt = UiKit.AnchorBottom((RectTransform)arenaBotVig.transform, 0f, PortraitViewport.DesignW, _L.Px(130f));
            abvrt.localScale = new Vector3(1f, -1f, 1f);

            bool showStarTurn = _ctx.Mode != "tower";
            _hud = new BattleHudView(_ctrl, _L, this, showStarTurn);
            _hud.BuildBackgroundWash(_shakeRoot);

            // 2. 顶部左侧醒目青玉鎏金圆形返回/退出徽章（62×62 逻辑 = 89×89px 1080p，人体工学拇指热区、视觉饱满无垂穗遮挡！）
            var backBtn = UiKit.CreateButton("BackBtn", _shakeRoot, "", new Color(0, 0, 0, 0), Color.white, 30, () =>
            {
                if (_busy || _resultOpen) return;
                AudioManager.PlaySfx("ui_back", 0.75f);
                ExitBattle();
            });
            _L.SetCenter((RectTransform)backBtn.transform, 46f, _L.HeaderY, 66f, 66f);
            var backIc = UiKit.CreateSpriteImage("Icon", backBtn.transform, UiKit.T0BtnBackJadePath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            UiKit.Stretch((RectTransform)backIc.transform, 1, 1, 1, 1);

            // 抖音/快手局内轻量化录屏状态胶囊（位于顶栏右侧与返回键对称，不遮挡关卡匾与胶囊按钮）
            bool hasRecorder = PlatformService.IsRecorderSupported();
            if (hasRecorder)
            {
                var recBtn = UiKit.CreateButton("DouyinRecPill", _shakeRoot, "● 录屏",
                    UiTheme.Hex(0x7A1E2A, 0.92f), UiTheme.Hex(0xFFF5E6), _L.FontPx(21f), () =>
                    {
                        if (_resultOpen) return;
                        var st = PlatformService.GetRecorderState();
                        if (st.Recording)
                        {
                            PlatformService.StopVideoRecording();
                            UiKit.ShowToast("已保存本局录屏，结算时可发抖音领灵玉");
                        }
                        else
                        {
                            PlatformService.StartVideoRecording(120);
                            UiKit.ShowToast("已开始录制精彩战斗画面");
                        }
                        RefreshRecorderPill();
                    }, cornerRadius: 20);
                _L.SetCenter((RectTransform)recBtn.transform, BattleLayoutMetrics.LogicW - 56f, _L.HeaderY, 102f, 44f);
                _recPillBg = recBtn.GetComponent<Image>();
                _recPillLabel = recBtn.GetComponentInChildren<Text>();
            }

            // 战斗演出倍速切换胶囊（静态内存缓存，消除每次进战斗同步跨桥 wx.getStorageSync 卡顿）
            if (!_cachedFastMode.HasValue)
            {
                _cachedFastMode = PlatformService.Host != null && PlatformService.Host.GetStorageSync(BattleFastStorageKey) == "1";
            }
            _fastMode = _cachedFastMode.Value;
            var speedBtn = UiKit.CreateButton("BattleSpeedBtn", _shakeRoot, _fastMode ? "2×速" : "1×速",
                _fastMode ? UiTheme.Hex(0x8C4A12, 0.95f) : UiTheme.Hex(0x14262E, 0.90f),
                _fastMode ? UiTheme.Hex(0xFFF5C2) : UiTheme.Hex(0xDCEEE8), _L.FontPx(21f), () =>
                {
                    if (_resultOpen) return;
                    _fastMode = !_fastMode;
                    _cachedFastMode = _fastMode;
                    PlatformService.Host?.SetStorageSync(BattleFastStorageKey, _fastMode ? "1" : "0");
                    AudioManager.PlayUiClick();
                    RefreshSpeedButton();
                }, cornerRadius: 22);
            var speedRt = (RectTransform)speedBtn.transform;
            if (hasRecorder)
            {
                // 抖音端右上已放录屏胶囊，倍速胶囊落于左侧空中走廊并与弱点/抵抗胶囊齐平（x=[254..350]，严格避开 EnemyHitZone x>=360）
                _L.SetCenter(speedRt, 302f, _L.SpriteZoneTop + 26f, 96f, 48f);
            }
            else
            {
                // 微信/通用端与左上返回键完全对称，避让微信胶囊（HeaderY 已下移至胶囊下方）
                _L.SetCenter(speedRt, BattleLayoutMetrics.LogicW - 54f, _L.HeaderY, 96f, 48f);
            }
            _speedBtnBg = speedBtn.GetComponent<Image>();
            _speedBtnLabel = speedBtn.GetComponentInChildren<Text>();
            if (_speedBtnLabel != null)
            {
                _speedBtnLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
                _speedBtnLabel.verticalOverflow = VerticalWrapMode.Overflow;
            }
            RefreshSpeedButton();

            // 指路图标、操作和费用在同一热区内排成一行，避免浮标挤到敌方血条。
            _hasRecorderTop = hasRecorder;
            _freeRouteHintsLeft = 1;
            var routeBg = UiKit.CreateImage("BattleRouteHintBtn", _shakeRoot, Color.white, raycast: true);
            var routeBtn = routeBg.gameObject.AddComponent<Button>();
            routeBtn.targetGraphic = routeBg;
            routeBtn.transition = Selectable.Transition.None;
            routeBg.gameObject.AddComponent<PressScaleFeedback>();
            routeBtn.onClick.AddListener(() => OnRouteHintButtonClicked());
            _routeHintBtnRt = (RectTransform)routeBg.transform;
            _routeHintBtnBg = routeBg;

            // 左侧状态图标圆徽（免费态显示鎏金星芒 ★；广告态切换为官方立体视频播放图标 shop_icon_play.png，0.1 秒一眼识别！）
            var icRt = UiKit.AnchorCenter(UiKit.CreateRect("IconWrap", _routeHintBtnRt), -_L.Px(71f), 0f, _L.Px(26f), _L.Px(26f));
            _routeHintIconImg = UiKit.CreateSpriteImage("PlayIcon", icRt, "images/ui/shop/shop_icon_play.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)_routeHintIconImg.transform);
            _routeHintIconImg.gameObject.SetActive(false);

            _routeHintStarGlyph = UiKit.CreateText("StarGlyph", icRt, "★", _L.FontPx(21f), UiTheme.Hex(0xE6CD87), TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)_routeHintStarGlyph.transform);
            UiKit.AddOutline(_routeHintStarGlyph, UiTheme.Hex(0x0B2428), 1.4f);

            _routeHintBtnLabel = UiKit.CreateText("Label", _routeHintBtnRt, "天机指路", _L.FontPx(21f),
                UiTheme.Hex(0xFFF8DE), TextAnchor.MiddleCenter, bold: true);
            _routeHintBtnLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            _routeHintBtnLabel.verticalOverflow = VerticalWrapMode.Overflow;
            UiKit.AddOutline(_routeHintBtnLabel, UiTheme.Hex(0x09161E), 1.6f);

            // 免费态仅用薄荷色文字，广告态才显示琥珀底标；关闭指路时不显示费用。
            _routeHintTagBg = UiKit.CreatePill("ModeBadge", _routeHintBtnRt, UiTheme.Hex(0x9E500B), UiTheme.Hex(0xFFE694), 1.4f);
            var tagRt = UiKit.AnchorCenter(_routeHintTagBg.rectTransform, _L.Px(58f), 0f, _L.Px(54f), _L.Px(34f));
            _routeHintTagLabel = UiKit.CreateText("T", tagRt, "免费", _L.FontPx(21f), Color.white, TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)_routeHintTagLabel.transform, 2f, 0f, 2f, 0f);

            // GM 局内跳波按钮（仅 Editor / 微信 DevTools 生效，落于战区左上方不撞加宽敌方血条）
            if (PlatformService.IsGmAllowed)
            {
                var gmSkipBtn = UiKit.CreateButton("GmSkipWaveBtn", _shakeRoot, "GM跳波",
                    new Color(0.14f, 0.10f, 0.08f, 0.86f), UiTheme.Gold, _L.FontPx(21f), () =>
                    {
                        if (_busy || _resultOpen || _ctrl.IsFinished) return;
                        _busy = true;
                        _ctrl.ForceKillCurrentEnemyForGm();
                        _hud.RefreshEnemyHp(snap: true);
                        StartCoroutine(HandleEnemyDefeatedRoutine(0, 0, 0, null));
                    }, cornerRadius: 14);
                _L.SetCenter((RectTransform)gmSkipBtn.transform, 52f, _L.EnemyAreaTop + 26f, 88f, 44f);
            }

            // 3. Style A 左五灵宠 vs 右侧怪物/多目标协同阵列活态骨骼舞台 + 血条/克制/倒计时 HUD
            _arenaStage = new BattleArenaStageView(_ctrl, _L, this);
            _arenaStage.OnSelectEnemyTarget = idx =>
            {
                if (_busy || _resultOpen || _ctrl == null) return;
                if (_ctrl.SelectTargetEnemy(idx))
                {
                    AudioManager.PlayUiClick(0.75f);
                    _arenaStage.SyncEnemySquadState(punchReticle: true);
                    _hud?.RefreshEnemyTargetSwitch();
                }
            };
            _arenaStage.Build(_shakeRoot);
            _hud.AttachArenaStage(_arenaStage);
            _hud.BuildEnemyArea(_shakeRoot, () =>
            {
                if (!_resultOpen) _hud.ShowEnemyDetailModal();
            });

            // 4. 宠物栏底板 → 英雄血条（连体叠压）→ 状态图标/闸门条/眩晕环 → 抬升宠物槽（让就绪箭头跨出）→ 抬升 HP 数字（防止被箭头遮字）
            _petBar = new BattlePetBarView(_ctrl, _L, this, () => _busy || _resultOpen, idx => StartCoroutine(CastSkillRoutine(idx)));
            _petBar.OnBubbleVisibilityChanged = open =>
            {
                _hud?.SetEnemyHitZoneInteractive(!open);
                if (open) DismissSkillHintPointer();
            };
            _petBar.Build(_shakeRoot);
            _hud.OnEnemyTargetChanged = () => _petBar?.RefreshEnemyCounterIndicators();
            _hud.BuildHeroBar(_shakeRoot);
            _hud.BuildStatusAndHalo(_shakeRoot);
            _petBar.RaiseSlotsLayer(_shakeRoot);
            _hud.RaiseHpReadouts(_shakeRoot);

            // 5. 6×5 / 7×6 自适应棋盘（厚奶油雕花外框 + 深青玉棋盘格 + Combo Fever 流金光晕）
            _boardView = new BattleBoardView(
                _board, _L, this,
                canDrag: () => !_busy && !_resultOpen && _ctrl.State == BattleState.PlayerTurn && !_ctrl.IsFinished,
                isOrbActive: IsOrbActiveForTeam,
                dragTimeLimit: () => (float)_ctrl.DragTimeLimit,
                onDragStart: () =>
                {
                    _petBar.DismissPreviewBubble();
                    _hud?.HideRouteGuideBanner();
                    DismissSkillHintPointer();
                    if (_tutorialScriptedPhase == 0)
                    {
                        DismissTutorPetRing();
                        if (_guideLayer != null) GuideOverlays.ClearCompactTaskBanners(_guideLayer);
                    }
                    _dragHint?.PauseDuringDrag();
                    SyncRouteHintButtonState();
                    if (!_firstTouchLogged && !PlayerData.Instance.IsTutorialDone("dragHint"))
                    {
                        _firstTouchLogged = true;
                        AnalyticsService.Instance.TrackTutorialStep("first_touch", new Dictionary<string, object>
                        {
                            ["level_name"] = _ctrl.Stage.Id,
                        });
                    }
                },
                onDragEnd: HandleBoardDragEnd);
            _boardView.OnDragStepCell = (tr, tc) => _dragHint?.NotifyDragReachedCell(tr, tc);
            _boardView.OnTutorialWrongCellTapped = (_, __) =>
            {
                _dragHint?.NotifyRewind("先按住<color=#A82814>发光金珠</color>，滑到「终」再松手");
            };
            _boardView.AnimSpeedGetter = () => AnimSpeed;
            _boardView.OnLivePreviewChanged = previewGroups =>
            {
                // 转珠时只呈现已成组、连击数和总倍率。来源行与整盘金光留到松手结算。
                _boardView.SetFeverLevel(0);
                if (previewGroups == null || previewGroups.Count == 0)
                {
                    _hud?.HideMasterMultiplier();
                }
                else
                {
                    var prev = _ctrl.EstimateLiveMultiplierPreview(previewGroups);
                    _hud?.ShowMasterMultiplier(prev.Combo, prev.TotalMultiplier, null, isLiveDrag: true, punch: false);
                }
            };
            _boardView.OnThornTouched = (tr, tc, posW) =>
            {
                if (_ctrl == null || _resultOpen) return;
                int lost = _ctrl.ApplyThornDragDamage();
                AudioManager.PlaySfx("dot_tick", 0.55f);
                PlatformService.VibrateShort("light");
                _fx?.Burst(posW.x, posW.y, UiTheme.Hex(0xFF335C), count: 7, speed: 200f, size: 11f, life: 0.26f, gravity: 80f, additive: true);
                if (lost > 0)
                {
                    _hud?.RefreshHeroHp();
                    _hud?.FlashHeroHpBar(damage: true);
                    _fx?.SpawnHeroHitFloat($"荆棘 -{lost}", BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY - 28f, shield: false, heavy: false);
                }
            };
            _boardView.Build(_shakeRoot);

            // 6. 转珠倒计时条（叠在棋盘框顶边之上，拖珠或定格布阵时显示）+ 定格布阵「完成布阵」快捷结算钮
            // 6. Combo 正中粒子/冲击波爆发层（挂于正中统一总倍率之后，绝不再遮挡棋盘或重复弹 x1.5）
            _comboDisplay = new BattleComboDisplay(_L, _ctrl.LeaderComboBonus);
            _comboDisplay.Build(_shakeRoot);

            // 7. 倒计时条 + 正中统一 PAD 级「3D 立体连击 × 巨型总倍率」爆发台
            _hud.BuildDragBar(_shakeRoot);
            _comboDisplay.SetFxBurstOnly(true);
            _comboDisplay.SetCenterAnchor(_hud.GetMasterMultCenter750());

            var ctwBtn = UiKit.CreateButton("CtwFinishBtn", _shakeRoot, "定格完成 · 结算",
                UiTheme.Hex(0x8C5610, 0.96f), UiTheme.Hex(0xFFF6D6), _L.FontPx(22f), () =>
                {
                    if (_busy || _resultOpen) return;
                    _boardView?.FinishCtwNow();
                }, cornerRadius: 22);
            _L.SetCenter((RectTransform)ctwBtn.transform, BattleLayoutMetrics.LogicW - 122f, _L.BoardY - 38f, 206f, 44f);
            _ctwFinishBtnGo = ctwBtn.gameObject;
            _ctwFinishBtnGo.SetActive(false);

            // 8. 顶栏关卡匾 + 下挂三星回合胶囊 + 敌人名匾
            _hud.BuildStageHeader(_shakeRoot);
            if (_speedBtnBg != null) _speedBtnBg.transform.SetAsLastSibling();
            if (_routeHintBtnRt != null) _routeHintBtnRt.SetAsLastSibling();
            SyncRouteHintButtonState();

            // 9. 特效层 / 飘字层 / 全屏闪光层（在珠盘与名匾之上，保证属性刃/总伤/闪屏干净利落）
            _fx = new BattleFxController(_L, this);
            _fx.Build(_shakeRoot, _shakeRoot);

            // 10. 技能说明气泡层（压在顶栏/名匾/飘字之上）
            _petBar.RaisePreviewLayer(_shakeRoot);

            // 11. 引导/教学浮层 & 敌人详情浮层 & 结算浮层（不随震屏晃动）
            _guideLayer = UiKit.CreateRect("GuideLayer", root);
            UiKit.Stretch(_guideLayer);

            _enemyDetailLayer = UiKit.CreateRect("EnemyDetailLayer", root);
            UiKit.Stretch(_enemyDetailLayer);
            _enemyDetailLayer.gameObject.SetActive(false);
            _hud.SetEnemyDetailLayer(_enemyDetailLayer);

            _resultRoot = UiKit.CreateRect("ResultRoot", root);
            UiKit.Stretch(_resultRoot);
            _resultRoot.gameObject.SetActive(false);

            _blessLayer = UiKit.CreateRect("BlessLayer", root);
            UiKit.Stretch(_blessLayer);
            _blessLayer.gameObject.SetActive(false);
        }

        private bool IsOrbActiveForTeam(string orb)
        {
            if (orb == "heart" || orb == "poison") return true;
            if (_ctrl == null) return true;
            if (_ctrl.TeamElementSet.Contains(orb)) return true;
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                if (_ctrl.Team[i].SubElement == orb) return true;
            }
            return false;
        }

        // ════════════ 核心回合演出（1:1 对齐 BattleScene.ts _onDragEnd → _playPetPhase → _enemyPhase） ════════════

        private void HandleBoardDragEnd(bool didMove)
        {
            if (!didMove)
            {
                _ctrl.CancelResolve();
                if (_tutorialScriptedPhase > 0 || (_dragHint != null && _dragHint.IsActive))
                {
                    PlatformService.VibrateShort("light");
                    _dragHint?.NotifyRewind("不要点按！<color=#A82814>按住金珠</color>滑到「终」再松手");
                }
                else if (_ctx.Mode == "mainline" && _ctrl?.Stage != null && _ctrl.Stage.Chapter == 1 && _ctrl.Stage.Index <= 3)
                {
                    UiKit.ShowToast("不要点按！按住珠子拖着走就能连消");
                }
                SyncRouteHintButtonState();
                return;
            }
            if (_busy || _resultOpen) return;

            // 1-1 两步体感教学防早松手护栏：若按消消乐习惯只拖 1 格就提早抬手，温柔复位让拇指真正体会拐弯多连！
            if (_tutorialScriptedPhase == 1 || _tutorialScriptedPhase == 2)
            {
                var immediateMatches = _board.FindMatches();
                bool reachedEnd = _dragHint != null && _dragHint.ReachedDestination;
                bool passPhase1 = _tutorialScriptedPhase == 1 && (reachedEnd || immediateMatches.Count >= 2);
                bool passPhase2 = _tutorialScriptedPhase == 2
                    && (reachedEnd || immediateMatches.Count >= 3 || (_phase2RewindCount >= 2 && immediateMatches.Count >= 1));

                if ((_tutorialScriptedPhase == 1 && !passPhase1) || (_tutorialScriptedPhase == 2 && !passPhase2))
                {
                    if (_tutorialBoardSnapshot != null)
                    {
                        _board.RestoreGridSnapshot(_tutorialBoardSnapshot);
                        _boardView.SyncAllSprites();
                        _boardView.RefreshOrbStates();
                    }
                    _ctrl.CancelResolve();
                    _hud?.HideMasterMultiplier();
                    if (_tutorialScriptedPhase == 2) _phase2RewindCount++;
                    string nudge = _tutorialScriptedPhase == 1
                        ? "别急松手！<color=#A82814>拐弯滑到「终」</color>打 2 连"
                        : "别松手！<color=#A82814>穿 4 格滑到「终」</color>打 4 连";
                    _dragHint?.NotifyRewind(nudge);
                    AnalyticsService.Instance.TrackTutorialStep(
                        _tutorialScriptedPhase == 1 ? "step1_early_lift_rewind" : "step2_early_lift_rewind",
                        new Dictionary<string, object>
                        {
                            ["steps"] = _boardView.LastDragStepCount,
                            ["combos"] = immediateMatches.Count,
                        });
                    SyncRouteHintButtonState();
                    return;
                }

                // 教学步圆满达成：解除聚光暗幕与无限时长锁，让连击演出满亮度炸裂呈现！
                _boardView.ClearTutorialSpotlight();
                _boardView.DisableDragTimeout = false;
                _tutorialScriptedPhase = 0;
                _tutorialBoardSnapshot = null;
                DismissTutorPetRing();
            }

            _hud?.HideRouteGuideBanner();
            StartCoroutine(ResolveTurnChoreographyRoutine());
        }

        private IEnumerator ResolveTurnChoreographyRoutine()
        {
            _busy = true;
            SyncRouteHintButtonState();
            _petBar.DismissPreviewBubble();
            _ctrl.BeginResolve();
            _hud.RefreshStageHeader();

            // ── Phase 1: 逐波、逐组消除（Combo 递进节拍 + 五大战术形状印章 + 巨型总倍率核爆计 + 宠栏实伤滚涨 + L字破封 + 十字破暗） ──
            var allGroups = new List<MatchGroup>();
            var groupsSoFar = new List<MatchGroup>();
            int runningCombo = 0;
            int waveIdx = 0;
            bool showedStarOrbFloatThisTurn = false;

            while (true)
            {
                var found = _board.FindMatches(waveIdx);
                if (found.Count == 0) break;

                allGroups.AddRange(found);
                var waveClearedCells = new List<BoardCell>();

                for (int g = 0; g < found.Count; g++)
                {
                    var group = found[g];
                    groupsSoFar.Add(group);
                    runningCombo++;
                    if (runningCombo > _maxCombo) _maxCombo = runningCombo;

                    // PAD 级原地消珠连击印章（1连/2连/6连 + 局部阵形/增伤倍率原地爆发！）+ 12 阶音阶
                    double groupLocalMult = (1.0 + Math.Max(0, group.Cells.Count - 3) * 0.25)
                        * Formulas.MatchShapeDamageMultiplier(group.Shape)
                        * (1.0 + group.EnhancedCount * LeaderArchetypeEngine.EnhancedOrbBonusPerOrb);
                    _boardView.SpawnBoardComboStamp(group.Cells, runningCombo, group.Orb, groupLocalMult);
                    _comboDisplay.Show(runningCombo);
                    AudioManager.PlayComboHit(runningCombo);
                    bool isMs = BattleLayoutMetrics.IsComboMilestone(runningCombo);
                    int tier = BattleLayoutMetrics.GetComboTier(runningCombo);
                    bool isActiveOrb = IsOrbActiveForTeam(group.Orb);
                    int cellCnt = group.Cells.Count;
                    if (!isMs && isActiveOrb)
                    {
                        StartCoroutine(DelayedEliminateRoutine(0.055f / AnimSpeed, cellCnt));
                    }
                    PlatformService.VibrateShort("light");

                    if (isMs) AudioManager.PlayComboMilestone(runningCombo, tier);

                    // 震屏与高连闪屏（7+ 连锁爆发：金色闪屏 + 重振）
                    string shake = BattleLayoutMetrics.ComboShakeKind(runningCombo);
                    if (shake == "heavy") _fx.ShakeHeavy();
                    else if (shake == "medium") _fx.ShakeMedium();
                    else if (shake == "light") _fx.ShakeLight();
                    if (runningCombo >= 7 && (runningCombo == 7 || isMs))
                    {
                        _fx.Flash(UiTheme.Hex(0xFFF3C8), 0.22f, 0.34f);
                        _fx.ShakeMedium();
                        PlatformService.VibrateShort("heavy");
                    }
                    else if (isMs && tier >= 2)
                    {
                        _fx.Flash(BattleLayoutMetrics.FxElementColor(group.Orb), 0.16f + tier * 0.02f, Mathf.Min(0.32f, 0.14f + tier * 0.03f));
                    }

                    // 消珠元素专属手绘微粒爆发（火苗升腾 / 雪片飘旋 / 翠叶翻飞 / 雷星电闪 / 岩晶坠落 / 樱瓣浮起）+ 灵力导流！
                    float cBoost = 1f + Mathf.Min(0.8f, (runningCombo - 1) * 0.10f);
                    Vector2 groupCenter = Vector2.zero;
                    var groupCellWorldPts = new List<Vector2>(group.Cells.Count);
                    for (int k = 0; k < group.Cells.Count; k++)
                    {
                        var cell = group.Cells[k];
                        waveClearedCells.Add(cell);
                        Vector2 wp = _boardView.WorldPos750Of(cell);
                        groupCellWorldPts.Add(wp);
                        groupCenter += wp;
                        _fx.BurstElement(wp.x, wp.y, group.Orb,
                            count: Mathf.RoundToInt(5 * cBoost),
                            speed: 240f * cBoost,
                            size: 17f * Mathf.Min(1.30f, cBoost),
                            life: 0.42f);
                    }
                    Vector2 avgCenter = group.Cells.Count > 0 ? groupCenter / group.Cells.Count : new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.BoardY + _L.BoardH * 0.5f);
                    if (group.Cells.Count > 0 && group.Orb != "poison" && _arenaStage != null)
                    {
                        _arenaStage.OnBoardGroupCleared(
                            avgCenter,
                            group.Orb,
                            group.Orb == "heart" ? (Vector2?)_hud.GetHeroHpFillEdge750() : null);
                    }

                    // ── 五大战术形状 PAD 专属光刃/棱镜特效 + 即时印章 + L 字隔空解封 + 十字破暗全盘驱散 ──
                    if (group.Shape != MatchShapeKind.Normal && group.Orb != "poison")
                    {
                        string shapeLbl = Formulas.MatchShapeShortLabel(group.Shape, group.Orb);
                        Color shapeCol = group.Shape == MatchShapeKind.VdpBox3x3 ? UiTheme.Hex(0xFF9EFF)
                            : (group.Shape == MatchShapeKind.Cross5 ? UiTheme.Hex(0xFFE566)
                            : (group.Shape == MatchShapeKind.LShape ? UiTheme.Hex(0x7CF4FF) : UiTheme.Hex(0xFFD56A)));
                        string stampText = group.Shape == MatchShapeKind.Cross5 && group.Orb == "heart"
                            ? $"十字铁壁 -{(int)Math.Round(Formulas.HeartCrossDamageReduction * 100.0)}%!"
                            : (group.Shape == MatchShapeKind.RowFull ? $"{shapeLbl} +{group.FullRowCount * 25}%!"
                            : (group.Shape == MatchShapeKind.LShape ? "L字破封!"
                            : $"{shapeLbl} ×{Formulas.MatchShapeDamageMultiplier(group.Shape):0.00}!"));
                        _fx.SpawnFloat(stampText, BattleLayoutMetrics.LogicW * 0.5f, _L.EnemyCenterY - 12f, shapeCol, 1.32f);
                        _fx.ShakeLight();

                        List<Vector2> unsealWorldPts = null;
                        if (group.Shape == MatchShapeKind.LShape && _board.HasLocked())
                        {
                            var unsealed = _board.UnsealRandom(Formulas.LShapeExtraUnsealCount);
                            if (unsealed.Count > 0)
                            {
                                _boardView.RefreshOrbStates();
                                unsealWorldPts = new List<Vector2>(unsealed.Count);
                                for (int u = 0; u < unsealed.Count; u++)
                                {
                                    Vector2 up = _boardView.WorldPos750Of(unsealed[u]);
                                    unsealWorldPts.Add(up);
                                    _fx.BurstElement(up.x, up.y, "water", 8, 250f, 17f, 0.38f);
                                }
                                _fx.SpawnStatusAnnounceFloat($"L字破封！隔空解除 {unsealed.Count} 颗封印珠", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x7CF4FF));
                            }
                        }

                        _fx.PlayTacticalShapeFx(group.Shape, group.Orb, groupCellWorldPts, avgCenter, unsealWorldPts);

                        if (group.Shape == MatchShapeKind.Cross5 && _board.HasShrouded())
                        {
                            var unshrouded = _board.UnshroudAll();
                            if (unshrouded.Count > 0)
                            {
                                _boardView.RefreshOrbStates();
                                for (int u = 0; u < unshrouded.Count; u++)
                                {
                                    Vector2 up = _boardView.WorldPos750Of(unshrouded[u]);
                                    _fx.BurstElement(up.x, up.y, "metal", 9, 270f, 18f, 0.40f);
                                }
                                _fx.SpawnStatusAnnounceFloat($"十字破暗！驱散全盘 {unshrouded.Count} 处暗黑盖布", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE566));
                            }
                        }

                        if ((group.Shape == MatchShapeKind.Cross5 || group.Shape == MatchShapeKind.LShape) && _board.HasCloud())
                        {
                            var clearedCloud = _board.ClearCloud();
                            if (clearedCloud.Count > 0)
                            {
                                _boardView.RefreshOrbStates();
                                for (int u = 0; u < clearedCloud.Count; u++)
                                {
                                    Vector2 up = _boardView.WorldPos750Of(clearedCloud[u]);
                                    _fx.Burst(up.x, up.y, UiTheme.Hex(0xB8F5FF), 7, 220f, 14f, 0.36f, -60f, true);
                                }
                                _fx.SpawnStatusAnnounceFloat("阵形破雾！仙雾云团消散", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x9EF5FF));
                            }
                        }
                    }

                    // ── 灵耀增伤珠「从棋盘一路向上飞射灌注」三段式全视线特效（原地金爆+光柱+「+20%」 → 弧线金焰彗星直灌灵宠槽 & 翼冠总倍率计）──
                    if (group.EnhancedCount > 0 && group.Orb != "poison")
                    {
                        var enhancedPts = new List<Vector2>(group.EnhancedCount);
                        for (int k = 0; k < group.Cells.Count; k++)
                        {
                            var cell = group.Cells[k];
                            if (_board.IsEnhanced(cell.R, cell.C))
                            {
                                enhancedPts.Add(_boardView.WorldPos750Of(cell));
                            }
                        }
                        if (enhancedPts.Count == 0) enhancedPts.Add(avgCenter);

                        var petTargets = new List<(int petIndex, Vector2 slotPos750)>();
                        for (int pi = 0; pi < _ctrl.Team.Count; pi++)
                        {
                            var tp = _ctrl.Team[pi];
                            if (tp.Def.Element == group.Orb || (!string.IsNullOrEmpty(tp.SubElement) && tp.SubElement == group.Orb))
                            {
                                petTargets.Add((pi, _petBar.SlotPos750(pi)));
                            }
                        }
                        if (petTargets.Count == 0 && _ctrl.Team.Count > 0)
                        {
                            petTargets.Add((0, _petBar.SlotPos750(0)));
                        }

                        bool showBannerFloat = !showedStarOrbFloatThisTurn;
                        showedStarOrbFloatThisTurn = true;
                        int pct = group.EnhancedCount * 20;

                        string surgeOrbEl = group.Orb;
                        _fx.LaunchEnhancedOrbSurge(
                            enhancedPts,
                            petTargets,
                            _hud.GetMasterMultCenter750(),
                            totalBonusPct: pct,
                            showCrestBannerFloat: showBannerFloat,
                            onPetImpact: idx => _petBar.PulseEnhancedPowerImpact(idx, surgeOrbEl),
                            onCrestImpact: () => _hud.PulseStarSurgeImpact(surgeOrbEl),
                            animSpeed: AnimSpeed,
                            orbElement: surgeOrbEl);

                        if (PlayerData.Instance.IsTutorialDone("dragHint")
                            && !PlayerData.Instance.IsTutorialDone("starOrbHint")
                            && _guideLayer != null)
                        {
                            PlayerData.Instance.MarkTutorialDone("starOrbHint");
                            try
                            {
                                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                                int bonusPct = (int)Math.Round(LeaderArchetypeEngine.EnhancedOrbBonusPerOrb * 100.0);
                                GuideOverlays.ShowAutoFadeCoachBubble(_guideLayer, $"消除带环<color=#A82814>【灵耀珠】</color>，伤害 +{bonusPct}%！", bottomOffset: coachBottom, durationSec: 8.0f);
                            }
                            catch (Exception ex)
                            {
                                Debug.LogWarning($"[BattleView] starOrbHint bubble skipped: {ex.Message}");
                            }
                        }
                    }

                    // ── 巨型中央总倍率核爆计（翼冠 + 分色皇冠/星耀筹码）+ 队长皇冠跳动 + Combo Fever 光晕 + PAD 宠栏实伤跳数 ──
                    var stepPreview = _ctrl.EstimateLiveMultiplierPreview(groupsSoFar);
                    _hud.ShowMasterMultiplier(runningCombo, stepPreview.TotalMultiplier, stepPreview.Breakdown,
                        isLiveDrag: false, punch: true, chips: stepPreview.Chips);
                    if (stepPreview.LeaderVerdict != null && (stepPreview.LeaderVerdict.MainTriggered || stepPreview.LeaderVerdict.CoTriggered))
                    {
                        _petBar.PulseLeaderCrowns(stepPreview.LeaderVerdict.MainTriggered, stepPreview.LeaderVerdict.CoTriggered);
                    }
                    int feverLv = stepPreview.TotalMultiplier >= 8.0 || runningCombo >= 7 ? 2
                        : (stepPreview.TotalMultiplier >= 3.0 || runningCombo >= 4 ? 1 : 0);
                    _boardView.SetFeverLevel(feverLv);

                    for (int pi = 0; pi < _ctrl.Team.Count; pi++)
                    {
                        var (estAtk, petMult) = _ctrl.EstimatePetRollingAttack(pi, groupsSoFar, runningCombo);
                        if (estAtk > 0)
                        {
                            _petBar.SetPetRollingAttack(pi, estAtk, petMult);
                        }
                    }

                    // 播该组弹大→缩隐动画（与节拍并行）
                    StartCoroutine(_boardView.PlayClearGroupRoutine(group.Cells));

                    float beat = (BattleLayoutMetrics.ComboBeat(runningCombo) + BattleLayoutMetrics.ComboMilestoneHold(runningCombo)) / AnimSpeed;
                    yield return new WaitForSeconds(beat);
                }

                // 严格屏障：等待本波最后一组消除缩隐协程收尾（至少保留短促视觉留白，最长上限 1.45× 消除时长防极端掉帧卡死），
                // 配合 BattleBoardView._visualGen 代次校验，彻底杜绝高连击或低帧抖动下旧协程在补珠后把新珠误隐藏！
                float clearTailWait = 0f;
                float minTailHold = (BattleLayoutMetrics.AnimOrbClear * 0.22f) / AnimSpeed;
                float maxTailWait = Mathf.Max(0.18f, (BattleLayoutMetrics.AnimOrbClear * 1.45f) / AnimSpeed);
                while ((_boardView.HasActiveClearAnimations || clearTailWait < minTailHold) && clearTailWait < maxTailWait)
                {
                    clearTailWait += Time.deltaTime;
                    yield return null;
                }
                _boardView.DimPreviousBoardComboStamps();
                _board.ClearCells(waveClearedCells);
                var moves = _board.Collapse();
                yield return _boardView.PlayFallRoutine(moves);
                waveIdx++;
            }

            // 0 消保护（新手关不扣回合；非新手关跳过 ResolveTurn，直入敌方行动，保住复仇层数且不白嫖回血）
            if (allGroups.Count == 0)
            {
                _boardView.ClearBoardComboStamps();
                _boardView.SetAttackFocusDim(false);
                _comboDisplay.Hide(false);
                _hud.HideMasterMultiplier();
                _boardView.SetFeverLevel(0);
                _dragHint?.NotifyFruitless();
                if (_ctrl.NoviceMercy)
                {
                    _noviceFruitlessStreak++;
                    _ctrl.RefundFruitlessTurn();
                    AnalyticsService.Instance.TrackNoviceFruitlessDrag(_ctrl.Stage.Id, _ctrl.TurnsUsed);
                    _hud.RefreshStageHeader();
                    if (_noviceFruitlessStreak >= 2 && (_dragHint == null || !_dragHint.IsActive))
                    {
                        SpawnDragHint(BattleDragHintMode.Rescue);
                        AnalyticsService.Instance.TrackTutorialStep("rescue_drag_hint_shown", new Dictionary<string, object>
                        {
                            ["stage_id"] = _ctrl.Stage.Id,
                            ["streak"] = _noviceFruitlessStreak,
                        });
                    }
                    UiKit.ShowToast("未形成三连消除（新手保护：不扣回合，按住可多拖几格！）");
                    _busy = false;
                    yield break;
                }
                _ctrl.BeginEnemyTurn();
                yield return EnemyPhaseRoutine();
                yield break;
            }

            _noviceFruitlessStreak = 0;
            if (_dragHint != null && _dragHint.IsActive)
            {
                var activeMode = _dragHint.Mode;
                if (activeMode == BattleDragHintMode.FirstMatch)
                {
                    PlayerData.Instance.MarkTutorialDone("dragHint");
                    _dragHint.Dismiss("matched");
                    _dragHint = null;
                    AnalyticsService.Instance.TrackTutorialStep("first_match", new Dictionary<string, object>
                    {
                        ["level_name"] = _ctrl.Stage.Id,
                    });
                }
                else if (activeMode == BattleDragHintMode.FreeDragCombo)
                {
                    PlayerData.Instance.MarkTutorialDone("freeDragHint");
                    _suppressRouteHintForTutorial = false;
                    _dragHint.Dismiss("free_drag_matched");
                    _dragHint = null;
                    AnalyticsService.Instance.TrackTutorialStep("free_drag_completed", new Dictionary<string, object>
                    {
                        ["level_name"] = _ctrl.Stage.Id,
                        ["combo"] = allGroups.Count,
                    });
                }
                else
                {
                    _dragHint.Dismiss("rescue_matched");
                    _dragHint = null;
                }
            }
            else if (!PlayerData.Instance.IsTutorialDone("dragHint"))
            {
                PlayerData.Instance.MarkTutorialDone("dragHint");
                AnalyticsService.Instance.TrackTutorialStep("first_match", new Dictionary<string, object>
                {
                    ["level_name"] = _ctrl.Stage.Id,
                });
            }

            // ── Phase 2: 伤害结算 + 连击加算跳段演出 + 回血/毒反噬 + 宠物错峰冲刺与 UR 副属性双打点 + 多色真伤追打 ──
            var res = _ctrl.ResolveTurn(allGroups);
            _cupTotalCombos += Math.Max(0, res.Combo);
            if (res.TriggeredShapes != null) _cupSpecialShapes += res.TriggeredShapes.Count;
            if (res.BonusCombo > 0)
            {
                if (res.BonusCombo >= 2)
                {
                    _fx.SpawnStatusAnnounceFloat($"+{res.BonusCombo} 连击!", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE466));
                }
                for (int c = res.BaseCombo + 1; c <= res.Combo; c++)
                {
                    if (c > _maxCombo) _maxCombo = c;
                    _comboDisplay.Show(c);
                    AudioManager.PlayComboHit(c);
                    if (BattleLayoutMetrics.IsComboMilestone(c))
                    {
                        AudioManager.PlayComboMilestone(c, BattleLayoutMetrics.GetComboTier(c));
                    }
                    _hud.ShowMasterMultiplier(c, res.DisplayTotalMultiplier, res.DisplayMultiplierBreakdown,
                        isLiveDrag: false, punch: true, chips: res.DisplayChips);
                    yield return new WaitForSeconds(0.13f / AnimSpeed);
                }
            }
            _petBar.RefreshSkills();
            _hud.SetGateShortfall(res.GateUnmet);
            _hud.ShowMasterMultiplier(res.Combo, res.DisplayTotalMultiplier, res.DisplayMultiplierBreakdown,
                isLiveDrag: false, punch: false, chips: res.DisplayChips);
            if (res.LeaderVerdict != null && (res.LeaderVerdict.MainTriggered || res.LeaderVerdict.CoTriggered))
            {
                _petBar.PulseLeaderCrowns(res.LeaderVerdict.MainTriggered, res.LeaderVerdict.CoTriggered);
            }
            _comboDisplay.Hide(false);
            _boardView.ClearBoardComboStamps();

            // ── Phase 2A（第二幕）: PAD 级「全盘柔暗聚光 → 队长总倍率核爆冲顶 → 光脉灌注灵宠卡槽滚涨实伤」仪式拍！ ──
            if (res.Attacks.Count > 0)
            {
                _boardView.SetAttackFocusDim(true);
                _hud.TriggerMultiplierDetonation(res.DisplayTotalMultiplier, res.Combo);
                var lockedMainPet = new HashSet<int>();
                var infusionTargets = new List<(int petIndex, Vector2 slotPos750, string element)>(res.Attacks.Count);
                for (int a = 0; a < res.Attacks.Count; a++)
                {
                    var atkLock = res.Attacks[a];
                    if (atkLock.IsSubElement || !lockedMainPet.Add(atkLock.PetIndex)) continue;
                    _petBar.TriggerPetBarDetonation(
                        atkLock.PetIndex, res.DisplayTotalMultiplier, atkLock.Damage, atkLock.Counter,
                        atkLock.IsCrit, atkLock.Voided, atkLock.AbsorbedByDamageShield);
                    infusionTargets.Add((atkLock.PetIndex, _petBar.SlotPos750(atkLock.PetIndex), atkLock.Element));
                }
                if (infusionTargets.Count > 0 && (res.DisplayTotalMultiplier >= 1.5 || res.Combo >= 2))
                {
                    _fx.LaunchMultiplierInfusionPulses(_hud.GetMasterMultCenter750(), infusionTargets, AnimSpeed);
                }
                if (res.DisplayTotalMultiplier >= 2.0 || res.Combo >= 3)
                {
                    AudioManager.PlayComboHit(Math.Min(12, res.Combo + 1));
                    PlatformService.VibrateShort(res.DisplayTotalMultiplier >= 8.0 ? "medium" : "light");
                    yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(CombatCadenceMath.LeaderDetonationHoldSec, AnimSpeed, 0.24f));
                }
                else
                {
                    // 即便 1~2 连也留出清晰的抬头扫视与宠栏数值锁定拍，避免刚转完珠还没看清就瞬间开打
                    yield return new WaitForSeconds(CombatCadenceMath.ScaleDur(0.30f, AnimSpeed, 0.16f));
                }
                // 爆倍仪式定格结束、灵宠即将冲锋出招瞬间丝滑淡隐上方倍率，让出 100% 干净战区观赏逐宠演出！
                _hud.FadeOutMasterMultiplier(0.18f / AnimSpeed);
            }

            // 1-1~1-3 连击/克制即时小灵教学（1:1 battleCoach.ts；1-1 两步转珠教学未完成前暂缓，严防双气泡重叠！）
            bool suppressCoachFor1_1Tutor = _ctrl.Stage != null && _ctrl.Stage.Id == "stage_1_1" && !PlayerData.Instance.IsTutorialDone("freeDragHint");
            if (_coach != null && _guideLayer != null && !suppressCoachFor1_1Tutor)
            {
                var matchedOrbs = new HashSet<string>();
                for (int i = 0; i < allGroups.Count; i++) matchedOrbs.Add(allGroups[i].Orb);
                var coachLine = _coach.EvaluateTurn(_ctrl.Stage, res.Combo, matchedOrbs, _ctrl.Enemy.Def.Element);
                if (coachLine.HasValue)
                {
                    var cl = coachLine.Value;
                    PlayerData.Instance.MarkTutorialDone(cl.flag);
                    AnalyticsService.Instance.TrackTutorialStep("coach_hint", new Dictionary<string, object>
                    {
                        ["topic"] = cl.topic,
                        ["kind"] = cl.kind,
                    });
                    try
                    {
                        float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                        GuideOverlays.ShowAutoFadeCoachBubble(_guideLayer, cl.text, bottomOffset: coachBottom, durationSec: 8.0f);
                    }
                    catch (Exception ex)
                    {
                        Debug.LogWarning($"[BattleView] coach bubble skipped: {ex.Message}");
                    }
                }
            }

            if (res.AnyGateBroken)
            {
                AudioManager.PlayGateBroken();
                string gateBreakMsg = (res.PiercedVoidBySkill && res.PiercedAbsorbBySkill)
                    ? "双贯通破盾！无视伤害无效与属性吸收"
                    : (res.PiercedVoidBySkill
                        ? "主动贯通！击穿伤害无效盾！"
                        : (res.PiercedAbsorbBySkill ? "破除吸收！属性全额命中！" : "破盾成功！"));
                _fx.SpawnStatusAnnounceFloat(gateBreakMsg, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x8BE78B));
            }
            if (_ctrl.BossShieldBrokenThisTurn > 0)
            {
                AudioManager.PlayGateBroken();
                _hud.RefreshStatusIcons();
                _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0x78ECFF), 18, 360f, 16f, 0.42f, 140f, true);
                string shMsg = _ctrl.BossShieldFullyShattered
                    ? "碎盾成功！首领陷入 +35% 破盾易伤"
                    : $"击破晶盾 -{_ctrl.BossShieldBrokenThisTurn}（剩余 {_ctrl.BossCrystalShields} 层）";
                _fx.SpawnStatusAnnounceFloat(shMsg, _L.StatusAnnounceX, _L.StatusAnnounceY,
                    _ctrl.BossShieldFullyShattered ? UiTheme.Hex(0xFFE070) : UiTheme.Hex(0x86F4FF));
            }

            if (res.GateUnmet != null && res.GateUnmet.Count > 0)
            {
                var u = res.GateUnmet[0];
                string msg = u.Kind == "elementGate"
                    ? $"五行阵盾未破！首消需 {u.Need} 种属性（本次 {u.Actual}）"
                    : $"连锁盾未破！首消需 {u.Need} 连（本次 {u.Actual}）";
                _fx.SpawnStatusAnnounceFloat(msg, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFD54F));
                yield return new WaitForSeconds(0.45f);
            }

            if (res.HeartCrossTriggered)
            {
                _hud.RefreshStatusIcons();
                _fx.SpawnFloat($"十字铁壁 -{(int)Math.Round(Formulas.HeartCrossDamageReduction * 100.0)}%", _L.HeroAnnounceX, _L.HeroAnnounceY, UiTheme.Hex(0x6EE7B7), 0.96f);
            }
            else if (res.LeaderVerdict != null && res.LeaderVerdict.ExtraDamageReduction > 0.0)
            {
                _hud.RefreshStatusIcons();
            }

            if (res.Heal > 0)
            {
                int actualHeal = _ctrl.ApplyHeal(res.Heal);
                if (actualHeal > 0)
                {
                    AudioManager.PlayHeal();
                    _hud.PlayHeroHealFx(actualHeal, _fx);
                    yield return new WaitForSeconds(BattleLayoutMetrics.AnimAttackGap / AnimSpeed);
                }
            }

            // 毒珠反噬自伤（穿透护盾直扣血量，可被心十字/队长减伤缓和）
            if (res.PoisonSelfDamage > 0)
            {
                var pHit = _ctrl.ApplyPoisonSelfDamage(res.PoisonSelfDamage);
                if (pHit.damage > 0)
                {
                    AudioManager.PlaySfx("dot_tick", 0.72f);
                    _hud.RefreshHeroHp();
                    _hud.FlashHeroHpBar(damage: true);
                    _fx.Flash(UiTheme.Hex(0x9E42F5), 0.20f, 0.30f);
                    _fx.SpawnHeroHitFloat($"毒珠 -{pHit.damage}", BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY - 30f, shield: false, heavy: false);
                    yield return new WaitForSeconds(0.28f / AnimSpeed);
                    if (pHit.heroDead)
                    {
                        _hud.HideMasterMultiplier();
                        _boardView.SetFeverLevel(0);
                        _petBar.ClearAllRollingMultipliers();
                        yield return PresentDefeatAfterHitRoutine();
                        yield break;
                    }
                }
            }

            bool enemyDied = false;
            bool showedMassAttackFloat = false;
            int appliedDamage = 0;
            var appliedAttacks = new List<PetAttackEvent>();
            int activeVolleys = 0;
            int predictedHp = 0;
            for (int e = 0; e < _ctrl.Enemies.Count; e++) predictedHp += Math.Max(0, _ctrl.Enemies[e].Hp);

            // 高连神威 / 10连+「天元破界」全屏特写终结技演出（10+连 或 7+连首领斩杀触发专属天元斜斩！）
            if (res.Combo >= 7 && res.Attacks.Count > 0)
            {
                int totalTurnEst = res.AutoFollowUpTrueDamage;
                for (int a = 0; a < res.Attacks.Count; a++) totalTurnEst += res.Attacks[a].Damage;
                bool isBossKillBlow = _ctrl.Stage.IsBoss && !_ctrl.IsMultiEnemyWave
                    && _ctrl.WaveIndex == _ctrl.TotalWaves - 1
                    && predictedHp > 0 && totalTurnEst >= predictedHp
                    && _ctrl.Statuses.Get("enemy", "undying") == null;
                bool triggerZenithCutin = res.Combo >= 10 || isBossKillBlow;
                if (triggerZenithCutin)
                {
                    AudioManager.PlayComboAnnouncerVoice(res.Combo);
                    var leadPet = _ctrl.Team.Count > 0 ? _ctrl.Team[0] : null;
                    string leadName = leadPet?.Def?.Name ?? "队长灵宠";
                    string leadEl = leadPet?.Def?.Element ?? "metal";
                    string leadSkin = leadPet?.Def != null ? PlayerData.Instance.EffectiveSkinOf(leadPet.Def.Id) : null;
                    string leadPortrait = leadPet?.Def != null
                        ? AssetLoader.PetShowcasePath(leadPet.Def.Id, leadPet.Star, leadSkin)
                        : null;
                    yield return _fx.PlayZenithFinisherRoutine(res.Combo, leadName, leadEl, leadPortrait, isBossKillBlow, AnimSpeed);
                }
                else
                {
                    // 保留高连语音 + 金闪 + 震屏层次，不再在怪物头顶叠加冗余大字干扰主伤害可读性！
                    AudioManager.PlayComboAnnouncerVoice(res.Combo);
                    _fx.Flash(UiTheme.Hex(0xFFD452), 0.18f, 0.22f);
                    _fx.ShakeMedium();
                    PlatformService.VibrateShort("medium");
                }
            }
            var petLandedDmg = new Dictionary<int, int>();
            var petLandedCrit = new Dictionary<int, bool>();

            for (int i = 0; i < res.Attacks.Count; i++)
            {
                if (enemyDied) break;
                var atk = res.Attacks[i];
                int orderIdx = i;
                int hitCount = res.Attacks.Count;

                appliedDamage += atk.Damage;
                appliedAttacks.Add(atk);

                int estDeal = atk.IsMassAttack && _ctrl.IsMultiEnemyWave ? atk.Damage * Math.Max(1, _ctrl.AliveEnemyCount) : atk.Damage;
                bool willLikelyKill = !_ctrl.IsMultiEnemyWave && predictedHp > 0 && predictedHp - estDeal <= 0 && _ctrl.Statuses.Get("enemy", "undying") == null;
                predictedHp = Math.Max(0, predictedHp - estDeal);

                if (atk.IsMassAttack && _ctrl.IsMultiEnemyWave && !showedMassAttackFloat)
                {
                    showedMassAttackFloat = true;
                }

                // 本拍出手聚光灯：立刻点亮当前灵宠卡槽，将「卡槽数字 → 战场灵宠出招 → 怪物受击飘字」锁成一条因果直线！
                _petBar.PulseActiveAttackerSlot(atk.PetIndex, atk.Element, atk.IsCrit);

                bool currentStrikeImpacted = false;
                float strikeLaunchTime = Time.unscaledTime;
                float strikeImpactTime = -1f;
                activeVolleys++;
                StartCoroutine(PlaySinglePetAttackRoutine(atk, orderIdx, hitCount, res.Combo,
                    onImpact: () =>
                    {
                        currentStrikeImpacted = true;
                        strikeImpactTime = Time.unscaledTime;
                        if (enemyDied) return;
                        int prevDmg = petLandedDmg.TryGetValue(atk.PetIndex, out int pdVal) ? pdVal : 0;
                        bool prevCrit = petLandedCrit.TryGetValue(atk.PetIndex, out bool pcVal) && pcVal;
                        int cumDmg = prevDmg + atk.Damage;
                        bool anyCrit = prevCrit || atk.IsCrit;
                        petLandedDmg[atk.PetIndex] = cumDmg;
                        petLandedCrit[atk.PetIndex] = anyCrit;
                        _petBar.ConfirmPetStrikeLanded(
                            atk.PetIndex, cumDmg, anyCrit, atk.Counter, atk.Voided, atk.AbsorbedByDamageShield);

                        if (atk.AbsorbedByDamageShield)
                        {
                            int healedAmt = _ctrl.ApplyDamageAbsorbHeal(atk.Damage);
                            _hud.RefreshEnemyHp();
                            AudioManager.PlayHeal();
                            _fx.SpawnFloat($"伤害吸收 +{Math.Max(1, healedAmt)}!", _L.EnemyCenterX, _L.EnemyCenterY - 46f, UiTheme.Hex(0x78FFB8), 1.22f);
                            return;
                        }
                        int hpBeforeKill = _ctrl.HeroHp;
                        int targetBefore = _ctrl.TargetEnemyIndex;
                        var hits = _ctrl.ApplyPetAttackWithTargets(atk.Damage, atk.IsMassAttack, atk.PetIndex, atk.IsSubElement);
                        bool dead = _ctrl.AllEnemiesDead;
                        if (dead && _ctrl.HeroHp > hpBeforeKill) _hud.RefreshHeroHp();
                        if (_ctrl.BossPhase2JustTriggered)
                        {
                            _hud.RefreshStatusIcons();
                        }
                        if (_ctrl.UndyingTriggered)
                        {
                            _ctrl.UndyingTriggered = false;
                            _fx.SpawnStatusAnnounceFloat("敌人触发【不灭】保留 1 血！", _L.EnemyCenterX, _L.EnemyCenterY - 70f, UiTheme.Hex(0xFF8A80));
                        }
                        // 多目标 5+ 珠全体群攻：先扫出横贯全敌的属性群攻光弧，再按 0.09s 涟漪节奏逐怪爆字，彻底消除「单攻莫名连出 3 个数字」的错觉！
                        if (_ctrl.IsMultiEnemyWave && _arenaStage != null && hits.Count > 1)
                        {
                            Vector2 primaryHitPt = _arenaStage.GetEnemyImpactPos750(targetBefore);
                            var extraTargets = new List<Vector2>(hits.Count - 1);
                            var extraHits = new List<(int enemyIdx, int dmg, Vector2 pos)>(hits.Count - 1);
                            for (int hi = 0; hi < hits.Count; hi++)
                            {
                                var h = hits[hi];
                                if (h.EnemyIndex == targetBefore) continue;
                                Vector2 ep = _arenaStage.GetEnemyImpactPos750(h.EnemyIndex);
                                extraTargets.Add(ep);
                                extraHits.Add((h.EnemyIndex, h.Damage, ep));
                            }
                            if (extraHits.Count > 0)
                            {
                                _fx.PlayMassAttackSweepVfx(primaryHitPt, extraTargets, atk.Element, AnimSpeed);
                                StartCoroutine(PlayMassSecondaryHitsRoutine(
                                    extraHits, atk.Element, atk.IsCrit, atk.Counter, orderIdx, hitCount,
                                    res.Combo, atk.Voided, atk.Pierced, atk.IsSubElement));
                            }
                        }
                        if (_ctrl.IsMultiEnemyWave)
                        {
                            bool switched = _ctrl.TargetEnemyIndex != targetBefore;
                            _arenaStage?.SyncEnemySquadState(punchReticle: switched);
                            if (switched) _hud.RefreshEnemyTargetSwitch();
                            else _hud.RefreshEnemyHp();
                        }
                        if (dead) enemyDied = true;
                    },
                    onDone: () => activeVolleys--));

                if (willLikelyKill) break;
                if (i < res.Attacks.Count - 1)
                {
                    var nextAtk = res.Attacks[i + 1];
                    float nextDelay = CombatCadenceMath.ComputeNextStrikeDelaySec(
                        atk.IsSubElement, nextAtk.IsSubElement,
                        res.Attacks.Count, res.Combo, AnimSpeed);
                    yield return new WaitForSeconds(nextDelay);

                    // 全段通用真·一宠一拍命中闸门（主攻→主攻、主攻→UR副属、副属→副属全覆盖！）：
                    // 确保上一只宠已实打实命中落字并留足清晰阅读呼吸拍（1× 0.34s+顿帧，2× 等比加速），
                    // 彻底消灭两只宠或副属追击同时落地堆出三个莫名数字的混乱感！
                    if (!enemyDied)
                    {
                        float maxImpactWait = CombatCadenceMath.ScaleDur(0.62f, AnimSpeed, 0.26f);
                        float impactWait = 0f;
                        while (!currentStrikeImpacted && !enemyDied && impactWait < maxImpactWait)
                        {
                            impactWait += Time.deltaTime;
                            yield return null;
                        }
                        if (currentStrikeImpacted && !enemyDied)
                        {
                            float baseReadBeat = nextAtk.IsSubElement
                                ? CombatCadenceMath.SubPostImpactReadBeatSec
                                : CombatCadenceMath.PostImpactReadBeatSec;
                            float minPostImpact = baseReadBeat / AnimSpeed;
                            float hitStopExtra = CombatCadenceMath.ComputeHitStopSec(atk.IsCrit, atk.Counter, AnimSpeed);
                            float elapsedSinceImpact = strikeImpactTime > 0f ? (Time.unscaledTime - strikeImpactTime) : (Time.unscaledTime - strikeLaunchTime);
                            float remainBeat = (minPostImpact + hitStopExtra) - elapsedSinceImpact;
                            if (remainBeat > 0.01f)
                            {
                                yield return new WaitForSeconds(remainBeat);
                            }
                        }
                    }
                }
            }

            // 等待全部在途属性刃命中敌人（一宠一拍精确落点，零重叠糊屏！）
            float waitGuard = 0f;
            while (activeVolleys > 0 && waitGuard < 6.0f)
            {
                waitGuard += Time.deltaTime;
                yield return null;
            }
            _petBar.ClearAttackSpotlight();

            // ── 五行追打流固定真伤追击（先留足 0.30s 末宠阅读拍再降下鎏金追雷，与常规攻击清清楚楚分开！） ──
            if (!enemyDied && res.AutoFollowUpTrueDamage > 0 && !_ctrl.AllEnemiesDead)
            {
                yield return new WaitForSeconds(0.30f / AnimSpeed);
                int fuaDmg = res.AutoFollowUpTrueDamage;
                appliedDamage += fuaDmg;
                enemyDied = _ctrl.ApplyAutoFollowUpTrueDamage(fuaDmg);
                AudioManager.PlayAttackCrit();
                PlatformService.VibrateShort("medium");
                Vector2 hitPt = _arenaStage != null ? _arenaStage.GetEnemyImpactPos750() : new Vector2(_L.EnemyCenterX, _L.EnemyCenterY);
                _hud.PlayEnemyHit(_fx, "metal", fuaDmg, forceStrong: true);
                _arenaStage?.SyncEnemySquadState(punchReticle: false);
                _hud.RefreshEnemyHp();
                if (_arenaStage?.FxUber != null)
                    _arenaStage.FxUber.PlayFollowUpThunderStrike(hitPt, _fx);
                else
                    _fx.BurstElement(hitPt.x, hitPt.y, "metal", 16, 360f, 20f, 0.44f);
                _fx.SpawnFloat($"追打真伤 -{fuaDmg}!", BattleLayoutMetrics.LogicW * 0.5f, _L.EnemyCenterY - 24f, UiTheme.Hex(0xFFE866), 1.32f);
                yield return new WaitForSeconds(0.22f / AnimSpeed);
            }

            _hud.HideMasterMultiplier();
            _boardView.SetFeverLevel(0);
            if (appliedDamage > _cupMaxTurnDamage) _cupMaxTurnDamage = appliedDamage;

            var petSummaries = BuildTurnPetSummaries(appliedAttacks);

            if (enemyDied)
            {
                _boardView.SetAttackFocusDim(false);
                _petBar.ClearAllRollingMultipliers();
                yield return HandleEnemyDefeatedRoutine(appliedDamage, res.Combo, appliedAttacks.Count, petSummaries, res.DisplayMultiplierBreakdown);
                yield break;
            }

            // Milestone 8 + Sprint 4A: 首领 50% 超根性锁血二阶段碎盾狂暴过场 + 动态音乐提速变奏 + 赤焰升温氛围
            if (_ctrl.BossPhase2JustTriggered && _ctrl.Enemy != null && _ctrl.Enemy.Hp > 0)
            {
                _petBar.ClearAllRollingMultipliers();
                _ctrl.BossPhase2JustTriggered = false;
                AudioManager.PlayBossPhaseBreakClimax();
                _fx.Flash(UiTheme.Hex(0xE02840), 0.34f, 0.32f);
                _fx.SpawnStatusAnnounceFloat("首领二阶段狂暴 · 灵压暴走！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFF826C));
                yield return _fx.PlayBossPhaseBreakRoutine(_ctrl.Enemy.Def?.Name, _ctrl.Enemy.Def?.Element, AnimSpeed);
                _board.SpawnThorn(2);
                _board.ApplyRandomCloud2x2(2);
                _boardView.RefreshOrbStates();
                _hud.RefreshEnemyHp(snap: true);
                _hud.RefreshStatusIcons();
                SyncRouteHintButtonState();
            }

            // 反击态判定
            if (appliedAttacks.Count > 0)
            {
                var cs = _ctrl.ApplyCounterStrike(appliedAttacks.Count);
                if (cs.HasValue && (cs.Value.damage > 0 || cs.Value.absorbed > 0))
                {
                    _petBar.ClearAllRollingMultipliers();
                    _fx.SpawnFloat($"反击！{appliedAttacks.Count} 次出手", _L.EnemyCenterX, _L.EnemyCenterY - 40f, UiTheme.Hex(0xFF8A65), 1.15f);
                    yield return _hud.PlayEnemyAttackRoutine(_fx, heavy: true, () =>
                        PresentHeroHit(_ctrl.Enemy.Def.Element, cs.Value.damage, cs.Value.absorbed, true),
                        hitShield: cs.Value.absorbed > 0);
                    if (cs.Value.heroDead)
                    {
                        yield return PresentDefeatAfterHitRoutine();
                        yield break;
                    }
                }
            }

            // 第四幕（非击杀）：末宠落字与血条扣段看清后，中央总伤害里程表飙升 + 卡槽无缝保留实伤并点亮 MVP 宠！
            if (appliedDamage > 0 && (appliedAttacks.Count >= 2 || res.AutoFollowUpTrueDamage > 0))
            {
                yield return new WaitForSeconds(BattleLayoutMetrics.AnimTurnTotalLeadIn / AnimSpeed);
                int mvpPetIdx = -1;
                int mvpMaxDmg = 0;
                foreach (var kv in petLandedDmg)
                {
                    if (kv.Value > mvpMaxDmg)
                    {
                        mvpMaxDmg = kv.Value;
                        mvpPetIdx = kv.Key;
                    }
                }
                if (mvpPetIdx >= 0) _petBar.HighlightTurnMvpSlot(mvpPetIdx);
                _fx.ShowTurnTotalDamage(appliedDamage, res.Combo, appliedAttacks.Count,
                    BattleLayoutMetrics.LogicW * 0.52f, _L.EnemyCenterY - 16f, _ctrl.Enemy.MaxHp,
                    petSummaries, causalBreakdown: res.DisplayMultiplierBreakdown,
                    animateRoll: true, showPetSlotRecap: false);
                yield return new WaitForSeconds(0.38f / AnimSpeed);
                _petBar.ClearAllRollingMultipliers();
            }
            else if (appliedDamage > 0)
            {
                yield return new WaitForSeconds(0.32f / AnimSpeed);
                _petBar.ClearAllRollingMultipliers();
            }
            else
            {
                _petBar.ClearAllRollingMultipliers();
            }

            // ── Phase 3: 敌人行动回合（先收起棋盘暗幕准备下回合手操） ──
            _boardView.SetAttackFocusDim(false);
            _ctrl.BeginEnemyTurn();
            yield return EnemyPhaseRoutine();
        }

        private string PetAvatarPathForIndex(int petIndex)
        {
            if (_ctrl?.Team == null || petIndex < 0 || petIndex >= _ctrl.Team.Count) return null;
            var pet = _ctrl.Team[petIndex];
            if (pet?.Def == null) return null;
            string skinId = PlayerData.Instance.EffectiveSkinOf(pet.Def.Id);
            return AssetLoader.PetAvatarPath(pet.Def.Id, pet.Star, skinId);
        }

        private IEnumerator PlayMassSecondaryHitsRoutine(
            List<(int enemyIdx, int dmg, Vector2 pos)> extraHits,
            string element,
            bool isCrit,
            int counter,
            int orderIdx,
            int hitCount,
            int combo,
            bool voided,
            bool pierced,
            bool isSubElement)
        {
            float stepSec = 0.09f / AnimSpeed;
            for (int i = 0; i < extraHits.Count; i++)
            {
                yield return new WaitForSeconds(stepSec);
                var eh = extraHits[i];
                _arenaStage?.TriggerEnemyHitAt(eh.enemyIdx, element, isCrit, _fx);
                _fx.SpawnEnemyHitDamage(
                    eh.pos.x, eh.pos.y, element, eh.dmg, isCrit, counter, orderIdx, hitCount,
                    combo: combo, isMultiEnemy: true,
                    voided: voided, pierced: pierced, isSubElement: isSubElement,
                    isMassAttack: true, isMassSecondary: true);
            }
        }

        private IEnumerator PlaySinglePetAttackRoutine(PetAttackEvent atk, int orderIdx, int hitCount, int combo, Action onImpact, Action onDone)
        {
            Vector2 slotPos = _petBar.SlotPos750(atk.PetIndex);
            StartCoroutine(_petBar.DashAttackRoutine(atk.PetIndex, AnimSpeed));
            string petAvatar = PetAvatarPathForIndex(atk.PetIndex);
            bool showMassTag = atk.IsMassAttack && _ctrl.IsMultiEnemyWave && _ctrl.AliveEnemyCount > 1;

            if (_arenaStage != null)
            {
                string petRole = (atk.PetIndex >= 0 && atk.PetIndex < _ctrl.Team.Count)
                    ? _ctrl.Team[atk.PetIndex].Def.Role
                    : null;
                // 直接驱动每只灵宠专属精准锁敌普攻（五行×定位 10 大差异化招式 + UR 副属性真实切系特效 + 全局倍速同步）！
                yield return _arenaStage.PlayPetNormalAttackRoutine(atk.PetIndex, atk.Element, atk.IsCrit, _fx, () =>
                {
                    onImpact?.Invoke();
                    if (atk.AbsorbedByDamageShield) return;
                    if (atk.IsCrit && !atk.Voided) AudioManager.PlayAttackCrit();
                    else AudioManager.PlayAttack();
                    AudioManager.PlayPetDmgHit(atk.IsCrit && !atk.Voided);
                    PlatformService.VibrateShort(atk.IsCrit && !atk.Voided ? "medium" : "light");

                    Vector2 hitPt = _arenaStage.GetEnemyImpactPos750();
                    int impactTier = (atk.Voided || atk.Counter < 0) ? 0
                        : (atk.IsCrit ? 3 : ((atk.Counter > 0 || combo >= 6) ? 2 : 1));
                    _hud.PlayEnemyHit(_fx, atk.Element, atk.Damage, atk.IsCrit && !atk.Voided, impactTier: impactTier);
                    _hud.RefreshEnemyHp();
                    _fx.SpawnEnemyHitDamage(
                        hitPt.x, hitPt.y, atk.Element, atk.Damage, atk.IsCrit, atk.Counter, orderIdx, hitCount,
                        combo: combo, isMultiEnemy: _ctrl.IsMultiEnemyWave,
                        voided: atk.Voided, pierced: atk.Pierced, isSubElement: atk.IsSubElement,
                        petAvatarPath: petAvatar, isMassAttack: showMassTag);
                }, petRole: petRole, isSubElement: atk.IsSubElement, animSpeed: AnimSpeed);
            }
            else
            {
                yield return FinishPetBladeImpactRoutine(new Vector2(slotPos.x, slotPos.y - 60f), atk, orderIdx, hitCount, combo, onImpact, null, petAvatar, showMassTag);
            }
            onDone?.Invoke();
        }

        private IEnumerator FinishPetBladeImpactRoutine(Vector2 launchPos, PetAttackEvent atk, int orderIdx, int hitCount, int combo, Action onImpact, Action onFinished, string petAvatarPath = null, bool showMassTag = false)
        {
            yield return _fx.FireElementBladeVolleyRoutine(
                launchPos.x, launchPos.y,
                _L.EnemyCenterX, _L.EnemyCenterY,
                atk.Element, lane: atk.PetIndex, weight: "basic", crit: atk.IsCrit);

            onImpact?.Invoke();
            if (atk.AbsorbedByDamageShield)
            {
                onFinished?.Invoke();
                yield break;
            }
            if (atk.IsCrit && !atk.Voided) AudioManager.PlayAttackCrit();
            else AudioManager.PlayAttack();
            AudioManager.PlayPetDmgHit(atk.IsCrit && !atk.Voided);
            PlatformService.VibrateShort(atk.IsCrit && !atk.Voided ? "medium" : "light");

            _hud.PlayEnemyHit(_fx, atk.Element, atk.Damage, atk.IsCrit && !atk.Voided);
            _hud.RefreshEnemyHp();
            _fx.SpawnEnemyHitDamage(
                _L.EnemyCenterX, _L.EnemyCenterY, atk.Element, atk.Damage, atk.IsCrit, atk.Counter, orderIdx, hitCount,
                combo: combo, voided: atk.Voided, pierced: atk.Pierced, isSubElement: atk.IsSubElement,
                petAvatarPath: petAvatarPath, isMassAttack: showMassTag);
            onFinished?.Invoke();
        }

        private List<TurnPetDamageSummary> BuildTurnPetSummaries(List<PetAttackEvent> attacks)
        {
            var map = new Dictionary<int, (int dmg, bool crit, string el)>();
            for (int i = 0; i < attacks.Count; i++)
            {
                var a = attacks[i];
                if (map.TryGetValue(a.PetIndex, out var prev))
                    map[a.PetIndex] = (prev.dmg + a.Damage, prev.crit || a.IsCrit, prev.el);
                else
                    map[a.PetIndex] = (a.Damage, a.IsCrit, a.Element);
            }
            var list = new List<TurnPetDamageSummary>();
            foreach (var kv in map)
            {
                Vector2 pos = _petBar.SlotPos750(kv.Key);
                list.Add(new TurnPetDamageSummary
                {
                    SlotIndex = kv.Key,
                    SlotX750 = pos.x,
                    SlotY750 = pos.y,
                    Element = kv.Value.el,
                    Damage = kv.Value.dmg,
                    IsCrit = kv.Value.crit,
                });
            }
            list.Sort((a, b) => a.SlotX750.CompareTo(b.SlotX750));
            return list;
        }

        private IEnumerator EnemyPhaseRoutine()
        {
            if (_ctx.Mode == "practice")
            {
                _ctrl.BeginPlayerTurn();
                _hud.RefreshStageHeader();
                _hud.RefreshStatusIcons();
                _petBar.RefreshSkills();
                _boardView?.SyncAllSprites();
                _busy = false;
                TryShowWave2FreePracticeCoach();
                yield break;
            }
            yield return new WaitForSeconds(BattleLayoutMetrics.AnimEnemyTurnLeadIn / AnimSpeed);

            var act = _ctrl.EnemyAct();
            _hud.RefreshEnemyCd();
            PlayEnemyActionSfx(act.Action);

            switch (act.Action)
            {
                case "attack":
                case "chargedAttack":
                {
                    bool heavy = act.Action == "chargedAttack";
                    yield return _hud.PlayEnemyAttackTelegraphRoutine(_fx, heavy);
                    yield return _hud.PlayEnemyAttackRoutine(_fx, heavy, () =>
                        PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, heavy),
                        hitShield: act.Absorbed > 0);
                    if (act.HeroDead)
                    {
                        yield return PresentDefeatAfterHitRoutine();
                        yield break;
                    }
                    break;
                }
                case "charge":
                {
                    yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, act.SkillName ?? "蓄力", UiTheme.Hex(0xFF5252));
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFF5252), 14, 200f, 14f, BattleLayoutMetrics.AnimChargeWarn, -350f, true);
                    yield return _hud.PlayEnemyPulseRoutine(1.12f, BattleLayoutMetrics.AnimChargeWarn * 0.5f);
                    TryShowBossChargeCoachHint();
                    break;
                }
                case "heal":
                {
                    yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, act.SkillName ?? "回复", UiTheme.Hex(0x8BE78B));
                    _hud.PlayEnemyHealFx(act.Healed, _fx);
                    yield return new WaitForSeconds(0.45f);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackTelegraphRoutine(_fx, false);
                        yield return _hud.PlayEnemyAttackRoutine(_fx, false, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, false),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                case "shield":
                {
                    yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, act.SkillName ?? "护壁", UiTheme.Hex(0xB0C4DE));
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xB0C4DE), 12, 260f, 15f, 0.5f, -150f, true);
                    _fx.SpawnFloat("减伤护壁！", _L.EnemyCenterX, _L.EnemyCenterY - 50f, UiTheme.Hex(0xB0C4DE), 1.2f);
                    _hud.RefreshEnemyCd();
                    _hud.RefreshStatusIcons();
                    yield return new WaitForSeconds(0.45f);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackTelegraphRoutine(_fx, false);
                        yield return _hud.PlayEnemyAttackRoutine(_fx, false, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, false),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                case "sealOrbs":
                {
                    var sealedCells = _board.SealRandom(act.BoardSealCount);
                    if (_ctrl.IsTowerSeason || _ctrl.Stage.EffectiveChapter >= 3)
                    {
                        _board.ShroudRandom(2);
                    }
                    if (_ctrl.IsTowerSeason || _ctrl.Stage.EffectiveChapter >= 5)
                    {
                        _board.AddRouletteRandom(1);
                    }
                    _boardView.RefreshOrbStates();
                    yield return PlayEnemyDebuffRoutine(act.SkillName, $"封印 {sealedCells.Count} 颗珠子！", sealedCells);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, false, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, false),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    TryShowMidBattleSealCoachHint(sealedCells);
                    break;
                }
                case "counterSeal":
                {
                    var sealedCells = !string.IsNullOrEmpty(act.SealedOrb) ? _board.SealByOrb(act.SealedOrb) : new List<BoardCell>();
                    _boardView.RefreshOrbStates();
                    yield return PlayEnemyDebuffRoutine(act.SkillName, $"封印{BalanceDatabase.ElementName(act.SealedOrb)}珠 {sealedCells.Count} 颗！", sealedCells);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, false, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, false),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    TryShowMidBattleSealCoachHint(sealedCells);
                    break;
                }
                case "phaseShift":
                {
                    yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, "转阶段", UiTheme.Hex(0xFFD451));
                    _fx.Flash(UiTheme.Hex(0xFFC447), 0.34f, 0.45f);
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFFD451), 24, 420f, 19f, 0.75f, -90f, true);
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0x9B5CFF), 16, 300f, 15f, 0.90f, -60f, true);
                    _fx.SpawnFloat(act.PhaseLabel ?? "形态变化", _L.EnemyCenterX, _L.EnemyCenterY - 70f, UiTheme.Hex(0xFFD451), 1.7f);
                    _fx.ShakeMedium();
                    PlatformService.VibrateShort("medium");
                    yield return _hud.PlayEnemyPulseRoutine(1.22f, 0.16f);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, true, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, true),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                case "enrage":
                {
                    yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, act.SkillName ?? "狂暴", UiTheme.Hex(0xFF5252));
                    _fx.Flash(UiTheme.Hex(0xFF2D2D), 0.30f, 0.40f);
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFF3030), 18, 360f, 17f, 0.60f, -120f, true);
                    _fx.SpawnFloat("狂暴！攻击大幅提升", _L.EnemyCenterX, _L.EnemyCenterY - 60f, UiTheme.Hex(0xFF5252), 1.35f);
                    _fx.ShakeMedium();
                    _hud.RefreshStatusIcons();
                    yield return _hud.PlayEnemyPulseRoutine(1.18f, 0.16f);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, true, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, true),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                case "skillSeal":
                {
                    string petName = act.SealedPetIndex.HasValue && act.SealedPetIndex.Value < _ctrl.Team.Count
                        ? _ctrl.Team[act.SealedPetIndex.Value].Def.Name : "灵宠";
                    yield return PlayEnemyDebuffRoutine(act.SkillName, $"{petName} 技能被封印！", null);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, false, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, false),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                case "poison":
                case "timeSqueeze":
                case "healBlock":
                case "atkDebuff":
                case "elementAbsorb":
                case "counterStrike":
                case "resolve":
                case "elementGate":
                case "comboGate":
                case "damageVoid":
                case "undying":
                {
                    if (act.Action == "poison" && (_ctrl.IsTowerSeason || _ctrl.Stage.EffectiveChapter >= 2))
                    {
                        _board.SpawnPoison(2);
                        _boardView.RefreshOrbStates();
                    }
                    yield return PlayEnemyDebuffRoutine(act.SkillName, EnemySkillBannerText(act), null);
                    if (act.Damage > 0 || act.Absorbed > 0)
                    {
                        yield return _hud.PlayEnemyAttackRoutine(_fx, true, () =>
                            PresentHeroHit(_ctrl.Enemy.Def.Element, act.Damage, act.Absorbed, true),
                            hitShield: act.Absorbed > 0);
                        if (act.HeroDead) { yield return PresentDefeatAfterHitRoutine(); yield break; }
                    }
                    break;
                }
                default:
                {
                    if (act.StunnedSkip)
                    {
                        _hud.PulseStunSkip();
                        _fx.SpawnFloat("眩晕中", _L.EnemyCenterX, _L.EnemyCenterY - 120f, UiTheme.Hex(0xFFD54F), 1.2f);
                        _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY - 90f, UiTheme.Hex(0xFFD54F), 10, 180f, 13f, 0.55f, -100f, true);
                        yield return new WaitForSeconds(0.55f);
                    }
                    else
                    {
                        yield return new WaitForSeconds(0.20f);
                    }
                    break;
                }
            }

            // 多目标波次：侧翼存活敌怪同步倒计时突袭 / 愈灵群疗演出
            if (act.SquadStrikes != null && act.SquadStrikes.Count > 0 && _ctrl.HeroHp > 0)
            {
                for (int si = 0; si < act.SquadStrikes.Count; si++)
                {
                    var st = act.SquadStrikes[si];
                    if (st.ActionKind == "squadHeal")
                    {
                        if (_arenaStage != null)
                        {
                            yield return _arenaStage.PlayFlankerHealRoutine(st.EnemyIndex, st.HealedAmount, _fx);
                        }
                        else
                        {
                            _fx.SpawnFloat(st.HealedAmount > 0 ? $"灵愈守护 +{st.HealedAmount}" : "灵愈守护", _L.EnemyCenterX, _L.EnemyCenterY - 50f, UiTheme.Hex(0x8CF8B8), 1.15f);
                            yield return new WaitForSeconds(0.28f / AnimSpeed);
                        }
                        _hud.RefreshEnemyHp();
                        continue;
                    }
                    if (st.Damage <= 0 && st.Absorbed <= 0) continue;
                    if (_arenaStage != null)
                    {
                        yield return _arenaStage.PlayFlankerAttackRoutine(st.EnemyIndex, st.Element, () =>
                            PresentHeroHit(st.Element, st.Damage, st.Absorbed, heavy: false),
                            hitShield: st.Absorbed > 0);
                    }
                    else
                    {
                        PresentHeroHit(st.Element, st.Damage, st.Absorbed, heavy: false);
                        yield return new WaitForSeconds(0.24f / AnimSpeed);
                    }
                    if (st.HeroDead || _ctrl.HeroHp <= 0)
                    {
                        yield return PresentDefeatAfterHitRoutine();
                        yield break;
                    }
                }
            }
            _arenaStage?.SyncEnemySquadState(punchReticle: false);

            // DoT 结算（灼烧 / 中毒）
            if (act.DotTicks != null && act.DotTicks.Count > 0)
            {
                yield return new WaitForSeconds(0.18f);
                _hud.RefreshStatusIcons();
                for (int i = 0; i < act.DotTicks.Count; i++)
                {
                    var tick = act.DotTicks[i];
                    if (tick.Amount <= 0) continue;
                    AudioManager.PlaySfx("dot_tick", 0.45f);
                    if (tick.Owner == "enemy")
                    {
                        _hud.PulseEnemyDotTint();
                        _fx.SpawnFloat($"灼烧 -{tick.Amount}", _L.EnemyCenterX, _L.EnemyCenterY - 40f, UiTheme.Hex(0xFF7A5C), 1.1f);
                        _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFF7A5C), 8, 220f, 12f, 0.4f, -120f, true);
                        _hud.RefreshEnemyHp();
                        yield return new WaitForSeconds(0.32f);
                    }
                    else
                    {
                        _fx.SpawnHeroDotFloat(tick.Amount, BattleLayoutMetrics.BoardMarginX + 52f, _L.TeamStatusIconY - 8f);
                        _fx.Burst(BattleLayoutMetrics.BoardMarginX + 52f, _L.TeamStatusIconY, UiTheme.Hex(0xC06CF0), 6, 160f, 10f, 0.35f, -80f, true);
                        _hud.RefreshHeroHp();
                        yield return new WaitForSeconds(0.28f);
                    }
                }
            }

            if (act.HeroDead || _ctrl.HeroHp <= 0)
            {
                yield return PresentDefeatAfterHitRoutine();
                yield break;
            }
            if (_ctrl.AllEnemiesDead)
            {
                yield return HandleEnemyDefeatedRoutine(0, 0, 0, null);
                yield break;
            }

            if (_board != null && _board.TickCloudTurn())
            {
                _boardView?.RefreshOrbStates();
            }
            _ctrl.BeginPlayerTurn();
            _hud.RefreshStageHeader();
            _hud.RefreshStatusIcons();
            _petBar.RefreshSkills();
            _boardView?.SyncAllSprites();
            _busy = false;
            TryTriggerPostTurnNoviceHints();
            SyncRouteHintButtonState();
        }

        private void SpawnDragHint(BattleDragHintMode mode, List<BoardCell> preferredPath = null, string customTip = null)
        {
            if (_guideLayer == null || _boardView?.BoardAreaRt == null || _board == null) return;
            if (_dragHint != null && _dragHint.IsActive)
            {
                _dragHint.Dismiss("replaced");
                _dragHint = null;
            }
            var go = new GameObject("BattleDragHint", typeof(RectTransform));
            _dragHint = go.AddComponent<BattleDragHintOverlay>();
            float dragBubbleBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
            _dragHint.Show(
                _guideLayer,
                _boardView.BoardAreaRt,
                _board,
                (r, c) => _boardView.CellCenterInBoard(r, c),
                orb => orb == "heart" || _ctrl.TeamElementSet.Contains(orb),
                bubbleBottomOffset: dragBubbleBottom,
                mode: mode,
                preferredPath: preferredPath,
                customTip: customTip);
        }

        private int FindTeamSlotByElement(string element)
        {
            if (_ctrl?.Team == null || string.IsNullOrEmpty(element)) return -1;
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                if (_ctrl.Team[i]?.Def?.Element == element) return i;
            }
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                if (_ctrl.Team[i]?.SubElement == element) return i;
            }
            return -1;
        }

        private float ComputeConceptCardTopOffset(bool withDiagram = false)
        {
            if (withDiagram)
            {
                float rawDiagTop = (_L.EnemyHpBarY + _L.EnemyHpBarHeightVal + 42f) * _L.Scale;
                float maxDiagTop = Mathf.Max(190f, _L.HeroBarY * _L.Scale - 536f);
                return Mathf.Min(rawDiagTop, maxDiagTop);
            }
            float rawTop = (_L.EnemyHpBarY + _L.EnemyHpBarHeightVal + 48f) * _L.Scale;
            float maxTop = Mathf.Max(220f, _L.HeroBarY * _L.Scale - 376f);
            return Mathf.Min(rawTop, maxTop);
        }

        private void DismissConceptCard()
        {
            if (_conceptCardGo != null)
            {
                Destroy(_conceptCardGo);
                _conceptCardGo = null;
            }
        }

        private void DismissTutorPetRing()
        {
            if (_tutorPetRingGo != null)
            {
                Destroy(_tutorPetRingGo);
                _tutorPetRingGo = null;
            }
        }

        private void ShowTutorPetSlotRing(int slotIdx, Color accentColor)
        {
            DismissTutorPetRing();
            if (_guideLayer == null || _petBar == null || slotIdx < 0) return;
            var go = new GameObject("TutorPetSlotRing", typeof(RectTransform));
            go.transform.SetParent(_guideLayer, false);
            var rt = (RectTransform)go.transform;
            UiKit.Stretch(rt);
            var cg = go.GetComponent<CanvasGroup>() ?? go.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            Vector2 slot750 = _petBar.SlotPos750(slotIdx);
            var aura = UiKit.CreateImage("Aura", rt, new Color(accentColor.r, accentColor.g, accentColor.b, 0.36f), raycast: false);
            aura.sprite = UiSprites.SoftRadialAura();
            _L.SetCenter(aura.rectTransform, slot750.x, slot750.y, 148f, 148f);

            var ring = UiKit.CreateSpriteImage("Ring", rt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
            _L.SetCenter(ring.rectTransform, slot750.x, slot750.y, 130f, 130f);
            ring.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 18f;
            _tutorPetRingGo = go;
        }

        private void ActivateStage1TutorialPhase(int phase)
        {
            if (_board == null || _boardView == null) return;
            DismissConceptCard();
            DismissTutorPetRing();
            if (phase == 1)
            {
                _tutorialScriptedPhase = 1;
                _tutorialBoardSnapshot = _board.CaptureGridSnapshot();
                if (_ctrl != null && _ctrl.Enemy != null)
                {
                    // 1-1 第 1 笔锁定残血底线（约 35% HP），防止随机天降 1 回合秒杀软泥跳过第 2 笔 4 连核爆！
                    _ctrl.TutorialEnemyHpFloor = Math.Max(80, Mathf.RoundToInt(_ctrl.Enemy.MaxHp * 0.35f));
                }
                _boardView.DisableDragTimeout = true;
                _boardView.SetTutorialSpotlight(BoardModel.Stage1Step1SpotlightCells, BoardModel.Stage1Step1Waypoints[0]);

                int metalSlot = FindTeamSlotByElement("metal");
                Action beginStep1Drag = () =>
                {
                    if (this == null || _board == null || _resultOpen) return;
                    if (metalSlot >= 0) ShowTutorPetSlotRing(metalSlot, UiTheme.Hex(0xFFD864));
                    SpawnDragHint(
                        BattleDragHintMode.FirstMatch,
                        new List<BoardCell>(BoardModel.Stage1Step1Waypoints),
                        GuideOverlays.DragHintTip);
                    AnalyticsService.Instance.TrackTutorialStep("step1_l_drag_shown", new Dictionary<string, object>
                    {
                        ["level_name"] = _ctrl?.Stage?.Id ?? "stage_1_1",
                    });
                };

                // 玩法教学 1/3：先用「① 消金珠 → ② 金宠出击」流光连线 + 2 行图文原理卡讲透珠宠联动与金克木 ×1.75，玩家点确认再动手！
                if (_guideLayer != null && _petBar != null)
                {
                    var highlights = new List<GuideOverlays.BattleConceptHighlight>();
                    Vector2 orb750 = _boardView.WorldPos750Of(BoardModel.Stage1Step1Waypoints[0]);
                    highlights.Add(new GuideOverlays.BattleConceptHighlight
                    {
                        PosTopLeft = _L.Pos(orb750.x, orb750.y),
                        RingSizePx = _L.Px(112f),
                        TagText = "① 消金珠",
                        TagOffsetY = -_L.Px(76f),
                        AccentColor = UiTheme.Hex(0xFFD864),
                    });
                    if (metalSlot >= 0)
                    {
                        Vector2 pet750 = _petBar.SlotPos750(metalSlot);
                        highlights.Add(new GuideOverlays.BattleConceptHighlight
                        {
                            PosTopLeft = _L.Pos(pet750.x, pet750.y),
                            RingSizePx = _L.Px(124f),
                            TagText = "② 金宠出击",
                            TagOffsetY = _L.Px(86f),
                            AccentColor = UiTheme.Hex(0xFFD864),
                        });
                    }
                    var rows = new List<GuideOverlays.BattleConceptRow>
                    {
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = AssetLoader.OrbImagePath("metal"),
                            Text = "消同色珠 → <color=#A82814>对应灵宠出击</color>（心珠 = 回血）",
                        },
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = AssetLoader.OrbImagePath("wood"),
                            Text = "本关敌军属【木】→ 优先消<color=#A82814>【金珠】</color>打 ×1.75！",
                        },
                    };
                    _conceptCardGo = GuideOverlays.ShowBattleConceptCard(
                        _guideLayer,
                        "玩法教学 1/3 · 消珠出击与五行克制",
                        rows,
                        "知道了，动手试试 ›",
                        ComputeConceptCardTopOffset(withDiagram: true),
                        beginStep1Drag,
                        highlights,
                        connectHighlightsSequentially: true,
                        elementCycleEnemyElement: _ctrl?.Enemy?.Def?.Element ?? "wood");
                    AnalyticsService.Instance.TrackTutorialStep("concept_1_orb_pet_counter_shown");
                }
                else
                {
                    beginStep1Drag();
                }
            }
            else if (phase == 2)
            {
                if (_ctrl != null) _ctrl.TutorialEnemyHpFloor = 0;
                _board.ApplyStage1TutorialStep2Layout();
                _boardView.SyncAllSprites();
                _tutorialScriptedPhase = 2;
                _phase2RewindCount = 0;
                _tutorialBoardSnapshot = _board.CaptureGridSnapshot();
                _boardView.DisableDragTimeout = true;
                _boardView.SetTutorialSpotlight(BoardModel.Stage1Step2SpotlightCells, BoardModel.Stage1Step2Waypoints[0]);
                AudioManager.PlaySfx("phase_shift", 0.68f);

                Action beginStep2Drag = () =>
                {
                    if (this == null || _board == null || _resultOpen) return;
                    SpawnDragHint(
                        BattleDragHintMode.FreeDragCombo,
                        new List<BoardCell>(BoardModel.Stage1Step2Waypoints),
                        GuideOverlays.FreeDragHintTip);
                    AnalyticsService.Instance.TrackTutorialStep("step2_u_combo4_shown", new Dictionary<string, object>
                    {
                        ["level_name"] = _ctrl?.Stage?.Id ?? "stage_1_1",
                    });
                };

                // 玩法教学 2/3：讲透「按住 1 颗珠一路拐弯可一次排多组，连击越高全队伤害翻倍」，彻底破除消消乐惯性！
                if (_guideLayer != null)
                {
                    var rows = new List<GuideOverlays.BattleConceptRow>
                    {
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = AssetLoader.OrbImagePath("fire"),
                            Text = "<color=#A82814>按住 1 颗珠不放</color>，可一路拐弯连续换位",
                        },
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = AssetLoader.OrbImagePath("metal"),
                            Text = "一次凑出多组三连 → <color=#A82814>连击越高伤害翻倍</color>！",
                        },
                    };
                    _conceptCardGo = GuideOverlays.ShowBattleConceptCard(
                        _guideLayer,
                        "玩法教学 2/3 · 自由拐弯打连击",
                        rows,
                        "试试一笔 4 连 ›",
                        ComputeConceptCardTopOffset(),
                        beginStep2Drag);
                    AnalyticsService.Instance.TrackTutorialStep("concept_2_free_combo_shown");
                }
                else
                {
                    beginStep2Drag();
                }
            }
            SyncRouteHintButtonState();
        }

        private void DismissSkillHintPointer()
        {
            if (_skillHintPointerGo != null)
            {
                Destroy(_skillHintPointerGo);
                _skillHintPointerGo = null;
            }
        }

        private void TryTriggerPostTurnNoviceHints()
        {
            if (_ctrl == null || _resultOpen || _ctrl.IsFinished || _ctx.Mode != "mainline") return;
            var pd = PlayerData.Instance;
            if (_ctrl.Stage.Id == "stage_1_1"
                && pd.IsTutorialDone("dragHint")
                && !pd.IsTutorialDone("freeDragHint")
                && (_dragHint == null || !_dragHint.IsActive))
            {
                ActivateStage1TutorialPhase(2);
                return;
            }
            if (_ctrl.Stage.Id == "stage_1_2"
                && pd.IsTutorialDone("dragHint")
                && !pd.IsTutorialDone("freeDragHint")
                && (_dragHint == null || !_dragHint.IsActive))
            {
                SpawnDragHint(BattleDragHintMode.FreeDragCombo);
                return;
            }
            bool skillHintJustShown = TryShowActiveSkillTutorialHint();
            if (!skillHintJustShown)
            {
                TryShowHeartHealCoachHint();
            }
        }

        private bool TryShowActiveSkillTutorialHint()
        {
            if (_ctrl == null || _guideLayer == null || _skillHintShownThisBattle || _ctx.Mode != "mainline") return false;
            if (_ctrl.Stage == null || _ctrl.Stage.Chapter != 1) return false;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("skillHint")) return false;
            if (_dragHint != null && _dragHint.IsActive) return false;

            int readySlot = -1;
            if (_tutorialSkillPetSlot >= 0 && _tutorialSkillPetSlot < _ctrl.Team.Count && _ctrl.CanCastSkill(_tutorialSkillPetSlot))
            {
                readySlot = _tutorialSkillPetSlot;
            }
            else
            {
                for (int i = 0; i < _ctrl.Team.Count; i++)
                {
                    if (_ctrl.CanCastSkill(i)) { readySlot = i; break; }
                }
            }
            if (readySlot < 0) return false;

            _skillHintShownThisBattle = true;
            var readyPet = _ctrl.Team[readySlot];
            bool isFirstSummonPet = !string.IsNullOrEmpty(pd.FirstSummonPetId) && readyPet?.Def?.Id == pd.FirstSummonPetId;
            string skillTip = "按住发光头像<color=#A82814>【向上滑动】</color>放大招！";

            AnalyticsService.Instance.TrackTutorialStep("skill_hint_shown", new Dictionary<string, object>
            {
                ["stage_id"] = _ctrl.Stage.Id,
                ["pet_id"] = readyPet?.Def?.Id ?? "",
                ["is_first_summon_pet"] = isFirstSummonPet ? 1 : 0,
            });
            try
            {
                Action spawnSwipePointer = () =>
                {
                    if (this == null || _guideLayer == null || _petBar == null || _resultOpen) return;
                    if (PlayerData.Instance.IsTutorialDone("skillHint")) return;
                    float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 44f) * _L.Scale);

                    // 在目标灵宠头像上叠放常驻简明指引框 + 雕金聚光环 + 竖向金光上滑光轨 + 向上双箭头 + 循环上滑玉手（绝不自动消失，施法/操作后收起）
                    DismissSkillHintPointer();
                    GuideOverlays.ClearCompactTaskBanners(_guideLayer);

                    var ptr = new GameObject("SkillHintPointer", typeof(RectTransform));
                    ptr.transform.SetParent(_guideLayer, false);
                    var prt = (RectTransform)ptr.transform;
                    UiKit.Stretch(prt);
                    var cg = ptr.GetComponent<CanvasGroup>() ?? ptr.AddComponent<CanvasGroup>();
                    cg.blocksRaycasts = false;
                    cg.interactable = false;

                    var (skillBanner, _) = GuideOverlays.CreateCompactTaskBanner(prt, skillTip, maxWidth: 700f, textSize: 34);
                    UiKit.AnchorBottom(skillBanner, coachBottom, skillBanner.sizeDelta.x, skillBanner.sizeDelta.y);

                    Vector2 slot750 = _petBar.SlotPos750(readySlot);
                    var ringImg = UiKit.CreateSpriteImage("SkillHaloRing", prt, UiKit.T0GuideSpotlightRingPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                    _L.SetCenter(ringImg.rectTransform, slot750.x, slot750.y, 134f, 134f);
                    ringImg.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 22f;

                    var trailGlow = UiKit.CreateImage("SkillSwipeTrailGlow", prt, new Color(1f, 0.84f, 0.34f, 0.42f), raycast: false);
                    trailGlow.sprite = UiSprites.WhitePill();
                    trailGlow.type = Image.Type.Sliced;
                    _L.SetCenter(trailGlow.rectTransform, slot750.x, slot750.y - 30f, 28f, 92f);

                    var trailCore = UiKit.CreateImage("SkillSwipeTrailCore", prt, new Color(1f, 0.96f, 0.74f, 0.88f), raycast: false);
                    trailCore.sprite = UiSprites.WhitePill();
                    trailCore.type = Image.Type.Sliced;
                    _L.SetCenter(trailCore.rectTransform, slot750.x, slot750.y - 30f, 10f, 82f);

                    var upArrowSp = AssetLoader.TryGetCachedSprite("subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png");
                    if (upArrowSp != null)
                    {
                        var arrowImg = UiKit.CreateImage("SkillSwipeUpArrow", prt, UiTheme.Hex(0xFFE77A), raycast: false);
                        arrowImg.sprite = upArrowSp;
                        arrowImg.preserveAspect = true;
                        _L.SetCenter(arrowImg.rectTransform, slot750.x, slot750.y - 80f, 44f, 44f);
                        arrowImg.gameObject.AddComponent<GuideBounceTicker>().Amplitude = _L.Px(6f);
                    }

                    var handImg = UiKit.CreateSpriteImage("SkillHand", prt, UiKit.T0GuideHandPath, preserveAspect: true, raycast: false, fadeInSec: 0f, priority: AssetLoadPriority.Immediate);
                    UiKit.AddShadow(handImg, new Color(0.05f, 0.08f, 0.09f, 0.52f), 4f, -6f);
                    handImg.rectTransform.anchorMin = handImg.rectTransform.anchorMax = new Vector2(0f, 1f);
                    handImg.rectTransform.pivot = new Vector2(0.062f, 0.980f);
                    handImg.rectTransform.anchoredPosition = _L.Pos(slot750.x + 12f, slot750.y + 22f);
                    handImg.rectTransform.sizeDelta = new Vector2(_L.Px(92f), _L.Px(92f));
                    handImg.gameObject.AddComponent<GuideSwipeUpTicker>().TravelY = _L.Px(88f);
                    _skillHintPointerGo = ptr;
                };

                // 玩法教学 3/3：先讲透「消同色珠攒能量 → 头像满能发光 → 按住上滑释放大招」，再展开常驻上滑指引手势！
                DismissConceptCard();
                if (_petBar != null)
                {
                    Vector2 slot750 = _petBar.SlotPos750(readySlot);
                    var highlights = new List<GuideOverlays.BattleConceptHighlight>
                    {
                        new GuideOverlays.BattleConceptHighlight
                        {
                            PosTopLeft = _L.Pos(slot750.x, slot750.y),
                            RingSizePx = _L.Px(134f),
                            TagText = "满能发光 · 向上滑",
                            TagOffsetY = -_L.Px(84f),
                            AccentColor = UiTheme.Hex(0xFFD864),
                        },
                    };
                    var rows = new List<GuideOverlays.BattleConceptRow>
                    {
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = AssetLoader.OrbImagePath(readyPet?.Def?.Element ?? "fire"),
                            Text = "消同色珠给灵宠<color=#A82814>攒能量</color>（本局已帮你蓄满）",
                        },
                        new GuideOverlays.BattleConceptRow
                        {
                            IconPath = "subpackages/pkg-battle/images/ui/battle/battle_skill_ready_arrow.png",
                            Text = "头像发光后，<color=#A82814>按住向上滑动</color>即可释放大招！",
                        },
                    };
                    _conceptCardGo = GuideOverlays.ShowBattleConceptCard(
                        _guideLayer,
                        "玩法教学 3/3 · 充能与大招",
                        rows,
                        "知道了，去放大招 ›",
                        ComputeConceptCardTopOffset(),
                        spawnSwipePointer,
                        highlights);
                    AnalyticsService.Instance.TrackTutorialStep("concept_3_skill_charge_shown");
                }
                else
                {
                    spawnSwipePointer();
                }
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BattleView] skillHint bubble skipped: {ex.Message}");
                return false;
            }
        }

        private void TryShowWave2FreePracticeCoach()
        {
            if (_ctrl == null || _guideLayer == null || _resultOpen || _ctrl.IsFinished) return;
            if (_ctx.Mode != "mainline" || _ctrl.Stage == null || _ctrl.Stage.Id != "stage_1_1" || _ctrl.WaveIndex != 1) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("wave2FreePractice")) return;

            pd.MarkTutorialDone("wave2FreePractice");
            string enemyEl = _ctrl.Enemy?.Def?.Element ?? "fire";
            string counterEl = BattleCoachEngine.CounterElementOf(enemyEl);
            string enemyName = BalanceDatabase.ElementName(enemyEl);
            string counterName = BalanceDatabase.ElementName(counterEl);
            int counterSlot = FindTeamSlotByElement(counterEl);

            Action startFreePractice = () =>
            {
                if (this == null || _guideLayer == null || _resultOpen) return;
                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                GuideOverlays.ShowPersistentTaskBanner(
                    _guideLayer,
                    $"轮到你啦！自由拐弯多消<color=#A82814>【{counterName}珠】</color>克制{enemyName}怪",
                    bottomOffset: coachBottom,
                    maxWidth: 720f);
                if (counterSlot >= 0) ShowTutorPetSlotRing(counterSlot, BattleLayoutMetrics.FxElementColor(counterEl));
            };

            DismissConceptCard();
            var rows = new List<GuideOverlays.BattleConceptRow>
            {
                new GuideOverlays.BattleConceptRow
                {
                    IconPath = AssetLoader.OrbImagePath(counterEl),
                    Text = $"新敌军属【{enemyName}】→ 自由拐弯多消<color=#A82814>【{counterName}珠】</color>打 ×1.75！",
                },
            };
            _conceptCardGo = GuideOverlays.ShowBattleConceptCard(
                _guideLayer,
                "自由实战 · 换你亲自操作！",
                rows,
                "开始自由战斗 ›",
                ComputeConceptCardTopOffset(withDiagram: true),
                startFreePractice,
                elementCycleEnemyElement: enemyEl);
            AnalyticsService.Instance.TrackTutorialStep("wave2_free_practice_shown", new Dictionary<string, object>
            {
                ["enemy_element"] = enemyEl,
                ["counter_element"] = counterEl,
            });
        }

        private void TryShowHeartHealCoachHint()
        {
            if (_ctrl == null || _guideLayer == null || _board == null || _resultOpen || _ctrl.IsFinished) return;
            if (_ctx.Mode != "mainline" || _ctrl.Stage == null || _ctrl.Stage.Chapter > 2 || _ctrl.Stage.Id == "stage_1_1") return;
            if (_dragHint != null && _dragHint.IsActive) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("heartHealHint")) return;
            if (_ctrl.HeroMaxHp <= 0 || _ctrl.HeroHp <= 0 || _ctrl.HeroHp >= _ctrl.HeroMaxHp * 0.70) return;

            int heartCount = 0;
            for (int r = 0; r < _board.Rows; r++)
            {
                for (int c = 0; c < _board.Cols; c++)
                {
                    if (!_board.IsLocked(r, c) && _board.Get(r, c) == "heart") heartCount++;
                }
            }
            if (heartCount < 3) return;

            pd.MarkTutorialDone("heartHealHint");
            AnalyticsService.Instance.TrackTutorialStep("heart_heal_hint_shown", new Dictionary<string, object>
            {
                ["stage_id"] = _ctrl.Stage.Id,
                ["hp_pct"] = Mathf.RoundToInt((float)_ctrl.HeroHp * 100f / Mathf.Max(1, _ctrl.HeroMaxHp)),
            });
            try
            {
                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                GuideOverlays.ShowAutoFadeCoachBubble(
                    _guideLayer,
                    "血量下降！消 3 颗<color=#A82814>【粉色心珠】</color>为全队回血",
                    bottomOffset: coachBottom,
                    durationSec: 10.0f);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BattleView] heartHealHint skipped: {ex.Message}");
            }
        }

        private void TryShowMidBattleSealCoachHint(List<BoardCell> sealedCells)
        {
            if (sealedCells == null || sealedCells.Count <= 0) return;
            if (_ctrl == null || _guideLayer == null || _resultOpen || _ctrl.IsFinished) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("midBattleSealHint") || pd.NormalStagesClearedCount() >= 24) return;

            pd.MarkTutorialDone("midBattleSealHint");
            AnalyticsService.Instance.TrackTutorialStep("mid_battle_seal_hint_shown", new Dictionary<string, object>
            {
                ["stage_id"] = _ctrl.Stage?.Id ?? "",
                ["seal_count"] = sealedCells.Count,
            });
            try
            {
                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                GuideOverlays.ShowAutoFadeCoachBubble(
                    _guideLayer,
                    "灵珠被锁！在<color=#A82814>【锁珠】</color>旁消除即可击碎锁链",
                    bottomOffset: coachBottom,
                    durationSec: 10.0f);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BattleView] midBattleSealHint skipped: {ex.Message}");
            }
        }

        private void TryShowBossChargeCoachHint()
        {
            if (_ctrl == null || _guideLayer == null || _resultOpen || _ctrl.IsFinished) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("bossChargeHint") || pd.NormalStagesClearedCount() >= 24) return;

            pd.MarkTutorialDone("bossChargeHint");
            AnalyticsService.Instance.TrackTutorialStep("boss_charge_hint_shown", new Dictionary<string, object>
            {
                ["stage_id"] = _ctrl.Stage?.Id ?? "",
            });
            try
            {
                float coachBottom = Mathf.Max(220f, (_L.LogicH - _L.HeroBarY + 26f) * _L.Scale);
                GuideOverlays.ShowAutoFadeCoachBubble(
                    _guideLayer,
                    "敌军蓄力重击！消<color=#A82814>【心珠】</color>回血或开大招",
                    bottomOffset: coachBottom,
                    durationSec: 10.0f);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[BattleView] bossChargeHint skipped: {ex.Message}");
            }
        }

        private IEnumerator PlayEnemyDebuffRoutine(string skillName, string bannerText, List<BoardCell> sealedCells)
        {
            yield return _fx.PlayEnemySkillCastRoutine(_L.EnemyCenterX, _L.EnemyCenterY, skillName ?? "技能", UiTheme.Hex(0xC06CF0));
            if (sealedCells != null && sealedCells.Count > 0)
            {
                var targets = new List<Vector2>(sealedCells.Count);
                for (int i = 0; i < sealedCells.Count; i++) targets.Add(_boardView.WorldPos750Of(sealedCells[i]));
                _fx.PlayEnemySealBeams(_L.EnemyCenterX, _L.EnemyCenterY, targets);
            }
            _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xC06CF0), 12, 240f, 14f, 0.5f, -180f, true);
            _fx.Flash(UiTheme.Hex(0x7A3CB8), 0.24f, 0.30f);
            _fx.SpawnStatusAnnounceFloat(bannerText, _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xC06CF0));
            _hud.RefreshStatusIcons();
            _petBar.RefreshSkills();
            yield return new WaitForSeconds(0.72f);
        }

        private void PresentHeroHit(string element, int damage, int absorbed, bool heavy)
        {
            _hud.RefreshHeroHp();
            float hitX = BattleLayoutMetrics.LogicW * 0.5f;
            float hitY = _L.HeroBarY;
            float dmgRatio = (damage + absorbed) / Mathf.Max(1f, _ctrl.HeroMaxHp);
            if (damage > 0 || absorbed > 0) AudioManager.PlayEnemyAttack(dmgRatio);

            if (absorbed > 0)
            {
                bool shieldBroken = _ctrl.Shield <= 0;
                _arenaStage?.TriggerTeamShieldHit(absorbed, shieldBroken, _fx);
                Vector2 shPt = _arenaStage != null ? _arenaStage.GetTeamShieldImpactPos750() : new Vector2(hitX - 90f, hitY - 28f);
                _fx.SpawnHeroHitFloat(shieldBroken ? $"护盾击碎 -{absorbed}" : $"盾挡 -{absorbed}", shPt.x, shPt.y - 24f, shield: true);
            }
            if (damage > 0)
            {
                _fx.SpawnHeroHitFloat($"-{damage}", hitX + (absorbed > 0 ? 90f : 0f), hitY - 28f, shield: false, heavy: heavy);
                _fx.SpawnHeroHitImpact(hitX, hitY, element, heavy);
                _fx.Flash(UiTheme.Hex(0xFF2D2D), heavy ? 0.32f : 0.22f, heavy ? 0.45f : 0.35f);
                if (heavy) _fx.ShakeHeavy(); else _fx.ShakeMedium();
                PlatformService.VibrateShort(heavy ? "heavy" : "medium");
                _hud.PulseHeroHpText(heavy);
                _hud.FlashHeroHpBar(damage: true);
                _petBar.Recoil(heavy);
                _arenaStage?.TriggerPetsHitRecoil(heavy);
            }
            else if (absorbed > 0)
            {
                // 全额被护盾吸收：仅护盾迎敌面爆发涟漪与青蓝光效，灵宠安然无恙（不红闪、不痛苦受击）
                _fx.SpawnHeroShieldImpact(hitX, hitY);
                _fx.Flash(UiTheme.Hex(0x8FD4FF), 0.14f, 0.28f);
                _hud.FlashHeroHpBar(damage: false);
            }
            _hud.RefreshStatusIcons();
        }

        private IEnumerator PresentDefeatAfterHitRoutine()
        {
            yield return new WaitForSeconds(BattleLayoutMetrics.AnimDefeatHitHold);
            if (_resultOpen) yield break;
            if (_ctrl.ConsumeGuardianSave())
            {
                _ctrl.BeginPlayerTurn();
                _hud.RefreshStageHeader();
                _hud.SnapHpBarsToModel();
                _hud.RefreshStatusIcons();
                _petBar.RefreshSkills();
                _boardView?.SyncAllSprites();
                _fx.Flash(UiTheme.Hex(0xFFF3C8), 0.22f, 0.40f);
                PlatformService.VibrateLong();
                AnalyticsService.Instance.TrackNoviceGuardianSave(_ctrl.Stage.Id, _ctrl.TurnsUsed);
                UiKit.ShowToast("灵宠替你挡下了这一击！");
                _busy = false;
                yield break;
            }
            _resultOpen = true;
            ShowDefeatResult();
        }

        private IEnumerator HandleEnemyDefeatedRoutine(int totalDmg, int combo, int hitCount, List<TurnPetDamageSummary> summaries, string causalBreakdown = null)
        {
            if (_ctx.Mode == "practice")
            {
                _ctrl.ResetEnemyHpForPractice();
                _hud.RefreshEnemyHp(snap: true);
                _fx.SpawnStatusAnnounceFloat("木人桩重聚满血 · 继续自由练手！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0x88F8D4));
                _ctrl.BeginPlayerTurn();
                _hud.RefreshStageHeader();
                _petBar.RefreshSkills();
                _boardView?.SyncAllSprites();
                _busy = false;
                TryShowWave2FreePracticeCoach();
                yield break;
            }
            PlatformService.VibrateShort("medium");
            yield return _hud.PlayEnemyDeathRoutine(_fx);

            // 等单段伤害飘字出全（上限 victoryFloatHold）
            float waited = 0f;
            while (_fx.HasActiveNonPersistentFloats() && waited < BattleLayoutMetrics.AnimVictoryFloatHold)
            {
                waited += Time.deltaTime;
                yield return null;
            }

            // 击杀当回合展示总伤害汇总（含伤害来源因果条）
            if (totalDmg > 0)
            {
                yield return new WaitForSeconds(BattleLayoutMetrics.AnimTurnTotalLeadIn / AnimSpeed);
                _fx.ShowTurnTotalDamage(totalDmg, combo, Mathf.Max(1, hitCount),
                    BattleLayoutMetrics.LogicW * 0.52f, _L.EnemyCenterY - 16f, _ctrl.Enemy.MaxHp,
                    summaries, causalBreakdown: causalBreakdown);
                yield return new WaitForSeconds(0.95f);
            }

            yield return new WaitForSeconds(BattleLayoutMetrics.AnimVictoryReactionHold);

            if (_ctrl.HasNextWave())
            {
                _ctrl.NextWave();
                AudioManager.PlayNextFloor();
                SyncBattleBgm(playEntranceSfx: false);
                yield return _hud.PlayWaveEnterRoutine();
                _hud.SyncEnemyHitZoneBounds();
                yield return ApplyBossPreemptiveIfAnyRoutine();
                _ctrl.BeginPlayerTurn();
                _hud.RefreshStageHeader();
                _hud.RefreshStatusIcons();
                _petBar.RefreshSkills();
                _boardView?.SyncAllSprites();
                _busy = false;
                TryShowWave2FreePracticeCoach();
                yield break;
            }

            _hud.CloseEnemyDetail();
            _comboDisplay.Hide(true);
            _resultOpen = true;
            if (_ctx.Mode == "tower")
            {
                ShowTowerBlessPickerThenVictory();
            }
            else
            {
                ShowVictoryResult(_ctrl.Finish(true));
            }
        }

        private static IEnumerator DelayedEliminateRoutine(float delay, int cellCnt)
        {
            yield return new WaitForSeconds(delay);
            AudioManager.PlayEliminate(cellCnt);
        }

        // ════════════ 1:1 宠物主动技演出（对齐 battleSkillPresenter.ts） ════════════

        private void SetStageCinemaZoom(float zoom)
        {
            float z = Mathf.Clamp(zoom, 1.0f, 1.10f);
            if (_arenaBgRt != null) _arenaBgRt.localScale = new Vector3(z, z, 1f);
            _arenaStage?.SetCinemaZoom(z);
        }

        /// <summary>从本次真实技能结算结果提炼 1 句高信息量战术结果短签，彻底取代毫无意义的「XX·灵技发动」废话！</summary>
        private static string BuildSkillTacticalSummary(SkillResult res, string petElement)
        {
            if (res == null) return "灵技爆发";
            var tags = new List<string>(2);
            if (res.BoardRequests != null)
            {
                for (int i = 0; i < res.BoardRequests.Count && tags.Count < 2; i++)
                {
                    var req = res.BoardRequests[i];
                    if (req.Type == "boardWash")
                    {
                        tags.Add(req.Colors != null && req.Colors.Count <= 2 ? "二色花火洗盘" : "全盘洗阵");
                    }
                    else if (req.Type == "convertOrbs")
                    {
                        string elName = !string.IsNullOrEmpty(req.To) ? BalanceDatabase.ElementName(req.To) : BalanceDatabase.ElementName(petElement);
                        if (req.Shape == "vdp3x3") tags.Add($"九宫{elName}阵");
                        else if (req.Shape == "bottomRow" || req.Shape == "row") tags.Add($"横排转{elName}");
                        else if (req.Shape == "cross5" || req.Shape == "cross") tags.Add($"十字转{elName}");
                        else tags.Add($"转{elName}珠 ×{Math.Max(3, req.Count)}");
                    }
                    else if (req.Type == "unseal" || req.Type == "unlock")
                    {
                        tags.Add("全盘解封");
                    }
                    else if (req.Type == "enhanceOrbs")
                    {
                        tags.Add("灵耀增伤珠");
                    }
                }
            }
            if (res.StatusEvents != null)
            {
                for (int i = 0; i < res.StatusEvents.Count && tags.Count < 2; i++)
                {
                    var st = res.StatusEvents[i];
                    string kind = st.Status ?? "";
                    if (kind == "pierceVoid") tags.Add("破无伤盾");
                    else if (kind == "pierceAbsorb") tags.Add("破吸收盾");
                    else if (kind == "shield" || kind == "damageReduction") tags.Add("全队护盾");
                    else if (kind == "atkUp" || kind == "elementBuff") tags.Add("爆发增伤");
                    else if (kind == "defDown") tags.Add("破甲削防");
                    else if (kind == "extendTime" || kind == "dragTimeBonus") tags.Add("转珠延秒");
                    else if (kind == "stun") tags.Add("震慑眩晕");
                }
            }
            if (res.TotalHeal > 0 && tags.Count < 2)
            {
                tags.Add($"+{res.TotalHeal:N0} 生命");
            }
            if (res.EnemyAttackDelay > 0 && tags.Count < 2)
            {
                tags.Add($"威慑 +{res.EnemyAttackDelay}回");
            }
            if (res.CleanseTeam && tags.Count < 2)
            {
                tags.Add("全队净化");
            }
            if (res.TeamCdDelta > 0 && tags.Count < 2)
            {
                tags.Add($"全队充能 +{res.TeamCdDelta}");
            }
            if (res.TotalDamage > 0 && tags.Count < 2)
            {
                string elName = BalanceDatabase.ElementName(petElement);
                int hits = res.DamageEvents != null ? res.DamageEvents.Count : 1;
                tags.Add(hits > 1 ? $"{hits}段{elName}系斩击" : $"{elName}系重击");
            }
            return tags.Count > 0 ? string.Join(" · ", tags) : "灵技爆发";
        }

        private IEnumerator CastSkillRoutine(int petIndex)
        {
            if (_busy || _resultOpen || (_boardView != null && _boardView.Dragging) || !_ctrl.CanCastSkill(petIndex)) yield break;
            _busy = true;
            _petBar.DismissPreviewBubble();

            var pet = _ctrl.Team[petIndex];
            string castSkinId = PlayerData.Instance.EffectiveSkinOf(pet.Def.Id);
            var castSkinDef = !string.IsNullOrEmpty(castSkinId) ? BalanceDatabase.Instance.GetSkin(castSkinId) : null;
            Color elColor = BattleLayoutMetrics.FxElementColor(pet.Def.Element);
            string bannerTitle = pet.Skill.Name;
            if (castSkinDef != null)
            {
                var sm = ShopLiveOpsService.ResolveSkinMeta(castSkinDef);
                bannerTitle = $"{castSkinDef.Name} · {pet.Skill.Name}";
                elColor = sm.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0xFF5E3A)
                    : (sm.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x6CD8FF)
                    : (sm.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x64F0C8) : UiTheme.Hex(0xFFD65E)));
            }
            var targetBefore = _ctrl.Enemy;
            int targetIdxBefore = _ctrl.TargetEnemyIndex;
            int targetMaxHpBefore = targetBefore != null ? Math.Max(1, targetBefore.MaxHp) : 1;
            string targetElBefore = targetBefore?.Def?.Element ?? "metal";

            var res = _ctrl.CastSkill(petIndex);
            DismissSkillHintPointer();
            if (!PlayerData.Instance.IsTutorialDone("skillHint"))
            {
                PlayerData.Instance.MarkTutorialDone("skillHint");
                AnalyticsService.Instance.TrackTutorialStep("skill_cast_first", new Dictionary<string, object>
                {
                    ["stage_id"] = _ctrl.Stage?.Id ?? "",
                    ["pet_id"] = pet.Def?.Id ?? "",
                });
            }
            bool killedSingleInSquad = _ctrl.IsMultiEnemyWave && !res.EnemyDead
                && targetBefore != null && targetBefore.Hp <= 0
                && !ReferenceEquals(_ctrl.Enemy, targetBefore);
            bool switchedEnemyTarget = !ReferenceEquals(_ctrl.Enemy, targetBefore);
            if (res.IsAssistSkillCast && res.Skill != null)
            {
                bannerTitle = $"【灵印二段】{res.Skill.Name}";
                elColor = UiTheme.Hex(0xE88CFF);
            }
            _petBar.RefreshSkills();
            _hud.RefreshStatusIcons();

            string tacticalTag = BuildSkillTacticalSummary(res, pet.Def.Element);
            Vector2 casterSlotPos = _petBar.SlotPos750(petIndex);

            // 空间原位瞬发反馈：灵宠槽物理跃起 + 舞台本体同步蓄力起跳（无论何品级零延迟！）
            _petBar.PlaySkillCastPop(petIndex, elColor);
            _arenaStage?.TriggerPetSkillCastPose(petIndex, pet.Def.Element);

            AudioManager.PlaySkill();
            if (pet.Star >= 3 || castSkinDef != null || pet.Def.Rarity >= 4) AudioManager.PlayPetSkill();
            if (PlatformService.IsRecorderSupported()) PlatformService.RecordVideoHighlightClip();
            _fx.Flash(elColor, 0.18f, 0.28f);
            string portraitPath = AssetLoader.PetShowcasePath(pet.Def.Id, pet.Star, castSkinId);
            if (pet.Def.Rarity >= 4 || res.IsAssistSkillCast)
            {
                string battleCry = AudioManager.UrBattleCryOf(pet.Def.Id);
                AudioManager.PlayPetVoice(pet.Def.Id, pet.Def.Name, pet.Def.Element, PetVoiceContext.BattleUltimate);
                bool fullCinema = !CombatPreferences.LowFxMode
                    && (_ctrl.WaveIndex == _ctrl.TotalWaves - 1
                        || _urCinemaPlayedThisBattle.Add(pet.Def.Id)
                        || res.IsAssistSkillCast);
                yield return _fx.PlayUrSkillCutinRoutine(
                    pet.Def.Name,
                    bannerTitle,
                    portraitPath,
                    elColor,
                    AnimSpeed,
                    element: pet.Def.Element,
                    battleCry: battleCry,
                    tacticalTag: tacticalTag,
                    quickRepeat: !fullCinema,
                    onCameraZoom: SetStageCinemaZoom);
            }
            else
            {
                // 常规/功能技（R/SR/SSR）：同步播放对应家族定制灵兽原声鸣叫 + 零横幅瞬发战术飞印！
                AudioManager.PlayPetVoice(pet.Def.Id, pet.Def.Name, pet.Def.Element, PetVoiceContext.BattleSkill);
                _fx.PlayInPlaceSkillCallout(casterSlotPos, bannerTitle, tacticalTag, elColor, pet.Def.Element, AnimSpeed);
                yield return new WaitForSeconds(0.05f / AnimSpeed);
            }

            // 1. 直伤 / 全队齐射 / 精确 N 段连击 / 双段重力+元素爆发 / 纯重力（用本次实际释放的 res.Skill 编排，防止变身换技后错配首放特效）
            if (res.TotalDamage > 0)
            {
                var vfxPlan = SkillVfxChoreography.Resolve(res.Skill, res, pet.Def.Element);
                string dmgEl = vfxPlan.PrimaryElement;
                int counter = vfxPlan.Mode == SkillVfxPlaybackMode.TeamVolley ? 0 : Formulas.CounterRelation(dmgEl, targetElBefore);

                if (vfxPlan.Mode == SkillVfxPlaybackMode.PureGravity)
                {
                    if (_arenaStage != null && _arenaStage.FxUber != null)
                    {
                        yield return _arenaStage.FxUber.PlayGravityCrushOrbRoutine(
                            _arenaStage.GetEnemyImpactPos750(),
                            _fx,
                            onGravitySquash: () => StartCoroutine(_arenaStage.PlayEnemySquashRoutine()),
                            onImpact: () =>
                            {
                                PlatformService.VibrateShort("heavy");
                                AudioManager.PlayAttack();
                                AudioManager.PlaySkillImpact(heavy: true);
                                _hud.PlayEnemyHit(_fx, dmgEl, res.TotalDamage, forceStrong: true);
                                _fx.SpawnEnemyHitDamage(_L.EnemyCenterX, _L.EnemyCenterY, dmgEl, res.TotalDamage, false, 0, 0, 1, skill: true);
                            });
                    }
                    else
                    {
                        _fx.Flash(UiTheme.Hex(0x2D1B4E), 0.30f, 0.50f);
                        _fx.ShakeHeavy();
                        PlatformService.VibrateShort("heavy");
                        yield return _hud.PlayEnemyGravityCrushRoutine(_fx);
                        AudioManager.PlayAttack();
                        AudioManager.PlaySkillImpact(heavy: true);
                        _hud.PlayEnemyHit(_fx, dmgEl, res.TotalDamage, forceStrong: true);
                        _fx.SpawnEnemyHitDamage(_L.EnemyCenterX, _L.EnemyCenterY, dmgEl, res.TotalDamage, false, 0, 0, 1, skill: true);
                    }
                }
                else if (vfxPlan.Mode == SkillVfxPlaybackMode.TeamVolley)
                {
                    // 全队齐射：左方全部活态灵宠同步施展各自专属招牌打击（金刃+翠箭+冰矛+火球+地刺齐爆！）
                    int pending = 0;
                    for (int p = 0; p < _ctrl.Team.Count; p++)
                    {
                        int pIdx = p;
                        string pel = _ctrl.Team[p].Def.Element;
                        pending++;
                        if (_arenaStage != null)
                        {
                            StartCoroutine(RunSignatureVolleyLeaf(pIdx, pel, () => pending--));
                        }
                        else
                        {
                            Vector2 sp = _petBar.SlotPos750(p);
                            StartCoroutine(RunVolleyLeaf(sp, pel, pIdx, () => pending--));
                        }
                    }
                    float guard = 0f;
                    while (pending > 0 && guard < 2.6f)
                    {
                        guard += Time.deltaTime;
                        yield return null;
                    }
                    bool heavy = res.TotalDamage >= targetMaxHpBefore * 0.22f;
                    AudioManager.PlayAttack();
                    AudioManager.PlaySkillImpact(heavy);
                    PlatformService.VibrateShort(heavy ? "heavy" : "medium");
                    _hud.PlayEnemyHit(_fx, dmgEl, res.TotalDamage, forceStrong: heavy);
                    _fx.SpawnEnemyHitDamage(_L.EnemyCenterX, _L.EnemyCenterY, dmgEl, res.TotalDamage, false, 0, 0, 1, skill: true);
                    yield return _hud.PlaySkillImpactRoutine(_fx, heavy);
                }
                else if (vfxPlan.Mode == SkillVfxPlaybackMode.MultiHit || vfxPlan.Mode == SkillVfxPlaybackMode.GravityThenElement)
                {
                    // 精确 N 段同步演出（3/4/5 段连击 + 2 段重力/元素大招）：每次攻击特效命中当帧实时触发受击、递升音效与飘字！
                    bool isDualGravity = vfxPlan.Mode == SkillVfxPlaybackMode.GravityThenElement;
                    if (_arenaStage != null)
                    {
                        yield return _arenaStage.PlayPetSkillPlanRoutine(petIndex, vfxPlan, _fx, step =>
                        {
                            var ev = res.DamageEvents[step.DamageEventIndex];
                            string stepEl = !string.IsNullOrEmpty(ev.Element) ? ev.Element : dmgEl;
                            int stepCounter = step.ApplyCounterOnFloat ? Formulas.CounterRelation(stepEl, targetElBefore) : 0;
                            if (step.Motif == SkillStrikeVisualMotif.GravityCrush)
                            {
                                AudioManager.PlayAttack();
                                AudioManager.PlaySkillImpact(heavy: true);
                            }
                            else
                            {
                                AudioManager.PlaySkillMultiHit(step.StrikeIndex, step.TotalStrikes);
                                if (step.IsFinalFinisher) AudioManager.PlaySkillImpact(heavy: true);
                            }
                            PlatformService.VibrateShort(step.IsFinalFinisher || step.Motif == SkillStrikeVisualMotif.GravityCrush ? "heavy" : "light");
                            _hud.PlayEnemyHit(_fx, stepEl, ev.Amount, forceStrong: step.IsFinalFinisher || isDualGravity);
                            _fx.SpawnEnemyHitDamage(
                                _L.EnemyCenterX, _L.EnemyCenterY, stepEl, ev.Amount,
                                false, stepCounter, step.StrikeIndex, step.TotalStrikes,
                                minor: !step.IsFinalFinisher && !isDualGravity,
                                skill: true);
                            if (step.IsFinalFinisher)
                            {
                                if (killedSingleInSquad) _hud.ShowEnemyKilledZeroHp(targetBefore);
                                else _hud.RefreshEnemyHp();
                            }
                        });
                        yield return _hud.PlaySkillImpactRoutine(_fx, res.TotalDamage >= targetMaxHpBefore * 0.25f);
                    }
                    else
                    {
                        Vector2 slotPos = _petBar.SlotPos750(petIndex);
                        Vector2 launchPos = new Vector2(slotPos.x, slotPos.y - 60f);
                        for (int s = 0; s < vfxPlan.Steps.Count; s++)
                        {
                            var step = vfxPlan.Steps[s];
                            var ev = res.DamageEvents[step.DamageEventIndex];
                            string stepEl = !string.IsNullOrEmpty(ev.Element) ? ev.Element : dmgEl;
                            int stepCounter = step.ApplyCounterOnFloat ? Formulas.CounterRelation(stepEl, targetElBefore) : 0;
                            if (step.Motif == SkillStrikeVisualMotif.GravityCrush)
                            {
                                _fx.Flash(UiTheme.Hex(0x2D1B4E), 0.26f, 0.44f);
                                _fx.ShakeHeavy();
                                yield return _hud.PlayEnemyGravityCrushRoutine(_fx);
                                AudioManager.PlayAttack();
                                AudioManager.PlaySkillImpact(heavy: true);
                            }
                            else
                            {
                                yield return _fx.FireElementBladeVolleyRoutine(
                                    launchPos.x, launchPos.y, _L.EnemyCenterX, _L.EnemyCenterY,
                                    stepEl, lane: petIndex, weight: "skill", crit: false);
                                AudioManager.PlaySkillMultiHit(step.StrikeIndex, step.TotalStrikes);
                            }
                            PlatformService.VibrateShort(step.IsFinalFinisher || step.Motif == SkillStrikeVisualMotif.GravityCrush ? "heavy" : "light");
                            _hud.PlayEnemyHit(_fx, stepEl, ev.Amount, forceStrong: step.IsFinalFinisher || isDualGravity);
                            _fx.SpawnEnemyHitDamage(
                                _L.EnemyCenterX, _L.EnemyCenterY, stepEl, ev.Amount,
                                false, stepCounter, step.StrikeIndex, step.TotalStrikes,
                                minor: !step.IsFinalFinisher && !isDualGravity,
                                skill: true);
                            if (step.IsFinalFinisher) yield return _hud.PlaySkillImpactRoutine(_fx, res.TotalDamage >= targetMaxHpBefore * 0.25f);
                        }
                    }
                }
                else
                {
                    if (_arenaStage != null)
                    {
                        bool heavy = res.TotalDamage >= targetMaxHpBefore * 0.22f;
                        yield return _arenaStage.PlayPetUltimateSkillRoutine(petIndex, dmgEl, _fx, () =>
                        {
                            AudioManager.PlayAttack();
                            AudioManager.PlaySkillImpact(heavy);
                            PlatformService.VibrateShort(heavy ? "heavy" : "medium");
                            _hud.PlayEnemyHit(_fx, dmgEl, res.TotalDamage, forceStrong: heavy);
                            _fx.SpawnEnemyHitDamage(_L.EnemyCenterX, _L.EnemyCenterY, dmgEl, res.TotalDamage, false, counter, 0, 1, skill: true);
                        });
                        yield return _hud.PlaySkillImpactRoutine(_fx, heavy);
                    }
                    else
                    {
                        Vector2 slotPos = _petBar.SlotPos750(petIndex);
                        yield return _fx.FireElementBladeVolleyRoutine(
                            slotPos.x, slotPos.y - 60f, _L.EnemyCenterX, _L.EnemyCenterY,
                            dmgEl, lane: petIndex, weight: "skill", crit: false);
                        bool heavy = res.TotalDamage >= targetMaxHpBefore * 0.22f;
                        AudioManager.PlayAttack();
                        AudioManager.PlaySkillImpact(heavy);
                        PlatformService.VibrateShort(heavy ? "heavy" : "medium");
                        _hud.PlayEnemyHit(_fx, dmgEl, res.TotalDamage, forceStrong: heavy);
                        _fx.SpawnEnemyHitDamage(_L.EnemyCenterX, _L.EnemyCenterY, dmgEl, res.TotalDamage, false, counter, 0, 1, skill: true);
                        yield return _hud.PlaySkillImpactRoutine(_fx, heavy);
                    }
                }
                if (killedSingleInSquad)
                {
                    // 先把被秒杀怪的血条清零并退场，让玩家清晰确认击杀，再瞬切锁定下一只存活敌怪（杜绝残血条反向涨回满血的错觉！）
                    _hud.ShowEnemyKilledZeroHp(targetBefore);
                    _arenaStage?.PlaySquadEnemyKilledFx(targetIdxBefore, _fx);
                    yield return new WaitForSeconds(0.24f / AnimSpeed);
                    _arenaStage?.SyncEnemySquadState(punchReticle: true);
                    _hud.RefreshEnemyTargetSwitch();
                }
                else
                {
                    _hud.RefreshEnemyHp();
                }

                // 主动技能触发首领 50% 锁血二阶段时同步播完碎盾狂暴过场与盘面机关，不延迟到下一次转珠
                if (!res.EnemyDead && _ctrl.BossPhase2JustTriggered && _ctrl.Enemy != null && _ctrl.Enemy.Hp > 0)
                {
                    _ctrl.BossPhase2JustTriggered = false;
                    AudioManager.PlayBossPhaseBreakClimax();
                    _fx.Flash(UiTheme.Hex(0xE02840), 0.34f, 0.32f);
                    _fx.SpawnStatusAnnounceFloat("首领二阶段狂暴 · 灵压暴走！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFF826C));
                    yield return _fx.PlayBossPhaseBreakRoutine(_ctrl.Enemy.Def?.Name, _ctrl.Enemy.Def?.Element, AnimSpeed);
                    _board.SpawnThorn(2);
                    _board.ApplyRandomCloud2x2(2);
                    _boardView.RefreshOrbStates();
                    _hud.RefreshEnemyHp(snap: true);
                    _hud.RefreshStatusIcons();
                    SyncRouteHintButtonState();
                }
            }

            // 2. 治疗（所有回血视觉集中在英雄血条上：预告涨血带 + 翡翠光浪 + 沿血条上升「+」十字，不再在宠物区刷莲花！）
            if (res.TotalHeal > 0)
            {
                AudioManager.PlaySkillBuff();
                _hud.PlayHeroHealFx(res.TotalHeal, _fx);
            }

            // 3. 全盘洗阵 / 定向阵形转珠 / 解封破暗 / 纯净化
            bool didPurifyFx = false;
            for (int i = 0; i < res.BoardRequests.Count; i++)
            {
                var req = res.BoardRequests[i];
                if (req.Type == "boardWash")
                {
                    var changed = _board.BoardWash(req.Colors, req.UnlockBoard, req.UnshroudBoard);
                    if (changed.Count > 0)
                    {
                        AudioManager.PlaySkillBoardWave();
                        _fx.Flash(elColor, 0.18f, 0.28f);
                        int burstStep = Math.Max(1, changed.Count / 14);
                        for (int k = 0; k < changed.Count; k += burstStep)
                        {
                            var cell = changed[k];
                            Vector2 wp = _boardView.WorldPos750Of(cell);
                            Color cCol = BattleLayoutMetrics.FxElementColor(_board.Get(cell.R, cell.C));
                            _fx.Burst(wp.x, wp.y, cCol, 4, 240f, 12f, 0.34f, 160f, true);
                        }
                        string washLabel = req.Colors != null && req.Colors.Count <= 2
                            ? "二色超花火阵！"
                            : (req.Colors != null && req.Colors.Count >= 6 ? "六色均衡大阵！" : $"{req.Colors?.Count ?? 3}色灵阵洗盘！");
                        _fx.SpawnStatusAnnounceFloat(washLabel, _L.StatusAnnounceX, _L.StatusAnnounceY, elColor);
                        yield return _boardView.PlayConvertRoutine(changed, pet.Def.Element);
                    }
                }
                else if (req.Type == "convertOrbs")
                {
                    List<BoardCell> changed;
                    if (req.Shape == "bottomRow") changed = _board.ConvertBottomRow(req.To, req.HeartCount, req.UnlockBoard);
                    else if (req.Shape == "vdp3x3") changed = _board.ConvertVdp3x3(req.To, req.UnlockBoard);
                    else if (req.Shape == "cross5") changed = _board.ConvertShapeCross5(req.To, req.Element, req.Count, req.Element, req.UnlockBoard);
                    else if (req.Shape == "dual") changed = _board.ConvertDual(req.To, req.Count, req.HeartCount, req.UnlockBoard);
                    else
                    {
                        if (req.UnlockBoard) _board.UnsealAll();
                        if (req.Shape == "row") changed = _board.ConvertRow(req.To);
                        else if (req.Shape == "col") changed = _board.ConvertCol(req.To);
                        else if (req.Shape == "cross") changed = _board.ConvertCross(req.To);
                        else changed = _board.ConvertRandom(req.To, req.Count, req.From);
                    }

                    if (changed.Count > 0)
                    {
                        AudioManager.PlaySkillBoardWave();
                        for (int k = 0; k < changed.Count; k++)
                        {
                            var cell = changed[k];
                            Vector2 wp = _boardView.WorldPos750Of(cell);
                            Color toCol = BattleLayoutMetrics.FxElementColor(_board.Get(cell.R, cell.C));
                            _fx.Burst(wp.x, wp.y, toCol, 5, 240f, 12f, 0.35f, 180f, true);
                        }
                        if (req.Shape == "vdp3x3")
                            _fx.SpawnStatusAnnounceFloat("九宫 3×3 阵形就位！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE066));
                        else if (req.Shape == "cross5")
                            _fx.SpawnStatusAnnounceFloat("十字心阵就位！", _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFF8EC2));
                        else if (req.Shape == "bottomRow")
                            _fx.SpawnStatusAnnounceFloat("底排花火阵就位！", _L.StatusAnnounceX, _L.StatusAnnounceY, elColor);
                        yield return _boardView.PlayConvertRoutine(changed, req.To);
                    }
                }
                else if (req.Type == "unsealAll")
                {
                    didPurifyFx = true;
                    var unsealed = _board.UnsealAll();
                    for (int k = 0; k < unsealed.Count; k++)
                    {
                        Vector2 wp = _boardView.WorldPos750Of(unsealed[k]);
                        _fx.Burst(wp.x, wp.y, UiTheme.Hex(0xFFF8E1), 6, 220f, 12f, 0.40f, 120f, true);
                    }
                    _boardView.RefreshOrbStates();
                    AudioManager.PlaySkillBoardWave();
                    _arenaStage?.PlayTeamCleanseBurst(_fx);
                    _fx.Flash(UiTheme.Hex(0xFFF8E1), 0.22f, 0.28f);
                    _fx.SpawnFloat("净化！", _L.HeroAnnounceX, _L.HeroAnnounceY, UiTheme.Hex(0xFFF8E1), 1.2f);
                }
                else if (req.Type == "unshroudAll")
                {
                    var unshrouded = _board.UnshroudAll();
                    if (unshrouded.Count > 0)
                    {
                        for (int k = 0; k < unshrouded.Count; k++)
                        {
                            Vector2 wp = _boardView.WorldPos750Of(unshrouded[k]);
                            _fx.Burst(wp.x, wp.y, UiTheme.Hex(0xFFE566), 6, 220f, 12f, 0.36f, 120f, true);
                        }
                        _boardView.RefreshOrbStates();
                    }
                }
            }
            if (res.CleanseTeam && !didPurifyFx)
            {
                AudioManager.PlaySkillBoardWave();
                _arenaStage?.PlayTeamCleanseBurst(_fx);
                _fx.Flash(UiTheme.Hex(0xFFF8E1), 0.22f, 0.28f);
                _fx.Burst(BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY, UiTheme.Hex(0xFFF8E1), 12, 220f, 12f, 0.45f, -150f, true);
                _fx.SpawnFloat("净化！", _L.HeroAnnounceX, _L.HeroAnnounceY, UiTheme.Hex(0xFFF8E1), 1.2f);
            }

            // 4. 护盾 / 增益 / 控制 / 充能加速反馈
            bool didBuffFlourish = false;
            for (int i = 0; i < res.StatusEvents.Count; i++)
            {
                var ev = res.StatusEvents[i];
                if (ev.Status == "shield")
                {
                    AudioManager.PlaySkillBuff();
                    _arenaStage?.PlayShieldTeamFx();
                    _hud.RefreshHeroHp();
                    _hud.RefreshStatusIcons();
                    _fx.SpawnAuraRing(BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY, UiTheme.Hex(0x8FD4FF));
                    _fx.SpawnFloat($"护盾 {_ctrl.Shield}", _L.HeroAnnounceX, _L.HeroAnnounceY, UiTheme.Hex(0x8FD4FF), 1.2f);
                }
                else if (ev.Status == "enemyDefenseBreak")
                {
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFF8A65), 12, 260f, 13f, 0.45f, -120f, true);
                    _fx.SpawnFloat($"破防 -{Math.Round(ev.Value * 100)}% ×{ev.Turns ?? 0}", _L.EnemyCenterX, _L.EnemyCenterY - 50f, UiTheme.Hex(0xFF8A65), 1.2f);
                }
                else if (ev.Status == "stun")
                {
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY - 70f, UiTheme.Hex(0xFFF176), 12, 240f, 13f, 0.45f, -120f, true);
                    _fx.SpawnFloat($"眩晕 {ev.Turns ?? 0} 回合", _L.EnemyCenterX, _L.EnemyCenterY - 96f, UiTheme.Hex(0xFFF176), 1.25f);
                    _fx.ShakeLight();
                }
                else if (ev.Status == "dot" && ev.Target == "enemy")
                {
                    _fx.Burst(_L.EnemyCenterX, _L.EnemyCenterY, UiTheme.Hex(0xFF7043), 10, 220f, 12f, 0.42f, -120f, true);
                    _fx.SpawnFloat($"灼烧 {(int)ev.Value}/回合 ×{ev.Turns ?? 0}", _L.EnemyCenterX, _L.EnemyCenterY - 76f, UiTheme.Hex(0xFF7043), 1.1f);
                }
                else if (ev.Status == "teamDamageBuff" || ev.Status == "guaranteedCrit" || ev.Status == "elementDamageBuff" || ev.Status == "extraDragTime"
                    || ev.Status == "comboAdd" || ev.Status == "pierceVoid" || ev.Status == "pierceAbsorb" || ev.Status == "ctwFreeArrange")
                {
                    if (!didBuffFlourish)
                    {
                        didBuffFlourish = true;
                        AudioManager.PlaySkillBuff();
                        _petBar.Flourish();
                    }
                    _arenaStage?.PlayTeamBuffCastFx(ev.Status, ev.Element, _fx);
                    string txt = ev.Status == "teamDamageBuff" ? $"全队伤害 ×{ev.Value:0.##}（{ev.Turns ?? 0} 回合）"
                        : ev.Status == "guaranteedCrit" ? $"必暴击（{ev.Turns ?? 0} 回合）"
                        : ev.Status == "extraDragTime" ? $"转珠时间 +{ev.Value:0.#} 秒（{ev.Turns ?? 0} 回合）"
                        : ev.Status == "comboAdd" ? $"本回合连击 +{(int)ev.Value}！"
                        : ev.Status == "pierceVoid" ? $"贯通伤害无效（{ev.Turns ?? 1} 回合）"
                        : ev.Status == "pierceAbsorb" ? $"破除属性吸收（{ev.Turns ?? 1} 回合）"
                        : ev.Status == "ctwFreeArrange" ? $"定格布阵 {ev.Value:0.#} 秒 · 自由挪珠！"
                        : $"{BalanceDatabase.ElementName(ev.Element)}伤害 ×{ev.Value:0.##}（{ev.Turns ?? 0} 回合）";
                    _fx.SpawnStatusAnnounceFloat(txt, _L.StatusAnnounceX, _L.StatusAnnounceY, elColor);
                    if (ev.Status == "ctwFreeArrange")
                    {
                        _boardView?.ArmCtwFreeArrange((float)ev.Value);
                    }
                }
            }
            if (res.TransformTriggered)
            {
                AudioManager.PlayPetSkill();
                _fx.Flash(UiTheme.Hex(0xFF7038), 0.28f, 0.42f);
                _fx.ShakeHeavy();
                PlatformService.VibrateShort("heavy");
                _petBar.PulseEnhancedPowerImpact(petIndex, pet.Def.Element);
                _fx.SpawnStatusAnnounceFloat(
                    $"【{pet.TransformTitle}】觉醒变身！攻×1.35 · 2回合循环",
                    _L.StatusAnnounceX, _L.StatusAnnounceY, UiTheme.Hex(0xFFE066));
                yield return new WaitForSeconds(0.32f / AnimSpeed);
            }
            if (res.ImmuneControl)
            {
                _fx.SpawnFloat("免疫控制！", _L.EnemyCenterX, _L.EnemyCenterY - 76f, UiTheme.Hex(0xB0BEC5), 1.2f);
            }
            if (res.EnemyAttackDelay > 0 && !res.ImmuneControl)
            {
                _arenaStage?.TriggerEnemyIntimidateExpression();
                _fx.SpawnFloat($"威吓！攻击推迟 {res.EnemyAttackDelay} 回合", _L.EnemyCenterX, _L.EnemyCenterY - 50f, UiTheme.Hex(0xFFD54F), 1.15f);
            }
            if (res.TeamCdDelta > 0)
            {
                _arenaStage?.PlayTeamHasteBurst(_fx);
                for (int p = 0; p < _ctrl.Team.Count; p++)
                {
                    if (p == petIndex) continue;
                    Vector2 sp = _petBar.SlotPos750(p);
                    _fx.SpawnAuraRing(sp.x, sp.y - 20f, UiTheme.Hex(0xFFD54F));
                    _fx.Burst(sp.x, sp.y - 20f, UiTheme.Hex(0xFFD54F), 8, 180f, 11f, 0.45f, -150f, true);
                }
                int hastePct = Mathf.RoundToInt(Mathf.Min(100f, res.TeamCdDelta * 20f));
                _fx.SpawnFloat($"全队充能 +{hastePct}%！", _L.HeroAnnounceX, _L.HeroAnnounceY, UiTheme.Hex(0xFFD54F), 1.15f);
            }

            if (_ctrl.UndyingTriggered)
            {
                _ctrl.UndyingTriggered = false;
                _fx.SpawnStatusAnnounceFloat("敌人触发【不灭】保留 1 血！", _L.EnemyCenterX, _L.EnemyCenterY - 70f, UiTheme.Hex(0xFF8A80));
            }

            if (_ctrl.IsMultiEnemyWave)
            {
                _arenaStage?.SyncEnemySquadState(punchReticle: switchedEnemyTarget && !killedSingleInSquad);
                if (switchedEnemyTarget && !killedSingleInSquad) _hud.RefreshEnemyTargetSwitch();
                else _hud.RefreshEnemyHp();
            }
            else
            {
                _hud.RefreshEnemyHp();
            }
            _hud.RefreshHeroHp();
            _hud.RefreshEnemyCd();
            _hud.RefreshStatusIcons();
            _petBar.RefreshSkills();

            if (res.EnemyDead)
            {
                Vector2 sp = _petBar.SlotPos750(petIndex);
                var recap = res.TotalDamage > 0 ? new List<TurnPetDamageSummary>
                {
                    new TurnPetDamageSummary { SlotIndex = petIndex, SlotX750 = sp.x, SlotY750 = sp.y, Element = pet.Def.Element, Damage = res.TotalDamage },
                } : null;
                yield return HandleEnemyDefeatedRoutine(res.TotalDamage, 0, 1, recap);
                yield break;
            }

            if (res.TotalDamage > 0)
            {
                yield return new WaitForSeconds(BattleLayoutMetrics.AnimTurnTotalLeadIn);
                Vector2 sp = _petBar.SlotPos750(petIndex);
                _fx.ShowPetSlotDamageRecap(new TurnPetDamageSummary { SlotIndex = petIndex, SlotX750 = sp.x, SlotY750 = sp.y, Element = pet.Def.Element, Damage = res.TotalDamage });
            }
            else if (didBuffFlourish)
            {
                yield return new WaitForSeconds(BattleLayoutMetrics.AnimSkillBuffHold);
            }

            _busy = false;
        }

        private static void PlayEnemyActionSfx(string action)
        {
            switch (action)
            {
                case "idle":
                case "attack":
                case "chargedAttack": return;
                case "charge": AudioManager.PlaySfx("enemy_charge", 0.85f); return;
                case "phaseShift": AudioManager.PlaySfx("phase_shift", 0.85f); return;
                case "elementGate":
                case "comboGate":
                case "damageVoid":
                case "undying": AudioManager.PlaySfx("gate_activate", 0.85f); return;
                case "sealOrbs":
                case "counterSeal": AudioManager.PlaySfx("orb_seal", 0.75f); return;
                case "shield": AudioManager.PlaySfx("shield_gain", 0.45f); return;
                default: AudioManager.PlaySfx("enemy_skill", 0.60f); return;
            }
        }

        private IEnumerator RunSignatureVolleyLeaf(int petIndex, string element, Action onDone)
        {
            yield return _arenaStage.PlayPetNormalAttackRoutine(petIndex, element, isCrit: true, _fx, null);
            onDone?.Invoke();
        }

        private IEnumerator RunVolleyLeaf(Vector2 slotPos, string element, int lane, Action onDone)
        {
            yield return _fx.FireElementBladeVolleyRoutine(
                slotPos.x, slotPos.y - 60f, _L.EnemyCenterX, _L.EnemyCenterY,
                element, lane: lane, weight: "skill", crit: false);
            onDone?.Invoke();
        }

        private static string EnemySkillBannerText(EnemyActResult act)
        {
            string tSuffix = act.Turns > 0 ? $" ×{act.Turns}回" : "";
            switch (act.Action)
            {
                case "poison": return act.Value > 0 ? $"中毒！-{(int)act.Value}/回合{tSuffix}" : $"中毒！每回合持续掉血{tSuffix}";
                case "timeSqueeze": return act.Value > 0 ? $"转珠缩短 -{act.Value:0.#}秒{tSuffix}" : $"转珠时间缩短！{tSuffix}";
                case "healBlock": return $"禁疗！心珠回复减半{tSuffix}";
                case "atkDebuff":
                {
                    int pct = act.Value > 0 && act.Value < 1 ? (int)Math.Round((1.0 - act.Value) * 100) : 25;
                    return $"伤害削弱 -{pct}%{tSuffix}";
                }
                case "elementAbsorb":
                {
                    string elName = !string.IsNullOrEmpty(act.AbsorbElement) ? BalanceDatabase.ElementName(act.AbsorbElement) : "克制";
                    return $"吸收{elName}属性！{tSuffix}";
                }
                case "counterStrike": return $"进入反击态！{tSuffix}";
                case "resolve": return $"凝意！免疫控制{tSuffix}";
                case "elementGate": return act.Value > 0 ? $"五行阵盾！首消需 {(int)act.Value} 种属性{tSuffix}" : $"五行阵盾启动！{tSuffix}";
                case "comboGate": return act.Value > 0 ? $"连锁盾！首消需 {(int)act.Value} 连{tSuffix}" : $"连锁盾启动！{tSuffix}";
                case "damageVoid": return act.Value > 0 ? $"锋锐无效！超 {(int)act.Value} 归零，5 连可穿透{tSuffix}" : $"锋锐无效启动！5 连可穿透{tSuffix}";
                case "undying": return "不灭！致死伤害会留 1 血";
                default: return act.SkillName ?? "敌方技能";
            }
        }

        // ════════════ 通天塔战后机缘三选一（1:1 对齐 TowerBlessPicker.ts，在结算板之前弹出） ════════════

        private void ShowTowerBlessPickerThenVictory()
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            bool richBless = TowerService.IsMilestoneFloor(_ctx.TowerFloor)
                || (db.Root.Tower.FloorKinds != null
                    && db.Root.Tower.FloorKinds.TryGetValue(_ctx.TowerPathKind ?? "battle", out var kd)
                    && kd.RichBless);
            var choices = TowerService.RollBlessChoices(richBless);
            if (choices.Count == 0)
            {
                ShowVictoryResult(_ctrl.Finish(true));
                return;
            }
            RenderTowerBlessModal(choices, richBless);
        }

        private void RenderTowerBlessModal(List<TowerBlessDef> choices, bool richBless)
        {
            UiKit.ClearChildren(_blessLayer);
            _blessLayer.gameObject.SetActive(true);

            var scrim = UiKit.CreateImage("Scrim", _blessLayer, new Color(0.06f, 0.04f, 0.02f, 0.72f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 980f;
            const float panelH = 920f;
            var modal = UiKit.CreateRoundedPanel("BlessModal", _blessLayer, UiTheme.PanelBg, UiTheme.PanelBorder, 30, 4f, raycast: true, doubleBorder: true);
            var mrt = UiKit.AnchorCenter((RectTransform)modal.transform, 0f, 0f, panelW, panelH);

            var plaque = UiKit.CreateSpriteImage("Plaque", mrt, "subpackages/pkg-scene/images/ui/tower/bless_title_plaque.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)plaque.transform, -56f, 680f, 148f);
            var pTitle = UiKit.CreateText("Title", plaque.transform, richBless ? "获得守关机缘" : "择 一 机 缘", 48, UiTheme.Hex(0x4B3212), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)pTitle.transform, 20, 8, 20, 12);

            string subMsg = richBless ? $"第 {_ctx.TowerFloor} 层 · 珍稀机缘倾斜" : $"第 {_ctx.TowerFloor} 层 · 本轮临时构筑，重置清零";
            var subTxt = UiKit.CreateText("Sub", mrt, subMsg, 31, UiTheme.TextSub, TextAnchor.MiddleCenter, bold: true);
            UiKit.AnchorTop((RectTransform)subTxt.transform, 108f, 840f, 40f);

            int cnt = Math.Min(4, choices.Count);
            float gap = cnt >= 4 ? 14f : 22f;
            float cardW = cnt >= 4 ? 224f : 290f;
            const float cardH = 516f;
            float totalW = cnt * cardW + (cnt - 1) * gap;
            float startX = (panelW - totalW) * 0.5f;
            var owned = PlayerData.Instance.Raw.Tower.RunBlesses;

            for (int i = 0; i < cnt; i++)
            {
                var b = choices[i];
                int curStacks = owned != null && owned.TryGetValue(b.Id, out int s) ? s : 0;
                int nextStacks = Math.Min(b.MaxStacks, curStacks + 1);
                string tier = b.Tier ?? "common";
                string cardPath = tier == "epic"
                    ? "subpackages/pkg-scene/images/ui/tower/bless_card_epic.png"
                    : (tier == "rare"
                        ? "subpackages/pkg-scene/images/ui/tower/bless_card_rare.png"
                        : "subpackages/pkg-scene/images/ui/tower/bless_card_common.png");
                string badgePath = tier == "epic"
                    ? "subpackages/pkg-scene/images/ui/tower/bless_badge_epic.png"
                    : (tier == "rare"
                        ? "subpackages/pkg-scene/images/ui/tower/bless_badge_rare.png"
                        : "subpackages/pkg-scene/images/ui/tower/bless_badge_common.png");
                string tierLabel = tier == "epic" ? "奇珍" : (tier == "rare" ? "罕有" : "寻常");

                var card = UiKit.CreateSpriteImage($"Bless_{i}", mrt, cardPath, preserveAspect: false, raycast: true);
                var crt = UiKit.AnchorTopLeft((RectTransform)card.transform, startX + i * (cardW + gap), 166f, cardW, cardH);

                var badge = UiKit.CreateSpriteImage("Badge", crt, badgePath, preserveAspect: true);
                var brt = UiKit.AnchorTopRight((RectTransform)badge.transform, 10f, 12f, 78f, 78f);
                var bt = UiKit.CreateText("BT", brt, tierLabel, 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bt.transform);

                var ic = UiKit.CreateSpriteImage("BlessIc", crt, AssetLoader.TowerBlessIconPath(b.Id), preserveAspect: true);
                UiKit.AnchorTop((RectTransform)ic.transform, 78f, cnt >= 4 ? 128f : 148f, cnt >= 4 ? 128f : 148f);

                string titleStr = b.MaxStacks > 1
                    ? (curStacks > 0 ? $"{b.Name}\n({curStacks}→{nextStacks}/{b.MaxStacks})" : $"{b.Name}\n(1/{b.MaxStacks})")
                    : b.Name;
                var nameTxt = UiKit.CreateText("Name", crt, titleStr, cnt >= 4 ? 32 : 36, UiTheme.Hex(0x4B2E12), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorTop((RectTransform)nameTxt.transform, 224f, cardW - 20f, 76f);

                var descTxt = UiKit.CreateText("Desc", crt, b.DescAt(nextStacks), 30, UiTheme.TextMain, TextAnchor.UpperCenter, false, true);
                UiKit.AnchorTop((RectTransform)descTxt.transform, 310f, cardW - 24f, 184f);

                var btn = card.gameObject.AddComponent<Button>();
                btn.targetGraphic = card;
                btn.transition = Selectable.Transition.None;
                card.gameObject.AddComponent<PressScaleFeedback>();
                string bid = b.Id;
                string bname = b.Name;
                btn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.8f);
                    TowerService.PickBless(bid);
                    _blessLayer.gameObject.SetActive(false);
                    UiKit.ClearChildren(_blessLayer);
                    UiKit.ShowToast($"获得机缘 · {bname}");
                    ShowVictoryResult(_ctrl.Finish(true));
                });
            }

            // 底部重掷钮（bless_reroll_btn.png 必须 preserveAspect: false 防文字溢出）
            int rerolls = PlayerData.Instance.Raw.Tower.RunRerollsLeft;
            var rBtn = UiKit.CreateSpriteButton("RerollBtn", mrt, "subpackages/pkg-scene/images/ui/tower/bless_reroll_btn.png", () =>
            {
                if (rerolls <= 0)
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("本轮重掷已用完 · 可去传承用印记解锁更多重掷");
                    return;
                }
                if (!TowerService.ConsumeReroll()) return;
                AudioManager.PlaySfx("ui_click", 0.75f);
                var nextChoices = TowerService.RollBlessChoices(richBless);
                RenderTowerBlessModal(nextChoices, richBless);
            }, sliced: false, preserveAspect: false);
            if (rerolls <= 0) rBtn.targetGraphic.color = new Color(0.80f, 0.78f, 0.74f, 0.65f);
            var rrt = UiKit.AnchorBottom((RectTransform)rBtn.transform, 54f, 408f, 96f);
            var dice = UiKit.CreateSpriteImage("Dice", rrt, "subpackages/pkg-scene/images/ui/tower/bless_dice.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)dice.transform, 42f, 24f, 48f, 48f);
            var rTxt = UiKit.CreateText("Lbl", rrt, rerolls > 0 ? $"重掷机缘（余 {rerolls}）" : "重掷（余 0）", 32,
                rerolls > 0 ? UiTheme.Hex(0x4B3212) : UiTheme.TextDisabled, TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)rTxt.transform, 102f, 18f, 286f, 60f);
        }

        // ════════════ 胜负结算弹层（1:1 对齐 BattleResultOverlay.ts） ════════════

        private void ShowVictoryResult(BattleResultData raw)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            long durationMs = Math.Max(0L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _battleStartMs);
            StageFailStreaks[_ctrl.Stage.Id] = 0;

            // 1. 每日首胜 1.5x（对基础灵宠币和经验生效）+ 老服新客追赶加速（主线/秘境币与经验 +60%）
            bool firstWin = pd.ConsumeFirstWin();
            double fwMult = db.Root.DailyQuests?.FirstWinMult ?? 1.5;
            int baseCoins = firstWin ? (int)Math.Floor(raw.Coins * fwMult) : raw.Coins;
            int baseExp = firstWin ? (int)Math.Floor(raw.Exp * fwMult) : raw.Exp;

            bool catchupBonusApplied = false;
            if (_ctx.Mode != "tower")
            {
                double catchupMult = pd.CatchupRewardMultiplier;
                if (catchupMult > 1.001)
                {
                    baseCoins = (int)Math.Floor(baseCoins * catchupMult);
                    baseExp = (int)Math.Floor(baseExp * catchupMult);
                    catchupBonusApplied = true;
                }
            }

            // 2. 单一实发包 granted（展示与 victory_double 共用此包）
            int grantedCoins = baseCoins;
            int grantedExp = baseExp;
            int grantedLingyu = 0;
            int grantedUniv = raw.Universal;
            int grantedTowerMarks = 0;
            int grantedTickets = 0;
            int realmTierLingyu = 0;
            int realmTierCoins = 0;
            int towerMilestoneLingyu = 0;
            int descentFirstClearShards = 0;
            string descentShardPetId = null;
            bool isMainlineFirstClear = false;
            var extraLines = new List<string>();
            var newPets = new List<string>();

            if (firstWin) extraLines.Add($"每日首胜 · 奖励 ×{fwMult:0.#}");
            if (catchupBonusApplied) extraLines.Add("新秀追赶加速 · 灵宠币/经验 +60%");
            if (_ctrl.ActiveAssist != null)
            {
                var ap = db.GetPet(_ctrl.ActiveAssist.PetId);
                string apName = ap != null ? ap.Name : "灵宠";
                extraLines.Add($"仙友助战：{_ctrl.ActiveAssist.OwnerName}的{apName}本场已协助出战");
            }

            AudioManager.PlayVictorySting();

            if (_ctx.Mode == "tower")
            {
                double dropPct = db.Root.Tower.Config.BattleDropPct;
                double univPct = db.Root.Tower.Config.BattleUniversalPct;
                grantedCoins = (int)Math.Floor(baseCoins * dropPct);
                grantedExp = (int)Math.Floor(baseExp * dropPct);
                grantedUniv = (int)Math.Floor(raw.Universal * univPct);
                if (grantedCoins > 0) pd.AddCoins(grantedCoins);
                if (grantedExp > 0) pd.AddExp(grantedExp);
                if (grantedUniv > 0) pd.AddUniversalShards(grantedUniv);

                double hpPct = (double)_ctrl.HeroHp / Math.Max(1, _ctrl.HeroMaxHp);
                var (tc, ml, newRec) = TowerService.CompleteTowerFloor(
                    _ctx.TowerFloor, _ctx.TowerPathKind, hpPct, _ctrl.SnapshotSkillCharges());
                grantedTowerMarks = tc;
                towerMilestoneLingyu = ml;
                AnalyticsService.Instance.TrackTowerFloorClear(_ctx.TowerFloor, pd.Raw.Tower.BestFloor, tc);
                if (newRec) extraLines.Add($"历史最高层刷新 · 第 {_ctx.TowerFloor} 层");
                if (ml > 0) extraLines.Add($"第 {_ctx.TowerFloor} 层里程碑 · 灵玉 +{ml}");
            }
            else if (_ctx.Mode == "realm")
            {
                // 秘境：关卡掉落（币/经验/通用）+ 秘境档位奖励（灵玉/币），且只报 realmClear
                if (grantedCoins > 0) pd.AddCoins(grantedCoins);
                if (grantedExp > 0) pd.AddExp(grantedExp);
                if (grantedUniv > 0) pd.AddUniversalShards(grantedUniv);

                var tier = SecretRealmService.ResolveTier(_ctx.RealmTier, pd.ClearedChapterCount);
                realmTierLingyu = tier.Lingyu;
                realmTierCoins = tier.Coins;
                if (realmTierLingyu > 0) pd.AddLingyu(realmTierLingyu);
                if (realmTierCoins > 0) pd.AddCoins(realmTierCoins);
                pd.ReportQuest("realmClear", 1);
                AnalyticsService.Instance.TrackSecretRealmClear(_ctx.RealmId ?? _ctrl.Stage.Id, _ctrl.Stage.Element, tier.Tier, realmTierLingyu, realmTierCoins);
                extraLines.Add($"秘境档位奖励：灵玉 +{realmTierLingyu} · 灵宠币 +{realmTierCoins}");
            }
            else if (_ctx.Mode == "descent")
            {
                string bossId = _ctx.DescentBossId;
                int tierNum = _ctx.DescentTier > 0 ? _ctx.DescentTier : 1;
                if (string.IsNullOrEmpty(bossId) && DemonDescentService.TryParseStageId(_ctrl.Stage.Id, out string parsedBoss, out int parsedTier))
                {
                    bossId = parsedBoss;
                    tierNum = parsedTier;
                }
                var dOut = pd.RecordDescentClear(bossId, tierNum, raw.TurnsUsed);
                grantedCoins = dOut.GrantedCoins;
                grantedExp = dOut.GrantedExp;
                grantedLingyu = dOut.GrantedLingyu;
                grantedUniv = dOut.GrantedUniversal;
                descentFirstClearShards = dOut.GrantedShards;
                descentShardPetId = dOut.RewardPetId;
                isMainlineFirstClear = dOut.FirstClear;
                string petName = db.GetPet(dOut.RewardPetId)?.Name ?? "限定灵宠";
                if (dOut.FirstClear && dOut.GrantedShards > 0)
                    extraLines.Add($"★ 魔神首通：{petName}碎片 ×{dOut.GrantedShards} · 灵玉 +{dOut.GrantedLingyu}");
                if (dOut.GrantedEssence > 0)
                    extraLines.Add($"★ 终局独占：化境玄晶 +{dOut.GrantedEssence}（总计 {pd.ImprintEssence}）");
                if (dOut.NewSpeedMedal)
                    extraLines.Add($"★ 达成极速认证（{raw.TurnsUsed} 回合破关）！");
                else if (dOut.NewBestTurns)
                    extraLines.Add($"◆ 刷新魔神降临最佳纪录：{dOut.BestTurns} 回合");
                pd.ReportQuest("stageClear", 1);
            }
            else if (_ctx.Mode == "elementTower")
            {
                string etEl = _ctx.ElementTowerElement;
                int etFl = _ctx.ElementTowerFloor;
                if (string.IsNullOrEmpty(etEl) && ElementTowerService.TryParseStageId(_ctrl.Stage.Id, out string parsedEl, out int parsedFl))
                {
                    etEl = parsedEl;
                    etFl = parsedFl;
                }
                var etOut = pd.RecordElementTowerClear(etEl, Math.Max(1, etFl));
                grantedCoins = etOut.GrantedCoins;
                grantedExp = etOut.GrantedExp;
                grantedLingyu = etOut.GrantedLingyu;
                grantedUniv = 0;
                isMainlineFirstClear = etOut.FirstClear;
                string towerName = ElementTowerService.GetTower(etOut.Element).Name;
                if (etOut.FirstClear)
                {
                    extraLines.Add($"★ {towerName}第 {etOut.Floor} 层首通！化境玄晶 +{etOut.GrantedEssence} · 灵玉 +{etOut.GrantedLingyu}");
                }
                else
                {
                    extraLines.Add($"◆ {towerName}第 {etOut.Floor} 层演练完成 · 经验 +{etOut.GrantedExp}");
                }
                pd.ReportQuest("towerFloor", 1);
            }
            else if (_ctx.Mode == "weeklyCup")
            {
                int elapsedSec = (int)Math.Max(5L, (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _battleStartMs) / 1000L);
                var cupOut = pd.RecordWeeklyCupRun(
                    Math.Max(raw.TurnsUsed, _cupTotalCombos),
                    raw.TurnsUsed,
                    elapsedSec,
                    _cupMaxTurnDamage,
                    _cupSpecialShapes);
                grantedCoins = 0;
                grantedExp = 0;
                grantedUniv = 0;
                grantedLingyu = cupOut.GrantedLingyu;
                isMainlineFirstClear = cupOut.NewWeeklyBest;
                var sc = cupOut.Score;
                extraLines.Add($"★ 公平杯总分：{sc.TotalScore:N0}（{sc.TierLabel} · {sc.EstimatedPercentileLabel}）");
                extraLines.Add($"评分拆解：连击 {sc.ComboScore:N0} · 速度 {sc.SpeedScore:N0} · 爆发 {sc.BurstScore:N0} · 阵形 {sc.StyleScore:N0}");
                if (cupOut.NewlyClaimedTiers.Count > 0)
                {
                    string tkPart = cupOut.GrantedTickets > 0 ? $" · 召唤券 +{cupOut.GrantedTickets}" : "";
                    string essPart = cupOut.GrantedEssence > 0 ? $" · 化境玄晶 +{cupOut.GrantedEssence}" : "";
                    extraLines.Add($"解锁档位：{string.Join("/", cupOut.NewlyClaimedTiers)}（灵玉 +{cupOut.GrantedLingyu}{tkPart}{essPart}）");
                }
                if (cupOut.CrownEarnedThisRun)
                {
                    extraLines.Add($"★ 恭喜摘得永久王冠！（累计王冠 ×{cupOut.TotalCrowns}）");
                }
                else if (cupOut.NewWeeklyBest)
                {
                    extraLines.Add($"◆ 刷新本周最高纪录：{cupOut.BestScore:N0} 分");
                }
                pd.ReportQuest("stageClear", 1);
            }
            else if (_ctx.Mode == "trial")
            {
                grantedCoins = 0;
                grantedExp = 0;
                grantedUniv = 0;
                string bannerId = GachaTrialService.ResolveActiveBannerId(db);
                var (trialFirst, tk, ly) = pd.ClaimGachaTrialFirstClear(
                    bannerId,
                    GachaTrialService.FirstClearRewardTickets,
                    GachaTrialService.FirstClearRewardLingyu);
                grantedTickets = tk;
                grantedLingyu = ly;
                isMainlineFirstClear = trialFirst;
                string upName = db.GetPet(GachaTrialService.ResolveFeaturedUrId(db))?.Name ?? "当期限定 UR";
                if (trialFirst)
                {
                    extraLines.Add($"★ 首次完成【{upName}】满配试玩！已发放召唤券 +{tk}、灵玉 +{ly}");
                }
                else
                {
                    extraLines.Add($"◆ 已领过本期试玩首通礼 · 喜欢【{upName}】的话快去召唤坛请回仙队吧！");
                }
            }
            else
            {
                bool repeat = pd.IsRepeatClear(_ctrl.Stage.Id);
                isMainlineFirstClear = !repeat;
                double repPct = db.Root.Economy.Coin.RepeatClearPct;
                if (repeat)
                {
                    grantedCoins = (int)Math.Floor(baseCoins * repPct);
                    grantedExp = (int)Math.Floor(baseExp * repPct);
                    extraLines.Add($"重复通关 · 灵宠币/经验按 {(int)Math.Round(repPct * 100)}% 结算");
                }
                grantedLingyu = pd.RecordClear(_ctrl.Stage.Id, raw.Stars, baseCoins);
                if (grantedExp > 0) pd.AddExp(grantedExp);
                if (grantedUniv > 0) pd.AddUniversalShards(grantedUniv);
                // 前 3 分钟强多巴胺首抽钩子：1-1 首通直赠 1 张免费召唤券（首抽必出精选强力直伤 SSR 灵宠！）
                if (isMainlineFirstClear && _ctrl.Stage.Id == "stage_1_1")
                {
                    grantedTickets += 1;
                    pd.AddTickets(1);
                    extraLines.Add("首战大胜！点下方免费领强力 SSR");
                }
                int eliteEssence = EndgameImprintService.ComputeEliteStageEssence(_ctrl.Stage, isMainlineFirstClear);
                if (eliteEssence > 0)
                {
                    pd.AddImprintEssence(eliteEssence);
                    extraLines.Add($"★ 终局独占：化境玄晶 +{eliteEssence}（总计 {pd.ImprintEssence}）");
                }
                for (int i = 0; i < raw.BossDropPets.Count; i++)
                {
                    if (pd.UnlockPet(raw.BossDropPets[i])) newPets.Add(raw.BossDropPets[i]);
                }
                // 兜底保障：击破本章首领关时同步解锁本章配置首领灵宠（与首页通关宝箱丝带口径 100% 一致）
                if (_ctrl.Stage.IsBoss)
                {
                    string chRewardPet = db.GetChapterRewardPet(_ctrl.Stage.Chapter);
                    if (!string.IsNullOrEmpty(chRewardPet) && pd.UnlockPet(chRewardPet) && !newPets.Contains(chRewardPet))
                        newPets.Add(chRewardPet);
                }
                pd.ReportQuest("stageClear", 1);
                ShopLiveOpsService.RecordStageOutcome(pd, _ctrl.Stage.Id, victory: true);
                if (pd.CanClaimCatchupGraduation)
                {
                    extraLines.Add("新秀追赶已达成毕业条件 · 回主页领取毕业贺礼！");
                }
            }

            var trialedSkin = ShopLiveOpsService.ConsumeTrialAfterBattle(pd, pd.Team);
            if (trialedSkin != null)
            {
                extraLines.Add($"霓裳试穿完成：「{trialedSkin.Name}」本场已助战，回珍宝阁/初遇仙礼享特惠收藏！");
            }

            // 仅胜利时结算单场连击任务（对齐 BattleResultOverlay.ts:200）
            if (_maxCombo > 0) pd.ReportQuest("comboReach", 1, _maxCombo);

            AnalyticsService.Instance.TrackLevelClear(_ctrl.Stage.Id, _ctrl.Stage.Name, durationMs, raw.TurnsUsed, raw.Stars);
            _ = CloudSyncManager.Instance.FlushNowAsync("battle-victory");
            // 新手前 2 关严禁弹出系统订阅弹窗（避免抖音 1-1 刚赢就被原生弹窗截断首抽动线）
            if (pd.NormalStagesClearedCount() >= 3)
            {
                _ = PlatformService.TryRequestSubscribeAsync("victory");
            }

            // 若本战首次收服章节 Boss 灵宠，先播全屏 BossPetReveal 庆典再展结算卡
            void OpenCard()
            {
                if (this == null || !gameObject.activeInHierarchy) return;
                RenderVictoryCard(raw, grantedCoins, grantedExp, grantedLingyu, grantedUniv,
                    grantedTowerMarks, realmTierLingyu, realmTierCoins, towerMilestoneLingyu,
                    isMainlineFirstClear, extraLines, newPets,
                    descentShardPetId, descentFirstClearShards, grantedTickets);
            }

            if (newPets.Count > 0 && _guideLayer != null)
            {
                ShowBossPetRevealChain(newPets, 0, OpenCard);
            }
            else
            {
                OpenCard();
            }
        }

        private void ShowBossPetRevealChain(List<string> petIds, int idx, Action onAllDone)
        {
            if (idx >= petIds.Count || _guideLayer == null)
            {
                onAllDone?.Invoke();
                return;
            }
            var pet = BalanceDatabase.Instance.GetPet(petIds[idx]);
            if (pet == null)
            {
                ShowBossPetRevealChain(petIds, idx + 1, onAllDone);
                return;
            }
            GuideOverlays.ShowBossPetReveal(_guideLayer, pet, () => ShowBossPetRevealChain(petIds, idx + 1, onAllDone));
        }

        private sealed class ResultAuraSpinner : MonoBehaviour
        {
            public float DegPerSec = 18f;
            private void Update()
            {
                transform.Rotate(0f, 0f, -DegPerSec * Time.unscaledDeltaTime);
            }
        }

        private static IEnumerator AnimateSettlementStarsRoutine(List<RectTransform> earnedStars)
        {
            if (earnedStars == null || earnedStars.Count == 0) yield break;
            for (int i = 0; i < earnedStars.Count; i++)
            {
                var rt = earnedStars[i];
                if (rt != null) rt.localScale = Vector3.zero;
            }
            for (int i = 0; i < earnedStars.Count; i++)
            {
                var rt = earnedStars[i];
                if (rt == null) continue;
                float t = 0f;
                const float dur = 0.28f;
                while (t < dur && rt != null)
                {
                    t += Time.unscaledDeltaTime;
                    float u = Mathf.Clamp01(t / dur);
                    float sc = u < 0.65f
                        ? Mathf.Lerp(0.15f, 1.24f, BattleEasings.OutCubic(u / 0.65f))
                        : Mathf.Lerp(1.24f, 1.0f, BattleEasings.OutQuad((u - 0.65f) / 0.35f));
                    rt.localScale = Vector3.one * sc;
                    yield return null;
                }
                if (rt != null) rt.localScale = Vector3.one;
                yield return new WaitForSecondsRealtime(0.06f);
            }
        }

        /// <summary>供自动化双分辨率视觉审计直展 Style A 战斗胜利结算页（不修改玩家正式存档）。</summary>
        public void TriggerVictoryOverlayForAudit()
        {
            _resultOpen = true;
            _busy = true;
            _adDoubled = false;
            _maxCombo = Math.Max(_maxCombo, 9);
            var raw = new BattleResultData { Win = true, Stars = 3, TurnsUsed = 4 };
            RenderVictoryCard(
                raw,
                grantedCoins: 1280,
                grantedExp: 640,
                grantedLingyu: 60,
                grantedUniv: 4,
                grantedTowerMarks: 0,
                realmTierLingyu: 0,
                realmTierCoins: 0,
                towerMilestoneLingyu: 0,
                isMainlineFirstClear: true,
                extraLines: new List<string> { "★ 三星速通达成！解锁本关精英挑战模式" },
                newPets: new List<string>());
        }

        /// <summary>供自动化双分辨率视觉审计直展 Style A 战斗失利结算页（支持覆盖复活次数，不修改玩家正式存档）。</summary>
        public void TriggerDefeatOverlayForAudit(int? auditReviveRemaining = null, int auditRevivesUsedInBattle = 0)
        {
            _resultOpen = true;
            _busy = true;
            _maxCombo = Math.Max(_maxCombo, 9);
            ShowDefeatResult(auditReviveRemaining, auditRevivesUsedInBattle);
        }

        /// <summary>关闭审计结算弹层，恢复战斗界面以继续后续场景审计。</summary>
        public void HideSettlementOverlayForAudit()
        {
            AudioManager.StopSettlementSting();
            if (_resultRoot != null)
            {
                UiKit.ClearChildren(_resultRoot);
                _resultRoot.gameObject.SetActive(false);
            }
            _resultOpen = false;
            _busy = false;
        }

        private static Button CreateSettlementSecondaryButton(string name, Transform parent, string label, Action onClick, bool accentJade = false, float width = 326f, float height = 86f)
        {
            return UiKit.CreateActionButton(
                name,
                parent,
                label,
                null,
                width,
                height,
                accentJade ? "obsidian" : "cream",
                onClick,
                enabled: true,
                fontSize: 33);
        }

        private void RenderVictoryCard(
            BattleResultData raw,
            int grantedCoins, int grantedExp, int grantedLingyu, int grantedUniv,
            int grantedTowerMarks, int realmTierLingyu, int realmTierCoins, int towerMilestoneLingyu,
            bool isMainlineFirstClear, List<string> extraLines, List<string> newPets,
            string descentShardPetId = null, int descentFirstClearShards = 0, int grantedTickets = 0)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            UiKit.ClearChildren(_resultRoot);
            _resultRoot.gameObject.SetActive(true);

            // 1. 深墨青玉电影级暗幕 + 双层反向旋转鎏金旭日圣光
            var scrim = UiKit.CreateImage("Scrim", _resultRoot, UiTheme.Hex(0x051016, 0.82f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            var raysSp = AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/combo/combo_rays.png");
            if (raysSp != null)
            {
                var raysOuter = UiKit.CreateImage("VictorySunRays", _resultRoot, UiTheme.Hex(0xFFD66B, 0.44f));
                raysOuter.sprite = raysSp;
                if (BattleMaterials.Additive != null) raysOuter.material = BattleMaterials.Additive;
                var rrt = UiKit.AnchorCenter((RectTransform)raysOuter.transform, 0f, 430f, 1120f, 1120f);
                rrt.gameObject.AddComponent<ResultAuraSpinner>().DegPerSec = 14f;

                var raysInner = UiKit.CreateImage("VictorySunRaysInner", _resultRoot, UiTheme.Hex(0xFFF0B4, 0.28f));
                raysInner.sprite = raysSp;
                if (BattleMaterials.Additive != null) raysInner.material = BattleMaterials.Additive;
                var rrt2 = UiKit.AnchorCenter((RectTransform)raysInner.transform, 0f, 430f, 760f, 760f);
                rrt2.gameObject.AddComponent<ResultAuraSpinner>().DegPerSec = -9f;
            }
            var crestHalo = UiKit.CreateImage("VictoryHalo", _resultRoot, UiTheme.Hex(0xFFE698, 0.56f));
            crestHalo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorCenter((RectTransform)crestHalo.transform, 0f, 446f, 720f, 720f);

            // 2. 旗舰 4× 超采「凯旋鎏金 × 宣白玉瓷」主卡片壳（956×1180）
            const float cardW = 956f;
            const float cardH = 1180f;
            var card = UiKit.CreateFlagshipModalFrame("ResultCard", _resultRoot, "victory", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, -40f, cardW, cardH);

            // 3. 顶部深墨青玉鎏金礼赞冠区（内嵌 4× 超采玄玉冠板）
            const float headerH = 276f;
            var headerBand = UiKit.CreateFlagshipPanel("VictoryHeaderBand", crt, "obsidian");
            var hrt = UiKit.AnchorTop((RectTransform)headerBand.transform, 22f, cardW - 44f, headerH);

            // 红匾与探头一起上移。红匾只占冠板顶部 32，底部战报胶囊从 212 开始。
            const float plaqueTop = -114f;
            var peek = UiKit.CreateSpriteImage("VictoryPeek", crt, "subpackages/pkg-scene/images/ui/panel/battle_victory_peek.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)peek.transform, plaqueTop - 144f, 356f, 186f);

            var plaque = UiKit.CreateNamePlaque("VictoryPlaque", crt, "战斗胜利", plate: "victory", width: 736f, height: 168f, fontSize: 58);
            UiKit.AnchorTop(plaque, plaqueTop, 736f, 168f);

            // 4. 拱形三星仪典展示（4× 超采切面宝石金星 ui_star_lit + 暗玉星槽 ui_star_dim + 金晕底座 + 砸入动效）
            const float rowCenter = 124f;
            if (_ctx.Mode != "tower")
            {
                var starRowRt = UiKit.CreateRect("VictoryStarArch", hrt);
                UiKit.AnchorTop(starRowRt, rowCenter - 57f, 400f, 114f);
                var starLitSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_star_lit.png")
                    ?? AssetLoader.LoadSpriteSync("subpackages/pkg-battle/images/ui/battle/battle_pet_star.png");
                var starDimSp = AssetLoader.LoadSpriteSync("images/ui/modal/ui_star_dim.png") ?? starLitSp;
                var earnedStarRts = new List<RectTransform>();
                float[] starXs = { -122f, 0f, 122f };
                float[] starYs = { -8f, 10f, -8f };
                float[] starSzs = { 92f, 112f, 92f };
                for (int i = 0; i < 3; i++)
                {
                    bool earned = i < raw.Stars;
                    if (earned)
                    {
                        var glow = UiKit.CreateImage($"StarGlow_{i}", starRowRt, UiTheme.Hex(0xFFD864, 0.66f));
                        glow.sprite = UiSprites.SoftRadialAura();
                        UiKit.AnchorCenter((RectTransform)glow.transform, starXs[i], starYs[i], starSzs[i] * 1.72f, starSzs[i] * 1.72f);
                    }
                    var st = UiKit.CreateImage($"Star_{i}", starRowRt,
                        earned ? Color.white : (starDimSp != starLitSp ? Color.white : new Color(0.58f, 0.68f, 0.72f, 0.42f)));
                    st.sprite = earned ? starLitSp : starDimSp;
                    st.preserveAspect = true;
                    var srt = UiKit.AnchorCenter((RectTransform)st.transform, starXs[i], starYs[i], starSzs[i], starSzs[i]);
                    if (earned) earnedStarRts.Add(srt);
                }
                StartCoroutine(AnimateSettlementStarsRoutine(earnedStarRts));
            }
            else
            {
                var towerTag = UiKit.CreateText("TowerClearTag", hrt, $"通天塔 · 第 {Mathf.Max(1, pd.Raw.Tower.RunFloor)} 层破关", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorTop((RectTransform)towerTag.transform, rowCenter - 26f, 400f, 52f);
                towerTag.resizeTextForBestFit = true;
                towerTag.resizeTextMinSize = 30;
                towerTag.resizeTextMaxSize = 38;
                UiKit.AddOutline(towerTag, UiTheme.Hex(0x09161B), 2.2f);
            }

            // 战报数据黑曜石细胶囊（关卡名 · 回合数 · 最高连击）
            string stageCaption = _ctrl?.Stage != null ? _ctrl.Stage.Name : "本关";
            var statPill = UiKit.CreatePill("StatPill", hrt, UiTheme.Hex(0x09171D, 0.96f), UiTheme.Hex(0xE2BA64, 0.76f), 2.0f);
            var sprt = UiKit.AnchorBottom((RectTransform)statPill.transform, 16f, 812f, 48f);
            var statTxt = UiKit.CreateText("StatText", sprt, $"{stageCaption}   ·   {raw.TurnsUsed} 回合   ·   最高 {_maxCombo} 连击", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)statTxt.transform, 16f, 2f, 16f, 2f);

            BuildVictoryHeaderActions(hrt, rowCenter, stageCaption, raw.TurnsUsed);

            // 5. 宣白玉瓷战利品陈列区（精致标题饰栏 + 4× 内凹宣白托盘 + 鎏金雕边珍宝战利品卡 + 青玉丝带提示条）
            float curY = 22f + headerH + 18f;

            var secRow = UiKit.CreateRect("RewardDivider", crt);
            UiKit.AnchorTop(secRow, curY, 864f, 42f);
            var lineL = UiKit.CreateImage("LineL", secRow, UiTheme.Hex(0xC8A556, 0.80f));
            UiKit.AnchorCenter((RectTransform)lineL.transform, -248f, 0f, 224f, 2.6f);
            var lineR = UiKit.CreateImage("LineR", secRow, UiTheme.Hex(0xC8A556, 0.80f));
            UiKit.AnchorCenter((RectTransform)lineR.transform, 248f, 0f, 224f, 2.6f);
            var secTitle = UiKit.CreateText("SecTitle", secRow, "◆ 通关战利品 ◆", 34, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorCenter((RectTransform)secTitle.transform, 0f, 0f, 280f, 42f);
            curY += 46f;

            var rewardItems = new List<(string icon, string label, int amount, bool doublable, string tag, bool rare)>();
            if (grantedTickets > 0)
                rewardItems.Add(("images/ui/icon/currency_ticket.png", "召唤券", grantedTickets, false, _ctx.Mode == "trial" ? "试玩礼" : "首战礼", true));
            if (descentFirstClearShards > 0 && !string.IsNullOrEmpty(descentShardPetId))
                rewardItems.Add((AssetLoader.PetAvatarPath(descentShardPetId), "限定碎片", descentFirstClearShards, false, "首通", true));
            if (grantedTowerMarks > 0) rewardItems.Add(("subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png", "登塔印记", grantedTowerMarks, true, "", true));
            if (grantedCoins > 0) rewardItems.Add(("images/ui/icon/currency_coin.png", "灵宠币", grantedCoins, true, "", false));
            if (grantedExp > 0) rewardItems.Add(("images/ui/icon/currency_exp.png", "历练经验", grantedExp, true, "", false));
            if (grantedLingyu > 0) rewardItems.Add(("images/ui/icon/currency_lingyu.png", "首通灵玉", grantedLingyu, true, isMainlineFirstClear ? "首通" : "", true));
            if (grantedUniv > 0) rewardItems.Add(("images/ui/icon/currency_shard.png", "通用碎片", grantedUniv, true, "", true));

            var bodyBox = UiKit.CreateFlagshipPanel("BodyBox", crt, "well");
            var bbrt = UiKit.AnchorTop((RectTransform)bodyBox.transform, curY, 888f, 396f);

            var doublableRefs = new List<(Text txt, int baseAmt)>();
            float boxInnerY = 20f;
            if (rewardItems.Count > 0)
            {
                int n = rewardItems.Count;
                float chipGap = 16f;
                float chipW = Mathf.Min(202f, (840f - chipGap * (n - 1)) / Math.Max(1, n));
                const float chipH = 220f;
                float totalW = n * chipW + (n - 1) * chipGap;
                float sx = (888f - totalW) * 0.5f;

                for (int i = 0; i < n; i++)
                {
                    var item = rewardItems[i];
                    var chip = UiKit.CreateFlagshipPanel($"Rwd_{i}", bbrt, item.rare ? "loot_gold" : "loot");
                    var chRt = UiKit.AnchorTopLeft((RectTransform)chip.transform, sx + i * (chipW + chipGap), boxInnerY, chipW, chipH);

                    if (item.rare)
                    {
                        var rHalo = UiKit.CreateImage("RareHalo", chRt, UiTheme.Hex(0xFFE07A, 0.56f));
                        rHalo.sprite = UiSprites.SoftGoldHalo();
                        UiKit.AnchorTop((RectTransform)rHalo.transform, 4f, 124f, 124f);
                    }

                    // 柔光图标圆托（珍宝展示感）
                    var icPlate = UiKit.CreateImage("IcPlate", chRt, Color.white);
                    icPlate.sprite = UiSprites.Circle(
                        item.rare ? UiTheme.Hex(0xFFF6D6, 0.92f) : UiTheme.Hex(0x162C34, 0.10f),
                        item.rare ? UiTheme.Hex(0xE8AA34, 0.85f) : UiTheme.Hex(0xD9B66B, 0.55f),
                        2.2f, 96);
                    UiKit.AnchorTop((RectTransform)icPlate.transform, 18f, 98f, 98f);

                    var ic = UiKit.CreateSpriteImage("Ic", chRt, item.icon, preserveAspect: true);
                    UiKit.AnchorTop((RectTransform)ic.transform, 25f, 84f, 84f);

                    if (!string.IsNullOrEmpty(item.tag))
                    {
                        var tagBg = UiKit.CreateRoundedPanel("Tag", chRt, UiTheme.Hex(0xB8241C), UiTheme.Hex(0xFFE08C), 10, 1.8f);
                        var trt = UiKit.AnchorTopLeft((RectTransform)tagBg.transform, 6f, 6f, 76f, 34f);
                        var tt = UiKit.CreateText("T", trt, item.tag, 30, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, bold: true);
                        UiKit.Stretch((RectTransform)tt.transform);
                    }

                    var valTxt = UiKit.CreateText("Val", chRt, $"+{item.amount}", 38, UiTheme.Hex(0x944F08), TextAnchor.MiddleCenter, bold: true);
                    UiKit.AnchorTop((RectTransform)valTxt.transform, 122f, chipW - 8f, 44f);
                    var lblTxt = UiKit.CreateText("Lbl", chRt, item.label, 30, UiTheme.TextMain, TextAnchor.MiddleCenter, bold: true);
                    UiKit.AnchorTop((RectTransform)lblTxt.transform, 170f, chipW - 8f, 38f);
                    if (item.doublable) doublableRefs.Add((valTxt, item.amount));
                }
                boxInnerY += chipH + 16f;
            }

            // 额外明细 / Boss 进度 / 三星回合门槛（旗舰青玉丝带信息条）
            var notes = new List<string>();
            if (newPets.Count > 0)
                notes.Add($"★ 收服新灵宠：{string.Join("、", newPets.ConvertAll(id => db.GetPet(id)?.Name ?? id))}");
            for (int i = 0; i < extraLines.Count; i++) notes.Add(extraLines[i]);
            if (isMainlineFirstClear && BossProgressHints.TryGetValue(_ctrl.Stage.Id, out string bossHint))
                notes.Add($"◆ {bossHint}");
            if (_ctx.Mode != "tower" && raw.Stars < 3 && _ctrl.Stage.StarTurnLimit > 0)
                notes.Add($"提示：{_ctrl.Stage.StarTurnLimit} 回合内通关可获三星评价");

            var noteCard = UiKit.CreateFlagshipPanel("NoteBand", bbrt, "note_jade");
            var ncrt = UiKit.AnchorBottom((RectTransform)noteCard.transform, 16f, 840f, 122f);
            string finalNotes = notes.Count > 0 ? string.Join("\n", notes) : "状态火热！继续征程挑战更高关卡吧！";
            var noteTxt = UiKit.CreateText("Notes", ncrt, finalNotes, 30, UiTheme.TextTitle, TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)noteTxt.transform, 20f, 8f, 20f, 8f);

            // 6. 主线把高亮留给原队续关，视频奖励保留在原位；1-1 首通结算零广告干扰，全屏焦点留给「免费召唤强力 SSR」！
            bool isStage1_1FirstSummonVictory = _ctx.Mode == "mainline"
                && _ctrl.Stage.Id == "stage_1_1"
                && pd.Tickets > 0
                && !pd.IsTutorialDone("firstSummonGuarantee");
            int extraMult = Math.Max(1, db.Root.AdRewardMult - 1);
            bool hasDoubleVal = (grantedCoins + grantedExp + grantedLingyu + grantedUniv + grantedTowerMarks) > 0;
            if (!isStage1_1FirstSummonVictory && !_adDoubled && hasDoubleVal && pd.AdRemainingToday("victory_double") > 0)
            {
                AnalyticsService.Instance.TrackAdEntryShow("victory_double", "rewarded",
                    new Dictionary<string, object> { ["stage_id"] = _ctrl.Stage.Id, ["mode"] = _ctx.Mode });
                int extraLingyu = grantedLingyu * extraMult;
                int extraExp = grantedExp * extraMult;
                string doubleBtnLabel = extraLingyu > 0
                    ? $"看视频翻倍 · 额外领 +{extraLingyu} 灵玉"
                    : (extraExp > 0
                        ? $"看视频翻倍 · 额外领 +{extraExp} 经验"
                        : $"看视频 · 奖励 ×{db.Root.AdRewardMult}（今日余 {pd.AdRemainingToday("victory_double")}）");
                Button adBtn = null;
                adBtn = UiKit.CreateActionButton(
                    "DoubleAdBtn",
                    crt,
                    doubleBtnLabel,
                    null,
                    720f,
                    96f,
                    "success",
                    async () =>
                {
                    if (_adDoubled || _adBusy) return;
                    _adBusy = true;
                    try
                    {
                        var extra = new Dictionary<string, object> { ["stage_id"] = _ctrl.Stage.Id, ["mode"] = _ctx.Mode };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("victory_double", extra);
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { UiKit.ShowToast("广告未看完，未发放额外奖励"); return; }
                        if (!pd.ConsumeAdUsage("victory_double")) { UiKit.ShowToast("今日翻倍次数已用完"); return; }
                        _adDoubled = true;
                        if (grantedCoins > 0) pd.AddCoins(grantedCoins * extraMult);
                        if (grantedExp > 0) pd.AddExp(grantedExp * extraMult);
                        if (grantedLingyu > 0) pd.AddLingyu(grantedLingyu * extraMult);
                        if (grantedUniv > 0) pd.AddUniversalShards(grantedUniv * extraMult);
                        if (grantedTowerMarks > 0) pd.AddTowerCoins(grantedTowerMarks * extraMult);
                        AudioManager.PlayRewardGet();
                        SceneFx.SpawnSparkBurst(bbrt, Vector2.zero, UiTheme.Gold, 18);
                        StartCoroutine(RollUpDoubledRewardsRoutine(doublableRefs, db.Root.AdRewardMult));
                        if (adBtn != null)
                        {
                            adBtn.interactable = false;
                            var lbl = adBtn.GetComponentInChildren<Text>();
                            if (lbl != null) lbl.text = $"奖励已翻倍 ×{db.Root.AdRewardMult} ✓";
                        }
                        if (noteTxt != null)
                        {
                            string baseNote = noteTxt.text;
                            noteTxt.text = (string.IsNullOrEmpty(baseNote) ? "" : baseNote + "\n")
                                + $"★ 广告翻倍已到账（总计 ×{db.Root.AdRewardMult}）";
                        }
                        UiKit.ShowToast($"奖励已翻倍 ×{db.Root.AdRewardMult}！");
                    }
                    finally
                    {
                        _adBusy = false;
                    }
                },
                    enabled: true,
                    fontSize: 31,
                    iconPath: "images/ui/shop/shop_icon_play.png");
                var adBtnRt = UiKit.AnchorBottom((RectTransform)adBtn.transform, 276f, 720f, 96f);
                if (_ctx.Mode == "mainline" && pd.NormalStagesClearedCount() <= 4)
                {
                    UiKit.AttachSheenSweep(adBtnRt, new Color(0.86f, 1.00f, 0.90f, 0.30f), periodSec: 2.8f, sweepSec: 0.72f);
                }
            }

            async void GoHomeWithOptionalInterstitial()
            {
                AudioManager.StopSettlementSting();
                if (!_adDoubled && PlatformService.IsMinigame)
                {
                    await PlatformService.TryShowInterstitialAsync("victory_home");
                    if (this == null || !gameObject.activeInHierarchy) return;
                }
                _router.OpenHome();
            }

            if (_ctx.Mode == "tower")
            {
                var contBtn = UiKit.CreateActionButton("TowerNext", crt, "继续下一层", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    _ctx.OnCustomFinish?.Invoke(true, (double)_ctrl.HeroHp / Math.Max(1, _ctrl.HeroMaxHp));
                    if (_ctx.OnCustomFinish == null) _router.OpenTower();
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)contBtn.transform, 152f, 720f, 98f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回主页", GoHomeWithOptionalInterstitial, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 40f, 720f, 86f);
            }
            else if (_ctx.Mode == "elementTower")
            {
                string etEl = _ctx.ElementTowerElement;
                int etFl = _ctx.ElementTowerFloor;
                if (string.IsNullOrEmpty(etEl) && ElementTowerService.TryParseStageId(_ctrl.Stage.Id, out string pEl, out int pFl))
                {
                    etEl = pEl;
                    etFl = pFl;
                }
                int nextFl = Math.Min(ElementTowerService.MaxFloorPerElement, etFl + 1);
                bool hasNext = etFl < ElementTowerService.MaxFloorPerElement;
                var nextBtn = UiKit.CreateActionButton("ElTowerNext", crt, hasNext ? $"挑战第 {nextFl} 层" : "返回五行试炼塔", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    if (hasNext)
                    {
                        var st = ElementTowerService.BuildAndRegisterFloorStage(etEl, nextFl, db);
                        _router.OpenBattle(new BattleLaunchContext
                        {
                            Mode = "elementTower",
                            StageId = st.Id,
                            ElementTowerElement = etEl,
                            ElementTowerFloor = nextFl,
                        });
                    }
                    else
                    {
                        _router.OpenTower();
                    }
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)nextBtn.transform, 152f, 720f, 98f);

                var backTowerBtn = CreateSettlementSecondaryButton("BackTowerBtn", crt, "返回通天塔", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenTower();
                }, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)backTowerBtn.transform, 40f, 720f, 86f);
            }
            else if (_ctx.Mode == "realm")
            {
                var backBtn = UiKit.CreateActionButton("RealmBack", crt, "返回秘境", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenSecretRealm();
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)backBtn.transform, 152f, 720f, 98f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回主页", GoHomeWithOptionalInterstitial, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 40f, 720f, 86f);
            }
            else if (_ctx.Mode == "descent")
            {
                var backBtn = UiKit.CreateActionButton("DescentBack", crt, "返回魔神降临", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenHome();
                    _router.OpenOverlay(OverlayKind.DemonDescent, _ctx.DescentBossId);
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)backBtn.transform, 152f, 720f, 98f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回主页", GoHomeWithOptionalInterstitial, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 40f, 720f, 86f);
            }
            else if (_ctx.Mode == "weeklyCup")
            {
                var retryCup = UiKit.CreateActionButton("CupRetry", crt, "再冲一次高分（零体力）", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenBattle(new BattleLaunchContext { Mode = "weeklyCup", StageId = _ctrl.Stage.Id });
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)retryCup.transform, 152f, 720f, 98f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回荣光榜", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenHome();
                    _router.OpenOverlay(OverlayKind.Rank);
                }, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 40f, 720f, 86f);
            }
            else if (_ctx.Mode == "trial")
            {
                var gachaBtn = UiKit.CreateActionButton("TrialGoGacha", crt, "立即去召唤 · 迎请本期 UP", null, 720f, 98f, "gold", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenGacha();
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)gachaBtn.transform, 152f, 720f, 98f);

                var retryTrial = CreateSettlementSecondaryButton("TrialRetry", crt, "再试玩一次", () =>
                {
                    AudioManager.StopSettlementSting();
                    _router.OpenBattle(new BattleLaunchContext { Mode = "trial", StageId = _ctrl.Stage.Id });
                }, width: 720f, height: 86f);
                UiKit.AnchorBottom((RectTransform)retryTrial.transform, 40f, 720f, 86f);
            }
            else
            {
                StageDef nextStage = pd.IsEliteStageId(_ctrl.Stage.Id)
                    ? pd.NextUnlockedEliteStage(_ctrl.Stage.Id)
                    : db.NextMainlineStage(_ctrl.Stage.Id);
                if (nextStage != null && !pd.IsEliteStageId(nextStage.Id) && !pd.IsUnlocked(nextStage)) nextStage = null;

                bool mainline = _ctx.Mode == "mainline" && db.MainlineStageIds.Contains(_ctrl.Stage.Id);
                if (mainline && nextStage != null)
                {
                    BuildMainlineContinuation(crt, nextStage);
                }
                else if (nextStage != null)
                {
                    string nextMode = pd.IsEliteStageId(nextStage.Id) ? "elite" : "mainline";
                    var nextBtn = UiKit.CreateActionButton("NextBtn", crt, "下一关", null, 720f, 98f, "gold", () =>
                    {
                        AudioManager.StopSettlementSting();
                        _router.OpenTeam(nextStage.Id, new BattleLaunchContext { Mode = nextMode, StageId = nextStage.Id });
                    }, fontSize: 38);
                    UiKit.AnchorBottom((RectTransform)nextBtn.transform, 152f, 720f, 98f);
                }

                string retryLabel = isStage1_1FirstSummonVictory && nextStage != null
                    ? $"直接下一关 ({nextStage.Chapter}-{nextStage.Index})"
                    : (mainline ? $"再战 · {MainlineEntry.CostLabel(StaminaService.StageStaminaCost(_ctrl.Stage))}" : "再打一次");
                var retryBtn = CreateSettlementSecondaryButton("RetryBtn", crt, retryLabel, () =>
                {
                    if (isStage1_1FirstSummonVictory && nextStage != null)
                    {
                        ContinueMainline(nextStage, editTeam: false);
                        return;
                    }
                    if (mainline)
                    {
                        ContinueMainline(_ctrl.Stage, editTeam: false);
                        return;
                    }
                    int cost = StaminaService.StageStaminaCost(_ctrl.Stage, false, false, db);
                    if (!pd.HasStamina(cost)) { _router.OpenOverlay(OverlayKind.Stamina, cost.ToString()); return; }
                    AudioManager.StopSettlementSting();
                    _router.OpenBattle(new BattleLaunchContext { Mode = _ctx.Mode, StageId = _ctrl.Stage.Id });
                }, width: 348f, height: 86f);
                UiKit.AnchorBottom((RectTransform)retryBtn.transform, 40f, 348f, 86f, -186f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回主页", GoHomeWithOptionalInterstitial, width: 348f, height: 86f);
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 40f, 348f, 86f, 186f);
            }
        }

        private void BuildVictoryHeaderActions(RectTransform header, float centerY, string stageCaption, int turns)
        {
            // 中间 400 留给星排或塔层，左右独立热区；仅当两种分享都可用时才分行。
            const float margin = 26f, width = 224f, height = 86f, gap = 14f;
            var damage = UiKit.CreateButton("DmgBreakdownBtn", header, "伤害统计",
                UiTheme.Hex(0x102C38, 0.96f), UiTheme.Hex(0x88F6DC), 32,
                () => ShowBattleDamageBreakdownModal(), cornerRadius: 20);
            UiKit.AnchorTopLeft((RectTransform)damage.transform, margin, centerY - height / 2, width, height);

            bool highlight = _maxCombo >= 7 || _ctx.Mode == "weeklyCup" || _ctx.Mode == "descent"
                || _ctx.Mode == "trial" || (_ctrl?.Stage?.IsBoss ?? false);
            bool video = PlatformService.IsRecorderSupported();
            bool stacked = highlight && video;
            float shareHeight = stacked ? 70f : height;
            float offset = stacked ? (shareHeight + gap) / 2 : 0f;
            float top = centerY - shareHeight / 2;
            if (highlight)
            {
                var report = UiKit.CreateWarmGoldCtaButton("HighlightCardBtn", header, "炫耀战报", width, shareHeight,
                    () => ShowBattleHighlightCardModal(stageCaption, turns, _maxCombo, _cupMaxTurnDamage), fontSize: 32);
                UiKit.AnchorTopRight((RectTransform)report.transform, margin, top - offset, width, shareHeight);
            }
            if (video)
            {
                PlatformService.StopVideoRecording();
                var chip = AddDouyinVideoShareChip(header, victory: true);
                UiKit.AnchorTopRight(chip, margin, top + offset, width, shareHeight);
            }
        }

        private void BuildMainlineContinuation(RectTransform parent, StageDef next)
        {
            AssetLoader.PrewarmBattleStageAssets(next);
            var pd = PlayerData.Instance;
            bool offerFirstSummon = _ctrl?.Stage?.Id == "stage_1_1"
                && pd != null && pd.Tickets > 0 && !pd.IsTutorialDone("firstSummonGuarantee");
            if (offerFirstSummon)
            {
                // 1-1 首通结算全屏唯一金色主焦钮：0 干扰直奔免费 SSR 首抽！
                var gachaCta = UiKit.CreateActionButton("FirstSummonBtn", parent, "免费召唤强力 SSR ›", "首战赠券 · 必得高爆发 SSR",
                    720f, 118f, "gold", () =>
                    {
                        if (_adBusy || !isActiveAndEnabled) return;
                        AudioManager.StopSettlementSting();
                        AnalyticsService.Instance.TrackTutorialStep("post_1_1_goto_gacha");
                        _router.OpenGacha();
                    }, fontSize: 38);
                var gachaRt = UiKit.AnchorBottom((RectTransform)gachaCta.transform, 152f, 720f, 118f);
                UiKit.AttachSheenSweep(gachaRt, new Color(1.00f, 0.96f, 0.72f, 0.36f), periodSec: 2.6f, sweepSec: 0.72f);
                GuideOverlays.CreateSculptedPointerHand(gachaRt, new Vector2(262f, -18f), size: 108f, anchorBottom: false, animateTap: true);
                return;
            }

            // 1-2 首通后黄金第 4 拍：体验「灵宠升级战力暴涨」防 1-4/1-5 刮痧流失
            bool offerFirstUpgrade = _ctrl?.Stage?.Id == "stage_1_2"
                && pd != null
                && !pd.IsTutorialDone("firstPetUpgrade")
                && pd.Exp >= 20;
            if (offerFirstUpgrade)
            {
                string upgradePetId = !string.IsNullOrEmpty(pd.FirstSummonPetId) && pd.IsOwned(pd.FirstSummonPetId)
                    ? pd.FirstSummonPetId
                    : (pd.Team.Count > 0 ? pd.Team[0] : null);
                if (!string.IsNullOrEmpty(upgradePetId) && pd.CanLevelUp(upgradePetId))
                {
                    var nextDirect = CreateSettlementSecondaryButton("NextBtn", parent, $"直接 {next.Chapter}-{next.Index}",
                        () => ContinueMainline(next, editTeam: false), width: 248f, height: 108f);
                    UiKit.AnchorBottom((RectTransform)nextDirect.transform, 148f, 248f, 108f, -236f);

                    var upCta = UiKit.CreateActionButton("FirstUpgradeBtn", parent, "升级灵宠 ›", $"战力暴涨 · 备战 {next.Chapter}-{next.Index}",
                        448f, 108f, "gold", () =>
                        {
                            if (_adBusy || !isActiveAndEnabled) return;
                            AudioManager.StopSettlementSting();
                            AnalyticsService.Instance.TrackTutorialStep("post_1_2_goto_upgrade", new Dictionary<string, object>
                            {
                                ["pet_id"] = upgradePetId,
                            });
                            PetDetailView.ArmPostUpgradeQuickBattle(next.Id, $"{next.Chapter}-{next.Index}");
                            _router.OpenPetDetail(upgradePetId, () => _router.OpenBattle(new BattleLaunchContext
                            {
                                Mode = "mainline",
                                StageId = next.Id,
                            }));
                        }, fontSize: 36);
                    var upRt = UiKit.AnchorBottom((RectTransform)upCta.transform, 148f, 448f, 108f, 136f);
                    UiKit.AttachSheenSweep(upRt, new Color(1.00f, 0.96f, 0.72f, 0.34f), periodSec: 2.8f, sweepSec: 0.72f);
                    GuideOverlays.CreateSculptedPointerHand(upRt, new Vector2(168f, -18f), size: 100f, anchorBottom: false, animateTap: true);
                    return;
                }
            }

            var edit = CreateSettlementSecondaryButton("NextTeamBtn", parent, "调整编队",
                () => ContinueMainline(next, editTeam: true), width: 248f, height: 108f);
            UiKit.AnchorBottom((RectTransform)edit.transform, 148f, 248f, 108f, -236f);

            string cost = MainlineEntry.CostLabel(StaminaService.StageStaminaCost(next));
            var start = UiKit.CreateActionButton("NextBtn", parent, "原队下一关",
                $"{next.Chapter}-{next.Index} · {cost}", 448f, 108f, "gold",
                () => ContinueMainline(next, editTeam: false), fontSize: 38);
            UiKit.AnchorBottom((RectTransform)start.transform, 148f, 448f, 108f, 136f);
        }

        private void ContinueMainline(StageDef stage, bool editTeam)
        {
            // 路由切换时 GameBootstrap 同步停用旧视图，防止连点复用同一张结算卡。
            if (_adBusy || !isActiveAndEnabled) return;
            AudioManager.StopSettlementSting();
            MainlineEntry.Open(_router, stage, editTeam);
        }

        private static IEnumerator RollUpDoubledRewardsRoutine(List<(Text txt, int baseAmt)> items, int mult)
        {
            if (items == null || items.Count == 0) yield break;
            float t = 0f;
            const float dur = 0.55f;
            while (t < dur)
            {
                t += Time.deltaTime;
                float u = BattleEasings.OutQuad(Mathf.Clamp01(t / dur));
                for (int i = 0; i < items.Count; i++)
                {
                    if (items[i].txt == null) continue;
                    int cur = Mathf.RoundToInt(Mathf.Lerp(items[i].baseAmt, items[i].baseAmt * mult, u));
                    items[i].txt.text = $"+{cur}";
                    items[i].txt.color = UiTheme.TextPositive;
                }
                yield return null;
            }
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].txt == null) continue;
                items[i].txt.text = $"+{items[i].baseAmt * mult}";
            }
        }

        private static Button CreateSettlementIconShortcutButton(
            string name,
            Transform parent,
            string label,
            string iconPath,
            bool primaryGold,
            float width,
            Action onClick)
        {
            return UiKit.CreateActionButton(
                name,
                parent,
                label,
                null,
                width,
                88f,
                primaryGold ? "gold" : "obsidian",
                onClick,
                enabled: true,
                fontSize: 30,
                iconPath: iconPath);
        }

        private static void CreateRevivePipOrb(Transform parent, string name, float leftX, float topY, float size, bool lit)
        {
            if (lit)
            {
                var aura = UiKit.CreateImage($"{name}_Aura", parent, UiTheme.Hex(0x4DF0BD, 0.36f));
                aura.sprite = UiSprites.SoftRadialAura();
                float auraSz = size * 1.48f;
                UiKit.AnchorTopLeft((RectTransform)aura.transform, leftX - (auraSz - size) * 0.5f, topY - (auraSz - size) * 0.5f, auraSz, auraSz);
            }

            var socket = UiKit.CreateImage(name, parent, Color.white);
            socket.sprite = lit
                ? UiSprites.Circle(UiTheme.Hex(0x133B38, 0.96f), UiTheme.ChampagneGold, 2.4f, 64)
                : UiSprites.Circle(UiTheme.Hex(0x0A171B, 0.92f), UiTheme.Hex(0x4C686E, 0.80f), 2.0f, 64);
            var srt = UiKit.AnchorTopLeft((RectTransform)socket.transform, leftX, topY, size, size);

            var heart = UiKit.CreateSpriteImage("Heart", srt, "images/orb/orb_heart.png", preserveAspect: true);
            heart.color = lit ? Color.white : new Color(0.55f, 0.66f, 0.68f, 0.24f);
            float heartSz = lit ? size * 0.78f : size * 0.64f;
            UiKit.AnchorCenter((RectTransform)heart.transform, 0f, 0f, heartSz, heartSz);
        }

        private void ShowDefeatResult(int? auditReviveRemaining = null, int auditRevivesUsedInBattle = 0)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            long durationMs = Math.Max(0L, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - _battleStartMs);
            int defeatExp = _ctrl.DefeatExpRefund();
            _defeatCommitted = false;

            int projectedFailStreak = (StageFailStreaks.TryGetValue(_ctrl.Stage.Id, out int prevFails) ? prevFails : 0) + 1;

            void CommitDefeat(Action navigate)
            {
                AudioManager.StopSettlementSting();
                if (!_defeatCommitted)
                {
                    _defeatCommitted = true;
                    StageFailStreaks[_ctrl.Stage.Id] = projectedFailStreak;
                    if (defeatExp > 0) pd.AddExp(defeatExp);
                    if (_ctx.Mode == "tower") TowerService.FailTowerFloor();
                    else if (_ctx.Mode != "realm" && _ctx.Mode != "trial") ShopLiveOpsService.RecordStageOutcome(pd, _ctrl.Stage.Id, victory: false);
                    ShopLiveOpsService.ConsumeTrialAfterBattle(pd, pd.Team);
                    _ctrl.Finish(false);
                    AnalyticsService.Instance.TrackLevelFail(_ctrl.Stage.Id, _ctrl.Stage.Name, durationMs, _ctrl.TurnsUsed, "defeat");
                    _ = CloudSyncManager.Instance.FlushNowAsync("battle-defeat");
                }
                navigate?.Invoke();
            }

            AudioManager.PlayGameOverSting();

            UiKit.ClearChildren(_resultRoot);
            _resultRoot.gameObject.SetActive(true);

            var scrim = UiKit.CreateImage("Scrim", _resultRoot, UiTheme.Hex(0x061016, 0.82f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            var topAura = UiKit.CreateImage("DefeatTopAura", _resultRoot, UiTheme.Hex(0x63D4BE, 0.22f));
            topAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)topAura.transform, 0f, 380f, 640f, 640f);

            bool isMainlineMode = _ctx.Mode != "tower" && _ctx.Mode != "realm" && _ctx.Mode != "descent" && _ctx.Mode != "trial" && _ctx.Mode != "weeklyCup";
            int reviveLimit = Math.Max(1, pd.BattleReviveDailyLimit);
            int revivesLeft = auditReviveRemaining.HasValue
                ? Mathf.Clamp(auditReviveRemaining.Value, 0, reviveLimit)
                : pd.BattleReviveRemainingToday;
            int revivesUsedHere = auditReviveRemaining.HasValue
                ? Math.Max(0, auditRevivesUsedInBattle)
                : _ctrl.RevivesUsedInBattle;

            // 动态黄金紧凑高度（956px 宽黄金比例）：无论主线/塔/秘境或余 3/2/1/0 次，垂直节奏零空洞！
            const float cardW = 956f;
            const float headerH = 298f;
            const float tipH = 144f;
            const float guideH = 172f;
            float reviveH = revivesLeft > 0 ? 204f : 92f;
            float contentBottomY = 22f + headerH + 18f + tipH + (isMainlineMode ? (16f + guideH + 16f) : 16f) + reviveH;
            float cardH = contentBottomY + 22f + 92f + 34f;

            var card = UiKit.CreateFlagshipModalFrame("ResultCard", _resultRoot, "jade", raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, -18f, cardW, cardH);

            // 1. 顶部玄青玉失利头栏 + 旗舰雕金卷轴牌匾「虽败犹荣」+ 灵宠吉祥物 + 战报胶囊
            var headerBand = UiKit.CreateFlagshipPanel("DefeatHeaderBand", crt, "obsidian");
            var hrt = UiKit.AnchorTop((RectTransform)headerBand.transform, 22f, cardW - 44f, headerH);

            var plaque = UiKit.CreateNamePlaque("DefeatPlaque", crt, "虽败犹荣", plate: "modal", width: 640f, height: 148f, fontSize: 52);
            UiKit.AnchorTop(plaque, -54f, 640f, 148f);
            var defeatDmgBtn = UiKit.CreateButton("DefeatDmgBtn", hrt, "伤害统计",
                UiTheme.Hex(0x102C38, 0.96f), UiTheme.Hex(0x88F6DC), 30,
                () => ShowBattleDamageBreakdownModal(), cornerRadius: 20);
            UiKit.AnchorTopLeft((RectTransform)defeatDmgBtn.transform, 18f, 16f, 184f, 58f);
            if (PlatformService.IsRecorderSupported())
            {
                PlatformService.StopVideoRecording();
                var chip = AddDouyinVideoShareChip(hrt, victory: false);
                UiKit.AnchorTopRight(chip, 18f, 114f, 224f, 60f);
            }

            var mHalo = UiKit.CreateImage("MascotHalo", hrt, UiTheme.Hex(0x5CE0C4, 0.28f));
            mHalo.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)mHalo.transform, 64f, 206f, 206f);

            var mascot = UiKit.CreateSpriteImage("DefeatMascot", hrt, "subpackages/pkg-scene/images/ui/panel/battle_defeat_mascot.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)mascot.transform, 82f, 184f, 152f);

            string expPart = defeatExp > 0 ? $" · 保底经验 +{defeatExp}" : "";
            var statPill = UiKit.CreatePill("DefeatStatPill", hrt, UiTheme.Hex(0x0B1820, 0.94f), UiTheme.Hex(0xD9B66B, 0.62f), 1.8f);
            var sprt = UiKit.AnchorBottom((RectTransform)statPill.transform, 12f, 820f, 46f);
            var statTxt = UiKit.CreateText("StatText", sprt, $"战斗 {_ctrl.TurnsUsed} 回合 · 最高 {_maxCombo} 连击{expPart}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
            UiKit.Stretch((RectTransform)statTxt.transform, 14f, 2f, 14f, 2f);

            float curY = 22f + headerH + 18f;

            // 2. 宣白玉瓷战术克制复盘卡（配克制属性灵珠徽章 + 克制倍率标签，0.3秒扫读）
            string stageElKey = _ctrl.Stage.Element;
            string counterElKey = db.CounterElementOf(stageElKey);
            string stageEl = BalanceDatabase.ElementName(stageElKey);
            string counterEl = BalanceDatabase.ElementName(counterElKey);
            double ctrMul = db.Root.Combat.CounterMultiplier;
            bool offerTeam = isMainlineMode && projectedFailStreak >= 2;
            string tip = _ctx.Mode == "tower"
                ? $"本轮已中断，回塔消耗 1 次重置从第 {TowerService.CheckpointFloorOf(pd.Raw.Tower.RunFloor)} 层重来"
                : (_ctx.Mode == "realm"
                    ? "秘境敌方属性集中，消除克制灵珠伤害大幅提升"
                    : (_ctx.Mode == "descent"
                        ? "魔神先制可用十字破暗 / L字破封 / 五行追打破解，去编队一键配队再战！"
                        : (offerTeam
                            ? $"本关【{stageEl}】属性，上阵【{counterEl}】系灵宠可触发 ×{ctrMul:0.##} 克制"
                            : $"优先消除克制【{stageEl}】系的【{counterEl}】灵珠，伤害大幅提升")));
            string guideHead = offerTeam ? $"换上 {counterEl} 系灵宠再试一次" : "提升战力 · 轻松过关";

            var tipBox = UiKit.CreateFlagshipPanel("TipBox", crt, "porcelain");
            var tbrt = UiKit.AnchorTop((RectTransform)tipBox.transform, curY, 888f, tipH);
            var accentBar = UiKit.CreateImage("TipAccent", tbrt, UiTheme.JadeAccent);
            UiKit.AnchorTopLeft((RectTransform)accentBar.transform, 16f, 20f, 8f, 102f);

            var orbPlate = UiKit.CreateImage("TipCounterPlate", tbrt, Color.white);
            orbPlate.sprite = UiSprites.Circle(UiTheme.ObsidianCard, UiTheme.ChampagneGold, 2.2f, 96);
            var oprt = UiKit.AnchorTopLeft((RectTransform)orbPlate.transform, 38f, 34f, 78f, 78f);
            string orbPath = _ctx.Mode == "tower" ? "images/orb/orb_heart.png" : AssetLoader.OrbImagePath(counterElKey);
            var orbIc = UiKit.CreateSpriteImage("TipCounterOrb", oprt, orbPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)orbIc.transform, 0f, 0f, 58f, 58f);

            var tipTag = UiKit.CreateText("TipTag", tbrt, "◆ 战局复盘建议", 31, UiTheme.TextTitle, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)tipTag.transform, 132f, 16f, 360f, 40f);

            if (_ctx.Mode != "tower")
            {
                var mulPill = UiKit.CreatePill("TipCounterPill", tbrt, UiTheme.ObsidianCard, UiTheme.ChampagneGold, 1.8f);
                var mprt = UiKit.AnchorTopRight((RectTransform)mulPill.transform, 18f, 14f, 276f, 46f);
                var mulTxt = UiKit.CreateText("MulText", mprt, $"克制伤害 ×{ctrMul:0.##}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)mulTxt.transform, 6f, 2f, 6f, 2f);
            }

            var tipTxt = UiKit.CreateText("TipBody", tbrt, tip, 30, UiTheme.TextMain, TextAnchor.MiddleLeft, bold: true);
            UiKit.AnchorTopLeft((RectTransform)tipTxt.transform, 132f, 62f, 720f, 68f);
            curY += tipH + 16f;

            // 3. 主线专属：Style A 带国风图标的战力提升快捷引导栏
            if (isMainlineMode)
            {
                var guideBox = UiKit.CreateFlagshipPanel("GrowthGuide", crt, "well");
                var gbrt = UiKit.AnchorTop((RectTransform)guideBox.transform, curY, 888f, guideH);

                var gHdr = UiKit.CreateRect("GuideHdr", gbrt);
                UiKit.AnchorTop(gHdr, 14f, 828f, 38f);
                var gl = UiKit.CreateImage("LineL", gHdr, UiTheme.Hex(0xC5B38B, 0.72f));
                UiKit.AnchorCenter((RectTransform)gl.transform, -264f, 0f, 180f, 2.2f);
                var gr = UiKit.CreateImage("LineR", gHdr, UiTheme.Hex(0xC5B38B, 0.72f));
                UiKit.AnchorCenter((RectTransform)gr.transform, 264f, 0f, 180f, 2.2f);
                var gTitle = UiKit.CreateText("GuideHead", gHdr, $"◆ {guideHead} ◆", 31, UiTheme.TextTitle, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorCenter((RectTransform)gTitle.transform, 0f, 0f, 360f, 38f);

                var shortcuts = new List<(string label, string icon, bool primary, Action onTap)>();
                // 战败后精准诊断：若队内主力平均等级落后于当前章建议等级且手头有经验，直接高亮「升级灵宠」直达最弱上阵宠详情页！
                string weakestPetId = null;
                int lowestLv = int.MaxValue;
                int sumLv = 0;
                int teamCnt = pd.Team != null ? pd.Team.Count : 0;
                for (int ti = 0; ti < teamCnt; ti++)
                {
                    string pid = pd.Team[ti];
                    int lv = pd.PetLevel(pid);
                    sumLv += lv;
                    if (lv < lowestLv) { lowestLv = lv; weakestPetId = pid; }
                }
                int avgLv = teamCnt > 0 ? sumLv / teamCnt : 1;
                int targetLv = Math.Max(4, (_ctrl?.Stage?.Chapter ?? 1) * 4);
                bool needLevelUpNudge = !string.IsNullOrEmpty(weakestPetId) && avgLv < targetLv && pd.Exp >= 45;

                if (offerTeam)
                {
                    shortcuts.Add(("编队换宠", "images/ui/icon/nav_team.png", !needLevelUpNudge, () =>
                    {
                        AnalyticsService.Instance.TrackTutorialStep("coach_team_pick", new Dictionary<string, object>
                        {
                            ["level_name"] = _ctrl.Stage.Id,
                            ["fails"] = projectedFailStreak,
                        });
                        CommitDefeat(() => _router.OpenTeam(_ctrl.Stage.Id, _ctx));
                    }));
                }
                shortcuts.Add(("去召唤", "images/ui/icon/nav_gacha.png", false, () => CommitDefeat(() => _router.OpenGacha())));
                shortcuts.Add((needLevelUpNudge ? "升级灵宠" : "灵宠养成", "images/ui/icon/nav_pet.png", needLevelUpNudge, () =>
                {
                    if (needLevelUpNudge)
                    {
                        AnalyticsService.Instance.TrackTutorialStep("defeat_goto_upgrade", new Dictionary<string, object>
                        {
                            ["stage_id"] = _ctrl.Stage.Id,
                            ["pet_id"] = weakestPetId,
                            ["avg_lv"] = avgLv,
                        });
                        CommitDefeat(() => _router.OpenPetDetail(weakestPetId, () => _router.OpenHome()));
                    }
                    else
                    {
                        CommitDefeat(() => _router.OpenCodex());
                    }
                }));
                shortcuts.Add(("去商店", "images/ui/icon/nav_shop.png", false, () => CommitDefeat(() => _router.OpenShop("shard"))));

                int cnt = shortcuts.Count;
                float gap = 16f;
                float bw = (828f - gap * (cnt - 1)) / cnt;
                float sx = (876f - (bw * cnt + gap * (cnt - 1))) * 0.5f;
                for (int i = 0; i < cnt; i++)
                {
                    var sc = shortcuts[i];
                    var sbtn = CreateSettlementIconShortcutButton($"Guide_{i}", gbrt, sc.label, sc.icon, sc.primary, bw, sc.onTap);
                    UiKit.AnchorTopLeft((RectTransform)sbtn.transform, sx + i * (bw + gap), 66f, bw, 88f);
                }
                curY += guideH + 16f;
            }

            // 4. 旗舰级「原地复活 · 3 次续航」玄玉鎏金展示卡（支持同场连续 3 次复活，含 3 颗灵心次数珠！）
            if (revivesLeft > 0)
            {
                var revCard = UiKit.CreateFlagshipPanel("ReviveShowcaseCard", crt, "obsidian");
                var rrt = UiKit.AnchorTop((RectTransform)revCard.transform, curY, 888f, reviveH);

                var topSheen = UiKit.CreateImage("ReviveTopSheen", rrt, UiTheme.Hex(0x3EC9A7, 0.42f));
                UiKit.AnchorTop((RectTransform)topSheen.transform, 7f, 804f, 3f);

                // 左侧：发光灵心徽章 + 标题 + 效果胶囊
                var heartAura = UiKit.CreateImage("ReviveHeartAura", rrt, UiTheme.Hex(0x4DF0BD, 0.34f));
                heartAura.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorTopLeft((RectTransform)heartAura.transform, 14f, 12f, 70f, 70f);

                var heartIc = UiKit.CreateSpriteImage("ReviveHeartIcon", rrt, "images/orb/orb_heart.png", preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)heartIc.transform, 27f, 25f, 44f, 44f);

                var revTitle = UiKit.CreateText("ReviveTitle", rrt, "原地复活", 34, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                UiKit.AnchorTopLeft((RectTransform)revTitle.transform, 82f, 24f, 144f, 46f);
                UiKit.AddOutline(revTitle, UiTheme.Hex(0x071518), 2.0f);

                bool usedHere = revivesUsedHere > 0;
                var subPill = UiKit.CreatePill("ReviveSubPill", rrt,
                    usedHere ? UiTheme.Hex(0x362610, 0.96f) : UiTheme.Hex(0x0B1E22, 0.96f),
                    usedHere ? UiTheme.ChampagneGold : UiTheme.Hex(0x3EC9A7, 0.72f), 1.8f);
                var subRt = UiKit.AnchorTopLeft((RectTransform)subPill.transform, 224f, 24f, 286f, 46f);
                var subTxt = UiKit.CreateText("SubText", subRt,
                    usedHere ? $"本场已续 {revivesUsedHere} 次" : "回血50% · 净减益",
                    30, usedHere ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xB8F7E3), TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)subTxt.transform, 6f, 2f, 6f, 2f);

                // 右侧：3 颗实体灵心次数珠（点亮=可用 / 暗槽=已用）+ 鎏金次数胶囊
                int pipTotal = Math.Min(reviveLimit, 5);
                const float pipSz = 34f;
                const float pipGap = 8f;
                float pipRowW = pipTotal * pipSz + (pipTotal - 1) * pipGap;
                float pipStartX = 666f - pipRowW;
                for (int i = 0; i < pipTotal; i++)
                {
                    CreateRevivePipOrb(rrt, $"RevivePip_{i}", pipStartX + i * (pipSz + pipGap), 30f, pipSz, lit: i < revivesLeft);
                }

                bool lastChance = revivesLeft == 1;
                var cntPill = UiKit.CreatePill("ReviveCountPill", rrt,
                    lastChance ? UiTheme.Hex(0x4A2608, 0.96f) : UiTheme.Hex(0x0A1C20, 0.96f),
                    lastChance ? UiTheme.Hex(0xF2B142) : UiTheme.ChampagneGold, 2.0f);
                var cntRt = UiKit.AnchorTopRight((RectTransform)cntPill.transform, 16f, 24f, 188f, 46f);
                var cntTxt = UiKit.CreateText("CountText", cntRt,
                    lastChance ? $"最后 1/{reviveLimit} 次" : $"余 {revivesLeft}/{reviveLimit} 次",
                    30, lastChance ? UiTheme.Hex(0xFFF2C6) : UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)cntTxt.transform, 6f, 2f, 6f, 2f);

                // 底部全宽碧玉鎏金主 CTA 按钮（内嵌高清播放图标 + 零拥挤主标题）
                var plateSp = AssetLoader.LoadSpriteSync("images/ui/button/plate_success.png");
                Image revImg;
                if (plateSp != null)
                {
                    revImg = UiKit.CreateImage("ReviveAdBtn", rrt, Color.white, raycast: true);
                    revImg.sprite = plateSp;
                    if (plateSp.border != Vector4.zero) UiKit.ApplySmartNineSlice(revImg);
                    else revImg.type = Image.Type.Simple;
                }
                else
                {
                    revImg = UiKit.CreateRoundedPanel("ReviveAdBtn", rrt, UiTheme.Success, UiTheme.ChampagneGold, 24, 3f, raycast: true);
                }
                var revBtnRt = UiKit.AnchorBottom((RectTransform)revImg.transform, 18f, 816f, 94f);

                var playIc = UiKit.CreateSpriteImage("PlayIcon", revBtnRt, "images/ui/shop/shop_icon_play.png", preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)playIc.transform, -278f, 0f, 38f, 38f);

                var ctaLbl = UiKit.CreateText("Label", revBtnRt, "看视频立即复活 · 恢复 50% 生命", 34, Color.white, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                UiKit.AnchorCenter((RectTransform)ctaLbl.transform, 38f, 0f, 560f, 58f);
                UiKit.AddOutline(ctaLbl, UiTheme.Hex(0x0A2E25), 2.4f);

                var revBtn = revImg.gameObject.AddComponent<Button>();
                revBtn.targetGraphic = revImg;
                revBtn.transition = Selectable.Transition.None;
                revImg.gameObject.AddComponent<PressScaleFeedback>();
                revBtn.onClick.AddListener(async () =>
                {
                    if (_adBusy) return;
                    if (!pd.CanBattleRevive)
                    {
                        AudioManager.PlayErrorDenied();
                        UiKit.ShowToast("今日复活次数已用完");
                        return;
                    }
                    AudioManager.PlayUiClick();
                    _adBusy = true;
                    try
                    {
                        int beforeLeft = pd.BattleReviveRemainingToday;
                        var extra = new Dictionary<string, object>
                        {
                            ["stage_id"] = _ctrl.Stage.Id,
                            ["mode"] = _ctx.Mode,
                            ["revive_index"] = _ctrl.RevivesUsedInBattle + 1,
                            ["revive_remaining_before"] = beforeLeft,
                        };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("battle_revive", extra);
                        if (this == null || !gameObject.activeInHierarchy) return;
                        if (!ok) { UiKit.ShowToast("广告未看完，无法复活"); return; }
                        if (!_ctrl.TryAdReviveHalf(() => pd.ConsumeAdUsage("battle_revive")))
                        {
                            UiKit.ShowToast("今日复活次数已用完");
                            return;
                        }
                        AudioManager.StopSettlementSting();
                        AudioManager.PlayHeal();
                        _resultRoot.gameObject.SetActive(false);
                        _resultOpen = false;
                        _busy = false;
                        _hud.RefreshStageHeader();
                        _hud.SnapHpBarsToModel();
                        _hud.RefreshStatusIcons();
                        _petBar.RefreshSkills();
                        _boardView.RefreshOrbStates();
                        _fx.Flash(UiTheme.Hex(0x63F5C8), 0.24f, 0.38f);
                        PlatformService.VibrateShort("medium");
                        int leftAfter = pd.BattleReviveRemainingToday;
                        UiKit.ShowToast(leftAfter > 0
                            ? $"复活成功！恢复 50% 生命（今日余 {leftAfter}/{reviveLimit} 次）"
                            : "最后一次复活成功！背水一战！");
                    }
                    finally
                    {
                        _adBusy = false;
                    }
                });
            }
            else
            {
                // 今日 3/3 次数全部耗尽：紧凑体面的玄墨状态条，零空洞断层
                var exhBar = UiKit.CreateRoundedPanel("ReviveExhaustedBar", crt, UiTheme.Hex(0x162930), UiTheme.Hex(0x6E8286), 20, 2.2f);
                var ebrt = UiKit.AnchorTop((RectTransform)exhBar.transform, curY, 876f, reviveH);

                int pipTotal = Math.Min(reviveLimit, 5);
                for (int i = 0; i < pipTotal; i++)
                {
                    CreateRevivePipOrb(ebrt, $"ExhaustedPip_{i}", 26f + i * 38f, 30f, 32f, lit: false);
                }

                var exhTxt = UiKit.CreateText("ExhaustedText", ebrt, $"今日复活次数已用完（0/{reviveLimit}）", 30, UiTheme.Hex(0xE8F1F1), TextAnchor.MiddleLeft, bold: true);
                UiKit.AnchorTopLeft((RectTransform)exhTxt.transform, 152f, 24f, 466f, 44f);

                var resetPill = UiKit.CreatePill("ResetPill", ebrt, UiTheme.Hex(0x0C1A20, 0.96f), UiTheme.Hex(0xB89E6A, 0.85f), 1.8f);
                var rprt = UiKit.AnchorTopRight((RectTransform)resetPill.transform, 20f, 24f, 218f, 44f);
                var resetTxt = UiKit.CreateText("ResetText", rprt, "每日 0:00 重置", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, bold: true);
                UiKit.Stretch((RectTransform)resetTxt.transform, 8f, 2f, 8f, 2f);
            }

            // 5. 底部对称操作按钮组（严格紧贴复活区，零松散留白）
            string leftLabel = _ctx.Mode == "tower" ? "返回通天塔" : (_ctx.Mode == "realm" ? "返回秘境" : (_ctx.Mode == "descent" ? "返回降临" : (_ctx.Mode == "weeklyCup" ? "再冲公平杯" : (_ctx.Mode == "trial" ? "再试玩一次" : "重新挑战"))));
            Action onLeftTap = () =>
            {
                if (isMainlineMode)
                {
                    int cost = StaminaService.StageStaminaCost(_ctrl.Stage, false, false, db);
                    if (!pd.HasStamina(cost)) { _router.OpenOverlay(OverlayKind.Stamina, cost.ToString()); return; }
                }
                CommitDefeat(() =>
                {
                    if (_ctx.Mode == "tower") _router.OpenTower();
                    else if (_ctx.Mode == "realm") _router.OpenSecretRealm();
                    else if (_ctx.Mode == "descent")
                    {
                        _router.OpenHome();
                        _router.OpenOverlay(OverlayKind.DemonDescent, _ctx.DescentBossId);
                    }
                    else _router.OpenBattle(new BattleLaunchContext { Mode = _ctx.Mode, StageId = _ctrl.Stage.Id });
                });
            };

            if (isMainlineMode)
            {
                var leftBtn = CreateSettlementSecondaryButton("LeftBtn", crt, leftLabel, onLeftTap);
                UiKit.AnchorBottom((RectTransform)leftBtn.transform, 30f, 250f, 88f, -276f);

                var teamBtn = CreateSettlementIconShortcutButton("TeamBtn", crt, "换队克制", "images/ui/icon/nav_team.png", primaryGold: true, width: 264f, onClick: () =>
                {
                    AnalyticsService.Instance.TrackTutorialStep("coach_team_pick", new Dictionary<string, object>
                    {
                        ["level_name"] = _ctrl.Stage.Id,
                        ["fails"] = projectedFailStreak,
                    });
                    CommitDefeat(() => _router.OpenTeam(_ctrl.Stage.Id, _ctx));
                });
                UiKit.AnchorBottom((RectTransform)teamBtn.transform, 28f, 264f, 92f, 0f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, "返回主页", () => CommitDefeat(() => _router.OpenHome()));
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 30f, 250f, 88f, 276f);
            }
            else
            {
                var leftBtn = CreateSettlementSecondaryButton("LeftBtn", crt, leftLabel, onLeftTap, accentJade: true);
                UiKit.AnchorBottom((RectTransform)leftBtn.transform, 30f, 368f, 88f, -196f);

                var homeBtn = CreateSettlementSecondaryButton("HomeBtn", crt, _ctx.Mode == "trial" ? "返回召唤坛" : "返回主页",
                    () => CommitDefeat(() => { if (_ctx.Mode == "trial") _router.OpenGacha(); else _router.OpenHome(); }));
                UiKit.AnchorBottom((RectTransform)homeBtn.transform, 30f, 368f, 88f, 196f);
            }
        }

        private void HandleRecorderStateChanged(HostRecorderState _) => RefreshRecorderPill();

        private void RefreshRecorderPill()
        {
            if (_recPillLabel == null || _recPillBg == null) return;
            var st = PlatformService.GetRecorderState();
            _recPillLabel.text = st.Recording ? "● 录屏" : (st.HasVideo ? "已录屏" : "录屏");
            _recPillBg.color = st.Recording ? UiTheme.Hex(0x9E2434, 0.94f) : UiTheme.Hex(0x183440, 0.90f);
        }

        private void RefreshSpeedButton()
        {
            if (_speedBtnBg == null || _speedBtnLabel == null) return;
            _speedBtnLabel.text = _fastMode ? "2×速" : "1×速";
            _speedBtnLabel.color = _fastMode ? UiTheme.Hex(0xFFF5C2) : UiTheme.Hex(0xDCEEE8);
            _speedBtnBg.sprite = UiSprites.Pill(
                _fastMode ? UiTheme.Hex(0x8C4A12, 0.95f) : UiTheme.Hex(0x14262E, 0.90f),
                _fastMode ? UiTheme.Hex(0xFFD55A, 0.96f) : UiTheme.Hex(0xDFBC74, 0.88f), 2.0f);
            _speedBtnBg.color = Color.white;
        }

        private void RefreshRouteHintButton()
        {
            if (_routeHintBtnBg == null || _routeHintBtnLabel == null) return;
            bool guideActive = _boardView != null && _boardView.IsRouteGuideActive;
            bool freeAvail = _freeRouteHintsLeft > 0;
            UiKit.AnchorCenter(_routeHintBtnLabel.rectTransform, _L.Px(guideActive ? 6f : -14f), 0f, _L.Px(86f), _L.Px(36f));
            _routeHintTagBg.gameObject.SetActive(!guideActive);
            _routeHintTagBg.enabled = !freeAvail;

            if (guideActive)
            {
                _routeHintBtnLabel.text = "收起指路";
                _routeHintBtnLabel.color = UiTheme.Hex(0xE4FAF4);
                _routeHintBtnBg.sprite = UiSprites.Pill(UiTheme.Hex(0x1B3640, 0.95f), UiTheme.Hex(0x88E8D0, 0.92f), 2.0f);
                _routeHintBtnBg.type = Image.Type.Sliced;
                _routeHintBtnBg.pixelsPerUnitMultiplier = 1f;
                _routeHintBtnBg.color = Color.white;
                if (_routeHintIconImg != null) _routeHintIconImg.gameObject.SetActive(false);
                if (_routeHintStarGlyph != null) { _routeHintStarGlyph.text = "×"; _routeHintStarGlyph.gameObject.SetActive(true); }
                return;
            }

            if (freeAvail)
            {
                _routeHintBtnLabel.text = "天机指路";
                _routeHintBtnLabel.color = UiTheme.Hex(0xF1F5EB);
                _routeHintBtnBg.sprite = UiSprites.Pill(UiTheme.Hex(0x102E32, 0.88f), UiTheme.Hex(0xB2D3C1, 0.52f), 1.5f);
                _routeHintBtnBg.type = Image.Type.Sliced;
                _routeHintBtnBg.pixelsPerUnitMultiplier = 1f;
                _routeHintBtnBg.color = Color.white;
                if (_routeHintIconImg != null) _routeHintIconImg.gameObject.SetActive(false);
                if (_routeHintStarGlyph != null) { _routeHintStarGlyph.text = "★"; _routeHintStarGlyph.gameObject.SetActive(true); }
                _routeHintTagLabel.text = "免费";
                _routeHintTagLabel.color = UiTheme.Hex(0x91EBC4);
            }
            else
            {
                // 广告态保留统一宝蓝底、播放图标及显式费用标识。
                _routeHintBtnLabel.text = "视频指路";
                _routeHintBtnLabel.color = UiTheme.Hex(0xFFFFFF);
                var adSp = AssetLoader.LoadSpriteSync("images/ui/shop/shop_btn_ad.png");
                if (adSp != null)
                {
                    _routeHintBtnBg.sprite = adSp;
                    if (adSp.border != Vector4.zero) UiKit.ApplySmartNineSlice(_routeHintBtnBg, _routeHintBtnRt.rect.height, _routeHintBtnRt.rect.width);
                    else _routeHintBtnBg.type = Image.Type.Simple;
                }
                else
                {
                    _routeHintBtnBg.sprite = UiSprites.Pill(UiTheme.Hex(0x16549E, 0.96f), UiTheme.Hex(0x78DAFF, 0.98f), 2.4f);
                    _routeHintBtnBg.type = Image.Type.Sliced;
                    _routeHintBtnBg.pixelsPerUnitMultiplier = 1f;
                }
                _routeHintBtnBg.color = Color.white;
                if (_routeHintIconImg != null) _routeHintIconImg.gameObject.SetActive(true);
                if (_routeHintStarGlyph != null) _routeHintStarGlyph.gameObject.SetActive(false);
                _routeHintTagLabel.text = "广告";
                _routeHintTagLabel.color = UiTheme.Hex(0xFFFDF0);
            }
        }

        private void SyncRouteHintButtonState()
        {
            if (_routeHintBtnRt == null) return;
            bool suppressDuring1_1Tutor = _suppressRouteHintForTutorial || (_dragHint != null && _dragHint.IsActive);
            bool show = !suppressDuring1_1Tutor
                && !_busy && !_resultOpen
                && _ctrl != null && _ctrl.State == BattleState.PlayerTurn && !_ctrl.IsFinished
                && (_boardView == null || !_boardView.Dragging);
            _routeHintBtnRt.gameObject.SetActive(show);
            if (show)
            {
                bool gateUp = _hud != null && _hud.IsGateBarVisible;
                float y750 = (_hasRecorderTop || gateUp) ? (_L.SpriteZoneTop + 88f) : (_L.SpriteZoneTop + 28f);
                _L.SetCenter(_routeHintBtnRt, 344f, y750, 188f, 48f);
                RefreshRouteHintButton();
            }
        }

        private void OnRouteHintButtonClicked()
        {
            if (_busy || _resultOpen || _adBusy || _ctrl == null || _board == null || _boardView == null) return;
            if (_ctrl.State != BattleState.PlayerTurn || _ctrl.IsFinished) return;

            if (_boardView.IsRouteGuideActive)
            {
                AudioManager.PlayUiClick(0.75f);
                _boardView.ClearRouteGuide();
                _hud?.HideRouteGuideBanner();
                RefreshRouteHintButton();
                return;
            }

            if (_freeRouteHintsLeft > 0)
            {
                _freeRouteHintsLeft--;
                TriggerAiRouteGuide();
                return;
            }

            // 严禁直接强弹全屏视频！先弹出清晰坦诚的二次防误触确认卡，玩家确认后再播激励视频
            AudioManager.PlayUiClick(0.8f);
            ShowRouteHintAdConfirmModal();
        }

        private void DismissRouteHintAdConfirmModal()
        {
            if (_routeAdConfirmGo != null)
            {
                Destroy(_routeAdConfirmGo);
                _routeAdConfirmGo = null;
            }
        }

        private void ShowRouteHintAdConfirmModal()
        {
            DismissRouteHintAdConfirmModal();
            if (_guideLayer == null) return;

            var wrap = UiKit.CreateRect("RouteAdConfirmOverlay", _guideLayer);
            UiKit.Stretch(wrap);
            _routeAdConfirmGo = wrap.gameObject;

            var mask = UiKit.CreateImage("DimMask", wrap, UiTheme.Hex(0x050E14, 0.72f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<Button>().onClick.AddListener(() =>
            {
                AudioManager.PlayUiBack();
                DismissRouteHintAdConfirmModal();
            });

            var box = UiKit.CreateRoundedPanel("ConfirmCard", wrap, UiTheme.Hex(0x0C1E28, 0.98f), UiTheme.Hex(0x78DAFF, 0.92f), 26, 2.8f, raycast: true);
            var brt = UiKit.AnchorCenter((RectTransform)box.transform, 0f, 36f, 840f, 460f);

            var playEmblem = UiKit.CreateImage("PlayEmblemBg", brt, Color.white);
            playEmblem.sprite = UiSprites.Circle(UiTheme.Hex(0x16549E, 0.98f), UiTheme.Hex(0x78DAFF), 2.8f, 96);
            var peRt = UiKit.AnchorTop((RectTransform)playEmblem.transform, 28f, 88f, 88f);
            var peIc = UiKit.CreateSpriteImage("PlayIc", peRt, "images/ui/shop/shop_icon_play.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)peIc.transform, 18f, 18f, 18f, 18f);

            var title = UiKit.CreateText("Title", brt, "观看视频广告 · 启动天机指路", 38, UiTheme.Hex(0xFFF6DC), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, 128f, 780f, 52f);

            var desc = UiKit.CreateText("Desc", brt,
                "本局免费指路次数已用完。\n观看 1 段激励视频后，AI 灵师将为你演算当前盘面的最优高连 / 破盾路线！",
                30, UiTheme.Hex(0xD2EAE6), TextAnchor.MiddleCenter, false, false);
            desc.lineSpacing = 1.25f;
            UiKit.AnchorTop((RectTransform)desc.transform, 190f, 760f, 114f);

            var cancelBtn = UiKit.CreateShopPillButton("CancelAdBtn", brt, "暂不观看", "slate", 310f, 84f, () =>
            {
                AudioManager.PlayUiBack();
                DismissRouteHintAdConfirmModal();
            }, fontSize: 32);
            UiKit.AnchorBottomLeft((RectTransform)cancelBtn.transform, 42f, 36f, 310f, 84f);

            var confirmBtn = UiKit.CreateShopPillButton("ConfirmAdBtn", brt, "看视频 · 获取指路", "ad", 420f, 84f, () =>
            {
                DismissRouteHintAdConfirmModal();
                ExecuteRouteHintAdAsync();
            }, iconPath: "images/ui/shop/shop_icon_play.png", fontSize: 32);
            UiKit.AnchorBottomRight((RectTransform)confirmBtn.transform, 42f, 36f, 420f, 84f);
        }

        private async void ExecuteRouteHintAdAsync()
        {
            if (_busy || _resultOpen || _adBusy || _ctrl == null || _board == null || _boardView == null) return;
            _adBusy = true;
            try
            {
                var extra = new Dictionary<string, object>
                {
                    ["stage_id"] = _ctrl.Stage.Id,
                    ["mode"] = _ctx?.Mode ?? "mainline",
                };
                bool ok = await PlatformService.ShowPlacementRewardedAdAsync("battle_route_hint", extra);
                if (this == null || !gameObject.activeInHierarchy || _resultOpen) return;
                if (!ok)
                {
                    UiKit.ShowToast("完整观看视频即可启动天机指路");
                    return;
                }
                TriggerAiRouteGuide();
            }
            finally
            {
                _adBusy = false;
            }
        }

        private void ShowBattleHighlightCardModal(string stageTitle, int turnsUsed, int maxCombo, int peakTurnDamage)
        {
            if (_resultRoot == null || _ctrl == null) return;
            AudioManager.PlayUiClick();
            var pd = PlayerData.Instance;

            var wrap = UiKit.CreateRect("BattleHighlightOverlay", _resultRoot);
            UiKit.Stretch(wrap);
            var mask = UiKit.CreateImage("Mask", wrap, UiTheme.Hex(0x040B10, 0.86f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<Button>().onClick.AddListener(() => Destroy(wrap.gameObject));

            var card = UiKit.CreateRoundedPanel("HighlightCard", wrap, UiTheme.Hex(0x0B1B24, 0.98f), UiTheme.ChampagneGold, 28, 3.2f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 920f, 1140f);

            var hdr = UiKit.CreateText("Hdr", crt, "★ 灵宠消消塔 · 荣耀高光战报 ★", 40, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)hdr.transform, 28f, 860f, 54f);

            var stLbl = UiKit.CreateText("Stage", crt, stageTitle, 34, UiTheme.Hex(0xFFF6DF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)stLbl.transform, 88f, 820f, 44f);

            // 王牌主队长全身立绘展台
            var lead = _ctrl.Team.Count > 0 ? _ctrl.Team[0] : null;
            if (lead != null)
            {
                var aura = UiKit.CreateImage("Aura", crt, new Color(UiTheme.ElementColor(lead.Def.Element).r, UiTheme.ElementColor(lead.Def.Element).g, UiTheme.ElementColor(lead.Def.Element).b, 0.36f));
                aura.sprite = UiSprites.SoftRadialAura();
                UiKit.AnchorTop((RectTransform)aura.transform, 144f, 440f, 360f);

                string skinId = pd.EffectiveSkinOf(lead.Def.Id);
                var art = UiKit.CreateSpriteImage("LeadArt", crt, AssetLoader.PetShowcasePath(lead.Def.Id, lead.Star, skinId), preserveAspect: true);
                UiKit.AnchorTop((RectTransform)art.transform, 150f, 380f, 340f);
            }

            // 核心战绩 3 连卡片（最高连击 / 通关回合 / 巅峰单回伤害或王冠）
            var statBox = UiKit.CreateRoundedPanel("StatsBox", crt, UiTheme.Hex(0x112630, 0.96f), UiTheme.Hex(0xE2BA64, 0.80f), 20, 2.0f);
            var sbrt = UiKit.AnchorTop((RectTransform)statBox.transform, 506f, 840f, 180f);

            string peakStr = peakTurnDamage > 0 ? LeaderArchetypeEngine.FormatPadAttackPower(peakTurnDamage) : $"王冠 ×{pd.WeeklyCupTotalCrowns}";
            string peakTitle = peakTurnDamage > 0 ? "单回最高伤害" : "公平杯永久王冠";
            string[] titles = { "最高连击", "破关回合", peakTitle };
            string[] values = { $"{maxCombo} 连击", $"{turnsUsed} 回合", peakStr };
            for (int i = 0; i < 3; i++)
            {
                var col = UiKit.CreateRect($"Col_{i}", sbrt);
                UiKit.AnchorTopLeft(col, 24f + i * 268f, 18f, 256f, 144f);
                var vt = UiKit.CreateText("V", col, values[i], 42, UiTheme.Hex(0xFFE46E), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorTop((RectTransform)vt.transform, 18f, 250f, 56f);
                var lt = UiKit.CreateText("L", col, titles[i], 30, UiTheme.Hex(0xC2E2DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lt.transform, 18f, 250f, 40f);
            }

            // 出战 5 宠阵容条 + 觉醒总数 + 本局 MVP 输出核心
            var squadBox = UiKit.CreateRoundedPanel("SquadBox", crt, UiTheme.Hex(0x08161E, 0.94f), UiTheme.Hex(0x66B8A8, 0.65f), 20, 1.8f);
            var sqRt = UiKit.AnchorTop((RectTransform)squadBox.transform, 704f, 840f, 200f);
            int totalAwk = 0;
            for (int i = 0; i < _ctrl.Team.Count; i++)
                if (_ctrl.Team[i].Awakenings != null)
                    for (int k = 0; k < _ctrl.Team[i].Awakenings.Count; k++)
                        if (_ctrl.Team[i].Awakenings[k].Unlocked) totalAwk++;
            var dmgReport = _ctrl.BuildPetDamageReport();
            var mvpRep = dmgReport.Count > 0 && dmgReport[0].IsMvp ? dmgReport[0] : null;
            string sqTitle = mvpRep != null
                ? $"本局 MVP：{mvpRep.PetName}（占 {Mathf.RoundToInt((float)(mvpRep.SharePct * 100.0))}% 输出）· {totalAwk} 觉醒"
                : $"出战五灵宠阵容 · 已激活 {totalAwk} 枚独立觉醒";
            var sqHdr = UiKit.CreateText("SqHdr", sqRt, sqTitle, 30, UiTheme.Hex(0x98F2D6), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sqHdr.transform, 12f, 808f, 40f);

            int cnt = Math.Min(5, _ctrl.Team.Count);
            float avSz = 114f;
            float gap = 28f;
            float startX = (840f - (cnt * avSz + (cnt - 1) * gap)) * 0.5f;
            for (int i = 0; i < cnt; i++)
            {
                var u = _ctrl.Team[i];
                var av = UiKit.CreateSpriteImage($"SqAv_{i}", sqRt, AssetLoader.PetAvatarPath(u.Def.Id, u.Star, pd.EffectiveSkinOf(u.Def.Id)), preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)av.transform, startX + i * (avSz + gap), 64f, avSz, avSz);
            }

            // 底部一键微信/抖音分享 + 关闭
            var shareBtn = UiKit.CreateActionButton("ShareHighlightBtn", crt, "一键炫耀给好友", null, 480f, 92f, "gold", () =>
            {
                AudioManager.PlayRewardGet();
                string shareTitle = $"我在《灵宠消消塔》{stageTitle}打出 {maxCombo} 连击，{turnsUsed} 回合破关，敢来一战吗？";
                PlatformService.ShareAppMessage(shareTitle, $"from=highlight&stage={_ctrl.Stage.Id}&combo={maxCombo}");
                UiKit.ShowToast("已唤起好友分享 · 也可直接截屏保存战报！");
            }, fontSize: 36);
            UiKit.AnchorBottom((RectTransform)shareBtn.transform, 118f, 480f, 92f);

            var closeBtn = UiKit.CreateButton("CloseHighlightBtn", crt, "关闭", UiTheme.Hex(0x1E3642), UiTheme.Hex(0xE8F6F2), 34, () =>
            {
                AudioManager.PlayUiBack();
                Destroy(wrap.gameObject);
            }, cornerRadius: 20);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 24f, 320f, 70f);
        }

        /// <summary>战后 5 宠 MVP 输出拆解弹层：清晰展示每只灵宠总伤害、占比柱状条、副属性与绝技贡献。</summary>
        private void ShowBattleDamageBreakdownModal()
        {
            if (_resultRoot == null || _ctrl == null) return;
            AudioManager.PlayUiClick();
            var pd = PlayerData.Instance;
            var reports = _ctrl.BuildPetDamageReport();
            long grandTotal = 0;
            long maxDmg = 1;
            for (int i = 0; i < reports.Count; i++)
            {
                grandTotal += reports[i].TotalDamage;
                if (reports[i].TotalDamage > maxDmg) maxDmg = reports[i].TotalDamage;
            }

            var wrap = UiKit.CreateRect("BattleDmgBreakdownOverlay", _resultRoot);
            UiKit.Stretch(wrap);
            var mask = UiKit.CreateImage("Mask", wrap, UiTheme.Hex(0x040B10, 0.84f), raycast: true);
            UiKit.Stretch((RectTransform)mask.transform);
            mask.gameObject.AddComponent<Button>().onClick.AddListener(() => Destroy(wrap.gameObject));

            var card = UiKit.CreateRoundedPanel("DmgCard", wrap, UiTheme.Hex(0x0B1B24, 0.98f), UiTheme.ChampagneGold, 28, 3.0f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 920f, 1060f);

            var hdr = UiKit.CreateText("Hdr", crt, "◆ 灵宠输出拆解 · 战局复盘 ◆", 38, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)hdr.transform, 26f, 840f, 52f);

            string totalFmt = grandTotal > 0 ? LeaderArchetypeEngine.FormatPadAttackPower((int)Math.Min(int.MaxValue, grandTotal)) : "0";
            var sub = UiKit.CreateText("Sub", crt, $"全队累计有效输出：{totalFmt}   ·   共 {_ctrl.TurnsUsed} 回合", 30, UiTheme.Hex(0xB8E4DC), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 84f, 840f, 40f);

            float rowY = 142f;
            const float rowH = 144f;
            const float rowGap = 14f;
            for (int i = 0; i < reports.Count && i < 5; i++)
            {
                var r = reports[i];
                Color rowBorder = r.IsMvp ? UiTheme.Hex(0xFFE074, 0.96f) : UiTheme.Hex(0x46707C, 0.65f);
                Color rowBg = r.IsMvp ? UiTheme.Hex(0x163038, 0.98f) : UiTheme.Hex(0x0E222B, 0.95f);
                var row = UiKit.CreateRoundedPanel($"DmgRow_{i}", crt, rowBg, rowBorder, 20, r.IsMvp ? 2.4f : 1.6f);
                var rrt = UiKit.AnchorTop((RectTransform)row.transform, rowY + i * (rowH + rowGap), 856f, rowH);

                var av = UiKit.CreateSpriteImage("Av", rrt, AssetLoader.PetAvatarPath(r.PetId, r.Star, pd.EffectiveSkinOf(r.PetId)), preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)av.transform, 18f, 22f, 100f, 100f);

                var elOrb = UiKit.CreateSpriteImage("El", rrt, AssetLoader.OrbImagePath(r.Element), preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)elOrb.transform, 134f, 18f, 34f, 34f);

                string titleLine = r.IsMvp ? $"{r.PetName}  ★MVP" : r.PetName;
                var nm = UiKit.CreateText("Nm", rrt, titleLine, 32,
                    r.IsMvp ? UiTheme.Hex(0xFFE678) : UiTheme.Hex(0xFFF6E2), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)nm.transform, 174f, 14f, 360f, 42f);

                int pctInt = Mathf.RoundToInt((float)(r.SharePct * 100.0));
                string dmgFmt = r.TotalDamage > 0 ? LeaderArchetypeEngine.FormatPadAttackPower((int)Math.Min(int.MaxValue, r.TotalDamage)) : "0";
                var dmgLbl = UiKit.CreateText("Dmg", rrt, $"{dmgFmt}（{pctInt}%）", 30,
                    r.IsMvp ? UiTheme.Hex(0xFFE886) : UiTheme.Hex(0x98F0D8), TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)dmgLbl.transform, 20f, 14f, 300f, 42f);

                // 比例输出柱状条（MVP 满条，其余等比对照）
                var track = UiKit.CreateRoundedPanel("BarTrack", rrt, UiTheme.Hex(0x071218, 0.96f), UiTheme.Hex(0x2F4E58, 0.65f), 10, 1.2f);
                var trt = UiKit.AnchorTopLeft((RectTransform)track.transform, 134f, 64f, 700f, 22f);
                float fillRatio = r.TotalDamage > 0 ? Mathf.Clamp01((float)r.TotalDamage / Math.Max(1L, maxDmg)) : 0.02f;
                Color barCol = UiTheme.ElementColor(r.Element);
                var fill = UiKit.CreateRoundedPanel("Fill", trt, barCol, Color.clear, 8, 0f);
                UiKit.AnchorTopLeft((RectTransform)fill.transform, 2f, 2f, Mathf.Max(16f, 696f * fillRatio), 18f);

                // 细项说明（副属/绝技/觉醒一目了然，直接指导配队调优）
                var detailParts = new List<string>(3);
                if (r.SubElementDamage > 0)
                    detailParts.Add($"副属 {LeaderArchetypeEngine.FormatPadAttackPower((int)Math.Min(int.MaxValue, r.SubElementDamage))}");
                int casts = r.ActiveSkillCasts + r.AssistSkillCasts;
                if (casts > 0) detailParts.Add($"绝技 {casts} 次");
                detailParts.Add($"{r.UnlockedAwakenings} 觉醒");
                var det = UiKit.CreateText("Det", rrt, string.Join("  ·  ", detailParts), 30, UiTheme.Hex(0xAECED0), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorBottomLeft((RectTransform)det.transform, 134f, 12f, 700f, 38f);
            }

            var closeBtn = UiKit.CreateButton("CloseDmgBtn", crt, "返回结算", UiTheme.Hex(0x1E3642), UiTheme.Hex(0xE8F6F2), 34, () =>
            {
                AudioManager.PlayUiBack();
                Destroy(wrap.gameObject);
            }, cornerRadius: 20);
            UiKit.AnchorBottom((RectTransform)closeBtn.transform, 26f, 360f, 74f);
        }

        private void TriggerAiRouteGuide()
        {
            if (_ctrl == null || _board == null || _boardView == null) return;
            var opts = _ctrl.BuildRouteSolveOptions(_board);
            var plan = BoardRouteSolver.Solve(_board, opts);
            if (plan == null || !plan.IsValid)
            {
                RefreshRouteHintButton();
                UiKit.ShowToast("当前盘面暂无可连路径，请先发动技能洗盘");
                return;
            }
            AudioManager.PlaySfx("reward_get", 0.72f);
            PlatformService.VibrateShort("light");
            _boardView.ShowRouteGuide(plan);
            // 路径生效后再读状态，否则免费次数耗尽时会把「收起」误显示为视频入口。
            RefreshRouteHintButton();
            _hud?.ShowRouteGuideBanner(plan.SummaryText);
        }

        private RectTransform AddDouyinVideoShareChip(RectTransform headerRt, bool victory)
        {
            var pd = PlayerData.Instance;
            bool rewardAvail = !pd.VideoShareRewardClaimedToday;
            string label = rewardAvail ? $"拍抖音 +{PlayerData.VideoShareLingyuReward}" : "拍抖音分享";
            var chip = UiKit.CreateRoundedPanel("DouyinShareVideoBtn", headerRt,
                UiTheme.Hex(0x8C2332, 0.96f), UiTheme.ChampagneGold, 24, 2.2f, raycast: true);
            var rt = (RectTransform)chip.transform;
            var txt = UiKit.CreateText("Label", rt, label, 30, UiTheme.Hex(0xFFF6DE), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 8f, 2f, 8f, 2f);
            var btn = chip.gameObject.AddComponent<Button>();
            btn.targetGraphic = chip;
            btn.transition = Selectable.Transition.None;
            chip.gameObject.AddComponent<PressScaleFeedback>();
            btn.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick();
                StartCoroutine(ShareBattleVideoRoutine(txt, victory));
            });
            return rt;
        }

        private IEnumerator ShareBattleVideoRoutine(Text btnLabel, bool victory)
        {
            if (PlatformService.GetRecorderState().Recording)
            {
                PlatformService.StopVideoRecording();
                yield return new WaitForSecondsRealtime(0.28f);
            }
            string stageName = _ctrl?.Stage?.Name ?? "灵宠秘境";
            string title = victory
                ? $"灵宠消消塔 · {stageName} 达成 {_maxCombo} 连击通关！"
                : $"灵宠消消塔 · 挑战 {stageName} 精彩瞬间！";
            string[] topics = { "灵宠消消塔", "消除小游戏", "抖音小游戏" };
            PlatformService.ShareRecordedVideo(
                title,
                topics,
                onOk: () =>
                {
                    bool got = PlayerData.Instance.ClaimVideoShareReward();
                    AudioManager.PlaySfx("reward_get", 0.85f);
                    if (btnLabel != null) btnLabel.text = "已分享";
                    UiKit.ShowToast(got
                        ? $"视频分享成功！灵玉 +{PlayerData.VideoShareLingyuReward}"
                        : "视频分享成功！");
                },
                onFail: msg =>
                {
                    if (!string.IsNullOrEmpty(msg) && msg == "too_short")
                        UiKit.ShowToast("录屏不足 3 秒，再战一回合即可发抖音~");
                    else if (!string.IsNullOrEmpty(msg) && msg.Contains("cancel"))
                        UiKit.ShowToast("已取消视频发布");
                    else
                        UiKit.ShowToast("视频分享未完成，请稍后重试");
                });
        }

        private void ExitBattle()
        {
            DismissRouteHintAdConfirmModal();
            AudioManager.StopSettlementSting();
            if (_ctx.Mode == "tower") _router.OpenTower();
            else if (_ctx.Mode == "realm") _router.OpenSecretRealm();
            else if (_ctx.Mode == "descent")
            {
                _router.OpenHome();
                _router.OpenOverlay(OverlayKind.DemonDescent, _ctx.DescentBossId);
            }
            else if (_ctx.Mode == "weeklyCup")
            {
                _router.OpenHome();
                _router.OpenOverlay(OverlayKind.Rank);
            }
            else if (_ctx.Mode == "trial")
            {
                _router.OpenGacha();
            }
            else _router.OpenHome();
        }

        // ════════════ 自动化实机 GPU 审美巡检辅助（全队护盾受击/增益/怪物显性表情 & 血条加血涌升） ════════════

        public void PrepareAuditShieldBuffDebuffShowcase()
        {
            if (_ctrl == null || _hud == null) return;
            _fx?.ClearAllFloats();
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_sh", Kind = "shield", Owner = "team", Value = Mathf.RoundToInt(_ctrl.HeroMaxHp * 0.55f), TurnsLeft = 3, Stack = "replace" });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_atk", Kind = "teamDamageBuff", Owner = "team", Value = 1.45, TurnsLeft = 2, Stack = "replace" });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_crit", Kind = "guaranteedCrit", Owner = "team", Value = 1.0, TurnsLeft = 2, Stack = "replace" });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_stun", Kind = "stun", Owner = "enemy", Value = 1.0, TurnsLeft = 1, Stack = "replace" });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_def", Kind = "enemyDefenseBreak", Owner = "enemy", Value = 0.40, TurnsLeft = 3, Stack = "replace" });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_dot", Kind = "dot", Owner = "enemy", Value = 180, TurnsLeft = 2, Stack = "replace" });
            _hud.RefreshHeroHp(snap: true);
            _hud.RefreshStatusIcons();
            // 同步触发一次迎敌面受击六角涟漪 + 护盾格挡飘字，在实机帧中直观验证「打在护盾外壁」效果！
            _arenaStage?.TriggerTeamShieldHit(420, broken: false, _fx);
            Vector2 shPt = _arenaStage != null ? _arenaStage.GetTeamShieldImpactPos750() : new Vector2(302f, 220f);
            _fx?.SpawnHeroHitFloat("盾挡 -420", shPt.x, shPt.y - 24f, shield: true);
        }

        public void PrepareAuditHealBarShowcase()
        {
            if (_ctrl == null || _hud == null) return;
            _fx?.ClearAllFloats();
            _ctrl.Statuses.ClearOwner("team");
            _ctrl.Statuses.ClearOwner("enemy");
            int halfHp = Mathf.Max(1, Mathf.RoundToInt(_ctrl.HeroMaxHp * 0.52f));
            _ctrl.SetCarryHeroHp(halfHp);
            _hud.RefreshHeroHp(snap: true);
            _hud.RefreshStatusIcons();
            int healAmt = Mathf.Max(120, Mathf.RoundToInt(_ctrl.HeroMaxHp * 0.32f));
            _ctrl.ApplyHeal(healAmt);
            _hud.PlayHeroHealFx(healAmt, _fx);
        }

        /// <summary>Milestone 2A 顶级转珠机制实机巡检态：巨型总倍率核爆计 + PAD 宠栏实伤滚涨 + 强化/毒/暗黑/轮盘灵珠 + Combo Fever 光晕。</summary>
        public void PrepareAuditPadMasteryShowcase()
        {
            if (_ctrl == null || _hud == null || _petBar == null || _board == null || _boardView == null) return;
            _fx?.ClearAllFloats();
            _fastMode = true;
            RefreshSpeedButton();

            _ctrl.Statuses.Add(new StatusInstance
            {
                Id = "audit_cross_guard",
                Kind = "crossGuard",
                Owner = "team",
                Value = Formulas.HeartCrossDamageReduction,
                TurnsLeft = 1,
                Stack = "replace",
            });
            _hud.RefreshStatusIcons();

            // 在 6×5 棋盘呈现强化+、毒珠、暗黑盖布、轮盘旋转环、T0 古金锁链封印与 T0 青墨灵雾云团全部特殊珠实机质感
            _board.SetEnhanced(0, 1, true);
            _board.SetEnhanced(1, 2, true);
            _board.SetEnhanced(2, 4, true);
            _board.SetEnhanced(3, 1, true);
            _board.Set(0, 5, "poison");
            _board.Set(4, 0, "poison");
            _board.SetShrouded(1, 4, true);
            _board.SetRoulette(2, 2, true);
            _board.Seal(2, 0);
            _board.ApplyCloudPatch(3, 4, 2, 2, 2);
            _boardView.RefreshOrbStates();
            _boardView.SetFeverLevel(2);

            _auditDragBarRatio = 0.72f;
            _hud.SetDragBar(true, 0.72f);
            if (_routeHintBtnRt != null) _routeHintBtnRt.gameObject.SetActive(false);
            var masteryChips = new List<MultiplierChip>
            {
                new MultiplierChip("main", "主·极连×2.2"),
                new MultiplierChip("co", "副·心盾×1.8"),
                new MultiplierChip("shape", "十字×1.65"),
                new MultiplierChip("star", "灵耀+40%"),
            };
            _hud.ShowMasterMultiplier(
                combo: 6,
                totalMult: 16.8,
                breakdown: "主·极连×2.2 · 副·心盾×1.8 · 十字×1.65 · 灵耀+40%",
                isLiveDrag: false,
                punch: false,
                chips: masteryChips);
            _petBar.PulseLeaderCrowns(true, true);
            _boardView.SpawnAuditBoardComboStampsShowcase();
            // 演示连消印章清格后再封印 (2, 0)，确保 T0 古金锁链翡翠封印不被邻格消珠自动解封，与右下青墨灵雾同屏实拍验真！
            _board.Seal(2, 0);
            _boardView.RefreshOrbStates();

            int[] sampleAtks = { 14820, 28600, 42900, 68400, 118500 };
            double[] sampleMults = { 4.2, 6.8, 9.6, 16.8, 22.4 };
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                int idx = Mathf.Min(i, sampleAtks.Length - 1);
                _petBar.SetPetRollingAttack(i, sampleAtks[idx], sampleMults[idx]);
            }
        }

        /// <summary>Milestone 2A 乾坤大盘 7×6=42格实机巡检态：验证 7×6 网格居中严丝合缝 + 6大机制特殊珠 + 紫金总倍率核爆计。</summary>
        public void PrepareAudit7x6BoardShowcase()
        {
            if (_ctrl == null || _hud == null || _petBar == null || _shakeRoot == null) return;
            _fx?.ClearAllFloats();
            _fx?.ClearAuditStarSurge();

            // 原地替换为 7×6 乾坤大盘并挂载到原棋盘层级，验证在 9:16 与 19.5:9 下与上方宠物栏零碰撞！
            int boardSibling = _boardView?.BoardAreaRt != null ? _boardView.BoardAreaRt.GetSiblingIndex() : -1;
            if (_boardView?.BoardAreaRt != null)
            {
                UnityEngine.Object.Destroy(_boardView.BoardAreaRt.gameObject);
            }
            _board = new BoardModel(rng: () => 0.37, cols: 7, rows: 6, enhancedSpawnRate: 0.28);
            string[] pat = { "fire", "water", "wood", "metal", "earth", "heart" };
            for (int r = 0; r < _board.Rows; r++)
            {
                for (int c = 0; c < _board.Cols; c++)
                {
                    _board.Set(r, c, pat[(r * 2 + c) % pat.Length]);
                    _board.SetEnhanced(r, c, (r + c) % 4 == 0);
                }
            }
            _board.Set(0, 6, "poison");
            _board.Set(5, 0, "poison");
            _board.SetShrouded(1, 5, true);
            _board.SetShrouded(4, 6, true);
            _board.SetRoulette(2, 3, true);
            _board.SetRoulette(3, 4, true);

            _boardView = new BattleBoardView(
                _board, _L, this,
                canDrag: () => false,
                isOrbActive: _ => true,
                dragTimeLimit: () => 12f,
                onDragStart: null,
                onDragEnd: null);
            _boardView.Build(_shakeRoot);
            if (boardSibling >= 0 && _boardView.BoardAreaRt != null)
            {
                _boardView.BoardAreaRt.SetSiblingIndex(boardSibling);
            }
            _boardView.SetFeverLevel(2);

            _hud.SetDragBar(true, 0.84f);
            if (_routeHintBtnRt != null) _routeHintBtnRt.gameObject.SetActive(false);
            var bigBoardChips = new List<MultiplierChip>
            {
                new MultiplierChip("main", "主·天元×1.9"),
                new MultiplierChip("co", "副·五色×2.4"),
                new MultiplierChip("shape", "十字×1.65"),
                new MultiplierChip("star", "灵耀+60%"),
            };
            _hud.ShowMasterMultiplier(
                combo: 8,
                totalMult: 28.4,
                breakdown: "主·天元×1.9 · 副·五色×2.4 · 十字×1.65 · 灵耀+60%",
                isLiveDrag: false,
                punch: false,
                chips: bigBoardChips);
            _petBar.PulseLeaderCrowns(true, true);

            int[] sampleAtks = { 24600, 48200, 76800, 128000, 196000 };
            double[] sampleMults = { 8.4, 12.6, 16.4, 24.8, 28.4 };
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                int idx = Mathf.Min(i, sampleAtks.Length - 1);
                _petBar.SetPetRollingAttack(i, sampleAtks[idx], sampleMults[idx]);
            }
        }

        /// <summary>4 拍电影级斜切空间裂隙 UR 奥义定格帧实机巡检态（含朱红篆印、420px 主立绘、520px 视差剪影与舞台推镜）。</summary>
        public void PrepareAuditUrCutinShowcase()
        {
            if (_ctrl == null || _fx == null) return;
            ClearAuditPadShowcase();
            var db = BalanceDatabase.Instance;
            PetDef urPet = null;
            int star = 5;
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                if (_ctrl.Team[i].Def != null && _ctrl.Team[i].Def.Rarity >= 4)
                {
                    urPet = _ctrl.Team[i].Def;
                    star = _ctrl.Team[i].Star;
                    break;
                }
            }
            if (urPet == null) urPet = db.GetPet("pet_002") ?? db.Root.Pets[0];
            var skill = db.GetSkill(urPet.SkillId);
            string skillName = skill != null ? skill.Name : "剑舞乱斩";
            string skinId = PlayerData.Instance.EffectiveSkinOf(urPet.Id);
            string portrait = AssetLoader.PetShowcasePath(urPet.Id, star, skinId);
            Color elCol = BattleLayoutMetrics.FxElementColor(urPet.Element);
            string battleCry = AudioManager.UrBattleCryOf(urPet.Id);
            string elName = BalanceDatabase.ElementName(urPet.Element);
            SetStageCinemaZoom(1.065f);
            _fx.ShowAuditUrCutinPreview(urPet.Name, skillName, portrait, elCol,
                element: urPet.Element,
                battleCry: battleCry,
                tacticalTag: $"4段{elName}系斩击 · 破无伤盾");
        }

        /// <summary>非 UR 常规技「零横幅原位卡槽跃起 + 能量直连棋盘 + 无框战术飞印」定格帧实机巡检态。</summary>
        public void PrepareAuditInPlaceSkillShowcase()
        {
            if (_ctrl == null || _fx == null || _petBar == null) return;
            ClearAuditPadShowcase();
            int targetIdx = Mathf.Min(2, Math.Max(0, _ctrl.Team.Count - 1));
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                if (_ctrl.Team[i].Def != null && _ctrl.Team[i].Def.Rarity < 4)
                {
                    targetIdx = i;
                    break;
                }
            }
            var pet = _ctrl.Team[targetIdx];
            Color elCol = BattleLayoutMetrics.FxElementColor(pet.Def.Element);
            string elName = BalanceDatabase.ElementName(pet.Def.Element);
            string skillName = pet.Skill != null ? pet.Skill.Name : "沧澜灵潮";
            Vector2 slotPos = _petBar.SlotPos750(targetIdx);
            Vector2 boardCenter = _boardView != null
                ? _boardView.WorldPos750Of(new BoardCell(2, Math.Min(3, _board.Cols - 1)))
                : new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.PetBarY + 280f);

            _petBar.SetAuditSkillCastPop(targetIdx, elCol);
            _arenaStage?.TriggerPetSkillCastPose(targetIdx, pet.Def.Element);
            _fx.ShowAuditInPlaceSkillPreview(slotPos, skillName, $"转{elName}珠 ×6 · 破甲削防", elCol, pet.Def.Element, boardCenter);
        }

        /// <summary>Milestone 3A 灵耀增伤珠「六色同款发光与本色元素彗星升空灌注」满帧视觉实拍态（水/木/火三色同屏印证）。</summary>
        public void PrepareAuditStarSurgeShowcase()
        {
            if (_ctrl == null || _hud == null || _petBar == null || _board == null || _boardView == null || _fx == null) return;
            PrepareAuditPadMasteryShowcase();
            _boardView.ClearBoardComboStamps();
            _board.ClearCloud();
            _board.UnsealAll();
            // 补全上面连击落印演示清空的格位，确保灵耀增伤实拍呈现饱满 6×5 满盘！
            string[] refillEls = { "fire", "water", "wood", "metal", "earth", "heart" };
            for (int r = 0; r < _board.Rows; r++)
            {
                for (int c = 0; c < _board.Cols; c++)
                {
                    if (string.IsNullOrEmpty(_board.Get(r, c)))
                    {
                        _board.Set(r, c, refillEls[(r * 2 + c) % refillEls.Length]);
                    }
                }
            }
            // 在棋盘上显式放置 3 颗不同属性（水/木/火）增伤珠并同步刷新棋盘贴图，实拍同款增伤演出在各自珠色下的高度统一与高区分度！
            var cells = new[]
            {
                (r: 0, c: 1, el: "water"),
                (r: 2, c: 4, el: "wood"),
                (r: 1, c: 2, el: "fire"),
            };
            var orbPts = new List<Vector2>(cells.Length);
            var orbEls = new List<string>(cells.Length);
            for (int i = 0; i < cells.Length; i++)
            {
                _board.Set(cells[i].r, cells[i].c, cells[i].el);
                _board.SetEnhanced(cells[i].r, cells[i].c, true);
                _board.SetShrouded(cells[i].r, cells[i].c, false);
                _board.SetRoulette(cells[i].r, cells[i].c, false);
                orbPts.Add(_boardView.WorldPos750Of(new BoardCell(cells[i].r, cells[i].c)));
                orbEls.Add(cells[i].el);
            }
            // 同屏补齐金/土/心三颗增伤珠，单张实机截图一眼看完六大属性增伤发光全统一！
            _board.Set(3, 1, "metal"); _board.SetEnhanced(3, 1, true);
            _board.Set(3, 2, "earth"); _board.SetEnhanced(3, 2, true);
            _board.Set(3, 3, "heart"); _board.SetEnhanced(3, 3, true);
            _boardView.SyncAllSprites();

            var petPts = new List<Vector2>
            {
                _petBar.SlotPos750(Mathf.Min(4, Mathf.Max(0, _ctrl.Team.Count - 1))),
                _petBar.SlotPos750(Mathf.Min(2, Mathf.Max(0, _ctrl.Team.Count - 1))),
            };
            _fx.ShowAuditStarSurgePreview(orbPts, petPts, _hud.GetMasterMultCenter750(), orbEls);
            _hud.PulseStarSurgeImpact("fire");
        }

        /// <summary>Milestone 5 10连+「天元破界」全屏特写终结技实机巡检态。</summary>
        public void PrepareAuditZenithFinisherShowcase()
        {
            if (_ctrl == null || _fx == null) return;
            ClearAuditPadShowcase();
            var db = BalanceDatabase.Instance;
            var leadPet = _ctrl.Team.Count > 0 ? _ctrl.Team[0] : null;
            PetDef def = leadPet?.Def ?? db.GetPet("pet_002") ?? db.Root.Pets[0];
            int star = leadPet != null ? leadPet.Star : 5;
            string skinId = PlayerData.Instance.EffectiveSkinOf(def.Id);
            string portrait = AssetLoader.PetShowcasePath(def.Id, star, skinId);
            _fx.ShowAuditZenithFinisherPreview(11, def.Name, def.Element, portrait, isBossKill: false);
            if (_routeHintBtnRt != null) _routeHintBtnRt.gameObject.SetActive(false);
        }

        public void ClearAuditPadShowcase()
        {
            _auditDragBarRatio = null;
            SetStageCinemaZoom(1.0f);
            UiTooltipKit.DismissToast();
            _fx?.ClearAllFloats();
            _fx?.ClearAuditUrCutin();
            _fx?.ClearAuditInPlaceSkill();
            _fx?.ClearAuditStarSurge();
            _fx?.ClearAuditZenithFinisher();
            _petBar?.ClearAuditSkillCastPop();
            _hud?.SetDragBar(false, 1f);
            _hud?.HideMasterMultiplier();
            _hud?.HideRouteGuideBanner();
            _boardView?.ClearRouteGuide();
            _boardView?.ClearBoardComboStamps();
            _boardView?.SetAttackFocusDim(false);
            _petBar?.ClearAllRollingMultipliers();
            _boardView?.SetFeverLevel(0);
            SyncRouteHintButtonState();
        }

        /// <summary>Milestone 8 巡检态：AI 天机指路鎏金轨迹 + 荆棘灵珠 + 2×2 仙雾云团 + 首领 50% 锁血与 2 层晶盾同屏展示。</summary>
        public void PrepareAuditPhase8RouteAndHazardsShowcase()
        {
            if (_ctrl == null || _board == null || _boardView == null || _hud == null) return;
            ClearAuditPadShowcase();
            _ctrl.ConfigureBossPhasePreviewForAudit(armedLock: true, crystalShields: 2);
            _hud.RefreshEnemyHp(snap: true);
            _hud.RefreshStatusIcons();

            _board.SetThorn(0, 5, true);
            _board.SetThorn(4, 0, true);
            _board.ApplyCloudPatch(3, 4, 2, 2, turns: 2);
            _boardView.RefreshOrbStates();

            var opts = _ctrl.BuildRouteSolveOptions(_board);
            var plan = BoardRouteSolver.Solve(_board, opts);
            if (plan != null && plan.IsValid)
            {
                _boardView.ShowRouteGuide(plan);
                _hud.ShowRouteGuideBanner(plan.SummaryText);
            }
            SyncRouteHintButtonState();
        }

        /// <summary>满载状态压测敌情详情弹窗（破防-40% + 灼烧 + 眩晕 + 蓄力×2.2 + 己方十字铁壁/全队增伤/必暴），验证零重叠零英文泄漏！</summary>
        public void ShowAuditRichEnemyDetailStress()
        {
            if (_ctrl == null || _hud == null) return;
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_brk", Kind = "enemyDefenseBreak", Owner = "enemy", Value = 0.40, TurnsLeft = 3 });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_dot", Kind = "dot", Owner = "enemy", Value = 180, TurnsLeft = 2 });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_stun", Kind = "stun", Owner = "enemy", Value = 1, TurnsLeft = 1 });
            _ctrl.Enemy.Charging = new EnemyChargeState { Mult = 2.2, SkillId = "audit_heavy", ReleaseVfx = "heavy" };
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_cg", Kind = "crossGuard", Owner = "team", Value = 0.35, TurnsLeft = 1 });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_buff", Kind = "teamDamageBuff", Owner = "team", Value = 1.45, TurnsLeft = 2 });
            _ctrl.Statuses.Add(new StatusInstance { Id = "audit_crit", Kind = "guaranteedCrit", Owner = "team", Value = 1, TurnsLeft = 2 });
            _hud.RefreshStatusIcons();
            _hud.ShowEnemyDetailModal();
        }

        /// <summary>巡检态展示 4× 雕金转珠灵能倒计时条与全新分色回合状态胶囊。</summary>
        public void ShowAuditDragBarShowcase()
        {
            if (_hud == null) return;
            _hud.CloseEnemyDetail();
            _auditDragBarRatio = 0.64f;
            _hud.SetDragBar(true, 0.64f);
        }

        /// <summary>巡检态压测：5 只灵宠齐射后的「宠物头像区逐宠伤害汇总 + 回合总伤害」满载态。</summary>
        public void PrepareAuditFloatPetRecapShowcase()
        {
            if (_ctrl == null || _fx == null || _petBar == null) return;
            ClearAuditPadShowcase();
            int[] dmgs = { 14820, 28600, 42900, 68400, 118500 };
            bool[] crits = { false, true, true, false, true };
            var summaries = new List<TurnPetDamageSummary>(_ctrl.Team.Count);
            int total = 0;
            for (int i = 0; i < _ctrl.Team.Count; i++)
            {
                int d = dmgs[Mathf.Min(i, dmgs.Length - 1)];
                bool c = crits[Mathf.Min(i, crits.Length - 1)];
                total += d;
                Vector2 sp = _petBar.SlotPos750(i);
                summaries.Add(new TurnPetDamageSummary
                {
                    SlotIndex = i,
                    SlotX750 = sp.x,
                    SlotY750 = sp.y,
                    Element = _ctrl.Team[i].Def.Element,
                    Damage = d,
                    IsCrit = c,
                });
            }
            _fx.ShowTurnTotalDamage(
                total, 8, summaries.Count, BattleLayoutMetrics.LogicW * 0.52f, _L.EnemyCenterY - 16f,
                Mathf.Max(1, _ctrl.Enemy.MaxHp), summaries,
                causalBreakdown: "8连 · 主·极连×2.2 · 副·心盾×1.8 · 灵耀+40%",
                animateRoll: false, showPetSlotRecap: true);
            if (_routeHintBtnRt != null) _routeHintBtnRt.gameObject.SetActive(false);
        }

        /// <summary>巡检态压测：满屏爽感高频连击爆发（6 段含克制/暴击/抵抗全语义飘字 + 3 条战术状态公告 + 己方回血/盾挡同帧浮现）。</summary>
        public void PrepareAuditFloatBarrageShowcase()
        {
            if (_ctrl == null || _fx == null) return;
            ClearAuditPadShowcase();
            Vector2 hitPt = _arenaStage != null ? _arenaStage.GetEnemyImpactPos750() : new Vector2(_L.EnemyCenterX, _L.EnemyCenterY);
            string[] els = { "metal", "wood", "water", "fire", "earth", "metal" };
            int[] dmgs = { 8420, 16950, 24300, 48920, 19800, 62480 };
            bool[] crits = { false, true, false, true, false, true };
            int[] ctrs = { 1, 1, 0, 1, -1, 1 };
            for (int i = 0; i < dmgs.Length; i++)
            {
                int petIdx = _ctrl.Team.Count > 0 ? (i % _ctrl.Team.Count) : -1;
                string petAv = petIdx >= 0 ? PetAvatarPathForIndex(petIdx) : null;
                _fx.SpawnEnemyHitDamage(hitPt.x, hitPt.y, els[i], dmgs[i], crits[i], ctrs[i], i, dmgs.Length, combo: 8, petAvatarPath: petAv);
            }
            _fx.SpawnFloat("十连破天！", BattleLayoutMetrics.LogicW * 0.5f, _L.EnemyCenterY - 96f, UiTheme.Hex(0xF6B4FF), 1.32f);
            _fx.SpawnFloat("破防 -40% ×3", _L.EnemyCenterX, _L.EnemyCenterY - 50f, UiTheme.Hex(0xFF8A65), 1.18f);
            _fx.SpawnFloat("灼烧 180/回合 ×2", _L.EnemyCenterX, _L.EnemyCenterY - 76f, UiTheme.Hex(0xFF7043), 1.12f);
            _fx.SpawnHeroHealFloat(1240, BattleLayoutMetrics.LogicW * 0.34f, _L.HeroBarY - 30f);
            _fx.SpawnHeroHitFloat("盾挡 -420", BattleLayoutMetrics.LogicW * 0.66f, _L.HeroBarY - 30f, shield: true);
            if (_routeHintBtnRt != null) _routeHintBtnRt.gameObject.SetActive(false);
        }
    }
}
