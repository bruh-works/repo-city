using System.Collections.Generic;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Bug and fix states for every building, as the plan sets them out:
    ///   Normal     green windows for active days (the baked data)
    ///   Bug found  one window flares red and flickers, and its floor slides half a window out of line
    ///              (Contribution Man highlights a bug)
    ///   Fixed      the window snaps to bright green, the floor slides back into line, and a green pulse runs
    ///              up to the roof (Repo Man fixes the bug)
    ///   All clear  the rooftop lights green (every bug in the building is fixed)
    /// A building's bugs are its repo's real open "good first issue" issues, up to 3, from the bake.
    /// The facade shader reads one texel per repo from the global _BugTex:
    ///   r = the flagged window's day (0..363), g = 10 + state (0 normal, 1 bug found, 2 fixed),
    ///   b = when the state last changed (shader time), a = 11 when all clear, else 10.
    /// The +10 means a missing texture (Unity binds white or grey) reads as normal.
    /// </summary>
    public class CityBugs
    {
        public const int MaxPerBuilding = 3;
        public enum State { Normal = 0, BugFound = 1, Fixed = 2 }

        static readonly int BugTexId = Shader.PropertyToID("_BugTex");

        readonly CityFile city;
        readonly CityLayout layout;
        readonly Dictionary<int, int> lotOf = new Dictionary<int, int>();
        readonly Texture2D tex;
        readonly Color[] texels;
        readonly int[] fixedCount;
        readonly State[] state;
        readonly GameObject[] beacons;
        Transform beaconRoot;
        Material beaconMaterial;
        bool dirty;

        public int FlaggedCount { get; private set; }
        /// <summary>How many bugs have been flagged since the city was built.</summary>
        public int HighlightCount { get; private set; }

        public CityBugs(CityFile city, CityLayout layout)
        {
            this.city = city;
            this.layout = layout;
            int n = city.repos.Length;
            for (int i = 0; i < layout.lots.Count; i++) lotOf[layout.lots[i].repoIndex] = i;
            tex = new Texture2D(Mathf.Max(n, 1), 1, TextureFormat.RGBAFloat, false, true)
            {
                name = "RepoCity Bugs",
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
            };
            texels = new Color[Mathf.Max(n, 1)];
            for (int i = 0; i < texels.Length; i++) texels[i] = new Color(0f, 10f, 0f, 10f);
            fixedCount = new int[n];
            state = new State[n];
            beacons = new GameObject[n];
            tex.SetPixels(texels);
            tex.Apply(false, false);
            Shader.SetGlobalTexture(BugTexId, tex);
        }

        public int Total(int repo) => Mathf.Clamp(city.repos[repo].gfi, 0, MaxPerBuilding);
        public int Remaining(int repo) => Total(repo) - fixedCount[repo];
        public bool AllClear(int repo) => Total(repo) > 0 && Remaining(repo) == 0;
        public bool IsFlagged(int repo) => state[repo] == State.BugFound;
        public State StateOf(int repo) => state[repo];
        public bool HasBeacon(int repo) => beacons[repo] != null;

        /// <summary>A bug's real issue, "#1234 Fix the typo in the README", or a stand-in for older data.</summary>
        public string Label(int repo, int bug)
        {
            var issues = city.repos[repo].issues;
            return issues != null && bug < issues.Length && !string.IsNullOrEmpty(issues[bug]) ? issues[bug] : "a good first issue";
        }

        /// <summary>The building's next open bug (the one Contribution Man flags, and Repo Man fixes next).</summary>
        public string NextLabel(int repo) => Label(repo, fixedCount[repo]);

        /// <summary>The bugs still open in a building, in the order Repo Man fixes them.</summary>
        public List<string> OpenBugs(int repo)
        {
            var list = new List<string>();
            for (int b = fixedCount[repo]; b < Total(repo); b++) list.Add(Label(repo, b));
            return list;
        }

        /// <summary>Contribution Man flags the building's next open bug. False if it has none, or one is already flagged.</summary>
        public bool Highlight(int repo)
        {
            if (Remaining(repo) <= 0 || state[repo] == State.BugFound) return false;
            SetState(repo, State.BugFound, WindowDay(repo, fixedCount[repo]));
            HighlightCount++;
            return true;
        }

        /// <summary>Repo Man fixes the building's next open bug. Returns its label, or null if nothing was open.</summary>
        public string Fix(int repo)
        {
            if (Remaining(repo) <= 0) return null;
            int bug = fixedCount[repo]++;
            float day = state[repo] == State.BugFound ? texels[repo].r : WindowDay(repo, bug);
            SetState(repo, State.Fixed, day);
            if (Remaining(repo) == 0) texels[repo].a = 11f;
            return Label(repo, bug);
        }

        /// <summary>Restarts a building's last change so its animation plays now (Repo Man is back outside).</summary>
        public void Replay(int repo)
        {
            texels[repo].b = Time.timeSinceLevelLoad;
            dirty = true;
        }

        /// <summary>Red beacons above flagged buildings, under <paramref name="parent"/> (hidden with the city).</summary>
        public void ShowBeacons(Transform parent, Material material)
        {
            beaconRoot = parent;
            beaconMaterial = material;
        }

        /// <summary>Where a building's flagged window is, in the world (for cameras and tests).</summary>
        public Vector3 WindowPosition(int repo)
        {
            if (!lotOf.TryGetValue(repo, out int li)) return Vector3.zero;
            var lot = layout.lots[li];
            int day = Mathf.RoundToInt(texels[repo].r);
            float u = (day / 7 + 0.5f) / 13f, v = (day % 7 + 0.5f) / 7f, f = lot.footprint * 0.5f;
            return lot.position + Quaternion.Euler(0f, lot.yawDegrees, 0f) * new Vector3(f - u * 2f * f, v * lot.height, f);
        }

        /// <summary>Uploads changes to the GPU; call once a frame.</summary>
        public void Flush()
        {
            if (!dirty) return;
            tex.SetPixels(texels);
            tex.Apply(false, false);
            dirty = false;
        }

        void SetState(int repo, State s, float day)
        {
            if (state[repo] == State.BugFound) FlaggedCount--;
            if (s == State.BugFound) FlaggedCount++;
            state[repo] = s;
            texels[repo].r = day;
            texels[repo].g = 10f + (float)s;
            texels[repo].b = Time.timeSinceLevelLoad;
            dirty = true;
            UpdateBeacon(repo);
        }

        // A window on the door's wall (face 0, facing the city center), away from the corners, on a middle floor.
        // Picked from the repo's name, so a bug is always in the same window.
        int WindowDay(int repo, int bug)
        {
            uint h = 2166136261u ^ (uint)(bug * 7919);
            foreach (char c in city.repos[repo].id) { h ^= c; h *= 16777619u; }
            int column = 2 + (int)(h % 9u);       // weeks 2..10 of the wall's 13
            int row = 2 + (int)((h / 9u) % 3u);   // floors 2..4 of 7
            return column * 7 + row;
        }

        void UpdateBeacon(int repo)
        {
            if (beaconRoot == null) return;
            bool want = state[repo] == State.BugFound;
            if (want && beacons[repo] == null && lotOf.TryGetValue(repo, out int li))
            {
                var lot = layout.lots[li];
                beacons[repo] = BugBeacon.Create(beaconRoot, lot.position + Vector3.up * lot.height, beaconMaterial, city.repos[repo].id);
            }
            else if (!want && beacons[repo] != null)
            {
                Object.Destroy(beacons[repo]);
                beacons[repo] = null;
            }
        }
    }
}
