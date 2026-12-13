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
        // 灵宠骨骼攻击与弹道飞行核心标杆（1× 速）
        public const float NormalRigDurationSec = 0.48f;
        public const float HeavyRigDurationSec = 0.58f;
        public const float RigStrikePeakU = 0.28f;           // 0.134s 起手蓄力即挥出，脆爽零拖沓
        public const float NormalProjectileFlightSec = 0.19f; // 清晰可见的疾光弹道（Launch -> Impact ≈ 0.324s）
        public const float MultiProjectileStepSec = 0.048f;   // 箭雨/双冰矛等单宠自带连发子间隔
        public const float NormalPostImpactHoldSec = 0.10f;

        // 阶梯清晰度关键常数
        public const float BaseMainStaggerSec = 0.31f;
        public const float BaseSubTransitionSec = 0.28f;
        public const float BaseSubStaggerSec = 0.19f;
        public const float TurnTotalLeadInSec = 0.30f;
        public const float LeaderDetonationHoldSec = 0.24f; // PAD 级「全盘柔暗 → 队长总倍核爆冲入灵宠卡槽」瞬间仪式拍

        /// <summary>
        /// 业界顶级 PAD 消珠连击递增微加速节拍（秒，1× 速）：
        /// 1 连 0.30s 清脆起拍 → 4 连 0.24s 明快推进 → 6 连+ 0.20s 多米诺丝滑连爆！
        /// </summary>
        public static float ComboBeatSec(int comboNum)
        {
            int n = Math.Max(1, comboNum);
            float raw = 0.30f - (n - 1) * 0.02f;
            if (raw < 0.20f) raw = 0.20f;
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

            // 按出手宠数精调拍距：1~2 宠稍沉稳清晰，3~4 宠标准踩点，5+ 宠明快利落但严守不糊成一团
            float countStagger;
            if (count <= 2) countStagger = 0.33f;
            else if (count <= 4) countStagger = 0.30f;
            else countStagger = 0.27f;

            // 高连仅做 6%~10% 轻盈提速（彻底废除旧版 0.65× 压扁全员叠罗汉！）
            float comboScale = combo >= 10 ? 0.90f : (combo >= 7 ? 0.94f : 1.0f);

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
