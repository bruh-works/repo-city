using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// One of the things on a kiosk's counter (the Nov 24 second batch, item 4), in place of a menu's tab: the Archive's
    /// radio for the Relay, its bound copy of Assessment 35-014, and so on. Built in code (MeshKit) in the kiosk's colours,
    /// with its name on a tag along the counter's lip in front of it. Picked out, it lifts a little and its tag lights up;
    /// a click or E on it opens it up close. It has a collider, so the pointer can find it.
    /// </summary>
    public class CounterItem : MonoBehaviour
    {
        /// <summary>How high it lifts when it's picked out (metres), and how fast.</summary>
        public const float Lift = 0.05f, LiftSpeed = 0.4f;

        /// <summary>Which it is ("relay", "report" ...), its name on the tag, and whether it's the one picked out.</summary>
        public string Key { get; private set; }
        public string Name { get; private set; }
        public bool Selected { get; private set; }
        /// <summary>What its tag says now (its name, and how many new things it holds).</summary>
        public string TagText => tag != null ? tag.text : "";

        Transform body;
        TextMesh tag;
        GameObject glow;
        Color ink;
        float lift;

        /// <summary>
        /// Puts <paramref name="shape"/> on the counter of <paramref name="kiosk"/> at <paramref name="across"/> metres from its
        /// middle (left is negative, as Repo Man sees it), its tag in front.
        /// </summary>
        public static CounterItem Create(Kiosk kiosk, string key, string name, float across, MeshKit shape, Material material, Vector3 size)
        {
            var go = new GameObject($"Counter: {name}");
            go.transform.SetParent(kiosk.transform, false);
            // (the kiosk's +Z is out of it; seen from the front, its left is +X)
            go.transform.localPosition = new Vector3(-across, Kiosk.CounterHeight + 0.06f, Kiosk.Depth * 0.5f - 0.24f);
            go.transform.localRotation = Quaternion.Euler(0f, 180f, 0f); // facing Repo Man
            var item = go.AddComponent<CounterItem>();
            item.Key = key;
            item.Name = name;
            item.ink = kiosk.Ink;
            item.body = shape.Spawn("Body", go.transform, material).transform;
            item.body.localPosition = Vector3.zero;
            item.body.localRotation = Quaternion.identity;
            var box = go.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, size.y * 0.5f, 0f);
            box.size = size + new Vector3(0.06f, 0.06f, 0.06f);
            // The selection's glow: a lit strip on the counter under it.
            var mark = new MeshKit();
            mark.Box(new Vector3(0f, 0.006f, 0f), new Vector3(size.x + 0.08f, 0.012f, size.z + 0.08f), kiosk.Edge * 0.9f); // on the counter's top
            item.glow = mark.Spawn("Picked", go.transform, material);
            item.glow.SetActive(false);
            // Its tag on the counter's lip, facing him.
            item.tag = InteriorBuilder.Label(go.transform, name, new Vector3(0f, 0.035f, -0.31f), Quaternion.identity, 0.032f,
                                             kiosk.Ink * 0.75f, TextAnchor.MiddleCenter);
            return item;
        }

        /// <summary>Picked out (lifted, its tag lit) or not.</summary>
        public void SetSelected(bool on)
        {
            Selected = on;
            if (glow != null) glow.SetActive(on);
            if (tag != null) tag.color = on ? ink * 1.25f : ink * 0.75f;
        }

        /// <summary>Its tag's words (its name, and how many new things it holds).</summary>
        public void SetTag(string text)
        {
            if (tag != null && tag.text != text) tag.text = text;
        }

        /// <summary>How far it reaches from its middle the way of <paramref name="dir"/> (metres; its body's box, as turned).</summary>
        public float Reach(Vector3 dir)
        {
            var mf = body != null ? body.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) return 0f;
            var b = mf.sharedMesh.bounds;
            float far = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f));
                far = Mathf.Max(far, Vector3.Dot(body.TransformPoint(corner) - transform.position, dir));
            }
            return far;
        }

        /// <summary>Where the camera looks at it up close from, and what at (world): a little above and in front of it.</summary>
        public void CloseUp(out Vector3 from, out Vector3 at, float distance = 0.55f, float height = 0.35f)
        {
            at = transform.position + Vector3.up * 0.06f;
            var toward = -transform.forward; // out of the kiosk, to Repo Man
            from = at + toward * distance + Vector3.up * height;
        }

        void Update()
        {
            lift = Mathf.MoveTowards(lift, Selected ? Lift : 0f, GameClock.UnscaledDelta * LiftSpeed);
            if (body != null) body.localPosition = new Vector3(0f, lift, 0f);
        }
    }
}
