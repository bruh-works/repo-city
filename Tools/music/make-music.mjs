// Renders Repo City's music (songs.mjs) with BeepBox's synth (beepbox/, johnnesky/beepbox @355e510, MIT) into seamless
// loops: Assets/RepoCity/Resources/Music/<song>.wav, 44.1 kHz, 16-bit stereo.
//   node --experimental-transform-types --no-warnings make-music.mjs [hub] [roam] [run]
// Each song plays its loop three times and the middle one is kept, so its start already carries the reverb and echoes
// of its own end, and it repeats without a seam. Every song is set to the same loudness under a -1 dB ceiling.
import { register } from 'node:module';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
register(pathToFileURL(join(here, 'ts-resolve.mjs')).href);
const { Song, Synth } = await import(pathToFileURL(join(here, 'beepbox/synth/synth.ts')).href);
const { songs } = await import('./songs.mjs');

const out = join(here, '../../Assets/RepoCity/Resources/Music');
mkdirSync(out, { recursive: true });
const rate = 44100, targetRms = Math.pow(10, -19 / 20), ceiling = Math.pow(10, -1 / 20);
const only = process.argv.slice(2);

for (const [name, make] of Object.entries(songs)) {
  if (only.length && !only.includes(name)) continue;
  const song = new Song();
  song.fromJsonObject(make());
  const synth = new Synth(song);
  synth.loopRepeatCount = 2;
  const loop = Math.round(synth.getSamplesPerBar() * song.loopLength); // samples a bar needn't be whole
  const L = new Float32Array(loop * 3), R = new Float32Array(loop * 3);
  synth.synthesize(L, R, loop * 3, true);
  const bad = L.findIndex(v => Number.isNaN(v));
  if (bad >= 0) throw new Error(`${name}: the synth gave NaN from sample ${bad} (bar ${Math.floor(bad / synth.getSamplesPerBar())})`);
  const l = L.subarray(loop, loop * 2), r = R.subarray(loop, loop * 2);

  let sum = 0, peak = 0;
  for (let i = 0; i < loop; i++) {
    sum += l[i] * l[i] + r[i] * r[i];
    peak = Math.max(peak, Math.abs(l[i]), Math.abs(r[i]));
  }
  const rms = Math.sqrt(sum / (2 * loop));
  const gain = Math.min(targetRms / Math.max(rms, 1e-9), ceiling / Math.max(peak, 1e-9));

  const data = Buffer.alloc(loop * 4);
  for (let i = 0; i < loop; i++) {
    data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, l[i] * gain)) * 32767), i * 4);
    data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, r[i] * gain)) * 32767), i * 4 + 2);
  }
  const head = Buffer.alloc(44);
  head.write('RIFF', 0); head.writeUInt32LE(36 + data.length, 4); head.write('WAVE', 8);
  head.write('fmt ', 12); head.writeUInt32LE(16, 16); head.writeUInt16LE(1, 20); head.writeUInt16LE(2, 22);
  head.writeUInt32LE(rate, 24); head.writeUInt32LE(rate * 4, 28); head.writeUInt16LE(4, 32); head.writeUInt16LE(16, 34);
  head.write('data', 36); head.writeUInt32LE(data.length, 40);
  writeFileSync(join(out, `${name}.wav`), Buffer.concat([head, data]));
  console.log(`${name}: ${(loop / rate).toFixed(1)} s, ${song.tempo} bpm, rms ${(20 * Math.log10(rms)).toFixed(1)} dB, ` +
              `peak ${(20 * Math.log10(peak)).toFixed(1)} dB, gain ${(20 * Math.log10(gain)).toFixed(1)} dB`);
}
