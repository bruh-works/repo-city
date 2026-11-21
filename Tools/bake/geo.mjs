// Repo City: where each repo comes from.
//
// GitHub profiles have a free-text "location": "Portland, OR", "Hangzhou, China", "北京", "Earth".
// This turns that text into a place on the map, offline, from public data hosted on GitHub:
//   - dr5hn/countries-states-cities-database (ODbL-1.0): countries with names in about 20 languages,
//     states and provinces with their codes ("OR", "QC"), and about 150k cities with population and
//     native names. https://github.com/dr5hn/countries-states-cities-database
//   - Natural Earth 1:110m (nvkelso/natural-earth-vector, public domain): the world outline the game
//     draws. https://github.com/nvkelso/natural-earth-vector
//
// Places are never finer than a city, and positions are rounded to 0.1 degrees (about 10 km).

import { existsSync } from 'node:fs';
import { mkdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import zlib from 'node:zlib';

const DR = 'https://raw.githubusercontent.com/dr5hn/countries-states-cities-database/master';
const DR_RELEASE = 'https://github.com/dr5hn/countries-states-cities-database/releases/latest/download';
const NE = 'https://raw.githubusercontent.com/nvkelso/natural-earth-vector/master/geojson';

const LEVEL = { country: 1, state: 2, city: 3 };
// Some counties carry their whole region's population (Wuxi County, Chongqing: 7.4M), so cities get a nudge.
const TYPE_BONUS = { capital: 0.2, city: 0.15, municipality: 0.1, town: 0.05 };

// Text that says "nowhere in particular". These repos go to The Cloud.
const NOT_A_PLACE = new Set([
  'earth', 'planet earth', 'the earth', 'world', 'the world', 'worldwide', 'world wide', 'global', 'globe', 'everywhere',
  'anywhere', 'remote', 'remotely', 'internet', 'the internet', 'internets', 'the internets', 'online', 'cloud', 'the cloud',
  'web', 'the web', 'localhost', '127 0 0 1', '0 0 0 0', '::1', 'home', 'universe', 'the universe', 'galaxy', 'milky way',
  'github', 'decentralized', 'distributed', 'all over the world', 'around the world', 'all around the world', 'ethereum',
  'blockchain', 'the matrix', 'matrix', 'cyberspace', 'metaverse', 'mars', 'moon', 'space', 'here', 'there', 'unknown',
  'n a', 'na', 'none', 'null', 'undefined', 'nowhere', 'somewhere', 'europe', 'asia', 'africa', 'north america',
  'south america', 'latin america', 'oceania', 'middle east', 'eu', 'emea', 'apac', 'latam', 'überall', 'uberall',
  'everywhere and nowhere', 'in the cloud', 'on the internet', 'remote first', 'fully remote', 'global remote',
]);

// Country names people use that the dataset doesn't list.
const COUNTRY_ALIASES = {
  'usa': 'US', 'us': 'US', 'u s': 'US', 'u s a': 'US', 'america': 'US', 'united states': 'US', 'united states of america': 'US',
  'uk': 'GB', 'u k': 'GB', 'great britain': 'GB', 'britain': 'GB', 'england': 'GB', 'scotland': 'GB', 'wales': 'GB',
  'northern ireland': 'GB', 'uae': 'AE', 'prc': 'CN', 'mainland china': 'CN', '中國': 'CN', '中国大陆': 'CN',
  'korea': 'KR', 'south korea': 'KR', 'republic of korea': 'KR', '한국': 'KR', '대한민국': 'KR', 'north korea': 'KP',
  'russia': 'RU', 'russian federation': 'RU', 'the netherlands': 'NL', 'holland': 'NL', 'nederland': 'NL',
  'deutschland': 'DE', 'czech republic': 'CZ', 'czechia': 'CZ', 'cesko': 'CZ', 'turkiye': 'TR', 'turkey': 'TR',
  'vietnam': 'VN', 'viet nam': 'VN', 'taiwan': 'TW', '台灣': 'TW', '台湾': 'TW', 'hong kong': 'HK', 'hk': 'HK',
  'hong kong sar': 'HK', '香港': 'HK', 'macau': 'MO', 'macao': 'MO', 'ivory coast': 'CI', 'espana': 'ES', 'italia': 'IT',
  'brasil': 'BR', 'schweiz': 'CH', 'suisse': 'CH', 'svizzera': 'CH', 'osterreich': 'AT', 'sverige': 'SE', 'norge': 'NO',
  'danmark': 'DK', 'suomi': 'FI', 'polska': 'PL', 'magyarorszag': 'HU', 'ellada': 'GR', 'eire': 'IE', 'bharat': 'IN',
  'nippon': 'JP', 'nihon': 'JP', 'persia': 'IR', 'burma': 'MM', 'swaziland': 'SZ', 'macedonia': 'MK',
};

// A whole location that is shorthand for one place.
const WHOLE_ALIASES = {
  'sf': 'san francisco, ca, us', 'san francisco bay area': 'san francisco, ca, us', 'bay area': 'san francisco, ca, us',
  'sf bay area': 'san francisco, ca, us', 'the bay area': 'san francisco, ca, us', 'silicon valley': 'san jose, ca, us',
  'nyc': 'new york city, ny, us', 'new york': 'new york city, ny, us', 'new york, ny': 'new york city, ny, us',
  'new york city': 'new york city, ny, us', 'la': 'los angeles, ca, us', 'pdx': 'portland, or, us',
  'dc': 'washington d c, dc, us', 'washington dc': 'washington d c, dc, us', 'washington d c': 'washington d c, dc, us',
  'sfo': 'san francisco, ca, us', 'uc berkeley': 'berkeley, ca, us',
};

// A city name people use that the dataset spells another way. Both spellings are tried.
const CITY_ALIASES = {
  'sf': 'san francisco', 'bay area': 'san francisco', 'san francisco bay area': 'san francisco', 'sf bay area': 'san francisco',
  'silicon valley': 'san jose', 'nyc': 'new york city', 'new york': 'new york city', 'bangalore': 'bengaluru',
  'bengaluru': 'bangalore', 'bombay': 'mumbai', 'peking': 'beijing', 'kiev': 'kyiv', 'kyiv': 'kiev',
  'st petersburg': 'saint petersburg', 'washington dc': 'washington d c',
  'den haag': 'the hague', 'munchen': 'munich', 'koln': 'cologne', 'wien': 'vienna', 'praha': 'prague', 'roma': 'rome',
  'milano': 'milan', 'lisboa': 'lisbon', 'warszawa': 'warsaw', 'bucuresti': 'bucharest', 'zuerich': 'zurich',
  'gotenburg': 'gothenburg', 'goteborg': 'gothenburg', 'saigon': 'ho chi minh city', 'hcmc': 'ho chi minh city',
};

// Words around a place name that aren't part of it.
const FILLER = /^(the|greater|based in|living in|live in|located in|from|currently in|currently|near|remote in|remote from|remote|hq in|hq)\s+|\s+(area|metro area|metropolitan area|metro|region|remote|hq|headquarters)$/;

/** Lowercase, accents off, punctuation to spaces: "Zürich" -> "zurich", "Xi'an" -> "xian", "St.-Gallen" -> "st gallen". */
export function norm(s) {
  return String(s ?? '').normalize('NFKD').replace(/[̀-ͯ]/g, '').normalize('NFC').toLowerCase()
    .replace(/[’'`´]/g, '').replace(/[.\-_()[\]"“”]/g, ' ').replace(/\s+/g, ' ').trim();
}

// "北京市" -> "北京", "서울특별시" -> "서울": native names often carry the kind of place on the end.
function stripSuffix(native) {
  return String(native ?? '').replace(/(特別市|特别市|特別區|特别行政区|特別行政區|自治区|自治區|特別市|광역시|특별시|특별자치시|市|區|区|縣|县|県|郡|町|村|省|州|시|군|구|도)$/u, '');
}

function variants(t) {
  const out = [t];
  const s = t.replace(FILLER, '').replace(FILLER, '').trim();
  if (s && s !== t) out.push(s);
  if (/^([a-z] ){1,2}[a-z]$/.test(t)) out.push(t.replace(/ /g, '')); // "b c" (from "B.C.") -> "bc"
  return out;
}

const push = (map, key, value) => { if (!key) return; const list = map.get(key); if (list) list.push(value); else map.set(key, [value]); };

async function cached(cacheDir, name, url, gzip = false) {
  const file = path.join(cacheDir, name);
  if (existsSync(file)) return readFile(file, 'utf8');
  const res = await fetch(url, { headers: { 'User-Agent': 'repo-city-bake' } });
  if (!res.ok) throw new Error(`${res.status} from ${url}`);
  const buf = Buffer.from(await res.arrayBuffer());
  const text = (gzip ? zlib.gunzipSync(buf) : buf).toString('utf8');
  await mkdir(cacheDir, { recursive: true });
  await writeFile(file, text);
  return text;
}

/** Rows of a CSV file as objects keyed by the header row. */
function csvObjects(text) {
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
  const [head, ...body] = rows.filter(r => r.length > 1);
  return body.map(r => Object.fromEntries(head.map((h, i) => [h, r[i] ?? ''])));
}

/** Loads (and caches) the gazetteer: countries, states and cities, indexed by normalized name. */
export async function loadGazetteer(cacheDir) {
  const [countriesJson, statesCsv, citiesCsv] = await Promise.all([
    cached(cacheDir, 'dr5hn-countries.json', `${DR}/json/countries.json`),
    cached(cacheDir, 'dr5hn-states.csv', `${DR}/csv/states.csv`),
    cached(cacheDir, 'dr5hn-cities.csv', `${DR_RELEASE}/csv-cities.csv.gz`, true),
  ]);
  const g = { country: new Map(), countryKeys: new Map(), states: new Map(), stateCodes: new Map(), cities: new Map() };

  for (const c of JSON.parse(countriesJson)) {
    if (!c.iso2) continue;
    g.country.set(c.iso2, { cc: c.iso2, name: c.name, lat: +c.latitude, lon: +c.longitude });
    for (const key of [c.name, c.iso2, c.iso3, c.native, ...Object.values(c.translations ?? {})])
      if (key) g.countryKeys.set(norm(key), c.iso2);
  }
  for (const [key, cc] of Object.entries(COUNTRY_ALIASES)) g.countryKeys.set(norm(key), cc);

  for (const s of csvObjects(statesCsv)) {
    const st = { cc: s.country_code, code: s.iso2 || s.state_code || '', name: s.name, lat: +s.latitude, lon: +s.longitude };
    if (!st.cc || !Number.isFinite(st.lat) || !Number.isFinite(st.lon) || (st.lat === 0 && st.lon === 0)) continue;
    push(g.states, norm(st.name), st);
    if (s.native) push(g.states, norm(stripSuffix(s.native)), st);
    if (st.code && st.code.length <= 3 && !/^\d+$/.test(st.code)) push(g.stateCodes, norm(st.code), st);
  }

  for (const c of csvObjects(citiesCsv)) {
    const city = { name: c.name, cc: c.country_code, st: c.state_code ?? '', sn: c.state_name ?? '', lat: +c.latitude, lon: +c.longitude, pop: +c.population || 0, type: c.type ?? '' };
    if (!city.cc || !Number.isFinite(city.lat) || !Number.isFinite(city.lon)) continue;
    const key = norm(city.name);
    push(g.cities, key, city);
    if (c.native) {
      for (const n of new Set([norm(c.native), norm(stripSuffix(c.native))])) if (n && n !== key) push(g.cities, n, city);
    }
  }
  return g;
}

function countryCodes(g, t) {
  const out = new Set();
  for (const v of variants(t)) { const cc = g.countryKeys.get(v); if (cc) out.add(cc); }
  return [...out];
}

function stateMatches(g, t, allowCodes) {
  const out = [];
  for (const v of variants(t)) {
    out.push(...(g.states.get(v) ?? []));
    if (allowCodes && v.length <= 3) out.push(...(g.stateCodes.get(v) ?? []));
  }
  return out;
}

function cityCandidates(g, t) {
  const out = new Set();
  for (const v of variants(t)) {
    for (const c of g.cities.get(v) ?? []) out.add(c);
    if (CITY_ALIASES[v]) for (const c of g.cities.get(CITY_ALIASES[v]) ?? []) out.add(c);
  }
  return [...out];
}

const round1 = v => Math.round(v * 10) / 10;
const DISPLAY = { HK: 'Hong Kong', MO: 'Macau' };
const countryName = (g, cc) => DISPLAY[cc] ?? g.country.get(cc)?.name ?? cc;

// lat/lon are rounded for the city file; exactLat/exactLon (a city's own center, public) are for building real cities.
function cityResult(g, c) {
  const country = countryName(g, c.cc);
  const where = norm(c.name) === norm(country) ? country // city-states: "Singapore", not "Singapore, Singapore"
    : c.cc === 'US' && c.st ? `${c.name}, ${c.st}, ${country}` : `${c.name}, ${country}`;
  return { level: 'city', cc: c.cc, lat: round1(c.lat), lon: round1(c.lon), exactLat: c.lat, exactLon: c.lon, place: where };
}
function stateResult(g, s) {
  return { level: 'state', cc: s.cc, lat: round1(s.lat), lon: round1(s.lon), place: `${s.name}, ${countryName(g, s.cc)}` };
}
function countryResult(g, cc) {
  const c = g.country.get(cc);
  return c ? { level: 'country', cc, lat: round1(c.lat), lon: round1(c.lon), place: countryName(g, cc) } : null;
}

// One comma-separated reading of a location: find the most specific place the parts agree on.
function resolveTokens(g, tokens) {
  const info = tokens.map(t => ({ t, countries: countryCodes(g, t), states: stateMatches(g, t, tokens.length > 1), cities: cityCandidates(g, t) }));

  // A city, checked against what the other parts say (country, state).
  for (let i = 0; i < info.length; i++) {
    if (!info[i].cities.length) continue;
    const others = info.filter((_, j) => j !== i);
    const hintCountries = new Set(others.flatMap(o => o.countries.length ? o.countries : o.states.map(s => s.cc)));
    const hintStates = others.flatMap(o => o.states);
    let best = null, bestScore = -1;
    for (const c of info[i].cities) {
      let score = 0;
      if (hintCountries.has(c.cc)) score += 3;
      if (hintStates.some(s => s.cc === c.cc && (s.code === c.st || norm(s.name) === norm(c.sn)))) score += 3;
      if (others.length && score === 0) continue; // the other parts rule this one out
      score += Math.log10(1 + c.pop) / 10 + (TYPE_BONUS[c.type] ?? 0); // then the bigger place, cities over counties
      if (score > bestScore) { best = c; bestScore = score; }
    }
    if (!best) continue;
    // A country's name isn't a small town that shares it ("China, ME", "Georgia, VT").
    if (info[i].countries.length && best.pop < 1e6 && others.length) continue;
    // A lone name that is also a country or a state means that, unless the city is big ("Singapore", "Seoul").
    if (!others.length && best.pop < 1e6 && (info[i].countries.length || info[i].states.length)) break;
    return cityResult(g, best);
  }

  // A state or province, if one is named, in the country another part names (if any).
  for (const o of info) {
    const otherCountries = new Set(info.filter(p => p !== o).flatMap(p => p.countries));
    let states = o.states;
    if (otherCountries.size) states = states.filter(s => otherCountries.has(s.cc));
    else if (o.countries.length) continue; // a lone country name ("Georgia") means the country
    if (states.length) return stateResult(g, states[0]);
  }

  // A country.
  for (const o of info) if (o.countries.length) return countryResult(g, o.countries[0]);
  return null;
}

function resolveAlternative(g, text) {
  let key = norm(text);
  if (!key) return null;
  if (NOT_A_PLACE.has(key)) return null;
  key = WHOLE_ALIASES[key] ?? key;
  const tokens = key.split(',')
    .map(t => t.replace(/\b\d+\b/g, ' ').replace(/\s+/g, ' ').trim()) // postal codes: "Berkeley, CA 94703"
    .filter(t => t && !NOT_A_PLACE.has(t));
  if (!tokens.length) return null;
  // A city whose own name has a comma in it: "Washington, D.C." is the city "Washington D.C.".
  for (let i = 0; i + 1 < tokens.length; i++) {
    const joined = `${tokens[i]} ${tokens[i + 1]}`;
    if (g.cities.has(joined)) tokens.splice(i, 2, joined);
  }
  let r = resolveTokens(g, tokens);
  // No commas: "San Francisco CA", "Berlin Germany". Try splitting the last words off.
  if (!r && tokens.length === 1 && tokens[0].includes(' ')) {
    const words = tokens[0].split(' ');
    for (let k = 1; k <= Math.min(3, words.length - 1) && !r; k++)
      r = resolveTokens(g, [words.slice(0, -k).join(' '), words.slice(-k).join(' ')]);
  }
  return r;
}

/**
 * Where a GitHub profile location points: { level: 'city'|'state'|'country', cc, lat, lon, place } or null.
 * "Seattle / Twisp, WA" tries each part and keeps the most specific; flag emoji count as countries.
 */
export function geocode(g, text) {
  if (!text) return null;
  let s = String(text);
  const flags = [...s.matchAll(/([\u{1F1E6}-\u{1F1FF}])([\u{1F1E6}-\u{1F1FF}])/gu)]
    .map(m => String.fromCharCode(m[1].codePointAt(0) - 0x1F1E6 + 65, m[2].codePointAt(0) - 0x1F1E6 + 65));
  s = s.replace(/https?:\/\/\S+|www\.\S+|\S+@\S+\.\S+|@[\w-]+/g, ' ')
       .replace(/[\p{Extended_Pictographic}\u{1F1E6}-\u{1F1FF}️‍]/gu, ' ');
  let best = null;
  for (const alt of s.split(/\s*(?:\/|\||;|·|•| - | – | — |\n)\s*/)) {
    const r = resolveAlternative(g, alt);
    if (r && (!best || LEVEL[r.level] > LEVEL[best.level])) best = r;
  }
  if (!best) for (const cc of flags) { best = countryResult(g, cc); if (best) break; }
  return best;
}

/** The world outline for the in-game maps: Natural Earth 1:110m coastlines and land borders as polylines. */
export async function worldOutline(cacheDir) {
  const layers = await Promise.all(['ne_110m_coastline', 'ne_110m_admin_0_boundary_lines_land']
    .map(n => cached(cacheDir, `${n}.geojson`, `${NE}/${n}.geojson`).then(JSON.parse)));
  const points = [], starts = [];
  const add = line => {
    const start = points.length / 2;
    let lastX = NaN, lastY = NaN;
    for (const [lon, lat] of line) {
      const x = round1(lon), y = round1(lat);
      if (x === lastX && y === lastY) continue;
      points.push(x, y); lastX = x; lastY = y;
    }
    if (points.length / 2 - start >= 2) starts.push(start); else points.length = start * 2;
  };
  for (const layer of layers)
    for (const f of layer.features) {
      const geom = f.geometry;
      if (geom?.type === 'LineString') add(geom.coordinates);
      else if (geom?.type === 'MultiLineString') geom.coordinates.forEach(add);
    }
  return { points, starts };
}
