// Owned by BI (wave B-2), by the audio package since wave C: B5's liquid clips moved behind ISfxClipSet (contract 25.2).
// The synthesis itself stays in SfxSynth (deterministic, pure C#); this set only builds and holds the AudioClips of the
// biome slots. Wave C: ISplitSfxClipSet, so Sfx can synthesize the set on a worker thread and make the clips later.
// Wave D-2 (traits-infra): the optional Grow slot (SfxSynth GrowCreep), built after the eight base slots.
// Audio rework (phase 2): IVariantSfxClipSet, the extra versions of the liquid one-shots (SfxSynth.Generate(id, version));
// the liquid set has no ambience, hence no accent.
using System;
using System.Diagnostics;
using UnityEngine;

namespace PainterIO.Runtime
{
    public class LiquidSfx : IVariantSfxClipSet
    {
        public virtual BiomeId Biome => BiomeId.Liquid;

        public AudioClip Exit { get; protected set; }
        public AudioClip Return { get; protected set; }
        public AudioClip Fill { get; protected set; }
        public AudioClip Cut { get; protected set; }
        public AudioClip TensionLoop { get; protected set; }
        public AudioClip Caught { get; protected set; }
        public AudioClip LoopLost { get; protected set; }
        public AudioClip Ambient { get; protected set; }
        public AudioClip Grow { get; protected set; }

        /// <summary>The liquid set has no ambience accents.</summary>
        public virtual float AccentMinSeconds => 0f;

        public virtual float AccentMaxSeconds => 0f;

        /// <summary>
        /// Builds every slot now: BuildSlot of each slot of Synthesize(sampleRate). A clip that fails stays null and is
        /// logged; the others still play.
        /// </summary>
        public virtual void Build(int sampleRate)
        {
            SfxClipSamples samples = Synthesize(sampleRate);
            for (int k = 0; k < SfxClipSamples.AllSlotCount; k++) BuildSlot(samples, (SfxSlot)k);
        }

        /// <summary>
        /// The liquid samples (always at SfxSynth.SampleRate: the DSP is written for 44.1 kHz). Pure C#, thread-safe; the
        /// liquid set has no ambience.
        /// </summary>
        public virtual SfxClipSamples Synthesize(int sampleRate)
        {
            var samples = new SfxClipSamples(BiomeId.Liquid, SfxSynth.SampleRate);
            Stopwatch watch = Stopwatch.StartNew();
            for (int k = 0; k < SfxClipSamples.AllSlotCount; k++)
            {
                var slot = (SfxSlot)k;
                SfxId? id = LiquidId(slot);
                if (!id.HasValue) continue;
                try
                {
                    samples.Set(slot, SfxSynth.Generate(id.Value));
                }
                catch (Exception e)
                {
                    samples.SetError(slot, e.ToString());
                }
            }
            samples.SynthMilliseconds = watch.ElapsedMilliseconds;
            return samples;
        }

        /// <summary>Main thread: the AudioClip of one liquid slot ("pio_&lt;SfxId&gt;", like SfxSynth.CreateClip).</summary>
        public virtual void BuildSlot(SfxClipSamples samples, SfxSlot slot)
        {
            if (samples == null) return;
            SfxId? id = LiquidId(slot);
            Assign(slot, id.HasValue ? samples.MakeClip(slot, "pio_" + id.Value) : null);
        }

        /// <summary>Versions of a liquid slot (SfxSynth.VariantCount of its clip; 1 for the ambience it does not have).</summary>
        public virtual int VersionCount(SfxSlot slot)
        {
            SfxId? id = LiquidId(slot);
            return id.HasValue ? SfxSynth.VariantCount(id.Value) : 1;
        }

        /// <summary>The extra versions of the liquid slots (keyed by SfxSlot; pure C#, thread-safe).</summary>
        public virtual SfxVariantSamples SynthesizeVariants(int sampleRate)
        {
            var s = new SfxVariantSamples(SfxSynth.SampleRate);
            Stopwatch watch = Stopwatch.StartNew();
            s.Fill(SfxClipSamples.AllSlotCount, k => VersionCount((SfxSlot)k),
                   (k, v) => SfxSynth.Generate(LiquidId((SfxSlot)k).Value, v), k => "liquid " + (SfxSlot)k);
            s.SynthMilliseconds = watch.ElapsedMilliseconds;
            return s;
        }

        /// <summary>The SfxSynth clip of a liquid slot (null for the ambience: the liquid set has none).</summary>
        public static SfxId? LiquidId(SfxSlot slot)
        {
            switch (slot)
            {
                case SfxSlot.Exit: return SfxId.ExitPlop;
                case SfxSlot.Return: return SfxId.ReturnGloop;
                case SfxSlot.Fill: return SfxId.FillSwell;
                case SfxSlot.Cut: return SfxId.CutSnap;
                case SfxSlot.TensionLoop: return SfxId.SparkLoop;
                case SfxSlot.Caught: return SfxId.CaughtSplat;
                case SfxSlot.LoopLost: return SfxId.LoopLost;
                case SfxSlot.Grow: return SfxId.GrowCreep;
                default: return null;
            }
        }

        /// <summary>Stores the clip of a slot.</summary>
        protected void Assign(SfxSlot slot, AudioClip clip)
        {
            switch (slot)
            {
                case SfxSlot.Exit: Exit = clip; break;
                case SfxSlot.Return: Return = clip; break;
                case SfxSlot.Fill: Fill = clip; break;
                case SfxSlot.Cut: Cut = clip; break;
                case SfxSlot.TensionLoop: TensionLoop = clip; break;
                case SfxSlot.Caught: Caught = clip; break;
                case SfxSlot.LoopLost: LoopLost = clip; break;
                case SfxSlot.Grow: Grow = clip; break;
                default: Ambient = clip; break;
            }
        }
    }
}
