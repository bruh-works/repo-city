using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Lets tools outside Unity run the Repo City menu commands while the editor is open.
    /// Write command names, one per line, to Library/RepoCityCommands/command.txt:
    ///   refresh      re-import changed files (and recompile scripts)
    ///   setup        Repo City > Set Up City Scene
    ///   rebuild      Repo City > Rebuild City
    ///   screenshots  Repo City > Save Screenshots
    /// The editor runs them and writes Library/RepoCityCommands/result.txt. Library/ is not in git.
    /// </summary>
    [InitializeOnLoad]
    static class RepoCityCommands
    {
        static readonly string Dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Library", "RepoCityCommands");
        static readonly string Domain = Guid.NewGuid().ToString("N").Substring(0, 8); // changes on every script reload
        static double nextCheck;

        static RepoCityCommands()
        {
            EditorApplication.update += Poll;
        }

        static void Poll()
        {
            if (EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 1.0;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;

            string file = Path.Combine(Dir, "command.txt");
            if (!File.Exists(file)) return;

            string[] commands;
            try
            {
                commands = File.ReadAllLines(file);
                File.Delete(file);
            }
            catch (IOException)
            {
                return; // still being written; try again next second
            }

            var log = new StringBuilder();
            foreach (var raw in commands)
            {
                string cmd = raw.Trim().ToLowerInvariant();
                if (cmd.Length == 0) continue;
                try
                {
                    switch (cmd)
                    {
                        case "refresh": AssetDatabase.Refresh(); break;
                        case "resolve": UnityEditor.PackageManager.Client.Resolve(); break; // re-read Packages/manifest.json
                        case "packages": Packages(); break;               // packages.txt: every package Unity resolved
                        case "ping": break;
                        case "play":
                        {
                            string city = "Assets/RepoCity/Scenes/City.unity";
                            if (UnityEditor.SceneManagement.EditorSceneManager.GetActiveScene().path != city)
                                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(city);
                            EditorApplication.ExecuteMenuItem("Window/General/Game");
                            EditorApplication.EnterPlaymode();
                            break;
                        }
                        case "setup": RepoCityMenu.SetUpCityScene(); break;
                        case "focusblur": RepoCityMenu.EnsureFocusBlur(); break; // the close-up's blur pass on both URP renderers
                        case "rebuild": RepoCityMenu.RebuildCity(); break;
                        case "screenshots": RepoCityMenu.SaveScreenshots(); break;
                        case "figure": RepoCityMenu.SaveFigureShots(); break;
                        case "figure-debug": RepoCityMenu.DebugFigure(); break;
                        case "interior": RepoCityMenu.SaveInteriorShots(); break;
                        case "smoketest": RepoCitySmokeTest.Run(); break; // results in smoketest.txt; leaves Play mode when done
                        case "camtest": RepoCitySmokeTest.RunCamera(); break; // the board camera's rides only; results in camtest.txt
                        case "camslow": RepoCitySmokeTest.RunCamera(60); break; // Toronto's rides, frames held 0-60 ms longer; camtest.txt
                        case "webgl": RepoCityBuild.BuildWebGL(); break;   // Builds/WebGL; takes several minutes
                        case "where": Where(); break;                     // where.txt: how to walk to the repos with a real city
                        case "floating": RepoCityFloating.Report(); break; // floating.txt: each real city's parts with nothing under them
                        case "glitch-shots": RepoCityMenu.SaveGlitchShots(); break; // Screenshots/glitch-editor-*.png
                        case "hazard-shots": RepoCityMenu.SaveHazardShots(); break; // Screenshots/hazard-*.png, figure-integrity-*.png
                        case "aerial": RepoCityMenu.SaveAerialMap(); break; // Screenshots/aerial-map.png
                        case "rename": RepoCityBuild.Rename(); break; // productName "Repo City", saved
                        case "reimport-music": // Resources/Music again, with MusicImport's settings
                            AssetDatabase.ImportAsset("Assets/RepoCity/Resources/Music", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
                            break;
                        case "reimport-characters":
                            AssetDatabase.ImportAsset("Assets/RepoCity/Characters", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
                            break;
                        default:
                            // parttest <part>: one part of the smoke test on a fresh save (m8, four); results in parttest.txt
                            if (cmd.StartsWith("parttest ")) { RepoCitySmokeTest.RunPart(cmd.Substring(9).Trim()); break; }
                            // trailer [v] [shots]: the trailer's footage to the planning folder (RepoCityTrailer.cs); trailer.txt
                            if (cmd == "trailer" || cmd.StartsWith("trailer ")) { RepoCitySmokeTest.RunTrailer(cmd.Substring(7).Trim()); break; }
                            log.AppendLine($"unknown: {cmd}");
                            continue;
                    }
                    log.AppendLine($"ok: {cmd}");
                }
                catch (Exception e)
                {
                    log.AppendLine($"failed: {cmd}: {e.Message}");
                    Debug.LogException(e);
                }
            }
            File.WriteAllText(Path.Combine(Dir, "result.txt"), $"{DateTime.Now:HH:mm:ss} domain={Domain}\n{log}");
        }

        // Every package Unity has resolved, with its version and where it came from (registry, git or built in).
        static void Packages()
        {
            var sb = new StringBuilder();
            foreach (var p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
                sb.AppendLine($"{p.name}\t{p.version}\t{p.source}\t{p.packageId}");
            File.WriteAllText(Path.Combine(Dir, "packages.txt"), sb.ToString());
        }

        // The repos that have a baked real city, nearest first, as seen from where Repo Man starts a new game
        // (facing 12 o'clock, toward the plaza): distance, clock direction, district and year ring.
        static void Where()
        {
            var city = UnityEngine.Object.FindAnyObjectByType<CityBuilder>();
            if (city == null || city.Doors == null || city.City == null) throw new Exception("no built city in the open scene");
            var index = JsonUtility.FromJson<RealCityIndex>(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "RealCities", "index.json")));
            var start = new Vector3(0f, 0f, -city.settings.plazaRadius * 0.45f);
            var found = new List<(float distance, string line)>();
            foreach (var c in index.cities)
                foreach (var id in c.repoIds)
                {
                    int ri = Array.FindIndex(city.City.repos, r => r.id == id);
                    int di = ri < 0 ? -1 : city.Doors.FindIndex(d => d.repoIndex == ri);
                    int li = ri < 0 ? -1 : city.Layout.lots.FindIndex(l => l.repoIndex == ri);
                    if (di < 0 || li < 0) continue;
                    var to = city.Doors[di].position - start;
                    to.y = 0f;
                    int clock = Mathf.RoundToInt(Mathf.Repeat(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, 360f) / 30f) % 12;
                    var lot = city.Layout.lots[li];
                    found.Add((to.magnitude, $"{id} ({city.City.repos[ri].ShortPlace}, real city {c.name}): {to.magnitude:0} m at {(clock == 0 ? 12 : clock)} o'clock, " +
                                             $"{city.Layout.wedges[lot.wedge].name} district, {city.Layout.rings[lot.ring].year} ring"));
                }
            found.Sort((a, b) => a.distance.CompareTo(b.distance));
            File.WriteAllLines(Path.Combine(Dir, "where.txt"), found.ConvertAll(f => f.line));
        }
    }
}
