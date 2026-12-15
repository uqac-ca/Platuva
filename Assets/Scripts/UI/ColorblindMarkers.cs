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
    // turned to the camera like the symbols over the buildings (out of the crater on a volcano),
    // and the symbol of its owner's mythology over every building, so nothing depends only on colours.
    // Shown when GameSettings.ColorblindIcons is on. The art is in Resources/UI/Accessibility
    public class ColorblindMarkers : MonoBehaviour
    {
        public const string Folder = "UI/Accessibility/";
        // Player index -> mythology, same order as the HUD shields
        public static readonly string[] Mythologies = { "icone_grecque", "icone_indoue", "icone_egyptienne", "icone_viking" };

        const float TerrainSize = 0.8f;      // of the hex size
        const float OwnerSize = 0.75f;
        // Gap between the top of a building and its owner icon, of the hex size
        const float OwnerGap = 0.08f;
        // The owner icon is also pushed this far up the screen (of the hex size), past the building's own footprint,
        // so it sits over the building and never hides it, whatever the angle of the camera
        const float OwnerReach = 0.32f;
        // Used when the building view is missing: icon height over the ground, of the hex size
        const float OwnerHeight = 0.95f;
        const float Lift = 0.05f;
        // A terrain symbol moves this far towards the camera (of the hex size) when something sits in the middle
        // of its hex: a building, or the crater of a volcano
        const float BuiltShift = 0.52f;
        const float VolcanoShift = 0.45f;

        static bool hooked;
        static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

        // Where an icon stands, in board space, and how big it is. All icons face the camera (billboards),
        // so their height and their side shift follow it every frame
        struct Anchor
        {
            public Hex Hex;
            public Vector3 Point;     // middle of the hex on the ground, or top of the building
            public float Shift;       // towards the camera, in world units
            public float Ground;      // ground height under the shifted point
            public float Half;        // half of the icon size
            public float Gap;         // empty space under the icon
        }

        Board board;
        Settlements settlements;
        BuildingView buildingView;
        Transform root;
        readonly List<SpriteRenderer> terrainPool = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> ownerPool = new List<SpriteRenderer>();
        readonly List<SpriteRenderer> ghostPool = new List<SpriteRenderer>();
        readonly List<Anchor> terrainAnchors = new List<Anchor>();
        readonly List<Anchor> ownerAnchors = new List<Anchor>();
        bool dirty = true;
        float builtAt;
        Camera cam;
        // Camera direction the shifted ground heights were measured for
        Vector3 measuredFor;
        bool remeasure = true;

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

        static bool IsVolcano(Biome biome) => biome && biome.name.ToLowerInvariant().Contains("volcan");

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
            buildingView = FindFirstObjectByType<BuildingView>();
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
            if (!cam) return;
            // The terrain height settles a little after a placement, and the buildings are rebuilt after
            // the board changes: rebuild again shortly after
            if (dirty || Time.unscaledTime - builtAt > 1f) Rebuild();
            Place();
            UpdateGhost();
        }

        void Rebuild()
        {
            dirty = false;
            builtAt = Time.unscaledTime;
            float size = board.HexSize;
            int terrains = 0, owners = 0;
            terrainAnchors.Clear();
            ownerAnchors.Clear();
            var buildings = settlements ? settlements.Buildings : null;
            foreach (var pair in board.Cells)
            {
                var hex = pair.Key;
                var biome = pair.Value.Biome;
                var sprite = BiomeIcon(biome);
                bool built = buildings != null && buildings.TryGetValue(hex, out var building) && building.Count > 0;
                var surface = board.SurfacePoint(hex);
                if (sprite)
                {
                    var icon = Take(terrainPool, terrains++, "Terrain");
                    icon.sprite = sprite;
                    float worldSize = size * (built ? TerrainSize * 0.7f : TerrainSize);
                    Scale(icon, worldSize);
                    // Out of the middle when a building stands there, and out of the crater of a volcano
                    float shift = built ? BuiltShift : IsVolcano(biome) ? VolcanoShift : 0f;
                    terrainAnchors.Add(new Anchor { Hex = hex, Point = surface, Shift = shift * size, Ground = surface.y, Half = worldSize * 0.5f, Gap = Lift });
                }
                if (built && buildings.TryGetValue(hex, out var owned))
                {
                    var mark = MythologyIcon(owned.Owner);
                    if (!mark) continue;
                    var icon = Take(ownerPool, owners++, "Owner");
                    icon.sprite = mark;
                    Scale(icon, size * OwnerSize);
                    // Over the real top of the building, temples and towers are much taller than huts
                    var top = buildingView && buildingView.TryGetTop(hex, out float y)
                        ? new Vector3(surface.x, y, surface.z)
                        : surface + Vector3.up * (OwnerHeight * size - size * OwnerSize * 0.5f);
                    ownerAnchors.Add(new Anchor { Hex = hex, Point = top, Ground = top.y, Half = size * OwnerSize * 0.5f, Gap = OwnerGap * size });
                }
            }
            Hide(terrainPool, terrains);
            Hide(ownerPool, owners);
            remeasure = true;
        }

        // Every frame: icons turned to the camera, standing on their point
        void Place()
        {
            var boardTransform = board.transform;
            var rotation = cam.transform.rotation;
            // Towards the camera on the ground plane, and how much of an icon's height stands up on screen
            var toCamera = boardTransform.InverseTransformDirection(-cam.transform.forward);
            toCamera.y = 0f;
            toCamera = toCamera.sqrMagnitude > 0.0001f ? toCamera.normalized : Vector3.back;
            var cameraUp = boardTransform.InverseTransformDirection(cam.transform.up);
            float upright = Mathf.Abs(cameraUp.y);
            // Up the screen, on the ground plane: none when the camera looks level, all of it from straight above
            var screenUp = new Vector3(cameraUp.x, 0f, cameraUp.z);

            // The ground under the shifted icons is measured again only when the camera turned
            bool measure = remeasure || Vector3.Angle(toCamera, measuredFor) > 3f;
            if (measure)
            {
                measuredFor = toCamera;
                remeasure = false;
            }

            for (int i = 0; i < terrainAnchors.Count && i < terrainPool.Count; i++)
            {
                var anchor = terrainAnchors[i];
                var point = anchor.Point + toCamera * anchor.Shift;
                if (anchor.Shift > 0f && measure)
                {
                    anchor.Ground = board.GroundY(anchor.Hex, point);
                    terrainAnchors[i] = anchor;
                }
                point.y = anchor.Ground + anchor.Gap + anchor.Half * upright;
                var icon = terrainPool[i];
                icon.transform.SetPositionAndRotation(boardTransform.TransformPoint(point), rotation);
            }

            for (int i = 0; i < ownerAnchors.Count && i < ownerPool.Count; i++)
            {
                var anchor = ownerAnchors[i];
                var point = anchor.Point + Vector3.up * anchor.Gap + cameraUp * anchor.Half + screenUp * (OwnerReach * board.HexSize);
                ownerPool[i].transform.SetPositionAndRotation(boardTransform.TransformPoint(point), rotation);
            }
        }

        // The tile being placed (and another player's ghost): one symbol on each of its hexes
        void UpdateGhost()
        {
            int used = 0;
            var rotation = cam.transform.rotation;
            var toCamera = -cam.transform.forward;
            toCamera.y = 0f;
            toCamera = toCamera.sqrMagnitude > 0.0001f ? toCamera.normalized : Vector3.back;
            float upright = Mathf.Abs(cam.transform.up.y);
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
                    float worldSize = board.HexSize * TerrainSize;
                    Scale(icon, worldSize);
                    float shift = IsVolcano(tile.Biomes[i]) ? VolcanoShift * board.HexSize : 0f;
                    var position = new Vector3(bounds.center.x, bounds.max.y + Lift + worldSize * 0.5f * upright, bounds.center.z)
                        + toCamera * shift;
                    icon.transform.SetPositionAndRotation(position, rotation);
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
    }
}
