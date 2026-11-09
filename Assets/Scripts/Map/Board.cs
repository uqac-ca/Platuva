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
        [Tooltip("Must match the tile prefab hex height")]
        [SerializeField] float tileHeight = 0.3f;
        [SerializeField] Material groundMaterial;

        readonly Dictionary<Hex, Cell> cells = new Dictionary<Hex, Cell>();
        readonly List<Tile> tiles = new List<Tile>();

        public event Action<Hex[]> Changed;
        public event Action<MeshRenderer> Covered;
        public event Action Cleared;

        public float HexSize => hexSize;
        public float TileHeight => tileHeight;
        public float WorldRadius => radius * hexSize * 1.7320508f;
        public IReadOnlyDictionary<Hex, Cell> Cells => cells;

        void Awake()
        {
            if (groundMaterial) BuildGround();
        }

        void BuildGround()
        {
            var cell = HexMesh.Prism(hexSize * 0.92f, 0.05f);
            var parts = new List<CombineInstance>();
            for (int q = -radius; q <= radius; q++)
            for (int r = -radius; r <= radius; r++)
            {
                var hex = new Hex(q, r);
                if (!Contains(hex)) continue;
                var matrix = Matrix4x4.Translate(hex.ToPosition(hexSize) + Vector3.down * 0.05f);
                parts.Add(new CombineInstance { mesh = cell, transform = matrix });
            }

            var mesh = new Mesh { name = "BoardGround" };
            mesh.CombineMeshes(parts.ToArray(), true, true);

            var ground = new GameObject("Ground");
            ground.transform.SetParent(transform, false);
            ground.AddComponent<MeshFilter>().sharedMesh = mesh;
            ground.AddComponent<MeshRenderer>().sharedMaterial = groundMaterial;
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
            var placed = Tile.Cells(origin, rotation);
            int level = LevelFor(placed);

            tile.transform.SetParent(transform, false);
            tile.SetPose(this, origin, rotation, level);
            for (int i = 0; i < 3; i++)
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

        public bool TryGetHex(Ray ray, out Hex hex)
        {
            hex = default;
            var plane = new Plane(transform.up, transform.position);
            if (!plane.Raycast(ray, out float distance)) return false;

            hex = Hex.FromPosition(transform.InverseTransformPoint(ray.GetPoint(distance)), hexSize);
            return true;
        }
    }
}
