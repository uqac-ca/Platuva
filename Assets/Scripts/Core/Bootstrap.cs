using UnityEngine;

namespace Platuva.Core
{
    // Lives in the Bootstrap scene and survives scene changes.
    // Put persistent systems as children of this object.
    public class Bootstrap : MonoBehaviour
    {
        public const string EditorStartSceneKey = "Platuva.EditorStartScene";

        [SerializeField] string firstScene = "MapTest";

        void Start()
        {
            string scene = firstScene;
#if UNITY_EDITOR
            // When pressing play from another scene, go back to it after bootstrapping
            string editorScene = UnityEditor.SessionState.GetString(EditorStartSceneKey, "");
            if (editorScene != "" && editorScene != gameObject.scene.name && Application.CanStreamedLevelBeLoaded(editorScene))
                scene = editorScene;
#endif
            DontDestroyOnLoad(gameObject);
            SceneLoader.Load(scene);
        }
    }
}
