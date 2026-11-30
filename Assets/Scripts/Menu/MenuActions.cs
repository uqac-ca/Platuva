using Platuva.CameraControl;
using Platuva.Core;
using Platuva.UI;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Actions of the title menu plaques. They call the same functions as the old menu (MainMenuUI):
    // Play -> SceneFlow.GoLobby, Quit -> SceneFlow.Quit, Options -> KeyBindings.FollowLayout,
    // dev button -> SceneFlow.StartLocalTest (only shown in the editor and in development builds).
    public class MenuActions : MonoBehaviour
    {
        [Header("Panels (filled by the Platuva menu tool)")]
        [FormerlySerializedAs("panneauRegles")] public GameObject rulesPanel;
        [FormerlySerializedAs("panneauOptions")] public GameObject optionsPanel;
        [FormerlySerializedAs("panneauCredits")] public GameObject creditsPanel;
        [FormerlySerializedAs("texteTouches")] public Text keysText;
        [FormerlySerializedAs("boutonDev")] public GameObject devButton;

        public bool PanelOpen { get; private set; }

        void Start()
        {
            if (devButton) devButton.SetActive(Application.isEditor || Debug.isDebugBuild);
            ClosePanels();
            RefreshKeys();
        }

        void Update()
        {
            if (PanelOpen && EscapePressed()) ClosePanels();
        }

        static bool EscapePressed()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        // Play: exit animation (plaques fall, title slides right), then the Lobby
        public void Play()
        {
            var intro = GetComponent<MenuIntro>();
            // The Lobby loads in the background during the animation, then shows up at once at the end
            SceneLoader.Preload(SceneFlow.Lobby);
            if (intro != null) intro.Leave(SceneFlow.GoLobby, 2);   // 2 = the Play plaque, in the middle
            else SceneFlow.GoLobby();
        }
        public void Quit() { SceneFlow.Quit(); }
        public void LocalTest() { SceneFlow.StartLocalTest(); }

        // TUTORIEL button of the rules panel: same exit animation as Play, then a solo tutorial game in the Game scene
        public void Tutorial()
        {
            ClosePanels();
            var intro = GetComponent<MenuIntro>();
            SceneLoader.Preload(SceneFlow.Game);
            if (intro != null) intro.Leave(SceneFlow.StartTutorial, 0);   // 0 = the Rules plaque
            else SceneFlow.StartTutorial();
        }

        public void OpenRules() { Open(rulesPanel); }
        // The options window of the game (audio, graphics, accessibility, controls), the same as in the pause menu
        public void OpenOptions()
        {
            ClosePanels();
            OptionsWindow.Open();
        }
        public void OpenCredits() { Open(creditsPanel); }

        public void ClosePanels()
        {
            if (rulesPanel) rulesPanel.SetActive(false);
            if (optionsPanel) optionsPanel.SetActive(false);
            if (creditsPanel) creditsPanel.SetActive(false);
            PanelOpen = false;
        }

        void Open(GameObject panel)
        {
            ClosePanels();
            if (!panel) return;
            panel.SetActive(true);
            PanelOpen = true;
        }

        public void ToggleKeys()
        {
            KeyBindings.FollowLayout = !KeyBindings.FollowLayout;
            RefreshKeys();
        }

        // Shown to the player, so the texts stay in French
        void RefreshKeys()
        {
            if (!keysText) return;
            keysText.text = KeyBindings.FollowLayout
                ? $"Selon le clavier : {KeyBindings.MoveLabel}, {KeyBindings.TurnLabel}"
                : "Lettres fixes : WASD, Q / E";
        }
    }
}
