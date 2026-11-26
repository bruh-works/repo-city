using UnityEditor;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The music's import settings (Resources/Music: the main theme, the fallback loops, the stings and each city's own
    /// theme in Cities): compressed (Vorbis, AAC on the web) at 45% quality and loaded in the background, so the download
    /// grows by MBs, not the WAVs' tens. (The city themes were Ogg files in StreamingAssets, fetched with each city, but a
    /// web build can't decode an Ogg file it downloads itself; imported, they're AAC there.)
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
