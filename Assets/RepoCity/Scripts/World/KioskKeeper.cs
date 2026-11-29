using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A kiosk's keeper (the Nov 24 second batch): a code character like Repo Man and Contribution Man, in a colour of
    /// their own, with a name and a line of work. They go about the kiosk, to the shelves, the screen on the back wall,
    /// the desk and now and then the counter, doing that work there; when Repo Man walks up to the counter they come to
    /// it and face him, and stay while he's there. The kiosk's floor is theirs: they never leave it.
    /// </summary>
    public class KioskKeeper : MonoBehaviour
    {
        /// <summary>How fast they walk and turn (metres and degrees a second).</summary>
        public const float WalkSpeed = 1.1f, TurnSpeed = 300f;

        public string Name { get; private set; }
        /// <summary>What they do, in a few words (the kiosk's line of work).</summary>
        public string Role { get; private set; }
        public CodeCharacter Character { get; private set; }
        /// <summary>At (or on the way to) the counter for Repo Man, who's near it.</summary>
        public bool Attending { get; private set; }
        /// <summary>For tests: where they are or are headed (0 the counter, 1 the shelves, 2 the screen, 3 the desk), whether
        /// they've got there, and how many places they've worked at so far.</summary>
        public int Station => station;
        public bool Arrived => arrived;
        public int Visits { get; private set; }

        Kiosk kiosk;
        Transform player;
        int station = -1;
        float until;
        bool arrived;

        // Where they work, in the kiosk's own frame (the floor's middle at the origin, the counter toward +Z), which way
        // they face there (degrees about the up axis), and what they do: at the counter they wait; at the shelves they
        // sort; at the screen they read; at the desk they patch.
        static readonly Vector3[] Stations =
        {
            new Vector3(0f, 0.08f, 0.5f), new Vector3(-1.0f, 0.08f, -0.55f), new Vector3(0.35f, 0.08f, -0.62f), new Vector3(0.62f, 0.08f, -0.25f),
        };
        static readonly float[] Yaws = { 0f, 180f, 180f, 90f };
        // STREAKFALL's: in front of its cabinet (back left) in place of the shelves.
        static readonly Vector3[] ArcadeStations =
        {
            new Vector3(0f, 0.08f, 0.5f), new Vector3(-0.95f, 0.08f, 0.38f), new Vector3(0.45f, 0.08f, -0.62f), new Vector3(0.62f, 0.08f, -0.25f),
        };
        Vector3[] stations = Stations;
        static readonly CodeCharacter.Action[] Work =
        {
            CodeCharacter.Action.Listen, CodeCharacter.Action.Interact, CodeCharacter.Action.Listen, CodeCharacter.Action.FixBug,
        };

        /// <summary>A keeper for this kiosk: <paramref name="name"/>, who does <paramref name="role"/>, in <paramref name="color"/>.</summary>
        public static KioskKeeper Create(Kiosk kiosk, RepoCityGame game, string name, string role, Color color)
        {
            var go = new GameObject($"{name}, {role}");
            go.transform.SetParent(kiosk.transform, false);
            go.transform.localPosition = Stations[2];
            go.transform.localRotation = Quaternion.Euler(0f, Yaws[2], 0f);
            var keeper = go.AddComponent<KioskKeeper>();
            keeper.kiosk = kiosk;
            if (kiosk.Arcade) keeper.stations = ArcadeStations;
            keeper.Name = name;
            keeper.Role = role;
            keeper.Character = game.SpawnCharacter(go.transform, color);
            if (keeper.Character != null)
            {
                // Only while it's in view (four of them on the plaza): no animating or skinning off screen.
                if (keeper.Character.Animator != null) keeper.Character.Animator.cullingMode = AnimatorCullingMode.CullCompletely;
                if (keeper.Character.Body != null) keeper.Character.Body.updateWhenOffscreen = false;
            }
            keeper.player = game.Player != null ? game.Player.transform : null;
            kiosk.SetKeeper(keeper);
            return keeper;
        }

        AudioSource voice;

        /// <summary>Says a line in their own voice, if it's recorded (Resources/Voice, as his are); a line already playing stops.</summary>
        public void Speak(string id, string text)
        {
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false;
                voice.spatialBlend = 0f;
                voice.volume = CommBox.VoiceVolume;
            }
            voice.Stop();
            speakEnds = 0f;
            var key = VoiceLines.KeyFor(id, text);
            LastId = id;
            LastBy = Name;
            LastKey = key ?? "";
            LastFrame = Time.frameCount;
            var clip = VoiceLines.Load(key);
            if (clip == null) return;
            voice.clip = clip;
            voice.Play();
            speakEnds = Time.time + clip.length;
        }

        /// <summary>Talking now (a recording playing); and whether any keeper is (his comm box ducks the music under them too).</summary>
        public bool Speaking => voice != null && (CommBox.GameTimeVoices ? speakEnds > Time.time : voice.isPlaying);
        float speakEnds;
        /// <summary>For the trailer's shot log: the last line a keeper began, whose, its recording, and its frame.</summary>
        public static string LastId = "", LastBy = "", LastKey = "";
        public static int LastFrame = -1;
        /// <summary>For tests: standing at the counter (arrived at its station).</summary>
        public bool AtCounter => station == 0 && arrived;
        public static bool AnySpeaking
        {
            get
            {
                foreach (var k in all) if (k != null && k.Speaking) return true;
                return false;
            }
        }
        static readonly System.Collections.Generic.List<KioskKeeper> all = new System.Collections.Generic.List<KioskKeeper>();
        void Awake() => all.Add(this);
        void OnDestroy() => all.Remove(this);
        public void Hush() { if (voice != null) voice.Stop(); speakEnds = 0f; }

        void OnEnable()
        {
            station = -1;
            Attending = false;
        }

        void Update()
        {
            if (player == null || kiosk == null) return;
            bool near = kiosk.Open && Near(player.position);
            if (near != Attending)
            {
                Attending = near;
                if (near) GoTo(0);
                else until = 0f; // back to work
                // At the counter for him: always animated and skinned (off screen they're culled, and one never seen yet
                // wasn't drawn when the counter's view came to it); back to work, culled again.
                if (Character != null)
                {
                    if (Character.Animator != null) Character.Animator.cullingMode = near ? AnimatorCullingMode.AlwaysAnimate : AnimatorCullingMode.CullCompletely;
                    if (Character.Body != null) Character.Body.updateWhenOffscreen = near;
                }
            }
            if (station < 0 || (!Attending && arrived && Time.time >= until)) GoTo(Pick());
            Step();
        }

        // Repo Man's close to the counter, in front of it.
        bool Near(Vector3 at)
        {
            var d = at - kiosk.Spot;
            d.y = 0f;
            return d.sqrMagnitude <= Kiosk.AttendRange * Kiosk.AttendRange && Vector3.Dot(at - kiosk.Front, kiosk.Facing) > -0.2f;
        }

        // The next place to work: another one, the counter less often.
        int Pick()
        {
            int next;
            do next = Random.value < 0.15f ? 0 : Random.Range(1, stations.Length);
            while (next == station);
            return next;
        }

        void GoTo(int next)
        {
            station = next;
            arrived = false;
        }

        /// <summary>
        /// Held at a spot of the kiosk's floor (its own frame), facing Repo Man: Vela at the counter's edge for the shift
        /// (the user's Nov 26 amendments). She steps there and stays, not working; null lets her go back to her rounds.
        /// </summary>
        public Vector3? PoseAt
        {
            get => poseAt;
            set
            {
                poseAt = value;
                arrived = false;
                facing = false;
                if (value.HasValue) Character?.StopAction(); // (called from her work: she stands as she comes)
            }
        }
        Vector3? poseAt;
        bool facing;
        /// <summary>Standing on her posed spot.</summary>
        public bool Posed => poseAt.HasValue && arrived;
        /// <summary>On her posed spot, turned to Repo Man and standing still (no work of hers left playing, her walk
        /// stopped): her shoulders are where they'll stay, so the shift's hands can be aimed from them.</summary>
        public bool PoseSettled => Posed && facing && (Character == null || (Character.Standing && Character.Speed == 0f));

        void Step()
        {
            var t = transform;
            if (poseAt.HasValue)
            {
                var to0 = poseAt.Value - t.localPosition;
                to0.y = 0f;
                float dist0 = to0.magnitude;
                if (!arrived && dist0 > 0.02f)
                {
                    t.localPosition += to0 / dist0 * Mathf.Min(dist0, WalkSpeed * Time.deltaTime);
                    Character?.SetMotion(WalkSpeed * 0.6f, true);
                }
                else
                {
                    arrived = true;
                    t.localPosition = poseAt.Value;
                    Character?.Settle(0f); // (stood still: no walk cycle left running)
                }
                if (player != null)
                {
                    var at0 = t.parent.InverseTransformPoint(player.position) - t.localPosition;
                    float yaw0 = Mathf.Atan2(at0.x, at0.z) * Mathf.Rad2Deg;
                    Face(yaw0);
                    facing = Mathf.Abs(Mathf.DeltaAngle(t.localEulerAngles.y, yaw0)) < 1f;
                }
                else facing = true;
                return;
            }
            var target = stations[station];
            var to = target - t.localPosition;
            to.y = 0f;
            float dist = to.magnitude;
            if (!arrived && dist > 0.04f)
            {
                float step = Mathf.Min(dist, WalkSpeed * (Attending ? 1.7f : 1f) * Time.deltaTime); // (hurrying to the counter for him)
                t.localPosition += to / dist * step;
                Face(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg);
                Character?.SetMotion(WalkSpeed, true);
                return;
            }
            if (!arrived)
            {
                arrived = true;
                Visits++;
                t.localPosition = target;
                until = Time.time + Random.Range(3.5f, 7f);
                Character?.SetMotion(0f, true);
                if (station != 0 || !Attending) Character?.Play(Work[station]);
            }
            Character?.SetMotion(0f, true);
            // At the counter for him: face him. Anywhere else: face the work.
            if (Attending && station == 0)
            {
                var at = t.parent.InverseTransformPoint(player.position) - t.localPosition;
                Face(Mathf.Atan2(at.x, at.z) * Mathf.Rad2Deg);
            }
            else Face(Yaws[station]);
        }

        void Face(float yaw)
        {
            var t = transform;
            float now = t.localEulerAngles.y;
            t.localRotation = Quaternion.Euler(0f, Mathf.MoveTowardsAngle(now, yaw, TurnSpeed * Time.deltaTime), 0f);
        }
    }
}
