using System;
using UnityEngine.SceneManagement;

namespace Platuva.Core
{
    public static class SceneLoader
    {
        public static bool IsLoading { get; private set; }
        public static event Action<string> Loaded;

        public static void Load(string sceneName)
        {
            if (IsLoading) return;

            IsLoading = true;
            SceneManager.LoadSceneAsync(sceneName).completed += _ =>
            {
                IsLoading = false;
                Loaded?.Invoke(sceneName);
            };
        }
    }
}
