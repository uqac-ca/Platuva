using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Map
{
    // The island the board stands on: a height grid around the playable hexes.
    // Flat at y = 0 under the board, then a beach (or a short cliff on rocky stretches) falling into the sea.
    // The outline is wobbled with noise so it is not a hexagon. Textured by Platuva/IslandGround in world space.
    public static class IslandMesh
    {
        const float Sqrt3 = 1.7320508f;
        // How far the flat top reaches beyond the last hexes
        const float Shore = 1.0f;
        // Under this depth below the sea there is nothing to draw (the shader cuts the island at the waterline)
        const float FloorDepth = 0.4f;

        public static Mesh Build(float hexSize, int radius, float seaLevel, float reach, float step, int seed)
        {
            var offset = new Vector2(seed % 1000 * 0.37f + 11.3f, seed / 1000 % 1000 * 0.53f + 5.9f);
            float cornerRadius = radius * hexSize * Sqrt3 + hexSize;
            float extent = cornerRadius + Shore + reach;
            int count = Mathf.CeilToInt(extent * 2f / step) + 1;
            float floorY = seaLevel - FloorDepth;

            var heights = new float[count, count];
            for (int x = 0; x < count; x++)
            for (int z = 0; z < count; z++)
            {
                var p = new Vector2(-extent + x * step, -extent + z * step);
                heights[x, z] = Height(p, hexSize, radius, seaLevel, floorY, offset);
            }

            var verts = new List<Vector3>(count * count);
            for (int x = 0; x < count; x++)
            for (int z = 0; z < count; z++)
                verts.Add(new Vector3(-extent + x * step, heights[x, z], -extent + z * step));

            var tris = new List<int>();
            for (int x = 0; x < count - 1; x++)
            for (int z = 0; z < count - 1; z++)
            {
                // Quads that are all at the bottom are never seen
                float top = Mathf.Max(Mathf.Max(heights[x, z], heights[x + 1, z]), Mathf.Max(heights[x, z + 1], heights[x + 1, z + 1]));
                if (top <= floorY + 0.01f) continue;

                int a = x * count + z, b = (x + 1) * count + z, c = x * count + z + 1, d = (x + 1) * count + z + 1;
                tris.Add(a); tris.Add(c); tris.Add(d);
                tris.Add(a); tris.Add(d); tris.Add(b);
            }

            var mesh = new Mesh { name = "BoardIsland", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Distance in world units outside the playable area, negative inside
        static float EdgeDistance(Vector2 p, float hexSize, int radius)
        {
            float q = (Sqrt3 / 3f * p.x - p.y / 3f) / hexSize;
            float r = 2f / 3f * p.y / hexSize;
            float s = -q - r;
            float length = Mathf.Max(Mathf.Abs(q), Mathf.Max(Mathf.Abs(r), Mathf.Abs(s)));
            // A step of the hex norm is 1.5 hex sizes across an edge of the big hexagon
            float hexDistance = (length - (radius + 0.5f)) * 1.5f * hexSize;
            float radial = p.magnitude - (radius * hexSize * Sqrt3 + hexSize);
            // Half way to a circle: the corners are rounded
            return Mathf.Lerp(hexDistance, radial, 0.5f);
        }

        static float Fbm(Vector2 p)
        {
            float sum = 0f, amplitude = 0.5f;
            for (int i = 0; i < 3; i++)
            {
                sum += amplitude * Mathf.PerlinNoise(p.x, p.y);
                p = p * 2.03f + new Vector2(17.1f, 9.2f);
                amplitude *= 0.5f;
            }
            return sum / 0.875f;
        }

        public static float Height(Vector2 p, float hexSize, int radius, float seaLevel, float floorY, Vector2 offset)
        {
            float distance = EdgeDistance(p, hexSize, radius)
                             + (Fbm(p * 0.09f + offset) - 0.5f) * 5f
                             + (Fbm(p * 0.25f + offset * 1.7f) - 0.5f) * 1.6f;
            // Rocky stretches: shorter and steeper way down
            float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.5f, 0.68f, Fbm(p * 0.07f + offset * 0.6f)));
            float width = Mathf.Lerp(2.6f, 0.9f, rock);

            float height;
            if (distance <= Shore)
            {
                height = 0f;
            }
            else
            {
                float t = (distance - Shore) / width;
                float down = seaLevel - 0.12f;
                if (t < 1f) height = Mathf.Lerp(0f, down, t * t * (3f - 2f * t));
                else height = down - (distance - Shore - width) * Mathf.Lerp(0.5f, 1.6f, rock);
                // Dunes on the sand
                height += (Fbm(p * 0.9f + offset) - 0.5f) * 0.06f * (1f - rock) * Mathf.Clamp01(t * 3f);
            }
            return Mathf.Max(height, floorY);
        }
    }
}
