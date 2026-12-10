# Game Product Context: 灵宠消消塔2（xiaochu2）

> Last updated: 2026-12-10
> Owner: Producer / Game Skills Studio

## 1. Identity

- **Project / Codebase**: `xiaochu2`（纯 Unity / 团结引擎 2022.3 LTS，`unity/`）
- **Game Title**: `灵宠消消塔2`（微信）/ `灵宠消消塔`（抖音），英文标识 `PetTower2`
- **Engine & Render**: Unity/Tuanjie WebGL 2D uGUI + 9:16 竖屏标准（`1080×1920` Width-First + 动态安全区/微信胶囊避让），`com.gp.publish-sdk` 统一底座
- **Target Platforms & Channels**:
  - 微信小游戏（主阵地，默认自动发体验版）：AppID `wx53b03390106eff65`
  - 抖音小游戏（按需独立发版，非默认）：AppID `tt64d6126bfab7cc5502`
  - 共享唯一 CDN 根路径：`https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/assets_cdn/`（CloudBase `rosa-env-d7grf78r5dbd37323`）
- **Current Stage**: Soft-Launch / 微信体验版高质量打磨收口（`v2.31.x`）
- **Compliance & Filing**:
  - 软著登记号：`2026SR0617816`（著作权人：深圳幸运呱科技有限公司）
  - 适龄提示：`8+`（加载页与首页合规展示）
  - 版号 / 商业化红线：无版号纯 IAA（零内购 IAP，所有激励均经广告/玩法产出）
  - 微信隐私协议网关（`WxPrivacyGate`）与抖音隐私声明已接入

## 2. Core Gameplay & Creative Hooks

- **Core Loop (30s)**: 自由拉珠连消（支持 6×5 标准盘与 7×6 天元大盘）→ 触发五行克制、5 大形状反制（L/十字/心纵/3×3 贯通/双体）与灵耀增伤珠升空灌注 → 双队长协同倍率与宠栏实时伤害滚涨 → 10+ Combo「天元破界」全屏特写终结 → 通关掉落灵宠碎片/灵玉养成百宠冲塔。
- **Differentiated Selling Points（对标并超越《智龙迷城 / 自动迷城》）**:
  1. **国风青玉鎏金美学 + 60fps Live2D 骨骼活体灵宠**：100 只五行灵宠、64 条声学分层 BGM/SFX、零塑料感国风仙侠画风。
  2. **极简深策略体验**：双队长协同 + 编队一键流派配队 + 排行榜「一键抄作业」+ 魔神降临限时本/竞速榜 + 零体力转珠练习沙盒。
  3. **多形态长线玩法**：16 章 128 关主线 + 精英试炼 + 五行秘境 + 通天塔肉鸽祝福 + 魔神降临（3 大觉醒 UR 魔神）。
- **Top 3 UA / Storefront Hooks**:
  1. **一笔拖出 10+ 连天元破界核爆**（3 秒视觉奇观 + 宠栏数字暴涨 + 全屏终结特写）。
  2. **零氪百宠收集 + 7×6 天元大盘爽消**（低门槛上手，无内购纯看广告领福利）。
  3. **一秒抄榜首阵容反杀强敌 Boss**（策略破盾/破暗黑/反制先制机制爽点）。
- **First 3-Minute Promise**: 30 秒内进 1-1 完成首轮自由拖珠连消与克制爆伤，首战解锁新灵宠编队上阵，3 分钟内体验主动技能爆发与主线推图正反馈。

## 3. Target Audience & Competitors

- **Primary Audience**: 20–42 岁微信/抖音小游戏泛策略与消除养成玩家（喜爱三消/转珠连击爽感、碎片化单手竖屏养成、零氪爽游体验）。
- **Benchmark Comps**:
  - 《智龙迷城（Puzzle & Dragons）》/《自动迷城》— 转珠手感、7×6 盘面、双队长与特殊珠生态标杆
  - 微信小游戏头部策略消除 + 轻养成 IAA 爆款 — 留存节奏、广告变现与社交裂变标杆
- **Visual / Tone Keywords**: 国风仙侠、青玉鎏金、宣纸卷轴、清透对比度、爽快打击感。

## 4. Monetization & North Star KPIs

- **Monetization Model**: Pure IAA（纯广告变现，严禁任何内购 IAP）
- **Core IAA Placements**: 战败原地复活（3 珠回满，每日 3 次）、胜利双倍战利品、体力/灵宠币补给、免费灵宠召唤/秘境加次、离线挂机双倍（全部走微信 `multiton:true` + 防重入互斥 + `isEnded` 验奖）。
- **Current Telemetry Baseline**: 接入 `com.gp.publish-sdk` 经分埋点与 `game-analysis` 后台；线上放量期实时基线 `[待确认]`。
- **North Star Targets（放量验证口径，待投放实测校准）**:
  - D1 / D7 留存目标：`[待确认]`（参考品类标杆：D1 ≥ 35%，D7 ≥ 12%）
  - 人均日看广告次数 / eCPM / ARPDAU：`[待确认]`
  - 微信 180 天激励计划 / 买量 ROI：`[待确认]`

## 5. Active Priorities & Constraints

- **Current Milestone (Milestone 7 — 8 维 32/32 零警告绿灯收口)**:
  - 消除五行秘境入场 21.8ms 帧尖峰至 60fps（≤16.6ms），保障双分辨率全部 144+ 屏均帧 ≤20ms；
  - 补齐实机 0.40s 战斗舞台动画活力校验、标准 NUnit 3 XML 单测硬门禁、共享产品上下文与 L4 玩家 6 维体验评审；
  - 签发 8 维 32/32 零 P0/零 P1/零 P2 `docs/release-greenlight.json` 并推送微信体验版。
- **Hard Constraints**:
  - 严格纯 IAA，不接入任何支付/内购弹窗；
  - 默认自动仅发微信体验版（`--platform wx`），抖音（`--platform dy`）仅在负责人明确指令时触发；
  - 全渠道共用一套 CDN（`scripts/upload-unity-cdn.mjs`），严禁按渠道拆包复制；
  - 所有上线提审与全量发布操作必须由负责人手动触发，自动化止步于体验版（`trial_uploaded`）。
- **Open Risks**:
  - 真机放量前需通过微信小游戏实测验证中低端安卓/iOS 微信内存峰值与广告 eCPM 表现；
  - 后续可基于 `gameplay-promo-pipeline` 与 `ua-creative-factory` 批量产出实机推广图、15s 买量短片与分享卡片。
