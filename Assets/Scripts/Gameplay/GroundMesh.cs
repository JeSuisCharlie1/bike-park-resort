using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Builds the land as a low-poly mesh: a grid of facets painted by height, slope and
    /// woodland, with earth walls around it so the resort reads as a block cut out of the ground.
    /// </summary>
    static class GroundMesh
    {
        // How far a grid corner strays from its place, as a fraction of a cell. It breaks up the grid's straight lines.
        const float Jitter = 0.3f;
        const float SoilThickness = 1.6f;
        const float ShoreHeight = 0.9f;
        // Faces whose normal has a smaller y than this (steeper than about 41 degrees) show bare rock.
        const float RockSlope = 0.75f;
        const float AlpineAltitude = 0.8f;
        const float ForestFloorWoodland = 0.15f;
        // The rock under the land shows in layers this thick, in metres.
        const float StratumThickness = 11f;

        public static Mesh Build(MountainShape shape, float cellSize, float skirtDepth, int seed)
        {
            var random = new System.Random(seed);
            int cells = Mathf.Max(2, Mathf.RoundToInt(shape.Size / cellSize));
            float step = shape.Size / cells;

            // Corners first: the four cells around a corner must agree on where it is.
            var corners = new Vector3[cells + 1, cells + 1];
            for (int j = 0; j <= cells; j++)
            {
                for (int i = 0; i <= cells; i++)
                {
                    float x = -shape.HalfSize + i * step;
                    float z = -shape.HalfSize + j * step;
                    float jitterX = Range(random, -Jitter, Jitter) * step;
                    float jitterZ = Range(random, -Jitter, Jitter) * step;
                    // Corners on an edge slide along it only, so the block keeps straight sides.
                    if (i > 0 && i < cells) x += jitterX;
                    if (j > 0 && j < cells) z += jitterZ;
                    corners[i, j] = new Vector3(x, shape.Height(x, z), z);
                }
            }

            var mesh = new LowPolyMeshBuilder();
            for (int j = 0; j < cells; j++)
            {
                for (int i = 0; i < cells; i++)
                {
                    Vector3 a = corners[i, j];
                    Vector3 b = corners[i + 1, j];
                    Vector3 c = corners[i + 1, j + 1];
                    Vector3 d = corners[i, j + 1];

                    // Split along the flatter diagonal: ridges and gullies keep a clean crease.
                    if (Mathf.Abs(a.y - c.y) <= Mathf.Abs(b.y - d.y))
                    {
                        Face(mesh, shape, random, a, d, c);
                        Face(mesh, shape, random, a, c, b);
                    }
                    else
                    {
                        Face(mesh, shape, random, a, d, b);
                        Face(mesh, shape, random, b, d, c);
                    }
                }
            }

            // Walk the edge with the land on the left, so every wall faces outwards.
            for (int i = 0; i < cells; i++)
            {
                Wall(mesh, random, corners[i, 0], corners[i + 1, 0], skirtDepth);
                Wall(mesh, random, corners[cells, i], corners[cells, i + 1], skirtDepth);
                Wall(mesh, random, corners[cells - i, cells], corners[cells - i - 1, cells], skirtDepth);
                Wall(mesh, random, corners[0, cells - i], corners[0, cells - i - 1], skirtDepth);
            }

            return mesh.ToMesh("Ground");
        }

        static void Face(LowPolyMeshBuilder mesh, MountainShape shape, System.Random random, Vector3 a, Vector3 b, Vector3 c)
        {
            Vector3 centre = (a + b + c) / 3f;
            float slope = Vector3.Cross(b - a, c - a).normalized.y;
            // A slow drift across the land plus a little grain, so no two neighbours match.
            float grain = (float)random.NextDouble();
            float tone = 0.55f * shape.Tone(centre.x, centre.z) + 0.45f * grain;

            // How far up the mountain the face is, from 0 on the low land to 1 at the highest point.
            float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, centre.y);

            Vector2 uv;
            if (centre.y < MountainShape.WaterLevel + ShoreHeight)
            {
                uv = PaletteAtlas.Uv(Swatch.Sand, tone);
            }
            else if (slope < RockSlope)
            {
                uv = PaletteAtlas.Uv(Swatch.Rock, 0.6f * Mathf.InverseLerp(0.55f, RockSlope, slope) + 0.4f * grain);
            }
            else if (shape.IsStreamBed(centre.x, centre.z))
            {
                // Pale gravel washed down by the stream.
                uv = PaletteAtlas.Uv(Swatch.Rock, 0.75f + 0.25f * grain);
            }
            else if (altitude > AlpineAltitude + 0.3f * (shape.Tone(centre.x * 2.3f, centre.z * 2.3f) - 0.5f) + 0.1f * (grain - 0.5f))
            {
                uv = PaletteAtlas.Uv(Swatch.Alpine, tone);
            }
            else if (shape.Woodland(centre.x, centre.z) > ForestFloorWoodland && !shape.IsKeptOpen(centre.x, centre.z))
            {
                uv = PaletteAtlas.Uv(Swatch.ForestFloor, tone);
            }
            else
            {
                uv = PaletteAtlas.Uv(Swatch.Meadow, tone);
            }

            mesh.Triangle(a, b, c, uv);
        }

        /// <summary>
        /// One stretch of the block's side: a band of soil under the turf, then the rock in
        /// level layers. A layer keeps its tone all the way around the block.
        /// </summary>
        static void Wall(LowPolyMeshBuilder mesh, System.Random random, Vector3 from, Vector3 to, float depth)
        {
            Vector3 soilFrom = from + Vector3.down * SoilThickness;
            Vector3 soilTo = to + Vector3.down * SoilThickness;
            mesh.Quad(from, to, soilTo, soilFrom, PaletteAtlas.Uv(Swatch.Soil, (float)random.NextDouble()));

            // The top layer follows the slope of the land above it, the others are level.
            int layer = Mathf.FloorToInt(Mathf.Min(soilFrom.y, soilTo.y) / StratumThickness);
            Vector3 upperFrom = soilFrom;
            Vector3 upperTo = soilTo;
            while (true)
            {
                float floor = Mathf.Max(layer * StratumThickness, -depth);
                var lowerFrom = new Vector3(from.x, floor, from.z);
                var lowerTo = new Vector3(to.x, floor, to.z);
                mesh.Quad(upperFrom, upperTo, lowerTo, lowerFrom, PaletteAtlas.Uv(Swatch.Bedrock, StratumTone(layer)));
                if (floor <= -depth) break;

                upperFrom = lowerFrom;
                upperTo = lowerTo;
                layer--;
            }
        }

        /// <summary>A layer's tone, from 0 to 1: no two neighbours alike.</summary>
        static float StratumTone(int layer) => Mathf.Repeat(layer * 0.37f + Mathf.Sin(layer * 1.7f) * 0.2f, 1f);

        static float Range(System.Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();
    }
}
