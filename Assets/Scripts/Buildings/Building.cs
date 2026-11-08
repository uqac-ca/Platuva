namespace Platuva.Buildings
{
    public enum BuildingType { Hut, Temple, Tower }

    public struct Building
    {
        public int Owner;
        public BuildingType Type;
        // Huts stacked on the hex, equals its level
        public int Count;
    }
}
