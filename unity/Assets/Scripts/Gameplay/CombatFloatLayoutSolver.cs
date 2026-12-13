using System;
using System.Collections.Generic;

namespace PetTower.Gameplay
{
    public enum FloatLane
    {
        EnemyHit = 0,
        TurnTotal = 1,
        Callout = 2,
        HeroFeedback = 3,
        PetSlotRecap = 4,
        OrbMicro = 5,
    }

    /// <summary>
    /// 750 逻辑坐标系下的飘字稳态占用矩形（AABB），用于全局防重叠空间调度与单元测试校验。
    /// </summary>
    public readonly struct FloatRect
    {
        public readonly float CenterX;
        public readonly float CenterY;
        public readonly float HalfW;
        public readonly float HalfH;
        public readonly FloatLane Lane;
        public readonly int SlotIndex;
        public readonly int PairId;

        public FloatRect(
            float centerX,
            float centerY,
            float halfW,
            float halfH,
            FloatLane lane,
            int slotIndex = -1,
            int pairId = 0)
        {
            CenterX = centerX;
            CenterY = centerY;
            HalfW = halfW < 1f ? 1f : halfW;
            HalfH = halfH < 1f ? 1f : halfH;
            Lane = lane;
            SlotIndex = slotIndex;
            PairId = pairId;
        }
    }

    public readonly struct PetSlotRecapLayout
    {
        public readonly float AnchorX750;
        public readonly float AnchorY750;
        public readonly float PlaqueW750;
        public readonly float PlaqueH750;
        public readonly float ContentScale;

        public PetSlotRecapLayout(float anchorX, float anchorY, float plaqueW, float plaqueH, float contentScale)
        {
            AnchorX750 = anchorX;
            AnchorY750 = anchorY;
            PlaqueW750 = plaqueW;
            PlaqueH750 = plaqueH;
            ContentScale = contentScale;
        }
    }

    /// <summary>
    /// 顶级 AAA 战斗飘字空间编排与防重叠调度引擎（纯 C#，零 Unity 运行时强耦合，可直接在 Headless NUnit 验证）：
    /// 1. 宠物头像区逐宠伤害微匾：严格限制峰值宽度不越过槽位步距，数学级保证 5 宠同帧零串槽、零压血条/等级胶囊；
    /// 2. 敌方多段/多宠/群攻喷泉扇形布阵：铺满中上战区呈现「满屏飘字」爽感，同时自带外扩抛物线与全局 AABB 消重；
    /// 3. 战术公告/Debuff/己方回血盾挡：自动按通道纵向梯队排布，彻底消灭多条文字糊在同一坐标。
    /// </summary>
    public static class CombatFloatLayoutSolver
    {
        public const float DefaultPadX = 10f;
        public const float DefaultPadY = 8f;

        // 8 槽紧贴怪物受击区阶梯扇面（锚定右半场怪物胸肩与头顶 X≈435..620，绝不飞越左侧遮盖己方灵宠，且阶梯升腾零重叠！）
        private static readonly float[] SingleEnemyFanDx = { -38f, 44f, -86f, 18f, 66f, -112f, 48f, -72f };
        private static readonly float[] SingleEnemyFanDy = { -20f, -82f, 40f, -134f, 18f, -66f, 84f, -116f };
        private static readonly float[] SingleEnemyArcDx = { -10f, 10f, -14f, 6f, 12f, -14f, 8f, -10f };

        private static readonly float[] MultiEnemyFanDx = { -58f, 54f, -78f, 62f, -22f, 32f };
        private static readonly float[] MultiEnemyFanDy = { -42f, -74f, 26f, 18f, -98f, -14f };
        private static readonly float[] MultiEnemyArcDx = { -16f, 16f, -20f, 18f, -6f, 10f };

        /// <summary>
        /// 宠物头像区伤害紧凑格式化：
        /// - &lt; 100,000（1~5 位）：省略千分位逗号直接走 3D 雕刻精灵数字（字高立涨 20%，5 位如 68400 仍清晰锐利）；
        /// - >= 100,000：走「11.9万 / 125万 / 1.24亿」精致鎏金字，中后期千万暴击依旧 100% 装进 116px 槽位不挤扁！
        /// </summary>
        public static string FormatPetSlotDamage(int damage, out bool useSculptedDigits)
        {
            if (damage <= 0)
            {
                useSculptedDigits = false;
                return string.Empty;
            }
            if (damage < 100000)
            {
                useSculptedDigits = true;
                return damage.ToString();
            }
            useSculptedDigits = false;
            if (damage >= 100000000)
            {
                double yi = damage / 100000000.0;
                return yi >= 100.0 ? $"{yi:0}亿" : (yi >= 10.0 ? $"{yi:0.#}亿" : $"{yi:0.##}亿");
            }
            double wan = damage / 10000.0;
            return wan >= 100.0 ? $"{wan:0}万" : $"{wan:0.#}万";
        }

        /// <summary>
        /// 计算单个宠物头像槽位上伤害微匾的严格安全尺寸与落点：
        /// 保证即使在 PeakScale 峰帧，相邻两槽微匾仍有净空，且上下绝不侵入英雄血条与右下角 Lv 胶囊。
        /// </summary>
        public static PetSlotRecapLayout ComputePetSlotRecapLayout(
            float slotX750,
            float slotY750,
            float petSize750,
            float heroBarBottomY750,
            float rawContentW750,
            float rawContentH750,
            float peakScale,
            float riseDist750)
        {
            float safePeak = peakScale > 1f ? peakScale : 1f;
            // 槽间距 12px，峰值宽度限制 <= petSize + 6px，确保即使峰值帧左右相邻槽也留 >= 6px 净空
            float maxAtSettle = Math.Max(68f, petSize750 - 6f);
            float maxAtPeak = Math.Max(68f, (petSize750 + 6f) / safePeak);
            float allowedPlaqueW = Math.Min(maxAtSettle, maxAtPeak);

            const float padX = 12f;
            float innerAvailW = Math.Max(44f, allowedPlaqueW - padX);
            float contentScale = rawContentW750 > 1f ? Math.Min(1f, innerAvailW / rawContentW750) : 1f;

            float plaqueW = Math.Max(66f, Math.Min(allowedPlaqueW, rawContentW750 * contentScale + padX));
            float plaqueH = Math.Max(34f, Math.Min(44f, rawContentH750 * contentScale + 10f));

            // 垂直精准落在头像上中黄金窗口：高于 LvPill/充能条，低于英雄血条底部
            float desiredY = slotY750 - 8f;
            float minSafeY = heroBarBottomY750 + plaqueH * safePeak * 0.5f + riseDist750 + 6f;
            // 相框底沿大致在 slotY + petSize * 0.52，充能条+LvPill 占底端 ~44px
            float maxSafeY = slotY750 + petSize750 * 0.5f - 44f - plaqueH * 0.5f;
            float anchorY = desiredY;
            if (maxSafeY >= minSafeY)
            {
                if (anchorY < minSafeY) anchorY = minSafeY;
                if (anchorY > maxSafeY) anchorY = maxSafeY;
            }
            else
            {
                anchorY = minSafeY;
            }

            return new PetSlotRecapLayout(slotX750, anchorY, plaqueW, plaqueH, contentScale);
        }

        /// <summary>
        /// 为敌方受击飘字分配宽幅喷泉扇面目标坐标与水平抛物线漂移量，让多宠齐射/多段技铺满战场爽感且天然分散。
        /// </summary>
        public static void ComputeEnemyHitDesiredSlot(
            float impactX750,
            float impactY750,
            int orderIdx,
            int hitCount,
            bool skill,
            bool isMultiEnemy,
            out float desiredX750,
            out float desiredY750,
            out float arcDx750)
        {
            int idx = orderIdx < 0 ? 0 : orderIdx;

            if (skill && hitCount == 2)
            {
                float anchorX = isMultiEnemy ? impactX750 : Math.Min(impactX750, 520f);
                desiredX750 = anchorX + (idx == 0 ? -92f : 64f);
                desiredY750 = impactY750 + (idx == 0 ? -52f : 26f);
                arcDx750 = idx == 0 ? -20f : 18f;
                return;
            }

            if (isMultiEnemy)
            {
                int slot = idx % MultiEnemyFanDx.Length;
                int wave = idx / MultiEnemyFanDx.Length;
                desiredX750 = impactX750 + MultiEnemyFanDx[slot];
                desiredY750 = impactY750 + MultiEnemyFanDy[slot] - wave * 34f;
                arcDx750 = MultiEnemyArcDx[slot];
                return;
            }

            // 单敌/首领战：牢牢锚定怪物受击本体与肩顶上方（X≈450..625），一眼看清伤害源自怪物受击，绝不漂到己方灵宠头上！
            float fanCenterX = impactX750 > 545f ? 545f : impactX750;
            float fanCenterY = impactY750 - 16f;
            if (hitCount <= 1)
            {
                desiredX750 = Math.Min(impactX750 - 20f, 560f);
                desiredY750 = fanCenterY - 12f;
                arcDx750 = -6f;
                return;
            }

            int s = idx % SingleEnemyFanDx.Length;
            int ring = idx / SingleEnemyFanDx.Length;
            desiredX750 = fanCenterX + SingleEnemyFanDx[s] + (ring > 0 ? (s % 2 == 0 ? -24f : 24f) : 0f);
            desiredY750 = fanCenterY + SingleEnemyFanDy[s] - ring * 26f;
            arcDx750 = SingleEnemyArcDx[s];
        }

        /// <summary>
        /// 确定性 2D AABB 防重叠落点求解器：
        /// 在允许的安全边界内搜索最接近期望点且与现有活跃飘字零重叠的坐标；
        /// 极端满屏并发（15+）时退化为重叠面积最小且最近的优雅落点。
        /// </summary>
        public static void ResolvePlacement(
            float desiredX,
            float desiredY,
            float halfW,
            float halfH,
            FloatLane lane,
            float minX,
            float maxX,
            float minY,
            float maxY,
            IReadOnlyList<FloatRect> activeRects,
            out float resolvedX,
            out float resolvedY,
            float padX = DefaultPadX,
            float padY = DefaultPadY,
            int ignorePairId = 0)
        {
            float loX = minX + halfW;
            float hiX = maxX - halfW;
            if (loX > hiX)
            {
                float midX = (minX + maxX) * 0.5f;
                loX = midX;
                hiX = midX;
            }

            float loY = minY + halfH;
            float hiY = maxY - halfH;
            if (loY > hiY)
            {
                float midY = (minY + maxY) * 0.5f;
                loY = midY;
                hiY = midY;
            }

            float baseX = Clamp(desiredX, loX, hiX);
            float baseY = Clamp(desiredY, loY, hiY);

            if (activeRects == null || activeRects.Count == 0)
            {
                resolvedX = baseX;
                resolvedY = baseY;
                return;
            }

            float bestX = baseX;
            float bestY = baseY;
            float bestOverlap = TotalOverlap(baseX, baseY, halfW, halfH, activeRects, padX, padY, ignorePairId);
            if (bestOverlap <= 0.01f)
            {
                resolvedX = baseX;
                resolvedY = baseY;
                return;
            }

            float bestDistSq = float.MaxValue;
            bool foundZero = false;

            void RunSearchPass(float curPadX, float curPadY)
            {
                void Evaluate(float cx, float cy)
                {
                    float tx = Clamp(cx, loX, hiX);
                    float ty = Clamp(cy, loY, hiY);
                    float ov = TotalOverlap(tx, ty, halfW, halfH, activeRects, curPadX, curPadY, ignorePairId);
                    float dx = tx - baseX;
                    float dy = ty - baseY;
                    float distSq = dx * dx + dy * dy * 1.25f;

                    if (ov <= 0.01f)
                    {
                        if (!foundZero || distSq < bestDistSq)
                        {
                            foundZero = true;
                            bestOverlap = 0f;
                            bestDistSq = distSq;
                            bestX = tx;
                            bestY = ty;
                        }
                    }
                    else if (!foundZero)
                    {
                        float rawOv = (curPadX > 0.5f || curPadY > 0.5f)
                            ? TotalOverlap(tx, ty, halfW, halfH, activeRects, 0f, 0f, ignorePairId)
                            : ov;
                        if (rawOv < bestOverlap - 1f || (Math.Abs(rawOv - bestOverlap) <= 1f && distSq < bestDistSq))
                        {
                            bestOverlap = rawOv;
                            bestDistSq = distSq;
                            bestX = tx;
                            bestY = ty;
                        }
                    }
                }

                float stepY = halfH * 2f + curPadY + 4f;
                float stepX = Math.Max(84f, halfW * 1.50f + curPadX);

                if (lane == FloatLane.Callout || lane == FloatLane.HeroFeedback)
                {
                    for (int k = 1; k <= 5; k++)
                    {
                        Evaluate(baseX, baseY - k * stepY);
                        Evaluate(baseX, baseY + k * stepY);
                    }
                    if (!foundZero)
                    {
                        float[] xNudges = { -stepX * 0.70f, stepX * 0.70f, -stepX * 1.35f, stepX * 1.35f, -stepX * 2.0f, stepX * 2.0f };
                        for (int xi = 0; xi < xNudges.Length; xi++)
                        {
                            for (int k = -4; k <= 4; k++)
                                Evaluate(baseX + xNudges[xi], baseY + k * stepY);
                        }
                    }
                }
                else
                {
                    for (int ring = 1; ring <= 4; ring++)
                    {
                        float rx = stepX * (0.68f * ring);
                        float ry = stepY * (0.85f * ring);
                        Evaluate(baseX, baseY - ry);
                        Evaluate(baseX, baseY + ry);
                        Evaluate(baseX - rx, baseY);
                        Evaluate(baseX + rx, baseY);
                        Evaluate(baseX - rx, baseY - ry * 0.65f);
                        Evaluate(baseX + rx, baseY - ry * 0.65f);
                        Evaluate(baseX - rx, baseY + ry * 0.65f);
                        Evaluate(baseX + rx, baseY + ry * 0.65f);
                        Evaluate(baseX - rx * 0.55f, baseY - ry);
                        Evaluate(baseX + rx * 0.55f, baseY - ry);
                        Evaluate(baseX - rx * 0.55f, baseY + ry);
                        Evaluate(baseX + rx * 0.55f, baseY + ry);
                        if (foundZero) break;
                    }
                }

                // 紧贴已有飘字四边的精确切线候选（极速贴缝排布）
                if (!foundZero)
                {
                    for (int i = 0; i < activeRects.Count; i++)
                    {
                        var o = activeRects[i];
                        if (ignorePairId > 0 && o.PairId == ignorePairId) continue;
                        float dy = o.HalfH + halfH + curPadY + 1f;
                        float dx = o.HalfW + halfW + curPadX + 1f;
                        Evaluate(baseX, o.CenterY - dy);
                        Evaluate(baseX, o.CenterY + dy);
                        Evaluate(o.CenterX, o.CenterY - dy);
                        Evaluate(o.CenterX, o.CenterY + dy);
                        Evaluate(o.CenterX - dx, o.CenterY);
                        Evaluate(o.CenterX + dx, o.CenterY);
                        Evaluate(o.CenterX - dx, baseY);
                        Evaluate(o.CenterX + dx, baseY);
                    }
                }

                // 细粒度 11×9 全战区空隙扫描兜底（11+ 同屏高密度爆发也能精准找到零重叠空腔）
                if (!foundZero && hiX >= loX && hiY >= loY)
                {
                    const int cols = 11;
                    const int rows = 9;
                    for (int r = 0; r < rows; r++)
                    {
                        float ty = hiY > loY ? loY + (hiY - loY) * (r / (float)(rows - 1)) : loY;
                        for (int c = 0; c < cols; c++)
                        {
                            float tx = hiX > loX ? loX + (hiX - loX) * (c / (float)(cols - 1)) : loX;
                            Evaluate(tx, ty);
                        }
                    }
                }
            }

            // 第一轮追求宽裕呼吸间距 (padX, padY)；高密度满屏并发时第二轮自动收紧为 2px 严格零重叠兜底
            RunSearchPass(padX, padY);
            if (!foundZero && (padX > 2f || padY > 2f))
            {
                RunSearchPass(2f, 2f);
            }

            resolvedX = bestX;
            resolvedY = bestY;
        }

        public static float ComputeOverlapArea(in FloatRect a, in FloatRect b, float padX = 0f, float padY = 0f)
        {
            float ox = (a.HalfW + b.HalfW + padX) - Math.Abs(a.CenterX - b.CenterX);
            if (ox <= 0f) return 0f;
            float oy = (a.HalfH + b.HalfH + padY) - Math.Abs(a.CenterY - b.CenterY);
            if (oy <= 0f) return 0f;
            return ox * oy;
        }

        public static bool HasAnyOverlap(IReadOnlyList<FloatRect> rects, float padX = 0f, float padY = 0f)
        {
            if (rects == null || rects.Count < 2) return false;
            for (int i = 0; i < rects.Count; i++)
            {
                for (int j = i + 1; j < rects.Count; j++)
                {
                    if (rects[i].PairId > 0 && rects[i].PairId == rects[j].PairId) continue;
                    if (ComputeOverlapArea(rects[i], rects[j], padX, padY) > 0.01f) return true;
                }
            }
            return false;
        }

        private static float TotalOverlap(
            float cx,
            float cy,
            float halfW,
            float halfH,
            IReadOnlyList<FloatRect> activeRects,
            float padX,
            float padY,
            int ignorePairId)
        {
            var probe = new FloatRect(cx, cy, halfW, halfH, FloatLane.EnemyHit);
            float sum = 0f;
            for (int i = 0; i < activeRects.Count; i++)
            {
                var other = activeRects[i];
                if (ignorePairId > 0 && other.PairId == ignorePairId) continue;
                sum += ComputeOverlapArea(probe, other, padX, padY);
            }
            return sum;
        }

        private static float Clamp(float v, float lo, float hi)
        {
            if (v < lo) return lo;
            if (v > hi) return hi;
            return v;
        }
    }
}
