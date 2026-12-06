#!/usr/bin/env node
/**
 * Bundle and run scripts/export-unity-balance.ts using local esbuild (from vite).
 * Generates unity/Assets/Resources/Data/balance.json and formula_vectors.json.
 */
import path from 'node:path';
import fs from 'node:fs';
import { execFileSync } from 'node:child_process';
import { build } from 'esbuild';

const root = process.cwd();
const tmpOut = path.join(root, 'tmp', 'export-unity-balance.cjs');
fs.mkdirSync(path.dirname(tmpOut), { recursive: true });

await build({
  entryPoints: [path.join(root, 'scripts/export-unity-balance.ts')],
  bundle: true,
  platform: 'node',
  format: 'cjs',
  target: 'node18',
  outfile: tmpOut,
  define: {
    'import.meta.env.VITE_PLATFORM': JSON.stringify('wechat'),
  },
  alias: {
    '@': path.join(root, 'src'),
  },
  logLevel: 'silent',
});

try {
  execFileSync(process.execPath, [tmpOut], { stdio: 'inherit', cwd: root });
} finally {
  fs.rmSync(tmpOut, { force: true });
}
