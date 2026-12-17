using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using PetTower.Core;

namespace PetTower.Tests
{
    /// <summary>
    /// T0 终极声画品质跃迁回归守卫：
    /// 1. 验证全部 23 条顶级配音（1 引路灵狐 + 全 10 只 UR 独立双层声优演艺 vo_pet_* + 12 大纯正灵兽原声 cry_pet_*）物理存在且体积合法；
    /// 2. 验证 balance.json 全图鉴 100 只灵宠在 7 大上下文下均解析到有效已落盘音频，且每一只 UR 灵宠均拥有唯一不重复的专属 vo_pet_* 配音；
    /// 3. 验证 10 张 T0 9-Slice 青绿雕花 UI 套件 + 2 张棋盘特效（青墨灵雾 / 古金锁链）物理存在且在 ArtImporter 注册了防归零切边。
    /// </summary>
    public sealed class T0AudioAndCraftTests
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
        public void All23PetVoiceAndBeastCryFiles_ExistOnDisk_AndNonTrivialSize()
        {
            string root = FindRepoRoot();
            string audioDir = Path.Combine(root, "unity/Assets/Resources/Art/subpackages/pkg-audio/audio");
            Assert.IsTrue(PetVoiceCatalog.AllVoiceAndCryClips.Length == 23, "应登记全部 23 条 T0 配音与灵兽原声（1 小灵 + 10 UR + 12 兽鸣）");

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < PetVoiceCatalog.AllVoiceAndCryClips.Length; i++)
            {
                string clip = PetVoiceCatalog.AllVoiceAndCryClips[i];
                Assert.IsTrue(seen.Add(clip), $"配音清单存在重复项: {clip}");
                string mp3 = Path.Combine(audioDir, clip + ".mp3");
                Assert.IsTrue(File.Exists(mp3), $"缺失 T0 音频文件: {mp3}");
                Assert.IsTrue(File.Exists(mp3 + ".meta"), $"缺失 T0 音频 .meta 文件: {mp3}.meta");
                long bytes = new FileInfo(mp3).Length;
                Assert.IsTrue(bytes >= 4096, $"T0 音频文件过小疑似空文件: {clip}.mp3 ({bytes} bytes)");
            }
        }

        [Test]
        public void EveryUrPetInBalance_HasUniqueSignatureVoiceLine_AcrossShowcaseAndBattle()
        {
            string root = FindRepoRoot();
            string audioDir = Path.Combine(root, "unity/Assets/Resources/Art/subpackages/pkg-audio/audio");
            var bal = JObject.Parse(File.ReadAllText(Path.Combine(root, "unity/Assets/Resources/Data/balance.json")));
            var pets = (JArray)bal["pets"];

            var urContexts = new[]
            {
                PetVoiceContext.GachaReveal,
                PetVoiceContext.BattleUltimate,
                PetVoiceContext.BattleSkill,
                PetVoiceContext.DetailInspect,
                PetVoiceContext.HomeTap,
            };

            int urCount = 0;
            var urClips = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < pets.Count; i++)
            {
                var p = (JObject)pets[i];
                int rarity = p["rarity"]?.Value<int>() ?? 0;
                if (rarity < 4) continue;
                urCount++;

                string id = p["id"]?.ToString();
                string name = p["name"]?.ToString();
                string el = p["element"]?.ToString();

                string primaryClip = PetVoiceCatalog.ResolveClip(id, name, el, PetVoiceContext.GachaReveal, out float pitch, out bool isVo);
                Assert.IsTrue(isVo, $"UR 灵宠 {id}({name}) 缺失专属语音，不得退化为兽鸣！");
                Assert.IsTrue(primaryClip != null && primaryClip.StartsWith("vo_pet_", StringComparison.Ordinal),
                    $"UR 灵宠 {id}({name}) 应使用 vo_pet_* 专属配音，实际为: {primaryClip}");
                Assert.IsTrue(urClips.Add(primaryClip),
                    $"UR 灵宠 {id}({name}) 复用了其他 UR 的配音 {primaryClip}，每只 UR 必须拥有独立语音！");
                Assert.IsTrue(pitch >= 0.99f && pitch <= 1.01f, $"UR 专属语音音高应恒为 1.0: {id} -> {pitch}");

                string mp3 = Path.Combine(audioDir, primaryClip + ".mp3");
                Assert.IsTrue(File.Exists(mp3), $"UR 专属配音未落盘: {mp3}");
                Assert.IsTrue(new FileInfo(mp3).Length >= 15000, $"UR 专属配音文件体积异常偏小: {primaryClip}.mp3");

                for (int c = 0; c < urContexts.Length; c++)
                {
                    string ctxClip = PetVoiceCatalog.ResolveClip(id, name, el, urContexts[c], out _, out bool ctxIsVo);
                    Assert.IsTrue(ctxIsVo, $"UR 灵宠 {id}({name}) 在 {urContexts[c]} 场景下未触发专属语音");
                    Assert.AreEqual(primaryClip, ctxClip, $"UR 灵宠 {id}({name}) 在 {urContexts[c]} 场景配音不一致");
                }
            }

            Assert.GreaterOrEqual(urCount, 10, "balance.json 应至少包含 10 只 UR 灵宠");
            Assert.AreEqual(urCount, urClips.Count, "所有 UR 灵宠必须 100% 一对一拥有不重复的专属语音");
        }

        [Test]
        public void PetVoiceCatalog_ResolvesValidOnDiskClip_ForAll100BalancePetsAndMascot()
        {
            string root = FindRepoRoot();
            string audioDir = Path.Combine(root, "unity/Assets/Resources/Art/subpackages/pkg-audio/audio");
            var bal = JObject.Parse(File.ReadAllText(Path.Combine(root, "unity/Assets/Resources/Data/balance.json")));
            var pets = (JArray)bal["pets"];
            Assert.IsTrue(pets != null && pets.Count >= 100, "balance.json 应含 100 只灵宠");

            // 1. 小灵迎宾引导必走双层精修配音
            string mascotClip = PetVoiceCatalog.ResolveClip("mascot", "小灵", "wood", PetVoiceContext.MascotGuide, out float mPitch, out bool mIsVo);
            Assert.AreEqual(PetVoiceCatalog.MascotWelcomeClip, mascotClip);
            Assert.IsTrue(mIsVo, "小灵欢迎应为双层声优配音");
            Assert.IsTrue(mPitch >= 0.95f && mPitch <= 1.05f);

            // 2. 锋芒剑姬 UR 大招走专属演艺配音，裂甲铁犀走纯正兽吼绝不强塞人话
            string jjClip = PetVoiceCatalog.ResolveClip("pet_002", "锋芒剑姬", "metal", PetVoiceContext.BattleUltimate, out _, out bool jjIsVo);
            Assert.AreEqual("vo_pet_jianji", jjClip);
            Assert.IsTrue(jjIsVo, "锋芒剑姬 UR 大招应走专属配音");

            string rhinoClip = PetVoiceCatalog.ResolveClip("pet_001", "裂甲铁犀", "metal", PetVoiceContext.BattleSkill, out _, out bool rhinoIsVo);
            Assert.AreEqual("cry_pet_rhino", rhinoClip);
            Assert.IsFalse(rhinoIsVo, "裂甲铁犀应走纯正铁犀灵兽原声而非播音腔人话");

            // 3. 全 100 宠 × 全场景全量解析守卫
            var contexts = (PetVoiceContext[])Enum.GetValues(typeof(PetVoiceContext));
            for (int i = 0; i < pets.Count; i++)
            {
                var p = (JObject)pets[i];
                string id = p["id"]?.ToString();
                string name = p["name"]?.ToString();
                string el = p["element"]?.ToString();
                for (int c = 0; c < contexts.Length; c++)
                {
                    string clip = PetVoiceCatalog.ResolveClip(id, name, el, contexts[c], out float pitch, out _);
                    Assert.IsFalse(string.IsNullOrEmpty(clip), $"灵宠 {id}({name}) 在 {contexts[c]} 下解析为空");
                    Assert.IsTrue(pitch >= 0.92f && pitch <= 1.08f, $"灵宠 {id} 音高越界: {pitch}");
                    Assert.IsTrue(File.Exists(Path.Combine(audioDir, clip + ".mp3")), $"灵宠 {id} 解析音频不存在: {clip}.mp3");
                }
            }
        }

        [Test]
        public void All12T0ArtSprites_ExistWithMeta_AndRegisteredInArtImporter()
        {
            string root = FindRepoRoot();
            string artRoot = Path.Combine(root, "unity/Assets/Resources/Art");
            string[] uiSprites =
            {
                "images/ui/t0/t0_card_frame_ur.png",
                "images/ui/t0/t0_card_frame_ssr.png",
                "images/ui/t0/t0_card_frame_sr.png",
                "images/ui/t0/t0_card_frame_r.png",
                "images/ui/t0/t0_scroll_jade_frame.png",
                "images/ui/t0/t0_tablet_ivory_9s.png",
                "images/ui/t0/t0_inlay_jade_9s.png",
                "images/ui/t0/t0_roster_tray_9s.png",
                "images/ui/t0/t0_btn_gold_sculpted.png",
                "images/ui/t0/t0_btn_jade_sculpted.png",
                "images/ui/t0/t0_hero_name_plaque.png",
                "images/ui/t0/t0_mini_btn_gold.png",
                "images/ui/t0/t0_mini_btn_jade.png",
                "images/ui/t0/t0_stat_bar_trough.png",
                "images/ui/t0/t0_stat_bar_hp.png",
                "images/ui/t0/t0_stat_bar_atk.png",
                "images/ui/t0/t0_stat_bar_rcv.png",
                "images/ui/t0/t0_guide_dialogue_9s.png",
                "images/ui/t0/t0_guide_spotlight_frame.png",
            };
            string[] fxSprites =
            {
                "images/fx/t0_board_ink_mist.png",
                "images/fx/t0_board_chain_lock.png",
                "images/ui/t0/t0_header_plaque_jade.png",
                "images/ui/t0/t0_btn_back_jade.png",
                "images/ui/t0/t0_rarity_crest_ur.png",
                "images/ui/t0/t0_rarity_crest_ssr.png",
                "images/ui/t0/t0_rarity_crest_sr.png",
                "images/ui/t0/t0_rarity_crest_r.png",
                "images/ui/t0/t0_role_icon_dps.png",
                "images/ui/t0/t0_role_icon_tank.png",
                "images/ui/t0/t0_role_icon_healer.png",
                "images/ui/t0/t0_role_icon_support.png",
                "images/ui/t0/t0_guide_hand.png",
                "images/ui/t0/t0_guide_spotlight_ring.png",
                "images/ui/t0/t0_skin_ring_active.png",
                "images/ui/t0/t0_skin_ring_idle.png",
                "images/ui/t0/t0_skin_slot_2d_future.png",
                "images/ui/t0/t0_skin_slot_3d_future.png",
            };

            string importerSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/Editor/ArtImporter.cs"));
            for (int i = 0; i < uiSprites.Length; i++)
            {
                string full = Path.Combine(artRoot, uiSprites[i]);
                Assert.IsTrue(File.Exists(full), $"缺失 T0 UI 贴图: {full}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺失 T0 UI 贴图 .meta: {full}.meta");
                string fname = Path.GetFileName(uiSprites[i]);
                Assert.IsTrue(importerSrc.Contains(fname), $"ArtImporter.cs 未注册 9-slice 切边守护: {fname}");
            }
            for (int i = 0; i < fxSprites.Length; i++)
            {
                string full = Path.Combine(artRoot, fxSprites[i]);
                Assert.IsTrue(File.Exists(full), $"缺失 T0 棋盘特效贴图: {full}");
                Assert.IsTrue(File.Exists(full + ".meta"), $"缺失 T0 棋盘特效贴图 .meta: {full}.meta");
            }
        }

        [Test]
        public void All4Tier0BgmTracks_ExistWithMeta_WiredInGachaAndCdnUpload()
        {
            string root = FindRepoRoot();
            string bgmDir = Path.Combine(root, "unity/Assets/ArtCdn/subpackages/pkg-audio/bgm");
            string[] expectedFiles = { "bgm.mp3", "battle_bgm.mp3", "boss_bgm.mp3", "gacha_bgm.mp3" };

            for (int i = 0; i < expectedFiles.Length; i++)
            {
                string mp3 = Path.Combine(bgmDir, expectedFiles[i]);
                Assert.IsTrue(File.Exists(mp3), $"缺失 T0 BGM 文件: {mp3}");
                Assert.IsTrue(File.Exists(mp3 + ".meta"), $"缺失 T0 BGM .meta 文件: {mp3}.meta");
                long bytes = new FileInfo(mp3).Length;
                Assert.IsTrue(bytes >= 500_000, $"BGM 文件体积异常偏小疑似坏文件: {expectedFiles[i]} ({bytes} bytes)");
            }

            string gachaUrl = AssetLoadScheduler.BuildCdnUrl(
                "https://cdn.example.com", "petTower/assets_cdn", AudioManager.GachaBgmPath, "303", "401");
            Assert.AreEqual(
                "https://cdn.example.com/petTower/assets_cdn/subpackages/pkg-audio/bgm/gacha_bgm.mp3?v=401",
                gachaUrl,
                "BGM CDN URL 必须带独立 BgmCdnRev 版本号以穿透老端音频缓存");

            string petUrl = AssetLoadScheduler.BuildCdnUrl(
                "https://cdn.example.com", "petTower/assets_cdn", "subpackages/pkg-pet/images/pet/pet_001.png", "303", "401");
            Assert.IsTrue(petUrl.EndsWith("?v=303", StringComparison.Ordinal),
                "灵宠立绘 URL 必须继续沿用 PetArtCdnRev，不得因 BGM 升级被误击穿缓存");

            string bootSrc = File.ReadAllText(Path.Combine(root, "unity/Assets/Scripts/UI/GameBootstrap.cs"));
            Assert.IsTrue(bootSrc.Contains("AudioManager.PlayGachaBgm()"),
                "GameBootstrap.OpenGacha 必须切入天命灵坛专属抽卡曲 AudioManager.PlayGachaBgm()");

            string cdnScript = File.ReadAllText(Path.Combine(root, "scripts/upload-unity-cdn.mjs"));
            Assert.IsTrue(cdnScript.Contains("subpackages/pkg-audio/bgm") && cdnScript.Contains("bgm-manifest.json"),
                "upload-unity-cdn.mjs 必须增量同步全部 4 首流式 BGM 并做 HTTP 200 校验");
        }
    }
}
