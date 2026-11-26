using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    // Contribution Man on how far you've got (the user's Nov 26 amendments, items 5 and 6: story/Shift amendments
    // 2026-11-26.md).
    // - On the plaza, the first moment of play after loading in (New Game after the film, or Continue; not coming home
    //   from a run): his line on the next story mission (none before mission 1: the tutorial shows the way), and on about
    //   two arrivals in three a nudge a few seconds later. Always a nudge if an upgrade's affordable, or if no lead's been
    //   taken after mission 3.
    // - In a push, once the SHIFT bar's full and he's only waiting in the ring: on about half the pushes, a "when we're
    //   home" line, never the same one twice running, and only if nothing more urgent is being said (it gives way).
    // - The nudges (the plaza's, and the push's case of a city cleared): the first that applies, skipping any of the last
    //   three said: an affordable upgrade, the leads (never one taken, a city cleared with another still open, one still
    //   open), the masts, STREAKFALL, the Archive, the stash, Travel, contracts, every lead closed. Only what's open now (a
    //   lead on the Leads tab and not done), never the twist. They count toward the Guide's gap, so he doesn't chatter.
    public partial class RunDirector
    {
        /// <summary>For tests: the odds of a nudge after the arrival's line (about two in three), and of a "when we're home"
        /// line in a push (about half).</summary>
        public static float NudgeChance = 2f / 3f, HomeChance = 0.5f;
        /// <summary>For tests: what he said on the last arrival (the stage line and the nudge, "" none), and in the last push.</summary>
        public string ArrivalStage { get; private set; } = "";
        public string ArrivalNudge { get; private set; } = "";
        public string PushHome { get; private set; } = "";
        /// <summary>For tests: arrivals seen this session (each load into play on the plaza).</summary>
        public int Arrivals { get; private set; }

        /// <summary>For tests: what he'd say in a push's "when we're home" now, and as a nudge now (ids joined by " + ";
        /// "" none); an arrival as if play had just begun on the plaza; and the last nudges forgotten.</summary>
        public string TestHomeLine() => string.Join(" + ", PickHome());
        public string TestNudge() => string.Join(" + ", PickNudge(null));
        public void TestArrive() => arrivalDue = true;
        public void TestForgetNudges() { lastNudges.Clear(); lastHome = ""; }

        readonly List<string> lastNudges = new List<string>(); // the last three nudges said, newest last
        string lastHome = "";
        bool wasStarted, arrivalDue, homeRolled, homeGiven;
        float homeFullAt;
        int reportAtRun = -1; // report pages in the Archive when the run began (one found this run is news)

        // Each frame: a load into play (the game's just started: New Game or Continue) is an arrival, once he's free on the
        // plaza (the film's gone, the fade's up, nothing's holding him).
        void UpdateArrival()
        {
            bool started = game.Started;
            if (started && !wasStarted) arrivalDue = true;
            wasStarted = started;
            if (!arrivalDue) return;
            if (!started || game.InRealCity || Session.InRun) { arrivalDue = started && !Session.InRun && !game.InRealCity; return; }
            if (game.Busy || game.Paused || OpeningFilm.Active || hud.Fade > 0.05f || game.Player == null || game.Player.Frozen) return;
            arrivalDue = false;
            StartCoroutine(Arrival(++Arrivals));
        }

        IEnumerator Arrival(int n)
        {
            ArrivalStage = ArrivalNudge = "";
            yield return new WaitForSeconds(1.2f); // (play's begun: let the picture settle first)
            for (float t = 0f; t < 8f && (GuideQuiet || (game.Comm != null && game.Comm.Talking)); t += 0.25f) yield return new WaitForSeconds(0.25f);
            if (n != Arrivals || game.InRealCity || Session.InRun || GuideQuiet) yield break;
            var d = Store.Data;
            var next = MissionBook.Next(d);
            string stage = next == null ? "p.done" : next.number >= 2 ? $"p.next.{next.id}" : "";
            bool onPlaza() => n == Arrivals && !game.InRealCity && !Session.InRun;
            if (stage.Length > 0 && SayProgress($"arrive{n}", stage, false, onPlaza))
            {
                ArrivalStage = stage;
                // The nudge, a few seconds after he's said it.
                for (float t = 0f; t < 12f && pending.ContainsKey($"arrive{n}"); t += 0.25f) { ResolvePending(); yield return new WaitForSeconds(0.25f); }
                for (float t = 0f; t < 10f && game.Comm != null && game.Comm.Talking; t += 0.25f) yield return new WaitForSeconds(0.25f);
                yield return new WaitForSeconds(2.5f);
            }
            // (Before mission 1 the tutorial shows the way: no nudges yet.)
            if (d.missionsDone.Count == 0) yield break;
            bool always = (UpgradeShown && CanAffordUpgrade) || (d.missionsDone.Contains("m3") && d.sidesDone.Count == 0 && string.IsNullOrEmpty(d.tracked));
            if (!always && Random.value >= NudgeChance) yield break;
            if (!onPlaza() || GuideQuiet) yield break;
            var nudge = PickNudge(null);
            if (nudge.Count == 0) yield break;
            if (SayNudge($"nudge{n}", nudge, false, onPlaza)) ArrivalNudge = string.Join(" + ", nudge);
        }

        // One of his progress lines, given to his box now: an ambient one gives way to anything more urgent and is dropped
        // if it can't come up at once; the others wait their turn. It counts toward the Guide's gap once it's come up.
        bool SayProgress(string key, string id, bool ambient, System.Func<bool> still, bool follows = false)
        {
            if (game.Comm == null || !StoryLines.Has(id) || pending.ContainsKey(key)) return false;
            var timing = game.Comm.Say(id, StoryLines.Get(id), 4f, ambient ? CommBox.AmbientWait : 6f, ambient ? CommBox.Kind.Ambient : CommBox.Kind.Event, still, follows);
            if (timing == null) return false;
            pending[key] = timing;
            guideNext = Mathf.Max(guideNext, Time.time + GuideGap);
            GuideLog.Add((id, Time.time, !ambient));
            Said.Add(id);
            return true;
        }

        // A nudge (one line, or a city cleared and then another's reminder, said as one thing), remembered so the next
        // three don't repeat it.
        bool SayNudge(string key, List<string> ids, bool ambient, System.Func<bool> still)
        {
            if (!SayProgress(key, ids[0], ambient, still)) return false;
            for (int i = 1; i < ids.Count; i++) SayProgress($"{key}.{i}", ids[i], ambient, still);
            foreach (var id in ids)
            {
                lastNudges.Remove(id);
                lastNudges.Add(id);
            }
            while (lastNudges.Count > 3) lastNudges.RemoveAt(0);
            return true;
        }

        /// <summary>The leads he can be nudged about: on the Leads tab (once it's open) and not done.</summary>
        List<SideDef> OpenSides()
        {
            var d = Store.Data;
            var list = new List<SideDef>();
            if (!MissionBook.Unlocked(d, "leads")) return list;
            foreach (var s in WorldBook.Sides) if (WorldBook.LeadOpen(d, s) && !WorldBook.SideDone(d, s.id)) list.Add(s);
            return list;
        }

        // Cities whose leads are all done (each has some).
        List<string> ClearedCities()
        {
            var d = Store.Data;
            var cities = new List<string>();
            foreach (var s in WorldBook.Sides) if (!cities.Contains(s.city)) cities.Add(s.city);
            cities.RemoveAll(c =>
            {
                foreach (var s in WorldBook.Sides) if (s.city == c && !WorldBook.SideDone(d, s.id)) return true;
                return false;
            });
            return cities;
        }

        // The cities he's been to: his missions' and the Logbook's (its names, turned to slugs).
        HashSet<string> BeenTo()
        {
            var d = Store.Data;
            var been = new HashSet<string>();
            foreach (var id in d.missionsDone) { var m = MissionBook.Get(id); if (m != null) been.Add(m.city); }
            var cities = game.Real.Index?.cities;
            if (cities != null)
                foreach (var e in d.logbook)
                    foreach (var c in cities)
                        if (c.name == e.city) been.Add(c.slug);
            return been;
        }

        // An open lead's reminder (n.s<N>), its city one he's been to or the next mission's first; not in <paramref name="besides"/>.
        string Reminder(List<SideDef> open, string besides)
        {
            var been = BeenTo();
            string nextCity = MissionBook.Next(Store.Data)?.city ?? "";
            var order = new List<SideDef>(open);
            order.RemoveAll(s => s.city == besides || !StoryLines.Has($"n.{s.id}") || lastNudges.Contains($"n.{s.id}"));
            int Rank(SideDef s) => been.Contains(s.city) ? 0 : s.city == nextCity ? 1 : 2;
            order.Sort((a, b) => Rank(a) != Rank(b) ? Rank(a).CompareTo(Rank(b)) : SideNumber(a).CompareTo(SideNumber(b)));
            return order.Count > 0 ? $"n.{order[0].id}" : "";
        }

        static int SideNumber(SideDef s) => int.TryParse(s.id.Substring(1), out int n) ? n : 99;

        /// <summary>
        /// The nudge that applies now (the first case that does, skipping lines among the last three nudges): one line, or a
        /// city cleared and another city's reminder. <paramref name="cleared"/>: in a push, the city he's in, if its leads are
        /// all done (the push's own case).
        /// </summary>
        List<string> PickNudge(string cleared)
        {
            var d = Store.Data;
            bool Fresh(string id) => StoryLines.Has(id) && !lastNudges.Contains(id);
            var open = OpenSides();
            bool after2 = d.missionsDone.Contains("m2");
            var one = new List<string>();
            // A city cleared, then a lead open in another: the push's case, and the plaza's third.
            List<string> ClearedThen(string city)
            {
                string reminder = Reminder(open, city);
                return city != null && reminder.Length > 0 && Fresh($"n.clear.{city}") ? new List<string> { $"n.clear.{city}", reminder } : null;
            }
            if (cleared != null) return ClearedThen(cleared) ?? one;
            if (UpgradeShown && CanAffordUpgrade && Fresh("upgrade.afford")) return new List<string> { "upgrade.afford" };
            if (after2 && d.sidesDone.Count == 0 && open.Count > 0)
            {
                string never = Fresh("n.side.never.1") ? "n.side.never.1" : Fresh("n.side.never.2") ? "n.side.never.2" : "";
                if (never.Length > 0) return new List<string> { never };
            }
            foreach (var city in ClearedCities())
            {
                var pair = ClearedThen(city);
                if (pair != null) return pair;
            }
            if (open.Count > 0)
            {
                string reminder = Reminder(open, null);
                if (reminder.Length > 0) return new List<string> { reminder };
            }
            bool shards = ArchiveBook.In(d, ArchiveBook.Shards).Count > 0 || d.silenced.Count > 0;
            bool mastOpen = false;
            foreach (var m in WorldBook.Masts) if (!d.silenced.Contains($"{m.city}:{m.landmark}")) mastOpen = true;
            if (shards && mastOpen && MissionBook.Unlocked(d, "travel") && Fresh("n.shards")) return new List<string> { "n.shards" };
            if (ArcadeShown)
            {
                if (d.arcadeBest <= 0 && d.arcadeBestStreak <= 0) { if (Fresh("n.arcade.never")) return new List<string> { "n.arcade.never" }; }
                else if (Random.value < 0.35f && Fresh("n.arcade.best")) return new List<string> { "n.arcade.best" };
            }
            if (ArchiveShown && ArchiveBook.Unread(d) > 0 && Fresh("n.archive.unread")) return new List<string> { "n.archive.unread" };
            if (d.banked[(int)ItemKind.PatchModule] + d.banked[(int)ItemKind.DependencyKey] > 0 && Fresh("n.stash")) return new List<string> { "n.stash" };
            if (after2 && MissionBook.Unlocked(d, "travel") && !d.logbook.Exists(e => e.kind == "free") && Fresh("n.travel.never"))
                return new List<string> { "n.travel.never" };
            if (after2 && MissionBook.Unlocked(d, "contracts") && !ContractRunsDone(d) && Fresh("n.contracts.never"))
                return new List<string> { "n.contracts.never" };
            if (MissionBook.Unlocked(d, "leads") && WorldBook.Sides.Count > 0 && d.sidesDone.Count >= WorldBook.Sides.Count && Fresh("n.side.all"))
                return new List<string> { "n.side.all" };
            return one;
        }

        bool ArcadeShown => ArcadeKiosk != null && ArcadeKiosk.Open;

        static bool ContractRunsDone(SaveData d) => d.history.Exists(r => string.IsNullOrEmpty(r.mission) && r.end == RunEnd.Extracted.ToString());

        // Contract runs extracted since the last story mission (the newest last in the history).
        static int ContractsSinceStory(SaveData d)
        {
            int n = 0;
            for (int i = d.history.Count - 1; i >= 0; i--)
            {
                var r = d.history[i];
                if (r.end != RunEnd.Extracted.ToString()) continue;
                if (!string.IsNullOrEmpty(r.mission)) break;
                n++;
            }
            return n;
        }

        /// <summary>
        /// In a push, his "when we're home" line: the first case that applies. A page found this run; banking this run makes
        /// an upgrade affordable; never a lead done with one open; a lead open in this city; this city's leads all done and
        /// another's open (the city cleared, then that one's reminder); STREAKFALL never played; the next mission waiting
        /// after three contracts or more; nothing left anywhere.
        /// </summary>
        List<string> PickHome()
        {
            var d = Store.Data;
            var s = Session;
            var list = new List<string>();
            int reports = ArchiveBook.In(d, ArchiveBook.Report).Count;
            if (s.PagesFound > 0 || (reportAtRun >= 0 && reports > reportAtRun)) { list.Add("x.page"); return list; }
            int value = s.PuzzleBonus;
            foreach (var item in s.Memory.Carried) value += item.value;
            int cheapest = Upgrades.Cheapest(d), spendable = Upgrades.Spendable(d);
            if (UpgradeShown && cheapest > 0 && spendable < cheapest && spendable + value >= cheapest) { list.Add("x.upgrade"); return list; }
            var open = OpenSides();
            if (d.sidesDone.Count == 0 && open.Count > 0) { list.Add("x.side.never"); return list; }
            string here = game.Real.Manifest?.slug ?? "";
            if (open.Exists(x => x.city == here)) { list.Add(lastHome == "x.side.here.1" ? "x.side.here.2" : "x.side.here.1"); return list; }
            if (ClearedCities().Contains(here))
            {
                var pair = PickNudge(here);
                if (pair.Count > 0) return pair;
            }
            if (ArcadeShown && d.arcadeBest <= 0 && d.arcadeBestStreak <= 0) { list.Add("x.arcade"); return list; }
            var next = MissionBook.Next(d);
            if (next != null && ContractsSinceStory(d) + (s.Mission == null ? 1 : 0) >= 3) { list.Add("x.story"); return list; }
            bool mastsLeft = false;
            foreach (var m in WorldBook.Masts) if (!d.silenced.Contains($"{m.city}:{m.landmark}")) mastsLeft = true;
            if (next == null && open.Count == 0 && d.sidesDone.Count >= WorldBook.Sides.Count && !mastsLeft) list.Add("x.all");
            return list;
        }

        // Each frame of a push: once the bar's full, on about half the pushes, his "when we're home" line when his box is free.
        void UpdatePushHome()
        {
            var s = Session;
            if (s.State != RunState.Extracting) { homeRolled = homeGiven = false; return; }
            if (!s.Charged || homeGiven) return;
            if (!homeRolled)
            {
                homeRolled = true;
                homeFullAt = Time.time;
                if (Random.value >= HomeChance) { homeGiven = true; return; }
            }
            if (Time.time - homeFullAt < 1.2f || game.Comm == null || game.Comm.BusyFor(CommBox.Kind.Ambient)) return;
            homeGiven = true;
            var ids = PickHome();
            if (ids.Count == 0 || ids[0] == lastHome) return;
            int run = s.RunId;
            bool still() => Session.State == RunState.Extracting && Session.RunId == run && Session.Charged && InRing;
            bool said = ids[0].StartsWith("n.") ? SayNudge($"home{run}.{Time.frameCount}", ids, true, still)
                                                 : SayProgress($"home{run}.{Time.frameCount}", ids[0], true, still);
            if (said) { lastHome = ids[0]; PushHome = string.Join(" + ", ids); }
        }
    }
}
