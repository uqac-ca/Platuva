using Platuva.Map;

namespace Platuva.Buildings
{
    // The build of one turn, sent as "action,q,r" with action 0 hut, 1 temple, 2 tower, 3 expansion
    // Hut: one hut on a free level 1 hex, a new village (or joined to a village it touches)
    // Expansion: the hex picks the village it touches and the terrain, every free hex of that terrain touching the village gets huts
    public readonly struct BuildMove
    {
        const int ExpandCode = 3;

        public readonly BuildingType Type;
        public readonly Hex Hex;
        // Only with Type Hut
        public readonly bool Expand;

        public BuildMove(BuildingType type, Hex hex, bool expand = false)
        {
            Type = type;
            Hex = hex;
            Expand = expand && type == BuildingType.Hut;
        }

        public static BuildMove Expansion(Hex hex) => new BuildMove(BuildingType.Hut, hex, true);

        public override string ToString() => $"{(Expand ? ExpandCode : (int)Type)},{Hex.Q},{Hex.R}";

        public static bool TryParse(string text, out BuildMove move)
        {
            move = default;
            var parts = text.Split(',');
            if (parts.Length != 3
                || !int.TryParse(parts[0], out int code) || !int.TryParse(parts[1], out int q) || !int.TryParse(parts[2], out int r)
                || code < 0 || code > ExpandCode)
                return false;

            var hex = new Hex(q, r);
            move = code == ExpandCode ? Expansion(hex) : new BuildMove((BuildingType)code, hex);
            return true;
        }
    }
}
