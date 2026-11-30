using Platuva.Game;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Short message that fades away, shown just above the mouse: why a click was refused
    // ("Ce n'est pas ton tour", "Niveau insuffisant"...). Kept inside the screen; the same message
    // again restarts its clock instead of piling up. Call FeedbackMessages.Show from anywhere.
    // In a game scene it also answers clicks on the board when it is not our turn (TurnRefusals below)
    public class FeedbackMessages : MonoBehaviour
    {
        const float Hold = 2f;          // fully visible
        const float Fade = 0.7f;        // then fades out
        const float Rise = 24f;         // drifts up while it lives
        const float Pop = 0.12f;        // grows in
        const float Above = 30f;        // gap between the mouse and the bottom of the message

        static readonly Color Ember = new Color(1f, 0.52f, 0.38f);
        static readonly Color Plate = new Color(0.07f, 0.05f, 0.09f, 0.9f);

        static FeedbackMessages instance;

        RectTransform canvasRect, panel;
        Image plate;
        Text label;
        CanvasGroup group;
        Vector2 anchor;
        string shown;
        float shownAt = -100f;
        bool styled;

        // Reset when domain reload is off
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => instance = null;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            WatchTurns();
            SceneManager.sceneLoaded += (scene, mode) => WatchTurns();
        }

        static void WatchTurns()
        {
            if (FindFirstObjectByType<GameLoop>() && !FindFirstObjectByType<TurnRefusals>())
                new GameObject("TurnRefusals").AddComponent<TurnRefusals>();
        }

        public static void Show(string text) => Show(text, Input.mousePosition);

        public static void Show(string text, Vector2 screenPoint)
        {
            if (string.IsNullOrEmpty(text)) return;
            if (!instance)
            {
                instance = new GameObject("FeedbackMessages").AddComponent<FeedbackMessages>();
                instance.Build();
            }
            instance.Display(text, screenPoint);
        }

        void Build()
        {
            var canvasObject = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            var canvas = canvasObject.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;          // above the game HUD
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            // The scaler applies its mode when enabled: turn it off and on so the very first message is placed right
            scaler.enabled = false;
            scaler.enabled = true;
            canvasRect = (RectTransform)canvasObject.transform;

            panel = new GameObject("Message", typeof(RectTransform)).GetComponent<RectTransform>();
            panel.SetParent(canvasRect, false);
            panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 0.5f);
            panel.pivot = new Vector2(0.5f, 0f);
            group = panel.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            plate = panel.gameObject.AddComponent<Image>();
            plate.raycastTarget = false;
            plate.color = Plate;
            var layout = panel.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(30, 30, 14, 14);
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = layout.childForceExpandHeight = false;
            var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            label = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
            label.transform.SetParent(panel, false);
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = 21;
            label.color = Ember;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.raycastTarget = false;
            var shadow = label.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1.5f, -1.5f);

            panel.gameObject.SetActive(false);
        }

        // The painted plate and the fonts of the Greek HUD, once they are loaded
        void Style()
        {
            if (styled || !UiAssets.Ready) return;
            styled = true;
            var sprite = UiAssets.Sprite("plaque_no_handles");
            if (sprite)
            {
                plate.sprite = sprite;
                plate.type = Image.Type.Sliced;
                plate.color = Color.white;
            }
            if (UiAssets.BodyBold) label.font = UiAssets.BodyBold;
        }

        void Display(string text, Vector2 screenPoint)
        {
            Style();
            bool same = text == shown && panel.gameObject.activeSelf && Time.unscaledTime - shownAt < Hold;
            shown = text;
            label.text = text;
            Canvas.ForceUpdateCanvases();
            // Canvas local space has its origin in the middle, like the panel's anchor
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPoint, null, out var local);
            anchor = local + Vector2.up * Above;
            // A repeated click keeps the message up without popping it again
            shownAt = same ? Time.unscaledTime - Pop : Time.unscaledTime;
            panel.gameObject.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
            Place(0f);
        }

        void Place(float rise)
        {
            var size = panel.rect.size;
            var half = canvasRect.rect.size * 0.5f;
            var position = anchor + Vector2.up * rise;
            // Inside the screen, with a small margin
            float left = -half.x + size.x * 0.5f + 12f, right = half.x - size.x * 0.5f - 12f;
            float bottom = -half.y + 12f, top = half.y - size.y - 12f;
            position.x = Mathf.Clamp(position.x, left, Mathf.Max(left, right));
            position.y = Mathf.Clamp(position.y, bottom, Mathf.Max(bottom, top));
            panel.anchoredPosition = position;
        }

        void Update()
        {
            if (!panel || !panel.gameObject.activeSelf) return;
            float age = Time.unscaledTime - shownAt;
            if (age >= Hold + Fade)
            {
                panel.gameObject.SetActive(false);
                return;
            }
            group.alpha = age < Hold ? 1f : 1f - (age - Hold) / Fade;
            float pop = Mathf.Clamp01(age / Pop);
            panel.localScale = Vector3.one * Mathf.Lerp(1.12f, 1f, pop * pop * (3f - 2f * pop));
            float t = age / (Hold + Fade);
            Place(Rise * (1f - (1f - t) * (1f - t)));
        }
    }
}
