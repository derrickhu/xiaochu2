using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using PetTower.UI;
using PetTower.UI.Battle;
using UnityEngine;

namespace PetTower.TestHarness
{
    /// <summary>
    /// 五行全链路 PAD 级顶级特效分化专项真机 GPU 采集器（仅 STUDIO_TEST_HARNESS 构建生效）：
    /// 通过命令行 -element-vfx-study-out &lt;dir&gt; 触发，实机采集：
    ///   1) 5 系灵宠详情展台实时五行法阵 + 8 枚手绘微粒（火/冰/木/金/土）
    ///   2) 5 系战斗普攻峰值打击帧（龙息火柱 / 寒冰矛冰晶 / 翠箭风刃 / 白金剑雷 / 真岩石岩浪岩柱）
    ///   3) 5 大 PAD 战术形状棋盘光刃/3×3 VDP 棱镜帧（横排/十字/3×3 VDP/L字破封/TPA 双体）
    /// </summary>
    public static class ElementalVfxStudyBootstrap
    {
        public static bool HasFlag(out string outDir)
        {
            outDir = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-element-vfx-study-out" && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    outDir = args[i + 1];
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
            if (!HasFlag(out string outDir)) return;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            var go = new GameObject("ElementalVfxStudyRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<ElementalVfxStudyRunner>().Begin(outDir);
        }
    }

    public sealed class ElementalVfxStudyRunner : MonoBehaviour
    {
        private static readonly (string el, string petId)[] FiveIconicPets =
        {
            ("fire",  "pet_008"), // 焚天魔将
            ("water", "pet_006"), // 玄冰龙皇
            ("wood",  "pet_016"), // 昆仑玉蛟
            ("metal", "pet_002"), // 锋芒剑姬
            ("earth", "pet_028"), // 归墟玄龟
        };

        private string _outDir;
        private GameBootstrap _boot;

        public void Begin(string outDir)
        {
            _outDir = outDir;
            Directory.CreateDirectory(_outDir);
            StartCoroutine(RunRoutine());
        }

        private IEnumerator RunRoutine()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-audit-artcdn-parent" && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    AssetLoader.ConfigureCdn("file://" + args[i + 1].TrimEnd('/'), "ArtCdn");
                    break;
                }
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

            var pd = PlayerData.Instance;
            var team = new List<string>();
            foreach (var pair in FiveIconicPets)
            {
                team.Add(pair.petId);
                pd.Raw.OwnedPets[pair.petId] = new OwnedPetData { Level = 24, Star = 3, Shards = 0 };
            }
            pd.Raw.Team = team;
            pd.Raw.Stamina.Value = 999;
            pd.Save();

            // 1. 采集 5 系灵宠详情实时展台（背景法阵 + 8 枚环绕手绘微粒）
            foreach (var pair in FiveIconicPets)
            {
                _boot.OpenPetDetail(pair.petId);
                // 等待立绘异步解码与动效帧稳定
                for (int f = 0; f < 18; f++) yield return null;
                yield return new WaitForEndOfFrame();
                SaveFrame(Path.Combine(_outDir, $"detail_{pair.el}.png"));
            }

            // 2. 进入高血量关卡，实机逐系采集 5 系普攻峰值打击帧
            _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_16_8" });
            for (int f = 0; f < 16; f++) yield return null;

            var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
            if (bv != null)
            {
                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var ctrl = typeof(BattleView).GetField("_ctrl", flags)?.GetValue(bv) as BattleController;
                var fx = typeof(BattleView).GetField("_fx", flags)?.GetValue(bv) as BattleFxController;
                var hud = typeof(BattleView).GetField("_hud", flags)?.GetValue(bv) as BattleHudView;
                var stage = typeof(BattleView).GetField("_arenaStage", flags)?.GetValue(bv) as BattleArenaStageView;
                var boardView = typeof(BattleView).GetField("_boardView", flags)?.GetValue(bv) as BattleBoardView;

                for (int idx = 0; idx < FiveIconicPets.Length; idx++)
                {
                    var pair = FiveIconicPets[idx];
                    fx?.ClearTransient();
                    fx?.ClearAllFloats();
                    if (ctrl?.Enemy != null)
                    {
                        ctrl.Enemy.Hp = ctrl.Enemy.MaxHp;
                        hud?.SnapHpBarsToModel();
                    }
                    for (int k = 0; k < 4; k++) yield return null;

                    if (stage != null && fx != null && ctrl != null && idx < ctrl.Team.Count)
                    {
                        var petDef = ctrl.Team[idx].Def;
                        bool impactFired = false;
                        Coroutine co = bv.StartCoroutine(stage.PlayPetNormalAttackRoutine(
                            idx, pair.el, isCrit: true, fx,
                            onImpact: () =>
                            {
                                impactFired = true;
                                Vector2 hitPt = stage.GetEnemyImpactPos750();
                                hud?.PlayEnemyHit(fx, pair.el, 18500 + idx * 1200, true);
                                fx.SpawnEnemyHitDamage(hitPt.x, hitPt.y, pair.el, 18500 + idx * 1200, true, 1, 0, 1, combo: 5);
                            },
                            petRole: petDef.Role,
                            isSubElement: false));

                        // 等待命中当帧 + 3 帧让爆发终结特效铺满画面！
                        float t0 = Time.realtimeSinceStartup;
                        while (!impactFired && Time.realtimeSinceStartup - t0 < 1.2f) yield return null;
                        for (int k = 0; k < 3; k++) yield return null;
                        yield return new WaitForEndOfFrame();
                        SaveFrame(Path.Combine(_outDir, $"normal_{pair.el}.png"));

                        yield return new WaitForSeconds(0.55f);
                    }
                }

                // 3. 实机采集 5 大 PAD 战术形状棋盘光刃/3×3 VDP 棱镜帧
                if (fx != null && boardView != null)
                {
                    var shapes = new (string file, MatchShapeKind shape, string el, (int r, int c)[] cells)[]
                    {
                        ("shape_row_fire.png",    MatchShapeKind.RowFull,   "fire",  new[] { (2,0),(2,1),(2,2),(2,3),(2,4),(2,5) }),
                        ("shape_cross_water.png", MatchShapeKind.Cross5,    "water", new[] { (1,2),(2,1),(2,2),(2,3),(3,2) }),
                        ("shape_vdp_metal.png",   MatchShapeKind.VdpBox3x3, "metal", new[] { (1,1),(1,2),(1,3),(2,1),(2,2),(2,3),(3,1),(3,2),(3,3) }),
                        ("shape_l_wood.png",      MatchShapeKind.LShape,    "wood",  new[] { (1,1),(2,1),(3,1),(3,2),(3,3) }),
                        ("shape_tpa_earth.png",   MatchShapeKind.Tpa4,      "earth", new[] { (2,1),(2,2),(2,3),(2,4) }),
                    };

                    foreach (var s in shapes)
                    {
                        fx.ClearTransient();
                        fx.ClearAllFloats();
                        for (int k = 0; k < 3; k++) yield return null;

                        var pts = new List<Vector2>(s.cells.Length);
                        Vector2 sum = Vector2.zero;
                        foreach (var rc in s.cells)
                        {
                            Vector2 wp = boardView.WorldPos750Of(new BoardCell(rc.r, rc.c));
                            pts.Add(wp);
                            sum += wp;
                            fx.BurstElement(wp.x, wp.y, s.el, count: 6, speed: 240f, size: 19f, life: 0.45f);
                        }
                        Vector2 avg = sum / s.cells.Length;
                        List<Vector2> unseal = s.shape == MatchShapeKind.LShape
                            ? new List<Vector2> { boardView.WorldPos750Of(new BoardCell(0, 4)), boardView.WorldPos750Of(new BoardCell(4, 5)) }
                            : null;
                        fx.PlayTacticalShapeFx(s.shape, s.el, pts, avg, unseal);
                        for (int k = 0; k < 4; k++) yield return null;
                        yield return new WaitForEndOfFrame();
                        SaveFrame(Path.Combine(_outDir, s.file));
                        yield return new WaitForSeconds(0.60f);
                    }
                }
            }

            Debug.Log($"[ElementalVfxStudy] 15 帧五行分化真机 GPU 采图完成 -> {_outDir}");
            Application.Quit(0);
        }

        private static void SaveFrame(string path)
        {
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            if (tex == null) return;
            try
            {
                File.WriteAllBytes(path, tex.EncodeToPNG());
            }
            finally
            {
                UnityEngine.Object.Destroy(tex);
            }
        }
    }
}
