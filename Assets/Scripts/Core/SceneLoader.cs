using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Platuva.Core
{
    public static class SceneLoader
    {
        public static bool IsLoading { get; private set; }
        public static event Action<string> Loaded;

        // Scène préparée en arrière-plan (Preload) qui attend Load pour s'afficher
        static AsyncOperation prepared;
        static string preparedName;

        public static void Load(string sceneName)
        {
            // Déjà préparée : on l'affiche tout de suite, sans nouveau chargement
            if (prepared != null && preparedName == sceneName)
            {
                prepared.allowSceneActivation = true;
                prepared = null;
                return;
            }
            if (IsLoading) return;

            IsLoading = true;
            SceneManager.LoadSceneAsync(sceneName).completed += _ =>
            {
                IsLoading = false;
                Loaded?.Invoke(sceneName);
            };
        }

        // Charge la scène en arrière-plan sans l'afficher (par exemple pendant une animation),
        // le prochain Load(sceneName) l'affiche sans attendre
        public static void Preload(string sceneName)
        {
            if (IsLoading) return;

            IsLoading = true;
            preparedName = sceneName;
            prepared = SceneManager.LoadSceneAsync(sceneName);
            prepared.allowSceneActivation = false;
            prepared.completed += _ =>
            {
                IsLoading = false;
                preparedName = null;
                Loaded?.Invoke(sceneName);
            };
        }
    }
}
