using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    // Free roam's side content in each real city (Resources/Story/world.json): the landmarks where a page of Assessment
    // 35-014 can be read by standing still, rumor packets riding the streets (E catches one), and the city's ghost, who
    // says its last commit and walks three more landmarks. They complete the Leads (side missions), whose rewards go to
    // the stash or the Archive. None of it shows during a run.
    public partial class RunDirector
    {
        public const float ReadSeconds = 3f, PacketSpeed = 3.2f;
        static readonly Color ReadingColor = new Color(0.7f, 0.85f, 1f), PacketColor = new Color(0.55f, 1f, 0.95f), TopicColor = new Color(1f, 0.8f, 0.4f);
        static readonly Color GhostColor = new Color(0.55f, 0.75f, 1f);

        sealed class Reading { public ReadingDef def; public Vector3 at; public GameObject ring; public bool done, hinted; }
        sealed class Packet { public string id; public RealLine road; public float along, dir, length; public GameObject go; public Vector3 at; }

        readonly List<Reading> readings = new List<Reading>();
        readonly List<Packet> packets = new List<Packet>();
        string roamWorld = "";
        float stillFor, streetY, nextPacketCheck;
        Vector3 lastSpot;
        readonly HashSet<string> castsHeard = new HashSet<string>();

        GhostDef ghostDef;
        GameObject ghostRoot;
        CodeCharacter ghostBody;
        int ghostStep = -1;   // -1: waiting at its start for Repo Man; 0 to 2: waiting at that stop
        Vector3 ghostAt;
        bool ghostMet, ghostDone; // done: its route is finished and it's fading out (finish it once, not every frame)

        /// <summary>Readings, packets and the ghost in this city (for tests).</summary>
        public int ReadingCount => readings.Count;
        public int PacketCount => packets.Count;
        public bool GhostHere => ghostRoot != null;
        public int GhostStep => ghostStep;
        public string GhostName => ghostDef != null ? ghostDef.name : "";

        public bool ReadingSpot(int i, out Vector3 at, out int page)
        {
            bool ok = i >= 0 && i < readings.Count;
            at = ok ? readings[i].at : default;
            page = ok ? readings[i].def.page : 0;
            return ok;
        }

        public bool PacketSpot(int i, out Vector3 at, out string id)
        {
            bool ok = i >= 0 && i < packets.Count;
            at = ok ? packets[i].at : default;
            id = ok ? packets[i].id : "";
            return ok;
        }

        public bool GhostSpot(out Vector3 at) { at = ghostAt; return ghostRoot != null; }

        /// <summary>For tests: the ground spot the game uses at a labeled landmark in this city (a mast's, a ghost's stop, a shard's).</summary>
        public bool PlaceSpot(string landmark, out Vector3 at)
        {
            at = default;
            var l = Landmark(landmark);
            return l != null && MastGround(l, out at);
        }

        void UpdateRoam()
        {
            bool roaming = game.InRealCity && game.Real.Manifest != null && !Session.InRun;
            string world = roaming ? game.Real.Manifest.slug : "";
            if (world != roamWorld)
            {
                roamWorld = world;
                BuildRoam();
            }
            if (roamWorld.Length == 0 || !game.Started || game.Paused) return;
            UpdateCasts();
            UpdateReadings();
            UpdatePackets();
            UpdateGhost();
        }

        void BuildRoam()
        {
            ClearRoam();
            if (roamWorld.Length == 0) return;
            streetY = game.Player.transform.position.y;
            BuildReadings();
            BuildGhost();
            PointAtLead();
            nextPacketCheck = 0f;
        }

        void ClearRoam()
        {
            foreach (var r in readings) if (r.ring != null) Destroy(r.ring);
            readings.Clear();
            foreach (var p in packets) if (p.go != null) Destroy(p.go);
            packets.Clear();
            if (ghostRoot != null) Destroy(ghostRoot);
            ghostRoot = null;
            ghostBody = null;
            ghostDef = null;
            ghostStep = -1;
            ghostMet = ghostDone = false;
            castsHeard.Clear();
        }

        RealLandmarks.Landmark Landmark(string name)
        {
            var list = game.Real.Landmarks != null ? game.Real.Landmarks.Landmarks : null;
            return list?.Find(l => l.name == name);
        }

        // ---------- the masts' broadcasts ----------

        // Close to a live mast (45 m), it plays its broadcast once a visit; the first one ever, Contribution Man says what it is.
        void UpdateCasts()
        {
            var me = game.Player.transform.position;
            foreach (var m in masts)
            {
                if (m.silenced || castsHeard.Contains(m.id) || Flat(m.at - me) > 45f) continue;
                castsHeard.Add(m.id);
                var def = MastDefFor(m.landmark);
                string cast = def != null && StoryLines.Has(def.cast) ? StoryLines.Get(def.cast) : "";
                // The broadcast is the Grounded's (a line off to the side, the whole of it in the Logbook); what Contribution
                // Man says about it is his.
                SayOnce("tx.first", 5f, ChatterWait); // (saved once it's heard)
                if (cast.Length > 0) { Notice(cast, $"GROUNDED RADIO at {m.landmark}", 6f); LastLine = def.cast; Said.Add(LastLine); }
            }
        }

        MastDef MastDefFor(string landmark)
        {
            foreach (var d in WorldBook.Masts) if (d.city == mastWorld && d.landmark == landmark) return d;
            return null;
        }

        // ---------- landmark readings ----------

        void BuildReadings()
        {
            foreach (var def in WorldBook.Readings)
            {
                if (def.city != roamWorld) continue;
                var l = Landmark(def.landmark);
                if (l == null || !MastGround(l, out var at)) { Debug.LogWarning($"Repo City: no reading spot at \"{def.landmark}\""); continue; }
                var r = new Reading { def = def, at = at, done = ArchiveBook.Has(Store.Data, $"doc.35014.p{def.page}") };
                r.ring = ReadingRing(at, r.done);
                readings.Add(r);
            }
        }

        // A faint ring of glyph light on the ground where a page lies under the city; dimmer once read.
        GameObject ReadingRing(Vector3 at, bool done)
        {
            var kit = new MeshKit();
            var glow = ReadingColor.linear * (done ? 0.5f : 1.6f);
            const int segments = 24;
            for (int i = 0; i < segments; i += 2)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 2.2f;
                kit.Box(p + Vector3.up * 0.04f, new Vector3(0.45f, 0.06f, 0.12f), Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            var go = kit.Spawn("Reading", null, game.glowMaterial);
            go.transform.position = at;
            return go;
        }

        // Standing still in a reading's ring for three seconds reads its page into the Archive.
        void UpdateReadings()
        {
            var me = game.Player.transform.position;
            float moved = Flat(me - lastSpot);
            lastSpot = me;
            Reading here = null;
            foreach (var r in readings) if (Flat(r.at - me) < 3f) { here = r; break; }
            if (here == null) { stillFor = 0f; foreach (var r in readings) r.hinted = false; return; }
            var spot = here;
            if (here.done)
            {
                if (!here.hinted) { here.hinted = true; SayLineIf(() => Flat(spot.at - game.Player.transform.position) < 5f, "reading.again", "You've read this one.", 2.5f); }
                return;
            }
            if (!here.hinted)
            {
                here.hinted = true;
                SayLineIf(() => !spot.done && Flat(spot.at - game.Player.transform.position) < 5f, "reading.hint", "Stand still here. Something's written under this place.", 3f);
            }
            bool still = moved < 0.02f && !game.Player.Riding && !game.Busy && !MenuOpen;
            stillFor = still ? stillFor + Time.deltaTime : 0f;
            Prompt ??= still ? $"Reading... {Mathf.CeilToInt(ReadSeconds - stillFor)} s" : "Stand still to read what's written here";
            if (stillFor >= ReadSeconds) Read(here);
        }

        /// <summary>Reads a page (tests call it too).</summary>
        public bool Read(int index) => index >= 0 && index < readings.Count && Read(readings[index]);

        bool Read(Reading r)
        {
            if (r.done) return false;
            r.done = true;
            stillFor = 0f;
            string id = $"doc.35014.p{r.def.page}";
            ArchiveBook.File(Store.Data, id);
            Store.Save();
            if (r.ring != null) Destroy(r.ring);
            r.ring = ReadingRing(r.at, true);
            GameSounds.Play("page");
            SayLine("reading.done", $"Page {r.def.page} of the Assessment. It's in the Archive.", 4f, ("n", r.def.page.ToString()));
            return true;
        }

        // ---------- rumor packets ----------

        // The packets this city can carry now: its rumor topics that are open (all three of each topic's packets until
        // caught) and the loose ones, anywhere, until caught.
        List<string> PacketPool()
        {
            var d = Store.Data;
            var pool = new List<string>();
            foreach (var r in WorldBook.Rumors)
            {
                if (r.city != roamWorld || !WorldBook.After(d, r.after)) continue;
                for (int p = 1; p <= 3; p++) { string id = $"{r.topic}.p{p}"; if (!ArchiveBook.Has(d, id)) pool.Add(id); }
            }
            foreach (var id in WorldBook.Loose) if (!ArchiveBook.Has(d, id)) pool.Add(id);
            return pool;
        }

        // Up to three packets ride roads near Repo Man, each back and forth along its own street.
        void UpdatePackets()
        {
            var me = game.Player.transform.position;
            for (int i = packets.Count - 1; i >= 0; i--)
            {
                var p = packets[i];
                if (Flat(p.at - me) > 260f) { Destroy(p.go); packets.RemoveAt(i); continue; }
                p.along += p.dir * PacketSpeed * Time.deltaTime;
                if (p.along < 0f || p.along > p.length) { p.dir = -p.dir; p.along = Mathf.Clamp(p.along, 0f, p.length); }
                p.at = PointOn(p.road, p.along);
                p.go.transform.position = p.at;
                p.go.transform.rotation = Quaternion.Euler(0f, Time.time * 90f, 0f);
            }
            if (Time.time < nextPacketCheck) return;
            nextPacketCheck = Time.time + 2f;
            if (packets.Count >= 3) return;
            var pool = PacketPool();
            foreach (var p in packets) pool.Remove(p.id);
            if (pool.Count == 0) return;
            var road = RoadNear(me, 50f, 140f, out float along);
            if (road == null) return;
            string id = pool[Random.Range(0, pool.Count)];
            var packet = new Packet { id = id, road = road, along = along, dir = Random.value < 0.5f ? -1f : 1f, length = Length(road) };
            packet.at = PointOn(road, along);
            packet.go = PacketMarker(id.StartsWith("rumor.") ? PacketColor : TopicColor);
            packet.go.transform.position = packet.at;
            packets.Add(packet);
        }

        GameObject PacketMarker(Color color)
        {
            var kit = new MeshKit();
            var glow = color.linear * 3f;
            kit.Box(new Vector3(0f, 0.9f, 0f), new Vector3(0.35f, 0.35f, 1.1f), glow);
            kit.Box(new Vector3(0f, 4f, 0f), new Vector3(0.08f, 6f, 0.08f), glow * 0.5f);
            return kit.Spawn("Rumor packet", null, game.glowMaterial);
        }

        // A road with a point 50 to 140 m from Repo Man: that point, as a distance along the road. The roads are scanned
        // from a random one on (a city has thousands; most are far away), and one of the first few that qualify is used.
        readonly List<(RealLine road, float along)> roadsNear = new List<(RealLine, float)>();

        RealLine RoadNear(Vector3 me, float min, float max, out float along)
        {
            along = 0f;
            var roads = game.Real.Roads;
            if (roads == null || roads.Count == 0) return null;
            var o = RealCity.Origin;
            var local = new Vector2(me.x - o.x, me.z - o.z);
            float min2 = min * min, max2 = max * max;
            roadsNear.Clear();
            int start = Random.Range(0, roads.Count);
            for (int k = 0; k < roads.Count && roadsNear.Count < 12; k++)
            {
                var road = roads[(start + k) % roads.Count];
                var pts = road.points;
                if (pts == null || pts.Length < 2) continue;
                float run = 0f;
                for (int i = 0; i < pts.Length; i++)
                {
                    if (i > 0) run += (pts[i] - pts[i - 1]).magnitude;
                    float d2 = (pts[i] - local).sqrMagnitude;
                    if (d2 >= min2 && d2 <= max2) { roadsNear.Add((road, run)); break; }
                }
            }
            if (roadsNear.Count == 0) return null;
            var pick = roadsNear[Random.Range(0, roadsNear.Count)];
            along = pick.along;
            return pick.road;
        }

        static float Length(RealLine road)
        {
            float run = 0f;
            for (int i = 1; i < road.points.Length; i++) run += (road.points[i] - road.points[i - 1]).magnitude;
            return run;
        }

        Vector3 PointOn(RealLine road, float along)
        {
            var pts = road.points;
            var o = RealCity.Origin;
            for (int i = 1; i < pts.Length; i++)
            {
                float seg = (pts[i] - pts[i - 1]).magnitude;
                if (along <= seg || i == pts.Length - 1)
                {
                    var p = Vector2.Lerp(pts[i - 1], pts[i], seg > 0f ? Mathf.Clamp01(along / seg) : 0f);
                    return new Vector3(o.x + p.x, streetY, o.z + p.y);
                }
                along -= seg;
            }
            return new Vector3(o.x + pts[0].x, streetY, o.z + pts[0].y);
        }

        /// <summary>E by a rumor packet: catch it.</summary>
        public Interaction PacketInteraction(Vector3 position)
        {
            if (Session.InRun) return null;
            foreach (var p in packets)
            {
                if (Flat(p.at - position) > 3f) continue;
                var packet = p;
                return new Interaction { prompt = $"{Buttons.Interact}  Catch the rumor packet", run = () => Catch(packet) };
            }
            return null;
        }

        /// <summary>Catches a packet (tests call it too).</summary>
        public bool Catch(int index) => index >= 0 && index < packets.Count && Catch(packets[index]);

        /// <summary>For tests: catch this packet as if it had ridden by (packets ride at random).</summary>
        public bool CatchById(string id) => roamWorld.Length > 0 && Catch(new Packet { id = id });

        bool Catch(Packet p)
        {
            var d = Store.Data;
            packets.Remove(p);
            if (p.go != null) Destroy(p.go);
            if (!ArchiveBook.File(d, p.id)) return false;
            GameSounds.Play("pickup");
            SayOnce("rumor.first", 5f); // (saved once it's heard)
            string src = StoryLines.Has(p.id + ".src") ? StoryLines.Get(p.id + ".src") : "";
            string words = StoryLines.Get(p.id) + (src.Length > 0 ? $"\n{src}" : "");
            string more = "";
            string topic = p.id.Contains(".p") && !p.id.StartsWith("rumor.") ? p.id.Substring(0, p.id.IndexOf('.')) : null;
            var rumor = topic != null ? WorldBook.Rumor(topic) : null;
            if (rumor != null)
            {
                OpenLead(rumor.side);
                int n = WorldBook.Caught(d, topic);
                more = StoryLines.Get("rumor.hud", ("topic", rumor.title), ("n", n.ToString()));
                if (n >= 3) { Store.Save(); Note(words); FinishRumor(rumor); return true; }
            }
            Store.Save();
            // The packet is the Relay's: the whole of it into the Logbook (it's in the Archive too), a line off to the side;
            // "caught" is his.
            Notice(words, "RELAY PACKET", 7f, more);
            Speak("rumor.caught", 2.5f);
            LastLine = p.id;
            Said.Add(p.id);
            return true;
        }

        // A topic's third packet: its verdict, the side mission done, and a Dependency Key to the stash (whichever way
        // the verdict went: checking is the point).
        void FinishRumor(RumorDef r)
        {
            var d = Store.Data;
            string tag = StoryLines.Get(r.verdict == "verified" ? "archive.tag.verified" : "archive.tag.debunked");
            d.banked[(int)ItemKind.DependencyKey]++;
            CompleteSide(r.side, out string doneLine, out string closed);
            Store.Save();
            hud.Toast($"{tag}: {r.title}   {(closed.Length > 0 ? closed + "   " : "")}+1 Dependency Key", 6f);
            // The verdict, the side mission's line and the stash are his.
            Speak(r.topic + ".verdict", 6f);
            if (doneLine.Length > 0) Speak(doneLine, 4.5f);
            Speak("stash.added", 2.5f);
            LastLine = r.topic + ".verdict";
            Said.Add(LastLine);
        }

        // ---------- the ghost ----------

        void BuildGhost()
        {
            var d = Store.Data;
            var def = WorldBook.GhostIn(roamWorld);
            if (def == null || !WorldBook.After(d, def.after) || ArchiveBook.Has(d, $"ghost.{def.city}.memory")) return;
            var l = Landmark(def.start);
            if (l == null || !MastGround(l, out var at)) { Debug.LogWarning($"Repo City: no spot for the ghost at \"{def.start}\""); return; }
            ghostDef = def;
            ghostStep = -1;
            ghostDone = false;
            ghostRoot = new GameObject($"Ghost ({def.name})");
            ghostRoot.transform.position = at;
            ghostBody = CodeCharacter.Create(ghostRoot.transform, game.characterModel, game.characterController, game.codeSkin, game.codeParticles, GhostColor, game.modelYaw);
            // A nomad who lost their Integrity: the code skin cut away below the knees.
            var skin = ghostBody.Body != null ? ghostBody.Body.sharedMaterial : null;
            if (skin != null && skin.HasProperty(IntegrityId)) skin.SetFloat(IntegrityId, 0.62f);
            ghostAt = at;
        }

        /// <summary>E by the ghost, before its route starts: listen.</summary>
        public Interaction GhostInteraction(Vector3 position)
        {
            if (ghostRoot == null || ghostDone || ghostStep >= 0 || Session.InRun || Flat(ghostAt - position) > 3f) return null;
            return new Interaction { prompt = $"{Buttons.Interact}  Listen to {ghostDef.name}", run = () => Meet() };
        }

        /// <summary>Starts the ghost's route (tests call it too).</summary>
        public bool Meet()
        {
            if (ghostRoot == null || ghostStep >= 0) return false;
            var d = Store.Data;
            ghostMet = true;
            // The ghost's words are a toast; what Contribution Man says about ghosts is his.
            SayOnce("ghost.first", 6f); // (saved once it's heard)
            string intro = $"{ghostDef.name}: \"{StoryLines.Get($"ghost.{ghostDef.city}.intro")}\"";
            Note(intro);
            hud.Toast(intro, 6f);
            LastLine = $"ghost.{ghostDef.city}.intro";
            Said.Add(LastLine);
            OpenLead(ghostDef.side);
            MoveGhost(0);
            return true;
        }

        // The ghost goes on ahead and waits at its next stop.
        void MoveGhost(int step)
        {
            ghostStep = step;
            var l = Landmark(ghostDef.stops[step]);
            if (l == null || !MastGround(l, out var at)) { Debug.LogWarning($"Repo City: no spot for {ghostDef.name} at \"{ghostDef.stops[step]}\""); FinishGhost(); return; }
            ghostAt = at; // where it waits now: catching up is measured from here at once, while it fades across
            StartCoroutine(PhaseGhost(at));
            game.SetWaypoint(at, $"{ghostDef.name}: {ghostDef.stops[step]}", -1);
        }

        System.Collections.IEnumerator PhaseGhost(Vector3 to)
        {
            var who = ghostRoot != null ? ghostRoot.transform : null;
            if (who == null) yield break;
            for (float t = 0f; t < 0.5f && who != null; t += Time.deltaTime) { who.localScale = new Vector3(1f - t * 1.6f, 1f, 1f - t * 1.6f); yield return null; }
            if (who == null) yield break;
            who.position = to;
            for (float t = 0f; t < 0.5f && who != null; t += Time.deltaTime) { who.localScale = new Vector3(0.2f + t * 1.6f, 1f, 0.2f + t * 1.6f); yield return null; }
            if (who != null) who.localScale = Vector3.one;
        }

        void UpdateGhost()
        {
            if (ghostRoot == null) return;
            var me = game.Player.transform.position;
            // It turns to whoever's walking with it.
            var look = me - ghostAt;
            look.y = 0f;
            if (look.sqrMagnitude > 0.5f) ghostRoot.transform.rotation = Quaternion.Slerp(ghostRoot.transform.rotation, Quaternion.LookRotation(look), Time.deltaTime * 2f);
            if (ghostBody != null) ghostBody.SetMotion(0f, true);
            if (ghostDone || ghostStep < 0 || Flat(ghostAt - me) > 7f) return;
            // Repo Man caught up: its line for this stop, then on to the next (or its memory, at the last).
            int step = ghostStep;
            string line = $"ghost.{ghostDef.city}.stop.{step + 1}";
            if (StoryLines.Has(line))
            {
                string words = $"{ghostDef.name}: \"{StoryLines.Get(line)}\"";
                Note(words);
                hud.Toast(words, 5f);
                LastLine = line;
                Said.Add(line);
            }
            if (step + 1 < ghostDef.stops.Length) MoveGhost(step + 1);
            else FinishGhost();
        }

        /// <summary>For tests: as if Repo Man caught up with the ghost at its stop.</summary>
        public void GhostCatchUp() { if (ghostRoot != null) game.Player.Teleport(ghostAt + new Vector3(2f, 0.1f, 0f), Quaternion.identity); }

        // The last stop: its memory goes into the Archive (so it isn't lost twice), the side mission is done, and a
        // Patch Module goes to the stash.
        void FinishGhost()
        {
            if (ghostDone) return;
            ghostDone = true;
            var d = Store.Data;
            string memory = $"ghost.{ghostDef.city}.memory";
            ArchiveBook.File(d, memory);
            d.banked[(int)ItemKind.PatchModule]++;
            bool fresh = CompleteSide(ghostDef.side, out string doneLine, out string closed);
            Store.Save();
            Note($"{ghostDef.name}'s memory (filed in the Archive): {StoryLines.Get(memory)}");
            hud.Toast($"{(closed.Length > 0 ? closed + "   " : "")}+1 Patch Module", 5f);
            Speak(fresh && doneLine.Length > 0 ? doneLine : "ghost.end", 5f);
            Speak("stash.added", 2.5f);
            LastLine = memory;
            Said.Add(memory);
            if (game.ActiveWaypoint != null && game.ActiveWaypoint.label.StartsWith(ghostDef.name)) game.ClearWaypoint();
            StartCoroutine(FadeGhost());
        }

        System.Collections.IEnumerator FadeGhost()
        {
            var who = ghostRoot;
            for (float t = 0f; t < 1.2f && who != null; t += Time.deltaTime)
            {
                float k = 1f - t / 1.2f;
                who.transform.localScale = new Vector3(k, 1f, k);
                yield return null;
            }
            if (who != null) Destroy(who);
            if (ghostRoot == who) { ghostRoot = null; ghostBody = null; ghostStep = -1; }
        }

        // ---------- leads (side missions) ----------

        // The lead Dispatch is following, if it's in this city: the waypoint to its ghost or its mast.
        void PointAtLead()
        {
            var d = Store.Data;
            var s = WorldBook.Side(d.tracked);
            if (s == null || s.city != roamWorld || WorldBook.SideDone(d, s.id)) return;
            if (s.kind == "ghost" && ghostRoot != null && ghostStep < 0) game.SetWaypoint(ghostAt, ghostDef.name, -1);
            else if (s.kind == "mast")
                foreach (var m in masts)
                    if (!m.silenced && MastDefFor(m.landmark)?.side == s.id) game.SetWaypoint(m.at, $"Mast: {m.landmark}", -1);
        }

        /// <summary>For the free-roam panel: walking with a ghost, or the followed lead's objective here ("" none).</summary>
        string RoamObjective()
        {
            if (ghostRoot != null && ghostStep >= 0 && ghostDef != null)
                return StoryLines.Get("ghost.obj.follow", ("ghost", ghostDef.name), ("stop", ghostDef.stops[ghostStep]),
                                      ("n", (ghostStep + 1).ToString()), ("total", ghostDef.stops.Length.ToString()));
            var d = Store.Data;
            var s = WorldBook.Side(d.tracked);
            if (s == null || s.city != roamWorld || WorldBook.SideDone(d, s.id)) return "";
            return LeadObjective(s);
        }

        /// <summary>A side mission's lead opens early (its ghost met, its topic's first packet caught). True if it's new.</summary>
        bool OpenLead(string side)
        {
            var d = Store.Data;
            var s = WorldBook.Side(side);
            if (s == null || WorldBook.LeadOpen(d, s)) return false;
            d.leads.Add(side);
            Store.Save();
            return true;
        }

        /// <summary>
        /// A side mission done (saved once). False if it was done already. Its done line's id (his to say, "" if none)
        /// and the notice that its lead is closed (a toast, "" if none) come back for the caller, which says them in order.
        /// </summary>
        bool CompleteSide(string side, out string doneLine, out string closed)
        {
            doneLine = closed = "";
            var d = Store.Data;
            if (string.IsNullOrEmpty(side) || d.sidesDone.Contains(side)) return false;
            d.sidesDone.Add(side);
            if (!d.leads.Contains(side)) d.leads.Add(side);
            var s = WorldBook.Side(side);
            if (s != null) closed = StoryLines.Get("lead.done", ("title", s.title));
            if (StoryLines.Has(side + ".done")) doneLine = side + ".done";
            return true;
        }
    }
}
