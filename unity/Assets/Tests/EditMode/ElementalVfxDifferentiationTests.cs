using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using PetTower.Gameplay;

namespace PetTower.Tests
{
    /// <summary>
    /// 五行全链路 PAD 级顶级特效分化防回归门禁：
    /// 1) 校验 5 系 + 心珠专属手绘微粒、2 大战术形状光刃/VDP 棱镜、11 张新增/重绘五行签名普攻大招素材全部真实落地且非空；
    /// 2) 校验 5 系 × (近战/远程) 10 套普攻风格零跨系复用，UR 副属性出击严格切系；
    /// 3) 校验五系微粒物理曲线差异（火升腾 / 岩重坠 / 雪旋落 / 叶翻飞 / 雷疾闪）与亮底 AlphaBlend 规范；
    /// 4) 校验战场/普攻/大招/BOSS/宠栏/灵宠详情展台/抽卡特写全链路已接入 ElementalVfxCatalog。
    /// </summary>
    public sealed class ElementalVfxDifferentiationTests
    {
        private string _assetsDir;
        private string _artRootDir;
        private string _scriptsDir;

        [SetUp]
        public void SetUp()
        {
            string assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "Assets"));
            if (!Directory.Exists(assets))
                assets = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), "unity/Assets"));
            Assert.IsTrue(Directory.Exists(assets), $"找不到 Unity Assets 目录: {assets}");
            _assetsDir = assets;
            _artRootDir = Path.Combine(_assetsDir, "Resources/Art");
            _scriptsDir = Path.Combine(_assetsDir, "Scripts");
        }

        private void AssertValidPngOnDisk(string artRelPath, string context)
        {
            Assert.IsFalse(string.IsNullOrEmpty(artRelPath), $"{context}: 资源路径为空");
            string fullPath = Path.Combine(_artRootDir, artRelPath);
            Assert.IsTrue(File.Exists(fullPath), $"{context}: 缺少贴图文件 {fullPath}");
            var bytes = File.ReadAllBytes(fullPath);
            Assert.Greater(bytes.Length, 1024, $"{context}: 贴图文件过小 ({bytes.Length}B): {fullPath}");
            Assert.IsTrue(bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47,
                $"{context}: 非合法 PNG 文件头: {fullPath}");
        }

        [Test]
        public void AllOrbElements_HaveDistinctExistingMoteAssets_AndBrightFloorAlphaBlend()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var el in ElementalVfxCatalog.AllOrbElements)
            {
                string path = ElementalVfxCatalog.MoteSpritePath(el);
                Assert.IsTrue(seen.Add(path), $"属性 {el} 的微粒贴图与其他属性重复: {path}");
                AssertValidPngOnDisk(path, $"Mote({el})");

                var phys = ElementalVfxCatalog.ParticlePhysicsOf(el);
                Assert.AreEqual(path, phys.MoteSpritePath, $"属性 {el} 物理配置与微粒路径不一致");
                Assert.IsFalse(phys.PreferAdditive, $"属性 {el} 预着色手绘微粒必须使用 AlphaBlend 以保证亮底饱和度");
            }
            Assert.AreEqual(6, seen.Count, "金/木/水/火/土/心 6 种灵珠必须拥有 6 张互不相同的手绘微粒贴图");
        }

        [Test]
        public void FiveElements_ParticlePhysics_HaveDistinctMotionSignatures()
        {
            var fire = ElementalVfxCatalog.ParticlePhysicsOf("fire");
            var water = ElementalVfxCatalog.ParticlePhysicsOf("water");
            var wood = ElementalVfxCatalog.ParticlePhysicsOf("wood");
            var metal = ElementalVfxCatalog.ParticlePhysicsOf("metal");
            var earth = ElementalVfxCatalog.ParticlePhysicsOf("earth");
            var heart = ElementalVfxCatalog.ParticlePhysicsOf("heart");

            Assert.IsTrue(fire.Gravity750 < -100f, "火系微粒必须为负重力升腾火焰火星");
            Assert.IsTrue(heart.Gravity750 < -50f, "心珠樱瓣必须轻盈上浮");
            Assert.GreaterOrEqual(earth.Gravity750, 450f, "土系岩晶必须具备重型下坠打击分量");
            Assert.Greater(water.SpinDegPerSec, 120f, "水/冰雪片必须带旋转飘落角速度");
            Assert.Greater(wood.SpinDegPerSec, water.SpinDegPerSec, "木系翠叶应比雪片旋转翻飞更灵动");
            Assert.Greater(metal.SpeedMul, 1.15f, "金系雷星迸射速度必须最快最锐利");
        }

        [Test]
        public void FiveElements_NormalAttackProfiles_HaveTenDistinctStylesAndZeroCrossElementOverlap()
        {
            var styles = new HashSet<NormalAttackVfxStyle>();
            var primaryByElement = new Dictionary<string, HashSet<string>>();
            var finisherByElement = new Dictionary<string, HashSet<string>>();

            string[] realRoles = { "tank", "attacker", "support", "healer" };
            foreach (var el in ElementalVfxCatalog.FiveElements)
            {
                var elStyles = new HashSet<NormalAttackVfxStyle>();
                primaryByElement[el] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                finisherByElement[el] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var role in realRoles)
                {
                    var p = ElementalVfxCatalog.ResolveNormalAttack(el, role, isSubElement: false);
                    Assert.AreEqual(el, p.Element);
                    elStyles.Add(p.Style);
                    styles.Add(p.Style);

                    AssertValidPngOnDisk(p.PrimarySpritePath, $"{el}.{role}.Primary");
                    AssertValidPngOnDisk(p.FinisherSpritePath, $"{el}.{role}.Finisher");
                    AssertValidPngOnDisk(p.ImpactSpritePath, $"{el}.{role}.Impact");
                    AssertValidPngOnDisk(p.MoteSpritePath, $"{el}.{role}.Mote");

                    primaryByElement[el].Add(p.PrimarySpritePath);
                    finisherByElement[el].Add(p.FinisherSpritePath);
                }

                Assert.AreEqual(2, elStyles.Count, $"属性 {el} 在真实 4 定位(tank/attacker/support/healer)中必须分化出 2 套差异化普攻风格");
            }

            Assert.AreEqual(10, styles.Count, "5 大五行 × 近战/远程必须覆盖全部 10 套独立普攻风格");

            // 严禁任意两个不同属性共用主发射或终结手绘特效图
            foreach (var a in ElementalVfxCatalog.FiveElements)
            {
                foreach (var b in ElementalVfxCatalog.FiveElements)
                {
                    if (a == b) continue;
                    foreach (var p in primaryByElement[a])
                        Assert.IsFalse(primaryByElement[b].Contains(p), $"跨属性主特效撞车: {a} 与 {b} 共用 {p}");
                    foreach (var f in finisherByElement[a])
                        Assert.IsFalse(finisherByElement[b].Contains(f), $"跨属性终结特效撞车: {a} 与 {b} 共用 {f}");
                }
            }
        }

        [Test]
        public void SubElementNormalAttack_StrictlyHonorsTargetElement()
        {
            foreach (var subEl in ElementalVfxCatalog.FiveElements)
            {
                var prof = ElementalVfxCatalog.ResolveNormalAttack(subEl, "tank", isSubElement: true);
                Assert.AreEqual(subEl, prof.Element, $"UR 副属性 {subEl} 出击必须严格输出 {subEl} 视觉档案");
                Assert.AreEqual(ElementalVfxCatalog.MoteSpritePath(subEl), prof.MoteSpritePath);
            }
        }

        [Test]
        public void AllUpgradedAndNewElementalTacticalVfxAssets_ExistOnDisk()
        {
            string[] requiredAssets =
            {
                // 真岩石玄武土系（彻底替代旧版橘黄火焰土）
                "images/fx/fx_aaa_earth_spire.png",
                "images/fx/fx_aaa_earth_burst.png",
                "images/fx/fx_aaa_earth_wave.png",
                "images/fx/fx_aaa_earth_crack.png",
                // 极寒冰霜 & 炽焰龙息
                "images/fx/fx_aaa_ice_claw_slash.png",
                "images/fx/fx_aaa_ice_crystal_spire.png",
                "images/fx/fx_aaa_fire_dragon_flame.png",
                "images/fx/fx_aaa_fire_pillar.png",
                // 剑气雷枪 & 翠叶风刃荆棘藤
                "images/fx/fx_aaa_metal_sword_wave.png",
                "images/fx/fx_aaa_metal_thunder_spear.png",
                "images/fx/fx_aaa_wood_gale_blade.png",
                "images/fx/fx_aaa_wood_thorn_vine.png",
                // 6 系手绘微粒
                "images/fx/fx_mote_fire.png",
                "images/fx/fx_mote_water.png",
                "images/fx/fx_mote_wood.png",
                "images/fx/fx_mote_metal.png",
                "images/fx/fx_mote_earth.png",
                "images/fx/fx_mote_heart.png",
                // PAD 战术形状光刃 & 3x3 VDP 棱镜
                ElementalVfxCatalog.TacticalBeamSpritePath,
                ElementalVfxCatalog.TacticalVdpPrismSpritePath,
            };

            foreach (var rel in requiredAssets)
            {
                AssertValidPngOnDisk(rel, "RequiredVfxAsset");
            }
        }

        [Test]
        public void ShowcaseBackdrops_AreDistinctAndExistForAllFiveElements()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var el in ElementalVfxCatalog.FiveElements)
            {
                string path = ElementalVfxCatalog.ShowcaseBackdropSpritePath(el);
                Assert.IsTrue(seen.Add(path), $"属性 {el} 展台背景法阵与其他属性重复: {path}");
                AssertValidPngOnDisk(path, $"ShowcaseBackdrop({el})");
            }
            Assert.AreEqual(5, seen.Count);
        }

        [Test]
        public void BattleAndPetInterfaces_WireElementalVfxDifferentiationEndToEnd()
        {
            string fxUberSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/Battle/FxUberPlayer.cs"));
            string fxCtrlSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/Battle/BattleFxController.cs"));
            string battleViewSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/BattleView.cs"));
            string arenaSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/Battle/BattleArenaStageView.cs"));
            string petBarSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/Battle/BattlePetBarView.cs"));
            string petDetailSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/PetDetailView.cs"));
            string gachaSrc = File.ReadAllText(Path.Combine(_scriptsDir, "UI/GachaView.cs"));

            // 1. 属性优先原则与 10 套普攻分发
            Assert.IsTrue(fxUberSrc.Contains("ElementalVfxCatalog.ResolveNormalAttack"), "FxUberPlayer 必须按 ElementalVfxCatalog 分发普攻");
            Assert.IsTrue(fxUberSrc.Contains("PlayFollowUpThunderStrike"), "FxUberPlayer 必须提供五行追打天雷特效");
            Assert.IsTrue(fxCtrlSrc.Contains("public void BurstElement("), "BattleFxController 必须提供 BurstElement 元素微粒爆发");
            Assert.IsTrue(fxCtrlSrc.Contains("public void PlayTacticalShapeFx("), "BattleFxController 必须提供五大战术形状专属光刃演出");

            // 2. 战斗主链路接线
            Assert.IsTrue(battleViewSrc.Contains("_fx.BurstElement("), "BattleView 消珠必须触发元素专属微粒 BurstElement");
            Assert.IsTrue(battleViewSrc.Contains("_fx.PlayTacticalShapeFx("), "BattleView 五大战术形状必须触发 PlayTacticalShapeFx");
            Assert.IsTrue(battleViewSrc.Contains("PlayFollowUpThunderStrike("), "BattleView 五行追打真伤必须触发天雷特效");
            Assert.IsTrue(battleViewSrc.Contains("petRole: petRole, isSubElement: atk.IsSubElement"), "BattleView 普攻必须传入定位与副属性标识");
            Assert.IsTrue(arenaSrc.Contains("ElementalVfxCatalog.MoteSpritePath("), "战场环境微粒必须按关卡五行加载专属手绘微粒");

            // 3. 灵宠界面全链路（宠栏就绪态 / 灵宠详情展台 / 抽卡特写）
            Assert.IsTrue(petBarSrc.Contains("ElementalVfxCatalog.MoteSpritePath("), "BattlePetBarView 技能就绪必须使用灵宠五行专属微粒");
            Assert.IsTrue(petDetailSrc.Contains("PetElementShowcaseFx.Attach("), "PetDetailView 展台必须挂载零GC五行实时背景法阵与环绕微粒");
            Assert.IsTrue(petDetailSrc.Contains("SceneFx.SpawnElementalBurst("), "PetDetailView 升级/升星必须触发五行专属粒子爆发");
            Assert.IsTrue(gachaSrc.Contains("ElementalVfxCatalog.ShowcaseBackdropSpritePath("), "GachaView SSR/UR 特写必须展示灵宠五行背景法阵与专属微粒");
        }
    }
}
