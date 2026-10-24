using System.Collections.Generic;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Terrain
{
    // Random island of tiles with some stacking, to test the terrain blending
    public class TerrainLayoutGenerator : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField] TerrainBuilder terrain;
        [SerializeField] Tile tilePrefab;
        [SerializeField] BiomeSet biomes;
        [SerializeField] int tileCount = 40;
        [SerializeField, Range(0f, 1f)] float stackChance = 0.3f;

        readonly List<Hex> occupied = new List<Hex>();

        void Start() => Generate();

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.G)) Generate();
        }

        public void Generate()
        {
            terrain.Reseed(Random.Range(0, 100000));
            board.Clear();
            Place(new Hex(0, 0), Random.Range(0, 6));

            int placed = 1;
            for (int attempt = 0; placed < tileCount && attempt < tileCount * 50; attempt++)
            {
                occupied.Clear();
                occupied.AddRange(board.Cells.Keys);

                bool stack = Random.value < stackChance;
                var origin = occupied[Random.Range(0, occupied.Count)];
                if (!stack) origin += Hex.Directions[Random.Range(0, 6)];

                int rotation = Random.Range(0, 6);
                if (!Fits(Tile.Cells(origin, rotation), stack)) continue;

                Place(origin, rotation);
                placed++;
            }
        }

        // Expand on empty cells, or stack on a flat group of 3 cells
        bool Fits(Hex[] cells, bool stack)
        {
            int level = board.LevelAt(cells[0]);
            foreach (var cell in cells)
            {
                if (!board.Contains(cell)) return false;
                if (stack ? board.LevelAt(cell) != level || level == 0 : board.LevelAt(cell) != 0) return false;
            }
            return true;
        }

        void Place(Hex origin, int rotation)
        {
            var tile = Instantiate(tilePrefab);
            tile.Randomize(biomes);
            board.Place(tile, origin, rotation);
        }

        void OnGUI()
        {
            GUI.Label(new Rect(10, 30, 600, 25), "G regenerate layout and noise");
        }
    }
}
