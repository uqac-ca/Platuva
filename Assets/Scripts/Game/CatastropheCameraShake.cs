using Platuva.CameraControl;
using UnityEngine;

namespace Platuva.Game
{
    // Applies a decaying camera shake only when a tile is placed over existing tiles
    public class CatastropheCameraShake : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] MapCamera mapCamera;
        [SerializeField] Camera targetCamera;

        [Header("Shake")]
        [SerializeField] float baseIntensity = 0.22f;
        [SerializeField] float intensityPerLevel = 0.05f;
        [SerializeField] float duration = 0.35f;
        [SerializeField] float frequency = 28f;

        float trauma;
        float shakeDuration;
        float currentIntensity;
        float seed;

        void Awake()
        {
            if (!mapCamera) mapCamera = GetComponent<MapCamera>() ?? FindFirstObjectByType<MapCamera>();
            if (!targetCamera) targetCamera = mapCamera ? mapCamera.GetComponent<Camera>() : GetComponent<Camera>();
            if (!targetCamera) targetCamera = Camera.main;
            seed = Random.Range(0f, 100f);
        }

        void OnEnable() => GameEffectsEvents.TilePlaced += OnTilePlaced;
        void OnDisable() => GameEffectsEvents.TilePlaced -= OnTilePlaced;

        void OnTilePlaced(TilePlacedEvent e)
        {
            // Skip replays and only trigger when stacking on existing tiles (eruption)
            if (e.IsReplay) return;

            currentIntensity = baseIntensity + Mathf.Max(0, e.Level - 1) * intensityPerLevel;
            shakeDuration = Mathf.Max(0.01f, duration);
            trauma = 1f;
        }

        void LateUpdate()
        {
            if (trauma <= 0f)
            {
                ClearOffset();
                return;
            }

            trauma = Mathf.Max(0f, trauma - Time.deltaTime / shakeDuration);
            float damped = trauma * trauma;

            float t = Time.time * frequency;
            float nx = (Mathf.PerlinNoise(seed, t) * 2f - 1f) * currentIntensity * damped;
            float ny = (Mathf.PerlinNoise(seed + 17.3f, t) * 2f - 1f) * currentIntensity * damped;

            Vector3 right = targetCamera ? targetCamera.transform.right : Vector3.right;
            Vector3 up = targetCamera ? targetCamera.transform.up : Vector3.up;
            Vector3 offset = right * nx + up * ny;

            if (mapCamera)
            {
                mapCamera.AddShake(offset);
            }
            else if (targetCamera)
            {
                targetCamera.transform.position += offset;
            }
        }

        void ClearOffset()
        {
            if (mapCamera) mapCamera.AddShake(Vector3.zero);
        }
    }
}