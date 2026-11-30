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
        [Tooltip("Width of a hut alone on its hex. When several share the hex, each is this width divided by the square root of their number")]
        [SerializeField] float singleHutSize = 0.55f;
        [Tooltip("Each hut is turned at random around its vertical axis, up to this many degrees either way")]
        [SerializeField] float hutSpin = 180f;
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
            return settlements.Stocks[player].Color switch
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

            switch (type)
            {
                case BuildingType.Hut:
                {
                    // The more huts share the hex, the smaller they are: one alone is big
                    float size = singleHutSize / Mathf.Sqrt(Mathf.Max(1, count));
                    // Ring wide enough for neighbours not to overlap
                    float ring = count == 1 ? 0f : size * 0.55f / Mathf.Sin(Mathf.PI / count);
                    // Same hex, same draw: the huts keep their turn when the view is rebuilt, on every machine
                    var random = new System.Random(hex.GetHashCode());
                    float start = (float)random.NextDouble() * Mathf.PI * 2f;
                    for (int i = 0; i < count; i++)
                    {
                        float angle = start + i * Mathf.PI * 2f / count;
                        var offset = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * ring;
                        float spin = ((float)random.NextDouble() * 2f - 1f) * hutSpin;
                        var hut = hutModel
                            ? Model(shape.transform, hutModel, offset, size)
                            : Part(shape.transform, PrimitiveType.Cube, offset, new Vector3(0.66f, 0.6f, 0.66f) * size);
                        hut.transform.localRotation = Quaternion.Euler(0f, spin, 0f) * hut.transform.localRotation;
                    }
                    break;
                }
                case BuildingType.Temple:
                    if (templeModel)
                    {
                        Model(shape.transform, templeModel, Vector3.zero, templeSize);
                        break;
                    }
                    Part(shape.transform, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 0.1f, 0.6f));
                    Part(shape.transform, PrimitiveType.Sphere, Vector3.down * 0.1f, new Vector3(0.4f, 0.4f, 0.4f));
                    break;
                case BuildingType.Tower:
                    if (towerModel)
                    {
                        Model(shape.transform, towerModel, Vector3.zero, towerSize);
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

        // The model is 1 unit wide with its base at the origin
        static GameObject Model(Transform parent, GameObject model, Vector3 bottom, float width)
        {
            var instance = Instantiate(model, parent);
            instance.name = model.name;
            instance.transform.localPosition = bottom;
            instance.transform.localRotation = Quaternion.identity;
            instance.transform.localScale = Vector3.one * width;
            foreach (var collider in instance.GetComponentsInChildren<Collider>())
                Destroy(collider);
            return instance;
        }

        // Size is the real size of the part, bottom is where it stands
        static GameObject Part(Transform parent, PrimitiveType type, Vector3 bottom, Vector3 size)
        {
            var part = GameObject.CreatePrimitive(type);
            Destroy(part.GetComponent<Collider>());
            part.transform.SetParent(parent, false);
            part.transform.localPosition = bottom + Vector3.up * (size.y * 0.5f);
            // Unity cylinders are 2 units tall
            part.transform.localScale = type == PrimitiveType.Cylinder ? new Vector3(size.x, size.y * 0.5f, size.z) : size;
            return part;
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
