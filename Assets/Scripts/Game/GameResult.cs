using System.Collections.Generic;
using Platuva.Buildings;

namespace Platuva.Game
{
    // Final ranking (Taluva rules): the winner first, then most temples placed, then towers, then huts
    // Huts lost under a tile still count as placed, players who are out come last
    public static class GameResult
    {
        public static int Placed(PlayerStock stock, BuildingType type) => type switch
        {
            BuildingType.Tower => PlayerStock.StartTowers - stock.Towers,
            BuildingType.Temple => PlayerStock.StartTemples - stock.Temples,
            _ => PlayerStock.StartHuts - stock.Huts
        };

        public static List<int> Ranking(IReadOnlyList<PlayerStock> stocks, int winner)
        {
            var order = new List<int>();
            for (int i = 0; i < stocks.Count; i++) order.Add(i);

            order.Sort((a, b) =>
            {
                if (a == winner || b == winner) return a == winner ? -1 : 1;
                if (stocks[a].Eliminated != stocks[b].Eliminated) return stocks[a].Eliminated ? 1 : -1;
                foreach (var type in new[] { BuildingType.Temple, BuildingType.Tower, BuildingType.Hut })
                {
                    int diff = Placed(stocks[b], type) - Placed(stocks[a], type);
                    if (diff != 0) return diff;
                }
                return a - b;
            });
            return order;
        }

        // True when the two players end with the same temples, towers and huts
        public static bool Tied(PlayerStock a, PlayerStock b) =>
            a.Eliminated == b.Eliminated
            && a.Towers == b.Towers && a.Temples == b.Temples && a.Huts == b.Huts;

        // Every building placed during the game (huts counted one by one, including those crushed since)
        public static int BuildingsPlaced(PlayerStock stock) =>
            Placed(stock, BuildingType.Hut) + Placed(stock, BuildingType.Temple) + Placed(stock, BuildingType.Tower);
    }

    // What each player did during the game, for the end screen
    // Counted by GameLoop as the tiles go down, and rebuilt with the board from the log,
    // so every machine shows the same numbers
    public class GameStats
    {
        int[] tiles = new int[0];
        int[] destroyed = new int[0];
        int[] lost = new int[0];
        // crushed[by, owner]: huts of "owner" covered by the tiles of "by"
        int[,] crushed = new int[0, 0];

        public int PlayerCount => tiles.Length;

        public void Reset(int players)
        {
            tiles = new int[players];
            destroyed = new int[players];
            lost = new int[players];
            crushed = new int[players, players];
        }

        public void TilePlaced(int player)
        {
            if (Valid(player)) tiles[player]++;
        }

        // A tile of "by" covered "count" huts of "owner": a kill when they belong to someone else
        public void HutsCrushed(int by, int owner, int count)
        {
            if (Valid(owner)) lost[owner] += count;
            if (owner == by || !Valid(by) || !Valid(owner)) return;
            destroyed[by] += count;
            crushed[by, owner] += count;
        }

        public int Tiles(int player) => Valid(player) ? tiles[player] : 0;
        // Huts of the other players crushed under this player's tiles
        public int HutsDestroyed(int player) => Valid(player) ? destroyed[player] : 0;
        // Huts of this player crushed by anyone (himself included)
        public int HutsLost(int player) => Valid(player) ? lost[player] : 0;
        // Huts of "owner" crushed by "by"
        public int HutsCrushedBy(int by, int owner) => Valid(by) && Valid(owner) ? crushed[by, owner] : 0;

        // The opponents this player crushed the most huts of (several on a tie, empty when none)
        public List<int> FavoriteTargets(int player) =>
            Valid(player) ? Best(PlayerCount, other => other == player ? 0 : crushed[player, other]) : new List<int>();

        // The opponents who crushed the most huts of this player (several on a tie, empty when none)
        public List<int> WorstEnemies(int player) =>
            Valid(player) ? Best(PlayerCount, other => other == player ? 0 : crushed[other, player]) : new List<int>();

        // Players with the highest value (several on a tie), empty when nobody scored
        public static List<int> Best(int players, System.Func<int, int> value)
        {
            var best = new List<int>();
            int top = 0;
            for (int p = 0; p < players; p++)
            {
                int v = value(p);
                if (v <= 0 || v < top) continue;
                if (v > top) best.Clear();
                top = v;
                best.Add(p);
            }
            return best;
        }

        bool Valid(int player) => player >= 0 && player < tiles.Length;
    }
}
