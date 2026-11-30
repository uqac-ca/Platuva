using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Unity.Services.Vivox;
using UnityEngine;

namespace Platuva.Multiplayer
{
    // Room chat on Vivox text channels: one channel per lobby, joined while we are in a room (waiting room and game)
    // Lobby data can't carry it: about one player write per second and small values, Vivox delivers messages at once
    // Lives next to LobbySession in Bootstrap, so the history survives the Lobby -> Game scene change
    // Messages are cleaned on both ends: what we send, and what we receive (another client may not play by the rules)
    public class ChatService : MonoBehaviour
    {
        // Characters per message, enforced on the field, on send and on receipt
        public const int MaxLength = 200;
        public const int HistorySize = 100;

        public struct Message
        {
            public string SenderId;
            // Name and seat when the message arrived: the sender may leave the room afterwards
            public string Name;
            // Index of the player in the room (the game's turn order once it started), picks the color. -1: none
            public int Seat;
            public string Text;
            // From the chat itself (send failed...), not from a player
            public bool System;
        }

        public static ChatService Instance { get; private set; }

        public event Action<Message> Added;
        public event Action Cleared;

        public IReadOnlyList<Message> History => history;
        // In the channel of the current room: messages can be sent
        public bool Ready => joined != null && joined == wanted;

        readonly List<Message> history = new List<Message>();
        LobbySession session;
        bool initialized, hooked, busy;
        string joined;          // channel we are in
        string wanted;          // channel of the current room, null outside a room
        string historyChannel;  // channel the history belongs to: rejoining it after a drop keeps the conversation
        float retryAt;
        int failures;

        void Awake()
        {
            Instance = this;
            session = GetComponent<LobbySession>();
            if (session) session.PlayerLeft += OnPlayerLeft;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            if (session) session.PlayerLeft -= OnPlayerLeft;
            if (hooked && VivoxService.Instance != null) VivoxService.Instance.ChannelMessageReceived -= OnMessage;
        }

        void Update()
        {
            if (!session) session = LobbySession.Instance;
            wanted = session && session.LobbyId != null ? ChannelName(session.LobbyId) : null;
            if (busy || wanted == joined || Time.unscaledTime < retryAt) return;
            Sync();
        }

        // One step at a time towards the wanted channel: leave the old one, log in if needed, join the new one
        async void Sync()
        {
            busy = true;
            string target = wanted;
            try
            {
                if (joined != null)
                {
                    string old = joined;
                    joined = null;
                    await VivoxService.Instance.LeaveChannelAsync(old);
                }
                if (target != null)
                {
                    await EnsureLoggedIn();
                    if (historyChannel != target)
                    {
                        historyChannel = target;
                        history.Clear();
                        Cleared?.Invoke();
                    }
                    await VivoxService.Instance.JoinGroupChannelAsync(target, ChatCapability.TextOnly);
                    joined = target;
                }
                failures = 0;
            }
            catch (Exception e)
            {
                failures++;
                retryAt = Time.unscaledTime + Mathf.Min(30f, 2f * failures);
                Debug.LogWarning($"Chat unavailable, retrying in {retryAt - Time.unscaledTime:0}s: {e.Message}");
            }
            finally
            {
                busy = false;
            }
        }

        async Task EnsureLoggedIn()
        {
            // UnityServices is already initialized and signed in: LobbySession did it before any room
            if (!initialized)
            {
                await VivoxService.Instance.InitializeAsync();
                initialized = true;
            }
            if (!hooked)
            {
                VivoxService.Instance.ChannelMessageReceived += OnMessage;
                hooked = true;
            }
            // The Vivox account is the Authentication player id: messages come back with the lobby player id
            if (!VivoxService.Instance.IsLoggedIn) await VivoxService.Instance.LoginAsync(new LoginOptions());
        }

        // Sends a message to the room. False when there is nothing to send (blank) or no channel yet
        public bool Send(string raw)
        {
            string text = Clean(raw);
            if (text.Length == 0 || !Ready) return false;
            _ = SendAsync(joined, text);
            return true;
        }

        async Task SendAsync(string channel, string text)
        {
            try
            {
                // Our own message comes back through ChannelMessageReceived, like everyone else's
                await VivoxService.Instance.SendChannelTextMessageAsync(channel, text);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Chat message not sent: " + e.Message);
                if (channel == joined) Add(new Message { Text = "Message non envoyé", Seat = -1, System = true });
            }
        }

        void OnMessage(VivoxMessage message)
        {
            if (message == null || message.ChannelName != joined) return;
            string text = Clean(message.MessageText);
            if (text.Length == 0) return;

            string id = message.SenderPlayerId;
            string name = session ? session.NameOf(id) : "?";
            if (name == "?" && !string.IsNullOrEmpty(message.SenderDisplayName)) name = message.SenderDisplayName;
            Add(new Message { SenderId = id, Name = Clean(name, 24), Seat = SeatOf(id), Text = text });
        }

        // A line in the conversation when someone goes, the room and the game see it
        void OnPlayerLeft(string playerId, string name)
        {
            if (joined == null) return;
            string where = session.Current == LobbySession.Phase.Game ? "la partie" : "la salle";
            Add(new Message { Text = $"{Clean(name, 24)} a quitté {where}", Seat = -1, System = true });
        }

        void Add(Message message)
        {
            history.Add(message);
            if (history.Count > HistorySize) history.RemoveAt(0);
            Added?.Invoke(message);
        }

        // Seat of a player: its place in the turn order during a game, in the room's player list otherwise.
        // It is the index the game gives its color (Settlements), so the name has the color of its buildings
        int SeatOf(string playerId)
        {
            if (!session || playerId == null) return -1;
            if (session.Current == LobbySession.Phase.Game)
            {
                int seat = Array.IndexOf(session.TurnOrder, playerId);
                if (seat >= 0) return seat;
            }
            var players = session.Players;
            for (int i = 0; i < players.Count; i++)
                if (players[i].Id == playerId) return i;
            return -1;
        }

        // One line of plain text: control characters (line breaks...) become spaces, runs of spaces shrink to one,
        // trimmed and cut to the limit without splitting a surrogate pair. Empty when nothing visible is left
        public static string Clean(string raw, int limit = MaxLength)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var builder = new StringBuilder(Math.Min(raw.Length, limit + 1));
            bool space = true;   // drops leading spaces
            foreach (char c in raw)
            {
                bool blank = char.IsWhiteSpace(c) || char.IsControl(c) || c == '​' || c == '﻿';
                if (blank)
                {
                    if (!space) builder.Append(' ');
                    space = true;
                    continue;
                }
                builder.Append(c);
                space = false;
                if (builder.Length >= limit + 1) break;
            }
            string text = builder.ToString().TrimEnd();
            if (text.Length > limit)
            {
                int cut = limit;
                if (char.IsHighSurrogate(text[cut - 1])) cut--;
                text = text.Substring(0, cut).TrimEnd();
            }
            return text;
        }

        // Vivox channel names: letters, digits and a few signs, at most 200 characters
        static string ChannelName(string lobbyId)
        {
            var builder = new StringBuilder("platuva_");
            foreach (char c in lobbyId)
                builder.Append(c < 128 && (char.IsLetterOrDigit(c) || c == '_' || c == '-') ? c : '_');
            return builder.ToString();
        }
    }
}
