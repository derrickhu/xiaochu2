using System;
using PetTower.Backend;
using PetTower.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 工作室 15 游矩阵远端热更互推弹窗（纯 uGUI 青玉鎏金 × 宣白玉瓷风，零外部贴图依赖）：
    /// - 展示远端配置的 badge_text、title、subtitle 与可选专属口令框（仅 gift_code 非空时显示）；
    /// - 点击「立即免费试玩」上报 cross_promo_click、自动复制口令（若有）并调用微信 NavigateToMiniProgram 直跳。
    /// </summary>
    public sealed class CrossPromoPanel : MonoBehaviour
    {
        private const float PanelW = 880f;
        private const float InnerW = 804f;

        private GameObject _rootGo;

        public static CrossPromoPanel Show(RectTransform layer, MatrixCrossPromoRule rule)
        {
            RectTransform targetLayer = layer != null ? layer : PortraitViewport.OverlayLayer;
            if (targetLayer == null || rule == null) return null;

            Transform existing = targetLayer.Find("Overlay_CrossPromo");
            if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);

            AnalyticsService.Instance.TrackCrossPromoClick(rule.target_game_key, rule.slot, rule.creative_id, "open_modal");

            var go = new GameObject("Overlay_CrossPromo", typeof(RectTransform));
            go.transform.SetParent(targetLayer, false);
            var root = (RectTransform)go.transform;
            UiKit.Stretch(root);

            var panel = go.AddComponent<CrossPromoPanel>();
            panel._rootGo = go;
            panel.Build(root, rule);
            return panel;
        }

        private void Close()
        {
            if (_rootGo != null)
            {
                UnityEngine.Object.Destroy(_rootGo);
                _rootGo = null;
            }
        }

        private void Build(RectTransform root, MatrixCrossPromoRule rule)
        {
            string badgeText = string.IsNullOrWhiteSpace(rule.badge_text) ? "同厂新作" : rule.badge_text.Trim();
            string titleText = string.IsNullOrWhiteSpace(rule.title) ? "幸运呱同厂精品推荐" : rule.title.Trim();
            string subtitleText = string.IsNullOrWhiteSpace(rule.subtitle)
                ? "微信免下载秒开试玩，不占手机存储空间"
                : rule.subtitle.Trim();
            string giftCode = (rule.gift_code ?? "").Trim();
            bool hasGiftCode = !string.IsNullOrEmpty(giftCode);

            float panelH = hasGiftCode ? 814f : 624f;

            // 全屏暗幕，轻点外部关闭
            var scrim = UiKit.CreateButton("Scrim", root, "", UiTheme.Hex(0x051016, 0.78f), Color.white, 30, Close);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 主弹窗外壳（纯程序化 SDF 抗锯齿圆角双线金边，零外部贴图依赖）
            var card = UiKit.CreateRoundedPanel(
                "CrossPromoCard",
                root,
                UiTheme.PanelBg,
                UiTheme.ChampagneGold,
                radius: 30,
                borderWidth: 4.0f,
                raycast: true,
                doubleBorder: true);
            var cardRt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, PanelW, panelH);
            UiKit.AddShadow(card, new Color(0.02f, 0.06f, 0.09f, 0.62f), 0f, -12f);

            // 1. 顶部墨青鎏金标题横幅
            var headerBg = UiKit.CreateRoundedPanel(
                "HeaderBand",
                cardRt,
                UiTheme.ObsidianBg,
                UiTheme.ChampagneGold,
                radius: 26,
                borderWidth: 2.8f,
                raycast: false);
            var hdrRt = UiKit.AnchorTop((RectTransform)headerBg.transform, 14f, PanelW - 28f, 110f);

            var hdrGlow = UiKit.CreateImage("HeaderGlow", hdrRt, new Color(0.85f, 0.71f, 0.42f, 0.24f));
            hdrGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)hdrGlow.transform, 0f, 0f, 440f, 110f);

            var hdrTxt = UiKit.CreateText("BadgeTitle", hdrRt, $"★  {badgeText}  ★", 42, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)hdrTxt.transform, 108f, 6f, 108f, 6f);
            UiKit.AddOutline(hdrTxt, UiTheme.Hex(0x06141A), 2.4f);
            ApplyDynamicFont(hdrTxt, UiTheme.TitleFont);

            var closeBtn = UiKit.CreateCloseButton(cardRt, Close);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 22f, 26f, 84f, 84f);

            float y = 148f;

            // 2. 中部深青鎏金作品展示盒（title + subtitle）
            const float heroH = 248f;
            var heroBox = UiKit.CreateRoundedPanel(
                "HeroBox",
                cardRt,
                UiTheme.ObsidianCard,
                UiTheme.ChampagneGold,
                radius: 24,
                borderWidth: 2.6f,
                raycast: false);
            var heroRt = UiKit.AnchorTop((RectTransform)heroBox.transform, y, InnerW, heroH);

            var heroAura = UiKit.CreateImage("HeroAura", heroRt, new Color(0.24f, 0.79f, 0.65f, 0.18f));
            heroAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorCenter((RectTransform)heroAura.transform, 0f, 34f, 520f, 180f);

            var titleTxt = UiKit.CreateText("GameTitle", heroRt, titleText, 44, UiTheme.Hex(0xFFF9E6), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)titleTxt.transform, 26f, InnerW - 48f, 66f);
            UiKit.AddOutline(titleTxt, UiTheme.Hex(0x06161C), 2.4f);
            ApplyDynamicFont(titleTxt, UiTheme.TitleFont);

            var divider = UiKit.CreateImage("GoldDivider", heroRt, UiTheme.Hex(0xD9B66B, 0.56f));
            divider.sprite = UiKit.WhiteSprite;
            UiKit.AnchorTop((RectTransform)divider.transform, 104f, 420f, 2.5f);

            var subTxt = UiKit.CreateText("GameSubtitle", heroRt, subtitleText, 32, UiTheme.Hex(0xD6EAE6), TextAnchor.MiddleCenter, useTitleFont: false, bold: false);
            UiKit.AnchorTop((RectTransform)subTxt.transform, 122f, InnerW - 64f, 106f);
            subTxt.lineSpacing = 1.18f;
            ApplyDynamicFont(subTxt, UiTheme.MediumFont);

            y += heroH + 22f;

            // 3. 可选专属口令盒（仅 gift_code 非空时渲染）
            if (hasGiftCode)
            {
                const float codeBoxH = 168f;
                var codeBox = UiKit.CreateRoundedPanel(
                    "GiftCodeBox",
                    cardRt,
                    UiTheme.Hex(0xFBF0CA),
                    UiTheme.Gold,
                    radius: 22,
                    borderWidth: 2.6f,
                    raycast: false);
                var codeRt = UiKit.AnchorTop((RectTransform)codeBox.transform, y, InnerW, codeBoxH);

                var codeLabel = UiKit.CreateText("CodeLabel", codeRt, "◆ 老玩家专属口令 ◆", 30, UiTheme.TextSeal, TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
                UiKit.AnchorTop((RectTransform)codeLabel.transform, 14f, InnerW - 40f, 40f);

                var codePill = UiKit.CreatePill("CodePill", codeRt, UiTheme.ObsidianBg, UiTheme.ChampagneGold, 2.4f, raycast: true);
                var pillRt = UiKit.AnchorTop((RectTransform)codePill.transform, 60f, 440f, 54f);
                var codeVal = UiKit.CreateText("CodeVal", pillRt, giftCode, 36, UiTheme.Hex(0xFFE89E), TextAnchor.MiddleCenter, useTitleFont: false, bold: true);
                UiKit.Stretch((RectTransform)codeVal.transform, 18f, 2f, 18f, 2f);
                ApplyDynamicFont(codeVal, UiTheme.BodyFont);

                var copyBtn = codePill.gameObject.AddComponent<Button>();
                copyBtn.targetGraphic = codePill;
                copyBtn.transition = Selectable.Transition.None;
                codePill.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
                string capturedCode = giftCode;
                copyBtn.onClick.AddListener(() =>
                {
                    AudioManager.PlaySfx("ui_click", 0.72f);
                    PlatformService.CopyToClipboard(capturedCode);
                    UiKit.ShowToast($"已复制口令 {capturedCode}");
                });

                var codeHint = UiKit.CreateText("CodeHint", codeRt, "点击下方试玩自动复制口令，进游即可兑换", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, useTitleFont: false, bold: false);
                UiKit.AnchorBottom((RectTransform)codeHint.transform, 10f, InnerW - 36f, 40f);

                y += codeBoxH + 26f;
            }
            else
            {
                y += 6f;
            }

            // 4. 底部暖金大焦钮「立即免费试玩」
            const float ctaW = 560f;
            const float ctaH = 114f;
            var ctaGlow = UiKit.CreateImage("CtaGlow", cardRt, new Color(1.00f, 0.80f, 0.30f, 0.42f));
            ctaGlow.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTop((RectTransform)ctaGlow.transform, y - 16f, ctaW + 84f, ctaH + 34f);

            var ctaImg = UiKit.CreateRoundedPanel(
                "PlayCtaBtn",
                cardRt,
                UiTheme.Hex(0xD4841D),
                UiTheme.Hex(0xFFE79E),
                radius: 28,
                borderWidth: 3.2f,
                raycast: true,
                doubleBorder: true);
            var ctaRt = UiKit.AnchorTop((RectTransform)ctaImg.transform, y, ctaW, ctaH);
            UiKit.AddShadow(ctaImg, new Color(0.24f, 0.11f, 0.02f, 0.46f), 0f, -6f);

            var ctaTxt = UiKit.CreateText("CtaLabel", ctaRt, "立即免费试玩", 42, UiTheme.Hex(0xFFFDF5), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.Stretch((RectTransform)ctaTxt.transform, 24f, 4f, 24f, 4f);
            UiKit.AddOutline(ctaTxt, UiTheme.Hex(0x4E1F05), 2.6f);
            UiKit.AddShadow(ctaTxt, new Color(0f, 0f, 0f, 0.38f), 0f, -2f);

            var ctaBtn = ctaImg.gameObject.AddComponent<Button>();
            ctaBtn.targetGraphic = ctaImg;
            ctaBtn.transition = Selectable.Transition.None;
            ctaImg.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.95f;
            ctaBtn.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.82f);
                MatrixCrossPromoService.TriggerJump(rule, (ok, msg) =>
                {
                    if (!ok && (msg == null || msg.IndexOf("cancel", StringComparison.OrdinalIgnoreCase) < 0))
                    {
                        string tip = hasGiftCode
                            ? $"已复制口令 {giftCode}，微信搜一搜即可免费试玩"
                            : "微信搜一搜即可免费试玩同厂新作";
                        UiKit.ShowToast(tip);
                    }
                });
                Close();
            });

            // 5. 底部轻提示
            var footerTxt = UiKit.CreateText("FooterHint", cardRt, "微信免下载即点即玩 · 随时可切回本游戏", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, useTitleFont: false, bold: false);
            UiKit.AnchorBottom((RectTransform)footerTxt.transform, 24f, InnerW - 24f, 40f);
        }

        /// <summary>远端热更动态文本防缺字兜底：子集字体缺字时无缝切换至微信系统全字库。</summary>
        internal static void ApplyDynamicFont(Text txt, Font preferred)
        {
            if (txt == null) return;
            Font baseFont = preferred != null ? preferred : txt.font;
            string content = txt.text;
            if (baseFont == null || string.IsNullOrEmpty(content)) return;
            Font fallback = AssetLoader.WxFallbackFont;
            if (fallback == null) return;

            for (int i = 0; i < content.Length; i++)
            {
                char c = content[i];
                if (char.IsWhiteSpace(c)) continue;
                if (!baseFont.HasCharacter(c))
                {
                    txt.font = fallback;
                    return;
                }
            }
        }
    }
}
