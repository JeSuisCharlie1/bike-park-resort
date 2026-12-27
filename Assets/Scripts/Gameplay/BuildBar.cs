using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The bar along the bottom of the view, where the player picks what to build. It comes
    /// up when the game starts. Nothing is in hand at first, and a click on the land does
    /// nothing; picking the trails hands over the trail tool, and a line above the bar says
    /// how to use it.
    /// Trails: the button, or 1. Escape: put the tool away, once no trail is being drawn.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class BuildBar : MonoBehaviour
    {
        const string ShownClass = "build-bar--shown";
        const string ChosenClass = "build-bar__tool--chosen";
        const string HintShownClass = "build-bar__hint--shown";

        [SerializeField] TrailTool trailTool;

        VisualElement root;
        Button trails;
        VisualElement hint;

        InputAction trailsAction;
        InputAction putAwayAction;
        // Whether a trail was being drawn when the last frame ended.
        bool wasDrawing;

        /// <summary>Whether the player has the trail tool in hand.</summary>
        public bool HasTrailTool => trailTool.enabled;

        void Awake()
        {
            trailsAction = new InputAction("Trails", InputActionType.Button);
            trailsAction.AddBinding("<Keyboard>/1");
            trailsAction.AddBinding("<Keyboard>/numpad1");
            putAwayAction = new InputAction("Put Away", InputActionType.Button, "<Keyboard>/escape");
        }

        void OnEnable()
        {
            root = GetComponent<UIDocument>().rootVisualElement.Q("buildBar");
            trails = root.Q<Button>("trails");
            hint = root.Q("hint");

            trails.clicked += ToggleTrailTool;
            UiInput.Claim(root);
            trailsAction.Enable();
            putAwayAction.Enable();
            root.AddToClassList(ShownClass);
            ShowTool();
        }

        void OnDisable()
        {
            PutAway();
            root.RemoveFromClassList(ShownClass);
            putAwayAction.Disable();
            trailsAction.Disable();
            UiInput.Release(root);
            trails.clicked -= ToggleTrailTool;
        }

        void OnDestroy()
        {
            trailsAction.Dispose();
            putAwayAction.Dispose();
        }

        void Update()
        {
            if (trailsAction.WasPressedThisFrame() && !UiInput.IsTyping) ToggleTrailTool();
            // Escape first drops the trail being drawn, which is the tool's own business; pressed again, it puts the tool away.
            if (putAwayAction.WasPressedThisFrame() && !wasDrawing) PutAway();
        }

        void LateUpdate()
        {
            wasDrawing = trailTool.enabled && trailTool.Points.Count > 0;
        }

        /// <summary>Hands the trail tool to the player: clicks on the land now draw a trail.</summary>
        public void PickUpTrailTool()
        {
            if (!isActiveAndEnabled) return;

            trailTool.enabled = true;
            ShowTool();
        }

        /// <summary>Takes back whatever tool the player has in hand, and the trail being drawn with it.</summary>
        public void PutAway()
        {
            if (trailTool != null) trailTool.enabled = false;
            wasDrawing = false;
            ShowTool();
        }

        void ToggleTrailTool()
        {
            if (HasTrailTool) PutAway();
            else PickUpTrailTool();
        }

        void ShowTool()
        {
            bool inHand = trailTool != null && trailTool.enabled;
            trails.EnableInClassList(ChosenClass, inHand);
            hint.EnableInClassList(HintShownClass, inHand);
        }
    }
}
