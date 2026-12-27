using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The game's colours, and the only place they are written. Materials, lights, the sky
    /// and the UI all read from here, so the resort keeps one look.
    /// Style: a low-poly alpine diorama, flat-shaded facets on a pastel sky.
    /// Mood: a late-morning summer sun raking across the slope, cool blue in the shadows.
    /// </summary>
    public static class Palette
    {
        // Ground
        public static readonly Color MeadowLight = Hex(0xA9D46F);
        public static readonly Color MeadowDark = Hex(0x76B259);
        public static readonly Color ForestFloorLight = Hex(0x6FA858);
        public static readonly Color ForestFloorDark = Hex(0x558E50);
        public static readonly Color AlpineLight = Hex(0xCFDB8E);
        public static readonly Color AlpineDark = Hex(0xADC579);
        public static readonly Color RockLight = Hex(0xBDB7AC);
        public static readonly Color RockDark = Hex(0x918E8A);
        public static readonly Color SandLight = Hex(0xEDDFB0);
        public static readonly Color SandDark = Hex(0xD8C794);
        public static readonly Color SoilLight = Hex(0xBC8F64);
        public static readonly Color SoilDark = Hex(0x9E7552);
        public static readonly Color BedrockLight = Hex(0x8C7767);
        public static readonly Color BedrockDark = Hex(0x6F5E55);

        // Scenery
        public static readonly Color TrunkLight = Hex(0x8C603E);
        public static readonly Color TrunkDark = Hex(0x6C4731);
        public static readonly Color PineLight = Hex(0x43936D);
        public static readonly Color PineDark = Hex(0x2D6D58);
        public static readonly Color LeafLight = Hex(0x92C655);
        public static readonly Color LeafDark = Hex(0x62A348);

        // Riders
        public static readonly Color TyreLight = Hex(0x4A4D57);
        public static readonly Color TyreDark = Hex(0x2B2D35);
        public static readonly Color JerseyLight = Hex(0x3F86E0);
        public static readonly Color JerseyDark = Hex(0x2C62B4);
        public static readonly Color HelmetLight = Hex(0xF8F5EC);
        public static readonly Color HelmetDark = Hex(0xD9D4C6);

        // Water, sky and light
        public static readonly Color Water = Hex(0x5CBCD0);
        public static readonly Color Sky = Hex(0xCDEBF3);
        public static readonly Color Sun = Hex(0xFFF2DC);
        public static readonly Color AmbientSky = Hex(0x9DB9DE);
        public static readonly Color AmbientEquator = Hex(0x8E9AA0);
        public static readonly Color AmbientGround = Hex(0x5F5248);

        /// <summary>The one loud colour: signs, bikes, anything the eye must find.</summary>
        public static readonly Color Accent = Hex(0xF26B3A);
        public static readonly Color AccentDark = Hex(0xD4522A);

        static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF), 255);
    }
}
