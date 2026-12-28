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
    /// Builds trails on the resort's mountain and watches the rider each one gets: where they
    /// ride, how fast, and what they do about slopes and turns.
    /// </summary>
    public sealed class RiderTests : InputTestFixture
    {
        const string Resort = "Resort";
        // Rides are watched in fast motion, to keep the tests short.
        const float FastMotion = 6f;
        // Game seconds. The longest ride here takes about twenty.
        const float Patience = 90f;
        // In m/s²: about the hardest a mountain bike brakes on dirt.
        const float HardBraking = 8f;

        // Down the middle of the mountain's open slope, with a few bends.
        Vector2[] descent;
        // Down the slope at a slant one way, then sharply back the other way.
        Vector2[] switchback;
        // Across the level ground of the base station.
        Vector2[] level;

        readonly List<Moment> ride = new();
        Mountain mountain;
        TrailNetwork network;
        Riders riders;
        Rider rider;
        Trail trail;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            // No pointer wanders over the land while the riders are watched.
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            network = Object.FindAnyObjectByType<TrailNetwork>();
            riders = Object.FindAnyObjectByType<Riders>();
            Assert.That(riders, Is.Not.Null);
            TestMountain.StartGameOn(mountain);
            LayOutTrails();
            yield return null;
            Time.timeScale = FastMotion;
        }

        void LayOutTrails()
        {
            MountainShape shape = mountain.Shape;
            Vector2 OnSlope(float share) => Flat(shape.OpenSlope[Mathf.RoundToInt(share * (shape.OpenSlope.Count - 1))]);

            Vector2 down = (OnSlope(0.6f) - OnSlope(0.4f)).normalized;
            var across = new Vector2(-down.y, down.x);
            descent = new[] { OnSlope(0.3f), OnSlope(0.38f) + across * 16f, OnSlope(0.46f), OnSlope(0.55f) - across * 18f, OnSlope(0.64f), OnSlope(0.72f) + across * 12f };

            Vector2 corner = OnSlope(0.5f);
            Vector2 arriving = (down + across).normalized;
            Vector2 leaving = (down - across * 1.1f).normalized;
            // A long straight run-up, so the rider comes into the corner fast.
            switchback = new[] { corner - arriving * 75f, corner - arriving * 32f, corner, corner + leaving * 45f };

            Vector2 station = Flat(shape.BaseStation);
            level = new[] { station + new Vector2(-24f, -10f), station + new Vector2(20f, 8f) };
        }

        static Vector2 Flat(Vector3 point) => new(point.x, point.z);

        public override void TearDown()
        {
            Time.timeScale = 1f;
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Rides_a_new_trail_from_its_top_to_its_bottom()
        {
            yield return LoadResort();
            Assert.That(riders.All, Is.Empty, "no trail, no rider");

            // Drawn from the bottom up: the rider still starts at the top.
            yield return RideDown(descent.Reverse().ToArray());

            Vector3 top = trail.PointAt(trail.Length);
            Vector3 bottom = trail.PointAt(0f);
            Assert.That(top.y, Is.GreaterThan(bottom.y + 30f), "the test trail comes down the mountain");
            Assert.That(Vector3.Distance(ride[0].Position, top), Is.LessThan(0.5f), "starts at the top");
            Assert.That(ride[0].Speed, Is.LessThan(1f), "starts from a standstill");
            Assert.That(Vector3.Distance(rider.transform.position, bottom), Is.LessThan(0.5f), "ends at the bottom");
            Assert.That(rider.Progress, Is.EqualTo(trail.Length).Within(0.01f));

            for (int i = 1; i < ride.Count; i++)
            {
                Assert.That(ride[i].Progress, Is.GreaterThanOrEqualTo(ride[i - 1].Progress), "never rides backwards");
                Assert.That(DistanceTo(trail, ride[i].Position), Is.LessThan(0.5f), "stays on the trail");
            }
        }

        [UnityTest]
        public IEnumerator Picks_up_speed_down_the_slope_but_no_more_than_feels_comfortable()
        {
            yield return LoadResort();

            yield return RideDown(descent);

            float fastest = ride.Max(moment => moment.Speed);
            Assert.That(fastest, Is.GreaterThan(rider.CruiseSpeed * 2f), "the slope gives far more speed than pedalling does");
            Assert.That(fastest, Is.LessThanOrEqualTo(rider.ComfortSpeed + 0.01f));
            Assert.That(ride.Any(moment => moment.Braking), "the brakes hold the bike back on a slope this steep");
        }

        [UnityTest]
        public IEnumerator Slows_down_in_time_for_a_tight_turn_and_the_end_of_the_trail()
        {
            yield return LoadResort();

            yield return RideDown(switchback);

            Moment tightest = ride.OrderByDescending(moment => Mathf.Abs(moment.Curvature)).First();
            Assert.That(1f / Mathf.Abs(tightest.Curvature), Is.LessThan(12f), "the test trail has a tight turn, in metres of radius");
            Assert.That(ride.Take(ride.IndexOf(tightest)).Max(moment => moment.Speed), Is.GreaterThan(tightest.Speed + 2f), "arrives faster than the turn allows, and brakes");
            foreach (Moment moment in ride)
            {
                Assert.That(moment.Speed * moment.Speed * Mathf.Abs(moment.Curvature), Is.LessThan(rider.Grip * 1.2f),
                    $"takes no turn harder than the tyres hold, {moment.Progress:F0} m down the trail");

                // Whatever the frame rate, the rider is never too fast to be rolling gently by the end.
                float left = trail.Length - moment.Progress;
                Assert.That(moment.Speed * moment.Speed, Is.LessThan(rider.CruiseSpeed * rider.CruiseSpeed + 2f * HardBraking * left),
                    $"is slowing for the end of the trail, {left:F0} m before it");
            }
        }

        [UnityTest]
        public IEnumerator Leans_into_the_turn()
        {
            yield return LoadResort();

            yield return RideDown(switchback);

            int index = ride.IndexOf(ride.OrderByDescending(moment => Mathf.Abs(moment.Curvature)).First());
            Moment before = ride[index - 1];
            Moment tightest = ride[index];
            // Seen from above, forward swings towards the right in a right turn.
            float swing = Vector3.Cross(before.Forward, tightest.Forward).y;
            bool turningRight = swing > 0f;
            Assert.That(tightest.Curvature > 0f, Is.EqualTo(turningRight), "the trail says which way it turns");
            Assert.That(tightest.Right.y < 0f, Is.EqualTo(turningRight), "the inside of the turn is the low side of the bike");
            Assert.That(Mathf.Abs(Mathf.Asin(tightest.Right.y)) * Mathf.Rad2Deg, Is.GreaterThan(10f), "leans enough to be seen");
        }

        [UnityTest]
        public IEnumerator Pedals_along_level_ground()
        {
            yield return LoadResort();

            yield return RideDown(level);

            Assert.That(Mathf.Abs(trail.PointAt(0f).y - trail.PointAt(trail.Length).y), Is.LessThan(1f), "the test trail is level");
            Assert.That(ride.Max(moment => moment.Speed), Is.EqualTo(rider.CruiseSpeed).Within(0.5f), "no slope to help: the rider's own cruising speed");
        }

        [UnityTest]
        public IEnumerator Starts_again_from_the_top_after_a_rest()
        {
            yield return LoadResort();
            yield return RideDown(level);
            Vector3 top = ride[0].Position;
            float arrival = Time.time;

            float deadline = Time.time + Patience;
            while (!rider.IsRiding)
            {
                Assert.That(Time.time, Is.LessThan(deadline), "the rider sets off again");
                yield return null;
            }

            Assert.That(Time.time - arrival, Is.GreaterThan(0.5f), "takes a breath at the bottom first");
            Assert.That(rider.Progress, Is.LessThan(5f));
            Assert.That(Vector3.Distance(rider.transform.position, top), Is.LessThan(5f), "back where the first run started");
            Assert.That(riders.All, Has.Count.EqualTo(1), "the same rider, not a new one");
        }

        [UnityTest]
        public IEnumerator Carries_on_down_a_trail_that_grows_under_its_wheels()
        {
            yield return LoadResort();
            Vector3[] points = descent.Select(spot => new Vector3(spot.x, mountain.HeightAt(spot.x, spot.y), spot.y)).ToArray();
            trail = network.Build(points.Take(3).ToArray());
            rider = riders.All[0];
            while (rider.Progress < 15f) yield return null;
            Vector3 place = trail.PointAt(rider.Progress);

            Trail longer = network.LayAgain(trail, points.Take(4).ToArray());

            Assert.That(longer, Is.Not.Null);
            Assert.That(network.Trails, Is.EqualTo(new[] { longer }), "the longer trail stands in place of the first");
            Assert.That(riders.All, Has.Count.EqualTo(1), "the same rider");
            Assert.That(rider.Trail, Is.SameAs(longer));
            Assert.That(rider.IsRiding, Is.True);
            Assert.That(Vector3.Distance(longer.PointAt(rider.Progress), place), Is.LessThan(2f), "carries on from where they were");

            network.Remove(longer);
            yield return null;

            Assert.That(network.Trails, Is.Empty);
            Assert.That(riders.All, Is.Empty, "no trail, no rider");
            Assert.That(Object.FindObjectsByType<Rider>(), Is.Empty);
        }

        [UnityTest]
        public IEnumerator Dresses_each_rider_their_own_way_and_turns_their_wheels()
        {
            yield return LoadResort();
            Vector3[] points = descent.Select(spot => new Vector3(spot.x, mountain.HeightAt(spot.x, spot.y), spot.y)).ToArray();
            network.Build(points.Take(3).ToArray());
            network.Build(points.Skip(3).ToArray());

            Assert.That(riders.All, Has.Count.EqualTo(2));
            Mesh first = riders.All[0].GetComponent<MeshFilter>().sharedMesh;
            Mesh second = riders.All[1].GetComponent<MeshFilter>().sharedMesh;
            Assert.That(first.vertexCount, Is.GreaterThan(600), "a rider on a bike, not a few boxes");
            Assert.That(first.bounds.min.y, Is.EqualTo(0f).Within(0.3f), "standing on the ground");
            Assert.That(first.bounds.max.y, Is.InRange(1.5f, 2f), "life-size");
            Assert.That(second.vertexCount, Is.EqualTo(first.vertexCount), "the same rider");
            Assert.That(second.uv, Is.Not.EqualTo(first.uv), "in other colours");

            rider = riders.All[0];
            Assert.That(rider.transform.childCount, Is.EqualTo(2), "two wheels");
            Transform front = rider.transform.Find("Front Wheel");
            Transform rear = rider.transform.Find("Rear Wheel");
            Assert.That(front.localPosition.z, Is.GreaterThan(rear.localPosition.z + 1f), "one ahead of the other");
            Bounds tyre = front.GetComponent<MeshFilter>().sharedMesh.bounds;
            Assert.That(tyre.extents.y, Is.EqualTo(front.localPosition.y).Within(0.02f), "the tyre reaches the ground from its axle");
            Assert.That(tyre.center.magnitude, Is.LessThan(0.02f), "and turns around it");

            Quaternion still = front.localRotation;
            while (rider.Progress < 5f) yield return null;
            Assert.That(Quaternion.Angle(front.localRotation, still), Is.GreaterThan(1f), "the wheels turn as the bike rolls");
            Assert.That(Quaternion.Angle(front.localRotation, rear.localRotation), Is.LessThan(0.01f), "both at once");
            Assert.That(Vector3.Angle(front.right, rider.transform.right), Is.LessThan(0.01f), "around their axle, nothing else");
        }

        /// <summary>Builds a trail through places on the mountain and watches its rider all the way down.</summary>
        IEnumerator RideDown(Vector2[] line)
        {
            trail = network.Build(line.Select(spot => new Vector3(spot.x, mountain.HeightAt(spot.x, spot.y), spot.y)).ToArray());
            Assert.That(trail, Is.Not.Null);
            Assert.That(riders.All, Has.Count.EqualTo(1), "a new trail gets its rider");
            rider = riders.All[0];
            Assert.That(rider.Trail, Is.SameAs(trail));

            bool arrived = false;
            rider.Arrived += _ => arrived = true;
            ride.Clear();
            float deadline = Time.time + Patience;
            while (!arrived)
            {
                Assert.That(Time.time, Is.LessThan(deadline), "the rider reaches the bottom");
                ride.Add(new Moment(rider));
                yield return null;
            }
        }

        static float DistanceTo(Trail trail, Vector3 point)
        {
            float closest = float.MaxValue;
            for (float distance = 0f; distance <= trail.Length; distance += 0.25f)
            {
                closest = Mathf.Min(closest, Vector3.Distance(trail.PointAt(distance), point));
            }

            return closest;
        }

        /// <summary>What a rider was doing on one frame of a ride.</summary>
        readonly struct Moment
        {
            public readonly float Progress;
            public readonly float Speed;
            public readonly float Curvature;
            public readonly bool Braking;
            public readonly Vector3 Position;
            public readonly Vector3 Forward;
            public readonly Vector3 Right;

            public Moment(Rider rider)
            {
                Progress = rider.Progress;
                Speed = rider.Speed;
                Curvature = rider.Curvature;
                Braking = rider.IsBraking;
                Position = rider.transform.position;
                Forward = rider.transform.forward;
                Right = rider.transform.right;
            }
        }
    }
}
