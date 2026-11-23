using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Platuva.Menu
{
    // Hover of a marble plaque, all fades:
    //  - a soft gold glow appears behind the plaque ("Glow" image);
    //  - the engraved text turns gold (a "Hover" image fading in on top, or the color of the Text);
    //  - the plaque lifts a little and grows very slightly, and sinks when clicked.
    // Everything moves in the "Body" child: the position of the plaque itself stays free for the exit animation.
    public class PlaqueHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler,
                               IPointerDownHandler, IPointerUpHandler
    {
        [FormerlySerializedAs("corps")] public RectTransform body;
        [FormerlySerializedAs("lueur")] public Graphic glow;
        [FormerlySerializedAs("survol")] public Graphic hover;
        [FormerlySerializedAs("texte")] public Text label;
        [FormerlySerializedAs("couleurTexte")] public Color textColor = new Color32(0x5d, 0x4c, 0x3c, 0xff);
        [FormerlySerializedAs("couleurTexteSurvol")] public Color hoverTextColor = new Color32(0xb0, 0x7a, 0x2a, 0xff);

        public float lift = 8f;
        public float scale = 1.03f;
        public float speed = 12f;

        Selectable selectable;
        CanvasGroup group;
        bool hovered, selected, pressed;
        float k;          // 0 = at rest, 1 = hovered
        float press;      // 0 = released, 1 = pressed

        void Awake()
        {
            selectable = GetComponent<Selectable>();
            group = GetComponent<CanvasGroup>();
            Apply();
        }

        void LateUpdate()
        {
            // The plaque can move after Update (cascade exit): the glow catches up
            if (glow && body && !glow.transform.IsChildOf(transform))
                glow.rectTransform.position = body.TransformPoint(body.rect.center);
        }

        void OnDisable()
        {
            hovered = selected = pressed = false;
            k = press = 0f;
            Apply();
        }

        void Update()
        {
            bool on = (hovered || selected) && (selectable == null || selectable.IsInteractable());
            float a = 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);
            k = Mathf.Lerp(k, on ? 1f : 0f, a);
            press = Mathf.Lerp(press, on && pressed ? 1f : 0f, 1f - Mathf.Exp(-speed * 2f * Time.unscaledDeltaTime));
            Apply();
        }

        void Apply()
        {
            float e = k * k * (3f - 2f * k);
            if (body)
            {
                body.anchoredPosition = Vector2.up * (lift * e - 3f * press);
                float s = Mathf.Lerp(1f, scale, e) * Mathf.Lerp(1f, 0.98f, press);
                body.localScale = new Vector3(s, s, 1f);
            }
            if (glow)
            {
                // Glow kept in a separate layer (behind all the plaques): it follows the plaque
                if (body && !glow.transform.IsChildOf(transform))
                {
                    glow.rectTransform.position = body.TransformPoint(body.rect.center);
                    glow.rectTransform.localScale = body.localScale;
                }
                SetAlpha(glow, e * (group ? group.alpha : 1f));
            }
            if (hover) SetAlpha(hover, e);
            if (label) label.color = Color.Lerp(textColor, hoverTextColor, e);
        }

        static void SetAlpha(Graphic g, float a)
        {
            var c = g.color;
            if (Mathf.Approximately(c.a, a)) return;
            c.a = a;
            g.color = c;
        }

        public void OnPointerEnter(PointerEventData e) { hovered = true; }
        public void OnPointerExit(PointerEventData e)
        {
            hovered = false;
            pressed = false;
            // After a mouse click Unity keeps the button "selected": release it so the glow goes out
            if (selected && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }
        public void OnSelect(BaseEventData e) { selected = true; }
        public void OnDeselect(BaseEventData e) { selected = false; }
        public void OnPointerDown(PointerEventData e) { pressed = true; }
        public void OnPointerUp(PointerEventData e) { pressed = false; }
    }
}
