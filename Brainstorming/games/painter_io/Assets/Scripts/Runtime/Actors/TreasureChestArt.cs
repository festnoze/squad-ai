// Bonus level, rule v2.15 (docs/BONUS_LEVELS_V3.md section 5): the pictures around the treasure chest of the maze, drawn by
// code (no image file): its soft gold glow (also its contact shadow, tinted dark), the fan of light rays rising from it once
// open and a four-point sparkle. Since 2026-12-05 the chest itself is a 3D model (TreasureChestMesh, ChestLit.shader); the
// pixel chest of before is gone. Pure pixel code (System.Math only, no UnityEngine type): TreasureChestView turns the
// pixels into textures and sprites (the rays on a worker thread).
// Every buffer is RGBA, 4 bytes per pixel, rows from the BOTTOM up (Texture2D order), straight alpha, sRGB colours.
using System;

namespace PainterIO.Runtime
{
    public static class TreasureChestArt
    {
        /// <summary>A soft round gold glow (alpha only matters), size x size.</summary>
        public static byte[] GlowDisc(int size)
        {
            var px = new byte[size * size * 4];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = (i + 0.5f) / size * 2f - 1f, y = (j + 0.5f) / size * 2f - 1f;
                float d = (float)Math.Sqrt(x * x + y * y);
                float t = Clamp01(1f - d);
                float alpha = t * t * (0.6f + 0.4f * t);
                int k = (j * size + i) * 4;
                px[k] = 255;
                px[k + 1] = ToByte(0.86f + 0.12f * t);
                px[k + 2] = ToByte(0.45f + 0.4f * t * t);
                px[k + 3] = ToByte(alpha);
            }
            return px;
        }

        /// <summary>A fan of light rays rising from the bottom middle (the opening), fading upward and to the sides.</summary>
        public static byte[] Rays(int size, int count)
        {
            var px = new byte[size * size * 4];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = (i + 0.5f) / size * 2f - 1f, y = (j + 0.5f) / size;   // y 0 at the opening, 1 at the top
                float angle = (float)Math.Atan2(x, Math.Max(1e-3f, y));      // 0 straight up
                float d = (float)Math.Sqrt(x * x + y * y);
                float fan = Clamp01(1f - Math.Abs(angle) / 1.25f);
                float ray = (float)Math.Cos(angle * count) * 0.5f + 0.5f;
                ray = ray * ray * ray;
                float fade = Clamp01(1f - d) * Clamp01(d * 6f);
                float alpha = Clamp01(fan * fade * (0.18f + 0.82f * ray) * 1.25f);
                int k = (j * size + i) * 4;
                px[k] = 255;
                px[k + 1] = ToByte(0.86f + 0.1f * ray);
                px[k + 2] = ToByte(0.42f + 0.4f * ray);
                px[k + 3] = ToByte(alpha);
            }
            return px;
        }

        /// <summary>A four-point sparkle (a thin cross with a bright core), white, size x size.</summary>
        public static byte[] Sparkle(int size)
        {
            var px = new byte[size * size * 4];
            for (int j = 0; j < size; j++)
            for (int i = 0; i < size; i++)
            {
                float x = Math.Abs((i + 0.5f) / size * 2f - 1f), y = Math.Abs((j + 0.5f) / size * 2f - 1f);
                float arms = Clamp01(1f - x / 0.12f * (1f + 2f * y)) * Clamp01(1f - y) + Clamp01(1f - y / 0.12f * (1f + 2f * x)) * Clamp01(1f - x);
                float core = Clamp01(1f - (float)Math.Sqrt(x * x + y * y) / 0.3f);
                float alpha = Clamp01(arms + core * core);
                int k = (j * size + i) * 4;
                px[k] = 255;
                px[k + 1] = 255;
                px[k + 2] = ToByte(0.85f + 0.15f * core);
                px[k + 3] = ToByte(alpha);
            }
            return px;
        }

        private static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        private static byte ToByte(float v) => (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * 255f)));
    }
}
