using Platuva.CameraControl;
using Platuva.Core;
using UnityEngine;

namespace Platuva.Menu
{
    // Title screen over the sea: Play goes to the lobby, Quit closes the game
    public class MainMenuUI : MonoBehaviour
    {
        [SerializeField] Texture2D logo;
        [SerializeField] float logoWidth = 760f;

        void OnGUI()
        {
            Hud.Begin();
            float s = Hud.Scale;

            float y = 60 * s;
            if (logo)
            {
                float width = Mathf.Min(logoWidth * s, Screen.width - 40 * s);
                float height = width * logo.height / logo.width;
                GUI.DrawTexture(new Rect((Screen.width - width) * 0.5f, y, width, height), logo, ScaleMode.ScaleToFit);
                y += height + 40 * s;
            }
            else
            {
                y = Screen.height * 0.3f;
            }

            // Editor and development builds only
            bool dev = Application.isEditor || Debug.isDebugBuild;
            var panel = new Rect((Screen.width - 280 * s) * 0.5f, y, 280 * s, (dev ? 244 : 184) * s);
            Hud.Panel(this, panel);
            GUILayout.BeginArea(panel, GUI.skin.box);
            if (GUILayout.Button("Play", GUILayout.Height(48 * s))) SceneFlow.GoLobby();
            GUILayout.Space(10 * s);
            if (GUILayout.Button("Quit", GUILayout.Height(48 * s))) SceneFlow.Quit();
            GUILayout.Space(10 * s);
            string keys = KeyBindings.FollowLayout ? $"Layout: {KeyBindings.MoveLabel}, {KeyBindings.TurnLabel}" : "Letters: WASD, Q / E";
            if (GUILayout.Button($"Camera keys  {keys}", GUILayout.Height(40 * s))) KeyBindings.FollowLayout = !KeyBindings.FollowLayout;
            if (dev)
            {
                GUILayout.Space(10 * s);
                if (GUILayout.Button("Dev: local 2 player test", GUILayout.Height(40 * s))) SceneFlow.StartLocalTest();
            }
            GUILayout.EndArea();
        }
    }
}
