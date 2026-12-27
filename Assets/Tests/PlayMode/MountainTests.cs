using System.Collections;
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
    /// settings ask for, and the one the player rolls with R.
    /// </summary>
    public sealed class MountainTests : InputTestFixture
    {
        const string Resort = "Resort";
        const float Size = 1000f;

        static MountainSettings Settings(float forest, WaterFeatures water)
        {
            return new MountainSettings { Summits = 2, Relief = 0.5f, Forest = forest, Water = water };
        }

        Keyboard keyboard;
        Mountain mountain;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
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
            Assert.That(mountain.TryPick(new Ray(ford + Vector3.up * 500f, Vector3.down), out _), Is.True, "the stream can be crossed");

            int woods = SceneryVertices();
            Assert.That(woods, Is.GreaterThan(0));

            mountain.Generate(21, Settings(0f, WaterFeatures.None));
            yield return null;

            Assert.That(GameObject.Find("Water").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Zero, "no water asked for, none made");
            Assert.That(SceneryVertices(), Is.LessThan(woods / 2), "far fewer trees on an open mountain");
        }

        [UnityTest]
        public IEnumerator Rolls_a_new_mountain_on_R_and_clears_what_was_built()
        {
            yield return LoadResort();
            TestMountain.MakeOn(mountain);
            var network = Object.FindAnyObjectByType<TrailNetwork>();
            var riders = Object.FindAnyObjectByType<Riders>();
            Camera cam = Camera.main;
            MountainShape before = mountain.Shape;
            Vector3 station = before.BaseStation;
            Assert.That(network.Build(new[] { station + new Vector3(-20f, 0f, -8f), station + new Vector3(20f, 0f, 8f) }), Is.Not.Null);
            Assert.That(riders.All, Has.Count.EqualTo(1));
            yield return null;

            Press(keyboard.rKey);
            yield return null;
            Release(keyboard.rKey);
            yield return null;

            Assert.That(mountain.Seed, Is.Not.EqualTo(TestMountain.Seed));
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

        static int SceneryVertices()
        {
            return GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>().Sum(piece => piece.sharedMesh.vertexCount);
        }
    }
}
