using Platuva.Map;
using UnityEngine;

namespace Platuva.Game
{
    // A tile put on the board rises out of the sea to its place (not on replays: a late joiner gets the map at once)
    public class TileEmergeAnimation : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField, Min(0.05f)] float duration = 0.75f;
        [Tooltip("How far under the sea the tile starts, below its foot")]
        [SerializeField] float startDepth = 0.7f;

        void Awake()
        {
            if (!board) board = FindFirstObjectByType<Board>();
        }

        void OnEnable() => GameEffectsEvents.TilePlaced += OnTilePlaced;
        void OnDisable() => GameEffectsEvents.TilePlaced -= OnTilePlaced;

        void OnTilePlaced(TilePlacedEvent e)
        {
            if (e.IsReplay || !board || e.Cells == null || e.Cells.Length == 0) return;
            if (!board.TryGetCell(e.Cells[0], out var cell) || !cell.Renderer) return;

            var tile = cell.Renderer.GetComponentInParent<Tile>();
            if (!tile) return;
            // From under the water whatever the level: on a stack it comes up through the hole of the hexes it covers
            float rise = tile.transform.localPosition.y - board.SeaLevel + startDepth;
            TileEmerge.Play(tile, rise, duration);
        }
    }
}
