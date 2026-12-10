using System;
using System.IO;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// 抖音及全渠道激励视频广告防失效回归门禁：
    /// 1. 严防 UI 业务层误将 skinId / placementId（如 skin_pet_001_charge、shop_daily_bundle、offer_milestone_vault）
    ///    当作真实 adUnitId 透传给抖音/微信 SDK；
    /// 2. 校验 PlatformService.SanitizeRewardedAdUnitId 对全部渠道（抖音/微信/TapTap/快手）的兜底净化逻辑；
    /// 3. 校验 balance.json 各渠道真实广告位配置与 PetTowerHostBridge.jslib 抖音冷启 show->onError->load->show 防提前熔断保护；
    /// 4. 校验错误码（1004 无填充 / 120002 日上限 / 超时 / 中途关闭）的玩家友好提示映射。
    /// </summary>
    public sealed class DouyinAndMultiChannelAdTests
    {
        private static string FindRepoRoot()
        {
            string dir = Environment.CurrentDirectory;
            for (int i = 0; i < 6 && !string.IsNullOrEmpty(dir); i++)
            {
                if (File.Exists(Path.Combine(dir, "package.json"))
                    && Directory.Exists(Path.Combine(dir, "unity", "Assets", "Scripts")))
                {
                    return dir;
                }
                dir = Directory.GetParent(dir)?.FullName;
            }
            return Environment.CurrentDirectory;
        }

        [Test]
        public void SanitizeRewardedAdUnitId_ReplacesFakeBusinessAndSkinIds_AcrossAllChannels()
        {
            const string dyUnit = "36c73jd3mll124aei6";
            const string wxUnit = "adunit-6e618cadef132ef4";
            const string ksUnit = "2300062133_01";
            const string tapUnit = "1062120";

            // 历史实机踩坑点：皮肤 ID / 商城礼包 / 弹窗活动 ID 误传为 adUnitId，必须全部净化回真实广告位！
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("skin_unlock", "skin_pet_001_charge", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("shop_daily_bundle", "shop_daily_bundle", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("offer_milestone_vault", "offer_milestone_vault", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("offer_newbie_skin", "offer_newbie_skin", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("offer_stuck_counter", "offer_stuck_counter", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", "", dyUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", null, dyUnit));

            // 微信、快手、TapTap 真实广告位原样保留，误传业务 ID 同样自动修复
            Assert.AreEqual(wxUnit, PlatformService.SanitizeRewardedAdUnitId("skin_unlock", "skin_pet_001_charge", wxUnit));
            Assert.AreEqual(wxUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", wxUnit, wxUnit));
            Assert.AreEqual(ksUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", ksUnit, ksUnit));
            Assert.AreEqual(tapUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", tapUnit, tapUnit));
            Assert.AreEqual(dyUnit, PlatformService.SanitizeRewardedAdUnitId("victory_double", dyUnit, dyUnit));
        }

        [Test]
        public void AllUiScripts_MustUseShowPlacementRewardedAdAsync_NeverRawShowRewardedAdAsync()
        {
            string root = FindRepoRoot();
            string uiDir = Path.Combine(root, "unity", "Assets", "Scripts", "UI");
            var csFiles = Directory.GetFiles(uiDir, "*.cs", SearchOption.AllDirectories);
            Assert.Greater(csFiles.Length, 10, "应扫描到完整 UI 脚本目录");

            var rawCallRegex = new Regex(@"\bPlatformService\.ShowRewardedAdAsync\s*\(", RegexOptions.Compiled);
            foreach (string file in csFiles)
            {
                string src = File.ReadAllText(file);
                Assert.IsFalse(rawCallRegex.IsMatch(src),
                    $"UI 脚本 {Path.GetFileName(file)} 严禁直接调用 PlatformService.ShowRewardedAdAsync(placement, adUnit) 避免误传业务 ID，必须统一走 ShowPlacementRewardedAdAsync！");
            }
        }

        [Test]
        public void BalanceJson_And_DouyinJslib_MeetAdReliabilityContracts()
        {
            string root = FindRepoRoot();
            var bal = JObject.Parse(File.ReadAllText(Path.Combine(root, "unity/Assets/Resources/Data/balance.json")));
            var adUnits = bal["cloud"]?["adUnits"];
            Assert.IsNotNull(adUnits, "balance.json 缺少 cloud.adUnits 配置");

            string dyRewarded = (string)adUnits["douyin"]?["rewarded"];
            string wxRewarded = (string)adUnits["wechat"]?["rewarded"];
            Assert.IsFalse(string.IsNullOrWhiteSpace(dyRewarded), "抖音激励视频广告位不得为空");
            Assert.IsFalse(dyRewarded.StartsWith("adunit-", StringComparison.OrdinalIgnoreCase), "抖音广告位不得混用微信 adunit- 前缀");
            Assert.IsFalse(string.IsNullOrWhiteSpace(wxRewarded), "微信激励视频广告位不得为空");

            string jslib = File.ReadAllText(Path.Combine(root, "unity/Assets/Plugins/WebGL/PetTowerHostBridge.jslib"));
            Assert.IsTrue(jslib.Contains("if (!st.retrying && !st.didShow && st.finish)"),
                "PetTowerHostBridge.jslib 的 ad.onError 必须在 retrying 阶段禁止提前熔断，避免杀死 load()->show() 重试链！");
            Assert.IsTrue(jslib.Contains("(h.tag === 'dy') ? !!(res && res.isEnded)"),
                "抖音激励视频 onClose 必须严格判定 res && res.isEnded，空回调不得误发奖！");
            Assert.IsFalse(jslib.Contains("multiton:"),
                "抖音 createRewardedVideoAd 严禁传 multiton 参数！");
        }

        [Test]
        public void FormatAdFailureToast_MapsDouyinErrorCodesToFriendlyCopy()
        {
            Assert.IsTrue(PlatformService.FormatAdFailureToast(1004, "no ad").Contains("暂无合适广告"));
            Assert.IsTrue(PlatformService.FormatAdFailureToast(120002, "daily limit").Contains("上限"));
            Assert.IsTrue(PlatformService.FormatAdFailureToast(-3, "show_timeout").Contains("超时"));
            Assert.IsTrue(PlatformService.FormatAdFailureToast(-2, "closed_early").Contains("未完整观看"));
            Assert.IsTrue(PlatformService.FormatAdFailureToast(0, "").Contains("未完整观看"));
        }
    }
}
