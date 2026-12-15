using System;
using System.Collections.Generic;
using Platuva.Content;
using UnityEngine;
using UnityEngine.SceneManagement;
using YooAsset;

namespace Platuva.Core
{
    // Loads the game scenes (MainMenu, Lobby, Game). They are packed content (see GameContent): the scenes and everything
    // they use live in encrypted bundles in StreamingAssets, only the Bootstrap scene is in the player.
    // A scene is found by its name.
    public static class SceneLoader
    {
        public static bool IsLoading { get; private set; }
        public static event Action<string> Loaded;

        // Scene prepared in the background (Preload), waiting for Load to be shown
        static string preparedName;
        static SceneHandle prepared;
        static bool preparedLoaded, activateAsked;

        // Bundles are never unloaded (GameContent does not unload unused bundles): the title menu canvas lives on from
        // MainMenu into the other scenes, it needs the assets of the MainMenu bundle to stay loaded
        static readonly List<SceneHandle> handles = new List<SceneHandle>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            IsLoading = false;
            preparedName = null;
            prepared = null;
            preparedLoaded = activateAsked = false;
            handles.Clear();
        }

        // True when a scene of this name can be loaded (GameContent must be ready)
        public static bool Exists(string sceneName) => GameContent.Exists(sceneName);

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
            var handle = GameContent.Package.LoadSceneAsync(sceneName, LoadSceneMode.Single);
            handles.Add(handle);
            handle.Completed += done =>
            {
                IsLoading = false;
                if (done.Status != EOperationStatus.Succeeded)
                {
                    Debug.LogError($"SceneLoader: could not load {sceneName} ({done.Error}), run Platuva > Content > Build");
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
            // allowSceneActivation false: the load stops at 90% (Unity's own rule) until Activate.
            // So Completed only fires after Activate: the "loaded" state is watched through the progress instead
            prepared = GameContent.Package.LoadSceneAsync(sceneName, LoadSceneMode.Single, LocalPhysicsMode.None, false);
            var watched = prepared;
            watched.Completed += done =>
            {
                if (done.Status == EOperationStatus.Succeeded) return;
                Debug.LogError($"SceneLoader: could not load {sceneName} ({done.Error}), run Platuva > Content > Build");
                if (prepared == watched)
                {
                    preparedName = null;
                    prepared = null;
                }
                IsLoading = false;
            };
            SceneLoaderPump.Watch(() =>
            {
                if (prepared != watched || !watched.IsValid) return true;
                if (watched.IsDone || watched.Progress < 0.9f) return watched.IsDone;
                preparedLoaded = true;
                if (activateAsked) Activate();
                return true;
            });
        }

        static void Activate()
        {
            string name = preparedName;
            var handle = prepared;
            preparedName = null;
            prepared = null;
            preparedLoaded = activateAsked = false;
            handles.Add(handle);
            handle.Completed += done =>
            {
                IsLoading = false;
                if (done.Status == EOperationStatus.Succeeded) Loaded?.Invoke(name);
            };
            handle.AllowSceneActivation();
        }
    }

    // Polls conditions once per frame (YooAsset has no "ready to activate" event for a suspended scene load)
    sealed class SceneLoaderPump : MonoBehaviour
    {
        static SceneLoaderPump instance;
        readonly List<Func<bool>> watches = new List<Func<bool>>();

        // check returns true when it is done and should stop being called
        public static void Watch(Func<bool> check)
        {
            if (!instance)
            {
                var go = new GameObject("SceneLoaderPump") { hideFlags = HideFlags.HideAndDontSave };
                DontDestroyOnLoad(go);
                instance = go.AddComponent<SceneLoaderPump>();
            }
            instance.watches.Add(check);
        }

        void Update()
        {
            for (int i = watches.Count - 1; i >= 0; i--)
                if (watches[i]()) watches.RemoveAt(i);
        }
    }
}
