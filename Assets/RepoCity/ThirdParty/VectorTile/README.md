# vector-tile-cs (vendored)

Reads Mapbox Vector Tiles (the OpenStreetMap tiles the real cities are built from) in plain C#,
so it runs in the web build.

- Source: https://github.com/mapbox/vector-tile-cs
- Commit: e090de26e8b456d291214418c9c468499713fa8b
- License: BSD 3-Clause, Copyright (c) 2017, Mapbox (see LICENSE.txt)
- Files taken: `src/PbfReader/{Constants,PbfReader}.cs`, `src/VectorTileReader/{VectorTile,VectorTileFeature,VectorTileLayer,VectorTileReader}.cs`,
  `src/Geometry/{DecodeGeometry,Geometry,Util,clipper}.cs`.
- One change of ours (Nov 24, 2026): `VectorTileReader.cs` zigzag-decodes signed integer values (`sint_value`), as the
  vector tile format says; upstream added the raw varint, which doubled every building height in the tiles. The rest is
  unchanged.
- `clipper.cs` is Angus Johnson's Clipper 6.4.0 (Boost Software License 1.0, see the header in the file),
  which vector-tile-cs ships for clipping shapes at tile edges.
