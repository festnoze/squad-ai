// The two volume levels of the Options (2026-12-02): SaveData.MusicVolume and SaveData.SfxVolume, 0..1 as the sliders show
// them, turned into the gain applied on top of the mix (MusicPlayer multiplies its track volume by MusicGain every frame,
// cross-fades and the pause ducking included; Sfx multiplies every clip, loop and ambience by SfxGain). Level 1 is the mix
// of the game before the sliders; the gain follows level^CurveExponent so the slider's travel matches loudness better
// than a straight line. A level shown as 0 % is muted (IsMuted), which also picks the muted speaker icon of the row.
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class AudioLevels
    {
        /// <summary>Exponent of the level to gain curve (1 = linear gain; 2 = half the slider is a quarter of the gain, about -12 dB).</summary>
        public static float CurveExponent = 2f;

        /// <summary>Slider step of the stored levels (1 %): the value written by the sliders is a multiple of it.</summary>
        public const float Step = 0.01f;

        /// <summary>The gain of a level: 0 when muted, 1 at full level, level^CurveExponent between.</summary>
        public static float Gain(float level)
        {
            if (IsMuted(level)) return 0f;
            if (level >= 1f) return 1f;
            return Mathf.Pow(level, Mathf.Max(0.1f, CurveExponent));
        }

        /// <summary>True for a level shown as 0 % (or NaN): nothing plays, the row shows the muted speaker.</summary>
        public static bool IsMuted(float level) => !(level >= Step * 0.5f);

        /// <summary>A level as stored by the sliders: clamped to 0..1 and snapped to Step (NaN reads as 0).</summary>
        public static float Snap(float level)
        {
            if (float.IsNaN(level)) return 0f;
            return Mathf.Clamp01(Mathf.Round(Mathf.Clamp01(level) / Step) * Step);
        }

        /// <summary>The level as a whole percentage (the sliders' text and tests).</summary>
        public static int Percent(float level) => Mathf.RoundToInt(Snap(level) * 100f);

        /// <summary>Gain of the music now (SaveData.MusicVolume).</summary>
        public static float MusicGain => Gain(SaveData.MusicVolume);

        /// <summary>Gain of the sound effects now (SaveData.SfxVolume).</summary>
        public static float SfxGain => Gain(SaveData.SfxVolume);

        /// <summary>The music level is 0 % (MusicPlayer stops the music).</summary>
        public static bool MusicMuted => IsMuted(SaveData.MusicVolume);

        /// <summary>The sound effects level is 0 % (Sfx.Muted).</summary>
        public static bool SfxMuted => IsMuted(SaveData.SfxVolume);
    }
}
