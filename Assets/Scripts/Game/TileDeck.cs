using System;
using System.Collections.Generic;

namespace Platuva.Game
{
   public class TileDeck
    {
        public const int DefaultSize = 48;

        public readonly struct Face
        {
            public readonly int TerrainA;
            public readonly int TerrainB;

            public Face(int terrainA, int terrainB)
            {
                TerrainA = terrainA;
                TerrainB = terrainB;
            }

            public override string ToString() => $"({TerrainA}, {TerrainB})";
        }

        readonly Face[] tiles;

        public int Count => tiles.Length;
        public Face this[int index] => tiles[index];

        public TileDeck(int terrainCount, int seed, int size = DefaultSize)
        {
            if (terrainCount < 1) throw new ArgumentException("Need at least one terrain", nameof(terrainCount));
            if (size < 0) throw new ArgumentException("Size can't be negative", nameof(size));

            // Every terrain shows up as evenly as possible over all the slots, then the slots are shuffled and paired
            var slots = new List<int>(size * 2);
            for (int i = 0; i < size * 2; i++) slots.Add(i % terrainCount + 1);

            var random = new Random32(seed);
            for (int i = slots.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }

            tiles = new Face[size];
            for (int i = 0; i < size; i++) tiles[i] = new Face(slots[i * 2], slots[i * 2 + 1]);
        }

        // Fixed tiles first (tutorial, starting volcanoes), then the usual shuffled ones up to size
        // Terrain 0 is the volcano, so Face(0, 0) is a tile of three volcanoes
        public TileDeck(IList<Face> first, int terrainCount, int seed, int size = DefaultSize)
        {
            var rest = new TileDeck(terrainCount, seed, Math.Max(0, size - first.Count));
            tiles = new Face[first.Count + rest.Count];
            for (int i = 0; i < first.Count; i++) tiles[i] = first[i];
            for (int i = 0; i < rest.Count; i++) tiles[first.Count + i] = rest[i];
        }

        public bool TryGet(int index, out Face face)
        {
            bool ok = index >= 0 && index < tiles.Length;
            face = ok ? tiles[index] : default;
            return ok;
        }

        public int Remaining(int drawn) => Math.Max(0, tiles.Length - drawn);

        // Stable text hash (FNV-1a), string.GetHashCode can change between runtimes
        public static int SeedFrom(string text)
        {
            unchecked
            {
                uint hash = 2166136261;
                foreach (char c in text ?? "")
                {
                    hash ^= c;
                    hash *= 16777619;
                }
                return (int)hash;
            }
        }

        // Small xorshift generator, written here so every client and platform gets the exact same numbers
        internal struct Random32
        {
            uint state;

            public Random32(int seed) => state = (uint)seed == 0 ? 0x9E3779B9 : (uint)seed;

            uint NextUInt()
            {
                state ^= state << 13;
                state ^= state >> 17;
                state ^= state << 5;
                return state;
            }

            public int Next(int max) => (int)(NextUInt() % (uint)max);
        }
    }
}
