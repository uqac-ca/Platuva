using UnityEngine;

namespace Platuva.Map
{
    [CreateAssetMenu(menuName = "Platuva/Biome")]
    public class Biome : ScriptableObject
    {
        public Color color = Color.white;
        [Tooltip("Tiled in world space, all patterns must share size and format")]
        public Texture2D pattern;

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
