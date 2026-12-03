// Rule v2.5 (docs/skills/SKILLS_CONTRACT.md 9.5): the explosion of a field bomb, on SimEventType.BombExploded. Concentric
// circles grow from the bomb (e.Point) to the blast radius (e.Value) over BlastSeconds: a bright leading ring that grows
// linearly and reaches exactly the radius at BlastSeconds (DomainField paints the captured cells as it passes over them,
// on the same linear schedule), a soft glow just inside it, three thinner trailing rings behind it, and a short white-hot
// flash at the centre in the first FlashSeconds. Everything is in the picker's palette color mixed with white, and fades out
// over TailSeconds once the leading ring has reached the radius. Overlay shapes only (Flash, Halo, Glint), fixed-size
// arrays (no allocation per frame), driven by ActorViews like CutFlash.
using UnityEngine;

namespace PainterIO.Runtime
{
    public sealed class BombBlast
    {
        /// <summary>Seconds the leading ring takes to grow from the bomb to the blast radius (DomainField's bomb wave too).</summary>
        public const float BlastSeconds = 0.5f;

        /// <summary>Seconds the rings take to fade out at the radius once the growth is over.</summary>
        public const float TailSeconds = 0.25f;

        /// <summary>Seconds the white-hot flash at the centre lasts.</summary>
        public const float FlashSeconds = 0.1f;

        /// <summary>Total life of one blast.</summary>
        public const float Duration = BlastSeconds + TailSeconds;

        public const int MaxBlasts = 4;

        /// <summary>Trailing rings behind the leading one, and the delay of each behind the previous one (seconds).</summary>
        public const int TrailingRings = 3;
        public const float TrailingLag = 0.07f;

        /// <summary>Share of white mixed into the picker's color.</summary>
        public const float WhiteMix = 0.45f;

        private readonly Vector2[] centers = new Vector2[MaxBlasts];
        private readonly float[] radii = new float[MaxBlasts];
        private readonly float[] starts = new float[MaxBlasts];
        private readonly Color[] colors = new Color[MaxBlasts];
        private int count;

        /// <summary>Blasts alive in the last frame.</summary>
        public int ActiveCount => count;

        public void Reset()
        {
            count = 0;
        }

        /// <summary>
        /// Starts a blast of the given picker at center with the given radius (world units) when its disc touches the view.
        /// </summary>
        public void Spawn(ActorContext ctx, Vector2 center, float radius, int picker)
        {
            if (!(radius > 0.01f) || float.IsNaN(center.x) || float.IsNaN(center.y)) return;
            if (ctx.HasCamera && !ctx.IsOnScreen(center, radius + 0.6f)) return;
            if (count >= MaxBlasts)
            {
                // Drop the oldest.
                for (int k = 1; k < count; k++)
                {
                    centers[k - 1] = centers[k];
                    radii[k - 1] = radii[k];
                    starts[k - 1] = starts[k];
                    colors[k - 1] = colors[k];
                }
                count--;
            }
            Color c = picker >= 0 ? ctx.LinearColor(picker) : Color.white;
            centers[count] = center;
            radii[count] = radius;
            starts[count] = ctx.Time;
            colors[count] = Color.Lerp(c, Color.white, WhiteMix);
            count++;
        }

        /// <summary>Radius of the leading ring t seconds after the blast: linear from 0 to radius over BlastSeconds, then held.</summary>
        public static float LeadingRadius(float t, float radius)
        {
            return radius * Mathf.Clamp01(t / BlastSeconds);
        }

        /// <summary>Fade of the whole blast: 1 during the growth, then a smooth fall to 0 over TailSeconds.</summary>
        public static float Fade(float t)
        {
            if (t < BlastSeconds) return 1f;
            float u = Mathf.Clamp01((t - BlastSeconds) / TailSeconds);
            return 1f - u * u * (3f - 2f * u);
        }

        public void Tick(ActorContext ctx)
        {
            float now = ctx.Time;
            int w = 0;
            for (int k = 0; k < count; k++)
            {
                float t = now - starts[k];
                if (t >= Duration) continue;
                centers[w] = centers[k];
                radii[w] = radii[k];
                starts[w] = starts[k];
                colors[w] = colors[k];
                w++;
                if (ctx.Overlays == null || t < 0f) continue;
                Draw(ctx, centers[k], radii[k], colors[k], t);
            }
            count = w;
        }

        private static void Draw(ActorContext ctx, Vector2 center, float radius, Color color, float t)
        {
            float fade = Fade(t);
            float half = radius + 0.7f;   // the quad reaches past the ring and its glow
            float r = LeadingRadius(t, radius);

            // A soft glow just inside the leading ring (the pressure front).
            if (r > 0.05f)
            {
                float glowWidth = Mathf.Min(0.55f, 0.25f + 0.3f * r / radius);
                ctx.Overlays.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Halo,
                                        new Vector3(Mathf.Max(0f, r - 0.5f * glowWidth) / half, glowWidth / half, 0f),
                                        color, 0.3f * fade, ctx.Lobes);
            }

            // Trailing rings: thinner and fainter, each TrailingLag behind the previous one (drawn under the leading ring).
            for (int i = TrailingRings; i >= 1; i--)
            {
                float tr = LeadingRadius(t - i * TrailingLag, radius);
                if (tr <= 0.04f) continue;
                float band = Mathf.Max(0.018f, 0.05f - 0.01f * i);
                float alpha = (0.75f - 0.17f * i) * fade;
                ctx.Overlays.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Flash,
                                        new Vector3(tr / half, band / half, 0.25f), color, alpha, ctx.Lobes);
            }

            // The bright leading ring (its band is centered on r, so it lies exactly on the radius at the end).
            if (r > 0.02f)
            {
                ctx.Overlays.AddOverlay(center, new Vector2(half, half), 0f, OverlayShape.Flash,
                                        new Vector3(r / half, 0.085f / half, 0.6f), color, fade, ctx.Lobes);
            }

            // The white-hot flash at the centre: a soft white blob growing a little and a burst, both gone after FlashSeconds.
            if (t < FlashSeconds)
            {
                float b = 1f - t / FlashSeconds;
                float blob = 0.6f + 0.9f * (t / FlashSeconds);
                float blobHalf = blob * 1.6f;
                ctx.Overlays.AddOverlay(center, new Vector2(blobHalf, blobHalf), 0f, OverlayShape.Halo,
                                        new Vector3(0f, blob / blobHalf, 0f), Color.white, b, ctx.Lobes);
                ctx.Overlays.AddOverlay(center, new Vector2(0.9f, 0.9f), 0.4f, OverlayShape.Glint,
                                        new Vector3(0.3f, 0.35f, 0.08f), Color.white, b, ctx.Lobes);
            }
        }
    }
}
