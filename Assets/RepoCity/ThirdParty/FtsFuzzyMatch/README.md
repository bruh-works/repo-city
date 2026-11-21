# fts_fuzzy_match (C# port)

Ranks the map search's suggestions as you type, Sublime Text style: the letters you type, in order, anywhere in a
name, with bonuses for letters at the start of words (after `/`, `-`, `.`, `_` or a space), in a row, or at a camel
hump. It also returns where the letters matched, so the suggestions highlight them.

- Source: [forrestthewoods/lib_fts](https://github.com/forrestthewoods/lib_fts), `code/fts_fuzzy_match.js` (version
  0.2.0) at commit `350529579db315c3d0c579f70d871ef13400d418`, by Forrest Smith, with contributions by Jørgen Tjernø
  and Anurag Awasthi
- Ported to C# in `FtsFuzzyMatch.cs`. Its header lists what changed: matched positions come back to the caller and the
  recursion limit is counted across the whole search, both as in the library's C++ version; `/`, `-` and `.` are
  separators; strings that can't match are rejected before the scored search.
- License: dual-licensed to the public domain and under "a perpetual, irrevocable license to copy, modify, publish, and
  distribute this file as you see fit" (the original header, kept at the top of the port)

`Scripts/World/MapFilter.cs` uses it.
