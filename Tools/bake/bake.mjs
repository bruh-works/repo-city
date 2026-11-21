#!/usr/bin/env node
// Repo City data bake: turns public GitHub repos into city.json for the game.
//
// Usage (from this folder):
//   node bake.mjs                     full bake, about 1,000 repos (needs a token)
//   node bake.mjs --limit 200         smaller bake
//   node bake.mjs --rest-only --limit 12
//                                     no token needed; GitHub allows 60 calls an hour
//   node bake.mjs --add-extras        add the repos in extra-repos.json (cityrepos.mjs) to the city as baked
//   node bake.mjs --synthetic         offline test city: real repo names and stars,
//                                     made-up creation years and activity. Never ship it.
//
// Token: put GITHUB_TOKEN=... in a .env file next to this script (git-ignored),
// or set GITHUB_TOKEN in your environment. A fine-grained token with read-only
// access to public repositories is enough. The token is never written anywhere.

import { mkdir, readFile, writeFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { loadGazetteer, geocode, worldOutline } from './geo.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = parseArgs(process.argv.slice(2));
const LIMIT = Number(args.limit ?? 1000);
const OUT = path.resolve(here, args.out ?? '../../Assets/RepoCity/Data/city.json');
const CACHE = path.resolve(here, '.cache');
const API = 'https://api.github.com';
const RAW = 'https://raw.githubusercontent.com';
const HEADERS_BASE = { 'User-Agent': 'repo-city-bake', 'Accept': 'application/vnd.github+json', 'X-GitHub-Api-Version': '2022-11-28' };

// One wedge of the city per group. Colors are replaced by linguist's when it can be fetched.
const GROUPS = [
  { key: 'js', name: 'JavaScript and TypeScript', lead: 'JavaScript', color: '#f1e05a', langs: ['JavaScript', 'TypeScript', 'Vue', 'Svelte', 'CoffeeScript', 'Astro'] },
  { key: 'py', name: 'Python', lead: 'Python', color: '#3572A5', langs: ['Python', 'Jupyter Notebook', 'Cython'] },
  { key: 'c', name: 'C and C++', lead: 'C++', color: '#f34b7d', langs: ['C', 'C++', 'Cuda', 'Objective-C++'] },
  { key: 'rs', name: 'Rust', lead: 'Rust', color: '#dea584', langs: ['Rust'] },
  { key: 'go', name: 'Go', lead: 'Go', color: '#00ADD8', langs: ['Go'] },
  { key: 'jvm', name: 'Java and Kotlin', lead: 'Java', color: '#b07219', langs: ['Java', 'Kotlin', 'Scala', 'Groovy', 'Clojure'] },
  { key: 'cs', name: 'C#', lead: 'C#', color: '#178600', langs: ['C#', 'F#'] },
  { key: 'rb', name: 'Ruby', lead: 'Ruby', color: '#701516', langs: ['Ruby'] },
  { key: 'php', name: 'PHP', lead: 'PHP', color: '#4F5D95', langs: ['PHP'] },
  { key: 'other', name: 'Everything else', lead: null, color: '#8b949e', langs: [] },
];
const groupOf = (lang) => (GROUPS.find(g => g.langs.includes(lang)) ?? GROUPS.at(-1)).key;

// Repos left out on request or by policy. Add "owner/name" lines to denylist.txt.
const DENY = new Set((existsSync(path.join(here, 'denylist.txt')) ? (await readFile(path.join(here, 'denylist.txt'), 'utf8')) : '')
  .split(/\r?\n/).map(s => s.trim().toLowerCase()).filter(s => s && !s.startsWith('#')));

const TOKEN = await loadToken();
const MODE = args.synthetic ? 'synthetic' : (args['rest-only'] || !TOKEN) ? 'rest' : 'graphql';
let calls = 0;

main().catch(err => { console.error(`\nBake failed: ${err.message}`); process.exit(1); });

async function main() {
  console.log(`Repo City bake: mode=${MODE}, limit=${LIMIT}, token=${TOKEN ? 'yes' : 'no'}`);
  await mkdir(CACHE, { recursive: true });
  await applyLinguistColors();
  if (args['add-extras']) return addExtrasOnly();

  const candidates = await loadCandidates();
  console.log(`Candidates from EvanLi/Github-Ranking: ${candidates.length} unique repos`);
  const picked = pickBalanced(candidates, LIMIT);
  console.log(`Picked ${picked.length} repos across ${GROUPS.length} groups`);
  const extras = await loadExtras(picked);
  if (extras.length) console.log(`Plus ${extras.length} repos from real cities (extra-repos.json, found by cityrepos.mjs)`);
  picked.push(...extras);

  let repos;
  if (MODE === 'synthetic') repos = picked.map(synthesize);
  else {
    const meta = MODE === 'graphql' ? await metadataGraphQL(picked) : await metadataRest(picked);
    repos = meta.filter(r => r && !r.isFork && !DENY.has(r.id.toLowerCase()));
    await addActivity(repos);
    if (MODE === 'graphql') await addGeo(repos);
  }

  repos.sort((a, b) => a.created.localeCompare(b.created) || b.stars - a.stars);
  await writeCity(repos);
  await writeWorld();
  console.log(`API calls this run: ${calls}`);
}

// --add-extras: the city as baked, plus the extra-repos.json repos it doesn't have yet, fetched live. Much quicker
// than a full bake (only the new repos are asked for); the rest keeps the data and date of its last bake.
async function addExtrasOnly() {
  if (MODE !== 'graphql') throw new Error('--add-extras needs a token (GraphQL)');
  const existing = JSON.parse(await readFile(OUT, 'utf8'));
  const extras = await loadExtras(existing.repos);
  console.log(`Adding ${extras.length} repos from real cities to the ${existing.repos.length} in ${path.relative(process.cwd(), OUT)}`);
  const meta = await metadataGraphQL(extras);
  const added = meta.filter(r => r && !r.isFork && !DENY.has(r.id.toLowerCase()));
  await addActivity(added);
  await addGeo(added);
  const repos = [...existing.repos, ...added];
  repos.sort((a, b) => a.created.localeCompare(b.created) || b.stars - a.stars);
  await writeCity(repos, existing.bakedAt);
  console.log(`API calls this run: ${calls}`);
}

// ---------- inputs ----------

// Token, in order: GITHUB_TOKEN in the environment, GITHUB_TOKEN=... in .env next to this script,
// or the GitHub CLI's sign-in (`gh auth token`). It is only held in memory and never printed or written.
async function loadToken() {
  if (process.env.GITHUB_TOKEN) return process.env.GITHUB_TOKEN.trim();
  const envFile = path.join(here, '.env');
  if (existsSync(envFile)) {
    const line = (await readFile(envFile, 'utf8')).split(/\r?\n/).find(l => l.startsWith('GITHUB_TOKEN='));
    if (line) return line.slice('GITHUB_TOKEN='.length).trim();
  }
  const candidates = ['gh', path.join(process.env.LOCALAPPDATA ?? '', 'Programs', 'gh', 'bin', 'gh.exe')];
  for (const gh of candidates) {
    try {
      const token = execFileSync(gh, ['auth', 'token', '--hostname', 'github.com'], { encoding: 'utf8', stdio: ['ignore', 'pipe', 'ignore'] }).trim();
      if (token) { console.log('Token: from the GitHub CLI sign-in'); return token; }
    } catch { /* try the next one */ }
  }
  return '';
}

async function applyLinguistColors() {
  try {
    const yml = await cachedText('linguist-languages.yml', `${RAW}/github-linguist/linguist/main/lib/linguist/languages.yml`);
    const colors = {};
    let current = null;
    for (const line of yml.split(/\r?\n/)) {
      const top = line.match(/^([^\s#][^:]*):\s*$/);
      if (top) { current = top[1].replace(/^"|"$/g, ''); continue; }
      const c = line.match(/^\s+color:\s*"(#[0-9a-fA-F]{6})"/);
      if (c && current) colors[current] = c[1];
    }
    for (const g of GROUPS) if (g.lead && colors[g.lead]) g.color = colors[g.lead];
    console.log('Language colors: from github-linguist/linguist');
  } catch (e) {
    console.log(`Language colors: built-in fallback (${e.message})`);
  }
}

// EvanLi/Github-Ranking publishes a daily CSV of the top 100 repos per language.
async function loadCandidates() {
  let csv = null;
  for (let i = 0; i < 5 && !csv; i++) {
    const day = new Date(Date.now() - i * 864e5).toISOString().slice(0, 10);
    try { csv = await cachedText(`ranking-${day}.csv`, `${RAW}/EvanLi/Github-Ranking/master/Data/github-ranking-${day}.csv`); }
    catch { /* try the day before */ }
  }
  if (!csv) throw new Error('could not download the EvanLi/Github-Ranking CSV for the last 5 days');
  const rows = parseCsv(csv);
  const head = rows.shift().map(h => h.trim().toLowerCase());
  const col = name => head.indexOf(name);
  const byId = new Map();
  for (const r of rows) {
    const url = r[col('repo_url')] ?? '';
    const m = url.match(/github\.com\/([^/]+)\/([^/?#]+)/i);
    if (!m) continue;
    const id = `${m[1]}/${m[2]}`;
    const stars = Number(r[col('stars')]) || 0;
    const prev = byId.get(id.toLowerCase());
    if (prev && prev.stars >= stars) continue;
    byId.set(id.toLowerCase(), {
      id, stars,
      forks: Number(r[col('forks')]) || 0,
      lang: (r[col('language')] || '').trim() || null,
      lastCommit: (r[col('last_commit')] || '').slice(0, 10),
      desc: (r[col('description')] || '').trim(),
    });
  }
  return [...byId.values()].filter(c => !DENY.has(c.id.toLowerCase()));
}

// Popular repos from the real cities that the ranking leaves out (cityrepos.mjs finds them by their owners' location).
async function loadExtras(picked) {
  const file = path.join(here, 'extra-repos.json');
  if (!existsSync(file)) return [];
  const have = new Set(picked.map(c => c.id.toLowerCase()));
  const out = [];
  for (const r of JSON.parse(await readFile(file, 'utf8')).repos ?? []) {
    const key = r.id.toLowerCase();
    if (have.has(key) || DENY.has(key)) continue;
    have.add(key);
    out.push({ id: r.id, stars: r.stars ?? 0, forks: 0, lang: null, lastCommit: '', desc: '' });
  }
  return out;
}

// The same number of repos from every group, most-starred first, so wedges are even.
function pickBalanced(cands, limit) {
  const per = Math.max(1, Math.round(limit / GROUPS.length));
  const out = [];
  for (const g of GROUPS) {
    const pool = cands.filter(c => groupOf(c.lang) === g.key).sort((a, b) => b.stars - a.stars);
    out.push(...pool.slice(0, per));
  }
  return out.slice(0, limit);
}

// ---------- metadata ----------

async function metadataGraphQL(picked) {
  const out = [];
  const size = 10; // folders' children make each repo's answer big; GitHub times out (502) on large batches
  for (let i = 0; i < picked.length; i += size) {
    const batch = picked.slice(i, i + size);
    (await graphqlBatch(batch, 2)).forEach(([c, r]) => {
      if (!r) { console.log(`  skipped (not found): ${c.id}`); return; }
      const rec = record(r.nameWithOwner, r.primaryLanguage?.name ?? c.lang, r.stargazerCount, r.forkCount, r.createdAt, r.pushedAt, r.isArchived, r.isFork, r.issues?.totalCount ?? 0, c.desc || r.description || '');
      rec._ownerLocation = (r.owner?.location ?? '').trim(); // used for the map position, never written out
      // The bugs Repo Man fixes: the repo's newest open "good first issue" issues, up to 3.
      rec.issues = (r.issues?.nodes ?? []).map(n => `#${n.number} ${(n.title ?? '').replace(/\s+/g, ' ').trim().slice(0, 72).trim()}`);
      const head = r.defaultBranchRef?.target;
      Object.assign(rec, treeList(head?.tree?.entries ?? []));
      rec.recent = (head?.history?.nodes ?? []).map(n => (n.messageHeadline ?? '').slice(0, 80)).filter(Boolean);
      out.push(rec);
    });
    console.log(`  metadata ${Math.min(i + size, picked.length)}/${picked.length}`);
  }
  return out;
}

// How much of each repo's file tree to ask for: 2 = top level plus each folder's children, 1 = top level, 0 = none.
const TREE = ['', 'tree { entries { name type } }', 'tree { entries { name type object { ... on Tree { entries { name type } } } } }'];

/** Fetches a batch of repos in one GraphQL call. Returns [candidate, repository or null] pairs. */
async function graphqlBatch(batch, depth) {
  const fields = batch.map((c, j) => {
    const [owner, name] = c.id.split('/');
    return `r${j}: repository(owner: ${JSON.stringify(owner)}, name: ${JSON.stringify(name)}) { ...F }`;
  }).join('\n');
  const query = `query {\n${fields}\n}\nfragment F on Repository { nameWithOwner description stargazerCount forkCount createdAt pushedAt isArchived isFork primaryLanguage { name } owner { login ... on User { location } ... on Organization { location } } issues(states: OPEN, labels: ["good first issue"], first: 3, orderBy: {field: CREATED_AT, direction: DESC}) { totalCount nodes { number title } } defaultBranchRef { target { ... on Commit { history(first: 6) { nodes { messageHeadline } } ${TREE[depth]} } } } }`;
  try {
    const res = await gh(`${API}/graphql`, { method: 'POST', body: JSON.stringify({ query }) }, false, 2);
    const body = await res.json();
    // A timeout can also come back as 200 with no data at all.
    if (!body.data) throw new Error(body.errors?.[0]?.message ?? 'no data');
    return batch.map((c, j) => [c, body.data[`r${j}`]]);
  } catch (e) {
    if (/rate limit/i.test(e.message)) throw e;
    if (batch.length > 1) {
      // The answer was too big for GitHub to put together in time: try each half on its own.
      const half = Math.ceil(batch.length / 2);
      console.log(`  splitting a batch of ${batch.length} (${e.message.slice(0, 60)})`);
      return [...await graphqlBatch(batch.slice(0, half), depth), ...await graphqlBatch(batch.slice(half), depth)];
    }
    if (depth > 0) {
      console.log(`  ${batch[0].id}: file tree too big, asking for less of it`);
      return graphqlBatch(batch, depth - 1);
    }
    console.log(`  skipped (GitHub kept failing): ${batch[0].id}`);
    return [];
  }
}

async function metadataRest(picked) {
  const out = [];
  for (const c of picked) {
    const res = await gh(`${API}/repos/${c.id}`, {}, true);
    if (!res.ok) { console.log(`  skipped (${res.status}): ${c.id}`); continue; }
    const r = await res.json();
    out.push(record(r.full_name, r.language ?? c.lang, r.stargazers_count, r.forks_count, r.created_at, r.pushed_at, r.archived, r.fork, 0, c.desc));
  }
  return out;
}

function record(id, lang, stars, forks, created, pushed, archived, isFork, gfi, desc) {
  return { id, group: groupOf(lang), lang: lang ?? '', stars, forks, created: (created ?? '').slice(0, 10), pushed: (pushed ?? '').slice(0, 10), archived: !!archived, isFork: !!isFork, gfi, desc: (desc ?? '').slice(0, 140), commits: 0, activity: '', tree: [], subtree: [], recent: [],
    place: 'The Cloud', cc: '', lat: 0, lon: 0, geoFrom: '', geoLevel: '', spread: [], issues: [] };
}

// Top-level files and folders for the building's interior: folders first (with a trailing /), at most 24.
// Each folder becomes a floor; subtree[i] lists that folder's own children (folders first), joined with '|'.
function treeList(entries) {
  const name = e => e.type === 'tree' ? `${e.name}/` : e.name;
  // Folders, then files; hidden ones (.github/, .gitignore) after the rest of their kind, since git sorts
  // them first and the caps below would otherwise keep them instead of the repo's own code.
  const order = list => {
    const hidden = e => e.name.startsWith('.');
    return [
      ...list.filter(e => e.type === 'tree' && !hidden(e)), ...list.filter(e => e.type === 'tree' && hidden(e)),
      ...list.filter(e => e.type === 'blob' && !hidden(e)), ...list.filter(e => e.type === 'blob' && hidden(e)),
    ];
  };
  const kids = e => order(e.object?.entries ?? []).slice(0, 16).map(name).join('|');
  // Up to 24 folders (the floors and rooms) and 12 files (the lobby's file list), so big repos keep both.
  const all = order(entries);
  const ordered = [...all.filter(e => e.type === 'tree').slice(0, 24), ...all.filter(e => e.type === 'blob').slice(0, 12)];
  return { tree: ordered.map(name), subtree: ordered.map(e => e.type === 'tree' ? kids(e) : '') };
}

// ---------- commit activity ----------

// stats/commit_activity gives 52 weeks x 7 days. GitHub answers 202 while it computes,
// so repos are retried in rounds. Results are cached per repo for a day.
async function addActivity(repos) {
  let pending = [...repos];
  for (let round = 1; round <= 4 && pending.length; round++) {
    const next = [];
    for (const r of pending) {
      const cacheFile = path.join(CACHE, `activity-${r.id.replace('/', '__')}.json`);
      let weeks = await readCache(cacheFile);
      if (!weeks) {
        const res = await gh(`${API}/repos/${r.id}/stats/commit_activity`, {}, true);
        if (res.status === 202) { next.push(r); continue; }
        if (!res.ok) { console.log(`  no activity (${res.status}): ${r.id}`); weeks = []; }
        else weeks = await res.json();
        if (Array.isArray(weeks) && weeks.length) await writeFile(cacheFile, JSON.stringify(weeks));
      }
      applyActivity(r, Array.isArray(weeks) ? weeks : []);
    }
    pending = next;
    if (pending.length) {
      console.log(`  round ${round}: ${pending.length} repos still computing on GitHub, waiting 20 s`);
      await sleep(20000);
    }
  }
  for (const r of pending) { console.log(`  gave up waiting: ${r.id}`); applyActivity(r, []); }
}

function applyActivity(r, weeks) {
  const days = [];
  for (const w of weeks.slice(-52)) days.push(...(w.days ?? [0, 0, 0, 0, 0, 0, 0]));
  while (days.length < 364) days.unshift(0);
  r.commits = days.reduce((a, b) => a + b, 0);
  r.activity = levels(days.slice(-364));
}

// Like the contribution graph: 0 for no commits, else quartiles of the active days.
function levels(days) {
  const active = days.filter(d => d > 0).sort((a, b) => a - b);
  if (!active.length) return '0'.repeat(days.length);
  const q = p => active[Math.min(active.length - 1, Math.floor(p * active.length))];
  const [q1, q2, q3] = [q(0.25), q(0.5), q(0.75)];
  return days.map(d => d === 0 ? '0' : d <= q1 ? '1' : d <= q2 ? '2' : d <= q3 ? '3' : '4').join('');
}

// ---------- synthetic test data ----------

function synthesize(c) {
  const h = hash(c.id);
  const year = 2008 + Math.min(18, Math.floor(Math.pow((h % 1000) / 1000, 0.8) * 19));
  const month = 1 + (h >> 10) % 12, day = 1 + (h >> 14) % 28;
  const recent = c.lastCommit >= '2026-10-01';
  const days = [];
  let s = h;
  for (let i = 0; i < 364; i++) {
    s = (s * 1103515245 + 12345) >>> 0;
    const busy = recent ? 0.55 : 0.12;
    days.push((s % 1000) / 1000 < busy ? 1 + (s >> 12) % 9 : 0);
  }
  return {
    id: c.id, group: groupOf(c.lang), lang: c.lang ?? '', stars: c.stars, forks: c.forks,
    created: `${year}-${String(month).padStart(2, '0')}-${String(day).padStart(2, '0')}`,
    pushed: c.lastCommit, archived: false, isFork: false, gfi: h % 7 === 0 ? 1 + h % 3 : 0,
    desc: c.desc.slice(0, 140), commits: days.reduce((a, b) => a + b, 0), activity: levels(days),
    ...synthTree(groupOf(c.lang), h), recent: synthCommits(h),
  };
}

const TREES = {
  js: ['.github/', 'src/', 'test/', 'docs/', 'scripts/', 'packages/', 'package.json', 'tsconfig.json', 'README.md', 'LICENSE'],
  py: ['.github/', 'src/', 'tests/', 'docs/', 'examples/', 'pyproject.toml', 'requirements.txt', 'README.md', 'LICENSE'],
  c: ['.github/', 'src/', 'include/', 'tests/', 'docs/', 'cmake/', 'CMakeLists.txt', 'Makefile', 'README.md', 'LICENSE'],
  rs: ['.github/', 'src/', 'crates/', 'tests/', 'benches/', 'Cargo.toml', 'Cargo.lock', 'README.md', 'LICENSE-MIT'],
  go: ['.github/', 'cmd/', 'internal/', 'pkg/', 'docs/', 'go.mod', 'go.sum', 'Makefile', 'README.md', 'LICENSE'],
  jvm: ['.github/', 'src/', 'gradle/', 'docs/', 'samples/', 'build.gradle.kts', 'settings.gradle.kts', 'README.md', 'LICENSE'],
  cs: ['.github/', 'src/', 'tests/', 'docs/', 'samples/', 'Directory.Build.props', 'global.json', 'README.md', 'LICENSE.txt'],
  rb: ['.github/', 'lib/', 'spec/', 'bin/', 'docs/', 'Gemfile', 'Rakefile', 'README.md', 'LICENSE'],
  php: ['.github/', 'src/', 'tests/', 'config/', 'docs/', 'composer.json', 'phpunit.xml', 'README.md', 'LICENSE'],
  other: ['.github/', 'docs/', 'assets/', 'scripts/', 'README.md', 'CONTRIBUTING.md', 'LICENSE'],
};

function synthTree(group, h) {
  const base = TREES[group] ?? TREES.other;
  const tree = base.filter((_, i) => i === 0 || ((h >> i) & 3) !== 0); // drop a few entries per repo
  const subtree = tree.map(e => e.endsWith('/') ? 'core/|utils/|index|README.md' : '');
  return { tree, subtree };
}

const COMMITS = ['fix: handle empty input', 'docs: update README', 'chore(deps): bump dependencies', 'feat: add config option',
  'refactor: simplify parser', 'test: cover edge cases', 'perf: cache lookups', 'ci: update workflow', 'fix: typo in error message',
  'feat: support new platform', 'build: update toolchain', 'revert: undo flaky change'];

function synthCommits(h) {
  return Array.from({ length: 6 }, (_, i) => COMMITS[(h >> (i * 3)) % COMMITS.length]);
}

function hash(text) {
  let h = 2166136261;
  for (const ch of text) { h ^= ch.charCodeAt(0); h = Math.imul(h, 16777619) >>> 0; }
  return h;
}

// ---------- where each repo comes from ----------

const WEEK = 7 * 24 * 3600 * 1000;

// Each repo's place on the map comes from the location its owner wrote on their GitHub profile. When that
// says nothing usable, it comes from where the repo's top contributors say they are, weighted by commits.
// The contributors' places also become the dim dots on the lobby map. Only places are written out:
// no logins and no profile text. Places are city-level at most (see geo.mjs).
async function addGeo(repos) {
  const gaz = await loadGazetteer(CACHE);
  const tops = await topContributors(repos);
  const where = await userLocations([...new Set(Object.values(tops).flat().map(c => c.login))]);
  const misses = new Map();
  const miss = text => misses.set(text, (misses.get(text) ?? 0) + 1);
  for (const r of repos) {
    const own = r._ownerLocation ? geocode(gaz, r._ownerLocation) : null;
    if (r._ownerLocation && !own) miss(r._ownerLocation);
    const located = [];
    for (const c of tops[r.id] ?? []) {
      const text = where[c.login];
      if (!text) continue;
      const p = geocode(gaz, text);
      if (p) located.push({ ...p, w: c.n }); else miss(text);
    }
    const pick = own ? { ...own, from: 'owner' } : fromContributors(located);
    Object.assign(r, {
      place: pick?.place ?? 'The Cloud', cc: pick?.cc ?? '', lat: pick?.lat ?? 0, lon: pick?.lon ?? 0,
      geoFrom: pick?.from ?? '', geoLevel: pick?.level ?? '', spread: spreadOf(located),
    });
  }
  await reportGeo(repos, misses);
}

// The country with the most commits among located contributors, then the most specific, busiest place in it.
function fromContributors(located) {
  if (!located.length) return null;
  const byCountry = new Map();
  for (const p of located) byCountry.set(p.cc, (byCountry.get(p.cc) ?? 0) + p.w);
  const cc = [...byCountry].sort((a, b) => b[1] - a[1])[0][0];
  const byPlace = new Map();
  for (const p of located.filter(q => q.cc === cc)) {
    const e = byPlace.get(p.place) ?? { ...p, w: 0 };
    e.w += p.w;
    byPlace.set(p.place, e);
  }
  const rank = { city: 3, state: 2, country: 1 };
  const best = [...byPlace.values()].sort((a, b) => rank[b.level] - rank[a.level] || b.w - a.w)[0];
  return { ...best, from: 'contributors' };
}

// Up to 6 contributor places, busiest first, flattened to [lat, lon, lat, lon, ...].
function spreadOf(located) {
  const byPlace = new Map();
  for (const p of located) {
    const e = byPlace.get(p.place) ?? { lat: p.lat, lon: p.lon, w: 0 };
    e.w += p.w;
    byPlace.set(p.place, e);
  }
  return [...byPlace.values()].sort((a, b) => b.w - a.w).slice(0, 6).flatMap(p => [p.lat, p.lon]);
}

// Top 10 human contributors per repo (bots skipped), cached for a week.
async function topContributors(repos) {
  const dir = path.join(CACHE, 'contributors');
  await mkdir(dir, { recursive: true });
  const out = {};
  let asked = 0;
  await eachLimit(repos, 4, async r => {
    const file = path.join(dir, `${r.id.replace('/', '__')}.json`);
    const hit = await readCache(file);
    if (hit && Date.now() - hit.at < WEEK) { out[r.id] = hit.list; return; }
    const res = await gh(`${API}/repos/${r.id}/contributors?per_page=15`, {}, true, 3);
    let list = [];
    if (res.status === 200) {
      const body = await res.json().catch(() => []);
      if (Array.isArray(body)) list = body.filter(c => c.type === 'User' && !/\[bot\]$/.test(c.login)).slice(0, 10).map(c => ({ login: c.login, n: c.contributions }));
    }
    out[r.id] = list;
    await writeFile(file, JSON.stringify({ at: Date.now(), list }));
    if (++asked % 200 === 0) console.log(`  contributors ${asked} repos asked`);
  });
  console.log(`Contributors: ${asked} repos asked, ${repos.length - asked} from the cache`);
  return out;
}

// The location on each contributor's profile, 50 profiles per GraphQL query, cached for a week.
async function userLocations(logins) {
  const file = path.join(CACHE, 'user-locations.json');
  const cache = (await readCache(file)) ?? {};
  const need = logins.filter(l => !cache[l] || Date.now() - cache[l].at > WEEK);
  for (let i = 0; i < need.length; i += 50) {
    const batch = need.slice(i, i + 50);
    const query = `query {\n${batch.map((l, j) => `u${j}: user(login: ${JSON.stringify(l)}) { location }`).join('\n')}\n}`;
    const res = await gh(`${API}/graphql`, { method: 'POST', body: JSON.stringify({ query }) }, true, 3);
    const body = await res.json().catch(() => ({}));
    if (!body.data) continue; // try these again next bake
    batch.forEach((l, j) => { cache[l] = { at: Date.now(), loc: (body.data[`u${j}`]?.location ?? '').trim() }; });
    if ((i / 50) % 40 === 39) console.log(`  contributor profiles ${Math.min(i + 50, need.length)}/${need.length}`);
  }
  await writeFile(file, JSON.stringify(cache));
  console.log(`Contributor profiles: ${need.length} asked, ${logins.length - need.length} from the cache`);
  return Object.fromEntries(logins.map(l => [l, cache[l]?.loc ?? '']));
}

async function reportGeo(repos, misses) {
  const n = test => repos.filter(test).length;
  const byCountry = {};
  for (const r of repos) if (r.cc) byCountry[r.cc] = (byCountry[r.cc] ?? 0) + 1;
  const lines = [
    `Places: ${n(r => r.geoFrom === 'owner')} from the owner's profile, ${n(r => r.geoFrom === 'contributors')} from top contributors, ${n(r => !r.geoFrom)} in The Cloud`,
    `  ${n(r => r.geoLevel === 'city')} cities, ${n(r => r.geoLevel === 'state')} states, ${n(r => r.geoLevel === 'country')} countries; ${n(r => r.spread.length)} repos with contributor dots`,
    `  top countries: ${Object.entries(byCountry).sort((a, b) => b[1] - a[1]).slice(0, 12).map(([k, v]) => `${k} ${v}`).join(', ')}`,
  ];
  console.log(lines.join('\n'));
  const top = [...misses].sort((a, b) => b[1] - a[1]);
  console.log(`  ${top.length} different locations matched no place (list in .cache/geo-report.txt)`);
  await writeFile(path.join(CACHE, 'geo-report.txt'), [...lines, '', 'Locations that matched no place, most common first:', ...top.map(([k, v]) => `${v}\t${k}`)].join('\n'));
}

async function eachLimit(items, limit, fn) {
  let next = 0;
  await Promise.all(Array.from({ length: limit }, async () => { while (next < items.length) await fn(items[next++]); }));
}

// ---------- output ----------

// The world outline the in-game maps draw (Natural Earth, public domain), next to city.json.
async function writeWorld() {
  const { points, starts } = await worldOutline(CACHE);
  const file = path.join(path.dirname(OUT), 'world.json');
  await writeFile(file, `{"source": "Natural Earth 1:110m coastlines and land borders (public domain), github.com/nvkelso/natural-earth-vector",\n"points": [${points.join(',')}],\n"starts": [${starts.join(',')}]}\n`);
  console.log(`Wrote the world outline to ${path.relative(process.cwd(), file)}: ${starts.length} lines, ${points.length / 2} points`);
}

async function writeCity(repos, bakedAt = new Date().toISOString()) {
  await mkdir(path.dirname(OUT), { recursive: true });
  const groups = GROUPS.map(g => ({ key: g.key, name: g.name, color: g.color, count: repos.filter(r => r.group === g.key).length }));
  const keep = ({ isFork, ...r }) => Object.fromEntries(Object.entries(r).filter(([k]) => !k.startsWith('_')));
  const lines = [
    '{',
    `"version": 1,`,
    `"bakedAt": ${JSON.stringify(bakedAt)},`,
    `"sample": ${MODE !== 'graphql' || repos.length < 100},`,
    `"source": ${JSON.stringify(MODE === 'synthetic' ? 'synthetic test data: real names and stars, made-up years and activity' : 'GitHub API')},`,
    `"groups": [`,
    groups.map(g => '  ' + JSON.stringify(g)).join(',\n'),
    `],`,
    `"repos": [`,
    repos.map(r => JSON.stringify(keep(r))).join(',\n'),
    `]`,
    '}',
  ];
  await writeFile(OUT, lines.join('\n') + '\n');
  const kb = Buffer.byteLength(lines.join('\n')) / 1024;
  console.log(`Wrote ${repos.length} buildings to ${path.relative(process.cwd(), OUT)} (${kb.toFixed(0)} KB)`);
  for (const g of groups) console.log(`  ${g.key.padEnd(6)} ${String(g.count).padStart(4)}  ${g.name}`);
}

// ---------- helpers ----------

async function gh(url, init = {}, allowError = false, tries = 5) {
  const headers = { ...HEADERS_BASE, ...(TOKEN ? { Authorization: `Bearer ${TOKEN}` } : {}), ...(init.body ? { 'Content-Type': 'application/json' } : {}) };
  for (let attempt = 0; attempt < tries; attempt++) {
    calls++;
    const res = await fetch(url, { ...init, headers });
    const remaining = Number(res.headers.get('x-ratelimit-remaining'));
    if ((res.status === 403 || res.status === 429) && remaining === 0) {
      const reset = Number(res.headers.get('x-ratelimit-reset')) * 1000;
      throw new Error(`GitHub rate limit reached; it resets at ${new Date(reset).toLocaleTimeString()}. Add a token or try later.`);
    }
    // Retry rate limits and server errors. Other 403s (like "too many contributors to list") are answers.
    const limited = res.status === 429 || res.status >= 500 ||
      (res.status === 403 && (res.headers.get('retry-after') || /rate limit/i.test(await res.clone().text())));
    if (limited) {
      const wait = Number(res.headers.get('retry-after')) * 1000 || 5000 * (attempt + 1);
      console.log(`  GitHub said ${res.status}; waiting ${wait / 1000} s`);
      await sleep(wait);
      continue;
    }
    if (!res.ok && !allowError && res.status !== 202) throw new Error(`${res.status} from ${url}`);
    return res;
  }
  throw new Error(`gave up on ${url}`);
}

async function cachedText(name, url) {
  const file = path.join(CACHE, name);
  if (existsSync(file)) return readFile(file, 'utf8');
  const res = await fetch(url, { headers: { 'User-Agent': 'repo-city-bake' } });
  if (!res.ok) throw new Error(`${res.status} from ${url}`);
  const text = await res.text();
  await writeFile(file, text);
  return text;
}

async function readCache(file) {
  if (!existsSync(file)) return null;
  try { return JSON.parse(await readFile(file, 'utf8')); } catch { return null; }
}

function parseCsv(text) {
  const rows = []; let row = []; let field = ''; let quoted = false;
  for (let i = 0; i < text.length; i++) {
    const ch = text[i];
    if (quoted) {
      if (ch === '"' && text[i + 1] === '"') { field += '"'; i++; }
      else if (ch === '"') quoted = false;
      else field += ch;
    } else if (ch === '"') quoted = true;
    else if (ch === ',') { row.push(field); field = ''; }
    else if (ch === '\n' || ch === '\r') {
      if (ch === '\r' && text[i + 1] === '\n') i++;
      row.push(field); rows.push(row); row = []; field = '';
    } else field += ch;
  }
  if (field || row.length) { row.push(field); rows.push(row); }
  return rows.filter(r => r.length > 1);
}

function parseArgs(list) {
  const out = {};
  for (let i = 0; i < list.length; i++) {
    const a = list[i];
    if (!a.startsWith('--')) continue;
    const key = a.slice(2);
    const next = list[i + 1];
    if (next && !next.startsWith('--')) { out[key] = next; i++; } else out[key] = true;
  }
  return out;
}

function sleep(ms) { return new Promise(r => setTimeout(r, ms)); }
