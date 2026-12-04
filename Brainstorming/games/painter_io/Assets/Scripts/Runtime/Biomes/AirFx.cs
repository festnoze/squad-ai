// Contract 25 (five biomes, docs/NEW_BIOMES_AIR_VIRUS.md 6.2 and 6.5): the extra effects of the Air biome, on top of
// what the composite (AirComposite), the beads (AirBead) and the shared overlays (AirOverlay) already draw:
// - small soap bubbles shed by every pearl, more while it is out of its domain: they drift back and up with a slight
//   sway, and about one in three pops at the end of its life (the others fade);
// - the cut (La Revanche): the gust runs along the ribbon (the retraction front, AirOverlay shape 3) and the bubbles
//   pop one by one behind it. AirFx follows each chase like FireFx follows its fuse (RetractionView.DropletS and
//   DropletRadius give the place and size of the droplets): when the front has passed a droplet, a bubble shows there
//   for a short, staggered delay, then pops; the wisp of mist that AirBead draws for the droplet is what remains;
// - cut point: a pop and a few bubbles thrown out; exit: a few bubbles where the pearl leaves its domain; capturing
//   return: a few bubbles and puffs of mist rising from the return point;
// - elimination: the bubble pops (a large pop, bubbles thrown out) and the mist thins out: puffs rise from the cells
//   the player owned while the composite opens holes in the bank (_PIO_PlayerFade).
// Budget: at most MaxParticles (200) live particles (bubbles, pops, puffs), contract 25.5. Everything is drawn in one
// code-built QuadBatch with the biome's Overlay shader (BiomeTheme.ResolveOverlay, never Shader.Find), above the
// splash and under the pearls. Pure C# simulation, preallocated arrays, no per-frame managed allocation once warmed up.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(160)]   // after ActorViews (150): this frame's retraction fronts are published
    public class AirFx : BiomeFxBehaviour
    {
        public override BiomeId Biome => BiomeId.Air;

        /// <summary>Contract 25.5: extra particles of a biome are capped at 200.</summary>
        public const int MaxParticles = 200;

        /// <summary>AirOverlay shape ids used by AirFx (UV1.x), in the range QuadBatch reserves for biome effects.</summary>
        public const int ShapeBubble = 6, ShapePop = 7, ShapePuff = 8;

        /// <summary>Bubbles shed per second by a pearl out of / in its domain.</summary>
        public const float BubbleRateOut = 3.5f, BubbleRateHome = 1.2f;

        /// <summary>Lifetime range of a shed bubble (seconds).</summary>
        public const float BubbleLifeMin = 1.1f, BubbleLifeMax = 2.0f;

        /// <summary>Share of the shed bubbles that pop at the end of their life (the others fade out).</summary>
        public const float BubblePopShare = 0.35f;

        /// <summary>A bubble of the chain behind the gust pops this long after the front passed it (seconds, staggered).</summary>
        public const float ChainPopDelayMin = 0.10f, ChainPopDelayMax = 0.42f;

        /// <summary>Duration of a pop (seconds), and the half size of its quad in bubble half sizes.</summary>
        public const float PopSeconds = 0.32f, PopScale = 3.2f;

        /// <summary>Sorting order: between the splash (20) and the pearls (30).</summary>
        public const int ParticleSortingOrder = 25;

        // Front travel speed along the trail (contract 4), to date the moment the front passed a droplet.
        private const float FrontWorldSpeed = (float)(Tuning.SparkSpeedFactor * Tuning.PawnSpeed);
        // RetractionView draws droplet k once the bulb's back is 0.1 u past it: about 0.7 u behind the front.
        private const float DropletLag = 0.7f;
        private const float DomainSampleSeconds = 0.5f;
        private const int DomainSamples = 24;
        private const int MaxPendingPuffs = 32;

        public enum Kind : byte { Bubble = 0, Pop = 1, Puff = 2 }

        private struct PendingPuff
        {
            public Vector2 Pos;
            public float At;
            public int Player;
        }

        // Particles (structure of arrays).
        private readonly Vector2[] pos = new Vector2[MaxParticles];
        private readonly Vector2[] vel = new Vector2[MaxParticles];
        private readonly float[] age = new float[MaxParticles];
        private readonly float[] life = new float[MaxParticles];
        private readonly float[] size = new float[MaxParticles];
        private readonly float[] seed = new float[MaxParticles];
        private readonly Kind[] kind = new Kind[MaxParticles];
        private readonly bool[] pops = new bool[MaxParticles];
        private readonly Color[] color = new Color[MaxParticles];
        private int count;

        // The chase of each player: the cut it follows and how many droplets the front has left behind so far.
        private readonly double[] chainCut = new double[Tuning.PlayerCount];
        private readonly int[] chainCount = new int[Tuning.PlayerCount];
        private readonly bool[] chainLive = new bool[Tuning.PlayerCount];

        private readonly float[] bubbleDebt = new float[Tuning.PlayerCount];
        private readonly Vector2[][] domain = new Vector2[Tuning.PlayerCount][];
        private readonly int[] domainCount = new int[Tuning.PlayerCount];
        private readonly Vector2[] lastPearl = new Vector2[Tuning.PlayerCount];
        private readonly bool[] hadPearl = new bool[Tuning.PlayerCount];
        private readonly bool[] detachShown = new bool[Tuning.PlayerCount];
        private readonly int[] seenScratch = new int[Tuning.PlayerCount];
        private readonly List<PendingPuff> pending = new List<PendingPuff>(MaxPendingPuffs);

        private QuadBatch particleBatch;
        private Simulation boundSim;
        private float clock, domainClock;
        private uint rng = 0x51A7B0B1u;
        private bool hidden = true;
        private bool errorLogged;

        /// <summary>Live particles (bubbles, pops, puffs), never above MaxParticles.</summary>
        public int ParticleCount => count;

        /// <summary>The effects clock (follows the session: stops in pause, slows in slow motion).</summary>
        public float Clock => clock;

        protected override void OnAttached()
        {
            for (int i = 0; i < domain.Length; i++) domain[i] = new Vector2[DomainSamples];
        }

        protected override void OnBind(GameSession session)
        {
            ResetAll();
        }

        private void OnDestroy()
        {
            particleBatch?.Destroy();
            particleBatch = null;
        }

        private void ResetAll()
        {
            count = 0;
            pending.Clear();
            for (int i = 0; i < chainCut.Length; i++)
            {
                chainCut[i] = double.NaN;
                chainCount[i] = 0;
                chainLive[i] = false;
                bubbleDebt[i] = 0f;
                domainCount[i] = 0;
                hadPearl[i] = false;
                detachShown[i] = false;
            }
            domainClock = 0f;
            boundSim = Session != null ? Session.Sim : null;
            particleBatch?.Hide();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Sim events (forwarded by BiomeFxHost after each Step, in resolution order).

        public override void OnSimEvent(SimEvent e)
        {
            if (e == null) return;
            GameSession s = Session;
            if (s == null || s.Sim == null) return;
            int p = e.Player;
            bool valid = p >= 0 && p < chainCut.Length && p < s.Sim.Players.Count;
            switch (e.Type)
            {
                case SimEventType.Cut:
                {
                    Vector2 at = ToVector(e.Point);
                    SpawnPop(at, 0.2f, valid ? p : 0);
                    BurstBubbles(at, 6, 1.6f, valid ? p : 0);
                    break;
                }
                case SimEventType.Return:
                    if (!valid || e.Chased || e.Cells == null || e.Cells.Length == 0) break;
                    // The mist rolls in from the return point: a few bubbles and puffs rise there.
                    BurstBubbles(ToVector(e.Point), 4, 0.9f, p);
                    for (int k = 0; k < 2; k++) SpawnPuff(ToVector(e.Point) + Jitter(0.25f), p, 0.7f + 0.3f * Next01(), 0.3f + 0.15f * Next01(), 0.4f);
                    break;
                case SimEventType.Eliminated:
                    if (valid) OnEliminated(s, p);
                    break;
            }
        }

        private void OnEliminated(GameSession s, int p)
        {
            Vector2 at = hadPearl[p] ? lastPearl[p] : s.RenderPos(p);
            // The bubble pops.
            SpawnPop(at, 0.42f, p);
            BurstBubbles(at, 12, 2.6f, p);
            SpawnPuff(at, p, 1.0f, 0.5f, 0.45f);
            // The mist thins out: puffs rise from the cells it owned while the composite opens holes in the bank.
            int n = domainCount[p];
            for (int k = 0; k < n && pending.Count < MaxPendingPuffs; k++)
            {
                pending.Add(new PendingPuff { Pos = domain[p][k], At = clock + 0.05f + 0.5f * Next01(), Player = p });
            }
            domainCount[p] = 0;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Frame.

        private void LateUpdate()
        {
            try
            {
                Tick();
            }
            catch (Exception e)
            {
                if (errorLogged) return;
                errorLogged = true;
                Debug.LogError("[PainterIO] AirFx failed: " + e);
            }
        }

        private void Tick()
        {
            GameSession s = Session;
            if (BiomeTheme.Current.Id != BiomeId.Air || s == null || s.IsClosed || s.Sim == null)
            {
                HideAll();
                return;
            }
            if (s.Sim != boundSim) ResetAll();   // an attract restart replaced the Simulation
            EnsureBatch();
            hidden = false;

            float scale = s.Runner.Paused ? 0f : Mathf.Max(0f, s.Runner.TimeScale);
            float dt = Mathf.Min(Mathf.Max(0f, Time.unscaledDeltaTime), 0.1f) * scale;
            clock += dt;
            Simulation sim = s.Sim;
            int n = Mathf.Min(sim.Players.Count, chainCut.Length);

            if (clock - domainClock >= DomainSampleSeconds || domainClock <= 0f)
            {
                domainClock = clock;
                SampleDomains(sim, n);
            }

            for (int p = 0; p < n; p++)
            {
                PlayerState ps = sim.Players[p];
                TickPearl(s, ps, p, dt);
                TickChain(s, ps, p);
            }
            for (int k = pending.Count - 1; k >= 0; k--)
            {
                if (pending[k].At > clock) continue;
                SpawnPuff(pending[k].Pos, pending[k].Player, 0.9f + 0.5f * Next01(), 0.3f + 0.15f * Next01(), 0.38f);
                pending.RemoveAt(k);
            }
            StepParticles(dt);
            Draw();
        }

        private void TickPearl(GameSession s, PlayerState ps, int p, float dt)
        {
            if (!ps.Alive)
            {
                hadPearl[p] = false;
                return;
            }
            Vector2 at = s.RenderPos(p);
            lastPearl[p] = at;
            hadPearl[p] = true;
            // Exit (23.3 debounce: only once the detach is visible): a few bubbles where the pearl leaves its domain.
            if (ps.Home) detachShown[p] = false;
            else if (!detachShown[p] && s.HasVisibleDetach(p))
            {
                detachShown[p] = true;
                BurstBubbles(at, 3, 0.8f, p);
            }
            if (dt <= 0f) return;
            bubbleDebt[p] = Mathf.Min(bubbleDebt[p] + (ps.Home ? BubbleRateHome : BubbleRateOut) * dt, 3f);
            var dir = new Vector2(Mathf.Cos((float)ps.Heading), Mathf.Sin((float)ps.Heading));
            float head = (float)Tuning.HeadRadius;
            while (bubbleDebt[p] >= 1f)
            {
                bubbleDebt[p] -= 1f;
                Vector2 from = at - dir * head * (0.5f + 0.5f * Next01()) + Jitter(head * 0.5f);
                Vector2 v = -dir * (0.25f + 0.35f * Next01()) + new Vector2(0f, 0.2f + 0.25f * Next01()) + Jitter(0.2f);
                float lifetime = BubbleLifeMin + (BubbleLifeMax - BubbleLifeMin) * Next01();
                int i = Spawn(Kind.Bubble, from, v, lifetime, 0.05f + 0.06f * Next01(), p);
                if (i >= 0) pops[i] = Next01() < BubblePopShare;
            }
        }

        // The cut: behind the gust, a bubble shows on each droplet the front has just left, then pops.
        private void TickChain(GameSession s, PlayerState ps, int p)
        {
            bool live = ps.Alive && !ps.Home && ps.Spark != null && ps.Trail != null && ps.Trail.Count >= 2;
            if (!live)
            {
                chainLive[p] = false;
                chainCut[p] = double.NaN;
                chainCount[p] = 0;
                return;
            }
            IReadOnlyList<Vec2d> points = ps.Trail.Points;
            IReadOnlyList<double> arc = ps.Trail.Arc;
            double sCut = ps.Spark.SCut;
            if (!chainLive[p] || double.IsNaN(chainCut[p]) || Math.Abs(chainCut[p] - sCut) > 1e-9)
            {
                chainCut[p] = sCut;
                chainCount[p] = 0;
            }
            chainLive[p] = true;
            double sr = s.RenderSparkS(p);
            if (double.IsNaN(sr)) sr = ps.Spark.S;

            int seg = -1;
            while (chainCount[p] < RetractionView.MaxDroplets)
            {
                int k = chainCount[p];
                double sk = RetractionView.DropletS(sCut, k);
                double behind = sr - DropletLag - sk;
                if (behind < 0.0) break;
                chainCount[p]++;
                float passedAgo = (float)(behind / FrontWorldSpeed);
                float delay = ChainPopDelayMin + (ChainPopDelayMax - ChainPopDelayMin) * RetractionView.Hash01(k * 13 + p * 71 + 5);
                if (passedAgo >= delay) continue;   // a chase picked up late: that bubble has popped already
                Vector2 at = TrailCurve.Evaluate(points, arc, sk, ref seg);
                int i = Spawn(Kind.Bubble, at, Vector2.zero, delay, RetractionView.DropletRadius(p, k) * 1.2f, p);
                if (i < 0) continue;
                age[i] = passedAgo;
                pops[i] = true;
            }
        }

        private void SampleDomains(Simulation sim, int players)
        {
            OwnerGrid grid = sim.Grid;
            if (grid == null) return;
            byte[] cells = grid.Cells;
            int sizeCells = grid.Size;
            if (cells == null || sizeCells <= 0) return;
            for (int p = 0; p < players; p++) domainCount[p] = 0;
            int[] seen = seenScratch;
            Array.Clear(seen, 0, seen.Length);
            const int stride = 6;
            int offset = (int)(Next01() * stride);
            float cell = (float)Tuning.CellSize;
            float min = -sizeCells * cell * 0.5f;
            for (int j = offset; j < sizeCells; j += stride)
            {
                for (int i = (j * 7 + offset) % stride; i < sizeCells; i += stride)
                {
                    int o = cells[j * sizeCells + i] - 1;
                    if (o < 0 || o >= players || !sim.Players[o].Alive) continue;
                    seen[o]++;
                    var w = new Vector2(min + (i + 0.5f) * cell, min + (j + 0.5f) * cell);
                    if (domainCount[o] < DomainSamples) domain[o][domainCount[o]++] = w;
                    else
                    {
                        int r = (int)(Next01() * seen[o]);
                        if (r < DomainSamples) domain[o][r] = w;
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // Particles.

        private void BurstBubbles(Vector2 at, int n, float speed, int player)
        {
            for (int k = 0; k < n; k++)
            {
                float a = (k + Next01()) / n * Mathf.PI * 2f;
                float sp = speed * (0.4f + 0.7f * Next01());
                Vector2 v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp + new Vector2(0f, 0.3f);
                int i = Spawn(Kind.Bubble, at + Jitter(0.08f), v, 0.45f + 0.5f * Next01(), 0.045f + 0.05f * Next01(), player);
                if (i >= 0) pops[i] = true;
            }
        }

        /// <summary>A pop whose ring starts at about bubbleHalf world units (the half size of the bubble that pops).</summary>
        private void SpawnPop(Vector2 at, float bubbleHalf, int player)
        {
            Spawn(Kind.Pop, at, Vector2.zero, PopSeconds, bubbleHalf * PopScale, player);
        }

        private void SpawnPuff(Vector2 at, int player, float lifetime, float startSize, float density)
        {
            int i = Spawn(Kind.Puff, at, new Vector2(0.1f * (Next01() - 0.5f), 0.22f + 0.2f * Next01()), lifetime, startSize, player);
            if (i >= 0) color[i].a = density;
        }

        /// <summary>Adds a particle; returns its slot, or -1 when the cap is reached (contract 25.5).</summary>
        private int Spawn(Kind k, Vector2 at, Vector2 v, float lifetime, float startSize, int player)
        {
            if (count >= MaxParticles || !(lifetime > 0f)) return -1;
            if (float.IsNaN(at.x) || float.IsNaN(at.y)) return -1;
            int i = count++;
            pos[i] = at;
            vel[i] = v;
            age[i] = 0f;
            life[i] = lifetime;
            size[i] = startSize;
            seed[i] = Next01();
            kind[i] = k;
            pops[i] = false;
            // The pale, lit tint of the player's mist (the film of a bubble takes its rainbow in the shader).
            Color c = player >= 0 && player < Tuning.PlayerCount ? Palette.LinearColorOf(player) : new Color(0.6f, 0.75f, 1f);
            c = Color.Lerp(c, Color.white, 0.5f);
            c.a = 1f;
            color[i] = c;
            return i;
        }

        private void StepParticles(float dt)
        {
            if (dt <= 0f) return;
            int w = 0;
            for (int i = 0; i < count; i++)
            {
                float a = age[i] + dt;
                Kind k = kind[i];
                Vector2 v = vel[i];
                float sz = size[i];
                float lifetime = life[i];
                bool pop = pops[i];
                if (a >= lifetime)
                {
                    if (k != Kind.Bubble || !pop) continue;
                    // The bubble pops where it is.
                    k = Kind.Pop;
                    a = 0f;
                    lifetime = PopSeconds;
                    sz *= PopScale;
                    v = Vector2.zero;
                    pop = false;
                }
                switch (k)
                {
                    case Kind.Puff:
                        v *= 1f - Mathf.Min(1f, 0.8f * dt);
                        sz += 0.28f * dt;
                        break;
                    case Kind.Bubble:
                        v *= 1f - Mathf.Min(1f, 1.6f * dt);
                        v.y += 0.22f * dt;
                        v.x += 0.35f * dt * Mathf.Sin(a * 4f + seed[i] * 20f);
                        break;
                }
                kind[w] = k;
                life[w] = lifetime;
                size[w] = sz;
                seed[w] = seed[i];
                color[w] = color[i];
                pops[w] = pop;
                age[w] = a;
                vel[w] = v;
                pos[w] = pos[i] + v * dt;
                w++;
            }
            count = w;
        }

        // ------------------------------------------------------------------------------------------------------------
        // Drawing.

        private void EnsureBatch()
        {
            if (particleBatch != null) return;
            Shader overlay = Theme.ResolveOverlay();
            particleBatch = new QuadBatch("AirParticles", transform, overlay, QuadBatch.QueueSplash, ParticleSortingOrder, QuadBatchKind.Overlay);
        }

        private void Draw()
        {
            particleBatch.Begin();
            // Puffs first (under), then bubbles, then pops.
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Puff) continue;
                float t = age[i] / life[i];
                float alpha = color[i].a * Mathf.Clamp01(t / 0.15f) * (1f - t) * (1f - t);
                if (alpha < 0.005f) continue;
                var c = new Color(color[i].r, color[i].g, color[i].b, 1f);
                particleBatch.AddOverlay(pos[i], new Vector2(size[i], size[i]), seed[i] * 6.2832f, (OverlayShape)ShapePuff,
                                         new Vector3(seed[i], 1f, 0f), c, alpha, 1f);
            }
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Bubble) continue;
                float t = age[i] / life[i];
                float grow = Mathf.Clamp01(age[i] / 0.08f);
                // A bubble that pops stays whole until it does; the others fade over the last third of their life.
                float alpha = pops[i] ? 1f : (t < 0.67f ? 1f : (1f - t) / 0.33f);
                float sz = size[i] * (0.55f + 0.45f * grow);
                particleBatch.AddOverlay(pos[i], new Vector2(sz, sz), 0f, (OverlayShape)ShapeBubble,
                                         new Vector3(seed[i], 1f, 0f), color[i], alpha * grow, 1f);
            }
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Pop) continue;
                float t = Mathf.Clamp01(age[i] / life[i]);
                particleBatch.AddOverlay(pos[i], new Vector2(size[i], size[i]), 0f, (OverlayShape)ShapePop,
                                         new Vector3(t, seed[i], 0f), color[i], 1f, 1f);
            }
            particleBatch.End();
        }

        private void HideAll()
        {
            if (hidden) return;
            hidden = true;
            particleBatch?.Hide();
        }

        // ------------------------------------------------------------------------------------------------------------
        // Helpers.

        private static Vector2 ToVector(Vec2d v)
        {
            return new Vector2((float)v.X, (float)v.Y);
        }

        private float Next01()
        {
            // xorshift32: deterministic per component, no allocation.
            rng ^= rng << 13;
            rng ^= rng >> 17;
            rng ^= rng << 5;
            return (rng & 0xFFFFFF) / 16777216f;
        }

        private Vector2 Jitter(float r)
        {
            return new Vector2((Next01() - 0.5f) * 2f * r, (Next01() - 0.5f) * 2f * r);
        }
    }
}
