using UnityEngine;
using UnityEngine.InputSystem;

namespace BikeParkResort.Gameplay
{
    /// <summary>
    /// The resort's isometric camera: an orthographic view tilted down at the land, which the
    /// player slides, turns and zooms. It always looks at a point on the ground, so turning
    /// spins the view around what is in the middle of the screen.
    /// Slide: WASD or the arrows, or drag with the middle mouse button.
    /// Turn: Q and E, or drag with the right mouse button. Zoom: the scroll wheel.
    /// Keys are read by position, so an AZERTY keyboard slides with ZQSD and turns with A and E.
    /// </summary>
    public sealed class IsoCameraRig : MonoBehaviour
    {
        const float StandoffMargin = 20f;

        [SerializeField] Camera cam;
        [SerializeField] Mountain mountain;

        [Header("Framing")]
        [Tooltip("Downward tilt, in degrees. 35.26 is true isometric, 30 the classic game look.")]
        [SerializeField, Range(20f, 60f)] float pitch = 35f;
        [Tooltip("Heading at the start, in degrees. 45 looks north-east, up the mountain.")]
        [SerializeField] float startYaw = 45f;

        [Header("Zoom")]
        [Tooltip("Half the height of the closest view, in metres.")]
        [SerializeField] float minSize = 14f;
        [Tooltip("How much further out than the whole resort in frame the view can go. 1.15 leaves a little air around it.")]
        [SerializeField] float widestView = 1.15f;
        [Tooltip("Share of the view gained or lost per notch of the scroll wheel.")]
        [SerializeField] float zoomPerNotch = 0.16f;

        [Header("Slide and turn")]
        [Tooltip("Keyboard slide speed, in view heights per second, so it feels the same at every zoom.")]
        [SerializeField] float keySlideSpeed = 0.9f;
        [Tooltip("Keyboard turn speed, in degrees per second.")]
        [SerializeField] float keyTurnSpeed = 100f;
        [Tooltip("Mouse turn speed, in degrees per pixel dragged.")]
        [SerializeField] float dragTurnSpeed = 0.3f;
        [Tooltip("How fast the view catches up with what the player asked for, per second.")]
        [SerializeField] float sharpness = 14f;

        InputAction slideAction;
        InputAction turnAction;
        InputAction scrollAction;
        InputAction pointerAction;
        InputAction pointerDeltaAction;
        InputAction slideDragAction;
        InputAction turnDragAction;

        // Where the player wants the view, and where it is on its way there.
        Vector3 targetFocus;
        Vector3 focus;
        float targetYaw;
        float yaw;
        float targetSize;
        float size;
        // Half the height of the view that shows the whole resort, in metres.
        float fullViewSize;
        // Share of the screen's width, from its left edge, that a panel covers.
        float coveredLeft;

        void Awake()
        {
            slideAction = new InputAction("Slide", InputActionType.Value);
            slideAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
            slideAction.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

            turnAction = new InputAction("Turn", InputActionType.Value);
            turnAction.AddCompositeBinding("1DAxis").With("Negative", "<Keyboard>/q").With("Positive", "<Keyboard>/e");

            scrollAction = new InputAction("Zoom", InputActionType.Value, "<Mouse>/scroll");
            pointerAction = new InputAction("Pointer", InputActionType.Value, "<Pointer>/position");
            pointerDeltaAction = new InputAction("Pointer Delta", InputActionType.Value, "<Pointer>/delta");
            slideDragAction = new InputAction("Slide Drag", InputActionType.Button, "<Mouse>/middleButton");
            turnDragAction = new InputAction("Turn Drag", InputActionType.Button, "<Mouse>/rightButton");
        }

        void OnEnable()
        {
            foreach (InputAction action in Actions()) action.Enable();
            // A new mountain is looked at afresh.
            if (mountain != null) mountain.Rebuilt += SnapToStart;
        }

        void OnDisable()
        {
            foreach (InputAction action in Actions()) action.Disable();
            if (mountain != null) mountain.Rebuilt -= SnapToStart;
        }

        void OnDestroy()
        {
            foreach (InputAction action in Actions()) action.Dispose();
        }

        void Start() => SnapToStart();

        /// <summary>The far end of the widest view, in metres from the camera. Shadows have to reach that far.</summary>
        public float LongestSight => 2f * (NearestLand() + StandoffMargin);

        /// <summary>Puts the view back where a game starts: the whole resort in frame, looking up the mountain.</summary>
        public void SnapToStart()
        {
            AimAtStart();
            yaw = targetYaw;
            size = targetSize;
            focus = targetFocus;
            Apply();
        }

        /// <summary>
        /// Leaves the left of the screen to a panel that covers a share of its width: the
        /// whole resort is framed again in what is left, at once or in a glide.
        /// </summary>
        public void KeepClearOf(float leftShare, bool glide)
        {
            leftShare = Mathf.Clamp(leftShare, 0f, 0.8f);
            if (Mathf.Approximately(leftShare, coveredLeft)) return;

            coveredLeft = leftShare;
            if (glide) AimAtStart();
            else SnapToStart();
        }

        void AimAtStart()
        {
            targetYaw = startYaw;
            Frame(mountain.Outline());
        }

        /// <summary>
        /// Aims the view so that a set of points fits in the part of the screen no panel
        /// covers, whatever the shape of the screen.
        /// </summary>
        void Frame(Vector3[] points)
        {
            Quaternion rotation = Quaternion.Euler(pitch, targetYaw, 0f);
            Vector3 right = rotation * Vector3.right;
            Vector3 up = rotation * Vector3.up;

            // How far the points reach across and up the picture.
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            float reach = 0f;
            foreach (Vector3 point in points)
            {
                var seen = new Vector2(Vector3.Dot(point, right), Vector3.Dot(point, up));
                min = Vector2.Min(min, seen);
                max = Vector2.Max(max, seen);
                reach = Mathf.Max(reach, point.magnitude);
            }

            const float Margin = 1.04f;
            float freeAspect = cam.aspect * (1f - coveredLeft);
            fullViewSize = Mathf.Max(max.y - min.y, (max.x - min.x) / freeAspect) * 0.5f * Margin;
            targetSize = fullViewSize;

            // The camera looks at a point on the ground. Slide that point along the view's
            // heading until the middle of the points sits in the middle of the picture: the
            // further the point, and the higher the ground under it, the lower they appear.
            Vector2 middle = (min + max) * 0.5f;
            Quaternion heading = Quaternion.Euler(0f, targetYaw, 0f);
            // The middle of the free part of the screen is to the right of the screen's own.
            float aside = coveredLeft * fullViewSize * cam.aspect;
            Vector3 across = heading * Vector3.right * (middle.x - aside);
            Vector3 forward = heading * Vector3.forward;
            float near = -reach;
            float far = reach;
            for (int step = 0; step < 24; step++)
            {
                float mid = (near + far) * 0.5f;
                Vector3 candidate = across + forward * mid;
                candidate.y = GroundHeight(candidate);
                if (Vector3.Dot(candidate, up) < middle.y) near = mid;
                else far = mid;
            }

            targetFocus = across + forward * ((near + far) * 0.5f);
            targetFocus.y = GroundHeight(targetFocus);
        }

        void Update()
        {
            // Unscaled: the camera keeps moving while the game is paused or sped up.
            float dt = Time.unscaledDeltaTime;
            Quaternion heading = Quaternion.Euler(0f, targetYaw, 0f);
            Vector3 right = heading * Vector3.right;
            Vector3 forward = heading * Vector3.forward;
            // The view is tilted: sliding the ground away from the camera moves the picture by only this share.
            float foreshortening = Mathf.Sin(pitch * Mathf.Deg2Rad);

            // Keys that write in a field move nothing, and the mouse over a panel is the panel's.
            bool typing = UiInput.IsTyping;
            bool overPanel = UiInput.IsOver(pointerAction.ReadValue<Vector2>());

            Vector2 slide = typing ? Vector2.zero : slideAction.ReadValue<Vector2>();
            targetFocus += (right * slide.x + forward * slide.y) * (keySlideSpeed * 2f * targetSize * dt);
            if (!typing) targetYaw += turnAction.ReadValue<float>() * keyTurnSpeed * dt;

            Vector2 drag = pointerDeltaAction.ReadValue<Vector2>();
            if (turnDragAction.IsPressed() && !overPanel) targetYaw += drag.x * dragTurnSpeed;
            if (slideDragAction.IsPressed() && !overPanel)
            {
                // The ground under the pointer follows it.
                float metresPerPixel = 2f * size / cam.pixelHeight;
                targetFocus -= (right * drag.x + forward * (drag.y / foreshortening)) * metresPerPixel;
            }

            float scroll = overPanel ? 0f : scrollAction.ReadValue<Vector2>().y;
            if (scroll != 0f) Zoom(scroll, right, forward, foreshortening);

            float reach = mountain != null ? mountain.Shape.HalfSize : 0f;
            targetFocus.x = Mathf.Clamp(targetFocus.x, -reach, reach);
            targetFocus.z = Mathf.Clamp(targetFocus.z, -reach, reach);

            float blend = 1f - Mathf.Exp(-sharpness * dt);
            float height = Mathf.Lerp(focus.y, GroundHeight(targetFocus), blend);
            focus = Vector3.Lerp(focus, targetFocus, blend);
            focus.y = height;
            yaw = Mathf.Lerp(yaw, targetYaw, blend);
            size = Mathf.Lerp(size, targetSize, blend);
            Apply();
        }

        /// <summary>Zooms on the point under the pointer rather than on the middle of the screen.</summary>
        void Zoom(float scroll, Vector3 right, Vector3 forward, float foreshortening)
        {
            float before = targetSize;
            targetSize = Mathf.Clamp(targetSize * Mathf.Exp(-scroll * zoomPerNotch), minSize, fullViewSize * widestView);

            Vector2 pointer = pointerAction.ReadValue<Vector2>();
            if (!cam.pixelRect.Contains(pointer)) return;

            // The pointer's offset from the middle of the view, in view half-heights.
            var offset = new Vector2(
                (pointer.x - cam.pixelRect.center.x) / (cam.pixelHeight * 0.5f),
                (pointer.y - cam.pixelRect.center.y) / (cam.pixelHeight * 0.5f));
            float gained = before - targetSize;
            targetFocus += (right * offset.x + forward * (offset.y / foreshortening)) * gained;
        }

        void Apply()
        {
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            float standoff = Standoff(size);
            transform.position = focus;
            cam.transform.SetPositionAndRotation(focus - rotation * Vector3.forward * standoff, rotation);
            cam.orthographicSize = size;
            // No further than the view needs: shadows are sharper when they have less depth to cover.
            cam.farClipPlane = 2f * standoff;
        }

        /// <summary>
        /// How far back the camera sits from the point it looks at, in metres. The view is
        /// orthographic, so this changes nothing in the picture: it only has to keep the whole
        /// of what is in view in front of the camera, from the nearest treetop at the bottom of
        /// the screen to the foot of the block at the top, and as far again behind the point.
        /// </summary>
        float Standoff(float viewSize)
        {
            float tilt = pitch * Mathf.Deg2Rad;
            float relief = mountain != null ? mountain.Relief : 0f;
            float lowestInView = (viewSize * Mathf.Cos(tilt) + relief) / Mathf.Sin(tilt);
            // A tall, narrow view shows sky below the land: there is no need to back away for it.
            return Mathf.Min(lowestInView, NearestLand()) + StandoffMargin;
        }

        /// <summary>
        /// How far towards the camera the land can reach from the point looked at, in metres:
        /// its far corner, treetops included.
        /// </summary>
        float NearestLand()
        {
            if (mountain == null || mountain.Shape == null) return 0f;
            float tilt = pitch * Mathf.Deg2Rad;
            return mountain.Shape.Size * Mathf.Sqrt(2f) * Mathf.Cos(tilt) + mountain.Relief * Mathf.Sin(tilt);
        }

        float GroundHeight(Vector3 point) => mountain != null ? mountain.HeightAt(point.x, point.z) : 0f;

        InputAction[] Actions() => new[]
        {
            slideAction, turnAction, scrollAction, pointerAction, pointerDeltaAction, slideDragAction, turnDragAction,
        };
    }
}
