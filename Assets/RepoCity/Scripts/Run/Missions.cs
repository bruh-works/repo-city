using System;
using System.Collections.Generic;
using UnityEngine;

namespace RepoCity.Run
{
    /// <summary>One story mission, as Resources/Missions/missions.json gives it (the gameplay plan's section 2).</summary>
    [Serializable]
    public class MissionDef
    {
        public string id;
        public int number;
        /// <summary>The real city's slug.</summary>
        public string city;
        public string title;
        /// <summary>Seconds on the clock.</summary>
        public float length;
        /// <summary>Contracts to fix (0: the mission's own objectives open the exit).</summary>
        public int contracts;
        public bool overwriters;
        /// <summary>Overwriters on patrol whatever the stage (0: by stage, 1/2/4/6).</summary>
        public int patrols;
        /// <summary>"lightsout": the contract's fix is a Lights Out console; "pipes": a link console that gives a Dependency Key.</summary>
        public string puzzle;
        /// <summary>Report pages to recover from towers.</summary>
        public int pages;
        /// <summary>
        /// A single named page waiting inside a landmark's repo tower (mission 8: page 14 in the Washington Monument):
        /// its number, and the landmark whose tower holds it. It's found by going in. ("" and 0: the usual pages.)
        /// </summary>
        public int pageNumber;
        public string pageTower;
        /// <summary>Its extraction ends the story: the commit screen's choice of what goes into Main (mission 8).</summary>
        public bool ending;
        /// <summary>
        /// "conditions": a far exit that closes in Critical overwrite and a last-chance exit in the Final window. "key": a
        /// near exit that needs a Dependency Key (used up) and the far one.
        /// </summary>
        public string exits;
        /// <summary>Losing signal: the compass and the map fail stage by stage.</summary>
        public bool signal;
        /// <summary>He starts in his arrival tower's lobby, facing its door, and the clock starts when he steps out onto the
        /// street (mission 4: the Nov 26 evening playtest).</summary>
        public bool startInside;
        /// <summary>Weight counts (mission 7 on): over 6 units Repo Man is 25% slower and can't ride the board.</summary>
        public bool weight;
        /// <summary>Domes roll along the streets toward Repo Man at walking pace (mission 6), not just stand.</summary>
        public bool rolling;
        /// <summary>A landmark where a Core Shard waits; taking it (4 units) opens the uplinks ("" none).</summary>
        public string shard;
        /// <summary>A landmark whose transmitter the mission silences to open its uplinks ("" none).</summary>
        public string transmitter;
        /// <summary>Story line ids (Resources/Story/lines.json).</summary>
        public string[] brief, objectives, debrief;
        /// <summary>The Story tab's "what's new" line, and Contribution Man's line on arrival ("" none).</summary>
        public string news, arrive;
        /// <summary>The commit message when it's extracted ("{repo}": the first contract's repo; "" the usual one).</summary>
        public string ledger;
        /// <summary>No Overwriters until the mission's objective is taken (mission 7: Sydney's quiet breaks with the shard).</summary>
        public bool quiet;
        /// <summary>What finishing it opens: the next mission's id, or a feature ("contracts", "travel", "upgrade" ...).</summary>
        public string[] unlocks;
        /// <summary>A line to say when it's finished, about what it opened (empty: none).</summary>
        public string unlockLine;

        public bool HasPuzzle => !string.IsNullOrEmpty(puzzle);
        public bool ExitsWithConditions => exits == "conditions";
        public bool TowerPage => !string.IsNullOrEmpty(pageTower) && pageNumber > 0;
    }

    [Serializable]
    class MissionTable
    {
        public string source;
        public MissionDef[] missions;
    }

    /// <summary>The story missions in order, and where the save stands in them.</summary>
    public static class MissionBook
    {
        static MissionDef[] missions;

        public static IReadOnlyList<MissionDef> All
        {
            get
            {
                if (missions == null)
                {
                    var text = Resources.Load<TextAsset>("Missions/missions");
                    missions = text != null ? JsonUtility.FromJson<MissionTable>(text.text).missions : new MissionDef[0];
                    Array.Sort(missions, (a, b) => a.number.CompareTo(b.number));
                }
                return missions;
            }
        }

        public static MissionDef Get(string id)
        {
            foreach (var m in All) if (m.id == id) return m;
            return null;
        }

        /// <summary>The first story mission not done yet (null when they're all done).</summary>
        public static MissionDef Next(SaveData save)
        {
            foreach (var m in All) if (!save.missionsDone.Contains(m.id)) return m;
            return null;
        }

        public static bool Unlocked(SaveData save, string feature) => save.unlocked.Contains(feature);

        /// <summary>A mission extracted: done, and what it opens is open. False if it was done already.</summary>
        public static bool Complete(SaveData save, MissionDef mission)
        {
            if (mission == null || save.missionsDone.Contains(mission.id)) return false;
            save.missionsDone.Add(mission.id);
            if (mission.unlocks != null)
                foreach (var u in mission.unlocks)
                {
                    if (!save.unlocked.Contains(u)) save.unlocked.Add(u);
                    ArchiveBook.FileUnlock(save, u); // "pages-1-3": the report pages go into the Archive
                }
            return true;
        }
    }
}
