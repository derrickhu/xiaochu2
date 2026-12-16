using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 异步图片加载与内存/缓存性能回归测试套件：
    /// 1. 验证 AssetLoadScheduler 严格 3 级 FIFO（永不退化回 AddFirst LIFO 倒序加载）；
    /// 2. 验证 Prewarm 并发上限隔离与 O(1) 原地提权（屏外/预热永不饿死首屏立绘）；
    /// 3. 验证场景切换 BeginSceneEpoch 剪除已失活旧页面排队下载并降级遗留解码项；
    /// 4. 验证 CDN 下载 URL 固定使用稳定内容版本号（永不拼接 Application.version 击穿本地闪存）；
    /// 5. 静态门禁守卫 AssetLoader 非可读 GPU 直传（markNonReadable=true）、视口懒加载与微信 assets_cdn 闪存缓存配置。
    /// </summary>
    public sealed class AssetLoaderPerformanceTests
    {
        private static string FindRepoRoot()
        {
            string dir = Environment.CurrentDirectory;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                if (File.Exists(Path.Combine(dir, "package.json"))
                    && Directory.Exists(Path.Combine(dir, "unity", "Assets", "Scripts")))
                {
                    return dir;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            return Environment.CurrentDirectory;
        }

        [Test]
        public void ImmediateQueue_PreservesStrictFifoOrder_NeverLifoReversal()
        {
            var sched = new AssetLoadScheduler(maxConcurrentTotal: 16, maxConcurrentPrewarm: 3);
            var expected = new List<string>();
            for (int i = 0; i < 12; i++)
            {
                string key = $"subpackages/pkg-enemy-cr/images/enemy/pet_{i + 1:D2}.png";
                expected.Add(key);
                Assert.IsTrue(sched.EnqueueOrPromote(key, AssetLoadPriority.Immediate, battleScoped: false));
            }

            var actual = new List<string>();
            while (sched.TryDequeueNextDownload(out var item, out bool isPrewarm))
            {
                Assert.IsFalse(isPrewarm, "Immediate request must not consume prewarm slot");
                actual.Add(item.Key);
            }

            CollectionAssert.AreEqual(expected, actual, "首屏 12 张立绘必须严格按 FIFO 顺序从上到下、从左到右下载");
        }

        [Test]
        public void PriorityTiers_ImmediateBeforeNormalBeforePrewarm_AndPrewarmIsCapped()
        {
            var sched = new AssetLoadScheduler(maxConcurrentTotal: 8, maxConcurrentPrewarm: 3);
            for (int i = 0; i < 6; i++)
                sched.EnqueueOrPromote($"pre_{i}", AssetLoadPriority.Prewarm, battleScoped: false);
            for (int i = 0; i < 2; i++)
                sched.EnqueueOrPromote($"norm_{i}", AssetLoadPriority.Normal, battleScoped: false);
            for (int i = 0; i < 2; i++)
                sched.EnqueueOrPromote($"imm_{i}", AssetLoadPriority.Immediate, battleScoped: false);

            var order = new List<string>();
            while (sched.TryDequeueNextDownload(out var item, out _))
            {
                order.Add(item.Key);
            }

            // 2 Immediate + 2 Normal + 最多 3 个 Prewarm（即使总并发还有 1 槽也严格限制 Prewarm <= 3）
            CollectionAssert.AreEqual(
                new[] { "imm_0", "imm_1", "norm_0", "norm_1", "pre_0", "pre_1", "pre_2" },
                order);
            Assert.AreEqual(3, sched.ActivePrewarmCount);
            Assert.AreEqual(3, sched.QueuedCount);
        }

        [Test]
        public void EnqueueOrPromote_PromotesPrewarmToImmediateWithoutDuplicate_AndMergesBattleScope()
        {
            var sched = new AssetLoadScheduler(maxConcurrentTotal: 4, maxConcurrentPrewarm: 2);
            Assert.IsTrue(sched.EnqueueOrPromote("pet_A", AssetLoadPriority.Prewarm, battleScoped: true));
            Assert.IsTrue(sched.EnqueueOrPromote("pet_B", AssetLoadPriority.Normal, battleScoped: false));

            // 玩家点进编队页，pet_A 立即进入首屏，就地提权至 Immediate 且解除 battleScoped 防止换局误释放
            Assert.IsFalse(sched.EnqueueOrPromote("pet_A", AssetLoadPriority.Immediate, battleScoped: false));
            Assert.AreEqual(2, sched.QueuedCount);

            Assert.IsTrue(sched.TryDequeueNextDownload(out var first, out bool pre1));
            Assert.AreEqual("pet_A", first.Key);
            Assert.AreEqual(AssetLoadPriority.Immediate, first.Priority);
            Assert.IsFalse(first.BattleScoped, "非战斗 UI 请求提权后必须清除 battleScoped，防止切出战斗时销毁编队立绘");
            Assert.IsFalse(pre1);

            Assert.IsTrue(sched.TryDequeueNextDownload(out var second, out _));
            Assert.AreEqual("pet_B", second.Key);
        }

        [Test]
        public void BeginSceneEpoch_PrunesDeadPreviousSceneWaiters_AndDemotesRemainingToNormal()
        {
            var sched = new AssetLoadScheduler(maxConcurrentTotal: 8, maxConcurrentPrewarm: 3);
            sched.EnqueueOrPromote("old_dead_codex_1", AssetLoadPriority.Immediate, battleScoped: false);
            sched.EnqueueOrPromote("old_alive_legacy", AssetLoadPriority.Immediate, battleScoped: false);
            sched.EnqueueOrPromote("bg_prewarm", AssetLoadPriority.Prewarm, battleScoped: false);

            var pruned = sched.BeginSceneEpoch(key => key == "old_alive_legacy");
            CollectionAssert.AreEqual(new[] { "old_dead_codex_1" }, pruned);

            // 新页面（编队页）Immediate 请求必须立刻排在旧页面遗留请求前面！
            sched.EnqueueOrPromote("new_team_0", AssetLoadPriority.Immediate, battleScoped: false);

            Assert.IsTrue(sched.TryDequeueNextDownload(out var d1, out _));
            Assert.AreEqual("new_team_0", d1.Key);
            Assert.IsTrue(sched.TryDequeueNextDownload(out var d2, out _));
            Assert.AreEqual("old_alive_legacy", d2.Key);
            Assert.AreEqual(AssetLoadPriority.Normal, d2.Priority);
            Assert.IsTrue(sched.TryDequeueNextDownload(out var d3, out bool isPre));
            Assert.AreEqual("bg_prewarm", d3.Key);
            Assert.IsTrue(isPre);
        }

        [Test]
        public void DecodeQueue_HonorsPriorityAndDemotesDeadOldSceneDecodes()
        {
            var sched = new AssetLoadScheduler();
            byte[] dummy = { 1, 2, 3, 4 };
            sched.EnqueueDecode("old_dead_dec", dummy, AssetLoadPriority.Immediate, battleScoped: false, epoch: sched.CurrentEpoch);
            sched.EnqueueDecode("prewarm_dec", dummy, AssetLoadPriority.Prewarm, battleScoped: false, epoch: sched.CurrentEpoch);

            sched.BeginSceneEpoch(key => false);
            sched.EnqueueDecode("new_team_dec", dummy, AssetLoadPriority.Immediate, battleScoped: false, epoch: sched.CurrentEpoch);

            Assert.IsTrue(sched.TryDequeueNextDecode(out var first));
            Assert.AreEqual("new_team_dec", first.Key);

            // 原先的 Prewarm 与被降级的旧页面解码均让位于新页面 Immediate
            Assert.IsTrue(sched.TryDequeueNextDecode(out var second));
            Assert.AreEqual("prewarm_dec", second.Key);
            Assert.IsTrue(sched.TryDequeueNextDecode(out var third));
            Assert.AreEqual("old_dead_dec", third.Key);
            Assert.AreEqual(AssetLoadPriority.Prewarm, third.Priority);
        }

        [Test]
        public void BuildCdnUrl_UsesStableContentRevision_NeverVolatileAppVersion()
        {
            const string baseUrl = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la";
            const string prefix = "petTower/assets_cdn";

            string petUrl = AssetLoadScheduler.BuildCdnUrl(baseUrl, prefix, "subpackages/pkg-enemy-cr/images/enemy/pet_11.png", "290");
            Assert.AreEqual(
                "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/assets_cdn/subpackages/pkg-enemy-cr/images/enemy/pet_11.png?v=290",
                petUrl);
            Assert.IsFalse(petUrl.Contains("2.24.0"), "URL 绝不得拼接易变的 Application.version 导致每次更新穿透缓存");

            string sceneUrl = AssetLoadScheduler.BuildCdnUrl(baseUrl, prefix, "subpackages/pkg-scene/images/bg/scene_codex_cloud.jpg", "290");
            Assert.AreEqual(
                "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/assets_cdn/subpackages/pkg-scene/images/bg/scene_codex_cloud.jpg",
                sceneUrl);

            string upgradedPoolUrl = AssetLoadScheduler.BuildCdnUrl(baseUrl, prefix, "subpackages/pkg-scene/images/bg/scene_pet_pool.jpg", "302");
            Assert.AreEqual(
                "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/assets_cdn/subpackages/pkg-scene/images/bg/scene_pet_pool.jpg?v=302",
                upgradedPoolUrl);

            string absUrl = AssetLoadScheduler.BuildCdnUrl(baseUrl, prefix, "https://example.com/a.png", "290");
            Assert.AreEqual("https://example.com/a.png", absUrl);
        }

        [Test]
        public void SourceGuards_EnforceNonReadableDecode_LazyLoading_AndWeChatDiskCache()
        {
            string root = FindRepoRoot();

            string assetLoaderRaw = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/Core/AssetLoader.cs"));
            string assetLoaderCode = StripLineComments(assetLoaderRaw);
            Assert.IsFalse(assetLoaderCode.Contains("UnityWebRequestTexture.GetTexture"),
                "AssetLoader 不得使用 UnityWebRequestTexture.GetTexture（会在网络回调内同步解码且默认 readable=true 翻倍 WASM 内存）");
            Assert.IsFalse(assetLoaderCode.Contains("Application.version"),
                "AssetLoader 下载 URL 不得拼接 Application.version 击穿本地闪存缓存");
            Assert.IsTrue(assetLoaderCode.Contains("tex.LoadImage(dec.RawBytes, true)"),
                "AssetLoader 必须以 markNonReadable=true 解码纹理，上传 GPU 后释放 WASM CPU 像素副本");
            Assert.IsTrue(assetLoaderCode.Contains("DecodeFrameBudgetMs"),
                "AssetLoader 必须包含 Stopwatch 单帧解码时间预算门控");

            string teamSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/TeamView.cs"));
            string codexSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/CodexView.cs"));
            string shopSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/ShopView.cs"));
            Assert.IsTrue(teamSrc.Contains("CreateLazySpriteImage"), "TeamView 屏外候选宠卡必须启用视口懒加载");
            Assert.IsTrue(codexSrc.Contains("CreateLazySpriteImage"), "CodexView 屏外图鉴卡必须启用视口懒加载");
            Assert.IsTrue(shopSrc.Contains("CreateLazySpriteImage"), "ShopView 屏外碎片卡必须启用视口懒加载");

            string titleSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/TitleView.cs"));
            Assert.IsTrue(titleSrc.Contains("PrewarmForStageEntry"), "TitleView 打开关卡弹框时必须触发编队前瞻预热");

            string miniCfg = File.ReadAllText(Path.Combine(root, "unity/Assets/WX-WASM-SDK-V2/Editor/MiniGameConfig.asset"));
            Assert.IsTrue(miniCfg.Contains("assets_cdn"), "MiniGameConfig.asset 必须将 assets_cdn 纳入 bundlePathIdentifier");

            string wxPatchPy = File.ReadAllText(Path.Combine(root, "scripts/patch-unity-wx-export.py"));
            Assert.IsTrue(wxPatchPy.Contains("assets_cdn") && wxPatchPy.Contains("patch_unity_namespace_cache"),
                "patch-unity-wx-export.py 必须强制修补 unity-namespace.js 开启 assets_cdn 闪存缓存");
        }

        private static string StripLineComments(string src)
        {
            var sb = new System.Text.StringBuilder(src.Length);
            using (var sr = new StringReader(src))
            {
                string line;
                while ((line = sr.ReadLine()) != null)
                {
                    string trimmed = line.TrimStart();
                    if (trimmed.StartsWith("//", StringComparison.Ordinal)) continue;
                    int idx = line.IndexOf("//", StringComparison.Ordinal);
                    if (idx >= 0 && !line.Contains("://")) line = line.Substring(0, idx);
                    sb.AppendLine(line);
                }
            }
            return sb.ToString();
        }
    }
}
