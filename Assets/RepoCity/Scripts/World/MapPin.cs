using UnityEngine;

namespace RepoCity
{
    /// <summary>Makes a map pin pulse: it swells and fades in a slow heartbeat.</summary>
    public class MapPin : MonoBehaviour
    {
        float phase;

        void Awake() => phase = Random.value * 6f;

        void Update()
        {
            float beat = Mathf.Sin(Time.time * 3.2f + phase);
            float s = 1f + 0.16f * beat;
            transform.localScale = new Vector3(s, s, 1f + 0.08f * beat);
        }
    }
}
