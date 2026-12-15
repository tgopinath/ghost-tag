using UnityEditor;
using UnityEngine;

namespace GhostTag.EditorTools
{
    /// <summary>
    /// Mobile audio import: everything mono.
    /// SFX (Assets/Audio/SFX): decompress on load, ADPCM — tiny CPU cost, instant playback.
    /// Music (Assets/Audio/Music): streamed Vorbis at quality 0.45 — low memory.
    /// </summary>
    public class AudioImportRules : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Audio/")) return;
            var a = (AudioImporter)assetImporter;
            a.forceToMono = true;
            bool music = assetPath.Contains("/Music/");
            var s = a.defaultSampleSettings;
            if (music)
            {
                s.loadType = AudioClipLoadType.Streaming;
                s.compressionFormat = AudioCompressionFormat.Vorbis;
                s.quality = 0.45f;
                a.loadInBackground = true;
            }
            else
            {
                s.loadType = AudioClipLoadType.DecompressOnLoad;
                s.compressionFormat = AudioCompressionFormat.ADPCM;
            }
            s.sampleRateSetting = AudioSampleRateSetting.OptimizeSampleRate;
            a.defaultSampleSettings = s;
        }
    }
}
