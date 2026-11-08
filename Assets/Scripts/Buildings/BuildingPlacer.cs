using System;
using System.Collections.Generic;
using Platuva.CameraControl;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Buildings
{
    // Picks the build of a turn: the game loop calls Begin after the tile, then applies or sends what comes out of Chosen
    // The wheel picks the building while it is active, so the camera does not zoom meanwhile
    public class BuildingPlacer : MonoBehaviour
    {
        const float PanelWidth = 320f;
        const int TypeCount = (int)BuildingType.Tower + 1;

        static readonly string[] TypeNames = { "Hut", "Temple", "Tower" };
        static readonly string[] TypeHints =
        {
            "Next to your village: extends it over that terrain (as many huts per hex as its level). Elsewhere: new village on level 1",
            "Next to your village of 3+ hexes that has no temple",
            "Level 3+ hex next to your village that has no tower"
        };

        [SerializeField] Settlements settlements;
        [SerializeField] BuildingView view;
        [SerializeField] Camera cam;
        [SerializeField] Material ghostMaterial;
        [SerializeField] float ghostAlpha = 0.6f;
        [Tooltip("Ghost alpha on a hex where the building is not allowed")]
        [SerializeField] float blockedAlpha = 0.2f;
        [SerializeField] Color invalidColor = new Color(1f, 0.15f, 0.15f, 0.7f);
        [Tooltip("How long the ghost stays red after clicking where it is not allowed")]
        [SerializeField] float refusedTime = 0.5f;

        readonly List<GameObject> ghosts = new List<GameObject>();
        BuildingType selected;
        Hex shownHex;
        bool shown, dirty, refused;
        float refusedUntil;

        public event Action<BuildMove> Chosen;
        public bool Active { get; private set; }
        public int Player { get; private set; }

        Rect Panel => new Rect(Screen.width - PanelWidth - 10, 10, PanelWidth, 120 + 22 * settlements.PlayerCount);

        public bool IsPointerOverPanel
        {
            get
            {
                var mouse = Input.mousePosition;
                return Panel.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
            }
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
        }

        public void End()
        {
            Active = false;
            ClearGhosts();
            MapCamera.ScrollCaptured = false;
        }

        void Select(BuildingType type)
        {
            selected = type;
            dirty = true;
        }

        void Update()
        {
            if (!Active) return;

            // Shift gives the wheel back to the camera zoom
            bool zoom = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            MapCamera.ScrollCaptured = !zoom;
            float scroll = Input.mouseScrollDelta.y;
            if (scroll != 0f && !zoom) Select((BuildingType)(((int)selected + (scroll > 0f ? -1 : 1) + TypeCount) % TypeCount));
            for (int i = 0; i < TypeCount; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i)) Select((BuildingType)i);

            var board = settlements.Board;
            if (IsPointerOverPanel || !board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var hex))
            {
                ClearGhosts();
                return;
            }

            var move = new BuildMove(selected, hex);
            bool valid = settlements.TryResolve(Player, move, out var targets);

            if (refused && (Time.time >= refusedUntil || !hex.Equals(shownHex)))
            {
                refused = false;
                dirty = true;
            }

            if (Input.GetMouseButtonDown(0))
            {
                if (valid)
                {
                    End();
                    Chosen?.Invoke(move);
                    return;
                }
                // Refused click: the ghost turns red for a moment
                refused = true;
                refusedUntil = Time.time + refusedTime;
                dirty = true;
            }

            if (dirty || !shown || !hex.Equals(shownHex)) ShowGhosts(move, valid, targets);
        }

        // Every hex the move would build on, or a faint shape on the hovered hex when it is not allowed, red after a click
        void ShowGhosts(BuildMove move, bool valid, List<Hex> targets)
        {
            ClearGhosts();
            shown = true;
            shownHex = move.Hex;
            dirty = false;

            var board = settlements.Board;
            if (!valid)
            {
                if (!board.TryGetCell(move.Hex, out _)) return;
                targets = new List<Hex> { move.Hex };
            }

            var color = view.PlayerColor(Player);
            color.a = valid ? ghostAlpha : blockedAlpha;
            if (!valid && refused) color = invalidColor;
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

            GUILayout.BeginArea(Panel, GUI.skin.box);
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
                for (int i = 0; i < TypeCount; i++)
                {
                    bool isSelected = (int)selected == i;
                    if (GUILayout.Toggle(isSelected, TypeNames[i], GUI.skin.button) && !isSelected) Select((BuildingType)i);
                }
                GUILayout.EndHorizontal();
                GUILayout.Label("Wheel or 1-3 to pick, LMB to build, Shift + wheel to zoom");
                GUILayout.Label(TypeHints[(int)selected]);
            }
            GUILayout.EndArea();
        }
    }
}
