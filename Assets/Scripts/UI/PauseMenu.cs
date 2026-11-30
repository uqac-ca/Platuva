using System.Collections;
using Platuva.Core;
using Platuva.Game;
using Platuva.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Pause menu of the game scene: Escape or the Menu button of the HUD opens and closes it.
    // Only this player sees it: the game is online, so nothing stops (no timeScale), the turn timer keeps running.
    // While it is open (or any window over it: rules, options, confirmation) the camera and the board ignore the player
    public class PauseMenu : MonoBehaviour
    {
        static bool hooked;
        RectTransform hud;
        GameObject menu;
        bool leaving;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += (scene, mode) => Spawn();
            }
            Spawn();
        }

        static void Spawn()
        {
            if (FindFirstObjectByType<PauseMenu>() || !FindFirstObjectByType<GameLoop>()) return;
            new GameObject("PauseMenu").AddComponent<PauseMenu>();
        }

        public bool IsOpen => menu;

        void Awake()
        {
            WindowLayer.EscapeHandledElsewhere = true;
            UiAssets.WhenReady(BuildButton, BuildButton);
        }

        void OnDestroy()
        {
            WindowLayer.EscapeHandledElsewhere = false;
            Hud.InputBlocked = false;
        }

        void Update()
        {
            if (!leaving && Input.GetKeyDown(KeyCode.Escape))
            {
                // A window over the menu closes first, then the menu
                if (!WindowLayer.CloseTop()) Open();
            }
            Hud.InputBlocked = leaving || WindowLayer.Count > 0;
        }

        // Small "Menu" plaque at the top left, under the heights key
        void BuildButton()
        {
            if (hud) return;
            hud = UiKit.Canvas("PauseButton", 20);
            hud.SetParent(transform, false);
            var holder = UiKit.Node("Menu", hud);
            holder.anchorMin = holder.anchorMax = holder.pivot = new Vector2(0f, 1f);
            holder.anchoredPosition = new Vector2(14f, -66f);
            holder.sizeDelta = new Vector2(250f, UiKit.ButtonHeight);
            var layout = holder.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = true;
            UiKit.Button(holder, "Menu  <size=16>(Échap)</size>", -1f, Toggle, out _, 22);
        }

        public void Toggle()
        {
            if (menu) Resume();
            else Open();
        }

        public void Open()
        {
            if (menu || leaving) return;
            UiAssets.WhenReady(BuildMenu, BuildMenu);
        }

        // Back to the game: the camera and the mouse work again at once
        public void Resume()
        {
            if (menu) WindowLayer.Close(menu);
            menu = null;
            Hud.InputBlocked = leaving || WindowLayer.Count > 0;
        }

        void BuildMenu()
        {
            if (menu) return;
            // Light veil: the board stays visible, the game goes on behind
            var root = WindowLayer.Open("Pause", 0.35f);
            menu = root.gameObject;
            var content = UiKit.Window(root, "Pause", 560f, 560f, out _);
            var note = UiKit.Label("Note", content, UiKit.Body, 18, UiKit.Faded, TextAnchor.MiddleCenter,
                "La partie continue pendant que ce menu est ouvert.");
            UiKit.Size(note, -1f, 40f);
            Spacer(content, 6f);
            UiKit.Button(content, "Reprendre", -1f, Resume, out var resume, 24);
            resume.color = UiKit.Gold;
            UiKit.Button(content, "Rappel des règles", -1f, RulesSheet.Open, out _, 24);
            UiKit.Button(content, "Options", -1f, OptionsWindow.Open, out _, 24);
            Spacer(content, 10f);
            UiKit.Button(content, "Menu principal", -1f, () => WindowLayer.Confirm(
                "Quitter la partie et revenir au menu principal ?", "Menu principal", () => Leave(false)), out _, 24);
            UiKit.Button(content, "Quitter le jeu", -1f, () => WindowLayer.Confirm(
                "Quitter la partie et fermer le jeu ?", "Quitter", () => Leave(true)), out var quit, 24);
            quit.color = UiKit.Ember;
            UiKit.Fill(content);
            foreach (var button in content.GetComponentsInChildren<LayoutElement>())
                if (button.name == "Button") button.preferredHeight = 54f;
        }

        static void Spacer(Transform parent, float height)
        {
            UiKit.Size(UiKit.Node("Space", parent), -1f, height);
        }

        void Leave(bool quit)
        {
            if (leaving) return;
            leaving = true;
            Resume();
            StartCoroutine(LeaveRoutine(quit));
        }

        // Tells the room first (the other players see this one leave), then changes scene or closes the app
        IEnumerator LeaveRoutine(bool quit)
        {
            var lobby = LobbySession.Instance;
            if (lobby) lobby.Leave();
            FeedbackMessages.Show(quit ? "Fermeture du jeu…" : "Retour au menu principal…", new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            // Realtime: the request has a moment to leave even if something froze the game time
            yield return new WaitForSecondsRealtime(lobby ? 0.6f : 0.1f);
            if (quit) SceneFlow.Quit();
            else SceneFlow.GoMainMenu();
        }
    }
}
