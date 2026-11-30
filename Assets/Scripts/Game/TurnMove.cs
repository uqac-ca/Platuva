using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    // One whole turn, sent as a single move of the session log, always starting with the player index
    // "p@q,r,rot|type,q,r"  tile then build
    // "p@q,r,rot|x"         tile placed but nothing could be built, the player is out
    // "p@pass"              turn of a player who is already out
    // "p@auto"              time ran out: every client plays the same automatic turn (AutoTurn)
    // "p@q,r,rot|-"         setup tile placed before the game (no build, nobody is out): the starting volcanoes
    // "p@left"              the player left the game (written by the host): out for the rest of it, buildings stay
    // The tile biomes are not sent, every client draws the same deck
    public readonly struct TurnMove
    {
        const string PassText = "pass";
        const string NoBuildText = "x";
        const string AutoText = "auto";
        const string SetupText = "-";
        const string LeftText = "left";

        public readonly int Player;
        public readonly bool IsPass;
        public readonly bool IsAuto;
        public readonly bool IsSetup;
        public readonly bool IsLeft;
        public readonly Hex Origin;
        public readonly int Rotation;
        public readonly bool HasBuild;
        public readonly BuildMove Build;
        public readonly bool IsReserve;
        public readonly int ReserveIndex;

        TurnMove(int player, bool isPass, Hex origin, int rotation, bool hasBuild, BuildMove build, bool isAuto = false, bool isSetup = false, bool isReserve = false,  int reserveIndex = -1, bool isLeft = false)
        {
            Player = player;
            IsPass = isPass;
            IsAuto = isAuto;
            IsSetup = isSetup;
            Origin = origin;
            Rotation = rotation;
            HasBuild = hasBuild;
            Build = build;
            IsReserve = isReserve;
            ReserveIndex = reserveIndex;
            IsLeft = isLeft;
        }

        public static TurnMove Pass(int player) => new TurnMove(player, true, default, 0, false, default);

        // The player left the game: eliminated, its buildings stay on the island
        public static TurnMove Left(int player) => new TurnMove(player, false, default, 0, false, default, isLeft: true);

        // Time ran out, the tile and build are picked by AutoTurn on every client
        public static TurnMove Auto(int player) => new TurnMove(player, false, default, 0, false, default, true);

        // A tile laid before the game starts, nothing is built
        public static TurnMove Setup(int player, Hex origin, int rotation) =>
            new TurnMove(player, false, origin, Normalize(rotation), false, default, false, true);

        public static TurnMove TileAndBuild(int player, Hex origin, int rotation, BuildMove build) =>
            new TurnMove(player, false, origin, Normalize(rotation), true, build);

        // The player could not build after the tile and is eliminated
        public static TurnMove TileOnly(int player, Hex origin, int rotation) =>
            new TurnMove(player, false, origin, Normalize(rotation), false, default);

        // A tile laid from 2-Hex tile deck
        public static TurnMove ReserveTile(int player, int reserveIndex, Hex origin, int rotation, BuildMove? build = null) =>
            new TurnMove(player, false, origin, Normalize(rotation), build.HasValue, build ?? default, isReserve: true, reserveIndex:  reserveIndex);
        
        static int Normalize(int rotation) => ((rotation % 6) + 6) % 6;

        public override string ToString()
        {
            if (IsPass) return $"{Player}@{PassText}";
            if (IsLeft) return $"{Player}@{LeftText}";
            if (IsAuto) return $"{Player}@{AutoText}";
            if (IsReserve)
            {
                string buildPart = HasBuild ? Build.ToString() : NoBuildText;
                return $"{Player}@r{ReserveIndex}:{Origin.Q},{Origin.R},{Rotation}|{buildPart}";
            }
            return $"{Player}@{Origin.Q},{Origin.R},{Rotation}|{(IsSetup ? SetupText : HasBuild ? Build.ToString() : NoBuildText)}";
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
            if (text == AutoText)
            {
                move = Auto(player);
                return true;
            }
            if (text == LeftText)
            {
                move = Left(player);
                return true;
            }

            if (text.StartsWith("r"))
            {
                int colon = text.IndexOf(':');
                if (colon <= 1 || !int.TryParse(text.Substring(1, colon - 1), out int resIndex)) return false;

                var resHalves = text.Substring(colon + 1).Split('|');
                if (resHalves.Length != 2) return false;

                var resTile = resHalves[0].Split(',');
                if (resTile.Length != 3
                    || !int.TryParse(resTile[0], out int rq) || !int.TryParse(resTile[1], out int rr)
                    || !int.TryParse(resTile[2], out int rRot))
                    return false;

                var resOrigin = new Hex(rq, rr);
                if (resHalves[1] == NoBuildText)
                {
                    move = ReserveTile(player, resIndex, resOrigin, rRot);
                    return true;
                }

                if (!BuildMove.TryParse(resHalves[1], out var resBuild)) return false;
                move = ReserveTile(player, resIndex, resOrigin, rRot, resBuild);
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
            if (halves[1] == SetupText)
            {
                move = Setup(player, origin, rotation);
                return true;
            }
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
