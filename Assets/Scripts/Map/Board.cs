using System;
using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Map
{
    public class Board : MonoBehaviour
    {
        public struct Cell
        {
            public int Level;
            public Biome Biome;
            public MeshRenderer Renderer;
            // Which placed tile this hex belongs to (order of placement) and how that tile was turned
            public int TileIndex;
            public int Rotation;
        }

        [SerializeField] int radius = 10;
        [SerializeField] float hexSize = 1f;
        [Tooltip("Height of one level. Taller than the flat placeholder hexes (0.3) so levels read without the height map")]
        [SerializeField] float tileHeight = 0.45f;
        [SerializeField] Material groundMaterial;
        [Tooltip("Width of the grid lines on the ground, 0 for none")]
        [SerializeField] float gridLineWidth = 0.03f;
        [Tooltip("The first tile covers this hex")]
        [SerializeField] Color centerColor = new Color(0.93f, 0.76f, 0.28f);

        [Header("Open sea")]
        [Tooltip("No ground: the tiles rise out of the sea, the grid and the center hex are drawn on the water (Platuva/Ocean)")]
        [SerializeField] bool openSea;

        [Header("Island")]
        [Tooltip("Not used on the open sea. Platuva/IslandGround material: the board stands on a small island with beaches. Empty for the old flat hex ground")]
        [SerializeField] Material islandMaterial;
        [Tooltip("Where the sea is in game, must match MenuBackdrop. The tiles rise from under it")]
        [SerializeField] float seaLevel = -0.12f;
        [Tooltip("How far the island mesh goes past its shore, the rest is under the sea")]
        [SerializeField] float islandReach = 8f;
        [SerializeField] float islandStep = 0.45f;
        [SerializeField] int islandSeed = 7;

        readonly Dictionary<Hex, Cell> cells = new Dictionary<Hex, Cell>();
        readonly List<Tile> tiles = new List<Tile>();

        public event Action<Hex[]> Changed;
        public event Action<MeshRenderer> Covered;
        public event Action Cleared;

        // Set by the terrain when the ground is not at the flat tile top
        public Func<Hex, float> SurfaceHeight;

        // Set by the terrain: ground height at any point (board space) of a hex and around it
        public Func<Hex, Vector3, float> GroundHeight;

        // Set by the terrain: fills the vertex data that paints points (board space) near a hex like the ground there
        // (biome weights in uv1 and uv2, water and level in uv3), for meshes drawn with GroundMaterial
        public delegate bool GroundPainter(Hex hex, List<Vector3> points, List<Vector4> weightsA, List<Vector2> weightsB, List<Vector4> water);
        public GroundPainter GroundPaint;
        public Material GroundMaterial;

        // Ground height at the middle of a hex
        public float SurfaceY(Hex hex) =>
            SurfaceHeight != null && cells.ContainsKey(hex) ? SurfaceHeight(hex) : LevelAt(hex) * tileHeight;

        // Ground height at a point of a hex (board space), the relief seen on screen and not only its middle
        public float GroundY(Hex hex, Vector3 point) =>
            GroundHeight != null && cells.ContainsKey(hex) ? GroundHeight(hex, point) : SurfaceY(hex);

        public Vector3 SurfacePoint(Hex hex) => hex.ToPosition(hexSize) + Vector3.up * SurfaceY(hex);

        public float HexSize => hexSize;
        public float TileHeight => tileHeight;
        public float WorldRadius => radius * hexSize * 1.7320508f;
        public IReadOnlyDictionary<Hex, Cell> Cells => cells;

        public float SeaLevel => seaLevel;
        public bool OpenSea => openSea;

        // Read by Platuva/Ocean to draw the board on the water: x hex size, y radius in cells, z line width, w on
        static readonly int SeaGridId = Shader.PropertyToID("_PlatuvaSeaGrid");
        // xz board center, w on
        static readonly int SeaCenterId = Shader.PropertyToID("_PlatuvaSeaCenter");
        static readonly int SeaCenterColorId = Shader.PropertyToID("_PlatuvaSeaCenterColor");

        // The grid lines of the ground, shown or hidden with the BoardGrid option
        Material islandInstance;
        GameObject flatGrid;

        void Awake()
        {
            if (openSea) ApplySeaBoard();
            else if (groundMaterial) BuildGround();
            ApplyGridOption();
        }

        void OnEnable() => Platuva.Core.GameSettings.Changed += ApplyGridOption;
        void OnDisable() => Platuva.Core.GameSettings.Changed -= ApplyGridOption;

        // The menu sea has no board on it
        void OnDestroy()
        {
            if (!openSea) return;
            Shader.SetGlobalVector(SeaGridId, Vector4.zero);
            Shader.SetGlobalVector(SeaCenterId, Vector4.zero);
        }

        // The sea shader draws the grid and the first hex: nothing to build
        void ApplySeaBoard()
        {
            var p = transform.position;
            Shader.SetGlobalVector(SeaCenterId, new Vector4(p.x, 0f, p.z, 1f));
            Shader.SetGlobalColor(SeaCenterColorId, centerColor);
        }

        void ApplyGridOption()
        {
            bool show = Platuva.Core.GameSettings.BoardGrid;
            if (openSea)
                Shader.SetGlobalVector(SeaGridId, new Vector4(hexSize, radius, gridLineWidth * 1.4f, show ? 1f : 0f));
            // Negative width: the shader draws no line at all (0 still leaves a hairline of antialiasing)
            if (islandInstance) islandInstance.SetFloat("_LineWidth", show ? gridLineWidth * 1.4f : -1f);
            if (flatGrid) flatGrid.SetActive(show);
        }

        void BuildGround()
        {
            const float Thickness = 0.05f;
            var cell = HexMesh.Prism(hexSize, Thickness);

            if (islandMaterial) BuildIsland();
            else BuildFlatGround(cell, Thickness);

            // Raised a bit to win over the ground
            var center = new List<CombineInstance>
            {
                new CombineInstance { mesh = cell, transform = Matrix4x4.Translate(Vector3.down * Thickness + Vector3.up * 0.006f) }
            };
            var centerMaterial = new Material(groundMaterial) { name = "GroundCenter" };
            centerMaterial.color = centerColor;
            AddGround("Center", center, centerMaterial);

            var rim = new List<CombineInstance>
            {
                new CombineInstance { mesh = HexMesh.Ring(hexSize, 0.06f), transform = Matrix4x4.Translate(Vector3.up * 0.014f) }
            };
            var rimMaterial = new Material(groundMaterial) { name = "GroundCenterRim" };
            rimMaterial.color = Color.Lerp(centerColor, Color.black, 0.45f);
            AddGround("CenterRim", rim, rimMaterial);
        }

        // Hexes of flat ground with grid lines, used when there is no island material
        void BuildFlatGround(Mesh cell, float thickness)
        {
            var parts = new List<CombineInstance>();
            var lines = new List<CombineInstance>();
            var line = gridLineWidth > 0f ? HexMesh.Ring(hexSize, gridLineWidth) : null;
            for (int q = -radius; q <= radius; q++)
            for (int r = -radius; r <= radius; r++)
            {
                var hex = new Hex(q, r);
                if (!Contains(hex) || hex.Equals(new Hex(0, 0))) continue;
                var position = hex.ToPosition(hexSize);
                parts.Add(new CombineInstance { mesh = cell, transform = Matrix4x4.Translate(position + Vector3.down * thickness) });
                if (line) lines.Add(new CombineInstance { mesh = line, transform = Matrix4x4.Translate(position + Vector3.up * 0.002f) });
            }

            AddGround("Ground", parts, groundMaterial);

            if (line)
            {
                var lineMaterial = new Material(groundMaterial) { name = "GroundGrid" };
                lineMaterial.color = Color.Lerp(groundMaterial.color, Color.black, 0.2f);
                flatGrid = AddGround("GroundGrid", lines, lineMaterial);
            }
        }

        // The island under the whole board, its shader draws the grid lines
        void BuildIsland()
        {
            var material = new Material(islandMaterial) { name = "BoardIsland" };
            islandInstance = material;
            material.SetFloat("_HexSize", hexSize);
            material.SetFloat("_BoardRadius", radius);
            material.SetFloat("_SeaLevel", seaLevel);
            material.SetFloat("_LineWidth", gridLineWidth * 1.4f);

            var go = new GameObject("Island");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = IslandMesh.Build(hexSize, radius, seaLevel, islandReach, islandStep, islandSeed);
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        GameObject AddGround(string name, List<CombineInstance> parts, Material material)
        {
            var mesh = new Mesh { name = "Board" + name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(parts.ToArray(), true, true);

            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
            return go;
        }

        public bool Contains(Hex hex) => hex.Length <= radius;

        public bool TryGetCell(Hex hex, out Cell cell) => cells.TryGetValue(hex, out cell);

        public int LevelAt(Hex hex) => cells.TryGetValue(hex, out var cell) ? cell.Level : 0;

        public int LevelFor(Hex[] hexes)
        {
            int level = 0;
            foreach (var hex in hexes) level = Mathf.Max(level, LevelAt(hex));
            return level;
        }

        public void Place(Tile tile, Hex origin, int rotation)
        {
            var placed = Tile.Cells(origin, rotation,tile.CellCount);
            int level = LevelFor(placed);

            tile.transform.SetParent(transform, false);
            tile.SetPose(this, origin, rotation, level);
            for (int i = 0; i < tile.CellCount; i++)
            {
                if (cells.TryGetValue(placed[i], out var below)) Covered?.Invoke(below.Renderer);
                cells[placed[i]] = new Cell
                {
                    Level = level + 1, Biome = tile.Biomes[i], Renderer = tile.Hexes[i],
                    TileIndex = tiles.Count, Rotation = ((rotation % 6) + 6) % 6
                };
            }

            tiles.Add(tile);
            Changed?.Invoke(placed);
        }

        public void Clear()
        {
            foreach (var tile in tiles) Destroy(tile.gameObject);
            tiles.Clear();
            cells.Clear();
            Cleared?.Invoke();
        }

        public Vector3 ToLocal(Hex hex, int level) => hex.ToPosition(hexSize) + Vector3.up * (level * tileHeight);

        // Hex under a ray (the mouse): the first tile the ray meets, its top at its real height,
        // else the empty hex where the ray reaches the ground (to grow the island)
        // The ray is followed in small steps from above the highest tile down to the ground: no collider needed
        public bool TryGetHex(Ray ray, out Hex hex)
        {
            hex = default;
            var plane = new Plane(transform.up, transform.position);
            if (!plane.Raycast(ray, out float groundDistance)) return false;

            if (TryHitTiles(ray, groundDistance, out hex)) return true;

            hex = Hex.FromPosition(transform.InverseTransformPoint(ray.GetPoint(groundDistance)), hexSize);
            return true;
        }

        bool TryHitTiles(Ray ray, float groundDistance, out Hex hex)
        {
            hex = default;
            if (cells.Count == 0) return false;

            // In board space, where the tops of the tiles are SurfaceY above y = 0
            var origin = transform.InverseTransformPoint(ray.origin);
            var direction = transform.InverseTransformDirection(ray.direction).normalized;
            if (direction.y >= -0.0001f) return false;
            float scale = transform.TransformVector(direction).magnitude;

            // Start where the ray goes below the highest tile top, nothing to hit before
            int highest = 0;
            foreach (var cell in cells.Values) highest = Mathf.Max(highest, cell.Level);
            float top = (highest + 1) * tileHeight;
            float start = Mathf.Max(0f, (top - origin.y) / direction.y);
            float end = groundDistance / Mathf.Max(scale, 0.0001f);
            if (start >= end) return false;

            // Steps of a fifth of a hex, then a few halvings around the first hit for a clean edge
            float step = hexSize * 0.2f;
            float previous = start;
            for (float t = start; t <= end + step; t += step)
            {
                float at = Mathf.Min(t, end);
                if (!Below(origin + direction * at, out _))
                {
                    previous = at;
                    continue;
                }

                float above = previous, below = at;
                for (int i = 0; i < 6; i++)
                {
                    float middle = (above + below) * 0.5f;
                    if (Below(origin + direction * middle, out _)) below = middle;
                    else above = middle;
                }
                Below(origin + direction * below, out hex);
                return true;
            }
            return false;
        }

        // True when the point is under the top of the tile at its place
        bool Below(Vector3 local, out Hex hex)
        {
            hex = Hex.FromPosition(local, hexSize);
            return cells.ContainsKey(hex) && local.y <= SurfaceY(hex);
        }
    }
}
