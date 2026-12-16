using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Core;
using PetTower.Data;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 灵宠图鉴页（1:1 逐像素复刻 src/scenes/CodexScene.ts + codexCards.ts + codexSort.ts）：
    /// - 全屏等比 Cover 青绿祥云背景（scene_codex_cloud.jpg），无底栏
    /// - 顶部满宽祥云华盖（codex_header_canopy.png）+ 青玉返回钮 + 「灵宠」艺术字（codex_title_lingchong.png）+ 灵宠币/灵玉净字行
    /// - 中央奖励圆环（codex_reward_ring.png，展示 owned/total 如 5/100 + 奖励，待领叠 codex_claim_btn.png 领钮，点开 1:1 里程碑弹层）
    /// - 圆环下方左对齐横向筛选轨（codex_filter_rail.png：全部 / 已有 / 未获 + codex_filter_selected.png）
    /// - 全宽 3 列可顺滑拖拽滚动图鉴网格（cardW×cardH 1:1.28，含右下招募卡、深色宝石定位胶囊、Q 版五星、左上品质角标、右上属性珠、头像左下 Lv）
    /// - 点击下一只可招募灵宠弹出招募确认框；点击其它未获得灵宠提示 Boss 直得关卡或召唤获取；点击已拥有灵宠进详情页
    /// </summary>
    public sealed class CodexView : MonoBehaviour
    {
        private IAppRouter _router;
        private string _filter = "all"; // all | owned | locked
        private RectTransform _modalLayer;
        private ScrollRect _scrollRect;
        private Coroutine _gridBuildCo;
        private Dictionary<string, (string stageName, int chapter)> _bossDropMap;

        // 从图鉴进入灵宠详情再返回时一次性恢复筛选与滚动位置（顶部/底栏正常切换仍归顶）
        private static bool _hasPendingReturnScroll;
        private static string _pendingReturnFilter;
        private static float _pendingReturnScrollY;

        private void OnDestroy() => StopGridBuild();

        private void StopGridBuild()
        {
            if (_gridBuildCo != null)
            {
                StopCoroutine(_gridBuildCo);
                _gridBuildCo = null;
            }
        }

        public void Init(IAppRouter router)
        {
            _router = router;
            float? returnScrollY = null;
            if (_hasPendingReturnScroll)
            {
                _hasPendingReturnScroll = false;
                _filter = string.IsNullOrEmpty(_pendingReturnFilter) ? "all" : _pendingReturnFilter;
                returnScrollY = _pendingReturnScrollY;
            }
            else
            {
                _filter = "all";
            }
            BuildBossDropIndex();
            BuildScene(preserveScroll: false, explicitRestoreY: returnScrollY);
        }

        public void Refresh()
        {
            BuildBossDropIndex();
            BuildScene(preserveScroll: true);
        }

        private void BuildBossDropIndex()
        {
            if (_bossDropMap != null) return;
            _bossDropMap = new Dictionary<string, (string, int)>();
            var stages = BalanceDatabase.Instance?.Root?.Stages;
            if (stages == null) return;
            for (int i = 0; i < stages.Count; i++)
            {
                var st = stages[i];
                if (st?.Waves == null) continue;
                for (int j = 0; j < st.Waves.Count; j++)
                {
                    var w = st.Waves[j];
                    if (w != null && !string.IsNullOrEmpty(w.BossDropPetId))
                    {
                        if (!_bossDropMap.ContainsKey(w.BossDropPetId))
                        {
                            _bossDropMap[w.BossDropPetId] = (st.Name ?? st.Id, st.Chapter);
                        }
                    }
                }
            }
        }

        private void BuildScene(bool preserveScroll = true, float? explicitRestoreY = null)
        {
            float? restoreScrollY = explicitRestoreY ?? (preserveScroll ? UiKit.CaptureScrollY(_scrollRect) : null);
            _scrollRect = null;
            StopGridBuild();
            var root = (RectTransform)transform;
            UiKit.Stretch(root);
            UiKit.ClearChildren(root);
            AssetLoader.BeginSceneLoadEpoch();

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            float topSafe = PortraitViewport.TopSafeInsetDesign;

            // 1. 全屏等比 Style A 青绿云海背景
            UiKit.CreateCoverBackground("Bg", root, "subpackages/pkg-scene/images/bg/scene_codex_cloud.jpg");

            // 2. 顶栏丝滑羽化墨青氛围幕 + 青玉返回钮 + 居中墨玉鎏金「灵宠图鉴」名匾（彻底废除旧黄云华盖！）
            float headerY = topSafe + 68f;
            var topScrim = UiKit.CreateImage("HeaderScrim", root, UiTheme.Hex(0x0A1B23, 0.56f));
            topScrim.sprite = UiSprites.TopDownFadeGradient();
            UiKit.AnchorTop((RectTransform)topScrim.transform, 0f, PortraitViewport.DesignW, headerY + 180f);

            UiKit.CreateBackButton(root, () => _router.OpenHome(), headerY);

            var plaque = UiKit.CreateNamePlaque("CodexTitle", root, "灵宠图鉴", plate: "scene", width: 480f, height: 102f, fontSize: 42);
            UiKit.AnchorTop(plaque, headerY - 51f, 480f, 102f);

            // 3. 灵宠币 / 灵玉墨玉胶囊条 + 收集里程碑精工坞（位于 BackBtn 流苏下方 184px，零重叠）
            float stripTop = topSafe + 184f;
            BuildMilestoneAndResourceBar(root, stripTop, pd, db);

            // 4. 横向筛选轨（左对齐 3 列起点 x = 35）+ 右侧货币胶囊
            float tabCenterY = stripTop + 140f;
            BuildFilterTabs(root, tabCenterY);
            BuildHeaderResources(root, tabCenterY, pd);

            // 5. 全宽 3 列可滚动图鉴网格（新宝石丝绒收藏卡）
            float listTop = tabCenterY + 50f;
            BuildPetGrid(root, listTop, db, pd, restoreScrollY);

            // 7. 弹窗层（收集奖励 & 招募确认）
            _modalLayer = UiKit.CreateRect("CodexModal", root);
            UiKit.Stretch(_modalLayer);
            _modalLayer.gameObject.SetActive(false);
        }

        private void BuildHeaderResources(RectTransform root, float centerY, PlayerData pd)
        {
            var lyChip = ChromeWidgets.BuildCurrencyChip(root, "images/ui/icon/currency_lingyu.png",
                ChromeWidgets.FormatNum(pd.Lingyu), 210f, () => _router.OpenOverlay(OverlayKind.CurrencySource, "lingyu"), showPlus: true);
            UiKit.AnchorTopRight(lyChip, 35f, centerY - 32f, 210f, 64f);

            var coinChip = ChromeWidgets.BuildCurrencyChip(root, "images/ui/icon/currency_coin.png",
                ChromeWidgets.FormatNum(pd.Coins), 226f, () => _router.OpenOverlay(OverlayKind.CurrencySource, "coin"), showPlus: true);
            UiKit.AnchorTopRight(coinChip, 35f + 210f + 12f, centerY - 32f, 226f, 64f);
        }

        private void BuildMilestoneAndResourceBar(RectTransform root, float topY, PlayerData pd, BalanceDatabase db)
        {
            var (claimable, _, _) = pd.CodexMilestoneProgress();
            int owned = pd.CodexCount;
            int total = Math.Max(1, db.Root.Pets.Count);
            float ratio = Mathf.Clamp01((float)owned / total);

            var bar = UiKit.CreateRoundedPanel(
                "CodexMilestoneBar",
                root,
                new Color(UiTheme.ObsidianBg.r, UiTheme.ObsidianBg.g, UiTheme.ObsidianBg.b, 0.92f),
                UiTheme.ChampagneGold,
                22,
                2.4f,
                raycast: true);
            var brt = UiKit.AnchorTop((RectTransform)bar.transform, topY, 1010f, 96f);

            var b = bar.gameObject.AddComponent<Button>();
            b.targetGraphic = bar;
            b.transition = Selectable.Transition.None;
            bar.gameObject.AddComponent<PressScaleFeedback>();
            b.onClick.AddListener(() =>
            {
                AudioManager.PlaySfx("ui_click", 0.75f);
                ShowCodexRewardModal();
            });

            var title = UiKit.CreateText("MTitle", brt, $"◆ 图鉴收集进度   {owned} / {total}", 32, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)title.transform, 26f, 12f, 540f, 40f);

            // 翠玉进度条
            const float trackW = 674f;
            const float trackH = 14f;
            var track = UiKit.CreatePill("MTrack", brt, UiTheme.Hex(0x07141A, 0.96f), UiTheme.Hex(0x42706C, 0.80f), 1.4f);
            var trt = UiKit.AnchorBottomLeft((RectTransform)track.transform, 26f, 16f, trackW, trackH);
            if (ratio > 0.005f)
            {
                var fill = UiKit.CreatePill("MFill", trt, UiTheme.Hex(0x3EC498), Color.clear, 0f);
                var frt = (RectTransform)fill.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(Mathf.Max(trackH, trackW * ratio), trackH);
            }

            // 右侧收集奖励按钮（有可领奖励时亮起缎金 + 红点）
            bool hasClaim = claimable > 0;
            Color ctaFill = hasClaim ? UiTheme.Hex(0xD4A03E) : UiTheme.Hex(0x16423B);
            Color ctaRim = hasClaim ? UiTheme.Hex(0xFCE8AF) : UiTheme.ChampagneGold;
            Color ctaInk = hasClaim ? UiTheme.Hex(0x2E1904) : UiTheme.PlaqueGoldText;
            var ctaPill = UiKit.CreatePill("RewardCta", brt, ctaFill, ctaRim, 2.2f, raycast: true);
            var crt = UiKit.AnchorTopRight((RectTransform)ctaPill.transform, 18f, 17f, 240f, 62f);
            var ctaTxt = UiKit.CreateText("T", crt, hasClaim ? "领取灵玉 ›" : "收集奖励 ›", 30, ctaInk, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)ctaTxt.transform, 8, 2, 8, 2);

            if (hasClaim)
            {
                var dot = UiKit.CreateImage("Dot", crt, Color.white);
                dot.sprite = UiSprites.Circle(UiTheme.Hex(0xE85A4A), Color.white, 2.2f, 36);
                UiKit.AnchorTopRight((RectTransform)dot.transform, -4f, -4f, 22f, 22f);

                var cb = ctaPill.gameObject.AddComponent<Button>();
                cb.targetGraphic = ctaPill;
                cb.transition = Selectable.Transition.None;
                ctaPill.gameObject.AddComponent<PressScaleFeedback>();
                cb.onClick.AddListener(ClaimCodexRewards);
            }
        }

        private void BuildFilterTabs(RectTransform root, float centerY)
        {
            // 对齐 CodexScene._buildFilterTabs：横向三段底板左对齐 3 列起点（marginX = 35）
            const float railW = 490f;
            const float railH = 62f;
            const float railX = 35f;

            var rail = UiKit.CreateSpriteImage("FilterRail", root, "subpackages/pkg-scene/images/ui/codex/codex_filter_rail.png", preserveAspect: false, sliced: true);
            var rrt = UiKit.AnchorTopLeft((RectTransform)rail.transform, railX, centerY - railH * 0.5f, railW, railH);
            UiKit.ApplySmartNineSlice(rail, railH, railW);

            var tabs = new (string id, string label)[]
            {
                ("all", "全部"),
                ("owned", "已有"),
                ("locked", "未获"),
            };
            float segW = railW / tabs.Length;
            const float selPadX = 9f;
            const float selPadY = 6f;

            for (int i = 0; i < tabs.Length; i++)
            {
                string tid = tabs[i].id;
                bool selected = _filter == tid;

                var hit = UiKit.CreateImage($"Tab_{tid}", rrt, new Color(0, 0, 0, 0), raycast: true);
                var trt = UiKit.AnchorTopLeft((RectTransform)hit.transform, i * segW, 0f, segW, railH);

                if (selected)
                {
                    var selImg = UiKit.CreateSpriteImage("SelBg", trt, "subpackages/pkg-scene/images/ui/codex/codex_filter_selected.png", preserveAspect: false);
                    UiKit.Stretch((RectTransform)selImg.transform, selPadX, selPadY, selPadX, selPadY);
                }

                var lbl = UiKit.CreateText("L", trt, tabs[i].label, 35, selected ? UiTheme.Hex(0xFFFBF0) : UiTheme.NavText, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbl.transform);
                UiKit.AddOutline(lbl, UiTheme.Hex(0x0B1E24), 1.6f);

                var b = hit.gameObject.AddComponent<Button>();
                b.targetGraphic = hit;
                hit.gameObject.AddComponent<PressScaleFeedback>();
                b.transition = Selectable.Transition.None;
                b.onClick.AddListener(() =>
                {
                    if (_filter == tid) return;
                    AudioManager.PlayUiTab();
                    _filter = tid;
                    BuildScene(preserveScroll: false);
                });
            }
        }

        private void BuildPetGrid(RectTransform root, float topY, BalanceDatabase db, PlayerData pd, float? restoreScrollY = null)
        {
            // 对齐 CodexScene.petPoolGrid：1080 宽，marginX=35，3 列，cardGap=23，cardW=321，cardH=411（1:1.28）
            // 改用 O(1) 手动定位滚动容器 + 首帧 12 张首屏直出 + 剩余每帧 6 张渐进挂载，彻底消灭 100 卡单帧 ~1500 GO 布局重建卡顿！
            const float marginX = 35f;
            const float cardGap = 23f;
            const float cardW = 321f;
            const float cardH = 411f;
            const int cols = 3;
            const float padTop = 12f;
            const float padBottom = 36f;

            var pool = new List<PetDef>();
            for (int i = 0; i < db.Root.Pets.Count; i++)
            {
                var p = db.Root.Pets[i];
                bool owned = pd.IsOwned(p.Id);
                if (_filter == "owned" && !owned) continue;
                if (_filter == "locked" && owned) continue;
                pool.Add(p);
            }

            // 1:1 对齐 codexSort.ts：owned -> star desc -> level desc -> rarity desc -> id asc
            pool.Sort((a, b) =>
            {
                bool oA = pd.IsOwned(a.Id), oB = pd.IsOwned(b.Id);
                if (oA != oB) return oB.CompareTo(oA);
                int sA = oA ? pd.PetStar(a.Id) : 0;
                int sB = oB ? pd.PetStar(b.Id) : 0;
                if (sA != sB) return sB.CompareTo(sA);
                int lA = oA ? pd.PetLevel(a.Id) : 0;
                int lB = oB ? pd.PetLevel(b.Id) : 0;
                if (lA != lB) return lB.CompareTo(lA);
                if (a.Rarity != b.Rarity) return b.Rarity.CompareTo(a.Rarity);
                return string.CompareOrdinal(a.Id, b.Id);
            });

            int rows = pool.Count > 0 ? (pool.Count + cols - 1) / cols : 1;
            float contentH = pool.Count > 0
                ? padTop + rows * cardH + Math.Max(0, rows - 1) * cardGap + padBottom
                : 180f;
            float viewportW = PortraitViewport.DesignW - marginX * 2f;
            float gridW = cols * cardW + (cols - 1) * cardGap;
            float startX = Mathf.Max(0f, (viewportW - gridW) * 0.5f);

            var (sr, _, contentRt) = UiKit.CreateManualScrollView(
                "CodexScroll",
                root,
                left: marginX,
                bottom: 20f,
                right: marginX,
                top: topY,
                contentHeight: contentH);
            _scrollRect = sr;

            if (pool.Count == 0)
            {
                var empty = UiKit.CreateText("Empty", contentRt, "暂无灵宠", 38, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)empty.transform, 24f, viewportW, 120f);
                return;
            }

            string nextRecruitId = pd.NextRecruit();
            int nextRecruitPrice = pd.NextRecruitPrice();
            bool affordable = pd.Coins >= nextRecruitPrice;

            // 优先同步实例化当前视口可见区间（首次归顶为 0..11；深滚还原时直接直出当前屏，零空白闪烁！）
            float targetY = restoreScrollY ?? 0f;
            float estViewH = sr.viewport != null && sr.viewport.rect.height > 100f
                ? sr.viewport.rect.height
                : Mathf.Max(900f, PortraitViewport.DesignH - topY - 20f);
            var (syncStart, syncEnd) = UiKit.ComputeVisibleGridRange(
                targetY, estViewH, padTop, cardH, cardGap, cols, pool.Count, minSyncCount: 12);
            for (int i = syncStart; i < syncEnd; i++)
            {
                BuildGridCardAt(contentRt, pool[i], i, cols, startX, padTop, cardW, cardH, cardGap, pd, nextRecruitId, nextRecruitPrice, affordable, isImmediateVisible: true);
            }

            if (restoreScrollY.HasValue)
            {
                UiKit.RestoreVerticalScrollY(sr, restoreScrollY.Value);
            }

            if (syncStart > 0 || syncEnd < pool.Count)
            {
                _gridBuildCo = StartCoroutine(BuildRemainingCardsRoutine(
                    contentRt, pool, syncStart, syncEnd, cols, startX, padTop, cardW, cardH, cardGap, pd, nextRecruitId, nextRecruitPrice, affordable));
            }
        }

        private IEnumerator BuildRemainingCardsRoutine(
            RectTransform contentRt,
            List<PetDef> pool,
            int skipStart,
            int skipEnd,
            int cols,
            float startX,
            float padTop,
            float cardW,
            float cardH,
            float cardGap,
            PlayerData pd,
            string nextRecruitId,
            int nextRecruitPrice,
            bool affordable)
        {
            // 每帧 4 张屏外卡 + 视口懒加载，杜绝百宠图鉴一口气触发 100 条 CDN 请求
            const int perFrame = 4;
            int builtInFrame = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (i >= skipStart && i < skipEnd) continue;
                if (builtInFrame == 0)
                {
                    yield return null;
                    if (this == null || contentRt == null || !gameObject.activeInHierarchy) yield break;
                }
                BuildGridCardAt(contentRt, pool[i], i, cols, startX, padTop, cardW, cardH, cardGap, pd, nextRecruitId, nextRecruitPrice, affordable, isImmediateVisible: false);
                builtInFrame++;
                if (builtInFrame >= perFrame) builtInFrame = 0;
            }
            _gridBuildCo = null;
        }

        private void BuildGridCardAt(
            RectTransform contentRt,
            PetDef pet,
            int index,
            int cols,
            float startX,
            float padTop,
            float cardW,
            float cardH,
            float cardGap,
            PlayerData pd,
            string nextRecruitId,
            int nextRecruitPrice,
            bool affordable,
            bool isImmediateVisible)
        {
            int row = index / cols;
            int col = index % cols;
            float x = startX + col * (cardW + cardGap);
            float y = padTop + row * (cardH + cardGap);
            RectTransform crt = pd.IsOwned(pet.Id)
                ? BuildOwnedCard(contentRt, pet, cardW, cardH, pd, isImmediateVisible)
                : BuildLockedCard(contentRt, pet, cardW, cardH, pet.Id == nextRecruitId, nextRecruitPrice, affordable, isImmediateVisible);
            UiKit.AnchorTopLeft(crt, x, y, cardW, cardH);
        }

        /// <summary>1:1 复刻 codexCards.ts buildOwnedCodexCard（零 Stencil Mask 提速 6× Canvas 重建）。</summary>
        private RectTransform BuildOwnedCard(RectTransform parent, PetDef pet, float cardW, float cardH, PlayerData pd, bool isImmediateVisible)
        {
            int star = pd.PetStar(pet.Id);
            int lv = pd.PetLevel(pet.Id);
            string skin = pd.EquippedSkinOf(pet.Id);

            var card = UiKit.CreateSpriteImage($"Pet_{pet.Id}", parent, AssetLoader.RarityCardPath(pet.Rarity), preserveAspect: false, raycast: true);
            var crt = (RectTransform)card.transform;
            if (pet.Rarity >= 4)
            {
                UiKit.AttachSheenSweep(crt, new Color(1.00f, 0.94f, 0.66f, 0.28f), periodSec: 3.6f, sweepSec: 0.76f);
            }

            // 中上全画幅无圆框全身立绘（统一走 PetShowcasePath 零底色方块，首屏 12 张 Immediate FIFO，屏外视口懒加载）
            const float avSize = 212f;
            const float avTop = 24f;
            string showcasePath = AssetLoader.PetShowcasePath(pet.Id, star, skin);
            Sprite cachedAvatarPh = AssetLoader.TryGetCachedSprite(AssetLoader.PetAvatarPath(pet.Id, star, skin));
            Image av = isImmediateVisible
                ? UiKit.CreateSpriteImage("Av", crt, showcasePath, preserveAspect: true, placeholderSprite: cachedAvatarPh, fadeInSec: 0.12f, priority: AssetLoadPriority.Immediate)
                : UiKit.CreateLazySpriteImage("Av", crt, _scrollRect, showcasePath, preserveAspect: true, placeholderSprite: cachedAvatarPh, marginPx: 480f, fadeInSec: 0.12f);
            UiKit.AnchorTop((RectTransform)av.transform, avTop, avSize, avSize);

            // 左上：全游统一 T0 六棱宝石品级徽章
            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 70f);
            UiKit.AnchorTopLeft(rb, 10f, 10f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 立绘左下：实体雕花翠玉等级铭牌（零程序胶囊）
            var lvBg = UiKit.CreateT0Panel("LvPill", crt, UiKit.T0MiniBtnJadePath, raycast: false, targetW: 112f, targetH: 38f);
            var lvBgRt = UiKit.AnchorTopLeft((RectTransform)lvBg.transform, 12f, 196f, 112f, 38f);
            var lvTxt = UiKit.CreateText("Lv", lvBgRt, $"Lv.{lv}", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)lvTxt.transform, 6, 0, 6, 0);
            UiKit.AddOutline(lvTxt, UiTheme.Hex(0x061D18, 0.94f), 1.6f);

            // 立绘右下并排双圆徽（与编队卡 100% 同一套视觉文法）：雕金职业圆徽 + 五行属性珠！
            var roleIc = UiKit.CreateRoleIcon(crt, pet.Role, size: 46f);
            UiKit.AnchorTopRight(roleIc, 66f, 192f, 46f, 46f);

            var orb = UiKit.CreateSpriteImage("Orb", crt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            UiKit.AnchorTopRight((RectTransform)orb.transform, 14f, 192f, 46f, 46f);

            // 下半深邃天鹅绒名牌带：暖白鎏金名 → 5 颗高亮星（舒朗大度，彻底告别程序定位胶囊！）
            string dispName = pet.Name != null && pet.Name.Length > 5 ? pet.Name.Substring(0, 5) + "…" : (pet.Name ?? pet.Id);
            var nm = UiKit.CreateText("Name", crt, dispName, 36, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorBottom((RectTransform)nm.transform, 94f, cardW - 22f, 44f);
            UiKit.AddOutline(nm, UiTheme.Hex(0x060A12, 0.96f), 2.2f);

            var stars = UiKit.CreateStarRow(crt, star, 5, starSize: 32f, gap: 6f, darkBg: true);
            UiKit.AnchorBottom(stars, 34f, stars.sizeDelta.x, stars.sizeDelta.y);

            string capId = pet.Id;
            UiKit.AttachScrollSafeClick(card.gameObject, () =>
            {
                string curFilter = _filter;
                float curScrollY = UiKit.CaptureScrollY(_scrollRect) ?? 0f;
                _router.OpenPetDetail(capId, () =>
                {
                    _hasPendingReturnScroll = true;
                    _pendingReturnFilter = curFilter;
                    _pendingReturnScrollY = curScrollY;
                    _router.OpenCodex();
                }, preview: false);
            });
            return crt;
        }

        /// <summary>1:1 复刻 codexCards.ts buildLockedCodexCard（含下一只可招募宠卡底雕花招募钮）。</summary>
        private RectTransform BuildLockedCard(
            RectTransform parent,
            PetDef pet,
            float cardW,
            float cardH,
            bool isRecruit,
            int recruitPrice,
            bool affordable,
            bool isImmediateVisible)
        {
            var card = UiKit.CreateSpriteImage($"Pet_{pet.Id}", parent, AssetLoader.RarityCardPath(pet.Rarity), preserveAspect: false, raycast: true);
            card.color = new Color(0.56f, 0.60f, 0.66f, 0.96f);
            var crt = (RectTransform)card.transform;

            float avSize = isRecruit ? 194f : 210f;
            const float avTop = 24f;
            string lockedShowcase = AssetLoader.PetShowcasePath(pet.Id, 1, null);
            Image av = isImmediateVisible
                ? UiKit.CreateSpriteImage("Av", crt, lockedShowcase, preserveAspect: true, fadeInSec: 0.12f, priority: AssetLoadPriority.Immediate)
                : UiKit.CreateLazySpriteImage("Av", crt, _scrollRect, lockedShowcase, preserveAspect: true, marginPx: 480f, fadeInSec: 0.12f);
            av.color = new Color(0.06f, 0.08f, 0.12f, 0.88f);
            UiKit.AnchorTop((RectTransform)av.transform, avTop, avSize, avSize);

            var rb = UiKit.CreateRarityBadge(crt, pet.Rarity, 70f);
            UiKit.AnchorTopLeft(rb, 10f, 10f, rb.sizeDelta.x, rb.sizeDelta.y);

            // 未获得/待招募宠同样在立绘右下展示「职业圆徽 + 五行珠」，直观了解每只灵宠特性
            float icAlpha = isRecruit ? 0.92f : 0.72f;
            var roleIc = UiKit.CreateRoleIcon(crt, pet.Role, size: 44f, alpha: icAlpha);
            UiKit.AnchorTopRight(roleIc, 64f, 194f, 44f, 44f);

            var orb = UiKit.CreateSpriteImage("Orb", crt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
            orb.color = new Color(1f, 1f, 1f, icAlpha);
            UiKit.AnchorTopRight((RectTransform)orb.transform, 14f, 194f, 44f, 44f);

            if (isRecruit)
            {
                string dispName = pet.Name != null && pet.Name.Length > 5 ? pet.Name.Substring(0, 5) + "…" : (pet.Name ?? pet.Id);
                var nm = UiKit.CreateText("Name", crt, dispName, 36, UiTheme.Hex(0xFFF3D4), TextAnchor.MiddleCenter, true, false);
                UiKit.AnchorBottom((RectTransform)nm.transform, 100f, cardW - 22f, 42f);
                UiKit.AddOutline(nm, UiTheme.Hex(0x060A12, 0.94f), 2.0f);

                // 卡底实体雕花招募钮（零程序胶囊）
                const float barH = 58f;
                var bar = UiKit.CreateT0Panel("RecruitPill", crt,
                    affordable ? UiKit.T0MiniBtnGoldPath : UiKit.T0MiniBtnJadePath,
                    raycast: false,
                    tint: affordable ? Color.white : new Color(0.70f, 0.78f, 0.82f, 0.92f),
                    targetW: cardW - 32f,
                    targetH: barH);
                var brt = UiKit.AnchorBottom((RectTransform)bar.transform, 20f, cardW - 32f, barH);
                var bl = UiKit.CreateText("L", brt, $"招募 {recruitPrice}", 31,
                    affordable ? UiTheme.Hex(0xFFFDF2) : UiTheme.Hex(0xDCE8F4), TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)bl.transform);
                UiKit.AddOutline(bl, affordable ? UiTheme.Hex(0x4A2204, 0.96f) : UiTheme.Hex(0x0A1C24, 0.92f), 1.8f);
            }
            else
            {
                var lockLbl = UiKit.CreateText("Locked", crt, "未获得", 35, UiTheme.Hex(0xC2D4DC), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)lockLbl.transform, 94f, cardW - 22f, 42f);

                var stars = UiKit.CreateStarRow(crt, 0, 5, starSize: 32f, gap: 6f, darkBg: true);
                UiKit.AnchorBottom(stars, 34f, stars.sizeDelta.x, stars.sizeDelta.y);
            }

            var capPet = pet;
            bool capRecruit = isRecruit;
            UiKit.AttachScrollSafeClick(card.gameObject, () => OnLockedPetTap(capPet, capRecruit));
            return crt;
        }

        private void OnLockedPetTap(PetDef pet, bool isRecruit)
        {
            if (isRecruit)
            {
                ShowRecruitConfirmModal(pet);
                return;
            }
            if (_bossDropMap != null && _bossDropMap.TryGetValue(pet.Id, out var drop))
            {
                UiKit.ShowToast($"未获得 · 通关「第{drop.chapter}章 · {drop.stageName}」Boss 直得");
                return;
            }
            UiKit.ShowToast("未获得 · 可通过召唤获取（UR 仅召唤）");
        }

        private void ClaimCodexRewards()
        {
            int got = PlayerData.Instance.ClaimCodexMilestones();
            if (got <= 0)
            {
                UiKit.ShowToast("暂无可领奖励");
                ShowCodexRewardModal();
                return;
            }
            AudioManager.PlayRewardGet();
            UiKit.ShowToast($"收集奖励 · 灵玉 +{got}");
            BuildScene();
        }

        /// <summary>1:1 复刻 CodexScene._openRewardPanel（codex_reward_panel.png 竖版 + 三态状态条）。</summary>
        private void ShowCodexRewardModal()
        {
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);

            var scrim = UiKit.CreateButton("Scrim", _modalLayer, "", new Color(0f, 0f, 0f, 0.56f), Color.white, 30, CloseModal);
            UiKit.Stretch((RectTransform)scrim.transform);

            const float panelW = 806f;
            const float panelH = 1120f;
            var panel = UiKit.CreateSpriteImage("RewardPanel", _modalLayer, "subpackages/pkg-scene/images/ui/codex/codex_reward_panel.png", preserveAspect: false, raycast: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 24f, panelW, panelH);

            var title = UiKit.CreateText("Title", prt, "收集奖励", 48, UiTheme.TextMain, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AnchorTop((RectTransform)title.transform, 42f, 520f, 62f);

            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            int every = Math.Max(1, db.Root.Economy.Milestone.CodexEvery);
            int rewardPer = db.Root.Economy.Milestone.CodexLingyu;
            int owned = pd.CodexCount;
            int claimedFloor = pd.Raw.CodexRewarded / every;
            int firstTier = 2; // 初始 5 只不计档，从 10 只起
            int lastTier = Math.Min(Math.Max(firstTier + 5, (int)Math.Ceiling((double)db.Root.Pets.Count / every)), firstTier + 7);

            const float padX = 82f;
            const float rowH = 92f;
            float rowTop = 136f;

            for (int tier = firstTier; tier <= lastTier; tier++)
            {
                int need = tier * every;
                bool reached = owned >= need;
                bool claimed = tier <= claimedFloor;
                bool claimable = reached && !claimed;

                var row = UiKit.CreateRect($"Tier_{tier}", prt);
                UiKit.AnchorTop(row, rowTop, panelW - padX * 2f, rowH);

                var needTxt = UiKit.CreateText("Need", row, $"集齐 {need} 只", 36,
                    claimable ? UiTheme.TextMain : UiTheme.TextDisabled, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)needTxt.transform, 0f, 20f, 210f, 52f);

                // 奖励：灵玉图标 + ×数量
                var rewIc = UiKit.CreateSpriteImage("Ic", row, "images/ui/icon/currency_lingyu.png", preserveAspect: true);
                rewIc.color = claimable ? Color.white : new Color(1f, 1f, 1f, 0.5f);
                UiKit.AnchorTopLeft((RectTransform)rewIc.transform, 226f, 21f, 50f, 50f);
                var rewTxt = UiKit.CreateText("Rew", row, $"×{rewardPer}", 36,
                    claimable ? UiTheme.GoldDeep : UiTheme.TextDisabled, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)rewTxt.transform, 286f, 20f, 144f, 52f);

                // 状态钮 / 三态徽标
                const float chipW = 176f;
                const float chipH = 64f;
                if (claimable)
                {
                    var claimBtn = UiKit.CreateButton("Claim", row, "领取", UiTheme.Success, Color.white, 32, () =>
                    {
                        CloseModal();
                        ClaimCodexRewards();
                    }, addLabelOutline: true, cornerRadius: 22);
                    UiKit.AnchorTopRight((RectTransform)claimBtn.transform, 0f, 14f, chipW, chipH);
                }
                else if (claimed)
                {
                    var st = UiKit.CreateRoundedPanel("Claimed", row, new Color(0.42f, 0.66f, 0.31f, 0.18f), UiTheme.SuccessBorder, 22, 2.6f);
                    var srt = UiKit.AnchorTopRight((RectTransform)st.transform, 0f, 14f, chipW, chipH);
                    var sl = UiKit.CreateText("L", srt, "✓ 已领取", 30, UiTheme.TextPositive, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)sl.transform);
                }
                else
                {
                    var st = UiKit.CreateRoundedPanel("Locked", row, new Color(0.79f, 0.75f, 0.64f, 0.72f), UiTheme.Hex(0xB0A488), 22, 2.4f);
                    var srt = UiKit.AnchorTopRight((RectTransform)st.transform, 0f, 14f, chipW, chipH);
                    var sl = UiKit.CreateText("L", srt, "未达成", 30, UiTheme.TextDisabled, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)sl.transform);
                }

                rowTop += rowH;
            }

            var tip = UiKit.CreateText("Tip", prt, "初始阵容不计 · 每再集齐 5 只可领 · 点条目领取", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)tip.transform, 48f, panelW - 72f, 40f);

            // 面板正下方关闭叉号（对齐 CodexScene.ts line 878）
            var closeCircle = UiKit.CreateImage("CloseWrap", _modalLayer, Color.white, raycast: false);
            closeCircle.sprite = UiSprites.Circle(new Color(0.99f, 0.96f, 0.88f, 0.92f), UiTheme.PanelBorder, 3f, 96);
            var ccrt = UiKit.AnchorCenter((RectTransform)closeCircle.transform, 0f, -(panelH * 0.5f + 28f), 84f, 84f);
            var closeBtn = UiKit.CreateCloseButton(ccrt, CloseModal);
            UiKit.AnchorCenter((RectTransform)closeBtn.transform, 0f, 0f, 84f, 84f);
        }

        /// <summary>1:1 复刻 CodexScene._showRecruitConfirm。</summary>
        private void ShowRecruitConfirmModal(PetDef pet)
        {
            UiKit.ClearChildren(_modalLayer);
            _modalLayer.gameObject.SetActive(true);

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            int price = pd.NextRecruitPrice();
            bool affordable = pd.Coins >= price;

            var scrim = UiKit.CreateImage("Scrim", _modalLayer, new Color(0f, 0f, 0f, 0.62f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);
            scrim.gameObject.AddComponent<BackdropClickDismiss>().OnDismiss = CloseModal;

            const float panelW = 840f;
            const float panelH = 560f;
            var panel = UiTooltipKit.CreateFrame("RecruitConfirm", _modalLayer, TooltipTheme.Ivory, raycast: true, animateEntrance: true);
            var prt = UiKit.AnchorCenter((RectTransform)panel.transform, 0f, 0f, panelW, panelH);
            UiKit.ApplySmartNineSlice(panel, panelH, panelW);

            var closeX = UiKit.CreateCloseButton(prt, CloseModal);
            UiKit.AnchorTopRight((RectTransform)closeX.transform, 14f, 14f, 76f, 76f);

            var title = UiKit.CreateText("Title", prt, "招募灵宠", 42, UiTheme.TextTitle, TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 34f, 640f, 52f);

            var div = UiTooltipKit.CreateFiligreeDivider(prt, height: 18f, fixedWidth: panelW - 96f);
            UiKit.AnchorTop(div, 94f, panelW - 96f, 18f);

            string roleName = db.GetRole(pet.Role)?.Name ?? pet.Role;
            var petCard = UiTooltipKit.CreateSubCard("PetSummary", prt, TooltipTheme.Ivory, leftAccentColor: UiTheme.ElementColor(pet.Element));
            var pcrt = UiKit.AnchorTop((RectTransform)petCard.transform, 126f, panelW - 88f, 188f);

            var av = UiKit.CreateSpriteImage("Av", pcrt, AssetLoader.PetAvatarPath(pet.Id, 1), preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)av.transform, 28f, 22f, 140f, 140f);

            var petLine = UiKit.CreateText("PetLine", pcrt, $"{pet.Name} · {roleName}", 36, UiTheme.GoldDeep, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)petLine.transform, 184f, 24f, 520f, 46f);

            var cIc = UiKit.CreateSpriteImage("Ic", pcrt, "images/ui/icon/currency_coin.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)cIc.transform, 184f, 82f, 44f, 44f);
            var cTxt = UiKit.CreateText("C", pcrt, $"{price}  （持有 {pd.Coins}）", 32,
                affordable ? UiTheme.TextMain : UiTheme.Hex(0xB84232), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)cTxt.transform, 236f, 80f, 480f, 48f);

            var tip = UiKit.CreateText("Tip", prt,
                affordable ? "招募按稀有度顺序解锁下一只灵宠" : "灵宠币不足 · 通关主线与日常可获得",
                30, affordable ? UiTheme.TextSub : UiTheme.Hex(0xB84232), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)tip.transform, 336f, panelW - 80f, 44f);

            const float btnW = 324f;
            const float btnH = 92f;
            var cancel = UiKit.CreateActionButton("Cancel", prt, "取消", null, btnW, btnH, "cream", CloseModal, fontSize: 34);
            UiKit.AnchorBottom((RectTransform)cancel.transform, 40f, btnW, btnH, -(btnW * 0.5f + 18f));

            var ok = UiKit.CreateActionButton("Ok", prt, "确认招募", null, btnW, btnH, affordable ? "gold" : "cream", () =>
            {
                if (!affordable) { UiKit.ShowToast("灵宠币不足"); return; }
                CloseModal();
                var res = pd.RecruitNextPet();
                if (res == null) { UiKit.ShowToast("灵宠币不足"); return; }
                AudioManager.PlayRewardGet();
                string pName = db.GetPet(res.PetId)?.Name ?? "灵宠";
                UiKit.ShowToast(res.Duplicate
                    ? $"重复招募 · {pName}碎片 +{res.Shards}"
                    : $"招募成功 · {pName} 已加入");
                BuildScene();
            }, enabled: affordable, fontSize: 34);
            UiKit.AnchorBottom((RectTransform)ok.transform, 40f, btnW, btnH, btnW * 0.5f + 18f);
        }

        private void CloseModal()
        {
            if (_modalLayer != null) _modalLayer.gameObject.SetActive(false);
        }
    }
}
