# Credits

A game by **Blaze & Bongy Jr**

Repo City is built from public GitHub repositories and open data. Everything below either ships in the game or made
something that does. The full license texts are in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)
(THIRD_PARTY_NOTICES.txt next to the web build).

Every building is a real public repo, from the GitHub API. Its bugs are its real open "good first issue" issues.

## Engine

- Unity 6000.6.8f1, with the Universal Render Pipeline, the Input System and uGUI

## Code in the game

| What it does | From | License |
| --- | --- | --- |
| Reads the real cities' map tiles | [mapbox/vector-tile-cs](https://github.com/mapbox/vector-tile-cs), with Clipper 6.4.0 by Angus Johnson | BSD 3-Clause; Clipper: Boost Software License 1.0 |
| Triangulates roofs, parks and water | [oberbichler/Cutear](https://github.com/oberbichler/Cutear), a C# port of Mapbox's earcut | ISC |
| The compass strip | [CommanderFoo/Unity-Horizontal-Compass](https://github.com/CommanderFoo/Unity-Horizontal-Compass) | MIT |
| Saves banked progress in the browser | `BrowserStorage` from [Ambiguous-Interactive/unity-helpers](https://github.com/Ambiguous-Interactive/unity-helpers) | MIT |
| The corruption hazards' red domes | The energy shield Shader Graph and its stripes texture from [daniel-ilett/shaders-stylised-shield](https://github.com/daniel-ilett/shaders-stylised-shield) | MIT |
| Ranks the map search's suggestions and highlights the matched letters | `fts_fuzzy_match` 0.2.0 from [forrestthewoods/lib_fts](https://github.com/forrestthewoods/lib_fts), by Forrest Smith, ported to C# | Public domain (or a perpetual license to copy, modify, publish and distribute) |
| Forgives typos in the map search | [DanHarltey/Fastenshtein](https://github.com/DanHarltey/Fastenshtein) (three files, unchanged) | MIT |
| How the Overwriters see: a 28 m, 90° cone, with buildings in the way | `FieldOfView.cs` from [SebLague/Field-of-View](https://github.com/SebLague/Field-of-View) (Episode 03, unchanged) | MIT |
| The Overwriters' routes along the real streets | [roy-t/AStar](https://github.com/roy-t/AStar) (the Roy-T.AStar library, unchanged) | MIT |
| The hoverboard camera's springs (its heading turning after the board, its speed smoothed) | `Spring.cs` and `MathExtensions.cs` from [JLPM22/MotionMatching](https://github.com/JLPM22/MotionMatching) (unchanged), by Jose Luis Ponton, after Daniel Holden's article [Spring-It-On](https://theorangeduck.com/page/spring-roll-call) | MIT |

## Packages

Installed through Unity's Package Manager at pinned versions.

| What it does | From | License |
| --- | --- | --- |
| The run's and the Overwriters' state machines | [Inspiaaa/UnityHFSM](https://github.com/Inspiaaa/UnityHFSM) v2.3.0 | MIT |
| Game events, such as rewards paid exactly once | [PeturDarri/GenericEventBus](https://github.com/PeturDarri/GenericEventBus), commit 8246d96 | MIT |
| UI tweens and text effects | [annulusgames/LitMotion](https://github.com/annulusgames/LitMotion) v2.0.2 | MIT |
| The hoverboard camera: following, framing, the speed mix, the handheld shake and landing bump, the blends on and off | [Cinemachine](https://github.com/Unity-Technologies/com.unity.cinemachine) 6.6.0, a Unity 6.6 core package (with its Handheld_wideangle_mild noise profile; it bundles Clipper, Boost Software License), with its dependencies Splines 2.9.1 and Settings Manager 2.1.1 | Unity Companion License |
| Screen glitch effect (analog and digital) | [keijiro/KinoGlitchURP](https://github.com/keijiro/KinoGlitchURP) 1.0.0 | Unlicense |
| Noise for the glitch effect | [keijiro/NoiseShader](https://github.com/keijiro/NoiseShader) 3.0.1 | MIT |

## Patterns we followed

No code copied; our code follows these designs and says so where it does.

| What | From | License |
| --- | --- | --- |
| Uncommitted Memory's weight rule (an item fits only if it stays under the cap) | [RaulMrSouza/Unity-Crafting-System](https://github.com/RaulMrSouza/Unity-Crafting-System) `Inventory.TryAdd` | MIT |
| The inventory as a model that raises a change event | [SunnyValleyStudio/Unity-Inventory-system-using-SO-and-MVC](https://github.com/SunnyValleyStudio/Unity-Inventory-system-using-SO-and-MVC) `InventorySO` | MIT |
| The save as a JsonUtility object, with a ledger of finished ids so a run settles once | [UnityTechnologies/open-project-1](https://github.com/UnityTechnologies/open-project-1) `SaveSystem` | Apache-2.0 |
| Contracts as data plus an instance that completes exactly once | [ashblue/unity-quest-journal](https://github.com/ashblue/unity-quest-journal) `QuestInstance` | MIT |
| Repo Man decompiling as Integrity falls: the body cut away below a noisy line, with a glowing edge (in our own CodeSkin shader) | [daniel-ilett/dissolve-urp](https://github.com/daniel-ilett/dissolve-urp), its dissolve Shader Graph | MIT |
| The hoverboard camera's pull-back with speed, a mixing camera weighted by speed | Cinemachine's `MixCamerasBasedOnSpeed` sample (the idea; our own code) | Unity Companion License |
| Mission 3's merge console: Lights Out's rules (a press flips a light and its four neighbors; every light the same wins) and its levels as hand-made layouts | [Firnox/LightsOut](https://github.com/Firnox/LightsOut), its three-part Unity tutorial (our own code and layouts) | Unlicense |
| Mission 5's link console: the rules of Net (turn tiles until every pipe end meets another and every tile reaches the source) | Net, from Simon Tatham's Portable Puzzle Collection, mirrored at [ghewgill/puzzles](https://github.com/ghewgill/puzzles) (our own code and four hand-made layouts; no code copied) | MIT |
| The map filter's chips written as search qualifiers (`language:Rust`), and typing one to narrow the suggestions | GitHub's own [search syntax](https://docs.github.com/en/search-github/getting-started-with-searching-on-github/understanding-the-search-syntax) | (a design, no text copied) |

## Fonts

| Font | From | License |
| --- | --- | --- |
| Repo City Han, for Chinese, Japanese and Korean text | Noto Sans SC from [notofonts/noto-cjk](https://github.com/notofonts/noto-cjk), cut down to the characters the game shows | SIL Open Font License 1.1 |
| Roboto, on the compass | Comes with [CommanderFoo/Unity-Horizontal-Compass](https://github.com/CommanderFoo/Unity-Horizontal-Compass) | SIL Open Font License 1.1 |
| Archivo Condensed, for the end credits (Regular and SemiBold) | [Omnibus-Type/Archivo](https://github.com/Omnibus-Type/Archivo), by the Archivo Project Authors | SIL Open Font License 1.1 |

## Characters

| What | From | License |
| --- | --- | --- |
| Repo Man's and Contribution Man's body and animations | [Mesh2Motion/mesh2motion-app](https://github.com/Mesh2Motion/mesh2motion-app) | CC0 1.0 |

## Sounds

| What | From | License |
| --- | --- | --- |
| The warning sounds: spotted, hit, pickup, Revert, Patch, the push, a dome, a new stage; the merge console's blip, clean merge and alarm; a report page; an uplink opening or closing; an upgrade bought; a transmitter going silent | Our own synth settings (`Tools/sounds/sounds.json`), rendered to WAV by [chr15m/jsfxr](https://github.com/chr15m/jsfxr) (the tool doesn't ship) | jsfxr: Unlicense |

## Music

| What | From | License |
| --- | --- | --- |
| The main theme (the title, the plaza and these credits), a theme for each of the eight cities in a calm and a full arrangement, and the stings (the shift out of Dispatch, the SHIFT bar full, coming home); free roam's and a run's first loops, kept as the fallback | Our own songs (`Tools/music/cities.mjs` and `songs.mjs`), rendered by the synth of [johnnesky/beepbox](https://github.com/johnnesky/beepbox) (its `synth/` source at commit 355e510, in `Tools/music/beepbox`; the tool doesn't ship, only the WAV and Ogg files) | BeepBox: MIT |

## Opening film

| What | From | License |
| --- | --- | --- |
| The 55-second film on New Game, and its subtitles | Made for Repo City in the planning session (`cinematic/opening`). **AI disclosure:** its footage, stills, voice and effects are AI-generated on [Higgsfield](https://higgsfield.ai), except these, which are our own: its last shot (the arrival in Repo City, which is the game's own picture, drawn by the game), the motion-graphics shots (the Rollover clock, and the monitor with Contribution Man, whose portrait is the game's model), made with ffmpeg, and the Hum. It has no music of its own: the game's main theme plays from the arrival | Ours |

## Voices

| What | From | License |
| --- | --- | --- |
| Contribution Man's lines, and the kiosk keepers' (Vela, Folio, Rivet and Combo) | Made for Repo City from our own script. **AI disclosure:** AI-generated text-to-speech, made with [ElevenLabs](https://elevenlabs.io)' Eleven v4 model on [Higgsfield](https://higgsfield.ai). Each keeper is one preset voice directed with one delivery tag on every line (20 of Vela's retaken in her voice with other tags), so each keeps one accent and cadence; no real person's voice was cloned | Ours |

## Arcade

| What | From | License |
| --- | --- | --- |
| STREAKFALL, the arcade machine on the plaza | Our own game; its commits are the city's real open issues | Ours |

## Data

| What | From | License |
| --- | --- | --- |
| The top repositories the city is built from | [EvanLi/Github-Ranking](https://github.com/EvanLi/Github-Ranking) | MIT |
| Repo names, stars, descriptions, open issues and commit activity | The GitHub REST and GraphQL APIs | Public data |
| District colors | [github-linguist/linguist](https://github.com/github-linguist/linguist) | MIT |
| Where each repo is from | [dr5hn/countries-states-cities-database](https://github.com/dr5hn/countries-states-cities-database) | ODbL 1.0 |
| The world outline | [Natural Earth](https://github.com/nvkelso/natural-earth-vector) | Public domain |
| The real cities: streets, buildings, water and parks, street names and landmark names | Map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, in the [OpenMapTiles](https://github.com/openmaptiles/openmaptiles) schema (© OpenMapTiles), from [OpenFreeMap](https://github.com/hyperknot/openfreemap) | ODbL 1.0 |

## Tools (not shipped)

- [Node.js](https://github.com/nodejs/node) runs the bake scripts in `Tools/`
- [fonttools/fonttools](https://github.com/fonttools/fonttools) (MIT) cuts the Chinese font
- [zeux/meshoptimizer](https://github.com/zeux/meshoptimizer) (MIT) unpacks the character animations once
- [Blender](https://www.blender.org/) (GPL) converts the characters to FBX

Made with Unity 6 for GitHub Game Off 2026.
