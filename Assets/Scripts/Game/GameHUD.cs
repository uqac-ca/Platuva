using Platuva.Buildings;
using Platuva.CameraControl;
using Platuva.Core;
using Platuva.Map;
using UnityEngine;

namespace Platuva.Game
{
    // Minimal turn info at the bottom left, the building stocks are shown by BuildingPlacer at the top right
    public class GameHUD : MonoBehaviour
    {
        [SerializeField] GameLoop game;
        [SerializeField] BuildingView view;

        readonly TilePreview preview = new TilePreview();
        // Own key so the preview panel blocks clicks like the others
        readonly object previewPanel = new object();
        GUIStyle rich;

        void OnGUI()
        {
            // The Greek fresco HUD (UI.GreekHud) draws the same information
            if (Hud.CanvasHud) return;
            // Online and not in a game yet: the lobby panel says what to do
            if (!game.IsLocal && game.Current == GameLoop.Phase.NotStarted && string.IsNullOrEmpty(game.Problem)) return;

            Hud.Begin();
            rich = Hud.Rich;
            float s = Hud.Scale;

            // Taller for the ranking and the lobby button
            float height = game.Current == GameLoop.Phase.Over ? 260f : 180f;
            bool devTest = SceneFlow.LocalTest && !SceneFlow.Tutorial;
            if (devTest) height += 40f;
            var area = new Rect(10 * s, Screen.height - (height + 10) * s, 440 * s, height * s);
            Hud.Panel(this, area);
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

            if (devTest)
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Leave dev test", GUILayout.Height(28 * s))) SceneFlow.GoMainMenu();
            }

            GUILayout.EndArea();

            DrawTilePreview(s);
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
                    GUILayout.Label($"LMB place | R / RMB turn tile | {KeyBindings.TurnLabel} turn view | {KeyBindings.MoveLabel} / arrows / MMB pan | wheel zoom", rich);
                    if (!string.IsNullOrEmpty(game.TileRefusal))
                        GUILayout.Label($"<color=#ff6060>{game.TileRefusal}</color>", rich);
                    break;
                case GameLoop.Phase.Build:
                    GUILayout.Label($"{name}: build", rich);
                    break;
                case GameLoop.Phase.Sending:
                    GUILayout.Label("Sending the move...", rich);
                    break;
            }
        }

        // Bottom right: the tile to place, flat and turned like the ghost, with where it would land
        void DrawTilePreview(float s)
        {
            if (!game.TryGetMyTile(out var volcano, out var terrainA, out var terrainB)) return;

            var placer = game.TilePlacer;
            var area = new Rect(Screen.width - 250 * s, Screen.height - 300 * s, 240 * s, 290 * s);
            Hud.Panel(previewPanel, area);
            GUILayout.BeginArea(area, GUI.skin.box);

            GUILayout.Label("<b>Your tile</b>", rich);
            var picture = GUILayoutUtility.GetRect(180 * s, 160 * s, GUILayout.ExpandWidth(true));
            GUI.DrawTexture(picture, preview.Get(volcano.color, terrainA.color, terrainB.color, placer.Rotation), ScaleMode.ScaleToFit);

            GUILayout.Label($"{Swatch(volcano)} {volcano.name}   {Swatch(terrainA)} {terrainA.name}   {Swatch(terrainB)} {terrainB.name}", rich);
            GUILayout.Label(placer.HasHover
                ? $"Lands on level <b>{placer.HoverLevel}</b>" + (placer.HoverLevel > 1 ? " (eruption)" : "")
                : "Hover the island to place it", rich);
            GUILayout.Label("R / RMB turn the tile", rich);
            GUILayout.EndArea();
        }

        static string Swatch(Biome biome) => $"<color=#{ColorUtility.ToHtmlStringRGB(biome.color)}>■</color>";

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
                string placed = $"temples {GameResult.Placed(stock, BuildingType.Temple)}, towers {GameResult.Placed(stock, BuildingType.Tower)}, huts {GameResult.Placed(stock, BuildingType.Hut)}";
                string state = stock.Eliminated ? " (out)" : tied ? " (tie)" : "";
                GUILayout.Label($"{rank + 1}. {Colored(player, session.PlayerName(player))}  {placed}{state}", rich);
            }

            if (game.IsLocal && !SceneFlow.Tutorial)
            {
                if (GUILayout.Button("New game")) game.Restart();
            }
            else if (game.IsHost)
            {
                GUILayout.Label($"Back to the lobby in {Mathf.CeilToInt(game.ReturnCountdown)}s", rich);
                if (GUILayout.Button("Back to lobby now")) game.ReturnToLobby();
            }
            else
            {
                GUILayout.Label("Back to the lobby when the host is ready...", rich);
            }
        }

        string Colored(int player, string text)
        {
            if (!view || player < 0) return text;
            return $"<color=#{ColorUtility.ToHtmlStringRGB(view.PlayerColor(player))}>{text}</color>";
        }
    }
}
