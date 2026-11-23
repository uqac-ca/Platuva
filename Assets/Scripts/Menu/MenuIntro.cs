using System;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Title screen: intro (about 10 s, skippable with a click or a key), exit to the Lobby and back.
    // 0-2 s black, 2-3.5 s the sea appears, 2.5-8 s sunrise, 8.2 s title, 9 s plaques.
    // Play: the plaques fall and fade out, the title slides right, then the Lobby loads.
    // The menu stays loaded from one scene to the next (DontDestroyOnLoad) and adapts to the active scene:
    //   MainMenu -> title in the middle + plaques, Lobby -> title on the right, plaques hidden, old logo hidden
    //   Game     -> everything fades out to show the board.
    public class MenuIntro : MonoBehaviour
    {
        [Header("References (filled by the Platuva menu tool)")]
        public Image sea;
        public RectTransform scene;
        public CanvasGroup veil;
        public CanvasGroup title;
        public CanvasGroup buttons;
        [Tooltip("The 5 plaques, left to right (for the cascade exit)")]
        public RectTransform[] plaques;
        public MenuActions actions;

        [Header("Settings")]
        [Tooltip("Total duration of the intro in seconds")]
        public float introDuration = 10.5f;
        [Tooltip("If checked, the full intro only plays the first time; when coming back to the menu everything is already in place")]
        [FormerlySerializedAs("introSeulementUneFois")] public bool introOnlyOnce = true;
        [Tooltip("Checked in the Lobby scene: no intro, no plaques, title shifted right")]
        [FormerlySerializedAs("modeLobby")] public bool lobbyMode;
        [Tooltip("How far the title moves right when leaving for the Lobby (1920x1080 canvas units)")]
        [FormerlySerializedAs("decalageTitre")] public float titleShift = 260f;
        [Tooltip("Duration of the exit (and return) animation in seconds")]
        [FormerlySerializedAs("dureeSortie")] public float exitDuration = 0.7f;
        [Tooltip("Duration of the fall of one plaque in seconds")]
        [FormerlySerializedAs("dureeChute")] public float fallDuration = 0.45f;
        [Tooltip("Delay between two plaques: the clicked one goes first, then its neighbours, then the farthest")]
        public float cascade = 0.09f;
        [Tooltip("How far the plaques fall (canvas units)")]
        [FormerlySerializedAs("distanceChute")] public float fallDistance = 160f;

        static readonly int SunYId = Shader.PropertyToID("_SunY");
        static readonly int StatId = Shader.PropertyToID("_Stat");
        static readonly int ResId = Shader.PropertyToID("_Res");
        static readonly int SeaTimeId = Shader.PropertyToID("_SeaTime");
        // Sea clock: advances by at most 1/30 s per frame, so a load that freezes the game pauses the waves instead of making them jump
        float seaTime;

        static bool introDejaVue;
        // True once Start() has run and the first frame (black veil, sea shader) is actually set up.
        // Bootstrap waits for this before hiding its loading spinner, instead of the raw scene load event,
        // so there is no gap between the spinner and the menu's own fade in
        public static bool Ready { get; private set; }
        Material seaMat;
        float startTime;
        bool skipped;
        Vector2 titleBase, buttonsBase;

        float shift, shiftTarget;   // 0 = title in the middle, 1 = title shifted right
        float leave = -1f;          // -1 = not leaving, then 0 to 1
        int clicked = 2;            // clicked plaque (the one that goes first)
        Vector2[] plaqueBase;
        CanvasGroup[] plaqueGroups;
        float returnStart = -1f;    // back from the Lobby: the plaques rise again
        Action onLeft;

        public bool IsLeaving => leave >= 0f;

        enum Mode { Menu, Lobby, Game }
        static MenuIntro instance;
        Mode mode = Mode.Menu;
        float gameFade, gameFadeTarget;   // 1 = menu fully hidden (game running)
        float hideLogosUntil = -1f;
        CanvasGroup rootGroup;
        Canvas rootCanvas;

        void Awake()
        {
            // Only one copy of the menu: when coming back to MainMenu, the new copy from the scene removes itself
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
                        // Back to the menu: the title returns to the middle, the plaques rise
                        leave = -1f;
                        onLeft = null;
                        returnStart = Time.time;
                        skipped = true;
                        if (Time.time - startTime < introDuration) startTime = Time.time - introDuration;
                    }
                    if (actions != null) actions.ClosePanels();
                    break;
                case Mode.Lobby:
                    gameFadeTarget = 0f;
                    shiftTarget = 1f;
                    leave = 1f;   // plaques hidden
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

        // The old team screens draw their logo in OnGUI (field "logo"): we empty it so only ours stays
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
            if (lobbyMode)
            {
                skipped = true;
                startTime = Time.time - introDuration;
                shift = shiftTarget = 1f;
            }
            else if (introOnlyOnce && introDejaVue)
            {
                // Back to the menu: the sea is already up, the title returns to the middle and the plaques rise
                skipped = true;
                startTime = Time.time - introDuration;
                shift = 1f;
                shiftTarget = 0f;
                returnStart = Time.time;
            }
            introDejaVue = true;
            SetMode(SceneManager.GetActiveScene().name);
            Apply(Time.time - startTime);
            Ready = true;
        }

        // Can be called by a button to replay the intro.
        public void Replay()
        {
            startTime = Time.time;
            skipped = false;
            returnStart = -1f;
            shift = shiftTarget = 0f;
        }

        // Starts the exit animation, then calls "done" (for example load the Lobby).
        // "clickedPlaque" (0 to 4, left to right) goes first, the others follow in a cascade downwards.
        public void Leave(Action done, int clickedPlaque = 2)
        {
            if (leave >= 0f) return;
            leave = 0f;
            clicked = clickedPlaque;
            onLeft = done;
            shiftTarget = 1f;
        }

        float LeaveTotal()
        {
            int n = plaques != null ? plaques.Length : 0;
            int far = 0;
            for (int i = 0; i < n; i++) far = Mathf.Max(far, Mathf.Abs(i - clicked));
            return far * cascade + Mathf.Max(0.05f, fallDuration);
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

            // At most 1/30 s per frame: a scene load that freezes one frame does not make the animation jump
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            seaTime += dt;
            shift = Mathf.MoveTowards(shift, shiftTarget, dt / Mathf.Max(0.05f, exitDuration));
            gameFade = Mathf.MoveTowards(gameFade, gameFadeTarget, dt / Mathf.Max(0.05f, exitDuration));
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
            // The Lobby only loads once everything has stopped (plaques fallen AND title arrived on the right):
            // the small freeze of the load lands on a still image instead of cutting a movement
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
            // Sun: from below the horizon (-0.09) to its place (0.055)
            float sunY = -0.09f + 0.145f * Smooth(2.5f, 8f, t);
            if (seaMat != null)
            {
                seaMat.SetFloat(SunYId, sunY);
                seaMat.SetVector(StatId, new Vector4(0f, 100000f, 0f, -1f));
                seaMat.SetFloat(SeaTimeId, seaTime);
                seaMat.SetVector(ResId, new Vector4(Screen.width, Screen.height, 0f, 0f));
            }

            // Fade from black at the start
            if (veil)
            {
                veil.alpha = 1f - EaseOut(2f, 1.5f, t);
                veil.blocksRaycasts = false;
            }

            // Title: appears, then slides right for the Lobby
            if (title)
            {
                float k = EaseOut(8.2f, 1.6f, t);
                title.alpha = k;
                title.interactable = false;
                title.blocksRaycasts = false;
                ((RectTransform)title.transform).anchoredPosition =
                    titleBase + Vector2.right * titleShift * Smooth01(shift) + Vector2.down * 18f * (1f - k);
            }

            // Plaques: appear, locked while a panel is open, exit downwards when leaving
            if (buttons)
            {
                float k = returnStart >= 0f ? EaseOut(0.25f, 0.8f, Time.time - returnStart) : EaseOut(9f, 1.4f, t);
                bool panel = actions != null && actions.PanelOpen;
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

        // Cascade exit: each plaque waits for its turn (by its distance to the clicked plaque), then falls while fading
        void ApplyPlaques()
        {
            float elapsed = leave < 0f ? -1f : leave * LeaveTotal();
            for (int i = 0; i < plaques.Length; i++)
            {
                if (!plaques[i]) continue;
                float p = elapsed < 0f ? 0f : Mathf.Clamp01((elapsed - Mathf.Abs(i - clicked) * cascade) / Mathf.Max(0.05f, fallDuration));
                float fall = p * p * p;                         // soft start, then speeds up
                float fade = Smooth01((p - 0.15f) / 0.85f);
                plaques[i].anchoredPosition = plaqueBase[i] + Vector2.down * fallDistance * fall + Vector2.up * 6f * Mathf.Sin(p * Mathf.PI) * (1f - p);
                plaqueGroups[i].alpha = 1f - fade;
            }
        }
    }
}
