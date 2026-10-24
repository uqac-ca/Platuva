using System.Collections.Generic;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Terrain
{
    // Replaces placed hex meshes with terrain generated from one continuous height field.
    // Hex borders only follow the global noise and a blended level, so neighbors always match.
    // The hex core blends into the biome override (height map, offset, noise multiplier).
    public class TerrainBuilder : MonoBehaviour
    {
        const int MaxBiomes = 6;
        const float Sqrt3Half = 0.8660254f;
        static readonly int PatternsId = Shader.PropertyToID("_Patterns");

        [SerializeField] Board board;
        [SerializeField] BiomeSet biomes;
        [SerializeField] Material terrainMaterial;

        [Header("Mesh")]
        [SerializeField, Range(2, 16)] int resolution = 8;
        [SerializeField] float skirtDepth = 0.3f;

        [Header("Global noise")]
        [SerializeField] float noiseScale = 0.35f;
        [SerializeField] float noiseAmplitude = 0.2f;
        [SerializeField, Range(1, 6)] int octaves = 3;
        [Tooltip("Relief multiplier per level, starting at level 1")]
        [SerializeField] float[] levelMultipliers = { 1f, 0.8f, 0.6f };

        [Header("Blending")]
        [Tooltip("Normalized hex distance where the biome override starts fading into the global map")]
        [SerializeField, Range(0f, 1f)] float coreRadius = 0.45f;
        [Tooltip("Reach of the level blend, in hex sizes")]
        [SerializeField] float levelBlend = 1.25f;
        [Tooltip("Reach of the texture blend, in hex sizes")]
        [SerializeField] float textureBlend = 1.05f;

        readonly Dictionary<Hex, (MeshRenderer renderer, Mesh mesh)> built = new Dictionary<Hex, (MeshRenderer, Mesh)>();
        readonly HashSet<Hex> dirty = new HashSet<Hex>();
        Material material;
        Vector2 noiseOffset;
        int seed;

        // Data of the cell being built and its 6 neighbors, index 0 is the cell itself
        readonly Vector3[] nearCenters = new Vector3[7];
        readonly int[] nearLevels = new int[7];
        readonly int[] nearBiomes = new int[7];
        Vector3 coreCenter;
        int coreLevel;
        Biome coreBiome;
        Quaternion coreRotation;

        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector4> weightsA = new List<Vector4>();
        readonly List<Vector2> weightsB = new List<Vector2>();
        readonly List<int> tris = new List<int>();
        readonly float[] weights = new float[MaxBiomes];

        void Awake()
        {
            if (biomes.Count > MaxBiomes) Debug.LogError($"TerrainBuilder supports {MaxBiomes} biomes max");

            material = new Material(terrainMaterial);
            material.SetTexture(PatternsId, BuildPatternArray());
            Reseed(Random.Range(0, 100000));
        }

        void OnEnable()
        {
            board.Changed += OnChanged;
            board.Covered += OnCovered;
            board.Cleared += OnCleared;
        }

        void OnDisable()
        {
            board.Changed -= OnChanged;
            board.Covered -= OnCovered;
            board.Cleared -= OnCleared;
        }

        public void Reseed(int newSeed)
        {
            seed = newSeed;
            var rng = new System.Random(seed);
            noiseOffset = new Vector2(rng.Next(1000, 5000), rng.Next(1000, 5000));
            foreach (var hex in board.Cells.Keys) dirty.Add(hex);
        }

        void OnChanged(Hex[] cells)
        {
            foreach (var cell in cells)
            {
                dirty.Add(cell);
                foreach (var dir in Hex.Directions) dirty.Add(cell + dir);
            }
        }

        void OnCovered(MeshRenderer renderer) => renderer.gameObject.SetActive(false);

        void OnCleared()
        {
            foreach (var entry in built.Values) Destroy(entry.mesh);
            built.Clear();
            dirty.Clear();
        }

        void LateUpdate()
        {
            if (dirty.Count == 0) return;

            foreach (var hex in dirty)
                if (board.TryGetCell(hex, out var cell)) Build(hex, cell);
            dirty.Clear();
        }

        Texture2DArray BuildPatternArray()
        {
            var first = biomes[0].pattern;
            var array = new Texture2DArray(first.width, first.height, MaxBiomes, first.format, first.mipmapCount > 1)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            for (int i = 0; i < biomes.Count; i++) Graphics.CopyTexture(biomes[i].pattern, 0, array, i);
            return array;
        }

        void Build(Hex hex, Board.Cell cell)
        {
            if (!built.TryGetValue(hex, out var entry) || entry.renderer != cell.Renderer)
            {
                // A new tile covers this cell, the old mesh is not needed anymore
                if (entry.mesh) Destroy(entry.mesh);

                entry = (cell.Renderer, new Mesh { name = "Terrain" });
                cell.Renderer.GetComponent<MeshFilter>().sharedMesh = entry.mesh;
                cell.Renderer.sharedMaterial = material;
                built[hex] = entry;
            }

            Prepare(hex, cell);
            Fill(entry.mesh, entry.renderer.transform);
        }

        void Prepare(Hex hex, Board.Cell cell)
        {
            coreCenter = board.ToLocal(hex, 0);
            coreLevel = cell.Level;
            coreBiome = cell.Biome;
            coreRotation = Quaternion.Euler(0f, 0f, (float)new System.Random(hex.GetHashCode() ^ seed).NextDouble() * 360f);

            for (int i = 0; i < 7; i++)
            {
                var near = i == 0 ? hex : hex + Hex.Directions[i - 1];
                bool placed = board.TryGetCell(near, out var nearCell);
                nearCenters[i] = board.ToLocal(near, 0);
                nearLevels[i] = placed ? nearCell.Level : 0;
                nearBiomes[i] = placed ? biomes.IndexOf(nearCell.Biome) : -1;
            }
        }

        void Fill(Mesh mesh, Transform target)
        {
            verts.Clear();
            normals.Clear();
            weightsA.Clear();
            weightsB.Clear();
            tris.Clear();

            var toLocal = target.worldToLocalMatrix * board.transform.localToWorldMatrix;
            int n = resolution;

            for (int side = 0; side < 6; side++)
            {
                Vector3 a = HexMesh.Corner(board.HexSize, side);
                Vector3 b = HexMesh.Corner(board.HexSize, side + 1);

                // Triangular grid between the center and this edge
                int start = verts.Count;
                for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n - i; j++)
                {
                    var p = coreCenter + (a * i + b * j) / n;
                    p.y = Height(p);
                    AddVertex(p, Normal(p), toLocal);
                }

                for (int i = 0; i < n; i++)
                for (int j = 0; j < n - i; j++)
                {
                    int v0 = GridIndex(start, n, i, j);
                    int v1 = GridIndex(start, n, i + 1, j);
                    int v2 = GridIndex(start, n, i, j + 1);
                    AddTri(v0, v2, v1);
                    if (j < n - i - 1) AddTri(v1, v2, GridIndex(start, n, i + 1, j + 1));
                }

                // Skirt down to the sea where there is no neighbor
                if (nearBiomes[(5 - side) % 6 + 1] >= 0) continue;

                var outward = (a + b).normalized;
                int skirt = verts.Count;
                for (int s = 0; s <= n; s++)
                {
                    var p = coreCenter + Vector3.Lerp(a, b, (float)s / n);
                    p.y = Height(p);
                    AddVertex(p, outward, toLocal);
                    p.y = -skirtDepth;
                    AddVertex(p, outward, toLocal);
                }

                for (int s = 0; s < n; s++)
                {
                    int top = skirt + s * 2;
                    AddTri(top, top + 2, top + 3);
                    AddTri(top, top + 3, top + 1);
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetNormals(normals);
            mesh.SetUVs(1, weightsA);
            mesh.SetUVs(2, weightsB);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        static int GridIndex(int start, int n, int i, int j) => start + i * (n + 1) - i * (i - 1) / 2 + j;

        void AddTri(int a, int b, int c)
        {
            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }

        void AddVertex(Vector3 p, Vector3 normal, Matrix4x4 toLocal)
        {
            verts.Add(toLocal.MultiplyPoint3x4(p));
            normals.Add(toLocal.MultiplyVector(normal).normalized);

            System.Array.Clear(weights, 0, MaxBiomes);
            float total = 0f;
            for (int i = 0; i < 7; i++)
            {
                if (nearBiomes[i] < 0) continue;
                float w = Kernel(p, nearCenters[i], textureBlend);
                weights[nearBiomes[i]] += w;
                total += w;
            }
            for (int i = 0; i < MaxBiomes; i++) weights[i] /= total;

            weightsA.Add(new Vector4(weights[0], weights[1], weights[2], weights[3]));
            weightsB.Add(new Vector2(weights[4], weights[5]));
        }

        float Height(Vector3 p)
        {
            float level = 0f, total = 0f;
            for (int i = 0; i < 7; i++)
            {
                float w = Kernel(p, nearCenters[i], levelBlend);
                level += w * nearLevels[i];
                total += w;
            }
            level /= total;

            float noise = Noise(p);
            float relief = noiseAmplitude * LevelMultiplier(level);
            float global = level * board.TileHeight + noise * relief;

            float mask = 1f - Smooth(coreRadius, 1f, HexDistance(p - coreCenter));
            if (mask <= 0f) return global;

            var local = coreRotation * new Vector2(p.x - coreCenter.x, p.z - coreCenter.z);
            var uv = (Vector2)local / (2f * board.HexSize) + new Vector2(0.5f, 0.5f);
            float shape = (coreBiome.heightOffset + coreBiome.SampleHeight(uv)) * LevelMultiplier(coreLevel);
            float core = coreLevel * board.TileHeight + shape + noise * relief * coreBiome.noiseMultiplier;
            return Mathf.Lerp(global, core, mask);
        }

        Vector3 Normal(Vector3 p)
        {
            const float e = 0.05f;
            float left = Height(p + Vector3.left * e);
            float right = Height(p + Vector3.right * e);
            float back = Height(p + Vector3.back * e);
            float forward = Height(p + Vector3.forward * e);
            return new Vector3(left - right, 2f * e, back - forward).normalized;
        }

        float Noise(Vector3 p)
        {
            float sum = 0f, amplitude = 1f, total = 0f, frequency = noiseScale;
            for (int i = 0; i < octaves; i++)
            {
                sum += (Mathf.PerlinNoise(p.x * frequency + noiseOffset.x, p.z * frequency + noiseOffset.y) * 2f - 1f) * amplitude;
                total += amplitude;
                amplitude *= 0.5f;
                frequency *= 2f;
            }
            return sum / total;
        }

        float LevelMultiplier(float level)
        {
            float t = Mathf.Clamp(level - 1f, 0f, levelMultipliers.Length - 1);
            int i = (int)t;
            int j = Mathf.Min(i + 1, levelMultipliers.Length - 1);
            return Mathf.Lerp(levelMultipliers[i], levelMultipliers[j], t - i);
        }

        // 1 near the center, fading to 0 at reach (in hex sizes)
        float Kernel(Vector3 p, Vector3 center, float reach)
        {
            float d = Vector2.Distance(new Vector2(p.x, p.z), new Vector2(center.x, center.z)) / board.HexSize;
            return 1f - Smooth(0.5f, reach, d);
        }

        // 0 at the center, 1 on the hex edges
        float HexDistance(Vector3 d)
        {
            float x = Mathf.Abs(d.x);
            float a = Mathf.Abs(d.x * 0.5f + d.z * Sqrt3Half);
            float b = Mathf.Abs(d.x * 0.5f - d.z * Sqrt3Half);
            return Mathf.Max(x, Mathf.Max(a, b)) / (board.HexSize * Sqrt3Half);
        }

        static float Smooth(float from, float to, float x)
        {
            float t = Mathf.Clamp01((x - from) / (to - from));
            return t * t * (3f - 2f * t);
        }
    }
}
