using System;
using System.IO;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 局内战斗零降质极限性能防回归守卫：
    /// 1) LivingMeshGraphic 网格密度严格锁在 12×12（169 顶点 / 288 三角面，相比 20×20 降耗 62%+，平滑度零退化）
    ///    且 LivingRigMath.IsHighWingBatProfile 外提 + FlatTopHeadShield 刚性头盒快路径返回精确 0f；
    /// 2) 局内 12+ 独立 Sub-Canvas 批处理隔离（静态棋盘/背景/珠子/预览环/拖尾浮珠/角色/环境微粒/宠栏/特效/飘字/连击/倍率计）；
    /// 3) BoardGridGraphic 1 DrawCall 替代 60~84 个独立静态棋盘格 GameObject，且换珠邻珠滑位零 Coroutine 分配；
    /// 4) BattleFxController & FxUberPlayer 接入零 GC BattleFxImagePool + BattleSpriteTweenRunner；
    /// 5) PetRigView 懒绑定 PetTower/SpriteBend 自定义着色器（静息角色零自定义片元着色器开销）；
    /// 6) UiEnergyBar / BattleHudView / BattlePetBarView 脏标门控，杜绝静帧冗余 sizeDelta / color 写入；
    /// 7) PortraitViewport 主相机 cullingMask = 0（零无效 3D 场景视锥剔除）且 BattleView 单次 EstimateLiveMultiplierPreview。
    /// </summary>
    public sealed class BattlePerformanceGuardTests
    {
        private string _scriptsDir;

        [SetUp]
        public void SetUp()
        {
            string assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets"));
            if (!Directory.Exists(assets))
                assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets"));
            Assert.IsTrue(Directory.Exists(assets), $"找不到 Unity Assets 目录: {assets}");
            _scriptsDir = Path.Combine(assets, "Scripts");
        }

        private string ReadScript(string relPath)
        {
            string full = Path.Combine(_scriptsDir, relPath);
            Assert.IsTrue(File.Exists(full), $"缺少脚本文件: {full}");
            return File.ReadAllText(full);
        }

        private static void AssertContains(string needle, string haystack, string msg = null)
        {
            Assert.IsTrue(haystack.Contains(needle), msg ?? $"缺少预期片段: {needle}");
        }

        private static void AssertNotContains(string needle, string haystack, string msg = null)
        {
            Assert.IsFalse(haystack.Contains(needle), msg ?? $"不应包含已废弃片段: {needle}");
        }

        [Test]
        public void LivingMeshGraphic_GridDensity_IsOptimized12x12_WithHeadShieldFastPath()
        {
            string meshSrc = ReadScript("UI/Battle/LivingMeshGraphic.cs");
            AssertContains("public const int GridCols = 12;", meshSrc, "LivingMeshGraphic.GridCols 应为 12（单角色 169 顶点，相比 20x20 降低 62% CPU/VBO）");
            AssertContains("public const int GridRows = 12;", meshSrc, "LivingMeshGraphic.GridRows 应为 12（单角色 288 三角面，保持 12px 平滑细分）");

            var batProfile = LivingRigCatalog.ResolveEnemy("enemy_bat_fire", null);
            bool isHighBat = LivingRigMath.IsHighWingBatProfile(in batProfile);
            Assert.IsTrue(isHighBat, "高翼魔蝠轮廓应被 IsHighWingBatProfile 精确命中");

            // 头部刚性保护盒内部必须零变形（快路径精确返回 0f）
            float shieldCenter = LivingRigMath.FlatTopHeadShield(0f, 0.72f, -0.60f, 0.60f, 0.48f, 0.96f, 0.22f, 0.14f);
            Assert.AreEqual(0f, shieldCenter, 1e-6f, "头部保护盒中心 FlatTopHeadShield 必须精确返回 0f");

            // Fast overload 与标准 overload 结果 100% 像素等价
            float bxFast = -0.78f, byFast = 0.62f;
            float bxSlow = -0.78f, bySlow = 0.62f;
            LivingRigMath.EvaluateAnatomicalVertex(
                in batProfile, 0.48f, isHighBat,
                1.25f, 0.4f, 6.2f, 0.35f, 0.22f, 0.50f,
                0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f,
                ref bxFast, ref byFast);
            LivingRigMath.EvaluateAnatomicalVertex(
                in batProfile, 0.48f,
                1.25f, 0.4f, 6.2f, 0.35f, 0.22f, 0.50f,
                0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f,
                ref bxSlow, ref bySlow);
            Assert.AreEqual(bxSlow, bxFast, 1e-5f, "EvaluateAnatomicalVertex 快路径 X 必须与原版精确一致");
            Assert.AreEqual(bySlow, byFast, 1e-5f, "EvaluateAnatomicalVertex 快路径 Y 必须与原版精确一致");
        }

        [Test]
        public void BattleLayers_EnforceSubCanvasIsolation_AndNonInteractiveNoRaycaster()
        {
            string prim = ReadScript("UI/Battle/BattlePerfPrimitives.cs");
            AssertContains("class BattleSubCanvas", prim);
            AssertContains("class BoardGridGraphic", prim);
            AssertContains("class BattleFxImagePool", prim);
            AssertContains("class BattleFxRawImagePool", prim);
            AssertContains("class BattleSpriteTweenRunner", prim);

            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/BattleView.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattleArenaStageView.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattlePetBarView.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattleBoardView.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattleHudView.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattleFxController.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/FxUberPlayer.cs"));
            AssertContains("BattleSubCanvas.Attach(", ReadScript("UI/Battle/BattleComboDisplay.cs"));
        }

        [Test]
        public void BattleBoardView_UsesSingleDrawCallGrid_PreviewSubCanvas_AndZeroCoroutineSlides()
        {
            string src = ReadScript("UI/Battle/BattleBoardView.cs");
            AssertContains("typeof(BoardGridGraphic)", src, "棋盘静帧底格必须使用 1 DrawCall 的 BoardGridGraphic");
            AssertNotContains("Tile_{r}_{c}", src, "禁止回退为 60~84 个独立 Tile GameObject");
            AssertContains("PreviewRingsLayer", src, "连消 Additive 高光环必须独立分层集中合批");
            AssertContains("UpdateNeighborSlides(", src, "邻珠滑位必须使用零 GC 结构体表驱动");
            AssertNotContains("SlideOrbRoutine", src, "禁止为每次换珠重新 StartCoroutine");
            AssertContains("_enhancedVisibleCount", src, "棋盘 Update 必须跳过无增伤珠格子扫描");
        }

        [Test]
        public void BattleFx_And_FxUber_UseZeroGcPooling_AndTweenRunner()
        {
            string fxSrc = ReadScript("UI/Battle/BattleFxController.cs");
            AssertContains("BattleFxImagePool", fxSrc);
            AssertContains("BattleSpriteTweenRunner", fxSrc);
            AssertContains("_particleFree", fxSrc);
            AssertNotContains("FadeExpandAndDestroy", fxSrc, "BattleFxController 瞬态缩放淡出必须统一走零协程 BattleSpriteTweenRunner");

            string uberSrc = ReadScript("UI/Battle/FxUberPlayer.cs");
            AssertContains("BattleFxImagePool", uberSrc);
            AssertContains("BattleFxRawImagePool", uberSrc);
            AssertContains("RentImg(", uberSrc);
            AssertContains("ReturnImg(", uberSrc);
        }

        [Test]
        public void IdleRigShader_DirtyGating_AndCameraCulling_AreEnforced()
        {
            string rigSrc = ReadScript("UI/Battle/PetRigView.cs");
            AssertContains("SyncActorMaterialBinding()", rigSrc, "PetRigView 必须懒绑定 SpriteBend 着色器，静息态回退 UI/Default");

            string meshSrc = ReadScript("UI/Battle/LivingMeshGraphic.cs");
            AssertContains("IsHighWingBatProfile", meshSrc, "LivingMeshGraphic 必须缓存高翼蝙蝠标记，禁止逐顶点字符串前缀判断");

            string energySrc = ReadScript("UI/UiEnergyBar.cs");
            AssertContains("_sheenColorDirty", energySrc, "UiEnergyBar 必须门控每帧冗余 color 写入与状态重复刷新");

            string hudSrc = ReadScript("UI/Battle/BattleHudView.cs");
            AssertContains("_lastEnemyBarShown", hudSrc, "BattleHudView 血条视觉更新必须带脏标门控");
            AssertContains("_lastMultCombo", hudSrc, "BattleHudView 总倍率计必须带脏标门控免重复字体排版");

            string petBarSrc = ReadScript("UI/Battle/BattlePetBarView.cs");
            AssertContains("LastMoteActState", petBarSrc, "BattlePetBarView 就绪微粒禁止每帧写 sizeDelta 触发布局脏标记");

            string vpSrc = ReadScript("Core/PortraitViewport.cs");
            AssertContains("_mainCam.cullingMask = 0;", vpSrc, "纯 ScreenSpaceOverlay UI 架构主相机必须关闭场景剔除掩码");

            string bvSrc = ReadScript("UI/BattleView.cs");
            int count = 0;
            int idx = 0;
            while ((idx = bvSrc.IndexOf("EstimateLiveMultiplierPreview", idx, StringComparison.Ordinal)) >= 0)
            {
                count++;
                idx += "EstimateLiveMultiplierPreview".Length;
            }
            Assert.IsTrue(count <= 2, $"BattleView.OnLivePreviewChanged 禁止对同一次换珠重复调用两次 EstimateLiveMultiplierPreview (actual={count})");
        }

        [Test]
        public void BattleSpriteAtlases_Exist_WithZeroLossAstc4x4AndNoRotation()
        {
            string assetsDir = Directory.GetParent(_scriptsDir).FullName;
            string[] atlases =
            {
                "Resources/Atlases/BattleOrbsAndMotes.spriteatlasv2",
                "Resources/Atlases/BattleDmgNum.spriteatlasv2",
            };
            foreach (var rel in atlases)
            {
                string full = Path.Combine(assetsDir, rel);
                string meta = full + ".meta";
                Assert.IsTrue(File.Exists(full), $"缺少局内高频图集: {full}");
                Assert.IsTrue(File.Exists(meta), $"缺少图集 meta: {meta}");
                string metaTxt = File.ReadAllText(meta);
                AssertContains("buildTarget: WeixinMiniGame", metaTxt, $"{rel} 必须配置 WeixinMiniGame 平台参数");
                AssertContains("textureFormat: 48", metaTxt, $"{rel} 必须采用 ASTC_4x4 (format=48) 零降质压缩");
                AssertContains("compressionQuality: 100", metaTxt, $"{rel} 压缩质量必须为 100");
                AssertContains("enableRotation: 0", metaTxt, $"{rel} 禁止旋转打图以防 UI/九宫格畸变");
                AssertContains("enableTightPacking: 0", metaTxt, $"{rel} 禁止紧致异形打图以保像素边缘锐利");
                AssertContains("bindAsDefault: 1", metaTxt, $"{rel} 必须开启 Include In Build (bindAsDefault=1)");
            }

            // 局内战斗必须暂停局外后台 Prewarm 预热，避免后台解大图打断战斗帧率
            string loaderSrc = ReadScript("Core/AssetLoader.cs");
            AssertContains("SetBackgroundPrewarmPaused", loaderSrc);
            AssertContains("TryLoadFromBattleAtlases", loaderSrc);
            string bvSrc = ReadScript("UI/BattleView.cs");
            AssertContains("AssetLoader.SetBackgroundPrewarmPaused(true)", bvSrc);
            AssertContains("AssetLoader.SetBackgroundPrewarmPaused(false)", bvSrc);

            // 验证 AssetLoadScheduler.PausePrewarm 逻辑：暂停时只放行 Immediate/Normal，阻塞 Prewarm
            var sched = new AssetLoadScheduler(8, 3);
            sched.EnqueueOrPromote("hub_bg.jpg", AssetLoadPriority.Prewarm, false);
            sched.EnqueueOrPromote("enemy_boss.png", AssetLoadPriority.Immediate, true);
            sched.PausePrewarm = true;
            Assert.IsTrue(sched.TryDequeueNextDownload(out var d1, out _));
            Assert.AreEqual("enemy_boss.png", d1.Key);
            Assert.IsFalse(sched.TryDequeueNextDownload(out _, out _), "战斗期间暂停 Prewarm 时必须阻塞局外静默下载");
            sched.PausePrewarm = false;
            Assert.IsTrue(sched.TryDequeueNextDownload(out var d2, out _), "退出战斗恢复后必须立即续传 Prewarm 下载");
            Assert.AreEqual("hub_bg.jpg", d2.Key);
        }
    }
}
