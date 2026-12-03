using UnityEditor;
using UnityEngine;

namespace PainterIO.Editor
{
    /// <summary>
    /// Audio rework (docs/AUDIO_CREDITS.md, docs/CONTRACT.md 16): import settings of the recorded audio of the game.
    /// - Assets/Resources/Music (menu.ogg, game.ogg, bonus.ogg: every clip of the folder, played by
    ///   PainterIO.Runtime.MusicPlayer): streamed from disk (never
    ///   decompressed in memory on a phone), Vorbis quality 0.5, loaded in the background, without preload, stereo kept.
    /// - Assets/Resources/Audio (optional recorded samples that replace a synthesized shared clip, PainterIO.Runtime.Sfx):
    ///   short one-shots, so decompressed on load (no decoding cost when they play), forced to mono, Vorbis quality 0.7,
    ///   preloaded.
    /// The same settings apply by default and to the Android and Standalone overrides.
    /// </summary>
    public sealed class MusicImportSettings : AssetPostprocessor
    {
        /// <summary>The folder whose audio clips get the music settings (with a trailing slash).</summary>
        public const string MusicFolder = "Assets/Resources/Music/";

        /// <summary>The folder whose audio clips get the sound sample settings (with a trailing slash).</summary>
        public const string SampleFolder = "Assets/Resources/Audio/";

        /// <summary>Vorbis quality of the music (0..1).</summary>
        public const float VorbisQuality = 0.5f;

        /// <summary>Vorbis quality of the sound samples (0..1).</summary>
        public const float SampleVorbisQuality = 0.7f;

        private static readonly string[] Platforms = { "Android", "Standalone" };

        /// <summary>True for an asset path inside MusicFolder (case-insensitive, either slash).</summary>
        public static bool IsMusicPath(string assetPath)
        {
            return IsUnder(assetPath, MusicFolder);
        }

        /// <summary>True for an asset path inside SampleFolder (case-insensitive, either slash).</summary>
        public static bool IsSamplePath(string assetPath)
        {
            return IsUnder(assetPath, SampleFolder);
        }

        /// <summary>The sample settings every music clip gets.</summary>
        public static AudioImporterSampleSettings MusicSampleSettings(AudioImporterSampleSettings current)
        {
            AudioImporterSampleSettings s = current;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = VorbisQuality;
            s.preloadAudioData = false;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            return s;
        }

        /// <summary>The sample settings every sound sample gets.</summary>
        public static AudioImporterSampleSettings SoundSampleSettings(AudioImporterSampleSettings current)
        {
            AudioImporterSampleSettings s = current;
            s.loadType = AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = SampleVorbisQuality;
            s.preloadAudioData = true;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
            return s;
        }

        private static bool IsUnder(string assetPath, string folder)
        {
            if (string.IsNullOrEmpty(assetPath)) return false;
            return assetPath.Replace('\\', '/').StartsWith(folder, System.StringComparison.OrdinalIgnoreCase);
        }

        private void OnPreprocessAudio()
        {
            var importer = assetImporter as AudioImporter;
            if (importer == null) return;
            if (IsMusicPath(assetPath))
            {
                importer.forceToMono = false;
                importer.loadInBackground = true;
                importer.defaultSampleSettings = MusicSampleSettings(importer.defaultSampleSettings);
                foreach (string platform in Platforms)
                {
                    importer.SetOverrideSampleSettings(platform, MusicSampleSettings(importer.GetOverrideSampleSettings(platform)));
                }
            }
            else if (IsSamplePath(assetPath))
            {
                importer.forceToMono = true;
                importer.loadInBackground = false;
                importer.defaultSampleSettings = SoundSampleSettings(importer.defaultSampleSettings);
                foreach (string platform in Platforms)
                {
                    importer.SetOverrideSampleSettings(platform, SoundSampleSettings(importer.GetOverrideSampleSettings(platform)));
                }
            }
        }
    }
}
