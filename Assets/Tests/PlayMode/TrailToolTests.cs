using System.Collections;
using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Draws trails on the resort's hill with a virtual mouse and keyboard, the way a player
    /// would: click the points, then build, undo or drop the drawing.
    /// </summary>
    public sealed class TrailToolTests : InputTestFixture
    {
        const string Resort = "Resort";

        // Places on the open meadow in front of the hill, from the base station upwards.
        static readonly Vector2 MeadowStart = new(-70f, -60f);
        static readonly Vector2 MeadowMiddle = new(-40f, -45f);
        static readonly Vector2 MeadowEnd = new(-15f, -20f);

        Keyboard keyboard;
        Mouse mouse;
        Hill hill;
        TrailNetwork network;
        TrailTool tool;
        Camera cam;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            hill = Object.FindAnyObjectByType<Hill>();
            network = Object.FindAnyObjectByType<TrailNetwork>();
            tool = Object.FindAnyObjectByType<TrailTool>();
            cam = Camera.main;
            Assert.That(network, Is.Not.Null);
            Assert.That(tool, Is.Not.Null);
            yield return null;
        }

        public override void TearDown()
        {
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Builds_a_trail_through_the_clicked_points()
        {
            yield return LoadResort();

            yield return Click(MeadowStart);
            yield return Click(MeadowMiddle);
            yield return Click(MeadowEnd);
            Assert.That(tool.Points, Has.Count.EqualTo(3));
            Assert.That(network.Trails, Is.Empty, "nothing is built before the player says so");
            Vector3[] clicked = { tool.Points[0], tool.Points[1], tool.Points[2] };

            yield return Tap(keyboard.enterKey);

            Assert.That(network.Trails, Has.Count.EqualTo(1));
            Assert.That(tool.Points, Is.Empty, "the tool is ready for the next trail");
            Trail trail = network.Trails[0];
            float straight = Vector3.Distance(clicked[0], clicked[1]) + Vector3.Distance(clicked[1], clicked[2]);
            Assert.That(trail.Length, Is.InRange(straight * 0.95f, straight * 1.25f));

            foreach (Vector3 point in clicked)
            {
                Assert.That(DistanceTo(trail, point), Is.LessThan(0.5f), $"the trail passes through {point}");
                Assert.That(Vector2.Distance(Flat(point), ClosestClick(point)), Is.LessThan(1f), "points land where the player clicked");
            }

            foreach (Vector3 centre in trail.Centres)
            {
                Assert.That(hill.TryGetGround(centre.x, centre.z, out Vector3 ground), Is.True);
                Assert.That(centre.y, Is.EqualTo(ground.y).Within(0.01f), "the trail lies on the ground");
            }

            var view = GameObject.Find("Trail 1");
            Assert.That(view, Is.Not.Null, "the trail is drawn");
            Assert.That(view.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Builds_on_a_double_click()
        {
            yield return LoadResort();

            yield return Click(MeadowStart);
            yield return Click(MeadowEnd);
            // The second click of the pair, on the same spot.
            Press(mouse.leftButton);
            yield return null;
            Release(mouse.leftButton);
            yield return null;

            Assert.That(network.Trails, Has.Count.EqualTo(1));
            Assert.That(network.Trails[0].ControlPoints.Count, Is.EqualTo(2), "the double click adds no extra point");
        }

        [UnityTest]
        public IEnumerator Takes_points_back_and_drops_the_drawing()
        {
            yield return LoadResort();

            yield return Click(MeadowStart);
            yield return Click(MeadowMiddle);
            yield return Click(MeadowEnd);

            yield return Tap(keyboard.backspaceKey);
            Assert.That(tool.Points, Has.Count.EqualTo(2), "Backspace takes the last point back");

            yield return Tap(keyboard.escapeKey);
            Assert.That(tool.Points, Is.Empty, "Escape drops the drawing");

            yield return Tap(keyboard.enterKey);
            Assert.That(network.Trails, Is.Empty);
        }

        [UnityTest]
        public IEnumerator Ignores_clicks_off_the_land_and_in_the_lake()
        {
            yield return LoadResort();

            // The sky, in a corner of the view.
            yield return ClickAt(new Vector2(cam.pixelRect.xMin + 4f, cam.pixelRect.yMax - 4f));
            Assert.That(tool.Points, Is.Empty);

            Vector3 lake = hill.Shape.Lake;
            yield return ClickAt(cam.WorldToScreenPoint(lake));
            Assert.That(tool.Points, Is.Empty, "the lake is no place for a trail");
        }

        [UnityTest]
        public IEnumerator Refuses_a_point_that_would_send_the_trail_through_the_lake()
        {
            yield return LoadResort();
            Vector3 lake = hill.Shape.Lake;
            float across = hill.Shape.LakeReach;

            // Two dry places on either side of the lake.
            yield return Click(new Vector2(lake.x - across, lake.z));
            Assert.That(tool.Points, Has.Count.EqualTo(1));
            yield return Click(new Vector2(lake.x + across, lake.z));

            Assert.That(tool.Points, Has.Count.EqualTo(1), "the second point is refused");
        }

        [UnityTest]
        public IEnumerator Fells_the_trees_in_the_way()
        {
            yield return LoadResort();
            var scenery = GameObject.Find("Scenery").GetComponent<MeshFilter>();
            int before = scenery.sharedMesh.vertexCount;

            // Right across the resort: it cannot miss the woods.
            Trail trail = network.Build(new[] { Ground(new Vector2(-120f, -20f)), Ground(new Vector2(0f, -70f)), Ground(new Vector2(120f, 20f)) });

            Assert.That(trail, Is.Not.Null);
            Assert.That(scenery.sharedMesh.vertexCount, Is.LessThan(before), "trees were felled");
            foreach (Vector3 centre in trail.Centres) Assert.That(hill.IsCleared(centre.x, centre.z), Is.True);
        }

        // ---------- Moves ----------

        Vector3 Ground(Vector2 spot)
        {
            Assert.That(hill.TryGetGround(spot.x, spot.y, out Vector3 ground), Is.True, $"{spot} is on the land");
            return ground;
        }

        IEnumerator Click(Vector2 spot) => ClickAt(cam.WorldToScreenPoint(Ground(spot)));

        IEnumerator ClickAt(Vector3 screen)
        {
            Set(mouse.position, new Vector2(screen.x, screen.y));
            yield return null;
            Press(mouse.leftButton);
            yield return null;
            Release(mouse.leftButton);
            yield return null;
        }

        IEnumerator Tap(UnityEngine.InputSystem.Controls.KeyControl key)
        {
            Press(key);
            yield return null;
            Release(key);
            yield return null;
        }

        static Vector2 Flat(Vector3 point) => new(point.x, point.z);

        Vector2 ClosestClick(Vector3 point)
        {
            Vector2 closest = MeadowStart;
            foreach (Vector2 spot in new[] { MeadowMiddle, MeadowEnd })
            {
                if (Vector2.Distance(spot, Flat(point)) < Vector2.Distance(closest, Flat(point))) closest = spot;
            }

            return closest;
        }

        static float DistanceTo(Trail trail, Vector3 point)
        {
            float closest = float.MaxValue;
            foreach (Vector3 centre in trail.Centres) closest = Mathf.Min(closest, Vector3.Distance(centre, point));
            return closest;
        }
    }
}
