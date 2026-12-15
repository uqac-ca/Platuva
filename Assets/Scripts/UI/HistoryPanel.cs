using Platuva.Buildings;
using Platuva.Core;
using Platuva.Game;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Moves of the game in order (tile, build, eruption, players out), on the right edge under the 2-hex tiles panel.
    // Folds into a small tab (button or H), the choice is remembered. Fed by GameLoop.History: it matches the move log,
    // so a rebuilt board or a player joining late sees the whole game
    public class HistoryPanel : MonoBehaviour
    {
        const string OpenKey = "Platuva.HistoryOpen";
        const KeyCode ToggleKey = KeyCode.H;
        const float Width = 340f;
        const float Height = 380f;
        // Under the 2-hex tiles panel (top right, 64 + 200)
        const float Top = 282f;

        static bool hooked;

        GameLoop game;
        BuildingView view;
        RectTransform canvas, panel, tab, content;
        ScrollRect scroll;
        Text title;
        CanvasGroup group;
        bool open;
        bool built;
        int shown;
        // Scrolled to the newest entry on the next frame, once the layout knows the new height
        bool stickToEnd;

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
            if (FindFirstObjectByType<HistoryPanel>() || !FindFirstObjectByType<GameLoop>()) return;
            new GameObject("HistoryPanel").AddComponent<HistoryPanel>();
        }

        void Awake()
        {
            game = FindFirstObjectByType<GameLoop>();
            view = FindFirstObjectByType<BuildingView>();
            open = PlayerPrefs.GetInt(OpenKey, 1) == 1;
            UiAssets.WhenReady(Build, Build);
        }

        void OnEnable()
        {
            if (!game) return;
            game.HistoryCleared += OnCleared;
            game.MoveRecorded += OnRecorded;
        }

        void OnDisable()
        {
            if (!game) return;
            game.HistoryCleared -= OnCleared;
            game.MoveRecorded -= OnRecorded;
        }

        void Update()
        {
            if (!built) return;
            bool inGame = game && game.Current != GameLoop.Phase.NotStarted;
            group.alpha = inGame ? 1f : 0f;
            group.blocksRaycasts = group.interactable = inGame;
            if (!inGame) return;

            if (Input.GetKeyDown(ToggleKey) && !Hud.Typing && !Hud.InputBlocked) SetOpen(!open);

            if (stickToEnd)
            {
                stickToEnd = false;
                Canvas.ForceUpdateCanvases();
                scroll.verticalNormalizedPosition = 0f;
            }
        }

        void Build()
        {
            if (built) return;
            built = true;
            canvas = UiKit.Canvas("History", 12);
            canvas.SetParent(transform, false);
            group = canvas.gameObject.AddComponent<CanvasGroup>();

            // Folded: a small plaque on the right edge
            tab = UiKit.Node("Tab", canvas);
            tab.anchorMin = tab.anchorMax = tab.pivot = new Vector2(1f, 1f);
            tab.anchoredPosition = new Vector2(-14f, -Top);
            tab.sizeDelta = new Vector2(200f, UiKit.ButtonHeight);
            var tabLayout = tab.gameObject.AddComponent<HorizontalLayoutGroup>();
            tabLayout.childControlWidth = tabLayout.childControlHeight = true;
            tabLayout.childForceExpandWidth = tabLayout.childForceExpandHeight = true;
            UiKit.Button(tab, "Historique  <size=15>(H)</size>", -1f, () => SetOpen(true), out _, 20);

            // Unfolded: plaque, title, fold button, the list
            panel = UiKit.Node("Panel", canvas);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 1f);
            panel.anchoredPosition = new Vector2(-14f, -Top);
            panel.sizeDelta = new Vector2(Width, Height);
            UiKit.Paint(panel, "plaque_no_handles").raycastTarget = true;

            title = UiKit.Label("Title", panel, UiKit.Display, 24, UiKit.Gold, TextAnchor.MiddleLeft, "Historique");
            var tr = title.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0f, 1f);
            tr.anchoredPosition = new Vector2(22f, -14f);
            tr.sizeDelta = new Vector2(-96f, 34f);

            var fold = UiKit.Node("Fold", panel);
            fold.anchorMin = fold.anchorMax = fold.pivot = new Vector2(1f, 1f);
            fold.anchoredPosition = new Vector2(-14f, -10f);
            fold.sizeDelta = new Vector2(52f, 40f);
            var foldLayout = fold.gameObject.AddComponent<HorizontalLayoutGroup>();
            foldLayout.childControlWidth = foldLayout.childControlHeight = true;
            foldLayout.childForceExpandWidth = foldLayout.childForceExpandHeight = true;
            UiKit.Button(fold, "›", -1f, () => SetOpen(false), out _, 26);

            var rule = UiKit.Node("Rule", panel);
            rule.anchorMin = new Vector2(0f, 1f);
            rule.anchorMax = new Vector2(1f, 1f);
            rule.pivot = new Vector2(0.5f, 1f);
            rule.anchoredPosition = new Vector2(0f, -56f);
            rule.sizeDelta = new Vector2(-40f, 2f);
            rule.gameObject.AddComponent<Image>().color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.5f);

            // Scrolling list, newest at the bottom
            var viewport = UiKit.Node("Viewport", panel);
            UiKit.Stretch(viewport, 18f, 16f, 14f, 66f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;

            content = UiKit.Node("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(2, 8, 2, 2);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;

            SetOpen(open);
            // Moves applied before the art was loaded
            if (game) foreach (var record in game.History) Add(record);
            stickToEnd = true;
        }

        void SetOpen(bool value)
        {
            open = value;
            PlayerPrefs.SetInt(OpenKey, open ? 1 : 0);
            if (!built) return;
            panel.gameObject.SetActive(open);
            tab.gameObject.SetActive(!open);
            if (open) stickToEnd = true;
        }

        void OnCleared()
        {
            if (!built) return;
            foreach (Transform child in content) Destroy(child.gameObject);
            shown = 0;
        }

        void OnRecorded(MoveRecord record)
        {
            if (!built) return;
            // Near the end already (or nothing to scroll): follow the new moves, else leave the reader where they are
            bool atEnd = scroll.verticalNormalizedPosition < 0.02f || content.rect.height <= scroll.viewport.rect.height;
            Add(record);
            if (atEnd) stickToEnd = true;
        }

        void Add(MoveRecord record)
        {
            shown++;
            var row = UiKit.Node("Move", content);
            var rowLayout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childControlWidth = rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = false;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childAlignment = TextAnchor.UpperLeft;

            // Player color, like the shields of the frieze
            var dot = UiKit.Node("Player", row).gameObject.AddComponent<Image>();
            dot.color = PlayerColor(record.Player);
            dot.raycastTarget = false;
            UiKit.Size(dot, 12f, 12f, 0f);
            dot.GetComponent<LayoutElement>().minHeight = 12f;

            var text = UiKit.Label("Text", row, UiKit.Body, 17, UiKit.Ink, TextAnchor.UpperLeft, Describe(record));
            UiKit.Size(text, -1f, -1f, 1f);
        }

        string Describe(MoveRecord r)
        {
            string number = $"<color=#a394b3>{shown}.</color>";
            string who = $"<b>{PlayerName(r.Player)}</b>";
            if (r.Type == MoveRecord.Kind.Left) return $"{number} {who} <color=#a394b3>a quitté la partie</color>";

            var line = new System.Text.StringBuilder();
            line.Append(number).Append(' ').Append(who);
            if (r.HasTile)
            {
                line.Append(r.TwoHex ? " pose une tuile 2 hex " : " pose ");
                if (r.TerrainA) line.Append(GreekHud.Named(r.TerrainA));
                if (r.TerrainB) line.Append(" · ").Append(GreekHud.Named(r.TerrainB));
                line.Append($" <color=#a394b3>(niv. {r.Level})</color>");
                if (r.Eruption)
                {
                    line.Append("\n<color=#ff6642><b>Éruption !</b></color>");
                    if (r.HutsCrushed > 0)
                        line.Append($" <color=#ff6642>{r.HutsCrushed} hutte{(r.HutsCrushed > 1 ? "s" : "")} détruite{(r.HutsCrushed > 1 ? "s" : "")}</color>");
                }
            }

            if (r.Type == MoveRecord.Kind.Setup) return line.Append(" <color=#a394b3>(mise en place)</color>").ToString();

            if (r.HasBuild) line.Append("\n").Append(Building(r));
            else if (r.Eliminated) line.Append("\n<color=#ff6642>ne peut plus construire : éliminé</color>");
            return line.ToString();
        }

        static string Building(MoveRecord r)
        {
            const string gold = "#ffc442";
            switch (r.Building)
            {
                case BuildingType.Temple: return $"construit un <color={gold}><b>temple</b></color>";
                case BuildingType.Tower: return $"construit une <color={gold}><b>tour</b></color>";
                default:
                    if (!r.Expand) return $"fonde un village <color={gold}>(1 hutte)</color>";
                    return $"agrandit un village <color={gold}>(+{r.BuildCount} hutte{(r.BuildCount > 1 ? "s" : "")})</color>";
            }
        }

        Color PlayerColor(int player)
        {
            var color = view ? view.PlayerColor(player) : Color.gray;
            // Black would vanish on the dark plaque
            return color.maxColorComponent < 0.2f ? new Color(0.35f, 0.33f, 0.32f) : color;
        }

        string PlayerName(int player)
        {
            var session = game ? game.Session : null;
            return session != null ? session.PlayerName(player) : $"Joueur {player + 1}";
        }
    }
}
