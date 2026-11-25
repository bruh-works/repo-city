using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A real city's landmarks, named: the White House, the CN Tower, the Burj Khalifa. The names come from the poi layer
    /// of the OpenMapTiles tiles the city was baked from (OpenStreetMap, the same data as its streets). A modest set per
    /// city is picked by what a place is (seats of government, monuments and memorials, attractions, museums, stadiums,
    /// cathedrals and mosques, theatres), by how many other names on the map mention it (twenty mention the White
    /// House), and spread out, a few of each kind. The layer's own rank says little here: it's a place's order within
    /// its small patch of the map, and the National Mall's patches are crowded.
    /// Each landmark gets a sign at street level: where it stands in the open (a memorial on the Mall), at the spot;
    /// for a building, on the sidewalk of the nearest named street, facing it. Like the street signs, only the nearest
    /// few stand at a time. Real place names only: no seals, no logos, no story.
    /// </summary>
    public class RealLandmarks : MonoBehaviour
    {
        public class Landmark
        {
            public string name, kind;
            public Vector3 position;   // the landmark itself (world)
            public Vector3 sign;       // where its sign stands (world), if it has one
            public Vector3 facing;     // which way the sign's front faces
            public bool hasSign;
            public int towerRepo = -1; // a repo's tower stands here: which repo
            public int mentions;
            public float score;
        }

        public const int MaxLandmarks = 16;
        const int MaxSigns = 6;
        const float SignReach = 420f, Spacing = 90f;

        public readonly List<Landmark> Landmarks = new List<Landmark>();
        public int SignsShown { get; private set; }

        class Sign { public GameObject root; public Transform plate, trim, postA, postB; public TextMesh front, back; public int landmark = -1; }
        readonly List<Sign> signs = new List<Sign>();
        readonly List<(float d, int i)> nearby = new List<(float, int)>();
        Material glow;
        Mesh unitDark, unitGold;
        float nextSigns;

        // ---------- choosing ----------

        // What each kind is worth, and how many of it a city may have.
        static readonly Dictionary<string, (float weight, int cap)> Kinds = new Dictionary<string, (float, int)>
        {
            { "government", (9f, 5) }, { "townhall", (7f, 2) }, { "monument", (8f, 5) }, { "attraction", (8f, 5) },
            { "arts", (6f, 2) }, { "museum", (7f, 3) }, { "stadium", (7f, 3) }, { "zoo", (7f, 1) }, { "aquarium", (7f, 1) },
            { "theme_park", (7f, 1) }, { "castle", (7f, 2) }, { "worship", (6f, 2) }, { "theatre", (6f, 2) },
            { "park", (4f, 2) }, { "college", (4f, 1) },
        };

        const RegexOptions Opts = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        // Seats of government worth a label (not every agency): a country's or a city's.
        static readonly Regex Government = new Regex(@"white house|capitol|parliament|legislat|supreme court|federal reserve|state house|government house|executive office|treasury|^(u\.?s\.?|united states) department|city hall|town hall|people.s government|municipal government", Opts);
        static readonly Regex TopSeat = new Regex(@"white house|capitol|parliament|people.s government|executive office|treasury|supreme court", Opts);
        static readonly Regex CitySeat = new Regex(@"city hall|town hall", Opts);
        static readonly Regex Strong = new Regex(@"memorial|monument|tower|bridge|cathedral|basilica|palace|castle|capitol|white house|stadium|arena|opera|pagoda|temple|mosque|lighthouse|fort\b|burj|museum|gallery|zoo|aquarium|square|market|theatre|theater", Opts);
        // Not landmarks: the shops, stops, kiosks, tours and small spots that share a landmark's name, and generic names.
        static readonly Regex NotLandmark = new Regex(@"information|kiosk|store|shop|gift|caf[eé]|lodge|visitor|parking|rental|\bstop\b|entrance|exit|program|studio|club|cruise|kayak|\btour|office of|association|fellows|conference|playground|basketball|putting|kitchen|vigil|bench|carousel|alley|deck|walk|view|lookout|sign\b|plaque|toilet|restroom|ticket|booth|stand\b|cart\b|railway|miniature|scout|dream house|gatehouse|marker|tablet|children|annex|community|volleyball|tennis|rugby|softball|sunken|^(bridge|tower|monument|memorial|museum|park|square|fountain|diplodocus)$|\bpark \d|\d+$|^the [a-z]+$", Opts);
        // Real places, but not labels for this game.
        static readonly Regex NotForUs = new Regex(@"vibrator|\bsex|erotic|adult|strip club|cannabis|marijuana|dispensary|vape|tobacco|casino|liquor", Opts);
        static readonly Regex Parenthesis = new Regex(@"\s*[(（][^)）]*[)）]\s*");

        // What kind of landmark a point of interest is, or null if it isn't one.
        static string KindOf(RealPoi p, string name)
        {
            string cls = p.cls, sub = p.sub ?? "";
            switch (cls)
            {
                case "office": return sub == "government" && Government.IsMatch(name) ? "government" : null;
                case "town_hall": return sub == "townhall" ? (Government.IsMatch(name) ? "government" : "townhall") : null;
                case "monument": return "monument";
                case "attraction":
                    return sub != "viewpoint" || (Regex.IsMatch(name, "tower|observatory|trade cent", Opts) && !name.Contains("&")) ? "attraction" : null;
                case "art_gallery": return sub == "arts_centre" && Regex.IsMatch(name, "opera|centre|center|house|hall|theatre|theater", Opts) ? "arts" : null;
                case "stadium": return Regex.IsMatch(name, "stadium|arena|centre|center|park|field|dome|coliseum|体育", Opts) ? "stadium" : null;
                case "museum": return "museum";
                case "zoo": case "aquarium": case "theme_park": return cls;
                case "castle": return sub == "ruins" ? null : "castle";
                case "place_of_worship":
                    if (sub == "christian") return Regex.IsMatch(name, "cathedral|basilica|abbey|minster", Opts) ? "worship" : null;
                    if (sub == "muslim") return Regex.IsMatch(name, "mosque|清真寺", Opts) ? "worship" : null;
                    if (sub == "jewish") return Regex.IsMatch(name, "synagogue|temple", Opts) ? "worship" : null;
                    if (sub == "buddhist" || sub == "hindu" || sub == "taoist") return Regex.IsMatch(name, "temple|pagoda|寺|塔", Opts) ? "worship" : null;
                    return null;
                case "theatre": return Regex.IsMatch(name, "opera|theatre|theater|concert|symphony|剧院", Opts) ? "theatre" : null;
                case "park": return Regex.IsMatch(name, @"memorial|national|square|mall\b|garden|common|domain|central|century|公园", Opts) ? "park" : null;
                case "college": return Regex.IsMatch(name, "university|大学", Opts) ? "college" : null;
                default: return null;
            }
        }

        // The name to show: English where the map has it; else the local name if it's in Latin letters, or Chinese,
        // Japanese or Korean (Repo City Han draws those, rather than a transliteration); else a Latin spelling. Arabic
        // or Hebrew alone can't be drawn right, so not those.
        static string NameOf(RealPoi p)
        {
            string name = Latin(p.en) ? p.en : Latin(p.local) ? p.local
                        : p.local != null && GameFonts.NeedsHan(p.local) && !RealCityBuilder.RightToLeft(p.local) ? p.local
                        : Latin(p.intl) ? p.intl : null;
            if (name == null) return null;
            name = Parenthesis.Replace(name, " ").Trim(); // "El Palo Alto (city's namesake redwood tree)": the name
            if (name.Contains(":") || (Latin(name) && name == name.ToLowerInvariant())) return null; // descriptions, tags
            int min = GameFonts.NeedsHan(name) ? 3 : 4;
            return name.Length < min || name.Length > 48 || NotLandmark.IsMatch(name) || NotForUs.IsMatch(name) ? null : name;
        }

        static bool Latin(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return false;
            foreach (char c in s) if (c >= 'ɐ' && !(c >= ' ' && c <= '⁯')) return false; // Latin letters and punctuation only
            return true;
        }

        /// <summary>
        /// Picks the city's landmarks from its points of interest. <paramref name="allNames"/> holds every name on the
        /// map (lower case), to count how many mention each landmark.
        /// </summary>
        public static List<Landmark> Choose(List<RealPoi> pois, HashSet<string> allNames, Vector3 origin)
        {
            // Words to names, so counting mentions only looks at names that share a word.
            var byWord = new Dictionary<string, List<string>>();
            foreach (var n in allNames)
                foreach (var w in Words(n))
                {
                    if (!byWord.TryGetValue(w, out var list)) byWord[w] = list = new List<string>();
                    list.Add(n);
                }

            var candidates = new List<(Landmark l, Vector2 at)>();
            foreach (var p in pois)
            {
                string name = NameOf(p);
                if (name == null) continue;
                string kind = KindOf(p, name);
                if (kind == null) continue;
                string lower = name.ToLowerInvariant(), local = (p.local ?? "").ToLowerInvariant();
                int mentions = 0;
                if (lower.Length >= 6)
                {
                    List<string> pool = null;
                    foreach (var w in Words(lower))
                        if (byWord.TryGetValue(w, out var list) && (pool == null || list.Count < pool.Count)) pool = list;
                    if (pool != null)
                        foreach (var n in pool)
                            if (n != lower && n != local && (n.Contains(lower) || (local.Length >= 4 && n.Contains(local)))) mentions++;
                }
                var (weight, _) = Kinds[kind];
                // (rank as the landmarks were first chosen with it: doubled by the tile reader until Nov 24, 2026)
                float score = weight + (Strong.IsMatch(name) ? 2f : 0f) - 0.05f * Mathf.Min(p.rank * RealCity.PickedHeights, 40f)
                            + 1.6f * Mathf.Log(1f + mentions, 2f);
                if (kind == "government") score += TopSeat.IsMatch(name) ? 3f : CitySeat.IsMatch(name) ? 2f : 1f;
                candidates.Add((new Landmark { name = name, kind = kind, position = origin + new Vector3(p.at.x, 0f, p.at.y), mentions = mentions, score = score }, p.at));
            }
            candidates.Sort((a, b) => b.l.score != a.l.score ? b.l.score.CompareTo(a.l.score) : string.CompareOrdinal(a.l.name, b.l.name));

            var chosen = new List<Landmark>();
            var used = new Dictionary<string, int>();
            foreach (var (l, _) in candidates)
            {
                used.TryGetValue(l.kind, out int count);
                if (count >= Kinds[l.kind].cap) continue;
                string lower = l.name.ToLowerInvariant();
                bool clash = false;
                foreach (var c in chosen)
                {
                    string cl = c.name.ToLowerInvariant();
                    var d = c.position - l.position;
                    d.y = 0f;
                    if (cl.Contains(lower) || lower.Contains(cl) || d.magnitude < Spacing) { clash = true; break; }
                }
                if (clash) continue;
                chosen.Add(l);
                used[l.kind] = count + 1;
                if (chosen.Count >= MaxLandmarks) break;
            }
            return chosen;
        }

        static IEnumerable<string> Words(string s)
        {
            int start = -1;
            for (int i = 0; i <= s.Length; i++)
            {
                bool letter = i < s.Length && char.IsLetterOrDigit(s[i]);
                if (letter && start < 0) start = i;
                else if (!letter && start >= 0) { if (i - start >= 3) yield return s.Substring(start, i - start); start = -1; }
            }
        }

        // ---------- placing ----------

        /// <summary>
        /// Takes the chosen landmarks, finds which stand on a repo's tower, and where each one's sign goes. Needs the
        /// city's buildings and ground in place (it looks for open ground).
        /// </summary>
        public void Build(List<Landmark> landmarks, List<RealBuilding> towers, RealStreets streets, Vector3 origin, Material glowMaterial)
        {
            glow = glowMaterial;
            Landmarks.Clear();
            Landmarks.AddRange(landmarks);
            Physics.SyncTransforms();
            foreach (var l in Landmarks)
            {
                var local = new Vector2(l.position.x - origin.x, l.position.z - origin.z);
                foreach (var t in towers)
                    if (t.repo >= 0 && (Inside(local, t.rings[0]) || (local - t.center).magnitude < 25f)) { l.towerRepo = t.repo; break; }
                PlaceSign(l, streets);
            }
        }

        // In the open (a memorial in a park), the sign stands at the spot, facing the nearest street. For a building,
        // it stands on the sidewalk of the nearest named street, between the street and the building, facing the street.
        static void PlaceSign(Landmark l, RealStreets streets)
        {
            Vector3 street = default;
            float width = 8f;
            bool hasStreet = streets != null && streets.NearestStreet(l.position, 160f, out street, out width, out _);
            var spot = l.position;
            if (Run.CorruptionField.OpenGround(ref spot))
            {
                var toward = hasStreet ? l.position - street : Vector3.forward;
                toward.y = 0f;
                l.sign = spot;
                l.facing = toward.sqrMagnitude > 1f ? -toward.normalized : Vector3.back;
                l.hasSign = true;
                return;
            }
            if (!hasStreet) return;
            var inward = l.position - street;
            inward.y = 0f;
            if (inward.sqrMagnitude < 0.01f) return;
            inward.Normalize();
            for (float off = width * 0.5f + 2.5f; off <= width * 0.5f + 16f; off += 1.5f)
            {
                var at = street + inward * off;
                if (!Run.CorruptionField.OpenGround(ref at)) continue;
                l.sign = at;
                l.facing = -inward; // its front looks across the street
                l.hasSign = true;
                return;
            }
        }

        static bool Inside(Vector2 p, Vector2[] ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Length - 1; i < ring.Length; j = i++)
                if ((ring[i].y > p.y) != (ring[j].y > p.y) &&
                    p.x < (ring[j].x - ring[i].x) * (p.y - ring[i].y) / (ring[j].y - ring[i].y) + ring[i].x)
                    inside = !inside;
            return inside;
        }

        /// <summary>The landmark nearest a spot (world) whose name contains this text, or null.</summary>
        public Landmark Find(string name, Vector3 near, float within)
        {
            Landmark best = null;
            float bestD = within;
            foreach (var l in Landmarks)
            {
                if (l.name.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) continue;
                var d = l.position - near;
                d.y = 0f;
                if (d.magnitude <= bestD) { bestD = d.magnitude; best = l; }
            }
            return best;
        }

        // ---------- signs ----------

        void Update()
        {
            if (GameClock.UnscaledTime < nextSigns || Landmarks.Count == 0) return;
            nextSigns = GameClock.UnscaledTime + 0.25f;
            var cam = Camera.main;
            if (cam == null) return;
            var focus = cam.transform.position;
            nearby.Clear();
            for (int i = 0; i < Landmarks.Count; i++)
            {
                if (!Landmarks[i].hasSign) continue;
                var d = Landmarks[i].sign - focus;
                d.y = 0f;
                if (d.sqrMagnitude < SignReach * SignReach) nearby.Add((d.sqrMagnitude, i));
            }
            nearby.Sort((x, y) => x.d.CompareTo(y.d));
            if (nearby.Count > MaxSigns) nearby.RemoveRange(MaxSigns, nearby.Count - MaxSigns);

            var wanted = new HashSet<int>();
            foreach (var n in nearby) wanted.Add(n.i);
            var free = new List<Sign>();
            foreach (var s in signs)
            {
                if (s.landmark >= 0 && wanted.Contains(s.landmark)) wanted.Remove(s.landmark);
                else free.Add(s);
            }
            foreach (int i in wanted)
            {
                Sign sign;
                if (free.Count > 0) { sign = free[free.Count - 1]; free.RemoveAt(free.Count - 1); }
                else { sign = NewSign(); signs.Add(sign); }
                Place(sign, i);
            }
            foreach (var s in free) { s.landmark = -1; s.root.SetActive(false); }
            int shown = 0;
            foreach (var s in signs) if (s.landmark >= 0) shown++;
            SignsShown = shown;
        }

        /// <summary>For tests and screenshots: the standing sign of this landmark, if it's up.</summary>
        public bool SignUp(Landmark l)
        {
            int index = Landmarks.IndexOf(l);
            foreach (var s in signs) if (s.landmark == index && s.root.activeSelf) return true;
            return false;
        }

        /// <summary>For tests and screenshots: put up the signs near this spot now, rather than within a quarter second.</summary>
        public void Refresh() { nextSigns = 0f; Update(); }

        // A monument sign: two posts and a wide dark panel with the name on both faces, a gold rail along its top.
        void Place(Sign sign, int index)
        {
            var l = Landmarks[index];
            float width = GameFonts.Ems(l.name) * 0.42f + 0.9f;
            sign.root.transform.SetPositionAndRotation(l.sign, Quaternion.LookRotation(-l.facing, Vector3.up));
            sign.plate.localScale = new Vector3(width, 0.78f, 0.12f);
            sign.trim.localScale = new Vector3(width + 0.12f, 0.06f, 0.16f);
            sign.postA.localPosition = new Vector3(-(width * 0.5f - 0.3f), 0.68f, 0f);
            sign.postB.localPosition = new Vector3(width * 0.5f - 0.3f, 0.68f, 0f);
            GameFonts.Set(sign.front, l.name);
            GameFonts.Set(sign.back, l.name);
            sign.landmark = index;
            sign.root.SetActive(true);
        }

        Sign NewSign()
        {
            if (unitDark == null)
            {
                var dark = new MeshKit();
                dark.Box(Vector3.zero, Vector3.one, new Color(0.012f, 0.05f, 0.032f));
                unitDark = dark.ToMesh("Landmark sign panel");
                var gold = new MeshKit();
                gold.Box(Vector3.zero, Vector3.one, new Color(1f, 0.78f, 0.25f) * 1.6f);
                unitGold = gold.ToMesh("Landmark sign rail");
            }
            var sign = new Sign { root = new GameObject("Landmark sign") };
            sign.root.transform.SetParent(transform, false);
            sign.plate = Part("Panel", sign.root.transform, unitDark, new Vector3(0f, 1.75f, 0f));
            sign.trim = Part("Rail", sign.root.transform, unitGold, new Vector3(0f, 2.17f, 0f));
            sign.postA = Part("Post", sign.root.transform, unitDark, Vector3.zero);
            sign.postB = Part("Post", sign.root.transform, unitDark, Vector3.zero);
            sign.postA.localScale = sign.postB.localScale = new Vector3(0.14f, 1.36f, 0.14f);
            var color = new Color(1f, 0.95f, 0.82f);
            // The front faces the street (the sign's back, -Z, is toward the landmark): text on both faces.
            sign.front = InteriorBuilder.Label(sign.root.transform, "", new Vector3(0f, 1.75f, -0.07f), Quaternion.identity, 0.42f, color, TextAnchor.MiddleCenter);
            sign.back = InteriorBuilder.Label(sign.root.transform, "", new Vector3(0f, 1.75f, 0.07f), Quaternion.Euler(0f, 180f, 0f), 0.42f, color, TextAnchor.MiddleCenter);
            return sign;
        }

        Transform Part(string name, Transform parent, Mesh mesh, Vector3 at)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = at;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = glow;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }
    }
}
