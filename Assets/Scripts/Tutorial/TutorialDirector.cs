using System.Collections.Generic;
using Platuva.CameraControl;
using Platuva.Core;
using Platuva.Game;
using Platuva.Map;
using Platuva.UI;
using UnityEngine;
using UnityEngine.UI;

namespace Platuva.Tutorial
{
    // Runs the tutorial on top of a local game in the Game scene, nothing to add to the scene:
    // GameLoop calls Attach in Awake when SceneFlow.Tutorial is set (TUTORIEL button of the rules panel)
    // The game is a TutorialSession fed by TutorialScript: the director adds the scripted moves, lets the player play
    // its own turns (the tile can only go where the script wants it, the build is checked when sent), and shows the steps
    public class TutorialDirector : MonoBehaviour
    {
        const float FastForwardInterval = 0.9f;
        const float FastForwardPause = 1.5f;
        // A done step stays on screen this long before the next one, so it does not jump at once
        const float StepDoneDelay = 1.5f;
        static readonly Color Gold = new Color(1f, 0.82f, 0.3f, 0.9f);
        static readonly Color Red = new Color(1f, 0.25f, 0.2f, 0.9f);

        GameLoop game;
        TutorialSession session;
        TutorialMarkers markers;
        GreekHud greekHud;

        int step;
        bool stepStarted;
        string message;
        // Set when the step is done, the next one comes at advanceAt
        bool finished;
        float advanceAt;

        // Camera step
        Vector3 groundStart;
        float yawStart, heightStart;
        bool moved, turned, zoomed;

        // Turn step
        int rotationStart;
        bool rotated;
        TurnMove target;

        // Fast forward step
        int nextMove;
        float nextAt;
        // The height map was shown (Tab) during the step
        bool heatmapSeen;

        public static TutorialDirector Attach(GameLoop game)
        {
            var go = new GameObject("Tutorial");
            var director = go.AddComponent<TutorialDirector>();
            director.game = game;
            director.session = new TutorialSession { Validate = director.Accept };
            game.SessionFactory = () => director.session;
            game.DeckFactory = director.CreateDeck;
            // Its script lays the three start volcanoes as its first (setup) move
            game.PlaceStartTile = false;
            return director;
        }

        TileDeck CreateDeck()
        {
            var faces = new List<TileDeck.Face>();
            // The special 2-hex tiles come from the reserve, not from the pile
            foreach (var move in TutorialScript.Moves)
                if (!move.IsReserve) faces.Add(move.Face);
            // The rest of the 48 tiles, so the pile counts down like in a real game
            return new TileDeck(faces, game.Biomes.terrains.Length, 7);
        }

        TutorialStep Current => TutorialScript.Steps[step];

        void Start()
        {
            markers = new GameObject("TutorialMarkers").AddComponent<TutorialMarkers>();
            markers.Init(game.Board);
            // The three volcanoes in the middle, before anything else
            session.Append(TutorialScript.Moves[0].Text);
        }

        void OnDestroy()
        {
            if (markers) Destroy(markers.gameObject);
            if (game && game.Rules != null) game.Rules.Guide = null;
        }

        void Update()
        {
            if (game.Current == GameLoop.Phase.NotStarted) return;
            if (!greekHud) greekHud = FindFirstObjectByType<GreekHud>();

            if (finished && Time.time >= advanceAt) Next();
            if (!stepStarted) BeginStep();
            markers.Begin();
            switch (Current.Kind)
            {
                case StepKind.Camera: UpdateCamera(); break;
                case StepKind.Turn: UpdateTurn(); break;
                case StepKind.FastForward: UpdateFastForward(); break;
            }
            markers.End();
        }

        void BeginStep()
        {
            stepStarted = true;
            finished = false;
            message = null;
            session.Interactive = false;
            session.Current = TutorialSession.You;
            if (game.Rules != null) game.Rules.Guide = null;

            switch (Current.Kind)
            {
                case StepKind.Camera:
                    moved = turned = zoomed = false;
                    ReadCamera(out groundStart, out yawStart, out heightStart);
                    break;

                case StepKind.Turn:
                    TurnMove.TryParse(TutorialScript.Moves[Current.Move].Text, out target);
                    rotated = false;
                    rotationStart = game.TilePlacer.Rotation;
                    game.Rules.Guide = Guide;
                    session.Interactive = true;
                    break;

                case StepKind.FastForward:
                    nextMove = Current.First;
                    nextAt = Time.time + 0.5f;
                    heatmapSeen = false;
                    break;
            }
        }

        void Next()
        {
            finished = false;
            if (step >= TutorialScript.Steps.Length - 1) return;
            step++;
            stepStarted = false;
        }

        // The goal of the step is reached: everything shows as done, then the next step after StepDoneDelay
        void Finish()
        {
            if (finished) return;
            finished = true;
            advanceAt = Time.time + StepDoneDelay;
        }

        // ---------------------------------------------------------------- camera

        void UpdateCamera()
        {
            ReadCamera(out var ground, out float yaw, out float height);
            float hex = game.Board.HexSize;
            moved |= Vector3.Distance(ground, groundStart) > hex * 1.5f;
            turned |= Mathf.Abs(Mathf.DeltaAngle(yaw, yawStart)) > 30f;
            zoomed |= Mathf.Abs(height - heightStart) > Mathf.Max(1f, heightStart * 0.15f);
            if (moved && turned && zoomed) Finish();
        }

        // Point of the ground in the middle of the view, the angle of the view and the camera height
        void ReadCamera(out Vector3 ground, out float yaw, out float height)
        {
            var cam = Camera.main;
            ground = Vector3.zero;
            yaw = height = 0f;
            if (!cam) return;
            yaw = cam.transform.eulerAngles.y;
            height = cam.transform.position.y;
            var plane = new Plane(Vector3.up, game.Board.transform.position);
            var ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            if (plane.Raycast(ray, out float distance)) ground = ray.GetPoint(distance);
        }

        // ---------------------------------------------------------------- the player's turns

        void UpdateTurn()
        {
            var step = Current;
            if (game.Current == GameLoop.Phase.Tile)
            {
                rotated |= game.TilePlacer.Rotation != rotationStart;
                // A special tile has no volcano: each hex shows the colour of the terrain that goes there
                var cells = Tile.Cells(target.Origin, target.Rotation, step.Reserve ? 2 : 3);
                var terrains = step.Reserve ? ReserveColors() : null;
                for (int i = 0; i < cells.Length; i++)
                    markers.Add(cells[i], terrains != null ? terrains[i] : i == 0 ? Red : Gold);
            }
            else if (game.Current == GameLoop.Phase.Build)
            {
                foreach (var hex in step.BuildHexes) markers.Add(hex, Gold);
            }

            // Our move is in the log and on the board: the turn is over
            // Over: this move won the game (last step)
            bool settled = game.Current == GameLoop.Phase.Waiting || game.Current == GameLoop.Phase.Over;
            if (session.Moves.Count > step.Move && game.AppliedMoves >= session.Moves.Count && settled)
                Finish();
        }

        // Colours of the two terrains of the special tile of the step, in the order of its hexes (null if unknown)
        Color[] ReserveColors()
        {
            var reserve = game.Reserve;
            if (reserve == null || !reserve.TryGet(target.ReserveIndex, out var entry) || !game.Biomes) return null;
            var a = game.Biomes[entry.TerrainA].color;
            var b = game.Biomes[entry.TerrainB].color;
            a.a = b.a = 0.95f;
            return new[] { a, b };
        }

        // The tile only goes where the script wants it
        string Guide(Hex origin, int rotation)
        {
            bool reserve = Current.Reserve;
            if (reserve && (!game.UsingReserveTile || game.SelectedReserveIndex != target.ReserveIndex))
                return game.UsingReserveTile
                    ? "Ce n'est pas la bonne tuile : appuie encore sur C pour prendre Sable et Roche"
                    : "Prends d'abord la tuile spéciale : touche C, ou clique dessus en haut à droite";
            if (!reserve && game.UsingReserveTile)
                return "Pas de tuile spéciale ici : appuie sur C pour reprendre ta tuile piochée";

            if (origin.Equals(target.Origin) && rotation == target.Rotation) return null;

            int count = reserve ? 2 : 3;
            var wanted = new HashSet<Hex>(Tile.Cells(target.Origin, target.Rotation, count));
            bool sameHexes = wanted.SetEquals(Tile.Cells(origin, rotation, count));
            if (!sameHexes) return reserve ? "Pose la tuile sur les deux cases colorées" : "Pose la tuile sur les cases dorées";
            return reserve
                ? "Tourne la tuile (R ou clic droit) : chaque terrain sur la case de sa couleur"
                : "Tourne la tuile (R ou clic droit) : son volcan va sur la case rouge";
        }

        // A move sent by the player: only the one of the script goes into the log, else the turn is played again
        bool Accept(string payload)
        {
            if (Current.Kind != StepKind.Turn) return false;
            bool ok = payload == TutorialScript.Moves[Current.Move].Text
                      || System.Array.IndexOf(Current.AlsoAccepted, payload) >= 0;
            message = ok ? null : Current.Refused + " Ta tuile revient, recommence le tour.";
            if (ok) session.Interactive = false;
            return ok;
        }

        // ---------------------------------------------------------------- fast forward

        bool FastForwardDone => nextMove > Current.Last && game.AppliedMoves >= session.Moves.Count;

        // Suivant of a fast forward: every move on the board, and the height map shown when the step asks for it
        bool FastForwardReady => FastForwardDone && (!Current.AskHeatmap || heatmapSeen);

        void UpdateFastForward()
        {
            var step = Current;
            if (step.AskHeatmap && Tile.Heatmap) heatmapSeen = true;
            bool allApplied = game.AppliedMoves >= session.Moves.Count;
            if (nextMove > step.Last)
            {
                // The pause after the last move is the delay, or the player clicks Suivant (WaitForNext)
                if (allApplied && Time.time >= nextAt && !step.WaitForNext) Next();
                return;
            }
            if (!allApplied || Time.time < nextAt) return;

            var text = TutorialScript.Moves[nextMove].Text;
            if (TurnMove.TryParse(text, out var move)) session.Current = move.Player;
            session.Append(text);
            nextMove++;
            float interval = step.Interval > 0f ? step.Interval : FastForwardInterval;
            nextAt = Time.time + (nextMove > step.Last ? FastForwardPause : interval);
        }

        // ---------------------------------------------------------------- panel

        // Greek HUD style panel (uGUI, same plaque and fonts as the HUD, follows the "Grand" text size)
        // on the right, between the special tiles at the top and the tile cup at the bottom
        const float PanelWidth = 450f;
        const float PanelHeight = 505f;

        RectTransform canvas, panel, frames, buttonRow;
        Text counterText, titleText, bodyText, checklistText, messageText;
        readonly List<RectTransform> framePool = new List<RectTransform>();
        string buttonsShown;

        void BuildPanel()
        {
            if (canvas) return;
            canvas = UiKit.Canvas("TutorialCanvas", 30);
            canvas.SetParent(transform, false);

            // Gold frames around the parts of the HUD the step talks about, under the panel
            frames = UiKit.Node("Frames", canvas);
            UiKit.Stretch(frames);
            // Own sorting: some HUD parts (the special tiles) sit on a nested canvas drawn above the HUD
            var framesCanvas = frames.gameObject.AddComponent<Canvas>();
            framesCanvas.overrideSorting = true;
            framesCanvas.sortingOrder = 60;

            panel = UiKit.Node("Panel", canvas);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(1f, 0f);
            panel.anchoredPosition = new Vector2(-14f, 302f);
            panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
            UiKit.Paint(panel, "plaque_no_handles").raycastTarget = true;

            var content = UiKit.Node("Content", panel);
            UiKit.Stretch(content, 30f, 24f, 30f, 22f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            var header = UiKit.Row("Header", content, 30f, 8f);
            var name = UiKit.Label("Name", header, UiKit.Display, 20, UiKit.Faded, TextAnchor.MiddleLeft, "Tutoriel");
            UiKit.Size(name, -1f, -1f, 1f);
            counterText = UiKit.Label("Counter", header, UiKit.Body, 18, UiKit.Faded, TextAnchor.MiddleRight);
            UiKit.Size(counterText, 90f, -1f, 0f);

            titleText = UiKit.Label("Title", content, UiKit.Display, 26, UiKit.Gold, TextAnchor.MiddleLeft);
            UiKit.Size(titleText, -1f, 40f);
            var rule = UiKit.Node("Rule", content);
            rule.gameObject.AddComponent<Image>().color = new Color(UiKit.Gold.r, UiKit.Gold.g, UiKit.Gold.b, 0.5f);
            UiKit.Size(rule, -1f, 2f);

            // Shrinks a little (best fit) if a long text would not fit
            bodyText = UiKit.Label("Text", content, UiKit.Body, 19, UiKit.Ink, TextAnchor.UpperLeft);
            bodyText.resizeTextForBestFit = true;
            bodyText.resizeTextMinSize = 13;
            bodyText.resizeTextMaxSize = 19;
            bodyText.verticalOverflow = VerticalWrapMode.Truncate;
            bodyText.lineSpacing = 1.05f;
            bodyText.gameObject.AddComponent<LayoutElement>().minHeight = 80f;

            checklistText = UiKit.Label("Checklist", content, UiKit.Body, 18, UiKit.Ink, TextAnchor.UpperLeft);
            messageText = UiKit.Label("Message", content, UiKit.BodyBold, 17, UiKit.Ember, TextAnchor.UpperLeft);

            // The free height goes between the texts and the buttons
            UiKit.Fill(content);
            buttonRow = UiKit.Row("Buttons", content, UiKit.ButtonHeight, 10f);
        }

        void LateUpdate()
        {
            if (!game) return;
            bool show = game.Current != GameLoop.Phase.NotStarted;
            if (show && !canvas && UiAssets.Ready) BuildPanel();
            if (!canvas) return;
            canvas.gameObject.SetActive(show);
            if (!show) return;

            var current = Current;
            bool build = current.Kind == StepKind.Turn && game.Current != GameLoop.Phase.Tile;
            counterText.text = $"{step + 1} / {TutorialScript.Steps.Length}";
            titleText.text = current.Title;
            bodyText.text = build ? current.BuildText : current.Text;

            string checklist = Checklist(current);
            checklistText.text = checklist;
            checklistText.gameObject.SetActive(checklist.Length > 0);

            string alert = message;
            if (string.IsNullOrEmpty(alert) && current.Kind == StepKind.Turn && game.Current == GameLoop.Phase.Tile)
                alert = game.TileRefusal;
            messageText.text = alert ?? "";
            messageText.gameObject.SetActive(!string.IsNullOrEmpty(alert));

            UpdateButtons(current);
            UpdateFrames(build ? current.BuildParts : current.Parts);
        }

        // The buttons only change with the step, they are rebuilt then
        void UpdateButtons(TutorialStep current)
        {
            bool ready = current.Kind != StepKind.FastForward || FastForwardReady;
            string key = $"{step}/{current.Kind}/{ready}";
            if (key == buttonsShown) return;
            buttonsShown = key;
            foreach (Transform child in buttonRow) Destroy(child.gameObject);

            switch (current.Kind)
            {
                case StepKind.Info:
                    UiKit.Button(buttonRow, "Suivant", -1f, Next);
                    break;
                case StepKind.Camera:
                    UiKit.Button(buttonRow, "Passer", -1f, Next);
                    break;
                case StepKind.FastForward when current.WaitForNext:
                    // Only once every move of the step is on the board
                    UiKit.SetUsable(UiKit.Button(buttonRow, "Suivant", -1f, Next), ready);
                    break;
                case StepKind.End:
                    UiKit.Button(buttonRow, "Terminer", -1f, SceneFlow.GoMainMenu);
                    UiKit.Button(buttonRow, "Recommencer", -1f, SceneFlow.StartTutorial);
                    return;
            }
            UiKit.Button(buttonRow, "Quitter", 150f, SceneFlow.GoMainMenu, out var quit, 18);
            quit.color = UiKit.Faded;
        }

        // Done lines in green and marked "fait", so it does not rest on the colour alone
        string Checklist(TutorialStep current)
        {
            var lines = new List<string>();
            switch (current.Kind)
            {
                case StepKind.Camera:
                    lines.Add(Check(moved, $"Se déplacer ({KeyBindings.MoveLabel}, ou clic molette maintenu)"));
                    lines.Add(Check(turned, $"Tourner la vue ({KeyBindings.TurnLabel})"));
                    lines.Add(Check(zoomed, "Zoomer (molette)"));
                    break;

                case StepKind.FastForward when current.AskHeatmap:
                    lines.Add(Check(heatmapSeen, "Afficher la carte des hauteurs (touche Tab)"));
                    break;

                case StepKind.Turn:
                    bool placed = game.Current != GameLoop.Phase.Tile;
                    if (current.Reserve)
                        lines.Add(Check(placed || (game.UsingReserveTile && game.SelectedReserveIndex == target.ReserveIndex),
                            "Prendre la tuile spéciale (touche C)"));
                    if (current.AskRotation) lines.Add(Check(rotated || placed, "Tourner la tuile"));
                    lines.Add(Check(placed, "Poser la tuile"));
                    lines.Add(Check(finished, "Construire"));
                    break;
            }
            return string.Join("\n", lines);
        }

        static string Check(bool done, string text) =>
            done ? $"<color=#8fd08f>•  {text}  <i>(fait)</i></color>" : $"<color=#{ColorUtility.ToHtmlStringRGB(UiKit.Faded)}>•</color>  {text}";

        void UpdateFrames(string[] parts)
        {
            int used = 0;
            if (parts != null && greekHud)
            {
                float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 4f);
                var color = new Color(Gold.r, Gold.g, Gold.b, pulse);
                foreach (var name in parts)
                {
                    var part = greekHud.Part(name);
                    if (!part || !part.gameObject.activeInHierarchy) continue;
                    var frame = Frame(used++);
                    Fit(frame, part);
                    foreach (var line in frame.GetComponentsInChildren<Image>()) line.color = color;
                }
            }
            for (int i = used; i < framePool.Count; i++) framePool[i].gameObject.SetActive(false);
        }

        RectTransform Frame(int index)
        {
            while (framePool.Count <= index)
            {
                var frame = UiKit.Node("Frame", frames);
                frame.anchorMin = frame.anchorMax = frame.pivot = Vector2.zero;
                // Four gold lines, 4 px, around the part
                AddLine(frame, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 4f));
                AddLine(frame, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 4f));
                AddLine(frame, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(4f, 0f));
                AddLine(frame, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(4f, 0f));
                framePool.Add(frame);
            }
            var result = framePool[index];
            result.gameObject.SetActive(true);
            return result;
        }

        static void AddLine(RectTransform frame, Vector2 min, Vector2 max, Vector2 size)
        {
            var line = UiKit.Node("Line", frame);
            line.anchorMin = min;
            line.anchorMax = max;
            line.pivot = new Vector2(0.5f, 0.5f);
            line.sizeDelta = size;
            line.anchoredPosition = Vector2.zero;
            line.gameObject.AddComponent<Image>().raycastTarget = false;
        }

        // Places the frame over a HUD part, whatever canvas the part is on
        void Fit(RectTransform frame, RectTransform part)
        {
            var corners = new Vector3[4];
            part.GetWorldCorners(corners);
            var partCanvas = part.GetComponentInParent<Canvas>();
            var cam = partCanvas && partCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? partCanvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(frames, min, null, out var localMin);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(frames, max, null, out var localMax);
            var rect = frames.rect;
            const float margin = 4f;
            frame.anchoredPosition = localMin - rect.min - Vector2.one * margin;
            frame.sizeDelta = localMax - localMin + Vector2.one * margin * 2f;
        }
    }
}
