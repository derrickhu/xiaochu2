# 灵宠消消塔 2 · 抖音小游戏 Unity 发版管线指南

## 1. 抖音渠道核心配置（已实测对齐线上）

| 项目 | 正式配置值 | 说明 |
|---|---|---|
| 抖音 AppID | `tt64d6126bfab7cc5502` | 小游戏名称：`灵宠消消塔` |
| 存档与榜单命名空间 | `petTower_tt`（后端 `platform="dy"`） | 与微信 `petTower` 彻底隔离，防串档 |
| 云开发鉴权 | `publish-auth` & `petTower-api` | 线上已配好抖音 `jscode2session` 凭证 |
| 激励视频广告位 | `36c73jd3mll124aei6` | 位于 `balance.json` `cloud.adUnits.douyin.rewarded`，单例复用不传 `multiton` |
| 插屏广告位 | `1efbornvxlm12dj416` | 冷启 30s 保护 + 60s 冷却 |
| 订阅消息模板 | `MSG21693700137187665271759876409609` 等 2 条 | 位于 `balance.json` `cloud.subscribeTemplates.douyin` |
| 全渠道共享 CDN 根路径 | `https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx` | 严格遵循 One Game = One CDN：微信 `.bin.txt` 与抖音 `.bin.br` 按内容 MD5 文件名天然共存，大资源只传一份 |

## 2. 抖音专属功能适配清单

- **彻底移除微信游戏圈**：抖音端首页右翼不显示「游戏圈」，`ModalOverlays.Show(OverlayKind.GameClub)` 额外 fail-closed 拦截，`GameBootstrap` 跳过 `GameClubWatcher` 与微信 `WxPrivacyGate`。
- **首页右翼原生置换「侧边栏」+「桌面」**：左翼固定 4 枚（排行/签到/日常/加速），右翼置换为（商店/限时礼包/侧边栏/桌面），左右对称零挤底。
- **抖音侧边栏官方审核强合规**：
  - 入口显隐先走 `tt.checkScene({ scene: 'sidebar' })` 探测宿主能力；
  - 领奖判据严格要求 `scene === '021036' && launch_from === 'homepage' && location === 'sidebar_card'`；
  - 弹窗挂载 `HostForegroundRefresher`，玩家从抖音侧边栏卡片返游触发 `tt.onShow` 后当场自动切换为「立即领取 ×30 灵玉」。
- **添加到桌面（Android + iOS 双端全开 + `21500` 手势兜底 + 首次 `+30 灵玉`）**：
  - 遵循抖音基础库 `>= 2.46.0` 双端能力，移除旧版 `!isIos` 限制，Android 与 iPhone 真机均按 `typeof tt.addShortcut === 'function'` 动态开放首页右翼「桌面」入口与红点；
  - 初始化与 `tt.onShow` 自动调 `tt.checkShortcut` 同步状态；内置抖音错误码 `21500`（`must be invoked by user gesture`）的 `tt.onTouchEnd` 单次同步手势兜底；首次添加成功（或已添加后领奖）发放 `+30 灵玉`。
- **原生录屏分享「拍抖音领灵玉」（`tt.getGameRecorderManager()`）**：
  - 进战斗自动启动录屏（最长 120s），宠物施放技能自动打高光点 `recordClip([2,1])`，战斗右上角提供紧凑 `● 录屏` 指示/启停胶囊；
  - 胜利/失败结算页右上角展示「拍抖音 +50」芯片，**严格由玩家点击触发** `tt.shareAppMessage({ channel: 'video', extra: { videoPath, videoTopics } })`（校验时长 `>= 3s`，严禁静默强制发视频），每日首次分享发放 `+50 灵玉`。
- **零启动调试白框**：导出强制关闭 `development` / `profiling`，`patch-unity-dy-export.py` 清空 `unity-namespace.js` 中的 `bootConfig` (`player-connection-ip`) 并在 `game.js` 头部注入 `__xc2PerfModalGuard`（兼容 iOS JSC `Object.defineProperty`），精准拦截 `UnityPlugin` 测试通道弹出的 `wasm编译耗时 / callMain耗时 / 总加载耗时` 白框转为 `console.info`，100% 透传真实报错与业务弹窗。
- **音频、分享、剪贴板、安全区与好友榜**：
  - BGM 走 `tt.createInnerAudioContext()` 流式播 CDN 曲目（零 WASM 内存峰值，支持广告静音与切后台自动暂停/恢复）；
  - 顶部胶囊安全区读取 `tt.getMenuButtonBoundingClientRect()` × `pixelRatio`；
  - 通天塔成绩同步上报抖音原生 `tt.setImRankData`；
  - 个人中心与排行榜所有「微信」字样均已改为动态 `PlatformService.HostDisplayName`（抖音端显示「同步抖音头像 / 抖音名片」）。

## 3. 零手工准备的自动化影子导出机制

借助团结引擎 2022.3 内置的 `MiniGame` 编译引擎 + 字节跳动官方 `com.bytedance.starksdk` (TTSDK) 自动缓存 + 字节官方 `tmg` CLI，本机**无需额外安装 WebGLSupport 或手工下载插件**：

1. **自动嵌入式挂载官方字节 TTSDK**：`release-unity-dy.mjs` 自动复用 `~/.config/minigame-export/sdks/com.bytedance.starksdk-*`（缺失时自动调用工作室 `ensure_ttsdk.mjs` 从字节官方接口拉取最新 stable 版），并以嵌入式包 `Packages/com.bytedance.ttsdk` 挂载到影子工程（绕过团结 `WeixinMiniGame` 子平台对 `com.bytedance.starksdk` 包名的过滤）。
2. **微信/抖音双 SDK 物理隔离**：影子目录 `/tmp/xc2_dy_shadow` 自动剔除 `Packages/com.qq.weixin.minigame` 与 `Assets/WX-WASM-SDK-V2`，注入 `Packages/com.bytedance.ttsdk` 与 `DOUYIN_MINIGAME` 宏，全程不关已打开的团结 GUI 编辑器，并自动由 `scripts/patch-unity-dy-export.py` 补全 `tt-minigame/{project.config.json,game.json,game.js}`（屏蔽 8.8 MB `webgl.symbols.json`、**保留 `game.json` 的 `data-package` 声明与 0KB 空 `data-package/game.js` + `loadDataPackageFromSubpackage: true` + 带尾斜杠 `DATA_CDN`** 以满足字节 `UnityPlugin 4.46.0` 的 `data-package -> DATA_CDN` 回退契约、`usePrivacyCheck: true`、1080×1920 封面进度条坐标对齐与 `GameGlobal.hideLoadingPage`）。
3. **单一共享 CDN + 无代理冲突直传抖音开放平台**：`scripts/upload-unity-cdn.mjs` 统一增量同步微信/抖音 MD5 首包与公共大资源至 `petTower/unity_wx/` + `petTower/assets_cdn/`（One Game = One CDN）；`upload-dy.mjs` 自动剔除本地代理变量，先验证对应 MD5 `.bin.br` 首包 CDN 返回 HTTP 200，再调用 `tmg upload` 直传抖音开放平台并产出扫码二维码（`tmp/release_gate/douyin_upload_qr.png`）。

## 4. 一键命令速查

```bash
# 1) 1 秒体检本机抖音发版环境（检查团结 MiniGame / TTSDK / COS 凭证 / tmg 登录态）
npm run unity:check-dy

# 2) 2 秒执行 4 层真机等价导出自测门禁（.jslib 链接 + 包结构契约/白框拦截 + 真 WASM 编译与 100% ABI 对齐 + 36 个桥接含录屏/21500/iOS 实跑 + CDN 200）
npm run unity:verify-dy

# 3) 一条龙抖音发版（.jslib 预检 → 影子目录隔离导出 → 统一传共享 CDN → 4 层自测门禁阻断坏包 → tmg 自动上传）
npm run unity:release-dy -- --ver 2.20.0 --desc "抖音首版：侧边栏+桌面+全榜"

# 4) 仅导出 + 传共享 CDN（不上传开放平台），并用抖音开发者工具打开真机预览
npm run unity:export-dy -- --ver 2.20.0
node scripts/upload-dy.mjs --open-ide

# 5) C# 11 程序集编译 + .jslib 链接门禁（含无微信 SDK 纯净 DOUYIN_MINIGAME 目标）
npm run unity:verify
```
