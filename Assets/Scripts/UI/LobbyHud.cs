using System.Collections.Generic;
using Platuva.Core;
using Platuva.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Lobby panel in the style of GreekHud: a dark stone plaque with painted buttons and engraved fields
    // Replaces the IMGUI panel of MultiplayerTestUI (which steps aside while this one is on, see Active)
    // Sign in, create / join a room, waiting room (code, players, kick, turn time, start) and leave
    // Built from code when a scene with a MultiplayerTestUI loads, the art comes from UiAssets (packed content)
    public class LobbyHud : MonoBehaviour
    {
        const float ArtPixelsPerUnit = 200f;
        // Wide enough for the Room view's 5-way time row ("1min30" is the longest label) not to clip or overlap
        const float PanelWidth = 520f;
        const float ButtonHeight = 44f;

        static readonly Color Ink = new Color(0.95f, 0.87f, 0.76f);
        static readonly Color Cinnabar = new Color(1.0f, 0.40f, 0.26f);
        static readonly Color Gold = new Color(1.0f, 0.77f, 0.26f);
        static readonly Color Faded = new Color(0.64f, 0.58f, 0.70f);
        static readonly Color Live = new Color(0.45f, 0.85f, 0.50f);

        // Turns this panel off, the IMGUI one comes back
        public static bool Enabled = true;
        // True while this panel is alive or about to be (the art is loading): MultiplayerTestUI does not draw
        public static bool Active { get; private set; }
        // True while the pointer is over the panel: world input must not click through
        public static bool PointerOver { get; private set; }

        static bool hooked;

        // Painted margin (2x pixels) around these sprites for their baked drop shadow
        static readonly Dictionary<string, int> Pads = new Dictionary<string, int>
        {
            { "plaque", 18 }, { "plaque_no_handles", 18 }, { "button", 16 }, { "button_hover", 16 }, { "button_pressed", 16 }
        };

        LobbySession session;
        Font display, body, bodyBold;

        CanvasGroup fade;
        RectTransform panel;
        // Own clock: a scene load freezes a frame or two, taking the real time would eat the intro animation
        const float IntroDelay = 0.35f;      // lets the load hitch pass and the title menu finish sliding
        const float IntroDuration = 0.6f;
        const float OutroDuration = 0.35f;
        float age;
        float outro = -1f;                   // -1 = staying, then 0 to 1 while leaving to the main menu

        Text title;
        GameObject line;
        GameObject offlineSection, infoSection, menuSection, roomSection, backSection;
        Text infoText, statusText;

        // Menu
        InputField nameField, codeField;
        Button createButton, joinButton;

        // Room
        Text codeText, stateText, syncText, turnTimeText, turnText, hintText;
        Button copyButton, startButton, leaveButton;
        Text startLabel, leaveLabel;
        GameObject startBlock, turnBlock;
        RectTransform playersList;
        readonly List<PlayerRow> rows = new List<PlayerRow>();
        // Turn time selector: previous / value / next, the value stays readable whatever the choices are
        Button timeLess, timeMore;
        Text timeValue;
        // The room data comes back from the server a moment after a change: show the pick at once meanwhile
        int pendingSeconds;
        float pendingAt = -10f;
        const float PendingFor = 3f;

        class PlayerRow
        {
            public GameObject Root;
            public Text Name;
            public Button Kick;
            public string Id;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                UnityEngine.SceneManagement.SceneManager.sceneLoaded += (scene, mode) => Spawn();
            }
            Spawn();
        }

        static void Spawn()
        {
            if (!Enabled || FindFirstObjectByType<LobbyHud>() || !FindFirstObjectByType<MultiplayerTestUI>()) return;
            // The art loads asynchronously the first time, the panel appears when it is there.
            // Meanwhile the IMGUI panel stays hidden, it would flash otherwise (it comes back if the art cannot load)
            Active = true;
            UiAssets.WhenReady(Create, () => Active = false);
        }

        static void Create()
        {
            // The scene may have changed while the art was loading
            if (!Enabled || FindFirstObjectByType<LobbyHud>() || !FindFirstObjectByType<MultiplayerTestUI>())
            {
                if (!FindFirstObjectByType<LobbyHud>()) Active = false;
                return;
            }
            new GameObject("LobbyHud").AddComponent<LobbyHud>();
        }

        void Awake()
        {
            display = UiAssets.Display;
            body = UiAssets.Body;
            bodyBold = UiAssets.BodyBold;
            if (!body) body = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!display) display = body;
            if (!bodyBold) bodyBold = body;

            if (!EventSystem.current)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Over the title menu (100): it stays loaded in the Lobby and its sea fills the screen
            canvas.sortingOrder = 110;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;
            fade = canvasObject.GetComponent<CanvasGroup>();

            BuildPanel((RectTransform)canvasObject.transform);

            // Everything is built switched on: stay invisible until Update has picked what to show
            fade.alpha = 0f;
            fade.blocksRaycasts = false;
        }

        void OnEnable()
        {
            Active = true;
            age = 0f;
            outro = -1f;
        }

        void OnDisable()
        {
            Active = false;
            PointerOver = false;
        }

        void OnDestroy()
        {
            Active = false;
            PointerOver = false;
        }

        // ---------------------------------------------------------------- building blocks

        // Sprites come from the HUD atlas, their 9-slice borders (with the shadow margin) are set in the import settings
        static Sprite Art(string name) => UiAssets.Sprite(name);

        static RectTransform Node(string name, Transform parent)
        {
            var node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            node.SetParent(parent, false);
            return node;
        }

        static void Stretch(RectTransform rect, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        // Sliced sprite painted behind a holder, overflowing by the shadow margin so the holder keeps the drawn shape
        Image Paint(RectTransform holder, string art)
        {
            var paint = Node("Paint", holder);
            paint.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            paint.SetAsFirstSibling();
            float outset = Pads[art] * 100f / ArtPixelsPerUnit;   // sliced borders are drawn at 100 / 200 scale
            paint.anchorMin = Vector2.zero;
            paint.anchorMax = Vector2.one;
            paint.offsetMin = -Vector2.one * outset;
            paint.offsetMax = Vector2.one * outset;
            var image = paint.gameObject.AddComponent<Image>();
            image.sprite = Art(art);
            image.type = Image.Type.Sliced;
            image.raycastTarget = false;
            return image;
        }

        // Vertical stack of children, each sized by its own layout
        static RectTransform Stack(string name, Transform parent, float spacing = 10f)
        {
            var rect = Node(name, parent);
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            return rect;
        }

        static RectTransform Row(string name, Transform parent, float height, float spacing = 8f)
        {
            var rect = Node(name, parent);
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.childAlignment = TextAnchor.MiddleLeft;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return rect;
        }

        static void Size(Component component, float width = -1f, float height = -1f, float flexible = -1f)
        {
            var element = component.GetComponent<LayoutElement>();
            if (!element) element = component.gameObject.AddComponent<LayoutElement>();
            if (width >= 0f) element.preferredWidth = width;
            if (height >= 0f) element.preferredHeight = height;
            if (flexible >= 0f) element.flexibleWidth = flexible;
        }

        Text Label(string name, Transform parent, Font font, int size, Color color, TextAnchor align)
        {
            var text = Node(name, parent).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 0.92f;
            text.raycastTarget = false;
            return text;
        }

        // Painted pill button, label inside. width <= 0 fills the free space of its row
        Button PaintedButton(Transform parent, string content, float width, int fontSize, out Text label)
        {
            var holder = Node("Button", parent);
            var element = holder.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = ButtonHeight;
            if (width > 0f) element.preferredWidth = width;
            else element.flexibleWidth = 1f;
            var face = Paint(holder, "button");
            face.raycastTarget = true;
            var button = holder.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = Art("button_hover"),
                pressedSprite = Art("button_pressed"),
                selectedSprite = Art("button"),
                disabledSprite = Art("button")
            };
            holder.gameObject.AddComponent<CanvasGroup>();
            label = Label("Text", holder, display, fontSize, Ink, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            label.text = content;
            return button;
        }

        // A disabled button is dimmed and ignores the pointer
        static void SetUsable(Button button, bool usable)
        {
            var group = button.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = usable;
            group.alpha = usable ? 1f : 0.5f;
        }

        // Backgrounds of the fields: kept at the back every frame, see InputBox
        readonly List<Image> inputBacks = new List<Image>();

        // Engraved field: dark stone plaque with parchment letters
        InputField InputBox(Transform parent, int limit, string hint)
        {
            var holder = Node("Input", parent);
            holder.gameObject.AddComponent<LayoutElement>().preferredHeight = ButtonHeight;
            var back = Paint(holder, "plaque_no_handles");
            back.raycastTarget = true;
            inputBacks.Add(back);

            var text = Label("Text", holder, bodyBold, 24, Ink, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, 16f, 2f, 16f, 2f);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            var placeholder = Label("Hint", holder, body, 22, Faded, TextAnchor.MiddleLeft);
            Stretch(placeholder.rectTransform, 16f, 2f, 16f, 2f);
            placeholder.fontStyle = FontStyle.Italic;
            placeholder.text = hint;

            var field = holder.gameObject.AddComponent<InputField>();
            field.targetGraphic = back;
            // A gentle tint on hover, and a stronger one while the field is focused (the "selected" state)
            field.transition = Selectable.Transition.ColorTint;
            field.colors = new ColorBlock
            {
                normalColor = Color.white,
                highlightedColor = new Color(1.08f, 1.03f, 0.9f),
                pressedColor = new Color(0.85f, 0.8f, 0.72f),
                selectedColor = new Color(1.12f, 1.05f, 0.85f),
                disabledColor = new Color(0.6f, 0.6f, 0.6f),
                colorMultiplier = 1f,
                fadeDuration = 0.1f
            };
            field.textComponent = text;
            field.placeholder = placeholder;
            field.characterLimit = limit;
            field.customCaretColor = true;
            field.caretColor = Gold;
            field.caretWidth = 2;
            field.selectionColor = new Color(Gold.r, Gold.g, Gold.b, 0.45f);
            return field;
        }

        // ---------------------------------------------------------------- layout

        void BuildPanel(RectTransform canvas)
        {
            panel = Node("Panel", canvas);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0f, 1f);
            panel.sizeDelta = new Vector2(PanelWidth, 0f);
            var hover = panel.gameObject.AddComponent<PointerHover>();
            hover.Changed += over => PointerOver = over;

            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(44, 44, 34, 40);
            layout.spacing = 10f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            Paint(panel, "plaque").raycastTarget = true;

            title = Label("Title", panel, display, 30, Gold, TextAnchor.MiddleCenter);
            title.text = "SALON";
            Size(title, height: 40f);
            var rule = Node("Line", panel);
            var ruleImage = rule.gameObject.AddComponent<Image>();
            ruleImage.color = new Color(Cinnabar.r, Cinnabar.g, Cinnabar.b, 0.8f);
            ruleImage.raycastTarget = false;
            Size(rule, height: 2f);
            line = rule.gameObject;

            BuildOffline();
            BuildInfo();
            BuildMenu();
            BuildRoom();

            statusText = Label("Status", panel, body, 18, Faded, TextAnchor.MiddleCenter);
            backSection = Stack("Back", panel).gameObject;
            var back = PaintedButton(backSection.transform, "Retour au menu", 0f, 20, out _);
            back.onClick.AddListener(() => { if (outro < 0f) outro = 0f; });
        }

        void BuildOffline()
        {
            var stack = Stack("Offline", panel);
            offlineSection = stack.gameObject;
            Label("Text", stack, body, 22, Ink, TextAnchor.MiddleCenter).text = "Connexion impossible";
            var retry = PaintedButton(stack, "Réessayer", 0f, 20, out _);
            retry.onClick.AddListener(() => { if (session) _ = session.SignIn(); });
        }

        void BuildInfo()
        {
            infoText = Label("Info", panel, body, 22, Ink, TextAnchor.MiddleCenter);
            infoText.gameObject.SetActive(false);
            infoSection = infoText.gameObject;
        }

        void BuildMenu()
        {
            var stack = Stack("Menu", panel, 8f);
            menuSection = stack.gameObject;

            Label("NameLabel", stack, display, 17, Gold, TextAnchor.MiddleLeft).text = "Ton nom";
            nameField = InputBox(stack, 20, "Nom du joueur");
            nameField.onValueChanged.AddListener(value => { if (session) session.PlayerName = value; });

            Size(Node("Space", stack), height: 6f);
            createButton = PaintedButton(stack, "Créer une salle", 0f, 22, out _);
            createButton.onClick.AddListener(() => { if (session) session.CreateRoom(); });

            Size(Node("Space", stack), height: 6f);
            Label("CodeLabel", stack, display, 17, Gold, TextAnchor.MiddleLeft).text = "Code de la salle";
            var row = Row("Join", stack, ButtonHeight);
            codeField = InputBox(row, 8, "CODE");
            Size(codeField, flexible: 1f);
            codeField.onValidateInput = (text, index, c) => char.ToUpperInvariant(c);
            joinButton = PaintedButton(row, "Rejoindre", 130f, 18, out _);
            joinButton.onClick.AddListener(() => { if (session) session.JoinRoom(codeField.text); });
        }

        void BuildRoom()
        {
            var stack = Stack("Room", panel, 8f);
            roomSection = stack.gameObject;

            var codeRow = Row("Code", stack, 48f);
            codeText = Label("Code", codeRow, display, 28, Ink, TextAnchor.MiddleLeft);
            Size(codeText, flexible: 1f);
            copyButton = PaintedButton(codeRow, "Copier", 110f, 18, out var copyLabel);
            copyButton.onClick.AddListener(() =>
            {
                if (!session) return;
                GUIUtility.systemCopyBuffer = session.Code;
                copyLabel.text = "Copié";
                copiedAt = Time.unscaledTime;
            });
            copyLabelText = copyLabel;

            stateText = Label("State", stack, body, 20, Ink, TextAnchor.MiddleLeft);
            syncText = Label("Sync", stack, body, 16, Live, TextAnchor.MiddleLeft);

            playersList = Stack("Players", stack, 6f);

            turnTimeText = Label("TurnTime", stack, body, 20, Ink, TextAnchor.MiddleLeft);
            turnTimeText.text = "Temps par tour";
            // One wide engraved value between two arrows: five pills in a row were too narrow for their labels,
            // and the chosen one lost its highlight as soon as it was clicked (the button's selected sprite won)
            var times = Row("Times", stack, ButtonHeight, 8f);
            timeLess = PaintedButton(times, "‹", 72f, 28, out _);
            timeLess.onClick.AddListener(() => StepTurnTime(-1));
            var plate = Node("Value", times);
            plate.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
            Paint(plate, "plaque_no_handles");
            timeValue = Label("Text", plate, display, 24, Gold, TextAnchor.MiddleCenter);
            Stretch(timeValue.rectTransform);
            timeMore = PaintedButton(times, "›", 72f, 28, out _);
            timeMore.onClick.AddListener(() => StepTurnTime(1));

            Size(Node("Space", stack), height: 6f);
            var start = Stack("Start", stack, 6f);
            startBlock = start.gameObject;
            startButton = PaintedButton(start, "Lancer la partie", 0f, 22, out startLabel);
            startButton.onClick.AddListener(() => { if (session) session.StartGame(); });
            hintText = Label("Hint", start, body, 17, Faded, TextAnchor.MiddleCenter);

            turnText = Label("Turn", stack, body, 22, Ink, TextAnchor.MiddleCenter);
            turnBlock = turnText.gameObject;

            leaveButton = PaintedButton(stack, "Quitter la salle", 0f, 20, out leaveLabel);
            leaveButton.onClick.AddListener(() => { if (session) session.Leave(); });
        }

        Text copyLabelText;
        float copiedAt = -99f;

        PlayerRow GetRow(int index)
        {
            while (rows.Count <= index)
            {
                var row = new PlayerRow();
                var rect = Row("Player", playersList, 36f);
                row.Root = rect.gameObject;
                row.Name = Label("Name", rect, body, 22, Ink, TextAnchor.MiddleLeft);
                row.Name.resizeTextForBestFit = true;
                row.Name.resizeTextMinSize = 14;
                row.Name.resizeTextMaxSize = 22;
                row.Name.horizontalOverflow = HorizontalWrapMode.Wrap;
                row.Name.verticalOverflow = VerticalWrapMode.Truncate;
                Size(row.Name, flexible: 1f);
                var kick = PaintedButton(rect, "Expulser", 104f, 15, out _);
                var current = row;
                kick.onClick.AddListener(() => { if (session && current.Id != null) session.Kick(current.Id); });
                row.Kick = kick;
                rows.Add(row);
            }
            return rows[index];
        }

        // ---------------------------------------------------------------- frame

        static void Show(GameObject target, bool on)
        {
            if (target.activeSelf != on) target.SetActive(on);
        }

        void Update()
        {
            // An InputField creates its caret the first time it is focused and puts it at sibling index 0,
            // which would push our painted background (also kept first) in front of it, hiding the caret
            // and the text-selection highlight behind the opaque plaque. Keep the background first, always.
            foreach (var back in inputBacks)
                if (back && back.transform.GetSiblingIndex() != 0) back.transform.SetAsFirstSibling();

            if (!session) session = LobbySession.Instance;
            // Hidden entirely once a game is running: the board and GreekHud own the screen then, and
            // room controls (kick, turn time, close/leave the room) have no business being reachable
            // mid-game. Lobby is lobby, game is game.
            bool show = session && !SceneFlow.LocalTest && session.Current != LobbySession.Phase.Game;
            fade.gameObject.SetActive(show);
            if (!show)
            {
                PointerOver = false;
                return;
            }

            var phase = session.Current;
            bool inRoom = phase == LobbySession.Phase.Room;

            Show(offlineSection, phase == LobbySession.Phase.Offline);
            Show(infoSection, phase == LobbySession.Phase.Connecting || phase == LobbySession.Phase.Busy);
            Show(menuSection, phase == LobbySession.Phase.Menu);
            Show(roomSection, inRoom);
            Show(backSection, !inRoom);
            infoText.text = phase == LobbySession.Phase.Connecting ? "Connexion..." : "Un instant...";
            statusText.text = session.Status ?? "";
            Show(statusText.gameObject, !string.IsNullOrEmpty(session.Status));

            if (phase == LobbySession.Phase.Menu) UpdateMenu();
            if (inRoom) UpdateRoom();

            Animate();
        }

        // Slides in from the left after a short delay, slides back out when leaving to the main menu
        void Animate()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            age += dt;
            float k = Mathf.Clamp01((age - IntroDelay) / IntroDuration);
            k = 1f - (1f - k) * (1f - k) * (1f - k);
            if (outro >= 0f)
            {
                outro = Mathf.Min(1f, outro + dt / OutroDuration);
                float o = outro * outro;
                k *= 1f - o;
                // Once it is gone the main menu is asked for, again each frame until a load can start
                if (outro >= 1f && !SceneLoader.IsLoading)
                {
                    SceneFlow.GoMainMenu();
                }
            }
            fade.alpha = k;
            fade.blocksRaycasts = k > 0.95f && outro < 0f;
            panel.anchoredPosition = new Vector2(24f - 90f * (1f - k), -24f);
        }

        void UpdateMenu()
        {
            if (!nameField.isFocused && nameField.text != (session.PlayerName ?? ""))
                nameField.SetTextWithoutNotify(session.PlayerName ?? "");
            SetUsable(joinButton, !string.IsNullOrEmpty(codeField.text));
        }

        // Only called in the waiting room (Phase.Room): never during a game, see Update()
        void UpdateRoom()
        {
            codeText.text = $"<color=#ffc53d><b>{session.Code}</b></color>";
            if (copyLabelText.text != "Copier" && Time.unscaledTime - copiedAt > 1.5f) copyLabelText.text = "Copier";
            stateText.text = $"Salle d'attente  ({session.Players.Count}/{session.MaxPlayers})";
            syncText.text = session.Realtime ? "● synchronisation en direct" : "● synchronisation lente";
            syncText.color = session.Realtime ? Live : Gold;

            var players = session.Players;
            for (int i = 0; i < players.Count; i++)
            {
                var player = players[i];
                var row = GetRow(i);
                Show(row.Root, true);
                row.Id = player.Id;
                string label = session.NameOf(player);
                if (player.Id == session.HostId) label += "  <i>(hôte)</i>";
                if (player.Id == session.PlayerId) label += "  <i>(toi)</i>";
                row.Name.text = label;
                Show(row.Kick.gameObject, session.CanKick && player.Id != session.PlayerId);
            }
            for (int i = players.Count; i < rows.Count; i++) Show(rows[i].Root, false);

            int current = ShownTurnSeconds();
            timeValue.text = TimeText(current);
            bool host = session.IsHost;
            int index = System.Array.IndexOf(LobbySession.TurnTimeChoices, current);
            // Only the host picks; the others just read the value
            Show(timeLess.gameObject, host);
            Show(timeMore.gameObject, host);
            SetUsable(timeLess, host && index != 0);
            SetUsable(timeMore, host && index != LobbySession.TurnTimeChoices.Length - 1);

            Show(startBlock, host);
            Show(turnBlock, !host);
            if (host)
            {
                bool enough = players.Count >= LobbySession.MinPlayers;
                SetUsable(startButton, enough);
                hintText.text = enough ? "" : $"Il faut au moins {LobbySession.MinPlayers} joueurs";
                Show(hintText.gameObject, !enough);
            }
            else
            {
                turnText.text = "En attente de l'hôte...";
            }

            leaveLabel.text = host ? "Fermer la salle" : "Quitter la salle";
        }

        // 10s, 30s, 1min, 1min30, 5min — roomy label, used on the "Temps par tour" line
        // The host's last pick until the room data catches up, then the room's value
        int ShownTurnSeconds()
        {
            int stored = session.TurnSeconds;
            if (stored == pendingSeconds || Time.unscaledTime - pendingAt > PendingFor) return stored;
            return pendingSeconds;
        }

        void StepTurnTime(int step)
        {
            if (!session || !session.IsHost) return;
            var choices = LobbySession.TurnTimeChoices;
            int index = System.Array.IndexOf(choices, ShownTurnSeconds());
            // A value outside the list (older room) starts from the default
            if (index < 0) index = System.Array.IndexOf(choices, LobbySession.DefaultTurnSeconds);
            int next = Mathf.Clamp(index + step, 0, choices.Length - 1);
            if (next == index) return;
            pendingSeconds = choices[next];
            pendingAt = Time.unscaledTime;
            session.SetTurnSeconds(pendingSeconds);
            // No lingering "selected" look on the arrow that was just clicked
            if (UnityEngine.EventSystems.EventSystem.current) UnityEngine.EventSystems.EventSystem.current.SetSelectedGameObject(null);
        }

        static string TimeText(int seconds)
        {
            if (seconds < 60) return seconds + " secondes";
            int minutes = seconds / 60, rest = seconds % 60;
            if (rest != 0) return $"{minutes} min {rest:00}";
            return minutes == 1 ? "1 minute" : minutes + " minutes";
        }

        // 10s, 30s, 1m, 1m30, 5m — compact label, used on the 5-way pill row so none of them overlap
        static string ShortTimeText(int seconds)
        {
            if (seconds < 60) return seconds + "s";
            int minutes = seconds / 60, rest = seconds % 60;
            return rest == 0 ? minutes + "m" : $"{minutes}m{rest:00}";
        }
    }
}
