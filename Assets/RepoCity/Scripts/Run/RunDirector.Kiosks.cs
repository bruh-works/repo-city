using UnityEngine;

namespace RepoCity.Run
{
    // The kiosks in the middle of Repo City (the Nov 24 second batch), in place of the plaza's terminals and the
    // STREAKFALL cabinet: four small booths around a lit circle at the plaza's middle, their counters facing it, each in
    // its terminal's colours (STREAKFALL in a magenta of its own). Each has a keeper inside, a code character like Repo
    // Man and Contribution Man in a colour of their own, with a name and a line of work. Dispatch and STREAKFALL are open
    // from the start; the Upgrade kiosk opens with mission 2 and the Archive with mission 3 (shutters down till then).
    public partial class RunDirector
    {
        /// <summary>The circle the kiosks stand around (the plaza's middle), and how far out their middles are (metres).</summary>
        public static readonly Vector3 RingCenter = Vector3.zero;
        public const float RingRadius = 9f;

        public Kiosk DispatchKiosk { get; private set; }
        public Kiosk ArchiveKiosk { get; private set; }
        public Kiosk UpgradeKiosk { get; private set; }
        public Kiosk ArcadeKiosk { get; private set; }

        /// <summary>The keepers: who they are, what they do, and their colour (none of them Repo Man's green or
        /// Contribution Man's cyan, nor each other's).</summary>
        public static readonly (string name, string role, Color color)[] Keepers =
        {
            ("Vela", "the dispatcher", new Color(1.25f, 1.6f, 0.2f)),     // Dispatch: lime-gold
            ("Folio", "the archivist", new Color(0.85f, 0.5f, 2.0f)),     // the Archive: violet
            ("Rivet", "the patcher", new Color(2.0f, 0.9f, 0.18f)),       // the Upgrade kiosk: orange
            ("Combo", "the arcade keeper", new Color(2.0f, 0.3f, 1.3f)),  // STREAKFALL: magenta
        };

        void BuildKiosks()
        {
            // Compass bearings from the circle's middle (0 north, +Z): Dispatch ahead and to the left of where a new game
            // starts (south of the circle), the Archive beside it, the Upgrade kiosk ahead and to the right, STREAKFALL
            // beside that. Their counters face the middle.
            Kiosk At(string name, string title, float bearing, Color body, Color edge, Color screen, Color ink, bool arcade = false)
            {
                float a = bearing * Mathf.Deg2Rad;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                return Kiosk.Build(name, title, RingCenter + dir * RingRadius, -dir, body, edge, screen, ink, game.glowMaterial, arcade);
            }
            DispatchKiosk = At("Dispatch kiosk", "DISPATCH", 315f, new Color(0.03f, 0.16f, 0.12f), new Color(0.2f, 1.3f, 0.8f),
                               new Color(0.25f, 1.6f, 1.1f), new Color(0.62f, 1f, 0.75f));
            ArchiveKiosk = At("Archive kiosk", "ARCHIVE", 225f, new Color(0.02f, 0.07f, 0.16f), new Color(0.3f, 0.8f, 1.6f),
                              new Color(0.45f, 1.1f, 1.8f), new Color(0.6f, 0.85f, 1f));
            UpgradeKiosk = At("Upgrade kiosk", "UPGRADES", 45f, new Color(0.16f, 0.1f, 0.02f), new Color(1.4f, 0.85f, 0.2f),
                              new Color(1.6f, 1.05f, 0.3f), new Color(1f, 0.86f, 0.5f));
            ArcadeKiosk = At("STREAKFALL kiosk", "STREAKFALL", 135f, new Color(0.13f, 0.02f, 0.11f), new Color(1.5f, 0.25f, 1.15f),
                             new Color(1.7f, 0.4f, 1.35f), new Color(1f, 0.62f, 0.92f), arcade: true);
            var kiosks = new[] { DispatchKiosk, ArchiveKiosk, UpgradeKiosk, ArcadeKiosk };
            for (int i = 0; i < kiosks.Length; i++) KioskKeeper.Create(kiosks[i], game, Keepers[i].name, Keepers[i].role, Keepers[i].color);
            DispatchKiosk.SetOpen(true);
            ArcadeKiosk.SetOpen(true);
            DispatchSpot = DispatchKiosk.Spot;
            ArchiveSpot = ArchiveKiosk.Spot;
            UpgradeSpot = UpgradeKiosk.Spot;
            BuildCircle();
        }

        // The lit circle the kiosks stand around: a ring on the ground, and a disc at its middle.
        void BuildCircle()
        {
            var kit = new MeshKit();
            var glow = new Color(0.35f, 0.9f, 1.2f);
            const int segments = 72;
            float ring = RingRadius - Kiosk.Depth * 0.5f - Kiosk.SpotOut - 1.6f;
            for (int i = 0; i < segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments, len = Mathf.PI * 2f * ring / segments * 1.02f;
                var at = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * ring + Vector3.up * 0.02f;
                kit.Box(at, new Vector3(len, 0.03f, 0.12f), Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f), glow);
            }
            for (int i = 0; i < 24; i++)
            {
                float a = i * Mathf.PI * 2f / 24f;
                var at = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 1.1f + Vector3.up * 0.03f;
                kit.Box(at, new Vector3(0.32f, 0.04f, 0.08f), Quaternion.Euler(0f, a * Mathf.Rad2Deg + 90f, 0f), glow * 0.8f);
            }
            kit.Box(Vector3.up * 0.02f, new Vector3(0.5f, 0.04f, 0.5f), Quaternion.Euler(0f, 45f, 0f), glow * 1.3f);
            var circle = kit.Spawn("Kiosk circle", null, game.glowMaterial);
            circle.transform.position = RingCenter;
        }

        /// <summary>Opens the kiosks the save has opened (Upgrades after mission 2, the Archive after mission 3).</summary>
        void RefreshKiosks()
        {
            if (UpgradeKiosk != null) UpgradeKiosk.SetOpen(MissionBook.Unlocked(Store.Data, "upgrade"));
            if (ArchiveKiosk != null) ArchiveKiosk.SetOpen(MissionBook.Unlocked(Store.Data, "archive"));
        }
    }
}
