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
    // Menu Unity : Platuva > Installer le menu dans la scène ouverte (à faire dans MainMenu)
    // Ajoute l'objet MenuPlatuva (écran titre) à la scène et désactive un éventuel ancien MainMenuUI.
    // Les images, polices et le shader sont retrouvés par leur nom : on peut les ranger dans n'importe quel dossier d'Assets.
    // Le menu reste ensuite chargé d'une scène à l'autre et s'adapte tout seul au Lobby et au jeu (voir MenuIntro).
    public static class MenuBuilder
    {
        const string CanvasName = "MenuPlatuva";
        static readonly Color Engrave = new Color32(0x5d, 0x4c, 0x3c, 0xff);
        static readonly Color GoldDark = new Color32(0x8a, 0x5c, 0x1e, 0xff);
        static readonly Color BodyInk = new Color32(0x4a, 0x3b, 0x2e, 0xff);

        [MenuItem("Platuva/Installer le menu dans la scène ouverte")]
        public static void InstallInOpenScene()
        {
            if (!CanStart()) return;
            Scene scene = SceneManager.GetActiveScene();
            if (!EditorUtility.DisplayDialog("Platuva",
                    "Installer le nouveau menu dans la scène « " + scene.name + " » ?\n\n" +
                    "• L'ancien menu (script MainMenuUI), s'il existe encore, sera désactivé.\n" +
                    "• Le reste de la scène (mer 3D, plateau, caméras) ne change pas.\n" +
                    "• Si le menu Platuva est déjà dans la scène, il est reconstruit.\n\n" +
                    "À faire uniquement dans la scène MainMenu (pas dans Lobby ni Game).",
                    "Installer", "Annuler"))
                return;

            var old = GameObject.Find(CanvasName);
            if (old) Undo.DestroyObjectImmediate(old);

            // Ancien menu de l'équipe, s'il est encore là : désactivé (trouvé par son nom, le script peut avoir été supprimé)
            foreach (var mb in Object.FindObjectsOfType<MonoBehaviour>(true))
            {
                if (mb == null || mb.GetType().Name != "MainMenuUI") continue;
                Undo.RecordObject(mb, "Désactiver l'ancien menu");
                mb.enabled = false;
            }

            EnsureEventSystem();
            var canvasGo = BuildCanvas();
            Undo.RegisterCreatedObjectUndo(canvasGo, "Installer le menu Platuva");
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Selection.activeGameObject = canvasGo;
            EditorUtility.DisplayDialog("Platuva",
                "Menu installé dans « " + scene.name + " ».\n\nFais Ctrl+S pour enregistrer la scène, puis Play pour tester.", "OK");
        }

        static bool CanStart()
        {
            if (EditorApplication.isPlaying)
            {
                EditorUtility.DisplayDialog("Platuva", "Arrête d'abord le mode Play (bouton ▶ en haut), puis relance l'outil.", "OK");
                return false;
            }
            if (Shader.Find("Platuva/MenuSea") == null)
            {
                EditorUtility.DisplayDialog("Platuva", "Shader Platuva/MenuSea introuvable. Vérifie que le fichier PlatuvaMenuSea.shader est bien dans Assets.", "OK");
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

            // Canvas 1920 x 1080 qui s'adapte à la hauteur de l'écran, au-dessus de tout le reste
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

            // Décor : la mer en shader, un peu plus grande que l'écran
            var sceneRt = Make("Decor", c);
            Stretch(sceneRt);
            sceneRt.offsetMin = new Vector2(-12, -12);
            sceneRt.offsetMax = new Vector2(12, 12);
            var sea = Img("Mer", sceneRt, null);
            Stretch(sea.rectTransform);
            sea.material = CreateSeaMaterial();

            // Titre (emblème)
            var title = Img("Titre", c, Spr("titre_platvva"));
            var titleRt = title.rectTransform;
            titleRt.anchorMin = titleRt.anchorMax = new Vector2(0.5f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -68f); // haut des lettres à 108 px du bord (image avec 40 px de marge)
            NativeHalf(title);
            var titleGroup = title.gameObject.AddComponent<CanvasGroup>();

            // Les 5 plaques
            var buttonsRt = Make("Plaques", c);
            Stretch(buttonsRt);
            var buttonsGroup = buttonsRt.gameObject.AddComponent<CanvasGroup>();
            string[] names = { "regles", "options", "jouer", "credits", "quitter" };
            string[] labels = { "Regles", "Options", "Jouer", "Credits", "Quitter" };
            UnityAction[] calls = { actions.OuvrirRegles, actions.OuvrirOptions, actions.Jouer, actions.OuvrirCredits, actions.Quitter };
            float[] widths = { 168f, 168f, 230f, 168f, 168f };
            const float gap = 18f;
            float total = gap * (widths.Length - 1);
            foreach (float w in widths) total += w;
            float x = -total / 2f;
            var plaqueRts = new RectTransform[names.Length];
            // Les lueurs sont dans un calque derrière toutes les plaques : le halo ne déborde jamais sur la plaque voisine
            var glowLayer = Make("Lueurs", buttonsRt);
            Stretch(glowLayer);
            for (int i = 0; i < names.Length; i++)
            {
                var b = PlaqueButton("Bouton_" + labels[i], buttonsRt, Spr("bouton_" + names[i]), Spr("bouton_" + names[i] + "_survol"),
                                     Spr(i == 2 ? "lueur_grande" : "lueur_petite"), calls[i], glowLayer);
                var rt = (RectTransform)b.transform;
                plaqueRts[i] = rt;
                b.gameObject.AddComponent<CanvasGroup>();
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
                rt.pivot = new Vector2(0.5f, 0f);
                rt.anchoredPosition = new Vector2(x + widths[i] / 2f, 50f);
                x += widths[i] + gap;
            }

            // Bouton développeur, discret en bas à gauche (éditeur et builds de dev seulement)
            var dev = Img("Bouton_Dev_TestLocal", c, null);
            dev.color = new Color(0f, 0f, 0f, 0.45f);
            dev.raycastTarget = true;
            var devRt = dev.rectTransform;
            devRt.anchorMin = devRt.anchorMax = Vector2.zero;
            devRt.pivot = Vector2.zero;
            devRt.anchoredPosition = new Vector2(16f, 16f);
            devRt.sizeDelta = new Vector2(270f, 34f);
            var devBtn = dev.gameObject.AddComponent<Button>();
            devBtn.targetGraphic = dev;
            UnityEventTools.AddPersistentListener(devBtn.onClick, actions.TestLocal);
            var devTxt = Txt("Texte", devRt, "Dev : test local 2 joueurs", body, 20, new Color(0.95f, 0.88f, 0.76f, 0.9f), TextAnchor.MiddleCenter);
            Stretch(devTxt.rectTransform);
            actions.boutonDev = dev.gameObject;

            // Panneaux Règles / Options / Crédits
            actions.panneauRegles = Panneau(c, "Panneau_Regles", "RÈGLES", display, body, actions,
                "", // vide pour l'instant : texte à écrire dans MenuPlatuva > Panneau_Regles > Plaque > Texte
                out _);
            actions.panneauCredits = Panneau(c, "Panneau_Credits", "CRÉDITS", display, body, actions,
                "Nicolas Defour\n" +
                "Nathan Duhamel\n" +
                "Naémy Fajou\n" +
                "Elian Crouzatier\n" +
                "Yoan Phelep\n" +
                "Raphaël Fanchone Mirre",
                out _);
            actions.panneauOptions = Panneau(c, "Panneau_Options", "OPTIONS", display, body, actions,
                "Touches de déplacement de la caméra\n<size=22><i>Clique sur la plaque pour changer</i></size>",
                out var optionsBody);
            optionsBody.rectTransform.offsetMin = new Vector2(130f, 400f);
            var plaqueRt = (RectTransform)actions.panneauOptions.transform.Find("Plaque");
            var toggle = PlaqueButton("Bouton_Touches", plaqueRt, Spr("plaque_large"), null, Spr("lueur_large"), actions.BasculerTouches);
            var toggleRt = (RectTransform)toggle.transform;
            toggleRt.anchorMin = toggleRt.anchorMax = new Vector2(0.5f, 0.5f);
            toggleRt.pivot = new Vector2(0.5f, 0.5f);
            toggleRt.anchoredPosition = new Vector2(0f, -20f);
            var toggleTxt = PlaqueLabel(toggle, "Lettres fixes : WASD, Q / E", display, 24);
            actions.texteTouches = toggleTxt;

            // Voile noir du début, au-dessus de tout
            var veil = Img("Voile_Noir", c, null);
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

        // Panneau plein écran : fond assombri + grande plaque de marbre avec titre, texte et bouton Retour
        static GameObject Panneau(Transform parent, string name, string heading, Font display, Font body,
                                  MenuActions actions, string text, out Text bodyText)
        {
            var dim = Img(name, parent, null);
            Stretch(dim.rectTransform);
            dim.color = new Color(0.03f, 0.02f, 0.04f, 0.55f);
            dim.raycastTarget = true; // bloque les clics vers les plaques derrière

            var plaque = Img("Plaque", dim.rectTransform, Spr("panneau"));
            NativeHalf(plaque);
            plaque.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            var prt = plaque.rectTransform;

            // Le marbre fait 1000 x 640 au centre de l'image (marge de 50)
            var h = Txt("Titre", prt, heading, display, 46, GoldDark, TextAnchor.MiddleCenter);
            h.rectTransform.anchorMin = new Vector2(0f, 1f);
            h.rectTransform.anchorMax = new Vector2(1f, 1f);
            h.rectTransform.pivot = new Vector2(0.5f, 1f);
            h.rectTransform.sizeDelta = new Vector2(-100f, 70f);
            h.rectTransform.anchoredPosition = new Vector2(0f, -88f);

            bodyText = Txt("Texte", prt, text, body, 30, BodyInk, TextAnchor.UpperCenter);
            var brt = bodyText.rectTransform;
            brt.anchorMin = Vector2.zero;
            brt.anchorMax = Vector2.one;
            brt.offsetMin = new Vector2(130f, 220f);
            brt.offsetMax = new Vector2(-130f, -200f);
            bodyText.lineSpacing = 1.1f;

            var back = PlaqueButton("Bouton_Retour", prt, Spr("plaque_petite"), null, Spr("lueur_petite"), actions.FermerPanneaux);
            var backRt = (RectTransform)back.transform;
            backRt.anchorMin = backRt.anchorMax = new Vector2(0.5f, 0f);
            backRt.pivot = new Vector2(0.5f, 0f);
            backRt.anchoredPosition = new Vector2(0f, 70f);
            PlaqueLabel(back, "RETOUR", display, 24);

            dim.gameObject.SetActive(false);
            return dim.gameObject;
        }

        // Plaque cliquable :
        //  Bouton_X (Button + PlaqueHover, ne bouge que pour la sortie)
        //   └ Corps (se soulève au survol)
        //       ├ Lueur  : halo doré doux derrière, invisible au repos
        //       ├ Plaque : le marbre (zone de clic = le marbre seul, sans la marge transparente)
        //       └ Survol : même plaque avec le texte doré, en fondu (si fournie)
        // Pas de "Sprite Swap" : tout se fait en fondu, sans contour.
        const float SpriteMargin = 30f; // marge transparente autour du marbre dans les images (en unités du canvas)

        static Button PlaqueButton(string name, Transform parent, Sprite normal, Sprite hover, Sprite glow, UnityAction call, Transform glowLayer = null)
        {
            var rootRt = Make(name, parent);
            if (normal) rootRt.sizeDelta = normal.rect.size * 0.5f;

            var corps = Make("Corps", rootRt);
            Stretch(corps);

            Image lueur = null;
            if (glow)
            {
                lueur = Img(glowLayer ? "Lueur_" + name : "Lueur", glowLayer ? glowLayer : corps, glow);
                NativeHalf(lueur);
                lueur.color = new Color(1f, 1f, 1f, 0f);
            }

            var plaque = Img("Plaque", corps, normal);
            Stretch(plaque.rectTransform);
            plaque.raycastTarget = true;
            plaque.raycastPadding = new Vector4(SpriteMargin, SpriteMargin, SpriteMargin, SpriteMargin);

            Image survol = null;
            if (hover)
            {
                survol = Img("Survol", corps, hover);
                Stretch(survol.rectTransform);
                survol.color = new Color(1f, 1f, 1f, 0f);
            }

            var b = rootRt.gameObject.AddComponent<Button>();
            b.targetGraphic = plaque;
            b.transition = Selectable.Transition.None;
            var nav = b.navigation;
            nav.mode = Navigation.Mode.Automatic;
            b.navigation = nav;

            var h = rootRt.gameObject.AddComponent<PlaqueHover>();
            h.corps = corps;
            h.lueur = lueur;
            h.survol = survol;

            if (call != null) UnityEventTools.AddPersistentListener(b.onClick, call);
            return b;
        }

        // Texte gravé sur une plaque vide (Retour, touches) : il passe en doré au survol
        static Text PlaqueLabel(Button b, string content, Font font, int size)
        {
            var corps = (RectTransform)b.transform.Find("Corps");
            var t = Txt("Texte", corps, content, font, size, Engrave, TextAnchor.MiddleCenter);
            Stretch(t.rectTransform);
            var h = b.GetComponent<PlaqueHover>();
            h.texte = t;
            h.couleurTexte = Engrave;
            return t;
        }

        // Cherche un fichier par son nom exact dans tout le projet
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

        // Mipmaps + filtrage trilinéaire : images nettes même quand l'écran est plus petit que 1080p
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

        // Matériau de la mer : réutilisé s'il existe, sinon créé à côté du shader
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

        // Les images ont été exportées en x2 : on les affiche à la moitié de leur taille en pixels.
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
            if (s == null) Debug.LogWarning("Platuva : image introuvable " + name + ".png");
            return s;
        }
    }
}
