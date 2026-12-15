using System.Collections.Generic;
using UnityEngine;

namespace Platuva.Menu
{
    // Volumes « Musique » et « Effets sonores » des options, enregistrés sur la machine du joueur.
    // Le volume général (GameSettings.Volume) reste au-dessus des deux.
    //  - Musique : appliqué par MenuMusique.
    //  - Effets sonores : appliqué automatiquement à toutes les autres sources de son du jeu
    //    (minuteur, constructions, éruptions, boutons...) par l'objet VolumeEffets, créé tout seul au lancement.
    public static class VolumesAudio
    {
        const string CleMusique = "platuva_volume_musique";
        const string CleEffets = "platuva_volume_effets";

        static float? musique, effets;

        public static float Musique
        {
            get => musique ??= PlayerPrefs.GetFloat(CleMusique, 1f);
            set { musique = Mathf.Clamp01(value); PlayerPrefs.SetFloat(CleMusique, musique.Value); PlayerPrefs.Save(); }
        }

        public static float Effets
        {
            get => effets ??= PlayerPrefs.GetFloat(CleEffets, 1f);
            set { effets = Mathf.Clamp01(value); PlayerPrefs.SetFloat(CleEffets, effets.Value); PlayerPrefs.Save(); }
        }

        // Baisse temporaire de la musique (fenêtre « Quitter le jeu ? » ouverte) : 1 = normal
        public static float Attenuation = 1f;

        public static string Texte(float v)
        {
            int p = Mathf.RoundToInt(v * 100f);
            return p == 0 ? "Muet" : p + " %";
        }

        // Sources de musique : le réglage Effets sonores ne les touche pas
        public static readonly HashSet<AudioSource> SourcesMusique = new HashSet<AudioSource>();
    }

    // Applique le volume Effets sonores à toutes les sources qui ne sont pas de la musique.
    // Garde le volume voulu par chaque script et le multiplie : si un script change le volume d'une source, c'est respecté.
    public class VolumeEffets : MonoBehaviour
    {
        class Etat { public float voulu; public float pose; }

        readonly Dictionary<AudioSource, Etat> suivies = new Dictionary<AudioSource, Etat>();
        readonly List<AudioSource> aRetirer = new List<AudioSource>();
        float prochain;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Creer()
        {
            var go = new GameObject("VolumeEffets");
            DontDestroyOnLoad(go);
            go.AddComponent<VolumeEffets>();
        }

        void Update()
        {
            if (Time.unscaledTime < prochain) return;
            prochain = Time.unscaledTime + 0.1f;

            float effets = VolumesAudio.Effets;
            foreach (var s in FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (VolumesAudio.SourcesMusique.Contains(s)) continue;
                if (!suivies.TryGetValue(s, out var e))
                {
                    e = new Etat { voulu = s.volume, pose = -1f };
                    suivies.Add(s, e);
                }
                else if (!Mathf.Approximately(s.volume, e.pose))
                {
                    e.voulu = s.volume;   // un script a changé le volume de la source
                }
                float v = e.voulu * effets;
                if (!Mathf.Approximately(s.volume, v)) s.volume = v;
                e.pose = s.volume;
            }

            // Oublie les sources détruites
            aRetirer.Clear();
            foreach (var k in suivies.Keys) if (k == null) aRetirer.Add(k);
            foreach (var k in aRetirer) suivies.Remove(k);
        }
    }
}
