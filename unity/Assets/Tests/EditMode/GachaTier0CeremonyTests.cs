using System.IO;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// Tier-0 电影级五幕召唤仪式与四阶精工卡系防回归守卫：
    /// 1. 校验全部 24 件光学白底 Additive 特效、活态青玉灵蛋、星夜云台底图、4 片物理碎壳、雕花灵符卡背与四阶精工卡框/画底资产齐全；
    /// 2. 校验 GachaView 全量切至 BattleMaterials.Additive 光学渲染，彻底杜绝旧版不透明黑底 fx_light_pillar.png 与廉价向量紫框 BackTierRim；
    /// 3. 校验活态灵蛋碎裂、2.5D 透视莲台地阵、双层白热核彗星/天雷/光柱、SSR/UR 剪影瞬闪揭晓以及自动化巡检入口 100% 完好。
    /// </summary>
    public sealed class GachaTier0CeremonyTests
    {
        private string _assetsDir;
        private string _gachaArtDir;
        private string _gachaSrc;

        [SetUp]
        public void SetUp()
        {
            string assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets"));
            if (!Directory.Exists(assets))
                assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets"));
            Assert.IsTrue(Directory.Exists(assets), $"找不到 Unity Assets 目录: {assets}");
            _assetsDir = assets;
            _gachaArtDir = Path.Combine(_assetsDir, "Resources/Art/images/fx/gacha");
            string gachaPath = Path.Combine(_assetsDir, "Scripts/UI/GachaView.cs");
            Assert.IsTrue(File.Exists(gachaPath), $"缺少 GachaView.cs: {gachaPath}");
            _gachaSrc = File.ReadAllText(gachaPath);
        }

        [Test]
        public void All24Tier0GachaVisualAssets_ExistAndAreNonTrivial()
        {
            string[] expectedFiles =
            {
                "gacha_ceremony_bg.jpg",
                "gacha_egg_hero.png",
                "fx_gacha_mandala.png",
                "fx_gacha_burst.png",
                "fx_gacha_meteor.png",
                "fx_gacha_crack.png",
                "fx_gacha_vortex.png",
                "fx_gacha_pillar.png",
                "fx_gacha_skybolt.png",
                "fx_gacha_shockring.png",
                "fx_gacha_mote.png",
                "fx_gacha_shard_0.png",
                "fx_gacha_shard_1.png",
                "fx_gacha_shard_2.png",
                "fx_gacha_shard_3.png",
                "gacha_card_back.png",
                "gacha_card_bg_r.png",
                "gacha_card_bg_sr.png",
                "gacha_card_bg_ssr.png",
                "gacha_card_bg_ur.png",
                "gacha_card_frame_r.png",
                "gacha_card_frame_sr.png",
                "gacha_card_frame_ssr.png",
                "gacha_card_frame_ur.png",
            };

            for (int i = 0; i < expectedFiles.Length; i++)
            {
                string full = Path.Combine(_gachaArtDir, expectedFiles[i]);
                Assert.IsTrue(File.Exists(full), $"缺少 Tier-0 抽卡美术/特效资产: {expectedFiles[i]}");
                long bytes = new FileInfo(full).Length;
                Assert.Greater(bytes, 3000L, $"Tier-0 抽卡资产体积异常过小（疑似占位/空图）: {expectedFiles[i]} ({bytes} B)");
            }
        }

        [Test]
        public void GachaView_UsesOpticalAdditiveBlending_AndEliminatesLegacyMurkyArtifacts()
        {
            Assert.IsTrue(_gachaSrc.Contains("using PetTower.UI.Battle;"),
                "GachaView 必须引入 PetTower.UI.Battle 以访问 BattleMaterials.Additive");
            Assert.IsTrue(_gachaSrc.Contains("BattleMaterials.Additive"),
                "GachaView 必须使用 BattleMaterials.Additive 渲染仪式光效、光环与扫光");
            Assert.IsTrue(_gachaSrc.Contains("CreateAdditiveFxImage("),
                "GachaView 必须通过 CreateAdditiveFxImage 统一构建光学叠加特效");
            Assert.IsTrue(_gachaSrc.Contains("CreateAdditiveAuraImage("),
                "GachaView 必须通过 CreateAdditiveAuraImage 构建通透品质光晕");

            // 严禁退回旧版实心黑底光柱与廉价代码向量紫框！
            Assert.IsFalse(_gachaSrc.Contains("fx_light_pillar.png"),
                "严禁继续使用含不透明纯黑底板的旧版 fx_light_pillar.png");
            Assert.IsFalse(_gachaSrc.Contains("\"BackTierRim\""),
                "严禁在精工雕花灵符卡背上叠加廉价代码向量边线框 BackTierRim");
            Assert.IsFalse(_gachaSrc.Contains("fx_aaa_metal_ring.png"),
                "严禁使用带白雾糊边的旧版暖黄 fx_aaa_metal_ring.png 叠染紫/蓝光");
            Assert.IsFalse(_gachaSrc.Contains("fx_aaa_fire_vortex.png"),
                "严禁使用红橙火焰贴图 fx_aaa_fire_vortex.png 叠染紫/蓝品质光");
        }

        [Test]
        public void GachaView_WiresLivingSpiritEggShatter_StarfallShocks_AndAuditHooks()
        {
            Assert.IsTrue(_gachaSrc.Contains("images/fx/gacha/gacha_ceremony_bg.jpg"),
                "Act I-V 必须使用无蛋星夜云台背景 gacha_ceremony_bg.jpg");
            Assert.IsTrue(_gachaSrc.Contains("images/fx/gacha/gacha_egg_hero.png"),
                "Act I-II 必须实例化独立活态青玉灵蛋 gacha_egg_hero.png");
            Assert.IsTrue(_gachaSrc.Contains("AltarFloorPivot") && _gachaSrc.Contains("AltarFloorSeal"),
                "Act I 必须在莲台顶面构建 2.5D 透视旋转地阵 AltarFloorSeal");
            Assert.IsTrue(_gachaSrc.Contains("EggShard_") && _gachaSrc.Contains("fx_gacha_shard_3.png"),
                "Act III 破壳瞬间必须生成真实青玉金边碎壳物理飞散动画");
            Assert.IsTrue(_gachaSrc.Contains("LandFx_") && _gachaSrc.Contains("FxShockRingPath"),
                "Act IV 十星彗星落阵与翻牌必须触发 Additive 冲击波环");
            Assert.IsTrue(_gachaSrc.Contains("ShowAuditCeremonyPeakPreview")
                && _gachaSrc.Contains("ShowAuditSovereignSpotlightPreview")
                && _gachaSrc.Contains("ShowAuditSingleResultPreview")
                && _gachaSrc.Contains("\"SkipBtn\""),
                "必须保留自动化视觉巡检入口与 SkipBtn 跳过按钮");
            Assert.IsFalse(_gachaSrc.Contains("AssetLoader.PetAvatarPath("),
                "抽卡卡片严禁回退显示半身裁切头像 PetAvatarPath，必须始终呈现 512×640 居中全身立绘 PetShowcasePath");
            Assert.IsTrue(_gachaSrc.Contains("\"CardBeam\"") && _gachaSrc.Contains("ch * 0.72f"),
                "无厚框抽卡卡必须叠加垂直体积光柱 CardBeam 并以 72% 高居中大方呈现全身立绘");
            Assert.IsFalse(_gachaSrc.Contains("gacha_result_compare_panel.png"),
                "十连/单抽底部精选面板严禁退回旧版米黄纸板框 gacha_result_compare_panel.png，必须使用暗玉毛玻璃流光横舱");
            Assert.IsTrue(_gachaSrc.Contains("\"QuickStarUp\"") && _gachaSrc.Contains("\"TopGlint\""),
                "十连底部精选暗玉横舱必须包含顶部高光线 TopGlint 与碎片满额时的「立即升星」直达入口 QuickStarUp");
        }
    }
}
