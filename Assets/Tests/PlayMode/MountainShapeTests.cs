using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Makes mountains from many seeds and settings and checks what every one of them owes the
    /// player: the summits and the water asked for, level ground for the base station, and an
    /// open slope from the main summit down to it.
    /// </summary>
    public sealed class MountainShapeTests
    {
        const float Size = 1000f;

        static readonly int[] Seeds = { 1, 2, 3, 4, 5, 6 };
        static readonly float[] Reliefs = { 0f, 0.5f, 1f };
        static readonly WaterFeatures[] Waters = { WaterFeatures.None, WaterFeatures.Lake, WaterFeatures.LakeAndStream };

        static MountainSettings Settings(int summits, float relief, WaterFeatures water, float forest = 0.5f)
        {
            return new MountainSettings { Summits = summits, Relief = relief, Forest = forest, Water = water };
        }

        [Test]
        public void Makes_the_same_mountain_from_the_same_seed_and_settings()
        {
            MountainShape first = MountainShape.Generate(Size, 12, MountainSettings.Default);
            MountainShape again = MountainShape.Generate(Size, 12, MountainSettings.Default);
            MountainShape other = MountainShape.Generate(Size, 13, MountainSettings.Default);

            Assert.That(again.Summit, Is.EqualTo(first.Summit));
            Assert.That(again.BaseStation, Is.EqualTo(first.BaseStation));
            Assert.That(other.Summit, Is.Not.EqualTo(first.Summit), "another seed, another mountain");
            for (float spot = -450f; spot <= 450f; spot += 90f)
            {
                Assert.That(again.Height(spot, -spot * 0.6f), Is.EqualTo(first.Height(spot, -spot * 0.6f)));
            }
        }

        [Test]
        public void Finds_a_playable_layout_whatever_the_seed_and_settings([ValueSource(nameof(Seeds))] int seed, [Values(1, 2, 3)] int summits)
        {
            foreach (float relief in Reliefs)
            {
                foreach (WaterFeatures water in Waters)
                {
                    MountainShape shape = MountainShape.Generate(Size, seed, Settings(summits, relief, water));
                    string which = $"seed {seed}, {summits} summits, relief {relief}, {water}";

                    Assert.That(shape.IsPlayable, Is.True, $"{which}: {shape.Shortcoming}");
                    Assert.That(shape.Draws, Is.LessThan(12), $"{which}: found without wearing the dice out");
                    Assert.That(shape.Summits, Has.Count.EqualTo(summits), which);
                    Assert.That(shape.HasLake, Is.EqualTo(water != WaterFeatures.None), which);
                    Assert.That(shape.Stream.Count > 0, Is.EqualTo(water == WaterFeatures.LakeAndStream), which);
                }
            }
        }

        [Test]
        public void Stands_its_summits_well_above_the_base_station([ValueSource(nameof(Seeds))] int seed)
        {
            MountainShape shape = MountainShape.Generate(Size, seed, Settings(3, 0.5f, WaterFeatures.None));

            Assert.That(shape.Crown.y, Is.GreaterThan(shape.Summit.y + 30f), "a crown of rock stands above the main summit");
            Assert.That(shape.Crown.y, Is.GreaterThan(shape.PeakHeight * 0.9f), "and is about the highest point of the land");
            Assert.That(Vector3.Distance(shape.Crown, shape.BaseStation), Is.GreaterThan(Vector3.Distance(shape.Summit, shape.BaseStation)), "behind the summit, out of the way down");
            for (int summit = 0; summit < shape.Summits.Count; summit++)
            {
                Vector3 top = shape.Summits[summit];
                Assert.That(shape.Contains(top.x, top.z), Is.True);
                Assert.That(top.y, Is.GreaterThan(shape.BaseStation.y + 60f), $"summit {summit} is worth the climb");
                for (int other = summit + 1; other < shape.Summits.Count; other++)
                {
                    Assert.That(Vector3.Distance(top, shape.Summits[other]), Is.GreaterThan(180f), "summits stand apart");
                }
            }
        }

        [Test]
        public void Keeps_level_dry_ground_for_the_base_station([ValueSource(nameof(Seeds))] int seed, [Values(0f, 1f)] float relief)
        {
            MountainShape shape = MountainShape.Generate(Size, seed, Settings(2, relief, WaterFeatures.LakeAndStream));
            Vector3 station = shape.BaseStation;

            Assert.That(station.y, Is.GreaterThan(MountainShape.WaterLevel + 2f));
            Assert.That(Mathf.Abs(station.x), Is.LessThan(shape.HalfSize - 60f), "well inside the land");
            Assert.That(Mathf.Abs(station.z), Is.LessThan(shape.HalfSize - 60f), "well inside the land");
            for (int bearing = 0; bearing < 360; bearing += 30)
            {
                Vector3 around = station + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * 35f;
                Assert.That(shape.Height(around.x, around.z), Is.EqualTo(station.y).Within(0.25f), "level all around");
                Assert.That(shape.IsKeptOpen(around.x, around.z), Is.True, "and clear of trees");
            }
        }

        [Test]
        public void Keeps_an_open_slope_from_the_main_summit_to_the_base_station([ValueSource(nameof(Seeds))] int seed, [Values(1, 3)] int summits, [Values(0f, 1f)] float relief)
        {
            MountainShape shape = MountainShape.Generate(Size, seed, Settings(summits, relief, WaterFeatures.LakeAndStream));

            Assert.That(Vector3.Distance(shape.OpenSlope[0], shape.Summit), Is.LessThan(0.01f), "starts at the main summit");
            Assert.That(Vector3.Distance(shape.OpenSlope[^1], shape.BaseStation), Is.LessThan(0.01f), "ends at the base station");
            Assert.That(shape.Summit.y - shape.BaseStation.y, Is.GreaterThan(100f), "a descent worth a lift");

            float lowest = shape.Summit.y;
            for (int point = 1; point < shape.OpenSlope.Count; point++)
            {
                Vector3 from = shape.OpenSlope[point - 1];
                Vector3 to = shape.OpenSlope[point];
                float run = Vector2.Distance(new Vector2(from.x, from.z), new Vector2(to.x, to.z));
                Assert.That(run, Is.LessThan(16f), "the line is followed step by step");
                Assert.That(Mathf.Abs(to.y - from.y) / run, Is.LessThan(0.85f), $"no cliff across the way, {point * 8} m down");
                Assert.That(to.y, Is.LessThan(lowest + 3.5f), $"no climb on the way, {point * 8} m down");
                Assert.That(to.y, Is.GreaterThan(MountainShape.WaterLevel + 1f), "no water on the way");
                lowest = Mathf.Min(lowest, to.y);
            }
        }

        [Test]
        public void Holds_its_lake_inside_the_land_and_runs_its_stream_down_into_it([ValueSource(nameof(Seeds))] int seed, [Values(1, 3)] int summits, [Values(0f, 1f)] float relief)
        {
            MountainShape shape = MountainShape.Generate(Size, seed, Settings(summits, relief, WaterFeatures.LakeAndStream));
            Vector3 lake = shape.Lake;

            Assert.That(shape.Height(lake.x, lake.z), Is.LessThan(MountainShape.WaterLevel - 1f), "the lake has depth");
            Assert.That(Mathf.Abs(lake.x) + shape.LakeReach, Is.LessThan(shape.HalfSize), "the lake stays inside the land");
            Assert.That(Mathf.Abs(lake.z) + shape.LakeReach, Is.LessThan(shape.HalfSize), "the lake stays inside the land");
            Assert.That(Vector3.Distance(lake, shape.BaseStation), Is.GreaterThan(shape.LakeReach + 80f), "the base station keeps its feet dry");
            for (int bearing = 0; bearing < 360; bearing += 20)
            {
                Vector3 shore = lake + Quaternion.Euler(0f, bearing, 0f) * Vector3.forward * (shape.LakeReach * 1.05f);
                Assert.That(shape.Height(shore.x, shore.z), Is.GreaterThan(MountainShape.WaterLevel), $"dry land all around the lake, bearing {bearing}");
            }

            Vector3 spring = shape.Stream[0];
            Vector3 mouth = shape.Stream[^1];
            Assert.That(spring.y, Is.GreaterThan(mouth.y + 25f), "the stream comes down the mountain");
            Assert.That(shape.Height(mouth.x, mouth.z), Is.LessThan(MountainShape.WaterLevel), "and ends in the lake");
            float lowest = spring.y;
            foreach (Vector3 point in shape.Stream)
            {
                Assert.That(point.y, Is.EqualTo(shape.Height(point.x, point.z)).Within(0.001f), "the stream runs on the ground");
                Assert.That(point.y, Is.LessThan(lowest + 1.6f), "water does not run uphill");
                Assert.That(shape.IsStreamBed(point.x, point.z), Is.True);
                lowest = Mathf.Min(lowest, point.y);
            }
        }

        [Test]
        public void Grows_higher_and_craggier_with_relief()
        {
            float gentleHeight = 0f, craggyHeight = 0f;
            int gentleCliffs = 0, craggyCliffs = 0;
            foreach (int seed in Seeds)
            {
                MountainShape gentle = MountainShape.Generate(Size, seed, Settings(2, 0f, WaterFeatures.None));
                MountainShape craggy = MountainShape.Generate(Size, seed, Settings(2, 1f, WaterFeatures.None));
                gentleHeight += gentle.PeakHeight;
                craggyHeight += craggy.PeakHeight;
                gentleCliffs += SteepPlaces(gentle);
                craggyCliffs += SteepPlaces(craggy);
            }

            Assert.That(craggyHeight, Is.GreaterThan(gentleHeight * 1.25f));
            Assert.That(craggyCliffs, Is.GreaterThan(gentleCliffs * 3 + 50), "cliffs come with relief");
        }

        [Test]
        public void Grows_more_woods_with_the_forest_setting()
        {
            MountainShape open = MountainShape.Generate(Size, 4, Settings(2, 0.5f, WaterFeatures.None, forest: 0f));
            MountainShape wooded = MountainShape.Generate(Size, 4, Settings(2, 0.5f, WaterFeatures.None, forest: 1f));

            Assert.That(wooded.Height(120f, -80f), Is.EqualTo(open.Height(120f, -80f)), "the forest setting leaves the land as it is");
            Assert.That(WoodedPlaces(wooded), Is.GreaterThan(WoodedPlaces(open) * 2 + 100));
        }

        static int SteepPlaces(MountainShape shape)
        {
            int steep = 0;
            for (float z = -shape.HalfSize + 12.5f; z < shape.HalfSize; z += 25f)
            {
                for (float x = -shape.HalfSize + 12.5f; x < shape.HalfSize; x += 25f)
                {
                    // Steeper than 45°.
                    if (shape.Normal(x, z).y < 0.7f) steep++;
                }
            }

            return steep;
        }

        static int WoodedPlaces(MountainShape shape)
        {
            int wooded = 0;
            for (float z = -shape.HalfSize + 12.5f; z < shape.HalfSize; z += 25f)
            {
                for (float x = -shape.HalfSize + 12.5f; x < shape.HalfSize; x += 25f)
                {
                    if (shape.Woodland(x, z) > 0.5f) wooded++;
                }
            }

            return wooded;
        }
    }
}
