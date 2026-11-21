# Unity Horizontal Compass (vendored)

The heading strip across the top of the screen: tick marks, degrees and cardinal points that scroll as the camera
turns, and waypoint markers with their distance. Built with UI Toolkit and the PanelRenderer component (Unity 6.5+).

- Source: https://github.com/CommanderFoo/Unity-Horizontal-Compass
- Commit: 4df8185d9e9a1fa24f5aa6e937412eb0fcbd5b5c
- License: MIT, Copyright (c) 2026 PIXELDEPTH.NET (see LICENSE.txt)
- Font: Roboto Regular, SIL Open Font License 1.1 (see UI/Fonts/OFL.txt)
- Files taken, unchanged, with their .meta files (so the panel settings keep their theme reference):
  `Scripts/Compass_Controller.cs`, `Scripts/Compass_Marker.cs`, `Scripts/Compass_Marker_Data.cs`,
  `UI/Compass.uxml`, `UI/USS/Compass.uss`, `UI/Compass Panel Settings.asset`, `UI/UnityDefaultRuntimeTheme.tss`,
  `UI/Fonts/Roboto-Regular.ttf`. Not taken: the example scene, the demo script and Unity's Starter Assets.

Repo City's own code sits on top of it and doesn't change it: `Scripts/World/RepoCompass.cs` adds the waypoints
(flagged bugs, repos with a real city, real-city towers), the heading readout and hides the strip in menus and
inside buildings; `UI/RepoCityCompass.uss` restyles it in the contribution greens. Repo City > Set Up City Scene
creates the Compass object (PanelRenderer + Compass_Controller + RepoCompass).
