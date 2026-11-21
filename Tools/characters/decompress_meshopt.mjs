// Unpacks EXT_meshopt_compression in .glb files so tools without meshopt support (Blender) can read them.
// Usage: node decompress_meshopt.mjs <path to meshopt_decoder.mjs> <input dir> <output dir>
// The decoder comes from github.com/zeux/meshoptimizer (js/meshopt_decoder.mjs, MIT).

import { mkdir, readdir, readFile, writeFile } from 'node:fs/promises';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const [decoderPath, inDir, outDir] = process.argv.slice(2);
if (!decoderPath || !inDir || !outDir) {
  console.error('usage: node decompress_meshopt.mjs <meshopt_decoder.mjs> <input dir> <output dir>');
  process.exit(1);
}
const { MeshoptDecoder } = await import(pathToFileURL(path.resolve(decoderPath)).href);
await MeshoptDecoder.ready;
await mkdir(outDir, { recursive: true });

for (const file of (await readdir(inDir)).filter(f => f.toLowerCase().endsWith('.glb'))) {
  const glb = await readFile(path.join(inDir, file));
  const out = unpack(glb);
  await writeFile(path.join(outDir, file), out);
  console.log(`${file}: ${glb.length} -> ${out.length} bytes`);
}

function unpack(glb) {
  const dv = new DataView(glb.buffer, glb.byteOffset, glb.byteLength);
  if (dv.getUint32(0, true) !== 0x46546c67) throw new Error('not a GLB file');
  let offset = 12, json = null, bin = new Uint8Array(0);
  while (offset < glb.length) {
    const len = dv.getUint32(offset, true);
    const type = dv.getUint32(offset + 4, true);
    const chunk = glb.subarray(offset + 8, offset + 8 + len);
    if (type === 0x4e4f534a) json = JSON.parse(new TextDecoder().decode(chunk));
    else if (type === 0x004e4942) bin = chunk;
    offset += 8 + len;
  }
  const used = json.extensionsUsed ?? [];
  if (!used.includes('EXT_meshopt_compression')) return glb;

  const parts = [];
  let size = 0;
  json.bufferViews = json.bufferViews.map(view => {
    const ext = view.extensions?.EXT_meshopt_compression;
    let data;
    if (ext) {
      if ((ext.buffer ?? 0) !== 0) throw new Error('compressed data outside the BIN chunk');
      const start = ext.byteOffset ?? 0;
      data = new Uint8Array(ext.count * ext.byteStride);
      MeshoptDecoder.decodeGltfBuffer(data, ext.count, ext.byteStride, bin.subarray(start, start + ext.byteLength), ext.mode, ext.filter ?? 'NONE');
    } else {
      if ((view.buffer ?? 0) !== 0) throw new Error('uncompressed data outside the BIN chunk');
      const start = view.byteOffset ?? 0;
      data = bin.subarray(start, start + view.byteLength);
    }
    const pad = (4 - (size % 4)) % 4;
    if (pad) { parts.push(new Uint8Array(pad)); size += pad; }
    const next = { ...view, buffer: 0, byteOffset: size, byteLength: data.length };
    if (next.extensions) {
      next.extensions = { ...next.extensions };
      delete next.extensions.EXT_meshopt_compression;
      if (!Object.keys(next.extensions).length) delete next.extensions;
    }
    parts.push(data);
    size += data.length;
    return next;
  });

  json.buffers = [{ byteLength: size }];
  json.extensionsUsed = used.filter(e => e !== 'EXT_meshopt_compression');
  if (!json.extensionsUsed.length) delete json.extensionsUsed;
  if (json.extensionsRequired) {
    json.extensionsRequired = json.extensionsRequired.filter(e => e !== 'EXT_meshopt_compression');
    if (!json.extensionsRequired.length) delete json.extensionsRequired;
  }

  const jsonBytes = new TextEncoder().encode(JSON.stringify(json));
  const jsonPad = (4 - (jsonBytes.length % 4)) % 4;
  const binPad = (4 - (size % 4)) % 4;
  const total = 12 + 8 + jsonBytes.length + jsonPad + 8 + size + binPad;
  const out = new Uint8Array(total);
  const o = new DataView(out.buffer);
  o.setUint32(0, 0x46546c67, true);
  o.setUint32(4, 2, true);
  o.setUint32(8, total, true);
  let p = 12;
  o.setUint32(p, jsonBytes.length + jsonPad, true); o.setUint32(p + 4, 0x4e4f534a, true); p += 8;
  out.set(jsonBytes, p); out.fill(0x20, p + jsonBytes.length, p + jsonBytes.length + jsonPad); p += jsonBytes.length + jsonPad;
  o.setUint32(p, size + binPad, true); o.setUint32(p + 4, 0x004e4942, true); p += 8;
  for (const part of parts) { out.set(part, p); p += part.length; }
  return Buffer.from(out);
}
