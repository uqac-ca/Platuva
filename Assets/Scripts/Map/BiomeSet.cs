using System;
using UnityEngine;

namespace Platuva.Map
{
    [CreateAssetMenu(menuName = "Platuva/Biome Set")]
    public class BiomeSet : ScriptableObject
    {
        public Biome volcano;
        public Biome[] terrains;

        public int Count => terrains.Length + 1;
        public Biome this[int index] => index == 0 ? volcano : terrains[index - 1];

        public int IndexOf(Biome biome) => biome == volcano ? 0 : Array.IndexOf(terrains, biome) + 1;
        public Biome RandomTerrain() => terrains[UnityEngine.Random.Range(0, terrains.Length)];
    }
}
