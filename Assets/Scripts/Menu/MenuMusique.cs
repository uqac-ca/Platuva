using UnityEngine;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
using UnityEngine.InputSystem;
#endif

namespace Platuva.Menu
{
    // Musique de l'écran titre, à mettre sur l'objet MenuPlatuva (qui reste chargé d'une scène à l'autre).
    //  - Premier lancement : l'intro (calée sur l'animation : mer, lever du soleil, titre à 8,2 s) puis la boucle, sans coupure.
    //  - Intro passée (clic ou touche) : la boucle prend le relais en fondu.
    //  - Lobby : la musique continue. Partie (scène Game) : fondu vers le silence. Retour au menu : la boucle revient en fondu.
    public class MenuMusique : MonoBehaviour
    {
        [Header("Fichiers audio")]
        [Tooltip("menu_intro : joué une seule fois au lancement du jeu")]
        public AudioClip intro;
        [Tooltip("menu_mare_nostrum : tourne en boucle ensuite")]
        public AudioClip boucle;
        [Tooltip("Facultatif : même morceau que la boucle mais sans la mer au début. Joué une fois quand on arrive directement " +
                 "sur le menu (intro passée, retour d'une partie), puis la boucle prend le relais")]
        public AudioClip debutSansMer;

        [Header("Réglages")]
        [Range(0f, 1f)] public float volume = 0.8f;
        [Tooltip("Moment de l'intro où la boucle commence (secondes)")]
        public float debutBoucle = 10f;
        [Tooltip("Durée des fondus (secondes)")]
        public float fondu = 1.2f;
        [Tooltip("Scènes où la musique se tait (séparées par des virgules)")]
        public string scenesSilencieuses = "Game";

        static bool introJouee;
        AudioSource srcIntro, srcBoucle, srcDebut;
        float gIntro = 1f, gIntroCible = 1f;      // fondu de l'intro quand on la passe
        float gBoucle = 1f, gBoucleCible = 1f;    // fondu d'entrée de la boucle
        float gScene = 1f, gSceneCible = 1f;      // silence pendant la partie
        double finIntroDsp;
        bool enIntro;
        bool demarre;   // Start a eu lieu : avant, on ignore les changements de scène (chargement du jeu)

        void Awake()
        {
            srcIntro = gameObject.AddComponent<AudioSource>();
            srcBoucle = gameObject.AddComponent<AudioSource>();
            srcDebut = gameObject.AddComponent<AudioSource>();
            foreach (var s in new[] { srcIntro, srcBoucle, srcDebut })
            {
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                s.ignoreListenerPause = true;
            }
            srcIntro.clip = intro;
            srcBoucle.clip = boucle;
            srcBoucle.loop = true;
            // Réglage « Musique » des options (et pas « Effets sonores »)
            VolumesAudio.SourcesMusique.Add(srcIntro);
            VolumesAudio.SourcesMusique.Add(srcBoucle);
            VolumesAudio.SourcesMusique.Add(srcDebut);
        }

        void OnDestroy()
        {
            VolumesAudio.SourcesMusique.Remove(srcIntro);
            VolumesAudio.SourcesMusique.Remove(srcBoucle);
            VolumesAudio.SourcesMusique.Remove(srcDebut);
        }

        void OnEnable() { SceneManager.activeSceneChanged += SceneChangee; }
        void OnDisable() { SceneManager.activeSceneChanged -= SceneChangee; }

        void Start()
        {
            demarre = true;
            if (boucle == null) return;
            srcIntro.Stop();
            srcBoucle.Stop();
            srcDebut.Stop();
            double maintenant = AudioSettings.dspTime + 0.1;
            if (!introJouee && intro != null)
            {
                // Intro puis boucle, enchaînées à l'échantillon près
                introJouee = true;
                enIntro = true;
                srcIntro.PlayScheduled(maintenant);
                finIntroDsp = maintenant + debutBoucle;
                srcBoucle.PlayScheduled(finIntroDsp);
            }
            else
            {
                // Retour au menu (ou pas d'intro) : la musique directement, sans la mer
                LancerDirect();
            }
            AppliquerScene(SceneManager.GetActiveScene().name, true);
            MajVolumes();
        }

        void SceneChangee(Scene avant, Scene apres)
        {
            // Au lancement, Bootstrap change de scène avant que la musique ait démarré : Start s'en occupe
            if (!demarre) return;
            AppliquerScene(apres.name, false);
        }

        void AppliquerScene(string nom, bool immediat)
        {
            bool silence = false;
            foreach (var s in scenesSilencieuses.Split(','))
                if (s.Trim() == nom) silence = true;
            gSceneCible = silence ? 0f : 1f;
            if (immediat) gScene = gSceneCible;
            // On revient d'une partie : la boucle reprend
            if (!silence && boucle != null && !srcBoucle.isPlaying && !srcDebut.isPlaying && !enIntro)
                LancerDirect();
        }

        void Update()
        {
            // Intro passée par le joueur (même règle que MenuIntro) : la boucle démarre tout de suite
            if (enIntro)
            {
                if (AudioSettings.dspTime >= finIntroDsp) enIntro = false;
                else if (ToucheOuClic()) PasserIntro();
            }

            float pas = Time.unscaledDeltaTime / Mathf.Max(0.05f, fondu);
            gIntro = Mathf.MoveTowards(gIntro, gIntroCible, pas * 1.6f);
            gBoucle = Mathf.MoveTowards(gBoucle, gBoucleCible, pas);
            gScene = Mathf.MoveTowards(gScene, gSceneCible, pas * 0.8f);
            if (gIntro <= 0f && srcIntro.isPlaying) srcIntro.Stop();
            if (gScene <= 0f && !enIntro && (srcBoucle.isPlaying || srcDebut.isPlaying))
            {
                srcBoucle.Stop();
                srcDebut.Stop();
            }
            MajVolumes();
        }

        void PasserIntro()
        {
            enIntro = false;
            gIntroCible = 0f;
            LancerDirect();
        }

        // Musique lancée directement, sans la mer : le début sans mer une fois, puis la boucle enchaînée à l'échantillon près.
        // Sans fichier « début sans mer » : la boucle seule, en fondu.
        void LancerDirect()
        {
            srcBoucle.Stop();          // annule un départ programmé
            srcDebut.Stop();
            if (debutSansMer != null)
            {
                gBoucle = 1f;          // le morceau commence déjà par une montée douce : pas de fondu
                srcDebut.clip = debutSansMer;
                double depart = AudioSettings.dspTime + 0.05;
                srcDebut.PlayScheduled(depart);
                srcBoucle.PlayScheduled(depart + (double)debutSansMer.samples / debutSansMer.frequency);
            }
            else
            {
                gBoucle = 0f;
                srcBoucle.Play();
            }
        }

        void MajVolumes()
        {
            float v = volume * VolumesAudio.Musique * VolumesAudio.Attenuation;
            srcIntro.volume = v * gIntro * gScene;
            srcBoucle.volume = v * gBoucle * gScene;
            srcDebut.volume = v * gBoucle * gScene;
        }

        static bool ToucheOuClic()
        {
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            bool key = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            return key || click;
#else
            return Input.anyKeyDown;
#endif
        }
    }
}
