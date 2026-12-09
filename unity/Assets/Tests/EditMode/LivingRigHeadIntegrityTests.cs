using System;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 全 121 名战斗角色（含玄冰龙皇 pet_006）60fps 骨骼蒙皮零头颅畸变与零折面数学门禁：
    /// 直接调用运行时真实求解器 LivingRigMath.EvaluateAnatomicalVertex，在 20×20 网格 × 8 相位上计算精确像素空间 2D 雅可比矩阵：
    /// 1. 验证像素等比刚体旋转 (RotateAroundIso) 在极端宽高比下严格保距保角（aniso == 1.0000, det == 1.0000）；
    /// 2. 验证玄冰龙皇 (pet_006) 头部（双角/五官/双耳鳍）0% 畸变、双翼自然扇动、四爪稳固锁地；
    /// 3. 验证全图鉴 121 角色待机全周期头部严格刚体（非软泥角色 HeadAniso <= 1.005）、全身零折面（MinDet >= 0.30）且具备鲜活动态；
    /// 4. 防回归校验历史误分类人形/无翼/单侧翼角色（pet_041/pet_073/pet_076/pet_090/pet_097/enemy_moss_sprite_wood 等）。
    /// </summary>
    public sealed class LivingRigHeadIntegrityTests
    {
        private const int GridCols = 20;
        private const int GridRows = 20;

        private static (float headAniso, float headArea, float minDet, float maxDisp) MeasureActorIdleMetrics(
            in LivingRigProfile profile,
            float pixelAspect)
        {
            float freq = profile.CycleFreq > 0.5f ? profile.CycleFreq : 3.0f;
            float worstHeadAniso = 1f;
            float worstHeadArea = 1f;
            float minDet = 10f;
            float maxDisp = 0f;

            var restX = new float[GridRows + 1, GridCols + 1];
            var restY = new float[GridRows + 1, GridCols + 1];
            var defX = new float[GridRows + 1, GridCols + 1];
            var defY = new float[GridRows + 1, GridCols + 1];

            for (int iy = 0; iy <= GridRows; iy++)
            {
                float fy = (float)iy / GridRows;
                for (int ix = 0; ix <= GridCols; ix++)
                {
                    float fx = (float)ix / GridCols;
                    float bx0 = (fx - 0.5f) * 2f;
                    restX[iy, ix] = bx0 * pixelAspect;
                    restY[iy, ix] = fy;
                }
            }

            // Cell step in (bx, by) is (0.10, 0.05) -> half-cell inset (0.05, 0.03) guarantees all 4 cell vertices sit inside HeadBox!
            float innerMinX = profile.HeadMinX + 0.05f;
            float innerMaxX = profile.HeadMaxX - 0.05f;
            float innerMinY = profile.HeadMinY + 0.03f;
            float innerMaxY = profile.HeadMaxY - 0.03f;

            for (int k = 0; k < 8; k++)
            {
                float wt = k * (float)(Math.PI * 0.25);
                float t = wt / freq;
                float breath2 = (float)(Math.Sin(wt) + 0.18 * Math.Sin(2.0 * wt - 0.45));
                float breathLag = (float)Math.Sin(wt - 0.65);
                float wingLift = (float)Math.Sin(wt - 0.48);

                for (int iy = 0; iy <= GridRows; iy++)
                {
                    float fy = (float)iy / GridRows;
                    for (int ix = 0; ix <= GridCols; ix++)
                    {
                        float fx = (float)ix / GridCols;
                        float bx = (fx - 0.5f) * 2f;
                        float by = fy;
                        LivingRigMath.EvaluateAnatomicalVertex(
                            in profile, pixelAspect,
                            t, 0f, wt, breath2, breathLag, wingLift,
                            0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f,
                            ref bx, ref by);
                        float px = bx * pixelAspect;
                        float py = by;
                        defX[iy, ix] = px;
                        defY[iy, ix] = py;

                        float disp = (float)Math.Sqrt((px - restX[iy, ix]) * (px - restX[iy, ix]) + (py - restY[iy, ix]) * (py - restY[iy, ix]));
                        if (disp > maxDisp) maxDisp = disp;
                    }
                }

                for (int iy = 0; iy < GridRows; iy++)
                {
                    float cby = (iy + 0.5f) / GridRows;
                    for (int ix = 0; ix < GridCols; ix++)
                    {
                        float cbx = (((ix + 0.5f) / GridCols) - 0.5f) * 2f;

                        float dx0 = restX[iy, ix + 1] - restX[iy, ix];
                        float dy0 = restY[iy + 1, ix] - restY[iy, ix];
                        float j00 = (defX[iy, ix + 1] - defX[iy, ix]) / dx0;
                        float j10 = (defY[iy, ix + 1] - defY[iy, ix]) / dx0;
                        float j01 = (defX[iy + 1, ix] - defX[iy, ix]) / dy0;
                        float j11 = (defY[iy + 1, ix] - defY[iy, ix]) / dy0;

                        float det = j00 * j11 - j01 * j10;
                        if (det < minDet) minDet = det;

                        if (cbx >= innerMinX && cbx <= innerMaxX && cby >= innerMinY && cby <= innerMaxY)
                        {
                            float a = j00 * j00 + j10 * j10;
                            float c = j01 * j01 + j11 * j11;
                            float b = j00 * j01 + j10 * j11;
                            float tr = a + c;
                            float disc = (float)Math.Sqrt(Math.Max(0f, (a - c) * (a - c) + 4f * b * b));
                            float smax = (float)Math.Sqrt(Math.Max(1e-8f, 0.5f * (tr + disc)));
                            float smin = (float)Math.Sqrt(Math.Max(1e-8f, 0.5f * (tr - disc)));
                            float aniso = smax / smin;
                            float absDet = Math.Max(1e-4f, Math.Abs(det));
                            float areaDist = Math.Max(absDet, 1f / absDet);

                            if (aniso > worstHeadAniso) worstHeadAniso = aniso;
                            if (areaDist > worstHeadArea) worstHeadArea = areaDist;
                        }
                    }
                }
            }

            return (worstHeadAniso, worstHeadArea, minDet, maxDisp);
        }

        [Test]
        public void RotateAroundIso_PreservesPixelDistancesAndAngles_AcrossAllAspectRatios()
        {
            float[] aspects = { 0.22f, 0.35f, 0.51f, 1.00f, 1.75f };
            foreach (float asp in aspects)
            {
                float x1 = 0.40f, y1 = 0.82f;
                float x2 = -0.30f, y2 = 0.65f;
                float origDist = (float)Math.Sqrt(
                    Math.Pow((x2 - x1) * asp, 2) + Math.Pow(y2 - y1, 2));

                LivingRigMath.RotateAroundIso(ref x1, ref y1, 0.05f, 0.50f, 23.5f, asp);
                LivingRigMath.RotateAroundIso(ref x2, ref y2, 0.05f, 0.50f, 23.5f, asp);

                float rotDist = (float)Math.Sqrt(
                    Math.Pow((x2 - x1) * asp, 2) + Math.Pow(y2 - y1, 2));
                Assert.IsTrue(Math.Abs(rotDist - origDist) < 1e-4f,
                    $"aspect={asp} 下 RotateAroundIso 必须严格保持像素欧氏距离零畸变");
            }
        }

        [Test]
        public void FlatTopHeadShield_IsStrictlyZeroAcrossEntireHeadPlateau()
        {
            var p6 = LivingRigCatalog.ResolvePet("pet_006", null);
            // Sample snout, eyes, ear-fins, and both ice horns of 玄冰龙皇
            (float bx, float by)[] headPts =
            {
                (0.00f, 0.72f), (-0.42f, 0.75f), (0.65f, 0.75f),
                (-0.32f, 0.95f), (0.40f, 0.95f), (0.10f, 0.55f),
            };
            foreach (var pt in headPts)
            {
                float shield = LivingRigMath.FlatTopHeadShield(
                    pt.bx, pt.by, p6.HeadMinX, p6.HeadMaxX, p6.HeadMinY, p6.HeadMaxY, 0.22f, 0.14f);
                Assert.AreEqual(0f, shield, 1e-6f,
                    $"玄冰龙皇头颅内点 ({pt.bx}, {pt.by}) 的 headShield 必须严格为 0，严禁被扇翅拖拽畸变！");
            }

            // Outer dragon wingtips must remain free to flap (shield == 1.0)
            float leftWingShield = LivingRigMath.FlatTopHeadShield(
                -0.88f, 0.35f, p6.HeadMinX, p6.HeadMaxX, p6.HeadMinY, p6.HeadMaxY, 0.22f, 0.14f);
            float rightWingShield = LivingRigMath.FlatTopHeadShield(
                0.88f, 0.35f, p6.HeadMinX, p6.HeadMaxX, p6.HeadMinY, p6.HeadMaxY, 0.22f, 0.14f);
            Assert.AreEqual(1f, leftWingShield, 1e-4f, "玄冰龙皇左翼外展区应完全自由扇翅");
            Assert.AreEqual(1f, rightWingShield, 1e-4f, "玄冰龙皇右翼外展区应完全自由扇翅");
        }

        [Test]
        public void Pet006_XuanBingLongHuang_HasZeroHeadDistortion_LivelyWings_AndGroundedClaws()
        {
            var p6 = LivingRigCatalog.ResolvePet("pet_006", null);
            Assert.AreEqual(LivingMotionArchetype.WingedHover, p6.Archetype);
            Assert.IsFalse(p6.Floating);

            float pixelAspect = 0.513f; // Exact aspect ratio of pet_006.png
            var (headAniso, headArea, minDet, maxDisp) = MeasureActorIdleMetrics(in p6, pixelAspect);

            Assert.IsTrue(headAniso <= 1.005f, $"玄冰龙皇头部各向异性畸变必须 <= 1.005，实测 {headAniso:F4}");
            Assert.IsTrue(headArea <= 1.005f, $"玄冰龙皇头部面积缩放畸变必须 <= 1.005，实测 {headArea:F4}");
            Assert.GreaterOrEqual(minDet, 0.50f, $"玄冰龙皇全身不得出现网格折面，实测 minDet={minDet:F3}");
            Assert.GreaterOrEqual(maxDisp, 0.025f, $"玄冰龙皇双翼与呼气应有清晰 60fps 活力，实测 maxDisp={maxDisp:F3}");

            // Grounded claws at by=0 must stay 100% anchored to floor across full cycle
            for (int k = 0; k < 8; k++)
            {
                float wt = k * (float)(Math.PI * 0.25);
                float bx = 0.15f, by = 0f;
                LivingRigMath.EvaluateAnatomicalVertex(
                    in p6, pixelAspect, wt / p6.CycleFreq, 0f, wt,
                    (float)(Math.Sin(wt) + 0.18 * Math.Sin(2 * wt - 0.45)),
                    (float)Math.Sin(wt - 0.65), (float)Math.Sin(wt - 0.48),
                    0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f,
                    ref bx, ref by);
                Assert.IsTrue(Math.Abs(bx - 0.15f) < 1e-4f, "玄冰龙皇落地脚爪水平位置不得滑动");
                Assert.IsTrue(Math.Abs(by) < 1e-4f, "玄冰龙皇落地脚爪垂直位置不得悬空");
            }
        }

        [Test]
        public void All121Actors_HaveZeroHeadDistortion_ZeroMeshFolding_AndActiveIdleVitality()
        {
            Assert.AreEqual(121, LivingRigCatalog.Profiles.Count);

            foreach (var kv in LivingRigCatalog.Profiles)
            {
                var p = kv.Value;
                Assert.Greater(p.HeadMaxX, p.HeadMinX + 0.15f, $"角色 {p.Key} HeadMinX..HeadMaxX 区间无效");
                Assert.Greater(p.HeadMaxY, p.HeadMinY + 0.15f, $"角色 {p.Key} HeadMinY..HeadMaxY 区间无效");

                // Approximate sprite pixel aspect ratio from measured UV tight box (square canvas baseline)
                float uSpan = Math.Max(0.25f, p.UMax - p.UMin);
                float vSpan = Math.Max(0.25f, p.VMax - p.VMin);
                float approxAspect = Math.Max(0.22f, Math.Min(1.20f, 0.5f * (uSpan / vSpan)));

                var (headAniso, headArea, minDet, maxDisp) = MeasureActorIdleMetrics(in p, approxAspect);

                if (p.Archetype == LivingMotionArchetype.SlimeJiggle)
                {
                    Assert.IsTrue(headAniso <= 1.12f, $"软泥角色 {p.Key} 果冻形变幅度过大: {headAniso:F4}");
                }
                else
                {
                    Assert.IsTrue(headAniso <= 1.005f,
                        $"角色 {p.Key} ({p.Archetype}) 头部出现畸变！HeadAniso={headAniso:F4} (上限 1.005)");
                    Assert.IsTrue(headArea <= 1.005f,
                        $"角色 {p.Key} ({p.Archetype}) 头部出现挤压/膨胀！HeadArea={headArea:F4} (上限 1.005)");
                }

                Assert.GreaterOrEqual(minDet, 0.30f,
                    $"角色 {p.Key} ({p.Archetype}) 存在网格折面/严重挤压！MinDet={minDet:F3} (下限 0.30)");
                Assert.GreaterOrEqual(maxDisp, 0.015f,
                    $"角色 {p.Key} ({p.Archetype}) 待机动作过小近似静止！MaxDisp={maxDisp:F3}");
            }
        }

        [Test]
        public void VisuallyAuditedArchetypes_PreventWinglessBipedalAndFrontFaceFlapRegressions()
        {
            // Wingless bipedal warriors previously misclassified into WingedHover/Serpent/Scorpion/Toad/Slime
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_041", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_036", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_084", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_058", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_066", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_090", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_097", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolvePet("pet_073", null).Archetype);
            Assert.AreEqual(LivingMotionArchetype.HumanoidWarrior, LivingRigCatalog.ResolveEnemy("enemy_moss_sprite_wood", null).Archetype);

            // Back-wing-only creatures must use WingMode=1 so front face/snout is never flapped
            Assert.AreEqual((byte)1, LivingRigCatalog.ResolvePet("pet_076", null).WingMode, "烈焰狮鹫翼在背侧，必须 WingMode=1");
            Assert.AreEqual((byte)1, LivingRigCatalog.ResolvePet("pet_046", null).WingMode, "毒蕊木蜂翼在背侧，必须 WingMode=1");
            Assert.AreEqual((byte)1, LivingRigCatalog.ResolvePet("pet_013", null).WingMode, "雷纹玉蝉翼在背侧，必须 WingMode=1");
        }
    }
}
