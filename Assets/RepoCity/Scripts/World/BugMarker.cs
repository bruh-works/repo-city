using UnityEngine;

namespace RepoCity
{
    /// <summary>A bug Contribution Man has flagged: a red, glitching cube. Repo Man fixes it and it turns green.</summary>
    public class BugMarker : MonoBehaviour
    {
        static readonly Color BugColor = new Color(0.973f, 0.318f, 0.286f).linear * 2.6f;   // #f85149, glowing
        static readonly Color FixedColor = new Color(0.224f, 0.827f, 0.325f).linear * 2.6f; // #39d353, glowing

        public bool Fixed { get; private set; }
        /// <summary>The issue floating above the bug; it turns green when the bug is fixed.</summary>
        public TextMesh label;
        Mesh mesh;
        float seed;

        public static BugMarker Create(Transform parent, Vector3 localPos, Material glow)
        {
            var kit = new MeshKit();
            kit.Box(Vector3.zero, Vector3.one * 0.6f, BugColor);
            var go = kit.Spawn("Bug", parent, glow);
            go.transform.localPosition = localPos;
            var bug = go.AddComponent<BugMarker>();
            bug.mesh = go.GetComponent<MeshFilter>().sharedMesh;
            bug.seed = Random.value * 10f;
            return bug;
        }

        public void Fix()
        {
            if (Fixed) return;
            Fixed = true;
            var colors = mesh.colors;
            for (int i = 0; i < colors.Length; i++) colors[i] = FixedColor;
            mesh.colors = colors;
            transform.localScale = Vector3.one * 0.7f;
            if (label != null) label.color = new Color(0.45f, 1f, 0.55f);
        }

        void Update()
        {
            float t = Time.time + seed;
            if (Fixed)
            {
                transform.Rotate(0f, 30f * Time.deltaTime, 0f, Space.World);
                return;
            }
            // Glitch: jitter, flicker in size, snap rotations.
            transform.Rotate(37f * Time.deltaTime, 61f * Time.deltaTime, 0f, Space.Self);
            float glitch = Mathf.PerlinNoise(t * 3f, 0f) > 0.72f ? Random.Range(0.6f, 1.4f) : 1f;
            transform.localScale = Vector3.one * (0.9f + 0.1f * Mathf.Sin(t * 9f)) * glitch;
        }
    }
}
