---
name: xiaochu2-dev
description: >-
  Develop, debug, and ship xiaochu2 (灵宠消消塔2) pure-Unity minigame. Use when
  editing xiaochu2/unity scripts, assets, balance.json, UI, GM tools, or running
  local verification and WeChat shadow-export releases.
---

# xiaochu2 纯 Unity 开发与发版

## 改完必验证（强制）

在 `xiaochu2/` 内完成任何**源码、资源、数值或配置**改动后，Agent **必须在本轮对话内实际执行**验证命令：

```bash
cd xiaochu2 && npm run unity:verify
```

- 编译全部 9 个 C# 程序集（含统一底座包 `com.gp.publish-sdk`）、运行 EditMode NUnit 单测、并校验 `Main.unity` 0 Missing Script。
- **验证失败须先修复再继续**，不得留下 broken 代码。

## 常用命令

| 场景 | 命令 |
|---|---|
| 编译 + 全量 NUnit 单测 | `npm run unity:verify` |
| UI 双分辨率 TDD 审美审计 | `npm run unity:audit-ui` |
| 新增文案重建 OFL 子集字库 | `npm run unity:rebuild-fonts` |
| 微信 CDN 增量上传预检 | `npm run unity:upload-wx-cdn:dry` |
| 微信影子导出 + CDN + 自动上传体验版 | `npm run unity:release-wx -- --desc "<说明>"`（无需关闭已打开的团结 GUI） |

## 项目路径速查

| 区域 | 路径 |
|---|---|
| Unity 主工程 | `xiaochu2/unity/` |
| 数值表单一真源 | `unity/Assets/Resources/Data/balance.json` |
| 统一资源加载器 | `unity/Assets/Scripts/Core/AssetLoader.cs` |
| 战斗视图 | `unity/Assets/Scripts/UI/Battle/` |
| 平台与统一底座接入 | `unity/Assets/Scripts/Platform/PlatformService.cs` + `com.gp.publish-sdk` |
| 云函数后端 | `cloudfunctions/petTower-api/` |
