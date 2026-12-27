using System.Collections;
using System.Collections.Generic;
using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Watches the air move over the resort: the shadows of the clouds drift across the
    /// land, and the plants are made to sway while the ground and the rocks stand still.
    /// </summary>
    public sealed class WindTests : InputTestFixture
    {
        const string Resort = "Resort";

        Mountain mountain;
        Wind wind;
        Light sun;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort(bool start)
        {
            InputSystem.AddDevice<Keyboard>();
            InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            wind = Object.FindAnyObjectByType<Wind>();
            sun = RenderSettings.sun;
            Assert.That(wind, Is.Not.Null);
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
        public IEnumerator Leaves_most_of_the_sky_open_between_the_clouds()
        {
            yield return LoadResort(start: false);

            const int Steps = 96;
            int open = 0;
            float darkest = 1f;
            for (int row = 0; row < Steps; row++)
            {
                for (int column = 0; column < Steps; column++)
                {
                    float shade = CloudShadows.Shade((column + 0.5f) / Steps, (row + 0.5f) / Steps);
                    Assert.That(shade, Is.InRange(0.4f, 1f), "a cloud dims the sun, it never puts it out");
                    if (shade > 0.98f) open++;
                    darkest = Mathf.Min(darkest, shade);
                }
            }

            Assert.That(open / (float)(Steps * Steps), Is.InRange(0.45f, 0.85f), "fair weather: more open sky than cloud");
            Assert.That(darkest, Is.LessThan(0.7f), "a cloud's shadow is dark enough to see");
        }

        [UnityTest]
        public IEnumerator Paints_clouds_that_repeat_without_a_seam()
        {
            yield return LoadResort(start: false);

            for (int step = 0; step < 64; step++)
            {
                float along = (step + 0.5f) / 64f;
                Assert.That(CloudShadows.Shade(0f, along), Is.EqualTo(CloudShadows.Shade(1f, along)).Within(0.001f), "the left edge runs on from the right one");
                Assert.That(CloudShadows.Shade(along, 0f), Is.EqualTo(CloudShadows.Shade(along, 1f)).Within(0.001f), "the bottom edge runs on from the top one");
            }
        }

        [UnityTest]
        public IEnumerator Drifts_the_clouds_shadows_downwind_while_the_mountain_is_chosen()
        {
            yield return LoadResort(start: false);
            var light = sun.GetComponent<UniversalAdditionalLightData>();
            Assert.That(sun.cookie, Is.Not.Null, "the sun casts the clouds' shadows");

            Vector3 from = wind.Drift;
            Vector2 offset = light.lightCookieOffset;
            yield return new WaitForSeconds(0.5f);

            Vector3 travelled = wind.Drift - from;
            Assert.That(travelled.magnitude, Is.GreaterThan(1f), "the shadows travel, even before the game starts");
            Assert.That(Vector3.Angle(travelled, wind.Direction), Is.LessThan(0.1f), "they go the way the wind blows");
            Assert.That(travelled.y, Is.Zero, "and stay on the ground");
            Assert.That(light.lightCookieOffset, Is.Not.EqualTo(offset), "the sun's picture of the clouds moves with them");
        }

        [UnityTest]
        public IEnumerator Makes_the_plants_give_in_the_wind_and_nothing_else()
        {
            yield return LoadResort(start: true);

            var ground = GameObject.Find("Ground").GetComponent<MeshFilter>().sharedMesh;
            var groundNotes = new List<Vector4>();
            ground.GetUVs(1, groundNotes);
            Assert.That(groundNotes, Is.Empty, "the ground takes none of the wind");

            int swaying = 0;
            int still = 0;
            var notes = new List<Vector4>();
            var corners = new List<Vector3>();
            foreach (MeshFilter piece in GameObject.Find("Scenery").GetComponentsInChildren<MeshFilter>())
            {
                if (piece.sharedMesh == null) continue;
                piece.sharedMesh.GetUVs(1, notes);
                piece.sharedMesh.GetVertices(corners);
                if (notes.Count == 0) continue;

                Assert.That(notes.Count, Is.EqualTo(corners.Count));
                // Faces share no corner: two corners at one place must move as one, or the plant would come apart.
                var seen = new Dictionary<Vector3, Vector4>();
                for (int corner = 0; corner < corners.Count; corner++)
                {
                    Vector4 note = notes[corner];
                    if (note.x > 0f)
                    {
                        swaying++;
                        Assert.That(note.y, Is.InRange(0f, 1f), "a plant's beat");
                        Assert.That(note.z, Is.InRange(0.2f, 40f), "a plant's height in metres");
                    }
                    else still++;

                    if (seen.TryGetValue(corners[corner], out Vector4 other)) Assert.That(note, Is.EqualTo(other), $"corners at {corners[corner]} move together");
                    else seen.Add(corners[corner], note);
                }
            }

            Assert.That(swaying, Is.GreaterThan(1000), "trees and bushes sway");
            Assert.That(still, Is.GreaterThan(1000), "their feet, and the rocks, do not");
        }

        [UnityTest]
        public IEnumerator Dresses_the_land_in_a_shader_this_machine_can_draw()
        {
            yield return LoadResort(start: true);

            Material land = GameObject.Find("Ground").GetComponent<MeshRenderer>().sharedMaterial;
            Assert.That(land.shader.name, Is.EqualTo("Bike Park Resort/Land"));
            Assert.That(land.shader.isSupported, Is.True);
            Assert.That(land.FindPass("ShadowCaster"), Is.GreaterThanOrEqualTo(0), "the land still casts shadows");
            Assert.That(Shader.GetGlobalVector("_ResortWind").w, Is.GreaterThan(0f), "the wind reaches the shader");
        }
    }
}
