# xiaochu2 Unity（团结 2022.3.62t16）重构架构与后端兼容规范

> 分支：`feat/unity-port`  
> 目标引擎：团结引擎 `2022.3.62t16`（首发 `WeixinMiniGame` + `MacStandalone` 预览，代码保留 `wx/dy/tap/hw/ks/anon` 多平台隔离抽象）  
> 核心红线：**线上完全后端兼容（零坏档、零双账号、零榜单/经分断链）**

---

## 1. 仓库目录策略

采用同仓并存结构，保留原 PixiJS 线上代码与资源作为单一真源与验收基线：

```text
xiaochu2/
├── src/                      # 原 PixiJS 线上源码（balance/ 为数值真源）
├── minigame/                 # 共享底稿资源（含 Git LFS CDN 底稿）
├── cloudfunctions/petTower-api/  # 线上后端云函数（完全复用，不做破坏性修改）
├── scripts/
│   ├── export-unity-balance.mjs  # 从 src/balance + src/formulas 导出 balance.json 与黄金验算向量
│   └── sync-unity-assets.mjs     # 按首包(Resources/Art) / CDN(ArtCdn) 分层同步美术/音频/字体
└── unity/                    # 团结 2022.3.62t16 工程
    ├── Assets/
    │   ├── Resources/
    │   │   ├── Data/         # balance.json, formula_vectors.json
    │   │   └── Art/          # 首包 UI/棋盘/珠子/框体/短 SFX/字体
    │   ├── ArtCdn/           # 大立绘/场景底图/BGM（ASTC 4x4 原尺寸质量 100，按需装卸或直连 CDN）
    │   ├── Scenes/           # Main.unity（纯代码构建 9:16 竖屏底座 + 全场景路由）
    │   ├── Scripts/
    │   │   ├── Core/         # PortraitViewport(9:16)、PlatformService、AssetLoader、AudioManager
    │   │   ├── Backend/      # CloudConfig、BackendService、PersistService、CloudSyncManager、RankCloud、AnalyticsService
    │   │   ├── Data/         # BalanceDatabase、SaveData(v10 完整无损)、PlayerData
    │   │   ├── Gameplay/     # BoardModel、Formulas、SkillEngine、BattleStatus、BattleController
    │   │   ├── UI/           # Boot/Loading、Title(章节地图)、Team(编队)、Battle(6×5转珠战斗)、公共组件
    │   │   └── Editor/       # ArtImporter(ASTC 4x4)、SceneSetup、WxMiniGameBuild
    │   └── Tests/EditMode/   # NUnit 自动化测试（后端契约 / v10 存档迁移 / 公式黄金向量 / 棋盘与战斗）
    ├── Packages/manifest.json
    └── ProjectSettings/
```

---

## 2. 线上 100% 后端兼容契约（严禁偏离）

### 2.1 接口与鉴权（`cloudfunctions/petTower-api`）

- Base URL：`https://rosa-env-d7grf78r5dbd37323.service.tcloudbase.com`
- 挂载前缀：`/petTower-api`
- 路由清单：
  - `POST /petTower-api/login` — 入参 `{ platform, code | playerId | anonId }`；返回 `{ ok: true, data: { token, userId, platform, gameKey, baseGameKey, expiresAt, ttlSec } }`
  - `POST /petTower-api/save/pull` — Header `Authorization: Bearer <token>`；返回 `{ ok: true, data: { userId, platform, exists, schemaVersion, updatedAt, payload, payloadKeys, clientFingerprint } }`
  - `POST /petTower-api/save/push` — 入参 `{ schemaVersion: 1, updatedAt, baseRemoteUpdatedAt, clientFingerprint, payload: { [SAVE_KEY]: "<raw JSON>" }, rankProfile? }`；409 `STALE_UPDATE` 时下行覆盖 `data.remote`
  - `POST /petTower-api/rank/tower` — 入参 `{ limit: 10 }`；返回 `{ items, self }`
  - `POST /petTower-api/rank/tower/report` — 入参 `{ floor, name, avatarUrl }`
  - `POST /analytics-ingest/track` — 批量上报 `{ batch: [ EventEnvelope ] }`，`game_key` 恒为 `petTower`（基础名，非 scoped key）

### 2.2 平台隔离与本地 Storage Key

| 平台 | `BackendPlatformCode` | `ScopedGameKey` | 存档 Key (`SAVE_KEY`) | 令牌 Key | 元信息 Key |
| :--- | :--- | :--- | :--- | :--- | :--- |
| 微信 | `wx` | `petTower` | `petTower_save_v2` | `petTower_token` | `petTower_cloud_meta` |
| 抖音 | `dy` | `petTower_tt` | `petTower_tt_save_v2` | `petTower_tt_token` | `petTower_tt_cloud_meta` |
| TapTap | `tap` | `petTower_tap` | `petTower_tap_save_v2` | `petTower_tap_token` | `petTower_tap_cloud_meta` |
| 华为 | `hw` | `petTower_hw` | `petTower_hw_save_v2` | `petTower_hw_token` | `petTower_hw_cloud_meta` |
| 快手 | `ks` | `petTower_ks` | `petTower_ks_save_v2` | `petTower_ks_token` | `petTower_ks_cloud_meta` |
| 匿名/桌面 | `anon` | `petTower` | `petTower_save_v2` | `petTower_token` | `petTower_cloud_meta` |

- 仅 `SAVE_KEY` 进入云同步 `allowlist`；`token` / `anon_id` / `cloud_meta` / 音量设置只存本地。
- 存档使用 `Newtonsoft.Json` 序列化，**保留 `[JsonExtensionData]`**，确保跨客户端往返时任何未知或阶段 2 扩展字段零丢失；并完整实现 v1→v10 迁移（`CREATURE_ID_MIGRATION`、`STAGE_STAR_MIGRATION`、`skinAdWatched` 凑满补发、`veteran` 教学豁免、`featureNoticeSeed` 解锁通告种子）。
- 启动同步顺序严格执行：`Prewarm → AwaitStartupSync → SetAnalyticsUserId → PlayerData.Load → SceneSwitch → TrackSessionStart`；拉云超时/失败进 `cacheOnly` 禁止上行；账号切换先 `ClearLocalForAccountSwitch` 再 pull。

---

## 3. 分阶段交付计划

### 阶段 1（本轮落地）
1. 数值与资产自动同步脚本（`export-unity-balance` + `sync-unity-assets`），导出黄金公式向量供 NUnit 零误差校验。
2. 团结 2022.3.62t16 工程底座：9:16 竖屏 `PortraitViewport`、`WeixinMiniGame` 配置（`activeSubplatform: 1`、`WX.InitSDK` 桩/桥接、`ArtImporter` ASTC 4x4 质量 100）。
3. 100% 兼容后端层：`BackendService`、`PersistService`（含主备双槽防坏档）、`CloudSyncManager`、`RankCloudService`、`AnalyticsService`、`SaveData` v10 完整模型与迁移。
4. 纯 C# 玩法核心层：`BoardModel`（6×5 棋盘/封印/消周围解锁/十字行转珠）、`DamageFormula`/`GrowthFormula`/`TeamFormula`/`PassiveCombat`/`StarsFormula`/`EconomyOutput`、`SkillEngine`（全 30+ 技能效果）、`BattleStatusStore`、`BattleController`（多波/Boss 转阶段/硬闸门/新手保护/充能）。
5. 可玩闭环场景与 UI：`LoadingScreen` → `TitleScene`（16 章地图、8 节点路径、星数、选关弹框）→ `TeamScene`（5 槽站台、队长位、敌情克制卡、拥有列表、快速升级）→ `BattleScene`（完整 6×5 长拖转珠 12s 限时、连击、宠物充能与放技、敌人行动与意图、伤害飘字与震屏、胜负结算与自动落盘同步）+ 音频。
6. 团结无头编译检查（`-buildTarget WeixinMiniGame` 0 `error CS`）+ Unity EditMode NUnit 自动化测试全绿。

### 阶段 2（后续扩展）
- 补齐局外系统：召唤（`GachaScene`）、灵宠详情（`PetDetailScene`）、图鉴（`CodexScene`）、商店与外观（`ShopScene`）、五行秘境（`SecretRealmScene`）、通天塔完整 UI（`TowerScene` 含路径/灵机/传承）、签到/日常/排行/体力/设置/GM/激励视频真机位/新手气泡引导。
