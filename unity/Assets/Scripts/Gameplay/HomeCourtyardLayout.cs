using System;
using System.Collections.Generic;

namespace PetTower.Gameplay
{
    /// <summary>主城庭院单只灵宠五层非对称景深站位数据（纯 C# 零引擎依赖，支持 Headless & EditMode 回归守护）。</summary>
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
        public readonly float HoverAmp;

        public CourtyardPetSlot(int teamIndex, float x, float feetY, float visH, bool flipX, bool isHero, float shadowAlpha, float phase, float hoverAmp = 0f)
        {
            TeamIndex = teamIndex;
            X = x;
            FeetY = feetY;
            VisH = visH;
            FlipX = flipX;
            IsHero = isHero;
            ShadowAlpha = shadowAlpha;
            Phase = phase;
            HoverAmp = hoverAmp;
        }

        /// <summary>保守视觉半宽（用于校验全员不侵入左右侧坞与新作入口）。</summary>
        public float VisualHalfWidth => VisH * 0.46f;

        /// <summary>角色躯干/面部核心半宽（用于确保任意两宠主体面容零遮挡，允许外缘羽翼/披风自然景深呼应）。</summary>
        public float CoreHalfWidth => VisH * 0.36f;

        /// <summary>保守视觉顶缘 Y 坐标（脚底至头冠/头焰顶端）。</summary>
        public float VisualTopY => FeetY + VisH * 0.95f;

        /// <summary>核心躯干顶缘 Y 坐标。</summary>
        public float CoreTopY => FeetY + VisH * 0.92f;
    }

    /// <summary>
    /// 首页主城「青绿仙庭 · 非对称五层斜弧检阅阵」求解器 + 已通前章主行动钮策略：
    /// - 彻底告别刻板对称 1-2-2 排排坐：5 只灵宠各占独立纵深平面与错落身高阶梯（前景正中大画幅主队长居 2.5D 青绿鎏金法阵 + 左前先锋贴近压阵 + 右翼策应纵深错落 + 后左玉阶守卫 + 后右凌空轻浮守望），中轴敞开石桥山水远景视窗；
    /// - 全机型（9:16 ~ 21:9）数学保证任意两宠核心躯干零遮挡、全员收束在左右侧坞（±382px）安全净空内；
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
            float heroVisH = Lerp(346f, 382f, t);
            float midLeftVisH = Lerp(262f, 280f, t);
            float midRightVisH = Lerp(250f, 268f, t);
            float backLeftVisH = Lerp(222f, 242f, t);
            float backRightVisH = Lerp(214f, 234f, t);

            // 全员严格脚踏实景青玉地砖（后排脚底稳落在玉栏前平坦石面，绝不贴栏悬空、绝不漂浮）
            float heroFeetY = switcherTopY + Lerp(28f, 128f, t);
            float midLeftFeetY = heroFeetY + Lerp(92f, 114f, t);
            float midRightFeetY = heroFeetY + Lerp(138f, 170f, t);
            float backLeftFeetY = heroFeetY + Lerp(338f, 376f, t);
            float backRightFeetY = heroFeetY + Lerp(374f, 422f, t);

            float midLeftX = Lerp(-248f, -242f, t);
            float midRightX = Lerp(+254f, +246f, t);
            float backLeftX = Lerp(-174f, -170f, t);
            float backRightX = Lerp(+178f, +174f, t);

            if (n == 1)
            {
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY + 34f, heroVisH * 1.04f, false, true, 0.66f, 0.0f));
                return list;
            }
            if (n == 2)
            {
                list.Add(new CourtyardPetSlot(1, +192f, heroFeetY + Lerp(142f, 170f, t), midLeftVisH * 1.02f, false, false, 0.56f, 0.95f));
                list.Add(new CourtyardPetSlot(0, -104f, heroFeetY + 18f, heroVisH * 0.98f, false, true, 0.66f, 0.0f));
                return list;
            }
            if (n == 3)
            {
                list.Add(new CourtyardPetSlot(2, midRightX, midRightFeetY + 16f, midRightVisH, false, false, 0.54f, 2.55f));
                list.Add(new CourtyardPetSlot(1, midLeftX, midLeftFeetY + 12f, midLeftVisH, true, false, 0.58f, 0.80f));
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY + 8f, heroVisH, false, true, 0.66f, 0.0f));
                return list;
            }
            if (n == 4)
            {
                list.Add(new CourtyardPetSlot(3, +32f, backLeftFeetY + 14f, backLeftVisH * 1.04f, false, false, 0.50f, 1.85f));
                list.Add(new CourtyardPetSlot(2, midRightX, midRightFeetY, midRightVisH, false, false, 0.54f, 2.55f));
                list.Add(new CourtyardPetSlot(1, midLeftX, midLeftFeetY, midLeftVisH, true, false, 0.58f, 0.80f));
                list.Add(new CourtyardPetSlot(0, 0f, heroFeetY, heroVisH, false, true, 0.66f, 0.0f));
                return list;
            }

            // n == 5：旗舰五层非对称斜弧检阅阵（严格远 → 近画家顺序，全员双脚扎实踏地、零漂浮、零跳动）
            list.Add(new CourtyardPetSlot(4, backRightX, backRightFeetY, backRightVisH, false, false, 0.48f, 3.35f));
            list.Add(new CourtyardPetSlot(3, backLeftX, backLeftFeetY, backLeftVisH, true, false, 0.52f, 1.85f));
            list.Add(new CourtyardPetSlot(2, midRightX, midRightFeetY, midRightVisH, false, false, 0.56f, 2.55f));
            list.Add(new CourtyardPetSlot(1, midLeftX, midLeftFeetY, midLeftVisH, true, false, 0.58f, 0.80f));
            list.Add(new CourtyardPetSlot(0, 0f, heroFeetY, heroVisH, false, true, 0.68f, 0.0f));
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
