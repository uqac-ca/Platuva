using UnityEngine;

namespace Platuva.Map
{
    [CreateAssetMenu(menuName = "Platuva/Biome")]
    public class Biome : ScriptableObject
    {
        public Color color = Color.white;
        [Tooltip("Tiled in world space, same size and format for all biomes. RGB color, alpha height")]
        public Texture2D pattern;
        [Tooltip("Same size and format as the pattern, not sRGB. RG normal, B smoothness, A emission")]
        public Texture2D detail;
        [Tooltip("Cells of this biome hold water")]
        public bool isWater;

        [Header("Height override (hex core only)")]
        [Tooltip("Optional grayscale map covering the hex, needs Read/Write enabled")]
        public Texture2D heightMap;
        public float heightScale;
        public float heightOffset;
        [Tooltip("How much of the global noise is kept in the hex core")]
        public float noiseMultiplier = 1f;

        public float SampleHeight(Vector2 uv) => heightMap ? heightMap.GetPixelBilinear(uv.x, uv.y).r * heightScale : 0f;
    }
}
