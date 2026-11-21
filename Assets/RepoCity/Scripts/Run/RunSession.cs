using System;
using GenericEventBus;
using UnityEngine;
using UnityHFSM;

namespace RepoCity.Run
{
    /// <summary>Where a run is. Repo City is the hub; a real city is the extraction zone.</summary>
    public enum RunState { Hub, Deploying, Active, Extracting, Success, Failed }

    /// <summary>What can happen to a run from outside (the shift, the hold, the table, the return).</summary>
    public enum RunTrigger { Deploy, Arrived, Cancel, ExtractStart, ExtractCancel, Abandon, Returned }

    /// <summary>How a run ended.</summary>
    public enum RunEnd { None, Extracted, OutOfTime, IntegrityLost, Abandoned }

    /// <summary>Events on the run's bus (PeturDarri/GenericEventBus). Each carries the run it belongs to.</summary>
    public interface IRunEvent { }
    public struct BugFixed : IRunEvent { public int runId; public string repoId; public string issue; }
    public struct RunStarted : IRunEvent { public int runId; public string city; public float length; }
    public struct ExtractionOpened : IRunEvent { public int runId; public bool becauseNothingToRepair; }
    public struct StageChanged : IRunEvent { public int runId; public int stage; }
    public struct RunEnded : IRunEvent { public int runId; public RunEnd end; }

    /// <summary>
    /// One Extraction Protocol run, from the team's brief: HUB → DEPLOYING → ACTIVE → EXTRACTING → SUCCESS → HUB,
    /// with ACTIVE/EXTRACTING → FAILED → HUB when the clock or Integrity runs out (or Repo Man shifts back without
    /// extracting). Plain C#, so the smoke test can drive it; RunDirector ticks it once a frame.
    ///
    /// The state machine is Inspiaaa/UnityHFSM (MIT). Its trigger transitions only fire from their own "from" state,
    /// so a repeated trigger (a second E press, a second deploy) does nothing. The clock is the sum of scaled
    /// Time.deltaTime while ACTIVE or EXTRACTING: the pause menu (timeScale 0) freezes it, and the hub has no clock.
    /// </summary>
    public sealed class RunSession : IDisposable
    {
        /// <summary>The first run is a 6-minute drill; after a first successful extraction, runs are 12 minutes.</summary>
        public const float DrillSeconds = 360f, RunSeconds = 720f;
        /// <summary>The brief's 18-minute run, kept as an option ("long shift").</summary>
        public const float LongShiftSeconds = 1080f;
        public const float HoldSeconds = 20f;
        public const int FullIntegrity = 100;

        public static readonly string[] StageNames = { "Stable window", "Network degradation", "Critical overwrite", "Final window" };
        // The brief's stages for an 18-minute run start at 7, 12 and 16 minutes; shorter runs scale them.
        static readonly float[] StageStarts = { 0f, 7f / 18f, 12f / 18f, 16f / 18f };

        readonly StateMachine<RunState, RunTrigger> fsm = new StateMachine<RunState, RunTrigger>();

        /// <summary>The run's events. Raise BugFixed here when a repair lands.</summary>
        public readonly GenericEventBus<IRunEvent> Bus = new GenericEventBus<IRunEvent>();

        /// <summary>Called whenever the state changes (after the change).</summary>
        public event Action<RunState> Changed;

        public int RunId { get; private set; }
        public string City { get; private set; } = "";
        public float Length { get; private set; }
        public float Remaining { get; private set; }
        public float Elapsed => Length - Remaining;
        public int Integrity { get; private set; } = FullIntegrity;
        public bool ExtractionOpen { get; private set; }
        public float Hold { get; private set; }
        public int Stage { get; private set; }
        public RunEnd End { get; private set; }
        public int Repairs { get; private set; }
        public string LastRepair { get; private set; } = "";
        /// <summary>Successful extractions so far; until the first one, every run is the 6-minute drill.</summary>
        public int Extractions { get; private set; }
        public bool Drill => Length <= DrillSeconds;

        public RunState State => fsm.ActiveStateName;
        public bool ClockRunning => State == RunState.Active || State == RunState.Extracting;
        /// <summary>From the deploy until Repo Man is back in the hub.</summary>
        public bool InRun => State != RunState.Hub;

        public RunSession()
        {
            fsm.AddState(RunState.Hub);
            fsm.AddState(RunState.Deploying);
            fsm.AddState(RunState.Active, onLogic: _ => Tick(false));
            fsm.AddState(RunState.Extracting, onEnter: _ => Hold = 0f, onLogic: _ => Tick(true), onExit: _ => Hold = 0f);
            fsm.AddState(RunState.Success, onEnter: _ => { End = RunEnd.Extracted; Extractions++; Ended(); });
            fsm.AddState(RunState.Failed, onEnter: _ =>
            {
                End = Remaining <= 0f ? RunEnd.OutOfTime : Integrity <= 0 ? RunEnd.IntegrityLost : RunEnd.Abandoned;
                Ended();
            });
            fsm.SetStartState(RunState.Hub);

            Trig(RunTrigger.Deploy, RunState.Hub, RunState.Deploying);
            Trig(RunTrigger.Arrived, RunState.Deploying, RunState.Active);
            Trig(RunTrigger.Cancel, RunState.Deploying, RunState.Hub);   // the city didn't load: no run happened
            fsm.AddTriggerTransition(RunTrigger.ExtractStart, new Transition<RunState>(RunState.Active, RunState.Extracting, _ => ExtractionOpen));
            Trig(RunTrigger.ExtractCancel, RunState.Extracting, RunState.Active);
            // Failure is checked before success, so a tie on the same frame always ends the same way.
            fsm.AddTransition(new Transition<RunState>(RunState.Active, RunState.Failed, _ => Remaining <= 0f || Integrity <= 0));
            fsm.AddTransition(new Transition<RunState>(RunState.Extracting, RunState.Failed, _ => Remaining <= 0f || Integrity <= 0));
            fsm.AddTransition(new Transition<RunState>(RunState.Extracting, RunState.Success, _ => Hold >= HoldSeconds));
            Trig(RunTrigger.Abandon, RunState.Active, RunState.Failed);
            Trig(RunTrigger.Abandon, RunState.Extracting, RunState.Failed);
            Trig(RunTrigger.Returned, RunState.Success, RunState.Hub);
            Trig(RunTrigger.Returned, RunState.Failed, RunState.Hub);

            fsm.StateChanged += s => Changed?.Invoke(s.name);
            fsm.Init();
            Bus.SubscribeTo<BugFixed>(OnBugFixed);
        }

        void Trig(RunTrigger trigger, RunState from, RunState to) => fsm.AddTriggerTransition(trigger, new Transition<RunState>(from, to));

        /// <summary>Once a frame.</summary>
        public void Update() => fsm.OnLogic();

        /// <summary>The shift into a real city begins: a new run, with a fresh clock and Integrity. Hub only.</summary>
        public bool Deploy(string city)
        {
            if (State != RunState.Hub) return false;
            RunId++;
            City = city;
            Length = Extractions == 0 ? DrillSeconds : RunSeconds;
            Remaining = Length;
            Integrity = FullIntegrity;
            ExtractionOpen = false;
            Hold = 0f;
            Stage = 0;
            End = RunEnd.None;
            Repairs = 0;
            LastRepair = "";
            fsm.Trigger(RunTrigger.Deploy);
            return State == RunState.Deploying;
        }

        /// <summary>Repo Man is standing in the city: the clock starts. With nothing to repair there, the exit opens now.</summary>
        public void Arrived(bool nothingToRepair)
        {
            if (State != RunState.Deploying) return;
            fsm.Trigger(RunTrigger.Arrived);
            Bus.Raise(new RunStarted { runId = RunId, city = City, length = Length });
            if (nothingToRepair) Open(true);
        }

        /// <summary>The city didn't load: back to the hub as if nothing happened.</summary>
        public void Cancel() => fsm.Trigger(RunTrigger.Cancel);

        public void ExtractStart() => fsm.Trigger(RunTrigger.ExtractStart);
        public void ExtractCancel() => fsm.Trigger(RunTrigger.ExtractCancel);

        /// <summary>Shifting back without extracting: the run fails and its uncommitted work is lost.</summary>
        public void Abandon() => fsm.Trigger(RunTrigger.Abandon);

        /// <summary>Repo Man is back in Repo City after a success or a failure.</summary>
        public void Returned() => fsm.Trigger(RunTrigger.Returned);

        /// <summary>Back to Title: whatever was going on, there's no run any more (and it doesn't count).</summary>
        public void Reset()
        {
            if (State != RunState.Hub) fsm.RequestStateChange(RunState.Hub, forceInstantly: true);
            Hold = 0f;
            End = RunEnd.None;
            ExtractionOpen = false;
        }

        /// <summary>For tests: set the clock (it still only runs while ACTIVE or EXTRACTING).</summary>
        public void SetRemaining(float seconds) { if (ClockRunning) Remaining = Mathf.Max(0f, seconds); }

        void Tick(bool holding)
        {
            Remaining = Mathf.Max(0f, Remaining - Time.deltaTime);
            if (holding) Hold += Time.deltaTime;
            int stage = 0;
            for (int i = StageStarts.Length - 1; i > 0; i--)
                if (Elapsed >= StageStarts[i] * Length) { stage = i; break; }
            if (stage != Stage)
            {
                Stage = stage;
                Bus.Raise(new StageChanged { runId = RunId, stage = stage });
            }
        }

        // The first valid repair of a run opens the standard extraction point (the brief's early-exit rule). Events
        // from another run, or from the hub, are ignored.
        void OnBugFixed(ref BugFixed e)
        {
            if (!ClockRunning || e.runId != RunId) return;
            Repairs++;
            LastRepair = e.repoId;
            Open(false);
        }

        void Open(bool nothingToRepair)
        {
            if (ExtractionOpen) return;
            ExtractionOpen = true;
            Bus.Raise(new ExtractionOpened { runId = RunId, becauseNothingToRepair = nothingToRepair });
        }

        void Ended() => Bus.Raise(new RunEnded { runId = RunId, end = End });

        public void Dispose() => Bus.Dispose();
    }
}
