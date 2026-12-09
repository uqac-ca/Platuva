using Platuva.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Fenêtre « Quitter le jeu ? » avant de fermer le jeu.
    // À mettre sur l'objet MenuPlatuva, puis brancher le bouton Quitter sur ConfirmationQuitter > Ouvrir.
    // La fenêtre se construit toute seule à partir des 5 images : rien d'autre à créer dans la scène.
    // Échap ou Annuler ferment la fenêtre, Quitter ferme le jeu.
    public class ConfirmationQuitter : MonoBehaviour
    {
        [Header("Images (Art/Menu)")]
        public Sprite panneau;          // confirm_panel
        public Sprite annuler;          // confirm_cancel
        public Sprite annulerSurvol;    // confirm_cancel_hover
        public Sprite quitter;          // confirm_quit
        public Sprite quitterSurvol;    // confirm_quit_hover

        [Header("Réglages")]
        [Tooltip("Taille de la fenêtre à l'écran (1 = taille normale)")]
        public float taille = 1f;
        [Range(0f, 1f)] public float voile = 0.7f;
        public float dureeFondu = 0.18f;
        [Tooltip("Volume de la musique pendant que la fenêtre est ouverte (1 = inchangé)")]
        [Range(0f, 1f)] public float musiqueBaissee = 0.35f;

        // Les images sont exportées en x2 : 1 pixel d'image = 0,75 unité d'écran (référence 1920x1080)
        const float Echelle = 0.75f;

        Canvas canvas;
        CanvasGroup groupe;
        RectTransform fenetre;
        bool ouvert;
        float a;

        public bool EstOuvert => ouvert;

        void Awake()
        {
            Construire();
            SceneManager.activeSceneChanged += SceneChangee;
        }

        void OnDestroy() { SceneManager.activeSceneChanged -= SceneChangee; }

        void SceneChangee(Scene avant, Scene apres) { FermerTout(); }

        public void Ouvrir()
        {
            if (!canvas) Construire();
            ouvert = true;
            canvas.gameObject.SetActive(true);
            groupe.interactable = groupe.blocksRaycasts = true;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
        }

        public void Fermer()
        {
            ouvert = false;
            if (!groupe) return;
            groupe.interactable = groupe.blocksRaycasts = false;
        }

        void FermerTout()
        {
            Fermer();
            a = 0f;
            if (groupe) groupe.alpha = 0f;
            if (canvas) canvas.gameObject.SetActive(false);
            VolumesAudio.Attenuation = 1f;
        }

        void Confirmer() { SceneFlow.Quit(); }

        void Update()
        {
            if (!canvas || !canvas.gameObject.activeSelf) return;
            if (ouvert && EchapPresse()) Fermer();

            float cible = ouvert ? 1f : 0f;
            a = Mathf.MoveTowards(a, cible, Time.unscaledDeltaTime / Mathf.Max(0.01f, dureeFondu));
            float e = a * a * (3f - 2f * a);
            groupe.alpha = e;
            fenetre.localScale = Vector3.one * taille * Mathf.Lerp(0.94f, 1f, e);
            // La musique baisse pendant la question, et revient en douceur si on annule
            VolumesAudio.Attenuation = Mathf.Lerp(1f, musiqueBaissee, e);
            if (!ouvert && a <= 0f) canvas.gameObject.SetActive(false);
        }

        static bool EchapPresse()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
#else
            return Input.GetKeyDown(KeyCode.Escape);
#endif
        }

        // ---------- Construction de la fenêtre ----------

        void Construire()
        {
            var go = new GameObject("ConfirmationQuitter", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            // Prend tout l'écran : sous MenuPlatuva (qui est déjà un Canvas), il faut l'étirer à la main
            var rgo = (RectTransform)go.transform;
            rgo.anchorMin = Vector2.zero; rgo.anchorMax = Vector2.one;
            rgo.offsetMin = rgo.offsetMax = Vector2.zero;
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.overrideSorting = true;
            canvas.sortingOrder = 900;   // au-dessus de tout le menu
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            groupe = go.AddComponent<CanvasGroup>();
            groupe.alpha = 0f;

            // Voile sombre : bloque aussi les clics sur le menu derrière
            var fond = Img("Voile", go.transform, null);
            fond.color = new Color(0.04f, 0.055f, 0.08f, voile);
            fond.raycastTarget = true;
            var rf = fond.rectTransform;
            rf.anchorMin = Vector2.zero; rf.anchorMax = Vector2.one;
            rf.offsetMin = rf.offsetMax = Vector2.zero;

            var pan = Img("Fenetre", go.transform, panneau);
            pan.raycastTarget = true;
            fenetre = pan.rectTransform;
            Taille(fenetre, panneau, new Vector2(960, 600));

            // Positions mesurées sur la maquette (centre de la fenêtre = 0,0)
            Bouton("Annuler", annuler, annulerSurvol, new Vector2(-124.5f, -73.5f), Fermer);
            Bouton("Quitter", quitter, quitterSurvol, new Vector2(124.5f, -73.5f), Confirmer);

            go.SetActive(false);
        }

        void Bouton(string nom, Sprite normal, Sprite survol, Vector2 pos, UnityEngine.Events.UnityAction action)
        {
            // Zone cliquable = la plaque seule (l'image a une marge transparente autour)
            var zone = Img(nom, fenetre, null);
            zone.color = new Color(1, 1, 1, 0);
            zone.raycastTarget = true;
            zone.rectTransform.anchoredPosition = pos;
            zone.rectTransform.sizeDelta = new Vector2(150, 62) * 2f * Echelle;

            var visuel = Img("Image", zone.transform, normal);
            Taille(visuel.rectTransform, normal, new Vector2(420, 244));

            var b = zone.gameObject.AddComponent<Button>();
            b.targetGraphic = visuel;
            b.transition = Selectable.Transition.SpriteSwap;
            var st = new SpriteState { highlightedSprite = survol, pressedSprite = survol, selectedSprite = normal };
            b.spriteState = st;
            var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
            b.onClick.AddListener(action);
        }

        static Image Img(string nom, Transform parent, Sprite s)
        {
            var go = new GameObject(nom, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var im = go.GetComponent<Image>();
            im.sprite = s;
            im.raycastTarget = false;
            return im;
        }

        static void Taille(RectTransform r, Sprite s, Vector2 parDefaut)
        {
            Vector2 px = s ? s.rect.size : parDefaut;
            r.sizeDelta = px * Echelle;
        }
    }
}
