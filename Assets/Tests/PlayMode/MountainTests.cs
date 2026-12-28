using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Makes mountains in the resort itself: the one a game starts on, the one a seed and
    /// settings ask for, and the one that takes the place of another.
    /// </summary>
    public sealed class MountainTests : InputTestFixture
    {
        const string Resort = "Resort";
        const float Size = 1000f;

        static MountainSettings Settings(float forest, WaterFeatures water)
        {
            return new MountainSettings { Summits = 2, Relief = 0.5f, Forest = forest, Water = water };
        }

        Mountain mountain;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            Assert.That(mountain, Is.Not.Null);
            yield return null;
        }

        public override void TearDown()
        {
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Starts_every_game_on_a_new_playable_mountain()
        {
            yield return LoadResort();
            int first = mountain.Seed;
            Assert.That(mountain.Shape.IsPlayable, Is.True);

            yield return LoadResort();

            Assert.That(mountain.Seed, Is.Not.EqualTo(first));
            Assert.That(mountain.Shape.IsPlayable, Is.True);
        }

        [UnityTest]
        public IEnumerator Builds_the_ground_the_woods_and_the_water_of_the_mountain_asked_for()
        {
            yield return LoadResort();

            mountain.Generate(21, Settings(1f, WaterFeatures.LakeAndStream));
            yield return null;
            MountainShape shape = mountain.Shape;
            Assert.That(mountain.Seed, Is.EqualTo(21));

            Bounds ground = GameObject.Find("Ground").GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(ground.size.x, Is.EqualTo(Size).Within(0.01f));
            Assert.That(ground.size.z, Is.EqualTo(Size).Within(0.01f));
            foreach (Vector3 landmark in new[] { shape.Summit, shape.BaseStation, shape.OpenSlope[shape.OpenSlope.Count / 2] })
            {
                Assert.That(mountain.TryGetGround(landmark.x, landmark.z, out Vector3 found), Is.True);
                Assert.That(found.y, Is.EqualTo(landmark.y).Within(2f), "the ground follows the shape, give or take a facet");
            }

            Mesh water = GameObject.Find("Water").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(water.bounds.Contains(shape.Lake), Is.True, "water over the lake");
            Vector3 spring = shape.Stream[0];
            Assert.That(water.bounds.max.y, Is.EqualTo(spring.y).Within(3f), "water all the way up to the stream's spring");
            Assert.That(mountain.TryPick(new Ray(shape.Lake + Vector3.up * 500f, Vector3.down), out _), Is.False, "the lake is no ground to build on");
            Vector3 ford = shape.Stream[shape.Stream.Count / 3];
            Assert.That(mountain.TryPick(new Ray(ford + Vector3.up * 500f, Vector3.down), out _), Is.False, "nor is the stream: a trail crosses it on a bridge");
            Assert.That(mountain.TryGetGround(ford.x, ford.z, out Vector3 bed), Is.True);
            Assert.That(mountain.IsUnderWater(bed, out float stream), Is.True);
            Assert.That(stream, Is.InRange(bed.y - 0.5f, bed.y + 2f), "the stream's water lies on its bed");
            Assert.That(mountain.IsUnderWater(shape.BaseStation, out _), Is.False, "the base station is dry");

            int woods = SceneryVertices();
            Assert.That(woods, Is.GreaterThan(0));

            mountain.Generate(21, Settings(0f, WaterFeatures.None));
            yield return null;

            Assert.That(GameObject.Find("Water").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Zero, "no water asked for, none made");
            Assert.That(SceneryVertices(), Is.LessThan(woods / 2), "far fewer trees on an open mountain");
        }

        [UnityTest]
        public IEnumerator Grows_reeds_in_the_shallows_of_the_lake()
        {
            yield return LoadResort();

            mountain.Generate(21, Settings(0.5f, WaterFeatures.Lake));
            yield return null;
            Assert.That(ReedCorners(), Is.GreaterThan(300), "reed beds along the shore, their feet in the water");

            mountain.Generate(21, Settings(0.5f, WaterFeatures.None));
            yield return null;
            Assert.That(ReedCorners(), Is.Zero, "no lake, no reeds");
        }

        [UnityTest]
        public IEnumerator Lays_still_water_in_the_lake_and_running_water_down_the_stream()
        {
            yield return LoadResort();

            mountain.Generate(21, Settings(0.5f, WaterFeatures.LakeAndStream));
            yield return null;
            MountainShape shape = mountain.Shape;

            Mesh water = GameObject.Find("Water").GetComponent<MeshFilter>().sharedMesh;
            Vector3[] corners = water.vertices;
            Vector2[] colours = water.uv;
            // What each face tells the water's material: its station down the stream, and whether it is still (0), running (1) or falling (2).
            var notes = new List<Vector4>();
            water.GetUVs(1, notes);
            Assert.That(notes.Count, Is.EqualTo(corners.Length));

            float foamRow = PaletteAtlas.Uv(Swatch.Foam, 0f).y;
            int still = 0;
            int foam = 0;
            int falling = 0;
            var levels = new SortedDictionary<int, float>();
            for (int corner = 0; corner < corners.Length; corner++)
            {
                if (notes[corner].w < 0.5f)
                {
                    still++;
                    if (Mathf.Approximately(colours[corner].y, foamRow)) foam++;
                    Assert.That(corners[corner].y, Is.EqualTo(MountainShape.WaterLevel).Within(0.001f), "the lake lies level");
                    Assert.That(Vector3.Distance(corners[corner], shape.Lake), Is.LessThan(shape.LakeReach * 1.5f), "and stays in its hollow");
                    continue;
                }

                if (notes[corner].w > 1.5f) falling++;
                int station = Mathf.RoundToInt(notes[corner].x);
                levels[station] = levels.TryGetValue(station, out float level) ? Mathf.Max(level, corners[corner].y) : corners[corner].y;
            }

            Assert.That(still, Is.GreaterThan(0));
            Assert.That(foam, Is.GreaterThan(0), "foam along the lake's shore");
            Assert.That(foam, Is.LessThan(still / 2), "and only along the shore");
            Assert.That(falling, Is.GreaterThan(0), "the stream falls from pool to pool");

            float above = float.MaxValue;
            foreach (float level in levels.Values)
            {
                Assert.That(level, Is.LessThanOrEqualTo(above + 0.001f), "the stream never climbs");
                above = level;
            }

            Assert.That(above, Is.LessThan(shape.Stream[0].y - 30f), "and comes a long way down");
        }

        [UnityTest]
        public IEnumerator Dresses_the_land_with_the_models_of_its_scenery_kit()
        {
            yield return LoadResort();

            SceneryKit kit = mountain.Kit;
            Assert.That(kit, Is.Not.Null);
            string[] families =
            {
                SceneryKit.Pine, SceneryKit.SnowyPine, SceneryKit.Broadleaf, SceneryKit.Bush, SceneryKit.Deadwood,
                SceneryKit.Boulder, SceneryKit.Block, SceneryKit.Spire, SceneryKit.Slab,
                SceneryKit.Grass, SceneryKit.Reed, SceneryKit.Stump, SceneryKit.Log,
            };
            foreach (string family in families) Assert.That(kit.Family(family), Is.Not.Empty, family);

            foreach (SceneryModel model in kit.Models)
            {
                Assert.That(model.Faces, Is.Not.Empty, model.Name);
                Assert.That(model.Corners.Length, Is.EqualTo(model.Faces.Length * 3), model.Name);
                Assert.That(model.Height, Is.GreaterThan(0.2f), model.Name);
                float buried = -model.Corners.Min(corner => corner.y);
                Assert.That(buried, Is.GreaterThan(0f), $"{model.Name} has its foot in the ground");
                Assert.That(model.Height, Is.GreaterThan(buried), $"{model.Name} stands the right way up, more of it above the ground than in it");
            }

            // A rugged mountain has more rock standing on it than a gentle one.
            mountain.Generate(TestMountain.Seed, new MountainSettings { Summits = 2, Relief = 0f, Forest = 0f, Water = WaterFeatures.None });
            yield return null;
            int gentle = StillVertices();
            mountain.Generate(TestMountain.Seed, new MountainSettings { Summits = 2, Relief = 1f, Forest = 0f, Water = WaterFeatures.None });
            yield return null;
            Assert.That(StillVertices(), Is.GreaterThan(gentle * 5 / 4), "blocks of rock along the cliffs");
        }

        [UnityTest]
        public IEnumerator Clears_what_was_built_when_another_mountain_takes_its_place()
        {
            yield return LoadResort();
            TestMountain.StartGameOn(mountain);
            var network = Object.FindAnyObjectByType<TrailNetwork>();
            var riders = Object.FindAnyObjectByType<Riders>();
            Camera cam = Camera.main;
            MountainShape before = mountain.Shape;
            Vector3 station = before.BaseStation;
            Assert.That(network.Build(new[] { station + new Vector3(-20f, 0f, -8f), station + new Vector3(20f, 0f, 8f) }), Is.Not.Null);
            Assert.That(riders.All, Has.Count.EqualTo(1));
            yield return null;

            mountain.Generate(TestMountain.Seed + 1, before.Settings);
            yield return null;

            Assert.That(mountain.Shape, Is.Not.SameAs(before));
            Assert.That(mountain.Shape.Settings, Is.EqualTo(before.Settings), "the same settings, another draw");
            Assert.That(network.Trails, Is.Empty, "the trails went with the old mountain");
            Assert.That(riders.All, Is.Empty, "and their riders too");
            Assert.That(GameObject.Find("Trail 1"), Is.Null);
            Assert.That(Object.FindObjectsByType<Rider>(), Is.Empty);
            Assert.That(mountain.IsCleared(station.x, station.z), Is.False, "no clearing is left over");

            foreach (Vector3 point in mountain.Outline())
            {
                Vector3 seen = cam.WorldToViewportPoint(point);
                Assert.That(seen.x, Is.InRange(0f, 1f), "the view frames the new mountain");
                Assert.That(seen.y, Is.InRange(0f, 1f), "the view frames the new mountain");
            }

            Trail trail = network.Build(new[] { mountain.Shape.BaseStation + new Vector3(-20f, 0f, -8f), mountain.Shape.BaseStation + new Vector3(20f, 0f, 8f) });
            Assert.That(trail, Is.Not.Null, "and the new mountain can be built on");
            Assert.That(riders.All, Has.Count.EqualTo(1));
        }

        /// <summary>
        /// The corners of the scenery that give in the wind and stand on ground no higher than a
        /// hand above the water: only reeds grow there.
        /// </summary>
        int ReedCorners()
        {
            int reeds = 0;
            var corners = new List<Vector3>();
            var notes = new List<Vector4>();
            foreach (MeshFilter piece in GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>())
            {
                piece.sharedMesh.GetVertices(corners);
                piece.sharedMesh.GetUVs(1, notes);
                for (int corner = 0; corner < notes.Count; corner++)
                {
                    Vector3 spot = piece.transform.TransformPoint(corners[corner]);
                    if (notes[corner].x > 0f && mountain.Shape.Height(spot.x, spot.z) < MountainShape.WaterLevel + 0.3f) reeds++;
                }
            }

            return reeds;
        }

        /// <summary>The corners of the scenery that no wind moves: rock above all, not the plants that cover a meadow.</summary>
        static int StillVertices()
        {
            int still = 0;
            var notes = new List<Vector4>();
            foreach (MeshFilter piece in GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>())
            {
                piece.sharedMesh.GetUVs(1, notes);
                // A plant's corners all carry its height, down to its foot.
                still += piece.sharedMesh.vertexCount - notes.Count(note => note.z > 0f);
            }

            return still;
        }

        static int SceneryVertices()
        {
            return GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>().Sum(piece => piece.sharedMesh.vertexCount);
        }
    }
}
