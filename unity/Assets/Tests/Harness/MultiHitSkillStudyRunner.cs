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
using UnityEngine.UI;

namespace PetTower.TestHarness
{
    /// <summary>
    /// 全量多段技能特效专项验收采集器（仅 STUDIO_TEST_HARNESS 构建生效）：
    /// 通过命令行 -skill-study-out &lt;dir&gt; 启动，对全部 10 只多段/双段伤害灵宠实机释放主动技，
    /// 逐帧采集真实攻击特效数、命中爆发数、飘字数、贴图类型、时空同步度与实机 GPU 关键帧截图，
    /// 为「修改前 vs 修改后」全量对比报告提供 100% 实机零造假证据。
    /// </summary>
    public static class MultiHitSkillStudyBootstrap
    {
        public static bool HasCliStudyFlag(out string outDir)
        {
            outDir = null;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == "-skill-study-out" && !string.IsNullOrWhiteSpace(args[i + 1]))
                {
                    outDir = args[i + 1];
                    return true;
                }
            }
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void InstallMockHostIfStudying()
        {
            if (!HasCliStudyFlag(out _)) return;
            PlatformService.Host = new AuditMockPlatformHost(simulateWeChat: false);
            Debug.Log("[SkillStudy] BeforeSceneLoad: 已注入离线测试宿主桩");
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LaunchStudyIfRequested()
        {
            if (!HasCliStudyFlag(out string outDir)) return;
            Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            var go = new GameObject("MultiHitSkillStudyRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var runner = go.AddComponent<MultiHitSkillStudyRunner>();
            runner.Begin(outDir);
        }
    }

    public sealed class MultiHitSkillStudyRunner : MonoBehaviour
    {
        [Serializable]
        private sealed class SkillRecord
        {
            public string petId;
            public string petName;
            public string element;
            public int rarity;
            public string skillId;
            public string skillName;
            public string desc;
            public string vfxTag;
            public int expectedHits;
            public int attackVfxSpawned;
            public int impactVfxSpawned;
            public int damagePopupsSpawned;
            public int gravityCrushesDetected;
            public int syncedDamagePopups;
            public float castDurationSec;
            public float firstAttackVfxSec;
            public float lastAttackVfxSec;
            public float firstDamageSec;
            public float lastDamageSec;
            public List<string> attackSprites = new List<string>();
            public List<string> attackObjectNames = new List<string>();
            public List<string> capturedFrames = new List<string>();
            public List<float> attackSpawnTimes = new List<float>();
            public List<float> damageSpawnTimes = new List<float>();
        }

        [Serializable]
        private sealed class StudyReport
        {
            public string capturedAt;
            public int screenWidth;
            public int screenHeight;
            public List<SkillRecord> skills = new List<SkillRecord>();
        }

        private static readonly string[][] TargetTeams =
        {
            new[] { "pet_003", "pet_035", "pet_060", "pet_072", "pet_088" },
            new[] { "pet_092", "pet_002", "pet_006", "pet_026", "pet_070" },
        };

        private string _outDir;
        private string _framesDir;
        private GameBootstrap _boot;

        public void Begin(string outDir)
        {
            _outDir = outDir;
            _framesDir = Path.Combine(outDir, "frames");
            Directory.CreateDirectory(_framesDir);
            StartCoroutine(RunAllRoutine());
        }

        private IEnumerator RunAllRoutine()
        {
            // 重定向 ArtCdn 至本地目录，零网络等待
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

            // 等待游戏启动完成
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

            // 预热全部 AAA 特效资产
            yield return FxUberPlayer.PrewarmResourcesRoutine();

            var report = new StudyReport
            {
                capturedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                screenWidth = Screen.width,
                screenHeight = Screen.height,
            };

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            // 确保测试拥有全部 10 只灵宠且等级适中（不会秒杀第16章高血量Boss，完整展示全部多段打击）
            for (int t = 0; t < TargetTeams.Length; t++)
            {
                foreach (string pid in TargetTeams[t])
                {
                    if (!pd.Raw.OwnedPets.ContainsKey(pid))
                    {
                        pd.Raw.OwnedPets[pid] = new OwnedPetData { Level = 18, Star = 3, Shards = 0 };
                    }
                    else
                    {
                        pd.Raw.OwnedPets[pid].Level = 18;
                        pd.Raw.OwnedPets[pid].Star = 3;
                    }
                }
            }
            pd.Raw.Stamina.Value = 999;

            var flags = BindingFlags.Instance | BindingFlags.NonPublic;

            for (int teamIdx = 0; teamIdx < TargetTeams.Length; teamIdx++)
            {
                pd.Raw.Team = new List<string>(TargetTeams[teamIdx]);
                pd.Save();

                _boot.OpenBattle(new BattleLaunchContext { Mode = "mainline", StageId = "stage_16_8" });
                for (int f = 0; f < 14; f++) yield return null;

                var bv = UnityEngine.Object.FindObjectOfType<BattleView>();
                if (bv == null)
                {
                    Debug.LogError($"[SkillStudy] Team {teamIdx} 无法打开 BattleView!");
                    continue;
                }

                var ctrl = typeof(BattleView).GetField("_ctrl", flags)?.GetValue(bv) as BattleController;
                var fx = typeof(BattleView).GetField("_fx", flags)?.GetValue(bv) as BattleFxController;
                var hud = typeof(BattleView).GetField("_hud", flags)?.GetValue(bv) as BattleHudView;
                var stage = typeof(BattleView).GetField("_arenaStage", flags)?.GetValue(bv) as BattleArenaStageView;
                var castMethod = typeof(BattleView).GetMethod("CastSkillRoutine", flags);
                var busyField = typeof(BattleView).GetField("_busy", flags);

                for (int petIdx = 0; petIdx < TargetTeams[teamIdx].Length; petIdx++)
                {
                    if (ctrl == null || petIdx >= ctrl.Team.Count) continue;

                    // 清理残留特效与飘字，回满 Boss 血量并确保无护盾/无致死干扰
                    fx?.ClearTransient();
                    fx?.ClearAllFloats();
                    if (ctrl.Enemy != null)
                    {
                        ctrl.Enemy.Hp = ctrl.Enemy.MaxHp;
                        hud?.SnapHpBarsToModel();
                    }
                    ctrl.Statuses.ClearOwner("enemy");
                    ctrl.Statuses.ClearOwner("team");
                    ctrl.BeginPlayerTurn();
                    ctrl.Team[petIdx].Charge = ctrl.Team[petIdx].ChargeMax;
                    for (int k = 0; k < 6; k++) yield return null;

                    var unit = ctrl.Team[petIdx];
                    var rec = new SkillRecord
                    {
                        petId = unit.Def.Id,
                        petName = unit.Def.Name,
                        element = unit.Def.Element,
                        rarity = unit.Def.Rarity,
                        skillId = unit.Skill.Id,
                        skillName = unit.Skill.Name,
                        desc = unit.Skill.Desc,
                        vfxTag = unit.Skill.Vfx ?? "",
                        expectedHits = CountExpectedEnemyHits(unit.Skill),
                        firstAttackVfxSec = -1f,
                        lastAttackVfxSec = -1f,
                        firstDamageSec = -1f,
                        lastDamageSec = -1f,
                    };

                    var vfxLayer = bv.transform.Find("ShakeRoot/StyleABattleArenaStage/StyleAAaaVfxLayer")
                        ?? FindDescendantByName(bv.transform, "StyleAAaaVfxLayer");
                    var floatLayer = FindDescendantByName(bv.transform, "BattleFloatLayer")
                        ?? FindDescendantByName(bv.transform, "BattleFxLayer");

                    var seenAttackIds = new HashSet<int>();
                    var seenImpactIds = new HashSet<int>();
                    var seenDmgIds = new HashSet<int>();
                    var spriteSet = new HashSet<string>();

                    // 预先记录场上已存在节点 ID，防误算
                    SnapshotExisting(vfxLayer, seenAttackIds, seenImpactIds);
                    SnapshotExisting(floatLayer, seenDmgIds, null);

                    float startTime = Time.realtimeSinceStartup;
                    var routine = castMethod?.Invoke(bv, new object[] { petIdx }) as IEnumerator;
                    if (routine != null) bv.StartCoroutine(routine);

                    bool shotEarly = false;
                    bool shotMid = false;
                    bool shotEnd = false;
                    float lastAttackEventWall = -10f;
                    bool prevEnemySquashed = false;

                    float elapsed = 0f;
                    while (elapsed < 5.0f)
                    {
                        yield return new WaitForEndOfFrame();
                        elapsed = Time.realtimeSinceStartup - startTime;

                        // 检测敌人受重力压扁事件（用于记录纯/双段重力压碎 VFX）
                        if (stage?.EnemyRig != null)
                        {
                            var eRt = FindDescendantByName(bv.transform, "EnemyRigRoot");
                            bool squashed = eRt != null && eRt.localScale.y < 0.88f;
                            if (squashed && !prevEnemySquashed)
                            {
                                rec.gravityCrushesDetected++;
                                rec.attackVfxSpawned++;
                                rec.attackObjectNames.Add("GravityCrushSquash");
                                rec.attackSpawnTimes.Add((float)Math.Round(elapsed, 3));
                                if (rec.firstAttackVfxSec < 0f) rec.firstAttackVfxSec = (float)Math.Round(elapsed, 3);
                                rec.lastAttackVfxSec = (float)Math.Round(elapsed, 3);
                                lastAttackEventWall = elapsed;
                            }
                            prevEnemySquashed = squashed;
                        }

                        // 扫描 AAA VFX 层新增节点
                        if (vfxLayer != null)
                        {
                            for (int c = 0; c < vfxLayer.childCount; c++)
                            {
                                var ch = vfxLayer.GetChild(c);
                                if (!ch.gameObject.activeSelf) continue;
                                int id = ch.gameObject.GetInstanceID();
                                string nm = ch.name;
                                if (IsAttackVfxName(nm) && seenAttackIds.Add(id))
                                {
                                    rec.attackVfxSpawned++;
                                    rec.attackObjectNames.Add(nm);
                                    rec.attackSpawnTimes.Add((float)Math.Round(elapsed, 3));
                                    if (rec.firstAttackVfxSec < 0f) rec.firstAttackVfxSec = (float)Math.Round(elapsed, 3);
                                    rec.lastAttackVfxSec = (float)Math.Round(elapsed, 3);
                                    lastAttackEventWall = elapsed;

                                    var img = ch.GetComponent<Image>();
                                    string spName = img != null && img.sprite != null ? img.sprite.name : nm;
                                    if (spriteSet.Add(spName)) rec.attackSprites.Add(spName);
                                }
                                else if (IsImpactVfxName(nm) && seenImpactIds.Add(id))
                                {
                                    rec.impactVfxSpawned++;
                                    lastAttackEventWall = elapsed;
                                }
                            }
                        }

                        // 扫描飘字层新增敌人区伤害数字（排除底栏宠物头像槽总伤汇总，避免多算 +1）
                        if (floatLayer != null)
                        {
                            var layout = typeof(BattleView).GetField("_L", flags)?.GetValue(bv) as BattleLayoutMetrics;
                            float enemyZoneMaxAbsY = layout != null ? layout.Px(layout.ArenaBottom + 10f) : 720f;
                            for (int c = 0; c < floatLayer.childCount; c++)
                            {
                                var ch = floatLayer.GetChild(c);
                                int id = ch.gameObject.GetInstanceID();
                                if (ch.name == "DmgSculpted" && seenDmgIds.Add(id))
                                {
                                    var drt = ch as RectTransform;
                                    // BattleFloatLayer anchor=(0,1), anchoredPosition.y 为负值向下增长
                                    if (drt != null && Mathf.Abs(drt.anchoredPosition.y) > enemyZoneMaxAbsY) continue;

                                    rec.damagePopupsSpawned++;
                                    rec.damageSpawnTimes.Add((float)Math.Round(elapsed, 3));
                                    if (rec.firstDamageSec < 0f) rec.firstDamageSec = (float)Math.Round(elapsed, 3);
                                    rec.lastDamageSec = (float)Math.Round(elapsed, 3);

                                    // 判定该伤害数字是否与攻击/命中 VFX 实时同步（0.40s 内有活跃攻击/爆发落地）
                                    if (elapsed - lastAttackEventWall <= 0.42f && HasActiveAttackOrImpactVfx(vfxLayer))
                                    {
                                        rec.syncedDamagePopups++;
                                    }
                                }
                            }
                        }

                        // 关键帧抓拍（精准拍到第1段飞行/爆发、中段多发连击同屏、终结段落地飘字！）
                        if (!shotEarly && rec.attackVfxSpawned >= 1 && elapsed >= rec.firstAttackVfxSec + 0.14f)
                        {
                            shotEarly = true;
                            string fname = $"{rec.petId}_{rec.skillId}_01_strike1.png";
                            SaveFrame(Path.Combine(_framesDir, fname));
                            rec.capturedFrames.Add(fname);
                        }
                        if (!shotMid && rec.attackVfxSpawned >= Math.Max(2, rec.expectedHits - 1) && elapsed >= rec.lastAttackVfxSec + 0.12f)
                        {
                            shotMid = true;
                            string fname = $"{rec.petId}_{rec.skillId}_02_mid.png";
                            SaveFrame(Path.Combine(_framesDir, fname));
                            rec.capturedFrames.Add(fname);
                        }
                        if (!shotEnd && rec.damagePopupsSpawned >= rec.expectedHits)
                        {
                            shotEnd = true;
                            string fname = $"{rec.petId}_{rec.skillId}_03_finisher.png";
                            SaveFrame(Path.Combine(_framesDir, fname));
                            rec.capturedFrames.Add(fname);
                        }

                        bool busy = busyField != null && (bool)busyField.GetValue(bv);
                        if (!busy && elapsed > 0.50f) break;
                    }

                    // 兜底：若某阶段未触发（例如 BEFORE 重力技合并为1段飘字），补拍尾帧
                    if (!shotEnd)
                    {
                        string fname = $"{rec.petId}_{rec.skillId}_03_finisher.png";
                        SaveFrame(Path.Combine(_framesDir, fname));
                        rec.capturedFrames.Add(fname);
                    }

                    rec.castDurationSec = (float)Math.Round(elapsed, 3);
                    report.skills.Add(rec);
                    Debug.Log($"[SkillStudy] {rec.petId} {rec.petName}「{rec.skillName}」 expected={rec.expectedHits} atkVfx={rec.attackVfxSpawned} impacts={rec.impactVfxSpawned} dmgPopups={rec.damagePopupsSpawned} synced={rec.syncedDamagePopups} sprites=[{string.Join(",", rec.attackSprites)}]");

                    // 等残留粒子完全淡出后再测下一只
                    yield return new WaitForSecondsRealtime(0.45f);
                }
            }

            string jsonPath = Path.Combine(_outDir, "study_report.json");
            File.WriteAllText(jsonPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[SkillStudy] 全部 10 只多段技能采集完毕 -> {jsonPath}");
            yield return null;
            Application.Quit(0);
        }

        private static int CountExpectedEnemyHits(SkillDef s)
        {
            if (s?.Effects == null) return 0;
            int total = 0;
            for (int i = 0; i < s.Effects.Count; i++)
            {
                var e = s.Effects[i];
                if (e.Kind == "multiHit") total += Math.Max(1, e.Hits);
                else if (e.Kind == "damage" || e.Kind == "gravity") total += 1;
            }
            return total;
        }

        private static bool IsAttackVfxName(string nm)
        {
            return nm == "AaaProjMain" || nm == "AaaBeam" || nm == "AaaBolt" || nm == "AaaEarthSpire" || nm == "GravityCrushOrb";
        }

        private static bool IsImpactVfxName(string nm)
        {
            return nm == "AaaImpact" || nm == "HitCoreFlash" || nm == "FxSheet4x4";
        }

        private static bool HasActiveAttackOrImpactVfx(Transform vfxLayer)
        {
            if (vfxLayer == null) return false;
            for (int i = 0; i < vfxLayer.childCount; i++)
            {
                var ch = vfxLayer.GetChild(i);
                if (!ch.gameObject.activeSelf) continue;
                string nm = ch.name;
                if (IsAttackVfxName(nm) || IsImpactVfxName(nm)) return true;
            }
            return false;
        }

        private static void SnapshotExisting(Transform root, HashSet<int> a, HashSet<int> b)
        {
            if (root == null) return;
            for (int i = 0; i < root.childCount; i++)
            {
                var ch = root.GetChild(i);
                if (!ch.gameObject.activeSelf) continue;
                int id = ch.gameObject.GetInstanceID();
                a?.Add(id);
                b?.Add(id);
            }
        }

        private static Transform FindDescendantByName(Transform root, string targetName)
        {
            if (root == null) return null;
            if (root.name == targetName) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDescendantByName(root.GetChild(i), targetName);
                if (found != null) return found;
            }
            return null;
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
