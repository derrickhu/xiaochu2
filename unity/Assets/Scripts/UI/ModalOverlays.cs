using System;
using System.Collections;
using System.Collections.Generic;
using Gp.PublishSdk;
using PetTower.Backend;
using PetTower.Core;
using PetTower.Data;
using PetTower.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PetTower.UI
{
    /// <summary>
    /// 全部全局弹层（1:1 复刻 src/ui/SettingsPanel / CheckinPanel / DailyQuestPanel / RankPanel /
    /// StaminaPanel / CurrencySourcePanel / GMPanel / SidebarPanel / DesktopShortcutPanel）：
    /// - 内部原位 rebuild（不销毁弹窗壳体、不丢 onClosed 回调、零闪烁）
    /// - 所有滚动列表统一走 UiKit.CreateVerticalScrollView（100% 可拖动 + 零重叠裁切）
    /// - CheckinPanel：连签条 + 断签提示 + Day1~6 层次化渲染/已领降明 + Day7 今日光晕与已领态
    /// - DailyQuestPanel：一键领取置入活跃卡右上角 + 4 宝箱圆形徽章 + 副标题/页脚 + 活跃胶囊 + 2 项奖励预览
    /// - RankPanel：纯色 #F6E4C4 底板 + 原比例 2-1-3 领奖台（零压扁）+ 未上榜身份条 + 炫耀一下分享 CTA
    /// - StaminaPanel：richText 大小字号分离 + 无需求时垂直居中
    /// - CurrencySourcePanel：双行不裁切提示高度
    /// - GMPanel：深蓝开发者主题 + 可滚列表 + 跳关卡片（章/关步进 + 快跳预设 + 解锁/开战/重置引导）
    /// - Sidebar / DesktopShortcut：抖音/快手侧边栏复访领奖 & 添加桌面引导
    /// </summary>
    public static class ModalOverlays
    {
        public static GameObject Show(OverlayKind kind, IAppRouter router, string arg = null, Action onClosed = null)
        {
            if (kind == OverlayKind.Gm && !PlatformService.IsGmAllowed) return null;
            if (kind == OverlayKind.GameClub && (PlatformService.Platform == MinigamePlatform.Douyin || PlatformService.Platform == MinigamePlatform.Kuaishou))
                return null;

            var go = new GameObject($"Overlay_{kind}", typeof(RectTransform));
            go.transform.SetParent(PortraitViewport.OverlayLayer, false);
            var root = (RectTransform)go.transform;
            UiKit.Stretch(root);

            Action close = () =>
            {
                if (go != null) UnityEngine.Object.Destroy(go);
                onClosed?.Invoke();
                router?.RefreshActiveScene();
            };

            var scrim = UiKit.CreateButton("Scrim", root, "", UiTheme.DarkOverlay, Color.white, 30, close);
            UiKit.Stretch((RectTransform)scrim.transform);

            var holder = UiKit.CreateRect("ContentHolder", root);
            UiKit.Stretch(holder);

            int gmJumpChapter = 1;
            int gmJumpIndex = 1;
            string gmLastResult = "点上方按钮执行；跳关可快速测后期章节";
            bool gmLastWarn = false;

            Action rebuild = null;
            rebuild = () =>
            {
                if (holder == null) return;
                // 重建前采集任意活跃滚动容器像素偏移（日常任务 / 游戏圈 / 新秀加速 / GM 等统一保位不回顶）
                var savedScroll = UiKit.CaptureFirstScrollState(holder);
                UiKit.ClearChildren(holder);
                switch (kind)
                {
                    case OverlayKind.Checkin:
                        BuildCheckin(holder, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.DailyQuest:
                        BuildDailyQuest(holder, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.Rank:
                        ChromeWidgets.MarkRankSeen();
                        BuildRank(holder, router, arg, close);
                        break;
                    case OverlayKind.Stamina:
                        int.TryParse(arg, out int costArg);
                        BuildStamina(holder, router, costArg, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.CurrencySource:
                        BuildCurrencySource(holder, router, arg ?? "lingyu", close);
                        break;
                    case OverlayKind.Settings:
                        BuildSettings(holder, router, close, rebuild);
                        break;
                    case OverlayKind.Gm:
                        BuildGm(holder, root, router, close,
                            () => gmJumpChapter, c => gmJumpChapter = c,
                            () => gmJumpIndex, idx => gmJumpIndex = idx,
                            () => (gmLastResult, gmLastWarn),
                            (msg, warn) => { gmLastResult = msg; gmLastWarn = warn; },
                            () =>
                            {
                                router?.RefreshActiveScene();
                                rebuild();
                            });
                        break;
                    case OverlayKind.Sidebar:
                        BuildSidebar(holder, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.DesktopShortcut:
                        BuildDesktopShortcut(holder, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.GameClub:
                        GameClubView.BuildModal(holder, root, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.ChapterReward:
                        int chArg = 1;
                        if (!int.TryParse(arg, out chArg) || chArg < 1) chArg = PlayerData.Instance.LatestUnlockedChapter;
                        BuildChapterReward(holder, router, chArg, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.LiveOffer:
                        LiveOfferModalView.Build(holder, router, arg, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.CatchupHub:
                        CatchupHubModal.Build(holder, router, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                    case OverlayKind.DemonDescent:
                        DemonDescentModal.Build(holder, router, arg, close, () =>
                        {
                            router?.RefreshActiveScene();
                            rebuild();
                        });
                        break;
                }
                if (savedScroll.Valid)
                {
                    UiKit.RestoreScrollState(holder, savedScroll);
                }
            };

            rebuild();
            return go;
        }

        private static RectTransform CreateModalShell(
            RectTransform root,
            string title,
            float w,
            float h,
            Action onClose,
            Color? bg = null,
            Color? border = null,
            float plaqueTopOffset = -56f,
            string frameVariant = "jade",
            string plaqueVariant = "modal")
        {
            var card = UiKit.CreateFlagshipModalFrame("Card", root, frameVariant, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, w, h);

            // 标题牌匾左右留足空间，确保右侧雕金折耳与右上翡翠圆牌关闭钮彻底零碰撞
            float pw = Mathf.Clamp(w - 224f, 440f, 680f);
            var plaque = UiKit.CreateNamePlaque("Title", crt, title, plate: plaqueVariant, width: pw, height: 150f, fontSize: 50);
            UiKit.AnchorTop(plaque, plaqueTopOffset, pw, 150f);

            var closeBtn = UiKit.CreateCloseButton(crt, onClose);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 16f, 16f, 82f, 82f);

            return crt;
        }

        // ═══════════ 1. 头像「个人中心」枢纽（名片/微信授权/战绩 + 声音手感 + 隐私/分享 + 纯净版本号5连点诊断） ═══════════

        private static readonly FiveTapTrigger VerTapTrigger = new FiveTapTrigger(5, 3.0f);

        private static void BuildSettings(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            string playerId = GameManageService.Instance.ResolveNeutralPlayerId();
            bool isWx = PlatformService.Platform == MinigamePlatform.WeChat;
            bool isDyOrKs = PlatformService.Platform == MinigamePlatform.Douyin || PlatformService.Platform == MinigamePlatform.Kuaishou;
            string hostName = PlatformService.HostDisplayName;
            bool hasHostProfile = RankCloudService.HasAuthorizedHostProfile();
            bool needHostAuth = (isWx || isDyOrKs) && !hasHostProfile;

            var crt = CreateModalShell(root, "个人中心", 936f, 1364f, close, plaqueTopOffset: -36f);

            // ── 1. 顶部深青玉鎏金「玩家名片 + 微信授权 + 战绩概览」卡 ──
            var profileCard = UiKit.CreateFlagshipPanel("ProfileHeaderCard", crt, "obsidian");
            var prt = UiKit.AnchorTop((RectTransform)profileCard.transform, 126f, 852f, 290f);

            // 左侧三环描金大头像
            var ring = UiKit.CreateImage("ProfileAvatarRing", prt, Color.white);
            ring.sprite = UiSprites.AvatarGoldRing();
            var ringRt = UiKit.AnchorTopLeft((RectTransform)ring.transform, 24f, 22f, 120f, 120f);

            var maskGo = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
            maskGo.transform.SetParent(ringRt, false);
            var maskImg = maskGo.GetComponent<Image>();
            maskImg.sprite = UiSprites.Circle(Color.white, Color.clear, 0f, 116);
            maskGo.GetComponent<Mask>().showMaskGraphic = false;
            UiKit.Stretch((RectTransform)maskGo.transform, 9, 9, 9, 9);

            var avatar = UiKit.CreateSpriteImage("AvatarImg", maskGo.transform, "images/ui/avatar/player_default.png", preserveAspect: true);
            UiKit.Stretch((RectTransform)avatar.transform);
            string cachedAv = RankCloudService.ResolveAvatarUrl();
            if (!string.IsNullOrEmpty(cachedAv))
            {
                AssetLoader.LoadRemoteAvatarAsync(cachedAv, sp =>
                {
                    if (sp != null && avatar != null) avatar.sprite = sp;
                });
            }

            // 中部：玩家昵称 + 授权态标签 + 玩家 ID
            string dispName = RankCloudService.ResolveDisplayName();
            if (dispName.Length > 8) dispName = dispName.Substring(0, 8) + "…";
            var nickTxt = UiKit.CreateText("Nickname", prt, dispName, 38, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleLeft, false, true);
            nickTxt.font = UiTheme.NicknameFont;
            nickTxt.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiKit.AnchorTopLeft((RectTransform)nickTxt.transform, 160f, 18f, 380f, 44f);

            string badgeText = hasHostProfile ? $"✓ {hostName}资料已同步" : ((isWx || isDyOrKs) ? $"未同步{hostName}头像" : "仙灵旅人档案");
            Color badgeBg = hasHostProfile ? UiTheme.Hex(0x164E3C, 0.96f) : ((isWx || isDyOrKs) ? UiTheme.Hex(0x4D3314, 0.96f) : UiTheme.Hex(0x1E3D4A, 0.96f));
            Color badgeRim = hasHostProfile ? UiTheme.Hex(0x7AE4BC) : ((isWx || isDyOrKs) ? UiTheme.Hex(0xF2C264) : UiTheme.Hex(0x88BECA));
            Color badgeFg = hasHostProfile ? UiTheme.Hex(0xE8FFF6) : ((isWx || isDyOrKs) ? UiTheme.Hex(0xFFE9AD) : UiTheme.Hex(0xDCF2F7));
            var statusPill = UiKit.CreatePill("AuthStatusPill", prt, badgeBg, badgeRim, 1.8f);
            var sprt = UiKit.AnchorTopLeft((RectTransform)statusPill.transform, 160f, 66f, 272f, 40f);
            var spTxt = UiKit.CreateText("T", sprt, badgeText, 30, badgeFg, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)spTxt.transform, 8, 2, 8, 2);

            var idLine = UiKit.CreateText("IdLine", prt, $"玩家 ID：{playerId}", 30, UiTheme.Hex(0xD8EAE6), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)idLine.transform, 160f, 114f, 410f, 38f);

            // 右侧操作：微信用原生授权透明按钮，抖音/快手用交互式 getUserInfo 授权，同步保留复制 ID
            if (needHostAuth)
            {
                var authBtn = UiKit.CreateActionButton("WxProfileAuthBtn", prt, $"同步{hostName}头像", null, 250f, 60f, "success", async () =>
                {
                    if (isWx)
                    {
                        UiKit.ShowToast($"请轻点授权以同步{hostName}头像与昵称");
                        return;
                    }
                    var profile = await PlatformService.RequestHostProfileInteractiveAsync();
                    if (profile != null && (!string.IsNullOrEmpty(profile.Name) || !string.IsNullOrEmpty(profile.AvatarUrl)))
                    {
                        RankCloudService.SaveHostProfile(profile.Name, profile.AvatarUrl);
                        _ = RankCloudService.Instance.SubmitAllBoardsIfDirtyAsync(profile.Name, profile.AvatarUrl);
                        UiKit.ShowToast($"已同步{hostName}资料：{profile.Name}");
                        router?.RefreshActiveScene();
                        rebuild();
                    }
                    else
                    {
                        UiKit.ShowToast($"请在{hostName}弹窗中同意授权头像昵称");
                    }
                }, fontSize: 30);
                var abrt = UiKit.AnchorTopRight((RectTransform)authBtn.transform, 22f, 18f, 250f, 60f);
                if (isWx)
                {
                    var binder = authBtn.gameObject.AddComponent<WxProfileButtonBinder>();
                    binder.Bind(abrt, profile =>
                    {
                        if (profile == null) return;
                        RankCloudService.SaveHostProfile(profile.Name, profile.AvatarUrl);
                        _ = RankCloudService.Instance.SubmitAllBoardsIfDirtyAsync(profile.Name, profile.AvatarUrl);
                        UiKit.ShowToast($"已同步{hostName}资料：{profile.Name}");
                        router?.RefreshActiveScene();
                        rebuild();
                    });
                }

                var copyBtn = UiKit.CreateActionButton("CopyIdBtn", prt, "复制 ID", null, 174f, 60f, "gold", () =>
                {
                    PlatformService.CopyToClipboard(playerId,
                        onDone: () => UiKit.ShowToast($"已复制玩家 ID：{playerId}"),
                        onFail: () => UiKit.ShowToast("复制失败，请稍后重试"));
                }, fontSize: 30);
                UiKit.AnchorTopRight((RectTransform)copyBtn.transform, 22f, 88f, 174f, 60f);
            }
            else
            {
                var copyBtn = UiKit.CreateActionButton("CopyIdBtn", prt, "复制 ID", null, 192f, 64f, "gold", () =>
                {
                    PlatformService.CopyToClipboard(playerId,
                        onDone: () => UiKit.ShowToast($"已复制玩家 ID：{playerId}"),
                        onFail: () => UiKit.ShowToast("复制失败，请稍后重试"));
                }, fontSize: 31);
                UiKit.AnchorTopRight((RectTransform)copyBtn.transform, 22f, 44f, 192f, 64f);
            }

            // 名片底栏：三枚核心战绩徽卡（阵容战力 / 灵宠图鉴 / 主线总星）
            int power = pd.CurrentTeamPower();
            int ownedPets = pd.OwnedPetIds.Count;
            int totalPets = db.Root.Pets.Count;
            int totalStars = pd.NormalStagesTotalStars();
            var statSpecs = new (string title, string val, Color col)[]
            {
                ("阵容战力", ChromeWidgets.FormatNum(power), UiTheme.Hex(0xFFE498)),
                ("灵宠图鉴", $"{ownedPets}/{totalPets}", UiTheme.Hex(0x8EF0CC)),
                ("主线总星", $"★ {totalStars}", UiTheme.Hex(0xFFF3D4)),
            };
            const float statW = 256f;
            const float statGap = 18f;
            for (int i = 0; i < statSpecs.Length; i++)
            {
                var st = statSpecs[i];
                var sBox = UiKit.CreateRoundedPanel($"Stat_{i}", prt,
                    UiTheme.Hex(0x0D1D25, 0.92f), new Color(UiTheme.ChampagneGold.r, UiTheme.ChampagneGold.g, UiTheme.ChampagneGold.b, 0.45f), 16, 1.6f);
                var srt = UiKit.AnchorTopLeft((RectTransform)sBox.transform, 24f + i * (statW + statGap), 166f, statW, 102f);

                var sTitle = UiKit.CreateText("L", srt, st.title, 30, UiTheme.Hex(0xA4C6CE), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)sTitle.transform, 10f, statW - 12f, 36f);

                var sVal = UiKit.CreateText("V", srt, st.val, 35, st.col, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)sVal.transform, 10f, statW - 12f, 44f);
            }

            // ── 2. 声音与手感设置卡（背景音乐 / 游戏音效 / 触感震动开关） ──
            var audioCard = UiKit.CreateFlagshipPanel("AudioHapticCard", crt, "porcelain");
            var acrt = UiKit.AnchorTop((RectTransform)audioCard.transform, 434f, 852f, 404f);

            var accentBar = UiKit.CreateImage("Accent", acrt, UiTheme.ChampagneGold);
            UiKit.AnchorTopLeft((RectTransform)accentBar.transform, 24f, 20f, 6f, 28f);
            var secAudio = UiKit.CreateText("SecAudio", acrt, "声音与手感", 32, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)secAudio.transform, 40f, 14f, 260f, 42f);

            var bgmSlider = UiKit.CreateVolumeSlider(
                "BgmSlider", acrt, "音乐", AudioManager.BgmVolume,
                v => AudioManager.SetBgmVolume(v), previewSfx: false);
            UiKit.AnchorTop((RectTransform)bgmSlider.transform.parent, 56f, 780f, 122f);

            var sfxSlider = UiKit.CreateVolumeSlider(
                "SfxSlider", acrt, "音效", AudioManager.SfxVolume,
                v => AudioManager.SetSfxVolume(v), previewSfx: true);
            UiKit.AnchorTop((RectTransform)sfxSlider.transform.parent, 184f, 780f, 122f);

            var divAudio = UiKit.CreateImage("DivAudio", acrt, new Color(UiTheme.PanelBorderSoft.r, UiTheme.PanelBorderSoft.g, UiTheme.PanelBorderSoft.b, 0.55f));
            UiKit.AnchorTop((RectTransform)divAudio.transform, 316f, 796f, 2f);

            var hapticLbl = UiKit.CreateText("HapticLbl", acrt, "触感震动", 32, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hapticLbl.transform, 34f, 336f, 146f, 44f);
            var hapticHint = UiKit.CreateText("HapticHint", acrt, "消除与技能释放轻震反馈", 30, UiTheme.TextSub, TextAnchor.MiddleLeft, false, false);
            UiKit.AnchorTopLeft((RectTransform)hapticHint.transform, 184f, 338f, 438f, 40f);

            bool hapticOn = AudioManager.HapticEnabled;
            var hapticBtn = UiKit.CreateActionButton("HapticToggleBtn", acrt, hapticOn ? "已开启" : "已关闭", null, 174f, 62f,
                hapticOn ? "success" : "cream", () =>
                {
                    bool next = !AudioManager.HapticEnabled;
                    AudioManager.SetHapticEnabled(next);
                    if (next) PlatformService.VibrateShort("light");
                    rebuild();
                }, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)hapticBtn.transform, 28f, 326f, 174f, 62f);

            // ── 2.5 战斗与练手辅助卡（灵珠色标 / 特效省电 / 自由练手沙盒） ──
            var assistCard = UiKit.CreateFlagshipPanel("CombatAssistCard", crt, "porcelain");
            var csrt = UiKit.AnchorTop((RectTransform)assistCard.transform, 854f, 852f, 232f);

            var csAccent = UiKit.CreateImage("Accent", csrt, UiTheme.ChampagneGold);
            UiKit.AnchorTopLeft((RectTransform)csAccent.transform, 24f, 20f, 6f, 28f);
            var secAssist = UiKit.CreateText("SecAssist", csrt, "战斗与练手辅助", 32, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)secAssist.transform, 40f, 14f, 340f, 42f);

            bool cbOn = CombatPreferences.OrbColorblindLabels;
            var cbBtn = UiKit.CreateActionButton("ColorblindBtn", csrt, cbOn ? "灵珠色标 · 开启" : "灵珠色标 · 关闭", null, 388f, 70f,
                cbOn ? "success" : "cream", () =>
                {
                    bool next = !CombatPreferences.OrbColorblindLabels;
                    CombatPreferences.SetOrbColorblindLabels(next);
                    UiKit.ShowToast(next ? "已开启灵珠高对比五行文字色标" : "已关闭灵珠文字色标");
                    rebuild();
                }, fontSize: 30);
            UiKit.AnchorTopLeft((RectTransform)cbBtn.transform, 26f, 66f, 388f, 70f);

            bool lowFx = CombatPreferences.LowFxMode;
            var fxBtn = UiKit.CreateActionButton("LowFxBtn", csrt, lowFx ? "特效 · 省电流畅" : "特效 · 旗舰全开", null, 388f, 70f,
                lowFx ? "success" : "cream", () =>
                {
                    bool next = !CombatPreferences.LowFxMode;
                    CombatPreferences.SetLowFxMode(next);
                    UiKit.ShowToast(next ? "已切至省电流畅档（精简爆发粒子）" : "已切至旗舰全开特效档");
                    rebuild();
                }, fontSize: 30);
            UiKit.AnchorTopRight((RectTransform)fxBtn.transform, 26f, 66f, 388f, 70f);

            var practiceBtn = UiKit.CreateActionButton("PracticeSandboxBtn", csrt, "自由练手沙盒（零消耗无限回合）", null, 800f, 70f, "obsidian", () =>
            {
                if (pd.Team.Count == 0)
                {
                    UiKit.ShowToast("请先至少上阵 1 只灵宠");
                    return;
                }
                var stage = DemonDescentService.BuildAndRegisterPracticeStage(db);
                close?.Invoke();
                router?.OpenBattle(new BattleLaunchContext
                {
                    Mode = "practice",
                    StageId = stage.Id,
                });
            }, fontSize: 30);
            UiKit.AnchorBottom((RectTransform)practiceBtn.transform, 16f, 800f, 70f);

            // ── 3. 隐私保护与好友分享基础服务卡（云存档在后台默认自动静默同步，不打扰玩家） ──
            var svcCard = UiKit.CreateFlagshipPanel("AccountServiceCard", crt, "porcelain");
            var scrt = UiKit.AnchorTop((RectTransform)svcCard.transform, 1104f, 852f, 122f);

            string privacyLabel = WxPrivacyGate.PrivacyAgreed ? "隐私授权 · 已同意" : "隐私保护授权";
            var privacyBtn = UiKit.CreateActionButton("PrivacyBtn", scrt, privacyLabel, null, 386f, 80f, "cream", () =>
            {
                if (isWx)
                {
                    WxPrivacyGate.EnsurePrivacy(GameCoroutineRunner.Instance, interactive: true, agreed =>
                    {
                        UiKit.ShowToast(agreed ? "隐私保护指引已确认同意" : "您可随时在个人中心重新授权");
                        rebuild();
                    });
                }
                else
                {
                    UiKit.ShowToast("当前环境已自动完成隐私合规校验");
                }
            }, fontSize: 31);
            UiKit.AnchorBottomLeft((RectTransform)privacyBtn.transform, 26f, 21f, 386f, 80f);

            var shareBtn = UiKit.CreateActionButton("ShareFriendBtn", scrt, "分享给好友", null, 386f, 80f, "gold", () =>
            {
                PlatformService.ShareAppMessage("灵宠消消塔2 · 五行转珠收百宠！");
                if (!PlatformService.IsMinigame) UiKit.ShowToast("已在小游戏端启用好友分享");
            }, fontSize: 31);
            UiKit.AnchorBottomRight((RectTransform)shareBtn.transform, 26f, 21f, 386f, 80f);

            // ── 4. 底部纯净动态版本号条（不外露任何调试/GM 按钮；保留 3 秒 5 连点隐式弹出中性「账号诊断信息」窗） ──
            string verLabel = AppVersionInfo.FormatFooter("灵宠消消塔2");
            var verCard = UiKit.CreateFlagshipPanel("VersionRow", crt, "well", raycast: true);
            var vrt = UiKit.AnchorBottom((RectTransform)verCard.transform, 36f, 852f, 76f);
            var vTxt = UiKit.CreateText("VerTxt", vrt, verLabel, 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)vTxt.transform);

            var vBtn = verCard.gameObject.AddComponent<Button>();
            vBtn.targetGraphic = verCard;
            vBtn.transition = Selectable.Transition.None;
            verCard.gameObject.AddComponent<PressScaleFeedback>().PressedScale = 0.98f;
            vBtn.onClick.AddListener(() =>
            {
                if (VerTapTrigger.RecordTap())
                {
                    AudioManager.PlaySfx("ui_click", 0.72f);
                    OpenAccountDiagModal(root, router, close, rebuild);
                }
            });
        }

        private static void OpenAccountDiagModal(RectTransform root, IAppRouter router, Action close, Action rebuildSettings)
        {
            if (root == null) return;
            ClaimCodeResult latest = null;
            bool loading = true;

            void RenderDiag()
            {
                if (root == null) return;
                UiKit.ClearChildren(root);
                var crt = CreateModalShell(root, "账号诊断信息", 900f, 880f, rebuildSettings, plaqueTopOffset: -36f);

                var gm = GameManageService.Instance;
                string playerCode = !string.IsNullOrEmpty(latest?.PlayerCode) ? latest.PlayerCode : gm.ResolveNeutralPlayerId();
                string openId = !string.IsNullOrEmpty(latest?.OpenId) ? latest.OpenId : gm.OpenId;
                string unionId = !string.IsNullOrEmpty(latest?.UnionId) ? latest.UnionId : gm.UnionId;
                string claimLine = loading
                    ? "正在获取临时诊断编号..."
                    : (latest != null && latest.Ok
                        ? $"{latest.ClaimCode}（{Math.Max(1, latest.ExpiresInSec / 60)} 分钟内有效）"
                        : (!string.IsNullOrEmpty(latest?.Error) ? latest.Error : "暂不可用"));

                var box = UiKit.CreateFlagshipPanel("DiagCard", crt, "well");
                var brt = UiKit.AnchorTop((RectTransform)box.transform, 144f, 816f, 520f);
                string channelDiag = (PlatformService.Platform == MinigamePlatform.Douyin || PlatformService.Platform == MinigamePlatform.Kuaishou)
                    ? $"侧边栏支持：{(PlatformService.IsSidebarSupported() ? "是" : "否")} · 侧边栏进入：{(PlatformService.IsLaunchedFromSidebar() ? "是" : "否")} · 桌面：{(PlatformService.IsDesktopShortcutAdded() ? "已添加" : "未添加")}"
                    : $"游戏圈诊断：{GameClubWatcher.LastDiag}";
                string info =
                    $"客户端版本：{AppVersionInfo.DiagnosticSummary} · 渠道：{PlatformService.BackendPlatformCode} · 标识：{PlatformService.GetScopedGameKey()}\n\n" +
                    $"一次性认领码：{claimLine}\n\n" +
                    $"玩家短码：{playerCode}\n" +
                    $"OpenID：{(string.IsNullOrEmpty(openId) ? "未绑定" : openId)}\n" +
                    $"UnionID：{(string.IsNullOrEmpty(unionId) ? "未绑定" : unionId)}\n" +
                    $"云存档状态：{CloudSyncManager.Instance.StatusSummary}\n" +
                    channelDiag;
                var txt = UiKit.CreateText("DiagTxt", brt, info, 30, UiTheme.TextMain, TextAnchor.UpperLeft, false, true);
                UiKit.Stretch((RectTransform)txt.transform, 28, 22, 28, 22);

                var copyBtn = UiKit.CreateActionButton("CopyDiagBtn", crt, "复制诊断信息", null, 344f, 88f, "gold", () =>
                {
                    string blob = $"{CloudConfig.BaseGameKey}|{playerCode}|{latest?.ClaimCode ?? ""}|{openId}|{unionId}";
                    PlatformService.CopyToClipboard(blob,
                        onDone: () => UiKit.ShowToast("已复制账号诊断信息"),
                        onFail: () => UiKit.ShowToast("复制失败，请稍后重试"));
                }, fontSize: 32);
                UiKit.AnchorBottom((RectTransform)copyBtn.transform, 52f, 344f, 88f, -186f);

                var refreshBtn = UiKit.CreateActionButton("RefreshDiagBtn", crt, "刷新服务状态", null, 344f, 88f, "success", async () =>
                {
                    await GameManageService.Instance.RefreshAsync(force: true);
                    if (root == null) return;
                    UiKit.ShowToast("已刷新账号服务状态");
                    router?.RefreshActiveScene();
                    rebuildSettings();
                }, fontSize: 32);
                UiKit.AnchorBottom((RectTransform)refreshBtn.transform, 52f, 344f, 88f, 186f);
            }

            RenderDiag();

            async void FetchAsync()
            {
                var res = await GameManageService.Instance.RequestClaimCodeAsync();
                if (root == null) return;
                loading = false;
                latest = res;
                RenderDiag();
            }
            FetchAsync();
        }

        // ═══════════ 2. 每日签到（1:1 复刻 CheckinPanel.ts） ═══════════

        private static void BuildCheckin(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var crt = CreateModalShell(root, "每日签到", 984f, 1136f, close);
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var days = db.Root.Checkin?.Days;
            if (days == null) return;

            bool canSign = pd.CanCheckinToday;
            int activeDay = pd.NextCheckinDayIndex();

            // 连签条（左连签天数 + 右断签提示）
            var streakBar = UiKit.CreatePill("StreakBar", crt, UiTheme.Hex(0xF7ECDA), UiTheme.PanelBorderSoft, 2.4f);
            var sbrt = UiKit.AnchorTop((RectTransform)streakBar.transform, 108f, 902f, 68f);
            var sIc = UiKit.CreateSpriteImage("Ic", sbrt, "images/ui/icon/rail_checkin.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)sIc.transform, 20f, 9f, 50f, 50f);
            var sLeft = UiKit.CreateText("STxt", sbrt, $"连续签到 {pd.Raw.Checkin.Streak} 天", 33, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)sLeft.transform, 82f, 4f, 380f, 60f);
            var sRight = UiKit.CreateText("SRule", sbrt, "断签从第1天重新开始", 30, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)sRight.transform, 24f, 4f, 410f, 60f);

            // Day 1~6: 先绘下排(row 1)再绘上排(row 0)，避免今日高亮光晕盖压上排卡片
            int[] drawOrder = { 3, 4, 5, 0, 1, 2 };
            for (int k = 0; k < drawOrder.Length; k++)
            {
                int i = drawOrder[k];
                if (i >= days.Count) continue;
                var d = days[i];
                int row = i / 3;
                int col = i % 3;
                bool isToday = d.Day == activeDay && canSign;
                bool claimed = d.Day < activeDay || (d.Day == activeDay && !canSign);

                float cx = (col - 1) * 300f;
                float cy = 198f + row * 252f;

                if (isToday)
                {
                    var glow = UiKit.CreateRoundedPanel($"Glow_{d.Day}", crt, new Color(1f, 0.85f, 0.35f, 0.34f), UiTheme.Gold, 24, 4f);
                    UiKit.AnchorTop((RectTransform)glow.transform, cy - 6f, 294f, 244f, cx);
                }

                string bgPath = isToday
                    ? "subpackages/pkg-scene/images/ui/checkin/checkin_card_today.png"
                    : "subpackages/pkg-scene/images/ui/checkin/checkin_card_normal.png";
                var cell = UiKit.CreateSpriteImage($"Day_{d.Day}", crt, bgPath, preserveAspect: false);
                if (claimed) cell.color = new Color(0.84f, 0.82f, 0.78f, 0.86f);
                var drt = UiKit.AnchorTop((RectTransform)cell.transform, cy, 282f, 232f, cx);

                var dTitle = UiKit.CreateText("DayNum", drt, $"第 {d.Day} 天", 31,
                    claimed ? UiTheme.TextDisabled : (isToday ? UiTheme.TextTitle : UiTheme.TextMain),
                    TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)dTitle.transform, 12f, 246f, 38f);

                if (isToday)
                {
                    var tag = UiKit.CreateRoundedPanel("TodayTag", drt, UiTheme.Hex(0xE8554D), Color.clear, 11, 0f);
                    var trt = UiKit.AnchorTopRight((RectTransform)tag.transform, 10f, 10f, 78f, 34f);
                    var tt = UiKit.CreateText("T", trt, "今日", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)tt.transform);
                }

                var ic = UiKit.CreateSpriteImage("Ic", drt, RewardIcon(d.Reward), preserveAspect: true);
                if (claimed) ic.color = new Color(1f, 1f, 1f, 0.45f);
                UiKit.AnchorCenter((RectTransform)ic.transform, 0f, 4f, 102f, 102f);

                var rTxt = UiKit.CreateText("Rew", drt, FormatRewardPrimary(d.Reward), 31,
                    claimed ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)rTxt.transform, 14f, 252f, 40f);

                if (claimed)
                {
                    var stamp = UiKit.CreateClaimedStamp(drt, "已领取", 138f, 50f);
                    UiKit.AnchorCenter(stamp, 0f, -4f, 138f, 50f);
                }
            }

            // Day 7 大奖横幅（完整处理今日光晕 + 已领降明双态）
            if (days.Count >= 7)
            {
                var d7 = days[6];
                bool isToday7 = activeDay == 7 && canSign;
                bool claimed7 = !canSign && activeDay == 7;

                if (isToday7)
                {
                    var glow7 = UiKit.CreateRoundedPanel("Glow_Day7", crt, new Color(1f, 0.85f, 0.35f, 0.36f), UiTheme.Gold, 24, 4.5f);
                    UiKit.AnchorTop((RectTransform)glow7.transform, 704f, 902f, 206f);
                }

                var b7 = UiKit.CreateSpriteImage("Day7", crt, "subpackages/pkg-scene/images/ui/checkin/checkin_banner_day7.png", preserveAspect: false);
                if (claimed7) b7.color = new Color(0.84f, 0.82f, 0.78f, 0.86f);
                var b7rt = UiKit.AnchorTop((RectTransform)b7.transform, 710f, 888f, 194f);

                var icLeft = UiKit.CreateSpriteImage("IcTicket", b7rt, "images/ui/icon/currency_ticket.png", preserveAspect: true);
                if (claimed7) icLeft.color = new Color(1f, 1f, 1f, 0.55f);
                UiKit.AnchorTopLeft((RectTransform)icLeft.transform, 34f, 34f, 124f, 124f);

                var icRight = UiKit.CreateSpriteImage("IcShard", b7rt, "images/ui/icon/currency_shard.png", preserveAspect: true);
                if (claimed7) icRight.color = new Color(1f, 1f, 1f, 0.55f);
                UiKit.AnchorTopRight((RectTransform)icRight.transform, 34f, 38f, 118f, 118f);

                string head7 = isToday7 ? "第 7 天 · 今日大奖" : "第 7 天终极大奖";
                var t7 = UiKit.CreateText("T7", b7rt, $"{head7}\n{FormatRewardShort(d7.Reward)}", 36,
                    claimed7 ? UiTheme.TextDisabled : UiTheme.Hex(0x4A2204), TextAnchor.MiddleCenter, true, false);
                UiKit.Stretch((RectTransform)t7.transform, 174, 18, 174, 18);
                if (!claimed7) UiKit.AddOutline(t7, UiTheme.Hex(0xFFF8E6, 0.92f), 2.0f);

                if (isToday7)
                {
                    var tag7 = UiKit.CreateRoundedPanel("TodayTag7", b7rt, UiTheme.Hex(0xE8554D), Color.clear, 11, 0f);
                    var t7rt = UiKit.AnchorTopRight((RectTransform)tag7.transform, 16f, 14f, 82f, 36f);
                    var t7t = UiKit.CreateText("T", t7rt, "今日", 30, Color.white, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)t7t.transform);
                }

                if (claimed7)
                {
                    var stamp = UiKit.CreateClaimedStamp(b7rt, "已领取", 142f, 52f);
                    UiKit.AnchorCenter(stamp, 0f, 0f, 142f, 52f);
                }
            }

            // 底部居中 CTA（未签→签到，已签→看广告×2，翻倍后→今日已签到）
            bool doubleReady = pd.CanDoubleCheckinToday;
            var todayDef = pd.GetCheckinDayDef(activeDay);
            string ctaTitle = canSign
                ? $"签到 · 第 {activeDay} 天"
                : (doubleReady ? $"看广告 · 奖励 ×{db.Root.AdRewardMult}" : "今日已签到");
            string ctaSub = doubleReady && todayDef != null ? FormatRewardShort(todayDef.Reward) : null;
            string ctaVariant = (canSign || doubleReady) ? "success" : "cream";

            var ctaBtn = UiKit.CreateActionButton(
                "CheckinCta", crt, ctaTitle, ctaSub, 548f, 116f, ctaVariant,
                async () =>
                {
                    if (canSign)
                    {
                        var got = pd.ClaimCheckin(1);
                        if (got != null)
                        {
                            AudioManager.PlaySfx("reward_get", 0.85f);
                            PlatformService.VibrateShort("light");
                            ResourceFlyFx.SpawnFlyToTopBar(RewardIcon(got.Reward), 6);
                            UiKit.ShowToast($"第 {got.Day} 天签到成功 · {FormatRewardShort(got.Reward)}");
                            _ = PlatformService.TryRequestSubscribeAsync("checkin");
                            rebuild();
                        }
                    }
                    else if (doubleReady)
                    {
                        var extra = new Dictionary<string, object> { ["day"] = activeDay };
                        bool ok = await PlatformService.ShowPlacementRewardedAdAsync("checkin_double", extra);
                        if (root == null) return;
                        if (!ok) { UiKit.ShowToast("广告未看完，未发放翻倍奖励"); return; }
                        var got = pd.ClaimCheckinDouble(consumeAdUse: true);
                        if (got != null)
                        {
                            AudioManager.PlaySfx("reward_get", 0.9f);
                            PlatformService.VibrateShort("medium");
                            UiKit.ShowToast($"奖励翻倍 · {FormatRewardShort(got.Reward)}");
                            rebuild();
                        }
                    }
                    else
                    {
                        UiKit.ShowToast("今日签到与翻倍奖励都已领取，明天再来吧");
                    }
                },
                enabled: canSign || doubleReady,
                fontSize: doubleReady ? 38 : 40);
            UiKit.AnchorBottom((RectTransform)ctaBtn.transform, 44f, 548f, 116f);
        }

        // ═══════════ 3. 每日任务（1:1 复刻 DailyQuestPanel.ts） ═══════════

        private static void BuildDailyQuest(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var crt = CreateModalShell(root, "每日任务", 984f, 1372f, close);
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var cfg = db.Root.DailyQuests;
            if (cfg == null) return;

            int act = pd.DailyActivityPoints();
            int cap = Mathf.Max(1, cfg.ActivityCap);
            int dispAct = Mathf.Min(act, cap);
            bool hasClaimable = pd.HasClaimableDailyQuest();

            // 牌匾下方刷新副标题
            var refreshSub = UiKit.CreateText("RefreshSub", crt, "每日 0 点刷新", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)refreshSub.transform, 100f, 420f, 38f);

            // 活跃度卡（旗舰宣白玉瓷浮雕卡）
            var actCard = UiKit.CreateFlagshipPanel("ActCard", crt, "porcelain");
            var acrt = UiKit.AnchorTop((RectTransform)actCard.transform, 144f, 908f, 214f);

            var actTxt = UiKit.CreateText("ActTxt", acrt, $"今日活跃度  {dispAct} / {cap}", 32, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)actTxt.transform, 28f, 18f, 440f, 44f);

            var claimAll = UiKit.CreateActionButton(
                "ClaimAllBtn", acrt, "一键领取", null, 214f, 64f,
                hasClaimable ? "success" : "cream",
                () =>
                {
                    if (!hasClaimable) { UiKit.ShowToast("暂无可领取的日常奖励"); return; }
                    int n = pd.ClaimAllDailyQuests();
                    if (n > 0)
                    {
                        AudioManager.PlaySfx("reward_get", 0.85f);
                        PlatformService.VibrateShort("light");
                        ResourceFlyFx.SpawnFlyToTopBar("images/ui/icon/currency_lingyu.png", 6);
                        UiKit.ShowToast($"已一键领取 {n} 项奖励！");
                        _ = PlatformService.TryRequestSubscribeAsync("daily_quest");
                        rebuild();
                    }
                },
                enabled: hasClaimable, fontSize: 31);
            UiKit.AnchorTopRight((RectTransform)claimAll.transform, 22f, 12f, 214f, 64f);

            const float trackW = 748f;
            var barBg = UiKit.CreatePill("TrackBg", acrt, UiTheme.TrackBg, UiTheme.PanelBorder, 2f);
            var bbrt = UiKit.AnchorTop((RectTransform)barBg.transform, 118f, trackW, 24f);
            var fill = UiKit.CreateFilledImage("TrackFill", bbrt, UiTheme.Hex(0x66B85C), Mathf.Clamp01((float)act / cap));
            UiKit.Stretch((RectTransform)fill.transform, 3, 3, 3, 3);

            if (cfg.Chests != null)
            {
                for (int i = 0; i < cfg.Chests.Count; i++)
                {
                    var ch = cfg.Chests[i];
                    bool claimed = pd.IsQuestClaimed(ch.Id);
                    bool ready = !claimed && act >= ch.Need;
                    float frac = Mathf.Clamp01((float)ch.Need / cap);
                    float cx = -trackW * 0.5f + trackW * frac;

                    string capturedId = ch.Id;
                    var hit = UiKit.CreateImage($"Chest_{ch.Need}", acrt, new Color(0, 0, 0, 0), raycast: true);
                    var chrt = UiKit.AnchorTop((RectTransform)hit.transform, 74f, 116f, 118f, cx);
                    var btn = hit.gameObject.AddComponent<Button>();
                    btn.targetGraphic = hit;
                    btn.transition = Selectable.Transition.None;
                    hit.gameObject.AddComponent<PressScaleFeedback>();
                    btn.onClick.AddListener(() =>
                    {
                        if (claimed) { AudioManager.PlayErrorDenied(); UiKit.ShowToast("该活跃宝箱已领取"); return; }
                        if (!ready) { AudioManager.PlayErrorDenied(); UiKit.ShowToast($"活跃度达到 {ch.Need} 可领：{FormatRewardShort(ch.Reward)}"); return; }
                        if (pd.ClaimActivityChest(capturedId))
                        {
                            AudioManager.PlayChestOpen();
                            PlatformService.VibrateShort("light");
                            UiKit.ShowToast($"开启 {ch.Need} 活跃宝箱：{FormatRewardShort(ch.Reward)}");
                            rebuild();
                        }
                    });

                    if (ready)
                    {
                        var halo = UiKit.CreateImage("Halo", chrt, Color.white);
                        halo.sprite = UiSprites.SoftGoldHalo();
                        UiKit.AnchorTop((RectTransform)halo.transform, -6f, 96f, 96f);
                    }

                    // 圆形徽章底环（对齐 DailyQuestPanel.ts 宝箱圆环）
                    var ring = UiKit.CreateImage("Ring", chrt, Color.white);
                    ring.sprite = UiSprites.Circle(
                        claimed ? UiTheme.Hex(0xEAE0CC) : (ready ? UiTheme.Hex(0xFFF3CF) : UiTheme.Hex(0xFAF1DE)),
                        ready ? UiTheme.Gold : UiTheme.PanelBorder,
                        ready ? 3.2f : 2.2f, 96);
                    UiKit.AnchorTop((RectTransform)ring.transform, 2f, 80f, 80f);

                    var ic = UiKit.CreateSpriteImage("ChestIc", ring.transform, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
                    ic.color = claimed ? new Color(0.62f, 0.60f, 0.56f, 0.58f) : Color.white;
                    UiKit.Stretch((RectTransform)ic.transform, 8, 8, 8, 8);

                    var lbl = UiKit.CreateText("L", chrt, claimed ? "✓已领" : $"{ch.Need}", 30,
                        claimed ? UiTheme.TextDisabled : (ready ? UiTheme.TextPositive : UiTheme.TextMain),
                        TextAnchor.LowerCenter, false, true);
                    UiKit.AnchorBottom((RectTransform)lbl.transform, 0f, 124f, 36f);
                }
            }

            // 任务滚动列表（走 UiKit.CreateVerticalScrollView，100% 可拖动 + 零重叠）
            var (sr, scrollRt, contentRt) = UiKit.CreateVerticalScrollView(
                "Scroll", crt, 36f, 72f, 36f, 372f, spacing: 12f, padding: new RectOffset(4, 4, 4, 18));

            if (cfg.Quests != null)
            {
                for (int i = 0; i < cfg.Quests.Count; i++)
                {
                    var q = cfg.Quests[i];
                    int prog = pd.QuestProgress(q.Id);
                    bool claimed = pd.IsQuestClaimed(q.Id);
                    bool ready = !claimed && prog >= q.Target;
                    bool canDouble = claimed && pd.CanDoubleQuest(q.Id);
                    bool dimmed = claimed && !canDouble;

                    var row = dimmed
                        ? UiKit.CreateFlagshipPanel($"Q_{q.Id}", contentRt, "well")
                        : UiKit.CreateFlagshipPanel($"Q_{q.Id}", contentRt, ready ? "loot_gold" : "porcelain");
                    if (dimmed) row.color = new Color(0.92f, 0.90f, 0.86f, 0.95f);
                    UiKit.SetLayoutHeight(row, 168f);
                    var rrt = (RectTransform)row.transform;

                    // 左：触发源圆形图标底 + 图标
                    var iconBg = UiKit.CreateImage("IcBg", rrt, Color.white);
                    iconBg.sprite = UiSprites.Circle(
                        dimmed ? UiTheme.Hex(0xE8DEC8) : UiTheme.Hex(0xF6EAD4),
                        UiTheme.PanelBorderSoft, 2.2f, 96);
                    UiKit.AnchorTopLeft((RectTransform)iconBg.transform, 16f, 38f, 90f, 90f);
                    var ic = UiKit.CreateSpriteImage("Ic", iconBg.transform, QuestTriggerIcon(q.Trigger), preserveAspect: true);
                    if (dimmed) ic.color = new Color(1f, 1f, 1f, 0.48f);
                    UiKit.Stretch((RectTransform)ic.transform, 12, 12, 12, 12);

                    // 中：标题 + 绿进度条 + 奖励代币 + 活跃胶囊
                    var titleTxt = UiKit.CreateText("Title", rrt, q.Name, 32,
                        dimmed ? UiTheme.TextDisabled : UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)titleTxt.transform, 120f, 14f, 540f, 40f);

                    var qBarBg = UiKit.CreatePill("QBarBg", rrt, UiTheme.TrackBg, Color.clear, 0f);
                    var qbrt = UiKit.AnchorTopLeft((RectTransform)qBarBg.transform, 120f, 66f, 294f, 18f);
                    var qFill = UiKit.CreateFilledImage("QFill", qbrt,
                        dimmed ? UiTheme.Hex(0xA4B89A) : UiTheme.Hex(0x66B85C),
                        Mathf.Clamp01((float)prog / Math.Max(1, q.Target)));
                    UiKit.Stretch((RectTransform)qFill.transform, 2, 2, 2, 2);

                    var progTxt = UiKit.CreateText("Prog", rrt, $"{Mathf.Min(prog, q.Target)}/{q.Target}", 30,
                        dimmed ? UiTheme.TextDisabled : UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorTopLeft((RectTransform)progTxt.transform, 426f, 56f, 138f, 38f);

                    // 底部奖励行：最多 2 个奖励代币 + 金色 +N活跃 胶囊
                    float rx = 120f;
                    var tokens = BuildRewardTokens(q.Reward);
                    for (int t = 0; t < Mathf.Min(2, tokens.Count); t++)
                    {
                        var tok = tokens[t];
                        var rewIc = UiKit.CreateSpriteImage($"RewIc_{t}", rrt, tok.icon, preserveAspect: true);
                        if (dimmed) rewIc.color = new Color(1f, 1f, 1f, 0.52f);
                        UiKit.AnchorBottomLeft((RectTransform)rewIc.transform, rx, 14f, 40f, 40f);
                        rx += 44f;
                        var rewTxt = UiKit.CreateText($"RewTxt_{t}", rrt, tok.label, 30,
                            dimmed ? UiTheme.TextDisabled : UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
                        float tw = Mathf.Clamp(tok.label.Length * 21f + 16f, 76f, 178f);
                        UiKit.AnchorBottomLeft((RectTransform)rewTxt.transform, rx, 14f, tw, 40f);
                        rx += tw + 12f;
                    }

                    var actPill = UiKit.CreatePill("ActPill", rrt,
                        dimmed ? UiTheme.Hex(0xE6DAC4) : UiTheme.Hex(0xFFF0C6),
                        dimmed ? UiTheme.PanelBorderSoft : UiTheme.Gold, 1.8f);
                    var aprt = UiKit.AnchorBottomLeft((RectTransform)actPill.transform, rx, 14f, 152f, 40f);
                    var apTxt = UiKit.CreateText("T", aprt, $"+{q.Activity}活跃", 30,
                        dimmed ? UiTheme.TextDisabled : UiTheme.Hex(0x6E3B04), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)apTxt.transform, 4, 0, 4, 0);

                    // 右：领取 / 广告×2 / 斜盖已领取章 / 前往
                    string capturedId = q.Id;
                    string capturedTrigger = q.Trigger;
                    if (ready)
                    {
                        var btn = UiKit.CreateActionButton("ClaimQ", rrt, "领取", null, 178f, 76f, "success", () =>
                        {
                            if (pd.ClaimDailyQuest(capturedId, 1))
                            {
                                AudioManager.PlaySfx("reward_get", 0.8f);
                                PlatformService.VibrateShort("light");
                                ResourceFlyFx.SpawnFlyToTopBar(RewardIcon(q.Reward), 5);
                                UiKit.ShowToast($"任务完成 · {FormatRewardShort(q.Reward)}");
                                _ = PlatformService.TryRequestSubscribeAsync("daily_quest");
                                rebuild();
                            }
                        }, fontSize: 34);
                        UiKit.AnchorTopRight((RectTransform)btn.transform, 18f, 36f, 178f, 76f);
                    }
                    else if (canDouble)
                    {
                        var dblBtn = UiKit.CreateActionButton("DblQ", rrt, $"广告 ×{db.Root.AdRewardMult}", null, 178f, 76f, "success", async () =>
                        {
                            var extra = new Dictionary<string, object> { ["quest"] = capturedId };
                            bool ok = await PlatformService.ShowPlacementRewardedAdAsync("quest_double", extra);
                            if (root == null) return;
                            if (!ok) { UiKit.ShowToast("广告未看完，未发放翻倍奖励"); return; }
                            if (pd.ClaimDailyQuestDouble(capturedId, consumeAdUse: true))
                            {
                                AudioManager.PlaySfx("reward_get", 0.9f);
                                PlatformService.VibrateShort("medium");
                                UiKit.ShowToast($"奖励翻倍 · {FormatRewardShort(q.Reward)}");
                                rebuild();
                            }
                        }, fontSize: 32);
                        UiKit.AnchorTopRight((RectTransform)dblBtn.transform, 18f, 36f, 178f, 76f);
                    }
                    else if (claimed)
                    {
                        var stamp = UiKit.CreateClaimedStamp(rrt, "已领取", 132f, 48f);
                        UiKit.AnchorTopRight(stamp, 36f, 50f, 132f, 48f);
                    }
                    else
                    {
                        var goBtn = UiKit.CreateActionButton("GoQ", rrt, "前往", null, 178f, 76f, "cream", () =>
                        {
                            close();
                            NavigateForQuestTrigger(capturedTrigger, router);
                        }, fontSize: 34);
                        UiKit.AnchorTopRight((RectTransform)goBtn.transform, 18f, 36f, 178f, 76f);
                    }
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);

            // 底部提示页脚
            var footer = UiKit.CreateText("Footer", crt, "完成任务攒活跃，开宝箱领大奖", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)footer.transform, 20f, 800f, 40f);
        }

        private static List<(string icon, string label)> BuildRewardTokens(RewardBundleDef r)
        {
            var list = new List<(string, string)>();
            if (r == null) return list;
            if (r.Tickets > 0) list.Add(("images/ui/icon/currency_ticket.png", $"×{r.Tickets}"));
            if (r.Lingyu > 0) list.Add(("images/ui/icon/currency_lingyu.png", $"×{r.Lingyu}"));
            if (r.Coins > 0) list.Add(("images/ui/icon/currency_coin.png", $"×{r.Coins}"));
            if (r.Exp > 0) list.Add(("images/ui/icon/currency_exp.png", $"×{r.Exp}"));
            if (r.Stamina > 0) list.Add(("images/ui/icon/currency_stamina.png", $"×{r.Stamina}"));
            if (r.Shards > 0) list.Add(("images/ui/icon/currency_shard.png", $"×{r.Shards}"));
            if (r.Universal > 0) list.Add(("images/ui/icon/currency_shard.png", $"通用×{r.Universal}"));
            return list;
        }

        private static string QuestTriggerIcon(string trigger)
        {
            switch (trigger)
            {
                case "login": return "images/ui/icon/rail_daily.png";
                case "stageClear": return "images/ui/icon/nav_home.png";
                case "staminaSpend": return "images/ui/icon/currency_stamina.png";
                case "comboReach": return "images/ui/icon/stat_atk.png";
                case "gachaPull": return "images/ui/icon/action_recruit.png";
                case "realmClear": return "images/ui/icon/nav_realm.png";
                case "petLevelUp": return "images/ui/icon/nav_pet.png";
                case "shopBuy": return "images/ui/icon/nav_shop.png";
                case "towerFloor": return "images/ui/icon/rail_tower.png";
                default: return "images/ui/icon/rail_daily.png";
            }
        }

        private static void NavigateForQuestTrigger(string trigger, IAppRouter router)
        {
            if (router == null) return;
            var pd = PlayerData.Instance;
            switch (trigger)
            {
                case "gachaPull": router.OpenGacha(); break;
                case "petLevelUp": router.OpenCodex(); break;
                case "shopBuy": router.OpenShop("shard"); break;
                case "realmClear":
                    if (pd.IsFeatureUnlocked("realm")) router.OpenSecretRealm();
                    else UiKit.ShowToast(pd.FeatureUnlockHint("realm"));
                    break;
                case "towerFloor":
                    if (pd.IsFeatureUnlocked("tower")) router.OpenTower();
                    else UiKit.ShowToast(pd.FeatureUnlockHint("tower"));
                    break;
                default:
                    router.OpenHome();
                    break;
            }
        }

        // ═══════════ 4. 仙灵荣光榜（旗舰全屏 Style A 四榜大厅：通天塔/主线/战力/图鉴） ═══════════

        private static void BuildRank(RectTransform root, IAppRouter router, string scopeArg, Action close)
        {
            RankScopeKind? scope = null;
            int? initialTier = null;
            bool openCup = false;
            if (!string.IsNullOrEmpty(scopeArg))
            {
                string s = scopeArg.Trim().ToLowerInvariant();
                if (s == "cup" || s == "weeklycup")
                {
                    openCup = true;
                }
                else if (s == "tier" || s == "cohort")
                {
                    scope = RankScopeKind.Tier;
                }
                else if (s.StartsWith("tier:") && int.TryParse(s.Substring(5), out int parsedTier) && parsedTier >= 1 && parsedTier <= 4)
                {
                    scope = RankScopeKind.Tier;
                    initialTier = parsedTier;
                }
                else if (s == "weekly") scope = RankScopeKind.Weekly;
                else if (s == "global") scope = RankScopeKind.Global;
            }
            RankHallView.Open(root, router, close, initialScope: scope, initialTier: initialTier);
            if (openCup) RankHallView.ShowWeeklyCupModal();
        }

        // ═══════════ 5. 体力不足（1:1 复刻 StaminaPanel.ts） ═══════════

        private static void BuildStamina(RectTransform root, IAppRouter router, int needCost, Action close, Action rebuild)
        {
            var pd = PlayerData.Instance;
            var s = BalanceDatabase.Instance.Root.Economy.Stamina;
            int cur = pd.Stamina;
            int max = pd.StaminaCap;
            int shortfall = Mathf.Max(0, needCost - cur);
            // 标题与真实状态一致：不足时显示「体力不足」，够开战/日常查看时显示「体力恢复」
            string modalTitle = shortfall > 0 ? "体力不足" : "体力恢复";
            var crt = CreateModalShell(root, modalTitle, 872f, 804f, close);
            float ratio = max > 0 ? Mathf.Clamp01((float)cur / max) : 0f;

            // 仙桃图标 + 当前(60px) / 上限(40px 弱化) + 差额提示（无需求时垂直居中）
            var icon = UiKit.CreateSpriteImage("StamIc", crt, "images/ui/icon/currency_stamina.png", preserveAspect: true);
            UiKit.AnchorTop((RectTransform)icon.transform, 134f, 112f, 112f, -132f);

            var stockTxt = UiKit.CreateText(
                "Stock", crt,
                $"{cur}<size=40><color=#7A6A52> / {max}</color></size>",
                60, UiTheme.TextMain, TextAnchor.MiddleLeft, true, false);
            stockTxt.supportRichText = true;
            UiKit.AnchorTop((RectTransform)stockTxt.transform, needCost > 0 ? 132f : 154f, 360f, 72f, 116f);

            if (needCost > 0)
            {
                var needTxt = UiKit.CreateText("Need", crt, shortfall > 0 ? $"本关还需 {shortfall} 点" : "体力已够开战", 30,
                    shortfall > 0 ? UiTheme.Hex(0xC45A2A) : UiTheme.Hex(0x3D9A5C), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTop((RectTransform)needTxt.transform, 206f, 360f, 40f, 116f);
            }

            // 雕花进度条（progress_frame.png）
            var bar = UiKit.CreateFramedProgressBar("StamBar", crt, 720f, 54f, ratio,
                shortfall > 0 ? UiTheme.Gold : UiTheme.Hex(0x5CBF4A), out _);
            UiKit.AnchorTop(bar, 266f, 720f, 54f);

            // 三行恢复信息卡（恢复节奏 / 下一点 / 全部回满）
            var infoCard = UiKit.CreateFlagshipPanel("InfoCard", crt, "porcelain");
            var icrt = UiKit.AnchorTop((RectTransform)infoCard.transform, 344f, 766f, 190f);

            int mins = Mathf.Max(1, Mathf.RoundToInt(pd.EffectiveStaminaRegenSeconds / 60f));
            string rateVal = pd.IsCatchupActive ? $"每 {mins} 分钟 +1 (新秀加速)" : $"每 {mins} 分钟 +1";
            string[] labels = { "恢复节奏", "下一点", "全部回满" };
            string[] vals =
            {
                rateVal,
                cur >= max ? "已满" : FormatCountdownMs(pd.MsToNextStamina),
                cur >= max ? "—" : $"约 {FormatCountdownMs(pd.MsToFullStamina)}",
            };
            for (int i = 0; i < 3; i++)
            {
                float ry = 22f + i * 52f;
                var l = UiKit.CreateText($"L_{i}", icrt, labels[i], 31, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)l.transform, 34f, ry, 240f, 40f);
                Color vc = (i == 1 && cur >= max) ? UiTheme.Hex(0x3D9A5C) : (i == 1 ? UiTheme.TextTitle : UiTheme.TextMain);
                var v = UiKit.CreateText($"V_{i}", icrt, vals[i], 31, vc, TextAnchor.MiddleRight, false, true);
                UiKit.AnchorTopRight((RectTransform)v.transform, 34f, ry, 420f, 40f);
            }

            // 底部统一「宝蓝激励视频 + 立体播放图标」CTA（彻底区别于免费绿钮，一眼识别看视频广告）
            int adLeft = pd.AdRemainingToday("stamina_refill");
            var adBtn = UiKit.CreateShopPillButton(
                "AdStam", crt,
                adLeft > 0 ? $"看视频广告 +{s.AdRefill} 体力" : "今日视频补体已用完",
                adLeft > 0 ? "ad" : "slate",
                620f, 98f,
                async () =>
                {
                    if (adLeft <= 0) { UiKit.ShowToast("今日看广告补体次数已用完，等待恢复或明天再来"); return; }
                    var extra = new Dictionary<string, object> { ["cost"] = needCost };
                    bool ok = await PlatformService.ShowPlacementRewardedAdAsync("stamina_refill", extra);
                    if (root == null) return;
                    if (!ok) { UiKit.ShowToast("广告未看完"); return; }
                    if (!pd.ConsumeAdUsage("stamina_refill")) { UiKit.ShowToast("今日补体次数已用完"); return; }
                    pd.AddStamina(s.AdRefill);
                    AudioManager.PlaySfx("reward_get", 0.85f);
                    UiKit.ShowToast($"体力 +{s.AdRefill}");
                    if (needCost > 0 && pd.HasStamina(needCost)) close();
                    else rebuild();
                },
                iconPath: adLeft > 0 ? "images/ui/shop/shop_icon_play.png" : null,
                fontSize: 34,
                enabled: adLeft > 0);
            UiKit.AnchorBottom((RectTransform)adBtn.transform, 78f, 620f, 98f);

            var adSub = UiKit.CreateText("AdStamSub", crt,
                adLeft > 0 ? $"观看 1 段激励视频立即恢复 · 今日剩 {adLeft} 次" : "今日视频次数已用完，等待自然恢复或明日刷新",
                30, adLeft > 0 ? UiTheme.TextSub : UiTheme.Hex(0x8D7B68), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)adSub.transform, 28f, 760f, 40f);
        }

        // ═══════════ 6. 货币/体力获取途径（1:1 复刻 CurrencySourcePanel.ts） ═══════════

        private static void BuildCurrencySource(RectTransform root, IAppRouter router, string kind, Action close)
        {
            var sCfg = BalanceDatabase.Instance.Root.Economy.Stamina;
            string title = kind == "stamina" ? "体力获取" : (kind == "coin" ? "灵宠币获取" : "灵玉获取");
            var sources = new List<(string title, string hint, string icon, string btnLabel, bool isSuccess, Action go)>();

            if (kind == "stamina")
            {
                int mins = Mathf.RoundToInt(sCfg.RegenSeconds / 60f);
                sources.Add(("看广告回体", $"每次恢复 {sCfg.AdRefill} 点，有每日次数", "images/ui/icon/currency_stamina.png", "回体", true, () => { close(); router.OpenOverlay(OverlayKind.Stamina, "0"); }));
                sources.Add(("自然恢复", $"每 {mins} 分钟恢复 1 点，满瓶即停", "images/ui/icon/currency_stamina.png", null, false, null));
                sources.Add(("每日签到", "签到常附带体力补给", "images/ui/icon/rail_checkin.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.Checkin); }));
                sources.Add(("每日任务", "部分任务与活跃宝箱会给体力", "images/ui/icon/rail_daily.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.DailyQuest); }));
            }
            else if (kind == "coin")
            {
                sources.Add(("主线闯关", "每关通关都掉灵宠币，主力来源", "images/ui/icon/nav_home.png", "前往", false, () => { close(); router.OpenHome(); }));
                sources.Add(("每日任务", "日常与活跃宝箱会发灵宠币", "images/ui/icon/rail_daily.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.DailyQuest); }));
                sources.Add(("每日签到", "连续签到发放灵宠币", "images/ui/icon/rail_checkin.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.Checkin); }));
                sources.Add(("秘境探索", "通关额外掉落灵宠币", "images/ui/icon/nav_realm.png", "前往", false, () => { close(); if (PlayerData.Instance.IsFeatureUnlocked("realm")) router.OpenSecretRealm(); else UiKit.ShowToast(PlayerData.Instance.FeatureUnlockHint("realm")); }));
                sources.Add(("通天塔", "爬塔得印记，商店印记页可兑灵宠币", "images/ui/icon/rail_tower.png", "前往", false, () => { close(); if (PlayerData.Instance.IsFeatureUnlocked("tower")) router.OpenTower(); else UiKit.ShowToast(PlayerData.Instance.FeatureUnlockHint("tower")); }));
            }
            else
            {
                sources.Add(("主线闯关", "关卡首通得灵玉，Boss 关更多", "images/ui/icon/nav_home.png", "前往", false, () => { close(); router.OpenHome(); }));
                sources.Add(("每日任务", "完成日常可领灵玉，活跃度宝箱也有", "images/ui/icon/rail_daily.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.DailyQuest); }));
                sources.Add(("每日签到", "连续签到领灵玉，7日送10召唤券", "images/ui/icon/rail_checkin.png", "前往", false, () => { close(); router.OpenOverlay(OverlayKind.Checkin); }));
                sources.Add(("灵宠图鉴", "收集灵宠可领图鉴灵玉奖励", "images/ui/icon/nav_pet.png", "前往", false, () => { close(); router.OpenCodex(); }));
                sources.Add(("秘境探索", "通关额外掉落灵玉，难度越高越多", "images/ui/icon/nav_realm.png", "前往", false, () => { close(); if (PlayerData.Instance.IsFeatureUnlocked("realm")) router.OpenSecretRealm(); else UiKit.ShowToast(PlayerData.Instance.FeatureUnlockHint("realm")); }));
                sources.Add(("通天塔", "里程碑给灵玉，印记也可在商店兑换", "images/ui/icon/rail_tower.png", "前往", false, () => { close(); if (PlayerData.Instance.IsFeatureUnlocked("tower")) router.OpenTower(); else UiKit.ShowToast(PlayerData.Instance.FeatureUnlockHint("tower")); }));
            }

            const float rowH = 138f;
            const float rowGap = 12f;
            float panelH = 152f + sources.Count * (rowH + rowGap) + 32f;
            var crt = CreateModalShell(root, title, 924f, panelH, close);

            for (int i = 0; i < sources.Count; i++)
            {
                var src = sources[i];
                var row = UiKit.CreateFlagshipPanel($"Src_{i}", crt, "porcelain");
                var rrt = UiKit.AnchorTop((RectTransform)row.transform, 136f + i * (rowH + rowGap), 852f, rowH);

                var ic = UiKit.CreateSpriteImage("Ic", rrt, src.icon, preserveAspect: true);
                UiKit.AnchorTopLeft((RectTransform)ic.transform, 26f, 31f, 76f, 76f);

                var t = UiKit.CreateText("T", rrt, src.title, 34, UiTheme.TextMain, TextAnchor.MiddleLeft, true, false);
                UiKit.AnchorTopLeft((RectTransform)t.transform, 120f, 16f, 514f, 40f);
                var h = UiKit.CreateText("H", rrt, src.hint, 30, UiTheme.TextSub, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)h.transform, 120f, 58f, 540f, 70f);

                if (src.go != null)
                {
                    var btn = UiKit.CreateActionButton("Go", rrt, src.btnLabel ?? "前往", null, 164f, 72f, src.isSuccess ? "success" : "cream", src.go, fontSize: 32);
                    UiKit.AnchorTopRight((RectTransform)btn.transform, 18f, 33f, 164f, 72f);
                }
                else
                {
                    var auto = UiKit.CreateText("Auto", rrt, "自动", 30, UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTopRight((RectTransform)auto.transform, 18f, 44f, 164f, 50f);
                }
            }
        }

        // ═══════════ 7. GM 调试面板（1:1 复刻 GMPanel.ts 深蓝滚动版 + 跳关测试卡） ═══════════

        private enum GmCmdPostAction
        {
            Rebuild,
            Close,
            None,
        }

        private static void BuildGm(
            RectTransform root,
            RectTransform overlayRoot,
            IAppRouter router,
            Action close,
            Func<int> getChapter, Action<int> setChapter,
            Func<int> getIndex, Action<int> setIndex,
            Func<(string text, bool warn)> getResult, Action<string, bool> setResult,
            Action rebuild)
        {
            Color bg = UiTheme.Hex(0x1A1D33);
            Color stroke = UiTheme.Hex(0x3D4D73);
            Color titleCol = UiTheme.Hex(0xE8ECF4);
            Color mutedCol = UiTheme.Hex(0x7A8699);
            Color groupCol = UiTheme.Hex(0x9AACBF);
            Color btnFill = UiTheme.Hex(0x2A314F);
            Color btnStroke = UiTheme.Hex(0x455078);
            Color accent = UiTheme.Hex(0x5EB8D4);
            Color accentFill = UiTheme.Hex(0x2A4A5C);
            Color okCol = UiTheme.Hex(0x6BC9A6);
            Color okFill = UiTheme.Hex(0x24483C);
            Color warnCol = UiTheme.Hex(0xFFB347);
            Color chipFill = UiTheme.Hex(0x343C5C);

            var card = UiKit.CreateRoundedPanel("GmCard", root, bg, stroke, 26, 3f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 960f, 1460f);

            var title = UiKit.CreateText("Title", crt, "GM 调试", 42, titleCol, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)title.transform, 28f, 20f, 320f, 52f);

            var closeBtn = UiKit.CreateButton("CloseGm", crt, "关闭", new Color(0, 0, 0, 0), accent, 30, close, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)closeBtn.transform, 24f, 18f, 120f, 56f);

            var sub = UiKit.CreateText("Sub", crt, $"授权来源：{GameManageService.Instance.GmSourceSummary} · 真机默认关闭", 30, mutedCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)sub.transform, 28f, 76f, 896f, 38f);

            var (sr, scrollRt, contentRt) = UiKit.CreateVerticalScrollView(
                "GmScroll", crt, 24f, 92f, 24f, 122f, spacing: 14f, padding: new RectOffset(6, 6, 6, 20));

            var pd = PlayerData.Instance;
            var db = BalanceDatabase.Instance;
            int maxChapters = Mathf.Max(1, db.Chapters.Count);

            // ── 跳关测试卡片 ──
            var jumpCard = UiKit.CreateRoundedPanel("JumpCard", contentRt, UiTheme.Hex(0x222742), btnStroke, 18, 2.2f);
            UiKit.SetLayoutHeight(jumpCard, 430f);
            var jrt = (RectTransform)jumpCard.transform;

            var jTitle = UiKit.CreateText("JTitle", jrt, "跳关测试", 32, titleCol, TextAnchor.MiddleLeft, true, false);
            UiKit.AnchorTopLeft((RectTransform)jTitle.transform, 20f, 14f, 280f, 38f);

            int curCh = Mathf.Clamp(getChapter(), 1, maxChapters);
            int curIdx = Mathf.Clamp(getIndex(), 1, 8);
            string targetStageId = $"{curCh}-{curIdx}";
            var targetStage = db.GetStage(targetStageId);
            string stageTitle = targetStage != null ? $"{targetStageId} {targetStage.Name}" : targetStageId;
            var jTarget = UiKit.CreateText("JTarget", jrt, $"目标关卡：{stageTitle}", 30, accent, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)jTarget.transform, 20f, 56f, 840f, 38f);

            // 章 / 关步进器
            BuildGmStepper(jrt, 20f, 102f, 412f, $"第 {curCh} 章", chipFill, titleCol,
                () => { setChapter(curCh > 1 ? curCh - 1 : maxChapters); rebuild(); },
                () => { setChapter(curCh < maxChapters ? curCh + 1 : 1); rebuild(); });
            BuildGmStepper(jrt, 452f, 102f, 412f, $"第 {curIdx} 关", chipFill, titleCol,
                () => { setIndex(curIdx > 1 ? curIdx - 1 : 8); rebuild(); },
                () => { setIndex(curIdx < 8 ? curIdx + 1 : 1); rebuild(); });

            // 快跳预设 [1, 4, 8, 12, 16]
            int[] presets = { 1, 4, 8, 12, 16 };
            float chipW = (844f - 10f * 4f) / 5f;
            for (int p = 0; p < presets.Length; p++)
            {
                int pch = Mathf.Min(presets[p], maxChapters);
                bool activePreset = curCh == pch;
                var pb = UiKit.CreateButton($"Pre_{pch}", jrt, $"第{pch}章",
                    activePreset ? UiTheme.Hex(0x3D6A80) : chipFill,
                    titleCol, 30, () =>
                    {
                        setChapter(pch);
                        setIndex(1);
                        pd.GmUnlockToStage(pch, 1);
                        setResult($"已解锁到第 {pch}-1 关", false);
                        rebuild();
                    }, cornerRadius: 12, addLabelOutline: false);
                UiKit.AnchorTopLeft((RectTransform)pb.transform, 20f + p * (chipW + 10f), 174f, chipW, 56f);
            }

            // 解锁到此关 / 进入此关开战 / 重置引导
            var unlockBtn = UiKit.CreateButton("UnlockToBtn", jrt, "解锁到此关", accentFill, accent, 30, () =>
            {
                pd.GmUnlockToStage(curCh, curIdx);
                setResult($"已解锁到 {stageTitle}", false);
                rebuild();
            }, cornerRadius: 14, addLabelOutline: false);
            UiKit.AnchorTopLeft((RectTransform)unlockBtn.transform, 20f, 246f, 412f, 68f);

            var enterBtn = UiKit.CreateButton("EnterStageBtn", jrt, "进入此关开战", okFill, okCol, 30, () =>
            {
                pd.GmUnlockToStage(curCh, curIdx);
                close();
                router.OpenTeam(targetStageId);
            }, cornerRadius: 14, addLabelOutline: false);
            UiKit.AnchorTopLeft((RectTransform)enterBtn.transform, 452f, 246f, 412f, 68f);

            var resetTutBtn = UiKit.CreateButton("ResetTutBtn", jrt, "重置引导", chipFill, titleCol, 30, () =>
            {
                pd.GmResetTutorials();
                setResult("已重置全部新手引导标记", false);
                rebuild();
            }, cornerRadius: 14, addLabelOutline: false);
            UiKit.AnchorTopLeft((RectTransform)resetTutBtn.transform, 20f, 330f, 412f, 64f);

            var jumpHomeBtn = UiKit.CreateButton("JumpHomeBtn", jrt, "切主线看本章", chipFill, accent, 30, () =>
            {
                pd.GmUnlockToStage(curCh, curIdx);
                close();
                router.OpenHome(curCh);
            }, cornerRadius: 14, addLabelOutline: false);
            UiKit.AnchorTopLeft((RectTransform)jumpHomeBtn.transform, 452f, 330f, 412f, 64f);

            // ── 分组命令按钮 ──
            var groups = new (string name, (string title, string desc, Action fn, GmCmdPostAction post)[] cmds)[]
            {
                ("资源补给", new (string, string, Action, GmCmdPostAction)[]
                {
                    ("发放测试大礼包", "+5000 灵宠币 · +3000 灵玉 · +5万经验 · +100 召唤券 · +500 印记 · +200 体力", () =>
                    {
                        pd.GmGrantResources(5000, 3000, 50000, 150, 100, 500, 200);
                        setResult("测试大礼包已到账！", false);
                    }, GmCmdPostAction.Rebuild),
                    ("补满体力 + 1000 灵玉", "快速测试开战与抽卡流程", () =>
                    {
                        pd.GmGrantResources(0, 1000, 0, 0, 0, 0, 100);
                        setResult("已发放 100 体力 + 1000 灵玉", false);
                    }, GmCmdPostAction.Rebuild),
                }),
                ("进度与图鉴", new (string, string, Action, GmCmdPostAction)[]
                {
                    ("三星通关第 1 章", "解锁五行秘境、通天塔与精英模式", () =>
                    {
                        pd.GmUnlockAllChaptersUpTo(2);
                        setResult("已三星通关第 1 章，全玩法解锁！", false);
                    }, GmCmdPostAction.Rebuild),
                    ("解锁全部 16 章地图", "主线全部关卡三星通关", () =>
                    {
                        pd.GmUnlockAllChaptersUpTo(maxChapters + 1);
                        setResult($"已解锁全部 {maxChapters} 章地图！", false);
                    }, GmCmdPostAction.Rebuild),
                    ("解锁全部 100 只灵宠", "全图鉴收录（Lv.10 ★2 + 30 碎片）", () =>
                    {
                        pd.GmUnlockAllPets();
                        setResult("全部 100 只灵宠已收录！", false);
                    }, GmCmdPostAction.Rebuild),
                }),
                ("存档重置", new (string, string, Action, GmCmdPostAction)[]
                {
                    ("一键清档（本地+云端重置为新手号）", "高危：需二次确认，彻底清空本地双槽、云端存档与排行记录", () =>
                    {
                        if (!PlatformService.IsGmAllowed || !GameManageService.Instance.HasPermission("wipe"))
                        {
                            setResult("当前 GM 角色缺少 wipe 清档权限", true);
                            UiKit.ShowToast("当前角色无清档权限");
                            rebuild();
                            return;
                        }
                        // 挂载到外层 overlayRoot（不被 holder rebuild 清空），杜绝同帧自毁导致清档无响应
                        ShowGmWipeConfirmModal(overlayRoot != null ? overlayRoot : root, router, close, rebuild, setResult);
                    }, GmCmdPostAction.None),
                }),
            };

            for (int g = 0; g < groups.Length; g++)
            {
                var grp = groups[g];
                var gLbl = UiKit.CreateText($"Grp_{g}", contentRt, grp.name, 30, groupCol, TextAnchor.MiddleLeft, true, false);
                UiKit.SetLayoutHeight(gLbl, 40f);

                for (int c = 0; c < grp.cmds.Length; c++)
                {
                    var cmd = grp.cmds[c];
                    var row = UiKit.CreateRoundedPanel($"Cmd_{g}_{c}", contentRt, btnFill, btnStroke, 14, 2f, raycast: true);
                    UiKit.SetLayoutHeight(row, 110f);
                    var rrt = (RectTransform)row.transform;

                    var ct = UiKit.CreateText("T", rrt, cmd.title, 32, titleCol, TextAnchor.MiddleLeft, true, false);
                    UiKit.AnchorTopLeft((RectTransform)ct.transform, 20f, 12f, 840f, 40f);
                    var cd = UiKit.CreateText("D", rrt, cmd.desc, 30, UiTheme.Hex(0x8A93A8), TextAnchor.MiddleLeft, false, true);
                    UiKit.AnchorBottomLeft((RectTransform)cd.transform, 20f, 12f, 840f, 42f);

                    var captured = cmd;
                    UiKit.AttachScrollSafeClick(row.gameObject, () =>
                    {
                        captured.fn();
                        if (captured.post == GmCmdPostAction.Close) close();
                        else if (captured.post == GmCmdPostAction.Rebuild) rebuild();
                    }, pressScale: true);
                }
            }

            UiKit.FinalizeScrollLayout(sr, snapToTop: true);

            // 底部执行结果反馈栏
            var (resText, resWarn) = getResult();
            var footer = UiKit.CreateText("GmResult", crt, resText, 30, resWarn ? warnCol : okCol, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorBottomLeft((RectTransform)footer.transform, 28f, 22f, 904f, 52f);
        }

        private static void BuildGmStepper(
            RectTransform parent, float x, float y, float w, string label,
            Color fill, Color txtCol, Action onMinus, Action onPlus)
        {
            var box = UiKit.CreateRoundedPanel($"Step_{label}", parent, fill, UiTheme.Hex(0x455078), 14, 1.8f);
            var brt = UiKit.AnchorTopLeft((RectTransform)box.transform, x, y, w, 68f);

            var minus = UiKit.CreateButton("Minus", brt, "−", UiTheme.Hex(0x2A314F), txtCol, 34, onMinus, cornerRadius: 12, addLabelOutline: false);
            UiKit.AnchorTopLeft((RectTransform)minus.transform, 6f, 5f, 78f, 58f);

            var lbl = UiKit.CreateText("Lbl", brt, label, 30, txtCol, TextAnchor.MiddleCenter, true, false);
            UiKit.Stretch((RectTransform)lbl.transform, 88, 4, 88, 4);

            var plus = UiKit.CreateButton("Plus", brt, "+", UiTheme.Hex(0x2A314F), txtCol, 34, onPlus, cornerRadius: 12, addLabelOutline: false);
            UiKit.AnchorTopRight((RectTransform)plus.transform, 6f, 5f, 78f, 58f);
        }

        private static void ShowGmWipeConfirmModal(
            RectTransform root,
            IAppRouter router,
            Action closeGm,
            Action rebuildGm,
            Action<string, bool> setResult)
        {
            if (root == null) return;
            var existing = root.Find("GmWipeConfirm");
            if (existing != null) UnityEngine.Object.Destroy(existing.gameObject);

            var modal = new GameObject("GmWipeConfirm", typeof(RectTransform));
            modal.transform.SetParent(root, false);
            modal.transform.SetAsLastSibling();
            var mrt = (RectTransform)modal.transform;
            UiKit.Stretch(mrt);

            bool busy = false;
            var scrim = UiKit.CreateButton("Scrim", mrt, "", new Color(0.03f, 0.04f, 0.08f, 0.72f), Color.white, 30, () =>
            {
                if (!busy && modal != null) UnityEngine.Object.Destroy(modal);
            });
            UiKit.Stretch((RectTransform)scrim.transform);

            var card = UiKit.CreateRoundedPanel("ConfirmCard", mrt, UiTheme.Hex(0x1A1D33), UiTheme.Hex(0xD9534F), 24, 3f, raycast: true);
            var crt = UiKit.AnchorCenter((RectTransform)card.transform, 0f, 0f, 840f, 490f);

            var title = UiKit.CreateText("Title", crt, GameManageClient.StandardWipeConfirmTitle, 42, UiTheme.Hex(0xFFE0B2), TextAnchor.MiddleCenter, true, false);
            UiKit.AnchorTop((RectTransform)title.transform, 34f, 740f, 52f);

            var body = UiKit.CreateText("Body", crt, GameManageClient.StandardWipeConfirmBody, 30, UiTheme.Hex(0xDCE4F2), TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)body.transform, 108f, 710f, 190f);

            Button cancelBtn = null;
            Button confirmBtn = null;

            cancelBtn = UiKit.CreateButton("Cancel", crt, "取消", UiTheme.Hex(0x343C5C), UiTheme.Hex(0xE8ECF4), 32, () =>
            {
                if (!busy && modal != null) UnityEngine.Object.Destroy(modal);
            }, cornerRadius: 16, addLabelOutline: false);
            UiKit.AnchorBottom((RectTransform)cancelBtn.transform, 36f, 320f, 88f, -180f);

            confirmBtn = UiKit.CreateButton("ConfirmWipe", crt, "确认彻底清档", UiTheme.Hex(0xB83834), Color.white, 32, async () =>
            {
                if (busy) return;
                busy = true;
                if (cancelBtn != null) cancelBtn.interactable = false;
                if (confirmBtn != null)
                {
                    confirmBtn.interactable = false;
                    var lbl = confirmBtn.GetComponentInChildren<Text>();
                    if (lbl != null) lbl.text = "清档中...";
                }

                Gp.PublishSdk.GmWipeResult res;
                try
                {
                    res = await PlayerData.Instance.GmWipeSaveAsync();
                }
                catch (Exception ex)
                {
                    res = new Gp.PublishSdk.GmWipeResult
                    {
                        Ok = false,
                        Error = ex.Message,
                        Message = $"清档异常：{ex.Message}",
                    };
                }
                finally
                {
                    busy = false;
                }

                if (modal != null) UnityEngine.Object.Destroy(modal);
                if (root == null) return;

                if (res.Ok)
                {
                    UiKit.ShowToast(res.Message);
                    closeGm?.Invoke();
                    router?.OpenHome(1);
                }
                else
                {
                    setResult?.Invoke(res.Message, true);
                    UiKit.ShowToast(res.Message);
                    rebuildGm?.Invoke();
                }
            }, cornerRadius: 16, addLabelOutline: false);
            UiKit.AnchorBottom((RectTransform)confirmBtn.transform, 36f, 340f, 88f, 180f);
        }

        // ═══════════ 8. 侧边栏复访奖励（视觉优先 Qinglv 奖台 + 抖音审核合规 + onShow 自动刷新） ═══════════

        private sealed class HostForegroundRefresher : MonoBehaviour
        {
            private Action _onShow;
            public void Bind(Action onShow) => _onShow = onShow;
            private void OnEnable() => PetTowerHostCallback.HostShow += HandleShow;
            private void OnDisable() => PetTowerHostCallback.HostShow -= HandleShow;
            private void HandleShow() => _onShow?.Invoke();
        }

        private static void BuildSidebar(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var crt = CreateModalShell(root, "侧边栏福利", 936f, 790f, close, plaqueTopOffset: -40f);
            crt.gameObject.AddComponent<HostForegroundRefresher>().Bind(rebuild);

            var pd = PlayerData.Instance;
            int reward = pd.SidebarLingyuReward;
            bool claimed = pd.SidebarRewardClaimedToday;
            bool fromSidebar = PlatformService.IsLaunchedFromSidebar();
            bool canClaim = fromSidebar && !claimed;
            string host = PlatformService.Platform == MinigamePlatform.Kuaishou ? "快手" : "抖音";

            // 1. 顶部深青玉鎏金奖励展示台（图大于文：精绘侧边栏挂坠 + 灵玉图标奖励芯片）
            var heroCard = UiKit.CreateRoundedPanel("SidebarHero", crt,
                UiTheme.Hex(0x132832, 0.96f), UiTheme.ChampagneGold, 24, 2.6f);
            var hrt = UiKit.AnchorTop((RectTransform)heroCard.transform, 124f, 852f, 228f);
            var hInner = UiKit.CreateRoundedPanel("InnerRim", hrt, Color.clear,
                new Color(UiTheme.JadeAccent.r, UiTheme.JadeAccent.g, UiTheme.JadeAccent.b, 0.34f), 19, 1.4f);
            UiKit.Stretch((RectTransform)hInner.transform, 5, 5, 5, 5);

            var heroAura = UiKit.CreateImage("HeroAura", hrt, new Color(1.00f, 0.84f, 0.42f, 0.34f));
            heroAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopLeft((RectTransform)heroAura.transform, 20f, 20f, 186f, 186f);

            var heroIcon = UiKit.CreateSpriteImage("HeroIcon", hrt, "images/ui/icon/home_sidebar.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)heroIcon.transform, 42f, 42f, 142f, 142f);

            string badgeStr = canClaim ? "✓ 侧边栏进入 · 可领" : (claimed ? "✓ 今日奖励已领取" : "每日复访专属礼");
            Color bBg = canClaim ? UiTheme.Hex(0x165A42) : (claimed ? UiTheme.Hex(0x23444A) : UiTheme.Hex(0x4D3314));
            Color bRim = canClaim ? UiTheme.Hex(0x7AE4BC) : (claimed ? UiTheme.Hex(0x88BECA) : UiTheme.Gold);
            Color bFg = canClaim ? UiTheme.Hex(0xE8FFF6) : (claimed ? UiTheme.Hex(0xD8F0F4) : UiTheme.Hex(0xFFE9AD));
            var statusPill = UiKit.CreatePill("StatusPill", hrt, bBg, bRim, 1.8f);
            var sprt = UiKit.AnchorTopLeft((RectTransform)statusPill.transform, 210f, 22f, 308f, 44f);
            var spTxt = UiKit.CreateText("T", sprt, badgeStr, 30, bFg, TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)spTxt.transform, 10, 2, 10, 2);

            var hTitle = UiKit.CreateText("HeroTitle", hrt, $"每日从{host}侧边栏进入即领", 34, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 210f, 78f, 590f, 44f);

            // 视觉图标奖励芯片（灵玉图 + 数量，绝不纯文字写奖励）
            var rewChip = UiKit.CreatePill("LingyuRewardChip", hrt, UiTheme.Hex(0x0B1A22, 0.96f), UiTheme.Gold, 2.2f);
            var rcrt = UiKit.AnchorBottomLeft((RectTransform)rewChip.transform, 210f, 24f, 240f, 66f);
            var rcIc = UiKit.CreateSpriteImage("Ic", rcrt, "images/ui/icon/currency_lingyu.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rcIc.transform, 18f, 9f, 48f, 48f);
            var rcVal = UiKit.CreateText("Val", rcrt, $"×{reward}", 38, UiTheme.Hex(0xFFE898), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rcVal.transform, 76f, 6f, 146f, 54f);

            // 2. 中部三步极简引导图卡（无大段说明文，一眼 1 秒读完）
            var stepBoard = UiKit.CreateRoundedPanel("StepBoard", crt, UiTheme.Hex(0xF7F1E3), UiTheme.PanelBorderSoft, 22, 2.2f);
            var sbrt = UiKit.AnchorTop((RectTransform)stepBoard.transform, 370f, 852f, 220f);

            var steps = new (string num, string title, string sub, bool done)[]
            {
                ("1", $"去{host}首页", "打开侧边栏", fromSidebar || claimed),
                ("2", "点击游戏卡片", "灵宠消消塔", fromSidebar || claimed),
                ("3", "返回立领", "每日刷新", claimed),
            };
            const float tileW = 248f;
            const float tileGap = 24f;
            float startX = (852f - (3 * tileW + 2 * tileGap)) * 0.5f;
            for (int i = 0; i < steps.Length; i++)
            {
                var st = steps[i];
                float tx = startX + i * (tileW + tileGap);
                var tile = UiKit.CreateRoundedPanel($"Step_{i + 1}", sbrt,
                    st.done ? UiTheme.Hex(0xE6F4EC) : UiTheme.Hex(0xFFFDF7),
                    st.done ? UiTheme.Hex(0x48A886) : UiTheme.PanelBorderSoft, 18, 2.0f);
                var trt = UiKit.AnchorTopLeft((RectTransform)tile.transform, tx, 20f, tileW, 180f);

                var numDot = UiKit.CreateImage("NumDot", trt, Color.white);
                numDot.sprite = UiSprites.Circle(
                    st.done ? UiTheme.Hex(0x1E7D5A) : (i == 2 ? UiTheme.Hex(0xC28624) : UiTheme.Hex(0x1B4C58)),
                    UiTheme.ChampagneGold, 2.0f, 48);
                var ndrt = UiKit.AnchorTop((RectTransform)numDot.transform, 14f, 48f, 48f);
                var ndTxt = UiKit.CreateText("N", ndrt, st.done ? "✓" : st.num, 30, Color.white, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)ndTxt.transform);

                var stTitle = UiKit.CreateText("T", trt, st.title, 32, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)stTitle.transform, 72f, tileW - 14f, 40f);

                var stSub = UiKit.CreateText("S", trt, st.sub, 30, st.done ? UiTheme.TextPositive : UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorBottom((RectTransform)stSub.transform, 18f, tileW - 14f, 38f);

                if (i < 2)
                {
                    var arrow = UiKit.CreateText($"Arr_{i}", sbrt, "›", 40, UiTheme.Hex(0xB28B4E), TextAnchor.MiddleCenter, false, true);
                    UiKit.AnchorTopLeft((RectTransform)arrow.transform, tx + tileW + 2f, 88f, tileGap - 4f, 44f);
                }
            }

            // 3. 底部主行动按钮
            if (canClaim)
            {
                var btn = UiKit.CreateActionButton("SidebarCta", crt, "立即领取福利", null, 480f, 102f, "success", () =>
                {
                    if (pd.ClaimSidebarReward())
                    {
                        AudioManager.PlaySfx("reward_get", 0.85f);
                        PlatformService.VibrateShort("light");
                        ResourceFlyFx.SpawnFlyToTopBar("images/ui/icon/currency_lingyu.png", 6);
                        UiKit.ShowToast($"侧边栏复访礼已到账 · 灵玉 +{reward}");
                        rebuild();
                    }
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)btn.transform, 42f, 480f, 102f);
            }
            else if (claimed)
            {
                var doneBtn = UiKit.CreateActionButton("SidebarDone", crt, "今日已领 · 明日再来", null, 460f, 96f, "cream", close, fontSize: 34);
                UiKit.AnchorBottom((RectTransform)doneBtn.transform, 44f, 460f, 96f);
            }
            else
            {
                var goBtn = UiKit.CreateActionButton("SidebarGo", crt, $"前往{host}侧边栏", null, 480f, 102f, "gold", () =>
                {
                    PlatformService.NavigateToSidebar(
                        onOk: () => UiKit.ShowToast($"请从{host}侧边栏卡片返回游戏即可领奖"),
                        onFail: msg =>
                        {
                            if (!string.IsNullOrEmpty(msg) && msg.Contains("-20041"))
                                UiKit.ShowToast("今日跳转侧边栏次数已达上限，明天再来");
                            else
                                UiKit.ShowToast($"请在{host}手机客户端内打开侧边栏");
                        });
                }, fontSize: 38);
                UiKit.AnchorBottom((RectTransform)goBtn.transform, 42f, 480f, 102f);
            }
        }

        // ═══════════ 9. 添加到桌面引导（视觉优先 Qinglv 展台 + onShow 自动刷新） ═══════════

        private static void BuildDesktopShortcut(RectTransform root, IAppRouter router, Action close, Action rebuild)
        {
            var crt = CreateModalShell(root, "添加到桌面", 936f, 660f, close, plaqueTopOffset: -40f);
            crt.gameObject.AddComponent<HostForegroundRefresher>().Bind(rebuild);

            var pd = PlayerData.Instance;
            string host = PlatformService.Platform == MinigamePlatform.Kuaishou ? "快手" : "抖音";
            bool added = PlatformService.IsDesktopShortcutAdded();
            bool available = PlatformService.IsDesktopShortcutAvailable();
            bool claimed = pd.DesktopShortcutRewardClaimed;

            // 1. 顶部深青玉展台（图大于文：手机桌面精绘图标 + 首次添加灵玉奖励芯片 + 快捷亮点）
            var heroCard = UiKit.CreateFlagshipPanel("DesktopHero", crt, "obsidian");
            var hrt = UiKit.AnchorTop((RectTransform)heroCard.transform, 126f, 852f, 244f);

            var heroAura = UiKit.CreateImage("HeroAura", hrt, new Color(0.42f, 0.94f, 0.78f, 0.32f));
            heroAura.sprite = UiSprites.SoftRadialAura();
            UiKit.AnchorTopLeft((RectTransform)heroAura.transform, 20f, 24f, 188f, 188f);

            var heroIcon = UiKit.CreateSpriteImage("HeroIcon", hrt, "images/ui/icon/home_desktop.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)heroIcon.transform, 42f, 46f, 144f, 144f);

            var tagPill = UiKit.CreatePill("DesktopStatusPill", hrt,
                added ? UiTheme.Hex(0x165A42) : UiTheme.Hex(0x1E4652),
                added ? UiTheme.Hex(0x7AE4BC) : UiTheme.ChampagneGold, 1.8f);
            var tprt = UiKit.AnchorTopLeft((RectTransform)tagPill.transform, 210f, 24f, 252f, 44f);
            var tpTxt = UiKit.CreateText("T", tprt, added ? "✓ 已固定桌面" : "首次添加有礼", 30,
                added ? UiTheme.Hex(0xE8FFF6) : UiTheme.Hex(0xFFE9AD), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)tpTxt.transform, 8, 2, 8, 2);

            var hTitle = UiKit.CreateText("HeroTitle", hrt, "灵宠消消塔 · 桌面直达", 36, UiTheme.Hex(0xFFFBF0), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)hTitle.transform, 210f, 80f, 590f, 44f);

            // 首次添加灵玉奖励图标芯片 + 桌面直达亮点
            var rewardChip = UiKit.CreatePill("DesktopRewardChip", hrt,
                UiTheme.Hex(0x0D1E27, 0.94f), claimed ? UiTheme.Hex(0x6C8894, 0.65f) : UiTheme.ChampagneGold, 1.8f);
            var rrt = UiKit.AnchorBottomLeft((RectTransform)rewardChip.transform, 210f, 24f, 276f, 62f);
            var rIc = UiKit.CreateSpriteImage("LingyuIcon", rrt, "images/ui/icon/currency_lingyu.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)rIc.transform, 14f, 11f, 40f, 40f);
            var rTxt = UiKit.CreateText("LingyuAmt", rrt,
                claimed ? "首次灵玉已领" : $"×{PlayerData.DesktopShortcutLingyuReward} 灵玉",
                30, claimed ? UiTheme.Hex(0xA4BEC8) : UiTheme.Hex(0xFFE9AD), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)rTxt.transform, 62f, 8f, 202f, 46f);

            var p2 = UiKit.CreatePill("Perk_Direct", hrt, UiTheme.Hex(0x0D1E27, 0.94f), UiTheme.Hex(0x69C8A8, 0.72f), 1.6f);
            var p2rt = UiKit.AnchorBottomLeft((RectTransform)p2.transform, 502f, 24f, 266f, 62f);
            var p2t = UiKit.CreateText("T", p2rt, "桌面一键秒进", 30, UiTheme.Hex(0xD8FFF0), TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)p2t.transform, 8, 2, 8, 2);

            // 2. 简洁状态提示条
            string hintStr = added
                ? (claimed ? "桌面快捷图标已就绪，随时点击直达游戏" : $"已固定至桌面，点击领取 {PlayerData.DesktopShortcutLingyuReward} 灵玉！")
                : (available
                    ? "点击下方按钮，将图标固定到手机桌面"
                    : $"当前为预览环境，{host}客户端真机可一键添加");
            var hintTxt = UiKit.CreateText("DesktopHint", crt, hintStr, 30,
                added ? UiTheme.TextPositive : UiTheme.TextSub, TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorTop((RectTransform)hintTxt.transform, 396f, 840f, 48f);

            // 3. 底部主 CTA
            if (added && claimed)
            {
                var okBtn = UiKit.CreateActionButton("DesktopDone", crt, "已添加 · 知道了", null, 440f, 96f, "cream", close, fontSize: 34);
                UiKit.AnchorBottom((RectTransform)okBtn.transform, 46f, 440f, 96f);
            }
            else if (added && !claimed)
            {
                var claimBtn = UiKit.CreateActionButton("DesktopClaim", crt, $"领取 {PlayerData.DesktopShortcutLingyuReward} 灵玉", null, 460f, 100f, "gold", () =>
                {
                    if (pd.ClaimDesktopShortcutReward())
                    {
                        AudioManager.PlaySfx("reward_get", 0.85f);
                        UiKit.ShowToast($"领取成功：灵玉 +{PlayerData.DesktopShortcutLingyuReward}");
                        router?.RefreshActiveScene();
                    }
                    close();
                }, fontSize: 36);
                UiKit.AnchorBottom((RectTransform)claimBtn.transform, 46f, 460f, 100f);
            }
            else
            {
                var btn = UiKit.CreateActionButton(
                    "DesktopCta", crt,
                    available ? "立即添加到桌面" : "知道了",
                    null, 460f, 100f, available ? "success" : "cream",
                    () =>
                    {
                        if (!available) { close(); return; }
                        PlatformService.AddDesktopShortcut(
                            onOk: () =>
                            {
                                bool got = pd.ClaimDesktopShortcutReward();
                                AudioManager.PlaySfx("reward_get", 0.85f);
                                UiKit.ShowToast(got
                                    ? $"已添加到手机桌面，灵玉 +{PlayerData.DesktopShortcutLingyuReward}！"
                                    : "已添加到手机桌面");
                                router?.RefreshActiveScene();
                                close();
                            },
                            onFail: msg =>
                            {
                                if (!string.IsNullOrEmpty(msg) && msg == "gesture_retry")
                                {
                                    UiKit.ShowToast("请再轻点一次屏幕确认添加桌面");
                                    return;
                                }
                                UiKit.ShowToast(!string.IsNullOrEmpty(msg) && msg.Contains("cancel") ? "已取消添加" : "添加失败，请稍后重试");
                                close();
                            });
                    },
                    fontSize: 36);
                UiKit.AnchorBottom((RectTransform)btn.transform, 46f, 460f, 100f);
            }
        }

        // ═══════════ 10. 章节通关宝箱总览弹窗（Style A 青玉鎏金 · 宝箱内容全景 + 逐项已获得标识） ═══════════

        private static void BuildChapterReward(RectTransform root, IAppRouter router, int chapter, Action close, Action refresh)
        {
            var db = BalanceDatabase.Instance;
            var pd = PlayerData.Instance;
            var stages = db.GetStagesOfChapter(chapter);
            string petId = db.GetChapterRewardPet(chapter);
            var pet = db.GetPet(petId);
            string chapterName = db.GetChapterName(chapter);

            int totalStages = stages.Count;
            int cleared = 0;
            int earnedStars = 0;
            int maxStars = totalStages * 3;
            int totalLingyu = 0;
            int earnedLingyu = 0;
            int totalCoins = 0;
            int earnedCoins = 0;
            int totalExp = 0;
            int earnedExp = 0;
            StageDef bossStage = null;
            StageDef nextTargetStage = null;

            for (int i = 0; i < totalStages; i++)
            {
                var st = stages[i];
                int stStars = pd.StarsOf(st.Id);
                bool stCleared = stStars > 0;
                if (stCleared)
                {
                    cleared++;
                    earnedStars += stStars;
                }
                else if (nextTargetStage == null && pd.IsUnlocked(st))
                {
                    nextTargetStage = st;
                }

                if (st.IsBoss || i == totalStages - 1)
                {
                    bossStage = st;
                }

                int stLingyu = st.IsBoss
                    ? db.Root.Economy.Milestone.BossFirstClearLingyu
                    : db.Root.Economy.Milestone.FirstClearLingyu;
                int stCoins3 = Formulas.StageCoinReward(st.EffectiveChapter, 3, st.Type, db);
                int stExp3 = Formulas.StageDrops(st.DropTableId, st.EffectiveChapter, 3, st.Type, db).Exp;
                totalLingyu += stLingyu;
                totalCoins += stCoins3;
                totalExp += stExp3;
                if (stCleared)
                {
                    earnedLingyu += stLingyu;
                    earnedCoins += Formulas.StageCoinReward(st.EffectiveChapter, stStars, st.Type, db);
                    earnedExp += Formulas.StageDrops(st.DropTableId, st.EffectiveChapter, stStars, st.Type, db).Exp;
                }
            }

            bool allCleared = totalStages > 0 && cleared >= totalStages;
            // 单一口径：严禁把 bossCleared 冒充已拥有灵宠；全通且未拥有时必须显示真实可领取状态与【立即领取】按钮
            bool canClaimPet = pd.CanClaimChapterRewardPet(chapter);
            bool petOwned = pet != null && pd.IsOwned(pet.Id);
            bool fullyDone = allCleared && !canClaimPet;
            float ratio = totalStages > 0 ? Mathf.Clamp01((float)cleared / totalStages) : 0f;

            var crt = CreateModalShell(
                root,
                $"第{chapter}章 · 通关宝箱",
                968f,
                1310f,
                close,
                plaqueTopOffset: -52f);

            // ── 1. 顶部玄玉宝箱总览横幅（宝箱主视觉 + 全章通关进度 + 8 关里程碑珠串） ──
            var banner = UiKit.CreateFlagshipPanel("ChestBanner", crt, "obsidian");
            var brt = UiKit.AnchorTop((RectTransform)banner.transform, 114f, 896f, 218f);
            UiKit.AddShadow(banner, new Color(0.03f, 0.08f, 0.11f, 0.36f), 0f, -5f);

            // 左侧鎏金宝箱光环 + 宝箱插画
            var chestHalo = UiKit.CreateImage("BannerChestHalo", brt,
                allCleared ? new Color(0.32f, 0.88f, 0.70f, 0.45f) : new Color(0.96f, 0.80f, 0.42f, 0.56f));
            chestHalo.sprite = UiSprites.SoftGoldHalo();
            UiKit.AnchorTopLeft((RectTransform)chestHalo.transform, 8f, 16f, 186f, 186f);

            var chestIllu = UiKit.CreateSpriteImage("BannerChestArt", brt, "subpackages/pkg-scene/images/ui/icon/quest_chest.png", preserveAspect: true);
            UiKit.AnchorTopLeft((RectTransform)chestIllu.transform, 24f, 32f, 152f, 152f);

            // 右侧章名 + 状态印章 + 星级说明 + 进度条 + 8 关里程碑珠串
            string bannerTitle = !string.IsNullOrEmpty(chapterName) && chapterName.StartsWith("第", StringComparison.Ordinal)
                ? chapterName
                : $"第{chapter}章 · {chapterName}";
            var chTitle = UiKit.CreateText("ChTitle", brt, bannerTitle, 37, UiTheme.PlaqueGoldText, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)chTitle.transform, 194f, 18f, 430f, 44f);

            var stPill = UiKit.CreatePill(
                "StatusPill",
                brt,
                canClaimPet ? UiTheme.Hex(0x8C4B0C, 0.98f)
                    : (fullyDone ? UiTheme.Hex(0x1B6D57, 0.98f) : UiTheme.Hex(0x0B1E24, 0.96f)),
                canClaimPet ? UiTheme.Gold
                    : (fullyDone ? UiTheme.Hex(0x96F2D6) : UiTheme.ChampagneGold),
                2.0f);
            var sprt = UiKit.AnchorTopRight((RectTransform)stPill.transform, 20f, 16f, 244f, 46f);
            var stTxt = UiKit.CreateText("ST", sprt,
                canClaimPet ? "可领取首领" : (fullyDone ? "✓ 已全部获得" : $"通关 {cleared}/{totalStages} 关"),
                30,
                canClaimPet || fullyDone ? UiTheme.Hex(0xFFFDF6) : UiTheme.PlaqueGoldText,
                TextAnchor.MiddleCenter, false, true);
            UiKit.Stretch((RectTransform)stTxt.transform, 6, 0, 6, 0);

            var subLine = UiKit.CreateText("SubLine", brt,
                $"通关关卡解锁珍宝 · 累计星级 {earnedStars}/{maxStars} ★",
                30, UiTheme.Hex(0xC6DDD8), TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)subLine.transform, 194f, 68f, 682f, 36f);

            const float progW = 674f;
            var track = UiKit.CreatePill("ChestProgTrack", brt, UiTheme.Hex(0x071318, 0.96f), UiTheme.Hex(0x3D6A68, 0.78f), 1.4f);
            var trt = UiKit.AnchorTopLeft((RectTransform)track.transform, 194f, 112f, progW, 18f);
            if (ratio > 0.005f)
            {
                float fw = Mathf.Max(18f, progW * ratio);
                var fill = UiKit.CreatePill("ChestProgFill", trt, allCleared ? UiTheme.ChampagneGold : UiTheme.Hex(0x3EC9A7), Color.clear, 0f);
                var frt = (RectTransform)fill.transform;
                frt.anchorMin = frt.anchorMax = new Vector2(0f, 0.5f);
                frt.pivot = new Vector2(0f, 0.5f);
                frt.anchoredPosition = Vector2.zero;
                frt.sizeDelta = new Vector2(fw, 18f);
            }

            // 8 关里程碑进度珠串（一目了然看到哪一关已通关、哪一关是下一目标、第 8 关为首领大奖）
            if (totalStages > 0)
            {
                const float trackStartX = 204f;
                const float trackSpan = 648f;
                float stepX = totalStages > 1 ? trackSpan / (totalStages - 1) : 0f;
                var line = UiKit.CreateImage("BeadLine", brt, UiTheme.Hex(0x31545B, 0.85f));
                UiKit.AnchorTopLeft((RectTransform)line.transform, trackStartX + 16f, 170f, trackSpan - 16f, 4f);

                for (int i = 0; i < totalStages; i++)
                {
                    var st = stages[i];
                    bool stCleared = pd.StarsOf(st.Id) > 0;
                    bool isNext = nextTargetStage != null && nextTargetStage.Id == st.Id;
                    bool isBoss = st.IsBoss || i == totalStages - 1;
                    float sz = isBoss ? 48f : 42f;
                    float bx = trackStartX + i * stepX - sz * 0.5f + 12f;
                    float by = 172f - sz * 0.5f;

                    Color bFill = stCleared ? UiTheme.Hex(0x24856B)
                        : (isNext ? UiTheme.Hex(0xD8A23D)
                        : (isBoss ? UiTheme.Hex(0x3D2618) : UiTheme.Hex(0x152B34)));
                    Color bRim = stCleared ? UiTheme.Hex(0x98F2D6)
                        : (isNext ? UiTheme.Hex(0xFFF2C2)
                        : (isBoss ? UiTheme.ChampagneGold : UiTheme.Hex(0x496D74)));
                    Color bTxtCol = stCleared ? UiTheme.Hex(0xFFFDF6)
                        : (isNext ? UiTheme.Hex(0x2A1804)
                        : (isBoss ? UiTheme.PlaqueGoldText : UiTheme.Hex(0xA6C0C4)));

                    var bead = UiKit.CreateImage($"StageBead_{i + 1}", brt, Color.white);
                    bead.sprite = UiSprites.Circle(bFill, bRim, isBoss || isNext ? 2.6f : 1.8f, 48);
                    var beadRt = UiKit.AnchorTopLeft((RectTransform)bead.transform, bx, by, sz, sz);
                    string bLbl = stCleared ? "✓" : (isBoss ? "首" : (i + 1).ToString());
                    var bt = UiKit.CreateText("L", beadRt, bLbl, 30, bTxtCol, TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)bt.transform);
                }
            }

            // ── 2. 宝箱镇箱大奖：本章首领灵宠（全身无裁切立绘 + 已获得印章 + 可选灵宠图鉴入口） ──
            var grandHead = UiKit.CreateText("GrandHead", crt, "◆ 宝箱镇箱大奖 · 本章首领灵宠", 31, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)grandHead.transform, 38f, 344f, 500f, 38f);

            string bossTargetNote = bossStage != null
                ? $"通关第 {chapter}-{bossStage.Index} 关首领收服"
                : $"通关第 {chapter} 章首领收服";
            var grandNote = UiKit.CreateText("GrandNote", crt, bossTargetNote, 30, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)grandNote.transform, 38f, 346f, 380f, 36f);

            if (pet != null)
            {
                Color rarCol = UiTheme.RarityColor(pet.Rarity);
                var grandCard = UiKit.CreateFlagshipPanel(
                    "GrandPetCard",
                    crt,
                    petOwned ? "note_jade" : (canClaimPet ? "loot_gold" : "porcelain"));
                var gcrt = UiKit.AnchorTop((RectTransform)grandCard.transform, 388f, 896f, 320f);
                UiKit.AddShadow(grandCard, new Color(0.10f, 0.08f, 0.04f, 0.16f), 0f, -4f);

                // 左侧品质阶层宝石光韵展台（272×272）
                Color stageJewelBg = pet.Rarity >= 4 ? UiTheme.Hex(0x301706)
                    : (pet.Rarity == 3 ? UiTheme.Hex(0x230D3D)
                    : (pet.Rarity == 2 ? UiTheme.Hex(0x0B2145) : UiTheme.Hex(0x0D2C22)));
                var stageBox = UiKit.CreateRoundedPanel("PetStageBox", gcrt, stageJewelBg, Color.Lerp(rarCol, UiTheme.ChampagneGold, 0.40f), 20, 2.5f);
                var sbrt = UiKit.AnchorTopLeft((RectTransform)stageBox.transform, 20f, 24f, 272f, 272f);

                var stageAura = UiKit.CreateImage("PetStageAura", sbrt, new Color(rarCol.r, rarCol.g, rarCol.b, 0.56f));
                stageAura.sprite = UiSprites.SoftRadialAura();
                UiKit.Stretch((RectTransform)stageAura.transform, 2, 2, 2, 2);

                var stageShadow = UiKit.CreateImage("PetStageShadow", sbrt, new Color(0.03f, 0.02f, 0.05f, 0.52f));
                stageShadow.sprite = UiSprites.GroundShadowOval();
                UiKit.AnchorBottom((RectTransform)stageShadow.transform, 14f, 160f, 26f);

                var fullBody = UiKit.CreateSpriteImage(
                    "PetFullBody",
                    sbrt,
                    AssetLoader.PetShowcasePath(pet.Id, 1, pd.EquippedSkinOf(pet.Id)),
                    preserveAspect: true);
                UiKit.Stretch((RectTransform)fullBody.transform, 10, 12, 10, 10);

                var rb = UiKit.CreateRarityBadge(sbrt, pet.Rarity, 58f);
                UiKit.AnchorTopLeft(rb, 8f, 8f, rb.sizeDelta.x, rb.sizeDelta.y);

                var elOrb = UiKit.CreateSpriteImage("ElOrb", sbrt, AssetLoader.OrbImagePath(pet.Element), preserveAspect: true);
                UiKit.AnchorTopRight((RectTransform)elOrb.transform, 10f, 10f, 48f, 48f);

                // 右侧灵宠信息 + 专属技能 + 已获得/未获得明确状态 + 可选图鉴查看按钮
                var petNameTxt = UiKit.CreateText("PetName", gcrt, pet.Name, 40, UiTheme.TextMain, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)petNameTxt.transform, 310f, 20f, 230f, 46f);

                var roleBadge = UiKit.CreateRoleBadge(gcrt, pet.Role, height: 38f, fontSize: 30);
                UiKit.AnchorTopLeft(roleBadge, 310f + Mathf.Min(196f, (pet.Name?.Length ?? 3) * 38f + 10f), 24f, roleBadge.sizeDelta.x, roleBadge.sizeDelta.y);

                // 右上角高辨识度获得状态徽章
                var petStatusPill = UiKit.CreatePill(
                    "PetObtainedPill",
                    gcrt,
                    canClaimPet ? UiTheme.Hex(0xB85A10)
                        : (petOwned ? UiTheme.Hex(0x1E7D5A) : UiTheme.Hex(0xFFF1CF)),
                    canClaimPet ? UiTheme.Gold
                        : (petOwned ? UiTheme.Hex(0x8FEBC8) : UiTheme.Gold),
                    2.2f);
                var psrt = UiKit.AnchorTopRight((RectTransform)petStatusPill.transform, 18f, 20f, 178f, 46f);
                var psTxt = UiKit.CreateText("PST", psrt,
                    canClaimPet ? "待领取" : (petOwned ? "✓ 已获得" : "首领通关送"),
                    30,
                    canClaimPet || petOwned ? UiTheme.Hex(0xFFFDF6) : UiTheme.Hex(0x7B4C08),
                    TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)psTxt.transform, 6, 0, 6, 0);

                // 专属技能简介（来自真实 BalanceDatabase）
                var skill = db.GetSkill(pet.SkillId);
                string skillHead = skill != null ? $"专属绝技 · {skill.Name}" : $"属性 · {BalanceDatabase.ElementName(pet.Element)}系灵宠";
                var skTitle = UiKit.CreateText("SkillHead", gcrt, skillHead, 31, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skTitle.transform, 310f, 76f, 566f, 38f);

                string skillDesc = skill != null && !string.IsNullOrEmpty(skill.Desc)
                    ? skill.Desc
                    : "随队出战可提供强力五行压制与羁绊加成。";
                if (skillDesc.Length > 38) skillDesc = skillDesc.Substring(0, 37) + "…";
                var skDesc = UiKit.CreateText("SkillDesc", gcrt, skillDesc, 30, UiTheme.TextSub, TextAnchor.UpperLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)skDesc.transform, 310f, 118f, 566f, 70f);

                // 获取状态说明行
                string obtainHint = canClaimPet
                    ? "已全通本章，点下方按钮立即收服首领！"
                    : (petOwned
                        ? "✓ 已收入图鉴，再通首领可获养成资源"
                        : $"击败第 {chapter}-{bossStage?.Index ?? totalStages} 关首领直接收服");
                var hintTxt = UiKit.CreateText("ObtainHint", gcrt, obtainHint, 30,
                    petOwned ? UiTheme.TextPositive : UiTheme.Hex(0x8D5A14), TextAnchor.MiddleLeft, false, true);
                UiKit.AnchorTopLeft((RectTransform)hintTxt.transform, 310f, 194f, 566f, 38f);

                // 底部左侧属性胶囊 + 右侧「查看灵宠图鉴 ›」可选副按钮（高 62px 达标触控热区，绝不强跳）
                var elPill = UiKit.CreatePill("ElPill", gcrt, UiTheme.Hex(0xEFE8D6), UiTheme.PanelBorder, 1.6f);
                var eprt = UiKit.AnchorBottomLeft((RectTransform)elPill.transform, 310f, 20f, 266f, 52f);
                var epTxt = UiKit.CreateText("ET", eprt,
                    $"{UiTheme.RarityCode(pet.Rarity)} · {BalanceDatabase.ElementName(pet.Element)}系灵宠",
                    30, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)epTxt.transform, 6, 0, 6, 0);

                string capturedPetId = pet.Id;
                bool previewOnly = !pd.IsOwned(pet.Id);
                var detailBtn = UiKit.CreateActionButton(
                    "InspectPetBtn",
                    gcrt,
                    "查看灵宠图鉴 ›",
                    null,
                    268f,
                    62f,
                    "cream",
                    () =>
                    {
                        close();
                        router?.OpenPetDetail(capturedPetId, () => router.OpenHome(chapter), preview: previewOnly);
                    },
                    fontSize: 30);
                UiKit.AnchorBottomRight((RectTransform)detailBtn.transform, 18f, 16f, 268f, 62f);
            }

            // ── 3. 宝箱内置资源清单（全章真实数值累计 + 逐项已获得/已领进度标识） ──
            var resHead = UiKit.CreateText("ResHead", crt, "◆ 宝箱内置资源清单（全章累计可得）", 31, UiTheme.TextTitle, TextAnchor.MiddleLeft, false, true);
            UiKit.AnchorTopLeft((RectTransform)resHead.transform, 38f, 722f, 530f, 38f);

            var resNote = UiKit.CreateText("ResNote", crt, "按三星通关累计统计", 30, UiTheme.TextSub, TextAnchor.MiddleRight, false, true);
            UiKit.AnchorTopRight((RectTransform)resNote.transform, 38f, 724f, 330f, 36f);

            var resourceTiles = new (string name, string icon, string amountStr, string statusStr, bool fullDone, bool partialDone)[]
            {
                (
                    "首通灵玉",
                    "images/ui/icon/currency_lingyu.png",
                    $"×{totalLingyu:N0}",
                    allCleared ? "✓ 已获得" : (earnedLingyu > 0 ? $"已领 {earnedLingyu}/{totalLingyu}" : "首通获得"),
                    allCleared,
                    earnedLingyu > 0 && !allCleared
                ),
                (
                    "灵宠币",
                    "images/ui/icon/currency_coin.png",
                    $"×{totalCoins:N0}",
                    allCleared ? "✓ 已获得" : (earnedCoins > 0 ? $"已领 {cleared}/{totalStages}关" : "通关获得"),
                    allCleared,
                    earnedCoins > 0 && !allCleared
                ),
                (
                    "灵宠经验",
                    "images/ui/icon/currency_exp.png",
                    $"×{totalExp:N0}",
                    allCleared ? "✓ 已获得" : (earnedExp > 0 ? $"已领 {cleared}/{totalStages}关" : "通关获得"),
                    allCleared,
                    earnedExp > 0 && !allCleared
                ),
            };

            const float tileW = 282f;
            const float tileH = 290f;
            const float tileGap = 24f;
            float tileStartX = (968f - (3 * tileW + 2 * tileGap)) * 0.5f;

            for (int i = 0; i < resourceTiles.Length; i++)
            {
                var t = resourceTiles[i];
                float tx = tileStartX + i * (tileW + tileGap);
                var tile = UiKit.CreateFlagshipPanel(
                    $"ChestTile_{i}",
                    crt,
                    t.fullDone ? "note_jade" : (i == 0 ? "loot_gold" : "loot"));
                var tileRt = UiKit.AnchorTopLeft((RectTransform)tile.transform, tx, 768f, tileW, tileH);
                UiKit.AddShadow(tile, new Color(0.10f, 0.08f, 0.04f, 0.14f), 0f, -4f);

                // 顶部居中图标圆盘
                var medBg = UiKit.CreateImage("MedBg", tileRt, Color.white);
                medBg.sprite = UiSprites.Circle(
                    t.fullDone ? UiTheme.Hex(0xD4ECE0) : UiTheme.Hex(0xF3EAD6),
                    t.fullDone ? UiTheme.Hex(0x3CA684) : UiTheme.ChampagneGold,
                    2.4f, 108);
                var mRt = UiKit.AnchorTop((RectTransform)medBg.transform, 18f, 104f, 104f);

                var ic = UiKit.CreateSpriteImage("Icon", mRt, t.icon, preserveAspect: true);
                UiKit.Stretch((RectTransform)ic.transform, 14, 14, 14, 14);

                // 右上角已获得翠玉勾章
                if (t.fullDone)
                {
                    var checkDot = UiKit.CreateImage("DoneDot", tileRt, Color.white);
                    checkDot.sprite = UiSprites.Circle(UiTheme.Hex(0x1E7D5A), UiTheme.Hex(0x98F2D6), 2.2f, 44);
                    var cdrt = UiKit.AnchorTopRight((RectTransform)checkDot.transform, 12f, 12f, 40f, 40f);
                    var cdTxt = UiKit.CreateText("C", cdrt, "✓", 30, UiTheme.Hex(0xFFFDF6), TextAnchor.MiddleCenter, false, true);
                    UiKit.Stretch((RectTransform)cdTxt.transform);
                }

                // 资源名称 + 醒目数值
                var nm = UiKit.CreateText("Name", tileRt, t.name, 30, UiTheme.TextMain, TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)nm.transform, 130f, tileW - 20f, 36f);

                var val = UiKit.CreateText("Val", tileRt, t.amountStr, 37,
                    t.fullDone ? UiTheme.TextPositive : UiTheme.Hex(0x9A6212), TextAnchor.MiddleCenter, false, true);
                UiKit.AnchorTop((RectTransform)val.transform, 168f, tileW - 18f, 44f);

                // 底部明确获取状态胶囊（✓ 已获得 / 已领 X/Y / 首通获得）
                Color pillBg = t.fullDone ? UiTheme.Hex(0x1E7D5A)
                    : (t.partialDone ? UiTheme.Hex(0xE8F3EC) : UiTheme.Hex(0xEAE3D1));
                Color pillRim = t.fullDone ? UiTheme.Hex(0x8FEBC8)
                    : (t.partialDone ? UiTheme.Hex(0x45A888) : UiTheme.PanelBorderSoft);
                Color pillTxt = t.fullDone ? UiTheme.Hex(0xFFFDF6)
                    : (t.partialDone ? UiTheme.TextPositive : UiTheme.TextSub);

                var sPill = UiKit.CreatePill("TileStatus", tileRt, pillBg, pillRim, 1.8f);
                var sPrt = UiKit.AnchorBottom((RectTransform)sPill.transform, 16f, tileW - 24f, 46f);
                var sTxt = UiKit.CreateText("T", sPrt, t.statusStr, 30, pillTxt, TextAnchor.MiddleCenter, false, true);
                UiKit.Stretch((RectTransform)sTxt.transform, 6, 0, 6, 0);
            }

            // ── 4. 底部行动提示与主 CTA（可补领首领 / 直达下一未通关 / 前往下一章 / 关闭） ──
            bool hasNextChapter = db.Chapters.Contains(chapter + 1) && pd.IsChapterUnlocked(chapter + 1);
            string footHint = canClaimPet && pet != null
                ? $"本章全通！点击立即收服首领灵宠「{pet.Name}」"
                : (allCleared
                    ? "✓ 本章首领与全部通关奖励已收入囊中！"
                    : (nextTargetStage != null
                        ? $"下一目标：第 {chapter}-{nextTargetStage.Index} 关「{nextTargetStage.Name}」"
                        : "通关前置章节后解锁本章挑战"));
            var footTxt = UiKit.CreateText("FootHint", crt, footHint, 30,
                canClaimPet ? UiTheme.Hex(0x9A5608) : (allCleared ? UiTheme.TextPositive : UiTheme.TextSub),
                TextAnchor.MiddleCenter, false, true);
            UiKit.AnchorBottom((RectTransform)footTxt.transform, 146f, 896f, 40f);

            if (canClaimPet && pet != null)
            {
                int claimCh = chapter;
                string claimName = pet.Name;
                var claimBtn = UiKit.CreateActionButton(
                    "ClaimChapterPetBtn",
                    crt,
                    $"立即领取 · {claimName}",
                    null,
                    496f,
                    92f,
                    "gold",
                    () =>
                    {
                        if (!pd.ClaimChapterRewardPet(claimCh)) return;
                        AudioManager.PlayRewardGet();
                        UiKit.ShowToast($"恭喜收服本章首领【{claimName}】！");
                        refresh?.Invoke();
                    },
                    fontSize: 35);
                UiKit.AnchorBottomLeft((RectTransform)claimBtn.transform, 56f, 38f, 496f, 92f);

                var closeBtn2 = UiKit.CreateActionButton(
                    "CloseChestBtn",
                    crt,
                    "稍后再领",
                    null,
                    276f,
                    92f,
                    "cream",
                    close,
                    fontSize: 32);
                UiKit.AnchorBottomRight((RectTransform)closeBtn2.transform, 56f, 38f, 276f, 92f);
            }
            else if (!allCleared && nextTargetStage != null)
            {
                string targetStageId = nextTargetStage.Id;
                var goBtn = UiKit.CreateActionButton(
                    "GoChallengeBtn",
                    crt,
                    $"前往挑战第 {chapter}-{nextTargetStage.Index} 关",
                    null,
                    496f,
                    92f,
                    "gold",
                    () =>
                    {
                        close();
                        router?.OpenTeam(targetStageId);
                    },
                    fontSize: 35);
                UiKit.AnchorBottomLeft((RectTransform)goBtn.transform, 56f, 38f, 496f, 92f);

                var closeBtn2 = UiKit.CreateActionButton(
                    "LaterBtn",
                    crt,
                    "稍后再说",
                    null,
                    276f,
                    92f,
                    "cream",
                    close,
                    fontSize: 32);
                UiKit.AnchorBottomRight((RectTransform)closeBtn2.transform, 56f, 38f, 276f, 92f);
            }
            else if (allCleared && hasNextChapter)
            {
                int nextCh = chapter + 1;
                var nextBtn = UiKit.CreateActionButton(
                    "NextChapterBtn",
                    crt,
                    $"前往第 {nextCh} 章 ›",
                    null,
                    468f,
                    92f,
                    "success",
                    () =>
                    {
                        close();
                        router?.OpenHome(nextCh);
                    },
                    fontSize: 35);
                UiKit.AnchorBottomLeft((RectTransform)nextBtn.transform, 64f, 38f, 468f, 92f);

                var closeBtn2 = UiKit.CreateActionButton(
                    "CloseChestBtn",
                    crt,
                    "关闭",
                    null,
                    286f,
                    92f,
                    "cream",
                    close,
                    fontSize: 32);
                UiKit.AnchorBottomRight((RectTransform)closeBtn2.transform, 64f, 38f, 286f, 92f);
            }
            else
            {
                var okBtn = UiKit.CreateActionButton(
                    "CloseChestBtn",
                    crt,
                    "知道了",
                    null,
                    420f,
                    92f,
                    "cream",
                    close,
                    fontSize: 34);
                UiKit.AnchorBottom((RectTransform)okBtn.transform, 38f, 420f, 92f);
            }
        }

        private static string FormatCountdownMs(long ms)
        {
            if (ms <= 0) return "00:00";
            long totalSec = (ms + 999) / 1000;
            long h = totalSec / 3600;
            long m = (totalSec % 3600) / 60;
            long sec = totalSec % 60;
            return h > 0 ? $"{h}时{m:D2}分" : $"{m:D2}:{sec:D2}";
        }

        private static string RewardIcon(RewardBundleDef r)
        {
            if (r == null) return "images/ui/icon/currency_coin.png";
            if (r.Tickets > 0) return "images/ui/icon/currency_ticket.png";
            if (r.Lingyu > 0) return "images/ui/icon/currency_lingyu.png";
            if (r.Shards > 0 || r.Universal > 0) return "images/ui/icon/currency_shard.png";
            if (r.Stamina > 0) return "images/ui/icon/currency_stamina.png";
            if (r.Exp > 0) return "images/ui/icon/currency_exp.png";
            return "images/ui/icon/currency_coin.png";
        }

        private static string FormatRewardPrimary(RewardBundleDef r)
        {
            if (r == null) return "";
            if (r.Tickets > 0) return $"×{r.Tickets}";
            if (r.Lingyu > 0) return $"×{r.Lingyu}";
            if (r.Coins > 0) return $"×{r.Coins}";
            if (r.Exp > 0) return $"×{r.Exp}";
            if (r.Stamina > 0) return $"×{r.Stamina}";
            if (r.Shards > 0) return $"×{r.Shards}";
            if (r.Universal > 0) return $"×{r.Universal}";
            return "";
        }

        private static string FormatRewardShort(RewardBundleDef r)
        {
            if (r == null) return "";
            var parts = new List<string>();
            if (r.Tickets > 0) parts.Add($"召唤券×{r.Tickets}");
            if (r.Lingyu > 0) parts.Add($"灵玉×{r.Lingyu}");
            if (r.Coins > 0) parts.Add($"灵宠币×{r.Coins}");
            if (r.Exp > 0) parts.Add($"经验×{r.Exp}");
            if (r.Stamina > 0) parts.Add($"体力×{r.Stamina}");
            if (r.Shards > 0) parts.Add($"碎片×{r.Shards}");
            if (r.Universal > 0) parts.Add($"通用碎×{r.Universal}");
            return string.Join(" ", parts);
        }
    }
}
