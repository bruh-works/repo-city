# Stylised energy shield

The corruption hazards' domes: a Shader Graph with scan lines, an edge glow, and a glow where the dome cuts into the
street and the buildings around it.

- Source: [daniel-ilett/shaders-stylised-shield](https://github.com/daniel-ilett/shaders-stylised-shield), commit
  `1c12f30c44f579fa14fa6ffb84900309339f09b6`
- Files, unchanged: `Assets/Shaders/EnergyShield.shadergraph` and `Assets/Textures/HologramStripes.png`, with their
  `.meta` files so the graph finds its texture
- Left out: the 2.1 MB hexagon texture (the hexagon glow is switched off), the sample scripts (one needs VFX Graph, one
  uses the old input system) and the demo scenes
- License: MIT, in `LICENSE.txt`

Set Up City Scene makes `Resources/HazardShield.mat` from the graph, in red; `Scripts/Run/Corruption.cs` uses it.
