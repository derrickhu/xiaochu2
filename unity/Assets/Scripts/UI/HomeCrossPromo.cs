using System;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠消消塔 2 首页右翼热更互推独立浮卡（partial 拆出，纯 uGUI 零外部贴图依赖）：
    /// - 100% 由 GameOS 远端规则驱动，仅微信运行态且玩家达到 min_cleared_stage 后自然显露；
    /// - 与右翼墨青鎏金竖坞严格等宽（148px）并垂直紧挂其下方 16px 处（x∈[922,1070]），
    ///   与底部关卡切换按钮（‹ 3-3 · 云心祭坛 ›）、双联大焦钮、庭院 5 宠及底栏保持大跨度净空，零误触零遮挡。
    /// </summary>
    public sealed partial class TitleView
    {
        private const float CrossPromoCardW = 148f;
        private const float CrossPromoCardH = 148f;

        private RectTransform _crossPromoCardRt;
        private Button _crossPromoBtn;
        private Text _crossPromoBadgeTxt;
        private Text _crossPromoTitleTxt;
        private bool _crossPromoSubscribed;

        /// <summary>买量新手防漏水护栏：前 5 关未通关前禁止曝光矩阵互导入口。</summary>
        public const int CrossPromoMinClearedStages = 5;
        public static bool ShouldShowCrossPromoForProgress(int normalStagesCleared) => normalStagesCleared >= CrossPromoMinClearedStages;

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

            // 买量防漏水护栏：主线通关 < 5 关的新手黄金留存期内，严禁展示跳去其他游戏的互导浮窗！
            var pd = PlayerData.Instance;
            if (!ShouldShowCrossPromoForProgress(pd.NormalStagesClearedCount()))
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
                _crossPromoBadgeTxt.text = $"★{badge}";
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

            // 与右翼竖坞严格同轨（right=10, w=148）紧挂其正下方 16px，远离底部关卡切换箭头与庭院灵宠！
            float topY = ChromeWidgets.ResolveRightWingBottomY(_rightWingTopY) + 16f;

            var host = UiKit.CreateRect("CrossPromoFloatEntry", _chromeRoot);
            UiKit.AnchorTopRight(host, 10f, topY, CrossPromoCardW, CrossPromoCardH);

            // 底层暖金柔光（贴合右翼青玉鎏金竖坞语境）
            var aura = UiKit.CreateImage("CrossPromoAura", host, new Color(1.00f, 0.80f, 0.34f, 0.34f));
            aura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)aura.transform, 0f, -2f, CrossPromoCardW + 34f, CrossPromoCardH + 34f);

            // 纯程序化 SDF 抗锯齿圆角双金边墨青卡片（与右翼竖坞 28px 圆角及双金边框 100% 一体化）
            var card = UiKit.CreateRoundedPanel(
                "CrossPromoCard",
                host,
                UiTheme.Hex(0x07171F, 0.92f),
                UiTheme.Hex(0xF0CE7A, 0.96f),
                radius: 26,
                borderWidth: 2.8f,
                raycast: true,
                doubleBorder: true);
            var cardRt = UiKit.Stretch((RectTransform)card.transform);
            UiKit.AddShadow(card, new Color(0.01f, 0.05f, 0.08f, 0.56f), -3f, -6f);

            // 顶部赤金星标徽章胶囊（★新作，30px 清晰零溢出）
            var badgePill = UiKit.CreatePill(
                "BadgePill",
                cardRt,
                UiTheme.Hex(0x7B1E14, 0.98f),
                UiTheme.Hex(0xFFE07D, 0.96f),
                borderWidth: 1.8f,
                raycast: false);
            var pillRt = UiKit.AnchorTop((RectTransform)badgePill.transform, 12f, CrossPromoCardW - 20f, 40f);
            var badgeTxt = UiKit.CreateText("BadgeTxt", pillRt, "★新作", 30, UiTheme.Hex(0xFFEFA8), TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            badgeTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.Stretch((RectTransform)badgeTxt.transform, 4f, 1f, 4f, 1f);
            UiKit.AddOutline(badgeTxt, UiTheme.Hex(0x2A0804, 0.92f), 1.6f);

            // 下方居中 1~2 行均衡短标题（智能 2+3 / 3+3 断行，杜绝孤儿字与撑破 148px 竖坞）
            var titleTxt = UiKit.CreateText("GameTitle", cardRt, "精品\n推荐", 30, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
            titleTxt.lineSpacing = 1.06f;
            UiKit.AnchorBottom((RectTransform)titleTxt.transform, 10f, CrossPromoCardW - 14f, 78f);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x041016, 0.96f), 2.0f);

            // 右上角红点微徽标（对齐右翼侧坞红点规格）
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
            string s = string.IsNullOrWhiteSpace(raw) ? "新作" : raw.Trim();
            if (s.StartsWith("★", StringComparison.Ordinal)) s = s.Substring(1).Trim();
            if (s.Contains("新作")) return "新作";
            if (s.Contains("新游")) return "新游";
            return s.Length > 2 ? s.Substring(s.Length - 2, 2) : s;
        }

        private static string FormatCompactTitle(string raw)
        {
            string s = string.IsNullOrWhiteSpace(raw) ? "精品推荐" : raw.Trim();
            char[] seps = { '·', '・', '—', '-', '：', ':', '｜', '|', ' ' };
            int idx = s.IndexOfAny(seps);
            if (idx >= 2 && idx <= 6) s = s.Substring(0, idx);

            if (s.Length <= 3) return s;
            if (s.Length == 4) return s.Substring(0, 2) + "\n" + s.Substring(2, 2);
            if (s.Length == 5) return s.Substring(0, 2) + "\n" + s.Substring(2, 3);
            return s.Substring(0, 3) + "\n" + s.Substring(3, Math.Min(3, s.Length - 3));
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
