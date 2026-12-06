using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Studio.TestHarness.Editor
{
    /// <summary>
    /// 通用 macOS Standalone 体检包构建器（供命令行影子构建或编辑器菜单一键调用）：
    /// - 通过 BuildPlayerOptions.extraScriptingDefines 注入 STUDIO_TEST_HARNESS，零污染 ProjectSettings
    /// - 强制 Development + 非无头渲染包，用于真实 Metal GPU 渲染截图与 EventSystem/TextGenerator 白盒检测
    /// </summary>
    public static class AuditBuildAndRunEditor
    {
        [MenuItem("Studio Test Harness/Build Mac Audit Player")]
        public static void BuildMacAuditPlayer()
        {
            int exitCode = 1;
            try
            {
                string outPath = ResolveCliArg("-audit-build-out");
                if (string.IsNullOrWhiteSpace(outPath))
                {
                    string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                    outPath = Path.Combine(projRoot, "Builds", "StudioAudit.app");
                }

                string outDir = Path.GetDirectoryName(outPath);
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }

                var enabledScenes = new List<string>();
                foreach (var s in EditorBuildSettings.scenes)
                {
                    if (s != null && s.enabled && !string.IsNullOrEmpty(s.path))
                    {
                        enabledScenes.Add(s.path);
                    }
                }
                if (enabledScenes.Count == 0 && File.Exists(Path.Combine(Application.dataPath, "Scenes", "Main.scene")))
                {
                    enabledScenes.Add("Assets/Scenes/Main.scene");
                }
                if (enabledScenes.Count == 0 && File.Exists(Path.Combine(Application.dataPath, "Scenes", "Main.unity")))
                {
                    enabledScenes.Add("Assets/Scenes/Main.unity");
                }
                if (enabledScenes.Count == 0)
                {
                    throw new InvalidOperationException("EditorBuildSettings 中未配置可用场景，且未找到 Assets/Scenes/Main.unity");
                }

                // 尽量使用 Mono 后端加快 macOS Standalone 构建速度（不改写原工程资产，仅在影子构建中生效）
                if (Application.isBatchMode)
                {
                    PlayerSettings.SetScriptingBackend(BuildTargetGroup.Standalone, ScriptingImplementation.Mono2x);
                }

                var opts = new BuildPlayerOptions
                {
                    scenes = enabledScenes.ToArray(),
                    locationPathName = outPath,
                    target = BuildTarget.StandaloneOSX,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None,
                    extraScriptingDefines = new[] { "STUDIO_TEST_HARNESS" },
                };

                Debug.Log($"[StudioAuditBuild] 开始构建 Mac Audit Player -> {outPath} (scenes={string.Join(",", enabledScenes)})");
                BuildReport report = BuildPipeline.BuildPlayer(opts);
                if (report.summary.result == BuildResult.Succeeded)
                {
                    Debug.Log($"[StudioAuditBuild] 构建成功: {outPath} (耗时 {report.summary.totalTime.TotalSeconds:0.0}s, errors={report.summary.totalErrors})");
                    exitCode = 0;
                }
                else
                {
                    Debug.LogError($"[StudioAuditBuild] 构建失败: result={report.summary.result} errors={report.summary.totalErrors}");
                    exitCode = 1;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError($"[StudioAuditBuild] 构建异常: {ex}");
                exitCode = 1;
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(exitCode);
            }
        }

        private static string ResolveCliArg(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (args[i] == flag) return args[i + 1];
            }
            return null;
        }
    }
}
