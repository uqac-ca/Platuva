using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Game
{
    // The turn played for a player whose time ran out
    // Every client must pick exactly the same move from the same board, so hexes are always read in a fixed order
    // (never in dictionary order): q then r, rotations 0 to 5
    public static class AutoTurn
    {
        // Calm poses first: growing the island before an eruption that could crush huts
        public static bool TryChooseTile(Board board, TileRules rules, out Hex origin, out int rotation, int cellCount = 3, bool hasVolcano = true)
        {
            origin = default;
            rotation = 0;
            bool foundEruption = false;
            Hex eruptionOrigin = default;
            int eruptionRotation = 0;

            int radius = Mathf.CeilToInt(board.WorldRadius / (board.HexSize * 1.5f));
            for (int q = -radius; q <= radius; q++)
            for (int r = -radius; r <= radius; r++)
            {
                var hex = new Hex(q, r);
                if (!board.Contains(hex)) continue;
                for (int rot = 0; rot < 6; rot++)
                {
                    var placement = rules.Check(hex, rot, out _, cellCount, hasVolcano);
                    if (placement == Placement.Invalid) continue;
                    if (placement != Placement.Eruption)
                    {
                        origin = hex;
                        rotation = rot;
                        return true;
                    }
                    if (foundEruption) continue;
                    foundEruption = true;
                    eruptionOrigin = hex;
                    eruptionRotation = rot;
                }
            }

            origin = eruptionOrigin;
            rotation = eruptionRotation;
            return foundEruption;
        }

        // Most valuable building first: tower, temple, a single hut, then an expansion
        // False when nothing can be built, the player is then out like after a normal turn
        public static bool TryChooseBuild(Settlements settlements, int player, out BuildMove build)
        {
            build = default;
            var hexes = new List<Hex>(settlements.Board.Cells.Keys);
            hexes.Sort((a, b) => a.Q != b.Q ? a.Q.CompareTo(b.Q) : a.R.CompareTo(b.R));

            var kinds = new[]
            {
                (BuildingType.Tower, false),
                (BuildingType.Temple, false),
                (BuildingType.Hut, false),
                (BuildingType.Hut, true)
            };

            foreach (var (type, expand) in kinds)
            foreach (var hex in hexes)
            {
                var move = new BuildMove(type, hex, expand);
                if (!settlements.TryResolve(player, move, out _)) continue;
                build = move;
                return true;
            }
            return false;
        }
    }
}
