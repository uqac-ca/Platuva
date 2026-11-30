using Platuva.Map;
using UnityEngine;

namespace Platuva.Multiplayer
{
    // TilePlacer that only works on your turn, tiles come from the session move log
    public class TurnTilePlacer : MonoBehaviour
    {
        [SerializeField] LobbySession session;
        [SerializeField] MultiplayerTestUI ui;
        [SerializeField] Board board;
        [SerializeField] Camera cam;
        [SerializeField] Tile tilePrefab;
        [SerializeField] BiomeSet biomes;
        [SerializeField] Material ghostMaterial;
        [SerializeField] float ghostHover = 0.15f;

        Tile ghost;
        int rotation;
        int applied;

        void Start()
        {
            if (!cam) cam = Camera.main;
            ghost = Instantiate(tilePrefab, board.transform);
            ghost.name = "Ghost";
            ghost.SetGhost(ghostMaterial, 0.6f);
            ghost.Randomize(biomes);
            ghost.gameObject.SetActive(false);
        }

        void Update()
        {
            SyncBoard();

            bool myTurn = session.IsMyTurn && !(ui && ui.IsPointerOverPanel);
            ghost.gameObject.SetActive(false);
            if (!myTurn) return;

            if ((Input.GetKeyDown(KeyCode.R) && !Platuva.Core.Hud.Typing) || Input.GetMouseButtonDown(1))
                rotation = (rotation + 1) % 6;

            bool valid = board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var origin);
            var cells = Tile.Cells(origin, rotation);
            foreach (var cell in cells) valid &= board.Contains(cell);
            if (!valid) return;

            ghost.gameObject.SetActive(true);
            ghost.SetPose(board, origin, rotation, board.LevelFor(cells));
            ghost.transform.localPosition += Vector3.up * ghostHover;

            if (Input.GetMouseButtonDown(0))
            {
                // q,r,rotation,terrainA,terrainB
                session.SubmitMove($"{origin.Q},{origin.R},{rotation},{biomes.IndexOf(ghost.Biomes[1])},{biomes.IndexOf(ghost.Biomes[2])}");
                ghost.Randomize(biomes);
            }
        }

        void SyncBoard()
        {
            var moves = session.Moves;
            if (moves.Count < applied)
            {
                board.Clear();
                applied = 0;
            }

            for (; applied < moves.Count; applied++)
            {
                var parts = moves[applied].Split(',');
                if (parts.Length != 5
                    || !int.TryParse(parts[0], out int q) || !int.TryParse(parts[1], out int r)
                    || !int.TryParse(parts[2], out int rot)
                    || !int.TryParse(parts[3], out int a) || !int.TryParse(parts[4], out int b)
                    || a <= 0 || b <= 0 || a >= biomes.Count || b >= biomes.Count)
                {
                    Debug.LogWarning($"Invalid move '{moves[applied]}'");
                    continue;
                }

                var tile = Instantiate(tilePrefab);
                tile.SetBiomes(biomes.volcano, biomes[a], biomes[b]);
                board.Place(tile, new Hex(q, r), ((rot % 6) + 6) % 6);
            }
        }
    }
}
