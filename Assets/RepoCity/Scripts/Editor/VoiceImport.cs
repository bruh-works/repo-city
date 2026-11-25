using UnityEditor;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// Contribution Man's recorded lines' import settings (Resources/Voice: 390 clips of 1-15 s): speech needs little,
    /// so mono at 22 kHz, compressed (Vorbis, AAC on the web) at 25% quality, and loaded in the background, so the web
    /// download grows by a few MB rather than the MP3s' 19 MB.
    /// </summary>
    class VoiceImport : AssetPostprocessor
    {
        // Bumped when these settings change, so Unity imports the clips again.
        public override uint GetVersion() => 2;

        void OnPreprocessAudio()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Voice/")) return;
            var importer = (AudioImporter)assetImporter;
            importer.forceToMono = true;
            importer.loadInBackground = true;
            var s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.25f;
            s.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
            s.sampleRateOverride = 22050;
            importer.defaultSampleSettings = s;
        }
    }
}
