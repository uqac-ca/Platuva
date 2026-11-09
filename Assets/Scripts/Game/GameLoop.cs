using System.Collections.Generic;
using Platuva.Buildings;
using Platuva.Map;
using Platuva.Multiplayer;
using UnityEngine;

namespace Platuva.Game
{
    // Ties the turn together: draw a tile, place it, build, send the move, next player
    // Every client replays the same move log on its own board, so all boards stay identical
    // During its own turn a client shows the tile on the board before sending, Escape takes it back
    public class GameLoop : MonoBehaviour
    {
        public enum Phase { NotStarted, Waiting, Tile, Build, Sending, Over }

        [Header("Board")]
        [SerializeField] Board board;
        [SerializeField] Tile tilePrefab;
        [SerializeField] BiomeSet biomes;

        [Header("Turn parts")]
        [SerializeField] Settlements settlements;
        [SerializeField] BuildingPlacer builder;
        [SerializeField] TileTurnPlacer tilePlacer;

        [Header("Session")]
        [Tooltip("Everyone plays on this machine, no network")]
        [SerializeField] bool localGame = true;
        [SerializeField, Range(2, 4)] int localPlayers = 2;
        [Tooltip("Only for online games")]
        [SerializeField] LobbySession lobby;
        [SerializeField] MultiplayerTestUI lobbyUi;

        ITurnSession session;
        TileDeck deck;
        TileRules rules;
        int applied, drawn, myPlayer;
        bool previewOnBoard;
        Hex pendingOrigin;
        int pendingRotation;
        string lastSent;
        TurnMove lastSentMove;
        float sentAt;

        public Phase Current { get; private set; } = Phase.NotStarted;
        public bool IsLocal => localGame;
        public ITurnSession Session => session;
        public Settlements Settlements => settlements;
        public int TilesLeft => deck?.Remaining(drawn) ?? 0;
        public int TurnPlayer => session?.CurrentPlayer ?? -1;
        public string TileRefusal => tilePlacer.Reason;
        public int Winner { get; private set; } = -1;
        public List<int> Ranking { get; private set; } = new List<int>();
        // Why the game can't start, null when fine
        public string Problem { get; private set; }

        void Awake()
        {
            session = localGame ? new LocalSession(localPlayers) : (ITurnSession)new LobbyTurnSession(lobby);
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
            if (!localGame) return;
            session = new LocalSession(localPlayers);
            Current = Phase.NotStarted;
        }

        void Update()
        {
            if (!session.InGame)
            {
                if (Current != Phase.NotStarted) StopGame();
                return;
            }

            if (Current == Phase.NotStarted && !StartGame()) return;

            Sync();
            switch (Current)
            {
                case Phase.Waiting:
                    if (session.IsMyTurn) BeginMyTurn();
                    break;

                case Phase.Build:
                    if (Input.GetKeyDown(KeyCode.Escape)) TakeBackTile();
                    break;

                case Phase.Sending:
                    // The session gave the turn back without the move: it was refused, play the turn again
                    if (session.IsMyTurn && Time.time - sentAt > 1f) Rebuild();
                    break;
            }
        }

        bool StartGame()
        {
            int players = session.PlayerCount;
            if (players < 2 || players > 4)
            {
                Problem = $"Platuva needs 2 to 4 players, this game has {players}";
                return false;
            }
            if (!board || !tilePrefab || !biomes || !settlements || !builder || !tilePlacer)
            {
                Problem = "GameLoop has empty fields in the Inspector";
                return false;
            }

            Problem = null;
            deck = new TileDeck(biomes.terrains.Length, TileDeck.SeedFrom(session.Seed));
            rules = new TileRules(board, biomes.volcano, settlements);
            Rebuild();
            return true;
        }

        void StopGame()
        {
            tilePlacer.End();
            builder.End();
            board.Clear();
            deck = null;
            previewOnBoard = false;
            applied = drawn = 0;
            Winner = -1;
            Ranking.Clear();
            Current = Phase.NotStarted;
        }

        // Clears the board and replays the whole log
        void Rebuild()
        {
            tilePlacer.End();
            builder.End();
            board.Clear();
            settlements.Begin(session.PlayerCount);
            applied = drawn = 0;
            previewOnBoard = false;
            Current = Phase.Waiting;

            var moves = session.Moves;
            for (; applied < moves.Count; applied++) ApplyMove(moves[applied]);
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

            if (previewOnBoard)
            {
                // Our own move came back: the tile is already on the board, only the build is left
                if (moves.Count == applied + 1 && moves[applied] == lastSent)
                {
                    previewOnBoard = false;
                    drawn++;
                    ApplyBuild(lastSentMove);
                    applied++;
                }
                else
                {
                    Rebuild();
                    return;
                }
            }

            // A move arriving while we pick our tile means the turn moved on without us
            if (Current == Phase.Tile) tilePlacer.End();

            for (; applied < moves.Count; applied++) ApplyMove(moves[applied]);
            if (Current != Phase.Over) Current = Phase.Waiting;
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
            PlaceTile(face, move.Origin, move.Rotation);
            ApplyBuild(move);
        }

        void ApplyBuild(TurnMove move)
        {
            if (!move.HasBuild) settlements.Eliminate(move.Player);
            else if (!settlements.Apply(move.Player, move.Build)) Debug.LogWarning($"Build '{move}' refused");
        }

        void PlaceTile(TileDeck.Face face, Hex origin, int rotation)
        {
            var tile = Instantiate(tilePrefab);
            tile.SetBiomes(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB]);
            board.Place(tile, origin, rotation);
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
            if (!deck.TryGet(drawn, out var face)) return;

            myPlayer = player;
            tilePlacer.Begin(biomes.volcano, biomes[face.TerrainA], biomes[face.TerrainB], rules, PointerOverUi);
            Current = Phase.Tile;
        }

        bool PointerOverUi() =>
            (!localGame && lobbyUi && lobbyUi.isActiveAndEnabled && lobbyUi.IsPointerOverPanel) || builder.IsPointerOverPanel;

        void OnTileChosen(Hex origin, int rotation)
        {
            if (Current != Phase.Tile || !deck.TryGet(drawn, out var face)) return;

            PlaceTile(face, origin, rotation);
            previewOnBoard = true;
            pendingOrigin = origin;
            pendingRotation = rotation;

            if (settlements.CanBuildAnything(myPlayer))
            {
                builder.Begin(myPlayer);
                Current = Phase.Build;
            }
            else
            {
                Submit(TurnMove.TileOnly(myPlayer, origin, rotation));
            }
        }

        void OnBuildChosen(BuildMove build)
        {
            if (Current != Phase.Build) return;
            Submit(TurnMove.TileAndBuild(myPlayer, pendingOrigin, pendingRotation, build));
        }

        void TakeBackTile()
        {
            Rebuild();
            if (Current == Phase.Waiting && session.IsMyTurn) BeginMyTurn();
        }

        void Submit(TurnMove move)
        {
            lastSentMove = move;
            lastSent = move.ToString();
            sentAt = Time.time;
            Current = Phase.Sending;
            session.SubmitMove(lastSent);
        }

        void CheckEnd()
        {
            int alive = 0;
            foreach (var stock in settlements.Stocks)
                if (!stock.Eliminated) alive++;

            int winner = settlements.Winner;
            if (winner < 0 && alive > 0 && deck.Remaining(drawn) > 0) return;

            Winner = winner;
            Ranking = GameResult.Ranking(settlements.Stocks, winner);
            tilePlacer.End();
            builder.End();
            Current = Phase.Over;
        }
    }
}
