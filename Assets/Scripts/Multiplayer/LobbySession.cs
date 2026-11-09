using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Lobbies;
using Unity.Services.Lobbies.Models;
using UnityEngine;

namespace Platuva.Multiplayer
{
    // Turn based room on Unity Lobby, the host owns the game state and picks up moves from player data
    public class LobbySession : MonoBehaviour
    {
        public enum Phase { Offline, Connecting, Menu, Busy, Room, Game }

        const string KeyState = "state";
        const string KeyOrder = "order";
        const string KeyTurn = "turn";
        const string KeySeq = "seq";
        const string KeyMoves = "moves";
        const string KeyAlive = "alive";
        const string KeyName = "name";
        const string KeyMove = "move";

        const string StateRoom = "room";
        const string StateGame = "game";
        const string HostAliveKey = "__host";

        [SerializeField] int maxPlayers = 4;
        [SerializeField] float pollInterval = 1.2f;
        [SerializeField] float aliveInterval = 8f;
        [SerializeField] float timeout = 30f;
        [SerializeField] float heartbeatInterval = 15f;

        readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        readonly Dictionary<string, (string value, float since)> lastSeen = new Dictionary<string, (string, float)>();
        readonly List<string> moves = new List<string>();

        Lobby lobby;
        string originalHostId;
        float nextPoll, nextAlive, nextHeartbeat;
        int aliveCounter;
        int pendingSeq = -1;
        bool polling, quitting;

        public Phase Current { get; private set; } = Phase.Offline;
        public string Status { get; private set; } = "";
        public string PlayerName { get; set; }
        public string PlayerId => AuthenticationService.Instance.PlayerId;
        public bool IsHost => lobby != null && lobby.HostId == PlayerId;
        public string Code => lobby?.LobbyCode;
        public string HostId => lobby?.HostId;
        public int MaxPlayers => maxPlayers;
        public IReadOnlyList<Player> Players => lobby?.Players ?? (IReadOnlyList<Player>)Array.Empty<Player>();
        public string TurnPlayerId => Current == Phase.Game ? GetData(KeyTurn) : null;
        public int Seq => int.TryParse(GetData(KeySeq), out int seq) ? seq : 0;
        public bool IsMyTurn => Current == Phase.Game && TurnPlayerId == PlayerId && pendingSeq != Seq;
        public IReadOnlyList<string> Moves => moves;
        // Player ids in turn order, fixed when the game starts
        public string[] TurnOrder => (GetData(KeyOrder) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        async void Start()
        {
            PlayerName = "Player" + UnityEngine.Random.Range(100, 1000);
            Application.wantsToQuit += WantsToQuit;
            await SignIn();
        }

        void OnDestroy()
        {
            Application.wantsToQuit -= WantsToQuit;
            if (lobby != null) _ = LeaveRequest(lobby.Id, IsHost);
        }

        public async Task SignIn()
        {
            Current = Phase.Connecting;
            Status = "";
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    // Separate anonymous player per instance
                    var options = new InitializationOptions();
                    options.SetProfile("p" + Guid.NewGuid().ToString("N").Substring(0, 12));
                    await UnityServices.InitializeAsync(options);
                }
                if (!AuthenticationService.Instance.IsSignedIn)
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                Current = Phase.Menu;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Current = Phase.Offline;
                Status = "Sign in failed: " + e.Message;
            }
        }

        void Update()
        {
            if (lobby == null || polling || Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + pollInterval;
            Poll();
        }

        async void Poll()
        {
            polling = true;
            try { await Run(TickAsync); }
            finally { polling = false; }
        }


        public async void CreateRoom()
        {
            if (Current != Phase.Menu) return;
            Current = Phase.Busy;
            Status = "";
            bool ok = await Run(async () =>
            {
                var options = new CreateLobbyOptions
                {
                    IsPrivate = true,
                    Player = MakePlayer(),
                    Data = new Dictionary<string, DataObject>
                    {
                        [KeyState] = Member(StateRoom),
                        [KeyAlive] = Member("0"),
                    },
                };
                SetLobby(await LobbyService.Instance.CreateLobbyAsync("Platuva " + PlayerName, maxPlayers, options), true);
            }, allowWithoutLobby: true);
            if (!ok) Current = Phase.Menu;
        }

        public async void JoinRoom(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (Current != Phase.Menu || code == "") return;
            Current = Phase.Busy;
            Status = "";
            bool ok = await Run(async () =>
            {
                var options = new JoinLobbyByCodeOptions { Player = MakePlayer() };
                SetLobby(await LobbyService.Instance.JoinLobbyByCodeAsync(code, options), true);
            }, allowWithoutLobby: true);
            if (!ok) Current = Phase.Menu;
        }

        public async void StartGame()
        {
            if (!IsHost || Current != Phase.Room) return;
            await Run(async () =>
            {
                var ids = new List<string>();
                foreach (var p in lobby.Players) ids.Add(p.Id);
                var options = new UpdateLobbyOptions
                {
                    IsLocked = true,
                    Data = new Dictionary<string, DataObject>
                    {
                        [KeyState] = Member(StateGame),
                        [KeyOrder] = Member(string.Join(",", ids)),
                        [KeyTurn] = Member(PlayerId),
                        [KeySeq] = Member("0"),
                        [KeyMoves] = Member(""),
                    },
                };
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, options));
            });
        }

        public async void SubmitMove(string payload)
        {
            if (!IsMyTurn) return;
            int seq = Seq;
            pendingSeq = seq;
            bool ok = await Run(async () =>
            {
                if (Seq != seq || TurnPlayerId != PlayerId) return;
                if (IsHost)
                {
                    var data = new Dictionary<string, DataObject>();
                    AppendMove(data, payload);
                    SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, new UpdateLobbyOptions { Data = data }));
                }
                else
                {
                    var options = new UpdatePlayerOptions
                    {
                        Data = new Dictionary<string, PlayerDataObject> { [KeyMove] = PlayerMember(seq + ":" + payload) },
                    };
                    SetLobby(await LobbyService.Instance.UpdatePlayerAsync(lobby.Id, PlayerId, options));
                }
            });
            if (!ok && pendingSeq == seq) pendingSeq = -1;
        }

        public async void Kick(string playerId)
        {
            if (!IsHost || playerId == PlayerId) return;
            await Run(() => LobbyService.Instance.RemovePlayerAsync(lobby.Id, playerId));
        }

        public async void Leave()
        {
            if (lobby == null) return;
            await LeaveAsync();
        }

        async Task LeaveAsync()
        {
            if (lobby == null) return;
            string id = lobby.Id;
            bool host = IsHost;
            ReturnToMenu(host ? "You closed the room" : "You left the room");
            await LeaveRequest(id, host);
        }

        static async Task LeaveRequest(string lobbyId, bool host)
        {
            try
            {
                if (host) await LobbyService.Instance.DeleteLobbyAsync(lobbyId);
                else await LobbyService.Instance.RemovePlayerAsync(lobbyId, AuthenticationService.Instance.PlayerId);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Leave request failed: " + e.Message);
            }
        }


        async Task TickAsync()
        {
            SetLobby(await LobbyService.Instance.GetLobbyAsync(lobby.Id));
            if (lobby == null) return;

            if (IsHost) await HostTick();
            else if (Time.unscaledTime >= nextAlive)
            {
                nextAlive = Time.unscaledTime + aliveInterval;
                var options = new UpdatePlayerOptions
                {
                    Data = new Dictionary<string, PlayerDataObject> { [KeyAlive] = PlayerMember((++aliveCounter).ToString()) },
                };
                SetLobby(await LobbyService.Instance.UpdatePlayerAsync(lobby.Id, PlayerId, options));
            }
        }

        async Task HostTick()
        {
            foreach (var p in lobby.Players.ToArray())
            {
                if (p.Id == PlayerId || !IsStale(p.Id, GetPlayerData(p, KeyAlive))) continue;
                Debug.Log($"Removing timed out player {NameOf(p)}");
                await LobbyService.Instance.RemovePlayerAsync(lobby.Id, p.Id);
                lobby.Players.Remove(p);
            }

            var data = new Dictionary<string, DataObject>();

            if (Time.unscaledTime >= nextAlive)
            {
                nextAlive = Time.unscaledTime + aliveInterval;
                data[KeyAlive] = Member((++aliveCounter).ToString());
            }

            if (Current == Phase.Game)
            {
                string turn = GetData(KeyTurn);
                var turnPlayer = lobby.Players.Find(p => p.Id == turn);
                if (turnPlayer == null)
                {
                    data[KeyTurn] = Member(NextTurn(turn));
                }
                else if (turn != PlayerId)
                {
                    string move = GetPlayerData(turnPlayer, KeyMove);
                    string prefix = Seq + ":";
                    if (move != null && move.StartsWith(prefix))
                        AppendMove(data, move.Substring(prefix.Length));
                }
            }

            if (data.Count > 0)
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, new UpdateLobbyOptions { Data = data }));

            if (lobby != null && Time.unscaledTime >= nextHeartbeat)
            {
                nextHeartbeat = Time.unscaledTime + heartbeatInterval;
                await LobbyService.Instance.SendHeartbeatPingAsync(lobby.Id);
            }
        }

        void AppendMove(Dictionary<string, DataObject> data, string payload)
        {
            var log = new List<string>(moves) { payload };
            data[KeyMoves] = Member(string.Join(";", log));
            data[KeySeq] = Member((Seq + 1).ToString());
            data[KeyTurn] = Member(NextTurn(GetData(KeyTurn)));
        }

        string NextTurn(string current)
        {
            var order = (GetData(KeyOrder) ?? "").Split(',');
            int start = Array.IndexOf(order, current);
            for (int i = 1; i <= order.Length; i++)
            {
                string id = order[(start + i + order.Length) % order.Length];
                if (lobby.Players.Exists(p => p.Id == id)) return id;
            }
            return PlayerId;
        }

        void SetLobby(Lobby updated, bool joined = false)
        {
            if (updated == null) return;
            if (lobby == null && !joined) return;

            lobby = updated;
            if (joined)
            {
                originalHostId = lobby.HostId;
                lastSeen.Clear();
                pendingSeq = -1;
                nextPoll = nextAlive = nextHeartbeat = Time.unscaledTime + pollInterval;
            }

            if (!lobby.Players.Exists(p => p.Id == PlayerId))
            {
                ReturnToMenu("You were removed from the room");
                return;
            }

            // Lobby migrates the host on its own, treat it as the host leaving
            if (lobby.HostId != originalHostId)
            {
                if (IsHost) _ = LeaveRequest(lobby.Id, true);
                ReturnToMenu("The host left, room closed");
                return;
            }

            if (!IsHost && IsStale(HostAliveKey, GetData(KeyAlive)))
            {
                ReturnToMenu("The host timed out");
                return;
            }

            Current = GetData(KeyState) == StateGame ? Phase.Game : Phase.Room;

            moves.Clear();
            string log = GetData(KeyMoves);
            if (!string.IsNullOrEmpty(log)) moves.AddRange(log.Split(';'));
        }

        bool IsStale(string key, string value)
        {
            float now = Time.unscaledTime;
            if (!lastSeen.TryGetValue(key, out var seen) || seen.value != value)
            {
                lastSeen[key] = (value, now);
                return false;
            }
            return now - seen.since > timeout;
        }

        void ReturnToMenu(string reason)
        {
            lobby = null;
            moves.Clear();
            lastSeen.Clear();
            pendingSeq = -1;
            Current = Phase.Menu;
            Status = reason;
        }

        // One call at a time so a slow poll can't overwrite a newer state
        async Task<bool> Run(Func<Task> action, bool allowWithoutLobby = false)
        {
            await gate.WaitAsync();
            try
            {
                if (lobby == null && !allowWithoutLobby) return false;
                await action();
                return true;
            }
            catch (LobbyServiceException e)
            {
                HandleError(e);
                return false;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                Status = e.Message;
                return false;
            }
            finally
            {
                gate.Release();
            }
        }

        void HandleError(LobbyServiceException e)
        {
            switch (e.Reason)
            {
                case LobbyExceptionReason.RateLimited:
                    Debug.LogWarning("Lobby rate limited, retrying next poll");
                    return;
                case LobbyExceptionReason.LobbyNotFound when lobby != null:
                    ReturnToMenu("The room was closed");
                    return;
                case LobbyExceptionReason.Forbidden when lobby != null:
                case LobbyExceptionReason.PlayerNotFound when lobby != null:
                    ReturnToMenu("You were removed from the room");
                    return;
                case LobbyExceptionReason.LobbyNotFound:
                case LobbyExceptionReason.InvalidJoinCode:
                    Status = "No room with this code";
                    return;
                case LobbyExceptionReason.LobbyFull:
                    Status = "Room is full";
                    return;
                case LobbyExceptionReason.LobbyLocked:
                    Status = "Game already started";
                    return;
                default:
                    Debug.LogWarning($"Lobby error {e.Reason}: {e.Message}");
                    Status = e.Message;
                    return;
            }
        }

        bool WantsToQuit()
        {
            if (lobby == null) return true;
            if (!quitting)
            {
                quitting = true;
                LeaveThenQuit();
            }
            return false;
        }

        async void LeaveThenQuit()
        {
            await Task.WhenAny(LeaveAsync(), Task.Delay(3000));
            Application.Quit();
        }


        public string NameOf(Player player) => GetPlayerData(player, KeyName) ?? player.Id.Substring(0, 6);

        public string NameOf(string playerId)
        {
            var player = lobby?.Players.Find(p => p.Id == playerId);
            return player != null ? NameOf(player) : "?";
        }

        string GetData(string key) =>
            lobby?.Data != null && lobby.Data.TryGetValue(key, out var obj) ? obj.Value : null;

        static string GetPlayerData(Player player, string key) =>
            player.Data != null && player.Data.TryGetValue(key, out var obj) ? obj.Value : null;

        Player MakePlayer() => new Player(PlayerId, data: new Dictionary<string, PlayerDataObject>
        {
            [KeyName] = PlayerMember(string.IsNullOrWhiteSpace(PlayerName) ? "Player" : PlayerName.Trim()),
            [KeyAlive] = PlayerMember("0"),
        });

        static DataObject Member(string value) => new DataObject(DataObject.VisibilityOptions.Member, value);
        static PlayerDataObject PlayerMember(string value) => new PlayerDataObject(PlayerDataObject.VisibilityOptions.Member, value);
    }
}
