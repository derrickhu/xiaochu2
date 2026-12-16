using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// 首页 V2 青绿仙境庭院与无框八玉阶回归守护：
    /// 验证五大五行仙庭全景底图物理存在、CDN 上传正则覆盖、核心结构组件齐备且保留关卡详情前瞻预热。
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
        }
    }
}
