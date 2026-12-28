using System.Collections.Generic;
using UnityEngine;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Dresses a piece of the land, all in one mesh: pines, a few broadleaf trees and bushes,
    /// boulders, blocks of rock along the cliffs and up the summit with scree at their feet,
    /// stones along the stream and around the lake, reeds in its shallows, stumps and fallen
    /// trunks in the woods, and tufts of grass and flowers in the meadows. Woods grow where the mountain is wooded; the
    /// heights, the cliffs, the shore, the stream and the base station stay open, as does
    /// any ground the resort has cleared.
    /// The trees and rocks are the models of the scenery kit; without a kit, plain shapes
    /// stand in for them.
    /// Everything has its own place on a grid over the whole land and its own dice: building
    /// one piece again, or felling a tree, changes nothing around it.
    /// </summary>
    static class SceneryMesh
    {
        const float TreeSpacing = 6.5f;
        const float BushSpacing = 9f;
        const float RockSpacing = 14f;
        const float CliffSpacing = 8f;
        const float FlowerSpacing = 7f;
        const float GrassSpacing = 6f;
        const float DeadfallSpacing = 11f;
        // How far a stone can roll from the cliff it fell off.
        const float ScreeReach = 16f;
        const float EdgeMargin = 4f;
        // How much each kind of plant gives in the wind, against a tree.
        // How much lighter the faces that look up are, on plants and on rock.
        const float PlantFacing = 0.18f;
        const float RockFacing = 0.6f;
        // Rock starts from the dark of its colour, so that its sides stay cool under the pale tops.
        const float RockShade = 0.35f;

        const float TreeSupple = 1f;
        const float DeadwoodSupple = 0.35f;
        const float BushSupple = 1.6f;
        const float ReedSupple = 2.5f;
        const float GrassSupple = 4f;
        // Trees thin out towards this share of the way up the mountain and stop there.
        const float TreeLine = 0.72f;
        // Above this share of the way up, pines carry snow and rocks keep it on their tops.
        const float SnowLine = 0.62f;
        const float SteepestTreeSlope = 0.82f;
        // Ground whose slope faces less upward than this is a cliff, and gets blocks of rock.
        const float CliffSlope = 0.74f;

        /// <param name="kit">The models to dress the land with. May be null.</param>
        /// <param name="area">The piece of land to dress, in metres across the ground.</param>
        /// <param name="isCleared">Whether a place has been cleared, by a trail for instance: nothing stands there.</param>
        public static Mesh Build(MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var mesh = new LowPolyMeshBuilder();
            PlantTrees(mesh, shape, kit, seed, area, isCleared);
            ScatterRocks(mesh, shape, kit, seed, area, isCleared);
            ScatterFlowers(mesh, shape, seed, area, isCleared);
            if (kit != null)
            {
                PlantBushes(mesh, shape, kit, seed, area, isCleared);
                StackCliffs(mesh, shape, kit, seed, area, isCleared);
                LineStream(mesh, shape, kit, seed, area, isCleared);
                RingLake(mesh, shape, kit, seed, area, isCleared);
                SpillScree(mesh, shape, kit, seed, area, isCleared);
                PlantReeds(mesh, shape, kit, seed, area, isCleared);
                DropDeadfall(mesh, shape, kit, seed, area, isCleared);
                TuftMeadows(mesh, shape, kit, seed, area, isCleared);
            }

            return mesh.ToMesh("Scenery");
        }

        static void PlantTrees(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            float reach = shape.HalfSize - EdgeMargin;
            float loneTrees = 0.015f + 0.03f * shape.Settings.Forest;
            for (int j = Mathf.CeilToInt(area.yMin / TreeSpacing); j * TreeSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / TreeSpacing); i * TreeSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 1));
                    float x = (i + (float)dice.NextDouble()) * TreeSpacing;
                    float z = (j + (float)dice.NextDouble()) * TreeSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    float kind = (float)dice.NextDouble();
                    float size = (float)dice.NextDouble();
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float shade = Range(dice, 0.1f, 0.6f);

                    float height = shape.Height(x, z);
                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    if (height < MountainShape.WaterLevel + 1.5f || shape.IsKeptOpen(x, z) || isCleared(x, z)) continue;

                    // Thick in the woods, with the odd lone tree in the meadows.
                    float chance = Mathf.Max(loneTrees, shape.Woodland(x, z)) * Mathf.Clamp01((TreeLine - altitude) * 6f);
                    if (luck > chance) continue;
                    if (shape.Normal(x, z).y < SteepestTreeSlope) continue;

                    var foot = new Vector3(x, height - 0.2f, z);
                    // Pines nearly everywhere, and nothing else higher up.
                    bool pine = kind < Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(altitude * 2.5f));
                    string family = !pine ? SceneryKit.Broadleaf
                        : kind < 0.012f ? SceneryKit.Deadwood
                        : altitude > SnowLine + 0.1f * (size - 0.5f) ? SceneryKit.SnowyPine
                        : SceneryKit.Pine;
                    if (TryPick(kit, family, dice, out SceneryModel model) || (pine && TryPick(kit, SceneryKit.Pine, dice, out model)))
                    {
                        // The models are life-size: a little taller or shorter, and never two the same green.
                        Stamp(mesh, model, foot, Mathf.Lerp(0.82f, 1.18f, size), turn, shade * 0.6f, dice, risingTone: 0.45f,
                            supple: family == SceneryKit.Deadwood ? DeadwoodSupple : TreeSupple);
                    }
                    else if (pine) Pine(mesh, dice, foot, Mathf.Lerp(1f, 1.7f, size), turn, shade);
                    else Broadleaf(mesh, dice, foot, Mathf.Lerp(1f, 1.7f, size), turn, shade);
                }
            }
        }

        /// <summary>Bushes along the edge of the woods and here and there in the meadows; dwarf pines higher up.</summary>
        static void PlantBushes(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            IReadOnlyList<SceneryModel> bushes = kit.Family(SceneryKit.Bush);
            if (bushes.Count == 0) return;

            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / BushSpacing); j * BushSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / BushSpacing); i * BushSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 7));
                    float x = (i + (float)dice.NextDouble()) * BushSpacing;
                    float z = (j + (float)dice.NextDouble()) * BushSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    float size = Range(dice, 0.8f, 1.5f);
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float shade = Range(dice, 0.1f, 0.7f);
                    // Out of luck wherever it stands: no need to look at the land.
                    if (luck > 0.435f) continue;

                    float height = shape.Height(x, z);
                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    if (height < MountainShape.WaterLevel + 1f || altitude > TreeLine + 0.08f || shape.IsKeptOpen(x, z) || isCleared(x, z)) continue;

                    // Thickest where the woods give way to the meadow.
                    float woodland = shape.Woodland(x, z);
                    float edge = woodland * (1f - woodland) * 4f;
                    if (luck > 0.035f + 0.3f * edge + 0.1f * Mathf.Clamp01((altitude - 0.5f) * 5f)) continue;
                    if (shape.Normal(x, z).y < SteepestTreeSlope) continue;

                    // The dark dwarf pine keeps to the heights, the green bush to the valley.
                    SceneryModel bush = bushes[altitude > 0.5f ? bushes.Count - 1 : 0];
                    Stamp(mesh, bush, new Vector3(x, height - 0.1f, z), size, turn, shade, dice, risingTone: 0.25f, supple: BushSupple);
                }
            }
        }

        static void ScatterRocks(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / RockSpacing); j * RockSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / RockSpacing); i * RockSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 2));
                    float x = (i + (float)dice.NextDouble()) * RockSpacing;
                    float z = (j + (float)dice.NextDouble()) * RockSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    float kind = (float)dice.NextDouble();
                    float radius = Range(dice, 1.2f, 3.2f);
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float shade = Range(dice, 0.2f, 0.8f);

                    float height = shape.Height(x, z);
                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    if (height < MountainShape.WaterLevel + 0.3f || shape.IsKeptOpen(x, z) || isCleared(x, z)) continue;

                    // Boulders gather on steep ground, and grow into blocks towards the top of the mountain.
                    float steepness = 1f - shape.Normal(x, z).y;
                    float heights = Mathf.Clamp01((altitude - 0.62f) * 4f);
                    float chance = 0.02f + steepness * 0.9f + 0.7f * heights;
                    if (luck > chance) continue;

                    radius *= 1f + 1.6f * heights + 1.2f * Mathf.Clamp01(steepness * 2.5f);
                    // Spires and blocks crown the summit; rounder boulders lie about lower down.
                    string family = heights > 0.5f ? (kind < 0.12f ? SceneryKit.Spire : SceneryKit.Block)
                        : steepness > 0.2f ? SceneryKit.Block
                        : SceneryKit.Boulder;
                    if (TryPick(kit, family, dice, out SceneryModel model))
                    {
                        Stamp(mesh, model, Seat(shape, x, z, height, radius), radius, turn, shade * RockShade, dice, risingTone: 0.1f, facing: RockFacing, snowy: altitude > SnowLine + 0.2f);
                    }
                    else
                    {
                        Blob(mesh, dice, new Vector3(x, height - radius * 0.3f, z), radius, radius * 1.25f, 5, turn, Swatch.Rock, shade, 0.35f);
                    }
                }
            }
        }

        /// <summary>Blocks of rock along the cliffs, lying across the slope, so a rock face is built of blocks rather than painted grey.</summary>
        static void StackCliffs(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            if (kit.Family(SceneryKit.Block).Count == 0) return;

            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / CliffSpacing); j * CliffSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / CliffSpacing); i * CliffSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 4));
                    float x = (i + (float)dice.NextDouble()) * CliffSpacing;
                    float z = (j + (float)dice.NextDouble()) * CliffSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    float size = Range(dice, 2.6f, 5.2f);
                    float skew = Range(dice, -0.35f, 0.35f);
                    float shade = Range(dice, 0.15f, 0.75f);

                    float height = shape.Height(x, z);
                    if (height < MountainShape.WaterLevel + 0.5f || isCleared(x, z)) continue;

                    // A quick look first: most of the land is nowhere near steep enough.
                    const float Reach = 3f;
                    float rise = Mathf.Abs(shape.Height(x + Reach, z) - height) + Mathf.Abs(shape.Height(x, z + Reach) - height);
                    if (rise < 0.45f * Reach) continue;

                    Vector3 normal = shape.Normal(x, z);
                    if (normal.y > CliffSlope) continue;
                    // The steeper the face, the more of it is blocks.
                    if (luck > 0.45f + 1.6f * (CliffSlope - normal.y)) continue;

                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    TryPick(kit, SceneryKit.Block, dice, out SceneryModel block);
                    // A block's long side follows the rock band, across the slope.
                    float turn = Mathf.Atan2(normal.x, -normal.z) + skew;
                    Stamp(mesh, block, Seat(shape, x, z, height, size), size, turn, shade * RockShade, dice, risingTone: 0.1f, facing: RockFacing, snowy: altitude > SnowLine + 0.2f);
                }
            }
        }

        /// <summary>Stones along the stream's banks, and blocks on either side of its falls.</summary>
        static void LineStream(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            IReadOnlyList<Vector3> stream = shape.Stream;
            for (int point = 1; point < stream.Count - 1; point++)
            {
                Vector3 centre = stream[point];
                Vector3 ahead = stream[point + 1] - stream[point - 1];
                var along = new Vector2(ahead.x, ahead.z);
                bool falling = -ahead.y > 0.4f * along.magnitude;
                var across = new Vector3(-ahead.z, 0f, ahead.x).normalized;
                float halfWidth = WaterMesh.HalfWidth(point / (float)(stream.Count - 1), falling);

                for (int bank = -1; bank <= 1; bank += 2)
                {
                    dice.Cast(Dice(seed, point, bank, 5));
                    float luck = (float)dice.NextDouble();
                    float radius = falling ? Range(dice, 2.2f, 4.2f) : Range(dice, 1f, 2.3f);
                    float offset = halfWidth + radius * Range(dice, -0.1f, 0.9f);
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float shade = Range(dice, 0.2f, 0.8f);
                    if (luck > (falling ? 0.9f : 0.3f)) continue;

                    float x = centre.x + across.x * offset * bank;
                    float z = centre.z + across.z * offset * bank;
                    if (!area.Contains(new Vector2(x, z)) || !shape.Contains(x, z) || isCleared(x, z)) continue;

                    float height = shape.Height(x, z);
                    if (height < MountainShape.WaterLevel + 0.6f) continue;

                    if (TryPick(kit, falling ? SceneryKit.Block : SceneryKit.Boulder, dice, out SceneryModel rock))
                    {
                        Stamp(mesh, rock, Seat(shape, x, z, height, radius), radius, turn, shade * RockShade, dice, risingTone: 0.1f, facing: RockFacing);
                    }
                }
            }
        }

        /// <summary>Slabs and boulders around the lake, some with their feet in the water.</summary>
        static void RingLake(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            if (!shape.HasLake) return;

            const float Spacing = 7f;
            Vector3 lake = shape.Lake;
            float reach = shape.LakeReach;
            int stones = Mathf.RoundToInt(Mathf.PI * 2f * reach * 0.6f / Spacing);
            for (int stone = 0; stone < stones; stone++)
            {
                dice.Cast(Dice(seed, stone, 0, 6));
                float bearing = (stone + (float)dice.NextDouble()) * Mathf.PI * 2f / stones;
                float luck = (float)dice.NextDouble();
                float kind = (float)dice.NextDouble();
                float radius = Range(dice, 1.1f, 2.8f);
                float inland = Range(dice, -1.2f, 3f);
                float turn = Range(dice, 0f, Mathf.PI * 2f);
                float shade = Range(dice, 0.25f, 0.85f);
                // Stones come in bunches, with open shore between them.
                if (luck > 0.25f + 0.6f * Mathf.Clamp01(shape.Tone(lake.x + 300f * Mathf.Cos(bearing), lake.z + 300f * Mathf.Sin(bearing)) * 2f - 0.7f)) continue;

                var heading = new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing));
                if (!TryFindShore(shape, heading, out float shore)) continue;

                float x = lake.x + heading.x * (shore + inland);
                float z = lake.z + heading.z * (shore + inland);
                if (!area.Contains(new Vector2(x, z)) || !shape.Contains(x, z) || isCleared(x, z) || shape.IsStreamBed(x, z)) continue;

                if (TryPick(kit, kind < 0.45f ? SceneryKit.Slab : SceneryKit.Boulder, dice, out SceneryModel rock))
                {
                    Stamp(mesh, rock, new Vector3(x, Mathf.Max(shape.Height(x, z), MountainShape.WaterLevel - 0.3f), z), radius, turn, shade * RockShade, dice, risingTone: 0.1f, facing: RockFacing);
                }
            }
        }

        /// <summary>How far out from the middle of the lake, the way of a heading, the ground comes out of the water.</summary>
        static bool TryFindShore(MountainShape shape, Vector3 heading, out float shore)
        {
            Vector3 lake = shape.Lake;
            float reach = shape.LakeReach;
            for (shore = reach * 0.2f; shore < reach; shore += 1.5f)
            {
                if (shape.Height(lake.x + heading.x * shore, lake.z + heading.z * shore) >= MountainShape.WaterLevel) return true;
            }

            return false;
        }

        /// <summary>Scree: the stones that have come off a cliff lie where the slope eases below it.</summary>
        static void SpillScree(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            if (kit.Family(SceneryKit.Boulder).Count == 0) return;

            const float Stride = 2f;
            // Cliffs just outside this piece of land drop their stones into it.
            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt((area.yMin - ScreeReach) / CliffSpacing); j * CliffSpacing < area.yMax + ScreeReach; j++)
            {
                for (int i = Mathf.CeilToInt((area.xMin - ScreeReach) / CliffSpacing); i * CliffSpacing < area.xMax + ScreeReach; i++)
                {
                    dice.Cast(Dice(seed, i, j, 8));
                    float x = (i + (float)dice.NextDouble()) * CliffSpacing;
                    float z = (j + (float)dice.NextDouble()) * CliffSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;
                    if (dice.NextDouble() > 0.4f) continue;

                    // The same quick look as for the cliffs' blocks: most of the land is nowhere near steep enough.
                    const float Reach = 3f;
                    float height = shape.Height(x, z);
                    float rise = Mathf.Abs(shape.Height(x + Reach, z) - height) + Mathf.Abs(shape.Height(x, z + Reach) - height);
                    if (rise < 0.45f * Reach) continue;

                    Vector3 normal = shape.Normal(x, z);
                    if (normal.y > CliffSlope) continue;

                    // Down the slope from the cliff to where a stone would come to rest.
                    bool rests = false;
                    for (float rolled = 0f; rolled < ScreeReach && !rests; rolled += Stride)
                    {
                        var downhill = new Vector2(normal.x, normal.z);
                        if (downhill.sqrMagnitude < 1e-6f) break;

                        downhill = downhill.normalized * Stride;
                        x += downhill.x;
                        z += downhill.y;
                        if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) break;

                        normal = shape.Normal(x, z);
                        rests = normal.y > SteepestTreeSlope;
                    }

                    if (!rests) continue;

                    int stones = 1 + dice.Next(3);
                    for (int stone = 0; stone < stones; stone++)
                    {
                        float sx = x + Range(dice, -3.5f, 3.5f);
                        float sz = z + Range(dice, -3.5f, 3.5f);
                        float radius = Range(dice, 0.35f, 1.15f);
                        float turn = Range(dice, 0f, Mathf.PI * 2f);
                        float shade = Range(dice, 0.2f, 0.8f);
                        TryPick(kit, SceneryKit.Boulder, dice, out SceneryModel rock);
                        if (!area.Contains(new Vector2(sx, sz)) || Mathf.Abs(sx) > reach || Mathf.Abs(sz) > reach) continue;
                        if (shape.IsKeptOpen(sx, sz) || isCleared(sx, sz)) continue;

                        float ground = shape.Height(sx, sz);
                        if (ground < MountainShape.WaterLevel + 0.6f) continue;

                        float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, ground);
                        Stamp(mesh, rock, Seat(shape, sx, sz, ground, radius), radius, turn, shade * RockShade, dice, risingTone: 0.1f, facing: RockFacing, snowy: altitude > SnowLine + 0.2f);
                    }
                }
            }
        }

        /// <summary>Reeds in bunches along the lake's shore, their feet in the water.</summary>
        static void PlantReeds(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            if (!shape.HasLake || kit.Family(SceneryKit.Reed).Count == 0) return;

            const float Spacing = 1.1f;
            Vector3 lake = shape.Lake;
            int clumps = Mathf.RoundToInt(Mathf.PI * 2f * shape.LakeReach * 0.6f / Spacing);
            for (int clump = 0; clump < clumps; clump++)
            {
                dice.Cast(Dice(seed, clump, 0, 9));
                float bearing = (clump + (float)dice.NextDouble()) * Mathf.PI * 2f / clumps;
                float luck = (float)dice.NextDouble();
                float size = Range(dice, 1.3f, 2f);
                float inland = Range(dice, -2.6f, -0.2f);
                float turn = Range(dice, 0f, Mathf.PI * 2f);
                float shade = Range(dice, 0.05f, 0.45f);
                TryPick(kit, SceneryKit.Reed, dice, out SceneryModel reed);
                // Reed beds take a stretch of shore and leave the next one open.
                if (luck > Mathf.Clamp01(shape.Tone(lake.x + 420f * Mathf.Cos(bearing), lake.z + 420f * Mathf.Sin(bearing)) * 4f - 1.4f)) continue;

                var heading = new Vector3(Mathf.Cos(bearing), 0f, Mathf.Sin(bearing));
                if (!TryFindShore(shape, heading, out float shore)) continue;

                float x = lake.x + heading.x * (shore + inland);
                float z = lake.z + heading.z * (shore + inland);
                if (!area.Contains(new Vector2(x, z)) || !shape.Contains(x, z) || isCleared(x, z) || shape.IsStreamBed(x, z)) continue;

                // Knee-deep at most: reeds do not grow out of deep water.
                float height = shape.Height(x, z);
                if (height < MountainShape.WaterLevel - 1f || height > MountainShape.WaterLevel + 0.3f) continue;

                Stamp(mesh, reed, new Vector3(x, height, z), size, turn, shade, dice, risingTone: 0.3f, supple: ReedSupple);
            }
        }

        /// <summary>Stumps and fallen trunks on the floor of the woods.</summary>
        static void DropDeadfall(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / DeadfallSpacing); j * DeadfallSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / DeadfallSpacing); i * DeadfallSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 10));
                    float x = (i + (float)dice.NextDouble()) * DeadfallSpacing;
                    float z = (j + (float)dice.NextDouble()) * DeadfallSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    float kind = (float)dice.NextDouble();
                    float size = Range(dice, 0.85f, 1.25f);
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float skew = Range(dice, -0.3f, 0.3f);
                    float shade = Range(dice, 0.15f, 0.6f);
                    // Out of luck wherever it lies: no need to look at the land.
                    if (luck > 0.22f) continue;
                    if (luck > 0.22f * shape.Woodland(x, z)) continue;

                    float height = shape.Height(x, z);
                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    if (height < MountainShape.WaterLevel + 1.5f || altitude > TreeLine || shape.IsKeptOpen(x, z) || isCleared(x, z)) continue;

                    Vector3 normal = shape.Normal(x, z);
                    if (normal.y < SteepestTreeSlope) continue;

                    bool lying = kind > 0.55f && normal.y > 0.9f;
                    if (!TryPick(kit, lying ? SceneryKit.Log : SceneryKit.Stump, dice, out SceneryModel model)) continue;

                    if (!lying)
                    {
                        Stamp(mesh, model, new Vector3(x, height - 0.1f, z), size, turn, shade, dice, risingTone: 0.15f);
                        continue;
                    }

                    // A trunk comes to rest across the slope, and only where its whole length finds ground to lie on.
                    turn = Mathf.Atan2(normal.x, -normal.z) + skew;
                    var along = new Vector2(Mathf.Cos(turn), Mathf.Sin(turn)) * (model.Radius * size);
                    float lowest = height;
                    bool rests = true;
                    for (int step = -2; step <= 2 && rests; step++)
                    {
                        float lx = x + along.x * step * 0.5f;
                        float lz = z + along.y * step * 0.5f;
                        rests = shape.Contains(lx, lz) && !isCleared(lx, lz) && !shape.IsKeptOpen(lx, lz);
                        if (rests) lowest = Mathf.Min(lowest, shape.Height(lx, lz));
                    }

                    if (!rests || height - lowest > 0.45f) continue;

                    Stamp(mesh, model, new Vector3(x, lowest, z), size, turn, shade, dice, risingTone: 0.15f);
                }
            }
        }

        /// <summary>Tufts of grass in the meadows, thick in places and thin in others, a few of them in flower.</summary>
        static void TuftMeadows(LowPolyMeshBuilder mesh, MountainShape shape, SceneryKit kit, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            if (kit.Family(SceneryKit.Grass).Count == 0) return;

            const float Thickest = 0.6f;
            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / GrassSpacing); j * GrassSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / GrassSpacing); i * GrassSpacing < area.xMax; i++)
                {
                    dice.Cast(Dice(seed, i, j, 11));
                    float x = (i + (float)dice.NextDouble()) * GrassSpacing;
                    float z = (j + (float)dice.NextDouble()) * GrassSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    float luck = (float)dice.NextDouble();
                    // Drawn larger than life, like the flowers: a tuft has to be seen from the sky.
                    float size = Range(dice, 2f, 3.2f);
                    float turn = Range(dice, 0f, Mathf.PI * 2f);
                    float shade = Range(dice, 0f, 0.3f);
                    TryPick(kit, SceneryKit.Grass, dice, out SceneryModel tuft);
                    // Out of luck wherever it grows: no need to look at the land.
                    if (luck > Thickest) continue;

                    // Long grass comes in swathes a few dozen metres across, with the odd tuft between them.
                    float swathe = shape.Tone(x * 2.3f + 150f, z * 2.3f - 620f);
                    if (luck > 0.03f + (Thickest - 0.03f) * Mathf.Clamp01((swathe - 0.5f) * 5f)) continue;
                    if (shape.Woodland(x, z) > 0.35f) continue;

                    float height = shape.Height(x, z);
                    float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                    if (height < MountainShape.WaterLevel + 0.4f || altitude > TreeLine || shape.IsStreamBed(x, z) || isCleared(x, z)) continue;
                    if (shape.Normal(x, z).y < SteepestTreeSlope) continue;

                    Stamp(mesh, tuft, new Vector3(x, height, z), size, turn, shade, dice, risingTone: 0.4f, supple: GrassSupple);
                }
            }
        }

        /// <summary>
        /// Where a rock's foot goes for it to sit in the slope rather than hang over it: level
        /// with the ground under its downhill side.
        /// </summary>
        static Vector3 Seat(MountainShape shape, float x, float z, float height, float scale)
        {
            Vector3 normal = shape.Normal(x, z);
            var downhill = new Vector2(normal.x, normal.z);
            if (downhill.sqrMagnitude < 1e-6f) return new Vector3(x, height, z);

            downhill = downhill.normalized * (0.7f * scale);
            float below = shape.Contains(x + downhill.x, z + downhill.y) ? shape.Height(x + downhill.x, z + downhill.y) : height;
            return new Vector3(x, Mathf.Min(height, below), z);
        }

        /// <summary>One of a family's models, the dice's choice. False when there is no kit, or none of that family in it.</summary>
        static bool TryPick(SceneryKit kit, string family, Die dice, out SceneryModel model)
        {
            model = null;
            if (kit == null) return false;

            IReadOnlyList<SceneryModel> members = kit.Family(family);
            if (members.Count == 0) return false;

            model = members[dice.Next(members.Count)];
            return true;
        }

        /// <summary>
        /// Stands a model of the kit on the ground, sized and turned. Each face takes a tone
        /// of its swatch: lighter where it looks up and, by the rising tone, lighter towards
        /// the model's top, the way a tree's crown catches more light than its skirt.
        /// </summary>
        /// <param name="snowy">Snow lies on the faces of rock that look up.</param>
        /// <param name="supple">
        /// How much the model gives in the wind: 0 for what stands still, 1 for a tree, more
        /// for grass. The land's shader reads it in each corner's note.
        /// </param>
        /// <param name="facing">
        /// How much lighter a face that looks straight up is than one that stands upright.
        /// Rock takes a lot of it: pale, warm tops over cool, dark sides.
        /// </param>
        static void Stamp(LowPolyMeshBuilder mesh, SceneryModel model, Vector3 foot, float scale, float turn, float shade, Die dice,
            float risingTone, bool snowy = false, float supple = 0f, float facing = PlantFacing)
        {
            float cos = Mathf.Cos(turn) * scale;
            float sin = Mathf.Sin(turn) * scale;
            // No two plants sway in step: each takes its beat from where it stands.
            float beat = Mathf.Repeat(foot.x * 0.137f + foot.z * 0.291f, 1f);
            float standing = Mathf.Max(model.Height, 0.01f);
            Vector3[] corners = model.Corners;
            Swatch[] faces = model.Faces;
            float[] ups = model.Ups;
            float[] rises = model.Rises;
            for (int face = 0; face < faces.Length; face++)
            {
                Vector3 a = Place(corners[face * 3]);
                Vector3 b = Place(corners[face * 3 + 1]);
                Vector3 c = Place(corners[face * 3 + 2]);
                float up = ups[face];

                Swatch swatch = faces[face];
                float tone = shade + risingTone * rises[face] + facing * up + Range(dice, -0.07f, 0.07f);
                if (snowy && swatch == Swatch.Rock && up > 0.72f)
                {
                    swatch = Swatch.Snow;
                    tone = 0.5f + 0.5f * (float)dice.NextDouble();
                }

                Vector2 uv = PaletteAtlas.Uv(swatch, tone);
                if (supple > 0f) mesh.Triangle(a, b, c, uv, Give(corners[face * 3]), Give(corners[face * 3 + 1]), Give(corners[face * 3 + 2]));
                else mesh.Triangle(a, b, c, uv);
            }

            // A plant is held by its foot and bends more and more towards its top.
            Vector4 Give(Vector3 corner)
            {
                float rise = Mathf.Clamp01(corner.y / standing);
                return new Vector4(supple * rise * rise, beat, standing * scale, 0f);
            }

            Vector3 Place(Vector3 corner) => new(foot.x + corner.x * cos - corner.z * sin, foot.y + corner.y * scale, foot.z + corner.x * sin + corner.z * cos);
        }

        /// <summary>Patches of small flowers in the open meadows, pale ones here, pink ones there.</summary>
        static void ScatterFlowers(LowPolyMeshBuilder mesh, MountainShape shape, int seed, Rect area, System.Func<float, float, bool> isCleared)
        {
            var dice = new Die();
            float reach = shape.HalfSize - EdgeMargin;
            for (int j = Mathf.CeilToInt(area.yMin / FlowerSpacing); j * FlowerSpacing < area.yMax; j++)
            {
                for (int i = Mathf.CeilToInt(area.xMin / FlowerSpacing); i * FlowerSpacing < area.xMax; i++)
                {
                    float x = (i + 0.5f) * FlowerSpacing;
                    float z = (j + 0.5f) * FlowerSpacing;
                    if (Mathf.Abs(x) > reach || Mathf.Abs(z) > reach) continue;

                    // Flowers come in patches a few dozen metres across.
                    float patch = shape.Tone(x * 3.1f + 400f, z * 3.1f - 250f);
                    if (patch < 0.6f || shape.Woodland(x, z) > 0.1f) continue;

                    dice.Cast(Dice(seed, i, j, 3));
                    if (dice.NextDouble() > (patch - 0.6f) * 5f) continue;

                    Swatch swatch = shape.Tone(x * 1.3f - 900f, z * 1.3f + 700f) > 0.5f ? Swatch.Blossom : Swatch.Heather;
                    for (int flower = 0; flower < 4; flower++)
                    {
                        float fx = x + Range(dice, -0.5f, 0.5f) * FlowerSpacing;
                        float fz = z + Range(dice, -0.5f, 0.5f) * FlowerSpacing;
                        float size = Range(dice, 0.3f, 0.55f);
                        float turn = Range(dice, 0f, Mathf.PI * 2f);
                        float shade = (float)dice.NextDouble();

                        float height = shape.Height(fx, fz);
                        float altitude = Mathf.InverseLerp(MountainShape.GroundLevel, shape.PeakHeight, height);
                        if (height < MountainShape.WaterLevel + 1.5f || altitude > TreeLine || shape.IsStreamBed(fx, fz) || isCleared(fx, fz)) continue;
                        if (shape.Normal(fx, fz).y < SteepestTreeSlope) continue;

                        var foot = new Vector3(fx, height - 0.05f, fz);
                        Cone(mesh, dice, foot, foot + Vector3.up * (size * 1.5f), size, 4, turn, swatch, shade);
                    }
                }
            }
        }

        /// <summary>The seed of one grid cell's dice. Cells next to each other get unrelated dice.</summary>
        static int Dice(int seed, int i, int j, int kind)
        {
            unchecked
            {
                int hash = seed * 73856093 ^ i * 19349663 ^ j * 83492791 ^ kind * 2654435;
                hash ^= hash >> 13;
                hash *= 1274126177;
                return hash ^ (hash >> 16);
            }
        }

        /// <summary>A trunk and four stacked cones, tall and narrow, each tier a little lighter than the one below.</summary>
        static void Pine(LowPolyMeshBuilder mesh, Die random, Vector3 foot, float scale, float turn, float shade)
        {
            Trunk(mesh, foot, 0.3f * scale, 1.8f * scale, turn);
            for (int tier = 0; tier < 4; tier++)
            {
                Vector3 centre = foot + Vector3.up * ((1.2f + tier * 1.75f) * scale);
                float radius = (2.15f - tier * 0.45f) * scale;
                Vector3 apex = centre + Vector3.up * (3.1f * scale);
                Cone(mesh, random, centre, apex, radius, 6, turn + tier * 0.6f, Swatch.Pine, shade + tier * 0.12f);
            }
        }

        /// <summary>A trunk and a rounded crown.</summary>
        static void Broadleaf(LowPolyMeshBuilder mesh, Die random, Vector3 foot, float scale, float turn, float shade)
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

        static void Cone(LowPolyMeshBuilder mesh, Die random, Vector3 centre, Vector3 apex, float radius, int sides, float turn, Swatch swatch, float shade)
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
        static void Blob(LowPolyMeshBuilder mesh, Die random, Vector3 foot, float radius, float height, int sides,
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

        static float Range(Die random, float min, float max) => min + (max - min) * (float)random.NextDouble();

        /// <summary>
        /// The dice of one thing on the land. Cast with that thing's own seed, it always rolls
        /// the same numbers; one die serves a whole pass, cast again for each place.
        /// </summary>
        sealed class Die
        {
            uint state;

            public void Cast(int seed)
            {
                // Never zero, and a few rolls to get going: seeds that are close give unrelated runs.
                state = unchecked((uint)seed) | 1u;
                Roll();
                Roll();
            }

            /// <summary>A number from 0 up to, not including, 1.</summary>
            public double NextDouble() => (Roll() >> 8) * (1.0 / 16777216.0);

            /// <summary>A whole number from 0 up to, not including, a count.</summary>
            public int Next(int count) => (int)(NextDouble() * count);

            uint Roll()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }
        }
    }
}
