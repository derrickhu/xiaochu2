# 灵宠消消塔 2（xiaochu2）

转珠消除 + 灵宠养成跨端小游戏（**纯 Unity / 团结引擎 2022.3 LTS** 单代码库，支持微信小游戏等平台）。

> 历史 PixiJS 7 版本已完整归档至 Git Tag `archive/pixi-final`，主分支已全面切换为纯 Unity 工程。

## 常用命令（零 npm 外部依赖，仅需 Node.js）

```bash
npm run unity:verify          # 编译全部 9 个 C# 程序集 + 运行 EditMode NUnit 单测 + 校验 Main.unity
npm run unity:audit-ui        # 4 层 TDD UI/美学双分辨率自动审计（9:16 + 19.5:9 安全区）
npm run unity:rebuild-fonts   # 扫描全仓文案并重建 3 套免费商用 OFL 子集字库（0 缺字）
npm run unity:upload-wx-cdn:dry  # 预检微信首包 / StreamingAssets / Style A CDN 增量清单
npm run unity:release-wx -- --desc "本轮迭代说明"  # 同步版本号 → 影子工程导出微信 → 增量传 CDN → HTTP v2 自动上传
```

## 目录结构

```text
├── unity/                             # 团结 / Unity 2022.3 LTS 主工程（单一代码与资产真源）
│   ├── Assets/
│   │   ├── Resources/Data/balance.json  # 全量游戏数值表单一真源（灵宠/技能/关卡/秘境/通天塔/商店/签到）
│   │   ├── Resources/Art/               # 首包美术、音频、3 套 OFL 子集字体与战斗数字/连击图集
│   │   ├── ArtCdn/                      # 按需走 CloudBase CDN 的灵宠全身立绘、头像与场景背景
│   │   ├── Scripts/                     # Core / Data / Formulas / Gameplay / Platform / UI / Editor
│   │   └── Tests/EditMode/              # NUnit 单元测试（公式/盘面/战斗/局外/存档/平台/UI）
│   ├── Packages/manifest.json           # UPM 依赖（含统一底座包 com.gp.publish-sdk）
│   └── loading-cover.json               # 1080×1920 微信启动封面与进度条合成配置
├── cloudfunctions/petTower-api/       # CloudBase 线上云函数（云存档同步、通天塔排行榜）
├── cloudbaserc.json                   # CloudBase 环境配置
├── scripts/                           # Unity 验证、UI 审计、微信影子导出/补丁/CDN/发版与程序化 UI 生成脚本
├── tools/                             # 字体子集、VFX/珠子/音效/纸娃娃生成流水线
└── docs/                              # 策划、数值、技术架构、美术规范与验收报告
```

## 数值与发版工作流

1. **数值调整**：直接编辑 `unity/Assets/Resources/Data/balance.json`，运行 `npm run unity:verify` 校验 NUnit 单测通过。
2. **新增文案**：若引入生僻字，执行 `npm run unity:rebuild-fonts` 更新子集字体并校验 `missing=0`。
3. **微信发版**：执行 `npm run unity:release-wx -- --desc "..."`（影子目录构建，无需关闭已打开的团结 GUI 编辑器）。
