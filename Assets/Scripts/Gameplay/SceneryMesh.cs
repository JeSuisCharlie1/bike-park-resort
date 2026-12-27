using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Dresses the land with pines, broadleaf trees and boulders, all in one mesh. Woods grow
    /// where the hill's forest density is high, pines take over with altitude, and the summit,
    /// the shore and the base station's clearing stay open, as does any ground the resort has cleared.
    /// </summary>
    static class SceneryMesh
    {
        const float TreeSpacing = 6f;
        const float RockSpacing = 13f;
        const float EdgeMargin = 4f;
        // Trees thin out towards this share of the peak's height and stop there.
        const float TreeLine = 0.88f;
        const float SteepestTreeSlope = 0.82f;

        /// <param name="isCleared">Whether a place has been cleared, by a trail for instance: nothing stands there.</param>
        public static Mesh Build(in HillShape shape, int seed, System.Func<float, float, bool> isCleared)
        {
            var random = new System.Random(seed * 31 + 7);
            var mesh = new LowPolyMeshBuilder();
            PlantTrees(mesh, shape, random, isCleared);
            ScatterRocks(mesh, shape, random, isCleared);
            return mesh.ToMesh("Scenery");
        }

        static void PlantTrees(LowPolyMeshBuilder mesh, in HillShape shape, System.Random random, System.Func<float, float, bool> isCleared)
        {
            float reach = shape.HalfSize - EdgeMargin;
            for (float gridZ = -reach; gridZ < reach; gridZ += TreeSpacing)
            {
                for (float gridX = -reach; gridX < reach; gridX += TreeSpacing)
                {
                    // Draw every number up front, and give each tree its own dice for its shape:
                    // a tree that is not planted, or is felled later, must not change the others.
                    float x = gridX + Range(random, 0f, TreeSpacing);
                    float z = gridZ + Range(random, 0f, TreeSpacing);
                    float luck = (float)random.NextDouble();
                    float kind = (float)random.NextDouble();
                    float scale = Range(random, 1f, 1.7f);
                    float turn = Range(random, 0f, Mathf.PI * 2f);
                    float shade = Range(random, 0.1f, 0.6f);
                    var dice = new System.Random(random.Next());

                    float height = shape.Height(x, z);
                    float altitude = height / shape.PeakHeight;
                    if (height < shape.WaterLevel + 1.5f || shape.IsBaseClearing(x, z) || isCleared(x, z)) continue;
                    if (shape.Normal(x, z).y < SteepestTreeSlope) continue;

                    // Thick in the woods, with the odd lone tree in the meadows.
                    float chance = Mathf.Max(0.03f, Mathf.Clamp01((shape.ForestDensity(x, z) - 0.46f) * 6f));
                    chance *= Mathf.Clamp01((TreeLine - altitude) * 6f);
                    if (luck > chance) continue;

                    var foot = new Vector3(x, height - 0.2f, z);
                    if (kind < Mathf.Lerp(0.2f, 0.95f, Mathf.Clamp01(altitude * 1.4f))) Pine(mesh, dice, foot, scale, turn, shade);
                    else Broadleaf(mesh, dice, foot, scale, turn, shade);
                }
            }
        }

        static void ScatterRocks(LowPolyMeshBuilder mesh, in HillShape shape, System.Random random, System.Func<float, float, bool> isCleared)
        {
            float reach = shape.HalfSize - EdgeMargin;
            for (float gridZ = -reach; gridZ < reach; gridZ += RockSpacing)
            {
                for (float gridX = -reach; gridX < reach; gridX += RockSpacing)
                {
                    float x = gridX + Range(random, 0f, RockSpacing);
                    float z = gridZ + Range(random, 0f, RockSpacing);
                    float luck = (float)random.NextDouble();
                    float radius = Range(random, 1.2f, 3.2f);
                    float turn = Range(random, 0f, Mathf.PI * 2f);
                    float shade = Range(random, 0.2f, 0.8f);
                    var dice = new System.Random(random.Next());

                    float height = shape.Height(x, z);
                    if (height < shape.WaterLevel + 0.3f || shape.IsBaseClearing(x, z) || isCleared(x, z)) continue;

                    // Boulders gather on steep ground and near the summit.
                    float steepness = 1f - shape.Normal(x, z).y;
                    float chance = 0.03f + steepness * 0.9f + 0.6f * Mathf.Clamp01(height / shape.PeakHeight - 0.75f);
                    if (luck > chance) continue;

                    Blob(mesh, dice, new Vector3(x, height - radius * 0.25f, z), radius, radius * 1.1f, 5, turn, Swatch.Rock, shade, 0.35f);
                }
            }
        }

        /// <summary>A trunk and three stacked cones, each tier a little lighter than the one below.</summary>
        static void Pine(LowPolyMeshBuilder mesh, System.Random random, Vector3 foot, float scale, float turn, float shade)
        {
            Trunk(mesh, foot, 0.3f * scale, 1.8f * scale, turn);
            for (int tier = 0; tier < 3; tier++)
            {
                Vector3 centre = foot + Vector3.up * ((1.3f + tier * 1.9f) * scale);
                float radius = (2.3f - tier * 0.55f) * scale;
                Vector3 apex = centre + Vector3.up * (3.2f * scale);
                Cone(mesh, random, centre, apex, radius, 6, turn + tier * 0.6f, Swatch.Pine, shade + tier * 0.15f);
            }
        }

        /// <summary>A trunk and a rounded crown.</summary>
        static void Broadleaf(LowPolyMeshBuilder mesh, System.Random random, Vector3 foot, float scale, float turn, float shade)
        {
            Trunk(mesh, foot, 0.32f * scale, 2.4f * scale, turn);
            Blob(mesh, random, foot + Vector3.up * (1.9f * scale), 2.3f * scale, 4.3f * scale, 6, turn, Swatch.Leaf, shade + 0.1f, 0.18f);
        }

        static void Trunk(LowPolyMeshBuilder mesh, Vector3 foot, float radius, float height, float turn)
        {
            const int Sides = 4;
            Vector3 top = foot + Vector3.up * height;
            for (int side = 0; side < Sides; side++)
            {
                Vector3 from = Around(turn, side, Sides) * radius;
                Vector3 to = Around(turn, side + 1, Sides) * radius;
                // Two tones around the trunk, so it reads as round.
                mesh.Quad(top + from, top + to, foot + to, foot + from, PaletteAtlas.Uv(Swatch.Trunk, side % 2 == 0 ? 0.3f : 0.7f));
            }
        }

        static void Cone(LowPolyMeshBuilder mesh, System.Random random, Vector3 centre, Vector3 apex, float radius, int sides, float turn, Swatch swatch, float shade)
        {
            for (int side = 0; side < sides; side++)
            {
                Vector3 from = centre + Around(turn, side, sides) * radius;
                Vector3 to = centre + Around(turn, side + 1, sides) * radius;
                mesh.Triangle(apex, to, from, PaletteAtlas.Uv(swatch, shade + Range(random, -0.12f, 0.12f)));
            }
        }

        /// <summary>
        /// A faceted lump standing on its foot: two rings of corners between a bottom and a top
        /// point, the upper ring turned half a step. Unevenness pushes each corner in or out.
        /// </summary>
        static void Blob(LowPolyMeshBuilder mesh, System.Random random, Vector3 foot, float radius, float height, int sides,
            float turn, Swatch swatch, float shade, float unevenness)
        {
            var lower = new Vector3[sides];
            var upper = new Vector3[sides];
            for (int side = 0; side < sides; side++)
            {
                float lowerRadius = radius * (1f + Range(random, -unevenness, unevenness));
                float upperRadius = radius * 0.74f * (1f + Range(random, -unevenness, unevenness));
                lower[side] = foot + Around(turn, side, sides) * lowerRadius + Vector3.up * (height * 0.32f);
                upper[side] = foot + Around(turn, side + 0.5f, sides) * upperRadius + Vector3.up * (height * 0.74f);
            }

            Vector3 top = foot + Vector3.up * height;
            for (int side = 0; side < sides; side++)
            {
                int next = (side + 1) % sides;
                mesh.Triangle(foot, lower[side], lower[next], Tint());
                mesh.Triangle(upper[side], lower[next], lower[side], Tint());
                mesh.Triangle(upper[side], upper[next], lower[next], Tint());
                mesh.Triangle(top, upper[next], upper[side], Tint());
            }

            Vector2 Tint() => PaletteAtlas.Uv(swatch, shade + Range(random, -0.15f, 0.15f));
        }

        /// <summary>A flat unit direction, a number of steps around a circle.</summary>
        static Vector3 Around(float turn, float step, int steps)
        {
            float angle = turn + step * Mathf.PI * 2f / steps;
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        static float Range(System.Random random, float min, float max) => min + (max - min) * (float)random.NextDouble();
    }
}
