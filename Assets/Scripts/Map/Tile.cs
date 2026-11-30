using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Platuva.Map
{
    // A Taluva style tile: one volcano and two terrain hexes, all touching each other
    // The hexes fill their cells. One outline goes around the three hexes together,
    // higher tiles are drawn a bit lighter
    public class Tile : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color DefaultOutline = new Color(0.1f, 0.08f, 0.07f);
        const float OutlineWidth = 0.07f;
        const float LightPerLevel = 0.15f;
        const float MaxLight = 0.45f;

        static readonly Dictionary<(float radius, float width, int skip), Mesh> outlineMeshes =
            new Dictionary<(float, float, int), Mesh>();

        [SerializeField] MeshRenderer[] hexes = new MeshRenderer[3];

        // Height map colors, one per level
        static readonly Color[] HeatColors =
        {
            new Color(0.20f, 0.40f, 0.95f), // level 1
            new Color(0.25f, 0.80f, 0.30f), // 2
            new Color(0.98f, 0.88f, 0.15f), // 3
            new Color(1.00f, 0.55f, 0.10f), // 4
            new Color(0.90f, 0.15f, 0.15f), // 5
            new Color(0.80f, 0.20f, 0.80f), // 6 and above
        };
        static readonly int HeatmapId = Shader.PropertyToID("_PlatuvaHeatmap");
        static readonly int[] HeatColorIds =
        {
            Shader.PropertyToID("_PlatuvaHeat0"), Shader.PropertyToID("_PlatuvaHeat1"), Shader.PropertyToID("_PlatuvaHeat2"),
            Shader.PropertyToID("_PlatuvaHeat3"), Shader.PropertyToID("_PlatuvaHeat4"), Shader.PropertyToID("_PlatuvaHeat5"),
        };
        static readonly HashSet<Tile> live = new HashSet<Tile>();
        static bool heatmap;

        MeshRenderer[] outlines;
        MeshFilter[] outlineFilters;
        Biome[] biomes;
        float outlineRadius;
        int outlineRotation = -1;
        Color outlineColor = DefaultOutline;
        float alpha = 1f;
        Color tint = Color.white;
        float tintAmount;
        bool dashedOutline;
        float outlineScale = 1f;

        public static bool Heatmap
        {
            get => heatmap;
            set
            {
                if (heatmap == value) return;
                heatmap = value;
                foreach (var tile in live) tile.ApplyColors();
                // Same colors in the terrain shader
                Shader.SetGlobalFloat(HeatmapId, heatmap ? 1f : 0f);
                if (heatmap)
                    for (int i = 0; i < HeatColors.Length; i++) Shader.SetGlobalColor(HeatColorIds[i], HeatColors[i]);
            }
        }

        // Color of a height level, 1 is a tile on the ground
        public static Color HeatColor(int level) => HeatColors[Mathf.Clamp(level, 1, HeatColors.Length) - 1];
        public static int HeatLevels => HeatColors.Length;

        // Reset when domain reload is off
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            heatmap = false;
            live.Clear();
            Shader.SetGlobalFloat(HeatmapId, 0f);
        }

        public MeshRenderer[] Hexes => hexes;
        public int CellCount => hexes != null ? hexes.Length : 0; 
        public Biome[] Biomes => biomes ??= new Biome[Mathf.Max(0, CellCount)];
        // Level the tile stands on, 0 on the ground
        public int Level { get; private set; }

        public static Hex[] Cells(Hex origin, int rotation, int cellCount = 3)
        {
            int rot = ((rotation % 6) + 6) % 6;
            
            if (cellCount == 2)
                return new[] { origin, origin + Hex.Directions[rot] };
            
            return new[]
            {
                origin,
                origin + Hex.Directions[rot],
                origin + Hex.Directions[(rot + 1) % 6]
            };
        }

        // Edges of hex 0, 1 or 2 shared with the rest of the tile, one bit per edge (see HexMesh.Ring)
        // Hex 1 lies in direction rotation, hex 2 in rotation + 1
        public static int SharedEdges(int hex, int rotation, int cellCount = 3)
        {
            int r = ((rotation % 6) + 6) % 6;

            if (cellCount == 2)
            {
                int dir = hex == 0 ? r : (r + 3) % 6;
                return 1 << (5 - dir % 6);
            }
            
            int a, b;
            if (hex == 0) { a = r; b = r + 1; }
            else if (hex == 1) { a = r + 3; b = r + 2; }
            else { a = r + 4; b = r + 5; }
            // Direction d looks at the edge 5 - d
            return 1 << (5 - a % 6) | 1 << (5 - b % 6);
        }

        // Cached outline mesh
        public static Mesh OutlineMesh(float radius, float width, int skipEdges)
        {
            var key = (radius, width, skipEdges);
            if (!outlineMeshes.TryGetValue(key, out var mesh) || !mesh)
                outlineMeshes[key] = mesh = HexMesh.Ring(radius, width, skipEdges);
            return mesh;
        }

        static readonly Dictionary<(float radius, float width, int skip), Mesh> dashedMeshes =
            new Dictionary<(float, float, int), Mesh>();

        // Cached dashed outline (accessibility patterns: a refused pose)
        public static Mesh DashedOutlineMesh(float radius, float width, int skipEdges)
        {
            var key = (radius, width, skipEdges);
            if (!dashedMeshes.TryGetValue(key, out var mesh) || !mesh)
                dashedMeshes[key] = mesh = HexMesh.DashedRing(radius, width, skipEdges);
            return mesh;
        }

        void Awake()
        {
            if (biomes == null || biomes.Length != CellCount)
                biomes = new Biome[Mathf.Max(0, CellCount)];
            CreateOutlines();
        }

        void OnEnable()
        {
            live.Add(this);
            // Ghost shown again while the height map is on
            if (heatmap) ApplyColors();
        }

        void OnDisable() => live.Remove(this);

        void CreateOutlines()
        {
            if (outlines != null) return;
            outlines = new MeshRenderer[hexes.Length];
            outlineFilters = new MeshFilter[hexes.Length];
            for (int i = 0; i < CellCount; i++)
            {
                var hex = hexes[i];
                var filter = hex ? hex.GetComponent<MeshFilter>() : null;
                if (!filter || !filter.sharedMesh) continue;

                var bounds = filter.sharedMesh.bounds;
                // Corner radius of a pointy top hex is its half depth
                outlineRadius = bounds.max.z;

                var go = new GameObject("Outline");
                go.transform.SetParent(hex.transform, false);
                go.transform.localPosition = Vector3.up * (bounds.max.y + 0.004f);
                outlineFilters[i] = go.AddComponent<MeshFilter>();
                outlineFilters[i].sharedMesh = OutlineMesh(outlineRadius, OutlineWidth, 0);
                var outline = go.AddComponent<MeshRenderer>();
                outline.sharedMaterial = hex.sharedMaterial;
                outline.shadowCastingMode = ShadowCastingMode.Off;
                outlines[i] = outline;
            }
            ApplyColors();
        }

        public void Randomize(BiomeSet set)
        {
            Biomes[0] = set.volcano;
            for (int i = 1; i < CellCount; i++) 
                Biomes[i] = set.RandomTerrain();
            ApplyColors();
        }

        public void CopyBiomes(Tile other)
        {
            int count = Mathf.Min(Biomes.Length, other.Biomes.Length);
            for (int i = 0; i < count; i++)
                Biomes[i] = other.Biomes[i];
            ApplyColors();
        }

        public void SetBiomes(Biome volcano, Biome a, Biome b)
        {
            Biomes[0] = volcano;
            Biomes[1] = a;
            if (Biomes.Length > 2) Biomes[2] = b;
            ApplyColors();
        }
        public void SetBiomes(params Biome[] selected)
        {
            if (selected == null) return;
            int count = Mathf.Min(Biomes.Length, selected.Length);
            for (int i = 0; i < count; i++)
                Biomes[i] = selected[i];
            ApplyColors();
        }

        public void SetGhost(Material material, float ghostAlpha)
        {
            alpha = ghostAlpha;
            foreach (var hex in hexes) hex.sharedMaterial = material;
            ApplyColors();
        }

        // Dark by default, the placement ghost uses it to show green or red
        public void SetOutline(Color color)
        {
            outlineColor = color;
            ApplyColors();
        }

        // Color mixed into the terrain colors (0: none), the placement ghost turns green or red with it
        public void SetTint(Color color, float amount)
        {
            if (color == tint && Mathf.Approximately(amount, tintAmount)) return;
            tint = color;
            tintAmount = amount;
            ApplyColors();
        }

        public void SetPose(Board board, Hex origin, int rotation, int level)
        {
            transform.localPosition = board.ToLocal(origin, level);
            var offsets = Cells(new Hex(0, 0), rotation, CellCount);
            for (int i = 0; i < CellCount; i++)
                hexes[i].transform.localPosition = offsets[i].ToPosition(board.HexSize);

            UpdateOutlineShape(rotation);

            if (Level == level) return;
            Level = level;
            ApplyColors();
        }

        // Accessibility patterns on the placement ghost: a dashed outline (refused pose), wider lines
        public void SetOutlineStyle(bool dashed, float widthScale)
        {
            if (dashed == dashedOutline && Mathf.Approximately(widthScale, outlineScale)) return;
            dashedOutline = dashed;
            outlineScale = widthScale;
            int rotation = outlineRotation;
            outlineRotation = -1;
            UpdateOutlineShape(rotation < 0 ? 0 : rotation);
        }

        // Only the outer edges of the tile get a line
        void UpdateOutlineShape(int rotation)
        {
            rotation = ((rotation % 6) + 6) % 6;
            if (outlineFilters == null || rotation == outlineRotation) return;
            outlineRotation = rotation;
            float width = OutlineWidth * outlineScale;
            for (int i = 0; i < CellCount; i++)
                if (outlineFilters[i])
                    outlineFilters[i].sharedMesh = dashedOutline
                        ? DashedOutlineMesh(outlineRadius, width, SharedEdges(i, rotation, CellCount))
                        : OutlineMesh(outlineRadius, width, SharedEdges(i, rotation, CellCount));
        }

        void ApplyColors()
        {
            var block = new MaterialPropertyBlock();
            float light = Mathf.Min(MaxLight, Level * LightPerLevel);
            for (int i = 0; i < CellCount; i++)
            {
                if (!hexes[i]) continue;
                Color color;
                // A tile standing on level n has its hexes on level n + 1
                if (heatmap) color = HeatColor(Level + 1);
                else if (Biomes[i]) color = Color.Lerp(Biomes[i].color, Color.white, light);
                else continue;
                if (tintAmount > 0f) color = Color.Lerp(color, tint, tintAmount);
                color.a = alpha;
                block.SetColor(ColorId, color);
                hexes[i].SetPropertyBlock(block);
            }

            if (outlines == null) return;
            block.SetColor(ColorId, outlineColor);
            foreach (var outline in outlines)
                if (outline) outline.SetPropertyBlock(block);
        }
    }
}
