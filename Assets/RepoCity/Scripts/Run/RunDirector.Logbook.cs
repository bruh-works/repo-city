using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace RepoCity.Run
{
    // The Logbook (the pause menu's) and the short briefs. A run, or a visit to a real city in free roam, opens an entry
    // that keeps the whole brief (Contribution Man's full lines and the objectives), every line he says during it, and the
    // long things play shows only a line of (report pages, Relay packets, broadcasts). The end files the full report (the
    // commit log or the loss report, as the old screens showed it) and what it opened. In play he gives only the short
    // version: a line or two when Repo Man lands (the goal and a tip) and when the run ends; a small line off to the side
    // says the Logbook has the rest.
    public partial class RunDirector
    {
        /// <summary>The Logbook entry being written now (a run, or a visit to a real city); null between them.</summary>
        public LogEntry LogNow { get; private set; }
        /// <summary>The last run's full report, as the commit or loss screen used to show it (also in its Logbook entry).</summary>
        public string ReportText { get; private set; } = "";
        /// <summary>How many times a run's report has been filed (tests wait on it).</summary>
        public int Reports { get; private set; }
        /// <summary>The run whose report was filed last (its RunId; tests wait for the run they're in).</summary>
        public int ReportRun { get; private set; } = -1;

        /// <summary>Every entry, oldest first.</summary>
        public List<LogEntry> Logbook => Store.Data.logbook;

        LogEntry OpenLog(string kind, string title, string city, string brief)
        {
            var d = Store.Data;
            if (LogNow != null) CloseLog(LogNow.report, LogNow.unlocked); // one left open (Back to Title mid-visit) is kept as it was
            var e = new LogEntry
            {
                runId = kind == "free" ? 0 : Session.RunId, kind = kind, title = title, city = city, brief = brief,
                when = System.DateTime.Now.ToString("MMM d, yyyy  HH:mm", CultureInfo.InvariantCulture),
            };
            d.logbook.Add(e);
            while (d.logbook.Count > LogEntry.Keep) d.logbook.RemoveAt(0);
            LogNow = e;
            Store.Save();
            return e;
        }

        /// <summary>A long thing seen on the way (a page's text, a packet, a broadcast), kept whole in the Logbook (false if
        /// no entry is open).</summary>
        bool Note(string text)
        {
            if (LogNow == null || string.IsNullOrEmpty(text)) return false;
            LogNow.notes.Add(text);
            return true;
        }

        /// <summary>Something long seen on the way (a broadcast, a packet): the whole of it into the Logbook, and a line off
        /// to the side: all of it if it fits on the one line, else what it is and where to read it. A rumor's count (2/3)
        /// shows either way.</summary>
        void Notice(string text, string what, float seconds, string count = "")
        {
            bool kept = Note(text);
            string tail = string.IsNullOrEmpty(count) ? "" : "   " + count;
            string whole = GameHud.OneLine(text) + tail;
            hud.Toast(!kept || whole.Length <= GameHud.NoticeLength ? whole : $"{what}{tail}   In the Logbook", seconds);
        }

        // Every line he says while an entry is open goes into it (CommBox.Spoke).
        void OnSpoke(string id, string text)
        {
            if (LogNow != null && !string.IsNullOrEmpty(text) && !id.StartsWith("test.")) LogNow.said.Add(text);
            SavedOnce(id);
            if (id == "patch.tutorial" && !Store.Data.seen.Contains(id)) { Store.Data.seen.Add(id); Store.Save(); }
            if ((id == "upgrade.afford" || id == "upgrade.intro") && !Store.Data.seen.Contains("upgrade.afford"))
            {
                Store.Data.seen.Add("upgrade.afford");
                Store.Save();
            }
        }

        void CloseLog(string report, string unlocked)
        {
            if (LogNow == null) return;
            LogNow.report = report ?? "";
            LogNow.unlocked = unlocked ?? "";
            LogNow = null;
            Store.Save();
        }

        // ---------- the start ----------

        /// <summary>
        /// Landing for a run: its Logbook entry opens with the whole brief, a line off to the side names it, and
        /// Contribution Man gives the short version (a story mission's own, else the contract run's).
        /// </summary>
        public void BeginRun(string cameOut)
        {
            var s = Session;
            var m = s.Mission;
            string city = game.Real.Manifest != null ? game.Real.Manifest.name : s.City;
            var brief = new StringBuilder();
            if (m != null)
            {
                string repo = s.Contracts.Count > 0 ? s.Contracts[0].Def.repo : MissionRepo(m);
                foreach (var id in m.brief ?? new string[0])
                    if (StoryLines.Has(id)) brief.Append($"Contribution Man: \"{StoryLines.Get(id, ("repo", repo), ("city", city))}\"\n");
                if (!string.IsNullOrEmpty(m.arrive) && StoryLines.Has(m.arrive)) brief.Append($"Contribution Man: \"{StoryLines.Get(m.arrive)}\"\n");
                brief.Append('\n');
            }
            brief.Append(ArrivalText(cameOut));
            OpenLog(m != null ? "mission" : "contract", m != null ? $"Mission {m.number}: {m.title}" : s.Drill ? "Drill" : "Contract run", city, brief.ToString());
            hud.Toast(m != null ? $"MISSION {m.number}: {m.title.ToUpperInvariant()}   {Clock(s.Length)} in {city}   Brief in Logbook"
                                : $"{(s.Drill ? "DRILL" : "RUN")}   {Clock(s.Length)} in {city}   Brief in Logbook", 5f);
            StartBrief(m);
        }

        // The goal and a tip, a line or two: a story mission's own (its arrive line is the tip where it has no other), else
        // the contract run's. Anything still waiting from before the run gives way.
        void StartBrief(MissionDef m)
        {
            game.Comm?.Interrupt(); // (the Nov 24 audit: the last mission's end brief made the landing's wait up to 6 s)
            if (m == null) { Brief(Session.Contracts.Count > 0 ? "run.start.contract" : "run.start.open", 4f); PatchTip(); return; }
            Brief($"{m.id}.start", 4f);
            if (StoryLines.Has($"{m.id}.start.2")) Brief($"{m.id}.start.2", 3f);
            else if (!string.IsNullOrEmpty(m.arrive)) Brief(m.arrive, 3f);
            PatchTip();
        }

        // The first run with a Patch Module: how to use it, as the brief's last line (saved as said once it's heard).
        bool patchTip;
        void PatchTip()
        {
            if (!patchTip) return;
            patchTip = false;
            if (!Store.Data.seen.Contains("patch.tutorial")) Brief("patch.tutorial", 6f);
        }

        /// <summary>How long a debrief line can be to stand in as a mission's end line (else it has its own, m5.end).</summary>
        public const int EndLineLength = 100;

        /// <summary>Landing in a real city in free roam: its Logbook entry opens, and he says what this city is (and the
        /// lead being followed here, if there is one).</summary>
        public void BeginVisit(string cityName, string slug, int towers, string cameOut)
        {
            ResetGuide();
            var lead = Store.Data.tracked;
            var side = string.IsNullOrEmpty(lead) ? null : WorldBook.Side(lead);
            bool leadHere = side != null && side.city == slug && !WorldBook.SideDone(Store.Data, side.id);
            var brief = new StringBuilder($"Free roam in {cityName}: no clock, no Overwriters, nothing to lose. {towers} repos live here; their map tables shift you back.");
            if (cameOut.Length > 0) brief.Append(cameOut);
            if (leadHere && StoryLines.Has(side.id + ".lead")) brief.Append($"\n\nFollowing: {side.title}\nContribution Man: \"{StoryLines.Get(side.id + ".lead")}\"\n{LeadObjective(side)}");
            OpenLog("free", leadHere ? $"Free roam: {side.title}" : "Free roam", cityName, brief.ToString());
            game.Comm?.Interrupt();
            hud.Toast($"{cityName}   Free roam   Hold {Buttons.Uplink} for an uplink home   Brief in Logbook", 5f);
            visitStarted = Time.time;
            if (leadHere && StoryLines.Has(side.id + ".lead")) Brief(side.id + ".lead", 4f);
            else
            {
                if (StoryLines.Has($"arrive.{slug}")) Brief($"arrive.{slug}", 4f);
                Brief("free.enter", 4f);
            }
        }

        /// <summary>Back to Repo City from free roam: the visit's entry closes, and he says so.</summary>
        public void EndVisit()
        {
            ResetGuide();
            if (LogNow != null && LogNow.kind == "free")
            {
                CloseLog("Back to Repo City. Free roam commits nothing; fixes heal a tower for a while, and what you found is in the Archive.", "");
                hud.Toast("Back in Repo City   Logbook updated", 3.5f);
            }
            game.Comm?.Interrupt();
            Brief("free.leave", 3f);
        }

        /// <summary>A repair landed on a run: a line off to the side, the whole of it in the Logbook, and his word on what's
        /// next (a story mission's own line, else the contract run's).</summary>
        public void Repaired(string issue, string contract, string reward, bool exitOpened, bool contractDone)
        {
            var s = Session;
            Note($"Fixed {issue}\n{contract}{reward}" + (exitOpened ? "\nThe extraction point is open: follow the gold marker." : ""));
            string got = reward.StartsWith("+") ? $"   +Commit Fragment   Memory {s.Memory.Used}/{s.Memory.Capacity}" : reward.Length > 0 ? "   Memory full" : "";
            hud.Toast($"FIXED {Cut(issue ?? "", 44)}" + (contractDone ? $"   Contract {s.ContractsDone} of {s.Contracts.Count}" : "") + got, 4f);
            if (contractDone && RepairLine().Length > 0) return; // a story mission's own word on it (mission 1's "m1.fixed")
            if (exitOpened && StoryLines.Has("run.extract.open"))
            {
                LastLine = "run.extract.open";
                Said.Add("run.extract.open");
                game.Comm?.Say("run.extract.open", StoryLines.Get("run.extract.open"), 3f, 0f, CommBox.Kind.Event, () => Session.ClockRunning, follows: true);
            }
            else if (contractDone && s.Mission == null) Speak(s.ContractsDone < s.Contracts.Count ? "run.contract.done" : "run.contract.last", 3f);
        }

        // ---------- the Records ----------

        /// <summary>The Logbook's Records: finished stories, oldest first (New Game keeps them).</summary>
        public List<FinishRecord> Records => Store.Data.finishes;

        /// <summary>The story's finished (mission 8's choice made): its record for the Logbook's Records, once a save.</summary>
        void RecordFinish()
        {
            var d = Store.Data;
            if (d.finishRecorded || string.IsNullOrEmpty(d.ending)) return;
            int tiers = 0, tiersAll = 0;
            foreach (var u in d.upgrades) tiers += u.tier;
            foreach (var u in Upgrades.All) tiersAll += u.prices.Length;
            int last = d.finishes.Count > 0 ? d.finishes[d.finishes.Count - 1].number : 0;
            int missions = 0; // the story's own (a test's made-up missions don't count)
            foreach (var m in MissionBook.All) if (d.missionsDone.Contains(m.id)) missions++;
            d.finishes.Add(new FinishRecord
            {
                number = last + 1,
                started = d.startedOn ?? "",
                finished = System.DateTime.Now.ToString("MMM d, yyyy", CultureInfo.InvariantCulture),
                ending = d.ending,
                playSeconds = string.IsNullOrEmpty(d.startedOn) ? 0f : d.playSeconds,
                missions = missions,
                runs = d.nextRunId - 1,
                extractions = d.extractions,
                score = d.score,
                upgrades = tiers,
                upgradesAll = tiersAll,
                sides = d.sidesDone.Count,
                sidesAll = WorldBook.Sides.Count,
                masts = d.silenced.Count,
                archive = d.archive.Count,
                noHint = d.noHintSolves,
                arcadeBest = d.arcadeBest,
                arcadeStreak = d.arcadeBestStreak,
            });
            d.finishRecorded = true;
            Store.Save();
        }

        /// <summary>
        /// New Game over this save (RepoCityGame.StartOver): a finished story leaves its record first (a save finished
        /// before the Records were kept, too), then the save is erased; only the Records stay.
        /// </summary>
        public void StartOver()
        {
            RecordFinish();
            Store.StartOver();
            LogNow = null;
            ReportText = "";
            Said.Clear();
            GuideLog.Clear();
            ResetGuide();
            RefreshTerminals();
        }

        // ---------- the end ----------

        // A finished run: its report into the Logbook (the commit log or the loss report, unchanged), one line off to the
        // side, and his short end brief: a story mission's own line (and what it opened), else the run's.
        // A screen's last line, naming the button that closes it: E on the keyboard, X or Square on a pad.
        static bool KeyLine(string line) => line.StartsWith("E  ") || line.StartsWith("X  ") || line.StartsWith("Square  ");

        void FileReport(RunRecord record, bool extracted, string why, out List<string> endLines)
        {
            endLines = new List<string>();
            game.Comm?.Interrupt(); // the run's lines (one still on screen too) don't play at home; the end brief is next
            var his = new List<(string, string)>();
            bool withdrawn = Session.End == RunEnd.Withdrawn;
            string back = withdrawn ? ReturnLine() : null; // Return to Repo City: one of his five lines
            string report = record == null ? LastReport : extracted ? CommitLog(record, his) : withdrawn ? ReturnReport(record, back, his)
                          : LossReport(record, why, his);
            // The screens' last line told the player which key to press; the Logbook doesn't need it.
            var lines = new List<string>(report.Split('\n'));
            while (lines.Count > 0 && (lines[lines.Count - 1].Trim().Length == 0 || KeyLine(lines[lines.Count - 1]))) lines.RemoveAt(lines.Count - 1);
            var full = new StringBuilder(string.Join("\n", lines));
            if (his.Count > 0)
            {
                full.Append("\n\n");
                foreach (var (_, text) in his) full.Append($"Contribution Man: \"{text}\"\n");
            }
            ReportText = full.ToString().TrimEnd();
            var m = MissionBook.Get(record?.mission);
            bool done = extracted && m != null && Session.MissionCompleted;
            string unlocked = done ? string.Join(", ", Opened(m)) : "";
            CloseLog(ReportText, unlocked);
            Reports++;
            ReportRun = Session.RunId;
            hud.Toast(withdrawn ? "BACK IN REPO CITY   Nothing from the run kept   Report in Logbook"
                      : !extracted ? "WORKING TREE DISCARDED   Report in Logbook"
                      : (done ? $"MISSION {m.number} COMPLETE" : "EXTRACTED") + $"   +{record?.score ?? 0} score   Report in Logbook", 5f);

            if (done)
            {
                // Its own end line, else its debrief while the lines stay short (two at most); then what it opened.
                if (!m.ending)
                {
                    if (StoryLines.Has($"{m.id}.end")) endLines.Add($"{m.id}.end");
                    else
                        foreach (var line in m.debrief ?? new string[0])
                        {
                            string id = DebriefLine(line);
                            if (endLines.Count >= 2 || !StoryLines.Has(id) || StoryLines.Get(id).Length > EndLineLength) break;
                            endLines.Add(id);
                        }
                }
                if (!string.IsNullOrEmpty(m.unlockLine) && Built(m.unlockLine)) endLines.Add(UnlockLine(m));
            }
            else if (extracted) endLines.Add("end.success");
            else if (withdrawn) endLines.Add(back);
            else endLines.Add(Session.End == RunEnd.OutOfTime ? "end.time" : Session.End == RunEnd.IntegrityLost ? "end.decompiled" : "end.abandoned");
            // The first time the banked score covers a patch, once the Upgrade terminal is open: he says so (once ever; the
            // terminal's own "you've banked enough" counts).
            // (It counts as said once it's heard: OnSpoke.)
            if (!endLines.Contains("upgrade.intro") && AffordLineDue) endLines.Add("upgrade.afford");
        }

        /// <summary>The end brief would say "you can afford a patch now": the Upgrade terminal is open, the banked score
        /// first covers its cheapest upgrade, nothing's been bought yet, and he hasn't said it (or "you've banked enough").</summary>
        public bool AffordLineDue => UpgradeShown && CanAffordUpgrade && Store.Data.spent == 0 && !Store.Data.seen.Contains("upgrade.afford") &&
                                     StoryLines.Has("upgrade.afford");
    }
}
