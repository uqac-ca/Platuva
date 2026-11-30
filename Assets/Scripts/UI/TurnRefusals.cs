using Platuva.Core;
using Platuva.Game;
using UnityEngine;

namespace Platuva.UI
{
    // Clicks on the board while the game is not waiting for us: say why nothing happens
    public class TurnRefusals : MonoBehaviour
    {
        GameLoop game;
        Camera cam;
        // Phase at the end of the previous frame: the click that sends our move turns the phase to Sending
        // during this frame, that click must not be answered as if it came while sending
        GameLoop.Phase seenPhase;
        int seenFrame = -1;

        void LateUpdate()
        {
            if (!game) return;
            seenPhase = game.Current;
            seenFrame = Time.frameCount;
        }

        void Update()
        {
            if (!game) game = FindFirstObjectByType<GameLoop>();
            if (!Input.GetMouseButtonDown(0) || Hud.PointerOverUi) return;
            if (!game || game.Session == null || !game.Settlements) return;
            if (seenFrame != Time.frameCount - 1 || seenPhase != game.Current) return;
            if (!cam) cam = Camera.main;
            if (!cam || !game.Settlements.Board.TryGetHex(cam.ScreenPointToRay(Input.mousePosition), out _)) return;

            switch (game.Current)
            {
                case GameLoop.Phase.Waiting when !game.Session.IsMyTurn && game.TurnPlayer >= 0:
                    FeedbackMessages.Show($"Ce n'est pas ton tour : {game.Session.PlayerName(game.TurnPlayer)} joue");
                    break;
                case GameLoop.Phase.Sending:
                    FeedbackMessages.Show("Ton coup est en cours d'envoi…");
                    break;
                case GameLoop.Phase.Over:
                    FeedbackMessages.Show("La partie est terminée");
                    break;
            }
        }
    }
}
