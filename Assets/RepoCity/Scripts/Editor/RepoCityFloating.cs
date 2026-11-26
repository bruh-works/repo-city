using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The watcher's "floating" command (the Nov 26 playtest: two towers in Hangzhou ended in the air): every baked city's
    /// tiles read as the game reads them, its parts off the ground with nothing under them counted, filled in as the game
    /// fills them (RealSupport.Ground, here without the towers' doors), and what's still up listed, biggest first, in
    /// Library/RepoCityCommands/floating.txt.
    /// </summary>
    static class RepoCityFloating
    {
        public static void Report()
        {
            string root = Path.Combine(Application.streamingAssetsPath, "RealCities");
            var index = JsonUtility.FromJson<RealCityIndex>(File.ReadAllText(Path.Combine(root, "index.json")));
            var sb = new StringBuilder();
            foreach (var c in index.cities)
            {
                var m = JsonUtility.FromJson<RealCityManifest>(File.ReadAllText(Path.Combine(root, c.slug, "manifest.json")));
                var proj = new RealProjection(m.lat, m.lon, m.zoom);
                var buildings = new List<RealBuilding>();
                RealCityBuilder.Outlines.Clear();
                var roads = new List<RealLine>();
                var areas = new List<RealArea>();
                var names = new List<RealStreetName>();
                for (int t = 0; t < m.tileX.Length; t++)
                {
                    var data = File.ReadAllBytes(Path.Combine(root, c.slug, $"{m.zoom}_{m.tileX[t]}_{m.tileY[t]}.pbf"));
                    RealCityBuilder.Read(data, t, m.tileX[t], m.tileY[t], proj, buildings, roads, areas, names);
                }
                var outlines = new List<RealBuilding>(RealCityBuilder.Outlines);
                var before = RealSupport.Find(buildings, outlines).FindAll(RealSupport.IsFloating);
                var was = new Dictionary<RealBuilding, float>();
                foreach (var b in buildings) was[b] = b.bottom;
                var report = RealSupport.Ground(buildings, outlines, roads, null);
                var after = RealSupport.Find(buildings, outlines).FindAll(RealSupport.IsFloating);
                sb.AppendLine($"== {c.name}: {buildings.Count} parts; floating before {before.Count}, after {after.Count}. {report}");
                var grounded = new List<RealBuilding>(report.grounded);
                grounded.Sort((a, b) => Size(b).CompareTo(Size(a)));
                for (int i = 0; i < grounded.Count; i++)
                {
                    var b = grounded[i];
                    report.kept.TryGetValue(b, out var why);
                    if (i < 12 || why == "its outline's") sb.AppendLine($"  down ({why}): ({b.center.x:0},{b.center.y:0}) {was[b]:0.#}-{b.top:0.#} m now from {b.bottom:0.#}, {b.area:0} m2, {b.rings[0].Length} corners");
                }
                foreach (var o in report.bases)
                    sb.AppendLine($"  base: ({o.center.x:0},{o.center.y:0}) {o.bottom:0.#}-{o.top:0.#} m, {o.area:0} m2 outline drawn again as the base");
                if (c.slug == "hangzhou")
                    foreach (var at in new[] { new Vector2(36f, -533f), new Vector2(83f, -483f) })
                        foreach (var b in buildings)
                            if ((b.center - at).magnitude < 40f && b.top > 15f)
                                sb.AppendLine($"  near ({at.x:0},{at.y:0}): ({b.center.x:0},{b.center.y:0}) {b.bottom:0.#}-{b.top:0.#} m{(was.ContainsKey(b) && was[b] != b.bottom ? $" (was from {was[b]:0.#})" : "")}, {b.area:0} m2, {b.rings[0].Length} corners{(report.bases.Contains(b) ? ", a base drawn from its outline" : "")}");
                after.Sort((a, b) => Size(b.b).CompareTo(Size(a.b)));
                for (int i = 0; i < after.Count && i < 16; i++)
                {
                    var f = after[i];
                    var b = f.b;
                    report.kept.TryGetValue(b, out var why);
                    sb.AppendLine($"  still up ({why ?? "?"}): ({b.center.x:0},{b.center.y:0}) {b.bottom:0.#}-{b.top:0.#} m, {b.area:0} m2, " +
                                  $"{b.rings[0].Length} corners; bare {f.unsupported:P0}, gap {f.gap:0.#} m, under {f.under:0.#}" +
                                  (f.outline != null ? $"; outline {f.outline.bottom:0.#}-{f.outline.top:0.#} m, {f.outline.area:0} m2" : "; no outline"));
                }
            }
            RealCityBuilder.Outlines.Clear();
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", "RepoCityCommands", "floating.txt"), sb.ToString());
        }

        // How much a part shows: its height times its width.
        static float Size(RealBuilding b) => (b.top - b.bottom) * Mathf.Sqrt(b.area);
    }
}
