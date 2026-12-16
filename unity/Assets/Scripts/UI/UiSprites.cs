using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace PetTower.UI
{
    /// <summary>
    /// 抗锯齿 SDF 程序化九宫格 / 胶囊 / 圆形 / 柔光晕 / 锁标 Sprite 工厂：
    /// 彻底消除 Unity Image 裸直角方块感，1:1 复刻原版 PixiJS 国风宣纸金边与胶囊卡片质感。
    /// </summary>
    public static class UiSprites
    {
        private static readonly Dictionary<string, Sprite> Cache = new Dictionary<string, Sprite>();
        private static Sprite _transparentSprite;
        private static Sprite _softHalo;
        private static Sprite _lockIcon;
        private static Sprite _plusBadge;
        private static Sprite _avatarRing;

        /// <summary>
        /// 1×1 全透明 RGBA(0,0,0,0) 占位 Sprite：用于所有异步 CDN Image 在贴图未到达前占位。
        /// 无论外部代码是否紧接着设置 img.color = Color.white 或播放变色动画，乘以透明像素恒为不可见，
        /// 从数学上彻底杜绝 Unity uGUI sprite==null 渲染成刺眼纯白方块/白屏闪烁的缺陷。
        /// </summary>
        public static Sprite TransparentSprite
        {
            get
            {
                if (_transparentSprite != null) return _transparentSprite;
                var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Point,
                };
                tex.SetPixel(0, 0, Color.clear);
                tex.Apply(false, true);
                _transparentSprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 100f);
                _transparentSprite.hideFlags = HideFlags.HideAndDontSave;
                return _transparentSprite;
            }
        }

        /// <summary>生成抗锯齿圆角面板九宫格 Sprite（紧凑 9-slice + 四象限镜像 + Color32 零 float 分配，较旧 160x160 提速 ~25 倍）。</summary>
        public static Sprite RoundedPanel(
            Color fill,
            Color border,
            int radius = 24,
            float borderWidth = 3f,
            Color? innerBorder = null,
            float innerOffset = 5f)
        {
            string key = $"rp_{ColorKey(fill)}_{ColorKey(border)}_{radius}_{borderWidth:F1}_{(innerBorder.HasValue ? ColorKey(innerBorder.Value) : "n")}_{innerOffset:F1}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            // 9-slice 仅需覆盖四角圆弧与描边 + 2~4px 中心拉伸区，尺寸缩至 24..68px 像素等价且 CPU 耗时降低 ~25x！
            int effR = Mathf.Clamp(radius, 2, 30);
            int size = Mathf.Clamp(effR * 2 + 8, 24, 68);
            if ((size & 1) == 1) size++;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            float half = size * 0.5f;
            float r = Mathf.Min(effR, half - 2f);
            float innerW = half - r - 1f;
            var pixels = new Color32[size * size];
            int halfInt = size >> 1;
            bool hasBorder = borderWidth > 0.05f && border.a > 0.001f;
            bool hasInner = innerBorder.HasValue && innerBorder.Value.a > 0.001f;
            Color ibCol = hasInner ? innerBorder.Value : Color.clear;

            // 仅算左上 1/4 象限，对称镜像写入四象限（计算量再降 4x）
            for (int y = 0; y < halfInt; y++)
            {
                float dy = (half - (y + 0.5f)) - innerW;
                float qy = dy > 0f ? dy : 0f;
                float qy2 = qy * qy;
                int row0 = y * size;
                int row1 = (size - 1 - y) * size;
                for (int x = 0; x < halfInt; x++)
                {
                    float dx = (half - (x + 0.5f)) - innerW;
                    float qx = dx > 0f ? dx : 0f;
                    float dist = Mathf.Sqrt(qx * qx + qy2) + Mathf.Min(Mathf.Max(dx, dy), 0f) - r;

                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    Color32 c32;
                    if (outerAlpha <= 0.001f)
                    {
                        c32 = new Color32(0, 0, 0, 0);
                    }
                    else
                    {
                        Color c = fill;
                        if (hasBorder)
                        {
                            float innerEdge = Mathf.Clamp01(0.5f - (dist + borderWidth));
                            c = Color.Lerp(border, fill, innerEdge);
                        }
                        if (hasInner)
                        {
                            float ibDist = Mathf.Abs(dist + innerOffset);
                            float ibMask = Mathf.Clamp01(1.1f - ibDist);
                            c = Color.Lerp(c, ibCol, ibMask * ibCol.a);
                        }
                        c.a *= outerAlpha;
                        c32 = c;
                    }
                    int mx = size - 1 - x;
                    pixels[row0 + x] = c32;
                    pixels[row0 + mx] = c32;
                    pixels[row1 + x] = c32;
                    pixels[row1 + mx] = c32;
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int pad = Mathf.Min(halfInt - 1, Mathf.CeilToInt(r + 2));
            var sp = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(pad, pad, pad, pad));
            sp.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sp;
            return sp;
        }

        /// <summary>生成胶囊九宫格 Sprite（用于货币栏、底栏文字胶囊、New 徽标、气泡）。</summary>
        public static Sprite Pill(Color fill, Color border, float borderWidth = 2.6f, Color? innerBorder = null)
        {
            return RoundedPanel(fill, border, 28, borderWidth, innerBorder, 5.5f);
        }

        /// <summary>
        /// 纯白可染色无边框圆角九宫格（与 Image.color 组合渲染任意纯色/半透明圆角底板，
        /// 消除按颜色重复生成 CPU SDF 与 glTexImage2D 纹理上传，且多元素槽位可共享单张图集纹理合批）。
        /// </summary>
        public static Sprite WhiteRounded(int radius = 24)
        {
            return RoundedPanel(Color.white, Color.clear, radius, 0f);
        }

        /// <summary>纯白可染色无边框胶囊九宫格（配合 Image.color 着色，零重复纹理生成）。</summary>
        public static Sprite WhitePill()
        {
            return RoundedPanel(Color.white, Color.clear, 28, 0f);
        }

        /// <summary>纯白可染色实心圆（配合 Image.color 着色，零重复纹理生成）。</summary>
        public static Sprite WhiteCircle(int size = 64)
        {
            return Circle(Color.white, Color.clear, 0f, size);
        }

        /// <summary>
        /// 纯白可染色中空圆角边框九宫格（直通 Alpha 抗锯齿，配合 Image.color 着色；
        /// 五行就绪外圈光晕共用单张贴图，消除 5 次独立 CPU SDF 上传与材质切换）。
        /// </summary>
        public static Sprite WhiteRoundedBorder(int radius = 24, float borderWidth = 3f)
        {
            int effR = Mathf.Clamp(radius, 2, 30);
            float bw = Mathf.Max(0.5f, borderWidth);
            string key = $"wrb_{effR}_{bw:F1}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            int size = Mathf.Clamp(effR * 2 + 8, 24, 68);
            if ((size & 1) == 1) size++;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = size * 0.5f;
            float r = Mathf.Min(effR, half - 2f);
            float innerW = half - r - 1f;
            var pixels = new Color32[size * size];
            int halfInt = size >> 1;

            for (int y = 0; y < halfInt; y++)
            {
                float dy = (half - (y + 0.5f)) - innerW;
                float qy = dy > 0f ? dy : 0f;
                float qy2 = qy * qy;
                int row0 = y * size;
                int row1 = (size - 1 - y) * size;
                for (int x = 0; x < halfInt; x++)
                {
                    float dx = (half - (x + 0.5f)) - innerW;
                    float qx = dx > 0f ? dx : 0f;
                    float dist = Mathf.Sqrt(qx * qx + qy2) + Mathf.Min(Mathf.Max(dx, dy), 0f) - r;
                    float outerAlpha = Mathf.Clamp01(0.5f - dist);
                    float innerHole = Mathf.Clamp01(0.5f - (dist + bw));
                    float a = outerAlpha * (1f - innerHole);
                    byte ab = a <= 0.001f ? (byte)0 : (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255);
                    var c32 = new Color32(255, 255, 255, ab);
                    int mx = size - 1 - x;
                    pixels[row0 + x] = c32;
                    pixels[row0 + mx] = c32;
                    pixels[row1 + x] = c32;
                    pixels[row1 + mx] = c32;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            int pad = Mathf.Min(halfInt - 1, Mathf.CeilToInt(r + 2));
            var sp = Sprite.Create(
                tex,
                new Rect(0, 0, size, size),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                new Vector4(pad, pad, pad, pad));
            sp.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sp;
            return sp;
        }

        /// <summary>生成抗锯齿实心圆/圆环 Sprite（四象限对称镜像 + Color32 极速构建）。</summary>
        public static Sprite Circle(Color fill, Color border, float borderWidth = 0f, int size = 96)
        {
            int effSize = Mathf.Clamp(size, 16, 96);
            if ((effSize & 1) == 1) effSize++;
            string key = $"cir_{ColorKey(fill)}_{ColorKey(border)}_{borderWidth:F1}_{effSize}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            var tex = new Texture2D(effSize, effSize, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = effSize * 0.5f;
            float r = half - 2f;
            var pixels = new Color32[effSize * effSize];
            int halfInt = effSize >> 1;
            bool hasBorder = borderWidth > 0.05f && border.a > 0.001f;

            for (int y = 0; y < halfInt; y++)
            {
                float dy = half - (y + 0.5f);
                float dy2 = dy * dy;
                int row0 = y * effSize;
                int row1 = (effSize - 1 - y) * effSize;
                for (int x = 0; x < halfInt; x++)
                {
                    float dx = half - (x + 0.5f);
                    float dist = Mathf.Sqrt(dx * dx + dy2) - r;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    Color32 c32;
                    if (alpha <= 0.001f)
                    {
                        c32 = new Color32(0, 0, 0, 0);
                    }
                    else
                    {
                        Color c = fill;
                        if (hasBorder)
                        {
                            float inner = Mathf.Clamp01(0.5f - (dist + borderWidth));
                            c = Color.Lerp(border, fill, inner);
                        }
                        c.a *= alpha;
                        c32 = c;
                    }
                    int mx = effSize - 1 - x;
                    pixels[row0 + x] = c32;
                    pixels[row0 + mx] = c32;
                    pixels[row1 + x] = c32;
                    pixels[row1 + mx] = c32;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, effSize, effSize), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sp;
            return sp;
        }

        /// <summary>生成抗锯齿 SDF 玉石菱晶 Sprite（四象限对称 + 内切高光切面，专用于首页无框八玉阶进度细线）。</summary>
        public static Sprite DiamondJewel(Color fill, Color border, float borderWidth = 2.6f, int size = 64)
        {
            int effSize = Mathf.Clamp(size, 24, 96);
            if ((effSize & 1) == 1) effSize++;
            string key = $"dmj_{ColorKey(fill)}_{ColorKey(border)}_{borderWidth:F1}_{effSize}";
            if (Cache.TryGetValue(key, out var cached) && cached != null) return cached;

            var tex = new Texture2D(effSize, effSize, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = effSize * 0.5f;
            float r = half - 2.5f;
            const float invSqrt2 = 0.70710678f;
            var pixels = new Color32[effSize * effSize];
            bool hasBorder = borderWidth > 0.05f && border.a > 0.001f;

            for (int y = 0; y < effSize; y++)
            {
                float dy = (y + 0.5f) - half;
                float ady = Mathf.Abs(dy);
                int row = y * effSize;
                for (int x = 0; x < effSize; x++)
                {
                    float dx = (x + 0.5f) - half;
                    // Euclidean signed distance to diamond edge: (|x| + |y| - r) / sqrt(2)
                    float dist = (Mathf.Abs(dx) + ady - r) * invSqrt2;
                    float alpha = Mathf.Clamp01(0.65f - dist);
                    if (alpha <= 0.001f)
                    {
                        pixels[row + x] = new Color32(0, 0, 0, 0);
                        continue;
                    }
                    // Subtle upper-left crystal facet sheen inside fill
                    float facet = Mathf.Clamp01((-dx * 0.35f + dy * 0.65f) / Mathf.Max(1f, r));
                    Color body = Color.Lerp(fill, Color.white, facet * 0.24f);
                    Color c = body;
                    if (hasBorder)
                    {
                        float inner = Mathf.Clamp01(0.65f - (dist + borderWidth));
                        c = Color.Lerp(border, body, inner);
                    }
                    c.a *= alpha;
                    pixels[row + x] = c;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            var sp = Sprite.Create(tex, new Rect(0, 0, effSize, effSize), new Vector2(0.5f, 0.5f), 100f);
            sp.hideFlags = HideFlags.HideAndDontSave;
            Cache[key] = sp;
            return sp;
        }

        /// <summary>启动期预热高频 Style A 面板/胶囊/光晕 SDF 贴图，让首页首击任何弹窗 0ms 即开。</summary>
        public static void PrewarmCommon()
        {
            _ = TransparentSprite;
            _ = SoftGoldHalo();
            _ = SoftRadialAura();
            _ = TopDownFadeGradient();
            _ = SwapArrowsIcon();
            _ = GroundShadowOval();
            _ = CurrencyPlusBadge();
            _ = AvatarGoldRing();
            _ = PadlockIcon();
            RoundedPanel(UiTheme.PanelBg, UiTheme.PanelBorder, 32, 4.5f);
            RoundedPanel(UiTheme.PanelBg, UiTheme.ChampagneGold, 30, 4.2f, UiTheme.Hex(0xF6E5B8, 0.55f), 6.5f);
            RoundedPanel(UiTheme.ObsidianBg, UiTheme.ChampagneGold, 26, 2.8f);
            RoundedPanel(UiTheme.RankRowBg, UiTheme.PanelBorder, 20, 2.4f);
            RoundedPanel(UiTheme.ObsidianCard, UiTheme.ChampagneGold, 20, 2.8f);
            Pill(UiTheme.ObsidianBg, UiTheme.ChampagneGold, 2.4f);
            Pill(UiTheme.RankRowBg, UiTheme.PanelBorder, 2.2f);
            WhiteRounded(14);
            WhiteRounded(18);
            WhitePill();
            WhiteCircle(96);
        }

        private static bool _sceneShellPrewarmed;

        /// <summary>
        /// 首页空闲分帧预热编队页与战斗页全部 SDF 面板/胶囊/边框贴图（每帧 3 张，总计 ~8 帧，零单帧卡顿）：
        /// 让点击「开始挑战 / 出战编队」与「开始战斗」时 SDF 缓存命中率达到 100%，彻底消除点击瞬间的 CPU SDF 与 glTexImage2D 卡顿。
        /// </summary>
        public static IEnumerator PrewarmSceneShellRoutine()
        {
            if (_sceneShellPrewarmed) yield break;
            _sceneShellPrewarmed = true;

            Color obs92 = new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f);
            Color gold65 = new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.65f);
            Color gold78 = new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.78f);

            // Batch 1: 纯白可染色通用基元
            WhiteRounded(14);
            WhiteRounded(16);
            WhiteRounded(18);
            WhiteRounded(22);
            WhitePill();
            WhiteRoundedBorder(22, 9f);
            WhiteCircle(24);
            WhiteCircle(48);
            WhiteCircle(96);
            yield return null;

            // Batch 2: 编队页敌情/队长牌/属性汇总/方案卡
            RoundedPanel(obs92, UiTheme.ChampagneGold, 24, 2.4f);
            RoundedPanel(obs92, UiTheme.ChampagneGold, 20, 2.4f);
            RoundedPanel(obs92, UiTheme.Hex(0x74E0FF), 20, 2.4f);
            yield return null;

            Pill(UiTheme.Hex(0x164E48, 0.98f), UiTheme.Hex(0xFFE078, 0.98f), 2.4f);
            Pill(UiTheme.Hex(0x0A1C24, 0.88f), UiTheme.Hex(0x527A82, 0.62f), 1.6f);
            Pill(UiTheme.Hex(0x0C1E27, 0.92f), gold78, 1.8f);
            yield return null;

            // Batch 3: 编队台座/主副队长彩带/筛选胶囊
            Pill(UiTheme.Hex(0x114436, 0.94f), UiTheme.Hex(0x64F2C6), 1.8f);
            Pill(UiTheme.Hex(0xC99638, 0.96f), UiTheme.Hex(0xFCE8AF), 2.2f);
            Pill(UiTheme.Hex(0x145E82, 0.96f), UiTheme.Hex(0x86E8FF), 2.2f);
            yield return null;

            Pill(UiTheme.Hex(0x1E7862, 0.98f), UiTheme.Hex(0xF6DC88), 2.6f);
            Pill(UiTheme.Hex(0x143C34, 0.95f), UiTheme.Hex(0x64F2C6), 2.6f);
            Pill(UiTheme.Hex(0x0F232C, 0.90f), gold65, 1.8f);
            yield return null;

            // Batch 4: 编队候选池 4 品质底卡 + 克制边 + 已上阵罩 + 角标
            RoundedPanel(UiTheme.Hex(0x2E1606, 0.96f), UiTheme.Hex(0xFFA824, 0.92f), 18, 2.6f);
            RoundedPanel(UiTheme.Hex(0x220D3B, 0.96f), UiTheme.Hex(0xC274FF, 0.90f), 18, 2.6f);
            RoundedPanel(UiTheme.Hex(0x0B2042, 0.96f), UiTheme.Hex(0x4EA8FF, 0.88f), 18, 2.6f);
            yield return null;

            RoundedPanel(UiTheme.Hex(0x0D2920, 0.96f), UiTheme.Hex(0x4AC880, 0.84f), 18, 2.6f);
            RoundedPanel(new Color(0.18f, 0.72f, 0.56f, 0.24f), UiTheme.Hex(0x64ECC0), 16, 4f);
            Pill(UiTheme.Hex(0x125440, 0.96f), UiTheme.Hex(0x6AF2C8), 1.8f);
            yield return null;

            // Batch 5: 战斗宠栏与 HUD 按钮胶囊
            RoundedPanel(UiTheme.Hex(0x182A36, 0.94f), UiTheme.Hex(0xC6A662, 0.46f), 16, 1.5f);
            Pill(UiTheme.Hex(0x0B1922, 0.94f), UiTheme.Hex(0xE5C170, 0.42f), 1f);
            Circle(UiTheme.Hex(0x101B24, 0.96f), UiTheme.Hex(0xFFE07A, 0.98f), 2.0f, 40);
            yield return null;

            Pill(UiTheme.Hex(0x14262E, 0.90f), UiTheme.Hex(0xDFBC74, 0.88f), 2.0f);
            Pill(UiTheme.Hex(0x8C4A12, 0.95f), UiTheme.Hex(0xFFD55A, 0.96f), 2.0f);
            Pill(UiTheme.Hex(0x102E32, 0.88f), UiTheme.Hex(0xB2D3C1, 0.52f), 1.5f);
            Pill(UiTheme.Hex(0x9E500B), UiTheme.Hex(0xFFE694), 1.4f);
        }

        /// <summary>纯柔光体积漫射晕（彻底移除生硬细线圆框，全游主角/奖励/舞台共用无圆环仙气背光）。</summary>
        public static Sprite SoftGoldHalo()
        {
            if (_softHalo != null) return _softHalo;
            const int size = 160;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = size * 0.5f;
            var pixels = new Color[size * size];
            Color coreCol = UiTheme.Hex(0xFFF6DC);
            Color midCol = UiTheme.Hex(0xF5D488);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float d2 = dx * dx + dy * dy;
                    if (d2 >= 1f)
                    {
                        pixels[y * size + x] = Color.clear;
                        continue;
                    }
                    float d = Mathf.Sqrt(d2);
                    // 纯净多阶高斯羽化漫射光：中心轻盈通透，边缘自然融于场景，零圆环线条！
                    float gauss = Mathf.Exp(-d2 * 3.8f) * Mathf.Clamp01((1f - d) * 2.4f);
                    float a = Mathf.Clamp01(gauss * 0.72f);
                    Color c = Color.Lerp(coreCol, midCol, Mathf.Clamp01(d * 1.25f));
                    c.a = a;
                    pixels[y * size + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _softHalo = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _softHalo.hideFlags = HideFlags.HideAndDontSave;
            return _softHalo;
        }

        /// <summary>货币胶囊右端金玉「+」圆徽章（1:1 复刻 ResourceBar.ts makeCurrencyPlusBadge）。</summary>
        public static Sprite CurrencyPlusBadge()
        {
            if (_plusBadge != null) return _plusBadge;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = size * 0.5f;
            float r = half - 2f;
            Color fill = UiTheme.Hex(0xE8A33D);
            Color rim = UiTheme.Hex(0xF6E0A8);
            Color innerRim = UiTheme.Hex(0xC9822A);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                    float alpha = Mathf.Clamp01(0.5f - dist);
                    if (alpha <= 0.001f) { pixels[y * size + x] = Color.clear; continue; }

                    Color c = fill;
                    float outerEdge = Mathf.Clamp01(0.5f - (dist + 3.2f));
                    c = Color.Lerp(rim, c, outerEdge);
                    float innerLine = Mathf.Clamp01(1.1f - Mathf.Abs(dist + 5.6f));
                    c = Color.Lerp(c, innerRim, innerLine * 0.55f);

                    // 白色十字「+」
                    bool onHoriz = Mathf.Abs(dy) <= 3.6f && Mathf.Abs(dx) <= 13.5f;
                    bool onVert = Mathf.Abs(dx) <= 3.6f && Mathf.Abs(dy) <= 13.5f;
                    if (onHoriz || onVert) c = Color.white;

                    c.a *= alpha;
                    pixels[y * size + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _plusBadge = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _plusBadge.hideFlags = HideFlags.HideAndDontSave;
            return _plusBadge;
        }

        /// <summary>首页玩家头像三环描金圆框（对齐 TitleScene.ts）。</summary>
        public static Sprite AvatarGoldRing()
        {
            if (_avatarRing != null) return _avatarRing;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            float half = size * 0.5f;
            float r = half - 2f;
            Color accent = UiTheme.Hex(0xE8A33D);
            Color border = UiTheme.Hex(0xC9A063);
            Color bg = UiTheme.Hex(0xFDF3DF);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01(0.5f - (d - r));
                    if (alpha <= 0.001f) { pixels[y * size + x] = Color.clear; continue; }

                    Color c = d > r - 5f ? accent : (d > r - 9f ? border : bg);
                    c.a *= alpha;
                    pixels[y * size + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _avatarRing = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _avatarRing.hideFlags = HideFlags.HideAndDontSave;
            return _avatarRing;
        }

        /// <summary>地图未解锁石墩锁标（1:1 复刻 chapterMapView.ts makeNodeLockIcon）。</summary>
        public static Sprite PadlockIcon()
        {
            if (_lockIcon != null) return _lockIcon;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            Color cream = new Color(1f, 0.965f, 0.91f, 0.94f);
            Color ink = UiTheme.Hex(0x4A4038);
            var pixels = new Color[size * size];

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = x + 0.5f - 32f;
                    float py = y + 0.5f - 32f; // Unity y 向上

                    // 浅奶油背托（圆角矩形 -22..22, -24..24）
                    float bdx = Mathf.Abs(px) - 14f;
                    float bdy = Mathf.Abs(py) - 16f;
                    float bDist = Mathf.Sqrt(Mathf.Max(bdx, 0f) * Mathf.Max(bdx, 0f) + Mathf.Max(bdy, 0f) * Mathf.Max(bdy, 0f))
                        + Mathf.Min(Mathf.Max(bdx, bdy), 0f) - 8f;
                    Color c = bDist < 0.5f ? new Color(cream.r, cream.g, cream.b, cream.a * Mathf.Clamp01(0.5f - bDist)) : Color.clear;

                    // 锁梁（上半圆环，圆心 (0, 6)，半径 10，线宽 4）
                    if (py >= 2f)
                    {
                        float sd = Mathf.Abs(Mathf.Sqrt(px * px + (py - 6f) * (py - 6f)) - 10f) - 2.4f;
                        if (sd < 0.5f) c = Color.Lerp(c, ink, Mathf.Clamp01(0.5f - sd));
                    }
                    // 锁梁竖臂
                    if (py >= 0f && py <= 6.5f && (Mathf.Abs(Mathf.Abs(px) - 10f) <= 2.5f))
                    {
                        c = ink;
                    }
                    // 锁身（-16..16, -18..4）
                    float ldx = Mathf.Abs(px) - 11f;
                    float ldy = Mathf.Abs(py + 7f) - 7f;
                    float lDist = Mathf.Sqrt(Mathf.Max(ldx, 0f) * Mathf.Max(ldx, 0f) + Mathf.Max(ldy, 0f) * Mathf.Max(ldy, 0f))
                        + Mathf.Min(Mathf.Max(ldx, ldy), 0f) - 4.5f;
                    if (lDist < 0.5f) c = Color.Lerp(c, ink, Mathf.Clamp01(0.5f - lDist));

                    // 锁孔（圆 + 竖槽）
                    float hole = Mathf.Sqrt(px * px + (py + 5f) * (py + 5f)) - 3.2f;
                    bool slot = Mathf.Abs(px) <= 1.8f && py >= -13.5f && py <= -5f;
                    if (hole < 0.3f || slot) c = cream;

                    pixels[y * size + x] = c;
                }
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _lockIcon = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _lockIcon.hideFlags = HideFlags.HideAndDontSave;
            return _lockIcon;
        }

        private static Sprite _topDownFade;
        private static Sprite _softRadialAura;
        private static Sprite _swapArrowsIcon;
        private static Sprite _groundShadowOval;

        /// <summary>顶部向下丝滑羽化渐变（顶部 alpha=1 → 底部 alpha=0，配合 Image.color 着色，彻底消除顶栏暗幕横线割裂感）。</summary>
        public static Sprite TopDownFadeGradient()
        {
            if (_topDownFade != null) return _topDownFade;
            const int w = 4;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                // Unity y=0 为底，y=h-1 为顶；顶部平滑保持不透明，中下段柔顺羽化归零
                float t = y / (float)(h - 1);
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Pow(t, 1.35f));
                var col = new Color(1f, 1f, 1f, a);
                for (int x = 0; x < w; x++) pixels[y * w + x] = col;
            }
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            _topDownFade = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            _topDownFade.hideFlags = HideFlags.HideAndDontSave;
            return _topDownFade;
        }

        /// <summary>无外圈硬边的纯高斯柔光灵韵（四象限对称镜像 + Color32 极速构建）。</summary>
        public static Sprite SoftRadialAura()
        {
            if (_softRadialAura != null) return _softRadialAura;
            const int size = 96;
            const int halfInt = size >> 1;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < halfInt; y++)
            {
                float dy = (half - (y + 0.5f)) / half;
                float dy2 = dy * dy;
                int row0 = y * size;
                int row1 = (size - 1 - y) * size;
                for (int x = 0; x < halfInt; x++)
                {
                    float dx = (half - (x + 0.5f)) / half;
                    float r2 = dx * dx + dy2;
                    byte a = r2 >= 1f ? (byte)0 : (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.Exp(-r2 * 5.2f) * Mathf.Clamp01((1f - Mathf.Sqrt(r2)) * 2.2f) * 255f), 0, 255);
                    var c32 = new Color32(255, 255, 255, a);
                    int mx = size - 1 - x;
                    pixels[row0 + x] = c32;
                    pixels[row0 + mx] = c32;
                    pixels[row1 + x] = c32;
                    pixels[row1 + mx] = c32;
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _softRadialAura = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            _softRadialAura.hideFlags = HideFlags.HideAndDontSave;
            return _softRadialAura;
        }

        /// <summary>左右双向互换箭头 SDF 图标（96×96 纯白可染色，用于编队拖拽替换徽章，零系统字形依赖）。</summary>
        public static Sprite SwapArrowsIcon()
        {
            if (_swapArrowsIcon != null) return _swapArrowsIcon;
            const int n = 96;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color[n * n];
            void PaintArrow(float cyOff, float dir)
            {
                for (int py = 0; py < n; py++)
                {
                    float yy = (py + 0.5f) - n * 0.5f - cyOff;
                    for (int px0 = 0; px0 < n; px0++)
                    {
                        float x = (px0 + 0.5f) - n * 0.5f;
                        float along = x * dir;
                        float shaft = Mathf.Abs(yy) - 6.2f;
                        float span = Mathf.Max(along - 12f, -26f - along);
                        float dShaft = Mathf.Max(shaft, span);
                        float tip = along - 12f;
                        float dHead = Mathf.Max(Mathf.Abs(yy) - (20f - tip * 0.78f), -tip);
                        float d = Mathf.Min(dShaft, dHead);
                        float a = Mathf.Clamp01(0.85f - d);
                        if (a <= 0.001f) continue;
                        int idx = py * n + px0;
                        if (a > px[idx].a) px[idx] = new Color(1f, 1f, 1f, a);
                    }
                }
            }
            PaintArrow(16f, 1f);
            PaintArrow(-16f, -1f);
            tex.SetPixels(px);
            tex.Apply(false, true);
            _swapArrowsIcon = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
            _swapArrowsIcon.hideFlags = HideFlags.HideAndDontSave;
            return _swapArrowsIcon;
        }

        /// <summary>贴地柔椭圆阴影（128×64，用于拖拽悬浮灵宠脚底接地感）。</summary>
        public static Sprite GroundShadowOval()
        {
            if (_groundShadowOval != null) return _groundShadowOval;
            const int w = 128;
            const int h = 64;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave,
            };
            var px = new Color32[w * h];
            float rx = w * 0.5f;
            float ry = h * 0.5f;
            for (int y = 0; y < h; y++)
            {
                float dy = (y + 0.5f - ry) / ry;
                float dy2 = dy * dy;
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    float dx = (x + 0.5f - rx) / rx;
                    float r = Mathf.Sqrt(dx * dx + dy2);
                    float a = 1f - Mathf.SmoothStep(0.32f, 0.98f, r);
                    px[row + x] = new Color32(10, 18, 26, (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            _groundShadowOval = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            _groundShadowOval.hideFlags = HideFlags.HideAndDontSave;
            return _groundShadowOval;
        }

        private static string ColorKey(Color c)
        {
            Color32 c32 = c;
            return $"{c32.r:X2}{c32.g:X2}{c32.b:X2}{c32.a:X2}";
        }
    }
}
