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

        [Header("Mound")]
        [Tooltip("How far the flat top of the mound stands over the highest ground under a building")]
        [SerializeField] float plinth = 0.035f;
        [Tooltip("Width of the flat top around the building, in world units")]
        [SerializeField] float plinthMargin = 0.05f;
        [Tooltip("Shortest reach of the slopes of the mound, they reach further when the mound is high")]
        [SerializeField] float moundSpread = 0.12f;
        [Tooltip("How far the foot of the mound goes under the ground, so it melts into the relief")]
        [SerializeField] float moundSink = 0.02f;
        // Light stone, when there is no ground material to paint the mound with
        static readonly Color PlinthColor = new Color(0.6f, 0.55f, 0.47f);
        const string PlinthName = "Plinth";
        const string MoundName = "Mound";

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
        // Top of the building of each hex (board space), for the icons drawn over it
        readonly Dictionary<Hex, float> tops = new Dictionary<Hex, float>();

        public bool TryGetTop(Hex hex, out float top) => tops.TryGetValue(hex, out top);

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
            // A new tile next to a building changes the relief under it
            if (settlements.Board) settlements.Board.Changed += OnBoardChanged;
            GameEffectsEvents.BuildingPlaced += OnBuildingPlaced;
        }

        void OnDisable()
        {
            settlements.Changed -= MarkDirty;
            if (settlements.Board) settlements.Board.Changed -= OnBoardChanged;
            GameEffectsEvents.BuildingPlaced -= OnBuildingPlaced;
        }

        void MarkDirty() => dirty = true;
        void OnBoardChanged(Hex[] hexes) => dirty = true;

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
            tops.Clear();
            foreach (var pair in settlements.Buildings)
            {
                var shape = Create(pair.Value.Type, pair.Value.Count, pair.Key, root);
                tops[pair.Key] = TopOf(shape);
                Tint(shape, PlayerColor(pair.Value.Owner));
                if (pendingAnimations.Remove(pair.Key))
                    shape.AddComponent<BuildingSpawnAnimator>().Init(pair.Key, shape.transform.localScale);
            }
        }

        // mounds: false for a preview, the building alone at the height it will stand
        public GameObject Create(BuildingType type, int count, Hex hex, Transform parent, bool mounds = true)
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
                        // Each hut stands on its own spot of the relief
                        var hut = Piece(shape.transform, "Piece", offset, yaw);
                        if (hutModel) Model(hut, hutModel, Vector3.zero, hutSize, Quaternion.identity);
                        else Part(hut, PrimitiveType.Cube, Vector3.zero, new Vector3(0.2f, 0.18f, 0.2f) * (hutSize / 0.3f));
                        StandOnGround(hut, hex, mounds);
                    }
                    break;
                case BuildingType.Temple:
                    var temple = Piece(shape.transform, "Piece", Vector3.zero, Quaternion.identity);
                    if (templeModel) Model(temple, templeModel, Vector3.zero, templeSize, Quaternion.identity);
                    else
                    {
                        Part(temple, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.6f, 0.1f, 0.6f));
                        Part(temple, PrimitiveType.Sphere, Vector3.down * 0.1f, new Vector3(0.4f, 0.4f, 0.4f));
                    }
                    StandOnGround(temple, hex, mounds);
                    break;
                case BuildingType.Tower:
                    var tower = Piece(shape.transform, "Piece", Vector3.zero, Quaternion.identity);
                    if (towerModel) Model(tower, towerModel, Vector3.zero, towerSize, Quaternion.identity);
                    else
                    {
                        Part(tower, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.26f, 0.8f, 0.26f));
                        Part(tower, PrimitiveType.Cube, Vector3.up * 0.8f, new Vector3(0.34f, 0.1f, 0.34f));
                    }
                    StandOnGround(tower, hex, mounds);
                    break;
            }
            return shape;
        }

        static Transform Piece(Transform parent, string name, Vector3 position, Quaternion rotation)
        {
            var piece = new GameObject(name).transform;
            piece.SetParent(parent, false);
            piece.localPosition = position;
            piece.localRotation = rotation;
            return piece;
        }

        // The ground is a continuous relief, not flat at the height of the hex middle: a wide temple sank where it
        // rose and floated where it fell. The piece is lifted to the highest ground under its footprint
        // (whatever where its model has its origin), on a mound of the ground itself: a flat rectangle under the
        // building whose sides roll down to the relief around, like a dune, painted like the ground there
        void StandOnGround(Transform piece, Hex hex, bool mound)
        {
            if (!LocalBounds(piece, out var bounds)) return;
            var board = settlements.Board;
            var shape = piece.parent;

            // Top of the mound, in the space of the piece: the footprint of the building and a small rim
            float m = plinthMargin;
            var min = new Vector2(bounds.min.x - m, bounds.min.z - m);
            var max = new Vector2(bounds.max.x + m, bounds.max.z + m);

            float low = float.MaxValue, high = float.MinValue;
            for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 4; j++)
            {
                var point = new Vector3(Mathf.Lerp(min.x, max.x, i / 4f), 0f, Mathf.Lerp(min.y, max.y, j / 4f));
                float ground = board.GroundY(hex, ToBoard(shape, piece, point));
                low = Mathf.Min(low, ground);
                high = Mathf.Max(high, ground);
            }

            // Heights in the space of the shape: its origin is at the hex middle
            float baseY = high + plinth - shape.localPosition.y;
            piece.localPosition = new Vector3(piece.localPosition.x, baseY - bounds.min.y, piece.localPosition.z);

            if (mound) BuildMound(piece, hex, min, max, bounds.min.y + 0.005f, high + plinth - low);
        }

        // Shape and pieces only turn around y, so this is a point of the piece in board space
        static Vector3 ToBoard(Transform shape, Transform piece, Vector3 point) =>
            shape.localPosition + shape.localRotation * (piece.localPosition + piece.localRotation * point);

        // Mesh of the mound in the space of the piece, top at topY over the rectangle min..max (x, z).
        // rise: how far the top stands over the lowest ground under it, the slopes spread wider when it is high
        void BuildMound(Transform piece, Hex hex, Vector2 min, Vector2 max, float topY, float rise)
        {
            var board = settlements.Board;
            var shape = piece.parent;
            const int Rings = 6;
            // Rounding of the corners of the top, the slopes around them round more and more
            const float Corner = 0.03f;
            float spread = Mathf.Clamp(moundSpread + rise * 1.4f, moundSpread, 0.5f * board.HexSize);

            // Outline of the top: a rectangle with rounded corners, each point with its outward direction
            var outline = new List<Vector3>();
            var outward = new List<Vector3>();
            var inner = new Vector2(Mathf.Min(Corner, (max.x - min.x) * 0.5f), Mathf.Min(Corner, (max.y - min.y) * 0.5f));
            Vector2 lo = min + inner, hi = max - inner;
            Vector2[] centers = { new Vector2(hi.x, hi.y), new Vector2(lo.x, hi.y), new Vector2(lo.x, lo.y), new Vector2(hi.x, lo.y) };
            for (int c = 0; c < 4; c++)
            {
                // Corner arc, then the straight side to the next corner
                for (int a = 0; a < 4; a++)
                {
                    float angle = (c * 90f + a * 22.5f) * Mathf.Deg2Rad;
                    var dir = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    outline.Add(new Vector3(centers[c].x + dir.x * inner.x, 0f, centers[c].y + dir.z * inner.y));
                    outward.Add(dir);
                }
                float end = (c + 1) * 90f * Mathf.Deg2Rad;
                var side = new Vector3(Mathf.Cos(end), 0f, Mathf.Sin(end));
                var from = centers[c] + new Vector2(side.x * inner.x, side.z * inner.y);
                var to = centers[(c + 1) % 4] + new Vector2(side.x * inner.x, side.z * inner.y);
                int steps = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(from, to) / 0.08f));
                for (int k = 0; k < steps; k++)
                {
                    var q = Vector2.Lerp(from, to, (float)k / steps);
                    outline.Add(new Vector3(q.x, 0f, q.y));
                    outward.Add(side);
                }
            }

            int count = outline.Count;
            var vertices = new List<Vector3>();
            var onBoard = new List<Vector3>();
            // Board height of the origin of the piece
            float pieceY = shape.localPosition.y + piece.localPosition.y;

            // The middle of the top, then rings from the edge of the top down to the ground
            var middle = new Vector3((min.x + max.x) * 0.5f, topY, (min.y + max.y) * 0.5f);
            vertices.Add(middle);
            onBoard.Add(ToBoard(shape, piece, middle));
            for (int r = 0; r <= Rings; r++)
            {
                float t = (float)r / Rings;
                // Gentle at the crest and at the foot, like a dune
                float fall = t * t * (3f - 2f * t);
                for (int i = 0; i < count; i++)
                {
                    var flat = outline[i] + outward[i] * (spread * t);
                    float ground = board.GroundY(hex, ToBoard(shape, piece, flat)) - pieceY - moundSink;
                    // Never above the top: where the ground is higher, the mound goes under it
                    float y = Mathf.Lerp(topY, Mathf.Min(ground, topY), fall);
                    var vertex = new Vector3(flat.x, y, flat.z);
                    vertices.Add(vertex);
                    onBoard.Add(ToBoard(shape, piece, vertex));
                }
            }

            var triangles = new List<int>();
            for (int i = 0; i < count; i++)
            {
                int a = 1 + i, b = 1 + (i + 1) % count;
                triangles.Add(0); triangles.Add(b); triangles.Add(a);
            }
            for (int r = 0; r < Rings; r++)
            for (int i = 0; i < count; i++)
            {
                int a = 1 + r * count + i, b = 1 + r * count + (i + 1) % count;
                int c = a + count, d = b + count;
                triangles.Add(a); triangles.Add(b); triangles.Add(d);
                triangles.Add(a); triangles.Add(d); triangles.Add(c);
            }

            var mesh = new Mesh { name = "Mound" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            // Painted like the ground under it (its biomes, water and level), with the ground material
            var go = new GameObject(PlinthName);
            go.transform.SetParent(piece, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshOwner>().Mesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            var weightsA = new List<Vector4>();
            var weightsB = new List<Vector2>();
            var water = new List<Vector4>();
            if (board.GroundMaterial && board.GroundPaint != null && board.GroundPaint(hex, onBoard, weightsA, weightsB, water))
            {
                mesh.SetUVs(1, weightsA);
                mesh.SetUVs(2, weightsB);
                mesh.SetUVs(3, water);
                renderer.sharedMaterial = board.GroundMaterial;
                go.name = MoundName;
            }
            else renderer.sharedMaterial = DefaultMaterial();
        }

        static Material defaultMaterial;

        // The material Unity gives its primitives, there in every build
        static Material DefaultMaterial()
        {
            if (defaultMaterial) return defaultMaterial;
            var probe = GameObject.CreatePrimitive(PrimitiveType.Cube);
            defaultMaterial = probe.GetComponent<MeshRenderer>().sharedMaterial;
            Destroy(probe);
            return defaultMaterial;
        }

        // Bounds of the meshes of a piece in its own space
        static bool LocalBounds(Transform piece, out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
            {
                if (!filter.sharedMesh) continue;
                var b = filter.sharedMesh.bounds;
                for (int c = 0; c < 8; c++)
                {
                    var corner = new Vector3(
                        (c & 1) == 0 ? b.min.x : b.max.x,
                        (c & 2) == 0 ? b.min.y : b.max.y,
                        (c & 4) == 0 ? b.min.z : b.max.z);
                    var local = piece.InverseTransformPoint(filter.transform.TransformPoint(corner));
                    if (!any) bounds = new Bounds(local, Vector3.zero);
                    else bounds.Encapsulate(local);
                    any = true;
                }
            }
            return any;
        }

        // Highest point of a building, in board space
        float TopOf(GameObject shape)
        {
            float top = float.MinValue;
            foreach (var renderer in shape.GetComponentsInChildren<Renderer>())
                top = Mathf.Max(top, renderer.bounds.max.y);
            var board = settlements.Board.transform;
            if (top == float.MinValue) return board.InverseTransformPoint(shape.transform.position).y;
            var world = shape.transform.position;
            return board.InverseTransformPoint(new Vector3(world.x, top, world.z)).y;
        }

        public static void Tint(GameObject shape, Color color, Material material = null)
        {
            var block = new MaterialPropertyBlock();
            block.SetColor(ColorId, color);
            foreach (var renderer in shape.GetComponentsInChildren<MeshRenderer>())
            {
                // The mound is ground, whoever owns the building
                if (!material && renderer.name == MoundName) continue;
                if (!material && renderer.name == PlinthName)
                {
                    var plinthBlock = new MaterialPropertyBlock();
                    plinthBlock.SetColor(ColorId, PlinthColor);
                    renderer.SetPropertyBlock(plinthBlock);
                    continue;
                }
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
