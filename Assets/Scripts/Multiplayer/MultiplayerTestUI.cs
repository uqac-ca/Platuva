using UnityEngine;

namespace Platuva.Multiplayer
{
    public class MultiplayerTestUI : MonoBehaviour
    {
        [SerializeField] LobbySession session;

        static readonly Rect Panel = new Rect(10, 10, 300, 420);

        string joinCode = "";

        public bool IsPointerOverPanel
        {
            get
            {
                var mouse = Input.mousePosition;
                return Panel.Contains(new Vector2(mouse.x, Screen.height - mouse.y));
            }
        }

        void OnGUI()
        {
            GUILayout.BeginArea(Panel, GUI.skin.box);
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
                    DrawMenu();
                    break;
                case LobbySession.Phase.Room:
                case LobbySession.Phase.Game:
                    DrawRoom();
                    break;
            }

            if (!string.IsNullOrEmpty(session.Status))
            {
                GUILayout.FlexibleSpace();
                GUILayout.Label(session.Status);
            }
            GUILayout.EndArea();
        }

        void DrawMenu()
        {
            GUILayout.Label("Name");
            session.PlayerName = GUILayout.TextField(session.PlayerName ?? "", 20);
            GUILayout.Space(10);

            if (GUILayout.Button("Create room", GUILayout.Height(30))) session.CreateRoom();
            GUILayout.Space(10);

            GUILayout.Label("Room code");
            GUILayout.BeginHorizontal();
            joinCode = GUILayout.TextField(joinCode, 8).ToUpperInvariant();
            if (GUILayout.Button("Join", GUILayout.Width(60))) session.JoinRoom(joinCode);
            GUILayout.EndHorizontal();
        }

        void DrawRoom()
        {
            bool game = session.Current == LobbySession.Phase.Game;

            GUILayout.BeginHorizontal();
            GUILayout.Label($"Room code: <b>{session.Code}</b>", Rich());
            if (GUILayout.Button("Copy", GUILayout.Width(50))) GUIUtility.systemCopyBuffer = session.Code;
            GUILayout.EndHorizontal();

            GUILayout.Label(game ? $"In game, {session.Moves.Count} tiles placed" : $"Waiting room ({session.Players.Count}/{session.MaxPlayers})");
            GUILayout.Space(5);

            string turn = session.TurnPlayerId;
            foreach (var player in session.Players)
            {
                GUILayout.BeginHorizontal();
                string label = session.NameOf(player);
                if (player.Id == session.HostId) label += " (host)";
                if (player.Id == session.PlayerId) label += " (you)";
                if (player.Id == turn) label = "<b>> " + label + "</b>";
                GUILayout.Label(label, Rich());
                if (session.IsHost && player.Id != session.PlayerId && GUILayout.Button("Kick", GUILayout.Width(50)))
                    session.Kick(player.Id);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(10);
            if (game)
            {
                if (session.IsMyTurn) GUILayout.Label("<b>Your turn</b>\nLMB place | RMB / R rotate", Rich());
                else if (turn == session.PlayerId) GUILayout.Label("Sending move...");
                else GUILayout.Label($"Waiting for {session.NameOf(turn)}...");
            }
            else if (session.IsHost)
            {
                if (GUILayout.Button("Start game", GUILayout.Height(30))) session.StartGame();
            }
            else
            {
                GUILayout.Label("Waiting for the host to start...");
            }

            GUILayout.Space(10);
            if (GUILayout.Button(session.IsHost ? "Close room" : "Leave room")) session.Leave();
        }

        static GUIStyle rich;

        static GUIStyle Rich() => rich ??= new GUIStyle(GUI.skin.label) { richText = true };
    }
}
