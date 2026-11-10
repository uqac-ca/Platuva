using Platuva.Game;
using UnityEngine;

namespace Platuva.Menu
{
    // Behind the menu: open sea under a sky, the camera rocking just above the water and facing a low sun
    // When a game starts the camera flies up to the map view, then the game setup (camera background, sun) comes back
    public class MenuBackdrop : MonoBehaviour
    {
        [SerializeField] GameLoop game;
        [SerializeField] Camera cam;
        [SerializeField] Light sun;
        [SerializeField] OceanSurface ocean;
        [SerializeField] Material sky;
        [Tooltip("Hidden while the menu shows, like the flat water around the board")]
        [SerializeField] GameObject[] gameOnly;

        [Header("Menu view")]
        [SerializeField] float sunElevation = 12f;
        [SerializeField] float eyeHeight = 2.4f;
        [Tooltip("How far from the board the menu camera floats")]
        [SerializeField] float distance = 120f;
        [SerializeField] float pitch = 4f;
        [SerializeField] float bob = 0.35f;
        [SerializeField] float sway = 6f;

        [Header("Transition")]
        [SerializeField] float flyTime = 1.6f;

        // 1 in the menu, 0 in game
        float weight = 1f;
        bool menuSetup;
        CameraClearFlags gameClearFlags;
        Material gameSky;
        Quaternion gameSunRotation;

        void Start()
        {
            if (!cam) cam = Camera.main;
            gameClearFlags = cam.clearFlags;
            gameSky = RenderSettings.skybox;
            if (sun) gameSunRotation = sun.transform.rotation;
        }

        void OnDisable() => SetMenuSetup(false);

        bool InMenu => !game || game.Current == GameLoop.Phase.NotStarted;

        void LateUpdate()
        {
            if (!cam) return;

            // Back to the menu: straight to the sea. Into a game: a smooth flight up to the map
            if (InMenu) weight = 1f;
            else weight = Mathf.MoveTowards(weight, 0f, Time.unscaledDeltaTime / flyTime);

            SetMenuSetup(weight > 0f);
            if (weight <= 0f) return;

            // The map camera already placed itself this frame, blend from there to the sea view
            float t = Smooth(weight);
            GetMenuPose(out var position, out var rotation);
            cam.transform.SetPositionAndRotation(
                Vector3.Lerp(cam.transform.position, position, t),
                Quaternion.Slerp(cam.transform.rotation, rotation, t));
            if (ocean) ocean.Follow(cam.transform.position);
        }

        void GetMenuPose(out Vector3 position, out Quaternion rotation)
        {
            float time = Time.unscaledTime;
            // Facing the sun so its glint lies on the water in front
            var toSun = SunDirection();
            toSun.y = 0f;
            if (toSun.sqrMagnitude < 0.001f) toSun = Vector3.forward;
            toSun.Normalize();

            float yaw = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg + Mathf.Sin(time * 0.05f) * sway;
            position = -toSun * distance
                       + Vector3.up * (eyeHeight + Mathf.Sin(time * 0.7f) * bob)
                       + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * Mathf.Sin(time * 0.03f) * 10f;
            rotation = Quaternion.Euler(pitch + Mathf.Sin(time * 0.53f) * 0.6f, yaw, Mathf.Sin(time * 0.41f) * 1.2f);
        }

        // Points from the scene toward the sun, using the menu sun height
        Vector3 SunDirection()
        {
            if (!sun) return Vector3.forward;
            var forward = (sun.transform.rotation * Vector3.forward);
            return -forward;
        }

        void SetMenuSetup(bool menu)
        {
            if (menu == menuSetup) return;
            menuSetup = menu;

            if (ocean) ocean.gameObject.SetActive(menu);
            foreach (var go in gameOnly)
                if (go) go.SetActive(!menu);

            if (!cam) return;
            if (menu)
            {
                cam.clearFlags = CameraClearFlags.Skybox;
                if (sky) RenderSettings.skybox = sky;
                if (sun)
                {
                    // Same direction, lower in the sky: long light, a glint path on the sea
                    var euler = gameSunRotation.eulerAngles;
                    sun.transform.rotation = Quaternion.Euler(sunElevation, euler.y, 0f);
                }
            }
            else
            {
                cam.clearFlags = gameClearFlags;
                RenderSettings.skybox = gameSky;
                if (sun) sun.transform.rotation = gameSunRotation;
            }
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
