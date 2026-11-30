using UnityEngine;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Illustrated rules reminder: tile placement (expansion, eruption), the four build actions, how to win.
    // Opened from the pause menu (and usable from any scene)
    public static class RulesSheet
    {
        public static void Open()
        {
            UiAssets.WhenReady(Build, Build);
        }

        static void Build()
        {
            var root = WindowLayer.Open("Rules");
            var content = UiKit.Window(root, "Rappel des règles", 1560f, 880f, out _);

            var columns = UiKit.Row("Columns", content, 660f, 36f);
            var columnsLayout = columns.GetComponent<HorizontalLayoutGroup>();
            columnsLayout.childAlignment = TextAnchor.UpperLeft;
            columnsLayout.childForceExpandWidth = true;

            var tile = Column(columns, "1. Poser sa tuile");
            Item(tile, Sprite("icon_tile"), "<b>Chaque tour</b>, pose d'abord la tuile tirée : un volcan et deux terrains. Clic droit ou R pour la tourner.");
            Item(tile, Sprite("icon_tile"), "<b>Agrandissement</b> : au niveau 1, en touchant l'île. La toute première tuile couvre le centre.");
            Item(tile, Icon("icone_volcan"), "<b>Éruption</b> : le volcan sur un volcan, orienté autrement, au-dessus d'au moins deux tuiles et sans vide dessous. La pile monte d'un niveau.");
            Item(tile, Sprite("helmet"), "Une éruption écrase les huttes recouvertes, mais jamais un temple, une tour ni un village entier.");

            var build = Column(columns, "2. Construire");
            Item(build, Sprite("large_hut"), "<b>Fonder un village</b> : une hutte sur un hexagone libre de niveau 1.");
            Item(build, Sprite("large_hut"), "<b>Agrandir</b> : contre ton village, des huttes sur tous les hexagones libres d'un même terrain, autant que leur niveau.");
            Item(build, Sprite("large_temple"), "<b>Temple</b> : contre un de tes villages d'au moins 3 hexagones, qui n'a pas encore de temple.");
            Item(build, Sprite("large_tower"), "<b>Tour</b> : sur un hexagone de niveau 3 ou plus, contre un de tes villages sans tour.");

            var win = Column(columns, "3. Gagner");
            Item(win, Sprite("laurel_wreath"), "<b>Victoire immédiate</b> : place tous tes bâtiments de deux types sur trois (huttes, temples, tours).");
            Item(win, Sprite("helmet"), "Si tu ne peux plus rien construire, tu es <b>éliminé</b>. Le dernier joueur en lice gagne.");
            Item(win, Sprite("laurel_wreath"), "<b>Fin des tuiles</b> : le plus de temples l'emporte, puis de tours, puis de huttes.");
            Item(win, Sprite("icon_tile"), "Chaque tour a son <b>minuteur</b> : à zéro, le tour est joué pour toi.");

            UiKit.Fill(tile);
            UiKit.Fill(build);
            UiKit.Fill(win);
            UiKit.Fill(content);
            var row = UiKit.Row("Buttons", content, UiKit.ButtonHeight);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            UiKit.Button(row, "Fermer", 260f, () => WindowLayer.Close(root.gameObject));
        }

        static Sprite Sprite(string name) => UiAssets.Ready ? UiAssets.Sprite(name) : null;
        static Sprite Icon(string name) => Resources.Load<Sprite>("UI/Accessibility/" + name);

        static RectTransform Column(Transform parent, string title)
        {
            var column = UiKit.Node(title, parent);
            UiKit.Size(column, -1f, -1f, 1f);
            var layout = column.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 14f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var heading = UiKit.Label("Title", column, UiKit.Display, 26, UiKit.Gold, TextAnchor.MiddleLeft, title);
            UiKit.Size(heading, -1f, 40f);
            return column;
        }

        // One illustrated line: picture on the left, text on the right
        static void Item(Transform column, Sprite picture, string text)
        {
            var row = UiKit.Row("Item", column, 132f, 14f);
            row.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.UpperLeft;
            var frame = UiKit.Node("Picture", row);
            UiKit.Size(frame, 104f, 104f, 0f);
            var image = frame.gameObject.AddComponent<Image>();
            image.sprite = picture;
            image.preserveAspect = true;
            image.raycastTarget = false;
            if (!picture) image.color = Color.clear;
            var label = UiKit.Label("Text", row, UiKit.Body, 20, UiKit.Ink, TextAnchor.UpperLeft, text);
            UiKit.Size(label, -1f, -1f, 1f);
        }
    }
}
