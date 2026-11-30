using System.Collections.Generic;
using Platuva.CameraControl;
using Platuva.Core;
using Platuva.Game;
using Platuva.Map;
using Platuva.UI;
using UnityEngine;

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
            foreach (var move in TutorialScript.Moves) faces.Add(move.Face);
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
                var cells = Tile.Cells(target.Origin, target.Rotation);
                for (int i = 0; i < cells.Length; i++) markers.Add(cells[i], i == 0 ? Red : Gold);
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

        // The tile only goes where the script wants it
        string Guide(Hex origin, int rotation)
        {
            if (origin.Equals(target.Origin) && rotation == target.Rotation) return null;

            var wanted = new HashSet<Hex>(Tile.Cells(target.Origin, target.Rotation));
            bool sameHexes = wanted.SetEquals(Tile.Cells(origin, rotation));
            return sameHexes
                ? "Tourne la tuile (R ou clic droit) : son volcan va sur la case rouge"
                : "Pose la tuile sur les cases dorées";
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

        void UpdateFastForward()
        {
            var step = Current;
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

        void OnGUI()
        {
            if (game.Current == GameLoop.Phase.NotStarted) return;
            Hud.Begin();
            float s = Hud.Scale;

            DrawFrames(s);

            // Right side, between the frieze at the top and the tile at the bottom right
            // 500 tall: the longest texts (about 12 lines) plus a refusal message still fit, and it stops above the tile cup
            var area = new Rect(Screen.width - 450 * s, 200 * s, 440 * s, 500 * s);
            Hud.Panel(this, area);
            GUILayout.BeginArea(area, GUI.skin.box);

            var current = Current;
            GUILayout.Label($"<b>Tutoriel</b>   <color=#c8b8a0>{step + 1} / {TutorialScript.Steps.Length}</color>", Hud.Rich);
            GUILayout.Space(4 * s);
            GUILayout.Label($"<size={Mathf.RoundToInt(20 * s)}><b>{current.Title}</b></size>", Hud.Rich);
            GUILayout.Space(6 * s);

            bool build = current.Kind == StepKind.Turn && game.Current != GameLoop.Phase.Tile;
            GUILayout.Label(build ? current.BuildText : current.Text, Hud.Rich);
            GUILayout.Space(6 * s);
            DrawChecklist(current);

            if (!string.IsNullOrEmpty(message)) GUILayout.Label($"<color=#ff7a60>{message}</color>", Hud.Rich);
            if (current.Kind == StepKind.Turn && !string.IsNullOrEmpty(game.TileRefusal) && game.Current == GameLoop.Phase.Tile)
                GUILayout.Label($"<color=#ffb060>{game.TileRefusal}</color>", Hud.Rich);

            GUILayout.FlexibleSpace();
            GUILayout.BeginHorizontal();
            switch (current.Kind)
            {
                case StepKind.Info:
                    if (GUILayout.Button("Suivant", GUILayout.Height(34 * s))) Next();
                    break;
                case StepKind.Camera:
                    if (GUILayout.Button("Passer", GUILayout.Height(34 * s))) Next();
                    break;
                case StepKind.FastForward when current.WaitForNext:
                    // Only once every move of the step is on the board
                    GUI.enabled = FastForwardDone;
                    if (GUILayout.Button("Suivant", GUILayout.Height(34 * s))) Next();
                    GUI.enabled = true;
                    break;
                case StepKind.End:
                    if (GUILayout.Button("Terminer", GUILayout.Height(34 * s))) SceneFlow.GoMainMenu();
                    if (GUILayout.Button("Recommencer", GUILayout.Height(34 * s))) SceneFlow.StartTutorial();
                    break;
            }
            GUILayout.EndHorizontal();
            if (current.Kind != StepKind.End && GUILayout.Button("Quitter le tutoriel", GUILayout.Height(28 * s))) SceneFlow.GoMainMenu();

            GUILayout.EndArea();
        }

        void DrawChecklist(TutorialStep current)
        {
            switch (current.Kind)
            {
                case StepKind.Camera:
                    Check(moved, $"Se déplacer ({KeyBindings.MoveLabel}, ou clic molette maintenu)");
                    Check(turned, $"Tourner la vue ({KeyBindings.TurnLabel})");
                    Check(zoomed, "Zoomer (molette)");
                    break;

                case StepKind.Turn:
                    bool placed = game.Current != GameLoop.Phase.Tile;
                    if (current.AskRotation) Check(rotated || placed, "Tourner la tuile");
                    Check(placed, "Poser la tuile");
                    Check(finished, "Construire");
                    break;
            }
        }

        static void Check(bool done, string text) =>
            GUILayout.Label(done ? $"<color=#8fd08f>●  {text}</color>" : $"○  {text}", Hud.Rich);

        // Gold frames around the parts of the HUD the step talks about
        void DrawFrames(float s)
        {
            if (!greekHud) return;
            var current = Current;
            bool build = current.Kind == StepKind.Turn && game.Current != GameLoop.Phase.Tile;
            var parts = build ? current.BuildParts : current.Parts;
            if (parts == null) return;

            float pulse = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 4f);
            var color = GUI.color;
            GUI.color = new Color(Gold.r, Gold.g, Gold.b, pulse);
            foreach (var name in parts)
            {
                var part = greekHud.Part(name);
                if (part) Frame(ScreenRect(part), 4f * s);
            }
            GUI.color = color;
        }

        static Rect ScreenRect(RectTransform rect)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            var canvas = rect.GetComponentInParent<Canvas>();
            var cam = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
            Vector2 min = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
            // GUI has its origin at the top left
            return Rect.MinMaxRect(min.x, Screen.height - max.y, max.x, Screen.height - min.y);
        }

        static void Frame(Rect r, float width)
        {
            var white = Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(r.xMin, r.yMin, r.width, width), white);
            GUI.DrawTexture(new Rect(r.xMin, r.yMax - width, r.width, width), white);
            GUI.DrawTexture(new Rect(r.xMin, r.yMin, width, r.height), white);
            GUI.DrawTexture(new Rect(r.xMax - width, r.yMin, width, r.height), white);
        }
    }
}
