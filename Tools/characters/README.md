# Characters

Repo Man and Contribution Man are made of code: the Mesh2Motion human body, drawn in Unity with the
`RepoCity/CodeSkin` shader (glowing hex digits laid over the skin) plus a stream of glyph particles.

## Sources (all from public GitHub repos)

| What | From | License |
| --- | --- | --- |
| Human model (`mesh2motion/model.glb`) | [Mesh2Motion/mesh2motion-app](https://github.com/Mesh2Motion/mesh2motion-app) `static/assets/human/model.glb` | CC0 1.0 |
| 12 animations (`mesh2motion/animations/*.glb`) | the same repo, `static/assets/human/animations/` | CC0 1.0 |
| meshoptimizer decoder (used once, offline; not shipped) | [zeux/meshoptimizer](https://github.com/zeux/meshoptimizer) `js/meshopt_decoder.mjs` | MIT |

## Rebuilding the FBX files

The animation files are compressed with meshoptimizer, which Blender can't read, so they're unpacked first.

```
node decompress_meshopt.mjs <path to meshopt_decoder.mjs> mesh2motion/animations <unpacked dir>
blender -b --factory-startup --python convert_glb_to_fbx.py -- mesh2motion/model.glb <unpacked dir> <fbx dir>
```

Copy `RepoCityHuman.fbx` to `Assets/RepoCity/Characters/` and the `Anim_*.fbx` files to
`Assets/RepoCity/Characters/Animations/`. Unity's import settings come from `CharacterImport.cs`.
