using System;

namespace PetTower.Gameplay
{
    public enum NormalAttackVfxStyle
    {
        MetalSwordThunder,
        MetalThunderLance,
        WoodArrowGale,
        WoodThornVine,
        WaterIceSpearFrost,
        WaterIceClawGlacier,
        FireDragonFlame,
        FireFlameClawPillar,
        EarthBoulderWave,
        EarthTwinSpire,
    }

    public struct ElementalParticlePhysics
    {
        public string MoteSpritePath;
        public float Gravity750;
        public float SpinDegPerSec;
        public float SpeedMul;
        public float SizeMul;
        public float LifeMul;
        public bool PreferAdditive;
    }

    public struct EnhancedOrbRingProfile
    {
        public string Element;
        public string AuraSpritePath;
        public string BadgeSpritePath;
        public int RingHex;
        public int SurgeGlowHex;
    }

    public struct NormalAttackVfxProfile
    {
        public string Element;
        public NormalAttackVfxStyle Style;
        public string PrimarySpritePath;
        public string FinisherSpritePath;
        public string ImpactSpritePath;
        public string MoteSpritePath;
    }

    /// <summary>
    /// 五行 + 心珠全链路视觉分化单一真相源（PAD 智龙迷城级极度区分度）：
    /// 1) 严格遵循「属性优先原则」：火必是火、冰（水）必是冰、木必是翠叶藤风、金必是白金剑雷、土必是厚重玄岩——绝不因骨骼模板或副属性错配元素；
    /// 2) 同一属性内按定位（近战/坦克 vs 远程/输出/辅助）与副属性细分为 10 套高辨识度普攻编排；
    /// 3) 为棋盘消珠、五大战术形状、灵力导流、灵宠栏就绪态与灵宠详情展台提供 100% 专属手绘微粒与物理运动曲线。
    /// </summary>
    public static class ElementalVfxCatalog
    {
        public static readonly string[] FiveElements = { "metal", "wood", "water", "fire", "earth" };
        public static readonly string[] AllOrbElements = { "metal", "wood", "water", "fire", "earth", "heart" };

        public const string TacticalBeamSpritePath = "images/fx/fx_tactical_beam.png";
        public const string TacticalVdpPrismSpritePath = "images/fx/fx_tactical_vdp_prism.png";

        public static string NormalizeElement(string element, string fallback = "metal")
        {
            if (string.IsNullOrEmpty(element)) return fallback;
            switch (element.Trim().ToLowerInvariant())
            {
                case "metal": return "metal";
                case "wood": return "wood";
                case "water": return "water";
                case "fire": return "fire";
                case "earth": return "earth";
                case "heart": return "heart";
                default: return fallback;
            }
        }

        public static string MoteSpritePath(string element)
        {
            switch (NormalizeElement(element, "metal"))
            {
                case "fire": return "images/fx/fx_mote_fire.png";
                case "water": return "images/fx/fx_mote_water.png";
                case "wood": return "images/fx/fx_mote_wood.png";
                case "earth": return "images/fx/fx_mote_earth.png";
                case "heart": return "images/fx/fx_mote_heart.png";
                default: return "images/fx/fx_mote_metal.png";
            }
        }

        public static string ShowcaseBackdropSpritePath(string element)
        {
            switch (NormalizeElement(element, "metal"))
            {
                case "fire": return "images/fx/fx_aaa_fire_vortex.png";
                case "water": return "images/fx/fx_aaa_water_ring.png";
                case "wood": return "images/fx/fx_aaa_wood_lotus.png";
                case "earth": return "images/fx/fx_aaa_earth_crack.png";
                default: return "images/fx/fx_aaa_metal_ring.png";
            }
        }

        /// <summary>
        /// 灵耀增伤珠（+20%）分色元素光圈与宝石徽记配置：
        /// 火/水/木/金/土/心六色各配独立手绘元素光圈与同色宝石双翼徽记，彻底告别全属性混用单一金色光圈。
        /// </summary>
        public static EnhancedOrbRingProfile EnhancedOrbRingOf(string element)
        {
            switch (NormalizeElement(element, "metal"))
            {
                case "fire":
                    return new EnhancedOrbRingProfile
                    {
                        Element = "fire",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_fire.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_fire.png",
                        RingHex = 0xFF4224,
                        SurgeGlowHex = 0xFF6B3D,
                    };
                case "water":
                    return new EnhancedOrbRingProfile
                    {
                        Element = "water",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_water.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_water.png",
                        RingHex = 0x26C4FF,
                        SurgeGlowHex = 0x5CE0FF,
                    };
                case "wood":
                    return new EnhancedOrbRingProfile
                    {
                        Element = "wood",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_wood.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_wood.png",
                        RingHex = 0x36EB78,
                        SurgeGlowHex = 0x6EFF9E,
                    };
                case "earth":
                    return new EnhancedOrbRingProfile
                    {
                        Element = "earth",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_earth.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_earth.png",
                        RingHex = 0xE68834,
                        SurgeGlowHex = 0xF5A852,
                    };
                case "heart":
                    return new EnhancedOrbRingProfile
                    {
                        Element = "heart",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_heart.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_heart.png",
                        RingHex = 0xFF5EB8,
                        SurgeGlowHex = 0xFF8CD0,
                    };
                default:
                    return new EnhancedOrbRingProfile
                    {
                        Element = "metal",
                        AuraSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_aura_metal.png",
                        BadgeSpritePath = "subpackages/pkg-battle/images/ui/battle/orb_enhanced_badge_metal.png",
                        RingHex = 0xFFD83D,
                        SurgeGlowHex = 0xFFEA7A,
                    };
            }
        }

        public static ElementalParticlePhysics ParticlePhysicsOf(string element)
        {
            switch (NormalizeElement(element, "metal"))
            {
                case "fire":
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_fire.png",
                        Gravity750 = -210f, // 炽焰火星自然向上升腾！
                        SpinDegPerSec = 55f,
                        SpeedMul = 1.05f,
                        SizeMul = 1.48f,
                        LifeMul = 1.08f,
                        PreferAdditive = false, // 亮底 AlphaBlend 保留鲜红朱砂外焰 + 白金炽芯
                    };
                case "water":
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_water.png",
                        Gravity750 = 48f, // 寒冰六角雪晶轻盈飘旋碎散
                        SpinDegPerSec = 195f,
                        SpeedMul = 0.96f,
                        SizeMul = 1.52f,
                        LifeMul = 1.15f,
                        PreferAdditive = false,
                    };
                case "wood":
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_wood.png",
                        Gravity750 = 75f, // 翠绿灵叶随风盘旋飘落
                        SpinDegPerSec = 260f,
                        SpeedMul = 1.00f,
                        SizeMul = 1.50f,
                        LifeMul = 1.18f,
                        PreferAdditive = false,
                    };
                case "earth":
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_earth.png",
                        Gravity750 = 560f, // 重型花岗岩块强重力砸落，极具打击分量！
                        SpinDegPerSec = 310f,
                        SpeedMul = 1.12f,
                        SizeMul = 1.46f,
                        LifeMul = 0.96f,
                        PreferAdditive = false, // 纯实体岩石绝不用 Additive，亮底 100% 厚重醒目
                    };
                case "heart":
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_heart.png",
                        Gravity750 = -115f, // 樱粉治愈花瓣轻盈上浮
                        SpinDegPerSec = 135f,
                        SpeedMul = 0.88f,
                        SizeMul = 1.45f,
                        LifeMul = 1.22f,
                        PreferAdditive = false,
                    };
                default: // metal
                    return new ElementalParticlePhysics
                    {
                        MoteSpritePath = "images/fx/fx_mote_metal.png",
                        Gravity750 = 24f, // 雷剑星芒高速锐利迸射
                        SpinDegPerSec = 340f,
                        SpeedMul = 1.28f,
                        SizeMul = 1.55f,
                        LifeMul = 0.86f,
                        PreferAdditive = false,
                    };
            }
        }

        /// <summary>
        /// 解析单次普攻的专属元素与角色风格（严格属性优先：UR 副属性出击必然呈现真实副属性视觉！）。
        /// </summary>
        public static NormalAttackVfxProfile ResolveNormalAttack(string element, string petRole = null, bool isSubElement = false)
        {
            string el = NormalizeElement(element, "metal");
            string role = (petRole ?? "").Trim().ToLowerInvariant();
            bool isMeleeOrTank = role == "tank" || role == "warrior" || role == "guard" || role == "assassin";
            bool isSupportOrHeal = role == "support" || role == "heal" || role == "healer" || role == "control";

            switch (el)
            {
                case "fire":
                    if (isMeleeOrTank && !isSubElement)
                    {
                        return new NormalAttackVfxProfile
                        {
                            Element = "fire",
                            Style = NormalAttackVfxStyle.FireFlameClawPillar,
                            PrimarySpritePath = "images/fx/fx_aaa_fire_slash.png",
                            FinisherSpritePath = "images/fx/fx_aaa_fire_pillar.png",
                            ImpactSpritePath = "images/fx/fx_aaa_fire_burst.png",
                            MoteSpritePath = "images/fx/fx_mote_fire.png",
                        };
                    }
                    return new NormalAttackVfxProfile
                    {
                        Element = "fire",
                        Style = NormalAttackVfxStyle.FireDragonFlame,
                        PrimarySpritePath = "images/fx/fx_aaa_fire_dragon_flame.png",
                        FinisherSpritePath = "images/fx/fx_aaa_fire_pillar.png",
                        ImpactSpritePath = "images/fx/fx_aaa_fire_burst.png",
                        MoteSpritePath = "images/fx/fx_mote_fire.png",
                    };

                case "water":
                    if (isMeleeOrTank && !isSubElement)
                    {
                        return new NormalAttackVfxProfile
                        {
                            Element = "water",
                            Style = NormalAttackVfxStyle.WaterIceClawGlacier,
                            PrimarySpritePath = "images/fx/fx_aaa_ice_claw_slash.png",
                            FinisherSpritePath = "images/fx/fx_aaa_ice_crystal_spire.png",
                            ImpactSpritePath = "images/fx/fx_aaa_water_burst.png",
                            MoteSpritePath = "images/fx/fx_mote_water.png",
                        };
                    }
                    return new NormalAttackVfxProfile
                    {
                        Element = "water",
                        Style = NormalAttackVfxStyle.WaterIceSpearFrost,
                        PrimarySpritePath = "images/fx/fx_aaa_water_spear.png",
                        FinisherSpritePath = "images/fx/fx_aaa_ice_crystal_spire.png",
                        ImpactSpritePath = "images/fx/fx_aaa_water_burst.png",
                        MoteSpritePath = "images/fx/fx_mote_water.png",
                    };

                case "wood":
                    if ((isMeleeOrTank || isSupportOrHeal) && !isSubElement)
                    {
                        return new NormalAttackVfxProfile
                        {
                            Element = "wood",
                            Style = NormalAttackVfxStyle.WoodThornVine,
                            PrimarySpritePath = "images/fx/fx_aaa_wood_thorn_vine.png",
                            FinisherSpritePath = "images/fx/fx_aaa_wood_gale_blade.png",
                            ImpactSpritePath = "images/fx/fx_aaa_wood_burst.png",
                            MoteSpritePath = "images/fx/fx_mote_wood.png",
                        };
                    }
                    return new NormalAttackVfxProfile
                    {
                        Element = "wood",
                        Style = NormalAttackVfxStyle.WoodArrowGale,
                        PrimarySpritePath = "images/fx/fx_aaa_wood_arrow.png",
                        FinisherSpritePath = "images/fx/fx_aaa_wood_gale_blade.png",
                        ImpactSpritePath = "images/fx/fx_aaa_wood_burst.png",
                        MoteSpritePath = "images/fx/fx_mote_wood.png",
                    };

                case "earth":
                    if (isSupportOrHeal || isSubElement)
                    {
                        return new NormalAttackVfxProfile
                        {
                            Element = "earth",
                            Style = NormalAttackVfxStyle.EarthTwinSpire,
                            PrimarySpritePath = "images/fx/fx_aaa_earth_spire.png",
                            FinisherSpritePath = "images/fx/fx_aaa_earth_crack.png",
                            ImpactSpritePath = "images/fx/fx_aaa_earth_burst.png",
                            MoteSpritePath = "images/fx/fx_mote_earth.png",
                        };
                    }
                    return new NormalAttackVfxProfile
                    {
                        Element = "earth",
                        Style = NormalAttackVfxStyle.EarthBoulderWave,
                        PrimarySpritePath = "images/fx/fx_aaa_earth_wave.png",
                        FinisherSpritePath = "images/fx/fx_aaa_earth_spire.png",
                        ImpactSpritePath = "images/fx/fx_aaa_earth_burst.png",
                        MoteSpritePath = "images/fx/fx_mote_earth.png",
                    };

                default: // metal
                    if (isSupportOrHeal || isSubElement)
                    {
                        return new NormalAttackVfxProfile
                        {
                            Element = "metal",
                            Style = NormalAttackVfxStyle.MetalThunderLance,
                            PrimarySpritePath = "images/fx/fx_aaa_metal_thunder_spear.png",
                            FinisherSpritePath = "images/fx/fx_aaa_metal_bolt.png",
                            ImpactSpritePath = "images/fx/fx_aaa_metal_xburst.png",
                            MoteSpritePath = "images/fx/fx_mote_metal.png",
                        };
                    }
                    return new NormalAttackVfxProfile
                    {
                        Element = "metal",
                        Style = NormalAttackVfxStyle.MetalSwordThunder,
                        PrimarySpritePath = "images/fx/fx_aaa_metal_sword_wave.png",
                        FinisherSpritePath = "images/fx/fx_aaa_metal_bolt.png",
                        ImpactSpritePath = "images/fx/fx_aaa_metal_xburst.png",
                        MoteSpritePath = "images/fx/fx_mote_metal.png",
                    };
            }
        }
    }
}
