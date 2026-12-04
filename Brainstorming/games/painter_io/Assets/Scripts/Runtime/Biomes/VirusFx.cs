// Contract 25 (five biomes, docs/NEW_BIOMES_AIR_VIRUS.md 6.2 and task F1) and 25.5: the extra effects of the Virus
// biome, hosted by BiomeFx, on top of what the composite (VirusComposite), the beads (VirusBead) and the shared
// overlays (VirusOverlay) already draw:
// - spores shed by every spiked cell (pearl), more while it is out of its domain; they float in the medium and fade;
// - the cut: an antibody pulse runs along the filament (the retraction front, drawn by RetractionView with VirusOverlay
//   shape 3) and the cells behind it burst: where each cell of the chain appears behind the pulse
//   (RetractionView.DropletS), a membrane ring pops (VirusOverlay shape 11) and a spore flies off;
// - cut, exit and capturing return: a small burst of spores at the point (a pop ring on a cut);
// - elimination: the spiked cell bursts (a large pop and spores) and the tissue dries and flakes: the composite dries
//   the domain while _PIO_PlayerFade drops; VirusFx lets flakes of dried tissue (shape 12) fall from the cells the
//   player owned. The flakes only fall from a domain drawn as Virus tissue (biome mix: a guest keeps its own look).
// Budget: at most MaxParticles (200) live particles (spores, pops, flakes), all drawn in one code-built QuadBatch with
// the biome's Overlay shader (BiomeTheme.ResolveOverlay, never Shader.Find), above the splash and under the pearls.
// Pure C# simulation, preallocated arrays, no per-frame managed allocation once warmed up. If VirusOverlay is missing
// (liquid fallback), the effects are off: the liquid overlay does not know the Virus shape ids.
using System;
using System.Collections.Generic;
using PainterIO.Core;
using UnityEngine;

namespace PainterIO.Runtime
{
    [DefaultExecutionOrder(160)]   // after ActorViews (150): this frame's retraction fronts are published
    public class VirusFx : BiomeFxBehaviour
    {
        public override BiomeId Biome => BiomeId.Virus;

        /// <summary>Contract 25.5: extra particles of a biome are capped at 200.</summary>
        public const int MaxParticles = 200;

        /// <summary>VirusOverlay shape ids used by VirusFx (UV1.x), in the range QuadBatch reserves for biome effects.</summary>
        public const int ShapeSpore = 10, ShapePop = 11, ShapeFlake = 12;

        /// <summary>Spores shed per second by a spiked cell out of / in its domain.</summary>
        public const float SporeRateOut = 6f, SporeRateHome = 2.5f;

        /// <summary>Lifetime range of a spore (seconds).</summary>
        public const float SporeLifeMin = 0.7f, SporeLifeMax = 1.3f;

        /// <summary>Duration of the pop of a chain cell, and its quad half size (world units).</summary>
        public const float PopSeconds = 0.35f, PopHalfSize = 0.26f;

        /// <summary>Chain cells that may pop in one frame (a chain met half way pops its newest cells only).</summary>
        public const int MaxPopsPerFrame = 3;

        /// <summary>Lifetime range of a flake of dried tissue (seconds).</summary>
        public const float FlakeLifeMin = 0.8f, FlakeLifeMax = 1.4f;

        /// <summary>Flakes waiting to fall after an elimination (all players together).</summary>
        public const int MaxPendingFlakes = 48;

        /// <summary>Sorting order: between the splash (20) and the pearls (30).</summary>
        public const int ParticleSortingOrder = 25;

        // RetractionView draws droplet k once the bulb's back is 0.1 u past it: about 0.7 u behind the front.
        private const float DropletLag = 0.7f;
        private const float DomainSampleSeconds = 0.5f;
        private const int DomainSamples = 40;

        public enum Kind : byte { Spore = 0, Pop = 1, Flake = 2 }

        private struct PendingFlake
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
        private readonly Color[] color = new Color[MaxParticles];
        private int count;

        private readonly double[] chainCut = new double[Tuning.PlayerCount];
        private readonly int[] chainPopped = new int[Tuning.PlayerCount];
        private readonly float[] sporeDebt = new float[Tuning.PlayerCount];
        private readonly Vector2[][] domain = new Vector2[Tuning.PlayerCount][];
        private readonly int[] domainCount = new int[Tuning.PlayerCount];
        private readonly Vector2[] lastPearl = new Vector2[Tuning.PlayerCount];
        private readonly bool[] hadPearl = new bool[Tuning.PlayerCount];
        private readonly bool[] detachShown = new bool[Tuning.PlayerCount];
        private readonly int[] seenScratch = new int[Tuning.PlayerCount];
        private readonly List<PendingFlake> pending = new List<PendingFlake>(MaxPendingFlakes);

        private QuadBatch particleBatch;
        private Simulation boundSim;
        private float clock, domainClock;
        private uint rng = 0x6C8E9CF5u;
        private bool customShapes, hidden = true, errorLogged;

        /// <summary>Live particles (spores, pops, flakes), never above MaxParticles.</summary>
        public int ParticleCount => count;

        /// <summary>The effects clock (follows the session: stops in pause, slows in slow motion).</summary>
        public float Clock => clock;

        protected override void OnAttached()
        {
            for (int i = 0; i < domain.Length; i++)
            {
                domain[i] = new Vector2[DomainSamples];
                chainCut[i] = double.NaN;
            }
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
                chainPopped[i] = 0;
                sporeDebt[i] = 0f;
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
                    // The filament is cut: a membrane pops at the point and spores scatter.
                    SpawnPop(ToVector(e.Point), valid ? p : 0, 0.55f, 0.4f);
                    Burst(ToVector(e.Point), 8, 1.6f, valid ? p : 0);
                    break;
                case SimEventType.Return:
                    if (valid && !e.Chased && e.Cells != null && e.Cells.Length > 0) Burst(ToVector(e.Point), 8, 1.2f, p);
                    break;
                case SimEventType.Eliminated:
                    if (valid) OnEliminated(s, p);
                    break;
            }
        }

        private void OnEliminated(GameSession s, int p)
        {
            Vector2 at = hadPearl[p] ? lastPearl[p] : s.RenderPos(p);
            // The spiked cell bursts.
            SpawnPop(at, p, 0.95f, 0.5f);
            Burst(at, 16, 2.4f, p);
            // The tissue dries and flakes: flakes fall from the cells it owned while the composite dries the domain.
            if (BiomeMixRenderer.DomainBiome(s, p) == BiomeId.Virus)
            {
                int n = domainCount[p];
                for (int k = 0; k < n && pending.Count < MaxPendingFlakes; k++)
                {
                    pending.Add(new PendingFlake { Pos = domain[p][k], At = clock + 0.12f + 0.5f * Next01(), Player = p });
                }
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
                Debug.LogError("[PainterIO] VirusFx failed: " + e);
            }
        }

        private void Tick()
        {
            GameSession s = Session;
            if (BiomeTheme.Current.Id != BiomeId.Virus || s == null || s.IsClosed || s.Sim == null)
            {
                HideAll();
                return;
            }
            if (s.Sim != boundSim) ResetAll();   // an attract restart replaced the Simulation
            EnsureBatch();
            if (!customShapes)
            {
                HideAll();
                return;
            }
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
                SpawnFlake(pending[k].Pos, pending[k].Player);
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
            // Exit pop (23.3 debounce: only once the detach is visible): a puff of spores where the cell leaves.
            if (ps.Home) detachShown[p] = false;
            else if (!detachShown[p] && s.HasVisibleDetach(p))
            {
                detachShown[p] = true;
                Burst(at, 5, 1.1f, p);
            }
            if (dt <= 0f) return;
            sporeDebt[p] += (ps.Home ? SporeRateHome : SporeRateOut) * dt;
            var dir = new Vector2(Mathf.Cos((float)ps.Heading), Mathf.Sin((float)ps.Heading));
            float head = (float)Tuning.HeadRadius;
            while (sporeDebt[p] >= 1f)
            {
                sporeDebt[p] -= 1f;
                Vector2 from = at - dir * head * (0.5f + 0.5f * Next01()) + Jitter(head * 0.6f);
                Vector2 v = -dir * (0.25f + 0.45f * Next01()) + Jitter(0.35f);
                Spawn(Kind.Spore, from, v, SporeLifeMin + (SporeLifeMax - SporeLifeMin) * Next01(), 0.04f + 0.035f * Next01(), p);
            }
        }

        // The cells behind the antibody pulse burst: a pop where each cell of the chain appears.
        private void TickChain(GameSession s, PlayerState ps, int p)
        {
            bool live = ps.Alive && !ps.Home && ps.Spark != null && ps.Trail != null && ps.Trail.Count >= 2;
            if (!live)
            {
                chainCut[p] = double.NaN;
                chainPopped[p] = 0;
                return;
            }
            double sCut = ps.Spark.SCut;
            if (double.IsNaN(chainCut[p]) || Math.Abs(chainCut[p] - sCut) > 1e-9)
            {
                chainCut[p] = sCut;
                chainPopped[p] = 0;
            }
            double sr = s.RenderSparkS(p);
            if (double.IsNaN(sr)) sr = ps.Spark.S;
            IReadOnlyList<Vec2d> points = ps.Trail.Points;
            IReadOnlyList<double> arc = ps.Trail.Arc;
            // Cells the pulse has left behind since the last frame.
            int reached = chainPopped[p];
            while (reached < RetractionView.MaxDroplets && sr - DropletLag - RetractionView.DropletS(sCut, reached) >= 0.0) reached++;
            int seg = -1;
            for (int k = Mathf.Max(chainPopped[p], reached - MaxPopsPerFrame); k < reached; k++)
            {
                Vector2 at = TrailCurve.Evaluate(points, arc, RetractionView.DropletS(sCut, k), ref seg);
                SpawnPop(at, p, PopHalfSize, PopSeconds);
                Spawn(Kind.Spore, at, Jitter(0.9f), 0.4f + 0.3f * Next01(), 0.035f + 0.02f * Next01(), p);
            }
            chainPopped[p] = reached;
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

        private void Burst(Vector2 at, int n, float speed, int player)
        {
            for (int i = 0; i < n; i++)
            {
                float a = (i + Next01()) / n * Mathf.PI * 2f;
                float sp = speed * (0.4f + 0.7f * Next01());
                var v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp;
                Spawn(Kind.Spore, at + Jitter(0.06f), v, 0.45f + 0.45f * Next01(), 0.04f + 0.04f * Next01(), player);
            }
        }

        private void SpawnPop(Vector2 at, int player, float halfSize, float seconds)
        {
            Spawn(Kind.Pop, at, Vector2.zero, seconds, halfSize, player);
        }

        private void SpawnFlake(Vector2 at, int player)
        {
            var v = new Vector2(0.5f * (Next01() - 0.5f), -0.15f - 0.35f * Next01());
            Spawn(Kind.Flake, at + Jitter(0.2f), v, FlakeLifeMin + (FlakeLifeMax - FlakeLifeMin) * Next01(), 0.13f + 0.1f * Next01(), player);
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
            Color c = player >= 0 && player < Tuning.PlayerCount ? Palette.LinearColorOf(player) : new Color(0.8f, 0.3f, 0.7f);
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
                if (a >= life[i]) continue;
                Vector2 v = vel[i];
                switch (kind[i])
                {
                    case Kind.Flake:
                        // A dry flake falls slowly and sways.
                        v *= 1f - Mathf.Min(1f, 0.9f * dt);
                        v.y -= 0.55f * dt;
                        v.x += 0.9f * dt * Mathf.Sin(a * 5f + seed[i] * 20f);
                        break;
                    case Kind.Pop:
                        break;
                    default:
                        // A spore slows down quickly, then floats in the medium.
                        v *= 1f - Mathf.Min(1f, 2.2f * dt);
                        v.x += 0.35f * dt * Mathf.Sin(a * 6f + seed[i] * 20f);
                        v.y += 0.35f * dt * Mathf.Cos(a * 5f + seed[i] * 31f);
                        break;
                }
                if (w != i)
                {
                    life[w] = life[i];
                    size[w] = size[i];
                    seed[w] = seed[i];
                    kind[w] = kind[i];
                    color[w] = color[i];
                }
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
            customShapes = overlay != null && overlay.name.EndsWith("VirusOverlay", StringComparison.Ordinal);
            if (!customShapes) Debug.Log("[PainterIO] VirusFx: VirusOverlay missing, the virus effects are off");
            particleBatch = new QuadBatch("VirusParticles", transform, overlay, QuadBatch.QueueSplash, ParticleSortingOrder, QuadBatchKind.Overlay);
        }

        private void Draw()
        {
            particleBatch.Begin();
            // Flakes first (under), then pops, then spores.
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Flake) continue;
                float t = age[i] / life[i];
                float alpha = Mathf.Clamp01(t / 0.12f) * (t < 0.6f ? 1f : (1f - t) / 0.4f);
                if (alpha < 0.01f) continue;
                float sz = size[i] * (1f - 0.35f * t);
                float angle = seed[i] * 6.2832f + (seed[i] - 0.5f) * 5f * age[i];
                particleBatch.AddOverlay(pos[i], new Vector2(sz, sz * 0.8f), angle, (OverlayShape)ShapeFlake,
                                         new Vector3(seed[i], 0f, 0f), color[i], alpha, 1f);
            }
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Pop) continue;
                float t = age[i] / life[i];
                particleBatch.AddOverlay(pos[i], new Vector2(size[i], size[i]), seed[i] * 6.2832f, (OverlayShape)ShapePop,
                                         new Vector3(t, 0f, seed[i]), color[i], 1f, 1f);
            }
            for (int i = 0; i < count; i++)
            {
                if (kind[i] != Kind.Spore) continue;
                float t = age[i] / life[i];
                float alpha = Mathf.Clamp01(t / 0.08f) * (t < 0.55f ? 1f : (1f - t) / 0.45f);
                if (alpha < 0.01f) continue;
                float sz = size[i] * (1f - 0.3f * t);
                particleBatch.AddOverlay(pos[i], new Vector2(sz, sz), 0f, (OverlayShape)ShapeSpore,
                                         new Vector3(1f - t, 0f, seed[i]), color[i], alpha, 1f);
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
