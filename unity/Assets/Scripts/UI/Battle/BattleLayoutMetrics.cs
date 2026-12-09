using System;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI.Battle
{
    /// <summary>
    /// 1:1 复刻 src/scenes/battle/BattleLayout.ts + src/balance/ui.ts + src/balance/enemyDisplay.ts
    /// + src/scenes/battle/comboRhythm.ts。
    /// 所有坐标先按原版 750 设计宽精确算出，再通过 ToUnityPos / SetTopLeftCenter 统一乘以 S = actualW / 750 映射至 Unity Canvas。
    /// </summary>
    public sealed class BattleLayoutMetrics
    {
        public const float LogicW = 750f;
        public float LogicH { get; private set; }
        public float Scale { get; private set; } // 1080 / 750 = 1.44f

        // ── Style A v4 全宽协调大格局常量（满屏 732px 棋盘与宠物栏 + 对称顶栏 + 70%大地坪超大灵宠战区） ──
        public const float BoardMarginX = 21f;
        public const float BoardCellSize = 118f;
        public const int BoardCols = 6;
        public const int BoardRows = 5;
        public const float BoardBottomOffset = 12f;
        public const float BoardFramePad = 12f;
        public const float DragBarHeight = 16f;
        public const float DragBarInset = 44f;
        public const float DragClockSize = 32f;
        public const float PetBoardGap = 12f;
        public const float PetBarPanelW = 734f;
        public const float PetBarPanelPadX = 12f;
        public const float PetBarPanelPadY = 6f;
        public const float PetFrameScale = 1.05f;
        public const float PetStarRowH = 22f;
        public const float PetFrameStarGap = 3f;
        public const float HeroBarPanelOverlap = 2f;
        public const float HeroHpBarWidth = 720f;
        public const float HeroHpBarHeight = 44f;
        public const float ShieldBadgeSize = 56f;
        public const float EnemyHpBarWidth = 626f;
        public const float EnemyHpBarHeight = 46f;
        public const float EnemyNamePlaqueH = 34f;
        public const float EnemyNameGap = 2f;
        public const float EnemySideHudInset = 44f;
        public const float EnemyAttackCdBadgeSize = 86f;
        public const float StageBannerW = 532f;
        public const float StageBannerH = 52f;
        public const float StageBannerMinW = 280f;
        public const float StageBannerPadX = 32f;
        public const float StageTurnPillH = 30f;
        public const float StageTurnPillGap = 0f;
        public const float StageTurnPillPadX = 10f;
        public const float StageTurnStarSize = 15f;
        public const float SkillSwipeThreshold = 40f;
        public const float SwapHysteresisFrac = 0.16f;

        // ── 原版 UI.anim 节拍常量（秒，1:1 对齐 src/balance/ui.ts） ──
        public const float AnimOrbClear = 0.28f;
        public const float AnimOrbFall = 0.30f;
        public const float AnimOrbSwapLogicLock = 1f / 60f;
        public const float AnimOrbSwapVisual = 3.5f / 60f;
        public const float AnimComboPop = 0.24f;
        public const float AnimPetDash = 0.34f;
        public const float AnimPetReturn = 0.34f;
        public const float AnimProjectile = 0.42f;
        public const float AnimBladeImpact = 0.28f;
        public const float AnimEnemyProjectile = 0.48f;
        public const float AnimEnemyProjectileHeavy = 0.56f;
        public const float AnimEnemyHitFlash = 0.22f;
        public const float AnimEnemyWhiteFlash = 0.10f;
        public const float AnimEnemyDeath = 0.45f;
        public const float AnimHpTween = 0.18f;
        public const float AnimHpWhiteDelay = 0.30f;
        public const float AnimHpWhiteTween = 0.30f;
        public const float AnimDamageFloat = 0.60f;
        public const float AnimSkillBanner = 0.90f;
        public const float AnimSkillBuffHold = 0.65f;
        public const float AnimChargeWarn = 0.45f;
        public const float AnimWaveEnter = 0.35f;
        public const float AnimAttackGap = 0.28f;
        public const float AnimPetAttackStagger = 0.19f;
        public const float AnimTurnTotalLeadIn = 0.16f;
        public const float AnimEnemyTurnLeadIn = 0.30f;
        public const float AnimEnemyAttackTelegraph = 0.72f;
        public const float AnimDefeatHitHold = 1.20f;
        public const float AnimVictoryFloatHold = 1.40f;
        public const float AnimVictoryTotalHold = 2.60f;
        public const float AnimVictoryReactionHold = 0.55f;

        // ── 计算后的布局坐标（全为 750 逻辑坐标，原点左上，Y 向下） ──
        public float BoardX;
        public float BoardY;
        public float BoardW => BoardCols * BoardCellSize;
        public float BoardH => BoardRows * BoardCellSize;

        public float PetBarY;
        public float PetBarPanelY;
        public float PetBarPanelWVal;
        public float PetBarPanelH;
        public float PetSize;

        public float HeroBarY;
        public float HeroHpBarWidthVal;
        public float HeroHpBarHeightVal;
        public float TeamStatusIconY;
        public float StatusAnnounceX;
        public float StatusAnnounceY;
        public float HeroAnnounceX;
        public float HeroAnnounceY;

        public float HeaderY;
        public float ArenaBottom;
        public float EnemyAreaTop;
        public float EnemyAreaBottom;
        public float SpriteZoneTop;
        public float SpriteZoneBottom;
        public float EnemyCenterX;
        public float EnemyCenterY;
        public float EnemyHpCenterX;
        public float EnemyTagX;
        public float EnemyTagY;
        public float EnemyCdX;
        public float EnemyCdY;
        public float EnemyNameY;
        public float EnemyHpBarY;
        public float EnemyHpBarWidthVal;
        public float EnemyHpBarHeightVal;
        public float EnemyStatusIconX;
        public float EnemyStatusIconY;

        public static float ComputePetBarPetSize(int count = 5, float logicH = 1500f)
        {
            float panelW = Mathf.Min(PetBarPanelW, LogicW - 16f);
            float innerW = panelW - PetBarPanelPadX * 2f;
            float gap = 12f;
            float raw = Mathf.Floor((innerW - gap * (count - 1)) / Mathf.Max(1, count));
            float maxSz = logicH >= 1500f ? 124f : 116f;
            return Mathf.Clamp(raw, 88f, maxSz);
        }

        public static BattleLayoutMetrics Compute(float actualW, float actualH, float topSafeDesign)
        {
            float scale = Mathf.Max(0.1f, actualW / LogicW);
            float h = actualH / scale;
            float topSafe750 = topSafeDesign / scale;
            float safeHeaderCenterY = 36f + topSafe750;

            var m = new BattleLayoutMetrics
            {
                LogicH = h,
                Scale = scale,
                HeaderY = safeHeaderCenterY,
            };

            // ── 下半满屏操作核心区：全宽 732px 棋盘 + 全宽 732px 宠物技能栏 + 全宽 716px 英雄血条 ──
            float boardH = BoardRows * BoardCellSize;
            float boardW = BoardCols * BoardCellSize;
            float bottomOff = h >= 1500f ? 22f : BoardBottomOffset;
            m.BoardX = (LogicW - boardW) * 0.5f;
            m.BoardY = h - boardH - bottomOff;

            float boardFrameTop = m.BoardY - BoardFramePad;
            m.PetSize = ComputePetBarPetSize(5, h);
            float frameH = m.PetSize * PetFrameScale;
            m.PetBarPanelH = frameH + PetFrameStarGap + PetStarRowH + PetBarPanelPadY * 2f;
            m.PetBarPanelWVal = Mathf.Min(PetBarPanelW, LogicW - 16f);
            float petGap = h >= 1500f ? 14f : 10f;
            m.PetBarPanelY = boardFrameTop - petGap - m.PetBarPanelH * 0.5f;
            // 相框垂直居上对齐面板顶内距，底部完整留给清晰星级行
            m.PetBarY = (m.PetBarPanelY - m.PetBarPanelH * 0.5f) + PetBarPanelPadY + frameH * 0.5f;

            float panelTop = m.PetBarPanelY - m.PetBarPanelH * 0.5f;
            m.HeroHpBarWidthVal = HeroHpBarWidth;
            m.HeroHpBarHeightVal = HeroHpBarHeight;
            m.HeroBarY = panelTop - HeroHpBarHeight + HeroBarPanelOverlap;

            m.ArenaBottom = m.HeroBarY - 2f;
            m.TeamStatusIconY = m.HeroBarY - 16f;
            m.StatusAnnounceX = LogicW * 0.5f;
            m.StatusAnnounceY = m.ArenaBottom - 24f;

            float heroBarRight = (LogicW + HeroHpBarWidth) * 0.5f;
            m.HeroAnnounceX = Mathf.Min(LogicW - 108f, heroBarRight - 12f);
            m.HeroAnnounceY = m.HeroBarY - 20f;

            // ── 顶部对称精简双层：第1行统一顶栏(返回+居中关名+三星)，第2行居中加厚敌方血条(含名+倒计时) ──
            m.EnemyHpCenterX = LogicW * 0.5f;
            m.EnemyHpBarWidthVal = EnemyHpBarWidth;
            m.EnemyHpBarHeightVal = EnemyHpBarHeight;
            m.EnemyHpBarY = m.HeaderY + StageBannerH * 0.5f + 10f;
            m.EnemyNameY = m.EnemyHpBarY + EnemyHpBarHeight * 0.5f;

            // 倒计时整合在居中加厚敌方血条右端头（零悬空杂乱！）
            m.EnemyCdX = m.EnemyHpCenterX + EnemyHpBarWidth * 0.5f - 54f;
            m.EnemyCdY = m.EnemyHpBarY + EnemyHpBarHeight * 0.5f;

            m.EnemyAreaTop = m.EnemyHpBarY + EnemyHpBarHeight + 6f;
            m.EnemyAreaBottom = m.ArenaBottom - 8f;
            m.SpriteZoneTop = m.EnemyAreaTop;
            m.SpriteZoneBottom = m.EnemyAreaBottom;

            // 弱点 + 抵抗横排双胶囊紧挂敌方血条右下方、怪物正上方（与左侧状态区完全分离，≥22px 大字清晰直读）
            m.EnemyTagX = 602f;
            m.EnemyTagY = m.EnemyAreaTop + 20f;

            m.EnemyCenterX = 618f;
            m.EnemyCenterY = m.SpriteZoneTop + (m.SpriteZoneBottom - m.SpriteZoneTop) * 0.54f;

            m.EnemyStatusIconX = m.EnemyHpCenterX - EnemyHpBarWidth * 0.5f + 16f;
            m.EnemyStatusIconY = m.EnemyAreaTop + 14f;

            return m;
        }

        // ── 坐标转换辅助（750 左上原点 Y 向下 → Unity Canvas 左上锚点） ──
        public float Px(float v750) => v750 * Scale;
        public int FontPx(float size750) => Mathf.Max(14, Mathf.RoundToInt(size750 * Scale));
        public Vector2 Pos(float x750, float y750) => new Vector2(x750 * Scale, -y750 * Scale);

        public void SetCenter(RectTransform rt, float x750, float y750, float w750, float h750)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(x750 * Scale, -y750 * Scale);
            rt.sizeDelta = new Vector2(w750 * Scale, h750 * Scale);
        }

        public void SetBox(RectTransform rt, float x750, float y750, float w750, float h750)
        {
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x750 * Scale, -y750 * Scale);
            rt.sizeDelta = new Vector2(w750 * Scale, h750 * Scale);
        }

        /// <summary>安全区顶部逻辑坐标（750 坐标系，兼容 9:16 与刘海全面屏）。</summary>
        public float TopSafe750 => Mathf.Max(0f, HeaderY - 36f);

        /// <summary>
        /// 将任意战斗飘字 / 雕刻伤害数字 / 暴击克制徽章的中心点 (x750, y750) 严格夹紧在四边屏幕内（750 逻辑坐标系），
        /// 同步计入峰值弹窗缩放、最大水平震动/抖动幅度、上浮漂移距离与安全边留白；若超长数字峰值宽度超过屏幕可用宽，
        /// 自动按比例收敛 baseScale，确保任何帧任何像素永不越出四边屏幕。
        /// </summary>
        public static (Vector2 center750, float safeBaseScale) ClampFloatBounds750(
            float x750,
            float y750,
            float contentW750,
            float contentH750,
            float baseScale,
            float maxMotionScale,
            float maxRise750,
            float maxDrop750,
            float maxShakeX750,
            float topSafe750,
            float logicH,
            float marginX750 = 18f,
            float marginY750 = 18f)
        {
            var r = PetTower.Gameplay.Formulas.ClampBattleFloatBounds750(
                x750, y750, contentW750, contentH750, baseScale, maxMotionScale,
                maxRise750, maxDrop750, maxShakeX750, topSafe750, logicH, LogicW, marginX750, marginY750);
            return (new Vector2(r.x750, r.y750), r.safeBaseScale);
        }

        // ── 连击节奏公式（1:1 对齐 src/scenes/battle/comboRhythm.ts） ──
        public static float ComboBeat(int comboNum)
        {
            int n = Mathf.Max(1, comboNum);
            return Mathf.Min(48f / 60f, (26f + (n - 1) * 2.8f) / 60f);
        }

        public static float ComboMilestoneHold(int comboNum)
        {
            if (!IsComboMilestone(comboNum)) return 0f;
            int tier = GetComboTier(comboNum);
            return (12f + tier * 6f) / 60f;
        }

        public static string ComboShakeKind(int comboNum)
        {
            if (comboNum >= 9) return "heavy";
            if (comboNum >= 5) return "medium";
            if (comboNum >= 3) return "light";
            return null;
        }

        public static int GetComboTier(int combo)
        {
            if (combo >= 18) return 6;
            if (combo >= 15) return 5;
            if (combo >= 12) return 4;
            if (combo >= 9) return 3;
            if (combo >= 6) return 2;
            if (combo >= 3) return 1;
            return 0;
        }

        public static bool IsComboMilestone(int combo)
        {
            return combo == 3 || combo == 6 || combo == 9 || combo == 12 || combo == 15 || combo == 18;
        }

        // ── 敌人立绘分级尺寸（1:1 对齐 src/balance/enemyDisplay.ts） ──
        public static string EnemyTierOf(EnemyDef def) => string.IsNullOrEmpty(def?.DisplayTier) ? "mob" : def.DisplayTier;

        public static float EnemyTargetHeight(string tier)
        {
            switch (tier)
            {
                case "boss": return 480f;
                case "miniBoss": return 460f;
                case "elite": return 440f;
                default: return 420f;
            }
        }

        public static float EnemyMaxWidth(string tier)
        {
            switch (tier)
            {
                case "boss":
                case "miniBoss": return 740f;
                case "elite": return 730f;
                default: return 720f;
            }
        }

        public static string FormatEnemyBattleName(EnemyDef def)
        {
            if (def == null) return "";
            string tier = EnemyTierOf(def);
            string tag = tier == "boss" ? "首领" : (tier == "miniBoss" ? "守关" : (tier == "elite" ? "精英" : "杂兵"));
            string el = BalanceDatabase.ElementName(def.Element);
            return tier == "mob" ? $"{tag} · {def.Name}" : $"{tag} · {def.Name} · {el}";
        }

        // ── 五行特效发光色（1:1 对齐 src/balance/ui.ts → FX_ELEMENT_COLOR / UI.damageFloat） ──
        public static Color FxElementColor(string element)
        {
            switch (element)
            {
                case "metal": return UiTheme.Hex(0xFFD65A);
                case "wood": return UiTheme.Hex(0x52E07A);
                case "water": return UiTheme.Hex(0x4FC3FF);
                case "fire": return UiTheme.Hex(0xFF5A36);
                case "earth": return UiTheme.Hex(0xE89B4C);
                case "heart": return UiTheme.Hex(0xFF6EA8);
                case "poison": return UiTheme.Hex(0xC864FF);
                default: return Color.white;
            }
        }

        public static readonly Color FxEnemyHostile = UiTheme.Hex(0xFF2E54);

        public static (Color fill, Color stroke) DamageFloatColorForElement(string element)
        {
            switch (element)
            {
                case "metal": return (UiTheme.Hex(0xFFE866), UiTheme.Hex(0x5A3600));
                case "wood": return (UiTheme.Hex(0x6EEB83), UiTheme.Hex(0x164A22));
                case "water": return (UiTheme.Hex(0x6BD5FF), UiTheme.Hex(0x103A68));
                case "fire": return (UiTheme.Hex(0xFF7B54), UiTheme.Hex(0x5E1608));
                case "earth": return (UiTheme.Hex(0xF0B26A), UiTheme.Hex(0x4D2A0C));
                case "poison": return (UiTheme.Hex(0xD685FF), UiTheme.Hex(0x360C54));
                default: return (UiTheme.Hex(0xFFFFFF), UiTheme.Hex(0x281B0E));
            }
        }
    }

    /// <summary>缓动曲线库（1:1 对齐 src/core/TweenManager.ts + BattleFx.ts）。</summary>
    public static class BattleEasings
    {
        public static float OutQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t * (2f - t);
        }

        public static float InQuad(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t;
        }

        public static float OutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        public static float InCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * t;
        }

        public static float OutBack(float t)
        {
            t = Mathf.Clamp01(t);
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }

        public static float OutBounce(float t)
        {
            t = Mathf.Clamp01(t);
            const float n1 = 7.5625f;
            const float d1 = 2.75f;
            if (t < 1f / d1) return n1 * t * t;
            if (t < 2f / d1) { t -= 1.5f / d1; return n1 * t * t + 0.75f; }
            if (t < 2.5f / d1) { t -= 2.25f / d1; return n1 * t * t + 0.9375f; }
            t -= 2.625f / d1;
            return n1 * t * t + 0.984375f;
        }

        public static float Snap(float t)
        {
            t = Mathf.Clamp01(t);
            float u = 1f - t;
            return 1f - u * u * u * u;
        }

        /// <summary>属性刃飞行节奏：出手快离开宠物、中段匀速、末段加速砸入。</summary>
        public static float BladeFlight(float t)
        {
            t = Mathf.Clamp01(t);
            if (t < 0.22f)
            {
                float p = t / 0.22f;
                return 0.36f * (p * (2f - p));
            }
            if (t < 0.66f)
            {
                return 0.36f + 0.34f * ((t - 0.22f) / 0.44f);
            }
            float q = (t - 0.66f) / 0.34f;
            return 0.70f + 0.30f * (q * q);
        }
    }

    /// <summary>战斗特效共用材质与程序化渐隐贴图缓存。</summary>
    public static class BattleMaterials
    {
        private static Material _additiveMat;
        private static Shader _flashShader;
        private static Shader _spriteBendShader;
        private static Shader _fxUberShader;
        private static Shader _volumetricShieldShader;
        private static readonly Dictionary<string, Sprite> GradientCache = new Dictionary<string, Sprite>();
        private static Sprite _ringSprite;
        private static Sprite _whiteSquareSprite;

        public static Material Additive
        {
            get
            {
                if (_additiveMat == null)
                {
                    var sh = Resources.Load<Shader>("Shaders/PetTowerUiAdditive")
                        ?? Shader.Find("PetTower/UI/Additive");
                    if (sh != null)
                    {
                        _additiveMat = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                    }
                }
                return _additiveMat;
            }
        }

        public static Material CreateFlashMaterialInstance()
        {
            if (_flashShader == null)
            {
                _flashShader = Resources.Load<Shader>("Shaders/PetTowerUiFlash")
                    ?? Shader.Find("PetTower/UI/Flash");
            }
            if (_flashShader == null) return null;
            return new Material(_flashShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public static Material CreateSpriteBendMaterialInstance()
        {
            if (_spriteBendShader == null)
            {
                _spriteBendShader = Resources.Load<Shader>("Shaders/PetTowerSpriteBend")
                    ?? Shader.Find("PetTower/SpriteBend");
            }
            if (_spriteBendShader == null) return null;
            return new Material(_spriteBendShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public static Material CreateFxUberMaterialInstance()
        {
            if (_fxUberShader == null)
            {
                _fxUberShader = Resources.Load<Shader>("Shaders/PetTowerFxUber")
                    ?? Shader.Find("PetTower/FxUber");
            }
            if (_fxUberShader == null) return null;
            return new Material(_fxUberShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        public static Material CreateVolumetricShieldMaterialInstance()
        {
            if (_volumetricShieldShader == null)
            {
                _volumetricShieldShader = Resources.Load<Shader>("Shaders/PetTowerVolumetricShield")
                    ?? Shader.Find("PetTower/VolumetricShield");
            }
            if (_volumetricShieldShader == null) return null;
            return new Material(_volumetricShieldShader) { hideFlags = HideFlags.HideAndDontSave };
        }

        /// <summary>16×16 纯白满 UV 贴图，供全解析球面菲涅尔护盾 Shader 零外部贴图驱动。</summary>
        public static Sprite WhiteSquareSprite()
        {
            if (_whiteSquareSprite != null) return _whiteSquareSprite;
            var tex = new Texture2D(16, 16, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[16 * 16];
            var w = new Color32(255, 255, 255, 255);
            for (int i = 0; i < px.Length; i++) px[i] = w;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _whiteSquareSprite = Sprite.Create(tex, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f), 100f);
            _whiteSquareSprite.hideFlags = HideFlags.HideAndDontSave;
            return _whiteSquareSprite;
        }

        /// <summary>
        /// 首页空闲期分帧预热 4 枚自定义战斗 Shader 与常用程序化贴图（消除首次点「开始战斗」时 WebGL GLSL 同步编译 300~700ms 冻结）。
        /// </summary>
        public static System.Collections.IEnumerator PrewarmAllRoutine(Transform hiddenHost)
        {
            _ = VerticalFadeSprite(UiTheme.Hex(0x0B161C), 0.58f, 0f);
            yield return null;
            _ = ThinRingSprite();
            yield return null;

            var mats = new List<Material>(5);
            var add = Additive;
            if (add != null) mats.Add(add);
            yield return null;
            var bend = CreateSpriteBendMaterialInstance();
            if (bend != null) mats.Add(bend);
            yield return null;
            var flash = CreateFlashMaterialInstance();
            if (flash != null) mats.Add(flash);
            yield return null;
            var uber = CreateFxUberMaterialInstance();
            if (uber != null) mats.Add(uber);
            yield return null;
            var shield = CreateVolumetricShieldMaterialInstance();
            if (shield != null) mats.Add(shield);
            yield return null;

            // 在屏幕内渲染 1 帧 1×1 透明微粒强制 WebGL 驱动提前完成 GLSL glCompileShader + glLinkProgram
            if (hiddenHost != null && mats.Count > 0)
            {
                var holder = new GameObject("_ShaderWarmup", typeof(RectTransform));
                holder.transform.SetParent(hiddenHost, false);
                for (int i = 0; i < mats.Count; i++)
                {
                    var go = new GameObject($"W{i}", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                    go.transform.SetParent(holder.transform, false);
                    var rt = (RectTransform)go.transform;
                    rt.sizeDelta = new Vector2(2f, 2f);
                    var img = go.GetComponent<UnityEngine.UI.Image>();
                    img.sprite = UiSprites.TransparentSprite;
                    img.color = new Color(1f, 1f, 1f, 0.004f);
                    img.material = mats[i];
                    img.raycastTarget = false;
                }
                yield return null;
                yield return null;
                UnityEngine.Object.Destroy(holder);
            }
            // 释放临时预热材质实例（Additive 为全局共享单例不销毁）
            for (int i = 0; i < mats.Count; i++)
            {
                if (mats[i] != null && mats[i] != _additiveMat)
                {
                    UnityEngine.Object.Destroy(mats[i]);
                }
            }
        }

        /// <summary>生成平滑竖向渐隐贴图（fromTopAlpha 在顶部，toBottomAlpha 在底部）。</summary>
        public static Sprite VerticalFadeSprite(Color rgb, float fromTopAlpha, float toBottomAlpha)
        {
            Color32 c32 = rgb;
            string key = $"vf_{c32.r:X2}{c32.g:X2}{c32.b:X2}_{fromTopAlpha:F2}_{toBottomAlpha:F2}";
            if (GradientCache.TryGetValue(key, out var cached) && cached != null) return cached;

            const int h = 64;
            var tex = new Texture2D(2, h, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var px = new Color32[2 * h];
            for (int y = 0; y < h; y++)
            {
                float fromTop = 1f - (float)y / (h - 1);
                byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(Mathf.Lerp(fromTopAlpha, toBottomAlpha, fromTop)) * 255f);
                var col = new Color32(c32.r, c32.g, c32.b, a);
                px[y * 2] = col;
                px[y * 2 + 1] = col;
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, 2, h), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            GradientCache[key] = sp;
            return sp;
        }

        /// <summary>抗锯齿空心细圆环（冲击波 / 枪口环 / 治疗光环用，四象限对称 + Color32 极速生成）。</summary>
        public static Sprite ThinRingSprite()
        {
            if (_ringSprite != null) return _ringSprite;
            const int size = 96;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = size * 0.5f;
            float rOuter = half - 2.5f;
            const float thickness = 3.4f;
            var px = new Color32[size * size];
            int halfInt = size >> 1;
            for (int y = 0; y < halfInt; y++)
            {
                float dy = half - (y + 0.5f);
                float dy2 = dy * dy;
                int r0 = y * size;
                int r1 = (size - 1 - y) * size;
                for (int x = 0; x < halfInt; x++)
                {
                    float dx = half - (x + 0.5f);
                    float d = Mathf.Sqrt(dx * dx + dy2);
                    float ringDist = Mathf.Abs(d - (rOuter - thickness * 0.5f));
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(1f - ringDist / (thickness * 0.55f)) * 255f);
                    var c = new Color32(255, 255, 255, a);
                    int mx = size - 1 - x;
                    px[r0 + x] = c;
                    px[r0 + mx] = c;
                    px[r1 + x] = c;
                    px[r1 + mx] = c;
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _ringSprite.hideFlags = HideFlags.HideAndDontSave;
            return _ringSprite;
        }
    }
}
