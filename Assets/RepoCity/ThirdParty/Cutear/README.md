# Cutear (vendored)

C# port of Mapbox's earcut polygon triangulation. Turns real building footprints (with courtyards) into
roof triangles, and water and parks into flat shapes.

- Source: https://github.com/oberbichler/Cutear
- Commit: 9318a1705773fc7b93947b818ab75f1020ba6c65
- License: ISC, Copyright (c) 2018-2026, Thomas Oberbichler (see LICENSE.txt)
- File taken: `Cutear/Cutear.cs`. One line added at the top, `#nullable enable`: its own project builds with
  nullable annotations on, and Unity's compiler warns about them without it.
