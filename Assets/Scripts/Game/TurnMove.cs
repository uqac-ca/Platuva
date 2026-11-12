using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    // One whole turn, sent as a single move of the session log, always starting with the player index
    // "p@q,r,rot|type,q,r"  tile then build
    // "p@q,r,rot|x"         tile placed but nothing could be built, the player is out
    // "p@pass"              turn of a player who is already out
    // The tile biomes are not sent, every client draws the same deck
    public readonly struct TurnMove
    {
        const string PassText = "pass";
        const string NoBuildText = "x";

        public readonly int Player;
        public readonly bool IsPass;
        public readonly Hex Origin;
        public readonly int Rotation;
        public readonly bool HasBuild;
        public readonly BuildMove Build;

        TurnMove(int player, bool isPass, Hex origin, int rotation, bool hasBuild, BuildMove build)
        {
            Player = player;
            IsPass = isPass;
            Origin = origin;
            Rotation = rotation;
            HasBuild = hasBuild;
            Build = build;
        }

        public static TurnMove Pass(int player) => new TurnMove(player, true, default, 0, false, default);

        public static TurnMove TileAndBuild(int player, Hex origin, int rotation, BuildMove build) =>
            new TurnMove(player, false, origin, Normalize(rotation), true, build);

        // The player could not build after the tile and is eliminated
        public static TurnMove TileOnly(int player, Hex origin, int rotation) =>
            new TurnMove(player, false, origin, Normalize(rotation), false, default);

        static int Normalize(int rotation) => ((rotation % 6) + 6) % 6;

        public override string ToString()
        {
            if (IsPass) return $"{Player}@{PassText}";
            return $"{Player}@{Origin.Q},{Origin.R},{Rotation}|{(HasBuild ? Build.ToString() : NoBuildText)}";
        }

        public static bool TryParse(string text, out TurnMove move)
        {
            move = default;
            if (string.IsNullOrEmpty(text)) return false;

            int at = text.IndexOf('@');
            if (at <= 0 || !int.TryParse(text.Substring(0, at), out int player) || player < 0) return false;
            text = text.Substring(at + 1);

            if (text == PassText)
            {
                move = Pass(player);
                return true;
            }

            var halves = text.Split('|');
            if (halves.Length != 2) return false;

            var tile = halves[0].Split(',');
            if (tile.Length != 3
                || !int.TryParse(tile[0], out int q) || !int.TryParse(tile[1], out int r)
                || !int.TryParse(tile[2], out int rotation))
                return false;

            var origin = new Hex(q, r);
            if (halves[1] == NoBuildText)
            {
                move = TileOnly(player, origin, rotation);
                return true;
            }

            if (!BuildMove.TryParse(halves[1], out var build)) return false;
            move = TileAndBuild(player, origin, rotation, build);
            return true;
        }
    }
}
