// Repo City's music: three loops, our own songs, written as BeepBox song JSON (the format of johnnesky/beepbox's
// Song.toJsonObject) and rendered by make-music.mjs with BeepBox's own synth.
// - hub: Repo City's plaza. Night, calm, the Hum under everything.
// - roam: free roam in the real cities. Walking pace, curious.
// - run: a mission's clock. Driving, a little afraid.
// Every song is 16 bars of 4/4 with 4 steps a beat; notes are written as names ("A3") and steps from the bar's start.

const NAMES = { C: 0, 'C#': 1, Db: 1, D: 2, 'D#': 3, Eb: 3, E: 4, F: 5, 'F#': 6, Gb: 6, G: 7, 'G#': 8, Ab: 8, A: 9, 'A#': 10, Bb: 10, B: 11 };

// A note name to BeepBox's pitch in key C (pitch 0 is C0, MIDI 12).
export function p(name) {
  const m = /^([A-G][#b]?)(-?\d)$/.exec(name);
  if (!m) throw new Error(`bad note ${name}`);
  return NAMES[m[1]] + 12 * (+m[2] + 1) - 12;
}

// One note (or a chord of up to 4): from step `at` for `len` steps, at volume `vol` (0-100), fading to `end`, bending
// by `bend` semitones over its length.
function n(names, at, len, vol = 90, end = null, bend = 0) {
  const pitches = (Array.isArray(names) ? names : [names]).map(x => typeof x === 'number' ? x : p(x));
  return { pitches, points: [{ tick: at, pitchBend: 0, volume: vol }, { tick: at + len, pitchBend: bend, volume: end ?? vol }] };
}

// A channel from one pattern per bar: bars(i) returns that bar's notes (sorted, not overlapping).
function channel(type, instrument, bars, count = 16) {
  const patterns = [], sequence = [];
  for (let i = 0; i < count; i++) {
    const notes = bars(i).filter(Boolean).sort((a, b) => a.points[0].tick - b.points[0].tick);
    patterns.push({ notes });
    sequence.push(i + 1);
  }
  const c = { type, instruments: [instrument], patterns, sequence };
  if (type === 'pitch') c.octaveScrollBar = 2;
  return c;
}

function song(bpm, channels, bars = 16) {
  return {
    format: 'BeepBox', version: 9, scale: 'expert', key: 'C', introBars: 0, loopBars: bars,
    beatsPerBar: 4, ticksPerBeat: 4, beatsPerMinute: bpm, layeredInstruments: false, patternInstruments: false, channels,
  };
}

// ---------- instruments ----------
const lowpass = (hz, gain = 0.7) => [{ type: 'low-pass', cutoffHz: hz, linearGain: gain }];
const pad = (vol = 60, hz = 1600) => ({
  // "continue": a chord held into the next bar carries on instead of starting again.
  type: 'chip', wave: 'double saw', unison: 'hum', volume: vol, effects: ['transition type', 'note filter', 'chorus', 'reverb'],
  transition: 'continue', noteFilter: lowpass(hz), chorus: 70, reverb: 75, fadeInSeconds: 0.4, fadeOutTicks: 72, envelopes: [],
});
const arp = (vol = 50, wave = 'triangle', echo = 45) => ({
  type: 'chip', wave, unison: 'none', volume: vol, effects: ['echo', 'reverb'],
  echoSustain: echo, echoDelayBeats: 0.75, reverb: 45, fadeInSeconds: 0, fadeOutTicks: 6, envelopes: [],
});
const bass = (vol = 100, wave = 'triangle', hz = 700, out = 6) => ({
  type: 'chip', wave, unison: 'none', volume: vol, effects: ['note filter'], noteFilter: lowpass(hz, 1),
  fadeInSeconds: 0, fadeOutTicks: out, envelopes: [],
});
const lead = (vol = 60) => ({
  type: 'PWM', pulseWidth: 35, volume: vol, effects: ['vibrato', 'echo', 'reverb'], vibrato: 'delayed',
  echoSustain: 50, echoDelayBeats: 0.5, reverb: 55, fadeInSeconds: 0.02, fadeOutTicks: 24, envelopes: [],
});
const blip = (vol = 40) => ({
  type: 'chip', wave: '1/8 pulse', unison: 'none', volume: vol, effects: ['echo', 'reverb'],
  echoSustain: 60, echoDelayBeats: 0.5, reverb: 60, fadeInSeconds: 0, fadeOutTicks: -3, envelopes: [],
});
const kick = (vol = 100) => ({
  type: 'chip', wave: 'triangle', unison: 'none', volume: vol, effects: ['note filter'], noteFilter: lowpass(400, 1),
  fadeInSeconds: 0, fadeOutTicks: -3, envelopes: [],
});
const stab = (vol = 50) => ({
  type: 'chip', wave: 'sawtooth', unison: 'shimmer', volume: vol, effects: ['note filter', 'reverb'],
  noteFilter: lowpass(2200), reverb: 35, fadeInSeconds: 0, fadeOutTicks: 6, envelopes: [],
});
const noise = (vol = 60, out = -3) => ({ type: 'noise', wave: 'white', volume: vol, effects: ['reverb'], reverb: 20, fadeInSeconds: 0, fadeOutTicks: out, envelopes: [] });

// ---------- hub: A minor, 78 bpm, two bars a chord ----------
function hub() {
  const chords = [
    ['A3', 'C4', 'E4'], ['F3', 'A3', 'C4'], ['G3', 'C4', 'E4'], ['G3', 'B3', 'D4'],
    ['A3', 'C4', 'E4'], ['F3', 'A3', 'C4'], ['F3', 'A3', 'D4'], ['E3', 'G#3', 'B3'],
  ];
  const roots = ['A1', 'F1', 'C2', 'G1', 'A1', 'F1', 'D2', 'E2'];
  const up = c => c.map(x => p(x) + 12);
  return song(78, [
    channel('pitch', pad(60), i => [n(chords[i >> 1], 0, 16, 70, i % 2 === 0 ? 70 : 55)]),
    channel('pitch', arp(45), i => {
      const c = up(chords[i >> 1]);
      const order = i % 2 === 0 ? [0, 1, 2, 1, 0, 1, 2, 1] : [0, 2, 1, 2, 0, 2, 1, 2];
      return order.map((k, j) => n(c[k], j * 2, 2, j % 2 === 0 ? 60 : 40));
    }),
    channel('pitch', bass(90, 'triangle', 500, 48), i => [n(roots[i >> 1], 0, i % 2 === 0 ? 12 : 16, 85, i % 2 === 0 ? 70 : 50)]),
    channel('pitch', blip(30), i => {
      // A sparse high "data" figure every other bar, from the chord.
      if (i % 4 !== 1 && i % 4 !== 3) return [];
      const c = up(chords[i >> 1]).map(x => x + 12);
      return i % 4 === 1 ? [n(c[2], 10, 1, 60), n(c[1], 12, 1, 50)] : [n(c[0], 6, 1, 55), n(c[2], 8, 1, 45), n(c[1], 14, 1, 35)];
    }),
  ]);
}

// ---------- roam: D minor, 92 bpm, a chord a bar ----------
function roam() {
  const chords = [
    ['D3', 'F3', 'A3'], ['A#2', 'D3', 'F3'], ['F3', 'A3', 'C4'], ['C3', 'E3', 'G3'],
    ['D3', 'F3', 'A3'], ['A#2', 'D3', 'F3'], ['G2', 'A#2', 'D3'], ['A2', 'C#3', 'E3'],
  ];
  const roots = ['D2', 'A#1', 'F2', 'C2', 'D2', 'A#1', 'G1', 'A1'];
  // The lead's tune over bars 9 to 16 (two bars to a phrase): [name, step, length].
  const tune = [
    [['A4', 0, 6], ['G4', 6, 2], ['F4', 8, 4], ['E4', 12, 4]],
    [['D4', 0, 10], ['F4', 12, 4]],
    [['C5', 0, 6], ['A#4', 6, 2], ['A4', 8, 4], ['G4', 12, 4]],
    [['E4', 0, 12]],
    [['F4', 0, 4], ['A4', 4, 4], ['D5', 8, 8]],
    [['C5', 0, 4], ['A#4', 4, 4], ['A4', 8, 8]],
    [['A#4', 0, 6], ['A4', 6, 2], ['G4', 8, 8]],
    [['A4', 0, 8], ['C#5', 8, 8]],
  ];
  return song(92, [
    channel('pitch', pad(45, 1200), i => [n(chords[i % 8], 0, 16, 55, 50)]),
    channel('pitch', arp(40, '1/4 pulse', 35), i => {
      const c = chords[i % 8].map(x => p(x) + 12);
      const order = [0, 1, 2, 1, 2, 0, 1, 2];
      return order.map((k, j) => n(c[k] + (j >= 4 && i % 2 === 1 ? 12 : 0), j * 2, 2, j % 2 === 0 ? 55 : 35));
    }),
    channel('pitch', bass(100, 'triangle', 600, 3), i => {
      const r = p(roots[i % 8]);
      return [0, 2, 4, 6, 8, 10, 12, 14].map((s, j) => n(j === 3 || j === 7 ? r + 12 : r, s, 2, j % 2 === 0 ? 85 : 60));
    }),
    channel('pitch', lead(55), i => i < 8 ? [] : tune[i - 8].map(([name, at, len]) => n(name, at, len, 70, 50))),
    channel('drum', noise(45), i => [2, 6, 10, 14].map(s => n(11, s, 1, i % 4 === 3 && s === 14 ? 70 : 45))),
  ]);
}

// ---------- run: E minor with a flat second, 118 bpm ----------
function run() {
  const roots = ['E2', 'E2', 'C2', 'C2', 'A1', 'A1', 'B1', 'F2'];
  const stabs = [['E3', 'G3', 'B3'], ['E3', 'G3', 'B3'], ['C3', 'E3', 'G3'], ['C3', 'E3', 'G3'],
                 ['A2', 'C3', 'E3'], ['A2', 'C3', 'E3'], ['B2', 'D#3', 'F#3'], ['F3', 'A3', 'C4']];
  // A riff on the root: root, root, octave, root, flat second, root, minor third, root.
  const riff = [0, 0, 12, 0, 1, 0, 3, 0];
  const motif = [
    [['B4', 0, 2], ['E5', 4, 2], ['D5', 6, 2], ['B4', 8, 4], ['G4', 12, 4]],
    [['A4', 0, 4], ['B4', 4, 4], ['F#4', 8, 8]],
  ];
  return song(118, [
    channel('pitch', bass(100, 'sawtooth', 450, 2), i => {
      const r = p(roots[i >> 1]);
      return riff.map((k, j) => n(r + k, j * 2, 2, j % 2 === 0 ? 90 : 70));
    }),
    channel('pitch', stab(40), i => {
      const c = stabs[i >> 1];
      return [3, 7, 11, 15].map((s, j) => n(c, s, 1, j === 3 ? 60 : 45));
    }),
    channel('pitch', kick(100), i => {
      const hits = i % 4 === 3 ? [0, 6, 8, 12, 14] : [0, 8, 10];
      return hits.map(s => n('E3', s, 2, 100, 0, -24));
    }),
    channel('pitch', lead(45), i => {
      if (i < 8) return [];
      return motif[(i - 8) % 2].map(([name, at, len]) => n(name, at, len, 65, 45));
    }),
    channel('drum', noise(55, 12), i => [4, 12].map(s => n(6, s, 2, 80, 30))),
    channel('drum', noise(35), i => {
      const steps = i % 2 === 0 ? [0, 2, 4, 6, 8, 10, 12, 14] : [0, 2, 4, 6, 8, 10, 12, 13, 14, 15];
      return steps.map(s => n(11, s, 1, s % 4 === 2 ? 60 : 35));
    }),
  ]);
}

export const songs = { hub, roam, run };
