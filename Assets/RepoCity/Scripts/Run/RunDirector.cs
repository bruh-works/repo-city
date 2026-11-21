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

        /// <summary>The Dispatch terminal's city menu is up.</summary>
        public bool DispatchOpen { get; private set; }
        /// <summary>Any run menu or screen is up (the game holds Esc and the map back while one is).</summary>
        public bool MenuOpen => DispatchOpen || OfferOpen || ScreenOpen;
        /// <summary>Where Repo Man stands to use the Dispatch terminal, on the plaza.</summary>
        public Vector3 DispatchSpot { get; private set; }
        /// <summary>Red beacons up on this run's open contracts.</summary>
        public int BeaconCount => beacons.Count;
        /// <summary>The corruption hazards of the run under way.</summary>
        public CorruptionField Field { get; private set; }
        /// <summary>How strongly the Integrity look (URP effects in Resources/IntegrityProfile) is on, 0 to 1.</summary>
        public float IntegrityLook => integrityVolume != null ? integrityVolume.weight : 0f;

        UnityEngine.Rendering.Volume integrityVolume;
        float skinShown = 1f;
        bool wasHurting;
        float hurtToastAt = -100f;
        static readonly int IntegrityId = Shader.PropertyToID("_Integrity");

        RepoCityGame game;
        GameHud hud;
        GameObject marker, terminal, terminalLabel;
        KinoGlitch.AnalogGlitchController glitch;
        float nextPulse, pulseUntil;
        bool dismissRequested;
        string dispatchChoice;
        readonly Dictionary<string, GameObject> beacons = new Dictionary<string, GameObject>();
        readonly Dictionary<string, Vector3> contractDoors = new Dictionary<string, Vector3>();
        Dictionary<string, int> repoIndex;
        static readonly Color Red = new Color(0.973f, 0.318f, 0.286f);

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
            Session.Bus.SubscribeTo<RunStarted>(OnRunStarted);
            Session.Bus.SubscribeTo<ContractCompleted>(OnContractCompleted);
            var cam = Camera.main;
            if (cam != null) glitch = cam.GetComponent<KinoGlitch.AnalogGlitchController>();
            if (store.LoadNote.Length > 0) Debug.LogWarning($"Repo City: {store.LoadNote}");
            BuildTerminal();
            Field = gameObject.AddComponent<CorruptionField>();
            Field.Init(game, this);
            // The Integrity look: URP's own vignette, desaturation, color fringes and grain, stronger as Integrity falls.
            var profile = Resources.Load<UnityEngine.Rendering.VolumeProfile>("IntegrityProfile");
            if (profile != null)
            {
                integrityVolume = new GameObject("Integrity volume").AddComponent<UnityEngine.Rendering.Volume>();
                integrityVolume.isGlobal = true;
                integrityVolume.priority = 50f;
                integrityVolume.weight = 0f;
                integrityVolume.sharedProfile = profile;
            }
        }

        /// <summary>Where Repo Man is headed: the extraction point once it's open, else the nearest contract's door.</summary>
        public Vector3 ObjectivePosition(out bool has)
        {
            has = true;
            if (Session.ExtractionOpen && marker != null) return ExtractionPoint;
            if (NextContract(out var at) != null) return at;
            has = false;
            return game.OutdoorPosition;
        }

        int RepoIndex(string id)
        {
            if (repoIndex == null)
            {
                repoIndex = new Dictionary<string, int>();
                var repos = game.city.City.repos;
                for (int i = 0; i < repos.Length; i++) repoIndex[repos[i].id] = i;
            }
            return repoIndex.TryGetValue(id, out int ri) ? ri : -1;
        }

        // ---------- contracts ----------

        // A contract's tower door in the real city Repo Man is in, if it has one and the repo still has an open bug.
        bool ContractDoor(ContractDef def, out CityDoors.Door door)
        {
            door = default;
            int ri = RepoIndex(def.repo);
            return ri >= 0 && game.city.Bugs.Remaining(ri) > 0 && game.Real.TryDoor(ri, out door);
        }

        /// <summary>
        /// This run's contracts in the real city just built: one for the drill, up to three otherwise, among repos with
        /// a tower here and an open bug left; nearest to "from" first when given (a deploy through a repo's own table).
        /// </summary>
        public List<ContractDef> PickContracts(Vector3? from)
        {
            int count = Session.Drill ? ContractBook.DrillContracts : ContractBook.RunContracts;
            return ContractBook.Pick(game.Real.Manifest.slug, count, def => ContractDoor(def, out var door) ? door.position : (Vector3?)null, from);
        }

        /// <summary>
        /// Where a run from the Dispatch terminal comes out: a tower door about 220 m from the first contract's, so
        /// there's a short walk to it (never a contract's own door). With no contract, the first tower.
        /// </summary>
        public CityDoors.Door PickArrival(List<ContractDef> contracts)
        {
            var doors = game.Real.Doors;
            if (contracts == null || contracts.Count == 0 || !ContractDoor(contracts[0], out var target)) return doors[0];
            var taken = new HashSet<int>();
            foreach (var def in contracts) taken.Add(RepoIndex(def.repo));
            int best = 0;
            float bestScore = float.MaxValue;
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i].position - target.position;
                d.y = 0f;
                float dist = d.magnitude;
                float score = Mathf.Abs(dist - 220f) + (dist < 120f ? 1000f : 0f) + (taken.Contains(doors[i].repoIndex) ? 5000f : 0f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return doors[best];
        }

        // The run is under way: a red beacon on each contract's tower, and the waypoint on the nearest one.
        void OnRunStarted(ref RunStarted e)
        {
            RemoveBeacons();
            Field.Clear();
            if (e.runId != Session.RunId || !game.InRealCity) return;
            Field.KeepClear(game.Player.transform.position, 8f); // where he came out
            foreach (var contract in Session.Contracts)
                if (ContractDoor(contract.Def, out var door))
                {
                    contractDoors[contract.Def.id] = door.position;
                    beacons[contract.Def.id] = BuildBeacon(door);
                    Field.KeepClear(door.position, 6f); // the way in stays open
                }
            var next = NextContract(out var at);
            if (next != null) game.SetWaypoint(at, $"Contract: {next.Def.repo}", RepoIndex(next.Def.repo));
        }

        void OnContractCompleted(ref ContractCompleted e)
        {
            if (e.runId != Session.RunId) return;
            if (beacons.TryGetValue(e.contractId, out var beacon)) { Destroy(beacon); beacons.Remove(e.contractId); }
        }

        /// <summary>The nearest contract not done yet, and its door.</summary>
        ContractInstance NextContract(out Vector3 door)
        {
            ContractInstance best = null;
            door = default;
            float bestDist = float.MaxValue;
            var from = game.OutdoorPosition;
            foreach (var contract in Session.Contracts)
            {
                if (contract.Complete || !contractDoors.TryGetValue(contract.Def.id, out var at)) continue;
                var d = at - from;
                d.y = 0f;
                if (d.sqrMagnitude < bestDist) { bestDist = d.sqrMagnitude; best = contract; door = at; }
            }
            return best;
        }

        // A red beam rising in front of a contract's tower door (the bug color), from above head height.
        GameObject BuildBeacon(CityDoors.Door door)
        {
            var kit = new MeshKit();
            var glow = Red.linear * 3f;
            kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.35f, 120f, 0.35f), glow);
            kit.Box(new Vector3(0f, 0.06f, 0f), new Vector3(2.4f, 0.12f, 2.4f), Quaternion.Euler(0f, 45f, 0f), glow);
            var go = kit.Spawn("Contract beacon", null, game.glowMaterial);
            go.transform.position = door.position + door.outward * 2.5f;
            return go;
        }

        void RemoveBeacons()
        {
            foreach (var beacon in beacons.Values) if (beacon != null) Destroy(beacon);
            beacons.Clear();
            contractDoors.Clear();
        }

        // ---------- the Dispatch terminal (the brief's P0 hub terminal) ----------

        // A console on the plaza, a few steps ahead and to the left of where a new game starts, facing that spot.
        void BuildTerminal()
        {
            var spawn = game.PlazaSpawn;
            var at = new Vector3(spawn.x - 5.5f, 0f, spawn.z + 6f);
            var toSpawn = spawn - at;
            toSpawn.y = 0f;
            var kit = new MeshKit();
            var body = new Color(0.03f, 0.16f, 0.12f);
            var edge = new Color(0.2f, 1.3f, 0.8f);
            var screen = new Color(0.25f, 1.6f, 1.1f);
            kit.Box(new Vector3(0f, 0.5f, 0f), new Vector3(1.8f, 1.0f, 0.7f), body);
            kit.Box(new Vector3(0f, 1.02f, 0f), new Vector3(1.9f, 0.05f, 0.8f), edge);
            kit.Box(new Vector3(0f, 1.75f, -0.12f), new Vector3(1.7f, 1.05f, 0.08f), Quaternion.Euler(-12f, 0f, 0f), body);
            kit.Box(new Vector3(0f, 1.75f, -0.07f), new Vector3(1.5f, 0.85f, 0.04f), Quaternion.Euler(-12f, 0f, 0f), screen);
            kit.Box(new Vector3(-0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            kit.Box(new Vector3(0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            terminal = kit.Spawn("Dispatch terminal", null, game.glowMaterial);
            terminal.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-toSpawn.normalized));
            terminal.AddComponent<BoxCollider>(); // solid: Repo Man stands at it, not in it
            var label = InteriorBuilder.Label(terminal.transform, "DISPATCH", new Vector3(0f, 2.75f, 0f), Quaternion.identity, 0.42f,
                                              new Color(0.62f, 1f, 0.75f), TextAnchor.MiddleCenter);
            label.gameObject.AddComponent<FaceCamera>();
            terminalLabel = label.gameObject;
            DispatchSpot = at + toSpawn.normalized * 1.4f;
        }

        /// <summary>The terminal's prompt, for RepoCityGame: in Repo City, between runs, standing at the terminal.</summary>
        public Interaction DispatchInteraction(Vector3 position)
        {
            if (terminal == null || game.InRealCity || game.Inside || Session.InRun || MenuOpen) return null;
            var d = position - DispatchSpot;
            d.y = 0f;
            if (d.sqrMagnitude > 2.2f * 2.2f) return null;
            return new Interaction { prompt = "E  Dispatch: choose a real city to deploy to", run = () => StartCoroutine(DispatchMenu()) };
        }

        /// <summary>For tests: pick this city in the open Dispatch menu, as if chosen and confirmed.</summary>
        public void DispatchChoose(string slug) => dispatchChoice = slug;

        IEnumerator DispatchMenu()
        {
            var cities = game.Real.Index?.cities;
            if (cities == null || cities.Length == 0) { hud.Toast("No real city is baked yet.", 3f); yield break; }
            DispatchOpen = true;
            if (terminalLabel != null) terminalLabel.SetActive(false); // its glowing sign would show through the menu
            var player = game.Player;
            player.Frozen = true;
            bool drill = Session.Extractions == 0;
            // The drill's recommended city (Toronto) first, then the cities with the most contracts.
            var list = new List<RealCityEntry>(cities);
            int Contracts(RealCityEntry c) => ContractBook.For(c.slug)?.contracts.Length ?? 0;
            list.Sort((a, b) =>
            {
                int pa = drill && a.slug == "toronto" ? 1 : 0, pb = drill && b.slug == "toronto" ? 1 : 0;
                return pa != pb ? pb.CompareTo(pa) : Contracts(b).CompareTo(Contracts(a));
            });
            int selected = 0;
            RealCityEntry chosen = null;
            yield return null; // the E that opened it doesn't also deploy
            while (DispatchOpen)
            {
                var sb = new StringBuilder();
                sb.Append("DISPATCH\n");
                sb.Append(drill ? "Next run: a 6:00 drill with 1 contract (your first extraction ends the drills)\n"
                                : "Next run: 12:00 with up to 3 contracts\n");
                var d = Store.Data;
                sb.Append($"Banked: {Banked(d)}   Score {d.score:N0}   {d.extractions} extraction{(d.extractions == 1 ? "" : "s")}\n\n");
                for (int i = 0; i < list.Count; i++)
                {
                    int n = Contracts(list[i]);
                    sb.Append(i == selected ? ">  " : "    ");
                    sb.Append($"{list[i].name}  ({n} contract{(n == 1 ? "" : "s")})");
                    if (drill && list[i].slug == "toronto") sb.Append("   recommended for the drill");
                    if (n == 0) sb.Append("   nothing to repair: the exit opens on arrival");
                    sb.Append('\n');
                }
                var pick = ContractBook.For(list[selected].slug);
                if (pick != null && pick.contracts.Length > 0)
                {
                    sb.Append($"\n{list[selected].name}: ");
                    for (int i = 0; i < pick.contracts.Length && i < 3; i++) sb.Append((i > 0 ? ", " : "") + pick.contracts[i].repo);
                    sb.Append(pick.contracts.Length > 3 ? ", ..." : "");
                    sb.Append("\nEach repair: a Commit Fragment (2 units), uncommitted until you extract.");
                }
                sb.Append("\n\nW/S choose   E deploy   Esc cancel");
                hud.SetScreen(sb.ToString());

                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if (kb != null)
                {
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) selected = Mathf.Min(list.Count - 1, selected + 1);
                }
                if (pad != null)
                {
                    if (pad.dpad.up.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (pad.dpad.down.wasPressedThisFrame) selected = Mathf.Min(list.Count - 1, selected + 1);
                }
                if (dispatchChoice != null)
                {
                    chosen = list.Find(c => c.slug == dispatchChoice);
                    dispatchChoice = null;
                    break;
                }
                if ((kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                    (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame)))
                {
                    chosen = list[selected];
                    break;
                }
                if ((kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame)) break;
                yield return null;
            }
            hud.SetScreen("");
            DispatchOpen = false;
            if (terminalLabel != null) terminalLabel.SetActive(true);
            yield return null; // the key that closed it doesn't also do something else
            if (chosen != null) game.StartCoroutine(game.Deploy(chosen));
            else player.Frozen = false;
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
            RemoveBeacons();
            Field.Clear();
            SetGlitch(0f);
            Prompt = null;
            ScreenOpen = OfferOpen = DispatchOpen = false;
            if (terminalLabel != null) terminalLabel.SetActive(true);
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
            UpdateIntegrity();
            UpdateGlitch();
            UpdateHud();
        }

        // Integrity on screen: Repo Man's code skin decompiles from the feet up (CodeSkin's _Integrity), the Integrity
        // look comes in as it falls, and flares while a dome is hurting him (with a warning, now and then). Damage shows
        // at once; once he's extracted, or home after a failed run, his code recompiles over about a second.
        void UpdateIntegrity()
        {
            var s = Session;
            bool showing = s.ClockRunning || (s.State == RunState.Failed && game.InRealCity);
            float integrity = showing ? s.IntegrityExact / RunSession.FullIntegrity : 1f;
            skinShown = integrity < skinShown ? integrity : Mathf.MoveTowards(skinShown, integrity, Time.unscaledDeltaTime * 0.8f);
            var skin = game.Player != null && game.Player.character != null && game.Player.character.Body != null ? game.Player.character.Body.sharedMaterial : null;
            if (skin != null && skin.HasProperty(IntegrityId) && !Mathf.Approximately(skin.GetFloat(IntegrityId), skinShown)) skin.SetFloat(IntegrityId, skinShown);
            if (integrityVolume != null)
            {
                float target = s.ClockRunning ? (1f - integrity) * 0.85f : 0f;
                if (Field.Hurting) target = Mathf.Max(target, 0.6f);
                integrityVolume.weight = Mathf.MoveTowards(integrityVolume.weight, target, Time.unscaledDeltaTime * 2.5f);
            }
            if (Field.Hurting && !wasHurting && Time.time - hurtToastAt > 6f)
            {
                hurtToastAt = Time.time;
                hud.Toast("Corruption! It's eating your Integrity: get out of the red dome.", 2.5f);
            }
            wasHurting = Field.Hurting;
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
            Field.KeepClear(ExtractionPoint, Radius + 4f); // no dome ever covers the way out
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
            bool mapOpen = game.Map != null && game.Map.IsOpen; // E typed in the map's search box isn't a hold
            bool held = TestHold || (!mapOpen && ((kb != null && kb.eKey.isPressed) || (pad != null && pad.buttonWest.isPressed)));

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
            string why = s.End == RunEnd.OutOfTime ? "out of time" : s.End == RunEnd.IntegrityLost ? "decompiled, Integrity lost" : "you shifted back without extracting";
            LastReport = extracted
                ? $"EXTRACTED   {record?.message}\nRun time {Clock(s.Elapsed)} of {Clock(s.Length)}   Integrity {s.Integrity}   +{record?.score} score"
                : $"WORKING TREE DISCARDED: {why}\nBanked progress is safe.";
            // An abandoned run that carried nothing just gets a line; anything else gets the screen.
            bool screen = extracted || s.End != RunEnd.Abandoned || (record != null && (record.items.Count > 0 || record.repairs.Count > 0));
            RemoveMarker();
            RemoveBeacons();
            Field.Clear();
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
            float amount = 0f;
            if (stage > 0)
            {
                if (Time.time >= nextPulse)
                {
                    pulseUntil = Time.time + Random.Range(0.15f, 0.45f);
                    nextPulse = Time.time + (stage == 1 ? Random.Range(9f, 14f) : stage == 2 ? Random.Range(5f, 8f) : Random.Range(2f, 4f));
                }
                if (Time.time < pulseUntil) amount = 0.12f * stage;
            }
            // Inside a dome the picture jitters, with a sharper tear every 0.6 s: the hits.
            if (Field.Hurting) amount = Mathf.Max(amount, Mathf.Repeat(Time.time, 0.6f) < 0.1f ? 0.2f : 0.05f);
            SetGlitch(amount);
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
            int openContracts = s.Contracts.Count - s.ContractsDone;
            if (s.State == RunState.Extracting) objective = $"EXTRACTING   {Mathf.CeilToInt(RunSession.HoldSeconds - s.Hold)} s";
            else if (!s.ExtractionOpen)
            {
                var next = NextContract(out var at);
                var d = at - game.OutdoorPosition;
                d.y = 0f;
                objective = next != null ? $"Contract: {ContractBook.Describe(next.Def)} ({d.magnitude:N0} m, red beacon)"
                                         : $"Fix a contract's bug in {s.City} to open the extraction point";
            }
            else if (marker != null)
            {
                var d = ExtractionPoint - game.OutdoorPosition;
                d.y = 0f;
                objective = $"Extraction open: {d.magnitude:N0} m (gold marker)" +
                            (openContracts > 0 ? $"   {openContracts} more contract{(openContracts == 1 ? "" : "s")} for more memory" : "");
            }
            else objective = "Extraction open";
            var color = s.Remaining <= 60f || s.Integrity <= 30 ? Danger : s.Stage >= 2 || s.Integrity <= 60 ? Warning : Calm;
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
