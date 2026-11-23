using System.Collections;
using Platuva.Buildings;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Game
{
    // Spawns a smoke puff from underneath each newly placed building
    public class BuildingPlacementParticles : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] Board board;
        [SerializeField] ParticleSystem particlePrefab;
        [SerializeField] int particlesPerBuilding = 18;
        // Start slightly below the surface so smoke squeezes out underneath the building base
        [SerializeField] float heightOffset = 0f;
        [SerializeField] Color defaultSmokeColor = new Color(0.82f, 0.78f, 0.72f, 0.75f);
        [SerializeField] bool overridePrefabColor;
        [SerializeField] float delayBuildingReveal = 0.65f;
        [SerializeField] float durationBuildingPop = 0.25f;

        ParticleSystem fallbackSystem;

        void Awake()
        {
            if (!board) board = FindFirstObjectByType<Board>();
            if (!particlePrefab) fallbackSystem = CreateFallbackSystem();
        }

        void OnEnable() => GameEffectsEvents.BuildingPlaced += OnBuildingPlaced;
        void OnDisable() => GameEffectsEvents.BuildingPlaced -= OnBuildingPlaced;
        void OnDestroy() { if (fallbackSystem) Destroy(fallbackSystem.gameObject); }

        void OnBuildingPlaced(BuildingPlacedEvent e)
        {
            // Skip replays so board rebuilds do not replay placement smoke
            if (e.IsReplay || !board || e.Targets == null) return;

            float typeScale = GetTypeScale(e.Type);

            for (int i = 0; i < e.Targets.Count; i++)
            {
                var hex = e.Targets[i];
                if (!board.TryGetCell(hex, out _)) continue;

                Vector3 localPos = board.SurfacePoint(hex) + Vector3.up * heightOffset;
                Vector3 worldPos = board.transform.TransformPoint(localPos);

                float effectLife = SpawnAt(worldPos, defaultSmokeColor, typeScale);
                StartCoroutine(NotifyRevealAfter(hex, effectLife * delayBuildingReveal));
            }
        }

        float GetTypeScale(BuildingType type)
        {
            return type switch
            {
                BuildingType.Tower => 1.35f,
                BuildingType.Temple => 1.15f,
                _ => 1f
            };
        }

        float SpawnAt(Vector3 worldPos, Color color, float scale)
        {
            float sizeFactor = Mathf.Max(0.25f, board ? board.HexSize : 1f) * scale;

            // Instantiate a short-lived copy for custom prefabs so each building can emit independently
            if (particlePrefab)
            {
                var instance = Instantiate(particlePrefab, worldPos, Quaternion.identity, transform);
                instance.transform.localScale *= sizeFactor;
                var main = instance.main;
                if (overridePrefabColor) main.startColor = color;
                instance.Play();
                float totalLife = main.duration + main.startLifetime.constantMax;
                StartCoroutine(CleanupAfter(instance.gameObject,  totalLife + 0.5f));
                return totalLife;
            }

            // Reuse a single runtime system for lightweight smoke bursts
            if (!fallbackSystem) fallbackSystem = CreateFallbackSystem();
            fallbackSystem.transform.position = worldPos;
            fallbackSystem.transform.localScale = Vector3.one * sizeFactor;

            var emitParams = new ParticleSystem.EmitParams { position = worldPos, startColor = color };
            fallbackSystem.Emit(emitParams, particlesPerBuilding);
            
            return fallbackSystem.main.startLifetime.constantMax;
        }

        static IEnumerator CleanupAfter(GameObject target, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (target) Destroy(target);
        }

        IEnumerator NotifyRevealAfter(Hex hex, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            GameEffectsEvents.RaisedBuildingRevealed(new BuildingRevealEvent(hex, durationBuildingPop));
        }

        // Emits from underneath the building footprint and drifts outward and gently upward
        ParticleSystem CreateFallbackSystem()
        {
            var go = new GameObject("BuildingPlacementParticles_Runtime");
            go.transform.SetParent(transform, false);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.5f, 1.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.28f);
            main.gravityModifier = -0.1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.45f;
            shape.radiusThickness = 0.65f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.y = new ParticleSystem.MinMaxCurve(0.25f, 0.65f);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.4f),
                new Keyframe(0.45f, 1.25f),
                new Keyframe(1f, 0.1f)
            ));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.material = new Material(Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));

            return ps;
        }
    }
}