using UnityEngine;
using UnityEngine.EventSystems;

namespace Platuva.UI
{
    // Reports when the pointer enters or leaves a UI element
    public class PointerHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public event System.Action<bool> Changed;
        public void OnPointerEnter(PointerEventData eventData) => Changed?.Invoke(true);
        public void OnPointerExit(PointerEventData eventData) => Changed?.Invoke(false);
        void OnDisable() => Changed?.Invoke(false);
    }
}
