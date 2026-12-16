using System;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠消消塔 2 首页右下热更互推悬浮入口（partial 拆出，纯 uGUI 零外部贴图依赖）：
    /// - 100% 由 GameOS 远端规则驱动，仅微信运行态且玩家达到 min_cleared_stage 后自然显露；
    /// - 停靠于底部「开始挑战」大焦钮右侧黄金留白位（x∈[852,1066], yFromBottom=EffectiveBottomNavReserve+18），
    ///   与底栏、右翼侧坞、地图关卡石墩及微信右上角胶囊严格零重叠。
    /// </summary>
    public sealed partial class TitleView
    {
        private const float CrossPromoCardW = 214f;
        private const float CrossPromoCardH = 126f;

        private RectTransform _crossPromoCardRt;
        private Button _crossPromoBtn;
        private Text _crossPromoBadgeTxt;
        private Text _crossPromoTitleTxt;
        private bool _crossPromoSubscribed;

        private void RefreshCrossPromo()
        {
            if (!MatrixCrossPromoService.IsSupportedRuntime)
            {
                HideCrossPromoCard();
                return;
            }

            if (!_crossPromoSubscribed)
            {
                _crossPromoSubscribed = true;
                MatrixCrossPromoService.Updated -= OnCrossPromoUpdated;
                MatrixCrossPromoService.Updated += OnCrossPromoUpdated;
                MatrixCrossPromoService.Refresh();
            }

            if (_chromeRoot == null) return;

            // 首关教学引导期间不打扰新手体验
            var pd = PlayerData.Instance;
            if (!pd.IsTutorialDone("homeStart") && pd.NormalStagesClearedCount() <= 0)
            {
                HideCrossPromoCard();
                return;
            }

            MatrixCrossPromoRule rule = MatrixCrossPromoService.PickActive(pd);
            if (rule == null)
            {
                HideCrossPromoCard();
                return;
            }

            EnsureCrossPromoCard();
            if (_crossPromoCardRt == null || _crossPromoBtn == null) return;

            _crossPromoCardRt.gameObject.SetActive(true);

            string badge = FormatCompactBadge(rule.badge_text);
            string title = FormatCompactTitle(rule.title);

            if (_crossPromoBadgeTxt != null)
            {
                _crossPromoBadgeTxt.text = $"★ {badge}";
                CrossPromoPanel.ApplyDynamicFont(_crossPromoBadgeTxt, UiTheme.BodyFont);
            }
            if (_crossPromoTitleTxt != null)
            {
                _crossPromoTitleTxt.text = title;
                CrossPromoPanel.ApplyDynamicFont(_crossPromoTitleTxt, UiTheme.BodyFont);
            }

            _crossPromoBtn.onClick.RemoveAllListeners();
            _crossPromoBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.78f);
                CrossPromoPanel.Show(PortraitViewport.OverlayLayer, rule);
            });

            MatrixCrossPromoService.MarkExposed(rule);
        }

        private void OnCrossPromoUpdated()
        {
            if (this == null || _chromeRoot == null)
            {
                CleanupCrossPromo();
                return;
            }
            RefreshCrossPromo();
        }

        private void CleanupCrossPromo()
        {
            if (_crossPromoSubscribed)
            {
                MatrixCrossPromoService.Updated -= OnCrossPromoUpdated;
                _crossPromoSubscribed = false;
            }
        }

        private void HideCrossPromoCard()
        {
            if (_crossPromoCardRt != null)
            {
                _crossPromoCardRt.gameObject.SetActive(false);
            }
        }

        private void EnsureCrossPromoCard()
        {
            if (_crossPromoCardRt != null && _crossPromoCardRt.parent == _chromeRoot) return;
            if (_chromeRoot == null) return;

            // 停靠于右翼侧坞下方、双联大焦钮「编队」上方黄金留白区，与双联底钮及右翼零重叠
            float bottomY = ChromeWidgets.EffectiveBottomNavReserve + 186f;

            var host = UiKit.CreateRect("CrossPromoFloatEntry", _chromeRoot);
            UiKit.AnchorBottomRight(host, 14f, bottomY, CrossPromoCardW, CrossPromoCardH);

            // 底层暖金柔光（无圆环，贴合首页青玉鎏金氛围）
            var aura = UiKit.CreateImage("CrossPromoAura", host, new Color(1.00f, 0.80f, 0.34f, 0.36f));
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)aura.transform, 0f, -2f, CrossPromoCardW + 46f, CrossPromoCardH + 34f);

            // 纯程序化 SDF 抗锯齿圆角双金边墨青卡片（零外部贴图依赖）
            var card = UiKit.CreateRoundedPanel(
                "CrossPromoCard",
                host,
                UiTheme.Hex(0x0A222B, 0.95f),
                UiTheme.Hex(0xF0CE7A, 0.98f),
                radius: 24,
                borderWidth: 2.8f,
                raycast: true,
                doubleBorder: true);
            var cardRt = UiKit.Stretch((RectTransform)card.transform);
            UiKit.AddShadow(card, new Color(0.01f, 0.05f, 0.08f, 0.56f), 0f, -6f);

            // 顶部鎏金星标徽章胶囊
            var badgePill = UiKit.CreatePill(
                "BadgePill",
                cardRt,
                UiTheme.Hex(0x7B1E14, 0.98f),
                UiTheme.Hex(0xFFE07D, 0.96f),
                borderWidth: 1.8f,
                raycast: false);
            var pillRt = UiKit.AnchorTop((RectTransform)badgePill.transform, 12f, CrossPromoCardW - 22f, 44f);
            var badgeTxt = UiKit.CreateText("BadgeTxt", pillRt, "★ 同厂新作", 30, UiTheme.Hex(0xFFEFA8), TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            badgeTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)badgeTxt.transform, 6f, 2f, 6f, 2f);
            UiKit.AddOutline(badgeTxt, UiTheme.Hex(0x2A0804, 0.92f), 1.6f);

            // 底部目标游戏短标题
            var titleTxt = UiKit.CreateText("GameTitle", cardRt, "精品推荐", 30, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            titleTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorBottom((RectTransform)titleTxt.transform, 12f, CrossPromoCardW - 14f, 48f);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x041016, 0.96f), 2.0f);

            // 右上角红点微徽标（对齐 ChromeWidgets 侧坞红点规格）
            var dot = UiKit.CreateImage("RedDot", cardRt, Color.white);
            dot.sprite = UiSprites.Circle(UiTheme.Hex(0xF04438), Color.white, 2.4f, 36);
            var dotRt = (RectTransform)dot.transform;
            dotRt.anchorMin = dotRt.anchorMax = new Vector2(1f, 1f);
            dotRt.pivot = new Vector2(0.5f, 0.5f);
            dotRt.anchoredPosition = new Vector2(-6f, -6f);
            dotRt.sizeDelta = new Vector2(22f, 22f);

            var btn = card.gameObject.AddComponent<Button>();
            btn.targetGraphic = card;
            btn.transition = Selectable.Transition.None;
            card.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.93f;

            var pulse = host.gameObject.AddComponent<CrossPromoEntryPulse>();
            pulse.Target = cardRt;

            _crossPromoCardRt = host;
            _crossPromoBtn = btn;
            _crossPromoBadgeTxt = badgeTxt;
            _crossPromoTitleTxt = titleTxt;
        }

        private static string FormatCompactBadge(string raw)
        {
            string s = string.IsNullOrWhiteSpace(raw) ? "同厂新作" : raw.Trim();
            return s.Length > 4 ? s.Substring(0, 4) : s;
        }

        private static string FormatCompactTitle(string raw)
        {
            string s = string.IsNullOrWhiteSpace(raw) ? "精品推荐" : raw.Trim();
            if (s.Length <= 6) return s;

            char[] seps = { '·', '・', '—', '-', '：', ':', '｜', '|', ' ' };
            int idx = s.IndexOfAny(seps);
            if (idx >= 2 && idx <= 6)
            {
                return s.Substring(0, idx);
            }
            return s.Substring(0, 5) + "…";
        }

        private sealed class CrossPromoEntryPulse : MonoBehaviour
        {
            public RectTransform Target;
            private float _t;

            private void Update()
            {
                _t += Time.unscaledDeltaTime * 2.1f;
                float s = 1f + Mathf.Sin(_t) * 0.015f;
                if (Target != null) Target.localScale = new Vector3(s, s, 1f);
            }
        }
    }
}
