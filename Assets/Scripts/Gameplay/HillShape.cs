using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The shape of the resort's land, as a height you can ask for at any point: a summit in
    /// the north-east, a lower shoulder to the north-west, flat land for the base station in
    /// the south-west and a lake in the south-east. The land is a square centred on the origin.
    /// The same seed always gives the same hill.
    /// </summary>
    public readonly struct HillShape
    {
        /// <summary>Height of the flat land around the hill, in metres.</summary>
        public const float GroundLevel = 3.2f;

        const float LakeDepth = 4f;

        // Landmarks, as fractions of the half size from the centre. The camera starts looking
        // north-east, so the summit is at the back of the view and the base station at the front.
        static readonly Vector2 SummitSpot = new(0.34f, 0.34f);
        static readonly Vector2 ShoulderSpot = new(-0.45f, 0.45f);
        static readonly Vector2 BaseSpot = new(-0.45f, -0.45f);
        static readonly Vector2 LakeSpot = new(0.5f, -0.55f);

        readonly Vector2 noiseOrigin;

        public HillShape(float size, float peakHeight, float waterLevel, int seed)
        {
            Size = size;
            PeakHeight = peakHeight;
            WaterLevel = waterLevel;
            // Far from zero: Perlin noise mirrors around the origin.
            noiseOrigin = new Vector2(1000f + Mathf.Repeat(seed * 37.13f, 500f), 1000f + Mathf.Repeat(seed * 91.7f, 500f));
        }

        /// <summary>Side of the square of land, in metres.</summary>
        public float Size { get; }
        /// <summary>How far the summit rises above the flat land, in metres, before the relief is roughened.</summary>
        public float PeakHeight { get; }
        public float WaterLevel { get; }
        public float HalfSize => Size * 0.5f;

        public Vector3 Summit => OnGround(SummitSpot);
        public Vector3 BaseStation => OnGround(BaseSpot);
        public Vector3 Lake => new(LakeSpot.x * HalfSize, WaterLevel, LakeSpot.y * HalfSize);
        /// <summary>How far the lake can reach from its centre, in metres.</summary>
        public float LakeReach => 0.36f * HalfSize;

        public bool Contains(float x, float z) => Mathf.Abs(x) <= HalfSize && Mathf.Abs(z) <= HalfSize;

        public float Height(float x, float z)
        {
            Vector2 spot = new Vector2(x, z) / HalfSize;
            float relief = Bump(spot, SummitSpot, 0.56f) + 0.4f * Bump(spot, ShoulderSpot, 0.32f);

            // The hill is rough, the land around it nearly smooth.
            float roughness = Mathf.Lerp(0.15f, 1f, Mathf.Clamp01(relief * 2f));
            float broad = Noise(x, z, 0.011f, 0) - 0.5f;
            float ridge = 1f - Mathf.Abs(2f * Noise(x, z, 0.019f, 1) - 1f);
            float detail = Noise(x, z, 0.045f, 2) - 0.5f;

            float height = GroundLevel + PeakHeight * relief
                + roughness * (PeakHeight * 0.14f * broad + PeakHeight * 0.08f * ridge * ridge + 2.5f * detail);

            height = Mathf.Lerp(height, GroundLevel, 0.9f * Bump(spot, BaseSpot, 0.24f));
            // The lake is dug down to its bed rather than by a set depth: it holds water even on the hill's lower slopes.
            return Mathf.Lerp(height, WaterLevel - LakeDepth, Bump(spot, LakeSpot, 0.2f));
        }

        /// <summary>The direction the ground faces. Its y is 1 on flat land and drops as the slope steepens.</summary>
        public Vector3 Normal(float x, float z)
        {
            const float Step = 1.5f;
            float dx = Height(x + Step, z) - Height(x - Step, z);
            float dz = Height(x, z + Step) - Height(x, z - Step);
            return new Vector3(-dx, 2f * Step, -dz).normalized;
        }

        /// <summary>How wooded a place is, from 0 to 1. Trees grow where it is above one half.</summary>
        public float ForestDensity(float x, float z) => 0.75f * Noise(x, z, 0.016f, 3) + 0.25f * Noise(x, z, 0.05f, 4);

        /// <summary>A slow drift from 0 to 1 across the land, to vary the tone of the ground.</summary>
        public float Tone(float x, float z) => Noise(x, z, 0.022f, 5);

        /// <summary>The flat land kept clear of trees for the base station.</summary>
        public bool IsBaseClearing(float x, float z) => Bump(new Vector2(x, z) / HalfSize, BaseSpot, 0.24f) > 0.35f;

        Vector3 OnGround(Vector2 spot)
        {
            float x = spot.x * HalfSize;
            float z = spot.y * HalfSize;
            return new Vector3(x, Height(x, z), z);
        }

        float Noise(float x, float z, float frequency, int layer)
        {
            return Mathf.PerlinNoise(noiseOrigin.x + layer * 173.3f + x * frequency, noiseOrigin.y + layer * 89.7f + z * frequency);
        }

        static float Bump(Vector2 spot, Vector2 centre, float radius) => Mathf.Exp(-(spot - centre).sqrMagnitude / (radius * radius));
    }
}
