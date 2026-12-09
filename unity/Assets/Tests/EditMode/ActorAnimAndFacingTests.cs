using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 全量怪物重做、灵宠朝向一致性与 AAA 6 帧战斗动作表回归测试门禁：
    /// 1. 验证全图鉴 100 只灵宠 + 5 套皮肤朝向计算（我方 100% 朝右面对怪物，敌方 Boss 100% 朝左面对我方）；
    /// 2. 验证全部 34 个怪物配置均可解析到 16 套全新 AAA 6 帧动画怪物，且严禁再被旧版 boss_main 劫持；
    /// 3. 验证待机 4 拍 Ping-Pong 帧序列与攻击蓄力/爆发/收招帧时序严格合法；
    /// 4. 校验磁盘物理资产：全部 52 套 _sheet.png 与 16 套怪物高清立绘 PNG 完整存在且具备合法 PNG 尺寸与 CDN 配置。
    /// </summary>
    public sealed class ActorAnimAndFacingTests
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
        public void FacingFlip_AlwaysFacesOpponent_ForAll100PetsSkinsAndMonsters()
        {
            // 左朝向原生灵宠（如 pet_001/pet_002/pet_004/pet_005）站在左侧编队时，单图占位必须翻转为 -1 使其脸朝右打怪！
            Assert.AreEqual(-1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(
                ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight("pet_001"), wantFacingRight: true));
            Assert.AreEqual(-1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(
                ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight("pet_002"), wantFacingRight: true));
            Assert.AreEqual(-1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(
                ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight("pet_004"), wantFacingRight: true));
            Assert.AreEqual(-1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(
                ActorAnimSheetCatalog.IsSingleSpriteNativeFacingRight("skin_pet_001_charge"), wantFacingRight: true));

            // 6 帧灵宠动作表原生绘制即 100% 朝右：我方上阵无需翻转(+1)，做章节 Boss 站右侧时自动翻转(-1)朝左！
            Assert.IsTrue(ActorAnimSheetCatalog.TryResolvePetSheet("pet_002", null, out var pet2));
            Assert.IsTrue(pet2.NativeFacingRight);
            Assert.AreEqual(1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(pet2.NativeFacingRight, wantFacingRight: true));
            Assert.AreEqual(-1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(pet2.NativeFacingRight, wantFacingRight: false));

            // 6 帧怪物动作表原生即 100% 朝左：站右侧敌位无需翻转(+1)直接朝左迎战我方！
            Assert.IsTrue(ActorAnimSheetCatalog.TryResolveEnemySheet("enemy_toad_water", null, out var toad));
            Assert.IsFalse(toad.NativeFacingRight);
            Assert.AreEqual(1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(toad.NativeFacingRight, wantFacingRight: false));
        }

        [Test]
        public void All34BalanceMobs_ResolveToValid6FrameMonsterSheets_AndBossPetIsNotHijacked()
        {
            string root = FindRepoRoot();
            var bal = JObject.Parse(File.ReadAllText(Path.Combine(root, "unity/Assets/Resources/Data/balance.json")));
            var mobs = (JArray)bal["mobs"];
            Assert.GreaterOrEqual(mobs.Count, 30, "balance.json 应包含完整怪物配置");

            var distinctSheets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in mobs)
            {
                string id = (string)m["id"];
                string img = (string)m["image"];
                Assert.IsTrue(ActorAnimSheetCatalog.TryResolveEnemySheet(id, img, out var meta),
                    $"怪物 {id} 未能映射到 AAA 6 帧动画表！");
                Assert.IsFalse(meta.NativeFacingRight, $"怪物 {id} 动作表必须原生朝左面对我方！");
                distinctSheets.Add(meta.Key);
            }
            Assert.GreaterOrEqual(distinctSheets.Count, 16, "怪物系统必须覆盖全部 16 套独立重做的 AAA 怪物动作表");

            // 章节 Boss 灵宠（如 pet_011#tier1）也必须映射到自己的 6 帧动作表，绝不能被旧 boss_main 劫持
            Assert.IsTrue(ActorAnimSheetCatalog.TryResolveEnemySheet("pet_011#tier1", null, out var craneBoss));
            Assert.AreEqual("pet_011", craneBoss.Key);

            string rigCatSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/PetRigCatalog.cs"));
            Assert.IsFalse(rigCatSrc.Contains("if (isBoss && Rigs.TryGetValue(\"boss_main\""),
                "PetRigCatalog 不得再把所有 isBoss 一刀切劫持为旧竹棒兽人 boss_main！");
        }

        [Test]
        public void FrameEvaluators_FollowSmoothPingPongIdle_AndThreeBeatAttackSequence()
        {
            // Idle 4 拍循环: 0 -> 1 -> 2 -> 1 -> 0
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle0, ActorAnimSheetCatalog.EvaluateIdleFrameIndex(0.01f, 0f, 5f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle1, ActorAnimSheetCatalog.EvaluateIdleFrameIndex(0.21f, 0f, 5f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle2, ActorAnimSheetCatalog.EvaluateIdleFrameIndex(0.41f, 0f, 5f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle1, ActorAnimSheetCatalog.EvaluateIdleFrameIndex(0.61f, 0f, 5f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle0, ActorAnimSheetCatalog.EvaluateIdleFrameIndex(0.81f, 0f, 5f));

            // Attack 3 阶段关键帧: windup(0..0.30) -> strike(0.30..0.72) -> idle2(0.72..1.0)
            Assert.AreEqual(ActorAnimSheetCatalog.FrameWindup, ActorAnimSheetCatalog.EvaluateAttackFrameIndex(0.15f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameStrike, ActorAnimSheetCatalog.EvaluateAttackFrameIndex(0.42f));
            Assert.AreEqual(ActorAnimSheetCatalog.FrameIdle2, ActorAnimSheetCatalog.EvaluateAttackFrameIndex(0.85f));
        }

        [Test]
        public void PhysicalAssetsAndCdnPipeline_AllRegisteredSheetsAndMonsterPortraitsExist()
        {
            string root = FindRepoRoot();
            string cdnRoot = Path.Combine(root, "unity/Assets/ArtCdn");

            int checkedSheets = 0;
            foreach (var kv in ActorAnimSheetCatalog.Sheets)
            {
                string rel = ActorAnimSheetCatalog.GetSheetLogicalPath(kv.Key);
                string abs = Path.Combine(cdnRoot, rel);
                Assert.IsTrue(File.Exists(abs), $"缺少已注册的 AAA 6 帧动作表文件: {rel}");
                long bytes = new FileInfo(abs).Length;
                Assert.Greater(bytes, 40 * 1024, $"动作表文件异常过小: {rel} ({bytes}B)");
                checkedSheets++;

                // 全部 16 怪物还必须具备同步导出的独立高清立绘 PNG
                if (kv.Key.StartsWith("enemy_", StringComparison.OrdinalIgnoreCase))
                {
                    string portraitAbs = Path.Combine(cdnRoot, "subpackages/pkg-enemy/images/enemy", kv.Key + ".png");
                    Assert.IsTrue(File.Exists(portraitAbs), $"缺少重做后的怪物独立高清立绘: {kv.Key}.png");
                }
            }
            Assert.AreEqual(52, checkedSheets, "应完整交付 52 套 AAA 6 帧动作图集（16 怪物 + 5 皮肤 + 31 核心/UR/Boss 灵宠）");

            string uploadSrc = File.ReadAllText(Path.Combine(root, "scripts/upload-unity-cdn.mjs"));
            Assert.IsTrue(uploadSrc.Contains("subpackages/pkg-anim/actors"),
                "共享 CDN 上传脚本必须同步 subpackages/pkg-anim/actors 目录");
        }

        [Test]
        public void LivingRigCatalog_CoversAll121Actors_WithValidTightBoundsArchetypesAnd100PercentOpponentFacing()
        {
            Assert.AreEqual(121, LivingRigCatalog.Profiles.Count,
                "LivingRigCatalog 必须完整覆盖全部 121 名角色（100 灵宠 + 5 皮肤 + 16 AAA 怪物）");

            foreach (var kv in LivingRigCatalog.Profiles)
            {
                var p = kv.Value;
                Assert.AreEqual(kv.Key, p.Key);
                Assert.Greater(p.CycleFreq, 1.5f, $"角色 {kv.Key} 60fps 动态周期过慢");
                Assert.IsTrue(p.CycleFreq < 10.0f, $"角色 {kv.Key} 60fps 动态周期过快");
                Assert.GreaterOrEqual(p.UMin, 0f);
                Assert.IsTrue(p.UMax <= 1f);
                Assert.Greater(p.UMax - p.UMin, 0.25f, $"角色 {kv.Key} 实测水平包围盒过窄");
                Assert.GreaterOrEqual(p.VMin, 0f);
                Assert.IsTrue(p.VMax <= 1f);
                Assert.Greater(p.VMax - p.VMin, 0.25f, $"角色 {kv.Key} 实测垂直包围盒过矮");

                // 任意怪物原生必须朝左面对我方；站右侧敌位时 flipX 必须为 +1
                if (kv.Key.StartsWith("enemy_", StringComparison.OrdinalIgnoreCase))
                {
                    Assert.IsFalse(p.NativeFacingRight, $"怪物 {kv.Key} 高清立绘必须原生朝左面对我方！");
                    Assert.AreEqual(1f, ActorAnimSheetCatalog.ComputeHorizontalFlip(p.NativeFacingRight, wantFacingRight: false));
                }
                else
                {
                    // 灵宠/皮肤无论原图朝左或朝右，站在左侧我方编队必须翻转至朝右，做 Boss 站右侧必须朝左
                    float allyFlip = ActorAnimSheetCatalog.ComputeHorizontalFlip(p.NativeFacingRight, wantFacingRight: true);
                    float bossFlip = ActorAnimSheetCatalog.ComputeHorizontalFlip(p.NativeFacingRight, wantFacingRight: false);
                    Assert.AreEqual(-allyFlip, bossFlip, $"灵宠 {kv.Key} 左右阵营朝向必须严格镜像！");
                }
            }

            // 验证关键翼展、毒蟾、软泥、战将与落地约束
            Assert.AreEqual(LivingMotionArchetype.WingedHover, LivingRigCatalog.ResolvePet("pet_005", null).Archetype);
            Assert.IsFalse(LivingRigCatalog.ResolvePet("pet_005", null).Floating, "站立仙鹤 pet_005 应锁地站立同时自然扇翅");
            Assert.AreEqual(LivingMotionArchetype.WingedHover, LivingRigCatalog.ResolvePet("pet_006", null).Archetype);
            Assert.IsFalse(LivingRigCatalog.ResolvePet("pet_006", null).Floating, "栖地晶龙 pet_006 应双爪着地同时自然扇翅");
            Assert.AreEqual(LivingMotionArchetype.WingedHover, LivingRigCatalog.ResolveEnemy("enemy_bat_king_fire", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.ToadThroat, LivingRigCatalog.ResolveEnemy("enemy_toad_water", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.ToadThroat, LivingRigCatalog.ResolveEnemy("enemy_sealward_toad_water", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.SlimeJiggle, LivingRigCatalog.ResolveEnemy("enemy_slime_wood", null).Archetype);

            // 验证全部 34 个 balance.json 怪物均正确解析到 16 套 60fps 怪物蒙皮档案且 100% 原生朝左
            string root = FindRepoRoot();
            var bal = JObject.Parse(File.ReadAllText(Path.Combine(root, "unity/Assets/Resources/Data/balance.json")));
            foreach (var m in (JArray)bal["mobs"])
            {
                string id = (string)m["id"];
                string img = (string)m["image"];
                var prof = LivingRigCatalog.ResolveEnemy(id, img);
                Assert.IsTrue(LivingRigCatalog.Profiles.ContainsKey(prof.Key), $"怪物 {id} 未命中 LivingRigCatalog");
                Assert.IsFalse(prof.NativeFacingRight, $"怪物 {id} 解析档案必须朝左面对玩家");
            }
        }

        [Test]
        public void BattleStageSourceGuards_ZeroChoppyFlipbookIdle_ZeroFrogHeadCircle_ZeroStrayDots()
        {
            string root = FindRepoRoot();
            string rigSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/PetRigView.cs"));
            string arenaSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleArenaStageView.cs"));
            string statusSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleStatusStageController.cs"));
            string hudSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/Battle/BattleHudView.cs"));

            Assert.IsTrue(rigSrc.Contains("LivingMeshGraphic"),
                "PetRigView 必须使用 60fps 骨骼蒙皮网格 LivingMeshGraphic 驱动全角色丝滑待机与攻击！");
            Assert.IsFalse(rigSrc.Contains("BuildAnimSheetSprite("),
                "严禁回退到卡顿的 3 帧 AI 幻灯片 BuildAnimSheetSprite 待机！");

            Assert.IsFalse(arenaSrc.Contains("fx_target_reticle"),
                "BattleArenaStageView 严禁再在怪物（如毒蟾）头顶绘制旋转圆圈锁敌贴图！");
            Assert.IsFalse(arenaSrc.Contains("TargetLockReticle"),
                "BattleArenaStageView 严禁再实例化 TargetLockReticle 圆圈！");

            Assert.IsFalse(statusSrc.Contains("TeamShieldRune_"),
                "BattleStatusStageController 严禁再绘制 3 颗飘浮多余蓝点！");
            Assert.IsFalse(statusSrc.Contains("StunOrbitTrack"),
                "BattleStatusStageController 严禁再在怪物头顶绘制生硬线框椭圆圈！");

            Assert.IsFalse(hudSrc.Contains("CreateElementTag("),
                "BattleHudView 严禁再在怪物头顶悬浮多余的弱点/抵抗程序化双盒！");
        }
    }
}
