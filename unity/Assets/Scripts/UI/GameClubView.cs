#if (UNITY_WEIXINMINIGAME || UNITY_MINIGAME || WEIXINMINIGAME || TUANJIE_WEIXINMINIGAME) && WECHAT_WASM_SDK && !UNITY_EDITOR
#define PETTOWER_WX_CLUB
#endif
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading.Tasks;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;
#if PETTOWER_WX_CLUB
using WeChatWASM;
#endif

namespace PetTower.UI
{
    /// <summary>
    /// 微信游戏圈标准福利弹窗（1:1 复刻工作室 code_2 闭环 + Style A「青玉鎏金 × 宣白玉瓷」视觉统一）：
    /// 1) 顶部深墨青玉主题横幅：小灵精绘头像 + 入圈说明 + 右侧缎金/翠玉「前往游戏圈」按钮（真机叠放透明原生 WXGameClubButton）；
    /// 2) 下部标准可滚任务队列：可领优先 → 进行中 → 前置锁链待解锁 → 已领取沉底；
    /// 3) 每项任务展示 3 枚高清资源筹码（灵玉/召唤券/万能碎片/灵宠币/体力/经验）+ 进度条 + 领取/未完成/已领取态；
    /// 4) 编辑器/微信开发工具下点「前往游戏圈」支持步进模拟同步，方便直接闭环验收。
    /// </summary>
    public static class GameClubView
    {
        public static void BuildModal(
            RectTransform holder,
            RectTransform overlayRoot,
            IAppRouter router,
            Action onClose,
            Action onRebuild)
        {
            var pd = PlayerData.Instance;
            string today = DailyReset.LocalDateKey();
            GameClubService.EnsureDay(pd.Raw, today);
            var gc = GameClubService.EnsureState(pd.Raw);
            if (!gc.Seen)
            {
                gc.Seen = true;
                pd.Save();
            }

            float actualH = PortraitViewport.PhoneRoot != null && PortraitViewport.PhoneRoot.rect.height > 100f
                ? PortraitViewport.PhoneRoot.rect.height
                : PortraitViewport.DesignH;
            float modalH = Mathf.Clamp(actualH - PortraitViewport.TopSafeInsetDesign - 210f, 1320f, 1480f);
            const float modalW = 972f;

            // 外壳：Style A 宣白玉瓷 + 鎏金边 + 「微信游戏圈」牌匾 + 关闭钮
            var card = UiKit.CreateRoundedPanel("Card", holder, UiTheme.PanelBg, UiTheme.PanelBorder, 32, 4.5f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, modalW, modalH);
            UiKit.AddShadow(card, new Color(0.08f, 0.14f, 0.16f, 0.46f), 0f, -10f);

            var plaque = UiKit.CreateNamePlaque("Title", crt, "微信游戏圈", plate: "modal", width: 640f, height: 152f, fontSize: 52);
            UiKit.AnchorTop(plaque, -54f, 640f, 152f);

            var closeBtn = UiKit.CreateCloseButton(crt, onClose);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 12f, 14f, 80f, 80f);

            // 1. 顶部深墨青玉主题横幅 + 「前往游戏圈」原生热区宿主
            const float heroW = 908f;
            const float heroH = 264f;
            const float heroTop = 108f;
            var hero = UiKit.CreateRoundedPanel(
                "ClubHero",
                crt,
                UiTheme.ObsidianBg,
                UiTheme.ChampagneGold,
                26,
                3.2f,
                raycast: false);
            var hrt = UiKit.AnchorTop((RectTransform)hero.transform, heroTop, heroW, heroH);

            // 横幅内部裁切画布 + 云巅青玉柔光底图
            var clipGo = new GameObject("HeroClip", typeof(RectTransform), typeof(RectMask2D));
            clipGo.transform.SetParent(hrt, false);
            var clipRt = UiKit.Stretch((RectTransform)clipGo.transform, 4, 4, 4, 4);

            var heroBg = UiKit.CreateSpriteImage("HeroBg", clipRt, "subpackages/pkg-scene/images/bg/scene_realm.jpg", preserveAspect: false, fadeInSec: 0.18f);
            heroBg.color = new Color(0.86f, 0.94f, 0.96f, 0.32f);
            heroBg.gameObject.AddComponent<CoverAspectFitter>().Fit();

            var heroGrad = UiKit.CreateImage("HeroGrad", clipRt, UiTheme.Hex(0x0A1C24, 0.72f));
            heroGrad.sprite = UiSprites.TopDownFadeGradient();
            UiKit.Stretch((RectTransform)heroGrad.transform);

            // 左侧小灵圆框头像
            var avRing = UiKit.CreateImage("AvatarRing", hrt, Color.white);
            avRing.sprite = UiSprites.Circle(UiTheme.Hex(0x14333D), UiTheme.ChampagneGold, 4.0f, 128);
            var avrt = UiKit.AnchorTopLeft((RectTransform)avRing.transform, 22f, 44f, 152f, 152f);
            var xiaoling = UiKit.CreateSpriteImage("Xiaoling", avrt, GuideOverlays.XiaolingPath, preserveAspect: true);
            UiKit.AnchorCenter((RectTransform)xiaoling.transform, 0f, 0f, 132f, 132f);

            // 中段主标题 + 状态副标题 + 实时进度摘要胶囊
            bool joined = gc.Joined;
            var hTitle = UiKit.CreateText("HeroTitle", hrt, "加入灵宠游戏圈 · 领灵玉好礼", 36, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, useTitleFont: true, bold: false);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 188f, 22f, 466f, 46f);
            UiKit.AddOutline(hTitle, UiTheme.Hex(0x071419, 0.95f), 2.0f);

            string subLine = joined
                ? "已加入游戏圈 · 圈内点赞评论返回领奖"
                : "首次加圈领 180灵玉 + 2券 + 1500币";
            var hSub = UiKit.CreateText("HeroSub", hrt, subLine, 30, joined ? UiTheme.Hex(0x8EF0CE) : UiTheme.Hex(0xE8F2F0), TextAnchor.UpperLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hSub.transform, 188f, 76f, 456f, 84f);

            string statLine = joined
                ? $"今日：赞 {gc.DayLikes} · 评 {gc.DayComments} · 帖 {gc.DayPosts}"
                : "入圈或互动后返回同步领奖";
            var statPill = UiKit.CreatePill("StatPill", hrt, UiTheme.Hex(0x08171E, 0.88f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.55f), 1.6f);
            var sprt = UiKit.AnchorBottomLeft((RectTransform)statPill.transform, 188f, 20f, 456f, 54f);
            var statTxt = UiKit.CreateText("StatTxt", sprt, statLine, 30, UiTheme.Hex(0xF6E5BA), TextAnchor.MiddleLeft, false, true);
            UiKit.Stretch((RectTransform)statTxt.transform, 16, 4, 14, 4);

            // 右侧主 CTA：「前往游戏圈」（真机由 GameClubWatcher 在此按钮精确叠放透明原生 WXGameClubButton）
            RectTransform goBtnRt = null;
            var goBtn = UiKit.CreateActionButton("GoGameClubBtn", hrt, "前往游戏圈", null, 226f, 92f, "gold", () =>
            {
                if (Application.isEditor || PlatformService.IsDevtools)
                {
                    GameClubService.SimulateStep(PlayerData.Instance.Raw, DailyReset.LocalDateKey());
                    PlayerData.Instance.Save();
                    AudioManager.PlayRewardGet();
                    UiKit.ShowToast("开发工具模拟：已同步加圈及点赞/评论/发帖+1");
                    onRebuild?.Invoke();
                    return;
                }
                UiKit.ShowToast("正在前往微信游戏圈…");
            }, fontSize: 34);
            goBtnRt = UiKit.AnchorTopRight((RectTransform)goBtn.transform, 20f, 34f, 226f, 92f);

            // 右下辅助「刷新进度」按钮（≥ 62px 高满足 1080p 人体工学触控红线）
            var syncBtn = UiKit.CreatePill("SyncProgressBtn", hrt, UiTheme.Hex(0x143840, 0.94f), new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.72f), 1.8f, raycast: true);
            var syrt = UiKit.AnchorBottomRight((RectTransform)syncBtn.transform, 20f, 24f, 226f, 64f);
            var syTxt = UiKit.CreateText("SyncTxt", syrt, "刷新同步进度", 30, UiTheme.Hex(0xC6F7E8), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)syTxt.transform, 6, 2, 6, 2);
            var syBtnComp = syncBtn.gameObject.AddComponent<Button>();
            syBtnComp.targetGraphic = syncBtn;
            syBtnComp.transition = Selectable.Transition.None;
            syncBtn.gameObject.AddComponent<PressScaleFeedback>();
            syBtnComp.onClick.AddListener(() =>
            {
                AudioManager.PlayUiClick(0.72f);
                if (Application.isEditor || PlatformService.IsDevtools)
                {
                    UiKit.ShowToast("开发工具请点上方「前往游戏圈」模拟同步");
                    return;
                }
                if (!GameClubWatcher.TryManualSync(goBtnRt))
                {
                    UiKit.ShowToast("请在微信小游戏客户端内同步游戏圈进度");
                }
            });

            // 2. 中段分隔说明条
            float secTop = heroTop + heroH + 16f;
            int claimable = GameClubService.ClaimableCount(pd.Raw, today);
            string listHdrText = claimable > 0
                ? $"◆ 游戏圈福利任务（当前可领 {claimable} 项）"
                : "◆ 游戏圈福利任务（每日 0 点刷新日常互动）";
            var secHdr = UiKit.CreateText("ListHdr", crt, listHdrText, 30, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)secHdr.transform, 42f, secTop, 880f, 38f);

            // 3. 任务排序：可领优先 → 已解锁进行中 → 前置未解锁 → 已领取沉底（1:1 对齐 code_2）
            var order = new List<int>(GameClubService.Tasks.Length);
            for (int pass = 0; pass < 4; pass++)
            {
                for (int i = 0; i < GameClubService.Tasks.Length; i++)
                {
                    bool taken = GameClubService.IsTaskTaken(pd.Raw, today, i);
                    bool unlocked = GameClubService.IsTaskUnlocked(pd.Raw, i);
                    bool can = GameClubService.CanClaimTask(pd.Raw, today, i);
                    if (pass == 0 && can) order.Add(i);
                    else if (pass == 1 && unlocked && !taken && !can) order.Add(i);
                    else if (pass == 2 && !unlocked && !taken) order.Add(i);
                    else if (pass == 3 && taken) order.Add(i);
                }
            }

            float listTop = secTop + 42f;
            var (sr, _, contentRt) = UiKit.CreateVerticalScrollView(
                "ClubTaskScroll", crt,
                left: 34f, bottom: 32f, right: 34f, top: listTop,
                spacing: 14f,
                padding: new RectOffset(4, 4, 4, 24));

            for (int k = 0; k < order.Count; k++)
            {
                int taskIdx = order[k];
                BuildTaskCard(contentRt, taskIdx, today, goBtnRt, () =>
                {
                    var got = GameClubService.ClaimTask(PlayerData.Instance.Raw, DailyReset.LocalDateKey(), taskIdx);
                    if (got == null) return;
                    PlayerData.Instance.Save();
                    AudioManager.PlayRewardGet();
                    PlatformService.VibrateShort("medium");
                    var parts = new List<string>(got.Count);
                    for (int r = 0; r < got.Count; r++)
                    {
                        parts.Add($"{got[r].DisplayName}×{got[r].Count}");
                    }
                    UiKit.ShowToast($"已领取游戏圈奖励：{string.Join(" · ", parts)}");
                    onRebuild?.Invoke();
                });
            }
            UiKit.FinalizeScrollLayout(sr, snapToTop: true);

            // 4. 挂载微信真机 GameClubWatcher（叠放透明原生按钮 + 遮挡隐藏 + 四步闭环解密同步）
            var watcher = card.gameObject.AddComponent<GameClubWatcher>();
            watcher.Setup(overlayRoot, goBtnRt, onRebuild);
        }

        private static void BuildTaskCard(
            RectTransform parent,
            int idx,
            string today,
            RectTransform goBtnRt,
            Action onClaim)
        {
            var pd = PlayerData.Instance;
            var t = GameClubService.Tasks[idx];
            bool taken = GameClubService.IsTaskTaken(pd.Raw, today, idx);
            bool unlocked = GameClubService.IsTaskUnlocked(pd.Raw, idx);
            bool can = GameClubService.CanClaimTask(pd.Raw, today, idx);
            int cur = Mathf.Min(t.Need, GameClubService.GetTaskValue(pd.Raw, today, idx));

            Color cardBg = can
                ? UiTheme.Hex(0xFFF9E9)
                : ((!unlocked || taken) ? UiTheme.Hex(0xE8E4D8) : UiTheme.Hex(0xF7F4EA));
            Color cardBorder = can
                ? UiTheme.ChampagneGold
                : ((!unlocked || taken) ? UiTheme.Hex(0xC6C0AE) : UiTheme.PanelBorderSoft);

            var row = UiKit.CreateRoundedPanel($"ClubTask_{t.Id}", parent, cardBg, cardBorder, 20, can ? 3.0f : 2.0f);
            var rrt = (RectTransform)row.transform;
            UiKit.SetLayoutHeight(row, 186f);

            // 左上：任务名 + 日常/里程碑角标
            Color titleCol = taken ? UiTheme.TextDisabled : (!unlocked ? UiTheme.Hex(0x6E787A) : UiTheme.TextMain);
            var tagPill = UiKit.CreatePill(
                "Tag",
                rrt,
                t.Daily ? UiTheme.Hex(0x1D685E) : UiTheme.Hex(0xA67428),
                Color.clear,
                0f);
            var tagRt = UiKit.AnchorTopLeft((RectTransform)tagPill.transform, 18f, 14f, 88f, 38f);
            var tagTxt = UiKit.CreateText("T", tagRt, t.Daily ? "日常" : "成就", 30, Color.white, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tagTxt.transform);

            var nameTxt = UiKit.CreateText("Name", rrt, t.Name, 33, titleCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)nameTxt.transform, 116f, 12f, 540f, 42f);

            // 底部整行：3 枚高清资源奖励筹码（独享整行宽，按字长动态舒展宽度，零折行零碰撞！）
            float chipX = 16f;
            if (t.Rewards != null)
            {
                for (int i = 0; i < t.Rewards.Length; i++)
                {
                    var rew = t.Rewards[i];
                    var chip = UiKit.CreateRoundedPanel(
                        $"Rew_{i}",
                        rrt,
                        taken ? UiTheme.Hex(0xDFDACB) : UiTheme.Hex(0xEDE6D3),
                        new Color(UiTheme.PanelBorder.r, UiTheme.PanelBorder.g, UiTheme.PanelBorder.b, 0.65f),
                        14,
                        1.4f);
                    string valStr = $"{rew.DisplayName}×{rew.Count}";
                    int cjkCount = 0;
                    for (int ci = 0; ci < valStr.Length; ci++) if (valStr[ci] > 127) cjkCount++;
                    int asciiCount = valStr.Length - cjkCount;
                    float cw = Mathf.Clamp(cjkCount * 32f + asciiCount * 19f + 68f, 184f, 304f);
                    var crt = UiKit.AnchorBottomLeft((RectTransform)chip.transform, chipX, 14f, cw, 54f);
                    var ic = UiKit.CreateSpriteImage("Ic", crt, rew.IconPath, preserveAspect: true);
                    if (taken || !unlocked) ic.color = new Color(0.82f, 0.82f, 0.82f, 0.78f);
                    UiKit.AnchorTopLeft((RectTransform)ic.transform, 8f, 8f, 38f, 38f);
                    var txt = UiKit.CreateText("V", crt, valStr, 30, taken ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)txt.transform, 50f, 4f, cw - 54f, 46f);
                    chipX += cw + 10f;
                }
            }

            // 中段进度条 / 前置锁链说明
            if (!unlocked && !taken)
            {
                string preName = t.PreId >= 0 && t.PreId < GameClubService.Tasks.Length
                    ? GameClubService.Tasks[t.PreId].Name
                    : "前置任务";
                var lockIc = UiKit.CreateImage("LockIc", rrt, new Color(0.45f, 0.50f, 0.52f, 0.90f));
                lockIc.sprite = UiSprites.PadlockIcon();
                lockIc.preserveAspect = true;
                UiKit.AnchorTopLeft((RectTransform)lockIc.transform, 18f, 64f, 32f, 32f);

                var lockTxt = UiKit.CreateText("LockTip", rrt, $"完成并领取「{preName}」后解锁", 30, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)lockTxt.transform, 56f, 60f, 620f, 38f);

                var lockBadge = UiKit.CreateRoundedPanel("LockBadge", rrt, UiTheme.Hex(0xD8D3C4), UiTheme.Hex(0xB4AE9D), 16, 1.8f, raycast: true);
                var lbrt = UiKit.AnchorTopRight((RectTransform)lockBadge.transform, 20f, 20f, 174f, 76f);
                var lbTxt = UiKit.CreateText("L", lbrt, "未解锁", 30, UiTheme.TextDisabled, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)lbTxt.transform);
                var lbBtn = lockBadge.gameObject.AddComponent<Button>();
                lbBtn.targetGraphic = lockBadge;
                lbBtn.transition = Selectable.Transition.None;
                lockBadge.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.96f;
                lbBtn.onClick.AddListener(() =>
                {
                    AudioManager.PlayErrorDenied();
                    UiKit.ShowToast($"请先完成并领取「{preName}」");
                });
                return;
            }

            float ratio = cur / (float)Mathf.Max(1, t.Need);
            var (barRt, _) = UiKit.CreateLinearProgressBar(
                rrt,
                width: 440f,
                height: 24f,
                ratio: ratio,
                fillColor: can || cur >= t.Need ? UiTheme.Success : UiTheme.Gold,
                trackColor: UiTheme.Hex(0xDBD4C0));
            UiKit.AnchorTopLeft(barRt, 18f, 66f, 440f, 24f);

            var progTxt = UiKit.CreateText("Prog", rrt, $"{cur}/{t.Need}", 30, can ? UiTheme.TextPositive : UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)progTxt.transform, 472f, 60f, 156f, 36f);

            // 右栏状态按钮（与底行筹码零碰撞）
            if (taken)
            {
                var stamp = UiKit.CreateClaimedStamp(rrt, "已领取", 142f, 52f);
                UiKit.AnchorTopRight(stamp, 30f, 32f, 142f, 52f);
            }
            else if (can)
            {
                var claimBtn = UiKit.CreateActionButton("ClaimBtn", rrt, "领取", null, 174f, 76f, "success", onClaim, fontSize: 34);
                var cbrt = UiKit.AnchorTopRight((RectTransform)claimBtn.transform, 20f, 20f, 174f, 76f);
                var dot = UiKit.CreateImage("Dot", cbrt, Color.white);
                dot.sprite = UiSprites.Circle(UiTheme.Hex(0xE85A4A), Color.white, 2.2f, 36);
                UiKit.AnchorTopRight((RectTransform)dot.transform, -4f, -4f, 22f, 22f);
            }
            else
            {
                var todoBtn = UiKit.CreateActionButton("TodoBtn", rrt, "未完成", null, 174f, 76f, "cream", () =>
                {
                    if (GameClubWatcher.TryManualSync(goBtnRt)) return;
                    UiKit.ShowToast("请点上方「前往游戏圈」完成后返回领奖");
                }, fontSize: 31);
                UiKit.AnchorTopRight((RectTransform)todoBtn.transform, 20f, 20f, 174f, 76f);
            }
        }
    }

    /// <summary>
    /// 微信真机游戏圈原生桥接与四步闭环同步守护器（1:1 对齐工作室 code_2 GameClubWatcher）：
    /// 1) 后台静默回流同步（切回前台时自动刷新入圈/点赞/评论/发帖进度并亮红点）；
    /// 2) 弹窗打开且布局稳定 0.12s 后，在「前往游戏圈」按钮处精确叠放透明原生 WXGameClubButton（CSS 逻辑像素），
    ///    一旦上方出现任何遮挡弹层立即 Hide()、销毁时立即 Destroy()，彻底零穿透；
    /// 3) 严格执行四步闭环：WxPrivacyGate.EnsurePrivacy → GetSetting/Authorize("scope.gameClubData")/OpenSetting
    ///    → EnsureWxSessionReady(/gameclub/session) → WX.GetGameClubData → /gameclub/sync 解密入账；
    /// 4) 切回后按 0.25s / 1.5s / 4.0s / 7.5s 轮询吸收微信侧 1~5s 异步落库延迟。
    /// </summary>
    public sealed class GameClubWatcher : MonoBehaviour
    {
        /// <summary>最近一次游戏圈同步诊断摘要（展示于设置页 5 连点「账号诊断信息」窗，便于真机排查）。</summary>
        public static string LastDiag { get; private set; } = "未同步";

        private RectTransform _overlayRoot;
        private RectTransform _goBtn;
#if PETTOWER_WX_CLUB
        private static bool _bgHooked;
        private static bool _globalSyncing;
        private static bool _resyncQueued;
        private static bool _resyncInteractive;
        private static bool _wxSessionSynced;
        private static string _lastSyncErr;
        private static bool _lastSyncOk;
        private static float _lastAutoToastAt = -999f;
        private static event Action Synced;

        private WXGameClubButton _wxBtn;
        private bool _wxShown;
        private Action<OnShowListenerResult> _onShowCb;
        private Action _syncedCb;
#endif

        public static void EnsureBackgroundHook()
        {
#if PETTOWER_WX_CLUB
            if (_bgHooked || PlatformService.IsDevtools) return;
            _bgHooked = true;
            WX.OnShow(_ =>
            {
                var gc = GameClubService.EnsureState(PlayerData.Instance.Raw);
                if (gc.Seen || gc.Joined)
                {
                    GameCoroutineRunner.Run(SyncRoutine(false, null));
                }
            });
            var cur = GameClubService.EnsureState(PlayerData.Instance.Raw);
            if (cur.Seen || cur.Joined)
            {
                GameCoroutineRunner.Run(SyncRoutine(false, null));
            }
#endif
        }

        public static bool TryManualSync(RectTransform goBtn)
        {
#if PETTOWER_WX_CLUB
            if (PlatformService.IsDevtools) return false;
            string today = DailyReset.LocalDateKey();
            int before = GameClubService.ClaimableCount(PlayerData.Instance.Raw, today);
            UiKit.ShowToast("正在同步游戏圈进度…");
            GameCoroutineRunner.Run(SyncRoutine(true, err =>
            {
                int after = GameClubService.ClaimableCount(PlayerData.Instance.Raw, DailyReset.LocalDateKey());
                if (after > before)
                {
                    UiKit.ShowToast("已同步游戏圈进度，快领奖吧！");
                    return;
                }
                if (!string.IsNullOrEmpty(err))
                {
                    UiKit.ShowToast(err, 2.6f);
                }
                else if (_lastSyncOk && !GameClubService.EnsureState(PlayerData.Instance.Raw).Joined)
                {
                    UiKit.ShowToast("尚未检测到入圈：请点「前往游戏圈」并在圈内点加入后返回", 2.6f);
                }
                else
                {
                    UiKit.ShowToast("暂未检测到新进度，请确认圈内互动后稍候再试", 2.2f);
                }
            }));
            return true;
#else
            _ = goBtn;
            return false;
#endif
        }

        public void Setup(RectTransform overlayRoot, RectTransform goBtn, Action onRebuild)
        {
            _overlayRoot = overlayRoot;
            _goBtn = goBtn;
#if PETTOWER_WX_CLUB
            if (!PlatformService.IsDevtools)
            {
                _syncedCb = () =>
                {
                    if (this != null && _overlayRoot != null)
                    {
                        onRebuild?.Invoke();
                    }
                };
                Synced += _syncedCb;
                _onShowCb = _ =>
                {
                    if (this != null && isActiveAndEnabled)
                    {
                        StartCoroutine(PollOnReturn());
                    }
                };
                WX.OnShow(_onShowCb);
                StartCoroutine(PlaceNativeWhenSettled());
                GameCoroutineRunner.Run(SyncRoutine(true, err =>
                {
                    if (string.IsNullOrEmpty(err) || this == null || _overlayRoot == null) return;
                    if (Time.realtimeSinceStartup - _lastAutoToastAt >= 3f)
                    {
                        _lastAutoToastAt = Time.realtimeSinceStartup;
                        UiKit.ShowToast(err, 2.6f);
                    }
                }));
            }
#else
            _ = onRebuild;
#endif
        }

        private void Update()
        {
#if PETTOWER_WX_CLUB
            if (_wxBtn == null || _overlayRoot == null) return;
            bool topMost = _overlayRoot.parent != null
                && _overlayRoot.GetSiblingIndex() == _overlayRoot.parent.childCount - 1;
            if (topMost && !_wxShown)
            {
                _wxBtn.Show();
                _wxShown = true;
            }
            else if (!topMost && _wxShown)
            {
                _wxBtn.Hide();
                _wxShown = false;
            }
#endif
        }

        private void OnDestroy()
        {
#if PETTOWER_WX_CLUB
            if (_syncedCb != null)
            {
                Synced -= _syncedCb;
                _syncedCb = null;
            }
            if (_onShowCb != null)
            {
                try { WX.OffShow(_onShowCb); } catch { /* ignore */ }
                _onShowCb = null;
            }
            DestroyNative();
#endif
        }

#if PETTOWER_WX_CLUB
        private IEnumerator PollOnReturn()
        {
            int before = GameClubService.ClaimableCount(PlayerData.Instance.Raw, DailyReset.LocalDateKey());
            float[] delays = { 0.25f, 1.5f, 4.0f, 7.5f };
            float prev = 0f;
            for (int i = 0; i < delays.Length; i++)
            {
                float d = delays[i];
                yield return new WaitForSecondsRealtime(d - prev);
                prev = d;
                if (this == null || _overlayRoot == null) yield break;
                if (GameClubService.ClaimableCount(PlayerData.Instance.Raw, DailyReset.LocalDateKey()) > before) yield break;

                string pollErr = null;
                yield return SyncRoutine(i == 0, e => pollErr = e);
                if (GameClubService.ClaimableCount(PlayerData.Instance.Raw, DailyReset.LocalDateKey()) > before) yield break;
                if (i == 0 && !string.IsNullOrEmpty(pollErr))
                {
                    if (Time.realtimeSinceStartup - _lastAutoToastAt >= 3f)
                    {
                        _lastAutoToastAt = Time.realtimeSinceStartup;
                        UiKit.ShowToast(pollErr, 2.6f);
                    }
                    yield break;
                }
            }
        }

        private IEnumerator PlaceNativeWhenSettled()
        {
            float still = 0f;
            float until = Time.realtimeSinceStartup + 1.5f;
            Rect last = default;
            while (_goBtn != null && still < 0.12f && Time.realtimeSinceStartup < until)
            {
                yield return null;
                if (_goBtn == null || _overlayRoot == null) yield break;
                Canvas.ForceUpdateCanvases();
                Rect now = ScreenRect(_goBtn);
                bool moved = Mathf.Abs(now.x - last.x) > 0.5f || Mathf.Abs(now.y - last.y) > 0.5f
                    || Mathf.Abs(now.width - last.width) > 0.5f || Mathf.Abs(now.height - last.height) > 0.5f
                    || now.width < 4f || now.height < 4f;
                if (moved) { last = now; still = 0f; }
                else still += Time.unscaledDeltaTime;
            }
            if (_goBtn == null || _overlayRoot == null) yield break;
            CreateNative(last);
        }

        private void CreateNative(Rect screenRect)
        {
            DestroyNative();
            if (screenRect.width < 4f || screenRect.height < 4f) return;
            try
            {
                RectInt css = ToCss(screenRect);
                _wxBtn = WX.CreateGameClubButton(new WXCreateGameClubButtonParam
                {
                    type = GameClubButtonType.text,
                    text = "　　",
                    style = new GameClubButtonStyle
                    {
                        left = css.x,
                        top = css.y,
                        width = css.width,
                        height = css.height,
                        backgroundColor = "rgba(0, 0, 0, 0)",
                        borderColor = "rgba(0, 0, 0, 0)",
                        borderWidth = 0,
                        borderRadius = 0,
                        color = "rgba(0, 0, 0, 0)",
                        textAlign = GameClubButtonTextAlign.center,
                        fontSize = Mathf.Max(16, css.height),
                        lineHeight = Mathf.Max(16, css.height),
                    },
                });
                if (_wxBtn == null) return;
                bool topMost = _overlayRoot != null && _overlayRoot.parent != null
                    && _overlayRoot.GetSiblingIndex() == _overlayRoot.parent.childCount - 1;
                if (topMost) { _wxBtn.Show(); _wxShown = true; }
                else { _wxBtn.Hide(); _wxShown = false; }
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GameClub] CreateGameClubButton failed: " + e.Message);
                _wxBtn = null;
                _wxShown = false;
            }
        }

        private void DestroyNative()
        {
            if (_wxBtn != null)
            {
                try { _wxBtn.Destroy(); } catch { /* ignore */ }
                _wxBtn = null;
            }
            _wxShown = false;
        }

        private static Rect ScreenRect(RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            float xMin = Mathf.Min(c[0].x, c[2].x);
            float xMax = Mathf.Max(c[0].x, c[2].x);
            float yMin = Mathf.Min(c[0].y, c[2].y);
            float yMax = Mathf.Max(c[0].y, c[2].y);
            return Rect.MinMaxRect(xMin, yMin, xMax, yMax);
        }

        private static RectInt ToCss(Rect screenRect)
        {
            var info = WX.GetSystemInfoSync();
            float winW = info != null ? Convert.ToSingle(info.windowWidth) : Screen.width;
            float dpr = info != null ? Convert.ToSingle(info.pixelRatio) : 1f;
            if (dpr < 1f) dpr = 1f;
            float scale = winW > 0f && Screen.width < winW * 1.5f ? dpr : 1f;
            int px = Mathf.RoundToInt(screenRect.xMin * scale);
            int py = Mathf.RoundToInt((Screen.height - screenRect.yMax) * scale);
            int pw = Mathf.Max(1, Mathf.RoundToInt(screenRect.width * scale));
            int ph = Mathf.Max(1, Mathf.RoundToInt(screenRect.height * scale));
            return new RectInt(
                Mathf.RoundToInt(px / dpr),
                Mathf.RoundToInt(py / dpr),
                Mathf.Max(1, Mathf.RoundToInt(pw / dpr)),
                Mathf.Max(1, Mathf.RoundToInt(ph / dpr)));
        }

        private static IEnumerator AskOpenClubSettingRoutine(Action<bool> done)
        {
            bool settled = false;
            bool granted = false;
            try
            {
                WX.ShowModal(new ShowModalOption
                {
                    title = "开启游戏圈数据权限",
                    content = "需要允许获取你的游戏圈加圈与互动数据，才能自动核验并发放奖励。请在设置页打开「游戏圈数据」开关。",
                    confirmText = "去开启",
                    cancelText = "暂不开启",
                    showCancel = true,
                    success = m =>
                    {
                        if (m == null || !m.confirm) { settled = true; return; }
                        WX.OpenSetting(new OpenSettingOption
                        {
                            success = s =>
                            {
                                bool ok = false;
                                try
                                {
                                    if (s != null && s.authSetting != null && s.authSetting.Count > 0)
                                        ok = s.authSetting.TryGetValue("scope.gameClubData", out bool on) && on;
                                    else
                                        ok = true;
                                }
                                catch { ok = true; }
                                granted = ok;
                                settled = true;
                            },
                            fail = _ => { settled = true; },
                        });
                    },
                    fail = _ => { settled = true; },
                });
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GameClub] openSetting failed: " + e.Message);
                settled = true;
            }
            float until = Time.realtimeSinceStartup + 60f;
            while (!settled && Time.realtimeSinceStartup < until) yield return null;
            done?.Invoke(granted);
        }

        private static IEnumerator EnsureClubScopeRoutine(bool interactive, Action<bool, string> done)
        {
            int state = 0; // 1=granted, -1=denied, 0=unset
            bool got = false;
            try
            {
                WX.GetSetting(new GetSettingOption
                {
                    success = s =>
                    {
                        try
                        {
                            if (s != null && s.authSetting != null && s.authSetting.TryGetValue("scope.gameClubData", out bool on))
                                state = on ? 1 : -1;
                        }
                        catch { state = 0; }
                        got = true;
                    },
                    fail = _ => { got = true; },
                });
            }
            catch { got = true; }

            float getUntil = Time.realtimeSinceStartup + 3f;
            while (!got && Time.realtimeSinceStartup < getUntil) yield return null;

            if (state == 1) { done?.Invoke(true, null); yield break; }

            if (state == -1)
            {
                if (!interactive)
                {
                    LastDiag = "scope=denied(bg)";
                    done?.Invoke(false, "请在微信设置中打开游戏圈数据权限后领奖");
                    yield break;
                }
                bool reopened = false;
                yield return AskOpenClubSettingRoutine(ok => reopened = ok);
                if (reopened)
                {
                    LastDiag = "scope=reopened";
                    done?.Invoke(true, null);
                    yield break;
                }
                LastDiag = "scope=denied";
                done?.Invoke(false, "请在微信设置中打开游戏圈数据权限后领奖");
                yield break;
            }

            if (!interactive)
            {
                LastDiag = "scope=unset(bg)";
                done?.Invoke(false, null);
                yield break;
            }

            bool authDone = false, authOk = false;
            string authErr = null;
            try
            {
                WX.Authorize(new AuthorizeOption
                {
                    scope = "scope.gameClubData",
                    success = _ => { authOk = true; authDone = true; },
                    fail = e => { authErr = e != null ? e.errMsg : "authorize fail"; authDone = true; },
                });
            }
            catch (Exception e) { authErr = e.Message; authDone = true; }

            float authUntil = Time.realtimeSinceStartup + 30f;
            while (!authDone && Time.realtimeSinceStartup < authUntil) yield return null;

            if (authOk)
            {
                LastDiag = "scope=authorized";
                done?.Invoke(true, null);
                yield break;
            }

            string errText = !authDone ? "authorize timeout" : (authErr ?? "authorize fail");
            var kind = GameClubService.ClassifyWxError(errText);
            Debug.LogWarning($"[GameClub] authorize scope.gameClubData failed: {errText} kind={kind}");
            if (kind == ClubWxErrKind.PrivacyNotDeclared)
            {
                LastDiag = "auth_112:" + GameClubService.ShortWxErr(errText);
                done?.Invoke(false, GameClubService.FormatWxUserError(kind, errText));
                yield break;
            }
            if (kind == ClubWxErrKind.PrivacyNotAgreed)
            {
                WxPrivacyGate.ResetForTest();
                LastDiag = "auth_privacy:" + GameClubService.ShortWxErr(errText);
                done?.Invoke(false, GameClubService.FormatWxUserError(kind, errText));
                yield break;
            }
            if (kind == ClubWxErrKind.ScopeDenied)
            {
                LastDiag = "auth_denied:" + GameClubService.ShortWxErr(errText);
                done?.Invoke(false, GameClubService.FormatWxUserError(kind, errText));
                yield break;
            }

            LastDiag = "auth_pass:" + GameClubService.ShortWxErr(errText);
            done?.Invoke(true, null);
        }

        private static IEnumerator RefreshWxSessionForClubRoutine(Action<string> done)
        {
            string wxCode = null;
            string codeErr = null;
            bool gotCode = false;
            try
            {
                WX.Login(new LoginOption
                {
                    success = r => { wxCode = r != null ? r.code : null; gotCode = true; },
                    fail = e => { codeErr = e != null ? e.errMsg : "wx.login fail"; gotCode = true; },
                });
            }
            catch (Exception e) { codeErr = e.Message; gotCode = true; }

            float codeUntil = Time.realtimeSinceStartup + 10f;
            while (!gotCode && Time.realtimeSinceStartup < codeUntil) yield return null;
            if (!gotCode || string.IsNullOrEmpty(wxCode))
            {
                done?.Invoke(codeErr ?? "wx.login timeout");
                yield break;
            }

            var task = BackendService.Instance.SyncGameClubSessionAsync(wxCode);
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted)
            {
                var ex = task.Exception?.GetBaseException();
                done?.Invoke(ex != null ? ex.Message : "session sync failed");
                yield break;
            }
            _wxSessionSynced = true;
            done?.Invoke(null);
        }

        private static IEnumerator SyncRoutine(bool interactivePrivacy, Action<string> done)
        {
            if (_globalSyncing)
            {
                _resyncQueued = true;
                if (interactivePrivacy) _resyncInteractive = true;
                while (_globalSyncing) yield return null;
                done?.Invoke(_lastSyncErr);
                yield break;
            }
            _globalSyncing = true;
            string userErr = null;
            bool syncOk = false;
            try
            {
                bool interactive = interactivePrivacy;
                do
                {
                    _resyncQueued = false;
                    userErr = null;
                    syncOk = false;

                    // Step 1: 微信官方隐私保护指引（统一走 com.gp.publish-sdk WxPrivacyGate）
                    bool privacyDone = false, privacyOk = false;
                    WxPrivacyGate.EnsurePrivacy(null, interactive, ok => { privacyOk = ok; privacyDone = true; });
                    float pUntil = Time.realtimeSinceStartup + 26f;
                    while (!privacyDone && Time.realtimeSinceStartup < pUntil) yield return null;
                    if (!privacyOk)
                    {
                        LastDiag = "privacy_not_agreed";
                        userErr = "请先同意微信隐私保护指引后再领奖";
                        break;
                    }

                    // Step 2: 校验并申请 scope.gameClubData 权限
                    bool scopeOk = true;
                    string scopeErr = null;
                    yield return EnsureClubScopeRoutine(interactive, (ok, err) => { scopeOk = ok; scopeErr = err; });
                    if (!scopeOk)
                    {
                        userErr = scopeErr;
                        break;
                    }

                    // Step 3: 确保服务端 petTower_wxSessions 具备与当前微信侧一致的 session_key（必须在 GetGameClubData 之前！）
                    bool needSessionRefresh = !_wxSessionSynced;
                    if (!needSessionRefresh)
                    {
                        bool sessDone = false, sessValid = true;
                        try
                        {
                            WX.CheckSession(new CheckSessionOption
                            {
                                success = _ => { sessValid = true; sessDone = true; },
                                fail = _ => { sessValid = false; sessDone = true; },
                            });
                        }
                        catch { sessDone = true; }
                        float sessUntil = Time.realtimeSinceStartup + 3f;
                        while (!sessDone && Time.realtimeSinceStartup < sessUntil) yield return null;
                        if (!sessValid) needSessionRefresh = true;
                    }
                    if (needSessionRefresh)
                    {
                        string sessErr = null;
                        yield return RefreshWxSessionForClubRoutine(e => sessErr = e);
                        if (!string.IsNullOrEmpty(sessErr))
                        {
                            Debug.LogWarning("[GameClub] pre-session sync failed: " + sessErr);
                            LastDiag = "sess_fail:" + GameClubService.ShortWxErr(sessErr);
                            userErr = "登录态同步失败，请稍后重试";
                            break;
                        }
                    }

                    // Step 4: 拉取加密游戏圈数据并交由 petTower-api /gameclub/sync 解密入账（过期自动重签重试一次）
                    for (int attempt = 0; attempt < 2; attempt++)
                    {
                        string enc = null, iv = null, wxErr = null;
                        bool back = false;
                        try
                        {
                            WX.GetGameClubData(new GetGameClubDataOption
                            {
                                dataTypeList = new[]
                                {
                                    new DataType { type = 1, subKey = "" },
                                    new DataType { type = 4, subKey = "" },
                                    new DataType { type = 5, subKey = "" },
                                    new DataType { type = 6, subKey = "" },
                                },
                                success = r =>
                                {
                                    enc = r != null ? r.encryptedData : null;
                                    iv = r != null ? r.iv : null;
                                    wxErr = string.IsNullOrEmpty(enc) ? "empty" : null;
                                    back = true;
                                },
                                fail = e =>
                                {
                                    wxErr = e != null ? e.errMsg : "fail";
                                    back = true;
                                },
                            });
                        }
                        catch (Exception e) { wxErr = e.Message; back = true; }

                        float until = Time.realtimeSinceStartup + 12f;
                        while (!back && Time.realtimeSinceStartup < until) yield return null;
                        if (!back || wxErr != null)
                        {
                            string errText = !back ? "timeout" : wxErr;
                            var kind = GameClubService.ClassifyWxError(errText);
                            Debug.LogWarning($"[GameClub] getGameClubData failed: {errText} kind={kind}");
                            LastDiag = $"wx_{kind}:{GameClubService.ShortWxErr(errText)}";
                            if (kind == ClubWxErrKind.PrivacyNotAgreed) WxPrivacyGate.ResetForTest();
                            if (kind == ClubWxErrKind.ScopeDenied && interactive)
                            {
                                bool reopened = false;
                                yield return AskOpenClubSettingRoutine(ok => reopened = ok);
                                if (reopened && attempt == 0) continue;
                            }
                            userErr = GameClubService.FormatWxUserError(kind, errText);
                            break;
                        }

                        var syncTask = BackendService.Instance.SyncGameClubDataAsync(enc, iv);
                        while (!syncTask.IsCompleted) yield return null;

                        if (!syncTask.IsFaulted && syncTask.Result != null)
                        {
                            userErr = null;
                            syncOk = true;
                            var d = syncTask.Result;
                            LastDiag = $"ok joined={(d.Joined ? 1 : 0)} cnt={d.DataCount} l={d.DayLikes} c={d.DayComments} p={d.DayPosts}";
                            Debug.Log($"[GameClub] sync ok joined={d.Joined} joinTime={d.JoinTime} count={d.DataCount} likes={d.DayLikes} comments={d.DayComments} posts={d.DayPosts}");
                            if (GameClubService.SyncData(PlayerData.Instance.Raw, DailyReset.LocalDateKey(), d.Joined, d.DayLikes, d.DayComments, d.DayPosts))
                            {
                                PlayerData.Instance.Save();
                                Synced?.Invoke();
                            }
                            break;
                        }

                        var baseEx = syncTask.Exception?.GetBaseException();
                        var be = baseEx as BackendException;
                        string code = be?.Code;
                        int status = be?.Status ?? 0;
                        Debug.LogWarning($"[GameClub] /gameclub/sync failed status={status} code={code} err={baseEx?.Message}");
                        bool stale = code == "NO_WX_SESSION" || code == "DECRYPT_FAIL" || status == 400;
                        if (!stale || attempt > 0)
                        {
                            LastDiag = $"api_{status}_{code ?? "ERR"}";
                            userErr = $"同步游戏圈数据失败（{code ?? ("HTTP " + status)}）";
                            break;
                        }

                        string retrySessErr = null;
                        yield return RefreshWxSessionForClubRoutine(e => retrySessErr = e);
                        if (!string.IsNullOrEmpty(retrySessErr))
                        {
                            LastDiag = "retry_sess_fail:" + GameClubService.ShortWxErr(retrySessErr);
                            userErr = "登录态刷新失败，请稍后重试";
                            break;
                        }
                    }

                    interactive = _resyncInteractive;
                    _resyncInteractive = false;
                } while (_resyncQueued);
            }
            finally
            {
                _lastSyncErr = userErr;
                _lastSyncOk = syncOk;
                _globalSyncing = false;
            }
            done?.Invoke(userErr);
        }
#endif
    }
}
