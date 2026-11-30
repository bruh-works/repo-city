#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace RepoCity
{
    /// <summary>
    /// The browser's hold on the game's sound (Nov 30, the user's phone test; WebSound.jslib). A browser keeps a page silent
    /// until the player's first tap, click or key, and holds a film with sound until a tap of its own. Unity's web player
    /// wakes both on a press; <see cref="Listen"/> (from the page's start) adds a touch's end, a click and a key, which some
    /// browsers count instead. A phone's opening film asks <see cref="Running"/> (its sound plays through the game's own
    /// audio) and <see cref="FilmHeld"/>, to say "Tap for sound" or "Tap to play". Outside a browser the sound always runs.
    /// </summary>
    public static class WebSound
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int RepoCitySoundRunning();
        [DllImport("__Internal")] static extern int RepoCityFilmHeld();
        [DllImport("__Internal")] static extern void RepoCitySoundListen();
#endif
        /// <summary>For tests: the browser's answers, made up (null: ask the browser).</summary>
        public static bool? TestRunning, TestFilmHeld;

        /// <summary>The game's sound is running (a browser holds it until the player's first tap, click or key).</summary>
        public static bool Running
        {
            get
            {
                if (TestRunning.HasValue) return TestRunning.Value;
#if UNITY_WEBGL && !UNITY_EDITOR
                return RepoCitySoundRunning() != 0;
#else
                return true;
#endif
            }
        }

        /// <summary>A film waits for a tap before it plays (the browser wouldn't start it by itself).</summary>
        public static bool FilmHeld
        {
            get
            {
                if (TestFilmHeld.HasValue) return TestFilmHeld.Value;
#if UNITY_WEBGL && !UNITY_EDITOR
                return RepoCityFilmHeld() != 0;
#else
                return false;
#endif
            }
        }

        /// <summary>From now on a touch's end, a click or a key wakes the sound and a film waiting for a tap.</summary>
        public static void Listen()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            RepoCitySoundListen();
#endif
        }
    }
}
