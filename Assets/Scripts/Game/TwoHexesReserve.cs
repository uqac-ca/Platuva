using System;
using System.Collections.Generic;

namespace Platuva.Game
{
    // Unique deck of tiles with the number depending on the number of players (2 to 4),
    // Each tile consists of 2 random biomes and no duplicates
    
    public class TwoHexesReserve
    {
        public readonly struct Entry
        {
            public readonly int Index;
            public readonly int TerrainA;
            public readonly int TerrainB;

            public Entry(int index, int terrainA, int terrainB)
            {
                Index = index;
                TerrainA = terrainA;
                TerrainB = terrainB;
            }
        }
        
        readonly Entry[] entries;
        readonly bool[] taken;
        readonly bool[] usedByPlayer;
        readonly bool[] held;
        readonly bool[] heldByPlayer;
        
        public IReadOnlyList<Entry> Entries => entries;
        public int Count => entries.Length;

        public TwoHexesReserve(int terrainCount, int playerCount, int seed)
        {
            // Number of tiles depending on number of players
            int numTiles = Math.Clamp(playerCount, 2, 4);
            entries = new Entry[numTiles];
            taken = new bool[numTiles];
            held = new bool[numTiles];
            usedByPlayer = new bool[Math.Max(0, playerCount)];
            heldByPlayer = new bool[Math.Max(0, playerCount)];

            if (terrainCount < 1) return;
            
            // All pairs constructed without redundancy (possible identical biome on 2-hex)
            var candidates = new List<(int a, int b)>();
            for (int a = 1; a <= terrainCount; a++)
            {
                for (int b = a; b <= terrainCount; b++) 
                    candidates.Add((a, b));
            }
            
            // Pick "numTiles" random tiles but never the same
            var rng = new TileDeck.Random32(seed ^ unchecked((int)0x9E3779B9));
            for (int i = 0; i < numTiles && candidates.Count >0; i++)
            {
                int pick = rng.Next(candidates.Count);
                var chosen = candidates[pick];
                candidates.RemoveAt(pick);
                
                entries[i] = new Entry(i, chosen.a, chosen.b);
            }
        }
        
        // Check if last tile was taken from 2-Hex tiles deck
        public bool IsAvailable(int index) => 
            index >= 0 && index < entries.Length && !taken[index] && !held[index];
        
        // Check player's quota of 2-Hex tile 
        public bool CanPlayerUse(int player) =>
            player >= 0 && player < usedByPlayer.Length && !usedByPlayer[player] && !heldByPlayer[player];
        
        // Check if player hasn't used its 2-Hex tile 
        public bool CanPick(int player, int index) =>
            CanPlayerUse(player) && IsAvailable(index);

        public bool TryGet(int index, out Entry entry)
        {
            bool ok = index >= 0 && index < entries.Length;
            entry = ok ? entries[index] : default;
            return ok;
        }
        
        // Temporary hold while waiting for final move
        public void HoldTemporary(int player, int index)
        {
            if(index >= 0 && index < held.Length) held[index] = true;
            if (index >= 0 && player < heldByPlayer.Length) heldByPlayer[player] = true;
        }
        
        // Clear temporary holds 
        public void ClearTemporaryHold()
        {
            Array.Clear(held, 0, held.Length);
            Array.Clear(heldByPlayer, 0, heldByPlayer.Length);
        }
        // Tile taken and 2-Hex tile deck locked for player 
        public void Consume(int player, int index)
        {
            if(index >= 0 && index < taken.Length) taken[index] = true;

            if(index >= 0 && player < usedByPlayer.Length) usedByPlayer[player] = true;
        }
    }
}