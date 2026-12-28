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
        public IEnumerator Builds_the_trail_on_to_each_point_as_it_is_clicked()
        {
            yield return LoadResort();

            yield return Click(meadowStart);
            Assert.That(tool.Points, Has.Count.EqualTo(1));
            Assert.That(network.Trails, Is.Empty, "one point is only where the trail will start");

            yield return Click(meadowMiddle);
            Assert.That(network.Trails, Has.Count.EqualTo(1), "the second point builds the first stretch");
            Assert.That(network.Trails[0].ControlPoints.Count, Is.EqualTo(2));
            float firstStretch = network.Trails[0].Length;

            yield return Click(meadowEnd);
            Assert.That(tool.Points, Has.Count.EqualTo(3), "the trail is still being drawn");
            Assert.That(network.Trails, Has.Count.EqualTo(1), "the third point carries the same trail on");
            Trail trail = network.Trails[0];
            Assert.That(trail.Length, Is.GreaterThan(firstStretch + 20f));
            Vector3[] clicked = { tool.Points[0], tool.Points[1], tool.Points[2] };
            float straight = Vector3.Distance(clicked[0], clicked[1]) + Vector3.Distance(clicked[1], clicked[2]);
            Assert.That(trail.Length, Is.InRange(straight * 0.95f, straight * 1.25f));

            for (int point = 0; point < clicked.Length; point++)
            {
                Assert.That(DistanceTo(trail, clicked[point]), Is.LessThan(0.5f), $"the trail passes through {clicked[point]}");
                Assert.That(Vector2.Distance(Flat(clicked[point]), ClosestClick(clicked[point])), Is.LessThan(1f), "points land where the player clicked");
                Assert.That(Vector3.Distance(trail.Centres[trail.StationOf(point)], clicked[point]), Is.LessThan(0.5f), "and the trail knows where each stands");
            }

            Assert.That(trail.HasBridge, Is.False, "dry land all the way");
            foreach (Vector3 centre in trail.Centres)
            {
                Assert.That(mountain.TryGetGround(centre.x, centre.z, out Vector3 ground), Is.True);
                Assert.That(centre.y, Is.EqualTo(ground.y).Within(0.01f), "the trail lies on the ground");
            }

            var view = GameObject.Find("Trail 1");
            Assert.That(view, Is.Not.Null, "the trail is drawn");
            Assert.That(view.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
            Assert.That(view.transform.Find("Bridges").gameObject.activeSelf, Is.False, "and no bridge with it");

            yield return Tap(keyboard.enterKey);

            Assert.That(tool.Points, Is.Empty, "Enter finishes the trail: the tool is ready for the next one");
            Assert.That(network.Trails, Has.Count.EqualTo(1), "what was built stays");

            yield return Click(meadowStart);
            yield return Click(meadowEnd);
            Assert.That(network.Trails, Has.Count.EqualTo(2), "the next clicks draw another trail");
            Assert.That(network.Trails[0], Is.SameAs(trail));
        }

        [UnityTest]
        public IEnumerator Finishes_the_trail_on_a_double_click()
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
            Assert.That(tool.Points, Is.Empty, "the trail is finished");
            Assert.That(network.Trails[0].ControlPoints.Count, Is.EqualTo(2), "the double click adds no extra point");
        }

        [UnityTest]
        public IEnumerator Takes_the_last_point_back_with_the_stretch_built_to_it()
        {
            yield return LoadResort();

            yield return Click(meadowStart);
            yield return Click(meadowMiddle);
            yield return Click(meadowEnd);
            float whole = network.Trails[0].Length;

            yield return Tap(keyboard.backspaceKey);
            Assert.That(tool.Points, Has.Count.EqualTo(2), "Backspace takes the last point back");
            Assert.That(network.Trails, Has.Count.EqualTo(1));
            Assert.That(network.Trails[0].ControlPoints.Count, Is.EqualTo(2), "and the stretch built to it");
            Assert.That(network.Trails[0].Length, Is.LessThan(whole - 20f));

            yield return Tap(keyboard.backspaceKey);
            Assert.That(tool.Points, Has.Count.EqualTo(1), "the start is still marked");
            Assert.That(network.Trails, Is.Empty, "a trail of one point is no trail");
            Assert.That(GameObject.Find("Trail 1"), Is.Null);

            yield return Tap(keyboard.backspaceKey);
            Assert.That(tool.Points, Is.Empty);
        }

        [UnityTest]
        public IEnumerator Finishes_the_trail_on_Escape_and_keeps_what_was_built()
        {
            yield return LoadResort();

            yield return Click(meadowStart);
            yield return Click(meadowMiddle);
            yield return Tap(keyboard.escapeKey);

            Assert.That(tool.Points, Is.Empty, "Escape finishes the trail");
            Assert.That(network.Trails, Has.Count.EqualTo(1), "built is built");

            yield return Tap(keyboard.backspaceKey);
            Assert.That(network.Trails, Has.Count.EqualTo(1), "a finished trail is out of Backspace's reach");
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
            Assert.That(tool.Points, Is.Empty, "the lake is no place for a point of a trail");
        }

        [UnityTest]
        public IEnumerator Throws_a_bridge_over_the_lake()
        {
            yield return LoadResort();
            Vector3 lake = mountain.Shape.Lake;
            float across = mountain.Shape.LakeReach;

            // Two dry places on either side of the lake.
            yield return Click(new Vector2(lake.x - across * 1.1f, lake.z));
            yield return Click(new Vector2(lake.x + across * 1.1f, lake.z));

            Assert.That(tool.Points, Has.Count.EqualTo(2), "the far bank can be reached");
            Assert.That(network.Trails, Has.Count.EqualTo(1));
            Trail trail = network.Trails[0];
            Assert.That(trail.HasBridge, Is.True);
            Assert.That(trail.IsBridged(0), Is.False, "the trail starts on the ground");
            Assert.That(trail.IsBridged(trail.StationCount - 1), Is.False, "and ends on it");

            int wet = 0;
            for (int station = 0; station < trail.StationCount; station++)
            {
                Vector3 centre = trail.Centres[station];
                Assert.That(mountain.TryGetGround(centre.x, centre.z, out Vector3 ground), Is.True);
                if (!mountain.IsUnderWater(ground, out float surface))
                {
                    if (!trail.IsBridged(station)) Assert.That(centre.y, Is.EqualTo(ground.y).Within(0.01f), "off the bridge the trail lies on the ground");
                    continue;
                }

                wet++;
                Assert.That(trail.IsBridged(station), Is.True, "a bridge carries the trail over the water");
                Assert.That(centre.y, Is.GreaterThan(surface + 0.5f), "its deck clears the water");
                Assert.That(trail.Left(station).y, Is.EqualTo(trail.Right(station).y).Within(0.001f), "and is level from edge to edge");
                Assert.That(trail.LeftBed(station), Is.LessThan(surface), "its piles know where the bed is");
            }

            Assert.That(wet, Is.GreaterThan(20), "the test trail does cross the lake");
            Vector3 middle = trail.PointAt(trail.Length * 0.5f);
            Assert.That(middle.y, Is.GreaterThan(MountainShape.WaterLevel + 0.5f), "riders stay dry");

            Transform bridges = GameObject.Find("Trail 1").transform.Find("Bridges");
            Assert.That(bridges.gameObject.activeSelf, Is.True, "the bridge is drawn");
            Assert.That(bridges.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(0));
        }

        [UnityTest]
        public IEnumerator Throws_a_bridge_over_the_stream()
        {
            yield return LoadResort();
            IReadOnlyList<Vector3> stream = mountain.Shape.Stream;
            Vector3 ford = stream[stream.Count / 3];
            Vector3 along = stream[stream.Count / 3 + 1] - ford;
            Vector2 across = new Vector2(-along.z, along.x).normalized;

            Trail trail = network.Build(new[] { Ground(Flat(ford) - across * 30f), Ground(Flat(ford) + across * 30f) });

            Assert.That(trail, Is.Not.Null);
            Assert.That(trail.HasBridge, Is.True);
            int bridged = Enumerable.Range(0, trail.StationCount).Count(trail.IsBridged);
            Assert.That(bridged, Is.InRange(4, trail.StationCount - 8), "a bridge over the stream, not all the way");
            Assert.That(trail.IsBridged(0), Is.False);
            Assert.That(trail.IsBridged(trail.StationCount - 1), Is.False);

            Assert.That(mountain.IsUnderWater(Ground(Flat(ford)), out float surface), Is.True);
            Vector3 over = trail.Centres.OrderBy(centre => Vector2.Distance(Flat(centre), Flat(ford))).First();
            Assert.That(over.y, Is.GreaterThan(surface + 0.5f), "the deck clears the stream");
        }

        [UnityTest]
        public IEnumerator Lays_the_earth_on_the_ground_and_banks_the_tight_turns()
        {
            yield return LoadResort();
            Vector2 along = (meadowEnd - meadowStart).normalized;
            var across = new Vector2(-along.y, along.x);

            network.Build(new[] { Ground(meadowStart), Ground(meadowStart + along * 40f) });
            Mesh straight = GameObject.Find("Trail 1").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(straight.vertexCount, Is.GreaterThan(0));
            Assert.That(HighestAboveGround(straight), Is.InRange(Trail.SurfaceHeight - 0.05f, 0.5f), "a straight trail lies low on the ground, facet after facet");
            Assert.That(straight.bounds.size.y, Is.LessThan(8f));

            // Out, and back again right beside the way out.
            Vector2 turn = meadowStart + across * 30f;
            Trail hairpin = network.Build(new[] { Ground(turn), Ground(turn + along * 36f), Ground(turn + along * 4f + across * 9f) });
            Assert.That(Enumerable.Range(0, hairpin.StationCount).Max(station => Mathf.Abs(hairpin.CurvatureAt(hairpin.DistanceTo(station)))), Is.GreaterThan(0.1f), "the test trail turns tightly");
            Mesh banked = GameObject.Find("Trail 2").GetComponent<MeshFilter>().sharedMesh;
            Assert.That(HighestAboveGround(banked), Is.InRange(0.8f, 1.8f), "a berm stands on the outside of the turn");

            // The trail's own points across a station: from shoulder to shoulder, through its middle.
            int midway = hairpin.StationCount / 4;
            Vector3 left = hairpin.Profile(midway, 0);
            Vector3 right = hairpin.Profile(midway, Trail.ProfilePoints - 1);
            Assert.That(hairpin.Profile(midway, Trail.ProfilePoints / 2), Is.EqualTo(hairpin.Centres[midway]));
            Assert.That(Vector2.Distance(Flat(left), Flat(right)), Is.InRange(Trail.Width * 1.1f, Trail.Width * 1.9f), "the shoulders reach past the trail's edges");
            Assert.That(mountain.TryGetGround(left.x, left.z, out Vector3 under), Is.True);
            Assert.That(left.y, Is.EqualTo(under.y).Within(0.01f), "and lie on the ground");
        }

        /// <summary>How far the highest point of a mesh stands above the ground under it, in metres.</summary>
        float HighestAboveGround(Mesh mesh)
        {
            float highest = float.MinValue;
            foreach (Vector3 vertex in mesh.vertices)
            {
                if (mountain.TryGetGround(vertex.x, vertex.z, out Vector3 ground)) highest = Mathf.Max(highest, vertex.y - ground.y);
            }

            return highest;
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
