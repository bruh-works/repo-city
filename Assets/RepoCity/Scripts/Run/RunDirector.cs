using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>
    /// Runs the Extraction Protocol inside the existing game: ticks the RunSession, shows the run on the HUD (clock,
    /// stage, Integrity, memory, objective), puts the extraction point in the city when the first repair opens it,
    /// handles the 20-second hold, asks Replace or Leave when memory is full, glitches the screen as the run's stages
    /// pass (keijiro/KinoGlitchURP), brings Repo Man home when the run succeeds or fails, and shows the fictional
    /// commit (or what was lost). RepoCityGame starts and abandons runs through the shift.
    /// </summary>
    public class RunDirector : MonoBehaviour
    {
        /// <summary>Repo Man has to stand within this many meters of the extraction point to extract.</summary>
        public const float Radius = 4.5f;
        // How far away the extraction point goes: the tower door nearest this distance from where the exit opened.
        const float PreferredDistance = 260f, MinDistance = 120f;
        static readonly Color Gold = new Color(1f, 0.78f, 0.25f);
        static readonly Color Calm = new Color(0.62f, 1f, 0.7f), Warning = new Color(1f, 0.72f, 0.3f), Danger = new Color(1f, 0.38f, 0.33f);

        public RunSession Session { get; private set; }
        public ProgressionStore Store => Session.Store;
        /// <summary>The hold prompt, for RepoCityGame to show when nothing else is offered.</summary>
        public string Prompt { get; private set; }
        public Vector3 ExtractionPoint { get; private set; }
        public bool MarkerShown => marker != null;
        /// <summary>The last run's result in two lines ("EXTRACTED   fix(toronto): ..." or "WORKING TREE DISCARDED: ...").</summary>
        public string LastReport { get; private set; } = "";
        /// <summary>The commit log or failure screen is up (E to continue).</summary>
        public bool ScreenOpen { get; private set; }
        /// <summary>The Replace / Leave choice is up.</summary>
        public bool OfferOpen { get; private set; }
        public string ScreenText => hud != null ? hud.ScreenText : "";
        /// <summary>For tests: act as if E is held down.</summary>
        public bool TestHold { get; set; }

        RepoCityGame game;
        GameHud hud;
        GameObject marker;
        KinoGlitch.AnalogGlitchController glitch;
        float nextPulse, pulseUntil;
        bool dismissRequested;

        public void Init(RepoCityGame owner, GameHud gameHud)
        {
            game = owner;
            hud = gameHud;
            var store = new ProgressionStore();
            store.Load();
            Session = new RunSession(store);
            Session.Changed += OnChanged;
            Session.Bus.SubscribeTo<ExtractionOpened>(OnExtractionOpened);
            Session.Bus.SubscribeTo<StageChanged>(OnStageChanged);
            var cam = Camera.main;
            if (cam != null) glitch = cam.GetComponent<KinoGlitch.AnalogGlitchController>();
            if (store.LoadNote.Length > 0) Debug.LogWarning($"Repo City: {store.LoadNote}");
        }

        /// <summary>Uses another save (the smoke test's own, so the player's save is never touched), optionally empty.</summary>
        public void UseSaveScope(string scope, bool fresh = false)
        {
            var store = new ProgressionStore(scope);
            if (fresh) store.Wipe(); else store.Load();
            Session.UseStore(store);
        }

        void OnDestroy() => Session?.Dispose();

        /// <summary>Back to Title: no run, no marker, no glitch, no screens.</summary>
        public void ResetRun()
        {
            StopAllCoroutines();
            Session.Reset();
            RemoveMarker();
            SetGlitch(0f);
            Prompt = null;
            ScreenOpen = OfferOpen = false;
            hud.SetScreen("");
            hud.SetRun("", Calm);
        }

        void Update()
        {
            if (Session == null || game == null) return;
            Session.Update();
            if (ScreenOpen && Session.State == RunState.Deploying) DismissScreen(); // a new run closes the last one's screen
            if (Session.PendingOffer.HasValue && !OfferOpen && Session.ClockRunning && game.Started && !game.Paused && !game.Busy)
                StartCoroutine(OfferMenu());
            UpdateExtraction();
            UpdateGlitch();
            UpdateHud();
        }

        // ---------- the extraction point ----------

        void OnExtractionOpened(ref ExtractionOpened e)
        {
            if (e.runId != Session.RunId || !game.InRealCity) return;
            PlaceMarker(game.OutdoorPosition); // inside a building, measure from its door
        }

        void PlaceMarker(Vector3 from)
        {
            RemoveMarker();
            var doors = game.Real.Doors;
            if (doors.Count == 0) return;
            // A tower's front door: validated open ground at street level (the bake keeps 8 m clear in front of it),
            // a few minutes' walk away. Never inside a building.
            int best = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i].position - from;
                d.y = 0f;
                float dist = d.magnitude;
                float score = Mathf.Abs(dist - PreferredDistance) + (dist < MinDistance ? 1000f : 0f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            var door = doors[best];
            ExtractionPoint = door.position + door.outward * 5f;
            marker = BuildMarker(ExtractionPoint);
            game.SetWaypoint(ExtractionPoint, "Extraction point", -1, sticky: true); // stays when he reaches it
        }

        void RemoveMarker()
        {
            if (marker != null) Destroy(marker);
            marker = null;
            if (game != null && game.ActiveWaypoint != null && game.ActiveWaypoint.label == "Extraction point") game.ClearWaypoint();
        }

        // A gold ring on the ground with a beam above it, in the glow material the bug beacons use.
        GameObject BuildMarker(Vector3 at)
        {
            var kit = new MeshKit();
            var glow = Gold.linear * 3f;
            const int segments = 28;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
                kit.Box(p + Vector3.up * 0.06f, new Vector3(Radius * 2f * Mathf.PI / segments * 0.8f, 0.12f, 0.22f),
                        Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            // The beam starts above head height, so it marks the spot from afar without hiding Repo Man in the ring.
            kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.3f, 120f, 0.3f), glow);
            var go = kit.Spawn("Extraction point", null, game.glowMaterial);
            go.transform.position = at;
            return go;
        }

        void UpdateExtraction()
        {
            Prompt = null;
            if (!Session.ClockRunning || !Session.ExtractionOpen || marker == null) return;
            // The ring pulses, and spins up while extracting.
            float pulse = 1f + 0.06f * Mathf.Sin(Time.time * (Session.State == RunState.Extracting ? 9f : 3f));
            marker.transform.localScale = new Vector3(pulse, 1f, pulse);

            var to = game.Player.transform.position - ExtractionPoint;
            bool inRing = !game.Inside && Mathf.Abs(to.y) < 4f && new Vector2(to.x, to.z).sqrMagnitude <= Radius * Radius;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool held = TestHold || (kb != null && kb.eKey.isPressed) || (pad != null && pad.buttonWest.isPressed);

            if (Session.State == RunState.Active)
            {
                if (!inRing || OfferOpen) return;
                Prompt = "Hold E  Extract: 20 seconds in the ring";
                if (held && !game.Busy && !game.Paused && !game.Player.Frozen) Session.ExtractStart();
            }
            else if (Session.State == RunState.Extracting)
            {
                if (!inRing || !held) { Session.ExtractCancel(); return; }
                Prompt = $"Extracting... {Mathf.CeilToInt(RunSession.HoldSeconds - Session.Hold)} s   Stay in the ring and keep holding E";
            }
        }

        // ---------- full memory: Replace or Leave ----------

        IEnumerator OfferMenu()
        {
            OfferOpen = true;
            var player = game.Player;
            bool wasFrozen = player.Frozen;
            player.Frozen = true;
            int selected = 0;
            yield return null; // the E that fixed the bug doesn't also pick an option
            while (Session.PendingOffer.HasValue && Session.ClockRunning)
            {
                var item = Session.PendingOffer.Value;
                var memory = Session.Memory;
                // Leave it, or replace one carried item that frees enough room.
                var options = new List<int> { -1 };
                for (int i = 0; i < memory.Count; i++) if (memory.CanReplace(i, item.weight)) options.Add(i);
                selected = Mathf.Clamp(selected, 0, options.Count - 1);
                var sb = new StringBuilder();
                sb.Append($"MEMORY FULL   {memory.Used}/{memory.Capacity} units\n");
                sb.Append($"{item.Name} ({item.weight}) from {item.repo}\n\n");
                for (int o = 0; o < options.Count; o++)
                {
                    sb.Append(o == selected ? ">  " : "    ");
                    if (options[o] < 0) sb.Append("Leave it");
                    else { var c = memory.Carried[options[o]]; sb.Append($"Replace {c.Name} ({c.weight}) from {c.repo}"); }
                    sb.Append('\n');
                }
                if (options.Count == 1) sb.Append("\nNothing you carry frees enough room for it.\n");
                sb.Append("\nW/S choose   E confirm");
                hud.SetScreen(sb.ToString());

                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if (kb != null)
                {
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) selected = Mathf.Min(options.Count - 1, selected + 1);
                }
                if (pad != null)
                {
                    if (pad.dpad.up.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (pad.dpad.down.wasPressedThisFrame) selected = Mathf.Min(options.Count - 1, selected + 1);
                }
                bool confirm = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                               (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
                if (confirm)
                {
                    int choice = options[selected];
                    string dropped = choice >= 0 ? memory.Carried[choice].Name : null;
                    Session.ResolveOffer(choice);
                    hud.Toast(choice < 0 ? $"Left the {item.Name}." : $"Dropped a {dropped} for the {item.Name}.   Memory {memory.Used}/{memory.Capacity}", 3f);
                }
                yield return null;
            }
            hud.SetScreen("");
            if (Session.ClockRunning) player.Frozen = wasFrozen;
            OfferOpen = false;
        }

        // ---------- the end of a run ----------

        void OnChanged(RunState state)
        {
            if (state == RunState.Success || state == RunState.Failed) StartCoroutine(ReturnHome());
        }

        IEnumerator ReturnHome()
        {
            var s = Session;
            var record = s.LastRecord;
            bool extracted = s.End == RunEnd.Extracted;
            string why = s.End == RunEnd.OutOfTime ? "out of time" : s.End == RunEnd.IntegrityLost ? "Integrity lost" : "you shifted back without extracting";
            LastReport = extracted
                ? $"EXTRACTED   {record?.message}\nRun time {Clock(s.Elapsed)} of {Clock(s.Length)}   Integrity {s.Integrity}   +{record?.score} score"
                : $"WORKING TREE DISCARDED: {why}\nBanked progress is safe.";
            // An abandoned run that carried nothing just gets a line; anything else gets the screen.
            bool screen = extracted || s.End != RunEnd.Abandoned || (record != null && (record.items.Count > 0 || record.repairs.Count > 0));
            RemoveMarker();
            Prompt = null;
            if (OfferOpen) { hud.SetScreen(""); OfferOpen = false; }
            SetGlitch(extracted ? 0f : 0.35f); // a last burst as the world rewrites him
            yield return game.ReturnToHub(screen ? "" : LastReport, 6f);
            SetGlitch(0f);
            s.Returned();
            if (screen) yield return ShowScreen(extracted ? CommitLog(record) : LossReport(record, why));
        }

        string CommitLog(RunRecord r)
        {
            var d = Store.Data;
            var sb = new StringBuilder();
            sb.Append("EXTRACTED\n\n");
            sb.Append($"commit {r.hash}  (HEAD -> main)\n");
            sb.Append("Author: Repo Man\n");
            sb.Append($"Date:   {r.when}\n\n");
            sb.Append($"      {r.message}\n\n");
            foreach (var line in Short(r.repairs, 4, "")) sb.Append($"      {Cut(line, 64)}\n");
            foreach (var line in Grouped(r.items)) sb.Append($"      + {Cut(line, 62)}\n");
            sb.Append($"\nRun {Clock(r.seconds)} of {Clock(r.length)}   Integrity {r.integrity}   +{r.score} score\n");
            sb.Append($"Banked: {Banked(d)}   Score {d.score:N0}   {d.extractions} extraction{(d.extractions == 1 ? "" : "s")}\n\n");
            sb.Append("E  Continue");
            return sb.ToString();
        }

        string LossReport(RunRecord r, string why)
        {
            var d = Store.Data;
            var sb = new StringBuilder();
            sb.Append($"WORKING TREE DISCARDED: {why}\n\n");
            sb.Append($"{r.city}, run #{r.runId}   {Clock(r.seconds)} of {Clock(r.length)}\n\n");
            if (r.items.Count == 0 && r.repairs.Count == 0) sb.Append("Nothing was carried.\n");
            else
            {
                sb.Append("Lost, uncommitted:\n");
                foreach (var line in Grouped(r.items)) sb.Append($"      - {Cut(line, 62)}\n");
                foreach (var line in Short(r.repairs, 3, "repair  ")) sb.Append($"      {Cut(line, 64)}\n");
            }
            sb.Append($"\nBanked progress is safe: {Banked(d)}, score {d.score:N0}.\n\n");
            sb.Append("E  Continue");
            return sb.ToString();
        }

        static string Banked(SaveData d)
        {
            var parts = new List<string>();
            for (int k = 0; k < Items.Kinds; k++)
                if (d.banked[k] > 0) parts.Add($"{d.banked[k]} {Items.Plural((ItemKind)k, d.banked[k])}");
            return parts.Count == 0 ? "nothing yet" : string.Join(", ", parts);
        }

        static string Cut(string text, int max) => text.Length <= max ? text : text.Substring(0, max - 3) + "...";

        // Up to four items one per line; more than that, one line per kind ("5 x Commit Fragment (2)").
        static List<string> Grouped(List<string> items)
        {
            if (items.Count <= 4) return items;
            var order = new List<string>();
            var counts = new Dictionary<string, int>();
            foreach (var line in items)
            {
                int cut = line.IndexOf("   ", System.StringComparison.Ordinal);
                string kind = cut > 0 ? line.Substring(0, cut) : line;
                if (!counts.ContainsKey(kind)) { counts[kind] = 0; order.Add(kind); }
                counts[kind]++;
            }
            var lines = new List<string>();
            foreach (var kind in order) lines.Add($"{counts[kind]} x {kind}");
            return lines;
        }

        // The first few lines, then "and N more".
        static List<string> Short(List<string> lines, int max, string prefix)
        {
            var shown = new List<string>();
            for (int i = 0; i < lines.Count && i < max; i++) shown.Add(prefix + lines[i]);
            string what = prefix.Trim();
            if (lines.Count > max) shown.Add($"and {lines.Count - max} more{(what.Length > 0 ? $" {what}s" : "")}");
            return shown;
        }

        IEnumerator ShowScreen(string text)
        {
            ScreenOpen = true;
            dismissRequested = false;
            var player = game.Player;
            player.Frozen = true;
            hud.SetScreen(text);
            yield return null;
            while (ScreenOpen && !dismissRequested)
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                    (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame))) break;
                yield return null;
            }
            hud.SetScreen("");
            ScreenOpen = false;
            yield return null; // the E that closed it doesn't also press something
            if (!Session.InRun && !game.Busy && !game.Paused) player.Frozen = false;
        }

        /// <summary>Closes the commit or failure screen (E does the same).</summary>
        public void DismissScreen()
        {
            if (!ScreenOpen) return;
            dismissRequested = true;
            hud.SetScreen("");
        }

        // ---------- corruption stages ----------

        void OnStageChanged(ref StageChanged e)
        {
            if (e.runId != Session.RunId) return;
            string left = Clock(Session.Remaining);
            hud.Toast(e.stage switch
            {
                1 => $"Network degradation: the city is starting to glitch.\n{left} left.",
                2 => $"Critical overwrite: get to the extraction point.\n{left} left.",
                _ => $"Final window: extract now or lose everything.\n{left} left.",
            }, 4f);
        }

        // Short glitch bursts, more often in each later stage (none in the stable window).
        void UpdateGlitch()
        {
            if (glitch == null || !Session.ClockRunning) return;
            int stage = Session.Stage;
            if (stage == 0) { SetGlitch(0f); return; }
            if (Time.time >= nextPulse)
            {
                pulseUntil = Time.time + Random.Range(0.15f, 0.45f);
                nextPulse = Time.time + (stage == 1 ? Random.Range(9f, 14f) : stage == 2 ? Random.Range(5f, 8f) : Random.Range(2f, 4f));
            }
            SetGlitch(Time.time < pulseUntil ? 0.12f * stage : 0f);
        }

        void SetGlitch(float amount)
        {
            if (glitch == null) return;
            glitch.ScanLineJitter = amount;
            glitch.ColorDrift = amount * 0.8f;
            glitch.HorizontalShake = amount * 0.15f;
        }

        // ---------- HUD ----------

        void UpdateHud()
        {
            var s = Session;
            if (!game.Started || game.Paused || !s.ClockRunning)
            {
                hud.SetRun("", Calm);
                return;
            }
            string objective;
            if (s.State == RunState.Extracting) objective = $"EXTRACTING   {Mathf.CeilToInt(RunSession.HoldSeconds - s.Hold)} s";
            else if (!s.ExtractionOpen) objective = $"Fix a bug in a {s.City} repo to open the extraction point";
            else if (marker != null)
            {
                var d = ExtractionPoint - game.OutdoorPosition;
                d.y = 0f;
                objective = $"Extraction open: {d.magnitude:N0} m (gold marker)";
            }
            else objective = "Extraction open";
            var color = s.Remaining <= 60f ? Danger : s.Stage >= 2 ? Warning : Calm;
            var memory = s.Memory;
            string carried = memory.Count == 0 ? "" : $": {MemoryInventory.Describe(memory.Carried)}";
            hud.SetRun($"{(s.Drill ? "DRILL" : "RUN")}  {Clock(s.Remaining)}   {s.City}\n{RunSession.StageNames[s.Stage]}   Integrity {s.Integrity}\n" +
                       $"Memory {memory.Used}/{memory.Capacity}{carried}\n{objective}", color);
        }

        /// <summary>The run's clock, as m:ss.</summary>
        public static string Clock(float seconds)
        {
            int t = Mathf.Max(0, Mathf.CeilToInt(seconds));
            return $"{t / 60}:{t % 60:00}";
        }

        // ---------- the browser ----------

        // On the web, losing focus (another tab, another window) during a run opens the pause menu, so the run never
        // goes on without the player. The clock is scaled time, so it stops while paused. Not in the editor, where
        // the smoke test runs with the editor in the background.
        void OnApplicationFocus(bool focus)
        {
            if (!focus && !Application.isEditor && Session != null && Session.ClockRunning && game != null && !game.Paused) game.SetPaused(true);
        }
    }
}
