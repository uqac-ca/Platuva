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

        public bool IsValid(Hex origin, int rotation, int cellCount = 3, bool hasVolcano = true) 
            => Check(origin, rotation, out _, cellCount, hasVolcano) != Placement.Invalid;

        // Extra limit on the poses the local player may pick (tutorial): returns why a pose is refused, null when fine
        // Only the tile placer reads it, moves of the log are checked with IsValid alone
        public System.Func<Hex, int, string> Guide;

        public bool IsAllowed(Hex origin, int rotation, out string reason, int cellCount = 3, bool hasVolcano = true)
        {
            if (!IsValid(origin, rotation, out reason, cellCount, hasVolcano)) return false;
            reason = Guide?.Invoke(origin, ((rotation % 6) + 6) % 6);
            return reason == null;
        }

        public bool IsValid(Hex origin, int rotation, out string reason, int cellCount = 3, bool hasVolcano = true) 
            => Check(origin, rotation, out reason, cellCount, hasVolcano) != Placement.Invalid;

        public Placement Check(Hex origin, int rotation, out string reason, int cellCount = 3, bool hasVolcano = true)
        {
            reason = null;
            int rot = ((rotation % 6) + 6) % 6;
            var hexes = Tile.Cells(origin, rot, cellCount);

            foreach (var hex in hexes)
            {
                if (board.Contains(hex)) continue;
                reason = "Hors du plateau";
                return Placement.Invalid;
            }

            int filled = 0;
            foreach (var hex in hexes)
                if (board.TryGetCell(hex, out _)) filled++;

            if (filled == 0) return CheckExpand(hexes, out reason);
            if (filled == hexes.Length)
            {
                if (!hasVolcano)
                {
                    reason = "Une tuile de 2 hexagones se pose uniquement au niveau 1";
                    return Placement.Invalid;
                }
                return CheckEruption(hexes, rotation, hasVolcano, out reason);
            }

            reason = "Pas de vide sous la tuile";
            return Placement.Invalid;
        }

        Placement CheckExpand(Hex[] hexes, out string reason)
        {
            reason = null;
            if (board.Cells.Count == 0)
            {
                // The first tile goes in the middle of the table
                if (System.Array.IndexOf(hexes, Center) >= 0) return Placement.First;
                reason = "La première tuile doit couvrir le centre";
                return Placement.Invalid;
            }

            foreach (var hex in hexes)
            foreach (var dir in Hex.Directions)
                if (board.TryGetCell(hex + dir, out _)) return Placement.Expand;

            reason = "Doit toucher l'île";
            return Placement.Invalid;
        }

        Placement CheckEruption(Hex[] hexes, int rotation, bool hasVolcano, out string reason)
        {
            reason = null;
            board.TryGetCell(hexes[0], out var firstCell);

            if (hasVolcano)
            {
                if (firstCell.Biome != volcano)
                {
                    reason = "Le volcan doit se poser sur un volcan";
                    return Placement.Invalid;
                }

                if (firstCell.Rotation == ((rotation % 6) + 6) % 6)
                {
                    // Same orientation on a volcano = exactly on top of a single tile
                    reason = "La tuile doit être par-dessus deux autres tuiles";
                    return Placement.Invalid;
                }
            }

            int expectedLevel = firstCell.Level;
            var covered = new HashSet<int>();

            foreach (var hex in hexes)
            {
                board.TryGetCell(hex, out var cell);
                if (cell.Level != expectedLevel)
                {
                    reason = "Pas de vide sous la tuile";
                    return Placement.Invalid;
                }
                covered.Add(cell.TileIndex);
            }
            
            if (covered.Count < 2)
            {
                reason = "Doit couvrir au moins deux tuiles";
                return Placement.Invalid;
            }

            if (settlements && !settlements.CanCover(hexes, out reason)) return Placement.Invalid;
            return Placement.Eruption;
        }
    }
}
