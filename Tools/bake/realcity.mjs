#!/usr/bin/env node
// Repo City: bake a real city.
//
// Downloads the OpenStreetMap vector tiles around the repos placed in and near a city, and freezes them into the
// game's StreamingAssets. The game rebuilds that city's real streets and buildings, in code style, from these files,
// without asking a map server anything while you play.
//
//   node realcity.mjs --city "Palo Alto, CA, United States" [--slug palo-alto] [--reach 4.5] [--margin 1.4]
//
//   --reach   repos whose place is within this many km of the city join it (Menlo Park joins Palo Alto)
//   --margin  km of map kept around each of those places
//   --center lat,lon [--center-name "..."]   center the city (and its repos' towers) there instead, e.g. Dubai on
//             the OpenStreetMap place "Burj Khalifa" rather than its city point by the Creek
//
// Each city sits at its OpenStreetMap place point (its downtown), not the gazetteer's position, which can be off by
// kilometers. The tiles carry everything the game draws: buildings, streets and their names, water and parks.
//
// Tiles: OpenFreeMap (github.com/hyperknot/openfreemap), OpenMapTiles schema, zoom 14.
// Map data © OpenStreetMap contributors (ODbL), © OpenMapTiles. The game shows this credit in the city.

import { readFile, writeFile, mkdir } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { loadGazetteer, geocode } from './geo.mjs';
import { readTile, tileToLatLon } from './mvt.mjs';

const here = path.dirname(fileURLToPath(import.meta.url));
const args = parseArgs(process.argv.slice(2));
const ZOOM = 14;
const REACH_KM = Number(args.reach ?? 4.5);
const MARGIN_KM = Number(args.margin ?? 1.4);
const CACHE = path.resolve(here, '.cache');
const CITY_JSON = path.resolve(here, '../../Assets/RepoCity/Data/city.json');
const OUT_ROOT = path.resolve(here, '../../Assets/StreamingAssets/RealCities');
const HEADERS = { 'User-Agent': 'repo-city-bake' };

main().catch(e => { console.error(`\nReal city bake failed: ${e.message}`); process.exit(1); });

async function main() {
  if (!args.city) throw new Error('pass --city, for example --city "Palo Alto, CA, United States"');
  const gaz = await loadGazetteer(CACHE);
  const tileJson = await (await fetch('https://tiles.openfreemap.org/planet', { headers: HEADERS })).json();
  const template = tileJson.tiles[0];
  const version = (template.match(/planet\/([^/]+)\//) ?? [])[1] ?? 'unknown';
  const centers = await loadCenters();

  const found = geocode(gaz, args.city);
  if (!found || found.level !== 'city') throw new Error(`"${args.city}" isn't a city the gazetteer knows`);
  // --center lat,lon [--center-name "..."]: put the city somewhere else than its place point, like a downtown
  // OpenStreetMap names as its own place (Dubai's point is by the Creek; its towers stand around the Burj Khalifa).
  const given = args.center ? args.center.split(',').map(Number) : null;
  if (given && (given.length !== 2 || given.some(v => !Number.isFinite(v)))) throw new Error('--center takes lat,lon');
  const anchor = given
    ? { place: found.place, lat: given[0], lon: given[1], from: `centered on ${args['center-name'] ?? `${given[0]}, ${given[1]}`}` }
    : await centerOf(found, template, centers);
  const name = anchor.place.split(',')[0].trim();
  const slug = args.slug ?? name.toLowerCase().replace(/\./g, '').replace(/[^a-z0-9]+/g, '-').replace(/^-+|-+$/g, ''); // Washington D.C. -> washington-dc
  console.log(`Real city: ${anchor.place} (${anchor.lat.toFixed(5)}, ${anchor.lon.toFixed(5)}, ${anchor.from})`);

  // The repos placed in or near it, each at its own city's center.
  const city = JSON.parse(await readFile(CITY_JSON, 'utf8'));
  const placeOf = new Map();
  const repos = [];
  for (const r of city.repos) {
    if (!r.geoFrom || r.geoLevel !== 'city') continue;
    if (!placeOf.has(r.place)) placeOf.set(r.place, geocode(gaz, r.place));
    const p = placeOf.get(r.place);
    if (!p || p.level !== 'city' || km(found.exactLat, found.exactLon, p.exactLat, p.exactLon) > REACH_KM) continue;
    const c = given && p.place === found.place ? anchor : await centerOf(p, template, centers);
    repos.push({ id: r.id, place: r.place, lat: round6(c.lat), lon: round6(c.lon), from: r.geoFrom });
  }
  await saveCenters(centers);
  const places = [...new Set(repos.map(r => r.place))];
  console.log(`  ${repos.length} repos in ${places.length} places: ${places.join('; ')}`);

  // Zoom-14 tiles covering every one of those places.
  const tiles = new Map();
  for (const [lat, lon] of [[anchor.lat, anchor.lon], ...repos.map(r => [r.lat, r.lon])]) {
    const dLat = MARGIN_KM / 111.32, dLon = MARGIN_KM / (111.32 * Math.cos(lat * Math.PI / 180));
    const [x0, y0] = tileOf(lat + dLat, lon - dLon), [x1, y1] = tileOf(lat - dLat, lon + dLon);
    for (let x = x0; x <= x1; x++) for (let y = y0; y <= y1; y++) tiles.set(`${x}_${y}`, [x, y]);
  }
  const list = [...tiles.values()].sort((a, b) => a[1] - b[1] || a[0] - b[0]);

  // Download and freeze them.
  const dir = path.join(OUT_ROOT, slug);
  await mkdir(dir, { recursive: true });
  let bytes = 0;
  for (const [x, y] of list) {
    const res = await fetch(template.replace('{z}', ZOOM).replace('{x}', x).replace('{y}', y), { headers: HEADERS });
    if (!res.ok) throw new Error(`${res.status} for tile ${ZOOM}/${x}/${y}`);
    let buf = Buffer.from(await res.arrayBuffer());
    if (buf[0] === 0x1f && buf[1] === 0x8b) buf = zlib.gunzipSync(buf);
    await writeFile(path.join(dir, `${ZOOM}_${x}_${y}.pbf`), buf);
    bytes += buf.length;
    await new Promise(r => setTimeout(r, 120)); // be gentle with a free service
  }
  console.log(`  ${list.length} tiles at zoom ${ZOOM}, ${(bytes / 1048576).toFixed(1)} MB, OpenFreeMap build ${version}`);

  const manifest = {
    version: 1, name, slug, place: anchor.place, lat: round6(anchor.lat), lon: round6(anchor.lon), center: anchor.from, zoom: ZOOM,
    tileX: list.map(t => t[0]), tileY: list.map(t => t[1]),
    source: `OpenFreeMap tiles ${version}, OpenMapTiles schema`,
    attribution: '© OpenStreetMap contributors · © OpenMapTiles · OpenFreeMap',
    bakedAt: new Date().toISOString(),
    repos,
  };
  await writeFile(path.join(dir, 'manifest.json'), JSON.stringify(manifest, null, 1));

  // The list of baked cities the game reads at start.
  const indexFile = path.join(OUT_ROOT, 'index.json');
  const index = existsSync(indexFile) ? JSON.parse(await readFile(indexFile, 'utf8')) : { cities: [] };
  const entry = { slug, name, place: anchor.place, repoIds: repos.map(r => r.id) };
  const at = index.cities.findIndex(c => c.slug === slug);
  if (at >= 0) index.cities[at] = entry; else index.cities.push(entry); // a re-bake keeps the city's place in the list
  await writeFile(indexFile, JSON.stringify(index, null, 1));
  console.log(`Wrote ${path.relative(process.cwd(), dir)} and the index (${index.cities.length} cities)`);
}

// A city's center as OpenStreetMap marks it: the city's place point (usually its downtown or city hall), read from
// the zoom-10 tile around the gazetteer's position. Gazetteer positions can sit kilometers away (Toronto's is in
// Forest Hill, 5.6 km from City Hall). Falls back to the gazetteer when OpenStreetMap has no point by that name nearby.
async function centerOf(g, template, centers) {
  const key = g.place;
  if (!centers[key]) {
    const cityName = norm(g.place.split(',')[0]);
    const z = 10;
    const [x, y] = tileOf(g.exactLat, g.exactLon, z);
    let best = null;
    try {
      const res = await fetch(template.replace('{z}', z).replace('{x}', x).replace('{y}', y), { headers: HEADERS });
      let buf = Buffer.from(await res.arrayBuffer());
      if (buf[0] === 0x1f && buf[1] === 0x8b) buf = zlib.gunzipSync(buf);
      const layer = readTile(buf).place;
      for (const f of layer?.features ?? []) {
        if (!['city', 'town', 'village'].includes(f.props.class)) continue;
        // "New York" for New York City, "Washington" for Washington D.C.: the map's name can be the start of ours.
        const same = n => { if (!n) return false; const m = norm(n); return m === cityName || cityName.startsWith(m + ' '); };
        if (![f.props.name, f.props.name_en, f.props['name:latin']].some(same)) continue;
        const [lat, lon] = tileToLatLon(z, x, y, f.geometry[0][0][0], f.geometry[0][0][1], layer.extent);
        const d = km(g.exactLat, g.exactLon, lat, lon);
        if (d < 25 && (!best || d < best.d)) best = { lat, lon, d };
      }
      await new Promise(r => setTimeout(r, 120));
    } catch (e) {
      console.warn(`  (no OpenStreetMap center for ${key}: ${e.message})`);
    }
    centers[key] = best ? { lat: round6(best.lat), lon: round6(best.lon), from: `OpenStreetMap place, ${best.d.toFixed(1)} km from the gazetteer's` }
                        : { lat: round6(g.exactLat), lon: round6(g.exactLon), from: 'gazetteer' };
  }
  return { place: g.place, ...centers[key] };
}

const CENTERS_FILE = path.join(CACHE, 'city-centers.json');
async function loadCenters() { return existsSync(CENTERS_FILE) ? JSON.parse(await readFile(CENTERS_FILE, 'utf8')) : {}; }
async function saveCenters(c) { await mkdir(CACHE, { recursive: true }); await writeFile(CENTERS_FILE, JSON.stringify(c, null, 1)); }

function norm(s) { return s.normalize('NFD').replace(/[̀-ͯ]/g, '').toLowerCase().replace(/[^a-z0-9]+/g, ' ').trim(); }

function tileOf(lat, lon, zoom = ZOOM) {
  const n = 2 ** zoom, r = lat * Math.PI / 180;
  return [Math.floor((lon + 180) / 360 * n), Math.floor((1 - Math.log(Math.tan(r) + 1 / Math.cos(r)) / Math.PI) / 2 * n)];
}

function km(lat1, lon1, lat2, lon2) {
  const dy = (lat2 - lat1) * 111.32, dx = (lon2 - lon1) * 111.32 * Math.cos((lat1 + lat2) / 2 * Math.PI / 180);
  return Math.hypot(dx, dy);
}

function round6(v) { return Math.round(v * 1e6) / 1e6; }

function parseArgs(list) {
  const out = {};
  for (let i = 0; i < list.length; i++) {
    if (!list[i].startsWith('--')) continue;
    const next = list[i + 1];
    if (next && !next.startsWith('--')) { out[list[i].slice(2)] = next; i++; } else out[list[i].slice(2)] = true;
  }
  return out;
}
