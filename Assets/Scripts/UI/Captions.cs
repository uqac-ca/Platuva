using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Core;
using Platuva.Game;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Platuva.UI
{
    // Accessibility: the important sounds of the board written on screen (turn start, timer warning and end,
    // eruption, crushed huts, constructions), like subtitles. Shown when GameSettings.Captions is on
    public class Captions : MonoBehaviour
    {
        const int MaxLines = 4;
        const float Life = 4.5f;
        const float Fade = 0.6f;

        static bool hooked;

        class Line
        {
            public Text Text;
            public CanvasGroup Group;
            public float Born;
        }

        readonly List<Line> lines = new List<Line>();
        RectTransform stack;
        TurnTimer timer;
        GameLoop game;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            if (!hooked)
            {
                hooked = true;
                SceneManager.sceneLoaded += (scene, mode) => Spawn();
            }
            Spawn();
        }

        static void Spawn()
        {
            if (FindFirstObjectByType<Captions>() || !FindFirstObjectByType<GameLoop>()) return;
            new GameObject("Captions").AddComponent<Captions>();
        }

        void Awake()
        {
            try { Build(); }
            catch (System.Exception e) { Debug.LogException(e); }
        }

        void Build()
        {
            game = FindFirstObjectByType<GameLoop>();
            timer = FindFirstObjectByType<TurnTimer>();
            var canvas = UiKit.Canvas("CaptionsCanvas", 40);
            canvas.SetParent(transform, false);
            canvas.GetComponent<GraphicRaycaster>().enabled = false;
            stack = UiKit.Node("Lines", canvas);
            // Top centre, under the frieze: the bottom of the screen belongs to the build buttons
            stack.anchorMin = stack.anchorMax = stack.pivot = new Vector2(0.5f, 1f);
            stack.anchoredPosition = new Vector2(0f, -200f);
            stack.sizeDelta = new Vector2(960f, 220f);
            var layout = stack.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.spacing = 6f;
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            if (timer)
            {
                timer.TurnStarted += OnTurnStarted;
                timer.WarningStarted += OnWarning;
                timer.Expired += OnExpired;
            }
            GameEffectsEvents.CatastropheTriggered += OnCatastrophe;
            GameEffectsEvents.HutsCrushed += OnHutsCrushed;
            GameEffectsEvents.BuildingPlaced += OnBuildingPlaced;
        }

        void OnDestroy()
        {
            if (timer)
            {
                timer.TurnStarted -= OnTurnStarted;
                timer.WarningStarted -= OnWarning;
                timer.Expired -= OnExpired;
            }
            GameEffectsEvents.CatastropheTriggered -= OnCatastrophe;
            GameEffectsEvents.HutsCrushed -= OnHutsCrushed;
            GameEffectsEvents.BuildingPlaced -= OnBuildingPlaced;
        }

        string Name(int player)
        {
            var session = game ? game.Session : null;
            return session != null ? session.PlayerName(player) : $"Joueur {player + 1}";
        }

        bool Mine => timer && timer.IsMyTurn;

        void OnTurnStarted(int player, float total) =>
            Show("Gong", Mine ? "C'est ton tour !" : $"Début du tour de {Name(player)}");

        void OnWarning() =>
            Show("Tic-tac", $"Plus que {Mathf.RoundToInt(timer.WarningSeconds)} secondes" + (Mine ? " pour jouer" : ""));

        void OnExpired() =>
            Show("Sonnerie", Mine ? "Temps écoulé : ton tour est joué automatiquement" : "Temps écoulé : le tour est joué automatiquement");

        void OnCatastrophe(CatastropheEvent e)
        {
            if (!e.IsReplay) Show("Grondement", $"Éruption ! {Name(e.Player)} recouvre l'île au niveau {e.Level + 1}");
        }

        void OnHutsCrushed(HutsCrushedEvent e)
        {
            if (e.IsReplay || e.Huts == null || e.Huts.Count == 0) return;
            int count = 0;
            foreach (var hut in e.Huts) count += Mathf.Max(1, hut.Building.Count);
            Show("Fracas", count == 1 ? "Une hutte est écrasée par la lave" : $"{count} huttes sont écrasées par la lave");
        }

        void OnBuildingPlaced(BuildingPlacedEvent e)
        {
            if (e.IsReplay) return;
            string who = Name(e.Player);
            string what;
            switch (e.Type)
            {
                case BuildingType.Temple: what = $"{who} construit un temple"; break;
                case BuildingType.Tower: what = $"{who} construit une tour"; break;
                default: what = e.Expand ? $"{who} agrandit son village" : $"{who} fonde un village"; break;
            }
            Show("Construction", what);
        }

        // [sound] text, newest at the bottom of the stack
        public void Show(string sound, string text)
        {
            if (!GameSettings.Captions || !stack) return;
            if (lines.Count >= MaxLines) Remove(lines[0]);
            var holder = UiKit.Node("Caption", stack);
            var group = holder.gameObject.AddComponent<CanvasGroup>();
            var image = holder.gameObject.AddComponent<Image>();
            image.color = new Color(0.03f, 0.02f, 0.05f, 0.78f);
            image.raycastTarget = false;
            var fitter = holder.gameObject.AddComponent<HorizontalLayoutGroup>();
            fitter.padding = new RectOffset(18, 18, 6, 6);
            fitter.childControlWidth = fitter.childControlHeight = true;
            fitter.childForceExpandWidth = fitter.childForceExpandHeight = false;
            var label = UiKit.Label("Text", holder, UiKit.Body, 22, Color.white, TextAnchor.MiddleCenter,
                $"<color=#{ColorUtility.ToHtmlStringRGB(UiKit.Gold)}>[{sound}]</color>  {text}");
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            lines.Add(new Line { Text = label, Group = group, Born = Time.unscaledTime });
        }

        void Remove(Line line)
        {
            lines.Remove(line);
            if (line.Group) Destroy(line.Group.gameObject);
        }

        void Update()
        {
            for (int i = lines.Count - 1; i >= 0; i--)
            {
                var line = lines[i];
                float age = Time.unscaledTime - line.Born;
                if (age > Life || !GameSettings.Captions) Remove(line);
                else if (line.Group) line.Group.alpha = Mathf.Clamp01((Life - age) / Fade);
            }
        }
    }
}
