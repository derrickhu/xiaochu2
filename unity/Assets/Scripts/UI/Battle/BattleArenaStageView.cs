using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// Style A 国风仙侠局内 5v1 宽阔分散阵型对战舞台（前2后3 交错零重叠站位 + 灵宠专属普攻/大招定制特效 + 环境灵瓣氛围）。
    /// - 智能按定位排阵：近战坦克/重击位自动站前排 2 席（对角错位，零竖向重叠），远程/飞行/法系站后排 3 席（斜三点散开）
    /// - 全队 1~5 人任意编队均独立定制散点阵型，彻底杜绝重叠遮挡
    /// </summary>
    public sealed class BattleArenaStageView
    {
        private sealed class AmbientPetal
        {
            public RectTransform Rt;
            public Image Img;
            public float X750;
            public float Y750;
            public float Speed;
            public float Phase;
            public float Scale;
            public float SpinDeg;
            public bool Rising;
        }

        private sealed class EnemySquadHud
        {
            public GameObject RootGo;
            public RectTransform PlaqueRt;
            public RectTransform HpFillRt;
            public float HpInnerW;
            public Text CdText;
            public Image FocusGlowImg;
            public Image HpTrackBg;
            public GameObject TapBtnGo;
        }

        private readonly BattleController _ctrl;
        private readonly BattleLayoutMetrics _L;
        private readonly MonoBehaviour _host;

        private RectTransform _stageRootRt;
        private RectTransform _groundRingsLayerRt;
        private RectTransform _backEnclosureLayerRt;
        private RectTransform _ambientLayerRt;
        private RectTransform _actorsLayerRt;
        private RectTransform _frontEnclosureLayerRt;
        private RectTransform _squadHudLayerRt;
        private BattleStatusStageController _statusStage;
        private FxUberPlayer _fxUber;

        private readonly List<PetRigView> _petRigs = new List<PetRigView>();
        private readonly List<PetRigView> _enemyRigs = new List<PetRigView>();
        private readonly List<EnemySquadHud> _enemyMiniHuds = new List<EnemySquadHud>();
        private PetRigView _enemyRig;
        private readonly List<AmbientPetal> _petals = new List<AmbientPetal>();

        public Action<int> OnSelectEnemyTarget;

        private float _stageTime;
        private float _zoneTop750;
        private float _zoneBottom750;
        private float _yFar;
        private float _yMid;
        private float _yNear;

        public FxUberPlayer FxUber => _fxUber;
        public PetRigView EnemyRig => _enemyRig;

        public BattleArenaStageView(BattleController ctrl, BattleLayoutMetrics layout, MonoBehaviour host)
        {
            _ctrl = ctrl;
            _L = layout;
            _host = host;
        }

        public void Build(Transform parent)
        {
            _zoneTop750 = _L.SpriteZoneTop;
            _zoneBottom750 = _L.ArenaBottom;

            float stageH = Mathf.Max(260f, _zoneBottom750 - _zoneTop750);
            float floorBottom = _zoneBottom750 - 14f;
            // 配合近景 70% 大地坪背景：3 排站位从围栏下沿一路铺满至战区底沿，零大片空天！
            _yFar = _zoneTop750 + stageH * 0.36f;
            _yNear = floorBottom;
            _yMid = (_yFar + _yNear) * 0.5f;

            _stageRootRt = UiKit.CreateRect("StyleABattleArenaStage", parent);
            UiKit.Stretch(_stageRootRt);

            _groundRingsLayerRt = UiKit.CreateRect("GroundFormationRingsLayer", _stageRootRt);
            UiKit.Stretch(_groundRingsLayerRt);

            _backEnclosureLayerRt = UiKit.CreateRect("BackShieldEnclosureLayer", _stageRootRt);
            UiKit.Stretch(_backEnclosureLayerRt);

            _ambientLayerRt = UiKit.CreateRect("AmbientPetalsLayer", _stageRootRt);
            UiKit.Stretch(_ambientLayerRt);
            BattleSubCanvas.Attach(_ambientLayerRt, interactive: false);

            _actorsLayerRt = UiKit.CreateRect("SkeletalActorsLayer", _stageRootRt);
            UiKit.Stretch(_actorsLayerRt);
            BattleSubCanvas.Attach(_actorsLayerRt, interactive: false);

            _frontEnclosureLayerRt = UiKit.CreateRect("FrontShieldAndStatusLayer", _stageRootRt);
            UiKit.Stretch(_frontEnclosureLayerRt);
            BattleSubCanvas.Attach(_frontEnclosureLayerRt, interactive: false);

            _squadHudLayerRt = UiKit.CreateRect("EnemySquadHudLayer", _stageRootRt);
            UiKit.Stretch(_squadHudLayerRt);
            BattleSubCanvas.Attach(_squadHudLayerRt, interactive: true);

            _statusStage = new BattleStatusStageController(_L, _host);
            _statusStage.Build(_groundRingsLayerRt, _backEnclosureLayerRt, _frontEnclosureLayerRt, _yFar, _yMid, _yNear);

            _fxUber = new FxUberPlayer(_L, _host);
            _fxUber.Build(_stageRootRt);

            BuildAmbientPetals();
            BuildTeamPetRigs();
        }

        public void Dispose()
        {
            _statusStage?.Dispose();
            _statusStage = null;
            for (int i = 0; i < _petRigs.Count; i++) _petRigs[i]?.Dispose();
            _petRigs.Clear();
            DisposeEnemySquad();
            _petals.Clear();
        }

        private void DisposeEnemySquad()
        {
            for (int i = 0; i < _enemyRigs.Count; i++) _enemyRigs[i]?.Dispose();
            _enemyRigs.Clear();
            _enemyRig = null;
            for (int i = 0; i < _enemyMiniHuds.Count; i++)
            {
                if (_enemyMiniHuds[i]?.RootGo != null) UnityEngine.Object.Destroy(_enemyMiniHuds[i].RootGo);
                if (_enemyMiniHuds[i]?.FocusGlowImg != null) UnityEngine.Object.Destroy(_enemyMiniHuds[i].FocusGlowImg.gameObject);
                if (_enemyMiniHuds[i]?.TapBtnGo != null) UnityEngine.Object.Destroy(_enemyMiniHuds[i].TapBtnGo);
            }
            _enemyMiniHuds.Clear();
        }

        public void Update(float dt)
        {
            _stageTime += dt;
            for (int i = 0; i < _petRigs.Count; i++) _petRigs[i]?.Update(dt);
            for (int i = 0; i < _enemyRigs.Count; i++) _enemyRigs[i]?.Update(dt);
            _statusStage?.Update(dt);
            UpdateAmbientPetals(dt);

            // 多目标锁敌脚底温润金光轻柔呼吸（彻底移除怪头大圆圈！）
            for (int i = 0; i < _enemyMiniHuds.Count; i++)
            {
                var glow = _enemyMiniHuds[i]?.FocusGlowImg;
                if (glow != null && glow.gameObject.activeSelf)
                {
                    float a = 0.24f + 0.12f * (0.5f + 0.5f * Mathf.Sin(_stageTime * 3.4f));
                    glow.color = new Color(1f, 0.86f, 0.48f, a);
                }
            }
        }

        // ════════════ 左五灵宠对角棋盘「前2后3」零重叠阵型 ════════════

        private void BuildTeamPetRigs()
        {
            for (int i = 0; i < _petRigs.Count; i++) _petRigs[i]?.Dispose();
            _petRigs.Clear();
            if (_groundRingsLayerRt != null)
            {
                for (int i = _groundRingsLayerRt.childCount - 1; i >= 0; i--)
                {
                    var ch = _groundRingsLayerRt.GetChild(i);
                    if (ch.name.StartsWith("FloorRing_", StringComparison.Ordinal)
                        || ch.name.StartsWith("SkinAura_", StringComparison.Ordinal)
                        || ch.name.EndsWith("ZoneFill", StringComparison.Ordinal)
                        || ch.name.EndsWith("ZoneRim", StringComparison.Ordinal))
                    {
                        UnityEngine.Object.Destroy(ch.gameObject);
                    }
                }
            }

            var team = _ctrl.Team;
            if (team == null || team.Count == 0) return;

            int n = team.Count;

            // 不再绘制程序化巨型阵营圈（AllyZoneRim/EnemyZoneRim）或脚底硬线框圈：
            // 依靠手绘仙侠庭院透视地砖 + 角色自然接地阴影（GroundShadowOval）+ 中央对决走廊自然区分敌我！

            // 精干协调体量（比 v4 微收 ~16%，彻底拉开左友军与右敌军 400px 对决走廊！）
            float stageH = Mathf.Max(260f, _zoneBottom750 - _zoneTop750);
            float backH = Mathf.Clamp(stageH * 0.285f, 134f, 176f);
            float frontH = Mathf.Clamp(stageH * 0.312f, 146f, 192f);

            // 前排 2 席严格垂直对齐在 x=224！后排 3 席整齐落在左翼 x=92/68/94！
            float yFrontTop = _yFar + (_yMid - _yFar) * 0.42f;
            float yFrontBot = _yMid + (_yNear - _yMid) * 0.62f;
            Vector2[] slots5 =
            {
                new Vector2(224f, yFrontTop), // Front-Upper (先锋1，严格对齐 x=224)
                new Vector2(224f, yFrontBot), // Front-Lower (先锋2，严格对齐 x=224)
                new Vector2(92f,  _yFar),     // Back-Top (飞行/远程1)
                new Vector2(68f,  _yMid + 4f),// Back-Mid (弓手/中军)
                new Vector2(94f,  _yNear),    // Back-Bot (法系/灵动)
            };
            float[] heights5 = { frontH, frontH, backH, backH, backH + 4f };

            // 智能分席：近战/金/土优先分入前排 2 席，飞行/水/木/火优先分入后排 3 席
            var frontIndices = new List<int>();
            var backIndices = new List<int>();
            for (int i = 0; i < n; i++)
            {
                if (IsFrontVanguard(team[i].Def)) frontIndices.Add(i);
                else backIndices.Add(i);
            }

            int maxFront = n <= 2 ? 1 : 2;
            while (frontIndices.Count > maxFront)
            {
                int moved = frontIndices[frontIndices.Count - 1];
                frontIndices.RemoveAt(frontIndices.Count - 1);
                backIndices.Insert(0, moved);
            }
            while (frontIndices.Count < maxFront && backIndices.Count > 0)
            {
                int moved = backIndices[0];
                backIndices.RemoveAt(0);
                frontIndices.Add(moved);
            }

            // 按队伍下标索引构建对应站位与高度（保持 _petRigs[petIndex] 严格一一对应）
            var assignedPos = new Vector2[n];
            var assignedH = new float[n];

            // 前排分配
            for (int fi = 0; fi < frontIndices.Count; fi++)
            {
                int petIdx = frontIndices[fi];
                if (frontIndices.Count == 1)
                {
                    assignedPos[petIdx] = new Vector2(288f, _yMid + 18f);
                    assignedH[petIdx] = 148f;
                }
                else
                {
                    assignedPos[petIdx] = slots5[fi];
                    assignedH[petIdx] = heights5[fi];
                }
            }
            // 后排分配
            int[] backSlotOrder = backIndices.Count == 1 ? new[] { 3 }
                : (backIndices.Count == 2 ? new[] { 2, 4 } : new[] { 2, 3, 4 });
            for (int bi = 0; bi < backIndices.Count; bi++)
            {
                int petIdx = backIndices[bi];
                int sIdx = backSlotOrder[Mathf.Min(bi, backSlotOrder.Length - 1)];
                assignedPos[petIdx] = slots5[sIdx];
                assignedH[petIdx] = heights5[sIdx];
            }

            var skinHaloSp = UiSprites.SoftGoldHalo();
            var pd = PlayerData.Instance;
            for (int i = 0; i < n; i++)
            {
                var p = team[i];
                Vector2 pos = assignedPos[i];
                float h750 = assignedH[i];
                string effSkinId = pd.EffectiveSkinOf(p.Def.Id);
                var effSkin = !string.IsNullOrEmpty(effSkinId) ? BalanceDatabase.Instance.GetSkin(effSkinId) : null;

                // 仅穿戴/试穿限定皮肤时在脚底叠加极柔和扁平流光晕（无任何生硬线框圆环），常规灵宠仅保留自然接地投影！
                if (effSkin != null && _groundRingsLayerRt != null && skinHaloSp != null)
                {
                    var sm = ShopLiveOpsService.ResolveSkinMeta(effSkin);
                    Color auraCol = sm.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0xFF7048)
                        : (sm.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x88E2FF)
                        : (sm.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x6EF2CC) : UiTheme.Hex(0xFFDC68)));
                    var auraImg = UiKit.CreateImage($"SkinAura_{i}", _groundRingsLayerRt,
                        new Color(auraCol.r, auraCol.g, auraCol.b, 0.26f));
                    auraImg.sprite = skinHaloSp;
                    _L.SetCenter((RectTransform)auraImg.transform, pos.x, pos.y + 1f, h750 * 0.72f, h750 * 0.14f);
                }

                var rig = new PetRigView(_L, _host, phaseOffset: i * 1.18f);
                rig.BuildPet(_actorsLayerRt, p.Def.Id, p.Def.Element, pos.x, pos.y, h750, effSkinId);
                _petRigs.Add(rig);
            }

            SortActorsByDepth();
            _statusStage?.BindTeam(_petRigs, _ctrl.Team);
        }

        private static bool IsFrontVanguard(PetDef def)
        {
            if (def == null) return false;
            if (PetRigCatalog.TryGetPetRig(def.Id, out var spec))
            {
                return spec.Archetype == PetRigArchetype.MeleeCharge || spec.Archetype == PetRigArchetype.EarthTwinSlam;
            }
            return string.Equals(def.Element, "metal", StringComparison.OrdinalIgnoreCase)
                || string.Equals(def.Element, "earth", StringComparison.OrdinalIgnoreCase);
        }

        public void RefreshEnemyRig(bool switchWave)
        {
            if (_actorsLayerRt == null || _ctrl.Enemy == null) return;
            DisposeEnemySquad();

            float stageH = Mathf.Max(260f, _zoneBottom750 - _zoneTop750);
            var enemies = _ctrl.Enemies;
            if (enemies == null || enemies.Count <= 1)
            {
                var def = _ctrl.Enemy.Def;
                string tier = BattleLayoutMetrics.EnemyTierOf(def);
                bool isBoss = tier == "boss" || tier == "miniBoss" || _ctrl.Stage.IsBoss;
                float groundY = _yMid + 34f;
                float ratio = tier == "boss" ? 0.55f : (tier == "miniBoss" ? 0.51f : (tier == "elite" ? 0.48f : 0.44f));
                float enemyH = Mathf.Clamp(stageH * ratio, 232f, 340f);

                _L.EnemyCenterX = 618f;
                _L.EnemyCenterY = groundY - enemyH * 0.48f;

                var rig = new PetRigView(_L, _host, phaseOffset: 0.8f);
                rig.BuildEnemy(_actorsLayerRt, def.Id, def.Image, isBoss, def.Element, _L.EnemyCenterX, groundY, enemyH);
                if (!switchWave) rig.SetAlpha(1f);
                _enemyRigs.Add(rig);
                _enemyRig = rig;

                SortActorsByDepth();
                _statusStage?.BindEnemyAnchor(_enemyRig);
                return;
            }

            // 多目标战术波次（2~3 怪错峰站位：零重叠 + 脚底独立血条/倒计时 + 旋转鎏金锁敌准星 + 点击任意怪切换锁敌！）
            int count = enemies.Count;
            Vector2[] squadGrounds = count == 2
                ? new[]
                {
                    new Vector2(540f, _yMid + 42f),
                    new Vector2(662f, _yFar + 30f),
                }
                : new[]
                {
                    new Vector2(526f, _yMid + 22f),
                    new Vector2(662f, _yFar + 26f),
                    new Vector2(664f, _yNear - 32f),
                };
            float[] squadHeights = count == 2
                ? new[]
                {
                    Mathf.Clamp(stageH * 0.42f, 174f, 224f),
                    Mathf.Clamp(stageH * 0.34f, 142f, 182f),
                }
                : new[]
                {
                    Mathf.Clamp(stageH * 0.39f, 162f, 206f),
                    Mathf.Clamp(stageH * 0.31f, 134f, 168f),
                    Mathf.Clamp(stageH * 0.31f, 134f, 170f),
                };

            for (int i = 0; i < count; i++)
            {
                var unit = enemies[i];
                Vector2 gPos = squadGrounds[Mathf.Min(i, squadGrounds.Length - 1)];
                float eh = squadHeights[Mathf.Min(i, squadHeights.Length - 1)];
                var rig = new PetRigView(_L, _host, phaseOffset: 0.65f + i * 0.9f);
                rig.BuildEnemy(_actorsLayerRt, unit.Def.Id, unit.Def.Image, isBoss: false, unit.Def.Element, gPos.x, gPos.y, eh);
                if (!switchWave) rig.SetAlpha(unit.Hp > 0 ? 1f : 0f);
                _enemyRigs.Add(rig);

                if (_squadHudLayerRt != null)
                {
                    _enemyMiniHuds.Add(BuildEnemyMiniHud(i, unit, gPos, eh));
                }
            }

            // 彻底废弃叠加在怪物头顶/身上的旋转圆圈锁敌贴图！改用脚底柔和扁平暖金地面微光区分主攻目标，怪物立绘 100% 纯净无遮挡。
            SortActorsByDepth();
            SyncEnemySquadState(punchReticle: false);
        }

        private EnemySquadHud BuildEnemyMiniHud(int idx, EnemyUnit unit, Vector2 ground750, float enemyH750)
        {
            // 1. 透明点击锁敌热区覆盖该怪全身（玩家随时点击场上任意怪切换单体集火目标！）
            var tapImg = UiKit.CreateImage($"EnemyTap_{idx}", _squadHudLayerRt, new Color(0f, 0f, 0f, 0f), raycast: true);
            var tapRt = (RectTransform)tapImg.transform;
            _L.SetCenter(tapRt, ground750.x, ground750.y - enemyH750 * 0.46f, 134f, enemyH750 * 0.94f);
            var tapBtn = tapImg.gameObject.AddComponent<Button>();
            tapBtn.transition = Selectable.Transition.None;
            tapImg.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
            int captured = idx;
            tapBtn.onClick.AddListener(() => OnSelectEnemyTarget?.Invoke(captured));

            // 2. 脚底柔和扁平锁定地光（紧贴地面投影，绝不浮在怪头挡脸，仅当前锁定目标亮起）
            Image focusGlow = null;
            if (_groundRingsLayerRt != null)
            {
                focusGlow = UiKit.CreateImage($"EnemyFocusGlow_{idx}", _groundRingsLayerRt, new Color(1f, 0.86f, 0.48f, 0.30f));
                focusGlow.sprite = UiSprites.SoftGoldHalo();
                _L.SetCenter((RectTransform)focusGlow.transform, ground750.x, ground750.y + 2f, enemyH750 * 0.84f, enemyH750 * 0.16f);
                focusGlow.gameObject.SetActive(false);
            }

            // 3. 极简两行式无碰撞脚底 HUD（上行：敌属性珠 + 纤细晶红血条；下行：独立无框描边倒计时，彻底根治「急·1回/2回」撞压血条！）
            float plaqueY = Mathf.Clamp(ground750.y + 12f, _zoneTop750 + 48f, _zoneBottom750 - 24f);
            float plaqueX = Mathf.Clamp(ground750.x, 456f, BattleLayoutMetrics.LogicW - 76f);
            var prt = UiKit.CreateRect($"EnemyMiniHud_{idx}", _squadHudLayerRt);
            _L.SetCenter(prt, plaqueX, plaqueY, 124f, 44f);

            // 上行左：该怪自身属性珠（22×22），多怪波次一眼辨明每只怪的五行属性！
            float orbSzPx = _L.Px(22f);
            float hpW750 = 80f;
            float hpWpx = _L.Px(hpW750);
            float rowGapPx = _L.Px(5f);
            float rowTotalPx = orbSzPx + rowGapPx + hpWpx;
            float rowLeftX = -rowTotalPx * 0.5f;
            float topRowY = _L.Px(10f);

            var elOrb = UiKit.CreateSpriteImage("MiniElOrb", prt, AssetLoader.OrbImagePath(unit.Def.Element), preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)elOrb.transform, rowLeftX + orbSzPx * 0.5f, topRowY, orbSzPx, orbSzPx);

            // 上行右：纤细晶红血条（80×10），零文字侵入！
            var hpBg = UiKit.CreateRoundedPanel("HpBg", prt, UiTheme.Hex(0x160C0E, 0.88f), UiTheme.Hex(0x8A6A46, 0.78f), 4, 1.2f);
            var hpBgRt = UiKit.AnchorCenter((RectTransform)hpBg.transform, rowLeftX + orbSzPx + rowGapPx + hpWpx * 0.5f, topRowY, hpWpx, _L.Px(10f));
            var hpFill = UiKit.CreateImage("HpFill", hpBgRt, UiTheme.Hex(0xE84C42));
            var hpFillRt = (RectTransform)hpFill.transform;
            hpFillRt.anchorMin = new Vector2(0f, 0f);
            hpFillRt.anchorMax = new Vector2(0f, 1f);
            hpFillRt.pivot = new Vector2(0f, 0.5f);
            hpFillRt.anchoredPosition = Vector2.zero;
            hpFillRt.sizeDelta = new Vector2(hpWpx, 0f);

            // 下行居中：完全独立于血条之外的无框描边倒计时（与血条零重叠、零裁切！）
            var cdTxt = UiKit.CreateText("CdTxt", prt, FormatEnemyMiniCd(unit), _L.FontPx(21f),
                EnemyMiniCdColor(unit), TextAnchor.MiddleCenter, bold: true);
            cdTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorCenter((RectTransform)cdTxt.transform, 0f, -_L.Px(11f), _L.Px(116f), _L.Px(24f));
            UiKit.AddOutline(cdTxt, UiTheme.Hex(0x091016), 2.0f);
            UiKit.AddShadow(cdTxt, new Color(0f, 0f, 0f, 0.72f), 0f, -1.6f);

            return new EnemySquadHud
            {
                RootGo = prt.gameObject,
                PlaqueRt = prt,
                HpFillRt = hpFillRt,
                HpInnerW = hpWpx,
                CdText = cdTxt,
                FocusGlowImg = focusGlow,
                HpTrackBg = hpBg,
                TapBtnGo = tapImg.gameObject,
            };
        }

        /// <summary>同步多目标阵列全部敌怪的纤细血条、倒计时预警、阵亡淡出以及脚底柔和金光锁定提示！</summary>
        public void SyncEnemySquadState(bool punchReticle = true)
        {
            var enemies = _ctrl.Enemies;
            if (enemies == null || enemies.Count == 0 || _enemyRigs.Count == 0) return;

            int tgtIdx = Mathf.Clamp(_ctrl.TargetEnemyIndex, 0, _enemyRigs.Count - 1);
            _enemyRig = _enemyRigs[tgtIdx];
            if (_enemyRig != null)
            {
                _L.EnemyCenterX = _enemyRig.CenterWorld750.x;
                _L.EnemyCenterY = _enemyRig.CenterWorld750.y;
                _statusStage?.BindEnemyAnchor(_enemyRig);
            }

            for (int i = 0; i < enemies.Count && i < _enemyRigs.Count; i++)
            {
                var u = enemies[i];
                bool alive = u.Hp > 0;
                if (!alive) _enemyRigs[i]?.SetAlpha(0f);

                if (i < _enemyMiniHuds.Count && _enemyMiniHuds[i] != null)
                {
                    var hud = _enemyMiniHuds[i];
                    if (hud.RootGo != null) hud.RootGo.SetActive(alive);
                    if (hud.TapBtnGo != null) hud.TapBtnGo.SetActive(alive);
                    bool isLocked = alive && i == tgtIdx && enemies.Count > 1;
                    if (hud.FocusGlowImg != null) hud.FocusGlowImg.gameObject.SetActive(isLocked);
                    if (alive)
                    {
                        float ratio = u.MaxHp > 0 ? Mathf.Clamp01((float)u.Hp / u.MaxHp) : 0f;
                        if (hud.HpFillRt != null) hud.HpFillRt.sizeDelta = new Vector2(hud.HpInnerW * ratio, 0f);
                        if (hud.CdText != null)
                        {
                            hud.CdText.text = FormatEnemyMiniCd(u);
                            hud.CdText.color = EnemyMiniCdColor(u);
                        }
                        if (hud.HpTrackBg != null)
                        {
                            bool isHealer = u.RoleTag == "愈灵";
                            Color rim = isLocked ? UiTheme.Hex(0xFFE47A, 0.98f)
                                : (isHealer ? UiTheme.Hex(0x64E8A8, 0.85f) : UiTheme.Hex(0x8A6A46, 0.72f));
                            hud.HpTrackBg.sprite = UiSprites.RoundedPanel(
                                UiTheme.Hex(0x160C0E, 0.88f), rim, 4, isLocked ? 1.8f : 1.1f);
                        }
                    }
                }
            }
        }

        private void SortActorsByDepth()
        {
            var list = new List<PetRigView>(_petRigs.Count + _enemyRigs.Count);
            for (int i = 0; i < _petRigs.Count; i++)
            {
                if (_petRigs[i]?.ContainerRt != null) list.Add(_petRigs[i]);
            }
            for (int i = 0; i < _enemyRigs.Count; i++)
            {
                if (_enemyRigs[i]?.ContainerRt != null) list.Add(_enemyRigs[i]);
            }
            list.Sort((a, b) => a.BasePos750.y.CompareTo(b.BasePos750.y));
            for (int i = 0; i < list.Count; i++)
            {
                list[i].ContainerRt.SetSiblingIndex(i);
            }
        }

        public Vector2 GetEnemyImpactPos750(int enemyIndex)
        {
            if (enemyIndex >= 0 && enemyIndex < _enemyRigs.Count && _enemyRigs[enemyIndex] != null)
                return _enemyRigs[enemyIndex].CenterWorld750;
            return GetEnemyImpactPos750();
        }

        public void TriggerEnemyHitAt(int enemyIndex, string element, bool strong, BattleFxController fx = null)
        {
            if (enemyIndex < 0 || enemyIndex >= _enemyRigs.Count || _enemyRigs[enemyIndex] == null)
            {
                TriggerEnemyHit(element, strong, fx);
                return;
            }
            var rig = _enemyRigs[enemyIndex];
            Color flashCol = Color.Lerp(BattleLayoutMetrics.FxElementColor(element), Color.white, 0.32f);
            rig.TriggerHitRecoil(flashCol, strong ? 0.34f : 0.24f, intensity: strong ? 1.24f : 0.96f, hitStopSec: strong ? 0.036f : 0.016f);
            if (fx != null) _fxUber?.PlayOnBodyHitFeedback(rig.CenterWorld750, element, strong, fx);
        }

        /// <summary>多目标波次中单个敌怪被主动技能击杀时，在原站位爆发击破光效并立即退场，避免玩家误以为原怪回血复活。</summary>
        public void PlaySquadEnemyKilledFx(int enemyIndex, BattleFxController fx)
        {
            if (enemyIndex < 0 || enemyIndex >= _enemyRigs.Count) return;
            var rig = _enemyRigs[enemyIndex];
            if (rig != null)
            {
                Vector2 p = rig.CenterWorld750;
                fx?.Burst(p.x, p.y, Color.white, count: 10, speed: 460f, size: 17f, life: 0.42f);
                fx?.Burst(p.x, p.y, UiTheme.Hex(0xFFD86B), count: 8, speed: 340f, size: 14f, life: 0.38f);
                rig.SetAlpha(0f);
            }
            if (enemyIndex < _enemyMiniHuds.Count && _enemyMiniHuds[enemyIndex] != null)
            {
                var hud = _enemyMiniHuds[enemyIndex];
                if (hud.RootGo != null) hud.RootGo.SetActive(false);
                if (hud.TapBtnGo != null) hud.TapBtnGo.SetActive(false);
                if (hud.FocusGlowImg != null) hud.FocusGlowImg.gameObject.SetActive(false);
            }
        }

        private static string FormatEnemyMiniCd(EnemyUnit u)
        {
            if (u == null) return "";
            if (u.RoleTag == "愈灵") return $"愈·{u.AttackCountdown}回";
            if (u.RoleTag == "急袭" && u.AttackCountdown <= 1) return $"急·{u.AttackCountdown}回";
            return $"{u.AttackCountdown}回";
        }

        private static Color EnemyMiniCdColor(EnemyUnit u)
        {
            if (u == null) return UiTheme.Hex(0xFFEAA0);
            if (u.RoleTag == "愈灵") return u.AttackCountdown <= 1 ? UiTheme.Hex(0x98FF86) : UiTheme.Hex(0x70F0B8);
            return u.AttackCountdown <= 1 ? UiTheme.Hex(0xFF7A52) : UiTheme.Hex(0xFFEAA0);
        }

        public IEnumerator PlayFlankerHealRoutine(int enemyIndex, int healedAmount, BattleFxController fx)
        {
            Vector2 casterPos = GetEnemyImpactPos750(enemyIndex);
            AudioManager.PlayHeal();
            if (fx != null)
            {
                fx.Burst(casterPos.x, casterPos.y, UiTheme.Hex(0x6AF2B4), 14, 240f, 15f, 0.45f, -90f, true);
                fx.SpawnFloat(healedAmount > 0 ? $"灵愈守护 +{healedAmount}" : "灵愈守护", casterPos.x, casterPos.y - 54f, UiTheme.Hex(0x8CF8B8), 1.18f);
                for (int i = 0; i < _ctrl.Enemies.Count; i++)
                {
                    if (_ctrl.Enemies[i].Hp <= 0 || i == enemyIndex) continue;
                    Vector2 ep = GetEnemyImpactPos750(i);
                    fx.Burst(ep.x, ep.y, UiTheme.Hex(0x6AF2B4), 8, 170f, 12f, 0.36f, -80f, true);
                }
            }
            SyncEnemySquadState(punchReticle: false);
            yield return new WaitForSeconds(0.32f);
        }

        public IEnumerator PlayFlankerAttackRoutine(int enemyIndex, string element, Action onStrikePeak, bool hitShield = false)
        {
            if (enemyIndex < 0 || enemyIndex >= _enemyRigs.Count || _enemyRigs[enemyIndex] == null)
            {
                onStrikePeak?.Invoke();
                yield break;
            }
            var rig = _enemyRigs[enemyIndex];
            Vector2 targetCenter = hitShield ? GetTeamShieldImpactPos750() : new Vector2(205f, _yMid);
            Vector2 targetGround = hitShield ? new Vector2(targetCenter.x, _yMid + 46f) : new Vector2(215f, _yMid + 46f);
            yield return rig.PlayAttackRoutine(targetCenter, heavy: false, () =>
            {
                _fxUber?.PlayBossSlamWave(rig.CenterWorld750, targetCenter, targetGround, element, heavy: false, hitShield: hitShield);
                onStrikePeak?.Invoke();
            });
        }

        // ════════════ 战斗联动接口（消珠导流 / 定制普攻 / 定制大招 / 治疗莲阵 / 灵盾光罩） ════════════

        public Vector2 GetPetLaunchPos750(int petIndex, Vector2 fallbackSlotPos750)
        {
            if (petIndex >= 0 && petIndex < _petRigs.Count && _petRigs[petIndex] != null)
                return _petRigs[petIndex].CenterWorld750;
            return new Vector2(fallbackSlotPos750.x, fallbackSlotPos750.y - 60f);
        }

        /// <summary>主动技触发瞬间让舞台上对应的活体灵宠本体原地跃起并亮起属性蓄力光环，与下方卡槽形成空间联动！</summary>
        public void TriggerPetSkillCastPose(int petIndex, string element)
        {
            if (petIndex < 0 || petIndex >= _petRigs.Count || _petRigs[petIndex] == null) return;
            var rig = _petRigs[petIndex];
            rig.TriggerChargeHop();
            _fxUber?.PlayCastChargeHalo(rig.CenterWorld750, rig.Archetype, element);
        }

        /// <summary>电影大招推镜：仅推近舞台战斗实体层，保持顶部关名牌匾与底部棋盘 100% 稳固零裁切！</summary>
        public void SetCinemaZoom(float zoom)
        {
            if (_stageRootRt == null) return;
            float z = Mathf.Clamp(zoom, 1.0f, 1.12f);
            _stageRootRt.localScale = new Vector3(z, z, 1f);
        }

        public Vector2 GetEnemyImpactPos750()
        {
            if (_enemyRig != null) return _enemyRig.CenterWorld750;
            return new Vector2(_L.EnemyCenterX, _L.EnemyCenterY);
        }

        public Vector2 GetEnemyGroundPos750()
        {
            if (_enemyRig != null) return _enemyRig.BasePos750;
            return new Vector2(_L.EnemyCenterX, _yMid + 48f);
        }

        public void OnBoardGroupCleared(Vector2 boardPos750, string orbElement, Vector2? heartBarTarget750 = null)
        {
            if (_ctrl.Team == null || _fxUber == null) return;
            // 心珠消除：治疗灵光直飞英雄血条增长端，不再飞向宠物区！
            if (orbElement == "heart")
            {
                Vector2 barPos = heartBarTarget750 ?? new Vector2(BattleLayoutMetrics.LogicW * 0.5f, _L.HeroBarY + _L.HeroHpBarHeightVal * 0.5f);
                _fxUber.PlayHealConduitToBar(boardPos750, barPos, null);
                return;
            }
            for (int i = 0; i < _ctrl.Team.Count && i < _petRigs.Count; i++)
            {
                var teamPet = _ctrl.Team[i];
                bool matchMain = string.Equals(teamPet.Def.Element, orbElement, StringComparison.OrdinalIgnoreCase);
                bool matchSub = !string.IsNullOrEmpty(teamPet.SubElement) &&
                    string.Equals(teamPet.SubElement, orbElement, StringComparison.OrdinalIgnoreCase);
                if (!matchMain && !matchSub) continue;
                int idx = i;
                _fxUber.PlayEnergyConduit(boardPos750, _petRigs[idx].CenterWorld750, orbElement, () =>
                {
                    if (idx < _petRigs.Count) _petRigs[idx]?.TriggerChargeHop();
                });
            }
        }

        /// <summary>执行宠物专属骨骼普攻 + 五行×定位顶级差异化普攻特效（火龙息/赤炎爪柱/极寒冰矛/冰爪冰锥/雷霆剑气/雷枪/翠箭风刃/荆棘藤/岩浪岩柱，副属性真实切系，全局响应 animSpeed）。</summary>
        public IEnumerator PlayPetNormalAttackRoutine(
            int petIndex, string element, bool isCrit, BattleFxController fx, Action onImpact,
            string petRole = null, bool isSubElement = false, float animSpeed = 1f)
        {
            Vector2 targetCenter = GetEnemyImpactPos750();
            Vector2 targetGround = GetEnemyGroundPos750();
            if (petIndex < 0 || petIndex >= _petRigs.Count || _petRigs[petIndex] == null)
            {
                onImpact?.Invoke();
                yield break;
            }

            var rig = _petRigs[petIndex];
            bool vfxDone = false;
            bool impactCalled = false;

            // Layer 1：蓄力起手瞬间在灵宠武器/身周亮起元素光环，预告出招方向！
            _fxUber?.PlayCastChargeHalo(rig.CenterWorld750, rig.Archetype, element);

            _host.StartCoroutine(rig.PlayAttackRoutine(targetCenter, heavy: isCrit, () =>
            {
                if (_fxUber != null)
                {
                    _host.StartCoroutine(RunTracked(
                        _fxUber.PlaySignatureNormalRoutine(rig.Archetype, element, rig.CenterWorld750, GetEnemyImpactPos750(), GetEnemyGroundPos750(), isCrit, fx,
                        () =>
                        {
                            if (!impactCalled) { impactCalled = true; onImpact?.Invoke(); }
                        },
                        (hitPos, heavyPulse) => TriggerEnemyMiniHit(element, hitPos, heavyPulse, fx),
                        petRole: petRole,
                        isSubElement: isSubElement,
                        animSpeed: animSpeed),
                        () => vfxDone = true));
                }
                else
                {
                    if (!impactCalled) { impactCalled = true; onImpact?.Invoke(); }
                    vfxDone = true;
                }
            }, animSpeed: animSpeed));

            float guard = 0f;
            float maxGuard = CombatCadenceMath.ScaleDur(1.35f, animSpeed, 0.55f);
            while (!vfxDone && guard < maxGuard)
            {
                guard += Time.deltaTime;
                yield return null;
            }
            if (!impactCalled) onImpact?.Invoke();
        }

        /// <summary>执行宠物专属大招演出（八卦法阵 + 专属骨骼爆发 + 顶级全屏/多段定制大招特效）。</summary>
        public IEnumerator PlayPetUltimateSkillRoutine(int petIndex, string element, BattleFxController fx, Action onImpact)
        {
            Vector2 targetCenter = GetEnemyImpactPos750();
            Vector2 targetGround = GetEnemyGroundPos750();
            if (petIndex < 0 || petIndex >= _petRigs.Count || _petRigs[petIndex] == null)
            {
                onImpact?.Invoke();
                yield break;
            }

            var rig = _petRigs[petIndex];
            bool vfxDone = false;
            bool impactCalled = false;

            _fxUber?.PlayCastChargeHalo(rig.CenterWorld750, rig.Archetype, element);

            _host.StartCoroutine(rig.PlayAttackRoutine(targetCenter, heavy: true, () =>
            {
                if (_fxUber != null)
                {
                    _host.StartCoroutine(RunTracked(
                        _fxUber.PlaySignatureUltimateRoutine(rig.Archetype, element, rig.CenterWorld750, rig.BasePos750, GetEnemyImpactPos750(), GetEnemyGroundPos750(), fx,
                        () =>
                        {
                            if (!impactCalled) { impactCalled = true; onImpact?.Invoke(); }
                        },
                        (hitPos, heavyPulse) => TriggerEnemyMiniHit(element, hitPos, heavyPulse, fx)),
                        () => vfxDone = true));
                }
                else
                {
                    if (!impactCalled) { impactCalled = true; onImpact?.Invoke(); }
                    vfxDone = true;
                }
            }));

            float guard = 0f;
            while (!vfxDone && guard < 2.40f)
            {
                guard += Time.deltaTime;
                yield return null;
            }
            if (!impactCalled) onImpact?.Invoke();
        }

        /// <summary>
        /// 按 SkillVfxPlan 执行精确 N 段同步多段大招或双段重力+元素爆发：
        /// 每段独立发射对应手绘攻击特效并在命中当帧同步触发 onStrikeLanded（受击后仰 + 音效 + 飘字），零脱节、零次数错配！
        /// </summary>
        public IEnumerator PlayPetSkillPlanRoutine(
            int petIndex,
            SkillVfxPlan plan,
            BattleFxController fx,
            Action<SkillVfxStrikeStep> onStrikeLanded)
        {
            if (plan == null || plan.Steps == null || plan.Steps.Count == 0) yield break;

            if (petIndex < 0 || petIndex >= _petRigs.Count || _petRigs[petIndex] == null || _fxUber == null)
            {
                for (int i = 0; i < plan.Steps.Count; i++)
                {
                    onStrikeLanded?.Invoke(plan.Steps[i]);
                    if (!plan.Steps[i].IsFinalFinisher) yield return new WaitForSeconds(0.14f);
                }
                yield break;
            }

            var rig = _petRigs[petIndex];
            Vector2 targetCenter = GetEnemyImpactPos750();
            Vector2 targetGround = GetEnemyGroundPos750();
            bool vfxDone = false;
            var firedMask = new bool[plan.Steps.Count];

            _fxUber.PlayCastChargeHalo(rig.CenterWorld750, rig.Archetype, plan.PrimaryElement);

            _host.StartCoroutine(rig.PlayAttackRoutine(targetCenter, heavy: true, () =>
            {
                _host.StartCoroutine(RunTracked(
                    _fxUber.PlaySynchronizedSkillPlanRoutine(
                        plan,
                        rig.CenterWorld750,
                        rig.BasePos750,
                        GetEnemyImpactPos750(),
                        GetEnemyGroundPos750(),
                        fx,
                        onStrikeLaunch: strikeIdx =>
                        {
                            if (strikeIdx > 0) rig.TriggerMultiStrikeSnap(plan.PrimaryElement);
                        },
                        onStrikeLanded: step =>
                        {
                            if (step.StrikeIndex >= 0 && step.StrikeIndex < firedMask.Length && !firedMask[step.StrikeIndex])
                            {
                                firedMask[step.StrikeIndex] = true;
                                onStrikeLanded?.Invoke(step);
                            }
                        },
                        onGravitySquash: () =>
                        {
                            _host.StartCoroutine(PlayEnemySquashRoutine());
                        }),
                    () => vfxDone = true));
            }));

            float guard = 0f;
            float maxWait = plan.Steps.Count * 0.72f + 2.20f;
            while (!vfxDone && guard < maxWait)
            {
                guard += Time.deltaTime;
                yield return null;
            }

            // 兜底保证每一段伤害回调必然执行（防极端切后台丢帧）
            for (int i = 0; i < plan.Steps.Count; i++)
            {
                if (!firedMask[i])
                {
                    firedMask[i] = true;
                    onStrikeLanded?.Invoke(plan.Steps[i]);
                }
            }
        }

        private static IEnumerator RunTracked(IEnumerator inner, Action onComplete)
        {
            yield return inner;
            onComplete?.Invoke();
        }

        public void SyncStatuses(BattleStatusStore statuses, EnemyUnit enemy, int heroMaxHp) =>
            _statusStage?.SyncStatuses(statuses, enemy, heroMaxHp);

        public Vector2 GetTeamShieldImpactPos750() =>
            _statusStage != null ? _statusStage.TeamShieldImpactPos750 : new Vector2(302f, _yMid - 28f);

        public void PlayShieldTeamFx()
        {
            _statusStage?.PlayShieldCastFx();
        }

        public void TriggerTeamShieldHit(int absorbed, bool broken, BattleFxController fx)
        {
            _statusStage?.TriggerTeamShieldHit(absorbed, broken, fx);
        }

        public void TriggerEnemyIntimidateExpression()
        {
            _statusStage?.TriggerEnemyIntimidateExpression();
        }

        public void PlayTeamBuffCastFx(string statusKind, string element, BattleFxController fx)
        {
            _statusStage?.PlayTeamBuffCastFx(statusKind, element, fx);
        }

        public void PlayTeamHasteBurst(BattleFxController fx)
        {
            _statusStage?.PlayTeamHasteBurst(fx);
        }

        public void PlayTeamCleanseBurst(BattleFxController fx)
        {
            _statusStage?.PlayTeamCleanseBurst(fx);
        }

        public void TriggerEnemyHit(string element, bool strong, BattleFxController fx = null, int impactTier = -1)
        {
            if (_enemyRig == null) return;
            int tier = impactTier >= 0 ? Mathf.Clamp(impactTier, 0, 3) : (strong ? 2 : 1);
            Color flashCol = tier == 0
                ? UiTheme.Hex(0x98B4CC)
                : Color.Lerp(BattleLayoutMetrics.FxElementColor(element), Color.white, tier >= 3 ? 0.55f : 0.34f);
            float dur = tier == 0 ? 0.18f : (tier == 1 ? 0.25f : (tier == 2 ? 0.34f : 0.40f));
            float intensity = tier == 0 ? 0.65f : (tier == 1 ? 1.00f : (tier == 2 ? 1.28f : 1.48f));
            float hitStop = tier == 0 ? 0.0f : (tier == 1 ? 0.020f : (tier == 2 ? 0.036f : 0.052f));
            _enemyRig.TriggerHitRecoil(flashCol, dur, intensity: intensity, hitStopSec: hitStop);
            if (fx != null) _fxUber?.PlayOnBodyHitFeedback(GetEnemyImpactPos750(), element, tier >= 2, fx);
        }

        public void TriggerEnemyMiniHit(string element, Vector2 hitPos750, bool heavyPulse, BattleFxController fx = null)
        {
            if (_enemyRig == null) return;
            Color flashCol = Color.Lerp(BattleLayoutMetrics.FxElementColor(element), Color.white, 0.42f);
            _enemyRig.TriggerHitRecoil(flashCol, heavyPulse ? 0.24f : 0.18f, intensity: heavyPulse ? 0.92f : 0.65f, hitStopSec: heavyPulse ? 0.022f : 0f);
            AudioManager.PlayPetDmgHit(heavyPulse);
            if (fx != null && heavyPulse) fx.ShakeLight();
        }

        public void TriggerEnemyDotTint(Color tint) => _enemyRig?.TriggerDotTint(tint, 0.28f);

        public void TriggerPetsHitRecoil(bool heavy)
        {
            Color col = UiTheme.Hex(0xFF9E8A);
            for (int i = 0; i < _petRigs.Count; i++)
                _petRigs[i]?.TriggerHitRecoil(col, heavy ? 0.28f : 0.20f);
        }

        public void TriggerPetsVictoryHop()
        {
            for (int i = 0; i < _petRigs.Count; i++)
                _petRigs[i]?.TriggerChargeHop();
        }

        public IEnumerator PlayEnemyAttackRoutine(bool heavy, Action onStrikePeak, bool hitShield = false)
        {
            if (_enemyRig == null)
            {
                onStrikePeak?.Invoke();
                yield break;
            }
            // 若我方护盾生效，怪物攻击与震荡波直接打在护盾右侧迎敌外壁上！
            Vector2 targetCenter = hitShield ? GetTeamShieldImpactPos750() : new Vector2(205f, _yMid);
            Vector2 targetGround = hitShield ? new Vector2(targetCenter.x, _yMid + 46f) : new Vector2(215f, _yMid + 46f);
            if (heavy)
            {
                _fxUber?.PlayTalismanCircle(_enemyRig.BasePos750, _ctrl.Enemy.Def.Element, diameter750: 240f, duration: 0.68f);
            }
            yield return _enemyRig.PlayAttackRoutine(targetCenter, heavy, () =>
            {
                _fxUber?.PlayBossSlamWave(_enemyRig.CenterWorld750, targetCenter, targetGround, _ctrl.Enemy.Def.Element, heavy, hitShield: hitShield);
                onStrikePeak?.Invoke();
            });
        }

        public IEnumerator PlayEnemyDeathRoutine(float duration)
        {
            if (_enemyRig == null) yield break;
            _fxUber?.PlayElementImpactSheet(GetEnemyImpactPos750(), _ctrl.Enemy.Def.Element, size750: 290f, heavy: true);
            TriggerPetsVictoryHop();
            yield return _enemyRig.PlayDeathRoutine(duration);
        }

        public IEnumerator PlayEnemyWaveEnterRoutine(float duration)
        {
            RefreshEnemyRig(switchWave: true);
            if (_enemyRig == null) yield break;
            yield return _enemyRig.PlayEnterFromRightRoutine(duration);
        }

        public IEnumerator PlayEnemyPulseRoutine(float peakScale, float halfDur)
        {
            if (_enemyRig == null) yield break;
            yield return _enemyRig.PlayPulseRoutine(peakScale, halfDur);
        }

        public IEnumerator PlayEnemySquashRoutine()
        {
            if (_enemyRig == null) yield break;
            yield return _enemyRig.PlaySquashRoutine();
        }

        // ════════════ 环境漂浮五行专属微粒（火烬升腾 / 冰霜雪片 / 翠叶翻飞 / 雷星闪烁 / 岩尘浮沉） ════════════

        private void BuildAmbientPetals()
        {
            _petals.Clear();
            if (_ambientLayerRt == null) return;
            string stageEl = ElementalVfxCatalog.NormalizeElement(_ctrl.Stage.Element);
            var moteSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.MoteSpritePath(stageEl));
            var sp = moteSp != null ? moteSp : _fxUber?.PetalSprite;
            if (sp == null) return;

            bool useHandPainted = moteSp != null;
            bool rising = stageEl == "fire";
            Color tint = useHandPainted ? new Color(1f, 1f, 1f, 0.56f) : AmbientColorOf(stageEl);
            var addMat = useHandPainted ? null : BattleMaterials.Additive;
            float baseSpin = stageEl == "water" ? 54f : (stageEl == "wood" ? 82f : (stageEl == "metal" ? 28f : (stageEl == "earth" ? 36f : 18f)));

            for (int i = 0; i < 12; i++)
            {
                var img = UiKit.CreateImage($"AmbientMote_{i}", _ambientLayerRt, tint);
                img.sprite = sp;
                img.preserveAspect = true;
                if (addMat != null) img.material = addMat;
                var rt = (RectTransform)img.transform;
                float sc = UnityEngine.Random.Range(0.60f, 1.08f);
                float x = UnityEngine.Random.Range(20f, BattleLayoutMetrics.LogicW - 20f);
                float y = UnityEngine.Random.Range(_zoneTop750 + 10f, _zoneBottom750 - 20f);
                _L.SetCenter(rt, x, y, 22f * sc, 22f * sc);
                _petals.Add(new AmbientPetal
                {
                    Rt = rt,
                    Img = img,
                    X750 = x,
                    Y750 = y,
                    Speed = UnityEngine.Random.Range(18f, 38f),
                    Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    Scale = sc,
                    SpinDeg = (i % 2 == 0 ? 1f : -1f) * baseSpin * UnityEngine.Random.Range(0.75f, 1.25f),
                    Rising = rising,
                });
            }
        }

        private void UpdateAmbientPetals(float dt)
        {
            if (_petals.Count == 0) return;
            for (int i = 0; i < _petals.Count; i++)
            {
                var p = _petals[i];
                if (p.Rt == null) continue;
                if (p.Rising)
                {
                    p.X750 += Mathf.Sin(_stageTime * 1.8f + p.Phase) * 16f * dt;
                    p.Y750 -= p.Speed * 0.72f * dt;
                    if (p.Y750 < _zoneTop750 + 8f) { p.Y750 = _zoneBottom750 - 14f; p.X750 = UnityEngine.Random.Range(24f, BattleLayoutMetrics.LogicW - 24f); }
                }
                else
                {
                    p.X750 += p.Speed * 0.85f * dt;
                    p.Y750 += p.Speed * 0.28f * dt;
                    if (p.X750 > BattleLayoutMetrics.LogicW + 24f) p.X750 = -24f;
                    if (p.Y750 > _zoneBottom750 - 12f) p.Y750 = _zoneTop750 + 8f;
                }
                float sway = Mathf.Sin(_stageTime * 2.1f + p.Phase) * 12f;
                p.Rt.anchoredPosition = _L.Pos(p.X750, Mathf.Clamp(p.Y750 + sway, _zoneTop750, _zoneBottom750 - 8f));
                p.Rt.localEulerAngles = new Vector3(0f, 0f, _stageTime * p.SpinDeg + p.Phase * 57f);
            }
        }

        private static Color AmbientColorOf(string element)
        {
            switch (element)
            {
                case "fire": return new Color(1f, 0.72f, 0.36f, 0.56f);
                case "water": return new Color(0.55f, 0.92f, 1f, 0.55f);
                case "metal": return new Color(1f, 0.92f, 0.62f, 0.52f);
                case "earth": return new Color(1f, 0.86f, 0.54f, 0.52f);
                default: return new Color(1f, 0.84f, 0.90f, 0.56f);
            }
        }
    }
}
