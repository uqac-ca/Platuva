using Platuva.Map;
using UnityEngine;

namespace Platuva.CameraControl
{
    // Flies over the board. Zoom moves the camera along a bezier path,
    // so it gets lower and more tilted when close, higher and top down when far.
    [RequireComponent(typeof(Camera))]
    public class MapCamera : MonoBehaviour
    {
        // Set by tools that use the wheel themselves, zoom waits until it is released
        public static bool ScrollCaptured;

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

        [Header("Easing")]
        [SerializeField] float easeDuration = 0.45f;
        [SerializeField] CubicBezier easing = new CubicBezier(0.16f, 1f, 0.3f, 1f);

        Camera cam;
        Vector3 focus, focusFrom, focusTo;
        float zoom, zoomFrom, zoomTo;
        float focusTime, zoomTime;
        Vector3 lastMouse;

        void Awake()
        {
            cam = GetComponent<Camera>();
            focus = focusFrom = focusTo = Vector3.zero;
            zoom = zoomFrom = zoomTo = startZoom;
            focusTime = zoomTime = easeDuration;
            ApplyPose();
        }

        void Update()
        {
            HandleZoom();
            HandlePan();

            focusTime += Time.deltaTime;
            zoomTime += Time.deltaTime;
            focus = Vector3.LerpUnclamped(focusFrom, focusTo, easing.Evaluate(focusTime / easeDuration));
            zoom = Mathf.LerpUnclamped(zoomFrom, zoomTo, easing.Evaluate(zoomTime / easeDuration));
            ApplyPose();
        }

        void HandleZoom()
        {
            float scroll = Input.mouseScrollDelta.y;
            if (scroll == 0f || ScrollCaptured) return;

            zoomFrom = zoom;
            zoomTo = Mathf.Clamp01(zoomTo - scroll * zoomStep);
            zoomTime = 0f;
        }

        void HandlePan()
        {
            var move = Vector3.zero;

            var keys = new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"));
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

            focusFrom = focus;
            focusTo = Vector3.ClampMagnitude(focusTo + move, board.WorldRadius);
            focusTime = 0f;
        }

        void ApplyPose()
        {
            Vector2 offset = Bezier(closeOffset, controlOffset, farOffset, zoom);
            transform.position = focus + new Vector3(0f, offset.y, -offset.x);
            transform.LookAt(focus);
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }
    }
}
