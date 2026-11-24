using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>
    /// City Noise (the gameplay plan, section 3): every city starts at 3, and each transmitter silenced there lowers it by
    /// 1 for good. It scales a mission's Overwriters and its domes in that city.
    /// </summary>
    public static class CityNoise
    {
        public const int Start = 3;

        /// <summary>A transmitter's id in the save: the city's slug and the landmark it stands at.</summary>
        public static string Id(string slug, string landmark) => $"{slug}:{landmark}";

        public static int Of(SaveData d, string slug)
        {
            int n = Start;
            foreach (var id in d.silenced) if (id.StartsWith(slug + ":", System.StringComparison.Ordinal)) n--;
            return Mathf.Max(0, n);
        }

        /// <summary>How much of a stage's Overwriters and domes a city's Noise lets through: 3 all of them, 0 under half.</summary>
        public static float Scale(int noise) => noise >= Start ? 1f : noise == 2 ? 0.8f : noise == 1 ? 0.6f : 0.45f;
    }

    // Grounded transmitters: a broadcast mast at one of each real city's labeled landmarks (and a mission's own, when it
    // names one). Holding E for 12 s silences it, and the moment the hold starts two Overwriters wake and come for him,
    // in free roam too: a touch, as in a push, makes him start over. Silenced, it lowers the city's Noise for good and
    // the two it woke fade out.
    public partial class RunDirector
    {
        public const float SilenceSeconds = 12f, MastHeight = 16f;
        static readonly Color MastRed = new Color(1f, 0.16f, 0.12f);

        sealed class Mast
        {
            public string id, landmark;
            public Vector3 at;
            public bool silenced, woke;
            public GameObject root, light;
        }

        readonly List<Mast> masts = new List<Mast>();
        readonly List<Overwriter> woken = new List<Overwriter>();
        string mastWorld = "";
        Mast silencing;
        float silenceHold, nextBlink;
        Vector3 incidentAt;

        /// <summary>The Noise of the real city Repo Man is in (3 until silenced; 3 in Repo City).</summary>
        public int Noise { get; private set; } = CityNoise.Start;
        /// <summary>Transmitters standing in this city, and how many are still live.</summary>
        public int MastCount => masts.Count;
        public int LiveMasts { get { int n = 0; foreach (var m in masts) if (!m.silenced) n++; return n; } }
        /// <summary>How far along the silencing hold is, 0 to 1.</summary>
        public float SilenceProgress => silencing != null ? silenceHold / SilenceSeconds : 0f;
        /// <summary>For tests: act as if E is held at a transmitter.</summary>
        public bool TestSilence { get; set; }

        /// <summary>Where a transmitter stands and which landmark it's at (for tests and the map).</summary>
        public bool MastSpot(int index, out Vector3 at, out string landmark)
        {
            bool ok = index >= 0 && index < masts.Count;
            at = ok ? masts[index].at : default;
            landmark = ok ? masts[index].landmark : "";
            return ok;
        }

        void UpdateTransmitters()
        {
            string world = game.InRealCity && game.Real.Manifest != null ? game.Real.Manifest.slug : "";
            if (world != mastWorld)
            {
                mastWorld = world;
                BuildMasts();
            }
            if (masts.Count == 0) return;
            UpdateCasts();
            // The live masts' lights blink.
            if (Time.time >= nextBlink)
            {
                nextBlink = Time.time + 0.55f;
                foreach (var m in masts) if (!m.silenced && m.light != null) m.light.SetActive(!m.light.activeSelf);
            }
            UpdateSilencing();
            // In free roam, walking away from a woken transmitter loses them.
            if (Squad.Incident && !Session.ClockRunning && Flat(game.Player.transform.position - incidentAt) > 170f) EndIncident();
        }

        void UpdateSilencing()
        {
            var me = game.Player.transform.position;
            Mast near = null;
            if (game.Started && !game.Paused && !game.Busy && !game.Inside && !MenuOpen)
                foreach (var m in masts)
                    if (!m.silenced && Flat(m.at - me) < 3.4f && Mathf.Abs(m.at.y - me.y) < 4f) { near = m; break; }
            if (near == null)
            {
                silencing = null;
                silenceHold = 0f;
                return;
            }
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool mapOpen = game.Map != null && game.Map.IsOpen;
            bool held = TestSilence || (!mapOpen && ((kb != null && kb.eKey.isPressed) || (pad != null && pad.buttonWest.isPressed)));
            if (!held || game.Player.Riding)
            {
                silencing = null;
                silenceHold = 0f;
                Prompt ??= $"{StoryLines.Get("tx.hud", ("secs", SilenceSeconds.ToString("0")))}   ({near.landmark}: it wakes two Overwriters)";
                return;
            }
            if (silencing != near) { silencing = near; silenceHold = 0f; }
            if (!near.woke) Wake(near);
            silenceHold += Time.deltaTime;
            Prompt = $"Silencing... {Mathf.CeilToInt(SilenceSeconds - silenceHold)} s   Keep holding E";
            if (silenceHold >= SilenceSeconds) Silence(near);
        }

        // The hold starts: two Overwriters wake on the streets around the mast and head for it. In free roam they need the
        // street graph first (the same one a mission builds).
        void Wake(Mast m)
        {
            m.woke = true;
            EnsureSightTarget();
            if (Squad.Graph == null) Squad.BeginIncident(m.at, m.id.GetHashCode());
            incidentAt = m.at;
            woken.Clear();
            woken.AddRange(Squad.WakeNear(m.at, 2));
            GameSounds.Play("spotted");
            Flash(0.25f);
            SayLineIf(() => silencing != null, "tx.start", "That woke two of them. Keep holding E, and Revert (F) if they get close.", 4f);
            // The mast's introductions give way: he's silencing it (the audit: "Silencing" came 2 s late); this line takes their place.
            game.Comm?.CutIf("tx.first");
            game.Comm?.CutIf("ctx.mast");
        }

        void Silence(Mast m)
        {
            m.silenced = true;
            silencing = null;
            silenceHold = 0f;
            var d = Store.Data;
            if (!d.silenced.Contains(m.id)) d.silenced.Add(m.id);
            Store.Save();
            Noise = CityNoise.Of(d, mastWorld);
            BuildMast(m);
            GameSounds.Play("silence");
            Flash(0.3f);
            string city = game.Real.Manifest != null ? game.Real.Manifest.name : mastWorld;
            // What it gives: the first mast ever, one of Contribution Man's memories (mem.1); a side mast, its own memory
            // and the side mission done.
            // All of it is his to say, in his comm box, in this order: dead air, the Noise, his memory (and the memory
            // itself, which he tells), the side mission's line, the mission's page. The lead closing is a toast.
            var mission = Session.ClockRunning ? Session.Mission : null;
            bool missionMast = mission != null && mission.transmitter == m.landmark;
            string doneId = missionMast && StoryLines.Has($"{mission.id}.done") ? $"{mission.id}.done" : "tx.done";
            Speak(doneId, 3f);
            string noise = $"tx.noise.{Noise}";
            if (StoryLines.Has(noise)) Speak(noise, 3.5f, ("city", city));
            var def = MastDefFor(m.landmark);
            string memory = def != null && !string.IsNullOrEmpty(def.memory) ? def.memory : !ArchiveBook.Has(d, "mem.1") ? "mem.1" : null;
            if (memory != null && ArchiveBook.File(d, memory))
            {
                Speak("mem.recovered", 3f);
                if (memory.StartsWith("mem.")) Speak(memory, 6f);
            }
            string closed = "";
            if (def != null && !string.IsNullOrEmpty(def.side) && CompleteSide(def.side, out string doneLine, out closed) && doneLine.Length > 0) Speak(doneLine, 4.5f);
            if (missionMast && StoryLines.Has($"{mission.id}.page")) Speak($"{mission.id}.page", 4f);
            if (missionMast && mission.rolling) Field.Calm = true; // the storms were its broadcast
            // The hold's and the mast's lines give way to what it gave (the audit: its done line came 5 s late behind them).
            foreach (var id in new[] { "tx.start", "ctx.mast", "tx.first" }) game.Comm?.CutIf(id);
            Store.Save();
            hud.Toast($"Silenced: {m.landmark}{(closed.Length > 0 ? "   " + closed : "")}", 4f);
            LastLine = doneId;
            Said.Add(LastLine);
            Session.SilencedTransmitter(m.landmark);
            StartCoroutine(FadeWoken());
        }

        // The ones it woke go quiet with it.
        IEnumerator FadeWoken()
        {
            foreach (var a in woken) if (a != null) a.Stun();
            yield return new WaitForSeconds(1.5f);
            foreach (var a in woken) if (a != null) Squad.Remove(a);
            woken.Clear();
            if (!Session.ClockRunning) EndIncident();
        }

        void EndIncident()
        {
            woken.Clear();
            if (!Session.ClockRunning) Squad.Clear();
        }

        /// <summary>A touch while silencing: start over.</summary>
        void InterruptSilencing()
        {
            if (silencing == null) return;
            silenceHold = 0f;
            SayLineIf(() => silenceHold < 1f, "tx.reset", "Silencing interrupted. Start again.", 2.5f);
        }

        // The city's own transmitter (its best landmark that isn't a repo's tower) and a mission's, if it names another.
        void BuildMasts()
        {
            foreach (var m in masts) if (m.root != null) Destroy(m.root);
            masts.Clear();
            silencing = null;
            silenceHold = 0f;
            castsHeard.Clear();
            if (mastWorld.Length == 0) { Noise = CityNoise.Start; return; }
            var d = Store.Data;
            Noise = CityNoise.Of(d, mastWorld);
            var landmarks = game.Real.Landmarks != null ? game.Real.Landmarks.Landmarks : null;
            if (landmarks == null) return;
            // The city's masts (story/Mission script batch 2.md): its own, and a side mission's once that lead is open.
            var names = new List<string>();
            var mission = Session.InRun ? Session.Mission : null;
            if (mission != null && !string.IsNullOrEmpty(mission.transmitter)) names.Add(mission.transmitter);
            foreach (var def in WorldBook.Masts)
            {
                if (def.city != mastWorld || names.Contains(def.landmark)) continue;
                if (string.IsNullOrEmpty(def.side) || WorldBook.LeadOpen(d, WorldBook.Side(def.side))) names.Add(def.landmark);
            }
            foreach (var name in names)
            {
                var l = landmarks.Find(x => x.name == name);
                if (l == null || !MastGround(l, out var at)) { Debug.LogWarning($"Repo City: no spot for the mast at \"{name}\""); continue; }
                var mast = new Mast { id = CityNoise.Id(mastWorld, name), landmark = name, at = at };
                mast.silenced = d.silenced.Contains(mast.id);
                BuildMast(mast);
                masts.Add(mast);
                Field.KeepClear(at, 7f); // no dome on the mast
            }
        }

        // Open street near the landmark's sign (or the landmark itself), the nearest first, out to 60 m, then on to 150 m,
        // then on to 400 m: a landmark with no sign is a big building's middle (a museum, an opera house), and its street
        // can be that far out. Dubai's aquarium is inside the Dubai Mall, whose roof covers everything within 150 m: with
        // no spot there, the ghost's walk ended before it started. The spot must have a walk of standing room out to the
        // streets (Walkability), so it's never a courtyard or a gap behind the block; a few such searches at most, else
        // the nearest open ground.
        bool MastGround(RealLandmarks.Landmark l, out Vector3 at)
        {
            const int Searches = 8;
            var from = l.hasSign ? l.sign : l.position;
            Vector3? nearest = null;
            int searches = 0;
            for (float r = 4f; r <= 400f && searches < Searches; r += r < 60f ? 3f : r < 150f ? 6f : 12f)
                for (int k = 0; k < 16 && searches < Searches; k++)
                {
                    float a = (k + (r % 2f)) * Mathf.PI * 2f / 16f;
                    var p = from + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
                    if (!CorruptionField.OpenGround(ref p)) continue;
                    nearest ??= p;
                    searches++;
                    if (Walkability.ToStreet(game.Real.Roads, RealCity.Origin, p)) { at = p; return true; }
                    k += 3; // the next search a quarter turn on: the same courtyard would fail again
                }
            at = nearest ?? from;
            return nearest.HasValue;
        }

        // A lattice mast with a blinking red light on top; silenced, its light is out and its label says so.
        void BuildMast(Mast m)
        {
            if (m.root != null) Destroy(m.root);
            var kit = new MeshKit();
            var steel = MastRed.linear * (m.silenced ? 0.18f : 0.55f);
            const float foot = 1.3f, top = 0.28f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -1f : 1f, sz = (i & 2) == 0 ? -1f : 1f;
                var a = new Vector3(sx * foot, 0f, sz * foot);
                var b = new Vector3(sx * top, MastHeight, sz * top);
                var dir = b - a;
                kit.Box((a + b) * 0.5f, new Vector3(0.12f, dir.magnitude, 0.12f), Quaternion.FromToRotation(Vector3.up, dir), steel);
            }
            for (float h = 2f; h < MastHeight; h += 3f)
            {
                float w = Mathf.Lerp(foot, top, h / MastHeight) * 2f;
                kit.Box(new Vector3(0f, h, -w * 0.5f), new Vector3(w, 0.08f, 0.08f), steel);
                kit.Box(new Vector3(0f, h, w * 0.5f), new Vector3(w, 0.08f, 0.08f), steel);
                kit.Box(new Vector3(-w * 0.5f, h, 0f), new Vector3(0.08f, 0.08f, w), steel);
                kit.Box(new Vector3(w * 0.5f, h, 0f), new Vector3(0.08f, 0.08f, w), steel);
            }
            kit.Box(new Vector3(0f, 0.05f, 0f), new Vector3(3f, 0.1f, 3f), new Color(0.06f, 0.015f, 0.012f));
            m.root = kit.Spawn($"Transmitter ({m.landmark})", null, game.glowMaterial);
            m.root.transform.position = m.at;
            if (!m.silenced)
            {
                var lamp = new MeshKit();
                lamp.Box(new Vector3(0f, MastHeight + 0.4f, 0f), new Vector3(0.55f, 0.55f, 0.55f), MastRed.linear * 6f);
                m.light = lamp.Spawn("Transmitter light", m.root.transform, game.glowMaterial);
            }
            var label = InteriorBuilder.Label(m.root.transform, m.silenced ? "SILENCED" : "TRANSMITTER", new Vector3(0f, MastHeight + 2.2f, 0f),
                                              Quaternion.identity, 1.1f, m.silenced ? new Color(0.6f, 0.7f, 0.65f) : new Color(1f, 0.55f, 0.5f), TextAnchor.MiddleCenter);
            label.gameObject.AddComponent<FaceCamera>();
        }
    }
}
