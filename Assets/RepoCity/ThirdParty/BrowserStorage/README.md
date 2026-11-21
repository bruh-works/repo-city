# BrowserStorage

Saves Repo City's banked progress in the browser's localStorage under our own key, so it survives a page reload
and every new itch.io upload. Outside the web build it falls back to Unity's PlayerPrefs.

- Source: [Ambiguous-Interactive/unity-helpers](https://github.com/Ambiguous-Interactive/unity-helpers) (formerly
  wallstop/unity-helpers), commit `997e12549f255d6829a043c7faa287c00c5fdfe3` (Nov 21, 2026)
- Files, unchanged: `Runtime/Core/Helper/BrowserStorage.cs` and `Runtime/Plugins/WebGL/BrowserStorage.jslib`
- License: MIT, in `LICENSE.txt` next to them

Repo City uses it from `Scripts/Run/ProgressionStore.cs`.
