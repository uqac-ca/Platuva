using Platuva.Core;
using Platuva.UI;
using UnityEngine;

namespace Platuva.Multiplayer
{
    public class MultiplayerTestUI : MonoBehaviour
    {
        [SerializeField] LobbySession session;
        [Tooltip("Shown at the top of the screen until a game starts")]
        [SerializeField] Texture2D logo;
        [SerializeField] float logoWidth = 760f;

        string joinCode = "";
        // The panel fades in (and slides a little from the left) when the scene opens
        [SerializeField] float fadeIn = 0.45f;
        float shownAt;

        void OnEnable() { shownAt = Time.unscaledTime; }

        public bool IsPointerOverPanel => Hud.IsPointerOver(this) || LobbyHud.PointerOver || ChatHud.PointerOver;

        void OnGUI()
        {
            // The canvas panel of UI.LobbyHud replaces this one
            if (LobbyHud.Active) return;

            // The session lives in Bootstrap
            if (!session) session = LobbySession.Instance;
            if (!session) return;
            // The local dev test has no room
            if (SceneFlow.LocalTest) return;

            Hud.Begin();
            float s = Hud.Scale;
            float k = fadeIn > 0f ? Mathf.Clamp01((Time.unscaledTime - shownAt) / fadeIn) : 1f;
            k = 1f - (1f - k) * (1f - k) * (1f - k);
            var oldColor = GUI.color;
            GUI.color = new Color(oldColor.r, oldColor.g, oldColor.b, oldColor.a * k);

            if (logo && session.Current != LobbySession.Phase.Game)
            {
                // Centered on the free space right of the panel, so they never overlap
                float left = 320 * s;
                float width = Mathf.Min(logoWidth * s, Screen.width - left - 20 * s);
                float height = width * logo.height / logo.width;
                float x = left + (Screen.width - left - width) * 0.5f;
                GUI.DrawTexture(new Rect(x, 60 * s, width, height), logo, ScaleMode.ScaleToFit);
            }
            // Stops above the turn panel of GameHUD (190 tall at the bottom left) on short screens
            float panelHeight = Mathf.Min(420 * s, Screen.height - 210 * s);
            var panel = new Rect((10 - 24 * (1f - k)) * s, 10 * s, 300 * s, panelHeight);
            Hud.Panel(this, panel);

            GUILayout.BeginArea(panel, GUI.skin.box);
            switch (session.Current)
            {
                case LobbySession.Phase.Offline:
                    if (GUILayout.Button("Retry sign in")) _ = session.SignIn();
                    break;
                case LobbySession.Phase.Connecting:
                    GUILayout.Label("Signing in...");
                    break;
                case LobbySession.Phase.Busy:
                    GUILayout.Label("Please wait...");
                    break;
                case LobbySession.Phase.Menu:
                    DrawMenu(s);
                    break;
                case LobbySession.Phase.Room:
                case LobbySession.Phase.Game:
                    DrawRoom(s);
                    break;
            }

            GUILayout.FlexibleSpace();
            if (!string.IsNullOrEmpty(session.Status)) GUILayout.Label(session.Status, Hud.Rich);

            // Outside a room only
            bool inRoom = session.Current == LobbySession.Phase.Room || session.Current == LobbySession.Phase.Game;
            if (!inRoom && GUILayout.Button("Back to menu", GUILayout.Height(30 * s))) SceneFlow.GoMainMenu();
            GUILayout.EndArea();
            GUI.color = oldColor;
        }

        void DrawMenu(float s)
        {
            GUILayout.Label("Name");
            session.PlayerName = GUILayout.TextField(session.PlayerName ?? "", 20);
            GUILayout.Space(10 * s);

            if (GUILayout.Button("Create room", GUILayout.Height(30 * s))) session.CreateRoom();
            GUILayout.Space(10 * s);

            GUILayout.Label("Room code");
            GUILayout.BeginHorizontal();
            joinCode = GUILayout.TextField(joinCode, 8).ToUpperInvariant();
            if (GUILayout.Button("Join", GUILayout.Width(60 * s))) session.JoinRoom(joinCode);
            GUILayout.EndHorizontal();
        }

        void DrawRoom(float s)
        {
            bool game = session.Current == LobbySession.Phase.Game;

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Room code: <b>{session.Code}</b>", Hud.Rich);
            if (GUILayout.Button("Copy", GUILayout.Width(60 * s))) GUIUtility.systemCopyBuffer = session.Code;
            GUILayout.EndHorizontal();

            GUILayout.Label(game ? "In game (no kicks during a game)" : $"Waiting room ({session.Players.Count}/{session.MaxPlayers})");
            GUILayout.Label(session.Realtime ? "<color=#60d060>● live sync</color>" : "<color=#d0a040>● polling (slower)</color>", Hud.Rich);
            GUILayout.Space(5 * s);

            string turn = session.TurnPlayerId;
            foreach (var player in session.Players)
            {
                GUILayout.BeginHorizontal();
                string label = session.NameOf(player);
                if (player.Id == session.HostId) label += " (host)";
                if (player.Id == session.PlayerId) label += " (you)";
                if (player.Id == turn) label = "<b>> " + label + "</b>";
                GUILayout.Label(label, Hud.Rich);
                if (session.CanKick && player.Id != session.PlayerId && GUILayout.Button("Kick", GUILayout.Width(60 * s)))
                    session.Kick(player.Id);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10 * s);
            DrawTurnTime(s, game);
            GUILayout.Space(10 * s);
            if (game)
            {
                if (session.IsMyTurn) GUILayout.Label("<b>Your turn</b>", Hud.Rich);
                else if (turn == session.PlayerId) GUILayout.Label("Sending move...");
                else GUILayout.Label($"Waiting for {session.NameOf(turn)}...");
            }
            else if (session.IsHost)
            {
                bool enough = session.Players.Count >= LobbySession.MinPlayers;
                GUI.enabled = enough;
                if (GUILayout.Button("Start game", GUILayout.Height(30 * s))) session.StartGame();
                GUI.enabled = true;
                if (!enough) GUILayout.Label($"Need at least {LobbySession.MinPlayers} players");
            }
            else
            {
                GUILayout.Label("Waiting for the host to start...");
            }

            GUILayout.Space(10 * s);
            if (GUILayout.Button(session.IsHost ? "Close room" : "Leave room", GUILayout.Height(30 * s))) session.Leave();
        }

        // Seconds per turn: the host picks it in the waiting room, the others only see it
        void DrawTurnTime(float s, bool game)
        {
            int current = session.TurnSeconds;
            GUILayout.Label($"Turn time: <b>{TimeText(current)}</b>", Hud.Rich);
            if (game) return;

            bool canPick = session.IsHost;
            GUILayout.BeginHorizontal();
            foreach (int seconds in LobbySession.TurnTimeChoices)
            {
                GUI.enabled = canPick || seconds == current;
                bool picked = GUILayout.Toggle(seconds == current, TimeText(seconds), GUI.skin.button, GUILayout.Height(26 * s));
                if (canPick && picked && seconds != current) session.SetTurnSeconds(seconds);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }

        // 10s, 30s, 1min, 1min30, 5min
        static string TimeText(int seconds)
        {
            if (seconds < 60) return seconds + "s";
            int minutes = seconds / 60, rest = seconds % 60;
            return rest == 0 ? minutes + "min" : $"{minutes}min{rest:00}";
        }
    }
}
