using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Core;
using Platuva.Game;
using Platuva.Map;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Platuva.UI
{
    // Accessibility (colour blindness): a symbol on every terrain hex of the island and of the tile being placed,
    // and the symbol of its owner's mythology over every building, so nothing depends only on colours.
    // Shown when GameSettings.ColorblindIcons is on. The art is in Resources/UI/Accessibility
    public class ColorblindMarkers : MonoBehaviour
    {
        public const string Folder = "UI/Accessibility/";
        // Player index -> mythology, same order as the HUD shields
        public static readonly string[] Mythologies = { "icone_grecque", "icone_indoue", "icone_egyptienne", "icone_viking" };

        const float TerrainSize = 0.8f;      // of the hex size
        const float OwnerSize = 0.8f;
        const float OwnerHeight = 0.95f;      // over the surface, of the hex size
        const float Lift = 0.05f;

        static bool hooked;
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        Board board;
        Settlements settlements;
        Transform root;
        readonly List<SpriteRenderer> terrainPool = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> ownerPool = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> ghostPool = new List<SpriteRenderer>();
        bool dirty = true;
        float builtAt;
        Camera cam;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += (scene, mode) => Spawn();
            }
            Spawn();
        }

        static void Spawn()
        {
            if (FindFirstObjectByType<ColorblindMarkers>() || !FindFirstObjectByType<GameLoop>()) return;
            new GameObject("ColorblindMarkers").AddComponent<ColorblindMarkers>();
        }

        public static Sprite Icon(string name)
        {
            if (!sprites.TryGetValue(name, out var sprite) || !sprite)
                sprites[name] = sprite = Resources.Load<Sprite>(Folder + name);
            return sprite;
        }

        public static Sprite MythologyIcon(int player) =>
            player >= 0 && player < Mythologies.Length ? Icon(Mythologies[player]) : null;

        // Matched on the biome asset name, the water flag as a last resort
        public static Sprite BiomeIcon(Biome biome)
        {
            if (!biome) return null;
            string name = biome.name.ToLowerInvariant();
            if (name.Contains("volcan")) return Icon("icone_volcan");
            if (name.Contains("jungle") || name.Contains("forest") || name.Contains("forêt")) return Icon("icone_jungle");
            if (name.Contains("clear") || name.Contains("clair") || name.Contains("meadow") || name.Contains("grass") || name.Contains("prair"))
                return Icon("icone_clairiere");
            if (name.Contains("sand") || name.Contains("sable") || name.Contains("desert")) return Icon("icone_sable");
            if (name.Contains("lake") || name.Contains("lac") || name.Contains("water") || biome.isWater) return Icon("icone_lac");
            if (name.Contains("rock") || name.Contains("roche") || name.Contains("stone") || name.Contains("mountain") || name.Contains("pierre"))
                return Icon("icone_roche");
            return null;
        }

        void Start()
        {
            var game = FindFirstObjectByType<GameLoop>();
            settlements = game && game.Settlements ? game.Settlements : FindFirstObjectByType<Settlements>();
            board = settlements ? settlements.Board : FindFirstObjectByType<Board>();
            cam = Camera.main;
            root = new GameObject("Icons").transform;
            root.SetParent(transform, false);
            if (board)
            {
                board.Changed += OnBoardChanged;
                board.Cleared += MarkDirty;
            }
            if (settlements) settlements.Changed += MarkDirty;
            GameSettings.Changed += MarkDirty;
        }

        void OnDestroy()
        {
            if (board)
            {
                board.Changed -= OnBoardChanged;
                board.Cleared -= MarkDirty;
            }
            if (settlements) settlements.Changed -= MarkDirty;
            GameSettings.Changed -= MarkDirty;
        }

        void OnBoardChanged(Hex[] hexes) => dirty = true;
        void MarkDirty() => dirty = true;

        void LateUpdate()
        {
            if (!board) return;
            bool on = GameSettings.ColorblindIcons;
            root.gameObject.SetActive(on);
            if (!on) return;
            if (!cam) cam = Camera.main;
            // The terrain height settles a little after a placement: rebuild again shortly after
            if (dirty || Time.unscaledTime - builtAt > 1f) Rebuild();
            UpdateGhost();
            FaceCamera(ownerPool);
        }

        void Rebuild()
        {
            dirty = false;
            builtAt = Time.unscaledTime;
            float size = board.HexSize;
            int terrains = 0, owners = 0;
            var buildings = settlements ? settlements.Buildings : null;
            foreach (var pair in board.Cells)
            {
                var hex = pair.Key;
                var sprite = BiomeIcon(pair.Value.Biome);
                bool built = buildings != null && buildings.TryGetValue(hex, out var building) && building.Count > 0;
                var surface = board.SurfacePoint(hex);
                var world = board.transform.TransformPoint(surface + Vector3.up * Lift);
                if (sprite)
                {
                    var icon = Take(terrainPool, terrains++, "Terrain");
                    icon.sprite = sprite;
                    // Moved to the front corner when a building stands in the middle
                    var offset = built ? new Vector3(0f, 0f, -0.52f * size) : Vector3.zero;
                    icon.transform.position = world + board.transform.TransformVector(offset);
                    icon.transform.rotation = board.transform.rotation * Quaternion.Euler(90f, 0f, 0f);
                    Scale(icon, size * (built ? TerrainSize * 0.7f : TerrainSize));
                }
                if (built && buildings.TryGetValue(hex, out var owned))
                {
                    var mark = MythologyIcon(owned.Owner);
                    if (!mark) continue;
                    var icon = Take(ownerPool, owners++, "Owner");
                    icon.sprite = mark;
                    icon.transform.position = board.transform.TransformPoint(surface + Vector3.up * (OwnerHeight * size));
                    Scale(icon, size * OwnerSize);
                }
            }
            Hide(terrainPool, terrains);
            Hide(ownerPool, owners);
        }

        // The tile being placed (and another player's ghost): one symbol on each of its hexes
        void UpdateGhost()
        {
            int used = 0;
            foreach (var tile in FindObjectsByType<Tile>(FindObjectsSortMode.None))
            {
                if (tile.name != "TileGhost" || !tile.isActiveAndEnabled) continue;
                // Two or three hexes: the reserve tiles have no volcano
                for (int i = 0; i < tile.Hexes.Length && i < tile.Biomes.Length; i++)
                {
                    var hex = tile.Hexes[i];
                    var sprite = BiomeIcon(tile.Biomes[i]);
                    if (!hex || !sprite || !hex.enabled) continue;
                    var bounds = hex.bounds;
                    var icon = Take(ghostPool, used++, "Ghost");
                    icon.sprite = sprite;
                    icon.transform.position = new Vector3(bounds.center.x, bounds.max.y + Lift, bounds.center.z);
                    icon.transform.rotation = board.transform.rotation * Quaternion.Euler(90f, 0f, 0f);
                    Scale(icon, board.HexSize * TerrainSize);
                }
            }
            Hide(ghostPool, used);
        }

        SpriteRenderer Take(List<SpriteRenderer> pool, int index, string name)
        {
            while (pool.Count <= index)
            {
                var go = new GameObject(name);
                go.transform.SetParent(root, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.sortingOrder = 10;
                pool.Add(renderer);
            }
            var icon = pool[index];
            icon.gameObject.SetActive(true);
            return icon;
        }

        static void Hide(List<SpriteRenderer> pool, int used)
        {
            for (int i = used; i < pool.Count; i++)
                if (pool[i].gameObject.activeSelf) pool[i].gameObject.SetActive(false);
        }

        // World size of the icon whatever the pixels per unit of its sprite
        static void Scale(SpriteRenderer icon, float worldSize)
        {
            float native = icon.sprite ? Mathf.Max(icon.sprite.bounds.size.x, 0.0001f) : 1f;
            icon.transform.localScale = Vector3.one * (worldSize / native);
        }

        void FaceCamera(List<SpriteRenderer> pool)
        {
            if (!cam) return;
            var rotation = cam.transform.rotation;
            foreach (var icon in pool)
                if (icon.gameObject.activeSelf) icon.transform.rotation = rotation;
        }
    }
}
