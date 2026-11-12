using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Platuva.Menu
{
    // Endless sea: a round grid, dense near the middle and coarse far away, kept centered under the camera
    // The waves are computed in world space by the Ocean shader, so moving the grid does not move the sea
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class OceanSurface : MonoBehaviour
    {
        [SerializeField] float radius = 900f;
        [SerializeField] int rings = 90;
        [SerializeField] int segments = 160;
        [Tooltip("Spacing of the first ring, the rings grow outward")]
        [SerializeField] float innerSpacing = 0.35f;
        [Tooltip("The grid moves by whole steps so vertices don't slide over the waves")]
        [SerializeField] float snap = 2f;
        [SerializeField] float seaLevel;

        static readonly int WaveScaleId = Shader.PropertyToID("_WaveScale");

        MeshRenderer meshRenderer;
        MaterialPropertyBlock block;
        float waveScale = -1f;

        public float SeaLevel
        {
            get => seaLevel;
            set => seaLevel = value;
        }

        void Awake()
        {
            GetComponent<MeshFilter>().sharedMesh = Build();
            meshRenderer = GetComponent<MeshRenderer>();
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
        }

        // Multiplies the material wave size, 1 keeps it as set on the material
        public void SetWaveScale(float scale)
        {
            if (Mathf.Approximately(scale, waveScale) || !meshRenderer) return;
            waveScale = scale;
            block ??= new MaterialPropertyBlock();
            block.SetFloat(WaveScaleId, meshRenderer.sharedMaterial ? meshRenderer.sharedMaterial.GetFloat(WaveScaleId) * scale : scale);
            meshRenderer.SetPropertyBlock(block);
        }

        public void Follow(Vector3 position)
        {
            transform.position = new Vector3(Mathf.Round(position.x / snap) * snap, seaLevel, Mathf.Round(position.z / snap) * snap);
        }

        Mesh Build()
        {
            // Ring distances grow geometrically from innerSpacing up to radius
            float growth = Mathf.Pow(radius / innerSpacing, 1f / (rings - 1));
            var verts = new List<Vector3> { Vector3.zero };
            for (int ring = 0; ring < rings; ring++)
            {
                float distance = innerSpacing * Mathf.Pow(growth, ring);
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    verts.Add(new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance));
                }
            }

            var tris = new List<int>();
            // Center fan, then quads between rings, wound to face up
            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                tris.Add(0); tris.Add(1 + next); tris.Add(1 + i);
            }
            for (int ring = 0; ring < rings - 1; ring++)
            {
                int inner = 1 + ring * segments;
                int outer = inner + segments;
                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    tris.Add(inner + i); tris.Add(outer + next); tris.Add(outer + i);
                    tris.Add(inner + i); tris.Add(inner + next); tris.Add(outer + next);
                }
            }

            var mesh = new Mesh { name = "Ocean", indexFormat = IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            // Waves move vertices up and down, keep it from being culled
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(radius * 2f, 20f, radius * 2f));
            return mesh;
        }
    }
}
