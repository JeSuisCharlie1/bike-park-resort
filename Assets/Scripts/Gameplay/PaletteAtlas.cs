using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>A kind of surface a low-poly face can be painted as. One row of the atlas each.</summary>
    public enum Swatch
    {
        Meadow,
        ForestFloor,
        Alpine,
        Rock,
        Snow,
        Sand,
        Soil,
        Bedrock,
        Trunk,
        Pine,
        Leaf,
        /// <summary>Pale meadow flowers, from yellow to white.</summary>
        Blossom,
        /// <summary>Meadow flowers from violet to pink.</summary>
        Heather,
        Water,
        /// <summary>White water, where a stream falls.</summary>
        Foam,
        /// <summary>The accent colour: markers, bikes and anything the player is placing.</summary>
        Marker,
        /// <summary>Rubber and dark cloth.</summary>
        Tyre,
        Jersey,
        Helmet,
        /// <summary>Sawn timber: the decks and rails of what the resort builds.</summary>
        Plank,
        Skin,
        /// <summary>A deeper skin tone, worn by some riders in place of Skin.</summary>
        SkinDeep,
        Shorts,
        /// <summary>The rider's backpack.</summary>
        Pack,
        Shoe,
        /// <summary>A second jersey colour, worn by some riders in place of Jersey.</summary>
        JerseyRed,
        /// <summary>The earth of a trail, from its dark damp edges to its pale, packed middle.</summary>
        Dirt,
        /// <summary>Young, sunlit foliage: the paler of the two greens broadleaved trees wear.</summary>
        Lime,
        /// <summary>The pale bark of birches.</summary>
        Birch,
    }

    /// <summary>
    /// Packs the palette into a tiny texture, one dark-to-light ramp per swatch. A face gives
    /// the same texture coordinate to its three corners, so it gets one flat colour, and every
    /// low-poly mesh in the game shares a single material.
    /// </summary>
    public static class PaletteAtlas
    {
        // In the order of the Swatch enum.
        static readonly (Color dark, Color light)[] Ramps =
        {
            (Palette.MeadowDark, Palette.MeadowLight),
            (Palette.ForestFloorDark, Palette.ForestFloorLight),
            (Palette.AlpineDark, Palette.AlpineLight),
            (Palette.RockDark, Palette.RockLight),
            (Palette.SnowDark, Palette.SnowLight),
            (Palette.SandDark, Palette.SandLight),
            (Palette.SoilDark, Palette.SoilLight),
            (Palette.BedrockDark, Palette.BedrockLight),
            (Palette.TrunkDark, Palette.TrunkLight),
            (Palette.PineDark, Palette.PineLight),
            (Palette.LeafDark, Palette.LeafLight),
            (Palette.BlossomDark, Palette.BlossomLight),
            (Palette.HeatherDark, Palette.HeatherLight),
            (Palette.WaterDark, Palette.WaterLight),
            (Palette.FoamDark, Palette.FoamLight),
            (Palette.AccentDark, Palette.Accent),
            (Palette.TyreDark, Palette.TyreLight),
            (Palette.JerseyDark, Palette.JerseyLight),
            (Palette.HelmetDark, Palette.HelmetLight),
            (Palette.PlankDark, Palette.PlankLight),
            (Palette.SkinDark, Palette.SkinLight),
            (Palette.SkinDeepDark, Palette.SkinDeepLight),
            (Palette.ShortsDark, Palette.ShortsLight),
            (Palette.PackDark, Palette.PackLight),
            (Palette.ShoeDark, Palette.ShoeLight),
            (Palette.JerseyRedDark, Palette.JerseyRedLight),
            (Palette.DirtDark, Palette.DirtLight),
            (Palette.LimeDark, Palette.LimeLight),
            (Palette.BirchDark, Palette.BirchLight),
        };

        /// <summary>Where a swatch sits in the atlas. Shade: 0 is its darkest tone, 1 its lightest.</summary>
        public static Vector2 Uv(Swatch swatch, float shade)
        {
            // Texel centres are at a quarter and three quarters: bilinear filtering blends between them.
            return new Vector2(0.25f + 0.5f * Mathf.Clamp01(shade), ((int)swatch + 0.5f) / Ramps.Length);
        }

        public static Texture2D CreateTexture()
        {
            var texture = new Texture2D(2, Ramps.Length, TextureFormat.RGBA32, mipChain: false) { name = "PaletteAtlas" };
            Paint(texture);
            return texture;
        }

        /// <summary>Repaints an existing atlas after the palette changed.</summary>
        public static void Paint(Texture2D texture)
        {
            if (texture.width != 2 || texture.height != Ramps.Length)
            {
                texture.Reinitialize(2, Ramps.Length, TextureFormat.RGBA32, hasMipMap: false);
            }

            // No mipmaps and a clamped edge: a smaller mip would bleed one swatch into the next.
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int row = 0; row < Ramps.Length; row++)
            {
                texture.SetPixel(0, row, Ramps[row].dark);
                texture.SetPixel(1, row, Ramps[row].light);
            }

            texture.Apply(updateMipmaps: false);
        }
    }
}
