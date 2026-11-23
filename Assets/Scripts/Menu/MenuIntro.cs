using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Écran titre : intro (environ 10 s, passable avec un clic ou une touche), sortie vers le Lobby et retour.
    // 0-2 s noir · 2-3.5 s la mer apparaît · 2.5-8 s lever du soleil · 8.2 s titre · 9 s plaques.
    // Jouer : les plaques descendent et s'effacent, le titre glisse vers la droite, puis le Lobby se charge.
    // Le menu reste chargé d'une scène à l'autre (DontDestroyOnLoad) et s'adapte à la scène active :
    //   MainMenu -> titre au centre + plaques · Lobby -> titre à droite, plaques cachées, ancien logo masqué
    //   Game     -> tout s'efface pour laisser voir le plateau.
    public class MenuIntro : MonoBehaviour
    {
        [Header("Références (remplies par l'outil Platuva)")]
        public Image sea;
        public RectTransform scene;
        public CanvasGroup veil;
        public CanvasGroup title;
        public CanvasGroup buttons;
        [Tooltip("Les 5 plaques, de gauche à droite (pour la sortie en cascade)")]
        public RectTransform[] plaques;
        public MenuActions actions;

        [Header("Réglages")]
        [Tooltip("Durée totale de l'intro en secondes")]
        public float introDuration = 10.5f;
        [Tooltip("Si coché, l'intro complète ne se joue qu'au premier passage ; en revenant au menu, tout est déjà en place")]
        public bool introSeulementUneFois = true;
        [Tooltip("Coché dans la scène Lobby : pas d'intro, pas de plaques, titre décalé à droite")]
        public bool modeLobby;
        [Tooltip("Décalage du titre vers la droite quand on part vers le Lobby (unités du canvas 1920x1080)")]
        public float decalageTitre = 260f;
        [Tooltip("Durée de l'animation de sortie (et de retour) en secondes")]
        public float dureeSortie = 0.7f;
        [Tooltip("Durée de la chute d'une plaque en secondes")]
        public float dureeChute = 0.45f;
        [Tooltip("Délai entre deux plaques : la plaque cliquée part d'abord, puis ses voisines, puis les plus éloignées")]
        public float cascade = 0.09f;
        [Tooltip("Distance de chute des plaques (unités du canvas)")]
        public float distanceChute = 160f;

        static readonly int SunYId = Shader.PropertyToID("_SunY");
        static readonly int StatId = Shader.PropertyToID("_Stat");
        static readonly int ResId = Shader.PropertyToID("_Res");
        static readonly int SeaTimeId = Shader.PropertyToID("_SeaTime");
        // Horloge de la mer : avance d'au plus 1/30 s par image, donc un chargement qui fige le jeu met les vagues en pause au lieu de les faire sauter
        float seaTime;

        static bool introDejaVue;
        Material seaMat;
        float startTime;
        bool skipped;
        Vector2 titleBase, buttonsBase;

        float shift, shiftTarget;   // 0 = titre au centre, 1 = titre décalé à droite
        float leave = -1f;          // -1 = pas de sortie en cours, puis de 0 à 1
        int clicked = 2;            // plaque cliquée (celle qui part en premier)
        Vector2[] plaqueBase;
        CanvasGroup[] plaqueGroups;
        float returnStart = -1f;    // retour du Lobby : les plaques remontent
        Action onLeft;

        public bool EnSortie => leave >= 0f;

        enum Mode { Menu, Lobby, Game }
        static MenuIntro instance;
        Mode mode = Mode.Menu;
        float gameFade, gameFadeTarget;   // 1 = menu entièrement caché (partie en cours)
        float hideLogosUntil = -1f;
        CanvasGroup rootGroup;
        Canvas rootCanvas;

        void Awake()
        {
            // Une seule copie du menu : en revenant sur MainMenu, la nouvelle copie de la scène s'efface
            if (instance != null && instance != this)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }
            instance = this;
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            rootCanvas = GetComponent<Canvas>();
            rootGroup = GetComponent<CanvasGroup>();
            if (rootGroup == null) rootGroup = gameObject.AddComponent<CanvasGroup>();
        }

        void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
                SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            }
        }

        void OnActiveSceneChanged(Scene previous, Scene next)
        {
            SetMode(next.name);
        }

        void SetMode(string sceneName)
        {
            Mode previous = mode;
            if (sceneName == "Lobby") mode = Mode.Lobby;
            else if (sceneName == "Game") mode = Mode.Game;
            else if (sceneName == "MainMenu") mode = Mode.Menu;
            else return;

            switch (mode)
            {
                case Mode.Menu:
                    gameFadeTarget = 0f;
                    shiftTarget = 0f;
                    if (previous != Mode.Menu || leave >= 0f)
                    {
                        // Retour au menu : le titre revient au centre, les plaques remontent
                        leave = -1f;
                        onLeft = null;
                        returnStart = Time.time;
                        skipped = true;
                        if (Time.time - startTime < introDuration) startTime = Time.time - introDuration;
                    }
                    if (actions != null) actions.FermerPanneaux();
                    break;
                case Mode.Lobby:
                    gameFadeTarget = 0f;
                    shiftTarget = 1f;
                    leave = 1f;   // plaques cachées
                    onLeft = null;
                    skipped = true;
                    if (Time.time - startTime < introDuration) startTime = Time.time - introDuration;
                    hideLogosUntil = Time.time + 2f;
                    break;
                case Mode.Game:
                    gameFadeTarget = 1f;
                    leave = 1f;
                    onLeft = null;
                    break;
            }
        }

        // Les anciens écrans de l'équipe dessinent leur logo en OnGUI (champ "logo") : on le vide pour ne garder que le nôtre
        void HideOldLogos()
        {
            foreach (var mb in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb == null || mb.transform.root == transform) continue;
                var field = mb.GetType().GetField("logo", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (field != null && typeof(Texture).IsAssignableFrom(field.FieldType) && field.GetValue(mb) != null)
                    field.SetValue(mb, null);
            }
        }

        void Start()
        {
            if (sea != null && sea.material != null)
            {
                seaMat = new Material(sea.material);
                sea.material = seaMat;
            }
            if (title) titleBase = ((RectTransform)title.transform).anchoredPosition;
            if (buttons) buttonsBase = ((RectTransform)buttons.transform).anchoredPosition;
            if (plaques != null)
            {
                plaqueBase = new Vector2[plaques.Length];
                plaqueGroups = new CanvasGroup[plaques.Length];
                for (int i = 0; i < plaques.Length; i++)
                {
                    if (!plaques[i]) continue;
                    plaqueBase[i] = plaques[i].anchoredPosition;
                    plaqueGroups[i] = plaques[i].GetComponent<CanvasGroup>();
                    if (!plaqueGroups[i]) plaqueGroups[i] = plaques[i].gameObject.AddComponent<CanvasGroup>();
                }
            }

            startTime = Time.time;
            if (modeLobby)
            {
                skipped = true;
                startTime = Time.time - introDuration;
                shift = shiftTarget = 1f;
            }
            else if (introSeulementUneFois && introDejaVue)
            {
                // Retour au menu : la mer est déjà levée, le titre revient au centre et les plaques remontent
                skipped = true;
                startTime = Time.time - introDuration;
                shift = 1f;
                shiftTarget = 0f;
                returnStart = Time.time;
            }
            introDejaVue = true;
            SetMode(SceneManager.GetActiveScene().name);
            Apply(Time.time - startTime);
        }

        // Peut être appelée par un bouton pour rejouer l'intro.
        public void Replay()
        {
            startTime = Time.time;
            skipped = false;
            returnStart = -1f;
            shift = shiftTarget = 0f;
        }

        // Lance l'animation de sortie, puis appelle "done" (par exemple charger le Lobby).
        // "plaqueCliquee" (0 à 4, de gauche à droite) part en premier, les autres suivent en cascade vers le bas.
        public void Leave(Action done, int plaqueCliquee = 2)
        {
            if (leave >= 0f) return;
            leave = 0f;
            clicked = plaqueCliquee;
            onLeft = done;
            shiftTarget = 1f;
        }

        float LeaveTotal()
        {
            int n = plaques != null ? plaques.Length : 0;
            int far = 0;
            for (int i = 0; i < n; i++) far = Mathf.Max(far, Mathf.Abs(i - clicked));
            return far * cascade + Mathf.Max(0.05f, dureeChute);
        }

        void Update()
        {
            float t = Time.time - startTime;
            if (!skipped && t < introDuration && AnyInput())
            {
                skipped = true;
                startTime = Time.time - introDuration;
                t = introDuration;
            }

            // Pas plus d'1/30 s par image : un chargement de scène qui fige une image ne fait pas sauter l'animation
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            seaTime += dt;
            shift = Mathf.MoveTowards(shift, shiftTarget, dt / Mathf.Max(0.05f, dureeSortie));
            gameFade = Mathf.MoveTowards(gameFade, gameFadeTarget, dt / Mathf.Max(0.05f, dureeSortie));
            if (rootGroup != null)
            {
                rootGroup.alpha = 1f - Smooth01(gameFade);
                rootGroup.blocksRaycasts = gameFade < 0.5f;
            }
            if (rootCanvas != null) rootCanvas.enabled = gameFade < 0.999f;
            if (Time.time < hideLogosUntil) HideOldLogos();
            if (leave >= 0f && leave < 1f)
            {
                leave = Mathf.Min(1f, leave + dt / LeaveTotal());
            }
            // Le Lobby ne se charge qu'une fois tout arrêté (plaques tombées ET titre arrivé à droite) :
            // le petit gel du chargement tombe sur une image immobile au lieu de couper un mouvement
            if (leave >= 1f && onLeft != null && Mathf.Abs(shift - shiftTarget) < 0.001f)
            {
                var done = onLeft;
                onLeft = null;
                done();
            }
            Apply(t);
        }

        static bool AnyInput()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            bool key = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            return key || click;
#else
            return Input.anyKeyDown;
#endif
        }

        static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        static float Smooth(float a, float b, float x) => Smooth01((x - a) / (b - a));

        static float EaseOut(float start, float duration, float t)
        {
            float x = Mathf.Clamp01((t - start) / duration);
            return 1f - Mathf.Pow(1f - x, 3f);
        }

        void Apply(float t)
        {
            // Soleil : de sous l'horizon (-0.09) à sa place (0.055)
            float sunY = -0.09f + 0.145f * Smooth(2.5f, 8f, t);
            if (seaMat != null)
            {
                seaMat.SetFloat(SunYId, sunY);
                seaMat.SetVector(StatId, new Vector4(0f, 100000f, 0f, -1f));
                seaMat.SetFloat(SeaTimeId, seaTime);
                seaMat.SetVector(ResId, new Vector4(Screen.width, Screen.height, 0f, 0f));
            }

            // Fondu au noir du début
            if (veil)
            {
                veil.alpha = 1f - EaseOut(2f, 1.5f, t);
                veil.blocksRaycasts = false;
            }

            // Titre : apparition, puis glissement vers la droite pour le Lobby
            if (title)
            {
                float k = EaseOut(8.2f, 1.6f, t);
                title.alpha = k;
                title.interactable = false;
                title.blocksRaycasts = false;
                ((RectTransform)title.transform).anchoredPosition =
                    titleBase + Vector2.right * decalageTitre * Smooth01(shift) + Vector2.down * 18f * (1f - k);
            }

            // Plaques : apparition, verrou quand un panneau est ouvert, sortie vers le bas quand on part
            if (buttons)
            {
                float k = returnStart >= 0f ? EaseOut(0.25f, 0.8f, Time.time - returnStart) : EaseOut(9f, 1.4f, t);
                bool panel = actions != null && actions.PanneauOuvert;
                bool active = k > 0.5f && !panel && leave < 0f;
                bool perPlaque = plaqueGroups != null && plaqueGroups.Length > 0;
                float l = leave < 0f || perPlaque ? 0f : Smooth01(leave);
                buttons.alpha = k * (1f - l) * (panel ? 0.35f : 1f);
                buttons.interactable = active;
                buttons.blocksRaycasts = active;
                ((RectTransform)buttons.transform).anchoredPosition =
                    buttonsBase + Vector2.down * (18f * (1f - k) + 90f * l);
                if (perPlaque) ApplyPlaques();
            }
        }

        // Sortie en cascade : chaque plaque attend son tour (selon sa distance à la plaque cliquée), puis tombe en s'effaçant
        void ApplyPlaques()
        {
            float elapsed = leave < 0f ? -1f : leave * LeaveTotal();
            for (int i = 0; i < plaques.Length; i++)
            {
                if (!plaques[i]) continue;
                float p = elapsed < 0f ? 0f : Mathf.Clamp01((elapsed - Mathf.Abs(i - clicked) * cascade) / Mathf.Max(0.05f, dureeChute));
                float fall = p * p * p;                         // départ doux, puis accélère
                float fade = Smooth01((p - 0.15f) / 0.85f);
                plaques[i].anchoredPosition = plaqueBase[i] + Vector2.down * distanceChute * fall + Vector2.up * 6f * Mathf.Sin(p * Mathf.PI) * (1f - p);
                plaqueGroups[i].alpha = 1f - fade;
            }
        }
    }
}
