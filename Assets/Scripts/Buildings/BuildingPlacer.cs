using System;
using System.Collections.Generic;
using Platuva.Core;
using Platuva.Map;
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

        static readonly string[] ActionNames = { "Huts", "Temple", "Tower" };
        static readonly BuildingType[] ActionTypes = { BuildingType.Hut, BuildingType.Temple, BuildingType.Tower };
        static readonly string[] ActionHints =
        {
            "Next to your village: every free hex of that terrain touching it gets huts (as many per hex as its level)\n" +
            "Elsewhere: one hut on a free level 1 hex, a new village\nHold Shift for a single hut next to your village",
            "Next to your village of 3+ hexes that has no temple, any level",
            "Level 3+ hex next to your village that has no tower"
        };

        [SerializeField] Settlements settlements;
        [SerializeField] BuildingView view;
        [SerializeField] Camera cam;
        [SerializeField] Material ghostMaterial;
        [SerializeField] float ghostAlpha = 0.85f;
        [Tooltip("Ghost color where the build is not allowed, shown as soon as it is hovered")]
        [SerializeField] Color invalidColor = new Color(1f, 0.15f, 0.15f, 0.8f);

        readonly List<GameObject> ghosts = new List<GameObject>();
        int selected;
        Hex shownHex;
        bool shownExpand;
        bool shown, dirty;

        public event Action<BuildMove> Chosen;
        public bool Active { get; private set; }
        public int Player { get; private set; }
        // Allowed build under the mouse while active, published live to the other players
        public bool HasHover { get; private set; }
        public BuildMove HoverMove { get; private set; }

        public bool IsPointerOverPanel => Hud.IsPointerOver(this);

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
        }

        public void End()
        {
            Active = false;
            HasHover = false;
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
            ShowGhosts(move, true, targets);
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

            for (int i = 0; i < ActionCount; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select(i);

            var board = settlements.Board;
            HasHover = false;
            if (Hud.PointerOverUi || !board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var hex))
            {
                ClearGhosts();
                return;
            }

            var move = new BuildMove(ActionTypes[selected], hex);
            bool valid = settlements.TryResolve(Player, move, out var targets);
            if (move.Type == BuildingType.Hut && !SingleHutHeld)
            {
                // Next to the player's village the hut expands it, when the expansion is allowed
                var expansion = BuildMove.Expansion(hex);
                if (settlements.TryResolve(Player, expansion, out var area))
                {
                    move = expansion;
                    valid = true;
                    targets = area;
                }
            }
            HasHover = valid;
            HoverMove = move;

            if (valid && Input.GetMouseButtonDown(0))
            {
                End();
                Chosen?.Invoke(move);
                return;
            }

            if (dirty || !shown || !hex.Equals(shownHex) || move.Expand != shownExpand) ShowGhosts(move, valid, targets);
        }

        static bool SingleHutHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        // Every hex the move would build on, or a red shape on the hovered hex when it is not allowed
        void ShowGhosts(BuildMove move, bool valid, List<Hex> targets)
        {
            ClearGhosts();
            shown = true;
            shownHex = move.Hex;
            shownExpand = move.Expand;
            dirty = false;

            var board = settlements.Board;
            if (!valid)
            {
                if (!board.TryGetCell(move.Hex, out _)) return;
                targets = new List<Hex> { move.Hex };
            }

            var color = view.PlayerColor(Player);
            color.a = ghostAlpha;
            if (!valid) color = invalidColor;
            foreach (var target in targets)
            {
                int count = move.Type == BuildingType.Hut ? Mathf.Max(1, board.LevelAt(target)) : 1;
                var ghost = view.Create(move.Type, count, target, board.transform);
                BuildingView.Tint(ghost, color, ghostMaterial);
                ghosts.Add(ghost);
            }
        }

        void ClearGhosts()
        {
            foreach (var ghost in ghosts) Destroy(ghost);
            ghosts.Clear();
            shown = false;
        }

        void OnGUI()
        {
            if (settlements.PlayerCount == 0) return;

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
                GUILayout.Label($"{turn}Player {i + 1}    huts {stock.Huts}   temples {stock.Temples}   towers {stock.Towers}{state}");
            }
            GUI.contentColor = Color.white;

            int winner = settlements.Winner;
            if (winner >= 0)
            {
                GUILayout.Label($"Player {winner + 1} wins!");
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
                GUILayout.Label("1-3 or buttons to pick, LMB to build", Hud.Rich);
                GUILayout.Label(ActionHints[selected], Hud.Rich);
            }
            GUILayout.EndArea();
        }
    }
}
