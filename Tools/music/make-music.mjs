// Renders Repo City's music with BeepBox's synth (beepbox/, johnnesky/beepbox @355e510, MIT):
// - the loops in Assets/RepoCity/Resources/Music (44.1 kHz, 16-bit stereo WAV): hub, the main theme (cities.mjs: the
//   title, the plaza, the credits); roam and run (songs.mjs), the fallback in a city whose own music hasn't loaded;
// - each city's theme, calm and full (cities.mjs), as Ogg Vorbis in Assets/RepoCity/Resources/Music/Cities/
//   <city>.<calm|full>.ogg (ffmpeg's libvorbis, quality 4), imported like the rest (AAC in the web build: a web build
//   can't decode an Ogg file it downloads itself, so they're no longer fetched from StreamingAssets);
// - the stings in Assets/RepoCity/Resources/Music/Stings: shift.<city> (Vela's shift into that city), full.<city> (the
//   push's SHIFT bar full there) and home (an extraction).
//   node --experimental-transform-types --no-warnings make-music.mjs [name or prefix ...]   (none: all of them)
// A loop plays three times and the middle one is kept, so its start already carries the reverb and echoes of its own
// end, and it repeats without a seam; a sting plays once with its tail. Every loop is set to the same loudness under a
// -1 dB ceiling; a city's calm and full are the same length, so the game can cross-fade between them in time.
import { register } from 'node:module';
import { mkdirSync, writeFileSync, rmSync } from 'node:fs';
import { execFileSync } from 'node:child_process';
import { tmpdir } from 'node:os';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
register(pathToFileURL(join(here, 'ts-resolve.mjs')).href);
const { Song, Synth } = await import(pathToFileURL(join(here, 'beepbox/synth/synth.ts')).href);
const { songs } = await import('./songs.mjs');
const { mainTheme, cityThemes, shiftSting, fullSting, homeSting } = await import('./cities.mjs');

// (REPO_MUSIC_OUT=<folder>: everything goes there instead, to listen before it goes in.)
const assets = join(here, '../../Assets'), trial = process.env.REPO_MUSIC_OUT;
const music = trial || join(assets, 'RepoCity/Resources/Music'), stings = trial || join(music, 'Stings'), cities = trial || join(music, 'Cities');
for (const d of [music, stings, cities]) mkdirSync(d, { recursive: true });
const rate = 44100, targetRms = Math.pow(10, -19 / 20), ceiling = Math.pow(10, -1 / 20);

const jobs = [
  { name: 'hub', make: mainTheme, loop: true, out: join(music, 'hub.wav') },
  { name: 'roam', make: songs.roam, loop: true, out: join(music, 'roam.wav') },
  { name: 'run', make: songs.run, loop: true, out: join(music, 'run.wav') },
];
for (const c of cityThemes)
  for (const v of ['calm', 'full']) jobs.push({ name: `${c.slug}.${v}`, make: () => c.make(v === 'calm'), loop: true, out: join(cities, `${c.slug}.${v}.ogg`) });
for (const c of cityThemes) {
  jobs.push({ name: `shift.${c.slug}`, make: () => shiftSting(c), loop: false, out: join(stings, `shift.${c.slug}.wav`) });
  jobs.push({ name: `full.${c.slug}`, make: () => fullSting(c), loop: false, out: join(stings, `full.${c.slug}.wav`) });
}
jobs.push({ name: 'home', make: homeSting, loop: false, out: join(stings, 'home.wav') });

const only = process.argv.slice(2);
const wanted = j => only.length === 0 || only.some(o => j.name === o || j.name.startsWith(o + '.') || j.name.startsWith(o));

function wav(l, r, gain) {
  const data = Buffer.alloc(l.length * 4);
  for (let i = 0; i < l.length; i++) {
    data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, l[i] * gain)) * 32767), i * 4);
    data.writeInt16LE(Math.round(Math.max(-1, Math.min(1, r[i] * gain)) * 32767), i * 4 + 2);
  }
  const head = Buffer.alloc(44);
  head.write('RIFF', 0); head.writeUInt32LE(36 + data.length, 4); head.write('WAVE', 8);
  head.write('fmt ', 12); head.writeUInt32LE(16, 16); head.writeUInt16LE(1, 20); head.writeUInt16LE(2, 22);
  head.writeUInt32LE(rate, 24); head.writeUInt32LE(rate * 4, 28); head.writeUInt16LE(4, 32); head.writeUInt16LE(16, 34);
  head.write('data', 36); head.writeUInt32LE(data.length, 40);
  return Buffer.concat([head, data]);
}

for (const job of jobs) {
  if (!wanted(job)) continue;
  const song = new Song();
  song.fromJsonObject(job.make());
  const synth = new Synth(song);
  const bar = synth.getSamplesPerBar();
  let l, r;
  if (job.loop) {
    synth.loopRepeatCount = 2;
    const loop = Math.round(bar * song.loopLength); // samples (a bar needn't be whole)
    const L = new Float32Array(loop * 3), R = new Float32Array(loop * 3);
    synth.synthesize(L, R, loop * 3, true);
    l = L.subarray(loop, loop * 2); r = R.subarray(loop, loop * 2);
  } else {
    synth.loopRepeatCount = 0;
    const length = Math.round(bar * song.barCount);
    l = new Float32Array(length); r = new Float32Array(length);
    synth.synthesize(l, r, length, true);
  }
  const bad = l.findIndex(v => Number.isNaN(v));
  if (bad >= 0) throw new Error(`${job.name}: the synth gave NaN from sample ${bad} (bar ${Math.floor(bad / bar)})`);
  let sum = 0, peak = 0;
  for (let i = 0; i < l.length; i++) {
    sum += l[i] * l[i] + r[i] * r[i];
    peak = Math.max(peak, Math.abs(l[i]), Math.abs(r[i]));
  }
  const rms = Math.sqrt(sum / (2 * l.length));
  const gain = Math.min(targetRms / Math.max(rms, 1e-9), ceiling / Math.max(peak, 1e-9));
  const bytes = wav(l, r, gain);
  if (job.out.endsWith('.ogg')) {
    const tmp = join(tmpdir(), `repo-city-${job.name}.wav`);
    writeFileSync(tmp, bytes);
    execFileSync('ffmpeg', ['-y', '-loglevel', 'error', '-i', tmp, '-c:a', 'libvorbis', '-q:a', '4', job.out]);
    rmSync(tmp);
  } else writeFileSync(job.out, bytes);
  console.log(`${job.name}: ${(l.length / rate).toFixed(2)} s, ${song.tempo} bpm, ${song.barCount} bars, rms ${(20 * Math.log10(rms)).toFixed(1)} dB, ` +
              `peak ${(20 * Math.log10(peak)).toFixed(1)} dB, gain ${(20 * Math.log10(gain)).toFixed(1)} dB`);
}
