using System;
using PetTower.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 业界顶级 60fps Live2D 级 20×20 解剖学多骨骼蒙皮网格渲染器（1 DrawCall · 零 GC · 零切缝 · 零抽帧卡顿）：
    /// - 严格贴合角色真实非透明像素包围盒 (UMin..UMax, VMin..VMax) 生成 441 顶点 / 800 三角形高密网格；
    /// - 8 大原生 60fps 解剖学动态原型（翼展双谐波扇翅+羽尖滞后弯曲 / 人形落地呼气+披风旗帜行波+兵器微摆 / 四足柔尾摆动 /
    ///   蛟龙游弋S形行波 / 重装胸廓起伏 / 软泥体积守恒弹性果冻 / 毒蟾鸣囊呼吸鼓胀 / 毒蝎毒尾威胁摇摆）；
    /// - 内置「面部刚体保护罩」，翅膀 ±28° 剧烈扇动、披风烈风翻涌时五官与头颅 0% 畸变，同时叠加 4 拍丝滑攻击形变与动态速度拖尾！
    /// </summary>
    public sealed class LivingMeshGraphic : MaskableGraphic
    {
        public const int GridCols = 20;
        public const int GridRows = 20;
        private const int VertCount = (GridCols + 1) * (GridRows + 1);

        private Sprite _sprite;
        private LivingRigProfile _profile;
        private bool _wantFacingRight = true;
        private float _flipX = 1f;

        // Live 60fps animation inputs (zero allocation)
        private float _time;
        private float _phase;
        private bool _inAction;
        private float _actionU;
        private float _hitU;
        private float _hitIntensity = 1f;
        private float _multiStrikeSnap;
        private float _stunAmt;
        private float _burnAmt;
        private float _rageAmt;

        // Reusable scratch vertex buffer (zero GC per frame)
        private readonly UIVertex[] _vertCache = new UIVertex[VertCount];

        public Sprite Sprite => _sprite;
        public float FlipX => _flipX;

        public override Texture mainTexture => _sprite != null && _sprite.texture != null ? _sprite.texture : s_WhiteTexture;

        public void Configure(Sprite sprite, LivingRigProfile profile, bool wantFacingRight, float flipX, float phaseOffset)
        {
            _sprite = sprite;
            _profile = profile;
            _wantFacingRight = wantFacingRight;
            _flipX = flipX < 0f ? -1f : 1f;
            _phase = phaseOffset;
            SetAllDirty();
        }

        public void SetSpriteOnly(Sprite sprite, float flipX)
        {
            _sprite = sprite;
            _flipX = flipX < 0f ? -1f : 1f;
            SetAllDirty();
        }

        public void SetPoseState(
            float timeSec,
            bool inAction,
            float actionU,
            float hitU,
            float hitIntensity,
            float multiStrikeSnap,
            float stunAmt,
            float burnAmt,
            float rageAmt)
        {
            _time = timeSec;
            _inAction = inAction;
            _actionU = actionU;
            _hitU = hitU;
            _hitIntensity = hitIntensity;
            _multiStrikeSnap = multiStrikeSnap;
            _stunAmt = stunAmt;
            _burnAmt = burnAmt;
            _rageAmt = rageAmt;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (_sprite == null || _sprite.texture == null) return;

            Rect r = GetPixelAdjustedRect();
            if (r.width < 1f || r.height < 1f) return;

            // Map [UMin..UMax, VMin..VMax] inside the sprite's textureRect
            Rect tr = _sprite.textureRect;
            float invTexW = 1f / Mathf.Max(1f, _sprite.texture.width);
            float invTexH = 1f / Mathf.Max(1f, _sprite.texture.height);
            float spU0 = tr.x * invTexW;
            float spV0 = tr.y * invTexH;
            float spUW = tr.width * invTexW;
            float spVH = tr.height * invTexH;

            float uMin = Mathf.Clamp(_profile.UMin, 0f, 0.45f);
            float uMax = Mathf.Clamp(_profile.UMax > uMin + 0.05f ? _profile.UMax : 0.95f, uMin + 0.05f, 1f);
            float vMin = Mathf.Clamp(_profile.VMin, 0f, 0.45f);
            float vMax = Mathf.Clamp(_profile.VMax > vMin + 0.05f ? _profile.VMax : 0.96f, vMin + 0.05f, 1f);

            // Tight pixel span inside RectTransform so the visible character matches exact height & foot anchor!
            float visW = Mathf.Max(1f, r.width * (uMax - uMin));
            float visH = Mathf.Max(1f, r.height * (vMax - vMin));
            float cx = r.xMin + r.width * 0.5f;
            float footY = r.yMin + r.height * vMin;
            float facingSign = _wantFacingRight ? 1f : -1f;
            Color32 col32 = color;

            // Precompute shared per-frame harmonic & action scalars once for all 441 vertices
            float t = _time;
            float ph = _phase;
            float freq = _profile.CycleFreq > 0.5f ? _profile.CycleFreq : 3.0f;
            float wt = t * freq + ph;

            // Action 4-beat normalized phase weights: windup (0..0.30), strike (0.30..0.48), hold (0.48..0.66), recover (0.66..1.0)
            float actWindup = 0f;
            float actStrike = 0f;
            float actSmear = 0f;
            if (_inAction && _actionU > 0f)
            {
                if (_actionU < 0.30f)
                {
                    actWindup = EaseInOutCubic(_actionU / 0.30f);
                }
                else if (_actionU < 0.48f)
                {
                    float k = EaseOutQuint((_actionU - 0.30f) / 0.18f);
                    actWindup = 1f - k;
                    actStrike = k;
                    actSmear = Mathf.Sin(k * Mathf.PI);
                }
                else if (_actionU < 0.66f)
                {
                    actStrike = 1f;
                }
                else
                {
                    float k = 1f - EaseInOutCubic((_actionU - 0.66f) / 0.34f);
                    actStrike = k;
                }
            }
            if (_multiStrikeSnap > 0.001f)
            {
                float ms = Mathf.Clamp01(_multiStrikeSnap);
                actStrike = Mathf.Max(actStrike, ms * 0.95f);
                actSmear = Mathf.Max(actSmear, ms * 0.85f);
            }

            // Hit recoil elastic envelope
            float hitK = 0f;
            float hitShiver = 0f;
            if (_hitU > 0f)
            {
                hitK = _hitU < 0.25f
                    ? EaseOutQuint(_hitU / 0.25f)
                    : Mathf.Pow(1f - (_hitU - 0.25f) / 0.75f, 1.35f);
                hitShiver = Mathf.Sin(_hitU * 48f) * 0.018f * (1f - _hitU) * _hitIntensity;
            }

            float breath2 = Mathf.Sin(wt) + 0.18f * Mathf.Sin(2f * wt - 0.45f);
            float breathLag = Mathf.Sin(wt - 0.65f);
            float wingLift = Mathf.Sin(wt - 0.48f);
            float stunSway = _stunAmt > 0.05f ? Mathf.Sin(t * 2.6f + ph) * _stunAmt : 0f;
            float burnJitter = _burnAmt > 0.05f ? Mathf.Sin(t * 42f + ph) * 0.010f * _burnAmt : 0f;
            float ragePulse = _rageAmt > 0.05f ? 0.028f * Mathf.Abs(Mathf.Sin(t * 6.8f)) * _rageAmt : 0f;

            int vIdx = 0;
            for (int iy = 0; iy <= GridRows; iy++)
            {
                float fy = (float)iy / GridRows; // 0 = exact foot sole, 1 = exact crown top
                float uvVRel = Mathf.Lerp(vMin, vMax, fy);
                float uvV = spV0 + uvVRel * spVH;

                for (int ix = 0; ix <= GridCols; ix++)
                {
                    float fx = (float)ix / GridCols;
                    float uvURel = Mathf.Lerp(uMin, uMax, fx);
                    float uvU = spU0 + uvURel * spUW;

                    // Raw sprite-space centered X in [-1..+1] (before horizontal flip)
                    float rawXNorm = (fx - 0.5f) * 2f;
                    // Post-flip local X in [-1..+1] where +1 is Unity +X (right on screen)
                    float screenXNorm = rawXNorm * _flipX;
                    // Anatomical facing space: +1 = FRONT (facing opponent), -1 = BACK (tail/cape/far-back)
                    float bx = screenXNorm * facingSign;
                    float by = fy;

                    // Deform (bx, by) cleanly in anatomical space!
                    EvaluateAnatomicalVertex(
                        _profile.Archetype,
                        _profile.Floating,
                        t, ph, wt, breath2, breathLag, wingLift,
                        actWindup, actStrike, actSmear, hitK, _hitIntensity, hitShiver,
                        stunSway, burnJitter, ragePulse,
                        ref bx, ref by);

                    // Convert deformed anatomical (bx, by) back to RectTransform local pixels
                    float finalScreenX = bx * facingSign;
                    float px = cx + finalScreenX * (visW * 0.5f);
                    float py = footY + by * visH;

                    var vert = UIVertex.simpleVert;
                    vert.position = new Vector3(px, py, 0f);
                    vert.uv0 = new Vector2(uvU, uvV);
                    vert.color = col32;
                    _vertCache[vIdx++] = vert;
                }
            }

            for (int i = 0; i < VertCount; i++)
            {
                vh.AddVert(_vertCache[i]);
            }

            int stride = GridCols + 1;
            for (int iy = 0; iy < GridRows; iy++)
            {
                int row0 = iy * stride;
                int row1 = (iy + 1) * stride;
                for (int ix = 0; ix < GridCols; ix++)
                {
                    int a = row0 + ix;
                    int b = a + 1;
                    int c = row1 + ix;
                    int d = c + 1;
                    // Preserve front-facing triangle winding even when flipped horizontally
                    if (_flipX >= 0f)
                    {
                        vh.AddTriangle(a, c, d);
                        vh.AddTriangle(a, d, b);
                    }
                    else
                    {
                        vh.AddTriangle(a, d, c);
                        vh.AddTriangle(a, b, d);
                    }
                }
            }
        }

        /// <summary>
        /// 纯数学 60fps Live2D 解剖学多骨骼蒙皮求解器（供运行时与 Headless 单元测试/离线动态验收共享）：
        /// 输入归一化解剖坐标 bx∈[-1,+1] (+1朝向敌人, -1朝向身后), by∈[0,1] (0脚底, 1头顶)。
        /// </summary>
        public static void EvaluateAnatomicalVertex(
            LivingMotionArchetype arch,
            bool floating,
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
            // Grounded feet stay 100% locked onto courtyard floor (by < 0.08 -> weight 0)
            float groundLock = floating ? 1f : SmoothStep(0.05f, 0.22f, by);

            // Rigid head protection mask so wings/capes/tails NEVER distort the character's eyes or face!
            float headShield = 1f - EllipticalBell(bx, by, 0.04f, 0.72f, 0.42f, 0.28f);

            switch (arch)
            {
                case LivingMotionArchetype.WingedHover:
                {
                    // ── 1. 业界顶级双谐波拟真扇翅（近翼 + 远翼相位差 + 羽尖空气动力学弯曲滞后 + 面部刚体零畸变 + 脚底稳固不垂地！）──
                    float wLeft = SmoothStep(-0.20f, -0.44f, bx) * SmoothStep(0.18f, 0.34f, by) * SmoothStep(0.99f, 0.88f, by) * headShield;
                    float wRight = SmoothStep(0.20f, 0.44f, bx) * SmoothStep(0.18f, 0.34f, by) * SmoothStep(0.99f, 0.88f, by) * headShield;

                    if (wLeft > 0.001f)
                    {
                        float distL = Mathf.Clamp01((-bx - 0.20f) / 0.80f);
                        float strokeL = DoubleHarmonicFlap(wt - distL * 0.56f);
                        float degL = (strokeL * 22f - 4f) - actWindup * 24f + actStrike * 28f - hitK * 22f;
                        RotateAround(ref bx, ref by, -0.22f, 0.56f, degL * wLeft);
                        by += Mathf.Sin(wt - distL * 0.75f) * 0.024f * distL * wLeft;
                        bx += (1f - Mathf.Cos(degL * Mathf.Deg2Rad * 0.55f)) * 0.11f * distL * wLeft;
                    }
                    if (wRight > 0.001f)
                    {
                        float distR = Mathf.Clamp01((bx - 0.20f) / 0.80f);
                        float strokeR = DoubleHarmonicFlap(wt - 0.24f - distR * 0.56f);
                        float degR = -(strokeR * 20f - 4f) + actWindup * 22f - actStrike * 26f + hitK * 20f;
                        RotateAround(ref bx, ref by, 0.22f, 0.56f, degR * wRight);
                        by += Mathf.Sin(wt - 0.24f - distR * 0.75f) * 0.022f * distR * wRight;
                        bx -= (1f - Mathf.Cos(degR * Mathf.Deg2Rad * 0.55f)) * 0.11f * distR * wRight;
                    }

                    // 2. Tail plume drag wave (grounded legs stay locked)
                    float wTail = SmoothStep(-0.22f, -0.62f, bx) * Bell(by, 0.14f, 0.42f);
                    if (wTail > 0.001f)
                    {
                        float tailAng = Mathf.Sin(wt * 0.72f - 0.90f) * 12f;
                        RotateAround(ref bx, ref by, -0.22f, 0.28f, tailAng * wTail);
                    }

                    // 3. Chest breath + aerodynamic lift (airborne flyers hover freely; perched dragons/cranes keep feet planted!)
                    float chest = Bell(by, 0.24f, 0.64f) * (1f - wLeft) * (1f - wRight);
                    bx *= 1f + breath2 * 0.020f * chest;
                    float hoverLift = floating ? (0.042f + wingLift * 0.038f) : (breath2 * 0.022f * groundLock);
                    float bodyPitch = wingLift * (floating ? 3.2f : 2.2f) * (floating ? 1f : groundLock);
                    RotateAround(ref bx, ref by, 0f, floating ? 0.46f : 0.14f, bodyPitch);
                    by += hoverLift;

                    // Head counter-rotates against body hover so eyes stay locked onto opponent!
                    float wHead = EllipticalBell(bx, by, 0.04f, 0.72f, 0.36f, 0.26f);
                    if (wHead > 0.001f)
                    {
                        RotateAround(ref bx, ref by, 0.02f, 0.58f, -bodyPitch * 0.68f * wHead);
                    }
                    break;
                }

                case LivingMotionArchetype.SerpentDragon:
                {
                    // Celestial floating hover + continuous S-curve traveling wave along serpentine body & whiskers!
                    float wave = Mathf.Sin(wt - by * 4.2f - bx * 1.4f);
                    float waveY = Mathf.Cos(wt - bx * 3.2f);
                    float bodyMask = floating ? 1f : groundLock;
                    float tailBoost = 1f + SmoothStep(-0.10f, -0.75f, bx) * 0.65f;
                    bx += wave * 0.044f * bodyMask * tailBoost * (0.45f + 0.55f * headShield);
                    by += (floating ? 0.040f : 0f) + waveY * 0.034f * bodyMask;

                    // Head graceful nod
                    float wHead = EllipticalBell(bx, by, 0.14f, 0.72f, 0.38f, 0.28f);
                    if (wHead > 0.001f)
                    {
                        RotateAround(ref bx, ref by, 0.10f, 0.58f, breathLag * 4.2f * wHead);
                    }
                    break;
                }

                case LivingMotionArchetype.SlimeJiggle:
                {
                    // Volume-preserving 60fps elastic jelly bounce + independent top foliage/mushroom wobble!
                    float jiggle = Mathf.Sin(wt) + 0.22f * Mathf.Sin(2f * wt - 0.5f);
                    float sy = 1f + jiggle * 0.068f;
                    float sx = 1f / Mathf.Sqrt(Mathf.Max(0.7f, sy));
                    bx *= Mathf.Lerp(1f, sx, SmoothStep(0.02f, 0.35f, by));
                    by *= sy;

                    // Top leaves / mushrooms secondary follow-through wave (lagged -0.95 rad!)
                    float wTop = SmoothStep(0.62f, 0.86f, by);
                    if (wTop > 0.001f)
                    {
                        float sway = Mathf.Sin(wt - 0.95f) * 0.055f;
                        bx += sway * wTop * (by - 0.58f) * 2.2f;
                    }
                    break;
                }

                case LivingMotionArchetype.ToadThroat:
                {
                    // Grounded bullfrog haunches + organic breathing venom/vocal throat sac radial pulse!
                    float throatW = EllipticalBell(bx, by, 0.34f, 0.46f, 0.38f, 0.26f);
                    float sacPulse = 0.5f + 0.5f * Mathf.Sin(wt);
                    float sacPow = sacPulse * sacPulse; // realistic sharp inflate, relaxed exhale
                    if (throatW > 0.001f)
                    {
                        float dxT = bx - 0.20f;
                        float dyT = by - 0.48f;
                        bx += dxT * 0.16f * sacPow * throatW;
                        by += dyT * 0.14f * sacPow * throatW;
                    }
                    // Back mist / dorsal glands subtle rise & heavy breathing heave
                    float wMist = SmoothStep(-0.08f, -0.55f, bx) * SmoothStep(0.54f, 0.86f, by);
                    if (wMist > 0.001f)
                    {
                        bx += Mathf.Sin(wt * 1.4f - by * 4f) * 0.032f * wMist;
                        by += Mathf.Cos(wt * 1.4f - bx * 3f) * 0.024f * wMist;
                    }
                    by += breath2 * 0.022f * groundLock;
                    bx *= 1f - breath2 * 0.015f * groundLock;
                    break;
                }

                case LivingMotionArchetype.ScorpionTail:
                {
                    // Grounded carapace + menacing arching stinger-tail threat sway + front pincer pulse
                    float wTail = SmoothStep(-0.05f, -0.42f, bx) * SmoothStep(0.38f, 0.70f, by) * headShield;
                    if (wTail > 0.001f)
                    {
                        float tailAng = Mathf.Sin(wt) * 13f + actWindup * 20f - actStrike * 26f;
                        RotateAround(ref bx, ref by, -0.20f, 0.42f, tailAng * wTail);
                    }
                    float wPincer = SmoothStep(0.24f, 0.62f, bx) * Bell(by, 0.14f, 0.68f);
                    if (wPincer > 0.001f)
                    {
                        float pinAng = Mathf.Sin(wt * 1.35f - 0.5f) * 7.5f;
                        RotateAround(ref bx, ref by, 0.22f, 0.36f, pinAng * wPincer);
                    }
                    by += breath2 * 0.016f * groundLock;
                    break;
                }

                case LivingMotionArchetype.QuadrupedFoxDeer:
                {
                    // Grounded paws + lithe torso breath + continuous playful tail traveling wave + alert head nod
                    float wTail = SmoothStep(-0.20f, -0.54f, bx) * SmoothStep(0.14f, 0.44f, by) * headShield;
                    if (wTail > 0.001f)
                    {
                        float distT = Mathf.Clamp01((-bx - 0.20f) / 0.80f);
                        float tailAng = Mathf.Sin(wt * 1.45f - distT * 0.85f) * 16f;
                        RotateAround(ref bx, ref by, -0.26f, 0.34f, tailAng * wTail);
                    }
                    float chest = Bell(by, 0.20f, 0.62f);
                    bx *= 1f + breath2 * 0.020f * chest;
                    by += breath2 * 0.024f * groundLock;
                    float wHead = EllipticalBell(bx, by, 0.14f, 0.72f, 0.40f, 0.28f);
                    if (wHead > 0.001f)
                    {
                        RotateAround(ref bx, ref by, 0.08f, 0.58f, -breathLag * 4.2f * wHead);
                    }
                    break;
                }

                case LivingMotionArchetype.HeavyTitan:
                {
                    // Powerhouse slow deep breathing + broad chest expansion + heavy armored gauntlets sway
                    float chest = Bell(by, 0.24f, 0.72f);
                    bx *= 1f + breath2 * 0.032f * chest;
                    by += breath2 * 0.026f * groundLock;

                    float wFrontArm = SmoothStep(0.28f, 0.64f, bx) * Bell(by, 0.18f, 0.72f) * headShield;
                    float wBackArm = SmoothStep(-0.28f, -0.64f, bx) * Bell(by, 0.18f, 0.72f) * headShield;
                    if (wFrontArm > 0.001f) RotateAround(ref bx, ref by, 0.26f, 0.56f, breathLag * 6.0f * wFrontArm);
                    if (wBackArm > 0.001f) RotateAround(ref bx, ref by, -0.26f, 0.56f, -breathLag * 5.5f * wBackArm);

                    float wHead = EllipticalBell(bx, by, 0.02f, 0.76f, 0.34f, 0.24f);
                    if (wHead > 0.001f) RotateAround(ref bx, ref by, 0f, 0.66f, -breathLag * 3.0f * wHead);
                    break;
                }

                default: // HumanoidWarrior
                {
                    // Grounded boots + biological torso breath + flowing cape/flag/hair wind wave + front weapon ready sway + head nod!
                    float chest = Bell(by, 0.20f, 0.62f);
                    bx *= 1f + breath2 * 0.022f * chest;
                    by += (floating ? (0.042f + Mathf.Sin(wt * 0.9f) * 0.036f) : 0f) + breath2 * 0.024f * groundLock;

                    // Cape / crimson battle flag / twin hair / silk ribbons traveling wind wave behind back
                    float wCloth = SmoothStep(-0.18f, -0.54f, bx) * SmoothStep(0.14f, 0.42f, by) * headShield;
                    if (wCloth > 0.001f)
                    {
                        float distC = Mathf.Clamp01((-bx - 0.18f) / 0.82f);
                        float windWave = Mathf.Sin(t * 4.8f + phase - distC * 3.8f - (1f - by) * 1.6f);
                        bx += windWave * 0.042f * distC * wCloth;
                        by += Mathf.Cos(t * 4.8f + phase - distC * 3.2f) * 0.026f * distC * wCloth;
                    }

                    // Front weapon / bow / staff / sword poised breathing sway
                    float wWeapon = SmoothStep(0.24f, 0.60f, bx) * Bell(by, 0.16f, 0.84f) * headShield;
                    if (wWeapon > 0.001f)
                    {
                        float weapAng = breathLag * 5.2f - actWindup * 18f + actStrike * 26f;
                        RotateAround(ref bx, ref by, 0.20f, 0.46f, weapAng * wWeapon);
                    }

                    // Confident secondary head counter-nod around neck pivot
                    float wHead = EllipticalBell(bx, by, 0.04f, 0.72f, 0.38f, 0.26f);
                    if (wHead > 0.001f)
                    {
                        RotateAround(ref bx, ref by, 0.02f, 0.58f, -breathLag * 3.8f * wHead);
                    }
                    break;
                }
            }

            // ── Universal Status Physical Feedback (Stun daze sway, Burn heat shiver, Rage swell) ──
            if (Mathf.Abs(stunSway) > 0.001f && actWindup <= 0.01f && actStrike <= 0.01f)
            {
                RotateAround(ref bx, ref by, 0f, 0.10f, stunSway * 8.5f * groundLock);
                by -= 0.022f * Mathf.Abs(stunSway) * groundLock;
            }
            if (Mathf.Abs(burnJitter) > 0.0001f)
            {
                bx += burnJitter * groundLock;
            }
            if (ragePulse > 0.0001f)
            {
                bx *= 1f + ragePulse * groundLock;
                by *= 1f + ragePulse * 0.8f;
            }

            // ── Universal 60fps 4-Beat Skeletal Attack Deformation (Windup Coil -> Explosive Forward Whip + Velocity Smear!) ──
            if (actWindup > 0.001f)
            {
                // Coil back & squash slightly with feet braced
                float k = actWindup;
                RotateAround(ref bx, ref by, 0f, 0.08f, 11f * k * groundLock);
                bx -= 0.08f * k * groundLock;
                bx *= 1f + 0.055f * k * groundLock;
                by *= 1f - 0.055f * k;
            }
            if (actStrike > 0.001f)
            {
                // Explosive forward lean, whip stretch, and forward-tip motion smear!
                float k = actStrike;
                RotateAround(ref bx, ref by, 0f, 0.08f, -13f * k * groundLock);
                bx += 0.12f * k * groundLock;
                // Dynamic directional smear on upper/front strike leading edge
                float smearLead = SmoothStep(-0.10f, 0.85f, bx) * SmoothStep(0.18f, 0.78f, by);
                bx += actSmear * 0.16f * smearLead;
                bx *= 1f + 0.06f * k * groundLock;
                by *= 1f - 0.035f * k;
            }

            // ── Universal 60fps Hit Recoil (Sharp knockback whip + vertical stretch + micro-shiver) ──
            if (hitK > 0.001f)
            {
                float hk = hitK * Mathf.Clamp(hitIntensity, 0.5f, 1.45f);
                RotateAround(ref bx, ref by, 0f, 0.06f, 16f * hk * groundLock);
                bx += (-0.16f * hk + hitShiver) * groundLock;
                bx *= 1f - 0.11f * Mathf.Min(1f, hk) * groundLock;
                by *= 1f + 0.11f * Mathf.Min(1f, hk);
            }
        }

        private static float DoubleHarmonicFlap(float rad)
            => Mathf.Sin(rad) + 0.18f * Mathf.Sin(2f * rad - 0.55f);

        private static void RotateAround(ref float x, ref float y, float px, float py, float deg)
        {
            if (Mathf.Abs(deg) < 0.001f) return;
            float r = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(r);
            float s = Mathf.Sin(r);
            float dx = x - px;
            float dy = y - py;
            x = px + dx * c - dy * s;
            y = py + dx * s + dy * c;
        }

        private static float SmoothStep(float e0, float e1, float x)
        {
            float d = e1 - e0;
            if (Mathf.Abs(d) < 1e-5f) return x >= e1 ? 1f : 0f;
            float t = Mathf.Clamp01((x - e0) / d);
            return t * t * (3f - 2f * t);
        }

        private static float Bell(float v, float lo, float hi)
        {
            float mid = (lo + hi) * 0.5f;
            float half = Mathf.Max(0.05f, (hi - lo) * 0.5f);
            float d = Mathf.Clamp01(Mathf.Abs(v - mid) / half);
            float inv = 1f - d;
            return inv * inv * (3f - 2f * inv);
        }

        private static float EllipticalBell(float x, float y, float cx, float cy, float rx, float ry)
        {
            float nx = (x - cx) / Mathf.Max(0.05f, rx);
            float ny = (y - cy) / Mathf.Max(0.05f, ry);
            float d = Mathf.Clamp01(Mathf.Sqrt(nx * nx + ny * ny));
            float inv = 1f - d;
            return inv * inv * (3f - 2f * inv);
        }

        private static float EaseOutQuint(float t)
        {
            t = Mathf.Clamp01(t);
            return 1f - Mathf.Pow(1f - t, 5f);
        }

        private static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
        }
    }
}
