using System;
using UnityEngine;

namespace RepoCity
{
    /// <summary>The baked snapshot of public repos (Assets/RepoCity/Data/city.json).</summary>
    [Serializable]
    public class CityFile
    {
        public int version;
        public string bakedAt;
        public bool sample;
        public string source;
        public GroupInfo[] groups;
        public RepoInfo[] repos;

        public static CityFile Parse(string json)
        {
            var file = JsonUtility.FromJson<CityFile>(json);
            if (file == null || file.repos == null || file.repos.Length == 0)
                throw new ArgumentException("city.json has no repos. Run Tools/bake/bake.mjs first.");
            if (file.groups == null) file.groups = Array.Empty<GroupInfo>();
            return file;
        }
    }

    /// <summary>A language group: one wedge of the city.</summary>
    [Serializable]
    public class GroupInfo
    {
        public string key;
        public string name;
        public string color;
        public int count;

        public Color ParsedColor => ColorUtility.TryParseHtmlString(color, out var c) ? c : Color.gray;
    }

    /// <summary>One public repo: one building.</summary>
    [Serializable]
    public class RepoInfo
    {
        public string id;        // owner/name
        public string group;     // language group key
        public string lang;
        public int stars;
        public int forks;
        public string created;   // YYYY-MM-DD
        public string pushed;    // YYYY-MM-DD
        public bool archived;
        public int gfi;          // open "good first issue" count
        public string[] issues;  // the newest of them, up to 3: "#1234 Fix the typo in the README" (the bugs)
        public string desc;
        public int commits;      // commits in the last 52 weeks
        public string activity;  // 364 chars, '0'..'4', week by week, Sunday first
        public string[] tree;    // top-level folders (ending in /) then files, for the interior
        public string[] subtree; // for each tree entry that is a folder: its children joined with '|'
        public string[] recent;  // latest commit headlines

        // Where it comes from: the location on the owner's GitHub profile, or, when that says nothing usable,
        // where its top contributors are (weighted by commits). City-level at most, rounded to 0.1 degrees.
        public string place;     // "Portland, OR, United States", or "The Cloud"
        public string cc;        // ISO country code, "US"
        public float lat, lon;
        public string geoFrom;   // "owner", "contributors", or empty for The Cloud
        public string geoLevel;  // "city", "state" or "country"
        public float[] spread;   // top contributors' places: lat, lon, lat, lon, ...

        public bool HasPlace => !string.IsNullOrEmpty(geoFrom);

        /// <summary>The place to show, with a city-state named once ("Singapore", not "Singapore, Singapore").</summary>
        public string PlaceName
        {
            get
            {
                if (!HasPlace || string.IsNullOrEmpty(place)) return "The Cloud";
                var parts = place.Split(',');
                return parts.Length == 2 && parts[0].Trim() == parts[1].Trim() ? parts[0].Trim() : place;
            }
        }

        /// <summary>"Portland, US" for the door prompt; a country on its own; or "The Cloud".</summary>
        public string ShortPlace =>
            !HasPlace ? "The Cloud" : geoLevel == "country" || string.IsNullOrEmpty(cc) ? place : $"{place.Split(',')[0].Trim()}, {cc}";

        public int CreatedYear =>
            created != null && created.Length >= 4 && int.TryParse(created.Substring(0, 4), out var year) ? year : 2008;

        /// <summary>Contribution level 0..4 for a day (0 = oldest day shown).</summary>
        public int Level(int day)
        {
            if (activity == null || day < 0 || day >= activity.Length) return 0;
            int v = activity[day] - '0';
            return v < 0 || v > 4 ? 0 : v;
        }
    }
}
