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
    /// Draws trails on the resort's mountain with a virtual mouse and keyboard, the way a player
    /// would: click the points, then build, undo or drop the drawing.
    /// </summary>
    public sealed class TrailToolTests : InputTestFixture
    {
        const string Resort = "Resort";

        // Places on the open ground around the base station, far enough apart that two quick
        // clicks on them are not taken for a double click, however small the view.
        Vector2 meadowStart;
        Vector2 meadowMiddle;
        Vector2 meadowEnd;

        Keyboard keyboard;
        Mouse mouse;
        Mountain mountain;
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
            mountain = Object.FindAnyObjectByType<Mountain>();
            network = Object.FindAnyObjectByType<TrailNetwork>();
            tool = Object.FindAnyObjectByType<TrailTool>(FindObjectsInactive.Include);
            cam = Camera.main;
            Assert.That(network, Is.Not.Null);
            Assert.That(tool, Is.Not.Null);
            TestMountain.StartGameOn(mountain);
            // The player has picked the trails from the build bar.
            Object.FindAnyObjectByType<BuildBar>().PickUpTrailTool();
            var station = new Vector2(mountain.Shape.BaseStation.x, mountain.Shape.BaseStation.z);
            meadowStart = station + new Vector2(-50f, -28f);
            meadowMiddle = station + new Vector2(6f, -12f);
            meadowEnd = station + new Vector2(52f, 34f);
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

            yield return Click(meadowStart);
            yield return Click(meadowMiddle);
            yield return Click(meadowEnd);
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
                Assert.That(mountain.TryGetGround(centre.x, centre.z, out Vector3 ground), Is.True);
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

            yield return Click(meadowStart);
            yield return Click(meadowEnd);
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

            yield return Click(meadowStart);
            yield return Click(meadowMiddle);
            yield return Click(meadowEnd);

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

            Vector3 lake = mountain.Shape.Lake;
            yield return ClickAt(cam.WorldToScreenPoint(lake));
            Assert.That(tool.Points, Is.Empty, "the lake is no place for a trail");
        }

        [UnityTest]
        public IEnumerator Refuses_a_point_that_would_send_the_trail_through_the_lake()
        {
            yield return LoadResort();
            Vector3 lake = mountain.Shape.Lake;
            float across = mountain.Shape.LakeReach;

            // Two dry places on either side of the lake.
            yield return Click(new Vector2(lake.x - across * 1.1f, lake.z));
            Assert.That(tool.Points, Has.Count.EqualTo(1));
            yield return Click(new Vector2(lake.x + across * 1.1f, lake.z));

            Assert.That(tool.Points, Has.Count.EqualTo(1), "the second point is refused");
        }

        [UnityTest]
        public IEnumerator Fells_the_trees_in_the_way()
        {
            yield return LoadResort();
            MeshFilter[] scenery = GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>();
            Mesh[] before = scenery.Select(piece => piece.sharedMesh).ToArray();
            int trees = before.Sum(mesh => mesh.vertexCount);
            Vector2 woods = ThickWoods();

            Trail trail = network.Build(new[] { Ground(woods + new Vector2(-30f, 0f)), Ground(woods), Ground(woods + new Vector2(30f, 0f)) });

            Assert.That(trail, Is.Not.Null);
            Assert.That(scenery.Sum(piece => piece.sharedMesh.vertexCount), Is.LessThan(trees), "trees were felled");
            foreach (Vector3 centre in trail.Centres) Assert.That(mountain.IsCleared(centre.x, centre.z), Is.True);

            int redone = scenery.Where((piece, index) => piece.sharedMesh != before[index]).Count();
            Assert.That(redone, Is.InRange(1, 4), "only the woods around the trail are redone, not the whole mountain's");
        }

        /// <summary>The middle of a stretch of thick woods on dry, gentle ground.</summary>
        Vector2 ThickWoods()
        {
            MountainShape shape = mountain.Shape;
            for (float z = -shape.HalfSize + 60f; z < shape.HalfSize - 60f; z += 20f)
            {
                for (float x = -shape.HalfSize + 60f; x < shape.HalfSize - 60f; x += 20f)
                {
                    bool thick = true;
                    for (float along = -30f; along <= 30f && thick; along += 10f)
                    {
                        float there = x + along;
                        thick = shape.Woodland(there, z) > 0.9f && shape.Normal(there, z).y > 0.95f && !shape.IsKeptOpen(there, z)
                            && shape.Height(there, z) > MountainShape.WaterLevel + 2f && shape.Height(there, z) < MountainShape.GroundLevel + 30f;
                    }

                    if (thick) return new Vector2(x, z);
                }
            }

            Assert.Fail("the test mountain has no thick woods on gentle ground");
            return default;
        }

        // ---------- Moves ----------

        Vector3 Ground(Vector2 spot)
        {
            Assert.That(mountain.TryGetGround(spot.x, spot.y, out Vector3 ground), Is.True, $"{spot} is on the land");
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
            Vector2 closest = meadowStart;
            foreach (Vector2 spot in new[] { meadowMiddle, meadowEnd })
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
