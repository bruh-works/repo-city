using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>The kinds of uplink (extraction point): the plain one, mission 4's two with conditions, and mission 5's key one.</summary>
    public enum ExitKind { Uplink, Far, LastChance, Key }

    // The run's way out, and what mission 4 adds: uplinks with conditions (a far one that closes in Critical overwrite, a
    // last-chance one that opens only in the Final window with a 30 s push), report pages to recover from towers before
    // any uplink opens, and losing signal stage by stage (the compass jitters, then the map goes dark and the waypoint
    // off, then the compass goes and only the nearest uplink's edge marker flickers).
    public partial class RunDirector
    {
        /// <summary>A last-chance uplink's push (the plan: it opens only in the Final window, and it's a long push).</summary>
        public const float LastChanceHold = 30f;
        const float FarDistance = 420f, FarMin = 300f, LastDistance = 170f, LastMin = 100f, KeyDistance = 150f, KeyMin = 90f;
        static readonly Color FarColor = new Color(0.35f, 0.85f, 1f), LastColor = new Color(1f, 0.5f, 0.28f), KeyColor = new Color(0.78f, 0.5f, 1f);
        static readonly Color PageColor = new Color(0.78f, 0.9f, 1f);

        public sealed class Exit
        {
            public ExitKind kind;
            public Vector3 at;
            public bool open;
            /// <summary>Its push, before the hold upgrade.</summary>
            public float hold;
            public GameObject marker;
            public string Name => kind == ExitKind.Far ? "Far uplink" : kind == ExitKind.LastChance ? "Last-chance uplink" : kind == ExitKind.Key ? "Key uplink" : "Uplink";
            public Color Color => kind == ExitKind.Far ? FarColor : kind == ExitKind.LastChance ? LastColor : kind == ExitKind.Key ? KeyColor : Gold;
        }

        readonly List<Exit> exits = new List<Exit>();
        /// <summary>This run's uplinks, once the exit has opened (one, or mission 4's two).</summary>
        public IReadOnlyList<Exit> Exits => exits;

        /// <summary>
        /// The run's places for the minimap, as (where, color, a ring?): the contract's red beacon, open uplinks (rings),
        /// report pages still out, the shard, and live masts. Never the Overwriters: the full map doesn't mark them.
        /// </summary>
        public void MapMarks(List<(Vector3, Color, bool)> into)
        {
            foreach (var b in beacons.Values) if (b != null) into.Add((b.transform.position, RepoCompass.BugColor, false));
            foreach (var e in exits) if (e.open) into.Add((e.at, e.Color, true));
            foreach (var p in pages) if (!p.taken) into.Add((p.at, PageColor, false));
            if (shardMarker != null) into.Add((shardAt, KeyColor, false));
            foreach (var m in masts) if (!m.silenced) into.Add((m.at, MastRed, false));
            if (freeMarker != null) into.Add((freeAt, Gold, true)); // (free roam's uplink home)
        }
        /// <summary>Repo Man is standing in an uplink's ring.</summary>
        public bool InRing { get; private set; }
        Exit pushing;

        // inside: it waits inside the tower (mission 8's page 14) and going in finds it; else it lies by the door.
        sealed class Page { public int n; public Vector3 at; public int repoIndex; public GameObject marker; public bool taken, inside; }
        readonly List<Page> pages = new List<Page>();
        /// <summary>Report pages out on this run's towers, and how many are still there.</summary>
        public int PagesPlaced => pages.Count;
        public int PagesLeft { get { int n = 0; foreach (var p in pages) if (!p.taken) n++; return n; } }

        GameObject shardMarker;
        Vector3 shardAt;
        /// <summary>Where a mission's Core Shard waits (for tests), while it's still there.</summary>
        public bool ShardSpot(out Vector3 at) { at = shardAt; return shardMarker != null; }

        /// <summary>Losing signal: 0 none, then the stage (1 compass jitters, 2 map dark and waypoint off, 3 compass off).</summary>
        public int SignalLevel { get; private set; }
        public EdgeMarkers Edges => edges;
        EdgeMarkers edges;
        readonly List<EdgeMarkers.Target> edgeTargets = new List<EdgeMarkers.Target>();

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;

        // ---------- uplinks ----------

        void PlaceExits(Vector3 from)
        {
            RemoveExits();
            ExitPlacement = "";
            var doors = game.Real.Doors;
            if (doors.Count == 0) return;
            var m = Session.Mission;
            if (m != null && m.ExitsWithConditions)
            {
                AddExit(ExitKind.Far, ExitSpot(from, FarDistance, FarMin, null), RunSession.HoldSeconds);
                AddExit(ExitKind.LastChance, ExitSpot(from, LastDistance, LastMin, exits[0].at), LastChanceHold);
            }
            else if (m != null && m.exits == "key")
            {
                AddExit(ExitKind.Key, ExitSpot(from, KeyDistance, KeyMin, null), RunSession.HoldSeconds);
                AddExit(ExitKind.Far, ExitSpot(from, FarDistance, FarMin, exits[0].at), RunSession.HoldSeconds);
            }
            else AddExit(ExitKind.Uplink, ExitSpot(from, PreferredDistance, MinDistance, null), RunSession.HoldSeconds);
            ExtractionPoint = exits[0].at;
            foreach (var e in exits)
            {
                Field.KeepClear(e.at, Radius + 4f); // no dome ever covers the way out (until a push draws one)
                Squad.AddAnchor(e.at);
            }
            PointWaypoint();
        }

        /// <summary>For tests: how this run's uplinks were placed (street spots and how far along the streets, or door fronts).</summary>
        public string ExitPlacement { get; private set; } = "";

        // An uplink's spot (the gameplay plan, section 3, item 3: exits from the road graph, with ground, clearance and roof
        // checks): a street crossing about "preferred" meters from "from" along the streets, never under "min", so the way
        // there is a way along streets, never a dead end, a courtyard or an alley behind the blocks (mission 1's playtest:
        // a tower's door front could be all three). It's open ground with room for the ring and open sky above, inside the
        // map, away from "avoid" and the pages. Only with no streets at all, a tower's door front as before.
        Vector3 ExitSpot(Vector3 from, float preferred, float min, Vector3? avoid)
        {
            var graph = RouteGraph();
            if (graph != null)
            {
                var spots = graph.Reach(from, preferred * 2.5f + 200f);
                spots.Sort((a, b) => SpotScore(a, preferred).CompareTo(SpotScore(b, preferred)));
                foreach (var s in spots)
                {
                    if (s.ways < 2 || s.meters < min) continue;
                    var p = s.at;
                    if (avoid.HasValue && Flat(p - avoid.Value) < 140f) continue;
                    bool byPage = false;
                    foreach (var pg in pages) if (Flat(p - pg.at) < 30f) byPage = true;
                    if (byPage || !ExitGround(ref p)) continue;
                    ExitPlacement += (ExitPlacement.Length > 0 ? ", " : "") + $"a street {(s.ways >= 3 ? "crossing" : "spot")} {s.meters:0} m along the streets";
                    return p;
                }
            }
            var door = game.Real.Doors[DoorAt(from, preferred, min, avoid)];
            ExitPlacement += (ExitPlacement.Length > 0 ? ", " : "") + "a door front (no street spot fit)";
            return door.position + door.outward * 5f;
        }

        // Nearest the wanted distance along the streets; a crossing (three or more streets meet) before a street running on.
        static float SpotScore((Vector3 at, float meters, int ways) s, float preferred) =>
            Mathf.Abs(s.meters - preferred) + (s.ways >= 3 ? 0f : 80f);

        // Room for the ring: street-level ground with no building inside the ring at body height, open sky above it (no
        // roof or overpass), and inside the map with a margin.
        bool ExitGround(ref Vector3 p)
        {
            if (!CorruptionField.OpenGround(ref p)) return false;
            const int buildings = 1 << 0;
            float room = Radius + 0.8f;
            if (Physics.CheckBox(p + Vector3.up * 1.8f, new Vector3(room, 0.7f, room), Quaternion.identity, buildings, QueryTriggerInteraction.Ignore)) return false;
            if (Physics.Raycast(p + Vector3.up * 3f, Vector3.up, 80f, buildings, QueryTriggerInteraction.Ignore)) return false;
            var area = game.Real.Area;
            return p.x > area.xMin + 50f && p.x < area.xMax - 50f && p.z > area.yMin + 50f && p.z < area.yMax - 50f;
        }

        readonly Dictionary<int, bool> doorReach = new Dictionary<int, bool>();
        string doorReachCity = "";

        /// <summary>
        /// A tower door he can walk away from (and to): its front is open to the city (Walkability.ToStreet: a road
        /// within 150 m, and a walk of standing room 100 m away), not a closed courtyard or a gap. Worked out once per
        /// door per city.
        /// </summary>
        public bool DoorReachable(CityDoors.Door door)
        {
            string city = game.Real.Manifest != null ? game.Real.Manifest.slug : "";
            if (city != doorReachCity) { doorReach.Clear(); doorReachCity = city; }
            if (doorReach.TryGetValue(door.repoIndex, out bool ok)) return ok;
            Physics.SyncTransforms(); // a city just built: its colliders where the checks can see them
            ok = Walkability.ToStreet(game.Real.Roads, RealCity.Origin, door.position + door.outward * 1.6f);
            doorReach[door.repoIndex] = ok;
            return ok;
        }

        /// <summary>This door if he can walk away from it, else the nearest one he can, so nobody comes out trapped; and one
        /// opening straight onto clear ground, not inside another building's outline, where there's one (the Nov 26 evening
        /// playtest's arrivals inside buildings he couldn't see).</summary>
        public CityDoors.Door Accessible(CityDoors.Door door)
        {
            var real = game.Real;
            if (DoorReachable(door) && real.OpensClear(door)) return door;
            var doors = real.Doors;
            var order = new List<int>();
            for (int i = 0; i < doors.Count; i++) order.Add(i);
            order.Sort((a, b) => Flat(doors[a].position - door.position).CompareTo(Flat(doors[b].position - door.position)));
            foreach (int i in order) if (DoorReachable(doors[i]) && real.OpensClear(doors[i])) return doors[i];
            if (DoorReachable(door)) return door;
            foreach (int i in order) if (DoorReachable(doors[i])) return doors[i];
            return door;
        }

        StreetGraph runGraph;
        Vector3 runCenter;

        /// <summary>The streets around this run: the Overwriters' graph, or the run's own when there are none (the drill).</summary>
        public StreetGraph Streets => RouteGraph();

        StreetGraph RouteGraph()
        {
            if (Squad.Graph != null) return Squad.Graph;
            if (runGraph == null && game.InRealCity && game.Real.Roads != null && game.Real.Roads.Count > 0)
                runGraph = new StreetGraph(game.Real.Roads, RealCity.Origin, runCenter, OverwriterSquad.GraphRadius);
            return runGraph;
        }

        // A tower's front door about "preferred" meters away (never under "min"), and not next to "avoid": validated open
        // ground at street level (the bake keeps 8 m clear in front of it). Never inside a building.
        int DoorAt(Vector3 from, float preferred, float min, Vector3? avoid)
        {
            var doors = game.Real.Doors;
            var order = new List<(int i, float score)>();
            for (int i = 0; i < doors.Count; i++)
            {
                float dist = Flat(doors[i].position - from);
                float score = Mathf.Abs(dist - preferred) + (dist < min ? 1000f : 0f);
                if (avoid.HasValue && Flat(doors[i].position - avoid.Value) < 140f) score += 2000f;
                foreach (var p in pages) if (Flat(doors[i].position - p.at) < 20f) score += 500f; // not a page's own tower
                order.Add((i, score));
            }
            order.Sort((a, b) => a.score.CompareTo(b.score));
            foreach (var (i, _) in order) if (DoorReachable(doors[i])) return i;
            return order.Count > 0 ? order[0].i : 0;
        }

        Exit AddExit(ExitKind kind, Vector3 at, float hold)
        {
            var e = new Exit { kind = kind, at = at, hold = hold };
            e.open = ShouldBeOpen(e);
            exits.Add(e);
            BuildExitMarker(e);
            return e;
        }

        bool ShouldBeOpen(Exit e) => e.kind == ExitKind.Far ? Session.Stage < 2 : e.kind != ExitKind.LastChance || Session.Stage >= 3;

        // A ring on the ground with a beam above it, in the glow material the bug beacons use: gold for the plain uplink,
        // blue for the far one, orange for the last chance. A closed one is a dim, broken ring with no beam; the ones with
        // conditions carry their name.
        void BuildExitMarker(Exit e)
        {
            if (e.marker != null) Destroy(e.marker);
            var kit = new MeshKit();
            var glow = e.Color.linear * (e.open ? 3f : 0.7f);
            const int segments = 28;
            for (int i = 0; i < segments; i++)
            {
                if (!e.open && i % 2 == 1) continue;
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
                kit.Box(p + Vector3.up * 0.06f, new Vector3(Radius * 2f * Mathf.PI / segments * 0.8f, 0.12f, 0.22f),
                        Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            // The beam starts above head height, so it marks the spot from afar without hiding Repo Man in the ring.
            if (e.open) kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.3f, 120f, 0.3f), glow);
            else kit.Box(new Vector3(0f, 4.5f, 0f), new Vector3(0.2f, 3f, 0.2f), glow);
            e.marker = kit.Spawn(e.kind == ExitKind.Uplink ? "Extraction point" : e.Name, null, game.glowMaterial);
            e.marker.transform.position = e.at;
            if (e.kind != ExitKind.Uplink)
            {
                string state = e.kind == ExitKind.Key ? "\n(needs a Dependency Key)" : e.open ? "" : e.kind == ExitKind.Far ? "\n(closed)" : "\n(opens in the Final window)";
                var label = InteriorBuilder.Label(e.marker.transform, e.Name.ToUpperInvariant() + state, new Vector3(0f, 8f, 0f), Quaternion.identity, 1.1f,
                                                  Color.Lerp(e.Color, Color.white, 0.35f), TextAnchor.MiddleCenter);
                label.gameObject.AddComponent<FaceCamera>();
            }
        }

        void RemoveExits()
        {
            foreach (var e in exits) if (e.marker != null) Destroy(e.marker);
            exits.Clear();
            pushing = null;
            InRing = false;
            var wp = game != null ? game.ActiveWaypoint : null;
            if (wp != null && (wp.label == "Extraction point" || wp.label.Contains("uplink"))) game.ClearWaypoint();
        }

        /// <summary>The uplinks' conditions against the stage. The lines for the ones that just changed (for the stage's toast).</summary>
        List<string> UpdateExitStates()
        {
            var said = new List<string>();
            foreach (var e in exits)
            {
                bool open = ShouldBeOpen(e);
                if (open == e.open) continue;
                e.open = open;
                BuildExitMarker(e);
                GameSounds.Play("uplink");
                if (!open && pushing == e && Session.State == RunState.Extracting) Session.ExtractCancel();
                said.Add(e.kind == ExitKind.Far ? "exit.far.closed" : "exit.last.open");
            }
            if (said.Count > 0) PointWaypoint();
            return said;
        }

        // The waypoint: the nearest open uplink; with none open, the last-chance one (it will open).
        void PointWaypoint()
        {
            if (exits.Count == 0) return;
            Exit best = null;
            float bestDist = float.MaxValue;
            var from = game.OutdoorPosition;
            foreach (var e in exits)
            {
                if (!e.open) continue;
                float d = Flat(e.at - from);
                if (d < bestDist) { bestDist = d; best = e; }
            }
            best ??= exits.Find(e => e.kind == ExitKind.LastChance) ?? exits[0];
            // With a Dependency Key carried, the key uplink is the one to head for (it's the near one).
            var key = exits.Find(e => e.kind == ExitKind.Key);
            if (key != null && Session.Memory.CountOf(ItemKind.DependencyKey) > 0) best = key;
            string label = best.kind == ExitKind.Uplink ? "Extraction point" : best.open ? best.Name : $"{best.Name} (opens in the Final window)";
            game.SetWaypoint(best.at, label, -1, sticky: true); // stays when he reaches it
        }

        Exit NearestOpenExit(Vector3 from, out float dist)
        {
            Exit best = null;
            dist = float.MaxValue;
            foreach (var e in exits)
            {
                if (!e.open) continue;
                float d = Flat(e.at - from);
                if (d < dist) { dist = d; best = e; }
            }
            return best;
        }

        bool Inside(Exit e)
        {
            var to = game.Player.transform.position - e.at;
            return !game.Inside && Mathf.Abs(to.y) < 4f && new Vector2(to.x, to.z).sqrMagnitude <= Radius * Radius;
        }

        // ---------- the push: hold SHIFT (the user's Nov 26 amendments) ----------

        /// <summary>
        /// The SHIFT bar, under the clock: up while he's in a ring he can push from, and through the push. How full it is
        /// (0..1), whether it's full, and the push's seconds left (-1 before the push starts).
        /// </summary>
        public bool ShiftBarShown { get; private set; }
        public float ShiftBarFill { get; private set; }
        public bool ShiftBarFull { get; private set; }
        public int ShiftBarSeconds { get; private set; } = -1;
        /// <summary>Shift (or RT) is down for the push this frame (TestHold counts).</summary>
        public bool ShiftDown { get; private set; }

        /// <summary>Either Shift key or the right trigger: the push's key.</summary>
        static bool ShiftKeyHeld()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            return (kb != null && kb.shiftKey.isPressed) || (pad != null && pad.rightTrigger.isPressed);
        }

        // This push: the bar's full line said, when Shift was let go before it filled, and whether that line was said.
        bool saidFull, saidLetGo;
        float letGoAt = -1f;

        void UpdateExtraction()
        {
            Prompt = null;
            InRing = false;
            ShiftBarShown = ShiftBarFull = false;
            ShiftBarFill = 0f;
            ShiftBarSeconds = -1;
            ShiftDown = false;
            if (game.Player != null) game.Player.ShiftTaken = false;
            if (!Session.ClockRunning || !Session.ExtractionOpen || exits.Count == 0) return;
            // The open rings pulse, and the one being pushed spins up.
            foreach (var e in exits)
            {
                if (e.marker == null) continue;
                float pulse = !e.open ? 1f : 1f + 0.06f * Mathf.Sin(Time.time * (Session.State == RunState.Extracting && pushing == e ? 9f : 3f));
                e.marker.transform.localScale = new Vector3(pulse, 1f, pulse);
            }
            Exit here = null;
            foreach (var e in exits) if (Inside(e)) { here = e; break; }
            InRing = here != null;
            bool mapOpen = game.Map != null && game.Map.IsOpen; // Shift typed in the map's search box isn't a hold
            bool held = TestHold || (!mapOpen && ShiftKeyHeld());
            bool hasKey = Session.Memory.CountOf(ItemKind.DependencyKey) > 0;
            // In a ring he can push from, Shift and RT are the push's: no sprint, no boost.
            bool pushable = here != null && here.open && (here.kind != ExitKind.Key || hasKey || Session.State == RunState.Extracting);
            if (pushable && game.Player != null) game.Player.ShiftTaken = true;
            ShiftDown = held && pushable;

            if (Session.State == RunState.Active)
            {
                if (here == null || OfferOpen) return;
                if (here.kind == ExitKind.Key && !hasKey)
                {
                    Prompt = StoryLines.Get("exit.key.locked");
                    return;
                }
                if (!here.open)
                {
                    float toFinal = Session.Length * (16f / 18f) - Session.Elapsed;
                    Prompt = here.kind == ExitKind.Far ? "This uplink is closed: the overwrite took it."
                                                       : $"The last-chance uplink opens in the Final window, in {Clock(toFinal)}.";
                    return;
                }
                float seconds = Session.HoldFor(here.hold);
                ShiftBarShown = true; // empty, waiting for Shift
                Prompt = Time.time < pushLockUntil ? "Push rejected. Start again in a moment." : $"Hold {Buttons.Shift}  Extract: {seconds:0} seconds in the ring";
                if (held && Time.time >= pushLockUntil && !game.Busy && !game.Paused && !game.Player.Frozen)
                {
                    pushing = here;
                    Session.ExtractStart(here.hold, here.kind == ExitKind.Key);
                    var mission = Session.Mission;
                    string push = mission != null && StoryLines.Has($"{mission.id}.push") ? $"{mission.id}.push" : "push.start";
                    if (Session.State == RunState.Extracting)
                    {
                        saidFull = saidLetGo = false;
                        letGoAt = -1f;
                        if (game.Player.Riding) game.Player.SetRiding(false); // he steps off the board to push
                    }
                    if (Session.State == RunState.Extracting && here.kind == ExitKind.Key) SayLine("exit.key.used", "Key's spent. The uplink's open.", 3f);
                    // The push is loud: every Overwriter in the Echo heads for the ring.
                    if (Session.State == RunState.Extracting && Squad.Agents.Count > 0)
                    {
                        Squad.Alert(here.at);
                        GameSounds.Play("push");
                        if (here.kind != ExitKind.Key) Say(push, 3f, 6f, () => Session.State == RunState.Extracting);
                    }
                    // He's pushing: "stand in the ring" has had its moment (after the push's own lines, which take its place).
                    game.Comm?.CutIf("ctx.extract");
                }
            }
            if (Session.State == RunState.Extracting)
            {
                // Stepping out of the ring (or the uplink closing) stops the push: the bar and the countdown start again.
                if (pushing == null || here != pushing || !pushing.open) { Session.ExtractCancel(); return; }
                var s = Session;
                bool charging = held && !game.Busy && !game.Paused && !game.Player.Frozen;
                bool wasCharged = s.Charged;
                s.Charging(charging);
                int left = Mathf.Max(0, Mathf.CeilToInt(s.HoldTarget - s.Hold - 0.0001f));
                ShiftBarShown = true;
                ShiftBarFill = s.ChargeTarget > 0f ? Mathf.Clamp01(s.Charge / s.ChargeTarget) : 1f;
                ShiftBarFull = s.Charged;
                ShiftBarSeconds = left;
                if (s.Charged)
                {
                    Prompt = $"Extracting... {left} s   Shifted. Stay in the ring";
                    if (!wasCharged && !saidFull)
                    {
                        saidFull = true;
                        game.Music?.Sting($"full.{game.Real.Manifest?.slug}"); // (a rise to this city's SHIFT note)
                        game.Comm?.CutIf("push.letgo");
                        Say("push.full", 3f, 0f, () => Session.State == RunState.Extracting);
                    }
                }
                else
                {
                    Prompt = left == 0 ? $"Extracting... 0 s   Hold {Buttons.Shift} till the bar's full to finish the push"
                           : charging ? $"Extracting... {left} s   Keep holding {Buttons.Shift} till the bar's full"
                           : $"Extracting... {left} s   Hold {Buttons.Shift}: the bar isn't full yet";
                    // Let go early: once a push, a moment after, he says to keep holding.
                    if (charging) letGoAt = -1f;
                    else if (letGoAt < 0f) letGoAt = Time.time;
                    if (!charging && !saidLetGo && Time.time - letGoAt >= 0.6f)
                    {
                        saidLetGo = true;
                        Say("push.letgo", 2.5f, 0f, () => Session.State == RunState.Extracting && !Session.Charged && !ShiftDown);
                    }
                }
            }
        }

        // ---------- report pages (mission 4) ----------

        // The pages go on towers about 200, 300 and 400 m from where he came out, at least 140 m apart, each under a pale
        // beam in front of its door.
        void PlacePages(int count, Vector3 from)
        {
            ClearPages();
            var m = Session.Mission;
            if (m != null && m.TowerPage) { PlaceTowerPage(m); return; }
            var doors = game.Real.Doors;
            var picked = new List<int>();
            for (int k = 0; k < count; k++)
            {
                float want = 200f + 100f * k;
                var order = new List<(int i, float score)>();
                for (int i = 0; i < doors.Count; i++)
                {
                    if (picked.Contains(i)) continue;
                    float dist = Flat(doors[i].position - from);
                    if (dist < 120f) continue;
                    float score = Mathf.Abs(dist - want);
                    foreach (int j in picked) if (Flat(doors[i].position - doors[j].position) < 140f) score += 1000f;
                    order.Add((i, score));
                }
                order.Sort((a, b) => a.score.CompareTo(b.score));
                // The best-placed tower whose door front he can walk to from the streets (never a closed courtyard).
                int best = -1;
                foreach (var (i, _) in order) if (DoorReachable(doors[i])) { best = i; break; }
                if (best < 0 && order.Count > 0) best = order[0].i;
                if (best < 0) break;
                picked.Add(best);
                var door = doors[best];
                var at = door.position + door.outward * 4.5f;
                pages.Add(new Page { n = k + 1, at = at, repoIndex = door.repoIndex, marker = BuildPageMarker(at) });
                Field.KeepClear(at, 6f);
            }
            PointAtPage();
        }

        // Mission 8: one named page inside the repo tower that stands at a landmark (page 14, the Washington Monument). Its
        // door gets the pale beam; going in finds the page.
        void PlaceTowerPage(MissionDef m)
        {
            var landmarks = game.Real.Landmarks != null ? game.Real.Landmarks.Landmarks : null;
            var l = landmarks?.Find(x => x.name == m.pageTower);
            var doors = game.Real.Doors;
            int best = -1;
            float bestDist = 150f;
            if (l != null)
                for (int i = 0; i < doors.Count; i++)
                {
                    float d = Flat(doors[i].position - l.position);
                    if (d < bestDist) { bestDist = d; best = i; }
                }
            if (best < 0) { Debug.LogWarning($"Repo City: no repo tower at \"{m.pageTower}\" for page {m.pageNumber}"); return; }
            var door = doors[best];
            var at = door.position + door.outward * 4.5f;
            pages.Add(new Page { n = m.pageNumber, at = at, repoIndex = door.repoIndex, marker = BuildPageMarker(at), inside = true });
            Field.KeepClear(at, 8f);
            PointAtPage();
        }

        /// <summary>Mission 8's page: the tower's door it waits behind (for tests).</summary>
        public bool TowerPageDoor(out Vector3 at, out int repoIndex)
        {
            var p = pages.Find(x => x.inside && !x.taken);
            at = p != null ? p.at : default;
            repoIndex = p != null ? p.repoIndex : -1;
            return p != null;
        }

        // Mission 8 on the way: going into the tower finds the page; Contribution Man's lines about the tower when he's
        // close, and about the river when he reaches the Echo's edge.
        void UpdateTowerPage()
        {
            var m = Session.Mission;
            if (m == null || !m.TowerPage || !Session.ClockRunning) return;
            foreach (var p in pages)
            {
                if (p.taken || !p.inside) continue;
                if (game.InsideRepo == p.repoIndex) { TakePage(p); return; }
                // As he comes up to it (from further off when he's coming fast), while it's still ahead of him.
                var page = p;
                if (!game.Inside && !Said.Contains($"{m.id}.tower") && Reaching(p.at, 45f))
                    SayLineIf(() => !game.Inside && !page.taken && Reaching(page.at, 70f), $"{m.id}.tower", "That's the tower. Inside, they can't follow you.", 5f);
            }
            if (game.Inside || Said.Contains($"{m.id}.edge") || !StoryLines.Has($"{m.id}.edge")) return;
            if (EdgeAhead(60f)) SayLineIf(() => !game.Inside && EdgeAhead(90f), $"{m.id}.edge", "", 5f);
        }

        // The Echo's edge (the baked map's end) is within reach, or he's heading at it fast.
        bool EdgeAhead(float reach)
        {
            var area = game.Real.Area;
            var me = game.Player.transform.position;
            var v = Moving;
            float best = float.MaxValue;
            foreach (var (d, closing) in new[] { (me.x - area.xMin, -v.x), (area.xMax - me.x, v.x), (me.z - area.yMin, -v.z), (area.yMax - me.z, v.z) })
            {
                if (d < reach) return true;
                if (closing > 1f) best = Mathf.Min(best, d / closing);
            }
            return best < LeadSeconds;
        }

        // The page is read: the alarm (every Overwriter heads for the tower's door), then Contribution Man reads it out
        // while he runs (and, if the twist is on, says he knows it).
        System.Collections.IEnumerator ReadTowerPage(Page p)
        {
            var m = Session.Mission;
            int run = Session.RunId;
            yield return new WaitForSeconds(1.5f);
            // The alarm when he's done saying he's found it (the audit: its line came 1.7 s after it), 8 s at most.
            for (float t = 1.5f; t < 9f && game.Comm != null && game.Comm.Has($"{m.id}.found"); t += 0.1f) yield return new WaitForSeconds(0.1f);
            if (!Session.ClockRunning || Session.RunId != run) yield break;
            Squad.Alert(p.at);
            GameSounds.Play("spotted");
            Flash(0.25f);
            SayLine($"{m.id}.alarm", "Every Overwriter in the city just turned toward you.", 4.5f);
            string before = $"{m.id}.alarm";
            foreach (var id in new[] { $"{m.id}.read.1", $"{m.id}.read.2", $"{m.id}.twist.1" })
            {
                // He reads it out as he goes: each part a beat after he's done with the one before (12 s at most), on his own
                // clock (his lines run in real time, whatever the game's speed).
                yield return new WaitForSecondsRealtime(1.5f);
                for (float t = 1.5f; t < 12f && game.Comm != null && (game.Comm.Has(before) || game.Comm.BusyFor(CommBox.Kind.Event)); t += 0.1f)
                    yield return new WaitForSecondsRealtime(0.1f);
                yield return new WaitForSecondsRealtime(0.8f);
                if (!Session.ClockRunning || Session.RunId != run) yield break;
                if (StoryLines.Has(id)) { SayLine(id, "", 6f); before = id; }
            }
        }

        GameObject BuildPageMarker(Vector3 at)
        {
            var kit = new MeshKit();
            var glow = PageColor.linear * 2.6f;
            kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.3f, 120f, 0.3f), glow * 0.8f);
            kit.Box(new Vector3(0f, 1.3f, 0f), new Vector3(0.62f, 0.82f, 0.04f), Quaternion.Euler(0f, 0f, 8f), glow); // the page
            kit.Box(new Vector3(0f, 0.06f, 0f), new Vector3(2f, 0.12f, 2f), Quaternion.Euler(0f, 45f, 0f), glow * 0.6f);
            var go = kit.Spawn("Report page", null, game.glowMaterial);
            go.transform.position = at;
            return go;
        }

        void ClearPages()
        {
            foreach (var p in pages) if (p.marker != null) Destroy(p.marker);
            pages.Clear();
        }

        Page NearestPage(out float dist)
        {
            Page best = null;
            dist = float.MaxValue;
            var from = game.OutdoorPosition;
            foreach (var p in pages)
            {
                if (p.taken) continue;
                float d = Flat(p.at - from);
                if (d < dist) { dist = d; best = p; }
            }
            return best;
        }

        void PointAtPage()
        {
            var p = NearestPage(out _);
            if (p != null) game.SetWaypoint(p.at, p.inside ? $"Page {p.n}" : $"Report page {p.n}", p.repoIndex);
        }

        /// <summary>Where a report page lies (for tests).</summary>
        public bool PageSpot(int index, out Vector3 at)
        {
            bool ok = index >= 0 && index < pages.Count && !pages[index].taken;
            at = ok ? pages[index].at : default;
            return ok;
        }

        /// <summary>E by a report page in front of its tower: take it.</summary>
        public Interaction PageInteraction(Vector3 position)
        {
            if (!Session.ClockRunning) return null;
            foreach (var p in pages)
            {
                if (p.taken || p.inside || Flat(p.at - position) > 2.4f) continue;
                var page = p;
                return new Interaction { prompt = $"{Buttons.Interact}  Recover report page {p.n} of {pages.Count}   (Assessment 35-014)", run = () => TakePage(page) };
            }
            return null;
        }

        /// <summary>Takes a report page (tests call it too).</summary>
        public bool TakePage(int index) => index >= 0 && index < pages.Count && TakePage(pages[index]);

        bool TakePage(Page p)
        {
            if (p.taken || !Session.TakePage(p.n)) return false;
            p.taken = true;
            if (p.marker != null) Destroy(p.marker);
            GameSounds.Play("page");
            Flash(0.15f);
            if (p.inside)
            {
                // Mission 8: found inside the tower. Coming out is the hard part.
                var m = Session.Mission;
                string found = $"{m.id}.found";
                hud.Toast($"ASSESSMENT 35-014, PAGE {p.n}   The uplinks are open", 6f);
                SayLine(found, "That's the page.", 4f);
                game.Comm?.CutIf($"{m.id}.tower"); // "that's the tower" has had its moment: he's in; the page's line takes its place
                StartCoroutine(ReadTowerPage(p));
                return true;
            }
            // The page's text goes into the Logbook (and the Archive); a line off to the side says what's left.
            if (StoryLines.Has($"doc.35014.p{p.n}")) Note($"Report page {p.n}: \"{StoryLines.Get($"doc.35014.p{p.n}")}\"");
            int left = PagesLeft;
            hud.Toast($"REPORT PAGE {p.n} OF {pages.Count}   " + (left > 0 ? $"{left} more: the pale beams" : "All three: pick your uplink") + "   Page in Logbook",
                      left > 0 ? 5f : 6f);
            LastLine = $"doc.35014.p{p.n}";
            if (left > 0) PointAtPage();
            return true;
        }

        // Breaks a long line into lines of about this many characters (the HUD's toast doesn't wrap).
        static string Wrap(string text, int width)
        {
            var sb = new StringBuilder();
            int line = 0;
            foreach (var word in text.Split(' '))
            {
                if (line > 0 && line + 1 + word.Length > width) { sb.Append('\n'); line = 0; }
                else if (line > 0) { sb.Append(' '); line++; }
                sb.Append(word);
                line += word.Length;
            }
            return sb.ToString();
        }

        // ---------- a Core Shard (mission 7) ----------

        // The shard waits on open ground by its landmark, under a violet beam.
        void PlaceShard(string landmark)
        {
            ClearShard();
            var landmarks = game.Real.Landmarks != null ? game.Real.Landmarks.Landmarks : null;
            var l = landmarks?.Find(x => x.name == landmark);
            if (l == null || !MastGround(l, out var at)) { Debug.LogWarning($"Repo City: no spot for the Core Shard at \"{landmark}\""); return; }
            shardAt = at;
            var kit = new MeshKit();
            var glow = KeyColor.linear * 3f;
            kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.3f, 120f, 0.3f), glow * 0.8f);
            kit.Box(new Vector3(0f, 1.2f, 0f), new Vector3(0.5f, 0.9f, 0.5f), Quaternion.Euler(0f, 45f, 20f), glow * 1.3f); // the shard
            kit.Box(new Vector3(0f, 0.06f, 0f), new Vector3(2.4f, 0.12f, 2.4f), Quaternion.Euler(0f, 45f, 0f), glow * 0.5f);
            shardMarker = kit.Spawn("Core Shard", null, game.glowMaterial);
            shardMarker.transform.position = at;
            Field.KeepClear(at, 6f);
            game.SetWaypoint(at, "Core Shard", -1);
        }

        // A quiet mission's Overwriters wake (mission 7: when the shard is lifted), and all of them head for the spot.
        void WakeSquad(Vector3 at)
        {
            EnsureSightTarget();
            var anchors = new List<Vector3> { at };
            foreach (var e in exits) anchors.Add(e.at);
            Squad.FixedCount = Session.Mission != null ? Session.Mission.patrols : 0;
            Squad.DetectSeconds = Upgrades.DetectSeconds(Store.Data);
            Squad.Begin(game.Player.transform.position, anchors, Session.RunId);
            StartCoroutine(AlertSoon(at));
        }

        // A moment later, when they've spawned, every one of them heads for the spot.
        System.Collections.IEnumerator AlertSoon(Vector3 at)
        {
            yield return new WaitForSeconds(1f);
            if (Session.ClockRunning) Squad.Alert(at);
        }

        void ClearShard()
        {
            if (shardMarker != null) Destroy(shardMarker);
            shardMarker = null;
        }

        /// <summary>E by a mission's Core Shard: take it.</summary>
        public Interaction ShardInteraction(Vector3 position)
        {
            if (shardMarker == null || !Session.ClockRunning || Flat(shardAt - position) > 2.6f) return null;
            return new Interaction { prompt = $"{Buttons.Interact}  Take the Core Shard ({Items.Weight(ItemKind.CoreShard)} units)", run = () => TakeShard() };
        }

        /// <summary>Takes the mission's Core Shard (tests call it too).</summary>
        public bool TakeShard()
        {
            if (shardMarker == null || !Session.TakeShard()) return false;
            ClearShard();
            GameSounds.Play("pickup");
            Flash(0.2f);
            var m = Session.Mission;
            if (m.quiet && StoryLines.Has($"{m.id}.lift"))
            {
                Speak($"{m.id}.lift", 4f);
                Speak($"{m.id}.wake", 3.5f);
            }
            else SayLine($"{m.id}.shard", "You've got the Core Shard. It's heavy: no board until you set something down.", 4.5f);
            if (m.quiet) WakeSquad(shardAt);
            return true;
        }

        // ---------- losing signal, and the edge markers ----------

        void UpdateSignal()
        {
            var s = Session;
            int level = s.ClockRunning && game.InRealCity && s.Mission != null && s.Mission.signal ? s.Stage : 0;
            if (level == SignalLevel) return;
            SignalLevel = level;
            game.SetSignal(level);
        }

        // The uplinks on the HUD's edge: each one, open bright, closed dim; with the signal almost gone, only the nearest
        // open one, flickering.
        void UpdateMarkers()
        {
            edgeTargets.Clear();
            var s = Session;
            bool on = s.ClockRunning && s.ExtractionOpen && game.InRealCity && !game.Inside && game.Started && !game.Paused &&
                      !(game.Map != null && game.Map.IsOpen) && hud.Fade < 0.05f;
            if (on)
            {
                var from = game.OutdoorPosition;
                if (SignalLevel >= 3)
                {
                    var e = NearestOpenExit(from, out float dist);
                    if (e != null)
                    {
                        float flicker = Mathf.PerlinNoise(Time.time * 7f, 0.3f) > 0.42f ? 1f : 0.12f;
                        edgeTargets.Add(new EdgeMarkers.Target { world = e.at, color = e.Color, label = $"{e.Name.ToUpperInvariant()}  {dist:N0} m", alpha = flicker });
                    }
                }
                else
                    foreach (var e in exits)
                    {
                        float dist = Flat(e.at - from);
                        string state = e.kind == ExitKind.Key && Session.Memory.CountOf(ItemKind.DependencyKey) == 0 ? "  needs a key"
                                     : e.open ? "" : e.kind == ExitKind.Far ? "  closed" : "  opens in the Final window";
                        edgeTargets.Add(new EdgeMarkers.Target { world = e.at, color = e.Color, label = $"{e.Name.ToUpperInvariant()}  {dist:N0} m{state}", alpha = e.open ? 1f : 0.45f });
                    }
            }
            if (edges != null) edges.Set(edgeTargets);
        }

        /// <summary>For the run panel: the uplinks with what each one's waiting on.</summary>
        string ExitLines(string head)
        {
            var from = game.OutdoorPosition;
            if (exits.Count == 1)
            {
                var only = exits[0];
                return $"{head}: {Flat(only.at - from):N0} m" + (Session.Mission == null ? " (gold marker)" : "");
            }
            var sb = new StringBuilder(head);
            float toFinal = Session.Length * (16f / 18f) - Session.Elapsed;
            foreach (var e in exits)
            {
                string state = e.kind == ExitKind.Far ? (e.open ? "closes in Critical overwrite" : "closed")
                             : e.kind == ExitKind.Key ? (Session.Memory.CountOf(ItemKind.DependencyKey) > 0 ? "takes your Dependency Key" : "needs a Dependency Key")
                             : e.open ? $"{Session.HoldFor(e.hold):0} s push" : $"opens in {Clock(toFinal)}";
                sb.Append($"\n  {e.Name}: {Flat(e.at - from):N0} m, {state}");
            }
            return sb.ToString();
        }
    }
}
