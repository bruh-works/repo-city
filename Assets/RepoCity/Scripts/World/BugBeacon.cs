using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// A thin red light rising from the roof of a building with a flagged bug, so Repo Man can find it from the
    /// street. It flickers like the bug window below it.
    /// </summary>
    public class BugBeacon : MonoBehaviour
    {
        static readonly Color Red = new Color(0.973f, 0.318f, 0.286f).linear * 3f; // #f85149, glowing

        float seed;

        public static GameObject Create(Transform parent, Vector3 roof, Material material, string repoId)
        {
            var kit = new MeshKit();
            kit.Box(new Vector3(0f, 45f, 0f), new Vector3(0.4f, 90f, 0.4f), Red);
            kit.Box(new Vector3(0f, 0.6f, 0f), new Vector3(1.6f, 1.2f, 1.6f), Quaternion.Euler(0f, 45f, 0f), Red);
            var go = kit.Spawn($"Bug beacon: {repoId.Replace('/', ' ')}", parent, material); // no "/": Transform.Find reads it as a path
            go.transform.position = roof;
            go.AddComponent<BugBeacon>().seed = Random.value * 10f;
            return go;
        }

        void Update()
        {
            float t = Time.time + seed;
            float flicker = Mathf.PerlinNoise(t * 4f, 0f) > 0.7f ? 0.4f : 1f;
            float w = (0.8f + 0.2f * Mathf.Sin(t * 6f)) * flicker;
            transform.localScale = new Vector3(w, 1f, w);
        }
    }
}
