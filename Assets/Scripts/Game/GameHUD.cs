using Platuva.Buildings;
using UnityEngine;

namespace Platuva.Game
{
    // Minimal turn info at the bottom left, the building stocks are shown by BuildingPlacer at the top right
    public class GameHUD : MonoBehaviour
    {
        [SerializeField] GameLoop game;
        [SerializeField] BuildingView view;

        GUIStyle rich;

        void OnGUI()
        {
            rich ??= new GUIStyle(GUI.skin.label) { richText = true, wordWrap = true };

            var area = new Rect(10, Screen.height - 190, 440, 180);
            GUILayout.BeginArea(area, GUI.skin.box);

            if (!string.IsNullOrEmpty(game.Problem))
            {
                GUILayout.Label($"<color=#ff6060>{game.Problem}</color>", rich);
            }
            else if (game.Current == GameLoop.Phase.NotStarted)
            {
                GUILayout.Label(game.IsLocal ? "Starting..." : "Create or join a room, then start the game", rich);
            }
            else if (game.Current == GameLoop.Phase.Over)
            {
                DrawResult();
            }
            else
            {
                DrawTurn();
            }

            GUILayout.EndArea();
        }

        void DrawTurn()
        {
            var session = game.Session;
            int player = game.TurnPlayer;
            string name = Colored(player, session.PlayerName(player));
            GUILayout.Label($"Tiles left: <b>{game.TilesLeft}</b>", rich);

            switch (game.Current)
            {
                case GameLoop.Phase.Waiting:
                    GUILayout.Label(session.IsMyTurn ? $"{name}, your turn" : $"Waiting for {name}...", rich);
                    break;
                case GameLoop.Phase.Tile:
                    GUILayout.Label($"{name}: place your tile", rich);
                    GUILayout.Label("LMB place | R / RMB rotate | WASD / MMB pan | wheel zoom", rich);
                    if (!string.IsNullOrEmpty(game.TileRefusal))
                        GUILayout.Label($"<color=#ff6060>{game.TileRefusal}</color>", rich);
                    break;
                case GameLoop.Phase.Build:
                    GUILayout.Label($"{name}: build", rich);
                    GUILayout.Label("Escape takes the tile back", rich);
                    break;
                case GameLoop.Phase.Sending:
                    GUILayout.Label("Sending the move...", rich);
                    break;
            }
        }

        void DrawResult()
        {
            var session = game.Session;
            var stocks = game.Settlements.Stocks;
            GUILayout.Label(game.Winner >= 0
                ? $"<b>{Colored(game.Winner, session.PlayerName(game.Winner))} wins!</b>"
                : "<b>No tiles left, final ranking:</b>", rich);

            for (int rank = 0; rank < game.Ranking.Count; rank++)
            {
                int player = game.Ranking[rank];
                var stock = stocks[player];
                bool tied = rank > 0 && game.Winner != game.Ranking[rank - 1] && GameResult.Tied(stock, stocks[game.Ranking[rank - 1]]);
                string placed = $"towers {GameResult.Placed(stock, BuildingType.Tower)}, temples {GameResult.Placed(stock, BuildingType.Temple)}, huts {GameResult.Placed(stock, BuildingType.Hut)}";
                string state = stock.Eliminated ? " (out)" : tied ? " (tie)" : "";
                GUILayout.Label($"{rank + 1}. {Colored(player, session.PlayerName(player))}  {placed}{state}", rich);
            }

            if (game.IsLocal && GUILayout.Button("New game")) game.Restart();
        }

        string Colored(int player, string text)
        {
            if (!view || player < 0) return text;
            return $"<color=#{ColorUtility.ToHtmlStringRGB(view.PlayerColor(player))}>{text}</color>";
        }
    }
}
