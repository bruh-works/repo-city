using UnityEngine;
using UnityEngine.UI;

namespace RepoCity
{
    /// <summary>
    /// A label that names buttons (a console's footer, the map's help line, the arcade's keys, the Controls screen): its
    /// words come from a function, and it writes them again whenever the hands change (Buttons.Version), so the keyboard's
    /// names show for the keyboard and a pad's for that pad.
    /// </summary>
    public class ButtonText : MonoBehaviour
    {
        Text text;
        System.Func<string> words;
        int version = -1;

        /// <summary>Gives <paramref name="label"/> its words now and whenever the hands change.</summary>
        public static void Bind(Text label, System.Func<string> words)
        {
            if (label == null) return;
            var b = label.GetComponent<ButtonText>(); // (not ??: in the editor a missing component is a fake null)
            if (b == null) b = label.gameObject.AddComponent<ButtonText>();
            b.text = label;
            b.words = words;
            b.Refresh();
        }

        void OnEnable() { if (text != null && version != Buttons.Version) Refresh(); }
        void LateUpdate() { if (version != Buttons.Version) Refresh(); }

        void Refresh()
        {
            version = Buttons.Version;
            if (text != null && words != null) text.text = words();
        }
    }
}
