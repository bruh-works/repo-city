using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>The Dispatch menu's tabs (the gameplay plan, section 2).</summary>
    public enum DispatchTab { Story, Contracts, Travel, Leads }

    // The hub's terminals: Dispatch (three tabs: the next story mission with its briefing, the repeatable contract runs,
    // and free-roam travel) and the Upgrade terminal (banked score for upgrades, once mission 2 opens it).
    public partial class RunDirector
    {
        static readonly string[] TabNames = { "STORY", "CONTRACTS", "TRAVEL", "LEADS" };

        /// <summary>The Dispatch tab showing (or last shown).</summary>
        public DispatchTab Tab { get; private set; }
        /// <summary>The Upgrade terminal's menu is up.</summary>
        public bool UpgradeOpen { get; private set; }
        /// <summary>Where Repo Man stands to use the Upgrade terminal, on the plaza.</summary>
        public Vector3 UpgradeSpot { get; private set; }
        /// <summary>The Upgrade terminal is on the plaza (after mission 2).</summary>
        public bool UpgradeShown => UpgradeKiosk != null && UpgradeKiosk.Open;

        GameObject upgradeLabel, archiveLabel; // (no floating signs on the kiosks: these stay null)

        /// <summary>The Archive terminal's reader is up.</summary>
        public bool ArchiveOpen { get; private set; }
        /// <summary>Where Repo Man stands to use the Archive terminal, by the Dispatch desk.</summary>
        public Vector3 ArchiveSpot { get; private set; }
        /// <summary>The Archive terminal is on the plaza (after mission 3).</summary>
        public bool ArchiveShown => ArchiveKiosk != null && ArchiveKiosk.Open;
        /// <summary>The Archive's section showing (ArchiveBook.Relay, Report, Ghosts, Shards, Ledger).</summary>
        public int ArchiveSection { get; private set; }
        int? testArchiveSection;
        bool testArchiveClose;

        /// <summary>For tests: show this section of the open Archive (4: the run history), or close it.</summary>
        public void ArchiveShow(int section) => testArchiveSection = section;
        public void ArchiveClose() => testArchiveClose = true;
        DispatchTab? testTab;
        bool testStory;
        string testTravel, upgradeChoice;
        bool upgradeClose, testClose;

        /// <summary>For tests: show this tab in the open Dispatch menu.</summary>
        public void DispatchShow(DispatchTab tab) => testTab = tab;
        /// <summary>For tests: deploy the Story tab's mission, as if chosen and confirmed.</summary>
        public void DispatchStory() => testStory = true;
        /// <summary>For tests: travel to this city in free roam from the Travel tab.</summary>
        public void DispatchTravel(string slug) => testTravel = slug;
        /// <summary>For tests: close the open Dispatch menu, as Esc does.</summary>
        public void DispatchClose() => testClose = true;
        /// <summary>For tests: pick the open Dispatch menu's loadout.</summary>
        public void DispatchLoadout(int patches, int keys) => testLoadout = (patches, keys);
        (int, int)? testLoadout;

        // The loadouts the stash allows (up to two items: Patch Modules and Dependency Keys), for L to cycle through.
        List<(int patches, int keys)> Loadouts()
        {
            var d = Store.Data;
            int p = d.banked[(int)ItemKind.PatchModule], k = d.banked[(int)ItemKind.DependencyKey];
            var list = new List<(int, int)>();
            for (int a = 0; a <= 2; a++)
                for (int b = 0; a + b <= 2; b++)
                    if (a <= p && b <= k) list.Add((a, b));
            return list;
        }

        static string LoadoutText((int patches, int keys) l)
        {
            var parts = new List<string>();
            if (l.patches > 0) parts.Add($"{l.patches} {Items.Plural(ItemKind.PatchModule, l.patches)}");
            if (l.keys > 0) parts.Add($"{l.keys} {Items.Plural(ItemKind.DependencyKey, l.keys)}");
            return parts.Count == 0 ? "nothing" : string.Join(" and ", parts);
        }
        /// <summary>For tests: buy this upgrade in the open Upgrade menu (or close it with null).</summary>
        public void UpgradeChoose(string id) { if (id == null) upgradeClose = true; else upgradeChoice = id; }

        bool TabOpen(DispatchTab tab) => tab == DispatchTab.Story ||
                                         MissionBook.Unlocked(Store.Data, tab == DispatchTab.Contracts ? "contracts" : tab == DispatchTab.Travel ? "travel" : "leads");

        /// <summary>For tests: follow this lead from the open Dispatch menu (travel to its city and track it).</summary>
        public void DispatchLead(string id) => testLead = id;
        string testLead;

        // The Leads tab's list: every side mission whose lead is open, by city, the unfinished ones first.
        List<SideDef> OpenLeads()
        {
            var d = Store.Data;
            var list = new List<SideDef>();
            foreach (var s in WorldBook.Sides) if (WorldBook.LeadOpen(d, s)) list.Add(s);
            list.Sort((a, b) => WorldBook.SideDone(d, a.id).CompareTo(WorldBook.SideDone(d, b.id)));
            return list;
        }

        /// <summary>What a lead asks for now, for the Leads tab and the free-roam panel.</summary>
        public string LeadObjective(SideDef s)
        {
            var d = Store.Data;
            if (WorldBook.SideDone(d, s.id)) return "done";
            if (s.kind == "rumor")
            {
                foreach (var r in WorldBook.Rumors)
                    if (r.side == s.id) return StoryLines.Get("side.rumor.obj", ("topic", r.title), ("n", WorldBook.Caught(d, r.topic).ToString()));
                return "";
            }
            if (s.kind == "mast")
            {
                foreach (var m in WorldBook.Masts) if (m.side == s.id) return StoryLines.Get("side.tx.obj", ("landmark", m.landmark));
                return "";
            }
            var g = WorldBook.GhostIn(s.city);
            return g != null ? StoryLines.Get("ghost.obj.find", ("ghost", g.name), ("start", g.start)) : "";
        }

        /// <summary>The repo a mission's briefing names: the first of its city's contracts whose repo still has a bug open.</summary>
        public string MissionRepo(MissionDef m)
        {
            var book = m != null ? ContractBook.For(m.city) : null;
            if (book == null || book.contracts.Length == 0) return "a repo";
            foreach (var def in book.contracts)
            {
                int ri = RepoIndex(def.repo);
                if (ri >= 0 && game.city.Bugs.Remaining(ri) > 0) return def.repo;
            }
            return book.contracts[0].repo;
        }

        // How the last try at a mission ended, if it failed ("" if it was never tried, or it was finished).
        string LastTry(MissionDef m)
        {
            var history = Store.Data.history;
            for (int i = history.Count - 1; i >= 0; i--)
            {
                if (history[i].mission != m.id) continue;
                return history[i].end switch
                {
                    nameof(RunEnd.Extracted) => "",
                    nameof(RunEnd.OutOfTime) => "the window closed (out of time)",
                    nameof(RunEnd.IntegrityLost) => "you were decompiled",
                    _ => "you left without a push",
                };
            }
            return "";
        }

        // What a mission adds: "no Overwriters", "Overwriters on patrol" ... for the Story tab.
        static string Pressures(MissionDef m)
        {
            var parts = new List<string>();
            if (m.contracts > 0) parts.Add($"{m.contracts} crack{(m.contracts == 1 ? "" : "s")} to fix");
            if (m.pages > 0) parts.Add($"{m.pages} report pages to recover");
            if (!string.IsNullOrEmpty(m.transmitter)) parts.Add("a Grounded mast to silence");
            if (!string.IsNullOrEmpty(m.shard)) parts.Add("a Core Shard to carry home");
            parts.Add(!m.overwriters ? "no Overwriters" : m.quiet ? "Overwriters once you take it" : m.patrols > 0 ? $"{m.patrols} Overwriters on patrol"
                    : "Overwriters, more as the stages pass");
            if (m.HasPuzzle) parts.Add(m.puzzle == "pipes" ? "a link console at the crack" : "a merge console at the crack");
            if (m.exits == "key") parts.Add("a key uplink");
            if (m.ExitsWithConditions) parts.Add("uplinks with conditions");
            if (m.rolling) parts.Add("rumor storms");
            if (m.weight) parts.Add("weight counts");
            if (m.signal) parts.Add("losing signal");
            return string.Join("   ", parts);
        }

        string TabBar()
        {
            var sb = new StringBuilder("DISPATCH        ");
            for (int i = 0; i < TabNames.Length; i++)
            {
                var t = (DispatchTab)i;
                if (t == Tab) sb.Append($"<color=#e2ffe8>[ {TabNames[i]} ]</color>");
                else if (TabOpen(t)) sb.Append($"<color=#6f9e7b>  {TabNames[i]}  </color>");
                else sb.Append($"<color=#3e5947>  {TabNames[i]} (locked)  </color>");
                sb.Append("    ");
            }
            return sb.ToString().TrimEnd();
        }

        string StoryTab(MissionDef next)
        {
            var sb = new StringBuilder();
            if (next == null)
            {
                string ending = Store.Data.ending;
                if (ending == "published" || ending == "kept")
                {
                    // After mission 8: the story's told; the city still needs patching.
                    sb.Append(ending == "published" ? "The story's done. Page 14 is in Main.\n\n" : "The story's done. Page 14 is in your Archive, and the rumor keeps its deadline.\n\n");
                    sb.Append("Contracts, Travel and Leads are open.\n\n");
                    sb.Append("<color=#9fd9ae>Or play the story again from mission 1, as a new game: it erases this save. This finish stays in the Logbook's Records.</color>");
                    return sb.ToString();
                }
                sb.Append("Every story mission so far is done. More come with the next update.\n\n");
                sb.Append("Contracts and Travel are open.");
                return sb.ToString();
            }
            string repo = MissionRepo(next);
            string city = CityName(next.city);
            sb.Append($"MISSION {next.number}: {next.title.ToUpperInvariant()}\n");
            sb.Append($"<color=#9fd9ae>{city}   {Clock(next.length)} on the clock   {Pressures(next)}</color>\n");
            if (!string.IsNullOrEmpty(next.news) && StoryLines.Has(next.news)) sb.Append($"<color=#ffd27a>{StoryLines.Get(next.news)}</color>\n");
            string last = LastTry(next);
            if (last.Length > 0) sb.Append($"<color=#ffb36b>Last try: {last}. The mission's still open: go again.</color>\n");
            if (next.objectives != null && next.objectives.Length > 0)
            {
                var objectives = new List<string>();
                foreach (var id in next.objectives) objectives.Add(StoryLines.Get(id, ("repo", repo), ("n", "0")));
                sb.Append($"\n<color=#9fd9ae>Objectives: {string.Join("   ", objectives)}</color>");
            }
            return sb.ToString();
        }

        /// <summary>Mission 8's choice is made: the story's done (the Story tab can start it over).</summary>
        public bool StoryDone => Store.Data.ending == "published" || Store.Data.ending == "kept";

        /// <summary>The comm box's context for what he's saying on Dispatch's tabs ("dispatch.story.m2", "dispatch.lead.s3"; null when he's quiet).</summary>
        public string DispatchTalk { get; private set; }

        // What Contribution Man says on the tab showing: the Story tab's brief (or, after the ending, that Dispatch is still
        // open), the lead picked on the Leads tab. In his comm box below the menu; a new tab or lead starts him over, and
        // closing Dispatch stops him.
        void TalkOnTab(MissionDef next, SideDef lead)
        {
            string context = null;
            var lines = new List<(string, string)>();
            if (Tab == DispatchTab.Story && (Store.Data.ending == "published" || Store.Data.ending == "kept"))
            {
                context = "dispatch.story.after";
                His(lines, "end.after");
            }
            else if (Tab == DispatchTab.Leads && lead != null)
            {
                context = $"dispatch.lead.{lead.id}";
                His(lines, lead.id + ".lead");
            }
            if (context == DispatchTalk) return;
            if (context != null && CounterKiosk != null && CounterKiosk.Keeper != null && CounterKiosk.Keeper.Speaking) return; // (after the keeper)
            QuietOnTab();
            DispatchTalk = context;
            if (context != null && lines.Count > 0 && game.Comm != null)
            {
                game.Comm.SayOver(context, lines.ToArray());
                foreach (var (id, _) in lines) { Said.Add(id); LastLine = id; }
            }
        }

        void QuietOnTab()
        {
            if (DispatchTalk != null && game.Comm != null) game.Comm.End(DispatchTalk);
            DispatchTalk = null;
        }

        string CityName(string slug)
        {
            var cities = game.Real.Index?.cities;
            if (cities != null) foreach (var c in cities) if (c.slug == slug) return c.name;
            return slug;
        }

        // A contract run's clock (the drill's 6:00 until the first extraction; story missions set their own).
        float RunSeconds() => Store.Data.extractions == 0 ? RunSession.DrillSeconds : RunSession.RunSeconds;

        // ---------- the Upgrade terminal ----------

        /// <summary>Opens the kiosks the save has opened (the Upgrade kiosk after mission 2, the Archive after mission 3).</summary>
        public void RefreshTerminals() => RefreshKiosks();

        // ---------- the Archive terminal ----------

        /// <summary>The Archive terminal's prompt: in Repo City, between runs, standing at it.</summary>
        public Interaction ArchiveInteraction(Vector3 position)
        {
            if (!ArchiveShown || game.InRealCity || game.Inside || Session.InRun || MenuOpen) return null;
            if (!ArchiveKiosk.AtCounter(position)) return null;
            int unread = ArchiveBook.Unread(Store.Data);
            return new Interaction { prompt = unread > 0 ? $"E  Archive: {unread} new" : "E  Archive", run = () => StartCoroutine(ArchiveCounter()) };
        }

        static string Ending(string end) => end switch
        {
            nameof(RunEnd.Extracted) => "extracted",
            nameof(RunEnd.OutOfTime) => "out of time",
            nameof(RunEnd.IntegrityLost) => "decompiled",
            nameof(RunEnd.Abandoned) => "abandoned",
            _ => end ?? "",
        };

        /// <summary>The Upgrade terminal's prompt: in Repo City, between runs, standing at it.</summary>
        public Interaction UpgradeInteraction(Vector3 position)
        {
            if (!UpgradeShown || game.InRealCity || game.Inside || Session.InRun || MenuOpen) return null;
            if (!UpgradeKiosk.AtCounter(position)) return null;
            return new Interaction { prompt = $"E  Upgrades: {Upgrades.Spendable(Store.Data):N0} score to spend", run = () => StartCoroutine(UpgradeMenu()) };
        }

        IEnumerator UpgradeMenu()
        {
            UpgradeOpen = true;
            if (upgradeLabel != null) upgradeLabel.SetActive(false);
            var player = game.Player;
            player.Frozen = true;
            int selected = 0;
            string status = "";
            yield return null; // the E that opened it doesn't also buy
            while (UpgradeOpen)
            {
                var d = Store.Data;
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                if (kb != null)
                {
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) selected = Mathf.Min(Upgrades.All.Length - 1, selected + 1);
                }
                if (pad != null)
                {
                    if (pad.dpad.up.wasPressedThisFrame) selected = Mathf.Max(0, selected - 1);
                    if (pad.dpad.down.wasPressedThisFrame) selected = Mathf.Min(Upgrades.All.Length - 1, selected + 1);
                }
                bool buy = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                           (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
                if (upgradeChoice != null)
                {
                    int at = System.Array.FindIndex(Upgrades.All, u => u.id == upgradeChoice);
                    upgradeChoice = null;
                    if (at >= 0) { selected = at; buy = true; }
                }
                if (buy)
                {
                    var def = Upgrades.All[selected];
                    int price = Upgrades.NextPrice(d, def);
                    if (Upgrades.Buy(d, def))
                    {
                        Store.Save();
                        GameSounds.Play("buy");
                        status = $"Bought {def.name}{(def.Tiers > 1 ? $" (tier {Upgrades.Tier(d, def.id)})" : "")}. It's yours from the next mission on.";
                    }
                    else status = price == 0 ? $"{def.name}: every tier is bought." : $"{def.name} costs {price:N0}; you have {Upgrades.Spendable(d):N0} to spend.";
                }

                var sb = new StringBuilder();
                sb.Append("UPGRADE TERMINAL\n");
                sb.Append($"Score {d.score:N0}   {Upgrades.Spendable(d):N0} to spend   (spending never lowers your score)\n\n");
                for (int i = 0; i < Upgrades.All.Length; i++)
                {
                    sb.Append(i == selected ? ">  " : "    ");
                    sb.Append(Upgrades.Line(d, Upgrades.All[i])).Append('\n');
                }
                sb.Append($"\n<color=#9fd9ae>{Upgrades.All[selected].what}</color>\n");
                if (status.Length > 0) sb.Append($"\n<color=#ffd27a>{status}</color>\n");
                sb.Append("\nW/S choose   E buy   Esc close");
                hud.SetScreen(sb.ToString());
                if (upgradeClose || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame)) break;
                yield return null;
            }
            upgradeClose = false;
            hud.SetScreen("");
            UpgradeOpen = false;
            if (upgradeLabel != null) upgradeLabel.SetActive(true);
            yield return null;
            player.Frozen = false;
        }
    }
}
