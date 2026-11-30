using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity.Run
{
    // Dispatch at its kiosk's counter (the Nov 24 second batch, item 4), in place of its screen: five things on the
    // counter for its four tabs and the loadout. The mission dossier (the Story tab: the next mission's brief on its
    // sheet; E stamps it and you deploy, or after the ending starts the story over, asked twice); the contracts
    // clipboard (the cities and their contracts: W/S, E deploys); the travel globe (every city: E travels, free roam);
    // the leads board (the side missions' leads: E follows one; his word on it in his comm box, as before); and the stash
    // tray (what goes with a deploy, up to two things: W/S, E). Their sheets are Dispatch's green screens. Vela, the
    // dispatcher, says the rest. A tab the story hasn't opened yet keeps its thing, tagged "later".
    public partial class RunDirector
    {
        /// <summary>For tests: Dispatch's things on the counter, and the sheet up close.</summary>
        public IReadOnlyList<CounterItem> DispatchItems => dispatchItems;
        public KioskSheet DispatchSheet => dispatchSheet;
        /// <summary>For tests: what the sheet up close says now (its title, then its words; "" with nothing open).</summary>
        public string CounterText { get; private set; } = "";

        List<CounterItem> dispatchItems;
        KioskSheet dispatchSheet;
        const int TrayItem = 4; // the stash tray: the loadout, after the four tabs' things

        // The counter's things, left to right as he sees them: the four tabs in order, then the tray.
        void BuildDispatchCounter(Kiosk k)
        {
            dispatchItems = new List<CounterItem>();
            var mat = game.glowMaterial;
            var edge = k.Edge;
            var body = new Color(0.03f, 0.12f, 0.08f);
            float[] across = { -0.96f, -0.48f, 0f, 0.48f, 0.96f };
            string[] names = { "MISSION", "CONTRACTS", "TRAVEL", "LEADS", "STASH" };
            for (int i = 0; i < 5; i++)
            {
                var kit = new MeshKit();
                Vector3 size;
                switch (i)
                {
                    case 0: // the mission dossier: a folder with a stamp beside it
                        kit.Box(new Vector3(0f, 0.012f, 0f), new Vector3(0.26f, 0.024f, 0.34f), Quaternion.Euler(0f, -6f, 0f), new Color(0.75f, 0.62f, 0.3f));
                        kit.Box(new Vector3(0f, 0.026f, 0.02f), new Vector3(0.2f, 0.004f, 0.06f), Quaternion.Euler(0f, -6f, 0f), new Color(0.95f, 0.3f, 0.25f));
                        kit.Box(new Vector3(0.17f, 0.035f, -0.1f), new Vector3(0.05f, 0.07f, 0.05f), edge * 0.8f);
                        size = new Vector3(0.36f, 0.08f, 0.36f);
                        break;
                    case 1: // the contracts clipboard, a sheet clipped to it
                        kit.Box(new Vector3(0f, 0.008f, 0f), new Vector3(0.24f, 0.016f, 0.33f), Quaternion.Euler(0f, 8f, 0f), new Color(0.35f, 0.25f, 0.15f));
                        kit.Box(new Vector3(0f, 0.018f, 0.01f), new Vector3(0.2f, 0.004f, 0.27f), Quaternion.Euler(0f, 8f, 0f), new Color(0.9f, 0.92f, 0.9f));
                        kit.Box(new Vector3(0f, 0.026f, 0.15f), new Vector3(0.09f, 0.02f, 0.03f), Quaternion.Euler(0f, 8f, 0f), edge);
                        size = new Vector3(0.26f, 0.05f, 0.34f);
                        break;
                    case 2: // the travel globe on its stand
                        kit.Box(new Vector3(0f, 0.015f, 0f), new Vector3(0.14f, 0.03f, 0.14f), body * 2f);
                        kit.Box(new Vector3(0f, 0.08f, 0f), new Vector3(0.02f, 0.1f, 0.02f), edge * 0.5f);
                        for (int r = 0; r < 6; r++)
                            kit.Box(new Vector3(0f, 0.2f, 0f), new Vector3(0.2f - r * 0.006f, 0.2f - r * 0.006f, 0.2f - r * 0.006f),
                                    Quaternion.Euler(r * 15f, r * 30f, 0f), r % 2 == 0 ? new Color(0.2f, 0.7f, 1.2f) : edge * 0.9f);
                        size = new Vector3(0.24f, 0.32f, 0.24f);
                        break;
                    case 3: // the leads board, propped up, its notes pinned on it
                        kit.Box(new Vector3(0f, 0.15f, 0.04f), new Vector3(0.3f, 0.22f, 0.02f), Quaternion.Euler(-14f, 0f, 0f), new Color(0.4f, 0.3f, 0.2f));
                        for (int n = 0; n < 4; n++)
                            kit.Box(new Vector3(-0.08f + (n % 2) * 0.15f, 0.12f + (n / 2) * 0.08f, 0.02f), new Vector3(0.09f, 0.06f, 0.006f), Quaternion.Euler(-14f, 0f, n * 7f - 10f),
                                    n == 1 ? new Color(1.1f, 0.85f, 0.4f) : new Color(0.9f, 0.9f, 0.85f));
                        size = new Vector3(0.32f, 0.3f, 0.14f);
                        break;
                    default: // the stash tray, a Patch Module and a Dependency Key in it
                        kit.Box(new Vector3(0f, 0.015f, 0f), new Vector3(0.3f, 0.03f, 0.22f), body * 2.2f);
                        kit.Box(new Vector3(-0.07f, 0.05f, 0f), new Vector3(0.09f, 0.05f, 0.09f), new Color(0.4f, 1.6f, 0.7f));
                        kit.Box(new Vector3(0.07f, 0.045f, 0.01f), new Vector3(0.1f, 0.03f, 0.05f), new Color(1.6f, 1.2f, 0.35f));
                        size = new Vector3(0.3f, 0.08f, 0.22f);
                        break;
                }
                dispatchItems.Add(CounterItem.Create(k, i < 4 ? ((DispatchTab)i).ToString().ToLowerInvariant() : "stash", names[i], across[i], kit, mat, size));
            }
            dispatchSheet = KioskSheet.Create(k.transform, KioskSheet.Look.Screen, k.Ink);
            RefreshDispatchTags();
        }

        // Each thing's tag: its name, and what's on it ("later" for a tab not open yet).
        void RefreshDispatchTags()
        {
            if (dispatchItems == null) return;
            var d = Store.Data;
            var next = MissionBook.Next(d);
            dispatchItems[0].SetTag(next != null ? $"MISSION {next.number}\n{next.title}" : StoryDone ? "MISSION\nstart over" : "MISSION");
            for (int i = 1; i < 4; i++)
            {
                var tab = (DispatchTab)i;
                string name = tab.ToString().ToUpperInvariant();
                dispatchItems[i].SetTag(TabOpen(tab) ? (tab == DispatchTab.Leads && OpenLeads().Count > 0 ? $"{name}\n{OpenLeads().Count} open" : name) : $"{name}\nlater");
            }
            var stash = d.banked;
            int p = stash[(int)ItemKind.PatchModule], k = stash[(int)ItemKind.DependencyKey];
            dispatchItems[TrayItem].SetTag(p + k > 0 ? $"STASH\n{p + k} in it" : "STASH");
        }

        /// <summary>
        /// Vela's word as he leaves (the Nov 26 playtest: she said the same two things every time): a story mission's own
        /// (vela.deploy.m1 to m8), a contract run's for its city (vela.deploy.&lt;city&gt;), a trip's for its city
        /// (vela.travel.go.&lt;city&gt;, a lead's too). Her general one (vela.deploy, vela.travel.go) when that line, or its
        /// recording, isn't there: she never says a line in silence. <paramref name="city"/> is the city's slug.
        /// </summary>
        public static string SendOff(bool travel, string city, MissionDef mission = null)
        {
            string general = travel ? "vela.travel.go" : "vela.deploy";
            string id = !travel && mission != null ? $"{general}.{mission.id}" : $"{general}.{city}";
            return StoryLines.Has(id) && (VoiceLines.Has(id) || !SendOffsNeedVoice) ? id : general;
        }

        /// <summary>For tests: off, a send-off with no recording yet is still picked (to check each city has its own).</summary>
        public static bool SendOffsNeedVoice = true;

        /// <summary>The story's stage for Vela's greeting.</summary>
        string DispatchStage => StoryDone ? "late" : Store.Data.missionsDone.Count >= 3 ? "mid" : "early";

        // What's settled at the counter: a city to deploy or travel to (and the mission), or the story started over.
        RealCityEntry dispatchChosen;
        MissionDef dispatchMission;
        bool dispatchTravel, dispatchOver, dispatchAsked;
        int contractPick, travelPick, leadPick, loadoutPick;

        IEnumerator DispatchCounter()
        {
            var cities = game.Real.Index?.cities;
            if (cities == null || cities.Length == 0) { hud.Toast("No real city is baked yet.", 3f); yield break; }
            DispatchOpen = true;
            var k = DispatchKiosk;
            if (dispatchItems == null) BuildDispatchCounter(k);
            RefreshDispatchTags();
            Session.NextLoadout.Clear();
            dispatchChosen = null;
            dispatchMission = null;
            dispatchTravel = dispatchOver = dispatchAsked = false;
            trackedBefore = null;
            contractPick = travelPick = leadPick = loadoutPick = 0;
            yield return CounterBegin(k);
            var next = MissionBook.Next(Store.Data);
            int pick = next != null || StoryDone || !TabOpen(DispatchTab.Contracts) ? 0 : 1;
            Tab = (DispatchTab)Mathf.Min(pick, 3);
            KeeperGreet("vela", DispatchStage);
            var introduced = new HashSet<int>();
            yield return null; // the E that opened it doesn't also open a thing
            while (true)
            {
                while (DispatchOpen && !DispatchSettled)
                {
                    for (int i = 0; i < dispatchItems.Count; i++) dispatchItems[i].SetSelected(i == pick);
                    CounterPicked = dispatchItems[pick].Key;
                    if (pick < 4) Tab = (DispatchTab)pick;
                    hud.SetPrompt($"{Buttons.Across} choose   {Buttons.Interact} look closer   {Buttons.KioskBack} leave");
                    var keys = ReadCounter(dispatchItems);
                    DispatchTestHooks(cities);
                    if (DispatchSettled) break;
                    if (testTab.HasValue) { pick = (int)testTab.Value; testTab = null; keys.open = true; }
                    if (testClose) { testClose = false; break; }
                    if (keys.hover >= 0 && (keys.moved || keys.click)) pick = keys.hover;
                    if (keys.side != 0) pick = Mathf.Clamp(pick + keys.side, 0, dispatchItems.Count - 1);
                    if (keys.back) break;
                    if (keys.open || (keys.click && keys.hover >= 0))
                    {
                        if (pick < 4) Tab = (DispatchTab)pick;
                        bool locked = pick > 0 && pick < 4 && !TabOpen((DispatchTab)pick);
                        if (locked) KeeperSay("vela.locked");
                        else if (introduced.Add(pick)) KeeperSay(pick == 0 ? "vela.story" : pick == 1 ? "vela.contracts" : pick == 2 ? "vela.travel" : pick == 3 ? "vela.leads" : "vela.loadout");
                        yield return DispatchCloseUp(pick, cities, locked);
                        RefreshDispatchTags();
                    }
                    yield return null;
                }
                // Somewhere to go: Vela's shift (her hand over the counter, his to hers). "Not yet" undoes the choice, and
                // he's at the counter again.
                if (!DispatchOpen || !DispatchSettled || dispatchOver || dispatchChosen == null) break;
                foreach (var item in dispatchItems) item.SetSelected(false);
                bool shifted = false;
                yield return ShiftOut(k, ok => shifted = ok);
                if (shifted) break;
                UndoDispatchChoice();
                yield return null;
            }
            foreach (var item in dispatchItems) item.SetSelected(false);
            QuietOnTab();
            if (!DispatchSettled) KeeperSay(KeeperBye("vela"));
            yield return CounterEnd(hush: !DispatchSettled);
            DispatchOpen = false;
            CounterText = "";
            if (dispatchOver) { game.StartOver(); yield break; } // a new game: the save erased, the Records kept
            if (dispatchChosen == null) yield break;
            if (dispatchTravel) { game.StartCoroutine(game.Travel(dispatchChosen)); yield break; }
            var chosenLoadout = Loadouts()[Mathf.Clamp(loadoutPick, 0, Loadouts().Count - 1)];
            for (int i = 0; i < chosenLoadout.patches; i++) Session.NextLoadout.Add(ItemKind.PatchModule);
            for (int i = 0; i < chosenLoadout.keys; i++) Session.NextLoadout.Add(ItemKind.DependencyKey);
            game.StartCoroutine(game.Deploy(dispatchChosen, dispatchMission));
        }

        bool DispatchSettled => dispatchOver || dispatchChosen != null;

        // The tests' shortcuts, as the old menu took them: a contract city, the story mission (or starting over, asked
        // twice), a free-roam city, a lead, a loadout.
        void DispatchTestHooks(RealCityEntry[] cities)
        {
            if (testLoadout.HasValue)
            {
                int at = Loadouts().IndexOf(testLoadout.Value);
                loadoutPick = at >= 0 ? at : 0;
                testLoadout = null;
            }
            if (dispatchChoice != null)
            {
                dispatchChosen = System.Array.Find(cities, c => c.slug == dispatchChoice);
                dispatchChoice = null;
                if (dispatchChosen != null) KeeperSay(SendOff(false, dispatchChosen.slug));
            }
            if (testStory)
            {
                testStory = false;
                var next = MissionBook.Next(Store.Data);
                if (next != null)
                {
                    dispatchMission = next;
                    dispatchChosen = System.Array.Find(cities, c => c.slug == next.city);
                    if (dispatchChosen != null) KeeperSay(SendOff(false, next.city, next));
                }
                else if (StoryDone) StartOverAsked();
            }
            if (testTravel != null)
            {
                dispatchChosen = System.Array.Find(cities, c => c.slug == testTravel);
                dispatchTravel = dispatchChosen != null;
                testTravel = null;
                if (dispatchTravel) KeeperSay(SendOff(true, dispatchChosen.slug));
            }
            if (testLead != null)
            {
                var lead = WorldBook.Side(testLead);
                testLead = null;
                if (lead != null && WorldBook.LeadOpen(Store.Data, lead)) FollowLead(lead, cities);
            }
        }

        // After the ending, E on the dossier asks first (it erases the save); E again starts the story over.
        void StartOverAsked()
        {
            if (dispatchAsked) { dispatchOver = true; return; }
            dispatchAsked = true;
            KeeperSay("vela.over");
        }

        // Vela's "not yet" at the shift: nothing's settled after all (a lead followed goes back to the one followed before).
        void UndoDispatchChoice()
        {
            dispatchChosen = null;
            dispatchMission = null;
            dispatchTravel = dispatchAsked = false;
            if (trackedBefore != null)
            {
                Store.Data.tracked = trackedBefore;
                Store.Save();
                trackedBefore = null;
            }
        }
        string trackedBefore;

        void FollowLead(SideDef lead, RealCityEntry[] cities)
        {
            trackedBefore = Store.Data.tracked ?? "";
            Store.Data.tracked = lead.id;
            Store.Save();
            dispatchChosen = System.Array.Find(cities, c => c.slug == lead.city);
            dispatchTravel = dispatchChosen != null;
            if (dispatchTravel) KeeperSay(SendOff(true, lead.city));
        }

        // One of Dispatch's things up close: its green screen held up over the counter, the focus blur on, until it's put
        // back or something's settled (a deploy, travel, a lead followed, starting over).
        IEnumerator DispatchCloseUp(int item, RealCityEntry[] cities, bool locked)
        {
            var thing = dispatchItems[item];
            CounterFocus = thing.Key;
            var k = DispatchKiosk;
            var toward = -thing.transform.forward;
            var held = HeldOver(thing, dispatchItems);
            var from = held + toward * (0.74f * CloseUpFit) + Vector3.up * 0.04f;
            dispatchSheet.Place(held, from);
            BubbleBesideThing(dispatchSheet.Rect);
            yield return CameraTo(from, held, 0.4f);
            var byContracts = new List<RealCityEntry>(cities);
            int Contracts(RealCityEntry c) => ContractBook.For(c.slug)?.contracts.Length ?? 0;
            byContracts.Sort((a, b) => Contracts(b).CompareTo(Contracts(a)));
            var byName = new List<RealCityEntry>(cities);
            byName.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            while (DispatchOpen && !DispatchSettled)
            {
                CloseUpFrame(held, dispatchSheet.Rect);
                var keys = ReadCounter(null);
                DispatchTestHooks(cities);
                if (DispatchSettled) break;
                if (testTab.HasValue || testClose) break; // (a test's other tab, or leaving: back to the counter)
                var d = Store.Data;
                var next = MissionBook.Next(d);
                string title, body, prompt;
                SideDef talkLead = null;
                if (locked)
                {
                    title = ((DispatchTab)item).ToString();
                    body = $"Opens after mission 1. Finish the dossier's mission first.";
                    prompt = $"{Buttons.KioskBack} put it back";
                }
                else if (item == 0)
                {
                    title = next != null ? $"Mission {next.number}" : "The story";
                    body = StoryTab(next) + (next != null ? $"\n\n<color=#9fd9ae>Loadout: {LoadoutText(Loadouts()[Mathf.Clamp(loadoutPick, 0, Loadouts().Count - 1)])}</color>" : "");
                    prompt = next != null ? $"{Buttons.Interact} stamp it and deploy   {Buttons.KioskBack} put it back" : StoryDone ? $"{Buttons.Interact} start the story over   {Buttons.KioskBack} put it back" : $"{Buttons.KioskBack} put it back";
                    if (keys.open)
                    {
                        if (next != null)
                        {
                            dispatchMission = next;
                            dispatchChosen = System.Array.Find(cities, c => c.slug == next.city);
                            if (dispatchChosen != null) KeeperSay(SendOff(false, next.city, next));
                        }
                        else if (StoryDone) StartOverAsked();
                    }
                }
                else if (item == 1)
                {
                    contractPick = Mathf.Clamp(contractPick + keys.step, 0, byContracts.Count - 1);
                    var sb = new StringBuilder();
                    sb.Append($"Next run: {Clock(RunSeconds())} with up to {ContractBook.RunContracts} contracts. Each repair is a Commit Fragment.\n");
                    sb.Append($"Banked: {Banked(d)}   Score {d.score:N0}\n\n");
                    for (int i = 0; i < byContracts.Count; i++)
                    {
                        int n = Contracts(byContracts[i]);
                        sb.Append(i == contractPick ? "<b>>  " : "    ").Append($"{byContracts[i].name}  ({n} contract{(n == 1 ? "" : "s")}, Noise {CityNoise.Of(d, byContracts[i].slug)})")
                          .Append(i == contractPick ? "</b>" : "").Append('\n');
                    }
                    var pickBook = ContractBook.For(byContracts[contractPick].slug);
                    if (pickBook != null && pickBook.contracts.Length > 0)
                    {
                        sb.Append($"\n{byContracts[contractPick].name}: ");
                        for (int i = 0; i < pickBook.contracts.Length && i < 3; i++) sb.Append((i > 0 ? ", " : "") + pickBook.contracts[i].repo);
                        sb.Append(pickBook.contracts.Length > 3 ? ", ..." : "");
                    }
                    sb.Append($"\n\n<color=#9fd9ae>Loadout: {LoadoutText(Loadouts()[Mathf.Clamp(loadoutPick, 0, Loadouts().Count - 1)])}</color>");
                    title = "Contracts";
                    body = sb.ToString();
                    prompt = $"{Buttons.UpDown} choose   {Buttons.Interact} deploy   {Buttons.KioskBack} put it back";
                    if (keys.open) { dispatchChosen = byContracts[contractPick]; KeeperSay(SendOff(false, dispatchChosen.slug)); }
                }
                else if (item == 2)
                {
                    travelPick = Mathf.Clamp(travelPick + keys.step, 0, byName.Count - 1);
                    var sb = new StringBuilder("Free roam: no clock, no Overwriters, nothing to lose. Fixes heal a tower but pay nothing. Any tower's map table brings you home.\n\n");
                    for (int i = 0; i < byName.Count; i++)
                        sb.Append(i == travelPick ? "<b>>  " : "    ").Append($"{byName[i].name}  ({byName[i].repoIds.Length} repos, Noise {CityNoise.Of(d, byName[i].slug)})")
                          .Append(i == travelPick ? "</b>" : "").Append('\n');
                    title = "Travel";
                    body = sb.ToString();
                    prompt = $"{Buttons.UpDown} choose   {Buttons.Interact} travel   {Buttons.KioskBack} put it back";
                    if (keys.open) { dispatchChosen = byName[travelPick]; dispatchTravel = true; KeeperSay(SendOff(true, dispatchChosen.slug)); }
                }
                else if (item == 3)
                {
                    var leads = OpenLeads();
                    leadPick = Mathf.Clamp(leadPick + keys.step, 0, Mathf.Max(0, leads.Count - 1));
                    var sb = new StringBuilder();
                    if (leads.Count == 0) sb.Append("No leads yet.");
                    else
                    {
                        int from0 = Mathf.Clamp(leadPick - 4, 0, Mathf.Max(0, leads.Count - 9));
                        for (int i = from0; i < leads.Count && i < from0 + 9; i++)
                        {
                            var s = leads[i];
                            bool done = WorldBook.SideDone(d, s.id);
                            sb.Append(i == leadPick ? "<b>>  " : "    ");
                            sb.Append(done ? $"<color=#6f8f7a>{s.title}  ({CityName(s.city)})   done</color>" : $"{s.title}  ({CityName(s.city)})");
                            if (d.tracked == s.id && !done) sb.Append("   <color=#ffd27a>following</color>");
                            sb.Append(i == leadPick ? "</b>" : "").Append('\n');
                        }
                        talkLead = leads[leadPick];
                        sb.Append($"\n{LeadObjective(talkLead)}");
                    }
                    title = "Leads";
                    body = sb.ToString();
                    prompt = leads.Count > 0 ? $"{Buttons.UpDown} choose   {Buttons.Interact} follow   {Buttons.KioskBack} put it back" : $"{Buttons.KioskBack} put it back";
                    if (keys.open && leads.Count > 0) FollowLead(leads[leadPick], cities);
                }
                else
                {
                    var loadouts = Loadouts();
                    loadoutPick = Mathf.Clamp(loadoutPick + keys.step, 0, loadouts.Count - 1);
                    var stash = d.banked;
                    var sb = new StringBuilder($"In the stash: {stash[(int)ItemKind.PatchModule]} {Items.Plural(ItemKind.PatchModule, stash[(int)ItemKind.PatchModule])}, " +
                                               $"{stash[(int)ItemKind.DependencyKey]} {Items.Plural(ItemKind.DependencyKey, stash[(int)ItemKind.DependencyKey])}.\n" +
                                               "Up to two go with your next deploy. They take memory, and a failed run loses them.\n\n");
                    for (int i = 0; i < loadouts.Count; i++)
                        sb.Append(i == loadoutPick ? "<b>>  " : "    ").Append(LoadoutText(loadouts[i])).Append(i == loadoutPick ? "</b>" : "").Append('\n');
                    title = "Loadout";
                    body = sb.ToString();
                    prompt = loadouts.Count > 1 ? $"{Buttons.UpDown} choose   {Buttons.KioskBack} put it back" : $"{Buttons.KioskBack} put it back";
                }
                dispatchSheet.ShowNote(title, body);
                CounterText = title + "\n" + body;
                hud.SetPrompt(prompt);
                if (item < 4) TalkOnTab(next, item == 3 ? talkLead : null);
                if (keys.back || DispatchSettled) break;
                yield return null;
            }
            QuietOnTab();
            dispatchSheet.Hide();
            Focus(null);
            CounterFocus = "";
            if (DispatchSettled) yield break; // leaving for the city: the counter closes
            CounterText = "";
            BubbleAt(BubbleSpot(k), BubbleScaleCounter);
            CounterView(k, out var back, out var look);
            yield return CameraTo(back, look, 0.35f);
        }
    }
}
