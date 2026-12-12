using Platuva.Game;
using UnityEngine;

namespace Platuva.Menu
{
    // Open sea under a sky, behind everything for the whole session
    // Menu: the camera rocks just above the water facing a low sun, the sea is sharp
    // Game: the camera flies up to the map view, the sea settles just under the tiles with calmer waves
    // A second camera draws only the sky (Backdrop layer) and blurs it. The main camera draws the sea with the board,
    // depth tested, so what lies under the waterline is hidden by the water (the sea used to be drawn behind everything
    // and let the bottom of the tiles show through)
    public class MenuBackdrop : MonoBehaviour
    {
        const string BackdropLayer = "Backdrop";

        [SerializeField] GameLoop game;
        [SerializeField] Camera cam;
        [SerializeField] Light sun;
        [SerializeField] OceanSurface ocean;
        [SerializeField] Material sky;
        [SerializeField] Shader blurShader;
        [Tooltip("Replaced by the sea, hidden for good")]
        [SerializeField] GameObject[] gameOnly;

        [Header("Menu view")]
        [SerializeField] float sunElevation = 12f;
        [SerializeField] float eyeHeight = 2.4f;
        [Tooltip("How far from the board the menu camera floats")]
        [SerializeField] float distance = 120f;
        [SerializeField] float pitch = 4f;
        [SerializeField] float bob = 0.35f;
        [SerializeField] float sway = 6f;

        [Header("In game")]
        [Tooltip("Just under the foot of the tiles, must match Board")]
        [SerializeField] float gameSeaLevel = -0.12f;
        [SerializeField] float gameWaveScale = 0.1f;
        [SerializeField, Range(0f, 1f)] float gameBlur = 1f;

        [Header("Transition")]
        [SerializeField] float flyTime = 1.6f;

        // 1 in the menu, 0 in game
        float weight = 1f;
        Quaternion gameSunRotation, menuSunRotation;
        Camera backdropCamera;
        BackdropBlur blur;

        void Start()
        {
            if (!cam) cam = Camera.main;
            if (sun)
            {
                gameSunRotation = sun.transform.rotation;
                // Same direction, lower in the sky: long light and a glint path on the sea
                menuSunRotation = Quaternion.Euler(sunElevation, gameSunRotation.eulerAngles.y, 0f);
            }
            foreach (var go in gameOnly)
                if (go) go.SetActive(false);
            if (sky) RenderSettings.skybox = sky;
            SetUpCameras();
        }

        void OnDestroy()
        {
            if (sun) sun.transform.rotation = gameSunRotation;
        }

        void SetUpCameras()
        {
            // The sea reads it for the foam and the shallow water around the tiles
            if (cam) cam.depthTextureMode |= DepthTextureMode.Depth;

            int layer = LayerMask.NameToLayer(BackdropLayer);
            if (!cam || layer < 0)
            {
                // No layer to split on: one camera, sea drawn sharp
                if (cam) cam.clearFlags = CameraClearFlags.Skybox;
                return;
            }

            var go = new GameObject("BackdropCamera");
            go.transform.SetParent(transform, false);
            backdropCamera = go.AddComponent<Camera>();
            backdropCamera.CopyFrom(cam);
            backdropCamera.depth = cam.depth - 1f;
            backdropCamera.clearFlags = CameraClearFlags.Skybox;
            backdropCamera.cullingMask = 1 << layer;
            blur = go.AddComponent<BackdropBlur>();
            blur.Shader = blurShader;

            // The main camera keeps the backdrop image and draws everything else over it
            cam.clearFlags = CameraClearFlags.Depth;
            cam.cullingMask &= ~(1 << layer);
        }

        bool InMenu => !game || game.Current == GameLoop.Phase.NotStarted;

        void LateUpdate()
        {
            if (!cam) return;

            // Back to the menu: straight to the sea. Into a game: a smooth flight up to the map
            if (InMenu) weight = 1f;
            else weight = Mathf.MoveTowards(weight, 0f, Time.unscaledDeltaTime / flyTime);
            float t = Smooth(weight);

            if (weight > 0f)
            {
                // The map camera already placed itself this frame, blend from there to the sea view
                GetMenuPose(out var position, out var rotation);
                cam.transform.SetPositionAndRotation(
                    Vector3.Lerp(cam.transform.position, position, t),
                    Quaternion.Slerp(cam.transform.rotation, rotation, t));
            }

            if (sun) sun.transform.rotation = Quaternion.Slerp(gameSunRotation, menuSunRotation, t);
            if (ocean)
            {
                ocean.SeaLevel = Mathf.Lerp(gameSeaLevel, 0f, t);
                ocean.SetWaveScale(Mathf.Lerp(gameWaveScale, 1f, t));
                ocean.Follow(cam.transform.position);
            }
            if (blur) blur.Amount = (1f - t) * gameBlur;

            if (backdropCamera)
            {
                backdropCamera.transform.SetPositionAndRotation(cam.transform.position, cam.transform.rotation);
                backdropCamera.fieldOfView = cam.fieldOfView;
            }
        }

        void GetMenuPose(out Vector3 position, out Quaternion rotation)
        {
            float time = Time.unscaledTime;
            // Facing the sun so its glint lies on the water in front
            var toSun = sun ? -(menuSunRotation * Vector3.forward) : Vector3.forward;
            toSun.y = 0f;
            if (toSun.sqrMagnitude < 0.001f) toSun = Vector3.forward;
            toSun.Normalize();

            float yaw = Mathf.Atan2(toSun.x, toSun.z) * Mathf.Rad2Deg + Mathf.Sin(time * 0.05f) * sway;
            position = -toSun * distance
                       + Vector3.up * (eyeHeight + Mathf.Sin(time * 0.7f) * bob)
                       + Quaternion.Euler(0f, yaw, 0f) * Vector3.right * Mathf.Sin(time * 0.03f) * 10f;
            rotation = Quaternion.Euler(pitch + Mathf.Sin(time * 0.53f) * 0.6f, yaw, Mathf.Sin(time * 0.41f) * 1.2f);
        }

        static float Smooth(float x) => x * x * (3f - 2f * x);
    }
}
