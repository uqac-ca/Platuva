using System.Collections.Generic;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Tutorial
{
    // Glowing hexes on the board: where the tutorial wants the tile or the building
    public class TutorialMarkers : MonoBehaviour
    {
        static readonly int ColorId = Shader.PropertyToID("_Color");

        Board board;
        Mesh mesh;
        Material material;
        readonly List<MeshRenderer> pool = new List<MeshRenderer>();
        readonly List<Color> colors = new List<Color>();
        int used;

        public void Init(Board target)
        {
            board = target;
            mesh = HexMesh.Prism(board.HexSize * 0.8f, 0.04f);
            // Always included in builds, unlit and transparent
            material = new Material(Shader.Find("Sprites/Default")) { name = "TutorialMarker" };
        }

        // Call Begin, then Add for each hex, every frame they are wanted
        public void Begin()
        {
            used = 0;
            colors.Clear();
        }

        public void Add(Hex hex, Color color)
        {
            if (!board) return;
            if (used == pool.Count)
            {
                var go = new GameObject("TutorialMarker");
                go.transform.SetParent(board.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pool.Add(renderer);
            }

            var mark = pool[used++];
            mark.gameObject.SetActive(true);
            mark.transform.localPosition = board.SurfacePoint(hex) + Vector3.up * 0.06f;
            colors.Add(color);
        }

        // Hides the markers not added since Begin, the others pulse
        public void End()
        {
            float pulse = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 5f);
            var block = new MaterialPropertyBlock();
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool[i]) continue;
                bool on = i < used;
                pool[i].gameObject.SetActive(on);
                if (!on) continue;
                var color = colors[i];
                color.a *= pulse;
                block.SetColor(ColorId, color);
                pool[i].SetPropertyBlock(block);
            }
        }

        void OnDestroy()
        {
            foreach (var mark in pool)
                if (mark) Destroy(mark.gameObject);
            if (material) Destroy(material);
        }
    }
}
