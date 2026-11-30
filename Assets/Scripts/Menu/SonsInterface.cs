using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.Menu
{
    // Sons de l'interface : un son discret au survol d'un bouton, un autre au clic.
    // À mettre sur l'objet MenuPlatuva (qui reste chargé d'une scène à l'autre).
    // Tous les boutons d'interface Unity (Button, Toggle...) reçoivent les sons automatiquement,
    // y compris ceux des panneaux faits par l'équipe (Règles, Options, Crédits...) : rien à brancher à la main.
    public class SonsInterface : MonoBehaviour
    {
        public AudioClip survol;
        public AudioClip clic;
        [Range(0f, 1f)] public float volumeSurvol = 0.35f;
        [Range(0f, 1f)] public float volumeClic = 0.7f;

        static SonsInterface instance;
        AudioSource source;
        float prochaineRecherche;
        float dernierSurvol;

        void Awake()
        {
            if (instance != null && instance != this) { enabled = false; return; }
            instance = this;
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.ignoreListenerPause = true;
            SceneManager.sceneLoaded += NouvelleScene;
        }

        void OnDestroy()
        {
            if (instance == this) instance = null;
            SceneManager.sceneLoaded -= NouvelleScene;
        }

        void NouvelleScene(Scene s, LoadSceneMode m) { prochaineRecherche = 0f; }

        // Cherche régulièrement les boutons (les panneaux peuvent être créés ou activés plus tard)
        void Update()
        {
            if (Time.unscaledTime < prochaineRecherche) return;
            prochaineRecherche = Time.unscaledTime + 0.5f;
            foreach (var s in FindObjectsByType<Selectable>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (s is Scrollbar) continue;   // la barre de défilement des règles : pas de son
                if (!s.GetComponent<SonBouton>()) s.gameObject.AddComponent<SonBouton>();
            }
        }

        public static void JouerSurvol()
        {
            if (!instance || !instance.survol) return;
            // Pas de mitraillage quand la souris passe vite sur plusieurs boutons
            if (Time.unscaledTime - instance.dernierSurvol < 0.06f) return;
            instance.dernierSurvol = Time.unscaledTime;
            instance.source.PlayOneShot(instance.survol, instance.volumeSurvol);
        }

        public static void JouerClic()
        {
            if (!instance || !instance.clic) return;
            instance.source.PlayOneShot(instance.clic, instance.volumeClic);
        }
    }
}
