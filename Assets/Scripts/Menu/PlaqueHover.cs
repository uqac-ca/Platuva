using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Platuva.Menu
{
    // Survol d'une plaque de marbre, en fondu :
    //  - une lueur dorée douce apparaît derrière la plaque (image "Lueur") ;
    //  - le texte gravé devient doré (image "Survol" en fondu par-dessus, ou couleur du Text) ;
    //  - la plaque se soulève un peu et grossit très légèrement ; elle s'enfonce quand on clique.
    // Tout bouge dans l'enfant "Corps" : la position de la plaque elle-même reste libre pour l'animation de sortie.
    public class PlaqueHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler,
                               IPointerDownHandler, IPointerUpHandler
    {
        public RectTransform corps;
        public Graphic lueur;
        public Graphic survol;
        public Text texte;
        public Color couleurTexte = new Color32(0x5d, 0x4c, 0x3c, 0xff);
        public Color couleurTexteSurvol = new Color32(0xb0, 0x7a, 0x2a, 0xff);

        public float lift = 8f;
        public float scale = 1.03f;
        public float speed = 12f;

        Selectable selectable;
        CanvasGroup group;
        bool hovered, selected, pressed;
        float k;          // 0 = repos, 1 = survolée
        float press;      // 0 = relâchée, 1 = enfoncée

        void Awake()
        {
            selectable = GetComponent<Selectable>();
            group = GetComponent<CanvasGroup>();
            Apply();
        }

        void LateUpdate()
        {
            // La plaque peut bouger après Update (sortie en cascade) : la lueur se recale
            if (lueur && corps && !lueur.transform.IsChildOf(transform))
                lueur.rectTransform.position = corps.TransformPoint(corps.rect.center);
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
            if (corps)
            {
                corps.anchoredPosition = Vector2.up * (lift * e - 3f * press);
                float s = Mathf.Lerp(1f, scale, e) * Mathf.Lerp(1f, 0.98f, press);
                corps.localScale = new Vector3(s, s, 1f);
            }
            if (lueur)
            {
                // Lueur rangée dans un calque à part (derrière toutes les plaques) : elle suit la plaque
                if (corps && !lueur.transform.IsChildOf(transform))
                {
                    lueur.rectTransform.position = corps.TransformPoint(corps.rect.center);
                    lueur.rectTransform.localScale = corps.localScale;
                }
                SetAlpha(lueur, e * (group ? group.alpha : 1f));
            }
            if (survol) SetAlpha(survol, e);
            if (texte) texte.color = Color.Lerp(couleurTexte, couleurTexteSurvol, e);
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
            // Après un clic à la souris, Unity garde le bouton "sélectionné" : on le libère pour que la lueur s'éteigne
            if (selected && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject)
                EventSystem.current.SetSelectedGameObject(null);
        }
        public void OnSelect(BaseEventData e) { selected = true; }
        public void OnDeselect(BaseEventData e) { selected = false; }
        public void OnPointerDown(PointerEventData e) { pressed = true; }
        public void OnPointerUp(PointerEventData e) { pressed = false; }
    }
}
