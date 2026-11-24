using System;
using System.Collections.Generic;

namespace RepoCity.Run
{
    /// <summary>One upgrade's tier in the save (JsonUtility writes lists of these, not dictionaries).</summary>
    [Serializable]
    public class UpgradeTier
    {
        public string id;
        public int tier;
    }

    /// <summary>
    /// The Upgrade terminal's upgrades (plans/Gameplay build plan.md, section 4: the starting prices), paid with banked
    /// score. The score stays the lifetime total; what's spent is kept apart, so the commit screen's score never drops.
    /// The plan's sixth, the hoverboard boost, waits: the board camera is tuned and tested up to the current 40 m/s.
    /// </summary>
    public static class Upgrades
    {
        public sealed class Def
        {
            public string id, name, what;
            public int[] prices;
            public int Tiers => prices.Length;
        }

        public static readonly Def[] All =
        {
            new Def { id = "memory", name = "Memory +2", what = "Uncommitted Memory holds 2 more units.", prices = new[] { 300, 600 } },
            new Def { id = "integrity", name = "Max Integrity +20", what = "Every mission starts with 20 more Integrity.", prices = new[] { 300, 600 } },
            new Def { id = "hold", name = "Extraction hold -4 s", what = "Every push is 4 seconds shorter.", prices = new[] { 400, 800 } },
            new Def { id = "revert", name = "Revert cooldown -25%", what = "The Revert pulse recharges a quarter faster.", prices = new[] { 300, 600 } },
            new Def { id = "stealth", name = "Stealth", what = "Overwriters take 30% longer to notice you.", prices = new[] { 400 } },
        };

        public static Def Get(string id) => Array.Find(All, u => u.id == id);

        public static int Tier(SaveData d, string id)
        {
            foreach (var u in d.upgrades) if (u.id == id) return u.tier;
            return 0;
        }

        /// <summary>Banked score not spent yet.</summary>
        public static int Spendable(SaveData d) => Math.Max(0, d.score - d.spent);

        /// <summary>The cheapest next tier of any upgrade (0: every tier of every upgrade is bought).</summary>
        public static int Cheapest(SaveData d)
        {
            int best = 0;
            foreach (var def in All)
            {
                int price = NextPrice(d, def);
                if (price > 0 && (best == 0 || price < best)) best = price;
            }
            return best;
        }

        /// <summary>The next tier's price (0: every tier is bought).</summary>
        public static int NextPrice(SaveData d, Def def)
        {
            int t = Tier(d, def.id);
            return t < def.Tiers ? def.prices[t] : 0;
        }

        /// <summary>Buys the next tier if there is one and the score covers it. The caller saves.</summary>
        public static bool Buy(SaveData d, Def def)
        {
            int price = NextPrice(d, def);
            if (def == null || price <= 0 || Spendable(d) < price) return false;
            d.spent += price;
            var entry = d.upgrades.Find(u => u.id == def.id);
            if (entry == null) d.upgrades.Add(entry = new UpgradeTier { id = def.id });
            entry.tier++;
            return true;
        }

        public static int MemoryCapacity(SaveData d) => MemoryInventory.BaseCapacity + 2 * Tier(d, "memory");
        public static float MaxIntegrity(SaveData d) => RunSession.FullIntegrity + 20f * Tier(d, "integrity");
        public static float HoldCut(SaveData d) => 4f * Tier(d, "hold");
        public static float RevertCooldown(SaveData d) => RunDirector.RevertCooldown * (1f - 0.25f * Tier(d, "revert"));
        public static float DetectSeconds(SaveData d) => Tier(d, "stealth") > 0 ? 1.3f : 1f;

        /// <summary>For the Upgrade terminal: "Memory +2   tier 1 of 2   300" or "... bought".</summary>
        public static string Line(SaveData d, Def def)
        {
            int t = Tier(d, def.id), price = NextPrice(d, def);
            string tiers = def.Tiers > 1 ? $"   tier {t} of {def.Tiers}" : t > 0 ? "   bought" : "";
            return price > 0 ? $"{def.name}{tiers}   {price:N0} score" : $"{def.name}{tiers}   all bought";
        }

        public static List<string> Bought(SaveData d)
        {
            var list = new List<string>();
            foreach (var def in All)
            {
                int t = Tier(d, def.id);
                if (t > 0) list.Add(def.Tiers > 1 ? $"{def.name} x{t}" : def.name);
            }
            return list;
        }
    }
}
