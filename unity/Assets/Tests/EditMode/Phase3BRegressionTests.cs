using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PetTower.Data;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// Milestone 3B 确定性单测与 P0 棋盘卡死根因防回归门禁：
    /// 1. 杜绝 GuideOverlays / UiTooltipKit / TeamPetDecisionSheet 重复裸调 AddComponent&lt;CanvasGroup&gt;() 导致 NRE 截断战斗协程卡死棋盘；
    /// 2. 验证 BattleView 自动教学气泡安全上移至战场中区且外包防异常隔离；
    /// 3. 验证 5+ 消/横排/十字/九宫在多怪波次触发「群体齐射」实时预演胶囊（单怪波次不误报）；
    /// 4. 验证第 3 章 3 怪战术阵列的「愈灵」治疗侧翼（群体回复 + 单体残局自动回退普攻）；
    /// 5. 验证 UR 极连速充共鸣（5+连额外 +2 充能，8+连额外 +4 充能，非 UR 不受影响）。
    /// </summary>
    public sealed class Phase3BRegressionTests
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
        public void P0_XiaoLingCoachBubble_NoDuplicateAddCanvasGroup_AndBattleViewGuarded()
        {
            Assert.IsNotNull(_scriptsRoot, "应能定位 Assets/Scripts 源码目录以执行静态防回归检查");

            string guidePath = Path.Combine(_scriptsRoot, "UI", "GuideOverlays.cs");
            string tooltipPath = Path.Combine(_scriptsRoot, "UI", "UiTooltipKit.cs");
            string sheetPath = Path.Combine(_scriptsRoot, "UI", "TeamPetDecisionSheet.cs");
            string battlePath = Path.Combine(_scriptsRoot, "UI", "BattleView.cs");

            // 1. 严禁裸调 AddComponent<CanvasGroup>()（未前置 GetComponent<CanvasGroup>() ??）
            var bareAddRx = new Regex(@"(?<!GetComponent<CanvasGroup>\(\)\s*\?\?\s*)(?:\b\w+\.)*AddComponent<CanvasGroup>\(\)");
            foreach (var path in new[] { guidePath, tooltipPath, sheetPath })
            {
                string src = File.ReadAllText(path);
                foreach (Match m in bareAddRx.Matches(src))
                {
                    int lineStart = src.LastIndexOf('\n', Math.Max(0, m.Index - 1)) + 1;
                    int lineEnd = src.IndexOf('\n', m.Index);
                    string line = (lineEnd >= 0 ? src.Substring(lineStart, lineEnd - lineStart) : src.Substring(lineStart)).Trim();
                    if (line.StartsWith("//", StringComparison.Ordinal)) continue;
                    Assert.IsTrue(
                        line.Contains("GetComponent<CanvasGroup>() ??"),
                        $"{Path.GetFileName(path)} 严禁裸调 AddComponent<CanvasGroup>()（会导致重复组件返回 null 引发 NRE 卡死）: {line}");
                }
            }

            // 2. GuideOverlays.ShowAutoFadeCoachBubble 必须确保触控 100% 穿透 + 安全挂载 GuideAutoFade
            string guideSrc = File.ReadAllText(guidePath);
            int fnIdx = guideSrc.IndexOf("ShowAutoFadeCoachBubble(", StringComparison.Ordinal);
            Assert.Greater(fnIdx, 0);
            string fnBody = guideSrc.Substring(fnIdx, Math.Min(1600, guideSrc.Length - fnIdx));
            Assert.IsTrue(fnBody.Contains("cg.blocksRaycasts = false;"), "自动淡出教学气泡必须关闭 blocksRaycasts");
            Assert.IsTrue(fnBody.Contains("cg.interactable = false;"), "自动淡出教学气泡必须关闭 interactable");
            Assert.IsTrue(fnBody.Contains("raycastTarget = false;"), "自动淡出教学气泡必须关闭全部子 Graphic raycastTarget");

            // 3. BattleView 调用 ShowAutoFadeCoachBubble 必须置于异常隔离保护内并上移至棋盘上方
            string battleSrc = File.ReadAllText(battlePath);
            int starHintIdx = battleSrc.IndexOf("starOrbHint", StringComparison.Ordinal);
            Assert.Greater(starHintIdx, 0);
            string starSlice = battleSrc.Substring(starHintIdx, Math.Min(800, battleSrc.Length - starHintIdx));
            Assert.IsTrue(starSlice.Contains("try") && starSlice.Contains("catch"), "灵耀珠教学气泡调用必须加异常防护，严禁打断回合协程");
            Assert.IsTrue(starSlice.Contains("bottomOffset: coachBottom"), "局内教学气泡必须上移至棋盘上方，严禁遮压棋盘");
        }

        [Test]
        public void MultiEnemySquad_Chapter3HealerFlanker_HealsAllAliveEnemies_AndFallsBackSolo()
        {
            var ctrl = new BattleController("stage_3_1", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            Assert.IsTrue(ctrl.IsMultiEnemyWave);
            Assert.AreEqual(3, ctrl.Enemies.Count);
            Assert.AreEqual("主将", ctrl.Enemies[0].RoleTag);
            Assert.AreEqual("急袭", ctrl.Enemies[1].RoleTag);
            Assert.AreEqual("愈灵", ctrl.Enemies[2].RoleTag, "第 3 章 3 怪战术阵列 2 号位应为愈灵治疗侧翼");
            Assert.AreEqual(3, ctrl.Enemies[2].AttackCountdown);

            // 压低三怪血量，确保回复效果可观测
            for (int i = 0; i < ctrl.Enemies.Count; i++)
            {
                ctrl.Enemies[i].Hp = Math.Max(1, ctrl.Enemies[i].MaxHp / 2);
            }
            int hp0Before = ctrl.Enemies[0].Hp;
            int hp1Before = ctrl.Enemies[1].Hp;
            int hp2Before = ctrl.Enemies[2].Hp;

            // 让愈灵倒计时归零（锁敌保持在 0 号主将，由侧翼愈灵在 SquadStrikes 中触发群疗）
            ctrl.Enemies[2].AttackCountdown = 1;
            var act = ctrl.EnemyAct();
            Assert.IsNotNull(act.SquadStrikes);
            var healStrike = act.SquadStrikes.Find(s => s.ActionKind == "squadHeal");
            Assert.IsNotNull(healStrike, "愈灵侧翼倒计时归零时应释放群体治疗而非普攻");
            Assert.AreEqual(2, healStrike.EnemyIndex);
            Assert.Greater(healStrike.HealedAmount, 0);
            Assert.Greater(ctrl.Enemies[0].Hp, hp0Before, "主将血量应被愈灵回复");
            Assert.Greater(ctrl.Enemies[1].Hp, hp1Before, "急袭怪血量应被愈灵回复");
            Assert.Greater(ctrl.Enemies[2].Hp, hp2Before, "愈灵自身血量也应得到回复");

            // 当玩家主动锁定 2 号愈灵且队友仍存活时，由主目标路径同样触发「灵愈守护」
            Assert.IsTrue(ctrl.SelectTargetEnemy(2));
            ctrl.Enemies[0].Hp = Math.Max(1, ctrl.Enemies[0].MaxHp / 2);
            ctrl.Enemies[2].AttackCountdown = 1;
            var mainHealAct = ctrl.EnemyAct();
            Assert.AreEqual("heal", mainHealAct.Action);
            Assert.AreEqual("灵愈守护", mainHealAct.SkillName);
            Assert.Greater(mainHealAct.Healed, 0);

            // 当其余队友全部阵亡、仅剩愈灵孤身一人时，回退普攻防止无限拖平
            ctrl.Enemies[0].Hp = 0;
            ctrl.Enemies[1].Hp = 0;
            ctrl.Enemies[2].AttackCountdown = 1;
            var soloAct = ctrl.EnemyAct();
            Assert.AreEqual("attack", soloAct.Action, "仅剩愈灵单怪时应自动转为攻击，防止无限治疗僵局");
        }

        [Test]
        public void LiveDragPreview_MultiEnemy5PlusMatch_EmitsMassAttackChip_WithoutBreakingSingleTarget()
        {
            var fiveFire = new List<MatchGroup>
            {
                new MatchGroup
                {
                    Orb = "fire",
                    WaveIndex = 0,
                    Cells = new List<BoardCell>
                    {
                        new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2), new BoardCell(0, 3), new BoardCell(0, 4)
                    },
                },
            };

            // 1. 多怪波次（3-1）：5+ 消实时预演必须给出「群体齐射」胶囊（且总胶囊 <= 4）
            var multiCtrl = new BattleController("stage_3_1", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            var multiPrev = multiCtrl.EstimateLiveMultiplierPreview(fiveFire);
            Assert.IsTrue(multiPrev.HasMassAttack, "多怪波次 5+ 消应激活 HasMassAttack 实时预演标记");
            Assert.IsTrue(multiPrev.Chips.Count <= 4, "总倍率胶囊数量应严格 <= 4");
            Assert.IsTrue(multiPrev.Chips.Exists(c => c.Kind == "mass" && c.Label == "群体齐射"),
                "多怪波次 5+ 消应渲染「群体齐射」胶囊");

            // 2. 单怪波次（1-5）：同样 5+ 消不误弹群体齐射胶囊
            var singleCtrl = new BattleController("stage_1_5", _db.Root.Defaults.Team, () => 0.99, _ => (25, 3), _db);
            var singlePrev = singleCtrl.EstimateLiveMultiplierPreview(fiveFire);
            Assert.IsFalse(singlePrev.HasMassAttack, "单怪波次无需展示群体齐射预演");
            Assert.IsFalse(singlePrev.Chips.Exists(c => c.Kind == "mass"));
        }

        [Test]
        public void URQuickCycleResonance_HighComboGrantsExtraCharge_NonURUnchanged()
        {
            var team = new List<string> { "pet_002", "pet_001", "pet_003", "pet_007", "pet_009" }; // pet_002=UR(metal), pet_001=R(metal)
            var c3 = new BattleController("stage_1_5", team, () => 0.99, _ => (25, 3), _db);
            var c5 = new BattleController("stage_1_5", team, () => 0.99, _ => (25, 3), _db);
            var c8 = new BattleController("stage_1_5", team, () => 0.99, _ => (25, 3), _db);

            // 清零初始充能，隔离测定单回合充能增量
            for (int i = 0; i < team.Count; i++)
            {
                c3.Team[i].Charge = 0;
                c5.Team[i].Charge = 0;
                c8.Team[i].Charge = 0;
                c3.Team[i].ChargeMax = 99;
                c5.Team[i].ChargeMax = 99;
                c8.Team[i].ChargeMax = 99;
            }

            List<MatchGroup> MakeGroups(int n)
            {
                var list = new List<MatchGroup>(n);
                for (int i = 0; i < n; i++)
                {
                    list.Add(new MatchGroup
                    {
                        Orb = "fire", // 与 metal 主/副属性（water）均不同色，确保同色增量完全一致
                        WaveIndex = 0,
                        Cells = new List<BoardCell> { new BoardCell(0, 0), new BoardCell(0, 1), new BoardCell(0, 2) },
                    });
                }
                return list;
            }

            c3.BeginResolve(); c3.ResolveTurn(MakeGroups(3));
            c5.BeginResolve(); c5.ResolveTurn(MakeGroups(5));
            c8.BeginResolve(); c8.ResolveTurn(MakeGroups(8));

            // 比较同系 UR(slot 0) 与 R(slot 1) 之间的充能差（非同色 3/5/8 组各自基础 other 充能相同，差值精准等于 UR 速充共鸣）
            int diff3 = c3.Team[0].Charge - c3.Team[1].Charge;
            int diff5 = c5.Team[0].Charge - c5.Team[1].Charge;
            int diff8 = c8.Team[0].Charge - c8.Team[1].Charge;

            Assert.AreEqual(0, diff3, "3 连未达 5 连阈值时 UR 与同系 R 宠充能增量一致");
            Assert.AreEqual(2, diff5, "5 连应触发 UR 极连速充额外 +2 充能");
            Assert.AreEqual(4, diff8, "8 连应触发 UR 极连速充额外 +4 充能");
        }

        [Test]
        public void T0_TutorialAlignment_SculptedArt_AndFullVoiceDucking_Guards()
        {
            Assert.IsNotNull(_scriptsRoot, "应能定位 Assets/Scripts 源码目录");
            string guideSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "UI", "GuideOverlays.cs"));
            string audioSrc = File.ReadAllText(Path.Combine(_scriptsRoot, "Core", "AudioManager.cs"));

            // 1. 严禁再使用导致左下角偏移的 TransformPoint(Vector3.zero)，必须经 GetWorldCorners 计算真实几何中心与宽高
            Assert.IsFalse(guideSrc.Contains("_targetNode.TransformPoint(Vector3.zero)"),
                "HomeStartGuideHandle 严禁使用 TransformPoint(Vector3.zero)，pivot=(0,0) 会导致聚光框偏到左下角");
            Assert.IsTrue(guideSrc.Contains("GetWorldCorners(") && guideSrc.Contains("ComputeTargetRectIn("),
                "GuideOverlays 必须通过 GetWorldCorners 计算任意锚点目标的精确边界矩形");

            // 2. 新手指引全部使用 T0 实体美术件，禁止程序箭头 ↓、廉价白圆点 FingerDot 或旧文案「点这一关」
            Assert.IsTrue(guideSrc.Contains("T0GuideDialoguePath") && guideSrc.Contains("T0GuideSpotlightFramePath")
                && guideSrc.Contains("T0GuideHandPath") && guideSrc.Contains("T0GuideSpotlightRingPath"),
                "GuideOverlays 必须全部接入 4 枚 T0 实体新手指引贴图");
            Assert.IsFalse(guideSrc.Contains("\"↓\""), "新手指引严禁使用廉价字符箭头 ↓，必须使用实体 T0 翠袖玉手");
            Assert.IsFalse(guideSrc.Contains("FingerDot"), "1-1 拖珠引导严禁使用程序白圆点 FingerDot");
            Assert.IsFalse(guideSrc.Contains("点这一关"), "首页指引文案必须对齐「开始挑战」，不得残留旧地图节点文案");
            Assert.IsTrue(guideSrc.Contains("PauseDuringDrag()"), "1-1 拖珠引导必须支持玩家开拖瞬间自动避让");

            // 3. 语音播放必须按真实 clip.length 全程闪避 BGM，严禁截断长欢迎语音
            Assert.IsTrue(audioSrc.Contains("Mathf.Max(duckDuration, clip.length + 0.25f)"),
                "PlayVoiceClip 必须按 clip.length + 0.25f 全程托底闪避 BGM，防止长语音中途被 BGM 盖过");
        }
    }
}
