# 《灵宠消消塔》Style A 国风仙侠美术体系与顶级多部件骨骼动画管线方案

> 锁定风格：**Style A（国风仙侠厚涂 · 灵韵华彩）** —— 与已上线 `v2.0.1` 青玉灵塔启动页视觉严格同源。  
> 分期策略：**先以局内战斗场景立标定调并实机落地（Phase 1 已完成）→ 随后全面重做局外场景（Phase 2 待按批推进）**。

---

## 一、全游戏视觉定调规范（Style A Art Bible）

1. **色彩分层（冷底暖前景）**：
   - 远景/中景舞台采用青玉、松烟、碧波、金霞等明润仙侠冷中调，并配柔和天光气韵；
   - 前景灵宠、敌人与技能特效采用高饱和暖金/朱砂/翠灵/霜青厚涂高光与深褐暖墨描边，角色轮廓在任意章节背景上始终锐利跳脱。
2. **构图标准（局内 5v1 对决）**：
   - 上半舞台左半场（`x = 76..312`）：我方 5 只灵宠按交错 V 阵站位（后排微缩 0.90 营造纵深，前排 1.00 突出先锋），全部朝右；
   - 右半场（`x = 562`）：当波怪物/首领，朝左对峙；
   - 克制/抵抗胶囊移至左上天空安全区，行动倒计时徽章移至右上天空安全区，**零遮挡**五灵宠与怪物主体。

---

## 二、顶级 2D 多部件骨骼动画与体积特效管线（借鉴 `code_2` + `code_4` + `mori-rosa` 并升级）

| 层级 | 核心资产与脚本 | 技术标准 |
|---|---|---|
| **Tier 1：Spine 级多部件骨骼（重点灵宠/Boss）** | `tools/pet_rig_pipeline/cut_pet_rigs.py`<br>`PetRigCatalog.cs`<br>`PetRigView.cs` | 6~8 独立解剖分件（`torso/head/arm_front/arm_back/arm_bow/arm_draw/wing_near/wing_far/tail/scarf_back/scarf_front/leg_front/leg_back`）+ 关节枢轴同色柔边圆帽（±45° 零撕裂）+ 骨盆锚定 2D FK + 程序化自然眨眼 + 6 套专属 4-Beat 攻击编舞（蓄力 → 2 帧爆发释放 → 顿帧 → 缓冲回位） |
| **Tier 2：全图鉴活态兜底着色器** | `PetTowerSpriteBend.shader` | 尚未分件的其余灵宠/小怪自动启用接地脚锚呼吸微晃 + 轻剪切摇摆 + 保明度彩色受击闪光，保证 100% 角色零僵尸静止 |
| **FxUber 体积技能特效体系** | `tools/build_style_a_vfx.py`<br>`PetTowerFxUber.shader`<br>`FxUberPlayer.cs` | 16 帧（4×4）体积烈焰爆燃 / 玄冰晶裂 / 金雷斩击序列图 + 双通道无缝旋流噪波驱动的弧形剑气（UV 扫光）与龙息光束 + 旋转八卦仙阵 + 棋盘消珠到灵宠的灵力光束导流 |

### Phase 1 已实装清单（`v2.0.2`）
- **6 组多部件骨骼角色（41 张分件透明 PNG + 6 张全图兜底）**：
  - `pet_001` 裂甲铁犀（`MeleeCharge` 冲锋顶击，7 部件）
  - `pet_003` 青藤连弩手（`BowVolley` 抬弓拉弦齐射，7 部件）
  - `pet_006` 玄冰龙皇（`DragonBreath` 双翼悬停扇动 + 冰息光束，7 部件）
  - `pet_007` 炽羽火狐（`FireStormCast` 双丝带飘舞 + 烈焰甩尾 + 跃起施法，8 部件）
  - `pet_009` 磐石守卫（`EarthTwinSlam` 双巨拳高举砸地，6 部件）
  - `enemy_bamboo_tyrant_wood` / 首领兜底 竹甲巨魁（`BossClubSlam` 巨型狼牙棒劈砸，6 部件）
- **5 张五行战斗舞台升级至 `1280×720` Style A 仙侠品质**：
  - `battle_wood.jpg`（青玉竹桥仙庭全新底稿）、`battle_{water,metal,earth,fire}.jpg`（Real-ESRGAN Anime 4× 超分 + Style A 光照统调）
- **8 张体积特效与环境灵瓣纹理**（`Assets/Resources/Art/images/fx/`）
- **升级版实机演武对比视频**：`docs/battle-art-demos/styleA_顶级骨骼动画升级版_15s.mp4`

---

## 三、Phase 2 局外场景全面重做规划（下一阶段立即可推进）

待确认局内 `v2.0.2` 体验版实机效果后，按同一 Style A 国风仙侠标准逐场景升级局外体验：

1. **主城大厅 (`HomeView`)**：重绘青玉云台仙峰主城背景 + 活态 `PetRigView` 展示当前队长/出战五宠呼吸眨眼 + 仙雾/流光/灵塔浮光 Shader 特效 + 玉金雕花功能入口。
2. **灵宠召唤/抽卡 (`GachaView`)**：重做仙坛灵蛋孵化动画（八卦金阵 + `PetTowerFxUber` 破壳星爆 + SSR/UR 彩霞降临 + 登场多部件骨骼动作）。
3. **阵容编队 & 宠物详情 (`TeamView` / `PetDetailView`)**：详情页直接接入 `PetRigView` 活态预览（点击互动触发攻击动作）+ Style A 仙侠属性玉盘与强化流光特效。
4. **秘境 / 通天塔 / 图鉴 / 商店 (`RealmView` / `TowerView` / `CodexView` / `ShopView`)**：统一升级为 Style A 高清厚涂场景底图、玉金玻璃质感卡片与轻盈粒子氛围，同时按批次扩充热门 SR/SSR 灵宠的多部件骨骼分件库。
