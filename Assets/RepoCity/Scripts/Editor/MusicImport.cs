using UnityEditor;
using UnityEngine;

namespace RepoCity.EditorTools
{
    /// <summary>
    /// The music's import settings (Resources/Music: three loops of 30-50 s): compressed (Vorbis, AAC on the web) at
    /// 45% quality and loaded in the background, so the download grows by about 2 MB, not the WAVs' 21 MB.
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
