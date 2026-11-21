using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The map's search filter: which repos the map shows. A filter is a chip, written the way GitHub search writes its
    /// qualifiers: district: and language: (what a repo is written in), city:, country: and real city: (where it comes
    /// from, or which real city its table shifts into) and repo:. Chips of one kind of thing widen it (Rust or Go);
    /// different kinds narrow each other (Rust, from Berlin). Text typed in the search box and not yet picked narrows as
    /// you type. Suggestions are ranked with fts_fuzzy_match (forrestthewoods/lib_fts, public domain) and forgive typos
    /// with Fastenshtein (DanHarltey/Fastenshtein, MIT). The result goes to the facade shaders as the global
    /// _RepoFilterTex, one texel per repo, so the map dims the buildings that don't match.
    /// </summary>
    public class MapFilter
    {
        public enum Kind { District, Language, City, Country, RealCity, Repo }

        /// <summary>One filter: a district, a language, a place, a country, a real city or a repo.</summary>
        public readonly struct Chip : IEquatable<Chip>
        {
            public readonly Kind kind;
            public readonly string key;  // district key, language, place, country, real city slug or repo id
            public readonly string name; // as shown
            public Chip(Kind kind, string key, string name) { this.kind = kind; this.key = key; this.name = name; }
            public string Qualifier => Qualifiers[(int)kind];
            /// <summary>"language:Rust", as GitHub search writes it.</summary>
            public string Label => $"{Qualifier}:{name}";
            public bool Equals(Chip other) => kind == other.kind && key == other.key;
            public override bool Equals(object obj) => obj is Chip c && Equals(c);
            public override int GetHashCode() => ((int)kind * 397) ^ (key != null ? key.GetHashCode() : 0);
        }

        public class Suggestion
        {
            public Chip chip;
            public string text;   // the name, the typed letters highlighted (rich text)
            public string detail; // "106 repos", "★ 23,100"
            public float score;
            public bool typo;     // found by forgiving a typo
            public Color color;
        }

        static readonly string[] Qualifiers = { "district", "language", "city", "country", "real city", "repo" };
        static readonly int FilterTexId = Shader.PropertyToID("_RepoFilterTex"), FilterOnId = Shader.PropertyToID("_RepoFilterOn");
        public static readonly Color Neutral = new Color(0.75f, 1f, 0.8f);
        const string Highlight = "#ffd65c";

        class Candidate
        {
            public Chip chip;
            public string text;    // what's matched and shown: "facebook/react", "TypeScript", "Berlin, Germany"
            public string[] words; // lowercase words, and the text without spaces, for typo matching
            public int count;      // repos it would show
            public int stars;      // repos only: ties go to the bigger repo
            public Color color;
        }

        RepoInfo[] repos;
        readonly List<Candidate> candidates = new List<Candidate>();
        readonly Dictionary<string, (string name, Color color)> districts = new Dictionary<string, (string, Color)>();
        readonly Dictionary<string, int> indexOf = new Dictionary<string, int>();
        string[] placeOf, countryOf, realCityOf, districtNameOf;
        readonly List<Chip> chips = new List<Chip>();
        bool[] match;
        Texture2D tex;
        Color32[] texels;
        string live = "";
        Chip? livePreview; // when typed text matches no name outright: the top suggestion stands in
        readonly int[] positions = new int[256];

        public IReadOnlyList<Chip> Chips => chips;
        /// <summary>Text typed in the search box, not yet picked.</summary>
        public string Live => live;
        /// <summary>Some filter is on: a chip, or text being typed.</summary>
        public bool Active => chips.Count > 0 || live.Length > 0;
        /// <summary>Repos that match (all of them when no filter is on).</summary>
        public int Count { get; private set; }
        public int Total => repos != null ? repos.Length : 0;
        public bool Built => repos != null;
        /// <summary>Goes up by one each time the matching repos change.</summary>
        public int Version { get; private set; }
        /// <summary>A repo picked as a filter (the map flies to it).</summary>
        public event Action<int> RepoPicked;

        public bool Matches(int repo) => !Active || (match != null && repo >= 0 && repo < match.Length && match[repo]);
        public int RepoIndex(string id) => id != null && indexOf.TryGetValue(id, out int i) ? i : -1;

        /// <summary>The districts and real cities, for the panel's quick toggles.</summary>
        public List<Chip> Quick(Kind kind)
        {
            var list = new List<Chip>();
            foreach (var c in candidates) if (c.chip.kind == kind) list.Add(c.chip);
            list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return list;
        }

        public Color ColorOf(Chip chip)
        {
            foreach (var c in candidates) if (c.chip.Equals(chip)) return c.color;
            return Neutral;
        }

        public int CountOf(Chip chip)
        {
            foreach (var c in candidates) if (c.chip.Equals(chip)) return c.count;
            return 0;
        }

        /// <summary>Reads the city's repos, districts and real cities. Chips still valid afterwards are kept.</summary>
        public void Build(CityFile city, List<Wedge> wedges, RealCityIndex index)
        {
            repos = city.repos;
            int n = repos.Length;
            districts.Clear();
            foreach (var w in wedges) districts[w.key] = (w.name, w.color);
            indexOf.Clear();
            placeOf = new string[n];
            countryOf = new string[n];
            realCityOf = new string[n];
            districtNameOf = new string[n];
            for (int i = 0; i < n; i++)
            {
                var r = repos[i];
                indexOf[r.id] = i;
                placeOf[i] = r.PlaceName; // "The Cloud" when it has none
                countryOf[i] = r.HasPlace ? CountryOf(r.place) : null;
                districtNameOf[i] = districts.TryGetValue(r.group ?? "", out var d) ? d.name : r.lang;
            }
            var realNames = new Dictionary<string, string>();
            if (index?.cities != null)
                foreach (var c in index.cities)
                {
                    realNames[c.slug] = c.name;
                    foreach (var id in c.repoIds)
                        if (indexOf.TryGetValue(id, out int ri)) realCityOf[ri] = c.slug;
                }

            // What can be picked, with how many repos each would show.
            var counts = new Dictionary<(Kind, string), int>();
            var colorOf = new Dictionary<(Kind, string), Color>();
            void Tally(Kind kind, string key, Color color)
            {
                if (string.IsNullOrEmpty(key)) return;
                counts.TryGetValue((kind, key), out int c);
                counts[(kind, key)] = c + 1;
                if (c == 0) colorOf[(kind, key)] = color;
            }
            for (int i = 0; i < n; i++)
            {
                var r = repos[i];
                var color = DistrictColor(r.group);
                Tally(Kind.District, r.group, color);
                Tally(Kind.Language, r.lang, color);
                if (!r.HasPlace || r.geoLevel != "country") Tally(Kind.City, placeOf[i], Neutral); // a country alone is a country
                Tally(Kind.Country, countryOf[i], Neutral);
                Tally(Kind.RealCity, realCityOf[i], Neutral);
            }
            candidates.Clear();
            foreach (var kv in counts)
            {
                var (kind, key) = kv.Key;
                string name = key;
                if (kind == Kind.District) { if (!districts.TryGetValue(key, out var d)) continue; name = d.name; }
                if (kind == Kind.RealCity && !realNames.TryGetValue(key, out name)) continue;
                if (kind == Kind.Language && districts.TryGetValue(LanguageDistrict(key), out var same) && same.name == key &&
                    counts.TryGetValue((Kind.District, LanguageDistrict(key)), out int all) && all == kv.Value)
                    continue; // "Rust" the language is all of the Rust district: one chip is enough
                candidates.Add(NewCandidate(new Chip(kind, key, name), kv.Value, 0, colorOf[kv.Key]));
            }
            for (int i = 0; i < n; i++)
                candidates.Add(NewCandidate(new Chip(Kind.Repo, repos[i].id, repos[i].id), 1, repos[i].stars, DistrictColor(repos[i].group)));

            match = new bool[n];
            if (tex == null || tex.width != Mathf.Max(n, 1))
            {
                if (tex != null) UnityEngine.Object.Destroy(tex);
                tex = new Texture2D(Mathf.Max(n, 1), 1, TextureFormat.RGBA32, false, true)
                {
                    name = "RepoCity Map Filter",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                texels = new Color32[Mathf.Max(n, 1)];
            }
            chips.RemoveAll(c => !candidates.Exists(k => k.chip.Equals(c)));
            Apply();
        }

        string LanguageDistrict(string lang)
        {
            foreach (var r in repos) if (r.lang == lang) return r.group ?? "";
            return "";
        }

        Color DistrictColor(string group) => group != null && districts.TryGetValue(group, out var d) ? d.color : Neutral;

        static string CountryOf(string place)
        {
            if (string.IsNullOrEmpty(place)) return null;
            int comma = place.LastIndexOf(',');
            return comma < 0 ? place.Trim() : place.Substring(comma + 1).Trim();
        }

        static Candidate NewCandidate(Chip chip, int count, int stars, Color color)
        {
            var words = new List<string>();
            var sb = new StringBuilder();
            foreach (char ch in chip.name)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
                else if (sb.Length > 0) { words.Add(sb.ToString()); sb.Clear(); }
            }
            if (sb.Length > 0) words.Add(sb.ToString());
            if (words.Count > 1) words.Add(string.Concat(words)); // "newyorkcity" for "New York City"
            return new Candidate { chip = chip, text = chip.name, words = words.ToArray(), count = count, stars = stars, color = color };
        }

        // ---------- chips ----------

        public bool Has(Chip chip) => chips.Contains(chip);

        public void Add(Chip chip)
        {
            if (!Built || chips.Contains(chip)) return;
            chips.Add(chip);
            live = "";
            livePreview = null;
            Apply();
            if (chip.kind == Kind.Repo) RepoPicked?.Invoke(RepoIndex(chip.key));
        }

        public void Remove(Chip chip)
        {
            if (chips.Remove(chip)) Apply();
        }

        public void Toggle(Chip chip)
        {
            if (chips.Contains(chip)) Remove(chip);
            else Add(chip);
        }

        public void RemoveLast()
        {
            if (chips.Count == 0) return;
            chips.RemoveAt(chips.Count - 1);
            Apply();
        }

        public void Clear()
        {
            if (chips.Count == 0 && live.Length == 0) return;
            chips.Clear();
            live = "";
            livePreview = null;
            Apply();
        }

        /// <summary>Text typed and not yet picked: the map narrows to it as you type.</summary>
        public void SetLive(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length < 2) text = ""; // one letter is in nearly every name
            if (text == live) return;
            live = text;
            livePreview = null;
            if (live.Length > 0 && !AnyContains(live))
            {
                var top = Suggest(live, 1);
                if (top.Count > 0) livePreview = top[0].chip;
            }
            Apply();
        }

        bool AnyContains(string text)
        {
            for (int i = 0; i < repos.Length; i++) if (LiveMatch(i, text)) return true;
            return false;
        }

        bool LiveMatch(int i, string text)
        {
            var r = repos[i];
            return Has(r.id, text) || Has(r.lang, text) || Has(districtNameOf[i], text) || Has(placeOf[i], text) ||
                   (realCityOf[i] != null && Has(realCityOf[i], text));
        }

        static bool Has(string s, string text) => s != null && s.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

        bool ChipMatches(Chip c, int i)
        {
            var r = repos[i];
            switch (c.kind)
            {
                case Kind.District: return r.group == c.key;
                case Kind.Language: return r.lang == c.key;
                case Kind.City: return placeOf[i] == c.key;
                case Kind.Country: return countryOf[i] == c.key;
                case Kind.RealCity: return realCityOf[i] == c.key;
                default: return r.id == c.key;
            }
        }

        static int Facet(Kind k) => k == Kind.District || k == Kind.Language ? 0 : k == Kind.Repo ? 2 : 1;

        bool Passes(int i)
        {
            bool any0 = false, ok0 = false, any1 = false, ok1 = false, any2 = false, ok2 = false;
            foreach (var c in chips)
            {
                bool hit = ChipMatches(c, i);
                switch (Facet(c.kind))
                {
                    case 0: any0 = true; ok0 |= hit; break;
                    case 1: any1 = true; ok1 |= hit; break;
                    default: any2 = true; ok2 |= hit; break;
                }
            }
            if ((any0 && !ok0) || (any1 && !ok1) || (any2 && !ok2)) return false;
            if (live.Length > 0) return livePreview.HasValue ? ChipMatches(livePreview.Value, i) : LiveMatch(i, live);
            return true;
        }

        void Apply()
        {
            if (!Built) return;
            int count = 0;
            for (int i = 0; i < repos.Length; i++)
            {
                bool m = Passes(i);
                match[i] = m;
                if (m) count++;
                texels[i] = new Color32(m ? (byte)255 : (byte)0, 0, 0, 255);
            }
            Count = count;
            tex.SetPixels32(texels);
            tex.Apply(false, false);
            Shader.SetGlobalTexture(FilterTexId, tex);
            Shader.SetGlobalFloat(FilterOnId, Active ? 1f : 0f);
            Version++;
        }

        // ---------- suggestions ----------

        readonly List<Suggestion> results = new List<Suggestion>();
        readonly HashSet<Chip> found = new HashSet<Chip>();

        /// <summary>
        /// What the typed text could mean, best first: names with its letters in order (fts_fuzzy_match), then, if
        /// there's room, names whose words start almost like it (Fastenshtein: one typo, two in a long word). A
        /// qualifier narrows it to one kind, as in GitHub search: "language:ru", "city:ber", "repo:react".
        /// </summary>
        public List<Suggestion> Suggest(string query, int max)
        {
            results.Clear();
            found.Clear();
            if (!Built) return results;
            query = (query ?? "").Trim();
            Kind? only = null;
            int colon = query.IndexOf(':');
            if (colon > 0)
            {
                string q = query.Substring(0, colon).Trim().ToLowerInvariant();
                for (int k = 0; k < Qualifiers.Length; k++)
                    if (Qualifiers[k] == q || Qualifiers[k].Replace(" ", "") == q || (q == "lang" && k == (int)Kind.Language) ||
                        (q == "real" && k == (int)Kind.RealCity) || (q == "in" && k == (int)Kind.City))
                    { only = (Kind)k; query = query.Substring(colon + 1).Trim(); break; }
            }
            if (query.Length == 0)
            {
                if (!only.HasValue) return results;
                // "language:" alone: that kind's biggest.
                foreach (var c in candidates)
                    if (c.chip.kind == only.Value && !chips.Contains(c.chip))
                        results.Add(NewSuggestion(c, Escape(c.text), c.count + c.stars * 0.001f, false));
            }
            else
            {
                foreach (var c in candidates)
                {
                    if ((only.HasValue && c.chip.kind != only.Value) || chips.Contains(c.chip)) continue;
                    if (!Fts.FuzzyMatch.Match(query, c.text, out int score, positions)) continue;
                    // Tuned for names (the library says to tune it): people type the start of a word, so the letters a
                    // word of the name starts with count most ("jenk" of "jenkns" puts jenkins ahead of JamesNK/Newtonsoft).
                    float s = score + 12f * CommonPrefix(c, query);
                    if (string.Equals(c.text, query, StringComparison.OrdinalIgnoreCase)) s += 80f;
                    else s += PartBonus(c, query); // "tensorflow" is tensorflow/tensorflow, not a TensorFlow tutorial
                    s += c.chip.kind == Kind.Repo ? Mathf.Log10(c.stars + 1f) * 4f : 10f + Mathf.Log10(c.count + 1f) * 8f;
                    results.Add(NewSuggestion(c, Marked(c.text, positions, query.Length), s, false));
                    found.Add(c.chip);
                }
                // Typos: when few names have the letters in order, the ones with a word that starts nearly like it.
                string lower = query.ToLowerInvariant().Replace(" ", "");
                if (results.Count < max && lower.Length >= 3)
                {
                    int allowed = lower.Length >= 7 ? 2 : 1;
                    foreach (var c in candidates)
                    {
                        if ((only.HasValue && c.chip.kind != only.Value) || chips.Contains(c.chip) || found.Contains(c.chip)) continue;
                        int best = int.MaxValue;
                        foreach (var w in c.words)
                        {
                            if (w.Length + allowed < lower.Length) continue;
                            int d = Fastenshtein.AutoCompleteLevenshtein.Distance(lower, w);
                            if (d < best) best = d;
                        }
                        if (best > allowed) continue;
                        float s = -1000f - best * 100f + (c.chip.kind == Kind.Repo ? Mathf.Log10(c.stars + 1f) * 4f : Mathf.Log10(c.count + 1f) * 8f);
                        results.Add(NewSuggestion(c, Escape(c.text), s, true));
                    }
                }
            }
            results.Sort((a, b) => b.score.CompareTo(a.score));
            if (results.Count > max) results.RemoveRange(max, results.Count - max);
            return results;
        }

        // What was typed is the whole of a part of the name: a repo's name (70) and owner (50), a place's city (60).
        static float PartBonus(Candidate c, string query)
        {
            int cut = c.chip.kind == Kind.Repo ? c.text.IndexOf('/') : c.text.IndexOf(',');
            if (cut < 0) return 0f;
            string q = query.Trim();
            bool first = q.Length == cut && string.Compare(c.text, 0, q, 0, cut, StringComparison.OrdinalIgnoreCase) == 0;
            if (c.chip.kind != Kind.Repo) return first ? 60f : 0f;
            bool name = string.Equals(c.text.Substring(cut + 1), q, StringComparison.OrdinalIgnoreCase);
            return (first ? 50f : 0f) + (name ? 70f : 0f);
        }

        // The most of what was typed that a word of the name starts with: 4 for "jenkns" in "jenkinsci/jenkins".
        static int CommonPrefix(Candidate c, string query)
        {
            string q = query.ToLowerInvariant();
            int best = 0;
            foreach (var w in c.words)
            {
                int n = 0, max = Mathf.Min(w.Length, q.Length);
                while (n < max && w[n] == q[n]) n++;
                if (n > best) best = n;
            }
            return best;
        }

        static Suggestion NewSuggestion(Candidate c, string text, float score, bool typo) => new Suggestion
        {
            chip = c.chip,
            text = text,
            detail = c.chip.kind == Kind.Repo ? $"★ {c.stars:N0}" : $"{c.count:N0} repo{(c.count == 1 ? "" : "s")}",
            score = score,
            typo = typo,
            color = c.color,
        };

        // The name with the matched letters in the highlight color.
        static string Marked(string text, int[] at, int count)
        {
            var sb = new StringBuilder(text.Length + count * 24);
            int k = 0;
            for (int i = 0; i < text.Length; i++)
            {
                bool hit = k < count && at[k] == i;
                if (hit) { sb.Append("<color=").Append(Highlight).Append('>'); k++; }
                Append(sb, text[i]);
                if (hit) sb.Append("</color>");
            }
            return sb.ToString();
        }

        static string Escape(string text)
        {
            var sb = new StringBuilder(text.Length);
            foreach (char ch in text) Append(sb, ch);
            return sb.ToString();
        }

        // Rich text can't show a bare '<'; names never have one, but a typed query might reach a name that does.
        static void Append(StringBuilder sb, char ch)
        {
            if (ch == '<') sb.Append("<​"); else sb.Append(ch);
        }
    }
}
