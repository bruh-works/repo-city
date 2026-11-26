// Repo City's sonic brand (the user's Nov 26 amendments, item 4: story/Shift amendments 2026-11-26.md, "Music"): a theme
// for each city and a main theme that visits them all, our own songs written as BeepBox song JSON and rendered by
// make-music.mjs with BeepBox's own synth (beepbox/, MIT).
// - The motif, "RE-po CI-ty SHIFT": scale degrees 1 3 5 4, then b6 over the major chord on b6, which is the dominant of
//   the key a semitone up, so every SHIFT leads into the next key. Rhythm on the 16-step bar: 0 (3), 3 (1), 4 (3),
//   7 (1), 8 (8). In A minor: A C E D, then F over F major.
// - The cities sit a semitone apart in mission order: Bb minor (Toronto) up to F minor (Washington).
// - Each city theme: 16 bars, the motif once a loop in its lead, Repo City's layer (the data blips, bitcrushed hats),
//   in two arrangements of the same song: calm (Travel and leads: no drums) and full (missions and contracts).
// - The main theme (title, plaza, credits): A minor at 90 bpm, 80 bars: an intro, eight 8-bar city sections each a
//   semitone up, each ending in its shift bar, and a homecoming.
// - Stings: the shift out of Dispatch (-ty SHIFT into the destination's key), the SHIFT bar full (a 3-note rise to the
//   city's SHIFT note), and extraction (the whole motif in A minor on the chip lead).
// Notes are placed in beats on BeepBox's freehand grid (24 ticks a beat), 4 beats a bar.
import { p } from './songs.mjs';

const { Config } = await import(new URL('./beepbox/synth/SynthConfig.ts', import.meta.url).href);

const T = 24;
const PITCH_MAX = Config.maxPitch;

// ---------- notes ----------

const P = x => typeof x === 'number' ? x : p(x);

// A note (or a chord of up to 4) from beat `at` for `len` beats at volume `vol` (0-100), fading to `end`, bending by
// `bend` semitones over its length.
function n(pitches, at, len, vol = 90, end = null, bend = 0) {
  const ps = (Array.isArray(pitches) ? pitches : [pitches]).map(P);
  const a = Math.round(at * T), b = Math.max(a + 1, Math.round((at + len) * T));
  return { pitches: ps, points: [{ tick: a, pitchBend: 0, volume: vol }, { tick: b, pitchBend: bend, volume: end ?? vol }] };
}

// A note with its own shape: points [beat after `at`, bend, volume], the first at 0.
function shaped(pitches, at, points) {
  const ps = (Array.isArray(pitches) ? pitches : [pitches]).map(P);
  return { pitches: ps, points: points.map(([b, bend, vol]) => ({ tick: Math.round((at + b) * T), pitchBend: bend, volume: vol })) };
}

// A bar's notes in order, none overlapping (a note runs into the next is cut where it starts), in range.
function fix(notes, drum) {
  const list = notes.filter(Boolean).map(x => ({ pitches: [...x.pitches], points: x.points.map(q => ({ ...q })) }));
  list.sort((a, b) => a.points[0].tick - b.points[0].tick);
  for (let i = 0; i < list.length; i++) {
    const x = list[i];
    for (const ps of x.pitches) {
      if (drum ? ps < 0 || ps > 11 : ps < 0 || ps > PITCH_MAX) throw new Error(`pitch ${ps} out of range`);
    }
    if (x.pitches.length > 4) throw new Error('more than 4 pitches in a note');
    const next = list[i + 1];
    if (next && next.points[0].tick < x.points[x.points.length - 1].tick) {
      const cut = next.points[0].tick;
      if (cut <= x.points[0].tick) { list.splice(i + 1, 1); i--; continue; } // (same start: the later one goes)
      while (x.points.length > 2 && x.points[x.points.length - 2].tick >= cut) x.points.splice(x.points.length - 2, 1);
      x.points[x.points.length - 1].tick = cut;
    }
    // (a note running past its bar's end stops there)
    while (x.points.length > 2 && x.points[x.points.length - 2].tick >= 4 * T) x.points.splice(x.points.length - 2, 1);
    if (x.points[x.points.length - 1].tick > 4 * T) x.points[x.points.length - 1].tick = 4 * T;
    if (x.points[0].tick >= 4 * T) throw new Error(`a note starts past its bar (${x.points[0].tick})`);
  }
  return list;
}

// A channel from what each bar plays: bars(i) gives its notes, or { notes, inst } (inst: one instrument's index, or a
// list of them played together). The same bar twice shares one pattern; an empty bar is none.
function channel(type, instruments, bars, count) {
  const patterns = [], sequence = [], seen = new Map();
  for (let i = 0; i < count; i++) {
    let r = bars(i), inst = [0];
    if (r && !Array.isArray(r)) { inst = Array.isArray(r.inst) ? r.inst : [r.inst ?? 0]; r = r.notes; }
    const notes = fix(r || [], type === 'drum');
    if (notes.length === 0) { sequence.push(0); continue; }
    const key = JSON.stringify([inst, notes]);
    if (!seen.has(key)) { patterns.push({ notes, instruments: inst.map(k => k + 1) }); seen.set(key, patterns.length); }
    sequence.push(seen.get(key));
  }
  const c = { type, instruments, patterns, sequence };
  if (type === 'pitch') c.octaveScrollBar = 2;
  return c;
}

function song(bpm, channels, bars, { patternInstruments = false, layered = false } = {}) {
  return {
    format: 'BeepBox', version: 9, scale: 'expert', key: 'C', introBars: 0, loopBars: bars, beatsPerBar: 4, ticksPerBeat: T,
    beatsPerMinute: bpm, layeredInstruments: layered, patternInstruments, channels: [
      ...channels.filter(c => c && c.type === 'pitch'), ...channels.filter(c => c && c.type === 'drum'),
    ],
  };
}

// ---------- instruments ----------

function inst(type, volume, o = {}) {
  return Object.assign({ type, volume, effects: [], fadeInSeconds: 0, fadeOutTicks: 6, envelopes: [] }, o);
}
const lp = (hz, gain = 1) => [{ type: 'low-pass', cutoffHz: hz, linearGain: gain }];
const hp = (hz, gain = 1) => [{ type: 'high-pass', cutoffHz: hz, linearGain: gain }];
const ALG = i => Config.algorithms[i].name;
const FB = i => Config.feedbacks[i].name;
function FREQ(m) {
  if (m === '~1') return Config.operatorFrequencies[1].name;
  if (m === '~2') return Config.operatorFrequencies[3].name;
  const f = Config.operatorFrequencies.find(x => x.mult === m && x.hzOffset === 0);
  if (!f) throw new Error(`no ${m}x operator`);
  return f.name;
}
const ops = list => list.map(([m, a]) => ({ frequency: FREQ(m), amplitude: a }));
const env = (target, envelope, index) => index === undefined ? { target, envelope } : { target, envelope, index };
// 28 harmonics (0-100) from the first few given, the rest falling away.
const harm = (first, tail = 0) => Array.from({ length: 28 }, (_, i) => i < first.length ? first[i] : Math.max(0, Math.round(tail * Math.pow(0.8, i - first.length))));

const I = {
  // The Repo City sounds (the hub's): pad, data blips, the PWM lead, the pulse bass, the bitcrushed hats.
  pad: (vol = 60, hz = 1600, reverb = 75) => inst('chip', vol, {
    wave: 'double saw', unison: 'hum', effects: ['transition type', 'note filter', 'chorus', 'reverb'], transition: 'continue',
    noteFilter: lp(hz, 0.7), chorus: 70, reverb, fadeInSeconds: 0.4, fadeOutTicks: 72 }),
  hum: (vol = 80) => inst('chip', vol, {
    wave: 'double saw', unison: 'hum', effects: ['transition type', 'note filter', 'reverb'], transition: 'continue',
    noteFilter: lp(420, 1), reverb: 40, fadeInSeconds: 1.2, fadeOutTicks: 96 }),
  blip: (vol = 40) => inst('chip', vol, {
    wave: '1/8 pulse', unison: 'none', effects: ['echo', 'reverb'], echoSustain: 60, echoDelayBeats: 0.5, reverb: 60, fadeOutTicks: -3 }),
  pwm: (vol = 60) => inst('PWM', vol, {
    pulseWidth: 35, effects: ['vibrato', 'echo', 'reverb'], vibrato: 'delayed', echoSustain: 50, echoDelayBeats: 0.5, reverb: 55,
    fadeInSeconds: 0.02, fadeOutTicks: 24 }),
  chipLead: (vol = 70) => inst('chip', vol, {
    wave: 'square', unison: 'none', effects: ['vibrato', 'echo', 'reverb'], vibrato: 'light', echoSustain: 35, echoDelayBeats: 0.75,
    reverb: 40, fadeOutTicks: 12 }),
  pulseBass: (vol = 80) => inst('chip', vol, {
    wave: '1/4 pulse', unison: 'none', effects: ['note filter'], noteFilter: lp(900, 1), fadeOutTicks: 3 }),
  crushHat: (vol = 40) => inst('noise', vol, {
    wave: 'white', effects: ['note filter', 'bitcrusher'], noteFilter: hp(5000, 1), bitcrusherOctave: 3, bitcrusherQuantization: 60,
    fadeOutTicks: -3 }),
  kick: (vol = 100) => inst('chip', vol, { wave: 'triangle', unison: 'none', effects: ['note filter'], noteFilter: lp(400, 1), fadeOutTicks: -3 }),
  snare: (vol = 70, crush = false) => inst('noise', vol, {
    wave: 'white', effects: crush ? ['reverb', 'bitcrusher'] : ['reverb'], reverb: 25, bitcrusherOctave: 4, bitcrusherQuantization: 40,
    fadeOutTicks: 12 }),
  // Toronto: sub bass, the lonely FM electric piano, snow.
  sub: (vol = 100) => inst('chip', vol, { wave: 'triangle', unison: 'none', effects: ['note filter'], noteFilter: lp(240, 1), fadeInSeconds: 0.02, fadeOutTicks: 24 }),
  epiano: (vol = 60) => inst('FM', vol, {
    algorithm: ALG(5), feedbackType: FB(0), feedbackAmplitude: 0, operators: ops([[1, 15], [1, 11], [1, 7], [13, 4]]),
    effects: ['chorus', 'echo', 'reverb'], chorus: 40, echoSustain: 35, echoDelayBeats: 0.75, reverb: 60, fadeOutTicks: 48,
    envelopes: [env('operatorAmplitude', 'decay 2', 2), env('operatorAmplitude', 'decay 1', 3), env('noteVolume', 'decay 3')] }),
  snap: (vol = 60) => inst('noise', vol, {
    wave: 'white', effects: ['note filter', 'bitcrusher', 'reverb'], noteFilter: hp(2200, 1), bitcrusherOctave: 4.5, bitcrusherQuantization: 50,
    reverb: 50, fadeOutTicks: -3 }),
  // Palo Alto: 80s home-computer arpeggios, FM bass, a crunchy garage power chord.
  arp: (vol = 50, wave = 'square') => inst('chip', vol, { wave, unison: 'none', effects: ['echo'], echoSustain: 25, echoDelayBeats: 0.375, fadeOutTicks: 3 }),
  fmBass: (vol = 80) => inst('FM', vol, {
    algorithm: ALG(2), feedbackType: FB(0), feedbackAmplitude: 3, operators: ops([[1, 15], [1, 9], [2, 4], [1, 0]]),
    effects: ['note filter'], noteFilter: lp(1500, 1), fadeOutTicks: 6, envelopes: [env('operatorAmplitude', 'decay 2', 1)] }),
  powerChord: (vol = 60) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 55, harmonics: harm([100, 70, 55, 45, 30, 25, 18, 12], 10),
    effects: ['chord type', 'distortion', 'note filter', 'reverb'], chord: 'strum', distortion: 75, noteFilter: lp(3400, 1), reverb: 20, fadeOutTicks: 6 }),
  // San Francisco: the organ, fuzz guitar, tambourine, a cable car's bell, a wobbly tape lead.
  organ: (vol = 60) => inst('harmonics', vol, {
    unison: 'none', harmonics: harm([100, 80, 0, 60, 0, 40, 0, 30, 0, 0, 0, 20]), effects: ['transition type', 'vibrato', 'chorus', 'reverb'],
    transition: 'continue', vibrato: 'light', chorus: 75, reverb: 80, fadeInSeconds: 0.05, fadeOutTicks: 24 }),
  fuzz: (vol = 55) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 70, harmonics: harm([100, 60, 45, 35, 25, 20], 12), effects: ['distortion', 'echo', 'reverb'],
    distortion: 90, echoSustain: 40, echoDelayBeats: 0.5, reverb: 75, fadeOutTicks: 12 }),
  tapeLead: (vol = 70) => inst('chip', vol, {
    wave: 'rounded', unison: 'none', effects: ['vibrato', 'bitcrusher', 'echo', 'reverb'], vibrato: 'shaky', bitcrusherOctave: 1.5,
    bitcrusherQuantization: 20, echoSustain: 60, echoDelayBeats: 0.75, reverb: 80, fadeInSeconds: 0.03, fadeOutTicks: 24 }),
  bell: (vol = 60) => inst('FM', vol, {
    algorithm: ALG(0), feedbackType: FB(0), feedbackAmplitude: 0, operators: ops([[1, 15], [4, 7], ['~2', 5], [11, 3]]),
    effects: ['reverb'], reverb: 65, fadeOutTicks: 72,
    envelopes: [env('operatorAmplitude', 'decay 2', 1), env('operatorAmplitude', 'decay 1', 3), env('noteVolume', 'decay 2')] }),
  tambourine: (vol = 45) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'reverb'], noteFilter: hp(6000, 1), reverb: 30, fadeOutTicks: 6 }),
  bass: (vol = 90, wave = 'triangle', hz = 700, out = 6) => inst('chip', vol, { wave, unison: 'none', effects: ['note filter'], noteFilter: lp(hz, 1), fadeOutTicks: out }),
  // New York: jazz electric piano chords, walking bass, the subway chime, a muted trumpet, vinyl that's bit noise.
  walk: (vol = 90) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 35, harmonics: harm([100, 55, 25, 12, 6]), effects: ['note filter'], noteFilter: lp(900, 1), fadeOutTicks: 6 }),
  trumpet: (vol = 65) => inst('FM', vol, {
    algorithm: ALG(4), feedbackType: FB(1), feedbackAmplitude: 4, operators: ops([[1, 15], [1, 8], [2, 3], [1, 0]]),
    effects: ['vibrato', 'note filter', 'reverb'], vibrato: 'delayed', noteFilter: lp(1800, 1), reverb: 45, fadeInSeconds: 0.03, fadeOutTicks: 12,
    envelopes: [env('operatorAmplitude', 'flare 2', 1)] }),
  crackle: (vol = 25) => inst('noise', vol, { wave: 'retro', effects: ['bitcrusher'], bitcrusherOctave: 5, bitcrusherQuantization: 80, fadeOutTicks: -3 }),
  // Hangzhou: guzheng plucks, the dizi, the erhu, a woodblock, a bitcrushed shimmer.
  guzheng: (vol = 60) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 62, harmonics: harm([100, 75, 60, 50, 42, 35, 28, 22, 18], 14), effects: ['echo', 'reverb'],
    echoSustain: 45, echoDelayBeats: 0.5, reverb: 55, fadeOutTicks: 24 }),
  dizi: (vol = 65) => inst('chip', vol, {
    wave: 'rounded', unison: 'none', effects: ['vibrato', 'echo', 'reverb'], vibrato: 'delayed', echoSustain: 30, echoDelayBeats: 0.75,
    reverb: 65, fadeInSeconds: 0.05, fadeOutTicks: 24 }),
  erhu: (vol = 55) => inst('chip', vol, {
    wave: 'sawtooth', unison: 'bowed', effects: ['vibrato', 'note filter', 'reverb'], vibrato: 'heavy', noteFilter: lp(2200, 0.8), reverb: 55,
    fadeInSeconds: 0.12, fadeOutTicks: 36 }),
  woodblock: (vol = 50) => inst('noise', vol, { wave: 'clang', effects: ['note filter'], noteFilter: hp(1800, 1), fadeOutTicks: -3 }),
  shimmer: (vol = 45) => inst('chip', vol, {
    wave: 'triangle', unison: 'shimmer', effects: ['transition type', 'bitcrusher', 'chorus', 'reverb'], transition: 'continue',
    bitcrusherOctave: 2, bitcrusherQuantization: 45, chorus: 80, reverb: 85, fadeInSeconds: 0.6, fadeOutTicks: 72 }),
  // Dubai: the oud, the qanun, the darbuka, glass bells, a sand riser.
  oud: (vol = 65) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 48, harmonics: harm([100, 85, 50, 40, 22, 15], 6), effects: ['note filter', 'reverb'], noteFilter: lp(2600, 1),
    reverb: 40, fadeOutTicks: 12 }),
  qanun: (vol = 50) => inst('Picked String', vol, {
    unison: 'shimmer', stringSustain: 55, harmonics: harm([100, 80, 70, 55, 45, 38, 30, 24, 18, 14], 12), effects: ['echo', 'reverb'],
    echoSustain: 25, echoDelayBeats: 0.25, reverb: 45, fadeOutTicks: 12 }),
  doum: (vol = 100) => inst('chip', vol, { wave: 'triangle', unison: 'none', effects: ['note filter', 'reverb'], noteFilter: lp(600, 1), reverb: 20, fadeOutTicks: -3 }),
  tek: (vol = 55) => inst('noise', vol, { wave: 'hollow', effects: ['reverb'], reverb: 20, fadeOutTicks: -3 }),
  clap: (vol = 50) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'reverb'], noteFilter: lp(4500, 1), reverb: 45, fadeOutTicks: 6 }),
  sand: (vol = 45) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'bitcrusher'], noteFilter: lp(3000, 1), bitcrusherOctave: 4, bitcrusherQuantization: 70, fadeInSeconds: 0.4, fadeOutTicks: 24 }),
  // Sydney: surf guitar, waves, gulls, brushes.
  surf: (vol = 60) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 72, harmonics: harm([100, 55, 40, 30, 22, 16], 8), effects: ['echo', 'reverb'], echoSustain: 45, echoDelayBeats: 0.375,
    reverb: 95, fadeOutTicks: 24, envelopes: [env('noteVolume', 'tremolo1')] }),
  surfPick: (vol = 60) => inst('Picked String', vol, {
    unison: 'none', stringSustain: 72, harmonics: harm([100, 55, 40, 30, 22, 16], 8), effects: ['echo', 'reverb'], echoSustain: 45, echoDelayBeats: 0.375,
    reverb: 95, fadeOutTicks: 24 }),
  waves: (vol = 50) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'bitcrusher', 'reverb'], noteFilter: lp(900, 1), bitcrusherOctave: 3.5, bitcrusherQuantization: 30, reverb: 60, fadeInSeconds: 1.2, fadeOutTicks: 96 }),
  gull: (vol = 35) => inst('chip', vol, { wave: 'triangle', unison: 'none', effects: ['echo', 'reverb'], echoSustain: 40, echoDelayBeats: 0.5, reverb: 70, fadeOutTicks: 12 }),
  brush: (vol = 35) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'reverb'], noteFilter: lp(5000, 1), reverb: 35, fadeInSeconds: 0.05, fadeOutTicks: 24 }),
  // Washington: go-go congas and roto-toms, the cowbell, timbales, brass call and response.
  conga: (vol = 75) => inst('chip', vol, { wave: 'triangle', unison: 'none', effects: ['bitcrusher', 'reverb'], bitcrusherOctave: 4.5, bitcrusherQuantization: 35, reverb: 25, fadeOutTicks: -3 }),
  cowbell: (vol = 45) => inst('FM', vol, {
    algorithm: ALG(6), feedbackType: FB(0), feedbackAmplitude: 0, operators: ops([[2, 13], [3, 12], [1, 0], [1, 0]]),
    effects: ['note filter'], noteFilter: hp(500, 1), fadeOutTicks: -3, envelopes: [env('noteVolume', 'decay 1')] }),
  timbale: (vol = 50) => inst('noise', vol, { wave: 'buzz', effects: ['reverb'], reverb: 35, fadeOutTicks: -3 }),
  brass: (vol = 60) => inst('chip', vol, {
    wave: 'sawtooth', unison: 'shimmer', effects: ['note filter', 'reverb'], noteFilter: lp(2400, 1), reverb: 35, fadeInSeconds: 0.03, fadeOutTicks: 6 }),
  // The shift: a riser and a short glitch.
  riser: (vol = 50) => inst('noise', vol, { wave: 'white', effects: ['note filter', 'bitcrusher'], noteFilter: lp(5000, 1), bitcrusherOctave: 3, bitcrusherQuantization: 50, fadeInSeconds: 0.5, fadeOutTicks: -3 }),
  supersaw: (vol = 55) => inst('supersaw', vol, {
    pulseWidth: 50, dynamism: 70, spread: 60, shape: 0, effects: ['transition type', 'note filter', 'reverb'], transition: 'continue',
    noteFilter: lp(2600, 0.8), reverb: 60, fadeInSeconds: 0.2, fadeOutTicks: 48 }),
};

// ---------- the motif and Repo City's layer ----------

/** The motif from `at` in a bar: degrees 1 3 5 4 b6 of `tonic` (`third` 3 or 4; `fourth` 5, or 4 for a pentatonic). */
function motif(tonic, third, fourth = 5, vol = 85, at = 0) {
  const t = P(tonic);
  return [n(t, at, 0.75, vol), n(t + third, at + 0.75, 0.25, vol - 12), n(t + 7, at + 1, 0.75, vol), n(t + fourth, at + 1.75, 0.25, vol - 12),
          n(t + 8, at + 2, 2, vol, vol - 30)];
}
/** "-ty SHIFT": the motif's last two notes (degree 4, then b6 for two beats), from beat `at`. */
function tyShift(tonic, fourth = 5, vol = 85, at = 1.75) {
  const t = P(tonic);
  return [n(t + fourth, at, 0.25, vol - 12), n(t + 8, at + 0.25, 4 - at - 0.25, vol, vol - 25)];
}
/** The major chord on b6 (the dominant of the key a semitone up), voiced around `low`. */
function shiftChord(tonic, low = 'F3') {
  let r = P(tonic) + 8;
  while (r < P(low)) r += 12;
  while (r >= P(low) + 12) r -= 12;
  return [r, r + 4, r + 7];
}
// The hub's sparse "data" figure, every other bar, from the chord's tones up high.
function dataBlips(chord, i, vol = 55) {
  const c = chord.map(P);
  let top = c.map(x => { while (x < P('C6')) x += 12; while (x > P('B6')) x -= 12; return x; });
  if (i % 4 === 1) return [n(top[2 % top.length], 2.5, 0.25, vol), n(top[1 % top.length], 3, 0.25, vol - 10)];
  if (i % 4 === 3) return [n(top[0], 1.5, 0.25, vol), n(top[2 % top.length], 2, 0.25, vol - 10), n(top[1 % top.length], 3.5, 0.25, vol - 20)];
  return [];
}
// Bitcrushed hats: 8ths (or 16ths), the offbeats louder.
function hats(i, sixteenths = false, vol = 45) {
  const step = sixteenths ? 0.25 : 0.5, out = [];
  for (let b = 0; b < 4; b += step) out.push(n(11, b, step * 0.5, (b % 1 === 0.5 ? vol : vol - 15)));
  return out;
}
const kickNote = (at, vol = 100, pitch = 'E3') => n(pitch, at, 0.5, vol, 0, -24);

// The chord at bar i from a list of [bars, chord] runs.
function chordAt(runs, i) {
  let k = 0;
  for (const [bars, c] of runs) { if (i < k + bars) return c; k += bars; }
  return runs[runs.length - 1][1];
}
const up = (c, o = 12) => c.map(x => P(x) + o);

// ---------- the eight cities ----------

// Each city's song: (calm) => song. Calm leaves the drums out (and thins what's busy); both are the same length, so the
// game crossfades between them in time.

function toronto(calm) {
  // Bb minor, 72 bpm, half-time: late-night R&B.
  const bm9 = ['Db3', 'F3', 'Ab3', 'C4'], gb = ['Db3', 'F3', 'Gb3', 'Bb3'], ebm9 = ['Gb3', 'Bb3', 'Db4', 'F4'], f7 = ['Eb3', 'A3', 'C4'];
  const runs = [[2, bm9], [2, gb], [2, ebm9], [2, f7], [2, bm9], [2, gb], [1, bm9], [1, gb], [1, ebm9], [1, f7]];
  const roots = i => P(chordAt([[2, 'Bb1'], [2, 'Gb1'], [2, 'Eb2'], [2, 'F1'], [2, 'Bb1'], [2, 'Gb1'], [1, 'Bb1'], [1, 'Gb1'], [1, 'Eb2'], [1, 'F1']], i));
  const tune = [
    [['F5', 0, 1], ['Db5', 1, 0.5], ['Bb4', 1.5, 2.5]],
    [['Ab4', 0, 1.5], ['Bb4', 1.5, 0.5], ['Db5', 2, 2]],
    [['Gb5', 0, 1], ['F5', 1, 0.5], ['Db5', 1.5, 1], ['Bb4', 2.5, 1.5]],
    [['C5', 0, 3], ['Db5', 3, 1]],
  ];
  return song(72, [
    channel('pitch', [I.pad(60, 1300, 90)], i => i === 12 ? [n(bm9, 0, 2, 55), n(shiftChord('Bb4', 'Bb2'), 2, 2, 60)] : [n(chordAt(runs, i), 0, 4, 55, 50)], 16),
    channel('pitch', [I.sub(calm ? 80 : 100)], i => i === 12 ? [n(roots(i), 0, 2, 90), n(P('Gb1'), 2, 2, 90)] : [n(roots(i), 0, i % 2 === 0 ? 3 : 4, 90, 70)], 16),
    channel('pitch', [I.epiano(60)], i => {
      if (i === 12) return motif('Bb4', 3, 5, 85);
      if (i >= 8 && i < 12) return tune[i - 8].map(([nm, at, len]) => n(nm, at, len, 70, 45));
      if (i < 8 && i % 2 === 1) return [n(up(chordAt(runs, i)).slice(1), 2.5, 1.5, 45, 25)];
      return [];
    }, 16),
    channel('pitch', [I.blip(30)], i => {
      // Snow: high glassy blips, a few a bar.
      const s = [['Bb6', 0.5], ['F6', 1.75], ['Db6', 3], ['Ab6', 2.25], ['C7', 0.75], ['Eb6', 3.5]];
      return [n(s[i % 6][0], s[i % 6][1], 0.25, 40), n(s[(i + 3) % 6][0], s[(i + 3) % 6][1], 0.25, 30)];
    }, 16),
    channel('pitch', [I.blip(35)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.kick(90)], i => [kickNote(0, 95), ...(i % 2 === 1 ? [kickNote(2.75, 70)] : [])], 16),
    calm ? null : channel('drum', [I.snap(55)], i => [n(5, 2, 0.25, 80), ...(i % 4 === 3 ? [n(5, 3.5, 0.25, 50)] : [])], 16),
    calm ? null : channel('drum', [I.crushHat(30)], i => hats(i, false, 40), 16),
  ], 16);
}

function paloAlto(calm) {
  // B major, 120 bpm: garage-startup optimism, chip already.
  const B = ['B2', 'D#3', 'F#3'], Gm = ['G#2', 'B2', 'D#3'], E = ['E3', 'G#3', 'B3'], Fs = ['F#2', 'A#2', 'C#3'];
  const runs = [[2, B], [2, Gm], [2, E], [2, Fs], [2, B], [2, Gm], [1, B], [1, E], [1, Fs], [1, Fs]];
  const root = i => P(chordAt([[2, 'B1'], [2, 'G#1'], [2, 'E2'], [2, 'F#1'], [2, 'B1'], [2, 'G#1'], [1, 'B1'], [1, 'E2'], [1, 'F#1'], [1, 'F#1']], i));
  return song(120, [
    channel('pitch', [I.arp(calm ? 35 : 45)], i => {
      // 16th-note arpeggios over two octaves; the motif bar's second half on the SHIFT chord.
      const c = up(chordAt(runs, i), 24), s = shiftChord('B4', 'G4');
      const order = [0, 1, 2, 3, 2, 1, 0, 1];
      return Array.from({ length: 16 }, (_, k) => {
        const chord = i === 12 && k >= 8 ? s : c;
        const ext = [...chord, chord[0] + 12];
        return n(ext[order[k % 8]], k * 0.25, 0.25, k % 4 === 0 ? 60 : 40);
      });
    }, 16),
    channel('pitch', [I.fmBass(calm ? 60 : 80)], i => {
      const r = i === 12 ? null : root(i);
      if (i === 12) return [n(P('B1'), 0, 2, 85), n(P('G1'), 2, 2, 85)];
      if (calm) return [n(r, 0, 2, 75), n(r + 7, 2, 2, 65)];
      return [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5].map((b, k) => n(k % 4 === 3 ? r + 12 : r, b, 0.5, k % 2 === 0 ? 85 : 65));
    }, 16),
    calm ? null : channel('pitch', [I.powerChord(55)], i => {
      if (i < 4 || i === 12 || i > 13) return [];
      const r = root(i) + 12, pc = [r, r + 7, r + 12];
      return [n(pc, 0, 0.75, 75), n(pc, 0.75, 0.25, 55), n(pc, 1.5, 0.5, 70), n(pc, 2.5, 0.5, 70), n(pc, 3.25, 0.75, 60)];
    }, 16),
    channel('pitch', [I.chipLead(65)], i => {
      if (i === 12) return motif('B4', 4, 5, 85);
      if (i === 13) return [n('G5', 0, 1, 70, 40), n('F#5', 1.5, 0.5, 60), n('D#5', 2, 2, 65, 35)];
      if (i >= 8 && i < 12) {
        const tune = [[['F#5', 0, 1], ['D#5', 1, 1], ['B4', 2, 2]], [['G#4', 0, 1.5], ['B4', 1.5, 0.5], ['D#5', 2, 2]],
                      [['E5', 0, 1], ['G#5', 1, 1], ['B5', 2, 1], ['A#5', 3, 1]], [['F#5', 0, 4]]];
        return tune[i - 8].map(([nm, at, len]) => n(nm, at, len, 70, 50));
      }
      return [];
    }, 16),
    channel('pitch', [I.blip(35)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.kick(100)], i => [kickNote(0), kickNote(2), ...(i % 2 === 1 ? [kickNote(2.5, 70)] : [])], 16),
    calm ? null : channel('drum', [I.snare(65)], i => [n(6, 1, 0.5, 80, 30), n(6, 3, 0.5, 80, 30)], 16),
    calm ? null : channel('drum', [I.crushHat(35)], i => hats(i, false, 50), 16),
  ], 16);
}

function sanFrancisco(calm) {
  // C Dorian, 100 bpm: 60s psychedelia and the fog.
  const Cm7 = ['C3', 'Eb3', 'G3', 'Bb3'], F7 = ['C3', 'Eb3', 'F3', 'A3'], Eb = ['Eb3', 'G3', 'Bb3'], Bb = ['D3', 'F3', 'Bb3'], Ab = ['Ab2', 'C3', 'Eb3'];
  const runs = [[1, Cm7], [1, F7], [1, Cm7], [1, F7], [1, Cm7], [1, F7], [1, Cm7], [1, F7], [1, Eb], [1, Bb], [1, F7], [1, Cm7], [1, Cm7], [1, Ab], [1, Bb], [1, F7]];
  const roots = ['C2', 'F1', 'C2', 'F1', 'C2', 'F1', 'C2', 'F1', 'Eb2', 'Bb1', 'F1', 'C2', 'C2', 'Ab1', 'Bb1', 'F1'];
  return song(100, [
    channel('pitch', [I.organ(55)], i => i === 12 ? [n(Cm7, 0, 2, 55), n(shiftChord('C4', 'Ab2'), 2, 2, 60)] : [n(chordAt(runs, i), 0, 4, 55, 50)], 16),
    channel('pitch', [I.bass(90, 'triangle', 650, 6)], i => {
      const r = P(roots[i]);
      if (i === 12) return [n(r, 0, 2, 85), n(P('Ab1'), 2, 2, 85)];
      return [n(r, 0, 1.5, 85), n(r + 7, 1.5, 0.5, 60), n(r + 12, 2, 1, 70), n(r + 10, 3, 1, 60)];
    }, 16),
    calm ? null : channel('pitch', [I.fuzz(50)], i => {
      if (i < 4 || i > 11) return [];
      const riff = i % 2 === 0 ? [['C4', 0, 0.75], ['Eb4', 0.75, 0.25], ['F4', 1, 0.5], ['G4', 1.5, 1], ['Bb3', 2.5, 1.5]]
                               : [['A3', 0, 1], ['C4', 1, 0.5], ['Eb4', 1.5, 0.5], ['F4', 2, 2]];
      return riff.map(([nm, at, len]) => n(nm, at, len, 70, 50));
    }, 16),
    channel('pitch', [I.tapeLead(65)], i => {
      if (i === 12) return motif('C5', 3, 5, 85);
      if (i === 13) return [n('Ab5', 0, 2, 70, 40), n('G5', 2.5, 1.5, 55, 30)];
      if (i >= 8 && i < 12) {
        const tune = [[['G5', 0, 1.5], ['Bb5', 1.5, 0.5], ['G5', 2, 2]], [['F5', 0, 1], ['D5', 1, 1], ['Bb4', 2, 2]],
                      [['A4', 0, 1], ['C5', 1, 1], ['Eb5', 2, 1], ['F5', 3, 1]], [['G5', 0, 4]]];
        return tune[i - 8].map(([nm, at, len]) => n(nm, at, len, 70, 45));
      }
      return [];
    }, 16),
    // The cable car's double bell at the top of the loop.
    channel('pitch', [I.bell(55)], i => i === 0 ? [n('E6', 0, 0.25, 80), n('E6', 0.375, 1.5, 70, 0)] : i === 8 ? [n('E6', 0, 0.25, 55), n('E6', 0.375, 1.5, 45, 0)] : [], 16),
    channel('pitch', [I.blip(35)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.kick(85)], i => [kickNote(0, 90), kickNote(2, 80)], 16),
    calm ? null : channel('drum', [I.snare(55)], i => [n(5, 1, 0.5, 75, 25), n(5, 3, 0.5, 75, 25)], 16),
    calm ? null : channel('drum', [I.tambourine(45)], i => [n(11, 1, 0.25, 80), n(11, 1.5, 0.25, 40), n(11, 3, 0.25, 80), n(11, 3.5, 0.25, 40)], 16),
    calm ? null : channel('drum', [I.crushHat(25)], i => hats(i, false, 35), 16),
  ], 16);
}

function newYork(calm) {
  // C# minor, 90 bpm, boom-bap swung (the off 8th at the triplet's last third).
  const cm9 = ['E3', 'G#3', 'B3', 'D#4'], fm9 = ['E3', 'G#3', 'A3', 'C#4'], A = ['E3', 'G#3', 'C#4'], G7 = ['D#3', 'F#3', 'B#3'];
  const runs = [[2, cm9], [2, fm9], [2, A], [2, G7], [2, cm9], [2, fm9], [1, cm9], [1, A], [1, G7], [1, G7]];
  const roots = ['C#2', 'C#2', 'F#1', 'F#1', 'A1', 'A1', 'G#1', 'G#1', 'C#2', 'C#2', 'F#1', 'F#1', 'C#2', 'A1', 'G#1', 'G#1'];
  const sw = b => Math.floor(b) + (b % 1 === 0.5 ? 2 / 3 : b % 1); // swing an off 8th
  return song(90, [
    channel('pitch', [I.epiano(55)], i => {
      const c = i === 12 ? null : chordAt(runs, i);
      if (i === 12) return [n(cm9, 0, 1.5, 55, 35), n(shiftChord('C#4', 'E3'), 2, 2, 60, 35)];
      return [n(c, 0, 1.25, 55, 30), n(c, sw(1.5), 0.5, 45, 25), n(c, 3, 1, 40, 20)];
    }, 16),
    channel('pitch', [I.walk(90)], i => {
      // A walking line: root, chord tones, a step toward the next root.
      const r = P(roots[i]), next = P(roots[(i + 1) % 16]);
      if (i === 12) return [n(r, 0, 1, 85), n(r + 3, 1, 1, 70), n(P('A1'), 2, 1, 85), n(P('A1') + 4, 3, 1, 70)];
      return [n(r, 0, 1, 85), n(r + (i % 2 ? 7 : 3), 1, 1, 70), n(r + (i % 2 ? 10 : 7), 2, 1, 75), n(next + (next > r ? -1 : 1), 3, 1, 65)];
    }, 16),
    // The subway door's two notes at the top of the loop.
    channel('pitch', [I.bell(50)], i => i === 0 ? [n('G#5', 0, 0.75, 75, 40), n('E5', 0.75, 1.75, 70, 0)] : [], 16),
    channel('pitch', [I.trumpet(65)], i => {
      if (i === 12) return motif('C#5', 3, 5, 85);
      if (i === 13) return [n('A5', 0, 1.5, 70, 40), n('G#5', 2, 2, 60, 30)];
      if (i >= 8 && i < 12) {
        const tune = [[['G#4', 0, 1], ['B4', sw(1.5), 0.5], ['C#5', 2, 2]], [['E5', 0, 1], ['D#5', 1, 0.5], ['C#5', sw(1.5), 0.5], ['B4', 2, 2]],
                      [['A4', 0, 1.5], ['C#5', 2, 1], ['E5', 3, 1]], [['D#5', 0, 2], ['B#4', 2, 2]]];
        return tune[i - 8].map(([nm, at, len]) => n(nm, at, len, 70, 45));
      }
      return [];
    }, 16),
    channel('pitch', [I.blip(30)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.kick(100)], i => [kickNote(0), kickNote(sw(1.5), 80), ...(i % 2 ? [kickNote(2.5 + 1 / 6, 70)] : [kickNote(2, 75)])], 16),
    calm ? null : channel('drum', [I.snare(70, true)], i => [n(4, 1, 0.5, 90, 30), n(4, 3, 0.5, 90, 30)], 16),
    calm ? null : channel('drum', [I.crushHat(35)], i => [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5].map(b => n(11, sw(b), 0.2, b % 1 ? 40 : 55)), 16),
    channel('drum', [I.crackle(calm ? 15 : 25)], i => [n(2, 0.33 + (i % 3) * 0.4, 0.05, 50), n(3, 1.7 + (i % 2) * 0.6, 0.05, 40), n(2, 3.1, 0.05, 35)], 16),
  ], 16);
}

function hangzhou(calm) {
  // D major pentatonic (D E F# A B), 84 bpm: West Lake, silk and bamboo.
  const D = ['D3', 'F#3', 'A3', 'E4'], Bm = ['B2', 'D3', 'F#3', 'A3'], Asus = ['A2', 'D3', 'E3'], G6 = ['G2', 'B2', 'D3', 'E3'];
  const runs = [[4, D], [2, Bm], [2, Asus], [2, D], [1, G6], [1, Bm], [1, D], [1, Asus], [2, D]];
  const roots = ['D2', 'D2', 'D2', 'D2', 'B1', 'B1', 'A1', 'A1', 'D2', 'D2', 'G1', 'B1', 'D2', 'A1', 'D2', 'D2'];
  const penta = ['D', 'E', 'F#', 'A', 'B'];
  const pent = (k, o) => P(`${penta[((k % 5) + 5) % 5]}${o + Math.floor(k / 5)}`);
  return song(84, [
    channel('pitch', [I.shimmer(calm ? 45 : 40)], i => i === 12 ? [n(D.slice(0, 3), 0, 2, 50), n(shiftChord('D4', 'F2'), 2, 2, 55)] : [n(chordAt(runs, i), 0, 4, 45, 40)], 16),
    channel('pitch', [I.bass(80, 'triangle', 500, 24)], i => i === 12 ? [n('D2', 0, 2, 75), n('Bb1', 2, 2, 75)] : [n(roots[i], 0, 3.5, 75, 55)], 16),
    channel('pitch', [I.guzheng(60)], i => {
      // Plucked figures up the scale, with a glissando down to the next phrase every fourth bar.
      if (i === 12 || i === 13) return [];
      const base = i % 2 === 0 ? 0 : 2, out = [];
      for (let k = 0; k < 6; k++) out.push(n(pent(base + k, 4), k * 0.5, 0.5, k === 0 ? 75 : 55));
      if (i % 4 === 3) for (let k = 0; k < 8; k++) out.push(n(pent(12 - k, 3), 3 + k * 0.125, 0.125, 60 - k * 4));
      return out;
    }, 16),
    channel('pitch', [I.dizi(65)], i => {
      if (i === 12) return motif('D5', 4, 4, 85);
      if (i === 13) return [n('Bb5', 0, 1, 65, 40), n('A5', 1.5, 2.5, 60, 30)];
      return [];
    }, 16),
    channel('pitch', [I.erhu(55)], i => {
      if (i < 4 || i > 11) return [];
      const phrase = [
        [shaped('A4', 0, [[0, 0, 60], [1.5, 0, 75], [2, 2, 70]]), n('B4', 2, 2, 70, 50)],
        [shaped('A4', 0, [[0, 0, 70], [1, -2, 65]]), n('F#4', 1, 3, 65, 40)],
        [n('E4', 0, 1, 60), shaped('F#4', 1, [[0, 0, 65], [1, 3, 70]]), n('A4', 2, 2, 70, 45)],
        [n('D5', 0, 1.5, 70), n('B4', 1.5, 0.5, 60), n('A4', 2, 2, 60, 35)],
      ];
      return phrase[(i - 4) % 4];
    }, 16),
    // Plucks echoing into chip arpeggios (Repo City's copy of the zither), quieter.
    channel('pitch', [I.arp(calm ? 25 : 30, 'triangle')], i => {
      if (i === 12 || i === 13) return [];
      return [0, 1, 2, 3].map(k => n(pent((i % 2 ? 2 : 0) + k * 2, 5), 0.25 + k, 0.25, 45));
    }, 16),
    channel('pitch', [I.blip(30)], i => dataBlips(chordAt(runs, i), i), 16),
    channel('drum', [I.woodblock(calm ? 35 : 50)], i => calm ? (i % 2 ? [n(9, 3.5, 0.2, 60)] : []) : [n(9, 1, 0.2, 70), n(8, 2.5, 0.2, 55), n(9, 3, 0.2, 70), ...(i % 4 === 3 ? [n(10, 3.5, 0.2, 60), n(10, 3.75, 0.2, 50)] : [])], 16),
    calm ? null : channel('drum', [I.crushHat(20)], i => hats(i, false, 30), 16),
  ], 16);
}

function dubai(calm) {
  // E-flat Hijaz (Eb E G Ab Bb B Db), 104 bpm: the oud, the qanun, the darbuka, glass towers.
  const Eb = ['Eb3', 'G3', 'Bb3'], E = ['E3', 'G#3', 'B3'], Abm = ['Ab2', 'B2', 'Eb3'], Dbm = ['Db3', 'E3', 'Ab3'], B = ['B2', 'D#3', 'F#3'];
  const runs = [[2, Eb], [1, E], [1, Eb], [2, Abm], [2, Eb], [1, Eb], [1, E], [1, Dbm], [1, Eb], [1, Eb], [1, E], [2, Eb]];
  const roots = ['Eb2', 'Eb2', 'E2', 'Eb2', 'Ab1', 'Ab1', 'Eb2', 'Eb2', 'Eb2', 'E2', 'Db2', 'Eb2', 'Eb2', 'B1', 'Eb2', 'Eb2'];
  const hijaz = ['Eb', 'E', 'G', 'Ab', 'Bb', 'B', 'Db'];
  const hz = (k, o) => P(`${hijaz[((k % 7) + 7) % 7]}${o + Math.floor(k / 7)}`);
  return song(104, [
    channel('pitch', [I.pad(45, 1200, 70)], i => i === 12 ? [n(Eb, 0, 2, 50), n(B, 2, 2, 55)] : [n(chordAt(runs, i), 0, 4, 45, 40)], 16),
    channel('pitch', [I.bass(85, 'triangle', 550, 12)], i => {
      const r = P(roots[i]);
      if (i === 12) return [n(r, 0, 2, 80), n(P('B1'), 2, 2, 80)];
      return [n(r, 0, 1.5, 80), n(r, 1.5, 0.5, 60), n(r + 7, 2, 1, 70), n(r, 3, 1, 60)];
    }, 16),
    channel('pitch', [I.oud(65)], i => {
      if (i === 12) return motif('Eb4', 4, 5, 90);
      if (i === 13) return [shaped('B4', 0, [[0, 0, 75], [1.5, 0, 65], [2, -1, 55]]), n('Ab4', 2, 2, 60, 30)];
      if (i >= 4 && i < 12) {
        const ph = [
          [n('Bb4', 0, 1, 70), n('B4', 1, 0.5, 60), n('Bb4', 1.5, 0.5, 60), shaped('Ab4', 2, [[0, 0, 70], [1, 0, 60], [2, -1, 45]])],
          [n('G4', 0, 0.5, 65), n('Ab4', 0.5, 0.5, 60), n('G4', 1, 1, 65), n('E4', 2, 1, 70), n('Eb4', 3, 1, 60)],
        ];
        return ph[i % 2];
      }
      return [];
    }, 16),
    channel('pitch', [I.qanun(calm ? 40 : 50)], i => {
      // A fast run up the scale at the end of every other bar.
      if (i % 2 === 0 || i === 13) return [];
      return Array.from({ length: 8 }, (_, k) => n(hz(k, 4), 2 + k * 0.25, 0.25, 50 + k * 3));
    }, 16),
    channel('pitch', [I.bell(45)], i => i % 4 === 0 ? [n('Bb6', 0.5, 1, 55, 0), n('Eb6', 2.5, 1, 45, 0)] : [], 16),
    channel('pitch', [I.blip(30)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.doum(100)], i => [n('C3', 0, 0.5, 100, 0, -12), n('C3', 2, 0.5, 90, 0, -12), ...(i % 2 ? [n('A2', 0, 1, 70, 0, -12)] : [])], 16),
    calm ? null : channel('drum', [I.tek(55)], i => [n(9, 0.5, 0.25, 70), n(9, 1.5, 0.25, 75), n(9, 3, 0.25, 75), n(10, 3.5, 0.25, 50)], 16),
    calm ? null : channel('drum', [I.clap(45)], i => [n(6, 1, 0.25, 65), n(6, 3, 0.25, 65)], 16),
    channel('drum', [I.sand(calm ? 30 : 45)], i => i === 15 ? [n(4, 0, 4, 10, 80)] : [], 16),
    calm ? null : channel('drum', [I.crushHat(20)], i => hats(i, true, 30), 16),
  ], 16);
}

function sydney(calm) {
  // E Mixolydian, 96 bpm, the sparsest: surf guitar, the waves, gulls; brushes only on runs.
  const E = ['E3', 'G#3', 'B3'], D = ['D3', 'F#3', 'A3'], A = ['A2', 'C#3', 'E3'];
  const runs = [[2, E], [2, D], [2, A], [2, E], [2, E], [2, D], [1, E], [1, D], [2, E]];
  const roots = ['E2', 'E2', 'D2', 'D2', 'A1', 'A1', 'E2', 'E2', 'E2', 'E2', 'D2', 'D2', 'E2', 'C2', 'E2', 'E2'];
  return song(96, [
    channel('pitch', [I.pad(35, 1100, 85)], i => i === 12 ? [n(E, 0, 2, 40), n(shiftChord('E4', 'C3'), 2, 2, 45)] : [n(chordAt(runs, i), 0, 4, 35, 30)], 16),
    channel('pitch', [I.bass(75, 'triangle', 450, 24)], i => {
      const r = P(roots[i]);
      if (i === 12) return [n(r, 0, 2, 70), n(P('C2'), 2, 2, 70)];
      return [n(r, 0, 2, 70, 55), n(r + 7, 2.5, 1.5, 55, 40)];
    }, 16),
    channel('pitch', [I.surf(55)], i => {
      // Long tremolo-picked notes, the twang of a reverb tank.
      if (i === 12) return motif('E4', 4, 5, 85);
      if (i === 13) return [n('C5', 0, 2, 65, 40), n('B4', 2, 2, 55, 30)];
      const line = [['B4', 0, 3], ['G#4', 3, 1]];
      if (i % 4 === 0) return line.map(([nm, at, len]) => n(nm, at, len, 60, 40));
      if (i % 4 === 2) return [n(i < 8 ? 'A4' : 'F#4', 0, 4, 55, 30)];
      return [];
    }, 16),
    channel('pitch', [I.gull(30)], i => i % 4 === 1 ? [n('A6', 1, 0.5, 45, 20, -5), n('G6', 2.25, 0.5, 35, 15, -4)] : i % 8 === 7 ? [n('B6', 3, 0.75, 40, 10, -6)] : [], 16),
    channel('pitch', [I.blip(25)], i => dataBlips(chordAt(runs, i), i, 45), 16),
    channel('drum', [I.waves(calm ? 45 : 50)], i => i % 2 === 0 ? [n(3, 0, 8 > 4 ? 4 : 4, 20, 70)] : [n(3, 0, 4, 70, 15)], 16),
    calm ? null : channel('drum', [I.brush(35)], i => [n(8, 1, 0.75, 50, 20), n(8, 3, 0.75, 50, 20)], 16),
    calm ? null : channel('pitch', [I.kick(70)], i => [kickNote(0, 70), ...(i % 2 ? [kickNote(2.5, 50)] : [])], 16),
  ], 16);
}

function washington(calm) {
  // F minor, 96 bpm, go-go: congas and roto-toms, cowbell, a swung kick, brass call and response, a marching snare.
  const Fm7 = ['Ab3', 'C4', 'Eb4'], Bbm7 = ['Ab3', 'Db4', 'F4'], Db = ['Ab3', 'Db4', 'F4'], C7 = ['G3', 'Bb3', 'E4'];
  const runs = [[2, Fm7], [2, Bbm7], [2, Db], [2, C7], [2, Fm7], [2, Bbm7], [1, Fm7], [1, Db], [2, Fm7]];
  const roots = ['F1', 'F1', 'Bb1', 'Bb1', 'Db2', 'Db2', 'C2', 'C2', 'F1', 'F1', 'Bb1', 'Bb1', 'F1', 'Db2', 'F1', 'F1'];
  const sw = b => Math.floor(b) + (b % 1 === 0.5 ? 0.6 : b % 1);
  return song(96, [
    channel('pitch', [I.pad(40, 1400, 60)], i => i === 12 ? [n(Fm7, 0, 2, 45), n(shiftChord('F4', 'Db3'), 2, 2, 50)] : [n(chordAt(runs, i), 0, 4, 40, 35)], 16),
    channel('pitch', [I.bass(90, 'sawtooth', 500, 6)], i => {
      const r = P(roots[i]);
      if (i === 12) return [n(r, 0, 2, 85), n(P('Db2'), 2, 2, 85)];
      return [n(r, 0, 0.75, 85), n(r, sw(1.5), 0.5, 65), n(r + 12, 2, 0.5, 70), n(r + 10, 2.5, 0.5, 60), n(r + 7, 3, 1, 65)];
    }, 16),
    // The call (the motif) and the section's answer.
    channel('pitch', [I.brass(65)], i => {
      if (i === 12) return motif('F4', 3, 5, 90);
      if (i === 13) return [n(['Db4', 'F4', 'Ab4'], 0.5, 0.5, 80), n(['Db4', 'F4', 'Ab4'], 1.5, 0.5, 80), n(['C4', 'E4', 'G4'], sw(2.5), 1, 85, 50)];
      if (i === 4 || i === 8) return [n(['Ab3', 'C4', 'F4'], sw(0.5), 0.5, 70), n(['Ab3', 'C4', 'F4'], 1, 0.5, 60)];
      return [];
    }, 16),
    channel('pitch', [I.blip(30)], i => dataBlips(chordAt(runs, i), i), 16),
    calm ? null : channel('pitch', [I.conga(70)], i => {
      // Congas and roto-toms: the go-go pocket.
      const hit = (pitch, b, vol) => n(pitch, b, 0.25, vol, 0, -3);
      const out = [hit('G3', 0.75, 70), hit('C4', 1, 80), hit('G3', sw(1.5), 60), hit('C4', 2.75, 70), hit('G3', 3, 80), hit('C4', sw(3.5), 65)];
      if (i % 4 === 3) out.push(hit('F4', 3.75, 75));
      return out;
    }, 16),
    calm ? null : channel('pitch', [I.cowbell(40)], i => [0, 0.75, sw(1.5), 2, 2.75, sw(3.5)].map((b, k) => n('E5', b, 0.25, k % 3 === 0 ? 70 : 50)), 16),
    calm ? null : channel('pitch', [I.kick(100)], i => [kickNote(0), kickNote(sw(1.5), 75), kickNote(2, 90), kickNote(sw(3.5), 70)], 16),
    calm ? null : channel('drum', [I.timbale(50)], i => i % 4 === 3 ? [n(7, 3, 0.25, 70), n(8, 3.25, 0.25, 65), n(9, 3.5, 0.25, 75), n(9, 3.75, 0.25, 80)] : [], 16),
    // A nod to a marching snare: a roll into the loop's top.
    calm ? null : channel('drum', [I.snare(60, true)], i => i === 15 ? Array.from({ length: 16 }, (_, k) => n(5, 2 + k * 0.125, 0.1, 30 + k * 4)) : [n(5, 1, 0.25, 60), n(5, 3, 0.25, 60)], 16),
    calm ? null : channel('drum', [I.crushHat(25)], i => [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5].map(b => n(11, sw(b), 0.2, b % 1 ? 35 : 50)), 16),
  ], 16);
}

/** The eight cities in mission order: slug, its song (calm or full), its key's tonic, and the motif's third and fourth. */
export const cityThemes = [
  { slug: 'toronto', make: toronto, tonic: 'Bb4', third: 3, fourth: 5 },
  { slug: 'palo-alto', make: paloAlto, tonic: 'B4', third: 4, fourth: 5 },
  { slug: 'san-francisco', make: sanFrancisco, tonic: 'C5', third: 3, fourth: 5 },
  { slug: 'new-york-city', make: newYork, tonic: 'C#5', third: 3, fourth: 5 },
  { slug: 'hangzhou', make: hangzhou, tonic: 'D5', third: 4, fourth: 4 },
  { slug: 'dubai', make: dubai, tonic: 'Eb5', third: 4, fourth: 5 },
  { slug: 'sydney', make: sydney, tonic: 'E5', third: 4, fourth: 5 },
  { slug: 'washington-dc', make: washington, tonic: 'F5', third: 3, fourth: 5 },
];

// ---------- the main theme ----------

/**
 * The main theme: A minor, 90 bpm, 80 bars (about 3:33). An 8-bar intro (the Hum and the pad; the motif twice on the PWM
 * lead, the second SHIFT on F major, the dominant of B-flat minor), then the eight cities a semitone apart for 8 bars
 * each, every one adding its signature sound and groove over Repo City's layer (the pulse bass, the data blips, the
 * bitcrushed hats) and stating the motif in its own lead, its last bar a shift bar ("-ty SHIFT" over a riser and a
 * glitch, landing on the next city's downbeat); then home: Washington's F turns major (home's own SHIFT chord), falls to
 * A minor through E, the whole motif with every city's lead together, and out to the Hum.
 */
export function mainTheme() {
  const BARS = 80;
  // The sections: the intro, the eight cities, home. Per city: its tonic (as a pitch class name for the bass), minor or
  // major, its lead (an instrument index in LEADS) and signature (in SIGS), and its chords (4 bars, the 5th to 7th
  // repeat the first three, the 8th is the shift bar).
  const cities = [
    { root: 'Bb', minor: true, chords: [['Db3', 'F3', 'Ab3', 'C4'], ['Db3', 'F3', 'Gb3', 'Bb3'], ['Gb3', 'Bb3', 'Db4', 'F4'], ['Eb3', 'A3', 'C4']] },
    { root: 'B', minor: false, chords: [['B2', 'D#3', 'F#3'], ['G#2', 'B2', 'D#3'], ['E3', 'G#3', 'B3'], ['F#2', 'A#2', 'C#3']] },
    { root: 'C', minor: true, chords: [['C3', 'Eb3', 'G3', 'Bb3'], ['C3', 'Eb3', 'F3', 'A3'], ['Eb3', 'G3', 'Bb3'], ['D3', 'F3', 'Bb3']] },
    { root: 'C#', minor: true, chords: [['E3', 'G#3', 'B3', 'D#4'], ['E3', 'G#3', 'A3', 'C#4'], ['E3', 'G#3', 'C#4'], ['D#3', 'F#3', 'B#3']] },
    { root: 'D', minor: false, chords: [['D3', 'F#3', 'A3', 'E4'], ['B2', 'D3', 'F#3', 'A3'], ['G2', 'B2', 'D3', 'E3'], ['A2', 'D3', 'E3']] },
    { root: 'Eb', minor: false, chords: [['Eb3', 'G3', 'Bb3'], ['E3', 'G#3', 'B3'], ['Ab2', 'B2', 'Eb3'], ['Db3', 'E3', 'Ab3']] },
    { root: 'E', minor: false, chords: [['E3', 'G#3', 'B3'], ['D3', 'F#3', 'A3'], ['A2', 'C#3', 'E3'], ['E3', 'G#3', 'B3']] },
    { root: 'F', minor: true, chords: [['Ab3', 'C4', 'Eb4'], ['Ab3', 'Db4', 'F4'], ['Ab3', 'Db4', 'F4'], ['G3', 'Bb3', 'E4']] },
  ];
  const tonicPc = c => P(`${c.root}4`) - 48; // pitch class (0-11)
  // Leads (channel "lead", one per pattern): 0 the PWM (home), then the cities' in order.
  const LEADS = [I.pwm(60), I.epiano(65), I.chipLead(60), I.tapeLead(65), I.trumpet(65), I.dizi(65), I.oud(65), I.surfPick(60), I.brass(60)];
  // Signatures (channel "sig"): the cities' second voice.
  const SIGS = [I.blip(30), I.arp(40), I.organ(45), I.epiano(50), I.guzheng(55), I.qanun(45), I.surf(45), I.brass(50)];
  const section = i => i < 8 ? -1 : i < 72 ? (i - 8) >> 3 : 8; // -1 intro, 0-7 the cities, 8 home
  const inSec = i => i < 8 ? i : i < 72 ? (i - 8) & 7 : i - 72;
  const amChords = [['A2', 'C3', 'E3'], ['F2', 'A2', 'C3'], ['C3', 'E3', 'G3'], ['G2', 'B2', 'D3']];
  // A city's tonic for the lead, in the 4th or 5th octave.
  const leadTonic = c => { let t = tonicPc(c) + 60; if (t > 64) t -= 12; return t; };
  const third = c => c.minor ? 3 : 4;
  const fourth = (s) => s === 4 ? 4 : 5; // Hangzhou: the 4 becomes a 3

  const channels = [
    // The Hum: under the intro and home, quiet under the cities.
    channel('pitch', [I.hum(80)], i => {
      const s = section(i);
      if (s === -1 || s === 8) return [n(['A1', 'E2'], 0, 4, i >= 77 ? 70 - (i - 77) * 15 : 70)];
      return [n(tonicPc(cities[s]) + 24, 0, 4, 30)];
    }, BARS),
    // The pad: the chords.
    channel('pitch', [I.pad(55)], i => {
      const s = section(i), k = inSec(i);
      if (s === -1) {
        if (k === 3 || k === 7) return [n(amChords[0], 0, 2, 55), n(['F2', 'A2', 'C3'], 2, 2, 60)];
        return [n(amChords[k % 4], 0, 4, 55, 50)];
      }
      if (s === 8) {
        const home = [['F2', 'A2', 'C3'], ['E2', 'G#2', 'B2', 'D3'], ['A2', 'C3', 'E3'], ['A2', 'C3', 'E3'], ['A2', 'C3', 'E3'], ['F2', 'A2', 'C3'], ['A2', 'C3', 'E3'], ['A2', 'E3']];
        return [n(home[k], 0, 4, k >= 6 ? 45 : 55, 45)];
      }
      const c = cities[s];
      if (k === 7) return [n(shiftChord(`${c.root}4`, 'F2'), 1.75, 2.25, 60, 50)];
      if (k === 3) return [n(c.chords[0], 0, 2, 50), n(shiftChord(`${c.root}4`, 'F2'), 2, 2, 55)];
      return [n(c.chords[k % 4], 0, 4, 50, 45)];
    }, BARS),
    // Repo City's pulse bass, throughout.
    channel('pitch', [I.pulseBass(70)], i => {
      const s = section(i), k = inSec(i);
      let r;
      if (s === -1) r = k === 3 || k === 7 ? null : P(['A1', 'F1', 'C2', 'G1'][k % 4]);
      else if (s === 8) r = P(['F1', 'E1', 'A1', 'A1', 'A1', 'F1', 'A1', 'A1'][k]);
      else { const c = cities[s]; r = tonicPc(c) + 24; if (k === 7) return [n(tonicPc(c) + 24 + 8 - 12, 2, 2, 80)]; }
      if (r === null) return [n('A1', 0, 2, 75), n('F1', 2, 2, 75)];
      if (s === 8 && k >= 6) return [n(r, 0, 4, 60, 30)];
      return [0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5].map((b, j) => n(j % 4 === 3 ? r + 12 : r, b, 0.5, j % 2 ? 55 : 75));
    }, BARS),
    // The data blips, throughout.
    channel('pitch', [I.blip(35)], i => {
      const s = section(i);
      const chord = s === -1 || s === 8 ? amChords[inSec(i) % 4] : cities[s].chords[inSec(i) % 4];
      return dataBlips(chord, i);
    }, BARS),
    // The lead: the motif in each city's lead and scale; home, every lead together.
    channel('pitch', LEADS, i => {
      const s = section(i), k = inSec(i);
      if (s === -1) return k === 3 || k === 7 ? { notes: motif('A4', 3, 5, 85), inst: 0 } : k === 2 || k === 6 ? { notes: [n('E5', 2, 1, 60, 40), n('D5', 3, 1, 55, 35)], inst: 0 } : [];
      if (s === 8) {
        if (k === 3) return { notes: motif('A4', 3, 5, 90), inst: [0, 1, 4, 6] };
        if (k === 4) return { notes: [n('F5', 0, 2, 80, 50), n('E5', 2, 2, 70, 40)], inst: [0, 1, 4, 6] };
        if (k === 0) return { notes: [n('C5', 0, 2, 70, 50), n('A4', 2, 2, 65, 40)], inst: 0 };
        if (k === 1) return { notes: [n('B4', 0, 2, 70), n('G#4', 2, 2, 65, 40)], inst: 0 };
        return [];
      }
      const c = cities[s], t = leadTonic(c);
      if (k === 3) return { notes: motif(t, third(c), fourth(s), 88), inst: s + 1 };
      if (k === 4) return { notes: [n(t + 8, 0, 1, 70, 50), n(t + 7, 1.5, 0.5, 60), n(t + third(c), 2, 2, 65, 35)], inst: s + 1 };
      if (k === 7) return { notes: tyShift(t, fourth(s), 88), inst: s + 1 };
      if (k === 5) return { notes: [n(t + 7, 0, 1, 60), n(t + 12, 1, 1, 65), n(t + 10 - (c.minor ? 0 : 1), 2, 2, 55, 30)], inst: s + 1 };
      return [];
    }, BARS),
    // Each city's signature voice: arpeggiated chord tones in its sound; home, the other leads join the motif.
    channel('pitch', SIGS, i => {
      const s = section(i), k = inSec(i);
      if (s === -1) return [];
      if (s === 8) return k === 3 ? { notes: motif('A5', 3, 5, 70), inst: [2, 3, 7, 5] } : k === 4 ? { notes: [n('F6', 0, 2, 60, 40), n('E6', 2, 2, 55, 30)], inst: [2, 3, 7, 5] } : [];
      if (k === 7) return [];
      const c = cities[s], ch = up(c.chords[k % 4], s === 3 || s === 5 ? 12 : 24).filter(x => x <= PITCH_MAX);
      const order = [0, 1, 2, 1, 0, 2, 1, 2];
      if (s === 0 || s === 2 || s === 7) return { notes: [n(ch, 0, 1.5, 50, 35), n(ch, 2.5, 1, 45, 25)], inst: s }; // chords, held
      return { notes: order.map((o, j) => n(ch[o % ch.length], j * 0.5, 0.5, j % 2 ? 40 : 55)), inst: s };
    }, BARS),
    // The shift bars' riser (a supersaw swelling into the SHIFT chord) and home's big chord.
    channel('pitch', [I.supersaw(45)], i => {
      const s = section(i), k = inSec(i);
      if (s >= 0 && s < 8 && k === 7) { const c = shiftChord(`${cities[s].root}4`, 'F3'); return [shaped(c, 0, [[0, -5, 15], [1.75, 0, 50], [4, 0, 55]])]; }
      if (s === -1 && k === 7) return [shaped(['F3', 'A3', 'C4'], 0, [[0, -5, 15], [1.75, 0, 45], [4, 0, 50]])];
      if (s === 8 && k === 0) return [n(['F3', 'A3', 'C4'], 0, 4, 50, 40)];
      return [];
    }, BARS),
    // The kick: each city's groove (none in the intro, home's last bars or Hangzhou's).
    channel('pitch', [I.kick(95)], i => {
      const s = section(i), k = inSec(i);
      if (s === -1 || (s === 8 && k >= 5) || s === 4) return [];
      if (k === 7 && s < 8) return [kickNote(0, 85)];
      const grooves = [
        [[0, 95], [2.75, 60]],                                  // Toronto: half-time
        [[0, 95], [1, 80], [2, 95], [3, 80]],                   // Palo Alto: double-time
        [[0, 90], [2, 80]],                                     // San Francisco
        [[0, 95], [1 + 2 / 3, 75], [2.5 + 1 / 6, 65]],          // New York: boom-bap
        [],                                                     // Hangzhou
        [[0, 100], [2, 90]],                                    // Dubai: doum
        [[0, 60]],                                              // Sydney: soft
        [[0, 95], [1.6, 70], [2, 90], [3.6, 70]],               // Washington: go-go
        [[0, 95], [2, 85]],                                     // home
      ];
      return grooves[s].map(([b, v]) => kickNote(b, v));
    }, BARS),
    // Bitcrushed hats, throughout the cities and home.
    channel('drum', [I.crushHat(30)], i => {
      const s = section(i), k = inSec(i);
      if (s === -1) return k >= 4 ? hats(i, false, 30) : [];
      if (s === 8 && k >= 6) return [];
      return hats(i, s === 1 || s === 5, s === 6 ? 25 : 40);
    }, BARS),
    // Backbeats: Toronto's snaps, the snares, Dubai's claps; Washington's marching roll into home.
    channel('drum', [I.snare(60, true)], i => {
      const s = section(i), k = inSec(i);
      if (s === -1 || s === 4 || (s === 8 && k >= 5)) return [];
      if (s === 7 && k === 7) return Array.from({ length: 12 }, (_, j) => n(5, 1 + j * 0.25, 0.15, 30 + j * 5));
      if (k === 7) return [n(5, 1, 0.25, 60)];
      if (s === 0) return [n(5, 2, 0.25, 70)];
      if (s === 6) return [n(8, 1, 0.5, 35, 15), n(8, 3, 0.5, 35, 15)];
      return [n(5, 1, 0.25, 70), n(5, 3, 0.25, 70)];
    }, BARS),
    // Hand percussion: the tambourine, the woodblock, the darbuka's tek, the go-go cowbell's partner.
    channel('drum', [I.tambourine(40), I.woodblock(45), I.tek(50), I.timbale(45)], i => {
      const s = section(i), k = inSec(i);
      if (s === 2) return { notes: [n(11, 1, 0.25, 70), n(11, 1.5, 0.25, 35), n(11, 3, 0.25, 70), n(11, 3.5, 0.25, 35)], inst: 0 };
      if (s === 4) return { notes: [n(9, 1, 0.2, 65), n(8, 2.5, 0.2, 50), n(9, 3, 0.2, 65)], inst: 1 };
      if (s === 5) return { notes: [n(9, 0.5, 0.25, 65), n(9, 1.5, 0.25, 70), n(9, 3, 0.25, 70)], inst: 2 };
      if (s === 7 && k % 4 === 3) return { notes: [n(7, 3, 0.25, 65), n(8, 3.25, 0.25, 60), n(9, 3.5, 0.25, 70), n(9, 3.75, 0.25, 75)], inst: 3 };
      return [];
    }, BARS),
    // The shift's glitch: a crushed noise burst on the SHIFT's second beat.
    channel('drum', [I.riser(45)], i => {
      const s = section(i), k = inSec(i);
      if ((s >= 0 && s < 8 && k === 7) || (s === -1 && k === 7)) return [n(6, 0, 2, 5, 60), n(9, 3.25, 0.25, 70), n(4, 3.5, 0.5, 60, 0)];
      return [];
    }, BARS),
  ];
  return song(90, channels, BARS, { patternInstruments: true, layered: true });
}

// ---------- stings ----------

// A short song (no loop): two bars at the city's own tempo, the last bar left for the tail.
function stingSong(bpm, channels) { return song(bpm, channels, 2); }

/** The shift out of Dispatch, into the city with this key: "-ty SHIFT" rising in its key under a falling glitch sweep;
 *  the city's theme then starts on its tonic. About 2 s. */
export function shiftSting(city) {
  const t = P(city.tonic) - 12;
  return stingSong(120, [
    channel('pitch', [I.chipLead(70)], i => i === 0 ? [n(t + city.fourth, 1.5, 0.5, 80), n(t + 8, 2, 2, 90, 60)] : [], 2),
    channel('pitch', [I.supersaw(50)], i => i === 0 ? [shaped(shiftChord(city.tonic, 'F3'), 0, [[0, -7, 10], [2, 0, 60], [4, 0, 50]])] : [n(shiftChord(city.tonic, 'F3'), 0, 1, 45, 0)], 2),
    channel('drum', [I.riser(50)], i => i === 0 ? [shaped(9, 0, [[0, 0, 70], [2, -8, 40], [2.5, -8, 0]])] : [], 2),
  ]);
}

/** The SHIFT bar full: a 3-note rise ending on the city's SHIFT note. */
export function fullSting(city) {
  const t = P(city.tonic);
  return stingSong(140, [
    channel('pitch', [I.chipLead(70)], i => i === 0 ? [n(t, 0, 0.25, 75), n(t + 5, 0.25, 0.25, 80), n(t + 8, 0.5, 1.5, 90, 40)] : [], 2),
    channel('pitch', [I.blip(40)], i => i === 0 ? [n(t + 20 <= PITCH_MAX ? t + 20 : t + 8, 0.5, 0.25, 50)] : [], 2),
  ]);
}

/** A successful extraction: the whole motif in A minor on the chip lead, the sound of coming home. */
export function homeSting() {
  return stingSong(110, [
    channel('pitch', [I.chipLead(75)], i => i === 0 ? motif('A4', 3, 5, 90) : [], 2),
    channel('pitch', [I.pad(50)], i => i === 0 ? [n(['A2', 'C3', 'E3'], 0, 2, 50), n(['F2', 'A2', 'C3'], 2, 2, 55)] : [n(['A2', 'C3', 'E3'], 0, 2, 45, 0)], 2),
  ]);
}
