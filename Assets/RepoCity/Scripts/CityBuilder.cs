using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// Builds Repo City from the baked city.json when the scene loads.
    /// In the editor, use the Repo City menu (Set Up City Scene / Rebuild City).
    /// </summary>
    [ExecuteAlways]
    public class CityBuilder : MonoBehaviour
    {
        public TextAsset cityJson;
        public LayoutSettings settings = new LayoutSettings();

        [Header("Materials")]
        public Material facadeMaterial;
        public Material roadMaterial;
        public Material groundMaterial;
        public Material doorMaterial;

        [Header("Options")]
        public bool buildOnStart = true;
        public bool buildInEditor = true;
        public bool addColliders = true;

        public CityFile City { get; private set; }
        public CityLayout Layout { get; private set; }
        public Texture2D ActivityTexture { get; private set; }
        public System.Collections.Generic.List<CityDoors.Door> Doors { get; private set; }
        /// <summary>Bug and fix states for every building (the facade shader draws them).</summary>
        public CityBugs Bugs { get; private set; }
        /// <summary>The generated city (hidden while Repo Man is inside a building).</summary>
        public Transform GeneratedRoot => transform.Find(GeneratedName);

        /// <summary>Hides the whole city (used while the player is inside a building).</summary>
        public void SetVisible(bool visible)
        {
            var generated = transform.Find(GeneratedName);
            if (generated != null) generated.gameObject.SetActive(visible);
        }

        const string GeneratedName = "Generated";
        static readonly int ActivityTexId = Shader.PropertyToID("_ActivityTex");
        static readonly int BuildingCountId = Shader.PropertyToID("_BuildingCount");

        void OnEnable()
        {
            // In the editor the city is rebuilt whenever the scene opens or scripts reload.
            if (!Application.isPlaying && buildInEditor && cityJson != null) Build();
        }

        void Start()
        {
            if (Application.isPlaying && buildOnStart && Layout == null) Build();
        }

        /// <summary>How long the last Build() took, in seconds. On the web this is part of the load time.</summary>
        public static float LastBuildSeconds { get; private set; }

        [ContextMenu("Build City")]
        public void Build()
        {
            if (cityJson == null) { Debug.LogError("Repo City: no city.json assigned to the CityBuilder.", this); return; }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Clear();

            City = CityFile.Parse(cityJson.text);
            if (City.sample)
                Debug.LogWarning($"Repo City: this city.json is sample data ({City.source}). Run a full bake before shipping.", this);

            Layout = TreeRingLayout.Compute(City, settings);
            if (Layout.unplaced > 0)
                Debug.LogWarning($"Repo City: {Layout.unplaced} repos didn't fit in their cell.", this);

            ActivityTexture = CityMeshes.BuildActivityTexture(City);
            Shader.SetGlobalTexture(ActivityTexId, ActivityTexture);
            Shader.SetGlobalFloat(BuildingCountId, City.repos.Length);

            var root = new GameObject(GeneratedName);
            root.transform.SetParent(transform, false);
            root.hideFlags = HideFlags.DontSave; // regenerated from city.json, never saved into the scene

            const float groundMargin = 400f;
            var ground = AddMesh(root, "Ground", CityMeshes.BuildGround(Layout, groundMargin), groundMaterial);
            AddMesh(root, "Roads", CityMeshes.BuildRoads(Layout, settings), roadMaterial);
            var buildings = AddMesh(root, "Buildings", CityMeshes.BuildBuildings(City, Layout), facadeMaterial);
            Doors = CityDoors.Compute(Layout);
            Bugs = new CityBugs(City, Layout);
            if (doorMaterial != null) AddMesh(root, "Doors", CityDoors.BuildMesh(Layout, Doors), doorMaterial);

            if (addColliders)
            {
                float size = (Layout.outerRadius + groundMargin) * 2f;
                var groundCollider = ground.AddComponent<BoxCollider>();
                groundCollider.center = new Vector3(0f, -0.5f, 0f);
                groundCollider.size = new Vector3(size, 1f, size);
                AddColliders(buildings.transform);
            }

            int litWindows = 0;
            foreach (var repo in City.repos)
                for (int d = 0; d < CityMeshes.DaysShown; d++)
                    if (repo.Level(d) > 0) litWindows++;

            LastBuildSeconds = (float)watch.Elapsed.TotalSeconds;
            Debug.Log($"Repo City: built in {LastBuildSeconds:0.00} s: {Layout.lots.Count} buildings, {Layout.rings.Count} rings, {Layout.wedges.Count} districts, " +
                      $"radius {Layout.outerRadius:0} m, {Layout.roads.nodes.Count} intersections, " +
                      $"{litWindows} lit windows of {City.repos.Length * CityMeshes.DaysShown}.", this);
        }

        public void Clear()
        {
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i).gameObject;
                if (child.name != GeneratedName) continue;
                if (Application.isPlaying) Destroy(child); else DestroyImmediate(child);
            }
        }

        GameObject AddMesh(GameObject parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            go.hideFlags = HideFlags.DontSave;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go;
        }

        void AddColliders(Transform parent)
        {
            foreach (var lot in Layout.lots)
            {
                var go = new GameObject(City.repos[lot.repoIndex].id);
                go.hideFlags = HideFlags.DontSave;
                go.transform.SetParent(parent, false);
                go.transform.SetPositionAndRotation(lot.position + Vector3.up * lot.height * 0.5f,
                                                    Quaternion.Euler(0f, lot.yawDegrees, 0f));
                go.AddComponent<BoxCollider>().size = new Vector3(lot.footprint, lot.height, lot.footprint);
                go.AddComponent<RepoBuilding>().repoIndex = lot.repoIndex;
            }
        }

        void OnDisable()
        {
            if (!Application.isPlaying) Clear();
        }
    }
}
