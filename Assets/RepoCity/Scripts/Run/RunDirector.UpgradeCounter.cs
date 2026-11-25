using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity.Run
{
    // The Upgrade kiosk's counter (the Nov 24 second batch, item 4), in place of its screen: its five upgrades are parts
    // on the counter, each with its name and price on its tag (Memory, Integrity, the push, Revert, Stealth). A and D pick
    // one; E takes it up close, where its card says what it does, its tiers and its next price against the score there is
    // to spend, and E buys it. Rivet, the patcher, says the rest. Spending never lowers the score.
    public partial class RunDirector
    {
        /// <summary>For tests: the Upgrade kiosk's parts on the counter, and the card up close.</summary>
        public IReadOnlyList<CounterItem> UpgradeItems => upgradeItems;
        public KioskSheet UpgradeSheet => upgradeSheet;

        List<CounterItem> upgradeItems;
        KioskSheet upgradeSheet;

        void BuildUpgradeCounter(Kiosk k)
        {
            upgradeItems = new List<CounterItem>();
            var mat = game.glowMaterial;
            var edge = k.Edge;
            var body = new Color(0.12f, 0.08f, 0.02f);
            float[] across = { -0.96f, -0.48f, 0f, 0.48f, 0.96f };
            for (int i = 0; i < Upgrades.All.Length; i++)
            {
                var kit = new MeshKit();
                // A part on a little stand: a module, a core, a valve, a coil, a cloak; each lit in the kiosk's amber.
                kit.Box(new Vector3(0f, 0.012f, 0f), new Vector3(0.2f, 0.024f, 0.2f), body * 2.4f);
                switch (Upgrades.All[i].id)
                {
                    case "memory": // a memory module: a board with chips
                        kit.Box(new Vector3(0f, 0.05f, 0f), new Vector3(0.16f, 0.012f, 0.1f), Quaternion.Euler(-30f, 0f, 0f), new Color(0.1f, 0.4f, 0.2f));
                        for (int c = 0; c < 4; c++) kit.Box(new Vector3(-0.055f + c * 0.037f, 0.058f, -0.005f), new Vector3(0.025f, 0.012f, 0.03f), Quaternion.Euler(-30f, 0f, 0f), edge * 0.8f);
                        break;
                    case "integrity": // a glowing core in a cage
                        kit.Box(new Vector3(0f, 0.08f, 0f), new Vector3(0.07f, 0.07f, 0.07f), Quaternion.Euler(45f, 45f, 0f), new Color(0.4f, 1.6f, 0.7f));
                        kit.Box(new Vector3(-0.05f, 0.08f, 0f), new Vector3(0.008f, 0.11f, 0.008f), edge * 0.6f);
                        kit.Box(new Vector3(0.05f, 0.08f, 0f), new Vector3(0.008f, 0.11f, 0.008f), edge * 0.6f);
                        break;
                    case "hold": // a valve: a dial and a needle
                        kit.Box(new Vector3(0f, 0.07f, 0f), new Vector3(0.11f, 0.09f, 0.03f), body * 3f);
                        kit.Box(new Vector3(0f, 0.07f, -0.017f), new Vector3(0.08f, 0.06f, 0.004f), edge * 0.9f);
                        kit.Box(new Vector3(0.01f, 0.075f, -0.021f), new Vector3(0.004f, 0.045f, 0.004f), Quaternion.Euler(0f, 0f, -35f), new Color(1.6f, 0.3f, 0.2f));
                        break;
                    case "revert": // a coil
                        for (int c = 0; c < 5; c++) kit.Box(new Vector3(0f, 0.04f + c * 0.022f, 0f), new Vector3(0.09f, 0.012f, 0.09f), Quaternion.Euler(0f, c * 18f, 0f), c % 2 == 0 ? edge : new Color(0.6f, 0.85f, 1.4f));
                        break;
                    default: // stealth: a folded cloak
                        kit.Box(new Vector3(0f, 0.045f, 0f), new Vector3(0.15f, 0.04f, 0.12f), Quaternion.Euler(0f, 12f, 0f), new Color(0.15f, 0.15f, 0.22f));
                        kit.Box(new Vector3(0f, 0.067f, 0.02f), new Vector3(0.13f, 0.004f, 0.02f), Quaternion.Euler(0f, 12f, 0f), edge * 0.5f);
                        break;
                }
                upgradeItems.Add(CounterItem.Create(k, Upgrades.All[i].id, TagName(Upgrades.All[i].id), across[i], kit, mat, new Vector3(0.22f, 0.16f, 0.22f)));
            }
            upgradeSheet = KioskSheet.Create(k.transform, KioskSheet.Look.Paper, k.Ink); // (a spec card, not a screen)
            RefreshUpgradeTags();
        }

        // Each part's tag: its name, and its next price (or that it's all bought).
        void RefreshUpgradeTags()
        {
            if (upgradeItems == null) return;
            var d = Store.Data;
            for (int i = 0; i < Upgrades.All.Length; i++)
            {
                var def = Upgrades.All[i];
                int price = Upgrades.NextPrice(d, def);
                upgradeItems[i].SetTag($"{TagName(def.id)}\n{(price > 0 ? $"{price:N0} score" : "all fitted")}");
            }
        }

        // The tags' short names (the full names are on the card up close).
        static string TagName(string id) => id switch
        {
            "memory" => "MEMORY +2",
            "integrity" => "INTEGRITY +20",
            "hold" => "PUSH -4 S",
            "revert" => "REVERT -25%",
            _ => "STEALTH",
        };

        /// <summary>Rivet's word on coming to the counter, by how far the story's got.</summary>
        string UpgradeGreeting()
        {
            var d = Store.Data;
            string stage = StoryDone ? "late" : d.spent > 0 ? "mid" : "early"; // (mid: wearing Rivet's work already)
            var ids = new List<string>();
            for (int i = 1; StoryLines.Has($"rivet.greet.{stage}.{i}"); i++) ids.Add($"rivet.greet.{stage}.{i}");
            return ids.Count > 0 ? ids[Random.Range(0, ids.Count)] : "";
        }

        // Buys this upgrade if the score covers it; Rivet says how it went.
        void TryBuy(Upgrades.Def def)
        {
            var d = Store.Data;
            int price = Upgrades.NextPrice(d, def);
            if (Upgrades.Buy(d, def))
            {
                Store.Save();
                GameSounds.Play("buy");
                KeeperSay("rivet.buy");
            }
            else KeeperSay(price == 0 ? "rivet.maxed" : "rivet.short");
            RefreshUpgradeTags();
        }

        IEnumerator UpgradeCounter()
        {
            UpgradeOpen = true;
            var k = UpgradeKiosk;
            if (upgradeItems == null) BuildUpgradeCounter(k);
            RefreshUpgradeTags();
            yield return CounterBegin(k);
            int pick = 0;
            KeeperSay(UpgradeGreeting());
            var introduced = new HashSet<int>();
            yield return null;
            while (UpgradeOpen)
            {
                for (int i = 0; i < upgradeItems.Count; i++) upgradeItems[i].SetSelected(i == pick);
                CounterPicked = upgradeItems[pick].Key;
                hud.SetPrompt("A/D choose   E look closer   Esc leave");
                var keys = ReadCounter(upgradeItems);
                if (UpgradeTestHooks()) break;
                if (keys.hover >= 0 && (keys.moved || keys.click)) pick = keys.hover;
                if (keys.side != 0) pick = Mathf.Clamp(pick + keys.side, 0, upgradeItems.Count - 1);
                if (keys.back) break;
                if (keys.open || (keys.click && keys.hover >= 0))
                {
                    if (introduced.Add(pick)) KeeperSay($"rivet.{Upgrades.All[pick].id}");
                    yield return UpgradeCloseUp(pick);
                    if (!UpgradeOpen) break;
                }
                yield return null;
            }
            foreach (var item in upgradeItems) item.SetSelected(false);
            KeeperSay("rivet.bye");
            yield return CounterEnd();
            UpgradeOpen = false;
            CounterText = "";
        }

        // The tests' shortcuts, as the old menu took them: buy this upgrade, or (null) close. True to leave.
        bool UpgradeTestHooks()
        {
            if (upgradeClose) { upgradeClose = false; return true; }
            if (upgradeChoice == null) return false;
            var def = System.Array.Find(Upgrades.All, u => u.id == upgradeChoice);
            upgradeChoice = null;
            if (def != null) TryBuy(def);
            return false;
        }

        IEnumerator UpgradeCloseUp(int index)
        {
            var thing = upgradeItems[index];
            var def = Upgrades.All[index];
            CounterFocus = thing.Key;
            var k = UpgradeKiosk;
            var toward = -thing.transform.forward;
            var held = thing.transform.position + Vector3.up * 0.36f;
            var from = held + toward * (0.74f * CloseUpFit) + Vector3.up * 0.04f;
            upgradeSheet.Place(held, from);
            BubbleBesideThing(upgradeSheet.Rect);
            yield return CameraTo(from, held, 0.4f);
            while (UpgradeOpen)
            {
                CloseUpFrame(held, upgradeSheet.Rect);
                var keys = ReadCounter(null);
                if (UpgradeTestHooks()) { UpgradeOpen = false; break; }
                var d = Store.Data;
                int tier = Upgrades.Tier(d, def.id), price = Upgrades.NextPrice(d, def), spend = Upgrades.Spendable(d);
                var sb = new StringBuilder();
                sb.Append($"{def.what}\n\n");
                sb.Append(def.Tiers > 1 ? $"Tier {tier} of {def.Tiers} fitted.\n" : tier > 0 ? "Fitted.\n" : "Not fitted yet.\n");
                sb.Append(price > 0 ? $"Next: {price:N0} score.\n" : "Every tier is fitted.\n");
                sb.Append($"\nYou have {spend:N0} to spend (score {d.score:N0}; spending never lowers it).\n");
                sb.Append("\nIt's yours from the next mission on.");
                upgradeSheet.ShowNote(def.name, sb.ToString());
                CounterText = def.name + "\n" + sb;
                hud.SetPrompt(price > 0 ? (spend >= price ? "E buy   Esc put it back" : "Esc put it back   (not enough score yet)") : "Esc put it back");
                if (keys.open) TryBuy(def);
                if (keys.back) break;
                yield return null;
            }
            upgradeSheet.Hide();
            Focus(null);
            CounterFocus = "";
            CounterText = "";
            if (!UpgradeOpen) yield break;
            BubbleAt(BubbleSpot(k), BubbleScaleCounter);
            CounterView(k, out var back, out var look);
            yield return CameraTo(back, look, 0.35f);
        }
    }
}
