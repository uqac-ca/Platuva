using Platuva.Core;
using UnityEngine;

namespace Platuva.Map
{
    // Tab switches to a height map: one color per level (see Tile.HeatColor)
    // and each hex shows its level as a number.
    // Once the game is won the key does nothing and the map goes back to the normal view, under the end screen
    public class HeatmapView : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField] Camera cam;
        [SerializeField] KeyCode toggleKey = KeyCode.Tab;
        [Tooltip("Optional, found in the scene when empty")]
        [SerializeField] Platuva.Game.GameLoop game;

        GUIStyle label;
        int labelSize;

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

        void OnDisable() => Tile.Heatmap = false;

        public KeyCode ToggleKey => toggleKey;

        void OnGUI()
        {
            if (!board || !cam) return;
            // Behind the other panels (depth 0). Unity reads the depth at the end of OnGUI,
            // so it must not change in between
            GUI.depth = 10;
            Hud.Begin();
            float s = Hud.Scale;

            if (Tile.Heatmap) DrawLevels();
            DrawLegend(s);
        }

        void DrawLevels()
        {
            foreach (var pair in board.Cells)
            {
                int level = pair.Value.Level;
                var world = board.transform.TransformPoint(board.SurfacePoint(pair.Key) + Vector3.up * 0.04f);
                var screen = cam.WorldToScreenPoint(world);
                if (screen.z <= 0f) continue;

                // Half a hex wide on screen
                float unit = Screen.height / (2f * screen.z * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
                SetLabelSize(Mathf.Clamp(Mathf.RoundToInt(unit * 0.5f), 10, 64));

                var rect = new Rect(screen.x - 40f, Screen.height - screen.y - 40f, 80f, 80f);
                var text = new GUIContent(level.ToString());
                // Dark edge for readability
                GUI.contentColor = Color.black;
                foreach (var offset in new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(0f, -1.5f), new Vector2(0f, 1.5f) })
                    GUI.Label(new Rect(rect.position + offset, rect.size), text, label);
                GUI.contentColor = Color.white;
                GUI.Label(rect, text, label);
            }
        }

        void SetLabelSize(int size)
        {
            if (label != null && labelSize == size) return;
            labelSize = size;
            label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontStyle = FontStyle.Bold,
                fontSize = size,
                wordWrap = false,
                clipping = TextClipping.Overflow,
            };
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
