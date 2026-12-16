using System;
using System.IO;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// 编队页 2026 T0 无厚框流光琉璃卡与暗玉玻璃容器回归守卫：
    /// 1. 验证全部 12 张 2026 T0 无厚框琉璃卡底/细边与暗玉玻璃容器/胶囊/翡翠主按钮物理落盘并含 .meta，且 9-Slice 贴图已登记在 ArtImporter.cs；
    /// 2. 验证 TeamView.cs 彻底淘汰旧版老气雕花厚框与米黄托盘，全量接入无厚框琉璃细边与暗玉玻璃容器；
    /// 3. 验证候选卡等级文本 Lv. 与细边之间保持安全留白（零压框重叠）。
    /// </summary>
    public sealed class TeamGlassCraftTests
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
        public void All12TeamGlassFoilAssets_ExistWithMeta_AndNineSliceRegistered()
        {
            string root = FindRepoRoot();
            string artRoot = Path.Combine(root, "unity/Assets/Resources/Art");
            string importerSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/Editor/ArtImporter.cs"));

            string[] fullBleedAssets =
            {
                "images/ui/t0/team_glass_card_bg_r.png",
                "images/ui/t0/team_glass_card_bg_sr.png",
                "images/ui/t0/team_glass_card_bg_ssr.png",
                "images/ui/t0/team_glass_card_bg_ur.png",
                "images/ui/t0/team_glass_card_rim_r.png",
                "images/ui/t0/team_glass_card_rim_sr.png",
                "images/ui/t0/team_glass_card_rim_ssr.png",
                "images/ui/t0/team_glass_card_rim_ur.png",
            };
            string[] nineSliceAssets =
            {
                "images/ui/t0/team_roster_glass_dock.png",
                "images/ui/t0/team_cta_jade_glass.png",
                "images/ui/t0/team_pill_gold_glass.png",
                "images/ui/t0/team_pill_obsidian_glass.png",
            };

            for (int i = 0; i < fullBleedAssets.Length; i++)
            {
                string full = Path.Combine(artRoot, fullBleedAssets[i]);
                Assert.IsTrue(File.Exists(full), $"缺失编队无厚框琉璃卡资源: {full}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺失编队无厚框琉璃卡 .meta: {full}.meta");
                Assert.IsTrue(new FileInfo(full).Length >= 4096, $"编队琉璃卡贴图体积异常: {full}");
            }

            for (int i = 0; i < nineSliceAssets.Length; i++)
            {
                string full = Path.Combine(artRoot, nineSliceAssets[i]);
                Assert.IsTrue(File.Exists(full), $"缺失编队暗玉玻璃容器贴图: {full}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺失编队暗玉玻璃容器 .meta: {full}.meta");
                string fname = Path.GetFileName(nineSliceAssets[i]);
                Assert.IsTrue(importerSrc.Contains(fname), $"ArtImporter.cs 未注册 9-Slice 切边守护: {fname}");
            }
        }

        [Test]
        public void TeamView_Uses2026BorderlessGlassFoilSuite_ZeroLegacyChunkyFrames()
        {
            string root = FindRepoRoot();
            string teamSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/TeamView.cs"));

            // 必用 2026 无厚框琉璃与暗玉玻璃容器套件
            Assert.IsTrue(teamSrc.Contains("UiKit.TeamGlassCardBgPath("), "TeamView 候选卡须使用 2026 无厚框琉璃意境卡底");
            Assert.IsTrue(teamSrc.Contains("UiKit.MountGlassFoilRarityCardFrame("), "TeamView 候选卡须使用 2026 极细流光琉璃卡边");
            Assert.IsTrue(teamSrc.Contains("UiKit.TeamRosterGlassDockPath"), "TeamView 灵宠池托盘与战术面板须使用暗玉流光玻璃舱");
            Assert.IsTrue(teamSrc.Contains("UiKit.CreateGlassJadeCtaButton("), "TeamView 主确认按钮须使用翡翠流光玻璃主钮");
            Assert.IsTrue(teamSrc.Contains("UiKit.TeamPillGoldGlassPath") && teamSrc.Contains("UiKit.TeamPillObsidianGlassPath"),
                "TeamView 筛选条、敌情栏与脚前徽章须使用流金/暗玉玻璃胶囊");

            // 严禁回退老气雕花厚框与米黄纸板托盘
            Assert.IsFalse(teamSrc.Contains("MountT0RarityCardFrame"), "TeamView 禁止回退老气厚雕花卡框 MountT0RarityCardFrame");
            Assert.IsFalse(teamSrc.Contains("T0RosterTrayPath"), "TeamView 禁止回退米黄纸板托盘 T0RosterTrayPath");
            Assert.IsFalse(teamSrc.Contains("T0ScrollJadePath"), "TeamView 禁止回退旧卷轴弹窗 T0ScrollJadePath");
            Assert.IsFalse(teamSrc.Contains("T0InlayJadePath"), "TeamView 禁止回退旧厚框玄翠内槽 T0InlayJadePath");
            Assert.IsFalse(teamSrc.Contains("T0MiniBtnJadePath") || teamSrc.Contains("T0MiniBtnGoldPath"),
                "TeamView 禁止回退旧厚边六角微钮 T0MiniBtn*");
            Assert.IsFalse(teamSrc.Contains("T0HeaderPlaqueJadePath"), "TeamView 顶栏标题禁止回退旧厚云雕匾");
            Assert.IsFalse(teamSrc.Contains("CreateT0SculptedButton"), "TeamView 主钮禁止回退旧雕花按钮");

            // 等级文字安全内收守卫（left>=14, bottom>=10，远离 3px 细边零碰撞）
            Assert.IsTrue(teamSrc.Contains("AnchorBottomLeft((RectTransform)lvTxt.transform, 14f, 10f,"),
                "TeamView 候选卡 Lv.XX 必须保持 (14, 10) 安全内收边距避免与细边重叠");
        }
    }
}
