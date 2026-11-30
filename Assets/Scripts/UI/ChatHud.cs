using System;
using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Core;
using Platuva.Multiplayer;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Room chat on screen, two looks of the same conversation (ChatService keeps it):
    //   Lobby: a stone plaque next to the LobbyHud panel, history and a field with a send button, always open
    //   Game:  above the stele, see-through: new lines show a few seconds over the map then fade away.
    //          Enter (or a click on the small tab) opens it: a dark backing, the whole history and the field
    // Enter focuses the field, Enter again sends. Game shortcuts ignore the keys while typing (Hud.Typing)
    // Lives under ChatService (Bootstrap, persistent) and is built once the art of UiAssets is there
    public class ChatHud : MonoBehaviour
    {
        const float ArtPixelsPerUnit = 200f;
        // Game: how long a new line stays over the map while the chat is closed, then its fade
        const float LineLife = 12f;
        const float LineFade = 1.5f;
        // Lobby: comes in with LobbyHud (same delay and duration)
        const float IntroDelay = 0.35f;
        const float IntroDuration = 0.6f;
        // Lobby: right of LobbyHud's panel (24 + 520), narrow enough to stay clear of the title logo
        const float LobbyX = 556f;
        const float LobbyPad = 30f;

        static readonly Color Ink = new Color(0.95f, 0.87f, 0.76f);
        static readonly Color Cinnabar = new Color(1.0f, 0.40f, 0.26f);
        static readonly Color Gold = new Color(1.0f, 0.77f, 0.26f);
        static readonly Color Faded = new Color(0.64f, 0.58f, 0.70f);

        static readonly Dictionary<string, int> Pads = new Dictionary<string, int>
        {
            { "plaque", 18 }, { "plaque_no_handles", 18 }, { "button", 16 }, { "button_hover", 16 }, { "button_pressed", 16 }
        };

        // True while the pointer is over the chat: world input must not click through
        public static bool PointerOver { get; private set; }

        static bool hooked;

        enum Mode { Hidden, Lobby, Game }

        class Panel
        {
            public bool Game;
            public RectTransform Root;
            public CanvasGroup Group;
            public Image Back;
            public Image ViewportBack;
            public ScrollRect Scroll;
            public RectTransform Content;
            public GameObject InputRow;
            public InputField Field;
            public Text Placeholder, Counter;
            public Button Send;
            public GameObject Tab;
            public readonly List<Line> Lines = new List<Line>();
            public bool Hover;
            // Game only: history and field shown (opened with Enter or the tab)
            public bool Open;
            public int OpenedFrame = -10;
            // Frames left to keep the history scrolled to the bottom (the layout settles over a frame)
            public int Snap;
            public bool Refocus;
            public int SubmittedFrame = -10;
        }

        class Line
        {
            public Text Text;
            public float Born;
        }

        ChatService chat;
        LobbySession session;
        Font display, body, bodyBold;
        readonly List<Image> inputBacks = new List<Image>();

        Panel lobby, game;
        Mode mode = Mode.Hidden;
        float age;

        // ---------------------------------------------------------------- spawn

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += (scene, loadMode) => Spawn();
            }
            Spawn();
        }

        static void Spawn()
        {
            if (FindFirstObjectByType<ChatHud>() || !ChatService.Instance) return;
            UiAssets.WhenReady(Create);
        }

        static void Create()
        {
            var owner = ChatService.Instance;
            if (FindFirstObjectByType<ChatHud>() || !owner) return;
            var holder = new GameObject("ChatHud");
            // Under Bootstrap: kept across scenes with the conversation
            holder.transform.SetParent(owner.transform, false);
            holder.AddComponent<ChatHud>();
        }

        void Awake()
        {
            display = UiAssets.Display;
            body = UiAssets.Body;
            bodyBold = UiAssets.BodyBold;
            if (!body) body = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!display) display = body;
            if (!bodyBold) bodyBold = body;

            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            // Over LobbyHud (110) and the title menu it stands on (100), over GreekHud (10) in a game
            canvas.sortingOrder = 115;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;
            var root = (RectTransform)canvasObject.transform;

            lobby = BuildLobby(root);
            game = BuildGame(root);
            Show(lobby, false);
            Show(game, false);
        }

        void OnEnable()
        {
            chat = ChatService.Instance;
            if (!chat) return;
            chat.Added += OnAdded;
            chat.Cleared += OnCleared;
            // Lines from before this HUD existed (or while it was off)
            OnCleared();
        }

        void OnDisable()
        {
            PointerOver = false;
            if (!chat) return;
            chat.Added -= OnAdded;
            chat.Cleared -= OnCleared;
        }

        // ---------------------------------------------------------------- building blocks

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

        // Band along the bottom of its parent, height tall, lifted by bottom
        static void BottomBand(RectTransform rect, float left, float right, float bottom, float height)
        {
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(1f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, bottom + height);
        }

        // Sliced sprite behind a holder, overflowing by its baked shadow margin so the holder keeps the drawn shape
        static Image Paint(RectTransform holder, string art)
        {
            var paint = Node("Paint", holder);
            paint.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            paint.SetAsFirstSibling();
            float outset = Pads[art] * 100f / ArtPixelsPerUnit;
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

        static Text Label(string name, Transform parent, Font font, int size, Color color, TextAnchor align)
        {
            var text = Node(name, parent).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            return text;
        }

        Button PaintedButton(Transform parent, string content, int fontSize)
        {
            var holder = Node("Button", parent);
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
            var label = Label("Text", holder, display, fontSize, Ink, TextAnchor.MiddleCenter);
            Stretch(label.rectTransform);
            label.text = content;
            return button;
        }

        static void SetUsable(Button button, bool usable)
        {
            var group = button.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = usable;
            group.alpha = usable ? 1f : 0.5f;
        }

        // Engraved field like LobbyHud's, with a character counter on its right end
        InputField InputBox(RectTransform holder, int fontSize, out Text placeholder, out Text counter)
        {
            var back = Paint(holder, "plaque_no_handles");
            back.raycastTarget = true;
            inputBacks.Add(back);

            var text = Label("Text", holder, bodyBold, fontSize, Ink, TextAnchor.MiddleLeft);
            Stretch(text.rectTransform, 14f, 2f, 64f, 2f);
            text.supportRichText = false;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            placeholder = Label("Hint", holder, body, fontSize - 2, Faded, TextAnchor.MiddleLeft);
            Stretch(placeholder.rectTransform, 14f, 2f, 14f, 2f);
            placeholder.fontStyle = FontStyle.Italic;
            placeholder.horizontalOverflow = HorizontalWrapMode.Overflow;
            counter = Label("Counter", holder, body, 14, Faded, TextAnchor.MiddleRight);
            Stretch(counter.rectTransform, 14f, 2f, 12f, 2f);

            var field = holder.gameObject.AddComponent<InputField>();
            field.targetGraphic = back;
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
            field.lineType = InputField.LineType.SingleLine;
            // The limit of a message: the field stops there, ChatService cuts again on send and on receipt
            field.characterLimit = ChatService.MaxLength;
            field.customCaretColor = true;
            field.caretColor = Gold;
            field.caretWidth = 2;
            field.selectionColor = new Color(Gold.r, Gold.g, Gold.b, 0.45f);
            return field;
        }

        // History: a scroll view whose lines stack from the bottom (a short conversation sits on the field)
        void BuildHistory(Panel p, RectTransform area)
        {
            p.ViewportBack = area.gameObject.AddComponent<Image>();
            p.ViewportBack.color = Color.clear;   // catches the mouse wheel between the lines
            area.gameObject.AddComponent<RectMask2D>();

            p.Content = Node("Content", area);
            p.Content.anchorMin = new Vector2(0f, 0f);
            p.Content.anchorMax = new Vector2(1f, 0f);
            p.Content.pivot = new Vector2(0.5f, 0f);
            p.Content.offsetMin = p.Content.offsetMax = Vector2.zero;
            var layout = p.Content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.padding = new RectOffset(2, 6, 4, 4);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            p.Content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            p.Scroll = area.gameObject.AddComponent<ScrollRect>();
            p.Scroll.content = p.Content;
            p.Scroll.viewport = area;
            p.Scroll.horizontal = false;
            p.Scroll.vertical = true;
            p.Scroll.movementType = ScrollRect.MovementType.Clamped;
            p.Scroll.scrollSensitivity = 24f;
            p.Scroll.inertia = false;
        }

        void Hover(Panel p)
        {
            var hover = p.Root.gameObject.AddComponent<PointerHover>();
            hover.Changed += over => p.Hover = over;
        }

        // ---------------------------------------------------------------- layout

        Panel BuildLobby(RectTransform canvas)
        {
            var p = new Panel { Game = false };
            // Right of LobbyHud's panel with the same top and look
            p.Root = Node("LobbyChat", canvas);
            p.Root.anchorMin = p.Root.anchorMax = p.Root.pivot = new Vector2(0f, 1f);
            p.Root.sizeDelta = new Vector2(350f, 600f);
            p.Group = p.Root.gameObject.AddComponent<CanvasGroup>();
            p.Back = Paint(p.Root, "plaque");
            p.Back.raycastTarget = true;
            Hover(p);

            var title = Label("Title", p.Root, display, 30, Gold, TextAnchor.MiddleCenter);
            title.rectTransform.anchorMin = new Vector2(0f, 1f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.pivot = new Vector2(0.5f, 1f);
            title.rectTransform.offsetMin = new Vector2(LobbyPad, -74f);
            title.rectTransform.offsetMax = new Vector2(-LobbyPad, -34f);
            title.text = "DISCUSSION";
            var rule = Node("Line", p.Root);
            rule.anchorMin = new Vector2(0f, 1f);
            rule.anchorMax = new Vector2(1f, 1f);
            rule.offsetMin = new Vector2(LobbyPad, -86f);
            rule.offsetMax = new Vector2(-LobbyPad, -84f);
            var ruleImage = rule.gameObject.AddComponent<Image>();
            ruleImage.color = new Color(Cinnabar.r, Cinnabar.g, Cinnabar.b, 0.8f);
            ruleImage.raycastTarget = false;

            var area = Node("History", p.Root);
            Stretch(area, LobbyPad, 98f, LobbyPad - 4f, 40f + 44f + 14f);
            BuildHistory(p, area);

            var row = Node("Input", p.Root);
            BottomBand(row, LobbyPad, LobbyPad, 40f, 44f);
            p.InputRow = row.gameObject;
            var fieldHolder = Node("Field", row);
            Stretch(fieldHolder, 0f, 0f, 104f, 0f);
            p.Field = InputBox(fieldHolder, 19, out p.Placeholder, out p.Counter);
            p.Send = PaintedButton(row, "Envoyer", 15);
            var send = (RectTransform)p.Send.transform;
            send.anchorMin = new Vector2(1f, 0f);
            send.anchorMax = new Vector2(1f, 1f);
            send.pivot = new Vector2(1f, 0.5f);
            send.offsetMin = new Vector2(-96f, 0f);
            send.offsetMax = Vector2.zero;
            p.Send.onClick.AddListener(() => Submit(p, keepFocus: true));

            p.Field.onEndEdit.AddListener(text => OnEndEdit(p));
            return p;
        }

        Panel BuildGame(RectTransform canvas)
        {
            var p = new Panel { Game = true };
            // Left edge, on top of the stele (14, 8, 260x428): clear of the stoa, its hint and the kylix
            p.Root = Node("GameChat", canvas);
            p.Root.anchorMin = p.Root.anchorMax = p.Root.pivot = Vector2.zero;
            p.Root.anchoredPosition = new Vector2(14f, 446f);
            p.Root.sizeDelta = new Vector2(400f, 270f);
            p.Group = p.Root.gameObject.AddComponent<CanvasGroup>();
            p.Back = Paint(p.Root, "plaque_no_handles");
            Hover(p);

            var area = Node("History", p.Root);
            Stretch(area, 18f, 14f, 14f, 14f + 40f + 8f);
            BuildHistory(p, area);

            var row = Node("Input", p.Root);
            BottomBand(row, 12f, 12f, 12f, 40f);
            p.InputRow = row.gameObject;
            p.Field = InputBox(row, 18, out p.Placeholder, out p.Counter);
            p.Field.onEndEdit.AddListener(text => OnEndEdit(p));

            // Closed: a small tab in place of the field, Enter or a click opens the chat
            var tab = Node("Tab", p.Root);
            tab.anchorMin = tab.anchorMax = tab.pivot = Vector2.zero;
            tab.anchoredPosition = new Vector2(12f, 14f);
            tab.sizeDelta = new Vector2(176f, 34f);
            var tabFace = Paint(tab, "plaque_no_handles");
            tabFace.raycastTarget = true;
            tabFace.color = new Color(1f, 1f, 1f, 0.8f);
            var tabButton = tab.gameObject.AddComponent<Button>();
            tabButton.targetGraphic = tabFace;
            tabButton.onClick.AddListener(() => Open(p));
            var tabText = Label("Text", tab, body, 15, Ink, TextAnchor.MiddleCenter);
            Stretch(tabText.rectTransform);
            tabText.text = "<b>Entrée</b> : discuter";
            p.Tab = tab.gameObject;
            return p;
        }

        // ---------------------------------------------------------------- messages

        void OnCleared()
        {
            if (lobby == null) return;
            foreach (var p in new[] { lobby, game })
            {
                foreach (var line in p.Lines) if (line.Text) Destroy(line.Text.gameObject);
                p.Lines.Clear();
            }
            if (!chat) return;
            // Replayed lines count as old: they do not light up over the map
            foreach (var message in chat.History) AddLine(message, Time.unscaledTime - LineLife - LineFade);
        }

        void OnAdded(ChatService.Message message) => AddLine(message, Time.unscaledTime);

        void AddLine(ChatService.Message message, float born)
        {
            if (lobby == null) return;
            foreach (var p in new[] { lobby, game })
            {
                var text = Label("Line", p.Content, body, p.Game ? 17 : 19, message.System ? Faded : Ink, TextAnchor.UpperLeft);
                text.text = Format(message);
                if (p.Game)
                {
                    // Readable over the map while the chat is closed and has no backing
                    var outline = text.gameObject.AddComponent<Outline>();
                    outline.effectColor = new Color(0.05f, 0.03f, 0.06f, 0.9f);
                    outline.effectDistance = new Vector2(1.2f, -1.2f);
                }
                p.Lines.Add(new Line { Text = text, Born = born });
                while (p.Lines.Count > ChatService.HistorySize)
                {
                    if (p.Lines[0].Text) Destroy(p.Lines[0].Text.gameObject);
                    p.Lines.RemoveAt(0);
                }
                // Every new message brings the history back to the bottom
                p.Snap = 2;
            }
        }

        static string Format(ChatService.Message message)
        {
            if (message.System) return "<i>" + Escape(message.Text) + "</i>";
            string color = ColorUtility.ToHtmlStringRGB(SeatColor(message.Seat));
            return $"<color=#{color}><b>{Escape(message.Name)}</b></color> : {Escape(message.Text)}";
        }

        // The color of the player's side, lifted when too dark to read on the stone (black) with its hue kept
        static Color SeatColor(int seat)
        {
            if (seat < 0 || seat >= Enum.GetValues(typeof(PlayerColor)).Length) return Faded;
            var color = BuildingView.ColorOf((PlayerColor)seat);
            const float minimum = 0.5f;
            float luminance = 0.2126f * color.r + 0.7152f * color.g + 0.0722f * color.b;
            if (luminance < minimum) color = Color.Lerp(color, Color.white, (minimum - luminance) / (1f - luminance));
            return color;
        }

        // Players' text is shown as typed: a "<b>" or "<color=...>" in it must not turn into markup.
        // An empty <b></b> right after each '<' keeps the parser from reading a tag there, and draws nothing
        static string Escape(string text) => text.Replace("<", "<<b></b>");

        // ---------------------------------------------------------------- input

        static bool EnterDown => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);

        // The field lost the keyboard: Enter sends, anything else (click away, Escape) leaves it
        void OnEndEdit(Panel p)
        {
            if (!EnterDown) return;
            Submit(p, keepFocus: !p.Game);
        }

        void Submit(Panel p, bool keepFocus)
        {
            p.SubmittedFrame = Time.frameCount;
            bool sent = chat && chat.Send(p.Field.text);
            if (sent) p.Field.text = "";
            if (p.Game)
            {
                // Back to the game after a message, or on Enter with nothing typed
                Close(p);
                return;
            }
            // Focus comes back after the field is done deactivating, see LateUpdate
            if (keepFocus) p.Refocus = true;
        }

        void Focus(Panel p)
        {
            if (!p.Field.interactable) return;
            if (EventSystem.current) EventSystem.current.SetSelectedGameObject(p.Field.gameObject);
            p.Field.ActivateInputField();
            p.Snap = 2;
        }

        void Open(Panel p)
        {
            p.Open = true;
            p.OpenedFrame = Time.frameCount;
            Restyle(p);
            Focus(p);
        }

        void Close(Panel p)
        {
            p.Open = false;
            if (EventSystem.current && EventSystem.current.currentSelectedGameObject == p.Field.gameObject)
                EventSystem.current.SetSelectedGameObject(null);
            p.Snap = 2;
            Restyle(p);
        }

        // Game panel: open has a backing, the field and catches the mouse; closed only its tab does
        static void Restyle(Panel p)
        {
            if (!p.Game) return;
            p.InputRow.SetActive(p.Open);
            p.Tab.SetActive(!p.Open);
            p.Back.color = new Color(1f, 1f, 1f, p.Open ? 0.88f : 0f);
            p.Back.raycastTarget = p.Open;
            p.ViewportBack.raycastTarget = p.Open;
        }

        // ---------------------------------------------------------------- frame

        static void Show(Panel p, bool on)
        {
            if (p.Root.gameObject.activeSelf != on) p.Root.gameObject.SetActive(on);
        }

        Mode Pick()
        {
            if (!session || !chat || SceneFlow.LocalTest || SceneLoader.IsLoading) return Mode.Hidden;
            if (session.Current == LobbySession.Phase.Room) return Mode.Lobby;
            if (session.Current == LobbySession.Phase.Game) return Mode.Game;
            return Mode.Hidden;
        }

        void Update()
        {
            if (!session) session = LobbySession.Instance;
            if (!chat) { chat = ChatService.Instance; if (chat) OnEnable(); }

            // An InputField puts its caret first among its siblings: keep the painted back behind it (see LobbyHud)
            foreach (var back in inputBacks)
                if (back && back.transform.GetSiblingIndex() != 0) back.transform.SetAsFirstSibling();

            var next = Pick();
            if (next != mode)
            {
                if (mode == Mode.Game) Close(game);
                mode = next;
                age = 0f;
                Show(lobby, mode == Mode.Lobby);
                Show(game, mode == Mode.Game);
                if (mode == Mode.Game) Close(game);
                if (mode != Mode.Hidden) Current.Snap = 2;
                // Scenes bring their own EventSystem with their HUD, but the chat may come up first
                if (mode != Mode.Hidden && !EventSystem.current)
                    new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            }
            if (mode == Mode.Hidden)
            {
                PointerOver = false;
                return;
            }

            var p = Current;
            float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f);
            age += dt;
            bool ready = chat.Ready;

            p.Field.interactable = ready;
            p.Placeholder.text = !ready ? "Connexion à la discussion..."
                : p.Game ? "Message, Entrée pour envoyer" : "Écris un message...";
            int length = p.Field.text.Length;
            bool near = length >= ChatService.MaxLength - 40;
            p.Counter.text = near ? $"{length}/{ChatService.MaxLength}" : "";
            p.Counter.color = length >= ChatService.MaxLength ? Cinnabar : Faded;
            if (p.Send) SetUsable(p.Send, ready && ChatService.Clean(p.Field.text).Length > 0);

            // Enter outside the field: focus it (opens the game chat). Not on the frame Enter just sent a message
            if (EnterDown && ready && !p.Field.isFocused && !Hud.Typing && p.SubmittedFrame != Time.frameCount)
            {
                if (p.Game) Open(p);
                else Focus(p);
            }

            if (p.Game)
            {
                // Stays open while typed in or pointed at, closes when the player went back to the map
                if (p.Open && !p.Field.isFocused && !p.Hover && !p.Refocus && Time.frameCount > p.OpenedFrame + 2)
                    Close(p);
                float now = Time.unscaledTime;
                float brightest = 0f;
                foreach (var line in p.Lines)
                {
                    float alpha = p.Open ? 1f : 1f - Mathf.Clamp01((now - line.Born - LineLife) / LineFade);
                    line.Text.canvasRenderer.SetAlpha(alpha);
                    brightest = Mathf.Max(brightest, alpha);
                }
                // Closed: a faint backing while recent lines show (bare text gets lost on the bright sand), fading with them
                if (!p.Open) p.Back.color = new Color(1f, 1f, 1f, 0.5f * brightest);
                p.Group.alpha = Mathf.Clamp01(age / 0.4f);
            }
            else
            {
                float k = Mathf.Clamp01((age - IntroDelay) / IntroDuration);
                k = 1f - (1f - k) * (1f - k) * (1f - k);
                p.Group.alpha = k;
                p.Group.blocksRaycasts = k > 0.95f;
                p.Root.anchoredPosition = new Vector2(LobbyX - 90f * (1f - k), -24f);
            }

            PointerOver = p.Hover;
        }

        void LateUpdate()
        {
            if (mode == Mode.Hidden) return;
            var p = Current;
            if (p.Refocus)
            {
                p.Refocus = false;
                Focus(p);
            }
            if (p.Snap > 0)
            {
                p.Snap--;
                LayoutRebuilder.ForceRebuildLayoutImmediate(p.Content);
                p.Scroll.verticalNormalizedPosition = 0f;
            }
        }

        Panel Current => mode == Mode.Game ? game : lobby;
    }
}
