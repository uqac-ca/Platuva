using Platuva.Buildings;
using Platuva.Map;

namespace Platuva.Game
{
    // What the player of the current turn is doing, shown live to the others before the move is sent
    // "turn/h/q,r,rot/"        tile hovered at that pose
    // "turn/l/q,r,rot/"        tile placed, choosing the build
    // "turn/l/q,r,rot/build"   tile placed, build hovered (BuildMove text)
    // turn is the number of moves in the log, so a value left from an older turn is ignored
    public readonly struct LiveTurn
    {
        public readonly int Turn;
        public readonly bool Locked;
        public readonly Hex Origin;
        public readonly int Rotation;
        public readonly bool HasBuild;
        public readonly BuildMove Build;
        public readonly int ReserveIndex;
        public bool IsReserve => ReserveIndex >= 0;

        LiveTurn(int turn, bool locked, Hex origin, int rotation, bool hasBuild, BuildMove build,  int reserveIndex)
        {
            Turn = turn;
            Locked = locked;
            Origin = origin;
            Rotation = rotation;
            HasBuild = hasBuild;
            Build = build;
            ReserveIndex = reserveIndex;
        }

        public static LiveTurn Hover(int turn, Hex origin, int rotation, int reserveIndex = -1) => new LiveTurn(turn, false, origin, rotation, false, default, reserveIndex);

        public static LiveTurn Placed(int turn, Hex origin, int rotation, int reserveIndex = -1) => new LiveTurn(turn, true, origin, rotation, false, default, reserveIndex);

        public static LiveTurn Placed(int turn, Hex origin, int rotation, BuildMove build, int reserveIndex = -1) => new LiveTurn(turn, true, origin, rotation, true, build, reserveIndex);

        public override string ToString()
        {
            string pose = IsReserve 
                ? $"r{ReserveIndex}:{Origin.Q}, {Origin.R},{Rotation}"
                : $"{Origin.Q},  {Origin.R}, {Rotation}";
            return $"{Turn}/{(Locked ? "l" : "h")}/{pose}/{(HasBuild ? Build.ToString() : "")}";
        }

        public static bool TryParse(string text, out LiveTurn live)
        {
            live = default;
            if (string.IsNullOrEmpty(text)) return false;

            var parts = text.Split('/');
            if (parts.Length != 4 || !int.TryParse(parts[0], out int turn) || (parts[1] != "h" && parts[1] != "l")) return false;

            string poseText = parts[2];
            int reserveIndex = -1;
            if (poseText.StartsWith("r"))
            {
                int colon = poseText.IndexOf(":");
                if (colon <= 1 || !int.TryParse(poseText.Substring(1, colon - 1), out reserveIndex) || reserveIndex < 0)
                    return false;
                poseText = poseText.Substring(colon + 1);
            }
            var pose = poseText.Split(',');
            if (pose.Length != 3
                || !int.TryParse(pose[0], out int q) || !int.TryParse(pose[1], out int r) || !int.TryParse(pose[2], out int rotation))
                return false;
            rotation = ((rotation % 6) + 6) % 6;

            bool locked = parts[1] == "l";
            if (parts[3] == "")
            {
                live = new LiveTurn(turn, locked, new Hex(q, r), rotation, false, default, reserveIndex);
                return true;
            }
            if (!locked || !BuildMove.TryParse(parts[3], out var build)) return false;
            live = new LiveTurn(turn, true, new Hex(q, r), rotation, true, build, reserveIndex);
            return true;
        }
    }
}
