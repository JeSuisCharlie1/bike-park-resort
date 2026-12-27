using System;
using System.Collections;
using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Picks tools from the build bar the way a player would: with its buttons, which take
    /// pointer events at the place they are drawn, and with a virtual keyboard and mouse.
    /// </summary>
    public sealed class BuildBarTests : InputTestFixture
    {
        const string Resort = "Resort";
        const string ChosenClass = "build-bar__tool--chosen";

        Keyboard keyboard;
        Mouse mouse;
        Mountain mountain;
        NewGameScreen screen;
        BuildBar bar;
        TrailTool tool;
        MeshFilter preview;
        Camera cam;
        VisualElement root;
        Button trails;
        VisualElement hint;
        // Open ground by the base station.
        Vector3 meadow;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort(bool start = true)
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            screen = Object.FindAnyObjectByType<NewGameScreen>();
            bar = Object.FindAnyObjectByType<BuildBar>(FindObjectsInactive.Include);
            tool = Object.FindAnyObjectByType<TrailTool>(FindObjectsInactive.Include);
            cam = Camera.main;
            Assert.That(bar, Is.Not.Null);
            Assert.That(tool, Is.Not.Null);
            preview = tool.transform.Find("Preview").GetComponent<MeshFilter>();
            root = bar.GetComponent<UIDocument>().rootVisualElement.Q("buildBar");
            trails = root.Q<Button>("trails");
            hint = root.Q("hint");

            if (start) TestMountain.StartGameOn(mountain);
            else TestMountain.MakeOn(mountain);
            Assert.That(mountain.TryGetGround(mountain.Shape.BaseStation.x - 50f, mountain.Shape.BaseStation.z - 28f, out meadow), Is.True);
            // The bar is laid out.
            yield return null;
            yield return null;
        }

        public override void TearDown()
        {
            // Disable the scene's input actions before the fixture removes the virtual devices.
            foreach (GameObject sceneRoot in SceneManager.GetActiveScene().GetRootGameObjects()) Object.DestroyImmediate(sceneRoot);
            base.TearDown();
        }

        [UnityTest]
        public IEnumerator Stays_away_while_the_mountain_is_chosen()
        {
            yield return LoadResort(start: false);

            Assert.That(screen.IsOpen, Is.True);
            Assert.That(root.resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "no bar on the new-game screen");

            yield return Tap(keyboard.digit1Key);

            Assert.That(tool.enabled, Is.False, "and its key picks nothing");
        }

        [UnityTest]
        public IEnumerator Comes_up_with_nothing_in_hand_when_the_game_starts()
        {
            yield return LoadResort();

            Assert.That(root.resolvedStyle.display, Is.EqualTo(DisplayStyle.Flex));
            Assert.That(Shown(trails), Is.True, "the trails can be picked");
            Assert.That(trails.ClassListContains(ChosenClass), Is.False);
            Assert.That(Shown(hint), Is.False, "nothing to explain yet");
            Assert.That(bar.HasTrailTool, Is.False);

            yield return ClickAt(cam.WorldToScreenPoint(meadow));

            Assert.That(tool.Points, Is.Empty, "a click on the land draws nothing");
            Assert.That(preview.sharedMesh, Is.Null, "and nothing follows the pointer");
        }

        [UnityTest]
        public IEnumerator Hands_over_the_trail_tool_from_its_button()
        {
            yield return LoadResort();

            yield return Click(trails);

            Assert.That(bar.HasTrailTool, Is.True);
            Assert.That(trails.ClassListContains(ChosenClass), Is.True, "the tool in hand is the one marked");
            Assert.That(Shown(hint), Is.True, "and the bar says how to use it");

            yield return ClickAt(cam.WorldToScreenPoint(meadow));

            Assert.That(tool.Points, Has.Count.EqualTo(1), "a click on the land now places a trail's first point");
            Assert.That(preview.sharedMesh, Is.Not.Null);

            yield return Click(trails);

            Assert.That(bar.HasTrailTool, Is.False, "the same button puts the tool away");
            Assert.That(trails.ClassListContains(ChosenClass), Is.False);
            Assert.That(Shown(hint), Is.False);
            Assert.That(tool.Points, Is.Empty, "and the half-drawn trail goes with it");
            Assert.That(preview.sharedMesh, Is.Null);
        }

        [UnityTest]
        public IEnumerator Hands_over_the_trail_tool_from_the_keyboard()
        {
            yield return LoadResort();

            yield return Tap(keyboard.digit1Key);
            Assert.That(bar.HasTrailTool, Is.True);
            Assert.That(trails.ClassListContains(ChosenClass), Is.True);

            yield return Tap(keyboard.digit1Key);
            Assert.That(bar.HasTrailTool, Is.False);
        }

        [UnityTest]
        public IEnumerator Puts_the_tool_away_on_Escape_once_no_trail_is_being_drawn()
        {
            yield return LoadResort();
            bar.PickUpTrailTool();
            yield return ClickAt(cam.WorldToScreenPoint(meadow));
            Assert.That(tool.Points, Has.Count.EqualTo(1));

            yield return Tap(keyboard.escapeKey);

            Assert.That(tool.Points, Is.Empty, "Escape first drops the drawing");
            Assert.That(bar.HasTrailTool, Is.True, "and leaves the tool in hand");

            yield return Tap(keyboard.escapeKey);

            Assert.That(bar.HasTrailTool, Is.False, "pressed again, it puts the tool away");
            Assert.That(trails.ClassListContains(ChosenClass), Is.False);
        }

        [UnityTest]
        public IEnumerator Keeps_a_click_on_the_bar_from_reaching_the_land_behind_it()
        {
            yield return LoadResort();
            bar.PickUpTrailTool();
            yield return null;
            yield return null;

            // Bring open ground right behind the line that says how to use the tool.
            Object.FindAnyObjectByType<IsoCameraRig>().enabled = false;
            Vector2 onBar = ScreenRect(hint).center;
            cam.transform.position += meadow - cam.ScreenToWorldPoint(new Vector3(onBar.x, onBar.y, cam.WorldToScreenPoint(meadow).z));
            yield return null;
            Assert.That(mountain.TryPick(cam.ScreenPointToRay(onBar), out _), Is.True, "there is land behind the bar");
            Assert.That(UiInput.IsOver(onBar), Is.True);

            yield return ClickAt(onBar);

            Assert.That(tool.Points, Is.Empty, "the click was the bar's");
            Assert.That(bar.HasTrailTool, Is.True);
        }

        [UnityTest]
        public IEnumerator Names_its_tools_in_the_language_chosen()
        {
            yield return LoadResort();
            yield return LocalizationSettings.InitializationOperation;
            Locale before = LocalizationSettings.SelectedLocale;
            var name = trails.Q<Label>(className: "build-bar__tool-name");

            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("en");
            yield return Until(() => name.text == "Trails");

            LocalizationSettings.SelectedLocale = LocalizationSettings.AvailableLocales.GetLocale("fr");
            yield return Until(() => name.text == "Pistes");

            LocalizationSettings.SelectedLocale = before;
        }

        // ---------- Helpers ----------

        static bool Shown(VisualElement element) => element.resolvedStyle.display == DisplayStyle.Flex && element.worldBound.height > 0f;

        /// <summary>Where an element of the bar is, in pixels from the bottom left of the game's picture.</summary>
        static Rect ScreenRect(VisualElement element)
        {
            Rect bound = element.worldBound;
            float scale = Screen.width / element.panel.visualTree.worldBound.width;
            return new Rect(bound.xMin * scale, Screen.height - bound.yMax * scale, bound.width * scale, bound.height * scale);
        }

        /// <summary>Clicks in the middle of an element of the bar: whatever is on top there takes the click.</summary>
        IEnumerator Click(VisualElement element)
        {
            Vector2 middle = element.worldBound.center;
            // The pointer is there too: the panel clicks what it finds under it.
            Set(mouse.position, ScreenRect(element).center);
            yield return null;
            SendPointer(EventType.MouseDown, middle);
            yield return null;
            SendPointer(EventType.MouseUp, middle);
            yield return null;
            // The bar shows what is in hand.
            yield return null;
        }

        void SendPointer(EventType type, Vector2 panelPoint)
        {
            var click = new Event { type = type, mousePosition = panelPoint, button = 0, clickCount = 1 };
            using EventBase pointer = type == EventType.MouseDown ? PointerDownEvent.GetPooled(click) : PointerUpEvent.GetPooled(click);
            root.panel.visualTree.SendEvent(pointer);
        }

        IEnumerator ClickAt(Vector2 pointer)
        {
            Set(mouse.position, pointer);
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
            // The bar shows what is in hand.
            yield return null;
        }

        /// <summary>Waits for something that takes a moment, and fails the test if it never comes.</summary>
        static IEnumerator Until(Func<bool> happened)
        {
            float limit = Time.realtimeSinceStartup + 5f;
            while (!happened() && Time.realtimeSinceStartup < limit) yield return null;
            Assert.That(happened(), Is.True, "nothing happened in five seconds");
        }
    }
}
