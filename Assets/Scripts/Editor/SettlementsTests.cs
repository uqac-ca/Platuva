using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using Platuva.Buildings;
using Platuva.Map;
using UnityEditor;
using UnityEngine;

namespace Platuva.Editor
{
    // Window > General > Test Runner > EditMode
    public class SettlementsTests
    {
        readonly List<Object> created = new List<Object>();
        Board board;
        Settlements settlements;
        BiomeSet set;
        Biome volcano, a, b;

        [SetUp]
        public void SetUp()
        {
            volcano = Make<Biome>();
            a = Make<Biome>();
            b = Make<Biome>();
            set = Make<BiomeSet>();
            set.volcano = volcano;
            set.terrains = new[] { a, b };

            var go = new GameObject("Board");
            created.Add(go);
            board = go.AddComponent<Board>();
            settlements = go.AddComponent<Settlements>();
            var serialized = new SerializedObject(settlements);
            serialized.FindProperty("board").objectReferenceValue = board;
            serialized.FindProperty("biomes").objectReferenceValue = set;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Edit mode does not call OnEnable on its own
            typeof(Settlements).GetMethod("OnEnable", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(settlements, null);
            settlements.Begin(2);
        }

        [TearDown]
        public void TearDown()
        {
            foreach (var obj in created) Object.DestroyImmediate(obj);
            created.Clear();
        }

        T Make<T>() where T : ScriptableObject
        {
            var obj = ScriptableObject.CreateInstance<T>();
            created.Add(obj);
            return obj;
        }

        void Place(int q, int r, int rotation, Biome first, Biome second)
        {
            var go = new GameObject("Tile");
            created.Add(go);
            var renderers = new MeshRenderer[3];
            for (int i = 0; i < 3; i++)
            {
                var hex = new GameObject("Hex" + i);
                hex.transform.SetParent(go.transform);
                renderers[i] = hex.AddComponent<MeshRenderer>();
            }

            var tile = go.AddComponent<Tile>();
            var serialized = new SerializedObject(tile);
            var hexes = serialized.FindProperty("hexes");
            for (int i = 0; i < 3; i++) hexes.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            serialized.ApplyModifiedPropertiesWithoutUndo();

            tile.SetBiomes(volcano, first, second);
            board.Place(tile, new Hex(q, r), rotation);
        }

        static BuildMove Move(BuildingType type, int q, int r) => new BuildMove(type, new Hex(q, r));
        static BuildMove Expand(int q, int r) => BuildMove.Expansion(new Hex(q, r));

        // A at (1,0) (1,-1) (2,0) (2,1), B at (1,1) (0,2), volcanoes at (0,0) (3,0) (1,2)
        void Island()
        {
            Place(0, 0, 0, a, a);
            Place(3, 0, 3, a, a);
            Place(1, 2, 2, b, b);
        }

        [Test]
        public void FoundOnlyOnFreeLevelOneHex()
        {
            Island();
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Hut, 0, 0)), "volcano");
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Hut, 5, 5)), "no tile");
            Assert.IsTrue(settlements.Apply(0, Move(BuildingType.Hut, 1, 0)));
            Assert.IsFalse(settlements.Apply(1, Move(BuildingType.Hut, 1, 0)), "already built");
            Assert.AreEqual(19, settlements.Stocks[0].Huts);
        }

        [Test]
        public void ExtendFillsOnlyTouchingHexes()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            Assert.IsTrue(settlements.Apply(0, Expand(2, 0)));

            foreach (var hex in new[] { new Hex(1, -1), new Hex(2, 0) })
                Assert.IsTrue(settlements.Buildings.ContainsKey(hex), hex.ToString());
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(2, 1)), "same terrain but not touching the village");
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(1, 1)), "other terrain");
            Assert.AreEqual(17, settlements.Stocks[0].Huts);
        }

        [Test]
        public void HutNextToOtherPlayerFoundsInstead()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            Assert.IsTrue(settlements.Apply(1, Move(BuildingType.Hut, 2, 0)));
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(2, 1)), "no extension of someone else's village");
            Assert.AreEqual(19, settlements.Stocks[1].Huts);
        }

        [Test]
        public void HutNextToOwnVillageJoinsIt()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            Assert.IsTrue(settlements.Apply(0, Move(BuildingType.Hut, 2, 0)));
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(1, -1)), "a hut is a single hut, not an expansion");
            Assert.AreEqual(2, settlements.SettlementAt(new Hex(1, 0)).Count);
            Assert.AreEqual(18, settlements.Stocks[0].Huts);
        }

        [Test]
        public void ExpandNeedsOwnVillage()
        {
            Island();
            Assert.IsFalse(settlements.Apply(0, Expand(1, 0)), "no village");
            settlements.Apply(1, Move(BuildingType.Hut, 1, 0));
            Assert.IsFalse(settlements.Apply(0, Expand(2, 0)), "someone else's village");
        }

        [Test]
        public void HutAwayFromVillageNeedsLevelOne()
        {
            for (int i = 0; i < 2; i++) Place(5, 0, 0, a, a);
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Hut, 6, 0)));
        }

        [Test]
        public void TempleNeedsVillageOfThreeWithoutTemple()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Temple, 1, 1)), "village too small");

            settlements.Apply(0, Expand(2, 0));
            Assert.IsTrue(settlements.Apply(0, Move(BuildingType.Temple, 1, 1)));
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Temple, 0, 2)), "village has a temple");
            Assert.AreEqual(2, settlements.Stocks[0].Temples);
        }

        [Test]
        public void TowerNeedsLevelThree()
        {
            // Three stacked tiles: A at (6,0) (6,-1) on level 3
            for (int i = 0; i < 3; i++) Place(5, 0, 0, a, a);
            // A at (7,0) (7,1) on level 1
            Place(8, 0, 3, a, a);

            settlements.Apply(0, Move(BuildingType.Hut, 7, 0));
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Tower, 7, 1)), "level 1");
            Assert.IsTrue(settlements.Apply(0, Move(BuildingType.Tower, 6, 0)));
            Assert.IsFalse(settlements.Apply(0, Move(BuildingType.Tower, 6, -1)), "village has a tower");
        }

        [Test]
        public void ExtendPutsLevelHutsPerHex()
        {
            for (int i = 0; i < 3; i++) Place(5, 0, 0, a, a);
            Place(8, 0, 3, a, a);

            settlements.Apply(0, Move(BuildingType.Hut, 7, 0));
            Assert.IsTrue(settlements.Apply(0, Expand(7, 1)));
            // (6,0) on level 3 and (7,1) on level 1 touch (7,0), (6,-1) does not
            Assert.AreEqual(3, settlements.Buildings[new Hex(6, 0)].Count);
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(6, -1)));
            Assert.AreEqual(19 - 4, settlements.Stocks[0].Huts);
        }

        [Test]
        public void CoveringHutsRules()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            var cells = Tile.Cells(new Hex(0, 0), 0);
            Assert.IsFalse(settlements.CanCover(cells), "whole village");

            settlements.Apply(0, Expand(2, 0));
            settlements.Apply(0, Move(BuildingType.Temple, 1, 1));
            Assert.IsTrue(settlements.CanCover(cells));
            Assert.IsFalse(settlements.CanCover(Tile.Cells(new Hex(1, 2), 2)), "temple");

            Place(0, 0, 0, b, b);
            Assert.IsFalse(settlements.Buildings.ContainsKey(new Hex(1, 0)), "covered hut is destroyed");
            Assert.IsTrue(settlements.Buildings.ContainsKey(new Hex(2, 0)));
        }

        [Test]
        public void SingleHutVillageCannotBeCovered()
        {
            Island();
            settlements.Apply(0, Move(BuildingType.Hut, 1, 0));
            // Any tile touching (1,0) covers the whole village
            Assert.IsFalse(settlements.CanCover(Tile.Cells(new Hex(1, 0), 0), out string reason));
            Assert.AreEqual("Impossible de recouvrir un village d'une seule hutte", reason);
            Assert.IsTrue(settlements.CanCover(Tile.Cells(new Hex(2, 0), 0)), "tile next to the hut");
        }

        [Test]
        public void TwoEmptyKindsWin()
        {
            var stock = settlements.Stocks[1];
            stock.Temples = 0;
            Assert.AreEqual(-1, settlements.Winner);
            stock.Towers = 0;
            Assert.AreEqual(1, settlements.Winner);
        }

        [Test]
        public void LastPlayerStandingWins()
        {
            settlements.Eliminate(0);
            Assert.AreEqual(1, settlements.Winner);
        }

        [Test]
        public void MoveRoundTrip()
        {
            var move = Move(BuildingType.Temple, -3, 4);
            Assert.IsTrue(BuildMove.TryParse(move.ToString(), out var parsed));
            Assert.AreEqual(move.Type, parsed.Type);
            Assert.AreEqual(move.Hex, parsed.Hex);
            Assert.IsFalse(BuildMove.TryParse("9,0,0", out _));

            var expand = Expand(2, -1);
            Assert.IsTrue(BuildMove.TryParse(expand.ToString(), out parsed));
            Assert.IsTrue(parsed.Expand);
            Assert.AreEqual(BuildingType.Hut, parsed.Type);
            Assert.AreEqual(expand.Hex, parsed.Hex);
        }
    }
}
