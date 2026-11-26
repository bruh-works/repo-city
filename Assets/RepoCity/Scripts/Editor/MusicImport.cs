using UnityEditor;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The music's import settings (Resources/Music: the main theme, the fallback loops and the stings): compressed
    /// (Vorbis, AAC on the web) at 45% quality and loaded in the background, so the first download grows by a few MB, not
    /// the WAVs' tens. Each city's own theme is an Ogg file in StreamingAssets/Music, loaded with that city's download.
    /// </summary>
    class MusicImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.Replace('\\', '/').Contains("/Resources/Music/")) return;
            var importer = (AudioImporter)assetImporter;
            importer.loadInBackground = true;
            var s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.45f;
            importer.defaultSampleSettings = s;
        }
    }
}
