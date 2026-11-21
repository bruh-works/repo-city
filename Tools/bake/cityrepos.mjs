#!/usr/bin/env node
// Repo City: find more live repos from a city, for its real city.
//
// The main bake takes the top public repos from EvanLi/Github-Ranking. A city usually has more: popular repos whose
// owners say on their GitHub profile that they're in it. This searches GitHub's users and organizations by location,
// keeps the owners whose location our gazetteer places in that city (the same rule the bake uses to place repos),
// and lists their most-starred public repos in extra-repos.json. The bake adds those to the city on its next run.
//
//   node cityrepos.mjs --city "Washington D.C., DC, United States" --as "Washington, DC" --as "Washington DC" ...
//                      [--min-stars 1500] [--max 25]
//
//   --as         how people write the city in their profile (searched one by one); defaults to the city's name
//   --min-stars  only repos with at least this many stars
//   --max        at most this many new repos for the city
//   --dry-run    only count and list them; extra-repos.json stays as it is
//
// Needs a token like the bake (GITHUB_TOKEN, .env, or the GitHub CLI sign-in). Nothing personal is written out:
// only repo names, star counts and the city.

import { readFile, writeFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { loadGazetteer, geocode } from './geo.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const CACHE = path.resolve(here, '.cache');
const CITY_JSON = path.resolve(here, '../../Assets/RepoCity/Data/city.json');
const EXTRAS = path.join(here, 'extra-repos.json');
const API = 'https://api.github.com';
const argv = process.argv.slice(2);
const arg = (k, d) => { const i = argv.indexOf(`--${k}`); return i >= 0 && argv[i + 1] && !argv[i + 1].startsWith('--') ? argv[i + 1] : d; };
const all = k => argv.flatMap((a, i) => a === `--${k}` && argv[i + 1] ? [argv[i + 1]] : []);
const MIN_STARS = Number(arg('min-stars', 1500));
const MAX = Number(arg('max', 25));

main().catch(e => { console.error(`\nCity repo search failed: ${e.message}`); process.exit(1); });

async function main() {
  const cityArg = arg('city');
  if (!cityArg) throw new Error('pass --city, for example --city "Washington D.C., DC, United States"');
  const token = loadToken();
  if (!token) throw new Error('needs a GitHub token (GITHUB_TOKEN, .env, or `gh auth login`)');
  const gaz = await loadGazetteer(CACHE);
  const target = geocode(gaz, cityArg);
  if (!target || target.level !== 'city') throw new Error(`"${cityArg}" isn't a city the gazetteer knows`);
  const phrases = all('as').length ? all('as') : [target.place.split(',')[0]];
  console.log(`City: ${target.place}; searching profiles for ${phrases.map(p => `"${p}"`).join(', ')}`);

  // 1. Owners (people and organizations) whose profile location matches, most-followed first.
  const owners = new Map();
  for (const phrase of phrases) {
    for (let page = 1; page <= 2; page++) {
      const q = encodeURIComponent(`location:"${phrase}" followers:>20`);
      const res = await gh(token, `${API}/search/users?q=${q}&sort=followers&order=desc&per_page=100&page=${page}`);
      const items = (await res.json()).items ?? [];
      for (const it of items) owners.set(it.login.toLowerCase(), it.login);
      await sleep(2300); // the search API allows 30 calls a minute
      if (items.length < 100) break;
    }
  }
  console.log(`  ${owners.size} owners mention it`);

  // 2. Their location (to check it's really this city) and their most-starred repos.
  const known = new Set(JSON.parse(await readFile(CITY_JSON, 'utf8')).repos.map(r => r.id.toLowerCase()));
  const found = [];
  const logins = [...owners.values()];
  for (let i = 0; i < logins.length; i += 20) {
    const batch = logins.slice(i, i + 20);
    const fields = batch.map((l, j) => `o${j}: repositoryOwner(login: ${JSON.stringify(l)}) { login ... on User { location } ... on Organization { location } ` +
      `repositories(first: 6, isFork: false, privacy: PUBLIC, ownerAffiliations: [OWNER], orderBy: {field: STARGAZERS, direction: DESC}) { nodes { nameWithOwner stargazerCount isArchived } } }`).join('\n');
    const res = await gh(token, `${API}/graphql`, { method: 'POST', body: JSON.stringify({ query: `query {\n${fields}\n}` }) });
    const body = await res.json();
    for (let j = 0; j < batch.length; j++) {
      const o = body.data?.[`o${j}`];
      if (!o?.location) continue;
      const where = geocode(gaz, o.location);
      if (!where || where.place !== target.place) continue; // the same rule the bake places repos by
      for (const r of o.repositories?.nodes ?? []) {
        if (r.isArchived || r.stargazerCount < MIN_STARS || known.has(r.nameWithOwner.toLowerCase())) continue;
        found.push({ id: r.nameWithOwner, stars: r.stargazerCount });
      }
    }
  }
  found.sort((a, b) => b.stars - a.stars);
  const picked = found.slice(0, MAX);
  console.log(`  ${found.length} repos with ${MIN_STARS}+ stars not in the city yet; adding ${picked.length}:`);
  for (const r of picked) console.log(`    ${String(r.stars).padStart(7)}  ${r.id}`);

  if (argv.includes('--dry-run')) { console.log('Dry run: extra-repos.json left as it was'); return; }

  // 3. Merge into extra-repos.json (one entry per repo; a later run for the same city replaces that city's list).
  const extras = existsSync(EXTRAS) ? JSON.parse(await readFile(EXTRAS, 'utf8')) : { note: '', repos: [] };
  extras.note = 'Repos added to Repo City on top of the EvanLi/Github-Ranking picks: popular repos whose owners are in a real city. Written by cityrepos.mjs.';
  extras.repos = extras.repos.filter(r => r.city !== target.place);
  extras.repos.push(...picked.map(r => ({ id: r.id, city: target.place, stars: r.stars })));
  await writeFile(EXTRAS, JSON.stringify(extras, null, 1));
  console.log(`Wrote ${path.relative(process.cwd(), EXTRAS)} (${extras.repos.length} extra repos in all)`);
}

function loadToken() {
  if (process.env.GITHUB_TOKEN) return process.env.GITHUB_TOKEN.trim();
  for (const gh of ['gh', path.join(process.env.LOCALAPPDATA ?? '', 'Programs', 'gh', 'bin', 'gh.exe')]) {
    try {
      const t = execFileSync(gh, ['auth', 'token', '--hostname', 'github.com'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
      if (t) return t;
    } catch { /* next */ }
  }
  return '';
}

async function gh(token, url, init = {}) {
  const headers = { 'User-Agent': 'repo-city-bake', Accept: 'application/vnd.github+json', Authorization: `Bearer ${token}`,
                    ...(init.body ? { 'Content-Type': 'application/json' } : {}) };
  for (let attempt = 0; attempt < 5; attempt++) {
    const res = await fetch(url, { ...init, headers });
    if (res.status === 403 || res.status === 429 || res.status >= 500) {
      const wait = Number(res.headers.get('retry-after')) * 1000 || 8000 * (attempt + 1);
      console.log(`  GitHub said ${res.status}; waiting ${wait / 1000} s`);
      await sleep(wait);
      continue;
    }
    if (!res.ok) throw new Error(`${res.status} from ${url}`);
    return res;
  }
  throw new Error(`gave up on ${url}`);
}

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }
