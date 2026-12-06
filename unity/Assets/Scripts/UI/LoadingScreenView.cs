using System;
using System.Collections;
using Gp.PublishSdk;
using PetTower.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠消消塔 业界顶尖统一启动 Loading 页（对齐工作室 loading-screen-standard v2.0 与 code_2 标杆规范）：
    /// - 与微信小游戏封面共用同一张 1080×1920 合成底图（含官方 T/CADPA 8+ 徽章、高清 Logo、玉金进度槽、
    ///   无缝底部青墨暗场、48 字《健康游戏忠告》、著作权人/软著登记号/软著版本/证书号），按 noBorder 等比铺满，零跳变；
    /// - 进度条填充与前端流光星芒直接复用团队套件 PNG（bar_fill.png / bar_head_glow.png），零代码硬绘矩形框；
    /// - 底部安全区实时叠印统一包动态版本号 AppVersionInfo.Display，与微信封面、设置页、公众平台四端严格一致；
    /// - 预留 SetProgressForInspect / HideImmediate 定帧验收接口，供自动化多态审计与软著 00_loading_screen 截屏调用。
    /// </summary>
    public sealed class LoadingScreenView : MonoBehaviour
    {
        // 统一合规元数据常量（与 loading-cover.json 保持单一真相源，同时供兜底渲染与底座审计引用）
        public const string CopyrightOwner = "深圳幸运呱科技有限公司";
        public const string SoftcopyrightNo = "2026SR0617816";
        public const string SoftcopyrightVersion = "V1.0.0";
        public const string SoftcopyrightCertNo = "软著登字第17832097号";
        public const string AgeRatingLabel = ComplianceConstants.CadpaAge8;
        public const string HealthGameNoticeText = ComplianceConstants.HealthGameNotice;

        // 720×1280 × 1.5 = 1080×1920 坐标（与 unity/loading-cover.json 及 game.js loadingPageConfig 逐像素对齐）
        private const float ArtW = 1080f;
        private const float ArtH = 1920f;
        private const float BarW = 600f;
        private const float BarH = 18f;
        private const float BarBottomPx = 369f;
        private const float TextBottomPx = 406f;
        private const float TextHeightPx = 36f;
        private const float VersionCenterBottomPx = 40f;

        private const string CoverLogicalPath = "images/ui/loading/loading_cover.jpg";
        private const string FallbackSplashPath = "images/ui/loading/loading_splash.jpg";
        private const string BarFillLogicalPath = "images/ui/loading/bar_fill.png";
        private const string BarHeadLogicalPath = "images/ui/loading/bar_head_glow.png";

        private RectTransform _root;
        private RectTransform _stage;
        private CanvasGroup _group;
        private RectTransform _fillClip;
        private RectTransform _headGlow;
        private Text _statusLabel;
        private Text _versionLabel;

        private float _targetRatio = 0.06f;
        private float _displayRatio = 0.06f;
        private string _phaseText = "正在初始化平台服务...";
        private bool _inspectFrozen;
        private bool _fadingOut;

        public static LoadingScreenView Create(Transform parent)
        {
            var go = new GameObject("LoadingOverlay", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<LoadingScreenView>();
            view.Build();
            return view;
        }

        private void Build()
        {
            _root = (RectTransform)transform;
            UiKit.Stretch(_root);
            _group = gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 1f;
            _group.blocksRaycasts = true;
            _group.interactable = true;

            // 底层深玄青墨防露边底色（对齐 plate_bottom_jade 底部色）
            var nightGo = new GameObject("Backdrop", typeof(RectTransform), typeof(Image));
            nightGo.transform.SetParent(_root, false);
            UiKit.Stretch((RectTransform)nightGo.transform);
            var nightImg = nightGo.GetComponent<Image>();
            nightImg.color = UiTheme.Hex(0x050E0E);
            nightImg.raycastTarget = true;

            // 1080×1920 统一舞台容器（按 Mathf.Max(w/1080, h/1920) 与微信 scaleMode.noBorder 像素级对齐）
            var stageGo = new GameObject("CoverStage", typeof(RectTransform), typeof(Image));
            stageGo.transform.SetParent(_root, false);
            _stage = (RectTransform)stageGo.transform;
            _stage.anchorMin = _stage.anchorMax = new Vector2(0.5f, 0.5f);
            _stage.pivot = new Vector2(0.5f, 0.5f);
            _stage.sizeDelta = new Vector2(ArtW, ArtH);
            _stage.anchoredPosition = Vector2.zero;

            var coverImg = stageGo.GetComponent<Image>();
            coverImg.raycastTarget = false;
            var coverSprite = AssetLoader.LoadSpriteSync(CoverLogicalPath);
            if (coverSprite != null)
            {
                coverImg.sprite = coverSprite;
                coverImg.color = Color.white;
            }
            else
            {
                var fallback = AssetLoader.LoadSpriteSync(FallbackSplashPath);
                coverImg.sprite = fallback;
                coverImg.color = fallback != null ? Color.white : UiTheme.Hex(0x071414);
                BuildFallbackComplianceText();
            }

            BuildProgressBar();
            BuildVersionWatermark();

            Canvas.ForceUpdateCanvases();
            FitStage();
            _root.SetAsLastSibling();
        }

        private void BuildProgressBar()
        {
            // 外容器精确落入底图玉金进度槽内窗 (600×18 @ bottom=369)
            var trackGo = new GameObject("ProgressWindow", typeof(RectTransform));
            trackGo.transform.SetParent(_stage, false);
            var trackRt = (RectTransform)trackGo.transform;
            DockBottom(trackRt, BarW, BarH, BarBottomPx);

            // 裁切容器：按进度平滑展开宽度，保持 bar_fill.png 圆角与高光零拉伸畸变
            var clipGo = new GameObject("FillClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(trackRt, false);
            _fillClip = (RectTransform)clipGo.transform;
            _fillClip.anchorMin = new Vector2(0f, 0.5f);
            _fillClip.anchorMax = new Vector2(0f, 0.5f);
            _fillClip.pivot = new Vector2(0f, 0.5f);
            _fillClip.anchoredPosition = Vector2.zero;
            _fillClip.sizeDelta = new Vector2(BarH, BarH);

            var fillGo = new GameObject("BarFillSprite", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(_fillClip, false);
            var fillRt = (RectTransform)fillGo.transform;
            fillRt.anchorMin = new Vector2(0f, 0.5f);
            fillRt.anchorMax = new Vector2(0f, 0.5f);
            fillRt.pivot = new Vector2(0f, 0.5f);
            fillRt.anchoredPosition = Vector2.zero;
            fillRt.sizeDelta = new Vector2(BarW, BarH);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.raycastTarget = false;
            var fillSprite = AssetLoader.LoadSpriteSync(BarFillLogicalPath);
            if (fillSprite != null)
            {
                fillImg.sprite = fillSprite;
                fillImg.color = Color.white;
            }
            else
            {
                fillImg.color = UiTheme.Hex(0xE8B84E);
            }

            // 前端流光星芒（挂载在 trackRt 下，避免被 RectMask2D 裁掉光晕）
            var headGo = new GameObject("BarHeadGlow", typeof(RectTransform), typeof(Image));
            headGo.transform.SetParent(trackRt, false);
            _headGlow = (RectTransform)headGo.transform;
            _headGlow.anchorMin = new Vector2(0f, 0.5f);
            _headGlow.anchorMax = new Vector2(0f, 0.5f);
            _headGlow.pivot = new Vector2(0.5f, 0.5f);
            _headGlow.sizeDelta = new Vector2(56f, 56f);
            var headImg = headGo.GetComponent<Image>();
            headImg.raycastTarget = false;
            var headSprite = AssetLoader.LoadSpriteSync(BarHeadLogicalPath);
            if (headSprite != null)
            {
                headImg.sprite = headSprite;
                headImg.color = Color.white;
            }
            else
            {
                headImg.color = new Color(1f, 0.94f, 0.72f, 0.85f);
            }

            // 进度槽上方一行状态文案（与微信 game.js textConfig 像素对齐）
            _statusLabel = UiKit.CreateText(
                "Status",
                _stage,
                "正在初始化平台服务... 6%",
                24,
                UiTheme.Hex(0xF5ECD6),
                TextAnchor.MiddleCenter,
                useTitleFont: false,
                bold: false);
            DockBottom(_statusLabel.rectTransform, BarW + 120f, TextHeightPx, TextBottomPx);
            UiKit.AddOutline(_statusLabel, new Color(0f, 0f, 0f, 0.72f), 1.4f);

            ApplyVisualProgress(_displayRatio);
        }

        private void BuildVersionWatermark()
        {
            // 底部安全区动态真实版本号水印（AppVersionInfo.Display：正式版 vX.Y.Z，体验/开发版附环境标）
            _versionLabel = UiKit.CreateText(
                "VersionWatermark",
                _stage,
                AppVersionInfo.Display,
                20,
                new Color(0.925f, 0.894f, 0.816f, 0.78f),
                TextAnchor.MiddleCenter,
                useTitleFont: false,
                bold: false);
            var vrt = _versionLabel.rectTransform;
            vrt.anchorMin = vrt.anchorMax = new Vector2(0.5f, 0f);
            vrt.pivot = new Vector2(0.5f, 0.5f);
            vrt.sizeDelta = new Vector2(520f, 30f);
            vrt.anchoredPosition = new Vector2(0f, VersionCenterBottomPx);
            UiKit.AddOutline(_versionLabel, new Color(0f, 0f, 0f, 0.65f), 1.1f);
        }

        /// <summary>防御性兜底：仅当 loading_cover.jpg 缺失时才显示文本合规信息，正常情况全部由统一底图承载。</summary>
        private void BuildFallbackComplianceText()
        {
            string fallbackText =
                $"CADPA 适龄提示：{AgeRatingLabel}\n" +
                $"《健康游戏忠告》\n{HealthGameNoticeText}\n" +
                $"著作权人：{CopyrightOwner}  ·  软著登记号：{SoftcopyrightNo}（{SoftcopyrightVersion}）";
            var txt = UiKit.CreateText(
                "FallbackCompliance",
                _stage,
                fallbackText,
                20,
                new Color(0.95f, 0.92f, 0.85f, 0.94f),
                TextAnchor.MiddleCenter,
                useTitleFont: false,
                bold: false);
            UiKit.AddOutline(txt, new Color(0f, 0f, 0f, 0.72f), 1.4f);
            DockBottom(txt.rectTransform, 760f, 220f, 76f);
        }

        private static void DockBottom(RectTransform rt, float width, float height, float bottomPx)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.sizeDelta = new Vector2(width, height);
            rt.anchoredPosition = new Vector2(0f, bottomPx);
        }

        private void FitStage()
        {
            if (_root == null || _stage == null) return;
            var size = _root.rect.size;
            if (size.x < 1f || size.y < 1f) return;
            float k = Mathf.Max(size.x / ArtW, size.y / ArtH);
            _stage.localScale = new Vector3(k, k, 1f);
        }

        private void Update()
        {
            FitStage();

            if (!_inspectFrozen && _displayRatio < _targetRatio)
            {
                _displayRatio = Mathf.MoveTowards(_displayRatio, _targetRatio, Time.unscaledDeltaTime * 2.2f);
                ApplyVisualProgress(_displayRatio);
            }

            if (_headGlow != null)
            {
                float pulse = 0.86f + 0.16f * Mathf.Sin(Time.unscaledTime * 8.5f);
                _headGlow.localScale = new Vector3(pulse, pulse, 1f);
            }
        }

        public void SetProgress(float ratio, string phase)
        {
            if (_inspectFrozen) return;
            _targetRatio = Mathf.Clamp01(Mathf.Max(_targetRatio, ratio));
            if (!string.IsNullOrEmpty(phase)) _phaseText = phase;
            if (_targetRatio >= 0.999f) _displayRatio = 1f;
            ApplyVisualProgress(_displayRatio);
        }

        /// <summary>自动化 UI 验收与软著 00_loading_screen.png 截屏定帧接口（遵循 loading-screen-standard §3）。</summary>
        public void SetProgressForInspect(float progress, string phaseLabel, string fixedTip = null)
        {
            _inspectFrozen = true;
            _fadingOut = false;
            StopAllCoroutines();
            if (_group != null)
            {
                _group.alpha = 1f;
                _group.blocksRaycasts = true;
            }
            _targetRatio = _displayRatio = Mathf.Clamp01(progress);
            _phaseText = string.IsNullOrEmpty(phaseLabel) ? "正在连接云端存档..." : phaseLabel;
            ApplyVisualProgress(_displayRatio);
            if (!string.IsNullOrEmpty(fixedTip) && _statusLabel != null)
            {
                _statusLabel.text = $"{_phaseText} {Mathf.RoundToInt(_displayRatio * 100f)}%  ·  {fixedTip}";
            }
        }

        public void HideImmediate()
        {
            _inspectFrozen = false;
            if (_group != null) _group.blocksRaycasts = false;
            Destroy(gameObject);
        }

        public void FadeOutAndDestroy(float durationSec = 0.28f)
        {
            if (_inspectFrozen || _fadingOut) return;
            _fadingOut = true;
            _targetRatio = _displayRatio = 1f;
            ApplyVisualProgress(1f);
            // 开始淡出瞬间立即放开交互，避免吞掉玩家首帧点击
            if (_group != null)
            {
                _group.blocksRaycasts = false;
                _group.interactable = false;
            }
            StartCoroutine(FadeRoutine(Mathf.Max(0.05f, durationSec)));
        }

        private IEnumerator FadeRoutine(float durationSec)
        {
            float elapsed = 0f;
            while (elapsed < durationSec)
            {
                if (_inspectFrozen) yield break;
                elapsed += Time.unscaledDeltaTime;
                if (_group != null) _group.alpha = 1f - Mathf.Clamp01(elapsed / durationSec);
                yield return null;
            }
            Destroy(gameObject);
        }

        private void ApplyVisualProgress(float ratio)
        {
            float clamped = Mathf.Clamp01(ratio);
            float w = Mathf.Lerp(BarH, BarW, clamped);
            if (_fillClip != null)
            {
                _fillClip.sizeDelta = new Vector2(w, BarH);
            }
            if (_headGlow != null)
            {
                _headGlow.anchoredPosition = new Vector2(Mathf.Clamp(w - 4f, BarH * 0.5f, BarW - 4f), 0f);
                _headGlow.gameObject.SetActive(clamped > 0.01f && clamped < 0.995f);
            }
            if (_statusLabel != null)
            {
                _statusLabel.text = clamped >= 0.999f
                    ? "进入灵兽世界"
                    : $"{_phaseText} {Mathf.RoundToInt(clamped * 100f)}%";
            }
        }
    }
}
