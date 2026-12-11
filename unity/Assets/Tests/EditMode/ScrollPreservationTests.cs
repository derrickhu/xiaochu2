using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 全局滚动列表交互保位回归测试：
    /// - 验证 ScrollMath 像素滚动裁剪与可见网格区间计算的数学正确性（零负值、零越界、零空白闪烁）；
    /// - 源码门禁守护商店碎片坊市原位连点刷新 + 全游所有可滚动页面/弹窗（ShopView / ModalOverlays / CodexView /
    ///   PetDetailView / RankHallView / TeamView）在页内操作时严格保持当前滚动位置、仅切页签/换对象时归顶。
    /// </summary>
    public sealed class ScrollPreservationTests
    {
        private static string ResolveUiDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string c1 = Path.Combine(dir.FullName, "unity", "Assets", "Scripts", "UI");
                    if (Directory.Exists(c1)) return c1;
                    string c2 = Path.Combine(dir.FullName, "Assets", "Scripts", "UI");
                    if (Directory.Exists(c2)) return c2;
                }
            }
            Assert.IsTrue(false, "无法定位 unity/Assets/Scripts/UI 目录");
            return string.Empty;
        }

        private static string ReadUiFile(string fileName)
        {
            string p = Path.Combine(ResolveUiDir(), fileName);
            Assert.IsTrue(File.Exists(p), $"缺少 UI 源码文件: {p}");
            return File.ReadAllText(p);
        }

        private static void AssertContains(string needle, string haystack, string context)
        {
            Assert.IsTrue(haystack.IndexOf(needle, StringComparison.Ordinal) >= 0,
                $"{context} 缺少关键保位调用: {needle}");
        }

        [Test]
        public void ComputeClampedScrollY_PreservesMidOffsetAndClampsBoundaries()
        {
            // 中段精确保位（零漂移）
            Assert.AreEqual(640.0, ScrollMath.ComputeClampedScrollY(640f, contentHeight: 2800f, viewportHeight: 1200f), 0.001);

            // 内容变短后安全裁至新底线（不越底留白）
            Assert.AreEqual(800.0, ScrollMath.ComputeClampedScrollY(1500f, contentHeight: 2000f, viewportHeight: 1200f), 0.001);

            // 内容不足一屏时恒归 0
            Assert.AreEqual(0.0, ScrollMath.ComputeClampedScrollY(420f, contentHeight: 900f, viewportHeight: 1200f), 0.001);
            Assert.AreEqual(0.0, ScrollMath.ComputeClampedScrollY(420f, contentHeight: 1200f, viewportHeight: 1200f), 0.001);

            // 负值 / NaN / Infinity 防御归 0
            Assert.AreEqual(0.0, ScrollMath.ComputeClampedScrollY(-120f, contentHeight: 2400f, viewportHeight: 1200f), 0.001);
            Assert.AreEqual(0.0, ScrollMath.ComputeClampedScrollY(float.NaN, contentHeight: 2400f, viewportHeight: 1200f), 0.001);
            Assert.AreEqual(0.0, ScrollMath.ComputeClampedScrollY(float.PositiveInfinity, contentHeight: 2400f, viewportHeight: 1200f), 0.001);
        }

        [Test]
        public void ComputeVisibleGridRange_DeepScrollBuildsVisibleRowsSynchronously()
        {
            // 归顶时构建首屏 [0, 12)
            var topRange = ScrollMath.ComputeVisibleGridRange(
                scrollY: 0f, viewportHeight: 1300f, padTop: 12f, rowHeight: 411f, rowGap: 23f,
                cols: 3, totalCount: 90, minSyncCount: 12);
            Assert.AreEqual(0, topRange.startIndex);
            Assert.GreaterOrEqual(topRange.endExclusive, 12);

            // 深滚至第 7 行附近（scrollY=2800px，step=434px → row≈6.4）必须同步覆盖可见行，绝不只建 0..11 导致屏中空白
            var deepRange = ScrollMath.ComputeVisibleGridRange(
                scrollY: 2800f, viewportHeight: 1300f, padTop: 12f, rowHeight: 411f, rowGap: 23f,
                cols: 3, totalCount: 90, minSyncCount: 12);
            Assert.Greater(deepRange.startIndex, 0, "深滚时同步窗口起点应跟随视口下移");
            Assert.IsTrue(deepRange.startIndex <= 18, $"同步窗口须包含视口首行前缓冲，actual={deepRange.startIndex}");
            Assert.GreaterOrEqual(deepRange.endExclusive, 30, "同步窗口须覆盖视口可见全行");
            Assert.IsTrue(deepRange.endExclusive <= 90, $"同步窗口不得越过总数，actual={deepRange.endExclusive}");

            // 触底夹紧不越界
            var botRange = ScrollMath.ComputeVisibleGridRange(
                scrollY: 99999f, viewportHeight: 1300f, padTop: 12f, rowHeight: 411f, rowGap: 23f,
                cols: 3, totalCount: 25, minSyncCount: 12);
            Assert.AreEqual(25, botRange.endExclusive);
            Assert.GreaterOrEqual(botRange.endExclusive - botRange.startIndex, 12);

            // 空列表安全返回 (0, 0)
            var emptyRange = ScrollMath.ComputeVisibleGridRange(0f, 1200f, 12f, 400f, 20f, 3, 0);
            Assert.AreEqual(0, emptyRange.startIndex);
            Assert.AreEqual(0, emptyRange.endExclusive);
        }

        [Test]
        public void UiKit_ScrollAutoRefitAndFinalize_NeverForceSnapWhenRestoring()
        {
            string src = ReadUiFile("UiKit.cs");
            AssertContains("public bool HasSavedContentY;", src, "UiKit");
            AssertContains("public void RebuildAndRestore(", src, "UiKit");
            AssertContains("FinalizeScrollLayout(ScrollRect sr, bool snapToTop = true, float? restoreContentY = null)", src, "UiKit");
            AssertContains("NotifyLazySpritesIn(", src, "UiKit");
            AssertContains("CaptureFirstScrollState(", src, "UiKit");
            AssertContains("RestoreScrollState(", src, "UiKit");
            AssertContains("UpdateShopPillButtonVisual(", src, "UiKit");
        }

        [Test]
        public void ShopView_ShardMarketRefreshesInPlaceAndAllTabsPreserveScrollOnAction()
        {
            string src = ReadUiFile("ShopView.cs");

            // 碎片购买核心热路径必须走零销毁原位刷新，彻底杜绝跳顶与立绘闪烁
            AssertContains("RefreshShardMarketInPlace(pd);", src, "ShopView");
            int inPlaceCalls = Regex.Matches(src, @"RefreshShardMarketInPlace\s*\(").Count;
            Assert.GreaterOrEqual(inPlaceCalls, 4, "ShardMarket（卡片购买 / 万能碎片 / 推荐快捷购买 + 方法定义）必须全部走原位刷新");

            // 特惠 / 碎片 / 宝库三个 ScrollRect 均不得再硬编码 FinalizeScrollLayout(sr, snapToTop: true)
            Assert.IsFalse(
                src.Contains("UiKit.FinalizeScrollLayout(sr, snapToTop: true)"),
                "ShopView 禁止硬编码 snapToTop: true 忽略已保存滚动偏移");
            int restoreCalls = Regex.Matches(src, @"UiKit\.FinalizeScrollLayout\(sr,\s*snapToTop:\s*!restoreScrollY\.HasValue,\s*restoreContentY:\s*restoreScrollY\)").Count;
            Assert.AreEqual(3, restoreCalls, "ShopView 三个滚动页签（Deals/Shard/Honor）必须全部透传 restoreScrollY");

            // 切换页签与首次 Init 仍须明确归顶
            int resetCalls = Regex.Matches(src, @"BuildScene\(preserveScroll:\s*false\)").Count;
            Assert.GreaterOrEqual(resetCalls, 2, "ShopView.Init 与底栏切页签必须显式 preserveScroll: false 归顶");
        }

        [Test]
        public void ModalOverlays_RebuildAutomaticallyCapturesAndRestoresScrollState()
        {
            string src = ReadUiFile("ModalOverlays.cs");
            int captureIdx = src.IndexOf("UiKit.CaptureFirstScrollState(holder)", StringComparison.Ordinal);
            int clearIdx = src.IndexOf("UiKit.ClearChildren(holder)", StringComparison.Ordinal);
            int restoreIdx = src.IndexOf("UiKit.RestoreScrollState(holder, savedScroll)", StringComparison.Ordinal);

            Assert.Greater(captureIdx, 0, "ModalOverlays.rebuild 必须采集当前滚动状态");
            Assert.Greater(clearIdx, captureIdx, "CaptureFirstScrollState 必须在 ClearChildren 之前执行");
            Assert.Greater(restoreIdx, clearIdx, "RestoreScrollState 必须在重建内容之后执行");
        }

        [Test]
        public void CodexPetDetailRankAndTeamViews_PreserveScrollOnInPlaceActions()
        {
            // 1. CodexView：招募/领奖/详情返回均保位，仅切筛选归顶
            string codex = ReadUiFile("CodexView.cs");
            AssertContains("UiKit.CaptureScrollY(_scrollRect)", codex, "CodexView");
            AssertContains("UiKit.ComputeVisibleGridRange(", codex, "CodexView");
            AssertContains("UiKit.RestoreVerticalScrollY(sr, restoreScrollY.Value)", codex, "CodexView");
            AssertContains("_hasPendingReturnScroll = true;", codex, "CodexView");
            AssertContains("BuildScene(preserveScroll: false);", codex, "CodexView");

            // 2. PetDetailView：换肤/附灵/升星/里程碑/上阵均保位，仅首次打开与切宠归顶
            string detail = ReadUiFile("PetDetailView.cs");
            AssertContains("UiKit.CaptureScrollY(_infoScroll)", detail, "PetDetailView");
            AssertContains("UiKit.FinalizeScrollLayout(sr, snapToTop: !restoreScrollY.HasValue, restoreContentY: restoreScrollY)", detail, "PetDetailView");
            Assert.GreaterOrEqual(Regex.Matches(detail, @"BuildScene\(preserveScroll:\s*false\)").Count, 2,
                "PetDetailView.Init 与左右切宠必须 preserveScroll: false 归顶");

            // 3. RankHallView：冲榜进度奖励弹窗领取保位，切榜页签归顶
            string rank = ReadUiFile("RankHallView.cs");
            AssertContains("ShowProgressRewards(RankBoardKind tabBoard, bool preserveScroll = false)", rank, "RankHallView");
            AssertContains("ShowProgressRewards(tabBoard, preserveScroll: true);", rank, "RankHallView");
            AssertContains("UiKit.RestoreVerticalScrollY(sr, _savedRewardScrollY);", rank, "RankHallView");

            // 4. TeamView：切波次/卸助战/Refresh/详情返回均保位（像素级而非脆弱的 verticalNormalizedPosition）
            string team = ReadUiFile("TeamView.cs");
            AssertContains("UiKit.CaptureScrollY(_poolScroll)", team, "TeamView");
            AssertContains("UiKit.ComputeVisibleGridRange(", team, "TeamView");
            AssertContains("UiKit.RestoreVerticalScrollY(sr, restoreScrollY.Value)", team, "TeamView");
            AssertContains("RebuildCandidatePool(preserveScroll: true);", team, "TeamView");
            AssertContains("_hasPendingReturnScroll = true;", team, "TeamView");
            Assert.IsFalse(team.Contains("_poolScroll.verticalNormalizedPosition"),
                "TeamView 应统一改用像素级 CaptureScrollY/RestoreVerticalScrollY，避免高度微调导致跳位");
        }
    }
}
