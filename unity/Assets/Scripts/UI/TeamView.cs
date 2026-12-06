using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 编队五槽位交互器（1:1 对齐 teamStageDrag.ts + TeamScene 长按技能预览）：
    /// - 拖拽立绘交换站位（含拖入中央位晋升队长）
    /// - 短按已上阵宠下阵
    /// - 长按 >= 0.42s 弹出技能预览气泡
    /// </summary>
    public sealed class TeamSlotInteractor : MonoBehaviour,
        IPointerDownHandler, IPointerUpHandler, IPointerClickHandler,
        IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public int TeamIndex;
        public string PetId;
        public Action<int> OnTapSlot;
        public Action<string, Vector2> OnLongPressPet;
        public Action<int, PointerEventData> OnBeginSlotDrag;
        public Action<PointerEventData> OnSlotDrag;
        public Action<int, PointerEventData> OnEndSlotDrag;

        private bool _down;
        private bool _dragging;
        private bool _longFired;
        private float _downTime;
        private Vector2 _downPos;

        private void Update()
        {
            if (_down && !_dragging && !_longFired && !string.IsNullOrEmpty(PetId))
            {
                if (Time.unscaledTime - _downTime >= 0.42f)
                {
                    _longFired = true;
                    OnLongPressPet?.Invoke(PetId, _downPos);
                }
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _down = true;
            _dragging = false;
            _longFired = false;
            _downTime = Time.unscaledTime;
            _downPos = eventData.position;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (string.IsNullOrEmpty(PetId)) return;
            _dragging = true;
            _down = false;
            OnBeginSlotDrag?.Invoke(TeamIndex, eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (_dragging) OnSlotDrag?.Invoke(eventData);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            _dragging = false;
            OnEndSlotDrag?.Invoke(TeamIndex, eventData);
        }

        public void OnPointerUp(PointerEventData eventData) => _down = false;

        public void OnPointerClick(PointerEventData eventData)
        {
            if (_dragging || _longFired) return;
            if (Vector2.Distance(_downPos, eventData.position) > 18f) return;
            OnTapSlot?.Invoke(TeamIndex);
        }
    }

    /// <summary>候选格长按技能预览（不截获拖拽事件，与 ScrollSafeClickable 协同）。</summary>
    public sealed class TeamPoolLongPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public string PetId;
        public Action<string, Vector2> OnLongPress;
        private bool _down;
        private bool _fired;
        private float _t0;
        private Vector2 _pos;

        private void Update()
        {
            if (_down && !_fired && Time.unscaledTime - _t0 >= 0.48f)
            {
                _fired = true;
                OnLongPress?.Invoke(PetId, _pos);
            }
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _down = true;
            _fired = false;
            _t0 = Time.unscaledTime;
            _pos = eventData.position;
        }

        public void OnPointerUp(PointerEventData eventData) => _down = false;
        public void OnPointerExit(PointerEventData eventData) => _down = false;
    }

    /// <summary>
    /// 战前编队场景（1:1 逐像素复刻 src/scenes/TeamScene.ts + teamStage.ts + teamStageDrag.ts + teamEnemyIntelCard.ts + teamPrepChrome.ts + teamPetList.ts）：
    /// - 全屏等比 Cover 背景（scene_pet_pool.jpg），开放通透构图（无厚重不透明抽屉盒）
    /// - 顶栏返回玉佩 + 「编队」名匾 + 下方关卡短名副标题
    /// - 单行半透敌情条（属性珠 + 无框圆敌人头像 + 敌名 + 血攻 + 克制/抵抗 + 细箭头波次翻页）
    /// - 开放式五槽透视舞台：中路队长金座略高、两侧石座浅下垂（dy=[12,6,0,6,12]）；队长头顶朱砂飘带 + 双行队长技浮泡；
    ///   底部平齐五行珠 + 皇冠晋升钮；支持拖拽立绘换位/晋升队长 + 长按技能预览气泡
    /// - 半透队伍总览条（按 STAT_UI 分色的生命/攻击/回复 + 「五行」+ 5 属性覆盖珠，无冗余战力分）
    /// - 「—— 可选灵宠 ——」+ 居中 plate_success/plate_cream 6 属性筛选钮（全/金/木/火/水/土）
    /// - 5 列方格候选池（UiKit.CreateGridScrollView 零溢出顺滑滚，含紧凑深色定位胶囊 + Q 版五星 + Lv；上阵仅清透绿罩不盖大 ✓；点选就地刷新不跳滚）
    /// - 底部宽幅「开始战斗」绿色主钮（806×126）
    /// </summary>
    public sealed class TeamView : MonoBehaviour
    {
        private IAppRouter _router;
        private string _stageId;
        private BattleLaunchContext _ctx;
        private int _waveIdx;
        private string _filterElement = "all";

        // 局部刷新宿主（点选上/下阵时保留候选池滚动位置，不整页销毁跳顶）
        private RectTransform _rootRt;
        private RectTransform _intelHost;
        private RectTransform _stageHost;
        private RectTransform _summaryHost;
        private RectTransform _poolHost;
        private RectTransform _ctaHost;
        private RectTransform _dragLayer;
        private RectTransform _skillBubbleLayer;

        private readonly Dictionary<string, GameObject> _poolVeils = new Dictionary<string, GameObject>();
        private readonly Dictionary<int, RectTransform> _stageSlotRects = new Dictionary<int, RectTransform>();
        private readonly Dictionary<int, Image> _stageSlotBodies = new Dictionary<int, Image>();
        private Image _dragGhost;
        private int _draggingTeamIdx = -1;
        private int _hoverTeamIdx = -1;
        private Coroutine _poolBuildCo;

        private void OnDestroy() => StopPoolBuild();

        private void StopPoolBuild()
        {
            if (_poolBuildCo != null)
            {
                StopCoroutine(_poolBuildCo);
                _poolBuildCo = null;
            }
        }

        public void Init(IAppRouter router, string stageId, BattleLaunchContext customBattle = null)
        {
            _router = router;
            _stageId = stageId;
            _ctx = customBattle ?? new BattleLaunchContext { Mode = "mainline", StageId = stageId };
            _waveIdx = 0;
            _filterElement = "all";
            var preStage = BalanceDatabase.Instance?.GetStage(_stageId);
            if (preStage != null) AssetLoader.PrewarmBattleStageAssets(preStage);
            BuildFullScene();
        }

        public void Refresh() => BuildFullScene();

        private void BuildFullScene()
        {
            StopPoolBuild();
            _rootRt = (RectTransform)transform;
            UiKit.Stretch(_rootRt);
            UiKit.ClearChildren(_rootRt);
            _poolVeils.Clear();
            _stageSlotRects.Clear();
            _stageSlotBodies.Clear();

            var db = BalanceDatabase.Instance;
            var stage = db.GetStage(_stageId) ?? (db.Root.Stages.Count > 0 ? db.Root.Stages[0] : null);
            if (stage == null) return;

            float topSafe = PortraitViewport.TopSafeInsetDesign;

            // 1. 等比 Cover 背景
            UiKit.CreateCoverBackground("Bg", _rootRt, "subpackages/pkg-scene/images/bg/scene_pet_pool.jpg");

            // 2. 顶栏丝滑羽化墨青幕 + 青玉返回钮 + 「出战编队」墨玉名匾 + 关卡副标题
            float headerCenterY = topSafe + 68f;
            var topScrim = UiKit.CreateImage("HeaderScrim", _rootRt, UiTheme.Hex(0x0A1B23, 0.56f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerCenterY + 132f);

            UiKit.CreateBackButton(_rootRt, GoBack, headerCenterY);

            var plaque = UiKit.CreateNamePlaque("HeaderPlaque", _rootRt, "出战编队", plate: "scene", width: 480f, height: 98f, fontSize: 40);
            UiKit.AnchorTop(plaque, headerCenterY - 49f, 480f, 98f);

            string subStage = _ctx.Mode == "tower"
                ? $"通天塔 · 第 {_ctx.TowerFloor} 层"
                : (_ctx.Mode == "realm" ? $"{stage.Name} · 秘境试炼" : (stage.DisplayLabel ?? stage.Name));
            var stageSub = UiKit.CreateText("StageSub", _rootRt, subStage, 24, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)stageSub.transform, headerCenterY + 52f, 760f, 34f);
            UiKit.AddOutline(stageSub, UiTheme.Hex(0x0A1B23, 0.92f), 1.8f);

            // 3. 固定分区宿主
            float intelTop = headerCenterY + 94f;
            _intelHost = UiKit.CreateRect("IntelHost", _rootRt);
            UiKit.AnchorTop(_intelHost, intelTop, 1080f, 96f);

            float stageTop = intelTop + 102f;
            _stageHost = UiKit.CreateRect("StageHost", _rootRt);
            UiKit.AnchorTop(_stageHost, stageTop, 1080f, 496f);

            float summaryTop = stageTop + 500f;
            _summaryHost = UiKit.CreateRect("SummaryHost", _rootRt);
            UiKit.AnchorTop(_summaryHost, summaryTop, 1080f, 88f);

            float botSafe = PortraitViewport.BottomSafeInsetDesign;
            float ctaH = 166f + botSafe;
            float poolTop = summaryTop + 94f;
            _poolHost = UiKit.CreateRect("PoolHost", _rootRt);
            UiKit.Stretch(_poolHost, 0f, ctaH, 0f, poolTop);

            _ctaHost = UiKit.CreateRect("CtaHost", _rootRt);
            UiKit.AnchorBottom(_ctaHost, 0f, 1080f, ctaH);

            // 拖拽浮层 & 技能预览浮层
            _dragLayer = UiKit.CreateRect("DragLayer", _rootRt);
            UiKit.Stretch(_dragLayer);

            _skillBubbleLayer = UiKit.CreateRect("SkillBubbleLayer", _rootRt);
            UiKit.Stretch(_skillBubbleLayer);
            _skillBubbleLayer.gameObject.SetActive(false);

            RebuildEnemyIntel(stage);
            RebuildStage();
            RebuildSummary();
            RebuildCandidatePool();
            RebuildCta(stage);

            if (_ctx.Mode == "mainline")
            {
                var pd = PlayerData.Instance;
                var els = new List<string>();
                for (int i = 0; i < pd.Team.Count; i++)
                {
                    var p = db.GetPet(pd.Team[i]);
                    if (p != null) els.Add(p.Element);
                }
                GuideOverlays.TryShowTeamOrbCoach(_rootRt, stage, els);
            }
        }

        private void RefreshAfterTeamMutation()
        {
            var pd = PlayerData.Instance;
            RebuildStage();
            RebuildSummary();
            // 就地切换候选格绿罩，不重建 ScrollRect 保持滚动位置零抖动
            foreach (var kv in _poolVeils)
            {
                if (kv.Value != null) kv.Value.SetActive(pd.IsInTeam(kv.Key));
            }
            var db = BalanceDatabase.Instance;
            var stage = db.GetStage(_stageId) ?? (db.Root.Stages.Count > 0 ? db.Root.Stages[0] : null);
            if (stage != null) RebuildCta(stage);
        }

        // ═══════════ 1. 单行半透敌情胶囊（994×92，对齐 teamEnemyIntelCard.ts） ═══════════

        private void RebuildEnemyIntel(StageDef stage)
        {
            UiKit.ClearChildren(_intelHost);
            var db = BalanceDatabase.Instance;
            int totalWaves = Mathf.Max(1, stage.Waves.Count);
            _waveIdx = Mathf.Clamp(_waveIdx, 0, totalWaves - 1);
            var enemy = stage.Waves[_waveIdx].Def;
            var stats = Formulas.EnemyStatsForStage(enemy, stage, db);
            string counterEl = db.CounterElementOf(enemy.Element);
            string resistEl = db.ResistedElementOf(enemy.Element);

            var bar = UiKit.CreateRoundedPanel("EnemyIntel", _intelHost,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold, 24, 2.4f);
            var brt = UiKit.AnchorTop((RectTransform)bar.transform, 2f, 1000f, 90f);

            // 属性珠（42px）
            var elOrb = UiKit.CreateSpriteImage("ElOrb", brt, AssetLoader.OrbImagePath(enemy.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)elOrb.transform, 18f, 24f, 42f, 42f);

            // 无框圆裁切敌人头像（70px）
            var maskGo = new GameObject("AvMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(brt, false);
            maskGo.GetComponent<Image>().sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 96);
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.AnchorTopLeft((RectTransform)maskGo.transform, 68f, 10f, 70f, 70f);
            var eArt = UiKit.CreateSpriteImage("Art", maskGo.transform, AssetLoader.EnemyImagePath(enemy.Id, enemy.Image), preserveAspect: true);
            UiKit.Stretch((RectTransform)eArt.transform);

            // 敌名
            string eName = enemy.Name ?? "妖兽";
            if (eName.Length > 6) eName = eName.Substring(0, 6) + "…";
            var nm = UiKit.CreateText("Name", brt, eName, 25, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 148f, 23f, 156f, 44f);

            // 血 / 攻（深墨青玉底配高亮冰蓝/珊瑚橙，CR > 9）
            var hpIc = UiKit.CreateSpriteImage("HpIc", brt, "images/ui/icon/stat_hp.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)hpIc.transform, 310f, 28f, 32f, 32f);
            var hpVal = UiKit.CreateText("HpVal", brt, stats.Hp.ToString(), 24, UiTheme.Hex(0x78CEF8), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hpVal.transform, 346f, 25f, 96f, 40f);

            var atkIc = UiKit.CreateSpriteImage("AtkIc", brt, "images/ui/icon/stat_atk.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)atkIc.transform, 448f, 28f, 32f, 32f);
            var atkVal = UiKit.CreateText("AtkVal", brt, stats.Atk.ToString(), 24, UiTheme.Hex(0xFF9874), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)atkVal.transform, 484f, 25f, 84f, 40f);

            // 克制 / 抵抗微标
            var cOrb = UiKit.CreateSpriteImage("COrb", brt, AssetLoader.OrbImagePath(counterEl), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)cOrb.transform, 574f, 28f, 34f, 34f);
            var cTxt = UiKit.CreateText("CTxt", brt, "克制", 23, UiTheme.Hex(0x86F2D0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)cTxt.transform, 612f, 25f, 62f, 40f);

            var rOrb = UiKit.CreateSpriteImage("ROrb", brt, AssetLoader.OrbImagePath(resistEl), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rOrb.transform, 680f, 28f, 34f, 34f);
            var rTxt = UiKit.CreateText("RTxt", brt, "抵抗", 23, UiTheme.Hex(0xB4C8CE), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rTxt.transform, 718f, 25f, 62f, 40f);

            // 多波次翻页（放大至 68×68px 人体工学触控热区 + 青玉金边圆托！）
            if (totalWaves > 1)
            {
                var prev = UiKit.CreateButton("PrevWave", brt, "‹", UiTheme.Hex(0x162C36, 0.85f), UiTheme.PlaqueGoldText, 40, () =>
                {
                    _waveIdx = (_waveIdx - 1 + totalWaves) % totalWaves;
                    RebuildEnemyIntel(stage);
                }, cornerRadius: 34, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)prev.transform, 134f, 11f, 68f, 68f);

                var wTxt = UiKit.CreateText("WaveNum", brt, $"{_waveIdx + 1}/{totalWaves}", 24, UiTheme.Hex(0xFFF9EA), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTopRight((RectTransform)wTxt.transform, 76f, 23f, 58f, 44f);

                var next = UiKit.CreateButton("NextWave", brt, "›", UiTheme.Hex(0x162C36, 0.85f), UiTheme.PlaqueGoldText, 40, () =>
                {
                    _waveIdx = (_waveIdx + 1) % totalWaves;
                    RebuildEnemyIntel(stage);
                }, cornerRadius: 34, addLabelOutline: false);
                UiKit.AnchorTopRight((RectTransform)next.transform, 8f, 11f, 68f, 68f);
            }
        }

        // ═══════════ 2. 开放式五槽透视舞台（对齐 teamStage.ts + teamStageDrag.ts） ═══════════

        private void RebuildStage()
        {
            UiKit.ClearChildren(_stageHost);
            _stageSlotRects.Clear();
            _stageSlotBodies.Clear();

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var team = pd.Team;

            // 1:1 对齐 teamStage.ts：视觉位 0..4 = team[3, 1, 0(中路队长), 2, 4]
            // 两侧浅下垂（dy = [12, 6, 0, 6, 12]），缩放 [0.96, 1.0, 1.12, 1.0, 0.96]
            // 按由远到近绘制顺序 [3, 4, 1, 2, 0] 保证队长立绘在最前层
            var slotDefs = new (int teamIdx, float x, float yFromBottom, float scale, bool isLeader)[]
            {
                (3, -374f, 68f, 0.96f, false),
                (4,  374f, 68f, 0.96f, false),
                (1, -187f, 74f, 1.00f, false),
                (2,  187f, 74f, 1.00f, false),
                (0,    0f, 80f, 1.12f, true),
            };

            // 队长头顶双行深墨青玉鎏金队长技浮泡（严格留足下方净空，彻底消除原队长飘带撞文字瑕疵！）
            if (team.Count > 0)
            {
                var leader = db.GetPet(team[0]);
                if (leader?.LeaderSkill != null)
                {
                    var bubble = UiKit.CreateRoundedPanel("LeaderPlaque", _stageHost,
                        new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.90f),
                        UiTheme.ChampagneGold, 20, 2.2f);
                    var lbrt = UiKit.AnchorTop((RectTransform)bubble.transform, 2f, 680f, 76f);

                    var r1 = UiKit.CreateText("R1", lbrt, $"★ 队长技 · {leader.LeaderSkill.Name}", 24, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTop((RectTransform)r1.transform, 6f, 640f, 32f);

                    var r2 = UiKit.CreateText("R2", lbrt, leader.LeaderSkill.Text ?? "", 21, UiTheme.Hex(0x8AF0D2), TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorBottom((RectTransform)r2.transform, 6f, 640f, 30f);
                }
            }

            // 渲染五个台座与灵宠
            for (int k = 0; k < slotDefs.Length; k++)
            {
                var sd = slotDefs[k];
                bool filled = sd.teamIdx < team.Count;
                string petId = filled ? team[sd.teamIdx] : null;
                var pet = filled ? db.GetPet(petId) : null;

                float pedW = 192f * sd.scale;
                float pedH = 74f * sd.scale;
                var slot = UiKit.CreateRect($"Slot_{sd.teamIdx}", _stageHost);
                UiKit.AnchorBottom(slot, sd.yFromBottom, pedW + 30f, 320f * sd.scale, sd.x);
                _stageSlotRects[sd.teamIdx] = slot;

                string pedPath = sd.isLeader
                    ? "subpackages/pkg-scene/images/ui/team/pedestal_gold.png"
                    : "subpackages/pkg-scene/images/ui/team/pedestal_stone.png";
                var ped = UiKit.CreateSpriteImage("Pedestal", slot, pedPath, preserveAspect: true);
                if (!filled) ped.color = new Color(1f, 1f, 1f, 0.55f);
                UiKit.AnchorBottom((RectTransform)ped.transform, 0f, pedW, pedH);

                if (filled && pet != null)
                {
                    int star = pd.PetStar(pet.Id);
                    string skin = pd.EquippedSkinOf(pet.Id);
                    float bodySz = 198f * sd.scale;

                    var hit = UiKit.CreateImage("PetHit", slot, new Color(0, 0, 0, 0), raycast: true);
                    var hrt = UiKit.AnchorBottom((RectTransform)hit.transform, pedH * 0.36f, bodySz, bodySz);
                    var body = UiKit.CreateSpriteImage("Body", hrt, AssetLoader.PetShowcasePath(pet.Id, star, skin), preserveAspect: true);
                    UiKit.Stretch((RectTransform)body.transform);
                    _stageSlotBodies[sd.teamIdx] = body;

                    var inter = hit.gameObject.AddComponent<TeamSlotInteractor>();
                    inter.TeamIndex = sd.teamIdx;
                    inter.PetId = pet.Id;
                    inter.OnTapSlot = OnTapStageSlot;
                    inter.OnLongPressPet = ShowSkillPreviewBubble;
                    inter.OnBeginSlotDrag = HandleBeginStageDrag;
                    inter.OnSlotDrag = HandleStageDrag;
                    inter.OnEndSlotDrag = HandleEndStageDrag;

                    // 队长精工鎏金徽章胶囊（位于立绘头顶上方 6px，距上方队长技板 54px 纯净净空，彻底零遮挡！）
                    if (sd.isLeader)
                    {
                        var crownPill = UiKit.CreatePill("LeaderRibbon", slot, UiTheme.Hex(0xC99638, 0.96f), UiTheme.Hex(0xFCE8AF), 2.0f);
                        var rrt = UiKit.AnchorBottom((RectTransform)crownPill.transform, pedH * 0.36f + bodySz + 6f, 118f, 34f);
                        var rTxt = UiKit.CreateText("L", rrt, "★ 队长", 21, UiTheme.Hex(0x2E1804), TextAnchor.MiddleCenter, false, true);
                        UiKit.Stretch((RectTransform)rTxt.transform, 6, 1, 6, 1);
                    }
                }
                else
                {
                    var emptyHit = UiKit.CreateImage("EmptyHit", slot, new Color(0, 0, 0, 0), raycast: true);
                    var ehrt = UiKit.AnchorBottom((RectTransform)emptyHit.transform, pedH * 0.25f, 140f, 140f);
                    var plus = UiKit.CreateText("Plus", ehrt, "+", 64, new Color(1f, 0.96f, 0.88f, 0.78f), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)plus.transform);
                    UiKit.AddOutline(plus, UiTheme.TextMain, 2f);
                    var b = emptyHit.gameObject.AddComponent<Button>();
                    b.targetGraphic = emptyHit;
                    b.transition = Selectable.Transition.None;
                    b.onClick.AddListener(() => UiKit.ShowToast("请从下方列表选择灵宠上阵"));
                }
            }

            // 底部统一水平基线：5 槽属性珠 + 非队长皇冠晋升钮（yFromBottom = 16，与底座对齐）
            for (int k = 0; k < slotDefs.Length; k++)
            {
                var sd = slotDefs[k];
                if (sd.teamIdx >= team.Count) continue;
                var pet = db.GetPet(team[sd.teamIdx]);
                if (pet == null) continue;

                var orb = UiKit.CreateSpriteImage($"StageOrb_{sd.teamIdx}", _stageHost, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
                UiKit.AnchorBottom((RectTransform)orb.transform, 16f, 40f, 40f, sd.isLeader ? sd.x : sd.x + 36f);

                if (!sd.isLeader)
                {
                    string capId = pet.Id;
                    var crown = UiKit.CreateSpriteButton($"Crown_{sd.teamIdx}", _stageHost, "images/ui/button/plate_cream.png", () =>
                    {
                        pd.SetLeader(capId);
                        UiKit.ShowToast($"更换队长 · {pet.Name}");
                        RefreshAfterTeamMutation();
                    }, sliced: true, preserveAspect: false);
                    var crt = UiKit.AnchorBottom((RectTransform)crown.transform, 8f, 72f, 58f, sd.x - 30f);
                    UiKit.ApplySmartNineSlice(crown.targetGraphic as Image, 58f, 72f);
                    var ct = UiKit.CreateText("C", crt, "★", 28, UiTheme.GoldDeep, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)ct.transform);
                }
            }
        }

        private void OnTapStageSlot(int teamIdx)
        {
            var pd = PlayerData.Instance;
            if (teamIdx < 0 || teamIdx >= pd.Team.Count) return;
            string petId = pd.Team[teamIdx];
            if (pd.RemoveFromTeam(petId))
            {
                AudioManager.PlaySfx("ui_back", 0.7f);
                RefreshAfterTeamMutation();
            }
            else
            {
                UiKit.ShowToast("队伍至少保留 1 只灵宠");
            }
        }

        private void HandleBeginStageDrag(int teamIdx, PointerEventData eventData)
        {
            var pd = PlayerData.Instance;
            if (teamIdx < 0 || teamIdx >= pd.Team.Count) return;
            _draggingTeamIdx = teamIdx;
            _hoverTeamIdx = -1;
            string petId = pd.Team[teamIdx];
            if (_stageSlotBodies.TryGetValue(teamIdx, out var srcBody) && srcBody != null)
            {
                srcBody.color = new Color(1f, 1f, 1f, 0.35f);
            }
            UiKit.ClearChildren(_dragLayer);
            string artPath = AssetLoader.PetShowcasePath(petId, pd.PetStar(petId), pd.EquippedSkinOf(petId));
            _dragGhost = UiKit.CreateSpriteImage("DragGhost", _dragLayer, artPath, preserveAspect: true);
            _dragGhost.color = new Color(1f, 1f, 1f, 0.92f);
            ((RectTransform)_dragGhost.transform).sizeDelta = new Vector2(228f, 228f);
            UpdateDragGhostPos(eventData);
        }

        private void HandleStageDrag(PointerEventData eventData)
        {
            if (_draggingTeamIdx < 0 || _dragGhost == null) return;
            UpdateDragGhostPos(eventData);

            int best = -1;
            float bestDist = 148f;
            foreach (var kv in _stageSlotRects)
            {
                if (kv.Key == _draggingTeamIdx || kv.Value == null) continue;
                Vector2 screenPos = RectTransformUtility.WorldToScreenPoint(eventData.pressEventCamera, kv.Value.position);
                float d = Vector2.Distance(screenPos, eventData.position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = kv.Key;
                }
            }
            if (best != _hoverTeamIdx)
            {
                if (_hoverTeamIdx >= 0 && _stageSlotBodies.TryGetValue(_hoverTeamIdx, out var oldB) && oldB != null)
                    oldB.color = Color.white;
                _hoverTeamIdx = best;
                if (_hoverTeamIdx >= 0 && _stageSlotBodies.TryGetValue(_hoverTeamIdx, out var newB) && newB != null)
                    newB.color = new Color(1f, 0.96f, 0.80f, 0.55f);
            }
        }

        private void HandleEndStageDrag(int teamIdx, PointerEventData eventData)
        {
            int target = _hoverTeamIdx;
            _draggingTeamIdx = -1;
            _hoverTeamIdx = -1;
            UiKit.ClearChildren(_dragLayer);
            _dragGhost = null;

            var pd = PlayerData.Instance;
            if (target >= 0 && target != teamIdx && target < pd.Team.Count)
            {
                bool leaderChanged = (teamIdx == 0 || target == 0);
                pd.SwapTeamSlots(teamIdx, target);
                AudioManager.PlayTeamEquip();
                if (leaderChanged && pd.Team.Count > 0)
                {
                    var leader = BalanceDatabase.Instance.GetPet(pd.Team[0]);
                    if (leader != null) UiKit.ShowToast($"更换队长 · {leader.Name}");
                }
                RefreshAfterTeamMutation();
                return;
            }
            RebuildStage();
        }

        private void UpdateDragGhostPos(PointerEventData eventData)
        {
            if (_dragGhost == null) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(_dragLayer, eventData.position, eventData.pressEventCamera, out var local))
            {
                ((RectTransform)_dragGhost.transform).anchoredPosition = local + new Vector2(0f, 36f);
            }
        }

        // ═══════════ 3. 半透队伍属性总览条（无战力分、按 STAT_UI 分色 + 「五行」覆盖珠） ═══════════

        private void RebuildSummary()
        {
            UiKit.ClearChildren(_summaryHost);
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            var specs = new List<TeamMemberSpec>();
            var covered = new HashSet<string>();
            for (int i = 0; i < pd.Team.Count; i++)
            {
                var p = db.GetPet(pd.Team[i]);
                if (p == null) continue;
                specs.Add(new TeamMemberSpec { Def = p, Level = pd.PetLevel(p.Id), Star = pd.PetStar(p.Id) });
                covered.Add(p.Element);
            }

            int hp = specs.Count > 0 ? Formulas.TeamMaxHp(specs, db) : 0;
            int atk = specs.Count > 0 ? Formulas.TeamAtk(specs, db) : 0;
            int rcv = specs.Count > 0 ? Formulas.TeamRcv(specs, db) : 0;

            var bar = UiKit.CreateRoundedPanel("SummaryStrip", _summaryHost,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold, 24, 2.4f);
            var srt = UiKit.AnchorTop((RectTransform)bar.transform, 2f, 1000f, 84f);

            var stats = new (string icon, string val, Color col, float x)[]
            {
                ("images/ui/icon/stat_hp.png", hp.ToString(), UiTheme.Hex(0x78CEF8), 28f),
                ("images/ui/icon/stat_atk.png", atk.ToString(), UiTheme.Hex(0xFF9874), 232f),
                ("images/ui/icon/stat_rcv.png", rcv.ToString(), UiTheme.Hex(0x78F0BC), 426f),
            };
            for (int i = 0; i < stats.Length; i++)
            {
                var ic = UiKit.CreateSpriteImage($"Ic_{i}", srt, stats[i].icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, stats[i].x, 24f, 36f, 36f);
                var v = UiKit.CreateText($"V_{i}", srt, stats[i].val, 28, stats[i].col, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)v.transform, stats[i].x + 42f, 20f, 148f, 44f);
            }

            var wxLbl = UiKit.CreateText("WxLbl", srt, "五行", 24, UiTheme.PlaqueGoldText, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)wxLbl.transform, 252f, 22f, 66f, 40f);

            string[] els = { "metal", "wood", "water", "fire", "earth" };
            for (int i = 0; i < els.Length; i++)
            {
                bool has = covered.Contains(els[i]);
                var orb = UiKit.CreateSpriteImage($"Cov_{els[i]}", srt, AssetLoader.OrbImagePath(els[i]), preserveAspect: true);
                orb.color = has ? Color.white : new Color(0.55f, 0.52f, 0.48f, 0.26f);
                UiKit.AnchorTopRight((RectTransform)orb.transform, 24f + (4 - i) * 44f, 26f, 36f, 36f);
            }
        }

        // ═══════════ 4. 候选灵宠区（无厚重盒、plate 筛选钮、5 列方格 + 零溢出顺滑滚） ═══════════

        private void RebuildCandidatePool()
        {
            StopPoolBuild();
            UiKit.ClearChildren(_poolHost);
            _poolVeils.Clear();

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;

            // 分区标题：「◆ 可选灵宠 ◆」
            var sec = UiKit.CreateText("Sec", _poolHost, "◆  可选灵宠  ◆", 24, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sec.transform, 2f, 520f, 34f);
            UiKit.AddOutline(sec, UiTheme.Hex(0x0A1B23, 0.92f), 1.8f);

            // 6 属性筛选钮（青玉翡翠选中 + 深墨青玉未选中，彻底统一风格）
            var filters = new (string key, string label)[]
            {
                ("all", "全部"), ("metal", "金"), ("wood", "木"), ("fire", "火"), ("water", "水"), ("earth", "土"),
            };
            const float chipW = 148f;
            const float chipH = 58f;
            const float chipGap = 14f;
            float totalFilterW = filters.Length * chipW + (filters.Length - 1) * chipGap;
            float startX = (PortraitViewport.DesignW - totalFilterW) * 0.5f;

            for (int i = 0; i < filters.Length; i++)
            {
                string key = filters[i].key;
                bool active = _filterElement == key;
                Color fill = active ? UiTheme.Hex(0x1E7862, 0.98f) : UiTheme.Hex(0x0F232C, 0.90f);
                Color rim = active ? UiTheme.Hex(0xF6DC88) : new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.65f);
                var pill = UiKit.CreatePill($"F_{key}", _poolHost, fill, rim, active ? 2.6f : 1.8f, raycast: true);
                var prt = UiKit.AnchorTopLeft((RectTransform)pill.transform, startX + i * (chipW + chipGap), 42f, chipW, chipH);
                var btn = pill.gameObject.AddComponent<Button>();
                btn.targetGraphic = pill;
                btn.transition = Selectable.Transition.None;
                pill.gameObject.AddComponent<PressScaleFeedback>();
                btn.onClick.AddListener(() =>
                {
                    if (_filterElement == key) return;
                    AudioManager.PlayUiTab();
                    _filterElement = key;
                    RebuildCandidatePool();
                });
                var t = UiKit.CreateText("L", prt, filters[i].label, 24,
                    active ? UiTheme.Hex(0xFFFDF6) : UiTheme.Hex(0xDCEAE6), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)t.transform);
            }

            // 5 列方格候选池（190×190 正方格，spacing 12×16，总宽 5*190 + 4*12 = 998 <= 1000）
            // 采用 O(1) 手动定位滚动容器 + 首帧 15 格直出 + 剩余每帧 10 格渐进挂载，杜绝多宠玩家进编队/切换属性筛选卡顿
            const int cols = 5;
            const float cellW = 190f;
            const float cellH = 190f;
            const float gapX = 12f;
            const float gapY = 16f;
            const float padTop = 6f;
            const float padBottom = 26f;

            var owned = pd.OwnedPetIds;
            var list = new List<PetDef>();
            for (int i = 0; i < owned.Count; i++)
            {
                var p = db.GetPet(owned[i]);
                if (p == null) continue;
                if (_filterElement != "all" && p.Element != _filterElement) continue;
                list.Add(p);
            }
            // 1:1 对齐 teamPetList.ts：仅按养成顺序（星 → 级 → 稀有度 → id），不把已上阵置顶，避免点击卡片跳位
            list.Sort((a, b) =>
            {
                int sA = pd.PetStar(a.Id), sB = pd.PetStar(b.Id);
                if (sA != sB) return sB.CompareTo(sA);
                int lA = pd.PetLevel(a.Id), lB = pd.PetLevel(b.Id);
                if (lA != lB) return lB.CompareTo(lA);
                if (a.Rarity != b.Rarity) return b.Rarity.CompareTo(a.Rarity);
                return string.CompareOrdinal(a.Id, b.Id);
            });

            int rows = list.Count > 0 ? (list.Count + cols - 1) / cols : 1;
            float contentH = list.Count > 0
                ? padTop + rows * cellH + Math.Max(0, rows - 1) * gapY + padBottom
                : 140f;
            float viewportW = PortraitViewport.DesignW - 80f;
            float gridW = cols * cellW + (cols - 1) * gapX;
            float startGridX = Mathf.Max(0f, (viewportW - gridW) * 0.5f);

            var (_, _, contentRt) = UiKit.CreateManualScrollView(
                "PoolScroll",
                _poolHost,
                left: 40f,
                bottom: 8f,
                right: 40f,
                top: 118f,
                contentHeight: contentH);

            const int firstBatch = 15;
            int syncCount = Math.Min(firstBatch, list.Count);
            for (int i = 0; i < syncCount; i++)
            {
                BuildCandidateCellAt(contentRt, list[i], i, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db);
            }

            if (syncCount < list.Count)
            {
                _poolBuildCo = StartCoroutine(BuildRemainingPoolRoutine(
                    contentRt, list, syncCount, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db));
            }
        }

        private IEnumerator BuildRemainingPoolRoutine(
            RectTransform contentRt,
            List<PetDef> list,
            int startIndex,
            int cols,
            float startGridX,
            float padTop,
            float cellW,
            float cellH,
            float gapX,
            float gapY,
            PlayerData pd,
            BalanceDatabase db)
        {
            const int perFrame = 10;
            int i = startIndex;
            while (i < list.Count)
            {
                yield return null;
                if (this == null || contentRt == null || !gameObject.activeInHierarchy) yield break;
                int end = Math.Min(i + perFrame, list.Count);
                for (; i < end; i++)
                {
                    BuildCandidateCellAt(contentRt, list[i], i, cols, startGridX, padTop, cellW, cellH, gapX, gapY, pd, db);
                }
            }
            _poolBuildCo = null;
        }

        private void BuildCandidateCellAt(
            RectTransform contentRt,
            PetDef p,
            int index,
            int cols,
            float startGridX,
            float padTop,
            float cellW,
            float cellH,
            float gapX,
            float gapY,
            PlayerData pd,
            BalanceDatabase db)
        {
            int row = index / cols;
            int col = index % cols;
            float cx = startGridX + col * (cellW + gapX);
            float cy = padTop + row * (cellH + gapY);

            bool inTeam = pd.IsInTeam(p.Id);
            int star = pd.PetStar(p.Id);
            int lv = pd.PetLevel(p.Id);
            string skin = pd.EquippedSkinOf(p.Id);

            var cell = UiKit.CreateRoundedPanel($"Cand_{p.Id}", contentRt,
                new Color(UiTheme.ObsidianCard.r, UiTheme.ObsidianCard.g, UiTheme.ObsidianCard.b, 0.92f),
                new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.62f),
                18, 2.4f, raycast: true);
            var crt = UiKit.AnchorTopLeft((RectTransform)cell.transform, cx, cy, cellW, cellH);

            var av = UiKit.CreateSpriteImage("Av", crt, AssetLoader.PetAvatarPath(p.Id, star, skin), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)av.transform, 0f, 4f, 146f, 146f);

            // 左上：属性珠 + 紧凑深色定位胶囊（对齐 teamPetList.ts）
            var orb = UiKit.CreateSpriteImage("Orb", crt, AssetLoader.OrbImagePath(p.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 8f, 8f, 32f, 32f);

            var roleBadge = UiKit.CreateRoleBadge(crt, p.Role, height: 26f, fontSize: 16);
            UiKit.AnchorTopLeft(roleBadge, 44f, 11f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            // 右上：稀有度角标
            var rb = UiKit.CreateRarityBadge(crt, p.Rarity, 32f);
            UiKit.AnchorTopRight(rb, 6f, 6f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 底部：Q 版星排（暗墨玉底启用高可见暗星槽）+ 左下 Lv
            var stars = UiKit.CreateStarRow(crt, star, 5, starSize: 20f, gap: 2f, darkBg: true);
            UiKit.AnchorBottom(stars, 28f, stars.sizeDelta.x, stars.sizeDelta.y);

            var lvTxt = UiKit.CreateText("Lv", crt, $"Lv.{lv}", 20, UiTheme.Hex(0xFFF6D6), TextAnchor.LowerLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)lvTxt.transform, 10f, 6f, 90f, 26f);
            UiKit.AddOutline(lvTxt, UiTheme.Hex(0x2D180C), 1.8f);

            // 已上阵清透翠玉框罩
            var veil = UiKit.CreateRoundedPanel("Veil", crt, new Color(0.18f, 0.72f, 0.56f, 0.24f), UiTheme.Hex(0x64ECC0), 16, 4f);
            UiKit.Stretch((RectTransform)veil.transform);
            veil.gameObject.SetActive(inTeam);
            _poolVeils[p.Id] = veil.gameObject;

            string capId = p.Id;
            UiKit.AttachScrollSafeClick(cell.gameObject, () =>
            {
                if (pd.IsInTeam(capId))
                {
                    if (!pd.RemoveFromTeam(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("至少保留 1 只灵宠"); }
                    else { AudioManager.PlayUiBack(0.75f); RefreshAfterTeamMutation(); }
                }
                else
                {
                    if (!pd.AddToTeam(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast($"最多上阵 {db.Root.Defaults.TeamSize} 只灵宠"); }
                    else { AudioManager.PlayTeamEquip(); RefreshAfterTeamMutation(); }
                }
            }, pressScale: true, playSfx: false);

            var lp = cell.gameObject.AddComponent<TeamPoolLongPress>();
            lp.PetId = capId;
            lp.OnLongPress = ShowSkillPreviewBubble;
        }

        private void RebuildCta(StageDef stage)
        {
            UiKit.ClearChildren(_ctaHost);
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            bool isTower = _ctx.Mode == "tower";
            bool isRealm = _ctx.Mode == "realm";
            int stamCost = StaminaService.StageStaminaCost(stage, isTower, isRealm, db);
            string subLine = stamCost > 0 ? $"体力 {stamCost}" : null;

            var startBtn = UiKit.CreateActionButton(
                "StartBattleBtn",
                _ctaHost,
                "开始战斗",
                subLine,
                806f,
                126f,
                "success",
                () => TryStartBattle(stage, stamCost, isTower, isRealm),
                enabled: pd.Team.Count > 0,
                fontSize: 44);
            UiKit.AnchorBottom((RectTransform)startBtn.transform, 28f + PortraitViewport.BottomSafeInsetDesign, 806f, 126f);
        }

        private void ShowSkillPreviewBubble(string petId, Vector2 screenPos)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var pet = db.GetPet(petId);
            if (pet == null) return;
            int lv = pd.PetLevel(petId);
            int star = pd.PetStar(petId);
            var skill = SkillEngine.SkillForPet(pet, star, lv, db);

            UiKit.ClearChildren(_skillBubbleLayer);
            _skillBubbleLayer.gameObject.SetActive(true);
            var close = UiKit.CreateButton("CloseBubble", _skillBubbleLayer, "", new Color(0, 0, 0, 0.25f), Color.white, 20,
                () => _skillBubbleLayer.gameObject.SetActive(false), addLabelOutline: false);
            UiKit.Stretch((RectTransform)close.transform);

            var card = UiKit.CreateRoundedPanel("SkillBubble", _skillBubbleLayer, UiTheme.Hex(0xFFF8EC, 0.98f), UiTheme.Gold, 24, 3.5f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 80f, 780f, 340f);

            var av = UiKit.CreateSpriteImage("Av", crt, AssetLoader.PetAvatarPath(pet.Id, star, pd.EquippedSkinOf(pet.Id)), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)av.transform, 28f, 28f, 108f, 108f);

            var nm = UiKit.CreateText("Nm", crt, $"{pet.Name}  Lv.{lv}  ★{star}", 32, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 152f, 28f, 440f, 42f);

            if (skill != null)
            {
                var skTitle = UiKit.CreateText("SkT", crt, $"主动技 · {skill.Name}（CD {skill.Cd}）", 26, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skTitle.transform, 152f, 76f, 580f, 36f);

                var skDesc = UiKit.CreateText("SkD", crt, skill.Desc ?? "", 24, UiTheme.TextMain, TextAnchor.UpperLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)skDesc.transform, 28f, 150f, 724f, 104f);
            }
            if (pet.LeaderSkill != null)
            {
                var lDesc = UiKit.CreateText("LD", crt, $"队长技 · {pet.LeaderSkill.Name}：{pet.LeaderSkill.Text}", 23, UiTheme.TextPositive, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorBottomLeft((RectTransform)lDesc.transform, 28f, 22f, 724f, 48f);
            }
        }

        private void TryStartBattle(StageDef stage, int stamCost, bool isTower, bool isRealm)
        {
            var pd = PlayerData.Instance;
            if (pd.Team.Count == 0) { UiKit.ShowToast("至少上阵 1 只灵宠"); return; }
            if (isTower && pd.Raw.Tower.RunEnded)
            {
                UiKit.ShowToast("本轮登塔已中断，请回通天塔重置后再挑战");
                _router.OpenTower();
                return;
            }
            if (isRealm && pd.RealmRunsLeft <= 0)
            {
                UiKit.ShowToast("今日秘境次数已用完");
                _router.OpenSecretRealm();
                return;
            }
            if (stamCost > 0 && !pd.HasStamina(stamCost))
            {
                _router.OpenOverlay(OverlayKind.Stamina, stamCost.ToString());
                return;
            }
            _ctx.StageId = stage.Id;
            _router.OpenBattle(_ctx);
        }

        private void GoBack()
        {
            if (_ctx.Mode == "tower") _router.OpenTower();
            else if (_ctx.Mode == "realm") _router.OpenSecretRealm();
            else _router.OpenHome();
        }
    }
}
