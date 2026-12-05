// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the runtime behaviour of the TREASURE MAZE, attached by
// GameDirector through BonusLevelView.Attach on the level's host object (destroyed with the session). It owns:
// - the chest's logic (TreasureChestLogic): the touch, the end of the level after the opening sequence
//   (GameDirector.EndBonusLevel with freeze), the coins paid as the show goes (GameSession.AddBonusExtraCoins);
// - the chest in the world (TreasureChestView) and the screen part (TreasureMazeFx: compass, flying coins, "+50",
//   "+N RAPIDITÉ");
// - the sounds of the opening, from the project's code-generated clips (SfxSynth, no audio file): a bright chime at the
//   touch, the win jingle as the lid opens, a chime per coin landing on the counter (rising like a coin streak), a
//   softer one per coin of the time bonus. Nothing plays when the Sfx is muted or missing (tests, -mute, batchmode).
// CameraRig's maze view asks SequenceFocus for the punch-in on the chest during the opening.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class TreasureMazeDriver : MonoBehaviour
    {
        /// <summary>The camera's punch-in on the chest reaches its full weight this long after the touch.</summary>
        public const float FocusSeconds = 0.35f;
        /// <summary>Least time between two chimes of the coins landing or counted (s).</summary>
        public const float ChimeSpacing = 0.05f;
        public const int Voices = 4;

        private static readonly Dictionary<SfxId, AudioClip> clips = new Dictionary<SfxId, AudioClip>();

        /// <summary>The driver of the level being played (null outside a treasure maze).</summary>
        public static TreasureMazeDriver Current { get; private set; }

        private GameSession session;
        private TreasureChestLogic logic;
        private TreasureChestView view;
        private TreasureMazeFx fx;
        private Vector2 chest;
        private float lastChime = -10f, lastSequence = -1f;
        private int landedHeard, bonusHeard;
        private AudioSource[] voices;
        private int nextVoice;

        /// <summary>The level's session, its chest logic, its world view and its screen part (tests, probes).</summary>
        public GameSession Session => session;
        public TreasureChestLogic Logic => logic;
        public TreasureChestView View => view;
        public TreasureMazeFx Fx => fx;
        public Vector2 ChestPosition => chest;

        /// <summary>BonusLevelView.Attach of the treasure maze: the driver on the host, for that session and its chest.</summary>
        public static TreasureMazeDriver Attach(GameSession s, GameObject host, Vec2d chestAt)
        {
            if (s == null || host == null) return null;
            var d = host.AddComponent<TreasureMazeDriver>();
            d.Init(s, chestAt);
            return d;
        }

        /// <summary>
        /// During the opening sequence of that session's chest: the point the camera should frame (the chest) and the weight
        /// of that focus (0 to 1). False otherwise.
        /// </summary>
        public static bool SequenceFocus(GameSession s, out Vector2 focus, out float weight)
        {
            TreasureMazeDriver d = Current;
            focus = Vector2.zero;
            weight = 0f;
            if (d == null || d.session != s || d.logic == null || !d.logic.Opened) return false;
            focus = d.chest + new Vector2(0f, 0.8f);
            float u = Mathf.Clamp01(d.logic.SequenceTime / FocusSeconds);
            weight = u * u * (3f - 2f * u);
            return true;
        }

        private void Init(GameSession s, Vec2d chestAt)
        {
            session = s;
            chest = new Vector2((float)chestAt.X, (float)chestAt.Y);
            Current = this;
            logic = new TreasureChestLogic(s, chestAt, EndLevel);
            try
            {
                view = new TreasureChestView(transform, chest);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] TreasureMazeDriver: chest view failed: " + e);
            }
            try
            {
                fx = new TreasureMazeFx(transform);
                fx.Relabel();
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] TreasureMazeDriver: screen effects failed: " + e);
            }
            if (Audible())
            {
                Clip(SfxId.CoinChime);
                Clip(SfxId.WinJingle);
            }
        }

        private static bool EndLevel(float beatSeconds)
        {
            GameDirector d = GameDirector.Instance;
            return d != null && d.EndBonusLevel(beatSeconds, true);
        }

        private void Update()
        {
            if (session == null || session.IsClosed || logic == null) return;
            GameDirector d = GameDirector.Instance;
            if (d != null && d.Session != session) return;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            try
            {
                bool openedNow = logic.Tick(dt);
                float sequence = logic.Opened ? logic.SequenceTime : -1f;
                if (openedNow) Haptics.Pulse(40);
                if (view != null) view.Tick(dt, sequence);
                if (fx != null)
                {
                    Simulation sim = session.Sim;
                    int h = session.HumanIndex;
                    Vector2 head = h >= 0 ? session.RenderPos(h) : chest;
                    bool paused = d != null && d.IsPaused;
                    // Not at the first ready gate: the opening shot, then the intro card above the pawn, own the screen.
                    bool running = !session.AwaitingStart || sim.Time > 0.0;
                    bool opening = CameraRig.Current != null && CameraRig.Current.MazeOpeningOn(session);
                    bool compass = !logic.Opened && !sim.Ended && !paused && running && !opening && (d == null || d.State == GameState.Playing);
                    Camera cam = CameraRig.Current != null ? CameraRig.Current.Camera : Camera.main;
                    fx.Tick(dt, cam, compass, head, chest, sequence, logic.Payout);
                }
                Sounds(sequence);
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] TreasureMazeDriver failed: " + e);
                enabled = false;
                logic.Flush();
            }
        }

        private void OnDestroy()
        {
            if (logic != null) logic.Flush();
            if (view != null) view.Destroy();
            if (fx != null) fx.Destroy();
            view = null;
            fx = null;
            if (Current == this) Current = null;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sounds.

        private void Sounds(float sequence)
        {
            if (sequence < 0f)
            {
                lastSequence = sequence;
                return;
            }
            float before = lastSequence;
            lastSequence = sequence;
            if (before < 0f) Play(SfxId.CoinChime, -2f, 1.5f);
            if (before < TreasureChestPayout.FreezeSeconds && sequence >= TreasureChestPayout.FreezeSeconds) Play(SfxId.WinJingle, 0f, 1f);
            // A chime per coin landing on the counter, rising like a coin streak.
            int landed = 0;
            while (landed < TreasureChestPayout.BurstCoins && TreasureChestPayout.LandingTime(landed) <= sequence) landed++;
            if (landed > landedHeard && sequence - lastChime >= ChimeSpacing)
            {
                Play(SfxId.CoinChime, -4f, SfxSynth.CoinStreakPitch(landed));
                lastChime = sequence;
                landedHeard = landed;
            }
            // A softer, higher one per coin of the time bonus counted.
            int counted = logic.Payout.BonusDueAt(sequence);
            if (counted > bonusHeard && sequence - lastChime >= ChimeSpacing)
            {
                Play(SfxId.CoinChime, -8f, 1.5f + 0.5f * counted / Mathf.Max(1f, logic.Payout.TimeBonus));
                lastChime = sequence;
                bonusHeard = counted;
            }
        }

        private static bool Audible()
        {
            Sfx s = Sfx.Instance;
            return s != null && !s.Muted;
        }

        private void Play(SfxId id, float gainDb, float pitch)
        {
            if (!Audible()) return;
            AudioClip clip = Clip(id);
            if (clip == null) return;
            if (voices == null)
            {
                voices = new AudioSource[Voices];
                for (int k = 0; k < Voices; k++)
                {
                    voices[k] = gameObject.AddComponent<AudioSource>();
                    voices[k].playOnAwake = false;
                    voices[k].spatialBlend = 0f;
                    voices[k].ignoreListenerPause = true;
                }
            }
            AudioSource v = voices[nextVoice];
            nextVoice = (nextVoice + 1) % Voices;
            v.clip = clip;
            v.pitch = Mathf.Clamp(pitch, 0.5f, 3f);
            v.volume = Mathf.Clamp01(Sfx.BaseVolume(id) * SfxScope.DbToGain(gainDb)) * AudioLevels.SfxGain;
            v.Play();
        }

        /// <summary>The code-generated clip of a cue, made once per run.</summary>
        private static AudioClip Clip(SfxId id)
        {
            if (clips.TryGetValue(id, out AudioClip clip) && clip != null) return clip;
            try
            {
                clip = SfxSynth.CreateClip(id);
                if (clip != null) clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] TreasureMazeDriver: clip " + id + " failed: " + e.Message);
                clip = null;
            }
            clips[id] = clip;
            return clip;
        }
    }
}
