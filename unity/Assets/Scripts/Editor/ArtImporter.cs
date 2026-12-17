using UnityEditor;
using UnityEngine;

namespace PetTower.Editor
{
    /// <summary>
    /// 资源导入规范（严格遵循「美术质量优先，包体后面走 CDN」+ 1:1 还原原版九宫格切边）：
    /// - 全部 2D UI / 角色 / 场景贴图按 Sprite Single 导入，关闭 MipMap，不降分辨率，Standalone/Editor 走 RGBA32 无损显示
    /// - WeixinMiniGame / WebGL 平台统一 ASTC 4x4、质量 100（绝不用 6x6 / 8x8 压糊画质）
    /// - 对牌匾 / 商店卡板 / 进度条外框自动写入与原版 NamePlaque.ts / ShopScene.ts 一致的 spriteBorder 九宫切边
    /// - 短 SFX 保持 DecompressOnLoad，长 BGM 用 Streaming
    /// </summary>
    public sealed class ArtImporter : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.StartsWith("Assets/Resources/Art/") && !path.StartsWith("Assets/ArtCdn/"))
                return;

            var imp = (TextureImporter)assetImporter;
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.mipmapEnabled = false;
            imp.npotScale = TextureImporterNPOTScale.None;
            imp.alphaIsTransparency = true;
            imp.filterMode = FilterMode.Bilinear;
            imp.wrapMode = path.EndsWith("/fx_noise_tile.png") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            imp.maxTextureSize = 2048;
            // Editor / 默认平台走无损 RGBA32，杜绝默认 DXT 压缩造成的色块与发糊
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.isReadable = path.EndsWith("/nodes_sheet.png")
                || path.EndsWith("/elite_nodes_sheet.png")
                || path.EndsWith("/rarity_sheet.png");

            // 1:1 九宫格切边（对齐 src/ui/NamePlaque.ts & src/scenes/ShopScene.ts & GachaResultView.ts）
            imp.spriteBorder = ResolveNineSliceBorder(path);

            ConfigureStandalone(imp);
            ConfigureMinigame(imp, "WeixinMiniGame");
            ConfigureMinigame(imp, "WebGL");
        }

        private static Vector4 ResolveNineSliceBorder(string path)
        {
            if (path.EndsWith("/images/ui/plaque/text_banner.png")) return new Vector4(100, 28, 100, 28);
            if (path.EndsWith("/images/ui/plaque/title.png")) return new Vector4(168, 22, 168, 22);
            if (path.EndsWith("/images/ui/plaque/modal_title.png")) return new Vector4(140, 34, 140, 34);
            if (path.EndsWith("/images/ui/plaque/scene_title.png")) return new Vector4(150, 28, 150, 28);
            if (path.EndsWith("/images/ui/shop/shop_buy_panel.png")) return new Vector4(40, 4, 40, 4);
            if (path.EndsWith("/images/ui/shop/shop_card_panel.png")) return new Vector4(48, 48, 48, 48);
            if (path.EndsWith("/images/ui/shop/shop_coin_pill.png")) return new Vector4(24, 0, 24, 0);
            if (path.EndsWith("/images/ui/shop/shop_tab_on.png")) return new Vector4(48, 48, 48, 48);
            if (path.EndsWith("/images/ui/shop/shop_tab_off.png")) return new Vector4(36, 48, 36, 48);
            if (path.EndsWith("/images/ui/frame/gacha_result_compare_panel.png")) return new Vector4(72, 72, 72, 72);
            if (path.EndsWith("/images/ui/button/plate_cream.png")) return new Vector4(48, 26, 48, 26);
            if (path.EndsWith("/images/ui/button/plate_gold.png")) return new Vector4(48, 26, 48, 26);
            if (path.EndsWith("/images/ui/button/plate_success.png")) return new Vector4(48, 26, 48, 26);
            if (path.EndsWith("/images/ui/bar/progress_frame.png")) return new Vector4(136, 0, 136, 0);
            if (path.EndsWith("/images/ui/battle/battle_hp_frame_enemy.png")) return new Vector4(114, 0, 114, 0);
            if (path.EndsWith("/images/ui/battle/battle_hp_frame_hero.png")) return new Vector4(136, 0, 136, 0);
            if (path.EndsWith("/images/ui/battle/battle_pet_panel.png")) return new Vector4(56, 56, 56, 56);
            if (path.EndsWith("/images/ui/battle/battle_stage_banner.png")) return new Vector4(104, 24, 104, 24);
            if (path.EndsWith("/images/ui/codex/codex_filter_rail.png")) return new Vector4(180, 32, 180, 32);
            if (path.EndsWith("/images/ui/chapter/chapter_reward_pill.png")) return new Vector4(24, 8, 24, 8);
            if (path.EndsWith("/images/ui/rank/rank_well.png")) return new Vector4(48, 48, 48, 48);
            if (path.EndsWith("/images/ui/rank/rank_row.png")) return new Vector4(44, 44, 44, 44);
            if (path.EndsWith("/images/ui/rank/rank_row_me.png")) return new Vector4(44, 44, 44, 44);
            if (path.EndsWith("/images/ui/rank/rank_badge_1.png")
                || path.EndsWith("/images/ui/rank/rank_badge_2.png")
                || path.EndsWith("/images/ui/rank/rank_badge_3.png")
                || path.EndsWith("/images/ui/rank/rank_badge_4.png")) return new Vector4(42, 16, 42, 16);
            if (path.EndsWith("/images/ui/shop/shop_frame_crimson.png")
                || path.EndsWith("/images/ui/shop/shop_frame_moon.png")
                || path.EndsWith("/images/ui/shop/shop_frame_jade.png")
                || path.EndsWith("/images/ui/shop/shop_frame_inkgold.png")) return new Vector4(52, 52, 52, 52);
            if (path.EndsWith("/images/ui/shop/shop_btn_gold.png")
                || path.EndsWith("/images/ui/shop/shop_btn_jade.png")
                || path.EndsWith("/images/ui/shop/shop_btn_ad.png")
                || path.EndsWith("/images/ui/shop/shop_btn_slate.png")) return new Vector4(44, 22, 44, 22);
            if (path.EndsWith("/images/ui/shop/shop_tag_hot.png")
                || path.EndsWith("/images/ui/shop/shop_tag_new.png")
                || path.EndsWith("/images/ui/shop/shop_tag_value.png")
                || path.EndsWith("/images/ui/shop/shop_tag_limit.png")) return new Vector4(24, 14, 24, 14);
            if (path.EndsWith("/images/ui/shop/battle_skin_frame_crimson.png")
                || path.EndsWith("/images/ui/shop/battle_skin_frame_moon.png")
                || path.EndsWith("/images/ui/shop/battle_skin_frame_jade.png")
                || path.EndsWith("/images/ui/shop/battle_skin_frame_inkgold.png")) return new Vector4(34, 34, 34, 34);
            if (path.EndsWith("/images/ui/modal/ui_modal_frame_jade.png")
                || path.EndsWith("/images/ui/modal/ui_modal_frame_victory.png")
                || path.EndsWith("/images/ui/modal/ui_modal_frame_elite.png")) return new Vector4(72, 72, 72, 72);
            if (path.EndsWith("/images/ui/modal/ui_modal_hdr_jade.png")
                || path.EndsWith("/images/ui/modal/ui_modal_hdr_elite.png")) return new Vector4(164, 34, 164, 34);
            if (path.EndsWith("/images/ui/modal/ui_modal_hdr_victory.png")) return new Vector4(184, 38, 184, 38);
            if (path.EndsWith("/images/ui/modal/ui_well_porcelain.png")
                || path.EndsWith("/images/ui/modal/ui_card_porcelain.png")
                || path.EndsWith("/images/ui/modal/ui_card_obsidian.png")
                || path.EndsWith("/images/ui/modal/ui_card_crimson.png")) return new Vector4(44, 44, 44, 44);
            if (path.EndsWith("/images/ui/modal/ui_loot_card.png")
                || path.EndsWith("/images/ui/modal/ui_loot_card_gold.png")) return new Vector4(36, 36, 36, 36);
            if (path.EndsWith("/images/ui/modal/ui_note_jade.png")) return new Vector4(36, 28, 36, 28);
            if (path.EndsWith("/images/ui/modal/ui_btn_crimson.png")
                || path.EndsWith("/images/ui/modal/ui_btn_obsidian.png")) return new Vector4(48, 26, 48, 26);
            // Tier-0 4x Supersampled Energy/Charge Bar & Unified Tooltip 9-Slice Kit
            if (path.EndsWith("/images/ui/tier0/bar_charge_frame.png")
                || path.EndsWith("/images/ui/tier0/bar_charge_frame_full.png")) return new Vector4(36, 14, 36, 14);
            if (path.EndsWith("/images/ui/tier0/bar_drag_frame.png")) return new Vector4(48, 16, 48, 16);
            if (path.EndsWith("/images/ui/tier0/bar_fill_crystal.png")) return new Vector4(28, 0, 28, 0);
            if (path.EndsWith("/images/ui/tier0/bar_fill_glass_overlay.png")) return new Vector4(16, 0, 16, 0);
            if (path.EndsWith("/images/ui/tier0/tooltip_frame_obsidian.png")
                || path.EndsWith("/images/ui/tier0/tooltip_frame_ivory.png")) return new Vector4(68, 68, 68, 68);
            if (path.EndsWith("/images/ui/tier0/tooltip_subcard_obsidian.png")
                || path.EndsWith("/images/ui/tier0/tooltip_subcard_ivory.png")) return new Vector4(32, 32, 32, 32);
            if (path.EndsWith("/images/ui/tier0/tooltip_toast_ribbon.png")) return new Vector4(72, 26, 72, 26);
            if (path.EndsWith("/images/ui/tier0/tooltip_header_glow.png")) return new Vector4(48, 0, 48, 0);
            // T0 青绿仙侠雕花卷轴、暖玉铭牌、玄翠内槽、4阶品质卡框与浮雕主按钮 9-Slice 切边
            if (path.EndsWith("/images/ui/t0/t0_card_frame_ur.png")) return new Vector4(87, 92, 87, 92);
            if (path.EndsWith("/images/ui/t0/t0_card_frame_ssr.png")
                || path.EndsWith("/images/ui/t0/t0_card_frame_sr.png")
                || path.EndsWith("/images/ui/t0/t0_card_frame_r.png")) return new Vector4(84, 92, 84, 92);
            if (path.EndsWith("/images/ui/t0/t0_scroll_jade_frame.png")) return new Vector4(73, 89, 73, 89);
            if (path.EndsWith("/images/ui/t0/t0_tablet_ivory_9s.png")) return new Vector4(76, 69, 76, 69);
            if (path.EndsWith("/images/ui/t0/t0_inlay_jade_9s.png")) return new Vector4(69, 63, 69, 63);
            if (path.EndsWith("/images/ui/t0/t0_roster_tray_9s.png")) return new Vector4(68, 62, 68, 62);
            if (path.EndsWith("/images/ui/t0/t0_btn_gold_sculpted.png")
                || path.EndsWith("/images/ui/t0/t0_btn_jade_sculpted.png")) return new Vector4(128, 43, 128, 43);
            if (path.EndsWith("/images/ui/t0/t0_hero_name_plaque.png")) return new Vector4(148, 28, 148, 28);
            if (path.EndsWith("/images/ui/t0/t0_mini_btn_gold.png")
                || path.EndsWith("/images/ui/t0/t0_mini_btn_jade.png")) return new Vector4(82, 24, 82, 24);
            if (path.EndsWith("/images/ui/t0/t0_stat_bar_trough.png")) return new Vector4(44, 14, 44, 14);
            if (path.EndsWith("/images/ui/t0/t0_stat_bar_hp.png")
                || path.EndsWith("/images/ui/t0/t0_stat_bar_atk.png")
                || path.EndsWith("/images/ui/t0/t0_stat_bar_rcv.png")) return new Vector4(40, 0, 40, 0);
            // T0 新手指引宣白青玉对话卷框与 24K 鎏金中空聚光框 9-Slice 切边
            if (path.EndsWith("/images/ui/t0/t0_guide_dialogue_9s.png")) return new Vector4(66, 60, 66, 60);
            if (path.EndsWith("/images/ui/t0/t0_guide_spotlight_frame.png")) return new Vector4(68, 62, 68, 62);
            // 2026 T0 无厚框流光琉璃编队玻璃托盘 / 胶囊 / 翡翠玻璃主按钮 9-Slice 切边
            if (path.EndsWith("/images/ui/t0/team_roster_glass_dock.png")) return new Vector4(48, 48, 48, 48);
            if (path.EndsWith("/images/ui/t0/team_cta_jade_glass.png")) return new Vector4(36, 26, 36, 26);
            if (path.EndsWith("/images/ui/t0/team_pill_gold_glass.png")
                || path.EndsWith("/images/ui/t0/team_pill_obsidian_glass.png")) return new Vector4(34, 22, 34, 22);
            return Vector4.zero;
        }

        private static void ConfigureStandalone(TextureImporter imp)
        {
            var settings = imp.GetPlatformTextureSettings("Standalone");
            settings.overridden = true;
            settings.maxTextureSize = 2048;
            settings.format = TextureImporterFormat.RGBA32;
            settings.compressionQuality = 100;
            imp.SetPlatformTextureSettings(settings);
        }

        private static void ConfigureMinigame(TextureImporter imp, string platformName)
        {
            var settings = imp.GetPlatformTextureSettings(platformName);
            settings.overridden = true;
            settings.maxTextureSize = 2048;
            settings.format = TextureImporterFormat.ASTC_4x4;
            settings.compressionQuality = 100;
            imp.SetPlatformTextureSettings(settings);
        }

        private void OnPreprocessAudio()
        {
            string path = assetPath.Replace('\\', '/');
            var imp = (AudioImporter)assetImporter;
            var def = imp.defaultSampleSettings;
            if (path.Contains("/pkg-audio/audio/"))
            {
                def.loadType = AudioClipLoadType.DecompressOnLoad;
                def.compressionFormat = AudioCompressionFormat.Vorbis;
                def.quality = 0.85f;
                def.preloadAudioData = true;
                imp.defaultSampleSettings = def;
            }
            else if (path.Contains("/pkg-audio/bgm/"))
            {
                def.loadType = AudioClipLoadType.Streaming;
                def.compressionFormat = AudioCompressionFormat.Vorbis;
                def.quality = 0.7f;
                def.preloadAudioData = false;
                imp.defaultSampleSettings = def;
            }
        }
    }
}
