using System;
using System.Collections.Generic;
using UnityEngine;
using WallstopStudios.UnityHelpers.Core.Helper;

namespace RepoCity.Run
{
    /// <summary>
    /// Everything Repo City remembers between sessions: banked items and score, how many runs extracted (the drill
    /// lasts until the first), the run history, and the ledger that settles each run exactly once. Unbanked memory is
    /// never saved, so a closed tab is a lost run.
    /// </summary>
    [Serializable]
    public class SaveData
    {
        public int version = 1;
        public int nextRunId = 1;
        /// <summary>Written when a run deploys and cleared when it settles: if it's still set at boot, the page closed mid-run.</summary>
        public int activeRunId;
        public int extractions;
        public int score;
        /// <summary>Banked items per kind, in ItemKind order.</summary>
        public int[] banked = new int[Items.Kinds];
        /// <summary>Runs already banked or failed. A run settles once.</summary>
        public List<int> settledRunIds = new List<int>();
        /// <summary>The latest runs, newest last.</summary>
        public List<RunRecord> history = new List<RunRecord>();
        /// <summary>One-time lines already shown (story ids: "ow.first", "revert.tutorial", "patch.tutorial").</summary>
        public List<string> seen = new List<string>();
        /// <summary>Story missions extracted (MissionBook ids), and what they opened ("contracts", "travel", "upgrade" ...).</summary>
        public List<string> missionsDone = new List<string>();
        public List<string> unlocked = new List<string>();
        /// <summary>Upgrade terminal tiers bought, and the score spent on them (score stays the lifetime total).</summary>
        public List<UpgradeTier> upgrades = new List<UpgradeTier>();
        public int spent;
        /// <summary>The Archive terminal's entries (story line ids), read or not.</summary>
        public List<ArchiveEntry> archive = new List<ArchiveEntry>();
        /// <summary>Transmitters silenced for good ("city-slug:landmark"); each one lowers its city's Noise.</summary>
        public List<string> silenced = new List<string>();
        /// <summary>Side missions whose lead opened early (their ghost met, their topic's first packet caught), and the ones done.</summary>
        public List<string> leads = new List<string>();
        public List<string> sidesDone = new List<string>();
        /// <summary>The lead Dispatch is following ("" none).</summary>
        public string tracked = "";
        /// <summary>Mission 8's choice: "published", "kept", or "" before it.</summary>
        public string ending = "";
        /// <summary>STREAKFALL, the plaza's arcade machine: the best game's contributions and its best streak.</summary>
        public int arcadeBest, arcadeBestStreak;
        /// <summary>The Logbook (the pause menu's): one entry per run or visit to a real city, oldest first, the last
        /// <see cref="LogEntry.Keep"/> kept.</summary>
        public List<LogEntry> logbook = new List<LogEntry>();
        /// <summary>The Logbook's Records: each story finished on this save or the ones before it. New Game keeps them,
        /// and nothing else.</summary>
        public List<FinishRecord> finishes = new List<FinishRecord>();
        /// <summary>This save's finished story is in <see cref="finishes"/> already.</summary>
        public bool finishRecorded;
        /// <summary>The day this save began ("" for a save from before the game kept it), and the time played on it: in
        /// the city and not paused.</summary>
        public string startedOn = "";
        public float playSeconds;
        /// <summary>Merge and link consoles solved without a hint.</summary>
        public int noHintSolves;
        /// <summary>His last line on a Return to Repo City (return.1 to return.5), so the next one is another.</summary>
        public string lastReturn = "";
        /// <summary>The kiosk keepers he's met ("vela", "folio", "rivet", "combo"): each introduces herself once, ever.</summary>
        public List<string> keepersMet = new List<string>();
        /// <summary>Each keeper's last line of each kind ("vela.greet=vela.greet.back.2"; kinds greet, bye, ask), so the
        /// next one is another.</summary>
        public List<string> keeperLast = new List<string>();

        /// <summary>A new save, beginning today.</summary>
        public static SaveData Fresh() =>
            new SaveData { startedOn = DateTime.Now.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture) };
    }

    /// <summary>
    /// One finished story, for the Logbook's Records: when it began and finished, the ending chosen, how long it took and
    /// what was done along the way. New Game erases the save but keeps these.
    /// </summary>
    [Serializable]
    public class FinishRecord
    {
        public int number;
        public string started = "", finished = "", ending = "";
        /// <summary>Time played (0: not counted; the save began before the game kept time).</summary>
        public float playSeconds;
        public int missions, runs, extractions, score, upgrades, upgradesAll, sides, sidesAll, masts, archive, noHint, arcadeBest, arcadeStreak;
    }

    /// <summary>
    /// One entry in the Logbook: a run (a story mission, a contract run) or a visit to a real city in free roam. What a
    /// mission's brief and report said in full, what it opened, every line Contribution Man said during it, and the long
    /// things seen on the way (report pages, Relay packets, broadcasts), which play shows only a line of.
    /// </summary>
    [Serializable]
    public class LogEntry
    {
        /// <summary>How many entries the save keeps.</summary>
        public const int Keep = 40;
        public int runId;
        /// <summary>"mission", "contract" or "free".</summary>
        public string kind = "";
        public string title = "", city = "", when = "";
        public string brief = "", report = "", unlocked = "";
        public List<string> said = new List<string>();
        public List<string> notes = new List<string>();
    }

    [Serializable]
    public class RunRecord
    {
        public int runId;
        public string city;
        /// <summary>RunEnd as text (JsonUtility would write the enum as a number).</summary>
        public string end;
        public float seconds;
        public float length;
        public int integrity;
        public int score;
        /// <summary>Score from consoles solved with no hint (part of <see cref="score"/> when it extracted; lost otherwise).</summary>
        public int bonus;
        /// <summary>The fictional commit message, for extracted runs.</summary>
        public string message;
        public string hash;
        public string when;
        public List<string> items = new List<string>();
        public List<string> repairs = new List<string>();
        /// <summary>The ids of the contracts completed, of contractsTaken.</summary>
        public List<string> contracts = new List<string>();
        public int contractsTaken;
        /// <summary>The story mission it was (empty: a contract run).</summary>
        public string mission = "";
    }

    /// <summary>
    /// The save, as JSON (JsonUtility) in one key. On the web it lives in localStorage through BrowserStorage
    /// (Ambiguous-Interactive/unity-helpers, MIT), scoped to "repo-city", so it survives page reloads and new itch.io
    /// uploads; elsewhere BrowserStorage uses PlayerPrefs. The DTO and the settled-run ledger follow the save pattern of
    /// UnityTechnologies/open-project-1 (a [Serializable] Save written with JsonUtility, plus a list of finished ids).
    /// </summary>
    public sealed class ProgressionStore
    {
        public const string DefaultScope = "repo-city";
        const string Key = "save.v1";
        const int HistoryLimit = 20, LedgerLimit = 64;

        readonly BrowserStorage storage;

        public string Scope { get; }
        public SaveData Data { get; private set; } = new SaveData();
        /// <summary>False when the last write was refused (storage full or blocked); the game goes on unsaved.</summary>
        public bool LastWriteOk { get; private set; } = true;
        /// <summary>What happened when loading: "", or why it started fresh.</summary>
        public string LoadNote { get; private set; } = "";

        public ProgressionStore(string scope = DefaultScope)
        {
            Scope = scope;
            storage = new BrowserStorage(scope);
        }

        public void Load()
        {
            LoadNote = "";
            if (!storage.TryGetString(Key, out string json))
            {
                Data = SaveData.Fresh();
                return;
            }
            try
            {
                Data = JsonUtility.FromJson<SaveData>(json);
                if (Data == null || Data.version < 1) throw new FormatException("not a save");
            }
            catch (Exception e)
            {
                // Keep the unreadable save next to the new one, rather than losing it.
                storage.TrySetString(Key + ".bad", json);
                Data = SaveData.Fresh();
                LoadNote = $"the save couldn't be read ({e.GetType().Name}); kept it as {Key}.bad and started fresh";
            }
            Data.missionsDone ??= new List<string>();
            Data.unlocked ??= new List<string>();
            Data.upgrades ??= new List<UpgradeTier>();
            Data.seen ??= new List<string>();
            Data.archive ??= new List<ArchiveEntry>();
            Data.silenced ??= new List<string>();
            Data.leads ??= new List<string>();
            Data.sidesDone ??= new List<string>();
            Data.tracked ??= "";
            Data.ending ??= "";
            Data.logbook ??= new List<LogEntry>();
            Data.finishes ??= new List<FinishRecord>();
            Data.startedOn ??= "";
            Data.lastReturn ??= "";
            foreach (var unlock in Data.unlocked) ArchiveBook.FileUnlock(Data, unlock); // a mission done before the Archive
            // Saves from before the missions: the drill extracted is mission 1 done.
            if (Data.extractions > 0) MissionBook.Complete(Data, MissionBook.Get("m1"));
            if (Data.banked == null || Data.banked.Length != Items.Kinds)
            {
                var banked = new int[Items.Kinds];
                if (Data.banked != null) Array.Copy(Data.banked, banked, Mathf.Min(Data.banked.Length, Items.Kinds));
                Data.banked = banked;
            }
            Data.settledRunIds ??= new List<int>();
            Data.history ??= new List<RunRecord>();
            if (Data.nextRunId < 1) Data.nextRunId = 1;
        }

        public bool Save()
        {
            while (Data.history.Count > HistoryLimit) Data.history.RemoveAt(0);
            while (Data.settledRunIds.Count > LedgerLimit) Data.settledRunIds.RemoveAt(0);
            LastWriteOk = storage.TrySetString(Key, JsonUtility.ToJson(Data));
            return LastWriteOk;
        }

        public bool Settled(int runId) => Data.settledRunIds.Contains(runId);

        /// <summary>For tests: delete this scope's save and start fresh.</summary>
        public void Wipe()
        {
            storage.TryDeleteKey(Key);
            storage.TryDeleteKey(Key + ".bad");
            Data = SaveData.Fresh();
            LoadNote = "";
        }

        /// <summary>New Game: a fresh save in place of this one, keeping only the Records of finished stories.</summary>
        public void StartOver()
        {
            var keep = Data.finishes ?? new List<FinishRecord>();
            storage.TryDeleteKey(Key + ".bad");
            Data = SaveData.Fresh();
            Data.finishes = keep;
            LoadNote = "";
            Save();
        }

        /// <summary>For tests: store raw text as the save (to check that a broken save falls back).</summary>
        public bool WriteRaw(string text) => storage.TrySetString(Key, text);
    }
}
