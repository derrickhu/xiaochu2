using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Studio.TestHarness
{
    /// <summary>归一化矩形（左上原点，0..1 对应屏幕宽/高，天然免疫 macOS Retina 1x/2x 差异）。</summary>
    [Serializable]
    public struct NormalizedRect
    {
        public float x;
        public float y;
        public float w;
        public float h;

        public static NormalizedRect FromScreenRect(Rect screenRect, float screenW, float screenH)
        {
            float sw = Mathf.Max(1f, screenW);
            float sh = Mathf.Max(1f, screenH);
            float nx = screenRect.xMin / sw;
            float ny = 1f - (screenRect.yMax / sh);
            float nw = screenRect.width / sw;
            float nh = screenRect.height / sh;
            return new NormalizedRect { x = nx, y = ny, w = nw, h = nh };
        }
    }

    [Serializable]
    public sealed class AuditIssue
    {
        public string id;
        public string severity;   // P0 | P1 | P2
        public string code;       // L1 Mechanical (17) + L2 Aesthetic/Occlusion/Pixel (12) + L3 Vitality/Experience (3)
        public string category;   // mechanical | aesthetic | experience
        public string screenId;
        public string message;
        public string nodePath;
        public string otherNodePath;
        public string detail;
        public NormalizedRect box;
        public bool hasOtherBox;
        public NormalizedRect otherBox;
    }

    [Serializable]
    public sealed class ConsoleLogEntry
    {
        public string screenId;
        public string logType;
        public string condition;
        public string stackTrace;
    }

    [Serializable]
    public sealed class RenderedTextSample
    {
        public string fontName;
        public string plainText;
        public string nodePath;
        public NormalizedRect box;
        public NormalizedRect renderedBox;
        public int fontSize;
        public float designFontSize;
        public bool hasRichColor;
        public string colorHex;
        public float colorR;
        public float colorG;
        public float colorB;
        public float colorA;
        public bool hasOutlineOrShadow;
        public bool hasOutline;
        public float outlineR;
        public float outlineG;
        public float outlineB;
        public float outlineA;
        public float outlineThickness;
        public bool inButtonOrCard;
    }

    [Serializable]
    public sealed class ScreenAuditResult
    {
        public string screenId;
        public string label;
        public string screenshotFile;
        public string activeScopePath;
        public int screenWidth;
        public int screenHeight;
        public int captureWidth;
        public int captureHeight;
        public float phoneRectNormX;
        public float phoneRectNormY;
        public float phoneRectNormW;
        public float phoneRectNormH;
        public bool hasCapsuleSim;
        public NormalizedRect capsuleBox;
        public bool hasBottomSafeSim;
        public NormalizedRect bottomSafeBox;
        public int inspectedTexts;
        public int inspectedButtons;
        public int inspectedImages;
        public int p0Count;
        public int p1Count;
        public int p2Count;
        public float avgFrameMs;
        public float maxFrameMs;
        public long managedMemoryKb;

        // v2.1 审美与动态生命力遥测字段
        public bool isGameplayStage;
        public bool isFtueStart;
        public bool motionVitalityChecked;
        public float motionDeltaScore;
        public NormalizedRect stageViewportBox;
        public int activeRedDotCount;
        public int distinctFontSizes;
        public int buttonsWithoutFeedback;

        public List<AuditIssue> issues = new List<AuditIssue>();
        public List<RenderedTextSample> renderedTexts = new List<RenderedTextSample>();
        public List<RigAttachmentSample> rigChecks = new List<RigAttachmentSample>();
    }

    /// <summary>v2.2 角色纸娃娃部位贴合度与一致性采样子结构（供 Python 紧致 Alpha 像素精确校验）。</summary>
    [Serializable]
    public sealed class RigAttachmentSample
    {
        public string name;
        public string attachmentKind;       // headband | hat | helmet_full | armor | weapon
        public string hostSpriteName;
        public string partSpriteName;
        public bool hostEnabled;
        public bool partEnabled;
        public NormalizedRect hostBox;
        public NormalizedRect partBox;
        public float hostScaleX;
        public float hostScaleY;
        public float partScaleX;
        public float partScaleY;
        public float partLocalPosX;
        public float partLocalPosY;
        public float partLocalRotZ;
        public float hostPivotX;
        public float hostPivotY;
        public float partPivotX;
        public float partPivotY;
        public float hostPixelsPerUnit;
        public float partPixelsPerUnit;
        public float maxHorizCenterOffsetRatio;
        public float maxFrontOverhangRatio;
        public bool checkNoHairClip;
        public bool checkNoWhiteArtifact;
    }

    /// <summary>v2.2 运行时角色纸娃娃部位校验声明（由具体游戏 AuditDriver 提供）。</summary>
    public sealed class RigAttachmentSpec
    {
        public string Name;
        public string AttachmentKind = "hat"; // headband | hat | helmet_full | armor | weapon
        public SpriteRenderer HostRenderer;
        public SpriteRenderer PartRenderer;
        public Camera WorldCamera;
        public float MaxHorizCenterOffsetRatio = 0.24f;
        public float MaxFrontOverhangRatio = 0.16f;
        public bool CheckNoHairClip;
        public bool CheckNoWhiteArtifact = true;
    }

    [Serializable]
    public sealed class ArtStyleProfile
    {
        public string styleName = "default";
        public string description = "";
        /// <summary>纯白刺眼 UI 占比上限（水墨/羊皮纸风建议 <= 0.14，明亮国风建议 <= 0.22）。</summary>
        public float maxPureWhiteRatio = 0.22f;
        /// <summary>霓虹高饱和过曝像素占比上限（水墨/写实风建议 <= 0.08）。</summary>
        public float maxNeonGlareRatio = 0.12f;
        /// <summary>战斗舞台最低明暗对比跨度（P95 - P05 归一化亮度，低于此值视为发灰/雾糊）。</summary>
        public float minStageLuminanceSpan = 0.35f;
        /// <summary>前景战斗带与背景天空带的最低饱和度/亮度层次差。</summary>
        public float minStageFigureGroundSep = 0.05f;
        /// <summary>是否启用实像素文本对比度门禁。</summary>
        public bool enforceTextContrast = true;
        /// <summary>无描边常规正文最低 WCAG 对比度（默认 3.2，兼容明亮卡片与水墨纸卷双画风）。</summary>
        public float minBareTextContrast = 3.2f;
        /// <summary>无描边大号标题最低 WCAG 对比度（>=24px）。</summary>
        public float minLargeTextContrast = 2.65f;
    }

    [Serializable]
    public sealed class AuditReport
    {
        public string harnessVersion = "2.3.0";
        public string projectName;
        public string profileName;
        public string timestampUtc;
        public int screenWidth;
        public int screenHeight;
        public float designWidth;
        public float designHeight;
        public bool simulateWeChatCapsule;
        public ArtStyleProfile artStyle = new ArtStyleProfile();
        public int totalScreens;
        public int totalP0;
        public int totalP1;
        public int totalP2;
        public int consoleErrorCount;
        public List<ScreenAuditResult> screens = new List<ScreenAuditResult>();
        public List<ConsoleLogEntry> consoleErrors = new List<ConsoleLogEntry>();
    }

    /// <summary>单次体检的通用参数（跨项目可配置，默认对齐 9:16 / 9:19.5 竖屏小游戏规范 + v2.1 四层审美与体验门禁）。</summary>
    public sealed class UiAuditConfig
    {
        public RectTransform PhoneRoot;
        public float DesignWidth = 1080f;
        public float DesignHeight = 1920f;
        public bool SimulateWeChatCapsule;
        /// <summary>微信右上角胶囊模拟区域（屏幕坐标系，原点左下；未设则按 iPhone 14/15 Pro 标准推算）。</summary>
        public Rect? CapsuleScreenRectOverride;
        /// <summary>底部 Home Indicator 安全区高度占比（全面屏默认 2.6%）。</summary>
        public float BottomSafeHeightRatio = 0.026f;
        public float MinTouchTargetDesignPx = 56f;
        /// <summary>v2.3 主导航/返回/退出按钮内嵌等比图标的最低可见尺寸（1080 宽设计像素，防止高瘦挂穗图塞进小方格缩成 26px）。</summary>
        public float MinPrimaryButtonVisualDesignPx = 46f;
        /// <summary>v2.3 战斗主血条外框与内槽最低可读厚度（1080 宽设计像素，拦截过窄细线血条与文字贴边）。</summary>
        public float MinCombatHpBarOuterHeightDesignPx = 52f;
        public float MinCombatHpBarTrackHeightDesignPx = 36f;
        public float MaxAspectDistortion = 1.26f;
        public float BoundsTolerancePx = 3.5f;
        public float OverlapMinRatio = 0.10f;
        public float OverlapMinPx = 5f;
        public bool EnforceNoDebugUi = true;

        // v2.1 审美与体验门禁阈值（以 1080 宽为基准，内部自动按 DesignWidth/1080 缩放）
        public bool AuditAesthetics = true;
        public bool IsGameplayStage;
        public bool IsFtueStart;
        public bool IsLoadingScreen;
        public float MinReadableFontDesignPx = 15f;
        public float MinInnerTextPaddingDesignPx = 2.5f;
        public int MaxFtueRedDots = 2;
        public int MaxDistinctFontSizesPerScreen = 10;
    }

    /// <summary>单个待巡检页面/弹窗场景描述。</summary>
    public sealed class AuditScenario
    {
        public string Id;
        public string Label;
        public Func<IEnumerator> EnterRoutine;
        public Func<IEnumerator> ExitRoutine;
        public int SettleFrames = 8;
        public float ExtraWaitSec = 0.20f;

        // v2.1 体验与审美场景标签
        public bool IsGameplayStage;
        public bool IsFtueStart;
        public bool IsLoadingScreen;
        public bool CheckMotionVitality;
        public float MotionSampleDelaySec = 0.35f;
        /// <summary>归一化舞台区域（默认上半屏战斗区域），用于帧间动画活力与前背景层次检测。</summary>
        public NormalizedRect StageViewportBox = new NormalizedRect { x = 0.04f, y = 0.15f, w = 0.92f, h = 0.40f };

        // v2.2 角色骨骼部位贴合检测 + L3 交互/引导契约断言
        public Func<List<RigAttachmentSpec>> ResolveRigChecks;
        public Func<List<AuditIssue>> VerifyFlowContract;
    }

    /// <summary>各具体游戏工程只需实现这一个薄接口，即可接入全套跨项目体检能力（100% 兼容 v1.0 驱动）。</summary>
    public interface IGameAuditDriver
    {
        string ProjectName { get; }
        IEnumerator WaitUntilGameReady();
        RectTransform ResolvePhoneRoot();
        void ConfigureResolutionProfile(string profileName, bool simulateCapsule, float simulatedCapsuleBottomPx);
        IReadOnlyList<AuditScenario> BuildScenarios();
    }

    /// <summary>可选 v2.1 审美与设计尺寸扩展接口（声明项目设计稿尺寸与 Art Bible 风格基线）。</summary>
    public interface IAestheticAuditDriver : IGameAuditDriver
    {
        float DesignWidth { get; }
        float DesignHeight { get; }
        ArtStyleProfile GetArtStyleProfile();
    }
}
