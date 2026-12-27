using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Paints the shadows of a broken sky of fair-weather clouds: soft dark patches on white,
    /// for the sun to cast over the land. The picture repeats without a seam, so it can
    /// drift across the mountain for ever.
    /// </summary>
    public static class CloudShadows
    {
        const int Size = 256;
        /// <summary>How many puffs of the coarsest kind fit across the picture.</summary>
        const int Puffs = 4;
        /// <summary>How much of its light the middle of a cloud's shadow keeps.</summary>
        const float DarkestShade = 0.55f;

        public static Texture2D CreateTexture()
        {
            var texture = new Texture2D(Size, Size, TextureFormat.RGB24, mipChain: true, linear: true)
            {
                name = "Cloud Shadows",
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Bilinear,
            };
            Paint(texture);
            return texture;
        }

        public static void Paint(Texture2D texture)
        {
            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            {
                for (int x = 0; x < Size; x++)
                {
                    byte shade = (byte)Mathf.RoundToInt(255f * Shade((x + 0.5f) / Size, (y + 0.5f) / Size));
                    pixels[y * Size + x] = new Color32(shade, shade, shade, 255);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(updateMipmaps: true);
        }

        /// <summary>How much light gets through at a place of the picture, both from 0 to 1: 1 under open sky.</summary>
        public static float Shade(float u, float v)
        {
            // Three sizes of puff on top of each other: big clouds with ragged edges.
            float cover = 0.55f * Noise(u, v, Puffs, 11) + 0.3f * Noise(u, v, Puffs * 2, 23) + 0.15f * Noise(u, v, Puffs * 4, 37);
            // Most of the sky is open: only the thickest of the cover is cloud.
            float cloud = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.6f, cover));
            return Mathf.Lerp(1f, DarkestShade, cloud);
        }

        /// <summary>Smooth noise from 0 to 1 that repeats every whole step of u and v.</summary>
        static float Noise(float u, float v, int cells, int salt)
        {
            float x = u * cells;
            float y = v * cells;
            int column = Mathf.FloorToInt(x);
            int row = Mathf.FloorToInt(y);
            float alongX = Mathf.SmoothStep(0f, 1f, x - column);
            float alongY = Mathf.SmoothStep(0f, 1f, y - row);
            float lower = Mathf.Lerp(Corner(column, row, cells, salt), Corner(column + 1, row, cells, salt), alongX);
            float upper = Mathf.Lerp(Corner(column, row + 1, cells, salt), Corner(column + 1, row + 1, cells, salt), alongX);
            return Mathf.Lerp(lower, upper, alongY);
        }

        // The corners wrap round the picture's edges: that is what makes it seamless.
        static float Corner(int column, int row, int cells, int salt)
        {
            unchecked
            {
                uint hash = (uint)(Mathf.RoundToInt(Mathf.Repeat(column, cells)) * 73856093 ^ Mathf.RoundToInt(Mathf.Repeat(row, cells)) * 19349663 ^ salt * 83492791);
                hash ^= hash >> 13;
                hash *= 0x5bd1e995;
                hash ^= hash >> 15;
                return (hash & 0xFFFF) / 65535f;
            }
        }
    }
}
