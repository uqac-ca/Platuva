using Platuva.Map;
using UnityEngine;

namespace Platuva.CameraControl
{
    // Flies over the board. Zoom moves the camera along a bezier path,
    // so it gets lower and more tilted when close, higher and top down when far.
    // A / E orbit around the focus, panning follows the view direction.
    [RequireComponent(typeof(Camera))]
    public class MapCamera : MonoBehaviour
    {
        [SerializeField] Board board;

        [Header("Zoom path (x = distance behind focus, y = height)")]
        [SerializeField] Vector2 closeOffset = new Vector2(5f, 3f);
        [SerializeField] Vector2 controlOffset = new Vector2(12f, 8f);
        [SerializeField] Vector2 farOffset = new Vector2(6f, 24f);
        [SerializeField, Range(0f, 1f)] float startZoom = 0.6f;
        [SerializeField] float zoomStep = 0.1f;

        [Header("Pan")]
        [SerializeField] float closePanSpeed = 8f;
        [SerializeField] float farPanSpeed = 25f;

        [Header("Orbit")]
        [Tooltip("Degrees per second while A or E is held")]
        [SerializeField] float orbitSpeed = 120f;

        [Header("Easing")]
        [SerializeField] float easeDuration = 0.45f;
        [SerializeField] CubicBezier easing = new CubicBezier(0.16f, 1f, 0.3f, 1f);

        Camera cam;
        Vector3 focus, focusFrom, focusTo;
        float zoom, zoomFrom, zoomTo;
        float yaw, yawFrom, yawTo;
        float focusTime, zoomTime, yawTime;
        Vector3 lastMouse;

        void Awake()
        {
            cam = GetComponent<Camera>();
            focus = focusFrom = focusTo = Vector3.zero;
            zoom = zoomFrom = zoomTo = startZoom;
            focusTime = zoomTime = yawTime = easeDuration;
            ApplyPose();
        }

        void Update()
        {
            HandleZoom();
            HandleOrbit();
            HandlePan();

            focusTime += Time.deltaTime;
            zoomTime += Time.deltaTime;
            yawTime += Time.deltaTime;
            yaw = Mathf.LerpUnclamped(yawFrom, yawTo, easing.Evaluate(yawTime / easeDuration));
            focus = Vector3.LerpUnclamped(focusFrom, focusTo, easing.Evaluate(focusTime / easeDuration));
            zoom = Mathf.LerpUnclamped(zoomFrom, zoomTo, easing.Evaluate(zoomTime / easeDuration));
            ApplyPose();
        }

        void HandleZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (scroll == 0f) return;

            zoomFrom = zoom;
            zoomTo = Mathf.Clamp01(zoomTo - scroll * zoomStep);
            zoomTime = 0f;
        }

        void HandleOrbit()
        {
            float turn = (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
            if (turn == 0f) return;

            yawFrom = yaw;
            yawTo += turn * orbitSpeed * Time.deltaTime;
            yawTime = 0f;
        }

        void HandlePan()
        {
            var move = Vector3.zero;

            var keys = new Vector3(Axis(KeyCode.D, KeyCode.RightArrow, KeyCode.Q, KeyCode.LeftArrow), 0f,
                Axis(KeyCode.Z, KeyCode.W, KeyCode.UpArrow, KeyCode.S, KeyCode.DownArrow));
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

        // Explicit keys instead of the Horizontal axis, which pans with A: A / E turn the view (AZERTY layout)
        static float Axis(KeyCode right, KeyCode rightAlt, KeyCode left, KeyCode leftAlt) =>
            (Input.GetKey(right) || Input.GetKey(rightAlt) ? 1f : 0f) - (Input.GetKey(left) || Input.GetKey(leftAlt) ? 1f : 0f);

        static float Axis(KeyCode up, KeyCode upAlt, KeyCode upAlt2, KeyCode down, KeyCode downAlt) =>
            (Input.GetKey(up) || Input.GetKey(upAlt) || Input.GetKey(upAlt2) ? 1f : 0f) - (Input.GetKey(down) || Input.GetKey(downAlt) ? 1f : 0f);

        void ApplyPose()
        {
            Vector2 offset = Bezier(closeOffset, controlOffset, farOffset, zoom);
            transform.position = focus + Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, offset.y, -offset.x);
            transform.LookAt(focus);
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
    }
}
