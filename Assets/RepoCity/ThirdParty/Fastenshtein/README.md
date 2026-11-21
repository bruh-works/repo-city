# Fastenshtein

Forgives typos in the map search: when a typed word isn't found letter by letter in a name, the Levenshtein distance
between it and the start of each word of a name ("jankins" against "jenkins") finds what was meant.

- Source: [DanHarltey/Fastenshtein](https://github.com/DanHarltey/Fastenshtein), commit
  `4083e7423c058e28ab1a517729524761807e1e44`
- Files, unchanged: `src/Fastenshtein/AutoCompleteLevenshtein.cs`, `src/Fastenshtein/Levenshtein.cs` and
  `src/Fastenshtein/StaticLevenshtein.cs`
- Left out: the Span-based variant and `LevenshteinValue.cs` (not needed), the benchmarks and the tests
- License: MIT, in `LICENSE.txt`

`Scripts/World/MapFilter.cs` uses it.
