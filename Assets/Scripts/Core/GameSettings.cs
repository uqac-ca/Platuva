using System;
using UnityEngine;

namespace Platuva.Core
{
    // Player settings of the options window (main menu and pause menu), kept in PlayerPrefs.
    // Audio and graphics apply at once; the accessibility switches are read by the HUD and the board views,
    // which also listen to Changed to update what is already on screen
    public static class GameSettings
    {
        const string Prefix = "Platuva.";

        public static event Action Changed;

        // 0 to 1, the volume of everything (AudioListener)
        public static float Volume
        {
            get => PlayerPrefs.GetFloat(Prefix + "Volume", 1f);
            set
            {
                PlayerPrefs.SetFloat(Prefix + "Volume", Mathf.Clamp01(value));
                AudioListener.volume = Volume;
                Changed?.Invoke();
            }
        }

        // Index in QualitySettings.names
        public static int Quality
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt(Prefix + "Quality", QualitySettings.GetQualityLevel()), 0, QualitySettings.names.Length - 1);
            set
            {
                PlayerPrefs.SetInt(Prefix + "Quality", Mathf.Clamp(value, 0, QualitySettings.names.Length - 1));
                QualitySettings.SetQualityLevel(Quality, true);
                Changed?.Invoke();
            }
        }

        // On the height map (Tab), a line along the edges of every tile, to see the shape of each tile (on by default)
        public static bool TileBorders
        {
            get => GetBool("TileBorders", true);
            set => SetBool("TileBorders", value);
        }

        // Lines between the hexes on the ground of the board (on by default)
        public static bool BoardGrid
        {
            get => GetBool("BoardGrid", true);
            set => SetBool("BoardGrid", value);
        }

        // Camera: the turn keys turn the view smoothly while held (on), or by 45 degree steps per press (off, default)
        public static bool SmoothRotation
        {
            get => GetBool("SmoothRotation", false);
            set => SetBool("SmoothRotation", value);
        }

        // Accessibility: an icon on each terrain and on each player's buildings and shield, not only colors
        public static bool ColorblindIcons
        {
            get => GetBool("ColorblindIcons", false);
            set => SetBool("ColorblindIcons", value);
        }

        // Accessibility: placement previews also drawn as a solid (allowed) or dashed (refused) outline
        public static bool PlacementPatterns
        {
            get => GetBool("PlacementPatterns", false);
            set => SetBool("PlacementPatterns", value);
        }

        // Accessibility: bigger text in the HUD, the menus and the tutorial, fitted to their frames
        public static bool LargeText
        {
            get => GetBool("LargeText", false);
            set => SetBool("LargeText", value);
        }

        // Accessibility: on screen captions for the important sounds of the board
        public static bool Captions
        {
            get => GetBool("Captions", false);
            set => SetBool("Captions", value);
        }

        static bool GetBool(string key, bool fallback) => PlayerPrefs.GetInt(Prefix + key, fallback ? 1 : 0) == 1;

        static void SetBool(string key, bool value)
        {
            PlayerPrefs.SetInt(Prefix + key, value ? 1 : 0);
            Changed?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEvents() => Changed = null;

        // Saved audio and graphics are applied before the first scene
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Apply()
        {
            AudioListener.volume = Volume;
            if (PlayerPrefs.HasKey(Prefix + "Quality")) QualitySettings.SetQualityLevel(Quality, true);
        }
    }
}
