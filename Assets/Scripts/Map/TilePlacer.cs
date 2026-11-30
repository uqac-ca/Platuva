using UnityEngine;

namespace Platuva.Map
{
    public class TilePlacer : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField] Camera cam;
        [SerializeField] Tile tilePrefab;
        [SerializeField] BiomeSet biomes;
        [SerializeField] Material ghostMaterial;
        [SerializeField] float ghostHover = 0.15f;

        Tile ghost;
        int rotation;

        void Start()
        {
            ghost = Instantiate(tilePrefab, board.transform);
            ghost.name = "Ghost";
            ghost.SetGhost(ghostMaterial, 0.6f);
            ghost.Randomize(biomes);
        }

        void Update()
        {
            if ((Input.GetKeyDown(KeyCode.R) && !Platuva.Core.Hud.Typing) || Input.GetMouseButtonDown(1))
                rotation = (rotation + 1) % 6;

            bool valid = board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out var origin);
            var cells = Tile.Cells(origin, rotation);
            foreach (var cell in cells) valid &= board.Contains(cell);

            ghost.gameObject.SetActive(valid);
            if (!valid) return;

            ghost.SetPose(board, origin, rotation, board.LevelFor(cells));
            ghost.transform.localPosition += Vector3.up * ghostHover;

            if (Input.GetMouseButtonDown(0))
            {
                var tile = Instantiate(tilePrefab);
                tile.CopyBiomes(ghost);
                board.Place(tile, origin, rotation);
                ghost.Randomize(biomes);
            }
        }

        void OnGUI()
        {
            GUI.Label(new Rect(10, 10, 700, 25), $"LMB place | RMB / R rotate | {CameraControl.KeyBindings.MoveLabel} / MMB drag pan | {CameraControl.KeyBindings.TurnLabel} turn view | Scroll zoom");
        }
    }
}
