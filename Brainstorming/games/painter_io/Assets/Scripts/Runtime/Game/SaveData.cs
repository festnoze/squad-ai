// Owned by BI since wave B-2 (written by B0a). Contract 11.5 (+ 25.1 Biome): persistent settings, stats and tutorial flags (PlayerPrefs keys "pio.<Name>").
// Wave C (game-flow): TutSelfCrossDone (the self-crossing lesson of rules-01) and the MemoryOnly test scope.
// Wave D-2 (traits-infra, docs/BIOME_TRAITS.md section 5): BiomeRulesOn (the Options toggle "Regles des biomes", OFF =
// "Regles classiques") and TraitMatrix (the hidden trait matrix, canonical text of BiomeTraitTable, "" = the table) with
// ResetTraitMatrix; TuningModified also covers a matrix that differs from the table (BiomeRulesOn does not).
// Rule v2.0 (contract 35, powers): the biome holds no power any more. Every power is saved by PowerSettings through the generic
// GetPower* / SetPower* accessors below (keys "pio.Pw.<name>"); LassoOn and SparkFactor now read and write that storage, BiomeRulesOn
// and TraitMatrix are retired from gameplay (kept only so the old menu code compiles), and TuningModified is always false (a power
// never marks a round as modified; only the command line does, LaunchArgs.HasTuningOverride).
// 2026-12-02: the on/off sound switch became two levels, MusicVolume and SfxVolume (0..1, keys "pio.MusicVolume" and
// "pio.SfxVolume", default 1 = the old mix); a save whose old "pio.SoundOn" was off starts with both at 0. SoundOn stays as
// a derived property for its old callers (the pause panel).
// Every PlayerPrefs access is wrapped in try/catch and falls back to the default. Values are cached in memory after the
// first read (only this class writes these keys), so per-frame readers (Palette, Sfx) cost nothing.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public static class SaveData
    {
        public const string Prefix = "pio.";
        public const bool DefaultAutoZoomOn = true;
        public const float DefaultCameraZoom = 2f;
        public const float MinCameraZoom = 1f, MaxCameraZoom = 3f;

        // Test-setting ranges (contract 15.2).
        public const float SparkFactorMin = 1.4f, SparkFactorMax = 3.0f, SparkFactorStep = 0.1f;
        public const float RingDelayMin = 10f, RingDelayMax = 30f, RingDelayStep = 5f;
        /// <summary>
        /// Rule v1.7 (contract 31): the round time is only the ultimate limit of a country round (the goal is to conquer
        /// 100 %): 5, 10 or 15 minutes, 15 by default. A value saved by an older version (60 / 90 / 120 s, below the first
        /// choice) reads as the default.
        /// </summary>
        public static readonly float[] RoundSecondsChoices = { 300f, 600f, 900f };
        public const float DefaultRoundSeconds = 900f;

        /// <summary>Raised after every setter (also when the value did not change).</summary>
        public static event Action Changed;

        /// <summary>Default levels of the music and of the sound effects: 1 = the mix of the game before the volume sliders.</summary>
        public const float DefaultMusicVolume = 1f, DefaultSfxVolume = 1f;

        /// <summary>Key (without the prefix) of the old on/off sound switch, read once to migrate it to the two levels.</summary>
        public const string LegacySoundOnKey = "SoundOn";

        private static readonly FloatPref musicVolume = new FloatPref("MusicVolume", DefaultMusicVolume, 0f, 1f);
        private static readonly FloatPref sfxVolume = new FloatPref("SfxVolume", DefaultSfxVolume, 0f, 1f);
        private static bool volumesMigrated;
        private static float mutedMusic = -1f, mutedSfx = -1f;
        private static readonly BoolPref hapticsOn = new BoolPref("HapticsOn", true);
        private static readonly BoolPref autoZoomOn = new BoolPref("AutoZoomOn", DefaultAutoZoomOn);
        private static readonly BoolPref charactersOn = new BoolPref("CharactersOn", true);
        private static readonly BoolPref skillTreeShowLocked = new BoolPref("SkillTreeShowLocked", false);   // hidden by default (designer, 2026-12-04)
        private static readonly BoolPref showFps = new BoolPref("ShowFps", false);
        private static readonly IntPref language = new IntPref("Language", 0, 0, 1);
        private static readonly IntPref quality = new IntPref("Quality", 0, 0, 3);
        private static readonly IntPref colorIndex = new IntPref("ColorIndex", 0, 0, 3);
        private static readonly IntPref biome = new IntPref("Biome", 0, 0, BiomeTheme.Count - 1);
        private static readonly FloatPref bestArea = new FloatPref("BestArea", 0f, 0f, 100f);
        private static readonly IntPref wins = new IntPref("Wins", 0, 0, int.MaxValue);
        private static readonly IntPref roundsPlayed = new IntPref("RoundsPlayed", 0, 0, int.MaxValue);
        private static readonly BoolPref tutExitDone = new BoolPref("TutExitDone", false);
        private static readonly BoolPref tutCutDone = new BoolPref("TutCutDone", false);
        private static readonly BoolPref tutLassoDone = new BoolPref("TutLassoDone", false);
        private static readonly BoolPref tutSelfCrossDone = new BoolPref("TutSelfCrossDone", false);
        // The stored range is wider than the choices so an old saved value survives the clamp and is migrated by the getter.
        private static readonly FloatPref roundSeconds = new FloatPref("RoundSeconds", DefaultRoundSeconds, 0f, 3600f);
        private static readonly FloatPref ringDelay = new FloatPref("RingDelay", (float)Tuning.LassoFirstSpawn, RingDelayMin, RingDelayMax);
        private static readonly BoolPref biomeRulesOn = new BoolPref("BiomeRulesOn", true);
        private static readonly StringPref traitMatrix = new StringPref("TraitMatrix", "", BiomeTraitTable.CanonicalMatrix);
        private static readonly FloatPref cameraZoom = new FloatPref("CameraZoomV3", DefaultCameraZoom, MinCameraZoom, MaxCameraZoom);
        private static bool cameraZoomMigrated;
        private static readonly IntPref miniMapSize = new IntPref("MiniMapSize", MiniMap.DefaultSize, 0, 2);

        /// <summary>The size of the in-round mini-map: 0 small, 1 medium (default), 2 large (MiniMap.Sides).</summary>
        public static int MiniMapSize { get => miniMapSize.Get(); set => Set(miniMapSize, value); }

        // Stored raw (no scan of the pictures folder when the preference is read): GroundPictures.Canonical validates it
        // where it is used.
        private static readonly StringPref groundPicture = new StringPref("GroundChoice", GroundPictures.DefaultChoice, null);

        /// <summary>The picture of the free ground (GroundPictures: "random", "auto", "classic" or the file name of a picture).</summary>
        public static string GroundPicture { get => groundPicture.Get(); set => Set(groundPicture, value ?? GroundPictures.DefaultChoice); }

        /// <summary>Gameplay zoom, from 1 to 3.</summary>
        public static float CameraZoom
        {
            get
            {
                if (!cameraZoomMigrated)
                {
                    cameraZoomMigrated = true;
                    try
                    {
                        if (!PlayerPrefs.HasKey(Prefix + "CameraZoomV3"))
                        {
                            if (PlayerPrefs.HasKey(Prefix + "CameraZoomRescaled"))
                                cameraZoom.Set(CameraRig.ZoomFromPreviousScale(PlayerPrefs.GetFloat(Prefix + "CameraZoomRescaled")));
                            else if (PlayerPrefs.HasKey(Prefix + "CameraZoomPrecise"))
                                cameraZoom.Set(CameraRig.ZoomForMagnification(PlayerPrefs.GetFloat(Prefix + "CameraZoomPrecise")));
                            else if (PlayerPrefs.HasKey(Prefix + "CameraZoom"))
                                cameraZoom.Set(CameraRig.ZoomForMagnification(PlayerPrefs.GetInt(Prefix + "CameraZoom")));
                        }
                    }
                    catch (Exception) { }
                }
                return cameraZoom.Get();
            }
            set { cameraZoomMigrated = true; Set(cameraZoom, value); }
        }

        public static bool AutoZoomOn { get => autoZoomOn.Get(); set => Set(autoZoomOn, value); }
        public static bool CharactersOn { get => charactersOn.Get(); set => Set(charactersOn, value); }

        /// <summary>
        /// Skill tree screen: true (default) shows every node; false hides the locked ones, so only the owned nodes and
        /// the nodes that can be bought next show (the button at the top of the screen).
        /// </summary>
        public static bool SkillTreeShowLocked { get => skillTreeShowLocked.Get(); set => Set(skillTreeShowLocked, value); }

        /// <summary>
        /// Admin option "Affichage du nombre d'images par seconde" / "Show frames per second" (default off, key "pio.ShowFps"):
        /// the frames per second label at the top left of every screen (FpsCounter). A pure display preference, deliberately
        /// outside the "Pw." power storage: no preset, no PowerSettings.ResetToDefaults, no round config or fingerprint reads it.
        /// </summary>
        public static bool ShowFps { get => showFps.Get(); set => Set(showFps, value); }

        /// <summary>
        /// The music level, 0..1 (Options "Musique"; default 1 = the music as loud as before the sliders). MusicPlayer
        /// follows it live through AudioLevels.MusicGain; 0 stops the music.
        /// </summary>
        public static float MusicVolume
        {
            get { MigrateVolumes(); return musicVolume.Get(); }
            set { MigrateVolumes(); Set(musicVolume, value); }
        }

        /// <summary>
        /// The sound effects level, 0..1 (Options "Bruitages"; default 1). Sfx scales every clip, loop and ambience by
        /// AudioLevels.SfxGain; 0 mutes the effects (Sfx.Muted).
        /// </summary>
        public static float SfxVolume
        {
            get { MigrateVolumes(); return sfxVolume.Get(); }
            set { MigrateVolumes(); Set(sfxVolume, value); }
        }

        /// <summary>
        /// The old on/off sound switch, kept for its callers (the pause panel's switch, older tests): true while either
        /// level is above 0 % (AudioLevels.IsMuted). Setting false mutes both levels (they are remembered for the
        /// session); setting true while both are 0 brings the remembered levels back, or the defaults. No key of its own any more (the old "pio.SoundOn" is
        /// only read once by the migration).
        /// </summary>
        public static bool SoundOn
        {
            get => !AudioLevels.IsMuted(MusicVolume) || !AudioLevels.IsMuted(SfxVolume);
            set
            {
                bool on = SoundOn;
                if (value == on)
                {
                    RaiseChanged();
                    return;
                }
                Batch(() =>
                {
                    if (!value)
                    {
                        mutedMusic = MusicVolume;
                        mutedSfx = SfxVolume;
                        MusicVolume = 0f;
                        SfxVolume = 0f;
                    }
                    else
                    {
                        bool remembered = !AudioLevels.IsMuted(mutedMusic) || !AudioLevels.IsMuted(mutedSfx);
                        MusicVolume = remembered ? Mathf.Max(0f, mutedMusic) : DefaultMusicVolume;
                        SfxVolume = remembered ? Mathf.Max(0f, mutedSfx) : DefaultSfxVolume;
                    }
                });
            }
        }

        /// <summary>
        /// The levels a save from before the volume sliders starts with: both 0 when its sound switch was off, else null
        /// (the defaults). legacySoundOn: the stored value of the old switch, null when it was never stored. Pure (tests).
        /// </summary>
        public static float? MigratedVolume(bool? legacySoundOn)
        {
            return legacySoundOn.HasValue && !legacySoundOn.Value ? 0f : (float?)null;
        }

        /// <summary>
        /// Once per cache load: a save with neither level stored but with the old switch stored OFF starts with both levels
        /// at 0 (written like any setting, so it happens once). A save that already has a level is never migrated again.
        /// </summary>
        private static void MigrateVolumes()
        {
            if (volumesMigrated) return;
            volumesMigrated = true;
            try
            {
                if (PlayerPrefs.HasKey(Prefix + "MusicVolume") || PlayerPrefs.HasKey(Prefix + "SfxVolume")) return;
                bool? legacy = null;
                if (PlayerPrefs.HasKey(Prefix + LegacySoundOnKey)) legacy = PlayerPrefs.GetInt(Prefix + LegacySoundOnKey, 1) != 0;
                float? level = MigratedVolume(legacy);
                if (!level.HasValue) return;
                musicVolume.Set(level.Value);
                sfxVolume.Set(level.Value);
            }
            catch (Exception) { }
        }

        /// <summary>Default true.</summary>
        public static bool HapticsOn { get => hapticsOn.Get(); set => Set(hapticsOn, value); }

        /// <summary>Default FALSE. Rule v2.0: the Lasso power switch of PowerSettings (a charge at every exit from the domain).</summary>
        public static bool LassoOn
        {
            get => PowerSettings.IsOn(PowerIds.Lasso);
            set => PowerSettings.SetOn(PowerIds.Lasso, value);
        }

        /// <summary>0 FR (default), 1 EN; Strings.Language reads and writes it.</summary>
        public static int Language { get => language.Get(); set => Set(language, value); }

        /// <summary>0 Auto (default), 1 High, 2 Medium, 3 Low.</summary>
        public static int Quality { get => quality.Get(); set => Set(quality, value); }

        /// <summary>0..3, default 0 (the human's palette color).</summary>
        public static int ColorIndex { get => colorIndex.Get(); set => Set(colorIndex, value); }

        /// <summary>Contract 25.1: the biome picked in the menu (BiomeId as int: 0 Liquid (default), 1 Fire, 2 Electric, 3 Air,
        /// 4 Virus; ranged on BiomeTheme.Count - 1, so a stored 3 or 4 survives a restart).</summary>
        public static int Biome { get => biome.Get(); set => Set(biome, value); }

        /// <summary>Best human area percent (alive at round end, or FinalCells when eliminated).</summary>
        public static float BestArea { get => bestArea.Get(); set => Set(bestArea, value); }

        /// <summary>Rounds where the human has rank 1, shared included.</summary>
        public static int Wins { get => wins.Get(); set => Set(wins, value); }

        public static int RoundsPlayed { get => roundsPlayed.Get(); set => Set(roundsPlayed, value); }

        public static bool TutExitDone { get => tutExitDone.Get(); set => Set(tutExitDone, value); }

        public static bool TutCutDone { get => tutCutDone.Get(); set => Set(tutCutDone, value); }

        public static bool TutLassoDone { get => tutLassoDone.Get(); set => Set(tutLassoDone, value); }

        /// <summary>
        /// Wave C (rules-01): the self-crossing lesson (bubble tut.selfcross at the first unchased return after an
        /// uncharged crossing of the own trail) was shown. Default false.
        /// </summary>
        public static bool TutSelfCrossDone { get => tutSelfCrossDone.Get(); set => Set(tutSelfCrossDone, value); }

        /// <summary>
        /// Tests only. While true, the setters update the in-memory cache and raise Changed but never write PlayerPrefs,
        /// and Flush does nothing, so a test can set flags and settings without touching the player's saved data.
        /// Every change of the value drops the cache: turning it off brings the PlayerPrefs values back.
        /// </summary>
        public static bool MemoryOnly
        {
            get => memoryOnly;
            set
            {
                if (memoryOnly == value) return;
                memoryOnly = value;
                ReloadCache();
            }
        }

        private static bool memoryOnly;

        /// <summary>Rule v2.0: the base value "spark speed factor" of PowerSettings, default 1.8, range 1.4..3.0 step 0.1 (not a test setting any more).</summary>
        public static float SparkFactor
        {
            get => (float)PowerSettings.GetValue(PowerIds.SparkSpeed, PowerIds.Factor);
            set => PowerSettings.SetValue(PowerIds.SparkSpeed, PowerIds.Factor, value);
        }

        /// <summary>
        /// Test setting, default 900 (300 / 600 / 900 s: snapped to the nearest choice). Rule v1.7: a stored value below the
        /// first choice is a pre-v1.7 save (60 / 90 / 120 s) and reads as DefaultRoundSeconds.
        /// </summary>
        public static float RoundSeconds
        {
            get => MigrateRoundSeconds(roundSeconds.Get());
            set => Set(roundSeconds, SnapChoice(value));
        }

        /// <summary>The round time a stored value stands for: DefaultRoundSeconds for a pre-v1.7 value, else the nearest choice.</summary>
        public static float MigrateRoundSeconds(float stored)
        {
            if (float.IsNaN(stored) || float.IsInfinity(stored) || stored < RoundSecondsChoices[0] - 0.5f) return DefaultRoundSeconds;
            return SnapChoice(stored);
        }

        /// <summary>Test setting, default 15 (10..30 step 5).</summary>
        public static float RingDelay
        {
            get => ringDelay.Get();
            set => Set(ringDelay, Snap(value, RingDelayMin, RingDelayMax, RingDelayStep));
        }

        /// <summary>
        /// Wave D-2 (BIOME_TRAITS 5): the Options toggle "Regles des biomes" (default true). RETIRED by rule v2.0: nothing in
        /// gameplay reads it any more (a biome holds no power); it only keeps the old menu code compiling.
        /// </summary>
        public static bool BiomeRulesOn { get => biomeRulesOn.Get(); set => Set(biomeRulesOn, value); }

        /// <summary>
        /// Wave D-2 (BIOME_TRAITS 5): the hidden trait matrix (trait -> set of biomes) as canonical text of
        /// BiomeTraitTable ("Id=letters;...", only the rows that differ from the table); "" = the default table. RETIRED by
        /// rule v2.0: nothing in gameplay reads it any more; it only keeps the old matrix panel compiling.
        /// </summary>
        public static string TraitMatrix { get => traitMatrix.Get(); set => Set(traitMatrix, value ?? ""); }

        /// <summary>The trait matrix differs from the default table (a test setting: stats are not saved then).</summary>
        public static bool TraitMatrixModified => !string.IsNullOrEmpty(TraitMatrix);

        /// <summary>Restores the default trait table (the matrix "Reinitialiser" button).</summary>
        public static void ResetTraitMatrix()
        {
            Set(traitMatrix, "");
        }

        /// <summary>
        /// Rule v2.0: always false. Every round counts for the stats and the country wins whatever the saved powers and
        /// settings; only the command line (LaunchArgs.HasTuningOverride) keeps marking a round as modified.
        /// </summary>
        public static bool TuningModified => false;

        /// <summary>Restores the round time and the (unused) ring delay to their defaults and the spark speed factor to Tuning's.</summary>
        public static void ResetTestSettings()
        {
            PowerSettings.SetValue(PowerIds.SparkSpeed, PowerIds.Factor, Tuning.SparkSpeedFactor);
            roundSeconds.Set(DefaultRoundSeconds);
            ringDelay.Set((float)Tuning.LassoFirstSpawn);
            RaiseChanged();
        }

        /// <summary>Restore game options and powers to their defaults.</summary>
        public static void ResetOptionsAndPowers()
        {
            Batch(() =>
            {
                MusicVolume = DefaultMusicVolume;
                SfxVolume = DefaultSfxVolume;
                HapticsOn = true;
                AutoZoomOn = DefaultAutoZoomOn;
                CharactersOn = true;
                CameraZoom = DefaultCameraZoom;
                MiniMapSize = MiniMap.DefaultSize;
                GroundPicture = GroundPictures.DefaultChoice;
                Strings.Language = Strings.French;
                Quality = 0;
                ColorIndex = 0;
                Biome = 0;
                RoundSeconds = DefaultRoundSeconds;
                RingDelay = (float)Tuning.LassoFirstSpawn;
                BiomeRulesOn = true;
                TraitMatrix = "";
                ShowFps = false;
                PowerSettings.ResetToDefaults();
            });
        }

        /// <summary>PlayerPrefs.Save: when Options close, when Results appear, on OnApplicationPause(true).</summary>
        public static void Flush()
        {
            if (memoryOnly) return;
            try
            {
                PlayerPrefs.Save();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] SaveData.Flush failed: " + e.Message);
            }
        }

        /// <summary>
        /// Drops the in-memory cache so the next read comes from PlayerPrefs again (tests that edit PlayerPrefs
        /// directly). Not needed in normal play.
        /// </summary>
        public static void ReloadCache()
        {
            musicVolume.Invalidate(); sfxVolume.Invalidate(); hapticsOn.Invalidate(); autoZoomOn.Invalidate(); language.Invalidate();
            quality.Invalidate(); colorIndex.Invalidate(); biome.Invalidate(); bestArea.Invalidate(); wins.Invalidate();
            roundsPlayed.Invalidate(); tutExitDone.Invalidate(); tutCutDone.Invalidate(); tutLassoDone.Invalidate();
            tutSelfCrossDone.Invalidate(); roundSeconds.Invalidate(); ringDelay.Invalidate();
            biomeRulesOn.Invalidate(); traitMatrix.Invalidate(); cameraZoom.Invalidate(); charactersOn.Invalidate();
            miniMapSize.Invalidate();
            groundPicture.Invalidate();
            skillTreeShowLocked.Invalidate();
            showFps.Invalidate();
            cameraZoomMigrated = false;
            volumesMigrated = false;
            mutedMusic = mutedSfx = -1f;
            foreach (BoolPref p in powerBools.Values) p.Invalidate();
            foreach (FloatPref p in powerFloats.Values) p.Invalidate();
            foreach (IntPref p in powerInts.Values) p.Invalidate();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Rule v2.0 (contract 35): generic storage of the powers (PowerSettings). Keys "pio.Pw.<name>"; each name is created on
        // first use with its default and range (the caller passes the same ones every time).

        private static readonly Dictionary<string, BoolPref> powerBools = new Dictionary<string, BoolPref>();
        private static readonly Dictionary<string, FloatPref> powerFloats = new Dictionary<string, FloatPref>();
        private static readonly Dictionary<string, IntPref> powerInts = new Dictionary<string, IntPref>();
        private static int batchDepth;
        private static bool batchPending;

        /// <summary>A saved power flag (PowerSettings).</summary>
        public static bool GetPowerBool(string name, bool defaultValue) => PowerBoolPref(name, defaultValue).Get();

        /// <summary>Saves a power flag and raises Changed (once per Batch).</summary>
        public static void SetPowerBool(string name, bool defaultValue, bool value) => Set(PowerBoolPref(name, defaultValue), value);

        /// <summary>A saved power value, clamped to [min, max] (NaN and infinity read as the default).</summary>
        public static float GetPowerFloat(string name, float defaultValue, float min, float max) => PowerFloatPref(name, defaultValue, min, max).Get();

        /// <summary>Saves a power value (clamped) and raises Changed (once per Batch).</summary>
        public static void SetPowerFloat(string name, float defaultValue, float min, float max, float value) => Set(PowerFloatPref(name, defaultValue, min, max), value);

        /// <summary>A saved power choice index, clamped to [min, max].</summary>
        public static int GetPowerInt(string name, int defaultValue, int min, int max) => PowerIntPref(name, defaultValue, min, max).Get();

        /// <summary>Saves a power choice index (clamped) and raises Changed (once per Batch).</summary>
        public static void SetPowerInt(string name, int defaultValue, int min, int max, int value) => Set(PowerIntPref(name, defaultValue, min, max), value);

        /// <summary>Runs the action and raises Changed once at the end instead of once per setter (presets, reset).</summary>
        public static void Batch(Action action)
        {
            batchDepth++;
            try
            {
                action();
            }
            finally
            {
                batchDepth--;
            }
            if (batchDepth == 0 && batchPending)
            {
                batchPending = false;
                RaiseChanged();
            }
        }

        private static BoolPref PowerBoolPref(string name, bool defaultValue)
        {
            if (!powerBools.TryGetValue(name, out BoolPref pref))
            {
                pref = new BoolPref("Pw." + name, defaultValue);
                powerBools[name] = pref;
            }
            return pref;
        }

        private static FloatPref PowerFloatPref(string name, float defaultValue, float min, float max)
        {
            if (!powerFloats.TryGetValue(name, out FloatPref pref))
            {
                pref = new FloatPref("Pw." + name, defaultValue, min, max);
                powerFloats[name] = pref;
            }
            return pref;
        }

        private static IntPref PowerIntPref(string name, int defaultValue, int min, int max)
        {
            if (!powerInts.TryGetValue(name, out IntPref pref))
            {
                pref = new IntPref("Pw." + name, defaultValue, min, max);
                powerInts[name] = pref;
            }
            return pref;
        }

        private static void Set<T>(Pref<T> pref, T value)
        {
            pref.Set(value);
            RaiseChanged();
        }

        private static void RaiseChanged()
        {
            if (batchDepth > 0)
            {
                batchPending = true;
                return;
            }
            Action handler = Changed;
            if (handler == null) return;
            foreach (Delegate d in handler.GetInvocationList())
            {
                try
                {
                    ((Action)d)();
                }
                catch (Exception e)
                {
                    Debug.LogError("[PainterIO] SaveData.Changed subscriber failed: " + e);
                }
            }
        }

        private static float Snap(float value, float min, float max, float step)
        {
            if (float.IsNaN(value)) value = min;
            value = Mathf.Clamp(value, min, max);
            return Mathf.Clamp(min + Mathf.Round((value - min) / step) * step, min, max);
        }

        private static float SnapChoice(float value)
        {
            float best = DefaultRoundSeconds;
            float bestDistance = float.MaxValue;
            foreach (float c in RoundSecondsChoices)
            {
                float d = Mathf.Abs(c - value);
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = c;
                }
            }
            return best;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Cached preferences.

        private abstract class Pref<T>
        {
            protected readonly string Key;
            protected readonly T Default;
            private bool loaded;
            private T value;

            protected Pref(string name, T defaultValue)
            {
                Key = Prefix + name;
                Default = defaultValue;
            }

            public T Get()
            {
                if (!loaded)
                {
                    try
                    {
                        value = Sanitize(PlayerPrefs.HasKey(Key) ? Read() : Default);
                    }
                    catch (Exception)
                    {
                        value = Default;
                    }
                    loaded = true;
                }
                return value;
            }

            public void Set(T v)
            {
                value = Sanitize(v);
                loaded = true;
                if (memoryOnly) return;   // tests only: the cache holds the value, PlayerPrefs stay untouched
                try
                {
                    Write(value);
                }
                catch (Exception e)
                {
                    Debug.LogWarning("[PainterIO] SaveData could not write " + Key + ": " + e.Message);
                }
            }

            public void Invalidate()
            {
                loaded = false;
            }

            protected abstract T Read();
            protected abstract void Write(T v);
            protected virtual T Sanitize(T v) => v;
        }

        private sealed class BoolPref : Pref<bool>
        {
            public BoolPref(string name, bool defaultValue) : base(name, defaultValue) { }
            protected override bool Read() => PlayerPrefs.GetInt(Key, Default ? 1 : 0) != 0;
            protected override void Write(bool v) => PlayerPrefs.SetInt(Key, v ? 1 : 0);
        }

        private sealed class IntPref : Pref<int>
        {
            private readonly int min, max;

            public IntPref(string name, int defaultValue, int min, int max) : base(name, defaultValue)
            {
                this.min = min;
                this.max = max;
            }

            protected override int Read() => PlayerPrefs.GetInt(Key, Default);
            protected override void Write(int v) => PlayerPrefs.SetInt(Key, v);
            protected override int Sanitize(int v) => v < min ? min : (v > max ? max : v);
        }

        private sealed class StringPref : Pref<string>
        {
            private readonly Func<string, string> canonical;

            public StringPref(string name, string defaultValue, Func<string, string> canonical) : base(name, defaultValue)
            {
                this.canonical = canonical;
            }

            protected override string Read() => PlayerPrefs.GetString(Key, Default);
            protected override void Write(string v) => PlayerPrefs.SetString(Key, v);

            protected override string Sanitize(string v)
            {
                if (v == null) return Default;
                try
                {
                    return canonical != null ? canonical(v) ?? Default : v;
                }
                catch (Exception)
                {
                    return Default;
                }
            }
        }

        private sealed class FloatPref : Pref<float>
        {
            private readonly float min, max;

            public FloatPref(string name, float defaultValue, float min, float max) : base(name, defaultValue)
            {
                this.min = min;
                this.max = max;
            }

            protected override float Read() => PlayerPrefs.GetFloat(Key, Default);
            protected override void Write(float v) => PlayerPrefs.SetFloat(Key, v);
            protected override float Sanitize(float v) => float.IsNaN(v) || float.IsInfinity(v) ? Default : Mathf.Clamp(v, min, max);
        }
    }
}
