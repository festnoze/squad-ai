// Audio rework (phase 2): the extra versions of the sounds and the ambience accents. The reference clips (version 0)
// stay in the clip sets' slots and in Sfx's shared clips, built exactly as before; the other versions and the accents are
// synthesized on worker threads after startup (SfxVariantSamples, pure data), then made into AudioClips on the main thread
// one per frame (SfxVariantLoader), into an SfxVersionClips per biome and one for the shared clips. Until a version exists
// Sfx plays the reference clip, so a slow device only hears less variety for a few seconds.
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PainterIO.Runtime
{
    /// <summary>
    /// The samples of the extra versions of a clip set (keyed by SfxSlot) or of the shared clips (keyed by SfxId), and of
    /// the ambience accents. Pure data with no UnityEngine object (a worker thread fills it).
    /// </summary>
    public sealed class SfxVariantSamples
    {
        /// <summary>Keys are SfxSlot or SfxId values, all below this.</summary>
        public const int MaxKeys = 32;

        private readonly float[][][] versions = new float[MaxKeys][][];
        private readonly List<float[]> accents = new List<float[]>();

        public SfxVariantSamples(int sampleRate)
        {
            SampleRate = sampleRate;
        }

        /// <summary>Sample rate of every buffer (mono).</summary>
        public int SampleRate { get; }

        /// <summary>Wall-clock milliseconds the synthesis took (log only).</summary>
        public long SynthMilliseconds { get; set; }

        /// <summary>Errors met while synthesizing (logged by the loader), null when none.</summary>
        public string Errors { get; private set; }

        /// <summary>
        /// The extra versions of a key: element k is version k + 1 (version 0 is the reference clip, not stored here). A null
        /// element is a version that failed.
        /// </summary>
        public void SetVersions(int key, float[][] extra)
        {
            if (key < 0 || key >= MaxKeys) throw new ArgumentOutOfRangeException(nameof(key));
            versions[key] = extra;
        }

        /// <summary>The extra versions of a key (null when it has none).</summary>
        public float[][] VersionsOf(int key)
        {
            return key >= 0 && key < MaxKeys ? versions[key] : null;
        }

        public void AddAccent(float[] samples)
        {
            accents.Add(samples);
        }

        public int AccentCount => accents.Count;

        public float[] Accent(int k)
        {
            return k >= 0 && k < accents.Count ? accents[k] : null;
        }

        public void AddError(string error)
        {
            Errors = Errors == null ? error : Errors + "; " + error;
        }

        /// <summary>
        /// Synthesizes the extra versions of every key with more than one version: versionCount(key) gives the number of
        /// versions (reference included), generate(key, version) the samples. A version that throws is stored as null and
        /// logged in Errors. Pure: safe on a worker thread when generate is.
        /// </summary>
        public void Fill(int keyCount, Func<int, int> versionCount, Func<int, int, float[]> generate, Func<int, string> nameOf)
        {
            for (int key = 0; key < keyCount && key < MaxKeys; key++)
            {
                int count = versionCount(key);
                if (count <= 1) continue;
                var extra = new float[count - 1][];
                for (int v = 1; v < count; v++)
                {
                    try
                    {
                        extra[v - 1] = generate(key, v);
                    }
                    catch (Exception e)
                    {
                        AddError(nameOf(key) + " v" + v + ": " + e.Message);
                    }
                }
                versions[key] = extra;
            }
        }
    }

    /// <summary>Audio rework: the small per-play variations of Sfx (pure functions).</summary>
    public static class SfxVariety
    {
        /// <summary>Captured cells under which a capture plays the small fill tier (1).</summary>
        public const int SmallFillCells = 150;

        /// <summary>Captured cells from which a capture plays the large fill tier (2); between them the medium tier (0).</summary>
        public const int LargeFillCells = 900;

        /// <summary>The Fill version of a capture of cells cells: 1 small, 0 medium, 2 large.</summary>
        public static int FillTier(int cells)
        {
            if (cells < SmallFillCells) return 1;
            return cells < LargeFillCells ? 0 : 2;
        }

        /// <summary>
        /// Random pitch spread of a voice (+- this fraction), on top of the cue's pitch. 0 for the musical cues (countdown,
        /// jingles, chime, shield) and the fill, whose pitch already follows the captured area.
        /// </summary>
        public static float PitchSpread(SfxId id)
        {
            switch (id)
            {
                case SfxId.ExitPlop:
                case SfxId.ReturnGloop:
                case SfxId.CutSnap:
                case SfxId.CaughtSplat:
                case SfxId.LoopLost:
                case SfxId.LassoZip:
                case SfxId.UiClick:
                    return 0.03f;
                case SfxId.GrowCreep:
                case SfxId.BombBoom:
                    return 0.04f;
                case SfxId.ToastTick:
                case SfxId.SpeedUp:
                    return 0.02f;
                default:
                    return 0f;
            }
        }

        /// <summary>Random level spread of a voice (+- this many dB), on top of the cue's gain. 0 for the musical cues.</summary>
        public static float LevelSpreadDb(SfxId id)
        {
            switch (id)
            {
                case SfxId.CountdownTick:
                case SfxId.WinJingle:
                case SfxId.LoseJingle:
                case SfxId.Defeat:
                case SfxId.RingChime:
                case SfxId.ShieldShimmer:
                case SfxId.KillInherit:
                case SfxId.SparkLoop:
                    return 0f;
                case SfxId.ExitPlop:
                case SfxId.ReturnGloop:
                case SfxId.CutSnap:
                case SfxId.GrowCreep:
                    return 1.5f;
                default:
                    return 1f;
            }
        }
    }

    /// <summary>The AudioClips of the extra versions and accents of one clip set (or of the shared clips).</summary>
    public sealed class SfxVersionClips
    {
        private readonly AudioClip[][] versions = new AudioClip[SfxVariantSamples.MaxKeys][];
        private readonly List<AudioClip> accents = new List<AudioClip>();

        /// <summary>Number of versions of a key known so far, the reference included (1 when there is no extra version).</summary>
        public int VersionCount(int key)
        {
            AudioClip[] v = key >= 0 && key < versions.Length ? versions[key] : null;
            return v == null ? 1 : v.Length + 1;
        }

        /// <summary>Version index (1 or more) of a key, null when not made yet (the caller plays the reference clip).</summary>
        public AudioClip Version(int key, int index)
        {
            AudioClip[] v = key >= 0 && key < versions.Length ? versions[key] : null;
            if (v == null || index < 1 || index > v.Length) return null;
            return v[index - 1];
        }

        public int AccentCount => accents.Count;

        public AudioClip Accent(int k)
        {
            return k >= 0 && k < accents.Count ? accents[k] : null;
        }

        internal void SetVersion(int key, int extraCount, int index, AudioClip clip)
        {
            if (key < 0 || key >= versions.Length || index < 1 || index > extraCount) return;
            if (versions[key] == null || versions[key].Length != extraCount) versions[key] = new AudioClip[extraCount];
            versions[key][index - 1] = clip;
        }

        internal void AddAccent(AudioClip clip)
        {
            if (clip != null) accents.Add(clip);
        }

        /// <summary>Every clip made (the owner destroys them).</summary>
        public List<AudioClip> All()
        {
            var all = new List<AudioClip>();
            foreach (AudioClip[] v in versions)
            {
                if (v == null) continue;
                foreach (AudioClip c in v)
                {
                    if (c != null) all.Add(c);
                }
            }
            foreach (AudioClip c in accents)
            {
                if (c != null) all.Add(c);
            }
            return all;
        }
    }

    /// <summary>
    /// Runs SfxVariantSamples syntheses on worker threads and makes their AudioClips on the main thread, at most one clip
    /// per Step. A synthesis that fails or cannot start is logged and skipped (the reference clips still play).
    /// </summary>
    public sealed class SfxVariantLoader
    {
        private sealed class Job
        {
            public string Prefix;
            public Task<SfxVariantSamples> Task;
            public SfxVariantSamples Samples;
            public SfxVersionClips Target;
            public int Key;
            public int Version = 1;
            public int Accent;
            public bool VersionsDone;
        }

        private readonly List<Job> jobs = new List<Job>();

        /// <summary>True while a synthesis runs or clips remain to be made.</summary>
        public bool AnyPending => jobs.Count > 0;

        /// <summary>Clips made so far (log and tests).</summary>
        public int ClipsMade { get; private set; }

        /// <summary>Starts synthesize on a worker thread; its clips go to target, named prefix + key + version.</summary>
        public bool Start(string prefix, Func<SfxVariantSamples> synthesize, SfxVersionClips target)
        {
            if (synthesize == null || target == null) return false;
            try
            {
                Func<SfxVariantSamples> work = synthesize;
                jobs.Add(new Job { Prefix = prefix, Task = Task.Run(work), Target = target });
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[PainterIO] Sfx: no worker thread for the " + prefix + " sound versions (" + e.Message
                                 + "), only the reference clips play");
                return false;
            }
        }

        /// <summary>Main thread, once per frame: makes at most one clip of the first job whose samples are ready.</summary>
        public void Step()
        {
            for (int j = 0; j < jobs.Count; j++)
            {
                Job job = jobs[j];
                if (job.Samples == null)
                {
                    if (!job.Task.IsCompleted) continue;
                    if (job.Task.Status != TaskStatus.RanToCompletion || job.Task.Result == null)
                    {
                        Exception e = job.Task.Exception != null ? job.Task.Exception.GetBaseException() : null;
                        Debug.LogError("[PainterIO] Sfx: synthesis of the " + job.Prefix + " sound versions failed: "
                                       + (e != null ? e.ToString() : job.Task.Status.ToString()));
                        jobs.RemoveAt(j);
                        return;
                    }
                    job.Samples = job.Task.Result;
                    if (job.Samples.Errors != null) Debug.LogError("[PainterIO] Sfx " + job.Prefix + " versions: " + job.Samples.Errors);
                }
                if (MakeNext(job)) jobs.RemoveAt(j);
                return;
            }
        }

        /// <summary>Forgets every job (the clips already made stay in their SfxVersionClips, whose owner destroys them).</summary>
        public void Abandon()
        {
            jobs.Clear();
        }

        // Makes the next clip of a job; true when the job has nothing left.
        private bool MakeNext(Job job)
        {
            SfxVariantSamples s = job.Samples;
            while (!job.VersionsDone)
            {
                if (job.Key >= SfxVariantSamples.MaxKeys)
                {
                    job.VersionsDone = true;
                    break;
                }
                float[][] extra = s.VersionsOf(job.Key);
                if (extra == null || job.Version > extra.Length)
                {
                    job.Key++;
                    job.Version = 1;
                    continue;
                }
                int index = job.Version++;
                float[] data = extra[index - 1];
                if (data == null || data.Length == 0) continue;
                job.Target.SetVersion(job.Key, extra.Length, index, Make(job.Prefix + "_" + job.Key + "_v" + index, data, s.SampleRate));
                return false;
            }
            while (job.Accent < s.AccentCount)
            {
                float[] data = s.Accent(job.Accent);
                int k = job.Accent++;
                if (data == null || data.Length == 0) continue;
                job.Target.AddAccent(Make(job.Prefix + "_accent" + k, data, s.SampleRate));
                return job.Accent >= s.AccentCount;
            }
            return true;
        }

        private AudioClip Make(string name, float[] data, int rate)
        {
            try
            {
                AudioClip clip = SfxClipSamples.CreateClip(name, data, rate);
                ClipsMade++;
                return clip;
            }
            catch (Exception e)
            {
                Debug.LogError("[PainterIO] Sfx clip " + name + " failed: " + e.Message);
                return null;
            }
        }
    }
}
