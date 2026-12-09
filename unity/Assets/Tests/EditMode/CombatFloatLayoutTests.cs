using System;
using System.Collections.Generic;
using NUnit.Framework;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 战斗飘字空间排版与防重叠回归单测（纯逻辑，直接在 Headless NUnit & Unity EditMode 全量运行）：
    /// 1) 宠物头像区 5 槽同时弹出高额伤害微匾，即使在峰值缩放帧依然数学保证相邻零重叠且不压英雄血条；
    /// 2) 满屏 6~8 段高连击伤害 + 暴击徽章 + 3 条战术状态公告 + 己方回血/盾挡同帧并发，AABB 重叠面积为 0 且 100% 落在安全区；
    /// 3) 宠物槽伤害智能紧凑格式化（<10万保留 3D 雕刻纯数字，>=10万转「万/亿」不挤扁）。
    /// </summary>
    public sealed class CombatFloatLayoutTests
    {
        [Test]
        public void FormatPetSlotDamage_SwitchesToCompactChineseAtHundredThousand()
        {
            Assert.AreEqual("864", CombatFloatLayoutSolver.FormatPetSlotDamage(864, out bool s1));
            Assert.IsTrue(s1);
            Assert.AreEqual("42900", CombatFloatLayoutSolver.FormatPetSlotDamage(42900, out bool s2));
            Assert.IsTrue(s2);
            Assert.AreEqual("11.9万", CombatFloatLayoutSolver.FormatPetSlotDamage(118500, out bool s3));
            Assert.IsFalse(s3);
            Assert.AreEqual("125万", CombatFloatLayoutSolver.FormatPetSlotDamage(1250000, out bool s4));
            Assert.IsFalse(s4);
            Assert.AreEqual("1.24亿", CombatFloatLayoutSolver.FormatPetSlotDamage(124000000, out bool s5));
            Assert.IsFalse(s5);
        }

        [Test]
        public void PetSlotRecap_AllFiveSlotsAtPeakScale_NeverOverlapNeighborsOrHeroBar()
        {
            const float petSize = 116f;
            const float slotGap = 12f;
            const float stride = petSize + slotGap; // 128
            const float firstSlotX = 375f - 2f * stride;
            const float slotY = 617f;
            const float heroBarBottomY = 552f;
            const float peakScale = 1.14f;
            const float riseDist750 = 10f;

            var peakRects = new List<FloatRect>(5);
            float[] rawWidths = { 125f, 165f, 195f, 148f, 130f };
            for (int i = 0; i < 5; i++)
            {
                float sx = firstSlotX + i * stride;
                var lo = CombatFloatLayoutSolver.ComputePetSlotRecapLayout(
                    sx, slotY, petSize, heroBarBottomY, rawWidths[i], 32f, peakScale, riseDist750);

                float peakHalfW = lo.PlaqueW750 * peakScale * 0.5f;
                float peakHalfH = lo.PlaqueH750 * peakScale * 0.5f;
                float peakTopY = lo.AnchorY750 - riseDist750 - peakHalfH;
                Assert.IsTrue(peakTopY >= heroBarBottomY + 2f,
                    $"Slot {i} 峰值顶沿 ({peakTopY:F1}) 侵入英雄血条底沿 ({heroBarBottomY:F1})");

                peakRects.Add(new FloatRect(lo.AnchorX750, lo.AnchorY750, peakHalfW, peakHalfH, FloatLane.PetSlotRecap, i));
            }

            // 即使在峰值缩放帧，相邻 5 槽之间依然保持零重叠与清晰净空！
            Assert.IsFalse(CombatFloatLayoutSolver.HasAnyOverlap(peakRects, padX: 2f, padY: 0f),
                "5 个宠物头像槽的伤害微匾在峰值缩放帧发生了跨槽重叠！");
        }

        [Test]
        public void FullScreenBarrage_SixEnemyHits_ThreeCallouts_AndHeroFeedback_ZeroOverlapAndInBounds()
        {
            const float minX = 16f, maxX = 734f;
            const float arenaMinY = 142f, arenaMaxY = 454f;
            var placed = new List<FloatRect>();

            // 1. 6 段敌方受击数字（含 3 次暴击大号 + 顶冠徽章预留高度）
            float[] hitHalfWs = { 76f, 96f, 82f, 102f, 84f, 104f };
            float[] hitHalfHs = { 32f, 44f, 32f, 44f, 32f, 44f };
            for (int i = 0; i < 6; i++)
            {
                CombatFloatLayoutSolver.ComputeEnemyHitDesiredSlot(
                    618f, 328f, i, 6, skill: false, isMultiEnemy: false,
                    out float dx, out float dy, out float arcDx);
                CombatFloatLayoutSolver.ResolvePlacement(
                    dx + arcDx * 0.65f, dy, hitHalfWs[i], hitHalfHs[i],
                    FloatLane.EnemyHit, minX, maxX, arenaMinY, arenaMaxY, placed,
                    out float rx, out float ry, padX: 10f, padY: 8f);
                var rect = new FloatRect(rx, ry, hitHalfWs[i], hitHalfHs[i], FloatLane.EnemyHit);
                Assert.IsTrue(rx - rect.HalfW >= minX - 0.5f && rx + rect.HalfW <= maxX + 0.5f,
                    $"Hit {i} 超出屏幕左右边界: rx={rx:F1}");
                Assert.IsTrue(ry - rect.HalfH >= arenaMinY - 0.5f && ry + rect.HalfH <= arenaMaxY + 0.5f,
                    $"Hit {i} 超出战区上下边界: ry={ry:F1}");
                placed.Add(rect);
            }

            // 2. 3 条战术/Debuff 公告同时刷在同一坐标（十连破天 / 破防 / 灼烧）
            float[] calloutHalfWs = { 82f, 108f, 126f };
            for (int i = 0; i < calloutHalfWs.Length; i++)
            {
                CombatFloatLayoutSolver.ResolvePlacement(
                    560f, 260f, calloutHalfWs[i], 21f,
                    FloatLane.Callout, minX, maxX, arenaMinY, arenaMaxY, placed,
                    out float rx, out float ry, padX: 10f, padY: 8f);
                placed.Add(new FloatRect(rx, ry, calloutHalfWs[i], 21f, FloatLane.Callout));
            }

            // 3. 己方回血 + 盾挡同帧浮现（避让左下状态胶囊禁区）
            placed.Add(new FloatRect(160f, 486f, 148f, 22f, FloatLane.Callout)); // TeamStatusRow 禁区占位
            float[] heroXs = { 255f, 495f };
            float[] heroWs = { 74f, 78f };
            for (int i = 0; i < 2; i++)
            {
                CombatFloatLayoutSolver.ResolvePlacement(
                    heroXs[i], 444f, heroWs[i], 22f,
                    FloatLane.HeroFeedback, minX, maxX, 260f, 462f, placed,
                    out float rx, out float ry, padX: 10f, padY: 8f);
                placed.Add(new FloatRect(rx, ry, heroWs[i], 22f, FloatLane.HeroFeedback));
            }

            Assert.IsFalse(CombatFloatLayoutSolver.HasAnyOverlap(placed, padX: 0f, padY: 0f),
                "满屏 6 伤 + 3 公告 + 2 己方反馈并发时出现了 AABB 重叠！");
        }

        [Test]
        public void SimultaneousDebuffCallouts_StackVerticallyWithCleanSeparation()
        {
            var placed = new List<FloatRect>();
            for (int i = 0; i < 4; i++)
            {
                CombatFloatLayoutSolver.ResolvePlacement(
                    580f, 270f, 110f, 20f,
                    FloatLane.Callout, 16f, 734f, 142f, 454f, placed,
                    out float rx, out float ry, padX: 10f, padY: 8f);
                placed.Add(new FloatRect(rx, ry, 110f, 20f, FloatLane.Callout));
            }
            Assert.IsFalse(CombatFloatLayoutSolver.HasAnyOverlap(placed, padX: 4f, padY: 4f),
                "同坐标连续 4 条状态公告未 cleanly 纵向分层隔开！");
        }
    }
}
