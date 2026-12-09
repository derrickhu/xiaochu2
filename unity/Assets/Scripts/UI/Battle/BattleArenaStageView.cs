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
        private BattleStatusStageController _statusStage;
        private FxUberPlayer _fxUber;

        private readonly List<PetRigView> _petRigs = new List<PetRigView>();
        private PetRigView _enemyRig;
        private readonly List<AmbientPetal> _petals = new List<AmbientPetal>();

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

            _actorsLayerRt = UiKit.CreateRect("SkeletalActorsLayer", _stageRootRt);
            UiKit.Stretch(_actorsLayerRt);

            _frontEnclosureLayerRt = UiKit.CreateRect("FrontShieldAndStatusLayer", _stageRootRt);
            UiKit.Stretch(_frontEnclosureLayerRt);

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
            _enemyRig?.Dispose();
            _enemyRig = null;
            _petals.Clear();
        }

        public void Update(float dt)
        {
            _stageTime += dt;
            for (int i = 0; i < _petRigs.Count; i++) _petRigs[i]?.Update(dt);
            _enemyRig?.Update(dt);
            _statusStage?.Update(dt);
            UpdateAmbientPetals(dt);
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

            // 1. 清晰阵营地面分区光域：左方青翠友军阵营区（x=45..265）vs 中央 220px 净空对决走廊 vs 右方赤金敌军阵营区（x=520..710）！
            if (_groundRingsLayerRt != null)
            {
                var haloSp = UiSprites.SoftGoldHalo();
                var ringSpZone = BattleMaterials.ThinRingSprite();
                float zoneCy = _yMid + 24f;
                float zoneH = Mathf.Max(140f, (_yNear - _yFar) * 1.18f);

                var allyFill = UiKit.CreateImage("AllyZoneFill", _groundRingsLayerRt, new Color(0.28f, 0.88f, 0.72f, 0.17f));
                allyFill.sprite = haloSp;
                _L.SetCenter((RectTransform)allyFill.transform, 152f, zoneCy, 276f, zoneH);
                var allyRim = UiKit.CreateImage("AllyZoneRim", _groundRingsLayerRt, new Color(0.45f, 0.96f, 0.80f, 0.28f));
                allyRim.sprite = ringSpZone;
                _L.SetCenter((RectTransform)allyRim.transform, 152f, zoneCy, 266f, zoneH * 0.94f);

                var enemyFill = UiKit.CreateImage("EnemyZoneFill", _groundRingsLayerRt, new Color(0.94f, 0.34f, 0.26f, 0.19f));
                enemyFill.sprite = haloSp;
                _L.SetCenter((RectTransform)enemyFill.transform, 616f, zoneCy + 2f, 232f, zoneH * 0.90f);
                var enemyRim = UiKit.CreateImage("EnemyZoneRim", _groundRingsLayerRt, new Color(1.00f, 0.48f, 0.34f, 0.32f));
                enemyRim.sprite = ringSpZone;
                _L.SetCenter((RectTransform)enemyRim.transform, 616f, zoneCy + 2f, 220f, zoneH * 0.84f);
            }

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

            var ringSp = BattleMaterials.ThinRingSprite();
            var pd = PlayerData.Instance;
            for (int i = 0; i < n; i++)
            {
                var p = team[i];
                Vector2 pos = assignedPos[i];
                float h750 = assignedH[i];
                string effSkinId = pd.EffectiveSkinOf(p.Def.Id);
                var effSkin = !string.IsNullOrEmpty(effSkinId) ? BalanceDatabase.Instance.GetSkin(effSkinId) : null;

                // 轻盈青玉五行站位光环（穿戴/试穿限定皮肤时升级为主题流光尊贵脚环！）
                if (_groundRingsLayerRt != null && ringSp != null)
                {
                    Color elCol = BattleLayoutMetrics.FxElementColor(p.Def.Element);
                    if (effSkin != null)
                    {
                        var sm = ShopLiveOpsService.ResolveSkinMeta(effSkin);
                        elCol = sm.Theme == SkinThemeKind.Crimson ? UiTheme.Hex(0xFF7048)
                            : (sm.Theme == SkinThemeKind.Moon ? UiTheme.Hex(0x88E2FF)
                            : (sm.Theme == SkinThemeKind.Jade ? UiTheme.Hex(0x6EF2CC) : UiTheme.Hex(0xFFDC68)));
                    }
                    var rImg = UiKit.CreateImage($"FloorRing_{i}", _groundRingsLayerRt,
                        new Color(elCol.r, elCol.g, elCol.b, effSkin != null ? 0.56f : 0.30f));
                    rImg.sprite = ringSp;
                    float ringScale = effSkin != null ? 1.14f : 1.0f;
                    _L.SetCenter((RectTransform)rImg.transform, pos.x, pos.y, h750 * 0.72f * ringScale, h750 * 0.19f * ringScale);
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
            var def = _ctrl.Enemy.Def;
            string tier = BattleLayoutMetrics.EnemyTierOf(def);
            bool isBoss = tier == "boss" || tier == "miniBoss" || _ctrl.Stage.IsBoss;

            float stageH = Mathf.Max(260f, _zoneBottom750 - _zoneTop750);
            float groundY = _yMid + 34f;
            float ratio = tier == "boss" ? 0.55f : (tier == "miniBoss" ? 0.51f : (tier == "elite" ? 0.48f : 0.44f));
            float enemyH = Mathf.Clamp(stageH * ratio, 232f, 340f);

            _L.EnemyCenterX = 618f;
            _L.EnemyCenterY = groundY - enemyH * 0.48f;

            _enemyRig?.Dispose();
            _enemyRig = new PetRigView(_L, _host, phaseOffset: 0.8f);
            _enemyRig.BuildEnemy(_actorsLayerRt, def.Id, def.Image, isBoss, def.Element, _L.EnemyCenterX, groundY, enemyH);
            if (!switchWave) _enemyRig.SetAlpha(1f);

            SortActorsByDepth();
            _statusStage?.BindEnemyAnchor(_enemyRig);
        }

        private void SortActorsByDepth()
        {
            var list = new List<PetRigView>(_petRigs.Count + 1);
            for (int i = 0; i < _petRigs.Count; i++)
            {
                if (_petRigs[i]?.ContainerRt != null) list.Add(_petRigs[i]);
            }
            if (_enemyRig?.ContainerRt != null) list.Add(_enemyRig);
            list.Sort((a, b) => a.BasePos750.y.CompareTo(b.BasePos750.y));
            for (int i = 0; i < list.Count; i++)
            {
                list[i].ContainerRt.SetSiblingIndex(i);
            }
        }

        // ════════════ 战斗联动接口（消珠导流 / 定制普攻 / 定制大招 / 治疗莲阵 / 灵盾光罩） ════════════

        public Vector2 GetPetLaunchPos750(int petIndex, Vector2 fallbackSlotPos750)
        {
            if (petIndex >= 0 && petIndex < _petRigs.Count && _petRigs[petIndex] != null)
                return _petRigs[petIndex].CenterWorld750;
            return new Vector2(fallbackSlotPos750.x, fallbackSlotPos750.y - 60f);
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
                bool match = string.Equals(_ctrl.Team[i].Def.Element, orbElement, StringComparison.OrdinalIgnoreCase);
                if (!match) continue;
                int idx = i;
                _fxUber.PlayEnergyConduit(boardPos750, _petRigs[idx].CenterWorld750, orbElement, () =>
                {
                    if (idx < _petRigs.Count) _petRigs[idx]?.TriggerChargeHop();
                });
            }
        }

        /// <summary>执行宠物专属骨骼普攻 + 专属定制普攻特效（冲锋金刃/三连翠箭/双发冰矛/双发火球/连锁石刺）。</summary>
        public IEnumerator PlayPetNormalAttackRoutine(int petIndex, string element, bool isCrit, BattleFxController fx, Action onImpact)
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
            while (!vfxDone && guard < 1.65f)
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
                            if (strikeIdx > 0) rig.TriggerChargeHop();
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

        public void TriggerEnemyHit(string element, bool strong, BattleFxController fx = null)
        {
            if (_enemyRig == null) return;
            Color flashCol = Color.Lerp(BattleLayoutMetrics.FxElementColor(element), Color.white, 0.32f);
            _enemyRig.TriggerHitRecoil(flashCol, strong ? 0.34f : 0.26f, intensity: strong ? 1.28f : 1.0f, hitStopSec: strong ? 0.042f : 0.022f);
            if (fx != null) _fxUber?.PlayOnBodyHitFeedback(GetEnemyImpactPos750(), element, strong, fx);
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

        // ════════════ 环境漂浮灵瓣/五行微粒 ════════════

        private void BuildAmbientPetals()
        {
            _petals.Clear();
            var sp = _fxUber?.PetalSprite;
            if (sp == null || _ambientLayerRt == null) return;

            Color tint = AmbientColorOf(_ctrl.Stage.Element);
            var addMat = BattleMaterials.Additive;

            for (int i = 0; i < 12; i++)
            {
                var img = UiKit.CreateImage($"AmbientMote_{i}", _ambientLayerRt, tint);
                img.sprite = sp;
                if (addMat != null) img.material = addMat;
                var rt = (RectTransform)img.transform;
                float sc = UnityEngine.Random.Range(0.55f, 1.05f);
                float x = UnityEngine.Random.Range(20f, BattleLayoutMetrics.LogicW - 20f);
                float y = UnityEngine.Random.Range(_zoneTop750 + 10f, _zoneBottom750 - 20f);
                _L.SetCenter(rt, x, y, 22f * sc, 22f * sc);
                _petals.Add(new AmbientPetal
                {
                    Rt = rt,
                    Img = img,
                    X750 = x,
                    Y750 = y,
                    Speed = UnityEngine.Random.Range(22f, 44f),
                    Phase = UnityEngine.Random.Range(0f, Mathf.PI * 2f),
                    Scale = sc,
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
                p.X750 += p.Speed * dt;
                p.Y750 += p.Speed * 0.25f * dt;
                if (p.X750 > BattleLayoutMetrics.LogicW + 24f) p.X750 = -24f;
                if (p.Y750 > _zoneBottom750 - 12f) p.Y750 = _zoneTop750 + 8f;
                float sway = Mathf.Sin(_stageTime * 2.1f + p.Phase) * 14f;
                p.Rt.anchoredPosition = _L.Pos(p.X750, Mathf.Clamp(p.Y750 + sway, _zoneTop750, _zoneBottom750 - 8f));
                p.Rt.localEulerAngles = new Vector3(0f, 0f, _stageTime * 42f + p.Phase * 57f);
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
