using System;
using UnityEngine;

namespace Platuva.Game
{
    // Countdown of the current turn
    // The end of the turn comes from the session (written by the host online), so every machine counts down to the same moment
    // and the timer starts again by itself when the next turn begins
    // Displays and sounds listen to the events, nothing here draws anything
    // It stops as soon as a player has won, so no clock nor warning runs over the victory
    // At zero, if the turn is ours, GameLoop plays an automatic turn
    public class TurnTimer : MonoBehaviour
    {
        [SerializeField] GameLoop game;
        [Tooltip("Last seconds of a turn shown as a warning")]
        [SerializeField] float warningSeconds = 10f;

        DateTime? turnEnd;
        bool warned, expired;

        // player, seconds for the whole turn
        public event Action<int, float> TurnStarted;
        // seconds left, seconds for the whole turn (every frame while a turn runs)
        public event Action<float, float> Tick;
        // the last warningSeconds of the turn begin
        public event Action WarningStarted;
        // time is up
        public event Action Expired;
        // no turn running anymore (game over, left, no timer)
        public event Action Stopped;

        public bool Running { get; private set; }
        public float Remaining { get; private set; }
        public float Total { get; private set; }
        public int Player { get; private set; } = -1;
        public bool InWarning => Running && Remaining <= warningSeconds;
        public float WarningSeconds => warningSeconds;
        public bool IsMyTurn => Running && game.Session != null && game.Session.IsMyTurn;
        public GameLoop Game => game;

        void Update()
        {
            var session = game ? game.Session : null;
            // Stops the moment the game is won (VictoryReached), not only once the winning move is back from the session
            bool playing = session != null && session.InGame
                           && game.Current != GameLoop.Phase.NotStarted && !game.VictoryReached;
            var end = playing && session.TurnSeconds > 0 ? session.TurnEndsUtc : null;

            if (end == null)
            {
                if (Running) Stop();
                return;
            }

            // A new end time means a new turn
            if (!Running || end != turnEnd)
            {
                turnEnd = end;
                Running = true;
                warned = expired = false;
                Total = session.TurnSeconds;
                Player = session.CurrentPlayer;
                TurnStarted?.Invoke(Player, Total);
            }

            // Never more than a full turn, even if this machine's clock is a bit off
            Remaining = Mathf.Clamp((float)(end.Value - DateTime.UtcNow).TotalSeconds, 0f, Total);
            Tick?.Invoke(Remaining, Total);

            if (!warned && Remaining <= warningSeconds)
            {
                warned = true;
                WarningStarted?.Invoke();
            }

            if (Remaining > 0f) return;
            if (!expired)
            {
                expired = true;
                Expired?.Invoke();
            }
            // Ours: play it now, the host would do it a few seconds later anyway
            // Checked every frame so a turn that only becomes ours late (still loading) is played too
            if (session.IsMyTurn && (game.Current == GameLoop.Phase.Tile || game.Current == GameLoop.Phase.Build))
                game.PlayAutoTurn();
        }

        void OnDisable()
        {
            if (Running) Stop();
        }

        void Stop()
        {
            Running = false;
            turnEnd = null;
            Remaining = 0f;
            Player = -1;
            Stopped?.Invoke();
        }
    }
}
