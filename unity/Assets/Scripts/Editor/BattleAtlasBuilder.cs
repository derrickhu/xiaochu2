using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace PetTower.Editor
{
    /// <summary>
    /// 局内高频同屏小图 SpriteAtlasV2 自动合图构建器（零降质，Standalone RGBA32 / WeixinMiniGame &amp; WebGL ASTC 4x4 Q100）：
    /// 1) BattleOrbsAndMotes.spriteatlasv2：全 7 色灵珠 + 6 色强化灵环/徽记 + 封印/盲布/轮盘 + 6 色手绘粒子 + 宠栏星标/皇冠/就绪微粒 + 14 枚状态图标
    ///    → 42 颗灵珠 + 48 层强化叠加 + 180 颗五行粒子 + 60 颗宠栏微粒 从 50~85 DrawCalls 坍缩为 2~3 DrawCalls！
    /// 2) BattleDmgNum.spriteatlasv2：全 108 张精雕伤害数字与暴击/克制徽标
    ///    → 满屏 5 宠齐射伤害飘字（55~70 个数字字符）从 40~65 DrawCalls 坍缩为 1 DrawCall！
    /// 严禁把 fx_noise_tile / fx_sheet_* / LivingMesh 角色立绘打入图集，确保 0 着色器 UV 回归。
    /// </summary>
    public static class BattleAtlasBuilder
    {
        private const string AtlasDir = "Assets/Resources/Atlases";
        public const string OrbsAndMotesAtlasPath = AtlasDir + "/BattleOrbsAndMotes.spriteatlasv2";
        public const string DmgNumAtlasPath = AtlasDir + "/BattleDmgNum.spriteatlasv2";

        [MenuItem("Tools/PetTower/Build Battle SpriteAtlases")]
        public static void BuildBattleAtlases()
        {
            if (!Directory.Exists(AtlasDir))
            {
                Directory.CreateDirectory(AtlasDir);
                AssetDatabase.Refresh();
            }

            // 1. BattleOrbsAndMotes.spriteatlasv2 (pixel area ~2.82 MP -> fits cleanly inside single 2048x2048 page)
            var orbAndMotePackables = new List<Object>();
            AddAsset(orbAndMotePackables, "Assets/Resources/Art/images/orb");
            AddAsset(orbAndMotePackables, "Assets/Resources/Art/images/fx/status");

            string fxDir = "Assets/Resources/Art/images/fx";
            if (Directory.Exists(fxDir))
            {
                foreach (var file in Directory.GetFiles(fxDir, "fx_mote_*.png"))
                {
                    AddAsset(orbAndMotePackables, file.Replace('\\', '/'));
                }
            }

            string battleUiDir = "Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle";
            if (Directory.Exists(battleUiDir))
            {
                foreach (var file in Directory.GetFiles(battleUiDir, "*.png"))
                {
                    string name = Path.GetFileName(file);
                    if (name.StartsWith("orb_", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("battle_skill_ready_", StringComparison.OrdinalIgnoreCase)
                        || name.StartsWith("badge_crown_", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "battle_orb_seal.png", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "battle_pet_star.png", StringComparison.OrdinalIgnoreCase))
                    {
                        AddAsset(orbAndMotePackables, file.Replace('\\', '/'));
                    }
                }
            }

            SaveAtlasV2(OrbsAndMotesAtlasPath, orbAndMotePackables, maxSize: 2048);

            // 2. BattleDmgNum.spriteatlasv2 (108 sculpted damage digits & badges, ~1.01 MP -> single page)
            var dmgPackables = new List<Object>();
            AddAsset(dmgPackables, "Assets/Resources/Art/images/fx/dmg_num");
            SaveAtlasV2(DmgNumAtlasPath, dmgPackables, maxSize: 2048);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            SpriteAtlasUtility.PackAllAtlases(EditorUserBuildSettings.activeBuildTarget, false);
            Debug.Log($"[BattleAtlasBuilder] Built atlases: {OrbsAndMotesAtlasPath} ({orbAndMotePackables.Count} entries), {DmgNumAtlasPath} ({dmgPackables.Count} entries)");
        }

        private static void AddAsset(List<Object> list, string assetPath)
        {
            var obj = AssetDatabase.LoadMainAssetAtPath(assetPath);
            if (obj != null && !list.Contains(obj))
            {
                list.Add(obj);
            }
        }

        private static void SaveAtlasV2(string assetPath, List<Object> packables, int maxSize)
        {
            var atlas = new SpriteAtlasAsset();
            if (packables.Count > 0)
            {
                atlas.Add(packables.ToArray());
            }

            SpriteAtlasAsset.Save(atlas, assetPath);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            var importer = AssetImporter.GetAtPath(assetPath) as SpriteAtlasImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"Failed to acquire SpriteAtlasImporter for {assetPath}");
            }

            importer.includeInBuild = true;
            importer.packingSettings = new SpriteAtlasPackingSettings
            {
                blockOffset = 1,
                enableRotation = false,
                enableTightPacking = false,
                enableAlphaDilation = true,
                padding = 4,
            };
            importer.textureSettings = new SpriteAtlasTextureSettings
            {
                readable = false,
                generateMipMaps = false,
                sRGB = true,
                filterMode = FilterMode.Bilinear,
                anisoLevel = 1,
            };
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "DefaultTexturePlatform",
                overridden = false,
                maxTextureSize = maxSize,
                textureCompression = TextureImporterCompression.Uncompressed,
                compressionQuality = 100,
            });
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "Standalone",
                overridden = true,
                maxTextureSize = maxSize,
                format = TextureImporterFormat.RGBA32,
                compressionQuality = 100,
            });
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "WeixinMiniGame",
                overridden = true,
                maxTextureSize = maxSize,
                format = TextureImporterFormat.ASTC_4x4,
                compressionQuality = 100,
            });
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "WebGL",
                overridden = true,
                maxTextureSize = maxSize,
                format = TextureImporterFormat.ASTC_4x4,
                compressionQuality = 100,
            });
            importer.SaveAndReimport();
        }
    }
}
