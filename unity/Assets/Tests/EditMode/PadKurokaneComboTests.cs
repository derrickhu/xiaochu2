using System;
using System.IO;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// 智龙迷城方案 A（硬核铁黑棱角连击 + 大整数紧凑尾数立体位图倍率）全量回归守卫：
    /// 1. 验证 6 档色阶（gold/ice/amber/blood/violet/mythic）全部 90 张铁黑棱角烘焙贴图与 .meta 物理存在且体积合法；
    /// 2. 验证 BattleHudView 已升级为巨幅连击位图 + 同源立体位图总倍率 UpdatePadMultiplierBitmapRow；
    /// 3. 验证 BattleBoardView 原位棋盘连击印章已接入 combo_unit_* 与 TryBuildBoardMultBitmapRow 立体倍率及同步脉冲。
    /// </summary>
    public sealed class PadKurokaneComboTests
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
        public void All90KurokaneComboSprites_ExistWithMeta_AndValidSize()
        {
            string root = FindRepoRoot();
            string comboDir = Path.Combine(root, "unity/Assets/Resources/Art/subpackages/pkg-battle/images/ui/battle/combo");
            string[] styles = { "gold", "ice", "amber", "blood", "violet", "mythic" };
            string[] milestones = { "break", "wushuang", "shenwei", "tianxuan", "chuanshuo", "shenhua" };

            int checkedCount = 0;
            for (int s = 0; s < styles.Length; s++)
            {
                string st = styles[s];
                for (int d = 0; d < 10; d++)
                {
                    string f = Path.Combine(comboDir, $"combo_digit_{st}_{d}.png");
                    Assert.IsTrue(File.Exists(f), $"缺失铁黑棱角连击数字贴图: {f}");
                    Assert.IsTrue(File.Exists(f + ".meta"), $"缺失连击数字 .meta: {f}.meta");
                    Assert.IsTrue(new FileInfo(f).Length >= 2048, $"连击数字体积异常过小: {f}");
                    checkedCount++;
                }

                string[] extras =
                {
                    $"combo_label_{st}.png",
                    $"combo_unit_{st}.png",
                    $"combo_sym_{st}_x.png",
                    $"combo_sym_{st}_dot.png",
                };
                for (int e = 0; e < extras.Length; e++)
                {
                    string f = Path.Combine(comboDir, extras[e]);
                    Assert.IsTrue(File.Exists(f), $"缺失铁黑棱角连击配套贴图: {f}");
                    Assert.IsTrue(File.Exists(f + ".meta"), $"缺失配套 .meta: {f}.meta");
                    Assert.IsTrue(new FileInfo(f).Length >= 1024, $"连击配套贴图体积异常过小: {f}");
                    checkedCount++;
                }
            }

            for (int m = 0; m < milestones.Length; m++)
            {
                string f = Path.Combine(comboDir, $"combo_ms_{milestones[m]}.png");
                Assert.IsTrue(File.Exists(f), $"缺失铁黑棱角里程碑印章: {f}");
                Assert.IsTrue(File.Exists(f + ".meta"), $"缺失里程碑 .meta: {f}.meta");
                Assert.IsTrue(new FileInfo(f).Length >= 2048, $"里程碑印章体积异常过小: {f}");
                checkedCount++;
            }

            Assert.AreEqual(90, checkedCount, "应完整守护全部 90 张铁黑棱角连击与倍率位图");
        }

        [Test]
        public void BattleHudAndBoard_WireKurokaneComboAndBitmapMultiplierRows()
        {
            string root = FindRepoRoot();
            string hudSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleHudView.cs"));
            string boardSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleBoardView.cs"));

            Assert.IsTrue(hudSrc.Contains("UpdatePadMultiplierBitmapRow(") && hudSrc.Contains("combo_sym_{style}_x.png") && hudSrc.Contains("combo_sym_{style}_dot.png"),
                "BattleHudView 必须使用同源铁黑棱角位图渲染中央巨幅总倍率（× + 大整数 + 紧凑小数位）");
            Assert.IsTrue(hudSrc.Contains("float digitH750 = combo >= 12 ? 106f"),
                "BattleHudView 中央连击数字必须采用 86~106px 压场大字号体量");
            Assert.IsTrue(boardSrc.Contains("combo_unit_{bmpStyle}.png") && boardSrc.Contains("TryBuildBoardMultBitmapRow("),
                "BattleBoardView 原位棋盘连击印章必须采用烘焙「连」字与同源立体位图局部倍率");
            Assert.IsTrue(boardSrc.Contains("prev.PulseT = 0.14f"),
                "BattleBoardView 必须保留 PAD 全盘印章同步轻跳脉冲反馈");
        }
    }
}
