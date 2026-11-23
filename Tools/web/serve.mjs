#!/usr/bin/env node
// Serves the Repo City web build locally, with no dependencies.
//   node Tools/web/serve.mjs [build folder] [port]     defaults: Builds/WebGL 8080
// Open http://localhost:8080/ to play, or http://localhost:8080/?bench for the frame-rate tour.
// Files ending in .gz or .br are sent with Content-Encoding headers; .unityweb files (the loader's own
// decompression fallback) are sent as they are.

import http from 'node:http';
import fs from 'node:fs';
import path from 'node:path';

const root = path.resolve(process.argv[2] ?? 'Builds/WebGL');
const port = Number(process.argv[3] ?? 8080);
const TYPES = {
  '.html': 'text/html; charset=utf-8', '.js': 'application/javascript', '.wasm': 'application/wasm',
  '.data': 'application/octet-stream', '.json': 'application/json', '.css': 'text/css', '.png': 'image/png',
  '.ico': 'image/x-icon', '.svg': 'image/svg+xml', '.unityweb': 'application/octet-stream',
  '.mp4': 'video/mp4', '.srt': 'text/plain; charset=utf-8',
};

http.createServer((req, res) => {
  const url = decodeURIComponent((req.url ?? '/').split('?')[0]);
  const file = path.join(root, url.endsWith('/') ? `${url}index.html` : url);
  if (!file.startsWith(root)) { res.writeHead(403).end(); return; }
  fs.stat(file, (err, stat) => {
    if (err || !stat.isFile()) { res.writeHead(404, { 'Content-Type': 'text/plain' }).end('not found'); return; }
    const headers = { 'Cache-Control': 'no-store', 'Content-Length': stat.size };
    let ext = path.extname(file);
    if (ext === '.gz' || ext === '.br') {
      headers['Content-Encoding'] = ext === '.gz' ? 'gzip' : 'br';
      ext = path.extname(file.slice(0, -ext.length));
    }
    headers['Content-Type'] = TYPES[ext] ?? 'application/octet-stream';
    // A video asks for byte ranges (the opening film in StreamingAssets/Video).
    const range = /^bytes=(\d*)-(\d*)$/.exec(req.headers.range ?? '');
    if (range && !headers['Content-Encoding'] && (range[1] !== '' || range[2] !== '')) {
      const start = range[1] === '' ? Math.max(0, stat.size - Number(range[2])) : Number(range[1]);
      const end = range[1] !== '' && range[2] !== '' ? Math.min(Number(range[2]), stat.size - 1) : stat.size - 1;
      if (start > end) { res.writeHead(416, { 'Content-Range': `bytes */${stat.size}` }).end(); return; }
      headers['Accept-Ranges'] = 'bytes';
      headers['Content-Range'] = `bytes ${start}-${end}/${stat.size}`;
      headers['Content-Length'] = end - start + 1;
      res.writeHead(206, headers);
      fs.createReadStream(file, { start, end }).pipe(res);
      return;
    }
    headers['Accept-Ranges'] = 'bytes';
    res.writeHead(200, headers);
    fs.createReadStream(file).pipe(res);
  });
}).listen(port, () => console.log(`Serving ${root} at http://localhost:${port}/`));
