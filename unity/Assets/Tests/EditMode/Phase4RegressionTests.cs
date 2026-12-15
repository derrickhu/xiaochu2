using System;
using System.IO;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 4A 确定性单测与 AAA UI 品质防回归门禁：
    /// 1. 强制锁定 TeamPetDecisionSheet 底部所有操作按钮统一使用 UiKit.CreateActionButton（4× 立体琉璃雕金母版），杜绝退化回平色方框；
    /// 2. 强制锁定 TeamPetDecisionSheet 描述区带技能圆徽、双队长圆徽、菱花分隔线及 7×6 大盘显式标注；
    /// 3. 强制锁定 TeamView（候选卡 7×6 徽章 + 台座丝带 + 指令牌点名触发宠）、PetDetailView（浮空 7×6 徽章 + 队长流派卡）、BattleView（开战 7×6 生效提示）四处透明告知；
    /// 4. 校验全部 4 只 7×6 天元大盘灵宠（厚土娘娘 / 雷纹玉蝉 / 混沌骨狐 / 星轮机关兽）稳定解析为 GrandBoard7x6。
    /// </summary>
    public sealed class Phase4RegressionTests
    {
        private BalanceDatabase _db;
        private string _scriptsRoot;

        [OneTimeSetUp]
        public void SetUp()
        {
            string[] candidates =
            {
                Path.Combine(AppContext.BaseDirectory, "Data", "balance.json"),
                Path.GetFullPath("Assets/Resources/Data/balance.json"),
                Path.GetFullPath("unity/Assets/Resources/Data/balance.json"),
            };
            foreach (var p in candidates)
            {
                if (File.Exists(p))
                {
                    _db = BalanceDatabase.LoadFromJson(File.ReadAllText(p));
                    break;
                }
            }
            if (_db == null) throw new FileNotFoundException("balance.json not found");

            string[] scriptRoots =
            {
                Path.GetFullPath("Assets/Scripts"),
                Path.GetFullPath("unity/Assets/Scripts"),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Assets", "Scripts")),
                Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Assets", "Scripts")),
            };
            foreach (var r in scriptRoots)
            {
                if (Directory.Exists(r))
                {
                    _scriptsRoot = r;
                    break;
                }
            }
        }

        [Test]
        public void TeamPetDecisionSheet_UsesOnlySculptedActionButtons_AndRichIconCards()
        {
            Assert.IsNotNull(_scriptsRoot);
            string src = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "TeamPetDecisionSheet.cs"));

            Assert.IsFalse(src.Contains("UiKit.CreateButton("), "编队详情浮卡底部按钮严禁使用平色 UiKit.CreateButton，必须全员采用 4× 立体琉璃雕金 CreateActionButton！");
            Assert.IsTrue(src.Contains("UiKit.CreateActionButton("), "编队详情浮卡底部按钮必须使用 UiKit.CreateActionButton");
            Assert.IsTrue(src.Contains("CreateSkillCircleIcon("), "编队详情浮卡主动技区必须呈现圆形技能图标徽章");
            Assert.IsTrue(src.Contains("LeaderMedallion"), "编队详情浮卡队长流派区必须呈现皇冠/大盘圆徽");
            Assert.IsTrue(src.Contains("ActionDockDivider"), "描述区与操作坞之间必须保留菱花鎏金分隔线");
            Assert.IsTrue(src.Contains("Header7x6Pill") && src.Contains("设为主/副队长即扩为 7×6 盘面"),
                "编队详情浮卡必须显式告知 7×6 大盘触发宠的触发方式与恢复方式");
        }

        [Test]
        public void GrandBoard7x6_FourFlagshipPets_AndFourScreenTransparencyGuards()
        {
            string[] ids7x6 = { "pet_010", "pet_013", "pet_018", "pet_029" };
            for (int i = 0; i < ids7x6.Length; i++)
            {
                var pet = _db.GetPet(ids7x6[i]);
                Assert.IsNotNull(pet, $"7×6 灵宠 {ids7x6[i]} 必须存在");
                var prof = LeaderArchetypeEngine.ResolveProfile(pet);
                Assert.IsNotNull(prof);
                Assert.AreEqual(LeaderArchetypeKind.GrandBoard7x6, prof.Kind);
                Assert.IsTrue(prof.Enables7x6Board);
                Assert.IsFalse(string.IsNullOrEmpty(prof.PetName));
            }

            Assert.IsNotNull(_scriptsRoot);
            string teamSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "TeamView.cs"));
            string detailSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "PetDetailView.cs"));
            string battleSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "BattleView.cs"));

            Assert.IsTrue(teamSrc.Contains("Grand7x6Tag"), "编队候选灵宠格必须显示 7×6 徽章");
            Assert.IsTrue(teamSrc.Contains("主队长·7×6") && teamSrc.Contains("副队长·7×6"), "编队 5 槽舞台丝带必须标注 7×6 触发队长");
            Assert.IsTrue(teamSrc.Contains("7×6大盘({who7x6})"), "编队顶部双队长指令牌必须点名触发 7×6 大盘的灵宠名称");
            Assert.IsTrue(detailSrc.Contains("Grand7x6Pill") && detailSrc.Contains("7×6大盘"), "灵宠详情页必须展示 7×6 大盘徽章与触发说明");
            Assert.IsTrue(battleSrc.Contains("天元大盘 7×6 生效"), "开战时若启用 7×6 盘面必须显式播报触发灵宠");
            Assert.IsTrue(battleSrc.Contains("PlayZenithFinisherRoutine") && battleSrc.Contains("PlayComboAnnouncerVoice"),
                "战斗高连终结连携必须保留 7+/10+ 连语音/金闪/天元破界爆发演出（不再以杂乱飘字遮挡主伤害）");
        }
    }
}
