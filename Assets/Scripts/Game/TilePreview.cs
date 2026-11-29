using Platuva.Map;
using UnityEngine;

namespace Platuva.Game
{
    // Flat top down picture of a tile for the HUD: three hexes in their biome colors, laid out like on the board
    // (screen up is board +z) and turned with the current rotation, redrawn only when something changes
    public class TilePreview
    {
        const int Size = 256;
        // Board units shown across the picture, the three hexes fit with a margin
        const float Span = 4.4f;
        const float Apothem = 0.8660254f;
        const float Gap = 0.06f;
        const float Border = 0.09f;
        const float CraterRadius = 0.28f;

        static readonly Color Outline = new Color(0.1f, 0.08f, 0.07f, 1f);

        readonly Color32[] pixels = new Color32[Size * Size];
        Texture2D texture;
        Color shownVolcano, shownA, shownB;
        int shownRotation = -1;
        int shownCellCount = -1;

        public Texture2D Get(Color volcano, Color terrainA, Color terrainB, int rotation, int cellCount = 3)
        {
            if (texture && cellCount == shownCellCount && rotation == shownRotation 
                && volcano == shownVolcano && terrainA == shownA && terrainB == shownB)
                return texture;

            if (!texture)
            {
                texture = new Texture2D(Size, Size, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave,
                };
            }

            Draw(cellCount == 2 ? new [] { volcano, terrainA } : new[] { volcano, terrainA, terrainB }, rotation);
            texture.SetPixels32(pixels);
            texture.Apply();
            shownVolcano = volcano;
            shownA = terrainA;
            shownB = terrainB;
            shownRotation = rotation;
            shownCellCount = cellCount;
            return texture;
        }

        void Draw(Color[] colors, int rotation)
        {
            int count = colors.Length;
            var cells = Tile.Cells(new Hex(0, 0), rotation, count);
            var centers = new Vector2[count];
            var middle = Vector2.zero;
            for (int i = 0; i < count; i++)
            {
                var p = cells[i].ToPosition(1f);
                centers[i] = new Vector2(p.x, p.z);
                middle += centers[i] / count;
            }

            float pixel = Span / Size;
            float inner = Apothem - Gap;
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                var world = middle + new Vector2((x + 0.5f) / Size - 0.5f, (y + 0.5f) / Size - 0.5f) * Span;
                var color = new Color(0f, 0f, 0f, 0f);
                for (int i = 0; i < count; i++)
                {
                    var d = world - centers[i];
                    float edge = EdgeDistance(d);
                    if (edge > inner + pixel) continue;

                    // Fill, dark border on the rim, crater dot on the volcano
                    var fill = colors[i];
                    if (i == 0 && count == 3 && d.magnitude < CraterRadius) fill = Color.Lerp(fill, Outline, 0.55f);
                    float rim = Mathf.Clamp01((edge - (inner - Border)) / pixel);
                    color = Color.Lerp(fill, Outline, rim);
                    // Smooth outer edge
                    color.a = Mathf.Clamp01((inner + pixel - edge) / pixel);
                    break;
                }
                pixels[y * Size + x] = color;
            }
        }

        // Distance to the center along the three side normals of a pointy top hex (0 at the center, apothem on the sides)
        static float EdgeDistance(Vector2 d)
        {
            float a = Mathf.Abs(d.x);
            float b = Mathf.Abs(0.5f * d.x + Apothem * d.y);
            float c = Mathf.Abs(0.5f * d.x - Apothem * d.y);
            return Mathf.Max(a, Mathf.Max(b, c));
        }
        
        public void Dispose()
        {
            if(texture) UnityEngine.Object.Destroy(texture);
            texture = null;
            shownRotation = -1;
            shownCellCount = -1;
        }
    }
    
    
}
