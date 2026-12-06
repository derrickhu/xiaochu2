using System.IO;
using PetTower.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PetTower.Editor
{
    [InitializeOnLoad]
    public static class SceneSetupEditor
    {
        private const string MainScenePath = "Assets/Scenes/Main.unity";
        private const string SessionAutoOpenKey = "PetTower.AutoOpenedMainScene";
        private const string SessionArtUpgradedKey = "PetTower.ArtLosslessUpgradedV2";

        static SceneSetupEditor()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += TryAutoOpenMainScene;
            EditorApplication.delayCall += EnsureLosslessArtImported;
        }

        private static void EnsureLosslessArtImported()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (SessionState.GetBool(SessionArtUpgradedKey, false)) return;
            SessionState.SetBool(SessionArtUpgradedKey, true);

            const string probe = "Assets/Resources/Art/images/bg/title_screen.jpg";
            var imp = AssetImporter.GetAtPath(probe) as TextureImporter;
            if (imp != null && imp.textureCompression != TextureImporterCompression.Uncompressed)
            {
                ReimportAllArtLossless();
            }
        }

        [MenuItem("PetTower/Reimport All Art (Lossless + 9-Slice)")]
        public static void ReimportAllArtLossless()
        {
            var roots = new[] { "Assets/Resources/Art", "Assets/ArtCdn" };
            var guids = AssetDatabase.FindAssets("t:Texture2D", roots);
            AssetDatabase.StartAssetEditing();
            try
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (!string.IsNullOrEmpty(p))
                    {
                        AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate);
                    }
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
                AssetDatabase.Refresh();
            }
            Debug.Log($"[PetTower] 已无损重导 {guids.Length} 张美术贴图（RGBA32 无压缩 + 九宫切边）");
        }

        private static void TryAutoOpenMainScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (SessionState.GetBool(SessionAutoOpenKey, false)) return;

            var active = SceneManager.GetActiveScene();
            if (!string.IsNullOrEmpty(active.path) || active.isDirty)
            {
                SessionState.SetBool(SessionAutoOpenKey, true);
                return;
            }

            if (File.Exists(Path.Combine(Application.dataPath, "Scenes", "Main.unity")))
            {
                SessionState.SetBool(SessionAutoOpenKey, true);
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                Debug.Log($"[PetTower] 已自动打开主场景 {MainScenePath}，直接点 Play 即可试玩。");
            }
        }

        [MenuItem("PetTower/Open Main Scene")]
        public static void OpenMainScene()
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "Scenes", "Main.unity")))
            {
                BuildMainScene();
                return;
            }
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
        }

        [MenuItem("PetTower/Setup Main Scene")]
        public static void BuildMainScene()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "Scenes"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var bootGo = new GameObject("GameBootstrap");
            bootGo.AddComponent<GameBootstrap>();

            EditorSceneManager.SaveScene(scene, MainScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(MainScenePath, true),
            };
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[PetTower] Main scene created and registered: {MainScenePath}");
        }
    }

    public static class WxMiniGameBuilder
    {
        [MenuItem("PetTower/WeChat/Configure Portrait & BundleId")]
        public static void ConfigureProject()
        {
            PlayerSettings.companyName = "Luckygua";
            PlayerSettings.productName = "PetTower2";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.defaultScreenWidth = 540;
            PlayerSettings.defaultScreenHeight = 960;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Standalone, "com.Luckygua.PetTower2");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.Luckygua.PetTower2");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.Luckygua.PetTower2");
            AssetDatabase.SaveAssets();
            Debug.Log("[PetTower] ProjectSettings configured for Portrait + com.Luckygua.PetTower2");
        }

        [MenuItem("PetTower/WeChat/Build ArtCdn AssetBundles")]
        public static void BuildArtCdnBundles()
        {
            string outDir = Path.Combine(Application.streamingAssetsPath, "art");
            Directory.CreateDirectory(outDir);
            BuildPipeline.BuildAssetBundles(
                outDir,
                BuildAssetBundleOptions.ChunkBasedCompression,
                EditorUserBuildSettings.activeBuildTarget);
            Debug.Log($"[PetTower] ArtCdn bundles built into {outDir}");
        }
    }
}
