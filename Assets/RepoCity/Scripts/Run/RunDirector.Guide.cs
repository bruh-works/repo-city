using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    // Contribution Man's unprompted lines in play. Context, the first time Repo Man comes near something worth knowing: a
    // city's best landmarks, a crack, a dome, a mast, an Overwriter, an open uplink; on the plaza, the arcade and the
    // terminals. Hints, when he seems stuck: no headway on the objective for a while, walking away from an open uplink, low
    // Integrity, being chased, three minutes and one minute left. At most one every GuideGap seconds (the time warnings
    // and the ones about staying alive don't wait), each thing once a run or a visit (once ever on the plaza), never over
    // his other lines, a console, a menu, the map, the film or a shift; one that can't come up within a few seconds is
    // dropped (CommBox's stale).
    public partial class RunDirector
    {
        public const float GuideGap = 45f, StuckSeconds = 75f;

        /// <summary>For tests: the unprompted lines said, when (Time.time), and whether they could skip the wait.</summary>
        public readonly List<(string id, float at, bool urgent)> GuideLog = new List<(string, float, bool)>();

        // The landmarks per city he has something to say about, named exactly as the game labels them (RealLandmarks;
        // research/Landmarks by city.md). Their lines are lm.<city>.1 to lm.<city>.4, in this order.
        static readonly Dictionary<string, string[]> GuideMarks = new Dictionary<string, string[]>
        {
            ["toronto"] = new[] { "CN Tower", "Nathan Phillips Square", "St. Lawrence Market South", "Harbourfront Centre" },
            ["palo-alto"] = new[] { "El Palo Alto", "Stanford Stadium", "Historic Railroad Station", "HP Garage" },
            ["san-francisco"] = new[] { "Lombard Street", "Coit Tower", "Cable Car Turntable", "Union Square Park" },
            ["hangzhou"] = new[] { "Hangzhou Grand Theatre", "Century Park", "Hangzhou Olympic Sports Expo Centre Stadium", "杭州城市规划展览馆" },
            ["new-york-city"] = new[] { "Brooklyn Bridge", "South Street Seaport", "Chinatown", "Manhattan Bridge" },
            ["washington-dc"] = new[] { "Washington Monument", "Old Post Office Tower", "National Gallery of Art", "Old City Hall" },
            ["sydney"] = new[] { "Sydney Tower", "Darling Harbour", "ANZAC Bridge", "The Rocks Square" },
            ["dubai"] = new[] { "Burj Khalifa", "Dubai Fountain", "Dubai Opera", "Dubai Aquarium & Underwater Zoo" },
        };
        /// <summary>For tests: the landmarks he talks about, by city slug.</summary>
        public static IReadOnlyDictionary<string, string[]> GuideLandmarks => GuideMarks;

        readonly HashSet<string> guided = new HashSet<string>();
        float guideNext, guideCheck, progressAt, bestDistance = float.MaxValue, lastAway = float.MaxValue, awayFor, chasedFor;
        string progressKey = "";
        int stuckHints, hintObjective;

        /// <summary>For tests: as if Repo Man had made no headway for StuckSeconds, and (with <paramref name="gapToo"/>) as if
        /// his last unprompted line were long ago.</summary>
        public void TestGuideNow(bool stuck, bool gapToo)
        {
            if (stuck) progressAt = Time.time - StuckSeconds - 1f;
            if (gapToo) guideNext = 0f;
            guideCheck = 0f;
        }

        // A new run or visit: everything can be said again, and the clock for being stuck starts over.
        void ResetGuide()
        {
            guided.Clear();
            progressAt = Time.time;
            bestDistance = lastAway = float.MaxValue;
            awayFor = chasedFor = 0f;
            progressKey = "";
            stuckHints = hintObjective = 0;
        }

        /// <summary>For tests: no unprompted lines at all (the board camera's rides are timed on their own).</summary>
        public bool GuideMuted { get; set; }

        bool GuideQuiet => GuideMuted || game.Paused || game.Busy || !game.Started || MenuOpen || (game.Map != null && game.Map.IsOpen) ||
                           (game.Comm != null && game.Comm.IsOpen) || game.Player == null || game.Player.Frozen;

        // One unprompted line, if it hasn't been said this run or visit and nothing's in the way.
        bool Guide(string key, string id, bool urgent = false)
        {
            if (guided.Contains(key) || !StoryLines.Has(id) || GuideQuiet) return false;
            if (!urgent && Time.time < guideNext) return false;
            guided.Add(key);
            guideNext = Time.time + GuideGap;
            GuideLog.Add((id, Time.time, urgent));
            Said.Add(id); // (not LastLine: that stays the story's last line)
            game.Comm.Say(id, StoryLines.Get(id), 4f, 6f);
            return true;
        }

        void UpdateGuide()
        {
            if (game == null || game.Player == null || Time.time < guideCheck) return;
            guideCheck = Time.time + 0.5f;
            var s = Session;
            var me = game.Player.transform.position;
            if (s.ClockRunning)
            {
                if (GuideHints(s, me)) return;
                if (!game.Inside && GuideRunContext(s, me)) return;
            }
            if (game.InRealCity && !game.Inside)
            {
                if (GuideLandmark(me)) return;
                if (!s.InRun) GuideLead(me);
                return;
            }
            if (!game.InRealCity && !game.Inside && !s.InRun) GuidePlaza(me);
        }

        bool GuideHints(RunSession s, Vector3 me)
        {
            // The clock.
            float left = s.Remaining;
            if (s.Length > 240f && left <= 180f && left > 160f && Guide("time.3", "hint.time.3", true)) return true;
            if (left <= 60f && left > 45f && Guide("time.1", "hint.time.1", true)) return true;
            // Staying alive.
            if (s.IntegrityExact < s.MaxIntegrity * 0.35f && Guide("integrity", "hint.integrity", true)) return true;
            bool chased = false;
            foreach (var a in Squad.Agents) if (a != null && a.Current == Overwriter.State.Chase) { chased = true; break; }
            chasedFor = chased ? chasedFor + 0.5f : 0f;
            if (chasedFor >= 3f && Guide("chased", "hint.chased", true)) return true;
            // Walking away from an open uplink.
            if (s.ExtractionOpen && s.State == RunState.Active && !game.Inside)
            {
                float nearest = float.MaxValue;
                foreach (var e in exits) if (e.open) nearest = Mathf.Min(nearest, Flat(e.at - me));
                awayFor = nearest > 60f && nearest > lastAway + 0.4f ? awayFor + 0.5f : 0f;
                lastAway = nearest;
                if (awayFor >= 8f && Guide("away", "hint.extract.away")) return true;
            }
            // No headway: nothing done toward the objective, and no closer to its marker, for a while. Two hints for each
            // objective: the first one (the crack, the pages, the mast, the shard), then the uplink once it's open.
            int obj = s.ExtractionOpen ? 2 : 1;
            if (obj != hintObjective) { hintObjective = obj; stuckHints = 0; }
            string key = $"{s.Repairs}:{s.PagesFound}:{s.ExtractionOpen}:{s.ShardNeeded}:{s.TransmitterNeeded}:{game.Inside}";
            if (Stuck(key, me) && stuckHints < 2)
            {
                var m = s.Mission;
                string id = m != null ? $"hint.{m.id}.{obj}.{stuckHints + 1}" : "";
                if (!StoryLines.Has(id)) id = $"hint.run.{obj}.{stuckHints + 1}";
                if (Guide($"stuck{obj}.{stuckHints}", id))
                {
                    stuckHints++;
                    progressAt = Time.time;
                    return true;
                }
            }
            return false;
        }

        // True once there's been no headway for StuckSeconds: what's been done (the key) hasn't changed, and Repo Man got
        // no closer to the marker he's following.
        bool Stuck(string key, Vector3 me)
        {
            var wp = game.ShownWaypoint;
            float d = wp != null ? Flat(wp.position - me) : float.MaxValue;
            if (key != progressKey) { progressKey = key; progressAt = Time.time; bestDistance = d; }
            else if (d < bestDistance - 20f) { bestDistance = d; progressAt = Time.time; }
            return Time.time - progressAt >= StuckSeconds;
        }

        // Free roam, following a lead: its marker hasn't come any closer for a while (two hints a visit).
        void GuideLead(Vector3 me)
        {
            var wp = game.ShownWaypoint;
            if (wp == null || string.IsNullOrEmpty(Store.Data.tracked) || stuckHints >= 2) return;
            if (Stuck("lead:" + wp.label, me) && Guide($"lead{stuckHints}", $"hint.free.{stuckHints + 1}"))
            {
                stuckHints++;
                progressAt = Time.time;
            }
        }

        bool GuideRunContext(RunSession s, Vector3 me)
        {
            foreach (var door in contractDoors.Values)
                if (Flat(door - me) < 35f && Guide("crack", "ctx.crack")) return true;
            foreach (var h in Field.Hazards)
                if (Flat(h.center - me) < 50f && !Said.Contains("m1.dome") && Guide("dome", "ctx.dome")) return true;
            foreach (var m in masts)
                if (!m.silenced && Flat(m.at - me) < 70f && !Said.Contains("tx.first") && Guide("mast", "ctx.mast")) return true;
            foreach (var a in Squad.Agents)
                if (a != null && Flat(a.transform.position - me) < 35f && !Said.Contains("ow.first") && Guide("overwriter", "ctx.overwriter")) return true;
            foreach (var e in exits)
                if (e.open && Flat(e.at - me) < 40f && Guide("extract", "ctx.extract")) return true;
            return false;
        }

        bool GuideLandmark(Vector3 me)
        {
            var slug = game.Real.Manifest?.slug;
            var marks = game.Real.Landmarks;
            if (slug == null || marks == null || !GuideMarks.TryGetValue(slug, out var names)) return false;
            foreach (var l in marks.Landmarks)
            {
                int n = System.Array.IndexOf(names, l.name);
                if (n >= 0 && Flat(l.position - me) < 70f && Guide("lm:" + l.name, $"lm.{slug}.{n + 1}")) return true;
            }
            return false;
        }

        // On the plaza, once ever each (they're saved): the arcade, and the terminals once they're open.
        void GuidePlaza(Vector3 me)
        {
            var seen = Store.Data.seen;
            void Once(string id, Vector3 at, bool shown)
            {
                if (!shown || seen.Contains(id) || Flat(at - me) > 12f) return;
                if (Guide(id, id)) { seen.Add(id); Store.Save(); }
            }
            if (game.Arcade != null) Once("ctx.arcade", game.Arcade.Spot, true);
            Once("ctx.upgrade", UpgradeSpot, UpgradeShown);
            Once("ctx.archive", ArchiveSpot, ArchiveShown);
        }
    }
}
