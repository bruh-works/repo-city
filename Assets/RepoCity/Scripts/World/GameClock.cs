using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The game's unscaled clock: Unity's Time.unscaledDeltaTime and Time.unscaledTime, except while the editor's trailer
    /// capture locks frames to a fixed rate (Time.captureDeltaTime, FrameTap), when it moves that much a frame like the
    /// scaled clock does, so what eases, fades or types on unscaled time plays at its own speed in the footage. In play,
    /// and in every build, it is exactly Unity's.
    /// </summary>
    public static class GameClock
    {
        static int baseFrame = -1;
        static float baseTime;

        public static float UnscaledDelta => Time.captureDeltaTime > 0f ? Time.captureDeltaTime : Time.unscaledDeltaTime;

        public static float UnscaledTime
        {
            get
            {
                float step = Time.captureDeltaTime;
                if (step <= 0f) { baseFrame = -1; return Time.unscaledTime; }
                if (baseFrame < 0) { baseFrame = Time.frameCount; baseTime = Time.unscaledTime; }
                return baseTime + (Time.frameCount - baseFrame) * step;
            }
        }
    }
}
