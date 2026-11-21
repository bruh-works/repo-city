#!/usr/bin/env node
// Repo City: a small font for the Chinese, Japanese and Korean text the game shows.
//
// The game's own font only has Latin letters, and a web page can't borrow the computer's fonts, so text like the
// street name 中环东路 in Hangzhou, or a Chinese repo's bug titles, would be blank in the browser. This collects every
// such character the game can show (real cities' street names from RealCities/*/*.pbf, and the repo text in
// city.json: descriptions, bug titles, commit lines, folders and files) and cuts Noto Sans SC (SIL Open Font License,
// github.com/notofonts/noto-cjk) down to just those, plus Latin, as "Repo City Han" in the game's Resources.
//
//   node cjkfont.mjs [--python <python with fontTools>]     run again after a bake or a new real city
//
// The source font (8 MB) is downloaded once into .cache. Needs fontTools: pip install fonttools.

import { readFile, writeFile, readdir, mkdir, copyFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { readTile } from './mvt.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const CACHE = path.join(here, '.cache');
const CITIES = path.resolve(here, '../../Assets/StreamingAssets/RealCities');
const OUT_DIR = path.resolve(here, '../../Assets/RepoCity/Resources/Fonts');
const COMMIT = 'f8d157532fbfaeda587e826d4cd5b21a49186f7c'; // notofonts/noto-cjk
const SOURCE_URL = `https://raw.githubusercontent.com/notofonts/noto-cjk/${COMMIT}/Sans/SubsetOTF/SC/NotoSansSC-Regular.otf`;
const LICENSE_URL = `https://raw.githubusercontent.com/notofonts/noto-cjk/${COMMIT}/Sans/LICENSE`;
const argv = process.argv.slice(2);
const PYTHON = argv.includes('--python') ? argv[argv.indexOf('--python') + 1] : 'python';

// Han characters, kana, Hangul, CJK punctuation and full-width forms: what the game's Latin font can't draw.
const isHan = cp => (cp >= 0x2e80 && cp <= 0x9fff) || (cp >= 0xac00 && cp <= 0xd7af) || (cp >= 0xf900 && cp <= 0xfaff) ||
                    (cp >= 0xfe30 && cp <= 0xfe4f) || (cp >= 0xff00 && cp <= 0xffef) || (cp >= 0x20000 && cp <= 0x2fa1f);

main().catch(e => { console.error(`\nFont build failed: ${e.message}`); process.exit(1); });

async function main() {
  // 1. Every character the real cities' street names use that the Latin font lacks (names picked as the game does).
  const chars = new Set();
  let names = 0;
  for (const slug of await readdir(CITIES)) {
    const dir = path.join(CITIES, slug);
    if (!existsSync(path.join(dir, 'manifest.json'))) continue;
    for (const file of (await readdir(dir)).filter(f => f.endsWith('.pbf'))) {
      const layer = readTile(await readFile(path.join(dir, file))).transportation_name;
      for (const f of layer?.features ?? []) {
        const name = f.props['name:latin'] ?? f.props.name_en ?? f.props.name;
        if (typeof name !== 'string') continue;
        let has = false;
        for (const ch of name) if (isHan(ch.codePointAt(0))) { chars.add(ch); has = true; }
        if (has) names++;
      }
    }
  }
  let repos = 0;
  const city = JSON.parse(await readFile(path.resolve(here, '../../Assets/RepoCity/Data/city.json'), 'utf8'));
  for (const r of city.repos) {
    let has = false;
    for (const key of ['desc', 'issues', 'recent', 'tree', 'subtree', 'place']) {
      const value = Array.isArray(r[key]) ? r[key].join(' ') : (r[key] ?? '');
      for (const ch of value) if (isHan(ch.codePointAt(0))) { chars.add(ch); has = true; }
    }
    if (has) repos++;
  }
  console.log(`  and the text of ${repos} repos`);
  const list = [...chars].sort().join('');
  await mkdir(CACHE, { recursive: true });
  const charsFile = path.join(CACHE, 'han-chars.txt');
  await writeFile(charsFile, list, 'utf8');
  console.log(`${chars.size} characters from ${names} street names`);

  // 2. The source font, once.
  const source = path.join(CACHE, 'NotoSansSC-Regular.otf');
  const license = path.join(CACHE, 'NotoSansCJK-LICENSE.txt');
  for (const [url, file] of [[SOURCE_URL, source], [LICENSE_URL, license]]) {
    if (existsSync(file)) continue;
    const res = await fetch(url, { headers: { 'User-Agent': 'repo-city-bake' } });
    if (!res.ok) throw new Error(`${res.status} from ${url}`);
    await writeFile(file, Buffer.from(await res.arrayBuffer()));
  }

  // 3. Cut it down and rename it.
  await mkdir(OUT_DIR, { recursive: true });
  const out = path.join(OUT_DIR, 'RepoCityHan-Regular.otf');
  console.log(execFileSync(PYTHON, [path.join(here, 'subset_font.py'), source, charsFile, out, 'Repo City Han'], { encoding: 'utf8' }).trim());
  await copyFile(license, path.join(OUT_DIR, 'RepoCityHan-OFL.txt'));
  const kb = (await readFile(out)).length / 1024;
  console.log(`Wrote ${path.relative(process.cwd(), out)} (${kb.toFixed(0)} KB) and its license`);
}
