using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    // One move of the game as the history panel lists it, built by GameLoop when the move is applied from the log
    // (replays included, so a player who joins late or a rebuilt board gets the whole history)
    public struct MoveRecord
    {
        public enum Kind { Turn, Setup, Left }

        public Kind Type;
        public int Player;

        // Tile part
        public bool HasTile;
        public bool TwoHex;
        public bool Eruption;
        // Level the tile ends on, 1 on the sea
        public int Level;
        public Biome TerrainA, TerrainB;
        public int HutsCrushed;

        // Build part
        public bool HasBuild;
        public BuildingType Building;
        public bool Expand;
        // Hexes built on (the huts of an expansion)
        public int BuildCount;
        // Nothing could be built: out of the game
        public bool Eliminated;
    }
}
