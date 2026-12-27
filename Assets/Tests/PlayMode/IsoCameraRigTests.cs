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
    /// Drives the resort's camera with a virtual keyboard and mouse, the way a player would:
    /// the whole resort in frame at the start, then sliding, turning and zooming.
    /// </summary>
    public sealed class IsoCameraRigTests : InputTestFixture
    {
        const string Resort = "Resort";

        Keyboard keyboard;
        Mouse mouse;
        Mountain mountain;
        IsoCameraRig rig;
        Camera cam;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            rig = Object.FindAnyObjectByType<IsoCameraRig>();
            cam = Camera.main;
            Assert.That(mountain, Is.Not.Null);
            Assert.That(rig, Is.Not.Null);
            TestMountain.StartGameOn(mountain);
            // Park the pointer in the middle of the view: a zoom then leaves the focus where it is.
            Set(mouse.position, cam.pixelRect.center);
            yield return null;
        }

        public override void TearDown()
        {
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(root);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Starts_with_the_whole_resort_in_frame()
        {
            yield return LoadResort();

            Assert.That(cam.orthographic, Is.True);
            foreach (Vector3 point in mountain.Outline())
            {
                Vector3 seen = cam.WorldToViewportPoint(point);
                Assert.That(seen.x, Is.InRange(0f, 1f), $"{point} is off the side of the view");
                Assert.That(seen.y, Is.InRange(0f, 1f), $"{point} is off the top or bottom of the view");
                Assert.That(seen.z, Is.GreaterThan(cam.nearClipPlane).And.LessThan(cam.farClipPlane), $"{point} is clipped");
            }
        }

        [UnityTest]
        public IEnumerator Slides_the_way_the_keys_point()
        {
            yield return LoadResort();
            Vector3 start = rig.transform.position;

            yield return Hold(keyboard.dKey, 0.4f);
            Vector3 afterRight = rig.transform.position;
            Assert.That(Vector3.Dot(afterRight - start, cam.transform.right), Is.GreaterThan(10f), "D slides the view to the right");

            yield return Hold(keyboard.wKey, 0.4f);
            Vector3 away = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            Assert.That(Vector3.Dot(rig.transform.position - afterRight, away), Is.GreaterThan(10f), "W slides the view away from the player");
            Assert.That(rig.transform.position.y, Is.EqualTo(mountain.HeightAt(rig.transform.position.x, rig.transform.position.z)).Within(1.5f),
                "the view looks at a point on the ground");
        }

        [UnityTest]
        public IEnumerator Never_slides_off_the_land()
        {
            yield return LoadResort();

            yield return Hold(keyboard.dKey, 3f);

            float half = mountain.Shape.HalfSize;
            Assert.That(Mathf.Abs(rig.transform.position.x), Is.LessThanOrEqualTo(half + 0.01f));
            Assert.That(Mathf.Abs(rig.transform.position.z), Is.LessThanOrEqualTo(half + 0.01f));
        }

        [UnityTest]
        public IEnumerator Turns_around_the_point_it_looks_at()
        {
            yield return LoadResort();
            Vector3 start = rig.transform.position;
            float startYaw = cam.transform.eulerAngles.y;

            yield return Hold(keyboard.eKey, 0.5f);

            Assert.That(Mathf.DeltaAngle(startYaw, cam.transform.eulerAngles.y), Is.GreaterThan(20f), "E turns the view clockwise");
            Assert.That(Vector3.Distance(rig.transform.position, start), Is.LessThan(0.01f), "turning does not slide the view");
            Assert.That(cam.WorldToViewportPoint(start).x, Is.EqualTo(0.5f).Within(0.001f));
            Assert.That(cam.WorldToViewportPoint(start).y, Is.EqualTo(0.5f).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator Zooms_on_the_point_under_the_pointer()
        {
            yield return LoadResort();
            float startSize = cam.orthographicSize;

            // Aim at a place well off-centre, and remember what the pointer is over.
            var aim = new Vector2(0.75f, 0.65f);
            Set(mouse.position, new Vector2(cam.pixelRect.xMin + cam.pixelWidth * aim.x, cam.pixelRect.yMin + cam.pixelHeight * aim.y));
            yield return null;
            float depth = Vector3.Dot(rig.transform.position - cam.transform.position, cam.transform.forward);
            Vector3 under = cam.ViewportToWorldPoint(new Vector3(aim.x, aim.y, depth));
            float height = rig.transform.position.y;

            for (int notch = 0; notch < 4; notch++)
            {
                Set(mouse.scroll, new Vector2(0f, 1f));
                yield return null;
            }

            yield return new WaitForSeconds(0.6f);

            Assert.That(cam.orthographicSize, Is.LessThan(startSize * 0.6f), "scrolling up zooms in");
            // The view rides the ground as it slides: the place is looked for as much higher as the view went.
            Vector3 seen = cam.WorldToViewportPoint(under + Vector3.up * (rig.transform.position.y - height));
            Assert.That(seen.x, Is.EqualTo(aim.x).Within(0.06f), "the place under the pointer stays under it");
            Assert.That(seen.y, Is.EqualTo(aim.y).Within(0.06f), "the place under the pointer stays under it");
        }

        [UnityTest]
        public IEnumerator Stops_zooming_at_both_ends()
        {
            yield return LoadResort();
            float startSize = cam.orthographicSize;

            yield return Scroll(-1f, 40);
            Assert.That(cam.orthographicSize, Is.GreaterThanOrEqualTo(startSize).And.LessThan(startSize * 1.3f), "zooming out stops a little past the full view");

            yield return Scroll(1f, 60);
            Assert.That(cam.orthographicSize, Is.InRange(5f, 30f), "zooming in stops at a close view");
        }

        IEnumerator Hold(UnityEngine.InputSystem.Controls.KeyControl key, float seconds)
        {
            Press(key);
            yield return new WaitForSeconds(seconds);
            Release(key);
            // Let the view catch up with where it was sent.
            yield return new WaitForSeconds(0.6f);
        }

        IEnumerator Scroll(float direction, int notches)
        {
            for (int notch = 0; notch < notches; notch++)
            {
                Set(mouse.scroll, new Vector2(0f, direction));
                yield return null;
            }

            yield return new WaitForSeconds(0.6f);
        }
    }
}
