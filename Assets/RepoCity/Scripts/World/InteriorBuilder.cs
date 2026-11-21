using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace RepoCity
{
    /// <summary>A spot inside a building where the player can do something.</summary>
    public class InteriorSpot
    {
        public Vector3 position;
        public float radius = 1.8f;
        public BugMarker bug;
        public int elevatorFloor = -1; // which floor's elevator this is, or -1
    }

    /// <summary>One floor of a building: the lobby (0) or a top-level folder (1 and up).</summary>
    public class InteriorFloor
    {
        public string name;
        public Vector3 arrival;
        public Quaternion arrivalRotation;
        public InteriorSpot elevator;
    }

    /// <summary>A generated building interior, placed far below the city.</summary>
    public class Interior
    {
        public GameObject root;
        public Vector3 spawn;
        public Quaternion spawnRotation;
        public InteriorSpot exit;
        public InteriorSpot origin; // in front of the origin table: where Repo Man can shift to the repo's real city
        public readonly List<InteriorSpot> spots = new List<InteriorSpot>();
        public readonly List<InteriorFloor> floors = new List<InteriorFloor>();
    }

    /// <summary>
    /// Builds the inside of a repo from its public data.
    /// The lobby (floor 0) shows the repo's name, description and stats, its last 52 weeks of commits as a wall
    /// of lit tiles, its latest commit messages and top-level files, and an elevator.
    /// Each floor above is one top-level folder: rooms for its subfolders, a wall listing its files,
    /// and the elevator. Bugs (red, glitching) wait in some rooms.
    /// </summary>
    public static class InteriorBuilder
    {
        public static readonly Vector3 Origin = new Vector3(0f, -2000f, 0f);
        public const int MaxFloors = 8;

        const float LobbyW = 24f, LobbyD = 20f, LobbyH = 7f;
        const float HallW = 4f, RoomSize = 6f, RoomH = 4.5f, Wall = 0.4f, FloorSpacing = 14f;
        static readonly Color WallColor = new Color(0.086f, 0.106f, 0.133f).linear;      // #161b22
        static readonly Color CeilingColor = new Color(0.051f, 0.067f, 0.09f).linear;  // #0d1117
        static readonly Color Dark = new Color(0.01f, 0.015f, 0.02f);
        static readonly Color[] Greens =
        {
            new Color(0.086f, 0.106f, 0.133f).linear,
            new Color(0.055f, 0.267f, 0.161f).linear * 1.4f,
            new Color(0f, 0.427f, 0.196f).linear * 1.8f,
            new Color(0.149f, 0.651f, 0.255f).linear * 2.2f,
            new Color(0.224f, 0.827f, 0.325f).linear * 3f,
        };

        /// <param name="bugs">The building's open bugs (its repo's open good first issues), one marker each.</param>
        public static Interior Build(RepoInfo repo, Color district, Material glow, Material floor, IList<string> bugs)
        {
            var interior = new Interior { root = new GameObject($"Interior: {repo.id}") };
            interior.root.transform.position = Origin;
            var root = interior.root.transform;
            var kit = new MeshKit();
            var floorKit = new MeshKit();
            var colliders = new GameObject("Collision").transform;
            colliders.SetParent(root, false);
            var trim = district.linear * 2.2f; trim.a = 1f;

            // Top-level folders become floors; each folder's own children come from the bake's subtree.
            var folders = new List<string>();
            var files = new List<string>();
            var children = new Dictionary<string, string>();
            if (repo.tree != null)
                for (int i = 0; i < repo.tree.Length; i++)
                {
                    var entry = repo.tree[i];
                    if (entry.EndsWith("/"))
                    {
                        folders.Add(entry);
                        if (repo.subtree != null && i < repo.subtree.Length) children[entry] = repo.subtree[i] ?? "";
                    }
                    else files.Add(entry);
                }
            // Hidden folders (.github/, .vscode/, ...) go last, so the floors show the repo's own code first.
            folders = HiddenLast(folders);
            int floorsAbove = Mathf.Min(folders.Count, MaxFloors);
            var roomSpots = new List<Vector3>();

            BuildLobby(interior, repo, root, kit, floorKit, colliders, trim, files, floorsAbove > 0, glow);
            for (int k = 1; k <= floorsAbove; k++)
            {
                children.TryGetValue(folders[k - 1], out var list);
                BuildFolderFloor(interior, root, kit, floorKit, colliders, trim, k, folders[k - 1], list, roomSpots);
            }

            kit.Spawn("Walls", root, glow);
            floorKit.Spawn("Floors", root, floor);

            // Bugs: the repo's open good first issues, red and glitching, in rooms picked by a seed from the repo's
            // name, each with its issue floating above it. Spots in the lobby take any the rooms can't hold.
            var rng = new System.Random(repo.id.GetHashCode());
            var order = new List<Vector3>(roomSpots);
            for (int i = order.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); }
            foreach (var lobbySpot in new[] { new Vector3(-6f, 0f, 2f), new Vector3(7.5f, 0f, 3.5f), new Vector3(-7.5f, 0f, -3.5f) })
                if (order.Count < bugs.Count) order.Add(lobbySpot);
            for (int i = 0; i < bugs.Count && i < order.Count; i++)
            {
                var bug = BugMarker.Create(root, order[i] + Vector3.up * 1.1f, glow);
                bug.label = Label(root, Wrap(bugs[i], 34, 3), order[i] + Vector3.up * 2.75f, Quaternion.identity, 0.17f, new Color(1f, 0.45f, 0.42f), TextAnchor.LowerCenter);
                bug.label.gameObject.AddComponent<FaceCamera>();
                interior.spots.Add(new InteriorSpot { position = Origin + order[i], radius = 1.8f, bug = bug });
            }
            return interior;
        }

        // ---------- floor 0: the lobby ----------

        static void BuildLobby(Interior interior, RepoInfo repo, Transform root, MeshKit kit, MeshKit floorKit, Transform colliders,
                               Color trim, List<string> files, bool hasElevator, Material glow)
        {
            BuildOrigin(repo, root, kit, colliders, trim, glow);
            interior.origin = new InteriorSpot { position = Origin + OriginTableAt + new Vector3(0f, 0f, -1.6f), radius = 2.2f };
            float zMin = -LobbyD * 0.5f, zMax = LobbyD * 0.5f;
            FloorSlab(floorKit, colliders, -LobbyW / 2, LobbyW / 2, zMin, zMax, 0f);
            kit.Box(new Vector3(0, LobbyH + 0.2f, 0), new Vector3(LobbyW, 0.4f, LobbyD), CeilingColor);

            WallBox(kit, colliders, new Vector3(0, LobbyH / 2, zMin), new Vector3(LobbyW, LobbyH, Wall), trim);
            WallBox(kit, colliders, new Vector3(0, LobbyH / 2, zMax), new Vector3(LobbyW, LobbyH, Wall), trim);
            WallBox(kit, colliders, new Vector3(-LobbyW / 2, LobbyH / 2, 0), new Vector3(Wall, LobbyH, LobbyD), trim);
            WallBox(kit, colliders, new Vector3(LobbyW / 2, LobbyH / 2, 0), new Vector3(Wall, LobbyH, LobbyD), trim);

            // Exit door on the south wall.
            var exitAt = new Vector3(0, 0, zMin + Wall / 2 + 0.03f);
            kit.Box(exitAt + Vector3.up * 1.7f, new Vector3(2.6f, 3.4f, 0.04f), Dark);
            kit.Box(exitAt + new Vector3(0, 3.5f, 0.05f), new Vector3(2.9f, 0.16f, 0.08f), trim);
            kit.Box(exitAt + new Vector3(-1.38f, 1.7f, 0.05f), new Vector3(0.16f, 3.4f, 0.08f), trim);
            kit.Box(exitAt + new Vector3(1.38f, 1.7f, 0.05f), new Vector3(0.16f, 3.4f, 0.08f), trim);
            Label(root, "EXIT", exitAt + new Vector3(0, 4.1f, 0.1f), Quaternion.Euler(0, 180f, 0), 0.45f, Color.white, TextAnchor.MiddleCenter);
            interior.exit = new InteriorSpot { position = Origin + new Vector3(0, 0, zMin + 1.6f), radius = 2f };
            interior.spawn = Origin + new Vector3(0, 0.05f, zMin + 3f);
            interior.spawnRotation = Quaternion.identity;

            // North wall: the elevator, with the repo's name, description and stats above it.
            float signZ = zMax - Wall / 2 - 0.05f;
            Label(root, repo.id, new Vector3(0, 6.2f, signZ), Quaternion.identity, 0.75f, Color.white, TextAnchor.MiddleCenter);
            Label(root, Wrap(repo.desc, 64, 2), new Vector3(0, 5.35f, signZ), Quaternion.identity, 0.3f, new Color(0.6f, 0.9f, 0.7f), TextAnchor.MiddleCenter);
            Label(root, $"{Short(repo.stars)} stars    {Short(repo.forks)} forks    {(string.IsNullOrEmpty(repo.lang) ? "no main language" : repo.lang)}    since {repo.CreatedYear}",
                  new Vector3(0, 4.85f, signZ), Quaternion.identity, 0.26f, new Color(0.55f, 0.65f, 0.7f), TextAnchor.MiddleCenter);

            var lobby = new InteriorFloor
            {
                name = "Lobby",
                arrival = Origin + new Vector3(0, 0.05f, zMax - 2.6f),
                arrivalRotation = Quaternion.Euler(0, 180f, 0),
            };
            if (hasElevator)
            {
                ElevatorDoor(kit, root, new Vector3(0, 0, zMax - Wall / 2), Vector3.back, trim);
                lobby.elevator = new InteriorSpot { position = Origin + new Vector3(0, 0, zMax - 1.8f), radius = 1.8f, elevatorFloor = 0 };
            }
            interior.floors.Add(lobby);

            // West wall: the last 52 weeks of commits, as lit tiles.
            float tile = 0.28f, pitch = 0.34f, wallX = -LobbyW / 2 + Wall / 2 + 0.04f;
            float zStart = -(52 * pitch) / 2 + pitch / 2;
            for (int week = 0; week < 52; week++)
                for (int day = 0; day < 7; day++)
                    kit.Box(new Vector3(wallX, 1.4f + (6 - day) * pitch, zStart + week * pitch), new Vector3(0.04f, tile, tile), Greens[repo.Level(week * 7 + day)]);
            Label(root, $"last 52 weeks: {repo.commits:N0} commits", new Vector3(wallX + 0.05f, 4.2f, 0), Quaternion.Euler(0, -90f, 0), 0.32f, new Color(0.6f, 0.9f, 0.7f), TextAnchor.MiddleCenter);

            // East wall: latest commits and top-level files.
            float eastX = LobbyW / 2 - Wall / 2 - 0.05f;
            var eastRot = Quaternion.Euler(0, 90f, 0);
            var sb = new StringBuilder("Latest commits\n");
            if (repo.recent != null) foreach (var line in repo.recent) sb.Append("> ").Append(Clip(line, 46)).Append('\n');
            Label(root, sb.ToString(), new Vector3(eastX, 5.6f, -1f), eastRot, 0.24f, new Color(0.7f, 0.95f, 0.75f), TextAnchor.UpperLeft);
            if (files.Count > 0)
                Label(root, "Files\n" + string.Join("\n", files.GetRange(0, Mathf.Min(files.Count, 8))), new Vector3(eastX, 5.6f, -7.5f), eastRot, 0.24f, new Color(0.55f, 0.7f, 0.75f), TextAnchor.UpperLeft);
        }

        // ---------- the origin table: where this code comes from ----------

        /// <summary>Where the origin table stands in the lobby (lobby space: the exit is at -z, the elevator at +z).</summary>
        public static readonly Vector3 OriginTableAt = new Vector3(4.0f, 0f, -3.0f);

        static readonly Color ConsoleColor = new Color(0.008f, 0.011f, 0.016f);
        static readonly Color MapLine = new Color(0.15f, 0.95f, 0.4f) * 1.15f;  // Repo Man's green, glowing
        static readonly Color MapGrid = new Color(0.05f, 0.22f, 0.12f);
        static readonly Color OwnerPin = new Color(0.45f, 2.6f, 0.9f);
        static readonly Color CrewPin = new Color(0.35f, 1.4f, 2.4f);          // Contribution Man's cyan
        static readonly Color CrewDot = new Color(0.18f, 0.7f, 1.2f);

        /// <summary>
        /// A tilted holo-table by the lobby entrance: the world, a pulsing pin where this repo comes from (the
        /// location on its owner's GitHub profile, or where its top contributors are) and cyan dots for its top
        /// contributors' places.
        /// </summary>
        static void BuildOrigin(RepoInfo repo, Transform root, MeshKit kit, Transform colliders, Color trim, Material glow)
        {
            var at = OriginTableAt;
            const float tilt = 30f, slabW = 3.7f, slabD = 1.75f, mapW = 3.4f;
            var slabRot = Quaternion.Euler(-tilt, 0f, 0f);
            var slab = at + new Vector3(0f, 1.0f, 0f);

            // Pedestal (kept below the tilted top's underside) and the top, with glowing edges.
            kit.Box(at + new Vector3(0f, 0.4f, 0.05f), new Vector3(1.3f, 0.8f, 0.5f), WallColor);
            kit.Box(at + new Vector3(0f, 0.03f, 0.05f), new Vector3(1.42f, 0.06f, 0.62f), trim);
            kit.Box(slab, new Vector3(slabW, 0.08f, slabD), slabRot, ConsoleColor);
            foreach (float z in new[] { -slabD / 2, slabD / 2 })
                kit.Box(slab + slabRot * new Vector3(0f, 0.045f, z), new Vector3(slabW + 0.04f, 0.02f, 0.03f), slabRot, trim);
            foreach (float x in new[] { -slabW / 2, slabW / 2 })
                kit.Box(slab + slabRot * new Vector3(x, 0.045f, 0f), new Vector3(0.03f, 0.02f, slabD), slabRot, trim);
            Solid(colliders, at + new Vector3(0f, 0.75f, 0f), new Vector3(slabW + 0.1f, 1.5f, 1.7f));

            // The map lies on the top, tilted up toward whoever walks in.
            var map = new GameObject("Origin Map").transform;
            map.SetParent(root, false);
            map.localPosition = slab + slabRot * new Vector3(0f, 0.044f, 0f);
            map.localRotation = Quaternion.Euler(90f - tilt, 0f, 0f);
            var lines = new MeshKit();
            WorldMap.AddOutline(lines, Vector3.zero, mapW, 0.009f, MapLine, MapGrid);

            // Top contributors' places: small cyan dots.
            var main = repo.HasPlace ? WorldMap.Project(repo.lat, repo.lon, mapW) : new Vector2(1e6f, 1e6f);
            if (repo.spread != null)
                for (int i = 0; i + 1 < repo.spread.Length; i += 2)
                {
                    var p = WorldMap.Project(repo.spread[i], repo.spread[i + 1], mapW);
                    if ((p - main).sqrMagnitude < 0.0004f) continue; // under the main pin
                    lines.Box(new Vector3(p.x, p.y, -0.012f), new Vector3(0.045f, 0.045f, 0.02f), Quaternion.Euler(0f, 0f, 45f), CrewDot);
                }
            lines.Spawn("Lines", map, glow);

            // The main pin: a ring on the map, a beam, and a diamond on top. It pulses.
            if (repo.HasPlace)
            {
                var color = repo.geoFrom == "owner" ? OwnerPin : CrewPin;
                var pin = new GameObject("Origin Pin").transform;
                pin.SetParent(map, false);
                pin.localPosition = new Vector3(main.x, main.y, 0f);
                var pk = new MeshKit();
                var ring = Quaternion.Euler(0f, 0f, 45f);
                foreach (var (x, y, w, h) in new[] { (0f, 0.07f, 0.152f, 0.012f), (0f, -0.07f, 0.152f, 0.012f), (0.07f, 0f, 0.012f, 0.152f), (-0.07f, 0f, 0.012f, 0.152f) })
                    pk.Box(ring * new Vector3(x, y, -0.008f), new Vector3(w, h, 0.01f), ring, color * 0.6f);
                pk.Box(new Vector3(0f, 0f, -0.17f), new Vector3(0.02f, 0.02f, 0.34f), color * 0.8f);
                pk.Box(new Vector3(0f, 0f, -0.38f), new Vector3(0.075f, 0.075f, 0.075f), Quaternion.Euler(45f, 0f, 45f), color);
                pk.Spawn("Pin", pin, glow);
                pin.gameObject.AddComponent<MapPin>();
            }

            // What it says, floating above the back edge, readable from the door.
            var labelAt = at + new Vector3(0f, 0f, 0.8f);
            string owner = repo.id.Split('/')[0];
            string from = repo.geoFrom == "owner" ? $"from {owner}'s GitHub profile"
                        : repo.geoFrom == "contributors" ? "from its top contributors' GitHub profiles, by commits"
                        : "no place on the owner's profile, or on its top contributors'";
            string place = repo.PlaceName;
            Label(root, "WHERE THIS CODE COMES FROM", labelAt + new Vector3(0f, 2.62f, 0f), Quaternion.identity, 0.15f, trim, TextAnchor.MiddleCenter);
            Label(root, place, labelAt + new Vector3(0f, 2.3f, 0f), Quaternion.identity, FitSize(place, slabW, 0.34f), Color.white, TextAnchor.MiddleCenter);
            Label(root, from, labelAt + new Vector3(0f, 2.0f, 0f), Quaternion.identity, 0.15f, new Color(0.55f, 0.65f, 0.7f), TextAnchor.MiddleCenter);
            if (repo.spread != null && repo.spread.Length >= 2)
                Label(root, "cyan: where its top contributors are", labelAt + new Vector3(0f, 1.8f, 0f), Quaternion.identity, 0.12f, new Color(0.47f, 0.75f, 1f), TextAnchor.MiddleCenter);
        }

        // ---------- floors 1+: one top-level folder each ----------

        static void BuildFolderFloor(Interior interior, Transform root, MeshKit kit, MeshKit floorKit, Transform colliders,
                                     Color trim, int k, string folder, string childList, List<Vector3> roomSpots)
        {
            float h = k * FloorSpacing;
            Vector3 L(float x, float y, float z) => new Vector3(x, h + y, z);

            var subfolders = new List<string>();
            var folderFiles = new List<string>();
            if (!string.IsNullOrEmpty(childList))
                foreach (var c in childList.Split('|'))
                    if (c.Length > 0) (c.EndsWith("/") ? subfolders : folderFiles).Add(c);
            subfolders = HiddenLast(subfolders);
            int rooms = Mathf.Min(subfolders.Count, 6);
            int perSide = Mathf.Max(1, (rooms + 1) / 2);
            float zStart = -6f, zEnd = zStart + Mathf.Max(12f, perSide * RoomSize);
            float halfW = HallW / 2 + RoomSize;

            FloorSlab(floorKit, colliders, -halfW, halfW, zStart, zEnd, h);
            kit.Box(L(0, RoomH + 0.2f, (zStart + zEnd) / 2), new Vector3(halfW * 2, 0.4f, zEnd - zStart), CeilingColor);
            WallBox(kit, colliders, L(0, RoomH / 2, zStart), new Vector3(halfW * 2, RoomH, Wall), trim);
            WallBox(kit, colliders, L(0, RoomH / 2, zEnd), new Vector3(halfW * 2, RoomH, Wall), trim);

            // Elevator on the south wall, facing up the corridor.
            ElevatorDoor(kit, root, L(0, 0, zStart + Wall / 2), Vector3.forward, trim);
            Label(root, $"Floor {k}   {folder}", L(0, 3.95f, zStart + Wall / 2 + 0.12f), Quaternion.Euler(0, 180f, 0), 0.3f, Color.white, TextAnchor.MiddleCenter);
            interior.floors.Add(new InteriorFloor
            {
                name = folder,
                arrival = Origin + L(0, 0.05f, zStart + 2.6f),
                arrivalRotation = Quaternion.identity,
                elevator = new InteriorSpot { position = Origin + L(0, 0, zStart + 1.8f), radius = 1.8f, elevatorFloor = k },
            });

            // North end of the corridor: the folder's name and its files.
            float signZ = zEnd - Wall / 2 - 0.05f;
            Label(root, folder, L(0, 3.5f, signZ), Quaternion.identity, FitSize(folder, HallW - 0.5f, 0.6f), trim, TextAnchor.MiddleCenter);
            Label(root, $"{subfolders.Count} folders   {folderFiles.Count} files", L(0, 2.95f, signZ), Quaternion.identity, 0.22f, new Color(0.55f, 0.65f, 0.7f), TextAnchor.MiddleCenter);
            if (folderFiles.Count > 0)
                Label(root, string.Join("\n", folderFiles.GetRange(0, Mathf.Min(folderFiles.Count, 7))), L(-1.7f, 2.55f, signZ), Quaternion.identity, 0.2f, new Color(0.7f, 0.95f, 0.75f), TextAnchor.UpperLeft);

            // Corridor walls, with a room behind each doorway for the folder's subfolders.
            for (int side = -1; side <= 1; side += 2)
            {
                float hallX = side * HallW / 2;
                for (int slot = 0; slot < perSide; slot++)
                {
                    int index = side < 0 ? slot * 2 : slot * 2 + 1;
                    float z0 = zStart + slot * RoomSize, z1 = z0 + RoomSize, zc = (z0 + z1) / 2;
                    if (index >= rooms)
                    {
                        WallBox(kit, colliders, L(hallX, RoomH / 2, zc), new Vector3(Wall, RoomH, RoomSize), trim);
                        continue;
                    }
                    float door = 2.4f, seg = (RoomSize - door) / 2;
                    WallBox(kit, colliders, L(hallX, RoomH / 2, z0 + seg / 2), new Vector3(Wall, RoomH, seg), trim);
                    WallBox(kit, colliders, L(hallX, RoomH / 2, z1 - seg / 2), new Vector3(Wall, RoomH, seg), trim);
                    kit.Box(L(hallX, (3.2f + RoomH) / 2, zc), new Vector3(Wall, RoomH - 3.2f, door), WallColor);
                    float outerX = side * halfW;
                    WallBox(kit, colliders, L(outerX, RoomH / 2, zc), new Vector3(Wall, RoomH, RoomSize), trim);
                    WallBox(kit, colliders, L(side * (HallW / 2 + RoomSize / 2), RoomH / 2, z0), new Vector3(RoomSize, RoomH, Wall), trim);
                    WallBox(kit, colliders, L(side * (HallW / 2 + RoomSize / 2), RoomH / 2, z1), new Vector3(RoomSize, RoomH, Wall), trim);

                    string name = subfolders[index];
                    var facing = Quaternion.Euler(0, side < 0 ? -90f : 90f, 0);
                    Label(root, name, L(hallX - side * 0.25f, 3.75f, zc), facing, FitSize(name, RoomSize - 1f, 0.34f), trim, TextAnchor.MiddleCenter);
                    Label(root, folder + name, L(outerX - side * 0.25f, 3.0f, zc), facing, 0.42f, Color.white, TextAnchor.MiddleCenter);
                    var center = L(side * (HallW / 2 + RoomSize / 2), 0, zc);
                    kit.Box(center + Vector3.up * 1.2f, new Vector3(0.7f, 2.4f, 0.7f), trim * 0.8f);
                    Solid(colliders, center + Vector3.up * 1.2f, new Vector3(0.7f, 2.4f, 0.7f));
                    roomSpots.Add(center + new Vector3(0, 0, 1.8f));
                }
            }
            if (rooms == 0) roomSpots.Add(L(0, 0, zEnd - 3f));
        }

        // ---------- pieces ----------

        /// <summary>Elevator doors set into a wall. <paramref name="into"/> points from the wall into the room.</summary>
        static void ElevatorDoor(MeshKit kit, Transform root, Vector3 at, Vector3 into, Color trim)
        {
            var rot = Quaternion.LookRotation(into, Vector3.up);
            var r = rot * Vector3.right;
            var f = into.normalized;
            var panel = WallColor * 1.8f; panel.a = 1f;
            kit.Box(at + Vector3.up * 1.6f + f * 0.02f, new Vector3(2.4f, 3.2f, 0.04f), rot, Dark);
            kit.Box(at - r * 0.6f + Vector3.up * 1.55f + f * 0.06f, new Vector3(1.16f, 3.1f, 0.04f), rot, panel);
            kit.Box(at + r * 0.6f + Vector3.up * 1.55f + f * 0.06f, new Vector3(1.16f, 3.1f, 0.04f), rot, panel);
            kit.Box(at + Vector3.up * 1.55f + f * 0.09f, new Vector3(0.03f, 3.1f, 0.02f), rot, trim);
            kit.Box(at + Vector3.up * 3.3f + f * 0.07f, new Vector3(2.8f, 0.18f, 0.1f), rot, trim);
            kit.Box(at - r * 1.3f + Vector3.up * 1.6f + f * 0.07f, new Vector3(0.18f, 3.2f, 0.1f), rot, trim);
            kit.Box(at + r * 1.3f + Vector3.up * 1.6f + f * 0.07f, new Vector3(0.18f, 3.2f, 0.1f), rot, trim);
            kit.Box(at + r * 1.75f + Vector3.up * 1.3f + f * 0.06f, new Vector3(0.22f, 0.4f, 0.05f), rot, trim * 0.6f);
            Label(root, "ELEVATOR", at + Vector3.up * 3.62f + f * 0.12f, Quaternion.LookRotation(-f, Vector3.up), 0.24f, trim, TextAnchor.MiddleCenter);
        }

        static void FloorSlab(MeshKit floorKit, Transform colliders, float x0, float x1, float z0, float z1, float y)
        {
            floorKit.Quad(new Vector3(x0, y, z0), new Vector3(x1, y, z0), new Vector3(x1, y, z1), new Vector3(x0, y, z1), Vector3.up, Color.white);
            Solid(colliders, new Vector3((x0 + x1) / 2, y - 0.5f, (z0 + z1) / 2), new Vector3(x1 - x0 + 2, 1f, z1 - z0 + 2));
        }

        static void WallBox(MeshKit kit, Transform colliders, Vector3 center, Vector3 size, Color trim)
        {
            kit.Box(center, size, WallColor);
            Solid(colliders, center, size);
            // Glowing trim along the bottom edge.
            float bottom = center.y - size.y / 2;
            kit.Box(new Vector3(center.x, bottom + 0.06f, center.z), new Vector3(size.x + 0.02f, 0.06f, size.z + 0.02f), trim);
        }

        static void Solid(Transform parent, Vector3 center, Vector3 size)
        {
            var go = new GameObject("Wall");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.AddComponent<BoxCollider>().size = size;
        }

        static Font font;

        /// <summary>Depth-tested text material (RepoCity/Text). Falls back to the font's own material if unset.</summary>
        public static Material TextMaterial;

        public static TextMesh Label(Transform parent, string text, Vector3 localPos, Quaternion rotation, float height, Color color, TextAnchor anchor)
        {
            if (font == null)
            {
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                Font.textureRebuilt += rebuilt => { if (rebuilt == font && TextMaterial != null) TextMaterial.mainTexture = font.material.mainTexture; };
            }
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rotation;
            var tm = go.AddComponent<TextMesh>();
            tm.font = font;
            tm.text = text;
            tm.fontSize = 96;
            tm.characterSize = height * 10f / 96f;
            tm.anchor = anchor;
            tm.alignment = anchor == TextAnchor.UpperLeft ? TextAlignment.Left : TextAlignment.Center;
            tm.color = color;
            var renderer = go.GetComponent<MeshRenderer>();
            if (TextMaterial != null)
            {
                TextMaterial.mainTexture = font.material.mainTexture;
                renderer.sharedMaterial = TextMaterial;
            }
            else renderer.sharedMaterial = font.material;
            if (GameFonts.NeedsHan(text)) GameFonts.Set(tm, text); // Chinese, Japanese or Korean: Repo City Han draws it
            return tm;
        }

        /// <summary>A text height that keeps a one-line label within <paramref name="width"/> meters (Arial runs about 0.55 em
        /// a Latin character; Chinese characters are full width).</summary>
        static float FitSize(string text, float width, float max) => Mathf.Min(max, width / Mathf.Max(0.62f, GameFonts.Ems(text) * 0.89f));

        static List<string> HiddenLast(List<string> names)
        {
            var list = new List<string>(names.Count);
            foreach (var n in names) if (!n.StartsWith(".")) list.Add(n);
            foreach (var n in names) if (n.StartsWith(".")) list.Add(n);
            return list;
        }

        static string Short(int n) => n >= 1000000 ? $"{n / 1000000f:0.#}M" : n >= 1000 ? $"{n / 1000f:0.#}k" : n.ToString();

        static string Clip(string s, int max) => string.IsNullOrEmpty(s) ? "" : s.Length <= max ? s : s.Substring(0, max - 3) + "...";

        static string Wrap(string s, int width, int maxLines)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var words = s.Split(' ');
            var sb = new StringBuilder();
            int line = 0, lines = 1;
            foreach (var w in words)
            {
                if (line + w.Length + 1 > width && line > 0)
                {
                    if (++lines > maxLines) { sb.Append("..."); break; }
                    sb.Append('\n');
                    line = 0;
                }
                if (line > 0) { sb.Append(' '); line++; }
                sb.Append(w);
                line += w.Length;
            }
            return sb.ToString();
        }
    }
}
