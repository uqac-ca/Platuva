using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace Platuva.Core
{
    // Loads the game scenes (MainMenu, Lobby, Game). They are Addressables: the scenes and everything they use
    // live in bundles in StreamingAssets, only the Bootstrap scene is in the player. The address of a scene is its name.
    public static class SceneLoader
    {
        public static bool IsLoading { get; private set; }
        public static event Action<string> Loaded;

        // Scene prepared in the background (Preload), waiting for Load to be shown
        static string preparedName;
        static AsyncOperationHandle<SceneInstance> prepared;
        static bool preparedLoaded, activateAsked;

        // The handles are never released on purpose: the title menu canvas lives on from MainMenu into the other scenes,
        // it needs the assets of the MainMenu bundle to stay loaded
        static readonly List<AsyncOperationHandle<SceneInstance>> handles = new List<AsyncOperationHandle<SceneInstance>>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            IsLoading = false;
            preparedName = null;
            preparedLoaded = activateAsked = false;
            handles.Clear();
        }

        // True when a scene of this name can be loaded (Addressables must be initialized)
        public static bool Exists(string sceneName)
        {
            foreach (var locator in Addressables.ResourceLocators)
                if (locator.Locate(sceneName, typeof(SceneInstance), out _)) return true;
            return false;
        }

        public static void Load(string sceneName)
        {
            // Already prepared: show it as soon as it is ready, no new load
            if (preparedName == sceneName)
            {
                activateAsked = true;
                if (preparedLoaded) Activate();
                return;
            }
            if (IsLoading) return;

            IsLoading = true;
            var handle = Addressables.LoadSceneAsync(sceneName, LoadSceneMode.Single, true);
            handles.Add(handle);
            handle.Completed += done =>
            {
                IsLoading = false;
                if (done.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogError($"SceneLoader: could not load {sceneName}, build the Addressables content");
                    return;
                }
                Loaded?.Invoke(sceneName);
            };
        }

        // Loads the scene in the background without showing it (for example during an animation),
        // the next Load(sceneName) shows it without waiting
        public static void Preload(string sceneName)
        {
            if (IsLoading) return;

            IsLoading = true;
            preparedName = sceneName;
            preparedLoaded = activateAsked = false;
            prepared = Addressables.LoadSceneAsync(sceneName, LoadSceneMode.Single, false);
            prepared.Completed += done =>
            {
                if (done.Status != AsyncOperationStatus.Succeeded)
                {
                    Debug.LogError($"SceneLoader: could not load {sceneName}, build the Addressables content");
                    preparedName = null;
                    IsLoading = false;
                    return;
                }
                preparedLoaded = true;
                if (activateAsked) Activate();
            };
        }

        static void Activate()
        {
            string name = preparedName;
            var handle = prepared;
            preparedName = null;
            preparedLoaded = activateAsked = false;
            handles.Add(handle);
            handle.Result.ActivateAsync().completed += _ =>
            {
                IsLoading = false;
                Loaded?.Invoke(name);
            };
        }
    }
}
