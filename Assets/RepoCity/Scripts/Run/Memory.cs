using System;
using System.Collections.Generic;

namespace RepoCity.Run
{
    /// <summary>The things Repo Man can carry home, from the team's brief (05 Memory, loot and progression).</summary>
    public enum ItemKind { CommitFragment, PatchModule, DependencyKey, ArchiveData, CoreShard }

    /// <summary>One item in Uncommitted Memory: where it came from, and its fixed integer weight.</summary>
    [Serializable]
    public struct MemoryItem
    {
        /// <summary>The reward's key in the run's ledger ("run:repo#issue"), so the same reward can't be given twice.</summary>
        public string id;
        public ItemKind kind;
        public int weight;
        public int value;
        public string repo;
        public string issue;

        public string Name => Items.Name(kind);
    }

    /// <summary>Each kind's name, weight and score value. Weights are the brief's balancing targets.</summary>
    public static class Items
    {
        public const int Kinds = 5;

        public static string Name(ItemKind kind) => kind switch
        {
            ItemKind.CommitFragment => "Commit Fragment",
            ItemKind.PatchModule => "Patch Module",
            ItemKind.DependencyKey => "Dependency Key",
            ItemKind.ArchiveData => "Archive Data",
            _ => "Core Shard",
        };

        public static int Weight(ItemKind kind) => kind switch
        {
            ItemKind.CommitFragment => 2,
            ItemKind.PatchModule => 3,
            ItemKind.DependencyKey => 2,
            ItemKind.ArchiveData => 1,
            _ => 4,
        };

        public static int Value(ItemKind kind) => kind switch
        {
            ItemKind.CommitFragment => 100,
            ItemKind.PatchModule => 180,
            ItemKind.DependencyKey => 150,
            ItemKind.ArchiveData => 60,
            _ => 400,
        };

        /// <summary>A routine bug repair (the existing E-to-fix) recovers a Commit Fragment.</summary>
        public static MemoryItem ForRepair(string key, string repo, string issue) => new MemoryItem
        {
            id = key, kind = ItemKind.CommitFragment, weight = Weight(ItemKind.CommitFragment),
            value = Value(ItemKind.CommitFragment), repo = repo, issue = issue,
        };

        /// <summary>Any item of a kind (a mission's starting Patch Module, say), keyed by <paramref name="id"/>.</summary>
        public static MemoryItem Of(ItemKind kind, string id) => new MemoryItem
        {
            id = id, kind = kind, weight = Weight(kind), value = Value(kind), repo = "", issue = "",
        };

        public static string Plural(ItemKind kind, int count) => count == 1 || kind == ItemKind.ArchiveData ? Name(kind) : Name(kind) + "s";
    }

    /// <summary>
    /// Uncommitted Memory: what Repo Man carries on a run, capped at 10 units, never written to disk. Extraction
    /// banks it; failure discards it. Plain C#, so the run can own it and the smoke test can check it.
    ///
    /// Adapted from two MIT inventories: the weight rule (an item fits only if used + weight ≤ capacity) from
    /// RaulMrSouza/Unity-Crafting-System's Inventory.TryAdd, and the model-with-a-change-event split from
    /// SunnyValleyStudio/Unity-Inventory-system-using-SO-and-MVC's InventorySO. Replace swaps one carried item for a
    /// new one, but only when that frees enough room.
    /// </summary>
    public sealed class MemoryInventory
    {
        public const int BaseCapacity = 10;

        readonly List<MemoryItem> items = new List<MemoryItem>();

        /// <summary>Called after every change.</summary>
        public event Action Changed;

        public int Capacity { get; set; } = BaseCapacity;
        public IReadOnlyList<MemoryItem> Carried => items;
        public int Count => items.Count;

        public int Used
        {
            get
            {
                int sum = 0;
                foreach (var item in items) sum += item.weight;
                return sum;
            }
        }

        public bool CanFit(int weight) => weight > 0 && Used + weight <= Capacity;

        public bool CanReplace(int index, int weight) =>
            index >= 0 && index < items.Count && weight > 0 && Used - items[index].weight + weight <= Capacity;

        public bool TryAdd(MemoryItem item)
        {
            if (!CanFit(item.weight)) return false;
            items.Add(item);
            Changed?.Invoke();
            return true;
        }

        /// <summary>Drops the item at index and carries the new one in its place, if that fits.</summary>
        public bool TryReplace(int index, MemoryItem item, out MemoryItem dropped)
        {
            if (!CanReplace(index, item.weight)) { dropped = default; return false; }
            dropped = items[index];
            items[index] = item;
            Changed?.Invoke();
            return true;
        }

        /// <summary>Takes out the item at index (an Overwriter knocked it loose, or a Patch Module used up).</summary>
        public MemoryItem RemoveAt(int index)
        {
            var item = items[index];
            items.RemoveAt(index);
            Changed?.Invoke();
            return item;
        }

        /// <summary>Where the first item of a kind is, or -1.</summary>
        public int IndexOf(ItemKind kind)
        {
            for (int i = 0; i < items.Count; i++) if (items[i].kind == kind) return i;
            return -1;
        }

        public int CountOf(ItemKind kind)
        {
            int n = 0;
            foreach (var item in items) if (item.kind == kind) n++;
            return n;
        }

        /// <summary>Everything carried, emptied out (for banking).</summary>
        public List<MemoryItem> TakeAll()
        {
            var all = new List<MemoryItem>(items);
            items.Clear();
            Changed?.Invoke();
            return all;
        }

        /// <summary>Discards everything carried.</summary>
        public void Clear()
        {
            if (items.Count == 0) return;
            items.Clear();
            Changed?.Invoke();
        }

        /// <summary>"2 Commit Fragments, 1 Archive Data".</summary>
        public static string Describe(IReadOnlyList<MemoryItem> list)
        {
            var counts = new int[Items.Kinds];
            foreach (var item in list) counts[(int)item.kind]++;
            var parts = new List<string>();
            for (int k = 0; k < Items.Kinds; k++)
                if (counts[k] > 0) parts.Add($"{counts[k]} {Items.Plural((ItemKind)k, counts[k])}");
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts);
        }
    }
}
