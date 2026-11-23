using System.Collections;
using System.Collections.Generic;
using RepoCity.Run;
using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// For the editor's simulation (simtest): takes Repo Man somewhere the way a player would, never teleporting. He rides
    /// the hoverboard along the streets' route (on foot when he's heavy, or for a short way), steps off near the end, and
    /// walks the last stretch off the street to the spot itself, steering through corners and slowing for sharp ones. The
    /// route starts and ends at street points in plain sight (not the nearest one behind a building), and the stretches
    /// on and off the street go around whatever's in the way on a 2 m grid of standing room (Walkability), as does any
    /// step of the route with something on its line (a kiosk on the road). He only ever steers at a point in plain sight,
    /// so he doesn't cut a corner into a wall. With no street near the spot that joins the rest, he goes along the
    /// streets to the nearest point and on over open ground (water is walkable ground here). If he stops getting closer,
    /// he steps back and finds a way around (or steps aside) a few times; if nothing frees him, the spot is out of reach
    /// from here, and the result says where he stuck and what was in the way.
    /// </summary>
    public static class RouteWalker
    {
        public class Result
        {
            public string name = "";
            public bool done, reached, routed;
            public float routeMeters, meters, seconds, leftOver;
            public int recoveries;
            public Vector3 stuckAt;
            /// <summary>What stood in his way where he stopped (the collider ahead), if anything.</summary>
            public string blocker = "";

            public override string ToString()
            {
                var at = stuckAt - RealCity.Origin;
                return reached
                    ? $"{name}: reached, {routeMeters:0} m route, {seconds:0} s{(recoveries > 0 ? $", {recoveries} times stuck and freed" : "")}"
                    : $"{name}: NOT reached ({(routed ? "routed" : "no street route")}, {routeMeters:0} m route, stopped {leftOver:0} m short at {at.x:0},{at.z:0} after {seconds:0} s, " +
                      $"{recoveries} tries to get free{(blocker.Length > 0 ? $", blocked by {blocker}" : "")})";
            }
        }

        /// <summary>Goes to <paramref name="target"/>; done when within <paramref name="reach"/> meters of it (or not).</summary>
        public static IEnumerator Go(PlayerController player, StreetGraph graph, Vector3 target, float reach, Result r, float maxSeconds = 150f)
        {
            var cam = Camera.main;
            var rig = cam != null ? cam.GetComponent<ThirdPersonCamera>() : null;
            if (rig == null || player == null) { r.done = true; yield break; }
            var from = player.transform.position;
            var route = Plan(graph, from, target, r);
            for (int i = 1; i < route.Count; i++) r.routeMeters += Flat(route[i] - route[i - 1]);
            // Time enough for a long way across the city (about 10 m/s on average, turns and stops included).
            maxSeconds = Mathf.Max(maxSeconds, 60f + r.routeMeters / 10f);

            player.TestDriving = true;
            player.TestBoost = false;
            bool board = !player.Heavy && player.boardAllowed && r.routeMeters > 80f, rides = board;
            player.SetRiding(board);
            int next = 1, triesHere = 0;
            float t0 = Time.time, stalled = 0f, best = float.MaxValue, boardAgain = float.MaxValue;
            var last = player.transform.position;
            while (Time.time - t0 < maxSeconds)
            {
                var p = player.transform.position;
                float dt = Mathf.Max(Time.deltaTime, 0.0001f);
                if (Flat(target - p) <= reach && Mathf.Abs(target.y - p.y) < 4f) { r.reached = true; break; }
                // Past the points already reached (wider on the board, once the one after is in plain sight: a way
                // around a corner keeps its corner).
                while (next < route.Count - 1 && (Flat(route[next] - p) < 1.8f || (board && Flat(route[next] - p) < 7f && Walkability.Clear(p, route[next + 1]))))
                {
                    next++;
                    best = float.MaxValue;
                    triesHere = 0;
                }
                // Off the board for the last stretch, as a player steps off by the door.
                if (board && (Flat(target - p) < 30f || (next == route.Count - 1 && Flat(route[next - 1] - p) < 10f)))
                {
                    player.SetRiding(false);
                    board = false;
                    boardAgain = float.MaxValue;
                }
                // Back on the board a few seconds after getting free, with a long way still to go (on foot, a few km
                // runs out his time).
                if (!board && rides && Time.time > boardAgain && next < route.Count - 1 && Flat(target - p) > 60f)
                {
                    player.SetRiding(true);
                    board = true;
                    boardAgain = float.MaxValue;
                }
                var aim = next == route.Count - 1 ? target : Carrot(route, next, p, board ? 12f : 2.5f);
                // Never at a point around a corner: he'd cut the corner into the wall. A nearer one, else the next
                // point of the route itself.
                if (next < route.Count - 1 && !Walkability.Clear(p, aim))
                {
                    aim = Carrot(route, next, p, board ? 4f : 1f);
                    if (!Walkability.Clear(p, aim)) aim = route[next];
                }
                var to = Flat3(aim - p);
                float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                rig.SetYaw(Mathf.MoveTowardsAngle(rig.Yaw, wantYaw, (board ? 220f : 480f) * dt));
                float throttle = 1f;
                if (board)
                {
                    // Slow for a sharp turn ahead, soon enough to brake to a speed it can turn at.
                    float turn = next + 1 < route.Count ? Vector3.Angle(Flat3(route[next] - p), Flat3(route[next + 1] - route[next])) : 0f;
                    float speedNow = Flat(p - last) / dt;
                    // Boost along a long, gentle stretch, as a player would; cruise near turns.
                    float toNext = Flat(route[next] - p);
                    bool boost = toNext > 45f && turn < 30f;
                    float top = boost ? player.boostSpeed : player.boardSpeed;
                    float turnSpeed = Mathf.Lerp(top, 9f, Mathf.Clamp01((turn - 20f) / 70f));
                    float brakeFrom = (speedNow * speedNow - turnSpeed * turnSpeed) / (2f * player.boardBrake) + 6f;
                    if (toNext < brakeFrom) { throttle = Mathf.Max(0.3f, turnSpeed / top); boost = false; }
                    player.TestBoost = boost;
                }
                else player.TestBoost = true; // sprint on foot
                var local = Quaternion.Euler(0f, -rig.Yaw, 0f) * (to.sqrMagnitude > 0.0001f ? to.normalized : Vector3.zero);
                player.TestMove = new Vector2(local.x, local.z) * throttle;
                last = p;
                yield return null;
                r.meters += Flat(player.transform.position - p);
                // Getting closer to the next point? Stalled for a few seconds: find a way around, as a player would.
                float d = Flat((next == route.Count - 1 ? target : route[next]) - player.transform.position);
                if (d < best - 0.3f) { best = d; stalled = 0f; }
                else stalled += dt;
                if (stalled > 2.5f)
                {
                    r.recoveries++;
                    if (++triesHere > 4) break;
                    if (board) { player.SetRiding(false); board = false; }
                    boardAgain = Time.time + 5f;
                    // A step back off the wall first, then around whatever's in the way to a point on the route at
                    // least 12 m further on (past it), or the spot itself.
                    player.TestBoost = false;
                    for (float t = 0f; t < 0.4f; t += Time.deltaTime) { player.TestMove = new Vector2(0f, -1f); yield return null; }
                    var here = player.transform.position;
                    int ahead = next;
                    for (float along = Flat(route[next] - here); ahead < route.Count - 1 && along < 12f; ahead++)
                        along += Flat(route[ahead + 1] - route[ahead]);
                    var around = Walkability.Path(here, route[ahead], 30f);
                    if (around != null && around.Count > 1)
                    {
                        around.RemoveAt(0); // where he stands
                        route.RemoveRange(next, ahead - next + 1);
                        route.InsertRange(next, around); // ends at the point it was going to
                    }
                    else
                    {
                        float side = triesHere % 2 == 0 ? 1f : -1f;
                        for (float t = 0f; t < 0.6f; t += Time.deltaTime) { player.TestMove = new Vector2(0f, -1f); yield return null; }
                        for (float t = 0f; t < 0.8f; t += Time.deltaTime) { player.TestMove = new Vector2(side, 0f); yield return null; }
                    }
                    stalled = 0f;
                    best = float.MaxValue;
                }
            }
            r.seconds = Time.time - t0;
            r.leftOver = Flat(target - player.transform.position);
            r.stuckAt = player.transform.position;
            if (!r.reached)
            {
                // What's in front of him, toward where he was going.
                var aheadDir = Flat3((next < route.Count ? route[next] : target) - r.stuckAt);
                if (aheadDir.sqrMagnitude > 0.01f && Physics.SphereCast(r.stuckAt + Vector3.up * 1.2f, 0.35f, aheadDir.normalized, out var hit, 4f, ~(1 << 8), QueryTriggerInteraction.Ignore))
                {
                    var c = hit.collider;
                    r.blocker = c.transform.parent != null ? $"{c.transform.parent.name}/{c.name}" : c.name;
                }
            }
            player.TestMove = Vector2.zero;
            player.TestBoost = false;
            if (player.Riding) player.SetRiding(false);
            yield return null;
            player.TestDriving = false;
            r.done = true;
        }

        // The way: from where he stands to a street point in plain sight (around the block on foot if there's none), along
        // the streets, and off them to a street point in plain sight of the spot (or around to it on foot).
        public static List<Vector3> Plan(StreetGraph graph, Vector3 from, Vector3 target, Result r)
        {
            var route = new List<Vector3>();
            r.routed = graph != null && graph.Route(from, target, route, s => Walkability.Clear(from, s), s => Walkability.Clear(s, target));
            if (!r.routed && graph != null && graph.NearestStreet(target, 250f, out var street))
                r.routed = graph.Route(from, street, route, s => Walkability.Clear(from, s), _ => true);
            // No street near the spot that joins the rest (Hangzhou's Olympic center has streets of its own that no
            // street on the map joins to downtown's): along the streets to the point nearest it, then on foot over open
            // ground, searched on the grid in a wide box.
            bool across = false;
            if (!r.routed && graph != null && graph.NearestStreet(target, 4000f, out var closest))
                across = graph.Route(from, closest, route, s => Walkability.Clear(from, s), _ => true);
            if (route.Count == 0) route.Add(from);
            if (!Walkability.Clear(from, route[0]))
            {
                var lead = Walkability.Path(from, route[0], 40f);
                if (lead != null && lead.Count > 1) route.InsertRange(0, lead.GetRange(0, lead.Count - 1));
            }
            var end = route[route.Count - 1];
            if (!Walkability.Clear(end, target))
            {
                var tail = across ? Walkability.Path(end, target, 400f, 3000000) : Walkability.Path(end, target, 40f);
                if (tail != null && tail.Count > 1) route.AddRange(tail.GetRange(1, tail.Count - 1));
                else route.Add(target);
            }
            else route.Add(target);
            if (route.Count < 2) route.Insert(0, from);
            Detour(route);
            return route;
        }

        // Every step with something across it goes around on foot, on the 2 m grid: a kiosk or a corner on the road's
        // line (the street graph keeps a street with room beside what's on it), or a building in the way of a long
        // stretch over open ground, taken 25 m at a time.
        static void Detour(List<Vector3> route)
        {
            for (int i = 1; i < route.Count && route.Count < 2000; i++)
            {
                Vector3 a = route[i - 1], b = route[i];
                if (Walkability.Clear(a, b)) continue;
                float len = Flat(b - a);
                if (len > 30f)
                {
                    int pieces = Mathf.CeilToInt(len / 25f);
                    var between = new List<Vector3>();
                    for (int k = 1; k < pieces; k++)
                    {
                        var p = Vector3.Lerp(a, b, k / (float)pieces);
                        if (!StreetGraph.InsideBuilding(p)) between.Add(p); // not a point inside a building
                    }
                    if (between.Count > 0)
                    {
                        route.InsertRange(i, between);
                        i--; // the first piece next
                        continue;
                    }
                }
                var around = Walkability.Path(a, b, 16f);
                if (around == null || around.Count < 3) continue;
                route.InsertRange(i, around.GetRange(1, around.Count - 2));
                i += around.Count - 2;
            }
        }

        // A point about "ahead" meters further along the route from the next point's segment.
        static Vector3 Carrot(List<Vector3> route, int next, Vector3 from, float ahead)
        {
            float left = ahead - Flat(route[next] - from);
            int i = next;
            while (left > 0f && i + 1 < route.Count)
            {
                float seg = Flat(route[i + 1] - route[i]);
                if (seg >= left) return route[i] + (route[i + 1] - route[i]) * (left / Mathf.Max(seg, 0.001f));
                left -= seg;
                i++;
            }
            return route[i];
        }

        static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
        static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }
    }
}
