using System;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠商店页（1:1 逐像素复刻 src/scenes/ShopScene.ts + ShopInfoPopup.ts + skinShowcase.ts）：
    /// - 全屏等比 Cover 商铺内景（scene_shop.jpg），无顶栏标题匾（顶区直接对齐货币胶囊 + 提示条，货架更靠上）
    /// - 左侧竖排短 Tab 栈（shop_tab_on/off.png 整图拉伸 132×138 + 图标 + 书法标签：碎片 / 印记 / 外观）
    /// - 右侧货架全区支持顺滑拖拽与滚轮（零水平溢出、零塌陷、防滑动误触点击）：
    ///   - 碎片页：2 列 shop_card_panel 九宫格卡（通用碎片 + 按养成排序的已拥有灵宠，立绘/稀有度/属性珠/名/深色定位胶囊/持有量/买钮）
    ///   - 印记页：单列日限宽行（登塔印记兑换）
    ///   - 外观页：通栏限定卡（左动态月夜舞台 + 红金限定标 + 点击看大图，右皮肤名 + 原貌→外观对照 + 灵玉/广告双路径）
    /// - 1:1 ShopInfoPopup 轻说明浮层（双金框奶油底 + 大立绘 + 菱形分隔线 + 主动技说明）与全屏 SkinPreviewOverlay
    /// </summary>
    public sealed class ShopView : MonoBehaviour
    {
        private const float SidebarW = 161f;     // 112 * 1.44
        private const float ContentPadX = 17f;   // 12 * 1.44
        private const float ContentLeft = SidebarW + ContentPadX; // 178
        private const float ContentRight = ContentPadX;           // 17
        private const float ContentW = PortraitViewport.DesignW - ContentLeft - ContentRight; // 885
        private const float ContentCenterOffset = (ContentLeft + ContentW * 0.5f) - PortraitViewport.DesignW * 0.5f; // +80.5

        private IAppRouter _router;
        private string _tab = "shard"; // shard | honor | skin (accepts "lingyu" alias)
        private Action _onBack;
        private RectTransform _popupLayer;
        private bool _skinAdBusy;

        public void Init(IAppRouter router, string initialTab = "shard", Action onBack = null)
        {
            _router = router;
            _tab = NormalizeTab(initialTab);
            _onBack = onBack;
            BuildScene();
        }

        public void Refresh() => BuildScene();

        private static string NormalizeTab(string tab)
        {
            if (tab == "honor") return "honor";
            if (tab == "skin" || tab == "lingyu") return "skin";
            return "shard";
        }

        private void BuildScene()
        {
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);

            var pd = PlayerData.Instance;
            float topSafe = PortraitViewport.TopSafeInsetDesign;

            // 1. 等比 Cover 背景
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_shop.jpg");

            // 2. 顶栏丝滑羽化墨青幕 + 青玉返回钮 + 居中「珍宝阁」名匾 + 右侧货币胶囊
            float headerY = topSafe + 68f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x0A1B23, 0.56f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 132f);

            UiKit.CreateBackButton(root, () =>
            {
                if (_onBack != null) _onBack();
                else _router.OpenHome();
            }, headerY);

            var plaque = UiKit.CreateNamePlaque("ShopTitle", root, "珍宝阁", plate: "scene", width: 380f, height: 94f, fontSize: 38);
            UiKit.AnchorTop(plaque, headerY - 47f, 380f, 94f, -34f);

            BuildTopCoinPill(root, headerY, pd);

            float hintCenterY = headerY + 64f;
            string hintText = _tab == "honor"
                ? "◆  登塔印记兑换资源  ◆"
                : (_tab == "skin" ? "◆  限定外观 · 点立绘看大图  ◆" : "◆  灵宠币兑换定向碎片  ◆");
            var hint = UiKit.CreateText("ShopHint", root, hintText, 24, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)hint.transform, hintCenterY - 18f, ContentW, 36f, ContentCenterOffset);
            UiKit.AddOutline(hint, UiTheme.Hex(0x091A22, 0.92f), 1.8f);

            float listTop = Mathf.Max(hintCenterY + 36f, topSafe + 184f);

            // 3. 左侧竖排短 Tab 栈（shop_tab_on/off 132×138 整图拉伸，绝不压成细条）
            BuildSidebar(root, listTop);

            // 4. 右侧滚动货架区
            if (_tab == "shard") BuildShardGrid(root, listTop);
            else if (_tab == "honor") BuildHonorList(root, listTop);
            else BuildSkinShelf(root, listTop);

            // 5. 说明浮层 / 全屏外观预览层
            _popupLayer = UiKit.CreateRect("ShopPopup", root);
            UiKit.Stretch(_popupLayer);
            _popupLayer.gameObject.SetActive(false);
        }

        private void BuildTopCoinPill(RectTransform root, float centerY, PlayerData pd)
        {
            string iconPath = _tab == "honor"
                ? "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png"
                : (_tab == "skin" ? "images/ui/icon/currency_lingyu.png" : "images/ui/icon/currency_coin.png");
            string valStr = _tab == "honor"
                ? pd.Raw.Tower.Coins.ToString()
                : (_tab == "skin" ? ChromeWidgets.FormatNum(pd.Lingyu) : ChromeWidgets.FormatNum(pd.Coins));
            string srcKey = _tab == "honor" ? "tower" : (_tab == "skin" ? "lingyu" : "coin");

            const float pillH = 62f;
            float pillW = Mathf.Clamp(valStr.Length * 22f + 132f, 204f, 248f);

            var pill = UiKit.CreateSpriteImage("CoinPill", root, "subpackages/pkg-shop/images/ui/shop/shop_coin_pill.png", preserveAspect: false, raycast: true, sliced: true);
            var prt = UiKit.AnchorTopRight((RectTransform)pill.transform, 24f, centerY - pillH * 0.5f, pillW, pillH);

            var ic = UiKit.CreateSpriteImage("Ic", prt, iconPath, preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)ic.transform, 14f, (pillH - 42f) * 0.5f, 42f, 42f);

            var txt = UiKit.CreateText("Val", prt, valStr, 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)txt.transform, 58f, 4f, 16f, 4f);

            var b = pill.gameObject.AddComponent<Button>();
            b.targetGraphic = pill;
            b.transition = Selectable.Transition.None;
            pill.gameObject.AddComponent<PressScaleFeedback>();
            b.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.72f);
                _router.OpenOverlay(OverlayKind.CurrencySource, srcKey);
            });
        }

        private void BuildSidebar(RectTransform root, float listTop)
        {
            const float tabW = 132f;   // (112 - 20) * 1.44
            const float tabH = 138f;   // 96 * 1.44
            const float tabGap = 18f;  // 12 * 1.44
            const float tabX = (SidebarW - tabW) * 0.5f; // 14.5

            var tabs = new (string id, string label, string icon)[]
            {
                ("shard", "碎片", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_shard.png"),
                ("honor", "印记", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_honor.png"),
                ("skin", "外观", "subpackages/pkg-shop/images/ui/shop/shop_tab_icon_lingyu.png"),
            };

            float y = listTop + 6f;
            for (int i = 0; i < tabs.Length; i++)
            {
                var t = tabs[i];
                bool selected = _tab == t.id;
                string bgPath = selected
                    ? "subpackages/pkg-shop/images/ui/shop/shop_tab_on.png"
                    : "subpackages/pkg-shop/images/ui/shop/shop_tab_off.png";

                // 使用九宫格切边保四角云纹 1:1 清晰不压扁
                var btn = UiKit.CreateSpriteButton($"Tab_{t.id}", root, bgPath, () =>
                {
                    if (_tab == t.id) return;
                    _tab = t.id;
                    AudioManager.PlayUiTab();
                    BuildScene();
                }, sliced: true, preserveAspect: false, playSfx: false);
                var trt = UiKit.AnchorTopLeft((RectTransform)btn.transform, tabX, y, tabW, tabH);
                UiKit.ApplySmartNineSlice(btn.targetGraphic as Image, tabH, tabW);

                var ic = UiKit.CreateSpriteImage("Ic", trt, t.icon, preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 18f, 54f, 54f);

                // 新版翡翠玉/深墨玉页签均配高对比暖白字 + 深墨描边 (WCAG CR > 6.5)
                var lbl = UiKit.CreateText("L", trt, t.label, 28,
                    selected ? UiTheme.Hex(0xFFFBF0) : UiTheme.NavText, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
                UiKit.AnchorCenter((RectTransform)lbl.transform, 0f, -38f, tabW - 12f, 38f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x0B1E24), 2.0f);

                y += tabH + tabGap;
            }
        }

        // ═══════════ 碎片页（2 列 shop_card_panel，严格对齐 ShopScene._buildShardGrid） ═══════════

        private void BuildShardGrid(RectTransform root, float listTop)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var shop = db.Root.Economy.Shop;

            const float gapX = 20f;
            const float gapY = 20f;
            float cardW = Mathf.Floor((ContentW - gapX) / 2f); // 432
            const float cardH = 386f; // 268 * 1.44

            var (sr, _, contentRt) = UiKit.CreateGridScrollView(
                "ShardScroll",
                root,
                left: ContentLeft,
                bottom: 24f,
                right: ContentRight,
                top: listTop,
                columns: 2,
                cellSize: new Vector2(cardW, cardH),
                spacing: new Vector2(gapX, gapY),
                padding: new RectOffset(0, 0, 4, 40));

            // 第 1 格：通用碎片
            BuildUniversalCard(contentRt, cardW, cardH, shop, pd);

            // 其余格：已拥有灵宠按养成顺序排列（星 → 级 → 稀有度 → id）
            var pets = new List<PetDef>();
            var owned = pd.OwnedPetIds;
            for (int i = 0; i < owned.Count; i++)
            {
                var p = db.GetPet(owned[i]);
                if (p != null) pets.Add(p);
            }
            pets.Sort((a, b) =>
            {
                int sA = pd.PetStar(a.Id), sB = pd.PetStar(b.Id);
                if (sA != sB) return sB.CompareTo(sA);
                int lA = pd.PetLevel(a.Id), lB = pd.PetLevel(b.Id);
                if (lA != lB) return lB.CompareTo(lA);
                if (a.Rarity != b.Rarity) return b.Rarity.CompareTo(a.Rarity);
                return string.CompareOrdinal(a.Id, b.Id);
            });

            for (int i = 0; i < pets.Count; i++)
            {
                BuildPetShardCard(contentRt, pets[i], cardW, cardH, shop, pd);
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        private void BuildUniversalCard(RectTransform parent, float cardW, float cardH, ShopEconomyConfig shop, PlayerData pd)
        {
            var card = UiKit.CreateSpriteImage("UnivCard", parent, "subpackages/pkg-shop/images/ui/shop/shop_card_panel.png", preserveAspect: false, raycast: true, sliced: true);
            var crt = (RectTransform)card.transform;

            // 上半区点击弹 1:1 通用碎片说明浮层（防拖动误触）
            UiKit.AttachScrollSafeClick(card.gameObject, ShowUniversalInfoPopup, pressScale: false);

            var ic = UiKit.CreateSpriteImage("Ic", crt, "images/ui/icon/currency_shard.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)ic.transform, 32f, 138f, 138f);

            var name = UiKit.CreateText("Nm", crt, "通用碎片", 33, UiTheme.TextMain, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)name.transform, 192f, cardW - 36f, 44f);

            var sub = UiKit.CreateText("Sub", crt, $"持有 {pd.UniversalShards} · ×{shop.UniversalPackSize}", 23, UiTheme.Hex(0x7A4B08), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 240f, cardW - 36f, 32f);

            int cost = shop.UniversalPackCost;
            BuildCardBuyButton(crt, "images/ui/icon/currency_coin.png", cost.ToString(), pd.Coins >= cost, () =>
            {
                if (!pd.BuyUniversalShardPack())
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("灵宠币不足");
                    return;
                }
                AudioManager.PlaySfx("shop_purchase", 0.85f);
                UiKit.ShowToast($"通用碎片 +{shop.UniversalPackSize}");
                BuildScene();
            });
        }

        private void BuildPetShardCard(RectTransform parent, PetDef pet, float cardW, float cardH, ShopEconomyConfig shop, PlayerData pd)
        {
            int cost = shop.ShardPackCost != null && shop.ShardPackCost.TryGetValue(pet.Rarity.ToString(), out int c) ? c : 600;
            int shards = pd.PetShards(pet.Id);
            var need = pd.StarUpCost(pet.Id);
            string subStr = need.HasValue ? $"持有 {shards}/{need.Value} · ×{shop.PackSize}" : $"持有 {shards} · 满星";
            bool enoughForStar = need.HasValue && shards >= need.Value;

            var card = UiKit.CreateSpriteImage($"Shard_{pet.Id}", parent, "subpackages/pkg-shop/images/ui/shop/shop_card_panel.png", preserveAspect: false, raycast: true, sliced: true);
            var crt = (RectTransform)card.transform;

            var capPet = pet;
            UiKit.AttachScrollSafeClick(card.gameObject, () => ShowPetInfoPopup(capPet), pressScale: false);

            // 居中立绘头像（160×160）+ 头像左上角稀有度徽章（对齐 ShopScene._buildPetCard）
            const float avSize = 154f;
            const float avTop = 26f;
            var av = UiKit.CreateSpriteImage("Av", crt, AssetLoader.PetAvatarPath(pet.Id, 1, pd.EquippedSkinOf(pet.Id)), preserveAspect: true);
            UiKit.AnchorTop((RectTransform)av.transform, avTop, avSize, avSize);

            float avLeft = (cardW - avSize) * 0.5f;
            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 52f);
            UiKit.AnchorTopLeft(rb, avLeft - 4f, avTop - 4f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 名字行：属性珠 + 书法灵宠名居中
            string dispName = pet.Name ?? pet.Id;
            if (dispName.Length > 5) dispName = dispName.Substring(0, 5) + "…";
            float nameEstW = dispName.Length * 31f;
            float rowW = 30f + 8f + nameEstW;
            var nameRow = UiKit.CreateRect("NameRow", crt);
            UiKit.AnchorTop(nameRow, 186f, Mathf.Min(cardW - 32f, rowW), 38f);
            var orb = UiKit.CreateSpriteImage("Orb", nameRow, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, 0f, 5f, 28f, 28f);
            var nm = UiKit.CreateText("Nm", nameRow, dispName, 31, UiTheme.TextMain, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)nm.transform, 34f, 0f, nameRow.sizeDelta.x - 34f, 38f);

            // 定位深色宝石胶囊（在名与碎片之间，不压立绘）
            var roleBadge = UiKit.CreateRoleBadge(crt, pet.Role, height: 34f, fontSize: 19);
            UiKit.AnchorTop(roleBadge, 228f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            // 碎片持有进度（深古铜金高亮，温润玉瓷底上 CR > 6.2）
            var sub = UiKit.CreateText("Sub", crt, subStr, 22,
                enoughForStar ? UiTheme.Hex(0x7A4B08) : UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, 266f, cardW - 28f, 30f);

            string capId = pet.Id;
            BuildCardBuyButton(crt, "images/ui/icon/currency_coin.png", cost.ToString(), pd.Coins >= cost, () =>
            {
                if (!pd.BuyPetShardPack(capId))
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast("灵宠币不足");
                    return;
                }
                AudioManager.PlaySfx("shop_purchase", 0.85f);
                SceneFx.SpawnSparkBurst((RectTransform)transform, Vector2.zero, UiTheme.Gold, 12);
                UiKit.ShowToast($"{capPet.Name} +{shop.PackSize} 碎片");
                BuildScene();
            });
        }

        /// <summary>1:1 复刻 ShopScene.makeCardBuyButton（shop_buy_panel.png 九宫格，滑列表零卡顿，禁态依然清晰可读）。</summary>
        private static void BuildCardBuyButton(
            RectTransform cardRt,
            string iconPath,
            string priceText,
            bool enabled,
            Action onClick,
            float bottomOffset = 24f,
            float width = 228f,
            float height = 66f,
            bool isLabelOnly = false)
        {
            var bg = UiKit.CreateSpriteImage("BuyBtn", cardRt, "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png", preserveAspect: false, raycast: true, sliced: true);
            bg.color = enabled ? Color.white : new Color(0.86f, 0.83f, 0.78f, 0.62f);
            var brt = UiKit.AnchorBottom((RectTransform)bg.transform, bottomOffset, width, height);

            Color ink = enabled ? UiTheme.Hex(0xFFFBF0) : UiTheme.Hex(0xD2D8D8);
            if (isLabelOnly || string.IsNullOrEmpty(iconPath))
            {
                var lbl = UiKit.CreateText("Lbl", brt, priceText, 27, ink, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform, 14f, 4f, 14f, 4f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x3E2204, 0.90f), 1.6f);
            }
            else
            {
                var ic = UiKit.CreateSpriteImage("Ic", brt, iconPath, preserveAspect: true);
                ic.color = enabled ? Color.white : new Color(1f, 1f, 1f, 0.65f);
                UiKit.AnchorCenter((RectTransform)ic.transform, -width * 0.22f, 0f, 34f, 34f);

                var lbl = UiKit.CreateText("Lbl", brt, priceText, 27, ink, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform, 52f, 4f, 18f, 4f);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x3C140A, 0.88f), 1.6f);
            }

            UiKit.AttachScrollSafeClick(bg.gameObject, onClick, pressScale: enabled, playSfx: false);
        }

        // ═══════════ 印记页（单列三档日限，1:1 对齐 ShopScene._buildHonorList） ═══════════

        private void BuildHonorList(RectTransform root, float listTop)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var exchanges = db.Root.Tower?.Exchanges;

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "HonorScroll",
                root,
                left: ContentLeft,
                bottom: 24f,
                right: ContentRight,
                top: listTop,
                spacing: 20f,
                padding: new RectOffset(0, 0, 4, 40));

            if (exchanges != null)
            {
                for (int i = 0; i < exchanges.Count; i++)
                {
                    var ex = exchanges[i];
                    int used = pd.TowerExchangeUsedToday(ex.Id);
                    int left = Math.Max(0, ex.DailyLimit - used);
                    bool canBuy = left > 0 && pd.Raw.Tower.Coins >= ex.Cost;

                    var row = UiKit.CreateSpriteImage($"Honor_{ex.Id}", contentRt, "subpackages/pkg-shop/images/ui/shop/shop_card_panel.png", preserveAspect: false, raycast: false, sliced: true);
                    UiKit.SetLayoutHeight(row, 214f);
                    var rrt = (RectTransform)row.transform;

                    string amountStr = ex.Reward?.Lingyu > 0 ? $"灵玉 ×{ex.Reward.Lingyu}"
                        : (ex.Reward?.Universal > 0 ? $"通用碎片 ×{ex.Reward.Universal}" : $"灵宠币 ×{ex.Reward?.Coins ?? 0}");
                    string rewIcon = ex.Reward?.Lingyu > 0 ? "images/ui/icon/currency_lingyu.png"
                        : (ex.Reward?.Universal > 0 ? "images/ui/icon/currency_shard.png" : "images/ui/icon/currency_coin.png");

                    var ic = UiKit.CreateSpriteImage("Ic", rrt, rewIcon, preserveAspect: true);
                    UiKit.AnchorTopLeft((RectTransform)ic.transform, 38f, 55f, 102f, 102f);

                    var name = UiKit.CreateText("Name", rrt, amountStr, 35, UiTheme.TextMain, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                    UiKit.AnchorTopLeft((RectTransform)name.transform, 160f, 52f, 430f, 48f);

                    var lim = UiKit.CreateText("Lim", rrt, $"今日剩余 {left}/{ex.DailyLimit}", 24, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)lim.transform, 160f, 114f, 380f, 36f);

                    string capId = ex.Id;
                    var buyBg = UiKit.CreateSpriteImage("BuyBtn", rrt, "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png", preserveAspect: false, raycast: true, sliced: true);
                    buyBg.color = canBuy ? Color.white : new Color(0.86f, 0.83f, 0.78f, 0.62f);
                    var brt = UiKit.AnchorTopRight((RectTransform)buyBg.transform, 36f, 70f, 214f, 74f);
                    var seal = UiKit.CreateSpriteImage("Seal", brt, "subpackages/pkg-scene/images/ui/tower/tower_currency_seal.png", preserveAspect: true);
                    seal.color = canBuy ? Color.white : new Color(1f, 1f, 1f, 0.65f);
                    UiKit.AnchorCenter((RectTransform)seal.transform, -56f, 0f, 38f, 38f);
                    var cTxt = UiKit.CreateText("C", brt, left > 0 ? ex.Cost.ToString() : "已售罄", 28,
                        canBuy ? UiTheme.Hex(0xFFFBF0) : UiTheme.Hex(0xD2D8D8), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)cTxt.transform, 52f, 4f, 16f, 4f);
                    UiKit.AddOutline(cTxt, UiTheme.Hex(0x3C140A, 0.88f), 1.6f);

                    UiKit.AttachScrollSafeClick(buyBg.gameObject, () =>
                    {
                        if (left <= 0) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("今日兑换次数已用完"); return; }
                        if (!pd.BuyTowerExchange(capId)) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("登塔印记不足"); return; }
                        Backend.AnalyticsService.Instance.TrackTowerExchange(capId, ex.Cost);
                        AudioManager.PlaySfx("shop_purchase", 0.85f);
                        UiKit.ShowToast($"兑换成功 · {amountStr}");
                        BuildScene();
                    }, pressScale: canBuy, playSfx: false);
                }
            }

            // 底部玩家引导卡：填补列表下方视觉留白，并给足通天塔印记获取闭环入口
            var tipCard = UiKit.CreateRoundedPanel("HonorTipCard", contentRt, UiTheme.Hex(0xFFF6E4, 0.90f), UiTheme.PanelBorderSoft, 22, 2.4f);
            UiKit.SetLayoutHeight(tipCard, 136f);
            var htrt = (RectTransform)tipCard.transform;
            var hTitle = UiKit.CreateText("T", htrt, "每日 0 点刷新限购 · 登塔越高印记越丰厚", 26, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 28f, 22f, 560f, 40f);
            var hSub = UiKit.CreateText("S", htrt, $"当前最高记录：第 {pd.Raw.Tower.BestFloor} 层", 23, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)hSub.transform, 28f, 22f, 480f, 36f);

            var goTower = UiKit.CreatePill("GoTowerBtn", htrt, UiTheme.Hex(0xE8B84B), UiTheme.Hex(0x9A6A16), 2.2f, raycast: true);
            var gtrt = UiKit.AnchorTopRight((RectTransform)goTower.transform, 24f, 36f, 196f, 64f);
            var gtLbl = UiKit.CreateText("L", gtrt, "前往登塔 ›", 25, UiTheme.Hex(0x4A2406), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)gtLbl.transform);
            UiKit.AttachScrollSafeClick(goTower.gameObject, () => _router.OpenTower(), pressScale: true);

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        // ═══════════ 外观页（通栏月夜舞台限定卡，1:1 对齐 ShopScene._buildSkinShelf） ═══════════

        private void BuildSkinShelf(RectTransform root, float listTop)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var skins = db.Root.PetSkins;
            int adCost = Math.Max(1, db.Root.Defaults.SkinAdCost);

            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "SkinScroll",
                root,
                left: ContentLeft,
                bottom: 24f,
                right: ContentRight,
                top: listTop,
                spacing: 20f,
                padding: new RectOffset(0, 0, 4, 40));

            if (skins != null)
            {
                for (int i = 0; i < skins.Count; i++)
                {
                    var sk = skins[i];
                    var pet = db.GetPet(sk.PetId);
                    if (pet == null) continue;
                    BuildSkinCard(contentRt, sk, pet, adCost, pd);
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);
        }

        private void BuildSkinCard(RectTransform parent, PetSkinDef sk, PetDef pet, int adCost, PlayerData pd)
        {
            const float cardH = 604f; // 420 * 1.44
            const float pad = 26f;
            const float stageW = 340f; // 236 * 1.44
            const float stageH = cardH - pad * 2f; // 552

            bool owned = pd.IsSkinOwned(sk.Id);
            bool equipped = pd.EquippedSkinOf(sk.PetId) == sk.Id;
            int adDone = pd.SkinAdWatchedCount(sk.Id);

            var card = UiKit.CreateSpriteImage($"Skin_{sk.Id}", parent, "subpackages/pkg-shop/images/ui/shop/shop_card_panel.png", preserveAspect: false, raycast: false, sliced: true);
            UiKit.SetLayoutHeight(card, cardH);
            var crt = (RectTransform)card.transform;

            // 左侧动态月夜舞台（makeMoonStage）
            var (stageRoot, artRoot) = UiKit.CreateMoonStage(crt, stageW, stageH, radius: 30, rich: false);
            UiKit.AnchorTopLeft(stageRoot, pad, pad, stageW, stageH);

            string bodyPath = AssetLoader.PetShowcasePath(sk.PetId, 1, sk.Id);
            var body = UiKit.CreateSpriteImage("Body", artRoot, bodyPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)body.transform, 0f, -6f, stageW * 0.94f, stageH * 0.88f);

            var limTag = UiKit.CreateLimitedTag(stageRoot, "限定", 24);
            UiKit.AnchorTopLeft(limTag, 14f, 14f, limTag.sizeDelta.x, limTag.sizeDelta.y);

            var peekBg = UiKit.CreatePill("PeekBg", stageRoot, UiTheme.Hex(0x0B0F2A, 0.66f), Color.clear, 0f);
            var prt = UiKit.AnchorBottom((RectTransform)peekBg.transform, 18f, 174f, 40f);
            var peekTxt = UiKit.CreateText("T", prt, "点击看大图", 22, UiTheme.Hex(0xF5F1DC), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)peekTxt.transform);

            var stageHit = UiKit.CreateImage("StageHit", stageRoot, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)stageHit.transform);
            var capSk = sk;
            var capPet = pet;
            UiKit.AttachScrollSafeClick(stageHit.gameObject, () => ShowSkinFullscreenOverlay(capSk, capPet), pressScale: false);

            // 右侧信息栏
            float textX = pad + stageW + 28f;
            float colW = ContentW - textX - 28f;

            var title = UiKit.CreateText("Name", crt, sk.Name, 48, UiTheme.Hex(0x2F3768), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)title.transform, textX, 40f, colW, 56f);

            var orb = UiKit.CreateSpriteImage("Orb", crt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)orb.transform, textX, 108f, 32f, 32f);
            var who = UiKit.CreateText("Who", crt, pet.Name, 30, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)who.transform, textX + 40f, 104f, colW - 40f, 40f);

            var tagline = UiKit.CreateText("Tagline", crt, string.IsNullOrEmpty(sk.Tagline) ? (sk.Blurb ?? "限定外观") : sk.Tagline, 24, UiTheme.GoldDeep, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)tagline.transform, textX, 152f, colW, 34f);

            // 原貌 → 外观 两格对比（makeLookCompare）
            int baseStar = pd.IsOwned(pet.Id) ? pd.PetStar(pet.Id) : 1;
            BuildLookCompare(crt, textX + Mathf.Max(0f, (colW - 294f) * 0.5f), 202f,
                AssetLoader.PetBaseAvatarPath(pet.Id, baseStar),
                AssetLoader.PetAvatarPath(pet.Id, 1, sk.Id));

            // 说明文字
            string perksStr = owned
                ? (equipped ? "穿戴中 · 到灵宠页可换回原貌" : "已拥有 · 到灵宠页穿上")
                : $"{sk.PriceLingyu} 灵玉，或看 {adCost} 次广告\n只换外观，不影响战力";
            var perks = UiKit.CreateText("Perks", crt, perksStr, 22, UiTheme.TextSub, TextAnchor.UpperLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)perks.transform, textX, 390f, colW, 74f);

            // 底部支付 / 去更换行
            if (owned)
            {
                var btnBg = UiKit.CreateSpriteImage("GoEquip", crt, "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png", preserveAspect: false, raycast: true, sliced: true);
                var brt = UiKit.AnchorBottomLeft((RectTransform)btnBg.transform, textX + (colW - 246f) * 0.5f, 36f, 246f, 74f);
                var lbl = UiKit.CreateText("L", brt, "去更换", 28, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform);
                UiKit.AttachScrollSafeClick(btnBg.gameObject, () => OnSkinAction(capSk, capPet), pressScale: true);
            }
            else
            {
                float halfW = Mathf.Floor((colW - 14f) * 0.5f);
                // 灵玉购
                var lyBtn = UiKit.CreateSpriteImage("BuyLy", crt, "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png", preserveAspect: false, raycast: true, sliced: true);
                var lrt = UiKit.AnchorBottomLeft((RectTransform)lyBtn.transform, textX, 36f, halfW, 74f);
                var lic = UiKit.CreateSpriteImage("Ic", lrt, "images/ui/icon/currency_lingyu.png", preserveAspect: true);
                UiKit.AnchorCenter((RectTransform)lic.transform, -halfW * 0.22f, 0f, 36f, 36f);
                var ltxt = UiKit.CreateText("V", lrt, sk.PriceLingyu.ToString(), 27, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)ltxt.transform, 48f, 4f, 12f, 4f);
                UiKit.AttachScrollSafeClick(lyBtn.gameObject, () => OnSkinAction(capSk, capPet), pressScale: true, playSfx: false);

                // 广告换
                var adBtn = UiKit.CreateSpriteImage("BuyAd", crt, "subpackages/pkg-shop/images/ui/shop/shop_buy_panel.png", preserveAspect: false, raycast: true, sliced: true);
                var art = UiKit.AnchorBottomLeft((RectTransform)adBtn.transform, textX + halfW + 14f, 36f, halfW, 74f);
                var atxt = UiKit.CreateText("V", art, $"▶ 广告 {adDone}/{adCost}", 25, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)atxt.transform, 10f, 4f, 10f, 4f);
                UiKit.AddOutline(atxt, UiTheme.Hex(0x3C140A, 0.88f), 1.6f);
                UiKit.AttachScrollSafeClick(adBtn.gameObject, () => OnSkinAd(capSk, capPet, fromPreview: false), pressScale: true, playSfx: false);
            }
        }

        private static void BuildLookCompare(RectTransform parent, float x, float topY, string basePath, string skinPath)
        {
            const float tileSize = 112f;
            const float gap = 66f;

            var leftFrame = UiKit.CreateRoundedPanel("BaseTile", parent, UiTheme.Hex(0xFFF6E6), UiTheme.PanelBorderSoft, 18, 2.6f);
            var lrt = UiKit.AnchorTopLeft((RectTransform)leftFrame.transform, x, topY, tileSize, tileSize);
            var lAv = UiKit.CreateSpriteImage("Av", lrt, basePath, preserveAspect: true);
            UiKit.Stretch((RectTransform)lAv.transform, 6, 6, 6, 6);
            var l1 = UiKit.CreateText("L1", parent, "原貌", 22, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTopLeft((RectTransform)l1.transform, x, topY + tileSize + 6f, tileSize, 30f);

            var arrow = UiKit.CreateText("Arr", parent, "→", 36, UiTheme.Gold, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTopLeft((RectTransform)arrow.transform, x + tileSize, topY + (tileSize - 44f) * 0.5f, gap, 44f);

            var rightFrame = UiKit.CreateRoundedPanel("SkinTile", parent, UiTheme.Hex(0x1B2150), UiTheme.Hex(0xD7DEEF), 18, 3.6f);
            var rrt = UiKit.AnchorTopLeft((RectTransform)rightFrame.transform, x + tileSize + gap, topY, tileSize, tileSize);
            var rAv = UiKit.CreateSpriteImage("Av", rrt, skinPath, preserveAspect: true);
            UiKit.Stretch((RectTransform)rAv.transform, 6, 6, 6, 6);
            var l2 = UiKit.CreateText("L2", parent, "外观", 22, UiTheme.Hex(0x2F3768), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTopLeft((RectTransform)l2.transform, x + tileSize + gap, topY + tileSize + 6f, tileSize, 30f);
        }

        private void OnSkinAction(PetSkinDef sk, PetDef pet)
        {
            var pd = PlayerData.Instance;
            if (!pd.IsSkinOwned(sk.Id))
            {
                string r = pd.BuySkinWithLingyu(sk.Id);
                if (r != "ok")
                {
                    AudioManager.PlayErrorDenied();
                    if (r == "poor") UiKit.ShowToast($"灵玉不足，还差 {Math.Max(0, sk.PriceLingyu - pd.Lingyu)}");
                    else if (r == "need_pet") UiKit.ShowToast("先获得这只灵宠");
                    else UiKit.ShowToast("现在不能购买");
                    return;
                }
                Backend.AnalyticsService.Instance.TrackSkinBuy(sk.Id, sk.PriceLingyu, "lingyu", sk.PetId);
                AudioManager.PlaySfx("shop_purchase", 0.85f);
                UiKit.ShowToast($"获得外观 · {sk.Name}，已穿上");
                ClosePopup();
                BuildScene();
                ShowSkinFullscreenOverlay(sk, pet);
                return;
            }
            if (!pd.IsOwned(sk.PetId))
            {
                AudioManager.PlayErrorDenied();
                UiKit.ShowToast("先获得这只灵宠");
                return;
            }
            ClosePopup();
            _router.OpenPetDetail(sk.PetId, () => _router.OpenShop("skin", _onBack), preview: false);
        }

        private async void OnSkinAd(PetSkinDef sk, PetDef pet, bool fromPreview)
        {
            var pd = PlayerData.Instance;
            if (_skinAdBusy || pd.IsSkinOwned(sk.Id)) return;
            if (!pd.IsOwned(sk.PetId))
            {
                AudioManager.PlayErrorDenied();
                UiKit.ShowToast("先获得这只灵宠");
                return;
            }
            _skinAdBusy = true;
            try
            {
                var extra = new Dictionary<string, object> { ["skin_id"] = sk.Id, ["pet_id"] = sk.PetId };
                bool ok = await PlatformService.ShowPlacementRewardedAdAsync("skin_unlock", extra);
                if (this == null || !gameObject.activeInHierarchy) return;
                if (!ok) { UiKit.ShowToast("广告未看完"); return; }

                int adCost = Math.Max(1, BalanceDatabase.Instance.Root.Defaults.SkinAdCost);
                string r = pd.NoteSkinAdWatch(sk.Id);
                if (r == "progress")
                {
                    int done = pd.SkinAdWatchedCount(sk.Id);
                    UiKit.ShowToast($"已看 {done}/{adCost}，再看 {adCost - done} 次就获得");
                    ClosePopup();
                    BuildScene();
                    if (fromPreview) ShowSkinFullscreenOverlay(sk, pet);
                    return;
                }
                if (r != "owned")
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast(r == "need_pet" ? "先获得这只灵宠" : "现在不能兑换");
                    return;
                }
                Backend.AnalyticsService.Instance.TrackSkinBuy(sk.Id, 0, "ad", sk.PetId);
                AudioManager.PlaySfx("shop_purchase", 0.85f);
                UiKit.ShowToast($"获得外观 · {sk.Name}，已穿上");
                ClosePopup();
                BuildScene();
                ShowSkinFullscreenOverlay(sk, pet);
            }
            finally
            {
                _skinAdBusy = false;
            }
        }

        // ═══════════ 1:1 ShopInfoPopup（对齐 src/scenes/shop/ShopInfoPopup.ts） ═══════════

        private void ShowPetInfoPopup(PetDef pet)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            bool owned = pd.IsOwned(pet.Id);
            int lv = owned ? pd.PetLevel(pet.Id) : 1;
            int star = owned ? pd.PetStar(pet.Id) : 1;
            int shards = pd.PetShards(pet.Id);
            var skill = SkillEngine.SkillForPet(pet, star, lv, db);

            var crt = OpenInfoPopupShell();
            const float panelW = 806f;
            const float pad = 56f;
            const float heroW = 316f;
            const float heroH = 356f;

            // 顶区淡青远山雾底
            var wash = UiKit.CreateRoundedPanel("Wash", crt, UiTheme.Hex(0xDDE8E4, 0.42f), Color.clear, 24, 0f);
            UiKit.AnchorTop((RectTransform)wash.transform, 24f, panelW - 46f, heroH + 38f);

            var body = UiKit.CreateSpriteImage("Hero", crt, AssetLoader.PetShowcasePath(pet.Id, star, pd.EquippedSkinOf(pet.Id)), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)body.transform, pad, 48f, heroW, heroH);

            float infoX = pad + heroW + 26f;
            var name = UiKit.CreateText("Nm", crt, pet.Name, 58, UiTheme.Hex(0x4A3121), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)name.transform, infoX, 148f, panelW - infoX - 36f, 70f);

            // Rarity / Element / Role 三联小标签
            float px = infoX;
            px = AddInfoTagChip(crt, px, 246f, UiTheme.RarityCode(pet.Rarity), UiTheme.RarityColor(pet.Rarity));
            px = AddInfoTagChip(crt, px + 10f, 246f, BalanceDatabase.ElementName(pet.Element), UiTheme.Hex(0x5A9FD4));
            AddInfoTagChip(crt, px + 10f, 246f, db.GetRole(pet.Role)?.Name ?? pet.Role, UiTheme.Hex(0x5EB89A));

            // 菱形金分隔线
            float divY = 442f;
            var div = UiKit.CreateDiamondDivider(crt, panelW - pad * 2f);
            UiKit.AnchorTop(div, divY, div.sizeDelta.x, div.sizeDelta.y);

            // 主动技能区（全左对齐）
            var sec = UiKit.CreateText("Sec", crt, "主动技能", 36, UiTheme.Hex(0x4A3121), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)sec.transform, pad, divY + 34f, 260f, 44f);

            if (skill != null)
            {
                var skName = UiKit.CreateText("SkNm", crt, skill.Name, 42, UiTheme.Hex(0x4A3121), TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
                UiKit.AnchorTopLeft((RectTransform)skName.transform, pad, divY + 90f, 440f, 52f);

                var cdPill = UiKit.CreateRoundedPanel("Cd", crt, UiTheme.Hex(0xEFE0C4), UiTheme.Hex(0xC4A574), 10, 2f);
                var cdrt = UiKit.AnchorTopRight((RectTransform)cdPill.transform, pad, divY + 96f, 128f, 40f);
                var cdTxt = UiKit.CreateText("T", cdrt, $"CD {skill.Cd}", 23, UiTheme.Hex(0x4A3121), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)cdTxt.transform);

                var desc = UiKit.CreateText("Desc", crt, skill.Desc ?? "", 30, UiTheme.Hex(0x4A3121), TextAnchor.UpperLeft, false, false);
                UiKit.AnchorTopLeft((RectTransform)desc.transform, pad, divY + 154f, panelW - pad * 2f, 150f);
            }

            var starNeed = owned ? pd.StarUpCost(pet.Id) : null;
            string statusStr = starNeed.HasValue
                ? $"当前碎片 {shards}/{starNeed.Value} · 升星所需"
                : (owned ? $"当前碎片 {shards} · 已满星" : $"当前碎片 {shards} · 未拥有");
            var st = UiKit.CreateText("Status", crt, statusStr, 26, UiTheme.Hex(0xB37A4C), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)st.transform, 156f, panelW - pad * 2f, 38f);

            var ok = UiKit.CreateActionButton("GotIt", crt, "知道了", null, 460f, 100f, "cream", ClosePopup, fontSize: 44);
            UiKit.AnchorBottom((RectTransform)ok.transform, 38f, 460f, 100f);
        }

        private void ShowUniversalInfoPopup()
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var rates = db.Root.Economy.Universal.ExchangeRate;
            int r1 = rates != null && rates.TryGetValue("1", out int v1) ? v1 : 1;
            int r3 = rates != null && rates.TryGetValue("3", out int v3) ? v3 : 2;
            int r4 = rates != null && rates.TryGetValue("4", out int v4) ? v4 : 4;

            var crt = OpenInfoPopupShell();
            const float panelW = 806f;
            const float pad = 56f;

            var ic = UiKit.CreateSpriteImage("Ic", crt, "images/ui/icon/currency_shard.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)ic.transform, 78f, 184f, 184f);

            var name = UiKit.CreateText("Nm", crt, "通用碎片", 58, UiTheme.Hex(0x4A3121), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)name.transform, 282f, 520f, 70f);

            var div = UiKit.CreateDiamondDivider(crt, panelW - pad * 2f);
            UiKit.AnchorTop(div, 374f, div.sizeDelta.x, div.sizeDelta.y);

            var sec = UiKit.CreateText("Sec", crt, "用途说明", 36, UiTheme.Hex(0x4A3121), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)sec.transform, pad, 418f, 300f, 44f);

            var desc = UiKit.CreateText("Desc", crt,
                $"升星时可折算为任意已拥有灵宠的本体碎片。\n折算阶梯：R/SR ×{r1} · SSR ×{r3} · UR ×{r4}",
                31, UiTheme.Hex(0x4A3121), TextAnchor.UpperLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)desc.transform, pad, 476f, panelW - pad * 2f, 180f);

            var st = UiKit.CreateText("Status", crt, $"当前持有 {pd.UniversalShards}", 28, UiTheme.Hex(0xB37A4C), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)st.transform, 156f, panelW - pad * 2f, 40f);

            var ok = UiKit.CreateActionButton("GotIt", crt, "知道了", null, 460f, 100f, "cream", ClosePopup, fontSize: 44);
            UiKit.AnchorBottom((RectTransform)ok.transform, 38f, 460f, 100f);
        }

        private RectTransform OpenInfoPopupShell()
        {
            UiKit.ClearChildren(_popupLayer);
            _popupLayer.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _popupLayer, "", UiTheme.Hex(0x1A1410, 0.58f), Color.white, 24, ClosePopup);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 806f;
            const float panelH = 922f;
            var card = UiKit.CreateRoundedPanel("ShopInfoPanel", _popupLayer, UiTheme.Hex(0xF8F0E0), UiTheme.Hex(0xD4AF7A), 36, 5f, raycast: true, doubleBorder: true);
            return UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, panelW, panelH);
        }

        private static float AddInfoTagChip(RectTransform parent, float x, float y, string label, Color bg)
        {
            float w = Mathf.Max(64f, label.Length * 26f + 28f);
            var chip = UiKit.CreateRoundedPanel("Chip", parent, bg, new Color(bg.r * 0.7f, bg.g * 0.7f, bg.b * 0.7f, 1f), 10, 2f);
            var crt = UiKit.AnchorTopLeft((RectTransform)chip.transform, x, y, w, 40f);
            var t = UiKit.CreateText("T", crt, label, 22, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)t.transform);
            return x + w;
        }

        // ═══════════ 1:1 Fullscreen SkinPreviewOverlay（对齐 skinShowcase.ts） ═══════════

        private void ShowSkinFullscreenOverlay(PetSkinDef sk, PetDef pet)
        {
            UiKit.ClearChildren(_popupLayer);
            _popupLayer.gameObject.SetActive(true);

            var pd = PlayerData.Instance;
            int adCost = Math.Max(1, BalanceDatabase.Instance.Root.Defaults.SkinAdCost);
            bool owned = pd.IsSkinOwned(sk.Id);
            bool equipped = pd.EquippedSkinOf(sk.PetId) == sk.Id;
            int adDone = pd.SkinAdWatchedCount(sk.Id);
            float topSafe = PortraitViewport.TopSafeInsetDesign;
            Backend.AnalyticsService.Instance.TrackSkinPreview(sk.Id, sk.PetId, owned, "shop");

            var dim = UiKit.CreateButton("Dim", _popupLayer, "", UiTheme.Hex(0x0B0F2A, 0.94f), Color.white, 24, ClosePopup);
            UiKit.Stretch((RectTransform)dim.transform);

            float top = topSafe + 42f;
            var title = UiKit.CreateText("Title", _popupLayer, sk.Name, 66, UiTheme.Hex(0xF5F1DC), TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, top, 820f, 76f);
            UiKit.AddOutline(title, UiTheme.Hex(0x2F3768), 3f);

            var sub = UiKit.CreateText("Sub", _popupLayer, $"{pet.Name} · 限定外观", 32, UiTheme.Hex(0xBCD0FF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)sub.transform, top + 82f, 820f, 44f);

            // 右上白叉关闭钮
            var closeBtn = UiKit.CreateCloseButton(_popupLayer, ClosePopup);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 28f, top + 6f, 88f, 88f);
            foreach (var img in closeBtn.GetComponentsInChildren<Image>())
            {
                if (img.gameObject != closeBtn.gameObject) img.color = UiTheme.Hex(0xF5F1DC);
            }

            float stageTop = top + 142f;
            float stageW = 892f;
            float stageH = Mathf.Clamp(PortraitViewport.DesignH - stageTop - 284f, 680f, 1260f);
            var (stageRoot, artRoot) = UiKit.CreateMoonStage(_popupLayer, stageW, stageH, radius: 40, rich: true);
            UiKit.AnchorTop(stageRoot, stageTop, stageW, stageH);

            // 吸收舞台点击，避免误关全屏
            var absorb = UiKit.CreateImage("Absorb", stageRoot, new Color(0, 0, 0, 0), raycast: true);
            UiKit.Stretch((RectTransform)absorb.transform);

            string bodyPath = AssetLoader.PetShowcasePath(sk.PetId, 1, sk.Id);
            var art = UiKit.CreateSpriteImage("Art", artRoot, bodyPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)art.transform, 0f, -12f, stageW * 0.90f, stageH * 0.88f);

            float actionBottom = 112f;
            if (owned)
            {
                var btn = UiKit.CreateButton("EquipBtn", _popupLayer, "去更换", UiTheme.Hex(0xF0CF7A), UiTheme.Hex(0x2F3768), 38,
                    () => OnSkinAction(sk, pet), useTitleFont: true, addLabelOutline: false, cornerRadius: 50);
                UiKit.AnchorBottom((RectTransform)btn.transform, actionBottom, 420f, 102f);
            }
            else
            {
                var lyBtn = UiKit.CreateButton("PayLy", _popupLayer, $"灵玉 {sk.PriceLingyu}", UiTheme.Hex(0xF0CF7A), UiTheme.Hex(0x2F3768), 38,
                    () => OnSkinAction(sk, pet), useTitleFont: true, addLabelOutline: false, cornerRadius: 50);
                UiKit.AnchorBottom((RectTransform)lyBtn.transform, actionBottom, 340f, 102f, -186f);

                var adBtn = UiKit.CreateButton("PayAd", _popupLayer, $"▶ 广告 {adDone}/{adCost}", UiTheme.Hex(0x34437F), UiTheme.Hex(0xF5F1DC), 36,
                    () => OnSkinAd(sk, pet, fromPreview: true), useTitleFont: true, addLabelOutline: true, cornerRadius: 50);
                UiKit.AnchorBottom((RectTransform)adBtn.transform, actionBottom, 340f, 102f, 186f);
            }

            string noteStr = owned
                ? (equipped ? "穿戴中 · 点「去更换」可换回原貌" : "已拥有 · 点「去更换」穿上")
                : $"{sk.PriceLingyu} 灵玉，或看 {adCost} 次广告 · 只换外观，不影响战力";
            var note = UiKit.CreateText("Note", _popupLayer, noteStr, 26, UiTheme.Hex(0xBCD0FF), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)note.transform, 42f, 920f, 44f);
        }

        private void ClosePopup()
        {
            if (_popupLayer != null) _popupLayer.gameObject.SetActive(false);
        }
    }
}
