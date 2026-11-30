using System.Collections.Generic;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Platuva.UI;

namespace Platuva.EditorTools
{
    // Menu: Platuva > Build UI atlases and addressables. Safe to run again, it only fixes what differs.
    //  1. UI textures become sprites with the right import settings (pixels per unit, 9-slice borders)
    //  2. They are packed into two Sprite Atlas V2 assets:
    //       UIMenu: used by the title menu scene, UIHud: loaded at runtime (GreekHud, LobbyHud).
    //       Both are kept out of the player (late binding) and shipped in a bundle
    //  3. The atlases, the HUD fonts and the scenes (MainMenu, Lobby, Game) are addressable, in local groups:
    //     the bundles go to StreamingAssets with the player, only the Bootstrap scene stays in the player
    public static class UiAtlasBuilder
    {
        const string HudFolder = "Assets/Art/UI/Hud";
        const string MenuFolder = "Assets/Art/Menu";
        const string FontFolder = "Assets/Art/Fonts/Greece";
        const string AtlasFolder = "Assets/Art/UI/Atlases";
        const string GroupName = "Default Local Group";
        const string ScenesGroupName = "Scenes";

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

        [MenuItem("Platuva/Build UI atlases and addressables")]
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
            string hud = MakeAtlas("UIHud", HudFolder, false);
            string menu = MakeAtlas("UIMenu", MenuFolder, false);
            AssetDatabase.SaveAssets();

            MakeAddressables(hud, menu);
            AssetDatabase.SaveAssets();
            Debug.Log("Platuva: UI atlases and addressables are up to date.");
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

        // The atlas packs a whole folder. includeInBuild = false makes it late bound (Addressables)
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

        static void MakeAddressables(string hudAtlasPath, string menuAtlasPath)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(true);
            var group = settings.FindGroup(GroupName) ?? settings.DefaultGroup;
            MakeLocal(settings, group);
            settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;

            // The menu atlas is asked for by its name (late binding), so its address is its name
            Entry(settings, group, menuAtlasPath, "UIMenu");
            Entry(settings, group, hudAtlasPath, UiAssets.HudAtlasAddress);
            Entry(settings, group, FontFolder + "/MarcellusSC-Regular.ttf", UiAssets.DisplayFontAddress);
            Entry(settings, group, FontFolder + "/EBGaramond-Regular.ttf", UiAssets.BodyFontAddress);
            Entry(settings, group, FontFolder + "/EBGaramond-SemiBold.ttf", UiAssets.BodyBoldFontAddress);

            // Scenes: one group, everything they use goes in the bundles with them (not in the player)
            var scenes = settings.FindGroup(ScenesGroupName)
                         ?? settings.CreateGroup(ScenesGroupName, false, false, false, null, typeof(BundledAssetGroupSchema), typeof(ContentUpdateGroupSchema));
            MakeLocal(settings, scenes);
            foreach (string scene in new[] { "MainMenu", "Lobby", "Game" })
                Entry(settings, scenes, "Assets/Scenes/" + scene + ".unity", scene);

            // Only Bootstrap stays in the player, the other scenes would be in it twice
            var kept = new List<EditorBuildSettingsScene>();
            foreach (var existing in EditorBuildSettings.scenes)
            {
                string name = System.IO.Path.GetFileNameWithoutExtension(existing.path);
                if (name == "MainMenu" || name == "Lobby" || name == "Game") continue;
                kept.Add(existing);
            }
            EditorBuildSettings.scenes = kept.ToArray();
            EditorUtility.SetDirty(settings);
        }

        // Local group: built to Library/.../aa, copied to StreamingAssets/aa with the player
        static void MakeLocal(AddressableAssetSettings settings, AddressableAssetGroup group)
        {
            var schema = group.GetSchema<BundledAssetGroupSchema>();
            schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
            schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
            schema.IncludeInBuild = true;
            schema.BundleMode = BundledAssetGroupSchema.BundlePackingMode.PackTogether;
        }

        static void Entry(AddressableAssetSettings settings, AddressableAssetGroup group, string path, string address)
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                Debug.LogError("Platuva: asset not found " + path);
                return;
            }
            var entry = settings.CreateOrMoveEntry(guid, group, false, false);
            entry.address = address;
        }
    }
}
