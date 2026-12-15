using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.CameraControl;
using Platuva.Core;
using Platuva.Game;
using Platuva.Map;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // In-game HUD of the Greek civilization (alpha: every player uses it), a painted fresco in a Canvas
    // Top: a Doric frieze, one metope per player (hoplite shield, name, pieces left), a laurel wreath on the player to play
    // Top right : a panel displaying 2-Hex tiles available according to the number of players 
    // Under it: a clepsydra for the turn timer. Bottom center: a stoa, one painted bay per build action.
    // Bottom left: a stele with the turn. Bottom right: a kylix holding the tile to place. End: Nike and the ranking.
    // Built from code when a scene with a GameLoop loads, the art comes from UiAssets (packed content, drawn at 2x).
    // While it is on, the IMGUI panels of GameHUD, TimerHUD, BuildingPlacer and HeatmapView step aside (Hud.CanvasHud).
    public class GreekHud : MonoBehaviour
    {
        // Art is drawn for a 3840x2160 screen, the canvas reference is 1920x1080
        const float ArtPixelsPerUnit = 200f;
        const float FriezeScale = 0.9f;
        const float SteleTop = 190f;   // first line of text, under the owl and her laurel

        // Light text on the dark stone of the panels
        static readonly Color Ink = new Color(0.95f, 0.87f, 0.76f);          // parchment
        static readonly Color Cinnabar = new Color(1.0f, 0.40f, 0.26f);      // ember
        static readonly Color RedOchre = new Color(1.0f, 0.77f, 0.26f);      // gold
        static readonly Color Stucco = new Color(0.97f, 0.93f, 0.85f);
        static readonly Color LightOchre = new Color(1.0f, 0.84f, 0.42f);
        static readonly Color Faded = new Color(0.64f, 0.58f, 0.70f);        // ash lilac
        static readonly Color Night = new Color(0.07f, 0.04f, 0.08f);        // ink on gold
        static readonly string[] GreekRanks = { "Α΄", "Β΄", "Γ΄", "Δ΄" };
        static readonly string[] ActionIcons = { "large_hut", "large_temple", "large_tower" };
        static readonly string[] StockIcons = { "icon_hut", "icon_temple", "icon_tower" };

        // Turns the canvas HUD off, the IMGUI panels come back
        public static bool Enabled = true;
        static bool hooked;

        GameLoop game;
        Settlements settlements;
        BuildingPlacer placer;
        BuildingView view;
        TurnTimer timer;
        HeatmapView heatmap;
        readonly TilePreview preview = new TilePreview();

        Font display, body, bodyBold;
        RectTransform root;
        CanvasGroup shown;

        // Frieze
        RectTransform frieze;
        int friezePlayers = -1;
        readonly List<Metope> metopes = new List<Metope>();

        // Clepsydra
        RectTransform clepsydra;
        Image water, drop, alarm;
        Text clockText;

        // Stoa
        RectTransform stoa;
        readonly List<Bay> bays = new List<Bay>();
        RectTransform hintPlaque;
        Text hintText;
        float stoaShown;

        // Stele
        RectTransform stele;
        Text tilesText, turnName, phaseText, alertText, controlsText;
        Image turnShieldField;
        GameObject devButton;

        // Kylix
        RectTransform kylix;
        
        // 2-Hex tile reserve 
        RectTransform reservePanel;
        int reserveCountShown = -1;
        readonly List<ReserveSlot> reserveSlots = new List<ReserveSlot>();
        readonly List<TilePreview> reservePreviews = new List<TilePreview>();
        Text reserveTitleText;


        // A part of the fresco, for the tutorial frames, null when hidden. French names first, the art names work too:
        // "batiments" (frieze, players and buildings left), "chrono" (clepsydra, turn timer), "actions" (stoa, build buttons),
        // "pioche" (stele, turn and tiles left), "tuile" (kylix, tile to place)
        public RectTransform Part(string name)
        {
            RectTransform part = name switch
            {
                "batiments" or "frieze" => frieze,
                "chrono" or "clepsydra" => clepsydra,
                "actions" or "stoa" => stoa,
                "pioche" or "stele" => stele,
                "tuile" or "kylix" => kylix,
                "reserve" or "speciales" => reservePanel,
                _ => null
            };
            return part && part.gameObject.activeInHierarchy ? part : null;
        }
        RawImage tileImage;
        Text tileText;

        // Height map key
        Text heatText;
        RectTransform heatKey;

        // Departure notice, under the clepsydra
        CanvasGroup toast;
        Text toastText;
        float toastTime = 99f;
        Multiplayer.LobbySession lobbySession;

        // Turn banner
        CanvasGroup banner;
        Image bannerRibbon;
        Text bannerText;
        float bannerTime = 99f;
        int lastTurn = -2;

        // End
        RectTransform ending;
        Image endVeil, endArt, endNike, endHelmet;
        Text endTitle, endSubtitle, endCountdown;
        int endMood = -1;      // 0 victory, 1 defeat
        RectTransform rankingList;
        Button endButton;
        Text endButtonText;
        int rankingShown = -1;

        // End celebration: the panel pops in, golden rays turn behind it, Nike flies down and confetti falls
        // for the winner; the defeated see the helmet slide in. Everything is driven from the time the end showed
        CanvasGroup endGroup;
        RectTransform endPanel, endRays, endConfettiLayer;
        Image endRaysImage;
        Vector2 nikeHome, helmetHome;
        float endShownAt = -1f;
        Image rankingBand, rankingWreath;
        readonly List<Confetto> confetti = new List<Confetto>();
        static Sprite raysSprite;

        class Confetto
        {
            public RectTransform Rect;
            public Image Image;
            public float Fall, Sway, Phase, Spin, Angle;
        }

        // End statistics, on a plaque under the panel
        RectTransform statsPlaque, statsRows;
        CanvasGroup statsGroup;
        float statsHeight;
        int statsShown = -1;
        const float EndPanelLift = 90f;      // the panel moves up to leave room for the statistics

        class Metope
        {
            public RectTransform Root;
            public Image Glow, Wreath, Field, Dim;
            public Text Name, Out;
            public Text[] Counts = new Text[3];
        }

        class Bay
        {
            public RectTransform Root;
            public Image Panel, Chosen, Hover, Icon;
            public Text Label;
            public bool Over;
        }
        
        class ReserveSlot
        {
            public RectTransform Root;
            public RawImage Icon;
            public Image Dim;
            public Outline SelectionOutline;
            public Text Status;
        }
        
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
            if (!Enabled || FindFirstObjectByType<GreekHud>() || !FindFirstObjectByType<GameLoop>()) return;
            // The art loads asynchronously the first time, the HUD appears when it is there.
            // Meanwhile the IMGUI panels stay hidden, they would flash otherwise (they come back if the art cannot load)
            Hud.CanvasHud = true;
            UiAssets.WhenReady(Create, () => Hud.CanvasHud = false);
        }

        static void Create()
        {
            // The scene may have changed while the art was loading
            if (!Enabled || FindFirstObjectByType<GreekHud>() || !FindFirstObjectByType<GameLoop>())
            {
                if (!FindFirstObjectByType<GreekHud>()) Hud.CanvasHud = false;
                return;
            }
            new GameObject("GreekHud").AddComponent<GreekHud>();
        }

        void Awake()
        {
            game = FindFirstObjectByType<GameLoop>();
            settlements = game ? game.Settlements : FindFirstObjectByType<Settlements>();
            placer = FindFirstObjectByType<BuildingPlacer>();
            view = FindFirstObjectByType<BuildingView>();
            timer = FindFirstObjectByType<TurnTimer>();
            heatmap = FindFirstObjectByType<HeatmapView>();

            display = UiAssets.Display;
            body = UiAssets.Body;
            bodyBold = UiAssets.BodyBold;
            if (!body) body = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!display) display = body;
            if (!bodyBold) bodyBold = body;

            if (!EventSystem.current)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.referencePixelsPerUnit = 100f;
            root = (RectTransform)canvasObject.transform;
            // Everything is built switched on: stay invisible until the first Update has picked what to show
            shown = canvasObject.AddComponent<CanvasGroup>();
            shown.alpha = 0f;
            shown.blocksRaycasts = false;

            BuildClepsydra();
            BuildStoa();
            BuildStele();
            BuildKylix();
            BuildReserve();
            BuildHeatKey();
            BuildBanner();
            BuildToast();
            BuildEnding();

            // Online: told as soon as another player is gone from the room (closed the game, lost the connection)
            lobbySession = Multiplayer.LobbySession.Instance;
            if (lobbySession && game && !game.IsLocal) lobbySession.PlayerLeft += OnPlayerLeft;
        }

        void OnEnable() => Hud.CanvasHud = true;
        void OnDisable() => Hud.CanvasHud = false;

        // ---------------------------------------------------------------- building blocks

        // Painted margin (2x pixels) kept around these sprites for their baked drop shadow
        static readonly Dictionary<string, int> Pads = new Dictionary<string, int>
        {
            { "plaque", 18 }, { "plaque_no_handles", 18 }, { "button", 16 }, { "button_hover", 16 }, { "button_pressed", 16 },
            { "stele", 20 }, { "kylix", 20 }, { "clepsydra_tondo", 18 }, { "victory", 28 }, { "nike", 24 },
            { "defeat", 28 }, { "helmet", 24 }
        };

        // Sprites come from the HUD atlas, their 9-slice borders (with the shadow margin) are set in the import settings
        static Sprite Art(string name) => UiAssets.Sprite(name);

        // Rect placed from the top left corner of its parent, in 1080p pixels
        static RectTransform Node(string name, Transform parent, float x, float y, float width, float height)
        {
            var node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            node.SetParent(parent, false);
            node.anchorMin = node.anchorMax = new Vector2(0f, 1f);
            node.pivot = new Vector2(0f, 1f);
            node.anchoredPosition = new Vector2(x, -y);
            node.sizeDelta = new Vector2(width, height);
            return node;
        }

        // Rect anchored to a point of its parent (0..1), pivot at the same point
        static RectTransform Anchored(string name, Transform parent, Vector2 anchor, Vector2 offset, Vector2 size)
        {
            var node = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            node.SetParent(parent, false);
            node.anchorMin = node.anchorMax = anchor;
            node.pivot = anchor;
            node.anchoredPosition = offset;
            node.sizeDelta = size;
            return node;
        }

        Image Picture(string name, Transform parent, string art, float x, float y, float width, float height,
            Image.Type type = Image.Type.Simple, bool blocks = false)
        {
            var image = Paint(Node(name, parent, x, y, width, height), art, type);
            image.raycastTarget = blocks;
            return image;
        }

        // Paints a sprite over a holder rect. Sprites with a baked shadow go on a "Paint" child that overflows
        // the holder by the shadow margin, so the holder keeps the size of the drawn shape for its content.
        Image Paint(RectTransform holder, string art, Image.Type type = Image.Type.Simple)
        {
            var sprite = Art(art);
            Image image;
            if (!sprite || !Pads.TryGetValue(art, out int pad))
            {
                image = holder.gameObject.AddComponent<Image>();
            }
            else
            {
                var paint = new GameObject("Paint", typeof(RectTransform)).GetComponent<RectTransform>();
                paint.SetParent(holder, false);
                paint.SetAsFirstSibling();
                paint.anchorMin = Vector2.zero;
                paint.anchorMax = Vector2.one;
                Vector2 outset;
                if (type == Image.Type.Simple)
                {
                    var size = holder.sizeDelta;
                    outset = new Vector2(pad * size.x / (sprite.rect.width - 2f * pad), pad * size.y / (sprite.rect.height - 2f * pad));
                }
                else
                {
                    outset = Vector2.one * pad * 100f / ArtPixelsPerUnit;   // sliced borders are drawn at 100 / 200 scale
                }
                paint.offsetMin = -outset;
                paint.offsetMax = outset;
                image = paint.gameObject.AddComponent<Image>();
            }
            image.sprite = sprite;
            image.type = type;
            image.raycastTarget = false;
            return image;
        }

        // The rect that holds the content of a picture (its own rect, or its parent for shadowed art)
        static RectTransform Holder(Image image) =>
            (RectTransform)(image.name == "Paint" ? image.transform.parent : image.transform);

        Text Label(string name, Transform parent, Font font, int size, Color color, TextAnchor align,
            float x, float y, float width, float height, bool shadow = false)
        {
            var text = Node(name, parent, x, y, width, height).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 0.92f;
            text.raycastTarget = false;
            if (shadow)
            {
                var effect = text.gameObject.AddComponent<Shadow>();
                effect.effectColor = new Color(0.1f, 0.05f, 0.02f, 0.85f);
                effect.effectDistance = new Vector2(1.5f, -1.5f);
            }
            return text;
        }

        // Painted hoplite shield, returns the field to tint with SetShieldColor
        Image Shield(Transform parent, float centerX, float centerY, float size)
        {
            var shield = Node("Shield", parent, centerX - size * 0.5f, centerY - size * 0.5f, size, size);
            var field = Picture("Field", shield, "shield_field", 0, 0, size, size);
            Picture("Rim", shield, "shield_rim", 0, 0, size, size);
            Picture("Owl", shield, "shield_owl", 0, 0, size, size);
            Picture("Shine", shield, "shield_shine", 0, 0, size, size);
            return field;
        }

        // Same, plus the player's mythology symbol on the shield when the colour blind icons are on (accessibility)
        void SetShieldColor(Image field, Color color, int player)
        {
            SetShieldColor(field, color);
            var shield = (RectTransform)field.transform.parent;
            var mark = shield.Find("Myth");
            var icon = GameSettings.ColorblindIcons ? ColorblindMarkers.MythologyIcon(player) : null;
            if (!icon)
            {
                if (mark) mark.gameObject.SetActive(false);
                return;
            }
            if (!mark)
            {
                float size = shield.rect.width * 0.62f;
                var image = Node("Myth", shield, shield.rect.width - size * 0.75f, shield.rect.height - size * 0.75f, size, size)
                    .gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                mark = image.transform;
            }
            mark.gameObject.SetActive(true);
            var markImage = mark.GetComponent<Image>();
            if (markImage.sprite != icon) markImage.sprite = icon;
        }

        // Player color on the shield field, the owl turns light on dark fields
        void SetShieldColor(Image field, Color color)
        {
            color = ShieldColor(color);
            if (field.color == color) return;
            field.color = color;
            var owl = field.transform.parent.Find("Owl");
            if (!owl) return;
            float luminance = color.r * 0.3f + color.g * 0.59f + color.b * 0.11f;
            owl.GetComponent<Image>().sprite = Art(luminance < 0.35f ? "shield_owl_light" : "shield_owl");
        }

        Button PaintedButton(Transform parent, float x, float y, float width, float height, out Text label)
        {
            var image = Picture("Button", parent, "button", x, y, width, height, Image.Type.Sliced, true);
            var holder = Holder(image);
            var button = holder.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.transition = Selectable.Transition.SpriteSwap;
            button.spriteState = new SpriteState
            {
                highlightedSprite = Art("button_hover"),
                pressedSprite = Art("button_pressed"),
                selectedSprite = Art("button")
            };
            label = Label("Text", holder, display, 18, Ink, TextAnchor.MiddleCenter, 0, 0, width, height);
            return button;
        }

        Color PlayerColor(int player) => view ? view.PlayerColor(player) : Color.gray;

        string PlayerName(int player)
        {
            var session = game ? game.Session : null;
            return session != null ? session.PlayerName(player) : $"Joueur {player + 1}";
        }

        // Shield fields stay readable: black is painted as dark grey, white as warm white
        static Color ShieldColor(Color color)
        {
            if (color.maxColorComponent < 0.2f) return new Color(0.2f, 0.18f, 0.17f);
            return color;
        }

        // ---------------------------------------------------------------- frieze of the players

        void BuildFrieze(int players)
        {
            if (frieze) Destroy(frieze.gameObject);
            metopes.Clear();
            friezePlayers = players;
            if (players <= 0) return;

            const float metope = 208f, triglyph = 40f, end = 60f, volute = 118f, top = 30f, cornice = 29f, band = 88f, architrave = 25f;
            float width = end * 2f + (players + 1) * triglyph + players * metope;
            float height = top + cornice + band + architrave;

            frieze = Anchored("Frieze", root, new Vector2(0.5f, 1f), new Vector2(0f, -6f), new Vector2(width, height));
            frieze.localScale = Vector3.one * FriezeScale;
            var block = frieze.gameObject.AddComponent<Image>();
            block.color = Color.clear;
            block.raycastTarget = true;

            Picture("Cornice", frieze, "frieze_cornice", end - 12f, top, width - 2f * end + 24f, cornice, Image.Type.Tiled);
            Picture("Architrave", frieze, "frieze_architrave", end - 12f, top + cornice + band, width - 2f * end + 24f, architrave, Image.Type.Tiled);
            Picture("AcroterionL", frieze, "frieze_acroterion", end - 36f, top - 34, 62, 62);
            Picture("AcroterionR", frieze, "frieze_acroterion", width - end - 26f, top - 34, 62, 62);

            // Big Ionic volutes close the frieze, curling outwards
            float y = top + cornice;
            float x = 0f;
            Picture("EndL", frieze, "frieze_end", end, y - 6f, end, volute).rectTransform.localScale = new Vector3(-1f, 1f, 1f);
            x += end;
            for (int i = 0; i <= players; i++)
            {
                Picture("Triglyph", frieze, "frieze_triglyph", x, y, triglyph, band);
                Picture("Guttae", frieze, "frieze_guttae", x, y + band, triglyph, 9);
                x += triglyph;
                if (i == players) break;
                metopes.Add(BuildMetope(frieze, x, y, metope, band));
                x += metope;
            }
            Picture("EndR", frieze, "frieze_end", x, y - 6f, end, volute);
        }

        Metope BuildMetope(Transform parent, float x, float y, float width, float height)
        {
            var m = new Metope { Root = Node("Metope", parent, x, y, width, height) };
            m.Root.pivot = new Vector2(0.5f, 0.5f);       // the active metope swells from its center
            m.Root.anchoredPosition = new Vector2(x + width * 0.5f, -(y + height * 0.5f));
            Picture("Panel", m.Root, "frieze_metope", 0, 0, width, height);
            m.Glow = Picture("Glow", m.Root, "frieze_metope_glow", 0, 0, width, height);
            m.Wreath = Picture("Wreath", m.Root, "laurel_wreath", 40 - 50, 45 - 50, 100, 100);
            m.Field = Shield(m.Root, 40, 45, 58);
            m.Name = Label("Name", m.Root, display, 17, Ink, TextAnchor.MiddleLeft, 86, 10, width - 92, 26);
            m.Name.resizeTextForBestFit = true;
            m.Name.resizeTextMinSize = 11;
            m.Name.resizeTextMaxSize = 17;
            m.Name.horizontalOverflow = HorizontalWrapMode.Wrap;
            m.Name.verticalOverflow = VerticalWrapMode.Truncate;
            for (int k = 0; k < 3; k++)
            {
                float gx = 82 + k * 41;
                Picture("Icon", m.Root, StockIcons[k], gx, 45, 20, 20);
                m.Counts[k] = Label("Count", m.Root, bodyBold, 17, Ink, TextAnchor.MiddleLeft, gx + 21, 42, 22, 26);
            }
            m.Dim = Picture("Out", m.Root, "frieze_metope", 0, 0, width, height);
            m.Dim.color = new Color(1f, 1f, 1f, 0.72f);
            m.Out = Label("OutText", m.Root, display, 15, Cinnabar, TextAnchor.MiddleCenter, 78, 62, width - 86, 22);
            m.Out.text = "éliminé";
            return m;
        }

        void UpdateFrieze(float dt)
        {
            int players = settlements ? settlements.PlayerCount : 0;
            if (players != friezePlayers) BuildFrieze(players);
            if (!frieze) return;

            bool playing = game && game.Current != GameLoop.Phase.NotStarted && game.Current != GameLoop.Phase.Over;
            int turn = game ? game.TurnPlayer : -1;
            for (int i = 0; i < metopes.Count; i++)
            {
                var m = metopes[i];
                var stock = settlements.Stocks[i];
                m.Name.text = PlayerName(i);
                SetShieldColor(m.Field, PlayerColor(i), i);
                m.Counts[0].text = stock.Huts.ToString();
                m.Counts[1].text = stock.Temples.ToString();
                m.Counts[2].text = stock.Towers.ToString();
                // Gone from the room: greyed at once, the log makes it final (eliminated, buildings kept) a bit later
                bool gone = game && (game.HasLeft(i) || (game.Session is LobbyTurnSession online && online.InGame && !online.IsPresent(i)));
                if (gone) SetShieldColor(m.Field, Color.gray);
                m.Dim.enabled = m.Out.enabled = stock.Eliminated || gone;
                m.Dim.color = new Color(1f, 1f, 1f, gone ? 0.85f : 0.72f);
                m.Out.text = gone ? "déconnecté" : "éliminé";

                // During the game the wreath crowns the player to play, at the end it crowns the winner
                bool active = playing ? i == turn : game && game.Current == GameLoop.Phase.Over && i == game.Winner;
                float glow = active ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 2.4f) : 0f;
                m.Glow.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(m.Glow.color.a, glow, dt * 3f));
                m.Wreath.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(m.Wreath.color.a, active ? 1f : 0f, dt * 3f));
                m.Wreath.rectTransform.localScale = Vector3.one * (0.92f + 0.08f * m.Wreath.color.a);
                m.Root.localScale = Vector3.one * (1f + 0.08f * m.Wreath.color.a);
                if (active && m.Root.GetSiblingIndex() != m.Root.parent.childCount - 1) m.Root.SetAsLastSibling();
            }
        }

        // ---------------------------------------------------------------- clepsydra (turn timer)

        // Where the clepsydra sits when nothing else takes the top right corner
        static readonly Vector2 ClepsydraCorner = new Vector2(-28f, -22f);

        void BuildClepsydra()
        {
            // Top right corner, clear of the frieze and of the board
            clepsydra = Anchored("Clepsydra", root, new Vector2(1f, 1f), ClepsydraCorner, new Vector2(150f, 196f));
            Picture("Tondo", clepsydra, "clepsydra_tondo", 0, 0, 150, 150, Image.Type.Simple, true);
            alarm = Picture("Alarm", clepsydra, "clepsydra_alarm", -6, -6, 162, 162);
            Picture("Hollow", clepsydra, "clepsydra_hollow", 35, 22, 80, 96);
            water = Picture("Water", clepsydra, "clepsydra_water", 35, 22, 80, 96);
            water.type = Image.Type.Filled;
            water.fillMethod = Image.FillMethod.Vertical;
            water.fillOrigin = (int)Image.OriginVertical.Bottom;
            Picture("Vessel", clepsydra, "clepsydra_vessel", 35, 22, 80, 96);
            drop = Picture("Drop", clepsydra, "clepsydra_drop", 71, 114, 8, 12);
            var plaque = Picture("Plaque", clepsydra, "plaque_no_handles", 19, 140, 112, 44, Image.Type.Sliced, true);
            clockText = Label("Time", Holder(plaque), display, 26, Ink, TextAnchor.MiddleCenter, 0, 0, 112, 44);
        }

        void UpdateClepsydra()
        {
            bool running = timer && timer.Running;
            clepsydra.gameObject.SetActive(running);
            if (!running) return;

            // The special tiles plaque takes the top right corner: the clepsydra then sits between the frieze
            // (players and buildings left) and that plaque, centered in the gap, shrunk if the gap is narrow
            if (reservePanel && reservePanel.gameObject.activeSelf)
            {
                const float margin = 10f;
                float width = clepsydra.sizeDelta.x;
                // Distances measured from the right edge of the screen
                float plaqueLeft = -reservePanel.anchoredPosition.x + reservePanel.sizeDelta.x;
                float friezeRight = frieze && frieze.gameObject.activeSelf
                    ? root.rect.width * 0.5f - frieze.sizeDelta.x * frieze.localScale.x * 0.5f
                    : plaqueLeft + width + 2f * margin;
                float gap = Mathf.Max(0f, friezeRight - plaqueLeft - 2f * margin);
                float scale = Mathf.Clamp(gap / width, 0.6f, 1f);
                float center = (plaqueLeft + friezeRight) * 0.5f;
                clepsydra.localScale = Vector3.one * scale;
                clepsydra.anchoredPosition = new Vector2(-(center - width * scale * 0.5f), reservePanel.anchoredPosition.y);
            }
            else
            {
                clepsydra.localScale = Vector3.one;
                clepsydra.anchoredPosition = ClepsydraCorner;
            }

            float fill = timer.Total > 0f ? Mathf.Clamp01(timer.Remaining / timer.Total) : 0f;
            // The water shape covers 17% to 78% of the vessel picture height
            water.fillAmount = Mathf.Lerp(water.fillAmount, 0.17f + 0.61f * fill, 0.2f);
            int whole = Mathf.CeilToInt(timer.Remaining);
            clockText.text = $"{whole / 60}:{whole % 60:00}";

            bool warning = timer.InWarning;
            float pulse = Mathf.PingPong(Time.unscaledTime * 2f, 1f);
            alarm.color = new Color(1f, 1f, 1f, warning ? 0.35f + 0.65f * pulse : 0f);
            clockText.color = warning ? Color.Lerp(Cinnabar, Ink, pulse * 0.6f) : Ink;

            // A drop falls from the spout, faster when time runs out
            float period = warning ? 0.45f : 0.9f;
            float t = Mathf.Repeat(Time.unscaledTime, period) / period;
            var rect = drop.rectTransform;
            rect.anchoredPosition = new Vector2(71f, -(114f + 16f * t * t));
            drop.color = new Color(1f, 1f, 1f, fill > 0f ? 1f - t : 0f);
        }

        // ---------------------------------------------------------------- stoa (build actions)

        void BuildStoa()
        {
            const float width = 560f, stylobate = 26f, column = 170f, entablature = 66f;
            stoa = Anchored("Stoa", root, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(width, stylobate + column + entablature));
            float h = stylobate + column + entablature;
            var block = stoa.gameObject.AddComponent<Image>();
            block.color = Color.clear;
            block.raycastTarget = true;

            int actions = BuildingPlacer.ActionTotal;
            for (int i = 0; i < actions; i++)
            {
                float center = 128f + i * 152f;
                var bay = new Bay { Root = Node("Bay", stoa, center - 58f, h - stylobate - 15f - 131f, 116f, 131f) };
                bay.Panel = Picture("Panel", bay.Root, "stoa_bay", 0, 0, 116, 131, Image.Type.Simple, true);
                bay.Hover = Picture("Hover", bay.Root, "stoa_bay_hover", 0, 0, 116, 131);
                bay.Icon = Picture("Icon", bay.Root, ActionIcons[Mathf.Min(i, ActionIcons.Length - 1)], 22, 18, 72, 72);
                bay.Chosen = Picture("Chosen", bay.Root, "stoa_bay_chosen", 0, 0, 116, 131);
                bay.Label = Label("Label", bay.Root, display, 15, Ink, TextAnchor.MiddleCenter, 6, 100, 104, 26);
                var key = Picture("Key", bay.Root, "stoa_keystone", 47, -5, 22, 22);   // keystone of the arch
                Label("Number", key.transform, display, 13, Night, TextAnchor.MiddleCenter, 0, 0, 22, 22).text = (i + 1).ToString();

                int action = i;
                var button = bay.Panel.gameObject.AddComponent<Button>();
                button.targetGraphic = bay.Panel;
                button.transition = Selectable.Transition.None;
                button.onClick.AddListener(() => { if (placer && placer.Active) placer.SelectAction(action); });
                var hover = bay.Panel.gameObject.AddComponent<PointerHover>();
                var current = bay;
                hover.Changed += over => current.Over = over;
                bays.Add(bay);
            }
            for (int i = 0; i <= actions; i++)
                Picture("Column", stoa, "stoa_column", 52f + i * 152f - 28f, h - stylobate - column, 56, column);
            Picture("Entablature", stoa, "stoa_entablature", 0, 0, width, entablature, Image.Type.Tiled);
            Picture("Stylobate", stoa, "stoa_stylobate", -20, h - stylobate, width + 40, stylobate, Image.Type.Tiled);

            hintPlaque = Anchored("Hint", root, new Vector2(0.5f, 0f), new Vector2(0f, h + 4f), new Vector2(720f, 84f));
            Paint(hintPlaque, "plaque", Image.Type.Sliced);
            hintText = Label("Text", hintPlaque, body, 16, Ink, TextAnchor.MiddleCenter, 62, 10, 596, 64);
        }

        void UpdateStoa(float dt)
        {
            bool building = placer && placer.Active && settlements && settlements.Winner < 0;
            stoaShown = Mathf.MoveTowards(stoaShown, building ? 1f : 0f, dt * 3.5f);
            float eased = 1f - (1f - stoaShown) * (1f - stoaShown);
            stoa.anchoredPosition = new Vector2(0f, -280f * (1f - eased));
            stoa.gameObject.SetActive(stoaShown > 0.001f);

            bool myTile = game && game.Current == GameLoop.Phase.Tile && game.Session != null && game.Session.IsMyTurn;
            hintPlaque.gameObject.SetActive(building || myTile);
            hintPlaque.anchoredPosition = new Vector2(0f, building ? 266f * eased + 4f : 12f);
            if (myTile && !building)
                hintText.text = $"<b>Pose ta tuile</b>\nClic gauche : poser  ·  R / clic droit : tourner la tuile  ·  {KeyBindings.TurnLabel} : tourner la vue\nC : changer le type de tuile ";
            if (!building || !stoa.gameObject.activeSelf) return;

            int selected = placer.SelectedAction;
            hintText.text = BuildingPlacer.ActionHint(selected);
            var stock = settlements.Stocks[placer.Player];
            for (int i = 0; i < bays.Count; i++)
            {
                var bay = bays[i];
                var type = BuildingPlacer.ActionType(i);
                int left = stock.Left(type);
                bay.Label.text = $"{BuildingPlacer.ActionName(i)}  <color=#ffc53d>{left}</color>";
                bool chosen = i == selected;
                bay.Chosen.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(bay.Chosen.color.a, chosen ? 1f : 0f, dt * 6f));
                bay.Hover.color = new Color(1f, 1f, 1f, Mathf.MoveTowards(bay.Hover.color.a, bay.Over && !chosen ? 1f : 0f, dt * 8f));
                float lift = chosen ? 6f : bay.Over ? 2f : 0f;
                var pos = bay.Root.anchoredPosition;
                bay.Root.anchoredPosition = new Vector2(pos.x, Mathf.Lerp(pos.y, -(262f - 26f - 15f - 131f) + lift, 0.25f));
                var tint = left > 0 ? Color.white : new Color(0.55f, 0.55f, 0.55f);
                bay.Panel.color = bay.Icon.color = tint;
            }
        }

        // ---------------------------------------------------------------- stele (turn)

        void BuildStele()
        {
            // The owl of Athena perches on top of the stele, the text starts below her laurel
            stele = Anchored("Stele", root, Vector2.zero, new Vector2(14f, 8f), new Vector2(260f, 458f));
            Paint(stele, "stele", Image.Type.Sliced).raycastTarget = true;
            const float t = SteleTop;

            Label("TilesTitle", stele, display, 14, RedOchre, TextAnchor.MiddleCenter, 20, t, 220, 20).text = "Tuiles restantes";
            Picture("TileIcon", stele, "icon_tile", 70, t + 22, 38, 38);
            tilesText = Label("Tiles", stele, display, 40, Ink, TextAnchor.MiddleLeft, 114, t + 16, 100, 48);
            var line = Node("Line", stele, 40, t + 72, 180, 2).gameObject.AddComponent<Image>();
            line.color = new Color(Cinnabar.r, Cinnabar.g, Cinnabar.b, 0.8f);
            line.raycastTarget = false;

            turnShieldField = Shield(stele, 44, t + 98, 30);
            turnName = Label("Name", stele, display, 18, Ink, TextAnchor.MiddleLeft, 66, t + 85, 170, 28);
            turnName.resizeTextForBestFit = true;
            turnName.resizeTextMinSize = 12;
            turnName.resizeTextMaxSize = 18;
            phaseText = Label("Phase", stele, body, 18, Ink, TextAnchor.UpperCenter, 24, t + 116, 212, 44);
            alertText = Label("Alert", stele, bodyBold, 15, Cinnabar, TextAnchor.UpperCenter, 24, t + 158, 212, 38);
            controlsText = Label("Controls", stele, body, 13, Faded, TextAnchor.LowerCenter, 18, t + 194, 224, 38);

            var button = PaintedButton(root, 0, 0, 200, 42, out var label);
            label.text = "Quitter le test";
            label.fontSize = 15;
            button.onClick.AddListener(SceneFlow.GoMainMenu);
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.zero;
            rect.anchoredPosition = new Vector2(44f, 476f);
            devButton = button.gameObject;
        }

        void UpdateStele()
        {
            bool waitingOnline = !game || (!game.IsLocal && game.Current == GameLoop.Phase.NotStarted && string.IsNullOrEmpty(game.Problem));
            bool show = !waitingOnline && game.Current != GameLoop.Phase.Over;
            stele.gameObject.SetActive(show);
            devButton.SetActive(show && SceneFlow.LocalTest && !SceneFlow.Tutorial);
            if (!show) return;

            tilesText.text = game.TilesLeft.ToString();
            int player = game.TurnPlayer;
            var session = game.Session;
            bool mine = session != null && session.IsMyTurn;
            turnName.text = player >= 0 ? PlayerName(player) : "";
            SetShieldColor(turnShieldField, PlayerColor(player), player);

            string phase = "";
            switch (game.Current)
            {
                case GameLoop.Phase.NotStarted: phase = game.IsLocal ? "Les dieux façonnent l'île..." : "Crée ou rejoins une partie"; break;
                case GameLoop.Phase.Waiting: phase = mine ? "À toi de jouer" : $"En attente de {PlayerName(player)}..."; break;
                case GameLoop.Phase.Tile: phase = mine ? "Pose ta tuile" : $"{PlayerName(player)} pose une tuile"; break;
                case GameLoop.Phase.Build: phase = mine ? "Construis" : $"{PlayerName(player)} construit"; break;
                case GameLoop.Phase.Sending: phase = "Envoi du coup..."; break;
            }
            phaseText.text = phase;

            string alert = !game.IsLocal && lobbySession && lobbySession.Reconnecting ? "Connexion perdue, reconnexion..."
                : !string.IsNullOrEmpty(game.Problem) ? game.Problem
                : game.Current == GameLoop.Phase.Tile ? game.TileRefusal
                : game.Current == GameLoop.Phase.Build && placer ? placer.Reason : null;
            alertText.text = alert ?? "";
            controlsText.text = $"{KeyBindings.MoveLabel} / flèches / clic molette : bouger\n{KeyBindings.TurnLabel} : pivoter la vue  ·  molette : zoom";
        }

        // ---------------------------------------------------------------- kylix (tile to place)

        void BuildKylix()
        {
            // Red figure cup, the tile rests in its black tondo
            kylix = Anchored("Kylix", root, new Vector2(1f, 0f), new Vector2(-14f, 10f), new Vector2(320f, 290f));
            var cup = Picture("Cup", kylix, "kylix", 10, 0, 300, 210, Image.Type.Simple, true);
            tileImage = Node("Tile", Holder(cup), 150 - 56, 105 - 56, 112, 112).gameObject.AddComponent<RawImage>();
            tileImage.raycastTarget = false;
            var plaque = Picture("Plaque", kylix, "plaque_no_handles", 30, 204, 260, 82, Image.Type.Sliced, true);
            tileText = Label("Text", Holder(plaque), body, 16, Ink, TextAnchor.MiddleCenter, 14, 6, 232, 70);
        }

        void UpdateKylix()
        {
            Biome volcano = null, terrainA = null, terrainB = null;
            bool has = game && game.TryGetMyTile(out volcano, out terrainA, out terrainB);
            kylix.gameObject.SetActive(has);
            if (!has) return;

            var placerTile = game.TilePlacer;
            int cells = volcano ? 3 : 2;

            Color ca = terrainA ? terrainA.color : Color.grey;
            Color cb = terrainB ? terrainB.color : Color.grey;
            Color c0 = volcano ? volcano.color : ca;
            Color c1 = volcano ? ca : cb ;
            Color c2 = cb; 
            
            tileImage.texture = preview.Get(c0, c1, c2, placerTile.Rotation, cells);
            string land = placerTile.HasHover
                ? $"Se pose au niveau <b>{placerTile.HoverLevel}</b>" + (placerTile.HoverLevel > 1 ? "  <color=#ff6a40>(éruption)</color>" : "")
                : "<i>Survole l'île pour la poser</i>";
            string biomesLine = volcano 
                ? $"{Named(volcano)}  ·  {Named(terrainA)}  ·  {Named(terrainB)}"
                : $"{Named(terrainA)}  ·  {Named(terrainB)}  <i>(2 hex)</i>";
            tileText.text = $"{biomesLine}\n{land}";
        }

        // Biome name in its own color, as bright as it goes
        static readonly Dictionary<string, string> BiomeNames = new Dictionary<string, string>(System.StringComparer.OrdinalIgnoreCase)
        {
            { "Volcano", "Volcan" }, { "Jungle", "Jungle" }, { "Clearing", "Clairière" }, { "Lake", "Lac" }, { "LakeBed", "Lac" },
            { "Rock", "Roche" }, { "Quarry", "Carrière" }, { "Sand", "Sable" }, { "Desert", "Désert" }, { "Forest", "Forêt" },
            { "Meadow", "Prairie" }, { "Grass", "Prairie" }, { "Grassland", "Prairie" }, { "Mountain", "Montagne" }, { "Water", "Eau" }
        };

        internal static string Named(Biome biome)
        {
            string name = BiomeNames.TryGetValue(biome.name, out var french) ? french : biome.name;
            var c = biome.color;
            float k = 0.95f / Mathf.Max(0.01f, c.maxColorComponent);      // brightened to read on the dark stone
            return $"<color=#{ColorUtility.ToHtmlStringRGB(c * k)}><b>{name}</b></color>";
        }

        // ---------------------------------------------------------------- reserve (2-Hex tile to place)
        void BuildReserve()
        {
            // Panel anchored top right 
            reservePanel = Anchored("Reserve2Hex", root, new Vector2(1f, 1f), new Vector2(-14f, -64f), new Vector2(360f, 200f));
            Paint(reservePanel, "plaque_no_handles", Image.Type.Sliced).raycastTarget = true;
            reserveTitleText = Label("Title", reservePanel, display, 16, Ink, TextAnchor.MiddleCenter, 18, 25, 308, 22);
            reserveTitleText.text = "Tuiles spéciales";
        }

        void RebuildReserveSlots(int count)
        {
            reserveCountShown = count;
            foreach (var slot in reserveSlots)
                if (slot.Root) Destroy(slot.Root.gameObject);
            reserveSlots.Clear();

            while (reservePreviews.Count < count) reservePreviews.Add(new TilePreview());

            float previewSize = 72f;
            float gapX = 14f;
            float gapY = 12f;
            float headerH = 54f;
            float padX = 24f;
            float padY = 18f;

            float labelH = 18f;
            float cellH = previewSize + labelH;

            int rows = count <= 2 ? 1 : 2;
            float totalW = Mathf.Max(260f, 2* previewSize + gapX + 2f * padX);
            float panelH = headerH + rows * cellH + Mathf.Max(0, rows - 1) * gapY + padY;
            reservePanel.sizeDelta = new Vector2(totalW, panelH);

            // Title and 2-Hex tiles centered
            if (reserveTitleText) reserveTitleText.rectTransform.sizeDelta = new Vector2(totalW - 32f, 22f);
            
            for (int i = 0; i < count; i++)
            {
                float x, y;

                if (count == 2)
                { // 2 tiles : centered on the same line
                    float rowW = 2f * previewSize + gapX;
                    float startX = (totalW - rowW) * 0.5f;
                    x = startX + i * (previewSize + gapX);
                    y = headerH;
                }
                else if (count == 3)
                { // 3 tiles : 2 at the top , third centered at the bottom
                    if (i < 2)
                    {
                        float rowW = 2f * previewSize + gapX;
                        float startX = (totalW - rowW) * 0.5f;
                        x =  startX + i * (previewSize + gapX);
                        y = headerH;
                    }
                    else
                    {
                        x = (totalW - previewSize) * 0.5f;
                        y = headerH + cellH + gapY;
                    }
                }
                else
                { // 4 tiles : placement like on a die (2*2)
                    int col = i % 2;
                    int row = i / 2;
                    float rowW = 2f * previewSize + gapX;
                    float startX = (totalW - rowW) * 0.5f;
                    x = startX + col * (previewSize + gapX);
                    y = headerH + row *(cellH + gapY);
                    
                }

                var slot = new ReserveSlot { Root = Node($"Slot{i}", reservePanel, x, y, previewSize, previewSize)};
                slot.Icon = Node("Preview", slot.Root, 0, 0, previewSize, previewSize).gameObject.AddComponent<RawImage>();
                slot.Icon.raycastTarget = true;
                slot.SelectionOutline = slot.Icon.gameObject.AddComponent<Outline>();
                slot.SelectionOutline.effectColor = Color.white;
                slot.SelectionOutline.effectDistance = new Vector2(3f, -3f);
                slot.SelectionOutline.enabled = false;
                slot.Dim = Node("Dim", slot.Root, 0, 0, previewSize, previewSize).gameObject.AddComponent<Image>();
                slot.Dim.color = new Color(0.1f, 0.08f, 0.07f, 0.65f);
                slot.Dim.raycastTarget = false;
                slot.Dim.enabled = false;
                slot.Status = Label("Status", slot.Root, body, 13, Ink, TextAnchor.MiddleCenter, -gapX * 0.5f,
                    previewSize + 1f, previewSize + gapX, labelH);
                
                int slotIndex = i;
                var btn = slot.Icon.gameObject.AddComponent<Button>();
                btn.targetGraphic = slot.Icon;
                btn.transition = Selectable.Transition.None;
                btn.onClick.AddListener(() => OnReserveSlotClicked(slotIndex));
                
                reserveSlots.Add(slot);
            }
        }
        
        void CycleTileWithC()
        {
            if (!game || game.Current != GameLoop.Phase.Tile || game.Session == null || !game.Session.IsMyTurn) return;
            if(!game.CanCurrentPlayerUseReserve || game.Reserve == null ) return;
            
            int count = game.Reserve.Count;
            if (count <= 0) return;
            
            // if 3-Hex tile, taking the first 2-Hex tile available 
            // if 2-hex tile, taking the next one available then comeback to the 3-hex tile drawn
            int start = game.UsingReserveTile ? game.SelectedReserveIndex + 1 : 0;
            for(int i = start; i < count; i++)
            {
                if (game.Reserve.IsAvailable(i))
                {
                    game.SelectedReserveTile(i);
                    return;
                }
            }
            if(game.UsingReserveTile)
            {
                game.UseDrawnTile();
            }
        }
        
        void OnReserveSlotClicked(int index)
        {
            if (!game || game.Current != GameLoop.Phase.Tile || game.Session == null || !game.Session.IsMyTurn) return;
            if (!game.CanCurrentPlayerUseReserve || game.Reserve == null) return;

            if (game.UsingReserveTile && game.SelectedReserveIndex == index)
            {
                game.UseDrawnTile();
                return;
            }

            if (game.Reserve.IsAvailable(index))
            {
                game.SelectedReserveTile(index);
            }
        }

        void UpdateReserve()
        {
            if (game && game.Reserve != null && game.Biomes != null
                && game.Current != GameLoop.Phase.NotStarted && game.Current != GameLoop.Phase.Over)
            {
                reservePanel.anchoredPosition = new Vector2(-14f, -12f);
                reservePanel.gameObject.SetActive(true);
            }
            else
            {
                reservePanel.gameObject.SetActive(false);
                return;
            }

            bool CanPickNow = game.Current == GameLoop.Phase.Tile
                              && game.Session != null && game.Session.IsMyTurn
                              && game.CanCurrentPlayerUseReserve
                              && !Hud.InputBlocked;
            
            if (CanPickNow && Input.GetKeyDown(KeyCode.C) && !Hud.Typing) CycleTileWithC();

            var reserve = game.Reserve;
            int count = reserve.Count;
            if (count != reserveCountShown) RebuildReserveSlots(count);

            bool usingReserve = game.UsingReserveTile;
            int rot = game.TilePlacer ? game.TilePlacer.Rotation : 0;
            
            int turnPlayer = game.TurnPlayer;
            bool turnPlayerCanUse = turnPlayer >= 0 && reserve.CanPlayerUse(turnPlayer);
            
            for (int i = 0; i < reserveSlots.Count; i++)
            {
                var slot = reserveSlots[i];
                if (!reserve.TryGet(i, out var entry))
                {
                    slot.Root.gameObject.SetActive(false);
                    continue;
                }
                slot.Root.gameObject.SetActive(true);

                bool available = reserve.IsAvailable(i);
                bool canUse = game.CanCurrentPlayerUseReserve;
                bool selected = canUse && usingReserve && game.SelectedReserveIndex == i;

                var biomeA = game.Biomes[entry.TerrainA];
                var biomeB = game.Biomes[entry.TerrainB];
                Color colA = biomeA ? biomeA.color : Color.black;
                Color colB = biomeB ? biomeB.color : Color.black;

                slot.Icon.texture = reservePreviews[i].Get(colA, colB, colB, rot, cellCount: 2);
                slot.Dim.enabled = !available || !canUse;
                slot.Icon.color = selected ? new Color(0.8f, 1f, 0.85f, 1f) : Color.white;
                
                if (slot.SelectionOutline) slot.SelectionOutline.enabled = selected;
                
                if (slot.Status)
                {
                    bool playable = available && turnPlayerCanUse;
                    slot.Status.text = turnPlayer < 0 ? "" : playable ? "Disponible" : "Déjà utilisée";
                    slot.Status.color = playable ? LightOchre : Faded;
                }
            }
        }
        
        // ---------------------------------------------------------------- height map key

        void BuildHeatKey()
        {
            heatKey = Anchored("HeightMap", root, new Vector2(0f, 1f), new Vector2(14f, -12f), new Vector2(250f, 44f));
            Paint(heatKey, "plaque_no_handles", Image.Type.Sliced).raycastTarget = true;
            heatText = Label("Text", heatKey, body, 16, Ink, TextAnchor.MiddleCenter, 12, 4, 226, 36);
        }

        void UpdateHeatKey()
        {
            bool show = heatmap && heatmap.isActiveAndEnabled && game && !game.VictoryReached;
            heatKey.gameObject.SetActive(show);
            if (!show) return;
            string key = heatmap.ToggleKey.ToString();
            if (!Tile.Heatmap)
            {
                heatKey.sizeDelta = new Vector2(250f, 44f);
                heatText.rectTransform.sizeDelta = new Vector2(226f, 36f);
                heatText.text = $"<b>{key}</b>  carte des hauteurs";
                return;
            }
            var legend = new System.Text.StringBuilder($"<b>{key}</b>  hauteurs ");
            for (int level = 1; level <= Tile.HeatLevels; level++)
            {
                string name = level == Tile.HeatLevels ? level + "+" : level.ToString();
                legend.Append($"  <color=#{ColorUtility.ToHtmlStringRGB(Tile.HeatColor(level))}><b>{name}</b></color>");
            }
            heatKey.sizeDelta = new Vector2(400f, 44f);
            heatText.rectTransform.sizeDelta = new Vector2(376f, 36f);
            heatText.text = legend.ToString();
        }

        // ---------------------------------------------------------------- turn banner

        void BuildBanner()
        {
            // Curved ribbon with forked ends, dyed in the color of the player whose turn it is; the gold trim stays gold
            var rect = Anchored("Banner", root, new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(540f, 110f));
            bannerRibbon = Paint(rect, "banner_turn");
            Picture("Trim", rect, "banner_turn_gold", 0, 0, 540, 110);
            banner = rect.gameObject.AddComponent<CanvasGroup>();
            banner.blocksRaycasts = false;
            banner.alpha = 0f;
            bannerText = Label("Text", rect, display, 30, Stucco, TextAnchor.MiddleCenter, 90, 38, 360, 50, true);
        }

        void UpdateBanner(float dt)
        {
            if (game && game.Current == GameLoop.Phase.NotStarted) lastTurn = -2;
            if (game && (game.Current == GameLoop.Phase.Waiting || game.Current == GameLoop.Phase.Tile) && game.TurnPlayer != lastTurn)
            {
                lastTurn = game.TurnPlayer;
                bool mine = game.Session != null && game.Session.IsMyTurn;
                bannerText.text = mine ? "À ton tour" : $"Au tour de {PlayerName(lastTurn)}";
                var dye = ShieldColor(PlayerColor(lastTurn));
                bannerRibbon.color = dye;
                bool light = dye.r * 0.3f + dye.g * 0.59f + dye.b * 0.11f > 0.6f;   // dark letters on light ribbons
                bannerText.color = light ? Night : Stucco;
                var shadow = bannerText.GetComponent<Shadow>();
                if (shadow) shadow.enabled = !light;
                bannerTime = 0f;
            }
            bannerTime += dt;
            float a = bannerTime < 0.3f ? bannerTime / 0.3f : bannerTime < 1.6f ? 1f : Mathf.Max(0f, 1f - (bannerTime - 1.6f) / 0.6f);
            banner.alpha = a;
            banner.transform.localScale = Vector3.one * (0.94f + 0.06f * Mathf.Min(1f, bannerTime / 0.3f));
        }

        // ---------------------------------------------------------------- departure notice

        void BuildToast()
        {
            var rect = Anchored("Toast", root, new Vector2(0.5f, 1f), new Vector2(0f, -366f), new Vector2(520f, 46f));
            Paint(rect, "plaque_no_handles", Image.Type.Sliced);
            toast = rect.gameObject.AddComponent<CanvasGroup>();
            toast.blocksRaycasts = false;
            toast.alpha = 0f;
            toastText = Label("Text", rect, bodyBold, 18, Cinnabar, TextAnchor.MiddleCenter, 16, 4, 488, 38);
        }

        void OnPlayerLeft(string playerId, string name)
        {
            if (!game || game.Current == GameLoop.Phase.NotStarted) return;
            toastText.text = $"{name} a quitté la partie";
            toastTime = 0f;
        }

        void UpdateToast(float dt)
        {
            toastTime += dt;
            const float hold = 4f, fade = 0.6f;
            toast.alpha = toastTime < 0.25f ? toastTime / 0.25f
                : toastTime < hold ? 1f
                : Mathf.Max(0f, 1f - (toastTime - hold) / fade);
        }

        // ---------------------------------------------------------------- end of the game

        void BuildEnding()
        {
            ending = Anchored("Ending", root, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1920f, 1080f));
            ending.anchorMin = Vector2.zero;
            ending.anchorMax = Vector2.one;
            ending.sizeDelta = Vector2.zero;
            endVeil = ending.gameObject.AddComponent<Image>();
            endVeil.color = new Color(0.05f, 0.04f, 0.06f, 0.6f);
            endVeil.raycastTarget = true;
            endGroup = ending.gameObject.AddComponent<CanvasGroup>();

            // Golden rays turning slowly behind the victory panel, and the confetti falling around it
            endRays = Anchored("Rays", ending, new Vector2(0.5f, 0.5f), new Vector2(0f, EndPanelLift), new Vector2(2200f, 2200f));
            endRaysImage = endRays.gameObject.AddComponent<Image>();
            endRaysImage.sprite = RaysSprite();
            endRaysImage.raycastTarget = false;
            endRaysImage.color = new Color(LightOchre.r, LightOchre.g, LightOchre.b, 0f);
            endConfettiLayer = Anchored("Confetti", ending, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            endConfettiLayer.anchorMin = Vector2.zero;
            endConfettiLayer.anchorMax = Vector2.one;
            endConfettiLayer.sizeDelta = Vector2.zero;

            // Victory: gold frame, rays and Nike flying out of it. Defeat: cracked verdigris frame, the Styx
            // and a fallen Corinthian helmet sliding out of the frame
            var panel = Anchored("Panel", ending, new Vector2(0.5f, 0.5f), new Vector2(0f, EndPanelLift), new Vector2(800f, 500f));
            endPanel = panel;
            endArt = Paint(panel, "victory");
            endNike = Picture("Nike", panel, "nike", -78f, -118f, 450f, 457f);
            endHelmet = Picture("Helmet", panel, "helmet", -72f, 168f, 410f, 356f);
            CenterPivot(Holder(endHelmet));
            nikeHome = Holder(endNike).anchoredPosition;
            helmetHome = Holder(endHelmet).anchoredPosition;
            endTitle = Label("Title", panel, bodyBold, 58, LightOchre, TextAnchor.MiddleCenter, 400, 52, 340, 70, true);
            CenterPivot(endTitle.rectTransform);     // stamped in from its center
            endSubtitle = Label("Subtitle", panel, display, 24, Stucco, TextAnchor.MiddleCenter, 380, 118, 380, 36, true);
            var tablet = Picture("Tablet", panel, "plaque_no_handles", 390, 158, 360, 220, Image.Type.Sliced);
            rankingList = Node("Ranking", Holder(tablet), 0, 0, 360, 220);
            endButton = PaintedButton(panel, 460, 388, 220, 48, out endButtonText);
            endButton.onClick.AddListener(OnEndButton);
            endCountdown = Label("Countdown", panel, body, 16, Stucco, TextAnchor.MiddleCenter, 400, 438, 340, 26, true);

            // Statistics of the game, filled when the end shows (see BuildStats)
            statsPlaque = Anchored("Stats", ending, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 240f));
            Paint(statsPlaque, "plaque_no_handles", Image.Type.Sliced);
            statsGroup = statsPlaque.gameObject.AddComponent<CanvasGroup>();
        }

        // Soft sunburst drawn once in code: thin rays fading out from the center (white, tinted by the image)
        static Sprite RaysSprite()
        {
            if (raysSprite) return raysSprite;
            const int size = 256, rays = 18;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "EndRays", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half, dy = (y + 0.5f - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = 0f;
                    if (r < 1f)
                    {
                        float ray = Mathf.Pow(0.5f + 0.5f * Mathf.Cos(Mathf.Atan2(dy, dx) * rays), 4f);
                        float fade = Mathf.Pow(1f - r, 0.6f) * Mathf.SmoothStep(0f, 1f, r / 0.12f);
                        float core = 0.35f * Mathf.Pow(1f - r, 2f);
                        alpha = Mathf.Clamp01(ray * fade + core);
                    }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            raysSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
            return raysSprite;
        }

        // Moves the pivot of a top-left placed rect to its center without moving it, so it scales and turns in place
        static void CenterPivot(RectTransform rect)
        {
            var size = rect.sizeDelta;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition += new Vector2(size.x * 0.5f, -size.y * 0.5f);
        }

        static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            t = Mathf.Clamp01(t) - 1f;
            return 1f + c3 * t * t * t + c1 * t * t;
        }

        static float EaseOutCubic(float t)
        {
            t = 1f - Mathf.Clamp01(t);
            return 1f - t * t * t;
        }

        // Player name in his colour, kept readable on the dark plaques (black is shown as light grey)
        string NameTag(int player)
        {
            var c = PlayerColor(player);
            if (c.maxColorComponent < 0.35f) c = new Color(0.78f, 0.76f, 0.74f);
            else c *= 0.95f / Mathf.Max(0.01f, c.maxColorComponent);
            return $"<color=#{ColorUtility.ToHtmlStringRGB(c)}><b>{PlayerName(player)}</b></color>";
        }

        // ---------------------------------------------------------------- end celebration

        void StartCelebration(bool victory, int champion)
        {
            foreach (var piece in confetti)
                if (piece.Rect) Destroy(piece.Rect.gameObject);
            confetti.Clear();
            if (!victory) return;

            var size = ending.rect.size;
            var palette = new[]
            {
                LightOchre, RedOchre, Stucco, new Color(0.47f, 0.66f, 0.32f),
                champion >= 0 ? PlayerColor(champion) : Cinnabar
            };
            for (int i = 0; i < 90; i++)
            {
                bool leaf = i % 3 == 0;      // laurel leaves, the rest are gold flakes
                float w = leaf ? 9f : Random.Range(6f, 10f);
                float h = leaf ? 18f : Random.Range(10f, 16f);
                var rect = Node("Confetto", endConfettiLayer, Random.Range(0f, size.x), -Random.Range(20f, size.y * 0.9f), w, h);
                rect.pivot = new Vector2(0.5f, 0.5f);
                var image = rect.gameObject.AddComponent<Image>();
                image.raycastTarget = false;
                image.color = leaf ? new Color(0.47f, 0.66f, 0.32f) : palette[Random.Range(0, palette.Length)];
                confetti.Add(new Confetto
                {
                    Rect = rect,
                    Image = image,
                    Fall = Random.Range(120f, 240f),
                    Sway = Random.Range(18f, 55f),
                    Phase = Random.Range(0f, Mathf.PI * 2f),
                    Spin = Random.Range(-260f, 260f),
                    Angle = Random.Range(0f, 360f)
                });
            }
        }

        void UpdateCelebration(float t, bool victory)
        {
            float dt = Time.unscaledDeltaTime;

            // Whole screen fades in, the panel pops with a small overshoot
            endGroup.alpha = Mathf.Clamp01(t / 0.35f);
            endPanel.localScale = Vector3.one * Mathf.LerpUnclamped(0.72f, 1f, EaseOutBack(t / 0.55f));

            // Statistics come a moment later, sliding up under the panel
            float statsT = EaseOutCubic((t - 0.55f) / 0.5f);
            statsGroup.alpha = statsT;
            float statsTop = EndPanelLift - 250f - 14f;
            statsPlaque.anchoredPosition = new Vector2(0f, statsTop - statsHeight * 0.5f - 40f * (1f - statsT));

            // Title stamped in, with a short wobble
            float stamp = t - 0.3f;
            endTitle.rectTransform.localScale = stamp < 0f ? Vector3.zero
                : Vector3.one * (1f + 0.4f * Mathf.Exp(-stamp * 6f) * Mathf.Cos(stamp * 16f));

            if (victory)
            {
                // Nike flies down into the frame, then hovers
                float fly = EaseOutCubic((t - 0.15f) / 0.8f);
                Holder(endNike).anchoredPosition = nikeHome + new Vector2(0f, 220f * (1f - fly) + (fly >= 1f ? 6f * Mathf.Sin((t - 0.95f) * 1.7f) : 0f));
                endNike.color = new Color(1f, 1f, 1f, fly);

                float rays = Mathf.Clamp01((t - 0.2f) / 0.8f) * (0.8f + 0.12f * Mathf.Sin(t * 1.8f));
                endRaysImage.color = new Color(LightOchre.r, LightOchre.g, LightOchre.b, rays);
                endRays.localEulerAngles = new Vector3(0f, 0f, -t * 7f);
                endRays.localScale = Vector3.one * (0.9f + 0.05f * Mathf.Sin(t * 1.3f));
            }
            else
            {
                endRaysImage.color = Color.clear;
                // The helmet slides in from below and settles, a bit tilted
                float slide = EaseOutCubic((t - 0.2f) / 0.9f);
                var helmet = Holder(endHelmet);
                helmet.anchoredPosition = helmetHome + new Vector2(0f, -160f * (1f - slide));
                helmet.localEulerAngles = new Vector3(0f, 0f, 14f * (1f - slide));
                endHelmet.color = new Color(1f, 1f, 1f, slide);
            }

            // Winner's line in the ranking: a golden band and a laurel wreath that breathe
            if (rankingBand) rankingBand.color = new Color(LightOchre.r, LightOchre.g, LightOchre.b, 0.16f + 0.1f * Mathf.Sin(t * 3f));
            if (rankingWreath) rankingWreath.rectTransform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(t * 3f));

            // Confetti: rain for the first seconds (pieces going round), then the last ones fall out of the screen
            var size = ending.rect.size;
            bool raining = t < 6f;
            foreach (var piece in confetti)
            {
                if (!piece.Rect) continue;
                var pos = piece.Rect.anchoredPosition;
                pos.y -= piece.Fall * dt;
                pos.x += Mathf.Cos(t * 2.2f + piece.Phase) * piece.Sway * dt;
                if (pos.y < -size.y - 30f)
                {
                    if (!raining)
                    {
                        piece.Rect.gameObject.SetActive(false);
                        continue;
                    }
                    pos = new Vector2(Random.Range(0f, size.x), 20f);
                }
                piece.Rect.anchoredPosition = pos;
                piece.Angle += piece.Spin * dt;
                // Turning on itself (tilt) while it spins: flashes like a real flake
                piece.Rect.localRotation = Quaternion.Euler(Mathf.Sin(t * 3f + piece.Phase) * 60f, 0f, piece.Angle);
            }
        }

        // ---------------------------------------------------------------- end statistics

        // Table of what each player did (tiles, buildings, huts destroyed and lost) and the titles of the game
        void BuildStats(int me)
        {
            if (statsRows) Destroy(statsRows.gameObject);
            var stats = game.Stats;
            var stocks = settlements.Stocks;
            int players = stocks.Count;
            // Each player takes a line of numbers, then a line about his rivals
            const float width = 820f, lineHeight = 30f, rivalHeight = 20f, rowHeight = lineHeight + rivalHeight + 2f;
            const float headerTop = 46f, rowsTop = 86f;
            statsHeight = rowsTop + players * rowHeight + 66f;
            statsPlaque.sizeDelta = new Vector2(width, statsHeight);
            statsRows = Node("Rows", statsPlaque, 0, 0, width, statsHeight);

            Label("Title", statsRows, display, 20, RedOchre, TextAnchor.MiddleCenter, 0, 14, width, 28).text = "Hauts faits de la partie";

            string[] headers = { "Tuiles posées", "Bâtiments construits", "Huttes adverses détruites", "Huttes perdues" };
            float[] columns = { 360f, 485f, 615f, 740f };
            for (int k = 0; k < headers.Length; k++)
                Label("Header", statsRows, body, 14, LightOchre, TextAnchor.MiddleCenter, columns[k] - 62f, headerTop, 124f, 38f).text = headers[k];

            // Same order as the ranking, winner first
            var order = new List<int>(game.Ranking);
            for (int p = 0; p < players; p++)
                if (!order.Contains(p)) order.Add(p);

            for (int row = 0; row < order.Count && row < players; row++)
            {
                int player = order[row];
                float y = rowsTop + row * rowHeight;
                SetShieldColor(Shield(statsRows, 46f, y + lineHeight * 0.5f, 26f), PlayerColor(player), player);
                var name = Label("Name", statsRows, display, 17, stocks[player].Eliminated ? Faded : Ink, TextAnchor.MiddleLeft, 66f, y, 220f, lineHeight);
                name.text = PlayerName(player);
                name.resizeTextForBestFit = true;
                name.resizeTextMinSize = 11;
                name.resizeTextMaxSize = 17;
                int[] values = { stats.Tiles(player), GameResult.BuildingsPlaced(stocks[player]), stats.HutsDestroyed(player), stats.HutsLost(player) };
                for (int k = 0; k < values.Length; k++)
                    Label("Value", statsRows, bodyBold, 18, Ink, TextAnchor.MiddleCenter, columns[k] - 50f, y, 100f, lineHeight).text = values[k].ToString();

                var rivals = Label("Rivals", statsRows, body, 14, Ink, TextAnchor.MiddleLeft, 66f, y + lineHeight, width - 96f, rivalHeight);
                rivals.text = RivalsLine(stats, player, player == me);
                rivals.resizeTextForBestFit = true;
                rivals.resizeTextMinSize = 10;
                rivals.resizeTextMaxSize = 14;
            }

            // Titles: the most destructive and the greatest builder
            var destroyers = GameStats.Best(players, stats.HutsDestroyed);
            var builders = GameStats.Best(players, p => GameResult.BuildingsPlaced(stocks[p]));
            string Names(List<int> list) => string.Join(" et ", list.ConvertAll(NameTag));
            string scourgeTitle = destroyers.Count > 0
                ? $"<b>Fléau des dieux</b> : {Names(destroyers)} ({Plural(stats.HutsDestroyed(destroyers[0]), "hutte adverse détruite", "huttes adverses détruites")})"
                : "<b>Fléau des dieux</b> : personne, aucune hutte adverse détruite";
            string builderTitle = builders.Count > 0
                ? $"<b>Grand bâtisseur</b> : {Names(builders)} ({Plural(GameResult.BuildingsPlaced(stocks[builders[0]]), "bâtiment", "bâtiments")})"
                : "";
            var titles = Label("Titles", statsRows, body, 16, Ink, TextAnchor.MiddleCenter, 24f, rowsTop + players * rowHeight + 6f, width - 48f, 50f);
            titles.text = builderTitle.Length > 0 ? $"{scourgeTitle}\n{builderTitle}" : scourgeTitle;
            titles.resizeTextForBestFit = true;
            titles.resizeTextMinSize = 11;
            titles.resizeTextMaxSize = 16;
        }

        // Who this player crushed the most huts of, and who crushed the most of his ("tu" for the one reading it)
        string RivalsLine(GameStats stats, int player, bool mine)
        {
            string Names(List<int> list) => string.Join(" et ", list.ConvertAll(NameTag));
            string Each(List<int> list) => list.Count > 1 ? " chacun" : "";

            var targets = stats.FavoriteTargets(player);
            string attacked = targets.Count == 0
                ? (mine ? "Tu n'as détruit aucune hutte adverse" : "N'a détruit aucune hutte adverse")
                : (mine ? "Tu as le plus attaqué " : "A le plus attaqué ")
                  + $"{Names(targets)} ({Plural(stats.HutsCrushedBy(player, targets[0]), "hutte détruite", "huttes détruites")}{Each(targets)})";

            var enemies = stats.WorstEnemies(player);
            string suffered = enemies.Count == 0
                ? (mine ? "aucun adversaire n'a détruit tes huttes" : "aucun adversaire n'a détruit ses huttes")
                : (mine ? "tu as été le plus attaqué par " : "a été le plus attaqué par ")
                  + $"{Names(enemies)} ({Plural(stats.HutsCrushedBy(enemies[0], player), "hutte perdue", "huttes perdues")}{Each(enemies)})";

            return $"{attacked}  ·  {suffered}";
        }

        static string Plural(int count, string one, string many) => $"{count} {(count > 1 ? many : one)}";

        static readonly Color DefeatTitle = new Color(0.66f, 0.95f, 0.88f);

        void SetEndMood(bool defeat)
        {
            int mood = defeat ? 1 : 0;
            if (mood == endMood) return;
            endMood = mood;
            endArt.sprite = Art(defeat ? "defeat" : "victory");
            endNike.enabled = !defeat;
            endHelmet.enabled = defeat;
            endTitle.color = defeat ? DefeatTitle : LightOchre;
            endVeil.color = defeat ? new Color(0.02f, 0.05f, 0.07f, 0.7f) : new Color(0.05f, 0.04f, 0.06f, 0.6f);
        }

        void OnEndButton()
        {
            if (!game) return;
            if (game.IsLocal) game.Restart();
            else if (game.IsHost) game.ReturnToLobby();
        }

        void UpdateEnding()
        {
            bool over = game && game.Current == GameLoop.Phase.Over;
            ending.gameObject.SetActive(over);
            if (!over)
            {
                rankingShown = -1;
                statsShown = -1;
                if (endShownAt >= 0f) StartCelebration(false, -1);    // clears the confetti
                endShownAt = -1f;
                return;
            }

            bool hasWinner = game.Winner >= 0;
            int best = hasWinner ? game.Winner : game.Ranking.Count > 0 ? game.Ranking[0] : -1;
            // Out of tiles: the first of the ranking wins too, unless he is tied with the second
            var endStocks = settlements.Stocks;
            bool clearBest = best >= 0 && (hasWinner || game.Ranking.Count < 2
                || !GameResult.Tied(endStocks[game.Ranking[0]], endStocks[game.Ranking[1]]));
            // Online, each player sees his own fate; on a shared screen the winner is celebrated
            int me = game.Session is LobbyTurnSession online ? online.MyPlayer : -1;
            bool defeat = me >= 0 && best >= 0 && me != best;
            SetEndMood(defeat);
            if (endShownAt < 0f)
            {
                endShownAt = Time.unscaledTime;
                StartCelebration(!defeat && clearBest, best);
            }
            if (defeat)
            {
                endTitle.text = "ΗΤΤΑ";
                endSubtitle.text = game.WonByForfeit
                    ? $"{PlayerName(best)} l'emporte par forfait"
                    : $"Les dieux ont choisi {PlayerName(best)}";
            }
            else if (me >= 0 && me == best)
            {
                endTitle.text = "ΝΙΚΗ";
                endSubtitle.text = game.WonByForfeit
                    ? "Victoire par forfait : tes adversaires ont quitté la partie"
                    : "Les dieux t'ont choisi";
            }
            else
            {
                endTitle.text = clearBest ? "ΝΙΚΗ" : "ΤΕΛΟΣ";
                endSubtitle.text = !hasWinner ? (clearBest ? $"Plus aucune tuile : {PlayerName(best)} l'emporte" : "Plus aucune tuile : égalité")
                    : game.WonByForfeit ? $"{PlayerName(game.Winner)} l'emporte par forfait"
                    : $"{PlayerName(game.Winner)} remporte la victoire";
            }

            int signature = game.Ranking.Count * 10 + game.Winner + 1;
            if (signature != rankingShown)
            {
                rankingShown = signature;
                foreach (Transform child in rankingList) Destroy(child.gameObject);
                rankingBand = rankingWreath = null;
                var stocks = settlements.Stocks;
                for (int rank = 0; rank < game.Ranking.Count; rank++)
                {
                    int player = game.Ranking[rank];
                    var stock = stocks[player];
                    float y = 20 + rank * 48;
                    // The winner's line: golden band and laurel wreath around the shield (animated in UpdateCelebration)
                    if (rank == 0 && clearBest)
                    {
                        rankingBand = Node("Band", rankingList, 8, y + 1, 344, 44).gameObject.AddComponent<Image>();
                        rankingBand.raycastTarget = false;
                        rankingWreath = Picture("Wreath", rankingList, "laurel_wreath", 78 - 30, y + 20 - 30, 60, 60);
                        CenterPivot(rankingWreath.rectTransform);
                    }
                    Label("Rank", rankingList, bodyBold, 24, RedOchre, TextAnchor.MiddleLeft, 18, y, 44, 40).text = GreekRanks[Mathf.Min(rank, 3)];
                    SetShieldColor(Shield(rankingList, 78, y + 20, 34), PlayerColor(player), player);
                    var name = Label("Name", rankingList, display, 18, stock.Eliminated ? Faded : Ink, TextAnchor.MiddleLeft, 100, y, 130, 40);
                    name.text = PlayerName(player);
                    name.resizeTextForBestFit = true;
                    name.resizeTextMinSize = 11;
                    name.resizeTextMaxSize = 18;
                    var types = new[] { BuildingType.Temple, BuildingType.Tower, BuildingType.Hut };
                    var icons = new[] { StockIcons[1], StockIcons[2], StockIcons[0] };
                    for (int k = 0; k < 3; k++)
                    {
                        float x = 232 + k * 40;
                        Picture("Icon", rankingList, icons[k], x, y + 9, 22, 22);
                        Label("Count", rankingList, bodyBold, 16, Ink, TextAnchor.MiddleLeft, x + 22, y, 22, 40).text =
                            GameResult.Placed(stock, types[k]).ToString();
                    }
                }
            }

            if (statsShown != signature)
            {
                statsShown = signature;
                BuildStats(me);
            }
            UpdateCelebration(Time.unscaledTime - endShownAt, !defeat && clearBest);

            // The tutorial ends with its own panel, a new game there would restart a plain local game
            if (game.IsLocal && !SceneFlow.Tutorial)
            {
                endButton.gameObject.SetActive(true);
                endButtonText.text = "Nouvelle partie";
                endCountdown.text = "";
            }
            else if (game.IsHost)
            {
                endButton.gameObject.SetActive(true);
                endButtonText.text = "Retour au salon";
                endCountdown.text = $"Retour au salon dans {Mathf.CeilToInt(game.ReturnCountdown)} s";
            }
            else
            {
                endButton.gameObject.SetActive(false);
                endCountdown.text = "Retour au salon dès que l'hôte est prêt...";
            }
        }

        // ---------------------------------------------------------------- frame

        void Update()
        {
            if (!game) return;
            float dt = Time.unscaledDeltaTime;
            bool waitingOnline = !game.IsLocal && game.Current == GameLoop.Phase.NotStarted && string.IsNullOrEmpty(game.Problem);
            root.gameObject.SetActive(!waitingOnline || (settlements && settlements.PlayerCount > 0));

            UpdateFrieze(dt);
            UpdateClepsydra();
            UpdateStoa(dt);
            UpdateStele();
            UpdateKylix();
            UpdateReserve();
            UpdateHeatKey();
            UpdateBanner(dt);
            UpdateToast(dt);
            UpdateEnding();

            shown.alpha = 1f;
            shown.blocksRaycasts = true;
        }

        void OnDestroy()
        {
            if (lobbySession) lobbySession.PlayerLeft -= OnPlayerLeft;
            Hud.CanvasHud = false;
            preview.Dispose();
            foreach (var p in reservePreviews) p.Dispose();
            reservePreviews.Clear();
        }
    }
}
