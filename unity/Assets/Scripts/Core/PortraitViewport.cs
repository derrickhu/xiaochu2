using System.Reflection;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PetTower.Core
{
    /// <summary>
    /// 9:16 竖屏小游戏标准视口（1080×1920）：
    /// - 宽屏 / 编辑器 / 平板：底层清屏相机 + 居中 Pillarbox 9:16 手机框（RectMask2D）
    /// - 标准 9:16：1:1 铺满
    /// - 全面屏（>9:16）：锁宽 1080，安全区缩进（优先小游戏胶囊与 safeArea）
    /// </summary>
    public static class PortraitViewport
    {
        public const float DesignW = 1080f;
        public const float DesignH = 1920f;
        public const float DesignAspect = DesignW / DesignH; // 0.5625

        public static Canvas Canvas { get; private set; }
        public static RectTransform PhoneRoot { get; private set; }
        public static RectTransform SceneLayer { get; private set; }
        public static RectTransform OverlayLayer { get; private set; }
        public static RectTransform FloatLayer { get; private set; }
        public static Vector3 CamBasePos { get; private set; }
        public static float TopSafeInsetDesign { get; private set; }
        public static float BottomSafeInsetDesign { get; private set; }

        private static RectTransform _canvasRt;
        private static CanvasScaler _scaler;
        private static Camera _bgClearCam;
        private static Camera _mainCam;
        private static float _designWorldHalfWidth = 4.16f;
        private static float _designCamY;
        private static Vector2Int _lastCamScreen;
        private static Vector2 _lastCanvasSize;
        private static Rect _lastSafeArea;
        private static float _extraTopPx;

        public static bool TallScreen =>
            Screen.height / Mathf.Max(1f, Screen.width) > (DesignH / DesignW) + 0.02f;

        public static void SetHostCapsuleBottomPx(float topInsetPx)
        {
            _extraTopPx = Mathf.Max(0f, topInsetPx);
            ApplyFit(true);
        }

        public static Rect CameraViewport()
        {
            float winAspect = Screen.width / Mathf.Max(1f, Screen.height);
            if (winAspect > DesignAspect + 0.002f)
            {
                float w = DesignAspect / winAspect;
                return new Rect((1f - w) * 0.5f, 0f, w, 1f);
            }
            return new Rect(0f, 0f, 1f, 1f);
        }

        public static Camera Init(Transform host, float worldHalfWidth, float camCenterY, Color worldBgColor)
        {
            _designWorldHalfWidth = worldHalfWidth;
            _designCamY = camCenterY;

            var existingCams = Object.FindObjectsOfType<Camera>();
            for (int i = 0; i < existingCams.Length; i++)
            {
                existingCams[i].gameObject.SetActive(false);
            }

            // 1. 底层清屏相机：宽屏桌面防两侧黑边花屏
            var clearGo = new GameObject("DesktopClearCamera");
            clearGo.transform.SetParent(host, false);
            _bgClearCam = clearGo.AddComponent<Camera>();
            _bgClearCam.clearFlags = CameraClearFlags.SolidColor;
            _bgClearCam.backgroundColor = new Color(0.06f, 0.07f, 0.08f, 1f);
            _bgClearCam.cullingMask = 0;
            _bgClearCam.depth = -100;

            // 2. 主正交竖屏相机
            var camGo = new GameObject("MainCamera");
            camGo.transform.SetParent(host, false);
            camGo.tag = "MainCamera";
            _mainCam = camGo.AddComponent<Camera>();
            _mainCam.orthographic = true;
            _mainCam.clearFlags = CameraClearFlags.SolidColor;
            _mainCam.backgroundColor = worldBgColor;
            // 全游 100% 渲染于 ScreenSpaceOverlay Canvas，主相机仅清屏两侧暗边，关闭场景剔除省去每帧无效 3D/2D 裁剪遍历
            _mainCam.cullingMask = 0;
            _mainCam.nearClipPlane = -50f;
            _mainCam.farClipPlane = 50f;
            _mainCam.depth = 10;
            camGo.AddComponent<AudioListener>();

            // 3. EventSystem
            if (Object.FindObjectOfType<EventSystem>() == null)
            {
                var esGo = new GameObject("EventSystem");
                esGo.transform.SetParent(host, false);
                esGo.AddComponent<EventSystem>();
                esGo.AddComponent<StandaloneInputModule>();
            }

            // 4. Overlay Canvas + 居中 1080×1920 Phone 容器
            var cGo = new GameObject("UiCanvas");
            cGo.transform.SetParent(host, false);
            Canvas = cGo.AddComponent<Canvas>();
            Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder = 100;
            _scaler = cGo.AddComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(DesignW, DesignH);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            _scaler.matchWidthOrHeight = 0.5f;
            cGo.AddComponent<GraphicRaycaster>();
            _canvasRt = (RectTransform)cGo.transform;

            var phoneGo = new GameObject("Phone", typeof(RectTransform), typeof(RectMask2D));
            phoneGo.transform.SetParent(_canvasRt, false);
            PhoneRoot = (RectTransform)phoneGo.transform;
            PhoneRoot.anchorMin = PhoneRoot.anchorMax = new Vector2(0.5f, 0.5f);
            PhoneRoot.pivot = new Vector2(0.5f, 0.5f);
            PhoneRoot.sizeDelta = new Vector2(DesignW, DesignH);

            SceneLayer = CreateStretchLayer("SceneLayer", PhoneRoot);
            OverlayLayer = CreateStretchLayer("OverlayLayer", PhoneRoot);
            FloatLayer = CreateStretchLayer("FloatLayer", PhoneRoot);

            _lastCamScreen = Vector2Int.zero;
            _lastCanvasSize = Vector2.zero;
            _lastSafeArea = Rect.zero;
            ApplyFit(true);
            return _mainCam;
        }

        private static RectTransform CreateStretchLayer(string name, RectTransform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            return rt;
        }

        /// <summary>在 Update / LateUpdate 调用；追踪 canvasRt.rect.size 防首帧双重缩放。</summary>
        public static bool ApplyFit(bool force = false)
        {
            if (_mainCam == null || PhoneRoot == null || _canvasRt == null) return false;
            bool camChanged = FitCamera(force);
            FitPhone(force);
            return camChanged;
        }

        private static bool FitCamera(bool force)
        {
            var cur = new Vector2Int(Screen.width, Screen.height);
            if (!force && cur == _lastCamScreen) return false;
            _lastCamScreen = cur;

            // 高分屏（3x DPR 真机）按屏宽自适应拖拽阈值（~3.2% 短边），杜绝手指轻晃被默认 10px 阈值误判拖拽吃掉按钮点击！
            if (EventSystem.current != null)
            {
                EventSystem.current.pixelDragThreshold = Mathf.Clamp(Mathf.RoundToInt(Mathf.Min(Screen.width, Screen.height) * 0.032f), 18, 48);
            }

            Rect vp = CameraViewport();
            _mainCam.rect = vp;
            float vw = Mathf.Max(1f, vp.width * Screen.width);
            float vh = Mathf.Max(1f, vp.height * Screen.height);
            float actualAspect = vw / vh;
            float designOrtho = _designWorldHalfWidth / DesignAspect;
            float ortho = _designWorldHalfWidth / Mathf.Max(0.25f, actualAspect);
            _mainCam.orthographicSize = ortho;
            float extraHalfH = Mathf.Max(0f, ortho - designOrtho);
            CamBasePos = new Vector3(0f, _designCamY + extraHalfH * 0.18f, -10f);
            _mainCam.transform.localPosition = CamBasePos;
            return true;
        }

        private static void FitPhone(bool force)
        {
            bool tall = TallScreen;
            float match = tall ? 0f : 0.5f;
            if (!Mathf.Approximately(_scaler.matchWidthOrHeight, match))
            {
                _scaler.matchWidthOrHeight = match;
                typeof(CanvasScaler)
                    .GetMethod("Handle", BindingFlags.Instance | BindingFlags.NonPublic)
                    ?.Invoke(_scaler, null);
                Canvas.ForceUpdateCanvases();
                force = true;
            }

            Vector2 canvasSize = _canvasRt.rect.size;
            if (canvasSize.x < 1f || canvasSize.y < 1f) return;
            Rect sa = Screen.safeArea;
            if (!force && canvasSize == _lastCanvasSize && sa == _lastSafeArea) return;
            _lastCanvasSize = canvasSize;
            _lastSafeArea = sa;

            if (!tall)
            {
                var mid = new Vector2(0.5f, 0.5f);
                PhoneRoot.anchorMin = PhoneRoot.anchorMax = mid;
                PhoneRoot.pivot = mid;
                PhoneRoot.sizeDelta = new Vector2(DesignW, DesignH);
                PhoneRoot.anchoredPosition = Vector2.zero;
                float scale = Mathf.Min(canvasSize.x / DesignW, canvasSize.y / DesignH);
                PhoneRoot.localScale = new Vector3(scale, scale, 1f);
                TopSafeInsetDesign = _extraTopPx > 0f
                    ? Mathf.Clamp(_extraTopPx * DesignH / Mathf.Max(1f, Screen.height), 0f, 180f)
                    : 0f;
                BottomSafeInsetDesign = 0f;
            }
            else
            {
                float screenW = Mathf.Max(1f, Screen.width);
                float screenH = Mathf.Max(1f, Screen.height);
                float l = Mathf.Clamp(sa.x * canvasSize.x / screenW, 0f, canvasSize.x * 0.15f);
                float b = Mathf.Clamp(sa.y * canvasSize.y / screenH, 0f, canvasSize.y * 0.10f);
                float r = Mathf.Clamp((Screen.width - sa.xMax) * canvasSize.x / screenW, 0f, canvasSize.x * 0.15f);
                float topPx = Mathf.Max(Screen.height - sa.yMax, _extraTopPx);
                float t = Mathf.Clamp(topPx * canvasSize.y / screenH, 0f, canvasSize.y * 0.14f);

                // 全面屏背景通顶/通底铺满（杜绝顶部黑边空洞），各视图 HUD 与底栏统一读取 TopSafeInsetDesign / BottomSafeInsetDesign 避让胶囊与 Home 条
                PhoneRoot.anchorMin = Vector2.zero;
                PhoneRoot.anchorMax = Vector2.one;
                PhoneRoot.pivot = new Vector2(0.5f, 0.5f);
                PhoneRoot.localScale = Vector3.one;
                PhoneRoot.anchoredPosition = Vector2.zero;
                PhoneRoot.offsetMin = Vector2.zero;
                PhoneRoot.offsetMax = Vector2.zero;
                TopSafeInsetDesign = t;
                BottomSafeInsetDesign = Mathf.Max(b, 64f);
            }
        }
    }
}
