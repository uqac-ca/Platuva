using System.Collections;
using Platuva.Menu;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace Platuva.Core
{
    // Lives in the Bootstrap scene and survives scene changes.
    // Put persistent systems as children of this object.
    // The other scenes are Addressables (bundles in StreamingAssets), this is the only scene in the player.
    public class Bootstrap : MonoBehaviour
    {
        public const string EditorStartSceneKey = "Platuva.EditorStartScene";

        [SerializeField] string firstScene = "MainMenu";

        LoadingSpinner spinner;

        IEnumerator Start()
        {
            // Read before DontDestroyOnLoad: after it the scene of this object is no longer Bootstrap
            string bootstrapScene = gameObject.scene.name;
            DontDestroyOnLoad(gameObject);

            // Shown until the first scene has loaded: nothing themed (GreekHud, LobbyHud, the title menu)
            // can be on screen yet at this point, so this draws itself with no art
            spinner = gameObject.AddComponent<LoadingSpinner>();

            // The catalog of the bundles must be read before any scene can be found
            yield return Addressables.InitializeAsync();

            string scene = firstScene;
#if UNITY_EDITOR
            // When pressing play from another scene, go back to it after bootstrapping
            string editorScene = UnityEditor.SessionState.GetString(EditorStartSceneKey, "");
            if (editorScene != "" && editorScene != bootstrapScene && SceneLoader.Exists(editorScene))
                scene = editorScene;
#endif
            if (!SceneLoader.Exists(scene))
            {
                Debug.LogError($"Bootstrap: scene {scene} is not an Addressable, run Platuva > Build UI atlases and addressables");
                Destroy(spinner);
                yield break;
            }
            SceneLoader.Loaded += StopSpinner;
            SceneLoader.Load(scene);
        }

        void StopSpinner(string loadedScene)
        {
            SceneLoader.Loaded -= StopSpinner;
            // The title menu scene has a short setup delay right after it loads (sea shader, canvas) before
            // its own black veil is actually drawn: keep the spinner up until then so there is no gap
            // between the two. Other scenes have no such gap (their HUDs already start hidden on their own)
            if (loadedScene == SceneFlow.MainMenu) StartCoroutine(WaitForMenu());
            else if (spinner) Destroy(spinner);
        }

        IEnumerator WaitForMenu()
        {
            float deadline = Time.unscaledTime + 5f;
            while (!MenuIntro.Ready && Time.unscaledTime < deadline) yield return null;
            if (spinner) Destroy(spinner);
        }
    }
}
