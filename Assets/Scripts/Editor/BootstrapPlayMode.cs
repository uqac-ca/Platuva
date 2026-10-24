using Platuva.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;

namespace Platuva.Editor
{
    // Always enter play mode through the Bootstrap scene, then return to the scene that was open.
    [InitializeOnLoad]
    static class BootstrapPlayMode
    {
        const string BootstrapPath = "Assets/Scenes/Bootstrap.unity";

        static BootstrapPlayMode()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.ExitingEditMode) return;

                SessionState.SetString(Bootstrap.EditorStartSceneKey, SceneManager.GetActiveScene().name);
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(BootstrapPath);
            };
        }
    }
}
