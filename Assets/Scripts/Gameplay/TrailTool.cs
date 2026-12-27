using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Draws trails with the mouse. Each click on the land adds a point, and the trail curves
    /// through the points in the order they were placed; a preview follows the pointer.
    /// The player picks the tool up from the build bar; put away, it leaves nothing on the land.
    /// Click: add a point. Enter or a double click: build the trail.
    /// Backspace: take the last point back. Escape: drop the drawing.
    /// </summary>
    public sealed class TrailTool : MonoBehaviour
    {
        [SerializeField] Camera cam;
        [SerializeField] Mountain mountain;
        [SerializeField] TrailNetwork network;
        [Tooltip("Shows the trail being drawn.")]
        [SerializeField] MeshFilter preview;

        [Tooltip("Closest two points of a trail can be, in metres.")]
        [SerializeField] float minPointSpacing = 4f;
        [Tooltip("Longest pause between the two clicks of a double click, in seconds.")]
        [SerializeField] float doubleClickTime = 0.35f;
        [Tooltip("Furthest the pointer can move between the two clicks of a double click, in pixels.")]
        [SerializeField] float doubleClickSlack = 12f;

        readonly List<Vector3> points = new();
        // The placed points plus the one under the pointer: the trail a click would give.
        readonly List<Vector3> candidatePoints = new();

        InputAction pointerAction;
        InputAction clickAction;
        InputAction buildAction;
        InputAction undoAction;
        InputAction cancelAction;

        float lastClickTime = float.NegativeInfinity;
        Vector2 lastClickPointer;
        Mesh previewMesh;
        // What the preview was last drawn for.
        int shownPoints = -1;
        bool shownOnLand;
        Vector3 shownUnder;

        /// <summary>The points placed so far for the trail being drawn.</summary>
        public IReadOnlyList<Vector3> Points => points;

        void Awake()
        {
            pointerAction = new InputAction("Pointer", InputActionType.Value, "<Pointer>/position");
            clickAction = new InputAction("Add Point", InputActionType.Button, "<Mouse>/leftButton");
            buildAction = new InputAction("Build", InputActionType.Button);
            buildAction.AddBinding("<Keyboard>/enter");
            buildAction.AddBinding("<Keyboard>/numpadEnter");
            undoAction = new InputAction("Undo", InputActionType.Button, "<Keyboard>/backspace");
            cancelAction = new InputAction("Cancel", InputActionType.Button, "<Keyboard>/escape");
        }

        void OnEnable()
        {
            foreach (InputAction action in Actions()) action.Enable();
            network.Cleared += DropDrawing;
        }

        void OnDisable()
        {
            foreach (InputAction action in Actions()) action.Disable();
            network.Cleared -= DropDrawing;
            // Put away, the tool takes its drawing with it: the half-drawn trail and the post under the pointer.
            DropDrawing();
            if (preview != null) preview.sharedMesh = null;
        }

        /// <summary>Forgets the trail being drawn, and has the preview drawn again.</summary>
        void DropDrawing()
        {
            points.Clear();
            shownPoints = -1;
        }

        void OnDestroy()
        {
            foreach (InputAction action in Actions()) action.Dispose();
            if (previewMesh != null) Destroy(previewMesh);
        }

        void Update()
        {
            Vector2 pointer = pointerAction.ReadValue<Vector2>();
            Vector3 under = default;
            // A click on a panel is the panel's.
            bool onLand = !UiInput.IsOver(pointer) && cam.pixelRect.Contains(pointer) && mountain.TryPick(cam.ScreenPointToRay(pointer), out under);

            // The trail a click here would give, if a click here can add a point at all.
            Trail candidate = null;
            bool canAdd = onLand && (points.Count == 0 || Vector3.Distance(points[^1], under) >= minPointSpacing);
            if (canAdd && points.Count > 0)
            {
                candidatePoints.Clear();
                candidatePoints.AddRange(points);
                candidatePoints.Add(under);
                candidate = Trail.Through(candidatePoints, mountain);
                canAdd = network.CanBuild(candidate);
            }

            if (clickAction.WasPressedThisFrame())
            {
                bool doubleClick = Time.unscaledTime - lastClickTime <= doubleClickTime
                    && Vector2.Distance(pointer, lastClickPointer) <= doubleClickSlack;
                lastClickTime = Time.unscaledTime;
                lastClickPointer = pointer;

                if (doubleClick && points.Count >= 2) BuildTrail();
                else if (canAdd) points.Add(under);
            }

            if (buildAction.WasPressedThisFrame()) BuildTrail();
            if (undoAction.WasPressedThisFrame() && points.Count > 0) points.RemoveAt(points.Count - 1);
            if (cancelAction.WasPressedThisFrame()) points.Clear();

            ShowPreview(onLand, under, candidate);
        }

        void BuildTrail()
        {
            if (points.Count < 2) return;
            network.Build(points);
            points.Clear();
        }

        void ShowPreview(bool onLand, Vector3 under, Trail candidate)
        {
            // Redraw only when something moved.
            if (points.Count == shownPoints && onLand == shownOnLand && (!onLand || Vector3.Distance(under, shownUnder) < 0.05f)) return;
            shownPoints = points.Count;
            shownOnLand = onLand;
            shownUnder = under;

            var mesh = new LowPolyMeshBuilder();
            foreach (Vector3 point in points) TrailMesh.AddPost(mesh, point);
            if (onLand) TrailMesh.AddPost(mesh, under);

            // Up to the pointer when a click there would work, greyed out when it would not;
            // through the placed points alone when the pointer is elsewhere.
            if (candidate != null) TrailMesh.AddTrail(mesh, candidate, network.CanBuild(candidate) ? Swatch.Sand : Swatch.Rock);
            else if (points.Count >= 2) TrailMesh.AddTrail(mesh, Trail.Through(points, mountain), Swatch.Sand);

            if (previewMesh != null) Destroy(previewMesh);
            previewMesh = mesh.ToMesh("Trail Preview");
            preview.sharedMesh = previewMesh;
        }

        InputAction[] Actions() => new[] { pointerAction, clickAction, buildAction, undoAction, cancelAction };
    }
}
