// Renders Repo City's warning sounds with chr15m/jsfxr (the Unlicense; copied unchanged in ./jsfxr): the synth settings
// in sounds.json, our own, become 44.1 kHz 16-bit mono WAVs in Assets/RepoCity/Resources/Sounds, where GameSounds plays
// them. Only the WAVs ship.
//   node Tools/sounds/make-sounds.mjs [name ...]     (no names: all of them)
import { createRequire } from 'node:module';
import { readFileSync, writeFileSync, mkdirSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const require = createRequire(import.meta.url);
const jsfxr = require('./jsfxr/sfxr.js');
const out = join(here, '..', '..', 'Assets', 'RepoCity', 'Resources', 'Sounds');
const { sounds } = JSON.parse(readFileSync(join(here, 'sounds.json'), 'utf8'));

// jsfxr's noise comes from Math.random: seeded by the sound's name, the same settings always make the same file.
function seeded(text) {
  let h = 2166136261;
  for (const c of text) h = Math.imul(h ^ c.charCodeAt(0), 16777619);
  return () => {
    h = (h + 0x6d2b79f5) | 0;
    let t = Math.imul(h ^ (h >>> 15), 1 | h);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

mkdirSync(out, { recursive: true });
const only = process.argv.slice(2);
const unknown = only.filter((n) => !(n in sounds));
if (unknown.length) {
  console.error(`No such sound: ${unknown.join(', ')}. Known: ${Object.keys(sounds).join(', ')}`);
  process.exit(1);
}
const random = Math.random;
for (const [name, def] of Object.entries(sounds)) {
  if (only.length && !only.includes(name)) continue;
  const params = new jsfxr.Params();
  for (const [key, value] of Object.entries(def)) if (key !== 'for') params[key] = value;
  params.sample_rate = 44100;
  params.sample_size = 16;
  Math.random = seeded(name);
  let wave;
  try {
    wave = new jsfxr.SoundEffect(params).generate();
  } finally {
    Math.random = random;
  }
  const bytes = Buffer.from(wave.wav);
  writeFileSync(join(out, `${name}.wav`), bytes);
  let peak = 0;
  for (const s of wave.buffer) peak = Math.max(peak, Math.abs(s));
  const seconds = wave.buffer.length / params.sample_rate;
  console.log(`${name}.wav  ${seconds.toFixed(2)} s  peak ${peak.toFixed(2)}  clipped ${wave.clipping}  ${bytes.length} bytes`);
}
