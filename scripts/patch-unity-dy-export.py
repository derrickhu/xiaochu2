#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
灵宠消消塔 Unity 抖音小游戏导出后自动补丁脚本（精准定位 douyin-minigame/tt-minigame/）：
  1. 规范写入 tt-minigame/project.config.json（固定 AppID tt64d6126bfab7cc5502、项目名 灵宠消消塔、忽略 webgl.symbols.json 省 8.8MB）；
  2. 规范写入 tt-minigame/game.json（竖屏 portrait、隐藏状态栏、开启官方 usePrivacyCheck: true 隐私合规门，并强制保留空 data-package 分包占位）；
  3. 修补 tt-minigame/game.js：
       - 严格遵循字节 UnityPlugin 4.46.0 契约：保留 loadDataPackageFromSubpackage: true 与 0KB 空 data-package/game.js（UnityPlugin 必先 loadSubpackage('data-package')，检出无本地 .bin.br 后自动回退 DATA_CDN；删掉分包声明会触发真机 loadSubpackage:fail module not found）；
       - 统一 DATA_CDN 指向全渠道共享 CDN 根路径且带尾斜杠（petTower/unity_wx/，兼容 DATA_CDN + dataFileSubPrefix + filename 拼接）；
       - 替换启动背景为 1080×1920 统一青绿山水封面 images/background.jpg（隐藏默认 unity_logo、启用 scaleMode.noBorder）；
       - 挂载 GameGlobal.hideLoadingPage 桥接方法供 Unity 首帧落屏揭幕；
  4. 同步分享图 share_default.jpg。

用法：
  /usr/bin/python3 scripts/patch-unity-dy-export.py [<unity_project_root>]
"""
from __future__ import annotations

import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

DOUYIN_APP_ID = "tt64d6126bfab7cc5502"
PROJECT_NAME = "灵宠消消塔"
LIB_VERSION = "3.19.0"
SHARED_CDN_URL = "https://726f-rosa-env-d7grf78r5dbd37323-1414200063.tcb.qcloud.la/petTower/unity_wx/"


def resolve_studio_compositor(unity_root: Path) -> Path | None:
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
    return None


def resolve_dy_minigame_dir(unity_root: Path) -> Path:
    base = unity_root / "douyin-minigame"
    for sub in ("tt-minigame", "minigame"):
        if (base / sub / "game.js").exists():
            return base / sub
    return base


def patch_project_config(out_dir: Path) -> None:
    cfg_path = out_dir / "project.config.json"
    cfg: dict = {}
    if cfg_path.exists():
        try:
            cfg = json.loads(cfg_path.read_text(encoding="utf-8"))
        except Exception:
            cfg = {}
    setting = cfg.get("setting") if isinstance(cfg.get("setting"), dict) else {}
    setting.setdefault("urlCheck", False)
    setting.setdefault("es6", False)
    setting.setdefault("postcss", False)
    setting.setdefault("minified", False)
    setting.setdefault("newFeature", True)
    cfg["setting"] = setting
    cfg["appid"] = DOUYIN_APP_ID
    cfg["projectname"] = PROJECT_NAME
    cfg["libVersion"] = cfg.get("libVersion") or LIB_VERSION

    pack_opts = cfg.get("packOptions") if isinstance(cfg.get("packOptions"), dict) else {}
    ignores = pack_opts.get("ignore") if isinstance(pack_opts.get("ignore"), list) else []
    needed_ignores = [
        {"type": "folder", "value": "native"},
        {"type": "folder", "value": "__MACOSX"},
        {"type": "file", "value": "webgl.symbols.json"},
    ]
    for item in needed_ignores:
        if not any(isinstance(x, dict) and x.get("value") == item["value"] for x in ignores):
            ignores.append(item)
    pack_opts["ignore"] = ignores
    cfg["packOptions"] = pack_opts

    cfg_path.write_text(json.dumps(cfg, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"已规范写入 {out_dir.name}/{cfg_path.name} (appid={DOUYIN_APP_ID}, 已忽略 webgl.symbols.json)")


def patch_game_json(out_dir: Path) -> None:
    gj_path = out_dir / "game.json"
    data: dict = {}
    if gj_path.exists():
        try:
            data = json.loads(gj_path.read_text(encoding="utf-8"))
        except Exception:
            data = {}
    data["deviceOrientation"] = "portrait"
    data["showStatusBar"] = False
    data["usePrivacyCheck"] = True
    net = data.get("networkTimeout") if isinstance(data.get("networkTimeout"), dict) else {}
    net.setdefault("request", 10000)
    net.setdefault("connectSocket", 10000)
    net.setdefault("uploadFile", 10000)
    net.setdefault("downloadFile", 10000)
    data["networkTimeout"] = net

    # 抖音 UnityPlugin 4.46.0 硬契约（见 TTSDK TTMiniGamePackageValidator.InspectDataPackage）：
    # game.json 必须声明 data-package -> data-package/ 且目录内含 0 字节 game.js（不含 .bin.br），
    # 真机 loadSubpackage('data-package') 成功后检出无本地数据文件，即自动回退 DATA_CDN 下载；
    # 若删除 data-package 分包声明，真机启动直接报 loadSubpackage:fail module not found！
    subpackages = data.get("subpackages") if isinstance(data.get("subpackages"), list) else []
    if not any(isinstance(x, dict) and x.get("name") == "wasmcode" for x in subpackages):
        subpackages.append({"name": "wasmcode", "root": "wasmcode/"})
    if not any(isinstance(x, dict) and x.get("name") == "data-package" for x in subpackages):
        subpackages.append({"name": "data-package", "root": "data-package/"})
    data["subpackages"] = subpackages
    gj_path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")

    pack = out_dir / "data-package"
    pack.mkdir(parents=True, exist_ok=True)
    # 清除残留在分包内的 .bin/.br 大文件（已由 CDN 承载），仅保留官方空入口 game.js
    for f in pack.iterdir():
        if f.is_file() and f.name != "game.js":
            f.unlink()
    stub_js = pack / "game.js"
    if not stub_js.exists():
        stub_js.write_text("", encoding="utf-8")
    print(f"已规范写入 {out_dir.name}/{gj_path.name} (portrait + usePrivacyCheck=true + 保留 0KB 空 data-package 分包以触发 DATA_CDN 回退)")


def sync_loading_cover_and_share(unity_root: Path, out_dir: Path) -> None:
    config_path = unity_root / "loading-cover.json"
    compositor = resolve_studio_compositor(unity_root)
    if config_path.exists() and compositor is not None:
        py = "/usr/bin/python3" if Path("/usr/bin/python3").exists() else sys.executable
        proc = subprocess.run(
            [py, str(compositor), "--config", str(config_path), "--base-dir", str(unity_root), "--skip-game-js"],
            check=False,
            capture_output=True,
            text=True,
        )
        if proc.stdout:
            print(proc.stdout.strip())
        if proc.returncode != 0:
            raise RuntimeError(f"统一 Loading 封面合成失败 (exit {proc.returncode}): {proc.stderr}")

    cover_src = unity_root / "Assets/Resources/Art/images/ui/loading/loading_cover.jpg"
    if cover_src.exists():
        dst = out_dir / "images" / "background.jpg"
        dst.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(cover_src, dst)
        for obsolete in ("background.png", "unity_logo.png"):
            p = out_dir / "images" / obsolete
            if p.exists():
                p.unlink()
        print(f"已同步抖音统一启动封面 -> {dst.relative_to(unity_root)}")

    share_src = unity_root / "Assets/Resources/Art/images/share/share_default.jpg"
    if share_src.exists():
        dst_share = out_dir / "images" / "share" / "share_default.jpg"
        dst_share.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(share_src, dst_share)
        print(f"已同步分享封面 -> {dst_share.relative_to(unity_root)}")


def patch_unity_namespace(out_dir: Path) -> None:
    ns_path = out_dir / "unity-namespace.js"
    if not ns_path.exists():
        return
    src = ns_path.read_text(encoding="utf-8")
    # 清除团结默认注入的本机局域网调试 bootConfig（如 player-connection-ip=192.168.x.x），防触发插件调试态或泄漏内网 IP
    patched = re.sub(r"bootConfig:\s*'[^']*'", "bootConfig: ''", src)
    patched = re.sub(r'bootConfig:\s*"[^"]*"', 'bootConfig: ""', patched)
    if patched != src:
        ns_path.write_text(patched, encoding="utf-8")
        print(f"已清理 {out_dir.name}/unity-namespace.js 调试 bootConfig")


def patch_game_js(out_dir: Path) -> None:
    game_js = out_dir / "game.js"
    if not game_js.exists():
        raise FileNotFoundError(f"缺少 {game_js}")
    src = game_js.read_text(encoding="utf-8")

    # 1. 遵循字节 TTSDK 6.9.8 + UnityPlugin 4.46.0 官方契约：
    #    保留 loadDataPackageFromSubpackage: true（走空 data-package -> 自动回退 DATA_CDN），
    #    DATA_CDN 固定带尾斜杠以兼容 DATA_CDN + dataFileSubPrefix + datafilename 拼接
    src = re.sub(r"loadDataPackageFromSubpackage:\s*false", "loadDataPackageFromSubpackage: true", src)
    src = re.sub(r'DATA_CDN:\s*"[^"]*"', f'DATA_CDN: "{SHARED_CDN_URL}"', src)

    # 2. 对齐统一 1080×1920 青绿山水启动封面（铺满无黑边、隐藏默认 Unity Logo、进度条落入设计槽位不遮挡底部版号与版本号）
    src = re.sub(r"scaleMode:\s*scaleMode\.default", "scaleMode: scaleMode.noBorder", src)
    src = re.sub(r"designWidth:\s*\d+", "designWidth: 720", src)
    src = re.sub(r"designHeight:\s*\d+", "designHeight: 1280", src)
    src = re.sub(r"visible:\s*true,\s*\n(\s*style:\s*\{\s*\n\s*width:\s*106)", r"visible: false,\n\1", src)
    src = src.replace("backgroundImage: 'images/background.png'", "backgroundImage: 'images/background.jpg'")
    src = src.replace("backgroundColor: '#ffffff'", "backgroundColor: '#E8B84E'")
    src = src.replace("color: '#ffffff'", "color: '#F5ECD6'")
    src = src.replace("completeText: '开始游戏'", "completeText: '进入灵兽世界'")
    # 精准对齐 loading-cover.json (720×1280): barBottom=246, barW=400, textBottom=271, textH=22
    src = re.sub(
        r"(textConfig:\s*\{[\s\S]*?style:\s*\{[\s\S]*?bottom:\s*)\d+(,\s*\n\s*height:\s*)\d+(,\s*\n\s*width:\s*)\d+(,[\s\S]*?fontSize:\s*)\d+",
        r"\g<1>271\g<2>22\g<3>400\g<4>15",
        src,
        count=1,
    )
    src = re.sub(
        r"(barConfig:\s*\{[\s\S]*?style:\s*\{[\s\S]*?width:\s*)\d+(,\s*\n\s*height:\s*)\d+(,[\s\S]*?bottom:\s*)\d+",
        r"\g<1>400\g<2>12\g<3>246",
        src,
        count=1,
    )

    # 3. 屏蔽字节 UnityPlugin 4.46.0 在测试/开发通道默认弹出的启动耗时诊断白框
    #    （兼容 iOS JSC 只读属性 defineProperty 兜底；仅精准过滤含「wasm编译耗时」+「callMain耗时/总加载耗时」的纯性能汇报窗，转为 console.info；真实报错弹窗与业务弹窗 100% 原样放行）
    perf_guard = (
        "(function(){try{"
        "var _wrapTarget=function(sdk){if(!sdk||typeof sdk.showModal!=='function'||sdk.__xc2PerfModalGuard)return;"
        "var _orig=sdk.showModal.bind(sdk);"
        "var _guarded=function(opts){"
        "var txt=String((opts&&opts.title)||'')+'\\n'+String((opts&&opts.content)||'');"
        "if(txt.indexOf('wasm编译耗时')>=0&&(txt.indexOf('callMain耗时')>=0||txt.indexOf('总加载耗时')>=0)){"
        "try{console.info('[UnityPlugin:perf]',txt.replace(/\\s+/g,' '));}catch(_){}"
        "if(opts&&typeof opts.success==='function'){try{opts.success({confirm:true,cancel:false});}catch(_){}}"
        "if(opts&&typeof opts.complete==='function'){try{opts.complete({confirm:true,cancel:false});}catch(_){}}"
        "return;}"
        "return _orig(opts);};"
        "try{sdk.showModal=_guarded;}catch(_){}"
        "if(sdk.showModal!==_guarded){try{Object.defineProperty(sdk,'showModal',{value:_guarded,configurable:true,writable:true});}catch(_){}}"
        "try{sdk.__xc2PerfModalGuard=true;}catch(_){}};"
        "if(typeof tt!=='undefined')_wrapTarget(tt);"
        "if(typeof GameGlobal!=='undefined'&&GameGlobal&&GameGlobal.tt)_wrapTarget(GameGlobal.tt);"
        "}catch(_){}})();\n"
    )
    if "__xc2PerfModalGuard" not in src and "function main()" in src:
        src = src.replace("function main()", perf_guard + "function main()", 1)

    # 4. 挂载 GameGlobal.hideLoadingPage 供 Unity 首帧落屏立即揭幕
    if "GameGlobal.hideLoadingPage" not in src and "globalThis.gameManager = gameManager;" in src:
        src = src.replace(
            "globalThis.gameManager = gameManager;",
            "globalThis.gameManager = gameManager;\n  GameGlobal.hideLoadingPage = function () { try { if (gameManager && gameManager.hideLoadingPage) gameManager.hideLoadingPage(); } catch (_) {} };",
            1,
        )

    game_js.write_text(src, encoding="utf-8")
    print(f"已修补 {out_dir.name}/game.js (loadDataPackageFromSubpackage=true + 0KB data-package 回退 + 屏蔽插件耗时白框, DATA_CDN={SHARED_CDN_URL}, 统一封面)")


def main() -> int:
    unity_root = Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else (Path(__file__).resolve().parents[1] / "unity").resolve()
    out_dir = resolve_dy_minigame_dir(unity_root)
    out_dir.mkdir(parents=True, exist_ok=True)
    patch_project_config(out_dir)
    patch_game_json(out_dir)
    patch_unity_namespace(out_dir)
    sync_loading_cover_and_share(unity_root, out_dir)
    patch_game_js(out_dir)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
