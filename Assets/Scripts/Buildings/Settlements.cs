using System;
using System.Collections.Generic;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Buildings
{
    // Huts, temples and towers on the board, with the Platuva build rules
    // A village is a group of neighbor hexes holding buildings of the same player
    public class Settlements : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField] BiomeSet biomes;

        readonly Dictionary<Hex, Building> buildings = new Dictionary<Hex, Building>();
        readonly List<PlayerStock> stocks = new List<PlayerStock>();

        // Any building or tile change
        public event Action Changed;

        public Board Board => board;
        public IReadOnlyDictionary<Hex, Building> Buildings => buildings;
        public IReadOnlyList<PlayerStock> Stocks => stocks;
        public int PlayerCount => stocks.Count;

        // Player who won, -1 while the game goes on
        public int Winner
        {
            get
            {
                int alive = -1, aliveCount = 0;
                for (int i = 0; i < stocks.Count; i++)
                {
                    if (stocks[i].HasWon) return i;
                    if (stocks[i].Eliminated) continue;
                    alive = i;
                    aliveCount++;
                }
                return stocks.Count > 1 && aliveCount == 1 ? alive : -1;
            }
        }

        void OnEnable()
        {
            board.Changed += OnTilePlaced;
            board.Cleared += OnBoardCleared;
        }

        void OnDisable()
        {
            board.Changed -= OnTilePlaced;
            board.Cleared -= OnBoardCleared;
        }

        // No game: no buildings and no players, the stock panel hides
        public void End()
        {
            buildings.Clear();
            stocks.Clear();
            Changed?.Invoke();
        }

        public void Begin(int playerCount)
        {
            if (playerCount < 2 || playerCount > 4)
            {
                Debug.LogWarning("Number of player must be between 2 and 4");
                return;
            }
            buildings.Clear();
            stocks.Clear();
            for (int i = 0; i < playerCount; i++)
            {
                var color = (PlayerColor)i;
                stocks.Add(new PlayerStock(i, color));
            }
            Changed?.Invoke();
        }

        // Covered huts are destroyed and do not go back to the stock
        void OnTilePlaced(Hex[] placed)
        {
            foreach (var hex in placed) buildings.Remove(hex);
            Changed?.Invoke();
        }

        void OnBoardCleared()
        {
            if (stocks.Count > 0) Begin(stocks.Count);
            else End();
        }

        public bool IsFree(Hex hex) =>
            board.TryGetCell(hex, out var cell) && cell.Biome != biomes.volcano && !buildings.ContainsKey(hex);

        // Tiles can't cover temples, towers or a whole village, a single hut village included
        public bool CanCover(Hex[] cells) => CanCover(cells, out _);

        public bool CanCover(Hex[] cells, out string reason)
        {
            reason = null;
            var covered = new HashSet<Hex>(cells);
            foreach (var hex in cells)
            {
                if (!buildings.TryGetValue(hex, out var building)) continue;
                if (building.Type != BuildingType.Hut)
                {
                    reason = $"Can't cover a {building.Type.ToString().ToLower()}";
                    return false;
                }

                var village = SettlementAt(hex);
                if (covered.IsSupersetOf(village))
                {
                    reason = village.Count == 1 ? "Can't cover a village of a single hut" : "Can't cover a whole village";
                    return false;
                }
            }
            return true;
        }

        public HashSet<Hex> SettlementAt(Hex start)
        {
            var result = new HashSet<Hex>();
            if (!buildings.TryGetValue(start, out var first)) return result;

            var open = new Stack<Hex>();
            result.Add(start);
            open.Push(start);
            while (open.Count > 0)
            {
                var hex = open.Pop();
                foreach (var dir in Hex.Directions)
                {
                    var next = hex + dir;
                    if (buildings.TryGetValue(next, out var building) && building.Owner == first.Owner && result.Add(next))
                        open.Push(next);
                }
            }
            return result;
        }

        // Every village of the player
        public List<HashSet<Hex>> VillagesOf(int player)
        {
            var list = new List<HashSet<Hex>>();
            var seen = new HashSet<Hex>();
            foreach (var pair in buildings)
            {
                if (pair.Value.Owner != player || seen.Contains(pair.Key)) continue;
                var settlement = SettlementAt(pair.Key);
                seen.UnionWith(settlement);
                list.Add(settlement);
            }
            return list;
        }

        // Distinct villages of the player touching the hex, in direction order
        public List<HashSet<Hex>> AdjacentSettlements(int player, Hex hex)
        {
            var list = new List<HashSet<Hex>>();
            foreach (var dir in Hex.Directions)
            {
                var next = hex + dir;
                if (!buildings.TryGetValue(next, out var building) || building.Owner != player) continue;
                if (list.Exists(s => s.Contains(next))) continue;
                list.Add(SettlementAt(next));
            }
            return list;
        }

        bool Has(HashSet<Hex> settlement, BuildingType type)
        {
            foreach (var hex in settlement)
                if (buildings[hex].Type == type) return true;
            return false;
        }

        // Free hexes of the biome touching the village, not the ones further away
        List<Hex> ExtensionTargets(HashSet<Hex> settlement, Biome biome)
        {
            var targets = new HashSet<Hex>();
            foreach (var hex in settlement)
            {
                foreach (var dir in Hex.Directions)
                {
                    var next = hex + dir;
                    if (IsFree(next) && board.Cells[next].Biome == biome) targets.Add(next);
                }
            }
            return new List<Hex>(targets);
        }

        int HutCost(List<Hex> targets)
        {
            int cost = 0;
            foreach (var hex in targets) cost += board.LevelAt(hex);
            return cost;
        }

        // Hexes that receive a building, false when the move breaks a rule
        public bool TryResolve(int player, BuildMove move, out List<Hex> targets)
        {
            targets = new List<Hex>();
            if (player < 0 || player >= stocks.Count) return false;

            var stock = stocks[player];
            var hex = move.Hex;
            if (stock.Eliminated || stock.Left(move.Type) == 0 || !IsFree(hex)) return false;

            switch (move.Type)
            {
                case BuildingType.Hut when !move.Expand:
                    // A single hut on level 1, anywhere: a new village, or joined to the villages it touches
                    if (board.LevelAt(hex) != 1) return false;
                    break;

                case BuildingType.Hut:
                    // Expansion of a village touching the hex over the terrain of the hex,
                    // the first village that can afford it when the hex touches several
                    foreach (var settlement in AdjacentSettlements(player, hex))
                    {
                        var area = ExtensionTargets(settlement, board.Cells[hex].Biome);
                        if (HutCost(area) > stock.Huts) continue;
                        targets = area;
                        return true;
                    }
                    return false;

                case BuildingType.Temple:
                    if (!AdjacentSettlements(player, hex).Exists(s => s.Count >= 3 && !Has(s, BuildingType.Temple))) return false;
                    break;

                case BuildingType.Tower:
                    if (board.LevelAt(hex) < 3 || !AdjacentSettlements(player, hex).Exists(s => !Has(s, BuildingType.Tower))) return false;
                    break;
            }

            targets.Add(hex);
            return true;
        }

        public bool Apply(int player, BuildMove move)
        {
            if (!TryResolve(player, move, out var targets)) return false;

            var type = move.Type;
            foreach (var hex in targets)
            {
                int count = type == BuildingType.Hut ? board.LevelAt(hex) : 1;
                buildings[hex] = new Building { Owner = player, Type = type, Count = count };
                stocks[player].Take(type, count);
            }
            Changed?.Invoke();
            return true;
        }

        // A player who can't build after placing a tile is out
        public bool CanBuildAnything(int player)
        {
            foreach (var hex in board.Cells.Keys)
            {
                if (!IsFree(hex)) continue;
                if (TryResolve(player, BuildMove.Expansion(hex), out _)) return true;
                for (int type = 0; type <= (int)BuildingType.Tower; type++)
                    if (TryResolve(player, new BuildMove((BuildingType)type, hex), out _)) return true;
            }
            return false;
        }

        public void Eliminate(int player)
        {
            stocks[player].Eliminated = true;
            Changed?.Invoke();
        }
    }
}
