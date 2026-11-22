using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    /// <summary>The Dispatch menu's tabs (the gameplay plan, section 2).</summary>
    public enum DispatchTab { Story, Contracts, Travel }

    // The hub's terminals: Dispatch (three tabs: the next story mission with its briefing, the repeatable contract runs,
    // and free-roam travel) and the Upgrade terminal (banked score for upgrades, once mission 2 opens it).
    public partial class RunDirector
    {
        static readonly string[] TabNames = { "STORY", "CONTRACTS", "TRAVEL" };

        /// <summary>The Dispatch tab showing (or last shown).</summary>
        public DispatchTab Tab { get; private set; }
        /// <summary>The Upgrade terminal's menu is up.</summary>
        public bool UpgradeOpen { get; private set; }
        /// <summary>Where Repo Man stands to use the Upgrade terminal, on the plaza.</summary>
        public Vector3 UpgradeSpot { get; private set; }
        /// <summary>The Upgrade terminal is on the plaza (after mission 2).</summary>
        public bool UpgradeShown => upgradeTerminal != null && upgradeTerminal.activeSelf;

        GameObject upgradeTerminal, upgradeLabel;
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
        /// <summary>For tests: buy this upgrade in the open Upgrade menu (or close it with null).</summary>
        public void UpgradeChoose(string id) { if (id == null) upgradeClose = true; else upgradeChoice = id; }

        bool TabOpen(DispatchTab tab) => tab == DispatchTab.Story || MissionBook.Unlocked(Store.Data, tab == DispatchTab.Contracts ? "contracts" : "travel");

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
            parts.Add(!m.overwriters ? "no Overwriters" : m.patrols > 0 ? $"{m.patrols} Overwriters on patrol" : "Overwriters, more as the stages pass");
            if (m.HasPuzzle) parts.Add("a merge console at the crack");
            if (m.ExitsWithConditions) parts.Add("uplinks with conditions");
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
                sb.Append("Every story mission so far is done. More come with the next update.\n\n");
                sb.Append("Contracts and Travel are open.");
                return sb.ToString();
            }
            string repo = MissionRepo(next);
            string city = CityName(next.city);
            sb.Append($"MISSION {next.number}: {next.title.ToUpperInvariant()}\n");
            sb.Append($"<color=#9fd9ae>{city}   {Clock(next.length)} on the clock   {Pressures(next)}</color>\n");
            string last = LastTry(next);
            if (last.Length > 0) sb.Append($"<color=#ffb36b>Last try: {last}. The mission's still open: go again.</color>\n");
            sb.Append("\nContribution Man:\n");
            foreach (var id in next.brief) sb.Append($"  \"{StoryLines.Get(id, ("repo", repo), ("city", city))}\"\n");
            if (next.objectives != null && next.objectives.Length > 0)
            {
                var objectives = new List<string>();
                foreach (var id in next.objectives) objectives.Add(StoryLines.Get(id, ("repo", repo), ("n", "0")));
                sb.Append($"\n<color=#9fd9ae>Objectives: {string.Join("   ", objectives)}</color>");
            }
            return sb.ToString();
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
            Tab = next != null || !TabOpen(DispatchTab.Contracts) ? DispatchTab.Story : DispatchTab.Contracts;
            // Contracts: the cities with the most contracts first. Travel: every city, by name.
            int Contracts(RealCityEntry c) => ContractBook.For(c.slug)?.contracts.Length ?? 0;
            var byContracts = new List<RealCityEntry>(cities);
            byContracts.Sort((a, b) => Contracts(b).CompareTo(Contracts(a)));
            var byName = new List<RealCityEntry>(cities);
            byName.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            int contractPick = 0, travelPick = 0;
            RealCityEntry chosen = null;
            MissionDef mission = null;
            bool travel = false;
            string refused = "";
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
                if (side != 0) { Tab = (DispatchTab)(((int)Tab + side + TabNames.Length) % TabNames.Length); refused = ""; }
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
                    sb.Append($"{TabNames[(int)Tab][0]}{TabNames[(int)Tab].Substring(1).ToLowerInvariant()} open{(Tab == DispatchTab.Contracts ? "" : "s")} after mission 1.\n");
                    sb.Append("Finish the Story tab's first mission to use it.");
                    action = "";
                }
                else if (Tab == DispatchTab.Story)
                {
                    sb.Append(StoryTab(next));
                    if (next == null) action = "";
                }
                else if (Tab == DispatchTab.Contracts)
                {
                    sb.Append($"Next run: {Clock(RunSeconds())} with up to {ContractBook.RunContracts} contracts. Overwriters patrol; each repair is a Commit Fragment.\n");
                    sb.Append($"Banked: {Banked(d)}   Score {d.score:N0} ({Upgrades.Spendable(d):N0} to spend)   {d.extractions} extraction{(d.extractions == 1 ? "" : "s")}\n\n");
                    for (int i = 0; i < byContracts.Count; i++)
                    {
                        int n = Contracts(byContracts[i]);
                        sb.Append(i == contractPick ? ">  " : "    ");
                        sb.Append($"{byContracts[i].name}  ({n} contract{(n == 1 ? "" : "s")})");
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
                else
                {
                    action = "E travel";
                    sb.Append("Free roam: no clock, no Overwriters, nothing to lose. Fixes heal a tower but pay nothing.\n");
                    sb.Append("Any tower's map table brings you home.\n\n");
                    for (int i = 0; i < byName.Count; i++)
                    {
                        sb.Append(i == travelPick ? ">  " : "    ");
                        sb.Append($"{byName[i].name}  ({byName[i].repoIds.Length} repos)\n");
                    }
                }
                if (refused.Length > 0) sb.Append($"\n<color=#ffb36b>{refused}</color>");
                string list = Tab == DispatchTab.Story || !open ? "" : "W/S choose   ";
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
                }
                if (testTravel != null)
                {
                    chosen = byName.Find(c => c.slug == testTravel);
                    travel = chosen != null;
                    testTravel = null;
                    break;
                }
                bool confirm = (kb != null && (kb.eKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) ||
                               (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonWest.wasPressedThisFrame));
                if (confirm && action.Length > 0)
                {
                    if (Tab == DispatchTab.Story && next != null)
                    {
                        mission = next;
                        chosen = System.Array.Find(cities, c => c.slug == next.city);
                        if (chosen == null) refused = $"{next.city} isn't baked in this build.";
                        else break;
                    }
                    else if (Tab == DispatchTab.Contracts) { chosen = byContracts[contractPick]; break; }
                    else if (Tab == DispatchTab.Travel) { chosen = byName[travelPick]; travel = true; break; }
                }
                if (testClose || (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.qKey.wasPressedThisFrame)) || (pad != null && pad.buttonEast.wasPressedThisFrame)) break;
                yield return null;
            }
            testClose = false;
            hud.SetScreen("");
            DispatchOpen = false;
            if (terminalLabel != null) terminalLabel.SetActive(true);
            yield return null; // the key that closed it doesn't also do something else
            if (chosen == null) { player.Frozen = false; yield break; }
            if (travel) game.StartCoroutine(game.Travel(chosen));
            else game.StartCoroutine(game.Deploy(chosen, mission));
        }

        // A contract run's clock (the drill's 6:00 until the first extraction; story missions set their own).
        float RunSeconds() => Store.Data.extractions == 0 ? RunSession.DrillSeconds : RunSession.RunSeconds;

        // ---------- the Upgrade terminal ----------

        // A console on the plaza's other side, mirroring Dispatch: amber, "UPGRADES". Shown once mission 2 opens it.
        void BuildUpgradeTerminal()
        {
            var spawn = game.PlazaSpawn;
            var at = new Vector3(spawn.x + 5.5f, 0f, spawn.z + 6f);
            var toSpawn = spawn - at;
            toSpawn.y = 0f;
            var kit = new MeshKit();
            var body = new Color(0.16f, 0.1f, 0.02f);
            var edge = new Color(1.4f, 0.85f, 0.2f);
            var screen = new Color(1.6f, 1.05f, 0.3f);
            kit.Box(new Vector3(0f, 0.5f, 0f), new Vector3(1.8f, 1.0f, 0.7f), body);
            kit.Box(new Vector3(0f, 1.02f, 0f), new Vector3(1.9f, 0.05f, 0.8f), edge);
            kit.Box(new Vector3(0f, 1.75f, -0.12f), new Vector3(1.7f, 1.05f, 0.08f), Quaternion.Euler(-12f, 0f, 0f), body);
            kit.Box(new Vector3(0f, 1.75f, -0.07f), new Vector3(1.5f, 0.85f, 0.04f), Quaternion.Euler(-12f, 0f, 0f), screen);
            kit.Box(new Vector3(-0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            kit.Box(new Vector3(0.95f, 1.2f, 0f), new Vector3(0.06f, 2.4f, 0.06f), edge);
            upgradeTerminal = kit.Spawn("Upgrade terminal", null, game.glowMaterial);
            upgradeTerminal.transform.SetPositionAndRotation(at, Quaternion.LookRotation(-toSpawn.normalized));
            upgradeTerminal.AddComponent<BoxCollider>();
            var label = InteriorBuilder.Label(upgradeTerminal.transform, "UPGRADES", new Vector3(0f, 2.75f, 0f), Quaternion.identity, 0.42f,
                                              new Color(1f, 0.86f, 0.5f), TextAnchor.MiddleCenter);
            label.gameObject.AddComponent<FaceCamera>();
            upgradeLabel = label.gameObject;
            UpgradeSpot = at + toSpawn.normalized * 1.4f;
            upgradeTerminal.SetActive(false);
        }

        /// <summary>Shows the terminals the save has opened (the Upgrade terminal after mission 2).</summary>
        public void RefreshTerminals()
        {
            if (upgradeTerminal != null) upgradeTerminal.SetActive(MissionBook.Unlocked(Store.Data, "upgrade"));
        }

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
