using System.Collections.Generic;
using Platuva.Buildings;

namespace Platuva.Game
{
    // Final ranking: the winner first, then most towers placed, then temples, then huts, players who are out last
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
                foreach (var type in new[] { BuildingType.Tower, BuildingType.Temple, BuildingType.Hut })
                {
                    int diff = Placed(stocks[b], type) - Placed(stocks[a], type);
                    if (diff != 0) return diff;
                }
                return a - b;
            });
            return order;
        }

        // True when the two players end with the same towers, temples and huts
        public static bool Tied(PlayerStock a, PlayerStock b) =>
            a.Eliminated == b.Eliminated
            && a.Towers == b.Towers && a.Temples == b.Temples && a.Huts == b.Huts;
    }
}
