using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    [Serializable] public class MastDef { public string city, landmark, cast, side, memory; }
    [Serializable] public class ReadingDef { public string city, landmark; public int page; }
    [Serializable] public class GhostDef { public string city, name, start, side, after; public string[] stops; }
    [Serializable] public class RumorDef { public string topic, title, city, side, verdict, after; }
    [Serializable] public class SideDef { public string id, city, title, kind, after; }

    [Serializable]
    class WorldTable
    {
        public string source;
        public MastDef[] masts;
        public ReadingDef[] readings;
        public GhostDef[] ghosts;
        public RumorDef[] rumors;
        public string[] loose;
        public SideDef[] sides;
    }

    /// <summary>
    /// The side content in the real cities (Resources/Story/world.json, from the wiring notes of story/Mission script batch
    /// 2.md): each city's Grounded masts, the landmarks where pages of Assessment 35-014 can be read, its ghost and the
    /// route it walks, the rumor topics, and the 16 side missions (leads) with the condition that opens each one.
    /// </summary>
    public static class WorldBook
    {
        static WorldTable table;

        static WorldTable T
        {
            get
            {
                if (table != null) return table;
                var asset = Resources.Load<TextAsset>("Story/world");
                table = asset != null ? JsonUtility.FromJson<WorldTable>(asset.text) : null;
                table ??= new WorldTable();
                table.masts ??= new MastDef[0];
                table.readings ??= new ReadingDef[0];
                table.ghosts ??= new GhostDef[0];
                table.rumors ??= new RumorDef[0];
                table.loose ??= new string[0];
                table.sides ??= new SideDef[0];
                return table;
            }
        }

        public static IReadOnlyList<MastDef> Masts => T.masts;
        public static IReadOnlyList<ReadingDef> Readings => T.readings;
        public static IReadOnlyList<GhostDef> Ghosts => T.ghosts;
        public static IReadOnlyList<RumorDef> Rumors => T.rumors;
        public static IReadOnlyList<string> Loose => T.loose;
        public static IReadOnlyList<SideDef> Sides => T.sides;

        public static SideDef Side(string id) => Array.Find(T.sides, s => s.id == id);
        public static GhostDef GhostIn(string city) => Array.Find(T.ghosts, g => g.city == city);
        public static RumorDef Rumor(string topic) => Array.Find(T.rumors, r => r.topic == topic);

        /// <summary>A condition met: "" always, otherwise a story mission done ("m3").</summary>
        public static bool After(SaveData d, string after) => string.IsNullOrEmpty(after) || d.missionsDone.Contains(after);

        /// <summary>
        /// A side mission is on the Leads list once its condition is met, or once Repo Man met its ghost or caught its
        /// topic's first packet (the save's leads list), whichever comes first.
        /// </summary>
        public static bool LeadOpen(SaveData d, SideDef s) => s != null && (After(d, s.after) || d.leads.Contains(s.id));
        public static bool SideDone(SaveData d, string id) => d.sidesDone.Contains(id);

        /// <summary>A rumor topic's packets caught so far (they're in the Archive).</summary>
        public static int Caught(SaveData d, string topic)
        {
            int n = 0;
            for (int p = 1; p <= 3; p++) if (ArchiveBook.Has(d, $"{topic}.p{p}")) n++;
            return n;
        }
    }
}
