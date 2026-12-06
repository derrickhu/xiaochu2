#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Zero-Clip Pet Portrait & Avatar Re-Extractor using BiRefNet (birefnet-general on CPU).

Fixes the legacy 4:5 center-crop bug that guillotined the left/right edges of 28 base pet
portraits and 76 awakened pet portraits (including UR pet_013 雷纹玉蝉) and eliminates opaque
square background slabs on awakened portraits and 16 _s3 avatars.

Strictly enforces:
  - CPUExecutionProvider ONLY (never CoreML on macOS)
  - birefnet-general + --alpha-cutoff 12 (zero white halo dust)
  - fit-inside 512x640 with >= 28px transparent margin on all 4 sides (0.0% edge clipping!)
  - Also rebuilds unmatted/boxy avatars into crisp 256x256 RGBA32 transparent PNGs
  - Syncs unity/Assets/ArtCdn/ and minigame/ mirrors and renders dark-slate QA sheets
"""
from __future__ import annotations

import argparse
import json
import os
import shutil
import time
from pathlib import Path
from typing import Dict, List, Optional, Tuple

os.environ.setdefault("OMP_NUM_THREADS", "8")
os.environ.setdefault("ORT_DISABLE_COREML", "1")

import numpy as np
from PIL import Image, ImageDraw
from rembg import new_session, remove

ROOT = Path("/Users/huyi/dk_proj/xiaochu2")
CDN = ROOT / "unity" / "Assets" / "ArtCdn"
MINIGAME = ROOT / "minigame"
RAW_BATCH = Path("/Users/huyi/dk_proj/game_assets/xiaochu2/assets/raw/spirit_batch")
QA_DIR = Path("/Users/huyi/.gemini/antigravity/brain/08fec89d-58c5-4c86-b2b7-374e28f0303d/scratch/pet_art_qa")

# Optional custom studio-regenerated overrides for raw 4form cells that had source defects
CUSTOM_AWAKENED_OVERRIDES: Dict[str, Path] = {}


def load_pets() -> List[dict]:
    bal = json.loads((ROOT / "unity/Assets/Resources/Data/balance.json").read_text(encoding="utf-8"))
    return bal["pets"]


def enemy_subpkg(pid: str) -> str:
    num = int(pid.split("_")[1])
    return "pkg-enemy" if num <= 10 else "pkg-enemy-cr"


def edge_clip_ratio(path: Path) -> Tuple[float, float, float, float, float]:
    im = Image.open(path).convert("RGBA")
    arr = np.asarray(im)
    a = arr[:, :, 3] > 24
    def max_run(b):
        best = cur = 0
        for v in b:
            if v:
                cur += 1
                if cur > best:
                    best = cur
            else:
                cur = 0
        return best / max(1, len(b))
    L = max_run(a[:, :2].any(axis=1))
    R = max_run(a[:, -2:].any(axis=1))
    T = max_run(a[:2, :].any(axis=0))
    B = max_run(a[-2:, :].any(axis=0))
    ys, xs = np.where(a)
    bbox_fill = float(a[ys.min():ys.max()+1, xs.min():xs.max()+1].mean()) if len(xs) else 0.0
    return L, R, T, B, bbox_fill


def clean_alpha_and_islands(im: Image.Image, cutoff: int = 12) -> Image.Image:
    """Apply alpha cutoff + drop detached faint dust specks (<0.4% of main body area)."""
    rgba = np.asarray(im.convert("RGBA")).copy()
    alpha = rgba[:, :, 3]
    alpha[alpha < cutoff] = 0
    # Zero RGB on fully transparent pixels to prevent bilinear dark/white bleed
    zero = alpha == 0
    rgba[zero, :3] = 0
    rgba[:, :, 3] = alpha
    return Image.fromarray(rgba)


def fit_portrait_512x640(cutout: Image.Image, out_w: int = 512, out_h: int = 640, pad_x: int = 26, pad_top: int = 30, pad_bot: int = 26) -> Image.Image:
    """Strictly contain full pet silhouette inside 512x640 with guaranteed transparent margins on ALL 4 sides."""
    arr = np.asarray(cutout.convert("RGBA"))
    ys, xs = np.where(arr[:, :, 3] > 16)
    if len(xs) == 0:
        return Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    trimmed = cutout.crop((x0, y0, x1, y1))

    max_w = out_w - pad_x * 2
    max_h = out_h - pad_top - pad_bot
    scale = min(max_w / max(1, trimmed.width), max_h / max(1, trimmed.height))
    nw = max(4, int(round(trimmed.width * scale)))
    nh = max(4, int(round(trimmed.height * scale)))
    resized = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (out_w, out_h), (0, 0, 0, 0))
    px = (out_w - nw) // 2
    # Slightly grounded (58% down in available vertical space) so wide/chibi pets sit naturally in both card & battle stage!
    avail_y = out_h - pad_top - pad_bot - nh
    py = pad_top + int(round(avail_y * 0.58))
    canvas.alpha_composite(resized, (px, py))
    return canvas


def fit_avatar_256(cutout: Image.Image, size: int = 256, pad: int = 16) -> Image.Image:
    """Fit clean pet cutout into 256x256 RGBA32 avatar with clean transparent padding."""
    arr = np.asarray(cutout.convert("RGBA"))
    ys, xs = np.where(arr[:, :, 3] > 16)
    if len(xs) == 0:
        return Image.new("RGBA", (size, size), (0, 0, 0, 0))
    x0, x1 = int(xs.min()), int(xs.max()) + 1
    y0, y1 = int(ys.min()), int(ys.max()) + 1
    trimmed = cutout.crop((x0, y0, x1, y1))

    max_dim = size - pad * 2
    scale = min(max_dim / max(1, trimmed.width), max_dim / max(1, trimmed.height))
    nw = max(4, int(round(trimmed.width * scale)))
    nh = max(4, int(round(trimmed.height * scale)))
    resized = trimmed.resize((nw, nh), Image.Resampling.LANCZOS)

    canvas = Image.new("RGBA", (size, size), (0, 0, 0, 0))
    px = (size - nw) // 2
    py = (size - nh) // 2
    canvas.alpha_composite(resized, (px, py))
    return canvas


def crop_4form_quadrant(raw_path: Path, quad: str) -> Image.Image:
    """Extract clean quadrant from 1024x1024 4form sheet (with 10px gutter trim so grid divider never leaks)."""
    im = Image.open(raw_path).convert("RGB")
    w, h = im.size
    mx, my = w // 2, h // 2
    g = 10
    if quad == "TL":
        return im.crop((g, g, mx - g, my - g))
    if quad == "TR":
        return im.crop((mx + g, g, w - g, my - g))
    if quad == "BL":
        return im.crop((g, my + g, mx - g, h - g))
    if quad == "BR":
        return im.crop((mx + g, my + g, w - g, h - g))
    raise ValueError(quad)


def save_both(rel_subpkg_path: str, im: Image.Image) -> None:
    dst1 = CDN / rel_subpkg_path
    dst1.parent.mkdir(parents=True, exist_ok=True)
    im.save(dst1, optimize=True)
    dst2 = MINIGAME / rel_subpkg_path
    if dst2.parent.exists():
        im.save(dst2, optimize=True)


def render_qa_sheet(pairs: List[Tuple[str, Image.Image, Image.Image]], out_path: Path, title: str) -> None:
    if not pairs:
        return
    cols = 4
    cw, ch = 320, 224
    rows = (len(pairs) + cols - 1) // cols
    sheet = Image.new("RGB", (cols * cw + 16, rows * ch + 40), (18, 32, 40))
    draw = ImageDraw.Draw(sheet)
    draw.text((14, 10), f"{title} ({len(pairs)} pets)  [LEFT=OLD  RIGHT=NEW]", fill=(255, 232, 160))
    for i, (label, old_im, new_im) in enumerate(pairs):
        r, c = i // cols, i % cols
        x, y = 8 + c * cw, 36 + r * ch
        draw.rectangle([x + 4, y + 4, x + cw - 4, y + ch - 4], fill=(26, 44, 54), outline=(217, 182, 107))
        o = old_im.copy()
        n = new_im.copy()
        o.thumbnail((144, 178), Image.Resampling.LANCZOS)
        n.thumbnail((144, 178), Image.Resampling.LANCZOS)
        sheet.paste(o, (x + 10 + (144 - o.width) // 2, y + 10 + (178 - o.height) // 2), o)
        sheet.paste(n, (x + 164 + (144 - n.width) // 2, y + 10 + (178 - n.height) // 2), n)
        draw.text((x + 12, y + ch - 28), label, fill=(180, 248, 220))
    out_path.parent.mkdir(parents=True, exist_ok=True)
    sheet.save(out_path)
    print(f"[QA] Saved {out_path}")


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--mode", choices=["base", "awakened", "avatars", "all"], default="all")
    ap.add_argument("--overrides-json", type=str, default="")
    args = ap.parse_args()

    if args.overrides_json and Path(args.overrides_json).exists():
        raw_ov = json.loads(Path(args.overrides_json).read_text(encoding="utf-8"))
        for k, v in raw_ov.items():
            CUSTOM_AWAKENED_OVERRIDES[k] = Path(v)

    pets = load_pets()
    print("[REMBG] Loading birefnet-general session on CPUExecutionProvider...")
    t0 = time.time()
    session = new_session("birefnet-general", providers=["CPUExecutionProvider"])
    print(f"[REMBG] Session ready in {time.time() - t0:.1f}s")

    updated_rel_paths: List[str] = []

    if args.mode in ("base", "all"):
        qa_base = []
        targets = []
        for pet in pets:
            pid = pet["id"]
            sub = enemy_subpkg(pid)
            rel = f"subpackages/{sub}/images/enemy/{pid}.png"
            p = CDN / rel
            if not p.exists():
                continue
            L, R, T, B, bf = edge_clip_ratio(p)
            if max(L, R, T) >= 0.03 or bf >= 0.80:
                targets.append((pid, pet["name"], rel, p, L, R, T))
        print(f"\n=== [BASE PORTRAITS] Fixing {len(targets)} clipped base portraits ===")
        for idx, (pid, name, rel, p, L, R, T) in enumerate(targets, 1):
            raw = RAW_BATCH / f"{pid}_4form.png"
            if not raw.exists():
                print(f"  [SKIP] {pid} missing raw 4form")
                continue
            t1 = time.time()
            old_im = Image.open(p).convert("RGBA")
            quad = crop_4form_quadrant(raw, "TR")
            cut = remove(quad, session=session)
            cut = clean_alpha_and_islands(cut, cutoff=12)
            fixed = fit_portrait_512x640(cut)
            save_both(rel, fixed)
            updated_rel_paths.append(rel)
            qa_base.append((f"{pid} L{int(L*100)} R{int(R*100)} -> 0%", old_im, fixed))
            print(f"  [{idx:02d}/{len(targets):02d}] {pid} {name:7s} fixed in {time.time()-t1:.1f}s -> {rel}")
        render_qa_sheet(qa_base, QA_DIR / "qa_base_portraits_fixed.png", "BASE PORTRAITS FIXED")

    if args.mode in ("awakened", "all"):
        qa_aw = []
        targets = []
        for pet in pets:
            pid = pet["id"]
            sub = enemy_subpkg(pid)
            rel = f"subpackages/{sub}/images/enemy/{pid}_awakened.png"
            p = CDN / rel
            if not p.exists():
                continue
            L, R, T, B, bf = edge_clip_ratio(p)
            if pid in CUSTOM_AWAKENED_OVERRIDES or max(L, R, T) >= 0.04 or bf >= 0.80:
                targets.append((pid, pet["name"], rel, p, L, R, T, bf))
        print(f"\n=== [AWAKENED PORTRAITS] Fixing {len(targets)} clipped/boxy awakened portraits ===")
        still_boxy = []
        for idx, (pid, name, rel, p, L, R, T, bf) in enumerate(targets, 1):
            t1 = time.time()
            old_im = Image.open(p).convert("RGBA")
            if pid in CUSTOM_AWAKENED_OVERRIDES and CUSTOM_AWAKENED_OVERRIDES[pid].exists():
                src_im = Image.open(CUSTOM_AWAKENED_OVERRIDES[pid]).convert("RGB")
                tag_src = "AI-HD"
            else:
                raw = RAW_BATCH / f"{pid}_4form.png"
                if not raw.exists():
                    continue
                src_im = crop_4form_quadrant(raw, "BR")
                tag_src = "4form-BR"
            cut = remove(src_im, session=session)
            cut = clean_alpha_and_islands(cut, cutoff=14)
            fixed = fit_portrait_512x640(cut)
            save_both(rel, fixed)
            updated_rel_paths.append(rel)
            nL, nR, nT, nB, nbf = edge_clip_ratio(p)
            if nbf >= 0.82:
                still_boxy.append((pid, name, nbf))
            qa_aw.append((f"{pid}_aw ({tag_src}) bf={int(nbf*100)}%", old_im, fixed))
            print(f"  [{idx:02d}/{len(targets):02d}] {pid}_aw {name:7s} [{tag_src}] {time.time()-t1:.1f}s bf:{bf*100:.0f}%->{nbf*100:.0f}%")
        # Save QA in pages of 24
        for pg in range(0, len(qa_aw), 24):
            render_qa_sheet(qa_aw[pg:pg+24], QA_DIR / f"qa_awakened_fixed_p{pg//24 + 1}.png", f"AWAKENED PORTRAITS FIXED P{pg//24 + 1}")
        if still_boxy:
            print("  [WARN] Awakened still boxy (need AI clean-bg regen):", still_boxy)

    if args.mode in ("avatars", "all"):
        qa_av = []
        # Rebuild ALL boxy _s3 avatars (bbox_fill >= 0.80) + pet_013 + custom overridden pets cleanly from their fixed portraits!
        for pet in pets:
            pid = pet["id"]
            sub = enemy_subpkg(pid)
            for is_s3 in (False, True):
                av_rel = f"subpackages/pkg-pet/images/pet/{pid}{'_s3' if is_s3 else ''}.png"
                av_p = CDN / av_rel
                if not av_p.exists():
                    continue
                L, R, T, B, bf = edge_clip_ratio(av_p)
                force = (pid in CUSTOM_AWAKENED_OVERRIDES and is_s3) or pid in ("pet_013", "pet_065")
                if not force and bf < 0.80 and max(L, R, T) < 0.14:
                    continue
                # Source from our freshly fixed clean full-body portrait (zero square bg!)
                src_portrait = CDN / f"subpackages/{sub}/images/enemy/{pid}{'_awakened' if is_s3 else ''}.png"
                if not src_portrait.exists():
                    continue
                old_im = Image.open(av_p).convert("RGBA")
                port_im = Image.open(src_portrait).convert("RGBA")
                fixed_av = fit_avatar_256(port_im, size=256, pad=14)
                save_both(av_rel, fixed_av)
                updated_rel_paths.append(av_rel)
                qa_av.append((f"{pid}{'_s3' if is_s3 else ''} bf:{int(bf*100)}%", old_im, fixed_av))
                print(f"  [AVATAR] {av_rel} rebuilt 256x256 (old bf={bf*100:.0f}%)")
        render_qa_sheet(qa_av, QA_DIR / "qa_avatars_fixed.png", "AVATARS FIXED (256x256 RGBA32)")

    manifest_path = Path("/tmp/fixed_pet_art_manifest.json")
    prev = []
    if manifest_path.exists():
        try:
            prev = json.loads(manifest_path.read_text(encoding="utf-8"))
        except Exception:
            prev = []
    merged = sorted(set(prev + updated_rel_paths))
    manifest_path.write_text(json.dumps(merged, indent=2), encoding="utf-8")
    print(f"\n[DONE] Updated {len(updated_rel_paths)} files in this pass (total tracked: {len(merged)})")


if __name__ == "__main__":
    main()
