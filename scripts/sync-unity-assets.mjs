#!/usr/bin/env node
/**
 * Sync existing minigame/ art, SFX, BGM, and font assets into unity/Assets/
 * following studio layering rules:
 *   - First-package UI / board / orbs / frames / battle HUD / SFX / fonts -> unity/Assets/Resources/Art/
 *   - Large portraits / scene BGs / BGM -> unity/Assets/ArtCdn/
 *
 * Modes:
 *   default (--core): syncs all first-package assets + starter/Ch1-3 portraits, battle BGs, and BGM.
 *                     (Unity Editor also reads remaining portraits directly from ../minigame/ on demand.)
 *   --all           : syncs 100% of minigame/ art & audio into Assets/ArtCdn/ for full bundle/CDN builds.
 */
import fs from 'node:fs';
import path from 'node:path';

const root = process.cwd();
const srcRoot = path.join(root, 'minigame');
const resArtRoot = path.join(root, 'unity/Assets/Resources/Art');
const cdnArtRoot = path.join(root, 'unity/Assets/ArtCdn');
const fullSync = process.argv.includes('--all');

const IGNORE_NAMES = new Set(['.DS_Store', 'Thumbs.db', 'game.js']);
const ALLOWED_EXTS = new Set(['.png', '.jpg', '.jpeg', '.mp3', '.wav', '.ogg', '.ttf', '.otf', '.txt']);

let copied = 0;
let skipped = 0;

function copyIfChanged(src, dst) {
  const srcStat = fs.statSync(src);
  if (fs.existsSync(dst)) {
    const dstStat = fs.statSync(dst);
    if (dstStat.size === srcStat.size && dstStat.mtimeMs >= srcStat.mtimeMs) {
      skipped++;
      return;
    }
  }
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.copyFileSync(src, dst);
  copied++;
}

function syncDir(relDir, destBase, filterFn = null) {
  const fullSrc = path.join(srcRoot, relDir);
  if (!fs.existsSync(fullSrc)) return;
  const walk = (dir) => {
    for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
      if (IGNORE_NAMES.has(entry.name)) continue;
      const abs = path.join(dir, entry.name);
      if (entry.isDirectory()) {
        walk(abs);
        continue;
      }
      const ext = path.extname(entry.name).toLowerCase();
      if (!ALLOWED_EXTS.has(ext)) continue;
      const rel = path.relative(srcRoot, abs).replace(/\\/g, '/');
      if (filterFn && !filterFn(rel, entry.name)) continue;
      copyIfChanged(abs, path.join(destBase, rel));
    }
  };
  walk(fullSrc);
}

// Heavy scene UI folders already hosted on live CDN (.cdn_manifest.json) -> keep in ArtCdn to avoid bloating first-package data.unityweb
const HEAVY_SCENE_UI_CDN_PREFIXES = [
  'subpackages/pkg-scene/images/ui/realm/',
  'subpackages/pkg-scene/images/ui/tower/',
  'subpackages/pkg-scene/images/ui/checkin/',
];
const isHeavySceneUi = (rel) => HEAVY_SCENE_UI_CDN_PREFIXES.some((p) => rel.startsWith(p));

// 1. First-package UI / FX / Shop / Battle / SFX / Fonts -> unity/Assets/Resources/Art/
syncDir('images', resArtRoot);
syncDir('subpackages/pkg-battle', resArtRoot);
syncDir('subpackages/pkg-fx', resArtRoot);
syncDir('subpackages/pkg-shop/images', resArtRoot);
syncDir('subpackages/pkg-scene/images/ui', resArtRoot, (rel) => !isHeavySceneUi(rel));
syncDir('subpackages/pkg-audio/audio', resArtRoot);
syncDir('subpackages/pkg-shop/fonts', resArtRoot);

// Prune migrated heavy scene UI copies out of Resources/Art so zero duplicates ship in first package
for (const prefix of HEAVY_SCENE_UI_CDN_PREFIXES) {
  const staleDir = path.join(resArtRoot, prefix.replace(/\/$/, ''));
  if (fs.existsSync(staleDir)) fs.rmSync(staleDir, { recursive: true, force: true });
  const staleMeta = `${staleDir}.meta`;
  if (fs.existsSync(staleMeta)) fs.rmSync(staleMeta, { force: true });
}

// 2. Large/CDN assets (Heavy scene UI, BGs, BGM, Pets, Enemies) -> unity/Assets/ArtCdn/
syncDir('subpackages/pkg-scene/images/ui', cdnArtRoot, (rel) => isHeavySceneUi(rel));
syncDir('subpackages/pkg-audio/bgm', cdnArtRoot);
syncDir('subpackages/pkg-scene/images/bg', cdnArtRoot);
syncDir('subpackages/pkg-pet/images/pet', cdnArtRoot);
syncDir('subpackages/pkg-enemy/images/enemy', cdnArtRoot);
syncDir('subpackages/pkg-enemy-cr/images/enemy', cdnArtRoot);

console.log(
  `[unity:sync-assets] OK mode=${fullSync ? 'all' : 'core'} copied=${copied} unchanged=${skipped}`,
);
