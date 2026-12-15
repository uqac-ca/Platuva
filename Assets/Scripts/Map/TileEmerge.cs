using UnityEngine;

namespace Platuva.Map
{
    // A placed tile rising out of the sea to its place, then the component removes itself.
    // The terrain meshes are built for the rest pose: TerrainBuilder takes Offset away when it builds,
    // so a mesh built during the rise is still right once the tile has arrived
    public class TileEmerge : MonoBehaviour
    {
        Vector3 rest;
        float rise;
        float duration;
        float elapsed;

        // Board space, under the rest pose while rising, zero once arrived
        public Vector3 Offset { get; private set; }

        public static void Play(Tile tile, float rise, float duration)
        {
            if (!tile || rise <= 0f || duration <= 0f) return;
            var emerge = tile.GetComponent<TileEmerge>();
            if (emerge) emerge.Finish();
            emerge = tile.gameObject.AddComponent<TileEmerge>();
            emerge.rest = tile.transform.localPosition;
            emerge.rise = rise;
            emerge.duration = duration;
            emerge.Apply(0f);
        }

        // World space offset of the tile that owns this transform, zero when it is not rising
        public static Vector3 WorldOffset(Transform part, Transform board)
        {
            var emerge = part ? part.GetComponentInParent<TileEmerge>() : null;
            return emerge ? board.TransformVector(emerge.Offset) : Vector3.zero;
        }

        void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= duration) Finish();
            else Apply(elapsed / duration);
        }

        void Apply(float t)
        {
            // Out of the water fast, a small overshoot, then it settles
            const float Back = 1.4f;
            float u = t - 1f;
            float eased = 1f + (Back + 1f) * u * u * u + Back * u * u;
            Offset = Vector3.down * (rise * (1f - eased));
            transform.localPosition = rest + Offset;
        }

        void Finish()
        {
            Offset = Vector3.zero;
            transform.localPosition = rest;
            Destroy(this);
        }
    }
}
