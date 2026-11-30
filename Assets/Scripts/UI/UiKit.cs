using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Small toolkit for the canvas windows (pause menu, options, rules, confirmations): same art, fonts and colors
    // as the Greek HUD. Sprites come from the HUD atlas (UiAssets): call the builders once UiAssets is ready
    public static class UiKit
    {
        public static readonly Color Ink = new Color(0.95f, 0.87f, 0.76f);
        public static readonly Color Gold = new Color(1.0f, 0.77f, 0.26f);
        public static readonly Color Ember = new Color(1.0f, 0.40f, 0.26f);
        public static readonly Color Faded = new Color(0.64f, 0.58f, 0.70f);
        public static readonly Color Night = new Color(0.07f, 0.04f, 0.08f);
        public const float ButtonHeight = 46f;

        // Shadow margin baked around these sprites (2x pixels), drawn outside the rect like in GreekHud
        static readonly Dictionary<string, int> Pads = new Dictionary<string, int>
        {
            { "plaque", 18 }, { "plaque_no_handles", 18 }, { "button", 16 }, { "button_hover", 16 }, { "button_pressed", 16 },
        };
        const float ArtPixelsPerUnit = 200f;

        static Font builtin;
        public static Font Display => UiAssets.Display ? UiAssets.Display : Builtin;
        public static Font Body => UiAssets.Body ? UiAssets.Body : Builtin;
        public static Font BodyBold => UiAssets.BodyBold ? UiAssets.BodyBold : Builtin;
        static Font Builtin => builtin ? builtin : builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // Overlay canvas laid out for 1080p like the HUD; an EventSystem is added when the scene has none
        public static RectTransform Canvas(string name, int order)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = order;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            if (!EventSystem.current && !UnityEngine.Object.FindFirstObjectByType<EventSystem>())
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
            return (RectTransform)go.transform;
        }

        public static RectTransform Node(string name, Transform parent)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        public static void Stretch(RectTransform rect, float left = 0f, float bottom = 0f, float right = 0f, float top = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(left, bottom);
            rect.offsetMax = new Vector2(-right, -top);
        }

        // Centered box of a fixed size
        public static RectTransform Centered(string name, Transform parent, float width, float height)
        {
            var rect = Node(name, parent);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        // Painted sprite filling the holder; shadowed sprites overflow it by their margin
        public static Image Paint(RectTransform holder, string art, bool sliced = true)
        {
            var sprite = UiAssets.Ready ? UiAssets.Sprite(art) : null;
            Image image;
            if (!sprite || !Pads.TryGetValue(art, out int pad))
            {
                image = holder.gameObject.AddComponent<Image>();
            }
            else
            {
                var paint = Node("Paint", holder);
                paint.SetAsFirstSibling();
                float outset = pad * 100f / ArtPixelsPerUnit;
                Stretch(paint, -outset, -outset, -outset, -outset);
                image = paint.gameObject.AddComponent<Image>();
            }
            image.sprite = sprite;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            // Without the atlas: a plain dark plate
            if (!sprite) image.color = new Color(0.09f, 0.06f, 0.11f, 0.96f);
            image.raycastTarget = false;
            return image;
        }

        public static Text Label(string name, Transform parent, Font font, int size, Color color, TextAnchor align, string content = "")
        {
            var text = Node(name, parent).gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = align;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.lineSpacing = 0.95f;
            text.raycastTarget = false;
            text.text = content;
            return text;
        }

        // Full screen dark veil that also stops the clicks reaching the board
        public static Image Veil(Transform parent, float alpha = 0.6f)
        {
            var rect = Node("Veil", parent);
            Stretch(rect);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(0.02f, 0.01f, 0.04f, alpha);
            image.raycastTarget = true;
            return image;
        }

        // Window: dark engraved plaque with a gold title; returns the content column
        public static RectTransform Window(Transform parent, string title, float width, float height, out RectTransform frame)
        {
            frame = Centered("Window", parent, width, height);
            Paint(frame, "plaque_no_handles").raycastTarget = true;
            var titleText = Label("Title", frame, Display, 34, Gold, TextAnchor.MiddleCenter, title);
            var tr = titleText.rectTransform;
            tr.anchorMin = new Vector2(0f, 1f);
            tr.anchorMax = new Vector2(1f, 1f);
            tr.pivot = new Vector2(0.5f, 1f);
            tr.anchoredPosition = new Vector2(0f, -22f);
            tr.sizeDelta = new Vector2(-60f, 46f);
            var rule = Node("Rule", frame);
            rule.anchorMin = new Vector2(0.5f, 1f);
            rule.anchorMax = new Vector2(0.5f, 1f);
            rule.sizeDelta = new Vector2(width * 0.6f, 2f);
            rule.anchoredPosition = new Vector2(0f, -76f);
            rule.gameObject.AddComponent<Image>().color = new Color(Gold.r, Gold.g, Gold.b, 0.6f);

            var content = Node("Content", frame);
            Stretch(content, 46f, 34f, 46f, 92f);
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;
            return content;
        }

        public static RectTransform Row(string name, Transform parent, float height, float spacing = 10f)
        {
            var rect = Node(name, parent);
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = spacing;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            layout.childAlignment = TextAnchor.MiddleLeft;
            rect.gameObject.AddComponent<LayoutElement>().preferredHeight = height;
            return rect;
        }

        public static void Size(Component component, float width = -1f, float height = -1f, float flexibleWidth = -1f)
        {
            var element = component.GetComponent<LayoutElement>();
            if (!element) element = component.gameObject.AddComponent<LayoutElement>();
            if (width >= 0f) element.preferredWidth = width;
            if (height >= 0f) element.preferredHeight = height;
            if (flexibleWidth >= 0f) element.flexibleWidth = flexibleWidth;
        }

        // Painted pill button, label inside. width <= 0 takes the free width of its row
        public static Button Button(Transform parent, string content, float width, Action onClick, out Text label, int fontSize = 22)
        {
            var holder = Node("Button", parent);
            var element = holder.gameObject.AddComponent<LayoutElement>();
            element.preferredHeight = ButtonHeight;
            element.minHeight = ButtonHeight;
            if (width > 0f) element.preferredWidth = width;
            else element.flexibleWidth = 1f;
            var face = Paint(holder, "button");
            face.raycastTarget = true;
            var button = holder.gameObject.AddComponent<Button>();
            button.targetGraphic = face;
            if (UiAssets.Ready)
            {
                button.transition = Selectable.Transition.SpriteSwap;
                // No "selected" sprite: a clicked button must not keep looking hovered
                button.spriteState = new SpriteState
                {
                    highlightedSprite = UiAssets.Sprite("button_hover"),
                    pressedSprite = UiAssets.Sprite("button_pressed"),
                };
            }
            holder.gameObject.AddComponent<CanvasGroup>();
            label = Label("Text", holder, Display, fontSize, Ink, TextAnchor.MiddleCenter, content);
            float margin = width > 0f && width < 140f ? 6f : 30f;
            Stretch(label.rectTransform, margin, 0f, margin, 0f);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = Mathf.Max(10, fontSize - 8);
            label.resizeTextMaxSize = fontSize;
            button.onClick.AddListener(() =>
            {
                if (EventSystem.current) EventSystem.current.SetSelectedGameObject(null);
                onClick?.Invoke();
            });
            return button;
        }

        public static Button Button(Transform parent, string content, float width, Action onClick) =>
            Button(parent, content, width, onClick, out _);

        // Last child of a vertical layout: takes the free height so the rows above keep their own height
        public static void Fill(Transform parent)
        {
            var element = Node("Fill", parent).gameObject.AddComponent<LayoutElement>();
            element.flexibleHeight = 1000f;
            element.minHeight = 0f;
        }

        public static void SetUsable(Button button, bool usable)
        {
            var group = button.GetComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = usable;
            group.alpha = usable ? 1f : 0.45f;
        }

        // A labelled setting row: name on the left, the controls on the right
        public static RectTransform SettingRow(Transform parent, string name, out Text label)
        {
            var row = Row(name, parent, ButtonHeight);
            label = Label("Name", row, Body, 22, Ink, TextAnchor.MiddleLeft, name);
            Size(label, 320f, -1f, 0f);
            return row;
        }

        // Value between two arrows (quality, text size), the arrows call step with -1 / +1
        public static Text Stepper(Transform row, Action<int> step)
        {
            Button(row, "‹", 64f, () => step(-1), out _, 28);
            var plate = Node("Value", row);
            Size(plate, -1f, -1f, 1f);
            Paint(plate, "plaque_no_handles");
            var value = Label("Text", plate, Display, 20, Gold, TextAnchor.MiddleCenter);
            Stretch(value.rectTransform, 8f, 0f, 8f, 0f);
            Button(row, "›", 64f, () => step(1), out _, 28);
            return value;
        }

        // On / off switch drawn as a button that reads its state
        public static Text Switch(Transform row, Func<bool> get, Action<bool> set)
        {
            Text state = null;
            Button(row, "", -1f, () =>
            {
                set(!get());
                state.text = get() ? "Activé" : "Désactivé";
                state.color = get() ? Gold : Faded;
            }, out state);
            state.text = get() ? "Activé" : "Désactivé";
            state.color = get() ? Gold : Faded;
            return state;
        }
    }
}
