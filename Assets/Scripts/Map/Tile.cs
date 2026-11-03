using UnityEngine;

namespace Platuva.Map
{
    // A Taluva style tile: one volcano and two terrain hexes, all touching each other
    public class Tile : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] MeshRenderer[] hexes = new MeshRenderer[3];

        float alpha = 1f;

        public MeshRenderer[] Hexes => hexes;
        public Biome[] Biomes { get; } = new Biome[3];

        public static Hex[] Cells(Hex origin, int rotation) => new[]
        {
            origin,
            origin + Hex.Directions[rotation % 6],
            origin + Hex.Directions[(rotation + 1) % 6]
        };

        public void Randomize(BiomeSet set)
        {
            Biomes[0] = set.volcano;
            Biomes[1] = set.RandomTerrain();
            Biomes[2] = set.RandomTerrain();
            ApplyColors();
        }

        public void CopyBiomes(Tile other)
        {
            other.Biomes.CopyTo(Biomes, 0);
            ApplyColors();
        }

        public void SetBiomes(Biome volcano, Biome a, Biome b)
        {
            Biomes[0] = volcano;
            Biomes[1] = a;
            Biomes[2] = b;
            ApplyColors();
        }

        public void SetGhost(Material material, float ghostAlpha)
        {
            alpha = ghostAlpha;
            foreach (var hex in hexes) hex.sharedMaterial = material;
            ApplyColors();
        }

        public void SetPose(Board board, Hex origin, int rotation, int level)
        {
            transform.localPosition = board.ToLocal(origin, level);
            var offsets = Cells(new Hex(0, 0), rotation);
            for (int i = 0; i < 3; i++)
                hexes[i].transform.localPosition = offsets[i].ToPosition(board.HexSize);
        }

        void ApplyColors()
        {
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < 3; i++)
            {
                if (!Biomes[i]) continue;
                var color = Biomes[i].color;
                color.a = alpha;
                block.SetColor(ColorId, color);
                hexes[i].SetPropertyBlock(block);
            }
        }
    }
}
