using Platuva.Map;

namespace Platuva.Buildings
{
    // The build of one turn, sent as "type,q,r"
    // A hut next to your village extends it over the terrain of that hex, anywhere else it founds a new village
    public readonly struct BuildMove
    {
        public readonly BuildingType Type;
        public readonly Hex Hex;

        public BuildMove(BuildingType type, Hex hex)
        {
            Type = type;
            Hex = hex;
        }

        public override string ToString() => $"{(int)Type},{Hex.Q},{Hex.R}";

        public static bool TryParse(string text, out BuildMove move)
        {
            move = default;
            var parts = text.Split(',');
            if (parts.Length != 3
                || !int.TryParse(parts[0], out int type) || !int.TryParse(parts[1], out int q) || !int.TryParse(parts[2], out int r)
                || type < 0 || type > (int)BuildingType.Tower)
                return false;

            move = new BuildMove((BuildingType)type, new Hex(q, r));
            return true;
        }
    }
}
