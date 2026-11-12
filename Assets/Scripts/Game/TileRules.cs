using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    public enum Placement { Invalid, First, Expand, Eruption }

   
    public class TileRules
    {
        static readonly Hex Center = new Hex(0, 0);

        readonly Board board;
        readonly Biome volcano;
        readonly Settlements settlements;

        // Settlements is optional, without it buildings are not checked
        public TileRules(Board board, Biome volcano, Settlements settlements = null)
        {
            this.board = board;
            this.volcano = volcano;
            this.settlements = settlements;
        }

        public bool IsValid(Hex origin, int rotation) => Check(origin, rotation, out _) != Placement.Invalid;

        public bool IsValid(Hex origin, int rotation, out string reason) => Check(origin, rotation, out reason) != Placement.Invalid;

        public Placement Check(Hex origin, int rotation, out string reason)
        {
            reason = null;
            var hexes = Tile.Cells(origin, ((rotation % 6) + 6) % 6);

            foreach (var hex in hexes)
            {
                if (board.Contains(hex)) continue;
                reason = "Outside the board";
                return Placement.Invalid;
            }

            int filled = 0;
            foreach (var hex in hexes)
                if (board.TryGetCell(hex, out _)) filled++;

            if (filled == 0) return CheckExpand(hexes, out reason);
            if (filled == hexes.Length) return CheckEruption(hexes, rotation, out reason);

            reason = "Can't leave a gap under the tile";
            return Placement.Invalid;
        }

        Placement CheckExpand(Hex[] hexes, out string reason)
        {
            reason = null;
            if (board.Cells.Count == 0)
            {
                // The first tile goes in the middle of the table
                if (System.Array.IndexOf(hexes, Center) >= 0) return Placement.First;
                reason = "The first tile must cover the center";
                return Placement.Invalid;
            }

            foreach (var hex in hexes)
            foreach (var dir in Hex.Directions)
                if (board.TryGetCell(hex + dir, out _)) return Placement.Expand;

            reason = "Must touch the island";
            return Placement.Invalid;
        }

        Placement CheckEruption(Hex[] hexes, int rotation, out string reason)
        {
            reason = null;
            board.TryGetCell(hexes[0], out var under);

            if (under.Biome != volcano)
            {
                reason = "The volcano must land on a volcano";
                return Placement.Invalid;
            }

            if (under.Rotation == ((rotation % 6) + 6) % 6)
            {
                reason = "The volcano must face another way";
                return Placement.Invalid;
            }

            var covered = new HashSet<int>();
            foreach (var hex in hexes)
            {
                board.TryGetCell(hex, out var cell);
                if (cell.Level != under.Level)
                {
                    reason = "Can't leave a gap under the tile";
                    return Placement.Invalid;
                }
                covered.Add(cell.TileIndex);
            }

            if (covered.Count < 2)
            {
                reason = "Must cover at least two tiles";
                return Placement.Invalid;
            }

            if (settlements && !settlements.CanCover(hexes, out reason)) return Placement.Invalid;
            return Placement.Eruption;
        }
    }
}
