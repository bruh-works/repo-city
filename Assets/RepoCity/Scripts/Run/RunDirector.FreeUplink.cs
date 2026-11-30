using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RepoCity.Run
{
    // A way home from free roam (the Nov 26 evening playtest, item 4: the only way home was a tower's map table). On a trip or
    // a lead, hold U (the D-pad's up) and Contribution Man opens a gold ring on open street 25 to 40 m away, with the gold
    // marker and a waypoint to it. In it, hold Shift: the SHIFT bar fills in 3 seconds, with no countdown and nothing to
    // reject it, and he's home (the visit ends as from a table). Calling again while it's open points to it; it closes if he
    // walks 150 m from it, and he can call another. Not on a run: runs keep their own uplinks. (The pause menu's Return to
    // Repo City works in free roam too: RepoCityGame.)
    public partial class RunDirector
    {
        /// <summary>How long U is held to call it, and how long Shift fills its bar (seconds); how near and far from him it
        /// opens, and how far from it he walks before it closes (metres).</summary>
        public const float FreeCallHold = 0.4f, FreeFillSeconds = 3f, FreeNear = 25f, FreeFar = 40f, FreeDrop = 150f;
        /// <summary>For tests: the free-roam uplink's open, where, and how full its bar is (0..1).</summary>
        public bool FreeUplinkOpen => freeMarker != null;
        public Vector3 FreeUplinkAt => freeAt;
        public float FreeUplinkFill => freeFill / FreeFillSeconds;
        /// <summary>For tests: call it, as U held long enough does.</summary>
        public void TestCallUplink() => testCall = true;
        /// <summary>For tests: Shift held in the free-roam ring (as TestHold is a run's).</summary>
        public static bool TestFreeHold;

        GameObject freeMarker;
        Vector3 freeAt;
        float callHeld, freeFill;
        bool called, testCall, freeHome;

        // Each frame, after a run's extraction (whose prompt, bar and Shift it takes over in free roam).
        void UpdateFreeUplink()
        {
            var player = game.Player;
            bool roam = game.Started && game.InRealCity && !Session.InRun && player != null;
            if (!roam)
            {
                if (freeMarker != null) CloseFreeUplink();
                freeHome = called = testCall = false;
                callHeld = 0f;
                return;
            }
            if (freeHome) return;
            bool free = !game.Busy && !game.Paused && !game.Inside && !CounterOpen && !player.Frozen;
            bool mapOpen = game.Map != null && game.Map.IsOpen; // (a U typed in the map's search box isn't a call)
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            bool u = !mapOpen && ((kb != null && kb.uKey.isPressed) || (pad != null && pad.dpad.up.isPressed));
            if (free && testCall) { testCall = false; CallUplink(); }
            if (free && u)
            {
                callHeld += GameClock.UnscaledDelta;
                if (!called && callHeld >= FreeCallHold) { called = true; CallUplink(); }
            }
            else { callHeld = 0f; called = false; }
            if (freeMarker == null) return;
            var me = player.transform.position;
            if (Flat(me - freeAt) > FreeDrop) { CloseFreeUplink(); return; } // (he's walked off: he can call another)
            float pulse = 1f + 0.06f * Mathf.Sin(Time.time * (freeFill > 0f ? 9f : 3f));
            freeMarker.transform.localScale = new Vector3(pulse, 1f, pulse);
            if (!free || Flat(me - freeAt) > Radius || Mathf.Abs(me.y - freeAt.y) > 3f) return;
            // In its ring: Shift and RT fill the bar (no sprint, no boost here), and letting go keeps what's filled.
            InRing = true;
            player.ShiftTaken = true;
            bool held = TestFreeHold || (!mapOpen && ShiftKeyHeld());
            if (held) freeFill = Mathf.Min(FreeFillSeconds, freeFill + Time.deltaTime);
            ShiftDown = held;
            ShiftBarShown = true;
            ShiftBarFill = freeFill / FreeFillSeconds;
            ShiftBarFull = freeFill >= FreeFillSeconds;
            ShiftBarSeconds = -1;
            Prompt = ShiftBarFull ? "Shifted. Home to Repo City" : $"Hold {Buttons.Shift}  Uplink home to Repo City";
            if (ShiftBarFull) { freeHome = true; StartCoroutine(FreeGoHome()); }
        }

        // The bar's full: its flash, the sting of coming home, then home (the plaza; the visit's end said as from a table).
        IEnumerator FreeGoHome()
        {
            game.Music?.Sting("home");
            for (float t = 0f; t < 0.5f; t += GameClock.UnscaledDelta) yield return null;
            yield return game.HomeFromRoam();
            CloseFreeUplink();
            freeHome = false;
        }

        // His uplink home: a gold ring on open street a short walk off (ahead of him if it can be), its marker and a waypoint;
        // or, open already, the way to it again.
        void CallUplink()
        {
            if (freeMarker != null)
            {
                game.SetWaypoint(freeAt, "Uplink home", -1, sticky: true);
                Speak("free.uplink.already", 3f);
                return;
            }
            var player = game.Player;
            if (!FreeSpot(player.transform.position, player.transform.forward, out freeAt)) freeAt = player.transform.position;
            freeFill = 0f;
            freeMarker = UplinkRing(freeAt, "Uplink home");
            game.SetWaypoint(freeAt, "Uplink home", -1, sticky: true);
            GameSounds.Play("toggle", 0.6f);
            Speak("free.uplink.open", 4f);
        }

        /// <summary>The free-roam uplink gone (home, too far off, or the visit's over), its waypoint with it.</summary>
        void CloseFreeUplink()
        {
            if (freeMarker != null) Destroy(freeMarker);
            freeMarker = null;
            freeFill = 0f;
            var wp = game.ActiveWaypoint;
            if (wp != null && wp.label == "Uplink home") game.ClearWaypoint();
        }

        // A plain uplink's ring and beam (as a run's: BuildExitMarker), in gold.
        GameObject UplinkRing(Vector3 at, string name)
        {
            var kit = new MeshKit();
            var glow = Gold.linear * 3f;
            const int segments = 28;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                var p = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * Radius;
                kit.Box(p + Vector3.up * 0.06f, new Vector3(Radius * 2f * Mathf.PI / segments * 0.8f, 0.12f, 0.22f),
                        Quaternion.LookRotation(new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a))), glow);
            }
            kit.Box(new Vector3(0f, 64f, 0f), new Vector3(0.3f, 120f, 0.3f), glow); // (from above head height: he's never hidden)
            var go = kit.Spawn(name, null, game.glowMaterial);
            go.transform.position = at;
            return go;
        }

        // Open street 25 to 40 m from him, ahead of him where it can be (12 to 70 m if there's none): points along the real
        // streets' centre lines with the whole ring clear of every building there and of anything solid round it.
        bool FreeSpot(Vector3 from, Vector3 facing, out Vector3 at)
        {
            at = from;
            var real = game.Real;
            if (real == null || real.Roads == null) return false;
            facing.y = 0f;
            facing = facing.sqrMagnitude > 0.01f ? facing.normalized : Vector3.forward;
            for (int pass = 0; pass < 2; pass++)
            {
                float near = pass == 0 ? FreeNear : 12f, far = pass == 0 ? FreeFar : 70f, best = float.MaxValue;
                bool found = false;
                foreach (var road in real.Roads)
                {
                    var pts = road.points;
                    for (int i = 0; i + 1 < pts.Length; i++)
                    {
                        var a = RealCity.Origin + new Vector3(pts[i].x, 0f, pts[i].y);
                        var b = RealCity.Origin + new Vector3(pts[i + 1].x, 0f, pts[i + 1].y);
                        int steps = Mathf.Max(1, Mathf.CeilToInt(Flat(b - a) / 3f));
                        for (int k = 0; k <= steps; k++)
                        {
                            var p = Vector3.Lerp(a, b, k / (float)steps);
                            var d = p - from;
                            d.y = 0f;
                            float dist = d.magnitude;
                            if (dist < near || dist > far) continue;
                            float score = Mathf.Abs(dist - (near + far) * 0.5f) * 0.2f - Vector3.Dot(d / dist, facing) * 4f;
                            if (score >= best || !OpenFor(p)) continue;
                            best = score;
                            at = p;
                            found = true;
                        }
                    }
                }
                if (found) return true;
            }
            return false;
        }

        // The ring's ground here is open: no building's outline over any of it, nothing solid in it at a person's height.
        bool OpenFor(Vector3 p)
        {
            var real = game.Real;
            for (int i = 0; i < 9; i++)
            {
                var q = i == 0 ? p : p + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * (Radius * 0.9f);
                if (real.InBuilding(q)) return false;
            }
            // (a capsule his size and the ring's middle wide, clear of the ground under it)
            const float r = 1.2f;
            foreach (var c in Physics.OverlapCapsule(p + Vector3.up * (r + 0.25f), p + Vector3.up * 1.9f, r, ~0, QueryTriggerInteraction.Ignore))
                if (game.Player == null || !c.transform.IsChildOf(game.Player.transform)) return false;
            return true;
        }
    }
}
