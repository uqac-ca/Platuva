using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;

namespace Platuva.EditorTools
{
    // Menu: Platuva > Build UI atlases and content. Safe to run again, it only fixes what differs.
    //  1. UI textures become sprites with the right import settings (pixels per unit, 9-slice borders)
    //  2. They are packed into two Sprite Atlas V2 assets:
    //       UIMenu: used by the title menu scene, UIHud: loaded at runtime (GreekHud, LobbyHud).
    //       Both are kept out of the player (late binding) and shipped in a bundle
    //  3. The atlases, the HUD fonts and the scenes (MainMenu, Lobby, Game) are set up as packed content (ContentBuilder):
    //     encrypted bundles in StreamingAssets, only the Bootstrap scene stays in the player
    public static class UiAtlasBuilder
    {
        const string HudFolder = "Assets/Art/UI/Hud";
        const string MenuFolder = "Assets/Art/Menu";
        const string FontFolder = "Assets/Art/Fonts/Greece";
        const string AtlasFolder = "Assets/Art/UI/Atlases";

        // 9-slice borders in texture pixels (left, bottom, right, top) = the border drawn by the HUD + the baked shadow margin
        static readonly Dictionary<string, Vector4> HudBorders = new Dictionary<string, Vector4>
        {
            { "plaque", new Vector4(60 + 18, 24 + 18, 60 + 18, 24 + 18) },
            { "plaque_no_handles", new Vector4(24 + 18, 24 + 18, 24 + 18, 24 + 18) },
            { "stele", new Vector4(50 + 20, 90 + 20, 50 + 20, 390 + 20) },   // 60 px above the owl for her raised wing
            { "button", new Vector4(52 + 16, 46 + 16, 52 + 16, 46 + 16) },
            { "button_hover", new Vector4(52 + 16, 46 + 16, 52 + 16, 46 + 16) },
            { "button_pressed", new Vector4(52 + 16, 46 + 16, 52 + 16, 46 + 16) },
        };

        [MenuItem("Platuva/Build UI atlases and content")]
        public static void Run()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Platuva: stop Play mode first.");
                return;
            }

            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            PrepareTextures(HudFolder, 200f, true);
            PrepareTextures(MenuFolder, 100f, false);
            AssetDatabase.Refresh();

            if (!AssetDatabase.IsValidFolder(AtlasFolder)) AssetDatabase.CreateFolder("Assets/Art/UI", "Atlases");
            MakeAtlas("UIHud", HudFolder, false);
            MakeAtlas("UIMenu", MenuFolder, false);
            AssetDatabase.SaveAssets();

            ContentBuilder.Setup();
            KeepOnlyBootstrapInPlayer();
            AssetDatabase.SaveAssets();
            Debug.Log("Platuva: UI atlases and content setup are up to date (Platuva > Content > Build to pack them).");
        }

        static void PrepareTextures(string folder, float pixelsPerUnit, bool borders)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                string name = System.IO.Path.GetFileNameWithoutExtension(path);
                var border = borders && HudBorders.TryGetValue(name, out var b) ? b : Vector4.zero;
                bool same = importer.textureType == TextureImporterType.Sprite
                            && importer.spriteImportMode == SpriteImportMode.Single
                            && Mathf.Approximately(importer.spritePixelsPerUnit, pixelsPerUnit)
                            && importer.spriteBorder == border
                            && importer.mipmapEnabled && importer.filterMode == FilterMode.Trilinear
                            && importer.alphaIsTransparency
                            && importer.textureCompression == TextureImporterCompression.Uncompressed
                            && importer.maxTextureSize >= 4096;
                if (same) continue;

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = pixelsPerUnit;
                importer.spriteBorder = border;
                importer.mipmapEnabled = true;
                importer.filterMode = FilterMode.Trilinear;
                importer.anisoLevel = 4;
                importer.alphaIsTransparency = true;
                importer.maxTextureSize = 4096;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                // Full rect meshes: tiled images (frieze, stoa) cannot use tight packing
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                settings.spriteMeshType = SpriteMeshType.FullRect;
                importer.SetTextureSettings(settings);
                importer.SaveAndReimport();
            }
        }

        // The atlas packs a whole folder. includeInBuild = false makes it late bound (loaded from the content, see UiAssets)
        static string MakeAtlas(string name, string folder, bool includeInBuild)
        {
            string path = AtlasFolder + "/" + name + ".spriteatlasv2";
            var asset = AssetDatabase.LoadAssetAtPath<SpriteAtlasAsset>(path);
            if (asset == null)
            {
                asset = new SpriteAtlasAsset();
                asset.Add(new Object[] { AssetDatabase.LoadAssetAtPath<DefaultAsset>(folder) });
            }
            SpriteAtlasAsset.Save(asset, path);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            var importer = (SpriteAtlasImporter)AssetImporter.GetAtPath(path);
            importer.includeInBuild = includeInBuild;
            importer.packingSettings = new SpriteAtlasPackingSettings
            {
                blockOffset = 1,
                padding = 8,
                enableRotation = false,       // rotated sprites break tiled images
                enableTightPacking = false,
                enableAlphaDilation = true
            };
            importer.textureSettings = new SpriteAtlasTextureSettings
            {
                readable = false,
                generateMipMaps = true,
                sRGB = true,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4
            };
            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "DefaultTexturePlatform",
                maxTextureSize = 4096,
                textureCompression = TextureImporterCompression.CompressedHQ,
                overridden = true
            });
            importer.SaveAndReimport();
            return path;
        }

        // Only Bootstrap stays in the player, the other scenes are in the content and would be in it twice
        static void KeepOnlyBootstrapInPlayer()
        {
            var kept = new List<EditorBuildSettingsScene>();
            foreach (var existing in EditorBuildSettings.scenes)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(existing.path);
                if (System.Array.IndexOf(ContentBuilder.Scenes, name) >= 0) continue;
                kept.Add(existing);
            }
            EditorBuildSettings.scenes = kept.ToArray();
        }
    }
}
