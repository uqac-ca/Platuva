using UnityEngine;
using UnityEngine.Rendering;

namespace Platuva.Map
{
    // A Taluva style tile: one volcano and two terrain hexes, all touching each other
    // Each hex has an outline on its top so hex borders and level steps are easy to read,
    // and higher tiles are drawn a bit lighter
    public class Tile : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly Color DefaultOutline = new Color(0.1f, 0.08f, 0.07f);
        const float OutlineWidth = 0.07f;
        const float LightPerLevel = 0.15f;
        const float MaxLight = 0.45f;

        static Mesh outlineMesh;

        [SerializeField] MeshRenderer[] hexes = new MeshRenderer[3];

        MeshRenderer[] outlines;
        Color outlineColor = DefaultOutline;
        float alpha = 1f;

        public MeshRenderer[] Hexes => hexes;
        public Biome[] Biomes { get; } = new Biome[3];
        // Level the tile stands on, 0 on the ground
        public int Level { get; private set; }

        public static Hex[] Cells(Hex origin, int rotation) => new[]
        {
            origin,
            origin + Hex.Directions[rotation % 6],
            origin + Hex.Directions[(rotation + 1) % 6]
        };

        void Awake() => CreateOutlines();

        void CreateOutlines()
        {
            if (outlines != null) return;
            outlines = new MeshRenderer[hexes.Length];
            for (int i = 0; i < hexes.Length; i++)
            {
                var hex = hexes[i];
                var filter = hex ? hex.GetComponent<MeshFilter>() : null;
                if (!filter || !filter.sharedMesh) continue;

                var bounds = filter.sharedMesh.bounds;
                // Corner radius of a pointy top hex is its half depth
                if (!outlineMesh) outlineMesh = HexMesh.Ring(bounds.max.z, OutlineWidth);

                var go = new GameObject("Outline");
                go.transform.SetParent(hex.transform, false);
                go.transform.localPosition = Vector3.up * (bounds.max.y + 0.004f);
                go.AddComponent<MeshFilter>().sharedMesh = outlineMesh;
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

        // Dark by default, the placement ghost uses it to show green or red
        public void SetOutline(Color color)
        {
            outlineColor = color;
            ApplyColors();
        }

        public void SetPose(Board board, Hex origin, int rotation, int level)
        {
            transform.localPosition = board.ToLocal(origin, level);
            var offsets = Cells(new Hex(0, 0), rotation);
            for (int i = 0; i < 3; i++)
                hexes[i].transform.localPosition = offsets[i].ToPosition(board.HexSize);

            if (Level == level) return;
            Level = level;
            ApplyColors();
        }

        void ApplyColors()
        {
            var block = new MaterialPropertyBlock();
            float light = Mathf.Min(MaxLight, Level * LightPerLevel);
            for (int i = 0; i < 3; i++)
            {
                if (!Biomes[i] || !hexes[i]) continue;
                var color = Color.Lerp(Biomes[i].color, Color.white, light);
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
