using System;
using System.Collections;
using BikeParkResort.Gameplay;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization.Settings;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace BikeParkResort.Tests
{
    /// <summary>
    /// Sets up a game on the screen it starts on: moves the gauges, types a seed, draws other
    /// maps, then starts. Clicks on the panel are sent to it as pointer events at the place
    /// a player would click: the interface takes nothing from the mouse itself while the
    /// Editor running the tests is not the window in front.
    /// </summary>
    public sealed class NewGameScreenTests : InputTestFixture
    {
        const string Resort = "Resort";

        Keyboard keyboard;
        Mouse mouse;
        Mountain mountain;
        NewGameScreen screen;
        TrailTool tool;
        BuildBar bar;
        IsoCameraRig rig;
        Camera cam;
        VisualElement root;

        // UnitySetUp runs before the fixture's SetUp resets the input system, so each test
        // loads the scene itself, and the scene goes away before the fixture's TearDown.
        IEnumerator LoadResort()
        {
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            yield return SceneManager.LoadSceneAsync(Resort);
            mountain = Object.FindAnyObjectByType<Mountain>();
            screen = Object.FindAnyObjectByType<NewGameScreen>();
            tool = Object.FindAnyObjectByType<TrailTool>(FindObjectsInactive.Include);
            bar = Object.FindAnyObjectByType<BuildBar>(FindObjectsInactive.Include);
            rig = Object.FindAnyObjectByType<IsoCameraRig>();
            cam = Camera.main;
            Assert.That(screen, Is.Not.Null);
            root = screen.GetComponent<UIDocument>().rootVisualElement;
            // The panel is laid out, and the view has made room for it.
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
        public IEnumerator Opens_on_the_mountain_the_game_drew_and_holds_the_trail_tool()
        {
            yield return LoadResort();

            Assert.That(screen.IsOpen, Is.True);
            Assert.That(root.Q<IntegerField>("seed").value, Is.EqualTo(mountain.Seed));
            Assert.That(root.Q<SliderInt>("summits").value, Is.EqualTo(mountain.Settings.Summits));
            Assert.That(root.Q<Label>("summitsValue").text, Is.EqualTo(mountain.Settings.Summits.ToString()));
            Assert.That(root.Q<Slider>("relief").value, Is.EqualTo(mountain.Settings.Relief));
            Assert.That(root.Q<Slider>("forest").value, Is.EqualTo(mountain.Settings.Forest));
            Assert.That(Chosen(root.Q<ToggleButtonGroup>("water")), Is.EqualTo((int)mountain.Settings.Water));
            Assert.That(root.Q<Button>("start").enabledSelf, Is.True, "a mountain that can be played on can be started on");
            Assert.That(root.Q<Label>("warning").resolvedStyle.display, Is.EqualTo(DisplayStyle.None));

            Assert.That(tool.enabled, Is.False, "no trail on a mountain the player may still change");
            Assert.That(bar.enabled, Is.False, "and nothing to build with");
            yield return ClickAt(cam.WorldToScreenPoint(mountain.Shape.BaseStation));
            Assert.That(tool.Points, Is.Empty);
        }

        [UnityTest]
        public IEnumerator Frames_the_mountain_beside_the_panel()
        {
            yield return LoadResort();

            float panelEdge = ScreenRect(root.Q("panel")).xMax;
            Assert.That(panelEdge, Is.InRange(Screen.width * 0.1f, Screen.width * 0.6f));
            float leftmost = float.MaxValue;
            foreach (Vector3 point in mountain.Outline())
            {
                Vector3 seen = cam.WorldToScreenPoint(point);
                leftmost = Mathf.Min(leftmost, seen.x);
                Assert.That(seen.x, Is.InRange(panelEdge, Screen.width), "the mountain shows beside the panel, not behind it");
                Assert.That(seen.y, Is.InRange(0f, Screen.height));
            }

            Assert.That(leftmost, Is.LessThan(panelEdge + Screen.width * 0.25f), "and takes the room the panel leaves");
        }

        [UnityTest]
        public IEnumerator Remakes_the_mountain_when_a_gauge_settles()
        {
            yield return LoadResort();
            int seed = mountain.Seed;
            MountainShape before = mountain.Shape;

            root.Q<Slider>("relief").value = 1f;
            root.Q<Slider>("forest").value = 0.1f;
            root.Q<SliderInt>("summits").value = 3;
            yield return null;

            Assert.That(mountain.Shape, Is.SameAs(before), "not at every step of a gauge");
            Assert.That(root.Q<Label>("summitsValue").text, Is.EqualTo("3"));

            yield return Until(() => mountain.Shape != before);

            Assert.That(mountain.Seed, Is.EqualTo(seed), "the same seed, asked for something else");
            Assert.That(mountain.Settings.Relief, Is.EqualTo(1f));
            Assert.That(mountain.Settings.Forest, Is.EqualTo(0.1f).Within(0.0001f));
            Assert.That(mountain.Settings.Summits, Is.EqualTo(3));
            Assert.That(mountain.Shape.Summits, Has.Count.EqualTo(3));
            Assert.That(mountain.Settings.Water, Is.EqualTo(before.Settings.Water), "what was not touched stays");
            Assert.That(root.Q<Slider>("relief").value, Is.EqualTo(1f), "the gauges stay where the player put them");
        }

        [UnityTest]
        public IEnumerator Takes_the_water_away_when_none_is_chosen()
        {
            yield return LoadResort();
            MountainShape before = mountain.Shape;
            Assert.That(before.Settings.Water, Is.EqualTo(WaterFeatures.LakeAndStream));

            yield return Click(root.Q<Button>("waterNone"));
            yield return Until(() => mountain.Shape != before);

            Assert.That(mountain.Settings.Water, Is.EqualTo(WaterFeatures.None));
            Assert.That(Chosen(root.Q<ToggleButtonGroup>("water")), Is.EqualTo(0));
            Assert.That(GameObject.Find("Water").GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.Zero);
        }

        [UnityTest]
        public IEnumerator Makes_the_mountain_of_a_typed_seed()
        {
            yield return LoadResort();
            MountainSettings settings = mountain.Settings;
            IntegerField seed = root.Q<IntegerField>("seed");

            seed.value = 21;

            Assert.That(mountain.Seed, Is.EqualTo(21), "a typed seed needs no settling");
            Assert.That(mountain.Settings, Is.EqualTo(settings));
            Assert.That(mountain.Shape.Summit, Is.EqualTo(MountainShape.Generate(mountain.Shape.Size, 21, settings).Summit), "the same seed, the same mountain");

            seed.value = 5_000_000;

            Assert.That(mountain.Seed, Is.EqualTo(Mountain.HighestSeed), "a seed out of range is brought back in");
            Assert.That(seed.value, Is.EqualTo(Mountain.HighestSeed), "and the field says which one was used");
            yield return null;
        }

        [UnityTest]
        public IEnumerator Draws_another_map_on_the_button_and_on_R()
        {
            yield return LoadResort();
            MountainSettings settings = mountain.Settings;
            int first = mountain.Seed;

            yield return Click(root.Q<Button>("newMap"));

            int second = mountain.Seed;
            Assert.That(second, Is.Not.EqualTo(first));
            Assert.That(mountain.Settings, Is.EqualTo(settings), "the same settings, another draw");
            Assert.That(root.Q<IntegerField>("seed").value, Is.EqualTo(second));

            yield return Tap(keyboard.rKey);

            int third = mountain.Seed;
            Assert.That(third, Is.Not.EqualTo(second));
            Assert.That(root.Q<IntegerField>("seed").value, Is.EqualTo(third));

            // R is a letter like any other while the player is typing a seed.
            yield return Click(root.Q<IntegerField>("seed"));
            yield return Tap(keyboard.rKey);
            Assert.That(mountain.Seed, Is.EqualTo(third));
        }

        [UnityTest]
        public IEnumerator Starts_the_game_on_the_mountain_shown()
        {
            yield return LoadResort();
            int started = 0;
            screen.Started += () => started++;
            root.Q<Slider>("forest").value = 0.9f;
            yield return null;

            yield return Click(root.Q<Button>("start"));

            Assert.That(screen.IsOpen, Is.False);
            Assert.That(started, Is.EqualTo(1));
            Assert.That(mountain.Settings.Forest, Is.EqualTo(0.9f).Within(0.0001f), "the game starts on what the gauges showed, settled or not");
            Assert.That(root.Q("newGameScreen").resolvedStyle.display, Is.EqualTo(DisplayStyle.None), "the screen is gone");
            Assert.That(bar.isActiveAndEnabled, Is.True, "the build bar comes up");
            Assert.That(tool.enabled, Is.False, "nothing is in hand until the player picks a tool");

            // The mountain is the game's from now on.
            int seed = mountain.Seed;
            MountainShape shape = mountain.Shape;
            yield return Tap(keyboard.rKey);
            screen.DrawNewMap();
            Assert.That(mountain.Seed, Is.EqualTo(seed));
            Assert.That(mountain.Shape, Is.SameAs(shape));

            // The view glides to the whole screen: where a game without a panel would start.
            yield return new WaitForSecondsRealtime(1.2f);
            Vector3 glidedTo = cam.transform.position;
            float glidedSize = cam.orthographicSize;
            rig.SnapToStart();
            Assert.That(Vector3.Distance(glidedTo, cam.transform.position), Is.LessThan(2f));
            Assert.That(glidedSize, Is.EqualTo(cam.orthographicSize).Within(1f));
            foreach (Vector3 point in mountain.Outline())
            {
                Vector3 seen = cam.WorldToViewportPoint(point);
                Assert.That(seen.x, Is.InRange(0f, 1f));
                Assert.That(seen.y, Is.InRange(0f, 1f));
            }

            bar.PickUpTrailTool();
            Vector3 station = mountain.Shape.BaseStation;
            yield return ClickAt(cam.WorldToScreenPoint(station));
            Assert.That(tool.Points, Has.Count.EqualTo(1), "with the trails picked, a click on the land places a trail's first point");
        }

        [UnityTest]
        public IEnumerator Keeps_the_wheel_over_the_panel_from_zooming_the_view()
        {
            yield return LoadResort();
            float size = cam.orthographicSize;

            Set(mouse.position, ScreenRect(root.Q("panel")).center);
            yield return null;
            Set(mouse.scroll, new Vector2(0f, 1f));
            yield return null;
            Set(mouse.scroll, Vector2.zero);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(cam.orthographicSize, Is.EqualTo(size).Within(0.01f), "the wheel over the panel is the panel's");

            Set(mouse.position, cam.WorldToScreenPoint(mountain.Shape.BaseStation));
            yield return null;
            Set(mouse.scroll, new Vector2(0f, 1f));
            yield return null;
            Set(mouse.scroll, Vector2.zero);
            yield return new WaitForSecondsRealtime(0.3f);
            Assert.That(cam.orthographicSize, Is.LessThan(size * 0.95f), "over the mountain it zooms in");
        }

        [UnityTest]
        public IEnumerator Shows_its_texts_in_the_language_chosen()
        {
            yield return LoadResort();
            yield return LocalizationSettings.InitializationOperation;
            var title = root.Q<Label>("title");
            var start = root.Q<Button>("start");
            var lake = root.Q<Button>("waterLake");

            yield return Click(root.Q<Button>("languageEnglish"));
            yield return Until(() => start.text == "Start");

            Assert.That(LocalizationSettings.SelectedLocale.Identifier.Code, Is.EqualTo("en"));
            Assert.That(title.text, Is.EqualTo("New game"));
            Assert.That(lake.text, Is.EqualTo("Lake"));

            yield return Click(root.Q<Button>("languageFrench"));
            yield return Until(() => start.text == "Commencer");

            Assert.That(LocalizationSettings.SelectedLocale.Identifier.Code, Is.EqualTo("fr"));
            Assert.That(title.text, Is.EqualTo("Nouvelle partie"));
            Assert.That(lake.text, Is.EqualTo("Lac"));
            Assert.That(Chosen(root.Q<ToggleButtonGroup>("languages")), Is.EqualTo(0), "the language in use is the one marked");
        }

        // ---------- Helpers ----------

        /// <summary>Where an element of the screen is, in pixels from the bottom left of the game's picture.</summary>
        static Rect ScreenRect(VisualElement element)
        {
            Rect bound = element.worldBound;
            float scale = Screen.width / element.panel.visualTree.worldBound.width;
            return new Rect(bound.xMin * scale, Screen.height - bound.yMax * scale, bound.width * scale, bound.height * scale);
        }

        /// <summary>Clicks in the middle of an element of the screen: whatever is on top there takes the click.</summary>
        IEnumerator Click(VisualElement element)
        {
            Vector2 middle = element.worldBound.center;
            SendPointer(EventType.MouseDown, middle);
            yield return null;
            SendPointer(EventType.MouseUp, middle);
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
        }

        /// <summary>Waits for something that takes a moment, and fails the test if it never comes.</summary>
        static IEnumerator Until(Func<bool> happened)
        {
            float limit = Time.realtimeSinceStartup + 5f;
            while (!happened() && Time.realtimeSinceStartup < limit) yield return null;
            Assert.That(happened(), Is.True, "nothing happened in five seconds");
        }

        static int Chosen(ToggleButtonGroup group)
        {
            ToggleButtonGroupState state = group.value;
            for (int option = 0; option < state.length; option++)
            {
                if (state[option]) return option;
            }

            return -1;
        }
    }
}
