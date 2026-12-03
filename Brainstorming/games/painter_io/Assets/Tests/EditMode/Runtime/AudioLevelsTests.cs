// Options sound levels (2026-12-02): the two saved levels SaveData.MusicVolume / SfxVolume (defaults, clamping, the
// derived SoundOn of the pause panel), the migration of the old on/off switch ("pio.SoundOn" off -> both levels at 0), the
// level to gain curve of AudioLevels, the speaker icon choice of the rows and the two Options rows themselves.
// Every test runs with SaveData.MemoryOnly (the settings are never written); the migration tests set the old key in
// PlayerPrefs directly and restore the three keys afterwards.
using NUnit.Framework;
using PainterIO.Runtime;
using UnityEngine;

namespace PainterIO.Tests
{
    public class AudioLevelsTests
    {
        private static readonly string[] Keys =
        {
            SaveData.Prefix + "MusicVolume", SaveData.Prefix + "SfxVolume", SaveData.Prefix + SaveData.LegacySoundOnKey,
        };

        private bool memoryOnlyBefore;
        private bool[] had;
        private float[] floats;
        private int legacyInt;

        [SetUp]
        public void SetUp()
        {
            memoryOnlyBefore = SaveData.MemoryOnly;
            had = new bool[Keys.Length];
            floats = new float[Keys.Length];
            for (int i = 0; i < Keys.Length; i++)
            {
                had[i] = PlayerPrefs.HasKey(Keys[i]);
                if (had[i] && i < 2) floats[i] = PlayerPrefs.GetFloat(Keys[i]);
            }
            legacyInt = had[2] ? PlayerPrefs.GetInt(Keys[2]) : 1;
            foreach (string k in Keys) PlayerPrefs.DeleteKey(k);
            SaveData.MemoryOnly = true;
            SaveData.ReloadCache();
        }

        [TearDown]
        public void TearDown()
        {
            foreach (string k in Keys) PlayerPrefs.DeleteKey(k);
            for (int i = 0; i < 2; i++)
                if (had[i]) PlayerPrefs.SetFloat(Keys[i], floats[i]);
            if (had[2]) PlayerPrefs.SetInt(Keys[2], legacyInt);
            SaveData.MemoryOnly = memoryOnlyBefore;
            SaveData.ReloadCache();
        }

        [Test]
        public void Levels_DefaultToTheOldMixAndClamp()
        {
            Assert.AreEqual(1f, SaveData.DefaultMusicVolume);
            Assert.AreEqual(1f, SaveData.DefaultSfxVolume);
            Assert.AreEqual(SaveData.DefaultMusicVolume, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-6f);
            Assert.AreEqual(1f, AudioLevels.MusicGain, 1e-6f, "the default music level sounds as before the sliders");
            Assert.AreEqual(1f, AudioLevels.SfxGain, 1e-6f, "the default effects level sounds as before the sliders");
            Assert.IsTrue(SaveData.SoundOn);

            SaveData.MusicVolume = 2f;
            SaveData.SfxVolume = -1f;
            Assert.AreEqual(1f, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(0f, SaveData.SfxVolume, 1e-6f);
            SaveData.MusicVolume = float.NaN;
            Assert.AreEqual(SaveData.DefaultMusicVolume, SaveData.MusicVolume, 1e-6f, "NaN reads as the default");
            SaveData.SfxVolume = 0.42f;
            Assert.AreEqual(0.42f, SaveData.SfxVolume, 1e-6f);
            Assert.IsFalse(PlayerPrefs.HasKey(Keys[1]), "MemoryOnly: nothing written");
        }

        [Test]
        public void Levels_AreIndependentAndRaiseChanged()
        {
            int changes = 0;
            System.Action count = () => changes++;
            SaveData.Changed += count;
            try
            {
                SaveData.MusicVolume = 0.2f;
                SaveData.SfxVolume = 0.9f;
            }
            finally
            {
                SaveData.Changed -= count;
            }
            Assert.AreEqual(2, changes);
            Assert.AreEqual(0.2f, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(0.9f, SaveData.SfxVolume, 1e-6f);
            Assert.IsFalse(AudioLevels.MusicMuted);
            SaveData.MusicVolume = 0f;
            Assert.IsTrue(AudioLevels.MusicMuted);
            Assert.IsFalse(AudioLevels.SfxMuted, "muting the music leaves the effects");
            Assert.IsTrue(SaveData.SoundOn, "the effects still play");
        }

        [Test]
        public void SoundOn_IsDerivedMutesBothAndRestoresThem()
        {
            SaveData.MusicVolume = 0.4f;
            SaveData.SfxVolume = 0.7f;
            SaveData.SoundOn = false;
            Assert.AreEqual(0f, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(0f, SaveData.SfxVolume, 1e-6f);
            Assert.IsFalse(SaveData.SoundOn);
            SaveData.SoundOn = true;
            Assert.AreEqual(0.4f, SaveData.MusicVolume, 1e-6f, "the levels from before the mute come back");
            Assert.AreEqual(0.7f, SaveData.SfxVolume, 1e-6f);

            // Both levels at 0 from the sliders, nothing remembered: the switch brings the defaults back.
            SaveData.ReloadCache();
            SaveData.MusicVolume = 0f;
            SaveData.SfxVolume = 0f;
            Assert.IsFalse(SaveData.SoundOn);
            SaveData.SoundOn = true;
            Assert.AreEqual(SaveData.DefaultMusicVolume, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-6f);
        }

        [Test]
        public void Migration_PureRule()
        {
            Assert.IsNull(SaveData.MigratedVolume(null), "never stored: the defaults");
            Assert.IsNull(SaveData.MigratedVolume(true), "sound was on: the defaults");
            Assert.AreEqual(0f, SaveData.MigratedVolume(false), "sound was off: both levels at 0");
        }

        [Test]
        public void Migration_AnOldSaveWithTheSoundOffStartsMuted()
        {
            PlayerPrefs.SetInt(Keys[2], 0);
            SaveData.ReloadCache();
            Assert.AreEqual(0f, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(0f, SaveData.SfxVolume, 1e-6f);
            Assert.IsFalse(SaveData.SoundOn);
            Assert.IsTrue(AudioLevels.MusicMuted);
            Assert.IsTrue(AudioLevels.SfxMuted);
        }

        [Test]
        public void Migration_AnOldSaveWithTheSoundOnKeepsTheDefaults()
        {
            PlayerPrefs.SetInt(Keys[2], 1);
            SaveData.ReloadCache();
            Assert.AreEqual(SaveData.DefaultMusicVolume, SaveData.MusicVolume, 1e-6f);
            Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-6f);
        }

        [Test]
        public void Migration_NeverOverridesAStoredLevel()
        {
            PlayerPrefs.SetInt(Keys[2], 0);
            PlayerPrefs.SetFloat(Keys[0], 0.6f);
            SaveData.ReloadCache();
            Assert.AreEqual(0.6f, SaveData.MusicVolume, 1e-6f, "the stored music level wins");
            Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-6f, "a save that already has a level is not migrated");
        }

        [Test]
        public void Gain_FollowsTheCurveAndIsMonotonic()
        {
            Assert.AreEqual(0f, AudioLevels.Gain(0f));
            Assert.AreEqual(0f, AudioLevels.Gain(float.NaN));
            Assert.AreEqual(0f, AudioLevels.Gain(-0.5f));
            Assert.AreEqual(1f, AudioLevels.Gain(1f));
            Assert.AreEqual(1f, AudioLevels.Gain(1.5f));
            Assert.AreEqual(Mathf.Pow(0.5f, AudioLevels.CurveExponent), AudioLevels.Gain(0.5f), 1e-5f);
            float previous = 0f;
            for (int p = 1; p <= 100; p++)
            {
                float g = AudioLevels.Gain(p / 100f);
                Assert.Greater(g, previous, "gain rises with the level at " + p + " %");
                previous = g;
            }
        }

        [Test]
        public void Snap_AndMute_UseWholePercents()
        {
            Assert.AreEqual(0.37f, AudioLevels.Snap(0.3712f), 1e-6f);
            Assert.AreEqual(0f, AudioLevels.Snap(0.004f), 1e-6f);
            Assert.AreEqual(1f, AudioLevels.Snap(3f), 1e-6f);
            Assert.AreEqual(0f, AudioLevels.Snap(float.NaN), 1e-6f);
            Assert.AreEqual(45, AudioLevels.Percent(0.449f));
            Assert.IsTrue(AudioLevels.IsMuted(0f));
            Assert.IsTrue(AudioLevels.IsMuted(0.004f));
            Assert.IsTrue(AudioLevels.IsMuted(float.NaN));
            Assert.IsFalse(AudioLevels.IsMuted(0.01f));
        }

        [Test]
        public void Icon_IsTheMutedSpeakerAtZeroOnly()
        {
            Assert.IsTrue(SoundIcons.ShowsMuted(0f));
            Assert.IsFalse(SoundIcons.ShowsMuted(0.01f));
            Assert.IsFalse(SoundIcons.ShowsMuted(1f));
            Assert.AreSame(SoundIcons.SpeakerMuted, SoundIcons.For(0f));
            Assert.AreSame(SoundIcons.Speaker, SoundIcons.For(0.5f));
            Assert.AreSame(SoundIcons.Speaker, SoundIcons.For(1f));
            Assert.AreNotSame(SoundIcons.Speaker, SoundIcons.SpeakerMuted);
            float plain = SoundIcons.Coverage(false), cross = SoundIcons.Coverage(true);
            Assert.That(plain, Is.InRange(0.08f, 0.6f), "the speaker draws something");
            Assert.That(cross, Is.InRange(0.08f, 0.6f), "the muted speaker draws something");
            Assert.AreNotEqual(plain, cross, "the two icons differ");
        }

        [Test]
        public void OptionsRows_WriteTheirLevelAndSwapTheIcon()
        {
            UiRoot ui = UiRoot.Create(null);
            try
            {
                UiVolumeSlider music = ui.Settings.MusicSlider;
                UiVolumeSlider effects = ui.Settings.EffectsSlider;
                Assert.IsNotNull(music);
                Assert.IsNotNull(effects);
                ui.Settings.OnOpened();
                Assert.AreEqual(SaveData.MusicVolume, music.Value, 1e-6f);
                Assert.IsFalse(music.IconMuted);

                music.SetValue(0.634f);
                Assert.AreEqual(0.63f, SaveData.MusicVolume, 1e-5f, "snapped to whole percents");
                Assert.AreEqual(SaveData.DefaultSfxVolume, SaveData.SfxVolume, 1e-6f, "the other row is untouched");

                music.SetValue(0f);
                Assert.AreEqual(0f, SaveData.MusicVolume, 1e-6f);
                Assert.IsTrue(music.IconMuted, "0 %: the muted speaker");
                Assert.AreSame(SoundIcons.SpeakerMuted, music.Icon.sprite);

                music.ToggleMute();
                Assert.AreEqual(0.63f, SaveData.MusicVolume, 1e-5f, "the icon brings the level back");
                Assert.IsFalse(music.IconMuted);
                music.MuteButton.onClick.Invoke();
                Assert.AreEqual(0f, SaveData.MusicVolume, 1e-6f, "the icon button mutes");

                effects.Step(-1);
                Assert.AreEqual(1f - UiVolumeSlider.KeyStep, SaveData.SfxVolume, 1e-5f, "a key step is 10 %");
                SaveData.SfxVolume = 0f;
                ui.Settings.Relabel();
                Assert.IsTrue(effects.IconMuted, "the row follows a level set elsewhere (the pause switch)");
            }
            finally
            {
                Object.DestroyImmediate(ui.gameObject);
            }
        }
    }
}
