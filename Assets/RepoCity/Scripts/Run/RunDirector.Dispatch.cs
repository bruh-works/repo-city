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
        public bool UpgradeShown => upgradeTerminal != null && upgradeTerminal.activeSelf;

        GameObject upgradeTerminal, upgradeLabel, archiveTerminal, archiveLabel;

        /// <summary>The Archive terminal's reader is up.</summary>
        public bool ArchiveOpen { get; private set; }
        /// <summary>Where Repo Man stands to use the Archive terminal, by the Dispatch desk.</summary>
        public Vector3 ArchiveSpot { get; private set; }
        /// <summary>The Archive terminal is on the plaza (after mission 3).</summary>
        public bool ArchiveShown => archiveTerminal != null && archiveTerminal.activeSelf;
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

        IEnumerator DispatchMenu()
        {
            var cities = game.Real.Index?.cities;
            if (cities == null || cities.Length == 0) { hud.Toast("No real city is baked yet.", 3f); yield break; }
            DispatchOpen = true;
            if (terminalLabel != null) terminalLabel.SetActive(false); // its glowing sign would show through the menu
            var player = game.Player;
            player.Frozen = true;
            var next = MissionBook.Next(Store.Data);
            SideDef talkLead = null; // the lead picked this frame, for what he says about it
            Tab = next != null || !TabOpen(DispatchTab.Contracts) ? DispatchTab.Story : DispatchTab.Contracts;
            // Contracts: the cities with the most contracts first. Travel: every city, by name.
            int Contracts(RealCityEntry c) => ContractBook.For(c.slug)?.contracts.Length ?? 0;
            var byContracts = new List<RealCityEntry>(cities);
            byContracts.Sort((a, b) => Contracts(b).CompareTo(Contracts(a)));
            var byName = new List<RealCityEntry>(cities);
            byName.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int contractPick = 0, travelPick = 0, loadoutPick = 0, leadPick = 0;
            RealCityEntry chosen = null;
            Session.NextLoadout.Clear();
            MissionDef mission = null;
            bool travel = false;
            string refused = "";
            bool confirmOver = false, startOver = false;
            // The story's done: E on the Story tab asks first (it erases the save), and E again starts it over.
            bool AskOver()
            {
                if (confirmOver) return true;
                confirmOver = true;
                refused = "Start over? This erases the save: the story so far, score, upgrades, stash, the Archive and the Logbook's pages. " +
                          "This finish stays in the Logbook's Records. E again to start over, Esc to keep playing.";
                return false;
            }
            yield return null; // the E that opened it doesn't also deploy
            while (DispatchOpen)
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                int side = 0, step = 0;
                if (kb != null)
                {
                    if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) side--;
                    if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) side++;
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) step--;
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) step++;
                }
                if (pad != null)
                {
                    if (pad.leftShoulder.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame) side--;
                    if (pad.rightShoulder.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame) side++;
                    if (pad.dpad.up.wasPressedThisFrame) step--;
                    if (pad.dpad.down.wasPressedThisFrame) step++;
                }
                if (side != 0) { Tab = (DispatchTab)(((int)Tab + side + TabNames.Length) % TabNames.Length); refused = ""; confirmOver = false; }
                if (testTab.HasValue) { Tab = testTab.Value; testTab = null; }
                if (Tab == DispatchTab.Contracts) contractPick = Mathf.Clamp(contractPick + step, 0, byContracts.Count - 1);
                if (Tab == DispatchTab.Travel) travelPick = Mathf.Clamp(travelPick + step, 0, byName.Count - 1);

                var d = Store.Data;
                var sb = new StringBuilder();
                sb.Append(TabBar()).Append("\n\n");
                bool open = TabOpen(Tab);
                string action = "E deploy";
                if (!open)
                {
                    sb.Append($"{TabNames[(int)Tab][0]}{TabNames[(int)Tab].Substring(1).ToLowerInvariant()} open{(Tab == DispatchTab.Travel ? "s" : "")} after mission 1.\n");
                    sb.Append("Finish the Story tab's first mission to use it.");
                    action = "";
                }
                else if (Tab == DispatchTab.Story)
                {
                    sb.Append(StoryTab(next));
                    if (next == null) action = StoryDone ? "E  Start the story over" : "";
                }
                else if (Tab == DispatchTab.Contracts)
                {
                    sb.Append($"Next run: {Clock(RunSeconds())} with up to {ContractBook.RunContracts} contracts. Overwriters patrol; each repair is a Commit Fragment.\n");
                    sb.Append($"Banked: {Banked(d)}   Score {d.score:N0} ({Upgrades.Spendable(d):N0} to spend)   {d.extractions} extraction{(d.extractions == 1 ? "" : "s")}\n\n");
                    for (int i = 0; i < byContracts.Count; i++)
                    {
                        int n = Contracts(byContracts[i]);
                        sb.Append(i == contractPick ? ">  " : "    ");
                        sb.Append($"{byContracts[i].name}  ({n} contract{(n == 1 ? "" : "s")}, Noise {CityNoise.Of(d, byContracts[i].slug)})");
                        if (n == 0) sb.Append("   nothing to repair: the exit opens on arrival");
                        sb.Append('\n');
                    }
                    var pick = ContractBook.For(byContracts[contractPick].slug);
                    if (pick != null && pick.contracts.Length > 0)
                    {
                        sb.Append($"\n{byContracts[contractPick].name}: ");
                        for (int i = 0; i < pick.contracts.Length && i < 3; i++) sb.Append((i > 0 ? ", " : "") + pick.contracts[i].repo);
                        sb.Append(pick.contracts.Length > 3 ? ", ..." : "");
                    }
                }
                else if (Tab == DispatchTab.Leads)
                {
                    var leads = OpenLeads();
                    leadPick = Mathf.Clamp(leadPick + step, 0, Mathf.Max(0, leads.Count - 1));
                    if (leads.Count == 0) { sb.Append("No leads yet."); action = ""; }
                    else
                    {
                        action = "E travel there";
                        int from = Mathf.Clamp(leadPick - 4, 0, Mathf.Max(0, leads.Count - 9));
                        for (int i = from; i < leads.Count && i < from + 9; i++)
                        {
                            var s = leads[i];
                            bool done = WorldBook.SideDone(Store.Data, s.id);
                            sb.Append(i == leadPick ? ">  " : "    ");
                            sb.Append(done ? $"<color=#6f8f7a>{s.title}  ({CityName(s.city)})   done</color>" : $"{s.title}  ({CityName(s.city)})");
                            if (Store.Data.tracked == s.id && !done) sb.Append("   <color=#ffd27a>following</color>");
                            sb.Append('\n');
                        }
                        var pickLead = leads[leadPick];
                        talkLead = pickLead;
                        sb.Append($"\n{LeadObjective(pickLead)}");
                    }
                }
                else
                {
                    action = "E travel";
                    sb.Append("Free roam: no clock, no Overwriters, nothing to lose. Fixes heal a tower but pay nothing.\n");
                    sb.Append("Any tower's map table brings you home.\n\n");
                    for (int i = 0; i < byName.Count; i++)
                    {
                        sb.Append(i == travelPick ? ">  " : "    ");
                        sb.Append($"{byName[i].name}  ({byName[i].repoIds.Length} repos, Noise {CityNoise.Of(d, byName[i].slug)})\n");
                    }
                }
                // The loadout, for a deploy: up to two stash items (they take memory, and a failed run loses them).
                var loadouts = Loadouts();
                if (testLoadout.HasValue)
                {
                    int at = loadouts.IndexOf(testLoadout.Value);
                    loadoutPick = at >= 0 ? at : 0;
                    testLoadout = null;
                }
                bool cycle = (kb != null && kb.lKey.wasPressedThisFrame) || (pad != null && pad.buttonNorth.wasPressedThisFrame);
                if (cycle) loadoutPick = (loadoutPick + 1) % loadouts.Count;
                loadoutPick = Mathf.Clamp(loadoutPick, 0, loadouts.Count - 1);
                bool deployTab = open && (Tab == DispatchTab.Contracts || (Tab == DispatchTab.Story && next != null));
                if (deployTab)
                {
                    var stash = Store.Data.banked;
                    sb.Append($"\n\n<color=#9fd9ae>Loadout: {LoadoutText(loadouts[loadoutPick])}</color>   " +
                              $"(stash: {stash[(int)ItemKind.PatchModule]} {Items.Plural(ItemKind.PatchModule, stash[(int)ItemKind.PatchModule])}, " +
                              $"{stash[(int)ItemKind.DependencyKey]} {Items.Plural(ItemKind.DependencyKey, stash[(int)ItemKind.DependencyKey])})" +
                              (loadouts.Count > 1 ? "   L change" : ""));
                }
                if (refused.Length > 0) sb.Append($"\n<color=#ffb36b>{refused}</color>");
                TalkOnTab(next, Tab == DispatchTab.Leads ? talkLead : null);
                talkLead = null;
                string list = Tab == DispatchTab.Story || !open ? "" : "W/S choose   ";
                if (Tab == DispatchTab.Leads && open && OpenLeads().Count == 0) list = "";
                sb.Append($"\n\n{list}{(action.Length > 0 ? action + "   " : "")}A/D tabs   Esc cancel");
                hud.SetScreen(sb.ToString());

                // Test hooks: a contract city (as the old single list did), the story mission, or a free-roam city.
                if (dispatchChoice != null)
                {
                    chosen = byContracts.Find(c => c.slug == dispatchChoice);
                    dispatchChoice = null;
                    break;
                }
                if (testStory)
                {
                    testStory = false;
                    if (next != null) { mission = next; chosen = System.Array.Find(cities, c => c.slug == next.city); break; }
                    if (Tab == DispatchTab.Story && StoryDone && AskOver()) { startOver = true; break; }
                }
                if (testLead != null)
                {
                    var lead = WorldBook.Side(testLead);
                    testLead = null;
                    if (lead != null && WorldBook.LeadOpen(Store.Data, lead))
                    {
                        Store.Data.tracked = lead.id;
                        Store.Save();
                        chosen = byName.Find(c => c.slug == lead.city);
                        travel = chosen != null;
                        break;
                    }
                }
                if (testTravel != null)
                {
                    chosen = byName.Find(c => c.slug == testTravel);
                    travel = chosen != null;
                    testTravel = null;
                    break;
                }
                // Space and Enter go through his lines while he's talking (the comm box takes them); E always deploys.
                bool confirm = Confirmed();
                if (confirm && action.Length > 0)
                {
                    if (Tab == DispatchTab.Story && next != null)
                    {
                        mission = next;
                        chosen = System.Array.Find(cities, c => c.slug == next.city);
                        if (chosen == null) refused = $"{next.city} isn't baked in this build.";
                        else break;
                    }
                    else if (Tab == DispatchTab.Story && StoryDone)
                    {
                        if (AskOver()) { startOver = true; break; }
                    }
                    else if (Tab == DispatchTab.Contracts) { chosen = byContracts[contractPick]; break; }
                    else if (Tab == DispatchTab.Travel) { chosen = byName[travelPick]; travel = true; break; }
                    else if (Tab == DispatchTab.Leads)
                    {
                        var leads = OpenLeads();
                        if (leads.Count > 0)
                        {
                            var lead = leads[Mathf.Clamp(leadPick, 0, leads.Count - 1)];
                            Store.Data.tracked = lead.id;
                            Store.Save();
                            chosen = byName.Find(c => c.slug == lead.city);
                            travel = chosen != null;
                            if (travel) break;
                        }
                    }
                }
                if (testClose || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame)) break;
                yield return null;
            }
            testClose = false;
            QuietOnTab();
            hud.SetScreen("");
            DispatchOpen = false;
            if (terminalLabel != null) terminalLabel.SetActive(true);
            if (startOver) { game.StartOver(); yield break; } // a new game: the save erased, the Records kept
            yield return null; // the key that closed it doesn't also do something else
            if (chosen == null) { player.Frozen = false; yield break; }
            if (travel) { game.StartCoroutine(game.Travel(chosen)); yield break; }
            var chosenLoadout = Loadouts()[Mathf.Clamp(loadoutPick, 0, Loadouts().Count - 1)];
            for (int i = 0; i < chosenLoadout.patches; i++) Session.NextLoadout.Add(ItemKind.PatchModule);
            for (int i = 0; i < chosenLoadout.keys; i++) Session.NextLoadout.Add(ItemKind.DependencyKey);
            game.StartCoroutine(game.Deploy(chosen, mission));
        }

        // A contract run's clock (the drill's 6:00 until the first extraction; story missions set their own).
        float RunSeconds() => Store.Data.extractions == 0 ? RunSession.DrillSeconds : RunSession.RunSeconds;

        // ---------- the Upgrade terminal ----------

        // A console on the plaza like Dispatch's, facing where a new game starts, in its own colors, hidden until opened.
        GameObject SpawnTerminal(string name, string sign, Vector3 offset, Color body, Color edge, Color screen, Color ink,
                                 out GameObject label, out Vector3 spot)
        {
            var spawn = game.PlazaSpawn;
            var at = new Vector3(spawn.x + offset.x, 0f, spawn.z + offset.z);
            var toSpawn = spawn - at;
            toSpawn.y = 0f;
            var kit = new MeshKit();
            kit.Box(new Vector3(0f, 0.5f, 0f), new Vector3(1.8f, 1.0f, 0.7f), body);
            kit.Box(new Vector3(0f, 1.02f, 0f), new Vector3(1.9f, 0.05f, 0.8f), edge);
            kit.Box(new Vector3(0f, 1.75f, -0.12f), new Vector3(1.7f, 1.05f, 0.08f), Quaternion.Euler(-12f, 0f, 0f), body);
            kit.Box(new Vector3(0f, 1.75f, -0.07f), new Vector3(1.5f, 0.85f, 0.04f), Quaternion.Euler(-12f, 0f, 0f), screen);
            kit.Box(new Vector3(-0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            kit.Box(new Vector3(0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            var terminal = kit.Spawn(name, null, game.glowMaterial);
            terminal.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-toSpawn.normalized));
            terminal.AddComponent<BoxCollider>(); // solid: Repo Man stands at it, not in it
            var text = InteriorBuilder.Label(terminal.transform, sign, new Vector3(0f, 2.75f, 0f), Quaternion.identity, 0.42f, ink, TextAnchor.MiddleCenter);
            text.gameObject.AddComponent<FaceCamera>();
            label = text.gameObject;
            spot = at + toSpawn.normalized * 1.4f;
            terminal.SetActive(false);
            return terminal;
        }

        // Across the plaza from Dispatch: amber, "UPGRADES". Shown once mission 2 opens it.
        void BuildUpgradeTerminal()
        {
            upgradeTerminal = SpawnTerminal("Upgrade terminal", "UPGRADES", new Vector3(5.5f, 0f, 6f), new Color(0.16f, 0.1f, 0.02f),
                                            new Color(1.4f, 0.85f, 0.2f), new Color(1.6f, 1.05f, 0.3f), new Color(1f, 0.86f, 0.5f),
                                            out upgradeLabel, out var spot);
            UpgradeSpot = spot;
        }

        // By the Dispatch desk (the story's word for it): blue, "ARCHIVE". Shown once mission 3 opens it.
        void BuildArchiveTerminal()
        {
            archiveTerminal = SpawnTerminal("Archive terminal", "ARCHIVE", new Vector3(-9.5f, 0f, 2.5f), new Color(0.02f, 0.07f, 0.16f),
                                            new Color(0.3f, 0.8f, 1.6f), new Color(0.45f, 1.1f, 1.8f), new Color(0.6f, 0.85f, 1f),
                                            out archiveLabel, out var spot);
            ArchiveSpot = spot;
        }

        /// <summary>Shows the terminals the save has opened (Upgrade after mission 2, Archive after mission 3).</summary>
        public void RefreshTerminals()
        {
            if (upgradeTerminal != null) upgradeTerminal.SetActive(MissionBook.Unlocked(Store.Data, "upgrade"));
            if (archiveTerminal != null) archiveTerminal.SetActive(MissionBook.Unlocked(Store.Data, "archive"));
        }

        // ---------- the Archive terminal ----------

        /// <summary>The Archive terminal's prompt: in Repo City, between runs, standing at it.</summary>
        public Interaction ArchiveInteraction(Vector3 position)
        {
            if (!ArchiveShown || game.InRealCity || game.Inside || Session.InRun || MenuOpen) return null;
            var d = position - ArchiveSpot;
            d.y = 0f;
            if (d.sqrMagnitude > 2.2f * 2.2f) return null;
            int unread = ArchiveBook.Unread(Store.Data);
            return new Interaction { prompt = unread > 0 ? $"E  Archive: {unread} new" : "E  Archive", run = () => StartCoroutine(ArchiveMenu()) };
        }

        IEnumerator ArchiveMenu()
        {
            ArchiveOpen = true;
            if (archiveLabel != null) archiveLabel.SetActive(false);
            var player = game.Player;
            player.Frozen = true;
            var d = Store.Data;
            // Open on the first section with something unread, else the report.
            ArchiveSection = ArchiveBook.Report;
            for (int i = ArchiveBook.Shards; i >= 0; i--) if (ArchiveBook.Unread(d, i) > 0) ArchiveSection = i;
            int selected = 0;
            string aside = null; // an entry Contribution Man has something to say about, while it's open
            (string id, string text) talk = default; // what he says about the open entry this frame
            string archiveTalk = null; // the comm box's context for it
            yield return null; // the E that opened it doesn't also close it
            while (ArchiveOpen)
            {
                var kb = Keyboard.current;
                var pad = Gamepad.current;
                int side = 0, step = 0;
                if (kb != null)
                {
                    if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame) side--;
                    if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame) side++;
                    if (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame) step--;
                    if (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame) step++;
                }
                if (pad != null)
                {
                    if (pad.leftShoulder.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame) side--;
                    if (pad.rightShoulder.wasPressedThisFrame || pad.dpad.right.wasPressedThisFrame) side++;
                    if (pad.dpad.up.wasPressedThisFrame) step--;
                    if (pad.dpad.down.wasPressedThisFrame) step++;
                }
                int sections = ArchiveBook.SectionKeys.Length;
                if (side != 0) { ArchiveSection = (ArchiveSection + side + sections) % sections; selected = 0; }
                if (testArchiveSection.HasValue) { ArchiveSection = Mathf.Clamp(testArchiveSection.Value, 0, sections - 1); selected = 0; testArchiveSection = null; }

                var sb = new StringBuilder($"{StoryLines.Get("archive.title")}   <color=#8fb0c8>{StoryLines.Get("archive.sub")}</color>\n");
                for (int i = 0; i < sections; i++)
                {
                    int unread = i < ArchiveBook.Ledger ? ArchiveBook.Unread(d, i) : 0;
                    string tab = StoryLines.Get($"archive.sec.{ArchiveBook.SectionKeys[i]}") + (unread > 0 ? $" ({unread})" : "");
                    sb.Append(i == ArchiveSection ? $"<color=#e2f2ff>[ {tab} ]</color>   " : $"<color=#6f8fa8>{tab}</color>   ");
                }
                sb.Append("\n\n");
                if (ArchiveSection == ArchiveBook.Ledger)
                {
                    // The last runs, newest first.
                    var h = d.history;
                    if (h.Count == 0) sb.Append(StoryLines.Get("archive.empty.ledger")).Append('\n');
                    for (int i = h.Count - 1, shown = 0; i >= 0 && shown < 12; i--, shown++)
                    {
                        var r = h[i];
                        var m = MissionBook.Get(r.mission);
                        string what = !string.IsNullOrEmpty(r.message) ? r.message : m != null ? $"mission {m.number}, {m.title}" : "";
                        string city = string.IsNullOrEmpty(r.city) ? "(the page closed)" : r.city;
                        sb.Append($"#{r.runId}   {city}   {Ending(r.end)}   {Cut(what, 52)}{(r.score > 0 ? $"   +{r.score}" : "")}\n");
                    }
                }
                else
                {
                    var entries = ArchiveBook.In(d, ArchiveSection);
                    if (ArchiveSection == ArchiveBook.Report)
                        sb.Append($"<color=#8fb0c8>{StoryLines.Get("archive.report.count", ("n", entries.Count.ToString()))}   {StoryLines.Get("archive.report.note")}</color>\n");
                    if (entries.Count == 0) sb.Append(StoryLines.Get($"archive.empty.{ArchiveBook.SectionKeys[ArchiveSection]}")).Append('\n');
                    else
                    {
                        selected = Mathf.Clamp(selected + step, 0, entries.Count - 1);
                        // A window of the list around the selection, so a long one fits.
                        int from = Mathf.Clamp(selected - 3, 0, Mathf.Max(0, entries.Count - 7));
                        for (int i = from; i < entries.Count && i < from + 7; i++)
                        {
                            var e = entries[i];
                            sb.Append(i == selected ? ">  " : "    ");
                            if (!e.read) sb.Append($"<color=#ffd27a>{StoryLines.Get("archive.new")}</color>  ");
                            if (ArchiveSection == ArchiveBook.Relay) sb.Append($"<color=#8fb0c8>{StoryLines.Get(ArchiveBook.Tag(d, e.id))}</color>  ");
                            sb.Append(ArchiveBook.Title(e.id)).Append('\n');
                        }
                        var open = entries[selected];
                        bool firstRead = !open.read;
                        if (firstRead) { open.read = true; Store.Save(); }
                        // One of his own memories: he tells it, in his comm box below the panel.
                        bool his = open.id.StartsWith("mem.");
                        if (his) talk = (open.id, StoryLines.Get(open.id));
                        else sb.Append($"\n<color=#cfe6ff>\"{StoryLines.Get(open.id)}\"</color>\n");
                        foreach (var extra in new[] { ".src", ".margin", ".sig" })
                            if (StoryLines.Has(open.id + extra)) sb.Append($"<color=#8fb0c8>{StoryLines.Get(open.id + extra)}</color>\n");
                        // A topic's verdict, once all three of its packets are in.
                        if (open.id.Length == 5 && open.id[0] == 'r' && WorldBook.Rumor(open.id.Substring(0, 2)) is RumorDef topic && WorldBook.Caught(d, topic.topic) >= 3)
                            sb.Append($"<color=#ffd27a>{StoryLines.Get(topic.topic + ".verdict")}</color>\n");
                        // Contribution Man knows page 11's subject: he says so the first time it's read.
                        if (firstRead && StoryLines.Has(open.id + ".cm")) aside = open.id;
                        if (aside == open.id) talk = (open.id + ".cm", StoryLines.Get(open.id + ".cm"));
                    }
                }
                sb.Append($"\n{(ArchiveSection == ArchiveBook.Ledger ? "" : "W/S choose   ")}A/D sections   Esc close");
                hud.SetScreen(sb.ToString());
                // What he says about the open entry, if anything: a new entry starts him over, another stops him.
                string context = talk.id != null ? $"archive.{talk.id}" : null;
                if (context != archiveTalk)
                {
                    if (archiveTalk != null && game.Comm != null) game.Comm.End(archiveTalk);
                    archiveTalk = context;
                    if (context != null && game.Comm != null)
                    {
                        game.Comm.SayOver(context, talk);
                        Said.Add(talk.id);
                        LastLine = talk.id;
                    }
                }
                talk = default;
                if (testArchiveClose || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)) ||
                    (pad != null && pad.buttonEast.wasPressedThisFrame)) break;
                yield return null;
            }
            testArchiveClose = false;
            if (archiveTalk != null && game.Comm != null) game.Comm.End(archiveTalk);
            archiveTalk = null;
            hud.SetScreen("");
            ArchiveOpen = false;
            if (archiveLabel != null) archiveLabel.SetActive(true);
            yield return null;
            player.Frozen = false;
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
            var d = position - UpgradeSpot;
            d.y = 0f;
            if (d.sqrMagnitude > 2.2f * 2.2f) return null;
            return new Interaction { prompt = $"E  Upgrade terminal: {Upgrades.Spendable(Store.Data):N0} score to spend", run = () => StartCoroutine(UpgradeMenu()) };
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
