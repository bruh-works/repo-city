using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// For tests (the smoke test, the editor's camtest and the web build's ?camera): rides Repo Man's hoverboard along a
    /// route at cruise or boost, steering the way a player does (the camera turned toward where he's going, slowing for
    /// sharp turns), and records what the camera does every frame, measured after it has placed itself:
    /// - its distance from him, and the biggest change in that distance from one frame to the next (a pop in or out);
    /// - frames where a wall stands between the camera and him (it's behind a wall, or inside a building);
    /// - frames where its near plane touches a wall or the ground (the picture shows the inside of a wall);
    /// - frame times.
    /// </summary>
    public static class CameraRide
    {
        /// <summary>A change in the camera's distance this big in one frame counts as a pop.</summary>
        public const float PopMeters = 1f;
        /// <summary>Stepping on or off at a standstill, the camera moving this far in one frame is a snap.</summary>
        public const float SnapMeters = 1.5f;
        /// <summary>For the editor's camslow test: hold each riding frame up to this many ms longer, a different amount
        /// each frame, as on a busy machine (0: as fast as it runs). Not for the web build (it can't sleep).</summary>
        public static int PadFrameMs;
        static readonly System.Random padRandom = new System.Random(35014);

        public class Result
        {
            public string name;
            public bool done;
            public int frames, pops, crashPops, hitchPops, blocked, behindWall, inside, clipped, unstuck;
            /// <summary>Stepping on and off: the biggest move of the camera in one frame, snaps, and whether the walking
            /// camera had it back afterwards (and at what distance).</summary>
            public float onJump, offJump, walkDistance, stepWorstMs;
            public int snaps, stallSnaps;
            public bool handedBack = true;
            public float meters, maxJump, minDistance = float.MaxValue, sumDistance, topSpeed;
            /// <summary>The biggest move's moment and the wall guard's last frames before it (when it's over 0.7 m).</summary>
            public string maxJumpTrace;
            public readonly List<float> times = new List<float>();
            /// <summary>What held the camera in (a wall check from his focus hits it, nearer than the camera's distance), by name.</summary>
            public readonly Dictionary<string, int> heldBy = new Dictionary<string, int>();
            /// <summary>The first few pops: when, how fast he was going, and the distance before and after.</summary>
            public readonly List<string> popLog = new List<string>();
            /// <summary>The first few frames behind a wall: what was in the way, and whether his focus was inside something.</summary>
            public readonly List<string> blockLog = new List<string>();

            public string HeldBy()
            {
                var list = new List<KeyValuePair<string, int>>(heldBy);
                list.Sort((a, b) => b.Value.CompareTo(a.Value));
                var parts = new List<string>();
                for (int i = 0; i < list.Count && i < 4; i++) parts.Add($"{list[i].Key} ({list[i].Value})");
                return string.Join(", ", parts);
            }

            public float MeanDistance => frames > 0 ? sumDistance / frames : 0f;
            /// <summary>No pops, never inside anything, its near plane never in a wall, never behind a wall it couldn't see over.</summary>
            public bool Clean => frames > 0 && pops == 0 && behindWall == 0 && inside == 0 && clipped == 0 && snaps == 0 && handedBack;

            public float Fps
            {
                get
                {
                    float total = 0f;
                    foreach (var t in times) total += t;
                    return times.Count / Mathf.Max(total, 0.001f);
                }
            }

            public float Percentile(float p)
            {
                if (times.Count == 0) return 0f;
                var sorted = new List<float>(times);
                sorted.Sort();
                return sorted[Mathf.Clamp((int)(sorted.Count * p), 0, sorted.Count - 1)];
            }

            public override string ToString() =>
                $"{name}: {meters:0} m in {frames} frames, top speed {topSpeed:0} m/s; camera {MeanDistance:0.0} m behind on average " +
                $"(closest {(frames > 0 ? minDistance : 0f):0.0}); {pops} pops over {PopMeters:0} m riding (biggest {maxJump:0.00} m)" +
                (crashPops > 0 ? $" and {crashPops} as the board hit a wall" : "") +
                (hitchPops > 0 ? $" and {hitchPops} on stalled frames (over 100 ms)" : "") + ", " +
                $"{inside} frames inside something, {clipped} with its near plane in a wall, {behindWall} behind a wall " +
                $"({blocked} with something low, like a kiosk roof, briefly between); {Fps:0} fps, p95 {Percentile(0.95f) * 1000f:0} ms" +
                (unstuck > 0 ? $"; got stuck {unstuck}x" : "") + (heldBy.Count > 0 ? $"; held in by: {HeldBy()}" : "") +
                (popLog.Count > 0 ? $"; pops: {string.Join(", ", popLog)}" : "") +
                (!string.IsNullOrEmpty(maxJumpTrace) ? $"; biggest move: {maxJumpTrace}" : "") +
                (blockLog.Count > 0 ? $"; behind: {string.Join(", ", blockLog)}" : "") +
                $"; stepping on and off it moves at most {onJump:0.00} and {offJump:0.00} m a frame ({snaps} snaps" +
                (stallSnaps > 0 ? $", {stallSnaps} more on stalled frames, the longest {stepWorstMs:0} ms" : "") + "), " +
                (handedBack ? $"then the walking camera has it back at {walkDistance:0.0} m" : "and the walking camera does NOT get it back");

            public string Json() => string.Format(CultureInfo.InvariantCulture,
                "{{\"name\":\"{0}\",\"meters\":{1:0},\"frames\":{2},\"topSpeed\":{3:0.0},\"meanDistance\":{4:0.00},\"minDistance\":{5:0.00},\"pops\":{6},\"maxJump\":{7:0.00}," +
                "\"inside\":{8},\"clipped\":{9},\"behindWall\":{10},\"lowBetween\":{11},\"fps\":{12:0.0},\"p95ms\":{13:0.0},\"worstMs\":{14:0.0},\"unstuck\":{15},\"clean\":{16},\"crashPops\":{17}," +
                "\"onJump\":{18:0.00},\"offJump\":{19:0.00},\"snaps\":{20},\"handedBack\":{21},\"walkDistance\":{22:0.0},\"stallSnaps\":{23},\"stepWorstMs\":{24:0}}}",
                name, meters, frames, topSpeed, MeanDistance, frames > 0 ? minDistance : 0f, pops, maxJump, inside, clipped, behindWall, blocked, Fps,
                Percentile(0.95f) * 1000f, Percentile(1f) * 1000f, unstuck, Clean ? "true" : "false", crashPops,
                onJump, offJump, snaps, handedBack ? "true" : "false", walkDistance, stallSnaps, stepWorstMs);
        }

        /// <summary>Rides the route (world points along streets), then steps off the board. Sets <c>r.done</c> at the end.</summary>
        public static IEnumerator Ride(PlayerController player, List<Vector3> route, bool boost, Result r, float maxSeconds = 40f, string shotOnPop = null)
        {
            var cam = Camera.main;
            var rig = cam != null ? cam.GetComponent<ThirdPersonCamera>() : null;
            if (rig == null || player == null || route == null || route.Count < 2) { r.done = true; yield break; }
            int own = LayerMask.NameToLayer("Repo Man");
            int mask = own >= 0 ? ~(1 << own) : ~0; // everything but Repo Man (casts from inside him don't see him anyway)
            // Facing where he'll steer first (the point 12 m along), as a player would start out.
            var heading = Flat(Carrot(route, 1, route[0], 12f) - route[0]);
            if (heading.sqrMagnitude < 0.01f) heading = Flat(route[1] - route[0]);
            player.Teleport(route[0] + Vector3.up * 0.1f, Quaternion.LookRotation(heading));
            player.SetRiding(true);
            rig.SetYaw(Quaternion.LookRotation(heading).eulerAngles.y);
            player.TestDriving = true;
            player.TestBoost = boost;
            player.TestMove = Vector2.up;
            var endOfFrame = new WaitForEndOfFrame();
            player.TestMove = Vector2.zero;
            // Stepping on, at a standstill: the blend onto the board camera, watched frame by frame.
            yield return endOfFrame;
            var before = cam.transform.position;
            for (float t = 0f; t < 0.8f; t += GameClock.UnscaledDelta)
            {
                yield return endOfFrame;
                float jump = (cam.transform.position - before).magnitude;
                bool stall = GameClock.UnscaledDelta > 0.1f; // the machine stalled: the blend jumps with it
                r.stepWorstMs = Mathf.Max(r.stepWorstMs, GameClock.UnscaledDelta * 1000f);
                if (!stall) r.onJump = Mathf.Max(r.onJump, jump);
                if (jump > SnapMeters) { if (stall) r.stallSnaps++; else r.snaps++; }
                before = cam.transform.position;
            }

            int next = 1;
            float lastDistance = -1f, stuckFor = 0f, speed = 0f, t0 = Time.realtimeSinceStartup, scrapedAt = -10f;
            bool shotTaken = false;
            var body = player.GetComponent<CharacterController>();
            var last = player.transform.position;
            while (next < route.Count && Time.realtimeSinceStartup - t0 < maxSeconds)
            {
                var p = player.transform.position;
                // Past the points already reached, then aim at a point about 12 m further along (smoother through corners).
                while (next < route.Count - 1 && Flat(route[next] - p).magnitude < 6f) next++;
                if (next == route.Count - 1 && Flat(route[next] - p).magnitude < 6f) break;
                var aim = Carrot(route, next, p, 12f);
                var to = Flat(aim - p);
                float dt = Mathf.Max(GameClock.UnscaledDelta, 0.001f);
                float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                rig.SetYaw(Mathf.MoveTowardsAngle(rig.Yaw, wantYaw, 220f * dt));
                // Slow down for a sharp turn ahead, as a player would: soon enough to brake to a speed it can turn at.
                float turn = next + 1 < route.Count ? Vector3.Angle(Flat(route[next] - p), Flat(route[next + 1] - route[next])) : 0f;
                float top = boost ? player.boostSpeed : player.boardSpeed;
                float turnSpeed = Mathf.Lerp(top, 11f, Mathf.Clamp01((turn - 20f) / 70f));
                float brakeFrom = (speed * speed - turnSpeed * turnSpeed) / (2f * player.boardBrake) + 6f;
                float throttle = Flat(route[next] - p).magnitude < brakeFrom ? turnSpeed / top : 1f;
                var local = Quaternion.Euler(0f, -rig.Yaw, 0f) * to.normalized;
                player.TestMove = new Vector2(local.x, local.z) * Mathf.Max(0.3f, throttle);

                yield return endOfFrame;
                if (PadFrameMs > 0 && Application.platform != RuntimePlatform.WebGLPlayer) System.Threading.Thread.Sleep(padRandom.Next(PadFrameMs + 1));

                var board = BoardCamera.Active;
                var focus = board != null && board.Engaged ? board.Focus : rig.Focus;
                var at = cam.transform.position;
                float distance = (at - focus).magnitude;
                var moved = player.transform.position - last;
                moved.y = 0f;
                last = player.transform.position;
                // A blocked board (into a wall at a corner): put him a little further along, as a player would steer out.
                stuckFor = moved.magnitude / dt < 2f ? stuckFor + dt : 0f;
                if (stuckFor > 1.2f && next < route.Count)
                {
                    r.unstuck++;
                    stuckFor = 0f;
                    var ahead = route[Mathf.Min(next, route.Count - 1)];
                    player.Teleport(ahead + Vector3.up * 0.1f, Quaternion.LookRotation(to.sqrMagnitude > 0.01f ? to : Vector3.forward));
                    rig.SetYaw(wantYaw);
                    lastDistance = -1f;
                    last = player.transform.position;
                    continue;
                }
                // Scraping or slamming into a wall: the board stops dead and the camera has to make room. Pops then are
                // the crash's, counted apart.
                if (body != null && (body.collisionFlags & CollisionFlags.Sides) != 0) scrapedAt = Time.realtimeSinceStartup;
                bool crashing = Time.realtimeSinceStartup - scrapedAt < 0.5f;
                // A stalled frame (the machine busy): everything moves a lot in it, the camera too.
                bool stalled = GameClock.UnscaledDelta > 0.1f;
                r.frames++;
                r.times.Add(GameClock.UnscaledDelta);
                // camtest: one shot of the ride under way, to look at the framing.
                if (shotOnPop != null && !shotTaken && Time.realtimeSinceStartup - t0 > 4f && speed > 15f && !crashing)
                {
                    shotTaken = true;
                    ScreenCapture.CaptureScreenshot($"{shotOnPop}-riding.png");
                }
                r.meters += moved.magnitude;
                speed = moved.magnitude / Mathf.Max(Time.deltaTime, 0.0001f);
                r.topSpeed = Mathf.Max(r.topSpeed, speed);
                r.sumDistance += distance;
                r.minDistance = Mathf.Min(r.minDistance, distance);
                if (lastDistance >= 0f)
                {
                    float jump = Mathf.Abs(distance - lastDistance);
                    if (!crashing && !stalled && jump > r.maxJump)
                    {
                        r.maxJump = jump;
                        // The biggest move of the ride, with what the wall guard did around it, once it's worth a look.
                        if (jump > 0.7f && board != null && board.Engaged)
                        {
                            var pp = player.transform.position - RealCity.Origin;
                            r.maxJumpTrace = $"{Time.realtimeSinceStartup - t0:0.0} s at {speed:0} m/s, {lastDistance:0.0} to {distance:0.0} m, " +
                                             $"{GameClock.UnscaledDelta * 1000f:0} ms frame, at {pp.x:0},{pp.z:0}: {board.GuardTrace()}";
                        }
                    }
                    if (jump > PopMeters && crashing) r.crashPops++;
                    else if (jump > PopMeters && stalled) r.hitchPops++;
                    else if (jump > PopMeters)
                    {
                        r.pops++;
                        if (r.popLog.Count < 6)
                        {
                            var pp = player.transform.position - RealCity.Origin;
                            string why = board != null && board.Engaged
                                ? $"board camera, speed {board.Speed01:0.00}" + (r.popLog.Count < 2 ? $"; guard: {board.GuardTrace()}" : "")
                                : rig.Constraint + (rig.Constraint == "wall" && rig.WallHit != null ? $", hit {rig.WallHit.name} {rig.WallPoint.y - player.transform.position.y:0.0} m up" : "");
                            r.popLog.Add($"{Time.realtimeSinceStartup - t0:0.0} s at {speed:0} m/s, {lastDistance:0.0} to {distance:0.0} m " +
                                         $"({why}, turning {rig.YawRate:0}/s, {GameClock.UnscaledDelta * 1000f:0} ms frame, at {pp.x:0},{pp.z:0})");
                            if (shotOnPop != null && r.popLog.Count <= 2) ScreenCapture.CaptureScreenshot($"{shotOnPop}-{r.popLog.Count}.png");
                        }
                    }
                }
                lastDistance = distance;
                // Something between it and him: low (it could see over it from 1.5 m higher), or a wall.
                if (Physics.Linecast(focus, at, out var block, mask, QueryTriggerInteraction.Ignore))
                {
                    var up = Vector3.up * 1.5f;
                    if (Physics.Linecast(focus + up, at + up, mask, QueryTriggerInteraction.Ignore))
                    {
                        r.behindWall++;
                        if (r.blockLog.Count < 4)
                            r.blockLog.Add($"{block.collider.name} {block.distance:0.0} of {distance:0.0} m, {block.point.y - player.transform.position.y:0.0} m up");
                    }
                    else r.blocked++;
                }
                // The camera itself in something (touching a wall, a roof or the ground).
                if (Physics.CheckSphere(at, 0.05f, mask, QueryTriggerInteraction.Ignore)) r.inside++;
                // What's holding it in: the first thing a thin check from his focus back past the camera meets.
                if (Physics.SphereCast(focus, 0.3f, (at - focus).normalized, out var hit, distance + 0.6f, mask, QueryTriggerInteraction.Ignore) && hit.distance < distance + 0.5f)
                {
                    var c = hit.collider;
                    string key = c.transform.parent != null ? $"{c.transform.parent.name}/{c.name}" : c.name;
                    r.heldBy[key] = r.heldBy.TryGetValue(key, out int n) ? n + 1 : 1;
                }
                if (NearPlaneTouches(cam, mask)) r.clipped++;
            }
            // Stepping off: brake to a stop, step off, watch the blend back to the walking camera.
            player.TestMove = Vector2.zero;
            player.TestBoost = false;
            for (float t = 0f; t < 3f; t += GameClock.UnscaledDelta)
            {
                yield return endOfFrame;
                var m = player.transform.position - last;
                m.y = 0f;
                last = player.transform.position;
                if (m.magnitude / Mathf.Max(Time.deltaTime, 0.0001f) < 0.5f) break;
            }
            player.SetRiding(false);
            yield return endOfFrame;
            var prev = cam.transform.position;
            for (float t = 0f; t < 1f; t += GameClock.UnscaledDelta)
            {
                yield return endOfFrame;
                float jump = (cam.transform.position - prev).magnitude;
                bool stall = GameClock.UnscaledDelta > 0.1f;
                r.stepWorstMs = Mathf.Max(r.stepWorstMs, GameClock.UnscaledDelta * 1000f);
                if (!stall) r.offJump = Mathf.Max(r.offJump, jump);
                if (jump > SnapMeters) { if (stall) r.stallSnaps++; else r.snaps++; }
                prev = cam.transform.position;
            }
            var after = BoardCamera.Active;
            r.handedBack = rig.Output == null && (after == null || !after.Engaged) && rig.enabled;
            r.walkDistance = (cam.transform.position - rig.Focus).magnitude;
            player.TestDriving = false;
            player.TestMove = Vector2.zero;
            r.done = true;
        }

        /// <summary>Repo City: most of the way around a ring road (the third from the center), a point every 4°.</summary>
        public static List<Vector3> HubRoute(CityLayout layout, float degrees = 200f)
        {
            var route = new List<Vector3>();
            if (layout == null || layout.rings.Count == 0) return route;
            float r = layout.rings[Mathf.Min(2, layout.rings.Count - 1)].RoadCenter;
            for (float a = 0f; a <= degrees; a += 4f)
            {
                float rad = (a + 20f) * Mathf.Deg2Rad;
                route.Add(new Vector3(Mathf.Cos(rad) * r, 0f, Mathf.Sin(rad) * r));
            }
            return route;
        }

        /// <summary>
        /// A real city: along its streets (the Overwriters' street graph) from near <paramref name="from"/> to the repo
        /// tower door nearest 450 m away, between 300 and 650 m. Empty if there's none.
        /// </summary>
        public static List<Vector3> CityRoute(RealCity real, Vector3 from, out CityDoors.Door to)
        {
            var route = new List<Vector3>();
            to = default;
            if (real == null || real.Roads == null || real.Doors.Count == 0) return route;
            float best = float.MaxValue;
            bool found = false;
            foreach (var d in real.Doors)
            {
                float dist = Flat(d.position - from).magnitude;
                if (dist < 300f || dist > 650f || Mathf.Abs(dist - 450f) >= best) continue;
                best = Mathf.Abs(dist - 450f);
                to = d;
                found = true;
            }
            if (!found) return route;
            var graph = new Run.StreetGraph(real.Roads, RealCity.Origin, from, 900f);
            graph.Route(from, to.position, route);
            return route;
        }

        /// <summary>Whether the camera's near plane cuts into something (a wall, a roof, the ground).</summary>
        public static bool NearPlaneTouches(Camera cam, int mask)
        {
            float near = cam.nearClipPlane;
            float halfH = near * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            var t = cam.transform;
            return Physics.CheckBox(t.position + t.forward * near, new Vector3(halfH * cam.aspect, halfH, 0.01f), t.rotation, mask, QueryTriggerInteraction.Ignore);
        }

        // A point about <paramref name="ahead"/> m further along the route from the next point's segment.
        static Vector3 Carrot(List<Vector3> route, int next, Vector3 from, float ahead)
        {
            float left = ahead - Flat(route[next] - from).magnitude;
            int i = next;
            while (left > 0f && i + 1 < route.Count)
            {
                float seg = Flat(route[i + 1] - route[i]).magnitude;
                if (seg >= left) return route[i] + (route[i + 1] - route[i]) * (left / Mathf.Max(seg, 0.001f));
                left -= seg;
                i++;
            }
            return route[i];
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
