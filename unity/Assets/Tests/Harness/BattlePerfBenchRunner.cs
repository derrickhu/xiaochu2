using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI;
using PetTower.UI.Battle;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

namespace PetTower.TestHarness
{
    /// <summary>
    /// 局内战斗极限性能专项定量基准测试器（仅 STUDIO_TEST_HARNESS 构建生效）：
    /// 通过 -battle-perf-out &lt;jsonPath&gt; 启动，依次实跑三大真实高负载场景并输出精确统计：
    ///   Phase A: 7×6 满灵耀盘面 + 5 宠就绪微粒 + 敌我活体蒙皮待机（120 帧）
    ///   Phase B: 极速连续拖珠换位 + 实时连消倍率预判（90 帧）
    ///   Phase C: 6 连消 + 5 大战术光刃/VDP 棱镜 + 150 手绘粒子 + 5 宠普攻齐射 + 满屏飘字（120 帧）
    /// 记录：平均帧耗时/P95/Max (ms)、每帧托管内存分配 (KB/frame)、GC 次数、子 Canvas 隔离数、
    ///       总 Graphic 数、LivingMesh 总顶点/三角面数、棋盘静态节点数与自定义着色器活跃角色数。
    /// </summary>
    public static class BattlePerfBenchBootstrap
    {
        public static bool HasFlag(out string outPath)
        {
            outPath = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-battle-perf-out" && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    outPath = args[i + 1];
                    return true;
                }
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallMockHost()
        {
            if (!HasFlag(out _)) return;
            PlatformService.Host = new AuditMockPlatformHost(simulateWeChat: false);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Launch()
        {
            if (!HasFlag(out string outPath)) return;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1; // 完全不封顶帧率，实测真实单帧纯 CPU+GPU 耗时！
            var go = new GameObject("BattlePerfBenchRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<BattlePerfBenchRunner>().Begin(outPath);
        }
    }

    public sealed class BattlePerfBenchRunner : MonoBehaviour
    {
        [Serializable]
        private sealed class PhaseMetrics
        {
            public string phase;
            public int frames;
            public float avgFrameMs;
            public float p50FrameMs;
            public float p95FrameMs;
            public float maxFrameMs;
            public float gcKbPerFrame;
            public int gcGen0Count;
            public int peakGraphics;
            public int peakRaycastTargets;
            public int peakParticlesOrFxChildren;
        }

        [Serializable]
        private sealed class BenchReport
        {
            public string label;
            public string capturedAt;
            public int screenW;
            public int screenH;
            public int battleCanvasCount;
            public int battleGraphicRaycasterCount;
            public int boardStaticTileObjects;
            public int livingMeshActorCount;
            public int livingMeshVertsPerActor;
            public int livingMeshTotalVerts;
            public int livingMeshTotalTris;
            public int idleCustomShaderActors;
            public int orbsLayerUniqueTextures;
            public int orbsPackedSprites;
            public int peakFxLayerUniqueTextures;
            public int peakFloatLayerUniqueTextures;
            public int activePooledFxImages;
            public List<PhaseMetrics> phases = new List<PhaseMetrics>();
        }

        private static readonly WaitForEndOfFrame SharedEndOfFrame = new WaitForEndOfFrame();

        private string _outPath;
        private GameBootstrap _boot;

        public void Begin(string outPath)
        {
            _outPath = outPath;
            StartCoroutine(RunBenchRoutine());
        }

        private IEnumerator RunBenchRoutine()
        {
            string label = "bench";
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-audit-artcdn-parent" && !string.IsNullOrWhiteSpace(args[i + 1]))
                    AssetLoader.ConfigureCdn("file://" + args[i + 1].TrimEnd('/'), "ArtCdn");
                else if (args[i] == "-battle-perf-label" && !string.IsNullOrWhiteSpace(args[i + 1]))
                    label = args[i + 1];
            }
            TitleView.SuppressAutoLiveOffers = true;

            float deadline = Time.realtimeSinceStartup + 20f;
            while (Time.realtimeSinceStartup < deadline)
            {
                _boot = UnityEngine.Object.FindObjectOfType<GameBootstrap>();
                if (_boot != null && PortraitViewport.SceneLayer != null && PortraitViewport.SceneLayer.childCount > 0)
                {
                    Transform loading = PortraitViewport.OverlayLayer != null
                        ? PortraitViewport.OverlayLayer.Find("LoadingOverlay")
                        : null;
                    if (loading == null) break;
                }
                yield return null;
            }
            for (int i = 0; i < 6; i++) yield return null;

            yield return FxUberPlayer.PrewarmResourcesRoutine();

            // 5 系顶级队 + 进入 16-8 高血量多怪关卡 + 切换至 7×6 高负载满灵耀盘面
            var pd = PlayerData.Instance;
            string[] fivePets = { "pet_008", "pet_006", "pet_016", "pet_002", "pet_028" };
            foreach (var pid in fivePets)
            {
                pd.Raw.OwnedPets[pid] = new OwnedPetData { Level = 24, Star = 3, Shards = 0 };
            }
            pd.Raw.Team = new List<string>(fivePets);
            pd.Raw.Stamina.Value = 999;
            pd.Save();

            _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_16_8" });
            for (int i = 0; i < 20; i++) yield return null;

            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv == null)
            {
                Debug.LogError("[BattlePerfBench] 未找到 BattleView!");
                Application.Quit(1);
                yield break;
            }

            // 切换到 7×6 满灵耀 + 轮盘 + 暗黑盖布极限压力盘面，并充满 5 宠技能就绪微粒！
            bv.PrepareAudit7x6BoardShowcase();
            var flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var ctrl = typeof(BattleView).GetField("_ctrl", flags)?.GetValue(bv) as BattleController;
            var fx = typeof(BattleView).GetField("_fx", flags)?.GetValue(bv) as BattleFxController;
            var hud = typeof(BattleView).GetField("_hud", flags)?.GetValue(bv) as BattleHudView;
            var stage = typeof(BattleView).GetField("_arenaStage", flags)?.GetValue(bv) as BattleArenaStageView;
            var boardView = typeof(BattleView).GetField("_boardView", flags)?.GetValue(bv) as BattleBoardView;
            var petBar = typeof(BattleView).GetField("_petBar", flags)?.GetValue(bv) as BattlePetBarView;
            var board = typeof(BattleView).GetField("_board", flags)?.GetValue(bv) as BoardModel;

            if (ctrl != null)
            {
                for (int i = 0; i < ctrl.Team.Count; i++) ctrl.Team[i].Charge = ctrl.Team[i].ChargeMax;
                petBar?.RefreshSkills();
            }
            // 预热 45 帧让所有异步贴图解码与首帧着色器编译彻底归零（隔离冷启动，专测局内稳态帧率！）
            for (int i = 0; i < 45; i++) yield return null;

            var report = new BenchReport
            {
                label = label,
                capturedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                screenW = Screen.width,
                screenH = Screen.height,
            };

            // 静态结构指标采集
            var canvases = bv.GetComponentsInChildren<Canvas>(true);
            report.battleCanvasCount = canvases.Length;
            report.battleGraphicRaycasterCount = bv.GetComponentsInChildren<GraphicRaycaster>(true).Length;

            Transform boardGridTf = FindChildByName(bv.transform, "BoardGrid");
            if (boardGridTf != null)
            {
                Transform tilesTf = boardGridTf.Find("TilesLayer");
                report.boardStaticTileObjects = tilesTf != null ? tilesTf.GetComponentsInChildren<Graphic>(true).Length : boardGridTf.GetComponentsInChildren<Graphic>(true).Length;
            }

            var livingMeshes = bv.GetComponentsInChildren<LivingMeshGraphic>(true);
            report.livingMeshActorCount = livingMeshes.Length;
            report.livingMeshVertsPerActor = (LivingMeshGraphic.GridCols + 1) * (LivingMeshGraphic.GridRows + 1);
            report.livingMeshTotalVerts = livingMeshes.Length * report.livingMeshVertsPerActor;
            report.livingMeshTotalTris = livingMeshes.Length * LivingMeshGraphic.GridCols * LivingMeshGraphic.GridRows * 2;
            int customMatCount = 0;
            for (int i = 0; i < livingMeshes.Length; i++)
            {
                if (livingMeshes[i] != null && livingMeshes[i].material != null && livingMeshes[i].material != Graphic.defaultGraphicMaterial)
                    customMatCount++;
            }
            report.idleCustomShaderActors = customMatCount;

            Transform orbsTf = FindChildByName(bv.transform, "OrbsLayer");
            if (orbsTf != null)
            {
                var texSet = new HashSet<int>();
                int packed = 0;
                var imgs = orbsTf.GetComponentsInChildren<Image>(false);
                for (int i = 0; i < imgs.Length; i++)
                {
                    if (imgs[i] == null || !imgs[i].enabled || imgs[i].sprite == null) continue;
                    if (imgs[i].sprite.packed) packed++;
                    if (imgs[i].mainTexture != null) texSet.Add(imgs[i].mainTexture.GetInstanceID());
                }
                report.orbsLayerUniqueTextures = texSet.Count;
                report.orbsPackedSprites = packed;
            }

            // ── Phase A: 7×6 满灵耀 + 5 宠满充就绪 + 活体骨骼待机（120 帧）──
            yield return RunPhase("A_idle_7x6_5ready", 120, bv, report.phases, null);

            // ── Phase B: 高频连续换珠 + 实时连消倍率预判（90 帧）──
            var refreshPrevMethod = typeof(BattleBoardView).GetMethod("RefreshLiveMatchPreview", flags);
            var applyCellMethod = typeof(BattleBoardView).GetMethod("ApplyCellVisual", flags);
            var spawnRippleMethod = typeof(BattleBoardView).GetMethod("SpawnSwapRipple", flags);
            var spawnTrailMethod = typeof(BattleBoardView).GetMethod("SpawnTrailBead", flags);
            var startSlideMethod = typeof(BattleBoardView).GetMethod("StartNeighborSlide", flags);
            var cellLocalMethod = typeof(BattleBoardView).GetMethod("CellLocalPos", flags);

            yield return RunPhase("B_rapid_orb_drag_swap", 90, bv, report.phases, frameIdx =>
            {
                if (board == null || boardView == null) return;
                // 每帧落拖尾珠，每 3 帧模拟一次高速换珠 + 邻珠滑位 + 波纹 + 实时倍率预判
                float tx = 80f + ((frameIdx * 23) % 580);
                float ty = 80f + ((frameIdx * 17) % 440);
                spawnTrailMethod?.Invoke(boardView, new object[] { tx, ty, "fire", 0.85f });
                if (frameIdx % 3 == 0)
                {
                    int r1 = (frameIdx / 3) % board.Rows;
                    int c1 = (frameIdx / 3) % (board.Cols - 1);
                    int c2 = c1 + 1;
                    board.Swap(r1, c1, r1, c2);
                    applyCellMethod?.Invoke(boardView, new object[] { r1, c1 });
                    applyCellMethod?.Invoke(boardView, new object[] { r1, c2 });
                    spawnRippleMethod?.Invoke(boardView, new object[] { r1, c1, UiTheme.Hex(0xFF7043), 0.22f, 1.28f });
                    if (cellLocalMethod != null && startSlideMethod != null)
                    {
                        Vector2 pFrom = (Vector2)cellLocalMethod.Invoke(boardView, new object[] { r1, c2 });
                        Vector2 pTo = (Vector2)cellLocalMethod.Invoke(boardView, new object[] { r1, c1 });
                        startSlideMethod.Invoke(boardView, new object[] { r1, c1, pFrom, pTo });
                    }
                    refreshPrevMethod?.Invoke(boardView, null);
                }
            });

            // ── Phase C: 满负荷 6 连消 + 5 大战术光刃/VDP + 150 粒子 + 5 宠齐射 + 满屏飘字（120 帧）──
            string[] fiveEls = { "fire", "water", "wood", "metal", "earth" };
            MatchShapeKind[] shapes = { MatchShapeKind.RowFull, MatchShapeKind.Cross5, MatchShapeKind.VdpBox3x3, MatchShapeKind.LShape, MatchShapeKind.Tpa4 };
            Transform fxLayerTf = FindChildByName(bv.transform, "BattleFxLayer");
            Transform floatLayerTf = FindChildByName(bv.transform, "BattleFloatLayer");
            yield return RunPhase("C_peak_combo_vfx_volley", 120, bv, report.phases, frameIdx =>
            {
                if (fx == null || boardView == null || stage == null) return;
                if (frameIdx % 12 == 0)
                {
                    int k = (frameIdx / 12) % 5;
                    string el = fiveEls[k];
                    var pts = new List<Vector2>
                    {
                        boardView.WorldPos750Of(new BoardCell(1, 1)),
                        boardView.WorldPos750Of(new BoardCell(2, 2)),
                        boardView.WorldPos750Of(new BoardCell(3, 3)),
                    };
                    for (int p = 0; p < pts.Count; p++)
                    {
                        fx.BurstElement(pts[p].x, pts[p].y, el, count: 10, speed: 280f, size: 19f, life: 0.44f);
                    }
                    fx.PlayTacticalShapeFx(shapes[k], el, pts, pts[1], null);
                    stage.OnBoardGroupCleared(pts[1], el, null);
                }
                if (frameIdx % 18 == 6 && ctrl != null)
                {
                    int idx = (frameIdx / 18) % ctrl.Team.Count;
                    string el = ctrl.Team[idx].Def.Element;
                    bv.StartCoroutine(stage.PlayPetNormalAttackRoutine(
                        idx, el, isCrit: true, fx,
                        onImpact: () =>
                        {
                            Vector2 hp = stage.GetEnemyImpactPos750();
                            hud?.PlayEnemyHit(fx, el, 24800, true);
                            fx.SpawnEnemyHitDamage(hp.x, hp.y, el, 24800, true, 1, idx, 5, combo: 6);
                        },
                        petRole: ctrl.Team[idx].Def.Role,
                        isSubElement: false));
                }
                if (frameIdx % 15 == 10)
                {
                    int fxTex = CountUniqueActiveTextures(fxLayerTf);
                    if (fxTex > report.peakFxLayerUniqueTextures) report.peakFxLayerUniqueTextures = fxTex;
                    int flTex = CountUniqueActiveTextures(floatLayerTf);
                    if (flTex > report.peakFloatLayerUniqueTextures) report.peakFloatLayerUniqueTextures = flTex;
                }
            });

            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_outPath)));
            File.WriteAllText(_outPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[BattlePerfBench] 完成 ({label}) -> {_outPath}");
            Application.Quit(0);
        }

        private IEnumerator RunPhase(string name, int frameCount, BattleView bv, List<PhaseMetrics> outList, Action<int> perFrameWork)
        {
            // 先手动清理一次 GC，使各阶段分配统计干净可比
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            yield return null;

            var times = new List<float>(frameCount);
            int peakGraphics = 0;
            int peakRaycasts = 0;
            int peakFxChildren = 0;
            Transform fxTf = FindChildByName(bv.transform, "BattleFxLayer");

            int gen0Before = GC.CollectionCount(0);
            long memBefore = GC.GetTotalMemory(false);
            long totalAllocBytes = 0;
            long prevMem = memBefore;
            var sw = new Stopwatch();

            for (int f = 0; f < frameCount; f++)
            {
                sw.Restart();
                perFrameWork?.Invoke(f);
                yield return SharedEndOfFrame;
                sw.Stop();
                times.Add((float)sw.Elapsed.TotalMilliseconds);

                long curMem = GC.GetTotalMemory(false);
                if (curMem > prevMem) totalAllocBytes += (curMem - prevMem);
                prevMem = curMem;

                if (f % 15 == 0)
                {
                    var gs = bv.GetComponentsInChildren<Graphic>(false);
                    if (gs.Length > peakGraphics) peakGraphics = gs.Length;
                    int rc = 0;
                    for (int i = 0; i < gs.Length; i++) if (gs[i].raycastTarget) rc++;
                    if (rc > peakRaycasts) peakRaycasts = rc;
                    if (fxTf != null)
                    {
                        int activeFx = 0;
                        for (int ci = 0; ci < fxTf.childCount; ci++)
                            if (fxTf.GetChild(ci).gameObject.activeSelf) activeFx++;
                        if (activeFx > peakFxChildren) peakFxChildren = activeFx;
                    }
                }
            }

            int gen0Delta = GC.CollectionCount(0) - gen0Before;
            times.Sort();
            float sum = 0f;
            for (int i = 0; i < times.Count; i++) sum += times[i];

            var m = new PhaseMetrics
            {
                phase = name,
                frames = frameCount,
                avgFrameMs = sum / Mathf.Max(1, times.Count),
                p50FrameMs = times[times.Count / 2],
                p95FrameMs = times[Mathf.Clamp((int)(times.Count * 0.95f), 0, times.Count - 1)],
                maxFrameMs = times[times.Count - 1],
                gcKbPerFrame = (totalAllocBytes / 1024f) / Mathf.Max(1, frameCount),
                gcGen0Count = gen0Delta,
                peakGraphics = peakGraphics,
                peakRaycastTargets = peakRaycasts,
                peakParticlesOrFxChildren = peakFxChildren,
            };
            outList.Add(m);
            Debug.Log($"[BattlePerfBench][{name}] avg={m.avgFrameMs:F2}ms p95={m.p95FrameMs:F2}ms max={m.maxFrameMs:F2}ms gc={m.gcKbPerFrame:F1}KB/f gen0={m.gcGen0Count} graphics={m.peakGraphics}");
        }

        private static int CountUniqueActiveTextures(Transform root)
        {
            if (root == null) return 0;
            var set = new HashSet<int>();
            var gs = root.GetComponentsInChildren<Graphic>(false);
            for (int i = 0; i < gs.Length; i++)
            {
                if (gs[i] != null && gs[i].enabled && gs[i].mainTexture != null)
                    set.Add(gs[i].mainTexture.GetInstanceID());
            }
            return set.Count;
        }

        private static Transform FindChildByName(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindChildByName(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
