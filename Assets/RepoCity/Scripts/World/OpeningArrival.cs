using UnityEngine;

namespace RepoCity
{
    /// <summary>
    /// The opening film's last shot, as the game draws it (v2, Nov 26): the camera comes down out of the sky over Repo
    /// City and cranes in behind Repo Man's shoulders, ending exactly where the walking camera stands when play begins,
    /// while he compiles from the head down. RepoCityGame.ArrivalStandSeconds long; its last 0.9 s is the walking
    /// camera's own picture, held.
    ///
    /// One picture, used twice:
    /// - In the game, the film stops showing its video at the green flash that opens this shot and the game draws the
    ///   shot itself, under the film's sound and on the film's clock (OpeningFilm's arrival call, RepoCityGame's
    ///   LateUpdate). When the shot ends, play begins: the camera is already there, so nothing changes on screen but
    ///   the HUD coming up. A window of any shape is filled, at the screen's own sharpness, in the game's own colors.
    ///   (A film's frame can't do that last part. Unity's video player darkens a film's shadows, and in a browser
    ///   anything under about 12 of 255 comes out black, where the plaza's ground is 2 to 6.)
    /// - For the film file itself (watched outside the game), Editor/RepoCityOpeningShot.cs records this same shot.
    /// </summary>
    public sealed class OpeningArrival
    {
        /// <summary>The walking camera's own picture, held at the end of the shot.</summary>
        public const float Hold = 0.9f;
        /// <summary>He compiles between these, in seconds before the flight ends.</summary>
        public const float CompileLead = 3.1f, CompileTail = 0.25f;
        /// <summary>How long the camera flies before it stands behind him.</summary>
        public static float Fly => RepoCityGame.ArrivalStandSeconds - Hold;
        public static float CompileFrom => Fly - CompileLead;
        public static float CompileTo => Fly - CompileTail;

        readonly Camera cam;
        readonly ThirdPersonCamera rig;
        readonly Transform him;
        readonly CodeCharacter body;

        public OpeningArrival(Camera cam, ThirdPersonCamera rig, Transform him, CodeCharacter body)
        {
            this.cam = cam;
            this.rig = rig;
            this.him = him;
            this.body = body;
        }

        // Where the walking camera stands once play begins (ThirdPersonCamera.SnapBehind on open ground: straight
        // behind him, tilted 12 degrees down, at its walking distance), worked out afresh each frame as he settles
        // onto the ground.
        Quaternion EndRotation => Quaternion.Euler(12f, him.eulerAngles.y, 0f);
        /// <summary>The point the camera looks at all the way down: above his head, where the walking camera looks.</summary>
        public Vector3 Focus => him.position + (rig != null ? rig.targetOffset : new Vector3(0f, 1.6f, 0f));
        public Vector3 EndPosition => Focus - EndRotation * Vector3.forward * (rig != null ? rig.distance : 5.5f);

        /// <summary>How much of the way is left at this many seconds into the shot (1 at its start, 0 once the camera stands).</summary>
        public static float LeftAt(float seconds) => Mathf.Pow(1f - Mathf.Clamp01(seconds / Fly), 2.3f);

        /// <summary>Where the camera is with this much of the way left: far behind and above the city and off to one
        /// side at 1, coming in over the rings and craning down behind his shoulders toward 0.</summary>
        public Vector3 PathAt(float left)
        {
            var flat = Vector3.ProjectOnPlane(EndRotation * Vector3.forward, Vector3.up).normalized;
            var right = Vector3.Cross(Vector3.up, flat);
            return EndPosition - flat * (430f * Mathf.Pow(left, 1.6f)) + Vector3.up * (290f * Mathf.Pow(left, 1.15f))
                               + right * (150f * Mathf.Pow(left, 1.5f));
        }

        /// <summary>The picture this many seconds into the shot: the camera that far down, him that far compiled.
        /// Call it late in the frame, after whatever else sets his skin (LateUpdate).</summary>
        public void Apply(float seconds)
        {
            if (cam == null || him == null) return;
            if (seconds < Fly)
            {
                float left = LeftAt(seconds);
                var p = PathAt(left);
                // banked a little at the top, level by the time it stands
                cam.transform.SetPositionAndRotation(p, Quaternion.LookRotation(Focus - p, Vector3.up) * Quaternion.Euler(0f, 0f, -9f * Mathf.Pow(left, 0.8f)));
                if (body != null) body.Compile(Mathf.Clamp01((seconds - CompileFrom) / (CompileTo - CompileFrom)) * 0.999f);
            }
            else
            {
                cam.transform.SetPositionAndRotation(EndPosition, EndRotation);
                if (body != null) body.Compile(1f);
            }
        }

        /// <summary>The shot is over (or was skipped): he's whole.</summary>
        public void End()
        {
            if (body != null) body.Compile(1f);
        }
    }
}
