# Repo City

A night city made of living code, built for GitHub Game Off 2026 (theme: SHIFT).
Every building is a real public GitHub repository: ring roads mark the year each repo was
created (oldest at the center), wedges are language districts, and each building's windows
glow with that repo's commits from the last 52 weeks.

Made with Unity 6000.6.8f1 (URP), for the web.

## Build the city data

The city is baked from public GitHub data into `Assets/RepoCity/Data/city.json`.

```
cd Tools/bake
node bake.mjs              # full bake, about 1,000 repos (needs a token, see below)
node bake.mjs --synthetic  # offline test city with made-up years and activity
```

For a full bake, put `GITHUB_TOKEN=...` in `Tools/bake/.env` (git-ignored). A fine-grained
token with read-only access to public repositories is enough. The token never ships in the game.

Each repo also gets a place on the world map (`Tools/bake/geo.mjs`): the location written on its
owner's GitHub profile or, when that says nothing usable, where its top contributors say they are,
weighted by commits. Places are city-level at most and rounded to about 10 km. Only places are
written out, never logins or profile text. Repos with no place go to "The Cloud". The bake also
writes `Assets/RepoCity/Data/world.json`, the world outline the in-game maps draw.

### Real cities

A repo's lobby has an origin table. In a city that has been baked, the table shifts Repo Man into
that real city. Its streets, water, parks and every building at its real height are rebuilt in code
from OpenStreetMap. Each repo placed in the city adopts a real tower there, with a door, and its own
table shifts him back. A table's shift is free roam: no clock, no Overwriters, and nothing fixed there counts.
Missions start at the Dispatch terminal on Repo City's plaza: a clock, contracts, corruption domes, and the
Overwriters, who patrol the real streets (routes from a graph of the city's own roads), see in a cone, chase, and
knock what Repo Man carries onto the street. F sends out a Revert pulse that stuns the ones close by, R uses a Patch
Module, and they can't follow him inside: they wait at the door. Pushing at the extraction point is loud.

On the hoverboard (H) the camera works like a skate game's: low behind the board, looking at his shoulders, a little
left of center, turning with the board a beat behind it, and pulling back and widening as he speeds up, with a light
handheld shake and a slight fisheye. Walking keeps the plain follow camera; the two blend over half a second.
`camtest` (the editor's command watcher) and `index.html?camera` ride Repo City, Toronto and New York City to check it
never pops, never sits in or behind a wall, and never snaps getting on or off.

```
cd Tools/bake
node realcity.mjs --city "Palo Alto, CA, United States"   # after bake.mjs; no token needed
```

It picks the repos placed in or near that city, downloads the z14 vector tiles around them from
OpenFreeMap once, and freezes them into `Assets/StreamingAssets/RealCities/<city>/` with a
`manifest.json`, then lists the city in `RealCities/index.json`. Each city is centered on its
OpenStreetMap place point (its downtown), read from the same tiles, not the gazetteer's position,
which can be kilometers off (Toronto's is 5.8 km away, in Forest Hill).

| City | `--city` | Tiles | Repos |
| --- | --- | --- | --- |
| Palo Alto | `"Palo Alto, CA, United States"` | 11 (2.3 MB) | 60, from Palo Alto and Menlo Park |
| Toronto | `"Toronto, ON, Canada"` | 6 (2.4 MB) | 29 |
| San Francisco | `"San Francisco, CA, United States"` | 4 (2.1 MB) | 100 |
| Hangzhou | `"Hangzhou, China"` | 6 (0.3 MB) | 53 |
| New York City | `"New York City, NY, United States"` | 4 (2.3 MB) | 47 |
| Washington, DC | `"Washington D.C., DC, United States"` | 4 (1.4 MB) | 27 |
| Sydney | `"Sydney, Australia"` | 6 (2.2 MB) | 27 |
| Dubai | `"Dubai, United Arab Emirates" --center "25.1918,55.2723" --center-name "Burj Khalifa (OpenStreetMap place)"` | 6 (0.7 MB) | 25 |

Dubai is centered on the OpenStreetMap place "Burj Khalifa" (its downtown) instead of its city point by the Creek,
7.7 km north, so it has the Burj Khalifa and the Sheikh Zayed Road towers. Street names in Arabic or Hebrew script
with no Latin spelling are left off: Unity's text can't join those letters or run them right to left.

Cities have more repos than the ranking lists. `node cityrepos.mjs --city "<place>" --as "<how profiles write it>"`
searches GitHub's users and organizations by location, keeps those whose location the gazetteer puts in that city
(the rule the bake places repos by), and writes their most-starred public repos (1,500+ stars, up to 25 a city) to
`Tools/bake/extra-repos.json`. `node bake.mjs --add-extras` then adds them to Repo City without re-baking the rest;
a full bake includes them too. Run `realcity.mjs` for the city afterwards so its towers include them.

`node contracts.mjs` bakes each real city's contracts for the Extraction Protocol runs into
`Assets/RepoCity/Resources/Contracts/contracts.json`: one routine repair per repo placed in the city with an open "good first
issue". Run it after a bake or a new city too. The issues are only read; repairing one is game state, never a write to GitHub.

After a bake or a new city, `node cjkfont.mjs` rebuilds Repo City Han, the small font for Chinese, Japanese and
Korean text (street names like 中环东路 in Hangzhou, and Chinese repos' bugs, folders and descriptions). A web game
can't use the computer's fonts, so without it that text would be blank in the browser. It needs Python with
fontTools (`pip install fonttools`; pass `--python <path>` for another Python).

Every real city has its real street names, from the tiles' `transportation_name` layer: street signs
on the named corners near Repo Man, the street he's on at the bottom right of the screen, and names
along the streets on the map (M). `Tools/bake/mvt.mjs` is the small vector tile reader the bake uses.

Their landmarks are named too, from the same tiles' `poi` layer (`Scripts/RealCity/RealLandmarks.cs`): up to 16 per
city, picked by kind (seats of government, monuments and memorials, attractions, museums, stadiums, cathedrals and
mosques, theatres) and by how many other names on the map mention them, and spread out. Each gets a sign at street
level near it and a label on the map. English names where the map has them; Chinese names otherwise, so
`cjkfont.mjs` also keeps the characters of landmark names.

## Open the city in Unity

1. Open this folder in Unity 6000.6.8f1.
2. Menu **Repo City > Set Up City Scene**. It creates `Assets/RepoCity/Scenes/City.unity`,
   the materials and the night post-processing, then builds the city.
3. Press Play, then New Game. WASD moves Repo Man, the mouse looks, E goes into buildings, H calls the
   hoverboard and M (or Tab) opens the map: click a building on it to set a waypoint for the compass. On the map,
   / searches: pick districts and real cities, or type a language, a city, a country or a repo (typos forgiven) to
   narrow the map to them; Backspace drops the last filter.
   Esc pauses; the title screen's Controls page lists everything. New Game plays the opening film first (any key
   skips it). The plaza's Dispatch console sends Repo Man on the story's eight missions; across from the Archive
   stands STREAKFALL, an arcade machine whose falling commits are the city's real open issues (our own game).
4. **Repo City > Save Screenshots** writes an overview and a top-down map to `Screenshots/`.
   **Repo City > Save Aerial Map** writes `Screenshots/aerial-map.png`: north up, with the repos that shift into a
   real city, each with its distance, clock direction and compass bearing from where Repo Man starts.
   **Repo City > Save Hazard Shots** writes a corruption dome (`hazard-*.png`) and Repo Man at falling Integrity
   (`figure-integrity-*.png`).

## License

Our code is [MIT](LICENSE). Our own story, characters, music, sounds, voices and film are © 2026 Blaze & Bongy Jr,
all rights reserved. [LICENSE-ASSETS.md](LICENSE-ASSETS.md) says exactly what each covers. Third-party code, data and
assets keep their own licenses, listed below.

## Credits

[CREDITS.md](CREDITS.md) lists everything by category, and [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md) has the
full license texts. Every web build carries both next to `index.html`, with Emscripten's notices in `licenses/`.
When you add anything third-party, credit it in CREDITS.md, add a section for it in `Tools/notices/make-notices.mjs`
and run `node Tools/notices/make-notices.mjs`.

- Repo rankings: [EvanLi/Github-Ranking](https://github.com/EvanLi/Github-Ranking) (MIT)
- Language colors: [github-linguist/linguist](https://github.com/github-linguist/linguist) (MIT)
- Repo data: the GitHub REST and GraphQL APIs
- World outline: [Natural Earth](https://github.com/nvkelso/natural-earth-vector) 1:110m coastlines and borders (public domain)
- Place names and positions: [dr5hn/countries-states-cities-database](https://github.com/dr5hn/countries-states-cities-database)
  (ODbL-1.0). The place fields in `city.json` (`place`, `cc`, `lat`, `lon`, `spread`) are derived from it
  and are available under the ODbL; its sources are listed in that repo's `.github/licenses/SOURCES.txt`.
- Character body and animations: [Mesh2Motion](https://github.com/Mesh2Motion/mesh2motion-app) (CC0), see `Tools/characters/README.md`
- Real cities: map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors (ODbL-1.0), in the
  [OpenMapTiles](https://github.com/openmaptiles/openmaptiles) schema (© OpenMapTiles), from
  [OpenFreeMap](https://github.com/hyperknot/openfreemap) tiles. The tiles in `Assets/StreamingAssets/RealCities/`
  are derived from OpenStreetMap and are available under the ODbL. The game credits them on screen in every real city.
- Vector tile reader: [mapbox/vector-tile-cs](https://github.com/mapbox/vector-tile-cs) (BSD-3-Clause), which includes
  Clipper 6.4.0 (Boost Software License), in `Assets/RepoCity/ThirdParty/VectorTile`
- Roof and park triangulation: [oberbichler/Cutear](https://github.com/oberbichler/Cutear) (ISC), a C# port of
  Mapbox's earcut, in `Assets/RepoCity/ThirdParty/Cutear`
- Compass strip: [CommanderFoo/Unity-Horizontal-Compass](https://github.com/CommanderFoo/Unity-Horizontal-Compass) (MIT),
  with its Roboto font (SIL Open Font License 1.1), in `Assets/RepoCity/ThirdParty/HorizontalCompass`
- Saves: `BrowserStorage` from [Ambiguous-Interactive/unity-helpers](https://github.com/Ambiguous-Interactive/unity-helpers)
  (MIT), in `Assets/RepoCity/ThirdParty/BrowserStorage`
- Corruption domes: the energy shield Shader Graph from
  [daniel-ilett/shaders-stylised-shield](https://github.com/daniel-ilett/shaders-stylised-shield) (MIT), in
  `Assets/RepoCity/ThirdParty/StylisedShield`. Repo Man's decompiling follows
  [daniel-ilett/dissolve-urp](https://github.com/daniel-ilett/dissolve-urp) (MIT) in our own shader.
- Map search: `fts_fuzzy_match` from [forrestthewoods/lib_fts](https://github.com/forrestthewoods/lib_fts) (public
  domain), ported to C# in `Assets/RepoCity/ThirdParty/FtsFuzzyMatch`, and
  [DanHarltey/Fastenshtein](https://github.com/DanHarltey/Fastenshtein) (MIT), in `Assets/RepoCity/ThirdParty/Fastenshtein`
- Overwriters: `FieldOfView.cs` from [SebLague/Field-of-View](https://github.com/SebLague/Field-of-View) (MIT), in
  `Assets/RepoCity/ThirdParty/FieldOfView`, and [roy-t/AStar](https://github.com/roy-t/AStar) (MIT), in
  `Assets/RepoCity/ThirdParty/AStar`; their states run on UnityHFSM
- Hoverboard camera: [Cinemachine](https://github.com/Unity-Technologies/com.unity.cinemachine) 6.6.0 (Unity Companion
  License; a Unity 6.6 core package, with Splines 2.9.1 and Settings Manager 2.1.1 from the editor's own copies), and
  `Spring.cs` and `MathExtensions.cs` from [JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching) (MIT), after
  Daniel Holden's [Spring-It-On](https://theorangeduck.com/page/spring-roll-call), in
  `Assets/RepoCity/ThirdParty/MotionMatchingSpring`
- Mission 3's merge console: Lights Out, following the design of [Firnox/LightsOut](https://github.com/Firnox/LightsOut)
  (Unlicense); our own code (`Scripts/Run/LightsOut.cs`, `Scripts/World/LightsOutConsole.cs`) and layouts
- Mission 5's link console: the rules of Net from Simon Tatham's Portable Puzzle Collection (MIT), mirrored at
  [ghewgill/puzzles](https://github.com/ghewgill/puzzles); our own code (`Scripts/Run/Pipes.cs`,
  `Scripts/World/PipesConsole.cs`) and hand-made layouts
- Warning sounds: our own synth settings in `Tools/sounds/sounds.json`, rendered to WAV by
  [chr15m/jsfxr](https://github.com/chr15m/jsfxr) (Unlicense; `node Tools/sounds/make-sounds.mjs`), in `Tools/sounds/jsfxr`.
  Only the WAVs ship.
- Music: our own songs in `Tools/music/songs.mjs`, rendered to seamless WAV loops by the synth of
  [johnnesky/beepbox](https://github.com/johnnesky/beepbox) (MIT; its `synth/` source at commit 355e510, in
  `Tools/music/beepbox`; `node --experimental-transform-types Tools/music/make-music.mjs`). Only the WAVs ship.
- Opening film (New Game; Continue skips it): made for the game in the planning session. **AI disclosure:** its
  footage, stills, voice and effects are AI-generated on Higgsfield, except its last shot (the arrival in Repo City,
  which the game draws itself: `Scripts/World/OpeningArrival.cs`), its motion-graphics shots and the Hum, which are
  our own. It plays from `Assets/StreamingAssets/Video` with its subtitles (`.srt`), and the game's main theme takes
  over from the arrival.
- Chinese, Japanese and Korean text: Noto Sans SC from [notofonts/noto-cjk](https://github.com/notofonts/noto-cjk)
  (SIL Open Font License 1.1), cut down by `Tools/bake/cjkfont.mjs` to the characters the game shows and renamed
  Repo City Han, in `Assets/RepoCity/Resources/Fonts` with its license
