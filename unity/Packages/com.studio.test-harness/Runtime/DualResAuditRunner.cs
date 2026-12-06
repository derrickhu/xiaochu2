using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Studio.TestHarness
{
    /// <summary>
    /// 通用全界面巡检与双分辨率实机采图执行器（v2.2：支持动画活力双帧差值 + ArtStyleProfile + 纸娃娃贴合采样 + L3 引导闭环契约 + 100% 向下兼容 v1.0 驱动）：
    /// 挂载到任意实现 IGameAuditDriver / IAestheticAuditDriver 的游戏即可一键输出：
    /// - 全页面/全弹窗真实渲染 PNG 截图
    /// - L1+L2+L3 确定性 UI 布局/文字/缺字/主视觉遮挡/安全区/贴图/孤儿断行/对比度/体验体检报告（audit_report.json）
    /// - 实机战斗动画活力双帧像素差值遥测（防静态木桩怪/冻帧漏网）
    /// - 运行期 Console 报错与帧率/内存遥测
    /// </summary>
    public sealed class DualResAuditRunner : MonoBehaviour
    {
        private IGameAuditDriver _driver;
        private string _outputDir;
        private string _profileName;
        private bool _simulateCapsule;
        private string _activeScreenId = "boot";
        private readonly List<ConsoleLogEntry> _allConsoleErrors = new List<ConsoleLogEntry>();
        private readonly List<ConsoleLogEntry> _currentScreenErrors = new List<ConsoleLogEntry>();

        public static bool HasCliAuditFlag(out string outputDir, out string profileName, out bool simulateCapsule)
        {
            outputDir = null;
            profileName = "std_9x16";
            simulateCapsule = false;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-studio-audit" && i + 1 < args.Length)
                {
                    outputDir = args[i + 1];
                }
                else if (args[i] == "-audit-profile" && i + 1 < args.Length)
                {
                    profileName = args[i + 1];
                }
                else if (args[i] == "-audit-capsule" && i + 1 < args.Length)
                {
                    simulateCapsule = args[i + 1] == "1" || args[i + 1].Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            return !string.IsNullOrWhiteSpace(outputDir);
        }

        public static DualResAuditRunner StartAudit(
            IGameAuditDriver driver,
            string outputDir,
            string profileName,
            bool simulateCapsule)
        {
            var go = new GameObject("StudioDualResAuditRunner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<DualResAuditRunner>();
            runner._driver = driver;
            runner._outputDir = outputDir;
            runner._profileName = string.IsNullOrEmpty(profileName) ? "default" : profileName;
            runner._simulateCapsule = simulateCapsule;
            return runner;
        }

        private void Awake()
        {
            Application.runInBackground = true;
            Application.logMessageReceived += OnLogReceived;
        }

        private void OnDestroy()
        {
            Application.logMessageReceived -= OnLogReceived;
        }

        private void OnLogReceived(string condition, string stackTrace, LogType type)
        {
            if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
            var entry = new ConsoleLogEntry
            {
                screenId = _activeScreenId,
                logType = type.ToString(),
                condition = condition ?? "",
                stackTrace = stackTrace ?? "",
            };
            _allConsoleErrors.Add(entry);
            _currentScreenErrors.Add(entry);
        }

        private void Start()
        {
            StartCoroutine(RunAuditRoutine());
        }

        private IEnumerator RunAuditRoutine()
        {
            Directory.CreateDirectory(_outputDir);
            string shotsDir = Path.Combine(_outputDir, "raw");
            Directory.CreateDirectory(shotsDir);

            float designW = 1080f;
            float designH = 1920f;
            ArtStyleProfile artStyle = new ArtStyleProfile
            {
                styleName = "legacy_default",
                minBareTextContrast = 2.65f,
                minLargeTextContrast = 2.35f,
            };
            if (_driver is IAestheticAuditDriver aestheticDriver)
            {
                if (aestheticDriver.DesignWidth > 100f) designW = aestheticDriver.DesignWidth;
                if (aestheticDriver.DesignHeight > 100f) designH = aestheticDriver.DesignHeight;
                artStyle = aestheticDriver.GetArtStyleProfile() ?? new ArtStyleProfile();
            }

            Debug.Log($"[StudioAudit] 启动 v2.2 四层审美与体验巡检 profile={_profileName} screen={Screen.width}x{Screen.height} design={designW:0}x{designH:0} capsule={_simulateCapsule} style={artStyle.styleName}");

            yield return _driver.WaitUntilGameReady();

            // 全面屏模式按 iPhone 14/15/16 Pro 真实微信右上角胶囊底边（~8.4% 物理屏高）下发顶安全区
            float capsuleBottomPx = _simulateCapsule ? Screen.height * 0.084f : 0f;
            _driver.ConfigureResolutionProfile(_profileName, _simulateCapsule, capsuleBottomPx);

            for (int f = 0; f < 4; f++) yield return null;

            var report = new AuditReport
            {
                harnessVersion = "2.2.0",
                projectName = _driver.ProjectName,
                profileName = _profileName,
                timestampUtc = DateTime.UtcNow.ToString("o"),
                screenWidth = Screen.width,
                screenHeight = Screen.height,
                designWidth = designW,
                designHeight = designH,
                simulateWeChatCapsule = _simulateCapsule,
                artStyle = artStyle,
            };

            var scenarios = _driver.BuildScenarios();
            for (int i = 0; i < scenarios.Count; i++)
            {
                var sc = scenarios[i];
                _activeScreenId = sc.Id;
                _currentScreenErrors.Clear();

                Debug.Log($"[StudioAudit] ({i + 1}/{scenarios.Count}) 进入场景: {sc.Id} ({sc.Label})");

                if (sc.EnterRoutine != null)
                {
                    yield return StartCoroutine(SafeRunRoutine(sc.EnterRoutine(), sc.Id));
                }

                // 等待布局稳定并采集帧耗时遥测
                int settleFrames = Mathf.Max(4, sc.SettleFrames);
                float sumMs = 0f;
                float maxMs = 0f;
                int sampleCount = 0;

                for (int f = 0; f < settleFrames; f++)
                {
                    yield return null;
                    if (f >= 2)
                    {
                        float dtMs = Time.unscaledDeltaTime * 1000f;
                        sumMs += dtMs;
                        if (dtMs > maxMs) maxMs = dtMs;
                        sampleCount++;
                    }
                }

                if (sc.ExtraWaitSec > 0f)
                {
                    float deadline = Time.realtimeSinceStartup + sc.ExtraWaitSec;
                    while (Time.realtimeSinceStartup < deadline)
                    {
                        yield return null;
                        float dtMs = Time.unscaledDeltaTime * 1000f;
                        sumMs += dtMs;
                        if (dtMs > maxMs) maxMs = dtMs;
                        sampleCount++;
                    }
                }

                yield return new WaitForEndOfFrame();

                var config = new UiAuditConfig
                {
                    PhoneRoot = _driver.ResolvePhoneRoot(),
                    DesignWidth = designW,
                    DesignHeight = designH,
                    SimulateWeChatCapsule = _simulateCapsule,
                    IsGameplayStage = sc.IsGameplayStage,
                    IsFtueStart = sc.IsFtueStart,
                    IsLoadingScreen = sc.IsLoadingScreen,
                    EnforceNoDebugUi = true,
                };

                var screenResult = UiLayoutAuditor.AuditCurrentScreen(
                    sc.Id,
                    sc.Label,
                    config,
                    _currentScreenErrors);

                // v2.2 L2.5 角色纸娃娃部位贴合采样（供 Python 精确紧致 Alpha 校验 + 4× 局部特写拼图）
                if (sc.ResolveRigChecks != null)
                {
                    try
                    {
                        var rigSpecs = sc.ResolveRigChecks();
                        if (rigSpecs != null)
                        {
                            for (int r = 0; r < rigSpecs.Count; r++)
                            {
                                var sample = UiLayoutAuditor.CaptureRigAttachmentSample(rigSpecs[r]);
                                if (sample != null) screenResult.rigChecks.Add(sample);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[StudioAudit] 角色部位采样异常 ({sc.Id}): {ex.Message}");
                    }
                }

                // v2.2 L3 引导/红点/交互落地契约断言（抓死路引导、空界面、假红点）
                if (sc.VerifyFlowContract != null)
                {
                    try
                    {
                        var flowIssues = sc.VerifyFlowContract();
                        if (flowIssues != null)
                        {
                            for (int fi = 0; fi < flowIssues.Count; fi++)
                            {
                                var iss = flowIssues[fi];
                                if (iss == null) continue;
                                iss.screenId = sc.Id;
                                iss.id = $"{sc.Id}#{screenResult.issues.Count + 1}";
                                screenResult.issues.Add(iss);
                                if (iss.severity == "P0") screenResult.p0Count++;
                                else if (iss.severity == "P1") screenResult.p1Count++;
                                else screenResult.p2Count++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[StudioAudit] 交互契约校验异常 ({sc.Id}): {ex.Message}");
                    }
                }

                screenResult.isGameplayStage = sc.IsGameplayStage;
                screenResult.isFtueStart = sc.IsFtueStart;
                screenResult.stageViewportBox = sc.StageViewportBox;
                screenResult.avgFrameMs = sampleCount > 0 ? sumMs / sampleCount : 0f;
                screenResult.maxFrameMs = maxMs;
                screenResult.managedMemoryKb = GC.GetTotalMemory(false) / 1024L;

                // 截取真实渲染帧（包含 ScreenSpaceOverlay Canvas）
                string shotName = $"{i + 1:00}_{sc.Id}.png";
                string shotFullPath = Path.Combine(shotsDir, shotName);
                Texture2D texA = null;
                Texture2D texB = null;
                try
                {
                    texA = ScreenCapture.CaptureScreenshotAsTexture();
                    if (texA != null)
                    {
                        screenResult.captureWidth = texA.width;
                        screenResult.captureHeight = texA.height;
                        byte[] png = texA.EncodeToPNG();
                        File.WriteAllBytes(shotFullPath, png);
                        screenResult.screenshotFile = Path.Combine("raw", shotName);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[StudioAudit] 截屏失败 ({sc.Id}): {ex.Message}");
                }

                // L3 动态活力检测：若标注 CheckMotionVitality，间隔 0.35s 采第二帧比对舞台区真实动画变化
                if (sc.CheckMotionVitality && texA != null)
                {
                    float wait = Mathf.Clamp(sc.MotionSampleDelaySec, 0.18f, 0.80f);
                    float until = Time.realtimeSinceStartup + wait;
                    while (Time.realtimeSinceStartup < until)
                        yield return null;
                    yield return new WaitForEndOfFrame();

                    try
                    {
                        texB = ScreenCapture.CaptureScreenshotAsTexture();
                        if (texB != null && texB.width == texA.width && texB.height == texA.height)
                        {
                            screenResult.motionVitalityChecked = true;
                            screenResult.motionDeltaScore = ComputeStageMotionDelta(texA, texB, sc.StageViewportBox);
                            if (screenResult.motionDeltaScore < 0.005f)
                            {
                                int idx = screenResult.issues.Count + 1;
                                screenResult.issues.Add(new AuditIssue
                                {
                                    id = $"{sc.Id}#{idx}",
                                    severity = "P1",
                                    code = "STAGE_FROZEN_ANIMATION",
                                    category = "experience",
                                    screenId = sc.Id,
                                    message = $"战斗舞台连续 {wait:0.00}s 像素变化仅 {screenResult.motionDeltaScore * 100f:0.00}%，疑似角色/怪物僵直或缺少动态生命力",
                                    nodePath = "BattleStage",
                                    detail = "真实商业游戏主舞台应具备持续呼吸/走动/粒子/打击反馈动画",
                                    box = sc.StageViewportBox,
                                });
                                screenResult.p1Count++;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.LogError($"[StudioAudit] 活力第二帧检测失败 ({sc.Id}): {ex.Message}");
                    }
                }

                if (texA != null) Destroy(texA);
                if (texB != null) Destroy(texB);

                report.screens.Add(screenResult);
                report.totalScreens++;
                report.totalP0 += screenResult.p0Count;
                report.totalP1 += screenResult.p1Count;
                report.totalP2 += screenResult.p2Count;

                Debug.Log(
                    $"[StudioAudit] 完成 {sc.Id}: P0={screenResult.p0Count} P1={screenResult.p1Count} P2={screenResult.p2Count} " +
                    $"(texts={screenResult.inspectedTexts}, btns={screenResult.inspectedButtons}, imgs={screenResult.inspectedImages}, " +
                    $"redDots={screenResult.activeRedDotCount}, fontTiers={screenResult.distinctFontSizes}, motion={screenResult.motionDeltaScore:0.000}, scope={screenResult.activeScopePath})");

                if (sc.ExitRoutine != null)
                {
                    yield return StartCoroutine(SafeRunRoutine(sc.ExitRoutine(), sc.Id + ":exit"));
                    yield return null;
                    yield return null;
                }
            }

            report.consoleErrors.AddRange(_allConsoleErrors);
            report.consoleErrorCount = _allConsoleErrors.Count;

            string jsonPath = Path.Combine(_outputDir, "audit_report.json");
            File.WriteAllText(jsonPath, JsonUtility.ToJson(report, true));
            Debug.Log($"[StudioAudit] 巡检完成！总计 screens={report.totalScreens}, P0={report.totalP0}, P1={report.totalP1}, P2={report.totalP2}, consoleErr={report.consoleErrorCount} -> {jsonPath}");

            if (!Application.isEditor)
            {
                Application.Quit(0);
            }
        }

        private static float ComputeStageMotionDelta(Texture2D a, Texture2D b, NormalizedRect roi)
        {
            int w = a.width;
            int h = a.height;
            Color32[] pa = a.GetPixels32();
            Color32[] pb = b.GetPixels32();

            int x0 = Mathf.Clamp(Mathf.RoundToInt(roi.x * w), 0, w - 1);
            int x1 = Mathf.Clamp(Mathf.RoundToInt((roi.x + roi.w) * w), x0 + 1, w);
            // Texture2D y=0 is bottom, NormalizedRect y=0 is top
            int y1 = Mathf.Clamp(Mathf.RoundToInt((1f - roi.y) * h), 1, h);
            int y0 = Mathf.Clamp(Mathf.RoundToInt((1f - (roi.y + roi.h)) * h), 0, y1 - 1);

            int stepX = Mathf.Max(1, (x1 - x0) / 80);
            int stepY = Mathf.Max(1, (y1 - y0) / 60);
            double sum = 0.0;
            int count = 0;
            for (int y = y0; y < y1; y += stepY)
            {
                int row = y * w;
                for (int x = x0; x < x1; x += stepX)
                {
                    int idx = row + x;
                    Color32 ca = pa[idx];
                    Color32 cb = pb[idx];
                    sum += (Math.Abs(ca.r - cb.r) + Math.Abs(ca.g - cb.g) + Math.Abs(ca.b - cb.b)) / (3.0 * 255.0);
                    count++;
                }
            }
            return count > 0 ? (float)(sum / count) : 0f;
        }

        private static IEnumerator SafeRunRoutine(IEnumerator routine, string tag)
        {
            while (true)
            {
                bool moved;
                try
                {
                    moved = routine.MoveNext();
                }
                catch (Exception ex)
                {
                    Debug.LogError($"[StudioAudit] 场景协程异常 ({tag}): {ex}");
                    yield break;
                }
                if (!moved) yield break;
                yield return routine.Current;
            }
        }
    }
}
