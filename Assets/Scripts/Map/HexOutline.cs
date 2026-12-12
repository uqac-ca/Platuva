using System;
using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Map
{
    // Outline of a group of hexes (a tile, a village) as smooth closed curves, and ribbons / fills laid on the ground.
    // Points are on the board plane (x, z), heights come from a function so the lines follow the terrain
    public static class HexOutline
    {
        // Closed loops along the outer edges of the group (several when it has holes), the inside of the group
        // always on the left. Corners are rounded by Chaikin's cutting (smoothing passes), then the loops are cut
        // in steps of at most step so they can follow the ground
        public static List<List<Vector2>> Loops(ICollection<Hex> group, float hexSize, int smoothing, float step)
        {
            // Outer edges, each hex goes around its corners the same way, so every edge keeps the inside on one side
            var next = new Dictionary<Vector2Int, Vector2>();
            var points = new Dictionary<Vector2Int, Vector2>();
            float side = 0f;
            foreach (var hex in group)
            {
                var center = hex.ToPosition(hexSize);
                for (int i = 0; i < 6; i++)
                {
                    var a = center + HexMesh.Corner(hexSize, i);
                    var b = center + HexMesh.Corner(hexSize, i + 1);
                    var neighbor = Hex.FromPosition(center + (a + b - center * 2f), hexSize);
                    if (group.Contains(neighbor)) continue;

                    var pa = new Vector2(a.x, a.z);
                    var pb = new Vector2(b.x, b.z);
                    next[Key(pa)] = pb;
                    points[Key(pa)] = pa;
                    if (side == 0f)
                    {
                        // Which side of the edge the hex is on
                        var dir = pb - pa;
                        var toCenter = new Vector2(center.x, center.z) - (pa + pb) * 0.5f;
                        side = Mathf.Sign(dir.x * toCenter.y - dir.y * toCenter.x);
                    }
                }
            }

            var loops = new List<List<Vector2>>();
            var used = new HashSet<Vector2Int>();
            foreach (var start in points.Keys)
            {
                if (used.Contains(start)) continue;
                var loop = new List<Vector2>();
                var key = start;
                // A group of n hexes has at most 6n outer edges
                for (int guard = 0; guard <= next.Count && used.Add(key); guard++)
                {
                    loop.Add(points[key]);
                    if (!next.TryGetValue(key, out var to)) break;
                    key = Key(to);
                }
                if (loop.Count < 3) continue;
                // Inside on the left
                if (side < 0f) loop.Reverse();
                for (int s = 0; s < smoothing; s++) loop = Chaikin(loop);
                loops.Add(Subdivide(loop, step));
            }
            return loops;
        }

        static Vector2Int Key(Vector2 p) => new Vector2Int(Mathf.RoundToInt(p.x * 1000f), Mathf.RoundToInt(p.y * 1000f));

        // Every corner cut at a quarter of its edges: shared stretches of two loops stay identical
        static List<Vector2> Chaikin(List<Vector2> loop)
        {
            var result = new List<Vector2>(loop.Count * 2);
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                result.Add(Vector2.Lerp(a, b, 0.25f));
                result.Add(Vector2.Lerp(a, b, 0.75f));
            }
            return result;
        }

        static List<Vector2> Subdivide(List<Vector2> loop, float step)
        {
            var result = new List<Vector2>();
            for (int i = 0; i < loop.Count; i++)
            {
                var a = loop[i];
                var b = loop[(i + 1) % loop.Count];
                int cuts = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / step));
                for (int c = 0; c < cuts; c++) result.Add(Vector2.Lerp(a, b, (float)c / cuts));
            }
            return result;
        }

        // A band of the given width on the inner side of each loop, lifted over the ground
        public static void Ribbon(List<List<Vector2>> loops, float width, float lift, Func<Vector2, float> height,
            Matrix4x4 toLocal, List<Vector3> verts, List<int> tris)
        {
            foreach (var loop in loops)
            {
                int n = loop.Count;
                int start = verts.Count;
                for (int i = 0; i < n; i++)
                {
                    var p = loop[i];
                    var tangent = (loop[(i + 1) % n] - loop[(i + n - 1) % n]).normalized;
                    // Left of the way round: the inside
                    var inward = new Vector2(-tangent.y, tangent.x);
                    var q = p + inward * width;
                    verts.Add(toLocal.MultiplyPoint3x4(new Vector3(p.x, height(p) + lift, p.y)));
                    verts.Add(toLocal.MultiplyPoint3x4(new Vector3(q.x, height(q) + lift, q.y)));
                }
                for (int i = 0; i < n; i++)
                {
                    int a = start + i * 2;
                    int b = start + (i + 1) % n * 2;
                    tris.Add(a); tris.Add(b); tris.Add(b + 1);
                    tris.Add(a); tris.Add(b + 1); tris.Add(a + 1);
                }
            }
        }

        // Each hex of the group covered by a fan cut in rings, lifted over the ground
        public static void Fill(ICollection<Hex> group, float hexSize, int rings, float lift, Func<Vector2, float> height,
            Matrix4x4 toLocal, List<Vector3> verts, List<int> tris)
        {
            foreach (var hex in group)
            {
                var c3 = hex.ToPosition(hexSize);
                var center = new Vector2(c3.x, c3.z);
                for (int side = 0; side < 6; side++)
                {
                    var a3 = HexMesh.Corner(hexSize, side);
                    var b3 = HexMesh.Corner(hexSize, side + 1);
                    var a = new Vector2(a3.x, a3.z);
                    var b = new Vector2(b3.x, b3.z);
                    int start = verts.Count;
                    // Triangular grid between the center and this edge, as the terrain cells
                    for (int i = 0; i <= rings; i++)
                    for (int j = 0; j <= rings - i; j++)
                    {
                        var p = center + (a * i + b * j) / rings;
                        verts.Add(toLocal.MultiplyPoint3x4(new Vector3(p.x, height(p) + lift, p.y)));
                    }
                    for (int i = 0; i < rings; i++)
                    for (int j = 0; j < rings - i; j++)
                    {
                        int v0 = Grid(start, rings, i, j);
                        int v1 = Grid(start, rings, i + 1, j);
                        int v2 = Grid(start, rings, i, j + 1);
                        tris.Add(v0); tris.Add(v2); tris.Add(v1);
                        if (j < rings - i - 1)
                        {
                            tris.Add(v1); tris.Add(v2); tris.Add(Grid(start, rings, i + 1, j + 1));
                        }
                    }
                }
            }
        }

        static int Grid(int start, int n, int i, int j) => start + i * (n + 1) - i * (i - 1) / 2 + j;
    }
}
