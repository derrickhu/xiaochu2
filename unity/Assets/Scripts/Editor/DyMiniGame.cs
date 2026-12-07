using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PetTower.Editor
{
    /// <summary>
    /// 灵宠消消塔 2 抖音小游戏一键导出器（适配团结引擎 2022.3 + 字节跳动官方 com.bytedance.starksdk TTSDK）：
    /// - 命令行：-buildTarget WeixinMiniGame -executeMethod PetTower.Editor.DyMiniGame.Export
    /// - 影子目录自动剥离 com.qq.weixin.minigame 与 WX-WASM-SDK-V2，挂载字节官方 com.bytedance.starksdk，绝不污染微信工程
    /// - 复用团结引擎内置 MiniGame（IL2CPP/WASM）编译管线，无需额外安装 WebGLSupport
    /// - 自动注入 DOUYIN_MINIGAME 宏、固定自定义 Shader 防裁剪、对接全渠道共享 CDN (petTower/unity_wx/)
    /// - 导出后同步 share_default.jpg 并执行 scripts/patch-unity-dy-export.py（印刻版本号封面、usePrivacyCheck 与 AppID 校验）
    /// </summary>
    public static class DyMiniGame
    {
        public const string DouyinAppId = "tt64d6126bfab7cc5502";
        public const string ProjectName = "灵宠消消塔";
        // 全工作室「一款游戏一套共享 CDN」铁律：微信 (.bin.txt) 与抖音 (.bin.br) 首包按 MD5 哈希文件名天然共存于同一 CDN 根路径；尾斜杠兼容 DATA_CDN + dataFileSubPrefix + filename
        public const string UnitySharedCdnUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx/";
        public const string UnitySharedCdnHost = "726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la";

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        private static string OutputRoot => Path.Combine(ProjectRoot, "douyin-minigame");

        /// <summary>
        /// 第一步预切团结引擎 MiniGame 子平台至 DouYin (MiniGameBuildSubtarget.DouYin = 3)，
        /// 使下次启动团结时 Package Manager 正式注册 com.bytedance.starksdk（避免 -buildTarget WeixinMiniGame 强锁 WeChat=0）。
        /// </summary>
        public static void PrepareDouyinSubtarget()
        {
            try
            {
                var group = (BuildTargetGroup)Enum.Parse(typeof(BuildTargetGroup), "MiniGame");
                var target = (BuildTarget)Enum.Parse(typeof(BuildTarget), "MiniGame");
                var eubs = typeof(EditorUserBuildSettings);
                var setSub = eubs.GetMethod("SetSelectedSubtargetFor", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (setSub != null)
                {
                    setSub.Invoke(null, new object[] { target, 3 }); // MiniGameBuildSubtarget.DouYin = 3
                    Debug.Log("[PetTower][抖音] SetSelectedSubtargetFor(MiniGame, DouYin=3) 已设置");
                }
                var switchSub = eubs.GetMethod("SwitchActiveBuildTargetAndSubtargetNoCheck", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (switchSub != null)
                {
                    var ps = switchSub.GetParameters();
                    if (ps.Length == 3)
                    {
                        object subArg = ps[2].ParameterType.IsEnum ? Enum.ToObject(ps[2].ParameterType, 3) : (object)3;
                        switchSub.Invoke(null, new object[] { group, target, subArg });
                        Debug.Log("[PetTower][抖音] SwitchActiveBuildTargetAndSubtargetNoCheck(MiniGame, DouYin=3) 完成");
                    }
                }
                else
                {
                    EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
                }

                // 同步写入 PlayerSettings.SetActiveSubplatform / activeSubplatform
                var setAct = typeof(PlayerSettings).GetMethod("SetActiveSubplatform", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (setAct != null)
                {
                    var ps = setAct.GetParameters();
                    if (ps.Length == 1)
                    {
                        object arg0 = ps[0].ParameterType.IsEnum ? Enum.ToObject(ps[0].ParameterType, 3) : (object)3;
                        setAct.Invoke(null, new[] { arg0 });
                        Debug.Log("[PetTower][抖音] PlayerSettings.SetActiveSubplatform(3) 完成");
                    }
                }
                AssetDatabase.SaveAssets();
            }
            catch (Exception ex)
            {
                Debug.LogError("[PetTower][抖音] PrepareDouyinSubtarget 异常: " + ex);
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [MenuItem("PetTower/Douyin/导出抖音小游戏")]
        public static void Export()
        {
            int code = 1;
            try
            {
                ActivateDouyinMiniGameTarget();
                EnsureAlwaysIncludedShaders();

                Debug.Log($"[PetTower][抖音] 开始通过字节官方 TTSDK 导出抖音小游戏（appId={DouyinAppId}, bundleVersion={PlayerSettings.bundleVersion}）...");

                bool exported = InvokeTtsdkBuildForTuanjie(OutputRoot);
                if (!exported)
                {
                    Debug.LogError(
                        "[PetTower][抖音] 未检测到字节跳动官方 com.bytedance.starksdk (TTSDK) 或 BuildForTuanjie 导出失败。\n" +
                        "请运行 npm run unity:release-dy（自动通过 ensure_ttsdk.mjs 挂载官方 com.bytedance.starksdk）。");
                }

                if (exported && Directory.Exists(OutputRoot))
                {
                    CopyShareThumbnail(OutputRoot);
                    ApplyPostExportPatch();
                    code = VerifyOutput(OutputRoot) ? 0 : 1;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[PetTower][抖音] 导出异常：" + ex);
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
            }
        }

        private static void ActivateDouyinMiniGameTarget()
        {
            BuildTargetGroup group = BuildTargetGroup.WebGL;
            BuildTarget target = BuildTarget.WebGL;
            bool useMiniGame = false;
            try
            {
                group = (BuildTargetGroup)Enum.Parse(typeof(BuildTargetGroup), "MiniGame");
                target = (BuildTarget)Enum.Parse(typeof(BuildTarget), "WeixinMiniGame");
                useMiniGame = true;
            }
            catch
            {
                // Fallback for non-Tuanjie Unity Editor with WebGLSupport
            }

            if (EditorUserBuildSettings.activeBuildTarget != target)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(group, target))
                    Debug.LogWarning($"[PetTower][抖音] SwitchActiveBuildTarget({group}, {target}) 返回 false");
            }

            // 清除旧微信/其它渠道宏，严格只注入 DOUYIN_MINIGAME
            void PatchDefines(BuildTargetGroup g)
            {
                try
                {
                    string raw = PlayerSettings.GetScriptingDefineSymbolsForGroup(g) ?? "";
                    var defs = raw
                        .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                        .Select(s => s.Trim())
                        .Where(s => !string.Equals(s, "WECHAT_WASM_SDK", StringComparison.OrdinalIgnoreCase)
                                 && !string.Equals(s, "KUAISHOU_MINIGAME", StringComparison.OrdinalIgnoreCase)
                                 && !string.Equals(s, "TAPTAP_MINIGAME", StringComparison.OrdinalIgnoreCase)
                                 && !string.Equals(s, "HUAWEI_QUICKGAME", StringComparison.OrdinalIgnoreCase))
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                    if (!defs.Contains("DOUYIN_MINIGAME")) defs.Add("DOUYIN_MINIGAME");
                    PlayerSettings.SetScriptingDefineSymbolsForGroup(g, string.Join(";", defs));
                }
                catch { /* ignore unsupported group */ }
            }

            PatchDefines(group);
            if (useMiniGame) PatchDefines(BuildTargetGroup.WebGL);

            // 字节 TTSDK 强制要求 MiniGame ScriptingBackend 为 IL2CPP
            try
            {
                PlayerSettings.SetScriptingBackend(group, ScriptingImplementation.IL2CPP);
            }
            catch { /* ignore */ }

            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.companyName = "Luckygua";
            PlayerSettings.productName = "PetTower2";
            if (string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion))
                PlayerSettings.bundleVersion = "2.20.0";
        }

        private static void EnsureAlwaysIncludedShaders()
        {
            string[] shaderPaths =
            {
                "Assets/Resources/Shaders/PetTowerUiAdditive.shader",
                "Assets/Resources/Shaders/PetTowerUiFlash.shader",
                "Assets/Resources/Shaders/PetTowerSpriteBend.shader",
                "Assets/Resources/Shaders/PetTowerFxUber.shader",
                "Assets/Resources/Shaders/PetTowerVolumetricShield.shader",
            };
            var gfx = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (gfx == null || gfx.Length == 0) return;

            var so = new SerializedObject(gfx[0]);
            var prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null) return;

            bool changed = false;
            foreach (var sp in shaderPaths)
            {
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(sp);
                if (shader == null) continue;
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == shader)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = shader;
                    changed = true;
                }
            }
            if (changed)
            {
                so.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.SaveAssets();
                Debug.Log("[PetTower][抖音] 已将自定义 Shader 固定至 AlwaysIncludedShaders");
            }
        }

        /// <summary>
        /// 通过反射配置字节官方 TTSDK.Tool.StarkBuilderSettings 并调用 TTSDK.Tool.API.BuildManager.BuildForTuanjie。
        /// </summary>
        private static bool InvokeTtsdkBuildForTuanjie(string outDir)
        {
            var settingsType = FindType("TTSDK.Tool.StarkBuilderSettings")
                ?? FindTypeBySimpleName("StarkBuilderSettings");
            var buildMgrType = FindType("TTSDK.Tool.API.BuildManager")
                ?? FindTypeBySimpleName("BuildManager", "ttsdk");
            if (settingsType == null || buildMgrType == null)
            {
                Debug.LogError($"[PetTower][抖音] 未找到 StarkBuilderSettings / TTSDK.Tool.API.BuildManager (settings={settingsType?.FullName}, mgr={buildMgrType?.FullName})");
                return false;
            }
            Debug.Log($"[PetTower][抖音] 命中字节官方构建引擎: settings={settingsType.FullName}, mgr={buildMgrType.FullName}");

            // 1. 加载并写入 StarkBuilderSettings（严格对齐 DouYinSubplatformInterface.SyncBuildSettingsToStark；兼容可选参数）
            var loadMethod = settingsType.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == "LoadSettings")
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
            object starkSettings = InvokeWithDefaults(loadMethod, null);
            if (starkSettings == null)
            {
                Debug.LogError("[PetTower][抖音] StarkBuilderSettings.LoadSettings() 返回 null");
                return false;
            }

            // 强制关闭开发调试构建标记，杜绝导出包泄漏 player-connection-ip 与调试弹窗
            EditorUserBuildSettings.development = false;
            EditorUserBuildSettings.allowDebugging = false;

            SetMember(starkSettings, "appId", DouyinAppId);
            SetMember(starkSettings, "CDN", UnitySharedCdnUrl);
            SetMember(starkSettings, "wasmMemorySize", 256);
            SetMember(starkSettings, "needCompress", true);
            SetMember(starkSettings, "profiling", false);
            SetMember(starkSettings, "EnableProfiling", false);
            SetMember(starkSettings, "iOSPerformancePlus", false);
            SetMember(starkSettings, "clearStreamingAssets", false);
            SetMember(starkSettings, "isOldBuildFormat", false);
            SetMember(starkSettings, "enableEmscriptenGlx", false);
            SetMember(starkSettings, "dataFileSubPrefix", "");
            SetMember(starkSettings, "urlCacheList", new[] { UnitySharedCdnHost });
            SetMember(starkSettings, "dontCacheFileNames", new[] { "json" });
            SetEnumMember(starkSettings, "orientation", 0); // Portrait
            SetEnumMember(starkSettings, "dataLoadType", 0); // DataLoadType.CDN (首包走共享 CloudBase CDN，防止超抖音代码包上限)
            SetEnumMember(starkSettings, "framework", 0); // WasmSubFramework.MiniGame if present

            var saveMethod = settingsType.GetMethods(BindingFlags.Public | BindingFlags.Instance)
                .Where(m => m.Name == "Save")
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
            InvokeWithDefaults(saveMethod, starkSettings);
            Debug.Log($"[PetTower][抖音] 已配置 StarkBuilderSettings: appId={DouyinAppId}, CDN={UnitySharedCdnUrl}, dataLoadType=CDN, needCompress=true");

            Directory.CreateDirectory(outDir);
            var playerSettings = AssetDatabase.LoadAssetAtPath<PlayerSettings>("ProjectSettings/ProjectSettings.asset");

            // 2. 调用 TTSDK.Tool.API.BuildManager.BuildForTuanjie(string buildPath, PlayerSettings playerSettings, ...)
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
            var buildMethod = buildMgrType.GetMethods(flags)
                .Where(m => m.Name == "BuildForTuanjie")
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
            if (buildMethod != null)
            {
                var pCount = buildMethod.GetParameters().Length;
                object res = pCount >= 2
                    ? InvokeWithDefaults(buildMethod, null, outDir, playerSettings)
                    : InvokeWithDefaults(buildMethod, null, outDir);
                string resStr = res?.ToString() ?? "";
                Debug.Log($"[PetTower][抖音] BuildForTuanjie 返回: {(string.IsNullOrEmpty(resStr) ? "<empty>" : resStr)}");
                return !string.IsNullOrEmpty(resStr) && Directory.Exists(outDir);
            }

            Debug.LogError("[PetTower][抖音] TTSDK.Tool.API.BuildManager 上未找到 BuildForTuanjie 方法");
            return false;
        }

        private static string ResolveMiniGameDir(string outDir)
        {
            string ttSub = Path.Combine(outDir, "tt-minigame");
            if (File.Exists(Path.Combine(ttSub, "game.js"))) return ttSub;
            string miniSub = Path.Combine(outDir, "minigame");
            if (File.Exists(Path.Combine(miniSub, "game.js"))) return miniSub;
            return outDir;
        }

        private static void CopyShareThumbnail(string outDir)
        {
            string src = Path.Combine(Application.dataPath, "Resources/Art/images/share/share_default.jpg");
            if (!File.Exists(src)) return;
            string targetRoot = ResolveMiniGameDir(outDir);
            string dstDir = Path.Combine(targetRoot, "images", "share");
            Directory.CreateDirectory(dstDir);
            File.Copy(src, Path.Combine(dstDir, "share_default.jpg"), true);
            Debug.Log($"[PetTower][抖音] 已同步分享封面至 {Path.GetFileName(targetRoot)}/images/share/share_default.jpg");
        }

        private static void ApplyPostExportPatch()
        {
            string[] candidates =
            {
                Path.GetFullPath(Path.Combine(ProjectRoot, "..", "scripts", "patch-unity-dy-export.py")),
                Path.GetFullPath(Path.Combine(ProjectRoot, "scripts", "patch-unity-dy-export.py")),
            };
            string script = candidates.FirstOrDefault(File.Exists);
            if (string.IsNullOrEmpty(script))
            {
                Debug.LogWarning("[PetTower][抖音] 未找到 scripts/patch-unity-dy-export.py，跳过导出后补丁");
                return;
            }
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = File.Exists("/usr/bin/python3") ? "/usr/bin/python3" : "python3",
                Arguments = $"\"{script}\" \"{ProjectRoot}\"",
                WorkingDirectory = ProjectRoot,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                if (p == null) return;
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                if (!string.IsNullOrEmpty(stdout)) Debug.Log("[PetTower][抖音] " + stdout.Trim());
                if (p.ExitCode != 0) Debug.LogError("[PetTower][抖音] 导出后补丁失败：" + stderr);
            }
        }

        private static bool VerifyOutput(string outDir)
        {
            string targetRoot = ResolveMiniGameDir(outDir);
            string projCfg = Path.Combine(targetRoot, "project.config.json");
            string gameJson = Path.Combine(targetRoot, "game.json");
            string gameJs = Path.Combine(targetRoot, "game.js");
            bool okProj = File.Exists(projCfg) && File.ReadAllText(projCfg).Contains(DouyinAppId);
            string gjText = File.Exists(gameJson) ? File.ReadAllText(gameJson) : "";
            bool okGame = gjText.Contains("usePrivacyCheck") && gjText.Contains("data-package")
                && File.Exists(Path.Combine(targetRoot, "data-package", "game.js"));
            bool okJs = File.Exists(gameJs) && File.ReadAllText(gameJs).Contains(UnitySharedCdnUrl);
            Debug.Log($"[PetTower][抖音] 产物自检({Path.GetFileName(targetRoot)}): project.config.json(appId)={okProj}, game.json(privacy+dataPkg)={okGame}, game.js(sharedCdn)={okJs}");
            return okProj && okGame && okJs;
        }

        private static Type FindType(string fullName)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(fullName);
                if (t != null) return t;
            }
            return null;
        }

        private static Type FindTypeBySimpleName(string simpleName, string asmHint = null)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (!string.IsNullOrEmpty(asmHint) && asm.GetName().Name.IndexOf(asmHint, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                Type[] types;
                try { types = asm.GetTypes(); } catch { continue; }
                foreach (var t in types)
                {
                    if (string.Equals(t.Name, simpleName, StringComparison.Ordinal)) return t;
                }
            }
            return null;
        }

        private static object InvokeWithDefaults(MethodInfo method, object target, params object[] provided)
        {
            if (method == null) return null;
            var ps = method.GetParameters();
            var args = new object[ps.Length];
            for (int i = 0; i < ps.Length; i++)
            {
                if (provided != null && i < provided.Length)
                    args[i] = provided[i];
                else if (ps[i].HasDefaultValue)
                    args[i] = ps[i].DefaultValue;
                else
                    args[i] = ps[i].ParameterType.IsValueType ? Activator.CreateInstance(ps[i].ParameterType) : null;
            }
            return method.Invoke(target, args);
        }

        private static void SetMember(object target, string name, object value)
        {
            var t = target.GetType();
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && (value == null || f.FieldType.IsAssignableFrom(value.GetType())))
            {
                f.SetValue(target, value);
                return;
            }
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite && (value == null || p.PropertyType.IsAssignableFrom(value.GetType())))
            {
                p.SetValue(target, value);
            }
        }

        private static void SetEnumMember(object target, string name, int enumIntVal)
        {
            var t = target.GetType();
            var f = t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (f != null && f.FieldType.IsEnum)
            {
                f.SetValue(target, Enum.ToObject(f.FieldType, enumIntVal));
                return;
            }
            var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (p != null && p.CanWrite && p.PropertyType.IsEnum)
            {
                p.SetValue(target, Enum.ToObject(p.PropertyType, enumIntVal));
            }
        }
    }
}
