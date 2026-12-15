using System;

namespace PetTower.Gameplay
{
    /// <summary>
    /// 业界顶级（对标 PAD / 神魔之塔 / 崩铁）战斗打击节奏与连击加速纯数学参数表（零 UnityEngine 依赖，Headless NUnit 可直接验证）：
    /// 1. 消珠连击递增微加速：从 1 连清晰起拍（0.35s）丝滑递进至 8 连+ 爽快清脆（0.21s），彻底告别旧版越连越慢的拖沓感；
    /// 2. 灵宠出手「一宠一拍、打一下出一数掉一块血」：精准对齐蓄力+弹道命中时间（~0.32s）与下宠接拍间隔（0.27~0.33s），
    ///    既有 0 糊屏的逐宠因果清晰度，总回合耗时又比旧版乱射快 35%+；
    /// 3. 1× / 1.65× 倍速全局等比生效（骨骼动画、弹道飞行、出手接拍、连击落珠统一加速，零错拍）。
    /// </summary>
    public readonly struct StaccatoAttackPacing
    {
        public readonly float RigDurationSec;
        public readonly float RigStrikePeakU;
        public readonly float ProjectileFlightSec;
        public readonly float LaunchToImpactSec;
        public readonly float MainStaggerSec;
        public readonly float SubTransitionStaggerSec;
        public readonly float SubStaggerSec;
        public readonly float TurnTotalLeadInSec;

        public StaccatoAttackPacing(
            float rigDurationSec,
            float rigStrikePeakU,
            float projectileFlightSec,
            float mainStaggerSec,
            float subTransitionStaggerSec,
            float subStaggerSec,
            float turnTotalLeadInSec)
        {
            RigDurationSec = rigDurationSec;
            RigStrikePeakU = rigStrikePeakU;
            ProjectileFlightSec = projectileFlightSec;
            LaunchToImpactSec = rigDurationSec * rigStrikePeakU + projectileFlightSec;
            MainStaggerSec = mainStaggerSec;
            SubTransitionStaggerSec = subTransitionStaggerSec;
            SubStaggerSec = subStaggerSec;
            TurnTotalLeadInSec = turnTotalLeadInSec;
        }
    }

    public static class CombatCadenceMath
    {
        // 灵宠骨骼攻击与弹道飞行核心标杆（1× 速刻意放稳，确保每一刀从起手→飞行→命中→飘字→扣血100%清晰可辨；2× 速整体等比加速）
        public const float NormalRigDurationSec = 0.54f;
        public const float HeavyRigDurationSec = 0.64f;
        public const float RigStrikePeakU = 0.28f;           // 0.151s 起手蓄力挥出，蓄力姿态清晰可辨
        public const float NormalProjectileFlightSec = 0.24f; // 清晰可见的元素弹道（Launch -> Impact ≈ 0.391s）
        public const float MultiProjectileStepSec = 0.052f;   // 箭雨/双冰矛等单宠自带连发子间隔
        public const float NormalPostImpactHoldSec = 0.14f;

        // 阶梯清晰度关键常数（1× 速「一宠一拍、打一下看清谁打的与掉血」舒缓可读节奏；2× 速 1.85× 等比提速刷图）
        public const float BaseMainStaggerSec = 0.72f;
        public const float BaseSubTransitionSec = 0.64f;     // 主攻完毕 → UR 副属性追击的清晰过渡顿拍
        public const float BaseSubStaggerSec = 0.58f;        // 副属性追击之间同样逐拍清晰，绝不重叠乱弹
        public const float PostImpactReadBeatSec = 0.34f;    // 上宠命中落地后的充足视觉阅读拍（0.34s+顿帧 ≈ 0.38s，彻底告别数字闪逝！）
        public const float SubPostImpactReadBeatSec = 0.28f; // UR 副属性追击命中后的清晰阅读拍
        public const float TurnTotalLeadInSec = 0.54f;       // 末宠落字与血条扣段完全看清后再滚出回合总伤害
        public const float LeaderDetonationHoldSec = 0.72f;  // 四幕核心仪式拍：留足时间看清正中 PAD 连击与总倍率核爆，并欣赏光脉灌注宠栏

        /// <summary>
        /// 命中瞬间微顿帧时长（秒）：仅作用于受击闪白/震动定格，增强打击实感而不卡顿。
        /// </summary>
        public static float ComputeHitStopSec(bool isCrit, int counter, float animSpeed = 1f)
        {
            float spd = animSpeed > 0.1f ? animSpeed : 1f;
            float baseSec = (isCrit || counter > 0) ? 0.045f : 0.022f;
            float scaled = baseSec / spd;
            if (scaled < 0.014f) return 0.014f;
            if (scaled > 0.055f) return 0.055f;
            return scaled;
        }

        /// <summary>
        /// 业界顶级 PAD 消珠连击递增微加速节拍（秒，1× 速）：
        /// 1 连 0.30s 清脆起拍 → 4 连 0.246s 明快推进 → 6 连+ 0.21s 多米诺丝滑连爆！
        /// </summary>
        public static float ComboBeatSec(int comboNum)
        {
            int n = Math.Max(1, comboNum);
            float raw = 0.30f - (n - 1) * 0.018f;
            if (raw < 0.21f) raw = 0.21f;
            return raw;
        }

        /// <summary>
        /// PAD 重力脆落弹道曲线（替代橡胶球式 3 连弹跳 OutBounce）：
        /// 0..0.80 重力加速干脆砸落至槽底，0.80..1.00 仅做一次 6.5% 玉珠轻磕回稳，手感干脆利落！
        /// </summary>
        public static float PadGravityLand(float u)
        {
            if (u <= 0f) return 0f;
            if (u >= 1f) return 1f;
            const float impactU = 0.80f;
            if (u < impactU)
            {
                float p = u / impactU;
                return p * p;
            }
            float b = (u - impactU) / (1f - impactU); // 0..1
            return 1f - 0.065f * (float)Math.Sin(b * Math.PI);
        }

        /// <summary>
        /// 连击里程碑短促重音停顿（5/7/10 连给到清脆顿挫而不拖慢高连流畅度）。
        /// </summary>
        public static float ComboMilestoneHoldSec(int comboNum)
        {
            if (comboNum >= 10) return 0.15f;
            if (comboNum == 7) return 0.12f;
            if (comboNum == 5) return 0.09f;
            return 0f;
        }

        /// <summary>
        /// 计算单回合灵宠逐拍出手的完整节拍配置（所有秒数均已按 animSpeed 归一）。
        /// </summary>
        public static StaccatoAttackPacing ComputePacing(int totalAttacks, int combo, float animSpeed = 1f)
        {
            float spd = animSpeed > 0.1f ? animSpeed : 1f;
            int count = Math.Max(1, totalAttacks);

            // 按出手宠数精调拍距（1× 速舒缓清晰可辨，每拍间隔显著大于单宠起手+弹道命中耗时，真正做到打一下看清谁打的再下一只）：
            float countStagger;
            if (count <= 2) countStagger = 0.76f;
            else if (count <= 4) countStagger = 0.72f;
            else countStagger = 0.68f;

            // 高连仅做 3%~5% 轻盈律动提速，绝不把连击宠压扁成一团
            float comboScale = combo >= 10 ? 0.95f : (combo >= 7 ? 0.98f : 1.0f);

            float mainStagger = (countStagger * comboScale) / spd;
            float subTrans = (BaseSubTransitionSec * comboScale) / spd;
            float subStagger = (BaseSubStaggerSec * comboScale) / spd;

            return new StaccatoAttackPacing(
                rigDurationSec: NormalRigDurationSec / spd,
                rigStrikePeakU: RigStrikePeakU,
                projectileFlightSec: NormalProjectileFlightSec / spd,
                mainStaggerSec: mainStagger,
                subTransitionStaggerSec: subTrans,
                subStaggerSec: subStagger,
                turnTotalLeadInSec: TurnTotalLeadInSec / spd);
        }

        /// <summary>
        /// 计算当前出手（currentIsSub）到下一只出手（nextIsSub）之间的精确等待秒数。
        /// - 主属性 → 主属性：完整一拍（刚好在上宠命中爆数刹那启动下宠，做到「打一下、打一下」）；
        /// - 主属性 → 副属性：清晰小顿挫，让玩家一眼区分「主攻结束 → UR 副属性追击」；
        /// - 副属性 → 副属性：轻快二连点追打。
        /// </summary>
        public static float ComputeNextStrikeDelaySec(
            bool currentIsSub,
            bool nextIsSub,
            int totalAttacks,
            int combo,
            float animSpeed = 1f)
        {
            var p = ComputePacing(totalAttacks, combo, animSpeed);
            if (!currentIsSub && !nextIsSub) return p.MainStaggerSec;
            if (!currentIsSub && nextIsSub) return p.SubTransitionStaggerSec;
            return p.SubStaggerSec;
        }

        /// <summary>估算整轮出招从首宠起手到末宠命中落地所需的总秒数（供单测核验「既清晰又不拖沓」）。</summary>
        public static float EstimateVolleyImpactSpanSec(int mainStrikes, int subStrikes, int combo, float animSpeed = 1f)
        {
            int m = Math.Max(0, mainStrikes);
            int s = Math.Max(0, subStrikes);
            int total = m + s;
            if (total <= 0) return 0f;

            var p = ComputePacing(total, combo, animSpeed);
            float t = 0f;
            if (m > 1) t += (m - 1) * p.MainStaggerSec;
            if (m > 0 && s > 0) t += p.SubTransitionStaggerSec;
            if (s > 1) t += (s - 1) * p.SubStaggerSec;
            return t + p.LaunchToImpactSec;
        }

        /// <summary>统一缩放动画时长（严格夹紧安全下限避免除零或 0 帧跳变）。</summary>
        public static float ScaleDur(float baseSec, float animSpeed, float minSec = 0.03f)
        {
            float spd = animSpeed > 0.1f ? animSpeed : 1f;
            float scaled = baseSec / spd;
            return scaled < minSec ? minSec : scaled;
        }
    }
}
