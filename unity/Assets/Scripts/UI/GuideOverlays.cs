using System;
using System.Collections;
using System.Collections.Generic;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 全套视觉新手引导、收服大庆与局外粒子特效（1:1 复刻）：
    /// - LingGuideBubble（小灵对话气泡）
    /// - HomeStartGuideOverlay（首页两段式：小灵欢迎卡 → 1-1 光圈箭头指路）
    /// - FeatureUnlockGuideOverlay（小灵解锁通告 + 底栏标签光圈箭头 + 多解锁串联）
    /// - BattleDragHintOverlay + DragHintPathFinder（实时搜索真实可消路径 + 棋盘发光轨迹手指示范）
    /// - BattleCoachEngine + BattleCoachHintOverlay（1-1~1-3 连击/克制即时点破 + 编队珠色教学）
    /// - BossPetRevealOverlay（章节 Boss 首通收服全屏庆典）
    /// - ResourceFlyFx（签到/任务飞往顶栏抛物线图标） & SceneFx（升星/升级/购买粒子爆发）
    /// </summary>
    public static class GuideOverlays
    {
        public const string XiaolingPath = "images/ui/guide/xiaoling.png";
        public const string HomeWelcomeTip = "欢迎来到灵兽森林～\n我是小灵，往后由我陪你闯关。";
        public const string HomeStartTip = "点这一关，我们去冒险～";
        public const string DragHintTip = "按住珠子，顺着路一直拖过去～";

        // ═══════════ 1. 小灵说话气泡（1:1 LingGuideBubble.ts） ═══════════

        public static RectTransform CreateLingGuideBubble(
            Transform parent,
            string text,
            float maxWidth = 640f,
            float portraitSize = 144f,
            int textSize = 32,
            string footer = null)
        {
            const float padX = 34f;
            const float padY = 28f;
            const float gap = 24f;
            const float speakerH = 42f;

            // 先基于 4× 宣白玉瓷鎏金母版构造书卷级小灵对话浮窗，再以真实字体精准测高杜绝拥挤裁切
            var plate = UiTooltipKit.CreateFrame(
                "LingGuideBubble",
                parent,
                TooltipTheme.Ivory,
                raycast: false,
                headerGlowTint: new Color(0.55f, 0.88f, 0.78f, 0.16f),
                headerGlowH: 96f,
                animateEntrance: true);
            var rt = (RectTransform)plate.transform;

            float boxW = Mathf.Clamp(padX * 2f + portraitSize + gap + maxWidth, 610f, 990f);
            float textX = padX + portraitSize + gap;
            float textW = boxW - textX - padX;

            var body = UiKit.CreateText("Body", rt, text, textSize, UiTheme.Hex(0x3D2E1E), TextAnchor.UpperLeft, false, true);
            body.horizontalOverflow = HorizontalWrapMode.Wrap;
            body.verticalOverflow = VerticalWrapMode.Overflow;
            body.lineSpacing = 1.24f;

            float textH = UiTooltipKit.MeasureWrappedHeight(body, textW, minHeight: textSize * 1.4f, padY: 10f);
            float footerH = string.IsNullOrEmpty(footer) ? 0f : 46f;
            float totalTextH = speakerH + 12f + textH + (footerH > 0f ? footerH + 6f : 0f);
            float boxH = Mathf.Max(portraitSize + padY * 2f + 8f, totalTextH + padY * 2f + 6f);

            rt.sizeDelta = new Vector2(boxW, boxH);
            UiKit.ApplySmartNineSlice(plate, boxH, boxW);

            // 左侧青玉鎏金圆环头像徽（衬托小灵萌系立绘，精致立体不生硬）
            var portraitHalo = UiKit.CreateImage("PortraitRing", rt, Color.white);
            portraitHalo.sprite = UiSprites.Circle(UiTheme.Hex(0xE6F2EC, 0.92f), UiTheme.ChampagneGold, 3.0f, 96);
            var prt = UiKit.AnchorTopLeft((RectTransform)portraitHalo.transform, padX, (boxH - portraitSize) * 0.5f, portraitSize, portraitSize);
            var portrait = UiKit.CreateSpriteImage("Xiaoling", prt, XiaolingPath, preserveAspect: true);
            UiKit.Stretch((RectTransform)portrait.transform, 4f, 4f, 4f, 4f);

            float topY = (boxH - totalTextH) * 0.5f;

            // 顶部墨玉鎏金名签胶囊「小灵」
            var spkPill = UiKit.CreatePill("SpeakerPill", rt, UiTheme.Hex(0x132B36, 0.96f), UiTheme.ChampagneGold, 1.8f);
            var spkRt = UiKit.AnchorTopLeft((RectTransform)spkPill.transform, textX, topY, 134f, speakerH);
            var speaker = UiKit.CreateText("Speaker", spkRt, "◆ 小灵", 30, UiTheme.PlaqueGoldText, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)speaker.transform, 8f, 0f, 8f, 0f);

            // 细金饰线点缀在名签右侧
            var topLine = UiKit.CreateImage("HeaderRule", rt, new Color(0.78f, 0.64f, 0.36f, 0.38f));
            UiKit.AnchorTopLeft((RectTransform)topLine.transform, textX + 148f, topY + speakerH * 0.5f - 1f, Mathf.Max(40f, textW - 152f), 2f);

            UiKit.AnchorTopLeft((RectTransform)body.transform, textX, topY + speakerH + 12f, textW, textH + 8f);

            if (!string.IsNullOrEmpty(footer))
            {
                var footPill = UiKit.CreatePill("FooterPill", rt, UiTheme.Hex(0xEFE3C8, 0.95f), new Color(0.78f, 0.63f, 0.36f, 0.72f), 1.5f);
                var foot = UiKit.CreateText("Footer", footPill.transform, footer, 30, UiTheme.Hex(0x8C5E20), TextAnchor.MiddleCenter, false, true);
                foot.horizontalOverflow = HorizontalWrapMode.Overflow;
                float fw = Mathf.Max(164f, foot.preferredWidth + 32f);
                UiKit.AnchorBottomRight((RectTransform)footPill.transform, padX, padY - 4f, fw, 40f);
                UiKit.Stretch((RectTransform)foot.transform, 10f, 0f, 10f, 0f);
            }

            return rt;
        }

        // ═══════════ 2. 首页开场引导（1:1 HomeStartGuide.ts） ═══════════

        public static HomeStartGuideHandle ShowHomeStartGuide(RectTransform parent, RectTransform stage1NodeRt)
        {
            if (PlayerData.Instance.IsTutorialDone("homeStart")) return null;
            var go = new GameObject("HomeStartGuide", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            UiKit.Stretch(rt);
            var h = go.AddComponent<HomeStartGuideHandle>();
            h.Init(stage1NodeRt);
            return h;
        }

        // ═══════════ 3. 功能解锁引导（1:1 FeatureUnlockGuide.ts · 秘境/通天塔） ═══════════

        public static bool ShowPendingFeatureUnlockChain(RectTransform parent, IAppRouter router)
        {
            var pd = PlayerData.Instance;
            var gates = BalanceDatabase.Instance?.Root?.Defaults?.FeatureGates;
            if (gates == null) return false;

            var queue = new List<FeatureGateDef>();
            string[] order = { "realm", "tower" };
            for (int i = 0; i < order.Length; i++)
            {
                if (!gates.TryGetValue(order[i], out var g) || g == null) continue;
                if (!pd.IsFeatureUnlocked(g.Id)) continue;
                if (string.IsNullOrEmpty(g.NoticeFlag) || pd.IsTutorialDone(g.NoticeFlag)) continue;
                queue.Add(g);
            }
            if (queue.Count == 0) return false;

            ShowFeatureUnlockAt(parent, router, queue, 0);
            return true;
        }

        private static void ShowFeatureUnlockAt(RectTransform parent, IAppRouter router, List<FeatureGateDef> queue, int idx)
        {
            if (parent == null || idx >= queue.Count) return;
            var gate = queue[idx];
            var pd = PlayerData.Instance;
            AnalyticsService.Instance.TrackFeatureUnlockNoticeShown(gate.Id);

            // 玩家阅读「五行秘境/通天塔已解锁」剧情对白期间即刻在后台高优先级预热目标场景全部 CDN 大图，
            // 点「前往」瞬间 0ms 直接命中内存缓存，彻底杜绝闪白与加载等待！
            if (gate.Id == "realm")
            {
                string todayEl = null;
                var sr = BalanceDatabase.Instance?.Root?.SecretRealm;
                if (sr?.Realms != null)
                {
                    for (int i = 0; i < sr.Realms.Count; i++)
                    {
                        if (SecretRealmService.IsOpenToday(sr.Realms[i])) { todayEl = sr.Realms[i].Element; break; }
                    }
                }
                AssetLoader.PrewarmSecretRealmAssets(todayEl);
            }
            else if (gate.Id == "tower")
            {
                AssetLoader.PrewarmTowerAssets();
            }

            var overlay = new GameObject($"FeatureUnlock_{gate.Id}", typeof(RectTransform));
            overlay.transform.SetParent(parent, false);
            var ort = (RectTransform)overlay.transform;
            UiKit.Stretch(ort);

            Action dismiss = () =>
            {
                pd.MarkTutorialDone(gate.NoticeFlag);
                AnalyticsService.Instance.TrackFeatureUnlockNoticeTapped(gate.Id);
                if (overlay != null) UnityEngine.Object.Destroy(overlay);
                ShowFeatureUnlockAt(parent, router, queue, idx + 1);
            };

            var scrim = UiKit.CreateButton("Scrim", ort, "", new Color(0.05f, 0.04f, 0.03f, 0.56f), Color.white, 30, dismiss);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 动态定位底部真实 Tab 中心位置，自动适配动态解锁时的栏位数量
            var (targetX, targetBottomY) = ChromeWidgets.ResolveBottomNavTarget(gate.Id);
            var ring = UiKit.CreateImage("SpotlightRing", ort, Color.white);
            ring.sprite = UiSprites.Circle(new Color(1f, 0.88f, 0.35f, 0.16f), UiTheme.Gold, 6f, 128);
            var ringRt = UiKit.AnchorBottom((RectTransform)ring.transform, targetBottomY - 96f, 192f, 192f, targetX);
            ring.gameObject.AddComponent<GuidePulseTicker>();

            var arrow = UiKit.CreateText("Arrow", ort, "↓", 66, UiTheme.Gold, TextAnchor.MiddleCenter, false, true);
            UiKit.AddOutline(arrow, UiTheme.TextMain, 3f);
            var art = UiKit.AnchorBottom((RectTransform)arrow.transform, targetBottomY + 104f, 90f, 84f, targetX);
            art.gameObject.AddComponent<GuideBounceTicker>();

            // 小灵气泡卡片（使用 balance.json 中真实的 gate.Notice 文案）
            string noticeCopy = !string.IsNullOrEmpty(gate.Notice)
                ? gate.Notice
                : $"【{gate.Name}】现已开启，快去体验吧～";
            var bubble = CreateLingGuideBubble(ort, $"【{gate.Name}已解锁】\n{noticeCopy}", maxWidth: 660f, portraitSize: 132f, textSize: 30);
            float bubbleBotY = targetBottomY + 220f;
            UiKit.AnchorBottom(bubble, bubbleBotY, bubble.sizeDelta.x, bubble.sizeDelta.y);

            // 前往体验 / 稍后再看按钮
            string goLabel = gate.Id == "tower" ? "前往通天塔" : "前往秘境";
            var goBtn = UiKit.CreateActionButton("GoFeature", ort, goLabel, null, 340f, 92f, "success", () =>
            {
                pd.MarkTutorialDone(gate.NoticeFlag);
                AnalyticsService.Instance.TrackFeatureUnlockNoticeTapped(gate.Id);
                if (overlay != null) UnityEngine.Object.Destroy(overlay);
                if (gate.Id == "tower") router?.OpenTower();
                else router?.OpenSecretRealm();
            }, fontSize: 36);
            UiKit.AnchorBottom((RectTransform)goBtn.transform, bubbleBotY + bubble.sizeDelta.y + 24f, 340f, 92f, 178f);

            var okBtn = UiKit.CreateActionButton("OkFeature", ort, "稍后再看", null, 280f, 92f, "cream", dismiss, fontSize: 34);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, bubbleBotY + bubble.sizeDelta.y + 24f, 280f, 92f, -158f);
        }

        // ═══════════ 4. 编队页珠色教学（1:1 battleCoach.teamOrbLine） ═══════════

        public static void TryShowTeamOrbCoach(RectTransform parent, StageDef stage, List<string> teamElements)
        {
            if (parent == null || stage == null) return;
            var pd = PlayerData.Instance;
            if (pd.IsTutorialDone("teamOrb")) return;
            if (stage.Chapter != 1 || stage.Index > 3) return;

            string counterEl = BattleCoachEngine.CounterElementOf(stage.Element);
            bool hasCounter = teamElements != null && teamElements.Contains(counterEl);
            string kind = hasCounter ? "praise" : "nudge";
            string text = hasCounter
                ? "上阵灵宠的属性，决定你能消哪种珠"
                : $"这关是{BalanceDatabase.ElementName(stage.Element)}属性，带上{BalanceDatabase.ElementName(counterEl)}系灵宠才克得动";

            pd.MarkTutorialDone("teamOrb");
            AnalyticsService.Instance.TrackTutorialStep("coach_hint", new Dictionary<string, object>
            {
                ["topic"] = "team",
                ["kind"] = kind,
            });
            ShowAutoFadeCoachBubble(parent, text, bottomOffset: 248f, durationSec: 4.5f);
        }

        public static void ShowAutoFadeCoachBubble(RectTransform parent, string text, float bottomOffset = 220f, float durationSec = 4.2f)
        {
            if (parent == null || string.IsNullOrEmpty(text)) return;

            // 单槽防叠：清除同层尚未淡出的旧自动教学气泡，避免叠框遮挡视野
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i);
                if (child != null && child.GetComponent<GuideAutoFade>() != null)
                {
                    UnityEngine.Object.Destroy(child.gameObject);
                }
            }

            var bubble = CreateLingGuideBubble(parent, text, maxWidth: 640f, portraitSize: 124f, textSize: 30);
            UiKit.AnchorBottom(bubble, bottomOffset, bubble.sizeDelta.x, bubble.sizeDelta.y);

            // 根因防线：CreateLingGuideBubble 内部 TooltipPopEntrance.Awake() 已挂载 CanvasGroup（[DisallowMultipleComponent]），
            // 必须复用已有 CanvasGroup 而绝不可再次裸调 AddComponent<CanvasGroup>()（返回 null 会导致 NRE 截断战斗协程卡死棋盘！）
            var cg = bubble.GetComponent<CanvasGroup>() ?? bubble.gameObject.AddComponent<CanvasGroup>();
            cg.blocksRaycasts = false;
            cg.interactable = false;

            // 纵深防御：关闭所有子 Graphic 的 raycastTarget，确保纯提示气泡在任何情况下 100% 穿透触控、绝不拦截转珠手势
            var graphics = bubble.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null) graphics[i].raycastTarget = false;
            }

            var fader = bubble.GetComponent<GuideAutoFade>() ?? bubble.gameObject.AddComponent<GuideAutoFade>();
            fader.Duration = durationSec;
        }

        // ═══════════ 5. 章节 Boss 收服全屏庆典（1:1 BossPetReveal.ts） ═══════════

        public static void ShowBossPetReveal(RectTransform parent, PetDef pet, Action onDone)
        {
            if (parent == null || pet == null) { onDone?.Invoke(); return; }
            AudioManager.PlaySfx("boss", 0.72f);
            AudioManager.PlaySfx("gacha_reveal_rare", 0.9f);
            PlatformService.VibrateLong();

            var go = new GameObject("BossPetReveal", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            UiKit.Stretch(rt);

            var scrim = UiKit.CreateImage("Scrim", rt, new Color(0.05f, 0.04f, 0.08f, 0.88f), raycast: true);
            UiKit.Stretch((RectTransform)scrim.transform);

            // 背景旋转灵阵光环 + 五行专属手绘光阵 + 柔和金光晕
            var elBackSp = AssetLoader.LoadSpriteSync(ElementalVfxCatalog.ShowcaseBackdropSpritePath(pet.Element));
            if (elBackSp != null)
            {
                var elBack = UiKit.CreateImage("ElementBackdrop", rt, new Color(1f, 1f, 1f, 0.52f));
                elBack.sprite = elBackSp;
                elBack.preserveAspect = true;
                var ebrt = UiKit.AnchorCenter((RectTransform)elBack.transform, 0f, 80f, 740f, 740f);
                ebrt.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = -14f;
            }
            var circle = UiKit.CreateImage("Circle", rt, new Color(1f, 0.90f, 0.56f, 0.78f));
            circle.sprite = UiSprites.Circle(new Color(1f, 0.88f, 0.45f, 0.08f), UiTheme.Gold, 6f, 160);
            var crt = UiKit.AnchorCenter((RectTransform)circle.transform, 0f, 80f, 760f, 760f);
            crt.gameObject.AddComponent<GuideSpinTicker>().SpeedDeg = 22f;

            var innerRing = UiKit.CreateImage("InnerCircle", crt, new Color(1f, 0.94f, 0.72f, 0.72f));
            innerRing.sprite = UiSprites.Circle(Color.clear, UiTheme.Hex(0xFFE39E), 3.5f, 160);
            UiKit.AnchorCenter((RectTransform)innerRing.transform, 0f, 0f, 620f, 620f);

            var halo = UiKit.CreateImage("Halo", rt, new Color(1f, 0.88f, 0.45f, 0.85f));
            halo.sprite = UiSprites.SoftGoldHalo();
            var hrt = UiKit.AnchorCenter((RectTransform)halo.transform, 0f, 90f, 760f, 760f);
            hrt.gameObject.AddComponent<GuidePulseTicker>();

            // 顶部贺喜标语
            var banner = UiKit.CreateText("Banner", rt, "收服首领灵宠！", 62, UiTheme.Gold, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AddOutline(banner, UiTheme.TextMain, 3.5f);
            UiKit.AnchorTop((RectTransform)banner.transform, 190f, 860f, 84f);

            // 灵宠全身立绘（带呼吸浮起）
            var art = UiKit.CreateSpriteImage("PetArt", rt, AssetLoader.PetShowcasePath(pet.Id, 1), preserveAspect: true);
            var artRt = UiKit.AnchorCenter((RectTransform)art.transform, 0f, 80f, 620f, 620f);
            artRt.gameObject.AddComponent<GuideBounceTicker>().Amplitude = 10f;

            // 稀有度徽章 + 五行珠 + 书法名 + 定位标签
            var rb = UiKit.CreateRarityBadge(rt, pet.Rarity, 68f);
            UiKit.AnchorCenter(rb, -168f, -264f, rb.sizeDelta.x, rb.sizeDelta.y);

            var nm = UiKit.CreateText("Name", rt, pet.Name ?? pet.Id, 56, UiTheme.TextInverse, TextAnchor.MiddleCenter, useTitleFont: true, bold: false);
            UiKit.AddOutline(nm, UiTheme.TextMain, 3f);
            UiKit.AnchorCenter((RectTransform)nm.transform, 24f, -264f, 480f, 72f);

            var roleBadge = UiKit.CreateRoleBadge(rt, pet.Role, height: 48f, fontSize: 30);
            UiKit.AnchorCenter(roleBadge, 0f, -334f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

            var sub = UiKit.CreateText("Sub", rt, "已加入灵宠图鉴，可在编队中上阵并肩作战！", 34, UiTheme.Hex(0xFFEBC2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorCenter((RectTransform)sub.transform, 0f, -402f, 820f, 44f);

            // 金色粒子 + 五行专属手绘微粒爆发
            SceneFx.SpawnSparkBurst(rt, new Vector2(0f, 80f), UiTheme.Gold, 16);
            SceneFx.SpawnElementalBurst(rt, new Vector2(0f, 80f), pet.Element, 16);

            var okBtn = UiKit.CreateActionButton("AcceptPet", rt, "收入囊中", null, 420f, 108f, "gold", () =>
            {
                AudioManager.PlayRewardGet();
                if (go != null) UnityEngine.Object.Destroy(go);
                onDone?.Invoke();
            }, fontSize: 42);
            UiKit.AnchorBottom((RectTransform)okBtn.transform, 148f, 420f, 108f);
        }
    }

    // ═══════════ 首页两段式引导控制器 ═══════════

    public sealed class HomeStartGuideHandle : MonoBehaviour
    {
        private RectTransform _welcomeRoot;
        private RectTransform _pointRoot;
        private RectTransform _targetNode;
        private bool _active;

        public void Init(RectTransform targetNode)
        {
            _targetNode = targetNode;
            _active = true;
            var root = (RectTransform)transform;

            // Phase 1: 小灵欢迎卡（轻遮罩 + 点任意处翻页）
            _welcomeRoot = UiKit.CreateRect("WelcomePhase", root);
            UiKit.Stretch(_welcomeRoot);

            var scrim = UiKit.CreateButton("WelcomeHit", _welcomeRoot, "", new Color(0.05f, 0.04f, 0.03f, 0.44f), Color.white, 30, AdvanceToPoint);
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = GuideOverlays.CreateLingGuideBubble(
                _welcomeRoot, GuideOverlays.HomeWelcomeTip,
                maxWidth: 600f, portraitSize: 160f, textSize: 34, footer: "点击继续 ›");
            UiKit.AnchorCenter(card, 0f, 120f, card.sizeDelta.x, card.sizeDelta.y);
            AudioManager.PlayMascotWelcomeVoice();

            // Phase 2: 非阻塞 1-1 光圈 + 箭头 + 气泡
            _pointRoot = UiKit.CreateRect("PointPhase", root);
            UiKit.Stretch(_pointRoot);
            _pointRoot.gameObject.SetActive(false);

            AnalyticsService.Instance.TrackTutorialStep("home_start_shown");
        }

        private void AdvanceToPoint()
        {
            if (!_active) return;
            AudioManager.PlaySfx("ui_click", 0.72f);
            AnalyticsService.Instance.TrackTutorialStep("home_welcome_continue");
            if (_welcomeRoot != null) _welcomeRoot.gameObject.SetActive(false);
            if (_pointRoot == null) return;

            _pointRoot.gameObject.SetActive(true);
            UiKit.ClearChildren(_pointRoot);

            Vector2 localPos = Vector2.zero;
            if (_targetNode != null)
            {
                Vector3 world = _targetNode.TransformPoint(Vector3.zero);
                localPos = _pointRoot.InverseTransformPoint(world);
            }

            var ring = UiKit.CreateImage("NodeRing", _pointRoot, Color.white);
            ring.sprite = UiSprites.Circle(new Color(1f, 0.88f, 0.35f, 0.14f), UiTheme.Gold, 6f, 128);
            var rrt = UiKit.AnchorCenter((RectTransform)ring.transform, localPos.x, localPos.y, 174f, 174f);
            rrt.gameObject.AddComponent<GuidePulseTicker>();

            var arrow = UiKit.CreateText("NodeArrow", _pointRoot, "↓", 64, UiTheme.Gold, TextAnchor.MiddleCenter, false, true);
            UiKit.AddOutline(arrow, UiTheme.TextMain, 3f);
            var art = UiKit.AnchorCenter((RectTransform)arrow.transform, localPos.x, localPos.y + 122f, 84f, 80f);
            art.gameObject.AddComponent<GuideBounceTicker>();

            var tip = GuideOverlays.CreateLingGuideBubble(_pointRoot, GuideOverlays.HomeStartTip, maxWidth: 460f, portraitSize: 112f, textSize: 30);
            float bubbleY = localPos.y > 160f ? localPos.y - 230f : localPos.y + 260f;
            UiKit.AnchorCenter(tip, Mathf.Clamp(localPos.x, -140f, 140f), Mathf.Clamp(bubbleY, -420f, 440f), tip.sizeDelta.x, tip.sizeDelta.y);
        }

        public void Complete()
        {
            if (!_active) return;
            _active = false;
            PlayerData.Instance.MarkTutorialDone("homeStart");
            AnalyticsService.Instance.TrackTutorialStep("home_start_tapped");
            Destroy(gameObject);
        }
    }

    // ═══════════ 棋盘真实拖珠示范算法与可视化（1:1 dragHintPath.ts + BattleDragHint.ts） ═══════════

    public static class DragHintPathFinder
    {
        public struct HintPath
        {
            public int FromR, FromC, ToR, ToC;
        }

        public static HintPath? FindPath(BoardModel board, Func<string, bool> isUseful = null)
        {
            if (board == null) return null;
            if (board.FindMatches().Count > 0) return null;

            HintPath? fallback = null;
            int[] drs = { 0, 1 };
            int[] dcs = { 1, 0 };

            for (int r = 0; r < board.Rows; r++)
            {
                for (int c = 0; c < board.Cols; c++)
                {
                    string orb = board.Get(r, c);
                    if (string.IsNullOrEmpty(orb) || board.IsLocked(r, c)) continue;
                    for (int d = 0; d < 2; d++)
                    {
                        int nr = r + drs[d];
                        int nc = c + dcs[d];
                        if (!board.InBounds(nr, nc)) continue;
                        string other = board.Get(nr, nc);
                        if (string.IsNullOrEmpty(other) || board.IsLocked(nr, nc) || other == orb) continue;

                        string matchedOrb = null;
                        board.Swap(r, c, nr, nc);
                        try
                        {
                            var groups = board.FindMatches();
                            for (int g = 0; g < groups.Count; g++)
                            {
                                var cells = groups[g].Cells;
                                for (int k = 0; k < cells.Count; k++)
                                {
                                    if ((cells[k].R == r && cells[k].C == c) || (cells[k].R == nr && cells[k].C == nc))
                                    {
                                        matchedOrb = groups[g].Orb;
                                        break;
                                    }
                                }
                                if (matchedOrb != null) break;
                            }
                        }
                        finally
                        {
                            board.Swap(r, c, nr, nc);
                        }

                        if (matchedOrb == null) continue;
                        var p = new HintPath { FromR = r, FromC = c, ToR = nr, ToC = nc };
                        if (isUseful == null || isUseful(matchedOrb)) return p;
                        if (!fallback.HasValue) fallback = p;
                    }
                }
            }
            return fallback;
        }
    }

    public sealed class BattleDragHintOverlay : MonoBehaviour
    {
        private BoardModel _board;
        private Func<int, int, Vector2> _cellCenterInBoard;
        private Func<string, bool> _isUseful;
        private RectTransform _boardArea;
        private RectTransform _bubble;
        private RectTransform _fingerRt;
        private RectTransform _trailRt;
        private RectTransform _startRing;
        private int _rounds;
        private int _shownTimes;
        private bool _active;
        private Coroutine _animCo;

        public bool IsActive => _active;

        public void Show(
            RectTransform overlayParent,
            RectTransform boardArea,
            BoardModel board,
            Func<int, int, Vector2> cellCenterInBoard,
            Func<string, bool> isUseful)
        {
            _boardArea = boardArea;
            _board = board;
            _cellCenterInBoard = cellCenterInBoard;
            _isUseful = isUseful;
            _active = true;

            var rt = (RectTransform)transform;
            rt.SetParent(overlayParent, false);
            UiKit.Stretch(rt);

            // 小灵气泡置棋盘上方（不遮挡棋盘操作）
            _bubble = GuideOverlays.CreateLingGuideBubble(rt, GuideOverlays.DragHintTip, maxWidth: 560f, portraitSize: 108f, textSize: 28);
            float boardBottomPlusH = boardArea != null && boardArea.rect.height > 10f
                ? boardArea.rect.height + 110f
                : (Battle.BattleLayoutMetrics.BoardRows * Battle.BattleLayoutMetrics.BoardCellSize + Battle.BattleLayoutMetrics.BoardBottomOffset) * 1.44f + 46f;
            UiKit.AnchorBottom(_bubble, boardBottomPlusH, _bubble.sizeDelta.x, _bubble.sizeDelta.y);

            // 棋盘局部手势轨
            _trailRt = UiKit.CreateImage("DragTrail", boardArea, new Color(1f, 0.90f, 0.45f, 0.65f)).rectTransform;
            _trailRt.gameObject.SetActive(false);

            var ringImg = UiKit.CreateImage("StartRing", boardArea, Color.white);
            ringImg.sprite = UiSprites.Circle(new Color(1f, 0.9f, 0.4f, 0.25f), UiTheme.Gold, 5f, 96);
            _startRing = ringImg.rectTransform;
            _startRing.sizeDelta = new Vector2(120f, 120f);
            _startRing.gameObject.SetActive(false);

            var fingerImg = UiKit.CreateImage("FingerDot", boardArea, Color.white);
            fingerImg.sprite = UiSprites.Circle(new Color(1f, 0.98f, 0.88f, 0.95f), UiTheme.Gold, 6f, 96);
            _fingerRt = fingerImg.rectTransform;
            _fingerRt.sizeDelta = new Vector2(68f, 68f);
            _fingerRt.gameObject.SetActive(false);

            RestartLoop(0.35f);
        }

        public void NotifyFruitless()
        {
            if (!_active) return;
            RestartLoop(0.2f);
        }

        public void Dismiss(string reason)
        {
            if (!_active) return;
            _active = false;
            if (_animCo != null) StopCoroutine(_animCo);
            AnalyticsService.Instance.TrackTutorialStep("drag_hint_dismissed", new Dictionary<string, object>
            {
                ["reason"] = reason ?? "matched",
                ["rounds"] = _rounds,
            });
            if (_trailRt != null) Destroy(_trailRt.gameObject);
            if (_startRing != null) Destroy(_startRing.gameObject);
            if (_fingerRt != null) Destroy(_fingerRt.gameObject);
            Destroy(gameObject);
        }

        private void RestartLoop(float initialDelay)
        {
            if (_animCo != null) StopCoroutine(_animCo);
            _animCo = StartCoroutine(HintLoopRoutine(initialDelay));
        }

        private IEnumerator HintLoopRoutine(float initialDelay)
        {
            yield return new WaitForSeconds(initialDelay);
            while (_active && _board != null)
            {
                var path = DragHintPathFinder.FindPath(_board, _isUseful);
                if (!path.HasValue)
                {
                    HideGesture();
                    yield return new WaitForSeconds(0.6f);
                    continue;
                }

                _shownTimes++;
                if (_rounds < 8) _rounds++;
                if (_shownTimes == 1)
                {
                    AnalyticsService.Instance.TrackTutorialStep("drag_hint_shown", new Dictionary<string, object> { ["times"] = _shownTimes });
                }

                var p = path.Value;
                Vector2 fromPos = _cellCenterInBoard(p.FromR, p.FromC);
                Vector2 toPos = _cellCenterInBoard(p.ToR, p.ToC);
                Vector2 diff = toPos - fromPos;
                float dist = diff.magnitude;
                float angle = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;

                if (_trailRt != null)
                {
                    _trailRt.gameObject.SetActive(true);
                    _trailRt.anchorMin = _trailRt.anchorMax = new Vector2(0f, 1f);
                    _trailRt.pivot = new Vector2(0f, 0.5f);
                    _trailRt.anchoredPosition = fromPos;
                    _trailRt.sizeDelta = new Vector2(dist, 24f);
                    _trailRt.localRotation = Quaternion.Euler(0f, 0f, angle);
                }
                if (_startRing != null)
                {
                    _startRing.gameObject.SetActive(true);
                    _startRing.anchorMin = _startRing.anchorMax = new Vector2(0f, 1f);
                    _startRing.pivot = new Vector2(0.5f, 0.5f);
                    _startRing.anchoredPosition = fromPos;
                }
                if (_fingerRt != null)
                {
                    _fingerRt.gameObject.SetActive(true);
                    _fingerRt.anchorMin = _fingerRt.anchorMax = new Vector2(0f, 1f);
                    _fingerRt.pivot = new Vector2(0.5f, 0.5f);
                }

                for (int sweep = 0; sweep < 3 && _active; sweep++)
                {
                    float t = 0f;
                    const float dur = 1.45f;
                    while (t < dur && _active)
                    {
                        t += Time.deltaTime;
                        float u = Mathf.Clamp01(t / dur);
                        float ease = u < 0.5f ? 2f * u * u : 1f - Mathf.Pow(-2f * u + 2f, 2f) * 0.5f;
                        if (_fingerRt != null)
                        {
                            _fingerRt.anchoredPosition = Vector2.Lerp(fromPos, toPos, ease);
                            float s = 1f + 0.14f * Mathf.Sin(u * Mathf.PI);
                            _fingerRt.localScale = new Vector3(s, s, 1f);
                        }
                        yield return null;
                    }
                    yield return new WaitForSeconds(0.4f);
                }
                HideGesture();
                yield return new WaitForSeconds(0.7f);
            }
        }

        private void HideGesture()
        {
            if (_trailRt != null) _trailRt.gameObject.SetActive(false);
            if (_startRing != null) _startRing.gameObject.SetActive(false);
            if (_fingerRt != null) _fingerRt.gameObject.SetActive(false);
        }

        private void OnDestroy()
        {
            if (_trailRt != null) Destroy(_trailRt.gameObject);
            if (_startRing != null) Destroy(_startRing.gameObject);
            if (_fingerRt != null) Destroy(_fingerRt.gameObject);
        }
    }

    // ═══════════ 1-1~1-3 连击/克制即时教学引擎（1:1 battleCoach.ts） ═══════════

    public sealed class BattleCoachEngine
    {
        private int _singleStreak;
        private int _resistStreak;

        public static string CounterElementOf(string enemyElement)
        {
            var map = BalanceDatabase.Instance?.Root?.Combat?.ElementCounters;
            if (map != null)
            {
                foreach (var kv in map)
                {
                    if (kv.Value == enemyElement) return kv.Key;
                }
            }
            switch (enemyElement)
            {
                case "wood": return "metal";
                case "earth": return "wood";
                case "water": return "earth";
                case "fire": return "water";
                case "metal": return "fire";
                default: return "metal";
            }
        }

        public static string ResistedElementOf(string enemyElement)
        {
            var map = BalanceDatabase.Instance?.Root?.Combat?.ElementCounters;
            if (map != null && map.TryGetValue(enemyElement ?? "", out var r)) return r;
            switch (enemyElement)
            {
                case "metal": return "wood";
                case "wood": return "earth";
                case "earth": return "water";
                case "water": return "fire";
                case "fire": return "metal";
                default: return "wood";
            }
        }

        public (string topic, string kind, string flag, string text)? EvaluateTurn(StageDef stage, int totalCombo, HashSet<string> matchedOrbs, string enemyElement)
        {
            if (stage == null || stage.Chapter != 1 || stage.Index > 3) return null;
            var pd = PlayerData.Instance;
            bool comboDone = pd.IsTutorialDone("comboHint");
            bool counterDone = pd.IsTutorialDone("counterHint");
            if (comboDone && counterDone) return null;

            string counterEl = CounterElementOf(enemyElement);
            string resistEl = ResistedElementOf(enemyElement);
            bool hitCounter = matchedOrbs != null && matchedOrbs.Contains(counterEl);
            bool hitResist = matchedOrbs != null && matchedOrbs.Contains(resistEl);

            _singleStreak = totalCombo <= 1 ? _singleStreak + 1 : 0;
            _resistStreak = hitCounter ? 0 : (hitResist ? _resistStreak + 1 : 0);

            if (!comboDone && totalCombo >= 2)
                return ("combo", "praise", "comboHint", "连击了！一次多消几组，伤害更高～");
            if (!counterDone && hitCounter)
                return ("counter", "praise", "counterHint", $"{BalanceDatabase.ElementName(counterEl)}克{BalanceDatabase.ElementName(enemyElement)}，这一下更疼！");
            if (!comboDone && _singleStreak >= 3)
                return ("combo", "nudge", "comboHint", "一次多消几组，连击会更疼～");
            if (!counterDone && _resistStreak >= 2)
                return ("counter", "nudge", "counterHint", $"这怪是{BalanceDatabase.ElementName(enemyElement)}，消{BalanceDatabase.ElementName(counterEl)}珠才克它～");

            return null;
        }
    }

    // ═══════════ 6. 飞资源抛物线特效 & 局外庆祝粒子（1:1 ResourceFlyFx.ts + SceneFx.ts） ═══════════

    public static class ResourceFlyFx
    {
        public static void SpawnFlyToTopBar(string iconPath, int count = 6, Vector2? startDesign = null)
        {
            var layer = PortraitViewport.OverlayLayer;
            if (layer == null || string.IsNullOrEmpty(iconPath)) return;
            Vector2 origin = startDesign ?? new Vector2(0f, -120f);
            Vector2 dest = new Vector2(280f, PortraitViewport.DesignH * 0.5f - 80f);
            for (int i = 0; i < Mathf.Clamp(count, 1, 10); i++)
            {
                var ic = UiKit.CreateSpriteImage($"Fly_{i}", layer, iconPath, preserveAspect: true);
                var rt = UiKit.AnchorCenter((RectTransform)ic.transform, origin.x, origin.y, 44f, 44f);
                var fly = ic.gameObject.AddComponent<ParabolicFlyItem>();
                fly.Launch(origin + new Vector2(UnityEngine.Random.Range(-70f, 70f), UnityEngine.Random.Range(-50f, 50f)), dest, 0.52f + i * 0.045f, i * 0.04f);
            }
        }
    }

    public static class SceneFx
    {
        public static void SpawnSparkBurst(RectTransform parent, Vector2 center, Color color, int count = 14)
        {
            if (parent == null) return;
            for (int i = 0; i < count; i++)
            {
                var p = UiKit.CreateImage($"Spark_{i}", parent, color);
                p.sprite = UiSprites.SoftGoldHalo();
                float sz = UnityEngine.Random.Range(18f, 38f);
                var rt = UiKit.AnchorCenter((RectTransform)p.transform, center.x, center.y, sz, sz);
                var sp = p.gameObject.AddComponent<SparkParticleItem>();
                float ang = (i / (float)count) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.25f, 0.25f);
                float spd = UnityEngine.Random.Range(180f, 440f);
                sp.Init(new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), UnityEngine.Random.Range(0.45f, 0.78f));
            }
        }

        /// <summary>
        /// 局外灵宠养成/升星/收服五行专属手绘微粒爆发（火苗升腾 / 雪片飘旋 / 翠叶翻飞 / 雷星疾闪 / 岩晶坠落）。
        /// </summary>
        public static void SpawnElementalBurst(RectTransform parent, Vector2 center, string element, int count = 14)
        {
            if (parent == null) return;
            var phys = ElementalVfxCatalog.ParticlePhysicsOf(element);
            var moteSp = AssetLoader.LoadSpriteSync(phys.MoteSpritePath);
            bool handPainted = moteSp != null;
            Color tint = handPainted ? Color.white : UiTheme.ElementColor(element);
            // UI 坐标 Y 向上，物理向下重力对应 -Gravity750
            float uiGravY = -phys.Gravity750 * 1.15f;
            for (int i = 0; i < count; i++)
            {
                var p = UiKit.CreateImage($"ElMote_{i}", parent, tint);
                p.sprite = handPainted ? moteSp : UiSprites.SoftGoldHalo();
                p.preserveAspect = true;
                float sz = UnityEngine.Random.Range(24f, 44f) * phys.SizeMul;
                var rt = UiKit.AnchorCenter((RectTransform)p.transform, center.x, center.y, sz, sz);
                rt.localEulerAngles = new Vector3(0f, 0f, UnityEngine.Random.Range(0f, 360f));
                var sp = p.gameObject.AddComponent<SparkParticleItem>();
                float ang = (i / (float)Mathf.Max(1, count)) * Mathf.PI * 2f + UnityEngine.Random.Range(-0.28f, 0.28f);
                float spd = UnityEngine.Random.Range(200f, 480f) * phys.SpeedMul;
                float spin = (i % 2 == 0 ? 1f : -1f) * phys.SpinDegPerSec * UnityEngine.Random.Range(0.65f, 1.25f);
                sp.Init(new Vector2(Mathf.Cos(ang) * spd, Mathf.Sin(ang) * spd), UnityEngine.Random.Range(0.52f, 0.88f), uiGravY, spin);
            }
        }
    }

    internal sealed class GuidePulseTicker : MonoBehaviour
    {
        private float _t;
        private void Update()
        {
            _t += Time.unscaledDeltaTime * 3.2f;
            float s = 1f + 0.09f * Mathf.Sin(_t);
            transform.localScale = new Vector3(s, s, 1f);
        }
    }

    internal sealed class GuideBounceTicker : MonoBehaviour
    {
        public float Amplitude = 14f;
        private Vector2 _basePos;
        private bool _inited;
        private float _t;
        private void Update()
        {
            var rt = (RectTransform)transform;
            if (!_inited) { _basePos = rt.anchoredPosition; _inited = true; }
            _t += Time.unscaledDeltaTime * 4.5f;
            rt.anchoredPosition = _basePos + new Vector2(0f, Mathf.Sin(_t) * Amplitude);
        }
    }

    internal sealed class GuideSpinTicker : MonoBehaviour
    {
        public float SpeedDeg = 22f;
        private void Update() => transform.Rotate(0f, 0f, -SpeedDeg * Time.unscaledDeltaTime);
    }

    internal sealed class GuideAutoFade : MonoBehaviour
    {
        public float Duration = 4.2f;
        private float _t;
        private CanvasGroup _cg;
        private void Start() => _cg = GetComponent<CanvasGroup>() ?? gameObject.AddComponent<CanvasGroup>();
        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t >= Duration) { Destroy(gameObject); return; }
            if (_cg == null) _cg = GetComponent<CanvasGroup>();
            if (_t > Duration - 0.45f && _cg != null)
            {
                var pop = GetComponent<TooltipPopEntrance>();
                if (pop != null && pop.enabled) pop.enabled = false;
                _cg.alpha = Mathf.Clamp01((Duration - _t) / 0.45f);
            }
        }
    }

    internal sealed class ParabolicFlyItem : MonoBehaviour
    {
        private Vector2 _start, _ctrl, _end;
        private float _dur, _delay, _t;
        public void Launch(Vector2 start, Vector2 end, float dur, float delay)
        {
            _start = start;
            _end = end;
            _ctrl = (start + end) * 0.5f + new Vector2(UnityEngine.Random.Range(-140f, 140f), 160f);
            _dur = dur;
            _delay = delay;
        }
        private void Update()
        {
            _t += Time.unscaledDeltaTime;
            if (_t < _delay) return;
            float u = Mathf.Clamp01((_t - _delay) / _dur);
            if (u >= 1f) { Destroy(gameObject); return; }
            float inv = 1f - u;
            Vector2 p = inv * inv * _start + 2f * inv * u * _ctrl + u * u * _end;
            var rt = (RectTransform)transform;
            rt.anchoredPosition = p;
            float s = Mathf.Lerp(1.1f, 0.55f, u);
            rt.localScale = new Vector3(s, s, 1f);
        }
    }

    internal sealed class SparkParticleItem : MonoBehaviour
    {
        private Vector2 _vel;
        private float _life, _t;
        private float _gravityY;
        private float _spinDeg;
        private Image _img;
        public void Init(Vector2 vel, float life, float gravityY = 0f, float spinDeg = 0f)
        {
            _vel = vel;
            _life = life;
            _gravityY = gravityY;
            _spinDeg = spinDeg;
            _img = GetComponent<Image>();
        }
        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            _t += dt;
            if (_t >= _life) { Destroy(gameObject); return; }
            var rt = (RectTransform)transform;
            _vel.y += _gravityY * dt;
            rt.anchoredPosition += _vel * dt;
            _vel *= 0.94f;
            if (Mathf.Abs(_spinDeg) > 0.1f)
            {
                rt.Rotate(0f, 0f, _spinDeg * dt);
            }
            if (_img != null)
            {
                var c = _img.color;
                c.a = Mathf.Clamp01(1f - _t / _life);
                _img.color = c;
            }
        }
    }
}
