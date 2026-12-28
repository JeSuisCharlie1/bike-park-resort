using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The game's colours, and the only place they are written. Materials, lights, the sky
    /// and the UI all read from here, so the resort keeps one look.
    /// Style: an alpine diorama cut out of the ground, flat-shaded facets in soft, fresh
    /// tones: bright grass that turns to pale rock and snow at the top, chunky green trees,
    /// turquoise water, and brown earth in layers down the sides of the block.
    /// Every colour runs from a cool dark to a warm light: what faces the sun is warm and
    /// pale, what turns away from it goes blue and violet rather than grey.
    /// Mood: a late-morning summer sun raking across the slope, blue-violet in the shadows.
    /// </summary>
    public static class Palette
    {
        // Ground
        public static readonly Color MeadowLight = Hex(0xA8D66C);
        public static readonly Color MeadowDark = Hex(0x7CB65E);
        public static readonly Color ForestFloorLight = Hex(0x74AC5A);
        public static readonly Color ForestFloorDark = Hex(0x528E58);
        public static readonly Color AlpineLight = Hex(0xC6D282);
        public static readonly Color AlpineDark = Hex(0x9FBC70);
        public static readonly Color RockLight = Hex(0xE9E2D3);
        public static readonly Color RockDark = Hex(0x7C82A2);
        public static readonly Color SnowLight = Hex(0xFFFFFF);
        public static readonly Color SnowDark = Hex(0xD3E0F4);
        public static readonly Color SandLight = Hex(0xF1E4BA);
        public static readonly Color SandDark = Hex(0xD9C79E);
        public static readonly Color SoilLight = Hex(0xAE7B50);
        public static readonly Color SoilDark = Hex(0x8B5F3E);
        public static readonly Color BedrockLight = Hex(0x96704F);
        public static readonly Color BedrockDark = Hex(0x5C4232);

        // Scenery
        public static readonly Color TrunkLight = Hex(0xB27A4E);
        public static readonly Color TrunkDark = Hex(0x744C44);
        public static readonly Color PineLight = Hex(0x55A06A);
        public static readonly Color PineDark = Hex(0x2E6A5A);
        public static readonly Color LeafLight = Hex(0xA2D25E);
        public static readonly Color LeafDark = Hex(0x60A658);
        public static readonly Color LimeLight = Hex(0xC2EC62);
        public static readonly Color LimeDark = Hex(0x7FC752);
        public static readonly Color BirchLight = Hex(0xF3ECDD);
        public static readonly Color BirchDark = Hex(0xB4AEB4);
        public static readonly Color BlossomLight = Hex(0xFFFDF0);
        public static readonly Color BlossomDark = Hex(0xF4CF4E);
        public static readonly Color HeatherLight = Hex(0xE9A9C9);
        public static readonly Color HeatherDark = Hex(0xA672C2);

        // Built things
        public static readonly Color DirtLight = Hex(0xC29468);
        public static readonly Color DirtDark = Hex(0x6F4A30);
        public static readonly Color PlankLight = Hex(0xDDBE8E);
        public static readonly Color PlankDark = Hex(0xA9825A);

        // Riders
        public static readonly Color TyreLight = Hex(0x4A4D57);
        public static readonly Color TyreDark = Hex(0x2B2D35);
        public static readonly Color JerseyLight = Hex(0x3F86E0);
        public static readonly Color JerseyDark = Hex(0x2C62B4);
        public static readonly Color HelmetLight = Hex(0xF8F5EC);
        public static readonly Color HelmetDark = Hex(0xD9D4C6);
        public static readonly Color SkinLight = Hex(0xEDB98F);
        public static readonly Color SkinDark = Hex(0xC98A62);
        public static readonly Color SkinDeepLight = Hex(0x96664A);
        public static readonly Color SkinDeepDark = Hex(0x6F4A36);
        public static readonly Color ShortsLight = Hex(0x55657F);
        public static readonly Color ShortsDark = Hex(0x39465A);
        public static readonly Color PackLight = Hex(0xE6B446);
        public static readonly Color PackDark = Hex(0xB98524);
        public static readonly Color ShoeLight = Hex(0xEDE9DD);
        public static readonly Color ShoeDark = Hex(0xBDB8AA);
        public static readonly Color JerseyRedLight = Hex(0xE2564A);
        public static readonly Color JerseyRedDark = Hex(0xB8362F);

        // Water
        public static readonly Color WaterLight = Hex(0x7FDDD2);
        public static readonly Color WaterDark = Hex(0x1F86AE);
        public static readonly Color FoamLight = Hex(0xFFFFFF);
        public static readonly Color FoamDark = Hex(0xCFEEF1);

        // Sky and light, at the moment the game opens on: a late morning in summer.
        public static readonly Color Sky = Hex(0xC6E2F1);
        /// <summary>The shadow the block of land casts on the table under it, at its darkest.</summary>
        public static readonly Color TableShadow = new(0.33f, 0.4f, 0.48f, 0.55f);
        public static readonly Color Sun = Hex(0xFFEFD2);
        public static readonly Color AmbientSky = Hex(0xAFC6E6);
        public static readonly Color AmbientEquator = Hex(0x98A2C2);
        public static readonly Color AmbientGround = Hex(0x6E6A82);

        /// <summary>
        /// The colours of the light at one moment of the day: the sun or the moon, the three
        /// tints shadow sides take (from above, from the side, from below), the flat sky
        /// behind the land, and the shadow under the block.
        /// </summary>
        public readonly struct Mood
        {
            public readonly Color Light;
            public readonly Color AmbientSky;
            public readonly Color AmbientEquator;
            public readonly Color AmbientGround;
            public readonly Color Sky;
            public readonly Color TableShadow;

            public Mood(Color light, Color ambientSky, Color ambientEquator, Color ambientGround, Color sky, Color tableShadow)
            {
                Light = light;
                AmbientSky = ambientSky;
                AmbientEquator = ambientEquator;
                AmbientGround = ambientGround;
                Sky = sky;
                TableShadow = tableShadow;
            }

            public static Mood Lerp(in Mood from, in Mood to, float share) => new(
                Color.Lerp(from.Light, to.Light, share),
                Color.Lerp(from.AmbientSky, to.AmbientSky, share),
                Color.Lerp(from.AmbientEquator, to.AmbientEquator, share),
                Color.Lerp(from.AmbientGround, to.AmbientGround, share),
                Color.Lerp(from.Sky, to.Sky, share),
                Color.Lerp(from.TableShadow, to.TableShadow, share));
        }

        // The day, moment by moment. The night is blue and clear enough to read the land by.
        /// <summary>Before the sun is up: no light of its own yet, a pink sky, lavender shadows.</summary>
        public static readonly Mood Dawn = new(Hex(0xFFB89A), Hex(0x9FA4CC), Hex(0xA890A0), Hex(0x5A4E55), Hex(0xE3C6C9), new Color(0.35f, 0.33f, 0.45f, 0.4f));
        public static readonly Mood Sunrise = new(Hex(0xFFC58F), Hex(0xACB6DA), Hex(0xA49AB0), Hex(0x6C6078), Hex(0xEBD8CC), new Color(0.36f, 0.38f, 0.48f, 0.5f));
        public static readonly Mood Morning = new(Sun, AmbientSky, AmbientEquator, AmbientGround, Sky, TableShadow);
        public static readonly Mood Noon = new(Hex(0xFFF6E6), Hex(0xB2CAE8), Hex(0x9CA6C6), Hex(0x706C84), Hex(0xC2E2F3), TableShadow);
        /// <summary>The golden hours of a summer evening.</summary>
        public static readonly Mood Evening = new(Hex(0xFFD7A0), Hex(0xACB6D8), Hex(0x9C96AE), Hex(0x6C6078), Hex(0xE6DCCB), new Color(0.36f, 0.38f, 0.46f, 0.55f));
        public static readonly Mood Sunset = new(Hex(0xFF9E6A), Hex(0x8E8FC0), Hex(0x9C7F8C), Hex(0x57484E), Hex(0xE9B9A6), new Color(0.36f, 0.3f, 0.42f, 0.5f));
        /// <summary>The sun is gone and the moon not yet up: purple, and lit by the sky alone.</summary>
        public static readonly Mood Dusk = new(Hex(0xC9A0C8), Hex(0x8A8EC8), Hex(0x80749E), Hex(0x4A4462), Hex(0x6B6590), new Color(0.16f, 0.14f, 0.26f, 0.45f));
        public static readonly Mood Night = new(Hex(0xA9C1F5), Hex(0x4A5F8F), Hex(0x3D4A6B), Hex(0x2A3045), Hex(0x26334D), new Color(0.05f, 0.08f, 0.15f, 0.5f));

        /// <summary>The one loud colour: signs, bikes, anything the eye must find.</summary>
        public static readonly Color Accent = Hex(0xF26B3A);
        public static readonly Color AccentDark = Hex(0xD4522A);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), 255);
    }
}
