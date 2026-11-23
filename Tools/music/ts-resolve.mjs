// Node module hooks so BeepBox's TypeScript synth runs as it is (node --experimental-transform-types). Our own code.
// - resolve: its imports name "./X.js" files that exist here as "./X.ts".
// - load: its imports list interfaces and types next to values, which TypeScript's compiler drops but Node's type
//   stripping can't tell apart. Names the imported file declares only as an interface or a type are left out.
import { existsSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

export async function resolve(specifier, context, next) {
  if (specifier.startsWith('.') && specifier.endsWith('.js') && context.parentURL) {
    const js = new URL(specifier, context.parentURL);
    if (!existsSync(fileURLToPath(js))) {
      const ts = new URL(specifier.replace(/\.js$/, '.ts'), context.parentURL);
      if (existsSync(fileURLToPath(ts))) return next(ts.href, context);
    }
  }
  return next(specifier, context);
}

const typeOnly = new Map(); // file path -> names it exports only as types

function typesOf(path) {
  if (!typeOnly.has(path)) {
    const src = readFileSync(path, 'utf8');
    const names = new Set();
    for (const m of src.matchAll(/export\s+(?:declare\s+)?(?:interface|type)\s+(\w+)/g)) names.add(m[1]);
    typeOnly.set(path, names);
  }
  return typeOnly.get(path);
}

export async function load(url, context, next) {
  if (!url.startsWith('file:') || !url.endsWith('.ts')) return next(url, context);
  const path = fileURLToPath(url);
  let source = readFileSync(path, 'utf8');
  const dropped = new Set();
  source = source.replace(/import\s*\{([^}]*)\}\s*from\s*"(\.[^"]+)\.js";/g, (all, list, rel) => {
    const target = fileURLToPath(new URL(rel + '.ts', url));
    if (!existsSync(target)) return all;
    const types = typesOf(target);
    const kept = [];
    for (const s of list.split(',').map(s => s.trim()).filter(Boolean)) {
      const name = s.split(/\s+as\s+/)[0];
      if (types.has(name)) dropped.add(s.split(/\s+as\s+/).pop()); else kept.push(s);
    }
    return kept.length ? `import {${kept.join(', ')}} from "${rel}.js";` : '';
  });
  // ...and a re-export of those imported types ("export {A, B};" with no "from") drops them too.
  if (dropped.size)
    source = source.replace(/export\s*\{([^}]*)\}\s*;/g, (all, list) => {
      const kept = list.split(',').map(s => s.trim()).filter(s => s && !dropped.has(s.split(/\s+as\s+/)[0]));
      return kept.length ? `export {${kept.join(', ')}};` : '';
    });
  return { format: 'module-typescript', source, shortCircuit: true };
}
