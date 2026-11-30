using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Map
{
    public static class HexMesh
    {
        // Hexagonal prism standing on y = 0, flat shaded, no bottom face
        public static Mesh Prism(float radius, float height)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            var up = Vector3.up * height;

            for (int i = 0; i < 6; i++)
            {
                Vector3 a = Corner(radius, i);
                Vector3 b = Corner(radius, i + 1);
                AddTri(verts, tris, up, up + b, up + a);
                AddTri(verts, tris, up + a, up + b, b);
                AddTri(verts, tris, up + a, b, a);
            }

            var mesh = new Mesh { name = "HexPrism" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Flat hexagon outline on y = 0 facing up, width measured inward from the corners
        // Bit i of skipEdges leaves out the edge from corner i to corner i + 1
        public static Mesh Ring(float radius, float width, int skipEdges = 0)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                if ((skipEdges >> i & 1) != 0) continue;
                Vector3 a = Corner(radius, i);
                Vector3 b = Corner(radius, i + 1);
                Vector3 innerA = Corner(radius - width, i);
                Vector3 innerB = Corner(radius - width, i + 1);
                AddTri(verts, tris, innerA, b, a);
                AddTri(verts, tris, innerA, innerB, b);
            }

            var mesh = new Mesh { name = "HexRing" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Same outline cut in dashes (accessibility: a refused pose), dashes per edge, the gaps as long as the dashes
        public static Mesh DashedRing(float radius, float width, int skipEdges = 0, int dashes = 3)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            int pieces = dashes * 2 - 1;
            for (int i = 0; i < 6; i++)
            {
                if ((skipEdges >> i & 1) != 0) continue;
                Vector3 a = Corner(radius, i);
                Vector3 b = Corner(radius, i + 1);
                Vector3 innerA = Corner(radius - width, i);
                Vector3 innerB = Corner(radius - width, i + 1);
                for (int piece = 0; piece < pieces; piece += 2)
                {
                    float from = (float)piece / pieces, to = (float)(piece + 1) / pieces;
                    Vector3 outerFrom = Vector3.Lerp(a, b, from), outerTo = Vector3.Lerp(a, b, to);
                    Vector3 innerFrom = Vector3.Lerp(innerA, innerB, from), innerTo = Vector3.Lerp(innerA, innerB, to);
                    AddTri(verts, tris, innerFrom, outerTo, outerFrom);
                    AddTri(verts, tris, innerFrom, innerTo, outerTo);
                }
            }

            var mesh = new Mesh { name = "HexDashedRing" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // Pointy top corners, counter clockwise from above starting at 30 degrees
        public static Vector3 Corner(float radius, int i)
        {
            float angle = Mathf.Deg2Rad * (60f * i + 30f);
            return new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
        }

        static void AddTri(List<Vector3> verts, List<int> tris, Vector3 a, Vector3 b, Vector3 c)
        {
            tris.Add(verts.Count); verts.Add(a);
            tris.Add(verts.Count); verts.Add(b);
            tris.Add(verts.Count); verts.Add(c);
        }
    }
}
