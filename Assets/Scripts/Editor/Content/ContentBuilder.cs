using System;
using System.IO;
using System.Reflection;
using Platuva.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using YooAsset;
using YooAsset.Editor;

namespace Platuva.EditorTools
{
    // Menu: Platuva > Content
    //   Set up and build: writes YooAsset's settings and collector for the game content, then builds it
    //   Build: builds the content for the active build target into StreamingAssets/content/core
    //   Rebuild from scratch: same without the build caches
    //   Use packed content in Play mode: load the real encrypted bundles in the editor instead of simulating them
    // The content is also built on its own when the player is built from File > Build Settings (ContentBuildHook).
    // A player built from a script must call ContentBuilder.Build(target, forPlayer: true) first: YooAsset cannot
    // build bundles once Unity's player build has started.
    // The menu builds keep the type trees: the editor refuses bundles without them. Only the player build strips
    // them (ContentConfig.DisableTypeTree), so after a player build, Build again before playing packed in the editor
    public static class ContentBuilder
    {
        const string SettingsFolder = "Assets/Settings/Content";
        const string YooSettingsPath = "Assets/Resources/YooAssetSettings.asset";
        const string LastBuildKey = "Platuva.Content.LastBuild";

        // True when the content in StreamingAssets was built, this editor session, for a player of this platform
        public static bool BuiltForPlayer(BuildTarget target) => SessionState.GetString(LastBuildKey, "") == $"{target}|True";

        public static bool HasBuiltContent() =>
            File.Exists($"{Application.streamingAssetsPath}/{ContentConfig.RootFolder}/{ContentConfig.PackageName}/{ContentConfig.FilePrefix}_{ContentConfig.PackageName}.version");

        // What goes in the content. Address = file name without extension
        static readonly string[] UiAssetPaths =
        {
            "Assets/Art/UI/Atlases/UIHud.spriteatlasv2",
            "Assets/Art/UI/Atlases/UIMenu.spriteatlasv2",
            "Assets/Art/Fonts/Greece/MarcellusSC-Regular.ttf",
            "Assets/Art/Fonts/Greece/EBGaramond-Regular.ttf",
            "Assets/Art/Fonts/Greece/EBGaramond-SemiBold.ttf",
        };
        public static readonly string[] Scenes = { "MainMenu", "Lobby", "Game" };

        [MenuItem("Platuva/Content/Set up and build", false, 100)]
        static void SetupAndBuildMenu()
        {
            Setup();
            Build(EditorUserBuildSettings.activeBuildTarget);
        }

        [MenuItem("Platuva/Content/Build", false, 101)]
        static void BuildMenu() => Build(EditorUserBuildSettings.activeBuildTarget);

        // Throws away YooAsset's and the build pipeline's caches first (after changing ContentConfig's hardening flags)
        [MenuItem("Platuva/Content/Rebuild from scratch", false, 102)]
        static void RebuildMenu() => Build(EditorUserBuildSettings.activeBuildTarget, true);

        [MenuItem("Platuva/Content/Use packed content in Play mode", false, 120)]
        static void TogglePacked()
        {
            bool packed = !EditorPrefs.GetBool(GameContent.PackedInEditorKey, false);
            EditorPrefs.SetBool(GameContent.PackedInEditorKey, packed);
            Debug.Log(packed
                ? "Platuva: Play mode loads the encrypted bundles from StreamingAssets (run Platuva > Content > Build after changing content or scripts)."
                : "Platuva: Play mode simulates the content from the project's assets.");
        }

        [MenuItem("Platuva/Content/Use packed content in Play mode", true)]
        static bool TogglePackedValidate()
        {
            UnityEditor.Menu.SetChecked("Platuva/Content/Use packed content in Play mode", EditorPrefs.GetBool(GameContent.PackedInEditorKey, false));
            return !EditorApplication.isPlaying;
        }

        // Safe to run again: only rewrites what YooAsset needs to know about the content
        public static void Setup()
        {
            EnsureFolder(SettingsFolder);
            EnsureYooSettings();
            ConfigureCollector();
            AssetDatabase.SaveAssets();
        }

        // YooAsset reads these from Resources at runtime and at build time: the folder name and the file prefix
        static void EnsureYooSettings()
        {
            var type = typeof(YooAssets).Assembly.GetType("YooAsset.YooAssetSettings", true);
            var settings = AssetDatabase.LoadAssetAtPath(YooSettingsPath, type);
            if (settings == null)
            {
                EnsureFolder("Assets/Resources");
                settings = ScriptableObject.CreateInstance(type);
                AssetDatabase.CreateAsset(settings, YooSettingsPath);
            }
            var serialized = new SerializedObject(settings);
            serialized.FindProperty("YooFolderName").stringValue = ContentConfig.RootFolder;
            serialized.FindProperty("PackageFilePrefix").stringValue = ContentConfig.FilePrefix;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();

            // YooAsset keeps the first settings it read for the whole editor session: make it read these
            typeof(YooAssetConfiguration).GetField("s_settings", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, null);
        }

        static void ConfigureCollector()
        {
            // Created here so it does not land at the root of Assets (where YooAsset would put it)
            if (!BundleCollectorSettingData.HasSettingAsset())
            {
                AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<BundleCollectorSetting>(), SettingsFolder + "/BundleCollectorSetting.asset");
                AssetDatabase.SaveAssets();
            }

            var setting = BundleCollectorSettingData.Setting;
            setting.UniqueBundleName = false;
            var package = setting.Packages.Find(p => p.PackageName == ContentConfig.PackageName)
                          ?? BundleCollectorSettingData.CreatePackage(ContentConfig.PackageName);
            package.PackageDesc = "Scenes and UI art, written by Platuva > Content > Set up and build";
            package.EnableAddressable = true;
            package.SupportExtensionless = true;
            package.LocationToLower = false;
            package.IncludeAssetGUID = false;       // no asset GUIDs in the manifest
            package.AutoCollectShaders = true;
            package.IgnoreRuleName = nameof(NormalIgnoreRule);
            package.Groups.Clear();

            // The atlases and the fonts: one bundle
            var ui = BundleCollectorSettingData.CreateGroup(package, "ui");
            foreach (string path in UiAssetPaths) AddCollector(ui, path, nameof(PackGroup));

            // One bundle per scene (what they use goes to shared bundles)
            var scenes = BundleCollectorSettingData.CreateGroup(package, "scenes");
            foreach (string scene in Scenes) AddCollector(scenes, "Assets/Scenes/" + scene + ".unity", nameof(PackSeparately));

            BundleCollectorSettingData.ModifyPackage(package);
            BundleCollectorSettingData.SaveFile();
        }

        static void AddCollector(BundleCollectorGroup group, string path, string packRule)
        {
            string guid = AssetDatabase.AssetPathToGUID(path);
            if (string.IsNullOrEmpty(guid))
            {
                Debug.LogError("Platuva: content asset not found " + path);
                return;
            }
            BundleCollectorSettingData.CreateCollector(group, new BundleCollector
            {
                CollectPath = path,
                CollectorGUID = guid,
                CollectorType = ECollectorType.MainAssetCollector,
                AddressRuleName = nameof(AddressByFileName),
                PackRuleName = packRule,
                FilterRuleName = nameof(CollectAll),
            });
        }

        // forPlayer: the content is for a player build (type trees stripped), not for Play mode in the editor
        public static bool Build(BuildTarget target, bool clearCache = false, bool forPlayer = false)
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("Platuva: stop Play mode first.");
                return false;
            }
            if (BundleCollectorSettingData.Setting.Packages.Find(p => p.PackageName == ContentConfig.PackageName) == null) Setup();
            else EnsureYooSettings();

            var parameters = new ScriptableBuildParameters
            {
                BuildOutputRoot = BundleBuilderHelper.GetDefaultBuildOutputRoot(),     // <project>/Bundles, kept out of git
                BundledFileRoot = $"{Application.streamingAssetsPath}/{ContentConfig.RootFolder}",
                BuildPipeline = nameof(EBuildPipeline.ScriptableBuildPipeline),
                BuildBundleType = (int)EBundleType.AssetBundle,
                BuildTarget = target,
                PackageName = ContentConfig.PackageName,
                PackageVersion = DateTime.UtcNow.Ticks.ToString("x"),
                EnableSharePackRule = true,
                VerifyBuildingResult = true,
                UseAssetDependencyDB = true,
                ClearBuildCacheFiles = clearCache,
                FileNameStyle = EFileNameStyle.HashName,                         // no bundle names on disk
                BundledCopyOption = EBundledCopyOption.ClearAndCopyAll,
                CompressOption = ECompressOption.LZ4,                            // chunked: the stream only reads what it needs
                BundleEncryptor = new PlatuvaBundleEncryptor(),
                ManifestEncryptor = new PlatuvaManifestEncryptor(),
                ManifestDecryptor = new ManifestDecryptor(),
                BuiltinShadersBundleName = DefaultBundlePackRule.CreateShadersPackRuleResult().GetBundleName(ContentConfig.PackageName, false),
                TrackSpriteAtlasDependencies = true,
                StripUnityVersion = ContentConfig.StripUnityVersion && !(forPlayer && ContentConfig.DisableTypeTree),
                DisableWriteTypeTree = forPlayer && ContentConfig.DisableTypeTree,
                ReplaceAssetPathWithAddress = ContentConfig.ReplacePathsWithAddresses,
            };

            var result = new ScriptableBuildPipeline().Run(parameters, true);
            if (!result.Success)
            {
                Debug.LogError($"Platuva: content build failed in {result.FailedTask}: {result.ErrorInfo}");
                return false;
            }

            CleanShippedFolder();
            AssetDatabase.Refresh();
            SessionState.SetString(LastBuildKey, $"{target}|{forPlayer}");
            Debug.Log($"Platuva: content built for {target} ({(forPlayer ? "player" : "editor Play mode")}) into StreamingAssets/{ContentConfig.RootFolder}/{ContentConfig.PackageName}.");
            return true;
        }

        // Only what the game reads ships with it: YooAsset also leaves a readable copy of its file catalog there
        static void CleanShippedFolder()
        {
            string folder = $"{Application.streamingAssetsPath}/{ContentConfig.RootFolder}/{ContentConfig.PackageName}";
            foreach (string file in Directory.GetFiles(folder))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".json.meta", StringComparison.OrdinalIgnoreCase)
                    || name.EndsWith(".report", StringComparison.OrdinalIgnoreCase))
                    File.Delete(file);
            }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    // File > Build Settings > Build (and Build And Run): builds the content for the player first, then the player.
    // It cannot happen in a pre-build callback: YooAsset refuses to build while Unity is building a player
    [InitializeOnLoad]
    static class ContentBuildHook
    {
        static ContentBuildHook()
        {
            BuildPlayerWindow.RegisterBuildPlayerHandler(BuildPlayer);
        }

        static void BuildPlayer(BuildPlayerOptions options)
        {
            if (!ContentBuilder.Build(options.target, forPlayer: true))
                throw new BuildPlayerWindow.BuildMethodException("Platuva: the content could not be built, see the console");
            try
            {
                BuildPlayerWindow.DefaultBuildMethods.BuildPlayer(options);
            }
            finally
            {
                // The player content (no type trees) cannot be loaded in the editor: put the editor one back
                if (EditorPrefs.GetBool(GameContent.PackedInEditorKey, false))
                    ContentBuilder.Build(EditorUserBuildSettings.activeBuildTarget);
            }
        }
    }

    // Last check once the player build has started (it can no longer build the content itself)
    class ContentBuildCheck : IPreprocessBuildWithReport
    {
        public int callbackOrder => 0;

        public void OnPreprocessBuild(UnityEditor.Build.Reporting.BuildReport report)
        {
            if (!ContentBuilder.HasBuiltContent())
                throw new BuildFailedException("Platuva: no content in StreamingAssets. Build from File > Build Settings, or call ContentBuilder.Build(target, forPlayer: true) before BuildPipeline.BuildPlayer");
            if (!ContentBuilder.BuiltForPlayer(report.summary.platform))
                Debug.LogWarning($"Platuva: the content in StreamingAssets was not built for a {report.summary.platform} player in this session " +
                                 "(it may be stale, or keep its type trees). Build from File > Build Settings to rebuild it first.");
        }
    }
}
