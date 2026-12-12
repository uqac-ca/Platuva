using System.Collections.Generic;
using Platuva.Game;
using Platuva.Map;
using Platuva.Terrain;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Platuva.Buildings
{
    // Height map (Tab) only: every village (connected buildings of one player) is tinted with the player color and
    // ringed by a band of that color inside its outline, with a contrasting edge so it reads on any level color.
    // The outline is rounded like the tile outlines and follows the ground (TerrainBuilder.SurfaceAt).
    // Built from code in every scene with Settlements, rebuilt only when shown and something changed
    public class VillageOutlines : MonoBehaviour
    {
        const float FillAlpha = 0.45f;
        // In hex sizes
        const float EdgeWidth = 0.035f;
        const float BandWidth = 0.09f;
        // Over the tile outlines (0.02)
        const float FillLift = 0.03f;
        const float LineLift = 0.04f;
        const int Smoothing = 2;
        const int FillRings = 6;

        static bool hooked;

        Settlements settlements;
        Board board;
        TerrainBuilder terrain;
        BuildingView view;
        MeshRenderer meshRenderer;
        Mesh mesh;
        bool dirty = true;

        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> tris = new List<int>();
        readonly List<Hex> village = new List<Hex>();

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
            if (FindFirstObjectByType<VillageOutlines>()) return;
            var found = FindFirstObjectByType<Settlements>();
            if (!found || !found.Board) return;
            var go = new GameObject("VillageOutlines");
            // Under the board: hidden with it outside a game
            go.transform.SetParent(found.Board.transform, false);
            go.AddComponent<VillageOutlines>().settlements = found;
        }

        void Start()
        {
            board = settlements.Board;
            terrain = FindFirstObjectByType<TerrainBuilder>();
            view = FindFirstObjectByType<BuildingView>();

            mesh = new Mesh { name = "VillageOutlines", indexFormat = IndexFormat.UInt32 };
            gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
            // Unlit, transparent, vertex colors
            meshRenderer.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "VillageOutline" };
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            meshRenderer.enabled = false;

            settlements.Changed += MarkDirty;
            board.Changed += OnBoardChanged;
            board.Cleared += MarkDirty;
        }

        void OnDestroy()
        {
            if (settlements) settlements.Changed -= MarkDirty;
            if (board)
            {
                board.Changed -= OnBoardChanged;
                board.Cleared -= MarkDirty;
            }
            if (mesh) Destroy(mesh);
        }

        void MarkDirty() => dirty = true;
        // The ground under a village moves when a tile lands next to it
        void OnBoardChanged(Hex[] cells) => dirty = true;

        void LateUpdate()
        {
            if (!mesh) return;
            bool show = Tile.Heatmap;
            meshRenderer.enabled = show;
            if (!show || !dirty) return;
            dirty = false;
            Rebuild();
        }

        void Rebuild()
        {
            verts.Clear();
            colors.Clear();
            tris.Clear();
            float size = board.HexSize;
            var toLocal = transform.worldToLocalMatrix * board.transform.localToWorldMatrix;

            for (int player = 0; player < settlements.PlayerCount; player++)
            {
                var color = view ? view.PlayerColor(player) : Color.white;
                float luminance = color.r * 0.3f + color.g * 0.59f + color.b * 0.11f;
                var edge = luminance < 0.35f ? new Color(0.92f, 0.9f, 0.85f) : new Color(0.06f, 0.04f, 0.04f);

                foreach (var settlement in settlements.VillagesOf(player))
                {
                    village.Clear();
                    village.AddRange(settlement);
                    System.Func<Vector2, float> height = p => Height(p);

                    HexOutline.Fill(village, size, FillRings, FillLift, height, toLocal, verts, tris);
                    Paint(new Color(color.r, color.g, color.b, FillAlpha));

                    var loops = HexOutline.Loops(village, size, Smoothing, size / 10f);
                    HexOutline.Ribbon(loops, (EdgeWidth + BandWidth) * size, LineLift, height, toLocal, verts, tris);
                    Paint(edge);
                    // The colored band inside the edge, a hair higher
                    var inner = Inset(loops, EdgeWidth * size);
                    HexOutline.Ribbon(inner, BandWidth * size, LineLift + 0.004f, height, toLocal, verts, tris);
                    Paint(new Color(color.r, color.g, color.b, 1f));
                }
            }

            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(colors);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }

        float Height(Vector2 p)
        {
            if (terrain) return terrain.SurfaceAt(p, village);
            return board.SurfaceY(Hex.FromPosition(new Vector3(p.x, 0f, p.y), board.HexSize));
        }

        // Colors the vertices added since the last call
        void Paint(Color color)
        {
            for (int i = colors.Count; i < verts.Count; i++) colors.Add(color);
        }

        // The same loops moved inwards (to their left)
        static List<List<Vector2>> Inset(List<List<Vector2>> loops, float distance)
        {
            var result = new List<List<Vector2>>(loops.Count);
            foreach (var loop in loops)
            {
                int n = loop.Count;
                var moved = new List<Vector2>(n);
                for (int i = 0; i < n; i++)
                {
                    var tangent = (loop[(i + 1) % n] - loop[(i + n - 1) % n]).normalized;
                    moved.Add(loop[i] + new Vector2(-tangent.y, tangent.x) * distance);
                }
                result.Add(moved);
            }
            return result;
        }
    }
}
