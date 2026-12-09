using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace PetTower.Tests
{
    /// <summary>
    /// 战场地面视觉纯净度防回归门禁：
    /// 彻底杜绝怪物/灵宠背后出现程序化巨型阵营圈（EnemyZoneRim/AllyZoneRim/ZoneFill）、脚底生硬线框圆环（FloorRing_）
    /// 与护盾底部拉伸线框椭圆（GroundSealRim），并保证角色落地投影统一使用 studio 标准 GroundShadowOval。
    /// </summary>
    public sealed class BattleArenaStageFloorTests
    {
        private string _battleUiDir;

        [SetUp]
        public void SetUp()
        {
            string dir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets/Scripts/UI/Battle"));
            if (!Directory.Exists(dir))
                dir = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets/Scripts/UI/Battle"));
            Assert.IsTrue(Directory.Exists(dir), $"找不到战场 UI 脚本目录: {dir}");
            _battleUiDir = dir;
        }

        [Test]
        public void BattleArenaStageView_HasZeroStaticWireframeZoneRingsOrFloorRings()
        {
            string src = File.ReadAllText(Path.Combine(_battleUiDir, "BattleArenaStageView.cs"));

            Assert.IsFalse(src.Contains("CreateImage(\"EnemyZoneRim\""), "禁止在怪物背后绘制程序化巨型阵营圈 EnemyZoneRim");
            Assert.IsFalse(src.Contains("CreateImage(\"EnemyZoneFill\""), "禁止在怪物背后绘制垂直椭圆色块 EnemyZoneFill");
            Assert.IsFalse(src.Contains("CreateImage(\"AllyZoneRim\""), "禁止在灵宠阵型背后绘制程序化巨型阵营圈 AllyZoneRim");
            Assert.IsFalse(src.Contains("CreateImage(\"AllyZoneFill\""), "禁止在灵宠阵型背后绘制垂直椭圆色块 AllyZoneFill");
            Assert.IsFalse(src.Contains("CreateImage($\"FloorRing_"), "禁止在灵宠脚底绘制生硬程序化线框环 FloorRing_");
            Assert.IsFalse(src.Contains("ThinRingSprite()"), "BattleArenaStageView 不得使用 ThinRingSprite 作为常驻地面圈环");
        }

        [Test]
        public void BattleStatusStageController_HasZeroStretchedGroundSealWireframeRim()
        {
            string src = File.ReadAllText(Path.Combine(_battleUiDir, "BattleStatusStageController.cs"));
            Assert.IsFalse(src.Contains("GroundSealRim"), "护盾地面光池不得附加生硬拉伸线框椭圆 GroundSealRim");
        }

        [Test]
        public void BattleActors_UseStudioGroundShadowOval()
        {
            string rigSrc = File.ReadAllText(Path.Combine(_battleUiDir, "PetRigView.cs"));
            string hudSrc = File.ReadAllText(Path.Combine(_battleUiDir, "BattleHudView.cs"));

            Assert.IsTrue(
                Regex.IsMatch(rigSrc, @"_shadowImg\.sprite\s*=\s*UiSprites\.GroundShadowOval\(\)"),
                "PetRigView 脚底接地阴影必须使用 UiSprites.GroundShadowOval()");
            Assert.IsTrue(
                Regex.IsMatch(hudSrc, @"shadowImg\.sprite\s*=\s*UiSprites\.GroundShadowOval\(\)"),
                "BattleHudView 敌人兜底阴影必须使用 UiSprites.GroundShadowOval()");
        }
    }
}
