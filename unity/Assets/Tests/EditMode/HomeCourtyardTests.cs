using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 首页 V2 青绿仙境庭院与无框八玉阶回归守护：
    /// 验证五大五行仙庭全景底图物理存在、CDN 上传正则覆盖、5 宠三层透视阵型零重叠与侧坞净空、以及已通前章允许直接重打。
    /// </summary>
    public sealed class HomeCourtyardTests
    {
        private static string ResolveAssetsDir()
        {
            string dir = Path.GetFullPath("Assets");
            if (Directory.Exists(dir)) return dir;
            return Path.GetFullPath("unity/Assets");
        }

        [Test]
        public void AllFiveElementCourtyardBackgrounds_ExistOnDisk_AndWoodIsBundledForFrame0()
        {
            string assets = ResolveAssetsDir();
            string resWood = Path.Combine(assets, "Resources", "Art", "images", "bg", "home_courtyard_wood.jpg");
            Assert.IsTrue(File.Exists(resWood), $"首页首屏 0ms 青绿庭院底图缺失: {resWood}");

            string[] elements = { "wood", "water", "fire", "metal", "earth" };
            foreach (string el in elements)
            {
                string cdnPath = Path.Combine(assets, "ArtCdn", "subpackages", "pkg-scene", "images", "bg", $"home_courtyard_{el}.jpg");
                Assert.IsTrue(File.Exists(cdnPath), $"CDN 仙庭底图缺失: {cdnPath}");
            }
        }

        [Test]
        public void ResolveHomeCourtyardBgPath_AllReferencedPathsExist_AndAreCoveredByCdnUploader()
        {
            string assets = ResolveAssetsDir();
            string titleSrc = File.ReadAllText(Path.Combine(assets, "Scripts", "UI", "TitleView.cs"));
            var matches = Regex.Matches(titleSrc, "\"((?:subpackages/pkg-scene/)?images/bg/home_courtyard_[a-z]+\\.jpg)\"");
            Assert.GreaterOrEqual(matches.Count, 5, "TitleView.ResolveHomeCourtyardBgPath 应覆盖全部 5 套五行仙庭底图");

            foreach (Match m in matches)
            {
                string logical = m.Groups[1].Value;
                string resFile = Path.Combine(assets, "Resources", "Art", logical.Replace('/', Path.DirectorySeparatorChar));
                string cdnFile = Path.Combine(assets, "ArtCdn", logical.Replace('/', Path.DirectorySeparatorChar));
                Assert.IsTrue(
                    File.Exists(resFile) || File.Exists(cdnFile),
                    $"TitleView 引用的仙庭底图 '{logical}' 不存在");
            }

            string repoRoot = Path.GetFullPath(Path.Combine(assets, "..", ".."));
            string cdnScript = Path.Combine(repoRoot, "scripts", "upload-unity-cdn.mjs");
            if (File.Exists(cdnScript))
            {
                string js = File.ReadAllText(cdnScript);
                Assert.IsTrue(js.Contains("home_courtyard_"), "upload-unity-cdn.mjs 必须包含 home_courtyard_* CDN 上传匹配规则");
            }
        }

        [Test]
        public void TitleView_ContainsV2CourtyardFilamentSwitcherDualCta_AndPreservesPrewarm()
        {
            string assets = ResolveAssetsDir();
            string src = File.ReadAllText(Path.Combine(assets, "Scripts", "UI", "TitleView.cs"));
            Assert.IsTrue(src.Contains("BuildLivingCourtyardStage"), "缺少庭院活体灵宠舞台方法");
            Assert.IsTrue(src.Contains("BuildChapterProgressFilament"), "缺少无框八玉阶进度细线方法");
            Assert.IsTrue(src.Contains("BuildStageSwitcherHeader"), "缺少无框关名切换行方法");
            Assert.IsTrue(src.Contains("BuildHomeDualStartCta"), "缺少双联开战/编队主行动钮");
            Assert.IsTrue(src.Contains("PrewarmForStageEntry"), "打开关卡详情必须保留编队前瞻预热");
            Assert.IsTrue(src.Contains("QuickNextChapterBtn"), "已通前章必须保留顶部一键前往最新章入口");
        }

        [Test]
        public void ComputeCourtyardPlacements_ZeroOverlapAndWithinWingSafeCorridor_AllCountsAndAspectRatios()
        {
            var profiles = new[]
            {
                (name: "std_9x16", actualH: 1920f, switcherTopY: -508f),
                (name: "tall_195_safe", actualH: 2340f, switcherTopY: -684f),
                (name: "tall_195_nobot", actualH: 2340f, switcherTopY: -716f),
            };

            const float wingInnerEdgeX = HomeCourtyardLayout.WingDockInnerEdgeX;
            const float safeCorridorHalfW = HomeCourtyardLayout.SafeCorridorHalfWidth;

            foreach (var p in profiles)
            {
                for (int n = 1; n <= 5; n++)
                {
                    var slots = HomeCourtyardLayout.ComputePlacements(n, p.actualH, p.switcherTopY);
                    Assert.AreEqual(n, slots.Count, $"[{p.name} n={n}] 站位数量不匹配");

                    // 1. 画家顺序：主队长永远最后渲染且 FeetY 从远到近单调不增
                    var last = slots[slots.Count - 1];
                    Assert.IsTrue(last.IsHero && last.TeamIndex == 0, $"[{p.name} n={n}] 主队长必须在最前景渲染");
                    for (int i = 1; i < slots.Count; i++)
                    {
                        Assert.IsTrue(
                            slots[i].FeetY <= slots[i - 1].FeetY + 0.01f,
                            $"[{p.name} n={n}] 画家顺序违例: slot[{i}].FeetY={slots[i].FeetY} > slot[{i - 1}].FeetY={slots[i - 1].FeetY}");
                    }

                    // 2. 全员在左右侧坞（±382px）安全净空内 + 脚底严格高于关名切换行
                    for (int i = 0; i < slots.Count; i++)
                    {
                        var s = slots[i];
                        float outerEdge = Math.Abs(s.X) + s.VisualHalfWidth;
                        Assert.IsTrue(
                            outerEdge <= safeCorridorHalfW,
                            $"[{p.name} n={n}] slot[{i}] 侵入侧坞: |x|({Math.Abs(s.X)}) + halfW({s.VisualHalfWidth:F1}) = {outerEdge:F1} > {safeCorridorHalfW} (侧坞内边 {wingInnerEdgeX})");
                        Assert.Greater(s.FeetY, p.switcherTopY + 20f, $"[{p.name} n={n}] slot[{i}] 脚底过于贴近关名切换行");
                    }

                    // 3. 任意两只灵宠保守视觉包围盒严格零重叠
                    for (int i = 0; i < slots.Count; i++)
                    {
                        for (int j = i + 1; j < slots.Count; j++)
                        {
                            var a = slots[i];
                            var b = slots[j];
                            bool xOverlap = (a.X - a.VisualHalfWidth) < (b.X + b.VisualHalfWidth)
                                && (b.X - b.VisualHalfWidth) < (a.X + a.VisualHalfWidth);
                            bool yOverlap = a.FeetY < b.VisualTopY && b.FeetY < a.VisualTopY;
                            Assert.IsFalse(
                                xOverlap && yOverlap,
                                $"[{p.name} n={n}] 灵宠重叠! slot[{i}](x={a.X:F1},y={a.FeetY:F1}..{a.VisualTopY:F1},hw={a.VisualHalfWidth:F1}) vs slot[{j}](x={b.X:F1},y={b.FeetY:F1}..{b.VisualTopY:F1},hw={b.VisualHalfWidth:F1})");
                        }
                    }

                    // 4. 满编 5 宠检查三层透视阶梯与后排中轴视窗
                    if (n == 5)
                    {
                        var backL = slots[0];
                        var backR = slots[1];
                        var midL = slots[2];
                        var hero = slots[4];
                        Assert.Greater(hero.VisH, midL.VisH, $"[{p.name}] 主队长必须大于中排");
                        Assert.Greater(midL.VisH, backL.VisH, $"[{p.name}] 中排必须大于后排");
                        float centerWindow = (backR.X - backR.VisualHalfWidth) - (backL.X + backL.VisualHalfWidth);
                        Assert.GreaterOrEqual(centerWindow, 80f, $"[{p.name}] 后排中轴远景视窗过窄: {centerWindow:F1}px");
                    }
                }
            }
        }

        [Test]
        public void ShouldPrimaryCtaFightSelectedStage_AllowsReplayingClearedEarlierChapters()
        {
            // 已通关前置章节（如第 5 章全通、第 6 章已解锁）且未手动点切关：主按钮仍必须允许直接重打当前关！
            Assert.IsTrue(
                HomeCourtyardLayout.ShouldPrimaryCtaFightSelectedStage(
                    userPickedStage: false,
                    hasNextUncleared: false,
                    hasNextChapter: true,
                    isFinalChapter: false),
                "回看已全通前章时主行动按钮不得劫持为前往下一章而阻断挑战");

            // 普通推图前沿关：主按钮直接开战
            Assert.IsTrue(
                HomeCourtyardLayout.ShouldPrimaryCtaFightSelectedStage(
                    userPickedStage: false,
                    hasNextUncleared: true,
                    hasNextChapter: false,
                    isFinalChapter: false));

            // 全游最终章全部通关且未手动切选：保留终局分流（精英/魔神/试炼塔/通天塔）
            Assert.IsFalse(
                HomeCourtyardLayout.ShouldPrimaryCtaFightSelectedStage(
                    userPickedStage: false,
                    hasNextUncleared: false,
                    hasNextChapter: false,
                    isFinalChapter: true));

            // 全游最终章手动切选具体关卡重打：仍可直接开战
            Assert.IsTrue(
                HomeCourtyardLayout.ShouldPrimaryCtaFightSelectedStage(
                    userPickedStage: true,
                    hasNextUncleared: false,
                    hasNextChapter: false,
                    isFinalChapter: true));
        }
    }
}
