using System.Collections.Generic;
using Platuva.Core;
using UnityEngine;
using UnityEngine.UI;

namespace Platuva.Map
{
    // Tab switches to a height map: one color per level (see Tile.HeatColor)
    // and each hex shows its level as a number. The numbers are on a canvas under the HUD and the interface texts
    // (IMGUI is always drawn over every canvas, they used to cover the HUD).
    // Once the game is won the key does nothing and the map goes back to the normal view, under the end screen
    public class HeatmapView : MonoBehaviour
    {
        // Under the Greek HUD (10) and every window
        const int NumbersOrder = 5;

        [SerializeField] Board board;
        [SerializeField] Camera cam;
        [SerializeField] KeyCode toggleKey = KeyCode.Tab;
        [Tooltip("Optional, found in the scene when empty")]
        [SerializeField] Platuva.Game.GameLoop game;

        Canvas numbersCanvas;
        RectTransform numbersRoot;
        readonly List<Text> numbers = new List<Text>();

        void Start()
        {
            if (!cam) cam = Camera.main;
            if (!game) game = FindFirstObjectByType<Platuva.Game.GameLoop>();
        }

        // The game is won: no height map anymore
        bool GameOver => game && game.VictoryReached;

        void Update()
        {
            if (GameOver)
            {
                if (Tile.Heatmap) Tile.Heatmap = false;
                return;
            }
            // Not while typing in the chat, nor behind a menu (pause, options)
            if (Input.GetKeyDown(toggleKey) && !Hud.InputBlocked && !Hud.Typing) Tile.Heatmap = !Tile.Heatmap;
        }

        void OnDisable()
        {
            Tile.Heatmap = false;
            if (numbersCanvas) numbersCanvas.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (numbersCanvas) Destroy(numbersCanvas.gameObject);
        }

        // After the camera has moved for this frame
        void LateUpdate()
        {
            bool show = Tile.Heatmap && board && cam && board.isActiveAndEnabled;
            if (!show)
            {
                if (numbersCanvas) numbersCanvas.gameObject.SetActive(false);
                return;
            }
            if (!numbersCanvas) CreateNumbersCanvas();
            numbersCanvas.gameObject.SetActive(true);
            PlaceNumbers();
        }

        public KeyCode ToggleKey => toggleKey;

        void OnGUI()
        {
            if (!board || !cam) return;
            // Behind the other panels (depth 0). Unity reads the depth at the end of OnGUI,
            // so it must not change in between
            GUI.depth = 10;
            Hud.Begin();
            float s = Hud.Scale;

            DrawLegend(s);
        }

        void CreateNumbersCanvas()
        {
            var go = new GameObject("HeightNumbers", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            numbersCanvas = go.GetComponent<Canvas>();
            numbersCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            numbersCanvas.sortingOrder = NumbersOrder;
            // Pixel sizes: the numbers are sized from the camera, not from the 1080p layout
            go.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            numbersRoot = (RectTransform)go.transform;
        }

        void PlaceNumbers()
        {
            float scale = Mathf.Max(0.01f, numbersCanvas.scaleFactor);
            float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            int used = 0;
            foreach (var pair in board.Cells)
            {
                var world = board.transform.TransformPoint(board.SurfacePoint(pair.Key) + Vector3.up * 0.04f);
                var screen = cam.WorldToScreenPoint(world);
                if (screen.z <= 0f) continue;

                // Half a hex wide on screen
                float unit = Screen.height / (2f * screen.z * tan);
                int size = Mathf.Clamp(Mathf.RoundToInt(unit * 0.5f), 10, 64);

                var text = Number(used++);
                text.fontSize = Mathf.RoundToInt(size / scale);
                text.text = pair.Value.Level.ToString();
                text.rectTransform.anchoredPosition = new Vector2(screen.x, screen.y) / scale;
            }
            for (int i = 0; i < numbers.Count; i++)
                if (numbers[i].gameObject.activeSelf != i < used) numbers[i].gameObject.SetActive(i < used);
        }

        Text Number(int index)
        {
            if (index < numbers.Count) return numbers[index];
            var rect = new GameObject("Level", typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(numbersRoot, false);
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(120f, 120f);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontStyle = FontStyle.Bold;
            text.alignment = TextAnchor.MiddleCenter;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.color = Color.white;
            text.raycastTarget = false;
            // Dark edge for readability
            var outline = rect.gameObject.AddComponent<Outline>();
            outline.effectColor = Color.black;
            outline.effectDistance = new Vector2(1.5f, -1.5f);
            numbers.Add(text);
            return text;
        }

        // Top center hint and color key
        void DrawLegend(float s)
        {
            // The Greek HUD has its own key, and the key is gone once the game is won
            if (Hud.CanvasHud || GameOver) return;
            bool on = Tile.Heatmap;
            float width = (on ? 390f : 200f) * s;
            var area = new Rect((Screen.width - width) * 0.5f, 10 * s, width, 34 * s);
            Hud.Panel(this, area);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.BeginHorizontal();
            if (!on)
            {
                GUILayout.Label($"{toggleKey}  height map");
            }
            else
            {
                GUILayout.Label($"{toggleKey}  height map: ");
                for (int level = 1; level <= Tile.HeatLevels; level++)
                {
                    string hex = ColorUtility.ToHtmlStringRGB(Tile.HeatColor(level));
                    string name = level == Tile.HeatLevels ? level + "+" : level.ToString();
                    GUILayout.Label($"<color=#{hex}>■</color> {name}", Hud.Rich);
                }
            }
            GUILayout.EndHorizontal();
            GUILayout.EndArea();
        }
    }
}
