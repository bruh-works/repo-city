#!/usr/bin/env node
// Repo City: write THIRD_PARTY_NOTICES.md.
//
//   node Tools/notices/make-notices.mjs
//
// It collects the license texts from the vendored code and fonts in Assets/, from the packages in Unity's package
// cache (open the project in Unity once so Library/PackageCache exists), and from Tools/notices/upstream/ for the
// works whose license file isn't in the project (copied from their GitHub repositories). Run it again whenever
// something third-party is added, and add a section for it below. The web build copies the result next to index.html.
import { readFile, writeFile, readdir } from 'node:fs/promises';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const scriptDir = path.dirname(fileURLToPath(import.meta.url));
const root = path.resolve(scriptDir, '../..');
const here = path.join(scriptDir, 'upstream');
const local = async p => (await readFile(path.join(root, p), 'utf8')).replace(/\r\n/g, '\n').trim();
// A package's license from Unity's package cache (Library/PackageCache/<name>@<hash>/<file>).
const pkg = async (name, file) => {
  const dir = (await readdir(path.join(root, 'Library/PackageCache'))).find(d => d.startsWith(name + '@'));
  if (!dir) throw new Error(`${name} isn't in Library/PackageCache`);
  return local(`Library/PackageCache/${dir}/${file}`);
};
const fetched = async n => (await readFile(path.join(here, `${n}.txt`), 'utf8')).replace(/\r\n/g, '\n').trim();
const block = t => '```text\n' + t + '\n```';

const parts = [
`# Third-party notices

Repo City includes, or is built from, the third-party works below. Each entry says what it is, where it is in this
repository, and its license: the full text where the license asks for it to travel with copies, or the link the
license allows instead. [CREDITS.md](CREDITS.md) has the short list.

## Code in the game

### mapbox/vector-tile-cs (BSD 3-Clause)

Reads the real cities' map tiles. Vendored in \`Assets/RepoCity/ThirdParty/VectorTile\`, from
https://github.com/mapbox/vector-tile-cs, with one change of ours: signed integer values are zigzag-decoded, as the
vector tile format says.

${block(await local('Assets/RepoCity/ThirdParty/VectorTile/LICENSE.txt'))}

### Clipper 6.4.0, by Angus Johnson (Boost Software License 1.0)

Polygon clipping, included with vector-tile-cs in \`Assets/RepoCity/ThirdParty/VectorTile/clipper.cs\`.

${block(await fetched('boost'))}

### oberbichler/Cutear (ISC)

A C# port of Mapbox's earcut; triangulates roofs, parks and water. Vendored in \`Assets/RepoCity/ThirdParty/Cutear\`,
from https://github.com/oberbichler/Cutear.

${block(await local('Assets/RepoCity/ThirdParty/Cutear/LICENSE.txt'))}

### CommanderFoo/Unity-Horizontal-Compass (MIT)

The compass strip at the top of the screen. Vendored in \`Assets/RepoCity/ThirdParty/HorizontalCompass\`, from
https://github.com/CommanderFoo/Unity-Horizontal-Compass.

${block(await local('Assets/RepoCity/ThirdParty/HorizontalCompass/LICENSE.txt'))}

### BrowserStorage, from Ambiguous-Interactive/unity-helpers (MIT)

Saves banked progress in the browser's localStorage. Two files copied unchanged into
\`Assets/RepoCity/ThirdParty/BrowserStorage\`, from https://github.com/Ambiguous-Interactive/unity-helpers at commit
997e12549f255d6829a043c7faa287c00c5fdfe3.

${block(await local('Assets/RepoCity/ThirdParty/BrowserStorage/LICENSE.txt'))}

### daniel-ilett/shaders-stylised-shield (MIT)

The corruption hazards' red domes: the energy shield Shader Graph and its stripes texture, copied unchanged (with their
\`.meta\` files) into \`Assets/RepoCity/ThirdParty/StylisedShield\`, from
https://github.com/daniel-ilett/shaders-stylised-shield at commit 1c12f30c44f579fa14fa6ffb84900309339f09b6.

${block(await local('Assets/RepoCity/ThirdParty/StylisedShield/LICENSE.txt'))}

### fts_fuzzy_match, from forrestthewoods/lib_fts (public domain)

Ranks the map search's suggestions and highlights the matched letters. Version 0.2.0 by Forrest Smith (with Jørgen
Tjernø and Anurag Awasthi), ported to C# from \`code/fts_fuzzy_match.js\` at commit
350529579db315c3d0c579f70d871ef13400d418 of https://github.com/forrestthewoods/lib_fts, in
\`Assets/RepoCity/ThirdParty/FtsFuzzyMatch\`. Its license, kept at the top of the port:

${block(`This software is dual-licensed to the public domain and under the following
license: you are granted a perpetual, irrevocable license to copy, modify,
publish, and distribute this file as you see fit.`)}

### DanHarltey/Fastenshtein (MIT)

Forgives typos in the map search. Three files copied unchanged into \`Assets/RepoCity/ThirdParty/Fastenshtein\`, from
https://github.com/DanHarltey/Fastenshtein at commit 4083e7423c058e28ab1a517729524761807e1e44.

${block(await local('Assets/RepoCity/ThirdParty/Fastenshtein/LICENSE.txt'))}

### SebLague/Field-of-View (MIT)

How the Overwriters see: a 28 m, 90° cone with buildings in the way, drawn on the street while one is suspicious or
chasing. \`Episode 03/FieldOfView.cs\` copied unchanged into \`Assets/RepoCity/ThirdParty/FieldOfView\`, from
https://github.com/SebLague/Field-of-View at commit 43bc951cf78fc7eda9e62d280a153fe905e02e2a.

${block(await local('Assets/RepoCity/ThirdParty/FieldOfView/LICENSE.md'))}

### roy-t/AStar (MIT)

The Overwriters' routes along the real streets. The \`Roy-T.AStar\` library (its \`Collections\`, \`Graphs\`, \`Grids\`,
\`Paths\` and \`Primitives\` folders) copied unchanged into \`Assets/RepoCity/ThirdParty/AStar\`, from
https://github.com/roy-t/AStar at commit 3d57efaa83c8cd217e4973fd4738c57e2f694bd2.

${block(await local('Assets/RepoCity/ThirdParty/AStar/LICENSE.txt'))}

### Spring.cs and MathExtensions.cs, from JLPM22/MotionMatching (MIT)

The hoverboard camera's springs: its heading turns toward the board's through a critically damped spring with a
half-life, and its speed is smoothed the same way. Two files copied unchanged into
\`Assets/RepoCity/ThirdParty/MotionMatchingSpring\`, from https://github.com/JLPM22/MotionMatching
(\`com.jlpm.motionmatching/Runtime/Utils\`) at commit 35fc8ee9a0fd97f12de458ea81eaef7c8219d87a. They follow Daniel
Holden's article "Spring-It-On: The Game Developer's Spring-Roll-Call", https://theorangeduck.com/page/spring-roll-call,
which Spring.cs credits.

${block(await local('Assets/RepoCity/ThirdParty/MotionMatchingSpring/LICENSE.txt'))}

## Sounds

### chr15m/jsfxr (Unlicense)

Renders the game's warning sounds (WAVs in \`Assets/RepoCity/Resources/Sounds\`) from our own synth settings in
\`Tools/sounds/sounds.json\`. The tool itself doesn't ship: \`sfxr.js\`, \`riffwave.js\` and \`sfxr-to-wav\` are copied
unchanged into \`Tools/sounds/jsfxr\`, from https://github.com/chr15m/jsfxr at commit
b7b6aa27d62f8f356db267276bf54b451555c49d.

${block(await local('Tools/sounds/jsfxr/UNLICENSE'))}

## Music

### johnnesky/beepbox (MIT)

Renders the game's music (WAVs in \`Assets/RepoCity/Resources/Music\`) from our own songs in \`Tools/music/songs.mjs\`.
The tool itself doesn't ship: its \`synth/\` folder (\`synth.ts\`, \`SynthConfig.ts\`, \`filtering.ts\`, \`FFT.ts\`,
\`Deque.ts\`, \`index.ts\`) and \`LICENSE.md\` are copied unchanged into \`Tools/music/beepbox\`, from
https://github.com/johnnesky/beepbox at commit 355e510099d230d066d95074c16d748d59fe054c.

${block(await local('Tools/music/beepbox/LICENSE.md'))}

## Opening film

The film on New Game (\`Assets/StreamingAssets/Video/opening_shift_v2.mp4\` and its \`.srt\`) was made for Repo City.
AI disclosure: its footage, stills, voice and effects are AI-generated on Higgsfield, except its last shot (the
arrival in Repo City, which is the game's own picture), its motion-graphics shots (made with ffmpeg) and the Hum,
which are our own.

## Patterns we followed

No code was copied from these; Repo City's own code follows their designs and names them where it does.

- Uncommitted Memory's weight rule: RaulMrSouza/Unity-Crafting-System, \`Inventory.TryAdd\` (MIT),
  https://github.com/RaulMrSouza/Unity-Crafting-System
- The inventory as a model with a change event: SunnyValleyStudio/Unity-Inventory-system-using-SO-and-MVC, \`InventorySO\`
  (MIT), https://github.com/SunnyValleyStudio/Unity-Inventory-system-using-SO-and-MVC
- The save as a JsonUtility object with a ledger of finished ids: UnityTechnologies/open-project-1, \`SaveSystem\`
  (Apache-2.0), https://github.com/UnityTechnologies/open-project-1
- Contracts as data plus an instance that completes exactly once: ashblue/unity-quest-journal, \`QuestInstance\` (MIT),
  https://github.com/ashblue/unity-quest-journal
- Mission 3's merge console, Lights Out's rules and levels: Firnox/LightsOut, its three-part Unity tutorial (Unlicense),
  https://github.com/Firnox/LightsOut
- Mission 5's link console, the rules of Net: Simon Tatham's Portable Puzzle Collection (MIT), mirrored at
  https://github.com/ghewgill/puzzles
- Repo Man decompiling as Integrity falls, the body cut away below a noisy line with a glowing edge (written in our own
  CodeSkin shader): daniel-ilett/dissolve-urp, its dissolve Shader Graph (MIT), https://github.com/daniel-ilett/dissolve-urp
- The map filter's chips written as search qualifiers (\`language:Rust\`, \`city:Berlin, Germany\`), and typing one to
  narrow the suggestions: GitHub's own search syntax, https://docs.github.com/en/search-github/getting-started-with-searching-on-github/understanding-the-search-syntax

## Packages

Installed through Unity's Package Manager at the pinned versions in \`Packages/manifest.json\`. Their code is in the
project and goes into web builds.

### Inspiaaa/UnityHFSM v2.3.0 (MIT)

The run's and the Overwriters' state machines. https://github.com/Inspiaaa/UnityHFSM

${block(await pkg('com.inspiaaa.unityhfsm', 'LICENSE.md'))}

### PeturDarri/GenericEventBus, commit 8246d96 (MIT)

Game events, such as rewards paid exactly once. https://github.com/PeturDarri/GenericEventBus

${block(await pkg('com.peturdarri.generic-event-bus', 'LICENSE'))}

### annulusgames/LitMotion v2.0.2 (MIT)

UI tweens and text effects. https://github.com/annulusgames/LitMotion (the license is at the repository's root; the
package itself is its \`src/LitMotion/Assets/LitMotion\` folder).

${block(await fetched('litmotion'))}

### keijiro/KinoGlitchURP 1.0.0 (Unlicense)

Screen glitch effect, package \`jp.keijiro.kino-glitch.universal\` from the npm registry.
https://github.com/keijiro/KinoGlitchURP

${block(await pkg('jp.keijiro.kino-glitch.universal', 'LICENSE'))}

### keijiro/NoiseShader 3.0.1 (MIT)

Noise functions for the glitch effect, package \`jp.keijiro.noiseshader\` from the npm registry.
https://github.com/keijiro/NoiseShader

${block(await pkg('jp.keijiro.noiseshader', 'LICENSE'))}

### Cinemachine 6.6.0 (Unity Companion License)

The hoverboard camera: following the board, framing Repo Man, the speed mix, the handheld shake (its
\`Handheld_wideangle_mild\` noise profile ships in the build), the landing bump and the blends on and off the board.
A core package of Unity 6.6, from the editor's own copy. https://github.com/Unity-Technologies/com.unity.cinemachine.
The speed mix follows the idea of its \`MixCamerasBasedOnSpeed\` sample, written anew. Its license and notices:

${block(await pkg('com.unity.cinemachine', 'LICENSE.md'))}

${block(await pkg('com.unity.cinemachine', 'license.txt'))}

${block(await pkg('com.unity.cinemachine', 'Third Party Notices.md'))}

### Splines 2.9.1 and Settings Manager 2.1.1 (Unity Companion License)

Cinemachine's dependencies, installed from the copies that ship with the editor.

${block(await pkg('com.unity.splines', 'LICENSE.md'))}

${block(await pkg('com.unity.settings-manager', 'LICENSE.md'))}

## Fonts

### Repo City Han: Noto Sans SC (SIL Open Font License 1.1)

Chinese, Japanese and Korean text. Noto Sans SC from https://github.com/notofonts/noto-cjk, cut down by
\`Tools/bake/cjkfont.mjs\` to the characters the game shows and renamed Repo City Han, as the license asks of modified
versions. In \`Assets/RepoCity/Resources/Fonts\`. The font's copyright notice reads "© 2014-2021 Adobe
(http://www.adobe.com/)." Noto is a trademark of Google Inc.

${block(await local('Assets/RepoCity/Resources/Fonts/RepoCityHan-OFL.txt'))}

### Roboto (SIL Open Font License 1.1)

The compass strip's font, in \`Assets/RepoCity/ThirdParty/HorizontalCompass/UI/Fonts\`.

${block(await local('Assets/RepoCity/ThirdParty/HorizontalCompass/UI/Fonts/OFL.txt'))}

## Characters

### Mesh2Motion human model and animations (CC0 1.0)

Repo Man's and Contribution Man's body and 12 animations, from https://github.com/Mesh2Motion/mesh2motion-app
(\`static/assets/human/\`), dedicated to the public domain under CC0 1.0
(https://creativecommons.org/publicdomain/zero/1.0/). Converted to FBX in \`Assets/RepoCity/Characters\`; the
originals are in \`Tools/characters/mesh2motion\`. No notice is required; we credit it anyway.

## Data

### EvanLi/Github-Ranking (MIT)

The ranking of top repositories the city is built from: https://github.com/EvanLi/Github-Ranking.

${block(await fetched('github-ranking'))}

### github-linguist/linguist (MIT)

Language colors for the districts: https://github.com/github-linguist/linguist.

${block(await fetched('linguist'))}

### GitHub API

Repository names, stars, descriptions, open issues and commit activity come from the GitHub REST and GraphQL APIs
(public data) and are baked into \`Assets/RepoCity/Data/city.json\`.

### OpenStreetMap (Open Database License 1.0)

Map data © OpenStreetMap contributors. The real cities' tiles in \`Assets/StreamingAssets/RealCities\` are derived
from OpenStreetMap and are available under the Open Database License 1.0
(https://opendatacommons.org/licenses/odbl/1-0/). Copyright and attribution: https://www.openstreetmap.org/copyright.
The game shows this credit on screen in every real city.

### OpenMapTiles and OpenFreeMap

The tiles follow the OpenMapTiles schema, © OpenMapTiles (code under BSD 3-Clause, design under CC BY 4.0:
https://github.com/openmaptiles/openmaptiles/blob/master/LICENSE.md). They were downloaded once from OpenFreeMap
(https://openfreemap.org; code at https://github.com/hyperknot/openfreemap, MIT).

### dr5hn/countries-states-cities-database (Open Database License 1.0)

Place names and positions, from https://github.com/dr5hn/countries-states-cities-database. The place fields in
\`Assets/RepoCity/Data/city.json\` (\`place\`, \`cc\`, \`lat\`, \`lon\`, \`spread\`) are derived from it and are available under
the Open Database License 1.0 (https://opendatacommons.org/licenses/odbl/1-0/). Its sources are listed in that
repository's \`.github/licenses/SOURCES.txt\`.

### Natural Earth (public domain)

The world outline in \`Assets/RepoCity/Data/world.json\`: Natural Earth 1:110m coastlines and borders,
https://github.com/nvkelso/natural-earth-vector. Natural Earth data is in the public domain.

## Engine

Unity 6000.6.8f1 and its packages (Universal Render Pipeline, Input System, uGUI and others listed in
\`Packages/manifest.json\`) are used under the Unity Terms of Service and the Unity Companion License
(https://unity.com/legal/licenses/unity-companion-license).

Unity compiles the web runtime with Emscripten (MIT and University of Illinois/NCSA licenses), which puts parts of
Emscripten's runtime libraries into every web build. Their license and notices ship with each web build in
\`licenses/emscripten/\`, copied from the Unity editor's \`PlaybackEngines/WebGLSupport/BuildTools/Emscripten\`.

## In the web build

Every web build (Repo City > Build for the Web) carries this file as \`THIRD_PARTY_NOTICES.txt\`, the credits as
\`CREDITS.txt\` and Emscripten's notices in \`licenses/emscripten/\`, next to \`index.html\`, because the BSD, MIT, ISC and
OFL licenses above ask for their notices to travel with compiled copies too. The game's Credits screen names them.
`];

await writeFile(path.join(root, 'THIRD_PARTY_NOTICES.md'), parts.join('\n'));
console.log('wrote THIRD_PARTY_NOTICES.md');
