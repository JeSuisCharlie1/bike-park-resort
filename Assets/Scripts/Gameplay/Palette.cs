using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The game's colours, and the only place they are written. Materials, lights, the sky
    /// and the UI all read from here, so the resort keeps one look.
    /// Style: an alpine diorama cut out of the ground, flat-shaded facets in natural tones:
    /// grass that turns to grey rock and snow at the top, dark pines, turquoise water, and
    /// brown earth in layers down the sides of the block.
    /// Mood: a late-morning summer sun raking across the slope, cool blue in the shadows.
    /// </summary>
    public static class Palette
    {
        // Ground
        public static readonly Color MeadowLight = Hex(0x8FB854);
        public static readonly Color MeadowDark = Hex(0x5F8C3D);
        public static readonly Color ForestFloorLight = Hex(0x5A853D);
        public static readonly Color ForestFloorDark = Hex(0x436C33);
        public static readonly Color AlpineLight = Hex(0xB1BB6C);
        public static readonly Color AlpineDark = Hex(0x8FA255);
        public static readonly Color RockLight = Hex(0xB9B8B3);
        public static readonly Color RockDark = Hex(0x7E8084);
        public static readonly Color SnowLight = Hex(0xFBFDFE);
        public static readonly Color SnowDark = Hex(0xDDE8F0);
        public static readonly Color SandLight = Hex(0xE4D8AE);
        public static readonly Color SandDark = Hex(0xCBBC92);
        public static readonly Color SoilLight = Hex(0xAE7B50);
        public static readonly Color SoilDark = Hex(0x8B5F3E);
        public static readonly Color BedrockLight = Hex(0x96704F);
        public static readonly Color BedrockDark = Hex(0x5C4232);

        // Scenery
        public static readonly Color TrunkLight = Hex(0x7E583C);
        public static readonly Color TrunkDark = Hex(0x5C3F2E);
        public static readonly Color PineLight = Hex(0x3F7F4E);
        public static readonly Color PineDark = Hex(0x26583C);
        public static readonly Color LeafLight = Hex(0x8AB853);
        public static readonly Color LeafDark = Hex(0x5C9340);
        public static readonly Color BlossomLight = Hex(0xFFFDF0);
        public static readonly Color BlossomDark = Hex(0xF4CF4E);
        public static readonly Color HeatherLight = Hex(0xE9A9C9);
        public static readonly Color HeatherDark = Hex(0xA672C2);

        // Riders
        public static readonly Color TyreLight = Hex(0x4A4D57);
        public static readonly Color TyreDark = Hex(0x2B2D35);
        public static readonly Color JerseyLight = Hex(0x3F86E0);
        public static readonly Color JerseyDark = Hex(0x2C62B4);
        public static readonly Color HelmetLight = Hex(0xF8F5EC);
        public static readonly Color HelmetDark = Hex(0xD9D4C6);

        // Water
        public static readonly Color WaterLight = Hex(0x7FDDD2);
        public static readonly Color WaterDark = Hex(0x1F86AE);
        public static readonly Color FoamLight = Hex(0xFFFFFF);
        public static readonly Color FoamDark = Hex(0xCFEEF1);

        // Sky and light
        public static readonly Color Sky = Hex(0xD2E3EA);
        /// <summary>The shadow the block of land casts on the table under it, at its darkest.</summary>
        public static readonly Color TableShadow = new(0.33f, 0.4f, 0.48f, 0.55f);
        public static readonly Color Sun = Hex(0xFFEFD2);
        public static readonly Color AmbientSky = Hex(0xA6BCDA);
        public static readonly Color AmbientEquator = Hex(0x929C9E);
        public static readonly Color AmbientGround = Hex(0x66574A);

        /// <summary>The one loud colour: signs, bikes, anything the eye must find.</summary>
        public static readonly Color Accent = Hex(0xF26B3A);
        public static readonly Color AccentDark = Hex(0xD4522A);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), 255);
    }
}
