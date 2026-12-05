// Owned by BI since wave B-2 (written by B5), by the audio package since wave C. Contract 16 (audio and haptics) with the
// 23.3 Exit/Return debounce and the biome clip sets of 25.2. The sound player of the game: it builds the shared SfxSynth
// clips (UI, ring, lasso, jingles) and the current biome's ISfxClipSet at startup; the other biomes' sets are
// synthesized at startup too, on worker threads (wave C, robust-03 / perf-07: SfxClipSetLoader), and their AudioClips are
// made on the main thread one per frame, so the first tap on another biome card no longer freezes the menu (a set that is
// not ready yet when its biome is picked is finished at once). It follows GameDirector (SessionStarted, StateChanged,
// PausedChanged) and the bound session's EventRaised, and applies the scope rules:
// - while the human plays a real round (alive, State Playing), events where the human is Player or Other play at full
//   volume, with the contract 16 haptics;
// - bot-only Exit, Return, Cut and Eliminated play only when their point is on screen, at -12 dB, at most one per type
//   every 0.25 s (cut snaps are exempt from that limit: every on-screen cut snaps);
// - in Menu (attract) and after the human's elimination only UI sounds play, plus on-screen events at -18 dB;
// - the spark tension loop plays only for the human's own chase: pitch and pulse rate rise as SparkCatchEta drops;
// - the countdown ticks once per second over the last 10 s of a real round; the win or lose jingle plays once when
//   Results appear (no lose jingle after the human's Defeat clip).
// 23.3: the exit plop waits for a visible detach (trail longer than 0.35 u or exit older than 0.25 s); the return gloop
// plays only for a Return with cells or after a visible detach (a chased return always had one).
// Contract 24: a saved chased return (no capture) plays the gloop and the soft LoopLost sound instead of the fill swell,
// with the 40 ms haptic. Wave C (feel-13): the human's elimination by domain loss pulses the 120 ms caught haptic, like
// a death to the spark. Contract 25.2: the biome slots (exit, return, fill, cut, tension loop, caught, loop lost) come
// from BiomeTheme.Current's clip set and switch live on BiomeTheme.Changed; the set's Ambient loop (if any) plays softly.
// Muted by the Options effects level at 0 % (SaveData.SfxVolume), in batchmode and with -mute (no clip is synthesized then,
// but every decision still runs and raises CuePlayed); any other level scales every voice, loop and ambience volume by
// AudioLevels.SfxGain (2026-12-02). "-sfxlog" logs every cue and the listener output peak once per second (verification).
// Wave D-2 (traits-infra, docs/BIOME_TRAITS.md sections 5 and 7): the human's own DomainGrew plays the biome set's
// optional Grow clip at -18 dB, at most once every GrowRepeatSeconds; the human's kill rewards play short shared cues:
// DomainInherited the inherit swell (with the 20 ms capture pulse), SpeedBoosted the speed-up zip (pitched up a little
// per level), ShieldStarted the shield shimmer and ShieldEnded a softer, lower shimmer. Bots' trait events stay silent.
// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md 9.5): BombExploded plays the shared boom, at full volume with a 50 ms pulse for
// the live human's own bomb and at full volume when the human is caught in it (its Eliminated with Cause Bomb pulses
// 200 ms), else as an on-screen spectator cue; a bomb pickup plays no chime (the boom follows at once).
// Audio rework (phase 2, docs/CONTRACT.md 16): the decisions above and the cues they raise are unchanged; what is heard is
// less repetitive:
// - versions: every frequent one-shot has 2 to 4 synthesized versions (SfxSynth / FireSfx / ElectricSfx / AirSfx /
//   VirusSfx VariantCount), made on worker threads after startup (SfxVariantLoader); a cue plays one at random, never the same
//   twice in a row, with a small pitch and level offset (SfxVariety); the capture fill picks a size tier instead
//   (SfxVariety.FillTier); until the versions exist the reference clip plays;
// - ambience: the biome Ambient clip is now a very soft bed (FireBedVolume, ElectricBedVolume, AirBedVolume,
//   VirusBedVolume) and the crackles, zaps, pops and gurgles are rare accents (IVariantSfxClipSet accents, every AccentMinSeconds to AccentMaxSeconds of the set, at a random level
//   and pitch), only during a real round (State Playing, not the attract match behind the menu where the music plays),
//   never while paused;
// - bot gates: on-screen bot exits and returns play at most every 0.7 s with a 60 % chance (1.5 s and 35 % in the menu
//   or after the human's elimination), spectated cuts every 0.5 s with a 60 % chance, and the Grow clip at most every
//   5 s (SfxScope.SpectatorGate);
// - samples: a recorded clip at Resources/Audio/<SfxId> (none ships today) replaces the synthesized shared clip of that
//   id; a missing file falls back to the synthesis.
// Bonus level (2026-12-03, coins only): the live human's coin pickup (CollectiblePicked, Other = Credit) plays the coin
// chime at the pitch of its streak (SfxSynth.CoinStreakPitch: up the major scale to the fifth and back, the streak falls
// back after CoinStreakResetSeconds without a pickup) with the Haptics.CoinMs pulse, at most one chime and one pulse per
// CoinMinIntervalSeconds (the extras are merged into the last chime). No other pickup cue, no fanfare.
// Defeat (2026-12-03, designer feedback): the live human's own elimination plays one designed defeat moment, the shared
// Defeat clip (an impact, then the defeat phrase) with the biome's caught clip under it as its colour (DefeatColourGainDb,
// DefeatColourPitch); the results that follow play no lose jingle over it. A defeat at time up (alive, not first) plays the
// LoseJingle, the same phrase without the impact.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading.Tasks;
using PainterIO.Core;
using UnityEngine;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace PainterIO.Runtime
{
    /// <summary>One sound decision of Sfx (raised also when muted, for tests and logs).</summary>
    public struct SfxCue
    {
        public SfxId Id;
        public float GainDb;    // relative to the clip's base volume: 0 full, -12 bot, -18 spectator
        public float Pitch;
        public int Player;      // sim player the cue is about, -1 for UI and world cues
        public bool Audible;    // false when muted or when the clips are missing
    }

    /// <summary>Contract 16 scope rules as pure functions.</summary>
    public static class SfxScope
    {
        public const float HumanGainDb = 0f;
        public const float BotGainDb = -12f;
        public const float SpectatorGainDb = -18f;

        /// <summary>Bot-only (and spectator) cues of one type play at most once per this many real seconds.</summary>
        public const float RateLimitSeconds = 0.25f;

        /// <summary>
        /// Gain (dB) of an event sound, or null when it stays silent. live: a real round with the human alive and State
        /// Playing. involvesHuman: the human is the event's Player or Other. onScreen: the event point is in view.
        /// </summary>
        public static float? EventGainDb(bool live, bool involvesHuman, bool onScreen)
        {
            if (live && involvesHuman) return HumanGainDb;
            if (!onScreen) return null;
            return live ? BotGainDb : SpectatorGainDb;
        }

        /// <summary>The event types that sound for bots (and for everyone in Menu or after the human's elimination).</summary>
        public static bool IsScopedType(SimEventType type)
        {
            return type == SimEventType.Exit || type == SimEventType.Return || type == SimEventType.Cut
                   || type == SimEventType.Eliminated;
        }

        /// <summary>dB to a linear gain factor.</summary>
        public static float DbToGain(float db)
        {
            return Mathf.Pow(10f, db / 20f);
        }

        /// <summary>Audio rework: on-screen bot exits and returns in a live round, at most once per this many seconds...</summary>
        public const float BotExitReturnSeconds = 0.7f;

        /// <summary>... and then with this chance.</summary>
        public const float BotExitReturnChance = 0.6f;

        /// <summary>The same in the menu (attract) and after the human's elimination.</summary>
        public const float SpectatorExitReturnSeconds = 1.5f;
        public const float SpectatorExitReturnChance = 0.35f;

        /// <summary>Spectated cuts (menu, after the human's elimination): at most once per this many seconds, with this chance.</summary>
        public const float SpectatorCutSeconds = 0.5f;
        public const float SpectatorCutChance = 0.6f;

        /// <summary>
        /// Audio rework: the gate of an on-screen cue that is not about the live human. live: a real round with the human
        /// alive. Exits and returns are the frequent ones: rare and random; cuts are rate limited (every live bot cut snaps
        /// unless another one did in the last Sfx.CutRepeatSeconds); deaths and booms keep RateLimitSeconds, always heard.
        /// </summary>
        public static void SpectatorGate(SfxId id, bool live, out float minInterval, out float chance)
        {
            switch (id)
            {
                case SfxId.ExitPlop:
                case SfxId.ReturnGloop:
                    minInterval = live ? BotExitReturnSeconds : SpectatorExitReturnSeconds;
                    chance = live ? BotExitReturnChance : SpectatorExitReturnChance;
                    return;
                case SfxId.CutSnap:
                    minInterval = live ? Sfx.CutRepeatSeconds : SpectatorCutSeconds;
                    chance = live ? 1f : SpectatorCutChance;
                    return;
                default:
                    minInterval = RateLimitSeconds;
                    chance = 1f;
                    return;
            }
        }

        /// <summary>
        /// Audio rework: the ambience bed and its accents play only during a real round being played (State Playing, not
        /// the attract match behind the menu, where the music plays), and never while paused.
        /// </summary>
        public static bool AmbienceWanted(GameState state, bool realRound, bool paused)
        {
            return state == GameState.Playing && realRound && !paused;
        }

        /// <summary>Volume of a biome's ambience bed (0 for a biome without one).</summary>
        public static float BedVolume(BiomeId biome)
        {
            switch (biome)
            {
                case BiomeId.Fire: return Sfx.FireBedVolume;
                case BiomeId.Electric: return Sfx.ElectricBedVolume;
                case BiomeId.Air: return Sfx.AirBedVolume;
                case BiomeId.Virus: return Sfx.VirusBedVolume;
                default: return 0f;
            }
        }

        /// <summary>Seconds until the next ambience accent: min + u (max - min), u in [0, 1) (clamped); 0 when max is 0.</summary>
        public static float AccentDelay(float minSeconds, float maxSeconds, double u)
        {
            if (!(maxSeconds > 0f)) return 0f;
            if (double.IsNaN(u) || u < 0.0) u = 0.0;
            if (u > 1.0) u = 1.0;
            float lo = Mathf.Max(0.5f, Mathf.Min(minSeconds, maxSeconds));
            float hi = Mathf.Max(lo, maxSeconds);
            return lo + (float)u * (hi - lo);
        }
    }

    /// <summary>
    /// Wave C (robust-03, perf-07): builds clip sets without blocking the main thread. Start runs
    /// ISplitSfxClipSet.Synthesize on a worker thread (Task.Run); Step, called once per frame on the main thread, makes at
    /// most one AudioClip of a set whose samples are ready and returns the set once all its slots are made; Finish
    /// completes a set at once (its biome was picked before it was ready). The samples are those of Build(rate).
    /// </summary>
    public sealed class SfxClipSetLoader
    {
        private readonly ISplitSfxClipSet[] sets;
        private readonly Task<SfxClipSamples>[] tasks;
        private readonly SfxClipSamples[] samples;
        private readonly int[] nextSlot;

        public SfxClipSetLoader(int count)
        {
            sets = new ISplitSfxClipSet[count];
            tasks = new Task<SfxClipSamples>[count];
            samples = new SfxClipSamples[count];
            nextSlot = new int[count];
        }

        /// <summary>The samples of the set last completed by Step or Finish (synthesis time for the log), else null.</summary>
        public SfxClipSamples LastSamples { get; private set; }

        /// <summary>True while the set at index is being synthesized or assembled.</summary>
        public bool IsPending(int index)
        {
            return index >= 0 && index < sets.Length && sets[index] != null;
        }

        /// <summary>Clips already made for the pending set at index (0 while its worker runs), -1 when none is pending.</summary>
        public int SlotsBuilt(int index)
        {
            return IsPending(index) ? nextSlot[index] : -1;
        }

        /// <summary>True when a pending set exists.</summary>
        public bool AnyPending
        {
            get
            {
                for (int k = 0; k < sets.Length; k++)
                {
                    if (sets[k] != null) return true;
                }
                return false;
            }
        }

        /// <summary>
        /// Starts the worker synthesis of set at index. False when the index is busy or the platform cannot start a worker
        /// (the caller then builds the set synchronously the first time it is needed).
        /// </summary>
        public bool Start(int index, ISplitSfxClipSet set, int sampleRate)
        {
            if (set == null || index < 0 || index >= sets.Length || sets[index] != null) return false;
            try
            {
                ISplitSfxClipSet target = set;
                tasks[index] = Task.Run(() => target.Synthesize(sampleRate));
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Sfx: no worker thread for the " + set.Biome + " clip set (" + e.Message
                                 + "), it is built when first used");
                return false;
            }
            sets[index] = set;
            samples[index] = null;
            nextSlot[index] = 0;
            return true;
        }

        /// <summary>
        /// Main thread, once per frame: makes at most one AudioClip of the first set whose samples are ready. Returns that
        /// set when its last slot was just made (index = its index), else null (index -1). A worker that failed drops its
        /// set (logged): the caller builds it synchronously when it is needed.
        /// </summary>
        public ISfxClipSet Step(out int index)
        {
            index = -1;
            for (int k = 0; k < sets.Length; k++)
            {
                if (sets[k] == null) continue;
                if (samples[k] == null)
                {
                    if (!tasks[k].IsCompleted) continue;
                    if (!TakeResult(k)) continue;
                }
                BuildNextSlot(k);
                if (nextSlot[k] < SfxClipSamples.AllSlotCount) return null;
                index = k;
                return Complete(k);
            }
            return null;
        }

        /// <summary>
        /// Main thread: waits for the worker of the set at index and makes its remaining clips now. Null when no set is
        /// pending there or its worker failed (logged).
        /// </summary>
        public ISfxClipSet Finish(int index)
        {
            if (!IsPending(index)) return null;
            if (samples[index] == null)
            {
                try
                {
                    tasks[index].Wait();
                }
                catch (Exception)
                {
                    // TakeResult logs the failure.
                }
                if (!TakeResult(index)) return null;
            }
            while (nextSlot[index] < SfxClipSamples.AllSlotCount) BuildNextSlot(index);
            return Complete(index);
        }

        /// <summary>Forgets every pending set and returns the clips they already made (the caller destroys them).</summary>
        public List<AudioClip> Abandon()
        {
            var made = new List<AudioClip>();
            for (int k = 0; k < sets.Length; k++)
            {
                ISplitSfxClipSet set = sets[k];
                if (set == null) continue;
                AudioClip[] owned = { set.Exit, set.Return, set.Fill, set.Cut, set.TensionLoop, set.Caught, set.LoopLost, set.Ambient, set.Grow };
                foreach (AudioClip c in owned)
                {
                    if (c != null) made.Add(c);
                }
                sets[k] = null;
                tasks[k] = null;
                samples[k] = null;
            }
            return made;
        }

        private bool TakeResult(int k)
        {
            Task<SfxClipSamples> task = tasks[k];
            if (task.Status == TaskStatus.RanToCompletion && task.Result != null)
            {
                samples[k] = task.Result;
                return true;
            }
            Exception e = task.Exception != null ? task.Exception.GetBaseException() : null;
            Debug.LogError("[PainterIO] Sfx: background synthesis of the " + sets[k].Biome + " clip set failed: "
                           + (e != null ? e.ToString() : task.Status.ToString()));
            sets[k] = null;
            tasks[k] = null;
            return false;
        }

        private void BuildNextSlot(int k)
        {
            sets[k].BuildSlot(samples[k], (SfxSlot)nextSlot[k]);
            nextSlot[k]++;
        }

        private ISfxClipSet Complete(int k)
        {
            ISfxClipSet set = sets[k];
            LastSamples = samples[k];
            sets[k] = null;
            tasks[k] = null;
            samples[k] = null;
            return set;
        }
    }

    public sealed class Sfx : MonoBehaviour
    {
        /// <summary>One-shot voices (round robin, the oldest is stolen when all play).</summary>
        public const int VoiceCount = 12;

        /// <summary>Viewport margin of the on-screen test.</summary>
        public const float OnScreenMargin = 0.03f;

        public const float TensionFadeInSeconds = 0.06f;
        public const float TensionFadeOutSeconds = 0.15f;

        /// <summary>Minimum real seconds between two snaps of on-screen bot cuts in a live round.</summary>
        public const float CutRepeatSeconds = 0.2f;

        public const float UiRepeatSeconds = 0.03f;
        public const float ToastRepeatSeconds = 0.1f;

        /// <summary>The countdown ticks over the last this many seconds, one per second.</summary>
        public const int CountdownSeconds = 10;

        /// <summary>From this many seconds left the countdown tick is pitched up a major third.</summary>
        public const int CountdownUrgentSeconds = 3;

        public const float CountdownUrgentPitch = 1.26f;

        /// <summary>Captured cells at which the fill swell reaches full volume.</summary>
        public const int SwellFullCells = 1500;

        /// <summary>Wave D-2 (BIOME_TRAITS 5): gain of the Grow clip (the human's own growth only).</summary>
        public const float GrowGainDb = -18f;

        /// <summary>Wave D-2: the Grow clip plays at most once per this many real seconds (audio rework: 5 s, it was 2 s).</summary>
        public const float GrowRepeatSeconds = 5.0f;

        /// <summary>Wave D-2: gain of the softer, lower shimmer when the human's shield ends.</summary>
        public const float ShieldEndGainDb = -9f;

        /// <summary>Wave D-2: pitch of the shimmer when the human's shield ends.</summary>
        public const float ShieldEndPitch = 0.7f;

        /// <summary>Bonus level: at most one coin chime (and one coin pulse) per this many real seconds; extras are merged.</summary>
        public const float CoinMinIntervalSeconds = 0.06f;

        /// <summary>Bonus level: the coin streak (the chime's climbing pitch) falls back after this long without a pickup.</summary>
        public const float CoinStreakResetSeconds = 1.2f;

        /// <summary>
        /// 2026-12-03: the human's own elimination plays the shared Defeat clip at full volume with the biome's caught clip
        /// under it, this much lower and at this pitch (the biome's colour on the impact).
        /// </summary>
        public const float DefeatColourGainDb = -10f;
        public const float DefeatColourPitch = 0.9f;

        private const int HumanPriority = 32;
        private const int UiPriority = 16;
        private const int SpectatorPriority = 160;

        // Base volume of each clip (index = SfxId), balancing short clicks against long jingles.
        private static readonly float[] BaseVolumes =
        {
            0.42f,  // ExitPlop
            0.48f,  // ReturnGloop
            0.40f,  // FillSwell
            0.75f,  // CutSnap
            0.46f,  // SparkLoop (times TensionVolume)
            0.80f,  // CaughtSplat
            0.50f,  // RingChime
            0.60f,  // LassoZip
            0.32f,  // ToastTick
            0.52f,  // UiClick
            0.50f,  // CountdownTick
            0.62f,  // WinJingle
            0.66f,  // LoseJingle (2026-12-03: the defeat phrase, as loud as the win jingle)
            0.50f,  // LoopLost
            0.45f,  // GrowCreep (times GrowGainDb)
            0.55f,  // KillInherit
            0.50f,  // SpeedUp
            0.48f,  // ShieldShimmer
            0.80f,  // BombBoom
            0.46f,  // CoinChime (bonus level)
            0.76f,  // Defeat (the human's elimination; its phrase as loud as the win jingle)
        };

        /// <summary>Audio rework: volume of the Fire ambience bed (ISfxClipSet.Ambient; it was 0.22 with crackles in it).</summary>
        public const float FireBedVolume = 0.13f;

        /// <summary>Audio rework: volume of the Electric ambience bed (the soft hum).</summary>
        public const float ElectricBedVolume = 0.07f;

        /// <summary>
        /// New biomes (brief U1): volume of the Air ambience bed (the very soft wind, about 3 dB under the fire bed in
        /// K-weighted loudness, well above the electric hum).
        /// </summary>
        public const float AirBedVolume = 0.09f;

        /// <summary>New biomes (brief U1): volume of the Virus ambience bed (the low bubbling murk with its slow throb).</summary>
        public const float VirusBedVolume = 0.11f;

        /// <summary>Seconds the ambience bed takes to fade in or out (round start and end, pause, biome switch, mute).</summary>
        public const float AmbientFadeSeconds = 0.6f;

        /// <summary>Audio rework: volume of an ambience accent before its random gain.</summary>
        public const float AccentVolume = 0.30f;

        /// <summary>Random gain range of an ambience accent (dB, uniform).</summary>
        public const float AccentMinGainDb = -9f;
        public const float AccentMaxGainDb = -2f;

        /// <summary>Random pitch spread of an ambience accent (+- this fraction).</summary>
        public const float AccentPitchSpread = 0.08f;

        /// <summary>The live Sfx (null before GameDirector built it or after it was destroyed).</summary>
        public static Sfx Instance { get; private set; }

        /// <summary>Every sound decision, in order (also when muted).</summary>
        public event Action<SfxCue> CuePlayed;

        /// <summary>Every haptic pulse requested (ms), also off Android where Haptics.Pulse is a no-op.</summary>
        public event Action<int> HapticPulsed;

        /// <summary>Batchmode or -mute: no clip is synthesized and nothing ever plays.</summary>
        public bool HardMuted { get; private set; }

        /// <summary>HardMuted or the effects level (SaveData.SfxVolume) is 0 %.</summary>
        public bool Muted => HardMuted || AudioLevels.SfxMuted;

        /// <summary>True once the clips were synthesized (false when hard-muted).</summary>
        public bool ClipsReady => clips != null;

        /// <summary>The current biome's clip set (null when hard-muted: no clip is ever synthesized then).</summary>
        public ISfxClipSet CurrentSet => currentSet;

        /// <summary>The human is being chased in a live round (the tension loop is wanted).</summary>
        public bool TensionActive { get; private set; }

        /// <summary>Current playback pitch of the tension loop (TensionPitch(eta) times a slight slow-motion drop).</summary>
        public float TensionPitch { get; private set; } = 1f;

        /// <summary>Current tension loop volume factor (faded, 0 when silent).</summary>
        public float TensionLevel => tensionLevel;

        private GameDirector director;
        private GameSession session;
        private GameState attachedState = GameState.Boot;
        private AudioClip[] clips;
        private AudioSource[] voices;
        private float[] voiceStart;
        private int nextVoice;
        private AudioSource loopSource;
        private AudioSource ambientSource;
        private float ambientLevel;
        private readonly ISfxClipSet[] clipSets = new ISfxClipSet[BiomeTheme.Count];
        private readonly SfxClipSetLoader loader = new SfxClipSetLoader(BiomeTheme.Count);
        private ISfxClipSet currentSet;
        // Audio rework: the extra versions (per biome, and of the shared clips), the accents and the recorded samples.
        private readonly SfxVersionClips[] versionClips = new SfxVersionClips[BiomeTheme.Count];
        private readonly SfxVersionClips sharedVersions = new SfxVersionClips();
        private readonly SfxVariantLoader variantLoader = new SfxVariantLoader();
        private readonly int[] lastVersion = new int[SfxSynth.ClipCount];
        private bool[] clipIsAsset;
        private float nextAccentIn = -1f;
        private int lastAccent = -1;
        private float clock;
        private readonly float[] lastSpectatorCue = new float[SfxSynth.ClipCount];
        private readonly float[] lastUiCue = new float[SfxSynth.ClipCount];
        private bool[] exitPending = new bool[0];
        private bool[] detachShown = new bool[0];
        private bool humanLive, humanSplatPlayed, jinglePlayed;
        private bool defeatPlayed;        // the human's Defeat clip played in this session: the results play no lose jingle
        private int coinStreak;           // bonus level: chimes played in the current coin streak
        private float lastCoinPickup = -100f, lastCoinChime = -100f;   // clock of the last coin picked and of the last chime
        private int lastCountdownSecond = int.MaxValue;
        private float tensionLevel;
        private readonly System.Random jitter = new System.Random(0x5F5);
        private Camera cachedCamera;
        private AudioListener ownListener;
        private float listenerCheckIn;
        private bool logCues;
        private float[] outputProbe;
        private float outputPeak;
        private float outputLogIn = 1f;
        private bool updateErrorLogged, eventErrorLogged, tornDown;

        // ------------------------------------------------------------------------------------------------------------
        // Factory and public API.

        /// <summary>Contract 11.1 entry point: the Sfx root, subscribed to SessionStarted / StateChanged / PausedChanged.</summary>
        public static Sfx Create(GameDirector d)
        {
            var go = new GameObject("Sfx");
            var sfx = go.AddComponent<Sfx>();
            sfx.Initialize(d);
            return sfx;
        }

        /// <summary>Soft click for buttons and toggles (B4). Plays in every state unless sound is off; no-op without Sfx.</summary>
        public static void PlayUiClick()
        {
            Sfx s = Instance;
            if (s != null) s.PlayUi(SfxId.UiClick, 0f, UiRepeatSeconds);
        }

        /// <summary>Light tick when a toast appears (B4). Plays in every state unless sound is off; no-op without Sfx.</summary>
        public static void PlayToastTick()
        {
            Sfx s = Instance;
            if (s != null) s.PlayUi(SfxId.ToastTick, -2f, ToastRepeatSeconds);
        }

        /// <summary>
        /// Rule v2.15 (bonus levels, docs/BONUS_LEVELS_V3.md principle 6): one of the existing clips played for a level's own
        /// effect (a coin landing on the counter, a jackpot), at the human's priority, gainDb and pitch as given. Silent when
        /// sound is off; no-op without Sfx.
        /// </summary>
        public static void PlayBonusCue(SfxId id, float gainDb, float pitch)
        {
            Sfx s = Instance;
            if (s != null) s.PlayCue(id, gainDb, pitch, -1, HumanPriority);
        }

        /// <summary>A new (not yet built) clip set of a biome: LiquidSfx, FireSfx, ElectricSfx, AirSfx or VirusSfx.</summary>
        public static ISfxClipSet CreateClipSet(BiomeId biome)
        {
            switch (biome)
            {
                case BiomeId.Fire: return new FireSfx();
                case BiomeId.Electric: return new ElectricSfx();
                case BiomeId.Air: return new AirSfx();
                case BiomeId.Virus: return new VirusSfx();
                default: return new LiquidSfx();
            }
        }

        /// <summary>True for the clips a biome's ISfxClipSet provides (the others are shared by every biome).</summary>
        public static bool IsBiomeSlot(SfxId id)
        {
            return id == SfxId.ExitPlop || id == SfxId.ReturnGloop || id == SfxId.FillSwell || id == SfxId.CutSnap
                   || id == SfxId.SparkLoop || id == SfxId.CaughtSplat || id == SfxId.LoopLost || id == SfxId.GrowCreep;
        }

        /// <summary>The clip of a biome slot in a set (null for a shared clip or a missing one).</summary>
        public static AudioClip SlotClip(ISfxClipSet set, SfxId id)
        {
            if (set == null) return null;
            switch (id)
            {
                case SfxId.ExitPlop: return set.Exit;
                case SfxId.ReturnGloop: return set.Return;
                case SfxId.FillSwell: return set.Fill;
                case SfxId.CutSnap: return set.Cut;
                case SfxId.SparkLoop: return set.TensionLoop;
                case SfxId.CaughtSplat: return set.Caught;
                case SfxId.LoopLost: return set.LoopLost;
                case SfxId.GrowCreep: return set.Grow;
                default: return null;
            }
        }

        /// <summary>Base volume of a clip (before the cue's gain).</summary>
        public static float BaseVolume(SfxId id)
        {
            return BaseVolumes[(int)id];
        }

        /// <summary>
        /// Binds a session with an explicit game state, for a Sfx created without a GameDirector (tests). With a director
        /// the state always comes from GameDirector.State.
        /// </summary>
        public void Attach(GameSession s, GameState state)
        {
            attachedState = state;
            Bind(s);
        }

        /// <summary>Changes the game state used without a GameDirector (tests); Results plays the jingle once.</summary>
        public void SetAttachedState(GameState state)
        {
            attachedState = state;
            OnStateChanged(state);
        }

        /// <summary>The per-frame work (Update calls it with the unscaled delta; tests call it directly).</summary>
        public void Tick(float unscaledDeltaTime)
        {
            float dt = unscaledDeltaTime > 0f && !float.IsInfinity(unscaledDeltaTime) ? Mathf.Min(unscaledDeltaTime, 0.25f) : 0f;
            clock += dt;
            GameSession s = session;
            if (s != null && !s.IsClosed)
            {
                if (humanLive && !s.HumanAlive) humanLive = false;
                UpdateDetaches(s);
                UpdateCountdown(s);
            }
            UpdateTension(s, dt);
            if (!HardMuted)
            {
                UpdateBackgroundSets();
                UpdateAmbient(dt);
                UpdateListener(dt);
                if (logCues) UpdateOutputLog(dt);
            }
        }

        /// <summary>Unsubscribes everything and releases the clips (OnDestroy calls it; edit-mode tests call it before DestroyImmediate).</summary>
        public void Teardown()
        {
            if (tornDown) return;
            tornDown = true;
            SaveData.Changed -= OnSaveDataChanged;
            BiomeTheme.Changed -= OnBiomeChanged;
            if (director != null)
            {
                director.SessionStarted -= OnSessionStarted;
                director.StateChanged -= OnStateChanged;
                director.PausedChanged -= OnPausedChanged;
            }
            if (session != null) session.EventRaised -= OnSessionEvent;
            session = null;
            if (clips != null)
            {
                for (int i = 0; i < clips.Length; i++)
                {
                    AudioClip c = clips[i];
                    if (c == null) continue;
                    if (clipIsAsset != null && i < clipIsAsset.Length && clipIsAsset[i]) continue;   // a Resources sample: never destroyed
                    if (Application.isPlaying) Object.Destroy(c);
                    else Object.DestroyImmediate(c);
                }
            }
            clips = null;
            clipIsAsset = null;
            var destroyed = new HashSet<AudioClip>();
            variantLoader.Abandon();
            var versionOwned = new List<AudioClip>(sharedVersions.All());
            for (int k = 0; k < versionClips.Length; k++)
            {
                if (versionClips[k] != null) versionOwned.AddRange(versionClips[k].All());
                versionClips[k] = null;
            }
            foreach (AudioClip c in versionOwned)
            {
                if (c == null || !destroyed.Add(c)) continue;
                if (Application.isPlaying) Object.Destroy(c);
                else Object.DestroyImmediate(c);
            }
            foreach (AudioClip c in loader.Abandon())
            {
                if (c == null || !destroyed.Add(c)) continue;
                if (Application.isPlaying) Object.Destroy(c);
                else Object.DestroyImmediate(c);
            }
            for (int k = 0; k < clipSets.Length; k++)
            {
                ISfxClipSet set = clipSets[k];
                clipSets[k] = null;
                if (set == null) continue;
                AudioClip[] owned = { set.Exit, set.Return, set.Fill, set.Cut, set.TensionLoop, set.Caught, set.LoopLost, set.Ambient, set.Grow };
                foreach (AudioClip c in owned)
                {
                    if (c == null || !destroyed.Add(c)) continue;
                    if (Application.isPlaying) Object.Destroy(c);
                    else Object.DestroyImmediate(c);
                }
            }
            currentSet = null;
            if (Instance == this) Instance = null;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Lifecycle.

        private void Initialize(GameDirector d)
        {
            director = d;
            Instance = this;
            HardMuted = Application.isBatchMode || LaunchArgs.Has("-mute");
            logCues = LaunchArgs.Has("-sfxlog");
            for (int i = 0; i < SfxSynth.ClipCount; i++)
            {
                lastSpectatorCue[i] = -10f;
                lastUiCue[i] = -10f;
                lastVersion[i] = -1;
            }
            if (!HardMuted) BuildAudio();
            SaveData.Changed += OnSaveDataChanged;
            BiomeTheme.Changed += OnBiomeChanged;
            if (d != null)
            {
                d.SessionStarted += OnSessionStarted;
                d.StateChanged += OnStateChanged;
                d.PausedChanged += OnPausedChanged;
                if (d.Session != null) Bind(d.Session);
            }
        }

        private void BuildAudio()
        {
            try
            {
                var watch = Stopwatch.StartNew();
                // Shared clips (UI, ring, lasso, jingles); the biome slots come from the clip sets.
                var built = new AudioClip[SfxSynth.ClipCount];
                var assets = new bool[SfxSynth.ClipCount];
                int ok = 0, wanted = 0, samples = 0;
                double seconds = 0.0;
                for (int i = 0; i < built.Length; i++)
                {
                    if (IsBiomeSlot((SfxId)i)) continue;
                    wanted++;
                    AudioClip sample = LoadSample((SfxId)i);
                    if (sample != null)
                    {
                        built[i] = sample;
                        assets[i] = true;
                        samples++;
                        ok++;
                        continue;
                    }
                    try
                    {
                        built[i] = SfxSynth.CreateClip((SfxId)i);
                        seconds += SfxSynth.DurationOf((SfxId)i);
                        ok++;
                    }
                    catch (Exception e)
                    {
                        Debug.LogError("[PainterIO] Sfx clip " + (SfxId)i + " failed: " + e);
                    }
                }
                clips = built;
                clipIsAsset = assets;
                if (samples > 0) Debug.Log("[PainterIO] Sfx: " + samples + " shared clips are recorded samples (Resources/" + SampleFolder + ")");
                voices = new AudioSource[VoiceCount];
                voiceStart = new float[VoiceCount];
                for (int i = 0; i < VoiceCount; i++) voices[i] = NewSource(false);
                loopSource = NewSource(true);
                loopSource.priority = HumanPriority;
                ambientSource = NewSource(true);
                ambientSource.priority = SpectatorPriority;
                currentSet = SetFor(BiomeTheme.Current.Id);
                loopSource.clip = SlotClip(currentSet, SfxId.SparkLoop);
                int background = StartBackgroundSets();
                StartVersions();
                Debug.Log("[PainterIO] Sfx: " + ok + "/" + wanted + " shared clips synthesized ("
                          + seconds.ToString("0.0", CultureInfo.InvariantCulture) + " s of audio) and the "
                          + BiomeTheme.Current.CommandName + " clip set, in " + watch.ElapsedMilliseconds + " ms; "
                          + background + " other clip sets synthesizing in the background");
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Sfx audio setup failed, the game stays silent: " + e);
                voices = null;
                loopSource = null;
            }
        }

        /// <summary>
        /// Wave C: starts the worker synthesis of every biome set not built yet (the current biome's set is built
        /// synchronously before). Returns how many started.
        /// </summary>
        private int StartBackgroundSets()
        {
            int started = 0;
            for (int k = 0; k < clipSets.Length; k++)
            {
                if (clipSets[k] != null || loader.IsPending(k)) continue;
                if (CreateClipSet((BiomeId)k) is ISplitSfxClipSet split && loader.Start(k, split, SfxSynth.SampleRate)) started++;
            }
            return started;
        }

        /// <summary>Resources folder of the optional recorded samples (Assets/Resources/Audio/&lt;SfxId&gt;).</summary>
        public const string SampleFolder = "Audio";

        /// <summary>
        /// Audio rework: a recorded sample that replaces the synthesized shared clip of an id (Resources/Audio/&lt;SfxId&gt;),
        /// or null when there is none (the synthesis plays). Never throws.
        /// </summary>
        private static AudioClip LoadSample(SfxId id)
        {
            try
            {
                return Resources.Load<AudioClip>(SampleFolder + "/" + id);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Sfx: loading the sample Resources/" + SampleFolder + "/" + id + " failed, the synthesized clip plays: " + e.Message);
                return null;
            }
        }

        /// <summary>
        /// Audio rework: starts the worker synthesis of the extra versions and accents, the current biome first, then the
        /// shared clips, then the other biomes. Their clips are made one per frame (UpdateBackgroundSets).
        /// </summary>
        private void StartVersions()
        {
            int current = (int)BiomeTheme.Clamp((int)BiomeTheme.Current.Id);
            StartBiomeVersions(current);
            variantLoader.Start("pio_shared", SynthesizeSharedVersions, sharedVersions);
            for (int k = 0; k < versionClips.Length; k++)
            {
                if (k != current) StartBiomeVersions(k);
            }
        }

        private void StartBiomeVersions(int k)
        {
            if (k < 0 || k >= versionClips.Length || versionClips[k] != null) return;
            if (!(CreateClipSet((BiomeId)k) is IVariantSfxClipSet set)) return;
            versionClips[k] = new SfxVersionClips();
            IVariantSfxClipSet target = set;
            variantLoader.Start("pio_" + BiomeTheme.CommandNameOf((BiomeId)k), () => target.SynthesizeVariants(SfxSynth.SampleRate), versionClips[k]);
        }

        /// <summary>The extra versions of the shared (non-biome) clips, keyed by SfxId (pure: runs on a worker thread).</summary>
        private static SfxVariantSamples SynthesizeSharedVersions()
        {
            var s = new SfxVariantSamples(SfxSynth.SampleRate);
            var watch = Stopwatch.StartNew();
            s.Fill(SfxSynth.ClipCount, k => IsBiomeSlot((SfxId)k) ? 1 : SfxSynth.VariantCount((SfxId)k),
                   (k, v) => SfxSynth.Generate((SfxId)k, v), k => ((SfxId)k).ToString());
            s.SynthMilliseconds = watch.ElapsedMilliseconds;
            return s;
        }

        /// <summary>Once per frame: makes at most one AudioClip of a background set; logs a set when it is complete.</summary>
        private void UpdateBackgroundSets()
        {
            if (variantLoader.AnyPending)
            {
                variantLoader.Step();
                if (!variantLoader.AnyPending)
                {
                    Debug.Log("[PainterIO] Sfx: " + variantLoader.ClipsMade + " sound versions and accents ready, "
                              + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture) + " s after boot");
                }
            }
            if (!loader.AnyPending) return;
            ISfxClipSet done = loader.Step(out int k);
            if (done == null || k < 0 || k >= clipSets.Length) return;
            clipSets[k] = done;
            SfxClipSamples s = loader.LastSamples;
            Debug.Log("[PainterIO] Sfx: " + BiomeTheme.CommandNameOf((BiomeId)k) + " clip set ready in the background (synthesized in "
                      + (s != null ? s.SynthMilliseconds : 0L) + " ms on a worker thread), "
                      + Time.realtimeSinceStartup.ToString("0.00", CultureInfo.InvariantCulture) + " s after boot");
        }

        /// <summary>
        /// The clip set of a biome; null when hard-muted. A set still loading in the background is finished now; a set
        /// that never started (no worker thread) is built synchronously.
        /// </summary>
        private ISfxClipSet SetFor(BiomeId biome)
        {
            if (HardMuted) return null;
            int k = (int)BiomeTheme.Clamp((int)biome);
            if (clipSets[k] != null) return clipSets[k];
            if (loader.IsPending(k))
            {
                var wait = Stopwatch.StartNew();
                ISfxClipSet finished = loader.Finish(k);
                if (finished != null)
                {
                    Debug.Log("[PainterIO] Sfx: " + BiomeTheme.CommandNameOf((BiomeId)k)
                              + " clip set was still loading when picked, finished in " + wait.ElapsedMilliseconds + " ms");
                    clipSets[k] = finished;
                    return finished;
                }
            }
            ISfxClipSet set = CreateClipSet((BiomeId)k);
            try
            {
                var watch = Stopwatch.StartNew();
                set.Build(SfxSynth.SampleRate);
                Debug.Log("[PainterIO] Sfx: " + BiomeTheme.CommandNameOf((BiomeId)k) + " clip set built in " + watch.ElapsedMilliseconds + " ms");
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Sfx clip set " + (BiomeId)k + " failed: " + e);
            }
            clipSets[k] = set;
            return set;
        }

        /// <summary>BiomeTheme.Changed: switch the biome slots (the tension loop keeps playing with the new clip).</summary>
        private void OnBiomeChanged(BiomeTheme theme)
        {
            if (this == null)
            {
                BiomeTheme.Changed -= OnBiomeChanged;   // destroyed in edit mode without Teardown
                return;
            }
            if (theme == null || HardMuted || clips == null) return;
            ISfxClipSet next = SetFor(theme.Id);
            if (next == currentSet) return;
            currentSet = next;
            if (loopSource != null)
            {
                bool playing = loopSource.isPlaying;
                AudioClip loop = SlotClip(currentSet, SfxId.SparkLoop);
                if (loopSource.clip != loop)
                {
                    loopSource.Stop();
                    loopSource.clip = loop;
                    if (playing && loop != null) loopSource.Play();
                }
            }
            ambientLevel = 0f;
            nextAccentIn = -1f;
            lastAccent = -1;
            for (int i = 0; i < lastVersion.Length; i++) lastVersion[i] = -1;
            if (ambientSource != null)
            {
                ambientSource.Stop();
                ambientSource.clip = currentSet != null ? currentSet.Ambient : null;
            }
        }

        /// <summary>
        /// The biome ambience (audio rework): the soft bed fades in during a real round being played (SfxScope.AmbienceWanted)
        /// with sound on, out otherwise; over it, a rare accent every AccentMinSeconds to AccentMaxSeconds of the set.
        /// </summary>
        private void UpdateAmbient(float dt)
        {
            if (ambientSource == null) return;
            AudioClip clip = currentSet != null ? currentSet.Ambient : null;
            if (ambientSource.clip != clip)
            {
                ambientSource.Stop();
                ambientSource.clip = clip;
                ambientLevel = 0f;
            }
            GameSession s = session;
            bool realRound = s != null && !s.IsAttract && !s.IsClosed;
            bool wanted = !Muted && SfxScope.AmbienceWanted(CurrentState, realRound, Paused);
            bool want = clip != null && wanted;
            ambientLevel = Mathf.MoveTowards(ambientLevel, want ? 1f : 0f, dt / AmbientFadeSeconds);
            float bed = currentSet != null ? SfxScope.BedVolume(currentSet.Biome) : 0f;
            if (ambientLevel > 0.001f && clip != null && !Muted && bed > 0f)
            {
                ambientSource.volume = bed * ambientLevel * AudioLevels.SfxGain;
                if (!ambientSource.isPlaying) ambientSource.Play();
            }
            else if (ambientSource.isPlaying) ambientSource.Stop();
            UpdateAccents(dt, wanted);
        }

        /// <summary>Audio rework: the rare ambience accents of the current biome (no cue raised: they are ambience).</summary>
        private void UpdateAccents(float dt, bool wanted)
        {
            var set = currentSet as IVariantSfxClipSet;
            int k = currentSet != null ? (int)currentSet.Biome : -1;
            SfxVersionClips vc = k >= 0 && k < versionClips.Length ? versionClips[k] : null;
            if (!wanted || set == null || vc == null || vc.AccentCount == 0 || set.AccentMaxSeconds <= 0f)
            {
                nextAccentIn = -1f;
                return;
            }
            if (nextAccentIn < 0f)
            {
                nextAccentIn = SfxScope.AccentDelay(set.AccentMinSeconds, set.AccentMaxSeconds, jitter.NextDouble());
                return;
            }
            nextAccentIn -= dt;
            if (nextAccentIn > 0f) return;
            nextAccentIn = SfxScope.AccentDelay(set.AccentMinSeconds, set.AccentMaxSeconds, jitter.NextDouble());
            int index = SfxDsp.PickVersion(vc.AccentCount, lastAccent, jitter.NextDouble());
            AudioClip accent = vc.Accent(index);
            if (accent == null || voices == null) return;
            lastAccent = index;
            AudioSource v = TakeVoice();
            if (v == null) return;
            float db = Mathf.Lerp(AccentMinGainDb, AccentMaxGainDb, (float)jitter.NextDouble());
            v.Stop();
            v.clip = accent;
            v.volume = Mathf.Clamp01(AccentVolume * SfxScope.DbToGain(db)) * AudioLevels.SfxGain;
            v.pitch = Jitter(1f, AccentPitchSpread);
            v.priority = SpectatorPriority;
            v.Play();
            if (logCues) Debug.Log("[Sfx] accent " + index + " gain=" + db.ToString("0", CultureInfo.InvariantCulture) + "dB");
        }
        private AudioSource NewSource(bool loop)
        {
            AudioSource s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = loop;
            s.spatialBlend = 0f;
            s.dopplerLevel = 0f;
            s.bypassReverbZones = true;
            s.volume = 0f;
            s.priority = 128;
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
                Debug.LogError("[PainterIO] Sfx update failed: " + e);
            }
        }

        private void OnDestroy()
        {
            Teardown();
        }

        // ------------------------------------------------------------------------------------------------------------
        // GameDirector and SaveData events.

        private GameState CurrentState => director != null ? director.State : attachedState;

        /// <summary>A real round with the human alive and State Playing.</summary>
        private bool Live => humanLive && session != null && CurrentState == GameState.Playing;

        private int HumanIndex => session != null && !session.IsAttract ? session.HumanIndex : -1;

        private bool Paused => director != null && director.IsPaused;

        private void OnSessionStarted(GameSession s)
        {
            Bind(s);
        }

        private void Bind(GameSession s)
        {
            if (session != null) session.EventRaised -= OnSessionEvent;
            session = s;
            int n = s != null ? s.Sim.Players.Count : 0;
            exitPending = new bool[n];
            detachShown = new bool[n];
            humanLive = s != null && !s.IsAttract && s.HumanIndex >= 0 && s.HumanAlive;
            humanSplatPlayed = false;
            jinglePlayed = false;
            defeatPlayed = false;
            ResetCoinStreak();
            lastCountdownSecond = s != null ? SecondsLeft(s) : int.MaxValue;
            for (int i = 0; i < lastSpectatorCue.Length; i++) lastSpectatorCue[i] = -10f;
            StopTension(true);
            if (s == null) return;
            s.EventRaised -= OnSessionEvent;
            s.EventRaised += OnSessionEvent;
        }

        private void OnStateChanged(GameState state)
        {
            if (state != GameState.Playing) StopTension(false);
            if (state == GameState.Results) PlayResultsJingle();
        }

        private void OnPausedChanged(bool paused)
        {
            if (paused) StopTension(true);
        }

        private void OnSaveDataChanged()
        {
            if (!Muted) return;
            if (voices != null)
            {
                foreach (AudioSource v in voices)
                {
                    if (v != null && v.isPlaying) v.Stop();
                }
            }
            if (loopSource != null && loopSource.isPlaying) loopSource.Stop();
            if (ambientSource != null && ambientSource.isPlaying) ambientSource.Stop();
            ambientLevel = 0f;
        }

        private void PlayResultsJingle()
        {
            GameSession s = session;
            if (jinglePlayed || s == null || s.IsAttract || s.HumanIndex < 0) return;
            jinglePlayed = true;
            HumanOutcome o = director != null ? director.LastOutcome : null;
            int rank;
            if (o != null) rank = o.Rank;
            else
            {
                try
                {
                    rank = s.Sim.RankOf(s.HumanIndex);
                }
                catch (Exception)
                {
                    rank = 0;
                }
            }
            // 2026-12-03: after the human's elimination the Defeat clip already carried the defeat phrase (it is still
            // ringing when the results appear, GameDirector.DeathBeatSeconds later): no second jingle on top of it.
            if (rank != 1 && defeatPlayed) return;
            PlayCue(rank == 1 ? SfxId.WinJingle : SfxId.LoseJingle, 0f, 1f, s.HumanIndex, UiPriority);
        }

        /// <summary>
        /// 2026-12-03: the defeat moment of the live human's own elimination, once per session: the shared Defeat clip
        /// (impact, then the defeat phrase) at full volume, the biome's caught clip under it as its colour, and the haptic.
        /// </summary>
        private void PlayDefeat(int h, int hapticMs)
        {
            PlayCue(SfxId.Defeat, SfxScope.HumanGainDb, 1f, h, HumanPriority);
            PlayCue(SfxId.CaughtSplat, DefeatColourGainDb, DefeatColourPitch, h, HumanPriority);
            Pulse(hapticMs);
            defeatPlayed = true;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Session events (forwarded after each Step, in resolution order).

        /// <summary>Wave D-2, tests only: handles one event as if the bound session had forwarded it.</summary>
        internal void HandleEventForTests(SimEvent e)
        {
            OnSessionEvent(e);
        }

        private void OnSessionEvent(SimEvent e)
        {
            try
            {
                HandleEvent(e);
            }
            catch (Exception ex)
            {
                if (eventErrorLogged) return;
                eventErrorLogged = true;
                Debug.LogError("[PainterIO] Sfx event handling failed: " + ex);
            }
        }

        private void HandleEvent(SimEvent e)
        {
            GameSession s = session;
            if (s == null || e == null) return;
            int h = HumanIndex;
            bool live = Live;
            switch (e.Type)
            {
                case SimEventType.Exit:
                    if (e.Player >= 0 && e.Player < exitPending.Length)
                    {
                        exitPending[e.Player] = true;
                        detachShown[e.Player] = false;
                    }
                    break;

                case SimEventType.Return:
                    OnReturn(s, e, h, live);
                    break;

                case SimEventType.Cut:
                    if (live && h >= 0 && e.Player == h)
                    {
                        PlayCue(SfxId.CutSnap, SfxScope.HumanGainDb, Jitter(0.97f, 0.02f), h, HumanPriority);
                        // Rule v2.8: without the spark skill the human dies at this cut; the defeat pulse of its Eliminated
                        // (same batch) is the only one.
                        if (s.Sim == null || !s.Sim.View.DiesOnCut(h)) Pulse(Haptics.CutReceivedMs);
                    }
                    else if (live && h >= 0 && e.Other == h)
                    {
                        PlayCue(SfxId.CutSnap, SfxScope.HumanGainDb, Jitter(1.08f, 0.02f), h, HumanPriority);
                        Pulse(Haptics.CutDealtMs);
                    }
                    else Spectate(SfxId.CutSnap, ToVector(e.Point), e.Player);
                    break;

                case SimEventType.SparkCaught:
                    if (live && h >= 0 && e.Player == h)
                    {
                        PlayDefeat(h, Haptics.CaughtMs);
                        humanSplatPlayed = true;
                        StopTension(true);
                    }
                    break;

                case SimEventType.Eliminated:
                    if (h >= 0 && e.Player == h)
                    {
                        // Caught: the defeat moment and the 120 ms haptic already played on SparkCaught. Domain lost
                        // (or a bomb, a self cross, rule v2.8 a cut without spark): both play here (wave C, feel-13: the
                        // same caught pulse as a death to the spark; rule v2.5: a rival's bomb pulses longer).
                        if (live && !humanSplatPlayed)
                        {
                            PlayDefeat(h, e.Cause == EliminationCause.Bomb ? Haptics.BombVictimMs : Haptics.CaughtMs);
                        }
                        humanSplatPlayed = true;
                        humanLive = false;
                        StopTension(true);
                    }
                    else if (live && h >= 0 && e.Other == h)
                    {
                        PlayCue(SfxId.CaughtSplat, SfxScope.HumanGainDb, Jitter(1.12f, 0.03f), e.Player, HumanPriority);
                    }
                    else Spectate(SfxId.CaughtSplat, PositionOf(s, e.Player, e.Point), e.Player);
                    break;

                case SimEventType.LassoPocket:
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.LassoZip, SfxScope.HumanGainDb, 1f, h, HumanPriority);
                    break;

                case SimEventType.RingPicked:
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.RingChime, SfxScope.HumanGainDb, 1f, h, HumanPriority);
                    break;

                case SimEventType.RingSpawned:
                    // A world event (not bot-only): a soft, lower chime announces the ring to the human.
                    if (live) PlayCue(SfxId.RingChime, SfxScope.BotGainDb, 0.84f, -1, SpectatorPriority);
                    break;

                // Rule v2.0 (contract 35): the field bonuses reuse the ring chimes; the effects reuse the speed-up and shield cues.
                case SimEventType.BonusPicked:
                    // Rule v2.5: a bomb pickup is announced by its boom (BombExploded, raised right after), not by the chime.
                    if (e.Other == (int)BonusType.Bomb) break;
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.RingChime, SfxScope.HumanGainDb, 1.12f, h, HumanPriority);
                    break;

                case SimEventType.BombExploded:
                    OnBombExploded(s, e, h, live);
                    break;

                case SimEventType.CollectiblePicked:
                    OnCollectiblePicked(s, e, h, live);
                    break;

                case SimEventType.BonusSpawned:
                    // Rule v2.1: the chime announces a bonus the human can pick up (its own Boost or Shield skill; e.Other
                    // is the bonus type). A bonus that only bots can take stays silent.
                    if (live && HumanCanPick(s, h, e.Other)) PlayCue(SfxId.RingChime, SfxScope.BotGainDb, 0.84f, -1, SpectatorPriority);
                    break;

                case SimEventType.BoostStarted:
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.SpeedUp, -1f, 1.15f, h, HumanPriority);
                    break;

                // Wave D-2 (BIOME_TRAITS 5 and 7): trait events, for the live human only.
                case SimEventType.DomainGrew:
                    if (live && h >= 0 && e.Player == h && e.Cells != null && e.Cells.Length > 0)
                    {
                        int k = (int)SfxId.GrowCreep;
                        if (clock - lastSpectatorCue[k] < GrowRepeatSeconds) break;
                        lastSpectatorCue[k] = clock;
                        PlayCue(SfxId.GrowCreep, GrowGainDb, Jitter(1f, 0.03f), h, SpectatorPriority);
                    }
                    break;

                case SimEventType.DomainInherited:
                    if (live && h >= 0 && e.Player == h)
                    {
                        PlayCue(SfxId.KillInherit, SfxScope.HumanGainDb, 1f, h, HumanPriority);
                        Pulse(Haptics.CaptureMs);
                    }
                    break;

                case SimEventType.SpeedBoosted:
                    if (live && h >= 0 && e.Player == h)
                    {
                        float level = Mathf.Clamp((float)e.Value - 1f, 0f, 1f);
                        PlayCue(SfxId.SpeedUp, -1f, 1f + 0.5f * level, h, HumanPriority);
                    }
                    break;

                case SimEventType.ShieldStarted:
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.ShieldShimmer, -1f, 1f, h, HumanPriority);
                    break;

                case SimEventType.ShieldEnded:
                    if (live && h >= 0 && e.Player == h) PlayCue(SfxId.ShieldShimmer, ShieldEndGainDb, ShieldEndPitch, h, HumanPriority);
                    break;
            }
        }

        /// <summary>
        /// Rule v2.1: true when the human of the session can pick up a bonus of that type (0 Boost, 1 Shield;
        /// SimView.CanPickBonus). Without a human (attract) the answer is true: the cue is a world event there.
        /// </summary>
        private static bool HumanCanPick(GameSession s, int h, int bonusType)
        {
            if (s == null || h < 0 || h >= s.Sim.Players.Count) return true;
            if (bonusType < 0 || bonusType >= BonusTypes.Count) return true;
            return s.Sim.View.CanPickBonus(h, (BonusType)bonusType);
        }

        /// <summary>
        /// Rule v2.5: the boom of a field bomb. Full volume with the short haptic for the live human's own bomb; full volume
        /// (no haptic here: the stronger one pulses on its Eliminated with Cause Bomb) when the live human is caught in it;
        /// otherwise an on-screen spectator cue (-12 dB live, -18 dB in Menu or after the human's elimination).
        /// </summary>
        private void OnBombExploded(GameSession s, SimEvent e, int h, bool live)
        {
            Vector2 center = ToVector(e.Point);
            if (live && h >= 0 && e.Player == h)
            {
                PlayCue(SfxId.BombBoom, SfxScope.HumanGainDb, Jitter(1f, 0.03f), h, HumanPriority);
                Pulse(Haptics.BombPickerMs);
                return;
            }
            if (live && HumanCaughtByBomb(s, h, center, e.Value))
            {
                PlayCue(SfxId.BombBoom, SfxScope.HumanGainDb, Jitter(0.94f, 0.02f), e.Player, HumanPriority);
                return;
            }
            Spectate(SfxId.BombBoom, center, e.Player);
        }

        /// <summary>
        /// Bonus level (2026-12-03: coins only, thousands of them, picked several times per second): the live human's coin
        /// (CollectibleKind.Credit) plays the coin chime at SfxSynth.CoinStreakPitch of the current streak with the CoinMs
        /// pulse. A pickup less than CoinMinIntervalSeconds after the last chime is merged into it (no chime, no pulse, the
        /// streak stays alive but does not step); the streak falls back to its first note after CoinStreakResetSeconds
        /// without a pickup. Any other kind, and every bot's pickup, stays silent (no Boost or Shield cue, no fanfare: the
        /// level can no longer be cleared).
        /// </summary>
        private void OnCollectiblePicked(GameSession s, SimEvent e, int h, bool live)
        {
            if (!live || h < 0 || e.Player != h || e.Other != (int)CollectibleKind.Credit) return;
            if (clock - lastCoinPickup > CoinStreakResetSeconds) coinStreak = 0;
            lastCoinPickup = clock;
            if (clock - lastCoinChime < CoinMinIntervalSeconds) return;
            lastCoinChime = clock;
            PlayCue(SfxId.CoinChime, SfxScope.HumanGainDb, SfxSynth.CoinStreakPitch(coinStreak), h, HumanPriority);
            coinStreak++;
            Pulse(Haptics.CoinMs);
        }

        /// <summary>Forgets the coin streak and the chime gate (a new session).</summary>
        private void ResetCoinStreak()
        {
            coinStreak = 0;
            lastCoinPickup = -100f;
            lastCoinChime = -100f;
        }

        /// <summary>
        /// True when the human, alive before this step (Live), is dead now with its head within the bomb's radius: its
        /// Eliminated (Cause Bomb) follows BombExploded in the same batch of events.
        /// </summary>
        private static bool HumanCaughtByBomb(GameSession s, int h, Vector2 center, double radius)
        {
            if (s == null || h < 0 || h >= s.Sim.Players.Count) return false;
            PlayerState p = s.Sim.Players[h];
            if (p.Alive) return false;
            float reach = (float)radius + 0.25f;
            return (ToVector(p.Pos) - center).sqrMagnitude <= reach * reach;
        }

        private void OnReturn(GameSession s, SimEvent e, int h, bool live)
        {
            int p = e.Player;
            if (p < 0 || p >= exitPending.Length) return;
            bool sawDetach = detachShown[p] || (exitPending[p] && s.LastExitDuration(p) >= GameSession.FlickerSeconds);
            exitPending[p] = false;
            detachShown[p] = false;
            int cells = e.Cells != null ? e.Cells.Length : 0;
            // 23.3: the merge sound plays only for a Return with cells or after a visible detach.
            if (cells == 0 && !sawDetach && !e.Chased) return;
            if (live && p == h)
            {
                PlayCue(SfxId.ReturnGloop, SfxScope.HumanGainDb, Jitter(1f, 0.03f), h, HumanPriority);
                if (cells > 0)
                {
                    float k = Mathf.Clamp01((float)cells / SwellFullCells);
                    // Audio rework: the size tier of the fill (small, medium, large) follows the captured area too.
                    PlayCue(SfxId.FillSwell, Mathf.Lerp(-6f, 0f, k), Mathf.Lerp(1.06f, 0.94f, k), h, HumanPriority, SfxVariety.FillTier(cells));
                }
                else if (e.Chased)
                {
                    // Contract 24: saved, but the loop is lost (no capture, no fill): the soft loop lost sound instead.
                    PlayCue(SfxId.LoopLost, -2f, 1f, h, HumanPriority);
                }
                if (e.Chased) Pulse(Haptics.SavedReturnMs);
                else if (cells > 0) Pulse(Haptics.CaptureMs);
            }
            else Spectate(SfxId.ReturnGloop, ToVector(e.Point), p);
        }

        /// <summary>
        /// A cue that is not about the live human: on screen only, -12 dB (live) or -18 dB, then the audio rework gate of
        /// SfxScope.SpectatorGate (a minimum interval per clip, then a chance).
        /// </summary>
        private void Spectate(SfxId id, Vector2 point, int player)
        {
            bool live = Live;
            float? db = SfxScope.EventGainDb(live, false, OnScreen(point));
            if (!db.HasValue) return;
            SfxScope.SpectatorGate(id, live, out float minInterval, out float chance);
            int k = (int)id;
            if (clock - lastSpectatorCue[k] < minInterval) return;
            if (chance < 1f && jitter.NextDouble() >= chance) return;
            lastSpectatorCue[k] = clock;
            PlayCue(id, db.Value, Jitter(1f, 0.04f), player, SpectatorPriority);
        }

        // ------------------------------------------------------------------------------------------------------------
        // Per-frame work.

        private void UpdateDetaches(GameSession s)
        {
            Simulation sim = s.Sim;
            int n = Math.Min(exitPending.Length, sim.Players.Count);
            int h = HumanIndex;
            for (int p = 0; p < n; p++)
            {
                if (!exitPending[p]) continue;
                PlayerState ps = sim.Players[p];
                if (!ps.Alive || ps.Home)
                {
                    exitPending[p] = false;
                    continue;
                }
                if (!s.HasVisibleDetach(p)) continue;
                exitPending[p] = false;
                detachShown[p] = true;
                if (Live && p == h) PlayCue(SfxId.ExitPlop, SfxScope.HumanGainDb, Jitter(1f, 0.04f), p, HumanPriority);
                else Spectate(SfxId.ExitPlop, s.RenderPos(p), p);
            }
        }

        private void UpdateCountdown(GameSession s)
        {
            if (!Live || Paused || s.AwaitingStart || s.Sim.Ended) return;
            int left = SecondsLeft(s);
            if (left == lastCountdownSecond) return;
            if (left < lastCountdownSecond && left >= 1 && left <= CountdownSeconds)
            {
                float pitch = left <= CountdownUrgentSeconds ? CountdownUrgentPitch : 1f;
                PlayCue(SfxId.CountdownTick, -1f, pitch, -1, UiPriority);
            }
            lastCountdownSecond = left;
        }

        /// <summary>Whole seconds left as the HUD shows them (ceiling), 0 once the round is over.</summary>
        private static int SecondsLeft(GameSession s)
        {
            double remaining = s.Sim.Config.RoundDuration - s.Sim.Time;
            if (!(remaining > 0.0)) return 0;
            return (int)Math.Ceiling(remaining - 1e-6);
        }

        private void UpdateTension(GameSession s, float dt)
        {
            bool want = false;
            double eta = double.PositiveInfinity;
            float timeScale = 1f;
            int h = HumanIndex;
            if (s != null && !s.IsClosed && Live && !Paused && !s.AwaitingStart && h >= 0 && !s.Sim.Ended)
            {
                PlayerState p = s.Sim.Players[h];
                if (p.Alive && p.Spark != null)
                {
                    want = true;
                    eta = s.Sim.View.SparkCatchEta(h);
                }
                timeScale = s.Runner.TimeScale;
            }
            // A slow motion lowers the loop a little (readability of the first cut); the sim outcome is unchanged.
            float slow = Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(timeScale));
            TensionPitch = SfxSynth.TensionPitch(eta) * slow;
            if (want && !TensionActive)
            {
                RaiseCue(new SfxCue
                {
                    Id = SfxId.SparkLoop, GainDb = 0f, Pitch = TensionPitch, Player = h,
                    Audible = !Muted && loopSource != null && loopSource.clip != null,
                });
            }
            TensionActive = want;
            float target = want ? SfxSynth.TensionVolume(eta) : 0f;
            float speed = target > tensionLevel ? 1f / TensionFadeInSeconds : 1f / TensionFadeOutSeconds;
            tensionLevel = Mathf.MoveTowards(tensionLevel, target, speed * dt);
            ApplyLoop();
        }

        private void ApplyLoop()
        {
            if (loopSource == null || loopSource.clip == null) return;
            if (tensionLevel > 0.001f && !Muted)
            {
                loopSource.volume = BaseVolume(SfxId.SparkLoop) * tensionLevel * AudioLevels.SfxGain;
                loopSource.pitch = TensionPitch;
                if (!loopSource.isPlaying) loopSource.Play();
            }
            else if (loopSource.isPlaying) loopSource.Stop();
        }

        private void StopTension(bool immediate)
        {
            TensionActive = false;
            if (!immediate) return;
            tensionLevel = 0f;
            if (loopSource != null && loopSource.isPlaying) loopSource.Stop();
        }

        /// <summary>Makes sure exactly one AudioListener exists: adds one here when the camera has none, removes it when another appears.</summary>
        private void UpdateListener(float dt)
        {
            listenerCheckIn -= dt;
            if (listenerCheckIn > 0f) return;
            listenerCheckIn = 1f;
            AudioListener[] all = FindObjectsByType<AudioListener>(FindObjectsSortMode.None);
            int others = 0;
            foreach (AudioListener l in all)
            {
                if (l != null && l != ownListener && l.isActiveAndEnabled) others++;
            }
            if (others == 0 && ownListener == null) ownListener = gameObject.AddComponent<AudioListener>();
            else if (others > 0 && ownListener != null)
            {
                Destroy(ownListener);
                ownListener = null;
            }
        }

        private void UpdateOutputLog(float dt)
        {
            if (outputProbe == null) outputProbe = new float[512];
            AudioListener.GetOutputData(outputProbe, 0);
            for (int i = 0; i < outputProbe.Length; i++)
            {
                float a = Mathf.Abs(outputProbe[i]);
                if (a > outputPeak) outputPeak = a;
            }
            outputLogIn -= dt;
            if (outputLogIn > 0f) return;
            outputLogIn = 1f;
            int playing = 0;
            if (voices != null)
            {
                foreach (AudioSource v in voices)
                {
                    if (v != null && v.isPlaying) playing++;
                }
            }
            Debug.Log("[Sfx] output peak=" + outputPeak.ToString("0.000", CultureInfo.InvariantCulture) + " voices=" + playing
                      + " loop=" + (loopSource != null && loopSource.isPlaying ? "on" : "off"));
            outputPeak = 0f;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Playback.

        private void PlayUi(SfxId id, float gainDb, float minInterval)
        {
            int k = (int)id;
            if (clock - lastUiCue[k] < minInterval) return;
            lastUiCue[k] = clock;
            PlayCue(id, gainDb, 1f, -1, UiPriority);
        }

        /// <summary>
        /// Raises the cue (as decided) and plays it. Audio rework: the voice plays one of the clip's versions (tier &gt;= 0
        /// forces that version, the Fill size tier; otherwise a random one, never the last one again) with the small pitch
        /// and level offsets of SfxVariety; the cue keeps the decided gain and pitch.
        /// </summary>
        private void PlayCue(SfxId id, float gainDb, float pitch, int player, int priority, int tier = -1)
        {
            AudioClip clip = ClipFor(id);
            bool audible = !Muted && clip != null && voices != null;
            RaiseCue(new SfxCue { Id = id, GainDb = gainDb, Pitch = pitch, Player = player, Audible = audible });
            if (!audible) return;
            AudioSource v = TakeVoice();
            if (v == null) return;
            clip = PickVersion(id, clip, tier);
            float pitchSpread = SfxVariety.PitchSpread(id);
            float levelSpread = SfxVariety.LevelSpreadDb(id);
            float vary = levelSpread > 0f ? levelSpread * (float)(jitter.NextDouble() * 2.0 - 1.0) : 0f;
            v.Stop();
            v.clip = clip;
            v.volume = Mathf.Clamp01(BaseVolume(id) * SfxScope.DbToGain(gainDb + vary)) * AudioLevels.SfxGain;
            v.pitch = Mathf.Clamp(pitchSpread > 0f ? Jitter(pitch, pitchSpread) : pitch, 0.25f, 3f);
            v.priority = priority;
            v.Play();
        }

        /// <summary>The clip of a cue: the current biome's set for a biome slot, the shared clip otherwise.</summary>
        private AudioClip ClipFor(SfxId id)
        {
            if (clips == null) return null;
            return IsBiomeSlot(id) ? SlotClip(currentSet, id) : clips[(int)id];
        }

        /// <summary>
        /// Audio rework: the version of a cue's clip to play. tier &gt;= 0 asks for that version (Fill size tiers); else a
        /// random version, never the same twice in a row. The reference clip when the version is not made yet, and always
        /// for a shared clip replaced by a recorded sample.
        /// </summary>
        private AudioClip PickVersion(SfxId id, AudioClip reference, int tier)
        {
            int i = (int)id;
            if (!IsBiomeSlot(id) && clipIsAsset != null && i < clipIsAsset.Length && clipIsAsset[i]) return reference;
            SfxVersionClips vc;
            int key;
            if (IsBiomeSlot(id))
            {
                int b = currentSet != null ? (int)currentSet.Biome : -1;
                vc = b >= 0 && b < versionClips.Length ? versionClips[b] : null;
                key = (int)SlotOf(id);
            }
            else
            {
                vc = sharedVersions;
                key = i;
            }
            if (vc == null) return reference;
            int count = vc.VersionCount(key);
            int index = tier >= 0 ? tier : SfxDsp.PickVersion(count, lastVersion[i], jitter.NextDouble());
            AudioClip chosen = index > 0 ? vc.Version(key, index) : null;
            if (chosen == null) index = 0;
            if (tier < 0) lastVersion[i] = index;
            return chosen != null ? chosen : reference;
        }

        /// <summary>The clip set slot of a biome cue (Exit for the shared ones, which never ask).</summary>
        public static SfxSlot SlotOf(SfxId id)
        {
            switch (id)
            {
                case SfxId.ReturnGloop: return SfxSlot.Return;
                case SfxId.FillSwell: return SfxSlot.Fill;
                case SfxId.CutSnap: return SfxSlot.Cut;
                case SfxId.SparkLoop: return SfxSlot.TensionLoop;
                case SfxId.CaughtSplat: return SfxSlot.Caught;
                case SfxId.LoopLost: return SfxSlot.LoopLost;
                case SfxId.GrowCreep: return SfxSlot.Grow;
                default: return SfxSlot.Exit;
            }
        }

        private AudioSource TakeVoice()
        {
            int best = -1;
            float oldest = float.MaxValue;
            for (int i = 0; i < voices.Length; i++)
            {
                int k = (nextVoice + i) % voices.Length;
                AudioSource v = voices[k];
                if (v == null) continue;
                if (!v.isPlaying)
                {
                    best = k;
                    break;
                }
                if (voiceStart[k] < oldest)
                {
                    oldest = voiceStart[k];
                    best = k;
                }
            }
            if (best < 0) return null;
            nextVoice = (best + 1) % voices.Length;
            voiceStart[best] = clock;
            return voices[best];
        }

        private void RaiseCue(SfxCue cue)
        {
            if (logCues)
            {
                Debug.Log("[Sfx] cue " + cue.Id + " gain=" + cue.GainDb.ToString("0", CultureInfo.InvariantCulture)
                          + "dB pitch=" + cue.Pitch.ToString("0.00", CultureInfo.InvariantCulture) + " player=" + cue.Player
                          + (cue.Audible ? "" : " (muted)"));
            }
            Action<SfxCue> handler = CuePlayed;
            if (handler == null) return;
            try
            {
                handler(cue);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Sfx.CuePlayed subscriber failed: " + e);
            }
        }

        private void Pulse(int ms)
        {
            Haptics.Pulse(ms);
            Action<int> handler = HapticPulsed;
            if (handler == null) return;
            try
            {
                handler(ms);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Sfx.HapticPulsed subscriber failed: " + e);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        private bool OnScreen(Vector2 p)
        {
            Camera c = cachedCamera;
            if (c == null || !c.isActiveAndEnabled)
            {
                c = Camera.main;
                cachedCamera = c;
            }
            if (c == null) return false;
            Vector3 v = c.WorldToViewportPoint(new Vector3(p.x, p.y, 0f));
            return v.x >= -OnScreenMargin && v.x <= 1f + OnScreenMargin && v.y >= -OnScreenMargin && v.y <= 1f + OnScreenMargin;
        }

        private float Jitter(float center, float spread)
        {
            return center * (1f + spread * (float)(jitter.NextDouble() * 2.0 - 1.0));
        }

        private static Vector2 ToVector(Vec2d p)
        {
            return new Vector2((float)p.X, (float)p.Y);
        }

        private static Vector2 PositionOf(GameSession s, int player, Vec2d fallback)
        {
            if (player >= 0 && player < s.Sim.Players.Count) return ToVector(s.Sim.Players[player].Pos);
            return ToVector(fallback);
        }
    }
}
