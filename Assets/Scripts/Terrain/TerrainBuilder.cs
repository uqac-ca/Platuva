using System.Collections.Generic;
using Platuva.Core;
using Platuva.Map;
using UnityEngine;
using UnityEngine.Rendering;

namespace Platuva.Terrain
{
    // Replaces placed hex meshes with terrain generated from one continuous height field.
    // Water biome cells carve a basin and get a water surface (Platuva/TerrainWater), neighbours merge into one lake.
    // Hex borders only follow the global noise and a blended level, so neighbors always match.
    // The hex core blends into the biome override (height map, offset, noise multiplier).
    public class TerrainBuilder : MonoBehaviour
    {
        const int MaxBiomes = 6;
        const float Sqrt3Half = 0.8660254f;
        static readonly int PatternsId = Shader.PropertyToID("_Patterns");
        static readonly int DetailsId = Shader.PropertyToID("_Details");
        // Where there is no water
        const float NoWater = -1000f;
        // Extra depth needed to hold water where a lake barely reaches
        const float DryMargin = 0.35f;
        // A lake only holds water where its natural ground (before the basin is carved) reaches the waterline:
        // full down to HoldKeep under it, none past HoldDrop. Where the ground falls away (a lower tile, the sea)
        // the flat surface would otherwise hang in the air over the slope as a thin film
        const float HoldKeep = 0.04f;
        const float HoldDrop = 0.2f;

        [SerializeField] Board board;
        [SerializeField] BiomeSet biomes;
        [SerializeField] Material terrainMaterial;

        [Header("Mesh")]
        [SerializeField, Range(2, 24)] int resolution = 12;
        [Tooltip("How far under the foot of the tiles their sides go, past the troughs of the waves")]
        [SerializeField] float skirtDepth = 0.6f;

        [Header("Water")]
        [Tooltip("Water surface material, empty for no water")]
        [SerializeField] Material waterMaterial;
        [Tooltip("How far the water surface lies under the top of its tile")]
        [SerializeField] float waterDrop = 0.07f;
        [Tooltip("Depth of the basin under the surface")]
        [SerializeField] float lakeDepth = 0.32f;
        [Tooltip("Reach of a water cell in hex sizes, overlapping cells merge")]
        [SerializeField] float lakeReach = 1.2f;
        [SerializeField, Range(4, 28)] int waterResolution = 16;

        [Header("Volcano")]
        [Tooltip("Depth of the crater dug in the middle of a volcano hex")]
        [SerializeField] float craterDepth = 0.2f;
        [Tooltip("Radius of the crater, in hex sizes")]
        [SerializeField] float craterRadius = 0.42f;
        [Tooltip("Radius of the lava pool at the bottom of the crater, in hex sizes")]
        [SerializeField] float lavaRadius = 0.27f;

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

        [Header("Tile borders")]
        [Tooltip("Line along the edges of each tile on the height map (Tab), so the shape of every tile stays readable (option Contours des tuiles)")]
        [SerializeField] Color borderColor = new Color(0.03f, 0.02f, 0.02f, 0.95f);
        [Tooltip("Width of the line on each side of a tile edge, in hex sizes")]
        [SerializeField] float borderWidth = 0.06f;
        [Tooltip("Height of the line over the ground, against z-fighting")]
        [SerializeField] float borderLift = 0.02f;
        [Tooltip("Rounding passes on the corners of the tile outlines, 0 for sharp hex corners")]
        [SerializeField, Range(0, 4)] int borderSmoothing = 2;

        class WaterEntry
        {
            public MeshRenderer owner, renderer;
            public Mesh mesh;
        }

        readonly Dictionary<Hex, (MeshRenderer renderer, Mesh mesh)> built = new Dictionary<Hex, (MeshRenderer, Mesh)>();
        readonly Dictionary<Hex, WaterEntry> waters = new Dictionary<Hex, WaterEntry>();
        readonly HashSet<Hex> dirty = new HashSet<Hex>();
        // Outline of each placed tile (by Board.Cell.TileIndex), a child of the tile
        readonly Dictionary<int, (MeshRenderer renderer, Mesh mesh)> borders = new Dictionary<int, (MeshRenderer, Mesh)>();
        readonly HashSet<int> dirtyTiles = new HashSet<int>();
        readonly HashSet<int> liveTiles = new HashSet<int>();
        readonly List<int> deadTiles = new List<int>();
        readonly List<Hex> tileHexes = new List<Hex>();
        readonly List<Vector3> borderVerts = new List<Vector3>();
        readonly List<int> borderTris = new List<int>();
        Material borderMaterial;
        // Borders shown right now: only on the height map (Tab), when the option is on
        bool bordersShown;
        Material material;
        Vector2 noiseOffset;
        int seed;

        // Data of the cell being built and its 6 neighbors, index 0 is the cell itself
        readonly Vector3[] nearCenters = new Vector3[7];
        readonly int[] nearLevels = new int[7];
        readonly int[] nearBiomes = new int[7];
        readonly bool[] nearWater = new bool[7];
        // Water height for points no water cell reaches
        float waterFallback = NoWater;
        Vector3 coreCenter;
        int coreLevel;
        Biome coreBiome;
        Quaternion coreRotation;
        // Cell the data above belongs to, so SurfaceAt does not prepare it again for every point
        Hex preparedHex;
        bool prepared;
        // Cell prepared by the last outside query (heights and paint under buildings, many points in a row)
        bool hasPrepared;

        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Vector4> weightsA = new List<Vector4>();
        readonly List<Vector2> weightsB = new List<Vector2>();
        // x water height, y lake influence, z cell level, w lava
        readonly List<Vector4> weightsC = new List<Vector4>();
        readonly List<Vector3> waterVerts = new List<Vector3>();
        readonly List<Vector3> waterNormals = new List<Vector3>();
        readonly List<Vector2> waterDepths = new List<Vector2>();
        readonly List<int> tris = new List<int>();
        readonly float[] weights = new float[MaxBiomes];

        void Awake()
        {
            if (biomes.Count > MaxBiomes) Debug.LogError($"TerrainBuilder supports {MaxBiomes} biomes max");

            material = new Material(terrainMaterial);
            material.SetTexture(PatternsId, BuildArray(b => b.pattern, false));
            material.SetTexture(DetailsId, BuildArray(b => b.detail ? b.detail : b.pattern, true));
            // Unlit and transparent, always included in builds
            borderMaterial = new Material(Shader.Find("Sprites/Default")) { name = "TileBorder", color = borderColor };
            Reseed(Random.Range(0, 100000));
        }

        void OnEnable()
        {
            board.Changed += OnChanged;
            board.SurfaceHeight = HeightAtCenter;
            board.GroundHeight = HeightAt;
            board.GroundPaint = PaintGround;
            board.GroundMaterial = material;
            board.Covered += OnCovered;
            board.Cleared += OnCleared;
            GameSettings.Changed += ShowBorders;
        }

        void OnDisable()
        {
            board.Changed -= OnChanged;
            if (board.SurfaceHeight == (System.Func<Hex, float>)HeightAtCenter) board.SurfaceHeight = null;
            if (board.GroundHeight == (System.Func<Hex, Vector3, float>)HeightAt) board.GroundHeight = null;
            if (board.GroundMaterial == material)
            {
                board.GroundPaint = null;
                board.GroundMaterial = null;
            }
            board.Covered -= OnCovered;
            board.Cleared -= OnCleared;
            GameSettings.Changed -= ShowBorders;
        }

        // Ground height at the middle of a cell, the water surface on water
        float HeightAtCenter(Hex hex)
        {
            if (!board.TryGetCell(hex, out var cell)) return 0f;
            Prepare(hex, cell);
            float height = Height(coreCenter);
            if (nearWater[0] && Lake(coreCenter, out float surface) > 0.1f) height = Mathf.Max(height, surface);
            return height;
        }

        // Ground height at a point of a cell or close to it (board space), the water surface over a lake.
        // The same field the meshes are built from, so buildings can stand on the relief seen on screen
        float HeightAt(Hex hex, Vector3 point)
        {
            if (!PrepareOnce(hex)) return 0f;
            float height = Height(point);
            if (Lake(point, out float surface) > 0.1f) height = Mathf.Max(height, surface);
            return height;
        }

        // Vertex data painting points (board space) like the ground of a cell and around it, so another mesh drawn
        // with the terrain material (the mound under a building) wears the same biomes, wetness and level
        bool PaintGround(Hex hex, List<Vector3> points, List<Vector4> a, List<Vector2> b, List<Vector4> water)
        {
            a.Clear();
            b.Clear();
            water.Clear();
            if (!PrepareOnce(hex)) return false;
            foreach (var p in points) Paint(p, a, b, water);
            return true;
        }

        bool PrepareOnce(Hex hex)
        {
            if (hasPrepared && preparedHex.Equals(hex)) return true;
            if (!board.TryGetCell(hex, out var cell)) return false;
            Prepare(hex, cell);
            hasPrepared = true;
            preparedHex = hex;
            return true;
        }

        public void Reseed(int newSeed)
        {
            seed = newSeed;
            hasPrepared = false;
            var rng = new System.Random(seed);
            noiseOffset = new Vector2(rng.Next(1000, 5000), rng.Next(1000, 5000));
            prepared = false;
            foreach (var hex in board.Cells.Keys) dirty.Add(hex);
        }

        void OnChanged(Hex[] cells)
        {
            hasPrepared = false;
            prepared = false;
            foreach (var cell in cells)
            {
                dirty.Add(cell);
                foreach (var dir in Hex.Directions) dirty.Add(cell + dir);
            }
        }

        void OnCovered(MeshRenderer renderer) => renderer.gameObject.SetActive(false);

        void OnCleared()
        {
            hasPrepared = false;
            foreach (var entry in built.Values) Destroy(entry.mesh);
            foreach (var water in waters.Values)
                if (water.mesh) Destroy(water.mesh);
            foreach (var border in borders.Values)
                if (border.mesh) Destroy(border.mesh);
            built.Clear();
            waters.Clear();
            borders.Clear();
            dirtyTiles.Clear();
            dirty.Clear();
            prepared = false;
        }

        void LateUpdate()
        {
            if (BordersVisible != bordersShown) ShowBorders();
            if (dirty.Count == 0) return;

            foreach (var hex in dirty)
            {
                if (!board.TryGetCell(hex, out var cell)) continue;
                Build(hex, cell);
                dirtyTiles.Add(cell.TileIndex);
            }
            dirty.Clear();
            BuildBorders();
        }

        // One slice per biome, same size and format
        Texture2DArray BuildArray(System.Func<Biome, Texture2D> pick, bool linear)
        {
            var first = pick(biomes[0]);
            var array = new Texture2DArray(first.width, first.height, MaxBiomes, first.format, first.mipmapCount > 1, linear)
            {
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8
            };
            for (int i = 0; i < biomes.Count; i++) Graphics.CopyTexture(pick(biomes[i]), 0, array, i);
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

                // Hide the flat tile outline
                foreach (var ring in cell.Renderer.GetComponentsInChildren<MeshRenderer>())
                    if (ring != cell.Renderer && ring.name == "Outline") ring.enabled = false;
            }

            Prepare(hex, cell);
            Fill(entry.mesh, entry.renderer.transform);
            BuildWater(hex, entry.renderer);
        }

        // ---------------------------------------------------------------- tile borders

        // Shown on the height map only (Tab).
        // A ribbon on the ground along the outline of each tile: towards the sea, an empty cell or another tile.
        // The tile on the other side draws its half, so the line is centred. The corners are rounded (HexOutline)
        // and the line follows the ground. Rebuilt for the tiles of the rebuilt cells
        void BuildBorders()
        {
            liveTiles.Clear();
            foreach (var cell in board.Cells.Values) liveTiles.Add(cell.TileIndex);

            // Tiles now fully covered lose their outline
            deadTiles.Clear();
            foreach (var index in borders.Keys)
                if (!liveTiles.Contains(index)) deadTiles.Add(index);
            foreach (var index in deadTiles)
            {
                var border = borders[index];
                if (border.renderer) Destroy(border.renderer.gameObject);
                if (border.mesh) Destroy(border.mesh);
                borders.Remove(index);
            }

            foreach (var index in dirtyTiles)
                if (liveTiles.Contains(index)) BuildBorder(index);
            dirtyTiles.Clear();
        }

        void BuildBorder(int tileIndex)
        {
            tileHexes.Clear();
            Transform owner = null;
            foreach (var pair in board.Cells)
            {
                if (pair.Value.TileIndex != tileIndex) continue;
                tileHexes.Add(pair.Key);
                if (!owner && pair.Value.Renderer) owner = pair.Value.Renderer.transform.parent;
            }
            if (tileHexes.Count == 0 || !owner) return;

            if (!borders.TryGetValue(tileIndex, out var border) || !border.renderer || border.renderer.transform.parent != owner)
            {
                if (border.renderer) Destroy(border.renderer.gameObject);
                if (border.mesh) Destroy(border.mesh);
                var go = new GameObject("TileBorder");
                go.transform.SetParent(owner, false);
                var mesh = new Mesh { name = "TileBorder" };
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = borderMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                border = (renderer, mesh);
                borders[tileIndex] = border;
            }
            border.renderer.enabled = BordersVisible;

            borderVerts.Clear();
            borderTris.Clear();
            float size = board.HexSize;
            var loops = HexOutline.Loops(tileHexes, size, borderSmoothing, size / resolution);
            HexOutline.Ribbon(loops, borderWidth * size, borderLift, p => SurfaceAt(p, tileHexes),
                ToLocal(border.renderer.transform), borderVerts, borderTris);

            border.mesh.Clear();
            border.mesh.indexFormat = borderVerts.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            border.mesh.SetVertices(borderVerts);
            border.mesh.SetTriangles(borderTris, 0);
            border.mesh.RecalculateBounds();
        }

        // Ground under a point of the board plane (x, z), or the lake surface over it. Points off the placed cells
        // (a rounded corner reaching over the sea) take the nearest hex of the group.
        // Used for the tile outlines and the village outlines of the height map
        public float SurfaceAt(Vector2 point, IList<Hex> group)
        {
            var p = new Vector3(point.x, 0f, point.y);
            var hex = Hex.FromPosition(p, board.HexSize);
            if (!board.Cells.ContainsKey(hex) && group != null && group.Count > 0)
            {
                float best = float.MaxValue;
                foreach (var candidate in group)
                {
                    float d = (candidate.ToPosition(board.HexSize) - p).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    hex = candidate;
                }
            }
            if (!board.TryGetCell(hex, out var cell)) return 0f;
            if (!prepared || !preparedHex.Equals(hex)) Prepare(hex, cell);

            float height = Height(p);
            if (Lake(p, out float surface) > 0.05f) height = Mathf.Max(height, surface);
            return height;
        }

        static bool BordersVisible => Tile.Heatmap && GameSettings.TileBorders;

        void ShowBorders()
        {
            bordersShown = BordersVisible;
            foreach (var border in borders.Values)
                if (border.renderer) border.renderer.enabled = bordersShown;
        }

        void Prepare(Hex hex, Board.Cell cell)
        {
            hasPrepared = false;
            preparedHex = hex;
            prepared = true;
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
                nearWater[i] = placed && nearCell.Biome && nearCell.Biome.isWater;
            }

            float levels = 0f;
            int waterCells = 0;
            for (int i = 0; i < 7; i++)
            {
                if (!nearWater[i]) continue;
                levels += nearLevels[i];
                waterCells++;
            }
            waterFallback = waterCells > 0 ? levels / waterCells * board.TileHeight - waterDrop : NoWater;
        }

        void Fill(Mesh mesh, Transform target)
        {
            verts.Clear();
            normals.Clear();
            weightsA.Clear();
            weightsB.Clear();
            weightsC.Clear();
            tris.Clear();

            var toLocal = ToLocal(target);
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
            mesh.SetUVs(3, weightsC);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        // Flat water mesh over the cell, uv0.x is the water depth and the shore is where it reaches 0
        void BuildWater(Hex hex, MeshRenderer owner)
        {
            bool any = false;
            for (int i = 0; i < 7; i++) any |= nearWater[i];

            waters.TryGetValue(hex, out var water);
            if (water != null && water.owner != owner)
            {
                // A new tile covers this cell
                if (water.renderer) Destroy(water.renderer.gameObject);
                if (water.mesh) Destroy(water.mesh);
                waters.Remove(hex);
                water = null;
            }

            if (!any || !waterMaterial)
            {
                if (water != null && water.renderer) water.renderer.enabled = false;
                return;
            }

            if (water == null)
            {
                var go = new GameObject("Water");
                go.transform.SetParent(owner.transform, false);
                var filter = go.AddComponent<MeshFilter>();
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = waterMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                water = new WaterEntry { owner = owner, renderer = renderer, mesh = new Mesh { name = "Water" } };
                filter.sharedMesh = water.mesh;
                waters[hex] = water;
            }

            water.renderer.enabled = true;
            FillWater(water.mesh, water.renderer.transform);
        }

        void FillWater(Mesh mesh, Transform target)
        {
            waterVerts.Clear();
            waterNormals.Clear();
            waterDepths.Clear();
            tris.Clear();

            var toLocal = ToLocal(target);
            int n = waterResolution;

            for (int side = 0; side < 6; side++)
            {
                Vector3 a = HexMesh.Corner(board.HexSize, side);
                Vector3 b = HexMesh.Corner(board.HexSize, side + 1);

                int start = waterVerts.Count;
                for (int i = 0; i <= n; i++)
                for (int j = 0; j <= n - i; j++)
                {
                    var p = coreCenter + (a * i + b * j) / n;
                    float mask = Lake(p, out float surface);
                    float depth = surface - Height(p);
                    // Where a lake barely reaches, the ground must lie well under the surface to hold water,
                    // and where it does not reach at all there is none, however low the ground (a lower tile)
                    float dry = 1f - Smooth(0f, 0.4f, mask);
                    depth -= dry * Mathf.Max(DryMargin, depth + 0.01f);
                    waterVerts.Add(toLocal.MultiplyPoint3x4(new Vector3(p.x, surface, p.z)));
                    waterNormals.Add(toLocal.MultiplyVector(Vector3.up).normalized);
                    waterDepths.Add(new Vector2(depth, 0f));
                }

                for (int i = 0; i < n; i++)
                for (int j = 0; j < n - i; j++)
                {
                    int v0 = GridIndex(start, n, i, j);
                    int v1 = GridIndex(start, n, i + 1, j);
                    int v2 = GridIndex(start, n, i, j + 1);
                    AddWaterTri(v0, v2, v1);
                    if (j < n - i - 1) AddWaterTri(v1, v2, GridIndex(start, n, i + 1, j + 1));
                }
            }

            mesh.Clear();
            mesh.SetVertices(waterVerts);
            mesh.SetNormals(waterNormals);
            mesh.SetUVs(0, waterDepths);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            // Room for the waves
            var bounds = mesh.bounds;
            bounds.Expand(0.2f);
            mesh.bounds = bounds;
        }

        // Board space to the local space of a part of a tile, as it will be at rest:
        // a tile rising out of the sea (TileEmerge) gets the meshes of its final place
        Matrix4x4 ToLocal(Transform target) =>
            target.worldToLocalMatrix * Matrix4x4.Translate(TileEmerge.WorldOffset(target, board.transform))
                                      * board.transform.localToWorldMatrix;

        // Skip triangles on dry ground
        void AddWaterTri(int a, int b, int c)
        {
            if (Mathf.Max(waterDepths[a].x, Mathf.Max(waterDepths[b].x, waterDepths[c].x)) <= -0.01f) return;
            AddTri(a, b, c);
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
            Paint(p, weightsA, weightsB, weightsC);
        }

        // Biome weights, water and level at p, for the cell prepared
        void Paint(Vector3 p, List<Vector4> a, List<Vector2> b, List<Vector4> water)
        {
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

            a.Add(new Vector4(weights[0], weights[1], weights[2], weights[3]));
            b.Add(new Vector2(weights[4], weights[5]));

            float mask = Lake(p, out float surface);
            // The mask fades the water effects on the ground
            water.Add(new Vector4(surface, mask, coreLevel, Lava(p)));
        }

        // Ground with the lake basins carved in
        float Height(Vector3 p)
        {
            float height = GroundHeight(p);
            float mask = Lake(p, out float surface);
            if (mask <= 0f) return height;

            // Deeper in the middle, never above the ground
            float bed = surface - lakeDepth * (0.75f + 0.25f * Noise(p * 1.7f));
            return Mathf.Lerp(height, Mathf.Min(height, bed), mask);
        }

        // Lake influence at p (0 to 1) and the water height there
        // A lake lies at one level: only the water cells of that level (the nearest one's) merge.
        // The other cells shape its border:
        //  - empty or lower: dry rim, no water over the void or a lower tile
        //  - taller: wall, the lake does not enter
        //  - same level, other biome: small spill, like a bay
        float Lake(Vector3 p, out float surface)
        {
            int nearest = -1;
            float nearestDistance = float.MaxValue;
            for (int i = 0; i < 7; i++)
            {
                if (!nearWater[i]) continue;
                float d = Distance(p, nearCenters[i]);
                if (d >= nearestDistance) continue;
                nearestDistance = d;
                nearest = i;
            }

            if (nearest < 0)
            {
                surface = waterFallback;
                return 0f;
            }

            int level = nearLevels[nearest];
            surface = level * board.TileHeight - waterDrop;

            float sum = 0f;
            for (int i = 0; i < 7; i++)
                if (nearWater[i] && nearLevels[i] == level) sum += Kernel(p, nearCenters[i], lakeReach);
            float mask = Smooth(0f, 1f, Mathf.Min(1f, sum));

            for (int i = 0; i < 7; i++)
            {
                if (nearWater[i] && nearLevels[i] == level) continue;
                float d = Distance(p, nearCenters[i]);
                if (nearBiomes[i] < 0 || nearLevels[i] < level)
                    // 0.866 is the shared edge
                    mask *= Smooth(0.9f, 1.5f, d);
                else if (nearLevels[i] > level)
                    mask *= Smooth(0.45f, 0.95f, d);
            }

            // No basin and no water where the natural ground lies under the waterline: the shore stops at the brink.
            // Deep inside a lake (merged cells) the basin holds anyway, so it never gets holes
            if (mask > 0f && mask < 1f)
            {
                float holds = Smooth(surface - HoldDrop, surface - HoldKeep, GroundHeight(p));
                mask *= Mathf.Max(holds, Smooth(0.85f, 1f, mask));
            }
            return mask;
        }

        // In hex sizes, on the ground plane
        float Distance(Vector3 p, Vector3 center) =>
            Vector2.Distance(new Vector2(p.x, p.z), new Vector2(center.x, center.z)) / board.HexSize;

        float GroundHeight(Vector3 p)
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
            // A bowl in the top of the cone, the lava pool lies at its bottom
            if (IsVolcano) shape -= craterDepth * (1f - Smooth(lavaRadius * 0.5f, craterRadius, Distance(p, coreCenter)));
            float core = coreLevel * board.TileHeight + shape + noise * relief * coreBiome.noiseMultiplier;
            return Mathf.Lerp(global, core, mask);
        }

        bool IsVolcano => coreBiome && coreBiome == biomes.volcano;

        // Lava pool in the crater of a volcano cell: 1 inside, fading out at its rim
        float Lava(Vector3 p) => IsVolcano ? 1f - Smooth(lavaRadius * 0.7f, lavaRadius, Distance(p, coreCenter)) : 0f;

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
