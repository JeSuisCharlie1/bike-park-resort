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
    /// Watches the day turn over the resort: it waits for the game to start, then the hours
    /// pass, and the light, the sky and the shadow under the land follow them.
    /// </summary>
    public sealed class DayCycleTests : InputTestFixture
    {
        const string Resort = "Resort";
        const float Noon = 13.5f;
        const float Midnight = 0f;

        Mountain mountain;
        DayCycle day;
        Light sun;
        Camera cam;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort(bool start)
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            day = Object.FindAnyObjectByType<DayCycle>(FindObjectsInactive.Include);
            sun = RenderSettings.sun;
            cam = Camera.main;
            Assert.That(day, Is.Not.Null);
            Assert.That(sun, Is.Not.Null);
            if (start) TestMountain.StartGameOn(mountain);
            else TestMountain.MakeOn(mountain);
            yield return null;
        }

        public override void TearDown()
        {
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Holds_the_morning_while_the_mountain_is_chosen()
        {
            yield return LoadResort(start: false);
            Quaternion light = sun.transform.rotation;

            yield return new WaitForSeconds(0.5f);

            Assert.That(day.Hour, Is.EqualTo(Daylight.Opening), "the day waits for the game to start");
            Assert.That(Quaternion.Angle(sun.transform.rotation, light), Is.Zero, "the sun stays where it is");
            Assert.That(cam.backgroundColor, Is.EqualTo(Palette.Sky), "the sky is the morning's");
        }

        [UnityTest]
        public IEnumerator Passes_the_hours_once_the_game_starts()
        {
            yield return LoadResort(start: true);
            float hour = day.Hour;
            Quaternion light = sun.transform.rotation;
            float started = Time.time;

            yield return new WaitForSeconds(1f);

            // Fifteen hours of daylight in six minutes of play.
            float expected = (Time.time - started) * (Daylight.Sunset - Daylight.Sunrise) / (6f * 60f);
            Assert.That(day.Hour - hour, Is.EqualTo(expected).Within(expected * 0.2f), "the hours pass at the pace of a six-minute day");
            Assert.That(Quaternion.Angle(sun.transform.rotation, light), Is.GreaterThan(0f), "the sun moves with them");
        }

        [UnityTest]
        public IEnumerator Hurries_through_the_night()
        {
            yield return LoadResort(start: true);
            float byDay = day.HoursPerSecond;

            day.Hour = Midnight;
            float started = Time.time;
            yield return new WaitForSeconds(1f);

            // Nine hours of night in two minutes of play.
            float expected = (Time.time - started) * (Daylight.HoursInADay - (Daylight.Sunset - Daylight.Sunrise)) / (2f * 60f);
            Assert.That(day.Hour - Midnight, Is.EqualTo(expected).Within(expected * 0.2f), "the hours pass at the pace of a two-minute night");
            Assert.That(day.HoursPerSecond, Is.GreaterThan(byDay), "the night is the short part of the day");
        }

        [UnityTest]
        public IEnumerator Turns_a_whole_day_in_eight_minutes()
        {
            yield return LoadResort(start: true);

            // Walk the clock round in small steps, adding up how long each one takes to play.
            const float Step = 0.01f;
            float seconds = 0f;
            for (float hour = 0f; hour < Daylight.HoursInADay; hour += Step)
            {
                day.Hour = hour;
                seconds += Step / day.HoursPerSecond;
            }

            Assert.That(seconds, Is.EqualTo(8f * 60f).Within(1f));
        }

        [UnityTest]
        public IEnumerator Lights_the_night_enough_to_read_the_land_by()
        {
            yield return LoadResort(start: true);

            day.Hour = Noon;
            float noonLight = sun.intensity;
            float noonSky = cam.backgroundColor.grayscale;

            day.Hour = Midnight;
            Assert.That(day.IsDay, Is.False);
            Assert.That(sun.intensity, Is.LessThan(noonLight * 0.5f), "the moon is much fainter than the sun");
            Assert.That(cam.backgroundColor.grayscale, Is.LessThan(noonSky * 0.4f), "the sky is dark");
            Assert.That(sun.color.b, Is.GreaterThan(sun.color.r), "moonlight is blue");
            // Readable: the moon still casts light, and shadow sides are not black.
            Assert.That(sun.intensity, Is.GreaterThan(0.3f), "the moon lights the land");
            Assert.That(RenderSettings.ambientSkyColor.grayscale, Is.GreaterThan(0.25f), "shadow sides keep some light");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Keeps_the_light_on_the_side_the_player_looks_from()
        {
            yield return LoadResort(start: true);
            Vector3 view = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;

            for (float hour = 0f; hour < Daylight.HoursInADay; hour += 0.25f)
            {
                day.Hour = hour;
                Vector3 rays = sun.transform.forward;
                Vector3 heading = Vector3.ProjectOnPlane(rays, Vector3.up).normalized;

                float aside = Vector3.SignedAngle(view, heading, Vector3.up);
                Assert.That(aside, Is.InRange(25f, 105f), $"at {hour} h the light comes from the player's left, never from behind the mountain");
                float elevation = Mathf.Asin(-rays.y) * Mathf.Rad2Deg;
                Assert.That(elevation, Is.GreaterThanOrEqualTo(Daylight.LowestElevation - 0.01f), $"at {hour} h the light is high enough for shadows to stay short");
            }
        }

        [UnityTest]
        public IEnumerator Never_lets_the_light_jump()
        {
            yield return LoadResort(start: true);

            const float Step = 0.02f;
            day.Hour = Daylight.HoursInADay - Step;
            Quaternion rotation = sun.transform.rotation;
            float intensity = sun.intensity;
            Color sky = cam.backgroundColor;

            // Once round the clock, from the last moment of one day into the next.
            for (float hour = 0f; hour < Daylight.HoursInADay; hour += Step)
            {
                day.Hour = hour;
                Assert.That(Quaternion.Angle(sun.transform.rotation, rotation), Is.LessThan(1f), $"at {hour} h the light turns smoothly");
                Assert.That(Mathf.Abs(sun.intensity - intensity), Is.LessThan(0.03f), $"at {hour} h the light changes strength smoothly");
                Assert.That(Mathf.Abs(cam.backgroundColor.grayscale - sky.grayscale), Is.LessThan(0.02f), $"at {hour} h the sky changes smoothly");
                rotation = sun.transform.rotation;
                intensity = sun.intensity;
                sky = cam.backgroundColor;
            }
        }

        [UnityTest]
        public IEnumerator Dims_the_light_to_almost_nothing_as_the_sun_and_the_moon_trade_places()
        {
            yield return LoadResort(start: true);

            foreach (float hour in new[] { Daylight.Sunrise, Daylight.Sunset })
            {
                day.Hour = hour;
                Assert.That(sun.intensity, Is.InRange(0.001f, 0.05f), $"at {hour} h the light is too faint to see, and still on");
            }
        }

        [UnityTest]
        public IEnumerator Stretches_the_shadow_under_the_land_away_from_a_low_sun()
        {
            yield return LoadResort(start: true);
            Transform shadow = GameObject.Find("Table Shadow").transform;
            Vector3 centre = mountain.transform.position;

            day.Hour = Noon;
            Vector3 atNoon = Vector3.ProjectOnPlane(shadow.position - centre, Vector3.up);
            float depth = shadow.position.y;

            day.Hour = 19.5f;
            Vector3 inTheEvening = Vector3.ProjectOnPlane(shadow.position - centre, Vector3.up);
            Vector3 rays = Vector3.ProjectOnPlane(sun.transform.forward, Vector3.up).normalized;

            Assert.That(inTheEvening.magnitude, Is.GreaterThan(atNoon.magnitude * 1.3f), "a low sun casts a longer shadow");
            Assert.That(Vector3.Angle(inTheEvening, rays), Is.LessThan(1f), "the shadow lies on the side the sun does not light");
            Assert.That(shadow.position.y, Is.EqualTo(depth), "the shadow stays on the table");
        }
    }
}
