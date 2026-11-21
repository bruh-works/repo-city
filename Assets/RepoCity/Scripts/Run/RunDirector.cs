using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>
    /// Runs the Extraction Protocol inside the existing game: ticks the RunSession, shows the run on the HUD (clock,
    /// stage, Integrity, objective), puts the extraction point in the city when the first repair opens it, handles
    /// the 20-second hold, glitches the screen as the run's stages pass (keijiro/KinoGlitchURP), and brings Repo Man
    /// home when the run succeeds or fails. RepoCityGame starts and abandons runs through the shift.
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
        /// <summary>The hold prompt, for RepoCityGame to show when nothing else is offered.</summary>
        public string Prompt { get; private set; }
        public Vector3 ExtractionPoint { get; private set; }
        public bool MarkerShown => marker != null;
        /// <summary>The last run's report, as shown when Repo Man got home.</summary>
        public string LastReport { get; private set; } = "";
        /// <summary>For tests: act as if E is held down.</summary>
        public bool TestHold { get; set; }

        RepoCityGame game;
        GameHud hud;
        GameObject marker;
        KinoGlitch.AnalogGlitchController glitch;
        float nextPulse, pulseUntil;

        public void Init(RepoCityGame owner, GameHud gameHud)
        {
            game = owner;
            hud = gameHud;
            Session = new RunSession();
            Session.Changed += OnChanged;
            Session.Bus.SubscribeTo<ExtractionOpened>(OnExtractionOpened);
            Session.Bus.SubscribeTo<StageChanged>(OnStageChanged);
            var cam = Camera.main;
            if (cam != null) glitch = cam.GetComponent<KinoGlitch.AnalogGlitchController>();
        }

        void OnDestroy() => Session?.Dispose();

        /// <summary>Back to Title: no run, no marker, no glitch.</summary>
        public void ResetRun()
        {
            StopAllCoroutines();
            Session.Reset();
            RemoveMarker();
            SetGlitch(0f);
            Prompt = null;
            hud.SetRun("", Calm);
        }

        void Update()
        {
            if (Session == null || game == null) return;
            Session.Update();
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
                if (!inRing) return;
                Prompt = "Hold E  Extract: 20 seconds in the ring";
                if (held && !game.Busy && !game.Paused && !game.Player.Frozen) Session.ExtractStart();
            }
            else if (Session.State == RunState.Extracting)
            {
                if (!inRing || !held) { Session.ExtractCancel(); return; }
                Prompt = $"Extracting... {Mathf.CeilToInt(RunSession.HoldSeconds - Session.Hold)} s   Stay in the ring and keep holding E";
            }
        }

        // ---------- the end of a run ----------

        void OnChanged(RunState state)
        {
            if (state == RunState.Success || state == RunState.Failed) StartCoroutine(ReturnHome());
        }

        IEnumerator ReturnHome()
        {
            var s = Session;
            string city = s.City;
            string slug = city.ToLowerInvariant().Replace(' ', '-').Replace(".", "");
            string clock = $"{Clock(s.Elapsed)} of {Clock(s.Length)}";
            string report;
            if (s.End == RunEnd.Extracted)
            {
                string fixes = s.Repairs == 0 ? "extracted with nothing to commit" : $"stabilized {s.Repairs} repositor{(s.Repairs == 1 ? "y" : "ies")}";
                report = $"EXTRACTED   fix({slug}): {fixes}\nRun time {clock}   Integrity {s.Integrity}   {s.Repairs} repair{(s.Repairs == 1 ? "" : "s")} committed";
            }
            else
            {
                string why = s.End == RunEnd.OutOfTime ? "out of time" : s.End == RunEnd.IntegrityLost ? "Integrity lost" : "you shifted back without extracting";
                report = $"WORKING TREE DISCARDED: {why}\n" +
                         (s.Repairs > 0 ? $"{s.Repairs} uncommitted repair{(s.Repairs == 1 ? "" : "s")} in {city} lost. " : "") + "Banked progress is safe.";
            }
            LastReport = report;
            RemoveMarker();
            Prompt = null;
            SetGlitch(s.End == RunEnd.Extracted ? 0f : 0.35f); // a last burst as the world rewrites him
            yield return game.ReturnToHub(report, 7f);
            SetGlitch(0f);
            Session.Returned();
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
            if (!game.Started || game.Paused || !s.InRun || s.State == RunState.Deploying)
            {
                hud.SetRun("", Calm);
                return;
            }
            if (s.State == RunState.Success || s.State == RunState.Failed) { hud.SetRun("", Calm); return; }
            string objective;
            if (s.State == RunState.Extracting) objective = $"EXTRACTING   {Mathf.CeilToInt(RunSession.HoldSeconds - s.Hold)} s";
            else if (!s.ExtractionOpen) objective = $"Fix a bug in a {s.City} repo to open the extraction point";
            else if (marker != null)
            {
                var d = ExtractionPoint - game.OutdoorPosition;
                d.y = 0f;
                objective = $"Extraction open: {d.magnitude:N0} m (gold marker)" + (s.Repairs > 0 ? $"   {s.Repairs} uncommitted repair{(s.Repairs == 1 ? "" : "s")}" : "");
            }
            else objective = "Extraction open";
            var color = s.Remaining <= 60f ? Danger : s.Stage >= 2 ? Warning : Calm;
            hud.SetRun($"{(s.Drill ? "DRILL" : "RUN")}  {Clock(s.Remaining)}   {s.City}\n{RunSession.StageNames[s.Stage]}   Integrity {s.Integrity}\n{objective}", color);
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
