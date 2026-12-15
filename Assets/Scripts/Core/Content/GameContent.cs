using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using YooAsset;

namespace Platuva.Content
{
    // The game content: the scenes (MainMenu, Lobby, Game), the UI atlases and fonts, and everything they use.
    // Packed by YooAsset into encrypted bundles under StreamingAssets/content/core (Platuva > Content > Build).
    // Assets are found by their file name without extension ("MainMenu", "UIHud", "EBGaramond-Regular"...).
    //
    // In the editor the content is simulated from the project's assets (no build needed) unless
    // Platuva > Content > Use packed content in Play mode is on: then the real encrypted bundles are loaded
    public static class GameContent
    {
#if UNITY_EDITOR
        public const string PackedInEditorKey = "Platuva.Content.PackedInEditor";
#endif

        static readonly List<Action> waiting = new List<Action>();
        static readonly List<Action> waitingFailed = new List<Action>();
        static bool started;

        public static ResourcePackage Package { get; private set; }
        public static bool Ready { get; private set; }
        public static bool Failed { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            waiting.Clear();
            waitingFailed.Clear();
            started = Ready = Failed = false;
            Package = null;
        }

        // Started once by Bootstrap: opens the package and reads its manifest
        public static IEnumerator Initialize()
        {
            if (started)
            {
                while (!Ready && !Failed) yield return null;
                yield break;
            }
            started = true;

            if (!YooAssets.IsInitialized) YooAssets.Initialize();
            Package = YooAssets.TryGetPackage(ContentConfig.PackageName, out var existing)
                ? existing
                : YooAssets.CreatePackage(ContentConfig.PackageName);

            var init = Package.InitializePackageAsync(CreateOptions());
            yield return init;
            if (init.Status != EOperationStatus.Succeeded)
            {
                Fail($"cannot open the content ({init.Error}). Run Platuva > Content > Build");
                yield break;
            }

            var version = Package.RequestPackageVersionAsync();
            yield return version;
            if (version.Status != EOperationStatus.Succeeded)
            {
                Fail($"cannot read the content version ({version.Error})");
                yield break;
            }

            var manifest = Package.LoadPackageManifestAsync(new LoadPackageManifestOptions(version.PackageVersion, 60));
            yield return manifest;
            if (manifest.Status != EOperationStatus.Succeeded)
            {
                Fail($"cannot read the content manifest ({manifest.Error})");
                yield break;
            }

            Ready = true;
            waitingFailed.Clear();
            var callbacks = waiting.ToArray();
            waiting.Clear();
            foreach (var callback in callbacks) callback();
        }

        // Calls done once the content can be loaded from (now if it already can)
        public static void WhenReady(Action done, Action onFailed = null)
        {
            if (Ready) done();
            else if (Failed) onFailed?.Invoke();
            else
            {
                waiting.Add(done);
                if (onFailed != null) waitingFailed.Add(onFailed);
            }
        }

        // True when an asset of this name is in the content (it must be Ready)
        public static bool Exists(string location) => Ready && Package.GetAssetInfo(location).IsValid;

        static InitializePackageOptions CreateOptions()
        {
#if UNITY_EDITOR
            if (!UnityEditor.EditorPrefs.GetBool(PackedInEditorKey, false))
            {
                var build = EditorSimulateBuildInvoker.Build(ContentConfig.PackageName, (int)EBundleType.VirtualAssetBundle);
                return new EditorSimulateModeOptions
                {
                    EditorFileSystemParameters = FileSystemParameters.CreateDefaultEditorFileSystemParameters(build.PackageRootDirectory)
                };
            }
#endif
            var builtin = FileSystemParameters.CreateDefaultBuiltinFileSystemParameters(BuiltinRoot);
            builtin.AddParameter(EFileSystemParameter.AssetBundleDecryptor, new StreamBundleDecryptor());
            builtin.AddParameter(EFileSystemParameter.AssetBundleFallbackDecryptor, new MemoryBundleDecryptor());
            builtin.AddParameter(EFileSystemParameter.ManifestDecryptor, new ManifestDecryptor());
            return new OfflinePlayModeOptions { BuiltinFileSystemParameters = builtin };
        }

        public static string BuiltinRoot => $"{Application.streamingAssetsPath}/{ContentConfig.RootFolder}/{ContentConfig.PackageName}";

        static void Fail(string message)
        {
            Debug.LogError("Content: " + message);
            Failed = true;
            waiting.Clear();
            var failures = waitingFailed.ToArray();
            waitingFailed.Clear();
            foreach (var callback in failures) callback();
        }
    }
}
