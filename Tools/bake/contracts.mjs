#!/usr/bin/env node
// Repo City: bake each real city's contracts for the Extraction Protocol.
//
//   node contracts.mjs            (after bake.mjs and realcity.mjs)
//
// A contract is a routine repair from the team's brief: go into a repo's tower in that real city and fix one of its
// real open "good first issue" issues, for 2 memory units. One contract per repo that is placed in the city (its
// manifest) and has an open issue in city.json. The game reads Assets/RepoCity/Resources/Contracts/contracts.json;
// whether each repo got a tower with a door there is checked in the game (the towers are placed when a city loads)
// and by the smoke test.
//
// The issues are only read: a repaired issue is game state, never a write to GitHub.

import { readFile, writeFile, mkdir } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const here = path.dirname(fileURLToPath(import.meta.url));
const CITY_JSON = path.resolve(here, '../../Assets/RepoCity/Data/city.json');
const REAL = path.resolve(here, '../../Assets/StreamingAssets/RealCities');
const OUT = path.resolve(here, '../../Assets/RepoCity/Resources/Contracts/contracts.json');

const city = JSON.parse(await readFile(CITY_JSON, 'utf8'));
const byId = new Map(city.repos.map(r => [r.id, r]));
const index = JSON.parse(await readFile(path.join(REAL, 'index.json'), 'utf8'));

const problems = [];
const ids = new Set();
const cities = [];
for (const entry of index.cities) {
  const manifestFile = path.join(REAL, entry.slug, 'manifest.json');
  if (!existsSync(manifestFile)) { problems.push(`${entry.slug}: no manifest.json`); continue; }
  const manifest = JSON.parse(await readFile(manifestFile, 'utf8'));
  const placed = new Set(manifest.repos.map(r => r.id));
  const contracts = [];
  for (const repoId of entry.repoIds) {
    const repo = byId.get(repoId);
    if (!repo) { problems.push(`${entry.slug}: ${repoId} isn't in city.json`); continue; }
    if (!placed.has(repoId)) { problems.push(`${entry.slug}: ${repoId} isn't placed in the city's manifest`); continue; }
    const issue = (repo.issues ?? []).find(i => typeof i === 'string' && /^#\d+ \S/.test(i));
    if (!issue) continue; // nothing to repair in this repo
    const id = `${entry.slug}-${contracts.length + 1}`;
    if (ids.has(id)) { problems.push(`duplicate contract id ${id}`); continue; }
    ids.add(id);
    contracts.push({ id, repo: repoId, issue, objective: 'routine_repair', units: 2, difficulty: 1 });
  }
  cities.push({ slug: entry.slug, name: entry.name, contracts });
  console.log(`${entry.name.padEnd(18)} ${String(contracts.length).padStart(3)} contracts${contracts.length ? `   first: ${contracts[0].repo}  ${contracts[0].issue.slice(0, 60)}` : '   (nothing to repair: its exit opens on arrival)'}`);
}

if (problems.length) { console.error(`\n${problems.length} problem(s):\n  ${problems.join('\n  ')}`); process.exit(1); }

const out = { schemaVersion: 1, bakedAt: new Date().toISOString(), cityDataBakedAt: city.bakedAt, cities };
await mkdir(path.dirname(OUT), { recursive: true });
await writeFile(OUT, JSON.stringify(out, null, 1));
console.log(`\nWrote ${path.relative(process.cwd(), OUT)}: ${cities.reduce((n, c) => n + c.contracts.length, 0)} contracts in ${cities.length} cities`);
