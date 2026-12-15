using System;
using System.IO;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 首页 → 编队 → 局内战斗「点击即响应」首帧零卡顿防回归守卫：
    /// 1. AssetLoader 将 100% 位于 CDN 的 scene/battle 背景目录直接短路为 CDN-only，跳过无效 Resources.Load 串行排队；
    /// 2. BattleBoardView 首帧仅构建 30~42 颗可见珠子，强化环/预览环/轮盘/暗黑/封印/荆棘/色盲字/仙雾云团与拖尾池全部惰性按需+第1~3帧静默预热；
    /// 3. BattleFxController / FxUberPlayer / BattleStatusStageController / BattleComboDisplay / BattlePetBarView 消除首帧不可见节点、6 个自定义材质与 46+ 同步贴图阻塞；
    /// 4. BattleView 静态缓存 _fastMode 消除重复同步 GetStorageSync，且将 BGM/录屏桥接与池预热拆至首帧落屏后执行；
    /// 5. TeamView 修复双次 BeginSceneLoadEpoch 降级缺陷，首帧同步卡数降至 8 张 + 惰性构建罩/选/拖标记，并在编队停留窗口预热战斗 Shader/VFX/SDF；
    /// 6. UiSprites 提供可染色纯白九宫格基元与空闲分帧预热，GameBootstrap 将 LRU 裁剪移出点击当帧。
    /// </summary>
    public sealed class SceneResponsePerfTests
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

        private static string SliceBetween(string src, string startMarker, string endMarker)
        {
            int s = src.IndexOf(startMarker, StringComparison.Ordinal);
            Assert.IsTrue(s >= 0, $"找不到起始标记: {startMarker}");
            int e = src.IndexOf(endMarker, s + startMarker.Length, StringComparison.Ordinal);
            Assert.IsTrue(e > s, $"找不到结束标记: {endMarker}");
            return src.Substring(s, e - s);
        }

        [Test]
        public void AssetLoader_TreatsSceneBgAsCdnOnly_BypassingResourcesMisses()
        {
            Assert.IsTrue(AssetLoadScheduler.IsCdnOnlyLogicalPath("subpackages/pkg-scene/images/bg/battle_wood.jpg"),
                "战斗背景位于 ArtCdn，必须直入 FIFO CDN 队列跳过 Resources.Load 未命中");
            Assert.IsTrue(AssetLoadScheduler.IsCdnOnlyLogicalPath("subpackages/pkg-scene/images/bg/scene_pet_pool.jpg"),
                "编队背景位于 ArtCdn，必须直入 FIFO CDN 队列");
            Assert.IsTrue(AssetLoadScheduler.IsCdnOnlyLogicalPath("subpackages/pkg-enemy-cr/images/enemy/pet_11.png"));
            Assert.IsFalse(AssetLoadScheduler.IsCdnOnlyLogicalPath("images/orb/orb_fire.png"),
                "首包图集/Resources 资源不得被误标为 CDN-only");
            Assert.IsFalse(AssetLoadScheduler.IsCdnOnlyLogicalPath("subpackages/pkg-scene/images/ui/plaque/scene_title.png"),
                "位于 Resources/Art 的 UI 牌匾不得被误标为 CDN-only");

            string loaderSrc = ReadScript("Core/AssetLoader.cs");
            Assert.IsTrue(loaderSrc.Contains("AssetLoadScheduler.IsCdnOnlyLogicalPath(norm)"),
                "AssetLoader.IsCdnOnlyLogicalPath 必须统一委托至 AssetLoadScheduler.IsCdnOnlyLogicalPath");
        }

        [Test]
        public void BattleBoardView_LazyCreatesRareCellOverlays_AndDefersDragPools()
        {
            string src = ReadScript("UI/Battle/BattleBoardView.cs");
            string buildBody = SliceBetween(src, "public void Build(Transform parent)", "public Vector2 WorldPos750Of(");

            Assert.IsTrue(buildBody.Contains("Orb_{r}_{c}"), "Build 首帧必须保留可见主珠创建");
            Assert.IsFalse(buildBody.Contains("ThornBadge_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个不可见荆棘徽章与 Text/Outline");
            Assert.IsFalse(buildBody.Contains("Cloud_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个不可见仙雾云团与 CPU SDF");
            Assert.IsFalse(buildBody.Contains("Roulette_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个不可见轮盘环");
            Assert.IsFalse(buildBody.Contains("Shroud_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个不可见暗黑遮罩");
            Assert.IsFalse(buildBody.Contains("Seal_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个不可见封印锁链");
            Assert.IsFalse(buildBody.Contains("Cb_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个色盲文字 Text+Outline");
            Assert.IsFalse(buildBody.Contains("PreviewRing_{r}_{c}"), "首帧 Build 严禁同步构建 30~42 个连消预览环");
            Assert.IsFalse(buildBody.Contains("Trail_{i}"), "首帧 Build 严禁同步构建 24 槽拖拽光带池");
            Assert.IsFalse(buildBody.Contains("SwapRipple_{i}"), "首帧 Build 严禁同步构建 10 槽换珠涟漪池");

            Assert.IsTrue(src.Contains("EnsureEnhancedVisuals("));
            Assert.IsTrue(src.Contains("EnsurePreviewRing("));
            Assert.IsTrue(src.Contains("EnsureSeal("));
            Assert.IsTrue(src.Contains("EnsureShroud("));
            Assert.IsTrue(src.Contains("EnsureRoulette("));
            Assert.IsTrue(src.Contains("EnsureThorn("));
            Assert.IsTrue(src.Contains("EnsureColorblindLabel("));
            Assert.IsTrue(src.Contains("EnsureCloud("));
            Assert.IsTrue(src.Contains("EnsureDragPoolsBuilt("));
            Assert.IsTrue(src.Contains("WarmDragPools("));
            Assert.IsTrue(src.Contains("WarmPreviewRingsBatch("));
        }

        [Test]
        public void BattleSubsystems_DeferFrame0Pools_VfxLoads_Materials_AndReadyMotes()
        {
            // 1. BattleFxController: 首帧轻量 8 槽池 + 分帧补池与按需加载通用 VFX 贴图
            string fxSrc = ReadScript("UI/Battle/BattleFxController.cs");
            string fxBuild = SliceBetween(fxSrc, "public void Build(Transform parent", "public void WarmPoolStep(");
            Assert.IsTrue(fxBuild.Contains("prewarmCount: 8"), "BattleFxController 首帧对象池预热不得超过 8 槽");
            Assert.IsFalse(fxBuild.Contains("prewarmCount: 64"), "禁止在点击进局内首帧同步创建 64 个空闲特效节点");
            Assert.IsTrue(fxSrc.Contains("public void EnsureFxSpritesLoaded()"));

            // 2. FxUberPlayer: 首帧零 LoadSpriteSync / Resources.Load 阻塞 + 轻量 4/0 池 + 第 2 帧分帧补齐
            string uberSrc = ReadScript("UI/Battle/FxUberPlayer.cs");
            string uberBuild = SliceBetween(uberSrc, "public void Build(Transform parent)", "private void BindCachedResourcesOnly()");
            Assert.IsTrue(uberBuild.Contains("prewarmCount: 4"), "FxUberPlayer 首帧 Image 池应控制在 4 槽");
            Assert.IsTrue(uberBuild.Contains("prewarmCount: 0"), "FxUberPlayer 首帧 RawImage 池应延迟到第 2 帧预热");
            Assert.IsFalse(uberBuild.Contains("LoadSpriteSync"), "FxUberPlayer.Build 首帧严禁同步调用 42 次 LoadSpriteSync");
            Assert.IsTrue(uberBuild.Contains("BindCachedResourcesOnly()"));
            Assert.IsTrue(uberSrc.Contains("public IEnumerator WarmDeferredRoutine()"));
            Assert.IsTrue(uberSrc.Contains("public void EnsureResourcesLoaded()"));

            // 3. BattleStatusStageController: 首帧 0 状态 GO、0 自定义 Shader Material 实例
            string statusSrc = ReadScript("UI/Battle/BattleStatusStageController.cs");
            string statusBuild = SliceBetween(statusSrc, "public void Build(", "private IEnumerator WarmDeferredRoutine()");
            Assert.IsFalse(statusBuild.Contains("BuildTeamShieldLayers()"), "首帧严禁同步实例化不可见护盾层与 VolumetricShield 材质");
            Assert.IsFalse(statusBuild.Contains("BuildTeamBuffDebuffLayers()"), "首帧严禁同步实例化不可见全队增益/减益微粒");
            Assert.IsFalse(statusBuild.Contains("BuildEnemyStatusLayers()"), "首帧严禁同步实例化不可见敌方异常层与火幕材质");
            Assert.IsTrue(statusSrc.Contains("EnsureTeamShieldBuilt()"));
            Assert.IsTrue(statusSrc.Contains("EnsureTeamBuffsBuilt()"));
            Assert.IsTrue(statusSrc.Contains("EnsureEnemyStatusBuilt()"));

            // 4. BattleComboDisplay: 首帧仅建空壳 Sub-Canvas，20 个子节点与 6 张贴图延后到 EnsureBuilt
            string comboSrc = ReadScript("UI/Battle/BattleComboDisplay.cs");
            string comboBuild = SliceBetween(comboSrc, "public void Build(Transform parent)", "public void EnsureBuilt()");
            Assert.IsFalse(comboBuild.Contains("MakeAddSprite("), "BattleComboDisplay.Build 首帧严禁同步加载 6 张连击特效贴图");
            Assert.IsTrue(comboSrc.Contains("EnsureBuilt();"));

            // 5. BattlePetBarView: 共享纯白可染色 SDF 基元 + 惰性构建 60 颗就绪微粒/封技/滚伤板
            string petBarSrc = ReadScript("UI/Battle/BattlePetBarView.cs");
            string petBarBuild = SliceBetween(petBarSrc, "public void Build(Transform parent)", "public void WarmDeferredSlotStep(");
            Assert.IsTrue(petBarBuild.Contains("CreateTintedRoundedPanel(\"SlotBg\""), "5 宠卡槽底板必须共享纯白可染色 SDF 贴图");
            Assert.IsTrue(petBarBuild.Contains("CreateTintedPill(\"StarTray\""), "星排托盘必须共享纯白可染色胶囊贴图");
            Assert.IsFalse(petBarBuild.Contains("Mote_{m}"), "首帧 Build 严禁同步构建 5×12=60 颗不可见就绪微粒");
            Assert.IsFalse(petBarBuild.Contains("CreateRoundedPanel(\"SealOverlay\""), "首帧 Build 严禁同步构建 5 个不可见封技覆盖层");
            Assert.IsTrue(petBarSrc.Contains("WhiteRoundedBorder(22, 9f)"), "5 宠就绪外圈光晕必须共享单张纯白可染色中空圆角边框");
            Assert.IsTrue(petBarSrc.Contains("EnsureSlotReadyFxBuilt("));
            Assert.IsTrue(petBarSrc.Contains("EnsureSlotRollingBuilt("));
        }

        [Test]
        public void BattleView_CachesFastMode_AndDefersBgmRecorderWarmupOffFrame0()
        {
            string bvSrc = ReadScript("UI/BattleView.cs");
            Assert.IsTrue(bvSrc.Contains("private static bool? _cachedFastMode;"),
                "BattleView 必须静态缓存倍速标记，消除每次进局内同步跨桥 wx.getStorageSync");

            string initBody = SliceBetween(bvSrc, "public void Init(IAppRouter router", "private IEnumerator PostFirstFrameWarmupRoutine()");
            Assert.IsFalse(initBody.Contains("SyncBattleBgm("),
                "BattleView.Init 首帧严禁同步跨桥切 BGM，必须延后至首帧落屏后的 PostFirstFrameWarmupRoutine");
            Assert.IsFalse(initBody.Contains("StartVideoRecording("),
                "BattleView.Init 首帧严禁同步启动抖音录屏，必须延后至首帧落屏后");
            Assert.IsTrue(initBody.Contains("StartCoroutine(PostFirstFrameWarmupRoutine());"));

            string warmBody = SliceBetween(bvSrc, "private IEnumerator PostFirstFrameWarmupRoutine()", "private IEnumerator PlayBattleOpeningCuesRoutine()");
            Assert.IsTrue(warmBody.Contains("SyncBattleBgm(playEntranceSfx: true);"));
            Assert.IsTrue(warmBody.Contains("WarmDragPools()"));
            Assert.IsTrue(warmBody.Contains("WarmPreviewRingsBatch("));
            Assert.IsTrue(warmBody.Contains("EnsureBuilt()"));
            Assert.IsTrue(warmBody.Contains("WarmDeferredSlotStep("));
        }

        [Test]
        public void TeamView_And_MainlineEntry_PreserveFirstFramePriority_AndPrewarmBattle()
        {
            string entrySrc = ReadScript("UI/MainlineEntry.cs");
            Assert.IsFalse(entrySrc.Contains("PrewarmForStageEntry("),
                "MainlineEntry.Open 紧接 OpenTeam，不得在同帧重复排序全宠并二次入队预热");

            string teamSrc = ReadScript("UI/TeamView.cs");
            Assert.IsTrue(teamSrc.Contains("RebuildCandidatePool(preserveScroll: false, explicitRestoreY: restorePoolScrollY, resetLoadEpoch: false);"),
                "TeamView.BuildFullScene 严禁二次调用 BeginSceneLoadEpoch 误将敌方与 5 宠舞台立绘降级");
            Assert.IsTrue(teamSrc.Contains("minSyncCount: 8"),
                "TeamView 首屏同步构建应收敛至前 2 满行 8 张大卡，其余分帧续建");
            Assert.IsTrue(teamSrc.Contains("EnsurePoolVeil("));
            Assert.IsTrue(teamSrc.Contains("EnsurePoolSelectedMark("));
            Assert.IsTrue(teamSrc.Contains("EnsurePoolDraggingMark("));
            Assert.IsTrue(teamSrc.Contains("PrewarmBattleReadyRoutine()"),
                "TeamView 停留窗口必须静默补齐战斗 Shader/VFX/SDF 预热");

            string spritesSrc = ReadScript("UI/UiSprites.cs");
            Assert.IsTrue(spritesSrc.Contains("public static Sprite WhiteRounded("));
            Assert.IsTrue(spritesSrc.Contains("public static Sprite WhiteRoundedBorder("));
            Assert.IsTrue(spritesSrc.Contains("public static IEnumerator PrewarmSceneShellRoutine()"));

            string bootSrc = ReadScript("UI/GameBootstrap.cs");
            Assert.IsTrue(bootSrc.Contains("UiSprites.PrewarmSceneShellRoutine()"));
            string replaceBody = SliceBetween(bootSrc, "private void ReplaceActiveView(", "private static IEnumerator DestroyNextFrameRoutine(");
            Assert.IsFalse(replaceBody.Contains("TrimSceneDynamicTextures("),
                "ReplaceActiveView 点击当帧严禁同步执行 LRU 纹理销毁，应延后至 DestroyNextFrameRoutine");
        }
    }
}
