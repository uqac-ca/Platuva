using System;
using Platuva.Core;
using Platuva.Map;
using Platuva.UI;
using UnityEngine;

namespace Platuva.Game
{
    // Tile phase of a turn: ghost tile under the mouse, tinted green or bright red with the same outline around the
    // hexes it would cover, live while it is hovered. A click on a refused pose shows why (FeedbackMessages)
    // The game loop calls Begin with the drawn tile, then gets the pose from Chosen
    public class TileTurnPlacer : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] Board board;
        [SerializeField] Camera cam;
        [SerializeField] Tile tilePrefab;
        [SerializeField] Tile twoHexTilePrefab;
        [SerializeField] Material ghostMaterial;
        [SerializeField] float ghostHover = 0.15f;
        [SerializeField] Color validColor = new Color(0.2f, 1f, 0.3f, 0.6f);
        [SerializeField] Color invalidColor = new Color(1f, 0.08f, 0.06f, 0.6f);
        [Tooltip("How much of the green goes into the ghost's terrain colors when the pose is allowed")]
        [SerializeField, Range(0f, 1f)] float validTint = 0.3f;
        [Tooltip("How much of the red goes into the ghost's terrain colors when the pose is refused")]
        [SerializeField, Range(0f, 1f)] float invalidTint = 0.6f;

        // Width of the outline
        const float MarkWidth = 0.1f;

        readonly MeshRenderer[] marks = new MeshRenderer[3];
        readonly MeshFilter[] markFilters = new MeshFilter[3];
        Tile ghost;
        TileRules rules;
        Func<bool> blocked;
        int rotation;
        // A click of the frame the turn began belongs to what came before
        int beganFrame;
        Tile activePrefab;

        public event Action<Hex, int> Chosen;
        public bool Active { get; private set; }
        // Why the hovered pose is refused, null when it is allowed or nothing is hovered
        public string Reason { get; private set; }
        // Pose under the mouse while active, published live to the other players
        public bool HasHover { get; private set; }
        public Hex HoverOrigin { get; private set; }
        public int HoverRotation { get; private set; }
        // Level the hovered tile would end on (1 on the ground)
        public int HoverLevel { get; private set; }
        // Current rotation, also while nothing is hovered
        public int Rotation => rotation;

        void Start()
        {
            if (!cam) cam = Camera.main;
        }

        // blocked returns true while the mouse is over some UI
        public void Begin(Biome volcano, Biome terrainA, Biome terrainB, TileRules placementRules, Func<bool> blocked = null)
        {
            HasHover = false;
            Reason = null;
            Hide();
            activePrefab = tilePrefab;
            RebuildGhost();
            ghost.SetBiomes(volcano, terrainA, terrainB);
            rules = placementRules;
            this.blocked = blocked;
            Active = true;
        }

        // Accept creation of 2-Hex tile without volcano
        public void BeginTwoHex(Biome terrainA, Biome terrainB, TileRules placementRules, Func<bool> blocked = null)
        {
            HasHover = false;
            Reason = null;
            Hide();
            activePrefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
            RebuildGhost();
            ghost.SetBiomes(terrainA, terrainB);
            rules = placementRules;
            this.blocked = blocked;
            Active = true;
            beganFrame = Time.frameCount;
        }

        public void End()
        {
            Active = false;
            Reason = null;
            HasHover = false;
            Hide();
        }
        
        // Recreate ghost if prefab changes (2-Hex vs 3-Hex)
        void RebuildGhost()
        {
            if (ghost && ghost.CellCount == (activePrefab ? activePrefab.CellCount : 3))
            {
                Hide();
                return;
            }
            if(ghost) Destroy(ghost.gameObject);
            ghost = null;
            CreateObjects();
        }

        // Ghost of another player's hovered tile, only while we are not placing ours
        public void ShowRemote(Biome volcano, Biome terrainA, Biome terrainB, Hex origin, int rotation)
        {
            if (Active) return;
            activePrefab = tilePrefab;
            RebuildGhost();
            ghost.SetBiomes(volcano, terrainA, terrainB);
            PoseRemote(origin, rotation);
        }

        // Ghost of another player's hovered 2-hex reserve tile, only while we are not placing ours
        public void ShowRemoteTwoHex(Biome terrainA, Biome terrainB, Hex origin, int rotation)
        {
            if (Active) return;
            var prevPrefab = activePrefab;
            activePrefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
            RebuildGhost();

            if (!ghost) return;
            ghost.SetBiomes(terrainA, terrainB);
            PoseRemote(origin, rotation);

        }

        void PoseRemote(Hex origin, int rotation)
        {
            var cells = Tile.Cells(origin, rotation, ghost.CellCount);
            ghost.SetOutline(Color.white);
            ghost.SetOutlineStyle(false, 1f);
            ghost.SetTint(Color.white, 0f);
            ghost.gameObject.SetActive(true);
            ghost.SetPose(board, origin, rotation, board.LevelFor(cells));
            // Stay above the highest terrain under the ghost, like our own ghost (volcano cones poked through it)
            float rise = 0F;
            foreach (var cell in cells)
                rise = Mathf.Max(rise, board.SurfaceY(cell) - board.LevelAt(cell) * board.TileHeight);
            ghost.transform.localPosition += Vector3.up * (ghostHover + rise);
        }
        
        public void HideRemote()
        {
            if (!Active) Hide();
        }

        void CreateObjects()
        {
            if (ghost) return;

            ghost = Instantiate(activePrefab, board.transform);
            ghost.name = "TileGhost";
            // Opaque like a real tile, its outline shows if the pose is allowed

            for (int i = 0; i < marks.Length; i++)
            {
                var go = new GameObject("PlacementMark");
                go.transform.SetParent(board.transform, false);
                markFilters[i] = go.AddComponent<MeshFilter>();
                markFilters[i].sharedMesh = Tile.OutlineMesh(board.HexSize, MarkWidth, 0);
                marks[i] = go.AddComponent<MeshRenderer>();
                marks[i].sharedMaterial = ghostMaterial;
            }
            Hide();
        }

        void Hide()
        {
            if (ghost) ghost.gameObject.SetActive(false);
            foreach (var mark in marks)
                if (mark) mark.gameObject.SetActive(false);
        }

        void Update()
        {
            if (!Active) return;

            bool overUi = blocked != null && blocked();
            // The camera has its own keys, the tile turns with R or RMB
            if ((Input.GetKeyDown(KeyCode.R) && !Hud.InputBlocked && !Hud.Typing) || (!overUi && Input.GetMouseButtonDown(1)))
                rotation = (rotation + 1) % 6;

            HasHover = false;
            if (overUi || !cam || !board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var origin))
            {
                Reason = null;
                Hide();
                return;
            }

            int cellCount = ghost ? ghost.CellCount : 3;
            bool hasVolcano = cellCount >= 3;
            var cells = Tile.Cells(origin, rotation, cellCount);
            foreach (var cell in cells)
            {
                if (board.Contains(cell)) continue;
                Reason = null;
                Hide();
                if (Input.GetMouseButtonDown(0) && Time.frameCount != beganFrame) FeedbackMessages.Show("Hors du plateau");
                return;
            }

            bool valid = rules.IsAllowed(origin, rotation, out var reason, cellCount, hasVolcano);
            Reason = valid ? null : reason;
            HasHover = true;
            HoverOrigin = origin;
            HoverRotation = rotation;
            int level = board.LevelFor(cells);
            HoverLevel = level + 1;

            var outline = valid ? validColor : invalidColor;
            outline.a = 1f;
            ghost.SetOutline(outline);
            // Accessibility patterns: the outline of the ghost itself is solid (allowed) or dashed (refused)
            ghost.SetOutlineStyle(GameSettings.PlacementPatterns && !valid, GameSettings.PlacementPatterns ? 2.2f : 1f);
            ghost.SetTint(valid ? validColor : invalidColor, valid ? validTint : invalidTint);
            ghost.gameObject.SetActive(true);
            ghost.SetPose(board, origin, rotation, level);
            // Stay above the highest terrain under the ghost
            float rise = 0f;
            foreach (var cell in cells)
                rise = Mathf.Max(rise, board.SurfaceY(cell) - board.LevelAt(cell) * board.TileHeight);
            ghost.transform.localPosition += Vector3.up * (ghostHover + rise);

            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, valid ? validColor : invalidColor);
            // Accessibility: the pattern says it too, solid line allowed, dashed line refused
            bool patterns = GameSettings.PlacementPatterns;
            bool dashed = patterns && !valid;
            float width = patterns ? MarkWidth * 1.6f : MarkWidth;
            for (int i = 0; i < marks.Length; i++)
            {
                if (i >= cells.Length)
                {
                    marks[i].gameObject.SetActive(false);
                    continue;
                }

                marks[i].gameObject.SetActive(true);
                // No lines between the three hexes
                int skip = Tile.SharedEdges(i, rotation, cellCount);
                markFilters[i].sharedMesh = dashed ? Tile.DashedOutlineMesh(board.HexSize, width, skip) : Tile.OutlineMesh(board.HexSize, width, skip);
                marks[i].transform.localPosition = board.SurfacePoint(cells[i]) + Vector3.up * 0.06f;
                marks[i].SetPropertyBlock(block);
            }

            if (Input.GetMouseButtonDown(0) && Time.frameCount != beganFrame)
            {
                if (!valid)
                {
                    FeedbackMessages.Show(reason);
                    return;
                }
                End();
                Chosen?.Invoke(origin, rotation);
            }
        }
    }
}
