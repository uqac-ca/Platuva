using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Core;
using Platuva.Map;
using Platuva.Multiplayer;
using UnityEngine;

namespace Platuva.Game
{
    // Ties the turn together: draw a tile, place it, build, send the move, next player
    // Every client replays the same move log on its own board, so all boards stay identical
    // During its own turn a client shows the tile and the build on the board before sending, a placed tile is final
    // The other clients see that turn live: ghost of the hovered tile, then the placed tile, then ghosts of the hovered build
    // Outside a game the board is hidden and empty
    public class GameLoop : MonoBehaviour
    {
        public enum Phase { NotStarted, Waiting, Tile, Build, Sending, Over }

        [Header("Board")]
        [SerializeField] Board board;
        [SerializeField] Tile tilePrefab;
        [SerializeField] private Tile twoHexTilePrefab;
        [SerializeField] BiomeSet biomes;

        [Header("Turn parts")]
        [SerializeField] Settlements settlements;
        [SerializeField] BuildingPlacer builder;
        [SerializeField] TileTurnPlacer tilePlacer;
        [SerializeField] private float turnTransitionDelay = 0.65f;

        [Header("Session")]
        [Tooltip("Everyone plays on this machine, no network")]
        [SerializeField] bool localGame;
        [SerializeField, Range(2, 4)] int localPlayers = 2;
        [Tooltip("Local only: seconds per turn, 0 for no timer (online, the host picks it in the lobby)")]
        [SerializeField] int localTurnSeconds = 60;
        [Tooltip("Online only, found in Bootstrap when empty")]
        [SerializeField] LobbySession lobby;
        [Tooltip("Online: seconds the result stays up before returning to the lobby")]
        [SerializeField] float returnToLobbyDelay = 20f;

        ITurnSession session;
        TileDeck deck;
        TileRules rules;
        int applied, drawn, myPlayer;
        float sentAt, overAt;
        bool isReplay; 

        // Tile on the board that is not in the log yet: ours, or the one the current player placed (seen live)
        float nextReturnTry;
        bool overlayTile;
        bool overlayEmittedEffects;
        int overlayPlayer;
        Hex overlayOrigin;
        int overlayRotation;
        // Our sent move, its build is already on the board too
        string overlayMove;
        // Live text of the other player last shown
        string shownLive;
        string gameId;
        
        float nextTurnAt;
        
        // 2-Hex tiles deck 
        TwoHexesReserve reserve;
        public TwoHexesReserve Reserve => reserve;
        int selectedReserveIndex = -1;
        bool overlayIsReserve;
        int overlayIsReserveIndex = -1;

        public Phase Current { get; private set; } = Phase.NotStarted;
        public bool IsLocal => localGame;
        public ITurnSession Session => session;
        public Settlements Settlements => settlements;
        public int TilesLeft => deck?.Remaining(drawn) ?? 0;
        public int TurnPlayer => session?.CurrentPlayer ?? -1;
        public string TileRefusal => tilePlacer.Reason;
        public TileTurnPlacer TilePlacer => tilePlacer;
        public bool UsingReserveTile => Current == Phase.Tile && selectedReserveIndex >= 0;
        public int SelectedReserveIndex => selectedReserveIndex;
        public bool CanCurrentPlayerUseReserve => 
            Current == Phase.Tile && session != null && session.IsMyTurn && reserve != null 
            && reserve.CanPlayerUse(session.CurrentPlayer);
        public bool HasPlayerUsedReserve(int player) => reserve != null && !reserve.CanPlayerUse(player);

        // The tile this machine has to place right now
        public bool TryGetMyTile(out Biome volcano, out Biome terrainA, out Biome terrainB)
        {
            volcano = terrainA = terrainB = null;
            if (Current != Phase.Tile) return false;
            
            if (selectedReserveIndex >= 0)
            {
                if (reserve == null || !reserve.TryGet(selectedReserveIndex, out var resEntry)) return false;
                terrainA = biomes[resEntry.TerrainA];
                terrainB = biomes[resEntry.TerrainB];
                return true;
            }
            
            if(deck == null || !deck.TryGet(drawn, out var face)) return false;
            volcano = biomes.volcano;
            terrainA = biomes[face.TerrainA];
            terrainB = biomes[face.TerrainB];
            return true;
        }
        public int Winner { get; private set; } = -1;
        // Players who left the game ("p@left" in the log): out, their buildings stay on the island
        readonly HashSet<int> left = new HashSet<int>();
        public bool HasLeft(int player) => left.Contains(player);
        // Won because everyone else left (the last player in the running), not by building
        public bool WonByForfeit => Current == Phase.Over && Winner >= 0 && left.Count > 0 && !settlements.Stocks[Winner].HasWon;
        public List<int> Ranking { get; private set; } = new List<int>();
        // Tiles placed and huts crushed by each player, for the end screen
        public GameStats Stats { get; } = new GameStats();
        // True as soon as somebody has won, even before the winning move comes back from the session
        // (the winner sees it the moment his build goes down): the turn timer stops right there
        public bool VictoryReached => Current == Phase.Over
            || (Current != Phase.NotStarted && settlements && settlements.PlayerCount > 1 && settlements.Winner >= 0);
        // Why the game can't start, null when fine
        public string Problem { get; private set; }

        // History of the game (HistoryPanel): cleared when the board is rebuilt from the log, then one record
        // per move applied from it, so it always matches the log
        public event System.Action HistoryCleared;
        public event System.Action<MoveRecord> MoveRecorded;
        public IReadOnlyList<MoveRecord> History => history;
        readonly List<MoveRecord> history = new List<MoveRecord>();
        // The move being put together: its tile, then its build, recorded once the move is in the log
        MoveRecord pending;

        void Awake()
        {
            // Dev test from the main menu
            if (SceneFlow.LocalTest)
            {
                localGame = true;
                localPlayers = 2;
            }
            // Tutorial from the rules panel: same local game, no turn timer, guided by the TutorialDirector
            if (SceneFlow.Tutorial)
            {
                localTurnSeconds = 0;
                // Sets SessionFactory and DeckFactory, read just below and in StartGame
                Platuva.Tutorial.TutorialDirector.Attach(this);
            }
            session = CreateSession();
        }

        // Tutorial hooks: a scripted session and deck instead of the usual ones
        public System.Func<ITurnSession> SessionFactory;
        public System.Func<TileDeck> DeckFactory;
        // Every game starts on a tile of three volcanoes in the middle of the table, laid by every client before
        // the log is replayed: it is not in the deck nor in the log, so nothing has to be sent for it.
        // Off for the tutorial, its script lays that tile itself as a setup move
        [System.NonSerialized] public bool PlaceStartTile = true;
        static readonly Hex StartOrigin = new Hex(0, 0);
        // Terrain 0 is the volcano (BiomeSet), so this face is three volcanoes
        static readonly TileDeck.Face StartFace = new TileDeck.Face(0, 0);
        public Board Board => board;
        public BiomeSet Biomes => biomes;
        public BuildingPlacer Builder => builder;
        public TileRules Rules => rules;
        // Moves of the log already on the board
        public int AppliedMoves => applied;

        ITurnSession CreateSession()
        {
            if (SessionFactory != null) return SessionFactory();
            if (localGame) return new LocalSession(localPlayers, null, localTurnSeconds);
            if (!lobby) lobby = LobbySession.Instance;
            return new LobbyTurnSession(lobby);
        }

        public bool IsHost => lobby && lobby.IsHost;
        // Seconds left before the host sends everyone back to the lobby
        public float ReturnCountdown => Mathf.Max(0f, returnToLobbyDelay - (Time.time - overAt));
        // Host only, ends the game for everyone
        public void ReturnToLobby()
        {
            if (!localGame && lobby) lobby.EndGame();
        }

        void OnEnable()
        {
            tilePlacer.Chosen += OnTileChosen;
            builder.Chosen += OnBuildChosen;
        }

        void OnDisable()
        {
            tilePlacer.Chosen -= OnTileChosen;
            builder.Chosen -= OnBuildChosen;
        }

        // Local games only, online games restart from the lobby
        public void Restart()
        {
            // Not the tutorial: its script would not start again, it has its own Recommencer button
            if (!localGame || SceneFlow.Tutorial) return;
            StopGame();
            session = new LocalSession(localPlayers, null, localTurnSeconds);
        }

        void Update()
        {
            // Lost when scripts recompile during play mode, Awake does not run again
            session ??= CreateSession();
            bool inGame = session.InGame;
            // Left, kicked, or already in another room: drop everything from the old game
            if (Current != Phase.NotStarted && (!inGame || session.GameId != gameId)) StopGame();
            if (board.gameObject.activeSelf != inGame) board.gameObject.SetActive(inGame);
            if (!inGame)
            {
                Problem = null;
                return;
            }

            if (Current == Phase.NotStarted && !StartGame()) return;

            Sync();
            switch (Current)
            {
                case Phase.Waiting:
                    if (session.IsMyTurn)
                    {
                        if(Time.time >= nextTurnAt) BeginMyTurn();
                    }
                    else ShowOtherTurn();
                    break;

                case Phase.Tile:
                    session.SetLive(tilePlacer.HasHover
                        ? LiveTurn.Hover(applied, tilePlacer.HoverOrigin, tilePlacer.HoverRotation, selectedReserveIndex).ToString()
                        : "");
                    break;

                case Phase.Build:
                    session.SetLive((builder.HasHover
                        ? LiveTurn.Placed(applied, overlayOrigin, overlayRotation, builder.HoverMove, overlayIsReserve ? overlayIsReserveIndex : -1)
                        : LiveTurn.Placed(applied, overlayOrigin, overlayRotation, overlayIsReserve ? overlayIsReserveIndex : - 1)).ToString());
                    break;

                case Phase.Over:
                    // Only the host ends the game, the others follow the lobby
                    if (!localGame && IsHost && ReturnCountdown <= 0f && Time.time >= nextReturnTry)
                    {
                        // Retry in case the request was refused
                        nextReturnTry = Time.time + 4f;
                        ReturnToLobby();
                    }
                    break;

                case Phase.Sending:
                    // The session gave the turn back without the move: it was refused, play the turn again
                    if (session.IsMyTurn && Time.time - sentAt > 5f) Rebuild();
                    break;
            }
        }

        bool StartGame()
        {
            int players = session.PlayerCount;
            if (players < 2 || players > 4)
            {
                Problem = $"Platuva se joue de 2 à 4 joueurs, cette partie en a {players}";
                return false;
            }
            if (!board || !tilePrefab || !biomes || !settlements || !builder || !tilePlacer)
            {
                Problem = "GameLoop a des champs vides dans l'Inspector";
                return false;
            }

            Problem = null;
            gameId = session.GameId;
            deck = DeckFactory != null ? DeckFactory() : new TileDeck(biomes.terrains.Length, TileDeck.SeedFrom(session.Seed));
            rules = new TileRules(board, biomes.volcano, settlements);
            reserve = new TwoHexesReserve(biomes.terrains.Length, players, TileDeck.SeedFrom(session.Seed));
            Rebuild();
            return true;
        }

        void StopGame()
        {
            tilePlacer.End();
            builder.End();
            board.Clear();
            settlements.End();
            deck = null;
            rules = null;
            reserve = null;
            gameId = null;
            ClearOverlay();
            applied = drawn = 0;
            Winner = -1;
            left.Clear();
            selectedReserveIndex = -1;
            Ranking.Clear();
            Stats.Reset(0);
            Problem = null;
            ClearHistory();
            Current = Phase.NotStarted;
            nextReturnTry = 0f;
        }

        // Clears the board and replays the whole log
        void Rebuild()
        {
            tilePlacer.End();
            builder.End();
            board.Clear();
            settlements.Begin(session.PlayerCount);
            Stats.Reset(session.PlayerCount);
            reserve = new TwoHexesReserve(biomes.terrains.Length, session.PlayerCount, TileDeck.SeedFrom(session.Seed));
            selectedReserveIndex = -1;
            applied = drawn = 0;
            left.Clear();
            nextTurnAt = 0f;
            ClearOverlay();
            reserve?.ClearTemporaryHold();
            ClearHistory();
            Current = Phase.Waiting;

            // The board never starts empty: the first player builds the island against the start volcanoes
            if (PlaceStartTile) PlaceTile(StartFace, StartOrigin, 0);

            isReplay = true;

            try
            {
                var moves = session.Moves;
                for (; applied < moves.Count; applied++) ApplyMove(moves[applied]);
            } 
            finally { isReplay = false; }

            CheckEnd();
        }

        void Sync()
        {
            var moves = session.Moves;
            if (moves.Count == applied) return;
            if (moves.Count < applied)
            {
                Rebuild();
                return;
            }

            if (overlayTile)
            {
                // The tile shown ahead must be the one of the next move, else replay the log
                string text = moves[applied];
                bool same = TurnMove.TryParse(text, out var move) && !move.IsPass && !move.IsLeft && !move.IsAuto && move.Player == overlayPlayer
                            && move.Origin.Equals(overlayOrigin) && move.Rotation == overlayRotation
                            && move.IsReserve == overlayIsReserve
                            && (!move.IsReserve || move.ReserveIndex == overlayIsReserveIndex)
                            && (overlayMove == null || overlayMove == text);
                if (!same)
                {
                    Rebuild();
                    return;
                }

                // Already on the board, only the build of another player is left
                bool buildDone = overlayMove != null;
                bool skipTileEffects = overlayEmittedEffects;
                bool wasReserve = overlayIsReserve || move.IsReserve;
                int reserveIndex = move.IsReserve ? move.ReserveIndex : overlayIsReserveIndex;
                ClearOverlay();
                reserve?.ClearTemporaryHold();
                if (wasReserve) reserve?.Consume(move.Player, reserveIndex);
                else drawn++;
                if (!buildDone) ApplyBuild(move, emitEffects: !skipTileEffects);
                Record(move.Player);
                applied++;
            }

            // A move arriving while we play means the turn moved on without us
            if (Current == Phase.Tile) tilePlacer.End();
            if (Current == Phase.Build) builder.End();
            HideOtherTurn();

            for (; applied < moves.Count; applied++) ApplyMove(moves[applied]);
            if (Current != Phase.Over)
            {
                Current = Phase.Waiting;
                nextTurnAt = Time.time + turnTransitionDelay;
            }
            CheckEnd();
        }

        void ApplyMove(string text)
        {
            if (!TurnMove.TryParse(text, out var move) || move.Player >= session.PlayerCount)
            {
                Debug.LogWarning($"Invalid move '{text}'");
                return;
            }
            if (move.IsPass) return;
            if (move.IsLeft)
            {
                // Left the game: out for good, wherever the turn was. A tile it had shown is gone with the rebuild
                // that brought this move (see Sync), and the turn has already moved on (the host passed it)
                left.Add(move.Player);
                if (!settlements.Stocks[move.Player].Eliminated) settlements.Eliminate(move.Player);
                pending = new MoveRecord { Type = MoveRecord.Kind.Left };
                Record(move.Player);
                return;
            }
            if (move.IsAuto)
            {
                if (ApplyAutoMove(move)) Record(move.Player);
                return;
            }
            
            // 2-Hex tile 
            if (move.IsReserve)
            {
                if (reserve == null || !reserve.CanPick(move.Player, move.ReserveIndex)
                                    || !reserve.TryGet(move.ReserveIndex, out var resEntry))
                {
                    Debug.LogWarning($"Reserve move '{text}' invalid or unavailable");
                    return;
                }

                var prefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
                int cellCount = prefab ? prefab.CellCount : 2;
                if (!rules.IsValid(move.Origin, move.Rotation, out var resReason, cellCount, hasVolcano:false))
                {
                    Debug.LogWarning($"Reserve move '{text}' refused: {resReason}");
                    return;
                }
                
                reserve.Consume(move.Player, move.ReserveIndex);
                PlaceTwoHexTileWithEffects(move.Player, resEntry, move.Origin, move.Rotation, isReplay);
                ApplyBuild(move, emitEffects: !isReplay);
                Record(move.Player);
                return;
            }

            if (!deck.TryGet(drawn, out var face))
            {
                Debug.LogWarning($"Move '{text}' played after the last tile");
                return;
            }
            // Same check on every client, so a bad move is skipped everywhere
            if (!rules.IsValid(move.Origin, move.Rotation, out var reason))
            {
                Debug.LogWarning($"Move '{text}' refused: {reason}");
                return;
            }

            drawn++;
            PlaceTileWithEffects(move.Player, face, move.Origin, move.Rotation, isReplay, counts: !move.IsSetup);
            ApplyBuild(move, emitEffects: !isReplay);
            Record(move.Player);
        }

        void ClearHistory()
        {
            history.Clear();
            pending = default;
            HistoryCleared?.Invoke();
        }

        void Record(int player)
        {
            pending.Player = player;
            history.Add(pending);
            MoveRecorded?.Invoke(pending);
            pending = default;
        }

        void RecordBuild(int player, BuildMove build)
        {
            pending.HasBuild = true;
            pending.Building = build.Type;
            pending.Expand = build.Expand;
            pending.BuildCount = settlements.TryResolve(player, build, out var targets) && targets != null ? targets.Count : 1;
        }

        void ApplyBuild(TurnMove move, bool emitEffects = true)
        {
            // Setup tile: nothing to build, and nobody is out
            if (move.IsSetup)
            {
                pending.Type = MoveRecord.Kind.Setup;
                return;
            }
            if (!move.HasBuild)
            {
                settlements.Eliminate(move.Player);
                pending.Eliminated = true;
                return;
            }
            RecordBuild(move.Player, move.Build);
            if (!settlements.Apply(move.Player, move.Build)) Debug.LogWarning($"Build '{move}' refused");
        }

        void PlaceTile(TileDeck.Face face, Hex origin, int rotation)
        {
            var tile = Instantiate(tilePrefab);
            tile.SetBiomes(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB]);
            board.Place(tile, origin, rotation);
        }

        // counts: false for the setup tiles, which belong to nobody in the end screen statistics
        void PlaceTileWithEffects(int player, TileDeck.Face face, Hex origin, int rotation, bool replay, bool counts = true)
        {
            var cells = Tile.Cells(origin, rotation);
            bool isEruption = rules != null && rules.Check(origin, rotation, out _) == Placement.Eruption;

            var crushed = new List<CrushedHutInfo>();
            if (settlements != null)
            {
                foreach (var hex in cells)
                {
                    if(settlements.Buildings.TryGetValue(hex, out var building) && building.Type == BuildingType.Hut)
                        crushed.Add(new CrushedHutInfo(hex, building));
                }
            }
            
            PlaceTile(face, origin, rotation);
            int level = board.LevelAt(origin);
            if (counts)
            {
                Stats.TilePlaced(player);
                foreach (var hut in crushed) Stats.HutsCrushed(player, hut.Building.Owner, hut.Building.Count);
            }
            pending = new MoveRecord
            {
                HasTile = true, Eruption = isEruption, Level = level, HutsCrushed = crushed.Count,
                TerrainA = biomes[face.TerrainA], TerrainB = biomes[face.TerrainB]
            };
            
            if(crushed.Count > 0)
                GameEffectsEvents.RaiseHutsCrushed(new HutsCrushedEvent(player, crushed, replay));
            
            GameEffectsEvents.RaiseTilePlaced(new TilePlacedEvent(player, origin, rotation, cells, level, isEruption, replay));
            
            if(isEruption)
                GameEffectsEvents.RaiseCatastropheTriggered(new CatastropheEvent(player, origin, rotation, cells, level, replay));
        }

        void PlaceTwoHexTileWithEffects(int player, TwoHexesReserve.Entry entry, Hex origin, int rotation, bool replay)
        {
            var prefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
            var tile = Instantiate(prefab);
            
            tile.SetBiomes(biomes[entry.TerrainA], biomes[entry.TerrainB]);
            board.Place(tile, origin, rotation);
            
            var cells = Tile.Cells(origin, rotation, tile.CellCount);
            int level = board .LevelAt(origin);
            Stats.TilePlaced(player);
            pending = new MoveRecord
            {
                HasTile = true, TwoHex = true, Level = level,
                TerrainA = biomes[entry.TerrainA], TerrainB = biomes[entry.TerrainB]
            };
            GameEffectsEvents.RaiseTilePlaced(new TilePlacedEvent(player, origin, rotation, cells, level, isEruption: false, replay));
        }
        void EmitBuildingConstructed(int player, BuildMove build, bool replay)
        {
            if (settlements == null) return;
            if (!settlements.TryResolve(player, build, out var targets) 
                || targets == null || targets.Count == 0) return;
            
            GameEffectsEvents.RaiseBuildingPlaced(new BuildingPlacedEvent(player, build.Type, build.Expand, targets, replay));
        }

        public bool SelectedReserveTile(int reserveIndex)
        {
            int player = session != null ? session.CurrentPlayer : myPlayer;
            if (Current != Phase.Tile || !session.IsMyTurn || reserve == null) return false;
            if(!reserve.CanPick(player, reserveIndex) || !reserve.TryGet(reserveIndex, out var entry)) return false;
            
            selectedReserveIndex = reserveIndex;
            tilePlacer.BeginTwoHex(biomes[entry.TerrainA], biomes[entry.TerrainB], rules, () => Hud.PointerOverUi);
            return true;
        }
        
        bool HasAvailableReserveTile()
        {
            if (reserve == null) return false;
            for (int i = 0; i < reserve.Count; i++)
                if (reserve.IsAvailable(i)) return true;
            return false;
        }
        
        void BeginFirstAvailableReserveTile(int player)
        {
            if (reserve == null) return;
            for (int i = 0; i < reserve.Count; i++)
            {
                if (reserve.CanPick(player, i) && reserve.TryGet(i, out var entry))
                {
                    selectedReserveIndex = i;
                    tilePlacer.BeginTwoHex(biomes[entry.TerrainA], biomes[entry.TerrainB], rules, () => Hud.PointerOverUi);
                    return;
                }
            }
        }

        // Comeback to 3-Hex tile already drawn until a tile is laid 
        public void UseDrawnTile()
        {
            if (Current != Phase.Tile || !session.IsMyTurn || selectedReserveIndex < 0) return;
            if (!deck.TryGet(drawn, out var face)) return;

            selectedReserveIndex = -1;
            tilePlacer.Begin(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB], rules, () => Hud.PointerOverUi);
        }

        void BeginMyTurn()
        {
            int player = session.CurrentPlayer;
            if (player < 0 || player >= settlements.PlayerCount) return;

            if (settlements.Stocks[player].Eliminated)
            {
                Submit(TurnMove.Pass(player));
                return;
            }

            bool hasDeckTile = deck.TryGet(drawn, out var face);
            bool hasReserveTile = reserve != null && reserve.CanPlayerUse(player) && HasAvailableReserveTile();
            
            if (!hasDeckTile && !hasReserveTile)
            {
                Submit(TurnMove.Pass(player));
                return;
            }

            myPlayer = player;
            HideOtherTurn();
            if (hasDeckTile)
                tilePlacer.Begin(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB], rules,
                    () => Hud.PointerOverUi);
            else
                BeginFirstAvailableReserveTile(player);
            Current = Phase.Tile;
            selectedReserveIndex = hasDeckTile ? -1 : selectedReserveIndex;
        }

        void OnTileChosen(Hex origin, int rotation)
        {
            if (Current != Phase.Tile) return;
            
            int usedIndex = selectedReserveIndex;
            selectedReserveIndex = -1;

            if (usedIndex >= 0)
            {
                if (reserve != null && reserve.CanPick(myPlayer, usedIndex)
                                    && reserve.TryGet(usedIndex, out var entry))
                {
                    PlaceTwoHexTileWithEffects(myPlayer, entry, origin, rotation, replay: false);
                    reserve.HoldTemporary(myPlayer, usedIndex);
                    SetOverlay(myPlayer, origin, rotation, emitEffects: true, isReserve: true, reserveIndex: usedIndex);
                }
                else
                { // Comeback to 3-hex tile if 2-hex tile unavailable
                    if (!deck.TryGet(drawn, out var fallbackFace)) return;
                    PlaceTileWithEffects(myPlayer, fallbackFace, origin, rotation, replay: false);
                    SetOverlay(myPlayer, origin, rotation, emitEffects: true);
                }
            }
            else
            {
                // Normal behavior with deck (3 hexes)
                if (!deck.TryGet(drawn, out var face)) return;
                PlaceTileWithEffects(myPlayer, face, origin, rotation, replay: false);
                SetOverlay(myPlayer, origin, rotation, emitEffects: true);
            }

            if (settlements.CanBuildAnything(myPlayer))
            {
                builder.Begin(myPlayer);
                Current = Phase.Build;
            }
            else
            {
                SubmitWithTile(overlayIsReserve 
                    ? TurnMove.ReserveTile(myPlayer, overlayIsReserveIndex, overlayOrigin, overlayRotation)
                    : TurnMove.TileOnly(myPlayer, overlayOrigin, overlayRotation));
            }
        }

        // Time ran out on our turn: play the tile and the build for the player, like a normal turn
        // Picked by AutoTurn so it is always a valid move, the player is out when nothing can be built
        public void PlayAutoTurn()
        {
            if (Current == Phase.Tile)
            {
                bool reserveTile = selectedReserveIndex >= 0;
                if (!AutoTurn.TryChooseTile(board, rules, out var origin, out int rotation, reserveTile ? 2 : 3, !reserveTile))
                {
                    // No pose anywhere (should not happen on a board this size): give the turn away
                    tilePlacer.End();
                    Submit(TurnMove.Pass(myPlayer));
                    return;
                }
                tilePlacer.End();
                // Same path as a click: the tile goes down, then the build phase starts or the player is out
                OnTileChosen(origin, rotation);
            }

            if (Current == Phase.Build)
            {
                builder.End();
                if (AutoTurn.TryChooseBuild(settlements, myPlayer, out var build)) OnBuildChosen(build);
                else SubmitWithTile(overlayIsReserve
                    ? TurnMove.ReserveTile(myPlayer, overlayIsReserveIndex, overlayOrigin, overlayRotation)
                    : TurnMove.TileOnly(myPlayer, overlayOrigin, overlayRotation));
            }
        }

        // "p@auto" from the log (sent by the host for a player who did not answer): resolved here the same way on every client
        // False when nothing was played
        bool ApplyAutoMove(TurnMove move)
        {
            // A player already out only passes
            if (move.Player >= settlements.PlayerCount || settlements.Stocks[move.Player].Eliminated) return false;

            if (deck.TryGet(drawn, out var face))
            {
                if (!AutoTurn.TryChooseTile(board, rules, out var origin, out int rotation))
                {
                    Debug.LogWarning($"Automatic turn of player {move.Player} found no tile pose");
                    return false;
                }
                
                drawn++;
                PlaceTileWithEffects(move.Player, face, origin, rotation, isReplay);
            }
            else
            { // Deck empty : player can use the first 2-hex tile available 
                int index = -1;
                for(int i = 0; i < (reserve?.Count ?? 0); i++)
                {
                    if (!reserve.CanPick(move.Player, i)) continue;
                    index = i;
                    break;
                }

                if (index < 0 || !reserve.TryGet(index, out var entry))
                {
                    Debug.LogWarning($"Automatic turn of player {move.Player} : no tile left to play");
                    return false;
                }

                var prefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
                int cellCount = prefab ? prefab.CellCount : 2;
                if (!AutoTurn.TryChooseTile(board, rules, out var origin, out var rotation, cellCount,
                        hasVolcano: false))
                {
                    Debug.LogWarning($"Automatic turn of player {move.Player} found no pose for a 2-hex tile");
                    return false;
                }
                
                reserve.Consume(move.Player, index);
                PlaceTwoHexTileWithEffects(move.Player, entry, origin, rotation, isReplay);
            }

            if (AutoTurn.TryChooseBuild(settlements, move.Player, out var build))
            {
                if (!isReplay) EmitBuildingConstructed(move.Player, build, replay: false);
                RecordBuild(move.Player, build);
                settlements.Apply(move.Player, build);
            }
            else
            {
                settlements.Eliminate(move.Player);
                pending.Eliminated = true;
            }
            return true;
        }

        void OnBuildChosen(BuildMove build)
        {
            if (Current != Phase.Build) return;
            if(overlayIsReserve) 
                SubmitWithTile(TurnMove.ReserveTile(myPlayer, overlayIsReserveIndex, overlayOrigin, overlayRotation, build));
            else 
                SubmitWithTile(TurnMove.TileAndBuild(myPlayer, overlayOrigin, overlayRotation, build));
        }

        // The build goes on our board right away, no waiting for the move to come back from the session
        void SubmitWithTile(TurnMove move)
        {
            if (move.HasBuild) EmitBuildingConstructed(move.Player, move.Build, replay: false);
            ApplyBuild(move, emitEffects: false);
            overlayMove = move.ToString();
            // The others keep seeing the final tile and build until the move lands in the log
            session.SetLive((move.HasBuild
                ? LiveTurn.Placed(applied, move.Origin, move.Rotation, move.Build, overlayIsReserve ? overlayIsReserveIndex : -1)
                : LiveTurn.Placed(applied, move.Origin, move.Rotation, overlayIsReserve ? overlayIsReserveIndex : -1)).ToString());
            Submit(move);
        }

        void Submit(TurnMove move)
        {
            sentAt = Time.time;
            Current = Phase.Sending;
            session.SubmitMove(move.ToString());
        }

        void SetOverlay(int player, Hex origin, int rotation, bool emitEffects = false, bool isReserve = false, int reserveIndex = -1)
        {
            overlayTile = true;
            overlayEmittedEffects  = emitEffects;
            overlayPlayer = player;
            overlayOrigin = origin;
            overlayRotation = rotation;
            overlayMove = null;
            overlayIsReserve = isReserve;
            overlayIsReserveIndex =  reserveIndex;
        }

        void ClearOverlay()
        {
            overlayTile = false;
            overlayEmittedEffects = false;
            overlayMove = null;
            shownLive = null;
            overlayIsReserve = false;
            overlayIsReserveIndex = -1;
        }

        // Live view of the current player's turn, only redrawn when it changes
        void ShowOtherTurn()
        {
            int player = session.CurrentPlayer;
            string text = session.LiveOf(player);
            if (text == shownLive) return;
            shownLive = text;

            bool has = LiveTurn.TryParse(text, out var live) && live.Turn == applied;
            // A placed tile stays until the log says otherwise, only another pose replaces it
            if (overlayTile && has &&
                (!live.Locked || !live.Origin.Equals(overlayOrigin) || live.Rotation != overlayRotation))
            {
                Rebuild();
                return;
            }

            if (!has)
            {
                if (!overlayTile) tilePlacer.HideRemote();
                return;
            }

            tilePlacer.HideRemote();
            builder.HideRemote();

            if (live.IsReserve)
            {
                if (reserve == null || !reserve.CanPick(player, live.ReserveIndex) || !reserve.TryGet(live.ReserveIndex, out var resEntry))
                {
                    if(overlayTile) Rebuild();
                    return;
                }

                var biomeA = biomes[resEntry.TerrainA];
                var biomeB = biomes[resEntry.TerrainB];
                
                if (!live.Locked)
                {
                    tilePlacer.ShowRemoteTwoHex(biomeA, biomeB, live.Origin, live.Rotation);
                    return;
                }

                if (!overlayTile)
                {
                    var prefab = twoHexTilePrefab ? twoHexTilePrefab : tilePrefab;
                    int cellCount = prefab ? prefab.CellCount : 2;
                    if (!rules.IsValid(live.Origin, live.Rotation, cellCount, hasVolcano:false)) return;
                    PlaceTwoHexTileWithEffects(player, resEntry, live.Origin, live.Rotation, replay: false);
                    SetOverlay(player, live.Origin, live.Rotation, emitEffects: true, isReserve:true, reserveIndex:live.ReserveIndex);
                }

                if (live.HasBuild) builder.ShowRemote(player, live.Build);
                return;
            }

            if (!deck.TryGet(drawn, out var face)) return;
            
            if (!live.Locked)
            {
                tilePlacer.ShowRemote(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB], live.Origin,
                    live.Rotation);
                return;
            }

            if (!overlayTile)
            {
                if (!rules.IsValid(live.Origin, live.Rotation)) return;
                PlaceTileWithEffects(player, face, live.Origin, live.Rotation, replay: false);
                SetOverlay(player, live.Origin, live.Rotation, emitEffects: true);
            }

            if (live.HasBuild) builder.ShowRemote(player, live.Build);
        }

        void HideOtherTurn()
        {
            tilePlacer.HideRemote();
            builder.HideRemote();
            shownLive = null;
        }

        void CheckEnd()
        {
            int alive = 0;
            foreach (var stock in settlements.Stocks)
                if (!stock.Eliminated) alive++;

            int winner = settlements.Winner;
            bool canAnyPlayerUseReserve = false;
            if (reserve != null && HasAvailableReserveTile())
            {
                for (int p = 0; p < settlements.PlayerCount; p++)
                {
                    if (!settlements.Stocks[p].Eliminated && reserve.CanPlayerUse(p))
                    {
                        canAnyPlayerUseReserve = true;
                        break;
                    }
                }
            }
            if (winner < 0 && alive > 0 && (deck.Remaining(drawn) > 0 || canAnyPlayerUseReserve)) return;

            if (Current != Phase.Over) overAt = Time.time;
            Winner = winner;
            Ranking = GameResult.Ranking(settlements.Stocks, winner);
            tilePlacer.End();
            builder.End();
            Current = Phase.Over;
        }
    }
}
