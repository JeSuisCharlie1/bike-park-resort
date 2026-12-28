using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// Draws trails with the mouse. Each click on the land adds a point, and the trail is built
    /// up to it there and then, curving through the points in the order they were placed; a
    /// preview of the next stretch follows the pointer, bridge included where it would pass
    /// over water.
    /// The player picks the tool up from the build bar; put away, it leaves only what was built.
    /// Click: build the trail on to a new point. Enter, Escape or a double click: finish the trail.
    /// Backspace: take the last point back, and the stretch built to it.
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

        // How far above the built trail the preview is drawn, in metres: the two overlap where a new point bends the last stretch.
        const float PreviewLift = 0.08f;

        readonly List<Vector3> points = new();
        // What is built of the trail being drawn. None until it has two points.
        Trail drawn;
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

        /// <summary>The points placed so far for the trail being drawn. Finishing the trail empties them.</summary>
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
            // Put away, the tool leaves what it built and takes the rest with it: the posts and the stretch under the pointer.
            DropDrawing();
            if (preview != null) preview.sharedMesh = null;
        }

        /// <summary>Lets go of the trail being drawn, which stays as built, and has the preview drawn again.</summary>
        void DropDrawing()
        {
            FinishTrail();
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

                // The first click of the pair has already built up to here.
                if (doubleClick && points.Count >= 2) FinishTrail();
                else if (canAdd) AddPoint(under);
            }

            if (buildAction.WasPressedThisFrame() || cancelAction.WasPressedThisFrame()) FinishTrail();
            if (undoAction.WasPressedThisFrame()) TakePointBack();

            ShowPreview(onLand, under, candidate);
        }

        /// <summary>Places a point, and builds the trail up to it.</summary>
        void AddPoint(Vector3 point)
        {
            points.Add(point);
            // One point is only where the trail will start.
            if (points.Count < 2) return;

            Trail laid = drawn == null ? network.Build(points) : network.LayAgain(drawn, points);
            if (laid == null) points.RemoveAt(points.Count - 1);
            else drawn = laid;
        }

        /// <summary>Takes the last point back, and with it the stretch of trail built to it.</summary>
        void TakePointBack()
        {
            if (points.Count == 0) return;

            points.RemoveAt(points.Count - 1);
            if (drawn == null) return;

            if (points.Count >= 2)
            {
                drawn = network.LayAgain(drawn, points) ?? drawn;
            }
            else
            {
                network.Remove(drawn);
                drawn = null;
            }
        }

        /// <summary>The trail being drawn is done: the next click starts another.</summary>
        void FinishTrail()
        {
            points.Clear();
            drawn = null;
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

            // What a click here would build: the stretch to the pointer, and the one before
            // it, which bends to meet the new point. The rest of the trail is built already.
            if (candidate != null)
            {
                int from = candidate.StationOf(Mathf.Max(points.Count - 2, 0));
                int to = candidate.StationCount - 1;
                TrailMesh.AddEarth(mesh, candidate, from, to, Swatch.Sand, PreviewLift);
                TrailMesh.AddBridges(mesh, candidate, from, to, Swatch.Sand, PreviewLift);
            }

            if (previewMesh != null) Destroy(previewMesh);
            previewMesh = mesh.ToMesh("Trail Preview");
            preview.sharedMesh = previewMesh;
        }

        InputAction[] Actions() => new[] { pointerAction, clickAction, buildAction, undoAction, cancelAction };
    }
}
