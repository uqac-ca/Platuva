using System.Collections.Generic;
using Platuva.Game;
using Platuva.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Platuva.Core
{
    // Lives in Bootstrap and moves between MainMenu, Lobby and Game from the state of the room:
    //   in a room, waiting      -> Lobby
    //   in a room, game started -> Game (and back to Lobby when the host ends it)
    //   no room, in a game      -> MainMenu
    //   kicked, room closed...  -> MainMenu with a message box
    // Other scenes and a local game in the Game scene are left alone
    public class SceneFlow : MonoBehaviour
    {
        public const string MainMenu = "MainMenu";
        public const string Lobby = "Lobby";
        public const string Game = "Game";

        [SerializeField] LobbySession session;

        readonly Queue<string> messages = new Queue<string>();
        bool removed;

        // Dev test: local 2 player game, no room, no routing
        public static bool LocalTest { get; private set; }

        // Tutorial: a scripted solo game in the Game scene (see TutorialDirector)
        // It also sets LocalTest, so it is a local game with no room and no routing, like the dev test
        public static bool Tutorial { get; private set; }

        public static void GoMainMenu()
        {
            LocalTest = Tutorial = false;
            SceneLoader.Load(MainMenu);
        }

        public static void GoLobby()
        {
            LocalTest = Tutorial = false;
            SceneLoader.Load(Lobby);
        }

        public static void StartLocalTest()
        {
            LocalTest = true;
            Tutorial = false;
            SceneLoader.Load(Game);
        }

        public static void StartTutorial()
        {
            LocalTest = Tutorial = true;
            SceneLoader.Load(Game);
        }

        public static void Quit()
        {
            // LobbySession leaves the room on its own before the app closes
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        void Awake()
        {
            if (!session) session = GetComponent<LobbySession>();
        }

        void OnEnable()
        {
            if (!session) session = LobbySession.Instance;
            if (session) session.Removed += OnRemoved;
        }

        void OnDisable()
        {
            if (session) session.Removed -= OnRemoved;
        }

        void OnRemoved(string reason)
        {
            removed = true;
            messages.Enqueue(reason);
            // The message box shows it, not the lobby panel
            session.ClearStatus();
        }

        void Update()
        {
            if (!session || SceneLoader.IsLoading) return;

            string scene = SceneManager.GetActiveScene().name;
            if (scene != MainMenu && scene != Lobby && scene != Game) return;

            if (LocalTest && scene == Game) return;

            string target = Target(scene);
            if (target != null && target != scene) SceneLoader.Load(target);
        }

        string Target(string scene)
        {
            if (removed)
            {
                if (scene == MainMenu) removed = false;
                else return MainMenu;
            }

            switch (session.Current)
            {
                case LobbySession.Phase.Game: return Game;
                case LobbySession.Phase.Room: return Lobby;
                default:
                    if (scene != Game) return null;
                    // Local game, nothing to route
                    var loop = FindFirstObjectByType<GameLoop>();
                    return loop && loop.IsLocal ? null : MainMenu;
            }
        }

        // Message box, blocks the UI below until OK
        void OnGUI()
        {
            if (messages.Count == 0) return;

            GUI.depth = -1000;
            Hud.Begin();
            float s = Hud.Scale;

            var screen = new Rect(0, 0, Screen.width, Screen.height);
            Hud.Panel(this, screen);
            var color = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(screen, Texture2D.whiteTexture);
            GUI.color = color;

            var box = new Rect((Screen.width - 460 * s) * 0.5f, (Screen.height - 190 * s) * 0.5f, 460 * s, 190 * s);
            // Solid backing
            GUI.color = new Color(0.1f, 0.12f, 0.16f, 1f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = color;
            GUILayout.BeginArea(box, GUI.skin.box);
            GUILayout.Label("<b>Disconnected</b>", Hud.Rich);
            GUILayout.Space(8 * s);
            GUILayout.Label(messages.Peek(), Hud.Rich);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("OK", GUILayout.Height(34 * s))) messages.Dequeue();
            GUILayout.EndArea();

            // After the dialog so OK gets the click first, everything else is blocked
            GUI.Button(screen, GUIContent.none, GUIStyle.none);
        }
    }
}
