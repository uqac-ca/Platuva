using System;
using System.Collections.Generic;
using Platuva.Multiplayer;

namespace Platuva.Game
{
    // What the game loop needs from whoever orders the turns: the shared move log, whose turn it is, and a way to play
    public interface ITurnSession
    {
        bool InGame { get; }
        // Changes when this machine moves to another game, the board of the previous one is dropped
        string GameId { get; }
        IReadOnlyList<string> Moves { get; }
        // Players at the start of the game, indices stay the same even if someone leaves
        int PlayerCount { get; }
        // Index of the player who has to play, -1 when unknown
        int CurrentPlayer { get; }
        // True when this machine has to play the current turn
        bool IsMyTurn { get; }
        // Same text on every client, used to shuffle the deck
        string Seed { get; }
        string PlayerName(int player);
        void SubmitMove(string payload);
        // Live view of our own turn for the other machines (LiveTurn text, empty for nothing)
        void SetLive(string live);
        // Live view of that player's turn, null when there is none
        string LiveOf(int player);
        // Seconds per turn, 0 for no timer
        int TurnSeconds { get; }
        // When the current turn ends (UTC), null when there is no timer running
        DateTime? TurnEndsUtc { get; }
    }

    // Everyone plays on this machine, one after the other
    public class LocalSession : ITurnSession
    {
        readonly List<string> moves = new List<string>();

        public LocalSession(int players, string seed = null, int turnSeconds = 0)
        {
            PlayerCount = players;
            Seed = seed ?? Environment.TickCount.ToString();
            TurnSeconds = Math.Max(0, turnSeconds);
            RestartTimer();
        }

        public int TurnSeconds { get; }
        public DateTime? TurnEndsUtc { get; private set; }

        void RestartTimer() => TurnEndsUtc = TurnSeconds > 0 ? DateTime.UtcNow.AddSeconds(TurnSeconds) : (DateTime?)null;

        public bool InGame => true;
        public string GameId => Seed;
        public IReadOnlyList<string> Moves => moves;
        public int PlayerCount { get; }
        public int CurrentPlayer => moves.Count % PlayerCount;
        public bool IsMyTurn => true;
        public string Seed { get; }
        public string PlayerName(int player) => $"Joueur {player + 1}";
        public void SubmitMove(string payload)
        {
            moves.Add(payload);
            // Next player, full time again
            RestartTimer();
        }

        // Everyone shares this screen, nothing to show elsewhere
        public void SetLive(string live) { }
        public string LiveOf(int player) => null;
    }

    // Online game through Unity Lobby, the host passes the turn after each move
    public class LobbyTurnSession : ITurnSession
    {
        readonly LobbySession lobby;

        public LobbyTurnSession(LobbySession lobby) => this.lobby = lobby;

        public bool InGame => lobby && lobby.Current == LobbySession.Phase.Game;
        public string GameId => lobby ? lobby.GameId : null;
        public IReadOnlyList<string> Moves => lobby.Moves;
        public int PlayerCount => lobby.TurnOrder.Length;
        public int CurrentPlayer => Array.IndexOf(lobby.TurnOrder, lobby.TurnPlayerId);
        public bool IsMyTurn => lobby.IsMyTurn;
        // Seat of this machine in the turn order, -1 when it does not play
        public int MyPlayer => lobby ? Array.IndexOf(lobby.TurnOrder, lobby.PlayerId) : -1;
        public string Seed => lobby.GameId;

        public string PlayerName(int player)
        {
            var order = lobby.TurnOrder;
            return player >= 0 && player < order.Length ? lobby.NameOf(order[player]) : "?";
        }

        // False once that player is gone from the room: known at once, the game log records it a bit later
        public bool IsPresent(int player)
        {
            var order = lobby ? lobby.TurnOrder : Array.Empty<string>();
            return player >= 0 && player < order.Length && lobby.IsPresent(order[player]);
        }

        public void SubmitMove(string payload) => lobby.SubmitMove(payload);
        public void SetLive(string live) => lobby.SetLive(live);
        public int TurnSeconds => lobby ? lobby.TurnSeconds : 0;
        public DateTime? TurnEndsUtc => lobby ? lobby.TurnEndsUtc : null;

        public string LiveOf(int player)
        {
            var order = lobby.TurnOrder;
            return player >= 0 && player < order.Length ? lobby.LiveOf(order[player]) : null;
        }
    }
}
