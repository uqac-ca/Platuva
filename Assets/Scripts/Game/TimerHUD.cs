using Platuva.Buildings;
using Platuva.Core;
using UnityEngine;

namespace Platuva.Game
{
    // Turn countdown at the top center: whose turn, time left and a bar that empties
    // Fed only by the TurnTimer events, red and pulsing during the warning
    public class TimerHUD : MonoBehaviour
    {
        [SerializeField] TurnTimer timer;
        [Tooltip("Optional, colors the player name")]
        [SerializeField] BuildingView view;
        [SerializeField] Color barColor = new Color(0.35f, 0.8f, 1f);
        [SerializeField] Color warningColor = new Color(1f, 0.25f, 0.2f);
        [Tooltip("Pulses per second during the warning")]
        [SerializeField] float pulseSpeed = 2f;

        bool running, warning, expired;
        int player = -1;
        float remaining, total;

        void OnEnable()
        {
            timer.TurnStarted += OnTurnStarted;
            timer.Tick += OnTick;
            timer.WarningStarted += OnWarning;
            timer.Expired += OnExpired;
            timer.Stopped += OnStopped;
        }

        void OnDisable()
        {
            timer.TurnStarted -= OnTurnStarted;
            timer.Tick -= OnTick;
            timer.WarningStarted -= OnWarning;
            timer.Expired -= OnExpired;
            timer.Stopped -= OnStopped;
        }

        void OnTurnStarted(int turnPlayer, float seconds)
        {
            running = true;
            warning = expired = false;
            player = turnPlayer;
            total = remaining = seconds;
        }

        void OnTick(float left, float seconds)
        {
            remaining = left;
            total = seconds;
        }

        void OnWarning() => warning = true;
        void OnExpired() => expired = true;
        void OnStopped() => running = false;

        void OnGUI()
        {
            // The clepsydra of the Greek HUD shows the time instead
            if (!running || Hud.CanvasHud) return;

            Hud.Begin();
            float s = Hud.Scale;
            // Under the "Tab height map" hint of HeatmapView (top center, 34 tall)
            var area = new Rect((Screen.width - 340 * s) * 0.5f, 52 * s, 340 * s, 78 * s);
            Hud.Panel(this, area);
            GUILayout.BeginArea(area, GUI.skin.box);

            var session = timer.Game.Session;
            string name = session != null ? session.PlayerName(player) : "?";
            if (view && player >= 0) name = $"<color=#{ColorUtility.ToHtmlStringRGB(view.PlayerColor(player))}>{name}</color>";
            string who = timer.IsMyTurn ? $"{name}, your turn" : name;

            // Pulse between the warning color and white
            var color = warning ? Color.Lerp(warningColor, Color.white, Pulse()) : Color.white;
            string time = expired ? "Time's up!" : Format(remaining);
            GUILayout.Label($"{who}   <size={Mathf.RoundToInt(22 * s)}><b><color=#{ColorUtility.ToHtmlStringRGB(color)}>{time}</color></b></size>", Hud.Rich);

            // Bar under the text
            var bar = GUILayoutUtility.GetRect(10, 10 * s, GUILayout.ExpandWidth(true));
            var previous = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(bar, Texture2D.whiteTexture);
            GUI.color = warning ? warningColor : barColor;
            float fill = total > 0f ? Mathf.Clamp01(remaining / total) : 0f;
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * fill, bar.height), Texture2D.whiteTexture);
            GUI.color = previous;

            GUILayout.EndArea();
        }

        float Pulse() => Mathf.PingPong(Time.unscaledTime * pulseSpeed * 2f, 1f);

        // 0:42, 4:05
        static string Format(float seconds)
        {
            int whole = Mathf.CeilToInt(seconds);
            return $"{whole / 60}:{whole % 60:00}";
        }
    }
}
