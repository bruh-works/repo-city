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
    /// commit (or what was lost). RepoCityGame starts and abandons runs through the shift. Story missions
    /// (Missions.cs) add their briefings, objectives, lines and debriefs. The hub's terminals are in
    /// RunDirector.Dispatch.cs; the uplinks, report pages and losing signal in RunDirector.Exits.cs.
    /// </summary>
    public partial class RunDirector : MonoBehaviour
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
        public bool MarkerShown => exits.Count > 0;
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
        public bool MenuOpen => DispatchOpen || OfferOpen || ScreenOpen || UpgradeOpen || ArchiveOpen || PuzzleOpen || Arcade.StreakfallMachine.IsOpen;
        /// <summary>Mission 3's merge console (Lights Out), on the HUD.</summary>
        public LightsOutConsole Console { get; private set; }
        public bool PuzzleOpen => (Console != null && Console.IsOpen) || (Pipes != null && Pipes.IsOpen);
        /// <summary>Mission 5's link console (rotating pipes), on the HUD.</summary>
        public PipesConsole Pipes { get; private set; }
        /// <summary>Bad merges this run (a start over, or walking away from the console): each one sends Overwriters.</summary>
        public int Alarms { get; private set; }
        /// <summary>The story line ids said this run, oldest first (for tests).</summary>
        public readonly List<string> Said = new List<string>();
        /// <summary>Where Repo Man stands to use the Dispatch terminal, on the plaza.</summary>
        public Vector3 DispatchSpot { get; private set; }
        /// <summary>Red beacons up on this run's open contracts.</summary>
        public int BeaconCount => beacons.Count;
        /// <summary>The corruption hazards of the run under way.</summary>
        public CorruptionField Field { get; private set; }
        /// <summary>How strongly the Integrity look (URP effects in Resources/IntegrityProfile) is on, 0 to 1.</summary>
        public float IntegrityLook => integrityVolume != null ? integrityVolume.weight : 0f;

        /// <summary>The mission's Overwriters (free roam has none).</summary>
        public OverwriterSquad Squad { get; private set; }
        public const float RevertCooldown = 30f, PatchHeal = 40f, PushDomeAfter = 8f;
        /// <summary>Seconds until the Revert pulse is ready again (0: ready).</summary>
        public float RevertWait => Mathf.Max(0f, revertReady - Time.time);
        /// <summary>Items knocked out of his memory onto the street, waiting to be picked up.</summary>
        public int DroppedCount => dropped.Count;
        public string LastLine { get; private set; } = "";
        public int RepoManLayer { get; private set; }

        class Dropped { public MemoryItem item; public GameObject marker; public Vector3 at; }
        readonly List<Dropped> dropped = new List<Dropped>();
        float revertReady, flashUntil, flashLength = 1f, pushLockUntil;
        bool pushDome;
        readonly Dictionary<string, float> lastSaid = new Dictionary<string, float>();

        UnityEngine.Rendering.Volume integrityVolume;
        float skinShown = 1f;
        bool wasHurting;
        float hurtToastAt = -100f;
        static readonly int IntegrityId = Shader.PropertyToID("_Integrity");

        RepoCityGame game;
        GameHud hud;
        GameObject terminal, terminalLabel;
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
            if (hud.Wheel != null)
            {
                // A tool picked on the tool circle: as F and R.
                hud.Wheel.onRevert = () => Revert();
                hud.Wheel.onPatch = () => UsePatch();
            }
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
            BuildUpgradeTerminal();
            BuildArchiveTerminal();
            RefreshTerminals();
            Field = gameObject.AddComponent<CorruptionField>();
            Field.Init(game, this);
            Field.Spawned += OnDomeSpawned;
            Console = LightsOutConsole.Create(hud);
            Pipes = PipesConsole.Create(hud);
            edges = EdgeMarkers.Create(hud);
            // Repo Man stands on his own layer, the one the Overwriters' sight looks for (Set Up City Scene names it).
            RepoManLayer = LayerMask.NameToLayer("Repo Man");
            if (RepoManLayer < 0) RepoManLayer = 2; // Ignore Raycast, if the project's layer is missing
            Squad = gameObject.AddComponent<OverwriterSquad>();
            Squad.Init(game, this, RepoManLayer);
            Squad.HitRepoMan += OnOverwriterHit;
            Squad.Noticing += _ => Say("ow.suspicious", 3f, 12f, () => Session.ClockRunning && Watched(true));
            Squad.Spotting += OnSpotted;
            Squad.Losing += _ => Say("ow.lost", 2.5f, 10f, () => Session.ClockRunning && !Watched(false));
            Squad.Waiting += _ => Say("ow.door", 3.5f, 15f, () => Session.ClockRunning && game.Inside);
            if (game.Comm != null) game.Comm.Spoke += OnSpoke; // the Logbook keeps every line he says
            CommBox.Where = WhereNow; // for the timing audit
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
            if (Session.ExtractionOpen && exits.Count > 0) return NearestOpenExit(game.OutdoorPosition, out _)?.at ?? ExtractionPoint;
            if (Session.PagesNeeded > 0 && NearestPage(out _) is Page page) return page.at;
            if (shardMarker != null) return shardAt;
            if (NextContract(out var at) != null) return at;
            has = false;
            return game.OutdoorPosition;
        }

        // An Overwriter has noticed him (suspicious: or chasing), or is chasing him.
        bool Watched(bool suspiciousToo)
        {
            foreach (var a in Squad.Agents)
                if (a != null && (a.Current == Overwriter.State.Chase || (suspiciousToo && a.Current == Overwriter.State.Suspicious))) return true;
            return false;
        }

        /// <summary>Where the game is, for the timing audit: a mission and its city, a contract run, free roam, the plaza.</summary>
        public string WhereNow()
        {
            var s = Session;
            string city = game != null && game.InRealCity ? game.Real.Manifest?.slug ?? "" : "";
            if (s != null && s.InRun) return s.Mission != null ? $"{s.Mission.id} {city}" : $"run {city}";
            return city.Length > 0 ? $"free {city}" : "hub";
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
        /// This run's contracts in the real city just built: as many as a story mission says, one for the drill, up to three
        /// otherwise, among repos with
        /// a tower here and an open bug left; nearest to "from" first when given (a deploy through a repo's own table).
        /// </summary>
        public List<ContractDef> PickContracts(Vector3? from)
        {
            var mission = Session.Mission;
            int count = mission != null ? mission.contracts : Session.Drill ? ContractBook.DrillContracts : ContractBook.RunContracts;
            // Only contracts whose tower door he can walk to from the streets.
            return ContractBook.Pick(game.Real.Manifest.slug, count, def => ContractDoor(def, out var door) && DoorReachable(door) ? door.position : (Vector3?)null, from);
        }

        /// <summary>
        /// Where a run from the Dispatch terminal comes out: a tower door about 220 m from the first contract's, so
        /// there's a short walk to it (never a contract's own door). With no contract, the first tower.
        /// </summary>
        public CityDoors.Door PickArrival(List<ContractDef> contracts)
        {
            var doors = game.Real.Doors;
            Vector3 target;
            float want, tooClose;
            if (contracts != null && contracts.Count > 0 && ContractDoor(contracts[0], out var first)) { target = first.position; want = 220f; tooClose = 120f; }
            // A mission whose objective is a landmark (mission 6's mast, 7's shard, 8's tower): a walk from it, never at it.
            // (The first tower is the city's most-starred repo, and in D.C. and Sydney that's the objective's own.)
            else if (MissionPlace(out var place)) { target = place; want = 380f; tooClose = 200f; }
            else return Accessible(doors[0]);
            var taken = new HashSet<int>();
            if (contracts != null) foreach (var def in contracts) taken.Add(RepoIndex(def.repo));
            var order = new List<int>();
            var score = new float[doors.Count];
            for (int i = 0; i < doors.Count; i++)
            {
                var d = doors[i].position - target;
                d.y = 0f;
                float dist = d.magnitude;
                score[i] = Mathf.Abs(dist - want) + (dist < tooClose ? 1000f : 0f) + (taken.Contains(doors[i].repoIndex) ? 5000f : 0f);
                order.Add(i);
            }
            order.Sort((a, b) => score[a].CompareTo(score[b]));
            // The best-placed door he can walk away from (never one closed in).
            foreach (int i in order) if (DoorReachable(doors[i])) return doors[i];
            return doors[order[0]];
        }

        // The landmark a mission's objective stands at (its tower page, shard or transmitter), if it names one.
        bool MissionPlace(out Vector3 at)
        {
            at = default;
            var m = Session.Mission;
            if (m == null) return false;
            string name = !string.IsNullOrEmpty(m.pageTower) ? m.pageTower : !string.IsNullOrEmpty(m.shard) ? m.shard : m.transmitter;
            var l = string.IsNullOrEmpty(name) || game.Real.Landmarks == null ? null : game.Real.Landmarks.Landmarks.Find(x => x.name == name);
            if (l == null) return false;
            at = l.position;
            return true;
        }

        // The run is under way: a red beacon on each contract's tower, and the waypoint on the nearest one.
        void OnRunStarted(ref RunStarted e)
        {
            RemoveBeacons();
            RemoveExits();
            ClearPages();
            ClearShard();
            Field.Clear();
            Squad.Clear();
            ClearDropped();
            pushDome = false;
            revertReady = 0f;
            Alarms = 0;
            Said.Clear();
            ResetGuide();
            ResetTutorialRun();
            runGraph = null;
            exitsPending = false;
            if (e.runId != Session.RunId || !game.InRealCity) return;
            var arrival = game.Player.transform.position;
            runCenter = arrival;
            Field.KeepClear(arrival, 8f); // where he came out
            float quiet = CityNoise.Scale(CityNoise.Of(Store.Data, game.Real.Manifest.slug));
            Squad.NoiseScale = quiet;
            Field.NoiseScale = quiet;
            Field.Rolling = Session.Mission != null && Session.Mission.rolling;
            foreach (var contract in Session.Contracts)
                if (ContractDoor(contract.Def, out var door))
                {
                    contractDoors[contract.Def.id] = door.position;
                    beacons[contract.Def.id] = BuildBeacon(door);
                    Field.KeepClear(door.position, 6f); // the way in stays open
                }
            var next = NextContract(out var at);
            if (next != null) game.SetWaypoint(at, $"Contract: {next.Def.repo}", RepoIndex(next.Def.repo));
            var mission = Session.Mission;
            if (Session.PagesNeeded > 0) PlacePages(Session.PagesNeeded, arrival); // mission 4: the pages open the uplinks
            if (Session.ShardNeeded) PlaceShard(mission.shard); // mission 7: the Core Shard does
            // Dispatch's loadout: stash items, scoring nothing when they come home (they were already banked once).
            for (int i = 0; i < Session.Loadout.Count; i++)
            {
                var item = Items.Of(Session.Loadout[i], $"{Session.RunId}:loadout:{i}");
                item.value = 0;
                if (!Session.Memory.TryAdd(item)) Store.Data.banked[(int)item.kind]++; // no room: it stays in the stash
            }
            // Mission 1 (the drill) has only the clock. After it, the Overwriters patrol near the contracts and pages (and
            // the exit, once it opens): a story mission says how many (mission 2: two), otherwise more as the stages pass.
            // Repo Man brings a Patch Module: until the Dispatch loadout exists, every mission after the drill starts with
            // one. It takes memory, is lost if the run fails, and scores nothing.
            bool overwriters = mission != null ? mission.overwriters : !Session.Drill;
            // No Overwriters (the drill) or not yet (a quiet mission): the run's own street graph now, during the arrival,
            // for its uplinks later (the Overwriters' graph serves otherwise).
            if (!overwriters || (mission != null && mission.quiet)) RouteGraph();
            if (!overwriters) return;
            var patch = Items.Of(ItemKind.PatchModule, $"{Session.RunId}:loadout:patch");
            patch.value = 0;
            if (Session.Memory.TryAdd(patch) && !Store.Data.seen.Contains("patch.tutorial")) patchTip = true; // said after the brief
            if (mission != null && mission.quiet) return; // they wake when the objective is taken (WakeSquad)
            EnsureSightTarget();
            var anchors = new List<Vector3>(contractDoors.Values);
            foreach (var p in pages) anchors.Add(p.at);
            Squad.FixedCount = mission != null ? mission.patrols : 0;
            Squad.DetectSeconds = Upgrades.DetectSeconds(Store.Data);
            Squad.Begin(arrival, anchors, Session.RunId);
        }

        // What the Overwriters' eyes look for: Repo Man on the "Repo Man" layer (RepoCityMenu adds it), and a small trigger
        // at his chest, so a line of sight runs above the street instead of along it to his feet. His body leaves the
        // Default layer, which is what blocks their view: the buildings and the ground.
        void EnsureSightTarget()
        {
            var root = game.Player.gameObject;
            if (root.layer != RepoManLayer) root.layer = RepoManLayer;
            if (root.transform.Find("Sight target") != null) return;
            var target = new GameObject("Sight target") { layer = RepoManLayer };
            target.transform.SetParent(root.transform, false);
            target.transform.localPosition = new Vector3(0f, 1.2f, 0f);
            var box = target.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(0.4f, 0.4f, 0.4f);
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

        /// <summary>Uses another save (the smoke test's own, so the player's save is never touched), optionally empty.</summary>
        public void UseSaveScope(string scope, bool fresh = false)
        {
            var store = new ProgressionStore(scope);
            if (fresh) store.Wipe(); else store.Load();
            Session.UseStore(store);
            RefreshTerminals();
        }

        void OnDestroy() => Session?.Dispose();

        /// <summary>Back to Title: no run, no marker, no glitch, no screens.</summary>
        public void ResetRun()
        {
            StopAllCoroutines();
            Session.Reset();
            RemoveExits();
            ClearPages();
            ClearShard();
            RemoveBeacons();
            Field.Clear();
            Squad.Clear();
            ClearDropped();
            SetGlitch(0f);
            Prompt = null;
            ScreenOpen = OfferOpen = DispatchOpen = UpgradeOpen = ArchiveOpen = false;
            if (upgradeLabel != null) upgradeLabel.SetActive(true);
            if (archiveLabel != null) archiveLabel.SetActive(true);
            SignalLevel = 0;
            game.SetSignal(0);
            edges?.Set(null);
            ClearRoam();
            roamWorld = "";
            if (terminalLabel != null) terminalLabel.SetActive(true);
            hud.SetScreen("");
            hud.SetRunBox("", "", Calm);
            hud.SetClock("", "", Color.white);
            hud.SetBars(false, 1f, 0, "", null, 1f, RunSession.FullIntegrity, false);
            hud.Wheel?.Close(false);
            ResetGuide();
        }

        void Update()
        {
            if (Session == null || game == null) return;
            Session.Update();
            if (ScreenOpen && Session.State == RunState.Deploying) DismissScreen(); // a new run closes the last one's screen
            if (Session.PendingOffer.HasValue && !OfferOpen && Session.ClockRunning && game.Started && !game.Paused && !game.Busy)
                StartCoroutine(OfferMenu());
            UpdatePendingExits();
            UpdateExtraction();
            UpdateTowerPage();
            UpdateTransmitters();
            UpdateTools();
            UpdateIntegrity();
            UpdateGlitch();
            UpdateHud();
            UpdateSignal();
            UpdateMarkers();
            UpdateWeight();
            UpdateRoam();
            UpdateGuide();
        }

        // The weight rule: over 6 units he's slow and can't ride. Said once a run, when it first bites.
        bool wasHeavy, saidHeavy;
        void UpdateWeight()
        {
            var player = game.Player;
            if (player == null) return;
            bool heavy = Session.Heavy && game.InRealCity;
            if (heavy && player.Riding) player.SetRiding(false);
            player.Heavy = heavy;
            if (heavy && !wasHeavy && !saidHeavy)
            {
                saidHeavy = true;
                SayLineIf(() => Session.Heavy, "weight.over", $"Over {RunSession.HeavyAbove} units: you're slower, and the board won't carry you.", 3.5f);
            }
            if (!heavy && wasHeavy && Session.ClockRunning) SayLineIf(() => !Session.Heavy, "weight.ok", "Light enough to board again.", 2.5f);
            if (heavy && player.BoardRefused) SayLineIf(() => Session.Heavy, "weight.board", "Too heavy to board.", 2.5f);
            player.BoardRefused = false;
            if (!Session.ClockRunning) saidHeavy = false;
            wasHeavy = heavy;
        }

        // ---------- the Overwriters ----------

        void OnSpotted(Overwriter who)
        {
            GameSounds.Play("spotted");
            Flash(0.3f); // a glitch burst: he's been seen
            if (SayOnce("ow.first", 6f, ChatterWait, () => Session.ClockRunning && Watched(false))) Say("revert.tutorial", 5f);
            else Say("ow.spotted", 3f, 8f, () => Session.ClockRunning && Watched(false));
        }

        // Touched by one: Integrity, one carried item knocked onto the street (E picks it back up), and the push resets.
        void OnOverwriterHit(Overwriter who)
        {
            InterruptSilencing();
            var s = Session;
            s.Damage(OverwriterSquad.HitDamage);
            GameSounds.Play("hit");
            Flash(0.4f);
            pushLockUntil = Time.time + OverwriterSquad.Grace; // the push can't restart until the grace runs out
            string line;
            if (s.Memory.Count > 0)
            {
                var item = s.Memory.RemoveAt(Random.Range(0, s.Memory.Count));
                Drop(item, game.Player.transform.position);
                line = item.kind == ItemKind.CoreShard && StoryLines.Has("m7.drop") ? "m7.drop" : "ow.hit";
            }
            else line = "ow.hit.empty";
            Say(line, 3.5f);
            if (s.State == RunState.Extracting)
            {
                s.ExtractCancel();
                Say("push.reset", 2.5f, 0f, () => Session.State != RunState.Extracting);
            }
        }

        void Drop(MemoryItem item, Vector3 near)
        {
            // Beside him, on open ground if there's some.
            var at = near;
            for (int i = 0; i < 8; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                var p = near + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Random.Range(1.5f, 3f);
                if (CorruptionField.OpenGround(ref p)) { at = p; break; }
            }
            var kit = new MeshKit();
            var glow = new Color(0.4f, 1.6f, 1f) * 1.8f;
            kit.Box(new Vector3(0f, 0.45f, 0f), new Vector3(0.45f, 0.45f, 0.45f), Quaternion.Euler(45f, 0f, 45f), glow);
            kit.Box(new Vector3(0f, 2.2f, 0f), new Vector3(0.08f, 3.4f, 0.08f), glow * 0.6f);
            var marker = kit.Spawn($"Dropped {item.Name}", null, game.glowMaterial);
            marker.transform.position = at;
            dropped.Add(new Dropped { item = item, marker = marker, at = at });
        }

        void ClearDropped()
        {
            foreach (var d in dropped) if (d.marker != null) Destroy(d.marker);
            dropped.Clear();
        }

        /// <summary>E by something knocked out of his memory: pick it back up (if it fits).</summary>
        public Interaction PickupInteraction(Vector3 position)
        {
            if (!Session.ClockRunning) return null;
            foreach (var d in dropped)
            {
                var to = d.at - position;
                to.y = 0f;
                if (to.magnitude > 2.4f) continue;
                var drop = d;
                bool fits = Session.Memory.CanFit(d.item.weight);
                return new Interaction
                {
                    prompt = fits ? $"E  Pick up the {d.item.Name} ({d.item.weight})" : $"No room for the {d.item.Name} ({d.item.weight}): memory {Session.Memory.Used}/{Session.Memory.Capacity}",
                    run = () => PickUp(drop),
                };
            }
            return null;
        }

        /// <summary>Where a dropped item lies (for tests).</summary>
        public bool DroppedSpot(int index, out Vector3 at)
        {
            bool ok = index >= 0 && index < dropped.Count;
            at = ok ? dropped[index].at : default;
            return ok;
        }

        /// <summary>Picks a dropped item back up (tests call it too).</summary>
        public bool PickUp(int index) => index >= 0 && index < dropped.Count && PickUp(dropped[index]);

        bool PickUp(Dropped d)
        {
            if (!dropped.Contains(d) || !Session.Memory.TryAdd(d.item)) return false;
            if (d.marker != null) Destroy(d.marker);
            dropped.Remove(d);
            GameSounds.Play("pickup");
            hud.Toast($"Picked up the {d.item.Name}.   Memory {Session.Memory.Used}/{Session.Memory.Capacity}", 2.5f);
            return true;
        }

        // F: the Revert pulse. R: a Patch Module. (Gamepad: the right and left shoulder buttons.) Mission only. The tool
        // circle at the bottom middle shows them while either is any use (FeedWheel).
        void UpdateTools()
        {
            var s = Session;
            FeedWheel();
            if ((!s.ClockRunning && !Squad.Incident) || !game.Started || game.Paused || game.Busy || game.Inside) return;
            if (game.Map != null && game.Map.IsOpen) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if ((kb != null && kb.fKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame)) Revert();
            if (!s.ClockRunning) return;
            if ((kb != null && kb.rKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame)) UsePatch();
            // In Critical overwrite, 8 s into a push, a dome lands by the ring.
            if (s.State == RunState.Extracting && s.Stage >= 2 && s.Hold >= PushDomeAfter && !pushDome)
            {
                pushDome = true;
                var side = Random.insideUnitCircle.normalized * (Radius + 2f);
                Field.Spawn((pushing != null ? pushing.at : ExtractionPoint) + new Vector3(side.x, 0f, side.y), 7.5f, warning: true);
                GameSounds.Play("dome");
                Say("push.dome", 3.5f, 0f, () => Session.State == RunState.Extracting);
            }
            if (s.State != RunState.Extracting) pushDome = false;
        }

        /// <summary>How near an Overwriter brings Revert up on the tool circle (metres): the pulse reaches 8 m, so this gives
        /// a moment's warning.</summary>
        public const float RevertNear = 20f;

        // The tool circle (GameHud.Wheel): up while Revert or Patch is any use (an Overwriter near, or one after him;
        // Integrity down with a Patch Module carried), outdoors in play, with no menu open.
        void FeedWheel()
        {
            var wheel = hud.Wheel;
            if (wheel == null) return;
            var s = Session;
            bool allowed = (s.ClockRunning || Squad.Incident) && game.Started && !game.Paused && !game.Busy && !game.Inside &&
                           !(game.Map != null && game.Map.IsOpen) && !MenuOpen && game.Player != null;
            bool revertOn = Squad.Graph != null || Squad.Incident;
            bool revertUseful = revertOn && allowed && (Squad.Chasing > 0 || NearestOverwriter() <= RevertNear);
            int patches = s.ClockRunning ? s.Memory.CountOf(ItemKind.PatchModule) : 0;
            bool patchOn = s.ClockRunning;
            bool patchUseful = patchOn && patches > 0 && s.Integrity < s.MaxIntegrity;
            wheel.Set(allowed, revertOn, revertUseful, RevertWait, Upgrades.RevertCooldown(Store.Data), patchOn, patchUseful, patches);
        }

        /// <summary>How far the nearest Overwriter is from Repo Man (metres, across the ground; very far with none).</summary>
        public float NearestOverwriter()
        {
            float best = float.MaxValue;
            if (game.Player == null) return best;
            var at = game.Player.transform.position;
            foreach (var a in Squad.Agents)
                if (a != null && a.isActiveAndEnabled) best = Mathf.Min(best, Flat(a.transform.position - at));
            return best;
        }

        /// <summary>The Revert pulse: Overwriters within 8 m forget him for 4 s. 30 s to recharge (less upgraded). False if it wasn't ready.</summary>
        public bool Revert()
        {
            if (Time.time < revertReady) { Say("revert.cooldown", 2f, 3f, () => Time.time < revertReady); return false; }
            revertReady = Time.time + Upgrades.RevertCooldown(Store.Data);
            int caught = Squad.Revert(game.Player.transform.position, OverwriterSquad.RevertRange);
            GameSounds.Play("revert");
            StartCoroutine(RevertRing(game.Player.transform.position));
            Flash(0.25f);
            if (caught > 0) hud.Toast($"Reverted: {caught} Overwriter{(caught == 1 ? "" : "s")} forgot you for {Overwriter.StunSeconds:0} s.", 2.5f);
            return true;
        }

        // A ring of light sweeping out to the pulse's reach.
        IEnumerator RevertRing(Vector3 at)
        {
            var kit = new MeshKit();
            var glow = new Color(1.2f, 1.1f, 0.6f) * 2.2f;
            const int segments = 40;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                kit.Box(new Vector3(Mathf.Cos(a), 0.06f, Mathf.Sin(a)), new Vector3(Mathf.PI * 2f / segments * 0.9f, 0.1f, 0.05f),
                        Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            var ring = kit.Spawn("Revert pulse", null, game.glowMaterial);
            ring.transform.position = at;
            for (float t = 0f; t < 0.45f; t += Time.deltaTime)
            {
                float r = Mathf.Lerp(0.5f, OverwriterSquad.RevertRange, t / 0.45f);
                ring.transform.localScale = new Vector3(r, 1f, r);
                yield return null;
            }
            Destroy(ring);
        }

        /// <summary>R: a Patch Module puts 40 Integrity back. False if there's none, or Integrity is full.</summary>
        public bool UsePatch()
        {
            var s = Session;
            int index = s.Memory.IndexOf(ItemKind.PatchModule);
            if (index < 0) { hud.Toast("No Patch Module in memory.", 2f); return false; }
            if (s.Integrity >= s.MaxIntegrity) { hud.Toast("Integrity is full. Save the Patch Module.", 2f); return false; }
            s.Memory.RemoveAt(index);
            s.Heal(PatchHeal);
            GameSounds.Play("patch");
            Say("patch.used", 2.5f);
            return true;
        }

        // Everything Contribution Man says goes through his comm box (CommBox): never a toast, which is for the game's own
        // notices. In play his lines take their turn and move on by themselves. A line with a condition (<paramref
        // name="still"/>) is dropped if it no longer holds when its turn comes, and chatter that waited too long to come up
        // (an Overwriter's "lost you" ten seconds late) is dropped too.
        void Speak(string id, string text, float seconds, System.Func<bool> still = null)
        {
            if (string.IsNullOrEmpty(text) || game.Comm == null) return;
            game.Comm.Say(id, text, seconds, Chatter(id) ? ChatterWait : 0f, CommBox.Kind.Event, still);
        }

        /// <summary>How long a line about the moment can wait for its turn before it's out of date (seconds): more than a
        /// second late is late (the Nov 24 timing audit).</summary>
        public const float ChatterWait = 1f;

        /// <summary>A brief's line (as he lands or comes home): it gives way to anything that happens meanwhile.</summary>
        void Brief(string id, float seconds)
        {
            if (!StoryLines.Has(id) || game.Comm == null) return;
            LastLine = id;
            Said.Add(id);
            game.Comm.Say(id, StoryLines.Get(id), seconds, 0f, CommBox.Kind.Brief);
        }

        /// <summary>One of Contribution Man's lines by its id, in his comm box (recorded as said).</summary>
        public void Speak(string id, float seconds, params (string, string)[] fill)
        {
            if (!StoryLines.Has(id)) return;
            LastLine = id;
            Said.Add(id);
            // A stage's line (its time left in it) holds only while that stage is still on.
            System.Func<bool> still = null;
            if (id.StartsWith("stage."))
            {
                int stage = Session.Stage, run = Session.RunId;
                still = () => Session.ClockRunning && Session.RunId == run && Session.Stage == stage;
            }
            Speak(id, StoryLines.Get(id, fill), seconds, still);
        }

        // Lines about the moment, not the story: out of date if they wait long for their turn. (ow.first is the tutorial
        // about them: it waits.)
        static bool Chatter(string id) =>
            (id.StartsWith("ow.") && id != "ow.first") || id.StartsWith("stage.") || id.StartsWith("weight.") || id.StartsWith("revert.") ||
            id.StartsWith("push.") || id == "patch.used" || id == "tx.reset" || id == "reading.again" || id == "reading.hint" ||
            id == "exit.far.closed" || id == "storm.walls" || id == "exit.key.used" || id == "stash.added";

        // A story line in his comm box, not again within <paramref name="quiet"/> seconds; with a condition, dropped if it
        // no longer holds when its turn comes.
        void Say(string id, float seconds, float quiet = 0f, System.Func<bool> still = null)
        {
            if (quiet > 0f && lastSaid.TryGetValue(id, out float at) && Time.time - at < quiet) return;
            lastSaid[id] = Time.time;
            LastLine = id;
            Said.Add(id);
            Speak(id, StoryLines.Has(id) ? StoryLines.Get(id) : id, seconds, still);
        }

        // SayLine with a condition, checked when its turn comes.
        void SayLineIf(System.Func<bool> still, string id, string fallback, float seconds)
        {
            string text = StoryLines.Has(id) ? StoryLines.Get(id) : fallback;
            lastSaid[id] = Time.time;
            LastLine = id;
            Said.Add(id);
            Speak(id, text, seconds, still);
        }

        // A story line by id (placeholders filled) when the script has it, else plain words. Recorded by its id either
        // way, so tests and the mission flow see the same thing whatever the wording.
        void SayLine(string id, string fallback, float seconds, params (string, string)[] fill)
        {
            string text = StoryLines.Has(id) ? StoryLines.Get(id, fill) : fallback;
            lastSaid[id] = Time.time;
            LastLine = id;
            Said.Add(id);
            Speak(id, text, seconds);
        }

        // A line said once ever: the first Overwriter, a mast, the tutorials. It counts as said (saved) once it's come up
        // (OnSpoke); one dropped before it could (its moment passed) comes at the next moment. A line about a moment waits
        // <paramref name="stale"/> seconds at most. True if it was given to his box now.
        readonly HashSet<string> onceLines = new HashSet<string>();
        bool SayOnce(string id, float seconds, float stale = 0f, System.Func<bool> still = null)
        {
            if (!StoryLines.Has(id) || Store.Data.seen.Contains(id) || game.Comm == null || game.Comm.Has(id)) return false;
            onceLines.Add(id);
            LastLine = id;
            Said.Add(id);
            game.Comm.Say(id, StoryLines.Get(id), seconds, stale, CommBox.Kind.Event, still);
            return true;
        }

        // A once-ever line that came up: saved as said.
        void SavedOnce(string id)
        {
            if (!onceLines.Contains(id) || Store.Data.seen.Contains(id)) return;
            Store.Data.seen.Add(id);
            Store.Save();
        }

        // Integrity on screen: Repo Man's code skin decompiles from the feet up (CodeSkin's _Integrity), the Integrity
        // look comes in as it falls, and flares while a dome is hurting him (with a warning, now and then). Damage shows
        // at once; once he's extracted, or home after a failed run, his code recompiles over about a second.
        void UpdateIntegrity()
        {
            var s = Session;
            bool showing = s.ClockRunning || (s.State == RunState.Failed && game.InRealCity);
            float integrity = showing ? s.IntegrityExact / s.MaxIntegrity : 1f;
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
            // Inside a building the city is switched off, so its streets can't be checked for an uplink's spot: the
            // uplinks come up as he steps out of the door (measured from it).
            if (game.Inside) { exitsPending = true; return; }
            PlaceExits(game.OutdoorPosition);
        }

        bool exitsPending;

        // The uplinks that opened while he was inside, once he's out.
        void UpdatePendingExits()
        {
            if (!exitsPending || game.Inside || !game.InRealCity || !Session.ClockRunning) return;
            exitsPending = false;
            PlaceExits(game.OutdoorPosition);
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

        /// <summary>Return to Repo City, from the pause menu mid-run: home at once, and nothing from the run is kept (it
        /// isn't a loss). False when there's no run under way.</summary>
        public bool Withdraw() => Session.Withdraw();

        IEnumerator ReturnHome()
        {
            var s = Session;
            var record = s.LastRecord;
            bool extracted = s.End == RunEnd.Extracted;
            bool withdrawn = s.End == RunEnd.Withdrawn;
            string why = s.End == RunEnd.OutOfTime ? "out of time" : s.End == RunEnd.IntegrityLost ? "decompiled, Integrity lost"
                       : withdrawn ? "you came back to Repo City" : "you shifted back without extracting";
            LastReport = extracted
                ? $"EXTRACTED   {record?.message}\nRun time {Clock(s.Elapsed)} of {Clock(s.Length)}   Integrity {s.Integrity}   +{record?.score} score"
                : withdrawn ? "BACK IN REPO CITY\nNothing from the run was kept."
                : $"WORKING TREE DISCARDED: {why}\nBanked progress is safe.";
            RemoveExits();
            ClearPages();
            ClearShard();
            RemoveBeacons();
            Field.Clear();
            Squad.Clear();
            ClearDropped();
            Prompt = null;
            if (OfferOpen) { hud.SetScreen(""); OfferOpen = false; }
            SetGlitch(extracted || withdrawn ? 0f : 0.35f); // a last burst as the world rewrites him (not on the way home by choice)
            yield return game.ReturnToHub("", 6f);
            SetGlitch(0f);
            s.Returned();
            RefreshTerminals(); // a mission just done may have opened one
            // No report screen: the report goes into the Logbook, a line off to the side says so, and he gives the
            // short end brief (RunDirector.Logbook.cs).
            FileReport(record, extracted, why, out var endLines);
            ResetGuide();
            // Mission 8: straight to the choice of what goes into Main, its ending and the credits (RunDirector.Ending.cs).
            var finale = extracted && record != null ? MissionBook.Get(record.mission) : null;
            if (finale != null && finale.ending && s.MissionCompleted) yield return Ending(record, finale);
            else foreach (var id in endLines) Brief(id, 4f);
        }

        string CommitLog(RunRecord r, List<(string, string)> his)
        {
            var d = Store.Data;
            var sb = new StringBuilder();
            var done = Session.Mission != null && Session.MissionCompleted && r.mission == Session.Mission.id ? Session.Mission : null;
            sb.Append(done != null ? $"EXTRACTED   MISSION {done.number} COMPLETE: {done.title}\n\n" : "EXTRACTED\n\n");
            sb.Append($"commit {r.hash}  (HEAD -> main)\n");
            sb.Append("Author: Repo Man\n");
            sb.Append($"Date:   {r.when}\n\n");
            sb.Append($"      {r.message}\n\n");
            foreach (var line in Short(r.repairs, 4, "")) sb.Append($"      {Cut(line, 64)}\n");
            foreach (var line in Grouped(r.items)) sb.Append($"      + {Cut(line, 62)}\n");
            if (r.bonus > 0) sb.Append($"      + Solved without a hint: {r.bonus} score\n");
            sb.Append($"\nRun {Clock(r.seconds)} of {Clock(r.length)}   Integrity {r.integrity}   +{r.score} score\n");
            sb.Append($"Banked: {Banked(d)}   Score {d.score:N0}   {d.extractions} extraction{(d.extractions == 1 ? "" : "s")}\n\n");
            var m = Session.Mission;
            if (m != null && Session.MissionCompleted && r.mission == m.id)
            {
                // The mission's debrief in place of the usual line, then what it opened (and the line about it, if it's built).
                // The mission's debrief, in his comm box over the screen (in place of the usual line).
                foreach (var line in m.debrief ?? new string[0])
                {
                    string id = DebriefLine(line);
                    His(his, id);
                    // (twist), only if it's switched on: after the first debrief line, who wrote the report.
                    if (id == $"{m.id}.debrief.1")
                        foreach (var twist in new[] { $"{m.id}.twist.2", $"{m.id}.twist.3" })
                            His(his, twist);
                }
                var opened = Opened(m);
                if (opened.Count > 0) sb.Append($"<color=#ffd27a>Unlocked: {string.Join(", ", opened)}</color>\n");
                if (!string.IsNullOrEmpty(m.unlockLine) && Built(m.unlockLine)) His(his, UnlockLine(m));
                sb.Append('\n');
                if (m.ending) { sb.Append("E  Choose what goes into Main"); return sb.ToString(); }
            }
            else His(his, "end.success");
            sb.Append("E  Continue");
            return sb.ToString();
        }

        // One of his lines for the comm box over a screen, if lines.json has it (a (twist) line only when it's on).
        static void His(List<(string, string)> his, string id)
        {
            if (StoryLines.Has(id)) his.Add((id, StoryLines.Get(id)));
        }

        // A debrief line, or mission 6's other first line when Repo Man already caught the rumor it confirms.
        string DebriefLine(string line) =>
            line == "m6.debrief.1" && WorldBook.Caught(Store.Data, "r4") >= 3 && StoryLines.Has("m6.debrief.alt") ? "m6.debrief.alt" : line;

        string LossReport(RunRecord r, string why, List<(string, string)> his)
        {
            var d = Store.Data;
            var sb = new StringBuilder();
            sb.Append($"WORKING TREE DISCARDED: {why}\n\n");
            sb.Append($"{r.city}, run #{r.runId}   {Clock(r.seconds)} of {Clock(r.length)}\n\n");
            if (r.items.Count == 0 && r.repairs.Count == 0 && r.bonus == 0) sb.Append("Nothing was carried.\n");
            else
            {
                sb.Append("Lost, uncommitted:\n");
                foreach (var line in Grouped(r.items)) sb.Append($"      - {Cut(line, 62)}\n");
                if (r.bonus > 0) sb.Append($"      - Solved without a hint: {r.bonus} score\n");
                foreach (var line in Short(r.repairs, 3, "repair  ")) sb.Append($"      {Cut(line, 64)}\n");
            }
            sb.Append($"\nBanked progress is safe: {Banked(d)}, score {d.score:N0}.\n");
            var mission = MissionBook.Get(r.mission);
            if (mission != null) sb.Append($"<color=#ffb36b>Mission {mission.number} ({mission.title}) is still open: try it again from Dispatch.</color>\n");
            sb.Append('\n');
            His(his, Session.End == RunEnd.OutOfTime ? "end.time" : Session.End == RunEnd.IntegrityLost ? "end.decompiled" : "end.abandoned");
            sb.Append("E  Continue");
            return sb.ToString();
        }

        // Return to Repo City's page in the Logbook: what was left behind, and that the save is as it was. Not a loss.
        string ReturnReport(RunRecord r, string line, List<(string, string)> his)
        {
            var d = Store.Data;
            var sb = new StringBuilder();
            sb.Append("BACK IN REPO CITY\n\n");
            sb.Append($"{r.city}, run #{r.runId}   {Clock(r.seconds)} of {Clock(r.length)}   You came back from the pause menu.\n\n");
            if (r.items.Count == 0 && r.repairs.Count == 0 && r.bonus == 0) sb.Append("Nothing was carried.\n");
            else
            {
                sb.Append("Left behind:\n");
                foreach (var item in Grouped(r.items)) sb.Append($"      - {Cut(item, 62)}\n");
                if (r.bonus > 0) sb.Append($"      - Solved without a hint: {r.bonus} score\n");
                foreach (var repair in Short(r.repairs, 3, "repair  ")) sb.Append($"      {Cut(repair, 64)}\n");
            }
            if (Session.Loadout.Count > 0) sb.Append($"The loadout went back to the stash ({Session.Loadout.Count} item{(Session.Loadout.Count == 1 ? "" : "s")}).\n");
            sb.Append($"\nNothing from the run was kept, and the save is as it was: {Banked(d)}, score {d.score:N0}.\n");
            var mission = MissionBook.Get(r.mission);
            if (mission != null) sb.Append($"<color=#ffb36b>Mission {mission.number} ({mission.title}) is still open: try it again from Dispatch.</color>\n");
            sb.Append('\n');
            His(his, line);
            sb.Append("E  Continue");
            return sb.ToString();
        }

        /// <summary>His five lines for Return to Repo City (return.1 to return.5).</summary>
        public static readonly string[] ReturnLines = { "return.1", "return.2", "return.3", "return.4", "return.5" };

        // His line for a Return to Repo City: one of his five at random, never the one he said last time (saved).
        string ReturnLine()
        {
            var d = Store.Data;
            var pick = new List<string>();
            foreach (var id in ReturnLines) if (StoryLines.Has(id) && id != d.lastReturn) pick.Add(id);
            if (pick.Count == 0) return "end.abandoned";
            string line = pick[UnityEngine.Random.Range(0, pick.Count)];
            d.lastReturn = line;
            Store.Save();
            return line;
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

        /// <summary>The comm box's context for what he says over the commit, loss and ending screens.</summary>
        public const string ScreenContext = "screen";

        // A screen in the middle (the commit log, the loss report, the ending) until E. What he says about it plays in
        // his comm box below it: Space, Enter or a click goes through his lines, and E closes the screen either way.
        IEnumerator ShowScreen(string text, params (string, string)[] his)
        {
            ScreenOpen = true;
            dismissRequested = false;
            var player = game.Player;
            player.Frozen = true;
            hud.SetScreen(text);
            if (his.Length > 0 && game.Comm != null)
            {
                game.Comm.SayOver(ScreenContext, his);
                foreach (var (id, _) in his) { Said.Add(id); LastLine = id; }
            }
            yield return null;
            while (ScreenOpen && !dismissRequested)
            {
                if (Confirmed()) break;
                yield return null;
            }
            if (game.Comm != null) game.Comm.End(ScreenContext);
            hud.SetScreen("");
            ScreenOpen = false;
            yield return null; // the E that closed it doesn't also press something
            if (!Session.InRun && !game.Busy && !game.Paused) player.Frozen = false;
        }

        // E (or the pad's A or X) on a screen; Space and Enter too, unless they were the comm box's this frame (going
        // through his lines over the screen).
        bool Confirmed()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool his = game.Comm != null && game.Comm.TookInput;
            return (kb != null && (kb.eKey.wasPressedThisFrame || (!his && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)))) ||
                   (pad != null && (pad.buttonWest.wasPressedThisFrame || (!his && pad.buttonSouth.wasPressedThisFrame)));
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
            // The story's stage warnings (story/Mission script.md: stage.1 to stage.3), with the stage's name above.
            string left = Clock(Session.Remaining);
            int stage = Mathf.Clamp(e.stage, 1, 3);
            var lines = new List<string> { $"stage.{stage}" };
            var m = Session.Mission;
            // Losing signal: the mission's own line, else mission 4's (batch 2: mission 8 uses those).
            if (m != null && m.signal)
            {
                if (StoryLines.Has($"{m.id}.signal.{stage}")) lines.Add($"{m.id}.signal.{stage}");
                else if (StoryLines.Has($"m4.signal.{stage}")) lines.Add($"m4.signal.{stage}");
            }
            // Rumor storms (a mission whose domes roll): in Critical overwrite 2-3 streets on his way close behind red
            // walls (the plan's section 3, item 8); they come down for the Final window's last push.
            if (Field.Rolling && !Field.Calm && game.InRealCity)
            {
                if (stage == 2 && Field.RaiseWalls(Random.Range(2, 4)) > 0) lines.Add("storm.walls");
                else if (stage == 3) Field.ClearWalls();
            }
            lines.AddRange(UpdateExitStates());
            hud.Toast(RunSession.StageNames[stage].ToUpperInvariant(), 3.5f);
            foreach (var id in lines) Speak(id, 3.5f, ("left", left));
            GameSounds.Play("stage");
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
            // Spotted, hit, or a Revert pulse: a burst that tears hard for a moment, then settles.
            if (Time.time < flashUntil) amount = Mathf.Max(amount, 0.3f * (flashUntil - Time.time) / flashLength);
            SetGlitch(amount);
        }

        void Flash(float seconds)
        {
            flashUntil = Time.time + seconds;
            flashLength = seconds;
        }

        void SetGlitch(float amount)
        {
            if (glitch == null) return;
            glitch.ScanLineJitter = amount;
            glitch.ColorDrift = amount * 0.8f;
            glitch.HorizontalShake = amount * 0.15f;
        }

        // ---------- HUD ----------

        // The HUD during a run (the Nov 24 second batch): the run box at the top left (what this is and where, then the
        // objective and the memory carried), the time left in big bold figures at the top middle, and the Window and
        // Integrity bars by the minimap. Revert and Patch are on the tool circle (FeedWheel), not in the box.
        void UpdateHud()
        {
            var s = Session;
            bool mapShown = game.MiniMap != null && game.MiniMap.Shown;
            if (!game.Started || game.Paused || !s.ClockRunning)
            {
                // Free roam (a table's shift, no mission): no clock, just where he is.
                bool free = game.Started && !game.Paused && game.InRealCity && !s.InRun && game.Real.Manifest != null;
                string header = "", body = "";
                if (free)
                {
                    header = $"<b>FREE ROAM</b>   <color=#{PlaceHex}>{PlaceName(game.Real.Manifest)}</color>";
                    body = StoryLines.Get("free.hud") + $"\n{StoryLines.Get("tx.noise.hud", ("noise", Noise.ToString()))}" +
                           (MastCount > 0 ? $"   mast{(MastCount == 1 ? "" : "s")}: {LiveMasts} live" : "");
                    string roamObjective = RoamObjective();
                    if (roamObjective.Length > 0) body += "\n" + roamObjective;
                    if (Squad.Incident && Squad.Chasing > 0) body += $"\n{Spotted}";
                }
                // The tutorial's hint on the plaza (to Dispatch, then deploying).
                string hubTip = TutorialHint();
                if (hubTip.Length > 0) body = body.Length > 0 ? $"{body}\n{hubTip}" : hubTip;
                hud.SetRunBox(header, body, Squad.Incident ? Warning : Calm);
                hud.SetClock("", "", Color.white);
                hud.SetBars(false, 1f, 0, "", null, 1f, RunSession.FullIntegrity, mapShown);
                return;
            }
            string objective = Objective();
            var color = s.Remaining <= 60f || s.Integrity <= 30 ? Danger : s.Stage >= 2 || s.Integrity <= 60 ? Warning : Calm;
            var memory = s.Memory;
            string carried = memory.Count == 0 ? "" : $": {MemoryInventory.Describe(memory.Carried)}";
            string kind = s.Mission != null ? $"MISSION {s.Mission.number}" : s.Drill ? "DRILL" : "RUN";
            string heavy = !s.WeightRule ? "" : "   " + (s.Heavy ? "<color=#ffb36b>" : "") +
                           StoryLines.Get("weight.hud", ("weight", memory.Used.ToString())) + (s.Heavy ? "  HEAVY</color>" : "");
            string tip = TutorialHint(); // mission 1's hints
            string where = game.Real.Manifest != null ? PlaceName(game.Real.Manifest) : s.City;
            hud.SetRunBox($"<color=#{ColorUtility.ToHtmlStringRGB(color)}><b>{kind}</b></color>   <color=#{PlaceHex}>{where}</color>",
                          $"{objective}\nMemory {memory.Used}/{memory.Capacity}{carried}{heavy}" +
                          (Squad.Chasing > 0 ? $"\n{Spotted}" : "") + (tip.Length > 0 ? "\n" + tip : ""), color);
            hud.SetClock(Clock(s.Remaining), "TIME LEFT TO EXTRACT",
                         s.Remaining <= 60f ? Danger : s.Remaining <= 180f || s.Stage >= 2 ? Warning : ClockInk);
            hud.SetBars(true, s.Remaining / Mathf.Max(1f, s.Length), s.Stage, RunSession.StageNames[s.Stage], RunSession.StageFractions,
                        s.IntegrityExact / Mathf.Max(1f, s.MaxIntegrity), s.Integrity, mapShown);
        }

        const string Spotted = "<color=#ff6b63><b>SPOTTED</b></color>";
        static readonly Color ClockInk = new Color(0.94f, 0.97f, 1f);
        static string PlaceHex => ColorUtility.ToHtmlStringRGB(GameHud.PlaceInk);

        /// <summary>A real city and its country, for the run box: "Palo Alto, United States".</summary>
        public static string PlaceName(RealCityManifest m)
        {
            if (m == null) return "";
            string place = m.place ?? "";
            int cut = place.LastIndexOf(',');
            string country = cut >= 0 ? place.Substring(cut + 1).Trim() : "";
            return country.Length > 0 && country != m.name ? $"{m.name}, {country}" : m.name;
        }

        // What to do next, for the run panel: a story mission's own objective lines (story/Mission script.md), with the
        // distance and the marker to follow; a contract run's contract, then the extraction point.
        string Objective()
        {
            var s = Session;
            var m = s.Mission;
            string Line(int i, string fallback, params (string, string)[] fill) =>
                m != null && m.objectives != null && m.objectives.Length > i ? StoryLines.Get(m.objectives[i], fill) : fallback;
            if (s.State == RunState.Extracting) return $"EXTRACTING   {Mathf.CeilToInt(s.HoldTarget - s.Hold)} s";
            if (!s.ExtractionOpen)
            {
                if (s.ShardNeeded)
                {
                    string take = Line(0, "Take the Core Shard");
                    return shardMarker != null ? $"{take}: {Flat(shardAt - game.OutdoorPosition):N0} m, violet beam" : take;
                }
                if (s.TransmitterNeeded)
                {
                    string quiet = Line(0, $"Silence the transmitter at {m.transmitter}");
                    return MastSpot(0, out var mastAt, out _) ? $"{quiet}: {Flat(mastAt - game.OutdoorPosition):N0} m, red light" : quiet;
                }
                if (s.PagesNeeded > 0)
                {
                    string pagesLine = Line(0, $"Recover report pages ({s.PagesFound}/{s.PagesNeeded})", ("n", s.PagesFound.ToString()));
                    return NearestPage(out float pd) != null ? $"{pagesLine}: {pd:N0} m, pale beam" : pagesLine;
                }
                var next = NextContract(out var at);
                if (next == null) return $"Fix a contract's bug in {s.City} to open the extraction point";
                float cd = Flat(at - game.OutdoorPosition);
                return m != null ? $"{Line(0, $"Fix the crack in {next.Def.repo}", ("repo", next.Def.repo))} ({cd:N0} m, red beacon)"
                                 : $"Contract: {ContractBook.Describe(next.Def)} ({cd:N0} m, red beacon)";
            }
            if (exits.Count == 0) return "Extraction open";
            if (InRing && m != null && m.objectives != null && m.objectives.Length > 2) return Line(2, "");
            int openContracts = s.Contracts.Count - s.ContractsDone;
            return ExitLines(Line(1, "Extraction open")) +
                   (openContracts > 0 ? $"   {openContracts} more contract{(openContracts == 1 ? "" : "s")} for more memory" : "");
        }

        /// <summary>What the arrival says, for RepoCityGame: the mission (or run), its clock, and the first thing to do.</summary>
        public string ArrivalText(string cameOut)
        {
            var s = Session;
            var m = s.Mission;
            string city = game.Real.Manifest != null ? game.Real.Manifest.name : s.City;
            if (m != null)
            {
                string first;
                bool lines = m.objectives != null && m.objectives.Length > 0;
                if (s.ShardNeeded) first = $"Take the Core Shard by {m.shard} (the violet beam). It opens the uplinks.";
                else if (s.TransmitterNeeded) first = $"Silence the transmitter at {m.transmitter} (the red light). It opens the uplinks.";
                else if (s.PagesNeeded > 0 && m.TowerPage) first = $"Find page {m.pageNumber} inside the {m.pageTower} tower (the pale beam). It opens the uplinks.";
                else if (s.PagesNeeded > 0) first = $"Recover {s.PagesNeeded} report pages from the towers under the pale beams. They open the uplinks.";
                else if (s.Contracts.Count > 0)
                    first = (lines ? StoryLines.Get(m.objectives[0], ("repo", s.Contracts[0].Def.repo)) : $"Fix the crack in {s.Contracts[0].Def.repo}") +
                            (m.puzzle == "pipes" ? ". The fix is a link console: follow the red beacon."
                             : m.HasPuzzle ? ". The fix is a merge console: follow the red beacon." : ". Follow the red beacon.");
                else first = "Nothing to repair here, so the extraction point is open: follow the gold marker.";
                return $"MISSION {m.number}: {m.title.ToUpperInvariant()}\n{Clock(s.Length)} on the clock in {city}.\n{first}\n" +
                       "Repairs are uncommitted until you extract." + cameOut;
            }
            string task = s.Contracts.Count == 0
                ? "Nothing to repair here, so the extraction point is open: follow the gold marker."
                : $"Contract: {ContractBook.Describe(s.Contracts[0].Def)}" +
                  (s.Contracts.Count > 1 ? $" (and {s.Contracts.Count - 1} more)" : "") + ". Follow the red beacon; it opens the extraction point.";
            return $"{(s.Drill ? "DRILL" : "RUN")} STARTED: {Clock(s.Length)} on the clock in {city}.\n" + task +
                   "\nRepairs are uncommitted until you extract." + cameOut;
        }

        /// <summary>A story mission's line after a repair lands (mission 1's "m1.fixed"), in his comm box ("" if none).</summary>
        public string RepairLine()
        {
            var m = Session.Mission;
            if (m == null || !StoryLines.Has($"{m.id}.fixed")) return "";
            Speak($"{m.id}.fixed", 4f);
            return StoryLines.Get($"{m.id}.fixed");
        }

        // Mission 1's first dome gets Contribution Man's warning, once ever.
        void OnDomeSpawned(CorruptionField.Hazard h)
        {
            if (Field.Rolling && Session.ClockRunning) SayOnce("storm.first", 4f, ChatterWait, () => Session.ClockRunning && DomeAhead(90f));
            var m = Session.Mission;
            if (m != null && Session.ClockRunning && StoryLines.Has($"{m.id}.dome")) SayOnce($"{m.id}.dome", 4f, ChatterWait, () => Session.ClockRunning && DomeAhead(90f));
        }

        // What a finished mission opened, as the commit screen names it (features not built yet stay quiet).
        static List<string> Opened(MissionDef m)
        {
            var list = new List<string>();
            if (m.unlocks == null) return list;
            foreach (var u in m.unlocks)
            {
                var next = MissionBook.Get(u);
                if (next != null) list.Add($"Mission {next.number} ({next.title})");
                else if (u == "contracts") list.Add("Dispatch's Contracts tab");
                else if (u == "travel") list.Add("Dispatch's Travel tab");
                else if (u == "upgrade") list.Add("the Upgrade terminal");
                else if (u == "archive") list.Add("the Archive terminal");
                else if (u.StartsWith("pages-"))
                {
                    var span = u.Substring(6).Split('-');
                    list.Add(span.Length == 2 && span[0] == span[1] ? $"report page {span[0]} in the Archive" : $"report pages {span[0]}–{span[1]} in the Archive");
                }
                else if (u.StartsWith("lead:") && WorldBook.Side(u.Substring(5)) is SideDef side) list.Add($"a lead: {side.title}");
                else if (u == "shard.weaver") list.Add("the Weaver's memory in the Archive");
                else if (u == "ending") list.Add("the ending");
                else if (u == "credits") list.Add("the credits");
            }
            return list;
        }

        // Unlock lines about something this build has (the Upgrade and Archive terminals; Leads come later).
        static bool Built(string line) => line == "upgrade.intro" || line == "archive.intro";

        /// <summary>The banked score covers the cheapest upgrade left (none left to buy: no).</summary>
        public bool CanAffordUpgrade
        {
            get
            {
                int cheapest = Upgrades.Cheapest(Store.Data);
                return cheapest > 0 && Upgrades.Spendable(Store.Data) >= cheapest;
            }
        }

        // A mission's word on what it opened. The Upgrade terminal's "you've banked enough" only when the score covers a
        // patch; otherwise that it's open, takes score, and another extraction or so gets there.
        string UnlockLine(MissionDef m) =>
            m.unlockLine == "upgrade.intro" && !CanAffordUpgrade && StoryLines.Has("upgrade.intro.short") ? "upgrade.intro.short" : m.unlockLine;

        /// <summary>Mission 3: this repo's crack is a merge conflict (its contract isn't done yet), fixed at the console.</summary>
        public bool PuzzleAt(int repoIndex)
        {
            var m = Session.Mission;
            if (m == null || !m.HasPuzzle || !Session.ClockRunning || repoIndex < 0) return false;
            string repo = game.city.City.repos[repoIndex].id;
            foreach (var c in Session.Contracts) if (!c.Complete && c.Def.repo == repo) return true;
            return false;
        }

        /// <summary>
        /// One sitting at the crack's console, for RepoCityGame's fix: the mission's puzzle (mission 3's merge, mission 5's
        /// link). done(true) when it's solved (then the fix goes on as usual). A start over or walking away is loud: the
        /// alarm, and the two nearest Overwriters come to the tower's door.
        /// </summary>
        public IEnumerator SolveCrack(int repoIndex, System.Action<bool> done)
        {
            var m = Session.Mission;
            string repo = game.city.City.repos[repoIndex].id;
            bool solved = false;
            if (m != null && m.puzzle == "pipes")
            {
                var board = new PipesBoard(Session.RunId + Alarms);
                yield return Pipes.Play(board, $"DEPENDENCY LINK   {repo}", () => Alarm("pipes.fail", "Loose end. They heard that."),
                                        r => solved = r, () => Session.ClockRunning, StoryLines.Has("pipes.intro") ? StoryLines.Get("pipes.intro") : null);
                if (solved)
                {
                    // The link holds: a Dependency Key, for the uplink that needs one.
                    Session.Reward(Items.Of(ItemKind.DependencyKey, $"{Session.RunId}:key"));
                    string doneLine = StoryLines.Has($"{m.id}.puzzle.done") ? $"{m.id}.puzzle.done" : "pipes.done";
                    string key = StoryLines.Has($"{m.id}.key") ? $"{m.id}.key" : "key.got";
                    string bonus = EarnNoHintBonus(Pipes.Hints);
                    if (bonus.Length > 0) hud.Toast(bonus, 4f);
                    Speak(doneLine, 3f);
                    Speak(key, 3.5f);
                }
            }
            else
            {
                var board = new LightsOutBoard(Session.RunId + Alarms);
                yield return Console.Play(board, $"MERGE CONFLICT   {repo}", () => Alarm("m3.puzzle.fail", "Bad merge. That was loud."),
                                          r => solved = r, () => Session.ClockRunning);
                if (solved)
                {
                    string bonus = EarnNoHintBonus(Console.Hints);
                    if (bonus.Length > 0) hud.Toast(bonus, 4f);
                    SayLine("m3.puzzle.done", "Clean merge.", 2.5f);
                }
            }
            done?.Invoke(solved);
        }

        // A console just solved: with no hint in that sitting, the run earns the no-hint bonus (banked with the push).
        // The notice that says so (a toast: it's the game's, not his), or nothing.
        string EarnNoHintBonus(int hints)
        {
            if (hints > 0 || !Session.AddPuzzleBonus(RunSession.NoHintBonus)) return "";
            Store.Data.noHintSolves++; // for the Records
            string score = RunSession.NoHintBonus.ToString();
            return StoryLines.Has("puzzle.nohint") ? StoryLines.Get("puzzle.nohint", ("score", score)) : $"Solved without a hint: +{score} score when you push.";
        }

        // A bad attempt: loud. The two nearest Overwriters head for the door of the tower he's in.
        void Alarm(string line, string fallback)
        {
            Alarms++;
            GameSounds.Play("alarm");
            Flash(0.35f);
            int sent = Squad.Investigate(game.OutdoorPosition, 2);
            SayLine(line, fallback, 3f);
            if (sent > 0) Debug.Log($"Repo City: a bad attempt sent {sent} Overwriter{(sent == 1 ? "" : "s")} to the door");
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
