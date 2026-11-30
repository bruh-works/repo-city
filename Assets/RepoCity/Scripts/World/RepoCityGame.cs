using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity
{
    /// <summary>
    /// Starts a play session: spawns Repo Man (the player, green code) at the plaza and Contribution Man (cyan),
    /// and handles going in and out of buildings, GTA style: walk up to a door, press E, fade, and you're inside
    /// that repo. Interiors are built one at a time, far below the city; an elevator connects their floors.
    /// H calls up the hoverboard outdoors.
    /// </summary>
    public class RepoCityGame : MonoBehaviour
    {
        [Header("Characters (Mesh2Motion human, CC0)")]
        public GameObject characterModel;
        public RuntimeAnimatorController characterController;
        public Material codeSkin;
        public Material codeParticles;
        [Tooltip("Turns the body to face the way it moves (the Mesh2Motion model faces -Z).")]
        public float modelYaw = 180f;
        [ColorUsage(false, true)] public Color repoManColor = new Color(0.25f, 1.7f, 0.55f);
        [ColorUsage(false, true)] public Color contributionManColor = new Color(0.3f, 1.2f, 1.9f);

        [Header("World")]
        public CityBuilder city;
        public Material glowMaterial;
        public Material groundMaterial;
        public Material textMaterial;
        [Tooltip("Data/world.json: the world outline for in-game maps (Natural Earth, public domain).")]
        public TextAsset worldData;
        [Tooltip("RepoCity/RealFacade: real OpenStreetMap buildings dressed in code.")]
        public Material realFacadeMaterial;

        [Header("HUD")]
        [Tooltip("The compass strip at the top of the screen (the Compass object; Set Up City Scene makes it).")]
        public RepoCompass compass;
        [Tooltip("The hoverboard camera's handheld shake (Cinemachine's Handheld_wideangle_mild noise profile).")]
        public Unity.Cinemachine.NoiseSettings boardShake;

        PlayerController player;
        CodeCharacter contributionMan;
        GameHud hud;
        Interior interior;
        int insideRepo = -1;
        CityDoors.Door lastDoorInfo;   // the door Repo Man last went through, in whichever world
        RealCity realCity;
        bool inRealCity;

        public bool InRealCity => inRealCity;
        public RealCity Real => realCity;
        int currentFloor;
        bool busy;
        Material interiorFloor;

        int fixedThisVisit;
        MainMenu menu;
        bool gameStarted, paused, frozenBeforePause;
        float startedAt;

        public bool Paused => paused;
        public bool Started => gameStarted;

        Run.RunDirector runs;
        /// <summary>The Extraction Protocol: the run that starts when Repo Man shifts into a real city.</summary>
        public Run.RunDirector Runs => runs;
        /// <summary>Repo Man is in the middle of something (a door, a shift, a fix, the elevator panel).</summary>
        public bool Busy => busy;
        /// <summary>What the last trip to a real city said when it couldn't get there ("" it got there).</summary>
        public string ShiftFailure { get; private set; } = "";
        public bool Inside => interior != null;
        /// <summary>The music (the hub's, free roam's or a run's loop).</summary>
        public GameMusic Music => music;
        GameMusic music;
        /// <summary>STREAKFALL, the arcade cabinet on the plaza.</summary>
        public global::RepoCity.Arcade.StreakfallMachine Arcade => arcade;
        global::RepoCity.Arcade.StreakfallMachine arcade;
        /// <summary>The repo whose tower he's inside (its index in the city's repos), or -1 outdoors.</summary>
        public int InsideRepo => interior != null ? insideRepo : -1;
        /// <summary>Where Repo Man is in the city: his own position outdoors, or the door he went in by.</summary>
        public Vector3 OutdoorPosition => interior != null ? lastDoorInfo.position : player.transform.position;
        /// <summary>For tests: the door he last came out of or went in by (an arrival's, after a shift).</summary>
        public CityDoors.Door LastDoor => lastDoorInfo;
        /// <summary>For tests: the tower interior he's in (null outside).</summary>
        public Interior CurrentInterior => interior;
        /// <summary>Where a new game starts and every run ends: the middle of the plaza.</summary>
        public Vector3 PlazaSpawn => PlayerStart;
        /// <summary>What the run panel at the top left says (empty outside a run).</summary>
        public string RunHudText => hud != null ? hud.RunText : "";

        CityMap map;
        bool frozenBeforeMap;
        float nextLocation;
        public CityMap Map => map;
        /// <summary>What the HUD's location line says (the street Repo Man is on, in a real city).</summary>
        public string LocationText => hud != null ? hud.LocationText : "";
        public Font LocationFont => hud != null ? hud.LocationFont : null;
        public PlayerController Player => player;
        /// <summary>Contribution Man's comm box: everything he says goes through it.</summary>
        public CommBox Comm => comm;
        CommBox comm;
        /// <summary>The minimap in the bottom-left corner.</summary>
        public MiniMap MiniMap => miniMap;
        MiniMap miniMap;
        public Transform ContributionMan => contributionMan != null && contributionMan.gameObject.activeInHierarchy ? contributionMan.transform : null;

        /// <summary>A spot Repo Man is heading for, set on the map; the map and the compass show it in its own world.</summary>
        /// <summary>A sticky waypoint (the extraction point) stays when Repo Man reaches it; others clear.</summary>
        public class Waypoint { public string world; public Vector3 position; public string label; public int repoIndex = -1; public bool sticky; }
        Waypoint waypoint;
        /// <summary>Goes up whenever the waypoint changes (the compass watches it).</summary>
        public int WaypointVersion { get; private set; }
        /// <summary>"repo-city", or the slug of the real city Repo Man is in.</summary>
        public string WorldKey => inRealCity && realCity != null && realCity.Manifest != null ? realCity.Manifest.slug : "repo-city";
        public Waypoint ActiveWaypoint => waypoint != null && waypoint.world == WorldKey ? waypoint : null;
        /// <summary>The waypoint as the compass and the map show it: gone while the signal's down (mission 4).</summary>
        public Waypoint ShownWaypoint => WaypointDown ? null : ActiveWaypoint;
        /// <summary>Losing signal has taken the waypoint off the compass and the map.</summary>
        public bool WaypointDown { get; private set; }

        /// <summary>
        /// Losing signal (a story mission, by stage): 1 the compass jitters, 2 the map shows only streets and names and the
        /// waypoint goes off, 3 the compass goes too. 0 puts everything back. Street and landmark names always work.
        /// </summary>
        public void SetSignal(int level)
        {
            if (compass != null)
            {
                compass.Jitter = level >= 1 ? 1f : 0f;
                compass.Lost = level >= 3;
            }
            if (map != null) map.Dark = level >= 2;
            bool down = level >= 2;
            if (down == WaypointDown) return;
            WaypointDown = down;
            WaypointVersion++;
        }

        public void SetWaypoint(Vector3 position, string label, int repoIndex, bool sticky = false)
        {
            waypoint = new Waypoint { world = WorldKey, position = position, label = label, repoIndex = repoIndex, sticky = sticky };
            WaypointVersion++;
        }

        public void ClearWaypoint()
        {
            if (waypoint == null) return;
            waypoint = null;
            WaypointVersion++;
        }

        /// <summary>M or Tab during play, outdoors: the map. Repo Man waits while it's open.</summary>
        public void OpenMap()
        {
            if (map == null || map.IsOpen || !gameStarted || paused || busy || interior != null) return;
            frozenBeforeMap = player.Frozen;
            player.Frozen = true;
            if (player.cameraRig != null) player.cameraRig.enabled = false;
            Cursor.lockState = CursorLockMode.None;
            hud.ShowInfo(false);
            map.Open();
        }

        public void CloseMap()
        {
            if (map == null || !map.IsOpen) return;
            map.Close();
            player.Frozen = frozenBeforeMap;
            if (player.cameraRig != null) player.cameraRig.enabled = gameStarted && !paused;
            hud.ShowInfo(gameStarted && !paused);
        }

        // At most this many buildings wait with a flagged bug; Contribution Man rests until Repo Man catches up.
        const int MaxFlagged = 3;

        void Start()
        {
            WebPage.Ensure(); // (the web page's way in: an Esc the browser took, "mute" in the address)
            if (city == null) city = GetComponent<CityBuilder>();
            if (city.Layout == null) city.Build();
            hud = GameHud.Create();
            TouchControls.Ensure(this); // (a phone's on-screen controls: shown on a touch screen only)
            comm = CommBox.Create(hud, this);
            miniMap = MiniMap.Create(hud, this);
            city.Bugs.ShowBeacons(city.GeneratedRoot, glowMaterial);
            InteriorBuilder.TextMaterial = textMaterial;
            WorldMap.Load(worldData);
            interiorFloor = new Material(groundMaterial);
            interiorFloor.SetFloat("_PlazaRadius", 0f);
            interiorFloor.SetFloat("_GridSize", 2f);

            SpawnPlayer();
            SpawnContributionMan();
            if (compass != null) compass.Begin(this, player.transform);
            map = CityMap.Create(this);
            if (GetComponent<PerfProbe>() == null) gameObject.AddComponent<PerfProbe>(); // F3 readout, ?bench tour
            realCity = gameObject.AddComponent<RealCity>();
            realCity.CodeSkin = codeSkin; // a landmark built to its own shape wears the characters' code
            StartCoroutine(realCity.LoadIndex());
            runs = gameObject.AddComponent<Run.RunDirector>();
            runs.Init(this, hud);
            music = GameMusic.Create(this);
            arcade = global::RepoCity.Arcade.StreakfallMachine.Create(this);

            menu = MainMenu.Create(BakedLine());
            menu.onNewGame = () => StartGame();
            menu.onResume = () => SetPaused(false);
            menu.logbookSource = () => runs.Logbook;
            menu.recordsSource = () => runs.Records;
            menu.hasProgress = () => HasProgress;
            menu.onStartOver = () => StartOver();
            menu.onBackToTitle = BackToTitle;
            menu.canReturn = () => inRealCity && (runs.Session.ClockRunning || !runs.Session.InRun); // (a run, or free roam)
            menu.returnFreeRoam = () => inRealCity && !runs.Session.InRun;
            menu.onReturnToCity = ReturnToCity;
            menu.onQuit = Quit;
            menu.onCredits = () => StartCoroutine(TitleCredits());
            EnterTitle();
        }

        Vector3 PlayerStart => new Vector3(0f, 0.1f, -city.settings.plazaRadius * 0.45f);
        Vector3 ContributionManStart => new Vector3(3f, 0f, -city.settings.plazaRadius * 0.3f);

        string BakedLine()
        {
            var when = System.DateTime.TryParse(city.City.bakedAt, out var t) ? t.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) : "";
            return $"Live data: {city.City.repos.Length:N0} public repos from GitHub{(when.Length > 0 ? $", baked {when}" : "")}";
        }

        // ---------- title screen, new game, pause ----------

        void EnterTitle()
        {
            gameStarted = false;
            if (arriving != null) { arriving.End(); arriving = null; } // (a film's last shot cut short: he's whole again)
            player.SetRiding(false);
            player.Frozen = true;
            if (player.cameraRig != null) player.cameraRig.enabled = false;
            hud.ShowInfo(false);
            Cursor.lockState = CursorLockMode.None;
            menu.ShowTitle();
        }

        /// <summary>
        /// New Game over a save with progress (the title screen's, once it has asked; or Dispatch's Story tab once the
        /// story's done): the save is erased, keeping only the Logbook's Records of finished stories, and a new game starts.
        /// </summary>
        public void StartOver(bool instant = false)
        {
            if (gameStarted) BackToTitle(); // a fresh city, the run reset
            runs.StartOver();
            StartGame(instant);
        }

        /// <summary>The title's Credits: the end credits roll over the city (CreditsRoll), then the title again. Esc or B
        /// skips them.</summary>
        IEnumerator TitleCredits()
        {
            if (busy || gameStarted || CreditsRoll.Active) yield break;
            busy = true;
            menu.Hide();
            yield return CreditsRoll.Play(this);
            busy = false;
            if (!gameStarted) menu.ShowTitle();
        }

        /// <summary>New Game: from the title screen into the city. Tests and the benchmark pass instant = true.</summary>
        public void StartGame(bool instant = false)
        {
            if (gameStarted || busy) return;
            if (instant) { BeginPlay(); PlayBegan?.Invoke(); } else StartCoroutine(NewGame());
        }

        /// <summary>The player has control on the plaza: a watched film has turned into play, a skipped one's black
        /// has cleared, a save was continued, or the game was started at once (tests, the benchmark).</summary>
        public event System.Action PlayBegan;

        /// <summary>There's a save to continue: a run played or a mission done. The title offers Continue, and
        /// continuing goes straight to the plaza, with no film.</summary>
        public bool HasProgress
        {
            get { var d = runs.Store.Data; return d.nextRunId > 1 || d.missionsDone.Count > 0; }
        }

        IEnumerator NewGame()
        {
            busy = true;
            menu.Hide();
            yield return FadeTo(1f, 0.4f);
            // The opening film (any key skips it) is for a new game. Continue, which is this same call over a save with
            // progress, goes straight to the plaza from black; New Game over such a save has erased it first (StartOver),
            // so it gets the film again.
            // The film's last shot is the game's own picture: from the green flash that opens it the film calls Arriving
            // every frame and the game draws the shot (OpeningArrival, in LateUpdate), down out of the sky to where the
            // walking camera stands. When the film ends it calls Arrive and play begins on that same picture: no black,
            // nothing to match. Skipped before that shot (or if the film can't load), the city comes up from black.
            if (!HasProgress) yield return OpeningFilm.Play(Arrive, Arriving);
            if (!gameStarted)
            {
                BeginPlay();
                yield return FadeTo(0f, 0.5f);
            }
            busy = false;
            PlayBegan?.Invoke();
            // (A new player gets the tutorial's hints, to Dispatch first; one with progress, Contribution Man's word on the
            // next mission and maybe a nudge: RunDirector.Progress.cs.)
        }

        void BeginPlay()
        {
            menu.Hide();
            gameStarted = true;
            startedAt = Time.time;
            hud.ShowInfo(true);
            if (player.cameraRig != null) { player.cameraRig.enabled = true; player.cameraRig.SnapBehind(); }
            player.Frozen = false;
        }

        /// <summary>
        /// The picture the opening film ends on, which is the first picture of play: Repo Man on his spot on the plaza
        /// facing the kiosks, Contribution Man on his, both standing from the first frame of that pose (or as they are
        /// <paramref name="standing"/> seconds into it). The film's last shot starts from here, drawn by the game
        /// (Arriving) and filmed for the file (Editor/RepoCityOpeningShot.cs).
        /// </summary>
        public void PoseArrival(float standing = 0f)
        {
            player.SetRiding(false);
            player.Teleport(PlayerStart, Quaternion.identity);
            if (player.character != null) player.character.Rewind(standing);
            if (contributionMan != null)
            {
                contributionMan.transform.SetPositionAndRotation(ContributionManStart, Quaternion.Euler(0f, 200f, 0f));
                contributionMan.transform.localScale = Vector3.one;
                contributionMan.Rewind(standing);
            }
        }

        /// <summary>How long the two of them have stood in that pose when the film ends: the length of its last shot,
        /// which begins as they take it (Editor/RepoCityOpeningShot.cs). Play picks their standing up from there.</summary>
        public const float ArrivalStandSeconds = 6.5f;

        OpeningArrival arriving;   // the film's last shot, while the game draws it
        float arrivingSeconds;

        /// <summary>For tests: the game is drawing the film's last shot, and how far into it; and the black over the
        /// picture (0 none, 1 all black).</summary>
        public bool ArrivingNow => arriving != null;
        public float ArrivingSeconds => arriving != null ? arrivingSeconds : -1f;
        public float HudFade => hud != null ? hud.Fade : 0f;

        // The film is this many seconds into its last shot (OpeningFilm calls it every frame from the green flash on).
        // The first call sets the scene: the two of them take their pose, and the black the film was played over is
        // lifted (the film's own green covers that frame). LateUpdate draws the shot.
        void Arriving(float seconds)
        {
            if (arriving == null && !gameStarted)
            {
                PoseArrival();
                hud.Fade = 0f;
                arriving = new OpeningArrival(Camera.main, player.cameraRig, player.transform, player.character);
            }
            arrivingSeconds = seconds;
        }

        // The film is over. If the game drew its last shot, the camera stands where the walking camera will and the two
        // of them have stood ArrivalStandSeconds: play simply begins. If the film showed that shot itself (its last
        // frame is still up, OpeningFilm.Dissolve), the city takes that frame's pose first.
        void Arrive()
        {
            if (arriving != null) { arriving.End(); arriving = null; }
            else PoseArrival(ArrivalStandSeconds);
            BeginPlay();
            hud.Fade = 0f;
        }

        /// <summary>Esc or Start: stops time and opens the pause menu (Resume, Controls, Back to Title).</summary>
        public void SetPaused(bool on)
        {
            if (on == paused || !gameStarted) return;
            paused = on;
            Time.timeScale = on ? 0f : 1f;
            if (player.cameraRig != null) player.cameraRig.enabled = !on;
            if (on)
            {
                frozenBeforePause = player.Frozen;
                player.Frozen = true;
                runs.Store.Save(); // the time played so far, in case the page closes from here
                Cursor.lockState = CursorLockMode.None;
                hud.ShowInfo(false);
                menu.ShowPause();
            }
            else
            {
                player.Frozen = frozenBeforePause;
                hud.ShowInfo(true);
                menu.Hide();
            }
        }

        /// <summary>Return to Repo City (the pause menu, once it's confirmed): mid-run, home at once, nothing from the run kept;
        /// in free roam (the Nov 26 evening playtest), home to the plaza with everything found kept.</summary>
        void ReturnToCity()
        {
            SetPaused(false);
            if (inRealCity && !runs.Session.InRun) { StartCoroutine(HomeFromRoam()); return; }
            if (!runs.Session.ClockRunning) return;
            CloseMap();
            runs.Withdraw();
        }

        /// <summary>Back to Title: a fresh city (every bug open again), Repo Man back on the plaza.</summary>
        void BackToTitle()
        {
            CloseMap();
            ClearWaypoint();
            SetPaused(false);
            comm?.Silence(); // nothing he was saying carries over to the title (or a new game's film)
            StopAllCoroutines();
            runs.ResetRun();
            if (interior != null) { Destroy(interior.root); interior = null; }
            insideRepo = -1;
            busy = false;
            fixedThisVisit = 0;
            hud.Fade = 0f;
            hud.SetTitle("");
            hud.SetMenu("");
            hud.SetFootnote("");
            inRealCity = false;
            realCity.SetVisible(false);
            city.Build();
            city.Bugs.ShowBeacons(city.GeneratedRoot, glowMaterial);
            city.SetVisible(true);
            contributionMan.gameObject.SetActive(true);
            contributionMan.transform.SetPositionAndRotation(ContributionManStart, Quaternion.Euler(0f, 200f, 0f));
            contributionMan.transform.localScale = Vector3.one;
            player.boardAllowed = true;
            player.Teleport(PlayerStart, Quaternion.identity);
            StartCoroutine(ContributionManRounds());
            EnterTitle();
        }

        void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // The title screen's camera: from the plaza's edge, across its rings to the skyline, turning slowly.
        void LateUpdate()
        {
            if (gameStarted || player == null) return;
            // (the film's last shot instead, while the game draws it: the camera on its way down, him compiling)
            if (arriving != null) { arriving.Apply(arrivingSeconds); return; }
            var cam = Camera.main;
            if (cam == null) return;
            float a = GameClock.UnscaledTime * 0.03f, r = city.settings.plazaRadius * 0.8f;
            var at = new Vector3(Mathf.Cos(a) * r, 18f, Mathf.Sin(a) * r);
            var across = new Vector3(-Mathf.Cos(a + 0.35f), 0f, -Mathf.Sin(a + 0.35f));
            cam.transform.position = at;
            cam.transform.LookAt(at + across * 300f + Vector3.up * 30f);
        }

        void SpawnPlayer()
        {
            var go = new GameObject("Repo Man (player)");
            // His own layer (Set Up City Scene adds it): the camera's wall check and the Overwriters' eyes tell him from
            // the buildings by it.
            int layer = LayerMask.NameToLayer("Repo Man");
            if (layer >= 0) go.layer = layer;
            go.transform.position = PlayerStart;
            go.AddComponent<CharacterController>();
            player = go.AddComponent<PlayerController>();
            player.character = CodeCharacter.Create(go.transform, characterModel, characterController, codeSkin, codeParticles, repoManColor, modelYaw);
            // His body (and the board under him) drawn down by the controller's skin, which holds him that far off every
            // floor: his feet on the ground (Hoverboard.Raise puts them on the streets' surface outdoors).
            player.board = Hoverboard.Create(go, go.transform.Find("Code Body"), glowMaterial, codeParticles, repoManColor, player.Skin);
            player.board.Raise = StreetRaise;
            player.findInteraction = FindInteraction;

            var cam = Camera.main;
            var fly = cam.GetComponent<FlyCamera>();
            if (fly != null) fly.enabled = false;
            var rig = cam.GetComponent<ThirdPersonCamera>();
            if (rig == null) rig = cam.gameObject.AddComponent<ThirdPersonCamera>();
            rig.target = go.transform;
            player.cameraRig = rig;
            rig.SnapBehind();
            // On the board, the skate-style camera (Cinemachine); walking stays the rig's.
            BoardCamera.Create(player, rig, boardShake);
        }

        /// <summary>A code character in this colour (the kiosks' keepers), made as Repo Man and Contribution Man are.</summary>
        public CodeCharacter SpawnCharacter(Transform parent, Color color) =>
            CodeCharacter.Create(parent, characterModel, characterController, codeSkin, codeParticles, color, modelYaw);

        void SpawnContributionMan()
        {
            var go = new GameObject("Contribution Man");
            go.transform.SetPositionAndRotation(ContributionManStart, Quaternion.Euler(0f, 200f, 0f));
            contributionMan = CodeCharacter.Create(go.transform, characterModel, characterController, codeSkin, codeParticles, contributionManColor, modelYaw);
            StartCoroutine(ContributionManRounds());
        }

        /// <summary>
        /// Contribution Man's rounds: every so often he glitches over to a building near Repo Man whose repo has open
        /// good first issues, points at it, and flags one. That window flares red and its floor slides out of line.
        /// He rests while three buildings are waiting, and while Repo Man is inside.
        /// </summary>
        IEnumerator ContributionManRounds()
        {
            yield return new WaitForSeconds(4f);
            while (true)
            {
                if (!gameStarted || paused || inRealCity || Time.time - startedAt < 4f || interior != null || busy || city.Bugs.FlaggedCount >= MaxFlagged ||
                    runs.CounterOpen)
                {
                    yield return new WaitForSeconds(2f);
                    continue;
                }
                int door = PickBugDoor(player.transform.position);
                if (door < 0) { yield return new WaitForSeconds(5f); continue; }

                var d = city.Doors[door];
                yield return PhaseTo(contributionMan.transform, d.position + d.outward * 2.4f, Quaternion.LookRotation(-d.outward));
                contributionMan.Play(CodeCharacter.Action.Interact);
                yield return new WaitForSeconds(1.1f);
                if (interior == null && !inRealCity && city.Bugs.Highlight(d.repoIndex)) // not if Repo Man shifted away meanwhile
                    hud.Toast($"BUG FLAGGED: {city.City.repos[d.repoIndex].id}   {city.Bugs.NextLabel(d.repoIndex)}", 4.5f);
                yield return new WaitForSeconds(Random.Range(12f, 20f));
            }
        }

        // A building with open bugs that isn't flagged yet: one of the six nearest to Repo Man, not right next to him.
        int PickBugDoor(Vector3 from)
        {
            var near = new List<(float dist, int door)>();
            for (int i = 0; i < city.Doors.Count; i++)
            {
                int r = city.Doors[i].repoIndex;
                if (city.Bugs.Remaining(r) <= 0 || city.Bugs.IsFlagged(r)) continue;
                float dist = Vector3.Distance(from, city.Doors[i].position);
                if (dist > 25f) near.Add((dist, i));
            }
            if (near.Count == 0) return -1;
            near.Sort((a, b) => a.dist.CompareTo(b.dist));
            return near[Random.Range(0, Mathf.Min(6, near.Count))].door;
        }

        // A digital jump: he thins out in flickers, is gone, and resolves at the other end.
        static IEnumerator PhaseTo(Transform who, Vector3 position, Quaternion rotation)
        {
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { Glitch(who, 1f - t / 0.35f); yield return null; }
            who.SetPositionAndRotation(position, rotation);
            for (float t = 0f; t < 0.35f; t += Time.deltaTime) { Glitch(who, t / 0.35f); yield return null; }
            who.localScale = Vector3.one;
        }

        static void Glitch(Transform who, float amount)
        {
            float jitter = Random.value < 0.35f ? Random.Range(0.4f, 1.6f) : 1f;
            float thin = Mathf.Lerp(0.05f, 1f, amount) * jitter;
            who.localScale = new Vector3(thin, Mathf.Max(0.02f, amount), thin);
        }

        Interaction FindInteraction(Vector3 position)
        {
            if (busy) return null;
            if (interior != null)
            {
                var repoId = city.City.repos[insideRepo].id;
                if (Near(position, interior.exit))
                    return new Interaction { prompt = $"{Buttons.Interact}  Leave {repoId}", run = () => StartCoroutine(Leave()) };
                // The origin table: shift between Repo City and this repo's real city.
                if (interior.origin != null && Near(position, interior.origin))
                {
                    if (inRealCity)
                        return new Interaction
                        {
                            prompt = runs.Session.ClockRunning ? $"{Buttons.Interact}  Shift back to Repo City without extracting (the run fails)" : $"{Buttons.Interact}  Shift back to Repo City",
                            run = () => StartCoroutine(Shift(null))
                        };
                    var real = realCity.CityOf(repoId);
                    if (real != null)
                        return new Interaction { prompt = $"{Buttons.Interact}  Shift to {real.name}: walk its real streets", run = () => StartCoroutine(Shift(real)) };
                }
                foreach (var floor in interior.floors)
                    if (floor.elevator != null && Near(position, floor.elevator))
                    {
                        int from = floor.elevator.elevatorFloor;
                        return new Interaction { prompt = $"{Buttons.Interact}  Elevator", run = () => StartCoroutine(Elevator(from)) };
                    }
                foreach (var spot in interior.spots)
                    if (spot.bug != null && !spot.bug.Fixed && Near(position, spot))
                    {
                        var bug = spot.bug;
                        return new Interaction { prompt = $"{Buttons.Interact}  Fix this bug", run = () => StartCoroutine(FixBug(bug)) };
                    }
                return null;
            }

            if (player.Riding) return null; // step off the board (H) to go in
            var dispatch = runs.DispatchInteraction(position); // the Dispatch terminal on the plaza
            if (dispatch != null) return dispatch;
            var upgrade = runs.UpgradeInteraction(position); // the Upgrade terminal, across the plaza
            if (upgrade != null) return upgrade;
            var play = arcade != null ? arcade.Use(position) : null; // STREAKFALL, the arcade cabinet on the plaza
            if (play != null) return play;
            var archive = runs.ArchiveInteraction(position); // the Archive terminal, by the Dispatch desk
            if (archive != null) return archive;
            var page = runs.PageInteraction(position); // a report page in front of its tower
            if (page != null) return page;
            var shard = runs.ShardInteraction(position); // a mission's Core Shard
            if (shard != null) return shard;
            var packet = runs.PacketInteraction(position); // a rumor packet riding the street (free roam)
            if (packet != null) return packet;
            var ghost = runs.GhostInteraction(position); // the city's ghost (free roam)
            if (ghost != null) return ghost;
            var pickup = runs.PickupInteraction(position); // something an Overwriter knocked out of his memory
            if (pickup != null) return pickup;
            var doors = inRealCity ? realCity.Doors : city.Doors;
            int door = CityDoors.Nearest(doors, position, 2.6f);
            if (door < 0) return null;
            var d = doors[door];
            int ri = d.repoIndex;
            var repo = city.City.repos[ri];
            int open = city.Bugs.Remaining(ri);
            string bugs = open > 0 ? $"   {open} bug{(open == 1 ? "" : "s")}{(city.Bugs.IsFlagged(ri) ? ", flagged" : "")}"
                        : city.Bugs.AllClear(ri) ? "   all clear" : "";
            return new Interaction { prompt = $"{Buttons.Interact}  Enter {repo.id}   ({repo.stars:N0} stars)   {repo.ShortPlace}{bugs}", run = () => StartCoroutine(Enter(d)) };
        }

        public Color DistrictColor(RepoInfo repo)
        {
            var wedge = city.Layout.wedges.Find(w => w.key == repo.group);
            return wedge != null ? wedge.color : Color.green;
        }

        /// <summary>
        /// The SHIFT between worlds, from a repo's origin table: into its real city (real OpenStreetMap streets rebuilt
        /// in code, walked out of the same repo's tower there), or back to Repo City (out of its building's door).
        /// A table's shift is free roam: no clock, no Overwriters, nothing paid, and going back costs nothing. Only the
        /// Dispatch terminal deploys a mission (dispatched), with its clock, contracts and obstacles.
        /// </summary>
        IEnumerator Shift(RealCityEntry to, bool dispatched = false, Run.MissionDef mission = null)
        {
            // During a run, shifting back without extracting abandons it: the run fails, and the run director brings
            // Repo Man home to the plaza.
            if (to == null && runs.Session.InRun)
            {
                if (runs.Session.ClockRunning) runs.Session.Abandon();
                while (runs.Session.InRun) yield return null;
                yield break;
            }
            busy = true;
            player.Frozen = true;
            clockWaits = false;
            int repo = insideRepo;
            yield return FadeTo(1f, 0.45f);
            // The Dispatch terminal deploys Repo Man on a mission: a run starts (the clock waits until he's standing in it).
            bool deploying = to != null && dispatched && runs.Session.Deploy(to.name, mission);
            if (to != null)
            {
                ShiftFailure = "";
                hud.SetTitle($"Shifting to {to.name}...");
                yield return realCity.Build(to.slug, city, realFacadeMaterial, city.roadMaterial, groundMaterial, glowMaterial);
            }
            bool toReal = to != null && realCity.Built;
            CityDoors.Door door = default;
            bool found = toReal ? realCity.TryDoor(repo, out door) : TryCodeDoor(repo, out door);
            // No building near the city's center was big enough to be this repo's tower (the map can be thin there):
            // come out of the most-starred repo's tower instead.
            bool borrowed = false;
            if (!found && toReal && realCity.Doors.Count > 0) { door = realCity.Doors[0]; found = borrowed = true; }
            if (!found) toReal = false;
            // Only the real city switched on from here (the screen is black): the checks for doors he can walk away from,
            // the contracts' doors and the arrival must see its buildings and nothing of Repo City's.
            if (toReal) { city.SetVisible(false); realCity.SetVisible(true); }
            // Never out of a door in a closed courtyard: the nearest door he can walk away from instead.
            if (toReal) door = runs.Accessible(door);
            if (!toReal && !TryCodeDoor(repo, out door)) door = lastDoorInfo;
            if (deploying && !toReal) { runs.Session.Cancel(); deploying = false; } // the city didn't load: no run
            // The run's contracts. From a repo's own table: the ones nearest its tower. From the Dispatch terminal: come
            // out of a tower a short walk from the first contract.
            List<Run.ContractDef> contracts = null;
            if (deploying)
            {
                contracts = runs.PickContracts(null);
                door = runs.PickArrival(contracts);
                found = true;
                borrowed = false;
            }
            else if (dispatched && !toReal) door = new CityDoors.Door { position = PlayerStart, outward = Vector3.forward };

            if (interior != null) { Destroy(interior.root); interior = null; }
            inRealCity = toReal;
            city.SetVisible(!toReal);
            realCity.SetVisible(toReal);
            contributionMan.gameObject.SetActive(!toReal);
            lastDoorInfo = door;
            // (out past anything the door opens into: the Nov 26 evening playtest's arrivals inside buildings he couldn't see)
            var outward = door.outward;
            var outAt = toReal ? realCity.ExitSpot(door, 3f, out outward) : door.position + door.outward * 3f;
            player.Teleport(outAt + Vector3.up * 0.1f, Quaternion.LookRotation(outward));
            player.boardAllowed = true;
            insideRepo = -1;
            hud.SetTitle(""); // (no "<city>: real streets" any more: in a run, the time left takes its place)
            hud.SetFootnote(toReal ? $"Map data {realCity.Manifest.attribution}" : "");
            // A mission that starts in its arrival tower's lobby (mission 4): built now, under the black; its clock waits for
            // him to step out onto the street (Leave).
            bool lobby = deploying && toReal && mission != null && mission.startInside;
            if (lobby) StartInLobby(door);
            yield return FadeTo(0f, 0.6f);
            player.Frozen = false;
            busy = false;
            string cameOut = borrowed && repo >= 0 ? $"\n({city.City.repos[repo].id} has no tower here; you came out at {city.City.repos[door.repoIndex].id}'s.)" : "";
            if (deploying)
            {
                // The clock starts now (in a lobby, as he steps out). With no contract to take (nothing to repair here), the
                // exit opens right away.
                if (lobby) { clockWaits = true; clockContracts = contracts; }
                else runs.Session.Arrived(contracts);
                runs.BeginRun(cameOut); // the Logbook gets the whole brief; he gives the short one
                yield break;
            }
            // Free roam: a Logbook entry for the visit, and his word on the city (or the lead being followed here).
            if (toReal) runs.BeginVisit(realCity.Manifest.name, realCity.Manifest.slug, realCity.Doors.Count, cameOut);
            else if (to != null)
            {
                // Say what happened: a map that wouldn't download (the connection, or the page's server) isn't a city the
                // game doesn't have. From Dispatch, the mission didn't start (no time was lost: the run was cancelled).
                bool lost = realCity.FailedDownload.Length > 0;
                ShiftFailure = lost
                    ? $"Couldn't download {to.name}'s map. Check your connection{(dispatched ? ". The mission hasn't started." : " and try again.")}"
                    : $"{to.name} isn't ready yet.{(dispatched ? " The mission hasn't started." : "")} Back in Repo City.";
                hud.Toast(ShiftFailure, 8f);
            }
            else runs.EndVisit();
        }

        /// <summary>
        /// The end of a run (the run director calls it): fade out, back to Repo City in the middle of the plaza (always a
        /// safe spot), then the run's report. An action in progress (a fix, a door) finishes first.
        /// </summary>
        public IEnumerator ReturnToHub(string report, float seconds)
        {
            while (busy) yield return null;
            busy = true;
            player.Frozen = true;
            CloseMap();
            yield return FadeTo(1f, 0.6f);
            player.SetRiding(false);
            if (interior != null) { Destroy(interior.root); interior = null; }
            insideRepo = -1;
            fixedThisVisit = 0;
            inRealCity = false;
            realCity.SetVisible(false);
            city.SetVisible(true);
            contributionMan.gameObject.SetActive(true);
            player.boardAllowed = true;
            player.Teleport(PlayerStart, Quaternion.identity);
            if (player.cameraRig != null) player.cameraRig.SnapBehind();
            hud.SetTitle("");
            hud.SetFootnote("");
            hud.SetMenu("");
            yield return FadeTo(0f, 0.6f);
            player.Frozen = false;
            busy = false;
            if (!string.IsNullOrEmpty(report)) hud.Toast(report, seconds);
        }

        /// <summary>
        /// For the web build's city tour (?cities): shift straight into a real city (or back to Repo City with null),
        /// as if from that repo's origin table, without walking in first.
        /// </summary>
        public IEnumerator ShiftFromRepo(RealCityEntry to, int repoIndex)
        {
            if (busy || !gameStarted) yield break;
            CloseMap();
            insideRepo = repoIndex;
            yield return Shift(to);
        }

        /// <summary>
        /// The Dispatch terminal's deploy: into a real city, coming out of a tower a short walk from the first contract. A
        /// story mission (the Story tab) sets the run's clock, contracts and obstacles; without one it's a contract run.
        /// </summary>
        public IEnumerator Deploy(RealCityEntry to, Run.MissionDef mission = null)
        {
            if (busy || !gameStarted || inRealCity || interior != null) yield break;
            CloseMap();
            insideRepo = -1;
            yield return Shift(to, dispatched: true, mission: mission);
        }

        /// <summary>Dispatch's Travel tab: free roam in a real city (no run), out of its first tower; any table brings him back.</summary>
        public IEnumerator Travel(RealCityEntry to)
        {
            if (busy || !gameStarted || inRealCity || interior != null) yield break;
            CloseMap();
            insideRepo = -1;
            yield return Shift(to);
        }

        /// <summary>
        /// Home from free roam (the pause menu's Return to Repo City, or a free-roam uplink: the Nov 26 evening playtest): to
        /// the plaza, the visit's end said and filed as from a tower's table, everything found kept.
        /// </summary>
        public IEnumerator HomeFromRoam()
        {
            if (busy || !gameStarted || !inRealCity || runs.Session.InRun) yield break;
            CloseMap();
            insideRepo = -1;
            yield return Shift(null, dispatched: true); // (dispatched home: the plaza)
        }

        /// <summary>For the web build's run test: out of the building he's in, by its door, as E at the exit does it.</summary>
        public IEnumerator LeaveBuilding()
        {
            if (interior == null || busy) yield break;
            yield return Leave();
        }

        bool TryCodeDoor(int repo, out CityDoors.Door door)
        {
            foreach (var d in city.Doors) if (d.repoIndex == repo) { door = d; return true; }
            door = default;
            return false;
        }

        static bool Near(Vector3 p, InteriorSpot spot)
        {
            var d = spot.position - p;
            if (Mathf.Abs(d.y) > 2.5f) return false; // different floor
            d.y = 0f;
            return d.sqrMagnitude < spot.radius * spot.radius;
        }

        IEnumerator Enter(CityDoors.Door door)
        {
            busy = true;
            player.Frozen = true;
            player.SetRiding(false);
            player.boardAllowed = false;
            lastDoorInfo = door;
            insideRepo = door.repoIndex;
            player.transform.rotation = Quaternion.LookRotation(-door.outward);
            player.character.Play(CodeCharacter.Action.OpenDoor);
            yield return new WaitForSeconds(0.9f);
            yield return FadeTo(1f, 0.35f);

            var repo = city.City.repos[insideRepo];
            interior = InteriorBuilder.Build(repo, DistrictColor(repo), glowMaterial, interiorFloor, city.Bugs.OpenBugs(insideRepo));
            fixedThisVisit = 0;
            currentFloor = 0;
            city.SetVisible(false);
            realCity.SetVisible(false);
            contributionMan.gameObject.SetActive(false);
            player.Teleport(interior.spawn, interior.spawnRotation);
            if (player.board != null) player.board.Raise = 0f; // (on the lobby's floor from this frame)
            // Out of the door-opening while the screen is black, so he's standing as it fades in and walks from his first
            // step (the Nov 29 playtest: he glided into every lobby). Its clip runs 4.5 s and hands back to walking only
            // at its end, about 2.8 s after he can move in here; on the street it plays as before.
            player.character.StopAction(0f);
            hud.SetTitle(repo.id);

            yield return FadeTo(0f, 0.35f);
            player.Frozen = false;
            busy = false;
        }

        // A mission that starts in its arrival tower's lobby: its clock waits for the street, and the contracts it starts with.
        bool clockWaits;
        List<Run.ContractDef> clockContracts;
        /// <summary>For tests: he's in a mission's starting lobby, its clock waiting for him to step out.</summary>
        public bool ClockWaitsForStreet => clockWaits;

        // In the tower's lobby (a mission that starts inside: the Nov 26 evening playtest's mission 4 put him inside a
        // building's walls, which draw only from outside), facing its door, the city hidden as inside any tower; E at the
        // door takes him out as usual.
        void StartInLobby(CityDoors.Door door)
        {
            insideRepo = door.repoIndex;
            var repo = city.City.repos[insideRepo];
            interior = InteriorBuilder.Build(repo, DistrictColor(repo), glowMaterial, interiorFloor, city.Bugs.OpenBugs(insideRepo));
            fixedThisVisit = 0;
            currentFloor = 0;
            city.SetVisible(false);
            realCity.SetVisible(false);
            contributionMan.gameObject.SetActive(false);
            var toDoor = interior.exit.position - interior.spawn;
            toDoor.y = 0f;
            player.Teleport(interior.spawn, toDoor.sqrMagnitude > 0.01f ? Quaternion.LookRotation(toDoor.normalized) : interior.spawnRotation);
            if (player.board != null) player.board.Raise = 0f;
            player.boardAllowed = false;
            if (player.cameraRig != null) player.cameraRig.SnapBehind();
            hud.SetTitle(repo.id);
        }

        IEnumerator Leave()
        {
            busy = true;
            player.Frozen = true;
            yield return FadeTo(1f, 0.35f);
            Destroy(interior.root);
            interior = null;
            city.SetVisible(!inRealCity);
            realCity.SetVisible(inRealCity);
            contributionMan.gameObject.SetActive(!inRealCity);
            var door = lastDoorInfo;
            int left = insideRepo;
            bool fixedSome = fixedThisVisit > 0;
            bool fixCam = fixedSome && !inRealCity; // the fix animation plays on Repo City's facades
            if (fixCam)
            {
                // Come out across the street, facing the building and looking up, to watch the fix land.
                player.Teleport(door.position + door.outward * 11f + Vector3.up * 0.1f, Quaternion.LookRotation(-door.outward));
                player.cameraRig.SetPitch(-22f);
                player.cameraRig.distance = 9f;
            }
            else
            {
                // (out past anything the door opens into, in a real city: a podium the tower stands in, say)
                var outward = door.outward;
                var outAt = inRealCity ? realCity.ExitSpot(door, 2.2f, out outward) : door.position + door.outward * 2.2f;
                player.Teleport(outAt + Vector3.up * 0.1f, Quaternion.LookRotation(outward));
            }
            player.boardAllowed = true;
            hud.SetTitle("");
            insideRepo = -1;
            yield return FadeTo(0f, 0.35f);
            // A mission that started in this lobby: its clock starts as he steps out onto the street.
            if (clockWaits)
            {
                clockWaits = false;
                runs.Session.Arrived(clockContracts);
                clockContracts = null;
            }
            if (fixedSome)
            {
                var id = city.City.repos[left].id;
                hud.Toast(city.Bugs.AllClear(left) ? $"All clear: {id}" : $"Fixed {fixedThisVisit} bug{(fixedThisVisit == 1 ? "" : "s")} in {id}", 3.5f);
            }
            if (fixCam)
            {
                yield return FixCam(left, door);
                player.cameraRig.distance = 5.5f;
            }
            player.Frozen = false;
            busy = false;
        }

        /// <summary>
        /// A short look at the building as the fix lands: the camera glides back to frame it from the fixed window
        /// to the roof, then the window turns green, the floor slides back, the pulse runs up and the roof lights.
        /// </summary>
        IEnumerator FixCam(int repo, CityDoors.Door door)
        {
            var rig = player.cameraRig;
            int li = city.Layout.lots.FindIndex(l => l.repoIndex == repo);
            if (rig == null || li < 0) { city.Bugs.Replay(repo); yield break; }
            var cam = rig.transform;
            float roof = city.Layout.lots[li].height;
            var window = city.Bugs.WindowPosition(repo);
            float span = Mathf.Max(roof - window.y, 10f);
            // Look at the middle of the building from a little above its roof, so the roof's light shows too.
            var look = new Vector3(window.x, window.y + span * 0.45f, window.z);
            var to = look + door.outward * Mathf.Clamp(span * 1.25f + 12f, 24f, 90f);
            to.y = roof + Mathf.Max(6f, span * 0.35f);
            var toRot = Quaternion.LookRotation(look - to);
            var from = cam.position;
            var fromRot = cam.rotation;
            rig.enabled = false;
            for (float t = 0f; t < 0.7f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 0.7f);
                cam.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(fromRot, toRot, k));
                yield return null;
            }
            cam.SetPositionAndRotation(to, toRot);
            city.Bugs.Replay(repo); // now, in view
            yield return new WaitForSeconds(2.4f);
            rig.enabled = true;
            rig.SnapBehind();
        }

        /// <summary>For tests: the elevator panel is up; and leave it as if Esc were pressed.</summary>
        public bool ElevatorOpen { get; private set; }
        public void TestCancelElevator() => elevatorCancel = true;
        bool elevatorCancel;

        /// <summary>The elevator panel: W/S or number keys to pick a floor, E to ride, Esc to cancel.</summary>
        IEnumerator Elevator(int fromFloor)
        {
            busy = true;
            ElevatorOpen = true;
            elevatorCancel = false;
            player.Frozen = true;
            int count = interior.floors.Count;
            int selected = fromFloor;
            bool go = false;
            yield return null; // don't let the E that opened the panel also confirm it

            while (true)
            {
                var sb = new StringBuilder("ELEVATOR\n");
                sb.Append(Buttons.Pad ? $"{Buttons.UpDown} to choose, {Buttons.Confirm} to go, {Buttons.Back} to cancel\n\n" : "W/S or 0-9 to choose, E to go, Esc to cancel\n\n");
                for (int i = count - 1; i >= 0; i--)
                {
                    sb.Append(i == selected ? ">  " : "    ");
                    sb.Append(i == 0 ? "L   Lobby" : $"{i}   {interior.floors[i].name}");
                    if (i == fromFloor) sb.Append("   (here)");
                    sb.Append('\n');
                }
                hud.SetMenu(sb.ToString());

                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if (elevatorCancel) break;
                if (kb != null)
                {
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) selected = Mathf.Min(count - 1, selected + 1);
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (kb[Key.Digit0].wasPressedThisFrame) selected = 0;
                    for (int d = 1; d <= 9 && d < count; d++)
                        if (kb[(Key)((int)Key.Digit1 + d - 1)].wasPressedThisFrame) selected = d;
                    if (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame) break;
                    if (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) { go = true; break; }
                }
                if (pad != null)
                {
                    if (Buttons.NavUp) selected = Mathf.Min(count - 1, selected + 1); // (the d-pad or the stick, repeating)
                    if (Buttons.NavDown) selected = Mathf.Max(0, selected - 1);
                    if (pad.buttonEast.wasPressedThisFrame) break;
                    if (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame) { go = true; break; }
                }
                yield return null;
            }
            hud.SetMenu("");
            ElevatorOpen = false;

            if (go && selected != fromFloor)
            {
                yield return FadeTo(1f, 0.3f);
                var floor = interior.floors[selected];
                player.Teleport(floor.arrival, floor.arrivalRotation);
                currentFloor = selected;
                var repoId = city.City.repos[insideRepo].id;
                hud.SetTitle(selected == 0 ? repoId : $"{repoId}   floor {selected}: {floor.name}");
                yield return new WaitForSeconds(0.25f);
                yield return FadeTo(0f, 0.3f);
            }
            player.Frozen = false;
            busy = false;
        }

        IEnumerator FixBug(BugMarker bug)
        {
            busy = true;
            player.Frozen = true;
            var look = bug.transform.position - player.transform.position;
            look.y = 0f;
            if (look.sqrMagnitude > 0.01f) player.transform.rotation = Quaternion.LookRotation(look);
            // Missions 3 and 5: this crack is fixed at a console (a merge, a link). Walking away leaves it broken.
            if (runs.PuzzleAt(insideRepo))
            {
                bool merged = false;
                yield return runs.SolveCrack(insideRepo, solved => merged = solved);
                if (!merged)
                {
                    player.Frozen = false;
                    busy = false;
                    yield break;
                }
            }
            player.character.Play(CodeCharacter.Action.FixBug);
            yield return new WaitForSeconds(3.5f);
            bug.Fix();
            string issue = city.Bugs.Fix(insideRepo);
            fixedThisVisit++;
            // In a run, the repair goes on the run's bus: the first one opens the extraction point.
            var run = runs.Session;
            if (run.ClockRunning)
            {
                bool wasOpen = run.ExtractionOpen;
                int carried = run.Memory.Count, done = run.ContractsDone;
                run.Bus.Raise(new Run.BugFixed { runId = run.RunId, repoId = city.City.repos[insideRepo].id, issue = issue });
                string reward = run.Memory.Count > carried
                    ? $"+ Commit Fragment (2).   Memory {run.Memory.Used}/{run.Memory.Capacity}, uncommitted until you extract."
                    : run.PendingOffer.HasValue ? "Memory is full: replace something, or leave the Commit Fragment." : "";
                string contract = run.ContractsDone > done ? $"Contract complete ({run.ContractsDone} of {run.Contracts.Count}). " : "";
                runs.Repaired(issue, contract, reward, !wasOpen && run.ExtractionOpen, run.ContractsDone > done);
            }
            else if (inRealCity)
            {
                hud.Toast($"Fixed {issue}", 3f);
                runs.Speak("free.fix", 4.5f); // free roam: it heals, but pays nothing
            }
            else hud.Toast($"FIXED {GameHud.Clip(issue, 48)}   +1 contribution{(city.Bugs.AllClear(insideRepo) ? "   That's every bug here" : "")}", 3.5f);
            yield return new WaitForSeconds(2.6f); // let the kneeling animation finish before walking off
            player.Frozen = false;
            busy = false;
        }

        IEnumerator FadeTo(float target, float seconds)
        {
            float start = hud.Fade;
            for (float t = 0f; t < seconds; t += GameClock.UnscaledDelta)
            {
                hud.Fade = Mathf.Lerp(start, target, t / seconds);
                yield return null;
            }
            hud.Fade = target;
        }

        /// <summary>How far over the ground the streets are drawn (CityMeshes' roads 3 cm up, a real city's from 3 cm): outdoors
        /// his feet are drawn on that surface, not in it (Hoverboard.Raise); inside, on a lobby's floor, none.</summary>
        public const float StreetRaise = 0.03f;

        void Update()
        {
            city.Bugs?.Flush();
            if (hud == null || player == null) return;
            if (player.board != null) player.board.Raise = interior != null ? 0f : StreetRaise;
            // Time played, for the Records: in the city, not paused.
            if (gameStarted && !paused && runs != null && runs.Store != null) runs.Store.Data.playSeconds += GameClock.UnscaledDelta;

            // Esc / Start pauses during play (not mid-action: Esc also closes the elevator panel).
            // Esc / B inside Controls or Credits goes back.
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (map != null && map.TakesKeys) kb = null; // the map's search box is being typed in: M, Tab and Esc are text
            bool esc = kb != null && kb.escapeKey.wasPressedThisFrame;
            bool mapKey = (kb != null && (kb.mKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame)) || (pad != null && pad.selectButton.wasPressedThisFrame) ||
                          (pad is UnityEngine.InputSystem.DualShock.DualShockGamepad ps && ps.touchpadButton.wasPressedThisFrame); // (its touchpad too, on the desktop)
            bool mapOpen = map != null && map.IsOpen;
            bool logKey = kb != null && kb.lKey.wasPressedThisFrame; // the Logbook (Dispatch has L for its loadout)
            if (CreditsRoll.Active) { } // the end credits take Esc and B for themselves (they skip), and nothing opens over them
            else if (mapOpen)
            {
                // The map takes Esc, Start and B for itself: they close it.
                if (esc || mapKey || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)) || !gameStarted || busy || interior != null)
                    CloseMap();
            }
            else if (menu != null && menu.IsOpen && menu.InSubPanel && (esc || (pad != null && pad.buttonEast.wasPressedThisFrame) || (logKey && menu.LogbookOpen)))
                menu.Back();
            else if (hud.Wheel != null && hud.Wheel.Open && (esc || (pad != null && pad.buttonEast.wasPressedThisFrame)))
                hud.Wheel.Close(false); // Esc or B folds the tool circle first
            else if (logKey && gameStarted && !paused && !busy && !runs.MenuOpen)
            {
                SetPaused(true);
                menu.ShowLogbook(true);
            }
            else if (gameStarted && (paused || !busy) && !runs.MenuOpen && (esc || (pad != null && pad.startButton.wasPressedThisFrame)))
                SetPaused(!paused); // a run menu (Dispatch, Replace/Leave, the commit) takes Esc for itself
            else if (mapKey && !runs.MenuOpen)
                OpenMap();
            string prompt = player.Current?.prompt;
            if (prompt == null && !busy && runs.Prompt != null) prompt = runs.Prompt; // the extraction ring
            if (prompt == null && interior == null && !busy) prompt = player.Riding ? $"{Buttons.Board}  Step off the board" : null;
            hud.SetPrompt(prompt);

            // Where Repo Man is: in a real city, the street he's on (its real OpenStreetMap name) and the city.
            if (GameClock.UnscaledTime >= nextLocation)
            {
                nextLocation = GameClock.UnscaledTime + 0.25f;
                string where = "";
                if (inRealCity && interior == null && realCity.Built && realCity.Names != null)
                {
                    string street = realCity.Names.NameAt(player.transform.position, 30f, out _);
                    where = street != null ? $"{street}\n<size=20>{realCity.Manifest.name}</size>" : realCity.Manifest.name;
                }
                hud.SetLocation(where);
            }

            // Reaching the waypoint clears it.
            var wp = ActiveWaypoint;
            if (wp != null && !wp.sticky && gameStarted && interior == null && !busy && !(map != null && map.IsOpen))
            {
                var to = wp.position - player.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude < 8f * 8f)
                {
                    hud.Toast($"Waypoint reached: {wp.label}", 3f);
                    ClearWaypoint();
                }
            }

            // The compass shows outdoors during play (not in menus, on the map, inside buildings or through a fade);
            // the title moves down out of its way.
            bool compassOn = compass != null && gameStarted && !paused && interior == null && hud.Fade < 0.05f && !(map != null && map.IsOpen) &&
                             !runs.CounterOpen && !CreditsRoll.Active; // (not at a kiosk's counter: his view's there; nor under the credits)
            if (compass != null) compass.SetShown(compassOn);
            // The time left in a run: under the compass outdoors. Inside a building (no compass) the title (its repo, the
            // floor) keeps the top, clear of the room's own sign, and the clock goes under it.
            float top = compassOn ? -112f : -24f;
            if (!compassOn && hud.TitleText.Length > 0)
            {
                hud.SetTitleTop(top);
                hud.SetClockTop(top - 52f);
            }
            else
            {
                hud.SetClockTop(top);
                hud.SetTitleTop(hud.ClockShown ? top - GameHud.ClockPlateHeight - 4f : compassOn ? -150f : -40f);
            }
        }
    }
}
