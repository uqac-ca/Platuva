using System.Collections;
using UnityEngine;

using Platuva.Map;

namespace Platuva.Game
{
    // Spawn dust particles on placed hexed when a tile lands on the board 
    public class TilePlacementParticles : MonoBehaviour
    {
        [Header("Settings")]
        [SerializeField] Board board;
        [SerializeField] ParticleSystem particlePrefab;
        [SerializeField] int particlePerHex = 20;
        [SerializeField] float heightOffset = 0.05f;
        [SerializeField, Min(0.05f)] float particleSizeScale = 1f;
        [SerializeField] private Color defaultDustColor = new Color(0.85f, 0.80f, 0.70f, 0.85f);
        [SerializeField] bool overridePrefabColor;
        
        ParticleSystem fallbackSystem;

        void Awake()
        {
            if (!board) board = FindFirstObjectByType<Board>();
            if (!particlePrefab) fallbackSystem = CreateFallbackSystem();
        }

        void OnEnable() => GameEffectsEvents.TilePlaced += OnTilePlaced;
        void OnDisable() => GameEffectsEvents.TilePlaced -= OnTilePlaced; 
        void OnDestroy() { if(fallbackSystem) Destroy(fallbackSystem.gameObject); }

        void OnTilePlaced(TilePlacedEvent e)
        {
            if (e.IsReplay || !board || e.Cells == null) return;

            Vector3 sumLocal = Vector3.zero;
            int validCount = 0;
            
            // Spawn on each hex so cloud emerges from under the full tile 
            for (int i = 0; i < e.Cells.Length; i++)
            {
                var hex = e.Cells[i];
                if (!board.TryGetCell(hex, out var cell)) continue;

                sumLocal += board.SurfacePoint(hex);
                validCount++;

            }
            if(validCount == 0) return;
            
            // Centroid of the tile
            Vector3 centerLocal = sumLocal / validCount + Vector3.up * heightOffset;
            Vector3 worldPos = board.transform.TransformPoint(centerLocal);

            SpawnAt(worldPos, defaultDustColor, e.Level);
        }

        void SpawnAt(Vector3 worldPos, Color color, int level)
        {
            float scale = 1f + Mathf.Max(0, level - 1) * 0.1f;
            
            // Short-lived copy so custom prefabs played independently and cleaned up 
            if (particlePrefab)
            {
                var instance = Instantiate(particlePrefab, worldPos, Quaternion.identity, transform);
                instance.transform.localScale *= scale;
                var main = instance.main;
                if(overridePrefabColor) main.startColor = color;
                instance.Play();
                StartCoroutine(CleanupAfter(instance.gameObject,
                    main.duration + main.startLifetime.constantMax + 0.5f));
                return;
            }
            
            if(!fallbackSystem) fallbackSystem = CreateFallbackSystem();
            fallbackSystem.transform.position = worldPos;
            fallbackSystem.transform.localScale = Vector3.one * (scale * board.HexSize);

            var emitParams = new ParticleSystem.EmitParams { position = worldPos, startColor = color };
            
            fallbackSystem.Emit(emitParams, particlePerHex);
        }

        static IEnumerator CleanupAfter(GameObject gameObject, float duration)
        {
            yield return new WaitForSeconds(duration);
            if(gameObject) Destroy(gameObject);
        }
        
        ParticleSystem CreateFallbackSystem()
        {
            var go = new GameObject("TilePlacementParticles_Runtime");
            go.transform.SetParent(transform, false);
            
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 0.95f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f * particleSizeScale, 0.18f * particleSizeScale);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.gravityModifier = -0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 10f;
            shape.radiusThickness = 0f;
            shape.rotation = new Vector3(90f, 0f, 0f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.y = new ParticleSystem.MinMaxCurve(0.65f, 1.35f);
            
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.5f),
                new Keyframe(0.5f, 1.35f),
                new Keyframe(1f, 0.2f)
            ));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.material = new Material(Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
            
            return ps;
        }
    }
}
