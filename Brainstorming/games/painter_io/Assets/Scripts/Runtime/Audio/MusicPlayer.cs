// Music (audio rework phase 1, docs/AUDIO_CREDITS.md): three CC0 looping tracks streamed from Resources/Music. "menu" plays
// in every state that is not a running round (the menu with its attract match, the country screen, the skill tree, the
// results); "game" plays while a real round is played (State Playing in a non-attract session, the ready gate and the
// death beat included); "bonus" (2026-12-03) plays while a bonus level is played (GameDirector.InBonusLevel) and on the
// post-level screen that follows it (GameDirector.InBonusSummary), restarted from its beginning at every bonus level and
// replaced by the game track when bonus.ogg is missing (WithFallback). The tracks cross-fade over CrossFadeSeconds of
// unscaled time, or BonusFadeSeconds while the bonus music is wanted (the 30 s level gets its music at once). At the
// results of a normal round the in-game track fades out and the menu track waits ResultsGapSeconds, so the win or lose
// jingle of Sfx plays alone.
// The music is softer while the game is paused, silent while an ad is on screen (AdService.Showing, on top of the
// AudioListener.volume cut of AdService) and follows the Options music level (SaveData.MusicVolume, 2026-12-02): 0 % stops
// it (MusicEnabled), any other level scales every source volume every frame (AudioLevels.MusicGain). Like Sfx: nothing
// is loaded in batchmode or with -mute, and the focus loss is not handled here (GameDirector auto-pauses the round, which lowers the music like any pause).
// Every decision is a small pure static method (TrackFor, WithFallback, StartsNewBonusLevel, FadeSecondsFor, TargetLevel,
// FadeToward), tested in MusicPlayerTests.
using System;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>The music track wanted at a moment.</summary>
    public enum MusicTrack { None = 0, Menu = 1, Game = 2, Bonus = 3 }

    public sealed class MusicPlayer : MonoBehaviour
    {
        /// <summary>Volume of the menu track at full level (the effects play over it).</summary>
        public static float MenuVolume = 0.5f;

        /// <summary>Volume of the in-game track at full level (a little under the menu track: the effects matter more).</summary>
        public static float GameVolume = 0.4f;

        /// <summary>
        /// Volume of the bonus level track at full level (like the in-game track: the coin effects matter more; bonus.ogg is
        /// levelled to the same -17 LUFS as game.ogg).
        /// </summary>
        public static float BonusVolume = 0.4f;

        /// <summary>Factor applied to the music while the game is paused.</summary>
        public static float PausedFactor = 0.35f;

        /// <summary>Real seconds of the cross-fade between the tracks (and of the fades in and out).</summary>
        public static float CrossFadeSeconds = 0.8f;

        /// <summary>
        /// Real seconds of every fade while the bonus music is wanted (a bonus level or its post-level screen): the bonus
        /// track comes in, and the track it replaces goes out, this fast, so the 30 s level gets its music at once. Leaving
        /// the bonus screens fades over CrossFadeSeconds again.
        /// </summary>
        public static float BonusFadeSeconds = 0.3f;

        /// <summary>Real seconds of silence at the results before the menu track comes back (the jingle plays alone).</summary>
        public static float ResultsGapSeconds = 1.5f;

        /// <summary>Resources paths of the tracks (Assets/Resources/Music/menu.ogg, game.ogg and bonus.ogg).</summary>
        public const string MenuResource = "Music/menu";
        public const string GameResource = "Music/game";
        public const string BonusResource = "Music/bonus";

        /// <summary>The live MusicPlayer (null before GameDirector built it or after it was destroyed).</summary>
        public static MusicPlayer Instance { get; private set; }

        /// <summary>Batchmode or -mute: no clip is loaded and nothing ever plays.</summary>
        public bool HardMuted { get; private set; }

        /// <summary>
        /// The track currently wanted (None at boot and during the results gap), after the fallback of a missing bonus clip
        /// (Game in place of Bonus). Under HardMuted no clip is loaded and nothing plays: it reports the wanted track as is.
        /// </summary>
        public MusicTrack Current { get; private set; }

        private GameDirector director;
        private AudioSource menuSource, gameSource, bonusSource;
        private float menuLevel, gameLevel, bonusTrackLevel;
        private GameSession lastBonusSession;   // the bonus level whose music was started (null outside the bonus screens)
        private bool enabledCached = true;
        private GameState lastState = GameState.Boot;
        private float stateSeconds;
        private bool updateErrorLogged, tornDown;

        // ------------------------------------------------------------------------------------------------------------
        // Pure decisions (tested).

        /// <summary>
        /// The track for a game state. realRound: the current session is a real round (not the attract match behind the
        /// menu). secondsInState: real seconds since the state was entered (only the results use it).
        /// </summary>
        public static MusicTrack TrackFor(GameState state, bool realRound, float secondsInState)
        {
            return TrackFor(state, realRound, false, secondsInState);
        }

        /// <summary>
        /// The track for a game state. bonusLevel: the current session is a bonus level (GameDirector.InBonusLevel while
        /// Playing, InBonusSummary at the Results): the level plays the bonus track and its post-level screen keeps it,
        /// without the results gap. The attract match is never a bonus level (realRound false wins).
        /// </summary>
        public static MusicTrack TrackFor(GameState state, bool realRound, bool bonusLevel, float secondsInState)
        {
            switch (state)
            {
                case GameState.Playing:
                    if (!realRound) return MusicTrack.Menu;
                    return bonusLevel ? MusicTrack.Bonus : MusicTrack.Game;
                case GameState.Menu: return MusicTrack.Menu;
                case GameState.Results:
                    if (bonusLevel) return MusicTrack.Bonus;
                    return secondsInState >= ResultsGapSeconds ? MusicTrack.Menu : MusicTrack.None;
                default: return MusicTrack.None;
            }
        }

        /// <summary>The track that really plays: the game track in place of the bonus track when bonus.ogg is missing.</summary>
        public static MusicTrack WithFallback(MusicTrack wanted, bool bonusClipAvailable)
        {
            return wanted == MusicTrack.Bonus && !bonusClipAvailable ? MusicTrack.Game : wanted;
        }

        /// <summary>
        /// True on the first frame of a new bonus level (its music then restarts from the beginning): a bonus level is
        /// being played and its session is not the one whose music was last started.
        /// </summary>
        public static bool StartsNewBonusLevel(object lastBonusSession, object session, bool inBonusLevel)
        {
            return inBonusLevel && session != null && !ReferenceEquals(session, lastBonusSession);
        }

        /// <summary>The fade time of every track: BonusFadeSeconds while the bonus music is wanted, else CrossFadeSeconds.</summary>
        public static float FadeSecondsFor(bool bonusMusic)
        {
            return bonusMusic ? BonusFadeSeconds : CrossFadeSeconds;
        }

        /// <summary>
        /// The target level (0..1, before the track volume) of one track: 0 when it is not the wanted one, when the music
        /// is off or while an ad shows; PausedFactor while paused; 1 otherwise.
        /// </summary>
        public static float TargetLevel(MusicTrack track, MusicTrack wanted, bool musicEnabled, bool paused, bool adShowing)
        {
            if (track == MusicTrack.None || track != wanted || !musicEnabled || adShowing) return 0f;
            return paused ? Mathf.Clamp01(PausedFactor) : 1f;
        }

        /// <summary>
        /// One fade step: moves level toward target at the speed of a full 0..1 fade in fadeSeconds (linear). A
        /// non-positive fade time or a negative, NaN or infinite delta behaves as a jump or as no time at all.
        /// </summary>
        public static float FadeToward(float level, float target, float deltaSeconds, float fadeSeconds)
        {
            if (float.IsNaN(deltaSeconds) || float.IsInfinity(deltaSeconds) || deltaSeconds < 0f) deltaSeconds = 0f;
            if (!(fadeSeconds > 0f)) return target;
            return Mathf.MoveTowards(level, target, deltaSeconds / fadeSeconds);
        }

        /// <summary>The configured volume of a track at full level.</summary>
        public static float VolumeOf(MusicTrack track)
        {
            switch (track)
            {
                case MusicTrack.Menu: return Mathf.Clamp01(MenuVolume);
                case MusicTrack.Game: return Mathf.Clamp01(GameVolume);
                case MusicTrack.Bonus: return Mathf.Clamp01(BonusVolume);
                default: return 0f;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Factory and lifecycle.

        /// <summary>Contract 11.1 entry point, like Sfx.Create: the music root, polling the GameDirector every frame.</summary>
        public static MusicPlayer Create(GameDirector d)
        {
            var go = new GameObject("MusicPlayer");
            var player = go.AddComponent<MusicPlayer>();
            player.Initialize(d);
            return player;
        }

        private void Initialize(GameDirector d)
        {
            director = d;
            Instance = this;
            HardMuted = Application.isBatchMode || LaunchArgs.Has("-mute");
            enabledCached = MusicEnabled();
            SaveData.Changed += OnSaveDataChanged;
            if (HardMuted) return;
            menuSource = NewSource(LoadClip(MenuResource, "that track stays silent"));
            gameSource = NewSource(LoadClip(GameResource, "that track stays silent"));
            bonusSource = NewSource(LoadClip(BonusResource, "the bonus levels play the game track"));
        }

        private static AudioClip LoadClip(string path, string consequence)
        {
            try
            {
                AudioClip clip = Resources.Load<AudioClip>(path);
                if (clip == null) Debug.LogWarning("[PainterIO] MusicPlayer: no clip at Resources/" + path + ", " + consequence);
                return clip;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] MusicPlayer: loading Resources/" + path + " failed, " + consequence + ": " + e.Message);
                return null;
            }
        }

        private AudioSource NewSource(AudioClip clip)
        {
            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            s.bypassReverbZones = true;
            s.bypassEffects = true;
            s.volume = 0f;
            s.priority = 0;   // music is never stolen by the effect voices
            s.clip = clip;
            return s;
        }

        private void Update()
        {
            try
            {
                Tick(Time.unscaledDeltaTime);
            }
            catch (Exception e)
            {
                if (updateErrorLogged) return;
                updateErrorLogged = true;
                Debug.LogError("[PainterIO] MusicPlayer update failed: " + e);
            }
        }

        /// <summary>The per-frame work with the unscaled delta (Update calls it).</summary>
        public void Tick(float unscaledDeltaTime)
        {
            float dt = unscaledDeltaTime > 0f && !float.IsInfinity(unscaledDeltaTime) ? Mathf.Min(unscaledDeltaTime, 0.25f) : 0f;
            GameState state = director != null ? director.State : GameState.Boot;
            if (state != lastState)
            {
                lastState = state;
                stateSeconds = 0f;
            }
            else stateSeconds += dt;

            GameSession s = director != null ? director.Session : null;
            bool realRound = s != null && !s.IsAttract && !s.IsClosed;
            bool inBonusLevel = director != null && director.InBonusLevel;
            bool bonusMusic = inBonusLevel || (director != null && director.InBonusSummary);
            bool bonusClipAvailable = HardMuted || (bonusSource != null && bonusSource.clip != null);
            Current = WithFallback(TrackFor(state, realRound, bonusMusic, stateSeconds), bonusClipAvailable);

            bool newBonusLevel = StartsNewBonusLevel(lastBonusSession, s, inBonusLevel);
            if (newBonusLevel) lastBonusSession = s;
            else if (!bonusMusic) lastBonusSession = null;   // never keeps an old session (and its simulation) alive
            if (HardMuted) return;
            if (newBonusLevel) RestartTrack(Current);

            bool paused = director != null && director.IsPaused;
            bool ad = AdService.Showing;
            float fade = FadeSecondsFor(bonusMusic);
            menuLevel = Apply(menuSource, MusicTrack.Menu, menuLevel, paused, ad, dt, fade);
            gameLevel = Apply(gameSource, MusicTrack.Game, gameLevel, paused, ad, dt, fade);
            bonusTrackLevel = Apply(bonusSource, MusicTrack.Bonus, bonusTrackLevel, paused, ad, dt, fade);
        }

        /// <summary>
        /// A new bonus level: the source of its track (the bonus track, or the game track as the fallback) stops and its
        /// level drops to 0, so Apply plays it again from its beginning with the quick fade in.
        /// </summary>
        private void RestartTrack(MusicTrack track)
        {
            switch (track)
            {
                case MusicTrack.Bonus:
                    bonusTrackLevel = 0f;
                    if (bonusSource != null && bonusSource.isPlaying) bonusSource.Stop();
                    break;
                case MusicTrack.Game:
                    gameLevel = 0f;
                    if (gameSource != null && gameSource.isPlaying) gameSource.Stop();
                    break;
            }
        }

        /// <summary>Fades one source toward its target and starts or stops it; returns the new level.</summary>
        private float Apply(AudioSource source, MusicTrack track, float level, bool paused, bool ad, float dt, float fadeSeconds)
        {
            if (source == null || source.clip == null) return 0f;
            float target = TargetLevel(track, Current, enabledCached, paused, ad);
            // An ad cuts the music at once (AdService also zeroes AudioListener.volume); everything else fades.
            level = ad ? 0f : FadeToward(level, target, dt, fadeSeconds);
            // The Options music level is applied on top every frame, so the slider is heard live (fades and ducking included).
            source.volume = VolumeOf(track) * level * AudioLevels.MusicGain;
            // The wanted track keeps playing at volume 0 under an ad, so it resumes where it was; any other source stops
            // once silent (the in-game and bonus tracks start from their beginning at every round or level).
            bool keep = track == Current && enabledCached;
            if (level > 0.0001f)
            {
                if (!source.isPlaying)
                {
                    // The music is imported without preload (MusicImportSettings): ask for the data before the first play.
                    if (source.clip.loadState == AudioDataLoadState.Unloaded) source.clip.LoadAudioData();
                    source.Play();
                }
            }
            else if (source.isPlaying && !keep) source.Stop();
            return level;
        }

        /// <summary>
        /// The one switch of the music: off when the Options music level (SaveData.MusicVolume) is 0 %. The level itself
        /// scales the volume in Apply (AudioLevels.MusicGain).
        /// </summary>
        private bool MusicEnabled()
        {
            return !AudioLevels.MusicMuted;
        }

        private void OnSaveDataChanged()
        {
            if (this == null)
            {
                SaveData.Changed -= OnSaveDataChanged;   // destroyed in edit mode without Teardown
                return;
            }
            enabledCached = MusicEnabled();
        }

        /// <summary>Unsubscribes and stops the music (OnDestroy calls it).</summary>
        public void Teardown()
        {
            if (tornDown) return;
            tornDown = true;
            SaveData.Changed -= OnSaveDataChanged;
            if (menuSource != null) menuSource.Stop();
            if (gameSource != null) gameSource.Stop();
            if (bonusSource != null) bonusSource.Stop();
            lastBonusSession = null;
            if (Instance == this) Instance = null;
        }

        private void OnDestroy()
        {
            Teardown();
        }
    }
}
