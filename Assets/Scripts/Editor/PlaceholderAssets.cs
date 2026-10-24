using System;
using System.IO;
using Platuva.Map;
using UnityEditor;
using UnityEngine;

namespace Platuva.Editor
{
    // Generates pattern textures, height maps and biome assets to test blending
    static class PlaceholderAssets
    {
        const string Root = "Assets/Placeholder";
        const int PatternSize = 256;
        const int HeightSize = 128;

        [MenuItem("Platuva/Generate Placeholder Assets")]
        static void Generate()
        {
            Directory.CreateDirectory(Root + "/Textures");
            Directory.CreateDirectory(Root + "/Biomes");

            var volcano = MakeBiome("Volcano", new Color(0.75f, 0.2f, 0.15f),
                Pattern("Volcano", (x, y) => (x + y) / 16 % 2 == 0 ? new Color(0.55f, 0.12f, 0.08f) : new Color(0.15f, 0.08f, 0.06f)),
                HeightMap("VolcanoHeight", VolcanoShape), 0.7f, 0f, 0.3f);

            var jungle = MakeBiome("Jungle", new Color(0.2f, 0.5f, 0.25f),
                Pattern("Jungle", (x, y) => (x / 32 + y / 32) % 2 == 0 ? new Color(0.1f, 0.35f, 0.15f) : new Color(0.2f, 0.5f, 0.22f)),
                null, 0f, 0.03f, 1.6f);

            var clearing = MakeBiome("Clearing", new Color(0.55f, 0.8f, 0.35f),
                Pattern("Clearing", (x, y) => new Vector2(x % 32 - 16, y % 32 - 16).magnitude < 8 ? new Color(0.85f, 0.95f, 0.5f) : new Color(0.5f, 0.75f, 0.3f)),
                null, 0f, 0f, 0.5f);

            var sand = MakeBiome("Sand", new Color(0.9f, 0.8f, 0.45f),
                Pattern("Sand", (x, y) => Mathf.Repeat(y + 8f * Mathf.Sin(x * Mathf.PI * 2f / 64f), 32f) < 16f ? new Color(0.92f, 0.82f, 0.5f) : new Color(0.8f, 0.68f, 0.38f)),
                null, 0f, -0.02f, 0.3f);

            var rock = MakeBiome("Rock", new Color(0.55f, 0.55f, 0.6f),
                Pattern("Rock", BrickPattern),
                HeightMap("RockHeight", RockShape), 0.35f, 0f, 1.2f);

            var lake = MakeBiome("Lake", new Color(0.3f, 0.6f, 0.9f),
                Pattern("Lake", (x, y) => x / 16 % 2 == 0 ? new Color(0.2f, 0.45f, 0.8f) : new Color(0.35f, 0.65f, 0.95f)),
                null, 0f, -0.05f, 0f);

            var set = LoadOrCreate<BiomeSet>(Root + "/Biomes/BiomeSet.asset");
            set.volcano = volcano;
            set.terrains = new[] { jungle, clearing, sand, rock, lake };
            EditorUtility.SetDirty(set);

            string meshPath = Root + "/HexPrism.asset";
            if (!AssetDatabase.LoadAssetAtPath<Mesh>(meshPath))
                AssetDatabase.CreateAsset(HexMesh.Prism(0.97f, 0.3f), meshPath);

            AssetDatabase.SaveAssets();
        }

        static Biome MakeBiome(string name, Color color, Texture2D pattern, Texture2D heightMap, float heightScale, float heightOffset, float noiseMultiplier)
        {
            var biome = LoadOrCreate<Biome>($"{Root}/Biomes/{name}.asset");
            biome.color = color;
            biome.pattern = pattern;
            biome.heightMap = heightMap;
            biome.heightScale = heightScale;
            biome.heightOffset = heightOffset;
            biome.noiseMultiplier = noiseMultiplier;
            EditorUtility.SetDirty(biome);
            return biome;
        }

        static Color BrickPattern(int x, int y)
        {
            int offset = y / 32 % 2 * 32;
            bool mortar = y % 32 < 3 || (x + offset) % 64 < 3;
            return mortar ? new Color(0.3f, 0.3f, 0.33f) : new Color(0.6f, 0.6f, 0.63f);
        }

        static float VolcanoShape(Vector2 uv)
        {
            float r = Vector2.Distance(uv, new Vector2(0.5f, 0.5f)) / 0.5f;
            float cone = Mathf.Pow(Mathf.Clamp01(1f - r), 1.3f);
            float crater = Mathf.Clamp01(1f - r / 0.28f);
            return Mathf.Clamp01(cone - crater * crater * (3f - 2f * crater) * 0.5f);
        }

        static float RockShape(Vector2 uv)
        {
            float h = Bump(uv, 0.35f, 0.4f) + Bump(uv, 0.62f, 0.35f) + Bump(uv, 0.5f, 0.65f) * 0.8f;
            return Mathf.Clamp01(h);
        }

        static float Bump(Vector2 uv, float x, float y) => Mathf.Exp(-(uv - new Vector2(x, y)).sqrMagnitude / (2f * 0.12f * 0.12f));

        static Texture2D Pattern(string name, Func<int, int, Color> pixel)
        {
            var tex = new Texture2D(PatternSize, PatternSize, TextureFormat.RGBA32, false);
            for (int y = 0; y < PatternSize; y++)
            for (int x = 0; x < PatternSize; x++)
                tex.SetPixel(x, y, pixel(x, y));

            return Save(tex, name, importer =>
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.mipmapEnabled = true;
            });
        }

        static Texture2D HeightMap(string name, Func<Vector2, float> height)
        {
            var tex = new Texture2D(HeightSize, HeightSize, TextureFormat.RGBA32, false);
            for (int y = 0; y < HeightSize; y++)
            for (int x = 0; x < HeightSize; x++)
            {
                float h = height(new Vector2((x + 0.5f) / HeightSize, (y + 0.5f) / HeightSize));
                tex.SetPixel(x, y, new Color(h, h, h));
            }

            return Save(tex, name, importer =>
            {
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = false;
                importer.sRGBTexture = false;
                importer.isReadable = true;
            });
        }

        static Texture2D Save(Texture2D tex, string name, Action<TextureImporter> setup)
        {
            string path = $"{Root}/Textures/{name}.png";
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaSource = TextureImporterAlphaSource.None;
            setup(importer);
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset) return asset;

            asset = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }
    }
}
