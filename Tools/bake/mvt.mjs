// A small Mapbox Vector Tile reader with no dependencies: layers, features, their properties and geometry
// (in tile coordinates, 0..extent). Enough for the bake to look things up in OpenMapTiles tiles.
//
//   import { readTile, tileToLatLon } from './mvt.mjs';
//   const layers = readTile(buffer);            // { place: { extent, features: [{ type, props, geometry }] }, ... }
//   feature.type: 1 point, 2 line, 3 polygon; feature.geometry: [[ [x, y], ... ], ...] (one array per part)

class Reader {
  constructor(buf, pos = 0, end = buf.length) { this.buf = buf; this.pos = pos; this.end = end; }
  varint() {
    let result = 0, shift = 0, b;
    do { b = this.buf[this.pos++]; result += (b & 0x7f) * 2 ** shift; shift += 7; } while (b >= 0x80);
    return result;
  }
  skip(wire) {
    if (wire === 0) this.varint();
    else if (wire === 1) this.pos += 8;
    else if (wire === 2) this.pos += this.varint();
    else if (wire === 5) this.pos += 4;
    else throw new Error(`unknown wire type ${wire}`);
  }
  sub() { const len = this.varint(); const r = new Reader(this.buf, this.pos, this.pos + len); this.pos += len; return r; }
  string() { const r = this.sub(); return new TextDecoder().decode(this.buf.subarray(r.pos, r.end)); }
  packed() { const r = this.sub(); const out = []; while (r.pos < r.end) out.push(r.varint()); return out; }
}

export function readTile(buf) {
  const layers = {};
  const r = new Reader(buf);
  while (r.pos < r.end) {
    const tag = r.varint();
    if (tag >> 3 === 3 && (tag & 7) === 2) { const layer = readLayer(r.sub()); layers[layer.name] = layer; }
    else r.skip(tag & 7);
  }
  return layers;
}

function readLayer(r) {
  const layer = { name: '', extent: 4096, keys: [], values: [], features: [] };
  const raw = [];
  while (r.pos < r.end) {
    const tag = r.varint(), field = tag >> 3, wire = tag & 7;
    if (field === 1) layer.name = r.string();
    else if (field === 2) raw.push(r.sub());
    else if (field === 3) layer.keys.push(r.string());
    else if (field === 4) layer.values.push(readValue(r.sub()));
    else if (field === 5) layer.extent = r.varint();
    else r.skip(wire);
  }
  layer.features = raw.map(f => readFeature(f, layer));
  return layer;
}

function readValue(r) {
  let v = null;
  const view = new DataView(r.buf.buffer, r.buf.byteOffset);
  while (r.pos < r.end) {
    const tag = r.varint(), field = tag >> 3, wire = tag & 7;
    if (field === 1) v = r.string();
    else if (field === 2) { v = view.getFloat32(r.pos, true); r.pos += 4; }
    else if (field === 3) { v = view.getFloat64(r.pos, true); r.pos += 8; }
    else if (field === 4 || field === 5) v = r.varint();
    else if (field === 6) { const n = r.varint(); v = n % 2 ? -(n + 1) / 2 : n / 2; }
    else if (field === 7) v = r.varint() !== 0;
    else r.skip(wire);
  }
  return v;
}

function readFeature(r, layer) {
  const f = { type: 0, props: {}, geometry: [] };
  let tags = [], geom = [];
  while (r.pos < r.end) {
    const tag = r.varint(), field = tag >> 3, wire = tag & 7;
    if (field === 2) tags = r.packed();
    else if (field === 3) f.type = r.varint();
    else if (field === 4) geom = r.packed();
    else r.skip(wire);
  }
  for (let i = 0; i + 1 < tags.length; i += 2) f.props[layer.keys[tags[i]]] = layer.values[tags[i + 1]];
  let x = 0, y = 0, part = null;
  for (let i = 0; i < geom.length;) {
    const cmd = geom[i] & 7, count = geom[i] >>> 3;
    i++;
    if (cmd === 1 || cmd === 2) {
      for (let k = 0; k < count; k++) {
        const dx = geom[i++], dy = geom[i++];
        x += (dx >>> 1) ^ -(dx & 1);
        y += (dy >>> 1) ^ -(dy & 1);
        if (cmd === 1) { part = [[x, y]]; f.geometry.push(part); } else part.push([x, y]);
      }
    } else if (cmd === 7 && part) part.push(part[0]);
  }
  return f;
}

/** A point in tile z/x/y (tile coordinates 0..extent) as [lat, lon]. */
export function tileToLatLon(z, x, y, px, py, extent) {
  const n = 2 ** z;
  const lon = (x + px / extent) / n * 360 - 180;
  const m = Math.PI * (1 - 2 * (y + py / extent) / n);
  return [Math.atan(Math.sinh(m)) * 180 / Math.PI, lon];
}
