using Platuva.Map;
using Platuva.Game;
using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Buildings
{
    // Huts, temples and towers use their models when assigned, else placeholder shapes
    public class BuildingView : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");
        // Share of the player color mixed into textured models. The pieces in Models/Pieces (Hutte, Temple, Tour)
        // have grey detail textures, so the player color is their whole base color
        const float ModelTint = 1f;
        // Darkest base color of a textured model, so the black player still shows the details
        const float MinModelBrightness = 0.14f;

        [SerializeField] Settlements settlements;

        [SerializeField] float lift = 0.02f;

        [Header("Models")]
        [Tooltip("Model of a hut, standing on y = 0 and centered. Cubes when empty")]
        [SerializeField] GameObject hutModel;
        [Tooltip("Width of one hut on the tile, several share the hex. Keep it under the tower (0.5) and the temple (1.2)")]
        [SerializeField] float hutSize = 0.45f;
        // Radius of the ring of huts sharing a hex, in hut widths: 4 huts of 0.45, even turned diagonally,
        // stay apart (0.64 between centers) and inside the hex (0.77 out of 0.87)
        const float HutRing = 1f;
        [Tooltip("Model of a temple, standing on y = 0 and centered. Domed disc when empty")]
        [SerializeField] GameObject templeModel;
        [Tooltip("Width of a temple on the tile")]
        [SerializeField] float templeSize = 1.2f;
        [Tooltip("Model of a tower, standing on y = 0 and centered, its base 1 unit wide. Cylinder when empty")]
        [SerializeField] GameObject towerModel;
        [Tooltip("Width of the tower base on the tile")]
        [SerializeField] float towerSize = 0.5f;

        Transform root;
        bool dirty = true;
        readonly HashSet<Hex> pendingAnimations = new HashSet<Hex>();

        public Color PlayerColor(int player)
        {
            if (player < 0 || player >= settlements.Stocks.Count) return UnityEngine.Color.gray;
            return ColorOf(settlements.Stocks[player].Color);
        }

        // The color of a seat, also used outside the Game scene (lobby chat)
        public static Color ColorOf(Buildings.PlayerColor color)
        {
            return color switch
            {
                Buildings.PlayerColor.Purple => new UnityEngine.Color(0.6f, 0.25f, 0.85f),
                Buildings.PlayerColor.Orange => new UnityEngine.Color(1f, 0.5f, 0.05f),
                Buildings.PlayerColor.White => UnityEngine.Color.white,
                Buildings.PlayerColor.Black => UnityEngine.Color.black, 
                _ => UnityEngine.Color.white
            };
        }

        void Awake()
        {
            root = new GameObject("Buildings").transform;
            root.SetParent(settlements.Board.transform, false);
        }

        void OnEnable()
        {
            settlements.Changed += MarkDirty;
            GameEffectsEvents.BuildingPlaced += OnBuildingPlaced;
        }

        void OnDisable()
        {
            settlements.Changed -= MarkDirty;
            GameEffectsEvents.BuildingPlaced -= OnBuildingPlaced;
        }

        void MarkDirty() => dirty = true;

        void OnBuildingPlaced(BuildingPlacedEvent e)
        {
            if(e.IsReplay || e.Targets == null) return;
            for(int i = 0; i < e.Targets.Count; i++) pendingAnimations.Add(e.Targets[i]);
        }

        // Rebuilt from scratch, simple and never out of sync
        void LateUpdate()
        {
            if (!dirty) return;
            dirty = false;

            foreach (Transform child in root) Destroy(child.gameObject);
            foreach (var pair in settlements.Buildings)
            {
                var shape = Create(pair.Value.Type, pair.Value.Count, pair.Key, root);
                Tint(shape, PlayerColor(pair.Value.Owner));
                if (pendingAnimations.Remove(pair.Key))
                    shape.AddComponent<BuildingSpawnAnimator>().Init(pair.Key, shape.transform.localScale);
            }
        }

        public GameObject Create(BuildingType type, int count, Hex hex, Transform parent)
        {
            var board = settlements.Board;
            var shape = new GameObject(type.ToString());
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = board.SurfacePoint(hex) + Vector3.up * lift;

            // Not all facing the same way: a turn picked from the hex, so the same building always faces
            // the same way (the view is rebuilt on every change) and on every client.
            // Temples and towers turn by sixths and stay square to the hex sides, the small huts turn freely
            shape.transform.localRotation = Quaternion.Euler(0f, type == BuildingType.Hut ? 0f : Noise(hex, 0) % 6 * 60f, 0f);

            switch (type)
            {
                case BuildingType.Hut:
                    // The ring grows with the huts so neighbors don't overlap, and turns with the hex
                    float ring = hutSize * HutRing;
                    float ringTurn = Noise(hex, 1) % 360 * Mathf.Deg2Rad;
                    for (int i = 0; i < count; i++)
                    {
                        // Several huts share the hex in a small ring
                        float angle = ringTurn + i * Mathf.PI * 2f / count;
                        var offset = count == 1 ? Vector3.zero : new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ring;
                        var yaw = Quaternion.Euler(0f, Noise(hex, 2 + i) % 360, 0f);
                        if (hutModel) Model(shape.transform, hutModel, offset, hutSize, yaw);
                        else Part(shape.transform, PrimitiveType.Cube, offset, new Vector3(0.2f, 0.18f, 0.2f) * (hutSize / 0.3f), yaw);
                    }
                    break;
                case BuildingType.Temple:
                    if (templeModel)
                    {
                        Model(shape.transform, templeModel, Vector3.zero, templeSize, Quaternion.identity);
                        break;
                    }
                    Part(shape.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 0.1f, 0.6f));
                    Part(shape.transform, PrimitiveType.Sphere, Vector3.down * 0.1f, new Vector3(0.4f, 0.4f, 0.4f));
                    break;
                case BuildingType.Tower:
                    if (towerModel)
                    {
                        Model(shape.transform, towerModel, Vector3.zero, towerSize, Quaternion.identity);
                        break;
                    }
                    Part(shape.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.26f, 0.8f, 0.26f));
                    Part(shape.transform, PrimitiveType.Cube, Vector3.up * 0.8f, new Vector3(0.34f, 0.1f, 0.34f));
                    break;
            }
            return shape;
        }

        public static void Tint(GameObject shape, Color color, Material material = null)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            foreach (var renderer in shape.GetComponentsInChildren<MeshRenderer>())
            {
                if (material)
                {
                    // Ghost: one flat material on every slot
                    var all = new Material[renderer.sharedMaterials.Length];
                    for (int i = 0; i < all.Length; i++) all[i] = material;
                    renderer.sharedMaterials = all;
                }
                else if (renderer.sharedMaterial && renderer.sharedMaterial.mainTexture)
                {
                    // Textured models keep their texture, the color is mixed in
                    var soft = new MaterialPropertyBlock();
                    var tint = UnityEngine.Color.Lerp(UnityEngine.Color.white, color, ModelTint);
                    if (tint.maxColorComponent < MinModelBrightness)
                        tint = new UnityEngine.Color(MinModelBrightness, MinModelBrightness, MinModelBrightness * 1.07f, tint.a);
                    soft.SetColor(ColorId, tint);
                    renderer.SetPropertyBlock(soft);
                    continue;
                }
                renderer.SetPropertyBlock(block);
            }
        }

        // Stable pseudo random number for a hex and a salt, the same on every machine and every rebuild
        static int Noise(Hex hex, int salt)
        {
            unchecked
            {
                uint h = (uint)hex.Q * 73856093u ^ (uint)hex.R * 19349663u ^ (uint)salt * 83492791u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (int)(h & 0x7fffffff);
            }
        }

        // The model is 1 unit wide with its base at the origin
        static void Model(Transform parent, GameObject model, Vector3 bottom, float width, Quaternion rotation)
        {
            var instance = Instantiate(model, parent);
            instance.name = model.name;
            instance.transform.localPosition = bottom;
            instance.transform.localRotation = rotation;
            instance.transform.localScale = Vector3.one * width;
            foreach (var collider in instance.GetComponentsInChildren<Collider>())
                Destroy(collider);
        }

        // Size is the real size of the part, bottom is where it stands
        static void Part(Transform parent, PrimitiveType type, Vector3 bottom, Vector3 size, Quaternion rotation = default)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = bottom + Vector3.up * (size.y * 0.5f);
            if (rotation != default) part.transform.localRotation = rotation;
            // Unity cylinders are 2 units tall
            part.transform.localScale = type == PrimitiveType.Cylinder ? new Vector3(size.x, size.y * 0.5f, size.z) : size;
        }
    }
    
    // Animates a newly placed building from hidden to full scale when its smoke clears
    public class BuildingSpawnAnimator : MonoBehaviour
    {
        Hex hex;
        Vector3 targetScale;
        float popDuration = 0.25f;
        float elapsed;
        bool revealed;
        float fallbackRevealAt;

        public void Init(Hex hex, Vector3 targetScale, float maxWait = 1.5f)
        {
            this.hex = hex;
            this.targetScale = targetScale;
            fallbackRevealAt = Time.time + maxWait;
            transform.localScale = Vector3.zero;
        }

        void OnEnable() => GameEffectsEvents.BuildingRevealed += OnRevealReady;
        void OnDisable() => GameEffectsEvents.BuildingRevealed -= OnRevealReady;

        void OnRevealReady(BuildingRevealEvent e)
        {
            if (!e.Hex.Equals(hex)) return;
            popDuration = Mathf.Max(0.05f, e.PopDuration);
            revealed = true;
        }

        void Update()
        {
            if (!revealed && Time.time >= fallbackRevealAt)
                revealed = true;

            if (!revealed) return;

            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / popDuration);
            // Smooth overshoot curve so the building pops cleanly out of the smoke
            float s = 1f - Mathf.Pow(1f - t, 3f) * Mathf.Cos(t * Mathf.PI * 0.5f);
            transform.localScale = targetScale * s;

            if (t >= 1f)
            {
                transform.localScale = targetScale;
                Destroy(this);
            }
        }
    }
}
