using System;
using System.Collections.Generic;

namespace RepoCity.Run
{
    /// <summary>One thing in the Archive: a story line's id (its text is in Resources/Story/lines.json), read or not.</summary>
    [Serializable]
    public class ArchiveEntry
    {
        public string id;
        public bool read;
        public string when;
    }

    /// <summary>
    /// The Archive terminal's contents (the gameplay plan, section 4; its words from story/Mission script batch 2.md):
    /// what Repo Man brought back, by section, with unread markers. Entries are story line ids, and the id says the
    /// section: rumor packets ("r1.p2", "rumor.loose.3") are the Relay, "doc.35014.p7" a page of Assessment 35-014,
    /// "ghost.sydney.memory" a ghost's last commit, "mem.2" and "shard.weaver" the Shards. The Ledger (the run history)
    /// is the save's own.
    /// </summary>
    public static class ArchiveBook
    {
        public const int Relay = 0, Report = 1, Ghosts = 2, Shards = 3, Ledger = 4, ReportPages = 14;
        public static readonly string[] SectionKeys = { "relay", "report", "ghosts", "shards", "ledger" };

        public static int SectionOf(string id)
        {
            if (string.IsNullOrEmpty(id)) return -1;
            if (id.StartsWith("doc.35014.p", StringComparison.Ordinal)) return Report;
            if (id.StartsWith("rumor.loose.", StringComparison.Ordinal) || IsPacket(id)) return Relay;
            if (id.StartsWith("ghost.", StringComparison.Ordinal) && id.EndsWith(".memory", StringComparison.Ordinal)) return Ghosts;
            if (id.StartsWith("mem.", StringComparison.Ordinal) || id == "shard.weaver") return Shards;
            return -1;
        }

        // A rumor topic's packet: "r1.p2".
        static bool IsPacket(string id) => id.Length == 5 && id[0] == 'r' && char.IsDigit(id[1]) && id[2] == '.' && id[3] == 'p' && char.IsDigit(id[4]);

        public static bool Has(SaveData d, string id) => d.archive.Exists(e => e.id == id);

        /// <summary>Files an entry (unread). False if it was already there, or isn't an Archive line.</summary>
        public static bool File(SaveData d, string id)
        {
            if (SectionOf(id) < 0 || Has(d, id)) return false;
            d.archive.Add(new ArchiveEntry { id = id, when = DateTime.Now.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture) });
            return true;
        }

        public static List<ArchiveEntry> In(SaveData d, int section)
        {
            var list = new List<ArchiveEntry>();
            foreach (var e in d.archive) if (SectionOf(e.id) == section) list.Add(e);
            if (section == Report) list.Sort((a, b) => PageOf(a.id).CompareTo(PageOf(b.id)));
            return list;
        }

        public static int Unread(SaveData d, int section = -1)
        {
            int n = 0;
            foreach (var e in d.archive) if (!e.read && (section < 0 || SectionOf(e.id) == section)) n++;
            return n;
        }

        public static int PageOf(string id) => id.StartsWith("doc.35014.p", StringComparison.Ordinal) && int.TryParse(id.Substring(11), out int p) ? p : 0;

        /// <summary>
        /// What a mission's unlock files: "pages-1-3" is report pages 1 to 3 of Assessment 35-014, and an Archive id
        /// ("shard.weaver") is itself. True if anything new was filed.
        /// </summary>
        public static bool FileUnlock(SaveData d, string unlock)
        {
            if (string.IsNullOrEmpty(unlock)) return false;
            if (!unlock.StartsWith("pages-", StringComparison.Ordinal)) return File(d, unlock);
            var parts = unlock.Split('-');
            if (parts.Length != 3 || !int.TryParse(parts[1], out int from) || !int.TryParse(parts[2], out int to)) return false;
            bool any = false;
            for (int p = from; p <= to; p++) any |= File(d, $"doc.35014.p{p}");
            return any;
        }

        /// <summary>A short title for the list.</summary>
        public static string Title(string id, int max = 58)
        {
            int page = PageOf(id);
            if (page > 0) return $"Page {page}";
            if (id == "shard.weaver") return "The Weaver";
            if (id.StartsWith("mem.", StringComparison.Ordinal)) return $"Memory {id.Substring(4)}";
            if (id.StartsWith("ghost.", StringComparison.Ordinal))
            {
                string city = id.Substring(6, id.Length - 6 - ".memory".Length);
                var g = WorldBook.GhostIn(city);
                return g != null ? $"{g.name}" : city;
            }
            string text = StoryLines.Get(id);
            return text.Length <= max ? text : text.Substring(0, max - 3).TrimEnd() + "...";
        }

        /// <summary>A rumor packet's tag: its topic's verdict once all three are caught, else unverified.</summary>
        public static string Tag(SaveData d, string id)
        {
            // The Rollover packet, after mission 8's choice (story/Mission script batch 2.md, "After either ending").
            if (id == "rumor.loose.4" && d.ending == "published") return StoryLines.Has("rumor.loose.4.debunked") ? "rumor.loose.4.debunked" : "archive.tag.debunked";
            if (id == "rumor.loose.4" && d.ending == "kept") return StoryLines.Has("rumor.loose.4.kept") ? "rumor.loose.4.kept" : "archive.tag.unverified";
            if (!IsPacket(id)) return "archive.tag.unverified";
            var r = WorldBook.Rumor(id.Substring(0, 2));
            if (r == null || WorldBook.Caught(d, r.topic) < 3) return "archive.tag.unverified";
            return r.verdict == "verified" ? "archive.tag.verified" : "archive.tag.debunked";
        }
    }
}
