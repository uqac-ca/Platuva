using System.IO;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.Menu.EditorTools
{
    // Unity menu: Platuva > Install menu in open scene (do it in MainMenu)
    // Adds the MenuPlatuva object (title screen) to the scene and disables a possible old MainMenuUI.
    // Images, fonts and the shader are found by name: they can live in any folder of Assets.
    // The menu then stays loaded from one scene to the next and adapts to the Lobby and the game by itself (see MenuIntro).
    public static class MenuBuilder
    {
        const string CanvasName = "MenuPlatuva";
        static readonly Color Engrave = new Color32(0x5d, 0x4c, 0x3c, 0xff);
        static readonly Color GoldDark = new Color32(0x8a, 0x5c, 0x1e, 0xff);
        static readonly Color BodyInk = new Color32(0x4a, 0x3b, 0x2e, 0xff);

        [MenuItem("Platuva/Install menu in open scene")]
        public static void InstallInOpenScene()
        {
            if (!CanStart()) return;
            Scene scene = SceneManager.GetActiveScene();
            if (!EditorUtility.DisplayDialog("Platuva",
                    "Install the new menu in the scene \"" + scene.name + "\"?\n\n" +
                    "- The old menu (MainMenuUI script), if it still exists, will be disabled.\n" +
                    "- The rest of the scene (3D sea, board, cameras) does not change.\n" +
                    "- If the Platuva menu is already in the scene, it is rebuilt.\n\n" +
                    "Only do this in the MainMenu scene (not in Lobby or Game).",
                    "Install", "Cancel"))
                return;
            Install(scene);
            EditorUtility.DisplayDialog("Platuva",
                "Menu installed in \"" + scene.name + "\".\n\nPress Ctrl+S to save the scene, then Play to test.", "OK");
        }

        // Same as the menu item without any dialog (used by tools and tests). The caller saves the scene.
        public static GameObject Install(Scene scene)
        {
            var old = GameObject.Find(CanvasName);
            if (old) Undo.DestroyObjectImmediate(old);

            // Old team menu, if it is still there: disabled (found by name, the script may have been deleted)
            foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().Name != "MainMenuUI") continue;
                Undo.RecordObject(mb, "Disable the old menu");
                mb.enabled = false;
            }

            EnsureEventSystem();
            var canvasGo = BuildCanvas();
            Undo.RegisterCreatedObjectUndo(canvasGo, "Install the Platuva menu");
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = canvasGo;
            return canvasGo;
        }

        static bool CanStart()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Platuva", "Stop Play mode first (the play button at the top), then run the tool again.", "OK");
                return false;
            }
            if (Shader.Find("Platuva/MenuSea") == null)
            {
                EditorUtility.DisplayDialog("Platuva", "Shader Platuva/MenuSea not found. Check that PlatuvaMenuSea.shader is in Assets.", "OK");
                return false;
            }
            return true;
        }

        static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null) return;
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM && !ENABLE_LEGACY_INPUT_MANAGER
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
            Undo.RegisterCreatedObjectUndo(es, "EventSystem");
        }

        static GameObject BuildCanvas()
        {
            var display = Find<Font>("Cinzel-Bold", "Font");
            var body = Find<Font>("CormorantGaramond-SemiBold", "Font");
            var fallback = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (!display) display = fallback;
            if (!body) body = fallback;

            // 1920 x 1080 canvas that fits the screen height, above everything else
            var canvasGo = new GameObject(CanvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 1f;
            Transform c = canvasGo.transform;

            var actions = canvasGo.AddComponent<MenuActions>();

            // Backdrop: the shader sea, a bit bigger than the screen
            var sceneRt = Make("Backdrop", c);
            Stretch(sceneRt);
            sceneRt.offsetMin = new Vector2(-12, -12);
            sceneRt.offsetMax = new Vector2(12, 12);
            var sea = Img("Sea", sceneRt, null);
            Stretch(sea.rectTransform);
            sea.material = CreateSeaMaterial();

            // Title (emblem)
            var title = Img("Title", c, Spr("title_platvva"));
            var titleRt = title.rectTransform;
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -68f); // top of the letters 108 px from the edge (image has a 40 px margin)
            NativeHalf(title);
            var titleGroup = title.gameObject.AddComponent<CanvasGroup>();

            // The 5 plaques
            var buttonsRt = Make("Plaques", c);
            Stretch(buttonsRt);
            var buttonsGroup = buttonsRt.gameObject.AddComponent<CanvasGroup>();
            string[] names = { "rules", "options", "play", "credits", "quit" };
            string[] labels = { "Rules", "Options", "Play", "Credits", "Quit" };
            UnityAction[] calls = { actions.OpenRules, actions.OpenOptions, actions.Play, actions.OpenCredits, actions.Quit };
            float[] widths = { 168f, 168f, 230f, 168f, 168f };
            const float gap = 18f;
            float total = gap * (widths.Length - 1);
            foreach (float w in widths) total += w;
            float x = -total / 2f;
            var plaqueRts = new RectTransform[names.Length];
            // The glows live in a layer behind all the plaques: the halo never spills onto the neighbouring plaque
            var glowLayer = Make("Glows", buttonsRt);
            Stretch(glowLayer);
            for (int i = 0; i < names.Length; i++)
            {
                var b = PlaqueButton("Button_" + labels[i], buttonsRt, Spr("button_" + names[i]), Spr("button_" + names[i] + "_hover"),
                                     Spr(i == 2 ? "glow_big" : "glow_small"), calls[i], glowLayer);
                var rt = (RectTransform)b.transform;
                plaqueRts[i] = rt;
                b.gameObject.AddComponent<CanvasGroup>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(x + widths[i] / 2f, 50f);
                x += widths[i] + gap;
            }

            // Developer button, discreet at the bottom left (editor and development builds only)
            var dev = Img("Button_Dev_LocalTest", c, null);
            dev.color = new Color(0f, 0f, 0f, 0.45f);
            dev.raycastTarget = true;
            var devRt = dev.rectTransform;
            devRt.anchorMin = devRt.anchorMax = Vector2.zero;
            devRt.pivot = Vector2.zero;
            devRt.anchoredPosition = new Vector2(16f, 16f);
            devRt.sizeDelta = new Vector2(270f, 34f);
            var devBtn = dev.gameObject.AddComponent<Button>();
            devBtn.targetGraphic = dev;
            UnityEventTools.AddPersistentListener(devBtn.onClick, actions.LocalTest);
            var devTxt = Txt("Text", devRt, "Dev : test local 2 joueurs", body, 20, new Color(0.95f, 0.88f, 0.76f, 0.9f), TextAnchor.MiddleCenter);
            Stretch(devTxt.rectTransform);
            actions.devButton = dev.gameObject;

            // Rules / Options / Credits panels
            // The rules are long: smaller text in a scrolling area (wheel or bar), the text itself is RulesText below
            actions.rulesPanel = Panel(c, "Panel_Rules", "RÈGLES", display, body, actions, RulesText, out var rulesBody);
            MakeScrollable(rulesBody, 26);
            AddTutorialButton(actions.rulesPanel, display, actions);
            actions.creditsPanel = Panel(c, "Panel_Credits", "CRÉDITS", display, body, actions,
                "Nicolas Defour\n" +
                "Nathan Duhamel\n" +
                "Naémy Fajou\n" +
                "Elian Crouzatier\n" +
                "Yoan Phelep\n" +
                "Raphaël Fanchone Mirre",
                out _);
            actions.optionsPanel = Panel(c, "Panel_Options", "OPTIONS", display, body, actions,
                "Touches de déplacement de la caméra\n<size=22><i>Clique sur la plaque pour changer</i></size>",
                out var optionsBody);
            optionsBody.rectTransform.offsetMin = new Vector2(130f, 400f);
            var plaqueRt = (RectTransform)actions.optionsPanel.transform.Find("Plaque");
            var toggle = PlaqueButton("Button_Keys", plaqueRt, Spr("plaque_large"), null, Spr("glow_wide"), actions.ToggleKeys);
            var toggleRt = (RectTransform)toggle.transform;
            toggleRt.anchorMin = toggleRt.anchorMax = new Vector2(0.5f, 0.5f);
            toggleRt.pivot = new Vector2(0.5f, 0.5f);
            toggleRt.anchoredPosition = new Vector2(0f, -20f);
            var toggleTxt = PlaqueLabel(toggle, "Lettres fixes : WASD, Q / E", display, 24);
            actions.keysText = toggleTxt;

            // Black veil of the start, above everything
            var veil = Img("Veil_Black", c, null);
            Stretch(veil.rectTransform);
            veil.color = Color.black;
            var veilGroup = veil.gameObject.AddComponent<CanvasGroup>();
            veilGroup.blocksRaycasts = false;

            // Intro
            var intro = canvasGo.AddComponent<MenuIntro>();
            intro.sea = sea;
            intro.scene = sceneRt;
            intro.veil = veilGroup;
            intro.title = titleGroup;
            intro.buttons = buttonsGroup;
            intro.plaques = plaqueRts;
            intro.actions = actions;
            return canvasGo;
        }

        // Text of the rules panel, shown to the player so it stays in French (rich text: <b>, <i>, <size>)
        const string RulesText =
            "<b>Le but</b>\n" +
            "Chaque joueur incarne un dieu qui guide son peuple sur une île en formation. " +
            "De 2 à 4 joueurs, chacun avec 20 huttes, 3 temples et 2 tours.\n\n" +

            "<b>Le matériel</b>\n" +
            "La pioche compte 48 tuiles. Chaque tuile a trois cases : un volcan et deux terrains " +
            "(jungle, clairière, sable, roche ou lac). Au centre, trois volcans forment le début de l'île.\n\n" +

            "<b>Un tour de jeu</b>\n" +
            "1. Tu poses la tuile piochée.\n" +
            "2. Tu construis.\n" +
            "Un joueur qui ne peut rien construire après avoir posé sa tuile est éliminé.\n\n" +

            "<b>Poser une tuile</b>\n" +
            "• <i>Agrandir l'île</i> : la tuile se pose au niveau 1, sur des cases vides, en touchant l'île.\n" +
            "• <i>Éruption</i> : la tuile se pose par-dessus d'autres tuiles et monte d'un niveau. " +
            "Son volcan va sur un volcan, tourné autrement ; elle recouvre au moins deux tuiles ; " +
            "ses trois cases sont au même niveau, sans vide dessous.\n" +
            "Une éruption écrase les huttes qu'elle recouvre, mais jamais un village entier, ni un temple, ni une tour.\n" +
            "• <i>Extension</i> Il est possible de poser une tuile n'ayant que deux biomes. En revanche, il n'y en a "+
            "qu'une disponible par joueur alors pense à l'utiliser au bon moment.\n\n" +

            "<b>Construire</b>\n" +
            "Des bâtiments d'un même joueur qui se touchent forment un <i>village</i>. On ne construit jamais sur un volcan.\n" +
            "• <i>Fonder un village</i> : une hutte sur une case libre de niveau 1.\n" +
            "• <i>Étendre un village</i> : choisis un terrain qui touche ton village : toutes les cases libres de ce terrain " +
            "qui touchent le village reçoivent des huttes, autant que leur niveau.\n" +
            "• <i>Temple</i> : contre un de tes villages d'au moins 3 cases, qui n'a pas encore de temple.\n" +
            "• <i>Tour</i> : sur une case de niveau 3 ou plus, contre un de tes villages qui n'a pas encore de tour.\n\n" +

            "<b>Fin de la partie</b>\n" +
            "• <i>Victoire immédiate</i> : le premier à poser tous ses bâtiments de deux types gagne " +
            "(par exemple ses 3 temples et ses 2 tours).\n" +
            "• <i>Fin de la pioche</i> : quand les 48 tuiles sont posées, celui qui a posé le plus de temples gagne, " +
            "puis on compare les tours, puis les huttes.\n" +
            "• <i>Élimination</i> : le dernier joueur encore en jeu gagne.\n\n" +

            "<b>En ligne</b>\n" +
            "L'hôte choisit la durée d'un tour, de 10 secondes à 5 minutes. Si le temps s'écoule, le jeu joue le tour à ta place.\n\n" +

            "<b>Les commandes</b>\n" +
            "Clic gauche : poser · R ou clic droit : tourner la tuile · C : changer le type de la tuile ·" +
            "1, 2, 3 : hutte, temple, tour · Maj : une seule hutte contre ton village · molette : zoom ·"+
            " Tab : voir les niveaux. Les touches de la caméra se choisissent dans les Options.\n\n" +

            "<i>Pour apprendre en jouant, lance le tutoriel.</i>";

        // Puts a panel text in a scrolling area at the same place: mouse wheel or the bar on the right
        //  Scroll (ScrollRect)
        //   +- Viewport (clips the text, catches the wheel)
        //   |   +- Text (grows with its content)
        //   +- Scrollbar
        //       +- Sliding Area
        //           +- Handle
        static void MakeScrollable(Text text, int fontSize)
        {
            text.fontSize = fontSize;
            text.alignment = TextAnchor.UpperLeft;
            var area = text.rectTransform;

            var scrollRt = Make("Scroll", area.parent);
            scrollRt.SetSiblingIndex(area.GetSiblingIndex());
            scrollRt.anchorMin = area.anchorMin;
            scrollRt.anchorMax = area.anchorMax;
            // A bit taller than the plain text area: up to the title, down to the buttons
            scrollRt.offsetMin = new Vector2(110f, 225f);
            scrollRt.offsetMax = new Vector2(-110f, -165f);

            var viewport = Img("Viewport", scrollRt, null);
            viewport.color = new Color(1f, 1f, 1f, 0f);
            viewport.raycastTarget = true;
            var viewportRt = viewport.rectTransform;
            Stretch(viewportRt);
            viewportRt.offsetMax = new Vector2(-30f, 0f); // room for the bar
            viewport.gameObject.AddComponent<RectMask2D>();

            area.SetParent(viewportRt, false);
            area.anchorMin = new Vector2(0f, 1f);
            area.anchorMax = new Vector2(1f, 1f);
            area.pivot = new Vector2(0.5f, 1f);
            area.anchoredPosition = Vector2.zero;
            area.sizeDelta = Vector2.zero;
            area.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var bar = Img("Scrollbar", scrollRt, null);
            bar.color = new Color(BodyInk.r, BodyInk.g, BodyInk.b, 0.2f);
            bar.raycastTarget = true;
            var barRt = bar.rectTransform;
            barRt.anchorMin = new Vector2(1f, 0f);
            barRt.anchorMax = Vector2.one;
            barRt.pivot = new Vector2(1f, 0.5f);
            barRt.sizeDelta = new Vector2(12f, 0f);
            barRt.anchoredPosition = Vector2.zero;
            var sliding = Make("Sliding Area", barRt);
            Stretch(sliding);
            var handle = Img("Handle", sliding, null);
            handle.color = GoldDark;
            handle.raycastTarget = true;
            Stretch(handle.rectTransform);
            var scrollbar = bar.gameObject.AddComponent<Scrollbar>();
            scrollbar.handleRect = handle.rectTransform;
            scrollbar.targetGraphic = handle;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;

            var scroll = scrollRt.gameObject.AddComponent<ScrollRect>();
            scroll.content = area;
            scroll.viewport = viewportRt;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 40f;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        // Rules panel: RETOUR moves to the left, TUTORIEL (solo guided game, see TutorialDirector) goes to the right
        static void AddTutorialButton(GameObject rulesPanel, Font display, MenuActions actions)
        {
            var plaque = (RectTransform)rulesPanel.transform.Find("Plaque");
            var back = (RectTransform)plaque.Find("Button_Back");
            back.anchoredPosition = new Vector2(-140f, back.anchoredPosition.y);

            var tutorial = PlaqueButton("Button_Tutorial", plaque, Spr("plaque_small"), null, Spr("glow_small"), actions.Tutorial);
            var rt = (RectTransform)tutorial.transform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(140f, back.anchoredPosition.y);
            PlaqueLabel(tutorial, "TUTORIEL", display, 24);
        }

        // Full screen panel: dimmed background + big marble plaque with title, text and Back button
        static GameObject Panel(Transform parent, string name, string heading, Font display, Font body,
                                  MenuActions actions, string text, out Text bodyText)
        {
            var dim = Img(name, parent, null);
            Stretch(dim.rectTransform);
            dim.color = new Color(0.03f, 0.02f, 0.04f, 0.55f);
            dim.raycastTarget = true; // blocks the clicks to the plaques behind

            var plaque = Img("Plaque", dim.rectTransform, Spr("panel"));
            NativeHalf(plaque);
            plaque.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            var prt = plaque.rectTransform;

            // The marble is 1000 x 640 in the middle of the image (50 margin)
            var h = Txt("Title", prt, heading, display, 46, GoldDark, TextAnchor.MiddleCenter);
            h.rectTransform.anchorMin = new Vector2(0f, 1f);
            h.rectTransform.anchorMax = new Vector2(1f, 1f);
            h.rectTransform.pivot = new Vector2(0.5f, 1f);
            h.rectTransform.sizeDelta = new Vector2(-100f, 70f);
            h.rectTransform.anchoredPosition = new Vector2(0f, -88f);

            bodyText = Txt("Text", prt, text, body, 30, BodyInk, TextAnchor.UpperCenter);
            var brt = bodyText.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(130f, 220f);
            brt.offsetMax = new Vector2(-130f, -200f);
            bodyText.lineSpacing = 1.1f;

            var back = PlaqueButton("Button_Back", prt, Spr("plaque_small"), null, Spr("glow_small"), actions.ClosePanels);
            var backRt = (RectTransform)back.transform;
            backRt.anchorMin = backRt.anchorMax = new Vector2(0.5f, 0f);
            backRt.pivot = new Vector2(0.5f, 0f);
            backRt.anchoredPosition = new Vector2(0f, 70f);
            PlaqueLabel(back, "RETOUR", display, 24);

            dim.gameObject.SetActive(false);
            return dim.gameObject;
        }

        // Clickable plaque:
        //  Button_X (Button + PlaqueHover, only moves for the exit)
        //   +- Body (lifts on hover)
        //       +- Glow  : soft gold halo behind, invisible at rest
        //       +- Plaque: the marble (click area = the marble only, without the transparent margin)
        //       +- Hover : same plaque with gold text, fading in (if provided)
        // No "Sprite Swap": everything fades, no outline.
        const float SpriteMargin = 30f; // transparent margin around the marble in the images (canvas units)

        static Button PlaqueButton(string name, Transform parent, Sprite normal, Sprite hover, Sprite glow, UnityAction call, Transform glowLayer = null)
        {
            var rootRt = Make(name, parent);
            if (normal) rootRt.sizeDelta = normal.rect.size * 0.5f;

            var body = Make("Body", rootRt);
            Stretch(body);

            Image glowImage = null;
            if (glow)
            {
                glowImage = Img(glowLayer ? "Glow_" + name : "Glow", glowLayer ? glowLayer : body, glow);
                NativeHalf(glowImage);
                glowImage.color = new Color(1f, 1f, 1f, 0f);
            }

            var plaque = Img("Plaque", body, normal);
            Stretch(plaque.rectTransform);
            plaque.raycastTarget = true;
            plaque.raycastPadding = new Vector4(SpriteMargin, SpriteMargin, SpriteMargin, SpriteMargin);

            Image hoverImage = null;
            if (hover)
            {
                hoverImage = Img("Hover", body, hover);
                Stretch(hoverImage.rectTransform);
                hoverImage.color = new Color(1f, 1f, 1f, 0f);
            }

            var b = rootRt.gameObject.AddComponent<Button>();
            b.targetGraphic = plaque;
            b.transition = Selectable.Transition.None;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.Automatic;
            b.navigation = nav;

            var h = rootRt.gameObject.AddComponent<PlaqueHover>();
            h.body = body;
            h.glow = glowImage;
            h.hover = hoverImage;

            if (call != null) UnityEventTools.AddPersistentListener(b.onClick, call);
            return b;
        }

        // Engraved text on an empty plaque (Back, keys): it turns gold on hover
        static Text PlaqueLabel(Button b, string content, Font font, int size)
        {
            var body = (RectTransform)b.transform.Find("Body");
            var t = Txt("Text", body, content, font, size, Engrave, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            var h = b.GetComponent<PlaqueHover>();
            h.label = t;
            h.textColor = Engrave;
            return t;
        }

        // Finds a file by its exact name in the whole project
        static T Find<T>(string name, string type) where T : Object
        {
            foreach (var guid in AssetDatabase.FindAssets(name + " t:" + type))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != name) continue;
                var asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset) return asset;
            }
            return null;
        }

        // Mipmaps + trilinear filtering: sharp images even when the screen is smaller than 1080p
        static void PrepareSprite(string path)
        {
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti == null) return;
            bool change = ti.textureType != TextureImporterType.Sprite || !ti.mipmapEnabled || ti.filterMode != FilterMode.Trilinear
                          || ti.textureCompression != TextureImporterCompression.Uncompressed || ti.maxTextureSize < 4096;
            if (!change) return;
            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Single;
            ti.mipmapEnabled = true;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 4;
            ti.alphaIsTransparency = true;
            ti.maxTextureSize = 4096;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
        }

        // Sea material: reused if it exists, otherwise created next to the shader
        static Material CreateSeaMaterial()
        {
            var mat = Find<Material>("MenuSea", "Material");
            if (mat) return mat;
            var shader = Shader.Find("Platuva/MenuSea");
            string dir = Path.GetDirectoryName(AssetDatabase.GetAssetPath(shader)).Replace('\\', '/');
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, dir + "/MenuSea.mat");
            return mat;
        }

        static RectTransform Make(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        static void Stretch(RectTransform r)
        {
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
        }

        static Image Img(string name, Transform parent, Sprite sprite)
        {
            var rt = Make(name, parent);
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = sprite;
            img.raycastTarget = false;
            return img;
        }

        static Text Txt(string name, Transform parent, string content, Font font, int size, Color color, TextAnchor anchor)
        {
            var rt = Make(name, parent);
            var t = rt.gameObject.AddComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.supportRichText = true;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        // The images were exported at x2: they are shown at half their size in pixels.
        static void NativeHalf(Image img)
        {
            if (img.sprite == null) return;
            img.rectTransform.sizeDelta = img.sprite.rect.size * 0.5f;
        }

        static Sprite Spr(string name)
        {
            var tex = Find<Texture2D>(name, "Texture2D");
            if (tex) PrepareSprite(AssetDatabase.GetAssetPath(tex));
            var s = tex ? AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GetAssetPath(tex)) : null;
            if (s == null) Debug.LogWarning("Platuva: image not found " + name + ".png");
            return s;
        }
    }
}
