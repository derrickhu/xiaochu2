using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
#if UNITY_EDITOR
using PetTower.Gameplay;
using PetTower.UI.Battle;
#endif

namespace PetTower.Tests
{
    /// <summary>
    /// 顶级充能条与全局 UI 提示框回归测试（兼容 Headless NUnit 与 Unity EditMode）：
    /// 1) 校验全部 24 种局内状态在怪物详情框内 100% 映射为中文标题与描述，杜绝 crossGuard / leaderGuard 等英文原始 ID 泄漏；
    /// 2) 校验全部 18 件 4× 超采样 9-Slice 美术资产存在于 Resources/Art 且在 ArtImporter.cs 登记切边。
    /// </summary>
    public sealed class Tier0TooltipAndBarTests
    {
        private static readonly string[] AllStatusKinds =
        {
            "shield", "crossGuard", "leaderGuard", "teamDamageBuff", "enemyDamageReduction",
            "charge", "dot", "stun", "enemyDefenseBreak", "extraDragTime", "guaranteedCrit",
            "elementDamageBuff", "timeSqueeze", "healBlock", "skillSeal", "atkDebuff",
            "enrage", "resolve", "elementAbsorb", "counterStrike", "elementGate",
            "comboGate", "damageVoid", "undying",
        };

        private static string ResolveUnityAssetsDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string c1 = Path.Combine(dir.FullName, "unity", "Assets");
                    if (Directory.Exists(c1)) return c1;
                    string c2 = Path.Combine(dir.FullName, "Assets");
                    if (Directory.Exists(c2)) return c2;
                }
            }
            Assert.IsTrue(false, "无法定位 unity/Assets 目录");
            return string.Empty;
        }

        [Test]
        public void BattleHudView_DescribeStatusStructured_CoversAll24KindsWithNoRawEnglishFallback()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string hudPath = Path.Combine(assetsDir, "Scripts", "UI", "Battle", "BattleHudView.cs");
            Assert.IsTrue(File.Exists(hudPath), $"缺少 BattleHudView.cs: {hudPath}");
            string src = File.ReadAllText(hudPath);

            int idx = src.IndexOf("public static (string glyph, string title, string detail, string turnsTag, Color col) DescribeStatusStructured(", StringComparison.Ordinal);
            Assert.Greater(idx, 0, "BattleHudView 缺少 DescribeStatusStructured 方法定义");
            string section = src.Substring(idx, Math.Min(5600, src.Length - idx));

            foreach (string kind in AllStatusKinds)
            {
                Assert.IsTrue(section.Contains($"case \"{kind}\":"), $"BattleHudView.DescribeStatusStructured 缺少状态中文映射: {kind}");
            }
            // 确保 default 分支不会直接把原始 s.Kind 英文键吐到玩家屏幕上
            Assert.IsFalse(Regex.IsMatch(section, @"default:\s*return\s*\$""\{s\.Kind\}"),
                "DescribeStatusStructured 的 default 分支严禁泄漏原始英文 s.Kind！");
        }

#if UNITY_EDITOR
        [Test]
        public void DescribeStatusStructured_RuntimeInvocation_AllKnownStatuses_AreLocalizedChinese()
        {
            var asciiWordRx = new Regex(@"[A-Za-z]{4,}", RegexOptions.Compiled);
            foreach (string kind in AllStatusKinds)
            {
                var st = new StatusInstance
                {
                    Id = "test_" + kind,
                    Kind = kind,
                    Owner = kind == "enemyDefenseBreak" || kind == "enemyDamageReduction" || kind == "charge" ? "enemy" : "team",
                    Value = 0.35,
                    Element = "fire",
                    TurnsLeft = 2,
                };
                var info = BattleHudView.DescribeStatusStructured(st, baseDef: 80, effDef: 48, defBreakPct: 0.40);
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.glyph), $"状态 {kind} 缺少单字徽标");
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.title), $"状态 {kind} 缺少中文标题");
                Assert.IsFalse(string.IsNullOrWhiteSpace(info.detail), $"状态 {kind} 缺少中文说明");
                Assert.IsFalse(info.title.Contains(kind), $"状态 {kind} 标题泄漏原始英文键: {info.title}");
                Assert.IsFalse(asciiWordRx.IsMatch(info.title), $"状态 {kind} 标题含未本地化英文词: {info.title}");
                Assert.IsFalse(asciiWordRx.IsMatch(info.detail), $"状态 {kind} 描述含未本地化英文词: {info.detail}");
                Assert.AreEqual("剩 2 回", info.turnsTag, $"状态 {kind} 回合标签异常");
            }
        }
#endif

        [Test]
        public void Tier0BarAndTooltipArtKit_AllRequiredSpritesExistAndHaveNineSliceBorders()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string resArt = Path.Combine(assetsDir, "Resources", "Art");

            string[] requiredSprites =
            {
                "images/ui/tier0/bar_charge_frame.png",
                "images/ui/tier0/bar_charge_frame_full.png",
                "images/ui/tier0/bar_drag_frame.png",
                "images/ui/tier0/bar_fill_crystal.png",
                "images/ui/tier0/bar_fill_glass_overlay.png",
                "images/ui/tier0/bar_sheen_sweep.png",
                "images/ui/tier0/bar_tip_spark.png",
                "images/ui/tier0/tooltip_frame_obsidian.png",
                "images/ui/tier0/tooltip_frame_ivory.png",
                "images/ui/tier0/tooltip_subcard_obsidian.png",
                "images/ui/tier0/tooltip_subcard_ivory.png",
                "images/ui/tier0/tooltip_toast_ribbon.png",
                "images/ui/tier0/tooltip_pointer_down_obsidian.png",
                "images/ui/tier0/tooltip_pointer_up_obsidian.png",
                "images/ui/tier0/tooltip_pointer_down_ivory.png",
                "images/ui/tier0/tooltip_divider_gold.png",
                "images/ui/tier0/tooltip_header_glow.png",
                "subpackages/pkg-battle/images/ui/battle/battle_drag_clock.png",
            };

            foreach (string rel in requiredSprites)
            {
                string full = Path.Combine(resArt, rel);
                Assert.IsTrue(File.Exists(full), $"缺少 4× Tier-0 美术贴图: {rel}");
                Assert.Greater(new FileInfo(full).Length, 400, $"贴图体积异常偏小: {rel}");
            }

            string importerPath = Path.Combine(assetsDir, "Scripts", "Editor", "ArtImporter.cs");
            string importerSrc = File.ReadAllText(importerPath);
            string[] slicedKeys =
            {
                "bar_charge_frame.png",
                "bar_charge_frame_full.png",
                "bar_drag_frame.png",
                "bar_fill_crystal.png",
                "bar_fill_glass_overlay.png",
                "tooltip_frame_obsidian.png",
                "tooltip_frame_ivory.png",
                "tooltip_subcard_obsidian.png",
                "tooltip_subcard_ivory.png",
                "tooltip_toast_ribbon.png",
            };
            foreach (string key in slicedKeys)
            {
                Assert.IsTrue(importerSrc.Contains(key), $"ArtImporter.cs 漏配 9-Slice 切边: {key}");
            }
        }
    }
}
