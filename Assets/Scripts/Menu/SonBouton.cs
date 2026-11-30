using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Platuva.Menu
{
    // Ajouté automatiquement sur chaque bouton par SonsInterface
    public class SonBouton : MonoBehaviour, IPointerEnterHandler, IPointerClickHandler, ISubmitHandler
    {
        Selectable selectable;

        void Awake() { selectable = GetComponent<Selectable>(); }

        bool Actif => selectable == null || selectable.IsInteractable();

        public void OnPointerEnter(PointerEventData e)
        {
            if (Actif) SonsInterface.JouerSurvol();
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (Actif && e.button == PointerEventData.InputButton.Left) SonsInterface.JouerClic();
        }

        // Validation au clavier ou à la manette
        public void OnSubmit(BaseEventData e)
        {
            if (Actif) SonsInterface.JouerClic();
        }
    }
}
