using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace RepoCity
{
    /// <summary>
    /// The web page's way in (Nov 25, the full-screen page in Assets/WebGLTemplates/RepoCity): when a browser takes Esc to
    /// leave full screen (Firefox and Safari, or a frame where the page can't hold Esc), the page calls BrowserEscape and
    /// the game gets that Esc as a tap of its own, so one press is one "back". And "mute" in the page's address plays the
    /// game silent (testing it in a browser).
    /// </summary>
    public class WebPage : MonoBehaviour
    {
        /// <summary>The object the page sends to (unityInstance.SendMessage).</summary>
        public const string ObjectName = "RepoCityWeb";
        /// <summary>For tests: Esc presses the page passed on.</summary>
        public static int Escapes { get; private set; }

        public static void Ensure()
        {
            if (GameObject.Find(ObjectName) != null) return;
            var go = new GameObject(ObjectName);
            DontDestroyOnLoad(go);
            go.AddComponent<WebPage>();
            string url = Application.absoluteURL ?? "";
            int query = url.IndexOf('?');
            if (query >= 0 && url.Substring(query).Contains("mute")) AudioListener.volume = 0f;
            WebSound.Listen(); // (the sound wakes on a touch's end, a click or a key too: Nov 30)
        }

        /// <summary>The page says its pointer is a finger (a phone or a tablet): the phone's controls and settings.</summary>
        public void Touch(string on)
        {
            if (on == "1") TouchControls.SetPhone();
        }

        /// <summary>The page passes on an Esc the browser kept for itself (leaving full screen).</summary>
        public void BrowserEscape()
        {
            Escapes++;
            StartCoroutine(TapEscape());
        }

        // Esc down for a frame or two, then up: every "Esc pressed this frame" in the game sees it, as from the keyboard.
        static IEnumerator TapEscape()
        {
            var kb = Keyboard.current;
            if (kb == null) yield break;
            InputSystem.QueueStateEvent(kb, new KeyboardState(Key.Escape));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState());
        }
    }
}
