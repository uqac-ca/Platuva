using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Platuva.Core
{
    // Shared helpers for the IMGUI panels
    // Scale: sizes are written for a 1920x1080 screen and multiplied by Scale, the skin fonts follow so text stays sharp
    // Panels: every panel reports its rect while drawn, world input checks PointerOverUi so clicks don't go through the UI
    public static class Hud
    {
        const int DefaultFontSize = 13;

        static readonly Dictionary<object, (Rect rect, int frame)> panels = new Dictionary<object, (Rect, int)>();

        static GUISkin baseSkin, skin;
        static GUIStyle rich;
        static float skinScale;

        public static float Scale
        {
            get
            {
                // Follows the game resolution, not the monitor dpi: the layout keeps its 1080p proportions
                // at any size, so panels never outgrow the view (small editor Game view on a high dpi monitor)
                float fit = Mathf.Min(Screen.height / 1080f, Screen.width / 1920f);
                // 0.05 steps keep font sizes stable while the window is resized, below 0.75 text gets unreadable
                return Mathf.Clamp(Mathf.Round(fit * 20f) / 20f, 0.75f, 4f);
            }
        }

        // Label with rich text and word wrap, scaled like the skin
        public static GUIStyle Rich => rich;

        // True while a Canvas HUD (UI.GreekHud) draws the game panels: the IMGUI panels it replaces step aside
        public static bool CanvasHud { get; set; }

        // Call first in OnGUI: applies the scaled skin
        public static void Begin()
        {
            float scale = Scale;
            if (!skin || skinScale != scale)
            {
                if (!baseSkin) baseSkin = GUI.skin;
                if (skin) Object.Destroy(skin);
                skin = BuildSkin(baseSkin, scale);
                skinScale = scale;
                rich = new GUIStyle(skin.label) { richText = true, wordWrap = true };
            }
            GUI.skin = skin;
        }

        // Call while drawing a panel, in screen pixels with a top left origin like GUI rects
        public static void Panel(object owner, Rect rect) => panels[owner] = (rect, Time.frameCount);

        public static bool IsPointerOver(object owner) =>
            panels.TryGetValue(owner, out var panel) && Fresh(panel.frame) && panel.rect.Contains(MouseGui);

        // True while a menu covers the game (pause menu, options, rules): the camera and the board ignore the player
        public static bool InputBlocked { get; set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => InputBlocked = false;

        public static bool PointerOverUi
        {
            get
            {
                if (InputBlocked) return true;
                var mouse = MouseGui;
                foreach (var panel in panels.Values)
                    if (Fresh(panel.frame) && panel.rect.Contains(mouse)) return true;
                // Canvas panels block the clicks too
                return CanvasHud && EventSystem.current && EventSystem.current.IsPointerOverGameObject();
            }
        }

        // True while a text field has the keyboard (the chat): game shortcuts must not read the keys typed in it
        public static bool Typing
        {
            get
            {
                var selected = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
                return selected && selected.TryGetComponent<UnityEngine.UI.InputField>(out var field) && field.isFocused;
            }
        }

        static Vector2 MouseGui => new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);

        // A panel that stopped drawing (hidden, disabled) no longer blocks
        static bool Fresh(int frame) => Time.frameCount - frame <= 1;

        static GUISkin BuildSkin(GUISkin source, float scale)
        {
            var result = Object.Instantiate(source);
            result.hideFlags = HideFlags.HideAndDontSave;
            result.box = ScaleStyle(source.box, scale);
            result.button = ScaleStyle(source.button, scale);
            result.toggle = ScaleStyle(source.toggle, scale);
            result.label = ScaleStyle(source.label, scale);
            result.textField = ScaleStyle(source.textField, scale);
            result.textArea = ScaleStyle(source.textArea, scale);
            result.window = ScaleStyle(source.window, scale);
            result.horizontalSlider = ScaleStyle(source.horizontalSlider, scale);
            result.horizontalSliderThumb = ScaleStyle(source.horizontalSliderThumb, scale);
            result.verticalSlider = ScaleStyle(source.verticalSlider, scale);
            result.verticalSliderThumb = ScaleStyle(source.verticalSliderThumb, scale);
            result.horizontalScrollbar = ScaleStyle(source.horizontalScrollbar, scale);
            result.horizontalScrollbarThumb = ScaleStyle(source.horizontalScrollbarThumb, scale);
            result.verticalScrollbar = ScaleStyle(source.verticalScrollbar, scale);
            result.verticalScrollbarThumb = ScaleStyle(source.verticalScrollbarThumb, scale);
            result.scrollView = ScaleStyle(source.scrollView, scale);
            return result;
        }

        static GUIStyle ScaleStyle(GUIStyle source, float scale)
        {
            return new GUIStyle(source)
            {
                fontSize = Mathf.RoundToInt((source.fontSize > 0 ? source.fontSize : DefaultFontSize) * scale),
                padding = ScaleOffset(source.padding, scale),
                margin = ScaleOffset(source.margin, scale),
                overflow = ScaleOffset(source.overflow, scale),
                fixedWidth = source.fixedWidth * scale,
                fixedHeight = source.fixedHeight * scale,
                contentOffset = source.contentOffset * scale,
            };
        }

        static RectOffset ScaleOffset(RectOffset offset, float scale) => new RectOffset(
            Mathf.RoundToInt(offset.left * scale), Mathf.RoundToInt(offset.right * scale),
            Mathf.RoundToInt(offset.top * scale), Mathf.RoundToInt(offset.bottom * scale));
    }
}
