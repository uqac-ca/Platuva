using System;
using System.Collections.Generic;
using Platuva.Core;
using Platuva.Map;
using Platuva.UI;
using UnityEngine;

namespace Platuva.Buildings
{
    // Picks the build of a turn: the game loop calls Begin after the tile, then applies or sends what comes out of Chosen
    // 1-3 or the panel buttons pick the build action, the wheel always stays on the camera zoom
    // Huts and expansion are one action: next to your village the hovered hex expands it, elsewhere it founds a village
    public class BuildingPlacer : MonoBehaviour
    {
        const float PanelWidth = 320f;
        // The build actions, in key order 1-3
        const int ActionCount = 3;

        static readonly string[] ActionNames = { "Huttes", "Temple", "Tour" };
        static readonly BuildingType[] ActionTypes = { BuildingType.Hut, BuildingType.Temple, BuildingType.Tower };
        static readonly string[] ActionHints =
        {
            "Contre ton village : des huttes sur tout hexagone libre de ce terrain, autant que son niveau\n" +
            "Ailleurs : une hutte sur un hexagone libre de niveau 1 (nouveau village)\nMaj : une seule hutte contre ton village",
            "Contre ton village d'au moins 3 hexagones et sans temple, à n'importe quel niveau",
            "Hexagone de niveau 3 ou plus contre ton village, s'il n'a pas de tour"
        };

        [SerializeField] Settlements settlements;
        [SerializeField] BuildingView view;
        [SerializeField] Camera cam;
        [SerializeField] Material ghostMaterial;
        [Tooltip("Opacity of the ghosts of another player's build, in his color")]
        [SerializeField] float ghostAlpha = 0.85f;
        [Tooltip("Ghost color where our build is allowed, shown as soon as it is hovered")]
        [SerializeField] Color validColor = new Color(0.25f, 1f, 0.35f, 0.8f);
        [Tooltip("Ghost color where the build is not allowed, shown as soon as it is hovered")]
        [SerializeField] Color invalidColor = new Color(1f, 0.08f, 0.06f, 0.85f);

        readonly List<GameObject> ghosts = new List<GameObject>();
        int selected;
        Hex shownHex;
        bool shownExpand;
        bool shown, dirty, shownValid;
        // The click that placed the tile must not also build or be refused
        int beganFrame;

        public event Action<BuildMove> Chosen;
        public bool Active { get; private set; }
        public int Player { get; private set; }
        // Allowed build under the mouse while active, published live to the other players
        public bool HasHover { get; private set; }
        public BuildMove HoverMove { get; private set; }
        // Why the hovered build is refused, null when it is allowed or nothing is hovered
        public string Reason { get; private set; }

        public bool IsPointerOverPanel => Hud.IsPointerOver(this);

        // For other UIs (UI.GreekHud): the actions, the selected one, and picking one
        public static int ActionTotal => ActionCount;
        public static string ActionName(int action) => ActionNames[action];
        public static string ActionHint(int action) => ActionHints[action];
        public static BuildingType ActionType(int action) => ActionTypes[action];
        public int SelectedAction => selected;
        public void SelectAction(int action)
        {
            if (action >= 0 && action < ActionCount) Select(action);
        }

        void Start()
        {
            if (!cam) cam = Camera.main;
        }

        void OnEnable() => settlements.Changed += MarkDirty;

        void OnDisable()
        {
            settlements.Changed -= MarkDirty;
            End();
        }

        void MarkDirty() => dirty = true;

        public void Begin(int player)
        {
            Player = player;
            Active = true;
            dirty = true;
            beganFrame = Time.frameCount;
        }

        public void End()
        {
            Active = false;
            HasHover = false;
            Reason = null;
            ClearGhosts();
        }

        // Ghosts of another player's hovered build, only while we are not building
        public void ShowRemote(int player, BuildMove move)
        {
            if (Active) return;
            if (!settlements.TryResolve(player, move, out var targets))
            {
                ClearGhosts();
                return;
            }
            Player = player;
            ShowGhosts(move, true, targets, true);
        }

        public void HideRemote()
        {
            if (!Active) ClearGhosts();
        }

        void Select(int action)
        {
            selected = action;
            dirty = true;
        }

        void Update()
        {
            if (!Active) return;

            // Not while typing in the chat, nor behind a menu (pause, options)
            if (!Hud.Typing && !Hud.InputBlocked)
                for (int i = 0; i < ActionCount; i++)
                    if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select(i);

            var board = settlements.Board;
            HasHover = false;
            Reason = null;
            if (Hud.PointerOverUi || !board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var hex))
            {
                ClearGhosts();
                return;
            }

            var move = new BuildMove(ActionTypes[selected], hex);
            bool valid = settlements.TryResolve(Player, move, out var targets, out var reason);
            if (move.Type == BuildingType.Hut && !SingleHutHeld)
            {
                // Next to the player's village the hut expands it, when the expansion is allowed
                var expansion = BuildMove.Expansion(hex);
                if (settlements.TryResolve(Player, expansion, out var area, out var expandReason))
                {
                    move = expansion;
                    valid = true;
                    targets = area;
                }
                // Against the village, the expansion is what the player meant: tell why it fails
                else if (!valid && settlements.AdjacentSettlements(Player, hex).Count > 0) reason = expandReason;
            }
            HasHover = valid;
            HoverMove = move;
            Reason = valid ? null : reason;

            if (Input.GetMouseButtonDown(0) && Time.frameCount != beganFrame)
            {
                if (!valid)
                {
                    // The red ghost already says no, the message says why
                    FeedbackMessages.Show(reason);
                }
                else
                {
                    End();
                    Chosen?.Invoke(move);
                    return;
                }
            }

            if (dirty || !shown || !hex.Equals(shownHex) || move.Expand != shownExpand || valid != shownValid) ShowGhosts(move, valid, targets);
        }

        static bool SingleHutHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        // Every hex the move would build on, in green, or a bright red shape on the hovered hex when it is not allowed
        // Another player's hovered build shows in his own color
        void ShowGhosts(BuildMove move, bool valid, List<Hex> targets, bool remote = false)
        {
            ClearGhosts();
            shown = true;
            shownHex = move.Hex;
            shownExpand = move.Expand;
            shownValid = valid;
            dirty = false;

            var board = settlements.Board;
            if (!valid)
            {
                if (!board.TryGetCell(move.Hex, out _)) return;
                targets = new List<Hex> { move.Hex };
            }

            Color color;
            if (!valid) color = invalidColor;
            else if (remote)
            {
                color = view.PlayerColor(Player);
                color.a = ghostAlpha;
            }
            else color = validColor;
            foreach (var target in targets)
            {
                int count = move.Type == BuildingType.Hut ? Mathf.Max(1, board.LevelAt(target)) : 1;
                // Only the building in the preview, not the mound it will stand on
                var ghost = view.Create(move.Type, count, target, board.transform, false);
                BuildingView.Tint(ghost, color, ghostMaterial);
                ghosts.Add(ghost);
                if (!remote && GameSettings.PlacementPatterns) ghosts.Add(PatternMark(board, target, valid, color));
            }
        }

        // Accessibility: a line around the hex under the ghost, solid when the build is allowed, dashed when refused
        GameObject PatternMark(Board board, Hex hex, bool valid, Color color)
        {
            const float width = 0.16f;
            var go = new GameObject("PatternMark");
            go.transform.SetParent(board.transform, false);
            go.transform.localPosition = board.SurfacePoint(hex) + Vector3.up * 0.06f;
            go.AddComponent<MeshFilter>().sharedMesh = valid
                ? Tile.OutlineMesh(board.HexSize, width, 0)
                : Tile.DashedOutlineMesh(board.HexSize, width, 0);
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = ghostMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var block = new MaterialPropertyBlock();
            color.a = 1f;
            block.SetColor("_Color", color);
            renderer.SetPropertyBlock(block);
            return go;
        }

        void ClearGhosts()
        {
            foreach (var ghost in ghosts) Destroy(ghost);
            ghosts.Clear();
            shown = false;
        }

        void OnGUI()
        {
            if (settlements.PlayerCount == 0 || Hud.CanvasHud) return;

            Hud.Begin();
            float s = Hud.Scale;
            float width = PanelWidth * s;
            var panel = new Rect(Screen.width - width - 10 * s, 10 * s, width, (180 + 24 * settlements.PlayerCount) * s);
            Hud.Panel(this, panel);

            GUILayout.BeginArea(panel, GUI.skin.box);
            for (int i = 0; i < settlements.PlayerCount; i++)
            {
                var stock = settlements.Stocks[i];
                string turn = Active && i == Player ? "> " : "";
                string state = stock.Eliminated ? "   OUT" : "";
                GUI.contentColor = view.PlayerColor(i);
                GUILayout.Label($"{turn}Joueur {i + 1}    huttes {stock.Huts}   temples {stock.Temples}   tours {stock.Towers}{state}");
            }
            GUI.contentColor = Color.white;

            int winner = settlements.Winner;
            if (winner >= 0)
            {
                GUILayout.Label($"Le joueur {winner + 1} gagne !");
            }
            else if (Active)
            {
                GUILayout.BeginHorizontal();
                for (int i = 0; i < ActionCount; i++)
                {
                    bool isSelected = selected == i;
                    if (GUILayout.Toggle(isSelected, ActionNames[i], GUI.skin.button) && !isSelected) Select(i);
                }
                GUILayout.EndHorizontal();
                GUILayout.Label("1-3 ou boutons pour choisir, clic gauche pour construire", Hud.Rich);
                GUILayout.Label(ActionHints[selected], Hud.Rich);
            }
            GUILayout.EndArea();
        }
    }
}
