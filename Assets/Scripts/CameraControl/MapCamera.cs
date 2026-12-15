using Platuva.Core;
using Platuva.Map;
using UnityEngine;

namespace Platuva.CameraControl
{
    // Flies over the board. Zoom moves the camera along a bezier path,
    // so it gets lower and more tilted when close, higher and top down when far.
    // The turn keys (see KeyBindings) orbit around the focus in 45 degree steps with their own easing,
    // or smoothly while held when the SmoothRotation option is on. Panning follows the view direction.
    // The camera never goes into the tiles: it looks at the top of the tiles under the focus (followed smoothly),
    // and it is lifted when it would be lower than the tiles under it plus groundClearance.
    [RequireComponent(typeof(Camera))]
    public class MapCamera : MonoBehaviour
    {
        [SerializeField] Board board;

        [Header("Zoom path (x = distance behind focus, y = height)")]
        [SerializeField] Vector2 closeOffset = new Vector2(2.5f, 1.4f);
        [SerializeField] Vector2 controlOffset = new Vector2(12f, 8f);
        [SerializeField] Vector2 farOffset = new Vector2(6f, 24f);
        [SerializeField, Range(0f, 1f)] float startZoom = 0.6f;
        [Tooltip("Zoom change of one wheel notch, 0 = closest, 1 = farthest")]
        [SerializeField] float zoomStep = 0.04f;
        [Tooltip("Share of the step kept when fully zoomed in, finer control close to the board")]
        [SerializeField, Range(0.1f, 1f)] float closeStepScale = 0.5f;

        [Header("Pan")]
        [SerializeField] float closePanSpeed = 8f;
        [SerializeField] float farPanSpeed = 25f;

        [Header("Orbit")]
        [Tooltip("Degrees turned by one press of a turn key")]
        [SerializeField] float orbitStep = 45f;
        [Tooltip("Seconds one turn takes")]
        [SerializeField] float orbitDuration = 0.6f;
        [Tooltip("Easing of a turn")]
        [SerializeField] CubicBezier orbitEasing = new CubicBezier(0.45f, 0f, 0.15f, 1f);

        [Header("Smooth rotation (option)")]
        [Tooltip("Degrees per second while a turn key is held, when the SmoothRotation option is on")]
        [SerializeField] float smoothTurnSpeed = 90f;

        [Header("Ground")]
        [Tooltip("Smallest height kept between the camera and the top of the tiles under it")]
        [SerializeField] float groundClearance = 0.8f;
        [Tooltip("How fast the point looked at follows the height of the tiles, higher is faster")]
        [SerializeField] float groundFollow = 6f;

        [Header("Easing")]
        [SerializeField] float easeDuration = 0.45f;
        [SerializeField] CubicBezier easing = new CubicBezier(0.16f, 1f, 0.3f, 1f);

        Camera cam;
        Vector3 focus, focusFrom, focusTo;
        float zoom, zoomFrom, zoomTo;
        float yaw, yawFrom, yawTo;
        float focusTime, zoomTime, yawTime;
        Vector3 lastMouse;
        Vector3 shakeOffset;
        // Height of the tiles under the focus, smoothed
        float groundY;
        
        void Awake()
        {
            cam = GetComponent<Camera>();
            focus = focusFrom = focusTo = Vector3.zero;
            zoom = zoomFrom = zoomTo = startZoom;
            focusTime = zoomTime = easeDuration;
            yawTime = orbitDuration;
            ApplyPose();
        }

        void Update()
        {
            // A menu is open over the game (pause, options): the view stays where it is, the easing still ends
            if (!Hud.InputBlocked)
            {
                HandleZoom();
                HandleOrbit();
                HandlePan();
            }

            focusTime += Time.deltaTime;
            zoomTime += Time.deltaTime;
            yawTime += Time.deltaTime;
            yaw = Mathf.LerpUnclamped(yawFrom, yawTo, orbitEasing.Evaluate(yawTime / orbitDuration));
            focus = Vector3.LerpUnclamped(focusFrom, focusTo, easing.Evaluate(focusTime / easeDuration));
            zoom = Mathf.LerpUnclamped(zoomFrom, zoomTo, easing.Evaluate(zoomTime / easeDuration));
            groundY = Mathf.Lerp(groundY, GroundAt(focus), 1f - Mathf.Exp(-groundFollow * Time.deltaTime));
            ApplyPose();
        }

        void HandleZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            // Scrolling a panel (history, chat) does not zoom
            if (scroll == 0f || Hud.PointerOverUi) return;

            zoomFrom = zoom;
            // Smaller steps when close, where a small change already moves the camera a lot
            float step = zoomStep * Mathf.Lerp(closeStepScale, 1f, zoomTo);
            zoomTo = Mathf.Clamp01(zoomTo - scroll * step);
            zoomTime = 0f;
        }

        // One press turns one step, starting from wherever the view is
        void HandleOrbit()
        {
            if (Platuva.Core.Hud.Typing) return;   // keys typed in the chat

            if (GameSettings.SmoothRotation)
            {
                // Option: turns as long as the key is held, no easing
                int held = (Input.GetKey(KeyBindings.TurnRight) ? 1 : 0) - (Input.GetKey(KeyBindings.TurnLeft) ? 1 : 0);
                if (held == 0) return;
                yawTo += held * smoothTurnSpeed * Time.deltaTime;
                yawFrom = yawTo;
                yawTime = orbitDuration;
                return;
            }

            int turn = (Input.GetKeyDown(KeyBindings.TurnRight) ? 1 : 0) - (Input.GetKeyDown(KeyBindings.TurnLeft) ? 1 : 0);
            if (turn != 0) Turn(turn);
        }

        // 1 right, -1 left
        public void Turn(int direction)
        {
            yawFrom = yaw;
            yawTo += direction * orbitStep;
            yawTime = 0f;
        }

        void HandlePan()
        {
            var move = Vector3.zero;

            var keys = new Vector3(Axis(KeyBindings.Right, KeyCode.RightArrow, KeyBindings.Left, KeyCode.LeftArrow), 0f,
                Axis(KeyBindings.Forward, KeyCode.UpArrow, KeyBindings.Back, KeyCode.DownArrow));
            if (keys != Vector3.zero)
                move += keys.normalized * (Mathf.Lerp(closePanSpeed, farPanSpeed, zoomTo) * Time.deltaTime);

            Vector3 mouse = Input.mousePosition;
            if (Input.GetMouseButton(2) && !Input.GetMouseButtonDown(2))
            {
                float distance = Vector3.Distance(transform.position, focus);
                float unitsPerPixel = 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Screen.height;
                var drag = mouse - lastMouse;
                move -= new Vector3(drag.x, 0f, drag.y) * unitsPerPixel;
            }
            lastMouse = mouse;

            if (move == Vector3.zero) return;
            // Screen directions, turned with the view
            move = Quaternion.Euler(0f, yawTo, 0f) * move;

            focusFrom = focus;
            focusTo = Vector3.ClampMagnitude(focusTo + move, board.WorldRadius);
            focusTime = 0f;
        }

        // Explicit keys, the Horizontal axis does not follow the layout
        static float Axis(KeyCode positive, KeyCode positiveAlt, KeyCode negative, KeyCode negativeAlt) =>
            Platuva.Core.Hud.Typing ? 0f :   // keys typed in the chat
            (Input.GetKey(positive) || Input.GetKey(positiveAlt) ? 1f : 0f) - (Input.GetKey(negative) || Input.GetKey(negativeAlt) ? 1f : 0f);

        void ApplyPose()
        {
            // The point looked at sits on top of the tiles, not at the foot of a mountain
            var target = new Vector3(focus.x, groundY, focus.z);
            Vector2 offset = Bezier(closeOffset, controlOffset, farOffset, zoom);
            var position = target + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, offset.y, -offset.x);

            // Never inside the tiles: at least groundClearance above the highest tile under the camera
            float floor = GroundUnder(position) + groundClearance;
            if (position.y < floor) position.y = floor;

            transform.position = position;
            transform.LookAt(target);
            transform.position += shakeOffset;
        }

        // World height of the top of the tiles at that point (the ground or the sea where there is no tile)
        float GroundAt(Vector3 world)
        {
            if (!board) return 0f;
            var local = board.transform.InverseTransformPoint(world);
            var hex = Hex.FromPosition(local, board.HexSize);
            if (!board.Contains(hex)) return board.transform.position.y;
            return board.transform.TransformPoint(board.SurfacePoint(hex)).y;
        }

        // Highest tile under the camera and around it, so the camera does not clip the edge of a taller stack
        float GroundUnder(Vector3 world)
        {
            if (!board) return 0f;
            var local = board.transform.InverseTransformPoint(world);
            var center = Hex.FromPosition(local, board.HexSize);
            float highest = float.MinValue;
            for (int i = -1; i < Hex.Directions.Length; i++)
            {
                var hex = i < 0 ? center : center + Hex.Directions[i];
                float y = board.Contains(hex) ? board.transform.TransformPoint(board.SurfacePoint(hex)).y : board.transform.position.y;
                highest = Mathf.Max(highest, y);
            }
            return highest;
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
        
        public void AddShake(Vector3 offset) => shakeOffset = offset;
    }
}
