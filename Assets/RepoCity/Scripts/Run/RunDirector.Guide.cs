using System.Collections.Generic;
using RepoCity.Arcade;
using UnityEngine;

namespace RepoCity.Run
{
    // Contribution Man's unprompted lines in play. Context, as Repo Man comes up to something worth knowing: a city's best
    // landmarks, the crack he's after, a dome, a mast, an Overwriter, an open uplink; on the plaza, the arcade (when he
    // walks up to it) and the terminals. Hints, when he seems stuck: no headway on the objective for a while, walking away
    // from an open uplink, low Integrity, being chased, three minutes and one minute left.
    // When (the Nov 24 playtest: lines came late, and one about a crack after it was fixed):
    // - A line has a moment: when its condition starts to hold. Coming up to something counts from its radius, or from
    //   LeadSeconds away at Repo Man's closing speed, so he speaks before Repo Man gets there, on foot or on the board.
    // - A line that can't come up within CommBox.AmbientWait of its moment is dropped, never said late. It can come again
    //   at a new moment (after its condition stops holding). Right before it shows, its condition is checked again.
    // - Reactions (the crack ahead, the uplink, a dome, a mast, an Overwriter) and the warnings (time, Integrity, a chase)
    //   go ahead of other lines and take over from an ambient one on screen. The rest (the landmarks, the plaza's lines,
    //   the stuck hints) wait out GuideGap after his last unprompted line, so he doesn't chatter.
    // - Each thing once a run or a visit (once ever on the plaza), never over a menu, the map, the film or a shift.
    public partial class RunDirector
    {
        public const float GuideGap = 45f, StuckSeconds = 75f;
        /// <summary>How far ahead he speaks about what Repo Man is coming up to: this many seconds at his closing speed.</summary>
        public const float LeadSeconds = 6f;

        /// <summary>For tests: the unprompted lines given to his box, when (Time.time), and whether they were reactions (no
        /// wait for the gap).</summary>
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

        readonly HashSet<string> guided = new HashSet<string>();                                   // came up this run or visit
        readonly Dictionary<string, bool> holding = new Dictionary<string, bool>();                // its condition at the last check
        readonly Dictionary<string, CommBox.Timing> pending = new Dictionary<string, CommBox.Timing>(); // given, not up yet
        readonly HashSet<string> retried = new HashSet<string>(), savedOnce = new HashSet<string>(), looked = new HashSet<string>();
        readonly HashSet<int> enteredTowers = new HashSet<int>();                                  // towers he's been in this run
        float guideNext, guideCheck, progressAt, bestDistance = float.MaxValue, lastAway = float.MaxValue, awayFor, chasedFor;
        string progressKey = "";
        int stuckHints, hintObjective;
        bool spokeThisCheck, plazaSet, plazaLeft;
        Vector3 plazaStart;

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
            ResolvePending(); // a plaza line that came up is kept as said, once ever
            guided.Clear();
            holding.Clear();
            pending.Clear();
            enteredTowers.Clear();
            progressAt = Time.time;
            bestDistance = lastAway = float.MaxValue;
            awayFor = chasedFor = 0f;
            progressKey = "";
            stuckHints = hintObjective = 0;
            plazaSet = plazaLeft = false;
        }

        /// <summary>For tests: no unprompted lines at all (the board camera's rides are timed on their own).</summary>
        public bool GuideMuted { get; set; }

        // Nothing to say over: a menu, the map, the film, a shift or a door, a screen or a console he's talking over.
        bool GuideQuiet => GuideMuted || game.Paused || game.Busy || !game.Started || MenuOpen || (game.Map != null && game.Map.IsOpen) ||
                           (game.Comm != null && game.Comm.IsOpen && game.Comm.CurrentMode != CommBox.Mode.Play) || game.Player == null || game.Player.Frozen;

        // Repo Man's speed over the ground (the board's too).
        Vector3 Moving => game.Player != null ? game.Player.Planar : Vector3.zero;

        /// <summary>
        /// Repo Man is coming up to a spot: inside the radius, or heading at it fast enough to be there within LeadSeconds
        /// (at a sprint or on the board, a word comes before he's on top of it).
        /// </summary>
        bool Reaching(Vector3 at, float radius)
        {
            var to = at - game.Player.transform.position;
            to.y = 0f;
            float d = to.magnitude;
            if (d < radius) return true;
            float closing = d > 0.01f ? Vector3.Dot(Moving, to / d) : 0f;
            return closing > 1f && d < closing * LeadSeconds;
        }

        // Lines given to his box: one that came up counts as said (a plaza line, once ever); one that was dropped can come
        // again at its next moment, or at once for a hint that stays true (he's still stuck).
        void ResolvePending()
        {
            if (pending.Count == 0) return;
            var done = new List<string>();
            foreach (var kv in pending)
            {
                var t = kv.Value;
                if (t.shown >= 0f)
                {
                    done.Add(kv.Key);
                    guided.Add(kv.Key);
                    if (t.kind == CommBox.Kind.Ambient) guideNext = Mathf.Max(guideNext, Time.time + GuideGap);
                    if (savedOnce.Contains(kv.Key) && !Store.Data.seen.Contains(kv.Key)) { Store.Data.seen.Add(kv.Key); Store.Save(); }
                    // A stuck hint that came up: the next one (if any) only after another stretch without headway.
                    if (kv.Key.StartsWith("stuck") || kv.Key.StartsWith("lead")) { stuckHints++; progressAt = Time.time; }
                }
                else if (t.dropped.Length > 0)
                {
                    done.Add(kv.Key);
                    if (retried.Contains(kv.Key)) holding.Remove(kv.Key);
                }
            }
            foreach (var k in done) pending.Remove(k);
        }

        bool AmbientPending()
        {
            foreach (var t in pending.Values) if (t.kind == CommBox.Kind.Ambient) return true;
            return false;
        }

        /// <summary>
        /// One unprompted line at its moment: when <paramref name="now"/> starts to hold (it's checked every half second).
        /// Not if it's come up this run or visit, or one is already waiting; an ambient line not within GuideGap of his last,
        /// while a reaction (<paramref name="reaction"/>) goes ahead of the other lines. <paramref name="still"/> is checked
        /// right before it shows. If it can't come up within CommBox.AmbientWait it's dropped and can come again at its next
        /// moment. A line about a state that's true every moment it lasts (<paramref name="retry"/>: being stuck, time
        /// running out) has no single moment: it comes at the first chance while it holds.
        /// </summary>
        bool Guide(string key, string id, bool now, System.Func<bool> still, bool reaction = false, bool retry = false, bool once = false)
        {
            looked.Add(key);
            if (guided.Contains(key) || pending.ContainsKey(key) || spokeThisCheck) return false; // (a line given this check: its moment next check)
            // A line that comes at the first chance while it holds waits until his box is free of what it couldn't take
            // over from, and is said then (at once, while it's still true), not queued to come late.
            if (retry && game.Comm != null && game.Comm.BusyFor(reaction ? CommBox.Kind.Event : CommBox.Kind.Ambient)) return false;
            holding.TryGetValue(key, out bool was);
            holding[key] = now;
            if (!now || (was && !retry) || !StoryLines.Has(id)) return false;
            if (!reaction && (Time.time < guideNext || AmbientPending())) return false; // too soon after his last: this moment's missed
            var timing = game.Comm.Say(id, StoryLines.Get(id), 4f, CommBox.AmbientWait, reaction ? CommBox.Kind.Event : CommBox.Kind.Ambient, still);
            if (timing == null) return false;
            pending[key] = timing;
            if (retry) retried.Add(key);
            if (once) savedOnce.Add(key);
            if (reaction) guideNext = Mathf.Max(guideNext, Time.time + GuideGap); // the ambient ones wait it out after a reaction too
            spokeThisCheck = true;
            GuideLog.Add((id, Time.time, reaction));
            Said.Add(id); // (not LastLine: that stays the story's last line)
            return true;
        }

        void UpdateGuide()
        {
            if (game == null || game.Player == null || Time.time < guideCheck) return;
            guideCheck = Time.time + 0.5f;
            ResolvePending();
            if (game.Inside) enteredTowers.Add(game.InsideRepo);
            if (GuideQuiet) return;
            spokeThisCheck = false;
            looked.Clear();
            var s = Session;
            var me = game.Player.transform.position;
            if (s.ClockRunning)
            {
                GuideHints(s, me);
                if (!game.Inside) GuideRunContext(s, me);
            }
            if (game.InRealCity && !game.Inside)
            {
                GuideLandmark(me);
                if (!s.InRun) GuideLead(me);
                if (!s.InRun) GuideUplink();
            }
            if (!game.InRealCity && !game.Inside && !s.InRun) GuidePlaza(me);
            // What wasn't looked at this check (he's inside, or somewhere else) doesn't hold: coming back to it is a moment.
            if (holding.Count > looked.Count)
            {
                var gone = new List<string>();
                foreach (var k in holding.Keys) if (!looked.Contains(k)) gone.Add(k);
                foreach (var k in gone) holding[k] = false;
            }
        }

        bool Chased()
        {
            foreach (var a in Squad.Agents) if (a != null && a.Current == Overwriter.State.Chase) return true;
            return false;
        }

        float OpenExitDistance(Vector3 me)
        {
            float nearest = float.MaxValue;
            foreach (var e in exits) if (e.open) nearest = Mathf.Min(nearest, Flat(e.at - me));
            return nearest;
        }

        // What's been done toward the objective (it changes with every bit of headway).
        string ProgressKey(RunSession s) => $"{s.Repairs}:{s.PagesFound}:{s.ExtractionOpen}:{s.ShardNeeded}:{s.TransmitterNeeded}:{game.Inside}";

        void GuideHints(RunSession s, Vector3 me)
        {
            // The clock (a warning held up behind another line comes at the next chance while it's still about right).
            float left = s.Remaining;
            Guide("time.3", "hint.time.3", s.Length > 240f && left <= 180f && left > 165f,
                  () => Session.ClockRunning && Session.Remaining > 165f, reaction: true, retry: true);
            Guide("time.1", "hint.time.1", left <= 60f && left > 50f, () => Session.ClockRunning && Session.Remaining > 50f, reaction: true, retry: true);
            // Staying alive.
            Guide("integrity", "hint.integrity", s.IntegrityExact < s.MaxIntegrity * 0.35f,
                  () => Session.ClockRunning && Session.IntegrityExact < Session.MaxIntegrity * 0.45f, reaction: true, retry: true);
            chasedFor = Chased() ? chasedFor + 0.5f : 0f;
            Guide("chased", "hint.chased", chasedFor >= 3f, () => Session.ClockRunning && Chased(), reaction: true, retry: true);
            // Walking away from an open uplink.
            bool away = false;
            if (s.ExtractionOpen && s.State == RunState.Active && !game.Inside)
            {
                float nearest = OpenExitDistance(me);
                awayFor = nearest > 60f && nearest > lastAway + 0.4f ? awayFor + 0.5f : 0f;
                lastAway = nearest;
                away = awayFor >= 8f;
            }
            else awayFor = 0f;
            Guide("away", "hint.extract.away", away, () => Session.State == RunState.Active && Session.ExtractionOpen && !game.Inside &&
                                                          OpenExitDistance(game.Player.transform.position) > 60f, retry: true);
            // No headway: nothing done toward the objective, and no closer to its marker, for a while. Two hints for each
            // objective: the first one (the crack, the pages, the mast, the shard), then the uplink once it's open. Being
            // stuck is true every moment it lasts, so a hint that couldn't come up comes at the next chance.
            int obj = s.ExtractionOpen ? 2 : 1;
            if (obj != hintObjective) { hintObjective = obj; stuckHints = 0; }
            string key = ProgressKey(s);
            bool stuck = Stuck(key, me) && stuckHints < 2;
            var m = s.Mission;
            string id = m != null ? $"hint.{m.id}.{obj}.{stuckHints + 1}" : "";
            if (!StoryLines.Has(id)) id = $"hint.run.{obj}.{stuckHints + 1}";
            Guide($"stuck{obj}.{stuckHints}", id, stuck, () => Session.ClockRunning && ProgressKey(Session) == key, retry: true);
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

        // Free roam: once a save, a minute into a visit, his word on how to get home from out here (the Nov 26 evening
        // playtest, item 4: the free-roam uplink).
        float visitStarted;
        void GuideUplink()
        {
            if (Store.Data.seen.Contains("free.uplink.hint") || Time.time - visitStarted < 60f) return;
            Guide("free.uplink.hint", "free.uplink.hint", !FreeUplinkOpen, () => !Session.InRun && game.InRealCity && !FreeUplinkOpen, once: true);
        }

        // Free roam, following a lead: its marker hasn't come any closer for a while (two hints a visit).
        void GuideLead(Vector3 me)
        {
            var wp = game.ShownWaypoint;
            if (wp == null || string.IsNullOrEmpty(Store.Data.tracked) || stuckHints >= 2) return;
            string key = "lead:" + wp.label;
            bool stuck = Stuck(key, me);
            Guide($"lead{stuckHints}", $"hint.free.{stuckHints + 1}", stuck, () => !Session.InRun && progressKey == key && game.InRealCity, retry: true);
        }

        // The crack he's after, still ahead of him: not fixed, and he hasn't been in its tower this run.
        bool CrackAhead(float radius)
        {
            if (game.Inside) return false;
            foreach (var c in Session.Contracts)
                if (!c.Complete && contractDoors.TryGetValue(c.Def.id, out var door) && !enteredTowers.Contains(RepoIndex(c.Def.repo)) && Reaching(door, radius))
                    return true;
            return false;
        }

        bool DomeAhead(float radius)
        {
            foreach (var h in Field.Hazards) if (Reaching(h.center, radius)) return true;
            return false;
        }

        bool MastAhead(float radius)
        {
            foreach (var m in masts) if (!m.silenced && Reaching(m.at, radius)) return true;
            return false;
        }

        bool OverwriterNear(float radius)
        {
            foreach (var a in Squad.Agents) if (a != null && Reaching(a.transform.position, radius)) return true;
            return false;
        }

        bool UplinkAhead(float radius)
        {
            if (Session.State != RunState.Active || game.Inside) return false;
            foreach (var e in exits) if (e.open && Reaching(e.at, radius)) return true;
            return false;
        }

        // What's in front of him on a run: reactions, said as he comes up to it, at the first moment his box is free while
        // it's still ahead of him (the Nov 24 audit: one that came during a brief was lost), and dropped if it's no longer so.
        void GuideRunContext(RunSession s, Vector3 me)
        {
            Guide("crack", "ctx.crack", CrackAhead(35f), () => CrackAhead(52f), reaction: true, retry: true);
            Guide("dome", "ctx.dome", !Said.Contains("m1.dome") && DomeAhead(50f), () => Session.ClockRunning && DomeAhead(75f), reaction: true, retry: true);
            Guide("mast", "ctx.mast", !Said.Contains("tx.first") && MastAhead(70f), () => Session.ClockRunning && !game.Inside && MastAhead(105f),
                  reaction: true, retry: true);
            Guide("overwriter", "ctx.overwriter", !Said.Contains("ow.first") && OverwriterNear(35f), () => Session.ClockRunning && OverwriterNear(52f),
                  reaction: true, retry: true);
            Guide("extract", "ctx.extract", UplinkAhead(40f), () => UplinkAhead(60f), reaction: true, retry: true);
        }

        void GuideLandmark(Vector3 me)
        {
            var slug = game.Real.Manifest?.slug;
            var marks = game.Real.Landmarks;
            if (slug == null || marks == null || !GuideMarks.TryGetValue(slug, out var names)) return;
            foreach (var l in marks.Landmarks)
            {
                int n = System.Array.IndexOf(names, l.name);
                if (n < 0) continue;
                var at = l.position;
                Guide("lm:" + l.name, $"lm.{slug}.{n + 1}", Reaching(at, 70f), () => game.InRealCity && !game.Inside && Reaching(at, 105f));
            }
        }

        // Repo Man at the arcade's front: close, in front of it, and facing it.
        bool AtArcade(StreakfallMachine arcade, float reach)
        {
            var me = game.Player.transform.position;
            var off = me - arcade.Front;
            off.y = 0f;
            if (off.magnitude > reach || Vector3.Dot(off, arcade.Facing) < 0.3f) return false;
            var look = game.Player.transform.forward;
            look.y = 0f;
            return off.sqrMagnitude < 0.04f || Vector3.Dot(look.normalized, -off.normalized) > 0.5f;
        }

        /// <summary>How close Repo Man has to walk up to the arcade's front (and face it) for its line.</summary>
        public const float ArcadeReach = 4f;

        // On the plaza, once ever each (they're saved): the arcade when he walks up to it (once he's moved off from where he
        // came in, and not while the tutorial is showing him the way, his box is busy or the film is on), and the
        // terminals once they're open.
        void GuidePlaza(Vector3 me)
        {
            if (!plazaSet) { plazaSet = true; plazaStart = me; }
            if (Flat(me - plazaStart) > 3f) plazaLeft = true;
            var seen = Store.Data.seen;
            var arcade = game.Arcade;
            if (arcade != null && !seen.Contains("ctx.arcade"))
                Guide("ctx.arcade", "ctx.arcade",
                      plazaLeft && TutorialStep.Length == 0 && !StreakfallMachine.IsOpen && !game.Comm.IsOpen && AtArcade(arcade, ArcadeReach),
                      () => !game.InRealCity && !StreakfallMachine.IsOpen && AtArcade(arcade, ArcadeReach + 1.5f), once: true);
            if (UpgradeShown && !seen.Contains("ctx.upgrade"))
                Guide("ctx.upgrade", "ctx.upgrade", Reaching(UpgradeSpot, 12f), () => !game.InRealCity && Reaching(UpgradeSpot, 18f), once: true);
            if (ArchiveShown && !seen.Contains("ctx.archive"))
                Guide("ctx.archive", "ctx.archive", Reaching(ArchiveSpot, 12f), () => !game.InRealCity && Reaching(ArchiveSpot, 18f), once: true);
        }
    }
}
