using System;
using System.Collections.Generic;
using PetTower.Data;

namespace PetTower.Gameplay
{
    public enum SkillVfxPlaybackMode
    {
        NonDamage,
        SingleBurst,
        MultiHit,
        GravityThenElement,
        PureGravity,
        TeamVolley,
    }

    public enum SkillStrikeVisualMotif
    {
        MetalSwordSlash,
        MetalFeatherDart,
        WoodArrowVolley,
        WaterIceArrow,
        WaterIceFang,
        FireFlameClaw,
        EarthRockSpire,
        EarthStoneBlade,
        GravityCrush,
        FireSkyfallMeteor,
        WaterMaelstromBeam,
        ElementGenericBurst,
    }

    public sealed class SkillVfxStrikeStep
    {
        public int StrikeIndex;
        public int TotalStrikes;
        public int DamageEventIndex;
        public string Element;
        public SkillStrikeVisualMotif Motif;
        public string PrimarySpritePath;
        public bool IsFinalFinisher;
        public bool ApplyCounterOnFloat;
        public float StaggerAfterLaunchSec;
        public float FlightSec;
    }

    public sealed class SkillVfxPlan
    {
        public string SkillId;
        public string SkillName;
        public SkillVfxPlaybackMode Mode;
        public int ExpectedVisualHits;
        public string PrimaryElement;
        public List<SkillVfxStrikeStep> Steps = new List<SkillVfxStrikeStep>();
    }

    /// <summary>
    /// 宠物主动技能特效次数与打击编排单一真相源（纯确定性、可无头 NUnit 全量回归 100 只灵宠）：
    /// 保证「文案声明 N 段攻击 / 双段重力+元素伤害」↔「SkillEngine 伤害事件数」↔「战地实播攻击 VFX 次数与实时飘字数」100% 严格 1:1 对齐，
    /// 彻底杜绝“文案写 3/4/5 段但实机只放 1 次水柱或通用模板播完才脱节弹字”的表现断层。
    /// </summary>
    public static class SkillVfxChoreography
    {
        public static SkillVfxPlan Resolve(SkillDef skill, SkillResult res, string casterElement)
        {
            var plan = new SkillVfxPlan
            {
                SkillId = skill?.Id ?? "",
                SkillName = skill?.Name ?? "",
                PrimaryElement = string.IsNullOrEmpty(casterElement) ? "metal" : casterElement,
            };

            if (skill == null || res == null || res.TotalDamage <= 0 || res.DamageEvents == null)
            {
                plan.Mode = SkillVfxPlaybackMode.NonDamage;
                plan.ExpectedVisualHits = 0;
                return plan;
            }

            var enemyEventIndices = new List<int>(res.DamageEvents.Count);
            for (int i = 0; i < res.DamageEvents.Count; i++)
            {
                if (res.DamageEvents[i].Target == "enemy")
                    enemyEventIndices.Add(i);
            }

            if (enemyEventIndices.Count == 0)
            {
                plan.Mode = SkillVfxPlaybackMode.NonDamage;
                plan.ExpectedVisualHits = 0;
                return plan;
            }

            string firstEl = res.DamageEvents[enemyEventIndices[0]].Element;
            if (!string.IsNullOrEmpty(firstEl)) plan.PrimaryElement = firstEl;

            bool isTeamVolley = (!string.IsNullOrEmpty(skill.Vfx) && skill.Vfx.IndexOf("teamVolley", StringComparison.OrdinalIgnoreCase) >= 0)
                || (skill.Effects != null && skill.Effects.Exists(ef => ef.Source == "teamAtk"));
            if (isTeamVolley)
            {
                plan.Mode = SkillVfxPlaybackMode.TeamVolley;
                plan.ExpectedVisualHits = 1;
                plan.Steps.Add(new SkillVfxStrikeStep
                {
                    StrikeIndex = 0,
                    TotalStrikes = 1,
                    DamageEventIndex = enemyEventIndices[0],
                    Element = plan.PrimaryElement,
                    Motif = ResolveGenericElementMotif(plan.PrimaryElement),
                    PrimarySpritePath = SpritePathForMotif(ResolveGenericElementMotif(plan.PrimaryElement)),
                    IsFinalFinisher = true,
                    ApplyCounterOnFloat = false,
                    StaggerAfterLaunchSec = 0f,
                    FlightSec = 0.34f,
                });
                return plan;
            }

            bool hasGravityEffect = skill.Effects != null && skill.Effects.Exists(ef => ef.Kind == "gravity");
            bool hasDirectDamageEffect = skill.Effects != null && skill.Effects.Exists(ef => ef.Kind == "damage" || ef.Kind == "multiHit");
            bool vfxTaggedGravity = !string.IsNullOrEmpty(skill.Vfx) && skill.Vfx.IndexOf("gravity", StringComparison.OrdinalIgnoreCase) >= 0;

            // 双段重力+元素爆发（如：天外魔君「天外陨灭」= 25%重力 + 400%火伤；沧溟蛟王「沧溟涡灭」= 22%重力 + 500%水伤）
            if (hasGravityEffect && hasDirectDamageEffect && enemyEventIndices.Count >= 2)
            {
                plan.Mode = SkillVfxPlaybackMode.GravityThenElement;
                int total = enemyEventIndices.Count;
                plan.ExpectedVisualHits = total;

                // 按 effects 顺序一一对应 DamageEvents（gravity 始终不吃克制，后续元素直伤吃克制）
                var effectHitKinds = ExpandEnemyDamageEffectKinds(skill);
                for (int s = 0; s < total; s++)
                {
                    int evIdx = enemyEventIndices[s];
                    var ev = res.DamageEvents[evIdx];
                    string el = !string.IsNullOrEmpty(ev.Element) ? ev.Element : plan.PrimaryElement;
                    string effKind = s < effectHitKinds.Count ? effectHitKinds[s] : (s == 0 ? "gravity" : "damage");
                    bool isGravStep = effKind == "gravity";
                    bool isLast = s == total - 1;

                    SkillStrikeVisualMotif motif = isGravStep
                        ? SkillStrikeVisualMotif.GravityCrush
                        : ResolveGravityFollowUpMotif(skill.Id, el);

                    plan.Steps.Add(new SkillVfxStrikeStep
                    {
                        StrikeIndex = s,
                        TotalStrikes = total,
                        DamageEventIndex = evIdx,
                        Element = el,
                        Motif = motif,
                        PrimarySpritePath = SpritePathForMotif(motif),
                        IsFinalFinisher = isLast,
                        ApplyCounterOnFloat = !isGravStep,
                        StaggerAfterLaunchSec = isLast ? 0f : 0.24f,
                        FlightSec = isGravStep ? 0.34f : 0.36f,
                    });
                }
                return plan;
            }

            // 纯重力技（仅 1 段无视防御重力压伤，如千年重压 / 镇岳压世 / 裂穹重力）
            if ((hasGravityEffect || vfxTaggedGravity) && enemyEventIndices.Count == 1)
            {
                plan.Mode = SkillVfxPlaybackMode.PureGravity;
                plan.ExpectedVisualHits = 1;
                int evIdx = enemyEventIndices[0];
                string el = !string.IsNullOrEmpty(res.DamageEvents[evIdx].Element) ? res.DamageEvents[evIdx].Element : plan.PrimaryElement;
                plan.Steps.Add(new SkillVfxStrikeStep
                {
                    StrikeIndex = 0,
                    TotalStrikes = 1,
                    DamageEventIndex = evIdx,
                    Element = el,
                    Motif = SkillStrikeVisualMotif.GravityCrush,
                    PrimarySpritePath = SpritePathForMotif(SkillStrikeVisualMotif.GravityCrush),
                    IsFinalFinisher = true,
                    ApplyCounterOnFloat = false,
                    StaggerAfterLaunchSec = 0f,
                    FlightSec = 0.34f,
                });
                return plan;
            }

            // 多段连击技（严格按 enemyEventIndices.Count = 3/4/5 段生成等量独立攻击特效与同步受击！）
            if (enemyEventIndices.Count > 1)
            {
                plan.Mode = SkillVfxPlaybackMode.MultiHit;
                int total = enemyEventIndices.Count;
                plan.ExpectedVisualHits = total;
                float stagger = total >= 5 ? 0.17f : (total == 4 ? 0.19f : 0.22f);
                float flight = total >= 5 ? 0.27f : 0.30f;

                for (int s = 0; s < total; s++)
                {
                    int evIdx = enemyEventIndices[s];
                    var ev = res.DamageEvents[evIdx];
                    string el = !string.IsNullOrEmpty(ev.Element) ? ev.Element : plan.PrimaryElement;
                    bool isLast = s == total - 1;
                    SkillStrikeVisualMotif motif = ResolveMultiHitMotif(skill.Id, el);

                    plan.Steps.Add(new SkillVfxStrikeStep
                    {
                        StrikeIndex = s,
                        TotalStrikes = total,
                        DamageEventIndex = evIdx,
                        Element = el,
                        Motif = motif,
                        PrimarySpritePath = SpritePathForMotif(motif),
                        IsFinalFinisher = isLast,
                        ApplyCounterOnFloat = true,
                        StaggerAfterLaunchSec = isLast ? 0f : stagger,
                        FlightSec = isLast ? flight + 0.04f : flight,
                    });
                }
                return plan;
            }

            // 单段直伤大招
            plan.Mode = SkillVfxPlaybackMode.SingleBurst;
            plan.ExpectedVisualHits = 1;
            int singleIdx = enemyEventIndices[0];
            string singleEl = !string.IsNullOrEmpty(res.DamageEvents[singleIdx].Element) ? res.DamageEvents[singleIdx].Element : plan.PrimaryElement;
            SkillStrikeVisualMotif singleMotif = ResolveGenericElementMotif(singleEl);
            plan.Steps.Add(new SkillVfxStrikeStep
            {
                StrikeIndex = 0,
                TotalStrikes = 1,
                DamageEventIndex = singleIdx,
                Element = singleEl,
                Motif = singleMotif,
                PrimarySpritePath = SpritePathForMotif(singleMotif),
                IsFinalFinisher = true,
                ApplyCounterOnFloat = true,
                StaggerAfterLaunchSec = 0f,
                FlightSec = 0.34f,
            });
            return plan;
        }

        private static List<string> ExpandEnemyDamageEffectKinds(SkillDef skill)
        {
            var list = new List<string>();
            if (skill?.Effects == null) return list;
            for (int i = 0; i < skill.Effects.Count; i++)
            {
                var ef = skill.Effects[i];
                if (ef.Kind == "gravity") list.Add("gravity");
                else if (ef.Kind == "damage") list.Add("damage");
                else if (ef.Kind == "multiHit")
                {
                    int n = Math.Max(1, ef.Hits);
                    for (int h = 0; h < n; h++) list.Add("multiHit");
                }
            }
            return list;
        }

        public static SkillStrikeVisualMotif ResolveMultiHitMotif(string skillId, string element)
        {
            switch (skillId)
            {
                case "pet_metal_multi_hit": return SkillStrikeVisualMotif.MetalSwordSlash;     // 剑舞乱斩 (4段)
                case "pet_metal_multi_hit_r": return SkillStrikeVisualMotif.MetalFeatherDart;  // 针羽连射 (3段)
                case "pet_wood_multi_hit": return SkillStrikeVisualMotif.WoodArrowVolley;      // 青藤连弩 (3段)
                case "pet_water_multi_hit": return SkillStrikeVisualMotif.WaterIceArrow;       // 玄冰万箭 (5段)
                case "pet_water_multi_hit_r": return SkillStrikeVisualMotif.WaterIceFang;      // 碎冰连咬 (3段)
                case "pet_fire_multi_hit_r": return SkillStrikeVisualMotif.FireFlameClaw;      // 星火连爪 (3段)
                case "pet_earth_multi_hit_r": return SkillStrikeVisualMotif.EarthRockSpire;    // 碎石连击 (3段)
                case "pet_earth_multi_hit_sr": return SkillStrikeVisualMotif.EarthStoneBlade;  // 砾刃乱舞 (3段)
            }
            switch (element)
            {
                case "metal": return SkillStrikeVisualMotif.MetalSwordSlash;
                case "wood": return SkillStrikeVisualMotif.WoodArrowVolley;
                case "water": return SkillStrikeVisualMotif.WaterIceArrow;
                case "fire": return SkillStrikeVisualMotif.FireFlameClaw;
                case "earth": return SkillStrikeVisualMotif.EarthRockSpire;
                default: return SkillStrikeVisualMotif.ElementGenericBurst;
            }
        }

        private static SkillStrikeVisualMotif ResolveGravityFollowUpMotif(string skillId, string element)
        {
            if (skillId == "pet_skyfall_gravity" || element == "fire")
                return SkillStrikeVisualMotif.FireSkyfallMeteor;
            if (skillId == "pet_sig_water_maelstrom" || element == "water")
                return SkillStrikeVisualMotif.WaterMaelstromBeam;
            return ResolveGenericElementMotif(element);
        }

        private static SkillStrikeVisualMotif ResolveGenericElementMotif(string element)
        {
            switch (element)
            {
                case "metal": return SkillStrikeVisualMotif.MetalSwordSlash;
                case "wood": return SkillStrikeVisualMotif.WoodArrowVolley;
                case "water": return SkillStrikeVisualMotif.WaterMaelstromBeam;
                case "fire": return SkillStrikeVisualMotif.FireSkyfallMeteor;
                case "earth": return SkillStrikeVisualMotif.EarthRockSpire;
                default: return SkillStrikeVisualMotif.ElementGenericBurst;
            }
        }

        public static string SpritePathForMotif(SkillStrikeVisualMotif motif)
        {
            switch (motif)
            {
                case SkillStrikeVisualMotif.MetalSwordSlash:
                case SkillStrikeVisualMotif.MetalFeatherDart:
                    return "images/fx/fx_aaa_metal_slash.png";
                case SkillStrikeVisualMotif.WoodArrowVolley:
                    return "images/fx/fx_aaa_wood_arrow.png";
                case SkillStrikeVisualMotif.WaterIceArrow:
                case SkillStrikeVisualMotif.WaterIceFang:
                    return "images/fx/fx_aaa_water_spear.png";
                case SkillStrikeVisualMotif.FireFlameClaw:
                    return "images/fx/fx_aaa_fire_slash.png";
                case SkillStrikeVisualMotif.EarthRockSpire:
                    return "images/fx/fx_aaa_earth_spire.png";
                case SkillStrikeVisualMotif.EarthStoneBlade:
                    return "images/fx/fx_aaa_earth_wave.png";
                case SkillStrikeVisualMotif.GravityCrush:
                    return "images/fx/fx_aaa_water_ring.png";
                case SkillStrikeVisualMotif.FireSkyfallMeteor:
                    return "images/fx/fx_aaa_fire_orb.png";
                case SkillStrikeVisualMotif.WaterMaelstromBeam:
                    return "images/fx/fx_aaa_water_beam.png";
                default:
                    return "images/fx/fx_aaa_metal_slash.png";
            }
        }
    }
}
