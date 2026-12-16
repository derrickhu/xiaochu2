using System;
using System.Collections.Generic;

namespace PetTower.Gameplay
{
    /// <summary>主城庭院单只灵宠三层透视站位数据（纯 C# 零引擎依赖，支持 Headless & EditMode 回归守护）。</summary>
    public readonly struct CourtyardPetSlot
    {
        public readonly int TeamIndex;
        public readonly float X;
        public readonly float FeetY;
        public readonly float VisH;
        public readonly bool FlipX;
        public readonly bool IsHero;
        public readonly float ShadowAlpha;
        public readonly float Phase;

        public CourtyardPetSlot(int teamIndex, float x, float feetY, float visH, bool flipX, bool isHero, float shadowAlpha, float phase)
        {
            TeamIndex = teamIndex;
            X = x;
            FeetY = feetY;
            VisH = visH;
            FlipX = flipX;
            IsHero = isHero;
            ShadowAlpha = shadowAlpha;
            Phase = phase;
        }

        /// <summary>保守视觉半宽（覆盖火狐尾焰/剑鱼长吻/金鹤展翅等宽体立绘）。</summary>
        public float VisualHalfWidth => VisH * 0.46f;

        /// <summary>保守视觉顶缘 Y 坐标（脚底至头冠/头焰顶端）。</summary>
        public float VisualTopY => FeetY + VisH * 0.95f;
    }

    /// <summary>
    /// 首页主城 1-2-2 莲台三层透视检阅阵求解器 + 已通前章主行动钮策略：
    /// - 全机型（9:16 ~ 21:9）数学保证任意两宠保守视觉包围盒零重叠，且全员收束在左右侧坞（±382px）安全净空内；
    /// - 浏览已全通前置章节时始终保持主行动钮可直战当前关，彻底消除「前章不让打、强制跳新章」体验断裂。
    /// </summary>
    public static class HomeCourtyardLayout
    {
        public const float WingDockInnerEdgeX = 382f;
        public const float SafeCorridorHalfWidth = 372f;

        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float Lerp(float a, float b, float t) => a + (b - a) * t;

        public static List<CourtyardPetSlot> ComputePlacements(int count, float actualH, float switcherTopY)
        {
            int n = count < 0 ? 0 : (count > 5 ? 5 : count);
            var list = new List<CourtyardPetSlot>(n);
            if (n <= 0) return list;

            float t = Clamp01((actualH - 1920f) / 420f);
            float heroVisH = Lerp(286f, 336f, t);
            float midVisH = Lerp(224f, 256f, t);
            float backVisH = Lerp(192f, 222f, t);

            float midX = Lerp(224f, 226f, t);
            float backX = Lerp(144f, 148f, t);

            float heroFeetY = switcherTopY + Lerp(32f, 88f, t);
            float midFeetY = heroFeetY + heroVisH * 0.96f;
            float backFeetY = midFeetY + midVisH * Lerp(1.04f, 1.12f, t);

            if (n == 1)
            {
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY + 40f, heroVisH * 1.04f, false, true, 0.58f, 0.0f));
                return list;
            }
            if (n == 2)
            {
                list.Add(new CourtyardPetSlot(1, +168f, midFeetY - 24f, midVisH * 1.06f, false, false, 0.46f, 0.95f));
                list.Add(new CourtyardPetSlot(0, -118f, heroFeetY + 24f, heroVisH * 0.96f, false, true, 0.58f, 0.0f));
                return list;
            }
            if (n == 3)
            {
                float triMidY = midFeetY + 18f;
                float triMidH = midVisH * 1.04f;
                list.Add(new CourtyardPetSlot(1, -midX, triMidY, triMidH, true, false, 0.46f, 0.80f));
                list.Add(new CourtyardPetSlot(2, +midX, triMidY, triMidH, false, false, 0.46f, 2.55f));
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY + 12f, heroVisH, false, true, 0.58f, 0.0f));
                return list;
            }
            if (n == 4)
            {
                // 1-2-1 对称菱形聚阵
                list.Add(new CourtyardPetSlot(3, 0f, backFeetY, backVisH * 1.04f, false, false, 0.36f, 1.85f));
                list.Add(new CourtyardPetSlot(1, -midX, midFeetY, midVisH, true, false, 0.46f, 0.80f));
                list.Add(new CourtyardPetSlot(2, +midX, midFeetY, midVisH, false, false, 0.46f, 2.55f));
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY, heroVisH, false, true, 0.58f, 0.0f));
                return list;
            }

            // n == 5：旗舰 1-2-2 莲台三层检阅阵（严格远 → 中 → 近画家顺序，零遮挡、零越界）
            list.Add(new CourtyardPetSlot(3, -backX, backFeetY, backVisH, false, false, 0.36f, 1.85f));
            list.Add(new CourtyardPetSlot(4, +backX, backFeetY, backVisH, false, false, 0.36f, 3.35f));
            list.Add(new CourtyardPetSlot(1, -midX, midFeetY, midVisH, true, false, 0.46f, 0.80f));
            list.Add(new CourtyardPetSlot(2, +midX, midFeetY, midVisH, false, false, 0.46f, 2.55f));
            list.Add(new CourtyardPetSlot(0, 0f, heroFeetY, heroVisH, false, true, 0.58f, 0.0f));
            return list;
        }

        /// <summary>
        /// 决定主行动大焦钮是否直接开战当前选中关卡：
        /// - 只要玩家手动切选过关卡、本章仍有未通前沿关、或存在后续已解锁章节（查看已通前章），主按钮一律直战当前关，严禁阻断回打前章；
        /// - 仅当处于全游最终章全通且玩家未手动切选重打关时，进入终局智能分流。
        /// </summary>
        public static bool ShouldPrimaryCtaFightSelectedStage(
            bool userPickedStage,
            bool hasNextUncleared,
            bool hasNextChapter,
            bool isFinalChapter)
        {
            if (userPickedStage || hasNextUncleared) return true;
            if (hasNextChapter) return true;
            return !isFinalChapter;
        }
    }
}
