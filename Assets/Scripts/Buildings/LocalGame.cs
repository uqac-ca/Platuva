using Platuva.Map;
using UnityEngine;

namespace Platuva.Buildings
{
    // Test only, stands in for the real game loop: place a tile, build, next player
    // The real loop does the same calls: Settlements.Begin, BuildingPlacer.Begin, then Settlements.Apply on Chosen
    public class LocalGame : MonoBehaviour
    {
        [SerializeField] Board board;
        [SerializeField] TilePlacer tiles;
        [SerializeField] Settlements settlements;
        [SerializeField] BuildingPlacer builder;
        [SerializeField, Range(1, 4)] int players = 2;

        int current;
        bool tilePlaced;
        string message = "";

        void OnEnable()
        {
            board.Changed += OnBoardChanged;
            board.Cleared += NewGame;
            builder.Chosen += OnBuildChosen;
        }

        void OnDisable()
        {
            board.Changed -= OnBoardChanged;
            board.Cleared -= NewGame;
            builder.Chosen -= OnBuildChosen;
        }

        void Start() => NewGame();

        void NewGame()
        {
            settlements.Begin(players);
            current = 0;
            message = "";
            BeginTurn();
        }

        void BeginTurn()
        {
            tilePlaced = false;
            builder.End();
            tiles.enabled = true;
        }

        void OnBoardChanged(Hex[] placed)
        {
            if (tiles.enabled) tilePlaced = true;
        }

        void Update()
        {
            if (Input.GetKeyDown(KeyCode.Backspace)) board.Clear();
            if (!tilePlaced) return;
            tilePlaced = false;

            tiles.enabled = false;
            // TilePlacer leaves its ghost tile where it was when disabled
            var ghost = board.transform.Find("Ghost");
            if (ghost) ghost.gameObject.SetActive(false);

            if (settlements.CanBuildAnything(current))
            {
                builder.Begin(current);
                return;
            }

            settlements.Eliminate(current);
            message = $"Player {current + 1} could not build and is out";
            NextPlayer();
        }

        void OnBuildChosen(BuildMove move)
        {
            settlements.Apply(current, move);
            message = "";
            NextPlayer();
        }

        void NextPlayer()
        {
            if (settlements.Winner >= 0) return;

            for (int i = 0; i < players; i++)
            {
                current = (current + 1) % players;
                if (settlements.Stocks[current].Eliminated) continue;
                BeginTurn();
                return;
            }
            message = "Everyone is out";
        }

        void OnGUI()
        {
            int winner = settlements.Winner;
            string status = winner >= 0
                ? $"Player {winner + 1} wins!"
                : $"Player {current + 1}: " + (builder.Active ? "build" : "place a tile");
            GUI.Label(new Rect(10, 35, 600, 25), status);
            GUI.Label(new Rect(10, 60, 600, 25), message == "" ? "Backspace new game" : message);
        }
    }
}
