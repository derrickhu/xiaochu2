using System;
using System.IO;
using NUnit.Framework;
#if UNITY_EDITOR
using PetTower.UI.Battle;
#endif

namespace PetTower.Tests
{
    /// <summary>
    /// 拖珠抬手卡死根治看门狗 & 影院级技能奥义 Cut-in 资产/结构回归单测（兼容 Headless NUnit 与 Unity EditMode）：
    /// 1) 确定性验证 BoardDragReleaseGuard 在触屏丢弃 OnPointerUp / 滑出屏边 / 副指误触 / 鼠标离窗等全部边界条件下 100% 精准收尾；
    /// 2) 源码守卫：BattleBoardView 具备 IBeginDragHandler + pointerId 锁定 + 硬件轮询看门狗 + OnApplicationPause，BattleView 禁止拖珠期间误触技能抢占 _busy；
    /// 3) 技能 Cut-in 资产与制作等级一致性守卫：3 张 AAA 手绘资产物理存在且非占位小图，彻底移除程序黄竖棍 SlashBlade 与局促黑方框 CutinDim，UR 与非 UR 全部具备破框立绘与手绘底带。
    /// </summary>
    public sealed class DragReleaseAndCinemaCutinTests
    {
        private static string ResolveUnityAssetsDir()
        {
            string[] roots = { Environment.CurrentDirectory, AppContext.BaseDirectory };
            foreach (string start in roots)
            {
                if (string.IsNullOrEmpty(start)) continue;
                var dir = new DirectoryInfo(start);
                for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
                {
                    string c1 = Path.Combine(dir.FullName, "unity", "Assets");
                    if (Directory.Exists(c1)) return c1;
                    string c2 = Path.Combine(dir.FullName, "Assets");
                    if (Directory.Exists(c2)) return c2;
                }
            }
            Assert.IsTrue(false, "无法定位 unity/Assets 目录");
            return string.Empty;
        }

#if UNITY_EDITOR
        [Test]
        public void BoardDragReleaseGuard_AllTouchAndMouseDropEdgeCases_ReleaseDeterministically()
        {
            // 1. 按下当帧绝不误判提前抬手
            Assert.IsFalse(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 0, mouseButton0Down: false,
                missingTouchFrames: 0, isSameDownFrame: true));

            // 2. 触屏正常按住拖拽中 → 严禁提前抬手
            Assert.IsFalse(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: true,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 1, mouseButton0Down: false,
                missingTouchFrames: 0, isSameDownFrame: false));

            // 3. 触屏主指触发 TouchPhase.Ended / Canceled（即便 EventSystem 漏派 OnPointerUp）→ 立即收尾！
            Assert.IsTrue(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: true,
                trackedTouchEndedOrCanceled: true, totalTouchCount: 1, mouseButton0Down: false,
                missingTouchFrames: 0, isSameDownFrame: false));

            // 4. 微信真机快速滑出屏边导致主指消失且屏幕 0 触点 → 当帧立即收尾，彻底消灭「放下没结束要再点一下」！
            Assert.IsTrue(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 0, mouseButton0Down: false,
                missingTouchFrames: 1, isSameDownFrame: false));

            // 5. 主指已抬起但另一只手掌边缘仍搭在屏边（totalTouchCount=1）→ 连续 2 帧失踪即强制收尾！
            Assert.IsFalse(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 1, mouseButton0Down: false,
                missingTouchFrames: 1, isSameDownFrame: false));
            Assert.IsTrue(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: true, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 1, mouseButton0Down: false,
                missingTouchFrames: 2, isSameDownFrame: false));

            // 6. PC/模拟器鼠标在窗外松开 → 立即收尾
            Assert.IsTrue(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: false, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 0, mouseButton0Down: false,
                missingTouchFrames: 0, isSameDownFrame: false));
            Assert.IsFalse(BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog(
                pointerActive: true, startedViaTouch: false, trackedTouchFound: false,
                trackedTouchEndedOrCanceled: false, totalTouchCount: 0, mouseButton0Down: true,
                missingTouchFrames: 0, isSameDownFrame: false));
        }
#endif

        [Test]
        public void BoardPointerSurfaceAndBattleView_EnforceAntiHangWatchdogAndDragSkillExclusion()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string boardSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "Battle", "BattleBoardView.cs"));
            string battleSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "BattleView.cs"));

            Assert.IsTrue(boardSrc.Contains("IBeginDragHandler"), "BoardPointerSurface 必须实现 IBeginDragHandler");
            Assert.IsTrue(boardSrc.Contains("_activePointerId"), "BoardPointerSurface 必须按 pointerId 锁定主指防双指抢珠");
            Assert.IsTrue(boardSrc.Contains("BoardDragReleaseGuard.ShouldForceReleaseOnWatchdog"),
                "BoardPointerSurface.Update 必须挂载硬件抬手看门狗根治 OnPointerUp 丢失");
            Assert.IsTrue(boardSrc.Contains("OnApplicationPause"), "BoardPointerSurface 必须监听切后台 OnApplicationPause 强制抬手");
            Assert.IsTrue(boardSrc.Contains("ResetPointerState()"), "EndDrag/CancelDrag 必须重置指针状态防状态漂移");

            int castIdx = battleSrc.IndexOf("private IEnumerator CastSkillRoutine(int petIndex)", StringComparison.Ordinal);
            Assert.Greater(castIdx, 0);
            string castHeader = battleSrc.Substring(castIdx, Math.Min(260, battleSrc.Length - castIdx));
            Assert.IsTrue(castHeader.Contains("_boardView.Dragging"),
                "CastSkillRoutine 必须拦截拖珠过程中的误触施法，防止抢占 _busy 导致松手不结算！");
        }

        [Test]
        public void CinemaSkillCutin_AssetsExistAndNoProceduralStripesOrDividerRemain()
        {
            string assetsDir = ResolveUnityAssetsDir();
            string battleUiDir = Path.Combine(assetsDir, "Resources", "Art", "subpackages", "pkg-battle", "images", "ui", "battle");

            string[] requiredAssets =
            {
                "ur_cutin_diagonal_rift.png",
                "fx_cutin_speedlines_diag.png",
                "ur_cutin_vermilion_seal.png",
                "fx_cutin_slash_flash.png",
            };
            for (int i = 0; i < requiredAssets.Length; i++)
            {
                string full = Path.Combine(battleUiDir, requiredAssets[i]);
                Assert.IsTrue(File.Exists(full), $"缺少电影级技能奥义手绘贴图: {requiredAssets[i]}");
                Assert.Greater(new FileInfo(full).Length, 20000, $"贴图体积异常偏小，疑似占位图: {requiredAssets[i]}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺少 Unity .meta 文件: {requiredAssets[i]}.meta");
            }

            string fxSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "Battle", "BattleFxController.cs"));
            string battleSrc = File.ReadAllText(Path.Combine(assetsDir, "Scripts", "UI", "BattleView.cs"));
            Assert.IsTrue(fxSrc.Contains("ur_cutin_diagonal_rift.png"), "UR 奥义须使用斜切星空金雷空间裂隙 ur_cutin_diagonal_rift.png（彻底废除水平横幅条）");
            Assert.IsTrue(fxSrc.Contains("fx_cutin_speedlines_diag.png"), "UR 奥义须接入动漫疾速流光线 fx_cutin_speedlines_diag.png");
            Assert.IsTrue(fxSrc.Contains("ur_cutin_vermilion_seal.png"), "UR 奥义须接入精雕朱红篆印 ur_cutin_vermilion_seal.png");
            Assert.IsTrue(fxSrc.Contains("fx_cutin_slash_flash.png"), "技能奥义须接入破空白金剑光 fx_cutin_slash_flash.png");
            Assert.IsTrue(fxSrc.Contains("GhostPortrait"), "UR 奥义须具备 520px 巨型属性视差剪影残影 GhostPortrait");
            Assert.IsTrue(fxSrc.Contains("PlayInPlaceSkillCallout"), "非 UR 常规技须走零横幅原位无框战术飞印 PlayInPlaceSkillCallout");
            Assert.IsTrue(battleSrc.Contains("PlaySkillCastPop"), "施法瞬间须联动宠物槽位原地跃起爆发 PlaySkillCastPop");
            Assert.IsTrue(battleSrc.Contains("_urCinemaPlayedThisBattle"), "UR 大招须具备同局次放疾风压缩防疲劳机制");
            Assert.IsFalse(fxSrc.Contains("\"SlashBlade\""), "已淘汰的 5px 程序黄竖棍 SlashBlade 不应残留");
            Assert.IsFalse(fxSrc.Contains("\"CutinDim\""), "已淘汰的局促黑方框 CutinDim 不应残留");
        }
    }
}
