using System.Collections.Generic;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Buildings
{
    // Free play to try the build rules: a random island with stacked levels, no turns, switch player at will
    // T switches to placing tiles, with the covering rules of the buildings applied
    public class BuildingSandbox : MonoBehaviour
    {
        const float PanelWidth = 300f;
        const float GhostHover = 0.15f;

        [SerializeField] Board board;
        [SerializeField] Tile tilePrefab;
        [SerializeField] BiomeSet biomes;
        [SerializeField] Settlements settlements;
        [SerializeField] BuildingPlacer builder;
        [SerializeField] Material ghostMaterial;
        [Tooltip("Optional, the scene TilePlacer is turned off so it does not place tiles too")]
        [SerializeField] TilePlacer tiles;
        [SerializeField, Range(1, 4)] int players = 4;
        [SerializeField] int tileCount = 30;
        [SerializeField, Range(0f, 1f)] float stackChance = 0.4f;
        [Tooltip("0 picks a random island each time")]
        [SerializeField] int seed;

        readonly List<Hex> occupied = new List<Hex>();
        int current;
        bool tileMode;
        System.Random rng;
        Tile ghost;
        int rotation;
        string coverError;

        void OnEnable() => builder.Chosen += OnBuildChosen;
        void OnDisable() => builder.Chosen -= OnBuildChosen;

        void Start()
        {
            if (tiles) tiles.enabled = false;

            ghost = Instantiate(tilePrefab, board.transform);
            ghost.name = "SandboxGhost";
            if (ghostMaterial) ghost.SetGhost(ghostMaterial, 0.6f);
            ghost.Randomize(biomes);
            ghost.gameObject.SetActive(false);

            Generate();
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.G)) Generate();
            if (Input.GetKeyDown(KeyCode.Tab)) SetPlayer((current + 1) % players);
            if (Input.GetKeyDown(KeyCode.Backspace)) ResetBuildings();
            if (Input.GetKeyDown(KeyCode.F)) Refill();
            if (Input.GetKeyDown(KeyCode.T)) SetTileMode(!tileMode);
            if (Input.GetKeyDown(KeyCode.P)) SetPlayerCount(players % 4 + 1);

            if (tileMode) UpdateTileMode();
        }

        void UpdateTileMode()
        {
            if (Input.GetKeyDown(KeyCode.R) || Input.GetMouseButtonDown(1))
                rotation = (rotation + 1) % 6;

            coverError = null;
            var cam = Camera.main;
            var origin = default(Hex);
            bool onBoard = cam && board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out origin);
            var cells = Tile.Cells(origin, rotation);
            foreach (var cell in cells) onBoard &= board.Contains(cell);

            ghost.gameObject.SetActive(onBoard);
            if (!onBoard) return;

            ghost.SetPose(board, origin, rotation, board.LevelFor(cells));
            ghost.transform.localPosition += Vector3.up * GhostHover;

            // The ghost stays visible so you can see what it would cover, the panel says why it is refused
            if (!settlements.CanCover(cells, out coverError)) return;

            if (Input.GetMouseButtonDown(0))
            {
                var tile = Instantiate(tilePrefab);
                tile.CopyBiomes(ghost);
                board.Place(tile, origin, rotation);
                ghost.Randomize(biomes);
            }
        }

        void Generate()
        {
            rng = new System.Random(seed != 0 ? seed : Random.Range(1, 100000));
            board.Clear();
            Place(new Hex(0, 0), rng.Next(6));

            int placed = 1;
            for (int attempt = 0; placed < tileCount && attempt < tileCount * 50; attempt++)
            {
                occupied.Clear();
                occupied.AddRange(board.Cells.Keys);

                bool stack = rng.NextDouble() < stackChance;
                var origin = occupied[rng.Next(occupied.Count)];
                if (!stack) origin += Hex.Directions[rng.Next(6)];

                int rotation = rng.Next(6);
                if (!Fits(Tile.Cells(origin, rotation), stack)) continue;

                Place(origin, rotation);
                placed++;
            }
            ResetBuildings();
        }

        // Expand on empty cells, or stack on a flat group of 3 cells
        bool Fits(Hex[] cells, bool stack)
        {
            int level = board.LevelAt(cells[0]);
            foreach (var cell in cells)
            {
                if (!board.Contains(cell)) return false;
                if (stack ? board.LevelAt(cell) != level || level == 0 : board.LevelAt(cell) != 0) return false;
            }
            return true;
        }

        void Place(Hex origin, int rotation)
        {
            var tile = Instantiate(tilePrefab);
            tile.SetBiomes(biomes.volcano, biomes[1 + rng.Next(biomes.Count - 1)], biomes[1 + rng.Next(biomes.Count - 1)]);
            board.Place(tile, origin, rotation);
        }

        void ResetBuildings()
        {
            settlements.Begin(players);
            current = 0;
            SetTileMode(false);
        }

        // Full stocks again, keeps what is built
        void Refill()
        {
            foreach (var stock in settlements.Stocks)
            {
                stock.Huts = PlayerStock.StartHuts;
                stock.Temples = PlayerStock.StartTemples;
                stock.Towers = PlayerStock.StartTowers;
                stock.Eliminated = false;
            }
            if (!tileMode) builder.Begin(current);
        }

        void SetPlayer(int player)
        {
            current = player;
            if (!tileMode) builder.Begin(current);
        }

        // Starts the buildings over, as the stocks depend on the player count
        void SetPlayerCount(int count)
        {
            players = count;
            ResetBuildings();
        }

        void SetTileMode(bool on)
        {
            tileMode = on;
            coverError = null;
            if (!on) ghost.gameObject.SetActive(false);

            if (on) builder.End();
            else builder.Begin(current);
        }

        void OnBuildChosen(BuildMove move)
        {
            settlements.Apply(current, move);
            builder.Begin(current);
        }

        void OnGUI()
        {
            var area = new Rect(10, 10, PanelWidth, 420);
            GUILayout.BeginArea(area, GUI.skin.box);

            GUILayout.Label(tileMode ? "<b>TILE MODE</b>  LMB place, RMB / R rotate" : $"<b>Building as Player {current + 1}</b>", Rich());
            if (coverError != null) GUILayout.Label($"<color=#ff5050><b>{coverError}</b></color>", Rich());

            for (int i = 0; i < settlements.PlayerCount; i++)
            {
                var villages = settlements.VillagesOf(i);
                int hexes = 0;
                foreach (var village in villages) hexes += village.Count;
                GUILayout.Label($"Player {i + 1}: {villages.Count} village{(villages.Count == 1 ? "" : "s")}, {hexes} hexes built");
            }

            GUILayout.Space(6);
            GUILayout.Label(HoverInfo());

            GUILayout.Space(6);
            GUILayout.Label($"Wheel / 1-3  building type\nLMB  build\nTab  next player\nP  player count (1-4, removes buildings)\nT  tile mode on / off\nF  refill stocks\nBackspace  remove all buildings\nG  new island\n{CameraControl.KeyBindings.MoveLabel} / MMB drag  move camera\n{CameraControl.KeyBindings.TurnLabel}  turn view\nShift + wheel  zoom");
            GUILayout.EndArea();
        }

        string HoverInfo()
        {
            var cam = Camera.main;
            if (!cam || !board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var hex) || !board.TryGetCell(hex, out var cell))
                return "Hover a hex for details";

            string info = $"Hex {hex}  level {cell.Level}  {(cell.Biome ? cell.Biome.name : "?")}";
            if (settlements.Buildings.TryGetValue(hex, out var building))
            {
                int size = settlements.SettlementAt(hex).Count;
                info += $"\n{building.Type} x{building.Count} of Player {building.Owner + 1}, village of {size} hexes";
            }
            return info;
        }

        static GUIStyle rich;

        static GUIStyle Rich() => rich ??= new GUIStyle(GUI.skin.label) { richText = true };
    }
}
