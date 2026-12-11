#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
灵宠消消塔 Unity 微信小游戏导出后自动补丁脚本：
  1. 清理 game.json 与目录中任何残留的 data-package（首包固定走 CloudBase CDN）；
  2. 调用工作室统一 Loading 封面合成器（game-skills/minigame-ui-ux/scripts/compose_loading_cover.py）
     基于 loading-cover.json 与团队可复用套件（官方 T/CADPA 8+ / 玉金进度槽 / 青墨暗场 / 菱纹饰线）
     合成 1080×1920 微信启动封面 images/background.jpg（含软著登记号、软著版本、证书号、48 字忠告与同步版本号），
     并逐像素对齐修补 game.js loadingPageConfig 与 8 秒防卡死揭幕兜底；
  3. 修补 WeChatWASM 导出后的 unity-sdk/utils.js（AuthSetting 透传保留 scope.userInfo）与 sdk.js（errno 透传）。

用法：
  /usr/bin/python3 scripts/patch-unity-wx-export.py [<unity_project_root>]
"""
from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path


def resolve_studio_compositor(unity_root: Path) -> Path:
    candidates = [
        Path.home() / ".gemini/config/plugins/game-skills/skills/minigame-ui-ux/scripts/compose_loading_cover.py",
        Path.home() / ".cursor/skills/minigame-ui-ux/scripts/compose_loading_cover.py",
        unity_root.parent.parent / "game-skills/skills/10-dev/02-engine/minigame-ui-ux/scripts/compose_loading_cover.py",
    ]
    env_root = os.environ.get("DEV_SKILL_ROOT")
    if env_root:
        candidates.insert(0, Path(env_root) / "skills/10-dev/02-engine/minigame-ui-ux/scripts/compose_loading_cover.py")
    for p in candidates:
        if p.exists():
            return p.resolve()
    raise FileNotFoundError(f"未找到工作室统一 Loading 合成脚本 compose_loading_cover.py，已检查: {[str(c) for c in candidates]}")


def drop_data_subpackage(unity_root: Path) -> None:
    game_json = unity_root / "wechat-minigame/minigame/game.json"
    if not game_json.exists():
        return
    data = json.loads(game_json.read_text(encoding="utf-8"))
    if isinstance(data.get("subpackages"), list):
        data["subpackages"] = [x for x in data["subpackages"] if x.get("name") != "data-package"]
    if isinstance(data.get("parallelPreloadSubpackages"), list):
        data["parallelPreloadSubpackages"] = [x for x in data["parallelPreloadSubpackages"] if x.get("name") != "data-package"]
    game_json.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    pack = unity_root / "wechat-minigame/minigame/data-package"
    if pack.exists():
        shutil.rmtree(pack)
    print("已清理 data-package，首包固定走 CDN")


def compose_cover_and_patch_game_js(unity_root: Path) -> None:
    config_path = unity_root / "loading-cover.json"
    if not config_path.exists():
        raise FileNotFoundError(f"缺少统一 Loading 配置文件: {config_path}")
    compositor = resolve_studio_compositor(unity_root)
    py = "/usr/bin/python3" if Path("/usr/bin/python3").exists() else sys.executable
    cmd = [py, str(compositor), "--config", str(config_path), "--base-dir", str(unity_root)]
    proc = subprocess.run(cmd, check=False, capture_output=True, text=True)
    if proc.stdout:
        print(proc.stdout.strip())
    if proc.returncode != 0:
        raise RuntimeError(f"统一 Loading 封面合成失败 (exit {proc.returncode}): {proc.stderr}")


def patch_unity_sdk(unity_root: Path) -> None:
    sdk_dir = unity_root / "wechat-minigame/minigame/unity-sdk"
    utils_js = sdk_dir / "utils.js"
    sdk_js = sdk_dir / "sdk.js"

    if utils_js.exists():
        src = utils_js.read_text(encoding="utf-8")
        if "if (type === 'AuthSetting') {" not in src:
            anchor = "    const conf = ResType[type];"
            if anchor in src:
                patch = "    if (type === 'AuthSetting') {\n        return data;\n    }\n" + anchor
                utils_js.write_text(src.replace(anchor, patch, 1), encoding="utf-8")
                print("已修补 unity-sdk/utils.js（透传 AuthSetting 权限键）")

    if sdk_js.exists():
        src = sdk_js.read_text(encoding="utf-8")
        changed = False
        if "lowerFunctionName === 'getGameClubData'" not in src:
            anchor = "        // specialJS"
            if anchor in src:
                club_patch = (
                    anchor
                    + "\n        if (lowerFunctionName === 'getGameClubData' && Array.isArray(config.dataTypeList)) {\n"
                    "            config.dataTypeList = config.dataTypeList.map((item) => {\n"
                    "                if (item && (item.subKey === null || item.subKey === '')) {\n"
                    "                    return { type: item.type };\n"
                    "                }\n"
                    "                return item;\n"
                    "            });\n"
                    "        }"
                )
                src = src.replace(anchor, club_patch, 1)
                changed = True

        if "res.errno !== undefined ? res.errno : res.errCode" not in src:
            fail_anchor = "            fail(res) {\n                formatResponse(failType, res);"
            if fail_anchor in src:
                fail_patch = (
                    "            fail(res) {\n"
                    "                if (res && typeof res === 'object') {\n"
                    "                    const errCode = res.errno !== undefined ? res.errno : res.errCode;\n"
                    "                    if (errCode !== undefined && typeof res.errMsg === 'string' && !res.errMsg.includes('errno')) {\n"
                    "                        res.errMsg = `${res.errMsg} (errno ${errCode})`;\n"
                    "                    }\n"
                    "                }\n"
                    "                formatResponse(failType, res);"
                )
                src = src.replace(fail_anchor, fail_patch, 1)
                changed = True

        if changed:
            sdk_js.write_text(src, encoding="utf-8")
            print("已修补 unity-sdk/sdk.js（errno 透传 + getGameClubData 参数清洗）")


def patch_unity_namespace_cache(unity_root: Path) -> None:
    ns_path = unity_root / "wechat-minigame/minigame/unity-namespace.js"
    if not ns_path.exists():
        return
    src = ns_path.read_text(encoding="utf-8")
    updated = src

    # 1. 确保 assets_cdn（全量灵宠立绘/头像/敌方图包）命中微信真机 200MB 本地闪存缓存，不再每次冷启动重复联网下载
    id_pattern = re.compile(r"const\s+cacheableFileIdentifier\s*=\s*\[([^\]]*)\];")
    m = id_pattern.search(updated)
    if m and '"assets_cdn"' not in m.group(1) and "'assets_cdn'" not in m.group(1):
        inner = m.group(1).strip()
        new_inner = f'{inner}, "assets_cdn"' if inner else '"StreamingAssets", "assets_cdn"'
        updated = updated[: m.start()] + f"const cacheableFileIdentifier = [{new_inner}];" + updated[m.end() :]

    # 2. 对带稳定内容版本号（如 ?v=290）的 CDN URL 去查询串后再做路径与后缀匹配，防止查询参数干扰缓存判定
    old_match_block = (
        "    if (cacheableFileIdentifier.some(identifier => path.includes(identifier)\n"
        "        && excludeFileIdentifier.every(excludeIdentifier => !path.includes(excludeIdentifier)))) {"
    )
    new_match_block = (
        "    const cleanPath = typeof path === 'string' ? path.split('?')[0] : '';\n"
        "    if (cacheableFileIdentifier.some(identifier => cleanPath.includes(identifier)\n"
        "        && excludeFileIdentifier.every(excludeIdentifier => !cleanPath.includes(excludeIdentifier)))) {"
    )
    if old_match_block in updated:
        updated = updated.replace(old_match_block, new_match_block, 1)

    # 3. 清理本机局域网调试 bootConfig，避免真机尝试连内网 player-connection-ip
    updated = re.sub(r"bootConfig:\s*'player-connection-ip=[^']*'", "bootConfig: ''", updated)

    # 4. 开发者工具淘汰线须明显大于当前首包体积（~52MB），防止 DevTools 拒绝缓存首包卡死在「初始化中」
    updated = re.sub(r"unityNamespace\.maxStorage\s*=\s*64\s*;", "unityNamespace.maxStorage = 128;", updated)

    if updated != src:
        ns_path.write_text(updated, encoding="utf-8")
        print("已修补 unity-namespace.js（开启 assets_cdn 真机本地闪存缓存 + DevTools maxStorage=128 + 清理调试 bootConfig）")


def patch_project_config(unity_root: Path) -> None:
    cfg_path = unity_root / "wechat-minigame/minigame/project.config.json"
    if not cfg_path.exists():
        return
    data = json.loads(cfg_path.read_text(encoding="utf-8"))
    setting = data.setdefault("setting", {})
    changed = False
    for key in ("ignoreUploadUnusedFiles", "ignoreDevUnusedFiles"):
        if setting.get(key) is not False:
            setting[key] = False
            changed = True
    if changed:
        cfg_path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print("已修补 project.config.json（显式关闭 ignoreUploadUnusedFiles/ignoreDevUnusedFiles，防止动态 WASM 分包被误裁剪）")


def main() -> int:
    if len(sys.argv) > 1:
        unity_root = Path(sys.argv[1]).resolve()
    else:
        unity_root = (Path(__file__).resolve().parents[1] / "unity").resolve()
    drop_data_subpackage(unity_root)
    compose_cover_and_patch_game_js(unity_root)
    patch_unity_sdk(unity_root)
    patch_unity_namespace_cache(unity_root)
    patch_project_config(unity_root)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
