using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace PetTower.Editor
{
    /// <summary>
    /// 灵宠消消塔 2 微信小游戏一键导出器（支持 GUI 菜单与 batchmode 影子目录无头导出）：
    /// - 命令行：-buildTarget WeixinMiniGame -executeMethod PetTower.Editor.WxMiniGame.Export
    /// - 自动对齐线上 AppID (wx53b03390106eff65)、CDN 地址、首包走 CDN 不压缩、预加载微信字体
    /// - 固定着色器防变体裁剪、导出后同步 share_default.jpg 至微信包根目录并校验 game.js 与首包 .bin.txt
    /// </summary>
    public static class WxMiniGame
    {
        public const string WeChatAppId = "wx53b03390106eff65";
        public const string ProjectKey = "petTower";
        public const string UnityWxCdnUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx";
        private const string ConfigPath = "Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset";

        [MenuItem("PetTower/WeChat/导出微信小游戏")]
        public static void Export()
        {
            int code = 1;
            try
            {
                ActivateWeChat();
                EnsureAlwaysIncludedShaders();
                EnsureConfig();
                Debug.Log($"[PetTower][微信] 开始转换导出微信小游戏（bundleVersion={PlayerSettings.bundleVersion}，首次编 WASM 耗时较长）...");

                object result = InvokeStatic("WeChatWASM.WXConvertCore", "DoExport", new object[] { true });
                bool ok = result != null && string.Equals(result.ToString(), "SUCCEED", StringComparison.OrdinalIgnoreCase);
                Debug.Log("[PetTower][微信] 转换结果：" + (result ?? "未找到 WeChatWASM.WXConvertCore.DoExport"));

                string outMini = Path.Combine(ProjectRoot, "wechat-minigame", "minigame");
                bool exported = ok && Directory.Exists(outMini);
                if (exported)
                {
                    CopyShareThumbnail(outMini);
                    ApplyPostExportPatch();
                }
                code = exported && CheckGameJs() ? 0 : 1;
            }
            catch (Exception ex)
            {
                Debug.LogError("[PetTower][微信] 导出异常：" + ex);
            }

            if (Application.isBatchMode)
            {
                EditorApplication.Exit(code);
            }
        }

        private static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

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
                Debug.Log("[PetTower][微信] 已将自定义 UI Shader 固定至 AlwaysIncludedShaders");
            }
        }

        private static void EnsureConfig()
        {
            var config = AssetDatabase.LoadAssetAtPath<ScriptableObject>(ConfigPath);
            if (config == null)
                throw new InvalidOperationException("缺少 " + ConfigPath + "，请确认已安装 com.qq.weixin.minigame");

            var so = new SerializedObject(config);
            Set(so, "ProjectConf.projectName", ProjectKey);
            Set(so, "ProjectConf.Appid", WeChatAppId);
            Set(so, "ProjectConf.CDN", UnityWxCdnUrl);
            Set(so, "ProjectConf.relativeDST", "wechat-minigame");
            Set(so, "ProjectConf.DST", Path.Combine(ProjectRoot, "wechat-minigame"));
            Set(so, "ProjectConf.assetLoadType", 0); // 首包走 CDN，防止超 30MB 代码包上限
            Set(so, "ProjectConf.bundlePathIdentifier", "StreamingAssets;assets_cdn;"); // 开启微信 200MB 本地闪存自动持久化缓存 assets_cdn 灵宠立绘
            Set(so, "ProjectConf.compressDataPackage", false);
            Set(so, "ProjectConf.Orientation", 0); // Portrait
            Set(so, "ProjectConf.bgImageSrc", "Assets/Resources/Art/images/ui/loading/loading_cover.jpg");
            Set(so, "SDKOptions.PreloadWXFont", true);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
        }

        private static void CopyShareThumbnail(string outMiniDir)
        {
            string src = Path.Combine(Application.dataPath, "Resources/Art/images/share/share_default.jpg");
            if (!File.Exists(src)) return;
            string dstDir = Path.Combine(outMiniDir, "images", "share");
            Directory.CreateDirectory(dstDir);
            File.Copy(src, Path.Combine(dstDir, "share_default.jpg"), true);
            Debug.Log("[PetTower][微信] 已同步分享封面至 wechat-minigame/minigame/images/share/share_default.jpg");
        }

        private static void ApplyPostExportPatch()
        {
            string[] candidates =
            {
                Path.GetFullPath(Path.Combine(ProjectRoot, "..", "scripts", "patch-unity-wx-export.py")),
                Path.GetFullPath(Path.Combine(ProjectRoot, "scripts", "patch-unity-wx-export.py")),
            };
            string script = null;
            foreach (var c in candidates)
            {
                if (File.Exists(c)) { script = c; break; }
            }
            if (string.IsNullOrEmpty(script))
            {
                Debug.LogWarning("[PetTower][微信] 未找到 scripts/patch-unity-wx-export.py，跳过封面版本号与 SDK 补丁");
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
                if (!string.IsNullOrEmpty(stdout)) Debug.Log("[PetTower][微信] " + stdout.Trim());
                if (p.ExitCode != 0) Debug.LogError("[PetTower][微信] 导出后补丁执行失败：" + stderr);
            }
        }

        private static bool CheckGameJs()
        {
            string root = Path.Combine(ProjectRoot, "wechat-minigame");
            string jsPath = Path.Combine(root, "minigame", "game.js");
            string gameJsonPath = Path.Combine(root, "minigame", "game.json");
            if (!File.Exists(jsPath) || !File.Exists(gameJsonPath)) return false;

            string js = File.ReadAllText(jsPath);
            string gameJson = File.ReadAllText(gameJsonPath);
            bool sub = js.Contains("loadDataPackageFromSubpackage: true");
            bool raw = js.Contains("compressDataPackage: false");
            bool cdn = js.Contains(UnityWxCdnUrl);
            bool declared = gameJson.Contains("data-package");
            bool folder = Directory.Exists(Path.Combine(root, "minigame", "data-package"));

            string webglDir = Path.Combine(root, "webgl");
            string dataFile = "";
            long dataBytes = 0;
            if (Directory.Exists(webglDir))
            {
                foreach (var file in Directory.GetFiles(webglDir, "*.webgl.data.unityweb.bin.txt"))
                {
                    var info = new FileInfo(file);
                    if (info.Length > dataBytes)
                    {
                        dataBytes = info.Length;
                        dataFile = info.Name;
                    }
                }
            }

            Debug.Log($"[PetTower][微信] 首包走CDN={!sub}，不压缩={raw}，CDN地址={cdn}，首包={dataFile}（{dataBytes / 1048576f:0.0}MB）");
            if (sub || declared || folder) Debug.LogError("[PetTower][微信] 首包残留 data-package，上传微信会超 30MB！");
            if (dataFile.Length == 0) Debug.LogError("[PetTower][微信] 缺少 *.webgl.data.unityweb.bin.txt 首包文件！");
            if (!cdn) Debug.LogError("[PetTower][微信] game.js 中缺少资源 CDN 地址！");
            return cdn && raw && !sub && !declared && !folder && dataFile.Length > 0;
        }

        private static void ActivateWeChat()
        {
            try
            {
                var group = (BuildTargetGroup)Enum.Parse(typeof(BuildTargetGroup), "MiniGame");
                var target = (BuildTarget)Enum.Parse(typeof(BuildTarget), "WeixinMiniGame");
                if (EditorUserBuildSettings.activeBuildTarget != target)
                    EditorUserBuildSettings.SwitchActiveBuildTarget(group, target);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[PetTower][微信] 切换 WeixinMiniGame 失败：" + ex.Message);
            }

            var settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (settings != null && settings.Length > 0)
            {
                var so = new SerializedObject(settings[0]);
                var sub = so.FindProperty("activeSubplatform");
                if (sub != null)
                {
                    sub.intValue = 1;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            PlayerSettings.colorSpace = ColorSpace.Gamma;
            PlayerSettings.companyName = "Luckygua";
            PlayerSettings.productName = "PetTower2";
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, "com.Luckygua.PetTower2");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.Luckygua.PetTower2");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.Luckygua.PetTower2");
            // 严禁在此覆盖 PlayerSettings.bundleVersion，统一由发版流水线写入 ProjectSettings.asset 保证四端一致
            if (string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion))
                PlayerSettings.bundleVersion = "2.0.0";
        }

        private static object InvokeStatic(string typeName, string method, object[] args)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                var t = asm.GetType(typeName);
                if (t == null) continue;
                var m = t.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
                if (m == null) continue;
                return m.Invoke(null, args);
            }
            return null;
        }

        private static void Set(SerializedObject so, string path, object value)
        {
            var parts = path.Split('.');
            var p = so.FindProperty(parts[0]);
            for (int i = 1; i < parts.Length && p != null; i++)
                p = p.FindPropertyRelative(parts[i]);
            if (p == null) return;
            if (value is string s) p.stringValue = s;
            else if (value is int n) p.intValue = n;
            else if (value is bool b) p.boolValue = b;
        }
    }
}
