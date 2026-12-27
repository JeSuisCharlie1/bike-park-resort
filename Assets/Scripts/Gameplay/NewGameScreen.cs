using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Localization;
using UnityEngine.Localization.Settings;
using UnityEngine.UIElements;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The screen a game starts on. The player sets what the mountain is like, types a seed
    /// or draws another map, and watches the mountain change beside the panel. Starting the
    /// game closes the screen: from then on the mountain is the game's and changes no more.
    /// New map: the button, or R.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class NewGameScreen : MonoBehaviour
    {
        const string ClosedClass = "new-game--closed";
        const string WarningShownClass = "new-game__warning--shown";
        // In the order of their buttons.
        static readonly string[] Languages = { "fr", "en" };

        [SerializeField] Mountain mountain;
        [Tooltip("Frames the mountain beside the panel rather than behind it.")]
        [SerializeField] IsoCameraRig rig;
        [Tooltip("What only works once the game has started, such as the trail tool.")]
        [SerializeField] Behaviour[] heldUntilStart = Array.Empty<Behaviour>();
        [Tooltip("How long after a gauge last moved the mountain is made again, in seconds. Dragging a gauge does not remake it at every step.")]
        [SerializeField, Min(0f)] float settleTime = 0.2f;

        VisualElement root;
        VisualElement panel;
        SliderInt summits;
        Label summitsValue;
        Slider relief;
        Slider forest;
        ToggleButtonGroup water;
        IntegerField seed;
        Button newMap;
        Label warning;
        Button start;
        ToggleButtonGroup languages;

        InputAction newMapAction;
        // A gauge has moved and the mountain does not show it yet.
        bool stale;
        float remakeTime;

        /// <summary>Whether the player is still choosing the mountain. Closed, the game is on.</summary>
        public bool IsOpen { get; private set; }

        /// <summary>The player has started the game on the mountain shown.</summary>
        public event Action Started;

        void Awake()
        {
            newMapAction = new InputAction("New Map", InputActionType.Button, "<Keyboard>/r");
        }

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement.Q("newGameScreen");
            panel = root.Q("panel");
            summits = root.Q<SliderInt>("summits");
            summitsValue = root.Q<Label>("summitsValue");
            relief = root.Q<Slider>("relief");
            forest = root.Q<Slider>("forest");
            water = root.Q<ToggleButtonGroup>("water");
            seed = root.Q<IntegerField>("seed");
            newMap = root.Q<Button>("newMap");
            warning = root.Q<Label>("warning");
            start = root.Q<Button>("start");
            languages = root.Q<ToggleButtonGroup>("languages");

            summits.RegisterValueChangedCallback(OnGaugeMoved);
            relief.RegisterValueChangedCallback(OnGaugeMoved);
            forest.RegisterValueChangedCallback(OnGaugeMoved);
            water.RegisterValueChangedCallback(OnGaugeMoved);
            seed.RegisterValueChangedCallback(OnSeedTyped);
            languages.RegisterValueChangedCallback(OnLanguageChosen);
            newMap.clicked += DrawNewMap;
            start.clicked += Begin;
            panel.RegisterCallback<GeometryChangedEvent>(OnPanelLaidOut);

            mountain.Rebuilt += ShowMountain;
            LocalizationSettings.SelectedLocaleChanged += ShowLanguage;
            LocalizationSettings.SelectedLocaleAsync.Completed += selected => ShowLanguage(selected.Result);
            UiInput.Claim(root);
            newMapAction.Enable();
            Open();
        }

        void OnDisable()
        {
            newMapAction.Disable();
            UiInput.Release(root);
            LocalizationSettings.SelectedLocaleChanged -= ShowLanguage;
            mountain.Rebuilt -= ShowMountain;
            newMap.clicked -= DrawNewMap;
            start.clicked -= Begin;
        }

        void OnDestroy() => newMapAction.Dispose();

        void Update()
        {
            if (!IsOpen) return;

            if (newMapAction.WasPressedThisFrame() && !UiInput.IsTyping) DrawNewMap();
            if (stale && Time.unscaledTime >= remakeTime) Remake(mountain.Seed);
        }

        /// <summary>Makes another mountain with the settings the gauges show.</summary>
        public void DrawNewMap()
        {
            if (IsOpen) Remake(Mountain.NewSeed());
        }

        /// <summary>Starts the game on the mountain shown, if it can be played on.</summary>
        public void Begin()
        {
            if (!IsOpen) return;
            // A gauge moved an instant ago: the game starts on what the gauges show.
            if (stale) Remake(mountain.Seed);
            if (!mountain.Shape.IsPlayable) return;

            IsOpen = false;
            root.AddToClassList(ClosedClass);
            foreach (Behaviour held in heldUntilStart) held.enabled = true;
            // The panel is gone: the mountain takes the whole screen.
            if (rig != null) rig.KeepClearOf(0f, glide: true);
            Started?.Invoke();
        }

        void Open()
        {
            IsOpen = true;
            stale = false;
            root.RemoveFromClassList(ClosedClass);
            foreach (Behaviour held in heldUntilStart) held.enabled = false;
            ShowMountain();
        }

        void Remake(int newSeed)
        {
            stale = false;
            mountain.Generate(Mathf.Clamp(newSeed, Mountain.LowestSeed, Mountain.HighestSeed), Asked());
        }

        MountainSettings Asked() => new()
        {
            Summits = summits.value,
            Relief = relief.value,
            Forest = forest.value,
            Water = (WaterFeatures)Mathf.Max(Chosen(water), 0),
        };

        void OnGaugeMoved<T>(ChangeEvent<T> change)
        {
            summitsValue.text = summits.value.ToString();
            stale = true;
            remakeTime = Time.unscaledTime + settleTime;
        }

        void OnSeedTyped(ChangeEvent<int> typed) => Remake(typed.newValue);

        /// <summary>Shows the mountain as it is: its seed, its settings, and whether it can be played on.</summary>
        void ShowMountain()
        {
            // Not under the player's hand: a gauge that has moved since keeps what it was given.
            if (!stale)
            {
                MountainSettings shown = mountain.Settings;
                summits.SetValueWithoutNotify(shown.Summits);
                relief.SetValueWithoutNotify(shown.Relief);
                forest.SetValueWithoutNotify(shown.Forest);
                Choose(water, (int)shown.Water, 3);
                summitsValue.text = shown.Summits.ToString();
            }

            seed.SetValueWithoutNotify(mountain.Seed);
            bool playable = mountain.Shape.IsPlayable;
            warning.EnableInClassList(WarningShownClass, !playable);
            start.SetEnabled(playable);
        }

        void OnPanelLaidOut(GeometryChangedEvent laidOut)
        {
            if (!IsOpen || rig == null) return;

            float width = panel.panel.visualTree.worldBound.width;
            if (width > 0f) rig.KeepClearOf(panel.worldBound.xMax / width, glide: false);
        }

        void OnLanguageChosen(ChangeEvent<ToggleButtonGroupState> chosen)
        {
            int language = Chosen(languages);
            if (language < 0) return;

            Locale locale = LocalizationSettings.AvailableLocales.GetLocale(Languages[language]);
            if (locale != null) LocalizationSettings.SelectedLocale = locale;
        }

        void ShowLanguage(Locale locale)
        {
            if (locale == null) return;

            int language = Array.IndexOf(Languages, locale.Identifier.Code);
            if (language >= 0) Choose(languages, language, Languages.Length);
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

        static void Choose(ToggleButtonGroup group, int option, int options)
        {
            group.SetValueWithoutNotify(new ToggleButtonGroupState(1UL << option, options));
        }
    }
}
