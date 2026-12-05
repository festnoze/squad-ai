// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 4, agent BS): the runtime behaviour of the SLALOM, added to the
// level's host object by SlalomLevel.Attach (BonusLevelView.Attach) and destroyed with the session.
// - Score: every frame the human's path since the last frame goes through SlalomScore (Core): a gate passed pays
//   GameSession.AddBonusExtraCoins(min(streak, 3)), a missed gate resets the streak, the finish line pays 2 + the gates
//   passed and ends the level after a short beat (GameDirector.EndBonusLevel, the pawn keeps running in the run-out).
// - World: the gates (two poles and a banner, red and blue in turn; gold when passed, grey when missed), the turbo strips
//   (rows of chevrons rippling forward) and the finish line (a chequered band with a gold pole on each side), drawn in one
//   overlay QuadBatch (the biome's overlay shader, like every actor overlay), only what the camera sees.
// - HUD (its own canvas, over the bonus level HUD): the streak chip "SÉRIE x3" under the coin counter with the gates
//   passed, "+2" or "RATÉ" popping at a gate, "TURBO !" when a strip fires, "ARRIVÉE !" with the finish payout.
// Nothing here changes the simulation.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;
using UnityEngine.UI;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(150)]
    public sealed class SlalomDriver : MonoBehaviour
    {
        /// <summary>Canvas order of the slalom HUD (over the bonus level HUD's 12, under the tutorial's 15).</summary>
        public const int SortingOrder = 13;

        /// <summary>The streak chip: centre below the safe top (under the coin counter), size, font sizes.</summary>
        public const float StreakY = 338f;
        public static readonly Vector2 StreakSize = new Vector2(380f, 86f);
        public const int StreakFontSize = 50, GatesFontSize = 34, PopupFontSize = 64, BannerFontSize = 118, BannerPayFontSize = 76;

        /// <summary>Seconds a gate popup lives, a gate flash lasts, the turbo text shows.</summary>
        public const float PopupSeconds = 0.85f, GateFlashSeconds = 0.5f, TurboTextSeconds = 0.9f;

        /// <summary>Pole radius and banner disc radius (u).</summary>
        public const float PoleRadius = 0.34f, BannerRadius = 0.2f;

        private static readonly Color Red = new Color32(0xFF, 0x4D, 0x5E, 0xFF);
        private static readonly Color Blue = new Color32(0x3F, 0xA9, 0xFF, 0xFF);
        private static readonly Color Gold = new Color32(0xFF, 0xC9, 0x3C, 0xFF);
        private static readonly Color Grey = new Color32(0x8A, 0x8F, 0xA8, 0xFF);
        private static readonly Color Cyan = new Color32(0x4D, 0xFF, 0xF0, 0xFF);
        private static readonly Color Missed = new Color32(0xFF, 0x6B, 0x5E, 0xFF);

        private GameSession session;
        private BonusTrack track;
        private SlalomScore score;
        private readonly List<SlalomEvent> events = new List<SlalomEvent>();
        private Vec2d last;
        private bool hasLast, endAsked, wasBoosted, errorLogged;
        private float clock;
        private float[] gateFxAt;
        private bool[] gatePassed, gateJudged;
        private float finishAt = -1f, turboAt = -100f, streakPop;
        private int finishCoins;

        private QuadBatch batch;
        private CanvasGroup group;
        private RectTransform safe, streakRect, bannerRect;
        private Text streakLabel, gatesLabel, bannerLabel, bannerPayLabel, turboLabel;
        private CanvasGroup streakGroup;

        private struct Popup
        {
            public Text Label;
            public Vector2 World;
            public float Born;
        }

        private readonly Popup[] popups = new Popup[6];
        private int nextPopup;

        /// <summary>The score of the run (tests, probes).</summary>
        public SlalomScore Score => score;

        /// <summary>True once the finish line asked GameDirector to end the level.</summary>
        public bool FinishSeen => finishAt >= 0f;

        /// <summary>Binds the driver to its session and track and builds its world batch and HUD.</summary>
        public void Bind(GameSession s, BonusTrack t)
        {
            session = s;
            track = t;
            score = new SlalomScore(t);
            int n = t.Gates.Length;
            gateFxAt = new float[n];
            gatePassed = new bool[n];
            gateJudged = new bool[n];
            for (int k = 0; k < n; k++) gateFxAt[k] = -100f;
            try
            {
                Shader overlay = BiomeTheme.Current != null ? BiomeTheme.Current.ResolveOverlay() : null;
                batch = new QuadBatch("SlalomWorld", transform, overlay, 3000, 25, QuadBatchKind.Overlay);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] SlalomDriver: world batch failed: " + e.Message);
            }
            try
            {
                BuildHud();
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] SlalomDriver: HUD failed: " + e.Message);
            }
        }

        private void OnDestroy()
        {
            batch?.Destroy();
            batch = null;
        }

        private void LateUpdate()
        {
            if (session == null) return;
            try
            {
                Step(Mathf.Min(Time.unscaledDeltaTime, 0.1f));
            }
            catch (Exception e)
            {
                if (errorLogged) return;
                errorLogged = true;
                Debug.LogError("[PainterIO] SlalomDriver failed: " + e);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        private void Step(float dt)
        {
            GameDirector d = GameDirector.Instance;
            bool live = d != null && d.Session == session && !session.IsClosed && session.Sim != null && session.HumanIndex >= 0;
            if (!live)
            {
                if (group != null) group.alpha = 0f;
                batch?.Hide();
                return;
            }
            clock += dt;
            Simulation sim = session.Sim;
            PlayerState p = sim.Players[session.HumanIndex];
            Vec2d pos = p.Pos;
            if (!hasLast)
            {
                last = pos;
                hasLast = true;
            }
            else if (pos.Y > last.Y)
            {
                events.Clear();
                score.Advance(last, pos, events);
                last = pos;
                for (int k = 0; k < events.Count; k++) Handle(events[k], d);
            }

            bool boosted = p.BoostEnd > sim.Time;
            if (boosted && !wasBoosted) turboAt = clock;
            wasBoosted = boosted;

            UpdateHud(dt, d);
            Draw(sim);
        }

        private void Handle(SlalomEvent e, GameDirector d)
        {
            switch (e.Kind)
            {
                case SlalomEventKind.GatePassed:
                    session.AddBonusExtraCoins(e.Coins);
                    gatePassed[e.Gate] = true;
                    gateJudged[e.Gate] = true;
                    gateFxAt[e.Gate] = clock;
                    streakPop = 1f;
                    ShowPopup(track.Gates[e.Gate].Center, Strings.Format("bonus.slalom.gate_pay", e.Coins), Gold);
                    Haptics.Pulse(12);
                    Sfx.PlayToastTick();
                    break;
                case SlalomEventKind.GateMissed:
                    gatePassed[e.Gate] = false;
                    gateJudged[e.Gate] = true;
                    gateFxAt[e.Gate] = clock;
                    ShowPopup(track.Gates[e.Gate].Center, Strings.Get("bonus.slalom.miss"), Missed);
                    break;
                case SlalomEventKind.Finished:
                    session.AddBonusExtraCoins(e.Coins);
                    finishCoins = e.Coins;
                    finishAt = clock;
                    Haptics.Pulse(40);
                    if (!endAsked && d != null) endAsked = d.EndBonusLevel(SlalomLevel.FinishBeatSeconds, false);
                    break;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // HUD.

        private void BuildHud()
        {
            UiKit.CreateCanvas(transform, "SlalomHud", SortingOrder, out group, out safe);
            group.blocksRaycasts = false;
            group.interactable = false;

            streakRect = UiKit.Rect("Streak", safe);
            UiKit.Place(streakRect, UiKit.TopCenter, new Vector2(0f, -StreakY), StreakSize);
            streakGroup = streakRect.gameObject.AddComponent<CanvasGroup>();
            float radius = StreakSize.y * 0.5f;
            Image rim = UiKit.Rounded(streakRect, "Rim", UiKit.WithAlpha(Gold, 0.75f), radius + 3f);
            UiKit.Stretch(rim.rectTransform);
            rim.rectTransform.offsetMin = new Vector2(-3f, -3f);
            rim.rectTransform.offsetMax = new Vector2(3f, 3f);
            Image bg = UiKit.Rounded(streakRect, "Background", UiKit.WithAlpha(UiKit.Navy, 0.82f), radius);
            UiKit.Stretch(bg.rectTransform);
            streakLabel = UiKit.Label(streakRect, "Value", StreakFontSize, Gold, TextAnchor.MiddleCenter, true, true);
            UiKit.Stretch(streakLabel.rectTransform);

            gatesLabel = UiKit.Label(safe, "Gates", GatesFontSize, UiKit.Light, TextAnchor.MiddleCenter);
            UiKit.AddOutline(gatesLabel.gameObject, 2f, 0.6f);
            UiKit.Place(gatesLabel.rectTransform, UiKit.TopCenter, new Vector2(0f, -StreakY - 72f), new Vector2(600f, 50f));

            turboLabel = UiKit.Label(safe, "Turbo", 88, Cyan, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(turboLabel.gameObject, 4f, 0.8f);
            UiKit.Place(turboLabel.rectTransform, UiKit.Center, new Vector2(0f, 420f), new Vector2(900f, 120f));

            bannerRect = UiKit.Rect("Finish", safe);
            UiKit.Place(bannerRect, UiKit.Center, new Vector2(0f, 260f), new Vector2(1000f, 260f));
            bannerLabel = UiKit.Label(bannerRect, "Title", BannerFontSize, Gold, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(bannerLabel.gameObject, 5f, 0.85f);
            UiKit.Place(bannerLabel.rectTransform, UiKit.Center, new Vector2(0f, 50f), new Vector2(1000f, 140f));
            bannerPayLabel = UiKit.Label(bannerRect, "Pay", BannerPayFontSize, UiKit.Light, TextAnchor.MiddleCenter, true, true);
            UiKit.AddOutline(bannerPayLabel.gameObject, 4f, 0.85f);
            UiKit.Place(bannerPayLabel.rectTransform, UiKit.Center, new Vector2(0f, -70f), new Vector2(1000f, 100f));

            for (int k = 0; k < popups.Length; k++)
            {
                Text t = UiKit.Label(safe, "Popup" + k, PopupFontSize, Gold, TextAnchor.MiddleCenter, true, true);
                UiKit.AddOutline(t.gameObject, 4f, 0.85f);
                t.rectTransform.sizeDelta = new Vector2(500f, 100f);
                t.enabled = false;
                popups[k] = new Popup { Label = t, Born = -100f };
            }
        }

        private void ShowPopup(Vec2d world, string text, Color color)
        {
            if (popups[0].Label == null) return;
            int k = nextPopup;
            nextPopup = (nextPopup + 1) % popups.Length;
            popups[k].World = new Vector2((float)world.X, (float)world.Y);
            popups[k].Born = clock;
            popups[k].Label.text = text;
            popups[k].Label.color = color;
            popups[k].Label.enabled = true;
        }

        private void UpdateHud(float dt, GameDirector d)
        {
            if (group == null) return;
            bool show = !d.IsPaused && d.State == GameState.Playing && !session.AwaitingStart;
            group.alpha = Mathf.MoveTowards(group.alpha, show ? 1f : 0f, dt / 0.2f);

            // Streak chip: shown from the first gate passed in a row; pops at each gate.
            int streak = score.Streak;
            streakGroup.alpha = Mathf.MoveTowards(streakGroup.alpha, streak > 0 && finishAt < 0f ? 1f : 0f, dt / 0.15f);
            if (streak > 0) streakLabel.text = Strings.Format("bonus.slalom.streak", streak);
            streakPop = Mathf.Max(0f, streakPop - dt / 0.3f);
            float k = streakPop * streakPop * (3f - 2f * streakPop);
            streakRect.localScale = Vector3.one * (1f + 0.3f * k);
            gatesLabel.text = Strings.Format("bonus.slalom.gates", score.GatesPassed, score.GateCount);
            gatesLabel.enabled = finishAt < 0f;

            // TURBO !
            float tu = (clock - turboAt) / TurboTextSeconds;
            turboLabel.enabled = tu >= 0f && tu < 1f && finishAt < 0f;
            if (turboLabel.enabled)
            {
                turboLabel.text = Strings.Get("bonus.slalom.turbo");
                turboLabel.color = UiKit.WithAlpha(Cyan, 1f - tu * tu);
                turboLabel.rectTransform.localScale = Vector3.one * (0.8f + 0.5f * Mathf.Sqrt(tu));
            }

            // ARRIVÉE ! and the finish payout.
            bool banner = finishAt >= 0f;
            bannerRect.gameObject.SetActive(banner);
            if (banner)
            {
                float u = clock - finishAt;
                bannerLabel.text = Strings.Get("bonus.slalom.finish");
                bannerPayLabel.text = Strings.Format("bonus.slalom.finish_pay", finishCoins);
                float pop = u < 0.25f ? Mathf.Lerp(0.4f, 1.15f, u / 0.25f) : Mathf.Lerp(1.15f, 1f, Mathf.Clamp01((u - 0.25f) / 0.2f));
                bannerRect.localScale = Vector3.one * pop;
                bannerPayLabel.enabled = u > 0.3f;
            }

            // Popups follow their gate on screen, rise and fade.
            Camera cam = MainCamera();
            for (int i = 0; i < popups.Length; i++)
            {
                Text t = popups[i].Label;
                if (t == null || !t.enabled) continue;
                float a = (clock - popups[i].Born) / PopupSeconds;
                if (a >= 1f || cam == null)
                {
                    t.enabled = false;
                    continue;
                }
                Vector3 screen = cam.WorldToScreenPoint(new Vector3(popups[i].World.x, popups[i].World.y, 0f));
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(safe, screen, null, out Vector2 local))
                {
                    t.rectTransform.anchorMin = t.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                    t.rectTransform.anchoredPosition = local + new Vector2(0f, 90f + 120f * a);
                }
                Color c = t.color;
                c.a = 1f - a * a;
                t.color = c;
                t.rectTransform.localScale = Vector3.one * (a < 0.15f ? Mathf.Lerp(0.5f, 1.2f, a / 0.15f) : 1.2f - 0.2f * a);
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // World.

        private void Draw(Simulation sim)
        {
            if (batch == null || !batch.HasMaterial) return;
            Camera cam = MainCamera();
            float lo = float.NegativeInfinity, hi = float.PositiveInfinity;
            if (cam != null && cam.orthographic)
            {
                float y = cam.transform.position.y;
                lo = y - cam.orthographicSize - 4f;
                hi = y + cam.orthographicSize + 4f;
            }
            batch.Begin();
            float t = clock;

            // Turbo strips: a soft glow and rows of chevrons rippling forward.
            foreach (SlalomTurbo z in track.Turbos)
            {
                if (z.Y1 < lo || z.Y0 > hi) continue;
                var c = new Vector2((float)(0.5 * (z.X0 + z.X1)), (float)(0.5 * (z.Y0 + z.Y1)));
                float w = (float)(z.X1 - z.X0), h = (float)(z.Y1 - z.Y0);
                float glow = Mathf.Max(w, h) * 0.6f;
                batch.AddOverlay(c, new Vector2(glow, glow), 0f, OverlayShape.Halo, new Vector3(0.35f, 0.6f, 0f), Cyan.linear, 0.35f, 1f);
                for (int row = 0; row < 3; row++)
                {
                    float ry = (float)z.Y0 + h * (row + 0.5f) / 3f;
                    float wave = Mathf.Repeat(t * 2.2f - row * 0.33f, 1f);
                    float bright = 0.45f + 0.55f * (1f - wave);
                    for (int col = 0; col < 3; col++)
                    {
                        float rx = (float)z.X0 + w * (col + 0.5f) / 3f;
                        batch.AddOverlay(new Vector2(rx, ry), new Vector2(0.8f, 0.8f), Mathf.PI * 0.5f, OverlayShape.Chevron,
                                         new Vector3(0.16f, 0.1f, 0.6f), Color.Lerp(Cyan, Color.white, 0.3f * (1f - wave)).linear, bright, 1f);
                    }
                }
            }

            // Gates: a banner between two poles, red and blue in turn.
            for (int k = 0; k < track.Gates.Length; k++)
            {
                SlalomGate g = track.Gates[k];
                if (g.Y < lo || g.Y > hi) continue;
                Color baseColor = (k & 1) == 0 ? Red : Blue;
                float fx = Mathf.Clamp01((t - gateFxAt[k]) / GateFlashSeconds);
                Color color = !gateJudged[k] ? baseColor : gatePassed[k] ? Color.Lerp(Color.white, Gold, fx) : Color.Lerp(baseColor, Grey, fx);
                float opacity = gateJudged[k] && !gatePassed[k] ? 0.55f : 1f;
                var center = new Vector2((float)g.X, (float)g.Y);
                float off = (float)BonusTrack.PoleOffset;
                // The banner: a row of overlapping discs, lighter than the poles.
                int count = 13;
                for (int i = 1; i < count - 1; i++)
                {
                    float x = -off + 2f * off * i / (count - 1);
                    AddDisc(center + new Vector2(x, 0f), BannerRadius, Color.Lerp(color, Color.white, 0.25f).linear, 0.55f * opacity);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 pole = center + new Vector2(side * off, 0f);
                    AddDisc(pole + new Vector2(0.12f, -0.12f), PoleRadius, new Color(0.02f, 0.02f, 0.05f), 0.35f * opacity);
                    AddDisc(pole, PoleRadius, color.linear, opacity);
                    AddDisc(pole + new Vector2(-0.09f, 0.09f), PoleRadius * 0.38f, Color.Lerp(color, Color.white, 0.7f).linear, 0.9f * opacity);
                }
                if (gateJudged[k] && gatePassed[k] && fx < 1f)
                {
                    float half = off + 1.6f;
                    float r = off * (0.5f + 0.8f * fx);
                    batch.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Flash, new Vector3(r / half, 0.08f / half, 0.6f),
                                     Gold.linear, 0.9f * (1f - fx), 1f);
                    for (int i = 0; i < 4; i++)
                    {
                        float a = i * Mathf.PI * 0.5f + 0.6f;
                        Vector2 at = center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (0.8f + 2.2f * fx);
                        batch.AddOverlay(at, new Vector2(0.35f, 0.35f), a + 3f * fx, OverlayShape.Glint, new Vector3(0.3f, 0.35f, 0.08f),
                                         Color.Lerp(Gold, Color.white, 0.5f).linear, 1f - fx * fx, 1f);
                    }
                }
            }

            // Finish line: a chequered band across the corridor, a gold pole on each side; sparkles after the crossing.
            float fy = (float)track.FinishY;
            if (fy + 2f >= lo && fy - 2f <= hi)
            {
                track.WallsAt(track.FinishY, out double left, out double right);
                float l = (float)left + 0.45f, r = (float)right - 0.45f;
                int cells = Mathf.Max(4, Mathf.RoundToInt((r - l) / 0.75f));
                float cw = (r - l) / cells;
                for (int row = 0; row < 2; row++)
                {
                    for (int i = 0; i < cells; i++)
                    {
                        bool white = ((i + row) & 1) == 0;
                        Vector2 at = new Vector2(l + cw * (i + 0.5f), fy + (row == 0 ? -0.36f : 0.36f));
                        AddDisc(at, cw * 0.62f, white ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.03f, 0.04f, 0.08f), 0.92f);
                    }
                }
                for (int side = 0; side < 2; side++)
                {
                    Vector2 pole = new Vector2(side == 0 ? l : r, fy);
                    batch.AddOverlay(pole, new Vector2(1.6f, 1.6f), 0f, OverlayShape.Halo, new Vector3(0.3f, 0.5f, 0f), Gold.linear,
                                     0.5f + 0.2f * Mathf.Sin(t * 5f), 1f);
                    AddDisc(pole, 0.5f, Gold.linear, 1f);
                    AddDisc(pole + new Vector2(-0.14f, 0.14f), 0.18f, Color.Lerp(Gold, Color.white, 0.7f).linear, 0.9f);
                }
                if (finishAt >= 0f)
                {
                    float u = t - finishAt;
                    for (int i = 0; i < 14; i++)
                    {
                        float a = i * 2.39996f;
                        float life = Mathf.Repeat(u * 0.9f + i * 0.13f, 1f);
                        Vector2 at = new Vector2(Mathf.Lerp(l, r, Mathf.Repeat(i * 0.618f, 1f)), fy + life * 7f);
                        batch.AddOverlay(at, new Vector2(0.45f, 0.45f) * (1f - life * 0.5f), a + u * 2f, OverlayShape.Glint,
                                         new Vector3(0.3f, 0.35f, 0.08f), (i % 3 == 0 ? Color.white : Gold).linear, 1f - life, 1f);
                    }
                }
            }
            batch.End();
        }

        private void AddDisc(Vector2 center, float radius, Color linear, float opacity)
        {
            float half = radius / 0.9f;
            batch.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Disc, new Vector3(0.9f, 0f, 0f), linear, opacity, 1f);
        }

        private static Camera MainCamera()
        {
            CameraRig rig = CameraRig.Current;
            Camera cam = rig != null ? rig.Camera : null;
            return cam != null ? cam : Camera.main;
        }
    }
}
