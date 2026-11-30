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
    // Changes are pushed through Lobby events (websocket), polling stays as a slower fallback
    // Every player also publishes a "live" value: what it is doing during its turn, shown to the others
    public class LobbySession : MonoBehaviour
    {
        public enum Phase { Offline, Connecting, Menu, Busy, Room, Game }

        // Lives in the Bootstrap scene, scenes find it here
        public static LobbySession Instance { get; private set; }

        // Raised when we leave without asking: kicked, closed, host left or timeout
        public event Action<string> Removed;
        // Another player is gone from the room (left, closed the game, lost the connection, kicked): id and name
        public event Action<string, string> PlayerLeft;

        const string KeyState = "state";
        const string KeyOrder = "order";
        const string KeyTurn = "turn";
        const string KeySeq = "seq";
        const string KeyMoves = "moves";
        const string KeyAlive = "alive";
        const string KeyName = "name";
        const string KeyMove = "move";
        const string KeyLive = "live";
        const string KeyGame = "game";
        // Turn timer: seconds per turn, and when the current turn ends (UTC unix milliseconds, written by the host)
        const string KeyTimer = "timer";
        const string KeyTurnEnd = "turnEnd";
        // Move of the log for a player who left the game, after its seat: "2@left" (see Game.TurnMove)
        const string LeftMove = "@left";

        const string StateRoom = "room";
        const string StateGame = "game";
        const string HostAliveKey = "__host";
        // Lobby values can't be empty
        const string NoValue = "-";

        public const int MinPlayers = 2;
        public const int DefaultTurnSeconds = 60;
        // Turn times the host can pick in the lobby
        public static readonly int[] TurnTimeChoices = { 10, 30, 60, 90, 300 };

        [SerializeField] int maxPlayers = 4;
        [Tooltip("Polling while the event connection is down")]
        [SerializeField] float pollInterval = 1.2f;
        [Tooltip("Polling while events arrive, only a safety net")]
        [SerializeField] float eventPollInterval = 6f;
        [Tooltip("Lobby allows about one player update per second")]
        [SerializeField] float playerWriteInterval = 1.1f;
        [SerializeField] float aliveInterval = 8f;
        [SerializeField] float timeout = 30f;
        [SerializeField] float heartbeatInterval = 15f;
        [Tooltip("Seconds after the end of a turn before the host plays it automatically (player gone or frozen)")]
        [SerializeField] float turnTimeoutGrace = 4f;

        readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);
        readonly Dictionary<string, (string value, float since)> lastSeen = new Dictionary<string, (string, float)>();
        readonly List<string> moves = new List<string>();

        Lobby lobby;
        ILobbyEvents events;
        bool eventsLive;
        string originalHostId;
        string lastGameId;
        float nextPoll, nextAlive, nextPlayerAlive, nextHeartbeat, nextPlayerWrite, nextHostTick;
        int aliveCounter;
        // Last answer from the Lobby service (request or event): without one for a while the connection is lost
        float lastContact;
        // Players of the room at the last update, and the names of everyone met in it (left players keep theirs)
        readonly HashSet<string> present = new HashSet<string>();
        readonly Dictionary<string, string> names = new Dictionary<string, string>();
        int pendingSeq = -1;
        // Our move waiting to be sent (client) or appended (host), "seq:payload"
        string pendingMove;
        string pendingLive = "";
        bool liveDirty, hostDirty, busy, quitting;

        public Phase Current { get; private set; } = Phase.Offline;
        public string Status { get; private set; } = "";
        public string PlayerName { get; set; }
        public string PlayerId => AuthenticationService.Instance.PlayerId;
        public bool IsHost => lobby != null && lobby.HostId == PlayerId;
        public string Code => lobby?.LobbyCode;
        public string LobbyId => lobby?.Id;
        // Changes for every game of the room
        public string GameId => GetData(KeyGame);
        public bool CanKick => IsHost && Current == Phase.Room;
        public void ClearStatus() => Status = "";
        public string HostId => lobby?.HostId;
        public int MaxPlayers => maxPlayers;
        // True while changes are pushed, false when only polling works
        public bool Realtime => eventsLive;
        // No answer from the service for a while (or no network at all): shown while the requests keep trying.
        // Past `timeout` without one, we give up and go back to the menu (the host has dropped us by then)
        public bool Reconnecting => lobby != null &&
            (Application.internetReachability == NetworkReachability.NotReachable || Time.unscaledTime - lastContact > eventPollInterval + 4f);
        public IReadOnlyList<Player> Players => lobby?.Players ?? (IReadOnlyList<Player>)Array.Empty<Player>();
        public string TurnPlayerId => Current == Phase.Game ? GetData(KeyTurn) : null;
        public int Seq => int.TryParse(GetData(KeySeq), out int seq) ? seq : 0;
        // Includes the game id so moves of a previous game are ignored
        string MovePrefix => GameId + "-" + Seq + ":";
        public bool IsMyTurn => Current == Phase.Game && TurnPlayerId == PlayerId && pendingSeq != Seq;
        public IReadOnlyList<string> Moves => moves;
        // Player ids in turn order, fixed when the game starts
        public string[] TurnOrder => (GetData(KeyOrder) ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);

        // Seconds per turn chosen by the host, the default when the room has none
        public int TurnSeconds => int.TryParse(GetData(KeyTimer), out int seconds) && seconds > 0 ? seconds : DefaultTurnSeconds;

        // When the current turn ends, null outside a game or before the host wrote it
        public DateTime? TurnEndsUtc =>
            Current == Phase.Game && long.TryParse(GetData(KeyTurnEnd), out long ms)
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime
                : (DateTime?)null;

        // The turn ended a while ago and its move never came: the host plays it instead
        bool TurnOverdue => TurnEndsUtc is DateTime end && DateTime.UtcNow > end.AddSeconds(turnTimeoutGrace);

        string NextTurnEnd() => DateTimeOffset.UtcNow.AddSeconds(TurnSeconds).ToUnixTimeMilliseconds().ToString();

        void Awake()
        {
            Instance = this;
            // The room chat follows this session from the same (persistent) object
            if (!GetComponent<ChatService>()) gameObject.AddComponent<ChatService>();
        }

        async void Start()
        {
            PlayerName = "Player" + UnityEngine.Random.Range(100, 1000);
            Application.wantsToQuit += WantsToQuit;
            await SignIn();
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Application.wantsToQuit -= WantsToQuit;
            DropEvents();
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
                Status = "Connexion impossible : " + e.Message;
            }
        }

        // One background request at a time, the most urgent first: our own data, then host work, then polling
        void Update()
        {
            if (lobby != null && Time.unscaledTime - lastContact > timeout)
            {
                ReturnToMenu("Connexion au serveur perdue");
                return;
            }
            if (lobby == null || busy) return;
            float now = Time.unscaledTime;

            bool clientMove = !IsHost && pendingMove != null;
            bool alive = !IsHost && now >= nextPlayerAlive;
            if (now >= nextPlayerWrite && (clientMove || liveDirty || alive))
            {
                Background(WritePlayerAsync);
                return;
            }

            bool overdue = IsHost && Current == Phase.Game && TurnOverdue;
            if (IsHost && (hostDirty || pendingMove != null || overdue) && now >= nextHostTick)
            {
                hostDirty = false;
                nextHostTick = now + 0.25f;
                Background(HostTick);
                return;
            }

            if (now >= nextPoll)
            {
                nextPoll = now + (eventsLive ? eventPollInterval : pollInterval);
                Background(PollAsync);
            }
        }

        async void Background(Func<Task> action)
        {
            busy = true;
            try { await Run(action); }
            finally { busy = false; }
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
                        [KeyTimer] = Member(DefaultTurnSeconds.ToString()),
                    },
                };
                SetLobby(await LobbyService.Instance.CreateLobbyAsync("Platuva " + PlayerName, maxPlayers, options), true);
                await SubscribeEvents(lobby.Id);
            }, allowWithoutLobby: true);
            if (!ok && Current == Phase.Busy) Current = Phase.Menu;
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
                await SubscribeEvents(lobby.Id);
            }, allowWithoutLobby: true);
            if (!ok && Current == Phase.Busy) Current = Phase.Menu;
        }

        public async void StartGame()
        {
            if (!IsHost || Current != Phase.Room || lobby.Players.Count < MinPlayers) return;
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
                        [KeyGame] = Member(Guid.NewGuid().ToString("N").Substring(0, 8)),
                        [KeyOrder] = Member(string.Join(",", ids)),
                        [KeyTurn] = Member(PlayerId),
                        [KeySeq] = Member("0"),
                        [KeyMoves] = Member(NoValue),
                        // A few extra seconds on the first turn while everyone loads the Game scene
                        [KeyTurnEnd] = Member(DateTimeOffset.UtcNow.AddSeconds(TurnSeconds + StartDelaySeconds).ToUnixTimeMilliseconds().ToString()),
                    },
                };
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, options));
            });
        }

        const int StartDelaySeconds = 5;

        // Host only, in the waiting room: seconds per turn for the next game
        public async void SetTurnSeconds(int seconds)
        {
            if (!IsHost || Current != Phase.Room || seconds <= 0 || seconds == TurnSeconds) return;
            await Run(async () =>
            {
                var options = new UpdateLobbyOptions
                {
                    Data = new Dictionary<string, DataObject> { [KeyTimer] = Member(seconds.ToString()) },
                };
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, options));
            });
        }

        // Host only, back to the waiting room
        public async void EndGame()
        {
            if (!IsHost || Current != Phase.Game) return;
            await Run(async () =>
            {
                var options = new UpdateLobbyOptions
                {
                    IsLocked = false,
                    Data = new Dictionary<string, DataObject>
                    {
                        [KeyState] = Member(StateRoom),
                        [KeyMoves] = Member(NoValue),
                    },
                };
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, options));
            });
        }

        // Queued, sent as soon as the rate limit allows and retried until it goes through
        public void SubmitMove(string payload)
        {
            if (!IsMyTurn) return;
            pendingSeq = Seq;
            pendingMove = MovePrefix + payload;
        }

        // What this player is doing right now, sent at most once per playerWriteInterval
        public void SetLive(string value)
        {
            value ??= "";
            if (value == pendingLive) return;
            pendingLive = value;
            liveDirty = true;
        }

        public string LiveOf(string playerId)
        {
            var player = lobby?.Players.Find(p => p.Id == playerId);
            string value = player != null ? GetPlayerData(player, KeyLive) : null;
            return value == NoValue ? null : value;
        }

        public async void Kick(string playerId)
        {
            // Not during a game
            if (!CanKick || playerId == PlayerId) return;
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
            ReturnToMenu(host ? "Tu as fermé la salle" : "Tu as quitté la salle", notify: false);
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


        async Task SubscribeEvents(string lobbyId)
        {
            var callbacks = new LobbyEventCallbacks();
            callbacks.LobbyChanged += changes => OnLobbyChanged(lobbyId, changes);
            callbacks.KickedFromLobby += () =>
            {
                if (lobby?.Id == lobbyId) ReturnToMenu("Tu as été retiré de la salle");
            };
            callbacks.LobbyEventConnectionStateChanged += state =>
            {
                eventsLive = state == LobbyEventConnectionState.Subscribed;
                // Missed events: fetch the whole lobby again right away
                if (state == LobbyEventConnectionState.Unsynced || state == LobbyEventConnectionState.Error) nextPoll = 0f;
            };

            try
            {
                var subscription = await LobbyService.Instance.SubscribeToLobbyEventsAsync(lobbyId, callbacks);
                if (lobby?.Id == lobbyId) events = subscription;
                else _ = Unsubscribe(subscription);
            }
            catch (Exception e)
            {
                Debug.LogWarning("Lobby events unavailable, polling only: " + e.Message);
            }
        }

        void OnLobbyChanged(string lobbyId, ILobbyChanges changes)
        {
            if (lobby == null || lobby.Id != lobbyId) return;
            // Only the host can delete the room: it left (closed the game, or the room)
            if (changes.LobbyDeleted)
            {
                ReturnToMenu(HostGone);
                return;
            }

            changes.ApplyToLobby(lobby);
            SetLobby(lobby);
            // A client may have sent its move, pick it up now instead of at the next poll
            if (IsHost) hostDirty = true;
        }

        void DropEvents()
        {
            var subscription = events;
            events = null;
            eventsLive = false;
            if (subscription != null) _ = Unsubscribe(subscription);
        }

        static async Task Unsubscribe(ILobbyEvents subscription)
        {
            try { await subscription.UnsubscribeAsync(); }
            catch (Exception e) { Debug.LogWarning("Lobby events unsubscribe failed: " + e.Message); }
        }


        async Task PollAsync()
        {
            SetLobby(await LobbyService.Instance.GetLobbyAsync(lobby.Id));
            if (lobby != null && IsHost) await HostTick();
        }

        // Our player data: the move (client), the live value and the alive counter in one request
        async Task WritePlayerAsync()
        {
            float now = Time.unscaledTime;
            nextPlayerWrite = now + playerWriteInterval;

            string move = IsHost ? null : pendingMove;
            string live = pendingLive;
            var data = new Dictionary<string, PlayerDataObject>
            {
                [KeyAlive] = PlayerMember((++aliveCounter).ToString()),
                [KeyLive] = PlayerMember(string.IsNullOrEmpty(live) ? NoValue : live),
            };
            if (move != null) data[KeyMove] = PlayerMember(move);

            SetLobby(await LobbyService.Instance.UpdatePlayerAsync(lobby.Id, PlayerId, new UpdatePlayerOptions { Data = data }));

            // Only once it went through, a failed request is sent again
            nextPlayerAlive = now + aliveInterval;
            if (pendingLive == live) liveDirty = false;
            if (pendingMove == move) pendingMove = null;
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

            string appended = null;
            if (Current == Phase.Game)
            {
                string turn = GetData(KeyTurn);
                var turnPlayer = lobby.Players.Find(p => p.Id == turn);
                string prefix = MovePrefix;
                // Players of the game gone from the room whose departure is not in the log yet
                var gone = Departures();
                if (turnPlayer == null)
                {
                    // The player to play left: its turn ends now (no waiting for the timer), every client drops
                    // the tile it had shown, marks it out, and the next player present plays
                    int seat = Array.IndexOf(TurnOrder, turn);
                    if (seat >= 0 && gone.Remove(seat)) AppendMove(data, seat + LeftMove);
                    else
                    {
                        data[KeyTurn] = Member(NextTurn(turn));
                        data[KeyTurnEnd] = Member(NextTurnEnd());
                    }
                }
                else if (turn == PlayerId)
                {
                    if (pendingMove != null && pendingMove.StartsWith(prefix))
                    {
                        appended = pendingMove;
                        AppendMove(data, pendingMove.Substring(prefix.Length));
                    }
                }
                else
                {
                    string move = GetPlayerData(turnPlayer, KeyMove);
                    if (move != null && move.StartsWith(prefix))
                        AppendMove(data, move.Substring(prefix.Length));
                }

                // Time is up and no move came (player gone or frozen): an automatic turn for that player,
                // "index@auto" is resolved the same way by every client (see TurnMove and AutoTurn)
                if (turnPlayer != null && !data.ContainsKey(KeyMoves) && TurnOverdue)
                {
                    int index = Array.IndexOf(TurnOrder, turn);
                    if (index >= 0) AppendMove(data, index + "@auto");
                }

                // Others who left go in the log after the move of the turn, so the player at work is not cut off.
                // When nobody is left to play against, at once: the last one in the running wins by forfeit
                if (gone.Count > 0 && (data.ContainsKey(KeyMoves) || lobby.Players.Count <= 1))
                    foreach (int seat in gone) AppendLog(data, seat + LeftMove);
            }
            // Ours but for a turn that is gone, drop it
            if (pendingMove != null && appended == null && IsHost && !pendingMove.StartsWith(MovePrefix)) pendingMove = null;

            if (data.Count > 0)
            {
                var options = new UpdateLobbyOptions { Data = data };
                SetLobby(await LobbyService.Instance.UpdateLobbyAsync(lobby.Id, options));
                if (appended != null && pendingMove == appended) pendingMove = null;
            }

            if (lobby != null && Time.unscaledTime >= nextHeartbeat)
            {
                nextHeartbeat = Time.unscaledTime + heartbeatInterval;
                await LobbyService.Instance.SendHeartbeatPingAsync(lobby.Id);
            }
        }

        // Seats of the game whose player is gone from the room, their departure not in the log yet
        List<int> Departures()
        {
            var gone = new List<int>();
            var order = TurnOrder;
            for (int i = 0; i < order.Length; i++)
                if (!lobby.Players.Exists(p => p.Id == order[i]) && !moves.Contains(i + LeftMove)) gone.Add(i);
            return gone;
        }

        // Adds a move to the log being written (after the ones already added in this update), the turn stays
        void AppendLog(Dictionary<string, DataObject> data, string payload)
        {
            var log = data.TryGetValue(KeyMoves, out var pending) && pending.Value != NoValue
                ? new List<string>(pending.Value.Split(';'))
                : new List<string>(moves);
            log.Add(payload);
            data[KeyMoves] = Member(string.Join(";", log));
        }

        // Adds the move of the turn and passes the turn on
        void AppendMove(Dictionary<string, DataObject> data, string payload)
        {
            AppendLog(data, payload);
            data[KeySeq] = Member((Seq + 1).ToString());
            data[KeyTurn] = Member(NextTurn(GetData(KeyTurn)));
            // The timer starts again for the next player
            data[KeyTurnEnd] = Member(NextTurnEnd());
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
            // An answer, even an old one: the connection works
            lastContact = Time.unscaledTime;
            // A slow request can answer after a newer event, never go back in time
            if (!joined && updated != lobby && updated.Version < lobby.Version) return;

            lobby = updated;
            if (joined)
            {
                originalHostId = lobby.HostId;
                lastSeen.Clear();
                pendingSeq = -1;
                pendingMove = null;
                pendingLive = "";
                liveDirty = hostDirty = false;
                present.Clear();
                names.Clear();
                nextPoll = nextAlive = nextPlayerAlive = nextHeartbeat = Time.unscaledTime + pollInterval;
                nextPlayerWrite = nextHostTick = 0f;
            }

            if (!lobby.Players.Exists(p => p.Id == PlayerId))
            {
                ReturnToMenu("Tu as été retiré de la salle");
                return;
            }

            // Lobby migrates the host on its own, treat it as the host leaving
            if (lobby.HostId != originalHostId)
            {
                if (IsHost) _ = LeaveRequest(lobby.Id, true);
                ReturnToMenu(HostGone);
                return;
            }

            if (!IsHost && IsStale(HostAliveKey, GetData(KeyAlive)))
            {
                ReturnToMenu(Current == Phase.Game
                    ? "L'hôte ne répond plus, la partie est interrompue"
                    : "L'hôte ne répond plus, la salle est fermée");
                return;
            }

            Current = GetData(KeyState) == StateGame ? Phase.Game : Phase.Room;

            if (GameId != lastGameId)
            {
                lastGameId = GameId;
                pendingSeq = -1;
                pendingMove = null;
                pendingLive = "";
                liveDirty = false;
            }

            moves.Clear();
            string log = GetData(KeyMoves);
            if (!string.IsNullOrEmpty(log) && log != NoValue) moves.AddRange(log.Split(';'));

            NoticeDepartures();
        }

        // Who is gone since the last update: told right away (HUD, chat), the game log records it through the host
        void NoticeDepartures()
        {
            var gone = new List<string>();
            foreach (var id in present)
                if (!lobby.Players.Exists(p => p.Id == id)) gone.Add(id);
            present.Clear();
            foreach (var player in lobby.Players)
            {
                present.Add(player.Id);
                names[player.Id] = NameOf(player);
            }
            foreach (var id in gone)
                if (id != PlayerId) PlayerLeft?.Invoke(id, NameOf(id));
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

        void ReturnToMenu(string reason, bool notify = true)
        {
            DropEvents();
            lobby = null;
            lastGameId = null;
            moves.Clear();
            lastSeen.Clear();
            pendingSeq = -1;
            pendingMove = null;
            pendingLive = "";
            liveDirty = hostDirty = false;
            present.Clear();
            Current = Phase.Menu;
            Status = reason;
            if (notify) Removed?.Invoke(reason);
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
                    Debug.LogWarning("Lobby rate limited, retrying shortly");
                    nextPlayerWrite = Mathf.Max(nextPlayerWrite, Time.unscaledTime + 2f);
                    nextHostTick = Mathf.Max(nextHostTick, Time.unscaledTime + 2f);
                    return;
                case LobbyExceptionReason.LobbyNotFound when lobby != null:
                    ReturnToMenu(HostGone);
                    return;
                case LobbyExceptionReason.Forbidden when lobby != null:
                case LobbyExceptionReason.PlayerNotFound when lobby != null:
                    ReturnToMenu("Tu as été retiré de la salle");
                    return;
                case LobbyExceptionReason.LobbyNotFound:
                case LobbyExceptionReason.InvalidJoinCode:
                    Status = "Aucune salle avec ce code";
                    return;
                case LobbyExceptionReason.LobbyFull:
                    Status = "La salle est pleine";
                    return;
                case LobbyExceptionReason.LobbyLocked:
                    Status = "La partie a déjà commencé";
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


        // Why we are back at the menu when the host is gone: told to everyone else in a message box
        string HostGone => Current == Phase.Game
            ? "L'hôte a quitté la partie, elle est interrompue"
            : "L'hôte a fermé la salle";

        public string NameOf(Player player) => GetPlayerData(player, KeyName) ?? player.Id.Substring(0, 6);

        // Also the players who left: the frieze and the chat still name them
        public string NameOf(string playerId)
        {
            var player = lobby?.Players.Find(p => p.Id == playerId);
            if (player != null) return NameOf(player);
            return playerId != null && names.TryGetValue(playerId, out var name) ? name : "?";
        }

        // True while that player is still in the room
        public bool IsPresent(string playerId) => lobby != null && lobby.Players.Exists(p => p.Id == playerId);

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
