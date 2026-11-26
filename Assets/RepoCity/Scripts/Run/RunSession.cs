using System;
using System.Collections.Generic;
using GenericEventBus;
using UnityEngine;
using UnityHFSM;

namespace RepoCity.Run
{
    /// <summary>Where a run is. Repo City is the hub; a real city is the extraction zone.</summary>
    public enum RunState { Hub, Deploying, Active, Extracting, Success, Failed }

    /// <summary>What can happen to a run from outside (the shift, the hold, the table, the return).</summary>
    public enum RunTrigger { Deploy, Arrived, Cancel, ExtractStart, ExtractCancel, Abandon, Returned }

    /// <summary>How a run ended. Withdrawn: Return to Repo City, from the pause menu (nothing kept, and not a loss).</summary>
    public enum RunEnd { None, Extracted, OutOfTime, IntegrityLost, Abandoned, Withdrawn }

    /// <summary>Events on the run's bus (PeturDarri/GenericEventBus). Each carries the run it belongs to.</summary>
    public interface IRunEvent { }
    public struct BugFixed : IRunEvent { public int runId; public string repoId; public string issue; }
    public struct RunStarted : IRunEvent { public int runId; public string city; public float length; }
    public struct ExtractionOpened : IRunEvent { public int runId; public bool becauseNothingToRepair; }
    public struct StageChanged : IRunEvent { public int runId; public int stage; }
    public struct ItemTaken : IRunEvent { public int runId; public MemoryItem item; public bool replaced; public MemoryItem dropped; }
    public struct RewardOffered : IRunEvent { public int runId; public MemoryItem item; }
    public struct RewardLeft : IRunEvent { public int runId; public MemoryItem item; }
    public struct ContractCompleted : IRunEvent { public int runId; public string contractId; public string repo; }
    public struct RunEnded : IRunEvent { public int runId; public RunEnd end; }
    public struct PageFound : IRunEvent { public int runId; public int page; public int found; public int needed; }

    /// <summary>
    /// One Extraction Protocol run, from the team's brief: HUB → DEPLOYING → ACTIVE → EXTRACTING → SUCCESS → HUB,
    /// with ACTIVE/EXTRACTING → FAILED → HUB when the clock or Integrity runs out (or Repo Man shifts back without
    /// extracting). Return to Repo City (the pause menu) also goes through FAILED, as Withdrawn: it leaves the save as it
    /// was before the run (<see cref="Withdraw"/>). Plain C#, so the smoke test can drive it; RunDirector ticks it once a frame.
    ///
    /// The state machine is Inspiaaa/UnityHFSM (MIT). Its trigger transitions only fire from their own "from" state,
    /// so a repeated trigger (a second E press, a second deploy) does nothing. The clock is the sum of scaled
    /// Time.deltaTime while ACTIVE or EXTRACTING: the pause menu (timeScale 0) freezes it, and the hub has no clock.
    ///
    /// Each repair raises BugFixed on the bus. A ledger keyed "run:repo#issue" rewards it once: a Commit Fragment into
    /// Uncommitted Memory (or, when memory is full, an offer to replace something or leave it). Success banks memory
    /// into the save; failure discards it. Either way the run settles exactly once, recorded in the save's ledger.
    /// </summary>
    public sealed class RunSession : IDisposable
    {
        /// <summary>The first run is a 6-minute drill; after a first successful extraction, runs are 12 minutes.</summary>
        public const float DrillSeconds = 360f, RunSeconds = 720f;
        /// <summary>The brief's 18-minute run, kept as an option ("long shift").</summary>
        public const float LongShiftSeconds = 1080f;
        public const float HoldSeconds = 20f;
        /// <summary>The weight rule: carrying more than this many units is heavy (25% slower, no board).</summary>
        public const int HeavyAbove = 6;
        public const int FullIntegrity = 100;

        public static readonly string[] StageNames = { "Stable window", "Network degradation", "Critical overwrite", "Final window" };
        // The brief's stages for an 18-minute run start at 7, 12 and 16 minutes; shorter runs scale them.
        static readonly float[] StageStarts = { 0f, 7f / 18f, 12f / 18f, 16f / 18f };
        /// <summary>Where each stage starts, as a share of the run's length (the HUD marks them on the Window bar).</summary>
        public static IReadOnlyList<float> StageFractions => StageStarts;

        readonly StateMachine<RunState, RunTrigger> fsm = new StateMachine<RunState, RunTrigger>();
        readonly HashSet<string> rewardKeys = new HashSet<string>();
        readonly List<string> repairs = new List<string>();

        /// <summary>The run's events. Raise BugFixed here when a repair lands.</summary>
        public readonly GenericEventBus<IRunEvent> Bus = new GenericEventBus<IRunEvent>();

        /// <summary>Uncommitted Memory: what Repo Man carries on this run.</summary>
        public readonly MemoryInventory Memory = new MemoryInventory();

        /// <summary>This run's contracts (routine repairs in this city), given when Repo Man arrives.</summary>
        public readonly List<ContractInstance> Contracts = new List<ContractInstance>();

        public int ContractsDone
        {
            get
            {
                int n = 0;
                foreach (var c in Contracts) if (c.Complete) n++;
                return n;
            }
        }

        /// <summary>Called whenever the state changes (after the change).</summary>
        public event Action<RunState> Changed;

        public ProgressionStore Store { get; private set; }
        public int RunId { get; private set; }
        public string City { get; private set; } = "";
        public float Length { get; private set; }
        public float Remaining { get; private set; }
        public float Elapsed => Length - Remaining;
        /// <summary>Integrity, 0 to 100 (hazards take it off a little at a time); at 0 Repo Man is decompiled and the run fails.</summary>
        public float IntegrityExact { get; private set; } = FullIntegrity;
        public int Integrity => Mathf.CeilToInt(IntegrityExact);
        /// <summary>Where Integrity starts this run: 100, more with the Upgrade terminal's Max Integrity.</summary>
        public float MaxIntegrity { get; private set; } = FullIntegrity;
        /// <summary>How long the push under way has to be held: 20 s (a last-chance uplink 30 s), less with the hold upgrade.</summary>
        public float HoldTarget { get; private set; } = HoldSeconds;
        /// <summary>A mission's report pages: recovered so far, and how many open its exit (0: none to find).</summary>
        public int PagesFound { get; private set; }
        public int PagesNeeded => Mission != null ? Mission.pages : 0;
        /// <summary>Weight counts on this run: mission 7 brings it in, and every run after mission 7 keeps it.</summary>
        public bool WeightRule { get; private set; }
        /// <summary>A mission's transmitter to silence before any uplink opens, and whether it's done.</summary>
        public bool TransmitterNeeded => Mission != null && !string.IsNullOrEmpty(Mission.transmitter);
        public bool TransmitterDone { get; private set; }
        /// <summary>A mission's Core Shard to carry home (mission 7), and whether he's taken it.</summary>
        public bool ShardNeeded => Mission != null && !string.IsNullOrEmpty(Mission.shard);
        public bool ShardTaken { get; private set; }
        /// <summary>Over the weight limit right now (only while the clock runs).</summary>
        public bool Heavy => WeightRule && ClockRunning && Memory.Used > HeavyAbove;
        /// <summary>Stash items Dispatch's loadout picks for the next deploy (up to two), and the ones this run took.</summary>
        public readonly List<ItemKind> NextLoadout = new List<ItemKind>();
        public readonly List<ItemKind> Loadout = new List<ItemKind>();
        public bool ExtractionOpen { get; private set; }
        public float Hold { get; private set; }
        public int Stage { get; private set; }
        public RunEnd End { get; private set; }
        public int Repairs => repairs.Count;
        public IReadOnlyList<string> RepairLog => repairs;
        /// <summary>A reward that didn't fit, waiting for Replace or Leave.</summary>
        public MemoryItem? PendingOffer { get; private set; }
        /// <summary>Score a console solved with no hint adds to a run (the merge and link consoles).</summary>
        public const int NoHintBonus = 250;
        /// <summary>
        /// This run's no-hint bonuses so far: score that joins the run's at the push, like anything carried, and is lost
        /// with it if the run fails.
        /// </summary>
        public int PuzzleBonus { get; private set; }

        /// <summary>A console solved with no hint: its bonus joins this run's score at the push. Only while the clock runs.</summary>
        public bool AddPuzzleBonus(int score)
        {
            if (!ClockRunning || score <= 0) return false;
            PuzzleBonus += score;
            return true;
        }
        /// <summary>How the last run settled (its history record), for the commit or failure screen.</summary>
        public RunRecord LastRecord { get; private set; }
        /// <summary>Successful extractions so far (saved); until the first one, every run is the 6-minute drill.</summary>
        public int Extractions => Store.Data.extractions;
        public bool Drill => Length <= DrillSeconds;
        /// <summary>The story mission this run is (null: a contract run), and whether extracting it just completed it.</summary>
        public MissionDef Mission { get; private set; }
        public bool MissionCompleted { get; private set; }

        public RunState State => fsm.ActiveStateName;
        public bool ClockRunning => State == RunState.Active || State == RunState.Extracting;
        /// <summary>From the deploy until Repo Man is back in the hub.</summary>
        public bool InRun => State != RunState.Hub;

        public RunSession(ProgressionStore store)
        {
            fsm.AddState(RunState.Hub);
            fsm.AddState(RunState.Deploying);
            fsm.AddState(RunState.Active, onLogic: _ => Tick(false));
            fsm.AddState(RunState.Extracting, onEnter: _ => Hold = Charge = 0f, onLogic: _ => Tick(true), onExit: _ => Hold = Charge = 0f);
            fsm.AddState(RunState.Success, onEnter: _ => { End = RunEnd.Extracted; Settle(); });
            fsm.AddState(RunState.Failed, onEnter: _ =>
            {
                if (End == RunEnd.None) End = Remaining <= 0f ? RunEnd.OutOfTime : IntegrityExact <= 0f ? RunEnd.IntegrityLost : RunEnd.Abandoned;
                Settle();
            });
            fsm.SetStartState(RunState.Hub);

            Trig(RunTrigger.Deploy, RunState.Hub, RunState.Deploying);
            Trig(RunTrigger.Arrived, RunState.Deploying, RunState.Active);
            Trig(RunTrigger.Cancel, RunState.Deploying, RunState.Hub);   // the city didn't load: no run happened
            fsm.AddTriggerTransition(RunTrigger.ExtractStart, new Transition<RunState>(RunState.Active, RunState.Extracting, _ => ExtractionOpen));
            Trig(RunTrigger.ExtractCancel, RunState.Extracting, RunState.Active);
            // Failure is checked before success, so a tie on the same frame always ends the same way.
            fsm.AddTransition(new Transition<RunState>(RunState.Active, RunState.Failed, _ => Remaining <= 0f || IntegrityExact <= 0f));
            fsm.AddTransition(new Transition<RunState>(RunState.Extracting, RunState.Failed, _ => Remaining <= 0f || IntegrityExact <= 0f));
            fsm.AddTransition(new Transition<RunState>(RunState.Extracting, RunState.Success, _ => Hold >= HoldTarget && Charged));
            Trig(RunTrigger.Abandon, RunState.Active, RunState.Failed);
            Trig(RunTrigger.Abandon, RunState.Extracting, RunState.Failed);
            Trig(RunTrigger.Returned, RunState.Success, RunState.Hub);
            Trig(RunTrigger.Returned, RunState.Failed, RunState.Hub);

            fsm.StateChanged += s => Changed?.Invoke(s.name);
            fsm.Init();
            Bus.SubscribeTo<BugFixed>(OnBugFixed);
            UseStore(store);
        }

        void Trig(RunTrigger trigger, RunState from, RunState to) => fsm.AddTriggerTransition(trigger, new Transition<RunState>(from, to));

        /// <summary>
        /// Switches to another save (the smoke test uses its own, so it never touches the player's). A run that was
        /// deployed but never settled (the page closed mid-run) is recorded as abandoned, once.
        /// </summary>
        public void UseStore(ProgressionStore store)
        {
            Store = store;
            var d = store.Data;
            if (d.activeRunId != 0 && !store.Settled(d.activeRunId))
            {
                d.history.Add(new RunRecord { runId = d.activeRunId, city = "", end = RunEnd.Abandoned.ToString(), when = Now(), message = "the page closed mid-run" });
                d.settledRunIds.Add(d.activeRunId);
            }
            if (d.activeRunId != 0) { d.activeRunId = 0; store.Save(); }
        }

        /// <summary>Once a frame.</summary>
        public void Update() => fsm.OnLogic();

        /// <summary>The shift into a real city begins: a new run, with a fresh clock, Integrity and memory. Hub only.</summary>
        public bool Deploy(string city, MissionDef mission = null)
        {
            if (State != RunState.Hub) return false;
            var d = Store.Data;
            undo = JsonUtility.ToJson(RunUndo.Of(d)); // the save as it was, for Return to Repo City
            RunId = d.nextRunId++;
            d.activeRunId = RunId; // write-ahead: if the page closes now, the next boot records this run as lost
            Store.Save();
            City = city;
            Mission = mission;
            MissionCompleted = false;
            // A story mission sets its own clock; a contract run is 12:00 (the 6:00 drill was mission 1 before missions).
            Length = mission != null ? mission.length : d.extractions == 0 ? DrillSeconds : RunSeconds;
            Remaining = Length;
            // The Upgrade terminal's tiers, as saved: more Integrity, more memory, a shorter push.
            MaxIntegrity = Upgrades.MaxIntegrity(d);
            IntegrityExact = MaxIntegrity;
            Memory.Capacity = Upgrades.MemoryCapacity(d);
            HoldTarget = HoldFor(HoldSeconds);
            PagesFound = 0;
            PuzzleBonus = 0;
            TransmitterDone = false;
            ShardTaken = false;
            WeightRule = (mission != null && mission.weight) || MissionBook.Unlocked(d, "weight");
            // The loadout leaves the stash now (banked items of the kind); whatever comes home is banked again, and
            // a failed run loses it, like anything else carried.
            Loadout.Clear();
            foreach (var kind in NextLoadout)
                if (Loadout.Count < 2 && d.banked[(int)kind] > 0) { d.banked[(int)kind]--; Loadout.Add(kind); }
            NextLoadout.Clear();
            Store.Save();
            ExtractionOpen = false;
            Hold = Charge = 0f;
            Stage = 0;
            End = RunEnd.None;
            repairs.Clear();
            rewardKeys.Clear();
            Memory.Clear();
            Contracts.Clear();
            PendingOffer = null;
            fsm.Trigger(RunTrigger.Deploy);
            return State == RunState.Deploying;
        }

        /// <summary>
        /// Repo Man is standing in the city with this run's contracts: the clock starts. With no contract to take
        /// (nothing to repair there), the extraction point opens now.
        /// </summary>
        public void Arrived(IReadOnlyList<ContractDef> contracts)
        {
            if (State != RunState.Deploying) return;
            Contracts.Clear();
            if (contracts != null) foreach (var def in contracts) Contracts.Add(new ContractInstance(def));
            fsm.Trigger(RunTrigger.Arrived);
            Bus.Raise(new RunStarted { runId = RunId, city = City, length = Length });
            if (Contracts.Count == 0 && PagesNeeded == 0 && !TransmitterNeeded && !ShardNeeded) Open(true); // a mission's own objective opens it instead
        }

        /// <summary>The city didn't load: back to the hub as if nothing happened.</summary>
        public void Cancel()
        {
            if (State != RunState.Deploying) return;
            Store.Data.activeRunId = 0;
            foreach (var kind in Loadout) Store.Data.banked[(int)kind]++; // no run happened: the loadout goes back
            Loadout.Clear();
            Store.Save();
            fsm.Trigger(RunTrigger.Cancel);
        }

        /// <summary>The push starts (from ACTIVE, with the exit open), held for this long before the upgrades take some off.</summary>
        public void ExtractStart(float seconds = HoldSeconds, bool usesKey = false)
        {
            if (State != RunState.Active) return;
            HoldTarget = HoldFor(seconds);
            pushUsesKey = usesKey;
            fsm.Trigger(RunTrigger.ExtractStart);
        }

        // The push under way is at a key uplink: extracting there uses up one Dependency Key.
        bool pushUsesKey;

        /// <summary>A reward from something other than a repair (a puzzle's Dependency Key): into memory, once.</summary>
        public bool Reward(MemoryItem item)
        {
            if (!ClockRunning || !rewardKeys.Add(item.id)) return false;
            Offer(item);
            return true;
        }

        /// <summary>A push of this many seconds, after the hold upgrade (never under 4 s).</summary>
        public float HoldFor(float seconds) => Mathf.Max(4f, seconds - Upgrades.HoldCut(Store.Data));

        /// <summary>
        /// The push's SHIFT bar (the user's Nov 26 amendments): seconds of Shift (RT) held this push. It's full at a third
        /// of the push (<see cref="ChargeTarget"/>), and letting go keeps what it has. The push ends once its countdown is
        /// out and the bar is full: a countdown at zero waits for the bar.
        /// </summary>
        public float Charge { get; private set; }
        public float ChargeTarget => HoldTarget / 3f;
        public bool Charged => Charge >= ChargeTarget - 0.0001f;
        /// <summary>Once a frame while pushing: the bar fills while Shift is held.</summary>
        public void Charging(bool held)
        {
            if (held && State == RunState.Extracting) Charge = Mathf.Min(ChargeTarget, Charge + Time.deltaTime);
        }
        public void ExtractCancel() => fsm.Trigger(RunTrigger.ExtractCancel);

        /// <summary>Shifting back without extracting: the run fails and its uncommitted work is lost.</summary>
        public void Abandon() => fsm.Trigger(RunTrigger.Abandon);

        /// <summary>
        /// Return to Repo City (the pause menu, mid-run): the run ends now, and nothing from it is kept. What he carries is
        /// dropped, the loadout goes back to the stash, and whatever the run wrote to the save on the way (a mast silenced,
        /// an Archive entry, a lead or a side mission, a no-hint solve) is undone. It isn't a loss: it stays out of the run
        /// history, so Dispatch's last try and the Ledger don't show it, and the mission is as ready as it was. Only while
        /// the clock runs. Lines he's said stay heard, and the Logbook keeps the run's page.
        /// </summary>
        public bool Withdraw()
        {
            if (!ClockRunning) return false;
            End = RunEnd.Withdrawn;
            fsm.Trigger(RunTrigger.Abandon);
            return true;
        }

        // The save as it was before this run took its loadout (JSON, so nothing in it is shared with the save itself).
        string undo;

        /// <summary>What a run can change in the save on its way, besides its own record: Return to Repo City puts it back.</summary>
        [Serializable]
        sealed class RunUndo
        {
            public int[] banked;
            public List<ArchiveEntry> archive;
            public List<string> silenced, leads, sidesDone;
            public int noHintSolves;
            public string tracked;

            public static RunUndo Of(SaveData d) => new RunUndo
            {
                banked = d.banked, archive = d.archive, silenced = d.silenced, leads = d.leads, sidesDone = d.sidesDone,
                noHintSolves = d.noHintSolves, tracked = d.tracked,
            };

            // In place: the save's lists stay the same lists.
            public void Restore(SaveData d)
            {
                if (banked != null) Array.Copy(banked, d.banked, Mathf.Min(banked.Length, d.banked.Length));
                Put(d.archive, archive);
                Put(d.silenced, silenced);
                Put(d.leads, leads);
                Put(d.sidesDone, sidesDone);
                d.noHintSolves = noHintSolves;
                d.tracked = tracked ?? "";
            }

            static void Put<T>(List<T> into, List<T> from)
            {
                into.Clear();
                if (from != null) into.AddRange(from);
            }
        }

        /// <summary>Repo Man is back in Repo City after a success or a failure.</summary>
        public void Returned() => fsm.Trigger(RunTrigger.Returned);

        /// <summary>Back to Title: a run in progress is abandoned (settled once), and there's no run any more.</summary>
        public void Reset()
        {
            if (ClockRunning || State == RunState.Deploying)
            {
                End = RunEnd.Abandoned;
                Settle();
            }
            if (State != RunState.Hub) fsm.RequestStateChange(RunState.Hub, forceInstantly: true);
            Hold = Charge = 0f;
            ExtractionOpen = false;
            PendingOffer = null;
            Memory.Clear();
        }

        /// <summary>For tests: set the clock (it still only runs while ACTIVE or EXTRACTING).</summary>
        public void SetRemaining(float seconds) { if (ClockRunning) Remaining = Mathf.Max(0f, seconds); }

        /// <summary>Corruption takes Integrity off (only while the clock runs). At 0 the run fails: decompiled.</summary>
        public void Damage(float amount)
        {
            if (!ClockRunning || amount <= 0f) return;
            IntegrityExact = Mathf.Max(0f, IntegrityExact - amount);
        }

        /// <summary>A Patch Module puts Integrity back (Integrity never comes back by itself), up to full.</summary>
        public void Heal(float amount)
        {
            if (!ClockRunning || amount <= 0f) return;
            IntegrityExact = Mathf.Min(MaxIntegrity, IntegrityExact + amount);
        }

        void Tick(bool holding)
        {
            Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
            if (holding) Hold = Mathf.Min(HoldTarget, Hold + Time.deltaTime); // at zero it waits for the SHIFT bar
            int stage = 0;
            for (int i = StageStarts.Length - 1; i > 0; i--)
                if (Elapsed >= StageStarts[i] * Length) { stage = i; break; }
            if (stage != Stage)
            {
                Stage = stage;
                Bus.Raise(new StageChanged { runId = RunId, stage = stage });
            }
        }

        // ---------- repairs and rewards ----------

        // A repair in this run: rewarded once (the ledger). If it's in a contract's repo, that contract completes, and
        // the first completed contract opens the extraction point (the brief's early-exit rule). Repairs elsewhere still
        // pay, but don't open the exit. Events from another run, or from the hub, are ignored.
        void OnBugFixed(ref BugFixed e)
        {
            if (!ClockRunning || e.runId != RunId) return;
            string key = $"{RunId}:{e.repoId}#{e.issue}";
            if (!rewardKeys.Add(key)) return;
            repairs.Add($"{e.repoId}   {e.issue}");
            Offer(Items.ForRepair(key, e.repoId, e.issue));
            bool completed = false;
            foreach (var contract in Contracts)
                if (contract.TryComplete(e.repoId))
                {
                    completed = true;
                    Bus.Raise(new ContractCompleted { runId = RunId, contractId = contract.Def.id, repo = contract.Def.repo });
                }
            if (completed) Open(false);
        }

        /// <summary>
        /// A mission's report page, recovered from its tower: Archive Data into memory (or the Replace / Leave offer),
        /// and the last one needed opens the exit. Each page counts once.
        /// </summary>
        public bool TakePage(int page)
        {
            if (!ClockRunning || PagesNeeded == 0 || !rewardKeys.Add($"{RunId}:page:{page}")) return false;
            var item = Items.Of(ItemKind.ArchiveData, $"{RunId}:page:{page}");
            item.repo = "Assessment 35-014";
            item.issue = $"page {page}";
            Offer(item);
            PagesFound++;
            Bus.Raise(new PageFound { runId = RunId, page = page, found = PagesFound, needed = PagesNeeded });
            if (PagesFound >= PagesNeeded) Open(false);
            return true;
        }

        /// <summary>The mission's Core Shard, taken: 4 units into memory (or the Replace / Leave offer), and the uplinks open.</summary>
        public bool TakeShard()
        {
            if (!ClockRunning || !ShardNeeded || ShardTaken) return false;
            ShardTaken = true;
            var item = Items.Of(ItemKind.CoreShard, $"{RunId}:shard");
            item.repo = Mission.shard;
            rewardKeys.Add(item.id);
            Offer(item);
            Open(false);
            return true;
        }

        /// <summary>A transmitter went silent: if it's the one this mission came for, the uplinks open.</summary>
        public void SilencedTransmitter(string landmark)
        {
            if (!ClockRunning || !TransmitterNeeded || TransmitterDone || landmark != Mission.transmitter) return;
            TransmitterDone = true;
            Open(false);
        }

        void Offer(MemoryItem item)
        {
            if (Memory.TryAdd(item)) { Bus.Raise(new ItemTaken { runId = RunId, item = item }); return; }
            // Full: it waits for Replace or Leave. A newer offer supersedes an older one, which is left.
            if (PendingOffer.HasValue) Bus.Raise(new RewardLeft { runId = RunId, item = PendingOffer.Value });
            PendingOffer = item;
            Bus.Raise(new RewardOffered { runId = RunId, item = item });
        }

        /// <summary>Settles the pending offer: replace the carried item at index with it, or leave it (index &lt; 0).</summary>
        public bool ResolveOffer(int replaceIndex)
        {
            if (!PendingOffer.HasValue) return false;
            var item = PendingOffer.Value;
            PendingOffer = null;
            if (replaceIndex >= 0 && Memory.TryReplace(replaceIndex, item, out var dropped))
            {
                Bus.Raise(new ItemTaken { runId = RunId, item = item, replaced = true, dropped = dropped });
                return true;
            }
            Bus.Raise(new RewardLeft { runId = RunId, item = item });
            return replaceIndex < 0;
        }

        void Open(bool nothingToRepair)
        {
            if (ExtractionOpen) return;
            ExtractionOpen = true;
            Bus.Raise(new ExtractionOpened { runId = RunId, becauseNothingToRepair = nothingToRepair });
        }

        // ---------- the end of a run ----------

        /// <summary>
        /// Banks (success) or discards (anything else) this run's memory and records it, exactly once per run: the
        /// save's ledger refuses a run it has already settled. Returns false when there was nothing to settle.
        /// </summary>
        public bool Settle()
        {
            if (RunId == 0 || Store.Settled(RunId)) return false;
            var d = Store.Data;
            bool extracted = End == RunEnd.Extracted;
            PendingOffer = null;
            var carried = Memory.TakeAll();
            if (extracted && pushUsesKey)
            {
                int key = carried.FindIndex(i => i.kind == ItemKind.DependencyKey);
                if (key >= 0) carried.RemoveAt(key); // the key uplink took it
            }
            pushUsesKey = false;
            var record = new RunRecord
            {
                runId = RunId, city = City, end = End.ToString(), seconds = Elapsed, length = Length,
                integrity = Integrity, when = Now(), repairs = new List<string>(repairs), bonus = PuzzleBonus,
            };
            foreach (var item in carried)
                if (End != RunEnd.Withdrawn || item.id == null || !item.id.Contains(":loadout:")) // (Return to Repo City: the loadout goes home)
                    record.items.Add(item.kind == ItemKind.ArchiveData && !string.IsNullOrEmpty(item.issue)
                    ? $"{item.Name} ({item.weight})   {item.repo}, {item.issue}"
                    : $"{item.Name} ({item.weight})   {item.repo}");
            foreach (var contract in Contracts) if (contract.Complete) record.contracts.Add(contract.Def.id);
            record.contractsTaken = Contracts.Count;
            if (End == RunEnd.Withdrawn)
            {
                // Return to Repo City: the save as it was before the run (the loadout back in the stash too); only the
                // run's id is used up, and the ledger knows it's settled. No history record: it wasn't a try.
                if (!string.IsNullOrEmpty(undo)) JsonUtility.FromJson<RunUndo>(undo).Restore(d);
                if (Mission != null) record.mission = Mission.id;
                d.settledRunIds.Add(RunId);
                d.activeRunId = 0;
                undo = null;
                Store.Save();
                LastRecord = record;
                Bus.Raise(new RunEnded { runId = RunId, end = End });
                return true;
            }
            undo = null;
            if (extracted)
            {
                foreach (var item in carried) { d.banked[(int)item.kind]++; record.score += item.value; }
                record.score += record.bonus;
                d.score += record.score;
                d.extractions++;
                string slug = City.ToLowerInvariant().Replace(".", "").Replace(' ', '-');
                record.message = repairs.Count > 0 ? $"fix({slug}): stabilized {repairs.Count} repositor{(repairs.Count == 1 ? "y" : "ies")}"
                               : PagesFound > 0 ? $"docs({slug}): recover {PagesFound} report page{(PagesFound == 1 ? "" : "s")}"
                               : $"chore({slug}): extract with a clean working tree";
                if (Mission != null && !string.IsNullOrEmpty(Mission.ledger))
                    record.message = Mission.ledger.Replace("{repo}", Contracts.Count > 0 ? Contracts[0].Def.repo : "");
                record.hash = Hash($"{RunId}:{City}:{record.when}");
                if (Mission != null)
                {
                    record.mission = Mission.id;
                    MissionCompleted = MissionBook.Complete(d, Mission);
                }
            }
            else if (Mission != null) record.mission = Mission.id;
            d.history.Add(record);
            d.settledRunIds.Add(RunId);
            d.activeRunId = 0;
            Store.Save();
            LastRecord = record;
            Bus.Raise(new RunEnded { runId = RunId, end = End });
            return true;
        }

        static string Now() => DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);

        // A short commit-style hash for the fictional commit (FNV-1a; not a real git object).
        static string Hash(string text)
        {
            uint h = 2166136261;
            foreach (char c in text) { h ^= c; h *= 16777619; }
            return h.ToString("x8").Substring(0, 7);
        }

        public void Dispose() => Bus.Dispose();
    }
}
