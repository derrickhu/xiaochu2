using System;

namespace PetTower.Core
{
    /// <summary>
    /// 纯数学 60fps Live2D 解剖学多骨骼蒙皮求解器（零 Unity 依赖 · 供 LivingMeshGraphic 实时 60fps 渲染与 Headless NUnit 数学防畸变门禁共享）：
    /// - 全程使用像素等比刚体旋转 (RotateAroundIso)，彻底消除旧版在 (bx, by) 归一化非等比空间直接旋转导致的 2x~4x 平行四边形剪切畸变；
    /// - 使用逐角色平顶高原刚体头颅罩 (FlatTopHeadShield + wHeadRigid)，头颅/五官/双角/双耳内部权重恒等于严格刚体 (0% 畸变)，
    ///   过渡仅发生在颈部与翼根/尾根之外，且彻底移除旧版顶边陡坡折面 (SmoothStep(0.99,0.88,by))，保证全角色全身零折面。
    /// </summary>
    public static class LivingRigMath
    {
        public const float Deg2Rad = (float)(Math.PI / 180.0);

        /// <summary>预判定高翼魔蝠（供网格渲染器在 Configure 缓存一次，杜绝每帧每顶点重复字符串比较）。</summary>
        public static bool IsHighWingBatProfile(in LivingRigProfile profile)
        {
            return profile.Floating && profile.WingMaxY >= 0.90f && !string.IsNullOrEmpty(profile.Key)
                && profile.Key.StartsWith("enemy_bat", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 计算角色在解剖坐标系中的 60fps 顶点形变：
        /// 输入 bx ∈ [-1, +1] (+1 朝向敌人, -1 朝向身后), by ∈ [0, 1] (0 脚底, 1 头顶)，
        /// pixelAspect = (visW * 0.5f) / visH（用于精确像素空间等比刚体旋转）。
        /// </summary>
        public static void EvaluateAnatomicalVertex(
            in LivingRigProfile profile,
            float pixelAspect,
            float t,
            float phase,
            float wt,
            float breath2,
            float breathLag,
            float wingLift,
            float actWindup,
            float actStrike,
            float actSmear,
            float hitK,
            float hitIntensity,
            float hitShiver,
            float stunSway,
            float burnJitter,
            float ragePulse,
            ref float bx,
            ref float by)
        {
            EvaluateAnatomicalVertex(
                in profile, pixelAspect, IsHighWingBatProfile(in profile),
                t, phase, wt, breath2, breathLag, wingLift,
                actWindup, actStrike, actSmear, hitK, hitIntensity, hitShiver,
                stunSway, burnJitter, ragePulse,
                ref bx, ref by);
        }

        /// <summary>高速重载：接收已缓存的 isHighBat 标量，消灭热循环内重复字符串 StartsWith 调用。</summary>
        public static void EvaluateAnatomicalVertex(
            in LivingRigProfile profile,
            float pixelAspect,
            bool isHighBat,
            float t,
            float phase,
            float wt,
            float breath2,
            float breathLag,
            float wingLift,
            float actWindup,
            float actStrike,
            float actSmear,
            float hitK,
            float hitIntensity,
            float hitShiver,
            float stunSway,
            float burnJitter,
            float ragePulse,
            ref float bx,
            ref float by)
        {
            LivingMotionArchetype arch = profile.Archetype;
            bool floating = profile.Floating;
            float aspect = Clamp(pixelAspect > 0.05f ? pixelAspect : 0.45f, 0.15f, 3.0f);

            // Per-actor anatomical rigid head box (with safe fallback if constructed via default struct)
            float hMinX = profile.HeadMaxX > profile.HeadMinX + 0.05f ? profile.HeadMinX : -0.68f;
            float hMaxX = profile.HeadMaxX > profile.HeadMinX + 0.05f ? profile.HeadMaxX : 0.68f;
            float hMinY = profile.HeadMaxY > profile.HeadMinY + 0.05f ? profile.HeadMinY : 0.48f;
            float hMaxY = profile.HeadMaxY > profile.HeadMinY + 0.05f ? profile.HeadMaxY : 1.08f;
            float wingStartX = profile.WingStartX > 0.10f ? profile.WingStartX : 0.42f;
            float wingMaxY = profile.WingMaxY > 0.10f ? profile.WingMaxY : 0.56f;
            byte wingMode = profile.WingMode;

            float headCx = Clamp(0.5f * (hMinX + hMaxX), -0.35f, 0.35f);
            float neckY = Clamp(hMinY, 0.22f, 0.72f);

            // Grounded feet stay 100% locked onto courtyard floor (by < 0.04 -> 0, strictly 1.0 above by >= 0.24 -> zero upper shear)
            float groundLock = floating ? 1f : SmoothStep(0.04f, 0.24f, by);

            // Flat-top rigid head protection mask: strictly 0.000 everywhere inside [hMinX..hMaxX] x [hMinY..hMaxY]!
            // Wings, capes, tails, weapons, pincers, and serpent waves NEVER leak into face, eyes, ears, or horns!
            float headShield = FlatTopHeadShield(bx, by, hMinX, hMaxX, hMinY, hMaxY, 0.22f, 0.14f);

            // Flat-top rigid plateau weight for head nod: strictly 1.000 everywhere inside the head box,
            // smoothly blending 0 -> 1 ONLY across the neck collar below hMinY (zero face swirl/vortex distortion!).
            float headHoriz = 1f - FlatTopHeadShield(bx, 0.5f * (hMinY + hMaxY), hMinX, hMaxX, hMinY, hMaxY, 0.22f, 0.14f);
            float wHeadRigid = SmoothStep(Math.Max(0.14f, neckY - 0.16f), neckY - 0.02f, by) * headHoriz;

            switch (arch)
            {
                case LivingMotionArchetype.WingedHover:
                {
                    // ── 1. 零折面双谐波拟真扇翅（逐角色精确翼肩 + 像素等比旋转 + 面部刚体 0% 畸变 + 单/双翼自动适配）──
                    float wingFloor = wingMaxY >= 0.90f ? 1f : SmoothStep(0.04f, 0.24f, by);
                    float wingCeil = wingMaxY >= 0.90f ? 1f : SmoothStep(wingMaxY + 0.26f, wingMaxY - 0.04f, by);

                    float ws = Math.Max(0.22f, wingStartX);
                    float wf = ws + 0.44f;
                    float wLeft = SmoothStep(-ws, -wf, bx) * wingFloor * wingCeil * headShield;
                    float wRight = wingMode == 1 ? 0f : (SmoothStep(ws, wf, bx) * wingFloor * wingCeil * headShield);

                    // High-winged demon bats pivot near upper shoulder (0.58); perched dragons/cranes/moths pivot at wing midpoint
                    float shoulderY = isHighBat ? 0.58f : Clamp(neckY - 0.14f, 0.30f, 0.44f);
                    float baseAmp = wingMaxY >= 0.90f ? 8.2f : 10.5f;

                    if (wLeft > 0.001f)
                    {
                        float distL = Clamp01((-bx - ws) / Math.Max(0.24f, 1f - ws));
                        float strokeL = DoubleHarmonicFlap(wt - distL * 0.36f);
                        float degL = (strokeL * baseAmp - 1.2f) - actWindup * 14f + actStrike * 18f - hitK * 14f;
                        RotateAroundIso(ref bx, ref by, -ws, shoulderY, degL * wLeft, aspect);
                        by += Sin(wt - distL * 0.55f) * 0.016f * distL * wLeft;
                    }
                    if (wRight > 0.001f)
                    {
                        float distR = Clamp01((bx - ws) / Math.Max(0.24f, 1f - ws));
                        float strokeR = DoubleHarmonicFlap(wt - 0.22f - distR * 0.36f);
                        float degR = -(strokeR * (baseAmp - 0.5f) - 1.2f) + actWindup * 13f - actStrike * 17f + hitK * 13f;
                        RotateAroundIso(ref bx, ref by, ws, shoulderY, degR * wRight, aspect);
                        by += Sin(wt - 0.22f - distR * 0.55f) * 0.015f * distR * wRight;
                    }

                    // 2. Subtle lower-back tail sway strictly outside head & wings
                    float wTail = SmoothStep(-0.34f, -0.76f, bx) * Bell(by, 0.04f, Math.Min(0.36f, neckY - 0.10f)) * headShield * (1f - wLeft);
                    if (wTail > 0.001f)
                    {
                        float tailAng = Sin(wt * 0.72f - 0.90f) * 6.5f;
                        RotateAroundIso(ref bx, ref by, -0.32f, 0.22f, tailAng * wTail, aspect);
                    }

                    // 3. Chest breathing strictly below neck & outside wings
                    float chest = Bell(by, 0.14f, neckY) * headShield * (1f - wLeft) * (1f - wRight);
                    bx *= 1f + breath2 * 0.018f * chest;

                    // 4. Aerodynamic hover lift / grounded breathing rise + isotropic rigid body pitch
                    float hoverLift = floating ? (0.036f + wingLift * 0.032f) : (breath2 * 0.018f * groundLock);
                    float bodyPitch = wingLift * (floating ? 2.4f : 1.5f) * (floating ? 1f : groundLock);
                    RotateAroundIso(ref bx, ref by, 0f, floating ? 0.46f : 0.12f, bodyPitch, aspect);
                    by += hoverLift;

                    // 5. Flat-top rigid head counter-nod so eyes stay locked onto opponent with 0% distortion!
                    if (wHeadRigid > 0.001f)
                    {
                        RotateAroundIso(ref bx, ref by, headCx, neckY, -bodyPitch * 0.65f * wHeadRigid, aspect);
                    }
                    break;
                }

                case LivingMotionArchetype.SerpentDragon:
                {
                    // Celestial hover glide (pure rigid translation -> 0% head distortion) + serpentine S-wave strictly outside head!
                    float bodyMask = (floating ? 1f : groundLock) * headShield;
                    float tailBoost = 1f + SmoothStep(-0.16f, -0.82f, bx) * 0.45f;
                    if (bodyMask > 0.001f)
                    {
                        float wave = Sin(wt - by * 3.2f - bx * 1.1f);
                        float waveY = Cos(wt - bx * 2.4f);
                        bx += wave * 0.030f * bodyMask * tailBoost;
                        by += waveY * 0.016f * bodyMask;
                    }

                    float hoverY = floating ? (0.036f + Sin(wt) * 0.026f) : (breath2 * 0.018f * groundLock);
                    float hoverX = Cos(wt * 0.72f) * (floating ? 0.014f : 0.006f) * groundLock;
                    bx += hoverX;
                    by += hoverY;

                    if (wHeadRigid > 0.001f)
                    {
                        RotateAroundIso(ref bx, ref by, headCx, neckY, breathLag * 2.6f * wHeadRigid, aspect);
                    }
                    break;
                }

                case LivingMotionArchetype.SlimeJiggle:
                {
                    // Volume-preserving elastic jelly bounce + top foliage/mushroom wobble strictly above face!
                    float jiggle = Sin(wt) + 0.20f * Sin(2f * wt - 0.5f);
                    float sy = 1f + jiggle * 0.046f;
                    float sx = 1f / Sqrt(Math.Max(0.75f, sy));
                    bx *= Lerp(1f, sx, SmoothStep(0.02f, 0.30f, by));
                    by *= sy;

                    float wTop = SmoothStep(0.74f, 0.92f, by);
                    if (wTop > 0.001f)
                    {
                        float sway = Sin(wt - 0.95f) * 0.040f;
                        bx += sway * wTop * (by - 0.72f) * 1.7f;
                    }
                    break;
                }

                case LivingMotionArchetype.ToadThroat:
                {
                    // Vocal throat sac strictly below eyes & headShield protected; dorsal poison mist behind head
                    float throatW = SmoothStep(0.08f, 0.38f, bx) * Bell(by, 0.18f, 0.52f) * headShield;
                    float sacPulse = 0.5f + 0.5f * Sin(wt);
                    float sacPow = sacPulse * sacPulse;
                    if (throatW > 0.001f)
                    {
                        bx += (bx - 0.16f) * 0.11f * sacPow * throatW;
                        by += (by - 0.36f) * 0.09f * sacPow * throatW;
                    }
                    float wMist = SmoothStep(-0.18f, -0.60f, bx) * SmoothStep(0.50f, 0.84f, by) * headShield;
                    if (wMist > 0.001f)
                    {
                        bx += Sin(wt * 1.4f - by * 3.4f) * 0.024f * wMist;
                        by += Cos(wt * 1.4f - bx * 2.6f) * 0.016f * wMist;
                    }
                    by += breath2 * 0.020f * groundLock;
                    float chest = Bell(by, 0.14f, neckY) * headShield;
                    bx *= 1f - breath2 * 0.016f * chest;
                    break;
                }

                case LivingMotionArchetype.ScorpionTail:
                {
                    // Arched stinger tail strictly behind head box (smooth arc rotation + wave -> zero stinger pinch)
                    float tailX0 = Math.Min(-0.22f, hMinX);
                    float wTail = tailX0 <= -0.90f ? 0f : (SmoothStep(tailX0, tailX0 - 0.36f, bx) * SmoothStep(0.22f, 0.52f, by) * headShield);
                    if (wTail > 0.001f)
                    {
                        float tailAng = Sin(wt) * 5.8f + actWindup * 12f - actStrike * 16f;
                        RotateAroundIso(ref bx, ref by, tailX0 - 0.08f, 0.38f, tailAng * wTail, aspect);
                        bx += Sin(wt - by * 2.4f) * 0.024f * wTail;
                        by += Cos(wt - by * 2.0f) * 0.014f * wTail;
                    }
                    float pinX0 = Math.Max(0.28f, hMaxX - 0.02f);
                    float wPincer = pinX0 >= 0.88f ? 0f : (SmoothStep(pinX0, pinX0 + 0.34f, bx) * Bell(by, 0.08f, 0.66f) * headShield);
                    if (wPincer > 0.001f)
                    {
                        float pinAng = Sin(wt * 1.35f - 0.5f) * 5.2f;
                        RotateAroundIso(ref bx, ref by, pinX0, 0.34f, pinAng * wPincer, aspect);
                    }
                    by += breath2 * 0.016f * groundLock;
                    break;
                }

                case LivingMotionArchetype.QuadrupedFoxDeer:
                {
                    // Playful fluffy tail wave strictly behind head box (no horizontal cut across tall curved fox tails!)
                    float tailX0 = Math.Min(-0.26f, hMinX);
                    float tailUpperSoft = SmoothStep(1.12f, 0.66f, by);
                    float wTail = tailX0 <= -0.90f ? 0f : (SmoothStep(tailX0, tailX0 - 0.42f, bx) * SmoothStep(0.06f, 0.26f, by) * tailUpperSoft * headShield);
                    if (wTail > 0.001f)
                    {
                        float distT = Clamp01((-bx - (-tailX0)) / Math.Max(0.25f, 1f + tailX0));
                        float tailAng = Sin(wt * 1.45f - distT * 0.55f) * 8.0f;
                        RotateAroundIso(ref bx, ref by, tailX0 - 0.04f, 0.34f, tailAng * wTail, aspect);
                        by += Sin(wt * 1.45f - distT * 0.90f) * 0.012f * distT * wTail;
                    }
                    float chest = Bell(by, 0.14f, neckY) * headShield;
                    bx *= 1f + breath2 * 0.018f * chest;
                    by += breath2 * 0.020f * groundLock;

                    if (wHeadRigid > 0.001f)
                    {
                        RotateAroundIso(ref bx, ref by, headCx, neckY, -breathLag * 2.5f * wHeadRigid, aspect);
                    }
                    break;
                }

                case LivingMotionArchetype.HeavyTitan:
                {
                    // Deep chest heave strictly below neck + heavy armored gauntlets sway below shoulders
                    float chest = Bell(by, 0.14f, neckY) * headShield;
                    bx *= 1f + breath2 * 0.022f * chest;
                    by += breath2 * 0.022f * groundLock;

                    float armCeil = SmoothStep(neckY + 0.16f, neckY - 0.06f, by);
                    float wFrontArm = SmoothStep(0.32f, 0.72f, bx) * SmoothStep(0.12f, 0.30f, by) * armCeil * headShield;
                    float wBackArm = SmoothStep(-0.32f, -0.72f, bx) * SmoothStep(0.12f, 0.30f, by) * armCeil * headShield;
                    if (wFrontArm > 0.001f) RotateAroundIso(ref bx, ref by, 0.30f, neckY - 0.08f, breathLag * 4.0f * wFrontArm, aspect);
                    if (wBackArm > 0.001f) RotateAroundIso(ref bx, ref by, -0.30f, neckY - 0.08f, -breathLag * 3.8f * wBackArm, aspect);

                    if (wHeadRigid > 0.001f)
                    {
                        RotateAroundIso(ref bx, ref by, headCx, neckY, -breathLag * 2.2f * wHeadRigid, aspect);
                    }
                    break;
                }

                default: // HumanoidWarrior
                {
                    // Grounded boots + chest breath below neck + optional hover + cape wind wave + front weapon poise + rigid head nod!
                    float chest = Bell(by, 0.14f, neckY) * headShield;
                    bx *= 1f + breath2 * 0.018f * chest;
                    by += (floating ? (0.036f + Sin(wt * 0.9f) * 0.028f) : 0f) + breath2 * 0.020f * groundLock;

                    float clothX0 = Math.Min(-0.26f, hMinX);
                    float wCloth = clothX0 <= -0.90f ? 0f : (SmoothStep(clothX0, clothX0 - 0.36f, bx) * SmoothStep(0.10f, 0.32f, by) * headShield);
                    if (wCloth > 0.001f)
                    {
                        float distC = Clamp01((-bx - (-clothX0)) / Math.Max(0.25f, 1f + clothX0));
                        float windWave = Sin(t * 4.6f + phase - distC * 3.0f - (1f - by) * 1.2f);
                        bx += windWave * 0.024f * distC * wCloth;
                        by += Cos(t * 4.6f + phase - distC * 2.6f) * 0.014f * distC * wCloth;
                    }

                    float weapX0 = Math.Max(0.32f, hMaxX);
                    float weapCeil = SmoothStep(neckY + 0.36f, neckY - 0.02f, by);
                    float wWeapon = weapX0 >= 0.90f ? 0f : (SmoothStep(weapX0, weapX0 + 0.34f, bx) * SmoothStep(0.12f, 0.30f, by) * weapCeil * headShield);
                    if (wWeapon > 0.001f)
                    {
                        float weapAng = breathLag * 3.8f - actWindup * 14f + actStrike * 20f;
                        RotateAroundIso(ref bx, ref by, weapX0, Clamp(neckY - 0.08f, 0.28f, 0.52f), weapAng * wWeapon, aspect);
                    }

                    if (wHeadRigid > 0.001f)
                    {
                        RotateAroundIso(ref bx, ref by, headCx, neckY, -breathLag * 2.4f * wHeadRigid, aspect);
                    }
                    break;
                }
            }

            // ── Universal Status Physical Feedback (all isotropic pixel-space rotations -> zero face shear!) ──
            if (Math.Abs(stunSway) > 0.001f && actWindup <= 0.01f && actStrike <= 0.01f)
            {
                RotateAroundIso(ref bx, ref by, 0f, 0.10f, stunSway * 7.5f * groundLock, aspect);
                by -= 0.020f * Math.Abs(stunSway) * groundLock;
            }
            if (Math.Abs(burnJitter) > 0.0001f)
            {
                bx += burnJitter * groundLock;
            }
            if (ragePulse > 0.0001f)
            {
                bx *= 1f + ragePulse * groundLock;
                by *= 1f + ragePulse * 0.8f;
            }

            // ── Universal 60fps 4-Beat Skeletal Attack Deformation (Isotropic rigid coil -> explosive forward whip!) ──
            if (actWindup > 0.001f)
            {
                float k = actWindup;
                RotateAroundIso(ref bx, ref by, 0f, 0.08f, 10f * k * groundLock, aspect);
                bx -= 0.08f * k * groundLock;
                bx *= 1f + 0.045f * k * groundLock;
                by *= 1f - 0.045f * k;
            }
            if (actStrike > 0.001f)
            {
                float k = actStrike;
                RotateAroundIso(ref bx, ref by, 0f, 0.08f, -12f * k * groundLock, aspect);
                bx += 0.12f * k * groundLock;
                float smearLead = SmoothStep(-0.10f, 0.85f, bx) * SmoothStep(0.18f, 0.78f, by) * (0.25f + 0.75f * headShield);
                bx += actSmear * 0.14f * smearLead;
                bx *= 1f + 0.05f * k * groundLock;
                by *= 1f - 0.03f * k;
            }

            // ── Universal 60fps Hit Recoil (Isotropic knockback whip + micro-shiver) ──
            if (hitK > 0.001f)
            {
                float hk = hitK * Clamp(hitIntensity, 0.5f, 1.45f);
                RotateAroundIso(ref bx, ref by, 0f, 0.06f, 14f * hk * groundLock, aspect);
                bx += (-0.15f * hk + hitShiver) * groundLock;
                bx *= 1f - 0.09f * Math.Min(1f, hk) * groundLock;
                by *= 1f + 0.09f * Math.Min(1f, hk);
            }
        }

        /// <summary>
        /// 真实像素空间等比刚体旋转：先按 pixelAspect = (visW * 0.5) / visH 映射至等距像素坐标，
        /// 刚体旋转后再映射回归一化解剖坐标，彻底杜绝 (bx, by) 坐标非等比导致的 2x~4x 平行四边形剪切！
        /// </summary>
        public static void RotateAroundIso(ref float x, ref float y, float px, float py, float deg, float pixelAspect)
        {
            if (Math.Abs(deg) < 0.001f) return;
            float asp = Math.Max(0.15f, pixelAspect);
            float r = deg * Deg2Rad;
            float c = Cos(r);
            float s = Sin(r);
            float dx = (x - px) * asp;
            float dy = y - py;
            x = px + (dx * c - dy * s) / asp;
            y = py + (dx * s + dy * c);
        }

        /// <summary>
        /// 平顶高原刚体头部遮罩：在 [minX..maxX] x [minY..maxY] 盒内严格恒等于 0.0（梯度恒为 0），
        /// 盒外沿 marginX / marginY 做 C1 平滑过渡至 1.0。
        /// </summary>
        public static float FlatTopHeadShield(
            float bx, float by,
            float minX, float maxX, float minY, float maxY,
            float marginX, float marginY)
        {
            // 快速短路：头部刚体盒内部零开方零 SmoothStep（覆盖约 35% 顶点）
            if (bx >= minX && bx <= maxX && by >= minY && by <= maxY) return 0f;

            float dx = 0f;
            if (bx < minX) dx = (minX - bx) / (marginX > 0.04f ? marginX : 0.04f);
            else if (bx > maxX) dx = (bx - maxX) / (marginX > 0.04f ? marginX : 0.04f);

            float dy = 0f;
            if (by < minY) dy = (minY - by) / (marginY > 0.04f ? marginY : 0.04f);
            else if (by > maxY) dy = (by - maxY) / (marginY > 0.04f ? marginY : 0.04f);

            float dSq = dx * dx + dy * dy;
            if (dSq >= 1f) return 1f;
            float dOut = Sqrt(dSq);
            return dOut * dOut * (3f - 2f * dOut);
        }

        private static float DoubleHarmonicFlap(float rad)
            => Sin(rad) + 0.18f * Sin(2f * rad - 0.55f);

        private static float SmoothStep(float e0, float e1, float x)
        {
            float d = e1 - e0;
            if (Math.Abs(d) < 1e-5f) return x >= e1 ? 1f : 0f;
            float t = Clamp01((x - e0) / d);
            return t * t * (3f - 2f * t);
        }

        private static float Bell(float v, float lo, float hi)
        {
            float mid = (lo + hi) * 0.5f;
            float half = Math.Max(0.05f, (hi - lo) * 0.5f);
            float d = Clamp01(Math.Abs(v - mid) / half);
            float inv = 1f - d;
            return inv * inv * (3f - 2f * inv);
        }

        private static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        private static float Clamp01(float v) => v < 0f ? 0f : (v > 1f ? 1f : v);
        private static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        private static float Sin(float v) => (float)Math.Sin(v);
        private static float Cos(float v) => (float)Math.Cos(v);
        private static float Sqrt(float v) => (float)Math.Sqrt(v);
    }
}
