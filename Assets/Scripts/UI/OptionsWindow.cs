using System;
using System.Collections.Generic;
using Platuva.CameraControl;
using Platuva.Core;
using Platuva.Map;
using Platuva.Menu;
using UnityEngine;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Options window, the same from the main menu and from the pause menu: four tabs,
    // Audio, Graphismes, Accessibilité, Contrôles. Every change applies and is saved at once (GameSettings)
    public static class OptionsWindow
    {
        static readonly string[] Tabs = { "Audio", "Graphismes", "Accessibilité", "Contrôles" };
        static int lastTab;

        public static void Open() => Open(lastTab);

        public static void Open(int tab)
        {
            UiAssets.WhenReady(() => Build(tab), () => Build(tab));
        }

        static void Build(int tab)
        {
            var root = WindowLayer.Open("Options");
            var content = UiKit.Window(root, "Options", 1000f, 800f, out _);

            var tabRow = UiKit.Row("Tabs", content, UiKit.ButtonHeight, 10f);
            var pages = new List<GameObject>();
            var tabLabels = new List<Text>();
            var holder = UiKit.Node("Pages", content);
            UiKit.Size(holder, -1f, 540f);
            for (int i = 0; i < Tabs.Length; i++)
            {
                int index = i;
                UiKit.Button(tabRow, Tabs[i], -1f, () => Show(index, pages, tabLabels), out var label, 22);
                tabLabels.Add(label);
                var page = UiKit.Node(Tabs[i], holder);
                UiKit.Stretch(page, 0f, 0f, 0f, 16f);
                var layout = page.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.spacing = 12f;
                layout.childControlWidth = layout.childControlHeight = true;
                layout.childForceExpandWidth = true;
                layout.childForceExpandHeight = false;
                pages.Add(page.gameObject);
            }
            BuildAudio(pages[0].transform);
            BuildGraphics(pages[1].transform);
            BuildAccessibility(pages[2].transform);
            BuildControls(pages[3].transform);
            foreach (var page in pages) UiKit.Fill(page.transform);
            Show(Mathf.Clamp(tab, 0, Tabs.Length - 1), pages, tabLabels);

            UiKit.Fill(content);
            var bottom = UiKit.Row("Buttons", content, UiKit.ButtonHeight);
            bottom.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            UiKit.Button(bottom, "Fermer", 260f, () => WindowLayer.Close(root.gameObject));
        }

        static void Show(int tab, List<GameObject> pages, List<Text> labels)
        {
            lastTab = tab;
            for (int i = 0; i < pages.Count; i++)
            {
                pages[i].SetActive(i == tab);
                labels[i].color = i == tab ? UiKit.Gold : UiKit.Ink;
            }
        }

        static void Heading(Transform page, string text)
        {
            var label = UiKit.Label("Heading", page, UiKit.Display, 26, UiKit.Gold, TextAnchor.MiddleLeft, text);
            UiKit.Size(label, -1f, 40f);
        }

        static void Note(Transform page, string text)
        {
            var label = UiKit.Label("Note", page, UiKit.Body, 18, UiKit.Faded, TextAnchor.UpperLeft, text);
            UiKit.Size(label, -1f, 52f);
        }

        // ---------------------------------------------------------------- audio

        static void BuildAudio(Transform page)
        {
            Heading(page, "Son");
            var row = UiKit.SettingRow(page, "Volume général", out _);
            Text value = null;
            value = UiKit.Stepper(row, step =>
            {
                GameSettings.Volume = Mathf.Round(GameSettings.Volume * 10f + step) / 10f;
                value.text = VolumeText();
            });
            value.text = VolumeText();
            VolumeRow(page, "Musique", () => VolumesAudio.Musique, v => VolumesAudio.Musique = v);
            VolumeRow(page, "Effets sonores", () => VolumesAudio.Effets, v => VolumesAudio.Effets = v);
            var mute = UiKit.SettingRow(page, "Couper le son", out _);
            UiKit.Switch(mute, () => GameSettings.Volume <= 0f, on =>
            {
                GameSettings.Volume = on ? 0f : 0.8f;
                value.text = VolumeText();
            });
            Note(page, "Volume général : tout le son du jeu. Musique : la musique du menu.\n" +
                       "Effets sonores : minuteur, constructions, éruptions et boutons.");
        }

        // Musique et Effets sonores : même affichage que le volume général (de 0 à 100 %, par pas de 10 %)
        static void VolumeRow(Transform page, string name, Func<float> get, Action<float> set)
        {
            var row = UiKit.SettingRow(page, name, out _);
            Text value = null;
            value = UiKit.Stepper(row, step =>
            {
                set(Mathf.Clamp01(Mathf.Round(get() * 10f + step) / 10f));
                value.text = VolumesAudio.Texte(get());
            });
            value.text = VolumesAudio.Texte(get());
        }

        static string VolumeText()
        {
            int percent = Mathf.RoundToInt(GameSettings.Volume * 100f);
            return percent == 0 ? "Muet" : percent + " %";
        }

        // ---------------------------------------------------------------- graphics

        static void BuildGraphics(Transform page)
        {
            Heading(page, "Affichage");
            var row = UiKit.SettingRow(page, "Qualité graphique", out _);
            Text value = null;
            value = UiKit.Stepper(row, step =>
            {
                GameSettings.Quality += step;
                value.text = QualityName(GameSettings.Quality);
            });
            value.text = QualityName(GameSettings.Quality);
            var screen = UiKit.SettingRow(page, "Plein écran", out _);
            UiKit.Switch(screen, () => Screen.fullScreen, on => Screen.fullScreen = on);
            var borders = UiKit.SettingRow(page, "Contours des tuiles", out _);
            UiKit.Switch(borders, () => GameSettings.TileBorders, on => GameSettings.TileBorders = on);
            var grid = UiKit.SettingRow(page, "Quadrillage du plateau", out _);
            UiKit.Switch(grid, () => GameSettings.BoardGrid, on => GameSettings.BoardGrid = on);
            Note(page, "Une qualité plus basse rend le jeu plus fluide sur les petites machines (ombres, anticrénelage, textures).\n" +
                       "Contours des tuiles : sur la carte des hauteurs (Tab), un trait autour de chaque tuile pour voir sa forme.\n" +
                       "Quadrillage : les lignes entre les cases sur le sol de l'île.");
        }

        static string QualityName(int index)
        {
            var names = QualitySettings.names;
            if (index < 0 || index >= names.Length) return "-";
            switch (names[index])
            {
                case "Very Low": return "Très basse";
                case "Low": return "Basse";
                case "Medium": return "Moyenne";
                case "High": return "Haute";
                case "Very High": return "Très haute";
                case "Ultra": return "Ultra";
                default: return names[index];
            }
        }

        // ---------------------------------------------------------------- accessibility

        static void BuildAccessibility(Transform page)
        {
            Heading(page, "Accessibilité");
            UiKit.Switch(UiKit.SettingRow(page, "Icônes des terrains et des joueurs", out var icons),
                () => GameSettings.ColorblindIcons, on => GameSettings.ColorblindIcons = on);
            UiKit.Switch(UiKit.SettingRow(page, "Motifs de pose (plein / hachuré)", out var patterns),
                () => GameSettings.PlacementPatterns, on => GameSettings.PlacementPatterns = on);
            var size = UiKit.SettingRow(page, "Taille du texte", out _);
            Text value = null;
            value = UiKit.Stepper(size, step =>
            {
                GameSettings.LargeText = step > 0;
                value.text = GameSettings.LargeText ? "Grand" : "Normal";
            });
            value.text = GameSettings.LargeText ? "Grand" : "Normal";
            UiKit.Switch(UiKit.SettingRow(page, "Sous-titres et alertes visuelles", out var captions),
                () => GameSettings.Captions, on => GameSettings.Captions = on);
            foreach (var label in new[] { icons, patterns, captions }) UiKit.Size(label, 420f);
            Note(page, "Icônes : un symbole sur chaque terrain et chaque mythologie, pour ne pas dépendre des couleurs.\n" +
                       "Motifs : contour plein si la pose est possible, hachuré sinon. Sous-titres : les sons importants écrits à l'écran.");
        }

        // ---------------------------------------------------------------- controls

        static void BuildControls(Transform page)
        {
            Heading(page, "Clavier et souris");
            var table = UiKit.Node("Table", page);
            // One line of 38 + 2 of spacing per control
            UiKit.Size(table, -1f, 40f * Controls.Length);
            var layout = table.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 2f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var keys = new List<Text>();
            FillControls(table, keys);
            UiKit.Fill(table);

            var row = UiKit.SettingRow(page, "Touches selon le clavier", out var name);
            UiKit.Size(name, 420f);
            UiKit.Switch(row, () => KeyBindings.FollowLayout, on =>
            {
                KeyBindings.FollowLayout = on;
                RefreshControls(keys);
            });
            var smooth = UiKit.SettingRow(page, "Rotation fluide de la vue", out var smoothName);
            UiKit.Size(smoothName, 420f);
            UiKit.Switch(smooth, () => GameSettings.SmoothRotation, on => GameSettings.SmoothRotation = on);
            Note(page, "Activé : les touches suivent leur place sur ton clavier (ZQSD en AZERTY). Désactivé : WASD, Q / E.\n" +
                       "Rotation fluide : la vue tourne tant que la touche est maintenue, sinon par crans de 45°.");
        }

        static readonly (string action, Func<string> keys)[] Controls =
        {
            ("Déplacer la vue", () => KeyBindings.MoveLabel + "  ou  clic molette glissé"),
            ("Tourner la vue", () => KeyBindings.TurnLabel),
            ("Zoomer", () => "Molette"),
            ("Poser la tuile, construire", () => "Clic gauche"),
            ("Tourner la tuile", () => "R  ou  clic droit"),
            ("Choisir la construction", () => "1  2  3"),
            ("Poser une seule hutte", () => "Maj maintenue"),
            ("Changer de tuile (tuiles à 2 cases)", () => "C"),
            ("Carte des hauteurs", HeatKey),
            ("Menu pause", () => "Échap"),
        };

        static string HeatKey()
        {
            var heatmap = UnityEngine.Object.FindFirstObjectByType<HeatmapView>();
            return heatmap ? heatmap.ToggleKey.ToString() : "Tab";
        }

        static void FillControls(Transform table, List<Text> keys)
        {
            foreach (var (action, _) in Controls)
            {
                var line = UiKit.Row("Line", table, 38f, 10f);
                var name = UiKit.Label("Action", line, UiKit.Body, 20, UiKit.Ink, TextAnchor.MiddleLeft, action);
                UiKit.Size(name, 420f, -1f, 0f);
                var key = UiKit.Label("Keys", line, UiKit.BodyBold, 20, UiKit.Gold, TextAnchor.MiddleLeft);
                UiKit.Size(key, -1f, -1f, 1f);
                keys.Add(key);
            }
            RefreshControls(keys);
        }

        static void RefreshControls(List<Text> keys)
        {
            for (int i = 0; i < keys.Count && i < Controls.Length; i++) keys[i].text = Controls[i].keys();
        }
    }
}
