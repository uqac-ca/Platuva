using UnityEngine;

namespace Platuva.Buildings
{
    public enum PlayerColor { Purple, Orange, White, Black }
    public class PlayerStock
    {
        public int PlayerId { get; }
        public PlayerColor Color { get; }

        public const int StartHuts = 20;
        public const int StartTemples = 3;
        public const int StartTowers = 2;

        public int Huts = StartHuts;
        public int Temples = StartTemples;
        public int Towers = StartTowers;
        public bool Eliminated;

        // Placing every piece of two kinds wins right away
        public bool HasWon => (Huts == 0 ? 1 : 0) + (Temples == 0 ? 1 : 0) + (Towers == 0 ? 1 : 0) >= 2;

        // Same pieces for any player count, and every player draws from the one shared stack of 48 tiles
        public PlayerStock(int id, PlayerColor color)
        {
            PlayerId = id;
            Color = color;
        }
        
        public int Left(BuildingType type) => type switch
        {
            BuildingType.Temple => Temples,
            BuildingType.Tower => Towers,
            _ => Huts
        };

        public void Take(BuildingType type, int count)
        {
            switch (type)
            {
                case BuildingType.Hut: Huts -= count; break;
                case BuildingType.Temple: Temples -= count; break;
                case BuildingType.Tower: Towers -= count; break;
            }
        }
    }
}
