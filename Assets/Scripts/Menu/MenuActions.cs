using Platuva.CameraControl;
using Platuva.Core;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Actions des plaques du menu titre. Elles appellent les mêmes fonctions que l'ancien menu (MainMenuUI) :
    // Jouer -> SceneFlow.GoLobby, Quitter -> SceneFlow.Quit, Options -> KeyBindings.FollowLayout,
    // bouton dev -> SceneFlow.StartLocalTest (visible seulement dans l'éditeur et les builds de développement).
    public class MenuActions : MonoBehaviour
    {
        [Header("Panneaux (remplis par l'outil Platuva)")]
        public GameObject panneauRegles;
        public GameObject panneauOptions;
        public GameObject panneauCredits;
        public Text texteTouches;
        public GameObject boutonDev;

        public bool PanneauOuvert { get; private set; }

        void Start()
        {
            if (boutonDev) boutonDev.SetActive(Application.isEditor || Debug.isDebugBuild);
            FermerPanneaux();
            MajTouches();
        }

        void Update()
        {
            if (PanneauOuvert && EchapPresse()) FermerPanneaux();
        }

        static bool EchapPresse()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        // Jouer : animation de sortie (plaques qui descendent, titre qui glisse à droite), puis le Lobby
        public void Jouer()
        {
            var intro = GetComponent<MenuIntro>();
            // Le Lobby se charge en arrière-plan pendant l'animation, puis s'affiche d'un coup à la fin
            SceneLoader.Preload(SceneFlow.Lobby);
            if (intro != null) intro.Leave(SceneFlow.GoLobby, 2);   // 2 = plaque Jouer, au centre
            else SceneFlow.GoLobby();
        }
        public void Quitter() { SceneFlow.Quit(); }
        public void TestLocal() { SceneFlow.StartLocalTest(); }

        public void OuvrirRegles() { Ouvrir(panneauRegles); }
        public void OuvrirOptions() { MajTouches(); Ouvrir(panneauOptions); }
        public void OuvrirCredits() { Ouvrir(panneauCredits); }

        public void FermerPanneaux()
        {
            if (panneauRegles) panneauRegles.SetActive(false);
            if (panneauOptions) panneauOptions.SetActive(false);
            if (panneauCredits) panneauCredits.SetActive(false);
            PanneauOuvert = false;
        }

        void Ouvrir(GameObject panneau)
        {
            FermerPanneaux();
            if (!panneau) return;
            panneau.SetActive(true);
            PanneauOuvert = true;
        }

        public void BasculerTouches()
        {
            KeyBindings.FollowLayout = !KeyBindings.FollowLayout;
            MajTouches();
        }

        void MajTouches()
        {
            if (!texteTouches) return;
            texteTouches.text = KeyBindings.FollowLayout
                ? $"Selon le clavier : {KeyBindings.MoveLabel}, {KeyBindings.TurnLabel}"
                : "Lettres fixes : WASD, Q / E";
        }
    }
}
